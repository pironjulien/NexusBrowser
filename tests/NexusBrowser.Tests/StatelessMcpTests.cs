using System.Net;
using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>MCP 2026-07-28 in its final form on the shared daemon: server/discover answers supportedVersions and its
/// freshness, results carry resultType and no session id, headers must repeat the body, unknown versions and removed
/// methods are refused. No real Chrome, profile or token is used.</summary>
public sealed class StatelessMcpTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    private static string Modern(string method, string version = "2026-07-28", JsonObject? extra = null)
    {
        var parameters = new JsonObject
        {
            ["_meta"] = new JsonObject
            {
                [StatelessMcp.MetaVersion] = version,
                ["io.modelcontextprotocol/clientCapabilities"] = new JsonObject(),
                ["io.modelcontextprotocol/clientInfo"] = new JsonObject { ["name"] = "claude-code", ["version"] = "1" },
            },
        };
        foreach (var (key, value) in extra ?? []) parameters[key] = value?.DeepClone();
        return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 5, ["method"] = method, ["params"] = parameters }.ToJsonString();
    }

    private static Dictionary<string, string> Headers(string method, string version = "2026-07-28", string? name = null)
    {
        var headers = new Dictionary<string, string> { ["MCP-Protocol-Version"] = version, ["Mcp-Method"] = method };
        if (name is not null) headers["Mcp-Name"] = name;
        return headers;
    }

    private static Task<HttpResponseMessage> CallAsync(Daemon daemon, string tool, string arguments, CancellationToken disconnect) =>
        daemon.SendUntilAsync(disconnect, HttpMethod.Post, "claude",
            Modern("tools/call", extra: new JsonObject { ["name"] = tool, ["arguments"] = JsonNode.Parse(arguments) }),
            headers: Headers("tools/call", name: tool));

    private const string ThreeScrolls = """{"tab_id":7,"steps":[{"tool":"browser_scroll","args":{}},{"tool":"browser_scroll","args":{}},{"tool":"browser_scroll","args":{}}]}""";

    [Fact]
    public async Task AClientThatDisconnectsStopsItsBatchAndItsWait()
    {
        using var first = new ManualResetEventSlim();
        using var bridge = new FakeBridge((action, _) =>
        {
            first.Set();
            if (action == "scroll") Thread.Sleep(500);
            return new JsonObject { ["count"] = 0 };
        });
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        foreach (var (tool, arguments) in new[] { ("browser_batch", ThreeScrolls), ("browser_wait_for", """{"tab_id":7,"text":"Done","timeout_ms":20000}""") })
        {
            first.Reset();
            using var client = new CancellationTokenSource();
            var call = CallAsync(daemon, tool, arguments, client.Token);
            Assert.True(first.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            await client.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
            await Task.Delay(300, TestContext.Current.CancellationToken);
            int sent = bridge.Actions.Count;
            await Task.Delay(1500, TestContext.Current.CancellationToken);
            Assert.Equal(sent, bridge.Actions.Count);
        }
        Assert.Single(bridge.Actions, a => a == "scroll");
    }

    [Fact]
    public async Task AClientThatOnlyClosesItsSendingSideGetsItsAnswer()
    {
        using var bridge = new FakeBridge((_, _) => { Thread.Sleep(250); return new JsonObject(); });
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        var ct = TestContext.Current.CancellationToken;
        byte[] body = System.Text.Encoding.UTF8.GetBytes(Modern("tools/call", extra: new JsonObject { ["name"] = "browser_batch", ["arguments"] = JsonNode.Parse(ThreeScrolls) }));
        var uri = new Uri(daemon.Base);
        using var tcp = new System.Net.Sockets.TcpClient();
        await tcp.ConnectAsync(uri.Host, uri.Port, ct);
        var stream = tcp.GetStream();
        string head = $"POST /mcp?agent=claude HTTP/1.1\r\nHost: 127.0.0.1:{uri.Port}\r\nAuthorization: Bearer {daemon.Token}\r\nContent-Type: application/json\r\n" +
            string.Concat(Headers("tools/call", name: "browser_batch").Select(h => $"{h.Key}: {h.Value}\r\n")) + $"Content-Length: {body.Length}\r\n\r\n";
        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(head), ct);
        await stream.WriteAsync(body, ct);
        tcp.Client.Shutdown(System.Net.Sockets.SocketShutdown.Send);
        using var reader = new StreamReader(stream);
        string answer = await reader.ReadToEndAsync(ct);
        Assert.Contains("HTTP/1.1 200 OK", answer);
        Assert.Contains("\\\"status\\\":\\\"success\\\"", answer);
        Assert.Equal(3, bridge.Actions.Count(a => a == "scroll"));
    }

    [Fact]
    public async Task ADroppedConnectionCancelsNothingBeforeTheStatelessRevision()
    {
        using var first = new ManualResetEventSlim();
        using var bridge = new FakeBridge((_, _) => { first.Set(); Thread.Sleep(200); return new JsonObject(); });
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        string session = await daemon.OpenSessionAsync("claude");
        using var client = new CancellationTokenSource();
        var call = daemon.SendUntilAsync(client.Token, HttpMethod.Post, "claude", EngineSession.Request(3, "browser_batch", (JsonObject)JsonNode.Parse(ThreeScrolls)!), session);
        Assert.True(first.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        await client.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        for (int i = 0; i < 100 && bridge.Actions.Count < 3; i++) await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(3, bridge.Actions.Count);
    }

    [Fact]
    public async Task TwoStatelessClientsMayUseTheSameRequestId()
    {
        using var both = new CountdownEvent(2);
        using var bridge = new FakeBridge((_, _) =>
        {
            both.Signal();
            both.Wait(TimeSpan.FromSeconds(4));
            return new JsonArray();
        });
        using var daemon = await Daemon.StartAsync(bridge, _dir);
        var answers = await Task.WhenAll(CallAsync(daemon, "browser_list_tabs", "{}", TestContext.Current.CancellationToken), CallAsync(daemon, "browser_list_tabs", "{}", TestContext.Current.CancellationToken));
        foreach (var answer in answers)
            using (answer) Assert.Null((await Json(answer))["error"]);
    }

    [Fact]
    public async Task WithoutASessionACancelledIdStopsOnlyARequestItNamesForSure()
    {
        using var release = new ManualResetEventSlim();
        using var session = new EngineSession((_, _) => { release.Wait(TimeSpan.FromSeconds(5)); return new JsonObject { ["count"] = 1 }; });
        var ct = TestContext.Current.CancellationToken;
        Task<JsonObject?> Rpc(string line, string scope) => session.Server.HandleJsonRpcLineAsync(line, session.Identity, null, ct, scope);
        string wait = EngineSession.Request(1, "browser_wait_for", (JsonObject)JsonNode.Parse("""{"tab_id":7,"text":"Done"}""")!);
        const string cancel = """{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":1}}""";
        const string modernCancel = """{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":1,"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28"}}}""";
        static bool Failed(JsonObject? answer) => (bool)answer!["result"]!["isError"]!;
        try
        {
            // Two clients on the same id, then one alone under the revision that cancels by closing: none is cancelled.
            var a = Rpc(wait, "a");
            var b = Rpc(wait, "b");
            await Rpc(cancel, "c");
            await Rpc(modernCancel, "c");
            await Task.Delay(200, ct);
            Assert.False(a.IsCompleted || b.IsCompleted);
            release.Set();
            Assert.False(Failed(await a) || Failed(await b));
            release.Reset();
            var alone = Rpc(wait, "a");
            await Rpc(modernCancel, "c");
            await Task.Delay(200, ct);
            Assert.False(alone.IsCompleted);
            await Rpc(cancel, "c");
            Assert.True(Failed(await alone.WaitAsync(TimeSpan.FromSeconds(3), ct)));
            // Within a session, the same id twice is still refused.
            var first = Rpc(wait, "");
            Assert.Equal(-32600, (int)(await Rpc(wait, ""))!["error"]!["code"]!);
            release.Set();
            await first;
        }
        finally { release.Set(); }
    }

    private static async Task<JsonNode> Json(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;

    [Fact]
    public async Task StatelessClientsGetTheFinalRevision()
    {
        using var bridge = new FakeBridge((action, _) => action == "list-tabs" ? new JsonArray() : new JsonObject());
        using var daemon = await Daemon.StartAsync(bridge, _dir);

        using (var discovered = await daemon.SendAsync(HttpMethod.Post, "claude", Modern("server/discover"), headers: Headers("server/discover")))
        {
            Assert.Equal(HttpStatusCode.OK, discovered.StatusCode);
            Assert.False(discovered.Headers.Contains("mcp-session-id"));
            var result = (await Json(discovered))["result"]!;
            Assert.Equal("2026-07-28", result["supportedVersions"]![0]!.ToString());
            Assert.Equal("complete", result["resultType"]!.ToString());
            Assert.Equal("private", result["cacheScope"]!.ToString());
            Assert.Equal("nexus-browser", result["_meta"]![StatelessMcp.MetaServerInfo]!["name"]!.ToString());
        }
        using (var listed = await daemon.SendAsync(HttpMethod.Post, "claude", Modern("tools/list"), headers: Headers("tools/list")))
        {
            Assert.False(listed.Headers.Contains("mcp-session-id"));
            var result = (await Json(listed))["result"]!;
            Assert.Equal("complete", result["resultType"]!.ToString());
            Assert.Equal(49, result["tools"]!.AsArray().Count);
        }
        var call = new JsonObject { ["name"] = "browser_list_tabs", ["arguments"] = new JsonObject() };
        using (var called = await daemon.SendAsync(HttpMethod.Post, "claude", Modern("tools/call", extra: call), headers: Headers("tools/call", name: "browser_list_tabs")))
            Assert.Equal("complete", (await Json(called))["result"]!["resultType"]!.ToString());
        using (var wrongName = await daemon.SendAsync(HttpMethod.Post, "claude", Modern("tools/call", extra: call), headers: Headers("tools/call", name: "browser_click")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, wrongName.StatusCode);
            Assert.Equal(StatelessMcp.HeaderMismatch, (await Json(wrongName))["error"]!["code"]!.GetValue<int>());
        }
        using (var missing = await daemon.SendAsync(HttpMethod.Post, "claude", Modern("tools/list")))
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using (var unsupported = await daemon.SendAsync(HttpMethod.Post, "claude", Modern("tools/list", "2099-01-01"), headers: Headers("tools/list", "2099-01-01")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unsupported.StatusCode);
            Assert.Equal(StatelessMcp.UnsupportedProtocolVersion, (await Json(unsupported))["error"]!["code"]!.GetValue<int>());
        }
        using (var removed = await daemon.SendAsync(HttpMethod.Post, "claude", Modern("ping"), headers: Headers("ping")))
            Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);
    }

    [Theory]
    [InlineData("=?base64?YnJvd3Nlcl9saXN0X3RhYnM=?=", "browser_list_tabs")]
    [InlineData("browser_list_tabs", "browser_list_tabs")]
    public void HeaderValuesInBase64AreDecoded(string raw, string expected) => Assert.Equal(expected, StatelessMcp.Decode(raw));
}

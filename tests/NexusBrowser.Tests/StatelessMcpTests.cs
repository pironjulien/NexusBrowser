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

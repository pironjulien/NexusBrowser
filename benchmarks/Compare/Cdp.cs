// A minimal Chrome DevTools Protocol client on the browser endpoint, used only by the bench itself (never by a tool
// under test): to open and bring forward the "user" tab before each trial, and to read which tab is in front after it.
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal sealed class Cdp : IAsyncDisposable
{
    readonly ClientWebSocket socket = new();
    readonly SemaphoreSlim gate = new(1, 1);
    int nextId;

    public static async Task<Cdp> ConnectAsync(string userDataDir, TimeSpan timeout)
    {
        // Chrome writes the port it chose and the browser target path in DevToolsActivePort.
        string file = Path.Join(userDataDir, "DevToolsActivePort");
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            try
            {
                var lines = File.ReadAllLines(file);
                if (lines.Length >= 2 && int.TryParse(lines[0], out int port))
                {
                    var cdp = new Cdp();
                    await cdp.socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}{lines[1]}"), CancellationToken.None);
                    return cdp;
                }
            }
            catch (Exception error) when (error is IOException or WebSocketException) { }
            if (DateTime.UtcNow > deadline) throw new TimeoutException("No DevTools endpoint in " + file);
            await Task.Delay(200);
        }
    }

    public async Task<JsonNode?> SendAsync(string method, JsonObject? parameters = null, string? sessionId = null, double timeoutSeconds = 15)
    {
        await gate.WaitAsync();
        try
        {
            int id = ++nextId;
            var message = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters ?? new JsonObject() };
            if (sessionId is not null) message["sessionId"] = sessionId;
            await socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None);
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            var buffer = new byte[1 << 16];
            while (true)
            {
                using var stream = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, cancel.Token);
                    stream.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);
                var reply = JsonNode.Parse(stream.ToArray());
                if (reply?["id"]?.GetValue<int>() != id) continue; // events and stale replies
                if (reply["error"] is { } error) throw new InvalidOperationException($"CDP {method}: {error.ToJsonString()}");
                return reply["result"];
            }
        }
        finally { gate.Release(); }
    }

    public async Task<JsonArray> PageTargetsAsync()
    {
        var result = await SendAsync("Target.getTargets");
        var pages = new JsonArray();
        foreach (var target in result?["targetInfos"] as JsonArray ?? [])
            if (target?["type"]?.ToString() == "page") pages.Add(target.DeepClone());
        return pages;
    }

    public async ValueTask DisposeAsync()
    {
        try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); }
        catch (Exception error) when (error is WebSocketException or InvalidOperationException) { }
        socket.Dispose();
    }
}

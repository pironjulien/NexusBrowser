// A minimal Chrome DevTools Protocol client on the browser endpoint, used only by the bench itself (never by a tool
// under test): to open and bring forward the "user" tab before each trial, and to read which tab is in front after it.
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal sealed class Cdp : IAsyncDisposable
{
    ClientWebSocket socket = new();
    readonly SemaphoreSlim gate = new(1, 1);
    readonly string userDataDir;
    int nextId;

    Cdp(string userDataDir) => this.userDataDir = userDataDir;

    public static async Task<Cdp> ConnectAsync(string userDataDir, TimeSpan timeout)
    {
        var cdp = new Cdp(userDataDir);
        await cdp.OpenAsync(timeout);
        return cdp;
    }

    async Task OpenAsync(TimeSpan timeout)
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
                    await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}{lines[1]}"), CancellationToken.None);
                    return;
                }
            }
            catch (Exception error) when (error is IOException or WebSocketException)
            {
                // A failed connect leaves the socket unusable: the next attempt needs a new one.
                socket.Dispose();
                socket = new ClientWebSocket();
            }
            if (DateTime.UtcNow > deadline) throw new TimeoutException("No DevTools endpoint in " + file);
            await Task.Delay(200);
        }
    }

    public async Task<JsonNode?> SendAsync(string method, JsonObject? parameters = null, string? sessionId = null, double timeoutSeconds = 15)
    {
        await gate.WaitAsync();
        try
        {
            // A timed-out call aborts the socket (a cancelled receive does): the bench reconnects instead of losing its
            // view of the browser for the rest of the run. Sessions of the old connection are gone; callers attach anew.
            for (int attempt = 0; ; attempt++)
            {
                try { return await SendOnceAsync(method, parameters, sessionId, timeoutSeconds); }
                // Chrome can drop the DevTools connection under it (seen at the end of a 432-trial run, which then lost
                // every result): a browser-level call is sent again once on a new connection. A session-level call is
                // not, its session died with the old connection.
                catch (Exception error) when (error is IOException or WebSocketException && attempt == 0 && sessionId is null)
                {
                    socket.Abort();
                }
            }
        }
        finally { gate.Release(); }
    }

    async Task<JsonNode?> SendOnceAsync(string method, JsonObject? parameters, string? sessionId, double timeoutSeconds)
    {
        {
            if (socket.State != WebSocketState.Open)
            {
                socket.Dispose();
                socket = new ClientWebSocket();
                await OpenAsync(TimeSpan.FromSeconds(5));
            }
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

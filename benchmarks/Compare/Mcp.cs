// Minimal MCP client over stdio (JSON-RPC, one message per line), the transport all three tools serve. The bench is a
// deterministic client: no model chooses the calls, so the comparison is between the tools, not between models.
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal sealed record ToolResult(string Text, JsonNode? Structured, bool IsError, bool HasImage);

internal sealed class McpClient : IAsyncDisposable
{
    readonly Process process;
    readonly StringBuilder errors = new();
    int nextId;

    public string ServerName { get; private set; } = "";
    public string ServerVersion { get; private set; } = "";
    public JsonArray Tools { get; private set; } = [];
    public int Calls { get; set; }

    readonly string? root;
    McpClient(Process process, string? root) { this.process = process; this.root = root; }

    /// <summary>Starts an MCP server. <paramref name="root"/>: the workspace root this client offers (roots/list), as
    /// an AI app offers its working folder; tools that confine file access to the roots read and write there.</summary>
    public static async Task<McpClient> StartAsync(string executable, IEnumerable<string> arguments, IDictionary<string, string>? environment = null, string? root = null)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false), StandardInputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        foreach (var (key, value) in environment ?? new Dictionary<string, string>()) start.Environment[key] = value;
        var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + executable);
        var client = new McpClient(process, root);
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (client.errors) { if (client.errors.Length < 20000) client.errors.AppendLine(e.Data); } };
        process.BeginErrorReadLine();
        var init = await client.RequestAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = "2025-06-18",
            ["capabilities"] = root is null ? new JsonObject() : new JsonObject { ["roots"] = new JsonObject { ["listChanged"] = false } },
            ["clientInfo"] = new JsonObject { ["name"] = "nexus-compare-bench", ["version"] = "1" },
        }, 180);
        client.ServerName = init?["serverInfo"]?["name"]?.ToString() ?? "";
        client.ServerVersion = init?["serverInfo"]?["version"]?.ToString() ?? "";
        await client.SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
        // tools/list is paginated (nextCursor): agent-browser serves its full set in several pages.
        var tools = new JsonArray();
        string? cursor = null;
        do
        {
            var page = await client.RequestAsync("tools/list", cursor is null ? [] : new JsonObject { ["cursor"] = cursor }, 60);
            foreach (var tool in page?["tools"] as JsonArray ?? []) tools.Add(tool?.DeepClone());
            cursor = page?["nextCursor"]?.ToString();
        } while (!string.IsNullOrEmpty(cursor));
        client.Tools = tools;
        return client;
    }

    public string StandardError { get { lock (errors) return errors.ToString(); } }

    async Task SendAsync(JsonObject message)
    {
        await process.StandardInput.WriteLineAsync(message.ToJsonString());
        await process.StandardInput.FlushAsync();
    }

    async Task<JsonNode?> RequestAsync(string method, JsonObject parameters, double timeoutSeconds)
    {
        var id = Interlocked.Increment(ref nextId);
        await SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters });
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        while (true)
        {
            var line = await process.StandardOutput.ReadLineAsync(cancel.Token) ?? throw new IOException("The MCP server stopped. " + StandardError);
            JsonNode? reply;
            try { reply = JsonNode.Parse(line); }
            catch (System.Text.Json.JsonException) { continue; }
            if (reply?["method"]?.ToString() == "roots/list" && reply["id"] is { } rootsId && root is not null)
            {
                var uri = new Uri(root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar).AbsoluteUri;
                await SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = rootsId.DeepClone(), ["result"] = new JsonObject { ["roots"] = new JsonArray(new JsonObject { ["uri"] = uri, ["name"] = "bench" }) } });
                continue;
            }
            if (reply?["method"] is not null && reply["id"] is { } requestId)
            {
                // A request from the server (roots, sampling, elicitation): answer that this client offers none.
                await SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = requestId.DeepClone(), ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "not supported" } });
                continue;
            }
            if (reply?["id"] is JsonValue value && value.TryGetValue<int>(out var got) && got == id)
                return reply["error"] is { } error ? throw new InvalidOperationException(error.ToJsonString()) : reply["result"];
        }
    }

    public async Task<ToolResult> CallAsync(string tool, JsonObject arguments, double timeoutSeconds = 90)
    {
        Calls++;
        JsonNode? result;
        try { result = await RequestAsync("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }, timeoutSeconds); }
        catch (InvalidOperationException error) { return new ToolResult("JSON-RPC error: " + error.Message, null, true, false); }
        var text = new StringBuilder();
        var image = false;
        foreach (var item in result?["content"] as JsonArray ?? [])
        {
            if (item?["type"]?.ToString() == "text") text.Append(item["text"]).Append('\n');
            else if (item?["type"]?.ToString() == "image") image = true;
        }
        var isError = result?["isError"] is JsonValue e && e.TryGetValue<bool>(out var b) && b;
        return new ToolResult(text.ToString().TrimEnd('\n'), result?["structuredContent"], isError, image);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(5000)) process.Kill(true);
        }
        catch (InvalidOperationException) { }
        process.Dispose();
        await Task.CompletedTask;
    }
}

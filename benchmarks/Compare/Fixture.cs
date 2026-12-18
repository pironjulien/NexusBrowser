// The local fixture server: every scenario page, a second origin for cross-origin frames, and the judge's event log.
// Pages report what really happened (trusted events, values, uploads) to /ev with their trial id; the bench judges a
// trial from that log, never from the tool's answer.
using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace NexusBrowserCompare;

internal sealed class Fixture : IAsyncDisposable
{
    readonly WebApplication app;
    readonly ConcurrentDictionary<string, List<JsonObject>> events = new();
    public int Port { get; }
    /// <summary>The page origin, and a second origin (another site) for cross-origin frames.</summary>
    public string Origin => $"http://127.0.0.1:{Port}";
    public string OtherOrigin => $"http://localhost:{Port}";
    public string DownloadDir { get; set; } = "";

    Fixture(WebApplication app, int port) { this.app = app; Port = port; }

    public static async Task<Fixture> StartAsync(int port)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.ListenLocalhost(port);
            k.Limits.MaxRequestBodySize = 64 << 20;
        });
        var app = builder.Build();
        app.UseWebSockets();
        var fixture = new Fixture(app, port);
        fixture.Map();
        await app.StartAsync();
        return fixture;
    }

    void Map()
    {
        app.MapGet("/p/{name}", (HttpContext context, string name) =>
        {
            if (!Pages.All.TryGetValue(name, out var page)) return Results.NotFound();
            string t = context.Request.Query["t"].ToString();
            string html = page.Replace("{{T}}", t).Replace("{{ORIGIN}}", Origin).Replace("{{OTHER}}", OtherOrigin).Replace("{{WS}}", $"ws://127.0.0.1:{Port}");
            html = System.Text.RegularExpressions.Regex.Replace(html, @"\{\{N:(\w+)\}\}", m => Nonce.For(t, m.Groups[1].Value));
            context.Response.Headers.CacheControl = "no-store";
            return Results.Content(html, "text/html; charset=utf-8");
        });
        app.Map("/ws", async (HttpContext context) =>
        {
            if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var buffer = new byte[64 * 1024];
            while (socket.State == System.Net.WebSockets.WebSocketState.Open)
            {
                using var message = new MemoryStream();
                System.Net.WebSockets.WebSocketReceiveResult result;
                try
                {
                    do { result = await socket.ReceiveAsync(buffer, CancellationToken.None); message.Write(buffer, 0, result.Count); }
                    while (!result.EndOfMessage);
                }
                catch (System.Net.WebSockets.WebSocketException) { break; }
                if (result.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                try
                {
                    if (JsonNode.Parse(message.ToArray()) is JsonObject item && item["t"]?.ToString() is { Length: > 0 } t) Record(t, item);
                }
                catch (System.Text.Json.JsonException) { }
            }
        });
        app.MapPost("/ev", async (HttpContext context) =>
        {
            using var reader = new StreamReader(context.Request.Body);
            string body = await reader.ReadToEndAsync();
            try
            {
                if (JsonNode.Parse(body) is JsonObject item && item["t"]?.ToString() is { Length: > 0 } t)
                {
                    item["at"] = DateTime.UtcNow.ToString("O");
                    var list = events.GetOrAdd(t, _ => []);
                    lock (list) list.Add(item);
                }
            }
            catch (System.Text.Json.JsonException) { }
            context.Response.Headers.AccessControlAllowOrigin = "*";
            return Results.Ok();
        });
        app.MapMethods("/ev", ["OPTIONS"], (HttpContext context) =>
        {
            context.Response.Headers.AccessControlAllowOrigin = "*";
            context.Response.Headers.AccessControlAllowHeaders = "*";
            return Results.Ok();
        });
        // JSON the network scenarios read back: the nonce is only in the response body, never on the page.
        app.MapGet("/api/data", (HttpContext context) =>
        {
            string t = context.Request.Query["t"].ToString();
            context.Response.Headers.CacheControl = "no-store";
            return Results.Json(new { trial = t, orderRef = Nonce.For(t, "body"), items = Enumerable.Range(1, 5).Select(i => new { id = i, name = $"item {i}" }) });
        });
        app.MapGet("/api/slow", async (HttpContext context) =>
        {
            await Task.Delay(1500);
            string t = context.Request.Query["t"].ToString();
            return Results.Json(new { done = Nonce.For(t, "slow") });
        });
        // An optimistic page's write: the server has it as soon as it arrives (the judge), then answers 0.8 s later, as a
        // real server does: the request stays in flight meanwhile.
        app.MapPost("/api/save", async (HttpContext context) =>
        {
            string t = context.Request.Query["t"].ToString();
            using var reader = new StreamReader(context.Request.Body);
            Record(t, new JsonObject { ["k"] = "server-save", ["v"] = await reader.ReadToEndAsync() });
            await Task.Delay(800);
            return Results.Json(new { saved = true });
        });
        app.MapPost("/upload", async (HttpContext context) =>
        {
            string t = context.Request.Query["t"].ToString();
            var form = await context.Request.ReadFormAsync();
            foreach (var file in form.Files)
            {
                using var stream = new MemoryStream();
                await file.CopyToAsync(stream);
                Record(t, new JsonObject { ["k"] = "server-upload", ["name"] = file.FileName, ["size"] = stream.Length, ["head"] = System.Text.Encoding.UTF8.GetString(stream.ToArray().AsSpan(0, (int)Math.Min(64, stream.Length))) });
            }
            return Results.Content("<p id=done>uploaded</p>", "text/html");
        });
        app.MapGet("/dl/report.csv", (HttpContext context) =>
        {
            string t = context.Request.Query["t"].ToString();
            Record(t, new JsonObject { ["k"] = "server-download" });
            context.Response.Headers.ContentDisposition = $"attachment; filename=\"report-{t}.csv\"";
            return Results.Text($"id,value\n1,{Nonce.For(t, "download")}\n", "text/csv");
        });
        app.MapGet("/favicon.ico", () => Results.NotFound());
    }

    public void Record(string t, JsonObject item)
    {
        item["at"] = DateTime.UtcNow.ToString("O");
        var list = events.GetOrAdd(t, _ => []);
        lock (list) list.Add(item);
    }

    public List<JsonObject> Events(string t)
    {
        if (!events.TryGetValue(t, out var list)) return [];
        lock (list) return [.. list.Select(e => (JsonObject)e.DeepClone())];
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}

/// <summary>Per-trial secrets: a value only the page (or a response body, a file) holds, so a read is judged by
/// whether the tool really returned it.</summary>
internal static class Nonce
{
    public static string For(string trial, string purpose)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(trial + "/" + purpose));
        return "N" + Convert.ToHexStringLower(hash.AsSpan(0, 5));
    }
}

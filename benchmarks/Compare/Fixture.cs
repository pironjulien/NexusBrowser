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
            // The webmail is rendered from its server's store, as a webmail's first page is: a reload shows what the
            // server has, never what the page held.
            if (html.Contains("{{MAIL}}")) html = html.Replace("{{MAIL}}", Mail(t).Json().ToJsonString());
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
        // The webmail's server: its store per trial is the judge of the webmail tasks. A batch of changes is applied as
        // soon as it arrives, then answered 0.8 s later (the request stays in flight meanwhile, as on a real server).
        app.MapGet("/api/mail", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Content(Mail(context.Request.Query["t"].ToString()).Json().ToJsonString(), "application/json");
        });
        app.MapPost("/api/mail/batch", async (HttpContext context) =>
        {
            string t = context.Request.Query["t"].ToString();
            using var reader = new StreamReader(context.Request.Body);
            string body = await reader.ReadToEndAsync();
            var applied = new JsonArray();
            try
            {
                foreach (var op in JsonNode.Parse(body)?["ops"] as JsonArray ?? [])
                    if (op?["id"]?.GetValue<int>() is int id && op["op"]?.ToString() is { } name && Mail(t).Apply(id, name))
                        applied.Add(new JsonObject { ["id"] = id, ["op"] = name });
            }
            catch (Exception error) when (error is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
            Record(t, new JsonObject { ["k"] = "server-mail", ["ops"] = applied });
            await Task.Delay(800);
            return Results.Json(new { ok = true });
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

    readonly ConcurrentDictionary<string, MailStore> mail = new();
    /// <summary>The webmail server's mailbox of a trial (created on first use, the same four messages every time).</summary>
    public MailStore Mail(string t) => mail.GetOrAdd(t, _ => new MailStore());

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}

/// <summary>A webmail server's mailbox: what IMAP would report (starred, archived, in the trash). The webmail tasks
/// are judged on it alone, after the agent's steps.</summary>
internal sealed class MailStore
{
    public sealed class Message(int id, string from, string subject)
    {
        public int Id { get; } = id;
        public string From { get; } = from;
        public string Subject { get; } = subject;
        public bool Starred { get; set; }
        public bool Archived { get; set; }
        public bool Trashed { get; set; }
    }

    readonly List<Message> messages =
    [
        new(1, "Billing", "Your December invoice"),
        new(2, "Ada Lovelace", "Notes on the engine"),
        new(3, "Newsletter", "Weekly digest"),
        new(4, "Grace Hopper", "Compiler review"),
    ];

    public bool Apply(int id, string op)
    {
        lock (messages)
        {
            var m = messages.FirstOrDefault(x => x.Id == id);
            if (m is null) return false;
            switch (op)
            {
                case "star": m.Starred = true; break;
                case "unstar": m.Starred = false; break;
                case "archive": m.Archived = true; break;
                case "trash": m.Trashed = true; break;
                default: return false;
            }
            return true;
        }
    }

    /// <summary>The state of message id (a copy), or null.</summary>
    public (bool Starred, bool Archived, bool Trashed)? State(int id)
    {
        lock (messages) return messages.FirstOrDefault(x => x.Id == id) is { } m ? (m.Starred, m.Archived, m.Trashed) : null;
    }

    /// <summary>Every message that is no longer as it started (the judge's detail), e.g. "2:starred".</summary>
    public string Changes()
    {
        lock (messages)
        {
            var changed = messages.Where(m => m.Starred || m.Archived || m.Trashed)
                .Select(m => $"{m.Id}:" + string.Join('+', new[] { m.Starred ? "starred" : null, m.Archived ? "archived" : null, m.Trashed ? "trashed" : null }.Where(x => x is not null)));
            string text = string.Join(", ", changed);
            return text.Length == 0 ? "no change on the server" : "server: " + text;
        }
    }

    public JsonObject Json()
    {
        lock (messages)
            return new JsonObject
            {
                ["messages"] = new JsonArray([.. messages.Select(m => (JsonNode)new JsonObject
                {
                    ["id"] = m.Id, ["from"] = m.From, ["subject"] = m.Subject, ["starred"] = m.Starred, ["archived"] = m.Archived, ["trashed"] = m.Trashed,
                })]),
            };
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

using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexusBrowser.Native;

/// <summary>
/// --turn-ended antigravity: the Stop hook of the Antigravity plugin (plugin/antigravity/hooks.json). Antigravity has command
/// hooks only, and waits for them: this one tells the shared service that a turn is over (TurnHooks.cs), within a second, and
/// always answers {} with exit code 0. Of what Antigravity gives (the user's last message, folders, the transcript's path), only
/// the four fields below leave this process, and nothing is logged.
/// </summary>
internal static class AntigravityStop
{
    public const string DefaultUrl = "http://127.0.0.1:16182/hook?agent=antigravity";
    private static readonly string[] Sent = ["conversationId", "rootConversationId", "terminationReason", "fullyIdle"];

    public static async Task<int> RunAsync(TextReader input, TextWriter output, Uri url, string token, HttpMessageHandler handler)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            string text = await Task.Run(() => input.ReadToEndAsync(limit.Token), limit.Token).WaitAsync(limit.Token);
            if (token.Length > 0 && JsonNode.Parse(text.TrimStart('\uFEFF')) is JsonObject given)
            {
                var told = new JsonObject();
                foreach (string name in Sent) told[name] = given[name]?.DeepClone();
                using var http = new HttpClient(handler, disposeHandler: false);
                using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(told.ToJsonString(), Encoding.UTF8, "application/json") };
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                using var _ = await http.SendAsync(request, limit.Token);
            }
        }
        catch (Exception caught) when (Boundary.Recoverable(caught))
        {
            // Deliberate boundary: service stopped or slow, unreadable input. The tab then stays with its conversation.
        }
        await output.WriteAsync("{}");
        await output.FlushAsync();
        return 0;
    }
}

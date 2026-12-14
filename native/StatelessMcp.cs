using System.Text;
using System.Text.Json.Nodes;

namespace NexusBrowser.Native;

/// <summary>MCP 2026-07-28 in its final form: every request names its version in params._meta, the
/// MCP-Protocol-Version, Mcp-Method and Mcp-Name headers repeat the body on HTTP, every result carries resultType,
/// and server/discover answers supportedVersions with the server in _meta. Initialize-based clients are unchanged.</summary>
internal static class StatelessMcp
{
    public const string Version = "2026-07-28";
    public const string MetaVersion = "io.modelcontextprotocol/protocolVersion";
    public const string MetaServerInfo = "io.modelcontextprotocol/serverInfo";
    public const int HeaderMismatch = -32020;
    public const int UnsupportedProtocolVersion = -32022;

    /// <summary>Every version this engine speaks, newest first (named in an unsupported-version error).</summary>
    public static readonly string[] Supported = [Version, "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];

    /// <summary>How long a client may keep the tool list: about a minute, private to its user (unchanged).</summary>
    public const int ToolsTtlMs = 61800;

    public static string? RequestedVersion(JsonObject request) =>
        request["params"]?["_meta"]?[MetaVersion] is JsonValue value && value.TryGetValue<string>(out var version) ? version : null;

    /// <summary>Why the HTTP headers do not repeat the body (400, HeaderMismatch), or null when they do.</summary>
    public static string? Mismatch(JsonObject request, string version, IReadOnlyDictionary<string, string> headers)
    {
        if (Header(headers, "mcp-protocol-version") != version)
            return "MCP-Protocol-Version header does not match the request's protocol version";
        var method = request["method"]?.ToString();
        if (Header(headers, "mcp-method") != method)
            return "Mcp-Method header does not match the request method";
        if (method is "tools/call" or "prompts/get" && Header(headers, "mcp-name") != request["params"]?["name"]?.ToString())
            return "Mcp-Name header does not match the requested name";
        return null;
    }

    private static string? Header(IReadOnlyDictionary<string, string> headers, string name) =>
        headers.TryGetValue(name, out var value) ? Decode(value) : null;

    /// <summary>Header values that are not plain ASCII travel as =?base64?...?= (UTF-8).</summary>
    internal static string Decode(string value)
    {
        if (!value.StartsWith("=?base64?", StringComparison.Ordinal) || !value.EndsWith("?=", StringComparison.Ordinal) || value.Length < 11)
            return value;
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(value[9..^2]));
        }
        catch (FormatException)
        {
            return value;
        }
    }

    public static JsonObject Error(JsonNode? id, int code, string message, JsonNode? data = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message };
        if (data is not null)
            error["data"] = data;
        return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["error"] = error };
    }

    public static JsonObject Unsupported(JsonNode? id, string requested)
    {
        var supported = new JsonArray();
        foreach (var version in Supported)
            supported.Add((JsonNode)JsonValue.Create(version));
        return Error(id, UnsupportedProtocolVersion, "Unsupported protocol version", new JsonObject { ["supported"] = supported, ["requested"] = requested });
    }

    /// <summary>A modern answer: resultType on every result, the server named in its _meta, and the tool list's
    /// freshness on tools/list and server/discover.</summary>
    public static void Complete(JsonObject response, string? method, JsonObject serverInfo)
    {
        if (response["result"] is not JsonObject result)
            return;
        result["resultType"] = "complete";
        var meta = result["_meta"] as JsonObject ?? new JsonObject();
        meta[MetaServerInfo] = serverInfo.DeepClone();
        result["_meta"] = meta;
        if (method is "tools/list" or "server/discover")
        {
            result["ttlMs"] = ToolsTtlMs;
            result["cacheScope"] = "private";
        }
    }
}

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NexusBrowser.Native;

/// <summary>
/// The extension's page snapshot (one line per node) said with fewer tokens and nothing less to act on: a table row and the
/// options of a drop-down on one line, wrappers without a name left out, a label not repeated before the field that has it as its
/// name. Every mark, name, state and value stays. Text whose lines are not all the extension's own is returned as it is.
/// </summary>
internal static partial class SnapshotText
{
    // A row or a list longer than this keeps its lines: one endless line is hard to read.
    private const int LineChars = 1600;
    private const int GroupChars = 800;
    private const int InlineDepth = 4;

    private static readonly System.Buffers.SearchValues<char> Marked = System.Buffers.SearchValues.Create("|\"\\[]()");

    [GeneratedRegex("""^( *)- (.+)$""")]
    private static partial Regex Line();

    [GeneratedRegex("""^([A-Za-z][A-Za-z-]*)( "(?:[^"\\]|\\.)*")?((?: \[[^\]"]*\])*)(?:: ("(?:[^"\\]|\\.)*"))?$""")]
    private static partial Regex Parts();

    private sealed class Node
    {
        public string Raw = "";      // the line's text, for one that is not a node ("… 12 nodes left out here")
        public string Role = "";
        public string Name = "";     // quoted, or empty
        public string States = "";   // " [checked] [#12]", or empty
        public string Value = "";    // quoted, or empty
        public List<Node> Children = [];
        public bool Bare => Name.Length == 0 && States.Length == 0 && Value.Length == 0 && Role.Length > 0;
    }

    public static string Compact(string snapshot)
    {
        if (Parse(snapshot) is not { } roots) return snapshot;
        roots = Simplify(roots, new Node());
        var text = new StringBuilder(snapshot.Length);
        WriteAll(text, roots, 0);
        return text.Length > 0 && text.Length < snapshot.Length ? text.ToString(0, text.Length - 1) : snapshot;
    }

    private static List<Node>? Parse(string snapshot)
    {
        var roots = new List<Node>();
        var open = new Stack<(int Indent, Node Node)>();
        foreach (string line in snapshot.Split('\n'))
        {
            if (Line().Match(line) is not { Success: true } m) return null;
            int indent = m.Groups[1].Length;
            var node = new Node { Raw = m.Groups[2].Value };
            if (Parts().Match(node.Raw) is { Success: true } p)
            {
                node.Role = p.Groups[1].Value;
                node.Name = p.Groups[2].Value.TrimStart();
                node.States = p.Groups[3].Value;
                node.Value = p.Groups[4].Value;
            }
            while (open.Count > 0 && open.Peek().Indent >= indent) open.Pop();
            (open.Count > 0 ? open.Peek().Node.Children : roots).Add(node);
            open.Push((indent, node));
        }
        return roots;
    }

    private static List<Node> Simplify(List<Node> nodes, Node parent)
    {
        var kept = new List<Node>();
        foreach (var node in nodes)
        {
            node.Children = Simplify(node.Children, node);
            // Wrappers that say nothing: the list of a drop-down, the parts of a table, an item that holds one thing.
            if (node.Bare && (node.Role is "MenuListPopup" or "rowgroup" || (node.Role is "listitem" or "paragraph" && node.Children is [{ Role.Length: > 0 }])))
                kept.AddRange(node.Children);
            // The picture of a link or a button, when it says its name again.
            else if (node.Role is "image" or "img" && node.Children.Count == 0 && node.States.Length == 0 && node.Name.Length > 0 && node.Name == parent.Name) continue;
            // A glyph of an icon font alone.
            else if (node.Role == "text" && IsIcon(node.Value)) continue;
            else kept.Add(node);
        }
        DropRepeatedLabels(kept);
        foreach (var cell in kept)
            if ((IsCell(cell.Role) || cell.Role == "row") && cell.Name.Length > 0 && cell.Children.Count > 0 && Squeeze(cell.Name) == string.Concat(cell.Children.Select(Said)))
                cell.Name = "";
        return kept;
    }

    /// <summary>The texts just before or after a field that, together, are exactly its name: said once, on the field.</summary>
    private static void DropRepeatedLabels(List<Node> nodes)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Name.Length == 0 || !IsField(nodes[i].Role)) continue;
            string name = Squeeze(nodes[i].Name);
            if (name.Length == 0) continue;
            string run = "";
            for (int from = i - 1; from >= 0 && nodes[from].Role == "text" && run.Length < name.Length; from--)
            {
                run = Squeeze(nodes[from].Value) + run;
                if (run != name) continue;
                nodes.RemoveRange(from, i - from);
                i = from;
                break;
            }
            run = "";
            for (int to = i + 1; to < nodes.Count && nodes[to].Role == "text" && run.Length < name.Length; to++)
            {
                run += Squeeze(nodes[to].Value);
                if (run != name) continue;
                // The label of the next field when that one has the same name.
                if (to + 1 < nodes.Count && IsField(nodes[to + 1].Role) && Squeeze(nodes[to + 1].Name) == name) break;
                nodes.RemoveRange(i + 1, to - i);
                break;
            }
        }
    }

    private static bool IsField(string role) =>
        role is "textbox" or "searchbox" or "combobox" or "listbox" or "checkbox" or "radio" or "switch" or "slider" or "spinbutton";

    private static bool IsCell(string role) => role is "cell" or "gridcell" or "columnheader" or "rowheader";

    /// <summary>What a node adds to the name its cell takes from its content.</summary>
    private static string Said(Node node) =>
        node.Role == "text" ? Squeeze(node.Value) : node.Name.Length > 0 ? Squeeze(node.Name)
        : IsField(node.Role) ? Squeeze(node.Value) : string.Concat(node.Children.Select(Said));

    private static string Unquote(string quoted)
    {
        if (quoted.Length == 0) return "";
        try { return JsonSerializer.Deserialize(quoted, SnapshotJson.Default.String) ?? ""; }
        catch (JsonException) { return quoted; }
    }

    private static string Squeeze(string quoted) => string.Concat(Unquote(quoted).Where(c => !char.IsWhiteSpace(c) && !IsPrivate(c)));

    private static bool IsPrivate(char c) => c is >= '\uE000' and <= '\uF8FF';

    private static bool IsIcon(string quoted) => Unquote(quoted) is { Length: > 0 } text && text.All(c => IsPrivate(c) || char.IsWhiteSpace(c));

    private static void Write(StringBuilder text, Node node, int indent)
    {
        text.Append(' ', indent * 2).Append("- ");
        if (OneLine(node) is { } line) { text.Append(line).Append('\n'); return; }
        text.Append(Own(node)).Append('\n');
        WriteAll(text, node.Children, indent + 1);
    }

    /// <summary>Texts that follow each other share a line.</summary>
    private static void WriteAll(StringBuilder text, List<Node> nodes, int indent)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            int next = i + 1, length = nodes[i].Value.Length;
            if (nodes[i].Role == "text")
                while (next < nodes.Count && nodes[next].Role == "text" && (length += nodes[next].Value.Length + 2) <= GroupChars) next++;
            if (next == i + 1) { Write(text, nodes[i], indent); continue; }
            text.Append(' ', indent * 2).Append("- text: ").AppendJoin(", ", nodes[i..next].Select(n => n.Value)).Append('\n');
            i = next - 1;
        }
    }

    private static string Own(Node node) => node.Role.Length == 0 ? node.Raw
        : node.Role + (node.Name.Length > 0 ? " " + node.Name : "") + node.States + (node.Value.Length > 0 ? ": " + node.Value : "");

    /// <summary>A table row or a drop-down on one line; null for any other node, or when its content does not fit one.</summary>
    private static string? OneLine(Node node)
    {
        if (node.Children.Count == 0) return null;
        string? line = null;
        if (node.Role == "row" && node.Children.All(c => IsCell(c.Role)))
        {
            // The usual role is left out; another one is said once for the row when all its cells have it.
            string role = node.Children[0].Role;
            bool same = node.Children.All(c => c.Role == role);
            var cells = node.Children.Select(c => Cell(c, same || c.Role == "cell")).ToList();
            if (cells.Contains(null)) return null;
            line = Own(node) + (same && role != "cell" ? $" of {role}s" : "") + ": " + string.Join(" | ", cells);
        }
        else if (IsOptions(node)) line = Inline(node, 1);
        else if (IsGroup(node.Role) && !HasField(node))
        {
            line = Items(node, 1) is { } items ? $"{Own(node)}: {items}" : null;
            if (line?.Length > GroupChars) return null;
        }
        return line?.Length <= LineChars ? line : null;
    }

    private static bool IsGroup(string role) =>
        role is "list" or "listitem" or "menu" or "menubar" or "navigation" or "paragraph" or "group" or "article" or "contentinfo" or "banner" or "tablist";

    private static bool HasField(Node node) => IsField(node.Role) || node.Children.Any(HasField);

    private static bool IsOptions(Node node) =>
        node.Role is "combobox" or "listbox" && node.Children.Any(c => c.Role == "option") && node.Children.All(c => c.Children.Count == 0 && c.Role is "option" or "");

    private static string? Cell(Node cell, bool plain)
    {
        string own = plain ? (cell.Name + cell.States).TrimStart() + (cell.Value.Length > 0 ? ": " + cell.Value : "") : Own(cell);
        if (cell.Children.Count == 0)
        {
            // Between two bars, a plain text needs no quotes.
            if (own.Length > 0 && own == cell.Name && Unquote(own) is var text && text.Trim().Length > 0 && text.AsSpan().IndexOfAny(Marked) < 0) return text;
            return own.Length > 0 ? own : "\"\"";
        }
        return Items(cell, 1) is { } items ? (own.Length > 0 ? $"{own} ({items})" : items) : null;
    }

    private static string? Inline(Node node, int depth)
    {
        if (node.Role == "text" || (node.Role is "listitem" or "paragraph" && node.Name.Length + node.States.Length + node.Children.Count == 0 && node.Value.Length > 0))
            return node.Value;
        if (node.Children.Count == 0) return Own(node);
        return Items(node, depth) is { } items ? $"{Own(node)} ({items})" : null;
    }

    private static string? Items(Node node, int depth)
    {
        if (depth > InlineDepth || node.Children.Any(c => c.Role is "row" or "table" or "grid" or "dialog")) return null;
        bool options = IsOptions(node);
        var parts = node.Children.Select(c => options && c.Role.Length > 0 ? (c.Name.Length > 0 ? c.Name : "\"\"") + c.States : Inline(c, depth + 1)).ToList();
        return parts.Contains(null) ? null : (options ? "options " : "") + string.Join(", ", parts);
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string))]
internal sealed partial class SnapshotJson : System.Text.Json.Serialization.JsonSerializerContext;

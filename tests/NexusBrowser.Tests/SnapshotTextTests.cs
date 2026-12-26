using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>The page snapshot said with fewer tokens: nothing to act on or to read may be lost on the way.</summary>
public sealed class SnapshotTextTests
{
    private static string Lines(params string[] lines) => string.Join('\n', lines);

    [Fact]
    public void ATableRowIsOneLineWithItsCellsAndMarks()
    {
        string text = SnapshotText.Compact(Lines(
            "- table \"Orders\"",
            "  - rowgroup",
            "    - row",
            "      - columnheader \"Order\"",
            "      - columnheader \"Total\"",
            "      - columnheader \"Action\"",
            "  - row",
            "    - cell \"170\"",
            "    - cell",
            "    - cell \"View OrderReorder\"",
            "      - link \"View Order\" [#21]",
            "      - link \"Reorder\" [#22]",
            "  - row",
            "    - cell \"a | b\"",
            "    - cell \"Ready soon\" [selected]",
            "    - cell \"Any note\"",
            "      - checkbox \"Any\" [checked] [#23]"));
        Assert.Equal(Lines(
            "- table \"Orders\"",
            "  - row of columnheaders: Order | Total | Action",
            "  - row: 170 | \"\" | link \"View Order\" [#21], link \"Reorder\" [#22]",
            "  - row: \"a | b\" | \"Ready soon\" [selected] | \"Any note\" (checkbox \"Any\" [checked] [#23])"), text);
    }

    [Fact]
    public void AFieldKeepsItsLineAndItsLabelIsSaidOnce()
    {
        string text = SnapshotText.Compact(Lines(
            "- form",
            "  - text: \"First Name\"",
            "  - text: \"*\"",
            "  - textbox \"First Name *\" [required] [#1]: \"Emma\"",
            "  - text: \"Company\"",
            "  - textbox \"Work\" [#2]",
            "  - checkbox \"Gift\" [#3]",
            "  - text: \"Gift\"",
            "  - combobox \"per page\" [#4]: \"20\"",
            "    - MenuListPopup",
            "      - option [#5]",
            "      - option \"20\" [selected] [#6]",
            "      - … 243 more options (closed list)"));
        Assert.Equal(Lines(
            "- form",
            "  - textbox \"First Name *\" [required] [#1]: \"Emma\"",
            "  - text: \"Company\"",
            "  - textbox \"Work\" [#2]",
            "  - checkbox \"Gift\" [#3]",
            "  - combobox \"per page\" [#4]: \"20\" (options \"\" [#5], \"20\" [selected] [#6], … 243 more options (closed list))"), text);
    }

    [Fact]
    public void TwoFieldsOfTheSameNameKeepTheTextBetweenThem()
    {
        // The text after the first box is the label of the second one: said by that one, and only once.
        string text = SnapshotText.Compact(Lines("- form", "  - radio \"Yes\" [#1]", "  - text: \"Yes\"", "  - radio \"Yes\" [#2]", "  - text: \"Total: 12\"", "  - textbox \"Total\" [#3]"));
        Assert.Equal(Lines("- form", "  - radio \"Yes\" [#1]", "  - radio \"Yes\" [#2]", "  - text: \"Total: 12\"", "  - textbox \"Total\" [#3]"), text);
    }

    [Fact]
    public void ASmallGroupIsOneLineButNeverOneWithAField()
    {
        string text = SnapshotText.Compact(Lines(
            "- list",
            "  - listitem",
            "    - link \"Tea\" [#1]",
            "      - image \"Tea\"",
            "    - text: \"$19.36\"",
            "    - button \"Add to Cart\" [disabled]",
            "      - text: \"\uE615\"",
            "  - listitem",
            "    - searchbox \"Filter\" [#2]",
            "- navigation",
            "  - list",
            "    - listitem",
            "      - link \"Home\" [#3]",
            "    - listitem: \"Orders\""));
        Assert.Equal(Lines(
            "- list",
            "  - listitem: link \"Tea\" [#1], \"$19.36\", button \"Add to Cart\" [disabled]",
            "  - searchbox \"Filter\" [#2]",
            "- navigation: list (link \"Home\" [#3], \"Orders\")"), text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a snapshot")]
    [InlineData("- button \"Go\" [#1]")]
    [InlineData("- text: \"a\"\nfree text of another version")]
    public void WhatIsNotShorterOrNotASnapshotStaysAsItIs(string text) => Assert.Equal(text, SnapshotText.Compact(text));

    [Fact]
    public void NoMarkNorTextIsLostOnRandomTrees()
    {
        string[] roles = ["list", "listitem", "row", "cell", "gridcell", "columnheader", "rowgroup", "table", "link", "button", "textbox", "checkbox", "combobox", "MenuListPopup",
            "option", "group", "paragraph", "navigation", "form", "heading", "dialog", "iframe", "image"];
        var random = new Random(20261226);
        for (int run = 0; run < 400; run++)
        {
            var lines = new List<string>();
            int mark = 0, word = 0;
            void Add(int indent, int depth)
            {
                for (int i = random.Next(1, 5); i > 0; i--)
                {
                    string pad = new string(' ', indent * 2) + "- ";
                    if (random.Next(4) == 0) { lines.Add($"{pad}text: \"w{++word}. |([\\\"\""); continue; }
                    string role = roles[random.Next(roles.Length)];
                    lines.Add(pad + role + (random.Next(3) > 0 ? $" \"w{++word}.\"" : "") + (random.Next(4) == 0 ? " [selected]" : "") +
                        (random.Next(2) == 0 ? $" [#{++mark}]" : "") + (random.Next(5) == 0 ? $": \"w{++word}.\"" : ""));
                    if (depth < 5 && random.Next(3) > 0) Add(indent + 1, depth + 1);
                }
            }
            Add(0, 0);
            string source = string.Join('\n', lines), text = SnapshotText.Compact(source);
            Assert.True(text.Length <= source.Length);
            Assert.Equal(Regex.Matches(source, @"\[#\d+\]").Select(m => m.Value), Regex.Matches(text, @"\[#\d+\]").Select(m => m.Value));
            Assert.Equal(Regex.Count(source, @"\[selected\]"), Regex.Count(text, @"\[selected\]"));
            // Each word is unique: no label repeats a name here, so every one must still be there, in order.
            Assert.Equal(Regex.Matches(source, @"w\d+\.").Select(m => m.Value), Regex.Matches(text, @"w\d+\.").Select(m => m.Value));
        }
    }

    [Fact]
    public void ADropDownsAnswerKeepsOnlyTheOptionNowSelected()
    {
        var data = (JsonObject)JsonNode.Parse("""
            {"success":true,"id":"country","tagName":"SELECT","type":"select-one","kind":"select","editable":false,"isContentEditable":false,"focused":false,"disabled":false,
             "readOnly":false,"sensitive":true,"text":"France\nGermany\nItaly","value":"FR","selectedValue":"FR","selectedText":"France","warning":"w"}
            """)!;
        McpServer.SlimSelection(data);
        Assert.Equal("""{"success":true,"id":"country","tagName":"SELECT","sensitive":true,"selectedValue":"FR","selectedText":"France","warning":"w"}""", data.ToJsonString());
    }
}

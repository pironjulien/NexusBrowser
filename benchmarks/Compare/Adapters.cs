// The four adapters. Each uses only its own tool's documented tools; no tool's script evaluation is ever used to act
// or to read (an agent could do anything with a script, which would compare nothing).
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NexusBrowserCompare;

// ==== NexusBrowser: background tab by id, role/name locators (no snapshot needed to act) ================================
internal sealed class NexusAgent(Rig rig) : Agent("nexus", rig)
{
    int tab;

    protected override bool LooksLikeError(ToolResult r) => r.Text.StartsWith("{\"status\":\"error\"");

    static JsonObject Loc(El e) => e.Role.Contains("Date")
        // A date input has no ARIA role: its label is the locator an agent turns to (the tool's own hint).
        ? new JsonObject { ["label"] = e.Name, ["exact"] = e.Exact }
        : new JsonObject { ["role"] = e.AriaRole, ["name"] = e.Name, ["exact"] = e.Exact };
    JsonObject Args(JsonObject a) { a["tab_id"] = tab; return a; }
    static JsonNode? Data(ToolResult r) { try { return JsonNode.Parse(r.Text)?["data"]; } catch (System.Text.Json.JsonException) { return null; } }

    /// <summary>An outward gesture is refused with a one-time accord token; the task's instruction covers it, so the
    /// agent resends with confirm and the token (the cost of that guard is counted).</summary>
    async Task<ToolResult> Outward(string tool, JsonObject a)
    {
        try { return await Call(tool, Args(a)); }
        catch (ToolError error) when (Regex.Match(error.Message, "\"accord\"\\s*:\\s*\"([^\"]+)\"") is { Success: true } m)
        {
            var again = (JsonObject)a.DeepClone();
            again["confirm"] = true;
            again["accord"] = m.Groups[1].Value;
            return await Call(tool, again);
        }
    }

    public override async Task WarmUpAsync(string url)
    {
        var r = await Call("browser_new_tab", new JsonObject { ["url"] = url }, counted: false);
        int id = Data(r)?["id"]?.GetValue<int>() ?? 0;
        await Call("browser_close_tab", new JsonObject { ["tab_id"] = id }, counted: false);
    }

    public override async Task OpenAsync(string url)
    {
        var r = await Call("browser_new_tab", new JsonObject { ["url"] = url });
        tab = Data(r)?["id"]?.GetValue<int>() ?? throw new ToolError("no tab id: " + r.Text);
        await Call("browser_wait_load", Args([]));
    }

    /// <summary>Its own instruction: a gesture answered with "unsaved" (the page says its change is not saved yet) is
    /// followed by browser_wait_for(saved=True) before the agent calls the task done, reloads or closes.</summary>
    async Task<ToolResult> Saved(ToolResult r)
    {
        if (Data(r)?["unsaved"] is not null) await Call("browser_wait_for", Args(new JsonObject { ["saved"] = true, ["timeout_ms"] = 20000 }));
        return r;
    }

    public override async Task ReloadAsync()
    {
        await Call("browser_reload", Args([]));
        await Call("browser_wait_load", Args([]));
    }

    public override async Task CloseAsync() => await Call("browser_close_tab", Args([]));

    public override async Task ClickAsync(El t)
    {
        try { await Saved(await Outward("browser_click", new JsonObject { ["locator"] = Loc(t) })); }
        catch (ToolError error) when (Regex.IsMatch(error.Message, "covered|intercept|obscur", RegexOptions.IgnoreCase))
        {
            // The same recovery as for every tool: read the page, close the cover with its own button, retry once.
            var snap = (await Call("browser_axtree", Args(new JsonObject { ["mode"] = "snapshot" }))).Text;
            foreach (var name in new[] { "Accept all", "Accept", "Close", "Got it", "Dismiss" })
                if (Regex.IsMatch(snap, $@"button \\?""{Regex.Escape(name)}\\?"""))
                {
                    await Outward("browser_click", new JsonObject { ["locator"] = Loc(new El("button", name)) });
                    await Saved(await Outward("browser_click", new JsonObject { ["locator"] = Loc(t) }));
                    return;
                }
            throw;
        }
    }
    public override async Task RightClickAsync(El t) => await Outward("browser_click", new JsonObject { ["locator"] = Loc(t), ["button"] = "right" });
    public override async Task DoubleClickAsync(El t) => await Outward("browser_click", new JsonObject { ["locator"] = Loc(t), ["click_count"] = 2 });
    public override async Task FillAsync(El t, string v) => await Outward("browser_fill", new JsonObject { ["locator"] = Loc(t), ["value"] = v });
    public override async Task SelectAsync(El t, string o) => await Call("browser_select_option", Args(new JsonObject { ["locator"] = Loc(t), ["text"] = o }));
    public override async Task CheckAsync(El t) => await Call("browser_check", Args(new JsonObject { ["locator"] = Loc(t), ["checked"] = true }));
    public override async Task HoverAsync(El t) => await Call("browser_hover", Args(new JsonObject { ["locator"] = Loc(t) }));
    public override async Task PressAsync(string key) => await Saved(await Outward("browser_press_key", new JsonObject { ["key"] = key }));

    async Task<string> SelectorOf(El t)
    {
        var loc = Loc(t);
        loc["includeHidden"] = true;
        var r = await Call("browser_find", Args(new JsonObject { ["locator"] = loc }));
        var first = (Data(r)?["candidates"] as JsonArray)?.FirstOrDefault() ?? (Data(r)?["elements"] as JsonArray)?.FirstOrDefault();
        string? id = first?["id"]?.ToString();
        return string.IsNullOrEmpty(id) ? throw new ToolError($"{t}: no id to build a selector from: {r.Text}") : "#" + id;
    }

    public override async Task UploadAsync(El t, string file) =>
        await Call("browser_upload", Args(new JsonObject { ["files"] = new JsonArray(file), ["selector"] = await SelectorOf(t) }));

    public override async Task DragAsync(El from, El to) =>
        await Outward("browser_drag_and_drop", new JsonObject { ["from_locator"] = Loc(from), ["to_locator"] = Loc(to) });

    public override async Task DialogAsync(bool accept, string? text = null)
    {
        var a = new JsonObject { ["accept"] = accept };
        if (text is not null) a["prompt_text"] = text;
        await Call("browser_handle_dialog", Args(a));
    }

    public override async Task WaitTextAsync(string text) => await Call("browser_wait_for", Args(new JsonObject { ["text"] = text, ["timeout_ms"] = 10000 }));
    public override async Task<string> ReadTextAsync() => (await Call("browser_export", Args(new JsonObject { ["format"] = "text" }))).Text;
    public override async Task StartNetworkAsync() => await Call("browser_network_record", Args([]));

    public override async Task<string> ResponseBodyAsync(string urlPart)
    {
        var list = await Call("browser_network_requests", Args(new JsonObject { ["filter"] = urlPart }));
        var ids = Regex.Matches(list.Text, "\"(?:request_id|requestId|id)\"\\s*:\\s*\"?([\\w.\\-]+)\"?").Select(m => m.Groups[1].Value).ToList();
        if (ids.Count == 0) throw new ToolError("no request matching " + urlPart);
        try { return (await Call("browser_network_response", Args(new JsonObject { ["request_id"] = ids[^1] }))).Text; }
        catch (ToolError error) when (error.Message.Contains("browser_wait_network_idle"))
        {
            // Its own instruction: wait for the network to go idle, then read again.
            await Call("browser_wait_network_idle", Args([]));
            return (await Call("browser_network_response", Args(new JsonObject { ["request_id"] = ids[^1] }))).Text;
        }
    }

    public override async Task<string> ConsoleAsync() => (await Call("browser_logs", Args([]))).Text;
    public override async Task<string> PdfAsync(string path) => (await Call("browser_pdf", Args(new JsonObject { ["output_path"] = path }))).Text;
    public override async Task<string> ScreenshotAsync(El t, string path) =>
        (await Call("browser_screenshot", Args(new JsonObject { ["selector"] = await SelectorOf(t), ["output_path"] = path }))).Text;

    public override async Task SwitchToNewTabAsync()
    {
        var r = await Call("browser_list_tabs", []);
        var mine = (Data(r) as JsonArray ?? []).Where(x => x?["mine"]?.GetValue<bool>() == true).Select(x => x!["id"]!.GetValue<int>()).Where(id => id != tab).ToList();
        if (mine.Count == 0) throw new ToolError("no new tab of mine: " + r.Text);
        tab = mine.Max();
    }

    public override async Task<string> DownloadAsync(El link, string folder)
    {
        await ClickAsync(link);
        return (await Call("browser_wait_download", Args(new JsonObject { ["timeout_ms"] = 15000 }))).Text;
    }

    public override async Task ScrollAsync(El container) =>
        await Call("browser_scroll", Args(new JsonObject { ["locator"] = Loc(container), ["direction"] = "down" }));

    public override async Task<bool> SeesAsync(El t)
    {
        var r = await Call("browser_find", Args(new JsonObject { ["locator"] = Loc(t) }));
        return (Data(r)?["count"]?.GetValue<int>() ?? 0) > 0;
    }

    public override async Task<string> ValueAsync(El t) => (await Call("browser_find", Args(new JsonObject { ["locator"] = Loc(t) }))).Text;

    public override async Task CleanupAsync()
    {
        try
        {
            var r = await Call("browser_list_tabs", [], counted: false);
            foreach (var x in Data(r) as JsonArray ?? [])
                if (x?["mine"]?.GetValue<bool>() == true)
                    try { await Call("browser_close_tab", new JsonObject { ["tab_id"] = x["id"]!.GetValue<int>() }, counted: false); } catch (ToolError) { }
        }
        catch (ToolError) { }
    }

    protected override Task<string> TakeSnapshotAsync() => throw new NotSupportedException();
    protected override string? RefIn(string line) => null;
}

// ==== Reference-based tools: snapshot, then act on the element's reference =============================================
internal abstract class RefAgent(string key, Rig rig) : Agent(key, rig)
{
    /// <summary>Keeps a snapshot that came back with an action's answer: the agent uses what it already received.</summary>
    protected ToolResult Keep(ToolResult r)
    {
        if (r.Text.Split('\n').Count(l => RefIn(l) is not null) >= 3) snapshot = r.Text;
        else Invalidate();
        return r;
    }

    /// <summary>A generic agent's recovery when the tool reports that something covers the element: close the cover
    /// with its own button, then retry once.</summary>
    protected async Task<T> WithCoverRecovery<T>(Func<Task<T>> act)
    {
        try { return await act(); }
        catch (ToolError error) when (Regex.IsMatch(error.Message, "intercept|obscur|covered|overlay|another element|not clickable|receives the click|would receive|did not become interactive", RegexOptions.IgnoreCase))
        {
            snapshot = await TakeSnapshotAsync();
            foreach (var name in new[] { "Accept all", "Accept", "Close", "Got it", "Dismiss" })
            {
                var cover = new El("button", name);
                if (await TryRef(cover) is { } r) { await ClickRef(cover, r); Invalidate(); return await act(); }
            }
            throw;
        }
    }

    async Task<string?> TryRef(El e) { try { return await RefAsync(e); } catch (ToolError) { return null; } }
    protected abstract Task ClickRef(El e, string r);
}

internal sealed class PlaywrightAgent(Rig rig) : RefAgent("playwright", rig)
{
    protected override bool LooksLikeError(ToolResult r) => r.Text.StartsWith("### Error");
    protected override string? RefIn(string line) => Regex.Match(line, @"\[ref=([a-z0-9]+)\]") is { Success: true } m ? m.Groups[1].Value : null;
    protected override async Task<string> TakeSnapshotAsync() => (await Call("browser_snapshot", [])).Text;

    public override async Task WarmUpAsync(string url) => await Call("browser_navigate", new JsonObject { ["url"] = url }, counted: false);
    string url = "";
    public override async Task OpenAsync(string url) { this.url = url; Keep(await Call("browser_navigate", new JsonObject { ["url"] = url })); }
    // No reload tool: the same address again. A "beforeunload" dialog it reports (the page says a change is not saved
    // yet) is answered "stay", then the agent waits a second and tries again.
    public override async Task ReloadAsync()
    {
        for (int i = 0; i < 15; i++)
        {
            var r = Keep(await Call("browser_navigate", new JsonObject { ["url"] = url }));
            if (!r.Text.Contains("\"beforeunload\" dialog")) return;
            Keep(await Call("browser_handle_dialog", new JsonObject { ["accept"] = false }));
            Keep(await Call("browser_wait_for", new JsonObject { ["time"] = 1 }));
        }
        throw new ToolError("the page kept refusing to be left");
    }
    // Its tab tool closes the current tab when no index is given.
    public override async Task CloseAsync()
    {
        // Its own page by index: "close" alone closes Playwright's current page, which in shared mode can be the
        // person's tab brought to the front by the bench (closing it then ended the shared Chrome mid-run).
        var list = await Call("browser_tabs", new JsonObject { ["action"] = "list" }, counted: false);
        var mine = Regex.Matches(list.Text, @"(?m)^\s*-\s*(\d+):.*$").Where(m => url is not null && m.Value.Contains(url) && !m.Value.Contains("/p/user"))
            .Select(m => int.Parse(m.Groups[1].Value)).ToList();
        await Call("browser_tabs", mine.Count > 0 ? new JsonObject { ["action"] = "close", ["index"] = mine.Max() } : new JsonObject { ["action"] = "close" });
        Invalidate();
    }
    protected override async Task ClickRef(El e, string r) => Keep(await Call("browser_click", new JsonObject { ["element"] = e.ToString(), ["target"] = r }));
    public override Task ClickAsync(El t) => WithCoverRecovery(async () => { await ClickRef(t, await RefAsync(t)); return 0; });
    public override async Task RightClickAsync(El t) => Keep(await Call("browser_click", new JsonObject { ["element"] = t.ToString(), ["target"] = await RefAsync(t), ["button"] = "right" }));
    public override async Task DoubleClickAsync(El t) => Keep(await Call("browser_click", new JsonObject { ["element"] = t.ToString(), ["target"] = await RefAsync(t), ["doubleClick"] = true }));
    public override async Task FillAsync(El t, string v) => Keep(await Call("browser_type", new JsonObject { ["element"] = t.ToString(), ["target"] = await RefAsync(t), ["text"] = v }));
    public override async Task SelectAsync(El t, string o) => Keep(await Call("browser_select_option", new JsonObject { ["element"] = t.ToString(), ["target"] = await RefAsync(t), ["values"] = new JsonArray(o) }));
    public override Task CheckAsync(El t) => ClickAsync(t);
    public override async Task HoverAsync(El t) => Keep(await Call("browser_hover", new JsonObject { ["element"] = t.ToString(), ["target"] = await RefAsync(t) }));
    public override async Task PressAsync(string key) => Keep(await Call("browser_press_key", new JsonObject { ["key"] = key }));

    public override async Task UploadAsync(El t, string file)
    {
        // Its flow: click what opens the file chooser, then answer the chooser.
        await ClickAsync(t);
        Keep(await Call("browser_file_upload", new JsonObject { ["paths"] = new JsonArray(file) }));
    }

    public override async Task DragAsync(El from, El to) => Keep(await Call("browser_drag", new JsonObject
    {
        ["startElement"] = from.ToString(), ["startTarget"] = await RefAsync(from), ["endElement"] = to.ToString(), ["endTarget"] = await RefAsync(to),
    }));

    public override async Task DialogAsync(bool accept, string? text = null)
    {
        var a = new JsonObject { ["accept"] = accept };
        if (text is not null) a["promptText"] = text;
        Keep(await Call("browser_handle_dialog", a));
    }

    public override async Task WaitTextAsync(string text) => Keep(await Call("browser_wait_for", new JsonObject { ["text"] = text, ["time"] = 10 }));
    public override async Task<string> ReadTextAsync() => (snapshot = await TakeSnapshotAsync());

    public override async Task<string> ResponseBodyAsync(string urlPart)
    {
        var list = await Call("browser_network_requests", new JsonObject { ["filter"] = Regex.Escape(urlPart) });
        var numbers = Regex.Matches(list.Text, @"(?m)^\s*(\d+)\.").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        if (numbers.Count == 0) throw new ToolError("no request matching " + urlPart);
        return (await Call("browser_network_request", new JsonObject { ["index"] = numbers[^1], ["part"] = "response-body" })).Text;
    }

    public override async Task<string> ConsoleAsync() => (await Call("browser_console_messages", new JsonObject { ["level"] = "info" })).Text;
    public override async Task<string> PdfAsync(string path) => (await Call("browser_pdf_save", new JsonObject { ["filename"] = path })).Text;
    public override async Task<string> ScreenshotAsync(El t, string path) =>
        (await Call("browser_take_screenshot", new JsonObject { ["element"] = t.ToString(), ["target"] = await RefAsync(t), ["filename"] = path, ["type"] = "png" })).Text;

    public override async Task SwitchToNewTabAsync()
    {
        var list = await Call("browser_tabs", new JsonObject { ["action"] = "list" });
        var indexes = Regex.Matches(list.Text, @"(?m)^\s*-\s*(\d+):").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        if (indexes.Count < 2) throw new ToolError("no new tab: " + list.Text);
        Keep(await Call("browser_tabs", new JsonObject { ["action"] = "select", ["index"] = indexes.Max() }));
    }

    public override async Task<string> DownloadAsync(El link, string folder)
    {
        string r = "";
        await WithCoverRecovery(async () => { var x = await Call("browser_click", new JsonObject { ["element"] = link.ToString(), ["target"] = await RefAsync(link) }); r = x.Text; return 0; });
        Invalidate();
        if (!r.Contains("ownload")) r += (await Call("browser_wait_for", new JsonObject { ["time"] = 2 })).Text;
        return r;
    }

    public override async Task ScrollAsync(El container)
    {
        // No scroll tool: focus the scrollable element and page down, as an agent would.
        await ClickAsync(container);
        await PressAsync("PageDown");
    }

    public override Task<bool> SeesAsync(El t) => InSnapshotAsync(t);
    public override async Task<string> ValueAsync(El t) => (snapshot = await TakeSnapshotAsync());

    public override async Task CleanupAsync()
    {
        try
        {
            var list = await Call("browser_tabs", new JsonObject { ["action"] = "list" }, counted: false);
            var lines = Regex.Matches(list.Text, @"(?m)^\s*-\s*(\d+):.*$").Select(m => (Index: int.Parse(m.Groups[1].Value), Line: m.Value)).ToList();
            foreach (var (index, line) in lines.OrderByDescending(x => x.Index))
                if (index > 0 && !line.Contains("/p/user")) await Call("browser_tabs", new JsonObject { ["action"] = "close", ["index"] = index }, counted: false);
        }
        catch (ToolError) { }
        Invalidate();
    }
}

internal sealed class DevToolsAgent(Rig rig) : RefAgent("devtools", rig)
{
    int page;
    protected override string? RefIn(string line) => Regex.Match(line, @"uid=([\w]+)") is { Success: true } m ? m.Groups[1].Value : null;
    JsonObject P(JsonObject a) { a["pageId"] = page; return a; }
    protected override async Task<string> TakeSnapshotAsync() => (await Call("take_snapshot", P([]))).Text;
    protected override async Task<string?> FullSnapshotAsync() => (await Call("take_snapshot", P(new JsonObject { ["verbose"] = true }))).Text;

    static int? PageIdFor(string listing, string url)
    {
        foreach (var line in listing.Split('\n'))
            if (line.Contains(url) && Regex.Match(line, @"^\s*(\d+):") is { Success: true } m) return int.Parse(m.Groups[1].Value);
        return null;
    }

    public override async Task WarmUpAsync(string url)
    {
        var r = await Call("new_page", new JsonObject { ["url"] = url }, counted: false);
        if (PageIdFor(r.Text, url) is int id) await Call("close_page", new JsonObject { ["pageId"] = id }, counted: false);
    }

    public override async Task OpenAsync(string url)
    {
        var r = await Call("new_page", new JsonObject { ["url"] = url });
        page = PageIdFor(r.Text, url) ?? throw new ToolError("no page id: " + r.Text);
        Invalidate();
    }

    public override async Task ReloadAsync() { await Call("navigate_page", P(new JsonObject { ["type"] = "reload" })); Invalidate(); }
    public override async Task CloseAsync() { await Call("close_page", new JsonObject { ["pageId"] = page }); Invalidate(); }

    protected override async Task ClickRef(El e, string r) => Keep(await Call("click", P(new JsonObject { ["uid"] = r })));
    public override Task ClickAsync(El t) => WithCoverRecovery(async () => { await ClickRef(t, await RefAsync(t)); return 0; });
    public override Task RightClickAsync(El t) => throw new Unsupported("Chrome DevTools MCP's click has no right button");
    public override async Task DoubleClickAsync(El t) => Keep(await Call("click", P(new JsonObject { ["uid"] = await RefAsync(t), ["dblClick"] = true })));
    public override async Task FillAsync(El t, string v) => Keep(await Call("fill", P(new JsonObject { ["uid"] = await RefAsync(t), ["value"] = v })));
    public override Task SelectAsync(El t, string o) => FillAsync(t, o);
    public override Task CheckAsync(El t) => ClickAsync(t);
    public override async Task HoverAsync(El t) => Keep(await Call("hover", P(new JsonObject { ["uid"] = await RefAsync(t) })));
    public override async Task PressAsync(string key) => Keep(await Call("press_key", P(new JsonObject { ["key"] = key })));
    public override async Task UploadAsync(El t, string file) => Keep(await Call("upload_file", P(new JsonObject { ["uid"] = await RefAsync(t), ["filePaths"] = new JsonArray(file) })));
    public override async Task DragAsync(El from, El to) => Keep(await Call("drag", P(new JsonObject { ["from_uid"] = await RefAsync(from), ["to_uid"] = await RefAsync(to) })));

    public override async Task DialogAsync(bool accept, string? text = null)
    {
        var a = P(new JsonObject { ["action"] = accept ? "accept" : "dismiss" });
        if (text is not null) a["promptText"] = text;
        Keep(await Call("handle_dialog", a));
    }

    public override async Task WaitTextAsync(string text) => Keep(await Call("wait_for", P(new JsonObject { ["text"] = new JsonArray(text), ["timeout"] = 10000 })));
    public override async Task<string> ReadTextAsync() => (snapshot = await TakeSnapshotAsync());

    public override async Task<string> ResponseBodyAsync(string urlPart)
    {
        var list = await Call("list_network_requests", P([]));
        var ids = list.Text.Split('\n').Where(l => l.Contains(urlPart)).Select(l => Regex.Match(l, @"reqid=(\d+)")).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).ToList();
        if (ids.Count == 0) throw new ToolError("no request matching " + urlPart);
        return (await Call("get_network_request", P(new JsonObject { ["reqid"] = ids[^1] }))).Text;
    }

    public override async Task<string> ConsoleAsync() => (await Call("list_console_messages", P([]))).Text;
    public override Task<string> PdfAsync(string path) => throw new Unsupported("Chrome DevTools MCP has no PDF tool");
    public override async Task<string> ScreenshotAsync(El t, string path) =>
        (await Call("take_screenshot", P(new JsonObject { ["uid"] = await RefAsync(t), ["filePath"] = path, ["format"] = "png" }))).Text;

    public override async Task SwitchToNewTabAsync()
    {
        var list = await Call("list_pages", []);
        var ids = Regex.Matches(list.Text, @"(?m)^\s*(\d+):").Select(m => int.Parse(m.Groups[1].Value)).Where(id => id != page).ToList();
        if (ids.Count == 0) throw new ToolError("no new page: " + list.Text);
        page = ids.Max();
        Keep(await Call("select_page", new JsonObject { ["pageId"] = page }));
    }

    public override async Task<string> DownloadAsync(El link, string folder)
    {
        // No download tool: the click starts Chrome's own download into the profile's folder.
        await ClickAsync(link);
        return "";
    }

    public override async Task ScrollAsync(El container)
    {
        await ClickAsync(container);
        await PressAsync("PageDown");
    }

    public override Task<bool> SeesAsync(El t) => InSnapshotAsync(t);
    public override async Task<string> ValueAsync(El t) => (snapshot = await TakeSnapshotAsync());

    public override async Task CleanupAsync()
    {
        try
        {
            var list = await Call("list_pages", [], counted: false);
            foreach (var line in list.Text.Split('\n'))
                if (Regex.Match(line, @"^\s*(\d+):") is { Success: true } m && !line.Contains("/p/user") && !line.Contains("about:blank"))
                    try { await Call("close_page", new JsonObject { ["pageId"] = int.Parse(m.Groups[1].Value) }, counted: false); } catch (ToolError) { }
        }
        catch (ToolError) { }
        Invalidate();
    }
}

internal sealed class AgentBrowserAgent(Rig rig) : RefAgent("agent", rig)
{
    protected override string? RefIn(string line) => Regex.Match(line, @"[\[ ,]ref=(e\d+)\]") is { Success: true } m ? "@" + m.Groups[1].Value : null;
    protected override async Task<string> TakeSnapshotAsync() => (await Call("agent_browser_snapshot", new JsonObject { ["interactive"] = true })).Text;
    protected override async Task<string?> FullSnapshotAsync() => (await Call("agent_browser_snapshot", new JsonObject { ["interactive"] = false })).Text;

    public override async Task WarmUpAsync(string url) => await Call("agent_browser_open", new JsonObject { ["url"] = url }, counted: false);
    public override async Task OpenAsync(string url) => Keep(await Call("agent_browser_open", new JsonObject { ["url"] = url }));
    // A reload that gets no answer: the agent asks whether a dialog is open, answers a "beforeunload" one "stay" (the
    // page says a change is not saved yet), waits a second and reloads again.
    public override async Task ReloadAsync()
    {
        try { Keep(await Call("agent_browser_reload", [])); }
        catch (ToolError)
        {
            var status = await Call("agent_browser_dialog_status", []);
            if (!status.Text.Contains("beforeunload", StringComparison.OrdinalIgnoreCase)) throw;
            Keep(await Call("agent_browser_dialog_dismiss", []));
            await Call("agent_browser_wait_ms", new JsonObject { ["ms"] = 1000 });
            Keep(await Call("agent_browser_reload", []));
        }
    }
    // Its tab tool closes the current tab when no tab is given.
    public override async Task CloseAsync() { await Call("agent_browser_tab_close", []); Invalidate(); }
    protected override async Task ClickRef(El e, string r) => Keep(await Call("agent_browser_click", new JsonObject { ["selector"] = r }));
    public override Task ClickAsync(El t) => WithCoverRecovery(async () => { await ClickRef(t, await RefAsync(t)); return 0; });
    public override async Task RightClickAsync(El t) => Keep(await Call("agent_browser_click", new JsonObject { ["selector"] = await RefAsync(t), ["button"] = "right" }));
    public override async Task DoubleClickAsync(El t) => Keep(await Call("agent_browser_dblclick", new JsonObject { ["selector"] = await RefAsync(t) }));
    public override async Task FillAsync(El t, string v)
    {
        string selector;
        try { selector = await RefAsync(t); }
        catch (ToolError error) when (error.Message.Contains("not found in the snapshot"))
        {
            // In the tree without a reference (a date input): its semantic locator, by label.
            Keep(await Call("agent_browser_find", new JsonObject { ["locator"] = "label", ["value"] = t.Name, ["action"] = "fill", ["text"] = v }));
            return;
        }
        Keep(await Call("agent_browser_fill", new JsonObject { ["selector"] = selector, ["text"] = v }));
    }
    public override async Task SelectAsync(El t, string o) => Keep(await Call("agent_browser_select", new JsonObject { ["selector"] = await RefAsync(t), ["values"] = new JsonArray(o) }));
    public override async Task CheckAsync(El t) => Keep(await Call("agent_browser_check", new JsonObject { ["selector"] = await RefAsync(t) }));
    public override async Task HoverAsync(El t) => Keep(await Call("agent_browser_hover", new JsonObject { ["selector"] = await RefAsync(t) }));
    public override async Task PressAsync(string key) => Keep(await Call("agent_browser_press", new JsonObject { ["key"] = key }));

    public override async Task UploadAsync(El t, string file)
    {
        string selector;
        try { selector = await RefAsync(t); }
        catch (ToolError) { selector = "input[type=file]"; } // a hidden input is not in the snapshot: the agent's usual guess
        try { Keep(await Call("agent_browser_upload", new JsonObject { ["selector"] = selector, ["files"] = new JsonArray(file) })); }
        catch (ToolError error) when (error.Message.Contains("not_file_input") && selector != "input[type=file]")
        {
            // Its error says the button is not the input: the agent targets the file input itself.
            Keep(await Call("agent_browser_upload", new JsonObject { ["selector"] = "input[type=file]", ["files"] = new JsonArray(file) }));
        }
    }

    public override async Task DragAsync(El from, El to) => Keep(await Call("agent_browser_drag", new JsonObject { ["source"] = await RefAsync(from), ["target"] = await RefAsync(to) }));

    public override async Task DialogAsync(bool accept, string? text = null)
    {
        if (accept) Keep(await Call("agent_browser_dialog_accept", text is null ? [] : new JsonObject { ["text"] = text }));
        else Keep(await Call("agent_browser_dialog_dismiss", []));
    }

    public override async Task WaitTextAsync(string text) => Keep(await Call("agent_browser_wait_for_text", new JsonObject { ["text"] = text, ["waitTimeoutMs"] = 10000 }));
    public override async Task<string> ReadTextAsync() => (await Call("agent_browser_get_text", new JsonObject { ["selector"] = "body" })).Text;

    public override async Task<string> ResponseBodyAsync(string urlPart)
    {
        var list = await Call("agent_browser_network_requests", new JsonObject { ["filter"] = urlPart });
        var ids = Regex.Matches(list.Text, "\"(?:requestId|id)\"\\s*:\\s*\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        if (ids.Count == 0) throw new ToolError("no request matching " + urlPart);
        return (await Call("agent_browser_network_request", new JsonObject { ["requestId"] = ids[^1] })).Text;
    }

    public override async Task<string> ConsoleAsync() => (await Call("agent_browser_console", [])).Text;
    public override async Task<string> PdfAsync(string path) => (await Call("agent_browser_pdf", new JsonObject { ["path"] = path })).Text;
    public override async Task<string> ScreenshotAsync(El t, string path)
    {
        string selector;
        try { selector = await RefAsync(t); }
        catch (ToolError error) when (error.Message.Contains("not found in the snapshot")) { selector = $"[aria-label=\"{t.Name}\"]"; } // shown without a reference: a CSS selector
        return (await Call("agent_browser_screenshot", new JsonObject { ["selector"] = selector, ["path"] = path })).Text;
    }

    public override async Task SwitchToNewTabAsync()
    {
        var list = await Call("agent_browser_tab_list", []);
        var ids = Regex.Matches(list.Text, @"\bt(\d+)\b").Select(m => int.Parse(m.Groups[1].Value)).Distinct().ToList();
        if (ids.Count < 2) throw new ToolError("no new tab: " + list.Text);
        Keep(await Call("agent_browser_tab_switch", new JsonObject { ["tab"] = "t" + ids.Max() }));
    }

    public override async Task<string> DownloadAsync(El link, string folder)
    {
        string path = Path.Join(folder, "download.csv");
        try { return (await Call("agent_browser_download", new JsonObject { ["selector"] = await RefAsync(link), ["path"] = path })).Text; }
        catch (ToolError)
        {
            // Its other documented way: click, then wait for the download.
            await ClickAsync(link);
            return (await Call("agent_browser_wait_for_download", new JsonObject { ["path"] = path, ["waitTimeoutMs"] = 15000 })).Text;
        }
    }

    public override async Task ScrollAsync(El container) =>
        Keep(await Call("agent_browser_scroll", new JsonObject { ["selector"] = await RefAsync(container), ["direction"] = "down", ["amount"] = 250 })); // less than the panel's height: no row skipped

    public override Task<bool> SeesAsync(El t) => InSnapshotAsync(t);
    public override async Task<string> ValueAsync(El t) => (await Call("agent_browser_get_value", new JsonObject { ["selector"] = await RefAsync(t) })).Text;

    public override async Task CleanupAsync()
    {
        try
        {
            var list = await Call("agent_browser_tab_list", [], counted: false);
            var ids = Regex.Matches(list.Text, @"\bt(\d+)\b").Select(m => int.Parse(m.Groups[1].Value)).Distinct().OrderByDescending(x => x).ToList();
            foreach (var line in list.Text.Split('\n'))
                if (Regex.Match(line, @"\bt(\d+)\b") is { Success: true } m && int.Parse(m.Groups[1].Value) != ids.Min() && !line.Contains("/p/user") && !line.Contains("My mail"))
                    try { await Call("agent_browser_tab_close", new JsonObject { ["tab"] = "t" + m.Groups[1].Value }, counted: false); } catch (ToolError) { }
        }
        catch (ToolError) { }
        Invalidate();
    }
}

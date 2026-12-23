// The adapters. Each uses only its own tool's documented tools; no tool's script evaluation is ever used to act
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

    /// <summary>Its own instruction: outside Gmail no gesture answers "unsaved" (2.46.6), so the agent asks for itself,
    /// with browser_wait_for(saved=True), before the reload or the close that would lose a change that matters. Only the
    /// persistence tasks reload or close, always after such a change.</summary>
    async Task WaitSaved() => await Call("browser_wait_for", Args(new JsonObject { ["saved"] = true, ["timeout_ms"] = 20000 }));

    public override async Task ReloadAsync()
    {
        await WaitSaved();
        await Call("browser_reload", Args([]));
        await Call("browser_wait_load", Args([]));
    }

    public override async Task CloseAsync()
    {
        await WaitSaved();
        await Call("browser_close_tab", Args([]));
    }

    public override async Task ClickAsync(El t)
    {
        try { await Outward("browser_click", new JsonObject { ["locator"] = Loc(t) }); }
        catch (ToolError error) when (Regex.IsMatch(error.Message, "covered|intercept|obscur", RegexOptions.IgnoreCase))
        {
            // The same recovery as for every tool: read the page, close the cover with its own button, retry once.
            var snap = (await Call("browser_axtree", Args(new JsonObject { ["mode"] = "snapshot" }))).Text;
            foreach (var name in new[] { "Accept all", "Accept", "Close", "Got it", "Dismiss" })
                if (Regex.IsMatch(snap, $@"button \\?""{Regex.Escape(name)}\\?"""))
                {
                    await Outward("browser_click", new JsonObject { ["locator"] = Loc(new El("button", name)) });
                    await Outward("browser_click", new JsonObject { ["locator"] = Loc(t) });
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
    public override async Task PressAsync(string key) => await Outward("browser_press_key", new JsonObject { ["key"] = key });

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

// ==== Playwriter: one `execute` tool running Playwright code in its relay session ========================================
// The minimal Playwright code per verb, as its own prompt tells an agent to write it: its own tab in `state.page`
// (context.newPage), role/label locators, locator actions; never page.evaluate (the page's script).
internal sealed class PlaywriterAgent(Rig rig) : Agent("playwriter", rig)
{
    static string J(string s) => System.Text.Json.JsonSerializer.Serialize(s);

    /// <summary>The element as Playwright code: by role and name, or by label for a date input (it has no role). In the
    /// page, or in the frame that holds it (Playwright locators do not cross frames: the agent looks in each frame).</summary>
    static string L(El e)
    {
        string exact = e.Exact ? "true" : "false";
        string by = e.Role.Contains("Date") ? $"getByLabel({J(e.Name)}, {{ exact: {exact} }})" : $"getByRole({J(e.AriaRole)}, {{ name: {J(e.Name)}, exact: {exact} }})";
        return $"(await (async () => {{ for (const f of state.page.frames()) {{ const l = f.{by}; if (await l.count()) return l.first() }} return state.page.{by} }})())";
    }

    protected override bool LooksLikeError(ToolResult r) => r.Text.StartsWith("Error") || r.Text.Contains("Error executing code");

    Task<ToolResult> Exec(string code, int timeout = 0, bool counted = true)
    {
        var a = new JsonObject { ["code"] = code };
        if (timeout > 0) a["timeout"] = timeout;
        return Call("execute", a, counted, timeout > 0 ? timeout / 1000.0 + 30 : 60);
    }

    (bool Accept, string? Text)? dialog;
    public override void ExpectDialog(bool accept, string? text) => dialog = (accept, text);

    public override async Task WarmUpAsync(string url)
    {
        await Exec($"state.page = await context.newPage(); await state.page.goto({J(url)}, {{ waitUntil: 'domcontentloaded' }}); await state.page.close()", counted: false);
    }

    public override async Task OpenAsync(string url) =>
        await Exec($"state.page = await context.newPage({{ idleTimeoutMs: 10 * 60_000 }}); await state.page.goto({J(url)}, {{ waitUntil: 'domcontentloaded' }})");

    public override async Task ReloadAsync() => await Exec("await state.page.reload({ waitUntil: 'domcontentloaded' })");
    public override async Task CloseAsync() => await Exec("await state.page.close()");

    public override async Task ClickAsync(El t)
    {
        string prefix = "";
        if (dialog is { } d)
        {
            // Its documented flow: the dialog's answer is registered, then the click.
            prefix = d.Accept ? $"state.page.once('dialog', d => d.accept({(d.Text is null ? "" : J(d.Text))})); " : "state.page.once('dialog', d => d.dismiss()); ";
        }
        try { await Exec(prefix + $"await {L(t)}.click()"); }
        catch (ToolError error) when (Regex.IsMatch(error.Message, "intercepts pointer events|timed out|Timeout", RegexOptions.IgnoreCase))
        {
            // Its own advice: a click that times out is blocked by something; snapshot to find it, dismiss it, click again.
            var snap = (await Exec("console.log(await snapshot({ page: state.page, search: /dialog|cookie|accept|close|dismiss|got it/i }))")).Text;
            foreach (var name in new[] { "Accept all", "Accept", "Close", "Got it", "Dismiss" })
                if (Regex.IsMatch(snap, $@"button ""{Regex.Escape(name)}"""))
                {
                    await Exec($"await state.page.getByRole('button', {{ name: {J(name)}, exact: true }}).click()");
                    await Exec(prefix + $"await {L(t)}.click()");
                    return;
                }
            throw;
        }
    }

    public override async Task RightClickAsync(El t) => await Exec($"await {L(t)}.click({{ button: 'right' }})");
    public override async Task DoubleClickAsync(El t) => await Exec($"await {L(t)}.dblclick()");
    // Its rule in extension mode: click the field immediately before typing into it.
    public override async Task FillAsync(El t, string v) => await Exec($"const l = {L(t)}; await l.click(); await l.fill({J(v)})");
    public override async Task SelectAsync(El t, string o) => await Exec($"await {L(t)}.selectOption({{ label: {J(o)} }})");
    public override async Task CheckAsync(El t) => await Exec($"await {L(t)}.check()");
    public override async Task HoverAsync(El t) => await Exec($"await {L(t)}.hover()");
    public override async Task PressAsync(string key) => await Exec($"await state.page.keyboard.press({J(key)})");
    // Its advice for uploads: the file input itself.
    public override async Task UploadAsync(El t, string file) => await Exec($"await state.page.locator('input[type=\"file\"]').first().setInputFiles({J(file)})");
    public override async Task DragAsync(El from, El to) => await Exec($"await {L(from)}.dragTo({L(to)})");

    public override async Task DialogAsync(bool accept, string? text = null)
    {
        // Answered by the handler registered with the click; nothing is left to answer.
        if (dialog is not null) { dialog = null; return; }
        throw new ToolError("no dialog handler was registered before the click");
    }

    public override async Task WaitTextAsync(string text) => await Exec($"await state.page.getByText({J(text)}).first().waitFor({{ timeout: 10000 }})", 15000);
    // It cuts an answer over 10,000 characters in the middle ("[N characters of logs omitted]"): the agent reads the
    // text it kept in `state` again, part by part.
    public override async Task<string> ReadTextAsync()
    {
        string text = (await Exec("state.text = await state.page.locator('body').innerText(); console.log(state.text)")).Text;
        if (!text.Contains("characters of logs omitted")) return text;
        var parts = new System.Text.StringBuilder();
        for (int from = 0, i = 0; i < 20; i++, from += 9000)
        {
            string part = (await Exec($"console.log(state.text.length > {from} ? state.text.slice({from}, {from + 9000}) : '(end)')")).Text;
            if (part.Contains("(end)")) break;
            parts.Append(part);
        }
        return parts.ToString();
    }

    // Its network advice: collect the responses in `state` with page.on('response'), read the body afterwards.
    public override async Task StartNetworkAsync() => await Exec("state.responses = []; state.page.on('response', r => state.responses.push(r))");
    public override async Task<string> ResponseBodyAsync(string urlPart) =>
        (await Exec($"const r = state.responses.filter(r => r.url().includes({J(urlPart)})).at(-1); console.log(r ? await r.text() : 'no response')")).Text;

    public override async Task<string> ConsoleAsync() => (await Exec("console.log(await getLatestLogs({ page: state.page }))")).Text;
    public override async Task<string> PdfAsync(string path) => (await Exec($"await state.page.pdf({{ path: {J(path)} }}); console.log('saved')")).Text;
    public override async Task<string> ScreenshotAsync(El t, string path) => (await Exec($"await {L(t)}.screenshot({{ path: {J(path)}, scale: 'css' }}); console.log('saved')")).Text;

    // Its popups and target=_blank tabs land in context.pages() (its next answer says which index): the agent takes the
    // page that is not its own, waiting for it to be there.
    public override async Task SwitchToNewTabAsync() => await Exec(
        "const old = state.page; for (let i = 0; i < 50 && !context.pages().some(p => p !== old); i++) await new Promise(r => setTimeout(r, 100)); " +
        "state.page = context.pages().filter(p => p !== old).at(-1) ?? old; await state.page.waitForLoadState('domcontentloaded'); console.log(state.page.url())");

    public override async Task<string> DownloadAsync(El link, string folder) =>
        (await Exec($"const [d] = await Promise.all([state.page.waitForEvent('download'), {L(link)}.click()]); const p = {J(folder + Path.DirectorySeparatorChar)} + d.suggestedFilename(); await d.saveAs(p); console.log(p)", 20000)).Text;

    // Its scroll advice for a container: the mouse over it, then the wheel (less than the panel's height: no row skipped).
    public override async Task ScrollAsync(El container) => await Exec($"await {L(container)}.hover(); await state.page.mouse.wheel(0, 250)");

    public override async Task<bool> SeesAsync(El t) =>
        Regex.Match((await Exec($"console.log(await {L(t)}.count())")).Text, @"\d+") is { Success: true } m && int.Parse(m.Value) > 0;
    public override async Task<string> ValueAsync(El t) => (await Exec($"console.log(await {L(t)}.inputValue())")).Text;

    public override async Task CleanupAsync()
    {
        dialog = null;
        // Only the session's own tabs (context.pages() holds no other), never the browser's last one.
        try { await Exec("for (const p of context.pages()) if (!p.url().includes('/p/user')) await p.close().catch(() => {})", counted: false); }
        catch (ToolError) { }
    }

    protected override Task<string> TakeSnapshotAsync() => throw new NotSupportedException();
    protected override string? RefIn(string line) => null;
}

// ==== browser-use: one `browser_exec` tool running Python with the browser-harness helpers (no language model) ==========
// Its documented page workflow: the accessibility tree (cdp("Accessibility.getFullAXTree")) for role and name, the box
// center (DOM.getContentQuads) for click_at_xy, raw CDP for the rest; never js() (the page's script) to act or to read.
// The few lines an agent writes once for that workflow (its skill puts them in agent_helpers.py) are defined at warm-up.
// Every gesture runs inside focus emulation (its skill's advice for a focus-gated page): on the bench's invisible desktop
// its mouse and key events into a background tab are dropped without it, and it never brings a tab to the front.
internal sealed class BrowserUseAgent(Rig rig) : Agent("browseruse", rig)
{
    static string J(string s) => System.Text.Json.JsonSerializer.Serialize(s);
    static string E(El e) => $"{J(e.Role)}, {J(e.Name)}, {(e.Exact ? "True" : "False")}";

    const string Helpers = """
        import base64 as _b64, time as _time
        from contextlib import contextmanager as _contextmanager
        _bench_sessions = []
        @_contextmanager
        def _bench_focused():
            # its advice for a focus-gated page: focus emulation around the step, never the tab brought to the front
            cdp('Emulation.setFocusEmulationEnabled', enabled=True)
            try: yield
            finally: cdp('Emulation.setFocusEmulationEnabled', enabled=False)
        def _bench_norm(s): return ' '.join(str(s or '').split()).lower()
        def _bench_frames():
            # every frame of the current tab: (session, frameId, x and y offset of its viewport); out-of-process ones attached
            for s in _bench_sessions:
                try: cdp('Target.detachFromTarget', sessionId=s)
                except Exception: pass
            _bench_sessions.clear()
            iframes = [t['targetId'] for t in cdp('Target.getTargets')['targetInfos'] if t['type'] == 'iframe']
            out, seen = [], set()
            def visit(sid, ox, oy):
                tree = cdp('Page.getFrameTree', session_id=sid)['frameTree']
                root, stack = tree['frame']['id'], [tree]
                while stack:
                    n = stack.pop(); stack.extend(n.get('childFrames', []))
                    if n['frame']['id'] == root or n['frame']['id'] not in iframes: out.append((sid, n['frame']['id'], ox, oy))
                for tid in iframes:
                    if tid in seen: continue
                    try: owner = cdp('DOM.getFrameOwner', session_id=sid, frameId=tid)['backendNodeId']
                    except Exception: continue
                    seen.add(tid)
                    q = cdp('DOM.getBoxModel', session_id=sid, backendNodeId=owner)['model']['content']
                    child = cdp('Target.attachToTarget', targetId=tid, flatten=True)['sessionId']
                    _bench_sessions.append(child)
                    visit(child, ox + q[0], oy + q[1])
            visit(None, 0, 0)
            return out
        def _bench_nodes():
            for sid, fid, ox, oy in _bench_frames():
                try: nodes = cdp('Accessibility.getFullAXTree', session_id=sid, frameId=fid)['nodes']
                except Exception: continue
                for n in nodes:
                    if not n.get('ignored'): yield sid, ox, oy, n
        def _bench_find(role, name, exact=True):
            roles, want, exacts, looses = [r.lower() for r in role.split('|')], _bench_norm(name), [], []
            for sid, ox, oy, n in _bench_nodes():
                if not n.get('backendDOMNodeId') or str((n.get('role') or {}).get('value', '')).lower() not in roles: continue
                got = _bench_norm((n.get('name') or {}).get('value', ''))
                disabled = any(p.get('name') == 'disabled' and (p.get('value') or {}).get('value') for p in n.get('properties', []))
                hit = (sid, n['backendDOMNodeId'], ox, oy, disabled)
                if got == want: exacts.append(hit)
                elif not exact and want in got: looses.append(hit)
            return exacts or looses
        def _bench_el(role, name, exact=True, timeout=10.0):
            end = _time.time() + timeout
            while True:
                hits = _bench_find(role, name, exact)
                ready = [h for h in hits if not h[4]]
                if ready: return ready[0]
                if _time.time() > end: raise RuntimeError(f'{role} {name!r} ' + ('stays disabled' if hits else 'is not in the accessibility tree'))
                _time.sleep(0.25)
        def _bench_xy(h):
            sid, b, ox, oy = h[:4]
            try: cdp('DOM.scrollIntoViewIfNeeded', session_id=sid, backendNodeId=b)
            except Exception: pass
            q = cdp('DOM.getContentQuads', session_id=sid, backendNodeId=b)['quads'][0]
            return ox + sum(q[0::2]) / 4, oy + sum(q[1::2]) / 4
        def _bench_text():
            return '\n'.join(str(n['name']['value']) for sid, ox, oy, n in _bench_nodes() if (n.get('role') or {}).get('value') == 'StaticText' and (n.get('name') or {}).get('value'))
        def _bench_type(text):
            sa = {'key': 'a', 'code': 'KeyA', 'modifiers': 2, 'windowsVirtualKeyCode': 65, 'nativeVirtualKeyCode': 65}
            cdp('Input.dispatchKeyEvent', type='rawKeyDown', commands=['SelectAll'], **sa)
            cdp('Input.dispatchKeyEvent', type='keyUp', **sa)
            press_key('Backspace')
            for ch in text: press_key(ch)
        """;

    protected override bool LooksLikeError(ToolResult r) => r.Text.StartsWith("Traceback") || r.Text.Contains("\nTraceback");

    Task<ToolResult> Exec(string code, bool counted = true) => Call("browser_exec", new JsonObject { ["code"] = code }, counted, 70);

    (bool Accept, string? Text)? dialog;
    public override void ExpectDialog(bool accept, string? text) => dialog = (accept, text);

    public override async Task WarmUpAsync(string url)
    {
        await Exec(Helpers.Replace("\r\n", "\n"), counted: false);
        await Exec($"new_tab({J(url)}); wait_for_load(); close_tab()", counted: false);
    }

    public override async Task OpenAsync(string url) => await Exec($"new_tab({J(url)}); wait_for_load()");

    // Its advice for beforeunload: after the navigation, a dialog page_info() reports is answered (accept = leave).
    public override async Task ReloadAsync() =>
        await Exec("cdp('Page.reload')\ninfo = page_info()\nif 'dialog' in info:\n    print(info)\n    cdp('Page.handleJavaScriptDialog', accept=True)\nwait_for_load()");

    public override async Task CloseAsync() => await Exec("close_tab()");

    public override async Task ClickAsync(El t)
    {
        if (dialog is not null)
        {
            // A dialog is expected: page_info() says it is there. Focus emulation is turned off once it is answered (a
            // CDP call to the page waits while the dialog is open).
            await Exec($"x, y = _bench_xy(_bench_el({E(t)}))\ncdp('Emulation.setFocusEmulationEnabled', enabled=True)\ntry:\n    click_at_xy(x, y)\nexcept Exception as e:\n    print(e)\nprint(page_info())");
            return;
        }
        await Exec($"x, y = _bench_xy(_bench_el({E(t)}))\nwith _bench_focused(): click_at_xy(x, y)");
    }

    public override async Task RightClickAsync(El t) => await Exec($"x, y = _bench_xy(_bench_el({E(t)}))\nwith _bench_focused(): click_at_xy(x, y, button='right')");
    public override async Task DoubleClickAsync(El t) => await Exec($"x, y = _bench_xy(_bench_el({E(t)}))\nwith _bench_focused(): click_at_xy(x, y, clicks=2)");
    public override async Task FillAsync(El t, string v) => await Exec($"x, y = _bench_xy(_bench_el({E(t)}))\nwith _bench_focused(): click_at_xy(x, y); _bench_type({J(v)})");
    // A native select opens a popup CDP cannot reach: focus it and type the option's label (the select's type-ahead).
    public override async Task SelectAsync(El t, string o) =>
        await Exec($"h = _bench_el({E(t)})\nwith _bench_focused():\n    cdp('DOM.focus', session_id=h[0], backendNodeId=h[1])\n    for ch in {J(o)}: press_key(ch)");
    public override Task CheckAsync(El t) => ClickAsync(t);
    public override async Task HoverAsync(El t) => await Exec($"x, y = _bench_xy(_bench_el({E(t)}))\nwith _bench_focused(): cdp('Input.dispatchMouseEvent', type='mouseMoved', x=x, y=y)");

    public override async Task PressAsync(string key)
    {
        var parts = key.Split('+');
        int modifiers = parts[..^1].Sum(m => m switch { "Alt" => 1, "Control" => 2, "Meta" => 4, "Shift" => 8, _ => 0 });
        await Exec($"with _bench_focused(): press_key({J(parts[^1])}, modifiers={modifiers})");
    }

    // Its upload helper takes the AX tree's node; a hidden input is not in the tree: the file input by CSS selector.
    public override async Task UploadAsync(El t, string file) =>
        await Exec($"try:\n    upload_file(_bench_el({E(t)}, timeout=2)[1], {J(file)})\nexcept Exception as e:\n    print(e)\n    upload_file('input[type=file]', {J(file)})");

    public override async Task DragAsync(El from, El to) => await Exec(
        $"ax, ay = _bench_xy(_bench_el({E(from)})); bx, by = _bench_xy(_bench_el({E(to)}))\n" +
        "with _bench_focused():\n" +
        "    cdp('Input.dispatchMouseEvent', type='mouseMoved', x=ax, y=ay)\n" +
        "    cdp('Input.dispatchMouseEvent', type='mousePressed', x=ax, y=ay, button='left', clickCount=1)\n" +
        "    for i in range(1, 11): cdp('Input.dispatchMouseEvent', type='mouseMoved', x=ax + (bx - ax) * i / 10, y=ay + (by - ay) * i / 10, button='left', buttons=1)\n" +
        "    cdp('Input.dispatchMouseEvent', type='mouseReleased', x=bx, y=by, button='left', clickCount=1)");

    public override async Task DialogAsync(bool accept, string? text = null)
    {
        dialog = null;
        await Exec($"cdp('Page.handleJavaScriptDialog', accept={(accept ? "True" : "False")}{(text is null ? "" : ", promptText=" + J(text))}); cdp('Emulation.setFocusEmulationEnabled', enabled=False)");
    }

    public override async Task WaitTextAsync(string text) =>
        await Exec($"end = _time.time() + 10\nwhile {J(text)} not in _bench_text():\n    if _time.time() > end: raise TimeoutError('text never appeared')\n    _time.sleep(0.25)");

    public override async Task<string> ReadTextAsync() => (await Exec("print(_bench_text())")).Text;

    // The daemon enables Network on its tabs: the responses are in its event buffer (drain_events()), the body by CDP.
    public override async Task<string> ResponseBodyAsync(string urlPart) => (await Exec(
        $"hits = [e for e in drain_events() if e['method'] == 'Network.responseReceived' and {J(urlPart)} in e['params']['response']['url']]\n" +
        "print(cdp('Network.getResponseBody', session_id=hits[-1].get('session_id'), requestId=hits[-1]['params']['requestId'])['body'] if hits else 'no response')")).Text;

    public override async Task<string> ConsoleAsync() => (await Exec(
        "for e in drain_events():\n" +
        "    if e['method'] == 'Runtime.consoleAPICalled': print(e['params']['type'], ' '.join(str(a.get('value', a.get('description', ''))) for a in e['params']['args']))\n" +
        "    elif e['method'] == 'Runtime.exceptionThrown': print('exception', e['params']['exceptionDetails'].get('text'))")).Text;

    public override async Task<string> PdfAsync(string path) =>
        (await Exec($"open({J(path)}, 'wb').write(_b64.b64decode(cdp('Page.printToPDF', _response_timeout=30)['data'])); print('saved')")).Text;

    public override async Task<string> ScreenshotAsync(El t, string path) => (await Exec(
        $"h = _bench_el({E(t)}); _bench_xy(h); q = cdp('DOM.getBoxModel', session_id=h[0], backendNodeId=h[1])['model']['border']\n" +
        "clip = {'x': h[2] + min(q[0::2]), 'y': h[3] + min(q[1::2]), 'width': max(q[0::2]) - min(q[0::2]), 'height': max(q[1::2]) - min(q[1::2]), 'scale': 1}\n" +
        $"open({J(path)}, 'wb').write(_b64.b64decode(cdp('Page.captureScreenshot', format='png', clip=clip)['data'])); print('saved')")).Text;

    // Its tab list says whose each tab is: the agent takes the new one its page opened.
    public override async Task SwitchToNewTabAsync() => await Exec(
        "cur = current_tab()['targetId']\n" +
        "tabs = [t for t in list_tabs(include_chrome=False) if t['targetId'] != cur and t['owner'] != 'taken' and '/p/user' not in t['url'] and t['url'] not in ('', 'about:blank')]\n" +
        "mine = [t for t in tabs if t['owner'] == 'you'] or tabs\n" +
        "switch_tab(mine[-1]); wait_for_load(); print(current_tab()['url'])");

    // The click starts Chrome's own download into the profile's folder; the agent waits for its progress event.
    public override async Task<string> DownloadAsync(El link, string folder) => (await Exec(
        $"x, y = _bench_xy(_bench_el({E(link)}))\nwith _bench_focused(): click_at_xy(x, y)\n" +
        "end, done = _time.time() + 10, None\n" +
        "while done is None and _time.time() < end:\n" +
        "    done = next((e for e in drain_events() if e['method'].endswith('downloadProgress') and e['params'].get('state') == 'completed'), None)\n" +
        "    _time.sleep(0.2)\n" +
        "print('download completed' if done else 'no download event')")).Text;

    // Its scroll helper over the container (inside focus emulation, as every gesture here).
    public override async Task ScrollAsync(El container) => await Exec(
        $"x, y = _bench_xy(_bench_el({E(container)}))\n" +
        "with _bench_focused(): scroll(x, y, dy=250)");

    public override async Task<bool> SeesAsync(El t) => (await Exec($"print(bool(_bench_find({E(t)})))")).Text.StartsWith("True");
    public override async Task<string> ValueAsync(El t) => (await Exec("print(_bench_text())")).Text;

    public override async Task CleanupAsync()
    {
        dialog = null;
        try { await Exec("release_tabs()", counted: false); } catch (ToolError) { }
    }

    protected override Task<string> TakeSnapshotAsync() => throw new NotSupportedException();
    protected override string? RefIn(string line) => null;
}

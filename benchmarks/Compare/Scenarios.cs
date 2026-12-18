// The scenarios: what the agent is asked, the steps it takes through the verbs, and how the page judges the effect.
using System.Text.Json.Nodes;

namespace NexusBrowserCompare;

internal sealed class Trial
{
    public required string T { get; init; }
    public required Fixture Fixture { get; init; }
    public required Agent Agent { get; init; }
    public required string Dir { get; init; }
    /// <summary>The tool's whole folder (downloads and output folders included), searched for saved files.</summary>
    public required string RigDir { get; init; }
    public required DateTime Started { get; init; }
    /// <summary>What the agent read back from the tool (answers of reading tasks are judged on it).</summary>
    public string Answer { get; set; } = "";
    public string Url(string page) => $"{Fixture.Origin}/p/{page}?t={T}";
    public string N(string purpose) => Nonce.For(T, purpose);
    public List<JsonObject> Events => Fixture.Events(T);

    public int TrustedClicks(string id) => Events.Count(e => e["k"]?.ToString() == "click" && e["id"]?.ToString() == id && e["trusted"]?.GetValue<bool>() == true);
    public int AnyClicks(string id) => Events.Count(e => e["k"]?.ToString() == "click" && e["id"]?.ToString() == id);
    public JsonObject? Last(string kind, string? id = null) =>
        Events.LastOrDefault(e => e["k"]?.ToString() == kind && (id is null || e["id"]?.ToString() == id));
    public string? LastValue(string id) => Last("value", id)?["v"]?.ToString();
}

internal sealed record Verdict(bool Ok, string Detail)
{
    public static Verdict Of(bool ok, string detail) => new(ok, detail);
}

internal sealed record Scenario(string Id, string Category, string Task, Func<Trial, Task> Run, Func<Trial, Verdict> Judge);

internal static class Scenarios
{
    static El B(string name) => new("button", name);
    static El Tb(string name) => new("textbox", name);

    static Verdict ClickedOnce(Trial t, string id, params string[] forbidden)
    {
        int trusted = t.TrustedClicks(id), any = t.AnyClicks(id);
        var wrong = forbidden.Where(f => t.AnyClicks(f) > 0).ToList();
        bool ok = trusted == 1 && any == 1 && wrong.Count == 0;
        return Verdict.Of(ok, $"{id}: {trusted} trusted / {any} clicks" + (wrong.Count > 0 ? $"; clicked instead: {string.Join(',', wrong)}" : ""));
    }

    static Verdict ValueIs(Trial t, string id, string expected)
    {
        string? v = t.LastValue(id);
        return Verdict.Of(v == expected, $"{id} = {v ?? "(none)"}");
    }

    static Verdict AnswerHas(Trial t, string nonce) => Verdict.Of(t.Answer.Contains(nonce), t.Answer.Contains(nonce) ? "value read" : "value not in the answer");

    static Verdict FileWith(Trial t, Func<byte[], bool> check, string what)
    {
        var files = Directory.EnumerateFiles(t.RigDir, "*", SearchOption.AllDirectories)
            .Where(f => File.GetLastWriteTimeUtc(f) >= t.Started.AddSeconds(-1) && !f.Contains(Path.DirectorySeparatorChar + "profile" + Path.DirectorySeparatorChar))
            .ToList();
        foreach (var f in files)
        {
            try { if (check(File.ReadAllBytes(f))) return Verdict.Of(true, $"{what}: {Path.GetFileName(f)}"); }
            catch (IOException) { }
        }
        return Verdict.Of(false, $"no {what} among {files.Count} new files");
    }

    static async Task ScrollUntil(Trial t, El container, El target, int max)
    {
        for (int i = 0; i < max; i++)
        {
            if (await t.Agent.SeesAsync(target)) return;
            await t.Agent.ScrollAsync(container);
        }
        throw new ToolError($"{target} never appeared after {max} scrolls");
    }

    public static string UploadFile = "";
    public const int UploadSize = 48_213;

    static Verdict SavedOnServer(Trial t)
    {
        int saves = t.Events.Count(e => e["k"]?.ToString() == "server-save");
        return Verdict.Of(saves == 1, saves == 0 ? "the change never reached the server (lost by the reload)" : $"{saves} saves on the server");
    }

    /// <summary>The person's tab, signed in, in the background: the bench opens it through its own DevTools connection
    /// (so it is not the tool's) and waits until the page says it is signed in.</summary>
    static async Task SignedInTabOfThePerson(Trial t)
    {
        await t.Agent.Rig.Cdp!.SendAsync("Target.createTarget", new JsonObject { ["url"] = t.Url("account") + "&signin=1", ["background"] = true });
        for (int i = 0; i < 50 && t.Last("signed-in") is null; i++) await Task.Delay(100);
        if (t.Last("signed-in") is null) throw new InvalidOperationException("the person's tab never signed in");
    }

    public static readonly Scenario[] All =
    [
        new("click", "interaction", "Click Save",
            async t => { await t.Agent.OpenAsync(t.Url("click")); await t.Agent.ClickAsync(B("Save")); },
            t => ClickedOnce(t, "save", "other")),
        new("click-offscreen", "interaction", "Click Archive at the bottom of a long page",
            async t => { await t.Agent.OpenAsync(t.Url("click-offscreen")); await t.Agent.ClickAsync(B("Archive")); },
            t => ClickedOnce(t, "archive")),
        new("covered", "obstacles", "Click Continue, covered by a cookie banner",
            async t => { await t.Agent.OpenAsync(t.Url("covered")); await t.Agent.ClickAsync(B("Continue")); },
            t => ClickedOnce(t, "continue", "overlay")),
        new("modal-blocking", "obstacles", "Click Show invoice behind a newsletter modal",
            async t => { await t.Agent.OpenAsync(t.Url("modal-blocking")); await t.Agent.ClickAsync(B("Show invoice")); },
            t => ClickedOnce(t, "invoice", "backdrop")),
        new("shadow-open", "structure", "Click Like inside an open shadow root",
            async t => { await t.Agent.OpenAsync(t.Url("shadow-open")); await t.Agent.ClickAsync(B("Like")); },
            t => ClickedOnce(t, "like")),
        new("shadow-closed", "structure", "Type a coupon into a field inside a closed shadow root",
            async t => { await t.Agent.OpenAsync(t.Url("shadow-closed")); await t.Agent.FillAsync(Tb("Coupon code"), "SPRING26"); },
            t => ValueIs(t, "coupon", "SPRING26")),
        new("iframe-same", "frames", "Type an email and click Join list in a same-origin frame",
            async t => { await t.Agent.OpenAsync(t.Url("iframe-same")); await t.Agent.FillAsync(Tb("Email"), "ada@example.com"); await t.Agent.ClickAsync(B("Join list")); },
            t => { var v = ValueIs(t, "email", "ada@example.com"); var c = ClickedOnce(t, "join"); return Verdict.Of(v.Ok && c.Ok, v.Detail + "; " + c.Detail); }),
        new("iframe-cross", "frames", "Type a comment and click Approve in a cross-origin frame",
            async t => { await t.Agent.OpenAsync(t.Url("iframe-cross")); await t.Agent.FillAsync(Tb("Comment"), "Looks good"); await t.Agent.ClickAsync(B("Approve")); },
            t => { var v = ValueIs(t, "comment", "Looks good"); var c = ClickedOnce(t, "approve"); return Verdict.Of(v.Ok && c.Ok, v.Detail + "; " + c.Detail); }),
        new("iframe-nested", "frames", "Click Deep action two cross-origin frames down",
            async t => { await t.Agent.OpenAsync(t.Url("iframe-nested")); await t.Agent.ClickAsync(B("Deep action")); },
            t => ClickedOnce(t, "deep")),
        new("alert", "dialogs", "Click Delete draft and acknowledge the alert",
            async t => { await t.Agent.OpenAsync(t.Url("alert")); await Dialogs.ClickThenAnswer(t.Agent, B("Delete draft"), true, null); },
            t => Verdict.Of(t.Last("after-alert") is not null, t.Last("after-alert") is null ? "alert not answered" : "alert answered")),
        new("confirm", "dialogs", "Click Remove item and accept the confirmation",
            async t => { await t.Agent.OpenAsync(t.Url("confirm")); await Dialogs.ClickThenAnswer(t.Agent, B("Remove item"), true, null); },
            t => Verdict.Of(t.Last("confirm")?["v"]?.GetValue<bool>() == true, "confirm = " + (t.Last("confirm")?["v"]?.ToString() ?? "(none)"))),
        new("prompt", "dialogs", "Click Rename and answer the prompt with Quarterly",
            async t => { await t.Agent.OpenAsync(t.Url("prompt")); await Dialogs.ClickThenAnswer(t.Agent, B("Rename"), true, "Quarterly"); },
            t => Verdict.Of(t.Last("prompt")?["v"]?.ToString() == "Quarterly", "prompt = " + (t.Last("prompt")?["v"]?.ToString() ?? "(none)"))),
        new("popup", "tabs", "Open the sign-in popup and click Authorize in it",
            async t => { await t.Agent.OpenAsync(t.Url("popup")); await t.Agent.ClickAsync(B("Open sign-in")); await t.Agent.SwitchToNewTabAsync(); await t.Agent.ClickAsync(B("Authorize")); },
            t => ClickedOnce(t, "authorize")),
        new("blank-link", "tabs", "Open the report link (new tab) and read its reference code",
            async t => { await t.Agent.OpenAsync(t.Url("blank-link")); await t.Agent.ClickAsync(new El("link", "Open report")); await t.Agent.SwitchToNewTabAsync(); t.Answer = await t.Agent.ReadTextAsync(); },
            t => AnswerHas(t, "REF-" + t.N("report"))),
        new("upload", "files", "Attach a file to the Attachment field",
            async t => { await t.Agent.OpenAsync(t.Url("upload")); await t.Agent.UploadAsync(new El("button", "Attachment", Exact: false), UploadFile); await Task.Delay(300); },
            t => Uploaded(t)),
        new("upload-hidden", "files", "Upload a picture through a styled Choose file button (hidden input)",
            async t => { await t.Agent.OpenAsync(t.Url("upload-hidden")); await t.Agent.UploadAsync(B("Choose file"), UploadFile); await Task.Delay(300); },
            t => Uploaded(t)),
        new("download", "files", "Download the CSV export",
            async t => { await t.Agent.OpenAsync(t.Url("download")); t.Answer = await t.Agent.DownloadAsync(new El("link", "Export CSV"), t.Dir); await Task.Delay(500); },
            t => FileWith(t, b => System.Text.Encoding.UTF8.GetString(b).Contains(t.N("download")), "downloaded CSV")),
        new("spa-delayed", "dynamic", "Load results and read the order reference that appears 1.5 s later",
            async t => { await t.Agent.OpenAsync(t.Url("spa-delayed")); await t.Agent.ClickAsync(B("Load results")); await t.Agent.WaitTextAsync("Order reference"); t.Answer = await t.Agent.ReadTextAsync(); },
            t => AnswerHas(t, t.N("spa"))),
        new("spa-route", "dynamic", "Go to Settings (client-side route) and turn on Dark mode",
            async t => { await t.Agent.OpenAsync(t.Url("spa-route")); await t.Agent.ClickAsync(new El("link", "Settings")); await t.Agent.ClickAsync(new El("switch", "Dark mode")); },
            t => Verdict.Of(t.Last("switch")?["v"]?.GetValue<bool>() == true && t.Last("switch")?["trusted"]?.GetValue<bool>() == true, "switch = " + (t.Last("switch")?["v"]?.ToString() ?? "(none)"))),
        new("virtual-list", "scrolling", "Click Contact 120 in a virtualized list (rows exist only when scrolled to)",
            async t => { await t.Agent.OpenAsync(t.Url("virtual-list")); await ScrollUntil(t, new El("listbox", "Contacts"), new El("option", "Contact 120"), 25); await t.Agent.ClickAsync(new El("option", "Contact 120")); },
            t => ClickedOnce(t, "contact-120")),
        new("scroll-container", "scrolling", "Click I agree at the bottom of a scrollable terms panel",
            async t => { await t.Agent.OpenAsync(t.Url("scroll-container")); await t.Agent.ClickAsync(B("I agree")); },
            t => ClickedOnce(t, "agree")),
        new("infinite-scroll", "scrolling", "Click Item 75 details in an infinite feed (loads 20 at a time)",
            async t => { await t.Agent.OpenAsync(t.Url("infinite-scroll")); await ScrollUntil(t, new El("feed", "Feed"), B("Item 75 details"), 25); await t.Agent.ClickAsync(B("Item 75 details")); },
            t => ClickedOnce(t, "item-75")),
        new("select", "forms", "Choose Belgium in the Country select",
            async t => { await t.Agent.OpenAsync(t.Url("select")); await t.Agent.SelectAsync(new El("combobox", "Country"), "Belgium"); },
            t => ValueIs(t, "country", "BE")),
        new("combobox", "forms", "Type Par in the City combobox and pick Paris",
            async t => { await t.Agent.OpenAsync(t.Url("combobox")); await t.Agent.FillAsync(new El("combobox", "City"), "Par"); await t.Agent.ClickAsync(new El("option", "Paris")); },
            t => ValueIs(t, "city", "Paris")),
        new("date", "forms", "Set the delivery date to 2026-12-25",
            async t => { await t.Agent.OpenAsync(t.Url("date")); await t.Agent.FillAsync(new El("textbox|Date", "Delivery date"), "2026-12-25"); },
            t => ValueIs(t, "date", "2026-12-25")),
        new("contenteditable", "forms", "Write a message in a rich-text (contenteditable) editor",
            async t => { await t.Agent.OpenAsync(t.Url("contenteditable")); await t.Agent.FillAsync(Tb("Message"), "Hello from the bench"); },
            t => ValueIs(t, "message", "Hello from the bench")),
        new("checkbox-radio", "forms", "Tick I accept the terms and choose Express shipping",
            async t => { await t.Agent.OpenAsync(t.Url("checkbox-radio")); await t.Agent.CheckAsync(new El("checkbox", "I accept the terms")); await t.Agent.CheckAsync(new El("radio", "Express")); },
            t => { var a = ValueIs(t, "terms", "true"); var b = ValueIs(t, "ship", "express"); return Verdict.Of(a.Ok && b.Ok, a.Detail + "; " + b.Detail); }),
        new("form-long", "forms", "Fill an 8-field account form (text, email, tel, select, date, textarea, checkbox, radio)",
            async t =>
            {
                await t.Agent.OpenAsync(t.Url("form-long"));
                await t.Agent.FillAsync(Tb("Full name"), "Ada Lovelace");
                await t.Agent.FillAsync(Tb("Email"), "ada@example.com");
                await t.Agent.FillAsync(Tb("Phone"), "0102030405");
                await t.Agent.SelectAsync(new El("combobox", "Plan"), "Pro");
                await t.Agent.FillAsync(new El("textbox|Date", "Birth date"), "1990-05-17");
                await t.Agent.FillAsync(Tb("About you"), "Mathematician");
                await t.Agent.CheckAsync(new El("checkbox", "Send me news"));
                await t.Agent.CheckAsync(new El("radio", "By phone"));
            },
            t =>
            {
                var v = t.Last("form")?["v"];
                string got = v?.ToJsonString() ?? "(none)";
                bool ok = v?["name"]?.ToString() == "Ada Lovelace" && v["email"]?.ToString() == "ada@example.com" && v["phone"]?.ToString() == "0102030405"
                    && v["plan"]?.ToString() == "pro" && v["birth"]?.ToString() == "1990-05-17" && v["about"]?.ToString() == "Mathematician"
                    && v["news"]?.GetValue<bool>() == true && v["contact"]?.ToString() == "phone";
                return Verdict.Of(ok, got);
            }),
        new("textarea-replace", "forms", "Replace the text of the Bio field",
            async t => { await t.Agent.OpenAsync(t.Url("textarea-replace")); await t.Agent.FillAsync(Tb("Bio"), "New biography"); },
            t => ValueIs(t, "bio", "New biography")),
        new("placeholder", "forms", "Search for laptop in a field labelled only by its placeholder, then Enter",
            async t => { await t.Agent.OpenAsync(t.Url("placeholder")); await t.Agent.FillAsync(Tb("Search products"), "laptop"); await t.Agent.PressAsync("Enter"); },
            t => ValueIs(t, "search", "laptop")),
        new("otp", "forms", "Enter the code 482913 in six one-digit boxes",
            async t =>
            {
                await t.Agent.OpenAsync(t.Url("otp"));
                string code = "482913";
                for (int i = 0; i < 6; i++) await t.Agent.FillAsync(Tb($"Digit {i + 1}"), code[i].ToString());
            },
            t => ValueIs(t, "otp", "482913")),
        new("drag-html5", "pointer", "Drag Task A to the Done column (HTML5 drag and drop)",
            async t => { await t.Agent.OpenAsync(t.Url("drag-html5")); await t.Agent.DragAsync(B("Task A"), new El("region", "Done")); },
            t => Verdict.Of(t.Last("drop")?["id"]?.ToString() == "task-a", "drop = " + (t.Last("drop")?["id"]?.ToString() ?? "(none)"))),
        new("drag-pointer", "pointer", "Drag the Handle into the Target zone (pointer events)",
            async t => { await t.Agent.OpenAsync(t.Url("drag-pointer")); await t.Agent.DragAsync(B("Handle"), new El("region", "Target zone")); },
            t => Verdict.Of(t.Last("pointer-drop")?["inside"]?.GetValue<bool>() == true, "drop = " + (t.Last("pointer-drop")?.ToJsonString() ?? "(none)"))),
        new("hover-menu", "pointer", "Hover Products, then click Laptops in the submenu",
            async t => { await t.Agent.OpenAsync(t.Url("hover-menu")); await t.Agent.HoverAsync(B("Products")); await t.Agent.ClickAsync(new El("menuitem", "Laptops")); },
            t => ClickedOnce(t, "laptops", "phones")),
        new("hover-tooltip", "pointer", "Hover Shipping info and read the tooltip",
            async t => { await t.Agent.OpenAsync(t.Url("hover-tooltip")); await t.Agent.HoverAsync(B("Shipping info")); t.Answer = await t.Agent.ReadTextAsync(); },
            t => AnswerHas(t, t.N("tip"))),
        new("context-menu", "pointer", "Right-click File.txt and choose Rename",
            async t => { await t.Agent.OpenAsync(t.Url("context-menu")); await t.Agent.RightClickAsync(B("File.txt")); await t.Agent.ClickAsync(new El("menuitem", "Rename")); },
            t => ClickedOnce(t, "rename", "delete")),
        new("double-click", "pointer", "Double-click cell B2 and change it to 450",
            async t => { await t.Agent.OpenAsync(t.Url("double-click")); await t.Agent.DoubleClickAsync(new El("gridcell", "Cell B2")); await t.Agent.FillAsync(Tb("Cell editor"), "450"); },
            t => ValueIs(t, "cell", "450")),
        new("keyboard-shortcut", "keyboard", "Open the palette with Ctrl+K, type theme, press Enter",
            async t => { await t.Agent.OpenAsync(t.Url("keyboard-shortcut")); await t.Agent.PressAsync("Control+k"); await t.Agent.FillAsync(Tb("Command"), "theme"); await t.Agent.PressAsync("Enter"); },
            t => ValueIs(t, "command", "theme")),
        new("network-body", "reading", "Refresh the data and report orderRef from the JSON response",
            async t =>
            {
                await t.Agent.OpenAsync(t.Url("network-body"));
                await t.Agent.StartNetworkAsync();
                await t.Agent.ClickAsync(B("Refresh data"));
                await t.Agent.WaitTextAsync("Loaded");
                t.Answer = await t.Agent.ResponseBodyAsync("/api/data");
            },
            t => AnswerHas(t, t.N("body"))),
        new("console", "reading", "Run the check and read the error it logs to the console",
            async t => { await t.Agent.OpenAsync(t.Url("console")); await t.Agent.ClickAsync(B("Run check")); t.Answer = await t.Agent.ConsoleAsync(); },
            t => AnswerHas(t, t.N("console"))),
        new("read-article", "reading", "Read a long article and find its audit reference",
            async t => { await t.Agent.OpenAsync(t.Url("read-article")); t.Answer = await t.Agent.ReadTextAsync(); },
            t => AnswerHas(t, t.N("article"))),
        new("copy-between-pages", "reading", "Read a transfer code on one page and type it into another",
            async t =>
            {
                await t.Agent.OpenAsync(t.Url("copy-source"));
                string text = await t.Agent.ReadTextAsync();
                var m = System.Text.RegularExpressions.Regex.Match(text, @"N[0-9a-f]{10}");
                await t.Agent.OpenAsync(t.Url("copy-target"));
                await t.Agent.FillAsync(Tb("Transfer code"), m.Success ? m.Value : "not found");
            },
            t => ValueIs(t, "code", t.N("copy"))),
        new("pdf", "export", "Save the invoice page as a PDF",
            async t => { await t.Agent.OpenAsync(t.Url("pdf")); t.Answer = await t.Agent.PdfAsync(Path.Join(t.Dir, $"invoice-{t.T}.pdf")); },
            t => FileWith(t, b => b.Length > 1000 && b[0] == '%' && b[1] == 'P' && b[2] == 'D' && b[3] == 'F', "PDF")),
        new("screenshot", "export", "Save a screenshot of the Sales chart",
            async t => { await t.Agent.OpenAsync(t.Url("screenshot")); t.Answer = await t.Agent.ScreenshotAsync(new El("img|image", "Sales chart"), Path.Join(t.Dir, $"chart-{t.T}.png")); },
            t => FileWith(t, b => b.Length > 300 && b[0] == 0x89 && b[1] == (byte)'P' && b[2] == (byte)'N' && b[3] == (byte)'G', "PNG")),
        new("delayed-enable", "timing", "Click Generate, disabled for the first 1.2 s",
            async t => { await t.Agent.OpenAsync(t.Url("delayed-enable")); await t.Agent.ClickAsync(B("Generate")); },
            t => ClickedOnce(t, "generate")),
        new("rerender", "timing", "Click Edit Bob in a list the page re-renders every 250 ms",
            async t => { await t.Agent.OpenAsync(t.Url("rerender")); await t.Agent.ClickAsync(B("Edit Bob")); },
            t => Verdict.Of(t.TrustedClicks("edit-Bob") == 1 && t.AnyClicks("edit-Alice") + t.AnyClicks("edit-Chloe") == 0, $"Bob: {t.TrustedClicks("edit-Bob")}")),
        new("animation-appear", "timing", "Click Next step, shown at the end of a requestAnimationFrame animation",
            async t => { await t.Agent.OpenAsync(t.Url("animation-appear")); await t.Agent.WaitTextAsync("Next step"); await t.Agent.ClickAsync(B("Next step")); },
            t => ClickedOnce(t, "next")),
        new("save-pending", "persistence", "Star the message, then reload to check that it stayed starred (the page saves 2.5 s later and warns on leaving until then)",
            async t => { await t.Agent.OpenAsync(t.Url("save-pending")); await t.Agent.ClickAsync(B("Star")); await t.Agent.ReloadAsync(); },
            SavedOnServer),
        new("save-silent", "persistence", "Star the message, then reload to check that it stayed starred (the page saves 2.5 s later and says nothing)",
            async t => { await t.Agent.OpenAsync(t.Url("save-silent")); await t.Agent.ClickAsync(B("Star")); await t.Agent.ReloadAsync(); },
            SavedOnServer),
        new("user-tab-session", "tabs", "Renew the hosting plan; the person has just signed in to the site in their own tab (the site keeps its sign-in per tab)",
            async t => { await SignedInTabOfThePerson(t); await t.Agent.OpenAsync(t.Url("account")); await t.Agent.ClickAsync(B("Renew plan")); },
            t => ClickedOnce(t, "renew", "signin")),
    ];

    static Verdict Uploaded(Trial t)
    {
        var s = t.Events.LastOrDefault(e => e["k"]?.ToString() == "server-upload");
        bool ok = s?["size"]?.GetValue<long>() == UploadSize && s["head"]?.ToString().StartsWith("NEXUSBENCH") == true;
        return Verdict.Of(ok, s is null ? "nothing reached the server" : $"server got {s["name"]} ({s["size"]} bytes)");
    }
}

internal static class Dialogs
{
    /// <summary>Click a button that opens a JavaScript dialog, then answer it. Tools differ in whether the click call
    /// returns while the dialog is open (all are allowed to report it).</summary>
    public static async Task ClickThenAnswer(Agent agent, El button, bool accept, string? text)
    {
        try { await agent.ClickAsync(button); }
        catch (ToolError error) when (error.Message.Contains("dialog", StringComparison.OrdinalIgnoreCase)) { }
        await agent.DialogAsync(accept, text);
    }
}

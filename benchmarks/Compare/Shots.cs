// The Chrome Web Store pictures (store/assets/screenshot-*.png), made from the real product: Chrome for Testing with the
// real extension on the bench's invisible desktop, the three agents each on their own MCP server, on made-up local pages.
// Never the person's Chrome, tabs or data. The window is read with PrintWindow, tab strip included, then laid out by
// store/shots/*.html in the same browser.
//   NexusBrowserCompare shots [--out <dir>] [--nexus-engine <exe>]     then look at them and copy them to store/assets
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace NexusBrowserCompare;

internal static partial class Shots
{
    const int Port = 18932, Scale = 2;

    public static async Task<int> RunAsync(Options options)
    {
        Directory.CreateDirectory(options.Out);
        Worker.LogTo(options.Out);
        // Read once by Rig.CommonChromeArgs: sharp pixels, drawn without the GPU (PrintWindow reads a black page otherwise).
        Environment.SetEnvironmentVariable("NEXUS_BENCH_CHROME_ARGS",
            $"--force-device-scale-factor={Scale} --high-dpi-support=1 --disable-gpu --disable-infobars --lang=en-US --window-size=1240,700 --window-position=0,0");
        string shots = Path.Join(Worker.FindRepo(), "store", "shots");
        // The site's own typefaces, when its checkout is beside this one; the system's otherwise.
        string fonts = Path.GetFullPath(Path.Join(Worker.FindRepo(), "..", "..", "NexusInfra", "sites", "julienpiron.fr", "fonts"));
        await using var server = await ServeAsync(shots, options.Out, fonts);
        await using var rig = new NexusRig();
        await rig.StartAsync(Worker.Paths(options));
        Worker.Log($"{rig.Name} {rig.Version}");
        await using var codex = await rig.StartAgentAsync("codex");
        await using var antigravity = await rig.StartAgentAsync("antigravity");

        // The person's own tab, in front the whole time.
        await rig.Cdp!.SendAsync("Target.createTarget", new JsonObject { ["url"] = Url("trip") });
        foreach (var page in await rig.Cdp.PageTargetsAsync())
            if (page!["url"]!.ToString() == "about:blank") await rig.Cdp.SendAsync("Target.closeTarget", new JsonObject { ["targetId"] = page["targetId"]!.ToString() });

        int form = await OpenAsync(rig.Mcp, "workshop");
        int issues = await OpenAsync(codex, "issues");
        await OpenAsync(antigravity, "guide");
        await CallAsync(codex, "browser_export", new JsonObject { ["tab_id"] = issues });
        await CallAsync(rig.Mcp, "browser_fill", new JsonObject { ["tab_id"] = form, ["locator"] = Label("Name"), ["value"] = "Grace Hopper" });
        await CallAsync(rig.Mcp, "browser_fill", new JsonObject { ["tab_id"] = form, ["locator"] = Label("Email"), ["value"] = "grace@example.com" });
        await CallAsync(rig.Mcp, "browser_select_option", new JsonObject { ["tab_id"] = form, ["locator"] = Label("Topic"), ["text"] = "Building with agents" });
        await CallAsync(rig.Mcp, "browser_check", new JsonObject { ["tab_id"] = form, ["locator"] = Label("Monthly digest"), ["checked"] = true });
        // Refused by the bridge itself: the picture shows its real answer.
        var refused = await rig.Mcp.CallAsync("browser_click", new JsonObject { ["tab_id"] = form, ["locator"] = new JsonObject { ["role"] = "button", ["name"] = "Send registration" } });
        File.WriteAllText(Path.Join(options.Out, "refusal.json"), refused.Text);
        if (!refused.Text.Contains("accord")) throw new InvalidOperationException("The send button was not refused: " + refused.Text);
        await CallAsync(rig.Mcp, "browser_screenshot", new JsonObject { ["tab_id"] = form, ["output_path"] = Path.Join(options.Out, "form.png") });

        await Task.Delay(1500);
        Capture(rig.ChromeProcessId, Path.Join(options.Out, "window.png"));

        // The extension's own popup, opened as its toolbar button does: the same page in a tab is refused the bridge state.
        string popup = await PopupAsync(rig.Cdp);
        var state = await EvaluateAsync(rig.Cdp, popup, "document.getElementById('bridge').className");
        if (state != "state ok") throw new InvalidOperationException("The popup does not say connected: " + state);
        await PictureAsync(rig.Cdp, popup, Path.Join(options.Out, "popup.png"));

        foreach (var (name, number) in new[] { ("screenshot-1-background-tabs", 1), ("screenshot-2-your-yes", 2), ("screenshot-3-install", 3) })
        {
            string layout = await AttachAsync(rig.Cdp, Url("layout") + "?picture=" + number);
            await PictureAsync(rig.Cdp, layout, Path.Join(options.Out, name + ".png"));
            Worker.Log(name + ".png");
        }
        return 0;
    }

    static async Task<string> SessionAsync(Cdp cdp, JsonNode target) =>
        (await cdp.SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = target["targetId"]!.ToString(), ["flatten"] = true }))!["sessionId"]!.ToString();

    static async Task<string> EvaluateAsync(Cdp cdp, string session, string expression) =>
        (await cdp.SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = expression, ["returnByValue"] = true, ["awaitPromise"] = true }, session))?["result"]?["value"]?.ToString() ?? "";

    static async Task<string> PopupAsync(Cdp cdp)
    {
        async Task<JsonNode?> Find(string end) => ((await cdp.SendAsync("Target.getTargets"))!["targetInfos"] as JsonArray)!
            .FirstOrDefault(t => t!["url"]!.ToString().StartsWith("chrome-extension://blcgdd", StringComparison.Ordinal) && t["url"]!.ToString().EndsWith(end, StringComparison.Ordinal));
        var worker = await Find("background.js") ?? throw new InvalidOperationException("The extension's service worker is not running.");
        string opened = await EvaluateAsync(cdp, await SessionAsync(cdp, worker), "chrome.action.openPopup().then(() => 'ok', e => e.message)");
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(200);
            if (await Find("popup.html") is { } popup) { await Task.Delay(600); return await SessionAsync(cdp, popup); }
        }
        throw new InvalidOperationException("The popup did not open: " + opened);
    }

    /// <summary>A tab of the bench's browser at the size of a store picture, loaded, fonts and pictures included.</summary>
    static async Task<string> AttachAsync(Cdp cdp, string url)
    {
        string target = (await cdp.SendAsync("Target.createTarget", new JsonObject { ["url"] = "about:blank" }))!["targetId"]!.ToString();
        string session = (await cdp.SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = target, ["flatten"] = true }))!["sessionId"]!.ToString();
        await cdp.SendAsync("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = 1280, ["height"] = 800, ["deviceScaleFactor"] = 1, ["mobile"] = false }, session);
        await cdp.SendAsync("Page.navigate", new JsonObject { ["url"] = url }, session);
        await Task.Delay(1200);
        string ready = await EvaluateAsync(cdp, session, "Promise.all([document.fonts.ready, ...[...document.images].map(i => i.decode())]).then(() => 'ready')");
        if (ready != "ready") throw new InvalidOperationException("A picture of the layout did not load: " + url);
        return session;
    }

    static async Task PictureAsync(Cdp cdp, string session, string path)
    {
        var shot = await cdp.SendAsync("Page.captureScreenshot", new JsonObject { ["format"] = "png" }, session);
        File.WriteAllBytes(path, Convert.FromBase64String(shot!["data"]!.ToString()));
    }

    static string Url(string page) => $"http://localhost:{Port}/{page}";
    static JsonObject Label(string name) => new() { ["label"] = name };

    static async Task<int> OpenAsync(McpClient agent, string page) =>
        JsonNode.Parse((await CallAsync(agent, "browser_new_tab", new JsonObject { ["url"] = Url(page) })).Text)?["data"]?["id"]?.GetValue<int>()
            ?? throw new InvalidOperationException("No tab id for " + page);

    static async Task<ToolResult> CallAsync(McpClient agent, string tool, JsonObject arguments)
    {
        var result = await agent.CallAsync(tool, arguments);
        if (result.IsError || result.Text.StartsWith("{\"status\":\"error\"", StringComparison.Ordinal)) throw new InvalidOperationException($"{tool}: {result.Text}");
        return result;
    }

    static async Task<WebApplication> ServeAsync(string shots, string run, string fonts)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.ListenLocalhost(Port));
        var app = builder.Build();
        // One fixed route per file, so that no path is ever built from a request. The run's files are written while it goes on: read on demand.
        foreach (string page in new[] { "trip", "workshop", "issues", "guide", "layout" })
            Serve("/" + page, Path.Join(shots, page + ".html"), "text/html; charset=utf-8");
        foreach (string picture in new[] { "window.png", "form.png", "popup.png" })
            Serve("/run/" + picture, Path.Join(run, picture), "image/png");
        Serve("/run/refusal.json", Path.Join(run, "refusal.json"), "application/json");
        foreach (string weight in new[] { "Regular", "Medium", "Bold" })
            Serve($"/fonts/GoogleSansFlex-{weight}-latin.woff2", Path.Join(fonts, $"GoogleSansFlex-{weight}-latin.woff2"), "font/woff2");
        await app.StartAsync();
        return app;

        void Serve(string route, string file, string type) =>
            app.MapGet(route, () => File.Exists(file) ? Results.Bytes(File.ReadAllBytes(file), type) : Results.NotFound());
    }

    delegate bool WindowCallback(IntPtr window, IntPtr context);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader { public int size, width, height; public short planes, bits; public int compression, imageSize, xPels, yPels, used, important; }
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr context);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    /// <summary>The browser's window as it is, without bringing it anywhere.</summary>
    static void Capture(int process, string path)
    {
        SetProcessDpiAwarenessContext(-4 /* per monitor v2 */);
        IntPtr window = 0;
        long largest = 0;
        EnumWindows((candidate, _) =>
        {
            GetWindowThreadProcessId(candidate, out uint owner);
            if (owner == process && IsWindowVisible(candidate) && GetWindowRect(candidate, out var r) && (long)(r.Right - r.Left) * (r.Bottom - r.Top) is var area && area > largest)
                (window, largest) = (candidate, area);
            return true;
        }, 0);
        if (window == 0) throw new InvalidOperationException("No Chrome window on the invisible desktop.");
        GetWindowRect(window, out var rect);
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        IntPtr dc = CreateCompatibleDC(0);
        var header = new BitmapHeader { size = Marshal.SizeOf<BitmapHeader>(), width = width, height = -height, planes = 1, bits = 32 };
        IntPtr bitmap = CreateDIBSection(dc, ref header, 0, out IntPtr bits, 0, 0);
        IntPtr previous = SelectObject(dc, bitmap);
        bool printed = PrintWindow(window, dc, 2 /* PW_RENDERFULLCONTENT */);
        var pixels = new byte[width * height * 4];
        Marshal.Copy(bits, pixels, 0, pixels.Length);
        SelectObject(dc, previous);
        DeleteObject(bitmap);
        DeleteDC(dc);
        if (!printed || !pixels.AsSpan().ContainsAnyExcept((byte)0, (byte)255)) throw new InvalidOperationException("The Chrome window came out empty.");
        File.WriteAllBytes(path, Png(pixels, width, height));
    }

    static byte[] Png(byte[] bgra, int width, int height)
    {
        using var raw = new MemoryStream();
        using (var zlib = new ZLibStream(raw, CompressionLevel.Optimal, true))
            for (int y = 0; y < height; y++)
            {
                var row = new byte[1 + width * 3];
                for (int x = 0; x < width; x++)
                {
                    int from = (y * width + x) * 4, to = 1 + x * 3;
                    (row[to], row[to + 1], row[to + 2]) = (bgra[from + 2], bgra[from + 1], bgra[from]);
                }
                zlib.Write(row);
            }
        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        (ihdr[8], ihdr[9]) = (8, 2);
        Chunk("IHDR", ihdr);
        Chunk("IDAT", raw.ToArray());
        Chunk("IEND", []);
        return png.ToArray();

        void Chunk(string type, byte[] data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            png.Write(number);
            byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
            png.Write(body);
            uint crc = 0xFFFFFFFF;
            foreach (byte b in body) { crc ^= b; for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            png.Write(number);
        }
    }
}

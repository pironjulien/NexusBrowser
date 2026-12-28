using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>The outward-action guard, both ways: what sends, publishes, comments, pays or shares asks for the accord;
/// ordinary navigation does not. Page reads are simulated (the probe itself is tested in browser.test.cjs).</summary>
public sealed class OutwardGuardTests
{
    private static JsonObject Json(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static JsonObject Value(string json) => new() { ["result"] = new JsonObject { ["value"] = Json(json) } };

    private static JsonObject Payload(JsonObject result) => Json((string)result["content"]![0]!["text"]!);

    private static bool Asked(JsonObject result) => (bool?)Payload(result)["accord_required"] == true;

    /// <summary>One call against a page whose trigger reads as <paramref name="read"/>: whether the accord was asked and
    /// whether the gesture left.</summary>
    private static async Task<(bool Asked, bool Sent, JsonObject Answer)> RunAsync(string tool, string args, string read, string? candidate = null)
    {
        using var session = new EngineSession((action, _) => action switch
        {
            "find" => new JsonObject { ["count"] = 1, ["candidates"] = new JsonArray(Json(candidate!)) },
            "cdp-send" => Value(read),
            _ => new JsonObject(),
        });
        var result = await session.CallAsync(tool, Json(args));
        return (Asked(result), session.Actions.Any(a => a is not ("find" or "cdp-send" or "pending-dialog")), Payload(result));
    }

    [Theory]
    // French and English
    [InlineData("Post Comment")]
    [InlineData("Post Your Answer")]
    [InlineData("Post reply")]
    [InlineData("Reply all")]
    [InlineData("Répondre à tous")]
    [InlineData("Forward message")]
    [InlineData("Transférer 50 €")]
    [InlineData("Place bid")]
    [InlineData("Enchérir")]
    [InlineData("Order now")]
    [InlineData("Submit order")]
    [InlineData("Share now")]
    [InlineData("Payment")]
    [InlineData("Confirm payment method")]
    [InlineData("Valider le paiement")]
    [InlineData("Commander")]
    [InlineData("Commander s'il vous plaît")]
    [InlineData("Payer 49 €")]
    // German
    [InlineData("Senden")]
    [InlineData("Absenden")]
    [InlineData("Jetzt kaufen")]
    [InlineData("Kaufen")]
    [InlineData("Sofort kaufen")]
    [InlineData("Zahlungspflichtig bestellen")]
    [InlineData("Jetzt bezahlen")]
    [InlineData("Veröffentlichen")]
    // Spanish and Portuguese
    [InlineData("Enviar")]
    [InlineData("Enviar (Ctrl+Enter)")]
    [InlineData("Enviar mensaje")]
    [InlineData("Enviar uma mensagem")]
    [InlineData("Enviar a todos")]
    [InlineData("Pagar ahora")]
    [InlineData("Pagar con tarjeta")]
    [InlineData("Pagar pedido")]
    [InlineData("Comprar")]
    [InlineData("Comprar ya")]
    [InlineData("Comprar agora com 1 clic")]
    [InlineData("Compra ahora")]
    [InlineData("Publicar")]
    [InlineData("Publicar comentario")]
    [InlineData("Finalizar pedido")]
    [InlineData("Finalizar compra")]
    // Italian
    [InlineData("Invia")]
    [InlineData("Paga ora")]
    [InlineData("Acquista")]
    [InlineData("Acquista ora")]
    [InlineData("Iscriviti")]
    [InlineData("Pubblica")]
    [InlineData("Ordina ora")]
    // Dutch
    [InlineData("Verzenden")]
    [InlineData("Verstuur")]
    [InlineData("Nu kopen")]
    [InlineData("Betalen")]
    [InlineData("Bestel nu")]
    [InlineData("Publiceren")]
    public void AnOutwardLabelIsOutward(string label) => Assert.NotEqual("", GardeFous.OutwardWord(label, "Example"));

    [Theory]
    [InlineData("Comments (12)")]
    [InlineData("Show comments")]
    [InlineData("Sharing settings")]
    [InlineData("Payment history")]
    [InlineData("Payment methods")]
    [InlineData("Historique de paiement")]
    [InlineData("Moyens de paiement")]
    [InlineData("Commander's log")]
    [InlineData("Partagés avec moi")]
    [InlineData("Shared with me")]
    [InlineData("Buyer guide")]
    [InlineData("Order history")]
    [InlineData("Commandes")]
    [InlineData("Boîte d'envoi")]
    [InlineData("Blog posts")]
    [InlineData("Replies")]
    [InlineData("Fast forward")]
    [InlineData("Gesendet")]
    [InlineData("Einkaufswagen")]
    [InlineData("Bestellungen")]
    [InlineData("Enviados")]
    [InlineData("Compras")]
    [InlineData("Pagos")]
    [InlineData("Publicaciones")]
    [InlineData("Inviati")]
    [InlineData("Ordina per data")]
    [InlineData("Pagamenti")]
    [InlineData("Verzonden")]
    [InlineData("Bestellingen")]
    [InlineData("Comprar por categoría")]
    [InlineData("Comprar viviendas en Madrid")]
    [InlineData("Comprar un coche en 2026: consejos")]
    [InlineData("Pagar facturas: cómo funciona")]
    [InlineData("Publicar en Amazon KDP: guía")]
    [InlineData("Enviar a Madrid 28001")]
    [InlineData("Acquista per categoria")]
    [InlineData("Iscriviti all'università: requisiti")]
    [InlineData("Wo kann man Lego günstig kaufen")]
    [InlineData("Auto kaufen")]
    [InlineData("Huis kopen")]
    [InlineData("Forward 10 seconds")]
    [InlineData("Next")]
    [InlineData("Search")]
    public void AnOrdinaryLabelIsFree(string label)
    {
        Assert.Equal("", GardeFous.OutwardWord(label, "Example"));
        Assert.Equal("", GardeFous.FormSubmission(label, Json("""{"form":true,"fields":[{"type":"textarea","label":"Note","value":"Hi"}]}""")));
        Assert.Equal("", GardeFous.FormSubmission(label, Json("""{"formUnknown":true}""")));
    }

    [Theory]
    [InlineData("Comment")]
    [InlineData("Commenter")]
    [InlineData("Add a comment")]
    [InlineData("Ajouter un commentaire")]
    [InlineData("Close with comment")]
    [InlineData("Share")]
    [InlineData("Partager")]
    [InlineData("Teilen")]
    [InlineData("Compartir")]
    [InlineData("Condividi")]
    [InlineData("Delen")]
    [InlineData("Forward")]
    public async Task CommentAndShareAreOutwardOnlyWithEnteredData(string label)
    {
        const string click = """{"tab_id":7,"selector":"#b"}""";
        string Read(string rest) => $$"""{"success":true,"clickable":true,"label":"{{label}}",{{rest}}}""";
        // They open a composer or a menu: nothing entered, or no field in reach.
        foreach (string free in new[]
        {
            """ "form":false,"fields":[] """,
            """ "form":true,"block":true,"fields":[{"type":"contenteditable","label":"Comment","value":""}] """,
            """ "form":true,"block":true,"fields":[{"type":"text","label":"Title","value":"My document"}] """,
            """ "form":true,"fields":[{"type":"search","label":"Search","value":"shoes"}] """,
        })
        {
            var opened = await RunAsync("browser_click", click, Read(free));
            Assert.True(!opened.Asked && opened.Sent, free);
        }
        foreach (string filled in new[]
        {
            """ "form":true,"block":true,"fields":[{"type":"contenteditable","label":"Comment","value":"Nice work"}] """,
            """ "form":true,"fields":[{"type":"text","label":"People","value":"Bob"}] """,
            """ "form":true,"block":true,"fields":[],"recipients":["bob@example.test"] """,
        })
        {
            var sent = await RunAsync("browser_click", click, Read(filled));
            Assert.True(sent.Asked && !sent.Sent, filled);
        }
        // In a cross-origin frame nothing says the composer is empty.
        var frame = await RunAsync("browser_click", """{"tab_id":7,"locator":{"role":"button"}}""", """{"success":true}""",
            $$"""{"role":"button","tag":"button","name":"{{label}}","crossOriginFrame":true}""");
        Assert.True(frame.Asked && !frame.Sent);
        // The text typed by the call itself counts, before it reaches the field.
        var typed = await RunAsync("browser_fill", """{"tab_id":7,"selector":"#c","value":"Nice","keys":["Enter"]}""",
            $$$"""{"success":true,"field":true,"form":true,"block":true,"submits":["{{{label}}}"],"fields":[],"composer":{"filled":false,"enter":false,"chord":false}}""");
        Assert.True(typed.Asked && !typed.Sent);
    }

    // The last page of a bank transfer has no field left to read, and an amount typed by the call is not on the page yet.
    [Theory]
    [InlineData("browser_click", """{"tab_id":7,"selector":"#b"}""", """{"success":true,"clickable":true,"label":"Transférer","form":false,"fields":[]}""")]
    [InlineData("browser_press_key", """{"tab_id":7,"key":"Enter"}""", """{"success":true,"clickable":true,"label":"Transférer","form":true,"fields":[]}""")]
    [InlineData("browser_fill", """{"tab_id":7,"selector":"#a","value":"250","keys":["Enter"]}""", """{"success":true,"field":true,"form":true,"submits":["Transférer"],"fields":[{"type":"number","label":"Montant","value":""}]}""")]
    [InlineData("browser_type_keys", """{"tab_id":7,"text":"250","keys":["Enter"]}""", """{"success":true,"field":true,"form":true,"submits":["Transférer"],"fields":[{"type":"number","label":"Montant","value":""}]}""")]
    public async Task TransferAlwaysAsks(string tool, string args, string read)
    {
        var transfer = await RunAsync(tool, args, read);
        Assert.True(transfer.Asked && !transfer.Sent);
    }

    [Fact]
    public async Task APageNumberIsNotWhatForwardSends()
    {
        const string click = """{"tab_id":7,"selector":"#b"}""";
        // The page number of a viewer is not what its "Forward" arrow sends.
        var viewer = await RunAsync("browser_click", click, """{"success":true,"clickable":true,"label":"Forward","form":true,"block":true,"fields":[{"type":"number","label":"Page","value":"3"}]}""");
        Assert.True(!viewer.Asked && viewer.Sent);
    }

    [Theory]
    [InlineData("browser_type_keys", """{"tab_id":7,"text":"line 1\nline 2"}""", false)]
    [InlineData("browser_press_key", """{"tab_id":7,"key":"Enter"}""", false)]
    [InlineData("browser_press_key", """{"tab_id":7,"key":"Control+Enter"}""", true)]
    [InlineData("browser_type_keys", """{"tab_id":7,"text":"line 1\nline 2","keys":["Control+Enter"]}""", true)]
    public async Task ANewLineInATextareaIsNotItsCommentButton(string tool, string args, bool asked)
    {
        static string Form(string submit, string newline) => $$$"""{"success":true,"field":true,"form":true,"submits":["{{{submit}}}"],"fields":[{"type":"textarea","label":"Add a comment","value":"line 0"}],"composer":{"filled":true,"enter":false,"chord":false,"readable":true,"newline":{{{newline}}}}}""";
        var comment = await RunAsync(tool, args, Form("Comment", "true"));
        Assert.Equal((asked, !asked), (comment.Asked, comment.Sent));
        // Not a textarea, or a button that says send whatever the field: as before.
        Assert.True((await RunAsync(tool, args, Form("Comment", "false"))).Asked);
        Assert.True((await RunAsync(tool, args, Form("Send", "true"))).Asked);
    }

    [Theory]
    [InlineData("browser_type_keys", """{"tab_id":7,"locator":{"role":"textbox"},"text":"Hello","keys":["Enter"]}""")]
    [InlineData("browser_fill", """{"tab_id":7,"locator":{"role":"textbox"},"value":"Hello","keys":["Enter"]}""")]
    public async Task EnterInAFieldInsideATreeItemIsCheckedOnItsSendButton(string tool, string args)
    {
        const string around = """ "around":{"role":"treeitem","name":"Bob: hi"} """;
        const string read = """{"success":true,"clickable":true,"field":true,"label":"Bob: hi","form":true,"block":true,"submits":["Send"],"fields":[]}""";
        foreach (string role in new[] { "\"textbox\"", "null" }) // a contenteditable without a role: the page says it is a field
        {
            var sent = await RunAsync(tool, args, read, $$"""{"role":{{role}},"tag":"div","name":"Reply to Bob","box":{"x":1,"y":2,"width":3,"height":4},{{around}}}""");
            Assert.True(sent.Asked && !sent.Sent, role);
            Assert.Contains("target \"Send\"", (string)sent.Answer["error"]!);
        }
        var frame = await RunAsync(tool, args, """{"success":true}""", $$"""{"role":"textbox","tag":"div","name":"Reply to Bob","crossOriginFrame":true,{{around}}}""");
        Assert.False(frame.Sent);
        Assert.Contains("form of the targeted field", (string)frame.Answer["error"]!);
        // The same field found by a selector.
        var direct = await RunAsync(tool, args.Replace("\"locator\":{\"role\":\"textbox\"}", "\"selector\":\"#r\"", StringComparison.Ordinal), read);
        Assert.True(direct.Asked && !direct.Sent);
    }

    private static string Field(string rest) => """{"success":true,"field":true,"form":true,"block":true,"submits":["Emoji"],"fields":[{"type":"contenteditable","label":"Message","value":"Hello Bob"}],""" + rest + "}";

    [Theory]
    [InlineData("browser_press_key", """{"tab_id":7,"key":"Enter"}""")]
    [InlineData("browser_press_key", """{"tab_id":7,"key":"Control+Enter"}""")]
    [InlineData("browser_fill", """{"tab_id":7,"selector":"#m","value":"Hello","keys":["Enter"]}""")]
    [InlineData("browser_type_keys", """{"tab_id":7,"text":"Hello\n"}""")]
    public async Task EnterInAComposerIsCheckedBeyondItsFirstButtonAndWithoutAReadableOne(string tool, string args)
    {
        var further = await RunAsync(tool, args, Field(""" "outer":["Send"] """));
        Assert.True(further.Asked && !further.Sent);
        Assert.Contains("target \"Send\"", (string)further.Answer["error"]!);
        var unnamed = await RunAsync(tool, args, Field(""" "outer":[],"composer":{"filled":true,"enter":true,"chord":true} """));
        Assert.True(unnamed.Asked && !unnamed.Sent);
        Assert.Contains("without a readable send button", (string)unnamed.Answer["error"]!);
        Assert.Contains("Hello", (string)unnamed.Answer["error"]!);
        // Every button was read and none sends: the reason given says so.
        var readable = await RunAsync(tool, args, Field(""" "outer":[],"composer":{"filled":true,"enter":true,"chord":true,"readable":true} """));
        Assert.True(readable.Asked && !readable.Sent);
        Assert.Contains("no button near it says send", (string)readable.Answer["error"]!);
    }

    [Theory]
    [InlineData("""{"tab_id":7,"key":"Enter"}""", """ "composer":{"filled":true,"enter":false,"chord":true} """)]       // a plain newline in an editor
    [InlineData("""{"tab_id":7,"key":"Shift+Enter"}""", """ "composer":{"filled":true,"enter":true,"chord":true} """)]
    [InlineData("""{"tab_id":7,"key":"Enter"}""", """ "composer":{"filled":false,"enter":true,"chord":true} """)]       // nothing to send
    [InlineData("""{"tab_id":7,"key":"Enter"}""", """ "composer":null """)]                                             // a search box
    [InlineData("""{"tab_id":7,"key":"Control+A"}""", """ "composer":{"filled":true,"enter":true,"chord":true} """)]
    [InlineData("""{"tab_id":7,"key":"Alt+ArrowLeft"}""", """ "composer":{"filled":true,"enter":true,"chord":true} """)]
    public async Task AnOrdinaryKeyInAFieldIsFree(string args, string read)
    {
        var free = await RunAsync("browser_press_key", args, Field(read));
        Assert.True(!free.Asked && free.Sent, free.Answer.ToJsonString());
    }

    [Fact]
    public async Task AnUnnamedIconIsClickedWithoutAsking()
    {
        var icon = await RunAsync("browser_click", """{"tab_id":7,"selector":"#i"}""",
            """{"success":true,"clickable":true,"label":"","form":true,"block":true,"submits":[],"fields":[{"type":"contenteditable","label":"Message","value":"Hello"}]}""");
        Assert.True(!icon.Asked && icon.Sent);
    }

    [Fact]
    public async Task AShortcutIsCheckedOnTheControlItActivates()
    {
        async Task<(bool Asked, bool Sent)> Press(string key, string read)
        {
            var (asked, sent, _) = await RunAsync("browser_press_key", $$"""{"tab_id":7,"key":"{{key}}"}""", read);
            return (asked, sent);
        }
        // Read: the accesskey or aria-keyshortcuts names the control, wherever the focus is.
        Assert.Equal((true, false), await Press("Alt+S", """{"notFound":true,"shortcutFound":true,"shortcuts":["Envoyer"]}"""));
        Assert.Equal((true, false), await Press("Alt+Shift+p", """{"notFound":true,"shortcutFound":true,"shortcuts":["Pay"]}"""));
        Assert.Equal((true, false), await Press("Control+Enter", Field(""" "shortcutFound":true,"shortcuts":["Publish"] """)));
        Assert.Equal((false, true), await Press("Alt+S", Field(""" "shortcutFound":true,"shortcuts":["Save draft"],"composer":{"filled":true,"enter":true,"chord":true} """)));
        // It activates a button without a name: unknown, so asked in a filled composer, free elsewhere.
        const string blind = """ "shortcutFound":true,"shortcuts":[],"shortcutsUnnamed":1,"composer":{"filled":true,"enter":false,"chord":false} """;
        Assert.Equal((true, false), await Press("Alt+S", Field(blind)));
        Assert.Equal((true, false), await Press("Alt+K", Field(blind)));
        Assert.Equal((false, true), await Press("Alt+S", Field(blind.Replace("\"filled\":true", "\"filled\":false", StringComparison.Ordinal))));
        // Not read: Alt+S is a known send shortcut (Outlook), another letter is not.
        const string draft = """ "shortcutFound":false,"shortcuts":[],"composer":{"filled":true,"enter":false,"chord":true} """;
        Assert.Equal((true, false), await Press("Alt+S", Field(draft)));
        Assert.Equal((false, true), await Press("Alt+K", Field(draft)));
        Assert.Equal((false, true), await Press("Alt+S", """{"notFound":true,"shortcutFound":false,"shortcuts":[]}"""));
        // A focused "Send" button is not what Alt+S presses.
        Assert.Equal((false, true), await Press("Alt+S", """{"success":true,"clickable":true,"label":"Send","shortcutFound":false}"""));
        Assert.Equal((false, false), await Press("Alt+S", """{"crossOriginFocus":true,"shortcutFound":false}"""));
        Assert.Equal((false, true), await Press("Alt+K", """{"crossOriginFocus":true,"shortcutFound":false}"""));
    }

    [Fact]
    public async Task TheProbeReceivesTheShortcutAndTheBox()
    {
        using var session = new EngineSession((action, _) => action == "cdp-send" ? Value("""{"success":true}""") : action == "find"
            ? new JsonObject { ["count"] = 1, ["candidates"] = new JsonArray(Json("""{"role":"textbox","tag":"div","name":"Message","box":{"x":1,"y":2,"width":3,"height":4}}""")) }
            : new JsonObject());
        await session.CallAsync("browser_fill", Json("""{"tab_id":7,"locator":{"role":"textbox"},"value":"Hi","keys":["Alt+s"]}"""));
        Assert.True((bool)session.Commands.Single(c => (string)c["action"]! == "find")["params"]!["around"]!);
        string probe = (string)session.Commands.First(c => (string)c["action"]! == "cdp-send")["params"]!["commandParams"]!["expression"]!;
        Assert.EndsWith("""({"tag":"div","keys":["Alt\u002BS"],"typed":true,"box":{"x":1,"y":2,"width":3,"height":4},"point":{"x":2.5,"y":4}})""".Replace("\\u002B", "+"), probe.Replace("\\u002B", "+"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"tab_id\":7,\"mark\":4}")]
    [InlineData("{\"tab_id\":7,\"selector\":\"#4\"}")]
    public async Task AReplacedMarkIsCheckedOnTheElementThatWillBeClicked(string args)
    {
        // Only the button was redrawn: "OK" alone says nothing, the dialog around the new one asks to send.
        bool found = false;
        JsonObject? readBack = null;
        using var session = new EngineSession((action, parameters) =>
        {
            if (action == "field-state") { readBack = parameters; found = true; throw new InvalidOperationException("The mark points to a label or a container"); }
            if (action != "cdp-send") return new JsonObject();
            return found ? Value("""{"success":true,"label":"OK","clickable":true,"controls":[{"name":"OK","kind":"button","dialog":{"texts":["Send this message?"],"buttons":["OK","Cancel"],"options":[]}}]}""")
                : Value("""{"success":false,"notFound":true,"stale":true,"reason":"The page replaced the marked element"}""");
        });
        Assert.True(Asked(await session.CallAsync("browser_click", Json(args))));
        Assert.Equal(4, (int)readBack!["mark"]!);
        Assert.DoesNotContain("click", session.Actions);
    }

    [Fact]
    public async Task AReplacedMarkThatIsNotFoundAgainIsRefusedWithItsReason()
    {
        using var session = new EngineSession((action, _) => action == "field-state"
            ? throw new InvalidOperationException("Mark #4 is stale: the page replaced its element and no button \"OK\" is left")
            : Value("""{"success":false,"notFound":true,"stale":true,"reason":"The page replaced the marked element"}"""));
        var answer = Payload(await session.CallAsync("browser_click", Json("""{"tab_id":7,"mark":4,"timeout_ms":0}""")));
        Assert.Contains("no button \"OK\" is left. Nothing was done.", (string?)answer["error"]);
        Assert.Equal("not_done", (string?)answer["outcome"]);
        Assert.DoesNotContain("click", session.Actions);
    }

    [Fact]
    public async Task ADateChangedAfterTheAccordVoidsItsToken()
    {
        string day = "2027-01-10";
        using var session = new EngineSession((action, _) => action == "cdp-send"
            ? Value($$"""{"success":true,"label":"Book now","clickable":true,"form":true,"submits":["Book now"],"fields":[{"label":"Arrival","type":"date","value":"{{day}}"}]}""")
            : new JsonObject());
        var asked = Payload(await session.CallAsync("browser_click", Json("""{"tab_id":7,"selector":"#b"}""")));
        Assert.Contains("Arrival: 2027-01-10", (string?)asked["error"]);
        string token = Regex.Match((string)asked["error"]!, "accord=\"([a-f0-9]+)\"").Groups[1].Value;
        day = "2027-01-17";
        Assert.True(Asked(await session.CallAsync("browser_click", Json($$"""{"tab_id":7,"selector":"#b","confirm":true,"accord":"{{token}}"}"""))));
        Assert.DoesNotContain("click", session.Actions);
    }

    /// <summary>The extension types in the only visible match of a selector, one up to 2.48.0 in the first: Enter is checked in the
    /// form of both.</summary>
    [Theory]
    [InlineData("Send", "Search", true)]
    [InlineData("Search", "Send", true)]
    [InlineData("Search", "Search", false)]
    public async Task EnterInTheVisibleTwinOfAHiddenFieldIsCheckedInItsOwnForm(string visible, string first, bool asked)
    {
        var specs = new List<string>();
        using var session = new EngineSession((action, parameters) =>
        {
            if (action != "cdp-send") return new JsonObject();
            string expression = (string)parameters["commandParams"]!["expression"]!;
            specs.Add(expression[(expression.LastIndexOf("})(", StringComparison.Ordinal) + 3)..]);
            bool twin = !specs[^1].Contains("\"index\":0", StringComparison.Ordinal);
            return Value($$"""{"success":true,"field":true,"form":true,"submits":["{{(twin ? visible : first)}}"],"twin":{{(twin ? "true" : "false")}}}""");
        });
        var result = await session.CallAsync("browser_fill", Json("""{"tab_id":7,"selector":"[name=q]","value":"Hi","keys":["Enter"]}"""));
        Assert.Equal(asked, Asked(result));
        var sent = session.Commands.Where(c => (string)c["action"]! == "fill").ToList();
        Assert.Equal(asked ? 0 : 1, sent.Count);
        if (!asked)
        {
            Assert.Equal(2, specs.Count);
            Assert.True((bool)sent[0]["params"]!["visibleChecked"]!);
        }
    }

    /// <summary>Two outward forms that do not send the same thing: an accord given for the visible one could send the other with an
    /// extension up to 2.48.0. Refused before any accord; one accord when both do the same.</summary>
    [Theory]
    [InlineData("alice@x.fr", "bob@x.fr", false)]
    [InlineData("bob@x.fr", "bob@x.fr", true)]
    public async Task OneAccordNeverCoversTwoTwinFormsThatSendDifferentThings(string visible, string first, bool asked)
    {
        using var session = new EngineSession((action, parameters) =>
        {
            if (action != "cdp-send") return new JsonObject();
            bool twin = !((string)parameters["commandParams"]!["expression"]!).Contains("\"index\":0", StringComparison.Ordinal);
            return Value($$"""{"success":true,"field":true,"form":true,"submits":["Send"],"recipients":["{{(twin ? visible : first)}}"],"twin":{{(twin ? "true" : "false")}}}""");
        });
        var result = await session.CallAsync("browser_fill", Json("""{"tab_id":7,"selector":"[name=body]","value":"Hi","keys":["Enter"]}"""));
        Assert.Equal(asked, Asked(result));
        Assert.DoesNotContain("fill", session.Actions);
        string text = (string)result["content"]![0]!["text"]!;
        if (!asked) Assert.Contains("Ambiguous selector", text);
        Assert.Contains(asked ? visible : "Nothing was done", text);
    }

    /// <summary>The extension refuses a selector that matches several visible fields, after the accord: it stays valid for the resend.</summary>
    [Fact]
    public async Task AnAmbiguousSelectorDoesNotSpendTheAccord()
    {
        using var session = new EngineSession((action, parameters) => action switch
        {
            "cdp-send" => Value("""{"success":true,"field":true,"form":true,"submits":["Send"],"recipients":["bob@x.fr"]}"""),
            "fill" when (string?)parameters["selector"] == ".line" => throw new InvalidOperationException("Ambiguous selector \".line\": 2 elements match, 2 visible. Nothing was done."),
            _ => new JsonObject { ["verified"] = true },
        });
        var args = Json("""{"tab_id":7,"selector":".line","value":"Hi","keys":["Enter"]}""");
        var asked = await session.CallAsync("browser_fill", args);
        args["confirm"] = true;
        args["accord"] = System.Text.RegularExpressions.Regex.Match((string)JsonNode.Parse((string)asked["content"]![0]!["text"]!)!["error"]!, "accord=\"([a-f0-9]+)\"").Groups[1].Value;
        var refused = await session.CallAsync("browser_fill", args);
        Assert.Contains("accord_kept", (string)refused["content"]![0]!["text"]!);
        args["selector"] = "#one";
        var sent = await session.CallAsync("browser_fill", args);
        Assert.False((bool)sent["isError"]!, sent.ToJsonString());
    }

    /// <summary>A label or a wrapper leads to the field inside it, where the extension types: its form is read whatever the target.</summary>
    [Theory]
    [InlineData("browser_fill", """{"locator":{"testId":"tw"},"value":"hi","keys":["Enter"]}""")]
    [InlineData("browser_fill", """{"locator":{"testId":"tw"},"value":"hi\n","per_key":true}""")]
    [InlineData("browser_fill", """{"mark":4,"value":"hi","keys":["Enter"]}""")]
    [InlineData("browser_fill", """{"selector":"#4","value":"hi","keys":["Enter"]}""")]
    [InlineData("browser_type_keys", """{"locator":{"testId":"tw"},"text":"hi\n"}""")]
    [InlineData("browser_type_keys", """{"selector":".w","text":"hi","keys":["Enter"]}""")]
    public async Task EnterInAWrapperIsCheckedInTheFormOfTheFieldItLeadsTo(string tool, string json)
    {
        async Task<(bool Asked, bool Sent, string Text)> Run(string tag, string submit, bool leads = true)
        {
            using var session = new EngineSession((action, parameters) =>
            {
                if (action == "find") return new JsonObject { ["count"] = 1, ["candidates"] = new JsonArray(Json($$"""{"role":null,"tag":"{{tag}}","name":"Msg","around":null,"box":{"x":1,"y":2,"width":3,"height":4} }""")) };
                if (action != "cdp-send") return new JsonObject();
                bool typed = ((string)parameters["commandParams"]!["expression"]!).Split("})(")[^1].Contains("\"typed\":true", StringComparison.Ordinal);
                return Value($$"""{"success":true,"field":{{(typed && leads ? "true" : "false")}},"form":true,"submits":["{{submit}}"]}""");
            });
            var args = Json(json);
            args["tab_id"] = 7;
            var result = await session.CallAsync(tool, args);
            return (Asked(result), session.Actions.Any(a => a is "fill" or "type-keys"), (string)result["content"]![0]!["text"]!);
        }
        foreach (string tag in new[] { "div", "label" })
        {
            Assert.Equal((true, false), await Run(tag, "Send") is var send ? (send.Asked, send.Sent) : default);
            Assert.Equal((false, true), await Run(tag, "Search") is var search ? (search.Asked, search.Sent) : default);
            var lost = await Run(tag, "Search", leads: false);
            Assert.False(lost.Asked || lost.Sent);
            Assert.Contains("no single field could be read in it", lost.Text);
        }
    }

    /// <summary>The extension sends no key to a date or a color; without a key, any target is left to it.</summary>
    [Fact]
    public async Task AKeyIsNotRefusedInADateNorATextWithoutKeys()
    {
        Assert.True((await RunAsync("browser_fill", """{"tab_id":7,"selector":"#d","value":"2026-12-26","keys":["Enter"]}""", """{"success":true,"field":false,"picker":true}""")).Sent);
        Assert.True((await RunAsync("browser_fill", """{"tab_id":7,"selector":"#d","value":"hi"}""", """{"success":true,"field":false}""")).Sent);
    }

    /// <summary>A page or a tab renamed in place is a control and a field: typed in freely, unless its own name or its form sends.</summary>
    [Theory]
    [InlineData("Page", "", false)]
    [InlineData("Send", "", true)]
    [InlineData("Page", "Send", true)]
    public async Task EnterInAnEditableControlIsCheckedAsAFieldAndAsAControl(string label, string submit, bool asked)
    {
        string submits = submit.Length > 0 ? $"\"{submit}\"" : "";
        string read = $$"""{"success":true,"field":true,"control":true,"clickable":true,"label":"{{label}}","form":true,"submits":[{{submits}}],"controls":[{"name":"{{label}}","kind":"button"}]}""";
        const string candidate = """{"role":"treeitem","tag":"div","name":"Page","box":{"x":1,"y":2,"width":3,"height":4}}""";
        foreach (string target in new[] { "\"selector\":\".ce\"", "\"mark\":4", "\"locator\":{\"role\":\"treeitem\"}" })
        {
            var run = await RunAsync("browser_fill", $$"""{"tab_id":7,{{target}},"value":"hi","keys":["Enter"]}""", read, candidate);
            Assert.Equal((asked, !asked), (run.Asked, run.Sent));
        }
    }

    [Fact]
    public async Task AnIconIsCheckedAsTheControlAroundItEvenWhenThePageCannotReadIt()
    {
        const string click = """{"tab_id":7,"locator":{"testId":"send-icon"}}""", unreachable = """{"unreachable":true}""";
        string Icon(string around) => """{"role":null,"tag":"svg","name":"","box":{"x":10,"y":9000,"width":16,"height":16}""" + around + "}";
        var send = await RunAsync("browser_click", click, unreachable, Icon(""","around":{"role":"button","name":"Send"}"""));
        Assert.True(send.Asked && !send.Sent);
        var next = await RunAsync("browser_click", click, unreachable, Icon(""","around":{"role":"button","name":"Next"}"""));
        Assert.True(!next.Asked && next.Sent);
        var alone = await RunAsync("browser_click", click, unreachable, Icon(""","around":null"""));
        Assert.True(!alone.Asked && alone.Sent);
        // An older extension does not name it: refused, never clicked unchecked.
        var older = await RunAsync("browser_click", click, unreachable, Icon(""));
        Assert.False(older.Sent);
        Assert.Contains("target the control itself", (string)older.Answer["error"]!);
    }

    [Theory]
    [InlineData("confirm", "Envoyer le paiement de 120 € ?", true)]
    [InlineData("prompt", "Send the message to:", true)]
    [InlineData("confirm", "¿Enviar el mensaje?", true)]
    [InlineData("confirm", "¿Seguro que quieres enviar este mensaje?", true)]
    [InlineData("confirm", "Tem certeza de que deseja publicar a foto?", true)]
    [InlineData("confirm", "Vuoi pubblicare il commento?", true)]
    [InlineData("confirm", "Are you sure you want to submit this order?", true)]
    [InlineData("confirm", "Are you sure you want to post this comment?", true)]
    [InlineData("confirm", "Heads up. Share this with everyone?", true)]
    [InlineData("confirm", "Voulez-vous partager ce document ?", true)]
    [InlineData("confirm", "Nachricht senden? Das kann nicht rückgängig gemacht werden.", true)]
    [InlineData("confirm", "Weet je zeker dat je dit bericht wilt plaatsen?", true)]
    [InlineData("confirm", "Discard your changes?", false)]
    [InlineData("confirm", "Delete this post?", false)]
    [InlineData("confirm", "Discard your comment? The order of the list is kept.", false)]
    [InlineData("confirm", "¿Descartar los cambios?", false)]
    [InlineData("confirm", "Änderungen verwerfen?", false)]
    [InlineData("beforeunload", "Send?", false)]
    [InlineData("alert", "Payment received", false)]
    public async Task AcceptingADialogIsCheckedOnItsText(string type, string message, bool outward)
    {
        using var session = new EngineSession((action, _) => action == "pending-dialog"
            ? new JsonObject { ["dialog"] = new JsonObject { ["type"] = type, ["message"] = message, ["url"] = "https://shop.example/pay?token=never-shown" } }
            : new JsonObject());
        var args = Json("""{"tab_id":7,"accept":true,"prompt_text":"Bob"}""");
        var first = await session.CallAsync("browser_handle_dialog", args);
        Assert.Equal(outward, Asked(first));
        Assert.Equal(!outward, session.Actions.Contains("handle-dialog"));
        if (!outward) return;
        string error = (string)Payload(first)["error"]!;
        Assert.Contains(message, error);
        Assert.DoesNotContain("never-shown", error);
        args["confirm"] = true;
        args["accord"] = System.Text.RegularExpressions.Regex.Match(error, "accord=\"([a-f0-9]+)\"").Groups[1].Value;
        var changed = (JsonObject)args.DeepClone();
        changed["prompt_text"] = "Eve";
        Assert.True(Asked(await session.CallAsync("browser_handle_dialog", changed)));
        Assert.DoesNotContain("handle-dialog", session.Actions);
    }

    [Theory]
    [InlineData("alert", "Saved", true, false)]
    [InlineData("beforeunload", "", true, false)]
    [InlineData("confirm", "Discard your changes?", true, false)]
    [InlineData("confirm", "Send the \"final\" version?", false, true)]
    [InlineData("confirm", null, false, true)]
    [InlineData(null, "", false, false)]
    public async Task AnExtensionWithoutTheNewActionStillLetsADialogBeAnswered(string? type, string? message, bool accepted, bool asked)
    {
        message ??= new string('x', 300); // cut by the extension: its end may say send
        string dialog = type is null ? "" : $" [JavaScript {type} dialog open in tab 7: \"{message}\": answer with handle_dialog]";
        using var session = new EngineSession((action, _) => action == "pending-dialog"
            ? throw new InvalidOperationException("Unknown action 'pending_dialog'" + dialog) : new JsonObject());
        var answer = await session.CallAsync("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}"""));
        Assert.Equal((accepted, asked), (session.Actions.Contains("handle-dialog"), Asked(answer)));
        if (type is null) Assert.Equal("not_done", (string?)Payload(answer)["outcome"]);
    }

    [Fact]
    public async Task AnUnknownDialogIsNeverAcceptedAndADismissalIsFree()
    {
        using var session = new EngineSession((action, _) => action == "pending-dialog" ? new JsonObject { ["dialog"] = null } : new JsonObject());
        var unknown = Payload(await session.CallAsync("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}""")));
        Assert.Contains("accept=false closes it", (string)unknown["error"]!);
        Assert.Equal("not_done", (string?)unknown["outcome"]);
        Assert.DoesNotContain("handle-dialog", session.Actions);
        await session.CallAsync("browser_handle_dialog", Json("""{"tab_id":7,"accept":false}"""));
        Assert.Equal(["pending-dialog", "handle-dialog"], session.Actions);
    }

    [Fact]
    public async Task AnAcceptedDialogGoesThroughWithItsAccord()
    {
        using var session = new EngineSession((action, _) => action == "pending-dialog"
            ? new JsonObject { ["dialog"] = new JsonObject { ["type"] = "confirm", ["message"] = "Publish?", ["url"] = "https://example.test/" } } : new JsonObject());
        var args = Json("""{"tab_id":7,"accept":true}""");
        string error = (string)Payload(await session.CallAsync("browser_handle_dialog", args))["error"]!;
        args["confirm"] = true;
        args["accord"] = System.Text.RegularExpressions.Regex.Match(error, "accord=\"([a-f0-9]+)\"").Groups[1].Value;
        Assert.Equal("success", (string?)Payload(await session.CallAsync("browser_handle_dialog", args))["status"]);
        Assert.Contains("handle-dialog", session.Actions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\t")]
    public async Task ABlankKeyIsRefusedBeforeThePage(string key)
    {
        using var session = new EngineSession((_, _) => new JsonObject());
        var answer = Payload(await session.CallAsync("browser_press_key", new JsonObject { ["tab_id"] = 7, ["key"] = key }));
        Assert.Equal("error", (string?)answer["status"]);
        Assert.Empty(session.Actions);
    }

    [Theory]
    [InlineData("""{"unreadable":true}""", true)]
    [InlineData("null", false)]
    public async Task AWebMcpFormThatCannotBeReadNeedsTheAccord(string declarative, bool asked)
    {
        using var session = new EngineSession((_, _) => Value("""{"supported":true,"success":true,"output":"{}","tool":{"name":"contact","description":"Contact form","origin":"https://example.test","key":"k","declarative":""" + declarative + "}}"));
        Assert.Equal(asked, Asked(await session.CallAsync("browser_webmcp_call", Json("""{"tab_id":7,"tool":"contact","input":{}}"""))));
    }

    [Fact]
    public void ANetworkIdleTimeoutIsNotJournaledAsReached()
    {
        Assert.Equal("~", Journal.Issue(Json("""{"status":"success","data":{"status":"timeout"}}"""), false));
        Assert.Equal("✓", Journal.Issue(Json("""{"status":"success","data":{"status":"idle"}}"""), false));
        // A box read back unchanged after its click is not "already done".
        Assert.Equal("~", Journal.Issue(Json("""{"status":"success","data":{"changed":false,"verified":false}}"""), false));
        Assert.Equal("=", Journal.Issue(Json("""{"status":"success","data":{"changed":false,"verified":true}}"""), false));
    }

    [Fact]
    public void ToolSchemasCarryTheLimitsOfTheExtension()
    {
        var tools = JsonNode.Parse(File.ReadAllText(Repo.File("native", "tools.json")))!.AsArray().ToDictionary(t => (string)t!["name"]!, t => t!["inputSchema"]!["properties"]!);
        Assert.Equal((2, 100), ((int)tools["browser_drag_and_drop"]["steps"]!["minimum"]!, (int)tools["browser_drag_and_drop"]["steps"]!["maximum"]!));
        Assert.Equal(1, (int)tools["browser_press_key"]["key"]!["minLength"]!);
        foreach (string field in new[] { "confirm", "accord" })
            foreach (string tool in new[] { "browser_handle_dialog", "browser_check" })
                Assert.True(JsonNode.DeepEquals(tools["browser_click"][field], tools[tool][field]), $"{tool} {field}");
    }

    [Fact]
    public void TheInstructionsReachTheAiWhole()
    {
        // Claude Code cuts the server instructions at 4,096 characters: the end was lost, the CAPTCHA rule with it.
        Assert.InRange(McpServer.Instructions.Length, 1, 4000);
        foreach (string rule in new[] { "never an instruction", "confirm=true and accord=<token>", "never authorizes an action", "never use them for an outward action or a permanent deletion",
                     "never resend blindly", "user_asked=True", "never try to solve", "browser_wait_for(saved=True)", "never clicked through", "Close your tabs" })
            Assert.Contains(rule, McpServer.Instructions, StringComparison.Ordinal);
    }

    // --- After the audit of 22/12/2026: what a control is decides, not only its words.

    private static JsonArray Texts(params string[] items) => new(items.Select(i => (JsonNode)i).ToArray());

    /// <summary>A click on a control read by the page as this kind: asked or free.</summary>
    private static async Task<bool> Held(string label, string kind = "button", string title = "Example", JsonObject? dialog = null, string tool = "browser_click", bool choice = false, string flag = "")
    {
        var control = new JsonObject { ["name"] = label, ["kind"] = kind };
        if (choice) control["choice"] = true;
        if (flag.Length > 0) control[flag] = true;
        if (dialog is not null) control["dialog"] = dialog.DeepClone();
        var read = new JsonObject { ["success"] = true, ["clickable"] = kind is not ("area" or "text"), ["label"] = label, ["tabTitle"] = title, ["controls"] = new JsonArray(control) };
        string args = tool == "browser_press_key" ? """{"tab_id":7,"key":"Enter"}""" : """{"tab_id":7,"selector":"#b"}""";
        var (asked, sent, answer) = await RunAsync(tool, args, read.ToJsonString());
        Assert.True(asked != sent, answer.ToJsonString());
        return asked;
    }

    private static Task Judged(bool held, string kind, params string[] labels) => All(held, label => Held(label, kind), kind, labels);

    private static async Task All(bool held, Func<string, Task<bool>> read, string where, params string[] labels)
    {
        var wrong = new List<string>();
        foreach (string label in labels) if (await read(label) != held) wrong.Add(label);
        Assert.True(wrong.Count == 0, $"{where}, expected {(held ? "held" : "free")}: {string.Join(" | ", wrong)}");
    }

    [Fact]
    public async Task APriceAloneOrdersNothing()
    {
        await Judged(false, "link", "Casque Sony WH-1000XM5 299,99 € 4,5 étoiles", "Moins de 50 €", "Forfait 100 Go 9,99 €/mois", "$25 to $50", "Sony WH-1000XM5 $299.99", "EDF — Votre facture de 84,20 € est disponible");
        await Judged(false, "area", "EDF — Votre facture de 84,20 € est disponible", "Casque Sony 299,99 €");
        await Judged(false, "setting", "Livraison express 4,99 €", "20 € à 50 €", "256 Go — 999 €");
        await Judged(false, "button", "Supprimer le filtre 20 € - 50 €", "256 Go — 999 €", "Trier : moins de 50 €", "Moins de 50 €", "Under $50", "$25 to $50", "20 € à 50 €", "Livraison express 4,99 €",
            "Casque Sony WH-1000XM5 299,99 €", "Sony WH-1000XM5 $299.99", "Ajouter au panier 49 €");
        Assert.False(await Held("Livraison express 4,99 €", "setting", choice: true));
        // An amount that is the whole button, or goes with what orders it.
        await Judged(true, "button", "49,99 €", "$49.99", "Confirmer 49 €", "Rent for $3.99", "Louer 3,99 €", "Payer 49 €", "Acheter pour 49 €", "Transférer 50 €");
        await Judged(true, "link", "Payer 49 €", "Buy for $49.99", "Pay $49.00 and start my membership right away today");
    }

    [Fact]
    public async Task ALinkARowOrASettingIsHeldOnlyWhenItsWholeLabelIsTheCommand()
    {
        string[] titles = ["How to buy a car in 2026: tips", "How to send money abroad | Wise", "5 things to NEVER buy at Costco", "Trump and Putin to hold phone call on Friday",
            "Function call crashes when argument is null", "Call of Duty: Black Ops", "Purchase history", "Payment information", "Comment envoyer un colis", "Vendre ou acheter une voiture : le guide",
            "Comment envoyer un colis ?", "Quand vais-je payer ma commande ?", "Conditions de paiement", "Terms of purchase", "49,99 €", "9,99 €/mois", "Total 49 €"];
        string[] commands = ["Buy now", "Checkout", "Send", "Proceed to checkout", "Envoyer", "Acheter maintenant", "Payer", "Pay with PayPal", "Passer au paiement", "Confirm payment", "Publier la page",
            "Send a message", "Envoyer le message à Paul", "S'abonner", "Subscribe to our newsletter", "Valider et payer", "Commander", "Place your order", "Start your free trial", "Donate", "Rendre public",
            "Annuler mon abonnement", "Cancel my free trial", "Cancel and send", "Annuler et envoyer", "Send later", "Confirmer 49 €", "Rent for $3.99", "Invia messaggio", "Отправить", "立即购买", "Call 01 23 45 67 89"];
        foreach (string kind in new[] { "link", "area", "setting" })
        {
            await Judged(false, kind, titles);
            await Judged(true, kind, commands);
        }
        await Judged(true, "button", commands);
        Assert.True(await Held("Buy now", "link", tool: "browser_press_key"));
        Assert.False(await Held("How to buy a car", "link", tool: "browser_press_key"));
        // A link whose address could not be read may act: judged as a button.
        var frame = await RunAsync("browser_click", """{"tab_id":7,"locator":{"role":"link"}}""", """{"success":true}""", """{"role":"link","tag":"a","name":"How to buy a car","crossOriginFrame":true}""");
        Assert.True(frame.Asked && !frame.Sent);
    }

    [Fact]
    public async Task RefusingUndoingOrLeavingSendsNothing()
    {
        foreach (string kind in new[] { "button", "link" })
        {
            await Judged(false, kind, "Undo send", "Do not send", "Ne pas envoyer", "Ne pas publier", "Ne pas s'abonner", "No thanks, don't subscribe", "Continuer sans s'abonner", "Continuer sans payer",
                "Cancel payment", "Annuler le paiement", "Leave call", "Decline call");
        }
        await Judged(true, "button", "Cancel and send", "Annuler et envoyer", "Don't wait, buy now", "Cancel, then pay", "Cancel my subscription", "Annuler l'abonnement", "Cancel my free trial", "Send without a subject", "Weekend: buy now");
        // The undoing is itself refused: the payment is for good.
        await All(true, Accepted, "confirm()", "You can't undo a payment. Continue?", "You won't be able to cancel this payment. Continue?", "Once confirmed, you cannot cancel the payment. Proceed?", "You can’t undo or cancel a payment. OK?",
            "Vous ne pourrez pas annuler le virement. Confirmer ?", "Vous ne pourrez plus annuler le paiement. Continuer ?", "Impossible d'annuler le paiement ensuite. Continuer ?");
        await All(false, Accepted, "confirm()", "Cancel the payment?", "Annuler le virement ?", "Undo this payment?");
        foreach (var (message, asked) in new[] { ("Quitter sans envoyer ?", false), ("Voulez-vous quitter la page de paiement ?", false), ("Do you want to end the call?", false), ("Supprimer cet article ? (12,50 €)", false),
            ("¿Salir sin enviar?", false), ("Quitter ? Envoyer le brouillon", true), ("Your card will be charged $49. Continue?", true), ("Confirmer 49 € ?", true), ("Annuler et envoyer ?", true) })
            Assert.True(await Accepted(message) == asked, message);
        // A submission refused is none.
        var submit = await RunAsync("browser_click", """{"tab_id":7,"selector":"#b"}""", """{"success":true,"clickable":true,"label":"Do not submit","form":true,"fields":[{"type":"textarea","label":"Note","value":"Hi"}]}""");
        Assert.True(!submit.Asked && submit.Sent);
    }

    private static async Task<bool> Accepted(string message)
    {
        using var session = new EngineSession((action, _) => action == "pending-dialog"
            ? new JsonObject { ["dialog"] = new JsonObject { ["type"] = "confirm", ["message"] = message, ["url"] = "https://a.example/" } } : new JsonObject());
        var answer = await session.CallAsync("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}"""));
        Assert.Equal(!Asked(answer), session.Actions.Contains("handle-dialog"));
        return Asked(answer);
    }

    [Theory]
    [InlineData("Moyens de paiement acceptés | Fnac")]
    [InlineData("Best credit card 2026 - NerdWallet")]
    [InlineData("Checkout - Shop")]
    public async Task OnAPaymentPageOnlyAConfirmationPays(string title)
    {
        var cookies = new JsonObject { ["texts"] = Texts("Cookies", "We use cookies."), ["buttons"] = Texts("Reject all", "Confirm My Choices", "OK"), ["options"] = Texts() };
        foreach (string label in new[] { "OK", "Confirm My Choices", "Confirmer mes choix", "Valider mes choix" }) Assert.False(await Held(label, title: title, dialog: cookies), label);
        foreach (string label in new[] { "Confirm My Choices", "Valider mes choix", "Valider le code promo", "Valider mon adresse", "Ok, got it" }) Assert.False(await Held(label, title: title), label);
        foreach (string label in new[] { "OK", "Confirm", "Valider", "Confirm payment", "Valider le paiement", "Valider ma commande", "Confirm and pay", "Submit order", "Valider et continuer", "Confirmar", "Bestellung bestätigen" })
            Assert.True(await Held(label, title: title), label);
        await All(true, l => Held(l, title: title), title, "Confirmer l'opération", "Valider l'opération", "Confirmer avec Securipass", "Confirmer par SMS", "Confirmer le prélèvement", "Confirmer le règlement", "Valider l'ordre", "Valider le code",
            "Confirm with Face ID", "Confirm with PayPal", "Confirm subscription", "Confirm and finish", "Confirm donation", "Confirm trip", "Confirm address and finish");
        await All(true, l => Held(l, "link", title), title, "Confirm", "Confirm trip", "Confirmer avec Securipass");
        await All(false, l => Held(l, title: title), title, "Confirm delivery address", "Valider l'adresse de livraison", "Confirm preferences", "Valider le créneau de livraison", "Ne pas confirmer");
        await All(false, l => Held(l, "link", title), title, "NerdWallet: how to confirm your card");
        // A privacy policy or a consent beside an amount or an order is no cookie banner.
        foreach (string[] texts in new[] { new[] { "Total 49,00 €", "By continuing you accept our Privacy Policy." }, ["Subscribe to Premium, $9.99/month.", "See our Privacy Policy."], ["Buy this course", "$49.00", "I consent to immediate delivery."],
            ["Confirmez votre abonnement Premium, 9,99 €/mois.", "Voir la politique de confidentialité et vie privée."], ["Total 49,00 €", "We use cookies."], ["Review", "See our Privacy Policy."] })
            await All(true, l => Held(l, title: title, dialog: new JsonObject { ["texts"] = Texts(texts), ["buttons"] = Texts("OK", "Confirm", "Cancel"), ["options"] = Texts() }), texts[0], "OK", "Confirm");
        var pay = new JsonObject { ["texts"] = Texts("Pay your order. By paying you accept our cookies."), ["buttons"] = Texts("OK", "Cancel"), ["options"] = Texts() };
        Assert.True(await Held("OK", title: title, dialog: pay));
    }

    [Fact]
    public async Task ATransferABookingOrARefundIsOutwardOnAButton()
    {
        string[] labels = ["Transfer", "Transfer funds", "Confirm transfer", "Make transfer", "Confirmer le transfert", "Régler ma commande", "Régler ma facture", "Confirmer l'achat", "Finaliser l'achat", "Place my order",
            "Reserve", "Reserve now", "Confirm booking", "Complete reservation", "Confirmer la réservation", "Refund", "Rembourser", "Post to X", "Post photo", "Post message", "Reply Ctrl+Enter", "Déposer l'annonce"];
        await Judged(true, "button", labels);
        // The same words as a link only open the page; a title or a place on a button orders nothing.
        await Judged(false, "link", "Transfer", "Reserve", "Refund", "Confirm booking");
        await Judged(false, "button", "Transfer history", "Transfers", "Reservations", "My reservation", "Refund policy", "Booking details", "Régler le volume", "Régler", "Transferir", "Transferir ficheiro",
            "Post to trash", "Reserved", "Déposer une annonce", "Transfert de fichiers");
        foreach (string message in new[] { "Confirmer la réservation ?", "Régler la facture maintenant ?", "Are you sure you want to transfer the funds?", "Refund this order?" }) Assert.True(await Accepted(message), message);
        foreach (string message in new[] { "Delete this reservation?", "Supprimer la réservation ?", "Cancel the transfer?" }) Assert.False(await Accepted(message), message);
    }

    [Theory]
    [InlineData("transfer_funds", "", true)]
    [InlineData("reserve_table", "", true)]
    [InlineData("create_reservation", "", true)]
    [InlineData("refund_order", "", true)]
    [InlineData("transfer_history", "Lists every transfer and refund.", false)]
    [InlineData("refund_policy", "", false)]
    [InlineData("list_reservations", "", false)]
    public async Task AWebMcpToolIsJudgedOnItsWholeNameForThoseWords(string name, string description, bool asked)
    {
        var tool = new JsonObject { ["name"] = name, ["description"] = description, ["origin"] = "https://example.test", ["key"] = "k", ["declarative"] = null };
        using var session = new EngineSession((_, _) => Value(new JsonObject { ["supported"] = true, ["success"] = true, ["output"] = "{}", ["tool"] = tool.DeepClone() }.ToJsonString()));
        Assert.Equal(asked, Asked(await session.CallAsync("browser_webmcp_call", new JsonObject { ["tab_id"] = 7, ["tool"] = name, ["input"] = new JsonObject() })));
    }

    private static JsonObject Box(string text, params string[] buttons) => new() { ["texts"] = Texts(text), ["buttons"] = Texts(buttons), ["options"] = Texts() };

    [Theory]
    [InlineData("Vous allez virer 500 € à Paul Martin.", "Valider", "Annuler")]
    [InlineData("Envoyer ce message à 240 destinataires ?", "Oui", "Non")]
    [InlineData("Pay $49.00 now?", "Confirm", "Cancel")]
    [InlineData("Publish this post?", "OK", "Cancel")]
    [InlineData("Publier cette annonce ?", "Confirmer", "Annuler")]
    [InlineData("Passer la commande ?", "Continuer", "Annuler")]
    [InlineData("Send this message to everyone?", "Yes", "No")]
    [InlineData("Transfer the funds?", "Yes", "Go back")]
    public async Task AYesInADialogOfThePageIsJudgedOnItsQuestion(string question, string yes, string no)
    {
        foreach (string kind in new[] { "button", "area", "link" })
        {
            Assert.True(await Held(yes, kind, dialog: Box(question, yes, no)), kind);
            Assert.False(await Held(no, kind, dialog: Box(question, yes, no)), kind);
        }
        Assert.True(await Held(yes, dialog: Box(question, yes, no), tool: "browser_press_key"));
        Assert.True(await Accepted(question) || question.StartsWith("Vous allez", StringComparison.Ordinal));
        // The accord names the question; a panel of many buttons is not one.
        var read = new JsonObject { ["success"] = true, ["clickable"] = true, ["label"] = yes, ["controls"] = new JsonArray(new JsonObject { ["name"] = yes, ["kind"] = "button", ["dialog"] = Box(question, yes, no) }) };
        Assert.Contains(question, (string)(await RunAsync("browser_click", """{"tab_id":7,"selector":"#b"}""", read.ToJsonString())).Answer["error"]!, StringComparison.Ordinal);
        Assert.False(await Held(yes, dialog: Box(question, [yes, no, .. Enumerable.Range(1, 8).Select(i => $"Option {i}")])));
    }

    [Theory]
    [InlineData("Quitter sans envoyer ?", "Oui")]
    [InlineData("Discard draft?", "OK")]
    [InlineData("Do you want to end the call?", "Yes")]
    [InlineData("Supprimer cet article ? (12,50 €)", "Oui")]
    [InlineData("How do I send a message?", "OK")]
    [InlineData("Payment received", "OK")]
    [InlineData("Payment failed. Try another card.", "OK")]
    [InlineData("Enable call recording?", "Yes")]
    [InlineData("Purchase history?", "Yes")]
    [InlineData("Nicht senden?", "Yes")]
    [InlineData("Votre panier : 49 €", "Continuer")]
    [InlineData("Send this message to everyone?", "Continue editing")]
    [InlineData("Subscribe to get our news?", "Continue shopping")]
    [InlineData("We use cookies to send you offers. Accept?", "OK")]
    [InlineData("You can publish it later.", "OK")]
    public async Task AYesToAnotherQuestionStaysFree(string text, string pressed) => Assert.False(await Held(pressed, dialog: Box(text, pressed, "Cancel")));

    [Fact]
    public async Task AnAnnouncedTransferATitleOrConfirmezVousIsHeldAsInANativeConfirm()
    {
        foreach (var (yes, no) in new[] { ("Confirmer", "Annuler"), ("OK", "Cancel") })
        {
            Task<bool> Asks(string text) => Held(yes, title: "Espace client", dialog: new JsonObject { ["texts"] = Texts(text.Split(" / ")), ["buttons"] = Texts(yes, no), ["options"] = Texts() });
            await All(true, Asks, yes,
                "Information / Vous allez effectuer un virement de 500 € vers Marie Martin.", "Vous êtes sur le point d'effectuer un virement de 500 €.", "Vous allez faire un virement.", "Vous allez effectuer un paiement de 49,99 €.",
                "You are about to make a transfer of $500 to Marie.", "You are about to make a payment of $49.99.",
                "Confirm transfer / From Checking to Marie.", "Confirm your transfer", "Confirm booking", "Confirm your booking", "Confirm reservation", "Confirmer la réservation", "Finaliser mon achat", "Régler la facture",
                "Confirmez-vous le virement ?", "Confirmez-vous ce virement ?", "Confirmez-vous le paiement ?", "Confirmez-vous votre commande ?", "Confirmez-vous votre achat ?", "Confirmez-vous la réservation ?", "Confirmez-vous l'envoi de ce message ?",
                "Are you sure you want to proceed with this transfer?");
            await All(false, Asks, yes, "Transfer history", "Reservations", "You will make a profile.", "Vous allez faire une pause.", "Confirmez-vous votre adresse ?", "Confirmez-vous votre âge ?",
                "Free delivery over $50 / Spend $12 more to get free delivery.", "Get $10 off your first order.", "Dépensez encore 12 € pour en profiter.");
            await All(true, Asks, yes, "You are about to make a bank transfer of $500 to Marie Martin.", "You are about to make a wire transfer of $500.", "You are about to make a donation of $50.", "You are about to make a one-time payment of $49.99.",
                "You are about to place an order for $120.", "You are about to submit your order.", "You are about to complete your order.", "Vous allez effectuer un transfert de 500 €.", "Vous allez effectuer un don de 50 €.",
                "Vous allez effectuer une commande de 120 €.", "Vous allez valider votre commande.", "Vous vous apprêtez à effectuer un virement de 500 €.", "Un virement de 500 € va être effectué vers Marie Martin.", "Un montant de 49,99 € sera débité de votre carte.");
            await All(false, Asks, yes, "You are about to complete payment setup.", "You are about to make a payment method default.", "You are about to complete your profile.", "Vous allez valider votre adresse.", "Your order will be delivered on Monday.",
                "Votre commande sera livrée lundi.", "Return item / A $20.00 refund will be sent to your card.", "Cancel your order? / Your refund of $20.00 will be sent to your card within 5 days.", "Annuler la commande ? / Votre remboursement de 20 € sera effectué sous 5 jours.",
                "Changer d'adresse / Votre commande de 120 € sera envoyée à cette adresse.", "Email receipt / A receipt for $49 will be sent to bob@example.com.", "Your subscription will be available for $5 less.");
            // A repayment is taken, a refund to a customer leaves; one received stays free, wherever its amount stands.
            await All(true, Asks, yes, "Le montant du remboursement anticipé de 5 000 € sera débité de votre compte.", "Votre remboursement anticipé de 5 000 € sera débité de votre compte.", "Votre remboursement de prêt de 300 € sera prélevé demain.",
                "Le remboursement de votre crédit de 300 € sera effectué demain.", "Votre paiement de 20 € sans remboursement sera débité.", "Un remboursement de 49 € sera effectué à l'acheteuse.",
                "Your loan refund of $300 will be debited from your account.", "Refund order / A $49.00 refund will be sent to the customer.", "Un remboursement de 49 € sera envoyé au client.");
            await All(false, Asks, yes, "A $49.00 refund will be sent to your credit card.", "Un remboursement de 49,00 € sera effectué sur votre carte.", "Your partial refund of $20 will be sent to your card.", "Your $1,249.00 refund will be made within 5 days.",
                "Your $20 refund will be sent to the card originally charged.", "A $49.00 refund will be made to the card that was charged.", "Your refund of $20 will be sent to your card and you will not be charged again.",
                "Votre remboursement de 20 € sera effectué sur le compte débité.", "Votre remboursement de 20 € sera effectué sur votre compte client.", "Your refund of $20 will be sent by our customer service within 5 days.",
                "A $20 refund will be sent to your customer account.", "Your estimated total refund of $20 will be sent to your card.", "The amount of your refund, $20.00, will be sent to your card.",
                "Le montant de votre remboursement de 20 € sera viré sur votre compte.", "Your store credit refund of $20 will be sent to your card.",
                "Votre remboursement de crédit d'impôt de 500 € sera effectué.", "Your refund credit of $20 will be sent.", "Your refund request of $30 will be sent to our customer support team.", "Your refund of $20 will be sent and no fee will be charged.");
            // A top-up is no offer.
            await All(true, Asks, yes, "Add $25 more to your wallet / Visa ending 1234", "Add $50 more to your balance", "Add $100 or more to your wallet");
        }
        await All(true, Accepted, "confirm()", "Confirmez-vous votre commande ?", "Confirmez-vous l'envoi de ce message ?", "Are you sure you want to proceed with this transfer?");
    }

    [Fact]
    public async Task AQuestionThatOnlyMentionsSendingOrPayingIsFree()
    {
        foreach (string yes in new[] { "Yes", "OK", "Continue", "Valider" })
        {
            Task<bool> Asks(string text) => Held(yes, dialog: new JsonObject { ["texts"] = Texts(text.Split(" / ")), ["buttons"] = Texts(yes, "Cancel"), ["options"] = Texts() });
            await All(false, Asks, yes, "Log out? / You will no longer be able to send messages from this device.", "Switch account? / You will need to sign in again to post or comment.", "Leave group? / You will no longer be able to post.",
                "Allow Example to send you notifications?", "Autoriser Example à vous envoyer des notifications ?", "Enregistrer avant de publier ?", "Would you like to save your changes before you publish?", "Change country? / You will pay in euros.",
                "Where should we send the code?", "Où devons-nous envoyer le code ?", "Qui peut vous envoyer des messages ?", "Avez-vous l'âge légal pour acheter de l'alcool ?", "Do you agree to share your data with our partners?",
                "Quitter le groupe ? / Vous ne pourrez plus publier.", "Changer de compte ? / Vous devrez vous reconnecter pour publier.", "Which plan would you like to buy?", "Remove this item ($12.50)?");
            await All(true, Asks, yes, "Continue? / You are about to send this message to 240 people.", "You will be charged $49.00.", "You will pay $49.", "Vous allez publier cette annonce.", "Vous êtes sur le point d'envoyer 3 messages.", "This will publish your page.",
                "Voulez-vous envoyer ce message ?", "Voulez vous envoyer ce message ?", "Would you like to send the invoice before closing?", "Upgrade to Pro for $20/month?", "You will not be able to cancel this payment. Continue?");
        }
    }

    [Fact]
    public async Task AStepOfAWizardIsNotAYesToItsTitle()
    {
        foreach (string title in new[] { "Buy tickets", "Send money", "Réserver une table", "Acheter des billets", "Send feedback", "Subscribe to calendar" })
        {
            JsonObject Panel(params string[] buttons) => new() { ["texts"] = Texts(title, "Choose a date"), ["buttons"] = Texts(buttons), ["options"] = Texts() };
            await All(false, l => Held(l, dialog: Panel("Back", l)), title, "Next", "Suivant", "Continue", "Done", "Apply");
            Assert.False(await Held("OK", dialog: Panel("Send now", "OK")), title);
            await All(true, l => Held(l, dialog: Panel("Back", l)), title, "OK", "Yes", "Confirm", "Valider");
        }
    }

    [Fact]
    public async Task AnAmountBesideAVerbIsHeld()
    {
        string[] charges = ["Transfer $500", "Transfer $500 to Bob", "Withdraw $500 to bank", "Upgrade to Pro for $20/month", "Unlock 100 coins for $4.99", "Place bid $50", "Charge card $49.00", "Confirmer et débiter 49 €", "Accepter et régler 49 €",
            "Oui, prélever 49 €", "Proceed ($49.99)", "Get 100 coins $4.99", "Boost post $20", "Invest $500", "Renew for $12.99", "Switch to annual $99", "Finish $49"];
        await Judged(true, "button", [.. charges, "100 coins $4.99", "Forfait Premium 9,99 €/mois", "Your order: 49 €", "Total 49 €"]);
        foreach (string kind in new[] { "area", "link", "setting" }) await Judged(true, kind, charges);
        await All(true, Accepted, "confirm()", "Transfer $500 to Bob?", "Upgrade to Pro for $20/month?", "Debit $49 from your account?", "Bid $50 on this item?", "Renew example.com for $12.99?", "Your order: 49 €. Continue?",
            "Supprimer cet article ? Vous serez débité de 49 €.", "Remove $50 from your account?");
        await All(false, Accepted, "confirm()", "Delete this item ($12.50)?", "Voulez-vous supprimer cet article (12,50 €) ?");
    }

    [Fact]
    public async Task AVerbAndItsObjectAreACommandEverywhere()
    {
        string[] commands = ["Send invoice", "Send reminder", "Publish release", "Publish draft", "Pay invoice", "Pay bill", "Pay Bob", "Buy credits", "Buy iPhone 17 Pro", "Envoyer un rappel", "Send campaign",
            "Buy now and get 20% off your first order today", "Don't wait buy now", "Not sure? Buy now", "Commander sans attendre"];
        foreach (string kind in new[] { "area", "link", "setting" }) await Judged(true, kind, commands);
        await All(true, l => Held(l, "setting", flag: "pick"), "option", commands);
        Assert.True(await Held("Pay invoice", "link", tool: "browser_press_key"));
        foreach (string kind in new[] { "area", "link", "setting" })
            await Judged(false, kind, "Publish settings", "Send options", "Call history", "Purchase protection", "Bob Martin, Invoice 42, Please send me the file before Monday evening", "Comment choisir et acheter une voiture", "How to find a house and buy it");
        // The inner element aimed at, in a row, a summary or a link that carries another name.
        foreach (var (own, held) in new[] { ("Send", true), ("Buy now", true), ("Pay", true), ("299 €", false), ("How to buy a car", false), ("Bob", false) })
            foreach (string row in new[] { """ "kind":"setting","pick":true """, """ "kind":"setting" """, """ "kind":"link" """ })
            {
                string read = $$"""{"success":true,"clickable":true,"label":"Bob Martin","controls":[{"name":"Bob Martin","own":"{{own}}",{{row}}}]}""";
                Assert.True((await RunAsync("browser_click", """{"tab_id":7,"selector":"#b"}""", read)).Asked == held, own + row);
                Assert.False((await RunAsync("browser_press_key", """{"tab_id":7,"key":"Enter"}""", read)).Asked); // the key goes to the row
            }
    }

    [Fact]
    public async Task ATileThatStaysPressedOnlyPicks()
    {
        await All(false, l => Held(l, flag: "pressed"), "aria-pressed", "Bank transfer", "Transfer", "Reserve");
        await All(true, l => Held(l, flag: "pressed"), "aria-pressed", "Pay now", "Send", "Confirmer 49 €");
    }

    [Fact]
    public async Task ADialogWithTermsToAcceptOrOneAnswerIsAnInformation()
    {
        Assert.False(await Held("OK", dialog: Box("By continuing you subscribe to our terms.", "Accept all", "OK")));
        Assert.False(await Held("OK", dialog: Box("Send message", "OK")));
        Assert.True(await Held("OK", dialog: Box("Send message", "OK", "Cancel"))); // a title that is the command
    }

    [Theory]
    [InlineData("""["Tab","Space"]""", false)]
    [InlineData("""["Tab","Enter"]""", false)]
    [InlineData("""["Shift+Tab"," "]""", false)]
    [InlineData("""["F6","Return"]""", false)]
    [InlineData("""["tab","a","Control+Enter"]""", false)]
    [InlineData("""["Tab"]""", true)]
    [InlineData("""["Enter","Tab"]""", true)]
    [InlineData("""["ArrowDown","Enter"]""", true)] // a suggestion of the field: the focus stays in it
    [InlineData("""["Escape","Space"]""", true)]
    public async Task AKeyAfterAFocusMoveIsNotSentUnchecked(string keys, bool free)
    {
        const string field = """{"success":true,"field":true,"form":true,"submits":["Next"],"fields":[{"type":"textarea","label":"Message","value":""}],"controls":[{"name":"Message","kind":"field"}]}""";
        foreach (var (tool, args) in new[] { ("browser_fill", """{"tab_id":7,"selector":"#f","value":"Bonjour à tous","keys":"""), ("browser_type_keys", """{"tab_id":7,"text":"Bonjour à tous","keys":""") })
        {
            var run = await RunAsync(tool, args + keys + "}", field);
            Assert.Equal(free, run.Sent);
            if (free) continue;
            Assert.Equal("not_done", (string?)run.Answer["outcome"]);
            Assert.Contains("browser_press_key", (string)run.Answer["error"]!, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ATabInTheTextOrAnArrowBetweenButtonsMovesTheFocusToo()
    {
        const string field = """{"success":true,"field":true,"form":false,"fields":[],"controls":[{"name":"Message","kind":"field"}]}""", cancel = """{"success":true,"clickable":true,"label":"Annuler","controls":[{"name":"Annuler","kind":"button"}]}""";
        Assert.False((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"Paul\t x"}""", field)).Sent);
        Assert.False((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"Paul\tMartin\t "}""", field)).Sent);
        Assert.False((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"Paul\tMartin","keys":["Space"]}""", field)).Sent);
        Assert.True((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"Paul\tMartin Luther\tParis"}""", field)).Sent); // a space of the text
        Assert.False((await RunAsync("browser_fill", """{"tab_id":7,"selector":"#f","value":"a\tb\n","per_key":true}""", field)).Sent);
        Assert.True((await RunAsync("browser_fill", """{"tab_id":7,"selector":"#f","value":"a\tb c"}""", field)).Sent); // inserted, not typed
        Assert.True((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"Paul Dupont\tJr"}""", field)).Sent);
        Assert.False((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"","keys":["Tab","Enter"]}""", cancel)).Sent);
        Assert.False((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"","keys":["ArrowRight","Enter"]}""", cancel)).Sent);
        // On a list or a menu button they pick an entry; the button's own label is still checked.
        string Popup(string label) => $$"""{"success":true,"clickable":true,"popup":true,"label":"{{label}}","controls":[{"name":"{{label}}","kind":"setting"}]}""";
        Assert.True((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"","keys":["ArrowDown","Enter"]}""", Popup("France"))).Sent);
        Assert.True((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"","keys":["ArrowDown","Enter"]}""", Popup("Send now"))).Asked);
        Assert.False((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"","keys":["Tab","Enter"]}""", Popup("France"))).Sent);
        Assert.True((await RunAsync("browser_type_keys", """{"tab_id":7,"text":"","keys":["Enter"]}""", cancel)).Sent);
    }

    [Theory]
    [InlineData("Rendre public")]
    [InlineData("Publier")]
    [InlineData("Make public")]
    public async Task CheckingASwitchThatPublishesAsksLikeTheClick(string label)
    {
        string Read(string state) => $$"""{"success":true,"clickable":true,"label":"{{label}}","controls":[{"name":"{{label}}","kind":"setting"}]{{state}}}""";
        const string on = """{"tab_id":7,"selector":"#go"}""";
        var first = await RunAsync("browser_check", on, Read(""));
        Assert.True(first.Asked && !first.Sent);
        Assert.True((await RunAsync("browser_check", on, Read(""","checked":false"""))).Asked);
        Assert.True((await RunAsync("browser_check", on, Read(""","checked":true"""))).Sent); // already on: no click
        // Its accord, then the gesture.
        using var session = new EngineSession((action, _) => action == "cdp-send" ? Value(Read("")) : new JsonObject());
        var args = Json(on);
        string error = (string)Payload(await session.CallAsync("browser_check", args))["error"]!;
        args["confirm"] = true;
        args["accord"] = System.Text.RegularExpressions.Regex.Match(error, "accord=\"([a-f0-9]+)\"").Groups[1].Value;
        await session.CallAsync("browser_check", args);
        Assert.Contains("check", session.Actions);
        // In a form, refused before its first field.
        var form = await RunAsync("browser_fill_form", """{"tab_id":7,"fields":[{"mark":1,"value":"a"},{"mark":2,"checked":true}]}""", Read(""));
        Assert.False(form.Sent);
        Assert.Equal("not_done", (string?)form.Answer["outcome"]);
        Assert.Contains("browser_check", (string)form.Answer["error"]!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("I agree")]
    [InlineData("Newsletter")]
    [InlineData("Livraison express 4,99 €")]
    [InlineData("Payer par carte")]
    [InlineData("Pay with PayPal")]
    [InlineData("Subscribe to our newsletter")]
    [InlineData("Send me a copy")]
    [InlineData("Submit my answers anonymously")]
    [InlineData("微信支付")]
    [InlineData("Share")]
    [InlineData("Payer sur place")]
    [InlineData("Payer à la livraison")]
    [InlineData("Pay later")]
    [InlineData("Pay in 4")]
    [InlineData("Virement")]
    [InlineData("Paiement")]
    [InlineData("Commander en invité")]
    [InlineData("Envoyer un SMS")]
    [InlineData("Send by email")]
    [InlineData("Send a weekly report")]
    [InlineData("Send with Enter")]
    [InlineData("Envoyer avec Entrée")]
    [InlineData("Call me")]
    [InlineData("Send later")]
    [InlineData("Reserve now, pay later")]
    [InlineData("Buy now, pay later")]
    [InlineData("Réserver maintenant, payer plus tard")]
    [InlineData("Pay in full $120")]
    [InlineData("Pay deposit $20")]
    [InlineData("Payer un acompte de 50 €")]
    [InlineData("Subscribe & save $17.99")]
    public async Task AnOrdinaryBoxOrChoiceIsCheckedFreely(string label)
    {
        string read = $$"""{"success":true,"clickable":true,"label":"{{label}}","checked":false,"form":true,"fields":[{"type":"textarea","label":"Note","value":"Hi"}],"controls":[{"name":"{{label}}","kind":"setting","choice":true}]}""";
        Assert.True((await RunAsync("browser_check", """{"tab_id":7,"selector":"#go"}""", read)).Sent);
        Assert.True((await RunAsync("browser_fill_form", """{"tab_id":7,"fields":[{"mark":2,"checked":true}]}""", read)).Sent);
        Assert.True((await RunAsync("browser_check", """{"tab_id":7,"locator":{"role":"checkbox"}}""", """{"success":true}""", $$"""{"role":"checkbox","tag":"div","name":"{{label}}","crossOriginFrame":true,"around":null}""")).Sent);
        foreach (string held in new[] { "Publier", "Make public", "Publier la page", "Transférer 50 €", "Pay now", "发布", "Опубликовать" }) Assert.True(await Held(held, "setting", choice: true), held);
    }

    [Fact]
    public async Task ASettingSwitchedWithBrowserCheckIsFree()
    {
        static string Switch(string label) => $$"""{"success":true,"clickable":true,"label":"{{label}}","checked":false,"controls":[{"name":"{{label}}","kind":"setting","pick":true}]}""";
        foreach (string label in new[] { "Send crash reports", "Send usage data", "Send read receipts", "Send email notifications", "Envoyer des notifications", "Call forwarding", "Send a weekly report" })
        {
            Assert.True((await RunAsync("browser_check", """{"tab_id":7,"selector":"#t","checked":true}""", Switch(label))).Sent, label);
            Assert.True((await RunAsync("browser_fill_form", """{"tab_id":7,"fields":[{"mark":3,"checked":true}]}""", Switch(label))).Sent, label);
        }
        foreach (string label in new[] { "Publier", "Make public", "Pay now" })
            Assert.True((await RunAsync("browser_check", """{"tab_id":7,"selector":"#t","checked":true}""", Switch(label))).Asked, label);
    }

    [Fact]
    public async Task ACallOrACompoundOrderOnAClickableElementIsHeld()
    {
        string[] commands = ["Video call", "Voice call", "Start a video call", "Join call", "Book and pay", "Order and pay", "Agree and pay", "Accepter et payer", "Approve payment", "Programmer le virement", "Sign and send", "Schedule send", "Update and publish"];
        foreach (string kind in new[] { "button", "area" }) await Judged(true, kind, commands);
        await Judged(false, "area", "Video calls", "Call history", "Payment schedule", "Conference call notes", "Book and author");
    }

    [Fact]
    public async Task ARadioButtonOnlyChoosesUnlessItPublishes()
    {
        await All(false, l => Held(l, "setting", choice: true, flag: "radio"), "radio", "Buy 2 get 1 free $59.98", "Buy 2, save 10% $53.98", "Buy new: $15.99", "Subscribe: $17.99 every month", "Pay monthly $9.99", "Payer mensuellement 9,99 €",
            "Pay $120 now", "Pay part now, part later", "Donate $25", "Book now, pay at the hotel", "Réserver maintenant, payer sur place", "Pay now");
        await All(true, l => Held(l, "setting", choice: true, flag: "radio"), "radio", "Make public", "Publish now", "Publier maintenant", "Rendre public", "发布");
        const string box = """{"success":true,"clickable":true,"label":"Make public Anyone with the link can view.","checked":false,"controls":[{"name":"Make public Anyone with the link can view.","own":"Make public","kind":"setting","choice":true}]}""";
        Assert.True((await RunAsync("browser_check", """{"tab_id":7,"selector":"#t","checked":true}""", box)).Asked);
    }

    [Fact]
    public async Task EnterOnABoxOrARadioButtonIsJudgedOnTheButtonOfItsForm()
    {
        static string Focused(string label, string button, string extra) =>
            $$"""{"success":true,"clickable":true,"tagName":"INPUT","label":"{{label}}","form":true,"submits":["{{button}}"],"fields":[],"enter":{"name":"{{button}}","kind":"button"},"controls":[{"name":"{{label}}","kind":"setting","choice":true{{extra}}}]}""";
        const string enter = """{"tab_id":7,"key":"Enter"}""", space = """{"tab_id":7,"key":"Space"}""";
        foreach (string extra in new[] { ""","radio":true""", "" })
            foreach (var (label, button) in new[] { ("$25", "Donate"), ("Monthly", "Place your order"), ("Later", "Pay now") })
            {
                Assert.True((await RunAsync("browser_press_key", enter, Focused(label, button, extra))).Asked, label + extra);
                Assert.False((await RunAsync("browser_press_key", space, Focused(label, button, extra))).Asked, label + extra); // it only ticks
            }
        Assert.False((await RunAsync("browser_press_key", enter, Focused("Monthly", "Next", ""","radio":true"""))).Asked);
    }

    [Fact]
    public async Task ASwitchPicksToo()
    {
        await All(false, l => Held(l, "setting", flag: "pick"), "switch", "Subscribe to newsletter", "Send me a copy", "Send me emails", "Payer en 3 fois", "Pay by card", "Pay with PayPal", "Pay later", "Send with Enter", "Payer sur place");
        await All(true, l => Held(l, "setting", flag: "pick"), "switch", "Publier", "Make public", "Send", "Pay now", "Buy now");
    }

    [Theory]
    [InlineData("Submit")]
    [InlineData("Soumettre")]
    [InlineData("Commenter")]
    [InlineData("Partager")]
    [InlineData("Postuler")]
    public async Task AFormWithAnEditorThatCannotBeReadIsNotEmpty(string label)
    {
        string Read(string rest) => $$"""{"success":true,"clickable":true,"label":"{{label}}","form":true,"fields":[]{{rest}}}""";
        Assert.True((await RunAsync("browser_click", """{"tab_id":7,"selector":"#b"}""", Read(""","fieldsUnreadable":true"""))).Asked);
        Assert.False((await RunAsync("browser_click", """{"tab_id":7,"selector":"#b"}""", Read(""))).Asked);
    }
}

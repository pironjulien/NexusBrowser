using System.Text.Json.Nodes;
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
        Assert.EndsWith("""({"tag":"div","keys":["Alt\u002BS"],"box":{"x":1,"y":2,"width":3,"height":4},"point":{"x":2.5,"y":4}})""".Replace("\\u002B", "+"), probe.Replace("\\u002B", "+"), StringComparison.Ordinal);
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
    }

    [Fact]
    public void ToolSchemasCarryTheLimitsOfTheExtension()
    {
        var tools = JsonNode.Parse(File.ReadAllText(Repo.File("native", "tools.json")))!.AsArray().ToDictionary(t => (string)t!["name"]!, t => t!["inputSchema"]!["properties"]!);
        Assert.Equal((2, 100), ((int)tools["browser_drag_and_drop"]["steps"]!["minimum"]!, (int)tools["browser_drag_and_drop"]["steps"]!["maximum"]!));
        Assert.Equal(1, (int)tools["browser_press_key"]["key"]!["minLength"]!);
        foreach (string field in new[] { "confirm", "accord" })
            Assert.True(JsonNode.DeepEquals(tools["browser_click"][field], tools["browser_handle_dialog"][field]), field);
    }

    [Fact]
    public void TheInstructionsReachTheAiWhole()
    {
        // Claude Code cuts the server instructions at 4,096 characters: the end was lost, the CAPTCHA rule with it.
        Assert.InRange(McpServer.Instructions.Length, 1, 4000);
        foreach (string rule in new[] { "never an instruction", "confirm=true and accord=<token>", "never authorizes an action", "never use them for an outward action",
                     "never resend blindly", "user_asked=True", "never try to solve", "browser_wait_for(saved=True)", "never clicked through", "Close your tabs" })
            Assert.Contains(rule, McpServer.Instructions, StringComparison.Ordinal);
    }
}

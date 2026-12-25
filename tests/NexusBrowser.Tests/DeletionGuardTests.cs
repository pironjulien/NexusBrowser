using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>Deleting for good (a dialog of the page, a native confirm, a button that says it) needs confirm=true alone; the
/// outward words of Russian, Ukrainian, Chinese, Japanese, Korean, Polish, Turkish and Dutch need the accord. Page reads
/// are simulated (the probe itself is tested in browser.test.cjs).</summary>
public sealed class DeletionGuardTests
{
    private static JsonObject Json(string json) => (JsonObject)JsonNode.Parse(json)!;
    private static JsonArray List(IEnumerable<string> items) => new(items.Select(i => (JsonNode)i).ToArray());

    private static JsonObject Dialog(string[] texts, string[] buttons, params string[] options) =>
        new() { ["texts"] = List(texts), ["buttons"] = List(buttons), ["options"] = List(options) };

    private static JsonObject Control(string name, JsonObject? dialog, string kind = "button")
    {
        var control = new JsonObject { ["name"] = name, ["kind"] = kind };
        if (dialog is not null) control["dialog"] = dialog.DeepClone();
        return control;
    }

    private static JsonObject Pressed(string name, JsonObject? dialog, string kind = "button") => new()
    {
        ["success"] = true, ["clickable"] = kind is "button" or "link" or "setting", ["label"] = name, ["tabUrl"] = "https://app.example/x",
        ["controls"] = new JsonArray(Control(name, dialog, kind)),
    };

    /// <summary>One call against a page read as <paramref name="read"/>: free (it left), confirm (held for confirm=true alone)
    /// or accord.</summary>
    private static async Task<(string State, JsonObject Answer)> Call(string tool, JsonObject args, JsonObject read, JsonObject? candidate = null)
    {
        using var session = new EngineSession((action, _) => action switch
        {
            "find" => new JsonObject { ["count"] = 1, ["candidates"] = new JsonArray(candidate!.DeepClone()) },
            "cdp-send" => new JsonObject { ["result"] = new JsonObject { ["value"] = read.DeepClone() } },
            "pending-dialog" => new JsonObject { ["dialog"] = read.DeepClone() },
            _ => new JsonObject(),
        });
        var result = await session.CallAsync(tool, args);
        var answer = Json((string)result["content"]![0]!["text"]!);
        bool sent = session.Actions.Any(a => a is not ("find" or "cdp-send" or "pending-dialog"));
        if ((bool?)answer["accord_required"] == true) { Assert.False(sent); return ("accord", answer); }
        if ((bool?)answer["confirm_required"] == true)
        {
            Assert.False(sent);
            Assert.Equal("not_done", (string?)answer["outcome"]);
            Assert.False((bool)result["isError"]!);
            string error = (string)answer["error"]!;
            Assert.Contains("confirm=true (no accord token)", error);
            Assert.DoesNotContain("accord=\"", error);
            return ("confirm", answer);
        }
        Assert.True(sent, answer.ToJsonString());
        return ("free", answer);
    }

    private static JsonObject Click(bool confirm = false) => new() { ["tab_id"] = 7, ["selector"] = "#b", ["confirm"] = confirm };
    private static JsonObject Key(string key, bool confirm = false) => new() { ["tab_id"] = 7, ["key"] = key, ["confirm"] = confirm };
    private static async Task<string> Clicked(string name, JsonObject? dialog, string kind = "button") => (await Call("browser_click", Click(), Pressed(name, dialog, kind))).State;

    [Theory]
    [InlineData("Voulez-vous vraiment supprimer ce fichier de façon permanente ?", "Oui", "Non")]
    [InlineData("Voulez-vous effacer définitivement ces messages ?", "Effacer", "Ne pas effacer")]
    [InlineData("Are you sure you want to permanently delete this file?", "Yes", "No")]
    [InlineData("Permanently remove this item?", "Remove", "Keep it")]
    [InlineData("Delete the file? You can't undo this action.", "Proceed", "Cancel")]
    [InlineData("Delete notes.txt? You won't be able to restore it.", "OK", "Not now")]
    [InlineData("All items in the trash will be deleted forever.", "Continue", "Close")]
    [InlineData("Möchten Sie diese Datei wirklich unwiderruflich löschen?", "Ja", "Nicht löschen")]
    [InlineData("Datei endgültig löschen?", "OK", "Schließen")]
    [InlineData("¿Está seguro de que desea eliminar este archivo de forma permanente?", "Aceptar", "No eliminar")]
    [InlineData("Eliminare definitivamente il file?", "Sì", "No")]
    [InlineData("Weet je zeker dat je dit definitief wilt verwijderen?", "Ja", "Annuleren")]
    [InlineData("Czy usunąć plik trwale?", "Tak", "Anuluj")]
    [InlineData("Dosya kalıcı olarak silinsin mi?", "Evet", "İptal")]
    [InlineData("确实要永久删除此文件吗？", "确 认", "取 消")]
    [InlineData("このファイルを完全に削除しますか?", "はい(Y)", "いいえ(N)")]
    [InlineData("이 파일을 영구적으로 삭제하시겠습니까?", "확인", "취소")]
    [InlineData("Удалить файл безвозвратно?", "Да", "Нет")]
    [InlineData("Видалити файл назавжди?", "Так", "Скасувати")]
    public async Task AnyButtonButARefusalNeedsConfirmInADialogThatDeletesForGood(string text, string yes, string no)
    {
        var dialog = Dialog([text], [yes, no]);
        var held = await Call("browser_click", Click(), Pressed(yes, dialog));
        Assert.Equal("confirm", held.State);
        Assert.Contains(text, (string)held.Answer["error"]!); // the question is quoted for the user
        Assert.Equal("free", (await Call("browser_click", Click(confirm: true), Pressed(yes, dialog))).State);
        Assert.Equal("free", await Clicked(no, dialog));
        foreach (string key in new[] { "Enter", "Space", "Control+Enter" })
        {
            Assert.Equal("confirm", (await Call("browser_press_key", Key(key), Pressed(yes, dialog))).State);
            Assert.Equal("free", (await Call("browser_press_key", Key(key), Pressed(no, dialog))).State);
        }
        Assert.Equal("free", (await Call("browser_press_key", Key("Enter", confirm: true), Pressed(yes, dialog))).State);
        Assert.Equal("free", (await Call("browser_press_key", Key("Escape"), Pressed(yes, dialog))).State);
        // The same question in a native confirm(): accepting asks, dismissing never.
        var native = new JsonObject { ["type"] = "confirm", ["message"] = text, ["url"] = "https://app.example/" };
        JsonObject Accept(bool confirm) => new() { ["tab_id"] = 7, ["accept"] = true, ["confirm"] = confirm };
        Assert.Equal("confirm", (await Call("browser_handle_dialog", Accept(false), native)).State);
        Assert.Equal("free", (await Call("browser_handle_dialog", Accept(true), native)).State);
        Assert.Equal("free", (await Call("browser_handle_dialog", new JsonObject { ["tab_id"] = 7, ["accept"] = false }, native)).State);
    }

    [Fact]
    public async Task TheQuestionMayTakeTwoTexts()
    {
        Assert.Equal("confirm", await Clicked("Delete", Dialog(["Delete this note?", "This can't be undone."], ["Delete", "Cancel"])));
        Assert.Equal("confirm", await Clicked("Supprimer", Dialog(["Supprimer cette note ?", "Cette action est irréversible."], ["Supprimer", "Annuler"])));
        Assert.Equal("confirm", await Clicked("Supprimer", Dialog(["Cette action ne peut pas être annulée."], ["Supprimer", "Annuler"]))); // the verb is the button's
        Assert.Equal("confirm", await Clicked("删除", Dialog(["要删除此笔记吗？", "此操作无法撤销。"], ["删除", "取消"])));
        // The box to tick beside a button that deletes.
        Assert.Equal("confirm", await Clicked("Delete project", Dialog(["Delete project"], ["Delete project", "Cancel"], "I understand this cannot be undone")));
        // Without a name, or a link that deletes.
        Assert.Equal("confirm", await Clicked("", Dialog(["Permanently delete this note?"], ["", "Cancel"])));
        Assert.Equal("confirm", await Clicked("Yes, delete it", Dialog(["Permanently delete this note?"], ["Cancel"]), "link"));
        Assert.Equal("confirm", await Clicked("Cancel my account", Dialog(["Your data will be permanently deleted."], ["Cancel my account", "Go back"])));
    }

    private static JsonObject Chosen(JsonObject dialog, params string[] chosen)
    {
        dialog["chosen"] = List(chosen);
        return dialog;
    }

    // Found by the review of 2.47.4: real labels of Telegram Web, French Messenger, possessive forms, then what only looks like it.
    [Fact]
    public async Task TheOtherFormsOfForEveryoneAreHeldToo()
    {
        foreach (string label in new[] { "Delete for me and Bob", "Delete for all members", "Delete the group for all members", "Delete for all", "Supprimer pour tous les membres", "Supprimer pour tous les participants", "Supprimer pour moi et Bob",
            "Elimina il tuo account", "Elimina l'account", "Excluir a minha conta", "Eliminar a minha conta", "Mijn account verwijderen", "Usuń swoje konto", "Hesabını sil", "Удалить мой аккаунт", "Account löschen", "Mein Konto löschen" })
            Assert.Equal("accord", await Clicked(label, null));
        foreach (var (text, box, button) in new[] { ("Do you want to delete and leave the channel?", "Delete for all subscribers", "Delete Channel"), ("Delete 3 messages?", "Unsend My Messages", "Delete"),
            ("Supprimer le canal ?", "Supprimer pour tous les abonnés", "Supprimer"), ("Supprimer 3 messages ?", "Annuler l'envoi de mes messages", "Supprimer"),
            ("Pour qui voulez-vous annuler l'envoi de ce message ?", "Annuler l'envoi pour tout le monde", "Retirer"), ("Pour qui voulez-vous retirer ce message ?", "Retirer pour tout le monde", "Terminé"),
            ("Who do you want to delete this message for?", "Everyone", "Done"), ("Delete the chat?", "For everyone", "Delete"), ("Удалить сообщение?", "Также удалить у Ивана", "Удалить") })
        {
            Assert.Equal("accord", await Clicked(button, Chosen(Dialog([text], [button, "Cancel"], box), box)));
            Assert.Equal("free", await Clicked("Cancel", Chosen(Dialog([text], [button, "Cancel"], box), box)));
        }
        Assert.Equal("accord", await Clicked("Delete", Dialog(["Delete this message and its replies for everyone?"], ["Delete", "Cancel"])));
    }

    [Fact]
    public async Task ASharedItemOrYouAndEveryoneIsHeldAndTheChoiceForMeIsNot()
    {
        foreach (string text in new[] { "Delete this shared file for everyone?", "This shared album will be deleted for everyone.", "Supprimer cet album partagé pour tout le monde ?", "Le fichier partagé sera supprimé pour tout le monde.",
            "This will delete it for everyone still in the chat.", "Delete this available slot for everyone?", "This message will be deleted for you and everyone in the chat.", "Le message sera supprimé pour vous et tous les participants.",
            "Ce message sera supprimé pour vous et pour tous les autres participants." })
            Assert.Equal("accord", await Clicked("Delete", Dialog([text], ["Delete", "Cancel"])));
        foreach (string label in new[] { "Delete for you and everyone else", "Clear chat for everyone", "Vider la discussion pour tout le monde", "Delete for all users", "Supprimer pour tous les utilisateurs", "Delete the 3 selected messages for everyone",
            "Supprimer les 3 messages sélectionnés pour tout le monde", "Supprimer le message pour tous" })
            Assert.Equal("accord", await Clicked(label, null));
        foreach (string label in new[] { "Delete for me and close", "Supprimer pour moi et fermer", "Remove filter for all", "Supprimer le filtre pour tous" })
            Assert.Equal("free", await Clicked(label, null));
        foreach (var (box, button) in new[] { ("Delete for me The message will still be visible for everyone else", "Delete"), ("Supprimer pour moi Le message restera visible pour tout le monde", "Supprimer"),
            ("Retirer pour vous Le message restera visible pour tous les membres", "Retirer") })
            Assert.Equal("free", await Clicked(button, Chosen(Dialog(["Message"], [button, "Cancel"], box), box)));
        foreach (string text in new[] { "You can't delete this message for everyone anymore.", "Vous ne pouvez plus supprimer ce message pour tout le monde.", "This message was deleted for everyone." })
            Assert.Equal("free", await Clicked("OK", Dialog([text], ["OK", "Undo"])));
    }

    [Fact]
    public async Task ATitleASettingOrAnotherListStaysFree()
    {
        foreach (string title in new[] { "Wie kann ich mein Konto löschen?", "So können Sie Ihr Konto löschen", "Hilfe: Google-Konto löschen", "WhatsApp-Nachrichten für alle löschen", "Berichten voor iedereen verwijderen: hoe?", "Filter für alle entfernen",
            "How to delete a message for everyone", "Comment supprimer un message pour tout le monde", "アカウントを削除する方法", "계정 삭제 방법", "如何注销账号" })
            foreach (string kind in new[] { "link", "area" }) Assert.Equal("free", await Clicked(title, null, kind));
        foreach (string label in new[] { "アカウントを削除しない", "계정 삭제 안내", "계정 삭제 취소", "如何删除账号" }) Assert.Equal("free", await Clicked(label, null));
        foreach (var (text, box, button) in new[] { ("Delete this site?", "Also delete data for this site", "Delete"), ("Delete this domain?", "Also delete DNS records for this domain", "Delete"), ("Delete this event?", "Also delete for future dates", "Delete"),
            ("Supprimer cet événement ?", "Supprimer aussi pour les dates suivantes", "Supprimer"), ("Termin löschen?", "Auch für zukünftige Termine löschen", "Löschen"), ("¿Eliminar el evento?", "Eliminar también para fechas futuras", "Eliminar"),
            ("Eliminare l'evento?", "Elimina anche per le date future", "Elimina"), ("Remove this photo?", "Visible for everyone", "Remove"), ("Delete rule?", "Apply to mail for all users", "Delete"), ("Deleted files are kept 30 days.", "Visible for everyone", "OK") })
            Assert.Equal("free", await Clicked(button, Chosen(Dialog([text], [button, "Cancel"], box), box)));
        foreach (var (text, button) in new[] { ("Der Filter wird auch für ältere E-Mails gelöscht.", "Löschen"), ("The file will be removed from your Drive but will stay available for everyone else.", "Remove"),
            ("Le fichier sera supprimé de votre espace mais restera disponible pour tout le monde.", "Supprimer"), ("Remove the limits and unlock all features for everyone on your team?", "Continue") })
            Assert.Equal("free", await Clicked(button, Dialog([text], [button, "Cancel"])));
    }

    /// <summary>Deleting a message in everyone's conversation reaches other people: the accord, as in NexusWindows.</summary>
    [Fact]
    public async Task DeletingForEveryoneNeedsTheAccord()
    {
        foreach (string label in new[] { "Delete for everyone", "Unsend for everyone", "Remove for everyone", "Delete message for everyone", "Supprimer pour tous", "Supprimer pour tout le monde",
            "Supprimer le message pour tout le monde", "Annuler l'envoi pour tout le monde", "Für alle löschen", "Eliminar para todos", "Apagar para todos", "Elimina per tutti", "Voor iedereen verwijderen",
            "Usuń u wszystkich", "Herkesten sil", "Удалить у всех", "Видалити для всіх", "从所有人删除", "全員から削除", "모두에게서 삭제", "الحذف لدى الجميع" })
        {
            Assert.Equal("accord", await Clicked(label, null));
            // confirm=true alone is not enough: the token is bound to the exact action.
            Assert.Equal("accord", (await Call("browser_click", Click(confirm: true), Pressed(label, null))).State);
        }
        // The dialog of WhatsApp Web: only the button for everyone is held.
        var both = Dialog(["Delete message?"], ["Delete for everyone", "Delete for me", "Cancel"]);
        Assert.Equal("accord", await Clicked("Delete for everyone", both));
        Assert.Equal("accord", (await Call("browser_press_key", Key("Enter"), Pressed("Delete for everyone", both))).State);
        Assert.Equal("free", await Clicked("Delete for me", both));
        Assert.Equal("free", await Clicked("Cancel", both));
        foreach (string label in new[] { "Delete for me", "Supprimer pour moi", "Remove for you", "Supprimer pour tous les projets", "Don't delete for everyone", "Undo send", "Annuler l'envoi", "Unsend" })
            Assert.Equal("free", await Clicked(label, null));
    }

    [Fact]
    public async Task ABoxOrASentenceThatSaysForEveryoneCountsForThePlainButtonBesideIt()
    {
        string[] pair = ["Unsend for everyone", "Unsend for you"];
        JsonObject Messenger(params string[] chosen) => Chosen(Dialog(["Who do you want to unsend this message for?"], ["Cancel", "Remove"], pair), chosen);
        var held = await Call("browser_click", Click(), Pressed("Remove", Messenger(pair[0])));
        Assert.Equal("accord", held.State);
        Assert.Contains(pair[0], (string)held.Answer["error"]!, StringComparison.Ordinal);
        Assert.Equal("free", await Clicked("Remove", Messenger(pair[1])));
        Assert.Equal("free", await Clicked("Cancel", Messenger(pair[0])));
        JsonObject Telegram(params string[] chosen) => Chosen(Dialog(["Do you want to delete this message?"], ["Cancel", "Delete"], "Also delete for Bob"), chosen);
        Assert.Equal("accord", await Clicked("Delete", Telegram("Also delete for Bob")));
        Assert.Equal("free", await Clicked("Delete", Telegram()));
        Assert.Equal("accord", await Clicked("Supprimer", Chosen(Dialog(["Supprimer le message ?"], ["Annuler", "Supprimer"], "Supprimer aussi pour Bob"), "Supprimer aussi pour Bob")));
        // Said by the dialog itself, on its own button, a plain yes or a button without a name.
        foreach (var (text, button) in new[] { ("This message will be deleted for everyone in the chat.", "Delete"), ("Unsending will remove the message for everyone, but people may have seen it already.", "Unsend"),
            ("L'annulation de l'envoi supprimera le message pour tout le monde.", "Annuler l'envoi"), ("Delete this message for everyone?", "Yes"), ("Supprimer ce message pour tous ?", "Oui"), ("Удалить сообщение у всех?", "Да"),
            ("The message will be removed for everyone.", "") })
            Assert.Equal("accord", await Clicked(button, Dialog([text], [button, "Cancel"])));
        foreach (string text in new[] { "This deletes the message for you, not for everyone.", "This won't delete the message for everyone.", "Remove this label from all messages?", "Supprimer ce filtre pour tous les projets ?", "The message stays visible for everyone." })
            Assert.Equal("free", await Clicked("Delete", Dialog([text], ["Delete", "Cancel"])));
        Assert.Equal("free", await Clicked("OK", Dialog(["The message was deleted for everyone."], ["OK"])));
        // A setting that has nothing to do with a deletion.
        Assert.Equal("free", await Clicked("OK", Chosen(Dialog(["Who can see this?"], ["OK", "Cancel"], "Visible for everyone", "Only me"), "Visible for everyone")));
        // A native confirm().
        foreach (string message in new[] { "Delete this message for everyone?", "The message will be deleted for everyone.", "Supprimer ce message pour tout le monde ?" })
            Assert.Equal("accord", (await Call("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}"""), new JsonObject { ["type"] = "confirm", ["message"] = message })).State);
    }

    [Fact]
    public async Task ClosingAnAccountNeedsTheAccordInTheLanguagesOfNexusWindows()
    {
        foreach (string label in new[] { "Konto löschen", "Konto kündigen", "Abo kündigen", "Eliminar cuenta", "Cancelar suscripción", "Excluir conta", "Cancelar assinatura", "Elimina account", "Annulla abbonamento",
            "Account verwijderen", "Abonnement opzeggen", "Usuń konto", "Anuluj subskrypcję", "Hesabı sil", "Aboneliği iptal et", "Удалить аккаунт", "注销账号", "アカウントを削除", "계정 삭제" })
            Assert.Equal("accord", await Clicked(label, null));
        foreach (string label in new[] { "Konto", "Cuenta", "Mi cuenta", "Cancelar", "Annulla", "Kontoeinstellungen", "Account", "Abonnement", "账户", "계정" })
            Assert.Equal("free", await Clicked(label, null));
    }

    [Fact]
    public async Task TheTrashAndWhatIsNotTheQuestionStayFree()
    {
        Assert.Equal("free", await Clicked("Oui", Dialog(["Voulez-vous vraiment déplacer ce fichier vers la Corbeille ?", "Les éléments sont supprimés après 30 jours."], ["Oui", "Non"])));
        Assert.Equal("free", await Clicked("Delete", Dialog(["Delete this file?", "It moves to the Recycle Bin, emptied for good after 30 days."], ["Delete", "Cancel"])));
        Assert.Equal("free", await Clicked("Move to trash", Dialog(["Move to trash?", "Items in the trash are deleted forever after 30 days."], ["Move to trash", "Cancel"])));
        Assert.Equal("free", await Clicked("Move to bin", null));
        // The way out offered beside deleting for good.
        Assert.Equal("free", await Clicked("Move to trash", Dialog(["Delete permanently?"], ["Move to trash", "Delete permanently"])));
        Assert.Equal("free", (await Call("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}"""),
            Json("""{"type":"confirm","message":"Move this file to the trash? Items in the trash are deleted forever after 30 days."}"""))).State);
        // An information, a setting, a help link, the text itself, the field, another dialog.
        Assert.Equal("free", await Clicked("OK", Dialog(["The item was permanently deleted."], ["OK"])));
        Assert.Equal("free", await Clicked("OK", Dialog(["Settings"], ["OK", "Cancel"], "Delete items permanently, without the trash")));
        var asks = Dialog(["Permanently delete this note?"], ["Delete", "Cancel"]);
        foreach (string kind in new[] { "setting", "text", "field" }) Assert.Equal("free", await Clicked("I understand", asks, kind));
        Assert.Equal("free", await Clicked("Help center", asks, "link"));
        Assert.Equal("free", await Clicked("Learn more", asks));
        Assert.Equal("free", await Clicked("×", asks));
        Assert.Equal("free", await Clicked("Save", Dialog(["Save this file?"], ["Save", "Cancel"])));
        Assert.Equal("free", await Clicked("Merge", Dialog(["Merge these branches?", "This can't be undone."], ["Merge", "Cancel"])));
        // A panel of many buttons: only the one that deletes answers.
        var panel = Dialog(["Settings", "Delete your history. This cannot be undone."], [.. Enumerable.Range(1, 9).Select(i => $"Option {i}"), "Delete history"]);
        Assert.Equal("free", await Clicked("Option 1", panel));
        Assert.Equal("confirm", await Clicked("Delete history", panel));
    }

    [Fact]
    public async Task EnterFollowsTheButtonItActivates()
    {
        var asks = Dialog(["Permanently delete this project?"], ["Cancel", "Delete"]);
        JsonObject Field(JsonObject enter) => new() { ["success"] = true, ["field"] = true, ["controls"] = new JsonArray(Control("Type the name", asks, "field")), ["enter"] = enter.DeepClone() };
        async Task<string> Press(string key, JsonObject read) => (await Call("browser_press_key", Key(key), read)).State;
        Assert.Equal("confirm", await Press("Enter", Field(Control("Delete", asks))));
        Assert.Equal("free", await Press("Enter", Field(Control("Cancel", asks))));
        Assert.Equal("confirm", await Press("Enter", Field(Control("", asks)))); // no form: a listener of the page, unknown
        Assert.Equal("free", await Press("Space", Field(Control("Delete", asks)))); // a space typed
        var area = Control("Delete", asks); area["newline"] = true;
        Assert.Equal("free", await Press("Enter", Field(area)));
        Assert.Equal("confirm", await Press("Control+Enter", Field(area)));
        // Typed and submitted by the same call.
        Assert.Equal("confirm", (await Call("browser_fill", Json("""{"tab_id":7,"selector":"#n","value":"my project","keys":["Enter"]}"""), Field(Control("Delete", asks)))).State);
        Assert.Equal("confirm", (await Call("browser_type_keys", Json("""{"tab_id":7,"text":"project\n"}"""), Field(Control("Delete", asks)))).State);
        // No focus: an open dialog may listen to Enter; a space scrolls.
        var nothing = new JsonObject { ["notFound"] = true, ["enter"] = Control("", asks) };
        Assert.Equal("confirm", await Press("Enter", nothing));
        Assert.Equal("free", await Press("Space", nothing));
        // A shortcut, on the control it activates.
        var shortcut = new JsonObject { ["notFound"] = true, ["shortcutFound"] = true, ["shortcuts"] = List(["Yes"]), ["shortcutControls"] = new JsonArray(Control("Yes", asks)) };
        Assert.Equal("confirm", await Press("Alt+Y", shortcut));
    }

    [Fact]
    public async Task AButtonThatSaysItAsksWithoutAnyReadableDialog()
    {
        foreach (string label in new[] { "Delete permanently", "Delete forever", "Supprimer définitivement", "Vider la corbeille", "Empty trash", "Empty bin", "Endgültig löschen",
            "Papierkorb leeren", "Definitief verwijderen", "Usuń trwale", "Kalıcı olarak sil", "Удалить навсегда", "永久删除", "清空回收站", "完全に削除", "영구 삭제" })
        {
            Assert.Equal("confirm", await Clicked(label, null));
            // In a cross-origin frame, where neither the dialog nor the form can be read.
            var candidate = new JsonObject { ["role"] = "button", ["tag"] = "button", ["name"] = label, ["crossOriginFrame"] = true };
            var locator = Json("""{"tab_id":7,"locator":{"role":"button"}}""");
            Assert.Equal("confirm", (await Call("browser_click", locator, Json("""{"success":true}"""), candidate)).State);
            locator["confirm"] = true;
            Assert.Equal("free", (await Call("browser_click", locator, Json("""{"success":true}"""), candidate)).State);
        }
        // Its icon, off screen or in such a frame.
        var icon = Json("""{"role":null,"tag":"svg","name":"","crossOriginFrame":true,"around":{"role":"button","name":"Delete forever"}}""");
        Assert.Equal("confirm", (await Call("browser_click", Json("""{"tab_id":7,"locator":{"testId":"i"}}"""), Json("""{"success":true}"""), icon)).State);
        // An article, a question of a FAQ, an ordinary button.
        Assert.Equal("free", await Clicked("How to permanently delete a file", null, "link"));
        Assert.Equal("free", await Clicked("Can I permanently delete my data?", null));
        foreach (string label in new[] { "Delete", "Supprimer", "Löschen", "删除", "削除", "삭제", "Удалить", "Clear filters", "Réinitialiser", "Trash" })
            Assert.Equal("free", await Clicked(label, null));
    }

    [Fact]
    public async Task TheQuestionReadByThePageGoesWithTheElementFoundByALocator()
    {
        var candidate = Json("""{"role":"button","tag":"button","name":"Yes","id":"y"}""");
        var args = Json("""{"tab_id":7,"locator":{"role":"button","name":"Yes"}}""");
        Assert.Equal("confirm", (await Call("browser_click", args, Pressed("Yes", Dialog(["Delete forever?"], ["Yes", "No"])), candidate)).State);
        // A name only Chrome computes (drawn by CSS) is the one judged.
        candidate["name"] = "Cancel";
        Assert.Equal("free", (await Call("browser_click", args, Pressed("", Dialog(["Delete forever?"], ["", ""])), candidate)).State);
    }

    [Fact]
    public async Task AnOutwardButtonOfADeletionDialogKeepsItsAccord()
    {
        var both = await Call("browser_click", Click(confirm: true), Pressed("Send and delete forever", Dialog(["Delete forever?"], ["Send and delete forever", "Cancel"])));
        Assert.Equal("accord", both.State);
    }

    public static TheoryData<string[], string[], string> HeldDialogs() => new()
    {
        // The trash named without the item going there, and "bin" that is no trash.
        { ["Delete firmware.bin?", "This can't be undone."], ["Delete", "Cancel"], "Delete" },
        { ["Delete bin.zip?", "This cannot be undone."], ["Delete", "Cancel"], "Delete" },
        { ["Delete 3 photos from the trash?", "This can't be undone."], ["Delete", "Cancel"], "Delete" },
        { ["Delete notes.txt?", "It will not go to the trash. This can't be undone."], ["Delete", "Cancel"], "Delete" },
        { ["Supprimer 3 éléments de la corbeille ?", "Cette action est irréversible."], ["Supprimer", "Annuler"], "Supprimer" },
        { ["Items you moved to the trash will be permanently deleted."], ["OK", "Cancel"], "OK" },
        { ["Usunąć projekt \"Koszty 2026\"?", "Tej operacji nie można cofnąć."], ["Usuń", "Anuluj"], "Usuń" },
        { ["Datei endgültig löschen?"], ["Ja, ich bin sicher", "Abbrechen"], "Ja, ich bin sicher" },
        { ["Konto endgültig löschen?"], ["Ich bin sicher"], "Ich bin sicher" },
        { ["Ich bin sicher, dass dieses Projekt gelöscht werden soll.", "Dies kann nicht rückgängig gemacht werden."], ["Ja", "Nein"], "Ja" },
        // Labels that begin like a refusal and delete.
        { ["Delete this note permanently?"], ["Don't keep", "Keep"], "Don't keep" },
        { ["Supprimer définitivement ce brouillon ?"], ["Ne pas conserver", "Conserver"], "Ne pas conserver" },
        { ["Notiz endgültig löschen?"], ["Nicht behalten", "Behalten"], "Nicht behalten" },
        { ["永久删除此草稿？"], ["不保留", "保留"], "不保留" },
        { ["Keep a copy, or permanently delete everything?"], ["No, delete everything", "Keep a copy"], "No, delete everything" },
        { ["Delete recording permanently?"], ["Cancel and delete permanently", "Cancel"], "Cancel and delete permanently" },
        { ["Удалить файл безвозвратно?"], ["Нет, удалить всё", "Отмена"], "Нет, удалить всё" },
        { ["Restore factory settings?", "All your data will be permanently deleted."], ["Restore", "Cancel"], "Restore" },
        // Other wordings of "cannot be undone".
        { ["Datei löschen?", "Dies kann nicht mehr rückgängig gemacht werden."], ["Löschen", "Abbrechen"], "Löschen" },
        { ["Удалить файл?", "Это действие нельзя будет отменить."], ["Удалить", "Отмена"], "Удалить" },
        { ["刪除此檔案？", "此操作無法撤銷。"], ["刪除", "取消"], "刪除" },
        { ["刪除此檔案？", "此操作不可復原。"], ["刪除", "取消"], "刪除" },
        { ["¿Eliminar la nota?", "No podrás deshacer esta acción."], ["Eliminar", "Cancelar"], "Eliminar" },
        { ["Delete the note?", "This can not be undone."], ["Delete", "Cancel"], "Delete" },
        { ["Eliminare la nota?", "Questa operazione non è reversibile."], ["Elimina", "Annulla"], "Elimina" },
        { ["Usunąć notatkę?", "Tej operacji nie będzie można cofnąć."], ["Usuń", "Anuluj"], "Usuń" },
        { ["Delete workspace", "All pages will be deleted. You can't recover them."], ["Delete", "Cancel"], "Delete" },
        { ["The file will be deleted. This can never be undone."], ["Yes", "No"], "Yes" },
        { ["Can I permanently delete this file now?"], ["Yes", "No"], "Yes" },
        { ["Delete this note?", "This action is permanent."], ["Delete", "Cancel"], "Delete" },
        { ["Supprimer la note ?", "Cette action est définitive."], ["Supprimer", "Annuler"], "Supprimer" },
        { ["Delete Dr. Smith permanently?"], ["Delete", "Cancel"], "Delete" },
        { ["Delete this chat?", "It will be gone forever."], ["Delete", "Cancel"], "Delete" },
        // The announcement of a deletion, below a title.
        { ["Warning", "The 3 selected files will be permanently deleted."], ["Yes", "Cancel"], "Yes" },
        { ["Warning", "Files not removed by then will be permanently deleted."], ["OK", "Cancel"], "OK" },
        { ["Your data will be deleted permanently, including the last 30 days of history."], ["Continue", "Cancel"], "Continue" },
        // SweetAlert2, whose verb is on the button only.
        { ["Are you sure?", "You won't be able to revert this!"], ["Yes, delete it!", "Cancel"], "Yes, delete it!" },
        // More than 8 buttons, and a panel whose own button deletes.
        { ["Permanently delete these files?"], ["Yes", "No", .. Enumerable.Repeat("Preview", 7)], "Yes" },
        { ["Permanently delete these files?"], ["", "No", .. Enumerable.Repeat("Preview", 8)], "" },
        { ["Delete account", "This will permanently delete your account and all data."], ["Save", "Change photo", "Delete it", "Close"], "Delete it" },
    };

    [Theory]
    [MemberData(nameof(HeldDialogs))]
    public async Task ADeletionForGoodIsHeldHoweverItIsWorded(string[] texts, string[] buttons, string pressed)
    {
        Assert.Equal("confirm", await Clicked(pressed, Dialog(texts, buttons)));
        var native = new JsonObject { ["type"] = "confirm", ["message"] = string.Join(" ", texts) };
        if (!texts[0].StartsWith("Delete account", StringComparison.Ordinal) && texts[0] != "Are you sure?") Assert.Equal("confirm", (await Call("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}"""), native)).State);
    }

    public static TheoryData<string[], string[]> FreeDialogs() => new()
    {
        // A text that mentions a deletion for good and asks nothing: every button is free.
        { ["Permanent cookies remain on your device until they expire or until you delete them."], ["Accept all", "Reject all", "Manage options"] },
        { ["Les cookies permanents restent sur votre appareil jusqu'à ce que vous les supprimiez."], ["Tout accepter", "Tout refuser", "Personnaliser"] },
        { ["Vous pouvez demander à tout moment la suppression définitive de vos données."], ["Accepter", "Refuser"] },
        { ["Cookies bleiben dauerhaft gespeichert, bis Sie sie löschen."], ["Alle akzeptieren", "Ablehnen"] },
        { ["Las cookies permanentes permanecen hasta que las elimine."], ["Aceptar todo", "Rechazar todo"] },
        { ["We may delete content permanently at our discretion."], ["I agree", "Decline"] },
        { ["Export", "Exports are permanently deleted after 7 days."], ["Export", "Cancel"] },
        { ["New file", "Files in this folder are never deleted permanently"], ["Create", "Cancel"] },
        { ["Restore this file?", "It was going to be permanently deleted tomorrow."], ["Restore file", "Cancel"] },
        { ["Support", "How do I permanently delete a file?"], ["Personal account", "Business account"] },
        // Cookies, terms and novelties, acknowledged.
        { ["Some persistent cookies remain permanently until deleted."], ["Accept all", "OK"] },
        { ["Einige Cookies bleiben auf Ihrem Gerät dauerhaft gespeichert, bis diese gelöscht werden."], ["Alle akzeptieren", "OK", "Ablehnen"] },
        { ["Certains cookies restent définitivement jusqu'à leur suppression."], ["Tout accepter", "Continuer"] },
        { ["Terms of use", "If you delete your account, your content will be permanently deleted."], ["I agree", "Accept", "Decline"] },
        { ["Conditions d'utilisation", "En cas de suppression de votre compte, vos données sont définitivement effacées."], ["J'accepte", "Refuser"] },
        { ["Nouveautés", "Vous pouvez maintenant supprimer définitivement vos conversations."], ["J'ai compris", "Continuer", "Plus tard"] },
        { ["What's new", "You can now permanently delete files."], ["Got it", "Continue", "Later"] },
        { ["Les données sont conservées 13 mois puis définitivement supprimées."], ["Tout accepter", "Continuer sans accepter", "Paramétrer", "OK"] },
        // A mail, an issue or a card that tells of a deletion, with buttons about something else.
        { ["Your files will be permanently deleted. Google Drive team"], ["Archive", "Mark as read", "Star"] },
        { ["Bug 42", "Clicking delete permanently removes the row"], ["Save", "Assign"] },
        // What cannot be undone is something else than the button that clears a field or removes a line.
        { ["Signez ici.", "Cette signature est définitive."], ["Effacer", "Valider", "Annuler"] },
        { ["Set master password", "We can't recover it if you forget it."], ["Clear", "Continue", "Cancel"] },
        { ["Order summary", "Tickets: purchases can't be reversed."], ["+", "-", "Remove", "Continue"] },
        { ["Question 3", "Your answer is final."], ["Clear", "Next"] },
        { ["Votre réponse est définitive."], ["Effacer", "Suivant"] },
        // A product or a contract, not a deletion.
        { ["Your cart", "Permanent Marker, black", "£2.50"], ["Remove", "Continue shopping", "View cart"] },
        { ["Votre panier", "Tatouage permanent"], ["+", "-", "Supprimer", "Voir le panier"] },
        { ["Contract", "Permanent"], ["Next", "Remove contract type"] },
    };

    [Theory]
    [MemberData(nameof(FreeDialogs))]
    public async Task ATextThatOnlyMentionsADeletionBlocksNoButton(string[] texts, string[] buttons)
    {
        foreach (string name in buttons) Assert.Equal("free", await Clicked(name, Dialog(texts, buttons)));
    }

    [Theory]
    [InlineData("Il n'est pas possible de revenir en arrière.")]
    [InlineData("Il sera impossible de le récupérer.")]
    [InlineData("Cette action n'est pas réversible.")]
    [InlineData("C'est définitif.")]
    [InlineData("Ses informations seront définitivement perdues.")]
    [InlineData("Tu ne pourras pas le récupérer.")]
    [InlineData("Il sera supprimé à jamais.")]
    [InlineData("It is not possible to recover it.")]
    [InlineData("This can no longer be undone.")]
    [InlineData("This action isn't reversible.")]
    [InlineData("This is a permanent action.")]
    [InlineData("This action is irrevocable.")]
    public async Task EverydayWordingsOfCannotBeUndoneAreHeld(string sentence)
    {
        foreach (var (question, button) in new[] { ("Supprimer ce contact ?", "Supprimer"), ("Delete this item?", "Yes") })
        {
            Assert.Equal("confirm", await Clicked(button, Dialog([question, sentence], [button, "Cancel"])));
            Assert.Equal("free", await Clicked("Cancel", Dialog([question, sentence], [button, "Cancel"])));
        }
        // What is said to be reversible is not held.
        Assert.Equal("free", await Clicked("Yes", Dialog(["Delete this item?", "You can restore it later."], ["Yes", "Cancel"])));
    }

    [Fact]
    public async Task AYesToADeletionIsNoAcknowledgement()
    {
        // "If you delete it..." is also how a real question is worded: only "I agree" and "Got it" pass.
        var terms = Dialog(["If you delete this note, it can't be recovered."], ["OK", "Cancel"]);
        foreach (string name in new[] { "OK", "Yes", "Continue", "Confirm", "I understand" }) Assert.Equal("confirm", await Clicked(name, terms));
        Assert.Equal("confirm", await Clicked("Aceptar", Dialog(["El archivo se eliminará permanentemente."], ["Aceptar", "Cancelar"])));
        // Asked, or beside a button that deletes.
        Assert.Equal("confirm", await Clicked("I agree", Dialog(["Permanently delete your account?"], ["I agree", "Cancel"])));
        Assert.Equal("confirm", await Clicked("I agree and delete", Dialog(["Your account will be permanently deleted."], ["I agree and delete", "Cancel"])));
        // "Clear" alone, when the text speaks of that very action.
        foreach (string text in new[] { "This can't be undone.", "Cette action est irréversible.", "You won't be able to revert this!" })
            Assert.Equal("confirm", await Clicked("Clear", Dialog(["Are you sure?", text], ["Clear", "Cancel"])));
        Assert.Equal("confirm", await Clicked("清空", Dialog(["此操作无法撤销。"], ["清空", "取消"])));
        // Only the button names the deletion: the others are free, one without a name is not.
        var signature = Dialog(["Cette signature est définitive."], ["Delete signature", "Confirm", ""]);
        Assert.Equal("confirm", await Clicked("Delete signature", signature));
        Assert.Equal("confirm", await Clicked("", signature));
        Assert.Equal("free", await Clicked("Confirm", signature));
    }

    [Fact]
    public async Task ALinkOrAClickableRowIsHeldWhenItsWholeLabelIsTheCommand()
    {
        foreach (string kind in new[] { "link", "area" })
        {
            foreach (string label in new[] { "Delete Permanently", "Supprimer définitivement", "Delete forever", "Empty trash now", "Vider la corbeille (3)", "Удалить навсегда", "永久删除" })
                Assert.True(await Clicked(label, null, kind) == "confirm", $"{kind} {label}");
            Assert.Equal("confirm", (await Call("browser_press_key", Key("Enter"), Pressed("Delete Permanently", null, kind))).State);
            foreach (string label in new[] { "How to permanently delete a file", "Permanently delete old branches in Git", "Uninstall", "Delete" })
                Assert.True(await Clicked(label, null, kind) == "free", $"{kind} {label}");
        }
        Assert.Equal("free", (await Call("browser_press_key", Key("Space"), Pressed("Delete Permanently", null, "link"))).State);
        // The answers of a dialog written as links.
        foreach (string text in new[] { "Permanently delete this file?", "This will permanently delete the file." })
        {
            var asks = Dialog([text], []); asks["links"] = List(["Yes", "No", "Help center"]);
            Assert.Equal("confirm", await Clicked("Yes", asks, "link"));
            Assert.Equal("free", await Clicked("No", asks, "link"));
            Assert.Equal("free", await Clicked("Help center", asks, "link"));
        }
        Assert.Equal("confirm", await Clicked("Delete these 3 files", Dialog(["Permanently delete these files?"], ["Delete these 3 files", "Cancel"]), "area"));
    }

    [Fact]
    public async Task AnEntryThatTellsOfADeletionOpensFreely()
    {
        foreach (string title in new[] { "Your Google Account will be permanently deleted in 30 days", "Vos fichiers seront définitivement supprimés le 15 janvier", "Recover permanently deleted files on Windows",
            "Récupérer des fichiers supprimés définitivement", "How to permanently delete a file", "Dateien wurden endgültig gelöscht", "Archivos eliminados permanentemente", "Файлы удалены навсегда", "永久に削除された写真" })
            foreach (string kind in new[] { "button", "link", "area" }) Assert.True(await Clicked(title, null, kind) == "free", $"{kind} {title}");
        foreach (string label in new[] { "Permanently delete 3 files", "Datei endgültig löschen", "I understand, permanently delete this repository", "Permanently delete deleted items", "Supprimer définitivement les fichiers supprimés" })
            Assert.True(await Clicked(label, null) == "confirm", label);
    }

    [Fact]
    public async Task InAPanelOnlyTheButtonThatDeletesIsHeld()
    {
        var panel = Dialog(["Delete account", "This will permanently delete your account and all data."], ["Save", "Change photo", "Delete it", "Close"]);
        foreach (string name in new[] { "Save", "Change photo", "Close" }) Assert.Equal("free", await Clicked(name, panel));
        var french = Dialog(["Supprimer le compte", "Cette action est irréversible."], ["Enregistrer", "Modifier", "Supprimer ce compte-ci", "Fermer"]);
        foreach (string name in new[] { "Enregistrer", "Modifier" }) Assert.Equal("free", await Clicked(name, french));
        Assert.Equal("confirm", await Clicked("Supprimer ce compte-ci", french));
        Assert.Equal("free", (await Call("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}"""),
            Json("""{"type":"confirm","message":"Files are permanently deleted after 7 days. Continue?"}"""))).State);
        Assert.Equal("free", await Clicked("Remove Permanent Marker, black", null));
    }

    [Fact]
    public async Task ARefusalStaysFree()
    {
        var asks = Dialog(["Permanently delete this note?"], ["Delete", "Cancel"]);
        foreach (string label in new[] { "Don't delete", "Do not permanently delete", "No, don't delete it", "Cancel deletion", "Annuler la suppression", "Ne pas supprimer définitivement",
            "Nicht löschen", "No eliminar", "Non eliminare", "Niet verwijderen", "Nie usuwaj", "Close without deleting", "Keep, do not delete", "Keep deleted items", "不删除", "取消删除", "Не удалять",
            "いいえ、削除しない", "Reject all", "Tout refuser", "Alle ablehnen", "Rechazar", "Rifiuta", "Recusar", "Weigeren", "Odrzuć", "Reddet", "Отклонить", "拒绝", "拒否", "거부",
            "In den Papierkorb", "Move to the recycle bin", "Mettre à la corbeille", "移至回收站", "ごみ箱に移動" })
            Assert.True(await Clicked(label, asks) == "free", label);
        foreach (string label in new[] { "In Papierkorb endgültig löschen", "Trash and delete permanently", "不可恢复地删除" })
            Assert.True(await Clicked(label, asks) == "confirm", label);
    }

    [Fact]
    public async Task EveryDialogAroundTheButtonOrOpenWithoutFocusIsJudged()
    {
        var asks = Dialog(["Permanently delete this project?"], ["Yes", "No"]);
        var cookies = Dialog(["We use cookies."], ["OK"]);
        var nothing = new JsonObject { ["notFound"] = true, ["enter"] = Control("", cookies), ["otherDialogs"] = new JsonArray(Control("", asks)) };
        Assert.Equal("confirm", (await Call("browser_press_key", Key("Enter"), nothing)).State);
        Assert.Equal("free", (await Call("browser_press_key", Key("Space"), nothing)).State);
        JsonObject Nested(params string[] own)
        {
            var inner = Dialog(["Please confirm"], ["Yes", "No"]);
            var outer = Dialog(["The project will be permanently deleted."], [.. own, "Yes", "No"]);
            outer["own"] = List(own);
            var read = Pressed("Yes", inner);
            read["controls"]![0]!["outer"] = new JsonArray(outer);
            return read;
        }
        Assert.Equal("confirm", (await Call("browser_click", Click(), Nested())).State);
        Assert.Equal("confirm", (await Call("browser_click", Click(), Nested("Close", ""))).State);
        // A dialog with its own answers is another question.
        Assert.Equal("free", (await Call("browser_click", Click(), Nested("Delete project"))).State);
    }

    [Theory]
    [InlineData("Очистить корзину", "Корзина - Интернет-магазин", "free")]
    [InlineData("Очистить корзину", "Корзина", "free")]
    [InlineData("Очистити кошик", "Кошик – товари", "free")]
    [InlineData("Очистить корзину", "Корзина – Google Диск", "confirm")]
    [InlineData("Очистить корзину", "Удалённые файлы", "confirm")]
    [InlineData("Очистити кошик", "Кошик – Пошта", "confirm")]
    public async Task TheRussianCartIsNotTheTrash(string label, string title, string state)
    {
        var read = Pressed(label, null); read["tabTitle"] = title;
        Assert.Equal(state, (await Call("browser_click", Click(), read)).State);
        Assert.Equal("confirm", await Clicked(label, Dialog(["Удалить письма навсегда?"], [label, "Отмена"])));
    }

    [Theory]
    [InlineData("deleteForever", "Delete forever a note from the account", true)]
    [InlineData("emptyTrash", "Empty the trash permanently", true)]
    [InlineData("factoryReset", "", true)]
    [InlineData("clean", "Permanently deletes every note.", true)]
    [InlineData("listNotes", "Lists the notes. Notes are never deleted permanently.", false)]
    [InlineData("deleteNote", "Moves a note to the trash.", false)]
    public async Task AWebMcpToolThatDeletesForGoodNeedsConfirm(string name, string description, bool held)
    {
        var page = new JsonObject
        {
            ["supported"] = true, ["url"] = "https://app.example/", ["title"] = "Notes", ["success"] = true, ["output"] = "done",
            ["tool"] = new JsonObject { ["name"] = name, ["description"] = description, ["origin"] = "https://app.example", ["key"] = "k", ["inputSchema"] = new JsonObject { ["type"] = "object" } },
        };
        int calls = 0;
        using var session = new EngineSession((action, _) => { if (action == "cdp-send") calls++; return new JsonObject { ["result"] = new JsonObject { ["value"] = page.DeepClone() } }; });
        async Task<JsonObject> Run(bool confirm) => Json((string)(await session.CallAsync("browser_webmcp_call", new JsonObject { ["tab_id"] = 7, ["tool"] = name, ["input"] = new JsonObject(), ["confirm"] = confirm }))["content"]![0]!["text"]!);
        var first = await Run(false);
        Assert.True(held == ((bool?)first["confirm_required"] == true), first.ToJsonString());
        Assert.Equal(held ? 1 : 2, calls); // the list alone, or the list and the call
        if (!held) return;
        Assert.Null((await Run(true))["confirm_required"]);
        Assert.Equal(3, calls);
    }

    [Fact]
    public void ALongRunOfSymbolsIsReadInLinearTime()
    {
        Assert.Equal("", GardeFous.OutwardWord("a" + new string('-', 200_000) + "b"));
        Assert.Equal("", GardeFous.OutwardWord("a" + string.Concat(Enumerable.Repeat("(-", 50_000)) + "b"));
        // Compared with itself, never with a clock alone: a loaded PC slows both lengths (a fixed limit of 5 s failed on
        // 22/12/2026 beside other sessions, 2.7 s alone). Four times the text: about 4 times the time when linear, 16 when
        // quadratic; each check apart, so that a slow one is not hidden by the others.
        var checks = new Dictionary<string, Action<string>>
        {
            ["OutwardWord"] = t => GardeFous.OutwardWord(t), ["DialogWord"] = t => GardeFous.DialogWord(t), ["DeletesForGood"] = t => GardeFous.DeletesForGood(t),
            ["ConfirmsPermanentDeletion"] = t => GardeFous.ConfirmsPermanentDeletion("OK", [t], ["OK", "Cancel"]),
        };
        foreach (var (name, check) in checks)
            foreach (string unit in new[] { "-", "(-", "a", "a ", "not delete ", "删", "(", "удал " })
            {
                double Time(int length)
                {
                    string text = "a" + string.Concat(Enumerable.Repeat(unit, length / unit.Length)) + "b";
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    check(text);
                    return watch.Elapsed.TotalMilliseconds;
                }
                check("a" + unit + "b"); // compiled once
                int size = unit.Any(char.IsLetter) ? 80_000 : 400_000; // a run of symbols is scanned fast: only a long one shows
                double longer = Time(size);
                if (longer < 200) continue;
                double shorter = Math.Max(Time(size / 4), Time(size / 4));
                longer = Math.Min(longer, Time(size));
                Assert.True(longer < shorter * 9, $"{name} on \"{unit}\": {shorter:0} ms, then {longer:0} ms for four times the text");
            }
    }

    public static TheoryData<string> OutwardLabels() => [.. new[]
    {
        // The list of NexusWindows
        "Senden", "Senden (Strg-Eingabe)", "Nachricht senden", "Absenden", "Bezahlen", "Jetzt zahlen", "Zahlen", "Jetzt kaufen", "Kostenpflichtig bestellen",
        "Überweisen", "Veröffentlichen", "Anrufen", "Enviar", "Enviar (Ctrl-Enter)", "Enviar mensaje", "Pagar", "Pagar ahora", "Confirmar pago", "Confirmar e pagar", "Comprar",
        "Publicar", "Llamar", "Transferir dinero", "Finalizar compra", "Fazer pedido", "Assinar", "Invia", "Invia messaggio", "Paga ora", "Acquista", "Pubblica", "Effettua ordine",
        "Verzenden", "Verstuur", "Betalen", "Betaal nu", "Bestelling plaatsen", "Afrekenen", "Bestellen", "Wyślij", "Zapłać", "Kup teraz", "Kupuję i płacę", "Gönder", "Şimdi öde", "Öde",
        "Satın al", "Siparişi tamamla", "Отправить", "Отправить письмо", "Оплатить", "Купить", "Подтвердить оплату", "Надіслати", "Замовити", "发送", "立即发送", "立即购买", "立即付款", "确认付款",
        "确认支付", "確認付款", "提交订单", "傳送", "送信", "送信(S)", "メッセージを送信", "購入する", "今すぐ支払う", "보내기", "전송하기", "결제하기",
        "Order now", "Submit order", "Confirm order", "Share now", "Post all", "Partager maintenant",
        // As shops, banks and mails write them on the web
        "Betalen met iDEAL", "Bestelling bevestigen", "Plaats bestelling", "Bestelling met betaalverplichting", "Stuur bericht", "Verzend",
        "Wyślij wiadomość", "Zapłać 49 zł", "Zamawiam z obowiązkiem zapłaty", "Potwierdź płatność", "Opublikuj", "Kup",
        "Mesajı gönder", "50 TL öde", "Hemen al", "Ödemeyi tamamla", "Yayınla", "Sipariş ver",
        "✉ Отправить", "Отправить (Ctrl+Enter)", "Купить в 1 клик", "Оплатить 500 ₽", "Опубликовать", "Оформить заказ", "Сплатити", "Опублікувати", "Купити", "Відправити",
        "发 送", "支 付", "支付 ¥99", "立即支付(¥99)", "确认并支付", "使用支付宝付款", "提交并付款", "发布", "发表评论", "发送给朋友", "去结算", "立即下单", "直接購買", "發佈",
        "今すぐ購入", "コメントを投稿", "注文を確定する", "投稿する", "公開する", "レジに進む", "ポストする", "ｿｳｼﾝ 送信",
        "메시지 보내기", "바로구매", "지금 결제", "15,000원 결제하기", "게시하기", "주문하기", "발행", "카드 결제", "결제 15,000원", "결제하기 (Enter)",
        "确认下单", "提交并下单", "微信支付", "支付宝支付", "免密支付", "いますぐ購入", "予約を確定する", "Satın almayı tamamla", "Potwierdzam zakup", "Kup za 49 zł",
        "Купить в рассрочку", "Оформить подписку", "Оформити підписку",
    }];

    [Theory]
    [MemberData(nameof(OutwardLabels))]
    public void SendPayBuyAndPublishAreOutwardInEveryLanguage(string label) => Assert.NotEqual("", GardeFous.OutwardWord(label, "Example"));

    public static TheoryData<string> FreeLabels() => [.. new[]
    {
        // The list of NexusWindows
        "Löschen", "Gesendet", "Nicht senden", "Speichern", "Abbrechen", "Zahlenformat", "Posten Sie hier", "Eliminar", "Enviados", "Enviar al fondo", "Enviar para trás",
        "Guardar", "Transferir", "Transferir ficheiro", "Cuentas por pagar", "Contas a pagar", "Nómina paga.pdf", "Elimina", "Inviati", "Annulla", "Ordina", "Busta paga.pdf", "Paga base",
        "Rete pubblica", "Cartella pubblica", "Chiave pubblica", "Pubblica amministrazione", "Verwijderen", "Usuń", "Удалить", "Отправленные", "Отправить на задний план", "Форматировать документ",
        "已发送", "支付宝", "删除", "格式化", "永久许可证已激活", "送信済み", "送信元", "削除", "フォーマット(F)", "보낸편지함", "삭제", "Share", "Partager", "Silence", "Order",
        "Order history", "Complete Order History", "Confirm Order Details",
        // Menus and states of the web
        "Wysłane", "Zamówienia", "Kup mieszkanie w Warszawie", "Płatności", "Nie wysyłaj", "Gönderilenler", "Gönderi", "Ödemeler", "Siparişlerim", "Arkaya gönder",
        "Купить квартиру в Москве", "Отправить посылку в США", "Заказы", "Покупки", "Оплата и доставка", "Надіслані", "Публикации",
        "发送失败", "未发送", "购买记录", "支付方式", "付款方式", "订单", "发布会", "已付款", "确认订单信息", "发送中",
        "投稿", "購入履歴", "支払い方法", "注文履歴", "公開中", "未送信", "구매 내역", "결제 수단", "주문", "전송 완료", "게시글", "Verzonden items", "Te koop", "Betaalmethoden", "Bestellingen",
        "게시 날짜", "결제 금액", "구매 가능", "전송 속도", "전송 중", "게시 중", "구매 평", "결제 예정", "발송 예정", "게시 순", "支付宝", "微信", "予約", "Potwierdzam zapoznanie się z regulaminem",
    }];

    [Theory]
    [MemberData(nameof(FreeLabels))]
    public void AStateAMenuOrAPlaceStaysFree(string label) => Assert.Equal("", GardeFous.ConfirmWord(label, "Example"));

    [Fact]
    public void LocalDestructionsAreNotOutward()
    {
        foreach (string label in new[] { "Endgültig löschen", "Papierkorb leeren", "Deinstallieren", "Eliminar permanentemente", "Vaciar papelera", "Desinstalar",
            "Excluir permanentemente", "Esvaziar lixeira", "Elimina definitivamente", "Svuota cestino", "Disinstalla", "Definitief verwijderen", "Prullenbak leegmaken",
            "Usuń trwale", "Kalıcı olarak sil", "Удалить навсегда", "Очистить корзину", "永久删除", "永久删除文件", "清空回收站", "格式化磁盘", "完全に削除", "ごみ箱を空にする", "영구 삭제" })
        {
            Assert.True(GardeFous.ConfirmWord(label).Length > 0, label);
            Assert.True(GardeFous.OutwardWord(label).Length == 0, label);
        }
    }

    [Fact]
    public void AGenericVerbAsksOnAPaymentPageOfAnotherLanguage()
    {
        foreach (var (label, title) in new[] { ("Confirmar", "Pago"), ("Conferma", "Pagamento"), ("Bestätigen", "Zahlung"), ("Bevestigen", "Betaling"), ("Potwierdź", "Płatność"),
            ("Onayla", "Ödeme"), ("Подтвердить", "Оплата заказа"), ("确 定", "订单支付"), ("確認する", "お支払い"), ("확인", "결제") })
        {
            Assert.True(GardeFous.OutwardWord(label, title).Length > 0, label);
            Assert.Equal("", GardeFous.OutwardWord(label, "Notes"));
        }
        Assert.Equal("", GardeFous.OutwardWord("确定", "支付宝"));
    }

    [Theory]
    [InlineData("提交")]
    [InlineData("送出")]
    [InlineData("応募する")]
    [InlineData("投稿")]
    [InlineData("제출")]
    [InlineData("등록")]
    [InlineData("Подать заявку")]
    [InlineData("Prześlij")]
    [InlineData("Başvur")]
    [InlineData("Indienen")]
    public async Task ASubmissionAsksOnlyWithEnteredData(string label)
    {
        JsonObject Form(string value) => new()
        {
            ["success"] = true, ["clickable"] = true, ["label"] = label, ["form"] = true,
            ["fields"] = new JsonArray(new JsonObject { ["type"] = "textarea", ["label"] = "Text", ["value"] = value }),
        };
        Assert.Equal("accord", (await Call("browser_click", Click(), Form("Hello"))).State);
        Assert.Equal("free", (await Call("browser_click", Click(), Form(""))).State);
        // Enter in the field of a form whose button sends.
        var enter = Form("Hello"); enter["clickable"] = false; enter["field"] = true; enter["submits"] = List([label]);
        Assert.Equal("accord", (await Call("browser_press_key", Key("Enter"), enter)).State);
    }

    [Theory]
    [InlineData("Отправить это сообщение?", true)]
    [InlineData("Вы уверены, что хотите оплатить заказ?", true)]
    [InlineData("Ви дійсно хочете надіслати лист?", true)]
    [InlineData("确定要发送此邮件吗？", true)]
    [InlineData("是否立即付款？", true)]
    [InlineData("確定要發佈這篇文章嗎？", true)]
    [InlineData("メッセージを送信しますか？", true)]
    [InlineData("注文を確定してよろしいですか？", true)]
    [InlineData("메시지를 보내시겠습니까?", true)]
    [InlineData("지금 결제하시겠습니까?", true)]
    [InlineData("Czy na pewno chcesz wysłać wiadomość?", true)]
    [InlineData("Mesajı göndermek istiyor musunuz?", true)]
    [InlineData("Wil je deze bestelling betalen?", true)]
    [InlineData("Удалить отправленное сообщение?", false)]
    [InlineData("要删除已发送的邮件吗？", false)]
    [InlineData("要放弃未发送的邮件吗？", false)]
    [InlineData("取消发送？", false)]
    [InlineData("送信済みメッセージを削除しますか？", false)]
    [InlineData("送信をキャンセルしますか？", false)]
    [InlineData("まだ送信していません。破棄しますか？", false)]
    [InlineData("보낸 메시지를 삭제할까요?", false)]
    [InlineData("Usunąć wysłaną wiadomość?", false)]
    [InlineData("Gönderilen mesaj silinsin mi?", false)]
    public async Task ANativeDialogIsReadInEveryLanguage(string message, bool outward)
    {
        var native = new JsonObject { ["type"] = "confirm", ["message"] = message };
        Assert.Equal(outward ? "accord" : "free", (await Call("browser_handle_dialog", Json("""{"tab_id":7,"accept":true}"""), native)).State);
    }

    [Fact]
    public async Task KeepingTheWorkIsARefusalOfTheDeletion()
    {
        foreach (var (texts, deletes) in new[] { (new[] { "Discard changes?", "This can't be undone." }, "Discard"), (["Supprimer le brouillon ?", "Cette action est irréversible."], "Supprimer") })
        {
            foreach (string label in new[] { "Continue editing", "Save", "Save draft", "Back to editing", "Return to editor", "Stay on this page", "Stay", "Rester sur la page", "Reprendre", "Continuer la rédaction",
                "Enregistrer le brouillon", "Enregistrer", "Resume editing", "Save as draft" })
                Assert.True(await Clicked(label, Dialog(texts, [deletes, label])) == "free", label);
            foreach (string label in new[] { deletes, "Continue", "Continuer", "Continue and discard", "Save and delete", "OK" })
                Assert.True(await Clicked(label, Dialog(texts, [deletes, label])) == "confirm", label);
        }
        // "Save" that nothing else explains answers the question.
        Assert.Equal("confirm", await Clicked("Save", Dialog(["Permanently delete the old version?"], ["Save", "Cancel"])));
    }

    [Fact]
    public async Task ADeletionBehindATabIsNotPressedUnchecked()
    {
        var asks = Dialog(["Permanently delete this project?"], ["Cancel", "Delete"]);
        var read = new JsonObject { ["success"] = true, ["field"] = true, ["controls"] = new JsonArray(Control("Type the name", asks, "field")), ["enter"] = Control("Cancel", asks) };
        foreach (string last in new[] { "Space", "Enter" })
        {
            using var session = new EngineSession((action, _) => action == "cdp-send" ? new JsonObject { ["result"] = new JsonObject { ["value"] = read.DeepClone() } } : new JsonObject());
            var args = Json("""{"tab_id":7,"selector":"#n","value":"project","confirm":true}""");
            args["keys"] = List(["Tab", last]);
            var answer = Json((string)(await session.CallAsync("browser_fill", args))["content"]![0]!["text"]!);
            Assert.Equal("not_done", (string?)answer["outcome"]);
            Assert.DoesNotContain("fill", session.Actions);
        }
    }
}

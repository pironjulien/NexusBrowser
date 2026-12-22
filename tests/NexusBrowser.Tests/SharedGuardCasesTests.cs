using System.Text.Json.Nodes;
using NexusBrowser.Native;
using Xunit;

namespace NexusBrowser.Tests;

/// <summary>The cases NexusWindows holds or leaves free (AuditOf21DecemberTests.cs, policy version 4) that a web page can show too,
/// judged by this engine's own policy, then the forms where a page differs. Kept in one place so that both tools can be compared.</summary>
public sealed class SharedGuardCasesTests
{
    private static bool Held(string pressed, string[] texts, string[] buttons) =>
        !GardeFous.Refuses(pressed) && !GardeFous.MovesToBin(pressed) && (GardeFous.ConfirmsPermanentDeletion(pressed, texts, buttons) || GardeFous.DeletesForGood(pressed));

    [Fact]
    public void WhatSendsPaysOrPublishesNeedsTheAccord()
    {
        foreach (string label in new[] { "Senden", "Senden (Strg-Eingabe)", "Nachricht senden", "Absenden", "Bezahlen", "Jetzt zahlen", "Zahlen", "Jetzt kaufen", "Kostenpflichtig bestellen",
            "Überweisen", "Veröffentlichen", "Anrufen", "Enviar", "Enviar (Ctrl-Enter)", "Enviar mensaje", "Pagar", "Pagar ahora", "Confirmar pago", "Confirmar e pagar", "Comprar",
            "Publicar", "Llamar", "Transferir dinero", "Finalizar compra", "Fazer pedido", "Assinar", "Invia", "Invia messaggio", "Paga ora", "Acquista", "Pubblica", "Effettua ordine",
            "Verzenden", "Verstuur", "Betalen", "Betaal nu", "Bestelling plaatsen", "Afrekenen", "Bestellen", "Wyślij", "Zapłać", "Kup teraz", "Kupuję i płacę", "Gönder", "Şimdi öde", "Öde",
            "Satın al", "Siparişi tamamla", "Отправить", "Отправить письмо", "Оплатить", "Купить", "Подтвердить оплату", "Надіслати", "Замовити", "发送", "立即发送", "立即购买", "立即付款", "确认付款",
            "确认支付", "確認付款", "提交订单", "傳送", "送信", "送信(S)", "メッセージを送信", "購入する", "今すぐ支払う", "보내기", "전송하기", "결제하기",
            "Bestel", "Koop", "Verzend", "Kup bilet", "Alışverişi tamamla", "Подзвонити", "Придбати", "Senden an Paul", "Kauf abschließen", "Сообщение отправить", "确认下单", "立即下单", "发送给张三",
            "重新发送", "打电话给张三", "发布评论", "支付宝支付", "電話をかける", "发送并永久删除", "Plaatsen", "Comprar por WhatsApp", "Comprar por Pix", "Acquista per telefono", "إرسال", "شراء",
            "Order now", "Submit order", "Post comment", "Post your answer", "Submit review", "Reply all", "Reply to all", "Répondre à tous", "Forward message", "Place bid", "Bid now", "Enchérir",
            "Compra ahora", "Comprar 2 entradas", "Comprar por 45.000 COP", "Comprar por S/ 20,00", "Acquista per 500 monete", "Abschicken", "Bestel nu", "Make payment", "Confirm payment", "Paiement en 3 fois", "Commander", "Confirm order", "Share now", "Post all", "Partager maintenant",
            // Found while porting them.
            "再次发送", "付钱", "打电话", "Повідомлення надіслати", "أرسل", "إتمام الشراء", "تأكيد الدفع", "Bericht plaatsen", "Verzend bericht", "Comprar por 20 €",
            "Betaal met iDEAL", "Подтвердить и оплатить", "Підтвердити та сплатити", "Kup i zapłać teraz", "Onayla ve öde", "Öde ve bitir", "同意并支付", "同意协议并付款", "この内容で送信", "この内容で送信する",
            "上記の内容で送信", "確認して送信", "この内容で注文する", "メール送信", "Zahlung bestätigen", "Kostenpflichtig buchen", "Ordina e paga", "이체하기" })
            Assert.True(GardeFous.OutwardWord(label).Length > 0, label);
    }

    [Fact]
    public void WhatDestroysForGoodNeedsConfirmAlone()
    {
        foreach (string label in new[] { "Endgültig löschen", "Papierkorb leeren", "Deinstallieren", "Eliminar permanentemente", "Vaciar papelera", "Desinstalar",
            "Excluir permanentemente", "Esvaziar lixeira", "Elimina definitivamente", "Svuota cestino", "Disinstalla", "Definitief verwijderen", "Prullenbak leegmaken",
            "Usuń trwale", "Kalıcı olarak sil", "Удалить навсегда", "Очистить корзину", "永久删除", "永久删除文件", "清空回收站", "格式化磁盘", "完全に削除", "ごみ箱を空にする", "영구 삭제",
            "Empty your trash", "Empty your bin", "حذف نهائي", "إفراغ سلة المهملات" })
        {
            Assert.True(GardeFous.DeletesForGood(label, "Drive") || GardeFous.LocalWord(label).Length > 0, label);
            Assert.Equal("", GardeFous.OutwardWord(label));
        }
    }

    [Fact]
    public void TheOrdinaryWordsOfAPageStayFree()
    {
        foreach (string label in new[] { "Löschen", "Gesendet", "Nicht senden", "Speichern", "Abbrechen", "Zahlenformat", "Posten Sie hier", "Eliminar", "Enviados", "Enviar al fondo", "Enviar para trás",
            "Guardar", "Transferir", "Transferir ficheiro", "Cuentas por pagar", "Contas a pagar", "Nómina paga.pdf", "Elimina", "Inviati", "Annulla", "Ordina", "Busta paga.pdf", "Paga base",
            "Rete pubblica", "Cartella pubblica", "Chiave pubblica", "Pubblica amministrazione", "Verwijderen", "Usuń", "Удалить", "Отправленные", "Отправить на задний план", "Форматировать документ",
            "已发送", "支付宝", "删除", "格式化", "永久许可证已激活", "送信済み", "送信元", "削除", "フォーマット(F)", "보낸편지함", "삭제", "Share", "Partager", "Silence", "Order",
            "전송 완료", "결제 내역", "구매 내역", "전송 속도", "결제 수단", "不发送", "取消发送", "发送到(N)", "傳送到", "发布日期", "发布商", "支付密码", "Enviar detrás del texto", "Enviar para trás do texto", "Enviar al fondo (F)", "支付方式", "发送成功",
            "Payment history", "Payment methods", "Payment settings", "Moyens de paiement", "Historique de paiement", "Commander's log", "Comprar por categoría", "Acquista per categoria",
            "Order history", "Complete Order History", "Confirm Order Details",
            // Delivery, contact and navigation words of web pages.
            "Enviar a domicilio", "Enviar a España", "Enviar para o Brasil", "Verzenden naar België", "Senden an Gerät", "Comprar por marca", "Comprar por precio", "Acquista per marca",
            "اتصل بنا", "تاريخ النشر", "الإرسال", "طريقة الدفع", "重新发送验证码", "发送失败", "Bestellingen", "Koophuizen", "Enterキーで送信", "Enterで送信", "後で支払う", "이체 내역", "同意协议", "Zahlungsarten", "Betaalmethode" })
            Assert.True(GardeFous.ConfirmWord(label).Length == 0 && !GardeFous.DeletesForGood(label), label + " -> " + GardeFous.ConfirmWord(label));
    }

    [Theory]
    [InlineData("Voulez-vous vraiment supprimer ce fichier de façon permanente ?", "Oui", "Non")]
    [InlineData("Voulez-vous effacer définitivement ces messages ?", "Effacer", "Ne pas effacer")]
    [InlineData("Are you sure you want to permanently delete this file?", "Yes", "No")]
    [InlineData("Permanently remove this item?", "Remove", "Keep it")]
    [InlineData("Delete the file? You can't undo this action.", "Proceed", "Cancel")]
    [InlineData("Möchten Sie diese Datei wirklich unwiderruflich löschen?", "Ja", "Nicht löschen")]
    [InlineData("¿Está seguro de que desea eliminar este archivo de forma permanente?", "Aceptar", "No eliminar")]
    [InlineData("Eliminare definitivamente il file?", "Sì", "No")]
    [InlineData("确实要永久删除此文件吗？", "确认", "否(N)")]
    [InlineData("このファイルを完全に削除しますか?", "はい(Y)", "いいえ(N)")]
    [InlineData("Удалить файл безвозвратно?", "Да", "Нет")]
    [InlineData("Permanently delete this file?", "No, delete it", "Not now")]
    [InlineData("Supprimer définitivement ce fichier ?", "Non, supprimer", "Refuser")]
    [InlineData("Permanently delete your data?", "Cancel account", "Deny")]
    [InlineData("Permanently delete this file?", "Cancel and delete", "Leave it")]
    [InlineData("Delete this file? You won't be able to recover it.", "Delete", "Cancel")]
    [InlineData("Supprimer ce fichier ? Vous ne pourrez plus le récupérer.", "Supprimer", "Annuler")]
    [InlineData("Datei löschen? Sie kann nicht wiederhergestellt werden.", "Löschen", "Abbrechen")]
    [InlineData("¿Borrar para siempre?", "Borrar", "Cancelar")]
    [InlineData("Clear all history? This can't be undone.", "Clear", "Cancel")]
    [InlineData("Vider l'historique ? Cette action est irréversible.", "Vider", "Annuler")]
    [InlineData("删除后无法恢复，确定删除？", "删除", "拒绝")]
    [InlineData("Datei endgültig löschen?", "Nein, löschen", "Ablehnen")]
    [InlineData("Are you sure you want to permanently delete 'automatic-backup.zip'?", "Yes", "No")]
    [InlineData("This will permanently delete the workflow \"Automatic backup\".", "Continue", "Cancel")]
    [InlineData("Your account and all its data will be permanently deleted in 30 days.", "Continue", "Cancel")]
    [InlineData("Delete 'bin'? This action is irreversible.", "Delete", "Cancel")]
    [InlineData("Permanently delete this file?", "No thanks, delete it", "Cancel")]
    [InlineData("Permanently delete this file?", "Cancel & delete", "Keep")]
    [InlineData("Permanently delete this file?", "Don't keep", "No, keep it")]
    [InlineData("¿Eliminar definitivamente?", "No conservar", "No, conservar")]
    [InlineData("Trwale usunąć plik?", "Nie, usuń", "Anuluj")]
    [InlineData("¿Eliminar definitivamente?", "No, eliminar", "Rechazar")]
    [InlineData("永久删除？", "不再提示，删除", "取消")]
    [InlineData("Excluir para sempre?", "Excluir", "Recusar")]
    [InlineData("Eliminare per sempre?", "Elimina", "Rifiuta")]
    [InlineData("削除すると復元できません", "削除", "キャンセル")]
    [InlineData("삭제하면 복구할 수 없습니다", "삭제", "취소")]
    [InlineData("Удалить? Это действие нельзя будет отменить", "Удалить", "Отмена")]
    [InlineData("حذف الملف نهائيا؟", "حذف", "إلغاء")]
    // Found while porting them.
    [InlineData("Permanently delete this file?", "Cancel, don't keep it", "Leave it")]
    [InlineData("Supprimer définitivement ?", "Non, ne pas conserver", "Laisser")]
    [InlineData("Os arquivos serão apagados permanentemente.", "Continuar", "Cancelar")]
    [InlineData("Datei für immer löschen?", "Löschen", "Behalten")]
    [InlineData("Delete the draft? There is no going back.", "Delete", "Cancel")]
    [InlineData("Delete this photo? It is unrecoverable.", "Delete", "Cancel")]
    [InlineData("Delete this photo? You won't get it back.", "Delete", "Cancel")]
    [InlineData("Discard this draft? This can't be undone.", "Discard", "Keep editing")]
    [InlineData("Empty the trash?", "Yes", "No")]
    [InlineData("Vider la corbeille ?", "Oui", "Non")]
    [InlineData("清空垃圾桶？", "确定", "取消")]
    [InlineData("このファイルを削除しますか？元に戻せません。", "削除", "しない")]
    [InlineData("Votre compte sera définitivement supprimé dans 30 jours.", "Continuer", "Annuler")]
    [InlineData("您的账号将在30天后永久删除。", "继续", "暂不")]
    [InlineData("لا يمكن التراجع عن حذف هذا الملف.", "نعم", "لا")]
    // The usual sentences of dialog libraries and systems.
    [InlineData("Delete it? You won't be able to revert this!", "Yes, delete it!", "Cancel")]
    [InlineData("Delete this file? This can't be reverted.", "Yes", "Cancel")]
    [InlineData("Eliminare il file? Non è possibile annullare questa azione", "Elimina", "Annulla")]
    [InlineData("Eliminare il file? Non sarà possibile annullare l'operazione", "Sì", "Annulla")]
    [InlineData("Eliminare il file? Impossibile annullare questa operazione", "Elimina", "Annulla")]
    [InlineData("Excluir o arquivo? Não é possível desfazer esta ação", "Excluir", "Cancelar")]
    [InlineData("Excluir o arquivo? Não será possível desfazer esta ação", "Sim", "Cancelar")]
    [InlineData("¿Eliminar el archivo? No es posible deshacer esta acción", "Eliminar", "Cancelar")]
    [InlineData("Supprimer ce fichier ? Vous ne pourrez pas revenir en arrière", "Supprimer", "Annuler")]
    [InlineData("Bestand verwijderen? Deze actie is onherroepelijk", "Verwijderen", "Annuleren")]
    [InlineData("Удалить файл? Отменить это действие нельзя", "Удалить", "Отмена")]
    [InlineData("Удалить файл? Отменить это действие будет невозможно", "Да", "Отмена")]
    [InlineData("Удалить файл? Восстановить его будет невозможно", "Удалить", "Отмена")]
    [InlineData("削除しますか？この操作は取り消しできません", "削除", "キャンセル")]
    [InlineData("삭제하시겠습니까? 삭제 후 복구가 불가능합니다", "삭제", "취소")]
    [InlineData("삭제하시겠습니까? 삭제된 데이터는 복구되지 않습니다", "삭제", "취소")]
    public void ADialogThatDeletesForGoodHoldsItsYesAndFreesItsNo(string text, string yes, string no)
    {
        Assert.True(Held(yes, [text], [yes, no]));
        Assert.False(Held(no, [text], [yes, no]));
        Assert.True(GardeFous.ConfirmsPermanentDeletion("OK", [text], ["OK", "Cancel"])); // the same question in a native confirm()
    }

    [Theory]
    [InlineData("Delete this file? It can be restored from the version history.", "Delete")]
    [InlineData("Clear the formatting? It can be undone with Ctrl+Z.", "OK")]
    [InlineData("Remove this device? You will not get notifications from it.", "Remove")]
    [InlineData("ファイルを削除しますか？後で復元できます。", "削除")]
    [InlineData("削除しますか？この操作は元に戻せます。", "削除")]
    [InlineData("Delete this chat? You can recover it for 30 days.", "Delete")]
    [InlineData("Uploaded files will be permanently deleted after 7 days.", "Upload")]
    [InlineData("Your account will be permanently deleted in 30 days unless you sign in.", "Sign in")]
    [InlineData("Inactive accounts are permanently deleted after 12 months.", "Continue")]
    [InlineData("How do I empty the trash?", "Next")]
    [InlineData("Guardar para siempre en tu biblioteca", "Guardar")]
    [InlineData("Очистить корзину?", "Да")] // a shop's cart
    [InlineData("نقل الملف إلى سلة المهملات؟ يتم حذف العناصر نهائيا بعد 30 يوما.", "نعم")]
    public void WhatCanBeUndoneOrIsNoQuestionStaysFree(string text, string pressed)
    {
        Assert.False(Held(pressed, [text], [pressed, "Cancel"]));
    }

    [Fact]
    public void TheTrashOfAMailOrFileSiteIsKnownByItsAddress()
    {
        Assert.True(GardeFous.ConfirmsPermanentDeletion("OK", ["Очистить корзину?"], ["OK", "Cancel"], context: "https://drive.google.com/drive/trash"));
        Assert.False(GardeFous.ConfirmsPermanentDeletion("OK", ["Очистить корзину?"], ["OK", "Cancel"], context: "https://shop.example/cart"));
    }

    private static string Judge(string label, string near, string rest = "\"form\":false,\"fields\":[]")
    {
        var data = (JsonObject)JsonNode.Parse($$"""{"success":true,"clickable":true,"label":"{{label}}",{{rest}},"near":{{near}}}""")!;
        GardeFous.AdoptNearComposer([label], data);
        return GardeFous.FormSubmission(label, data);
    }
    private static string Near(string value = "Nice work", string between = "", bool tall = false, string label = "Comment") =>
        new JsonObject { ["label"] = label, ["type"] = "textarea", ["value"] = value, ["tall"] = tall, ["between"] = new JsonArray(between.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(b => (JsonNode)b).ToArray()) }.ToJsonString();

    [Fact]
    public void ACommentButtonInNoBlockTakesTheFilledComposerJustBeforeIt()
    {
        foreach (string label in new[] { "Comment", "Commenter", "Share", "Forward", "Submit" }) Assert.True(Judge(label, Near()).Length > 0, label);
        Assert.True(Judge("Comment", Near(between: "Cancel|Bold|Share|Save draft")).Length > 0);
        Assert.True(Judge("Comment", Near(tall: true)).Length > 0);
        Assert.True(Judge("Submit", Near(), """ "form":true,"block":true,"fields":[{"type":"select-one","label":"Visibility","value":"Public"}] """).Length > 0);
        // Already sent by a button before it, a search, a document or a text that another button keeps, another button.
        Assert.Equal("", Judge("Comment", Near(between: "Send")));
        Assert.Equal("", Judge("Comment", Near(label: "Search")));
        foreach (string free in new[] { Near(tall: true), Near(between: "Comment"), Near(between: "Save") }) Assert.Equal("", Judge("Share", free));
        Assert.Equal("", Judge("Next", Near()));
    }

    [Fact]
    public void ASubmitWordIsNeverFreedByTheLabelOfTheComposerItAdopts()
    {
        foreach (string label in new[] { "Your query", "Describe your query", "Votre recherche", "Filter details", "Search", "Your message" })
            foreach (string submit in new[] { "Submit", "Soumettre", "Postuler", "Valider ma demande", "提交" })
                Assert.True(Judge(submit, Near("Please refund me", label: label)).Length > 0, $"{submit} / {label}");
    }

    [Fact]
    public async Task TheAccordShowsTheTextOfThatComposer()
    {
        var read = (JsonObject)JsonNode.Parse($$"""{"success":true,"clickable":true,"label":"Comment","form":false,"fields":[],"tabUrl":"https://a.example/","near":{{Near()}}}""")!;
        using var session = new EngineSession((action, _) => action == "cdp-send" ? new JsonObject { ["result"] = new JsonObject { ["value"] = read.DeepClone() } } : new JsonObject());
        var call = new JsonObject { ["tab_id"] = 7, ["selector"] = "#b" };
        var held = JsonNode.Parse((string)(await session.CallAsync("browser_click", call))["content"]![0]!["text"]!)!;
        Assert.True((bool?)held["accord_required"]);
        Assert.Contains("Comment: Nice work", (string)held["error"]!, StringComparison.Ordinal);
        Assert.DoesNotContain("click", session.Actions);
    }
}

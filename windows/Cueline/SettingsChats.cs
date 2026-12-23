using System.Runtime.InteropServices;
using Cueline.Ask;
using Cueline.Core;

namespace Cueline;

/// <summary>The Chats section of the Settings window (SettingsChats.swift): which chat Ask continues, saving calls as
/// chats, and the line that opens this call's chat later. The list is read when Settings opens and when the assistant
/// changes.</summary>
sealed partial class SettingsWindow
{
    readonly ComboBox chat = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    readonly ComboBox place = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    readonly CheckBox saveCalls = new() { AutoSize = true, Text = "Save calls as chats", Margin = new Padding(3, 4, 3, 4) };
    readonly TextBox openLater = new() { ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Window, Size = new Size(330, 48), TabStop = false };
    FlowLayoutPanel? callRow;
    Label? callCaption;
    Button? copyLine;
    IReadOnlyList<ChatRef> recentChats = [], chatChoices = [];
    bool loadingChats;
    int listing;   // an older list's answer is not shown

    void BuildChats()
    {
        Section("Chats");
        chat.SelectedIndexChanged += ChatChosen;
        Row("Chat", chat);
        place.Items.AddRange(["A copy of the chat", "The chat itself"]);
        place.SelectedIndexChanged += PlaceChosen;
        Row("Continue in", place);
        saveCalls.CheckedChanged += SaveChosen;
        Row("", saveCalls);
        openLater.Font = new Font("Consolas", 9f);
        copyLine = MakeButton("Copy", CopyLine);
        callRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Visible = false, Margin = Padding.Empty };
        callRow.Controls.AddRange([new Label { Text = "This call is saved.", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 4, 3, 4) }, openLater, copyLine]);
        callCaption = Row("", callRow);
        callCaption.Visible = false;
        Note("Continuing a chat sends that chat's history with each Ask, so answers can start slower and use more of your plan.");
        Note("A copy leaves your chat as it was; the call's Asks go to a new chat, kept only when Save calls as chats is on. The chat itself adds your Asks to that chat, whatever the Save switch. Antigravity always adds to the chat itself.");
        FillChats();
    }

    // ---- the list ----

    async void LoadChats()
    {
        var a = app.Settings.AskAssistant;
        var mine = ++listing;
        if (a != shownAssistant || recentChats.Count == 0) recentChats = [];
        loadingChats = true;
        FillChats();
        var list = await Task.Run(() => ChatFiles.Recent(a));
        if (IsDisposed || mine != listing) return;
        recentChats = list;
        loadingChats = false;
        FillChats();
    }

    /// <summary>"New chat each call", then the recent chats, the stored one too when it has fallen off the list.</summary>
    void FillChats()
    {
        chatChoices = ChatLists.Choices(recentChats, app.Settings.PickedChat);
        Quietly(() =>
        {
            chat.BeginUpdate();
            chat.Items.Clear();
            chat.Items.AddRange([.. ChatPicker.Items(chatChoices, loadingChats)]);
            chat.EndUpdate();
            SyncChats();
        });
    }

    void Quietly(Action act)
    {
        var was = syncing;
        syncing = true;
        try { act(); }
        finally { syncing = was; }
    }

    /// <summary>Shows the stored choices, and the call's chat while there is one. Antigravity always adds to the chat itself,
    /// and with no chat picked there is nothing to choose, so the place is off in both cases (its stored value stays).</summary>
    void SyncChats()
    {
        if (callRow is null || chat.Items.Count == 0) return;
        var s = app.Settings;
        var id = s.PickedChat?.Id;
        var at = id is null ? 0 : chat.Items.Cast<ChatPicker.Item>().ToList().FindIndex(i => i.Id == id);
        if (chat.SelectedIndex != Math.Max(0, at)) chat.SelectedIndex = Math.Max(0, at);
        var antigravity = s.AskAssistant == Assistant.Antigravity;
        place.SelectedIndex = antigravity || s.AskChatInPlace ? 1 : 0;
        place.Enabled = !antigravity && id is not null;
        saveCalls.Checked = s.AskSaveChats;

        var call = app.Ask.CallChat;
        if (call is not null) openLater.Text = call.OpenLater(AssistantCli.Folder);
        if (callShown == call is not null) return;
        callRow.Visible = callCaption!.Visible = callShown = call is not null;
        KeepOnScreen();
    }

    /// <summary>What the call's row is set to: its Visible is false while its page is hidden.</summary>
    bool callShown;

    // ---- choices ----

    void Change(Action<PresenterSettings> change)
    {
        if (syncing) return;
        var s = app.Settings.Clone();
        change(s);
        app.Apply(s);
        Quietly(SyncChats);
    }

    void ChatChosen(object? sender, EventArgs e)
    {
        if (syncing || chat.SelectedItem is not ChatPicker.Item item) return;
        if (item.Note) { Quietly(SyncChats); return; }   // not a choice: back to the stored one
        Change(s =>
        {
            if (item.Id is { } id && chatChoices.FirstOrDefault(c => c.Id == id) is { } picked) s.AskChats[s.AskAssistant] = picked;
            else s.AskChats.Remove(s.AskAssistant);   // "New chat each call"
        });
    }

    void PlaceChosen(object? sender, EventArgs e) => Change(s => s.AskChatInPlace = place.SelectedIndex == 1);
    void SaveChosen(object? sender, EventArgs e) => Change(s => s.AskSaveChats = saveCalls.Checked);

    async void CopyLine()
    {
        try { Clipboard.SetText(openLater.Text); }
        catch (ExternalException) { return; }   // another app is using the clipboard: the button stays as it was
        copyLine!.Text = "Copied";
        await Task.Delay(1500);
        if (!IsDisposed) copyLine.Text = "Copy";
    }
}

using Cueline.Core;

namespace Cueline;

/// <summary>"Save recaps to" on the Chats page (SettingsRecap.swift): the folder End Call and Write Recap writes a file in.
/// None by default, so no file is written unless the presenter picks one.</summary>
sealed partial class SettingsWindow
{
    readonly Label recapFolder = new() { AutoSize = false, AutoEllipsis = true, Size = new Size(330, 22), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Margin = new Padding(3, 5, 3, 3) };
    Button? noRecapFolder;

    void BuildRecap()
    {
        Section("Recap");
        Row("Save recaps to", recapFolder);
        noRecapFolder = MakeButton("Clear", () => Change(s => s.AskRecapFolder = null));
        Row("", Line(MakeButton("Choose...", ChooseRecapFolder), noRecapFolder));
        Note("End Call and Write Recap is in the tray menu. Recaps are shown on the strip; a file is written only if you pick a folder.");
        Note("The file has the script title, the date, the Summary, the Action items and the call's questions and answers. A spoken question's line is what the caller said, as heard. The rest of the words heard are not in it.");
    }

    void SyncRecap()
    {
        var folder = app.Settings.AskRecapFolder;
        recapFolder.Text = folder ?? "None";
        tips.SetToolTip(recapFolder, folder);
        if (noRecapFolder is not null) noRecapFolder.Enabled = folder is not null;
    }

    void ChooseRecapFolder()
    {
        using var d = new FolderBrowserDialog { Description = "Choose where recaps are saved", UseDescriptionForTitle = true, ShowNewFolderButton = true };
        if (app.Settings.AskRecapFolder is { } now) d.InitialDirectory = now;
        if (d.ShowDialog(this) == DialogResult.OK) Change(s => s.AskRecapFolder = d.SelectedPath);
    }
}

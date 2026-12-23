using System.Globalization;

namespace Cueline.Core;

/// <summary>A chat the user can pick to continue, as the assistant lists it. `Folder`: where it ran (Claude only), so
/// `claude --resume` can find it.</summary>
public sealed record ChatRef(string Id, string Title, DateTimeOffset Updated, string? Folder);

/// <summary>
/// What one Ask does about chats (ChatPlan.swift).
/// `ContinueId`: the chat to continue, or to copy when `Fork` (Codex only); null starts a new one. `Save`: keep the chat.
/// `Name`: for a chat Claude makes and keeps. `Folder`: where Claude runs, when not the ask folder. `IncludeEarlier`: the
/// chat does not hold this call's earlier questions and answers, so they are sent again. `ExcerptOf`: the picked Claude
/// chat whose recent conversation goes into the prompt as text. That Ask is a new chat, not a fork: a fork replays the
/// chat's stored tool lists, and then the model writes tool calls out as text.
/// </summary>
public sealed record ChatPlan(string? ContinueId = null, bool Fork = false, bool Save = false, string? Name = null, string? Folder = null,
    bool IncludeEarlier = true, string? ExcerptOf = null)
{
    /// <summary>A new chat that is not kept, with earlier Asks sent again.</summary>
    public static ChatPlan Plain { get; } = new();

    /// <summary>`callChat`: this call's own chat, once a whole answer made it so. `inPlace`: a picked chat is continued
    /// itself, not in a copy (Antigravity always does that); it is the user's own, so it is kept and never renamed.</summary>
    public static ChatPlan Make(Assistant assistant, string? callChat, ChatRef? picked, bool save, bool inPlace, Func<string, bool> folderExists, DateTime now)
    {
        var claude = assistant == Assistant.Claude;
        var antigravity = assistant == Assistant.Antigravity;
        // `claude --resume` finds the user's own chat only from that chat's folder. A copy is made in the ask folder.
        var folder = claude && inPlace && picked?.Folder is { Length: > 0 } path && folderExists(path) ? path : null;
        var keep = save || (inPlace && picked is not null && !antigravity);
        // Antigravity keeps every chat whatever the switch, so once the call has its conversation it stays in it.
        if (callChat is not null && (keep || antigravity)) return new(callChat, Save: keep, Folder: folder, IncludeEarlier: false);
        if (picked is null) return new(Save: save, Name: save && claude ? NameFor(now) : null);
        if (claude && !inPlace) return new(Save: keep, Name: keep ? NameFor(now) : null, ExcerptOf: picked.Id);
        return new(picked.Id, Fork: !antigravity && !inPlace, Save: keep, Folder: folder);
    }

    /// <summary>For an Ask with a picture, which must never be written into a chat that is kept: not saved, not named, never
    /// the call's chat. With a picked chat it is an unsaved copy that still knows it: Claude gets its recent text, Codex an
    /// ephemeral fork.</summary>
    public static ChatPlan ForScreen(Assistant assistant, string? picked) => string.IsNullOrEmpty(picked) ? Plain : assistant switch
    {
        Assistant.Claude => new(ExcerptOf: picked),
        Assistant.Codex => new(picked, Fork: true),
        _ => Plain,
    };

    static string NameFor(DateTime now) => "Cueline call, " + now.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>The chat of the current call, as Settings shows it. `Folder`: Claude only, when not the ask folder.</summary>
public sealed record CallChat(Assistant Assistant, string Id, string? Folder)
{
    /// <summary>The PowerShell line that opens it later. In single quotes only ' itself is special, and is doubled.</summary>
    public string OpenLater(string askFolder) => Assistant switch
    {
        Assistant.Codex => "codex resume " + Id,
        Assistant.Antigravity => "agy --conversation " + Id,
        _ => $"cd '{(Folder ?? askFolder).Replace("'", "''")}'; claude --resume {Id}",
    };
}

/// <summary>Which chat the current call is in (CallChats.swift). A call starts when Cueline does and when another script is
/// loaded (Reset), and starts over when the assistant, the picked chat, the save switch or the place changes.</summary>
public sealed class CallChats
{
    sealed record Config(Assistant Assistant, string? Picked, bool Save, bool InPlace);

    Config? config, asking;
    CallChat? chat;

    /// <summary>A new call. An Ask still answering is not part of it: its settings no longer match.</summary>
    public void Reset()
    {
        config = null;
        chat = null;
    }

    /// <summary>What the next Ask does about chats.</summary>
    public ChatPlan Plan(Assistant assistant, ChatRef? picked, bool save, bool inPlace, Func<string, bool> folderExists, DateTime now)
    {
        var wanted = new Config(assistant, picked?.Id, save, inPlace);
        if (config != wanted) { config = wanted; chat = null; }
        asking = wanted;
        return ChatPlan.Make(assistant, chat?.Id, picked, save, inPlace, folderExists, now);
    }

    /// <summary>The Ask that `plan` made ended as `outcome` in the chat `session`. Only a whole answer makes it the call's
    /// chat, and only a chat that is kept. A fork that reports the chat it came from is not one: the next Ask would write
    /// into the user's own chat.</summary>
    public void Finished(AskOutcome outcome, string? session, ChatPlan plan)
    {
        if (outcome.Kind != AskOutcomeKind.Done || string.IsNullOrEmpty(session) || asking is not { } c || c != config) return;
        var kept = c.Save || c.Assistant == Assistant.Antigravity || (c.InPlace && c.Picked is not null);
        if (kept && !(plan.Fork && session == plan.ContinueId)) chat = new(c.Assistant, session, plan.Folder);
    }

    /// <summary>The call's chat, if the settings are still the ones it started with.</summary>
    public CallChat? Current(Assistant assistant, string? picked, bool save, bool inPlace) =>
        config == new Config(assistant, picked, save, inPlace) ? chat : null;
}

/// <summary>The call's chat for Ask (AskChats.swift): each Ask's plan from the settings as they are, the chat the Ask
/// reported, and the chat kept once it has answered.</summary>
public sealed class AskChats(Func<PresenterSettings> settings, Func<string, bool> folderExists)
{
    readonly CallChats calls = new();
    string? session;
    CallChat? shown;

    /// <summary>`Current` changed through Ask itself: a first whole answer in a kept chat, or a new call.</summary>
    public event Action? Changed;

    /// <summary>The assistant and the plan of the Ask in flight.</summary>
    public Assistant Assistant { get; private set; }
    public ChatPlan Plan { get; private set; } = ChatPlan.Plain;

    public ChatPlan Begin()
    {
        var s = settings();
        Assistant = s.AskAssistant;
        session = null;
        return Plan = calls.Plan(Assistant, s.PickedChat, s.AskSaveChats, s.AskChatInPlace, folderExists, DateTime.Now);
    }

    /// <summary>The next Ask carries a picture.</summary>
    public ChatPlan BeginForScreen()
    {
        Begin();
        return Plan = ChatPlan.ForScreen(Assistant, settings().PickedChat?.Id);
    }

    public void Reported(string id) => session = id;

    public void Finished(AskOutcome outcome)
    {
        calls.Finished(outcome, session, Plan);
        Notify();
    }

    public void Reset()
    {
        calls.Reset();
        Notify();
    }

    public CallChat? Current
    {
        get { var s = settings(); return calls.Current(s.AskAssistant, s.PickedChat?.Id, s.AskSaveChats, s.AskChatInPlace); }
    }

    /// <summary>The Ask in flight resumed the presenter's own chat (Claude or Codex), which replays its stored tool lists.</summary>
    public bool ResumedPicked => Assistant != Assistant.Antigravity && Plan is { Fork: false, ContinueId: { } id } && id == settings().AskChats.GetValueOrDefault(Assistant)?.Id;

    void Notify()
    {
        if (Current == shown) return;
        shown = Current;
        Changed?.Invoke();
    }
}

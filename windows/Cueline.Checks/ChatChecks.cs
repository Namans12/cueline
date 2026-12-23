using System.Text.Json;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>What Ask does about chats (ChatPlanChecks.swift and CallChatChecks.swift): continue, copy, save, name and
/// folder, and which chat the call keeps and when.</summary>
static class ChatChecks
{
    static readonly DateTime Noon = new(2026, 12, 12, 14, 5, 0);
    const string Name = "Cueline call, 12 Dec 14:05", Folder = @"C:\Users\x\proj";
    static readonly Assistant[] All = [Assistant.Claude, Assistant.Codex, Assistant.Antigravity], ClaudeAndCodex = [Assistant.Claude, Assistant.Codex];
    static readonly bool[] Either = [false, true];
    static readonly AskOutcome Ok = new(AskOutcomeKind.Done, "ok");

    static ChatRef Ref(string id, string? folder = Folder) => new(id, "T", DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), folder);

    static ChatPlan Make(Assistant a, string? call = null, ChatRef? picked = null, bool save = false, bool inPlace = false, bool exists = true) =>
        ChatPlan.Make(a, call, picked, save, inPlace, _ => exists, Noon);

    static ChatPlan Plan(CallChats c, Assistant a, ChatRef? picked = null, bool save = false, bool inPlace = false) =>
        c.Plan(a, picked, save, inPlace, _ => true, Noon);

    public static void Run()
    {
        Check("chat plan: a new chat each call is plain, or saved with a name Claude only gets", () =>
        {
            foreach (var a in All)
            {
                Equal(ChatPlan.Plain, Make(a));
                Equal(new ChatPlan(Save: true, Name: a == Assistant.Claude ? Name : null), Make(a, save: true));
                Equal(new ChatPlan("c1", Save: true, IncludeEarlier: false), Make(a, "c1", save: true), "the call's own chat, nothing sent again");
            }
            Equal("Cueline call, 3 Jan 09:07", ChatPlan.Make(Assistant.Claude, null, null, true, false, _ => true, new DateTime(2027, 1, 3, 9, 7, 0)).Name);
        });

        Check("chat plan: a copy is a fork in Codex, and a new chat with the old one as text in Claude", () =>
        {
            foreach (var save in Either)
            {
                Equal(new ChatPlan("p1", Fork: true, Save: save), Make(Assistant.Codex, picked: Ref("p1"), save: save));
                Equal(new ChatPlan(Save: save, Name: save ? Name : null, ExcerptOf: "p1"), Make(Assistant.Claude, picked: Ref("p1"), save: save));
            }
            foreach (var a in ClaudeAndCodex)
            {
                Equal(new ChatPlan("c1", Save: true, IncludeEarlier: false), Make(a, "c1", Ref("p1"), save: true), "later Asks continue the copy, from the ask folder");
                Equal(Make(a, picked: Ref("p1")), Make(a, "c1", Ref("p1")), "not saving: every Ask copies again");
                Expect(Make(a, "c1").IncludeEarlier && Make(a, "c1").ContinueId is null);
            }
            Equal("p1", Make(Assistant.Claude, picked: Ref("p1", null), exists: false).ExcerptOf);
        });

        Check("chat plan: Antigravity adds to the chat, whatever the switches", () =>
        {
            Equal(new ChatPlan("g1"), Make(Assistant.Antigravity, picked: Ref("g1")));
            Equal(new ChatPlan("g1", Save: true), Make(Assistant.Antigravity, picked: Ref("g1"), save: true));
            Equal(new ChatPlan("g2", IncludeEarlier: false), Make(Assistant.Antigravity, "g2", Ref("g1")), "the call's chat wins");
            foreach (var save in Either)
                foreach (var call in new[] { null, "g1" })
                    foreach (var picked in new[] { null, Ref("g1") })
                        Equal(Make(Assistant.Antigravity, call, picked, save), Make(Assistant.Antigravity, call, picked, save, inPlace: true));
        });

        Check("chat plan: the chat itself is continued, kept and never renamed; Claude's runs in its own folder", () =>
        {
            foreach (var a in ClaudeAndCodex)
                foreach (var save in Either)
                {
                    var folder = a == Assistant.Claude ? Folder : null;
                    Equal(new ChatPlan("p1", Save: true, Folder: folder), Make(a, picked: Ref("p1"), save: save, inPlace: true));
                    Equal(new ChatPlan("c1", Save: true, Folder: folder, IncludeEarlier: false), Make(a, "c1", Ref("p1"), save, inPlace: true));
                    Equal(Make(a, save: save), Make(a, save: save, inPlace: true), "no chat picked: as before");
                }
            foreach (var gone in new[] { Make(Assistant.Claude, picked: Ref("p1"), inPlace: true, exists: false), Make(Assistant.Claude, picked: Ref("p1", ""), inPlace: true), Make(Assistant.Claude, picked: Ref("p1", null), inPlace: true) })
                Expect(gone.Folder is null && gone.ContinueId == "p1", "no folder: the ask folder");
        });

        Check("open later: a PowerShell line for Claude, with a quote in the folder doubled", () =>
        {
            const string ask = @"C:\Users\x\AppData\Local\Cueline\ask";
            Equal(@"cd 'C:\Users\x\AppData\Local\Cueline\ask'; claude --resume s1", new CallChat(Assistant.Claude, "s1", null).OpenLater(ask));
            Equal(@"cd 'C:\it''s ""a"" $HOME `b`'; claude --resume s1", new CallChat(Assistant.Claude, "s1", @"C:\it's ""a"" $HOME `b`").OpenLater(ask));
            Equal("codex resume t1", new CallChat(Assistant.Codex, "t1", null).OpenLater(ask));
            Equal("agy --conversation g1", new CallChat(Assistant.Antigravity, "g1", null).OpenLater(ask));
        });

        Check("call chat: with nothing changed there is none, and every Ask is plain", () =>
        {
            foreach (var a in ClaudeAndCodex)
            {
                var c = new CallChats();
                c.Finished(Ok, "s1", Plan(c, a));
                Expect(c.Current(a, null, false, false) is null);
                Equal(ChatPlan.Plain, Plan(c, a));
            }
        });

        Check("call chat: saving keeps the first whole answer's chat, and later Asks continue it", () =>
        {
            foreach (var a in All)
            {
                var c = new CallChats();
                var first = Plan(c, a, save: true);
                foreach (var kind in new[] { AskOutcomeKind.CutOff, AskOutcomeKind.Failed, AskOutcomeKind.Text, AskOutcomeKind.Ignore }) c.Finished(new(kind, "x"), "s1", first);
                c.Finished(Ok, null, first);
                Expect(c.Current(a, null, true, false) is null, "only a whole answer that names its chat");
                c.Finished(Ok, "t1", first);
                Equal(new CallChat(a, "t1", null), c.Current(a, null, true, false));
                Equal(new ChatPlan("t1", Save: true, IncludeEarlier: false), Plan(c, a, save: true));
                c.Finished(new(AskOutcomeKind.CutOff, "x"), "t2", first);
                Equal("t1", c.Current(a, null, true, false)!.Id);
                c.Finished(Ok, "t2", first);
                Equal("t2", c.Current(a, null, true, false)!.Id, "the latest id");
            }
        });

        Check("call chat: a fork that reports the chat it came from is never kept, or the next Ask would write into it", () =>
        {
            var c = new CallChats();
            c.Finished(Ok, "orig", Plan(c, Assistant.Codex, Ref("orig"), save: true));
            Expect(c.Current(Assistant.Codex, "orig", true, false) is null);
            var again = Plan(c, Assistant.Codex, Ref("orig"), save: true);
            Expect(again.Fork && again.ContinueId == "orig");
            c.Finished(Ok, "new1", again);
            Equal("new1", c.Current(Assistant.Codex, "orig", true, false)!.Id);
        });

        Check("call chat: another assistant, chat, save switch or place starts the call over", () =>
        {
            var c = new CallChats();
            c.Finished(Ok, "p1", Plan(c, Assistant.Codex, Ref("p1"), inPlace: true));
            Expect(c.Current(Assistant.Codex, "p1", false, true) is not null, "the chat itself is kept whatever the save switch");
            Expect(c.Current(Assistant.Claude, "p1", false, true) is null && c.Current(Assistant.Codex, "p2", false, true) is null);
            Expect(c.Current(Assistant.Codex, "p1", true, true) is null && c.Current(Assistant.Codex, "p1", false, false) is null);
            Plan(c, Assistant.Codex, Ref("p1"));
            Expect(c.Current(Assistant.Codex, "p1", false, true) is null && Plan(c, Assistant.Codex, Ref("p1"), inPlace: true).IncludeEarlier, "the old one is forgotten");
        });

        Check("call chat: another script forgets it, even for an Ask still answering", () =>
        {
            var c = new CallChats();
            var p = Plan(c, Assistant.Codex, save: true);
            c.Reset();
            c.Finished(Ok, "late", p);
            Expect(c.Current(Assistant.Codex, null, true, false) is null);
            c.Finished(Ok, "t1", Plan(c, Assistant.Codex, save: true));
            c.Reset();
            Expect(c.Current(Assistant.Codex, null, true, false) is null);
        });

        Check("call chat: Claude's saved copy lives in the ask folder; the chat itself in its own", () =>
        {
            var c = new CallChats();
            c.Finished(Ok, "new1", Plan(c, Assistant.Claude, Ref("p1"), save: true));
            Equal(new CallChat(Assistant.Claude, "new1", null), c.Current(Assistant.Claude, "p1", true, false));
            c.Finished(Ok, "p1", Plan(c, Assistant.Claude, Ref("p1"), inPlace: true));
            Equal(new CallChat(Assistant.Claude, "p1", Folder), c.Current(Assistant.Claude, "p1", false, true));
        });

        Check("call chat: Antigravity stays in one conversation, and sends earlier Asks only once", () =>
        {
            foreach (var pick in new[] { null, Ref("g9") })
            {
                var c = new CallChats();
                var first = Plan(c, Assistant.Antigravity, pick);
                Expect(first.IncludeEarlier);
                c.Finished(Ok, "g9", first);
                Equal(new ChatPlan("g9", IncludeEarlier: false), Plan(c, Assistant.Antigravity, pick));
            }
        });
    }
}

/// <summary>The chats Settings lists, and a Claude chat as text (ChatListChecks.swift, ChatExcerptChecks.swift). The
/// chats here are made up.</summary>
static class ChatListChecks
{
    static readonly DateTimeOffset When = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    static ChatRef Ref(string id, string title = "T", string? folder = null) => new(id, title, When, folder);
    static string Json(object o) => JsonSerializer.Serialize(o);
    static string User(object content, string? cwd = null) => Json(new { type = "user", cwd, message = new { role = "user", content } });
    static ChatRef? Claude(string[] head, params string[] tail) => ChatLists.Claude("abc", When, string.Join('\n', head), string.Join('\n', tail));
    static string Title(string t) => Json(new { type = "custom-title", customTitle = t });
    static string Codex(string? id, string? name, string at) => Json(new { id, thread_name = name, updated_at = at });

    public static void Run()
    {
        Check("chat list, Claude: the first real message is the title, the folder the first cwd", () =>
        {
            Equal(new ChatRef("abc", "Plan the launch email", When, @"C:\work\app"), Claude([
                Json(new { type = "queue-operation" }), User("<local-command-caveat>hidden</local-command-caveat>", @"C:\work\app"),
                User("   Plan the\nlaunch   email  ", @"C:\work\other"), User("a later question")]));
            Equal("Real question here", Claude([
                """{"type":"user","isMeta":true,"message":{"content":"Meta line"}}""", """{"type":"user","isSidechain":true,"message":{"content":"Side"}}""",
                User(new object[] { new { type = "tool_result", content = "x" } }),
                User(new object[] { new { type = "tool_result", content = "x" }, new { type = "text", text = "Real question here" } })])!.Title);
            Equal(null, Claude([User("No folder")])!.Folder);
        });

        Check("chat list, Claude: the last title or summary wins, the file's end over its start; broken lines are skipped", () =>
        {
            string[] head = [User("Hello there"), Title("Early name")];
            Equal("Early name", Claude(head)!.Title);
            Equal("Final name", Claude(head, "ed\"}}", """{"type":"summary","summary":"Summed up"}""", """{"type":"custom-title","customTitle":""", Title("Final name"))!.Title);
            Equal("Just a summary", Claude(head, """{"type":"summary","summary":"Just a summary"}""")!.Title);
            Equal("Hello there", Claude([User("Hello there"), Title("  ")])!.Title);
            Equal("Untitled chat", Claude([User("<command-name>/clear</command-name>")])!.Title);
            Equal(string.Concat(Enumerable.Repeat("word ", 12)).Trim(), Claude([User(string.Concat(Enumerable.Repeat("word ", 30)))])!.Title, "60 characters");
            Expect(Claude([Json(new { type = "queue-operation" })]) is null && Claude([]) is null, "no message, no title: not a chat");
        });

        Check("chat list, Codex: the last line of an id wins, newest first, at most 25", () =>
        {
            var list = ChatLists.Codex([
                Codex("a", "Old name", "2026-12-01T10:00:00.5Z"), Codex("b", "Second", "2026-12-03T10:00:00.123456Z"), Codex("a", "New name", "2026-12-02T10:00:00Z"),
                "{broken", "", Codex(null, "No id", "2026-12-04T10:00:00Z"), Codex("c", null, "2026-12-05T10:00:00Z"), Codex("d", "Bad date", "yesterday")]);
            Equal(new[] { "c Untitled chat", "b Second", "a New name" }, list.Select(c => c.Id + " " + c.Title).ToArray());
            var many = ChatLists.Codex(Enumerable.Range(0, 40).Select(i => Codex("id" + i, new string('x', 100), $"2026-11-{1 + i % 28:00}T10:00:{i:00}Z")));
            Expect(many.Count == 25 && many.Zip(many.Skip(1)).All(p => p.First.Updated >= p.Second.Updated) && many[0].Title.Length == 60);
        });

        Check("chat list, Antigravity: title, else preview; chats inside a chat and ones never used are left out", () =>
        {
            static ChatLists.AntigravityRow Row(string id, string title, string preview, string at, string parent = "", int depth = 0) => new(id, title, preview, at, parent, depth);
            var list = ChatLists.Antigravity([
                Row("a", "Named", "ignored", "2026-12-12 14:44:35.8526+00:00"), Row("b", "", new string('p', 90), "2026-12-12 15:00:00+00:00"),
                Row("c", "", "", "2026-12-11 09:00:00.5+00:00"), Row("d", "Child", "x", "2026-12-12 16:00:00+00:00", "a"),
                Row("e", "Deep", "x", "2026-12-12 16:00:00+00:00", depth: 1), Row("f", "Never", "x", "0001-01-01 00:00:00+00:00"), Row("g", "Odd", "x", "not a date")]);
            Equal(new[] { "b " + new string('p', 60), "a Named", "c Untitled chat" }, list.Select(c => c.Id + " " + c.Title).ToArray());
        });

        Check("chat list: dates from SQLite and ISO, with or without fractions and offsets", () =>
        {
            var at = new DateTimeOffset(2026, 12, 12, 14, 44, 35, TimeSpan.Zero);
            foreach (var t in new[] { "2026-12-12T14:44:35Z", "2026-12-12 14:44:35+00:00", "2026-12-12 20:14:35+05:30" }) Equal(at, ChatLists.Date(t)!.Value.ToUniversalTime(), t);
            Expect(Math.Abs((ChatLists.Date("2026-12-12 14:44:35.8526+00:00")!.Value - at).TotalSeconds - 0.8526) < 0.0001);
            Expect(ChatLists.Date("") is null && ChatLists.Date("soon") is null);
        });

        Check("chat picker: every chat stays, also with the same title and day; the stored one never falls off", () =>
        {
            var day = new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.Zero);
            ChatRef R(string id, string title) => new(id, title, day, null);
            var items = ChatPicker.Items([R("A", "hi"), R("B", "Other"), R("C", "hi"), R("D", "New chat each call")], false, TimeZoneInfo.Utc);
            Equal(new[] { "New chat each call", "hi, 4 Mar", "Other, 4 Mar", "hi, 4 Mar", "New chat each call, 4 Mar" }, items.Select(i => i.Text).ToArray());
            Equal(new[] { null, "A", "B", "C", "D" }, items.Select(i => i.Id).ToArray());
            Expect(items.All(i => !i.Note));
            Equal(new ChatPicker.Item("Looking for chats...", null, true), ChatPicker.Items([], true)[^1]);
            Equal(new ChatPicker.Item("No earlier chats found", null, true), ChatPicker.Items([], false)[^1]);
            Equal(3, ChatPicker.Items([R("A", "hi")], true).Count);
            Equal(new[] { "z", "a" }, ChatLists.Choices([Ref("a")], Ref("z")).Select(c => c.Id).ToArray());
            Equal(new[] { "a", "b" }, ChatLists.Choices([Ref("a"), Ref("b")], Ref("b")).Select(c => c.Id).ToArray());
        });

        Check("chat list: a chat Cueline's own check made is known by its folder; a saved call is not one", () =>
        {
            const string ask = @"C:\Users\x\AppData\Local\Cueline\ask";
            Expect(ChatLists.IsCuelineCheck(Ref("a", "Reply with the single word OK", ask.ToUpperInvariant() + "\\"), ask));
            Expect(!ChatLists.IsCuelineCheck(Ref("a", "Cueline call, 12 Dec 14:05", ask), ask));
            Expect(!ChatLists.IsCuelineCheck(Ref("a", "Mine", @"C:\work"), ask) && !ChatLists.IsCuelineCheck(Ref("a"), ask));
        });

        Check("excerpt: only what was said is kept, in order", () =>
        {
            string[] file =
            [
                """{"type":"summary","summary":"A chat"}""", """{"type":"attachment","attachment":{"addedNames":["ToolSearch"]}}""",
                """{"type":"user","isMeta":true,"message":{"content":"meta note"}}""", User("<command-name>/model</command-name>"),
                User("Caveat: the messages below"), User("<local-command-stdout>Set model</local-command-stdout>"),
                User("Plan the launch.<system-reminder>hook text\nacross lines</system-reminder>"),
                """{"type":"assistant","message":{"content":[{"type":"thinking","thinking":"secret"},{"type":"text","text":"Sure, start with the date."},{"type":"tool_use","name":"Read"}]}}""",
                """{"type":"user","message":{"content":[{"type":"tool_result","content":"file body"}]}}""",
                """{"type":"assistant","isSidechain":true,"message":{"content":[{"type":"text","text":"helper talk"}]}}""",
                """{"type":"user","message":{"content":[{"type":"text","text":"And the \u2028budget?"},{"type":"image","source":{}}]}}""",
                """{"type":"assistant","message":{"content":[{"type":"text","text":"About ten thousand."}]}}""",
                """{"type":"assistant","message":{"content":[{"type":"te""",
            ];
            Equal("User: Plan the launch.\nAssistant: Sure, start with the date.\nUser: And the \u2028budget?\nAssistant: About ten thousand.",
                ClaudeChatExcerpt.Make(string.Join("\r\n", file)));
            Equal(null, ClaudeChatExcerpt.Make(""));
            Equal(null, ClaudeChatExcerpt.Make("not json\n" + User("<system-reminder>only this</system-reminder>")));
        });

        Check("excerpt: the newest lines win, and a line that is too long keeps its end", () =>
        {
            const string gone = "(earlier parts of the chat left out)\n";
            var five = string.Join('\n', Enumerable.Range(1, 5).Select(i => User($"line {i}")));   // "User: line 1" is 12 characters
            Equal(gone + "User: line 4\nUser: line 5", ClaudeChatExcerpt.Make(five, 25));
            Expect(ClaudeChatExcerpt.Make(five, 64)!.StartsWith("User: line 1"), "all of it fits");
            var end = new string('a', 50) + "END";
            Equal("User: \u2026" + end[^23..], ClaudeChatExcerpt.Make(User(end), 30));
            Equal(gone + "User: \u2026" + end[^23..], ClaudeChatExcerpt.Make(User("old") + "\n" + User(end), 30));
        });
    }
}

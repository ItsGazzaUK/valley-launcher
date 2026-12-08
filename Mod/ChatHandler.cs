using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>Answers viewer commands with cards on the stream, and (if allowed) moves the arrow.</summary>
public class ChatHandler
{
    class Card
    {
        public string Title;
        public string Body;
        public double Until;
    }

    readonly ModEntry _mod;
    readonly List<Card> _cards = new();
    readonly Dictionary<string, double> _lastByUser = new(StringComparer.OrdinalIgnoreCase);
    double _lastAnswer;

    static readonly string[] Words = { "where", "find", "get", "gift", "today", "birthday", "birthdays", "track", "love", "finder" };

    public ChatHandler(ModEntry mod) => _mod = mod;

    static double Now => Environment.TickCount64 / 1000.0;

    /// <summary>Call on the game thread. One command per call so a busy chat can't stall a frame.</summary>
    public void Process()
    {
        if (!_mod.Twitch.Commands.TryDequeue(out var cmd)) return;
        if (!_mod.Config.ChatCommandsEnabled || !Words.Contains(cmd.Word)) return;

        double now = Now;
        if (!cmd.IsPrivileged)
        {
            if (_lastByUser.TryGetValue(cmd.User, out var last) && now - last < _mod.Config.ViewerCooldownSeconds) return;
            if (now - _lastAnswer < 2) return;
        }

        try
        {
            var answer = Answer(cmd);
            if (answer == null) return;
            _lastByUser[cmd.User] = now;
            _lastAnswer = now;
            Show($"{cmd.User}: !{cmd.Word} {cmd.Argument}".TrimEnd(), answer);
        }
        catch (Exception ex)
        {
            _mod.Warn($"Chat command !{cmd.Word} failed: {ex}");
        }
    }

    public void Show(string title, string body)
    {
        _cards.Add(new Card { Title = title, Body = body, Until = Now + 12 });
        while (_cards.Count > 3) _cards.RemoveAt(0);
    }

    internal string Answer(ChatCommand cmd)
    {
        string arg = cmd.Argument;
        switch (cmd.Word)
        {
            case "finder":
                return "Try !where abigail, !get pufferfish, !gift sam, !today, !birthday";

            case "today":
                return string.Join(". ", Finder.TodayLines().Take(3));

            case "birthday":
            case "birthdays":
                var next = Finder.Birthdays(28).Take(3).ToList();
                return next.Count == 0 ? "No birthdays coming up."
                    : string.Join(", ", next.Select(p => $"{p.Npc.displayName} " + (p.InDays == 0 ? "TODAY" : $"in {p.InDays}d")));

            case "love":
                if (!StardewModdingAPI.Context.IsPlayerFree) return null;
                Game1.player.doEmote(20);
                return "sends the farmer some love!";

            case "gift":
                if (arg == "") return "Type !gift and a name, like !gift sam";
                var person = Finder.People(arg).FirstOrDefault(h => h.Npc.IsVillager);
                if (person == null) return $"I don't know anyone called {arg}.";
                var loved = Finder.LovedGifts(person.Npc);
                return loved.Count == 0 ? $"{person.Title} has no favourite gifts listed." : $"{person.Title} loves: {string.Join(", ", loved)}";

            case "get":
                if (arg == "") return "Type !get and an item, like !get pufferfish";
                var item = Guide.Search(arg, 1).FirstOrDefault();
                return item == null ? $"Never heard of {arg}." : $"{item.Title}: {string.Join(". ", Guide.Sources(item.ItemId).Take(3).Select(s => s.TrimEnd('.')))}";

            case "where":
            case "find":
                if (arg == "") return "Type !where and a name, like !where abigail";
                var hit = Best(arg);
                if (hit != null) return Describe(hit);
                var unknown = Guide.Search(arg, 1).FirstOrDefault();
                return unknown == null ? $"I can't find {arg}." : $"None right now. {unknown.Title}: {Guide.Sources(unknown.ItemId).FirstOrDefault()}";

            case "track":
                if (arg == "") return null;
                var who = _mod.Config.WhoCanTrack;
                if (who == "Off" || (who == "Mods" && !cmd.IsPrivileged)) return null;
                var target = Best(arg);
                if (target == null || !target.CanTrack) return $"I can't point at {arg}.";
                _mod.Tracker.Track(target);
                return "Arrow set: " + target.Title;
        }
        return null;
    }

    static Hit Best(string query)
    {
        // very short words match half the game
        if (query.Length < 2) return null;
        var person = Finder.People(query).FirstOrDefault();
        if (person != null && Finder.Rank(person.Title, query) < 2) return person;
        var ready = Finder.Ready(query).FirstOrDefault();
        var item = Finder.Items(query, 50).FirstOrDefault(h => h.Location != null) ?? Finder.Items(query, 1).FirstOrDefault();
        if (item != null && Finder.Rank(item.Title[..item.Title.LastIndexOf(" x", StringComparison.Ordinal)], query) < 2) return item;
        var place = Finder.Places(query).FirstOrDefault();
        if (place != null && Finder.Rank(place.Title, query) < 2) return place;
        return person ?? item ?? place ?? ready;
    }

    static string Describe(Hit hit)
    {
        if (hit.Npc != null) return $"{hit.Title} is at {hit.Sub}.";
        if (hit.ItemId != null) return $"{hit.Title} - {hit.Sub}.";
        return $"{hit.Title}: {hit.Details?.Invoke().FirstOrDefault()}";
    }

    public void Draw(SpriteBatch b, Theme theme)
    {
        double now = Now;
        _cards.RemoveAll(c => c.Until < now);
        if (!_mod.Config.ShowChatCards) return;

        int y = 90;
        const int width = 430;
        foreach (var card in _cards)
        {
            var lines = ValleyFinder.Draw.Wrap(card.Body, width - 32, 0.8f);
            if (lines.Count > 6)
            {
                lines = lines.Take(6).ToList();
                lines[5] += " ...";
            }
            var box = new Rectangle(12, y, width, 46 + lines.Count * 24);
            ValleyFinder.Draw.Panel(b, box, theme);
            ValleyFinder.Draw.Line(b, card.Title, new Vector2(box.X + 16, box.Y + 8), theme.Accent, width - 32, 0.85f);
            for (int i = 0; i < lines.Count; i++)
                ValleyFinder.Draw.Line(b, lines[i], new Vector2(box.X + 16, box.Y + 36 + i * 24), theme.Text, width - 32, 0.8f);
            y = box.Bottom + 12;
        }
    }
}

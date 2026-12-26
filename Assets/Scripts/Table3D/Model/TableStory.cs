using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>One line of what happened.</summary>
    public sealed class StoryLine
    {
        internal StoryLine(int playerId, string text, TableCard card = null, bool isTurn = false)
        {
            PlayerId = playerId;
            Text = text;
            Card = card;
            IsTurn = isTurn;
        }

        /// <summary>Whose doing it was.</summary>
        public int PlayerId { get; }
        public string Text { get; }

        /// <summary>The card to show for it, or null.</summary>
        public TableCard Card { get; }

        /// <summary>True for the line that a turn begins with.</summary>
        public bool IsTurn { get; }
    }

    /// <summary>
    /// Tells in short sentences what the players did, for looking back. Unlike the log it leaves out what does not matter to a
    /// player, and puts together what belongs together.
    /// </summary>
    public sealed class TableStory
    {
        /// <summary>Longer lists of names are cut off.</summary>
        private const int MostNames = 4;

        /// <summary>The most letters of an ability in a line.</summary>
        private const int MostText = 90;

        private readonly int _viewerId;
        private readonly Func<int, string> _nameOf;
        private readonly List<StoryLine> _lines = new List<StoryLine>();
        private int _start;

        /// <param name="viewerId">Whom it is told to.</param>
        /// <param name="nameOf">The name of a player.</param>
        public TableStory(int viewerId, Func<int, string> nameOf)
        {
            _viewerId = viewerId;
            _nameOf = nameOf;
        }

        /// <summary>Everything since your last turn began, with the oldest first.</summary>
        public IReadOnlyList<StoryLine> Lines => _lines;

        /// <summary>Goes up with every change.</summary>
        public int Version { get; private set; }

        /// <summary>Adds what happened at one time.</summary>
        public void Add(IReadOnlyList<TableEvent> events)
        {
            var told = new HashSet<TableEvent>();
            for (var i = 0; i < events.Count; i++)
            {
                var first = events[i];
                if (told.Contains(first)) continue;
                // In one turn, the same thing may happen to several cards, such as damage from three attackers.
                var group = events.Skip(i).TakeWhile(e => e == first || e.Kind != TableEventKind.TurnBegins).Where(e => !told.Contains(e) && IsAlike(first, e)).ToList();
                told.UnionWith(group);
                if (first.Kind == TableEventKind.TurnBegins) BeginTurn(first);
                else if (Tell(group) is string text && text.Length > 0) AddLine(new StoryLine(first.PlayerId, Wording.Capitalize(text), group.Select(e => e.Card).FirstOrDefault(c => c != null)));
            }
        }

        private void BeginTurn(TableEvent turn)
        {
            if (turn.PlayerId == _viewerId)
            {
                _lines.RemoveRange(0, _start);
                _start = _lines.Count;
            }
            AddLine(new StoryLine(turn.PlayerId, turn.PlayerId == _viewerId ? "Your turn" : $"{_nameOf(turn.PlayerId)}'s turn", isTurn: true));
        }

        private void AddLine(StoryLine line)
        {
            _lines.Add(line);
            Version++;
        }

        private static bool IsAlike(TableEvent a, TableEvent b)
        {
            if (a == b) return true;
            if (a.Kind != b.Kind || a.PlayerId != b.PlayerId || a.IsRoutine != b.IsRoutine || a.IsCombat != b.IsCombat) return false;
            var isSameTarget = a.TargetPlayerId == b.TargetPlayerId && IdOf(a.TargetCard) == IdOf(b.TargetCard);
            switch (a.Kind)
            {
                case TableEventKind.CardMoved: return a.FromZone == b.FromZone && a.ToZone == b.ToZone && IsLand(a.Card) == IsLand(b.Card) && IsCreature(a.Card) == IsCreature(b.Card) && a.Text == b.Text;
                case TableEventKind.TokenMade: return a.Card?.Name == b.Card?.Name;
                case TableEventKind.Turned: return a.Text == b.Text && a.Card?.Name == b.Card?.Name;
                case TableEventKind.AbilityTriggered: return isSameTarget && a.Card?.Name == b.Card?.Name && a.Text == b.Text;
                case TableEventKind.Attack:
                case TableEventKind.Block:
                case TableEventKind.Damage: return isSameTarget;
                case TableEventKind.LifeChanged: return a.Amount > 0 == b.Amount > 0;
                case TableEventKind.CountersChanged: return a.Text == b.Text && a.Amount > 0 == b.Amount > 0 && IdOf(a.Card) == IdOf(b.Card);
                case TableEventKind.ControlChanged: return true;
                case TableEventKind.Phased: return a.Text == b.Text;
                case TableEventKind.Chance: return TableChance.IsAlike(a, b);
                default: return false;
            }
        }

        /// <returns>Null for what is not worth telling.</returns>
        private string Tell(IReadOnlyList<TableEvent> group)
        {
            var one = group[0];
            var names = Join(group.Select(e => e.Card?.Name));
            var total = group.Sum(e => e.Amount);
            var aim = one.TargetPlayerId is int player ? Whom(player) : one.TargetCard?.Name;
            var at = aim == null || one.TargetPlayerId == one.PlayerId ? "" : $" on {aim}";
            switch (one.Kind)
            {
                case TableEventKind.TurnEnds: return $"{(one.PlayerId == _viewerId ? "Your turn" : _nameOf(one.PlayerId) + "'s turn")} in numbers: {one.Text}";
                case TableEventKind.SpellCast: return $"{Who(one.PlayerId, "cast")} {names}{at}{Explain(Wording.Shorten(one.Text, MostText))}";
                case TableEventKind.AbilityUsed: return $"{Who(one.PlayerId, "use")} {names}{at}{Explain(one.Text)}";
                case TableEventKind.AbilityTriggered: 
                    if (one.Card == null) return null;
                    return $"{one.Card.Name} triggers{at}{(group.Count == 1 ? "" : $" ({group.Count} times)")}{Explain(Wording.Shorten(FindEffect(one.Text, one.Card.Name), MostText))}";
                case TableEventKind.Stopped: return $"{names} {one.Text}";
                case TableEventKind.TokenMade: return $"{Who(one.PlayerId, "make")} {(group.Count == 1 ? Wording.AddArticle(one.Card?.Name ?? "") : $"{group.Count} {one.Card?.Name}")} {(group.Count == 1 ? "token" : "tokens")}";
                case TableEventKind.Attack: return $"{Who(one.PlayerId, "attack")} {aim} with {names}";
                case TableEventKind.Block: return $"{names} {(group.Count == 1 ? "blocks" : "block")} {aim}";
                // Wounds of creatures matter only when they die.
                case TableEventKind.Damage: 
                    if (!IsWorthTelling(one)) return null;
                    // A creature with double strike does it twice.
                    var sources = group.GroupBy(e => IdOf(e.Card)).Select(g => g.First().Card?.Name).ToList();
                    return $"{Join(sources)} {(sources.Count == 1 ? "deals" : "deal")} {total} damage to {aim}";
                case TableEventKind.LifeChanged: return one.IsRoutine ? null : $"{Who(one.PlayerId, total > 0 ? "gain" : "lose")} {Math.Abs(total)} life";
                case TableEventKind.PlayerOut: 
                    // "Bot 1 has no life left", but "You have no life left".
                    return one.PlayerId != _viewerId ? $"{_nameOf(one.PlayerId)} {one.Text} and is out of the game"
                        : $"You {(one.Text.StartsWith("has ", StringComparison.Ordinal) ? "have " + one.Text.Substring(4) : one.Text)} and are out of the game";
                case TableEventKind.CountersChanged:
                    var number = Math.Abs(total);
                    return total == 0 ? null : $"{one.Card?.Name} {(total > 0 ? "gets" : "loses")} {(number == 1 ? "a" : number.ToString())} {one.Text} {(number == 1 ? "counter" : "counters")}";
                case TableEventKind.ControlChanged: return $"{Who(one.PlayerId, "take")} control of {names}";
                case TableEventKind.Phased: return $"{names} {(group.Count == 1 ? "phases" : "phase")} {one.Text}";
                case TableEventKind.Turned when one.Text.Length == 0: return $"{Who(one.PlayerId, "turn")} {names} face up";
                case TableEventKind.Turned: return $"{(group.Count == 1 ? one.Text + " becomes" : $"{group.Count} x {one.Text} become")} {one.Card?.Name}";
                case TableEventKind.CardMoved: return one.IsRoutine ? null : TellMove(group, names);
                case TableEventKind.Chance:
                    var reason = TableChance.DescribeReason(group, Whom);
                    return $"{TableChance.DescribeStart(group, Who)}{(reason.Length == 0 ? "" : " " + reason)}: {TableChance.DescribeResult(group, Who)}";
                default: return null;
            }
        }

        private static bool IsWorthTelling(TableEvent damage) => damage.TargetPlayerId != null || HasType(damage.TargetCard, "Planeswalker") || HasType(damage.TargetCard, "Battle");

        private string TellMove(IReadOnlyList<TableEvent> group, string names)
        {
            var one = group[0];
            var isOne = group.Count == 1;
            var cards = isOne ? "a card" : $"{group.Count} cards";
            var what = names.Length == 0 ? cards : names;
            var why = one.Text.Length == 0 ? "" : " " + one.Text;
            switch (one.FromZone)
            {
                case ZoneType.Library when one.ToZone == ZoneType.Hand: return $"{Who(one.PlayerId, "draw")} {cards}";
                case ZoneType.Library when one.ToZone == ZoneType.Graveyard: return $"{Who(one.PlayerId, "put")} {what} from the library into the graveyard";
                case ZoneType.Library when one.ToZone == ZoneType.Battlefield: return $"{Who(one.PlayerId, "put")} {what} from the library onto the battlefield";
                case ZoneType.Hand when one.ToZone == ZoneType.Battlefield: return $"{Who(one.PlayerId, IsLand(one.Card) ? "play" : "put")} {what}{(IsLand(one.Card) ? "" : " onto the battlefield")}";
                case ZoneType.Hand when one.ToZone == ZoneType.Graveyard: return $"{Who(one.PlayerId, "discard")} {what}";
                case ZoneType.Graveyard when one.ToZone == ZoneType.Battlefield: return $"{what} {(isOne ? "comes" : "come")} back from the graveyard";
                case ZoneType.Graveyard when one.ToZone == ZoneType.Hand: return $"{Who(one.PlayerId, "take")} {what} back from the graveyard";
                case ZoneType.Battlefield when one.ToZone == ZoneType.Graveyard: return IsCreature(one.Card) ? $"{what} {(isOne ? "dies" : "die")}{why}" : $"{what} {(isOne ? "goes" : "go")} to the graveyard{why}";
                case ZoneType.Battlefield when one.ToZone == ZoneType.Hand: return $"{what} {(isOne ? "goes" : "go")} back to {(one.PlayerId == _viewerId ? "your" : _nameOf(one.PlayerId) + "'s")} hand";
                case ZoneType.Battlefield when one.ToZone == ZoneType.Library: return $"{what} {(isOne ? "goes" : "go")} back into the library";
                case ZoneType.Exile when one.ToZone == ZoneType.Battlefield: return $"{what} {(isOne ? "comes" : "come")} back from exile";
            }
            // A spell that goes to exile, as from flashback, has just been told.
            return one.ToZone == ZoneType.Exile && one.FromZone != ZoneType.Stack ? $"{what} {(isOne ? "is" : "are")} exiled" : null;
        }

        /// <summary>For example "You cast" or "Bot 1 casts".</summary>
        private string Who(int player, string verb) => Say(player, verb, _viewerId, _nameOf);

        /// <summary>The same for other texts about what a player does.</summary>
        public static string Say(int player, string verb, int viewerId, Func<int, string> nameOf) => player == viewerId ? "You " + verb : $"{nameOf(player)} {verb}s";
        private string Whom(int player) => player == _viewerId ? "you" : _nameOf(player);

        /// <summary>"When Bear enters, draw a card" becomes "draw a card", because it is told right after Bear has entered.</summary>
        private static string FindEffect(string text, string name)
        {
            // Many names have a comma as well, and the line begins with the name.
            text = text.Replace(name, "it");
            var effect = Trigger.Match(text).Groups["effect"].Value;
            return effect.Length == 0 ? text : effect;
        }

        // "Whenever a Goblin, Elf, or Bear you control attacks, if you have ten life, draw a card."
        private static readonly Regex Trigger = new Regex(@"^(?:When|Whenever|At)\b.*?, (?!if |or |and |[^,.]*, (?:or|and) )(?<effect>.+)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

        private static string Explain(string text) => text.Length == 0 ? "" : ": " + text.TrimEnd('.');

        /// <summary>For example "2 x Bear and Elf".</summary>
        internal static string Join(IEnumerable<string> names)
        {
            var groups = names.Where(n => !string.IsNullOrEmpty(n)).GroupBy(n => n).ToList();
            var isLong = groups.Count > MostNames;
            var parts = groups.Take(isLong ? MostNames - 1 : MostNames).Select(g => g.Count() == 1 ? g.Key : $"{g.Count()} x {g.Key}").ToList();
            if (isLong) parts.Add($"{groups.Skip(MostNames - 1).Sum(g => g.Count())} others");
            return parts.Count < 2 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        private static int? IdOf(TableCard card) => card == null || !card.IsFaceUp ? (int?)null : card.CardIds[0];
        private static bool IsLand(TableCard card) => HasType(card, "Land");
        private static bool IsCreature(TableCard card) => HasType(card, "Creature");
        private static bool HasType(TableCard card, string type) => card != null && card.TypeLine.IndexOf(type, StringComparison.Ordinal) >= 0;
    }
}

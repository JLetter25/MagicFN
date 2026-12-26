using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Families of conditions: what follows "if", "as long as" and "only if". They are tried after all others.
    internal sealed partial class OracleParser
    {
        private static readonly Regex CountersOnIt = new Regex(@"^(?<what>it|~|that creature|that permanent) (?:has|had) (?:(?<fewer>fewer than )?(?<n>[a-z]+|\d+)(?<limit> or more| or fewer)?|an?|(?<no>no)) (?:(?<type>[+-]\d/[+-]\d|[a-z]+) )?counters? on (?:it|them)$", Options);
        private static readonly Regex ManaPaid = new Regex(@"^(?:at least (?<least>[a-z]+)|(?<more>[a-z]+) or more|(?<symbols>(?:\{[WUBRGC]\})+)) (?:mana )?(?:was|were) spent to cast (?:it|~|this spell|that spell|them)$", Options);
        private static readonly Regex PlayerHas = new Regex(@"^(?<who>that player|that opponent|defending player|they|each player|each opponent) (?:(?<controls>controls?) (?<what>.+)|(?:has|have) (?<has>.+))$", Options);
        private static readonly Regex NothingDone = new Regex(@"^you (?:didn't|haven't) (?<what>cast|gain|gained|lose|lost|draw|drawn|discard|discarded|sacrifice|sacrificed|create|created) (?<rest>.+ this turn)$", Options);

        /// <summary>A condition that is put together from parts, such as who it is about, what is counted, and how much is enough.</summary>
        private Condition ParseFamilyCondition(string text)
        {
            if ((ParseConditionOfTurn(text) ?? ParseConditionOfCasting(text) ?? ParseConditionOfPlayers(text) ?? ParseConditionOfCards(text) ?? ParseDesignationCondition(text) ?? ParseFourthCondition(text) ?? ParseThisWayCondition(text) ?? ParseFifthCondition(text)) is Condition found) return found;
            // "It's your turn or you control a commander"
            foreach (Match split in Regex.Matches(text, @",? or (?:(?:if )?(?=(?:you|you've|~|it|that|an opponent|there|a) )|if (?=it's |\{))", Options))
            {
                var first = ParseCondition(text.Substring(0, split.Index));
                var second = first == null ? null : ParseCondition(text.Substring(split.Index + split.Length));
                if (second != null) return new Condition(text, c => first.IsMet(c) || second.IsMet(c));
            }
            return null;
        }

        // ---------------------------------------------------------------- The turn

        private Condition ParseConditionOfTurn(string text)
        {
            Condition Happened(Func<TriggerEvent, EffectContext, bool> what) => new Condition(text, c => c.State.History.Any(e => what(e, c)));

            switch (text.ToLowerInvariant())
            {
                case "it's your main phase": return new Condition(text, c => c.State.ActivePlayerId == c.ControllerId && c.State.Step.IsMainPhase());
                case "no spells were cast last turn": return new Condition(text, c => c.State.SpellsLastTurn.Count == 0);
                case "a player cast two or more spells last turn": return new Condition(text, c => c.State.SpellsLastTurn.Values.Any(n => n >= 2));
                case "you descended this turn":
                    return Happened((e, c) => e.Type == TriggerType.PutIntoGraveyard && e.Card.OwnerId == c.ControllerId && !e.Card.IsToken && e.Snapshot.Face.IsPermanent);
                case "a creature card was put into your graveyard from anywhere this turn":
                    return Happened((e, c) => e.Type == TriggerType.PutIntoGraveyard && e.Card.OwnerId == c.ControllerId && !e.Card.IsToken && e.Snapshot.Looks.HasType("Creature"));
                case "a player discarded a card this turn": return Happened((e, _) => e.Type == TriggerType.Discards);
                case "~ entered this turn": return new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.EntersBattlefield && c.HappenedToSource(e)));
                case "~ attacked this turn":
                case "it attacked this turn" when _scope.It?.Text == CardSet.Source.Text:
                    return new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.Attacks && c.HappenedToSource(e)));
                case "a counter was put on ~ this turn":
                    return new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.CounterPlaced && c.HappenedToSource(e)));
                case "you put a counter on a creature this turn":
                case "you've put a counter on a creature this turn":
                    return Happened((e, c) => e.Type == TriggerType.CounterPlaced && e.DoneBy == c.ControllerId && e.Snapshot.Looks.HasType("Creature"));
                case "you didn't attack with a creature this turn": return CountAttackers(1).Not;
                case "you gained and lost life this turn":
                    return new Condition(text, c => new[] { TriggerType.GainLife, TriggerType.LoseLife }.All(type => c.State.History.Any(e => e.Type == type && e.PlayerId == c.ControllerId)));
                case "you've cast both a creature spell and a noncreature spell this turn":
                    return new Condition(text, c => new[] { true, false }.All(isCreature => c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Snapshot.Looks.HasType("Creature") == isCreature)));
            }
            var match = NothingDone.Match(text);
            if (match.Success)
            {
                var did = Regex.Replace(match.Groups["what"].Value.ToLowerInvariant(), "^(?:lose)$", "lost");
                did = did == "gain" ? "gained" : did == "draw" ? "drawn" : did == "discard" || did == "sacrifice" || did == "create" ? did + (did[did.Length - 1] == 'e' ? "d" : "ed") : did;
                return ParseHistoryCondition($"you've {did} {match.Groups["rest"].Value}")?.Not;
            }
            match = Regex.Match(text, @"^(?:an?|(?<n>\w+) or more) cards? left your graveyard this turn$", Options);
            if (match.Success)
            {
                // A card that leaves it twice counts twice.
                var n = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 1;
                return n < 1 ? null : new Condition(text, c => c.State.History.Count(e => e.Type == TriggerType.LeavesGraveyard && e.Card.OwnerId == c.ControllerId && !e.Card.IsToken) >= n);
            }
            match = Regex.Match(text, @"^(?<who>a player|an opponent) (?<what>lost|gained) (?<n>\w+) or more life this turn$", Options);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var type = match.Groups["what"].Value.StartsWith("l", StringComparison.OrdinalIgnoreCase) ? TriggerType.LoseLife : TriggerType.GainLife;
                var isAny = match.Groups["who"].Value.StartsWith("a ", StringComparison.OrdinalIgnoreCase);
                return n < 1 ? null : new Condition(text, c => c.State.Players.Any(p => (isAny || p != c.Controller) && c.State.History.Where(e => e.Type == type && e.PlayerId == p.PlayerId).Sum(e => e.Amount) >= n));
            }
            match = Regex.Match(text, @"^you attacked with creatures with total power (?<n>\d+) or greater this combat$", Options);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                return new Condition(text, c => c.State.ActivePlayerId == c.ControllerId && c.State.Combat?.DeclaredPower >= n);
            }
            return null;
        }

        // ---------------------------------------------------------------- How it was cast

        /// <summary>The mana that was spent on the spell that an ability triggered for, also when that spell has been countered (608.2h).</summary>
        private static IReadOnlyList<ManaType> FindManaSpent(EffectContext c) =>
            c.Trigger?.Item?.ManaSpent ?? (c.Trigger?.Card is CardInstance card ? c.Remember(card).ManaSpent : Array.Empty<ManaType>());

        /// <summary>How much less that was than the mana value, which is the one that the spell had on the stack.</summary>
        private static int CountManaSaved(EffectContext c) =>
            c.Trigger?.Card is CardInstance card ? Math.Max(0, c.Remember(card).ManaValue - FindManaSpent(c).Count) : 0;

        private Condition ParseConditionOfCasting(string text)
        {
            var lower = text.ToLowerInvariant();
            // A spell knows it itself, a permanent remembers it, and a trigger can be about another one.
            // "That spell" stays the one that set off the trigger, whatever "it" is by now.
            var isThatSpell = !_isSpell && lower.EndsWith("that spell", StringComparison.Ordinal);
            var isAboutThis = !isThatSpell && (_isSpell || _scope.It?.Text == CardSet.Source.Text || lower.Contains("~"));
            var isAboutThat = !isAboutThis && (isThatSpell ? _scope.That : _scope.It)?.Text == CardSet.TriggerCard.Text;
            if (!isAboutThis && !isAboutThat) return null;
            if (isAboutThis) lower = Regex.Replace(lower, "^~ was cast\\b", "it was cast");
            CardSnapshot Find(EffectContext c) => isAboutThis ? c.Remember(c.Source) : c.Trigger?.Card == null ? null : c.Remember(c.Trigger.Card);
            StackItem Spell(EffectContext c) => isAboutThis ? (c.Item?.Kind == StackItemKind.Spell && !c.Item.IsCopy ? c.Item : null) : c.Trigger?.Item;
            bool WasCast(EffectContext c) => Spell(c) != null || Find(c)?.WasCast == true;
            ZoneType? From(EffectContext c) => Spell(c) != null ? Spell(c).CastFrom : Find(c)?.CastFrom;
            // Whoever has only gained control of the spell did not cast it.
            bool IsByYou(EffectContext c) => WasCast(c) && (Spell(c)?.OriginalControllerId ?? Find(c).CastById) == c.ControllerId;
            bool IsYourCard(EffectContext c) => (isAboutThis ? c.Source : c.Trigger?.Card)?.OwnerId == c.ControllerId;

            switch (lower)
            {
                case "it was cast":
                case "he was cast":
                case "she was cast": return new Condition(text, WasCast);
                case "it wasn't cast": return new Condition(text, c => !WasCast(c));
                case "you cast it": return new Condition(text, IsByYou);
                case "you cast it from your hand":
                case "it was cast from your hand": return new Condition(text, c => IsByYou(c) && From(c) == ZoneType.Hand);
                case "it was cast from your graveyard": return new Condition(text, c => WasCast(c) && IsYourCard(c) && From(c) == ZoneType.Graveyard);
                case "it was cast from a graveyard": return new Condition(text, c => WasCast(c) && From(c) == ZoneType.Graveyard);
                case "you cast it from your graveyard": return new Condition(text, c => IsByYou(c) && IsYourCard(c) && From(c) == ZoneType.Graveyard);
                case "it was cast from anywhere other than your hand": return new Condition(text, c => WasCast(c) && !(IsByYou(c) && From(c) == ZoneType.Hand));
                case "it was cast from exile": return new Condition(text, c => WasCast(c) && From(c) == ZoneType.Exile);
                case "you cast it from exile": return new Condition(text, c => IsByYou(c) && From(c) == ZoneType.Exile);
                case "it entered from your graveyard or you cast it from your graveyard":
                    return !isAboutThis ? null : new Condition(text, c => IsYourCard(c) && ((IsByYou(c) && From(c) == ZoneType.Graveyard) || (c.Trigger?.Type == TriggerType.EntersBattlefield && c.Trigger.CameFrom == ZoneType.Graveyard)));
            }
            var match = ManaPaid.Match(text);
            if (!match.Success) return null;
            IReadOnlyList<ManaType> Paid(EffectContext c) => Spell(c)?.ManaSpent ?? Find(c)?.ManaSpent ?? Array.Empty<ManaType>();
            if (!match.Groups["symbols"].Success)
            {
                var n = ParseWord((match.Groups["least"].Value + match.Groups["more"].Value).ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => Paid(c).Count >= n);
            }
            var needed = ParseManaTypes(match.Groups["symbols"].Value).GroupBy(m => m).ToList();
            return new Condition(text, c => needed.All(color => Paid(c).Count(m => m == color.Key) >= color.Count()));
        }

        private static readonly Regex AsksForMana = new Regex(@"(?<symbols>(?:\{[WUBRGC]\})+) was spent to cast (?:it|~|this spell)\b|at least (?<n>[a-z]+) (?<color>colorless|white|blue|black|red|green) mana was spent to cast (?:it|~|this spell)\b|colors? of mana spent to cast (?:it|~|this spell)\b|^Sunburst\b", Options | RegexOptions.Multiline);

        /// <summary>Finds out which mana makes a spell do more, see <see cref="CardBehavior.ManaWishes"/>.</summary>
        private static List<IReadOnlyList<ManaType>> FindManaWishes(string oracleText)
        {
            var wishes = new List<IReadOnlyList<ManaType>>();
            foreach (Match match in AsksForMana.Matches(Reminder.Replace(oracleText ?? "", "")))
            {
                if (match.Groups["symbols"].Success) wishes.Add(ParseManaTypes(match.Groups["symbols"].Value));
                else if (!match.Groups["color"].Success) wishes.AddRange(new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }.Select(color => new[] { color }));
                else if ((ParseColor(match.Groups["color"].Value) ?? ManaType.C) is var type && ParseWord(match.Groups["n"].Value.ToLowerInvariant()) is var count && count > 0) wishes.Add(Enumerable.Repeat(type, count).ToList());
            }
            return wishes;
        }

        private static List<ManaType> ParseManaTypes(string symbols) => Regex.Matches(symbols, "[WUBRGC]").Cast<Match>().Select(m => (ManaType)Enum.Parse(typeof(ManaType), m.Value)).ToList();

        // ---------------------------------------------------------------- Players

        /// <summary>A party has at most one Cleric, Rogue, Warrior and Wizard each. Somebody who is several of them fills only one place.</summary>
        private static int CountParty(PlayerState player)
        {
            var roles = new[] { "Cleric", "Rogue", "Warrior", "Wizard" };
            var members = player.Battlefield.Where(o => o.IsCreature).Select(o => roles.Select(r => o.Effective.HasType(r)).ToArray()).Where(m => m.Any(r => r)).ToList();
            var placed = new int?[roles.Length];
            bool Place(int member, bool[] tried)
            {
                for (var role = 0; role < roles.Length; role++)
                {
                    if (!members[member][role] || tried[role]) continue;
                    tried[role] = true;
                    if (placed[role] != null && !Place(placed[role].Value, tried)) continue;
                    placed[role] = member;
                    return true;
                }
                return false;
            }
            for (var i = 0; i < members.Count; i++) Place(i, new bool[roles.Length]);
            return placed.Count(p => p != null);
        }

        private Condition ParseConditionOfPlayers(string text)
        {
            switch (text.ToLowerInvariant())
            {
                case "you have a full party": return new Condition(text, c => CountParty(c.Controller) == 4);
                case "your life total is less than your starting life total": return new Condition(text, c => c.Controller.Life < c.State.Rules.StartingLife);
                case "two or more players have lost the game": return new Condition(text, c => c.State.Players.Count(p => p.HasLost) >= 2);
                case "defending player is poisoned":
                case "that player is poisoned":
                    var poisoned = _scope.ThatPlayer;
                    return poisoned == null ? null : new Condition(text, c => poisoned.Find(c).Any(p => p.PoisonCounters > 0));
            }
            var match = Regex.Match(text, "^you have (?:fewer than (?<fewer>[a-z]+)|(?<n>[a-z]+) or fewer) cards in hand$", Options);
            if (match.Success)
            {
                var n = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : ParseWord(match.Groups["fewer"].Value.ToLowerInvariant()) - 1;
                return n < 0 ? null : new Condition(text, c => c.Controller.Hand.Count <= n);
            }
            match = PlayerHas.Match(text);
            if (match.Success)
            {
                var name = match.Groups["who"].Value.ToLowerInvariant();
                var who = name == "each player" ? PlayerSet.Everyone : name == "each opponent" ? PlayerSet.Opponents : _scope.ThatPlayer;
                var limit = who == null ? null : ParsePlayerLimit(match.Groups["controls"].Success ? "who controls " + match.Groups["what"].Value : "who has " + match.Groups["has"].Value);
                if (limit == null) return null;
                var isEach = name.StartsWith("each", StringComparison.Ordinal);
                return new Condition(text, c => isEach ? who.Find(c).All(p => limit(p, c)) : who.Find(c).Any(p => limit(p, c)));
            }
            match = Regex.Match(text, "^(?<who>a player|an opponent) controls (?<what>no .+)$", Options);
            if (match.Success && ParsePlayerLimit("who controls " + match.Groups["what"].Value) is Func<PlayerState, EffectContext, bool> fits)
            {
                var players = match.Groups["who"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : PlayerSet.Everyone;
                return new Condition(text, c => players.Find(c).Any(p => fits(p, c)));
            }
            return null;
        }

        // ---------------------------------------------------------------- Cards

        private Condition ParseConditionOfCards(string text)
        {
            var match = CountersOnIt.Match(text);
            if (match.Success)
            {
                var what = match.Groups["what"].Value.ToLowerInvariant();
                var cards = what == "~" ? _scope.This : what == "it" ? _scope.It : _scope.That;
                var isFewer = match.Groups["fewer"].Success;
                var n = match.Groups["no"].Success ? 0 : match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) - (isFewer ? 1 : 0) : 1;
                var isMaximum = isFewer || n == 0 || match.Groups["limit"].Value.EndsWith("fewer", StringComparison.OrdinalIgnoreCase);
                if (cards == null || n < 0 || (match.Groups["n"].Success && !isFewer && !match.Groups["limit"].Success)) return null;
                var type = match.Groups["type"].Value;
                return new Condition(text, c => cards.Recall(c).Select(c.Remember).Any(s =>
                {
                    var count = type.Length == 0 ? s.Counters.Values.Sum() : s.Counters.TryGetValue(type, out var some) ? some : 0;
                    return isMaximum ? count <= n : count >= n;
                }));
            }
            match = Regex.Match(text, "^no (?<what>.+) are on the battlefield$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                return filter == null ? null : new Condition(text, c => !c.State.Battlefield.Any(o => filter.Matches(o, c)));
            }
            match = Regex.Match(text, @"^creatures you control have total toughness (?<n>\d+) or greater$", Options);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                return new Condition(text, c => c.Controller.Battlefield.Where(o => o.IsCreature).Sum(o => o.Toughness) >= n);
            }
            match = Regex.Match(text, "^(?:there are (?:(?<n>[a-z]+) or more )?cards exiled with (?:~|it)|(?<n>[a-z]+) or more cards have been exiled with ~|a card is exiled with (?:~|it))$", Options);
            if (match.Success)
            {
                var n = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 1;
                return n < 1 ? null : new Condition(text, c => FindExiledWith(c).Count(o => o.Zone == ZoneType.Exile) >= n);
            }
            if (Regex.IsMatch(text, "^(?:it's|~ is) on the battlefield$", Options) && (text[0] == '~' || _scope.It?.Text == CardSet.Source.Text)) return new Condition(text, c => c.IsSourceStillThere && c.Source.Zone == ZoneType.Battlefield);
            return null;
        }
    }
}

#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Searches of zones that belong to somebody else: all cards with one name in a graveyard, a hand and a library, and any cards of a library.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] ExtractionRewords = new[]
        {
            (@"\bcard in a graveyard other than a basic land card\b", "card other than a basic land card in a graveyard"),
            (@"\b(all cards) (from target player's graveyard) other than basic land cards\b", "$1 other than basic land cards $2"),
            (@"^(Destroy all creatures), then search ", "$1. Search "),
            (@"\b(Search target opponent's library for [^.]+? card)\. Put (that card onto the battlefield under your control\.)", "$1 and put $2"),
            (@"\bUntil the beginning of your next upkeep, you may (play|cast) ", "Until your next turn, you may $1 "),
            (@"\b([Ss]earch that player's library for a card with the same name) and put it onto the battlefield under your control\.", "$1 as that permanent and put it onto the battlefield under your control."),
            (@"\bcard with (flashback) or (disturb)\b", "card with $1/$2"),
            (@"\bthe total number of ([a-z ]*?cards you own in exile and in your graveyard)\b(?! that)", "the number of $1"),
            // Whoever does not search has nothing to shuffle for, and all others shuffle at the same time.
            (@"\b(may search their library for [^.]+?),? and put (it|them|that card|those cards) (onto the battlefield(?: tapped)?|into their hand)\. Then each player who searched their library this way shuffles\.", "$1, put $2 $3, then shuffle.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Cards

        private static readonly Regex NoBasicLands = new Regex("^(?<noun>.*?cards?) other than (?:a )?basic land cards?$", Options);
        private static readonly Regex WithAbilityOfCards = new Regex("^(?<noun>.*?cards?) with (?<one>flashback|disturb|foretell|cycling|warp)(?: abilities|/(?<two>flashback|disturb|foretell|cycling))?$", Options);

        private static bool AddExtractionQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = NoBasicLands.Match(text);
            if (match.Success) conditions.Add((card, _) => !(card.Effective.HasType("Basic") && card.Effective.HasType("Land")));
            else
            {
                match = WithAbilityOfCards.Match(text);
                if (!match.Success) return false;
                var (one, two) = (match.Groups["one"].Value.ToLowerInvariant(), match.Groups["two"].Value.ToLowerInvariant());
                conditions.Add((card, _) => HasAbilityOfCards(card, one) || HasAbilityOfCards(card, two));
            }
            text = match.Groups["noun"].Value;
            return true;
        }

        private static readonly Regex InExile = new Regex("^(?<noun>.*?cards?(?: with [a-z]+)?)(?: (?<own>you (?:don't )?own|they own|that player owns))? (?:in|from) exile$", Options);
        private static readonly Regex ExiledOne = new Regex("^exiled (?<noun>.*?cards?(?: with [a-z]+)?)(?: (?<own>you own))?$", Options);
        private static readonly Regex HasAdventure = new Regex("^(?<noun>.*?cards?(?: you (?:don't )?own)?(?: (?:in|from) exile)?) that ha(?:s|ve) an Adventure$", Options);

        /// <summary>"A creature card you own in exile": exile is one zone for all, so only the owner tells the cards apart. What lies face down there is no card of any kind (406.3).</summary>
        private bool AddExileZone(ref string text, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = HasAdventure.Match(text);
            if (match.Success)
            {
                conditions.Add((card, _) => card.Definition.Layout == "adventure");
                text = match.Groups["noun"].Value;
                return true;
            }
            match = InExile.Match(text);
            if (!match.Success) match = ExiledOne.Match(text);
            if (!match.Success || noun.HasZone) return false;
            var own = match.Groups["own"].Value.ToLowerInvariant();
            var who = own.StartsWith("t", StringComparison.Ordinal) ? _scope.ThatPlayer : null;
            if (who == null && own.StartsWith("t", StringComparison.Ordinal)) return false;
            (noun.HasZone, noun.Zone) = (true, ZoneType.Exile);
            conditions.Add((card, c) => !card.IsHidden && (own.Length == 0 || (who != null ? who.Find(c).Any(p => p.PlayerId == card.OwnerId) : (card.OwnerId == c.ControllerId) == (own == "you own"))));
            text = match.Groups["noun"].Value;
            return true;
        }

        /// <summary>Keywords that say what can be done with a card that is not on the battlefield, so they are no keywords of a permanent.</summary>
        private static bool HasAbilityOfCards(CardInstance card, string name)
        {
            var behavior = card.Face.Behavior;
            switch (name)
            {
                case "flashback": return behavior.CastingOptions.Any(o => o.Name == Keyword.Flashback);
                case "warp": return behavior.CastingOptions.Any(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                case "disturb": return behavior.BackOption?.Name == "Disturb";
                case "foretell": return behavior.ForetellCost != null;
                case "cycling": return card.Effective.Activated.Any(a => a.IsCycling);
                default: return false;
            }
        }

        // ---------------------------------------------------------------- All cards with one name

        /// <summary>One sentence about three zones, and what comes after it.</summary>
        private const string ThreeZones = "(?:(?<if>(?:then )?if [^,]+), |(?<each>for each card exiled this way), |then )?search (?:(?<who>[^.,]+?)'s (?<zones>graveyard, hand, and library|library)|the (?<zones>graveyard, hand, and library) of (?<who>that spell's controller)) for " +
            "(?:(?<all>all)|any number of|up to (?<n>[a-z]+)) cards with (?:(?<chosen>that name|the chosen name)|the same name as (?:that (?:card|spell|creature|permanent|artifact|enchantment|land)|the (?:exiled|chosen) card))" +
            @"(?: and exile them|, exile those cards)(?:(?:\. Then|, then) that player shuffles|\. That player shuffles, then (?:(?<draws>draws a card)|creates an? (?<token>[^.]+? token)) for each card exiled from their hand this way)\.(?<rest>.*)";

        private Effect ParseExtraction(Match m)
        {
            var condition = m.Groups["if"].Success ? ParseCondition(Regex.Replace(m.Groups["if"].Value, "^(?:then )?if ", "", Options)) : null;
            if (m.Groups["if"].Success && condition == null) return null;
            // Read before the player, because "that card" is the one that was mentioned until now.
            var that = _scope.That ?? _scope.It;
            Func<EffectContext, IReadOnlyList<string>> names;
            if (m.Groups["each"].Success)
            {
                // Without any exiled card nobody searches (ruling for Reap Intellect, 2013-04-15).
                names = c => c.MovedCards.Any(o => o.To == ZoneType.Exile) ? c.MovedCards.Where(o => o.To == ZoneType.Exile).SelectMany(o => o.Card.Names).Distinct().ToList() : null;
            }
            else if (m.Groups["chosen"].Success && _scope.ChoosesName) names = c => new[] { c.ChosenType };
            else if (that != null) names = c => that.Recall(c).SelectMany(o => c.Remember(o).Names).Distinct().ToList();
            else return null;

            var most = m.Groups["n"].Success ? WordIn(m, "n") : int.MaxValue;
            var (isAll, onlyLibrary) = (m.Groups["all"].Success, m.Groups["zones"].Value.Equals("library", StringComparison.OrdinalIgnoreCase));
            if (most < 1 || !(ParsePlayers(m.Groups["who"].Value) is PlayerSet who)) return null;
            _scope.ThatPlayer = who;
            Effect effect = new Script(c => who.Find(c).FirstOrDefault() is PlayerState player ? Extractions.ExileNamed(c, player, names(c), most, isAll, onlyLibrary) : Enumerable.Empty<ChoiceRequest>());
            if (m.Groups["draws"].Success || m.Groups["token"].Success)
            {
                var then = WithX(new Amount("the number of cards exiled from their hand this way", c => c.Recalled(Extractions.FromHand).Count), () =>
                    ParseSentence(m.Groups["draws"].Success ? "that player draws X cards" : $"that player creates X {m.Groups["token"].Value}s"));
                if (then == null) return null;
                effect = new Sequence(effect, then);
            }
            _scope.Mention(CardSet.Selected);
            return Then(m, condition == null ? effect : new Conditional(condition, effect));
        }

        // ---------------------------------------------------------------- Any cards of a library

        private const string OutOfLibrary = "(?:(?<if>(?:then )?if [^,]+), )?search (?<who>[^.,]+?)'s library for (?<upto>up to )?(?<n>an?|[a-z]+|X) (?<what>(?:[^.,]+? )?cards?(?: with [a-z]+)?)(?:, where X is (?<x>[^,.]+),)?" +
            "(?:,? and |, )(?:(?<exile>exile (?:it|them))|put (?:it|them|that card|those cards) into (?:their|that player's) graveyard)(?<gain>\\. You gain life equal to its mana value)?(?:\\. Then|, then) (?:that|the) player shuffles";

        private Effect ParseOutOfLibrary(Match m)
        {
            var condition = m.Groups["if"].Success ? ParseCondition(Regex.Replace(m.Groups["if"].Value, "^(?:then )?if ", "", Options)) : null;
            if (m.Groups["if"].Success && condition == null) return null;
            var (many, what) = (m.Groups["n"].Value, m.Groups["what"].Value);
            var isX = many.Equals("X", StringComparison.OrdinalIgnoreCase);
            var count = !isX ? ParseWord(many.ToLowerInvariant()) : m.Groups["x"].Success ? ParseExpression(m.Groups["x"].Value) : _scope.X ?? Amount.X;
            if (count == null || (!isX && ParseWord(many.ToLowerInvariant()) < 1)) return null;
            var isAny = Regex.IsMatch(what, "^cards?$", Options);
            var noun = isAny ? null : ParseNoun(what);
            if (!isAny && (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit)) return null;
            if (!(ParsePlayers(m.Groups["who"].Value) is PlayerSet who)) return null;

            var (isUpTo, to) = (m.Groups["upto"].Success, m.Groups["exile"].Success ? ZoneType.Exile : ZoneType.Graveyard);
            var gain = !m.Groups["gain"].Success ? null : new GainLife(PlayerSet.You, Amount.ManaValueOf(CardSet.Selected));
            _scope.ThatPlayer = who;
            _scope.Mention(CardSet.Selected);
            Effect effect = new Script(c =>
            {
                if (!(who.Find(c).FirstOrDefault() is PlayerState player)) return Enumerable.Empty<ChoiceRequest>();
                var most = Math.Max(0, count.Evaluate(c));
                return Extractions.TakeOut(c, player, $"{(most == 1 ? "a" : isUpTo ? $"up to {most}" : most.ToString())} {(isAny ? most == 1 ? "card" : "cards" : what)}", noun?.Filter, most, isUpTo, to, gain);
            });
            if (condition != null) effect = new Conditional(condition, effect);
            return m.Groups["rest"].Success ? Then(m, effect) : effect;
        }

        // ---------------------------------------------------------------- Tables

        private static readonly Rule[] ExtractionPassages =
        {
            new Rule(ThreeZones, (p, m) => p.ParseExtraction(m)),
            new Rule(OutOfLibrary + @"\.(?<rest>.*)", (p, m) => p.ParseOutOfLibrary(m)),
            new Rule(@"If evidence was collected, exile a card from an opponent's graveyard\. (?<then>Then search its owner's .+)", (p, m) =>
            {
                var condition = p.ParseCondition("evidence was collected");
                p._scope.Mention(CardSet.Selected);
                var then = condition == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Conditional(condition, new Sequence(new Script(ExileFromSomeGraveyard), then));
            }),
            new Rule(@"Target opponent puts the cards from their hand on top of their library\. Search that player's library for that many cards\. (?:The|That) player puts those cards into their hand, then shuffles\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Opponent);
                return new Script(c => who.Find(c).SelectMany(o => Extractions.ExchangeHand(c, o)));
            }),
            new Rule(@"Search (?<who>target opponent)'s library for (?<what>an? [^.]+? card)\. You may cast that card without paying its mana cost\. Then that player shuffles\.", (p, m) =>
            {
                var noun = p.ParseNoun(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                if (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit) return null;
                var who = p.AddPlayerTarget(TargetSpec.Opponent);
                return new Script(c => who.Find(c).SelectMany(o => Extractions.CastFromLibrary(c, o, m.Groups["what"].Value, noun.Filter)));
            }),
            // A card is chosen and stays in the hand, until the search finds it there with all others of that name.
            new Rule(@"(?<who>Target player|Target opponent|That player) reveals their hand(?:\.|, then) you choose (?<n>an?|up to X) (?<what>[^.]*?cards?) from it(?<exile> and exile them)?\. (?<then>(?:For each card exiled this way, )?Search that player's .+)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var noun = who == null ? null : p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.ThatPlayer = who;
                var (isUpToX, exiles) = (m.Groups["n"].Value.StartsWith("up", StringComparison.OrdinalIgnoreCase), m.Groups["exile"].Success);
                if (isUpToX) p._scope.UsesX = true;
                var most = !isUpToX ? 1 : p._scope.X ?? Amount.X;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new ShowHand(who), new Script(c => Extractions.ChooseInHand(c, who, noun.Filter, most.Evaluate(c), isUpToX, exiles)), then);
            }),
            new Rule(@"Search that player's library for a card with the same name as that permanent and put it onto the battlefield under your control\. Then that player shuffles\.", (p, m) =>
            {
                var that = p._scope.That ?? p._scope.It;
                if (that == null || !(p.ParsePlayers("that player") is PlayerSet who)) return null;
                var filter = new CardFilter("card with the same name") { Where = (card, c) => that.Recall(c).Any(o => card.HasNameOf(c.Remember(o).Names)) };
                return new SearchLibrary(filter, ZoneType.Battlefield) { Who = who, IsByYou = true };
            }),
        };

        /// <summary>"Exile a card from an opponent's graveyard", which is no target and can be any card.</summary>
        private static IEnumerable<ChoiceRequest> ExileFromSomeGraveyard(EffectContext c)
        {
            c.Selected.Clear();
            var cards = PlayerSet.Opponents.Find(c).SelectMany(p => p.Graveyard).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you exile from an opponent's graveyard?", cards, "Exile {0}");
            yield return ask;
            c.Selected.Add(ask.CardId.Value);
            c.Game.MoveCard(ask.CardId.Value, ZoneType.Exile);
        }

        private static readonly Rule[] ExtractionSentences =
        {
            // The name is chosen as this resolves, so nobody can respond to it (201.4).
            new Rule("choose an? (?<kind>(?:nonland|nonartifact, nonland|land|creature|artifact|enchantment|planeswalker) )?card name(?<no> other than a basic land card name)?", (p, m) =>
            {
                p._scope.ChoosesName = true;
                var kind = m.Groups["no"].Success ? ChooseCardName.NoBasicLand : m.Groups["kind"].Value.Trim().ToLowerInvariant();
                return new Script(c => Extractions.ChooseName(c, kind));
            }),
            new Rule(@"~ deals (?<n>\d+) damage to that player for each card with the chosen name revealed this way", (p, m) => !p._scope.ChoosesName || !(p._scope.ThatPlayer is PlayerSet who) ? null
                : new DealDamage(new Amount(m.Value, c => int.Parse(m.Groups["n"].Value) * who.Find(c).Sum(o => o.Hand.Count(card => card.IsNamed(c.ChosenType)))), null, who)),
            new Rule(OutOfLibrary, (p, m) => p.ParseOutOfLibrary(m)),
            new Rule("put (?<cards>it|that card|them|those cards) into (?:its owner's graveyard|their owners?' graveyards?)", (p, m) => p.On(m, cards => new MoveToZone(cards, ZoneType.Graveyard))),
            new Rule("(?<who>target player) exiles (?<cards>all [a-z ]*?cards(?: with [a-z]+)?) from their graveyard", (p, m) => p.ParseSentence($"exile {m.Groups["cards"].Value} from {m.Groups["who"].Value}'s graveyard")),
            new Rule("each player may search their library for up to X (?<what>[a-z ]+?) cards, (?:reveal (?:them|those cards), )?put (?:them|those cards) (?:onto the battlefield(?<tapped> tapped)?|into their (?<hand>hand)), then shuffle", (p, m) =>
            {
                if (!(p.ParseNoun(m.Groups["what"].Value + " card") is Noun noun) || !noun.IsCard || noun.HasZone || noun.HasOpenLimit) return null;
                p._scope.UsesX = true;
                var search = new SearchForAmount(noun.Filter, p._scope.X ?? Amount.X, m.Groups["hand"].Success ? ZoneType.Hand : ZoneType.Battlefield, m.Groups["tapped"].Success) { Who = PlayerSet.Deciding };
                return new OptionalMay($"Search your library for {m.Groups["what"].Value} cards?", search) { Who = PlayerSet.Everyone };
            }),
            new Rule("for as long as you control ~, you may play one of the exiled cards, and you may spend mana as though it were mana of any color to cast it", (p, m) => p._isSpell ? null
                : new AllowPlaying(new CardSet("the cards exiled this way", FindExiledNow), Duration.Permanent) { Most = 1, AsLongAs = StillYours, Spends = ManaUse.AnyColor }),
        };

        /// <summary>The cards that this spell or ability has exiled until now and that are still there.</summary>
        private static IEnumerable<CardInstance> FindExiledNow(EffectContext c) => c.MovedCards.Where(m => m.To == ZoneType.Exile).Select(m => (Card: c.State.GetCard(m.Card.CardId), m.Card.ZoneChangeCount))
            .Where(o => o.Card.Zone == ZoneType.Exile && o.Card.ZoneChangeCount == o.ZoneChangeCount + 1).Select(o => o.Card).Distinct().ToList();

        private static readonly Reading<Condition>[] ExtractionConditions =
        {
            new Reading<Condition>("the exiled card is an? (?<what>[^,]+? card)", (p, m) => !((p._scope.That ?? p._scope.It) is CardSet that) || !(p.ParseNoun(m.Groups["what"].Value) is Noun noun) || !noun.IsCard || noun.HasZone ? null
                // The card in exile counts, and not what the permanent was (ruling for Deicide, 2014-04-26).
                : new Condition(m.Value, c => that.Recall(c).Any(o => o.Zone == ZoneType.Exile && noun.Filter.Matches(o, c)))),
            new Reading<Condition>("you haven't played (?:it|that card)", (p, m) => !((p._scope.That ?? p._scope.It) is CardSet that) ? null : new Condition(m.Value, c => that.Find(c).Any(o => o.Zone == ZoneType.Exile))),
        };
    }
}

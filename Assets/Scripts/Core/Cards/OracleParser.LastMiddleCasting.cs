using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Casting cards from unusual places, and what follows from that. Like OracleParser.LastMiddleWords.cs only for lines that nothing else explains.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Whole lines

        private static readonly Reading<object>[] LastMiddleCastingLines =
        {
            new Reading<object>(@"The top card of your library has plot\. The plot cost is equal to its mana cost\.", (p, m) =>
            {
                p._behavior.Statics.Add(new StaticAbility(m.Value)
                {
                    GivesElsewhere = new GivenAbilities(new CardFilter("the top card of your library") { Where = (card, c) => c.State.GetPlayer(card.OwnerId).Library.FirstOrDefault() == card }, ZoneType.Library, false, new CardBehavior())
                    {
                        Of = card => GetManaCost(card) is ManaCost cost ? GetGivenKeyword("Plot " + cost.Text, card.Face.HasType("Instant") || card.Face.HasType("Sorcery")) : null
                    }
                });
                return true;
            }),
            new Reading<object>(@"You may plot (?<what>[a-z ]+? cards) from the top of your library\.", (p, m) =>
            {
                if (p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card")) is not CardFilter cards) return null;
                p.Always(m.Value, new RuleChange(RuleType.PlotsFromLibrary) { Player = Side.You, Cards = cards });
                return true;
            }),
        };

        /// <summary>What it costs to do something for "its mana cost" with a card that is not a spell. {X} is 0, and a split card has both halves (709.4b). Null for a card without a mana cost.</summary>
        private static ManaCost GetManaCost(CardInstance card)
        {
            var costs = (card.Definition.Layout == "split" ? new[] { card.GetFace(0), card.GetFace(1) } : new[] { card.Face }).Select(f => f.ManaCost).Where(c => c != null).ToList();
            if (costs.Count == 0) return null;
            var text = string.Concat(costs.Select(c => c.Text)).Replace("{X}", "");
            return ManaCost.Parse(text.Length == 0 ? "{0}" : text);
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] LastMiddleCastingRules =
        {
            new StaticRule(@"during each player's turn, that player may play a land or cast a spell from among cards exiled with ~(?<any>, and they may spend mana as though it were mana of any (?:color|type) to cast that spell)?\. When they do, (?<then>[^.""]+)", (p, m) =>
            {
                var text = $"When they do, {m.Groups["then"].Value}.";
                p._scope.ThatPlayer = PlayerSet.TriggerPlayer;
                var then = p.ParseSentence(Regex.Replace(m.Groups["then"].Value, @"\btheir\b", "that player's", Options));
                return then == null ? null : Only(m, new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.Any, Zone = ZoneType.Exile, OfAnyOwner = true, OnlyExiledWithIt = true, ForLands = true, ForSpells = true, IsOncePerTurn = true, OnlyInOwnTurn = true, Spends = FindManaUse(m.Groups["any"].Value),
                    WhenPlayed = new TriggeredAbility(text, new TriggerCondition(TriggerType.EndStep), new Mode(text, then))
                });
            }),
            new StaticRule(@"once each turn, you may cast (?<what>an? [^""]*?\bspell\b[^""]*?) from among cards exiled with ~ this turn(?<free> without paying its mana cost)?", (p, m) =>
                p.ParseSpells(m.Groups["what"].Value)?.Filter is not CardFilter spells ? null : Only(m, new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.You, Zone = ZoneType.Exile, OfAnyOwner = true, OnlyExiledWithIt = true, ForSpells = true, IsOncePerTurn = true, IsFree = m.Groups["free"].Success,
                    Cards = new CardFilter(spells.Text) { Where = (card, c) => spells.Matches(card, c) && c.State.History.Any(e => e.Type == TriggerType.PutIntoExile && e.Card == card) }
                })),
        };

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] LastMiddleCastingSentences =
        {
            // "That card" is a spell by then, or gone. What it was as it was cast counts.
            new Rule("when you cast (?:it|that card) this turn, (?<then>.+)", (p, m) =>
            {
                if (p._scope.Permission == null || !(p._scope.It is CardSet cards)) return null;
                var outer = p._scope;
                p._scope = new Scope { X = outer.X };
                p._scope.Mention(new CardSet("that card", c => c.Trigger?.Card == null ? Array.Empty<CardInstance>() : new[] { c.Trigger.Card }));
                var then = p.ParseSentence(m.Groups["then"].Value);
                var isUsable = then != null && p._scope.Targets.Count == 0 && !p._scope.UsesX;
                p._scope = outer;
                return !isUsable ? null : new Script(c => LastMiddleCasting.WhenCast(c, cards, Wording.Capitalize(m.Value) + ".", then));
            }),
            new Rule("you may play lands from among (?:those cards|them) for as long as they remain exiled", (p, m) =>
                p.OtherCards() is CardSet cards ? p._scope.Permission = new AllowPlaying(cards, Duration.Permanent) { OnlyLands = true } : null),
            // The card itself was exiled to pay for this.
            new Rule("you may cast ~ for as long as it remains exiled", (p, m) => p._scope.Permission = new AllowPlaying(LastMiddleCasting.ExiledSelf, Duration.Permanent) { OnlySpells = true }),
            new Rule(@"(?<cards>target [^"".]+?) gains ""(?<text>[^""]+)"" until ~ is cast from exile", (p, m) =>
                p.On(m, cards => ParseQuoted(m.Groups["text"].Value) is CardBehavior abilities ? new Act(c => LastMiddleCasting.GainUntilCast(c, cards, new Modification { Abilities = abilities })) : null)),
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LastMiddleCastingPassages =
        {
            new Rule(@"(?<may>You may cast an? [^."",]*?spell from your graveyard this turn)\. If you do, it enters with an? (?<counter>[a-z]+) counter on it(?: and is an? (?<type>[A-Z][a-z]+) in addition to its other types)?\.", (p, m) =>
            {
                var type = m.Groups["type"].Success ? ParseType(m.Groups["type"].Value) : null;
                if (m.Groups["type"].Success && type == null || !(p.ParseSentence(m.Groups["may"].Value) is ChangeRules may)) return null;
                foreach (var ability in may.Abilities)
                {
                    if (ability.Rule?.Type != RuleType.PlayFromZone) return null;
                    ability.Rule.Gift = new ManaGift { Counter = m.Groups["counter"].Value.ToLowerInvariant(), Change = type == null ? null : new Modification { AddTypes = new[] { type } }, AlsoChangesSpell = type != null };
                }
                return may;
            }),
            // For "Whenever you cast an instant or sorcery spell".
            new Rule(@"You may cast up to one target card of the other type from your graveyard\. If a spell cast from your graveyard this way would be put into your graveyard, exile it instead\.", (p, m) =>
            {
                if (!p._scope.IsAboutCastSpell) return null;
                p._scope.Targets.Add(Optional(new TargetSpec("up to one target card of the other type from your graveyard", new CardFilter("card of the other type")
                {
                    Side = Side.You, Where = (card, c) => c.Trigger?.Snapshot is CardSnapshot spell && (spell.Looks.HasType("Instant") ? card.Effective.HasType("Sorcery") : card.Effective.HasType("Instant"))
                }, ZoneType.Graveyard)));
                return new CastNow(CardSet.Target(p._scope.Targets.Count - 1)) { IsFree = false, ExilesAfterwards = true };
            }),
            new Rule(@"(?<first>Exile target [^.""]+? card from your graveyard\. .+?\.) Whenever (?<when>[^.,""]+ this turn), copy the exiled card\. You may cast the copy without paying its mana cost\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                if (first == null || p._scope.Targets.Count != 1) return null;
                var text = m.Value.Substring(m.Groups["first"].Length + 1);
                return p.ParseWheneverThisTurn(m.Groups["when"].Value + ", draw a card", text) is SetUpTrigger later ? new Sequence(first, new Script(c => LastMiddleCasting.CastCopiesLater(c, CardSet.Target(0), later))) : null;
            }),
            new Rule(@"Each player exiles the top card of their library\. Until end of turn, you may play the card you own exiled this way and each other card exiled this way with lesser mana value than it without paying their mana costs\.", (p, m) =>
                new Sequence(new ExileTop(PlayerSet.Everyone, 1), new AllowPlaying(new CardSet("your card and those with lesser mana value", LastMiddleCasting.FindWon), Duration.EndOfTurn) { IsFree = true })),
        };
    }
}

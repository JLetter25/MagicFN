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
    // What the cards in OracleParser.SeldomOwn.cs do, in one sentence or in several.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] OwnSentences =
        {
            new Rule("exile all but the bottom card of each opponent's library", (p, m) => new Act(c =>
                c.Game.MoveCards(PlayerSet.Opponents.Find(c).SelectMany(o => o.Library.Take(o.Library.Count - 1)).Select(o => o.InstanceId).ToList(), ZoneType.Exile))),
            new Rule("target spell or permanent becomes (?<color>white|blue|black|red|green) until end of turn", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target spell or permanent", new CardFilter("permanent")) { AlsoSpells = new CardFilter("spell") });
                var color = ParseColor(m.Groups["color"].Value).Value;
                return new Act(c => SeldomOwn.Recolor(c, CardSet.Target(), color));
            }),
            new Rule(@"(?<what>~ deals \d+ damage to any target) of an opponent's choice", (p, m) =>
            {
                var count = p._scope.Targets.Count;
                var effect = p.ParseSentence(m.Groups["what"].Value);
                if (effect == null || p._scope.Targets.Count != count + 1) return null;
                p._scope.Targets[count].ChosenBy = OpponentsChoose;
                return effect;
            }),
            new Rule("destroy target (?<what>nonland permanent) of that player's choice that one of your opponents controls", (p, m) =>
            {
                if (!(p._scope.ThatPlayer is PlayerSet that) || !(p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter)) return null;
                filter.Side = Side.Opponent;
                p._scope.Targets.Add(new TargetSpec("target nonland permanent that one of your opponents controls", filter)
                {
                    // Somebody else chooses when that player has just left the game.
                    ChosenBy = (c, before) => that.Find(c).Select(o => o.PlayerId).Any() ? that.Find(c).Select(o => o.PlayerId) : OpponentsChoose(c, before)
                });
                return new DestroyPermanent(CardSet.Target(p._scope.Targets.Count - 1));
            }),
            new Rule("(?<first>.+) and gain half X life, rounded down", (p, m) =>
            {
                var first = p._scope.X == null ? null : p.ParseSentence(m.Groups["first"].Value);
                var x = p._scope.X;
                return first == null ? null : new Sequence(first, new GainLife(PlayerSet.You, new Amount("half X", c => Math.Max(0, x.Evaluate(c)) / 2)));
            }),
            new Rule(@"when you next cast a spell with \{X\} in its mana cost or activate an ability with \{X\} in its activation cost this turn, copy that spell or ability and you may choose new targets for the copy", (p, m) =>
                CopyNextOfBoth(1, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("a spell with {X} in its mana cost") { Where = (card, _) => card.Face.ManaCost?.XCount > 0 }) { Player = Side.You },
                    new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, _) => e.Item?.Ability is ActivatedAbility used && used.Cost.Mana?.XCount > 0 })),
            new Rule(@"when you next cast an instant spell, cast a sorcery spell, or activate a loyalty ability this turn, copy that spell or ability twice and you may choose new targets for the copies", (p, m) =>
                CopyNextOfBoth(2, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("an instant or sorcery spell") { AnyOf = new[] { "Instant", "Sorcery" } }) { Player = Side.You },
                    new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, _) => IsLoyaltyAbility(e) })),
            new Rule("when you next cast an instant or sorcery spell from your hand this turn, it gains rebound", (p, m) =>
                new SetUpTrigger("That spell gains rebound.", new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("an instant or sorcery spell") { AnyOf = new[] { "Instant", "Sorcery" } })
                {
                    Player = Side.You, Fits = (e, _) => e.Item?.CastFrom == ZoneType.Hand
                }, new Act(GiveRebound)) { IsOnlyThisTurn = true }),
            new Rule("you choose which creatures block this turn and how those creatures block", (p, m) => new Act(c => c.State.BlocksChosenBy = c.ControllerId))
        };

        /// <summary>For the spell that caused the trigger.</summary>
        private static void GiveRebound(EffectContext c)
        {
            if (!(c.Trigger?.Card is CardInstance spell) || spell.Zone != ZoneType.Stack) return;
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{spell.Name} has rebound.") { Rule = new RuleChange(RuleType.SpellsHaveKeyword) { Player = Side.You, Cards = Fixed(new[] { spell }, "that spell"), Keyword = Keyword.Rebound } }, Duration.EndOfTurn);
        }

        private static bool IsLoyaltyAbility(TriggerEvent e) => e.Item?.Ability is ActivatedAbility used && used.IsLoyalty;

        /// <summary>One ability that waits for either of two events and copies what is on the stack.</summary>
        private static Effect CopyNextOfBoth(int times, TriggerCondition when, params TriggerCondition[] orWhen) => new SetUpTrigger(times == 1 ? "Copy that spell or ability." : "Copy that spell or ability twice.", when,
            new CopyOnStack(c => c.Trigger?.Item, times) { MayChooseTargets = true }) { IsOnlyThisTurn = true, OrWhen = orWhen, KeepsNewEvent = true };

        private static IEnumerable<int> OpponentsChoose(EffectContext c, IReadOnlyList<GameTarget> before) => PlayerSet.Opponents.Find(c).Select(o => o.PlayerId);

        private static readonly Rule[] OwnPassages =
        {
            new Rule(@"(?<search>Search your library for [^.]+, reveal it, put it into your hand, then shuffle\.) If (?<if>[^.,]+) and the revealed card is the chosen type, put that card onto the battlefield instead of putting it into your hand\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                if (condition == null || !(p.ParseEffect(m.Groups["search"].Value) is SearchLibrary search)) return null;
                search.Instead = (card, c) => c.ChosenType is string type && condition.IsMet(c) && card.Effective.HasType(type) ? ZoneType.Battlefield : (ZoneType?)null;
                return search;
            }),
            new Rule(@"Restart the game, leaving in exile all non-Aura permanent cards exiled with ~\. Then put those cards onto the battlefield under your control\.", (p, m) => p._isSpell ? null :
                new Act(c => c.Game.RestartGame(c.ControllerId, CardSet.ExiledWithSource.Find(c).Where(o => o.GetFace(0).IsPermanent && !o.GetFace(0).HasType("Aura")).Select(o => o.InstanceId).ToList()))),
            new Rule(@"Copy the next loyalty ability you activate this turn when you activate it\. You may choose new targets for the copy\.", (p, m) =>
                CopyNextOfBoth(1, new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, _) => IsLoyaltyAbility(e) })),
            new Rule(@"Shuffle it into your library from your graveyard\. If you've cycled a card named ~ (?<n>[a-z]+) or more times this game, put it onto the battlefield from your graveyard instead\.", (p, m) =>
            {
                var (name, times) = (p._name, WordIn(m, "n"));
                return new Script(c => SeldomOwn.ShuffleOrPut(c, c.Controller.Cycled.Count(n => n == name) >= times));
            }),
            new Rule(@"Choose target opponent\. Until end of turn, that player can't cast spells, you may look at the top card of their library any time, you may play the top card of their library, and you may spend mana as though it were mana of any color to cast spells this way\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target opponent", null) { Players = Side.Opponent });
                return new Act(c => SeldomOwn.TakeOverLibrary(c, m.Value));
            }),
            new Rule(@"Flip a coin\. If you win the flip, you gain 1 life and target opponent loses 1 life, and you decide whether to flip again\. If you lose the flip, you lose 1 life and that opponent gains 1 life, and that player decides whether to flip again\. Double the life stakes with each flip\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target opponent", null) { Players = Side.Opponent });
                return new Script(SeldomOwn.FlipForLife);
            }),
            new Rule(@"(?<first>.+?\.) (?:If (?<if>[^,.]+), )?for each opponent, choose an? (?<what>[^.]+?) that player controls\. Destroy the chosen permanents\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                var filter = first == null ? null : p.ParsePermanents(m.Groups["what"].Value);
                var condition = filter == null || !m.Groups["if"].Success ? null : p.ParseCondition(m.Groups["if"].Value);
                if (filter == null || (m.Groups["if"].Success && condition == null)) return null;
                var destroy = new Script(c => SeldomOwn.DestroyOneEach(c, filter));
                return new Sequence(first, condition == null ? (Effect)destroy : new Conditional(condition, destroy));
            }),
            new Rule(@"Roll two six-sided dice\. For each result of 1, (?<one>[^.]+)\. For each other result, it gains the indicated ability until end of turn\. If you rolled doubles, it also gains (?<doubles>[a-z ]+) until end of turn\.(?<rows>(?:\n\d+ \| [a-z ]+)+)", (p, m) =>
            {
                var one = p.ParseSentence(m.Groups["one"].Value);
                var rows = Regex.Matches(m.Groups["rows"].Value, "(\\d+) \\| ([a-z ]+)").Cast<Match>().ToDictionary(r => int.Parse(r.Groups[1].Value), r => ParseKeywords(r.Groups[2].Value.Trim()));
                var doubles = ParseKeywords(m.Groups["doubles"].Value);
                if (one == null || doubles == null || rows.ContainsValue(null)) return null;
                return new Script(c => SeldomOwn.GainByDice(c, one, rows.ToDictionary(r => r.Key, r => r.Value.ToArray()), doubles.ToArray()));
            }),
            new Rule(@"Create an? (?<color>white|blue|black|red|green) Aura enchantment token named (?<name>[A-Z][A-Za-z ]+?) with enchant creature and ""(?<quote>[^""]+)"" attached to (?<host>[^."",]+)\.", (p, m) =>
            {
                var token = Tokens.Aura(m.Groups["name"].Value, ParseColor(m.Groups["color"].Value).Value, "Enchant creature\n" + m.Groups["quote"].Value);
                var host = CardCharacteristics.Of(token, 0).Behavior.UnimplementedLines.Count > 0 ? null : p.ParseCards(m.Groups["host"].Value);
                return host == null ? null : new CreateRole(token, host);
            }),
            new Rule(@"It deals damage equal to that Equipment's mana value divided as you choose among one, two, or three targets\.", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                p.AddAnyTargets(3, 1);
                var amount = EquipmentValue;
                foreach (var target in p._scope.Targets.Skip(first)) target.Number = amount;
                return p.Divide(amount, first);
            }),
            new Rule(@"(?<then>[^.""]+?) if (?<if>[^.,""]+)\. Otherwise, (?<else>[^.""]+)\.", (p, m) =>
            {
                var then = p.ParseSentence(m.Groups["then"].Value);
                var condition = then == null ? null : p.ParseCondition(m.Groups["if"].Value);
                var otherwise = condition == null ? null : p.ParseSentence(m.Groups["else"].Value);
                return otherwise == null ? null : new Conditional(condition, then, otherwise);
            }),
            new Rule(@"Tap target creature you control and target creature of an opponent's choice they control\. Those creatures fight each other\.", (p, m) =>
            {
                p._scope.Targets.Add(TargetSpec.YourCreature);
                p._scope.Targets.Add(new TargetSpec("target creature that you control", new CardFilter("creature", "Creature") { Side = Side.Opponent }) { ChosenBy = OpponentsChoose, OnlyOwnOfChooser = true });
                return new Sequence(new Act(c =>
                {
                    foreach (var card in CardSet.Target(0).Find(c).Concat(CardSet.Target(1).Find(c))) c.Game.SetTapped(card.InstanceId, true);
                }), new Fight(CardSet.Target(0), CardSet.Target(1)));
            }),
            new Rule(@"You choose target creature an opponent controls, and that opponent chooses target creature\. Flip a coin\. If you win the flip, destroy the creature you chose\. If you lose the flip, destroy the creature your opponent chose\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target creature an opponent controls", new CardFilter("creature", "Creature") { Side = Side.Opponent }));
                p._scope.Targets.Add(new TargetSpec("target creature", new CardFilter("creature", "Creature"))
                {
                    ChosenBy = (c, before) => before.Take(1).Where(t => t.CardId != null).Select(t => c.State.GetCard(t.CardId.Value).ControllerId)
                });
                return new FlipCoin(new DestroyPermanent(CardSet.Target(0)), new DestroyPermanent(CardSet.Target(1)));
            }),
            new Rule("Until end of turn, permanents your opponents control gain \"When ~ deals damage to the player who cast [^,.\"]+, sacrifice ~\\. (?<then>You lose \\d+ life\\.)\"", (p, m) =>
            {
                var text = "When this permanent deals damage to a player, sacrifice this permanent. " + m.Groups["then"].Value;
                return ParseQuoted(text) == null ? null : new Act(c =>
                {
                    // A copy that nobody has cast gives them an ability that does nothing.
                    var caster = c.State.History.LastOrDefault(e => e.Type == TriggerType.CastSpell && e.Item == c.Item)?.PlayerId;
                    var given = ParseQuoted(text);
                    given.Triggers[0].When.Fits = (e, _) => e.PlayerId == caster;
                    c.Game.AddContinuousEffect(new ContinuousEffect(c.State.Battlefield.Where(o => o.ControllerId != c.ControllerId).ToList(), new Modification { Abilities = given }, Duration.EndOfTurn, c.ControllerId));
                });
            })
        };
    }
}

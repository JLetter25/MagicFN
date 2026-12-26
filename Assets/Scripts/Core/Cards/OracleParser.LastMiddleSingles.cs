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
    // Cards with a rule that hardly any other card has. Like OracleParser.LastMiddleWords.cs only for lines that nothing else explains.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Whole lines

        private static readonly Reading<object>[] LastMiddleSingleLines =
        {
        };

        // ---------------------------------------------------------------- What is always true

        private static readonly StaticRule[] LastMiddleSingleRules =
        {
            new StaticRule(@"triggered abilities you control can't cause you to sacrifice or exile (?<what>[a-z ]+)", (p, m) => !(p.ParsePermanents(m.Groups["what"].Value) is CardFilter cards) ? null :
                new[] { "sacrifice", "exile" }.Select(what => Rules(m, new RuleChange(RuleType.CannotMakeYou) { Player = Side.You, OnlyOwnTriggers = true, Keyword = what, Cards = cards }))),
        };

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] LastMiddleSingleSentences =
        {
            new Rule(@"return all (?<what>[a-z ]*?)cards exiled with ~ except ~ to the battlefield(?<tapped> tapped)?(?<yours> under your control| under their owners' control)", (p, m) =>
            {
                var (filter, isTapped, isYours) = (p.ParsePileCards(m.Groups["what"].Value + "card"), m.Groups["tapped"].Success, m.Groups["yours"].Value.EndsWith("your control", StringComparison.OrdinalIgnoreCase));
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                return new Script(c => SeldomPlays.ReturnExiled(c, filter, isAll: true, isYours, isTapped, notThis: true));
            }),
            new Rule(@"add (?<n>#) mana in any combination of its colors", (p, m) => p.IsYou && p.ParseCards("it") is CardSet cards ? p.With(m, n => new AddMana(n) { ColorsOf = cards }) : null),
            new Rule(@"~ deals damage equal to (?<what>[^.]+) to a creature or player", (p, m) => p.WithExpression(m, n => new Script(c => LastMiddleSingles.HurtSomebody(c, n)))),
            new Rule(@"you may activate ~'s loyalty ability (?<n>#) more times? this turn", (p, m) => p.With(m, n => new Act(c => LastMiddleSingles.UseAgain(c, m.Value, n.Evaluate(c))))),
            // Only what the rule for Hofri Ghostforge below makes of "the exiled card".
            new Rule(@"return the card exiled to create it to its owner's graveyard", (p, m) =>
            {
                p._behavior.IsAboutExiledCard = true;
                return new Act(c => c.Game.MoveCards(LastMiddleSingles.FindExiledForToken(c).Select(o => o.InstanceId).ToList(), ZoneType.Graveyard));
            }),
            new Rule(@"(?:then )?exile all other tokens created with ~", (p, m) => !(p.ParseCards("it") is CardSet token) ? null :
                new ExilePermanent(new CardSet("the other tokens created with it", c => CreatedWithSource.Find(c).Except(token.Find(c))))),
        };

        /// <summary>The tokens that this permanent has created, whoever controls them now. Another one with the same name does not count (607.2c).</summary>
        private static CardSet CreatedWithSource => new CardSet("tokens created with it", c => c.State.Battlefield
            .Where(o => o.IsToken && o.CreatedBy is (int CardId, int ZoneChanges) by && by.CardId == c.Source.InstanceId && by.ZoneChanges == c.Remember(c.Source).ZoneChangeCount));

        // ---------------------------------------------------------------- Modes that are chosen later

        private static readonly Regex PaidOften = new Regex(
            @"^you may (?<cost>pay [^.\n]+?) up to (?<n>[a-z]+) times\. (?<when>When you (?:pay this cost one or more times|do), choose up to that many —)(?<modes>\s*\n.+)$", Options | RegexOptions.Singleline);

        /// <summary>"You may pay {G} up to three times. When you pay this cost one or more times, choose up to that many."</summary>
        private Effect ParsePaidOften(string text)
        {
            var match = PaidOften.Match(text);
            if (!match.Success) return null;
            var (cost, most) = (ParseCost(match.Groups["cost"].Value), ParseWord(match.Groups["n"].Value.ToLowerInvariant()));
            if (cost == null || cost.HasX || most < 1) return null;
            return !(ParseModesOfAnother("Choose any number —" + match.Groups["modes"].Value, false, out _) is Mode[] modes) ? null :
                new Script(c => LastMiddleSingles.PayOften(c, cost, most, match.Groups["when"].Value + match.Groups["modes"].Value, modes));
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LastMiddleSinglePassages =
        {
            // The name is chosen as this resolves, so nobody can respond to it.
            new Rule(@"Choose an? (?<kind>nonland |land |creature |artifact )?card name\. Search (?<who>target (?:opponent|player))'s graveyard, hand, and library for (?:up to (?<n>[a-z]+)|any number of) cards with that name and exile them\. Then that player shuffles\.", (p, m) =>
            {
                var most = m.Groups["n"].Success ? WordIn(m, "n") : int.MaxValue;
                return !(p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who) ? null : new Script(c => LastMiddleSingles.ExileNamed(c, who, m.Groups["kind"].Value.Trim().ToLowerInvariant(), most));
            }),
            new Rule(@"Choose an opponent at random(?<fresh> that ~ didn't attack during your last combat)?\. (?<then>.+?) If you can't choose an opponent this way, (?<else>[^.]+)\.", (p, m) =>
            {
                var before = p._scope.ThatPlayer;
                p._scope.ThatPlayer = ChooseOpponent.Chosen;
                var then = p.ParseEffect(m.Groups["then"].Value);
                p._scope.ThatPlayer = before;
                var otherwise = then == null ? null : p.ParseSentence(Wording.Capitalize(m.Groups["else"].Value));
                // Attacks on planeswalkers do not count, and neither do those of the same card when it was another object.
                var who = !m.Groups["fresh"].Success ? PlayerSet.Opponents : new PlayerSet("each opponent that it didn't attack", c => PlayerSet.Opponents.Find(c).Where(o => !c.Controller.AttacksInLastCombat.Contains((c.Source.InstanceId, c.Remember(c.Source).ZoneChangeCount, o.PlayerId))));
                return otherwise == null ? null : new Sequence(new ChooseOpponent(who, true), new Conditional(new Condition("an opponent was chosen", c => c.ChosenPlayerId != null), then, otherwise));
            }),
            new Rule(@"(?<start>exile it\. If you do, create a token that's a copy of [^""]+ it has ""When (?:this token|~) leaves the battlefield, return the )exiled card(?<end> to its owner's graveyard\."")", (p, m) =>
                p.ParseEffect(m.Groups["start"].Value + "card exiled to create it" + m.Groups["end"].Value)),
            new Rule(@"Look at the top card of your library\. You may reveal (?:that card|it) if it has (?<with>[^.]+)\. If you do, (?<then>[^.]+)\. If you don't reveal it, (?<else>[^.]+)\.", (p, m) =>
            {
                var filter = p.ParsePileCards("card with " + m.Groups["with"].Value);
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseSentence(Wording.Capitalize(m.Groups["then"].Value));
                p._scope.Mention(CardSet.Selected);
                var otherwise = then == null ? null : p.ParseSentence(Wording.Capitalize(m.Groups["else"].Value));
                return otherwise == null ? null : new Script(c =>
                {
                    c.Selected.Clear();
                    c.Selected.AddRange(c.Controller.Library.Take(1).Select(o => o.InstanceId));
                    return SeldomOffer.ShowTop(c, filter, then, otherwise);
                });
            }),
            new Rule(@"Choose (?<target>target [^."",]+)\. The next time one or more (?<who>[a-z ]+) enter this turn, they enter as copies of the chosen [a-z]+\.", (p, m) =>
            {
                var target = p.ParseCards(m.Groups["target"].Value);
                return target == null || !(p.ParsePermanents(m.Groups["who"].Value) is CardFilter who) ? null : new Act(c => LastMiddleSingles.NextEnterAsCopies(c, target, who)) { Needs = c => target.Find(c).Any() };
            }),
            new Rule(@"You may search your library for exactly two cards(?<other> not named ~)? that have different names\. If you do, reveal those cards\. An opponent chooses one of them\. Put the chosen card into your hand and the other into your graveyard, then shuffle\.", (p, m) =>
                new OptionalMay("Search your library for two cards, one of them for your hand and one for your graveyard?", new Script(c => LastMiddleSingles.FindTwoAndKeepOne(c, m.Groups["other"].Success)) { Needs = c => Searching.IsPossible(c, c.Controller) })),
        };
    }
}

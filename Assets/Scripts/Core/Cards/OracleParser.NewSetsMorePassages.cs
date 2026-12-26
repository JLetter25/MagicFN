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
    // Several sentences of the newest sets that only mean something together. See OracleParser.NewSetsMore.cs.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] MoreNewSetPassages =
        {
            // The card has its counters as it enters, and it has entered before the library is shuffled.
            new Rule(@"(?<search>Search your library and/or graveyard for an? [^.]+? card(?: with [^.]+?)? and put it onto the battlefield) with (?<n>#) additional (?<type>[^ ]+) counters? on it\. (?<then>.+) (?<shuffle>If you search your library this way, shuffle\.)", (p, m) =>
            {
                var search = p.ParseEffect($"{m.Groups["search"].Value}. {m.Groups["shuffle"].Value}");
                var count = search == null ? null : p.ParseNumber(m.Groups["n"].Value);
                var then = count == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(EnterWith.Create(search, m.Groups["type"].Value.ToLowerInvariant(), count), then);
            }),
            new Rule(@"Counter (?<what>target [^.]+)\. If a permanent spell is countered this way, exile it instead of putting it into its owner's graveyard\. You may cast that card without paying its mana cost for as long as it remains exiled\.", (p, m) =>
            {
                if (!(p.ParseSentence("Counter " + m.Groups["what"].Value) is CounterSpell counter)) return null;
                counter.ExilesOnlyPermanents = true;
                return new Sequence(counter, new AllowPlaying(new CardSet("that card", c => c.MovedCards.Where(o => o.From == ZoneType.Stack && o.To == ZoneType.Exile).Select(o => c.State.GetCard(o.Card.CardId))
                    .Where(o => o.Zone == ZoneType.Exile)), Duration.Permanent) { OnlySpells = true, IsFree = true });
            }),
            new Rule(@"If it's an? (?<if>[A-Z][a-z]+), put (?<n>#) (?<type>[a-z]+) counters on it\. If you do, remove \k<n> \k<type> counters from it at the beginning of the next end step\.", (p, m) =>
            {
                var (cards, condition, n, type) = (p.FindMeant("it"), p.ParseCondition($"it's {Wording.AddArticle(m.Groups["if"].Value)}"), WordIn(m, "n"), m.Groups["type"].Value.ToLowerInvariant());
                return cards == null || condition == null || n < 1 ? null : new Conditional(condition, new Script(c => MoreNewSetScripts.PutForNow(c, cards, type, n)));
            }),
            new Rule(@"(?<look>Look at the top [a-z]+ cards of your library)\. You may reveal an? (?<one>[^.]+? card) from among them and put it into your hand\. If (?<if>[^,.]+), you may instead reveal (?<n>two|three) [^.]+? cards from among them and put them into your hand\. " +
                @"Put the rest (?<rest>on the bottom of your library in a random order)\.", (p, m) =>
            {
                var (look, what, condition, more) = (p.ParseSentence(m.Groups["look"].Value), p.ParsePileCards(m.Groups["one"].Value), p.ParseCondition(m.Groups["if"].Value), WordIn(m, "n"));
                return look == null || what == null || condition == null ? null : new Sequence(look,
                    new TakeFromPile(ParsePlace("into your hand"), (what, new Amount("one or more", c => condition.IsMet(c) ? more : 1))) { IsOptional = true, Rest = ParsePlace(m.Groups["rest"].Value) });
            }),
            // Two permanents of one player are one search. Whoever controlled them as they were destroyed counts.
            new Rule(@"(?<destroy>Destroy all [^.]+)\. For each player who controlled a permanent destroyed this way, search your library for an? (?<one>[^.,]+? card) or an? (?<two>[^.,]+? card)\. Put those cards onto the battlefield(?<tapped> tapped)?, then shuffle\.", (p, m) =>
            {
                var (destroy, one, two) = (p.ParseSentence(m.Groups["destroy"].Value), p.ParsePileCards(m.Groups["one"].Value), p.ParsePileCards(m.Groups["two"].Value));
                if (destroy == null || one == null || two == null) return null;
                var any = new CardFilter($"{m.Groups["one"].Value} or {m.Groups["two"].Value}") { Where = (card, c) => one.Matches(card, c) || two.Matches(card, c) };
                var count = new Amount("the players who controlled them", c => c.MovedCards.Where(o => o.Card.Cause == MoveCause.Destroyed).Select(o => o.Card.ControllerId).Distinct().Count());
                return new Sequence(destroy, new SearchForAmount(any, count, ZoneType.Battlefield, m.Groups["tapped"].Success));
            }),
            // An effect that ends together with the turn is still seen by the ability, so the Equipment comes off then.
            new Rule(@"Choose (?<host>target creature you control) and (?<what>target Equipment)\. Gain control of that Equipment until end of turn\. Attach it to the chosen creature\. When you lose control of that Equipment this turn, if it's attached to a creature you control, unattach it\.", (p, m) =>
            {
                var (host, equipment) = (p.ParseCards(m.Groups["host"].Value), p.ParseCards(m.Groups["what"].Value));
                if (host == null || equipment == null) return null;
                var unattach = new Act(c =>
                {
                    foreach (var card in CardSet.TriggerCard.Find(c).Where(o => o.AttachedToId is int id && c.State.GetCard(id) is var worn && worn.IsCreature && worn.ControllerId == c.ControllerId).ToList()) c.Game.Unattach(card.InstanceId);
                });
                return new Sequence(new GainControl(equipment, Duration.EndOfTurn), new AttachTo(equipment, host),
                    new SetUpTrigger("When you lose control of that Equipment this turn, if it's attached to a creature you control, unattach it.", new TriggerCondition(TriggerType.LosesControl), unattach) { Cards = equipment, IsOnlyThisTurn = true });
            }),
        };
    }
}

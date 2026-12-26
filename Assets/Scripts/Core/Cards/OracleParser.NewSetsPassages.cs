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
    // Several sentences of the newest sets that only mean something together. See OracleParser.NewSets.cs.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] NewSetPassages =
        {
            new Rule(@"(?<first>Each opponent discards (?<n>#) cards?)\. For each opponent who didn't discard \k<n> nonland cards? this way, you draw a card\.", (p, m) =>
            {
                var (first, n) = (p.ParseSentence(m.Groups["first"].Value), WordIn(m, "n"));
                return first == null || n < 1 ? null : new Sequence(first, new DrawCards(PlayerSet.You, new Amount("the opponents who didn't discard that many nonland cards", c => PlayerSet.Opponents.Find(c)
                    .Count(o => c.MovedCards.Count(x => x.Card.Cause == MoveCause.Discarded && x.Card.OwnerId == o.PlayerId && !x.Card.Looks.HasType("Land")) < n))));
            }),
            // It returns after that player has declared attackers, also when they declared none, and it can be blocked in any later combat.
            new Rule(@"(?<exile>Exile ~)\. Return it to the battlefield under its owner's control tapped and attacking at the beginning of that player's next declare attackers step\. It can't be blocked that combat\.", (p, m) =>
            {
                var exile = p.ParseSentence(m.Groups["exile"].Value);
                var back = exile == null ? null : p.ParseClause("return it to the battlefield tapped under its owner's control");
                var unblockable = new ChangeUntilEot(CardSet.Selected, _ => new Modification { Keywords = new[] { Keyword.CannotBeBlocked } }) { Duration = Duration.Permanent };
                return back == null ? null : new Sequence(exile, new SetUpTrigger("At the beginning of its owner's next declare attackers step, return it to the battlefield tapped and attacking. It can't be blocked that combat.",
                    new TriggerCondition(TriggerType.AttackersWereDeclared) { Fits = (e, c) => e.PlayerId == c.Source.OwnerId }, new Sequence(back, new JoinAttack(CardSet.Selected), new WhileSo(unblockable, c =>
                    {
                        var combat = c.State.Combat;
                        return () => combat != null && c.State.Combat == combat;
                    }))));
            }),
            // Both are exiled together. A token is gone, and a commander may be in the command zone instead.
            new Rule(@"Exile (?<cards>target [a-z ]+?) and the top card of your library\. For each of those cards, its owner may play it until the end of their next turn\.", (p, m) =>
                p.On(m, cards => new Script(c => NewSetScripts.ExileWithTopCard(c, cards)))),
            new Rule(@"Remove all counters from (?<cards>[^.]+)\. (?<then>[^.]*\bcounters? removed this way\.)", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["cards"].Value);
                var then = cards == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Act(c => NewSetScripts.RemoveAll(c, cards)), then);
            }),
            new Rule(@"(?<look>Look at the top [a-z]+ cards of your library)\. You may reveal up to (?<n>#) (?<what>[^.,]+? cards) from among them, then put the rest on the bottom of your library in a random order\. Put all (?<one>[^.]+? cards) revealed this way (?<to1>onto the battlefield(?: tapped)?|into your hand) and put all (?<two>[^.]+? cards) revealed this way (?<to2>onto the battlefield(?: tapped)?|into your hand)\.", (p, m) =>
            {
                var look = p.ParseSentence(m.Groups["look"].Value);
                var (what, one, two) = (p.ParsePileCards(m.Groups["what"].Value), p.ParsePileCards(m.Groups["one"].Value), p.ParsePileCards(m.Groups["two"].Value));
                return look == null || what == null || one == null || two == null ? null : new Sequence(look, new TakeFromPile(null, (what, WordIn(m, "n"))) { IsOptional = true },
                    new Script(c => NewSetScripts.PutRevealed(c, (one, ParsePlace(m.Groups["to1"].Value)), (two, ParsePlace(m.Groups["to2"].Value)))));
            }),
            // Each card is targeted for one type. A card with several types can stand for any of them, but only for one.
            new Rule(@"Exile up to one target nonland card of each card type from your graveyard\. Copy those cards\. You may cast any number of spells with total mana value (?<n>\d+) or less from among the copies without paying their mana costs\.", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                var types = new[] { "artifact", "battle", "creature", "enchantment", "instant", "kindred", "planeswalker", "sorcery" };
                foreach (var type in types)
                {
                    var name = Wording.Capitalize(type);
                    p._scope.Targets.Add(new TargetSpec($"target {type} card in your graveyard", new CardFilter($"nonland {type} card in your graveyard")
                    {
                        Side = Side.You, Where = (card, _) => card.Face.HasType(name) && !card.Face.IsLand
                    }, ZoneType.Graveyard) { IsOptional = true, IsDistinct = true });
                }
                var cards = TargetRange(start, types.Length);
                return new Sequence(new ExilePermanent(cards) { SelectsCards = true }, new Script(c => NewSetScripts.CastSomeCopies(c, CardSet.Selected, int.MaxValue, int.Parse(m.Groups["n"].Value))));
            }),
            new Rule(@"For each (?<what>[^.,]+?) (?<who>target player|target opponent) controls, create a token that's a copy of (?:it|that creature|that permanent), except (?<but>.+?)\.?", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var changes = filter == null || filter.Side != Side.Any ? null : ParseCopyChanges(m.Groups["but"].Value);
                var who = changes == null ? null : p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : new CreateTokenCopy(new CardSet("those permanents", c => who.Find(c).SelectMany(o => o.Battlefield).Where(o => filter.Matches(o, c)).ToList()), 1, null, changes);
            }),
            new Rule(@"Choose (?<cards>another target creature)\. If that creature has (?<one>[a-z ]+?) and ~ doesn't, put an? \k<one> counter on ~\. Do the same for (?<more>[a-z ,]+)\.", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["one"].Value + ", " + m.Groups["more"].Value);
                return keywords == null ? null : p.On(m, cards => new Act(c =>
                {
                    if (!c.IsSourceStillThere || !(cards.Find(c).FirstOrDefault() is CardInstance card)) return;
                    foreach (var keyword in keywords) if (card.HasKeyword(keyword) && !c.Source.HasKeyword(keyword)) c.Game.AddCounters(c.Source.InstanceId, keyword.ToLowerInvariant(), 1);
                }));
            }),
            new Rule(@"Choose (?<cards>another target creature you control)\. For as long as ~ remains tapped, if a triggered ability of that creature triggers, that ability triggers an additional time\.", (p, m) =>
                p.On(m, cards => new ForAsLongAs(new Act(c =>
                {
                    var (chosen, source) = (cards.Find(c).ToDictionary(o => o.InstanceId, o => o.ZoneChangeCount), c.Source);
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("If a triggered ability of that creature triggers, that ability triggers an additional time.")
                    {
                        Replacement = new ReplacementEffect(ReplacementType.TriggersAgain) { Player = Side.Any, Cards = new CardFilter("that creature") { Where = (card, _) => source.IsTapped && chosen.TryGetValue(card.InstanceId, out var n) && n == card.ZoneChangeCount } }
                    }, Duration.Permanent);
                }), (source, _) => source.IsTapped))),
            new Rule(@"You may attach an Equipment you control to (?<it>that creature|it)\. If you do, unattach it at the beginning of the next end step\.", (p, m) =>
                p.FindMeant(m.Groups["it"].Value) is CardSet host ? new Script(c => NewSetScripts.AttachForNow(c, host)) : null),
            new Rule(@"That player may put an? (?<type>[^ ]+) counter on ~\. If they do, they add (?<mana>(?:\{[WUBRGC]\})+) for each counter on it\.", (p, m) =>
            {
                var (who, mana, type) = (p._scope.ThatPlayer, ParseMana(m.Groups["mana"].Value), m.Groups["type"].Value.ToLowerInvariant());
                return who == null ? null : new OptionalMay($"Put {Wording.AddArticle(type)} counter on ~?", new Act(c =>
                {
                    if (!c.IsSourceStillThere) return;
                    var before = c.Source.GetCounters(type);
                    foreach (var player in who.Find(c).ToList())
                    {
                        c.Game.AddCounters(c.Source.InstanceId, type, 1, player.PlayerId);
                        if (c.Source.GetCounters(type) > before) c.Game.AddMana(player.PlayerId, Enumerable.Repeat(mana, c.Source.Counters.Values.Sum()).SelectMany(o => o).ToArray());
                    }
                })) { Who = who };
            }),
            new Rule(@"Choose a creature type\. You get an emblem with ""(?<start>[^""]*?)Creatures you control of the chosen type (?<does>[^""]+)""\.?", (p, m) =>
            {
                string With(string type) => $"{m.Groups["start"].Value}{type} creatures you control {m.Groups["does"].Value}";
                return CreateEmblemOf(With("Elf")) == null ? null : new Script(c => NewSetScripts.GetEmblemOfType(c, type => CreateEmblemOf(With(type))));
            }),
            // The search has to find all of them, or it finds none. Nobody has cards outside a Commander game (903.11).
            new Rule(@"Search your library(?: and/or outside the game)? for exactly (?<n>[a-z]+) (?<what>[a-z ]+? card)s(?: you own)? with different names, then reveal those cards\. An opponent chooses (?<k>[a-z]+) of them\. Put the chosen cards into your hand and shuffle the rest into your library\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter ? new Script(c => NewSetScripts.SearchExactly(c, filter, WordIn(m, "n"), WordIn(m, "k"))) : null),
            new Rule(@"An opponent chooses one of the exiled cards\. You put that card on the bottom of your library and return the other to the battlefield(?<tapped> tapped)?\. (?<rest>.+)", (p, m) =>
            {
                var rest = p.ParseEffect(m.Groups["rest"].Value);
                return rest == null ? null : new Sequence(new Script(c => NewSetScripts.KeepOther(c, m.Groups["tapped"].Success)), rest);
            }),
            new Rule(@"Choose (?<few>target [^.]+?)\. If (?:this spell|~) was cast using teamwork, instead choose (?<many>target [^.]+?)\. Return the chosen card to the battlefield\.", (p, m) =>
                p.AddTeamTarget(m.Groups["few"].Value, m.Groups["many"].Value) == null ? null : p.ParseClause("return it to the battlefield")),
            new Rule(@"(?<verb>Exile|Destroy) (?<few>target [^.]+?)\. If (?:this spell|~) was cast using teamwork, instead \k<verb> (?<many>target [^.]+?)(?: and (?<also>[^.]+))?\.", (p, m) =>
            {
                var does = p.AddTeamTarget(m.Groups["few"].Value, m.Groups["many"].Value) == null ? null : p.ParseClause(m.Groups["verb"].Value.ToLowerInvariant() + " it");
                if (does == null || !m.Groups["also"].Success) return does;
                return p.ParseClause(m.Groups["also"].Value) is Effect also ? new Sequence(does, new Conditional(Condition.CastWith("Teamwork"), also)) : null;
            }),
            // Everybody chooses first, and then all of the cards are exiled. The target is chosen after that, in an ability of its own (603.12).
            new Rule(@"(?<first>[^.]+)\. When one or more (?<what>(?:non)?[a-z]+ cards) are exiled this way, (?<then>[^.]+\.)", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var count = first == null ? null : p.ParseThisWayAmount(m.Groups["what"].Value + " exiled this way");
                if (count == null) return null;
                p._scope.ThatMuch = count;
                var then = p.ParseWhenYouDo(m.Groups["then"].Value);
                return then == null ? null : new Sequence(first, new Conditional(new Condition(m.Groups["what"].Value + " were exiled", c => count.Evaluate(c) > 0), then));
            }),
            new Rule(@"Copy those exiled cards\. You may cast up to (?<n>#) of the copies without paying their mana costs\.", (p, m) =>
                p.ParseCards("the exiled cards") is CardSet cards ? new Script(c => NewSetScripts.CastSomeCopies(c, cards, WordIn(m, "n"))) : null),
            new Rule(@"Choose (?<what>target [^.]*?\bspell[^.]*)\. That player may exile it\. If they don't, (?<then>[^.]+\.)", (p, m) =>
            {
                var exile = p.ParseSentence("Exile " + m.Groups["what"].Value);
                var (target, spell) = (p._scope.Targets.Count - 1, p._scope.It);
                var then = exile == null || target < 0 ? null : p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value));
                if (then == null) return null;
                var question = new Question("Exile <0>?", ("that spell", (c, asked) => NameOne(CardSet.Target(target), c, asked)));
                return new AskPlayer(PlayerSet.ControllerOf(CardSet.Target(target)), question, exile, then) { Answers = ("Exile it", "Keep it") };
            }),
            new Rule(@"Target (?<what>creature[^.]*?) deals damage to itself equal to its power\.(?: If that creature has (?<if>[a-z ]+), it deals twice that much damage to itself instead\.)?", (p, m) =>
            {
                var keywords = m.Groups["if"].Success ? ParseKeywords(m.Groups["if"].Value) : Array.Empty<string>();
                if (keywords == null || p.ParseCards("target " + m.Groups["what"].Value) is not CardSet cards) return null;
                return new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList()) c.Game.DealDamage(card.InstanceId, GameTarget.Card(card.InstanceId), card.Power * (keywords.Length > 0 && keywords.All(card.HasKeyword) ? 2 : 1));
                });
            }),
        };
    }
}

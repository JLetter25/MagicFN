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
    // Wordings for rules that only some cards need: suspend for cards that do not have it, time counters on cards in exile.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] GapRewords = new[]
        {
            (@"\b(Remove (?:X|[a-z]+) time counters from ~) and exile it:", "$1, Exile ~:"),
            (@"\bexile it with ([a-z]+) time counters on it instead of putting it into its owner's graveyard\.", "exile it instead of putting it into its owner's graveyard. Put $1 time counters on it."),
            (@"\bIf the spell is countered this way\b", "If that spell is countered this way"),
            (@"\b(exile target (?:creature|nonland card from your graveyard)) (?:with|and put) ([a-z]+) time counters on it\.", "$1. Put $2 time counters on it."),
            (@"\bshuffle your graveyard and hand into your library\b", "shuffle your hand and graveyard into your library"),
            (@"^(Sacrifice an? [a-z]+), ([a-z]+), or ([a-z]+):", "$1 or $2 or $3:")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex LosesTimeInExile = new Regex(@"^Whenever (?:a time counter is removed|(?<you>you) remove a time counter) from ~ while it's exiled, (?<then>.+)$", Options);

        /// <summary>Without a number, because the card says itself how many time counters it gets (702.63b).</summary>
        private bool TryVanishing(string line)
        {
            if (line != "Vanishing") return false;
            Suspend.AddVanishing(_behavior, 0, line);
            return true;
        }

        private static readonly Regex ChampionLine = new Regex("^Champion (?:an? )?(?<what>[a-z][a-z ]*)$", Options);

        /// <summary>Champion is two abilities that belong together (702.72).</summary>
        private bool TryChampion(string line)
        {
            var match = ChampionLine.Match(line);
            var what = match.Success ? ParsePermanents(match.Groups["what"].Value + " you control") : null;
            if (what == null) return false;
            var when = new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source);
            _behavior.Triggers.Add(new TriggeredAbility($"When this enters, sacrifice it unless you exile another {match.Groups["what"].Value} you control.", when, new Mode("", new Champion(what))));
            return TryTrigger("When ~ leaves the battlefield, return the exiled card to the battlefield under its owner's control.");
        }

        private static readonly Regex ManaForAnyPlayer = new Regex(@"^\{T\}: (?:A player of your choice adds (?<mana>\{[WUBRGC]\})|Choose a player\. That player adds one mana of any color they choose)\.$", Options);
        private static readonly Regex Forecast = new Regex("^Forecast — (?<cost>.+), Reveal ~ from your hand: (?<then>.+)$", Options);

        private bool TryGapLine(string line)
        {
            var forecast = Forecast.Match(line);
            if (forecast.Success)
            {
                if (!TryActivated(forecast.Groups["cost"].Value, forecast.Groups["then"].Value + " Activate only during your upkeep. Activate only once each turn.", line)) return false;
                _behavior.Activated.Last().Zone = ZoneType.Hand; // Showing the card is the rest of the cost, and always possible.
                return true;
            }
            var gift = ManaForAnyPlayer.Match(line);
            if (gift.Success)
            {
                var before = _behavior.ManaOptions.Count;
                if (!TryActivated("{T}", "Add " + (gift.Groups["mana"].Success ? gift.Groups["mana"].Value : "one mana of any color") + ".", line)) return false;
                var yours = _behavior.ManaOptions.Skip(before).ToList();
                // Whoever gets mana of any color chooses the color.
                _behavior.ManaOptions.AddRange((yours.Count == 1 ? yours : new List<ManaOption> { new ManaOption(ManaType.C) { AnyCombinationOf = yours.SelectMany(o => o.Produces).ToList() } }).Select(o => o.ForAnother()));
                return true;
            }
            var match = LosesTimeInExile.Match(line);
            if (!match.Success) return false;
            var start = _behavior.Triggers.Count;
            if (!TryTrigger("Whenever a time counter is removed from ~, " + match.Groups["then"].Value)) return false;
            foreach (var ability in _behavior.Triggers.Skip(start))
            {
                (ability.Text, ability.Zone) = (line, ZoneType.Exile);
                if (match.Groups["you"].Success) ability.When.Fits = (e, c) => e.DoneBy == c.ControllerId;
            }
            return true;
        }

        // ---------------------------------------------------------------- Conditions and kinds of cards

        private Condition ParseGapCondition(string text) => !text.Equals("~ is suspended", StringComparison.OrdinalIgnoreCase) ? null : new Condition("it is suspended", c => c.Source.IsSuspended);

        private static readonly Regex OrSuspended = new Regex("^target permanent(?<your> you control)? or suspended card(?(your) you own)$", Options);

        private CardSet ParseGapCards(string text)
        {
            var match = OrSuspended.Match(text);
            if (!match.Success) return null;
            var side = match.Groups["your"].Success ? Side.You : Side.Any;
            _scope.Targets.Add(new TargetSpec(text, new CardFilter("permanent") { Side = side }) { AlsoSuspended = new CardFilter("suspended card") { Side = side } });
            return _scope.Mention(CardSet.Target(_scope.Targets.Count - 1));
        }

        private static IEnumerable<TriggerEvent> DrawnThisWay(EffectContext c) => c.State.History.Skip(c.EventsBefore).Where(e => e.Type == TriggerType.DrawsCard);

        /// <summary>"For each card discarded this way", wherever it went. Other cards may have been drawn since, so this is not always "that many".</summary>
        private Amount CountDiscarded(string text)
        {
            var before = ParseThisWayAmount(text);
            return new Amount(text, c => Math.Max(before.Evaluate(c), c.State.History.Skip(c.EventsBefore).Count(e => e.Type == TriggerType.Discards)));
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex EntersBlocking = new Regex(@"^(?<create>create .+? creature tokens?(?: with [^""]+?)?) (?:that's|that are) blocking (?<whom>that creature|target creature attacking you)$", Options);
        private static readonly Regex TakesDamage = new Regex("^all damage that would be dealt this turn to you and permanents you control is dealt to (?<cards>.+?) instead$", Options);

        private static readonly Regex ControlsPlayer = new Regex(@"^(?:you )?(?:gain )?control (?:of )?(?<who>target player|target opponent|that player) during (?:that player's|their) next (?<what>turn|combat phase)(?<extra>\. After that turn, that player takes an extra turn)?$", Options);

        private Effect ParseGapClause(string text)
        {
            var match = EntersBlocking.Match(text);
            if (match.Success)
            {
                var attacker = ParseCards(match.Groups["whom"].Value);
                var create = attacker == null || !IsYou ? null : ParseClause(match.Groups["create"].Value);
                return create == null ? null : new Sequence(create, new Act(c =>
                {
                    if (!(attacker.Find(c).FirstOrDefault() is CardInstance attacks)) return;
                    foreach (var token in CardSet.Selected.Find(c)) c.Game.PutIntoBlock(token.InstanceId, attacks.InstanceId);
                }));
            }
            if (text.Equals("flip ~", StringComparison.OrdinalIgnoreCase)) return new Act(c => c.Game.Flip(c.Source.InstanceId));
            match = ControlsPlayer.Match(text);
            if (match.Success)
            {
                if (!IsYou) return null;
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new ControlPlayer(who) { IsOnlyForCombat = match.Groups["what"].Value == "combat phase", GivesExtraTurn = match.Groups["extra"].Success };
            }
            match = TakesDamage.Match(text);
            return match.Success ? On(match, cards => new Act(c => GapScripts.TakeDamage(c, cards))) : null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Regex TimeCountersOnThem = new Regex(@"^(?<first>.+\.) Put (?<n>[a-z]+) time counters on (?:it|the exiled card)\.$", Options);
        private static readonly Regex TakesSpellCast = new Regex(@"^copy it, then exile the spell you cast with (?<n>[a-z]+) time counters on it\.$", Options);
        private static readonly Regex TakesFromHand = new Regex(@"^you may exile a card from your hand with a number of time counters on it equal to its mana value\.$", Options);
        private static readonly Regex EachNonlandExiled = new Regex(@"^(?<first>Exile the top [a-z]+ cards of your library\.) For each nonland card exiled this way, put a number of time counters on that card equal to its mana value\.$", Options);

        private static readonly Rule[] GapPassages =
        {
            new Rule(@"(?<first>.+\.) If it doesn't have suspend, it gains suspend\.", (p, m) =>
            {
                var text = m.Groups["first"].Value;
                if (TakesFromHand.IsMatch(text))
                {
                    return new Sequence(new ChooseCards(PlayerSet.You, new CardFilter("card in your hand") { Side = Side.You }, ZoneType.Hand, 1) { IsUpTo = true }, new ExilePermanent(CardSet.Selected) { SelectsCards = true },
                        new SuspendInExile(CardSet.Selected, card => card.ManaValue));
                }
                if (EachNonlandExiled.Match(text) is var each && each.Success)
                {
                    var exile = p.ParseEffect(each.Groups["first"].Value);
                    return exile == null ? null : new Sequence(exile, new SuspendInExile(new CardSet("the nonland cards", c => CardSet.Selected.Find(c).Where(card => !card.Effective.HasType("Land"))), card => card.ManaValue));
                }
                if (TakesSpellCast.Match(text) is var taken && taken.Success)
                {
                    if (!p._scope.IsAboutCastSpell) return null;
                    var count = ParseWord(taken.Groups["n"].Value);
                    return new Sequence(new CopyOnStack(StackTargets.OfTrigger), new Act(c =>
                    {
                        if (c.Trigger?.Card is CardInstance spell && spell.Zone == ZoneType.Stack) c.Game.TakeFromStack(spell.InstanceId, ZoneType.Exile);
                    }), new SuspendInExile(new CardSet("the spell you cast", c => c.Trigger?.Card == null ? new CardInstance[0] : new[] { c.Trigger.Card }), _ => count));
                }
                var counters = TimeCountersOnThem.Match(text);
                if (!counters.Success) return null;
                var first = p.ParseEffect(counters.Groups["first"].Value);
                var number = ParseWord(counters.Groups["n"].Value);
                return first == null || p._scope.It == null || number < 1 ? null : new Sequence(first, new SuspendInExile(p._scope.It, _ => number));
            }),
            new Rule(@"(?<first>.+\bdeals .*damage .+)\. Excess damage is dealt to that creature's controller instead\.", (p, m) =>
            {
                if (!(p.ParseEffect(m.Groups["first"].Value + ".") is DealDamage damage)) return null;
                damage.SpillsOver = true;
                return damage;
            }),
            new Rule(@"Choose a (?<what>creature or planeswalker) you control\. All damage that would be dealt this turn to you and permanents you control is dealt to the chosen permanent instead(?: \(if it's still on the battlefield\))?\.", (p, m) =>
                new Sequence(new ChooseCards(PlayerSet.You, new CardFilter("creature or planeswalker you control", "Creature", "Planeswalker") { Side = Side.You }, ZoneType.Battlefield, 1), new Act(c => GapScripts.TakeDamage(c, CardSet.Selected)))),
            new Rule(@"(?<control>you gain control of target opponent during that player's next turn\. After that turn, that player takes an extra turn)\.", (p, m) =>
                p.ParseGapClause(m.Groups["control"].Value)),
            // Exiled as a cost.
            new Rule(@"Put (?<n>[a-z]+) time counters on the exiled card\. If it doesn't have suspend, it gains suspend\.", (p, m) =>
                ParseWord(m.Groups["n"].Value) is var number && number < 1 ? null : new SuspendInExile(CardSet.ExiledWithSource, _ => number)),
            new Rule(@"Exile cards from the top of your library until you exile a nonland card\.", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                return new Act(c => GapScripts.ExileUntilNonland(c));
            }),
            new Rule(@"Choose (?<cards>target permanent you control or suspended card you own)\. If that permanent or card has a time counter on it, you may remove a time counter from it or put another time counter on it\.", (p, m) =>
                p.On(m, cards => new Script(c => GapScripts.ChangeTime(c, cards)))),
            new Rule(@"Choose a counter on (?<cards>target permanent or suspended card)\. Remove that counter from that permanent or card or put another of those counters on it\.", (p, m) =>
                p.On(m, cards => new Script(c => GapScripts.ChangeCounter(c, cards))))
        };
    }
}

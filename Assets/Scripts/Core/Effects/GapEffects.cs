using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // For the wordings in OracleParser.RulesGaps.cs.

    /// <summary>"Put three time counters on it. If it doesn't have suspend, it gains suspend." Only for cards in exile.</summary>
    internal sealed class SuspendInExile : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly Func<CardInstance, int> _count;

        public SuspendInExile(CardSet cards, Func<CardInstance, int> count)
        {
            _cards = cards;
            _count = count;
        }

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context).Where(c => c.Zone == ZoneType.Exile))
            {
                var count = _count(card);
                context.Game.AddCounters(card.InstanceId, CounterType.Time, count);
                card.HasGainedSuspend = true;
                context.Game.Write($"{card.Name} is suspended with {count} time counters.");
            }
        }
    }

    /// <summary>What every Siege does when it is defeated: "Exile it, then you may cast it transformed without paying its mana cost."</summary>
    internal sealed class CastDefeatedSiege : Effect
    {
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            if (!context.IsSourceStillThere) yield break;
            var siege = context.Source;
            context.Game.MoveCard(siege.InstanceId, ZoneType.Exile);
            if (siege.HasLeftGame || siege.Zone != ZoneType.Exile || siege.Definition.CardFaces.Length < 2) yield break;
            foreach (var request in new CastNow(new CardSet("it", _ => new[] { siege })) { IsTransformed = true }.Run(context)) yield return request;
        }
    }

    /// <summary>"Sacrifice it unless you exile another creature you control" (702.72a).</summary>
    internal sealed class Champion : Effect
    {
        private readonly CardFilter _what;

        public Champion(CardFilter what)
        {
            _what = what;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // An exiled card would not come back when the champion has already left.
            if (!context.IsSourceStillThere || context.Source.Zone != ZoneType.Battlefield) yield break;
            var champion = context.Source;
            var ask = ChoiceRequest.ForCards(context.ControllerId, $"{champion.Name}: exile another {_what.Text.Replace(" you control", "")} until it leaves, or sacrifice it.",
                _what.FindIn(ZoneType.Battlefield, context).Where(c => c != champion), "Exile {0}", $"Sacrifice {champion.Name}");
            yield return ask;
            if (!(ask.CardId is int id))
            {
                context.Game.Sacrifice(new[] { champion.InstanceId });
                yield break;
            }
            var card = context.State.GetCard(id);
            var happened = new TriggerEvent(TriggerType.IsChampioned) { Card = card, Snapshot = new CardSnapshot(card), Source = champion, PlayerId = context.ControllerId };
            foreach (var request in new ExilePermanent(new CardSet(card.Name, _ => new[] { card })).Run(context)) yield return request;
            context.Game.Report(happened);
        }
    }

    /// <summary>"You control target player during that player's next turn" (724).</summary>
    internal sealed class ControlPlayer : SimpleEffect
    {
        private readonly PlayerSet _who;

        public ControlPlayer(PlayerSet who)
        {
            _who = who;
        }

        /// <summary>Only during their next combat phase.</summary>
        public bool IsOnlyForCombat { get; set; }

        /// <summary>"After that turn, that player takes an extra turn."</summary>
        public bool GivesExtraTurn { get; set; }

        protected override void Apply(EffectContext context)
        {
            foreach (var player in _who.Find(context))
            {
                context.Game.ControlNextTurn(player.PlayerId, new TurnControl(context.ControllerId) { IsOnlyForCombat = IsOnlyForCombat, GivesExtraTurn = GivesExtraTurn });
            }
        }
    }

    internal static class GapScripts
    {
        /// <summary>For the rest of the turn, a permanent is dealt all damage that would be dealt to you and your permanents (614.9).</summary>
        public static void TakeDamage(EffectContext c, CardSet cards)
        {
            if (!(cards.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Battlefield) is CardInstance taker)) return;
            var then = taker.ZoneChangeCount;
            var rule = new RuleChange(RuleType.Damage) { Harmed = Side.You, RedirectsTo = new CardSet(taker.Name, _ => taker.ZoneChangeCount == then ? new[] { taker } : Array.Empty<CardInstance>()) };
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"All damage that would be dealt to you and permanents you control is dealt to {taker.Name} instead.") { Rule = rule }, Duration.EndOfTurn);
        }

        /// <summary>The nonland card is what "it" means afterwards.</summary>
        public static void ExileUntilNonland(EffectContext c)
        {
            c.Selected.Clear();
            while (c.Controller.Library.FirstOrDefault() is CardInstance card)
            {
                var isLand = card.Effective.HasType("Land");
                c.Game.Write($"{card.Name} is exiled.");
                c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                if (isLand) continue;
                c.Selected.Add(card.InstanceId);
                return;
            }
        }

        public static IEnumerable<ChoiceRequest> ChangeTime(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).Where(o => o.GetCounters(CounterType.Time) > 0))
            {
                var ask = TimeTravel.Ask(c, card);
                yield return ask;
                if (ask.Value != 0) c.Game.AddCounters(card.InstanceId, CounterType.Time, ask.Value);
            }
        }

        public static IEnumerable<ChoiceRequest> ChangeCounter(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c))
            {
                var kinds = card.Counters.Where(o => o.Value > 0).Select(o => o.Key).OrderBy(o => o, StringComparer.Ordinal).ToList();
                if (kinds.Count == 0) yield break;
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: change a counter on {card.Name}.", kinds.SelectMany((kind, i) => new[]
                {
                    new ChoiceOption($"Remove a {kind} counter", value: -i - 1), new ChoiceOption($"Add a {kind} counter", value: i + 1)
                }).ToList(), card.InstanceId);
                yield return ask;
                c.Game.AddCounters(card.InstanceId, kinds[Math.Abs(ask.Value) - 1], Math.Sign(ask.Value));
            }
        }
    }
}

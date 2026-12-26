using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"The Ring tempts you": it gets better, and then the player chooses a creature to carry it.</summary>
    internal sealed class RingTempts : Effect
    {
        private readonly PlayerSet _who;
        public RingTempts(PlayerSet who) => _who = who;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var player in _who.Find(context))
            {
                context.Game.ImproveRing(player.PlayerId);
                var creatures = player.Battlefield.Where(c => c.IsCreature).ToList();
                int? chosen = null;
                if (creatures.Count > 0)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, "The Ring tempts you. Who carries it?", creatures, "{0}");
                    yield return ask;
                    chosen = ask.CardId;
                }
                context.Game.ChooseRingBearer(player.PlayerId, chosen);
            }
        }
    }

    /// <summary>"You get {E}{E}" and "you get an experience counter".</summary>
    internal sealed class AddPlayerCounters : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly string _type;
        private readonly Amount _count;

        public AddPlayerCounters(PlayerSet who, string type, Amount count)
        {
            _who = who;
            _type = type;
            _count = count;
        }

        protected override void Apply(EffectContext context)
        {
            var count = _count.Evaluate(context);
            foreach (var player in _who.Find(context)) if (count > 0) context.Game.AddPlayerCounters(player.PlayerId, _type, count);
        }
    }

    /// <summary>Ninjutsu: the card enters tapped and attacks whatever the creature that was returned was attacking.</summary>
    internal sealed class Ninjutsu : Effect
    {
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            if (!context.IsSourceStillThere || context.Paid.Count == 0) yield break;
            var target = context.Paid[0].Card.Attacks;
            if (!target.IsNone) context.Game.LetEnterAttacking(context.Source.InstanceId, target);
            foreach (var request in context.Game.PutOntoBattlefield(context.Source.InstanceId, context.ControllerId, isTapped: true)) yield return request;
            context.Game.LetEnterAttacking(null, GameTarget.None);
        }
    }

    /// <summary>Suspend: the card waits in exile with time counters on it.</summary>
    internal sealed class ExileWithTimeCounters : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly int _count;

        public ExileWithTimeCounters(CardSet cards, int count)
        {
            _cards = cards;
            _count = count;
        }

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                context.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                if (card.Zone != ZoneType.Exile) continue;
                context.Game.AddCounters(card.InstanceId, CounterType.Time, _count);
                context.Game.Write($"{card.Name} is suspended with {_count} time counters.");
            }
        }
    }

    /// <summary>For foretell: only its owner knows which card it is.</summary>
    internal sealed class ExileFaceDown : SimpleEffect
    {
        private readonly CardSet _cards;
        public ExileFaceDown(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            var cards = _cards.Find(context).Select(c => c.InstanceId).ToList();
            context.Selected.Clear();
            context.Game.ExileFaceDown(cards, context.ControllerId);
            context.Selected.AddRange(cards);
        }
    }

    /// <summary>"Exile it. While it's exiled, its owner may cast it for {2} rather than its mana cost."</summary>
    internal sealed class Airbend : SimpleEffect
    {
        private readonly CardSet _cards;
        public Airbend(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            var cards = _cards.Find(context).ToList();
            var (spells, moves) = (cards.Where(c => c.Zone == ZoneType.Stack).ToList(), context.State.Moves.Count);
            foreach (var spell in spells) context.Game.TakeFromStack(spell.InstanceId, ZoneType.Exile);
            context.Game.MoveCards(cards.Where(c => c.Zone == ZoneType.Battlefield).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            // Only somebody who has exiled something has airbent (701.65b).
            var hasExiled = spells.Any(s => context.State.Stack.All(i => i.Kind != StackItemKind.Spell || i.SourceCardId != s.InstanceId)) || context.State.Moves.Skip(moves).Any(m => m.To == ZoneType.Exile);
            foreach (var card in cards.Where(c => c.Zone == ZoneType.Exile && !c.HasLeftGame))
            {
                context.Game.AllowPlaying(new PlayPermission
                {
                    PlayerId = card.OwnerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = false, InsteadOfMana = ManaCost.Parse("{2}"), Name = "Airbend", Duration = Duration.Permanent
                });
            }
            if (hasExiled) Bending.Report(context, "air");
        }
    }

    /// <summary>For "whenever you waterbend, earthbend, firebend, or airbend".</summary>
    internal static class Bending
    {
        internal static void Report(EffectContext context, string element) =>
            context.Game.Report(new TriggerEvent(TriggerType.Bends) { PlayerId = context.ControllerId, Element = element });
    }

    /// <summary>Encore: a copy for each opponent, which has to attack that opponent.</summary>
    internal sealed class Encore : Effect
    {
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var original = context.Remember(context.Source);
            var all = new List<int>();
            foreach (var opponent in PlayerSet.Opponents.Find(context).ToList())
            {
                var created = new List<int>();
                foreach (var request in context.Game.CreateTokenCopies(context.ControllerId, new[] { original }, 1, false, null, created)) yield return request;
                var tokens = created.Select(context.State.GetCard).ToList();
                context.Game.AddContinuousEffect(new ContinuousEffect(tokens, new Modification { Keywords = new[] { Keyword.Haste } }, Duration.Permanent, context.ControllerId));
                context.Game.AddContinuousEffect(new ContinuousEffect(tokens, new Modification { Keywords = new[] { Keyword.MustAttackPlayer + opponent.PlayerId } }, Duration.EndOfTurn, context.ControllerId));
                all.AddRange(created);
            }
            context.Selected.Clear();
            context.Selected.AddRange(all);
            if (all.Count == 0) yield break;
            foreach (var request in new SetUpTrigger("Sacrifice them.", new TriggerCondition(TriggerType.EndStep), new Sacrifice(CardSet.Selected)).Run(context)) yield return request;
        }
    }

    /// <summary>"Create a Monster Role token attached to it.", and other Aura tokens.</summary>
    internal sealed class CreateRole : Effect
    {
        private readonly CardDefinition _role;
        private readonly CardSet _host;

        public CreateRole(CardDefinition role, CardSet host)
        {
            _role = role;
            _host = host;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var host in _host.Find(context).Where(c => c.Zone == ZoneType.Battlefield).ToList())
            {
                // An Aura token that could not be on this permanent is not created at all (303.4g).
                var trial = new CardInstance(context.State, 0, _role, context.ControllerId, false, true);
                if (host.IsProtectedFrom(trial) || trial.Enchant?.Cards?.Matches(host, context) == false) continue;
                var created = new List<int>();
                foreach (var request in context.CreateTokens(context.ControllerId, _role, 1, created: created)) yield return request;
                foreach (var id in created) context.Game.Attach(id, host.InstanceId);
            }
        }
    }

    /// <summary>For gifts: the opponent who was chosen while the spell was cast gets something.</summary>
    internal sealed class GiveGift : Effect
    {
        private readonly Effect _gift;
        public GiveGift(Effect gift) => _gift = gift;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var id = context.Item?.GiftedPlayerId ?? context.Item?.SourceSnapshot?.GiftedPlayerId ?? context.Source.GiftedPlayerId;
            var chosen = id == null ? null : context.State.GetPlayer(id.Value);
            if (chosen?.HasLost != false) yield break;
            var before = context.DecidingPlayerId;
            context.DecidingPlayerId = chosen.PlayerId;
            foreach (var request in _gift.Run(context)) yield return request;
            context.DecidingPlayerId = before;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// For tokens "that are tapped and attacking": the effect before has created them, and their controller chooses
    /// whom each of them attacks.
    /// </summary>
    public sealed class JoinAttack : Effect
    {
        private readonly CardSet _cards;
        public JoinAttack(CardSet cards) => _cards = cards;

        /// <summary>For "that's attacking that player". Otherwise their controller chooses.</summary>
        internal PlayerSet Whom { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                if (context.State.Combat == null || card.ControllerId != context.State.ActivePlayerId) yield break;
                if (Whom != null)
                {
                    if (Whom.Find(context).FirstOrDefault(p => p.PlayerId != card.ControllerId) is Core.State.PlayerState player) context.Game.PutIntoAttack(card.InstanceId, GameTarget.Player(player.PlayerId));
                    continue;
                }
                var options = context.State.TurnOrderFrom(card.ControllerId).Where(p => p.PlayerId != card.ControllerId).Select(p => new ChoiceOption(p.Name) { Target = GameTarget.Player(p.PlayerId) })
                    .Concat(context.State.Battlefield.Where(c => c.IsPlaneswalker ? c.ControllerId != card.ControllerId : c.IsBattle && c.ProtectorId is int protector && protector != card.ControllerId)
                        .Select(c => new ChoiceOption(c.Name, c.InstanceId) { Target = GameTarget.Card(c.InstanceId) }));
                var ask = new ChoiceRequest(ChoiceType.Target, card.ControllerId, $"{card.Name}: choose what it attacks.", options, card.InstanceId);
                yield return ask;
                context.Game.PutIntoAttack(card.InstanceId, ask.Answer.Target);
            }
        }
    }

    /// <summary>"Whenever you attack, for each opponent, create a creature token that's tapped and attacking that player."</summary>
    public sealed class CreateAttackerForEachOpponent : Effect
    {
        private readonly Models.CardDefinition _token;
        public CreateAttackerForEachOpponent(Models.CardDefinition token) => _token = token;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            context.Selected.Clear();
            foreach (var opponent in PlayerSet.Opponents.Find(context))
            {
                var created = new List<int>();
                foreach (var request in context.CreateTokens(context.ControllerId, _token, 1, isTapped: true, created)) yield return request;
                foreach (var id in created)
                {
                    context.Game.PutIntoAttack(id, GameTarget.Player(opponent.PlayerId));
                    context.Selected.Add(id);
                }
            }
        }
    }

    /// <summary>"Amass Orcs 2": counters on an Army you control, which is created first if there is none.</summary>
    public sealed class Amass : Effect
    {
        private readonly string _type;
        private readonly Amount _count;

        /// <param name="type">A creature type such as "Orc", which the Army also becomes.</param>
        /// <param name="count">How many +1/+1 counters.</param>
        public Amass(string type, Amount count)
        {
            _type = type;
            _count = count;
        }

        /// <summary>For "its controller amasses Zombies X". Only one player does it.</summary>
        public PlayerSet Who { get; internal set; } = PlayerSet.You;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var count = _count.Evaluate(context);
            if (!(Who.Find(context).FirstOrDefault() is PlayerState player)) yield break;
            List<CardInstance> FindArmies() => player.Battlefield.Where(c => c.IsCreature && c.Effective.HasType("Army")).ToList();
            if (FindArmies().Count == 0)
            {
                foreach (var request in context.CreateTokens(player.PlayerId, Tokens.Creature(_type + " Army", 0, 0, new[] { "B" }), 1)) yield return request;
            }
            var armies = FindArmies();
            if (armies.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: choose an Army.", armies, "Choose {0}");
            yield return ask;
            context.Game.AddCounters(ask.CardId.Value, CounterType.PlusOnePlusOne, count);
            var army = context.State.GetCard(ask.CardId.Value);
            if (!army.Effective.HasType(_type)) context.Game.AddContinuousEffect(new ContinuousEffect(new[] { army }, new Modification { AddTypes = new[] { _type } }, Duration.Permanent, context.ControllerId));
            context.Selected.Clear();
            context.Selected.Add(army.InstanceId);
        }
    }

    /// <summary>"You lose the game" and "you win the game".</summary>
    public sealed class EndGame : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly bool _wins;

        public EndGame(PlayerSet who, bool wins)
        {
            _who = who;
            _wins = wins;
        }

        protected override void Apply(EffectContext context)
        {
            foreach (var player in _who.Find(context))
            {
                if (_wins) context.Game.WinGame(player.PlayerId, $"{player.Name} won with {context.Source.Name}");
                else context.Game.LoseGame(player.PlayerId, $"lost to {context.Source.Name}");
            }
        }
    }

    /// <summary>For "Choose target creature." The target is all there is; what happens to it follows.</summary>
    internal sealed class Nothing : SimpleEffect
    {
        protected override void Apply(EffectContext context) { }
    }
}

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
                if (context.State.Combat == null) yield break;
                // Only the active player attacks (506.3c), and not with a Food that something else creates together with an attacking token.
                if (card.ControllerId != context.State.ActivePlayerId || !card.IsCreature) continue;
                if (Whom != null)
                {
                    if (Whom.Find(context).FirstOrDefault(p => p.PlayerId != card.ControllerId) is PlayerState player) context.Game.PutIntoAttack(card.InstanceId, GameTarget.Player(player.PlayerId));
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

        /// <summary>For "attacking that player or a planeswalker they control". It is only asked when they have one.</summary>
        internal static IEnumerable<ChoiceRequest> PlayerOrWalker(EffectContext context, CardInstance card, PlayerState player)
        {
            if (context.State.Combat == null || !card.IsCreature || context.State.ActivePlayerId != context.ControllerId) yield break;
            var target = GameTarget.Player(player.PlayerId);
            var walkers = player.Battlefield.Where(o => o.IsPlaneswalker).ToList();
            if (walkers.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: whom does {card.Name} attack?", walkers, "{0}", player.Name);
                yield return ask;
                if (ask.CardId is int id) target = GameTarget.Card(id);
            }
            context.Game.PutIntoAttack(card.InstanceId, target);
        }
    }

    /// <summary>For tokens that an effect creates together for several players or permanents, such as one that attacks each opponent.</summary>
    internal static class SharedTokens
    {
        /// <summary>Which token belongs to whom. When something else creates more of them, everybody gets as many of every kind.</summary>
        public static IReadOnlyList<(CardInstance Token, T For)> Among<T>(EffectContext context, IEnumerable<int> created, IReadOnlyList<T> receivers) =>
            created.Select(context.State.GetCard).GroupBy(t => t.Definition).SelectMany(kind =>
            {
                var tokens = kind.ToList();
                return tokens.Select((token, i) => (token, receivers[i * receivers.Count / tokens.Count]));
            }).ToList();

        /// <summary>"For each opponent, create a token that attacks that opponent this turn if able."</summary>
        public static void LetAttack(EffectContext context, IEnumerable<int> created, IReadOnlyList<PlayerState> opponents)
        {
            foreach (var own in Among(context, created, opponents).GroupBy(t => t.For, t => t.Token))
            {
                context.Game.AddContinuousEffect(new ContinuousEffect(own.ToList(), new Modification { Keywords = new[] { Keyword.MustAttackPlayer + own.Key.PlayerId } }, Duration.EndOfTurn, context.ControllerId));
            }
        }
    }

    /// <summary>"Whenever you attack, for each opponent, create a creature token that's tapped and attacking that player."</summary>
    public sealed class CreateAttackerForEachOpponent : Effect
    {
        private readonly Models.CardDefinition _token;
        public CreateAttackerForEachOpponent(Models.CardDefinition token) => _token = token;

        /// <summary>For "or a planeswalker they control".</summary>
        internal bool OrTheirPlaneswalker { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            context.Selected.Clear();
            var (opponents, created) = (PlayerSet.Opponents.Find(context), new List<int>());
            if (opponents.Count == 0) yield break;
            foreach (var request in context.CreateTokens(context.ControllerId, _token, opponents.Count, isTapped: true, created)) yield return request;
            foreach (var (token, opponent) in SharedTokens.Among(context, created, opponents))
            {
                if (OrTheirPlaneswalker) foreach (var request in JoinAttack.PlayerOrWalker(context, token, opponent)) yield return request;
                else context.Game.PutIntoAttack(token.InstanceId, GameTarget.Player(opponent.PlayerId));
                context.Selected.Add(token.InstanceId);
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

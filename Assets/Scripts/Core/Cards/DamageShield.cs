using System;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>What is left of "prevent the next 3 damage" or "the next time ..., prevent that damage".</summary>
    internal sealed class DamageShield
    {
        /// <summary>Null for all the damage of one moment.</summary>
        public int? Left { get; set; }
        public bool IsUsed { get; set; }
    }

    /// <summary>
    /// One object that can deal damage: a permanent, a spell, or what an ability came from and is gone (609.7a). A card that comes back is
    /// another object.
    /// </summary>
    internal readonly struct DamageDealer
    {
        private readonly CardInstance _card;
        private readonly int _zoneChanges;
        private readonly bool _isPermanentSpell;

        /// <param name="card">The card or token.</param>
        /// <param name="then">What it was like, if it is about an object that is gone.</param>
        public DamageDealer(CardInstance card, CardSnapshot then = null)
        {
            (_card, _zoneChanges) = (card, then?.ZoneChangeCount ?? card.ZoneChangeCount);
            _isPermanentSpell = then == null && card.Zone == Models.ZoneType.Stack && card.Effective.IsPermanent;
        }

        /// <summary>Whether this is what deals the damage. A permanent spell is also the permanent that it becomes.</summary>
        /// <summary>Whether it is this card as it is now.</summary>
        public bool Is(CardInstance card) => card == _card && (card.ZoneChangeCount == _zoneChanges || (_isPermanentSpell && card.ZoneChangeCount == _zoneChanges + 1));

        public bool Deals(DamagePart part) => part.Source == _card && (part.ZoneChangeCount == _zoneChanges || (_isPermanentSpell && part.ZoneChangeCount == _zoneChanges + 1));
    }

    /// <summary>Who is dealt damage instead of whoever would be dealt it (614.9).</summary>
    internal sealed class DamageTaker
    {
        private readonly Func<EffectContext, DamagePart, GameTarget, GameTarget> _find;
        private readonly bool _dependsOnDamage;

        /// <param name="text">What the card says.</param>
        /// <param name="find">Gets the damage and who would be dealt it.</param>
        public DamageTaker(string text, Func<DamagePart, GameTarget, GameTarget> find) : this(text, (_, part, harmed) => find(part, harmed)) => _dependsOnDamage = true;

        private DamageTaker(string text, Func<EffectContext, DamagePart, GameTarget, GameTarget> find) => (Text, _find) = (text, find);

        public string Text { get; }

        public static DamageTaker Of(CardSet cards) => new DamageTaker(cards.Text, (c, _, __) => cards.Find(c).Select(o => GameTarget.Card(o.InstanceId)).FirstOrDefault());
        public static DamageTaker Of(PlayerSet players) => new DamageTaker(players.Text, (c, _, __) => players.Find(c).Select(p => GameTarget.Player(p.PlayerId)).FirstOrDefault());

        /// <param name="index">Which target of the spell or ability.</param>
        public static DamageTaker OfTarget(int index) => new DamageTaker("target " + (index + 1), (c, _, __) => c.Targets[index]);

        /// <summary>None when there is nobody.</summary>
        public GameTarget Find(EffectContext context, DamagePart part, GameTarget harmed) => _find(context, part, harmed);

        /// <summary>
        /// For an effect that lasts: who it is now, and still is when the target is no longer legal. A permanent that has left and come back is another
        /// one. Null when there is nobody.
        /// </summary>
        public DamageTaker Fix(EffectContext context)
        {
            if (_dependsOnDamage) return this;
            var taker = _find(context, null, GameTarget.None);
            if (taker.IsNone) return null;
            if (!(taker.CardId is int id)) return new DamageTaker(Text, (_, __, ___) => taker);
            var card = context.State.GetCard(id);
            var zoneChanges = card.ZoneChangeCount;
            return new DamageTaker(Text, (_, __, ___) => card.ZoneChangeCount == zoneChanges ? taker : GameTarget.None);
        }
    }
}

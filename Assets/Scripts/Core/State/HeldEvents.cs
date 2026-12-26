using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>
    /// Something that is about to happen, while somebody still has to decide about it. Nothing of it has happened yet, so that all of it can
    /// happen at the same moment. Whatever comes after it waits, see <see cref="GameState.IsMoveOpen"/>.
    /// </summary>
    internal abstract class HeldEvent
    {
        private readonly IReadOnlyList<(CardInstance Card, int ZoneChangeCount)> _cards;

        protected HeldEvent(IEnumerable<CardInstance> cards, object moment)
        {
            _cards = cards.Distinct().Select(c => (c, c.ZoneChangeCount)).ToList();
            Moment = moment ?? new object();
        }

        /// <summary>The same for everything that happens together, for "whenever one or more ...".</summary>
        public object Moment { get; }

        /// <summary>Those that are still the same objects as when it began. A token that has left the battlefield goes nowhere any more (111.8).</summary>
        public List<CardInstance> FindCards() => _cards.Where(c => c.Card.ZoneChangeCount == c.ZoneChangeCount && !c.Card.HasLeftGame && !(c.Card.IsToken && c.Card.Game.StrayTokens.Contains(c.Card))).Select(c => c.Card).ToList();

        public bool Contains(CardInstance card) => _cards.Any(c => c.Card == card && c.ZoneChangeCount == card.ZoneChangeCount);
    }

    /// <summary>Cards that go to another zone at the same moment.</summary>
    internal sealed class CardMove : HeldEvent
    {
        public CardMove(IEnumerable<CardInstance> cards, ZoneType destination, object moment = null) : base(cards, moment)
        {
            Destination = destination;
        }

        public ZoneType Destination { get; }

        /// <summary>For libraries: all of them go to the bottom.</summary>
        public bool ToBottom { get; set; }

        /// <summary>For libraries: these go to the bottom, and the others on top. Null for none.</summary>
        public IReadOnlyCollection<CardInstance> Under { get; set; }

        /// <summary>For libraries: nobody may arrange them.</summary>
        public bool IsInOrder { get; set; }

        /// <summary>For libraries: how many cards lie on top of it afterwards, for "third from the top".</summary>
        public int CardsAbove { get; set; }

        /// <summary>Why the cards move, for "destroyed this way" and the like. Madness only counts for those that are discarded.</summary>
        public MoveCause Cause { get; set; }
        public bool IsDiscard => Cause == MoveCause.Discarded;

        /// <summary>The spell that has just resolved, when it is the card that moves, for what happens to it "as it resolves". Null for all others.</summary>
        public StackItem Resolved { get; set; }

        /// <summary>What follows as soon as the cards have moved, before anything else happens. Null for nothing.</summary>
        public Action WhenDone { get; set; }

        /// <summary>For the battlefield and the stack: the face that is up, and who controls it if that is not its owner.</summary>
        public int FaceIndex { get; set; }

        public int? ControllerId { get; set; }

        // What has been decided so far.

        /// <summary>What goes on top of a library instead of into a graveyard, the topmost card last.</summary>
        public List<CardInstance> OnTop { get; } = new List<CardInstance>();

        /// <summary>The players who want to put no more cards on a library.</summary>
        public List<int> Done { get; } = new List<int>();

        /// <summary>Which of several things happens to a card instead of going to a graveyard, by what makes it different from the others.</summary>
        public Dictionary<CardInstance, object> Chosen { get; } = new Dictionary<CardInstance, object>();

        /// <summary>For commanders on their way to a hand or library: whether they go to the command zone instead.</summary>
        public Dictionary<CardInstance, bool> ToCommandZone { get; } = new Dictionary<CardInstance, bool>();

        /// <summary>Whose library is shuffled right afterwards.</summary>
        public HashSet<int> Shuffled { get; } = new HashSet<int>();
    }

    /// <summary>Permanents that would be destroyed by an effect at the same moment.</summary>
    internal sealed class Destruction : HeldEvent
    {
        public Destruction(IEnumerable<CardInstance> cards, bool canRegenerate, object moment = null) : base(cards, moment)
        {
            CanRegenerate = canRegenerate;
        }

        public bool CanRegenerate { get; }

        /// <summary>For permanents that more than one thing can save: which one does.</summary>
        public Dictionary<CardInstance, Substitute> Chosen { get; } = new Dictionary<CardInstance, Substitute>();
    }

    /// <summary>Damage that is dealt at the same moment.</summary>
    internal sealed class HeldDamage : HeldEvent
    {
        public HeldDamage(IEnumerable<DamagePart> parts, bool isCombat, object moment = null) : base(Array.Empty<CardInstance>(), moment)
        {
            Parts = parts.ToList();
            IsCombat = isCombat;
        }

        public List<DamagePart> Parts { get; }
        public bool IsCombat { get; }

        /// <summary>How much of it was dealt, for whoever waits for that.</summary>
        public DealtDamage Dealt { get; } = new DealtDamage();

        // What has been decided so far.

        /// <summary>The damage that a shield is used for before any other.</summary>
        public DamagePart Next { get; set; }

        /// <summary>What somebody is dividing among the damage of several sources. Null most of the time.</summary>
        public DividedShield Divided { get; set; }

        /// <summary>What has prevented or redirected all damage that would be dealt to somebody.</summary>
        public HashSet<(GameTarget Target, object By)> Ends { get; } = new HashSet<(GameTarget, object)>();

        /// <summary>What was prevented, for abilities that do something else then.</summary>
        public List<PreventedDamage> Prevented { get; } = new List<PreventedDamage>();

        /// <summary>Permanents that lose a shield counter.</summary>
        public HashSet<CardInstance> Shielded { get; } = new HashSet<CardInstance>();

        /// <summary>What counts only for "the next 3 damage" or "the next time", and was needed for this.</summary>
        public HashSet<DamageShield> Shields { get; } = new HashSet<DamageShield>();

        /// <summary>What everybody reads as soon as it happens.</summary>
        public List<string> Log { get; } = new List<string>();
    }

    /// <summary>What one source would deal to one player or permanent.</summary>
    internal sealed class DamagePart
    {
        public DamagePart(CardInstance source, GameTarget target, int amount, CardSnapshot lastKnown = null, IEnumerable<object> changed = null)
        {
            (Source, Target, Amount, LastKnown) = (source, target, amount, lastKnown);
            Changed = new HashSet<object>(changed ?? Array.Empty<object>());
        }

        public CardInstance Source { get; }

        /// <summary>The source as it last was, if it has left the battlefield since. Its keywords still count.</summary>
        public CardSnapshot LastKnown { get; }
        public IReadOnlyList<string> Keywords => LastKnown?.Keywords ?? Source.Effective.Keywords;

        /// <summary>Whose source it is, or was.</summary>
        public int ControllerId => LastKnown?.ControllerId ?? Source.ControllerId;
        public int ZoneChangeCount => LastKnown?.ZoneChangeCount ?? Source.ZoneChangeCount;

        /// <summary>What is gone counts as it last was (608.2h).</summary>
        public bool Fits(CardFilter sources, EffectContext context) => LastKnown == null ? sources.Matches(Source, context) : sources.MatchesSnapshot(LastKnown, context);

        // These two change until everything is decided.
        public GameTarget Target { get; set; }
        public int Amount { get; set; }
        public bool IsDecided { get; set; }

        /// <summary>What has changed it. Each effect does that only once (614.5).</summary>
        public HashSet<object> Changed { get; }

        /// <summary>How much of a shield is used for it, if somebody has divided that.</summary>
        public Dictionary<DamageShield, int> Shares { get; } = new Dictionary<DamageShield, int>();
    }

    /// <summary>"The next 3 damage", while a player divides it among the damage of several sources (615.7).</summary>
    internal sealed class DividedShield
    {
        public DividedShield(DamageShield shield, IReadOnlyList<DamagePart> parts, CardInstance by, string what) => (Shield, Parts, By, What) = (shield, parts, by, what);

        public DamageShield Shield { get; }
        public IReadOnlyList<DamagePart> Parts { get; }

        /// <summary>The card that says so.</summary>
        public CardInstance By { get; }

        /// <summary>What becomes of the damage, after the amount: "of this damage is prevented".</summary>
        public string What { get; }
    }

    /// <summary>Damage that one effect prevented, or that it would have prevented if that were possible.</summary>
    internal sealed class PreventedDamage
    {
        public PreventedDamage(ActiveStatic by, object key, DamagePart part, GameTarget target, int amount, int really)
        {
            (By, Key, Part, Target, Amount, Really) = (by, key, part, target, amount, really);
        }

        /// <summary>The ability or effect that did it. Without one for protection and for shield counters.</summary>
        public ActiveStatic By { get; }

        /// <summary>The same for everything that one effect prevents.</summary>
        public object Key { get; }

        /// <summary>What would have been dealt.</summary>
        public DamagePart Part { get; }
        public GameTarget Target { get; }

        /// <summary>What the rest of the effect is about.</summary>
        public int Amount { get; }
        public int Really { get; }
    }

    /// <summary>What a permanent loses instead of being destroyed.</summary>
    internal sealed class Substitute
    {
        /// <summary>The shield that it got by "regenerate it".</summary>
        public static readonly Substitute Regeneration = new Substitute(null);

        /// <summary>A shield counter. It only helps against effects (122.1c).</summary>
        public static readonly Substitute ShieldCounter = new Substitute(null);

        /// <param name="umbra">The Aura with umbra armor that is destroyed instead, or null for the two above.</param>
        public Substitute(CardInstance umbra) => Umbra = umbra;

        /// <param name="source">The ability that says so.</param>
        /// <param name="counters">The kind of counters of which the permanent loses all.</param>
        public Substitute(ActiveStatic source, string counters)
        {
            Source = source;
            Counters = counters;
        }

        public CardInstance Umbra { get; }

        /// <summary>For "instead remove all +1/+1 counters from it and all damage already dealt to it is healed". Null for the others.</summary>
        public ActiveStatic Source { get; }
        public string Counters { get; }
    }
}

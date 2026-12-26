using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>Something that a spell, ability or attack points at: a player or a card.</summary>
    public readonly struct GameTarget : IEquatable<GameTarget>
    {
        private GameTarget(int? playerId, int? cardId, int? abilityId = null)
        {
            PlayerId = playerId;
            CardId = cardId;
            AbilityId = abilityId;
        }

        public int? PlayerId { get; }
        public int? CardId { get; }

        /// <summary>The <see cref="StackItem.Id"/> of an ability on the stack. Spells are cards.</summary>
        public int? AbilityId { get; }

        /// <summary>For "up to one target" that was not used, and for targets that have become illegal.</summary>
        public static GameTarget None => default;
        public bool IsNone => PlayerId == null && CardId == null && AbilityId == null;

        public static GameTarget Player(int playerId) => new GameTarget(playerId, null);
        public static GameTarget Card(int cardId) => new GameTarget(null, cardId);
        public static GameTarget Ability(int stackItemId) => new GameTarget(null, null, stackItemId);

        public bool Equals(GameTarget other) => PlayerId == other.PlayerId && CardId == other.CardId && AbilityId == other.AbilityId;
        public override bool Equals(object obj) => obj is GameTarget other && Equals(other);
        public override int GetHashCode() => ((PlayerId ?? -1) * 397 ^ (CardId ?? -1)) * 397 ^ (AbilityId ?? -1);
        public static bool operator ==(GameTarget left, GameTarget right) => left.Equals(right);
        public static bool operator !=(GameTarget left, GameTarget right) => !left.Equals(right);
    }

    public enum StackItemKind { Spell, Ability }

    /// <summary>A spell or ability waiting to resolve.</summary>
    public sealed class StackItem
    {
        internal StackItem(int id, StackItemKind kind, int controllerId, CardInstance source, Ability ability = null)
        {
            Id = id;
            Kind = kind;
            OriginalControllerId = controllerId;
            SourceCardId = source.InstanceId;
            Name = source.Name;
            Ability = ability;
        }

        public int Id { get; }
        public StackItemKind Kind { get; }
        public int ControllerId => TakenBy.Count > 0 ? TakenBy[TakenBy.Count - 1] : OriginalControllerId;

        /// <summary>Who put it on the stack. That player also controls the permanent it becomes by default (110.2b).</summary>
        internal int OriginalControllerId { get; }

        /// <summary>The players to whom effects gave control of it, the latest last. When one of them leaves the game, that effect ends (800.4a).</summary>
        internal List<int> TakenBy { get; } = new List<int>();

        /// <summary>For "if you cast it". A copy was not cast, and whoever has only gained control of a spell did not cast it either.</summary>
        internal bool IsCastBy(int playerId) => Kind == StackItemKind.Spell && !IsCopy && OriginalControllerId == playerId;

        /// <summary>For "if you cast it from your hand".</summary>
        internal bool IsFromHandOf(int playerId) => IsCastBy(playerId) && CastFrom == ZoneType.Hand;

        /// <summary>For a spell that has left the stack: what it was there, because it can still be copied (707.10). Null while it is there.</summary>
        internal (int FaceIndex, string ChosenType)? LastLooks { get; set; }

        /// <summary>The spell itself, or the card the ability came from.</summary>
        public int SourceCardId { get; }

        /// <summary>A copy of a spell or ability was not cast or activated.</summary>
        public bool IsCopy { get; internal set; }

        /// <summary>The name of the source.</summary>
        public string Name { get; }

        /// <summary>What it does. Null for permanent spells and for cards the engine does not know.</summary>
        public Ability Ability { get; private set; }

        /// <summary>For what a mana ability does besides adding mana: which one it is. It has no <see cref="Ability"/>, because it never was on the stack.</summary>
        internal object ManaAbility { get; set; }

        /// <summary>For an ability that its source only has because of another card: that card.</summary>
        internal (int CardId, int ZoneChanges)? Origin => Memory?.Origin ?? SourceSnapshot?.Looks.FindOrigin(Ability);

        /// <summary>See <see cref="Cards.Ability.Giver"/>.</summary>
        internal (int CardId, int ZoneChanges)? Giver => Memory?.Giver ?? Ability?.Giver;

        /// <summary>One per target in the chosen modes, in order.</summary>
        public IReadOnlyList<GameTarget> Targets { get; internal set; } = Array.Empty<GameTarget>();

        /// <summary>
        /// For divided damage and counters: how much each of the <see cref="Targets"/> gets. It was announced together with them
        /// (601.2d), so what an illegal target would have got is lost. Empty when nothing is divided.
        /// </summary>
        public IReadOnlyList<int> Shares { get; internal set; } = Array.Empty<int>();

        /// <summary>The positions of the chosen modes in <see cref="Cards.Ability.Modes"/>.</summary>
        public IReadOnlyList<int> Modes { get; internal set; } = Array.Empty<int>();

        /// <summary>The opponent who has chosen them, or null when the controller did (700.2e).</summary>
        internal int? ModeChooserId { get; set; }

        /// <summary>The value chosen for {X}.</summary>
        public int X { get; internal set; }

        /// <summary>For "the greatest power among creatures you controlled as you cast this spell": what it was then. Copies keep it.</summary>
        internal int Noted { get; set; }

        /// <summary>The name of the alternative or optional cost that was used, such as "Overload", or null.</summary>
        public string CastingOption { get; internal set; }

        /// <summary>The opponent who was promised the gift, which is part of casting the spell (rule 702.174a). Null without a gift.</summary>
        public int? GiftedPlayerId { get; internal set; }

        /// <summary>For assist: the other player who has paid for some of the spell, or null.</summary>
        public int? AssistantId { get; internal set; }

        /// <summary>The abilities that came with the way it was cast, when something else gave that to it.</summary>
        internal Cards.CardBehavior Given { get; set; }
        public IReadOnlyList<ManaType> ManaSpent { get; internal set; } = Array.Empty<ManaType>();

        /// <summary>The same mana, with where it came from.</summary>
        internal IReadOnlyList<ManaUnit> Payment { get; set; } = Array.Empty<ManaUnit>();

        /// <summary>How much of <see cref="ManaSpent"/> came from Treasures.</summary>
        internal int TreasureMana { get; set; }
        internal int ArtifactMana { get; set; }
        internal IReadOnlyList<(CardInstance Card, int ZoneChangeCount)> Convokers { get; set; } = Array.Empty<(CardInstance, int)>();
        public int CommanderTaxPaid { get; internal set; }

        /// <summary>Stands for the hand of another player, which is none of the places that cards ask for with "your hand". Nothing is cast from the stack.</summary>
        internal const ZoneType HandOfAnother = ZoneType.Stack;

        /// <summary>The zone a spell was cast from, or <see cref="HandOfAnother"/>. Null for copies and abilities.</summary>
        public ZoneType? CastFrom { get; internal set; }

        /// <summary>Set by the mana that was spent on it, as from Cavern of Souls.</summary>
        public bool CannotBeCountered { get; internal set; }

        /// <summary>For "the damage can't be prevented": the damage that its source deals because of it at the moment.</summary>
        internal bool DamageIsSure { get; set; }

        /// <summary>Whether a sorcery could have been cast at that moment.</summary>
        internal bool WasSorceryTime { get; set; }

        /// <summary>What the mana that paid for it gives the permanent, such as haste.</summary>
        internal IReadOnlyList<ManaGift> ManaGifts { get; set; } = System.Array.Empty<ManaGift>();

        /// <summary>What set off a triggered ability, otherwise null.</summary>
        public TriggerEvent Trigger { get; internal set; }

        /// <summary>The source as it was when an ability was put on the stack.</summary>
        internal CardSnapshot SourceSnapshot { get; set; }

        /// <summary>The source as it is now, or as it was when it left (113.7a).</summary>
        internal CardSnapshot FindSource(GameState state)
        {
            var card = state.GetCard(SourceCardId);
            if (SourceSnapshot == null || SourceSnapshot.ZoneChangeCount == card.ZoneChangeCount) return new CardSnapshot(card);
            return card.LastKnown?.ZoneChangeCount == SourceSnapshot.ZoneChangeCount ? card.LastKnown : SourceSnapshot;
        }

        /// <summary>How often each targeted card had changed zones, because a card that has moved is a new object.</summary>
        internal IReadOnlyList<int> TargetZoneChanges { get; set; } = Array.Empty<int>();

        /// <summary>Set while it resolves: the targets, with GameTarget.None in place of illegal ones.</summary>
        internal IReadOnlyList<GameTarget> LegalTargets { get; set; } = Array.Empty<GameTarget>();

        /// <summary>The target specifications of the chosen modes, in the same order as <see cref="Targets"/>.</summary>
        internal IReadOnlyList<TargetSpec> TargetSpecs { get; set; } = Array.Empty<TargetSpec>();

        /// <summary>For a delayed triggered ability: what the effect that set it up was about. Otherwise null.</summary>
        internal EffectMemory Memory { get; set; }

        /// <summary>What <see cref="CardBehavior.AsCast"/> was when this spell was cast. A copy was not cast.</summary>
        internal IReadOnlyList<int> AsCast { get; set; } = Array.Empty<int>();

        /// <summary>What was sacrificed, discarded, exiled and so on to pay for it, as it was before that.</summary>
        internal IReadOnlyList<(CostKind Kind, CardSnapshot Card)> PaidCards { get; set; } = Array.Empty<(CostKind, CardSnapshot)>();

        /// <summary>How often extra costs such as multikicker and replicate were paid, by their names. Null when nothing like that was.</summary>
        internal IReadOnlyDictionary<string, int> TimesPaid { get; set; }

        /// <summary>For compleated: for how many Phyrexian symbols life was paid.</summary>
        internal int PhyrexianPaidWithLife { get; set; }

        /// <summary>After its text has changed, a spell does and targets what is written now. What was chosen for it stays.</summary>
        internal void ReadAgain(Cards.CardBehavior before, Cards.CardBehavior after)
        {
            if (Ability == null) TargetSpecs = after.Enchant == null ? TargetSpecs : new[] { after.Enchant };
            else if (Ability == before.Spell && after.Spell?.Modes.Count == before.Spell.Modes.Count) (Ability, TargetSpecs) = (after.Spell, after.Spell.FindTargets(Modes));
        }

        /// <summary>What the stack shows: the card's name, and the text of an ability.</summary>
        public string Describe() => Kind == StackItemKind.Spell || Ability == null
            ? Name + (X > 0 ? $" (X = {X})" : "") + (CastingOption == null || CastingOption == Cards.FaceDown.Option ? "" : $" ({CastingOption})")
            : $"{Name}: {(Ability.IsModal ? ListModes() : Ability.Text)}";

        /// <summary>
        /// What was chosen for a spell with modes, which everybody is told as it is cast (601.2b). Empty for all others. <see cref="Describe"/> has it for abilities.
        /// </summary>
        public string DescribeModes() => Kind == StackItemKind.Spell && Ability?.IsModal == true ? ListModes() : "";

        private string ListModes() => string.Join(" ", Modes.GroupBy(m => m).Select(g => Ability.Modes[g.Key].Text + (g.Count() == 1 ? "" : $" ({g.Count()} times)")));
    }

    /// <summary>Something that happened and may set off triggered abilities.</summary>
    public sealed class TriggerEvent
    {
        private StackItem _item;

        internal TriggerEvent(TriggerType type)
        {
            Type = type;
        }

        public TriggerType Type { get; }

        /// <summary>The card it happened to, or the source of damage.</summary>
        public CardInstance Card { get; internal set; }

        /// <summary>How much of the damage was more than it took to destroy the card.</summary>
        internal int Excess { get; set; }

        /// <summary>The card as it was at that moment, because it may have left the battlefield.</summary>
        public CardSnapshot Snapshot { get; internal set; }

        /// <summary>Whether it happened to this very card, and not to what it was before it went somewhere else (400.7).</summary>
        internal bool IsAbout(CardInstance card) => Card == card && Snapshot?.ZoneChangeCount == card.ZoneChangeCount;

        /// <summary>Whether both happened to the same object, and not to what a card was before and after it went somewhere else (400.7).</summary>
        internal bool IsAboutSame(TriggerEvent other) => Card == other.Card && Snapshot?.ZoneChangeCount == other.Snapshot?.ZoneChangeCount;

        /// <summary>
        /// Whether the card is still where the event left it (400.7). For what leaves the battlefield, the event remembers the
        /// card as it was right before that.
        /// </summary>
        internal bool IsCardStillThere => Card != null && Snapshot != null && Card.ZoneChangeCount ==
            Snapshot.ZoneChangeCount + (Type == TriggerType.Dies || Type == TriggerType.LeavesBattlefield || Type == TriggerType.Sacrificed ? 1 : 0);

        /// <summary>Whose step it is, or who cast, drew, gained life, attacked or was dealt damage.</summary>
        public int? PlayerId { get; internal set; }
        public int Amount { get; internal set; }

        /// <summary>For damage: true for all that the source dealt, or the permanent was dealt, at that moment, and false for the part of one target or source.</summary>
        internal bool IsAllDamage { get; set; }

        /// <summary>For permanents that leave the battlefield: whether they died.</summary>
        internal bool IsDeath { get; set; }

        /// <summary>For damage and attacks.</summary>
        internal bool IsToPlaneswalker { get; set; }
        internal bool IsCombatDamage { get; set; }

        /// <summary>For permanents that leave the battlefield: where they go.</summary>
        internal ZoneType? MovesTo { get; set; }

        /// <summary>For cards put into a graveyard, lands that were played, and permanents that entered: where they were.</summary>
        internal ZoneType? CameFrom { get; set; }

        /// <summary>For a permanent that entered: whether it is a land that a player played.</summary>
        internal bool IsPlayed { get; set; }

        /// <summary>For a card that was drawn. It is not <see cref="Card"/>, because the others may not know which one it is.</summary>
        internal CardInstance Drawn { get; set; }

        /// <summary>For a discarded card that went into a library instead, where nobody saw which card it is. So it has no name and no type (701.9c).</summary>
        internal bool IsUnknown { get; set; }

        /// <summary>For a permanent that is dealt damage: what dealt it. For a creature that is blocked: the blocker. Other events say what it is for them.</summary>
        internal CardInstance Source { get; set; }

        /// <summary>The same as it was at that moment. A source of damage that was gone by then counts as it was when it left (113.7a).</summary>
        internal CardSnapshot SourceThen { get; set; }

        /// <summary>Whether <see cref="Source"/> has not gone somewhere since (400.7).</summary>
        internal bool IsSourceStillThere => Source != null && SourceThen?.ZoneChangeCount == Source.ZoneChangeCount;

        /// <summary>For a permanent that is dealt damage outside of combat: the spell or ability that did it.</summary>
        internal StackItem SourceItem { get; set; }

        /// <summary>For BecomesTapped: the creature was tapped because it was declared as an attacker, and not by a cost or an effect.</summary>
        internal bool IsByAttacking { get; set; }

        /// <summary>For counters: who put them there, which need not be the controller of the permanent.</summary>
        internal int? DoneBy { get; set; }

        /// <summary>For PlayerBecomesTarget: which player. The other one is who aims at them.</summary>
        internal int? DoneTo { get; set; }

        /// <summary>For SpendsMana: how much the player has spent this turn, with this.</summary>
        internal int Total { get; set; }

        /// <summary>For the door of a Room: the name of the half that was unlocked.</summary>
        internal string Door { get; set; }

        /// <summary>For UnlocksDoor: whether both halves are unlocked now.</summary>
        internal bool IsFullyUnlocked { get; set; }

        /// <summary>For cards put into a graveyard: whether they were permanents, and so died.</summary>
        internal bool IsFromBattlefield { get; set; }

        /// <summary>For combat damage that was dealt to a battle.</summary>
        public bool IsToBattle { get; internal set; }
        public string CounterType { get; internal set; }

        /// <summary>The spell that was cast, or the spell or ability that targets the card.</summary>
        public StackItem Item
        {
            get => _item;
            internal set => (_item, Targets) = (value, value?.Targets.ToList());
        }

        /// <summary>For ActivatesManaAbility, which has no item: the <see cref="ManaOption"/>, or the ability when it is written as one.</summary>
        internal object ManaAbility { get; set; }

        /// <summary>What <see cref="Item"/> had as targets at that moment. It may have others by now.</summary>
        internal IReadOnlyList<GameTarget> Targets { get; private set; }

        /// <summary>For ChapterReached.</summary>
        public int Chapter { get; internal set; }

        /// <summary>The same for everything that happened at the same moment, for "whenever one or more ...".</summary>
        internal object Moment { get; set; }

        /// <summary>For CounterPlaced: the creature's own ability that did it, if that is a keyword, such as evolve or training.</summary>
        internal string ByKeyword { get; set; }

        /// <summary>For RollsDie.</summary>
        internal Effects.DieRoll Die { get; set; }

        /// <summary>For CausesTrigger: what the permanent did that set off its own ability.</summary>
        internal TriggerType? Cause { get; set; }

        /// <summary>For LeavesBattlefield: who is activating a craft ability at that moment, or null.</summary>
        internal int? CrafterId { get; set; }

        /// <summary>For FinishesVoting: who voted for what.</summary>
        internal IReadOnlyList<(int PlayerId, int Choice)> Votes { get; set; }

        /// <summary>For Bends: "air", "earth", "fire" or "water".</summary>
        internal string Element { get; set; }

        /// <summary>For TapsForMana: what came from the permanent.</summary>
        internal IReadOnlyList<ManaType> Produced { get; set; } = Array.Empty<ManaType>();

        /// <summary>For DrawsCard: the first card that the player draws in their own draw step.</summary>
        internal bool IsFirstInDrawStep { get; set; }
    }

    /// <summary>A triggered ability that has not been put on the stack yet.</summary>
    internal sealed class PendingTrigger
    {
        public PendingTrigger(TriggeredAbility ability, CardInstance source, int controllerId, TriggerEvent triggerEvent)
        {
            Ability = ability;
            Source = source;
            ControllerId = controllerId;
            Event = triggerEvent;
            SourceSnapshot = new CardSnapshot(source);
        }

        public TriggeredAbility Ability { get; }
        public CardInstance Source { get; }
        public CardSnapshot SourceSnapshot { get; set; }
        public int ControllerId { get; }
        public TriggerEvent Event { get; }

        /// <summary>See <see cref="StackItem.Memory"/>.</summary>
        public EffectMemory Memory { get; set; }

        /// <summary>Set for all abilities that go on the stack in the same round. Later ones go on top of them.</summary>
        public bool IsBeingPutOnStack { get; set; }
    }
}

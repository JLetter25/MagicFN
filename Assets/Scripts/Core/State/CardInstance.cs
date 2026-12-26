using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
    public static class CounterType
    {
        public const string PlusOnePlusOne = "+1/+1";
        public const string MinusOneMinusOne = "-1/-1";
        public const string Loyalty = "loyalty";

        /// <summary>Removed instead of untapping the permanent.</summary>
        public const string Stun = "stun";

        /// <summary>For battles.</summary>
        public const string Defense = "defense";

        /// <summary>For Sagas.</summary>
        public const string Lore = "lore";

        /// <summary>For suspend, impending and vanishing.</summary>
        public const string Time = "time";
        public const string Charge = "charge";

        /// <summary>For cards that level up.</summary>
        public const string Level = "level";

        // For players.
        public const string Energy = "energy";
        public const string Experience = "experience";
        public const string Rad = "rad";

        /// <summary>One of these is removed instead of damage, or instead of being destroyed by an effect.</summary>
        public const string Shield = "shield";

        /// <summary>The permanent is exiled instead of being put into a graveyard.</summary>
        public const string Finality = "finality";

        /// <summary>On an Equipment. Each gives +1/+0 to the creature it is attached to (122.1j).</summary>
        public const string Hone = "hone";

        /// <summary>What the player who controls a permanent has reason to want few of, apart from those that make it smaller.</summary>
        internal static readonly IReadOnlyList<string> Unwanted = new[] { Stun, "age", "ice", "slumber", "incarnation" };
    }

    /// <summary>One physical card or token in a game. Two copies of the same card are two instances.</summary>
    /// <remarks>
    /// <see cref="InstanceId"/> stays the same for the whole game, because commander tax and commander
    /// damage follow the card between zones. By the rules a card that changes zones becomes a new object,
    /// so anything that must notice this, such as targets, should also compare <see cref="ZoneChangeCount"/>.
    /// </remarks>
    public sealed class CardInstance
    {
        private readonly GameState _state;
        private int? _protectorId;
        private readonly Dictionary<string, int> _counters = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _keywordCounterTimestamps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _grantedKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<object> _usedThisTurn = new HashSet<object>();
        private readonly Dictionary<object, int> _exhausted = new Dictionary<object, int>();
        private Characteristics _effective;
        private int _effectiveVersion = -1;
        private ZoneType _zone;
        private int _controllerId;
        private bool _isTapped;
        private int _currentFaceIndex;
        private int? _attachedToId;
        private int? _attachedToPlayerId;
        private CardCharacteristics _copiedFace;
        private string _chosenType;

        internal CardInstance(GameState state, int instanceId, CardDefinition definition, int ownerId, bool isCommander, bool isToken)
        {
            _state = state;
            TopPart = this;
            InstanceId = instanceId;
            Definition = definition;
            OwnerId = ownerId;
            _controllerId = ownerId;
            _isCommander = isCommander;
            _isToken = isToken;
        }

        public int InstanceId { get; }
        public CardDefinition Definition { get; }

        /// <summary>The faces of the card. A token or the copy of a spell that was made with exceptions, such as "except it's 1/1", has others than its card.</summary>
        internal FaceSet OwnFaces { get => _ownFaces ?? FaceSet.Of(Definition); set => Change(ref _ownFaces, value); }
        private FaceSet _ownFaces;
        public int OwnerId { get; }

        /// <summary>A merged permanent is also a commander when one of its cards is (903.3d).</summary>
        public bool IsCommander => CommanderPart != null;

        /// <summary>A merged permanent is a token when the one on top is (731.2c).</summary>
        public bool IsToken => (TopPart == this ? this : TopPart)._isToken;
        private readonly bool _isCommander;
        private readonly bool _isToken;

        /// <summary>For mutate: the other cards that this permanent consists of, from the one on top to the lowest.</summary>
        public IReadOnlyList<CardInstance> MergedCards => _mergedCards;
        private readonly List<CardInstance> _mergedCards = new List<CardInstance>();

        /// <summary>The card that is on top, whose name, types, size and picture count. The permanent itself, unless something mutated over it.</summary>
        public CardInstance TopPart { get; private set; }

        /// <summary>The card of a merged permanent that is a commander: itself, another one, or null.</summary>
        internal CardInstance CommanderPart => _isCommander ? this : _mergedCards.FirstOrDefault(c => c._isCommander);

        /// <summary>The card whose picture stands for this one, and its side. A copy looks like what it copies, and a merged creature like the card on top.</summary>
        public (CardDefinition Card, int Side) Picture => IsFaceDown ? (Definition, 0) : CopiedFace?.Faces is FaceSet copied ? (copied.Card, CopiedFace.Index)
            : TopPart == this ? (Definition, CurrentFaceIndex) : (TopPart.Definition, 0);

        /// <summary>For "the number of times this creature has mutated".</summary>
        public int TimesMutated { get; private set; }

        /// <summary>The cards that were exiled as parts of the same permanent. What returns this one returns them as well (731.3).</summary>
        internal IReadOnlyList<(CardInstance Card, int ZoneChanges)> ExiledWith { get; set; } = Array.Empty<(CardInstance, int)>();

        /// <summary>What two cards have become by melding, or null. The other card is one of <see cref="MergedCards"/>.</summary>
        public CardDefinition MeldedAs { get; private set; }

        internal void MeldWith(CardInstance card, CardDefinition result)
        {
            _mergedCards.Add(card);
            MeldedAs = result;
            _state.Touch();
        }

        internal void MergeWith(CardInstance card, bool isOnTop)
        {
            if (isOnTop) _mergedCards.Insert(0, card);
            else _mergedCards.Add(card);
            if (isOnTop) TopPart = card;
            TimesMutated++;
            _state.Touch();
        }

        /// <summary>An emblem only has abilities. It stays in the command zone for the rest of the game.</summary>
        public bool IsEmblem { get; internal set; }

        /// <summary>For something that a player may do "until end of turn, any time you could activate a mana ability": it lies there like an emblem, and is gone with the turn.</summary>
        internal bool IsOnlyThisTurn { get; set; }

        /// <summary>The permanents that its own abilities have put onto the battlefield, as they were then, for "the creature put onto the battlefield with ~".</summary>
        internal List<(int CardId, int ZoneChanges)> HasPutOntoBattlefield { get; } = new List<(int CardId, int ZoneChanges)>();

        /// <summary>What its own abilities have assimilated, for "the Borg assimilated with ~" (701.72c).</summary>
        internal List<(int CardId, int ZoneChanges)> HasAssimilated { get; } = new List<(int CardId, int ZoneChanges)>();

        /// <summary>For the companion of a deck. It lies in the command zone until its player puts it into their hand.</summary>
        public bool IsCompanion { get; internal set; }
        internal GameState Game => _state;

        // Everything that can change what permanents look like tells the game about it.
        public int ControllerId { get => _controllerId; internal set => Change(ref _controllerId, value); }
        public ZoneType Zone { get => _zone; internal set => Change(ref _zone, value); }
        public bool IsTapped { get => _isTapped; internal set => Change(ref _isTapped, value); }
        public int CurrentFaceIndex { get => _currentFaceIndex; internal set => Change(ref _currentFaceIndex, value); }

        /// <summary>For Auras and Equipment: the permanent it is attached to.</summary>
        public int? AttachedToId { get => _attachedToId; internal set => Change(ref _attachedToId, value); }

        /// <summary>For Curses: the player it is attached to.</summary>
        public int? AttachedToPlayerId { get => _attachedToPlayerId; internal set => Change(ref _attachedToPlayerId, value); }

        /// <summary>The creature type that was chosen as it entered, or null.</summary>
        public string ChosenType { get => _chosenType; internal set => Change(ref _chosenType, value); }

        public int ZoneChangeCount { get; internal set; }

        /// <summary>True once the owner has lost, or a token has ceased to exist. The card is then in no zone at all.</summary>
        public bool HasLeftGame { get; internal set; }

        /// <summary>For a permanent that is phased out: how that happened. Otherwise null.</summary>
        internal PhasedStatus Phased { get; set; }

        /// <summary>True until the controller starts a turn with this permanent. It only restricts creatures.</summary>
        public bool SummoningSickness { get; internal set; }
        public int DamageMarked { get; internal set; }

        /// <summary>The toughness without the damage of this turn. An indestructible creature can have none left.</summary>
        public int ToughnessLeft => DamageMarked == 0 ? Toughness : Math.Max(Math.Min(0, Toughness), Toughness - DamageMarked);

        /// <summary>Whether it is exiled face down. Only somebody it is known to may be shown which card it is.</summary>
        public bool IsHidden
        {
            get => _isHidden;
            internal set
            {
                _isHidden = value;
                _viewers.Clear();
            }
        }
        private bool _isHidden;
        private readonly HashSet<int> _viewers = new HashSet<int>();

        /// <summary>For a card that is exiled face down: this player may look at it from now on, also when what allowed it has ended (406.3).</summary>
        internal void ShowTo(int playerId)
        {
            if (IsHidden) _viewers.Add(playerId);
        }

        /// <summary>False when it is exiled face down and this player was never allowed to look at it. Whoever may play it may also look at it.</summary>
        public bool IsKnownTo(int playerId) => IsOpenTo(playerId) || _state.Players.Any(p => p.PlayerId != playerId && _state.GetDecider(p.PlayerId) == playerId && IsOpenTo(p.PlayerId));

        /// <summary>The same without what a player sees because they control another player (724.4).</summary>
        private bool IsOpenTo(int playerId) => IsFaceDown ? ControllerId == playerId || _state.IsGameOver : !IsHidden || _viewers.Contains(playerId);

        /// <summary>Whether it is a face-down spell or permanent (708), which only its controller may look at, and everybody after the game.</summary>
        public bool IsFaceDown => SpecialFace.IsFaceDown(CurrentFaceIndex);

        /// <summary>Whether it has been flipped. That lasts until it leaves, also while it is a copy of something else (110.5c).</summary>
        public bool IsFlipped { get => _isFlipped; internal set => Change(ref _isFlipped, value); }
        private bool _isFlipped;

        internal UnlockedHalves UnlockedHalves { get => _unlockedHalves; set => Change(ref _unlockedHalves, value); }
        private UnlockedHalves _unlockedHalves;

        /// <summary>Whether one half of a Room is unlocked: 0 is the left one and 1 the right one.</summary>
        internal bool IsUnlocked(int half) => (UnlockedHalves & (half == 0 ? UnlockedHalves.Left : UnlockedHalves.Right)) != 0;

        /// <summary>Whether it was cast for its bestow cost and is still an Aura.</summary>
        internal bool IsBestowed => CurrentFaceIndex == SpecialFace.Alternate && CopiedFace == null && GetFace(0).Behavior.Alternate?.Name == AlternateFace.Bestow;

        /// <summary>For face-down permanents: it was manifested or cloaked, so a creature card can be turned face up for its mana cost.</summary>
        internal bool IsManifested { get; set; }

        /// <summary>For face-down permanents: the face that is up again when it is turned.</summary>
        internal int FaceWhenUp { get; set; }

        /// <summary>A copy that lasts until this is turned face down, and what it was before that. Null for all others.</summary>
        internal (CardCharacteristics Copy, CardCharacteristics Before)? CopyWhileFaceUp { get; set; }

        /// <summary>For Classes. Every other permanent stays at 1.</summary>
        public int ClassLevel { get; internal set; } = 1;

        /// <summary>How often this permanent has transformed or converted since it entered (701.27g).</summary>
        internal int TimesTurnedOver { get; set; }

        /// <summary>For echo: whether it came under its controller's control since their last turn began.</summary>
        internal bool IsNewThisTurn { get; set; }

        /// <summary>How many times it can regenerate this turn.</summary>
        internal int RegenerationShields { get; set; }

        /// <summary>"If that creature would die this turn, exile it instead."</summary>
        internal bool IsExiledIfDying { get; set; }

        /// <summary>For unearth and similar: "if it would leave the battlefield, exile it instead".</summary>
        internal bool IsExiledWhenLeaving { get; set; }

        /// <summary>For "doesn't untap during its controller's next untap step".</summary>
        internal bool SkipsNextUntap { get; set; }

        /// <summary>The players who exerted it. It does not untap during the next untap step of each of them, whoever controls it (701.43a).</summary>
        internal HashSet<int> ExertedBy { get; } = new HashSet<int>();

        /// <summary>Whether something that happened earlier keeps it from untapping in this untap step.</summary>
        internal bool IsHeldInUntapStep(int activePlayerId) => SkipsNextUntap || ExertedBy.Contains(activePlayerId);

        /// <summary>What it is attacking, or None.</summary>
        internal GameTarget AttackTarget => _state.Combat?.Attackers.FirstOrDefault(a => a.CardId == InstanceId)?.Target ?? GameTarget.None;

        /// <summary>For battles: the player who defends it. Null when that player has left the game, until there is another one.</summary>
        public int? ProtectorId
        {
            get => _protectorId is int id && !_state.GetPlayer(id).HasLost ? id : (int?)null;
            internal set => _protectorId = value;
        }

        /// <summary>
        /// The player who may play this card from exile, because they cast it as an Adventure (716.3d). It may belong to somebody else.
        /// Null for all other cards.
        /// </summary>
        public int? AdventurerId { get; internal set; }
        public bool IsOnAdventure => AdventurerId != null;
        public IReadOnlyDictionary<string, int> Counters => _counters;

        /// <summary>
        /// Set when a commander reaches the graveyard or exile, and cleared once its owner has decided
        /// whether to move it to the command zone.
        /// </summary>
        internal bool AwaitsCommandZoneChoice { get; set; }

        /// <summary>Who controls the permanent when no effect says otherwise.</summary>
        internal int BaseControllerId { get; set; }

        /// <summary>Effects apply in the order in which they started: here, entered or were attached.</summary>
        internal int Timestamp { get; set; }

        /// <summary>Any damage from a source with deathtouch is lethal.</summary>
        internal bool HasDeathtouchDamage { get; set; }

        /// <summary>The X that was chosen for it as a spell. It counts for the mana value while on the stack.</summary>
        internal int SpellX { get; set; }

        /// <summary>For Jeweled Amulet: the type of mana that was noted last, or null.</summary>
        internal ManaType? NotedMana { get; set; }

        /// <summary>For a copy of a card that waits in exile to be cast, as with prepared creatures: the only face that it has. Null for everything else.</summary>
        internal int? OnlyFace { get; set; }

        /// <summary>For a prepared creature: the copy of its spell, which its controller may cast. Null when it is not prepared.</summary>
        internal int? PreparedCopyId { get; set; }

        /// <summary>Its controller may cast a copy of the spell on it.</summary>
        public bool IsPrepared => PreparedCopyId != null;

        /// <summary>For Mounts: whether it was saddled this turn, and by which creatures.</summary>
        public bool IsSaddled { get; internal set; }
        internal List<(int CardId, int ZoneChanges)> SaddledBy { get; } = new List<(int CardId, int ZoneChanges)>();

        /// <summary>Whether it has become monstrous, which can happen only once.</summary>
        public bool IsMonstrous { get; internal set; }

        /// <summary>The opponent that was chosen for its tribute has put the counters on it as it entered. (702.104)</summary>
        internal bool IsTributePaid { get; set; }

        /// <summary>Renown has already put its counters on it. (702.112)</summary>
        public bool IsRenowned { get; internal set; }

        /// <summary>For "as long as this creature hasn't dealt damage yet".</summary>
        internal bool HasDealtDamage { get; set; }

        /// <summary>For the Infinity Stones: whether their ability with the ∞ is active.</summary>
        public bool IsHarnessed { get; internal set; }

        /// <summary>For Animate Dead: the only creature that this Aura can enchant any more, as it is now. Null for other Auras.</summary>
        internal (int CardId, int ZoneChanges)? EnchantsOnly { get; set; }

        /// <summary>What it can enchant because an effect made it an Aura, or null.</summary>
        internal Effects.TargetSpec EnchantGiven { get; set; }

        /// <summary>What it can enchant, or null when it has no such ability.</summary>
        internal Effects.TargetSpec Enchant => EnchantGiven ?? Face.Behavior.Enchant;

        /// <summary>Has menace and can't block. It stays suspected until it leaves (701.60).</summary>
        public bool IsSuspected { get => _isSuspected; internal set => Change(ref _isSuspected, value); }
        private bool _isSuspected;
        internal int MonstrousX { get; set; }

        /// <summary>The turn in which it was drawn, while it is still in that hand.</summary>
        internal int DrawnOnTurn { get; set; }

        /// <summary>The life that was paid or noted as this permanent entered, or noted later.</summary>
        internal int NotedNumber { get; set; }

        /// <summary>The creature types that were noted for this permanent, or the card names that were chosen for it and cannot be chosen again. In that order.</summary>
        public IReadOnlyList<string> NotedWords => _notedWords;
        private readonly List<string> _notedWords = new List<string>();

        /// <summary>True for creature types, and false for card names.</summary>
        public bool HasNotedTypes => _notedWords.Count > 0 && _notedWords.All(Cards.Subtypes.IsCreatureType);

        internal void NoteWord(string word)
        {
            _notedWords.Add(word);
            _state.Touch();
        }

        /// <summary>Who chose it, for a permanent that only tells the player who did.</summary>
        internal int? NotedBy { get; set; }

        /// <summary>The creature that was chosen as this permanent entered.</summary>
        internal (int CardId, int ZoneChanges)? NotedCard { get; set; }

        /// <summary>For "tokens created with this enchantment": the permanent whose ability created this token.</summary>
        internal (int CardId, int ZoneChanges)? CreatedBy { get; set; }

        /// <summary>
        /// The abilities that this permanent gives to others. An ability that names it means only this one, and not another permanent with the same name (201.5a),
        /// so every permanent gives such an ability of its own.
        /// </summary>
        internal CardBehavior Give(CardBehavior abilities)
        {
            if (!abilities.NamesGiver) return abilities;
            if (!_gives.TryGetValue((abilities, ZoneChangeCount), out var own)) _gives[(abilities, ZoneChangeCount)] = own = abilities.GivenBy(this);
            return own;
        }

        private readonly Dictionary<(CardBehavior, int), CardBehavior> _gives = new Dictionary<(CardBehavior, int), CardBehavior>();

        /// <summary>How a permanent was cast, for "if it was kicked". Null if it was cast normally or not at all.</summary>
        internal string CastingOption { get; set; }

        /// <summary>The same for all permanents that entered at one moment.</summary>
        internal object EnteredWith { get; set; }

        /// <summary>The opponent who was promised the gift, or null.</summary>
        internal int? GiftedPlayerId { get; set; }

        /// <summary>
        /// What it has beside its own abilities: for "Dinosaur spells you cast have prowl", as a spell and as the permanent that it becomes, and for a card
        /// in exile that has gained something, for as long as it stays there.
        /// </summary>
        internal Cards.CardBehavior Given { get; set; }

        /// <summary>For "if it doesn't have suspend, it gains suspend". It keeps it for as long as it stays in exile.</summary>
        internal bool HasGainedSuspend { get => _hasGainedSuspend; set => Change(ref _hasGainedSuspend, value); }
        private bool _hasGainedSuspend;

        /// <summary>In exile, with suspend and with a time counter on it (702.62b).</summary>
        public bool IsSuspended => Zone == ZoneType.Exile && !IsHidden && GetCounters(CounterType.Time) > 0 && (HasGainedSuspend || Face.Behavior.HasSuspend);

        /// <summary>For a creature that was suspended: it has haste until somebody else controls it.</summary>
        internal bool HasSuspendHaste { get; set; }

        /// <summary>For an emblem that is about "cards exiled with" a planeswalker: which one, also after it has left (ruling of Tibalt).</summary>
        internal (int CardId, int ZoneChanges)? EmblemOf { get; set; }

        /// <summary>For permanents: how often multikicker, squad and the like were paid. Null when nothing like that was.</summary>
        internal IReadOnlyDictionary<string, int> TimesPaid { get; set; }

        /// <summary>For permanents: true when it was cast, and not put onto the battlefield by an effect.</summary>
        internal bool WasCast => CastById != null;

        /// <summary>For permanents that were cast: by whom. Somebody else may have gained control of the spell.</summary>
        internal int? CastById { get; set; }

        /// <summary>For permanents that were cast: from where, for "if you cast it from your hand".</summary>
        internal ZoneType? CastFrom { get; set; }

        private IReadOnlyList<ManaType> _manaSpent;

        /// <summary>For permanents that were cast: the mana that paid for it. Nothing for others, such as copies of spells.</summary>
        internal IReadOnlyList<ManaType> ManaSpent
        {
            get => _manaSpent ?? Array.Empty<ManaType>();
            set => _manaSpent = value;
        }

        internal int TreasureMana { get; set; }

        /// <summary>How much of the mana spent to cast it came from artifacts.</summary>
        internal int ArtifactMana { get; set; }

        /// <summary>How many creatures were tapped for its convoke.</summary>
        internal int ConvokedBy => Convokers.Count;
        internal IReadOnlyList<(CardInstance Card, int ZoneChangeCount)> Convokers { get; set; } = Array.Empty<(CardInstance, int)>();

        /// <summary>The zone it was in before this one. Null for a new token.</summary>
        internal ZoneType? CameFrom { get; set; }

        /// <summary>What it looked like when it last left the battlefield, or null.</summary>
        internal Effects.CardSnapshot LastKnown { get; set; }

        /// <summary>The Auras and Equipment on it, or those that were on it when it left the battlefield.</summary>
        internal IEnumerable<(string Type, int ControllerId)> FindAttachments()
        {
            if (Zone != ZoneType.Battlefield) return LastKnown?.Attachments ?? Enumerable.Empty<(string, int)>();
            return Game.Battlefield.Where(o => o.AttachedToId == InstanceId).SelectMany(o => new[] { "Aura", "Equipment" }.Where(o.Effective.HasType).Select(type => (type, o.ControllerId)));
        }

        internal IReadOnlyCollection<string> GrantedKeywords => _grantedKeywords;

        /// <summary>Counters such as a flying counter, and when the last one of each kind was put on.</summary>
        internal IReadOnlyDictionary<string, int> KeywordCounterTimestamps => _keywordCounterTimestamps;

        /// <summary>True for a spell that was cast with flashback: it is exiled instead of going anywhere else.</summary>
        internal bool IsExiledFromStack { get; set; }

        /// <summary>For "If you do, it is a Vampire in addition to its other types": the spell is one already. Null for no change.</summary>
        internal Modification ChangeAsSpell { get => _changeAsSpell; set => Change(ref _changeAsSpell, value); }
        private Modification _changeAsSpell;

        /// <summary>For a spell: what else happens to it when it would be put into a graveyard.</summary>
        internal List<SpellEnd> Ends { get; } = new List<SpellEnd>();

        /// <summary>What it is a copy of, with any exceptions already applied. Null for a card that is only itself.</summary>
        internal CardCharacteristics CopiedFace { get => _copiedFace; set => Change(ref _copiedFace, value); }

        /// <summary>
        /// The characteristics of the face that is currently up before any other effects apply: the printed ones,
        /// or those of what it copies.
        /// </summary>
        public CardCharacteristics Face
        {
            get
            {
                var face = FaceByStatus;
                if (IsFaceDown) return face;
                if (face.Behavior.FullTextOfTopCard is CopyChanges more && Zone == ZoneType.Battlefield) face = FindFullText(more) ?? face;
                if (_textChanges == null) return face;
                EndTextChanges(c => c.IsOver?.Invoke() == true);
                // In the order in which they came, because each of them changes what the ones before have left.
                if (_faceWithText.Before != face) _faceWithText = (face, _textChanges.Aggregate(face, (text, change) => change.Apply(text)));
                return _faceWithText.After;
            }
        }

        private (CardCharacteristics Top, CardCharacteristics Text) _fullText;

        /// <summary>The top card of its controller's graveyard with a few words more, or null if that is no creature card (612.6).</summary>
        private CardCharacteristics FindFullText(CopyChanges more)
        {
            var graveyard = Game.GetPlayer(ControllerId).Graveyard;
            var top = graveyard.Count == 0 || graveyard[graveyard.Count - 1].IsToken ? null : graveyard[graveyard.Count - 1].Face;
            if (top?.IsCreature != true) return null;
            if (_fullText.Top != top) _fullText = (top, top.With(more));
            return _fullText.Text;
        }

        /// <summary>The same without changes of its text. Which half of a flip card or of a Room counts depends on this permanent, not on what it copies (707.3).</summary>
        private CardCharacteristics FaceByStatus
        {
            get
            {
                var face = CopiedFace ?? GetFace(CurrentFaceIndex);
                if (IsFaceDown)
                {
                    if (CopiedFace == null) return face;
                    // What it costs to turn it up is written on what it will be then (702.37e).
                    if (_copyFaceDown.Up != CopiedFace || _copyFaceDown.Index != CurrentFaceIndex) _copyFaceDown = (CopiedFace, CurrentFaceIndex, CardCharacteristics.OfFaceDown(CopiedFace, CurrentFaceIndex));
                    return _copyFaceDown.Down;
                }
                if (face.Faces == null || Zone == ZoneType.Stack || _isShownAsSpell) return face;
                if (Zone != ZoneType.Battlefield && Zone != ZoneType.PhasedOut) return face.Faces.IsSplit ? face.Faces.BothHalves : face;
                return face.Faces.IsRoom ? face.Faces[SpecialFace.OfRoom(UnlockedHalves)] : face.Faces.IsFlipCard ? face.Faces[IsFlipped ? 1 : 0] : face;
            }
        }

        /// <summary>
        /// Answers a question about the card as if one of its faces were on the stack already. For a spell that is about to be cast only that
        /// face counts (601.3e and 709.3a), wherever the card still is.
        /// </summary>
        internal T AsSpell<T>(int faceIndex, Func<T> ask)
        {
            if (faceIndex == CurrentFaceIndex && (Zone == ZoneType.Stack || !OwnFaces.IsSplit)) return ask();
            var before = (_currentFaceIndex, _effective, _effectiveVersion, _isShownAsSpell);
            // Nothing else changes by this, so the rest of the game does not have to be worked out again.
            (_currentFaceIndex, _effective, _isShownAsSpell) = (faceIndex, null, true);
            try
            {
                return ask();
            }
            finally
            {
                (_currentFaceIndex, _effective, _effectiveVersion, _isShownAsSpell) = before;
            }
        }

        private bool _isShownAsSpell;

        /// <summary>
        /// What something becomes that copies it: without the text box of another card, not flipped, not bestowed, and with both doors locked
        /// (707.2). Of a face-down permanent it is what everybody sees, so the copy can neither be turned face up nor tell what it is (708.2).
        /// </summary>
        internal CardCharacteristics FaceToCopy
        {
            get
            {
                var face = FaceByStatus;
                if (IsFaceDown) return CardCharacteristics.Of(FaceDown.GetPublicDefinition(face), 0);
                if (face.Faces == null || Zone == ZoneType.Stack || (face.Faces.IsSplit && !face.Faces.IsRoom)) return face.WithoutParts;
                return face.Faces.IsRoom ? face.Faces[SpecialFace.RoomWithoutDoors] : face.Faces.IsFlipCard || IsBestowed ? face.Faces[0] : face;
            }
        }

        private (CardCharacteristics Up, int Index, CardCharacteristics Down) _copyFaceDown;

        private List<TextChange> _textChanges;
        private (CardCharacteristics Before, CardCharacteristics After) _faceWithText;

        /// <summary>Changes the text of this object, after all that has changed it before (613.7).</summary>
        internal void ChangeText(TextChange change)
        {
            (_textChanges = _textChanges ?? new List<TextChange>()).Add(change);
            _faceWithText = default;
            _state.Touch();
        }

        internal void EndTextChanges(Predicate<TextChange> isOver)
        {
            if (_textChanges == null || _textChanges.RemoveAll(isOver) == 0) return;
            _faceWithText = default;
            _state.Touch();
        }

        /// <summary>What changed the text of a permanent spell goes on when it is a permanent (400.7a).</summary>
        internal IReadOnlyList<TextChange> TextChanges => _textChanges ?? (IReadOnlyList<TextChange>)Array.Empty<TextChange>();

        /// <summary>For "exchange his text box and another creature's", for as long as each of them is the same permanent.</summary>
        internal void ExchangeText(CardInstance other, Func<bool> isOver = null)
        {
            var (mine, theirs) = (Face, other.Face);
            ChangeText(new TextChange(theirs) { IsOver = isOver });
            other.ChangeText(new TextChange(mine) { IsOver = isOver });
        }

        /// <summary>
        /// Whether a face-down permanent would have its own abilities if it were face up. Without them it has no morph cost that
        /// anybody could pay (702.37e). It is tried out.
        /// </summary>
        internal bool WouldHaveAbilitiesFaceUp()
        {
            if (!_state.ContinuousEffects.Any(e => e.Change?.TakesAllAbilities == true) && _state.FindStatics(s => s.Change?.TakesAllAbilities == true).Count == 0) return true;
            var before = (CurrentFaceIndex, Timestamp);
            (CurrentFaceIndex, Timestamp) = (FaceWhenUp, _state.NextId);
            var hasThem = !Effective.HasLostAbilities;
            (CurrentFaceIndex, Timestamp) = before;
            return hasThem;
        }

        /// <summary>What the card looks like now, with all effects applied.</summary>
        public Characteristics Effective
        {
            get
            {
                if (Zone == ZoneType.Battlefield && !HasLeftGame) _state.RefreshBattlefield();
                if (_effective == null || (_effectiveVersion != _state.Version && (Zone != ZoneType.Battlefield || HasLeftGame)))
                {
                    LayerSystem.CalculateAlone(this, _state);
                }
                return _effective;
            }
        }

        public string Name => FindNewName() ?? Face.Name;
        private string FindNewName() => Zone == ZoneType.Battlefield ? Game.FindNewName(this, out _) : null;

        /// <summary>The names that count for the rules: usually one, but a split card has two and a face-down permanent none. See <see cref="CardCharacteristics.Names"/>.</summary>
        internal IReadOnlyList<string> Names
        {
            get
            {
                if (Zone != ZoneType.Battlefield) return Face.Names;
                var names = Game.FindNewName(this, out var hasCreatureNames) is string given ? new[] { given } : Face.Names;
                return hasCreatureNames ? names.Union(Game.CreatureNames).ToList() : names;
            }
        }
        internal bool IsNamed(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether they have a name in common. What has no name has the same as nothing else (201.2a).</summary>
        internal bool HasNameOf(CardInstance other) => HasNameOf(other.Names);
        internal bool HasNameOf(IReadOnlyList<string> names) => Names.Any(names.Contains);

        /// <summary>What has no name does not have a different one either (201.2c).</summary>
        internal bool HasOtherNameThan(CardInstance other) => Names.Count > 0 && !HasNameOf(other);

        public int Power => Effective.Power;
        public int Toughness => Effective.Toughness;
        public int Loyalty => GetCounters(CounterType.Loyalty);
        public int Defense => GetCounters(CounterType.Defense);
        /// <summary>For "that shares a creature type with it".</summary>
        internal bool SharesCreatureType(CardInstance other)
        {
            if (!Effective.HasAnyCreatureType || !other.Effective.HasAnyCreatureType) return false;
            return Effective.IsEveryCreatureType || other.Effective.IsEveryCreatureType || Effective.Types.Where(Cards.Subtypes.IsCreatureType).Any(other.Effective.HasType);
        }

        public bool IsCreature => Effective.HasType("Creature");
        public bool IsPlaneswalker => Effective.HasType("Planeswalker");
        public bool IsBattle => Effective.HasType("Battle");
        public bool IsAura => Effective.HasType("Aura");
        public bool IsEquipment => Effective.HasType("Equipment");
        public bool IsFortification => Effective.HasType("Fortification");

        /// <summary>The mana value that it would have as a spell with a certain X, while somebody looks whether that spell can be cast (202.3e). Null otherwise.</summary>
        internal int? ValueAsSpell { get; set; }

        private string _optionToCast;
        private bool _isBeingCast;

        /// <summary>For "a kicked spell": how it was cast while it is on the stack, or how it is about to be cast while its cost is worked out. Null for its mana cost and nothing else.</summary>
        internal string OptionAsSpell => _isBeingCast ? _optionToCast
            : Zone == ZoneType.Stack ? Game?.Stack.LastOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == InstanceId)?.CastingOption : null;

        /// <summary>Asks something about the spell that this card becomes when it is cast in one way, such as "Kicker + Casualty".</summary>
        internal T WhenCastWith<T>(string option, Func<T> ask)
        {
            var before = (_isBeingCast, _optionToCast);
            (_isBeingCast, _optionToCast) = (true, option);
            try
            {
                return ask();
            }
            finally
            {
                (_isBeingCast, _optionToCast) = before;
            }
        }

        public int ManaValue
        {
            get
            {
                if (ValueAsSpell is int value) return value;
                if (IsFaceDown) return 0;
                // A melded permanent has the mana value of both front faces together, unless it has become a copy of something (202.3c).
                if (MeldedAs != null && CopiedFace == CardCharacteristics.Of(MeldedAs, 0)) return ValueOf(GetFace(0)) + MergedCards.Sum(c => ValueOf(c.GetFace(0)));
                if (CopiedFace != null) return ValueOf(FaceByStatus);
                // The back of a transforming card has the mana value of its front.
                var face = CurrentFaceIndex > 0 && Definition.Layout == "transform" ? GetFace(0) : Face;
                return ValueOf(face) + (Zone == ZoneType.Stack ? SpellX * (face.ManaCost?.XCount ?? 0) : 0);
            }
        }

        private static int ValueOf(CardCharacteristics face) => face.ManaCost?.ManaValue ?? 0;

        /// <summary>
        /// Faces the owner may choose between when playing the card. One more than the last face stands for both
        /// halves of a split card with fuse.
        /// </summary>
        public IEnumerable<int> PlayableFaces
        {
            get
            {
                // With morph or disguise it can be cast face down as well.
                var turn = OnlyFace == null ? GetFace(0).Behavior.TurnUp : null;
                if (OnlyFace == null && !IsOnAdventure && GetFace(0).Behavior.Alternate != null) return FaceUpFaces.Concat(new[] { SpecialFace.Alternate });
                return turn == null || IsOnAdventure ? FaceUpFaces : FaceUpFaces.Concat(new[] { turn.IsDisguise ? SpecialFace.FaceDownWithWard : SpecialFace.FaceDown });
            }
        }

        /// <summary>What a side is called, for whoever chooses one: "Stomp" and not "Bonecrusher Giant".</summary>
        internal string NameSide(int faceIndex) => SpecialFace.IsFaceDown(faceIndex) ? GetFace(0).Name + " face down" : GetFace(faceIndex).Name;

        private IEnumerable<int> FaceUpFaces
        {
            get
            {
                if (IsOnAdventure) return new[] { 0 };
                if (OnlyFace is int only) return new[] { only };
                switch (Definition.Layout)
                {
                    case "modal_dfc":
                    case "adventure":
                    case "split":
                        // A half with aftermath can only be cast from the graveyard.
                        return Enumerable.Range(0, Definition.CardFaces.Length + (CardCharacteristics.CanFuse(Definition) ? 1 : 0))
                            .Where(i => i >= Definition.CardFaces.Length || Zone == ZoneType.Graveyard || !Definition.CardFaces[i].OracleText.StartsWith("Aftermath", StringComparison.Ordinal));
                    default:
                        return GetFace(0).Behavior.BackOption is Cards.CastingOption back && back.IsFromGraveyard == (Zone == ZoneType.Graveyard) ? new[] { 0, 1 } : new[] { 0 };
                }
            }
        }

        /// <summary>True for a card with flashback. Whether it can be paid for is another question.</summary>
        internal bool IsCastableFromExile => !IsHidden && Face.Behavior.IsCastFromExile;
        internal bool HasFlashback => PlayableFaces.Any(i => GetFace(i).Behavior.CastingOptions.Any(o => o.IsFromGraveyard)) || GetFace(0).Behavior.BackOption?.IsFromGraveyard == true;

        /// <summary>Whether it is a permanent with two doors, also as a copy of one.</summary>
        internal bool IsRoom => Zone == ZoneType.Battlefield && !IsFaceDown && Doors != null;

        /// <summary>Whether it has a back to turn to, which a card that is only a copy of such a card does not have (712.2, 707.8a).</summary>
        internal bool IsDoubleFaced => (Definition.Layout == "transform" || Definition.Layout == "modal_dfc") && !IsCopyOfMerged;

        /// <summary>For a token that copies a merged permanent, which is not double-faced whatever its cards are (731.2i).</summary>
        internal bool IsCopyOfMerged { get; set; }

        /// <summary>The faces of the Room that it is, or null.</summary>
        internal FaceSet Doors => (CopiedFace ?? GetFace(CurrentFaceIndex)).Faces is FaceSet faces && faces.IsRoom ? faces : null;

        /// <summary>
        /// A face as it is printed on the card, whatever the card is a copy of. On a token that was made as a copy it is what was copied, with the exceptions.
        /// </summary>
        public CardCharacteristics GetFace(int index) => OwnFaces[index];

        /// <summary>What counters such as -0/-1 and +2/+2 add, which few cards still use.</summary>
        internal (int Power, int Toughness) FindOtherStatCounters()
        {
            var (power, toughness) = (0, 0);
            foreach (var pair in Counters)
            {
                if (pair.Key.Length != 5 || pair.Key[2] != '/' || pair.Key == CounterType.PlusOnePlusOne || pair.Key == CounterType.MinusOneMinusOne) continue;
                power += pair.Value * (pair.Key[1] - '0') * (pair.Key[0] == '-' ? -1 : 1);
                toughness += pair.Value * (pair.Key[4] - '0') * (pair.Key[3] == '-' ? -1 : 1);
            }
            return (power, toughness);
        }

        public int GetCounters(string type) => _counters.TryGetValue(type, out var count) ? count : 0;

        /// <summary>True when the card has the ability itself or was given it.</summary>
        public bool HasKeyword(string keyword) => Effective.HasKeyword(keyword);

        /// <summary>Whether an effect can make its controller sacrifice it right now. What a spell or ability costs only looks at the keyword.</summary>
        public bool CanBeSacrificed => !HasKeyword(Keyword.CannotBeSacrificed) && !_state.IsKeptFrom(_state.GetPlayer(ControllerId), "sacrifice", this);

        /// <summary>Whether an effect can exile it from the battlefield right now.</summary>
        public bool CanBeExiled => Zone != ZoneType.Battlefield || !_state.IsKeptFrom(_state.GetPlayer(ControllerId), "exile", this);

        /// <summary>Checks abilities such as "protection from red" against the colors and types of another card.</summary>
        /// <param name="prefix">For example <see cref="Keyword.ProtectionFrom"/>.</param>
        /// <param name="source">What may have the quality.</param>
        internal bool HasQualityKeyword(string prefix, CardInstance source) => Effective.Keywords.Any(k => IsAbout(k, prefix, source));

        private bool IsAbout(string keyword, string prefix, CardInstance source) =>
            keyword.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && (Quality.Matches(keyword.Substring(prefix.Length), source, ControllerId) ||
                (keyword.EndsWith(Quality.OwnColors, StringComparison.OrdinalIgnoreCase) && Effective.Colors.Intersect(source.Effective.Colors).Any()));

        public bool IsProtectedFrom(CardInstance source) => HasQualityKeyword(Keyword.ProtectionFrom, source);

        /// <summary>How many of some abilities are protection from this source. Two effects can give the same one.</summary>
        internal int CountProtection(Characteristics looks, CardInstance source) => looks.Keywords.Count(k => IsAbout(k, Keyword.ProtectionFrom, source));

        /// <summary>A permanent's {T} abilities and attacks need it to be rested, unless it is not a creature or has haste.</summary>
        internal bool IsHeldBySummoningSickness => SummoningSickness && IsCreature && !HasKeyword(Keyword.Haste);

        internal void GrantKeyword(string keyword)
        {
            _grantedKeywords.Add(keyword);
            _state.Touch();
        }

        internal void AddCounters(string type, int amount)
        {
            var count = Numbers.Add(GetCounters(type), amount);
            if (count > 0) _counters[type] = count;
            else _counters.Remove(type);
            if (count > 0 && amount > 0 && Keyword.Simple.Any(k => Keyword.Is(k, type))) _keywordCounterTimestamps[type] = _state.NextId++;
            else if (count <= 0) _keywordCounterTimestamps.Remove(type);
            _state.Touch();
        }

        /// <summary>Remembers something that is limited to once per turn.</summary>
        /// <returns>False when it had already been used.</returns>
        internal bool UseOncePerTurn(object what) => _usedThisTurn.Add(what);
        internal bool WasUsedThisTurn(object what) => _usedThisTurn.Contains(what);

        /// <summary>For "the next time it adapts this turn": true once after it was noted down with <see cref="UseOncePerTurn"/>.</summary>
        internal bool TakeNote(object what) => _usedThisTurn.Remove(what);

        /// <summary>For exhaust abilities, which work again only when the card becomes a new object.</summary>
        internal void Exhaust(object what) => _exhausted[what] = CountUses(what) + 1;
        internal bool IsExhausted(object what) => _exhausted.ContainsKey(what);

        /// <summary>How often this object has used something that it can use only once, or once more than that.</summary>
        internal int CountUses(object what) => _exhausted.TryGetValue(what, out var uses) ? uses : 0;
        internal void ForgetUses()
        {
            StartedTurnUntapped = !IsTapped;
            _usedThisTurn.Clear();
            _resolvedThisTurn.Clear();
        }

        /// <summary>The sector that this permanent belongs to, or null (702.158b). It is not copied.</summary>
        public string Sector { get; internal set; }

        /// <summary>For "if ~ started the turn untapped", before anything untaps.</summary>
        internal bool StartedTurnUntapped { get; private set; }

        /// <summary>A copy gets new abilities, also when it already was a copy of the same card. So what is limited to once can be used again.</summary>
        internal void ForgetUses(CardBehavior copied)
        {
            foreach (var ability in copied.Triggers) _usedThisTurn.Remove(ability.SharedLimit ?? ability);
            foreach (var rule in copied.Statics.Select(s => s.Rule).Where(r => r != null)) _usedThisTurn.Remove(rule.SharedLimit ?? rule);
            foreach (var ability in copied.Activated)
            {
                _usedThisTurn.Remove(ability);
                _usedThisTurn.Remove((ability, 2));
                _exhausted.Remove(ability);
            }
            foreach (var ability in copied.Triggers.Cast<Ability>().Concat(copied.Activated).Where(a => a.OnlyNewModes || a.OnlyNewModesForGood))
            {
                for (var mode = 0; mode < ability.Modes.Count; mode++)
                {
                    _usedThisTurn.Remove((ability.LimitKey, mode));
                    _exhausted.Remove((ability.LimitKey, mode));
                }
            }
        }

        // For "if this is the second time this ability has resolved this turn", by the object that it belongs to.
        private readonly Dictionary<(object Ability, int ZoneChanges), int> _resolvedThisTurn = new Dictionary<(object Ability, int ZoneChanges), int>();
        internal void CountResolution(object ability, int zoneChanges) => _resolvedThisTurn[(ability, zoneChanges)] = GetResolutions(ability, zoneChanges) + 1;
        internal int GetResolutions(object ability, int zoneChanges) => _resolvedThisTurn.TryGetValue((ability, zoneChanges), out var n) ? n : 0;

        internal int EffectiveVersion => _effectiveVersion;

        internal void SetEffective(Characteristics characteristics, int version)
        {
            _effective = characteristics;
            _effectiveVersion = version;
        }

        /// <summary>For "as this enters, choose a player".</summary>
        public int? ChosenPlayerId => ChosenPlayerIds.Count > 0 ? ChosenPlayerIds[0] : (int?)null;

        /// <summary>The same for "choose two players".</summary>
        internal IReadOnlyList<int> ChosenPlayerIds { get => _chosenPlayerIds; set => Change(ref _chosenPlayerIds, value); }
        private IReadOnlyList<int> _chosenPlayerIds = Array.Empty<int>();

        /// <summary>For "choose two abilities from among first strike, vigilance, and lifelink".</summary>
        internal IReadOnlyList<string> ChosenKeywords { get => _chosenKeywords; set => Change(ref _chosenKeywords, value); }
        private IReadOnlyList<string> _chosenKeywords = Array.Empty<string>();

        /// <summary>For "choose a creature card name and a creature type": the name. The type is <see cref="ChosenType"/>.</summary>
        internal string ChosenName { get => _chosenName; set => Change(ref _chosenName, value); }
        private string _chosenName;

        // Soulbond. Both creatures know each other, so a pair ends when one of them leaves or finds another.
        private int? _pairedWithId;
        internal bool IsInPair => _pairedWithId != null;

        /// <summary>The creature that this one is paired with, or null. It does not ask for card types, because effects that change them look here.</summary>
        public CardInstance FindPartner() => _pairedWithId is int id && Zone == ZoneType.Battlefield && _state.GetCard(id) is CardInstance other && other.Zone == ZoneType.Battlefield &&
            other._pairedWithId == InstanceId && other.ControllerId == ControllerId ? other : null;

        /// <summary>The cards that abilities of this permanent have exiled, and that are still there.</summary>
        /// <param name="onlyWhatReturns">Only cards that come back when this permanent leaves, or that whoever controls it may look at.</param>
        public IReadOnlyList<CardInstance> FindExiled(bool onlyWhatReturns = false) => _state.LinkedExiles
            .Where(l => l.SourceId == InstanceId && l.SourceZoneChanges == ZoneChangeCount && (!onlyWhatReturns || l.IsUntilSourceLeaves || l.IsForController))
            .Select(l => l.Find(_state)).Where(c => c != null).Distinct().ToList();

        /// <summary>For a Case, whose last ability works from then on.</summary>
        public bool IsSolved => IsExhausted(Solved);
        internal const string Solved = "Solved";

        internal void PairWith(CardInstance other)
        {
            (_pairedWithId, other._pairedWithId) = (other.InstanceId, InstanceId);
            _state.Touch();
        }

        internal void EndPair() => Change(ref _pairedWithId, null);

        /// <summary>For a card in exile: the creature that it haunts, and how often that card had moved (702.55b). Null for all others.</summary>
        internal (int CardId, int Moves)? Haunts { get => _haunts; set => Change(ref _haunts, value); }
        private (int CardId, int Moves)? _haunts;

        /// <summary>What this card in exile haunts, as long as that is on the battlefield, or null.</summary>
        public CardInstance FindHaunted() => _haunts is (int id, int moves) && Zone == ZoneType.Exile && _state.TryGetCard(id, out var other) && other.Zone == ZoneType.Battlefield && other.ZoneChangeCount == moves ? other : null;

        /// <summary>Forgets everything that does not follow a card into another zone.</summary>
        internal void ResetForZoneChange()
        {
            ControllerId = OwnerId;
            IsTapped = false;
            Phased = null;
            SummoningSickness = false;
            DamageMarked = 0;
            HasDeathtouchDamage = false;
            CurrentFaceIndex = 0;
            AttachedToId = null;
            AttachedToPlayerId = null;
            ProtectorId = null;
            AdventurerId = null;
            AwaitsCommandZoneChoice = false;
            SpellX = 0;
            ClassLevel = 1;
            TimesTurnedOver = 0;
            HasPutOntoBattlefield.Clear();
            HasAssimilated.Clear();
            IsHidden = false;
            DrawnOnTurn = 0;
            CastingOption = null;
            GiftedPlayerId = null;
            Given = null;
            HasGainedSuspend = false;
            HasSuspendHaste = false;
            TimesPaid = null;
            CastById = null;
            CastFrom = null;
            ManaSpent = null;
            NotedMana = null;
            _notedWords.Clear();
            TreasureMana = 0;
            ArtifactMana = 0;
            Convokers = Array.Empty<(CardInstance, int)>();
            SkipsNextUntap = false;
            ExertedBy.Clear();
            IsNewThisTurn = false;
            PreparedCopyId = null;
            IsSaddled = false;
            SaddledBy.Clear();
            IsMonstrous = false;
            IsTributePaid = false;
            IsRenowned = false;
            IsHarnessed = false;
            IsSuspected = false;
            EnchantsOnly = null;
            EnchantGiven = null;
            MonstrousX = 0;
            IsManifested = false;
            IsFlipped = false;
            UnlockedHalves = UnlockedHalves.None;
            FaceWhenUp = 0;
            CopyWhileFaceUp = null;
            RegenerationShields = 0;
            IsExiledIfDying = false;
            IsExiledWhenLeaving = false;
            IsExiledFromStack = false;
            _changeAsSpell = null;
            Sector = null;
            Ends.Clear();
            CopiedFace = null;
            _textChanges = null;
            ChosenType = null;
            ChosenPlayerIds = Array.Empty<int>();
            ChosenKeywords = Array.Empty<string>();
            ChosenName = null;
            NotedNumber = 0;
            NotedBy = null;
            NotedCard = null;
            _pairedWithId = null;
            _haunts = null;
            _mergedCards.Clear();
            MeldedAs = null;
            TopPart = this;
            TimesMutated = 0;
            ExiledWith = Array.Empty<(CardInstance, int)>();
            HasDealtDamage = false;
            _counters.Clear();
            _keywordCounterTimestamps.Clear();
            _grantedKeywords.Clear();
            _usedThisTurn.Clear();
            _exhausted.Clear();
            StartedTurnUntapped = false;
            _state.Touch();
        }

        private void Change<T>(ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            _state.Touch();
        }

        public override string ToString() => $"{Name} (#{InstanceId})";
    }
}

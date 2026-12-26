using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What a card looked like at one moment. Effects use it when the card itself has moved on.</summary>
    public sealed class CardSnapshot
    {
        internal CardSnapshot(CardInstance card)
        {
            CardId = card.InstanceId;
            (Name, Names) = (card.Name, card.Names);
            ControllerId = card.ControllerId;
            OwnerId = card.OwnerId;
            Power = card.Power;
            Toughness = card.Toughness;
            ManaValue = card.ManaValue;
            ZoneChangeCount = card.ZoneChangeCount;
            IsFaceDown = card.IsFaceDown;
            CastingOption = card.OptionAsSpell ?? card.CastingOption;
            GiftedPlayerId = card.GiftedPlayerId;
            TimesPaid = card.TimesPaid;
            TimesTurnedOver = card.TimesTurnedOver;
            CastById = card.CastById;
            EnchantedPlayerId = card.AttachedToPlayerId;
            HostId = card.AttachedToId;
            CastFrom = card.CastFrom;
            ManaSpent = card.ManaSpent;
            Looks = card.Effective;
            Face = card.FaceToCopy;
            IsSomethingElse = card.IsFaceDown || card.CopiedFace != null;
            IsMerged = card.MergedCards.Count > 0;
            FaceIndex = card.CurrentFaceIndex;
            ChosenType = card.ChosenType;
            ChosenPlayerIds = card.ChosenPlayerIds;
            NotedNumber = card.NotedNumber;
            NotedCard = card.NotedCard;
            NotedWords = card.NotedWords.ToList();
            Attacks = card.AttackTarget;
            BlockedIds = card.Game.Combat?.FindBlockedBy(card.InstanceId).Select(a => a.CardId).ToList() ?? (IReadOnlyList<int>)Array.Empty<int>();
            IsBlocking = card.Game.Combat?.IsBlocking(card.InstanceId) == true;
            IsSaddled = card.IsSaddled;
            SaddledBy = card.SaddledBy.ToList();
            IsMonstrous = card.IsMonstrous;
            IsTributePaid = card.IsTributePaid;
            IsTapped = card.IsTapped;
            Keywords = card.Effective.Keywords.ToList();
            Counters = card.Counters.ToDictionary(c => c.Key, c => c.Value);
        }

        public int CardId { get; }
        public string Name { get; }

        /// <summary>The names that count for the rules. A face-down card had none.</summary>
        internal IReadOnlyList<string> Names { get; }
        public int ControllerId { get; }
        public int OwnerId { get; }
        public int Power { get; }
        public int Toughness { get; }

        /// <summary>Includes the value of X while it was a spell.</summary>
        public int ManaValue { get; }
        public int ZoneChangeCount { get; }
        internal bool IsFaceDown { get; }
        internal string CastingOption { get; }
        internal int? GiftedPlayerId { get; }
        internal IReadOnlyDictionary<string, int> TimesPaid { get; }
        internal int TimesTurnedOver { get; }
        internal int NotedNumber { get; }
        internal (int CardId, int ZoneChanges)? NotedCard { get; }

        /// <summary>Still grows for a permanent that is gone, when another of its abilities resolves after that.</summary>
        internal List<string> NotedWords { get; }
        internal bool WasCast => CastById != null;
        internal int? CastById { get; }
        internal bool IsSaddled { get; }
        internal IReadOnlyList<(int CardId, int ZoneChanges)> SaddledBy { get; }
        internal bool IsMonstrous { get; }
        internal bool IsTributePaid { get; }
        internal bool IsTapped { get; }
        internal int? EnchantedPlayerId { get; }
        internal int? HostId { get; }
        internal ZoneType? CastFrom { get; }
        internal IReadOnlyList<ManaType> ManaSpent { get; }

        /// <summary>Its types, colors and abilities at that moment.</summary>
        internal Characteristics Looks { get; }

        /// <summary>What a copy of it looks like.</summary>
        internal CardCharacteristics Face { get; }

        /// <summary>Whether that is not one of its own faces, because it was a copy itself, merged or face down.</summary>
        internal bool IsSomethingElse { get; }
        internal bool IsMerged { get; }
        internal int FaceIndex { get; }
        internal string ChosenType { get; }
        internal IReadOnlyList<int> ChosenPlayerIds { get; }

        /// <summary>For ninjutsu: whom it was attacking, or None.</summary>
        internal GameTarget Attacks { get; }

        /// <summary>The attackers that it was blocking.</summary>
        internal IReadOnlyList<int> BlockedIds { get; }

        /// <summary>Whether it was a blocking creature, also when nothing of what it blocked was there any more (509.1g).</summary>
        internal bool IsBlocking { get; }
        internal IReadOnlyList<string> Keywords { get; }

        /// <summary>For a permanent that left the battlefield: the Auras and Equipment on it then, and who controlled them.</summary>
        internal IReadOnlyList<(string Type, int ControllerId)> Attachments { get; set; } = Array.Empty<(string, int)>();

        /// <summary>The same Auras and Equipment as cards, for "an Equipment that was attached to it".</summary>
        internal IReadOnlyList<int> AttachedIds { get; set; } = Array.Empty<int>();

        /// <summary>For an Aura or Equipment that left the battlefield: the permanent that it was attached to, as it was then.</summary>
        internal (CardInstance Card, int ZoneChangeCount)? Host { get; set; }
        public IReadOnlyDictionary<string, int> Counters { get; }

        /// <summary>For a card that has moved: what was done to it.</summary>
        internal MoveCause Cause { get; set; }
    }

    /// <summary>Why a card has changed zones. Something may have put it elsewhere than it usually goes, and it was milled or destroyed all the same.</summary>
    internal enum MoveCause
    {
        Other,
        Destroyed,
        Sacrificed,
        Milled,
        Discarded,

        /// <summary>Discarded and put on top of a library without showing it, so that nobody knows what it was (701.9c).</summary>
        DiscardedUnseen,

        /// <summary>From exile into the graveyard, because it was not cast for its madness cost.</summary>
        NotCast,

        /// <summary>A spell that has just resolved.</summary>
        Resolved
    }

    /// <summary>
    /// Everything an effect can refer to: whose effect it is, where it comes from, what it targets, and what the
    /// effects before it have done.
    /// </summary>
    public sealed class EffectContext
    {
        private readonly Dictionary<int, CardSnapshot> _snapshots = new Dictionary<int, CardSnapshot>();

        private int _movesBefore;

        /// <summary>How much had happened this turn before this spell or ability began to resolve.</summary>
        internal int EventsBefore { get; private set; }

        /// <summary>The cards that have changed zones since this spell or ability began to resolve. For "when you do", also those of the effect before it.</summary>
        internal IEnumerable<(CardSnapshot Card, ZoneType From, ZoneType To)> MovedCards => MovedEarlier.Concat(State.Moves.Skip(_movesBefore));
        internal IReadOnlyList<(CardSnapshot Card, ZoneType From, ZoneType To)> MovedEarlier { get; set; } = Array.Empty<(CardSnapshot, ZoneType, ZoneType)>();

        /// <summary>All players can see what is there (400.2).</summary>
        internal static bool IsPublic(ZoneType zone) => zone != ZoneType.Library && zone != ZoneType.Hand;

        /// <summary>The cards that were milled, as they were in the library. Those that were exiled instead count too, and those that were shuffled back do not (701.17c).</summary>
        internal IEnumerable<CardSnapshot> Milled => MovedCards.Where(m => m.Card.Cause == MoveCause.Milled && IsPublic(m.To)).Select(m => m.Card);

        /// <summary>The same cards, as long as they have not moved again.</summary>
        internal List<CardInstance> FindMilled() => Milled.Select(s => (Card: State.GetCard(s.CardId), s.ZoneChangeCount)).Where(o => o.Card.ZoneChangeCount == o.ZoneChangeCount + 1 && !o.Card.HasLeftGame).Select(o => o.Card).Distinct().ToList();

        /// <summary>For "from among them": what an effect before this one has found, in whatever public zone it is (400.7j).</summary>
        internal List<CardInstance> FindSelected() => Selected.Distinct().Select(State.GetCard).Where(o => IsPublic(o.Zone) && !o.HasLeftGame).ToList();

        /// <summary>For "that many" after permanents were exiled, also in an ability that this has set up for later.</summary>
        internal int CountExiled() => MovedCards.Count(m => m.From == ZoneType.Battlefield && m.To == ZoneType.Exile) + ExiledBefore;
        internal int ExiledBefore { get; set; }

        /// <summary>For "Do this only once each turn": whether whoever controls this has already done it with this card in this turn (603.2h).</summary>
        internal bool WasDone(object what) => Source.WasUsedThisTurn((what, ControllerId));
        internal void NoteDone(object what) => Source.UseOncePerTurn((what, ControllerId));

        private string _chosenType;

        /// <summary>For "repeat this process": set by the part that says so.</summary>
        internal bool Repeats { get; set; }

        /// <summary>Each time counts for itself, so that "if a land card was milled this way" is about the last time only.</summary>
        internal (int, int) StartOver((int Moves, int Events)? at = null)
        {
            var before = (_movesBefore, EventsBefore);
            (_movesBefore, EventsBefore) = at ?? (State.Moves.Count, State.History.Count);
            return before;
        }

        /// <summary>For rules questions that belong to a card but not to a stack item, such as static abilities.</summary>
        /// <param name="state">The game.</param>
        /// <param name="source">The card with the ability.</param>
        /// <param name="controllerId">Whose ability it is.</param>
        /// <param name="sourceSnapshot">The card as it was when the ability triggered or was used, if it may have moved since.</param>
        internal EffectContext(GameState state, CardInstance source, int controllerId, CardSnapshot sourceSnapshot = null)
        {
            State = state;
            Source = source;
            ControllerId = controllerId;
            SourceThen = sourceSnapshot;
            if (sourceSnapshot != null && sourceSnapshot.ZoneChangeCount != source.ZoneChangeCount) _snapshots[source.InstanceId] = sourceSnapshot;
        }

        /// <summary>For a spell or ability that resolves. Illegal targets have been replaced by GameTarget.None.</summary>
        internal EffectContext(IGameEffects game, StackItem item, IReadOnlyList<GameTarget> targets)
            : this(game.State, game.State.GetCard(item.SourceCardId), item.ControllerId)
        {
            Game = game;
            ExcessBefore = State.ExcessDamage;
            (_movesBefore, EventsBefore) = (State.Moves.Count, State.History.Count);
            Item = item;
            ModeChooserId = item.ModeChooserId;
            (Origin, Giver) = (item.Origin, item.Giver);
            Targets = targets;
            foreach (var target in targets)
            {
                if (target.CardId is int id && State.TryGetCard(id, out var card)) _snapshots[id] = new CardSnapshot(card);
            }
            SetTrigger(item.Trigger);
            if (item.SourceSnapshot != null && Source.ZoneChangeCount != item.SourceSnapshot.ZoneChangeCount &&
                !_snapshots.ContainsKey(Source.InstanceId))
            {
                _snapshots[Source.InstanceId] = item.SourceSnapshot;
            }
            Pay(item.PaidCards);
            item.Memory?.Restore(this);
        }

        /// <summary>What set off the ability that these questions are about.</summary>
        internal void SetTrigger(TriggerEvent happened)
        {
            Trigger = happened;
            if (happened?.SourceThen != null) _snapshots[happened.SourceThen.CardId] = happened.SourceThen;
            if (happened?.Snapshot == null) return;
            _snapshots[happened.Snapshot.CardId] = happened.Snapshot;
            IsTriggerCardStillThere = happened.IsCardStillThere || IsStillDiscarded(happened);
        }

        /// <summary>Whether a discarded card is still where it went, also after its owner did not cast it for its madness cost (400.7k).</summary>
        internal bool IsStillDiscarded(TriggerEvent happened)
        {
            if (happened.Type != TriggerType.Discards || happened.Card == null || happened.Snapshot == null) return false;
            var moves = happened.Card.ZoneChangeCount - happened.Snapshot.ZoneChangeCount;
            return moves == 0 || (moves == 1 && State.Moves.LastOrDefault(m => m.Card.CardId == happened.Card.InstanceId).Card?.Cause == MoveCause.NotCast);
        }

        /// <summary>For the "if" in "whenever ..., if ..., ...", at the moment when the event happens.</summary>
        internal static EffectContext ForEvent(GameState state, CardInstance source, TriggerEvent happened)
        {
            var context = new EffectContext(state, source, source.ControllerId) { Trigger = happened, IsTriggerCardStillThere = true };
            if (happened.Snapshot != null) context._snapshots[happened.Snapshot.CardId] = happened.Snapshot;
            // "When ~ enters, if X is 5 or more" means the X that was paid for it.
            if (happened.Type == TriggerType.EntersBattlefield && happened.Card == source) context.AnnouncedX = source.SpellX;
            return context;
        }

        public GameState State { get; }

        /// <summary>Null outside a resolution.</summary>
        public IGameEffects Game { get; }

        /// <summary>Creates tokens of one kind. The player may be asked whether other ones take their place.</summary>
        internal IEnumerable<ChoiceRequest> CreateTokens(int playerId, CardDefinition token, int count, bool isTapped = false, List<int> created = null) =>
            Game.CreateTokens(new[] { (playerId, new TokenKind(token, count, isTapped)) }, created ?? new List<int>());

        /// <summary>The same for several players. All tokens enter at the same moment.</summary>
        /// <param name="token">What everybody creates.</param>
        /// <param name="counts">Who creates how many.</param>
        /// <param name="created">Gets the new tokens, which may be others than those.</param>
        /// <param name="counters">How many +1/+1 counters each of them enters with.</param>
        internal IEnumerable<ChoiceRequest> CreateTokens(CardDefinition token, IEnumerable<(int PlayerId, int Count)> counts, List<int> created = null, int counters = 0) =>
            Game.CreateTokens(counts.Select(p => (p.PlayerId, new TokenKind(token, p.Count))).ToList(), created ?? new List<int>(), counters);

        /// <summary>The card that the spell or ability comes from.</summary>
        public CardInstance Source { get; }

        /// <summary>While the targets of an ability on the stack are checked: that card as it was when the ability triggered or was used.</summary>
        internal CardSnapshot SourceThen { get; }
        public int ControllerId { get; }

        /// <summary>
        /// In the condition of "whenever a Mountain you control enters, if you control at least five other Mountains", the card
        /// that entered. Everywhere else "other" means other than the source, and this is null.
        /// </summary>
        internal CardInstance OtherThan { get; set; }

        /// <summary>The one permanent that an effect is about to change, while it works out by how much.</summary>
        internal CardInstance Receiver { get; set; }

        /// <summary>Whether the "if" of a triggered ability is true.</summary>
        internal bool Allows(TriggeredAbility ability)
        {
            OtherThan = ability.When.Subject == TriggerSubject.Matching ? Trigger?.Card : null;
            var isMet = ability.Condition?.IsMet(this) != false;
            OtherThan = null;
            return isMet;
        }

        /// <summary>For an ability that the source only has because of another card: that card. See <see cref="Characteristics.FindOrigin"/>.</summary>
        internal (int CardId, int ZoneChanges)? Origin { get; set; }

        /// <summary>See <see cref="Ability.Giver"/>.</summary>
        internal (int CardId, int ZoneChanges)? Giver { get; set; }

        /// <summary>The spell or ability on the stack whose targets are checked or changed. Null while it is still being announced.</summary>
        internal StackItem TargetsOf { get; set; }

        /// <summary>Null outside a resolution.</summary>
        public StackItem Item { get; }
        public IReadOnlyList<GameTarget> Targets { get; internal set; } = new GameTarget[0];

        /// <summary>
        /// For delayed triggers: all targets, also those that have moved since. "That spell's mana value" is still known, but nothing
        /// more can happen to the card.
        /// </summary>
        internal IReadOnlyList<GameTarget> TargetsThen { get; set; }

        /// <summary>For divided damage and counters: how much each of the <see cref="Targets"/> gets. Empty when that was not announced.</summary>
        internal IReadOnlyList<int> Shares { get; set; } = Array.Empty<int>();

        /// <summary>What set off a triggered ability, otherwise null.</summary>
        public TriggerEvent Trigger { get; internal set; }

        /// <summary>The value chosen for {X}.</summary>
        public int X => Item?.X ?? AnnouncedX;

        /// <summary>What already took the place of the draw that this is about. It does not do so again (614.5).</summary>
        internal List<object> UsedDraws { get; } = new List<object>();

        /// <summary>For "choose an opponent": who that is.</summary>
        internal int? ChosenPlayerId { get; set; }

        /// <summary>The opponent who chooses the modes, or null when the controller does.</summary>
        internal int? ModeChooserId { get; set; }

        /// <summary>For what is chosen as a permanent enters: what has to be written down on it once it is there.</summary>
        internal List<Action<CardInstance>> OnEntering { get; } = new List<Action<CardInstance>>();

        /// <summary>For the same: what enters together with it, and so is not there yet.</summary>
        internal IReadOnlyList<CardInstance> EntersWith { get; set; } = Array.Empty<CardInstance>();

        /// <summary>X while the spell or ability is still being cast or used.</summary>
        internal int AnnouncedX { get; set; }

        /// <summary>True as long as X can still become any number, so that every target that some X allows counts.</summary>
        internal bool IsXOpen { get; set; }

        /// <summary>Cards that an earlier effect found, chose or created, for "that card" and "those cards".</summary>
        public List<int> Selected { get; } = new List<int>();

        /// <summary>What an earlier effect has looked at, revealed or exiled from libraries, for "the rest".</summary>
        internal LibraryPile Pile { get; set; }

        /// <summary>Who voted for what: the number of the word, or the id of the card.</summary>
        internal List<(int PlayerId, int Choice)> Votes { get; } = new List<(int PlayerId, int Choice)>();

        /// <summary>The player who has just said yes to "each player may ...".</summary>
        internal int? DecidingPlayerId { get; set; }

        /// <summary>All players who said yes, while they do it at the same time (101.4). Null when it is about one player.</summary>
        internal IReadOnlyList<int> DecidingPlayers { get; set; }

        /// <summary>A number for one of several players. "That player" and "they" in it are that player.</summary>
        internal int EvaluateFor(PlayerState player, Amount amount)
        {
            var (one, all) = (DecidingPlayerId, DecidingPlayers);
            CurrentPlayerId = player.PlayerId;
            if (all != null) (DecidingPlayerId, DecidingPlayers) = (player.PlayerId, null);
            var number = amount.Evaluate(this);
            (DecidingPlayerId, DecidingPlayers) = (one, all);
            return number;
        }

        /// <summary>
        /// The creature type that "the chosen type" means: from an effect that has just asked for one, or else from
        /// when the source entered. Null when nothing was chosen.
        /// </summary>
        internal string ChosenType
        {
            get => _chosenType ?? (_snapshots.TryGetValue(Source.InstanceId, out var snapshot) && snapshot.ZoneChangeCount != Source.ZoneChangeCount
                ? snapshot.ChosenType : Source.ChosenType);
            set => _chosenType = value;
        }

        /// <summary>How much an earlier effect did, for example the cards it discarded.</summary>
        public int LastAmount { get; set; }

        /// <summary>The amounts that do not change any more while this resolves. See <see cref="Amount.Once"/>.</summary>
        internal Dictionary<Amount, int> Settled { get; } = new Dictionary<Amount, int>();

        /// <summary>Damage that was prevented, while what else happens then is done. "That source" is what would have dealt it.</summary>
        internal DamagePart Prevented { get; set; }
        internal int PreventedAmount { get; set; }

        /// <summary>Whether the controller won the last clash.</summary>
        internal bool HasWonClash { get; set; }

        /// <summary>A number that the player chose, or how much energy was paid, for "that many" and "the amount of {E} paid this way".</summary>
        internal int ChosenNumber { get; set; }

        /// <summary>How much excess damage there was in this game before this spell or ability began to resolve.</summary>
        internal int ExcessBefore { get; }

        /// <summary>For "for each flip you won": which of the coins that were flipped last were won.</summary>
        internal IReadOnlyList<bool> Flips { get; set; } = Array.Empty<bool>();

        /// <summary>What the dice of this effect show.</summary>
        internal IReadOnlyList<int> DieResults { get; set; } = Array.Empty<int>();
        internal int DieResult => DieResults.Sum();

        /// <summary>For cards that a later part of the same effect asks about by name, such as "a land card exiled this way".</summary>
        private readonly Dictionary<string, List<int>> _named = new Dictionary<string, List<int>>();
        internal void RememberAs(string name, IEnumerable<int> cardIds) => _named[name] = cardIds.ToList();
        internal IReadOnlyDictionary<string, List<int>> Named => _named.ToDictionary(n => n.Key, n => n.Value.ToList());
        internal IReadOnlyList<int> Recalled(string name) => _named.TryGetValue(name, out var ids) ? ids : new List<int>();

        /// <summary>The same for each player, for "each player discards their hand, then draws that many cards".</summary>
        internal Dictionary<int, int> AmountByPlayer { get; } = new Dictionary<int, int>();

        /// <summary>For "choose friend or foe": what was chosen for each player.</summary>
        internal Dictionary<int, bool> IsFriend { get; } = new Dictionary<int, bool>();

        /// <summary>The player an effect on several players is about right now.</summary>
        internal int? CurrentPlayerId { get; set; }
        internal Dictionary<int, CardSnapshot> Snapshots => _snapshots;

        /// <summary>While targets and costs of a spell are being chosen, and not later when it resolves.</summary>
        internal bool IsAnnouncing { get; set; }

        /// <summary>How often a cost such as multikicker is paid, while a spell is announced or new targets are chosen for one. Null otherwise.</summary>
        internal Func<string, int> AnnouncedTimes { get; set; }

        /// <summary>The way in which a spell is being cast, while it is announced. Null otherwise.</summary>
        internal Func<string> AnnouncedOption { get; set; }

        /// <summary>The face that is being cast, while a spell is announced. Null otherwise.</summary>
        internal int? AnnouncedFaceIndex { get; set; }

        /// <summary>The colors of the source, or those of the spell while it is announced and still lies somewhere else.</summary>
        internal IReadOnlyCollection<ManaType> SpellColors =>
            AnnouncedFaceIndex is int face ? Source.AsSpell(face, () => Source.Effective.Colors) : Source.Effective.Colors;

        /// <summary>For costs that depend on the target: whether they can be paid when this card is chosen.</summary>
        internal System.Func<GameTarget, bool> CanPayWithTarget { get; set; }

        /// <summary>
        /// False when the card that triggered the ability has moved on since, for example when it was exiled from
        /// the graveyard before "return it to its owner's hand".
        /// </summary>
        internal bool IsTriggerCardStillThere { get; set; }

        /// <summary>False when the source has changed zones since the ability was put on the stack.</summary>
        internal bool IsSourceStillThere => Item?.SourceSnapshot == null || Item.SourceSnapshot.ZoneChangeCount == Source.ZoneChangeCount || IsAuraThatFellOff;

        /// <summary>Whether the source is saddled, or was when it left the battlefield.</summary>
        internal bool IsSourceSaddled => IsSourceStillThere ? Source.IsSaddled : Remember(Source).IsSaddled;
        internal bool IsSourceMonstrous => IsSourceStillThere ? Source.IsMonstrous : Remember(Source).IsMonstrous;
        internal bool IsSourceTapped => IsSourceStillThere ? Source.IsTapped : Remember(Source).IsTapped;
        /// <summary>"The player or planeswalker it's attacking", also after it has left combat. None when it attacks a battle.</summary>
        internal GameTarget FindAttacked(CardInstance attacker)
        {
            var target = Remember(attacker).Attacks;
            return target.CardId is int id && !(State.GetCard(id) is CardInstance card && card.Zone == ZoneType.Battlefield && card.Effective.HasType("Planeswalker")) ? GameTarget.None : target;
        }

        internal bool IsSourceAttacking => IsSourceStillThere ? State.Combat?.Attackers.Any(a => a.CardId == Source.InstanceId) == true : !Remember(Source).Attacks.Equals(GameTarget.None);

        /// <summary>Whether the source is equipped or enchanted, or was when it left the battlefield.</summary>
        internal bool HasSource(string attachment) => IsSourceStillThere
            ? State.Battlefield.Any(e => e.AttachedToId == Source.InstanceId && e.Face.HasType(attachment)) : Remember(Source).Attachments.Any(a => a.Type == attachment);

        /// <summary>The counters on the source, or those that it had when it left the battlefield (608.2h).</summary>
        internal IReadOnlyDictionary<string, int> SourceCounters => IsSourceStillThere ? Source.Counters : Remember(Source).Counters;
        internal int CountOnSource(string type) => SourceCounters.TryGetValue(type, out var count) ? count : 0;

        /// <summary>
        /// For "if this is the second time this ability has resolved this turn", this time included. A permanent that has left and come back is a
        /// new one, and its ability begins to count again (400.7).
        /// </summary>
        internal int CountResolutions() => Item?.Ability == null ? 0 : Source.GetResolutions(Item.Ability, Item.SourceSnapshot?.ZoneChangeCount ?? Source.ZoneChangeCount);

        /// <summary>
        /// "When enchanted creature dies, return this card to its owner's hand": the Aura goes to the graveyard because of that
        /// death, and its ability still finds it there (400.7).
        /// </summary>
        private bool IsAuraThatFellOff => Source.Zone == ZoneType.Graveyard && Source.ZoneChangeCount == Item.SourceSnapshot.ZoneChangeCount + 1 &&
            Item.SourceSnapshot.Looks.HasType("Aura") && Item.Ability is TriggeredAbility ability && ability.When.Subject == TriggerSubject.Attached &&
            (ability.When.Type == TriggerType.Dies || ability.When.Type == TriggerType.LeavesBattlefield);

        /// <summary>
        /// The card as it is if it has not moved, or else as it was when this effect last knew it. For a permanent that is the
        /// moment in which it left the battlefield, and not the one in which an ability triggered for it (608.2h).
        /// </summary>
        public CardSnapshot Remember(CardInstance card)
        {
            // "Return ~ to its owner's hand. If you do, create a number of tokens equal to its toughness."
            if (!_snapshots.TryGetValue(card.InstanceId, out var snapshot) && card == Source && card.Zone != ZoneType.Battlefield) snapshot = Item?.SourceSnapshot;
            return snapshot == null || snapshot.ZoneChangeCount == card.ZoneChangeCount ? new CardSnapshot(card)
                : card.LastKnown?.ZoneChangeCount == snapshot.ZoneChangeCount ? card.LastKnown : snapshot;
        }

        /// <summary>"Put its counters on ...": so many of each kind on each of these cards, all at the same time.</summary>
        /// <param name="counters">Null for none.</param>
        internal void PutCounters(IEnumerable<CardInstance> cards, IEnumerable<KeyValuePair<string, int>> counters)
        {
            if (counters == null) return;
            var (there, kinds) = (cards.ToList(), counters.Where(k => k.Value > 0).OrderBy(k => k.Key, StringComparer.Ordinal).ToList());
            Game.PutTogether(() =>
            {
                foreach (var card in there) foreach (var kind in kinds) Game.AddCounters(card.InstanceId, kind.Key, kind.Value);
            });
        }

        /// <summary>For "it was dealt damage this turn": whether that happened to the card as it is, or as it was when it left, and not before it was there (400.7).</summary>
        internal bool HappenedTo(CardInstance card, TriggerEvent happened) => happened.Card == card && happened.Snapshot != null &&
            (happened.Snapshot.ZoneChangeCount == Remember(card).ZoneChangeCount || (Trigger?.Card == card && Trigger.Snapshot?.ZoneChangeCount == happened.Snapshot.ZoneChangeCount));

        internal bool HappenedToSource(TriggerEvent happened) => HappenedTo(Source, happened);

        /// <summary>For what a mana ability does after its mana, such as "This creature becomes that color": the types of mana that it made.</summary>
        internal IReadOnlyList<ManaType> ManaMade { get; set; } = Array.Empty<ManaType>();

        /// <summary>For "dealt damage by this creature this turn": whether it was this very object that did it (400.7).</summary>
        internal bool WasDoneBySource(TriggerEvent happened) => happened.Source == Source && happened.SourceThen?.ZoneChangeCount == Remember(Source).ZoneChangeCount;

        /// <summary>
        /// After cards were put onto the battlefield: "that creature's toughness" is about what entered, but "that card's mana value"
        /// about the card as it was before, also when it could not enter.
        /// </summary>
        /// <param name="before">The cards as they were before.</param>
        internal void MeetAgain(IReadOnlyList<CardSnapshot> before)
        {
            CardsPut = before;
            foreach (var id in Selected) _snapshots[id] = new CardSnapshot(State.GetCard(id));
        }

        /// <summary>The cards that were just put onto the battlefield, or should have been, as they were before.</summary>
        internal IReadOnlyList<CardSnapshot> CardsPut { get; private set; } = Array.Empty<CardSnapshot>();

        /// <summary>A card that a cost was about, such as the creature that was tapped: as it is by now, or as it was when it left (608.2h).</summary>
        internal CardSnapshot Update(CardSnapshot paid)
        {
            var card = State.GetCard(paid.CardId);
            return card.ZoneChangeCount == paid.ZoneChangeCount ? new CardSnapshot(card) : card.LastKnown?.ZoneChangeCount == paid.ZoneChangeCount ? card.LastKnown : paid;
        }

        /// <summary>How much mana was spent on spells that are gone, for an effect that happens later. By the number of the card.</summary>
        internal Dictionary<int, int> SpentBefore { get; } = new Dictionary<int, int>();

        /// <summary>How much mana was spent to cast a spell, also when it has just been countered.</summary>
        internal int CountManaSpent(CardInstance card) => SpentBefore.TryGetValue(card.InstanceId, out var spent) ? spent : Remember(card).ManaSpent?.Count ?? 0;

        /// <summary>The permanent that a static ability is changing right now, for "each creature gets +1/+1 for each other creature that ...".</summary>
        internal CardInstance Affected { get; set; }

        /// <summary>Who controlled the spells and abilities that were targeted on the stack, by the number of the target.</summary>
        internal Dictionary<int, int> TargetControllers { get; } = new Dictionary<int, int>();

        /// <summary>What was sacrificed, discarded and so on for this, for "the sacrificed creature's power".</summary>
        internal List<(CostKind Kind, CardSnapshot Card)> Paid { get; } = new List<(CostKind, CardSnapshot)>();

        /// <summary>Remembers how cards looked before they were used up.</summary>
        internal void Pay(IEnumerable<(CostKind Kind, CardSnapshot Card)> cards)
        {
            foreach (var paid in cards)
            {
                Paid.Add(paid);
                _snapshots[paid.Card.CardId] = paid.Card;
            }
        }

        public PlayerState Controller => State.GetPlayer(ControllerId);

        /// <summary>What stands for the player whose card it is in a question to somebody else.</summary>
        internal const string ControllerMark = "<controller>";

        /// <summary>
        /// Puts names into a question that was written while the card was read. What was targeted was chosen before, so its name says more than
        /// "target creature". An ability in quotation marks belongs to something else, which does not have the name of this card.
        /// </summary>
        /// <param name="question">The question.</param>
        /// <param name="reword">What was done to the words of the question before, or null for nothing.</param>
        internal string FillIn(string question, Func<string, string> reword = null)
        {
            var owner = question.StartsWith("Create", StringComparison.OrdinalIgnoreCase) ? "this token" : "this creature";
            question = Regex.Replace(question, "\"[^\"]*\"", quoted => quoted.Value.Replace("~", owner));
            question = question.Replace("~", Source.Name).Replace(ControllerMark, Controller.Name).Replace("the permanent named ", "");
            var from = 0;
            for (var i = 0; Item != null && i < Item.TargetSpecs.Count && i < Item.Targets.Count; i++)
            {
                if (Item.Targets[i].IsNone) continue;
                var text = Item.TargetSpecs[i].Text.Replace("~", Source.Name);
                var either = Regex.Escape(text) + (reword == null ? "" : "|" + Regex.Escape(reword(text)));
                var words = new Regex($@"(?:\b(?:another|a second|up to one(?: other)?) )?\b(?:{either})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Match(question, from);
                if (!words.Success) continue;
                var name = State.NameOf(Item.Targets[i]);
                question = question.Substring(0, words.Index) + name + question.Substring(words.Index + words.Length);
                from = words.Index + name.Length;
            }
            return question;
        }
    }
}

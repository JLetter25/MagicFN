using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>What the game is waiting for.</summary>
    public enum DecisionType
    {
        /// <summary>Nothing. Only the case before the game starts and after it ends.</summary>
        None,
        Priority,
        Choice,
        DeclareAttackers,
        DeclareBlockers,
        /// <summary>The attacking player divides the damage of <see cref="GameState.AssigningCardId"/>.</summary>
        AssignDamage
    }

    /// <summary>
    /// Everything there is to know about a game at one moment. It can be read from anywhere, but only
    /// <see cref="Engine.GameEngine"/> changes it.
    /// </summary>
    public sealed class GameState
    {
        private readonly Dictionary<int, CardInstance> _cards = new Dictionary<int, CardInstance>();
        private readonly List<StackItem> _stack = new List<StackItem>();
        private int _battlefieldVersion = -1;
        private int _givenVersion = -1;
        private IReadOnlyList<(CardInstance Source, GivenAbilities Given)> _given;
        private int _typeChangesVersion = -1;
        private IReadOnlyList<(CardInstance Source, StaticAbility Ability)> _typeChanges;

        internal GameState(int seed, IReadOnlyList<PlayerState> players, Engine.MatchRules rules)
        {
            Seed = seed;
            Random = new DeterministicRandom(seed);
            Players = players;
            Rules = rules;
            foreach (var player in players) player.Game = this;
        }

        public int Seed { get; }

        /// <summary>What the players agreed on before the game.</summary>
        public Engine.MatchRules Rules { get; }

        /// <summary>All players in turn order, including those who have lost.</summary>
        public IReadOnlyList<PlayerState> Players { get; }
        public IReadOnlyCollection<CardInstance> Cards => _cards.Values;

        /// <summary>The last item is the top of the stack and resolves first.</summary>
        public IReadOnlyList<StackItem> Stack => _stack;

        public int StartingPlayerId { get; internal set; }

        /// <summary>Counts every player's turn: in a four-player game the first player's second turn is turn 5.</summary>
        public int TurnNumber { get; internal set; }
        public int ActivePlayerId { get; internal set; }
        public TurnStep Step { get; internal set; }
        public TurnPhase Phase => Step.GetPhase();

        /// <summary>Null when nobody is attacking.</summary>
        public CombatState Combat { get; internal set; }

        /// <summary>Whether something can be put onto the battlefield attacking now, also when no creature was declared as an attacker (508.4, 508.8).</summary>
        internal bool CanJoinAttack => Combat != null || (Step == TurnStep.DeclareAttackers && HasTakenTurnBasedActions);

        public DecisionType Decision { get; internal set; }

        /// <summary>Who has to act now. Only meaningful while <see cref="Decision"/> is not None.</summary>
        public int DecisionPlayerId { get; internal set; }

        /// <summary>
        /// Who makes that decision. This is <see cref="DecisionPlayerId"/>, except while somebody else controls that player (724).
        /// The action is still one of the controlled player, who uses their own cards and mana for it.
        /// </summary>
        public int DeciderId => GetDecider(DecisionPlayerId);

        /// <summary>Whoever makes the decisions of the player now, which is usually the player.</summary>
        public int GetDecider(int playerId)
        {
            // Whoever controls them can be controlled as well. Two players cannot decide for each other forever.
            for (var i = 0; i < Players.Count && Players[playerId].ControlledById is int other; i++) playerId = other;
            return playerId;
        }

        /// <summary>Set exactly while <see cref="Decision"/> is Choice.</summary>
        public PendingChoice PendingChoice { get; internal set; }

        /// <summary>The attacker whose damage has to be divided. Set exactly while <see cref="Decision"/> is AssignDamage.</summary>
        public int? AssigningCardId { get; internal set; }
        public int? PriorityPlayerId => Decision == DecisionType.Priority ? DecisionPlayerId : (int?)null;

        /// <summary>What resolved spells and abilities have changed for a while.</summary>
        public IReadOnlyList<ContinuousEffect> ContinuousEffects => MutableContinuousEffects;

        /// <summary>Who takes extra turns after this one. The last one goes first.</summary>
        public IReadOnlyList<int> ExtraTurns => MutableExtraTurns.Select(t => t.PlayerId).ToList();

        /// <summary>Something has ended the turn, so that the cleanup step comes next.</summary>
        internal bool IsTurnEnding { get; set; }

        /// <summary>Whether an effect ended the combat phase, so that the game goes on with the phase after it.</summary>
        internal bool IsCombatEnding { get; set; }

        public bool IsGameOver { get; internal set; }

        /// <summary>Null while the game is running, and after a draw.</summary>
        public int? WinnerId { get; internal set; }

        public IEnumerable<PlayerState> LivingPlayers => Players.Where(p => !p.HasLost);
        public IEnumerable<CardInstance> Battlefield => Players.SelectMany(p => p.Battlefield);

        /// <summary>The name that an Aura, an Equipment or an earlier effect gives to a permanent, or null. Asked very often, so it makes no lists.</summary>
        /// <param name="card">The permanent.</param>
        /// <param name="hasCreatureNames">Whether something gives it the names of all nonlegendary creature cards (612.7).</param>
        internal string FindNewName(CardInstance card, out bool hasCreatureNames)
        {
            hasCreatureNames = false;
            var (found, when) = ((string)null, -1);
            foreach (var player in Players)
            {
                foreach (var aura in player.Battlefield)
                {
                    if (aura.AttachedToId != card.InstanceId) continue;
                    var behavior = aura.Face.Behavior;
                    hasCreatureNames |= behavior.GivesCreatureNames;
                    if (aura.Timestamp <= when) continue;
                    if ((behavior.NewNameOfHost ?? (behavior.NamesHostAsChosen ? aura.ChosenName : null)) is string name) (found, when) = (name, aura.Timestamp);
                }
            }
            foreach (var effect in MutableContinuousEffects)
            {
                if (effect.Change.Name != null && effect.Timestamp > when && effect.Affects(card)) (found, when) = (effect.Change.Name, effect.Timestamp);
            }
            return found;
        }

        private (int Cards, IReadOnlyList<string> Names) _creatureNames;

        /// <summary>
        /// The names of all nonlegendary creature cards that are in this game, also of their other faces, and one name for all the others. So everything with all of these names has the same name.
        /// </summary>
        internal IReadOnlyList<string> CreatureNames
        {
            get
            {
                if (_creatureNames.Cards != _cards.Count)
                {
                    var faces = _cards.Values.Where(c => !c.IsToken).Select(c => c.Definition).Distinct().SelectMany(d => Enumerable.Range(0, Math.Max(1, d.CardFaces.Length)).Select(i => CardCharacteristics.Of(d, i)));
                    _creatureNames = (_cards.Count, faces.Where(f => f.IsCreature && !f.IsLegendary).SelectMany(f => f.Names).Append("All nonlegendary creature cards").Distinct().ToArray());
                }
                return _creatureNames.Names;
            }
        }

        // The rest is the engine's place in the rules between two decisions.
        internal DeterministicRandom Random { get; }
        internal int NextId { get; set; } = 1;
        internal bool HasTakenTurnBasedActions { get; set; }
        internal int NextPriorityPlayerId { get; set; }
        internal bool CleanupNeedsPriority { get; set; }

        /// <summary>What a player has to do because something has just happened, before anything else. See <see cref="Cards.CardBehavior.AsHappens"/>.</summary>
        internal Queue<(int PlayerId, Func<IEnumerable<ChoiceRequest>> Do)> AsItHappened { get; } = new Queue<(int, Func<IEnumerable<ChoiceRequest>>)>();

        /// <summary>What waits until somebody has decided about it. The first one comes first.</summary>
        internal List<HeldEvent> HeldEvents { get; } = new List<HeldEvent>();
        internal List<OpenOrder> OpenOrders { get; } = new List<OpenOrder>();

        /// <summary>Of several legendary permanents with the same name, those that their controllers keep. The others go once all of that is decided.</summary>
        internal List<CardInstance> KeptLegends { get; } = new List<CardInstance>();

        /// <summary>What saves permanents with lethal damage, for those that have more than one such thing. It happens once all of that is decided.</summary>
        internal Dictionary<CardInstance, Substitute> ChosenSubstitutes { get; } = new Dictionary<CardInstance, Substitute>();

        /// <summary>Whether somebody still has to decide what happens to a card, where it goes, or in which order several cards lie there.</summary>
        internal bool IsMoveOpen => HeldEvents.Count > 0 || OpenOrders.Count > 0;

        /// <summary>
        /// Cards that have just been drawn and have an ability for being revealed: their own, which is miracle, or one of a permanent.
        /// Their owner decides at once whether to reveal them.
        /// </summary>
        internal List<(CardInstance Card, int ZoneChangeCount, Cards.TriggeredAbility Ability, CardInstance Source)> Miracles { get; } = new List<(CardInstance, int, Cards.TriggeredAbility, CardInstance)>();
        internal List<StackItem> MutableStack => _stack;
        internal List<ContinuousEffect> MutableContinuousEffects { get; } = new List<ContinuousEffect>();
        /// <summary>Whether the turn that is being played was added by an effect.</summary>
        public bool IsExtraTurn => ThisExtraTurn != null;

        /// <summary>The turn that is being played, if an effect has added it, or null.</summary>
        internal ExtraTurn ThisExtraTurn { get; set; }
        internal List<ExtraTurn> MutableExtraTurns { get; } = new List<ExtraTurn>();
        /// <summary>What abilities of permanents have exiled, for "the exiled card" and "until ~ leaves the battlefield".</summary>
        internal List<LinkedExile> LinkedExiles { get; } = new List<LinkedExile>();

        /// <summary>Permanents that stay phased out until another one leaves the battlefield.</summary>
        internal List<(CardInstance Card, CardInstance Until, int ZoneChanges, bool ReturnsTapped)> LinkedPhases { get; } = new List<(CardInstance, CardInstance, int, bool)>();

        /// <summary>Exiled cards whose time is up. They return before anything else happens.</summary>
        internal List<LinkedExile> CardsToReturn { get; } = new List<LinkedExile>();
        internal List<PendingTrigger> PendingTriggers { get; } = new List<PendingTrigger>();
        internal bool HasOfferedOpeningCards { get; set; }

        /// <summary>How often the game has begun anew because of an effect. Turns are counted from 1 each time.</summary>
        public int Restarts { get; private set; }

        /// <summary>For "leaving in exile all cards exiled with ~. Then put those cards onto the battlefield under your control." Null when nothing waits for that.</summary>
        internal (int PlayerId, IReadOnlyList<int> CardIds)? KeptByRestart { get; set; }

        /// <summary>Every spell that was cast this game, by the player who cast it.</summary>
        internal List<(int PlayerId, string Name)> SpellsCast { get; } = new List<(int, string)>();

        /// <summary>Permanents that are a copy of something else for a while, in the order in which that began.</summary>
        internal List<CopyForAWhile> CopiesForAWhile { get; } = new List<CopyForAWhile>();

        internal List<DelayedTrigger> DelayedTriggers { get; } = new List<DelayedTrigger>();

        /// <summary>Everything that has happened this turn, for "if a creature died this turn" and "their second spell each turn".</summary>
        internal List<TriggerEvent> History { get; } = new List<TriggerEvent>();

        /// <summary>What happened in the turns before this one, the latest last, and whose turns they were. Only the last few are kept.</summary>
        internal List<(int PlayerId, List<TriggerEvent> Events)> PastTurns { get; } = new List<(int, List<TriggerEvent>)>();

        /// <summary>Every card that changed zones this turn, as it was before that. For "exiled this way".</summary>
        internal List<(CardSnapshot Card, ZoneType From, ZoneType To)> Moves { get; } = new List<(CardSnapshot, ZoneType, ZoneType)>();
        internal int CombatsThisTurn { get; set; }

        /// <summary>"Second main phase" counts all main phases of the turn, also additional ones (505.1b).</summary>
        internal int MainPhasesThisTurn { get; set; }

        /// <summary>For "dealt combat damage this game by a creature named ...": the names, and whom they have hurt.</summary>
        internal HashSet<(string Name, int PlayerId)> CombatDamageThisGame { get; } = new HashSet<(string Name, int PlayerId)>();

        /// <summary>For "you choose which creatures attack this turn": who does it, and which creatures they have chosen in this combat.</summary>
        internal int? AttacksChosenBy { get; set; }
        internal IReadOnlyCollection<int> ChosenAttackers { get; set; }

        /// <summary>For "you choose which creatures block this turn": who does it, and whether only for their opponents. The last one counts.</summary>
        internal List<(int PlayerId, bool OnlyOpponents)> BlocksChosenBy { get; } = new List<(int PlayerId, bool OnlyOpponents)>();
        internal int? FindWhoChoosesBlocks(int defenderId) => BlocksChosenBy.Where(b => !b.OnlyOpponents || b.PlayerId != defenderId).Select(b => (int?)b.PlayerId).LastOrDefault();

        /// <summary>All damage beyond what was lethal, in the whole game. Effects look at how much it grows.</summary>
        internal int ExcessDamage { get; set; }

        /// <summary>True at night, false by day, and null as long as nothing has asked for either.</summary>
        public bool? IsNight { get; internal set; }

        /// <summary>Whose turn it was before this one.</summary>
        internal int LastActivePlayerId { get; set; } = -1;

        /// <summary>How many spells each player cast during the turn before this one. Players who cast none are not in it.</summary>
        internal IReadOnlyDictionary<int, int> SpellsLastTurn { get; set; } = new Dictionary<int, int>();

        /// <summary>For "after this phase, there is an additional combat phase".</summary>
        internal List<TurnStep> ExtraPhases { get; } = new List<TurnStep>();
        internal TurnStep? StepAfterExtraPhases { get; set; }

        /// <summary>How many more upkeep steps follow this one, for "an additional upkeep step after this step".</summary>
        internal int MoreUpkeeps { get; set; }

        /// <summary>For an upkeep step that was added after another phase. No draw step follows it.</summary>
        internal bool IsLoneUpkeep { get; set; }

        /// <summary>For "there is an additional end step after this step".</summary>
        internal int MoreEndSteps { get; set; }
        /// <summary>
        /// What happens to the next damage that a permanent would deal, whomever it hits, such as by Impulsive Maneuvers. How many times as much it
        /// is, or 0 when it is prevented, and null when nothing is waiting for it.
        /// </summary>
        public int? FindNextDamage(CardInstance dealer)
        {
            var waiting = RuleEffects.Select(e => e.Ability.Rule).Where(r => r?.Type == RuleType.Damage && r.Shield != null && !r.Shield.IsUsed && r.Shield.Left == null && r.Taker == null && r.PreventsOnly == null && r.PreventsHalf == null &&
                r.LeavesDamage == 0 && r.HarmedOnly == null && r.HarmedCards == null && r.HarmedSideOf == null && !r.OnlyToPlayers && !r.OnlyToPermanents && r.DealtBy?.Any(d => d.Is(dealer)) == true).ToList();
            return waiting.Count == 0 ? (int?)null : waiting.Any(r => r.Prevents) ? 0 : waiting.Aggregate(1, (times, r) => Math.Min(times * r.Times, 1000));
        }

        internal List<RuleEffect> RuleEffects { get; } = new List<RuleEffect>();
        internal List<PlayPermission> PlayPermissions { get; } = new List<PlayPermission>();

        /// <summary>Tokens outside the battlefield, which are about to cease to exist.</summary>
        internal List<CardInstance> StrayTokens { get; } = new List<CardInstance>();

        /// <summary>Whose turn it was before any extra turns, because the normal order goes on from there.</summary>
        internal int LastNormalTurnPlayerId { get; set; }

        /// <summary>
        /// Goes up whenever something changes that characteristics can depend on. They are only worked out again
        /// when somebody asks for them after that.
        /// </summary>
        internal int Version { get; private set; }

        /// <summary>Lets the engine count recalculations.</summary>
        internal Action Recalculating { get; set; }

        public PlayerState GetPlayer(int playerId) => Players[playerId];
        public CardInstance GetCard(int cardId) => _cards[cardId];

        /// <summary>What to call a target: the name of the player or card, or "Sol Ring's ability".</summary>
        public string NameOf(GameTarget target)
        {
            if (target.PlayerId is int playerId) return GetPlayer(playerId).Name;
            if (target.CardId is int cardId) return GetCard(cardId).Name;
            if (target.AbilityId is int abilityId) return (Stack.FirstOrDefault(i => i.Id == abilityId)?.Name ?? "a former permanent") + "'s ability";
            return "nothing";
        }

        public bool TryGetCard(int cardId, out CardInstance card) =>
            _cards.TryGetValue(cardId, out card) && !card.HasLeftGame;

        /// <summary>Living players in turn order, beginning with the given player if they are still in the game.</summary>
        public IEnumerable<PlayerState> TurnOrderFrom(int playerId) =>
            Enumerable.Range(0, Players.Count).Select(i => Players[(playerId + i) % Players.Count]).Where(p => !p.HasLost);

        /// <summary>Forgets everything about the game so far, except for who has already lost. The cards of the new one have to be added again.</summary>
        internal void Restart()
        {
            Restarts++;
            foreach (var player in Players) player.Restart(Rules.StartingLife);
            (Combat, PendingChoice, Resolving, Paying, AssigningCardId, Decision, DecisionPlayerId) = (null, null, null, null, null, DecisionType.None, 0);
            (TurnNumber, ActivePlayerId, StartingPlayerId, LastActivePlayerId, LastNormalTurnPlayerId, NextPriorityPlayerId, Step) = (0, 0, 0, -1, 0, 0, TurnStep.Setup);
            (IsTurnEnding, IsCombatEnding, HasTakenTurnBasedActions, CleanupNeedsPriority, HasOfferedOpeningCards, IsLoneUpkeep) = (false, false, false, false, false, false);
            (IsGameOver, WinnerId, AttacksChosenBy, ChosenAttackers, StepAfterExtraPhases, ThisExtraTurn, IsNight, MonarchId, InitiativeId, KeptByRestart) = (false, null, null, null, null, null, null, null, null, null);
            (CombatsThisTurn, MainPhasesThisTurn, ExcessDamage, MoreUpkeeps, MoreEndSteps) = (0, 0, 0, 0, 0);
            SpellsLastTurn = new Dictionary<int, int>();
            foreach (var list in new System.Collections.IList[]
            {
                _stack, HeldEvents, OpenOrders, KeptLegends, _orderWatchers, Miracles, MutableContinuousEffects, MutableExtraTurns, LinkedExiles, LinkedPhases, BlocksChosenBy, CardsToReturn, PendingTriggers, SpellsCast, CopiesForAWhile,
                DelayedTriggers, History, PastTurns, Moves, ExtraPhases, RuleEffects, PlayPermissions, StrayTokens
            }) list.Clear();
            CombatDamageThisGame.Clear();
            ChosenSubstitutes.Clear();
            Touch();
        }

        /// <summary>The spell or ability that resolves right now, or null.</summary>
        internal StackItem Resolving { get; set; }

        /// <summary>"Spells and abilities your opponents control can't cause you to sacrifice permanents": whether what resolves now cannot make a player do that.</summary>
        /// <param name="player">Who would do it.</param>
        /// <param name="what">"discard", "sacrifice" or "exile".</param>
        /// <param name="card">Which card it would be, or null for any.</param>
        internal bool IsKeptFrom(PlayerState player, string what, CardInstance card = null) => Resolving is StackItem item && FindRules(RuleType.CannotMakeYou, player).Any(r => r.Ability.Rule.Keyword == what &&
            (r.Ability.Rule.OnlyOwnTriggers ? item.ControllerId == player.PlayerId && item.Ability is TriggeredAbility : item.ControllerId != player.PlayerId) && (card == null || r.Fits(r.Ability.Rule.Cards, card)));

        internal void AddCard(CardInstance card)
        {
            _cards.Add(card.InstanceId, card);
            foreach (var zone in new[] { ZoneType.Graveyard, ZoneType.Library }) if (CardOrders.IsAboutOrder(card.Definition, zone)) _orderWatchers.Add((card, zone));
        }

        /// <summary>The cards for which it matters in which order others lie in a graveyard, or on the bottom of a library.</summary>
        private readonly List<(CardInstance Card, ZoneType Zone)> _orderWatchers = new List<(CardInstance, ZoneType)>();

        /// <summary>Whether a player knows of a card that looks at the order in this zone: one of their own, or an open one.</summary>
        internal bool IsOrderNoticed(int playerId, ZoneType zone) => _orderWatchers.Any(w => w.Zone == zone && !w.Card.HasLeftGame &&
            (w.Card.OwnerId == playerId || (w.Card.Zone != ZoneType.Hand && w.Card.Zone != ZoneType.Library && !w.Card.IsHidden && !w.Card.IsFaceDown)));

        internal void Touch() => Version++;

        /// <summary>
        /// Works out how much life a player would lose in the end, by damage from a permanent or, without one, by paying life. The engine sets this,
        /// because it knows what changes damage.
        /// </summary>
        internal Func<PlayerState, CardInstance, int, int> CountLostLife { get; set; }

        /// <summary>
        /// What a player is making mana for by hand at this moment (605.3a). Null at any other time, also while they have priority. What it needs
        /// besides mana cannot be used up for the mana.
        /// </summary>
        internal Engine.Announcement Paying
        {
            get => _paying;
            set => (_paying, IsPaying) = (value, value != null);
        }
        private Engine.Announcement _paying;

        /// <summary>Whether somebody is in the middle of a payment, where they can use mana abilities but nothing that takes priority.</summary>
        internal bool IsPaying { get; set; }

        /// <summary>Answers a question that changes nothing. What <see cref="Recall"/> finds meanwhile is kept until the end of it.</summary>
        internal T Ask<T>(Func<T> find)
        {
            if (_recalled != null) return find();
            _recalled = new Dictionary<object, object>();
            try
            {
                return find();
            }
            finally
            {
                _recalled = null;
            }
        }

        /// <summary>Works something out that is needed for many cards, such as all the mana that a player could make. During <see cref="Ask"/> once is enough.</summary>
        /// <param name="key">What it is.</param>
        /// <param name="find">Works it out.</param>
        internal T Recall<T>(object key, Func<T> find)
        {
            if (_recalled == null) return find();
            ForgetOld();
            if (_recalled.TryGetValue(key, out var known)) return (T)known;
            var found = find();
            // It may have looked at the game as if something was different. By now everything is as it was.
            ForgetOld();
            _recalled[key] = found;
            return found;

            void ForgetOld()
            {
                if (_recalledVersion != Version) _recalled.Clear();
                _recalledVersion = Version;
            }
        }

        private Dictionary<object, object> _recalled;
        private int _recalledVersion;

        /// <summary>
        /// Works something out as if a card had already left its zone. A spell that is being cast is on the stack while its cost is
        /// determined (601.2a, 601.2f), so it no longer counts among the cards in a hand or a graveyard.
        /// </summary>
        /// <param name="card">It stays where it is.</param>
        /// <param name="changesOthers">Whether the looks of other cards matter, which may depend on that number too.</param>
        internal T Without<T>(CardInstance card, bool changesOthers, Func<T> find)
        {
            if (card.Zone == ZoneType.Stack || card.Zone == ZoneType.Battlefield) return find();
            var (owner, zone) = (GetPlayer(card.OwnerId), card.Zone);
            // The list itself stays as it is, because somebody may be going through it to find what can be played.
            var before = owner.ExchangeZone(zone, owner.GetZone(zone).Where(c => c != card).ToList());
            if (changesOthers) Touch();
            try
            {
                return find();
            }
            finally
            {
                owner.ExchangeZone(zone, before);
                if (changesOthers) Touch();
            }
        }

        /// <summary>Works something out as if these permanents had already left the battlefield, such as lands that are sacrificed for mana.</summary>
        internal T WithoutPermanents<T>(IReadOnlyCollection<CardInstance> gone, Func<T> find)
        {
            var before = Players.Select(p => (Player: p, Battlefield: p.ExchangeZone(ZoneType.Battlefield, p.Battlefield.Where(c => !gone.Contains(c)).ToList()))).ToList();
            Touch();
            try
            {
                return find();
            }
            finally
            {
                foreach (var (player, battlefield) in before) player.ExchangeZone(ZoneType.Battlefield, battlefield);
                Touch();
            }
        }

        /// <summary>Whether this very permanent entered the battlefield this turn. One that phased in did not.</summary>
        internal bool HasEnteredThisTurn(CardInstance card) => card.Zone == ZoneType.Battlefield &&
            History.Any(e => e.Type == TriggerType.EntersBattlefield && e.Card == card && e.Snapshot.ZoneChangeCount == card.ZoneChangeCount);

        /// <summary>
        /// Works something out as it was before some permanents entered the battlefield. How a permanent enters does not depend on what
        /// enters at the same moment (614.12), and cards that come from the same graveyard are still there for it.
        /// </summary>
        internal T Before<T>(IReadOnlyCollection<CardInstance> entered, Func<T> find)
        {
            if (entered == null || entered.Count == 0) return find();
            var fromGraveyard = entered.Where(card => Moves.LastOrDefault(m => m.Card.CardId == card.InstanceId).From == ZoneType.Graveyard).ToList();
            var before = Players.Select(p => (Player: p,
                Battlefield: p.ExchangeZone(ZoneType.Battlefield, p.Battlefield.Where(c => !entered.Contains(c)).ToList()),
                Graveyard: p.ExchangeZone(ZoneType.Graveyard, p.Graveyard.Concat(fromGraveyard.Where(c => c.OwnerId == p.PlayerId)).ToList()))).ToList();
            Touch();
            try
            {
                return find();
            }
            finally
            {
                foreach (var (player, battlefield, graveyard) in before)
                {
                    player.ExchangeZone(ZoneType.Battlefield, battlefield);
                    player.ExchangeZone(ZoneType.Graveyard, graveyard);
                }
                Touch();
            }
        }

        /// <summary>What effects do to a permanent. It is worked out once for everything on the battlefield, after each change of the game.</summary>
        internal IEnumerable<AppliedChange> GetAppliedChanges(CardInstance card)
        {
            if (_appliedChanges == null || _appliedVersion != Version)
            {
                _appliedChanges = LayerSystem.ExplainAll(this);
                _appliedVersion = Version;
            }
            return _appliedChanges[card.InstanceId];
        }

        private ILookup<int, AppliedChange> _appliedChanges;
        private int _appliedVersion;
        private IReadOnlyList<(int ControllerId, int Power, int Toughness)> _statsElsewhere = Array.Empty<(int, int, int)>();
        private int _statsElsewhereVersion = -1;

        internal void RefreshBattlefield()
        {
            if (_battlefieldVersion == Version) return;
            // Set first, because abilities that count permanents ask for characteristics during the calculation.
            _battlefieldVersion = Version;
            Recalculating?.Invoke();
            LayerSystem.Recalculate(this);
        }

        /// <summary>
        /// What permanents do to the types of their controller's cards in other zones, in the order in which
        /// they started. It reads the faces, because a permanent that loses its abilities still changes types: that
        /// happens in an earlier layer.
        /// </summary>
        internal IReadOnlyList<(CardInstance Source, StaticAbility Ability)> TypeChangesInAllZones
        {
            get
            {
                if (_typeChangesVersion == Version) return _typeChanges;
                _typeChangesVersion = Version;
                return _typeChanges = (from card in Battlefield
                                       from ability in card.Face.Behavior.Statics
                                       where ability.AppliesInAllZones
                                       orderby card.Timestamp
                                       select (card, ability)).ToList();
            }
        }

        /// <summary>
        /// What permanents give to cards in hands and graveyards. It reads the abilities that they have now, so a permanent that lost them
        /// gives nothing.
        /// </summary>
        internal IReadOnlyList<(CardInstance Source, GivenAbilities Given)> GivenElsewhere
        {
            get
            {
                if (_givenVersion == Version) return _given;
                // Set first, because the abilities of permanents can ask for the looks of cards elsewhere.
                (_givenVersion, _given) = (Version, new List<(CardInstance, GivenAbilities)>());
                return _given = FindStatics(s => s.GivesElsewhere != null).Select(s => (s.Source, s.Ability.GivesElsewhere)).ToList();
            }
        }

        /// <summary>What permanents add to the power and toughness of creature spells and creature cards that are not on the battlefield, and for whom.</summary>
        internal IReadOnlyList<(int ControllerId, int Power, int Toughness)> StatsElsewhere
        {
            get
            {
                if (_statsElsewhereVersion == Version) return _statsElsewhere;
                // Set first, for the same reason as above.
                (_statsElsewhereVersion, _statsElsewhere) = (Version, Array.Empty<(int, int, int)>());
                return _statsElsewhere = FindStatics(s => s.CreaturesElsewhereGet != null).Select(s => (s.ControllerId, s.Ability.CreaturesElsewhereGet.Value.Power, s.Ability.CreaturesElsewhereGet.Value.Toughness)).ToList();
            }
        }

        /// <summary>
        /// What permanents say about the colors of all cards in all zones, in the order in which it applies: a color that they also are, or
        /// null when they are colorless.
        /// </summary>
        private IReadOnlyList<(int Timestamp, ManaType? Added)> ColorChanges
        {
            get
            {
                if (_colorsVersion == Version) return _colorChanges;
                (_colorsVersion, _colorChanges) = (Version, Array.Empty<(int, ManaType?)>());
                return _colorChanges = FindRules(RuleType.EverythingIsColorless).Select(r => (r.Source.Timestamp, (ManaType?)null))
                    .Concat(FindRules(RuleType.EverythingIsChosenColor).Where(r => ManaCost.TryParseColor(r.Source.ChosenType, out _))
                        .Select(r => (r.Source.Timestamp, ManaCost.TryParseColor(r.Source.ChosenType, out var color) ? color : (ManaType?)null))).ToList();
            }
        }

        /// <summary>The colors of a card that is not on the battlefield.</summary>
        /// <param name="printed">What it is without the effects of permanents.</param>
        /// <param name="others">What else changes them. Null means that it loses all colors first.</param>
        internal IReadOnlyCollection<ManaType> ChangeColors(IReadOnlyCollection<ManaType> printed, IEnumerable<(int Timestamp, ManaType? Added)> others = null)
        {
            var changes = others == null ? ColorChanges : ColorChanges.Concat(others).OrderBy(c => c.Timestamp).ToList();
            if (changes.Count == 0) return printed;
            var colors = new HashSet<ManaType>(printed);
            foreach (var (_, added) in changes)
            {
                if (added is ManaType color) colors.Add(color);
                else colors.Clear();
            }
            return colors;
        }

        private int _colorsVersion = -1;
        private IReadOnlyList<(int Timestamp, ManaType? Added)> _colorChanges;

        /// <summary>The static abilities on the battlefield that currently apply, with their sources.</summary>
        internal IReadOnlyList<ActiveStatic> FindStatics(Func<StaticAbility, bool> isWanted)
        {
            var found = new List<ActiveStatic>();
            void Add(CardInstance source, StaticAbility ability, int controllerId)
            {
                if (isWanted(ability) && ability.Condition?.IsMet(new EffectContext(this, source, controllerId)) != false) found.Add(new ActiveStatic(source, ability, controllerId));
            }
            foreach (var card in Battlefield) foreach (var ability in card.Effective.Statics) Add(card, ability, card.ControllerId);
            foreach (var card in LivingPlayers.SelectMany(p => p.CommandZone).Where(c => !c.IsEmblem))
            {
                foreach (var ability in card.Face.Behavior.Statics.Where(s => s.IsAlsoInCommandZone)) Add(card, ability, card.OwnerId);
            }
            foreach (var emblem in Emblems) foreach (var ability in emblem.Face.Behavior.Statics) Add(emblem, ability, emblem.OwnerId);
            foreach (var rule in RuleEffects) Add(rule.Source, rule.Ability, rule.ControllerId);
            return found;
        }

        /// <summary>Players whose top card is not hidden, and who sees it. Null means everybody.</summary>
        public IEnumerable<(int PlayerId, int? ViewerId)> TopCardViews => FindTopCardViews().Where(v => !OpenOrders.Any(o => o.OwnerId == v.PlayerId && o.Zone == ZoneType.Library && !o.IsBottom));

        private IEnumerable<(int PlayerId, int? ViewerId)> FindTopCardViews() => FindRules(RuleType.SeesTopOfLibrary)
            .SelectMany(r => (r.Ability.Rule.ZoneOf is int owner ? new[] { owner } : LivingPlayers.Where(r.IsAbout).Select(p => p.PlayerId))
                .Select(id => (id, r.Ability.Rule.IsRevealed ? (int?)null : r.ControllerId)));

        /// <summary>False when an effect says that this player can't gain life. One that replaces it with nothing does not count (119.7, 614.17).</summary>
        internal bool CanGainLife(PlayerState player) => !FindRules(RuleType.CannotGainLife, player).Any(r => !r.Ability.Rule.IsInstead);

        /// <summary>Whether everybody sees the cards in the hand of this player.</summary>
        public bool IsHandRevealed(int playerId) => FindRules(RuleType.HandIsRevealed, GetPlayer(playerId)).Any();

        /// <summary>The player who is the monarch, or null as long as nobody has become it.</summary>
        public int? MonarchId { get; internal set; }

        /// <summary>The player who has the initiative, or null as long as nobody has taken it.</summary>
        public int? InitiativeId { get; internal set; }

        internal IEnumerable<CardInstance> Emblems => LivingPlayers.SelectMany(p => p.CommandZone).Where(c => c.IsEmblem);

        /// <summary>The changes to the rules of one kind that apply now.</summary>
        internal IEnumerable<ActiveStatic> FindRules(RuleType type) => FindStatics(s => s.Rule?.Type == type);

        /// <summary>Those that are about a player.</summary>
        internal IEnumerable<ActiveStatic> FindRules(RuleType type, PlayerState player) => FindRules(type).Where(r => r.IsAbout(player));

        /// <summary>
        /// False when "Each player can't draw more than one card each turn" or the like stops this player. Whoever may choose to draw that many cards
        /// cannot choose it then (121.2b, 121.3).
        /// </summary>
        internal bool CanDraw(PlayerState player, int count = 1)
        {
            if (Step == TurnStep.Setup || count <= 0) return true;
            var limits = FindRules(RuleType.DrawLimit, player).Select(r => r.Ability.Rule.Number).ToList();
            return limits.Count == 0 || History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == player.PlayerId) + count <= limits.Min();
        }

        /// <summary>The same for the permanents of one player.</summary>
        internal IEnumerable<StaticAbility> FindStatics(PlayerState controller, Func<StaticAbility, bool> isWanted) =>
            FindStatics(isWanted).Where(s => s.ControllerId == controller.PlayerId).Select(s => s.Ability);
    }

    /// <summary>A card that an ability of a permanent has exiled. Both are new objects once they change zones.</summary>
    internal sealed class LinkedExile
    {
        public LinkedExile(CardSnapshot source, CardInstance card, bool isUntilSourceLeaves)
        {
            SourceId = source.CardId;
            SourceZoneChanges = source.ZoneChangeCount;
            CardId = card.InstanceId;
            CardZoneChanges = card.ZoneChangeCount;
            IsUntilSourceLeaves = isUntilSourceLeaves;
        }

        /// <summary>For a permanent that is about to enter, with the zone changes that it will have by then.</summary>
        public LinkedExile(int sourceId, int sourceZoneChanges, CardInstance card)
        {
            (SourceId, SourceZoneChanges) = (sourceId, sourceZoneChanges);
            (CardId, CardZoneChanges) = (card.InstanceId, card.ZoneChangeCount);
        }

        public int SourceId { get; }
        public int SourceZoneChanges { get; }
        public int CardId { get; }
        public int CardZoneChanges { get; }
        public bool IsUntilSourceLeaves { get; }

        /// <summary>The same card, exiled with the same permanent.</summary>
        public bool IsSameAs(LinkedExile other) => (SourceId, SourceZoneChanges, CardId, CardZoneChanges) == (other.SourceId, other.SourceZoneChanges, other.CardId, other.CardZoneChanges);

        /// <summary>The card whose ability exiled it, when the permanent only had that ability because of the card. See <see cref="Characteristics.FindOrigin"/>.</summary>
        internal (int CardId, int ZoneChanges)? Origin { get; set; }

        /// <summary>The source is a token, and the card was exiled to create it. Only the ability that the token was given with that means it (607.5).</summary>
        internal bool IsForToken { get; set; }

        /// <summary>For "until an opponent becomes the monarch", or null.</summary>
        internal System.Func<GameState, bool> IsOver { get; set; }

        /// <summary>For hideaway: whoever controls the permanent may look at the card (702.75a).</summary>
        internal bool IsForController { get; set; }

        /// <summary>The card if it is still in exile, otherwise null.</summary>
        public CardInstance Find(GameState state) =>
            state.TryGetCard(CardId, out var card) && card.Zone == ZoneType.Exile && card.ZoneChangeCount == CardZoneChanges ? card : null;
    }

    /// <summary>How a permanent phased out, which decides when it comes back (702.26).</summary>
    internal sealed class PhasedStatus
    {
        public PhasedStatus(int underPlayerId, CardInstance host, bool isIndirect)
        {
            UnderPlayerId = underPlayerId;
            HostZoneChanges = host?.ZoneChangeCount ?? 0;
            IsIndirect = isIndirect;
        }

        /// <summary>It comes back in the next untap step of whoever controlled it then. Null for the next untap step of anybody, once a turn of a player who left would have begun (702.26n).</summary>
        public int? UnderPlayerId { get; set; }

        /// <summary>Whether it went along with what it is attached to. Then it comes back together with that (702.26g).</summary>
        public bool IsIndirect { get; }

        /// <summary>For what is attached to a permanent, which may be a new object by the time it comes back (702.26i).</summary>
        public int HostZoneChanges { get; }
    }

    /// <summary>
    /// Cards that went to the same place at the same moment. Their owner may arrange them (401.4 and 404.3) before anything else happens.
    /// Until then they lie there in the order in which they came.
    /// </summary>
    internal sealed class OpenOrder
    {
        public OpenOrder(int ownerId, ZoneType zone, bool isBottom, string cause)
        {
            OwnerId = ownerId;
            Zone = zone;
            IsBottom = isBottom;
            Cause = cause;
        }

        public int OwnerId { get; }

        /// <summary>The library or the graveyard.</summary>
        public ZoneType Zone { get; }

        /// <summary>For a library. In a graveyard new cards always lie on top.</summary>
        public bool IsBottom { get; }

        /// <summary>The name of what moved them, or null for the rules of the game.</summary>
        public string Cause { get; }

        private readonly List<(CardInstance Card, int ZoneChangeCount)> _cards = new List<(CardInstance, int)>();

        /// <summary>Those whose place the player has chosen so far, from the highest to the lowest.</summary>
        public List<CardInstance> Chosen { get; } = new List<CardInstance>();

        /// <summary>The player does not care about the others.</summary>
        public bool IsDone { get; set; }

        public void Add(CardInstance card) => _cards.Add((card, card.ZoneChangeCount));

        /// <summary>The cards without a place of their own yet, in the order in which they lie there now, from the highest to the lowest.</summary>
        public List<CardInstance> FindLeft(GameState state)
        {
            var left = state.GetPlayer(OwnerId).GetZone(Zone).Where(c => _cards.Contains((c, c.ZoneChangeCount)) && !Chosen.Contains(c)).ToList();
            if (Zone == ZoneType.Graveyard) left.Reverse();
            return left;
        }
    }

    /// <summary>For a spell: "exile it instead of putting it into its owner's graveyard" and what else is said so.</summary>
    internal sealed class SpellEnd
    {
        /// <summary>Exile, the library for "on the bottom of its owner's library", or the hand.</summary>
        public ZoneType Zone { get; set; } = ZoneType.Exile;

        /// <summary>For "as it resolves": not when the spell is countered.</summary>
        public bool OnlyAsItResolves { get; set; }

        /// <summary>Who decides whether it happens, or null when it always does.</summary>
        public int? AskedPlayerId { get; set; }

        /// <summary>Whose spell or ability says so, and its name.</summary>
        public int? ControllerId { get; set; }
        public string Cause { get; set; }

        /// <summary>A counter that it is exiled with, or null.</summary>
        public string CounterType { get; set; }

        /// <summary>What it is exiled with, for "cards exiled with ~", or null.</summary>
        public Effects.CardSnapshot With { get; set; }

        /// <summary>For "instead of putting it into your graveyard": only when the player who cast it is its owner.</summary>
        public bool OnlyOwn { get; set; }

        /// <summary>What follows once it is exiled, or null.</summary>
        public System.Action<CardInstance> Then { get; set; }
    }
}

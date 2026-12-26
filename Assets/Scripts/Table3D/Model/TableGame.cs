using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>Something you can do, as a button or by selecting a card or a player.</summary>
    public sealed class TableAction
    {
        /// <param name="text">What the player reads.</param>
        /// <param name="action">Null when the game runs on another computer.</param>
        /// <param name="cardId">The card it is about.</param>
        /// <param name="playerId">The player it is about.</param>
        /// <param name="isQuiet">For taking something back.</param>
        internal TableAction(string text, GameAction action, int? cardId = null, int? playerId = null, bool isQuiet = false)
        {
            Text = text;
            Action = action;
            CardId = cardId;
            PlayerId = playerId;
            IsQuiet = isQuiet;
            IsAbility = action is ActivateAbility;
        }

        public string Text { get; }
        internal GameAction Action { get; }

        /// <summary>True for using an ability of a card, and not for playing it.</summary>
        public bool IsAbility { get; internal set; }

        /// <summary>The card it is about, if any.</summary>
        public int? CardId { get; }

        /// <summary>The player it is about, for a target.</summary>
        public int? PlayerId { get; }

        /// <summary>For taking something back.</summary>
        public bool IsQuiet { get; }

        /// <summary>What it costs and does, or null when the text says everything. It is worked out when somebody wants to read it, and only as long as the game has not gone on.</summary>
        public ActionDetails Details => _details ?? (_details = FindDetails?.Invoke());
        private ActionDetails _details;
        internal Func<ActionDetails> FindDetails { get; set; }

        /// <summary>The question that it answers, for a game on another computer. See <see cref="Table.QuestionId"/>.</summary>
        internal int? QuestionId { get; set; }
    }

    /// <summary>One of the two buttons that move the game on. What they do depends on the moment.</summary>
    public sealed class TableButton
    {
        private readonly Func<ActionResult> _press;

        internal TableButton(string text, Func<ActionResult> press)
        {
            Text = text;
            _press = press;
        }

        public string Text { get; }
        public ActionResult Press() => _press();
    }

    /// <summary>How long things take that happen by themselves, in seconds.</summary>
    public sealed class TablePace
    {
        /// <summary>How long you have to respond, or 0 for as long as you like. It may change during a game.</summary>
        public float Response { get; set; } = 6;

        /// <summary>
        /// Stops at every step of every turn in which you can do something, also for your own spells, and waits for you there.
        /// Without it the game only stops where most people would want to do something. It may change during a game.
        /// </summary>
        public bool StopsEverywhere { get; set; }

        /// <summary>Before a bot does something that can be seen.</summary>
        public float BotAction { get; set; } = 0.8f;

        /// <summary>For looking at a spell or an attack of a bot.</summary>
        public float Look { get; set; } = 1.3f;

        /// <summary>The same for your own spells.</summary>
        public float LookAtOwn { get; set; } = 0.5f;

        /// <summary>For each part of a turn in which nothing happens.</summary>
        public float Part { get; set; } = 0.3f;

        /// <summary>How long you may think in one turn, or 0 for no limit. The time runs only while the game waits for you.</summary>
        public float Turn { get; set; }

        /// <summary>How often per game you get more time when it has run out.</summary>
        public int TimeOuts { get; set; }

        /// <summary>How much more that is.</summary>
        public float TimeOut { get; set; } = 30;
    }

    /// <summary>The parts of a turn as players think of them.</summary>
    public enum TurnPart { Upkeep, Draw, Main1, Combat, Main2, End }

    /// <summary>
    /// A game as one person plays it, with the flow of a turn: what needs no decision happens by itself, in your own turn
    /// the game waits for you, and in another player's turn you get a moment to respond if you can.
    /// </summary>
    /// <remarks>
    /// Time only passes in <see cref="Tick"/>, so tests do not have to wait. In an online game every person has one of these
    /// on the host's computer, and all of them share one engine. See <see cref="CreateShared"/>.
    /// </remarks>
    public sealed class TableGame : Table
    {
        /// <summary>
        /// The person at the screen, for everything that shows a table. In an online game the players are numbered anew for
        /// each person before they are shown, so this fits everywhere.
        /// </summary>
        public const int You = 0;

        /// <summary>A safety net, so that a rules bug cannot freeze Unity.</summary>
        private const int MaximumActionsPerTick = 1000;

        private readonly GameEngine _engine;
        private readonly TablePace _pace;
        private readonly Dictionary<int, BasicBot> _bots;

        /// <summary>Everybody's view of this game, with this one.</summary>
        private readonly List<TableGame> _table;

        /// <summary>The player this is for.</summary>
        private readonly int _seat;
        private IReadOnlyList<GameAction> _plays;
        private IReadOnlyList<PlayByHand> _playsByHand;
        private IReadOnlyList<CastSpell> _playsWithHelp;
        private bool? _canGoToCombat;
        private string _loopStop;
        private string _notice;

        // What happens next by itself, and when. Without it the game waits for you.
        private GameAction _next;
        private float _wait;
        private bool _isResponse;
        private bool _isHeld;

        /// <summary>True after you have left the order of your triggered abilities to the game, until all of them are on the stack.</summary>
        private bool _isAnyOrder;

        /// <summary>The turn in which you call heads for every coin, or 0.</summary>
        private int _headsTurn;

        /// <summary>The turn in which you have called a coin. Only from the second one on it is worth offering to call the rest, too.</summary>
        private int _coinTurn;

        /// <summary>The turn that you have ended before its last part, or 0.</summary>
        private int _endedTurn;

        // The turn whose time is counted, what is left of it, and the last turn in which it ran out.
        private readonly BasicBot _standIn;
        private int _timedTurn = -1;
        private float _turnTimeLeft;
        private int _timedOutTurn = -1;

        /// <summary>For cards that restart the game, because its turns are counted anew then.</summary>
        private int _restarts;
        private int _timeOutsLeft;

        private readonly SoundCues _sounds = new SoundCues();
        private readonly TableEventRecorder _events;

        /// <summary>
        /// What players had when they lost while others play on. For the game these cards are gone (800.4a), but the table still shows them, so that
        /// nobody wonders where everything went.
        /// </summary>
        private readonly Dictionary<int, SeatView> _left = new Dictionary<int, SeatView>();

        // What there was to see before the last action.
        private float _lookTime;
        private int? _seenStackItem;
        private (int Turn, TurnPart? Part) _seenPart;

        public TableGame(int seed, IReadOnlyList<PlayerSeat> seats, TablePace pace = null, GameOptions options = null)
            : this(new GameEngine(seed, seats, options), pace) { }

        /// <summary>Takes over a game that is already running, or starts it.</summary>
        internal TableGame(GameEngine engine, TablePace pace = null)
            : this(engine, pace, You, engine.State.Players.Select(p => p.PlayerId).Where(id => id != You), new List<TableGame>())
        {
            Begin();
        }

        private TableGame(GameEngine engine, TablePace pace, int seat, IEnumerable<int> bots, List<TableGame> table)
        {
            _engine = engine;
            _pace = pace ?? new TablePace();
            _seat = seat;
            _table = table;
            _table.Add(this);
            _standIn = new BasicBot(seat);
            _events = new TableEventRecorder(seat);
            _timeOutsLeft = _pace.TimeOuts;
            _bots = bots.ToDictionary(id => id, id => new BasicBot(id));
            _engine.PlayersLeaving += players =>
            {
                foreach (var id in players) _left[id] = new SeatView(State, State.GetPlayer(id), _seat).OnlyOwn(State);
            };
            _engine.EventRaised += e =>
            {
                if (e is GameRestarted) _left.Clear();
                if (e is CoinFlipped coin && coin.PlayerId == _seat && coin.CalledHeads != null) _coinTurn = State.TurnNumber;
                if (e is LoopGuardTripped stop) _loopStop = stop.Diagnostics;
                if (e is FaultSkipped skipped)
                {
                    _notice = $"{skipped.Name ?? "Something"} did not work because of a mistake in this game. The rest of it is left out, and the game goes on.";
                    LastFault = skipped.Fault;
                }
                _sounds.Listen(e, State);
                _events.Listen(e, State);
            };
        }

        /// <summary>One game for several people. The players that are not listed are bots.</summary>
        /// <param name="seed">Decides the shuffles. Whoever knows it can work out everybody's cards.</param>
        /// <param name="seats">All players.</param>
        /// <param name="paces">The pace of each person, by player.</param>
        /// <param name="options">The rules of the match.</param>
        /// <returns>The game as each person plays it, by player. Time has to pass in all of them.</returns>
        public static IReadOnlyDictionary<int, TableGame> CreateShared(int seed, IReadOnlyList<PlayerSeat> seats, IReadOnlyDictionary<int, TablePace> paces, GameOptions options = null) =>
            CreateShared(new GameEngine(seed, seats, options), paces);

        internal static IReadOnlyDictionary<int, TableGame> CreateShared(GameEngine engine, IReadOnlyDictionary<int, TablePace> paces)
        {
            if (paces.Count == 0) throw new ArgumentException("Somebody has to play.", nameof(paces));
            var table = new List<TableGame>();
            var bots = engine.State.Players.Select(p => p.PlayerId).Where(id => !paces.ContainsKey(id)).ToList();
            // The bots only have to act once, so the first person's game lets them.
            foreach (var pace in paces.OrderBy(p => p.Key)) new TableGame(engine, pace.Value, pace.Key, table.Count == 0 ? bots : new List<int>(), table);
            table[0].Begin();
            return table.ToDictionary(t => t._seat);
        }

        private void Begin()
        {
            if (State.Decision == DecisionType.None && !State.IsGameOver) _engine.Start();
            foreach (var game in _table) game.PlanNext();
        }

        public GameState State => _engine.State;
        public override IReadOnlyList<string> Log => _engine.Log;
        protected override TableView FindView()
        {
            var view = new TableView(State, _seat) { NearSeat = NearSeat };
            return _left.Count == 0 ? view : view.With(view.Seats.Select(s => _left.TryGetValue(s.PlayerId, out var last) ? s.WithCardsOf(last) : s).ToList());
        }

        /// <summary>
        /// While you control a player, their cards lie in front of you. Your own come back when you can do something with them.
        /// </summary>
        public override int NearSeat => IsYourTurnToDecide && (IsWaitingForYou || _isResponse) ? State.DecisionPlayerId
            : State.Players.FirstOrDefault(p => p.PlayerId != _seat && !p.HasLost && p.ControlledById != null && State.GetDecider(p.PlayerId) == _seat)?.PlayerId ?? _seat;

        public override TableCard GetTopOfStack()
        {
            // A question is easier to answer with the card that asks it in view.
            if (YourDecision == DecisionType.Choice && State.PendingChoice.CardId is int asking && State.TryGetCard(asking, out var subject) && IsKnownFromQuestion(subject))
            {
                return TableCard.FaceUp(State, subject.OwnerId, new[] { subject }, _seat);
            }
            var top = State.Stack.LastOrDefault();
            return top != null && State.TryGetCard(top.SourceCardId, out var card) && card.Zone != ZoneType.Hand && card.Zone != ZoneType.Library
                ? TableCard.FaceUp(State, top.ControllerId, new[] { card }, _seat)
                : null;
        }

        /// <summary>Scry and surveil ask about a card in the library. It is shown only if the question already names it.</summary>
        private bool IsKnownFromQuestion(CardInstance card) => card.Zone != ZoneType.Library || IsNamedInQuestion(card);

        private bool IsNamedInQuestion(CardInstance card) =>
            State.PendingChoice.Prompt.Contains(card.Name) || State.PendingChoice.Options.Any(o => o.Label.Contains(card.Name));

        protected internal override IReadOnlyList<ShownCard> GetShownCards()
        {
            if (YourDecision != DecisionType.Choice) return Array.Empty<ShownCard>();
            var choice = State.PendingChoice;
            ShownCard Show(CardInstance card, string note) => new ShownCard(TableCard.FaceUp(State, card.OwnerId, new[] { card }, _seat), note, card.InstanceId == choice.CardId);
            if (choice.Shown.Count > 0) return choice.Shown.Where(s => State.TryGetCard(s.CardId, out _)).Select(s => Show(State.GetCard(s.CardId), s.Note)).ToList();
            if (!(choice.CardId is int id) || !State.TryGetCard(id, out var subject)) return Array.Empty<ShownCard>();
            var isHidden = subject.Zone == ZoneType.Library || subject.Zone == ZoneType.Hand;
            if (isHidden ? !IsNamedInQuestion(subject) : !subject.IsKnownTo(_seat)) return Array.Empty<ShownCard>();
            var one = Show(subject, "");
            return TableQuestion.IsOpen(one.Card, NearSeat) ? Array.Empty<ShownCard>() : new[] { one };
        }

        public override TableStats GetStats() => _events.GetStats(State);

        public override IReadOnlyList<TableCard> GetCards(TableCard pile) =>
            pile.CardIds.Select(id => TableCard.FaceUp(State, pile.SeatId, new[] { State.GetCard(id) }, _seat)).ToList();

        public override TableCard GetCard(TableAction action) =>
            action.CardId is int id && State.TryGetCard(id, out var card) ? TableCard.FaceUp(State, card.OwnerId, new[] { card }, _seat) : null;

        public override bool IsOver => State.IsGameOver || State.GetPlayer(_seat).HasLost;

        /// <summary>Goes up whenever there may be something else to do than before.</summary>
        internal int Revision { get; private set; }

        /// <summary>Goes up when only the time is different, as after Wait.</summary>
        internal int TimeChanges { get; private set; }

        /// <summary>How long a response may take, or 0 for as long as you like.</summary>
        internal float ResponseSeconds => _pace.Response;

        /// <summary>While this is on, a bot plays for this person.</summary>
        internal bool IsAway
        {
            get => _isAway;
            set
            {
                if (_isAway == value) return;
                _isAway = value;
                PlanNext();
            }
        }
        private bool _isAway;

        /// <summary>True while this person has no connection, so that the others read why the game stands still.</summary>
        internal bool IsLost
        {
            get => _isLost;
            set
            {
                if (_isLost == value) return;
                _isLost = value;
                foreach (var game in _table) game.TimeChanges++;
            }
        }
        private bool _isLost;

        private bool IsYourTurnToDecide => State.Decision != DecisionType.None && State.DeciderId == _seat;

        /// <summary>Whom you decide for: yourself, or a player that you control during their turn. Their cards and mana are used then.</summary>
        private int Actor => IsYourTurnToDecide ? State.DecisionPlayerId : _seat;

        public override TurnPart? Part
        {
            get
            {
                switch (State.Step)
                {
                    case TurnStep.Setup: return null;
                    case TurnStep.Untap:
                    case TurnStep.Upkeep: return TurnPart.Upkeep;
                    case TurnStep.Draw: return TurnPart.Draw;
                    case TurnStep.PrecombatMain: return TurnPart.Main1;
                    case TurnStep.PostcombatMain: return TurnPart.Main2;
                    case TurnStep.EndStep:
                    case TurnStep.Cleanup: return TurnPart.End;
                    default: return TurnPart.Combat;
                }
            }
        }

        // ---------------------------------------------------------------- What happens by itself

        public override bool IsWaitingForYou => !IsOver && IsYourTurnToDecide && (_next == null || _isHeld);

        public override float? ResponseLeft => _isResponse && !_isHeld ? Math.Max(0, Math.Min(1, _wait / Math.Max(_pace.Response, 0.01f))) : (float?)null;

        public override bool IsResponding => _isResponse;

        public override float? TurnTimeLeft => _pace.Turn > 0 && !IsOver ? Math.Max(0, _turnTimeLeft) : (float?)null;

        public override int TimeOutsLeft => _timeOutsLeft;

        public override IReadOnlyList<SoundType> TakeSounds() => _sounds.Take();
        public override IReadOnlyList<TableEvent> TakeEvents() => _events.Take();

        public override bool Tick(float seconds)
        {
            if (IsWaitingForYou) return UseTurnTime(seconds);
            if (_next == null) return false;
            _wait -= seconds;
            if (_wait > 0) return false;
            // What cannot be seen happens at once. A held response starts a new wait, so it ends this as well.
            for (var i = 0; i < MaximumActionsPerTick && _next != null && _wait <= 0; i++) DoNext();
            return true;
        }

        private bool UseTurnTime(float seconds)
        {
            if (TurnTimeLeft == null) return false;
            _turnTimeLeft -= seconds;
            if (_turnTimeLeft > 0) return false;
            if (TimeOutsLeft > 0)
            {
                TimeChanges++;
                _timeOutsLeft--;
                _turnTimeLeft = _pace.TimeOut;
                return true;
            }
            // The rest of this turn goes on without you. Attacks and blocks that you have picked still count.
            _timedOutTurn = State.TurnNumber;
            if (Picks == null || Picks.Targets.Count == 0 || !ConfirmPicks().IsAccepted) PlanNext();
            return true;
        }

        private void DoNext()
        {
            var player = State.DecisionPlayerId;
            if (Submit(_next).IsAccepted) return;
            // A bot must never stop the game, so it does the first thing that is allowed. Conceding always is.
            foreach (var action in LegalActionGenerator.GetLegalActions(State, player))
            {
                if (Submit(action).IsAccepted) return;
            }
        }

        /// <summary>Decides what happens next, and after what time.</summary>
        private void PlanNext()
        {
            Revision++;
            _plays = null;
            _playsByHand = null;
            _playsWithHelp = null;
            _canGoToCombat = null;
            Combat = null;
            _next = null;
            _isResponse = _isHeld = false;
            var look = GetTimeToLook();
            if (State.IsGameOver || (IsOver && _table.Count == 1)) return;
            if (_restarts != State.Restarts) (_restarts, _timedTurn, _timedOutTurn, _endedTurn, _headsTurn, _coinTurn) = (State.Restarts, -1, -1, 0, 0, 0);
            if (_timedTurn != State.TurnNumber)
            {
                _timedTurn = State.TurnNumber;
                _turnTimeLeft = _pace.Turn;
            }

            var delay = 0f;
            var bot = _isAway && State.DeciderId == _seat ? _standIn : _bots.TryGetValue(State.DeciderId, out var other) ? other : null;
            if (bot != null)
            {
                _next = bot.Choose(State);
                if (IsVisible(_next)) delay = _pace.BotAction;
            }
            else if (State.DeciderId == _seat)
            {
                _next = FindAutomaticAction();
                if (_isResponse) delay = _pace.Response;
            }
            else return; // Somebody else has to decide, and their game goes on by itself or waits for them.
            _wait = _isResponse ? delay : Math.Max(delay, look);
            if (_isResponse && (_pace.Response <= 0 || _pace.StopsEverywhere)) _isHeld = true;

            if (_next == null) Combat = CreateCombatChoice();
        }

        /// <summary>What you would not want to be asked about, or null when it is up to you. Also decides whether you can respond.</summary>
        private GameAction FindAutomaticAction()
        {
            if (_timedOutTurn == State.TurnNumber) return FindHurriedAction();
            if (State.Decision == DecisionType.Priority) _isAnyOrder = false;
            if (_isAnyOrder && IsOrderQuestion) return new ResolveChoice(Actor, State.PendingChoice.Id, 0);
            if (IsCoinQuestion && _headsTurn == State.TurnNumber) return CallHeads();
            if (!_pace.StopsEverywhere && LegalActionGenerator.IsPlainOrder(State)) return new ResolveChoice(Actor, State.PendingChoice.Id, State.PendingChoice.Options.Count - 1);
            var isEnding = _endedTurn == State.TurnNumber;
            if (State.Decision == DecisionType.DeclareAttackers) return isEnding ? LegalActionGenerator.GetSmallestAttack(State, Actor) : null;
            if (State.Decision == DecisionType.AssignDamage && !_pace.StopsEverywhere && LegalActionGenerator.IsPlainTrample(State)) return LegalActionGenerator.GetLegalActions(State, Actor)[0];
            if (State.Decision != DecisionType.Priority) return null;

            var pass = new PassPriority(Actor);
            if (_pace.StopsEverywhere && !IsYourMain && !isEnding)
            {
                _isResponse = CanPlaySomething;
                return pass;
            }
            if (State.Stack.Count > 0)
            {
                _isResponse = Plays.Any(p => LegalActionGenerator.IsUsefulAnswer(State, p));
                return pass;
            }
            if (State.ActivePlayerId == Actor)
            {
                // The game does not stop in the short steps, except for what cannot be done at any other time.
                _isResponse = !State.Step.IsMainPhase() && Plays.Any(p => LegalActionGenerator.IsOnlyForThisStep(State, p));
                if (_isResponse || isEnding) return pass;
                switch (State.Step)
                {
                    case TurnStep.PrecombatMain: return null;
                    case TurnStep.DeclareBlockers: return CanAnswer ? null : pass;
                    case TurnStep.PostcombatMain: return CanPlaySomething || CanPlayByHand || PlaysWithHelp.Count > 0 ? null : pass;
                    default: return pass;
                }
            }
            // The last chance before your own turn is the best one for whatever can wait.
            var isLastChance = State.Step == TurnStep.EndStep && IsYourTurnNext;
            // After the blocks is the best moment in a fight, except for creatures that could still block.
            var isAttacked = State.Combat?.Attackers.Any(a => a.DefendingPlayerId == Actor) == true;
            var isBeforeBlocks = isAttacked && State.Step == TurnStep.DeclareAttackers;
            var isBeforeDamage = isAttacked && State.Step == TurnStep.DeclareBlockers;
            _isResponse = (isLastChance && CanPlaySomething) || (isBeforeDamage && CanAnswer) || (isBeforeBlocks && Plays.Any(p => IsCreatureSpell(p) || LegalActionGenerator.IsOnlyForThisStep(State, p)));
            return pass;
        }

        private bool IsYourTurnNext
        {
            get
            {
                var count = State.Players.Count;
                for (var i = 1; i < count; i++)
                {
                    var next = State.GetPlayer((State.ActivePlayerId + i) % count);
                    if (!next.HasLost) return next.PlayerId == _seat;
                }
                return false;
            }
        }

        /// <summary>True for a question about the order of your triggered abilities.</summary>
        private bool IsOrderQuestion => State.Decision == DecisionType.Choice && State.PendingChoice.Type == ChoiceType.TriggerOrder;

        /// <summary>What happens when your time has run out: as little as possible, and a sensible answer to every question.</summary>
        private GameAction FindHurriedAction()
        {
            switch (State.Decision)
            {
                case DecisionType.Priority: return new PassPriority(Actor);
                case DecisionType.DeclareAttackers: return LegalActionGenerator.GetSmallestAttack(State, Actor);
                case DecisionType.DeclareBlockers: return LegalActionGenerator.GetSmallestBlock(State, Actor);
                case DecisionType.Choice when State.PendingChoice.Type == ChoiceType.Mulligan: return new ResolveChoice(Actor, State.PendingChoice.Id, 0);
                default: return _standIn.Choose(State);
            }
        }

        private static bool IsVisible(GameAction action)
        {
            switch (action)
            {
                case PlayLand _:
                case CastSpell _:
                case ActivateAbility _: return true;
                case DeclareAttackers attack: return attack.Attacks.Count > 0;
                case DeclareBlockers block: return block.Blocks.Count > 0;
                default: return false;
            }
        }

        /// <summary>Anything new gets a moment before the game goes on.</summary>
        private float GetTimeToLook()
        {
            var time = _lookTime;
            _lookTime = 0;
            var top = State.Stack.LastOrDefault();
            if (top != null && top.Id != _seenStackItem) time = Math.Max(time, top.ControllerId == _seat ? _pace.LookAtOwn : _pace.Look);
            _seenStackItem = top?.Id;

            var part = (State.TurnNumber, Part);
            if (part != _seenPart) time = Math.Max(time, _pace.Part);
            _seenPart = part;
            return time;
        }

        /// <summary>The last mistake in the program that the game has gone on after, or null.</summary>
        public Exception LastFault { get; private set; }

        public override string TakeNotice()
        {
            var notice = _notice;
            _notice = null;
            return notice;
        }

        // ---------------------------------------------------------------- What you can do

        public override string Prompt
        {
            get
            {
                if (_loopStop != null) return $"The loop guard has stopped the game. {_loopStop}";
                if (State.IsGameOver) return State.WinnerId is int winner ? winner == _seat ? "You win the game!" : $"{NameOf(winner)} wins the game." : "The game is a draw.";
                if (IsOver) return "You are out of the game.";
                if (WaitedFor is string name)
                {
                    if (_table.Any(t => t._seat == State.DeciderId && t._isLost)) return $"{name} has lost the connection. The game waits a minute for them. Then a bot plays on until they are back.";
                    // What is about to happen comes first, and then whom that waits for.
                    // Whoever may respond is told with the name of what they may respond to.
                    return State.Stack.Count > 0 && State.Decision != DecisionType.Priority ? $"{DescribeMoment()} {WaitingFor}." : $"{WaitingFor}.";
                }
                var turn = (Actor == _seat ? "Your turn." : $"You control {NameOf(Actor)} this turn.") + DescribeAddedCombats();
                if (_isResponse) return $"{DescribeMoment()} Click a glowing card to {(State.ActivePlayerId == Actor ? "use it now" : "respond")}.";
                if (_next != null || !IsYourTurnToDecide) return DescribeMoment();
                switch (State.Decision)
                {
                    case DecisionType.Choice: return (Actor == _seat ? "" : $"For {NameOf(Actor)}: ") + State.PendingChoice.Prompt + DescribeOpeningHand();
                    case DecisionType.DeclareAttackers:
                    case DecisionType.DeclareBlockers: return Combat.Prompt;
                    case DecisionType.AssignDamage:
                        var fighter = State.GetCard(State.AssigningCardId.Value);
                        var isAttacker = State.Combat.Attackers.Any(a => a.CardId == fighter.InstanceId);
                        if (LegalActionGenerator.IsDividedByVictim(State)) return $"Because of banding, you divide the {LegalActionGenerator.GetCombatDamage(State, fighter)} damage of {fighter.Name}. Who gets it?";
                        if (LegalActionGenerator.CanTrampleOverPlaneswalker(State)) return $"{fighter.Name} tramples over a planeswalker. Who gets its {LegalActionGenerator.GetCombatDamage(State, fighter)} damage?";
                        if (LegalActionGenerator.IsPlainTrample(State)) return $"{fighter.Name} tramples over its blocker. Who gets its {LegalActionGenerator.GetCombatDamage(State, fighter)} damage?";
                        var isOne = isAttacker && State.Combat.Attackers.First(a => a.CardId == fighter.InstanceId).BlockerIds.Count < 2;
                        if (isOne) return $"{fighter.Name} is blocked, but may deal its {LegalActionGenerator.GetCombatDamage(State, fighter)} damage as though it was not. Who gets it?";
                        return $"{fighter.Name} {(isAttacker ? "is blocked by" : "blocks")} several creatures. Who gets its {LegalActionGenerator.GetCombatDamage(State, fighter)} damage?";
                }
                if (State.Step == TurnStep.DeclareBlockers) return $"{DescribeBlocks()} Use a glowing card now, or go on to the damage.";
                if (Plays.Any(p => p is PlayLand)) return $"{turn} You can still play a land. Click a glowing card to play it.";
                if (CanPlaySomething) return $"{turn} Click a glowing card to play it.";
                if (CanPlayByHand) return $"{turn} {DescribePlaysByHand()}";
                if (PlaysWithHelp.Count > 0) return $"{turn} You can still play {State.GetCard(PlaysWithHelp[0].CardId).Name} if another player helps to pay for it. Click it to ask.";
                return CanGoToCombat ? $"{turn} There is nothing left to play, but you can {(CanAttack ? "attack" : "go to combat")}." : $"{turn} There is nothing left to do.";
            }
        }

        public override string Explanation
        {
            get
            {
                if (IsOver) return "";
                if (YourDecision == DecisionType.Choice) return QuestionHelp.Explain(State);
                if (YourDecision == DecisionType.AssignDamage && LegalActionGenerator.IsDividedByVictim(State)) return "Deal Damage divides it so that as few of your creatures die as possible.";
                if (YourDecision == DecisionType.AssignDamage && LegalActionGenerator.CanTrampleOverPlaneswalker(State)) return "Deal Damage gives blockers enough to die, the planeswalker as much as its loyalty, and its player the rest.";
                if (YourDecision == DecisionType.AssignDamage && LegalActionGenerator.IsPlainTrample(State)) return "Deal Damage gives the blocker enough to die, and the rest goes on to whom it attacks.";
                if (YourDecision == DecisionType.AssignDamage && LegalActionGenerator.CanDamageAsUnblocked(State)) return "Deal Damage hits the blockers. Or choose whom it attacks, and the blockers get none of it.";
                if (YourDecision == DecisionType.AssignDamage) return LegalActionGenerator.CanTrample(State) ? "Deal Damage gives each blocker enough to die, and the rest goes on to whom it attacks." : "Deal Damage gives each creature enough to die, one after the other.";
                if (!_isResponse) return "";
                var what = State.Stack.Count > 0 ? "it happens" : "the game goes on";
                return _isHeld ? $"Press \"{ResponseText}\" when you are done, and {what}." : $"If you do nothing, {what} when the time is up.";
            }
        }

        public override string Outcome => YourDecision == DecisionType.Choice ? State.PendingChoice.Outcome ?? "" : "";

        public override string WaitingFor => WaitedFor is string name ? $"{name} {QuestionHelp.DescribeDecision(State, _seat)}{DescribeControlled()}" : null;

        /// <summary>For whom somebody decides who controls another player.</summary>
        private string DescribeControlled() => State.DeciderId == State.DecisionPlayerId ? "" : State.DecisionPlayerId == _seat ? " for you" : $" for {NameOf(State.DecisionPlayerId)}";

        /// <summary>For when only what gives something up for mana, such as an altar, is left to pay with.</summary>
        private string DescribePlaysByHand()
        {
            var plays = PlaysByHand.Where(p => p.IsOnlyWay).Select(p => p.Play).ToList();
            var isMore = plays.Select(GetCardId).Distinct().Count() > 1;
            return $"You can still {(plays[0] is CastSpell ? "play" : "use")} {State.GetCard(GetCardId(plays[0])).Name}{(isMore ? " and more" : "")} if you make the mana for it yourself. Click it to start.";
        }

        /// <summary>Helps people who do not know yet what a good hand is.</summary>
        private string DescribeOpeningHand()
        {
            if (State.PendingChoice.Type != ChoiceType.Mulligan) return "";
            var hand = State.GetPlayer(_seat).Hand;
            var lands = hand.Count(c => c.PlayableFaces.Any(f => c.GetFace(f).IsLand));
            var advice = lands < 2 ? "That is too few for most decks." : lands == 2 && hand.Count > 5 ? "That is few, so you need to draw more soon." : lands > hand.Count - 2 ? "That leaves little to play." : "That is a playable hand.";
            return $" It has {(lands == 1 ? "1 land" : lands + " lands")}. {advice}";
        }

        /// <summary>The name of another person that the game waits for, or null. Bots answer at once, also for somebody who is away.</summary>
        private string WaitedFor => State.IsGameOver ? null : _table.Any(t => t != this && !t._isAway && t._seat == State.DeciderId) ? NameOf(State.DeciderId) : null;

        private string DescribeMoment()
        {
            if (State.Stack.Count > 0)
            {
                var top = State.Stack.Last();
                return $"{NameOf(top.ControllerId)}: {new TableStackItem(State, top, _seat).Text.TrimEnd('.')}.";
            }
            if (State.Step == TurnStep.Setup) return "The others look at their opening hands.";
            var name = NameOf(State.ActivePlayerId);
            var isYourTurn = State.ActivePlayerId == _seat;
            if (_isResponse && !isYourTurn)
            {
                if (State.Step == TurnStep.EndStep) return $"{name} is about to end the turn.";
                if (State.Step == TurnStep.DeclareBlockers) return $"{DescribeBlocks()} Damage comes next.";
            }
            if (State.Combat?.Attackers.Any(a => a.DefendingPlayerId == _seat) == true)
            {
                // Without this it would look as if the game had forgotten to ask.
                return $"{name} attacks you." + (State.Step == TurnStep.DeclareAttackers || State.Combat.Attackers.Any(a => a.DefendingPlayerId == _seat && a.IsBlocked) ? "" : " Nothing blocks.");
            }
            return isYourTurn ? "Your turn." : $"{name} is playing.";
        }

        private string DescribeBlocks() => State.Combat?.Attackers.Any(a => a.IsBlocked) == true ? "The blocks are set." : "Nothing is blocked.";

        private string NameOf(int playerId) => playerId == _seat ? "You" : State.GetPlayer(playerId).Name;

        public override DecisionType YourDecision => IsYourDecision ? State.Decision : DecisionType.None;
        public override int? QuestionId => IsYourDecision ? State.PendingChoice?.Id : null;

        public override TableButton MainButton
        {
            get
            {
                if (IsOver || !IsYourTurnToDecide || (_next != null && !_isResponse)) return null;
                if (_isResponse) return new TableButton(ResponseText, () => Submit(_next));
                switch (State.Decision)
                {
                    case DecisionType.Choice: return IsOrderQuestion ? new TableButton("Any Order", UseAnyOrder) : IsCoinQuestion && _coinTurn == State.TurnNumber ? new TableButton("Heads All Turn", CallHeadsAllTurn) : null;
                    case DecisionType.DeclareAttackers:
                    case DecisionType.DeclareBlockers:
                        return Combat.ConfirmText is string text ? new TableButton(text, ConfirmPicks) : null;
                    case DecisionType.AssignDamage: return new TableButton("Deal Damage", () => Submit(LegalActionGenerator.GetLegalActions(State, Actor)[0]));
                }
                if (CanGoToCombat) return new TableButton("Go to Combat", () => Submit(new PassPriority(Actor)));
                return State.Step == TurnStep.DeclareBlockers ? new TableButton("Deal Damage", () => Submit(new PassPriority(Actor))) : new TableButton("End Turn", EndTurn);
            }
        }

        /// <summary>What it is called to do nothing with your cards now.</summary>
        private string ResponseText => State.Stack.Count > 0 ? State.Stack.Last().ControllerId == Actor ? "Let It Happen" : "Don't Respond"
            : State.ActivePlayerId == Actor ? "Go On" : "Don't Respond";

        /// <summary>For cards that flip a coin for each of many creatures.</summary>
        private ActionResult CallHeadsAllTurn()
        {
            _headsTurn = State.TurnNumber;
            return Submit(CallHeads());
        }

        private GameAction CallHeads() => new ResolveChoice(Actor, State.PendingChoice.Id, 0);

        private bool IsCoinQuestion => State.Decision == DecisionType.Choice && State.PendingChoice.Type == ChoiceType.CoinCall;

        private ActionResult UseAnyOrder()
        {
            _isAnyOrder = true;
            return Submit(new ResolveChoice(Actor, State.PendingChoice.Id, 0));
        }

        public override TableButton SecondButton
        {
            get
            {
                if (IsOver || !IsYourTurnToDecide) return null;
                if (_isResponse) return _isHeld ? null : new TableButton("Wait", Hold);
                if (_next != null) return null;
                if (State.Decision == DecisionType.Priority && CanGoToCombat) return new TableButton("End Turn", EndTurn);
                return Combat?.SecondButton;
            }
        }

        private bool CanAttack => LegalActionGenerator.GetPossibleAttacks(State, Actor).Count > 0;

        /// <summary>In your main phases, also after the first combat when a card such as Aggravated Assault gives you another one.</summary>
        private bool CanGoToCombat => (bool)(_canGoToCombat ?? (_canGoToCombat = LegalActionGenerator.CanGoToCombat(State, Actor)));

        /// <summary>Combats that a card has given you besides the usual one, so that nobody ends the turn without them by mistake.</summary>
        private string DescribeAddedCombats()
        {
            var combats = State.CombatsAhead;
            if (State.Step == TurnStep.PrecombatMain) return combats > 1 ? $" You have {combats} combats." : "";
            return combats == 0 ? "" : combats == 1 ? " You have another combat." : $" You have {combats} more combats.";
        }

        /// <summary>Goes through the rest of the turn without attacking, unless a creature has to.</summary>
        private ActionResult EndTurn()
        {
            _endedTurn = State.TurnNumber;
            return Submit(new PassPriority(Actor));
        }

        public override ActionResult Hold()
        {
            if (_isResponse && !_isHeld) TimeChanges++;
            _isHeld = _isResponse;
            return default;
        }

        public override IReadOnlyList<TableAction> GetActions()
        {
            // Attacks and blocks are chosen on the table, and there can be very many of them.
            if (!IsYourDecision || (State.Decision != DecisionType.Choice && State.Decision != DecisionType.AssignDamage)) return Array.Empty<TableAction>();
            var legal = LegalActionGenerator.GetLegalActions(State, Actor);
            return State.Decision == DecisionType.Choice ? legal.OfType<ResolveChoice>().Select(ToTableAction).ToList()
                : legal.OfType<AssignDamage>().Skip(1).Select(ToTableAction).ToList(); // The first is the button.
        }

        public override IReadOnlyList<TableAction> GetActions(TableCard card)
        {
            if (!IsYourDecision || !card.IsFaceUp) return Array.Empty<TableAction>();
            return SelectFor(card, State.Decision == DecisionType.Priority ? GetAllPlays() : GetActions());
        }

        protected override string FindPlayProblem(int cardId)
        {
            var problem = LegalActionGenerator.ExplainNoPlay(State, Actor, cardId);
            if (problem == null) return null;
            if (PlaysByHand.Any(p => p.IsOnlyWay && GetCardId(p.Play) == cardId)) return problem + " Click it to make the rest of the mana yourself.";
            return PlaysWithHelp.Any(p => p.CardId == cardId) ? problem + " Click it to ask another player to help pay for it." : problem;
        }

        /// <summary>Why your cards cannot be played, for those that cannot.</summary>
        internal IReadOnlyList<(int CardId, string Reason)> GetPlayProblems()
        {
            if (YourDecision != DecisionType.Priority) return Array.Empty<(int, string)>();
            var player = State.GetPlayer(Actor);
            return player.Hand.Concat(player.CommandZone).Select(c => (c.InstanceId, FindPlayProblem(c.InstanceId))).Where(p => p.Item2 != null).ToList();
        }

        public override IReadOnlyList<ActionDetails> GetClosedActions(TableCard card) =>
            YourDecision == DecisionType.Priority && card.IsFaceUp && card.SeatId == NearSeat && (card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.Command) ? FindClosed(card.CardIds[0]) : Array.Empty<ActionDetails>();

        private IReadOnlyList<ActionDetails> FindClosed(int cardId) => ActionFacts.FindClosedAbilities(State, Actor, cardId).Select(f => ActionDetails.From(State, f, _seat)).ToList();

        /// <summary>The same for all of your permanents that have any.</summary>
        internal IReadOnlyList<(int CardId, IReadOnlyList<ActionDetails> Closed)> GetAllClosedActions()
        {
            if (YourDecision != DecisionType.Priority) return Array.Empty<(int, IReadOnlyList<ActionDetails>)>();
            var player = State.GetPlayer(Actor);
            return player.Battlefield.Concat(player.CommandZone).Where(c => !c.IsFaceDown).Select(c => (c.InstanceId, FindClosed(c.InstanceId))).Where(c => c.Item2.Count > 0).ToList();
        }

        protected internal override IReadOnlyList<ActionDetails> GetClosedAnswers() =>
            YourDecision == DecisionType.Choice ? State.PendingChoice.Closed.Select(c => ActionDetails.Closed(c.Text, c.Reason)).ToList() : (IReadOnlyList<ActionDetails>)Array.Empty<ActionDetails>();

        public override IReadOnlyList<TableAction> GetManaActions(TableCard card) => SelectFor(card, GetAllManaActions());

        /// <summary>What can be played by selecting a card.</summary>
        internal IReadOnlyList<TableAction> GetAllPlays() =>
            IsYourDecision && State.Decision == DecisionType.Priority ? Plays.Select(ToTableAction).ToList() : (IReadOnlyList<TableAction>)Array.Empty<TableAction>();

        /// <summary>Every way to tap something for mana, and what you can play when you make the mana for it yourself.</summary>
        internal IReadOnlyList<TableAction> GetAllManaActions()
        {
            if (!IsYourDecision || State.Decision != DecisionType.Priority) return Array.Empty<TableAction>();
            var actions = LegalActionGenerator.GetLegalActions(State, Actor).OfType<TapForMana>().Select(ToTableAction).ToList();
            actions.AddRange(PlaysByHand.Where(p => p.IsOnlyWay && !Plays.Contains(p.Play)).Select(p => ToTableAction(p.Play)));
            actions.AddRange(PlaysWithHelp.Where(p => !Plays.Contains(p)).Select(p => new TableAction(p.Describe(State) + " (ask for help)", p, p.CardId)));
            // A click plays what the game can pay for. That it stays cheaper when something is given up only while it is cast can be found at what does that, such as an altar.
            actions.AddRange(PlaysByHand.SelectMany(p => p.GiverIds.Select(id => new TableAction(p.Play.Describe(State), p.Play, id))));
            return actions;
        }

        /// <summary>True while the game listens to you, which includes the time for a response.</summary>
        private bool IsYourDecision => !IsOver && !_isAway && State.DeciderId == _seat && (_next == null || _isResponse);

        /// <summary>Your own main phase, where you have as much time as you want.</summary>
        private bool IsYourMain => State.ActivePlayerId == Actor && State.Stack.Count == 0 && State.Step.IsMainPhase();

        private bool CanPlaySomething => Plays.Count > 0;

        /// <summary>True when there is something to play for which the game cannot pay, but you can.</summary>
        private bool CanPlayByHand => PlaysByHand.Any(p => p.IsOnlyWay);

        private bool IsCreatureSpell(GameAction play) => play is CastSpell cast && State.GetCard(cast.CardId).GetFace(cast.FaceIndex).HasType("Creature");

        /// <summary>The same without abilities of cards in your hand, such as cycling, which hardly ever answer anything.</summary>
        private bool CanAnswer => Plays.Any(p => !(p is ActivateAbility use && State.GetCard(use.CardId).Zone == ZoneType.Hand));

        /// <summary>
        /// The cards that glow. They are worked out once per decision, because every card on the table asks for them. In answer to something, this includes what you
        /// have to make the mana for yourself, because there is not much time to find that.
        /// </summary>
        private IReadOnlyList<GameAction> Plays => _plays ?? (_plays = LetAsk(LegalActionGenerator.GetPlays(State, Actor))
            .Concat(IsYourMain ? Enumerable.Empty<GameAction>() : PlaysByHand.Where(p => p.IsOnlyWay).Select(p => p.Play).Concat(PlaysWithHelp)).ToList());

        /// <summary>See <see cref="LegalActionGenerator.GetPlaysByHand"/>.</summary>
        private IReadOnlyList<PlayByHand> PlaysByHand
        {
            get
            {
                if (_playsByHand == null) LetAsk((_playsByHand = LegalActionGenerator.GetPlaysByHand(State, Actor)).Select(p => p.Play).ToList());
                return _playsByHand;
            }
        }

        /// <summary>The spells with assist that you can only cast when another player helps to pay for them.</summary>
        private IReadOnlyList<CastSpell> PlaysWithHelp => _playsWithHelp ?? (_playsWithHelp = LegalActionGenerator.GetPlaysWithHelp(State, Actor, OtherPeople)
            .Where(p => !PlaysByHand.Any(o => o.IsOnlyWay && GetCardId(o.Play) == p.CardId)).ToList());

        /// <summary>Who can be asked to help pay for a spell with assist. Bots never do that.</summary>
        private IReadOnlyList<int> OtherPeople => _table.Where(t => !t._isAway && t._seat != Actor).Select(t => t._seat).ToList();

        private IReadOnlyList<GameAction> LetAsk(IReadOnlyList<GameAction> plays)
        {
            foreach (var spell in plays.OfType<CastSpell>()) spell.Assistants = OtherPeople;
            return plays;
        }

        private static int GetCardId(GameAction play) => play is CastSpell cast ? cast.CardId : ((ActivateAbility)play).CardId;

        // ---------------------------------------------------------------- Attacks and blocks

        protected internal override IEnumerable<TableArrow> GameArrows => TableArrow.Find(State);

        private ActionResult ConfirmPicks() => Submit(Picks.IsAttack
            ? new DeclareAttackers(Actor, Picks.Pairs.Select(p => new AttackDeclaration(p.CreatureId, p.Target)).ToArray()) { PaysByHand = true }
            : (GameAction)new DeclareBlockers(Actor, Picks.Pairs.Select(p => new BlockDeclaration(p.CreatureId, p.Target.CardId.Value)).ToArray()) { PaysByHand = true });

        private CombatChoice CreateCombatChoice()
        {
            var picks = CreatePicks();
            if (picks == null) return null;
            var attackers = picks.IsAttack ? new List<AttackingCreature>() : State.Combat.Attackers.Where(a => a.DefendingPlayerId == Actor).ToList();
            var targets = picks.Creatures.Concat(attackers.Select(a => a.CardId)).Select(GameTarget.Card).Concat(picks.Options).Distinct();
            return new CombatChoice(picks, targets.Select(t => Describe(t, picks, attackers)), ExplainWhyNot);
        }

        private CombatFact Describe(GameTarget target, CombatPicks picks, IReadOnlyList<AttackingCreature> attackers)
        {
            var fact = new CombatFact(target, CardNotes.NameOf(State, target, _seat));
            if (target.PlayerId is int player)
            {
                fact.Note = $"{State.GetPlayer(player).Life} life";
                return fact;
            }
            var card = State.GetCard(target.CardId.Value);
            var attack = attackers.FirstOrDefault(a => a.CardId == card.InstanceId);
            fact.Note = picks.IsAttack ? "of " + State.GetPlayer(card.ControllerId).Name : CardNotes.GetStats(card);
            fact.Damage = !card.IsCreature ? 0 : Math.Max(0, LegalActionGenerator.GetCombatDamage(State, card)) * (card.HasKeyword(Keyword.DoubleStrike) ? 2 : 1);
            fact.IsYoursToBlock = attack != null;
            fact.IsAttackingYou = attack?.Target.PlayerId == Actor;
            return fact;
        }

        private CombatPicks CreatePicks()
        {
            switch (State.Decision)
            {
                case DecisionType.DeclareAttackers:
                    // Creatures that have to attack are picked from the start.
                    return new CombatPicks(true, LegalActionGenerator.GetPossibleAttacks(State, Actor).Select(a => (a.AttackerId, a.Target)),
                        LegalActionGenerator.GetSmallestAttack(State, Actor).Attacks.Select(a => (a.AttackerId, a.Target)));
                case DecisionType.DeclareBlockers:
                    var possible = LegalActionGenerator.GetPossibleBlocks(State, Actor);
                    return new CombatPicks(false, possible.Select(b => (b.BlockerId, GameTarget.Card(b.AttackerId))),
                        LegalActionGenerator.GetSmallestBlock(State, Actor).Blocks.Select(b => (b.BlockerId, GameTarget.Card(b.AttackerId))),
                        possible.Select(b => b.BlockerId).Distinct().ToDictionary(id => id, id => LegalActionGenerator.GetMostBlocks(State.GetCard(id))));
                default: return null;
            }
        }

        /// <summary>For one of your permanents that cannot attack or block now.</summary>
        private string ExplainWhyNot(int cardId)
        {
            var isAttack = Picks.IsAttack;
            var creature = State.GetCard(cardId);
            if (!creature.IsCreature) return $"{creature.Name} is not a creature, so it cannot {(isAttack ? "attack" : "block")}.";
            if (isAttack && !creature.IsTapped && creature.SummoningSickness && !creature.HasKeyword(Keyword.Haste)) return $"{creature.Name} is new this turn. It can attack from your next turn on.";
            return isAttack ? LegalActionGenerator.ExplainNoAttack(State, Actor, cardId) : LegalActionGenerator.ExplainNoBlock(State, Actor, cardId);
        }

        // ---------------------------------------------------------------- Acting

        public override ActionResult Submit(TableAction action) => Submit(action.Action);

        public ActionResult Submit(GameAction action)
        {
            var isVisible = IsVisible(action);
            var result = _engine.SubmitAction(action);
            if (!result.IsAccepted) return result;
            foreach (var game in _table) game.Follow(action, isVisible);
            return result;
        }

        /// <summary>Goes on after somebody has done something.</summary>
        private void Follow(GameAction action, bool isVisible)
        {
            _sounds.FinishAction();
            if (isVisible) _lookTime = action.PlayerId == _seat ? _pace.LookAtOwn : action is PlayLand ? 0 : _pace.Look;
            PlanNext();
        }

        public override ActionResult Concede() => Submit(new Concede(_seat));

        private TableAction ToTableAction(GameAction action)
        {
            var offer = CreateTableAction(action);
            offer.FindDetails = () => ActionDetails.Find(State, action, _seat);
            return offer;
        }

        private TableAction CreateTableAction(GameAction action)
        {
            switch (action)
            {
                case PlayLand play: return new TableAction(play.Describe(State), play, play.CardId);
                case CastSpell cast: return new TableAction(cast.Describe(State), cast, cast.CardId);
                case TapForMana tap: return new TableAction(tap.Describe(State), tap, tap.CardId);
                case ActivateAbility activate: return new TableAction(activate.Describe(State), activate, activate.CardId);
                case ResolveChoice answer:
                    var option = State.PendingChoice.Options[answer.OptionIndex];
                    var cardId = option.CardId ?? option.Target.CardId;
                    return new TableAction(DescribeOption(option, cardId), answer, cardId, option.Target.PlayerId, option.IsCancel);
                default: return new TableAction(action.Describe(State), action);
            }
        }

        private static readonly IReadOnlyDictionary<string, string> ColorNames = new Dictionary<string, string>
        {
            ["{W}"] = "White {W}", ["{U}"] = "Blue {U}", ["{B}"] = "Black {B}", ["{R}"] = "Red {R}", ["{G}"] = "Green {G}", ["{C}"] = "Colorless {C}"
        };

        /// <summary>Two Bears are not the same when one of them is tapped, so permanents come with their state.</summary>
        private string DescribeOption(ChoiceOption option, int? cardId)
        {
            if (option.Target.PlayerId == _seat) return "You";
            // There is a card with the name Cancel.
            if (option.IsCancel && State.PendingChoice.Prompt.StartsWith(option.Label, StringComparison.Ordinal)) return "Take It Back";
            if (State.PendingChoice.Type == ChoiceType.Color && ColorNames.TryGetValue(option.Label, out var color)) return color;
            if (!(cardId is int id) || !State.TryGetCard(id, out var card)) return option.Label;
            if (card.Zone != ZoneType.Battlefield) return option.Label.Replace($" ({State.GetPlayer(_seat).Name})", "");
            var notes = new[] { CardNotes.GetStats(card), card.IsTapped ? "tapped" : "" }.Where(n => n.Length > 0).Concat(CardNotes.Get(State, card, _seat)).ToList();
            // The engine says who controls each target.
            var label = option.Label.Replace($" ({State.GetPlayer(_seat).Name})", " (yours)");
            return label + (notes.Count == 0 ? "" : $" [{string.Join(", ", notes)}]");
        }
    }
}

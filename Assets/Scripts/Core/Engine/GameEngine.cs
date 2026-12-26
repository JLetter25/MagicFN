using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Runs a game of Commander for 2 to 4 players. Create it, subscribe to <see cref="EventRaised"/>, call
    /// <see cref="Start"/>, and then answer every decision with <see cref="SubmitAction"/>.
    /// </summary>
    /// <remarks>
    /// The same seed, seats and actions always give the same game. A spell or effect that stops in the middle to
    /// ask a player something is kept by the engine and not in <see cref="State"/>, so a saved game is its seed,
    /// seats and actions, played again.
    /// </remarks>
    public sealed partial class GameEngine : IGameEffects
    {
        public const int MinimumPlayers = 2;
        public const int MaximumPlayers = 4;
        public const int OpeningHandSize = 7;
        public const int CommanderTaxStep = 2;

        /// <summary>So many mistakes after one action are skipped. After that the game cannot go on.</summary>
        private const int MostFaults = 5;

        private readonly GameOptions _options;
        private readonly IEffectResolver _effects;
        private readonly LoopGuard _guard;
        private readonly List<string> _log = new List<string>();
        private readonly Queue<GameEvent> _undelivered = new Queue<GameEvent>();
        private int _eventCount;
        private bool _isRunning;
        private bool _isDelivering;

        // Something that may have to ask players in between: casting, resolving, or putting a trigger on the stack.
        private IEnumerator<ChoiceRequest> _process;
        private int _processOwnerId;
        private ChoiceRequest _request;

        // Who makes the choices of players who have left while this goes on, and the question that waits until that is decided.
        private readonly Dictionary<int, int> _otherChoosers = new Dictionary<int, int>();
        private ChoiceRequest _passedOn;

        // The cards that players look at while this goes on, and that no question has shown them yet.
        private readonly List<(int PlayerId, int CardId)> _unseen = new List<(int, int)>();

        /// <param name="seed">Decides every shuffle and, unless set in the options, the starting player.</param>
        /// <param name="seats">2 to 4 players in turn order.</param>
        /// <param name="options">Leave out for the default rules.</param>
        /// <param name="effects">Leave out to carry out what the cards say, as far as the engine knows them.</param>
        public GameEngine(int seed, IReadOnlyList<PlayerSeat> seats, GameOptions options = null, IEffectResolver effects = null)
        {
            if (seats == null) throw new ArgumentNullException(nameof(seats));
            if (seats.Count < MinimumPlayers || seats.Count > MaximumPlayers)
            {
                throw new ArgumentException($"A game needs {MinimumPlayers} to {MaximumPlayers} players.", nameof(seats));
            }
            _options = options ?? new GameOptions();
            if (_options.StartingPlayerId < 0 || _options.StartingPlayerId >= seats.Count)
            {
                throw new ArgumentException("The starting player is not in the game.", nameof(options));
            }
            _effects = effects ?? new CardEffectResolver();
            _guard = new LoopGuard(_options.Limits);

            State = new GameState(seed, seats.Select((seat, i) => new PlayerState(i, seat.Name, _options.Rules.StartingLife)).ToList(), _options.Rules);
            State.Recalculating = () =>
            {
                // Only what the engine does itself can loop. Anyone may read the state as often as they like.
                if (_isRunning) _guard.Count(nameof(GameLimits.Recalculations), _guard.Limits.Recalculations, DescribeSituation);
            };
            State.CountLostLife = CountLostLife;
            for (var i = 0; i < seats.Count; i++)
            {
                foreach (var card in seats[i].Commanders) CreateCard(i, card, ZoneType.Command, isCommander: true);
                foreach (var card in seats[i].Library) CreateCard(i, card, ZoneType.Library);
                State.GetPlayer(i).CommanderColorIdentity = seats[i].Commanders.SelectMany(c => c.ColorIdentity).Distinct().ToList();
                if (seats[i].Companion is CardDefinition companion) AddCompanion(i, companion, seats[i]);
            }
        }

        public GameState State { get; }

        /// <summary>The game so far in words, one line per entry.</summary>
        public IReadOnlyList<string> Log => _log;

        /// <summary>
        /// Raised for each event once the current action is completely done, so listeners always see a
        /// consistent state and may submit the next action themselves.
        /// </summary>
        public event Action<GameEvent> EventRaised;

        /// <summary>Shuffles, deals opening hands, and stops at the first mulligan decision.</summary>
        public void Start()
        {
            if (State.TurnNumber > 0 || State.Decision != DecisionType.None || State.IsGameOver)
            {
                throw new InvalidOperationException("The game has already started.");
            }

            Run(() =>
            {
                State.StartingPlayerId = _options.StartingPlayerId ?? State.Random.Next(State.Players.Count);
                WriteLog($"{State.GetPlayer(State.StartingPlayerId).Name} goes first.");
                DealOpeningHands();
            });
        }

        private void DealOpeningHands()
        {
            foreach (var player in State.TurnOrderFrom(State.StartingPlayerId))
            {
                State.Random.Shuffle(player.MutableZone(ZoneType.Library));
                DrawCards(player, OpeningHandSize);
            }
        }

        /// <summary>The only way to change a running game. An action that is not allowed changes nothing.</summary>
        public ActionResult SubmitAction(GameAction action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            var error = ActionRules.GetError(State, action);
            if (error != null) return ActionResult.Rejected(error);

            Run(() => Execute(action));
            return ActionResult.Accepted;
        }

        /// <summary>Does something, carries the game on to the next decision, and then tells the listeners.</summary>
        internal void Run(Action start)
        {
            _guard.Reset(nameof(GameLimits.StepsPerAction), nameof(GameLimits.Recalculations));
            _isRunning = true;
            try
            {
                for (var faults = 0; start != null; faults++)
                {
                    try
                    {
                        start();
                        start = null;
                        Advance();
                    }
                    catch (Exception e) when (_options.SkipsFaults && !(e is GameLoopException))
                    {
                        start = SkipFault(e, isLast: faults == MostFaults);
                    }
                }
            }
            catch (GameLoopException loop)
            {
                StopLoop(loop);
            }
            finally
            {
                _isRunning = false;
            }
            DeliverEvents();
        }

        private void Execute(GameAction action)
        {
            var player = State.GetPlayer(action.PlayerId);
            var choice = State.PendingChoice;
            State.Decision = DecisionType.None;
            State.PendingChoice = null;
            State.AssigningCardId = null;

            switch (action)
            {
                case PassPriority _:
                    player.HasPassedPriority = true;
                    State.NextPriorityPlayerId = (player.PlayerId + 1) % State.Players.Count;
                    break;
                case PlayLand play:
                    KeepPriority(player);
                    StartProcess(player, ExecutePlayLand(player, play));
                    break;
                case TapForMana tap:
                    KeepPriority(player);
                    var source = State.GetCard(tap.CardId);
                    StartProcess(player, UseManaAbility(player, source, source.Effective.ManaOptions[tap.OptionIndex]));
                    break;
                case CastSpell cast:
                    StartProcess(player, Cast(player, cast));
                    break;
                case ActivateAbility activate:
                    StartProcess(player, Activate(player, activate));
                    break;
                case DeclareAttackers attack:
                    ExecuteDeclareAttackers(player, attack);
                    break;
                case DeclareBlockers block:
                    ExecuteDeclareBlockers(player, block);
                    break;
                case AssignDamage assign when assign.Parts.Count == 0:
                    StartProcess(player, DivideDamage(player, assign.CreatureId));
                    break;
                case AssignDamage assign:
                    if (State.Combat.Attackers.FirstOrDefault(a => a.CardId == assign.CreatureId) is AttackingCreature attacking) attacking.Assignment = assign.Parts;
                    else State.Combat.BlockerAssignments[assign.CreatureId] = assign.Parts;
                    break;
                case ResolveChoice answer:
                    ExecuteChoice(player, choice, answer.OptionIndex);
                    break;
                case Concede _:
                    // Whatever the game was waiting for is worked out again without this player.
                    LosePlayers(new[] { (player, "conceded") });
                    break;
                default:
                    throw new NotSupportedException($"Unknown action {action.GetType().Name}.");
            }
        }

        /// <summary>
        /// Carries the game forward until somebody has to decide something. The order matters: whatever is half
        /// done comes first, then the actions a step begins with, state-based actions, triggered abilities, and
        /// only then priority.
        /// </summary>
        private void Advance()
        {
            while (!State.IsGameOver && State.Decision == DecisionType.None)
            {
                CountStep();
                if (_restart != null) Restart();
                else if (State.HeldEvents.Count > 0) ContinueHeldEvent();
                else if (State.OpenOrders.Count > 0) AskAboutOrder();
                else if (State.Miracles.Count > 0) AskAboutMiracle();
                else if (_process != null) ContinueProcess();
                else if (State.AsItHappened.Count > 0) StartProcess(State.GetPlayer(State.AsItHappened.Peek().PlayerId), ((IGameEffects)this).DoWhatHappened());
                else if (HasCardsToReturn()) StartProcess(State.GetPlayer(State.GetCard(State.CardsToReturn[0].CardId).OwnerId), ReturnNextExiledCards());
                else if (State.Step == TurnStep.Setup) AdvanceSetup();
                else if (!State.HasTakenTurnBasedActions) TakeTurnBasedActions();
                else if (State.Step == TurnStep.Untap) AdvanceStep();
                else if (!RunStateBasedActions()) continue;
                else if (State.IsTurnEnding) GoToCleanup();
                else if (State.IsCombatEnding) LeaveCombat();
                else if (State.PendingTriggers.Count > 0) PutNextTriggerOnStack();
                else if (State.Step == TurnStep.Cleanup && !State.CleanupNeedsPriority) AdvanceStep();
                else if (State.LivingPlayers.All(p => p.HasPassedPriority)) FinishPriorityRound();
                else GivePriority();
            }
        }

        // ---------------------------------------------------------------- Loop guard

        private void CountStep() => _guard.Count(nameof(GameLimits.StepsPerAction), _guard.Limits.StepsPerAction, DescribeSituation);

        private string DescribeSituation()
        {
            var top = State.Stack.LastOrDefault();
            return $"Turn {State.TurnNumber}, {State.Step}, {State.Battlefield.Count()} permanents, {State.PendingTriggers.Count} waiting triggers, " +
                   $"{State.Stack.Count} on the stack{(top == null ? "" : $" (top: {top.Describe()})")}. " +
                   $"Last: {string.Join(" | ", _log.Skip(Math.Max(0, _log.Count - 5)))}";
        }

        /// <summary>Ends a game that is stuck, so that it stays in a state everyone can still look at.</summary>
        private void StopLoop(GameLoopException loop)
        {
            _guard.Reset(nameof(GameLimits.StepsPerAction), nameof(GameLimits.Recalculations));
            StopGame();
            Raise(new LoopGuardTripped(loop.Limit, loop.Value, loop.Message), "Loop guard: " + loop.Message);
            Raise(new GameEnded(null), "The game is a draw, because it was stuck in a loop.");
        }

        private void StopGame()
        {
            StopProcess();
            State.Decision = DecisionType.None;
            State.PendingChoice = null;
            State.AssigningCardId = null;
            State.Touch();
            RevealFaceDownCards(State.LivingPlayers);
            State.IsGameOver = true;
            State.WinnerId = null;
        }

        /// <summary>Leaves out the rest of what went wrong, so that everybody can play on.</summary>
        /// <param name="fault">The mistake in the program.</param>
        /// <param name="isLast">It goes wrong again and again.</param>
        /// <returns>How to go on, or null when the game is over.</returns>
        private Action SkipFault(Exception fault, bool isLast)
        {
            var item = _process != null && State.Resolving != null && State.Stack.Contains(State.Resolving) ? State.Resolving : null;
            StopProcess();
            Raise(new FaultSkipped(item?.Name, fault), $"{item?.Name ?? "Something"} could not be carried out because of a mistake in the program.");
            if (isLast)
            {
                StopGame();
                Raise(new GameEnded(null), "The game is a draw, because it could not go on.");
                return null;
            }
            return () =>
            {
                State.Touch();
                if (item == null) return;
                TakeOffStack(item);
                var card = State.GetCard(item.SourceCardId);
                if (item.Kind == StackItemKind.Spell && card.Zone == ZoneType.Stack && !card.HasLeftGame) FinishSpell(card, item);
            };
        }

        // ---------------------------------------------------------------- Processes

        private void StartProcess(PlayerState owner, IEnumerable<ChoiceRequest> steps)
        {
            if (_process != null) throw new InvalidOperationException("Another spell or ability is not finished yet.");
            _process = steps.GetEnumerator();
            (_crafterId, State.Paying) = (null, null);
            _processOwnerId = owner.PlayerId;
            _otherChoosers.Clear();
            _unseen.Clear();
        }

        private void StopProcess() => (_process, _request, _passedOn, State.Resolving, State.Paying, _acting) = (null, null, null, null, null, null);

        private void ContinueProcess()
        {
            if (_request == null)
            {
                if (_process.MoveNext()) _request = _process.Current;
                else if (AskAboutUnseen() is ChoiceRequest look) _request = look;
                else (_process, State.Resolving) = (null, null);
                return; // If a commander has to be moved, its owner is asked about that first.
            }

            // Players may have left the game since the question came up.
            var options = _request.Options.Where(IsStillThere).ToList();
            if (options.Count == 0) options = _request.Options.ToList();
            if (options.Count == 0) throw new InvalidOperationException($"\"{_request.Prompt}\" has no possible answer.");

            var player = State.GetPlayer(_request.PlayerId);
            if (player.HasLost && _request.CanBePassedOn && options.Count > 1)
            {
                player = FindOtherChooser(player);
                if (player == null) return; // Who it is has to be decided first.
            }
            if (player.HasLost || (options.Count == 1 && !options[0].IsCancel && !_request.IsAlwaysAsked))
            {
                // Options for doing nothing always come last.
                _request.WasLeftOpen = player.HasLost;
                Answer(options[options.Count - 1]);
                return;
            }
            ShowUnseen(player, _request);
            Ask(_request.Type, player, _request.Prompt, options, _request.SubjectCardId, _request);
        }

        // ---------------------------------------------------------------- Cards that a player looks at

        void IGameEffects.LookAt(int playerId, IEnumerable<CardInstance> cards) => _unseen.AddRange(cards.Select(c => (playerId, c.InstanceId)));

        /// <summary>The next question to a player shows the hidden cards that they are looking at.</summary>
        private void ShowUnseen(PlayerState player, ChoiceRequest request)
        {
            var more = _unseen.Where(u => u.PlayerId == player.PlayerId).Select(u => u.CardId).Except(request.Shown.Select(s => s.CardId)).Distinct().ToList();
            if (more.Count > 0) request.ShowingMore(more.Select(State.GetCard));
        }

        /// <summary>
        /// When a spell or ability has let players look at cards and there was nothing to decide about them, they still get to see them at its
        /// end. Cards that everybody or their owner sees by now are left out. Null when nothing is left to show.
        /// </summary>
        private ChoiceRequest AskAboutUnseen()
        {
            while (_unseen.Count > 0)
            {
                var player = State.GetPlayer(_unseen[0].PlayerId);
                var cards = _unseen.Where(u => u.PlayerId == player.PlayerId).Select(u => State.GetCard(u.CardId)).Distinct()
                    .Where(c => c.Zone == ZoneType.Library || (c.Zone == ZoneType.Hand && c.OwnerId != player.PlayerId)).ToList();
                _unseen.RemoveAll(u => u.PlayerId == player.PlayerId);
                if (player.HasLost || cards.Count == 0) continue;
                return new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{(State.Resolving == null ? "" : State.Resolving.Name + ": ")}you looked at {string.Join(", ", cards.Select(c => c.Name))}.",
                    new[] { new ChoiceOption("OK") }) { IsAlwaysAsked = true }.Showing(cards);
            }
            return null;
        }

        /// <summary>
        /// Who chooses instead of a player who has left the game (800.4g). The controller of the spell or ability picks another opponent for
        /// it, who then makes all the choices of that player.
        /// </summary>
        /// <returns>Null when the controller is asked first.</returns>
        private PlayerState FindOtherChooser(PlayerState gone)
        {
            if (_otherChoosers.TryGetValue(gone.PlayerId, out var known) && !State.GetPlayer(known).HasLost) return State.GetPlayer(known);
            var others = State.TurnOrderFrom(_processOwnerId).Where(p => p.PlayerId != _processOwnerId).ToList();
            if (others.Count == 1)
            {
                LetChoose(others[0], gone);
                return others[0];
            }
            _passedOn = _request;
            _request = new ChoiceRequest(ChoiceType.Player, _processOwnerId, $"{(State.Resolving == null ? "" : State.Resolving.Name + ": ")}{gone.Name} has left the game. Which opponent chooses instead?",
                others.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), State.Resolving?.SourceCardId);
            return null;
        }

        private void LetChoose(PlayerState other, PlayerState gone)
        {
            _otherChoosers[gone.PlayerId] = other.PlayerId;
            WriteLog($"{other.Name} chooses instead of {gone.Name}, who has left the game.");
        }

        /// <summary>For an ability on the stack, the card is only its source, and that may be gone.</summary>
        private bool IsStillThere(ChoiceOption option) =>
            !(option.CardId is int cardId && option.Target.AbilityId == null && State.GetCard(cardId).HasLeftGame) &&
            !(option.Target.CardId is int targetId && State.GetCard(targetId).HasLeftGame) &&
            !(option.Target.PlayerId is int playerId && State.GetPlayer(playerId).HasLost) &&
            !(_request.Type == ChoiceType.Player && !option.IsCancel && State.GetPlayer(option.Value).HasLost);

        private void Answer(ChoiceOption option)
        {
            _request.Answer = option;
            _request = null;
            if (_passedOn == null) return;
            LetChoose(State.GetPlayer(option.Value), State.GetPlayer(_passedOn.PlayerId));
            (_request, _passedOn) = (_passedOn, null);
        }

        // ---------------------------------------------------------------- Priority

        private void GivePriority()
        {
            var player = State.TurnOrderFrom(State.NextPriorityPlayerId).First();
            State.NextPriorityPlayerId = player.PlayerId;
            State.DecisionPlayerId = player.PlayerId;
            State.Decision = DecisionType.Priority;
            Raise(new PriorityChanged(player.PlayerId));
        }

        /// <summary>A player who acts gets priority back, and everyone else has to pass again.</summary>
        private void KeepPriority(PlayerState player)
        {
            ClearPasses();
            State.NextPriorityPlayerId = player.PlayerId;
        }

        private void ClearPasses()
        {
            foreach (var player in State.Players) player.HasPassedPriority = false;
        }

        private void FinishPriorityRound()
        {
            ClearPasses();
            State.NextPriorityPlayerId = State.ActivePlayerId;
            if (State.Stack.Count == 0)
            {
                AdvanceStep();
                return;
            }
            var top = State.Stack[State.Stack.Count - 1];
            StartProcess(State.GetPlayer(top.ControllerId), Resolve(top));
        }

        // ---------------------------------------------------------------- Events

        private void Raise(GameEvent gameEvent, string text = null)
        {
            CountStep();
            gameEvent.Sequence = ++_eventCount;
            gameEvent.Text = text;
            if (text != null) WriteLog(text);
            _undelivered.Enqueue(gameEvent);
        }

        private void WriteLog(string text) => _log.Add(text);

        private void DeliverEvents()
        {
            // A listener that submits an action gets here again; the outer call then delivers those events too.
            if (_isDelivering) return;
            _isDelivering = true;
            try
            {
                while (_undelivered.Count > 0)
                {
                    // Not inside the Invoke call: without a listener, ?. would skip the Dequeue as well.
                    var next = _undelivered.Dequeue();
                    EventRaised?.Invoke(next);
                }
            }
            finally
            {
                _isDelivering = false;
            }
        }
    }
}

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
        internal TableAction(string text, GameAction action, int? cardId = null, int? playerId = null, bool isQuiet = false)
        {
            Text = text;
            Action = action;
            CardId = cardId;
            PlayerId = playerId;
            IsQuiet = isQuiet;
        }

        public string Text { get; }
        public GameAction Action { get; }

        /// <summary>The card it is about, if any.</summary>
        public int? CardId { get; }

        /// <summary>The player it is about, for a target.</summary>
        public int? PlayerId { get; }

        /// <summary>For taking something back.</summary>
        public bool IsQuiet { get; }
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
        public float Response { get; set; } = 3;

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
    public sealed class TableGame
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
        private readonly Dictionary<int, GameTarget> _combatPicks = new Dictionary<int, GameTarget>();
        private IReadOnlyList<GameAction> _plays;
        private ILookup<int, GameTarget> _pickTargets;
        private string _loopStop;

        // What happens next by itself, and when. Without it the game waits for you.
        private GameAction _next;
        private float _wait;
        private bool _isResponse;
        private bool _isHeld;

        /// <summary>The turn that you have ended before its last part, or 0.</summary>
        private int _endedTurn;

        // The turn whose time is counted, what is left of it, and the last turn in which it ran out.
        private readonly BasicBot _standIn;
        private int _timedTurn = -1;
        private float _turnTimeLeft;
        private int _timedOutTurn = -1;

        private readonly SoundCues _sounds = new SoundCues();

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
            TimeOutsLeft = _pace.TimeOuts;
            _bots = bots.ToDictionary(id => id, id => new BasicBot(id));
            _engine.EventRaised += e =>
            {
                if (e is LoopGuardTripped stop) _loopStop = stop.Diagnostics;
                _sounds.Listen(e, State);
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
        public IReadOnlyList<string> Log => _engine.Log;
        public TableView GetView() => new TableView(State, _seat);

        /// <summary>The card that the next thing to resolve comes from, or null.</summary>
        public TableCard GetTopOfStack()
        {
            var top = State.Stack.LastOrDefault();
            return top != null && State.TryGetCard(top.SourceCardId, out var card) && card.Zone != ZoneType.Hand && card.Zone != ZoneType.Library
                ? TableCard.FaceUp(State, top.ControllerId, new[] { card }, _seat)
                : null;
        }

        /// <summary>The cards of a pile one by one, with the top one first.</summary>
        public IReadOnlyList<TableCard> GetCards(TableCard pile) =>
            pile.CardIds.Select(id => TableCard.FaceUp(State, pile.SeatId, new[] { State.GetCard(id) }, _seat)).ToList();

        /// <summary>The card an answer is about, which may be one from your library, or null.</summary>
        public TableCard GetCard(TableAction action) =>
            action.CardId is int id && State.TryGetCard(id, out var card) ? TableCard.FaceUp(State, card.OwnerId, new[] { card }, _seat) : null;

        /// <summary>True also when you are out. Only an online game goes on after that.</summary>
        public bool IsOver => State.IsGameOver || State.GetPlayer(_seat).HasLost;

        /// <summary>Goes up whenever there may be something else to see or to do than before.</summary>
        internal int Revision { get; private set; }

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

        private bool IsYourTurnToDecide => State.Decision != DecisionType.None && State.DecisionPlayerId == _seat;

        /// <summary>Null while the opening hands are decided.</summary>
        public TurnPart? Part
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

        /// <summary>True when nothing goes on before you do something.</summary>
        public bool IsWaitingForYou => !IsOver && IsYourTurnToDecide && (_next == null || _isHeld);

        /// <summary>From 1 down to 0 while you can respond, and null when no time is running.</summary>
        public float? ResponseLeft => _isResponse && !_isHeld ? Math.Max(0, Math.Min(1, _wait / Math.Max(_pace.Response, 0.01f))) : (float?)null;

        /// <summary>True while your cards can answer something, whether the time is running or stopped.</summary>
        public bool IsResponding => _isResponse;

        /// <summary>The seconds you have left in this turn, or null without a limit. It only goes down while the game waits for you.</summary>
        public float? TurnTimeLeft => _pace.Turn > 0 && !IsOver ? Math.Max(0, _turnTimeLeft) : (float?)null;

        /// <summary>How often you still get more time when it has run out.</summary>
        public int TimeOutsLeft { get; private set; }

        /// <summary>What there is to hear since the last time this was asked.</summary>
        public IReadOnlyList<SoundType> TakeSounds() => _sounds.Take();

        /// <summary>Lets time pass.</summary>
        /// <returns>True when something happened.</returns>
        public bool Tick(float seconds)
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
                Revision++;
                TimeOutsLeft--;
                _turnTimeLeft = _pace.TimeOut;
                return true;
            }
            // The rest of this turn goes on without you. Attacks and blocks that you have picked still count.
            _timedOutTurn = State.TurnNumber;
            var isFighting = State.Decision == DecisionType.DeclareAttackers || State.Decision == DecisionType.DeclareBlockers;
            if (!isFighting || _combatPicks.Count == 0 || !MainButton.Press().IsAccepted) PlanNext();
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
            _pickTargets = null;
            _combatPicks.Clear();
            _next = null;
            _isResponse = _isHeld = false;
            var look = GetTimeToLook();
            if (State.IsGameOver || (IsOver && _table.Count == 1)) return;
            if (_timedTurn != State.TurnNumber)
            {
                _timedTurn = State.TurnNumber;
                _turnTimeLeft = _pace.Turn;
            }

            var delay = 0f;
            var bot = _isAway && State.DecisionPlayerId == _seat ? _standIn : _bots.TryGetValue(State.DecisionPlayerId, out var other) ? other : null;
            if (bot != null)
            {
                _next = bot.Choose(State);
                if (IsVisible(_next)) delay = _pace.BotAction;
            }
            else if (State.DecisionPlayerId == _seat)
            {
                _next = FindAutomaticAction();
                if (_isResponse) delay = _pace.Response;
            }
            else return; // Somebody else has to decide, and their game goes on by itself or waits for them.
            _wait = _isResponse ? delay : Math.Max(delay, look);
            if (_isResponse && _pace.Response <= 0) _isHeld = true;

            if (_next != null || State.Decision != DecisionType.DeclareAttackers) return;
            // Creatures that have to attack are picked from the start.
            foreach (var attack in GetSmallestAttack().Attacks) _combatPicks[attack.AttackerId] = attack.Target;
        }

        /// <summary>What you would not want to be asked about, or null when it is up to you. Also decides whether you can respond.</summary>
        private GameAction FindAutomaticAction()
        {
            if (_timedOutTurn == State.TurnNumber) return FindHurriedAction();
            var isEnding = _endedTurn == State.TurnNumber;
            if (State.Decision == DecisionType.DeclareAttackers) return isEnding ? GetSmallestAttack() : null;
            if (State.Decision != DecisionType.Priority) return null;

            var pass = new PassPriority(_seat);
            if (State.Stack.Count > 0)
            {
                _isResponse = State.Stack.Last().ControllerId != _seat && CanPlaySomething;
                return pass;
            }
            if (State.ActivePlayerId == _seat)
            {
                if (isEnding) return pass;
                switch (State.Step)
                {
                    case TurnStep.Upkeep:
                        _isResponse = CanPlaySomething;
                        return pass;
                    case TurnStep.PrecombatMain: return null;
                    case TurnStep.DeclareBlockers:
                    case TurnStep.PostcombatMain: return CanPlaySomething ? null : pass;
                    default: return pass;
                }
            }
            var isAttacked = State.Combat?.Attackers.Any(a => a.DefendingPlayerId == _seat) == true;
            var isMoment = State.Step == TurnStep.EndStep || (isAttacked && (State.Step == TurnStep.DeclareAttackers || State.Step == TurnStep.DeclareBlockers));
            _isResponse = isMoment && CanPlaySomething;
            return pass;
        }

        /// <summary>What happens when your time has run out: as little as possible, and a sensible answer to every question.</summary>
        private GameAction FindHurriedAction()
        {
            switch (State.Decision)
            {
                case DecisionType.Priority: return new PassPriority(_seat);
                case DecisionType.DeclareAttackers: return GetSmallestAttack();
                case DecisionType.DeclareBlockers: return new DeclareBlockers(_seat);
                case DecisionType.Choice when State.PendingChoice.Type == ChoiceType.Mulligan: return new ResolveChoice(_seat, State.PendingChoice.Id, 0);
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

        // ---------------------------------------------------------------- What you can do

        /// <summary>What is going on, or what the game wants from you.</summary>
        public string Prompt
        {
            get
            {
                if (_loopStop != null) return $"The loop guard has stopped the game. {_loopStop}";
                if (State.IsGameOver) return State.WinnerId is int winner ? winner == _seat ? "You win the game!" : $"{NameOf(winner)} wins the game." : "The game is a draw.";
                if (IsOver) return "You are out of the game.";
                if (WaitedFor is string name)
                {
                    if (State.Step == TurnStep.Setup) return $"{name} looks at an opening hand.";
                    // Whoever is about to be named already is not named twice.
                    var moment = DescribeMoment();
                    return State.Stack.Count == 0 && State.ActivePlayerId == State.DecisionPlayerId ? moment : $"{moment} Waiting for {name}.";
                }
                if (_isResponse) return $"{DescribeMoment()} Click a glowing card to {(State.ActivePlayerId == _seat ? "use it now" : "respond")}.";
                if (_next != null) return DescribeMoment();
                switch (State.Decision)
                {
                    case DecisionType.Choice: return State.PendingChoice.Prompt;
                    case DecisionType.DeclareAttackers:
                        return "Click each creature that should attack." + (State.LivingPlayers.Count() > 2 ? " Click it again to attack somebody else." : "");
                    case DecisionType.DeclareBlockers:
                        return "You are being attacked. Click a creature to block with it." +
                               (State.Combat.Attackers.Count(a => a.DefendingPlayerId == _seat) > 1 ? " Click it again to block another attacker." : "");
                    case DecisionType.AssignDamage:
                        var attacker = State.GetCard(State.AssigningCardId.Value);
                        return $"{attacker.Name} is blocked by several creatures. Who gets its {attacker.Power} damage?";
                }
                if (State.Step == TurnStep.DeclareBlockers) return "The blocks are set. Use a glowing card now, or go on to the damage.";
                return CanPlaySomething ? "Your turn. Click a glowing card to play it." : "Your turn. There is nothing you can play right now.";
            }
        }

        /// <summary>The name of another person that the game waits for, or null. Bots answer at once.</summary>
        private string WaitedFor => _table.Any(t => t != this && t._seat == State.DecisionPlayerId) ? NameOf(State.DecisionPlayerId) : null;

        private string DescribeMoment()
        {
            if (State.Stack.Count > 0)
            {
                var top = State.Stack.Last();
                return $"{NameOf(top.ControllerId)}: {top.Describe().TrimEnd('.')}.";
            }
            if (State.Step == TurnStep.Setup) return "The others look at their opening hands.";
            var name = NameOf(State.ActivePlayerId);
            var isYourTurn = State.ActivePlayerId == _seat;
            if (_isResponse && !isYourTurn)
            {
                if (State.Step == TurnStep.EndStep) return $"{name} is about to end the turn.";
                return State.Step == TurnStep.DeclareAttackers ? $"{name} attacks you." : "The blocks are set, and damage comes next.";
            }
            return isYourTurn ? "Your turn." : $"{name} is playing.";
        }

        private string NameOf(int playerId) => playerId == _seat ? "You" : State.GetPlayer(playerId).Name;

        /// <summary>The button that moves the game on, or null when there is nothing to move on from.</summary>
        public TableButton MainButton
        {
            get
            {
                if (IsOver || !IsYourTurnToDecide || (_next != null && !_isResponse)) return null;
                if (_isResponse) return new TableButton(State.ActivePlayerId == _seat && State.Stack.Count == 0 ? "Go to Draw" : "Don't Respond", () => Submit(_next));
                switch (State.Decision)
                {
                    case DecisionType.Choice: return null;
                    case DecisionType.DeclareAttackers:
                        return new TableButton(_combatPicks.Count == 0 ? "Don't Attack" : $"Attack with {_combatPicks.Count}", () => Submit(
                            new DeclareAttackers(_seat, _combatPicks.Select(p => new AttackDeclaration(p.Key, p.Value)).ToArray())));
                    case DecisionType.DeclareBlockers:
                        return new TableButton(_combatPicks.Count == 0 ? "Don't Block" : $"Block with {_combatPicks.Count}", () => Submit(
                            new DeclareBlockers(_seat, _combatPicks.Select(p => new BlockDeclaration(p.Key, p.Value.CardId.Value)).ToArray())));
                    case DecisionType.AssignDamage: return new TableButton("Deal Damage", () => Submit(LegalActionGenerator.GetLegalActions(State, _seat)[0]));
                }
                if (State.Step == TurnStep.PrecombatMain && CanAttack) return new TableButton("Go to Combat", () => Submit(new PassPriority(_seat)));
                return State.Step == TurnStep.DeclareBlockers ? new TableButton("Deal Damage", () => Submit(new PassPriority(_seat))) : new TableButton("End Turn", EndTurn);
            }
        }

        /// <summary>The other thing you may want at this moment, or null.</summary>
        public TableButton SecondButton
        {
            get
            {
                if (IsOver || !IsYourTurnToDecide) return null;
                if (_isResponse) return _isHeld ? null : new TableButton("Wait", Hold);
                if (_next != null) return null;
                if (State.Decision == DecisionType.Priority && State.Step == TurnStep.PrecombatMain && CanAttack) return new TableButton("End Turn", EndTurn);
                return State.Decision == DecisionType.DeclareAttackers && GetPickTargets().Any(c => !_combatPicks.ContainsKey(c.Key))
                    ? new TableButton("Attack with Everything", PickAll)
                    : null;
            }
        }

        private bool CanAttack => LegalActionGenerator.GetPossibleAttacks(State, _seat).Count > 0;

        /// <summary>Goes through the rest of the turn without attacking, unless a creature has to.</summary>
        private ActionResult EndTurn()
        {
            _endedTurn = State.TurnNumber;
            return Submit(new PassPriority(_seat));
        }

        /// <summary>Stops the time for a response, if there is any.</summary>
        public ActionResult Hold()
        {
            if (_isResponse && !_isHeld) Revision++;
            _isHeld = _isResponse;
            return default;
        }

        /// <summary>The answers to a question. Everything else is done with the two buttons and by selecting cards.</summary>
        public IReadOnlyList<TableAction> GetActions()
        {
            if (!IsYourDecision) return Array.Empty<TableAction>();
            var legal = LegalActionGenerator.GetLegalActions(State, _seat);
            switch (State.Decision)
            {
                case DecisionType.Choice: return legal.OfType<ResolveChoice>().Select(ToTableAction).ToList();
                case DecisionType.AssignDamage: return legal.OfType<AssignDamage>().Skip(1).Select(ToTableAction).ToList(); // The first is the button.
                default: return Array.Empty<TableAction>();
            }
        }

        /// <summary>What selecting a card can do. Actions that read the same, like playing one of two Forests, count once.</summary>
        public IReadOnlyList<TableAction> GetActions(TableCard card)
        {
            if (!IsYourDecision || !card.IsFaceUp) return Array.Empty<TableAction>();
            var actions = State.Decision == DecisionType.Priority ? Plays.Select(ToTableAction) : GetActions();
            return actions.Where(a => a.CardId is int id && card.CardIds.Contains(id)).GroupBy(a => a.Text).Select(g => g.First()).ToList();
        }

        /// <summary>What selecting a player can do, which is choosing them as a target.</summary>
        public IReadOnlyList<TableAction> GetActions(int playerId) => GetActions().Where(a => a.PlayerId == playerId).ToList();

        /// <summary>
        /// Tapping a permanent for mana by hand. That is hardly ever needed, because the game taps for whatever is played.
        /// </summary>
        public IReadOnlyList<TableAction> GetManaActions(TableCard card) => !IsYourDecision || State.Decision != DecisionType.Priority
            ? Array.Empty<TableAction>()
            : LegalActionGenerator.GetLegalActions(State, _seat).OfType<TapForMana>().Where(t => card.CardIds.Contains(t.CardId))
                .Select(ToTableAction).GroupBy(a => a.Text).Select(g => g.First()).ToList();

        /// <summary>True while the game listens to you, which includes the time for a response.</summary>
        private bool IsYourDecision => !IsOver && !_isAway && State.DecisionPlayerId == _seat && (_next == null || _isResponse);

        private bool CanPlaySomething => Plays.Count > 0;

        /// <summary>They are worked out once per decision, because every card on the table asks for them.</summary>
        private IReadOnlyList<GameAction> Plays => _plays ?? (_plays = LegalActionGenerator.GetPlays(State, _seat));

        // ---------------------------------------------------------------- Attacks and blocks

        /// <summary>The attacks or blocks picked so far, by creature. Nothing is submitted until they are confirmed.</summary>
        public IReadOnlyDictionary<int, GameTarget> CombatPicks => _combatPicks;

        /// <summary>True when selecting the card changes an attack or block.</summary>
        public bool CanPick(TableCard card) => card.IsFaceUp && GetPickTargets()[card.CardIds[0]].Any();

        /// <summary>Goes on to the next thing the creature can attack or block, and after the last one to nothing.</summary>
        public void Pick(TableCard card)
        {
            var id = card.CardIds[0];
            var targets = GetPickTargets()[id].ToList();
            if (targets.Count == 0) return;
            var next = _combatPicks.TryGetValue(id, out var picked) ? targets.IndexOf(picked) + 1 : 0;
            if (next < targets.Count) _combatPicks[id] = targets[next];
            else _combatPicks.Remove(id);
        }

        /// <summary>The creatures that are not picked yet attack what the first one attacks.</summary>
        private ActionResult PickAll()
        {
            var common = _combatPicks.Values.FirstOrDefault();
            foreach (var creature in GetPickTargets())
            {
                if (!_combatPicks.ContainsKey(creature.Key)) _combatPicks[creature.Key] = creature.Contains(common) ? common : creature.First();
            }
            return default;
        }

        /// <summary>For example "attacks Bot 2", or null when nothing is picked for the card.</summary>
        public string DescribePick(TableCard card)
        {
            if (!card.IsFaceUp || !_combatPicks.TryGetValue(card.CardIds[0], out var target)) return null;
            return (State.Decision == DecisionType.DeclareAttackers ? "attacks " : "blocks ") + CardNotes.NameOf(State, target, _seat);
        }

        private ILookup<int, GameTarget> GetPickTargets() => _pickTargets ?? (_pickTargets = FindPickTargets());

        private ILookup<int, GameTarget> FindPickTargets()
        {
            var decision = IsYourDecision ? State.Decision : DecisionType.None;
            if (decision == DecisionType.DeclareAttackers)
            {
                return LegalActionGenerator.GetPossibleAttacks(State, _seat).ToLookup(a => a.AttackerId, a => a.Target);
            }
            var blocks = decision == DecisionType.DeclareBlockers ? LegalActionGenerator.GetPossibleBlocks(State, _seat) : Array.Empty<BlockDeclaration>();
            return blocks.ToLookup(b => b.BlockerId, b => GameTarget.Card(b.AttackerId));
        }

        private DeclareAttackers GetSmallestAttack() => LegalActionGenerator.GetLegalActions(State, _seat).OfType<DeclareAttackers>().First();

        // ---------------------------------------------------------------- Acting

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

        public ActionResult Concede() => Submit(new Concede(_seat));

        private TableAction ToTableAction(GameAction action)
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

        /// <summary>Two Bears are not the same when one of them is tapped, so permanents come with their state.</summary>
        private string DescribeOption(ChoiceOption option, int? cardId)
        {
            if (option.Target.PlayerId == _seat) return "You";
            if (!(cardId is int id) || !State.TryGetCard(id, out var card) || card.Zone != ZoneType.Battlefield) return option.Label;
            var notes = new[] { CardNotes.GetStats(card), card.IsTapped ? "tapped" : "" }.Where(n => n.Length > 0).Concat(CardNotes.Get(State, card, _seat)).ToList();
            return option.Label + (notes.Count == 0 ? "" : $" [{string.Join(", ", notes)}]");
        }
    }
}

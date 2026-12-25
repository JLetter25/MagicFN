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
    /// A game of one person against bots, with the flow of a turn: what needs no decision happens by itself, in your own
    /// turn the game waits for you, and in a bot's turn you get a moment to respond if you can.
    /// </summary>
    /// <remarks>Time only passes in <see cref="Tick"/>, so tests do not have to wait.</remarks>
    public sealed class TableGame
    {
        /// <summary>The seat of the person at the screen. All the others are bots.</summary>
        public const int You = 0;

        /// <summary>A safety net, so that a rules bug cannot freeze Unity.</summary>
        private const int MaximumActionsPerTick = 1000;

        private readonly GameEngine _engine;
        private readonly TablePace _pace;
        private readonly Dictionary<int, BasicBot> _bots;
        private IReadOnlyList<GameAction> _plays;
        private string _loopStop;

        // What happens next by itself, and when. Without it the game waits for you.
        private GameAction _next;
        private float _wait;
        private bool _isResponse;
        private bool _isHeld;

        /// <summary>The turn that you have ended before its last part, or 0.</summary>
        private int _endedTurn;

        // The turn whose time is counted, what is left of it, and the last turn in which it ran out.
        private readonly BasicBot _standIn = new BasicBot(You);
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
        {
            _engine = engine;
            _pace = pace ?? new TablePace();
            TimeOutsLeft = _pace.TimeOuts;
            _bots = State.Players.Where(p => p.PlayerId != You).ToDictionary(p => p.PlayerId, p => new BasicBot(p.PlayerId));
            _engine.EventRaised += e =>
            {
                if (e is LoopGuardTripped stop) _loopStop = stop.Diagnostics;
                _sounds.Listen(e, State);
            };
            if (State.Decision == DecisionType.None && !State.IsGameOver) _engine.Start();
            PlanNext();
        }

        public GameState State => _engine.State;
        public IReadOnlyList<string> Log => _engine.Log;
        public TableView GetView() => new TableView(State, You);

        /// <summary>The card that the next thing to resolve comes from, or null.</summary>
        public TableCard GetTopOfStack()
        {
            var top = State.Stack.LastOrDefault();
            return top != null && State.TryGetCard(top.SourceCardId, out var card) && card.Zone != ZoneType.Hand && card.Zone != ZoneType.Library
                ? TableCard.FaceUp(State, top.ControllerId, new[] { card })
                : null;
        }

        /// <summary>The cards of a pile one by one, with the top one first.</summary>
        public IReadOnlyList<TableCard> GetCards(TableCard pile) =>
            pile.CardIds.Select(id => TableCard.FaceUp(State, pile.SeatId, new[] { State.GetCard(id) })).ToList();

        /// <summary>The card an answer is about, which may be one from your library, or null.</summary>
        public TableCard GetCard(TableAction action) =>
            action.CardId is int id && State.TryGetCard(id, out var card) ? TableCard.FaceUp(State, card.OwnerId, new[] { card }) : null;

        /// <summary>True also when you are out and only bots are left.</summary>
        public bool IsOver => State.IsGameOver || State.GetPlayer(You).HasLost;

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
        public bool IsWaitingForYou => !IsOver && (_next == null || _isHeld);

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
                TimeOutsLeft--;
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
            _plays = null;
            Picks = null;
            _next = null;
            _isResponse = _isHeld = false;
            var look = GetTimeToLook();
            if (IsOver) return;
            if (_timedTurn != State.TurnNumber)
            {
                _timedTurn = State.TurnNumber;
                _turnTimeLeft = _pace.Turn;
            }

            var delay = 0f;
            if (State.DecisionPlayerId == You)
            {
                _next = FindAutomaticAction();
                if (_isResponse) delay = _pace.Response;
            }
            else
            {
                _next = _bots[State.DecisionPlayerId].Choose(State);
                if (IsVisible(_next)) delay = _pace.BotAction;
            }
            _wait = _isResponse ? delay : Math.Max(delay, look);
            if (_isResponse && _pace.Response <= 0) _isHeld = true;

            if (_next == null) Picks = CreatePicks();
        }

        /// <summary>What you would not want to be asked about, or null when it is up to you. Also decides whether you can respond.</summary>
        private GameAction FindAutomaticAction()
        {
            if (_timedOutTurn == State.TurnNumber) return FindHurriedAction();
            var isEnding = _endedTurn == State.TurnNumber;
            if (State.Decision == DecisionType.DeclareAttackers) return isEnding ? GetSmallestAttack() : null;
            if (State.Decision != DecisionType.Priority) return null;

            var pass = new PassPriority(You);
            if (State.Stack.Count > 0)
            {
                _isResponse = State.Stack.Last().ControllerId != You && CanPlaySomething;
                return pass;
            }
            if (State.ActivePlayerId == You)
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
            var isAttacked = State.Combat?.Attackers.Any(a => a.DefendingPlayerId == You) == true;
            var isMoment = State.Step == TurnStep.EndStep || (isAttacked && (State.Step == TurnStep.DeclareAttackers || State.Step == TurnStep.DeclareBlockers));
            _isResponse = isMoment && CanPlaySomething;
            return pass;
        }

        /// <summary>What happens when your time has run out: as little as possible, and a sensible answer to every question.</summary>
        private GameAction FindHurriedAction()
        {
            switch (State.Decision)
            {
                case DecisionType.Priority: return new PassPriority(You);
                case DecisionType.DeclareAttackers: return GetSmallestAttack();
                case DecisionType.DeclareBlockers: return new DeclareBlockers(You);
                case DecisionType.Choice when State.PendingChoice.Type == ChoiceType.Mulligan: return new ResolveChoice(You, State.PendingChoice.Id, 0);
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
            if (top != null && top.Id != _seenStackItem) time = Math.Max(time, top.ControllerId == You ? _pace.LookAtOwn : _pace.Look);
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
                if (State.IsGameOver) return State.WinnerId is int winner ? winner == You ? "You win the game!" : $"{NameOf(winner)} wins the game." : "The game is a draw.";
                if (IsOver) return "You are out of the game.";
                if (_isResponse) return $"{DescribeMoment()} Click a glowing card to {(State.ActivePlayerId == You ? "use it now" : "respond")}.";
                if (_next != null) return DescribeMoment();
                switch (State.Decision)
                {
                    case DecisionType.Choice: return State.PendingChoice.Prompt;
                    case DecisionType.DeclareAttackers:
                    case DecisionType.DeclareBlockers: return DescribePicking();
                    case DecisionType.AssignDamage:
                        var attacker = State.GetCard(State.AssigningCardId.Value);
                        return $"{attacker.Name} is blocked by several creatures. Who gets its {attacker.Power} damage?";
                }
                if (State.Step == TurnStep.DeclareBlockers) return "The blocks are set. Use a glowing card now, or go on to the damage.";
                return CanPlaySomething ? "Your turn. Click a glowing card to play it." : "Your turn. There is nothing you can play right now.";
            }
        }

        private string DescribeMoment()
        {
            if (State.Stack.Count > 0)
            {
                var top = State.Stack.Last();
                return $"{NameOf(top.ControllerId)}: {top.Describe().TrimEnd('.')}.";
            }
            if (State.Step == TurnStep.Setup) return "The others look at their opening hands.";
            var name = NameOf(State.ActivePlayerId);
            var isYourTurn = State.ActivePlayerId == You;
            if (_isResponse && !isYourTurn)
            {
                if (State.Step == TurnStep.EndStep) return $"{name} is about to end the turn.";
                return State.Step == TurnStep.DeclareAttackers ? $"{name} attacks you." : "The blocks are set, and damage comes next.";
            }
            return isYourTurn ? "Your turn." : $"{name} is playing.";
        }

        private string NameOf(int playerId) => playerId == You ? "You" : State.GetPlayer(playerId).Name;

        /// <summary>The button that moves the game on, or null when there is nothing to move on from.</summary>
        public TableButton MainButton
        {
            get
            {
                if (IsOver || (_next != null && !_isResponse)) return null;
                if (_isResponse) return new TableButton(State.ActivePlayerId == You && State.Stack.Count == 0 ? "Go to Draw" : "Don't Respond", () => Submit(_next));
                switch (State.Decision)
                {
                    case DecisionType.Choice: return null;
                    case DecisionType.DeclareAttackers:
                    case DecisionType.DeclareBlockers:
                        if (Picks.Undecided.Count > 0) return null; // First they have to know whom.
                        var verb = Picks.IsAttack ? "Attack" : "Block";
                        return new TableButton(Picks.Targets.Count == 0 ? $"Don't {verb}" : $"{verb} with {Picks.Targets.Count}", ConfirmPicks);
                    case DecisionType.AssignDamage: return new TableButton("Deal Damage", () => Submit(LegalActionGenerator.GetLegalActions(State, You)[0]));
                }
                if (State.Step == TurnStep.PrecombatMain && CanAttack) return new TableButton("Go to Combat", () => Submit(new PassPriority(You)));
                return State.Step == TurnStep.DeclareBlockers ? new TableButton("Deal Damage", () => Submit(new PassPriority(You))) : new TableButton("End Turn", EndTurn);
            }
        }

        /// <summary>The other thing you may want at this moment, or null.</summary>
        public TableButton SecondButton
        {
            get
            {
                if (IsOver) return null;
                if (_isResponse) return _isHeld ? null : new TableButton("Wait", Hold);
                if (_next != null) return null;
                if (State.Decision == DecisionType.Priority && State.Step == TurnStep.PrecombatMain && CanAttack) return new TableButton("End Turn", EndTurn);
                if (Picks == null) return null;
                if (Picks.IsAttack && Picks.HasIdleCreatures) return new TableButton("Attack with Everything", () => Change(Picks.PickAll));
                return Picks.IsChanged ? new TableButton("Start Over", () => Change(Picks.StartOver)) : null;
            }
        }

        private bool CanAttack => LegalActionGenerator.GetPossibleAttacks(State, You).Count > 0;

        /// <summary>Goes through the rest of the turn without attacking, unless a creature has to.</summary>
        private ActionResult EndTurn()
        {
            _endedTurn = State.TurnNumber;
            return Submit(new PassPriority(You));
        }

        /// <summary>Stops the time for a response, if there is any.</summary>
        public ActionResult Hold()
        {
            _isHeld = _isResponse;
            return default;
        }

        /// <summary>The answers to a question. Everything else is done with the two buttons and by selecting cards.</summary>
        public IReadOnlyList<TableAction> GetActions()
        {
            if (!IsYourDecision) return Array.Empty<TableAction>();
            var legal = LegalActionGenerator.GetLegalActions(State, You);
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
            : LegalActionGenerator.GetLegalActions(State, You).OfType<TapForMana>().Where(t => card.CardIds.Contains(t.CardId))
                .Select(ToTableAction).GroupBy(a => a.Text).Select(g => g.First()).ToList();

        /// <summary>True while the game listens to you, which includes the time for a response.</summary>
        private bool IsYourDecision => !IsOver && State.DecisionPlayerId == You && (_next == null || _isResponse);

        private bool CanPlaySomething => Plays.Count > 0;

        /// <summary>They are worked out once per decision, because every card on the table asks for them.</summary>
        private IReadOnlyList<GameAction> Plays => _plays ?? (_plays = LegalActionGenerator.GetPlays(State, You));

        // ---------------------------------------------------------------- Attacks and blocks

        /// <summary>Your attacks or blocks while you are choosing them, and null at all other times.</summary>
        public CombatPicks Picks { get; private set; }

        /// <summary>True when selecting the card changes an attack or block.</summary>
        public bool CanPick(TableCard card) => card.IsFaceUp && Picks?.CanPick(card.CardIds[0]) == true;

        /// <summary>Selects one of your creatures to attack or block with, or calls it back.</summary>
        public void Pick(TableCard card)
        {
            if (CanPick(card)) Picks.Pick(card.CardIds[0]);
        }

        /// <summary>
        /// What your creatures would attack or block if you selected the card, or null. Any permanent of an opponent stands for
        /// its player, so that you do not have to aim well.
        /// </summary>
        public GameTarget? FindCombatTarget(TableCard card)
        {
            if (Picks == null || !card.IsFaceUp || card.Zone != ZoneType.Battlefield) return null;
            var itself = GameTarget.Card(card.CardIds[0]);
            return Picks.CanChoose(itself) ? itself : FindCombatTarget(card.SeatId);
        }

        /// <summary>The same for a player.</summary>
        public GameTarget? FindCombatTarget(int playerId)
        {
            var player = GameTarget.Player(playerId);
            return Picks?.CanChoose(player) == true ? player : (GameTarget?)null;
        }

        /// <summary>What there is to attack or block, when there is a choice.</summary>
        public IReadOnlyList<CombatOption> GetCombatOptions() => Picks == null || Picks.Options.Count < 2
            ? Array.Empty<CombatOption>()
            : Picks.Options.Select(o => new CombatOption(o, DescribeOption(o), Picks.Aim == o)).ToList();

        private string DescribeOption(GameTarget option)
        {
            var creatures = Picks.Targets.Where(p => p.Value == option).Select(p => State.GetCard(p.Key)).ToList();
            var name = CardNotes.NameOf(State, option);
            if (!Picks.IsAttack)
            {
                name += $" ({CardNotes.GetStats(State.GetCard(option.CardId.Value))})";
                return creatures.Count == 0 ? name : $"{name}: {Count(creatures.Count, "blocker")}";
            }
            name += option.PlayerId is int player ? $" ({State.GetPlayer(player).Life} life)" : $" (of {State.GetPlayer(State.GetCard(option.CardId.Value).ControllerId).Name})";
            return creatures.Count == 0 ? name : $"{name}: {Count(creatures.Count, "attacker")}, {creatures.Sum(GetCombatDamage)} damage";
        }

        /// <summary>For example "attacks Bot 2", or null when nothing is picked for the card.</summary>
        public string DescribePick(TableCard card)
        {
            if (Picks == null || !card.IsFaceUp) return null;
            var verb = Picks.IsAttack ? "attacks" : "blocks";
            if (Picks.Undecided.Contains(card.CardIds[0])) return verb + " whom?";
            return Picks.Targets.TryGetValue(card.CardIds[0], out var target) ? $"{verb} {CardNotes.NameOf(State, target)}" : null;
        }

        /// <summary>Why your creature cannot attack or block now, or null when it can or when that is not the question.</summary>
        public string ExplainWhyNot(TableCard card)
        {
            if (Picks == null || CanPick(card) || !card.IsFaceUp || card.SeatId != You || card.Zone != ZoneType.Battlefield) return null;
            var creature = State.GetCard(card.CardIds[0]);
            if (!creature.IsCreature) return $"{creature.Name} is not a creature, so it cannot {(Picks.IsAttack ? "attack" : "block")}.";
            if (Picks.IsAttack && !creature.IsTapped && creature.SummoningSickness && !creature.HasKeyword(Keyword.Haste)) return $"{creature.Name} is new this turn. It can attack from your next turn on.";
            return Picks.IsAttack ? LegalActionGenerator.ExplainNoAttack(State, You, creature.InstanceId) : LegalActionGenerator.ExplainNoBlock(State, You, creature.InstanceId);
        }

        /// <summary>Who attacks, blocks or aims at whom, with what you are choosing right now.</summary>
        public IReadOnlyList<TableArrow> GetArrows() =>
            TableArrow.Find(State).Concat(Picks == null ? Enumerable.Empty<TableArrow>() : TableArrow.Find(Picks)).ToList();

        private string DescribePicking()
        {
            var waiting = Picks.Undecided.Select(id => State.GetCard(id).Name).ToList();
            var verb = Picks.IsAttack ? "attack" : "block";
            if (waiting.Count > 0) return $"Now click whom {(waiting.Count == 1 ? waiting[0] : $"these {waiting.Count} creatures")} should {verb}.";

            var single = Picks.Options.Count == 1 ? CardNotes.NameOf(State, Picks.Options[0]) : null;
            var how = Picks.Options.Count == 0 ? (Picks.IsAttack ? "None of your creatures can attack." : "None of your creatures can block.")
                : Picks.Aim is GameTarget aim ? $"Creatures you click now {verb} {CardNotes.NameOf(State, aim)}."
                : single != null ? $"Click each creature that should {verb} {single}."
                : Picks.IsAttack ? "Click one of your creatures, then the player it should attack."
                : "Click one of your creatures, then the attacker it should block.";
            if (Picks.IsAttack) return how;

            var attackers = State.Combat.Attackers.Where(a => a.DefendingPlayerId == You).ToList();
            var damage = attackers.Where(a => a.Target.PlayerId == You && !Picks.Targets.Values.Contains(GameTarget.Card(a.CardId))).Sum(a => GetCombatDamage(State.GetCard(a.CardId)));
            var threat = $"{Count(attackers.Count, "creature")} attack{(attackers.Count == 1 ? "s" : "")} you.";
            return $"{threat} {(damage == 0 ? "" : $"Without {(Picks.Targets.Count == 0 ? "" : "more ")}blocks you take {damage} damage. ")}{how}";
        }

        private static int GetCombatDamage(CardInstance creature) => Math.Max(0, creature.Power) * (creature.HasKeyword(Keyword.DoubleStrike) ? 2 : 1);

        private static string Count(int number, string thing) => number == 1 ? $"1 {thing}" : $"{number} {thing}s";

        private static ActionResult Change(Action change)
        {
            change();
            return default;
        }

        private ActionResult ConfirmPicks() => Submit(Picks.IsAttack
            ? new DeclareAttackers(You, Picks.Targets.Select(p => new AttackDeclaration(p.Key, p.Value)).ToArray())
            : (GameAction)new DeclareBlockers(You, Picks.Targets.Select(p => new BlockDeclaration(p.Key, p.Value.CardId.Value)).ToArray()));

        private CombatPicks CreatePicks()
        {
            switch (State.Decision)
            {
                case DecisionType.DeclareAttackers:
                    // Creatures that have to attack are picked from the start.
                    return new CombatPicks(true, LegalActionGenerator.GetPossibleAttacks(State, You).Select(a => (a.AttackerId, a.Target)),
                        GetSmallestAttack().Attacks.Select(a => (a.AttackerId, a.Target)));
                case DecisionType.DeclareBlockers:
                    return new CombatPicks(false, LegalActionGenerator.GetPossibleBlocks(State, You).Select(b => (b.BlockerId, GameTarget.Card(b.AttackerId))));
                default: return null;
            }
        }

        private DeclareAttackers GetSmallestAttack() => LegalActionGenerator.GetLegalActions(State, You).OfType<DeclareAttackers>().First();

        // ---------------------------------------------------------------- Acting

        public ActionResult Submit(GameAction action)
        {
            var isVisible = IsVisible(action);
            var result = _engine.SubmitAction(action);
            if (!result.IsAccepted) return result;
            _sounds.FinishAction();
            if (isVisible) _lookTime = action.PlayerId == You ? _pace.LookAtOwn : action is PlayLand ? 0 : _pace.Look;
            PlanNext();
            return result;
        }

        public ActionResult Concede() => Submit(new Concede(You));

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
            if (option.Target.PlayerId == You) return "You";
            if (!(cardId is int id) || !State.TryGetCard(id, out var card) || card.Zone != ZoneType.Battlefield) return option.Label;
            var notes = new[] { CardNotes.GetStats(card), card.IsTapped ? "tapped" : "" }.Where(n => n.Length > 0).Concat(CardNotes.Get(State, card)).ToList();
            return option.Label + (notes.Count == 0 ? "" : $" [{string.Join(", ", notes)}]");
        }
    }
}

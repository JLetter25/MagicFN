using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>Something the deciding player can do, as a button or by selecting a card.</summary>
    public sealed class TableAction
    {
        internal TableAction(string text, GameAction action, int? cardId = null, bool isQuiet = false)
        {
            Text = text;
            Action = action;
            CardId = cardId;
            IsQuiet = isQuiet;
        }

        public string Text { get; }
        public GameAction Action { get; }

        /// <summary>The card it is about, if any.</summary>
        public int? CardId { get; }

        /// <summary>For taking something back and for giving up.</summary>
        public bool IsQuiet { get; }
    }

    /// <summary>
    /// A game in which all players share one screen. It keeps track of whose hand is open: the player who has to
    /// decide opens their hand, and it closes as soon as somebody else has to decide.
    /// </summary>
    public sealed class TableGame
    {
        /// <summary>A safety net: no turn comes near this many passes, so a rules bug cannot freeze Unity.</summary>
        private const int MaximumAutomaticActions = 1000;

        private readonly GameEngine _engine;
        private readonly Dictionary<int, GameTarget> _combatPicks = new Dictionary<int, GameTarget>();
        private IReadOnlyList<TableAction> _actions;
        private ILookup<int, GameTarget> _pickTargets;
        private string _loopStop;

        public TableGame(int seed, IReadOnlyList<PlayerSeat> seats, GameOptions options = null) : this(new GameEngine(seed, seats, options))
        {
            _engine.Start();
            FinishAction();
            NearPlayerId = State.DecisionPlayerId;
        }

        /// <summary>Takes over a game that is already running.</summary>
        internal TableGame(GameEngine engine)
        {
            _engine = engine;
            _engine.EventRaised += e =>
            {
                if (e is LoopGuardTripped stop) _loopStop = stop.Diagnostics;
            };
            FinishAction();
            NearPlayerId = State.DecisionPlayerId;
        }

        public GameState State => _engine.State;
        public IReadOnlyList<string> Log => _engine.Log;

        /// <summary>Whose hand is open, or null for nobody's.</summary>
        public int? ViewerId { get; private set; }

        /// <summary>Who sits on the near side. The table only turns when somebody opens their hand.</summary>
        public int NearPlayerId { get; private set; }

        /// <summary>True while the screen has to go to the deciding player before the game can go on.</summary>
        public bool NeedsHandover => !State.IsGameOver && ViewerId != State.DecisionPlayerId;

        /// <summary>The attacks or blocks picked so far, by creature. Nothing is submitted until they are confirmed.</summary>
        public IReadOnlyDictionary<int, GameTarget> CombatPicks => _combatPicks;

        private bool IsDeclaring => State.Decision == DecisionType.DeclareAttackers || State.Decision == DecisionType.DeclareBlockers;

        public TableView GetView() => new TableView(State, ViewerId);

        /// <summary>The deciding player has the screen now, so their hand can be shown.</summary>
        public void OpenHand()
        {
            if (State.IsGameOver) return;
            ViewerId = NearPlayerId = State.DecisionPlayerId;
            ForgetOptions();
        }

        // ---------------------------------------------------------------- Deciding

        /// <summary>What the game is waiting for. Until the right hand is open, it does not give away what a question is about.</summary>
        public string Prompt
        {
            get
            {
                if (_loopStop != null) return $"The loop guard has stopped the game. {_loopStop}";
                if (State.IsGameOver) return State.WinnerId is int winner ? $"{State.GetPlayer(winner).Name} wins the game." : "The game is a draw.";
                var name = State.GetPlayer(State.DecisionPlayerId).Name;
                if (NeedsHandover) return $"{name} {DescribeWait()}. Give {name} the screen, then select the button below.";
                switch (State.Decision)
                {
                    case DecisionType.Choice: return $"{name}: {State.PendingChoice.Prompt}";
                    case DecisionType.DeclareAttackers: return $"{name}: select each creature that attacks, then Declare attackers. Select it again to change what it attacks.";
                    case DecisionType.DeclareBlockers: return $"{name}: select each creature that blocks, then Declare blockers. Select it again to change what it blocks.";
                    case DecisionType.AssignDamage:
                        var attacker = State.GetCard(State.AssigningCardId.Value);
                        return $"{name}: divide {attacker.Power} damage from {attacker.Name}.";
                    default: return $"{name}: select a card with a gold edge to use it, or pass priority.";
                }
            }
        }

        private string DescribeWait()
        {
            switch (State.Decision)
            {
                case DecisionType.Choice: return "has to choose something";
                case DecisionType.DeclareAttackers: return "can attack";
                case DecisionType.DeclareBlockers: return "can block";
                case DecisionType.AssignDamage: return "has to divide combat damage";
                default: return "can play something";
            }
        }

        /// <summary>
        /// The buttons for the current decision. While the hand is closed there is only passing, because the other
        /// actions would tell everyone what the player holds.
        /// </summary>
        public IReadOnlyList<TableAction> GetActions() => _actions ?? (_actions = FindActions());

        private IReadOnlyList<TableAction> FindActions()
        {
            if (State.IsGameOver) return Array.Empty<TableAction>();
            var player = State.DecisionPlayerId;
            if (NeedsHandover)
            {
                return State.Decision == DecisionType.Priority
                    ? new[] { new TableAction("Pass priority", new PassPriority(player)) }
                    : Array.Empty<TableAction>();
            }

            var legal = LegalActionGenerator.GetLegalActions(State, player);
            var actions = new List<TableAction>();
            if (State.Decision == DecisionType.DeclareAttackers)
            {
                actions.Add(new TableAction($"Declare attackers ({_combatPicks.Count})",
                    new DeclareAttackers(player, _combatPicks.Select(p => new AttackDeclaration(p.Key, p.Value)).ToArray())));
            }
            else if (State.Decision == DecisionType.DeclareBlockers)
            {
                actions.Add(new TableAction($"Declare blockers ({_combatPicks.Count})",
                    new DeclareBlockers(player, _combatPicks.Select(p => new BlockDeclaration(p.Key, p.Value.CardId.Value)).ToArray())));
            }
            else
            {
                actions.AddRange(legal.Where(a => !(a is Concede)).Select(ToTableAction));
            }
            actions.AddRange(legal.OfType<Concede>().Select(a => new TableAction(a.Describe(State), a, isQuiet: true)));
            return actions;
        }

        /// <summary>What selecting a card can do. Actions that read the same, like tapping one of seven Forests, count once.</summary>
        public IReadOnlyList<TableAction> GetActions(TableCard card) => GetActions()
            .Where(a => a.CardId is int id && card.CardIds.Contains(id)).GroupBy(a => a.Text).Select(g => g.First()).ToList();

        /// <summary>True when selecting the card changes an attack or block.</summary>
        public bool CanPick(TableCard card) => card.CardIds.Count > 0 && GetPickTargets(card.CardIds[0]).Any();

        /// <summary>Goes on to the next thing the creature can attack or block, and after the last one to nothing.</summary>
        public void Pick(TableCard card)
        {
            var id = card.CardIds[0];
            var targets = GetPickTargets(id).ToList();
            if (targets.Count == 0) return;
            var next = _combatPicks.TryGetValue(id, out var picked) ? targets.IndexOf(picked) + 1 : 0;
            if (next < targets.Count) _combatPicks[id] = targets[next];
            else _combatPicks.Remove(id);
            ForgetOptions();
        }

        /// <summary>For example "attacks Player 2", or null when nothing is picked for the card.</summary>
        public string DescribePick(TableCard card)
        {
            if (!IsDeclaring || card.CardIds.Count == 0 || !_combatPicks.TryGetValue(card.CardIds[0], out var target)) return null;
            return (State.Decision == DecisionType.DeclareAttackers ? "attacks " : "blocks ") + CardNotes.NameOf(State, target);
        }

        private IEnumerable<GameTarget> GetPickTargets(int cardId) => (_pickTargets ?? (_pickTargets = FindPickTargets()))[cardId];

        private ILookup<int, GameTarget> FindPickTargets()
        {
            var player = State.DecisionPlayerId;
            var decision = NeedsHandover || State.IsGameOver ? DecisionType.None : State.Decision;
            if (decision == DecisionType.DeclareAttackers)
            {
                return LegalActionGenerator.GetPossibleAttacks(State, player).ToLookup(a => a.AttackerId, a => a.Target);
            }
            var blocks = decision == DecisionType.DeclareBlockers ? LegalActionGenerator.GetPossibleBlocks(State, player) : Array.Empty<BlockDeclaration>();
            return blocks.ToLookup(b => b.BlockerId, b => GameTarget.Card(b.AttackerId));
        }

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
                    return new TableAction(DescribeOption(option, cardId), answer, cardId, option.IsCancel);
                default: return new TableAction(action.Describe(State), action);
            }
        }

        /// <summary>Two Bears are not the same when one of them is tapped, so permanents come with their state.</summary>
        private string DescribeOption(ChoiceOption option, int? cardId)
        {
            if (!(cardId is int id) || !State.TryGetCard(id, out var card) || card.Zone != ZoneType.Battlefield) return option.Label;
            var notes = new[] { CardNotes.GetStats(card), card.IsTapped ? "tapped" : "" }.Where(n => n.Length > 0).Concat(CardNotes.Get(State, card)).ToList();
            return option.Label + (notes.Count == 0 ? "" : $" [{string.Join(", ", notes)}]");
        }

        // ---------------------------------------------------------------- Acting

        public ActionResult Submit(GameAction action)
        {
            var result = _engine.SubmitAction(action);
            if (result.IsAccepted) FinishAction();
            return result;
        }

        /// <summary>
        /// All players pass until the top of the stack resolves or the step ends. The players have to agree on that
        /// among themselves. If the same player decides again afterwards, their hand stays open.
        /// </summary>
        public void PassForEveryone()
        {
            var (turn, step, stack) = (State.TurnNumber, State.Step, State.Stack.Count);
            PassWhile(() => State.Decision == DecisionType.Priority && State.TurnNumber == turn && State.Step == step && State.Stack.Count == stack);
        }

        /// <summary>
        /// All players pass until the next turn, without attacking unless a creature has to. Stops early for a
        /// question, and when somebody can block.
        /// </summary>
        public void PassToNextTurn()
        {
            var turn = State.TurnNumber;
            PassWhile(() => State.TurnNumber == turn);
        }

        private void PassWhile(Func<bool> isUnfinished)
        {
            for (var i = 0; i < MaximumAutomaticActions && !State.IsGameOver && isUnfinished(); i++)
            {
                var player = State.DecisionPlayerId;
                GameAction action;
                if (State.Decision == DecisionType.Priority) action = new PassPriority(player);
                else if (State.Decision == DecisionType.DeclareAttackers) action = GetSmallestAttack();
                else break;
                if (!_engine.SubmitAction(action).IsAccepted) break;
            }
            FinishAction();
        }

        /// <summary>They are worked out once per decision, because every card on the table asks for them.</summary>
        private void ForgetOptions()
        {
            _actions = null;
            _pickTargets = null;
        }

        private DeclareAttackers GetSmallestAttack() =>
            LegalActionGenerator.GetLegalActions(State, State.DecisionPlayerId).OfType<DeclareAttackers>().First();

        private void FinishAction()
        {
            if (ViewerId != State.DecisionPlayerId || State.IsGameOver) ViewerId = null;
            _combatPicks.Clear();
            ForgetOptions();
            if (State.IsGameOver || State.Decision != DecisionType.DeclareAttackers) return;
            // Creatures that have to attack are picked from the start.
            foreach (var attack in GetSmallestAttack().Attacks) _combatPicks[attack.AttackerId] = attack.Target;
        }
    }
}

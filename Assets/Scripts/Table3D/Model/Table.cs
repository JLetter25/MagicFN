using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>
    /// A game as the person at the screen sees and plays it. That person is always player 0, <see cref="TableGame.You"/>. The
    /// game itself may run on this computer (<see cref="TableGame"/>) or on another one, so there is only plain data here, and
    /// nothing that this person may not know.
    /// </summary>
    public abstract class Table
    {
        // ---------------------------------------------------------------- What there is to see

        public TableView GetView() => Picks == null ? FindView() : Divide(FindView(), Picks);

        protected abstract TableView FindView();

        /// <summary>
        /// Tokens that share a place get places of their own while you choose attacks and blocks: those that do the same stay together.
        /// Selecting a place always means its first card.
        /// </summary>
        private static TableView Divide(TableView view, CombatPicks picks)
        {
            var does = picks.Pairs.ToLookup(p => p.CreatureId, p => p.Target);
            var blockedBy = picks.Pairs.Where(p => p.Target.CardId != null).ToLookup(p => p.Target.CardId.Value, p => p.CreatureId);
            string Find(int id) => string.Join(",", does[id].Select(t => $"{t.PlayerId}/{t.CardId}")) + "|" + string.Join(",", blockedBy[id].OrderBy(b => b)) + "|" + picks.Undecided.Contains(id) + picks.CanPick(id);
            IReadOnlyList<TableCard> Split(IReadOnlyList<TableCard> row) => row.All(c => c.Count == 1) ? row
                : row.SelectMany(c => c.Count == 1 ? new[] { c } : c.CardIds.GroupBy(Find).Select(g => c.Take(g.ToList()))).ToList();
            return view.With(view.Seats.Select(s => s.With(Split(s.FrontRow))).ToList());
        }

        /// <summary>The player whose cards lie in front of you: your own seat, or that of a player that you control.</summary>
        public abstract int NearSeat { get; }

        /// <summary>The game so far in words.</summary>
        public abstract IReadOnlyList<string> Log { get; }

        /// <summary>Null while the opening hands are decided.</summary>
        public abstract TurnPart? Part { get; }

        /// <summary>True also when you are out and the others go on.</summary>
        public abstract bool IsOver { get; }

        /// <summary>What is going on, or what the game wants from you.</summary>
        public abstract string Prompt { get; }

        /// <summary>Why you are asked and what the answers mean, in a sentence or two. Empty when there is nothing to add.</summary>
        public abstract string Explanation { get; }

        /// <summary>True when the next part of the turn begins as soon as you do nothing more, and mana that you have made is lost then.</summary>
        public bool WillLoseMana
        {
            get
            {
                if (!IsWaitingForYou || YourDecision != DecisionType.Priority) return false;
                var view = GetView();
                return view.StackItems.Count == 0 && view.Seats[view.NearSeat].Mana.Any(m => !m.IsKept);
            }
        }

        /// <summary>What the spell or ability that asks you is about to do, in the words of the card. Empty when nothing is being cast or activated.</summary>
        public abstract string Outcome { get; }

        /// <summary>
        /// Whom the game waits for and what they decide, such as "Dana chooses what to block with". Null when it waits for
        /// nobody or for you. Bots answer at once, so they are not named.
        /// </summary>
        public abstract string WaitingFor { get; }

        /// <summary>The card that asks you something, or else the one that the next thing to resolve comes from. Null when there is none.</summary>
        public abstract TableCard GetTopOfStack();

        /// <summary>The cards of a pile one by one, with the top one first.</summary>
        public abstract IReadOnlyList<TableCard> GetCards(TableCard pile);

        /// <summary>The card an answer is about, which may be one from your library, or null.</summary>
        public abstract TableCard GetCard(TableAction action);

        /// <summary>Who attacks, blocks or aims at whom, with what you are choosing right now.</summary>
        public IReadOnlyList<TableArrow> GetArrows() => GameArrows.Concat(Picks == null ? Enumerable.Empty<TableArrow>() : TableArrow.Find(Picks)).ToList();

        /// <summary>The arrows without your own plans.</summary>
        protected internal abstract IEnumerable<TableArrow> GameArrows { get; }

        /// <summary>What there is to hear since the last time this was asked.</summary>
        public abstract IReadOnlyList<SoundType> TakeSounds();

        /// <summary>What happened since the last time this was asked, as far as you may know it.</summary>
        public abstract IReadOnlyList<TableEvent> TakeEvents();

        /// <summary>Something you should know that is not a part of the game, or null. It is only said once.</summary>
        public virtual string TakeNotice() => null;

        /// <summary>What everybody did in numbers, in this turn, the one before and the whole game.</summary>
        public abstract TableStats GetStats();

        /// <summary>The cards that the question for you is about, apart from its answers. Some may lie open on the table.</summary>
        protected internal abstract IReadOnlyList<ShownCard> GetShownCards();

        // ---------------------------------------------------------------- Time

        /// <summary>Lets time pass.</summary>
        /// <returns>True when something happened.</returns>
        public abstract bool Tick(float seconds);

        /// <summary>True when nothing goes on before you do something.</summary>
        public abstract bool IsWaitingForYou { get; }

        /// <summary>True while your cards can answer something, whether the time is running or stopped.</summary>
        public abstract bool IsResponding { get; }

        /// <summary>From 1 down to 0 while you can respond, and null when no time is running.</summary>
        public abstract float? ResponseLeft { get; }

        /// <summary>The seconds you have left in this turn, or null without a limit. It only goes down while the game waits for you.</summary>
        public abstract float? TurnTimeLeft { get; }

        /// <summary>How often you still get more time when it has run out.</summary>
        public abstract int TimeOutsLeft { get; }

        // ---------------------------------------------------------------- What you can do

        /// <summary>What the game wants from you now, and None while it wants nothing.</summary>
        public abstract DecisionType YourDecision { get; }

        /// <summary>Differs for every question the game asks you. Null when there is none.</summary>
        public abstract int? QuestionId { get; }

        /// <summary>The button that moves the game on, or null when there is nothing to move on from.</summary>
        public abstract TableButton MainButton { get; }

        /// <summary>The other thing you may want at this moment, or null.</summary>
        public abstract TableButton SecondButton { get; }

        /// <summary>The answers to a question. Everything else is done with the two buttons and by selecting cards.</summary>
        public abstract IReadOnlyList<TableAction> GetActions();

        /// <summary>The question that these answers are for, sorted for showing it. Null when you are not asked anything.</summary>
        public TableQuestion GetQuestion() => TableQuestion.Find(this);

        /// <summary>What selecting a card can do. Actions that read the same, like playing one of two Forests, count once.</summary>
        public abstract IReadOnlyList<TableAction> GetActions(TableCard card);

        /// <summary>Why you cannot play the card from your hand or the command zone now. Null when you can, and for all other cards.</summary>
        public string ExplainWhyNotPlay(TableCard card)
        {
            if (!card.IsFaceUp || card.SeatId != NearSeat || (card.Zone != ZoneType.Hand && card.Zone != ZoneType.Command) || IsOver || GetActions(card).Count > 0) return null;
            if (YourDecision == DecisionType.Priority) return FindPlayProblem(card.CardIds[0]);
            // What you are casting asks you something, and it lies in your hand until all of that is decided.
            return YourDecision == DecisionType.Choice && GetTopOfStack()?.CardIds.Contains(card.CardIds[0]) == true ? null : $"{card.Name} cannot be played at this moment.";
        }

        /// <summary>The same while you may play something.</summary>
        protected abstract string FindPlayProblem(int cardId);

        /// <summary>What selecting a player can do, which is choosing them as a target.</summary>
        public IReadOnlyList<TableAction> GetActions(int playerId) => GetActions().Where(a => a.PlayerId == playerId).ToList();

        /// <summary>The actions that are about this card. Those that read the same count once.</summary>
        protected static IReadOnlyList<TableAction> SelectFor(TableCard card, IEnumerable<TableAction> actions) =>
            actions.Where(a => a.CardId is int id && card.CardIds.Contains(id)).GroupBy(a => a.Text).Select(g => g.First()).ToList();

        /// <summary>
        /// Making mana with a card by hand, and what can be played when you make the mana for it yourself. That is hardly ever needed, because the game taps
        /// for whatever is played.
        /// </summary>
        public abstract IReadOnlyList<TableAction> GetManaActions(TableCard card);

        /// <summary>The abilities of one of your cards that you cannot use now, with the reason.</summary>
        public abstract IReadOnlyList<ActionDetails> GetClosedActions(TableCard card);

        /// <summary>What is on the card that asks you, but cannot be chosen now, with the reason.</summary>
        protected internal abstract IReadOnlyList<ActionDetails> GetClosedAnswers();

        public abstract ActionResult Submit(TableAction action);

        /// <summary>Stops the time for a response, if there is any.</summary>
        public abstract ActionResult Hold();
        public abstract ActionResult Concede();

        // ---------------------------------------------------------------- Attacks and blocks

        /// <summary>The attacks or blocks you are choosing, and null at all other times. Nothing happens until they are confirmed.</summary>
        protected internal CombatChoice Combat { get; protected set; }

        /// <summary>Your attacks or blocks while you are choosing them, and null at all other times.</summary>
        public CombatPicks Picks => Combat?.Picks;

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
        public IReadOnlyList<CombatOption> GetCombatOptions() => Combat?.GetOptions() ?? Array.Empty<CombatOption>();

        /// <summary>For example "attacks Bot 2", or null when nothing is picked for the card.</summary>
        public string DescribePick(TableCard card) => card.IsFaceUp ? Combat?.DescribePick(card.CardIds[0]) : null;

        /// <summary>Why your creature cannot attack or block now, or null when it can or when that is not the question.</summary>
        public string ExplainWhyNot(TableCard card) =>
            card.IsFaceUp && card.SeatId == NearSeat && card.Zone == ZoneType.Battlefield ? Combat?.ExplainWhyNot(card.CardIds[0]) : null;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.State;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>
    /// A game that runs on the host's computer. It shows what the host has told last, and passes on what you do. The game goes
    /// on when the host answers, so until then nothing else can be done.
    /// </summary>
    public sealed class RemoteTable : Table
    {
        private static readonly IReadOnlyList<TableAction> Nothing = Array.Empty<TableAction>();

        private readonly Action<byte[]> _send;
        private readonly HashSet<SoundType> _sounds = new HashSet<SoundType>();
        private readonly List<TableEvent> _events = new List<TableEvent>();
        private TableNews _news;
        private string _notice;
        private bool _isChanged;
        private bool _isWaitingForHost;

        /// <param name="news">The first look at the game.</param>
        /// <param name="send">Sends a message to the host.</param>
        internal RemoteTable(TableNews news, Action<byte[]> send)
        {
            _send = send;
            Receive(news);
        }

        internal void Receive(TableNews news)
        {
            // With the same number the question is still the same one, so what has been picked stays.
            var isSame = _news?.Revision == news.Revision && Combat != null && news.Combat != null;
            _news = news;
            if (!isSame) Combat = news.Combat;
            _sounds.UnionWith(news.Sounds);
            _events.AddRange(news.Events);
            _isWaitingForHost = false;
            _isChanged = true;
        }

        /// <summary>The host did not accept what you did.</summary>
        internal void ReceiveRefusal(string reason)
        {
            _isWaitingForHost = false;
            Tell(reason.Length == 0 ? _notice : reason);
        }

        internal void Tell(string notice)
        {
            _notice = notice;
            _isChanged = true;
        }

        /// <summary>False while the connection is lost. Then you can look, but not do anything.</summary>
        internal bool IsConnected
        {
            get => _isConnected;
            set
            {
                if (_isConnected == value) return;
                _isConnected = value;
                _isWaitingForHost = false;
                _isChanged = true;
            }
        }
        private bool _isConnected = true;

        /// <summary>What to show while the connection is lost.</summary>
        internal string LossText { get; set; } = "The connection is lost.";

        private bool CanAct => _isConnected && !_isWaitingForHost;

        // ---------------------------------------------------------------- What there is to see

        protected override TableView FindView() => _news.View;
        public override int NearSeat => _news.View.NearSeat;
        public override IReadOnlyList<string> Log => _news.Log;
        public override TurnPart? Part => _news.Part;
        public override bool IsOver => _news.IsOver;
        public override string Prompt => !_isConnected ? LossText : Combat != null && _news.Decision != DecisionType.None ? Combat.Prompt : _news.Prompt;
        public override string Explanation => _isConnected ? _news.Explanation : "";
        public override string Outcome => _isConnected ? _news.Outcome : "";
        public override string WaitingFor => _isConnected && _news.WaitingFor.Length > 0 ? _news.WaitingFor : null;
        public override TableCard GetTopOfStack() => _news.TopOfStack;
        public override IReadOnlyList<TableCard> GetCards(TableCard pile) => pile.CardIds.Where(_news.InPiles.ContainsKey).Select(id => _news.InPiles[id]).ToList();
        public override TableCard GetCard(TableAction action) => _news.AnswerCards.TryGetValue(action, out var card) ? card : null;
        public override TableStats GetStats() => _news.Stats;
        protected internal override IReadOnlyList<ShownCard> GetShownCards() => CanAct ? _news.ShownCards : (IReadOnlyList<ShownCard>)Array.Empty<ShownCard>();
        protected internal override IEnumerable<TableArrow> GameArrows => _news.Arrows;

        public override IReadOnlyList<SoundType> TakeSounds()
        {
            if (_sounds.Count == 0) return Array.Empty<SoundType>();
            var sounds = _sounds.OrderBy(s => s).ToList();
            _sounds.Clear();
            return sounds;
        }

        public override IReadOnlyList<TableEvent> TakeEvents()
        {
            if (_events.Count == 0) return Array.Empty<TableEvent>();
            var events = _events.ToList();
            _events.Clear();
            return events;
        }

        public override string TakeNotice()
        {
            var notice = _notice;
            _notice = null;
            return notice;
        }

        // ---------------------------------------------------------------- Time

        /// <summary>The host's clock decides. This one only shows it.</summary>
        public override bool Tick(float seconds)
        {
            if (_isConnected)
            {
                if (_news.ResponseLeft > 0) _news.ResponseLeft = Math.Max(0, _news.ResponseLeft - seconds);
                if (_news.TurnTimeLeft > 0 && IsWaitingForYou) _news.TurnTimeLeft = Math.Max(0, _news.TurnTimeLeft - seconds);
            }
            var isChanged = _isChanged;
            _isChanged = false;
            return isChanged;
        }

        public override bool IsWaitingForYou => _news.IsWaitingForYou && CanAct;
        public override bool IsResponding => _news.IsResponding;
        public override float? ResponseLeft => _news.ResponseLeft < 0 || !_isConnected ? (float?)null : Math.Min(1, _news.ResponseLeft / Math.Max(0.01f, _news.ResponseTime));
        public override float? TurnTimeLeft => _news.TurnTimeLeft < 0 ? (float?)null : _news.TurnTimeLeft;
        public override int TimeOutsLeft => _news.TimeOutsLeft;

        // ---------------------------------------------------------------- What you can do

        public override DecisionType YourDecision => _news.Decision;
        public override int? QuestionId => _news.QuestionId;

        public override TableButton MainButton
        {
            get
            {
                if (!CanAct) return null;
                if (Combat != null) return Combat.ConfirmText is string confirm ? new TableButton(confirm, ConfirmCombat) : null;
                return _news.MainButton.Length == 0 ? null : new TableButton(_news.MainButton, () => Act(GuestAct.MainButton));
            }
        }

        public override TableButton SecondButton
        {
            get
            {
                if (!CanAct) return null;
                if (Combat != null) return Combat.SecondButton;
                return _news.SecondButton.Length == 0 ? null : new TableButton(_news.SecondButton, () => Act(GuestAct.SecondButton));
            }
        }

        public override IReadOnlyList<TableAction> GetActions() => CanAct ? _news.Answers : Nothing;

        public override IReadOnlyList<TableAction> GetActions(TableCard card) =>
            CanAct && card.IsFaceUp ? SelectFor(card, _news.Decision == DecisionType.Priority ? _news.Plays : _news.Answers) : Nothing;

        public override IReadOnlyList<TableAction> GetManaActions(TableCard card) => CanAct ? SelectFor(card, _news.Mana) : Nothing;

        public override IReadOnlyList<ActionDetails> GetClosedActions(TableCard card) =>
            CanAct && card.IsFaceUp && _news.ClosedActions.TryGetValue(card.CardIds[0], out var closed) ? closed : Array.Empty<ActionDetails>();

        protected internal override IReadOnlyList<ActionDetails> GetClosedAnswers() => CanAct ? _news.ClosedAnswers : (IReadOnlyList<ActionDetails>)Array.Empty<ActionDetails>();

        protected override string FindPlayProblem(int cardId) => _news.PlayProblems.TryGetValue(cardId, out var reason) ? reason : null;

        public override ActionResult Submit(TableAction action)
        {
            if (FindOffer(action) is int number) return Act(GuestAct.Offer, writer => writer.Write(number));
            Tell("That is not possible any more. The game has gone on.");
            return default;
        }

        /// <summary>
        /// Every message brings new offers, also when only somebody else's connection has changed. A button from before it
        /// still means the same, as long as that is offered.
        /// </summary>
        private int? FindOffer(TableAction action)
        {
            if (_news.Offers.TryGetValue(action, out var number)) return number;
            if (action.QuestionId != _news.QuestionId) return null;
            foreach (var offer in _news.Offers.OrderBy(o => o.Value))
            {
                var other = offer.Key;
                if (other.Text == action.Text && other.CardId == action.CardId && other.PlayerId == action.PlayerId && other.IsAbility == action.IsAbility) return offer.Value;
            }
            return null;
        }

        public override ActionResult Hold()
        {
            if (!CanAct || _news.ResponseLeft < 0) return default;
            _news.ResponseLeft = -1;
            _news.IsWaitingForYou = true;
            if (_news.SecondButton == "Wait") _news.SecondButton = "";
            Send(GuestAct.Hold, null);
            return default;
        }

        public override ActionResult Concede() => Act(GuestAct.Concede);

        private ActionResult ConfirmCombat() => Act(GuestAct.Combat, writer => writer.WriteList(Picks.Pairs.ToList(), pick =>
        {
            writer.Write(pick.CreatureId);
            TableSender.WriteTarget(writer, pick.Target);
        }));

        private ActionResult Act(GuestAct act, Action<MessageWriter> write = null)
        {
            if (!CanAct) return default;
            _isWaitingForHost = true;
            Send(act, write);
            return default;
        }

        private void Send(GuestAct act, Action<MessageWriter> write)
        {
            var writer = new MessageWriter(GuestMessage.Act);
            writer.Write(_news.Revision);
            writer.Write((byte)act);
            write?.Invoke(writer);
            _send(writer.ToMessage());
        }
    }
}

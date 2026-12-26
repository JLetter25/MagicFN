using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>
    /// Describes a game to one guest: what they see, and what they can do. It only looks at what their own
    /// <see cref="TableGame"/> shows, so cards that are hidden from them, and the seed, never leave the host.
    /// </summary>
    /// <remarks>
    /// Players are numbered anew, so that the guest is player 0. Texts of cards and lines of the log are only sent once per
    /// connection, so every connection needs a new sender. <see cref="TableReceiver"/> is the other side.
    /// </remarks>
    internal sealed class TableSender
    {
        /// <summary>
        /// The way to the host and back takes time, and so do the moving cards before it. So a response gets a little more than
        /// the guest sees.
        /// </summary>
        public const float ResponseGrace = 1;

        private readonly TableGame _game;
        private readonly int _seat;
        private readonly Dictionary<(CardDefinition, int, string, string, string, string), int> _faces = new Dictionary<(CardDefinition, int, string, string, string, string), int>();
        private int _logLines;
        private (int, int)? _sent;
        private MessageWriter _writer;

        public TableSender(TableGame game, int seat)
        {
            _game = game;
            _seat = seat;
            // What happened before this connection has been missed.
            game.TakeSounds();
            game.TakeEvents();
        }

        /// <summary>What the guest was offered last, by number.</summary>
        public IReadOnlyList<TableAction> Offers { get; private set; } = Array.Empty<TableAction>();

        /// <returns>Null when nothing has changed since the last time.</returns>
        public byte[] Write()
        {
            var now = (_game.Revision, _game.TimeChanges);
            if (_sent == now) return null;
            _sent = now;
            _writer = new MessageWriter(HostMessage.Table);
            _writer.Write(_game.Revision);
            WriteView(_game.GetView());
            WriteSituation();
            WriteOffers();
            WriteCombat();
            WriteStats(_game.GetStats());
            return _writer.ToMessage();
        }

        private int Renumber(int playerId) => Renumber(playerId, _seat, _game.State.Players.Count);

        /// <summary>The numbers as the player in that seat sees them. The turn order stays the same.</summary>
        internal static int Renumber(int playerId, int seat, int players) => (playerId - seat + players) % players;

        // ---------------------------------------------------------------- What there is to see

        private void WriteView(TableView view)
        {
            var players = view.Seats.Count;
            _writer.Write(players);
            for (var i = 0; i < players; i++) WriteSeat(view.Seats[(_seat + i) % players]);
            _writer.WriteList(view.Stack, WriteCard);
            _writer.WriteList(view.StackItems, item =>
            {
                _writer.Write(Renumber(item.PlayerId));
                _writer.Write(item.IsSpell);
                _writer.Write(item.Text);
            });
            var inPiles = view.Seats.SelectMany(s => new[] { s.Graveyard, s.Exile }).Where(p => p != null).SelectMany(_game.GetCards).ToList();
            _writer.WriteList(inPiles, WriteCard);
            _writer.Write(Renumber(view.NearSeat));
        }

        private void WriteSeat(SeatView seat)
        {
            _writer.Write(seat.Name);
            _writer.Write(seat.Life);
            _writer.Write(seat.HasLost);
            _writer.Write(seat.IsActive);
            _writer.Write(seat.IsDeciding);
            _writer.Write(seat.Details);
            _writer.WriteList(seat.CommandZone, WriteCard);
            _writer.WriteList(seat.Hand, WriteCard);
            _writer.WriteList(seat.FrontRow, WriteCard);
            _writer.WriteList(seat.SideRow, WriteCard);
            _writer.WriteList(seat.BackRow, WriteCard);
            _writer.WriteList(seat.Mana, mana =>
            {
                _writer.Write((byte)mana.Type);
                _writer.Write(mana.Count);
                _writer.Write(mana.Limit);
                _writer.Write(mana.IsKept);
            });
            WriteOptionalCard(seat.Library);
            WriteOptionalCard(seat.Graveyard);
            WriteOptionalCard(seat.Exile);
        }

        private void WriteStats(TableStats stats)
        {
            foreach (var part in new[] { stats.Turn, stats.LastTurn, stats.Game })
            {
                for (var i = 0; i < part.Count; i++) _writer.WriteList(part[(_seat + i) % part.Count].Numbers, _writer.Write);
            }
        }

        private void WriteOptionalCard(TableCard card)
        {
            _writer.Write(card != null);
            if (card != null) WriteCard(card);
        }

        private void WriteCard(TableCard card)
        {
            _writer.Write((byte)Renumber(card.SeatId));
            _writer.Write((byte)card.Zone);
            _writer.Write(card.Count);
            _writer.WriteList(card.CardIds, _writer.Write);
            if (!card.IsFaceUp) return;
            _writer.Write((byte)Renumber(card.OwnerId));
            _writer.Write(card.IsTurned);
            WriteFace(card);
            _writer.Write(card.Stats);
            _writer.WriteList(card.Notes, _writer.Write);
            _writer.WriteList(card.Reasons, _writer.Write);
            _writer.Write((byte)(card.StatsTrend + 1));
            _writer.WriteList(card.Marks, mark =>
            {
                _writer.Write((byte)AbilitySymbols.IndexOf(mark.Symbol));
                _writer.Write(mark.IsGiven);
            });
            _writer.Write(card.IsTucked);
            _writer.WriteList(card.Colors, c => _writer.Write((byte)c));
            _writer.Write(card.IsTapped);
            _writer.Write(card.IsCommander);
        }

        private void WriteFace(TableCard card)
        {
            var face = (card.Definition, card.ImageIndex, card.Name, card.TypeLine, card.Text, card.ManaCost);
            var isKnown = _faces.TryGetValue(face, out var number);
            if (!isKnown) _faces[face] = number = _faces.Count;
            _writer.Write(number);
            if (isKnown) return;
            _writer.Write(card.Name);
            _writer.Write(card.TypeLine);
            _writer.Write(card.Text);
            _writer.Write(card.ManaCost);
            _writer.Write(card.Definition.Id);
            _writer.Write(card.Definition.GetImageUris(card.ImageIndex)?.BestFullCard ?? "");
            _writer.Write((byte)card.ImageIndex);
        }

        private void WriteSituation()
        {
            _writer.WriteOptional((int?)_game.Part);
            _writer.Write(_game.IsOver);
            _writer.Write(_game.Prompt);
            _writer.Write(_game.Explanation);
            _writer.Write(_game.Outcome);
            _writer.Write(_game.WaitingFor ?? "");
            WriteOptionalCard(_game.GetTopOfStack());
            _writer.WriteList(_game.GameArrows.ToList(), arrow =>
            {
                _writer.Write((byte)arrow.Kind);
                _writer.Write(arrow.FromCardId);
                _writer.WriteOptional(arrow.ToCardId);
                _writer.WriteOptional(arrow.ToPlayerId is int player ? Renumber(player) : (int?)null);
            });
            _writer.WriteList(_game.TakeSounds(), s => _writer.Write((byte)s));
            _writer.WriteList(_game.TakeEvents(), WriteEvent);
            _writer.WriteList(_game.Log.Skip(_logLines).ToList(), _writer.Write);
            _logLines = _game.Log.Count;

            _writer.Write(_game.IsWaitingForYou);
            _writer.Write(_game.IsResponding);
            var time = _game.ResponseSeconds - ResponseGrace;
            _writer.Write(_game.ResponseLeft is float left ? Math.Max(0, left * _game.ResponseSeconds - ResponseGrace) : -1);
            _writer.Write(time);
            _writer.Write(_game.TurnTimeLeft ?? -1);
            _writer.Write(_game.TimeOutsLeft);
        }

        private void WriteEvent(TableEvent happened)
        {
            _writer.Write((byte)happened.Kind);
            _writer.Write((byte)Renumber(happened.PlayerId));
            WriteOptionalCard(happened.Card);
            WriteOptionalCard(happened.TargetCard);
            _writer.WriteOptional(happened.TargetPlayerId is int player ? Renumber(player) : (int?)null);
            _writer.Write((byte)happened.FromZone);
            _writer.Write((byte)happened.ToZone);
            _writer.Write(happened.Amount);
            _writer.Write(happened.Text);
            _writer.Write(happened.IsCombat);
            _writer.Write(happened.IsRoutine);
            var chance = happened.Chance;
            _writer.Write(chance != null);
            if (chance == null) return;
            _writer.Write(chance.Sides);
            _writer.WriteList(chance.Pieces, piece =>
            {
                _writer.Write(piece.Number);
                _writer.Write(piece.IsIgnored);
            });
            _writer.WriteList(chance.Results, _writer.Write);
            _writer.WriteOptional(ToNumber(chance.CalledHeads));
            _writer.WriteOptional(ToNumber(chance.HasWon));
            _writer.Write(chance.IsChange);
        }

        private static int? ToNumber(bool? value) => value == null ? (int?)null : value.Value ? 1 : 0;

        // ---------------------------------------------------------------- What the guest can do

        private void WriteOffers()
        {
            _writer.WriteOptional((int?)_game.YourDecision);
            _writer.WriteOptional(_game.QuestionId);
            // The texts of these depend on what is picked, so the guest's own computer works them out.
            _writer.Write(_game.Combat == null ? _game.MainButton?.Text ?? "" : "");
            _writer.Write(_game.Combat == null ? _game.SecondButton?.Text ?? "" : "");
            var answers = _game.GetActions();
            var plays = _game.GetAllPlays();
            var mana = _game.GetAllManaActions();
            _writer.Write(answers.Count);
            _writer.Write(plays.Count);
            Offers = answers.Concat(plays).Concat(mana).ToList();
            _writer.WriteList(Offers, offer =>
            {
                _writer.Write(offer.Text);
                _writer.WriteOptional(offer.CardId);
                _writer.WriteOptional(offer.PlayerId is int player ? Renumber(player) : (int?)null);
                _writer.Write(offer.IsQuiet);
                _writer.Write(offer.IsAbility);
                _writer.Write(offer.Details != null);
                if (offer.Details != null) WriteDetails(offer.Details);
            });
            // Only questions can be about cards that are not on the table, such as those in the guest's library.
            foreach (var answer in answers) WriteOptionalCard(_game.GetCard(answer));
            _writer.WriteList(_game.GetShownCards(), shown =>
            {
                WriteCard(shown.Card);
                _writer.Write(shown.Note);
                _writer.Write(shown.IsAsked);
            });
            _writer.WriteList(_game.GetPlayProblems(), WriteReason);
            _writer.WriteList(_game.GetClosedAnswers(), WriteDetails);
            _writer.WriteList(_game.GetAllClosedActions(), card =>
            {
                _writer.Write(card.CardId);
                _writer.WriteList(card.Closed, WriteDetails);
            });
        }

        private void WriteDetails(ActionDetails details)
        {
            foreach (var text in new[] { details.Name, details.Cost, details.Text, details.Meaning, details.Now, details.Problem }) _writer.Write(text);
            _writer.WriteList(details.Targets, target =>
            {
                _writer.WriteOptional(target.CardId);
                _writer.WriteOptional(target.PlayerId is int player ? Renumber(player) : (int?)null);
            });
        }

        private void WriteCombat()
        {
            var combat = _game.Combat;
            _writer.Write(combat != null);
            if (combat == null) return;
            var picks = combat.Picks;
            _writer.Write(picks.IsAttack);
            _writer.WriteList(picks.Creatures.SelectMany(c => picks.GetPossibleTargets(c), (creature, target) => (creature, target)).ToList(), WritePair);
            _writer.WriteList(picks.Start, WritePair);
            _writer.WriteList(picks.Creatures.Where(c => picks.GetMost(c) > 1).ToList(), creature =>
            {
                _writer.Write(creature);
                _writer.Write(picks.GetMost(creature));
            });
            _writer.WriteList(combat.Facts, fact =>
            {
                WriteTarget(fact.Target);
                _writer.Write(fact.Name);
                _writer.Write(fact.Note);
                _writer.Write(fact.Damage);
                _writer.Write(fact.IsYoursToBlock);
                _writer.Write(fact.IsAttackingYou);
            });
            var you = _game.GetView().Seats[_game.NearSeat];
            var idle = you.Battlefield.Select(c => (Id: c.CardIds[0], Reason: combat.ExplainWhyNot(c.CardIds[0]))).Where(c => c.Reason != null).ToList();
            _writer.WriteList(idle, WriteReason);
        }

        private void WriteReason((int CardId, string Reason) problem)
        {
            _writer.Write(problem.CardId);
            _writer.Write(problem.Reason);
        }

        private void WritePair((int CreatureId, GameTarget Target) pair)
        {
            _writer.Write(pair.CreatureId);
            WriteTarget(pair.Target);
        }

        private void WriteTarget(GameTarget target) => WriteTarget(_writer, target.PlayerId is int player ? GameTarget.Player(Renumber(player)) : target);

        internal static void WriteTarget(MessageWriter writer, GameTarget target)
        {
            writer.Write(target.PlayerId != null);
            writer.Write(target.PlayerId ?? target.CardId ?? 0);
        }

        internal static GameTarget ReadTarget(MessageReader reader) => reader.ReadBoolean() ? GameTarget.Player(reader.ReadInt32()) : GameTarget.Card(reader.ReadInt32());
    }
}

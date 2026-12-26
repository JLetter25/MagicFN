using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // "Restart the game" (728).
    public sealed partial class GameEngine
    {
        // The restart that an effect has ordered. It ends the game that is running, so whatever that effect still says is left out.
        private (int PlayerId, IReadOnlyList<int> CardIds)? _restart;

        void IGameEffects.RestartGame(int playerId, IReadOnlyList<int> staysInExile) => _restart = (playerId, staysInExile);

        /// <summary>
        /// Ends this game without a winner and begins a new one with the same cards. Every card becomes a new object, so that
        /// nothing from the old game is left on it.
        /// </summary>
        private void Restart()
        {
            var (playerId, stays) = _restart.Value;
            StopEverything();
            var cards = new List<(CardInstance Old, bool IsCommander, bool IsCompanion, bool Stays)>();
            var all = State.Cards.Where(c => !c.HasLeftGame).ToList();
            var companions = all.Where(c => c.IsCompanion && c.Zone == ZoneType.Command).ToList();
            var left = all.Where(c => c.Zone == ZoneType.Exile && stays.Contains(c.InstanceId)).ToList();
            // First of all, cards that were merged become cards of their own again.
            foreach (var card in all) card.ResetForZoneChange();
            foreach (var card in all)
            {
                if (!card.IsToken && !card.IsEmblem) cards.Add((card, card.IsCommander, companions.Contains(card), left.Contains(card)));
                card.HasLeftGame = true;
            }

            State.Restart();
            Raise(new GameRestarted(playerId), $"The game restarts, and {State.GetPlayer(playerId).Name} goes first.");
            State.StartingPlayerId = playerId;
            var kept = new List<int>();
            foreach (var (old, isCommander, isCompanion, isLeft) in cards)
            {
                var card = CreateCard(old.OwnerId, old.Definition, isLeft ? ZoneType.Exile : isCommander || isCompanion ? ZoneType.Command : ZoneType.Library, isCommander);
                card.IsCompanion = isCompanion;
                if (isLeft) kept.Add(card.InstanceId);
            }
            if (kept.Count > 0) State.KeptByRestart = (playerId, kept);
            DealOpeningHands();
        }

        /// <summary>Forgets what was going on, such as a spell that is being cast or an ability that resolves.</summary>
        private void StopEverything()
        {
            StopProcess();
            (_restart, _entersAttacking, _tapping, _lostTogether, _payment) = (null, null, null, null, null);
            _convoked.Clear();
            IGameEffects effects = this;
            (effects.AsItEnters, effects.CountersForEntering, effects.EntersTapped, effects.IsEnteringWithoutAbilities, effects.EntersEnchanting, effects.EntersAttachedTo) = (null, null, null, false, null, null);
        }

        /// <summary>The effect that restarted the game goes on just before the first turn (728.4).</summary>
        private IEnumerable<ChoiceRequest> ReturnKeptCards(int playerId, IReadOnlyList<int> cardIds)
        {
            var entered = new List<CardInstance>();
            foreach (var card in cardIds.Select(State.GetCard).Where(c => !c.HasLeftGame && c.Zone == ZoneType.Exile))
            {
                foreach (var request in EnterBattlefield(card, playerId, false, 0, text: $"{card.Name} enters under the control of {State.GetPlayer(playerId).Name}.", entered: entered)) yield return request;
            }
            foreach (var card in entered) AnnounceEntering(card, entered);
        }
    }
}

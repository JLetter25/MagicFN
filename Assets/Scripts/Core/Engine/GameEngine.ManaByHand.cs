using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Making mana by hand in the middle of a payment (601.2g, 605.3a).
    public sealed partial class GameEngine
    {
        /// <summary>
        /// Lets a player make mana for a spell or an ability themselves, once it is certain what that costs (601.2f, 601.2g, 602.2b). Only then do they choose
        /// what helps to pay for it, such as creatures for convoke (601.2h).
        /// </summary>
        /// <param name="payment">The spell or ability with all other choices. What the player has not made afterwards can be tapped for as usual.</param>
        /// <param name="outcome">Not successful when the player takes it back.</param>
        private IEnumerable<ChoiceRequest> PayByHand(Announcement payment, Outcome outcome)
        {
            payment.FixCost();
            var price = payment.DescribePrice();
            foreach (var request in AskToPay(() => payment, $"{payment.Face?.Name ?? payment.Card.Name}: pay {price}?", "Pay " + price, CreateCancel(), outcome)) yield return request;
            payment.IsByHand = false;
            if (outcome.IsSuccess)
            {
                foreach (var request in ChooseHelp(payment, true)) yield return request;
                outcome.IsSuccess = !payment.IsCancelled && (payment.ChosenHelpers == null || payment.CanPayNow);
            }
            // Something has happened all the same, so the others get a chance to respond again.
            if (!outcome.IsSuccess && outcome.HasMadeMana && State.Resolving == null) KeepPriority(payment.Player);
        }

        /// <summary>
        /// Asks a player whether they pay. Before that they can use mana abilities themselves, as often as they want, or leave the tapping to the game.
        /// Nobody is asked who could not pay anyway, and who casts, attacks or blocks is not asked any more once there is enough in the pool.
        /// </summary>
        /// <param name="find">Gives what there is to pay. It is asked again after each ability, because that can change what a player may pay with.</param>
        /// <param name="question">What there is to decide.</param>
        /// <param name="pay">The answer of who pays now.</param>
        /// <param name="refusal">The answer of who does not pay. Whoever wanted to cast, attack or block takes that back with it.</param>
        /// <param name="outcome">Successful when the player pays. The mana that they have made stays in their pool in any case.</param>
        private IEnumerable<ChoiceRequest> AskToPay(Func<Announcement> find, string question, string pay, ChoiceOption refusal, Outcome outcome)
        {
            while (find() is Announcement payment && !payment.Player.HasLost)
            {
                var canPay = payment.CanBePaid(tapsForMana: true);
                var isEnough = canPay && payment.CanBePaid(tapsForMana: false);
                if (isEnough && refusal.IsCancel)
                {
                    outcome.IsSuccess = true;
                    yield break;
                }
                // Nobody needs more when there is enough in the pool.
                var abilities = isEnough ? Array.Empty<GameAction>() : ManaByHand.Find(State, payment.Player, payment);
                if (!canPay && (abilities.Count == 0 || !payment.CanBePaid(tapsForMana: true, isByHand: true)))
                {
                    // Whoever has given something up for it is told that it is not enough.
                    if (!refusal.IsCancel || !outcome.HasMadeMana) yield break;
                    (question, abilities) = (question + " You cannot make enough mana for it any more.", Array.Empty<GameAction>());
                }

                var options = new List<ChoiceOption>();
                if (canPay) options.Add(new ChoiceOption(pay, value: -1));
                options.AddRange(abilities.Select((a, i) => new ChoiceOption(a.Describe(State), ManaByHand.GetCardId(a), i + 1)));
                options.Add(refusal);
                var ask = new ChoiceRequest(ChoiceType.Payment, payment.Player.PlayerId, question, options, payment.Card.InstanceId);
                yield return ask;
                outcome.IsSuccess = ask.Value < 0;
                if (ask.Value <= 0) yield break;
                outcome.HasMadeMana = true;
                foreach (var request in UseByHand(abilities[ask.Value - 1], payment)) yield return request;
                if (State.IsMoveOpen) yield return null;
            }
        }

        /// <summary>Uses a mana ability in the middle of a payment. What was picked for the cost is left alone.</summary>
        private IEnumerable<ChoiceRequest> UseByHand(GameAction action, Announcement payment)
        {
            var before = State.Paying;
            State.Paying = payment;
            try
            {
                var card = State.GetCard(ManaByHand.GetCardId(action));
                var use = action is TapForMana tap ? UseManaAbility(payment.Player, card, card.Effective.ManaOptions[tap.OptionIndex], payment.Begun) : Activate(payment.Player, (ActivateAbility)action);
                foreach (var request in use) yield return request;
            }
            finally
            {
                State.Paying = before;
            }
        }
    }
}

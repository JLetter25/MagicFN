using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Assist: another player helps to pay for a spell (702.132).
    public sealed partial class GameEngine
    {
        /// <summary>
        /// Once everything else about a spell with assist is announced, and before any mana is made for it, its player may choose another one. That player may pay for any
        /// amount of the generic mana (702.132a). Both of them tap for it only after that, so taking the spell back costs nobody anything.
        /// </summary>
        /// <param name="spell">Gets what the other player pays. It is cancelled when it cannot be paid without more help, or when the player takes it back.</param>
        /// <param name="canCancel">Whether the player may take it back.</param>
        private IEnumerable<ChoiceRequest> AskForAssistance(Announcement spell, bool canCancel)
        {
            var (player, name, generic) = (spell.Player, spell.Face.Name, spell.GenericMana);
            var needed = spell.FindLeastAssistance();
            var least = Math.Max(1, needed ?? 0);
            var able = spell.Assistants.Where(p => !p.HasLost).Select(p => (Player: p, Most: spell.FindMostAssistance(p, generic, isOpen: true))).Where(p => p.Most >= least).ToList();
            spell.AssistedMana = 0;
            spell.IsCancelled = needed == null || (needed > 0 && able.Count == 0);
            if (spell.IsCancelled || able.Count == 0) yield break;

            var options = able.Select(p => new ChoiceOption($"{p.Player.Name} (up to {{{p.Most}}})", value: p.Player.PlayerId)).ToList();
            if (needed == 0) options.Add(new ChoiceOption("Nobody", value: -1));
            if (canCancel) options.Add(CreateCancel());
            var who = new ChoiceRequest(ChoiceType.Assistant, player.PlayerId, $"{name}: whom do you ask to help pay for it?" + (needed > 0 ? $" You need at least {{{needed}}} from them." : ""), options, spell.Card.InstanceId);
            yield return who;
            spell.IsCancelled = who.Answer.IsCancel;
            if (spell.IsCancelled || who.Value < 0) yield break;

            var assistant = State.GetPlayer(who.Value);
            var most = Math.Max(least, spell.FindMostAssistance(assistant, generic, isOpen: false));
            var amounts = Enumerable.Range(least, most - least + 1).Reverse().Select(n => new ChoiceOption($"Pay {{{n}}}", value: n)).Append(new ChoiceOption("Pay nothing"));
            var ask = new ChoiceRequest(ChoiceType.Assistance, assistant.PlayerId, $"{player.Name} casts {name}{DescribeTargets(spell.Targets)} and asks you to help pay for it." +
                (least > 1 ? $" It takes at least {{{least}}} from you." : ""), amounts, spell.Card.InstanceId).Showing(new[] { spell.Card });
            yield return ask;
            var help = ask.Value == 0 ? null : spell.ForAssistance(assistant, ask.Value);
            var paid = new Outcome { IsSuccess = help != null };
            if (help?.CanBePaid(tapsForMana: true) == false)
            {
                // It takes something that the game never uses by itself, such as an altar.
                paid.IsSuccess = false;
                foreach (var request in AskToPay(() => help, $"{name}: pay {{{ask.Value}}}?", $"Pay {{{ask.Value}}}", new ChoiceOption("Don't pay"), paid)) yield return request;
            }
            if (paid.IsSuccess)
            {
                (spell.Assistance, spell.AssistedMana) = (help, ask.Value);
                yield break;
            }

            WriteLog($"{assistant.Name} does not help to pay for {name}.");
            spell.IsCancelled = needed > 0;
            if (!spell.IsCancelled && canCancel)
            {
                // Whoever has hoped for help may not want to pay for all of it.
                var price = spell.DescribePrice();
                var alone = new ChoiceRequest(ChoiceType.YesOrNo, player.PlayerId, $"{name}: {assistant.Name} pays nothing. Do you pay {price} yourself?", new[] { new ChoiceOption("Pay " + price), CreateCancel() }, spell.Card.InstanceId);
                yield return alone;
                spell.IsCancelled = alone.Answer.IsCancel;
            }
            // Something has happened all the same, so the others get a chance to respond again.
            if (spell.IsCancelled && paid.HasMadeMana && State.Resolving == null) KeepPriority(player);
        }
    }
}

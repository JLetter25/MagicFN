using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Assist: another player pays for some of the generic mana of a spell (702.132).
    internal sealed partial class Announcement
    {
        /// <summary>The players who may be asked to help pay for the spell. Nobody when it does not have assist.</summary>
        public IReadOnlyList<PlayerState> Assistants { get; private set; } = Array.Empty<PlayerState>();

        /// <summary>
        /// The generic mana that another player pays. Null until that is decided. As long as somebody may be asked, everything counts as possible that one of them
        /// could pay for.
        /// </summary>
        public int? AssistedMana { get; set; }

        /// <summary>What the other player pays, or null when nobody helps.</summary>
        public Announcement Assistance { get; set; }

        private bool CanBeAssisted => AssistedMana == null && Assistants.Count > 0;

        /// <summary>For the payment of another player: the spell that they help to pay for. It decides what mana may be spent on it.</summary>
        private Announcement _assisted;

        /// <summary>Leaves out what only the player themselves can know, such as a Simian Spirit Guide in their hand.</summary>
        private bool _usesOnlyOpenCards;

        private int? _mostAssistance;

        /// <summary>Lets the player ask others for help if the spell has assist.</summary>
        internal void MayAsk(IReadOnlyList<int> playerIds)
        {
            if (playerIds.Count == 0 || !HasKeyword(Keyword.Assist)) return;
            Assistants = State.TurnOrderFrom(Player.PlayerId).Where(p => p != Player && playerIds.Contains(p.PlayerId)).ToList();
        }

        /// <summary>What another player pays for: this much of the generic mana.</summary>
        internal Announcement ForAssistance(PlayerState assistant, int generic) => new Announcement(State, assistant, Card, null)
        {
            Mana = ManaCost.Parse("{" + generic + "}"),
            IsOnlyPayment = true,
            TapsForMana = true,
            _assisted = this
        };

        /// <summary>
        /// The most that a player can pay for. The colored mana has to come from who casts the spell, even if they may spend mana as though it were mana of any color.
        /// </summary>
        /// <param name="assistant">Another player.</param>
        /// <param name="generic">The generic mana that there is to pay.</param>
        /// <param name="isOpen">Whether only what everybody can see counts.</param>
        internal int FindMostAssistance(PlayerState assistant, int generic, bool isOpen) => State.Ask(() =>
        {
            var most = Math.Min(generic, ManaPlanner.CountAvailable(State, assistant, isByHand: true));
            for (; most > 0; most--)
            {
                var help = ForAssistance(assistant, most);
                help._usesOnlyOpenCards = isOpen;
                if (help.CanBePaid(tapsForMana: true, isByHand: true)) break;
            }
            return most;
        });

        /// <summary>The least that another player has to pay so that this player can pay for the rest, or null when nobody can help enough.</summary>
        internal int? FindLeastAssistance()
        {
            var terms = Terms;
            var most = Math.Min(CountGeneric(terms), MostAssistance);
            return State.Ask(() => Enumerable.Range(0, most + 1).Where(n => CanPayAlone(terms.WithLess(n))).Select(n => (int?)n).FirstOrDefault());
        }

        /// <summary>Whether the player cannot pay for this X without help.</summary>
        internal bool NeedsAssistance(int x) => CanBeAssisted && !Enumerable.Range(0, Mana.PhyrexianCount + 1).Any(n => CanPayAlone(GetTerms(x, n)));

        /// <summary>The most that any of them could pay for, whatever the spell costs. It is worked out once, because nothing changes about it while a spell is announced.</summary>
        private int MostAssistance => _mostAssistance ??= Assistants.Select(p => FindMostAssistance(p, int.MaxValue, true)).DefaultIfEmpty(0).Max();

        private int CountGeneric(PaymentTerms terms) => Math.Max(0, Mana.FindGeneric(terms.X) + terms.ExtraGeneric);

        private bool CanPayAssisted(PaymentTerms terms) => CanBeAssisted && Math.Min(CountGeneric(terms), MostAssistance) is var help && help > 0 && CanPayAlone(terms.WithLess(help));
    }
}

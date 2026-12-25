using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>What the words on cards mean, in a sentence each, for people who do not know them by heart.</summary>
    /// <remarks>These are short on purpose. The rules engine decides what really happens.</remarks>
    public static class WordHelp
    {
        private static readonly (string Word, string Meaning)[] Words =
        {
            ("Flying", "Only creatures with flying or reach can block it."),
            ("Reach", "Can block creatures with flying."),
            ("Menace", "It takes at least two creatures to block it."),
            ("First strike", "Deals its combat damage before creatures without it."),
            ("Double strike", "Deals combat damage twice, first and at the usual time."),
            ("Deathtouch", "Any damage it deals to a creature destroys that creature."),
            ("Trample", "Damage beyond what kills the blockers goes on to the player."),
            ("Lifelink", "You gain as much life as the damage it deals."),
            ("Vigilance", "Attacking does not tap it, so it can still block."),
            ("Haste", "Can attack right away, and use abilities for which it taps."),
            ("Defender", "Cannot attack."),
            ("Hexproof", "Opponents cannot target it."),
            ("Shroud", "Nobody can target it."),
            ("Indestructible", "Damage and \"destroy\" do not remove it."),
            ("Flash", "Can be cast at any time, also in somebody else's turn."),
            ("Ward", "An opponent who targets it has to pay the ward cost, or the spell or ability is countered."),
            ("Protection", "What it is protected from cannot damage, enchant, equip, block or target it."),
            ("Prowess", "Gets +1/+1 for the turn whenever you cast a spell that is not a creature."),
            ("Infect", "Deals damage as -1/-1 counters to creatures and as poison counters to players."),
            ("Toxic", "Its combat damage to a player also gives that many poison counters."),
            ("Poison", "A player with ten poison counters loses."),
            ("Skulk", "Creatures with greater power cannot block it."),
            ("Fear", "Only artifact creatures and black creatures can block it."),
            ("Changeling", "Is every creature type at once."),
            ("Cycling", "Pay the cost and discard it to draw a card."),
            ("Equip", "Pay the cost to attach it to a creature of yours, in your main phase."),
            ("Crew", "Tap creatures with that much power together, and it is a creature this turn."),
            ("Kicker", "Pay this as well for a stronger spell."),
            ("Flashback", "Can be cast once from your graveyard for this cost."),
            ("Evoke", "Can be cast for this cost, but is then sacrificed as it enters."),
            ("Convoke", "Your creatures can be tapped to help pay for it."),
            ("Delve", "Cards in your graveyard can be exiled to help pay for it."),
            ("Overload", "For this cost it affects everything it could target."),
            ("Cascade", "Casting it also casts a cheaper card from your library for free."),
            ("Storm", "Copies itself for each spell cast before it this turn."),
            ("Scry", "Look at that many cards from the top of your library. Each may go to the bottom."),
            ("Exhaust", "This ability can be used only once, as long as the card stays on the battlefield."),
            ("Surveil", "Look at that many cards from the top of your library. Each may go to your graveyard."),
            ("Mill", "Put that many cards from the top of the library into the graveyard."),
            ("Fight", "Both creatures deal damage equal to their power to each other."),
            ("Goad", "It has to attack, and somebody other than you if possible."),
            ("Proliferate", "Give another counter of a kind it already has to any players and permanents you choose."),
            ("Monarch", "Draws a card at the end of each of their turns. Whoever deals them combat damage with a creature takes over."),
            ("Landfall", "Happens whenever a land enters under your control."),
            ("Magecraft", "Happens whenever you cast or copy an instant or sorcery."),
            ("Treasure", "A token that you can tap and sacrifice for one mana of any color."),
            ("Regenerate", "The next time it would be destroyed this turn, it stays and is tapped instead."),
            ("Counter target", "The spell is stopped and does nothing."),
            ("Exile", "Put it aside, out of the game unless something brings it back.")
        };

        private static readonly (Regex Pattern, string Word, string Meaning)[] Patterns = Words
            .Select(w => (new Regex($@"\b{Regex.Escape(w.Word)}(s|d|ed|es|ing)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), w.Word, w.Meaning)).ToArray();

        // Many cards already explain their words in brackets.
        private static readonly Regex Reminder = new Regex(@"\([^)]*\)", RegexOptions.CultureInvariant);

        /// <summary>One line for each word on the card that may need one, in the order of the text.</summary>
        /// <param name="card">Nothing is said about a face-down card.</param>
        /// <param name="most">The most lines there is room for.</param>
        public static IReadOnlyList<string> Explain(TableCard card, int most)
        {
            if (card == null || !card.IsFaceUp) return Array.Empty<string>();
            var lines = new List<string>();
            if (card.Zone == ZoneType.Battlefield && card.Notes.Contains("summoning sick")) lines.Add("Summoning sick: came this turn, so it cannot attack yet, or use abilities for which it taps. It can block.");
            // A name is not a word to explain, as in Storm-Kiln Artist. Legendary cards also call themselves by the first part.
            var text = Reminder.Replace(card.Text, "").Replace(card.Name, "").Replace(card.Name.Split(',')[0], "");
            lines.AddRange(ExplainWords(text, most));
            return lines.Take(most).ToList();
        }

        /// <summary>The same for any text.</summary>
        internal static IEnumerable<string> ExplainWords(string text, int most) =>
            Patterns.Select(p => (Match: p.Pattern.Match(text), p.Word, p.Meaning)).Where(p => p.Match.Success)
                .OrderBy(p => p.Match.Index).Select(p => $"{p.Word}: {p.Meaning}").Take(most);
    }
}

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
            ("Trample over planeswalkers", "When it attacks a planeswalker, damage beyond its loyalty can go on to the player."),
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
            ("Soulbond", "It can form a pair with another creature of yours when either of them enters. Both get the bonus until one leaves."),
            ("Strive", "It costs more for every target after the first."),
            ("To solve", "At the end of your turn, the Case is solved if this is true. Then its last ability works."),
            ("Empower", "Puts loyalty counters on your Jace token. If you have none, you get one first."),
            ("Convoke", "Your creatures can be tapped to help pay for it."),
            ("Delve", "Cards in your graveyard can be exiled to help pay for it."),
            ("Overload", "For this cost it affects everything it could target."),
            ("Cascade", "Casting it also casts a cheaper card from your library for free."),
            ("Storm", "Copies itself for each spell cast before it this turn."),
            ("Gravestorm", "Copies itself for each permanent that went to a graveyard this turn."),
            ("Scry", "Look at that many cards from the top of your library. Each may go to the bottom."),
            ("Exhaust", "This ability can be used only once, as long as the card stays on the battlefield."),
            ("Surveil", "Look at that many cards from the top of your library. Each may go to your graveyard."),
            ("Incubate", "Create an Incubator token with that many +1/+1 counters. Pay {2} to turn it into a creature."),
            ("Endure", "Put that many +1/+1 counters on it, or create a white Spirit creature of that size."),
            ("Recruit", "Draw a card, then discard a card. If you discarded a nonland card, create a 1/1 white Human Soldier."),
            ("Mill", "Put that many cards from the top of the library into the graveyard."),
            ("Fight", "Both creatures deal damage equal to their power to each other."),
            ("Clash", "Both players show the top card of their library and may put it on the bottom. You win if yours has the greater mana value."),
            ("Forage", "Exile three cards from your graveyard, or sacrifice a Food."),
            ("Learn", "You may discard a card to draw a card."),
            ("Bloodthirst", "Enters with that many +1/+1 counters if an opponent was dealt damage this turn."),
            ("Role", "An Aura token that changes the creature it is on. A creature keeps only the newest Role of each player."),
            ("Party", "Up to one Cleric, one Rogue, one Warrior and one Wizard that you control."),
            ("Awaken", "For this other cost, one of your lands also becomes a 0/0 Elemental with that many +1/+1 counters."),
            ("Enlist", "When it attacks, you may tap another creature of yours that does not attack, to add that creature's power to its own this turn."),
            ("Undaunted", "Costs {1} less for each opponent."),
            ("Behold", "Choose such a card that you control, or show one from your hand."),
            ("Bolster", "The weakest of your creatures, by toughness, gets that many +1/+1 counters."),
            ("Time travel", "You may add or remove a time counter on each of your cards that has one."),
            ("Paradigm", "The spell is exiled. In each of your first main phases you may cast a copy of it for free."),
            ("Goad", "It has to attack, and somebody other than you if possible."),
            ("Proliferate", "Give another counter of a kind it already has to any players and permanents you choose."),
            ("Monarch", "Draws a card at the end of each of their turns. Whoever deals them combat damage with a creature takes over."),
            ("Initiative", "Takes its player one room further through the dungeon Undercity, at once and in each of their upkeeps. Whoever deals them combat damage with a creature takes over."),
            ("Venture", "Choose a dungeon and enter its first room, or go on to the next room. Each room does something."),
            ("Dungeon", "A map of rooms that you go through one by one. Each does something, and the last one completes the dungeon."),
            ("Bestow", "You may cast it for this cost as an Aura that enchants a creature. It becomes a creature itself when that creature is gone."),
            ("Suspect", "The creature has menace and can't block, until it leaves the battlefield."),
            ("Villainous choice", "Whoever faces it chooses which of the two things happens."),
            ("Craft", "Pay this cost and exile it together with the other things it names, from the table or your graveyard. It comes back with its other side up."),
            ("Meld", "Two cards that belong together become one large permanent when you control both. If it leaves, it is two cards again."),
            ("Gift", "You may promise an opponent this gift when you cast it. Then it does more for you."),
            ("Champion", "Exile another such permanent of yours, or sacrifice this. The exiled card comes back when this leaves the battlefield."),
            ("Forecast", "In your upkeep you may pay this and show the card from your hand, once each turn. You keep the card."),
            ("Mutate", "You may cast it for this cost onto a creature of yours that is not a Human. Both become one creature: the one on top gives the name and size, and the abilities of both count."),
            ("Prototype", "You may cast it for this cost instead. Then it has the size and color of this line, and all its abilities."),
            ("Cleave", "You may cast it for this cost. Then the words in square brackets do not count."),
            ("Backup", "When it enters, a creature gets this many +1/+1 counters. Another creature also gets the abilities below until the end of the turn."),
            ("Landfall", "Happens whenever a land enters under your control."),
            ("Eminence", "Already works while this commander is in the command zone, before it was ever cast."),
            ("Magecraft", "Happens whenever you cast or copy an instant or sorcery."),
            ("Daybound", "Turns over as soon as it is night: after a turn in which its player cast nothing. It is day again after a turn with two spells."),
            ("Nightbound", "Turns back as soon as it is day: after a turn in which its player cast two or more spells."),
            ("Prepared", "You may cast a copy of the spell on it. After that it is no longer prepared."),
            ("Unlock", "Pay the cost of the other door in your main phase, and that half of the Room works as well."),
            ("Saddle", "Tap other creatures with that much power together, and it is saddled this turn."),
            ("Harness", "From then on its ability after the sign ∞ works. It stays harnessed until it leaves the battlefield."),
            ("Splice", "While you cast a spell of that kind, you can show this card from your hand and pay its splice cost. The spell then does what this card says too, and this card stays in your hand."),
            ("Monstrosity", "Works only once. It gets that many +1/+1 counters and is monstrous from then on."),
            ("Exploit", "As it enters, you may sacrifice a creature."),
            ("Devour", "As it enters, you may sacrifice creatures. It gets that many +1/+1 counters for each."),
            ("Ravenous", "Enters with X +1/+1 counters, and draws you a card if X is 5 or more."),
            ("Morph", "You may cast it face down for {3} as a 2/2 creature without abilities, and turn it face up at any time for this cost."),
            ("Megamorph", "Like morph, and it gets a +1/+1 counter when it is turned face up."),
            ("Disguise", "You may cast it face down for {3} as a 2/2 creature with ward {2}, and turn it face up at any time for this cost."),
            ("Manifest dread", "Look at the top two cards of your library. One becomes a face-down 2/2 creature, the other goes to the graveyard."),
            ("Manifest", "Put the card onto the battlefield face down as a 2/2 creature. If it is a creature card, you may turn it up for its mana cost."),
            ("Cloak", "Like manifest, and it has ward {2} while it is face down."),
            ("Madness", "When you discard it, you may cast it for this cost."),
            ("Dredge", "Instead of drawing a card, you may mill that many cards and take this one back from your graveyard."),
            ("Multikicker", "Pay this as often as you like for a stronger spell."),
            ("Squad", "Pay this as often as you like. For each time you get a token that is a copy of it."),
            ("Prowl", "Can be cast for this cost if a creature of yours that shares a creature type with it dealt combat damage to a player this turn."),
            ("Renown", "The first time it deals combat damage to a player, it gets that many +1/+1 counters and is renowned from then on."),
            ("Flanking", "A creature without flanking that blocks it gets -1/-1 for the turn."),
            ("Poisonous", "Its combat damage to a player also gives that many poison counters."),
            ("Replicate", "Pay this as often as you like. For each time the spell is copied."),
            ("Casualty", "You may sacrifice a creature with that much power to copy the spell."),
            ("Level up", "In your main phase, pay this for one level counter. The levels below say what it is with that many counters."),
            ("Cipher", "You may exile the spell on a creature of yours. Each time that creature deals combat damage to a player, you may cast a copy for free."),
            ("Doctor's companion", "Can be your second commander next to a Doctor."),
            ("Companion", "If your whole deck keeps to this, it may wait outside the game. Then you can pay {3} once in your main phase to put it into your hand."),
            ("Ripple", "When you cast the spell, look at that many cards from the top of your library. You may cast those with the same name for free."),
            ("Annihilator", "Whenever it attacks, the defending player sacrifices that many permanents."),
            ("Mobilize", "Whenever it attacks, that many Warriors attack with it. They are sacrificed at the end of the turn."),
            ("Bushido", "Gets this much larger for the turn when it blocks or is blocked."),
            ("Bargain", "You may sacrifice an artifact, an enchantment or a token for a stronger spell."),
            ("Detain", "Until the next turn of whoever does it, that permanent can't attack or block, and its activated abilities can't be used."),
            ("Reinforce", "Pay this and discard the card from your hand to put +1/+1 counters on a creature, at any time you could cast an instant."),
            ("Cumulative upkeep", "In each of your upkeeps, pay this once more than the last time, or sacrifice it."),
            ("Demonstrate", "You may copy it. If you do, an opponent of your choice copies it, too."),
            ("Entwine", "Pay this as well to do both things."),
            ("Emerge", "Can be cast by sacrificing a creature. It then costs less by that creature's mana value."),
            ("Harmonize", "Can be cast once from your graveyard. A creature that you tap makes it cheaper by its power."),
            ("Mayhem", "Can be cast from your graveyard for this cost if you discarded it this turn. A land can be played from there."),
            ("Disturb", "Can be cast once from your graveyard, with its other side up."),
            ("Aftermath", "This half can be cast only from your graveyard."),
            ("Read ahead", "You choose the chapter it starts with. The ones before are skipped."),
            ("Rad counter", "Before each of their first main phases, a player with rad counters mills that many cards. Each nonland card costs 1 life and takes one rad counter away."),
            ("Treasure", "A token that you can tap and sacrifice for one mana of any color."),
            ("Split second", "While it waits to happen, nobody can cast spells or use abilities, except for mana."),
            ("Sunburst", "Enters with one counter for each color of mana that was spent on it."),
            ("Undying", "When it dies without a +1/+1 counter, it comes back with one."),
            ("Evolve", "Gets a +1/+1 counter whenever a creature of yours enters that has more power or toughness."),
            ("Explore", "Show the top card of your library. A land goes to your hand. Otherwise the creature gets a +1/+1 counter, and you may put the card into your graveyard."),
            ("Support", "Put a +1/+1 counter on each of up to that many creatures."),
            ("Amass", "Put that many +1/+1 counters on your Army. If you have none, you get a 0/0 one first."),
            ("Investigate", "Create a Clue, a token that you can sacrifice for {2} to draw a card."),
            ("Ninjutsu", "Pay this and return an attacker that nobody blocked to your hand. This card takes its place in the attack."),
            ("Foretell", "Pay {2} in your turn to put it aside face down. In a later turn you can cast it for its foretell cost."),
            ("Hideaway", "Look at that many cards from the top of your library and put one aside face down. The card says when you may play it."),
            ("Affinity", "Costs {1} less for each of these that you control."),
            ("Waterbend", "Your artifacts and creatures can be tapped to help pay this."),
            ("Earthbend", "A land of yours becomes a creature with haste and that many +1/+1 counters. When it dies or is exiled, it comes back tapped."),
            ("Firebending", "Whenever it attacks, you get that much red mana until the end of combat."),
            ("Myriad", "Whenever it attacks, a copy of it attacks each other opponent. The copies are exiled after the combat."),
            ("Shadow", "Can block only creatures with shadow, and only they can block it."),
            ("Phasing", "It is gone in every other turn of yours, with everything on it, and comes back before you untap in the next one."),
            ("Phases out", "It is gone for a while, with everything on it, and nothing can happen to it. It comes back before its player untaps in their next turn."),
            ("Phase out", "They are gone for a while, with everything on them, and nothing can happen to them. They come back before their player untaps in their next turn."),
            ("Decayed", "Cannot block, and is sacrificed after a combat in which it attacked."),
            ("Exert", "It does not untap in your next untap step."),
            ("Stun counter", "When it would untap, one of these is removed instead."),
            ("Ascend", "Once you have ten permanents, you have the city's blessing for the rest of the game."),
            ("Compleated", "Enters with two loyalty counters fewer for each of its mana symbols that was paid with life."),
            ("Devoid", "Has no color."),
            ("Regenerate", "The next time it would be destroyed this turn, it stays and is tapped instead."),
            ("Transform", "Turns over to its other side."),
            ("Convert", "Turns over to its other side."),
            ("More Than Meets the Eye", "Can be cast for this cost with its other side up."),
            ("Living metal", "During your turn it is a creature as well."),
            ("Wither", "Its damage puts -1/-1 counters on creatures."),
            ("Umbra armor", "If the creature would be destroyed, this Aura is destroyed instead."),
            ("Living weapon", "Comes with a 0/0 Germ that wears it."),
            ("Job select", "Comes with a 1/1 Hero that wears it."),
            ("Reconfigure", "For this cost it is attached to one of your creatures or taken off. While attached it is no creature."),
            ("Station", "Tap another of your creatures to put as many charge counters on this as that creature has power."),
            ("Space sculptor", "Every creature is in one of three sectors, alpha, beta or gamma, as its controller chooses."),
            ("Spree", "Choose one or more of these, and pay for each."),
            ("Tiered", "Choose one of these, and pay what it costs as well."),
            ("Buyback", "Pay this as well, and the card goes back to your hand."),
            ("Offspring", "Pay this as well to get a 1/1 copy of it too."),
            ("Improvise", "Your artifacts can be tapped to help pay for it."),
            ("Escape", "Can be cast from your graveyard for this cost."),
            ("Retrace", "Can be cast from your graveyard if you discard a land as well."),
            ("Jump-start", "Can be cast from your graveyard once if you discard a card as well."),
            ("Unearth", "Comes back from the graveyard for one turn, and is exiled after that."),
            ("Encore", "Exile it from your graveyard, and a copy attacks each opponent this turn."),
            ("Embalm", "Exile it from your graveyard to get a copy that is a white Zombie."),
            ("Scavenge", "Exile it from your graveyard to put +1/+1 counters on a creature, as many as its power."),
            ("Eternalize", "Exile it from your graveyard to get a copy that is a black 4/4 Zombie."),
            ("Freerunning", "Can be cast for this cost after an Assassin or a commander of yours dealt combat damage to a player this turn."),
            ("Sneak", "Can be cast while creatures block, for this cost and an attacker that was not blocked, which goes back to your hand."),
            ("Web-slinging", "Can be cast for this cost if one of your tapped creatures goes back to your hand."),
            ("Miracle", "Can be cast for this cost as you draw it, if it is your first card this turn."),
            ("Suspend", "Can be exiled for this cost. It loses a time counter in each of your turns, and is cast for free after the last one."),
            ("Plot", "Can be exiled for this cost, and is cast for free in a later turn."),
            ("Warp", "Can be cast for this cost. It is exiled at the end of the turn, and can be cast from there later."),
            ("Impending", "Can be cast for this cost. Then it is no creature until its time counters are gone."),
            ("Rebound", "If it was cast from your hand, you can cast it for free once more in your next upkeep."),
            ("Vanishing", "It loses a time counter in each of your turns, and is sacrificed after the last one."),
            ("Persist", "When it dies without a -1/-1 counter, it comes back with one."),
            ("Modular", "Enters with +1/+1 counters, which can go to another artifact creature when it dies."),
            ("Extort", "When you cast a spell, you can pay one mana, white or black. Then each opponent loses 1 life and you gain as much."),
            ("Exalted", "When one of your creatures attacks alone, it gets +1/+1."),
            ("Battle cry", "When it attacks, all other attackers get +1/+0."),
            ("Melee", "When it attacks, it gets +1/+1 for each opponent that you attack."),
            ("Mentor", "When it attacks, another attacker with less power gets a +1/+1 counter."),
            ("Intimidate", "Only artifact creatures and creatures of its own colors can block it."),
            ("Fabricate", "Gets this many +1/+1 counters, or makes as many 1/1 Servos instead."),
            ("Outlast", "Tap it for this cost to put a +1/+1 counter on it."),
            ("Adapt", "It gets this many +1/+1 counters, but only if it has none."),
            ("Transmute", "Discard it for this cost to search for a card with the same mana value."),
            ("Connive", "Draw a card, then discard one. If that was no land, it gets a +1/+1 counter."),
            ("Discover", "Exile cards from the top of your library until one costs no more than this and is no land. Cast it for free, or take it."),
            ("Populate", "Get a copy of one of your creature tokens."),
            ("Airbend", "Exile it. Its owner can cast it from there for two mana."),
            ("Counter target", "The spell is stopped and does nothing."),
            ("Flip a coin", "Whoever flips calls heads or tails first and wins if it comes up like that. The table shows the coin to everybody."),
            ("Exile", "Put it aside, out of the game unless something brings it back.")
        };

        private static readonly (Regex Pattern, string Word, string Meaning)[] Patterns = Words
            .Select(w => (new Regex($@"\b{Regex.Escape(w.Word)}(s|d|ed|es|ing)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), w.Word, w.Meaning)).ToArray();

        // Many cards already explain their words in brackets.
        private static readonly Regex Reminder = new Regex(@"\([^)]*\)", RegexOptions.CultureInvariant);

        /// <summary>What an ability is called, as in "Sneak Attack — Whenever ...", is no word of the rules.</summary>
        private static readonly Regex AbilityName = new Regex(@"^(?<name>[^\n\u2014]+) \u2014 ", RegexOptions.CultureInvariant | RegexOptions.Multiline);

        /// <summary>One line for each word on the card that may need one, in the order of the text.</summary>
        /// <param name="card">Nothing is said about a face-down card.</param>
        /// <param name="most">The most lines there is room for.</param>
        public static IReadOnlyList<string> Explain(TableCard card, int most)
        {
            if (card == null || !card.IsFaceUp) return Array.Empty<string>();
            var lines = new List<string>();
            if (card.Zone == ZoneType.Battlefield && card.Notes.Contains("summoning sick")) lines.Add("Summoning sick: came this turn, so it cannot attack yet, or use abilities for which it taps. It can block.");
            // A name is not a word to explain, as in Storm-Kiln Artist. Legendary cards also call themselves by the first part.
            foreach (var mark in card.Marks.Where(m => m.IsGiven)) lines.Add($"{mark.Symbol.Name}: {mark.Symbol.Meaning}");
            var text = Reminder.Replace(card.Text, "").Replace(card.Name, "").Replace(card.Name.Split(',')[0], "");
            text = AbilityName.Replace(text, match => Words.Any(w => w.Word == match.Groups["name"].Value) ? match.Value : "");
            lines.AddRange(ExplainWords(text, most));
            return lines.Distinct().Take(most).ToList();
        }

        /// <summary>The sentence for one word, or null.</summary>
        internal static string FindMeaning(string word) => Words.FirstOrDefault(w => w.Word == word).Meaning;

        /// <summary>The same for any text.</summary>
        internal static IEnumerable<string> ExplainWords(string text, int most) =>
            Patterns.Select(p => (Match: p.Pattern.Match(text), p.Word, p.Meaning)).Where(p => p.Match.Success)
                .OrderBy(p => p.Match.Index).Select(p => $"{p.Word}: {p.Meaning}").Take(most);
    }
}

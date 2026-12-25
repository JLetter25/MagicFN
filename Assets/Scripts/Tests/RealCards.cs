using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Cards with their official text, so that the tests show that the real wording works and not a simpler one.
    /// </summary>
    internal static class RealCards
    {
        private static readonly Dictionary<string, CardDefinition> ByName = new[]
        {
            Card("Aarakocra Sneak", "{3}{U}", "Creature — Bird Rogue",
                "Flying\nWhen this creature enters, you take the initiative.", "1", "4"),
            Card("Abdel Adrian, Gorion's Ward", "{4}{W}", "Legendary Creature — Human Warrior",
                "When Abdel Adrian enters, exile any number of other nonland permanents you control until Abdel Adrian leaves the battlefield. Create a 1/1 white " +
                "Soldier creature token for each permanent exiled this way.\nChoose a Background (You can have a Background as a second commander.)", "4", "4"),
            Card("Aberrant", "{X}{1}{G}", "Creature — Tyranid Mutant",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nTrample\nHeavy Power Hammer — " +
                "Whenever this creature deals combat damage to a player, destroy target artifact or enchantment that player controls.", "0", "0"),
            Card("Abeyance", "{1}{W}", "Instant",
                "Until end of turn, target player can't cast instant or sorcery spells, and that player can't activate abilities that aren't mana abilities.\nDraw " +
                "a card."),
            Card("Abhorrent Oculus", "{2}{U}", "Creature — Eye",
                "As an additional cost to cast this spell, exile six cards from your graveyard.\nFlying\nAt the beginning of each opponent's upkeep, manifest " +
                "dread. (Look at the top two cards of your library. Put one onto the battlefield face down as a 2/2 creature and the other into your graveyard. " +
                "Turn it face up any time for its mana cost if it's a creature card.)", "5", "5"),
            Card("Abigale, Eloquent First-Year", "{W/B}{W/B}", "Legendary Creature — Bird Bard",
                "Flying, first strike, lifelink\nWhen Abigale enters, up to one other target creature loses all abilities. Put a flying counter, a first strike " +
                "counter, and a lifelink counter on that creature.", "1", "1"),
            Card("Abomination of Llanowar", "{1}{B}{G}", "Legendary Creature — Elf Horror",
                "Vigilance; menace (This creature can't be blocked except by two or more creatures.)\nAbomination of Llanowar's power and toughness are each equal " +
                "to the number of Elves you control plus the number of Elf cards in your graveyard.", "*", "*"),
            Card("About Face", "{R}", "Instant",
                "Switch target creature's power and toughness until end of turn."),
            Card("Abstruse Archaic", "{4}", "Creature — Avatar",
                "Vigilance\n{1}, {T}: Copy target activated or triggered ability you control from a colorless source. You may choose new targets for the copy. " +
                "(Mana abilities can't be targeted.)", "3", "4"),
            Card("Abundance", "{2}{G}{G}", "Enchantment",
                "If you would draw a card, you may instead choose land or nonland and reveal cards from the top of your library until you reveal a card of the " +
                "chosen kind. Put that card into your hand and put all other cards revealed this way on the bottom of your library in any order."),
            Card("Abundant Harvest", "{G}", "Sorcery",
                "Choose land or nonland. Reveal cards from the top of your library until you reveal a card of the chosen kind. Put that card into your hand and " +
                "the rest on the bottom of your library in a random order."),
            Card("Abyssal Harvester", "{1}{B}{B}", "Creature — Demon Warlock",
                "{T}: Exile target creature card from a graveyard that was put there this turn. Create a token that's a copy of it, except it's a Nightmare in " +
                "addition to its other types. Then exile all other Nightmare tokens you control.", "3", "2"),
            Card("Abyssal Persecutor", "{2}{B}{B}", "Creature — Demon",
                "Flying, trample\nYou can't win the game and your opponents can't lose the game.", "6", "6"),
            Card("Abzan Beastmaster", "{2}{G}", "Creature — Dog Shaman",
                "At the beginning of your upkeep, draw a card if you control the creature with the greatest toughness or tied for the greatest toughness.", "2", "1"),
            Card("Academy Manufactor", "{3}", "Artifact Creature — Assembly-Worker",
                "If you would create a Clue, Food, or Treasure token, instead create one of each.", "1", "3"),
            Card("Accumulate Wisdom", "{1}{U}", "Instant — Lesson",
                "Look at the top three cards of your library. Put one of those cards into your hand and the rest on the bottom of your library in any order. Put " +
                "each of those cards into your hand instead if there are three or more Lesson cards in your graveyard."),
            Card("Acererak the Archlich", "{2}{B}", "Legendary Creature — Zombie Wizard",
                "When Acererak enters, if you haven't completed Tomb of Annihilation, return Acererak to its owner's hand and venture into the dungeon.\nWhenever " +
                "Acererak attacks, for each opponent, you create a 2/2 black Zombie creature token unless that player sacrifices a creature of their choice.", "5", "5"),
            Card("Achilles Davenport", "{2}{U}{B}", "Legendary Creature — Human Assassin",
                "Freerunning {U}{B} (You may cast this spell for its freerunning cost if you dealt combat damage to a player this turn with an Assassin or " +
                "commander.)\nMenace (This creature can't be blocked except by two or more creatures.)\nOther Assassins you control get +1/+1.", "3", "3"),
            Card("Acquire", "{3}{U}{U}", "Sorcery",
                "Search target opponent's library for an artifact card and put that card onto the battlefield under your control. Then that player shuffles."),
            Card("Acquired Mutation", "{2}{R}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +2/+2 and is goaded. (It attacks each combat if able and attacks a player other than you if " +
                "able.)\nWhenever enchanted creature attacks, defending player gets two rad counters."),
            Card("Activated Sleeper", "{2}{B}", "Creature — Phyrexian Shapeshifter",
                "Flash\nYou may have this creature enter as a copy of any creature card in a graveyard that was put there from the battlefield this turn, except " +
                "it's a Phyrexian in addition to its other types.", "0", "0"),
            Card("Adarkar Valkyrie", "{4}{W}{W}", "Snow Creature — Angel",
                "Flying, vigilance\n{T}: When target creature other than this creature dies this turn, return that card to the battlefield under your " +
                "control.", "4", "5"),
            Card("Adeline, Resplendent Cathar", "{1}{W}{W}", "Legendary Creature — Human Knight",
                "Vigilance\nAdeline's power is equal to the number of creatures you control.\nWhenever you attack, for each opponent, create a 1/1 white Human " +
                "creature token that's tapped and attacking that player or a planeswalker they control.", "*", "4"),
            Card("Admiral Brass, Unsinkable", "{2}{U}{B}{R}", "Legendary Creature — Human Pirate",
                "When Admiral Brass enters, mill four cards.\nAt the beginning of combat on your turn, you may return target Pirate creature card from your " +
                "graveyard to the battlefield with a finality counter on it. It has base power and toughness 4/4. It gains haste until end of turn. (If a creature " +
                "with a finality counter on it would die, exile it instead.)", "3", "3"),
            Card("Admonition Angel", "{3}{W}{W}{W}", "Creature — Angel",
                "Flying\nLandfall — Whenever a land you control enters, you may exile target nonland permanent other than this creature.\nWhen this creature " +
                "leaves the battlefield, return all cards exiled with it to the battlefield under their owners' control.", "6", "6"),
            Card("Adrenaline Jockey", "{2}{R}", "Creature — Minotaur Pilot",
                "Whenever a player casts a spell, if it's not their turn, this creature deals 4 damage to them.\nWhenever you activate an exhaust ability, " +
                "put a +1/+1 counter on this creature.", "3", "3"),
            Card("Adrestia", "{3}", "Legendary Artifact — Vehicle",
                "Islandwalk (This creature can't be blocked as long as defending player controls an Island.)\nWhenever Adrestia attacks, if an Assassin " +
                "crewed it this turn, draw a card. Adrestia becomes an Assassin in addition to its other types until end of turn.\nCrew 1", "4", "3"),
            Card("Advanced Reconstruction", "{3}{R}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nAt the beginning of your first main phase, mill a card, then exile a card from your " +
                "graveyard at random. You may play the exiled card this turn.\n{1}{R}: Level 2\nWhenever one or more cards leave your graveyard, this Class deals " +
                "2 damage to each opponent.\n{1}{R}: Level 3\nSpells you cast from anywhere other than your hand cost {2} less to cast."),
            Card("Adéwalé, Breaker of Chains", "{1}{U}{B}", "Legendary Creature — Human Assassin Pirate",
                "When Adéwalé enters, reveal the top six cards of your library. Put an Assassin, Pirate, or Vehicle card from among them into your hand and the " +
                "rest on the bottom of your library in a random order.\nWhenever a Vehicle you control deals combat damage to a player, you may return this card " +
                "from your graveyard to your hand.", "4", "1"),
            Card("Aerial Extortionist", "{3}{W}{W}", "Creature — Bird Soldier",
                "Flying\nWhenever this creature enters or deals combat damage to a player, exile up to one target nonland permanent. For as long as that card " +
                "remains exiled, its owner may cast it.\nWhenever another player casts a spell from anywhere other than their hand, draw a card.", "4", "3"),
            Card("Aerid Konstrari", "{1}{R}{G}{G}", "Legendary Creature — Elder Sphinx",
                "Flying\nWhen Aerid Konstrari enters or dies, create a Heartwood token. (It's a red and green artifact with \"{T}: Add {R} or " +
                "{G}.\")\n{6}: Create a Heartwood token. Then Aerid Konstrari gets +X/+0 until end of turn, where X is the number of artifacts you control.", "5", "4"),
            Card("Aether Refinery", "{4}{R}{R}", "Artifact",
                "If you would get one or more {E} (energy counters), you get twice that many {E} instead.\n{T}: You get {E}, then you may pay one or more " +
                "{E}. If you do, create an X/X black Aetherborn creature token, where X is the amount of {E} paid this way."),
            Card("Aether Revolt", "{2}{R}{R}", "Enchantment",
                "Revolt — As long as a permanent left the battlefield under your control this turn, if a source you control would deal noncombat damage to an " +
                "opponent or a permanent an opponent controls, it deals that much damage plus 2 instead.\nWhenever you get one or more {E}, this enchantment deals " +
                "that much damage to any target."),
            Card("Aether Spike", "{1}{U}", "Instant",
                "Choose target spell. You get {E}{E} (two energy counters), then you may pay any amount of {E}. Counter that spell unless its controller " +
                "pays {1} for each {E} paid this way."),
            Card("Aetherflux Conduit", "{6}", "Artifact",
                "Whenever you cast a spell, you get an amount of {E} (energy counters) equal to the amount of mana spent to cast that spell.\n{T}, Pay fifty {E}: " +
                "Draw seven cards. You may cast any number of spells from your hand without paying their mana costs."),
            Card("Aetherflux Reservoir", "{4}", "Artifact",
                "Whenever you cast a spell, you gain 1 life for each spell you've cast this turn.\nPay 50 life: This artifact deals 50 damage to any target."),
            Card("Aetheric Amplifier", "{3}", "Artifact",
                "{T}: Add one mana of any color.\n{4}, {T}: Choose one. Activate only as a sorcery.\n• Double the number of each kind of counter on target " +
                "permanent.\n• Double the number of each kind of counter you have."),
            Card("Aetherspouts", "{3}{U}{U}", "Instant",
                "For each attacking creature, its owner puts it on their choice of the top or bottom of their library."),
            Card("Aetherworks Marvel", "{4}", "Legendary Artifact",
                "Whenever a permanent you control is put into a graveyard, you get {E} (an energy counter).\n{T}, Pay six {E}: Look at the top six cards of your " +
                "library. You may cast a spell from among them without paying its mana cost. Put the rest on the bottom of your library in a random order."),
            Card("Aeve, Progenitor Ooze", "{2}{G}{G}{G}", "Legendary Creature — Ooze",
                "Storm (When you cast this spell, copy it for each spell cast before it this turn. Copies become tokens.)\nAeve isn't legendary if it's a " +
                "token.\nAeve enters with a +1/+1 counter on it for each other Ooze you control.", "2", "2"),
            Card("Afterburner Expert", "{2}{G}", "Creature — Goblin Artificer",
                "Exhaust — {2}{G}{G}: Put two +1/+1 counters on this creature. (Activate each exhaust ability only once.)\nWhenever you activate an exhaust " +
                "ability, return this card from your graveyard to the battlefield.", "4", "2"),
            Card("Afterlife Insurance", "{1}{W/B}", "Instant",
                "Creatures you control gain afterlife 1 until end of turn. Draw a card. (When a creature with afterlife 1 dies, create a 1/1 white and black " +
                "Spirit creature token with flying.)"),
            Card("Agate Assault", "{2}{R}", "Sorcery",
                "Choose one —\n• Agate Assault deals 4 damage to target creature. If that creature would die this turn, exile it instead.\n• Exile target artifact."),
            Card("Agate Instigator", "{1}{R}", "Creature — Lizard Rogue",
                "Offspring {1}{R} (You may pay an additional {1}{R} as you cast this spell. If you do, when this creature enters, create a 1/1 token copy of " +
                "it.)\nWhenever another creature you control enters, this creature deals 1 damage to each opponent.", "1", "3"),
            Card("Agatha's Soul Cauldron", "{2}", "Legendary Artifact",
                "You may spend mana as though it were mana of any color to activate abilities of creatures you control.\nCreatures you control with +1/+1 counters " +
                "on them have all activated abilities of all creature cards exiled with Agatha's Soul Cauldron.\n{T}: Exile target card from a graveyard. When a " +
                "creature card is exiled this way, put a +1/+1 counter on target creature you control."),
            Card("Agent of Treachery", "{5}{U}{U}", "Creature — Human Rogue",
                "When this creature enters, gain control of target permanent.\nAt the beginning of your end step, if you control three or more permanents " +
                "you don't own, draw three cards.", "2", "3"),
            Card("Agent of the Shadow Thieves", "{1}{B}", "Legendary Enchantment — Background",
                "Commander creatures you own have \"Whenever this creature attacks a player, if no opponent has more life than that player, put a +1/+1 counter on " +
                "this creature. It gains deathtouch and indestructible until end of turn.\""),
            Card("Agent's Toolkit", "{1}{G}{U}", "Artifact — Clue",
                "This artifact enters with a +1/+1 counter, a flying counter, a deathtouch counter, and a shield counter on it. (If it would be dealt " +
                "damage or destroyed, remove a shield counter from it instead.)\nWhenever a creature you control enters, you may move a counter from this " +
                "artifact onto that creature.\n{2}, Sacrifice this artifact: Draw a card."),
            Card("Aggravated Assault", "{2}{R}", "Enchantment",
                "{3}{R}{R}: Untap all creatures you control. After this main phase, there is an additional combat phase followed by an additional main phase. " +
                "Activate only as a sorcery."),
            Card("Aggressive Biomancy", "{X}{X}{G}{U}", "Sorcery",
                "Create X tokens that are copies of target creature you control, except they have \"When this token enters, it fights up to one target " +
                "creature you don't control.\""),
            Card("Aggressive Mining", "{3}{R}", "Enchantment",
                "You can't play lands.\nSacrifice a land: Draw two cards. Activate only once each turn."),
            Card("Ainok Strike Leader", "{1}{W}", "Creature — Dog Warrior",
                "Whenever you attack with this creature and/or your commander, for each opponent, create a 1/1 red Goblin creature token that's tapped and " +
                "attacking that player.\nSacrifice this creature: Creature tokens you control gain indestructible until end of turn.", "2", "2"),
            Card("Ainok Survivalist", "{1}{G}", "Creature — Dog Shaman",
                "Megamorph {1}{G} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its megamorph cost and put a +1/+1 " +
                "counter on it.)\nWhen this creature is turned face up, destroy target artifact or enchantment an opponent controls.", "2", "1"),
            Card("Ajani Steadfast", "{3}{W}", "Legendary Planeswalker — Ajani",
                "+1: Until end of turn, up to one target creature gets +1/+1 and gains first strike, vigilance, and lifelink.\n−2: Put a +1/+1 counter on each " +
                "creature you control and a loyalty counter on each other planeswalker you control.\n−7: You get an emblem with \"If a source would deal damage to " +
                "you or a planeswalker you control, prevent all but 1 of that damage.\"", loyalty: 4),
            Card("Ajani Unrelenting", "{4}{R}{R}", "Legendary Planeswalker — Ajani",
                "Whenever you activate a loyalty ability, create a 2/2 colorless Wizard Soldier creature token named Cadet.\n+1: Creatures you control get +1/+0 " +
                "and gain haste until end of turn.\n−2: Discard your hand, then draw a card for each creature you control.\n−3: Ajani deals 4 damage to each " +
                "creature except for tokens you control.", loyalty: 5),
            Card("Ajani's Chosen", "{2}{W}{W}", "Creature — Cat Soldier",
                "Whenever an enchantment you control enters, create a 2/2 white Cat creature token. If that enchantment is an Aura, you may attach it to the token.", "3", "3"),
            Card("Ajani, Caller of the Pride", "{1}{W}{W}", "Legendary Planeswalker — Ajani",
                "+1: Put a +1/+1 counter on up to one target creature.\n−3: Target creature gains flying and double strike until end of turn.\n−8: Create X 2/2 " +
                "white Cat creature tokens, where X is your life total.", loyalty: 4),
            Card("Ajani, Outland Chaperone", "{1}{W}{W}", "Legendary Planeswalker — Ajani",
                "+1: Create a 1/1 green and white Kithkin creature token.\n−2: Ajani deals 4 damage to target tapped creature.\n−8: Look at the top X cards of " +
                "your library, where X is your life total. You may put any number of nonland permanent cards with mana value 3 or less from among them onto the " +
                "battlefield. Then shuffle.", loyalty: 3),
            Card("Ajani, Sleeper Agent", "{1}{G}{G/W/P}{W}", "Legendary Planeswalker — Ajani",
                "Compleated ({G/W/P} can be paid with {G}, {W}, or 2 life. If life was paid, this planeswalker enters with two fewer loyalty counters.)\n+1: " +
                "Reveal the top card of your library. If it's a creature or planeswalker card, put it into your hand. Otherwise, you may put it on the bottom of " +
                "your library.\n−3: Distribute three +1/+1 counters among up to three target creatures. They gain vigilance until end of turn.\n−6: You get an " +
                "emblem with \"Whenever you cast a creature or planeswalker spell, target opponent gets two poison counters.\"", loyalty: 4),
            Card("Ajani, Strength of the Pride", "{2}{W}{W}", "Legendary Planeswalker — Ajani",
                "+1: You gain life equal to the number of creatures you control plus the number of planeswalkers you control.\n−2: Create a 2/2 white Cat Soldier " +
                "creature token named Ajani's Pridemate with \"Whenever you gain life, put a +1/+1 counter on this token.\"\n0: If you have at least 15 life more " +
                "than your starting life total, exile Ajani and each artifact and creature your opponents control.", loyalty: 5),
            Card("Ajani, the Greathearted", "{2}{G}{W}", "Legendary Planeswalker — Ajani",
                "Creatures you control have vigilance.\n+1: You gain 3 life.\n−2: Put a +1/+1 counter on each creature you control and a loyalty counter on each " +
                "other planeswalker you control.", loyalty: 5),
            Card("Akiri, Fearless Voyager", "{1}{R}{W}", "Legendary Creature — Kor Warrior",
                "Whenever you attack a player with one or more equipped creatures, draw a card.\n{W}: You may unattach an Equipment from a creature you control. " +
                "If you do, tap that creature and it gains indestructible until end of turn.", "3", "3"),
            Card("Akoum Hellkite", "{4}{R}{R}", "Creature — Dragon",
                "Flying\nLandfall — Whenever a land you control enters, this creature deals 1 damage to any target. If that land is a Mountain, this creature " +
                "deals 2 damage instead.", "4", "4"),
            Card("Akroma's Will", "{3}{W}", "Instant",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Creatures you control gain flying, vigilance, and " +
                "double strike until end of turn.\n• Creatures you control gain lifelink, indestructible, and protection from each color until end of turn."),
            Card("Akroma, Angel of Fury", "{5}{R}{R}{R}", "Legendary Creature — Angel",
                "This spell can't be countered.\nFlying, trample, protection from white and from blue\n{R}: Akroma gets +1/+0 until end of turn.\nMorph " +
                "{3}{R}{R}{R} (You may cast this card face down as a 2/2 creature for {3}. Turn her face up any time for her morph cost.)", "6", "6"),
            Card("Alandra, Sky Dreamer", "{2}{U}{U}", "Legendary Creature — Merfolk Wizard",
                "Whenever you draw your second card each turn, create a 2/2 blue Drake creature token with flying.\nWhenever you draw your fifth card each turn, " +
                "Alandra and Drakes you control each get +X/+X until end of turn, where X is the number of cards in your hand.", "2", "4"),
            Card("Alchemist's Retrieval", "{U}", "Instant",
                "Cleave {1}{U} (You may cast this spell for its cleave cost. If you do, remove the words in square brackets.)\nReturn target nonland permanent " +
                "[you control] to its owner's hand."),
            Card("Alchemist's Talent", "{3}{R}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhen this Class enters, create two tapped Treasure tokens.\n{1}{R}: Level 2\nTreasures " +
                "you control have \"{T}, Sacrifice this artifact: Add two mana of any one color.\"\n{4}{R}: Level 3\nWhenever you cast a spell, if mana from a " +
                "Treasure was spent to cast it, this Class deals damage equal to that spell's mana value to each opponent."),
            Card("Alexios, Deimos of Kosmos", "{3}{R}", "Legendary Creature — Human Berserker",
                "Trample\nAlexios attacks each combat if able, can't be sacrificed, and can't attack its owner.\nAt the beginning of each player's upkeep, that " +
                "player gains control of Alexios, untaps it, and puts a +1/+1 counter on it. It gains haste until end of turn.", "4", "4"),
            Card("Alhammarret's Archive", "{5}", "Legendary Artifact",
                "If you would gain life, you gain twice that much life instead.\nIf you would draw a card except the first one you draw in each of your draw steps, " +
                "draw two cards instead."),
            Card("Alisaie Leveilleur", "{2}{W}", "Legendary Creature — Elf Wizard",
                "Partner with Alphinaud Leveilleur (When this creature enters, target player may put Alphinaud Leveilleur into their hand from their library, then " +
                "shuffle.)\nFirst strike\nDualcast — The second spell you cast each turn costs {2} less to cast.", "3", "2"),
            Card("All Is Dust", "{7}", "Kindred Sorcery — Eldrazi",
                "Each player sacrifices all permanents they control that are one or more colors."),
            Card("All Will Be One", "{3}{R}{R}", "Enchantment",
                "Whenever you put one or more counters on a permanent or player, this enchantment deals that much damage to target opponent, creature an opponent " +
                "controls, or planeswalker an opponent controls."),
            Card("All of History, All at Once", "{2}{U}{U}", "Sorcery",
                "Time travel. (For each suspended card you own and each permanent you control with a time counter on it, you may add or remove a time " +
                "counter.)\nStorm (When you cast this spell, copy it for each spell cast before it this turn.)"),
            Card("All-Out Assault", "{2}{R}{W}{B}", "Enchantment",
                "Creatures you control get +1/+1 and have deathtouch.\nWhen this enchantment enters, if it's your main phase, there is an additional combat phase " +
                "after this phase followed by an additional main phase. When you next attack this turn, untap each creature you control."),
            Card("Alpha Deathclaw", "{4}{B}{G}", "Creature — Lizard Mutant",
                "Menace, trample\nWhen this creature enters or becomes monstrous, destroy target permanent.\n{5}{B}{G}: Monstrosity 4. (If this creature isn't " +
                "monstrous, put four +1/+1 counters on it and it becomes monstrous.)", "6", "6"),
            Card("Alpha Status", "{2}{G}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +2/+2 for each other creature on the battlefield that shares a creature type with it."),
            Card("Alphinaud Leveilleur", "{3}{U}", "Legendary Creature — Elf Wizard",
                "Partner with Alisaie Leveilleur (When this creature enters, target player may put Alisaie Leveilleur into their hand from their library, then " +
                "shuffle.)\nVigilance\nEukrasia — Whenever you cast your second spell each turn, draw a card.", "2", "4"),
            Card("Altar of Dementia", "{2}", "Artifact",
                "Sacrifice a creature: Target player mills cards equal to the sacrificed creature's power."),
            Card("Altaïr Ibn-La'Ahad", "{R}{W}{B}", "Legendary Creature — Human Assassin",
                "First strike\nWhenever Altaïr attacks, exile up to one target Assassin creature card from your graveyard with a memory counter on it. Then for " +
                "each creature card you own in exile with a memory counter on it, create a tapped and attacking token that's a copy of it. Exile those tokens at " +
                "end of combat.", "3", "3"),
            Card("Altered Ego", "{X}{2}{G}{U}", "Creature — Shapeshifter",
                "This spell can't be countered.\nYou may have this creature enter as a copy of any creature on the battlefield, except it enters with X additional " +
                "+1/+1 counters on it.", "0", "0"),
            Card("Aluren", "{2}{G}{G}", "Enchantment",
                "Any player may cast creature spells with mana value 3 or less without paying their mana costs and as though they had flash."),
            Card("Amalia Benavides Aguirre", "{W}{B}", "Legendary Creature — Vampire Scout",
                "Ward—Pay 3 life.\nWhenever you gain life, Amalia Benavides Aguirre explores. Then destroy all other creatures if its power is exactly 20. (To " +
                "have this creature explore, reveal the top card of your library. Put that card into your hand if it's a land. Otherwise, put a +1/+1 counter on " +
                "this creature, then put the card back or put it into your graveyard.)", "2", "2"),
            Card("Amy Rose", "{2}{R}{W}", "Legendary Creature — Hedgehog Warrior",
                "Haste\nWhenever Amy Rose attacks, attach up to one target Equipment to her. Then up to one other target attacking creature gets +X/+0 until end " +
                "of turn, where X is Amy Rose's power.", "3", "3"),
            Card("Anafenza, Kin-Tree Spirit", "{W}{W}", "Legendary Creature — Spirit Soldier",
                "Whenever another nontoken creature you control enters, bolster 1. (Choose a creature with the least toughness among creatures you control and put " +
                "a +1/+1 counter on it.)", "2", "2"),
            Card("Anafenza, Unyielding Lineage", "{2}{W}", "Legendary Creature — Spirit Soldier",
                "Flash\nFirst strike\nWhenever another nontoken creature you control dies, Anafenza endures 2. (Put two +1/+1 counters on it or create a 2/2 white " +
                "Spirit creature token.)", "2", "2"),
            Card("Ancestral Vision", "", "Sorcery",
                "Suspend 4—{U} (Rather than cast this card from your hand, pay {U} and exile it with four time counters on it. At the beginning of your upkeep, " +
                "remove a time counter. When the last is removed, you may cast it without paying its mana cost.)\nTarget player draws three cards."),
            Card("Anchor to Reality", "{2}{U}{U}", "Sorcery",
                "As an additional cost to cast this spell, sacrifice an artifact or creature.\nSearch your library for an Equipment or Vehicle card, put " +
                "that card onto the battlefield, then shuffle. If it has mana value less than the sacrificed permanent's mana value, scry 2."),
            Card("Ancient Adamantoise", "{5}{G}{G}{G}", "Creature — Turtle",
                "Vigilance, ward {3}\nDamage isn't removed from this creature during cleanup steps.\nAll damage that would be dealt to you and other permanents " +
                "you control is dealt to this creature instead.\nWhen this creature dies, exile it and create ten tapped Treasure tokens.", "8", "20"),
            Card("Ancient Brass Dragon", "{5}{B}{B}", "Creature — Elder Dragon",
                "Flying\nWhenever this creature deals combat damage to a player, roll a d20. When you do, put any number of target creature cards with total mana " +
                "value X or less from graveyards onto the battlefield under your control, where X is the result.", "7", "6"),
            Card("Ancient Bronze Dragon", "{5}{G}{G}", "Creature — Elder Dragon",
                "Flying\nWhenever this creature deals combat damage to a player, roll a d20. When you do, put X +1/+1 counters on each of up to two target " +
                "creatures, where X is the result.", "7", "7"),
            Card("Ancient Cellarspawn", "{1}{B}{B}", "Enchantment Creature — Horror",
                "Each spell you cast that's a Demon, Horror, or Nightmare costs {1} less to cast.\nWhenever you cast a spell, if the amount of mana spent to cast " +
                "it was less than its mana value, target opponent loses life equal to the difference.", "3", "3"),
            Card("Ancient Copper Dragon", "{4}{R}{R}", "Creature — Elder Dragon",
                "Flying\nWhenever this creature deals combat damage to a player, roll a d20. You create a number of Treasure tokens equal to the result.", "6", "5"),
            Card("Ancient Cornucopia", "{2}{G}", "Artifact",
                "Whenever you cast a spell that's one or more colors, you may gain 1 life for each of that spell's colors. Do this only once each turn.\n{T}: Add " +
                "one mana of any color."),
            Card("Ancient Greenwarden", "{4}{G}{G}", "Creature — Elemental",
                "Reach (This creature can block creatures with flying.)\nYou may play lands from your graveyard.\nIf a land entering causes a triggered ability of " +
                "a permanent you control to trigger, that ability triggers an additional time.", "5", "7"),
            Card("Ancient Imperiosaur", "{5}{G}{G}", "Creature — Dinosaur",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nTrample, ward {2}\nThis creature enters with two +1/+1 counters on it for each creature that convoked it.", "6", "6"),
            Card("Angel of Destiny", "{3}{W}{W}", "Creature — Angel Cleric",
                "Flying, double strike\nWhenever a creature you control deals combat damage to a player, you and that player each gain that much life.\nAt the " +
                "beginning of your end step, if you have at least 15 life more than your starting life total, each player this creature attacked this turn loses " +
                "the game.", "2", "6"),
            Card("Angel of Suffering", "{3}{B}{B}", "Creature — Nightmare Angel",
                "Flying\nIf damage would be dealt to you, prevent that damage and mill twice that many cards.", "5", "3"),
            Card("Angel's Grace", "{W}", "Instant",
                "Split second (As long as this spell is on the stack, players can't cast spells or activate abilities that aren't mana abilities.)\nYou can't lose " +
                "the game this turn and your opponents can't win the game this turn. Until end of turn, damage that would reduce your life total to less than 1 " +
                "reduces it to 1 instead."),
            Card("Angelic Accord", "{3}{W}", "Enchantment",
                "At the beginning of each end step, if you gained 4 or more life this turn, create a 4/4 white Angel creature token with flying."),
            Card("Angelic Arbiter", "{5}{W}{W}", "Creature — Angel",
                "Flying\nEach opponent who cast a spell this turn can't attack with creatures.\nEach opponent who attacked with a creature this turn can't cast " +
                "spells.", "5", "6"),
            Card("Angelic Field Marshal", "{2}{W}{W}", "Creature — Angel",
                "Flying\nLieutenant — As long as you control your commander, this creature gets +2/+2 and creatures you control have vigilance.", "3", "3"),
            Card("Angelic Skirmisher", "{4}{W}{W}", "Creature — Angel",
                "Flying\nAt the beginning of each combat, choose first strike, vigilance, or lifelink. Creatures you control gain that ability until end of turn.", "4", "4"),
            Card("Anger", "{3}{R}", "Creature — Incarnation",
                "Haste\nAs long as this card is in your graveyard and you control a Mountain, creatures you control have haste.", "2", "2"),
            Card("Anger of the Gods", "{1}{R}{R}", "Sorcery",
                "Anger of the Gods deals 3 damage to each creature. If a creature dealt damage this way would die this turn, exile it instead."),
            Card("Angrath, the Flame-Chained", "{3}{B}{R}", "Legendary Planeswalker — Angrath",
                "+1: Each opponent discards a card and loses 2 life.\n−3: Gain control of target creature until end of turn. Untap it. It gains haste " +
                "until end of turn. Sacrifice it at the beginning of the next end step if it has mana value 3 or less.\n−8: Each opponent loses life equal " +
                "to the number of cards in their graveyard.", loyalty: 4),
            Card("Animal Friend", "{1}{G}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature has \"Whenever this creature attacks, create a 1/1 green Squirrel creature token. Put a +1/+1 " +
                "counter on that token for each Aura and Equipment attached to this creature other than Animal Friend.\""),
            Card("Animate Dead", "{1}{B}", "Enchantment — Aura",
                "Enchant creature card in a graveyard\nWhen this Aura enters, if it's on the battlefield, it loses \"enchant creature card in a graveyard\" and " +
                "gains \"enchant creature put onto the battlefield with this Aura.\" Return enchanted creature card to the battlefield under your control and " +
                "attach this Aura to it. When this Aura leaves the battlefield, that creature's controller sacrifices it.\nEnchanted creature gets -1/-0."),
            Card("Animist's Awakening", "{X}{G}", "Sorcery",
                "Reveal the top X cards of your library. Put all land cards from among them onto the battlefield tapped and the rest on the bottom of your library " +
                "in a random order.\nSpell mastery — If there are two or more instant and/or sorcery cards in your graveyard, untap those lands."),
            Card("Animist's Might", "{2}{G}", "Sorcery",
                "This spell costs {2} less to cast if it targets a legendary creature you control.\nTarget creature you control deals damage equal to twice its " +
                "power to target creature or planeswalker you don't control."),
            Card("Anje Falkenrath", "{1}{B}{R}", "Legendary Creature — Vampire",
                "Haste\n{T}, Discard a card: Draw a card.\nWhenever you discard a card, if it has madness, untap Anje Falkenrath.", "1", "3"),
            Card("Anje's Ravager", "{2}{R}", "Creature — Vampire Berserker",
                "This creature attacks each combat if able.\nWhenever this creature attacks, discard your hand, then draw three cards.\nMadness {1}{R} (If you " +
                "discard this card, discard it into exile. When you do, cast it for its madness cost or put it into your graveyard.)", "3", "3"),
            Card("Anje, Maid of Dishonor", "{2}{B}{R}", "Legendary Creature — Vampire",
                "Whenever Anje and/or one or more other Vampires you control enter, create a Blood token. This ability triggers only once each turn. (It's an " +
                "artifact with \"{1}, {T}, Discard a card, Sacrifice this token: Draw a card.\")\n{2}, Sacrifice another creature or a Blood token: Each opponent " +
                "loses 2 life and you gain 2 life.", "4", "5"),
            Card("Anti-Venom, Horrifying Healer", "{W}{W}{W}{W}{W}", "Legendary Creature — Symbiote Hero",
                "When Anti-Venom enters, if he was cast, return target creature card from your graveyard to the battlefield.\nIf damage would be dealt to " +
                "Anti-Venom, prevent that damage and put that many +1/+1 counters on him.", "5", "5"),
            Card("Anzrag, the Quake-Mole", "{2}{R}{G}", "Legendary Creature — Mole God",
                "Whenever Anzrag becomes blocked, untap each creature you control. After this phase, there is an additional combat phase.\n{3}{R}{R}{G}{G}: Anzrag " +
                "must be blocked each combat this turn if able.", "8", "4"),
            Card("Apex Devastator", "{8}{G}{G}", "Creature — Chimera Hydra",
                "Cascade, cascade, cascade, cascade (When you cast this spell, exile cards from the top of your library until you exile a nonland card that costs " +
                "less. You may cast it without paying its mana cost. Put the exiled cards on the bottom in a random order. Multiple instances of cascade each " +
                "trigger separately.)", "10", "10"),
            Card("Apex of Power", "{7}{R}{R}{R}", "Sorcery",
                "Exile the top seven cards of your library. Until end of turn, you may cast spells from among them.\nIf this spell was cast from your hand, add " +
                "ten mana of any one color."),
            Card("Aphelia, Viper Whisperer", "{1}{B}", "Legendary Creature — Gorgon Assassin",
                "Deathtouch\nWhenever Aphelia attacks, you may pay {1}{B/G}. If you do, create a 1/1 black Snake creature token with deathtouch.\n{4}{B}: Until " +
                "end of turn, whenever one or more Gorgons and/or Snakes you control deal combat damage to a player, that player loses half their life, rounded up.", "1", "3"),
            Card("Aphetto Alchemist", "{1}{U}", "Creature — Human Wizard",
                "{T}: Untap target artifact or creature.\nMorph {U} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its " +
                "morph cost.)", "1", "2"),
            Card("Apostle's Blessing", "{1}{W/P}", "Instant",
                "({W/P} can be paid with either {W} or 2 life.)\nTarget artifact or creature you control gains protection from artifacts or from the color " +
                "of your choice until end of turn."),
            Card("Apothecary White", "{3}{W}", "Legendary Creature — Human Cleric",
                "Vigilance\nWhenever you attack, you create a Food token for each player being attacked. (It's an artifact with \"{2}, {T}, Sacrifice this token: " +
                "You gain 3 life.\")\n{W}, {T}, Tap X untapped Foods you control: Create X 1/1 white Human creature tokens.", "3", "4"),
            Card("Appa, Steadfast Guardian", "{2}{W}{W}", "Legendary Creature — Bison Ally",
                "Flash\nFlying\nWhen Appa enters, airbend any number of other target nonland permanents you control. (Exile them. While each one is exiled, its " +
                "owner may cast it for {2} rather than its mana cost.)\nWhenever you cast a spell from exile, create a 1/1 white Ally creature token.", "3", "4"),
            Card("Approach of the Second Sun", "{6}{W}", "Sorcery",
                "If this spell was cast from your hand and you've cast another spell named Approach of the Second Sun this game, you win the game. Otherwise, put " +
                "Approach of the Second Sun into its owner's library seventh from the top and you gain 7 life."),
            Card("April O'Neil, Live on the Scene", "{1}{U}", "Legendary Creature — Human Detective",
                "Whenever a Mutant, Ninja, or Turtle you control enters, investigate. (Create a Clue token. It's an artifact with \"{2}, Sacrifice this token: " +
                "Draw a card.\")\nPartner—Character select", "2", "1"),
            Card("Aquitect's Will", "{U}", "Kindred Sorcery — Merfolk",
                "Put a flood counter on target land. That land is an Island in addition to its other types for as long as it has a flood counter on it. If you " +
                "control a Merfolk, draw a card."),
            Card("Arahbo, Roar of the World", "{3}{G}{W}", "Legendary Creature — Cat Avatar",
                "Eminence — At the beginning of combat on your turn, if Arahbo is in the command zone or on the battlefield, another target Cat you control gets " +
                "+3/+3 until end of turn.\nWhenever another Cat you control attacks, you may pay {1}{G}{W}. If you do, it gains trample and gets +X/+X until end " +
                "of turn, where X is its power.", "5", "5"),
            Card("Arcades, the Strategist", "{1}{G}{W}{U}", "Legendary Creature — Elder Dragon",
                "Flying, vigilance\nWhenever a creature you control with defender enters, draw a card.\nEach creature you control with defender assigns " +
                "combat damage equal to its toughness rather than its power and can attack as though it didn't have defender.", "3", "5"),
            Card("Arcane Adaptation", "{2}{U}", "Enchantment",
                "As this enchantment enters, choose a creature type.\nCreatures you control are the chosen type in addition to their other types. The same is" +
                " true for creature spells you control and creature cards you own that aren't on the battlefield."),
            Card("Arcane Bombardment", "{4}{R}{R}", "Enchantment",
                "Whenever you cast your first instant or sorcery spell each turn, exile an instant or sorcery card at random from your graveyard. Then copy each " +
                "card exiled with this enchantment. You may cast any number of the copies without paying their mana costs."),
            Card("Arcane Denial", "{1}{U}", "Instant",
                "Counter target spell. Its controller may draw up to two cards at the beginning of the next turn's upkeep.\nYou draw a card at the beginning of the " +
                "next turn's upkeep."),
            Card("Arcane Heist", "{2}{U}{U}", "Sorcery",
                "You may cast target instant or sorcery card from an opponent's graveyard without paying its mana cost. If that spell would be put into their " +
                "graveyard, exile it instead.\nCipher (Then you may exile this spell card encoded on a creature you control. Whenever that creature deals combat " +
                "damage to a player, its controller may cast a copy of the encoded card without paying its mana cost.)"),
            Card("Arcane Lighthouse", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Until end of turn, creatures your opponents control lose hexproof and shroud and can't have hexproof or shroud."),
            Card("Arcbound Tracker", "{2}{R}", "Artifact Creature — Dog",
                "Menace\nModular 2 (This creature enters with two +1/+1 counters on it. When it dies, you may put its +1/+1 counters on target artifact " +
                "creature.)\nWhenever you cast a spell other than your first spell each turn, put a +1/+1 counter on this creature.", "0", "0"),
            Card("Arch of Orazca", "", "Land",
                "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)\n{T}: Add {C}.\n{5}, {T}: Draw a card. " +
                "Activate only if you have the city's blessing."),
            Card("Archaeomancer's Map", "{2}{W}", "Artifact",
                "When this artifact enters, search your library for up to two basic Plains cards, reveal them, put them into your hand, then shuffle.\nWhenever a " +
                "land an opponent controls enters, if that player controls more lands than you, you may put a land card from your hand onto the battlefield."),
            Card("Archangel Elspeth", "{2}{W}{W}", "Legendary Planeswalker — Elspeth",
                "+1: Create a 1/1 white Soldier creature token with lifelink.\n−2: Put two +1/+1 counters on target creature. It becomes an Angel in addition to " +
                "its other types and gains flying.\n−6: Return all nonland permanent cards with mana value 3 or less from your graveyard to the battlefield.", loyalty: 4),
            Card("Archelos, Lagoon Mystic", "{1}{B}{G}{U}", "Legendary Creature — Turtle Shaman",
                "As long as Archelos is tapped, other permanents enter tapped.\nAs long as Archelos is untapped, other permanents enter untapped.", "2", "4"),
            Card("Archetype of Imagination", "{4}{U}{U}", "Enchantment Creature — Human Wizard",
                "Creatures you control have flying.\nCreatures your opponents control lose flying and can't have or gain flying.", "3", "2"),
            Card("Archfiend of Depravity", "{3}{B}{B}", "Creature — Demon",
                "Flying\nAt the beginning of each opponent's end step, that player chooses up to two creatures they control, then sacrifices the rest.", "5", "4"),
            Card("Archghoul of Thraben", "{2}{B}", "Creature — Zombie Cleric",
                "Whenever this creature or another Zombie you control dies, look at the top card of your library. If it's a Zombie card, you may reveal it and put " +
                "it into your hand. If you don't put the card into your hand, you may put it into your graveyard.", "3", "2"),
            Card("Archipelagore", "{5}{U}{U}", "Creature — Leviathan",
                "Mutate {5}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nWhenever this creature mutates, tap up to X target creatures, where X is the number of times this " +
                "creature has mutated. Those creatures don't untap during their controller's next untap step.", "7", "7"),
            Card("Archivist of Gondor", "{2}{U}", "Creature — Human Advisor",
                "When your commander deals combat damage to a player, if there is no monarch, you become the monarch.\nAt the beginning of the monarch's end step, " +
                "that player draws a card.", "2", "3"),
            Card("Archivist of Oghma", "{1}{W}", "Creature — Halfling Cleric",
                "Flash\nWhenever an opponent searches their library, you gain 1 life and draw a card.", "2", "2"),
            Card("Archmage Emeritus", "{2}{U}{U}", "Creature — Human Wizard",
                "Magecraft — Whenever you cast or copy an instant or sorcery spell, draw a card.", "2", "2"),
            Card("Archon of Coronation", "{4}{W}{W}", "Creature — Archon",
                "Flying\nWhen this creature enters, you become the monarch.\nAs long as you're the monarch, damage doesn't cause you to lose life. (When a " +
                "creature deals combat damage to you, its controller still becomes the monarch.)", "5", "5"),
            Card("Archpriest of Shadows", "{3}{B}{B}", "Creature — Human Warlock",
                "Backup 1 (When this creature enters, put a +1/+1 counter on target creature. If that's another creature, it gains the following abilities until " +
                "end of turn.)\nDeathtouch\nWhenever this creature deals combat damage to a player or battle, return target creature card from your graveyard to " +
                "the battlefield.", "4", "4"),
            Card("Archway of Innovation", "", "Land",
                "This land enters tapped unless you control an Island.\n{T}: Add {U}.\n{U}, {T}: The next spell you cast this turn has improvise. (Your artifacts " +
                "can help cast that spell. Each artifact you tap after you're done activating mana abilities pays for {1}.)"),
            Card("Ardbert, Warrior of Darkness", "{1}{W}{B}", "Legendary Creature — Spirit Warrior",
                "Whenever you cast a white spell, put a +1/+1 counter on each legendary creature you control. They gain vigilance until end of turn.\nWhenever you " +
                "cast a black spell, put a +1/+1 counter on each legendary creature you control. They gain menace until end of turn.", "2", "2"),
            Card("Ardyn, the Usurper", "{5}{B}{B}{B}", "Legendary Creature — Elder Human Noble",
                "Demons you control have menace, lifelink, and haste.\nStarscourge — At the beginning of combat on your turn, exile up to one target creature card " +
                "from a graveyard. If you exiled a card this way, create a token that's a copy of that card, except it's a 5/5 black Demon.", "4", "4"),
            Card("Arena of Glory", "", "Land",
                "This land enters tapped unless you control a Mountain.\n{T}: Add {R}.\n{R}, {T}, Exert this land: Add {R}{R}. If any of that mana is spent on a " +
                "creature spell, it gains haste until end of turn. (An exerted permanent won't untap during your next untap step.)"),
            Card("Argoth, Sanctum of Nature", "", "Land",
                "This land enters tapped unless you control a legendary green creature.\n{T}: Add {G}.\n{2}{G}{G}, {T}: Create a 2/2 green Bear creature token, " +
                "then mill three cards. Activate only as a sorcery.\n(Melds with Titania, Voice of Gaea.)"),
            Card("Arid Archway", "", "Land — Desert",
                "This land enters tapped.\nWhen this land enters, return a land you control to its owner's hand. If another Desert was returned this way, surveil " +
                "1. (Look at the top card of your library. You may put it into your graveyard.)\n{T}: Add {C}{C}."),
            Card("Arixmethes, Slumbering Isle", "{2}{G}{U}", "Legendary Creature — Kraken",
                "Arixmethes enters tapped with five slumber counters on it.\nAs long as Arixmethes has a slumber counter on it, it's a land. (It's not a " +
                "creature.)\nWhenever you cast a spell, you may remove a slumber counter from Arixmethes.\n{T}: Add {G}{U}.", "12", "12"),
            Card("Armed and Armored", "{1}{W}", "Instant",
                "Vehicles you control become artifact creatures until end of turn. Choose a Dwarf you control. Attach any number of Equipment you control to it."),
            Card("Armix, Filigree Thrasher", "{2}{B}", "Legendary Artifact Creature — Golem",
                "Whenever Armix attacks, you may discard a card. When you do, target creature defending player controls gets -X/-X until end of turn, where X is " +
                "the number of artifacts you control plus the number of artifact cards in your graveyard.\nPartner (You can have two commanders if both have " +
                "partner.)", "3", "2"),
            Card("Armored Skyhunter", "{3}{W}", "Creature — Cat Knight",
                "Flying\nWhenever this creature attacks, look at the top six cards of your library. You may put an Aura or Equipment card from among them onto the " +
                "battlefield. If an Equipment is put onto the battlefield this way, you may attach it to a creature you control. Put the rest of those cards on " +
                "the bottom of your library in a random order.", "3", "3"),
            Card("Armory Automaton", "{3}", "Artifact Creature — Construct",
                "Whenever this creature enters or attacks, you may attach any number of target Equipment to it. (Control of the Equipment doesn't change.)", "2", "2"),
            Card("Arno Dorian", "{2}{B}{R}", "Legendary Creature — Human Assassin",
                "Deathtouch\nOther Assassins you control get +2/+0.\nDisguise {B}{R} (You may cast this card face down for {3} as a 2/2 creature with ward {2}. " +
                "Turn it face up any time for its disguise cost.)", "3", "3"),
            Card("Arthur, Marigold Knight", "{2}{U}{R}{W}", "Legendary Creature — Mouse Knight",
                "Haste\nWhenever Arthur and at least one other creature attack, look at the top six cards of your library. You may put a creature card from among " +
                "them onto the battlefield tapped and attacking. Put the rest on the bottom of your library in a random order. Return that creature to its owner's " +
                "hand at end of combat.", "4", "5"),
            Card("Arwen Undómiel", "{G}{U}", "Legendary Creature — Elf Noble",
                "Whenever you scry, put a +1/+1 counter on target creature.\n{4}{G}{U}: Scry 2.", "2", "2"),
            Card("Aryel, Knight of Windgrace", "{2}{W}{B}", "Legendary Creature — Human Knight",
                "Vigilance\n{2}{W}, {T}: Create a 2/2 white Knight creature token with vigilance.\n{B}, {T}, Tap X untapped Knights you control: Destroy target " +
                "creature with power X or less.", "4", "4"),
            Card("As Foretold", "{2}{U}", "Enchantment",
                "At the beginning of your upkeep, put a time counter on this enchantment.\nOnce each turn, you may pay {0} rather than pay the mana cost for a " +
                "spell you cast with mana value X or less, where X is the number of time counters on this enchantment."),
            Card("Ascend from Avernus", "{X}{W}{W}{W}", "Sorcery",
                "Return all creature and planeswalker cards with mana value X or less from your graveyard to the battlefield. Exile Ascend from Avernus."),
            Card("Ascendant Packleader", "{G}", "Creature — Wolf",
                "This creature enters with a +1/+1 counter on it if you control a permanent with mana value 4 or greater.\nWhenever you cast a spell with mana " +
                "value 4 or greater, put a +1/+1 counter on this creature.", "2", "1"),
            Card("Asceticism", "{3}{G}{G}", "Enchantment",
                "Creatures you control have hexproof.\n{1}{G}: Regenerate target creature. (The next time it would be destroyed this turn, instead tap it, remove " +
                "it from combat, and heal all damage on it.)"),
            Card("Ashaya, Soul of the Wild", "{3}{G}{G}", "Legendary Creature — Elemental",
                "Ashaya's power and toughness are each equal to the number of lands you control.\nNontoken creatures you control are Forest lands in addition to " +
                "their other types. (They're still affected by summoning sickness.)", "*", "*"),
            Card("Ashes of the Abhorrent", "{1}{W}", "Enchantment",
                "Players can't cast spells from graveyards or activate abilities of cards in graveyards.\nWhenever a creature dies, you gain 1 life."),
            Card("Ashiok, Dream Render", "{1}{U/B}{U/B}", "Legendary Planeswalker — Ashiok",
                "Spells and abilities your opponents control can't cause their controller to search their library.\n−1: Target player mills four cards. Then exile " +
                "each opponent's graveyard.", loyalty: 5),
            Card("Ashling, Flame Dancer", "{2}{R}{R}", "Legendary Creature — Elemental Shaman",
                "You don't lose unspent red mana as steps and phases end.\nMagecraft — Whenever you cast or copy an instant or sorcery spell, discard a card, then " +
                "draw a card. If this is the second time this ability has resolved this turn, Ashling deals 2 damage to each opponent and each creature they " +
                "control. If it's the third time, add {R}{R}{R}{R}.", "4", "4"),
            Card("Asinine Antics", "{2}{U}{U}", "Sorcery",
                "You may cast this spell as though it had flash if you pay {2} more to cast it.\nFor each creature your opponents control, create a Cursed " +
                "Role token attached to that creature. (If you control another Role on it, put that one into the graveyard. Enchanted creature is 1/1.)"),
            Card("Assassin Initiate", "{B}", "Creature — Human Assassin",
                "{1}: This creature gains your choice of flying, deathtouch, or lifelink until end of turn.", "1", "1"),
            Card("Assault Formation", "{1}{G}", "Enchantment",
                "Each creature you control assigns combat damage equal to its toughness rather than its power.\n{G}: Target creature with defender can attack" +
                " this turn as though it didn't have defender.\n{2}{G}: Creatures you control get +0/+1 until end of turn."),
            Card("Assaultron Dominator", "{1}{R}", "Artifact Creature — Robot",
                "When this creature enters, you get {E}{E} (two energy counters).\nWhenever an artifact creature you control attacks, you may pay {E}. If you do, " +
                "put your choice of a +1/+1, first strike, or trample counter on that creature.", "2", "2"),
            Card("Assemble the Players", "{1}{W}", "Enchantment",
                "You may look at the top card of your library any time.\nOnce each turn, you may cast a creature spell with power 2 or less from the top of your " +
                "library."),
            Card("Astelli Reclaimer", "{3}{W}{W}", "Creature — Angel Warrior",
                "Flying\nWhen this creature enters, return target noncreature, nonland permanent card with mana value X or less from your graveyard to the " +
                "battlefield, where X is the amount of mana spent to cast this creature.\nWarp {2}{W}", "5", "4"),
            Card("Astor, Bearer of Blades", "{2}{R}{W}", "Legendary Creature — Human Warrior",
                "When Astor enters, look at the top seven cards of your library. You may reveal an Equipment or Vehicle card from among them and put it into your " +
                "hand. Put the rest on the bottom of your library in a random order.\nEquipment you control have equip {1}.\nVehicles you control have crew 1.", "4", "4"),
            Card("Astral Dragon", "{6}{U}{U}", "Creature — Dragon",
                "Flying\nProject Image — When this creature enters, create two tokens that are copies of target noncreature permanent, except they're 3/3 Dragon " +
                "creatures in addition to their other types, and they have flying.", "4", "4"),
            Card("Astrologian's Planisphere", "{1}{U}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature is a Wizard in " +
                "addition to its other types and has \"Whenever you cast a noncreature spell and whenever you draw your third card each turn, put a +1/+1 counter " +
                "on this creature.\"\nDiana — Equip {2}"),
            Card("Asylum Visitor", "{1}{B}", "Creature — Vampire Wizard",
                "At the beginning of each player's upkeep, if that player has no cards in hand, you draw a card and you lose 1 life.\nMadness {1}{B} (If you " +
                "discard this card, discard it into exile. When you do, cast it for its madness cost or put it into your graveyard.)", "3", "1"),
            Card("Atemsis, All-Seeing", "{3}{U}{U}{U}", "Legendary Creature — Sphinx",
                "Flying\n{2}{U}, {T}: Draw two cards, then discard a card.\nWhenever Atemsis deals damage to an opponent, you may reveal your hand. If " +
                "cards with at least six different mana values are revealed this way, that player loses the game.", "4", "5"),
            Card("Athreos, God of Passage", "{1}{W}{B}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to white and black is less than seven, Athreos isn't a creature.\nWhenever another creature you own " +
                "dies, return it to your hand unless target opponent pays 3 life.", "5", "4"),
            Card("Atraxa, Grand Unifier", "{3}{G}{W}{U}{B}", "Legendary Creature — Phyrexian Angel",
                "Flying, vigilance, deathtouch, lifelink\nWhen Atraxa enters, reveal the top ten cards of your library. For each card type, you may put a card of " +
                "that type from among the revealed cards into your hand. Put the rest on the bottom of your library in a random order. (Artifact, battle, " +
                "creature, enchantment, instant, land, planeswalker, and sorcery are card types.)", "7", "7"),
            Card("Atreus, Impulsive Son", "{1}{U}{R}", "Legendary Creature — God Archer",
                "Reach\n{3}, {T}: Draw a card for each experience counter you have, then discard a card. Atreus deals 2 damage to each opponent.\nPartner—Father & " +
                "son (You can have two commanders if both have this ability.)", "2", "4"),
            Card("Attempted Murder", "{X}{B}{B}", "Sorcery",
                "Choose target creature. Roll X six-sided dice. For each even result, put two -1/-1 counters on that creature. For each odd result, create a 1/2 " +
                "blue Bird creature token with flying named Storm Crow."),
            Card("Attended Healer", "{3}{W}", "Creature — Kor Cleric",
                "Whenever you gain life for the first time each turn, create a 1/1 white Cat creature token.\n{2}{W}: Another target Cleric gains lifelink " +
                "until end of turn.", "2", "3"),
            Card("Auntie Ool, Cursewretch", "{1}{B}{R}{G}", "Legendary Creature — Goblin Warlock",
                "Ward—Blight 2. (To blight 2, a player puts two -1/-1 counters on a creature they control.)\nWhenever one or more -1/-1 counters are put on a " +
                "creature, draw a card if you control that creature. If you don't control it, its controller loses 1 life.", "4", "4"),
            Card("Aurelia, the Law Above", "{3}{R}{W}", "Legendary Creature — Angel",
                "Flying, vigilance, haste\nWhenever a player attacks with three or more creatures, you draw a card.\nWhenever a player attacks with five or more " +
                "creatures, Aurelia deals 3 damage to each of your opponents and you gain 3 life.", "4", "4"),
            Card("Aurelia, the Warleader", "{2}{R}{R}{W}{W}", "Legendary Creature — Angel",
                "Flying, vigilance, haste\nWhenever Aurelia attacks for the first time each turn, untap all creatures you control. After this phase, there is an " +
                "additional combat phase.", "3", "4"),
            Card("Auron, Venerated Guardian", "{3}{W}", "Legendary Creature — Human Spirit Samurai",
                "Vigilance\nShooting Star — Whenever Auron attacks, put a +1/+1 counter on it. When you do, exile target creature defending player controls with " +
                "power less than Auron's power until Auron leaves the battlefield.", "2", "5"),
            Card("Aurora Phoenix", "{4}{R}{R}", "Creature — Phoenix",
                "Flying\nCascade (When you cast this spell, exile cards from the top of your library until you exile a nonland card that costs less. You may cast " +
                "it without paying its mana cost. Put the exiled cards on the bottom in a random order.)\nWhenever you cast a spell with cascade, return this card " +
                "from your graveyard to your hand.", "5", "3"),
            Card("Auspicious Starrix", "{4}{G}", "Creature — Elk Beast",
                "Mutate {5}{G} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nWhenever this creature mutates, exile cards from the top of your library until you exile X permanent " +
                "cards, where X is the number of times this creature has mutated. Put those permanent cards onto the battlefield.", "6", "6"),
            Card("Automated Artificer", "{2}", "Artifact Creature — Artificer",
                "{T}: Add {C}. Spend this mana only to activate an ability or cast an artifact spell.", "1", "3"),
            Card("Auton Soldier", "{4}{U}{U}", "Artifact Creature — Alien Soldier",
                "You may have this creature enter as a copy of any creature on the battlefield, except it isn't legendary, is an artifact in addition to its other " +
                "types, and has myriad. (Whenever it attacks, for each opponent other than defending player, you may create a token copy that's tapped and " +
                "attacking that player or a planeswalker they control. Exile the tokens at end of combat.)", "0", "0"),
            Card("Autumn's Veil", "{G}", "Instant",
                "Spells you control can't be countered by blue or black spells this turn, and creatures you control can't be the targets of blue or black spells " +
                "this turn."),
            Card("Avalanche of Sector 7", "{2}{R}", "Legendary Creature — Human Rebel",
                "Menace\nAvalanche of Sector 7's power is equal to the number of artifacts your opponents control.\nWhenever an opponent activates an " +
                "ability of an artifact they control, Avalanche of Sector 7 deals 1 damage to that player.", "*", "3"),
            Card("Aveline de Grandpré", "{2}{G}{G}", "Legendary Creature — Human Assassin",
                "Deathtouch\nWhenever a creature you control with deathtouch deals combat damage to a player, put that many +1/+1 counters on that " +
                "creature.\nDisguise {B}{G} (You may cast this card face down for {3} as a 2/2 creature with ward {2}. Turn it face up any time for its disguise " +
                "cost.)", "3", "3"),
            Card("Aven Courier", "{1}{U}", "Creature — Bird Advisor",
                "Flying\nWhenever this creature attacks, choose a counter on a permanent you control. Put a counter of that kind on target permanent you " +
                "control if it doesn't have a counter of that kind on it.", "1", "1"),
            Card("Aven Interrupter", "{1}{W}{W}", "Creature — Bird Rogue",
                "Flash\nFlying\nWhen this creature enters, exile target spell. It becomes plotted. (Its owner may cast it as a sorcery on a later turn without " +
                "paying its mana cost.)\nSpells your opponents cast from graveyards or from exile cost {2} more to cast.", "2", "2"),
            Card("Aven Mindcensor", "{2}{W}", "Creature — Bird Wizard",
                "Flash\nFlying\nIf an opponent would search a library, that player searches the top four cards of that library instead.", "2", "1"),
            Card("Avenger of the Fallen", "{2}{B}", "Creature — Human Warrior",
                "Deathtouch\nMobilize X, where X is the number of creature cards in your graveyard. (Whenever this creature attacks, create X tapped and attacking " +
                "1/1 red Warrior creature tokens. Sacrifice them at the beginning of the next end step.)", "2", "4"),
            Card("Avoid Fate", "{G}", "Instant",
                "Counter target instant or Aura spell that targets a permanent you control."),
            Card("Ayara's Oathsworn", "{1}{B}", "Creature — Human Knight",
                "Menace\nWhenever this creature deals combat damage to a player, if it has fewer than four +1/+1 counters on it, put a +1/+1 counter on " +
                "it. Then if it has exactly four +1/+1 counters on it, search your library for a card, put it into your hand, then shuffle.", "2", "2"),
            Card("Azlask, the Swelling Scourge", "{3}", "Legendary Creature — Eldrazi",
                "Whenever Azlask or another colorless creature you control dies, you get an experience counter.\n{W}{U}{B}{R}{G}: Creatures you control get +X/+X " +
                "until end of turn, where X is the number of experience counters you have. Scions and Spawns you control gain indestructible and annihilator 1 " +
                "until end of turn.", "2", "2"),
            Card("Azure Beastbinder", "{1}{U}", "Creature — Rat Rogue",
                "Vigilance\nThis creature can't be blocked by creatures with power 2 or greater.\nWhenever this creature attacks, up to one target artifact, " +
                "creature, or planeswalker an opponent controls loses all abilities until your next turn. If it's a creature, it also has base power and toughness " +
                "2/2 until your next turn.", "1", "3"),
            Card("Badgermole Cub", "{1}{G}", "Creature — Badger Mole",
                "When this creature enters, earthbend 1. (Target land you control becomes a 0/0 creature with haste that's still a land. Put a +1/+1 counter on " +
                "it. When it dies or is exiled, return it to the battlefield tapped.)\nWhenever you tap a creature for mana, add an additional {G}.", "2", "2"),
            Card("Baldin, Century Herdmaster", "{4}{W}{W}", "Legendary Creature — Human Warrior",
                "During your turn, each creature assigns combat damage equal to its toughness rather than its power.\nWhenever Baldin attacks, up to one hundred " +
                "target creatures each get +0/+X until end of turn, where X is the number of cards in your hand.", "0", "7"),
            Card("Baleful Mastery", "{3}{B}", "Instant",
                "You may pay {1}{B} rather than pay this spell's mana cost.\nIf the {1}{B} cost was paid, an opponent draws a card.\nExile target creature or " +
                "planeswalker."),
            Card("Balemurk Leech", "{1}{B}", "Creature — Leech",
                "Eerie — Whenever an enchantment you control enters and whenever you fully unlock a Room, each opponent loses 1 life.", "2", "2"),
            Card("Balin, Loremaster", "{3}{R}{R}", "Legendary Creature — Dwarf Bard",
                "Storied (If you control three or more artifacts, legendaries, and/or Sagas, you have an enduring story for the rest of the game.)\nWhenever Balin " +
                "or another Dwarf you control enters, you may discard your hand. Draw X cards, where X is the number of cards discarded this way. If you have an " +
                "enduring story, Balin deals X damage to each opponent.", "4", "4"),
            Card("Balthor the Defiled", "{2}{B}{B}", "Legendary Creature — Zombie Dwarf",
                "Minion creatures get +1/+1.\n{B}{B}{B}, Exile Balthor: Each player returns all black and all red creature cards from their graveyard to " +
                "the battlefield.", "2", "2"),
            Card("Bandit's Talent", "{1}{B}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhen this Class enters, each opponent discards two cards unless they discard a nonland " +
                "card.\n{B}: Level 2\nAt the beginning of each opponent's upkeep, if that player has one or fewer cards in hand, they lose 2 life.\n{3}{B}: Level " +
                "3\nAt the beginning of your draw step, draw an additional card for each opponent who has one or fewer cards in hand."),
            Card("Bane of Bala Ged", "{7}", "Creature — Eldrazi",
                "Whenever this creature attacks, defending player exiles two permanents they control.", "7", "5"),
            Card("Banefire", "{X}{R}", "Sorcery",
                "Banefire deals X damage to any target.\nIf X is 5 or more, this spell can't be countered and the damage can't be prevented."),
            Card("Baneful Omen", "{4}{B}{B}{B}", "Enchantment",
                "At the beginning of your end step, you may reveal the top card of your library. If you do, each opponent loses life equal to that card's mana " +
                "value."),
            Card("Banquet Guests", "{X}{G}{W}", "Creature — Halfling Citizen",
                "Affinity for Foods (This spell costs {1} less to cast for each Food you control.)\nTrample\nThis creature enters with twice X +1/+1 counters on " +
                "it.\n{2}, Sacrifice a Food: This creature gains indestructible until end of turn.", "0", "0"),
            Card("Bar the Gate", "{2}{U}", "Instant",
                "Counter target creature or planeswalker spell. Venture into the dungeon. (Enter the first room or advance to the next room.)"),
            Card("Baral, Chief of Compliance", "{1}{U}", "Legendary Creature — Human Wizard",
                "Instant and sorcery spells you cast cost {1} less to cast.\nWhenever a spell or ability you control counters a spell, you may draw a card. If you " +
                "do, discard a card.", "1", "3"),
            Card("Barbarian Class", "{R}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nIf you would roll one or more dice, instead roll that many dice plus one and ignore the " +
                "lowest roll.\n{1}{R}: Level 2\nWhenever you roll one or more dice, target creature you control gets +2/+0 and gains menace until end of " +
                "turn.\n{2}{R}: Level 3\nCreatures you control have haste."),
            Card("Barbed Servitor", "{3}{B}", "Artifact Creature — Construct",
                "Indestructible\nWhen this creature enters, suspect it. (It has menace and can't block.)\nWhenever this creature deals combat damage to a player, " +
                "you draw a card and you lose 1 life.\nWhenever this creature is dealt damage, target opponent loses that much life.", "1", "1"),
            Card("Baron Strucker, HYDRA Overlord", "{2}{B}", "Legendary Creature — Human Villain",
                "Villain spells you cast cost {1} less to cast.\nWhenever another Villain you control enters, you may have it connive. Do this only once each " +
                "turn. (Draw a card, then discard a card. If you discarded a nonland card, put a +1/+1 counter on that creature.)", "2", "2"),
            Card("Barret, Avalanche Leader", "{2}{R}{G}", "Legendary Creature — Human Rebel",
                "Reach\nAvalanche! — Whenever an Equipment you control enters, create a 2/2 red Rebel creature token.\nAt the beginning of combat on your turn, " +
                "attach up to one target Equipment you control to target Rebel you control.", "4", "4"),
            Card("Barrin, Tolarian Archmage", "{1}{U}{U}", "Legendary Creature — Human Wizard",
                "When Barrin enters, return up to one other target creature or planeswalker to its owner's hand.\nAt the beginning of your end step, if a " +
                "permanent was put into your hand from the battlefield this turn, draw a card.", "2", "2"),
            Card("Barrow-Blade", "{1}", "Artifact — Equipment",
                "Equipped creature gets +1/+1.\nWhenever equipped creature blocks or becomes blocked by a creature, that creature loses all abilities until end of " +
                "turn.\nEquip {1} ({1}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Barrowgoyf", "{2}{B}", "Creature — Lhurgoyf",
                "Deathtouch, lifelink\nBarrowgoyf's power is equal to the number of card types among cards in all graveyards and its toughness is equal to that " +
                "number plus 1.\nWhenever this creature deals combat damage to a player, you may mill that many cards. If you do, you may put a creature card from " +
                "among them into your hand.", "*", "1+*"),
            Card("Bartz and Boko", "{3}{G}{G}", "Legendary Creature — Human Bird",
                "Affinity for Birds (This spell costs {1} less to cast for each Bird you control.)\nWhen Bartz and Boko enters, each other Bird you control deals " +
                "damage equal to its power to target creature an opponent controls.", "4", "3"),
            Card("Basri Ket", "{1}{W}{W}", "Legendary Planeswalker — Basri",
                "+1: Put a +1/+1 counter on up to one target creature. It gains indestructible until end of turn.\n−2: Whenever one or more nontoken creatures " +
                "attack this turn, create that many 1/1 white Soldier creature tokens that are tapped and attacking.\n−6: You get an emblem with \"At the " +
                "beginning of combat on your turn, create a 1/1 white Soldier creature token, then put a +1/+1 counter on each creature you control.\"", loyalty: 3),
            Card("Bastion Protector", "{2}{W}", "Creature — Human Soldier",
                "Commander creatures you control get +2/+2 and have indestructible.", "3", "3"),
            Card("Battle at the Helvault", "{4}{W}{W}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI, II — For each player, exile up to one target " +
                "non-Saga, nonland permanent that player controls until this Saga leaves the battlefield.\nIII — Create Avacyn, a legendary 8/8 white Angel " +
                "creature token with flying, vigilance, and indestructible."),
            Card("Battlefield Improvisation", "{1}{W}", "Instant",
                "Target creature gets +2/+2 until end of turn. If that creature is attacking, you may attach any number of Equipment you control to it."),
            Card("Bayek of Siwa", "{3}{R}{W}", "Legendary Creature — Human Assassin",
                "Double strike\nDuring your turn, other historic creatures you control have double strike.\nDisguise {1}{R}{W} (You may cast this card face down " +
                "for {3} as a 2/2 creature with ward {2}. Turn it face up any time for its disguise cost.)", "3", "4"),
            Card("Bazaar Trader", "{1}{R}", "Creature — Goblin",
                "{T}: Target player gains control of target artifact, creature, or land you control.", "1", "1"),
            Card("Bear Umbra", "{2}{G}{G}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +2/+2 and has \"Whenever this creature attacks, untap all lands you control.\"\nUmbra armor (If " +
                "enchanted creature would be destroyed, instead remove all damage from it and destroy this Aura.)"),
            Card("Beastmaster Ascension", "{2}{G}", "Enchantment",
                "Whenever a creature you control attacks, you may put a quest counter on this enchantment.\nAs long as this enchantment has seven or more quest " +
                "counters on it, creatures you control get +5/+5."),
            Card("Beatrix, Loyal General", "{4}{W}{W}", "Legendary Creature — Human Soldier",
                "Vigilance (Attacking doesn't cause this creature to tap.)\nAt the beginning of combat on your turn, you may attach any number of Equipment you " +
                "control to target creature you control.", "4", "4"),
            Card("Bebop, Skull & Crossbones", "{1}{B}", "Legendary Creature — Boar Mutant",
                "Partner with Rocksteady, Mutant Marauder (When this creature enters, target player may put Rocksteady into their hand from their library, then " +
                "shuffle.)\nDeathtouch\nWhenever Bebop deals combat damage to a player, you may draw X cards, where X is the number of counters on Bebop. If you " +
                "do, you lose X life.", "2", "1"),
            Card("Behemoth of Vault 0", "{6}", "Artifact Creature — Robot",
                "Trample\nWhen this creature enters, you get {E}{E}{E}{E} (four energy counters).\nWhen this creature dies, you may pay an amount of {E} " +
                "equal to target nonland permanent's mana value. When you do, destroy that permanent.", "6", "6"),
            Card("Belladonna Took", "{1}{W}", "Legendary Creature — Halfling Citizen",
                "Whenever a token you control enters, you gain 1 life if this is the first time this ability has resolved this turn. If it's the second time, draw " +
                "a card. If it's the third time, put a +1/+1 counter on each creature you control.", "2", "2"),
            Card("Bello, Bard of the Brambles", "{1}{R}{G}", "Legendary Creature — Raccoon Bard",
                "During your turn, each non-Equipment artifact and non-Aura enchantment you control with mana value 4 or greater is a 4/4 Elemental creature " +
                "in addition to its other types and has indestructible, haste, and \"Whenever this creature deals combat damage to a player, draw a card.\"", "3", "3"),
            Card("Belt of Giant Strength", "{1}{G}", "Artifact — Equipment",
                "Equipped creature has base power and toughness 10/10.\nEquip {10}. This ability costs {X} less to activate, where X is the power of the creature " +
                "it targets."),
            Card("Bender's Waterskin", "{3}", "Artifact",
                "Untap this artifact during each other player's untap step.\n{T}: Add one mana of any color."),
            Card("Benefactor's Draught", "{1}{G}", "Instant",
                "Untap all creatures. Until end of turn, whenever a creature an opponent controls blocks, draw a card.\nDraw a card."),
            Card("Benevolent Blessing", "{1}{W}", "Enchantment — Aura",
                "Flash\nEnchant creature\nAs this Aura enters, choose a color.\nEnchanted creature has protection from the chosen color. This effect doesn't " +
                "remove Auras and Equipment you control that are already attached to it."),
            Card("Berserk", "{G}", "Instant",
                "Cast this spell only before the combat damage step.\nTarget creature gains trample and gets +X/+0 until end of turn, where X is its power. At the " +
                "beginning of the next end step, destroy that creature if it attacked this turn."),
            Card("Berta, Wise Extrapolator", "{2}{G}{U}", "Legendary Creature — Frog Druid",
                "Increment (Whenever you cast a spell, if the amount of mana you spent is greater than this creature's power or toughness, put a +1/+1 counter on " +
                "this creature.)\nWhenever one or more +1/+1 counters are put on Berta, add one mana of any color.\n{X}, {T}: Create a 0/0 green and blue Fractal " +
                "creature token and put X +1/+1 counters on it.", "1", "4"),
            Card("Beseech the Mirror", "{1}{B}{B}{B}", "Sorcery",
                "Bargain (You may sacrifice an artifact, enchantment, or token as you cast this spell.)\nSearch your library for a card, exile it face down, then " +
                "shuffle. If this spell was bargained, you may cast the exiled card without paying its mana cost if that spell's mana value is 4 or less. Put the " +
                "exiled card into your hand if it wasn't cast this way."),
            Card("Bident of Thassa", "{2}{U}{U}", "Legendary Enchantment Artifact",
                "Whenever a creature you control deals combat damage to a player, you may draw a card.\n{1}{U}, {T}: Creatures your opponents control attack this " +
                "turn if able."),
            Card("Bifur, Melodic Rider", "{4}{R/W}{R/W}", "Legendary Creature — Dwarf Bard",
                "Storied (If you control three or more artifacts, legendaries, and/or Sagas, you have an enduring story for the rest of the game.)\nWhenever Bifur " +
                "enters or attacks, put a +1/+1 counter on target creature.\nAs long as you have an enduring story, if a triggered ability of a Dwarf you control " +
                "triggers, that ability triggers an additional time.", "4", "5"),
            Card("Big Game Hunter", "{1}{B}{B}", "Creature — Human Rebel Assassin",
                "When this creature enters, destroy target creature with power 4 or greater. It can't be regenerated.\nMadness {B} (If you discard this card, " +
                "discard it into exile. When you do, cast it for its madness cost or put it into your graveyard.)", "1", "1"),
            Card("Bilbo, Fellow Conspirator", "{2}{G}", "Legendary Creature — Halfling Citizen",
                "If you would create a Food token, instead create a Food token and a Treasure token.", "2", "3"),
            Card("Bill the Pony", "{3}{W}", "Legendary Creature — Horse",
                "When Bill the Pony enters, create two Food tokens. (They're artifacts with \"{2}, {T}, Sacrifice this token: You gain 3 " +
                "life.\")\nSacrifice a Food: Until end of turn, target creature you control assigns combat damage equal to its toughness rather than its " +
                "power.", "1", "4"),
            Card("Biophagus", "{1}{G}", "Creature — Human Tyranid Wizard",
                "Genomic Enhancement — {T}: Add one mana of any color. If this mana is spent to cast a creature spell, that creature enters with an additional " +
                "+1/+1 counter on it.", "1", "3"),
            Card("Biorhythm", "{6}{G}{G}", "Sorcery",
                "Each player's life total becomes the number of creatures they control."),
            Card("Birth of the Imperium", "{2}{W}{U}{B}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Create a 2/2 white Astartes Warrior creature token " +
                "with vigilance for each opponent you have.\nII — Each opponent sacrifices a creature of their choice.\nIII — Draw two cards for each opponent who " +
                "controls fewer creatures than you."),
            Card("Birthing Ritual", "{1}{G}", "Enchantment",
                "At the beginning of your end step, if you control a creature, look at the top seven cards of your library. Then you may sacrifice a creature. If " +
                "you do, you may put a creature card with mana value X or less from among those cards onto the battlefield, where X is 1 plus the sacrificed " +
                "creature's mana value. Put the rest on the bottom of your library in a random order."),
            Card("Biting-Palm Ninja", "{2}{B}", "Creature — Human Ninja",
                "Ninjutsu {2}{B}\nThis creature enters with a menace counter on it.\nWhenever this creature deals combat damage to a player, you may remove a " +
                "menace counter from it. When you do, that player reveals their hand and you choose a nonland card from it. Exile that card.", "3", "3"),
            Card("Bitter Triumph", "{1}{B}", "Instant",
                "As an additional cost to cast this spell, discard a card or pay 3 life.\nDestroy target creature or planeswalker."),
            Card("Black Mage's Rod", "{1}{B}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +1/+0, has " +
                "\"Whenever you cast a noncreature spell, this creature deals 1 damage to each opponent,\" and is a Wizard in addition to its other types.\nEquip " +
                "{3}"),
            Card("Black Market", "{3}{B}{B}", "Enchantment",
                "Whenever a creature dies, put a charge counter on this enchantment.\nAt the beginning of your first main phase, add {B} for each charge counter on " +
                "this enchantment."),
            Card("Black Sun's Twilight", "{X}{B}", "Instant",
                "Up to one target creature gets -X/-X until end of turn. If X is 5 or more, return a creature card with mana value X or less from your graveyard " +
                "to the battlefield tapped."),
            Card("Blacksmith's Talent", "{R}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhen this Class enters, create a colorless Equipment artifact token named Sword with " +
                "\"Equipped creature gets +1/+1\" and equip {2}.\n{2}{R}: Level 2\nAt the beginning of combat on your turn, attach target Equipment you control to " +
                "up to one target creature you control.\n{3}{R}: Level 3\nDuring your turn, equipped creatures you control have double strike and haste."),
            Card("Blade of Selves", "{2}", "Artifact — Equipment",
                "Equipped creature has myriad. (Whenever it attacks, for each opponent other than defending player, you may create a token copy that's tapped and " +
                "attacking that player or a planeswalker they control. Exile the tokens at end of combat.)\nEquip {4}"),
            Card("Bladegraft Aspirant", "{2}{R}", "Creature — Phyrexian Warrior",
                "Menace\nEquipment spells you cast cost {1} less to cast.\nActivated abilities of Equipment you control that target this creature cost {1} less to " +
                "activate.", "2", "3"),
            Card("Bladehold War-Whip", "{1}{R}{W}", "Artifact — Equipment",
                "For Mirrodin! (When this Equipment enters, create a 2/2 red Rebel creature token, then attach this to it.)\nEquip abilities you activate of other " +
                "Equipment cost {1} less to activate.\nEquipped creature has double strike.\nEquip {3}{R}{W}"),
            Card("Blasphemous Edict", "{3}{B}{B}", "Sorcery",
                "You may pay {B} rather than pay this spell's mana cost if there are thirteen or more creatures on the battlefield.\nEach player sacrifices " +
                "thirteen creatures of their choice."),
            Card("Blatant Thievery", "{4}{U}{U}{U}", "Sorcery",
                "For each opponent, gain control of target permanent that player controls."),
            Card("Blazing Rootwalla", "{R}", "Creature — Lizard",
                "{R}: This creature gets +2/+0 until end of turn. Activate only once each turn.\nMadness {0} (If you discard this card, discard it into exile. " +
                "When you do, cast it for its madness cost or put it into your graveyard.)", "1", "1"),
            Card("Bleeding Effect", "{2}{W}{B}", "Enchantment",
                "At the beginning of combat on your turn, creatures you control gain flying until end of turn if a creature card in your graveyard has flying. The " +
                "same is true for first strike, double strike, deathtouch, hexproof, indestructible, lifelink, menace, reach, trample, and vigilance."),
            Card("Blight Pile", "{1}{B}", "Creature — Phyrexian",
                "Defender\n{2}{B}, {T}: Each opponent loses X life, where X is the number of creatures with defender you control.", "3", "3"),
            Card("Blightsteel Colossus", "{12}", "Artifact Creature — Phyrexian Golem",
                "Trample, infect, indestructible\nIf Blightsteel Colossus would be put into a graveyard from anywhere, reveal Blightsteel Colossus and shuffle it " +
                "into its owner's library instead.", "11", "11"),
            Card("Blightwing Bandit", "{3}{B}", "Creature — Faerie Rogue",
                "Flying, deathtouch\nWhenever you cast your first spell during each opponent's turn, look at the top card of that player's library, then exile it " +
                "face down. You may play that card for as long as it remains exiled, and mana of any type can be spent to cast it.", "2", "2"),
            Card("Blitzball", "{3}", "Artifact",
                "{T}: Add one mana of any color.\nGOOOOAAAALLL! — {T}, Sacrifice this artifact: Draw two cards. Activate only if an opponent was dealt combat " +
                "damage by a legendary creature this turn."),
            Card("Blizzard Brawl", "{G}", "Snow Sorcery",
                "Choose target creature you control and target creature you don't control. If you control three or more snow permanents, the creature you control " +
                "gets +1/+0 and gains indestructible until end of turn. Then those creatures fight each other. (Each deals damage equal to its power to the other.)"),
            Card("Blood Artist", "{1}{B}", "Creature — Vampire",
                "Whenever this creature or another creature dies, target player loses 1 life and you gain 1 life.", "0", "1"),
            Card("Blood Moon", "{2}{R}", "Enchantment",
                "Nonbasic lands are Mountains."),
            Card("Bloodchief Ascension", "{B}", "Enchantment",
                "At the beginning of each end step, if an opponent lost 2 or more life this turn, you may put a quest counter on this enchantment. (Damage causes " +
                "loss of life.)\nWhenever a card is put into an opponent's graveyard from anywhere, if this enchantment has three or more quest counters on it, you " +
                "may have that player lose 2 life. If you do, you gain 2 life."),
            Card("Bloodghast", "{B}{B}", "Creature — Vampire Spirit",
                "This creature can't block.\nThis creature has haste as long as an opponent has 10 or less life.\nLandfall — Whenever a land you control enters, " +
                "you may return this card from your graveyard to the battlefield.", "2", "1"),
            Card("Bloodletter of Aclazotz", "{1}{B}{B}{B}", "Creature — Vampire Demon",
                "Flying\nIf an opponent would lose life during your turn, they lose twice that much life instead. (Damage causes loss of life.)", "2", "4"),
            Card("Bloodroot Apothecary", "{2}{G}", "Creature — Squirrel Druid",
                "Toxic 2 (Players dealt combat damage by this creature also get two poison counters. A player with ten or more poison counters loses the " +
                "game.)\nWhen this creature enters, you and target opponent each create a Treasure token.\nWhenever an opponent sacrifices a noncreature token, " +
                "that player gets two poison counters.", "3", "3"),
            Card("Bloodthirster", "{5}{R}", "Creature — Demon",
                "Flying, trample\nWhenever this creature deals combat damage to a player, untap it. After this phase, there is an additional combat phase.\nThis " +
                "creature can't attack a player it has already attacked this turn.", "6", "6"),
            Card("Bloom Tender", "{1}{G}", "Creature — Elf Druid",
                "Vivid — {T}: For each color among permanents you control, add one mana of that color.", "1", "1"),
            Card("Blue Mage's Cane", "{2}{U}", "Artifact — Equipment",
                "Job select\nEquipped creature gets +0/+2, is a Wizard in addition to its other types, and has \"Whenever this creature attacks, exile up " +
                "to one target instant or sorcery card from defending player's graveyard. If you do, copy it. You may cast the copy by paying {3} rather " +
                "than paying its mana cost.\"\nSpirit of the Whalaqee — Equip {2}"),
            Card("Blue Sun's Twilight", "{X}{U}{U}", "Sorcery",
                "Gain control of target creature with mana value X or less. If X is 5 or more, create a token that's a copy of that creature."),
            Card("Body Double", "{4}{U}", "Creature — Shapeshifter",
                "You may have this creature enter as a copy of any creature card in a graveyard.", "0", "0"),
            Card("Body Launderer", "{2}{B}{B}", "Creature — Ogre Rogue",
                "Deathtouch\nWhenever another nontoken creature you control dies, this creature connives.\nWhen this creature dies, return another target " +
                "non-Rogue creature card with equal or lesser power from your graveyard to the battlefield.", "3", "3"),
            Card("Boggart Mischief", "{2}{B}", "Kindred Enchantment — Goblin",
                "When this enchantment enters, you may blight 1. If you do, create two 1/1 black and red Goblin creature tokens. (To blight 1, put a -1/-1 counter " +
                "on a creature you control.)\nWhenever a Goblin creature you control dies, each opponent loses 1 life and you gain 1 life."),
            Card("Bolas's Citadel", "{3}{B}{B}{B}", "Legendary Artifact",
                "You may look at the top card of your library any time.\nYou may play lands and cast spells from the top of your library. If you cast a spell this " +
                "way, pay life equal to its mana value rather than pay its mana cost.\n{T}, Sacrifice ten nonland permanents: Each opponent loses 10 life."),
            Card("Bolt Bend", "{3}{R}", "Instant",
                "This spell costs {3} less to cast if you control a creature with power 4 or greater.\nChange the target of target spell or ability with a single " +
                "target."),
            Card("Bonder's Ornament", "{3}", "Artifact",
                "{T}: Add one mana of any color.\n{4}, {T}: Each player who controls a permanent named Bonder's Ornament draws a card."),
            Card("Bone Devourer", "{3}{B}", "Creature — Dragon",
                "Flash\nFlying\nThis creature enters with a number of +1/+1 counters on it equal to the number of creatures that died this turn.\nWhen this " +
                "creature dies, you draw X cards and you lose X life, where X is the number of +1/+1 counters on it.", "2", "2"),
            Card("Bone Miser", "{4}{B}", "Creature — Zombie Wizard",
                "Whenever you discard a creature card, create a 2/2 black Zombie creature token.\nWhenever you discard a land card, add {B}{B}.\nWhenever you " +
                "discard a noncreature, nonland card, draw a card.", "4", "4"),
            Card("Boneyard Lurker", "{2}{B}{G}", "Creature — Nightmare Beast",
                "Mutate {2}{B/G}{B/G} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nWhenever this creature mutates, return target permanent card from your graveyard to your hand.", "4", "4"),
            Card("Boomerang Basics", "{U}", "Sorcery — Lesson",
                "Return target nonland permanent to its owner's hand. If you controlled that permanent, draw a card."),
            Card("Boommobile", "{2}{R}{R}", "Artifact — Vehicle",
                "When this Vehicle enters, add four mana of any one color. Spend this mana only to activate abilities.\nExhaust — {X}{2}{R}: This Vehicle " +
                "deals X damage to any target. Put a +1/+1 counter on this Vehicle. (Activate each exhaust ability only once.)\nCrew 2", "5", "5"),
            Card("Boompile", "{4}", "Artifact",
                "{T}: Flip a coin. If you win the flip, destroy all nonland permanents."),
            Card("Boon-Bringer Valkyrie", "{3}{W}{W}", "Creature — Angel Warrior",
                "Backup 1 (When this creature enters, put a +1/+1 counter on target creature. If that's another creature, it gains the following abilities until " +
                "end of turn.)\nFlying, first strike, lifelink", "4", "4"),
            Card("Borne Upon a Wind", "{1}{U}", "Instant",
                "You may cast spells this turn as though they had flash.\nDraw a card."),
            Card("Borrowing 100,000 Arrows", "{2}{U}", "Sorcery",
                "Draw a card for each tapped creature target opponent controls."),
            Card("Boseiju, Who Endures", "", "Legendary Land",
                "{T}: Add {G}.\nChannel — {1}{G}, Discard this card: Destroy target artifact, enchantment, or nonbasic land an opponent controls. That player may " +
                "search their library for a land card with a basic land type, put it onto the battlefield, then shuffle. This ability costs {1} less to activate " +
                "for each legendary creature you control."),
            Card("Boseiju, Who Shelters All", "", "Legendary Land",
                "Boseiju enters tapped.\n{T}, Pay 2 life: Add {C}. If that mana is spent on an instant or sorcery spell, that spell can't be countered."),
            Card("Boss's Chauffeur", "{4}{W}", "Creature — Elf Citizen",
                "This creature enters with a number of +1/+1 counters on it equal to one plus the number of other creatures you control.\nAlliance — Whenever " +
                "another creature you control enters, put a +1/+1 counter on this creature.\nWhen this creature dies, create a 1/1 green and white Citizen " +
                "creature token for each +1/+1 counter on it.", "0", "0"),
            Card("Botanical Brawler", "{G}{W}", "Creature — Elemental Warrior",
                "Trample\nThis creature enters with two +1/+1 counters on it.\nWhenever one or more +1/+1 counters are put on another permanent you control, if " +
                "it's the first time +1/+1 counters have been put on that permanent this turn, put a +1/+1 counter on this creature.", "0", "0"),
            Card("Bottle-Cap Blast", "{4}{R}", "Instant",
                "Improvise (Your artifacts can help cast this spell. Each artifact you tap after you're done activating mana abilities pays for {1}.)\nBottle-Cap " +
                "Blast deals 5 damage to any target. If excess damage was dealt to a permanent this way, create that many tapped Treasure tokens. (They're " +
                "artifacts with \"{T}, Sacrifice this token: Add one mana of any color.\")"),
            Card("Bounty Board", "{3}", "Artifact",
                "{T}: Add one mana of any color.\n{1}, {T}: Put a bounty counter on target creature. Activate only as a sorcery.\nWhenever a creature with a " +
                "bounty counter on it dies, each of its controller's opponents draws a card and gains 2 life."),
            Card("Bounty of Skemfar", "{2}{G}", "Sorcery",
                "Reveal the top six cards of your library. You may put up to one land card from among them onto the battlefield tapped and up to one Elf card from " +
                "among them into your hand. Put the rest on the bottom of your library in a random order."),
            Card("Braid of Fire", "{1}{R}", "Enchantment",
                "Cumulative upkeep—Add {R}. (At the beginning of your upkeep, put an age counter on this permanent, then sacrifice it unless you pay its upkeep " +
                "cost for each age counter on it.)"),
            Card("Braids, Arisen Nightmare", "{1}{B}{B}", "Legendary Creature — Nightmare",
                "At the beginning of your end step, you may sacrifice an artifact, creature, enchantment, land, or planeswalker. If you do, each opponent may " +
                "sacrifice a permanent of their choice that shares a card type with it. For each opponent who doesn't, that player loses 2 life and you draw a " +
                "card.", "3", "3"),
            Card("Braids, Conjurer Adept", "{2}{U}{U}", "Legendary Creature — Human Wizard",
                "At the beginning of each player's upkeep, that player may put an artifact, creature, or land card from their hand onto the battlefield.", "2", "2"),
            Card("Brain Freeze", "{1}{U}", "Instant",
                "Target player mills three cards.\nStorm (When you cast this spell, copy it for each spell cast before it this turn. You may choose new targets for " +
                "the copies.)"),
            Card("Brainstealer Dragon", "{5}{B}{B}", "Creature — Dragon Horror",
                "Flying\nAt the beginning of your end step, exile the top card of each opponent's library. You may play those cards for as long as they remain " +
                "exiled. If you cast a spell this way, you may spend mana as though it were mana of any color to cast it.\nWhenever a nonland permanent an " +
                "opponent owns enters the battlefield under your control, they lose life equal to its mana value.", "6", "6"),
            Card("Brallin, Skyshark Rider", "{3}{R}", "Legendary Creature — Human Shaman",
                "Partner with Shabraz, the Skyshark (When this creature enters, target player may put Shabraz into their hand from their library, then " +
                "shuffle.)\nWhenever you discard a card, put a +1/+1 counter on Brallin and it deals 1 damage to each opponent.\n{R}: Target Shark gains trample " +
                "until end of turn.", "3", "3"),
            Card("Branch of Vitu-Ghazi", "", "Land",
                "{T}: Add {C}.\nDisguise {3} (You may cast this card face down for {3} as a 2/2 creature with ward {2}. Turn it face up any time for its disguise " +
                "cost.)\nWhen this land is turned face up, add two mana of any one color. Until end of turn, you don't lose this mana as steps and phases end."),
            Card("Brash Taunter", "{4}{R}", "Creature — Goblin",
                "Indestructible\nWhenever this creature is dealt damage, it deals that much damage to target opponent.\n{2}{R}, {T}: This creature fights another " +
                "target creature.", "1", "1"),
            Card("Brass Squire", "{3}", "Artifact Creature — Myr",
                "{T}: Attach target Equipment you control to target creature you control.", "1", "3"),
            Card("Brave the Elements", "{W}", "Instant",
                "Choose a color. White creatures you control gain protection from the chosen color until end of turn."),
            Card("Brave the Sands", "{1}{W}", "Enchantment",
                "Creatures you control have vigilance.\nEach creature you control can block an additional creature each combat."),
            Card("Brazen Dwarf", "{1}{R}", "Creature — Dwarf Shaman",
                "Whenever you roll one or more dice, this creature deals 1 damage to each opponent.", "1", "3"),
            Card("Breach the Multiverse", "{5}{B}{B}", "Sorcery",
                "Each player mills ten cards. For each player, choose a creature or planeswalker card in that player's graveyard. Put those cards onto the " +
                "battlefield under your control. Then each creature you control becomes a Phyrexian in addition to its other types."),
            Card("Breaching Dragonstorm", "{4}{R}", "Enchantment",
                "When this enchantment enters, exile cards from the top of your library until you exile a nonland card. You may cast it without paying its mana " +
                "cost if that spell's mana value is 8 or less. If you don't, put that card into your hand.\nWhen a Dragon you control enters, return this " +
                "enchantment to its owner's hand."),
            Card("Break Down", "{2}{G}", "Instant",
                "Destroy target artifact or enchantment. Create a Junk token. (It's an artifact with \"{T}, Sacrifice this token: Exile the top card of your " +
                "library. You may play that card this turn. Activate only as a sorcery.\")"),
            Card("Breakthrough", "{X}{U}", "Sorcery",
                "Draw four cards, then choose X cards in your hand and discard the rest."),
            Card("Breathe Your Last", "{1}{B}{B}", "Instant",
                "Destroy target creature or planeswalker. You gain 1 life for each of its colors."),
            Card("Breathkeeper Seraph", "{4}{W}{W}", "Creature — Angel",
                "Flying, soulbond (You may pair this creature with another unpaired creature when either enters. They remain paired for as long as you control " +
                "both of them.)\nAs long as Breathkeeper Seraph is paired with another creature, each of those creatures has \"When this creature dies, you may " +
                "return it to the battlefield under its owner's control at the beginning of your next upkeep.\"", "4", "4"),
            Card("Breena, the Demagogue", "{1}{W}{B}", "Legendary Creature — Bird Warlock",
                "Flying\nWhenever a player attacks one of your opponents, if that opponent has more life than another of your opponents, that attacking player " +
                "draws a card and you put two +1/+1 counters on a creature you control.", "1", "3"),
            Card("Bribery", "{3}{U}{U}", "Sorcery",
                "Search target opponent's library for a creature card and put that card onto the battlefield under your control. Then that player shuffles."),
            Card("Brighthearth Banneret", "{1}{R}", "Creature — Elemental Warrior",
                "Elemental spells and Warrior spells you cast cost {1} less to cast.\nReinforce 1—{1}{R} ({1}{R}, Discard this card: Put a +1/+1 counter on target " +
                "creature.)", "1", "1"),
            Card("Brimaz, Blight of Oreskos", "{2}{W}{B}", "Legendary Creature — Phyrexian Cat",
                "Whenever you cast a Phyrexian creature or artifact creature spell, incubate X, where X is that spell's mana value. (Create an Incubator " +
                "token with X +1/+1 counters on it and \"{2}: Transform this token.\" It transforms into a 0/0 Phyrexian artifact creature.)\nAt the " +
                "beginning of each end step, if a Phyrexian died under your control this turn, proliferate.", "3", "4"),
            Card("Brimaz, King of Oreskos", "{1}{W}{W}", "Legendary Creature — Cat Soldier",
                "Vigilance\nWhenever Brimaz attacks, create a 1/1 white Cat Soldier creature token with vigilance that's attacking.\nWhenever Brimaz blocks a " +
                "creature, create a 1/1 white Cat Soldier creature token with vigilance that's blocking that creature.", "3", "4"),
            Card("Brineborn Cutthroat", "{1}{U}", "Creature — Merfolk Pirate",
                "Flash (You may cast this spell any time you could cast an instant.)\nWhenever you cast a spell during an opponent's turn, put a +1/+1 counter on " +
                "this creature.", "2", "1"),
            Card("Bristly Bill, Spine Sower", "{1}{G}", "Legendary Creature — Plant Druid",
                "Landfall — Whenever a land you control enters, put a +1/+1 counter on target creature.\n{3}{G}{G}: Double the number of +1/+1 counters on each " +
                "creature you control.", "2", "2"),
            Card("Brokers Ascendancy", "{G}{W}{U}", "Enchantment",
                "At the beginning of your end step, put a +1/+1 counter on each creature you control and a loyalty counter on each planeswalker you control."),
            Card("Brokkos, Apex of Forever", "{2}{B}{G}{U}", "Legendary Creature — Nightmare Beast Elemental",
                "Mutate {2}{U/B}{G}{G} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nTrample\nYou may cast this card from your graveyard using its mutate ability.", "6", "6"),
            Card("Broodcaller Scourge", "{5}{G}{G}", "Creature — Dragon",
                "Flying\nWhenever one or more Dragons you control deal combat damage to a player, you may put a permanent card with mana value less than or equal " +
                "to that damage from your hand onto the battlefield.", "5", "7"),
            Card("Broodhatch Nantuko", "{1}{G}", "Creature — Insect Druid",
                "Whenever this creature is dealt damage, you may create that many 1/1 green Insect creature tokens.\nMorph {2}{G} (You may cast this card face " +
                "down as a 2/2 creature for {3}. Turn it face up any time for its morph cost.)", "1", "1"),
            Card("Broodlord", "{X}{3}{G}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nBrood Telepathy — When this creature " +
                "enters, distribute X +1/+1 counters among any number of other target creatures you control.", "3", "3"),
            Card("Brotherhood Regalia", "{2}", "Artifact — Equipment",
                "Equipped creature has ward {2}, is an Assassin in addition to its other types, and can't be blocked.\nEquip legendary creature {1}\nEquip {3} " +
                "({3}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Brotherhood Scribe", "{1}{W}", "Creature — Human Artificer",
                "Metalcraft — {T}: You get {E} (an energy counter). Activate only if you control three or more artifacts.\nWhenever you get one or more {E} during " +
                "your turn, creatures you control get +1/+1 until end of turn.", "1", "3"),
            Card("Brotherhood's End", "{1}{R}{R}", "Sorcery",
                "Choose one —\n• Brotherhood's End deals 3 damage to each creature and each planeswalker.\n• Destroy all artifacts with mana value 3 or less."),
            Card("Brought Back", "{W}{W}", "Instant",
                "Choose up to two target permanent cards in your graveyard that were put there from the battlefield this turn. Return them to the battlefield " +
                "tapped."),
            Card("Browbeat", "{2}{R}", "Sorcery",
                "Any player may have Browbeat deal 5 damage to them. If no one does, target player draws three cards."),
            Card("Brudiclad, Telchor Engineer", "{4}{U}{R}", "Legendary Artifact Creature — Phyrexian Artificer",
                "Creature tokens you control have haste.\nAt the beginning of combat on your turn, create a 2/1 blue Phyrexian Myr artifact creature token. Then " +
                "you may choose a token you control. If you do, each other token you control becomes a copy of that token.", "4", "4"),
            Card("Bruenor Battlehammer", "{2}{R}{W}", "Legendary Creature — Dwarf Warrior",
                "Each creature you control gets +2/+0 for each Equipment attached to it.\nYou may pay {0} rather than pay the equip cost of the first equip " +
                "ability you activate each turn.", "5", "3"),
            Card("Bruna, the Fading Light", "{5}{W}{W}", "Legendary Creature — Angel Horror",
                "When you cast this spell, you may return target Angel or Human creature card from your graveyard to the battlefield.\nFlying, " +
                "vigilance\n(Melds with Gisela, the Broken Blade.)", "5", "7"),
            Card("Bruvac the Grandiloquent", "{2}{U}", "Legendary Creature — Human Advisor",
                "If an opponent would mill one or more cards, they mill twice that many cards instead. (To mill a card, a player puts the top card of their " +
                "library into their graveyard.)", "1", "4"),
            Card("Bulwark Ox", "{1}{W}", "Creature — Ox Mount",
                "Whenever this creature attacks while saddled, put a +1/+1 counter on target creature.\nSacrifice this creature: Creatures you control with " +
                "counters on them gain hexproof and indestructible until end of turn.\nSaddle 1 (Tap any number of other creatures you control with total power 1 " +
                "or more: This Mount becomes saddled until end of turn. Saddle only as a sorcery.)", "2", "2"),
            Card("Burakos, Party Leader", "{3}{B}", "Legendary Creature — Orc",
                "Burakos is also a Cleric, Rogue, Warrior, and Wizard.\nWhenever Burakos attacks, defending player loses X life and you create X Treasure tokens, " +
                "where X is the number of creatures in your party.\nChoose a Background (You can have a Background as a second commander.)", "2", "4"),
            Card("Burgeoning", "{G}", "Enchantment",
                "Whenever an opponent plays a land, you may put a land card from your hand onto the battlefield."),
            Card("Burn Down the House", "{3}{R}{R}", "Sorcery",
                "Choose one —\n• Burn Down the House deals 5 damage to each creature and each planeswalker.\n• Create three 1/1 red Devil creature tokens with " +
                "\"When this token dies, it deals 1 damage to any target.\" They gain haste until end of turn."),
            Card("Burst Lightning", "{R}", "Instant",
                "Kicker {4} (You may pay an additional {4} as you cast this spell.)\nBurst Lightning deals 2 damage to any target. If this spell was kicked, it " +
                "deals 4 damage instead."),
            Card("Buster Sword", "{3}", "Artifact — Equipment",
                "Equipped creature gets +3/+2.\nWhenever equipped creature deals combat damage to a player, draw a card, then you may cast a spell from your hand " +
                "with mana value less than or equal to that damage without paying its mana cost.\nEquip {2}"),
            Card("By Invitation Only", "{3}{W}{W}", "Sorcery",
                "Choose a number between 0 and 13. Each player sacrifices that many creatures of their choice."),
            Card("Cabal Ritual", "{1}{B}", "Instant",
                "Add {B}{B}{B}.\nThreshold — Add {B}{B}{B}{B}{B} instead if there are seven or more cards in your graveyard."),
            Card("Cabaretti Courtyard", "", "Land",
                "When this land enters, sacrifice it. When you do, search your library for a basic Mountain, Forest, or Plains card, put it onto the battlefield " +
                "tapped, then shuffle and you gain 1 life."),
            Card("Caesar, Legion's Emperor", "{1}{R}{W}{B}", "Legendary Creature — Human Soldier",
                "Whenever you attack, you may sacrifice another creature. When you do, choose two —\n• Create two 1/1 red and white Soldier creature tokens with " +
                "haste that are tapped and attacking.\n• You draw a card and you lose 1 life.\n• Caesar deals damage equal to the number of creature tokens you " +
                "control to target opponent.", "4", "4"),
            Card("Caged Sun", "{6}", "Artifact",
                "As this artifact enters, choose a color.\nCreatures you control of the chosen color get +1/+1.\nWhenever a land's ability causes you to add one or " +
                "more mana of the chosen color, add an additional one mana of that color."),
            Card("Cait Sith, Fortune Teller", "{3}{R}", "Legendary Artifact Creature — Cat Moogle",
                "Lucky Slots — At the beginning of combat on your turn, scry 1, then exile the top card of your library. You may play that card this turn. " +
                "When you exile a card this way, target creature you control gets +X/+0 until end of turn, where X is that card's mana value.", "3", "3"),
            Card("Calix, Guided by Fate", "{1}{G}{W}", "Legendary Enchantment Creature — Human Druid",
                "Constellation — Whenever Calix or another enchantment you control enters, put a +1/+1 counter on target creature.\nWhenever Calix or an enchanted " +
                "creature you control deals combat damage to a player, you may create a token that's a copy of a nonlegendary enchantment you control. Do this " +
                "only once each turn.", "2", "2"),
            Card("Call Forth the Tempest", "{5}{R}{R}{R}", "Sorcery",
                "Cascade, cascade (When you cast this spell, exile cards from the top of your library until you exile a nonland card that costs less. You may cast " +
                "it without paying its mana cost. Put the exiled cards on the bottom of your library in a random order. Then do it again.)\nCall Forth the Tempest " +
                "deals damage to each creature your opponents control equal to the total mana value of other spells you've cast this turn."),
            Card("Call of the Death-Dweller", "{2}{B}", "Sorcery",
                "Return up to two target creature cards with total mana value 3 or less from your graveyard to the battlefield. Put a deathtouch counter " +
                "on either of them. Then put a menace counter on either of them."),
            Card("Call of the Ring", "{1}{B}", "Enchantment",
                "At the beginning of your upkeep, the Ring tempts you.\nWhenever you choose a creature as your Ring-bearer, you may pay 2 life. If you do, draw a " +
                "card."),
            Card("Call the Coppercoats", "{2}{W}", "Instant",
                "Strive — This spell costs {1}{W} more to cast for each target beyond the first.\nChoose any number of target opponents. Create X 1/1 white Human " +
                "Soldier creature tokens, where X is the number of creatures those opponents control."),
            Card("Call to the Netherworld", "{B}", "Sorcery",
                "Return target black creature card from your graveyard to your hand.\nMadness {0} (If you discard this card, discard it into exile. When you do, " +
                "cast it for its madness cost or put it into your graveyard.)"),
            Card("Callaphe, Beloved of the Sea", "{1}{U}{U}", "Legendary Enchantment Creature — Demigod",
                "Callaphe's power is equal to your devotion to blue. (Each {U} in the mana costs of permanents you control counts toward your devotion to " +
                "blue.)\nCreatures and enchantments you control have \"Spells your opponents cast that target this permanent cost {1} more to cast.\"", "*", "3"),
            Card("Callidus Assassin", "{4}{U}{B}", "Creature — Human Shapeshifter Assassin",
                "Flash\nPolymorphine — You may have this creature enter tapped as a copy of any creature on the battlefield, except it has \"When this creature " +
                "enters, destroy up to one other target creature with the same name as this creature.\"", "3", "3"),
            Card("Camellia, the Seedmiser", "{1}{B}{G}", "Legendary Creature — Squirrel Warlock",
                "Menace\nOther Squirrels you control have menace.\nWhenever you sacrifice one or more Foods, create a 1/1 green Squirrel creature token.\n{2}, " +
                "Forage: Put a +1/+1 counter on each other Squirrel you control. (To forage, exile three cards from your graveyard or sacrifice a Food.)", "3", "3"),
            Card("Candlekeep Inspiration", "{4}{U}", "Sorcery",
                "Until end of turn, creatures you control have base power and toughness X/X, where X is the number of cards you own in exile and in your " +
                "graveyard that are instant cards, are sorcery cards, and/or have an Adventure."),
            Card("Cankerbloom", "{1}{G}", "Creature — Phyrexian Fungus",
                "{1}, Sacrifice this creature: Choose one —\n• Destroy target artifact.\n• Destroy target enchantment.\n• Proliferate. (Choose any number of " +
                "permanents and/or players, then give each another counter of each kind already there.)", "3", "2"),
            Card("Canoptek Scarab Swarm", "{4}", "Artifact Creature — Insect",
                "Flying\nFeeder Mandibles — When this creature enters, exile target player's graveyard. For each artifact or land card exiled this way, create a " +
                "1/1 colorless Insect artifact creature token with flying.", "1", "1"),
            Card("Canoptek Spyder", "{5}", "Artifact Creature — Spider",
                "Flying\nFabricator Claw Array — Whenever another nontoken artifact creature or Vehicle you control enters, draw a card.", "4", "4"),
            Card("Canopy Cover", "{1}{G}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature can't be blocked except by creatures with flying or reach.\nEnchanted creature can't be the target of spells " +
                "or abilities your opponents control."),
            Card("Canopy Gargantuan", "{5}{G}{G}", "Creature — Dragon",
                "Flying, ward {2}\nAt the beginning of your upkeep, put a number of +1/+1 counters on each other creature you control equal to that creature's " +
                "toughness.", "7", "7"),
            Card("Capital Punishment", "{4}{B}{B}", "Sorcery",
                "Council's dilemma — Starting with you, each player votes for death or taxes. Each opponent sacrifices a creature of their choice for each death " +
                "vote and discards a card for each taxes vote."),
            Card("Captain America, Living Legend", "{1}{W}{U}", "Legendary Creature — Human Soldier Hero",
                "Vigilance\nWhenever a creature you control becomes tapped during your turn, if it's the first time that creature has become tapped this turn, " +
                "untap it.", "3", "4"),
            Card("Captain America, Super-Soldier", "{1}{W}{W}", "Legendary Creature — Human Soldier Hero",
                "First strike\nCaptain America enters with a shield counter on him. (If he would be dealt damage or destroyed, remove a shield counter " +
                "from him instead.)\nAs long as Captain America has a shield counter on him, you and other Heroes you control have hexproof.", "3", "2"),
            Card("Captain Howler, Sea Scourge", "{2}{U}{R}", "Legendary Creature — Shark Pirate",
                "Ward—{2}, Pay 2 life.\nWhenever you discard one or more cards, target creature gets +2/+0 until end of turn for each card discarded this way. " +
                "Whenever that creature deals combat damage to a player this turn, you draw a card.", "5", "4"),
            Card("Captain N'ghathrod", "{3}{U}{B}", "Legendary Creature — Horror Pirate",
                "Horrors you control have menace.\nWhenever a Horror you control deals combat damage to a player, that player mills that many cards.\nAt " +
                "the beginning of your end step, choose target artifact or creature card in an opponent's graveyard that was put there from their library " +
                "this turn. Put it onto the battlefield under your control.", "3", "6"),
            Card("Caretaker's Talent", "{2}{W}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhenever one or more tokens you control enter, draw a card. This ability triggers only " +
                "once each turn.\n{W}: Level 2\nWhen this Class becomes level 2, create a token that's a copy of target token you control.\n{3}{W}: Level " +
                "3\nCreature tokens you control get +2/+2."),
            Card("Carmen, Cruel Skymarcher", "{3}{W}{B}", "Legendary Creature — Vampire Soldier",
                "Flying\nWhenever a player sacrifices a permanent, put a +1/+1 counter on Carmen and you gain 1 life.\nWhenever Carmen attacks, return up to one " +
                "target permanent card with mana value less than or equal to Carmen's power from your graveyard to the battlefield.", "2", "2"),
            Card("Carnage, Crimson Chaos", "{2}{B}{R}", "Legendary Creature — Symbiote Villain",
                "Trample\nWhen Carnage enters, return target creature card with mana value 3 or less from your graveyard to the battlefield. It gains \"This " +
                "creature attacks each combat if able\" and \"When this creature deals combat damage to a player, sacrifice it.\"\nMayhem {B}{R}", "4", "3"),
            Card("Carnelian Orb of Dragonkind", "{2}{R}", "Artifact",
                "{T}: Add {R}. If that mana is spent on a Dragon creature spell, it gains haste until end of turn."),
            Card("Carpet of Flowers", "{G}", "Enchantment",
                "At the beginning of each of your main phases, if you haven't added mana with this ability this turn, you may add X mana of any one color, where X " +
                "is the number of Islands target opponent controls."),
            Card("Carrot Cake", "{1}{W}", "Artifact — Food",
                "When this artifact enters and when you sacrifice it, create a 1/1 white Rabbit creature token and scry 1. (Look at the top card of your library. " +
                "You may put that card on the bottom.)\n{2}, {T}, Sacrifice this artifact: You gain 3 life."),
            Card("Cartouche of Strength", "{2}{G}", "Enchantment — Aura Cartouche",
                "Enchant creature you control\nWhen this Aura enters, you may have enchanted creature fight target creature an opponent controls. (Each deals " +
                "damage equal to its power to the other.)\nEnchanted creature gets +1/+1 and has trample."),
            Card("Case of the Locked Hothouse", "{3}{G}", "Enchantment — Case",
                "You may play an additional land on each of your turns.\nTo solve — You control seven or more lands. (If unsolved, solve at the beginning of your " +
                "end step.)\nSolved — You may look at the top card of your library any time, and you may play lands and cast creature and enchantment spells from " +
                "the top of your library."),
            Card("Case of the Ransacked Lab", "{2}{U}", "Enchantment — Case",
                "Instant and sorcery spells you cast cost {1} less to cast.\nTo solve — You've cast four or more instant and sorcery spells this turn. (If " +
                "unsolved, solve at the beginning of your end step.)\nSolved — Whenever you cast an instant or sorcery spell, draw a card."),
            Card("Case of the Shifting Visage", "{1}{U}{U}", "Enchantment — Case",
                "At the beginning of your upkeep, surveil 1.\nTo solve — There are fifteen or more cards in your graveyard. (If unsolved, solve at the beginning " +
                "of your end step.)\nSolved — Whenever you cast a nonlegendary creature spell, copy that spell. (The copy becomes a token.)"),
            Card("Case of the Stashed Skeleton", "{1}{B}", "Enchantment — Case",
                "When this Case enters, create a 2/1 black Skeleton creature token and suspect it. (It has menace and can't block.)\nTo solve — You control no " +
                "suspected Skeletons. (If unsolved, solve at the beginning of your end step.)\nSolved — {1}{B}, Sacrifice this Case: Search your library for a " +
                "card, put it into your hand, then shuffle. Activate only as a sorcery."),
            Card("Cast into the Fire", "{1}{R}", "Instant",
                "Choose one —\n• Cast into the Fire deals 1 damage to each of up to two target creatures.\n• Exile target artifact."),
            Card("Castle Garenbrig", "", "Land",
                "This land enters tapped unless you control a Forest.\n{T}: Add {G}.\n{2}{G}{G}, {T}: Add six {G}. Spend this mana only to cast creature spells or " +
                "activate abilities of creatures."),
            Card("Cat Collector", "{2}{W}", "Creature — Human Citizen",
                "When this creature enters, create a Food token. (It's an artifact with \"{2}, {T}, Sacrifice this token: You gain 3 life.\")\nWhenever you " +
                "gain life for the first time during each of your turns, create a 1/1 white Cat creature token.", "3", "2"),
            Card("Cathartic Pyre", "{1}{R}", "Instant",
                "Choose one —\n• Cathartic Pyre deals 3 damage to target creature or planeswalker.\n• Discard up to two cards, then draw that many cards."),
            Card("Cauldron of Souls", "{5}", "Artifact",
                "{T}: Choose any number of target creatures. Each of those creatures gains persist until end of turn. (When it dies, if it had no -1/-1 counters " +
                "on it, return it to the battlefield under its owner's control with a -1/-1 counter on it.)"),
            Card("Caustic Bronco", "{1}{B}", "Creature — Snake Horse Mount",
                "Whenever this creature attacks, reveal the top card of your library and put it into your hand. You lose life equal to that card's mana value if " +
                "this creature isn't saddled. Otherwise, each opponent loses that much life.\nSaddle 3 (Tap any number of other creatures you control with total " +
                "power 3 or more: This Mount becomes saddled until end of turn. Saddle only as a sorcery.)", "2", "2"),
            Card("Cavalcade of Calamity", "{1}{R}", "Enchantment",
                "Whenever a creature you control with power 1 or less attacks, this enchantment deals 1 damage to the player or planeswalker that creature is " +
                "attacking."),
            Card("Cavalier of Thorns", "{2}{G}{G}{G}", "Creature — Elemental Knight",
                "Reach\nWhen this creature enters, reveal the top five cards of your library. Put a land card from among them onto the battlefield and the rest " +
                "into your graveyard.\nWhen this creature dies, you may exile it. If you do, put another target card from your graveyard on top of your library.", "5", "6"),
            Card("Cave of the Frost Dragon", "", "Land",
                "If you control two or more other lands, this land enters tapped.\n{T}: Add {W}.\n{4}{W}: This land becomes a 3/4 white Dragon creature with " +
                "flying until end of turn. It's still a land."),
            Card("Cavern Whisperer", "{4}{B}", "Creature — Nightmare",
                "Mutate {3}{B} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nMenace (This creature can't be blocked except by two or more creatures.)\nWhenever this creature " +
                "mutates, each opponent discards a card.", "4", "4"),
            Card("Caves of Chaos Adventurer", "{3}{R}", "Creature — Human Barbarian",
                "Trample\nWhen this creature enters, you take the initiative.\nWhenever this creature attacks, exile the top card of your library. If you've " +
                "completed a dungeon, you may play that card this turn without paying its mana cost. Otherwise, you may play that card this turn.", "5", "3"),
            Card("Cayth, Famed Mechanist", "{1}{U}{R}{W}", "Legendary Creature — Dwarf Artificer",
                "Fabricate 1 (When this creature enters, put a +1/+1 counter on it or create a 1/1 colorless Servo artifact creature token.)\nOther nontoken " +
                "creatures you control have fabricate 1.\n{2}, {T}: Choose one —\n• Populate.\n• Proliferate.", "3", "3"),
            Card("Cazur, Ruthless Stalker", "{3}{G}", "Legendary Creature — Human Warrior",
                "Partner with Ukkima, Stalking Shadow (When this creature enters, target player may put Ukkima into their hand from their library, then " +
                "shuffle.)\nWhenever a creature you control deals combat damage to a player, put a +1/+1 counter on that creature.", "3", "3"),
            Card("Celes, Rune Knight", "{1}{R}{W}{B}", "Legendary Creature — Human Wizard Knight",
                "When Celes enters, discard any number of cards, then draw that many cards plus one.\nWhenever one or more other creatures you control enter, if " +
                "one or more of them entered from a graveyard or was cast from a graveyard, put a +1/+1 counter on each creature you control.", "4", "4"),
            Card("Celestial Mantle", "{3}{W}{W}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +3/+3.\nWhenever enchanted creature deals combat damage to a player, double its controller's life total."),
            Card("Celestine, the Living Saint", "{4}{W}", "Legendary Creature — Human Warrior",
                "Flying, lifelink\nHealing Tears — At the beginning of your end step, return target creature card with mana value X or less from your graveyard to " +
                "the battlefield, where X is the amount of life you gained this turn.", "3", "4"),
            Card("Cemetery Gatekeeper", "{1}{R}", "Creature — Vampire",
                "First strike\nWhen this creature enters, exile a card from a graveyard.\nWhenever a player plays a land or casts a spell, if it shares a " +
                "card type with the exiled card, this creature deals 2 damage to that player.", "2", "1"),
            Card("Cephalid Facetaker", "{2}{U}", "Creature — Octopus Rogue",
                "This creature can't be blocked.\nAt the beginning of combat on your turn, you may have this creature become a copy of another target creature " +
                "until end of turn, except it's 1/4 and has \"This creature can't be blocked.\"", "1", "4"),
            Card("Chain Assassination", "{2}{B}{B}", "Instant",
                "Freerunning {1}{B} (You may cast this spell for its freerunning cost if you dealt combat damage to a player this turn with an Assassin or " +
                "commander.)\nDestroy target creature. If another creature died this turn, draw a card."),
            Card("Chain of Smog", "{1}{B}", "Sorcery",
                "Target player discards two cards. That player may copy this spell and may choose a new target for that copy."),
            Card("Chain of Vapor", "{U}", "Instant",
                "Return target nonland permanent to its owner's hand. Then that permanent's controller may sacrifice a land of their choice. If the player does, " +
                "they may copy this spell and may choose a new target for that copy."),
            Card("Chainer, Dementia Master", "{3}{B}{B}", "Legendary Creature — Human Minion",
                "All Nightmares get +1/+1.\n{B}{B}{B}, Pay 3 life: Put target creature card from a graveyard onto the battlefield under your control. That " +
                "creature is black and is a Nightmare in addition to its other creature types.\nWhen Chainer leaves the battlefield, exile all Nightmares.", "3", "3"),
            Card("Chainweb Aracnir", "{G}", "Creature — Spider",
                "Reach\nWhen this creature enters, it deals damage equal to its power to target creature with flying an opponent controls.\nEscape—{3}{G}{G}, " +
                "Exile four other cards from your graveyard. (You may cast this card from your graveyard for its escape cost.)\nThis creature escapes with three " +
                "+1/+1 counters on it.", "1", "2"),
            Card("Chakram Retriever", "{4}{U}", "Creature — Elemental Dog",
                "Partner with Chakram Slinger (When this creature enters, target player may put Chakram Slinger into their hand from their library, then " +
                "shuffle.)\nWhenever you cast a spell during your turn, untap target creature.", "2", "4"),
            Card("Chameleon, Master of Disguise", "{3}{U}", "Legendary Creature — Human Shapeshifter Villain",
                "You may have Chameleon enter as a copy of a creature you control, except his name is Chameleon, Master of Disguise.\nMayhem {2}{U} (You may cast " +
                "this card from your graveyard for {2}{U} if you discarded it this turn. Timing rules still apply.)", "2", "3"),
            Card("Champion of Lambholt", "{1}{G}{G}", "Creature — Human Warrior",
                "Creatures with power less than this creature's power can't block creatures you control.\nWhenever another creature you control enters, put a +1/+1 " +
                "counter on this creature.", "1", "1"),
            Card("Champion's Helm", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+2.\nAs long as equipped creature is legendary, it has hexproof. (It can't be the target of spells or abilities your " +
                "opponents control.)\nEquip {1}"),
            Card("Chance Encounter", "{2}{R}{R}", "Enchantment",
                "Whenever you win a coin flip, put a luck counter on this enchantment.\nAt the beginning of your upkeep, if this enchantment has ten or more luck " +
                "counters on it, you win the game."),
            Card("Chance for Glory", "{1}{R}{W}", "Instant",
                "Creatures you control gain indestructible. Take an extra turn after this one. At the beginning of that turn's end step, you lose the game."),
            Card("Chancellor of the Annex", "{4}{W}{W}{W}", "Creature — Phyrexian Angel",
                "You may reveal this card from your opening hand. If you do, when each opponent casts their first spell of the game, counter that spell " +
                "unless that player pays {1}.\nFlying\nWhenever an opponent casts a spell, counter it unless that player pays {1}.", "5", "6"),
            Card("Chandra's Ignition", "{3}{R}{R}", "Sorcery",
                "Target creature you control deals damage equal to its power to each other creature and each opponent."),
            Card("Chandra's Incinerator", "{5}{R}", "Creature — Elemental",
                "This spell costs {X} less to cast, where X is the total amount of noncombat damage dealt to your opponents this turn.\nTrample\nWhenever a source " +
                "you control deals noncombat damage to an opponent, this creature deals that much damage to target creature or planeswalker that player controls.", "6", "6"),
            Card("Chandra, Acolyte of Flame", "{1}{R}{R}", "Legendary Planeswalker — Chandra",
                "0: Put a loyalty counter on each red planeswalker you control.\n0: Create two 1/1 red Elemental creature tokens. They gain haste. Sacrifice them " +
                "at the beginning of the next end step.\n−2: You may cast target instant or sorcery card with mana value 3 or less from your graveyard. If that " +
                "spell would be put into your graveyard, exile it instead.", loyalty: 4),
            Card("Chandra, Awakened Inferno", "{4}{R}{R}", "Legendary Planeswalker — Chandra",
                "This spell can't be countered.\n+2: Each opponent gets an emblem with \"At the beginning of your upkeep, this emblem deals 1 damage to " +
                "you.\"\n−3: Chandra deals 3 damage to each non-Elemental creature.\n−X: Chandra deals X damage to target creature or planeswalker. If a permanent " +
                "dealt damage this way would die this turn, exile it instead.", loyalty: 6),
            Card("Chandra, Flameshaper", "{5}{R}{R}", "Legendary Planeswalker — Chandra",
                "+2: Add {R}{R}{R}. Exile the top three cards of your library. Choose one. You may play that card this turn.\n+1: Create a token that's a copy of " +
                "target creature you control, except it has haste and \"At the beginning of the end step, sacrifice this token.\"\n−4: Chandra deals 8 damage " +
                "divided as you choose among any number of target creatures and/or planeswalkers.", loyalty: 6),
            Card("Chandra, Hope's Beacon", "{4}{R}{R}", "Legendary Planeswalker — Chandra",
                "Whenever you cast an instant or sorcery spell, copy it. You may choose new targets for the copy. This ability triggers only once each turn.\n+2: " +
                "Add two mana in any combination of colors.\n+1: Exile the top five cards of your library. Until the end of your next turn, you may cast an " +
                "instant or sorcery spell from among those exiled cards.\n−X: Chandra deals X damage to each of up to two targets.", loyalty: 5),
            Card("Chandra, Torch of Defiance", "{2}{R}{R}", "Legendary Planeswalker — Chandra",
                "+1: Exile the top card of your library. You may cast that card. If you don't, Chandra deals 2 damage to each opponent.\n+1: Add {R}{R}.\n−3: " +
                "Chandra deals 4 damage to target creature.\n−7: You get an emblem with \"Whenever you cast a spell, this emblem deals 5 damage to any target.\"", loyalty: 4),
            Card("Change of Plans", "{X}{1}{U}", "Instant",
                "Each of X target creatures you control connive. You may have any number of them phase out. (To have a creature connive, draw a card, then " +
                "discard a card. If you discarded a nonland card, put a +1/+1 counter on that creature. Treat phased-out permanents and anything attached " +
                "to them as though they don't exist until their controller's next turn.)"),
            Card("Changing Loyalty", "{1}{B}", "Enchantment — Aura",
                "Flash\nReplicate {2} (When you cast this spell, copy it for each time you paid its replicate cost. You may choose new targets for the copies. " +
                "Copies become tokens.)\nEnchant creature\nWhen enchanted creature dies, return it to the battlefield under your control."),
            Card("Chaos Channeler", "{2}{R}{R}", "Creature — Human Shaman",
                "Wild Magic Surge — Whenever this creature attacks, roll a d20.\n1—9 | Exile the top card of your library. You may play it this turn.\n10—19 | " +
                "Exile the top two cards of your library. You may play them this turn.\n20 | Exile the top three cards of your library. You may play them this " +
                "turn.", "4", "3"),
            Card("Chaos Wand", "{3}", "Artifact",
                "{4}, {T}: Target opponent exiles cards from the top of their library until they exile an instant or sorcery card. You may cast that card without " +
                "paying its mana cost. Then put the exiled cards that weren't cast this way on the bottom of that library in a random order."),
            Card("Charismatic Conqueror", "{1}{W}", "Creature — Vampire Soldier",
                "Vigilance\nWhenever an artifact or creature an opponent controls enters untapped, they may tap that permanent. If they don't, you create a 1/1 " +
                "white Vampire creature token with lifelink.", "2", "2"),
            Card("Charix, the Raging Isle", "{2}{U}{U}", "Legendary Creature — Leviathan Crab",
                "Spells your opponents cast that target Charix cost {2} more to cast.\n{3}: Charix gets +X/-X until end of turn, where X is the number of Islands " +
                "you control.", "0", "17"),
            Card("Charmbreaker Devils", "{5}{R}", "Creature — Devil",
                "At the beginning of your upkeep, return an instant or sorcery card at random from your graveyard to your hand.\nWhenever you cast an instant or " +
                "sorcery spell, this creature gets +4/+0 until end of turn.", "4", "4"),
            Card("Chart a Course", "{1}{U}", "Sorcery",
                "Draw two cards. Then discard a card unless you attacked this turn."),
            Card("Chevill, Bane of Monsters", "{B}{G}", "Legendary Creature — Human Rogue",
                "Deathtouch\nAt the beginning of your upkeep, if your opponents control no permanents with bounty counters on them, put a bounty counter on target " +
                "creature or planeswalker an opponent controls.\nWhenever a permanent an opponent controls with a bounty counter on it dies, you gain 3 life and " +
                "draw a card.", "1", "3"),
            Card("Children of Korlis", "{W}", "Creature — Human Rebel Cleric",
                "Sacrifice this creature: You gain life equal to the life you've lost this turn. (Damage causes loss of life.)", "1", "1"),
            Card("Chimil, the Inner Sun", "{6}", "Legendary Artifact",
                "Spells you control can't be countered.\nAt the beginning of your end step, discover 5. (Exile cards from the top of your library until you exile a " +
                "nonland card with mana value 5 or less. Cast it without paying its mana cost or put it into your hand. Put the rest on the bottom in a random " +
                "order.)"),
            Card("Chittering Harvester", "{5}{B}", "Creature — Nightmare",
                "Mutate {4}{B} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nWhenever this creature mutates, each opponent sacrifices a creature of their choice.", "4", "6"),
            Card("Choco, Seeker of Paradise", "{1}{G}{W}{U}", "Legendary Creature — Bird",
                "Whenever one or more Birds you control attack, look at that many cards from the top of your library. You may put one of them into your hand. Then " +
                "put any number of land cards from among them onto the battlefield tapped and the rest into your graveyard.\nLandfall — Whenever a land you " +
                "control enters, Choco gets +1/+0 until end of turn.", "3", "5"),
            Card("Chord of Calling", "{X}{G}{G}{G}", "Instant",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nSearch your library for a creature card with mana value X or less, put it onto the battlefield, then shuffle."),
            Card("Chromanticore", "{W}{U}{B}{R}{G}", "Enchantment Creature — Manticore",
                "Bestow {2}{W}{U}{B}{R}{G} (If you cast this card for its bestow cost, it's an Aura spell with enchant creature. It becomes a creature again if " +
                "it's not attached.)\nFlying, first strike, vigilance, trample, lifelink\nEnchanted creature gets +4/+4 and has flying, first strike, vigilance, " +
                "trample, and lifelink.", "4", "4"),
            Card("Chromatic Sphere", "{1}", "Artifact",
                "{1}, {T}, Sacrifice this artifact: Add one mana of any color. Draw a card. (Activate only as an instant.)"),
            Card("Chrome Host Seedshark", "{2}{U}", "Creature — Phyrexian Shark",
                "Flying\nWhenever you cast a noncreature spell, incubate X, where X is that spell's mana value. (Create an Incubator token with X +1/+1 counters " +
                "on it and \"{2}: Transform this token.\" It transforms into a 0/0 Phyrexian artifact creature.)", "2", "4"),
            Card("Chrome Mox", "{0}", "Artifact",
                "Imprint — When this artifact enters, you may exile a nonartifact, nonland card from your hand.\n{T}: Add one mana of any of the exiled card's " +
                "colors."),
            Card("Chromeshell Crab", "{4}{U}", "Creature — Crab Beast",
                "Morph {4}{U} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph cost.)\nWhen this creature is " +
                "turned face up, you may exchange control of target creature you control and target creature an opponent controls.", "3", "3"),
            Card("Chthonian Nightmare", "{1}{B}", "Enchantment",
                "When this enchantment enters, you get {E}{E}{E} (three energy counters).\nPay X {E}, Sacrifice a creature, Return this enchantment to its owner's " +
                "hand: Return target creature card with mana value X from your graveyard to the battlefield. Activate only as a sorcery."),
            Card("Circle of Protection: Red", "{1}{W}", "Enchantment",
                "{1}: The next time a red source of your choice would deal damage to you this turn, prevent that damage."),
            Card("Circuits Act", "{2}{R}", "Sorcery",
                "Roll three six-sided dice. For each different result, create a 1/1 white Clown Robot artifact creature token."),
            Card("Circular Logic", "{2}{U}", "Instant",
                "Counter target spell unless its controller pays {1} for each card in your graveyard.\nMadness {U} (If you discard this card, discard it into " +
                "exile. When you do, cast it for its madness cost or put it into your graveyard.)"),
            Card("City on Fire", "{5}{R}{R}{R}", "Enchantment",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nIf a source you control would deal damage to a permanent or player, it deals triple that damage instead."),
            Card("Cityscape Leveler", "{8}", "Artifact Creature — Construct",
                "Trample\nWhen you cast this spell and whenever this creature attacks, destroy up to one target nonland permanent. Its controller creates a tapped " +
                "Powerstone token.\nUnearth {8}", "8", "8"),
            Card("Clackbridge Troll", "{3}{B}{B}", "Creature — Troll",
                "Trample, haste\nWhen this creature enters, target opponent creates three 0/1 white Goat creature tokens.\nAt the beginning of combat on " +
                "your turn, any opponent may sacrifice a creature of their choice. If a player does, tap this creature, you gain 3 life, and you draw a " +
                "card.", "8", "8"),
            Card("Claim the Kingdom", "{1}{G}", "Enchantment — Plan",
                "Landfall — Whenever a land you control enters, put a +1/+1 counter on target creature you control and a plan counter on this enchantment.\nWhen " +
                "the fourth plan counter is put on this enchantment, sacrifice it. When you do, put an indestructible counter on target creature you control."),
            Card("Clamavus", "{4}{G}", "Creature — Human Tyranid Artificer",
                "Proclamator Hailer — Each creature you control gets +1/+1 for each +1/+1 counter on it.", "3", "3"),
            Card("Clavileño, First of the Blessed", "{1}{W}{B}", "Legendary Creature — Vampire Cleric",
                "Whenever you attack, target attacking Vampire that isn't a Demon becomes a Demon in addition to its other types. It gains \"When this creature " +
                "dies, draw a card and create a tapped 4/3 white and black Vampire Demon creature token with flying.\"", "2", "2"),
            Card("Clement, the Worrywort", "{1}{G}{U}", "Legendary Creature — Frog Druid",
                "Vigilance\nWhenever Clement or another creature you control enters, return up to one target creature you control with lesser mana value to its " +
                "owner's hand.\nFrogs you control have \"{T}: Add {G} or {U}. Spend this mana only to cast a creature spell.\"", "3", "3"),
            Card("Cleopatra, Exiled Pharaoh", "{2}{B}{G}", "Legendary Creature — Human Noble",
                "Allies — At the beginning of your end step, put a +1/+1 counter on each of up to two other target legendary creatures.\nBetrayal — Whenever a " +
                "legendary creature with counters on it dies, draw a card for each counter on it. You lose 2 life.", "2", "4"),
            Card("Clever Concealment", "{2}{W}{W}", "Instant",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nAny number of target nonland permanents you control phase out. (Treat them and anything attached to them as though they don't exist until " +
                "your next turn.)"),
            Card("Clever Conjurer", "{2}{U}", "Creature — Gnome Wizard",
                "Mage Hand — {T}: Untap target permanent not named Clever Conjurer. Activate only as a sorcery.", "2", "3"),
            Card("Clockspinning", "{U}", "Instant",
                "Buyback {3} (You may pay an additional {3} as you cast this spell. If you do, put this card into your hand as it resolves.)\nChoose a counter " +
                "on target permanent or suspended card. Remove that counter from that permanent or card or put another of those counters on it."),
            Card("Clone", "{3}{U}", "Creature — Shapeshifter",
                "You may have this creature enter as a copy of any creature on the battlefield.", "0", "0"),
            Card("Clone Legion", "{7}{U}{U}", "Sorcery",
                "For each creature target player controls, create a token that's a copy of that creature."),
            Card("Cloud Key", "{3}", "Artifact",
                "As this artifact enters, choose artifact, creature, enchantment, instant, or sorcery.\nSpells you cast of the chosen type cost {1} less to cast."),
            Card("Cloud, Ex-SOLDIER", "{2}{R}{G}{W}", "Legendary Creature — Human Soldier Mercenary",
                "Haste\nWhen Cloud enters, attach up to one target Equipment you control to it.\nWhenever Cloud attacks, draw a card for each equipped attacking " +
                "creature you control. Then if Cloud has power 7 or greater, create two Treasure tokens.", "4", "4"),
            Card("Cloud, Midgar Mercenary", "{W}{W}", "Legendary Creature — Human Soldier Mercenary",
                "When Cloud enters, search your library for an Equipment card, reveal it, put it into your hand, then shuffle.\nAs long as Cloud is equipped, if a " +
                "triggered ability of Cloud or an Equipment attached to it triggers, that ability triggers an additional time.", "2", "1"),
            Card("Cloudshift", "{W}", "Instant",
                "Exile target creature you control, then return that card to the battlefield under your control."),
            Card("Cloudspire Captain", "{2}{W}", "Creature — Human Pilot",
                "Mounts and Vehicles you control get +1/+1.\nThis creature saddles Mounts and crews Vehicles as though its power were 2 greater.", "2", "3"),
            Card("Cloudstone Curio", "{3}", "Artifact",
                "Whenever a nonartifact permanent you control enters, you may return another permanent you control that shares a permanent type with it to its " +
                "owner's hand."),
            Card("Clown Car", "{X}", "Artifact — Vehicle",
                "When this Vehicle enters, roll X six-sided dice. For each odd result, create a 1/1 white Clown Robot artifact creature token. For each even " +
                "result, put a +1/+1 counter on this Vehicle.\nCrew 2", "1", "1"),
            Card("Coalition Relic", "{3}", "Artifact",
                "{T}: Add one mana of any color.\n{T}: Put a charge counter on this artifact.\nAt the beginning of your first main phase, remove all charge " +
                "counters from this artifact. Add one mana of any color for each charge counter removed this way."),
            Card("Coalition Victory", "{3}{W}{U}{B}{R}{G}", "Sorcery",
                "You win the game if you control a land of each basic land type and a creature of each color."),
            Card("Coalstoke Gearhulk", "{1}{B}{B}{R}{R}", "Artifact Creature — Construct",
                "Menace, deathtouch\nWhen this creature enters, put target creature card with mana value 4 or less from a graveyard onto the battlefield " +
                "under your control with a finality counter on it. That creature gains menace, deathtouch, and haste. At the beginning of your next end " +
                "step, exile that creature.", "5", "4"),
            Card("Coat of Arms", "{5}", "Artifact",
                "Each creature gets +1/+1 for each other creature on the battlefield that shares at least one creature type with it. (For example, if two Goblin " +
                "Warriors and a Goblin Shaman are on the battlefield, each gets +2/+2.)"),
            Card("Codsworth, Handy Helper", "{2}{W}", "Legendary Artifact Creature — Robot",
                "Commanders you control have ward {2}.\n{T}: Add {W}{W}. Spend this mana only to cast Aura and/or Equipment spells.\n{T}: Attach target Aura or " +
                "Equipment you control to target creature you control. Activate only as a sorcery.", "2", "3"),
            Card("Coercive Portal", "{4}", "Artifact",
                "Will of the council — At the beginning of your upkeep, starting with you, each player votes for carnage or homage. If carnage gets more votes, " +
                "sacrifice this artifact and destroy all nonland permanents. If homage gets more votes or the vote is tied, draw a card."),
            Card("Coercive Recruiter", "{4}{R}", "Creature — Orc Pirate",
                "Whenever this creature or another Pirate you control enters, gain control of target creature until end of turn. Untap that creature. Until end of " +
                "turn, it gains haste and becomes a Pirate in addition to its other types.", "4", "3"),
            Card("Colfenor, the Last Yew", "{3}{W}{B}{G}", "Legendary Creature — Treefolk Shaman",
                "Reach, vigilance\nWhenever Colfenor or another creature you control dies, return up to one other target creature card with lesser toughness from " +
                "your graveyard to your hand.", "3", "7"),
            Card("Collective Resistance", "{1}{G}", "Instant",
                "Escalate {G} (Pay this cost for each mode chosen beyond the first.)\nChoose one or more —\n• Destroy target artifact.\n• Destroy target " +
                "enchantment.\n• Target creature gains hexproof and indestructible until end of turn."),
            Card("Colossal Grave-Reaver", "{6}{B}{G}", "Creature — Dragon",
                "Flying\nWhenever this creature enters or attacks, mill three cards.\nWhenever one or more creature cards are put into your graveyard from your " +
                "library, put one of them onto the battlefield.", "7", "6"),
            Card("Colossal Plow", "{2}", "Artifact — Vehicle",
                "Whenever this Vehicle attacks, add {W}{W}{W} and you gain 3 life. Until end of turn, you don't lose this mana as steps and phases " +
                "end.\nCrew 6 (Tap any number of creatures you control with total power 6 or more: This Vehicle becomes an artifact creature until end of " +
                "turn.)", "6", "3"),
            Card("Colossus Hammer", "{1}", "Artifact — Equipment",
                "Equipped creature gets +10/+10 and loses flying.\nEquip {8} ({8}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Colossus of Akros", "{8}", "Artifact Creature — Golem",
                "Defender, indestructible\n{10}: Monstrosity 10. (If this creature isn't monstrous, put ten +1/+1 counters on it and it becomes monstrous.)\nAs " +
                "long as this creature is monstrous, it has trample and can attack as though it didn't have defender.", "10", "10"),
            Card("Combat Celebrant", "{2}{R}", "Creature — Human Warrior",
                "If this creature hasn't been exerted this turn, you may exert it as it attacks. When you do, untap all other creatures you control and after this " +
                "phase, there is an additional combat phase. (An exerted creature won't untap during your next untap step.)", "4", "1"),
            Card("Combustion Technique", "{1}{R}", "Instant — Lesson",
                "Combustion Technique deals damage equal to 2 plus the number of Lesson cards in your graveyard to target creature. If that creature would die " +
                "this turn, exile it instead."),
            Card("Come Back Wrong", "{2}{B}", "Sorcery",
                "Destroy target creature. If a creature card is put into a graveyard this way, return it to the battlefield under your control. Sacrifice it at " +
                "the beginning of your next end step."),
            Card("Command Beacon", "", "Land",
                "{T}: Add {C}.\n{T}, Sacrifice this land: Put your commander into your hand from the command zone."),
            Card("Command Tower", "", "Land",
                "{T}: Add one mana of any color in your commander's color identity."),
            Card("Commandeer", "{5}{U}{U}", "Instant",
                "You may exile two blue cards from your hand rather than pay this spell's mana cost.\nGain control of target noncreature spell. You may choose new " +
                "targets for it. (If that spell is an artifact, enchantment, or planeswalker, the permanent enters under your control.)"),
            Card("Commander's Insignia", "{2}{W}{W}", "Enchantment",
                "Creatures you control get +1/+1 for each time you've cast your commander from the command zone this game."),
            Card("Commodore Guff", "{1}{U}{R}{W}", "Legendary Planeswalker — Guff",
                "At the beginning of your end step, put a loyalty counter on another target planeswalker you control.\n+1: Create a 1/1 red Wizard creature token " +
                "with \"{T}: Add {R}. Spend this mana only to cast a planeswalker spell.\"\n−3: You draw X cards and Commodore Guff deals X damage to each " +
                "opponent, where X is the number of planeswalkers you control.\nCommodore Guff can be your commander.", loyalty: 5),
            Card("Communal Brewing", "{2}{G}", "Enchantment",
                "When this enchantment enters, any number of target opponents each draw a card. Put an ingredient counter on this enchantment, then put an " +
                "ingredient counter on it for each card drawn this way.\nWhenever you cast a creature spell, that creature enters with X additional +1/+1 counters " +
                "on it, where X is the number of ingredient counters on this enchantment."),
            Card("Complete the Circuit", "{5}{U}", "Instant",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nYou may cast sorcery spells this turn as though they had flash.\nWhen you next cast an instant or sorcery spell this turn, copy that " +
                "spell twice. You may choose new targets for the copies."),
            Card("Component Pouch", "{3}", "Artifact",
                "{T}, Remove a component counter from this artifact: Add two mana of different colors.\n{T}: Roll a d20.\n1—9 | Put a component counter on this " +
                "artifact.\n10—20 | Put two component counters on this artifact."),
            Card("Conclave Sledge-Captain", "{5}{G}", "Creature — Elephant Soldier",
                "Backup 1, backup 1, backup 1 (When this creature enters, put a +1/+1 counter on target creature. If that's another creature, it gains the " +
                "following abilities until end of turn. Each backup ability triggers separately.)\nTrample\nWhenever this creature deals combat damage to a " +
                "player, put that many +1/+1 counters on it.", "4", "4"),
            Card("Conduit of Worlds", "{2}{G}{G}", "Artifact",
                "You may play lands from your graveyard.\n{T}: Choose target nonland permanent card in your graveyard. If you haven't cast a spell this turn, you " +
                "may cast that card. If you do, you can't cast additional spells this turn. Activate only as a sorcery."),
            Card("Cone of Cold", "{3}{U}", "Sorcery",
                "Roll a d20.\n1—9 | Tap all creatures your opponents control.\n10—19 | Tap all creatures your opponents control. Those creatures don't untap " +
                "during their controllers' next untap steps.\n20 | Tap all creatures your opponents control. Those creatures don't untap during their controllers' " +
                "next untap steps. Until your next turn, creatures your opponents control enter tapped."),
            Card("Confirm Suspicions", "{3}{U}{U}", "Instant",
                "Counter target spell.\nInvestigate three times. (To investigate, create a Clue token. It's an artifact with \"{2}, Sacrifice this token: Draw a " +
                "card.\")"),
            Card("Confiscation Coup", "{3}{U}{U}", "Sorcery",
                "Choose target artifact or creature. You get {E}{E}{E}{E} (four energy counters), then you may pay an amount of {E} equal to that " +
                "permanent's mana value. If you do, gain control of it."),
            Card("Conflux", "{3}{W}{U}{B}{R}{G}", "Sorcery",
                "Search your library for a white card, a blue card, a black card, a red card, and a green card. Reveal those cards, put them into your hand, then " +
                "shuffle."),
            Card("Congregation at Dawn", "{G}{G}{W}", "Instant",
                "Search your library for up to three creature cards, reveal them, then shuffle and put those cards on top in any order."),
            Card("Conjurer's Mantle", "{1}{W}", "Artifact — Equipment",
                "Equipped creature gets +1/+1 and has vigilance.\nWhenever equipped creature attacks, look at the top six cards of your library. You may reveal a " +
                "card that shares a creature type with that creature from among them and put it into your hand. Put the rest on the bottom of your library in a " +
                "random order.\nEquip {1}"),
            Card("Connecting the Dots", "{1}{R}", "Enchantment",
                "Whenever a creature you control attacks, exile the top card of your library face down. (You can't look at it.)\n{1}{R}, Discard your " +
                "hand, Sacrifice this enchantment: Put all cards exiled with this enchantment into their owners' hands."),
            Card("Consign to Memory", "{U}", "Instant",
                "Replicate {1} (When you cast this spell, copy it for each time you paid its replicate cost. You may choose new targets for the " +
                "copies.)\nCounter target triggered ability or colorless spell."),
            Card("Consult the Star Charts", "{1}{U}", "Instant",
                "Kicker {1}{U} (You may pay an additional {1}{U} as you cast this spell.)\nLook at the top X cards of your library, where X is the number of lands " +
                "you control. Put one of those cards into your hand. If this spell was kicked, put two of those cards into your hand instead. Put the rest on the " +
                "bottom of your library in a random order."),
            Card("Contact Other Plane", "{3}{U}", "Instant",
                "Roll a d20.\n1—9 | Draw two cards.\n10—19 | Scry 2, then draw two cards.\n20 | Scry 3, then draw three cards."),
            Card("Containment Priest", "{1}{W}", "Creature — Human Cleric",
                "Flash\nIf a nontoken creature would enter and it wasn't cast, exile it instead.", "2", "2"),
            Card("Contaminated Drink", "{X}{U}{B}", "Instant",
                "Draw X cards, then you get half X rad counters, rounded up."),
            Card("Contamination", "{2}{B}", "Enchantment",
                "At the beginning of your upkeep, sacrifice this enchantment unless you sacrifice a creature.\nIf a land is tapped for mana, it produces " +
                "{B} instead of any other type and amount."),
            Card("Contest of Claws", "{1}{G}", "Sorcery",
                "Target creature you control deals damage equal to its power to another target creature. If excess damage was dealt this way, discover X, where X " +
                "is that excess damage. (Exile cards from the top of your library until you exile a nonland card with that mana value or less. Cast it without " +
                "paying its mana cost or put it into your hand. Put the rest on the bottom in a random order.)"),
            Card("Continue?", "{1}{W}", "Instant",
                "Choose up to four target creature cards in your graveyard that were put there from the battlefield this turn. Return them to the battlefield."),
            Card("Contraband Livestock", "{1}{W}", "Instant",
                "Exile target creature, then roll a d20.\n1—9 | Its controller creates a 4/4 green Ox creature token.\n10—19 | Its controller creates a 2/2 green " +
                "Boar creature token.\n20 | Its controller creates a 0/1 white Goat creature token."),
            Card("Contractual Safeguard", "{2}{W}", "Instant",
                "Addendum — If you cast this spell during your main phase, put a shield counter on a creature you control. (If it would be dealt damage or " +
                "destroyed, remove a shield counter from it instead.)\nChoose a kind of counter on a creature you control. Put a counter of that kind on " +
                "each other creature you control."),
            Card("Control Magic", "{2}{U}{U}", "Enchantment — Aura",
                "Enchant creature\nYou control enchanted creature."),
            Card("Convert to Slime", "{3}{B}{G}", "Sorcery",
                "Destroy up to one target artifact, up to one target creature, and up to one target enchantment.\nDelirium — Then if there are four or " +
                "more card types among cards in your graveyard, create an X/X green Ooze creature token, where X is the total mana value of permanents " +
                "destroyed this way."),
            Card("Cool but Rude", "{1}{R}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhenever you attack, you may discard a card. If you do, draw a card.\n{1}{R}: Level " +
                "2\nWhenever you discard a card, this Class deals 2 damage to each opponent.\n{1}{R}: Level 3\nWhen this Class becomes level 3, search your " +
                "library for a card, put it into your hand, shuffle, then discard a card at random."),
            Card("Copycrook", "{2}{U}{U}", "Creature — Shapeshifter Rogue",
                "You may have this creature enter as a copy of any creature on the battlefield, except it has \"Whenever this creature attacks, it connives.\" " +
                "(Draw a card, then discard a card. If you discarded a nonland card, put a +1/+1 counter on this creature.)", "0", "0"),
            Card("Cormela, Glamour Thief", "{1}{U}{B}{R}", "Legendary Creature — Vampire Rogue",
                "Haste\n{1}, {T}: Add {U}{B}{R}. Spend this mana only to cast instant and/or sorcery spells.\nWhen Cormela dies, return up to one target instant " +
                "or sorcery card from your graveyard to your hand.", "2", "4"),
            Card("Corpse Augur", "{3}{B}", "Creature — Zombie Wizard",
                "When this creature dies, you draw X cards and you lose X life, where X is the number of creature cards in target player's graveyard.", "4", "2"),
            Card("Corrupted Crossroads", "", "Land",
                "{T}: Add {C}. ({C} represents colorless mana.)\n{T}, Pay 1 life: Add one mana of any color. Spend this mana only to cast a spell with devoid."),
            Card("Coruscation Mage", "{1}{R}", "Creature — Otter Wizard",
                "Offspring {2} (You may pay an additional {2} as you cast this spell. If you do, when this creature enters, create a 1/1 token copy of " +
                "it.)\nWhenever you cast a noncreature spell, this creature deals 1 damage to each opponent.", "2", "2"),
            Card("Cosmic Cube", "{5}", "Artifact",
                "Ward {2}\nWhenever you attack, look at the top six cards of your library. You may cast a spell from among them with mana value less than or equal " +
                "to the greatest power among attacking creatures you control without paying its mana cost. Put the rest on the bottom of your library in a random " +
                "order."),
            Card("Costume Closet", "{1}{W}", "Artifact",
                "This artifact enters with two +1/+1 counters on it.\n{T}: Move a +1/+1 counter from this artifact onto target creature you control. Activate only " +
                "as a sorcery.\nWhenever a modified creature you control leaves the battlefield, put a +1/+1 counter on this artifact. (Equipment, Auras you " +
                "control, and counters are modifications.)"),
            Card("Council's Judgment", "{1}{W}{W}", "Sorcery",
                "Will of the council — Starting with you, each player votes for a nonland permanent you don't control. Exile each permanent with the most votes or " +
                "tied for most votes."),
            Card("Counterbalance", "{U}{U}", "Enchantment",
                "Whenever an opponent casts a spell, you may reveal the top card of your library. If you do, counter that spell if it has the same mana value as " +
                "the revealed card."),
            Card("Counterflux", "{U}{U}{R}", "Instant",
                "This spell can't be countered.\nCounter target spell you don't control.\nOverload {1}{U}{U}{R} (You may cast this spell for its overload cost. If " +
                "you do, change \"target\" in its text to \"each.\")"),
            Card("Countervailing Winds", "{2}{U}", "Instant",
                "Counter target spell unless its controller pays {1} for each card in your graveyard.\nCycling {2} ({2}, Discard this card: Draw a card.)"),
            Card("Country Roads", "", "Land",
                "This land enters tapped unless you control a Mount or Vehicle.\n{T}: Add {W}.\n{1}{W}, {T}, Sacrifice this land: Create a 1/1 colorless Pilot " +
                "creature token with \"This token saddles Mounts and crews Vehicles as though its power were 2 greater.\" Activate only as a sorcery."),
            Card("Court of Ambition", "{2}{B}{B}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, each opponent loses 3 life unless they discard a card. If " +
                "you're the monarch, instead each opponent loses 6 life unless they discard two cards."),
            Card("Court of Cunning", "{1}{U}{U}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, any number of target players each mill two cards. If " +
                "you're the monarch, each of those players mills ten cards instead. (To mill a card, a player puts the top card of their library into their " +
                "graveyard.)"),
            Card("Court of Garenbrig", "{1}{G}{G}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, distribute two +1/+1 counters among up to two target " +
                "creatures. Then if you're the monarch, double the number of +1/+1 counters on each creature you control."),
            Card("Court of Grace", "{2}{W}{W}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, create a 1/1 white Spirit creature token with flying. If " +
                "you're the monarch, create a 4/4 white Angel creature token with flying instead."),
            Card("Court of Ire", "{3}{R}{R}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, this enchantment deals 2 damage to any target. If you're " +
                "the monarch, it deals 7 damage instead."),
            Card("Court of Locthwain", "{2}{B}{B}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, exile the top card of target opponent's library. You may " +
                "play that card for as long as it remains exiled, and mana of any type can be spent to cast it. If you're the monarch, until end of turn, you may " +
                "cast a spell from among cards exiled with this enchantment without paying its mana cost."),
            Card("Cradle Clearcutter", "{6}", "Artifact Creature — Golem",
                "Prototype {2}{G} — 1/3 (You may cast this spell with different mana cost, color, and size. It keeps its abilities and types.)\n{T}: Add an amount " +
                "of {G} equal to this creature's power.", "3", "6"),
            Card("Craterhoof Behemoth", "{5}{G}{G}{G}", "Creature — Beast",
                "Haste\nWhen this creature enters, creatures you control gain trample and get +X/+X until end of turn, where X is the number of creatures you " +
                "control.", "5", "5"),
            Card("Cream of the Crop", "{1}{G}", "Enchantment",
                "Whenever a creature you control enters, you may look at the top X cards of your library, where X is that creature's power. If you do, put one of " +
                "those cards on top of your library and the rest on the bottom of your library in any order."),
            Card("Creative Technique", "{4}{R}", "Sorcery",
                "Demonstrate (When you cast this spell, you may copy it. If you do, choose an opponent to also copy it.)\nShuffle your library, then reveal cards " +
                "from the top of it until you reveal a nonland card. Exile that card and put the rest on the bottom of your library in a random order. You may " +
                "cast the exiled card without paying its mana cost."),
            Card("Creeping Renaissance", "{3}{G}{G}", "Sorcery",
                "Choose a permanent type. Return all cards of the chosen type from your graveyard to your hand.\nFlashback {5}{G}{G} (You may cast this " +
                "card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Creepy Doll", "{5}", "Artifact Creature — Construct",
                "Indestructible\nWhenever this creature deals combat damage to a creature, flip a coin. If you win the flip, destroy that creature.", "1", "1"),
            Card("Critical Hit", "{1}{R}", "Instant",
                "Target creature gains double strike until end of turn.\nWhen you roll a natural 20, return this card from your graveyard to your hand. (A natural " +
                "20 is a roll that displays 20 on the die.)"),
            Card("Crossroads Village", "", "Land — Town",
                "This land enters tapped. As it enters, choose a color.\n{T}: Add one mana of the chosen color."),
            Card("Crowded Crypt", "{2}{B}", "Artifact",
                "{T}: Add {B}.\nWhenever a creature you control dies, put a corpse counter on this artifact.\n{4}{B}{B}, {T}, Sacrifice this artifact: Create a " +
                "2/2 black Zombie creature token with decayed for each corpse counter on this artifact. (A creature with decayed can't block. When it attacks, " +
                "sacrifice it at end of combat.)"),
            Card("Crown of Doom", "{3}", "Artifact",
                "Whenever a creature attacks you or a planeswalker you control, it gets +2/+0 until end of turn.\n{2}: Target player other than this artifact's " +
                "owner gains control of it. Activate only during your turn."),
            Card("Crown of Gondor", "{3}", "Legendary Artifact — Equipment",
                "Equipped creature gets +1/+1 for each creature you control.\nWhen a legendary creature you control enters, if there is no monarch, you become the " +
                "monarch.\nEquip {4}. This ability costs {3} less to activate if you're the monarch."),
            Card("Crucible of Worlds", "{3}", "Artifact",
                "You may play lands from your graveyard."),
            Card("Cruel Reality", "{5}{B}{B}", "Enchantment — Aura Curse",
                "Enchant player\nAt the beginning of enchanted player's upkeep, that player sacrifices a creature or planeswalker of their choice. If the " +
                "player can't, they lose 5 life."),
            Card("Cruelclaw's Heist", "{B}{B}", "Sorcery",
                "Gift a card (You may promise an opponent a gift as you cast this spell. If you do, they draw a card before its other effects.)\nTarget opponent " +
                "reveals their hand. You choose a nonland card from it. Exile that card. If the gift was promised, you may cast that card for as long as it " +
                "remains exiled, and mana of any type can be spent to cast it."),
            Card("Crypt Ghast", "{3}{B}", "Creature — Spirit",
                "Extort (Whenever you cast a spell, you may pay {W/B}. If you do, each opponent loses 1 life and you gain that much life.)\nWhenever you tap a " +
                "Swamp for mana, add an additional {B}.", "2", "2"),
            Card("Crypt Incursion", "{2}{B}", "Instant",
                "Exile all creature cards from target player's graveyard. You gain 3 life for each card exiled this way."),
            Card("Crystal Skull, Isu Spyglass", "{2}{U}{U}", "Legendary Artifact",
                "You may look at the top card of your library any time.\nYou may play historic lands and cast historic spells from the top of your library. " +
                "(Artifacts, legendaries, and Sagas are historic.)\n{T}: Add {U}."),
            Card("Crystal, Inhuman Princess", "{1}{R}{G}", "Legendary Creature — Inhuman Noble Hero",
                "Flying\nWhenever you cast a noncreature spell, Crystal deals X damage to each opponent, where X is the number of colors that spell is.\n{T}: Add " +
                "{R}, {G}, {W}, or {U}.", "2", "3"),
            Card("Crystalline Crawler", "{4}", "Artifact Creature — Construct",
                "Converge — This creature enters with a +1/+1 counter on it for each color of mana spent to cast it.\nRemove a +1/+1 counter from this creature: " +
                "Add one mana of any color.\n{T}: Put a +1/+1 counter on this creature.", "1", "1"),
            Card("Cubwarden", "{3}{W}", "Creature — Cat",
                "Mutate {2}{W}{W} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nLifelink\nWhenever this creature mutates, create two 1/1 white Cat creature tokens with " +
                "lifelink.", "3", "5"),
            Card("Culling Ritual", "{2}{B}{G}", "Sorcery",
                "Destroy each nonland permanent with mana value 2 or less. Add {B} or {G} for each permanent destroyed this way."),
            Card("Cultivator Colossus", "{4}{G}{G}{G}", "Creature — Plant Beast",
                "Trample\nCultivator Colossus's power and toughness are each equal to the number of lands you control.\nWhen this creature enters, you may put a " +
                "land card from your hand onto the battlefield tapped. If you do, draw a card and repeat this process.", "*", "*"),
            Card("Curator Beastie", "{4}{G}{G}", "Creature — Beast",
                "Reach\nColorless creatures you control enter with two additional +1/+1 counters on them.\nWhenever this creature enters or attacks, manifest " +
                "dread. (Look at the top two cards of your library. Put one onto the battlefield face down as a 2/2 creature and the other into your graveyard. " +
                "Turn it face up any time for its mana cost if it's a creature card.)", "6", "6"),
            Card("Curious Colossus", "{5}{W}{W}", "Creature — Giant Warrior",
                "When this creature enters, each creature target opponent controls loses all abilities, becomes a Coward in addition to its other types, and has " +
                "base power and toughness 1/1.", "7", "7"),
            Card("Curious Forager", "{2}{G}", "Creature — Squirrel Druid",
                "When this creature enters, you may forage. When you do, return target permanent card from your graveyard to your hand. (To forage, exile " +
                "three cards from your graveyard or sacrifice a Food.)", "3", "2"),
            Card("Currency Converter", "{1}", "Artifact",
                "Whenever you discard a card, you may exile that card from your graveyard.\n{2}, {T}: Draw a card, then discard a card.\n{T}: Put a card exiled " +
                "with this artifact into its owner's graveyard. If it's a land card, create a Treasure token. If it's a nonland card, create a 2/2 black Rogue " +
                "creature token."),
            Card("Curse of Bloodletting", "{3}{R}{R}", "Enchantment — Aura Curse",
                "Enchant player\nIf a source would deal damage to enchanted player, it deals double that damage to that player instead."),
            Card("Curse of Bounty", "{1}{G}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever enchanted player is attacked, untap all nonland permanents you control. Each opponent attacking that player untaps all " +
                "nonland permanents they control."),
            Card("Curse of Clinging Webs", "{2}{G}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever a nontoken creature enchanted player controls dies, exile it and you create a 1/2 green Spider creature token with reach."),
            Card("Curse of Death's Hold", "{3}{B}{B}", "Enchantment — Aura Curse",
                "Enchant player\nCreatures enchanted player controls get -1/-1."),
            Card("Curse of Disturbance", "{2}{B}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever enchanted player is attacked, create a 2/2 black Zombie creature token. Each opponent attacking that player does the " +
                "same."),
            Card("Curse of Echoes", "{4}{U}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever enchanted player casts an instant or sorcery spell, each other player may copy that spell and may choose new " +
                "targets for the copy they control."),
            Card("Curse of Exhaustion", "{2}{W}{W}", "Enchantment — Aura Curse",
                "Enchant player\nEnchanted player can't cast more than one spell each turn."),
            Card("Curse of Fool's Wisdom", "{4}{B}{B}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever enchanted player draws a card, they lose 2 life and you gain 2 life.\nMadness {3}{B} (If you discard this card, discard " +
                "it into exile. When you do, cast it for its madness cost or put it into your graveyard.)"),
            Card("Curse of Obsession", "{4}{R}", "Enchantment — Aura Curse",
                "Enchant player\nAt the beginning of enchanted player's draw step, that player draws two additional cards.\nAt the beginning of enchanted player's " +
                "end step, that player discards their hand."),
            Card("Curse of Opulence", "{R}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever enchanted player is attacked, create a Gold token. Each opponent attacking that player does the same. (A Gold token is " +
                "an artifact with \"Sacrifice this token: Add one mana of any color.\")"),
            Card("Curse of Unbinding", "{6}{U}", "Enchantment — Aura Curse",
                "Enchant player\nAt the beginning of enchanted player's upkeep, that player reveals cards from the top of their library until they reveal a " +
                "creature card. Put that card onto the battlefield under your control. That player puts the rest of the revealed cards into their graveyard."),
            Card("Curse of Verbosity", "{2}{U}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever enchanted player is attacked, you draw a card. Each opponent attacking that player does the same."),
            Card("Curse of the Restless Dead", "{2}{B}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever a land enchanted player controls enters, you create a 2/2 black Zombie creature token with decayed. (It can't block. " +
                "When it attacks, sacrifice it at end of combat.)"),
            Card("Curse of the Swine", "{X}{U}{U}", "Sorcery",
                "Exile X target creatures. For each creature exiled this way, its controller creates a 2/2 green Boar creature token."),
            Card("Curse-Marred Demon", "{2}{R}{R}", "Creature — Demon",
                "Flying, trample\nWhen this creature enters, search your library for a card, put it into your hand, shuffle, then discard a card at random.", "4", "4"),
            Card("Cursed Mirror", "{2}{R}", "Artifact",
                "{T}: Add {R}.\nAs this artifact enters, you may have it become a copy of any creature on the battlefield until end of turn, except it has haste."),
            Card("Cut Down", "{B}", "Instant",
                "Destroy target creature with total power and toughness 5 or less."),
            Card("Cut Your Losses", "{4}{U}{U}", "Sorcery",
                "Casualty 2 (As you cast this spell, you may sacrifice a creature with power 2 or greater. When you do, copy this spell and you may choose a new " +
                "target for the copy.)\nTarget player mills half their library, rounded down."),
            Card("Cut a Deal", "{2}{W}", "Sorcery",
                "Each opponent draws a card, then you draw a card for each opponent who drew a card this way."),
            Card("Cyberdrive Awakener", "{5}{U}", "Artifact Creature — Construct",
                "Flying\nOther artifact creatures you control have flying.\nWhen this creature enters, each noncreature artifact you control becomes a 4/4 artifact " +
                "creature until end of turn.", "4", "4"),
            Card("Cyclone Summoner", "{5}{U}{U}", "Creature — Giant Wizard",
                "When this creature enters, if you cast it from your hand, return all permanents to their owners' hands except for Giants, Wizards, and lands.", "7", "7"),
            Card("Cyclonic Rift", "{1}{U}", "Instant",
                "Return target nonland permanent you don't control to its owner's hand.\nOverload {6}{U} (You may cast this spell for its overload cost. If you do, " +
                "change \"target\" in its text to \"each.\")"),
            Card("Dakmor Salvage", "", "Land",
                "This land enters tapped.\n{T}: Add {B}.\nDredge 2 (If you would draw a card, you may mill two cards instead. If you do, return this card from " +
                "your graveyard to your hand.)"),
            Card("Dalkovan Encampment", "", "Land",
                "This land enters tapped unless you control a Swamp or a Mountain.\n{T}: Add {W}.\n{2}{W}, {T}: Whenever you attack this turn, create two 1/1 red " +
                "Warrior creature tokens that are tapped and attacking. Sacrifice them at the beginning of the next end step."),
            Card("Dance of the Dead", "{1}{B}", "Enchantment — Aura",
                "Enchant creature card in a graveyard\nWhen this Aura enters, if it's on the battlefield, it loses \"enchant creature card in a graveyard\" and " +
                "gains \"enchant creature put onto the battlefield with this Aura.\" Put enchanted creature card onto the battlefield tapped under your control " +
                "and attach this Aura to it. When this Aura leaves the battlefield, that creature's controller sacrifices it.\nEnchanted creature gets +1/+1 and " +
                "doesn't untap during its controller's untap step.\nAt the beginning of the upkeep of enchanted creature's controller, that player may pay {1}{B}. " +
                "If the player does, untap that creature."),
            Card("Dance of the Manse", "{X}{W}{U}", "Sorcery",
                "Return up to X target artifact and/or non-Aura enchantment cards each with mana value X or less from your graveyard to the battlefield. If X is 6 " +
                "or more, those permanents are 4/4 creatures in addition to their other types."),
            Card("Dancer's Chakrams", "{3}{W}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +2/+2, has " +
                "lifelink and \"Other commanders you control get +2/+2 and have lifelink,\" and is a Performer in addition to its other types.\nKrishna — Equip {3}"),
            Card("Daretti, Rocketeer Engineer", "{4}{R}", "Legendary Creature — Goblin Artificer",
                "Daretti's power is equal to the greatest mana value among artifacts you control.\nWhenever Daretti enters or attacks, choose target " +
                "artifact card in your graveyard. You may sacrifice an artifact. If you do, return the chosen card to the battlefield.", "*", "5"),
            Card("Daretti, Scrap Savant", "{3}{R}", "Legendary Planeswalker — Daretti",
                "+2: Discard up to two cards, then draw that many cards.\n−2: Sacrifice an artifact. If you do, return target artifact card from your graveyard to " +
                "the battlefield.\n−10: You get an emblem with \"Whenever an artifact is put into your graveyard from the battlefield, return that card to the " +
                "battlefield at the beginning of the next end step.\"\nDaretti, Scrap Savant can be your commander.", loyalty: 3),
            Card("Darien, King of Kjeldor", "{4}{W}{W}", "Legendary Creature — Human Soldier",
                "Whenever you're dealt damage, you may create that many 1/1 white Soldier creature tokens.", "3", "3"),
            Card("Daring Waverider", "{4}{U}{U}", "Creature — Otter Wizard",
                "When this creature enters, you may cast target instant or sorcery card with mana value 4 or less from your graveyard without paying its mana " +
                "cost. If that spell would be put into your graveyard, exile it instead.", "4", "4"),
            Card("Dark Depths", "", "Legendary Snow Land",
                "Dark Depths enters with ten ice counters on it.\n{3}: Remove an ice counter from Dark Depths.\nWhen Dark Depths has no ice counters on it, " +
                "sacrifice it. If you do, create Marit Lage, a legendary 20/20 black Avatar creature token with flying and indestructible."),
            Card("Dark Fortress", "", "Land",
                "{T}: Add {C}.\n{T}: Add {B} or {R}. Activate only if this land entered this turn or if you control a basic land."),
            Card("Dark Leo & Shredder", "{W}{B}", "Legendary Creature — Mutant Ninja Turtle Human",
                "Sneak {W}{B}\nAttacking Ninjas you control have deathtouch.\nWhenever Dark Leo & Shredder deal combat damage to a player, create a 1/1 black " +
                "Ninja creature token. Then if you control five or more Ninjas, that player loses half their life, rounded up.", "1", "3"),
            Card("Dark Withering", "{4}{B}{B}", "Instant",
                "Destroy target nonblack creature.\nMadness {B} (If you discard this card, discard it into exile. When you do, cast it for its madness cost or put " +
                "it into your graveyard.)"),
            Card("Darkblast", "{B}", "Instant",
                "Target creature gets -1/-1 until end of turn.\nDredge 3 (If you would draw a card, you may mill three cards instead. If you do, return this card " +
                "from your graveyard to your hand.)"),
            Card("Darksteel Monolith", "{8}", "Artifact",
                "Indestructible\nOnce each turn, you may pay {0} rather than pay the mana cost for a colorless spell you cast from your hand."),
            Card("Darksteel Mutation", "{1}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature is an Insect artifact creature with base power and toughness 0/1 and has indestructible, and it loses all " +
                "other abilities, card types, and creature types."),
            Card("Dauthi Voidwalker", "{B}{B}", "Creature — Dauthi Rogue",
                "Shadow (This creature can block or be blocked by only creatures with shadow.)\nIf a card would be put into an opponent's graveyard from anywhere, " +
                "instead exile it with a void counter on it.\n{T}, Sacrifice this creature: Choose an exiled card an opponent owns with a void counter on it. You " +
                "may play it this turn without paying its mana cost.", "3", "2"),
            Card("Dawn's Truce", "{1}{W}", "Instant",
                "Gift a card (You may promise an opponent a gift as you cast this spell. If you do, they draw a card before its other effects.)\nYou and " +
                "permanents you control gain hexproof until end of turn. If the gift was promised, permanents you control also gain indestructible until end of " +
                "turn."),
            Card("Dazzling Sphinx", "{3}{U}{U}", "Creature — Sphinx",
                "Flying\nWhenever this creature deals combat damage to a player, that player exiles cards from the top of their library until they exile an " +
                "instant or sorcery card. You may cast that card without paying its mana cost. Then that player puts the exiled cards that weren't cast this way " +
                "on the bottom of their library in a random order.", "4", "5"),
            Card("Dead Man's Chest", "{1}{B}", "Enchantment — Aura",
                "Enchant creature an opponent controls\nWhen enchanted creature dies, exile cards equal to its power from the top of its owner's library. " +
                "You may cast spells from among those cards for as long as they remain exiled, and mana of any type can be spent to cast them."),
            Card("Deadbridge Chant", "{4}{B}{G}", "Enchantment",
                "When this enchantment enters, mill ten cards.\nAt the beginning of your upkeep, choose a card at random in your graveyard. If it's a creature " +
                "card, put it onto the battlefield. Otherwise, put it into your hand."),
            Card("Deadeye Navigator", "{4}{U}{U}", "Creature — Spirit",
                "Soulbond (You may pair this creature with another unpaired creature when either enters. They remain paired for as long as you control both of " +
                "them.)\nAs long as Deadeye Navigator is paired with another creature, each of those creatures has \"{1}{U}: Exile this creature, then return it " +
                "to the battlefield under your control.\"", "5", "5"),
            Card("Deadly Allure", "{B}", "Sorcery",
                "Target creature gains deathtouch until end of turn and must be blocked this turn if able.\nFlashback {G} (You may cast this card from your " +
                "graveyard for its flashback cost. Then exile it.)"),
            Card("Deadly Brew", "{B}{G}", "Sorcery",
                "Each player sacrifices a creature or planeswalker of their choice. If you sacrificed a permanent this way, you may return another permanent card " +
                "from your graveyard to your hand."),
            Card("Deadly Tempest", "{4}{B}{B}", "Sorcery",
                "Destroy all creatures. Each player loses life equal to the number of creatures they controlled that were destroyed this way."),
            Card("Death Kiss", "{5}{R}", "Creature — Beholder",
                "Whenever a creature an opponent controls attacks one of your opponents, double its power until end of turn.\n{X}{X}{R}: Monstrosity X. (If this " +
                "creature isn't monstrous, put X +1/+1 counters on it and it becomes monstrous.)\nWhen this creature becomes monstrous, goad up to X target " +
                "creatures your opponents control.", "5", "5"),
            Card("Death Tyrant", "{4}{B}", "Creature — Beholder Skeleton",
                "Menace\nNegative Energy Cone — Whenever an attacking creature you control or a blocking creature an opponent controls dies, create a 2/2 black " +
                "Zombie creature token.\n{5}{B}: Return this card from your graveyard to the battlefield tapped.", "4", "6"),
            Card("Death's Presence", "{5}{G}", "Enchantment",
                "Whenever a creature you control dies, put X +1/+1 counters on target creature you control, where X is the power of the creature that died."),
            Card("Deathbringer Liege", "{2}{W/B}{W/B}{W/B}", "Creature — Horror",
                "Other white creatures you control get +1/+1.\nOther black creatures you control get +1/+1.\nWhenever you cast a white spell, you may tap " +
                "target creature.\nWhenever you cast a black spell, you may destroy target creature if it's tapped.", "3", "4"),
            Card("Decimate", "{2}{R}{G}", "Sorcery",
                "Destroy target artifact, target creature, target enchantment, and target land. (You can't cast this spell unless you have legal choices for all " +
                "its targets.)"),
            Card("Decimator of the Provinces", "{10}", "Creature — Eldrazi Boar",
                "Emerge {6}{G}{G}{G} (You may cast this spell by sacrificing a creature and paying the emerge cost reduced by that creature's mana value.)\nWhen " +
                "you cast this spell, creatures you control get +2/+2 and gain trample until end of turn.\nTrample, haste", "7", "7"),
            Card("Decode Transmissions", "{2}{B}", "Sorcery",
                "You draw two cards and lose 2 life.\nVoid — If a nonland permanent left the battlefield this turn or a spell was warped this turn, instead you " +
                "draw two cards and each opponent loses 2 life."),
            Card("Decorum Dissertation", "{3}{B}{B}", "Sorcery — Lesson",
                "Target player draws two cards and loses 2 life.\nParadigm (Then exile this spell. After you first resolve a spell with this name, you may cast a " +
                "copy of it from exile without paying its mana cost at the beginning of each of your first main phases.)"),
            Card("Deep Forest Hermit", "{3}{G}{G}", "Creature — Elf Druid",
                "Vanishing 3 (This creature enters with three time counters on it. At the beginning of your upkeep, remove a time counter from it. When the " +
                "last is removed, sacrifice it.)\nWhen this creature enters, create four 1/1 green Squirrel creature tokens.\nSquirrels you control get +1/+1.", "1", "1"),
            Card("Deep Gnome Terramancer", "{1}{W}", "Creature — Gnome Wizard",
                "Flash\nMold Earth — Whenever one or more lands enter under an opponent's control without being played, you may search your library for a Plains " +
                "card, put it onto the battlefield tapped, then shuffle. Do this only once each turn.", "2", "2"),
            Card("Deep Space 9", "{9}", "Legendary Artifact — Spacecraft",
                "When Deep Space 9 enters and at the beginning of your upkeep, exile the top four cards of your library. Put all permanent cards exiled this way " +
                "onto the battlefield.\nStation (Tap another creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a " +
                "sorcery.)\n9+ | Creatures you control get +3/+3."),
            Card("Deeproot Pilgrimage", "{1}{U}", "Enchantment",
                "Whenever one or more nontoken Merfolk you control become tapped, create a 1/1 blue Merfolk creature token with hexproof."),
            Card("Deep-Sea Kraken", "{7}{U}{U}{U}", "Creature — Kraken",
                "This creature can't be blocked.\nSuspend 9—{2}{U} (Rather than cast this card from your hand, you may pay {2}{U} and exile it with nine time " +
                "counters on it. At the beginning of your upkeep, remove a time counter. When the last is removed, you may cast it without paying its mana " +
                "cost. It has haste.)\nWhenever an opponent casts a spell, if this card is suspended, remove a time counter from it.", "6", "6"),
            Card("Defend the Rider", "{G}", "Instant",
                "Choose one —\n• Target permanent you control gains hexproof and indestructible until end of turn.\n• Create a 1/1 colorless Pilot creature token " +
                "with \"This token saddles Mounts and crews Vehicles as though its power were 2 greater.\""),
            Card("Defiler of Dreams", "{3}{U}{U}", "Creature — Phyrexian Sphinx",
                "Flying\nAs an additional cost to cast blue permanent spells, you may pay 2 life. Those spells cost {U} less to cast if you paid life this way. " +
                "This effect reduces only the amount of blue mana you pay.\nWhenever you cast a blue permanent spell, draw a card.", "4", "3"),
            Card("Defiler of Faith", "{3}{W}{W}", "Creature — Phyrexian Human",
                "Vigilance\nAs an additional cost to cast white permanent spells, you may pay 2 life. Those spells cost {W} less to cast if you paid life this " +
                "way. This effect reduces only the amount of white mana you pay.\nWhenever you cast a white permanent spell, create a 1/1 white Soldier creature " +
                "token.", "5", "5"),
            Card("Defiler of Flesh", "{2}{B}{B}", "Creature — Phyrexian Horror",
                "Menace\nAs an additional cost to cast black permanent spells, you may pay 2 life. Those spells cost {B} less to cast if you paid life this way. " +
                "This effect reduces only the amount of black mana you pay.\nWhenever you cast a black permanent spell, target creature you control gets +1/+1 and " +
                "gains menace until end of turn.", "4", "4"),
            Card("Defiler of Instinct", "{2}{R}{R}", "Creature — Phyrexian Kavu",
                "First strike\nAs an additional cost to cast red permanent spells, you may pay 2 life. Those spells cost {R} less to cast if you paid life this " +
                "way. This effect reduces only the amount of red mana you pay.\nWhenever you cast a red permanent spell, this creature deals 1 damage to any " +
                "target.", "4", "4"),
            Card("Defiler of Vigor", "{3}{G}{G}", "Creature — Phyrexian Wurm",
                "Trample\nAs an additional cost to cast green permanent spells, you may pay 2 life. Those spells cost {G} less to cast if you paid life this way. " +
                "This effect reduces only the amount of green mana you pay.\nWhenever you cast a green permanent spell, put a +1/+1 counter on each creature you " +
                "control.", "6", "6"),
            Card("Deflecting Palm", "{R}{W}", "Instant",
                "The next time a source of your choice would deal damage to you this turn, prevent that damage. If damage is prevented this way, Deflecting Palm " +
                "deals that much damage to that source's controller."),
            Card("Deflecting Swat", "{2}{R}", "Instant",
                "If you control a commander, you may cast this spell without paying its mana cost.\nYou may choose new targets for target spell or ability."),
            Card("Delay", "{1}{U}", "Instant",
                "Counter target spell. If the spell is countered this way, exile it with three time counters on it instead of putting it into its owner's " +
                "graveyard. If it doesn't have suspend, it gains suspend. (At the beginning of its owner's upkeep, they remove a time counter. When the last is " +
                "removed, they may play it without paying its mana cost. If it's a creature, it has haste.)"),
            Card("Delete", "{X}{R}{R}", "Sorcery",
                "Delete deals X damage to each nonartifact creature and each player."),
            Card("Delina, Wild Mage", "{3}{R}", "Legendary Creature — Elf Shaman",
                "Whenever Delina attacks, choose target creature you control, then roll a d20.\n1—14 | Create a tapped and attacking token that's a copy of that " +
                "creature, except it's not legendary and it has \"At end of combat, exile this token.\"\n15—20 | Create one of those tokens. You may roll again.", "3", "2"),
            Card("Delney, Streetwise Lookout", "{2}{W}", "Legendary Creature — Human Scout",
                "Creatures you control with power 2 or less can't be blocked by creatures with power 3 or greater.\nIf a triggered ability of a creature you " +
                "control with power 2 or less triggers, that ability triggers an additional time.", "2", "2"),
            Card("Deluxe Dragster", "{4}{U}", "Artifact — Vehicle",
                "This Vehicle can't be blocked except by Vehicles.\nWhenever this Vehicle deals combat damage to a player, you may cast target instant or sorcery " +
                "card from that player's graveyard without paying its mana cost. If that spell would be put into a graveyard, exile it instead.\nCrew 2", "4", "3"),
            Card("Demand Answers", "{1}{R}", "Instant",
                "As an additional cost to cast this spell, sacrifice an artifact or discard a card.\nDraw two cards."),
            Card("Demanding Dragon", "{3}{R}{R}", "Creature — Dragon",
                "Flying\nWhen this creature enters, it deals 5 damage to target opponent unless that player sacrifices a creature of their choice.", "5", "5"),
            Card("Demonic Consultation", "{B}", "Instant",
                "Choose a card name. Exile the top six cards of your library, then reveal cards from the top of your library until you reveal a card with the " +
                "chosen name. Put that card into your hand and exile all other cards revealed this way."),
            Card("Demonic Counsel", "{1}{B}", "Sorcery",
                "Search your library for a Demon card, reveal it, put it into your hand, then shuffle.\nDelirium — If there are four or more card types among " +
                "cards in your graveyard, instead search your library for any card, put it into your hand, then shuffle."),
            Card("Demonic Covenant", "{4}{B}{B}", "Kindred Enchantment — Demon",
                "Whenever one or more Demons you control attack a player, you draw a card and lose 1 life.\nAt the beginning of your end step, create a " +
                "5/5 black Demon creature token with flying, then mill two cards. If two cards that share all their card types were milled this way, " +
                "sacrifice this enchantment."),
            Card("Demonic Embrace", "{1}{B}{B}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +3/+1, has flying, and is a Demon in addition to its other types.\nYou may cast this card from " +
                "your graveyard by paying 3 life and discarding a card in addition to paying its other costs."),
            Card("Demonic Junker", "{6}{B}", "Artifact — Vehicle",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nWhen this Vehicle enters, for each player, destroy up " +
                "to one target creature that player controls. If a creature you controlled was destroyed this way, put two +1/+1 counters on this Vehicle.\nCrew 2", "4", "3"),
            Card("Demonic Pact", "{2}{B}{B}", "Enchantment",
                "At the beginning of your upkeep, choose one that hasn't been chosen —\n• This enchantment deals 4 damage to any target and you gain 4 life.\n• " +
                "Target opponent discards two cards.\n• Draw two cards.\n• You lose the game."),
            Card("Den Protector", "{1}{G}", "Creature — Human Warrior",
                "Creatures with power less than this creature's power can't block it.\nMegamorph {1}{G} (You may cast this card face down as a 2/2 creature for " +
                "{3}. Turn it face up any time for its megamorph cost and put a +1/+1 counter on it.)\nWhen this creature is turned face up, return target card " +
                "from your graveyard to your hand.", "2", "1"),
            Card("Den of the Bugbear", "", "Land",
                "If you control two or more other lands, this land enters tapped.\n{T}: Add {R}.\n{3}{R}: Until end of turn, this land becomes a 3/2 red Goblin " +
                "creature with \"Whenever this creature attacks, create a 1/1 red Goblin creature token that's tapped and attacking.\" It's still a land."),
            Card("Depala, Pilot Exemplar", "{1}{R}{W}", "Legendary Creature — Dwarf Pilot",
                "Other Dwarves you control get +1/+1.\nEach Vehicle you control gets +1/+1 as long as it's a creature.\nWhenever Depala becomes tapped, " +
                "you may pay {X}. If you do, reveal the top X cards of your library, put all Dwarf and Vehicle cards from among them into your hand, then " +
                "put the rest on the bottom of your library in a random order.", "3", "3"),
            Card("Derevi, Empyrial Tactician", "{G}{W}{U}", "Legendary Creature — Bird Wizard",
                "Flying\nWhen Derevi enters and whenever a creature you control deals combat damage to a player, you may tap or untap target " +
                "permanent.\n{1}{G}{W}{U}: Put Derevi onto the battlefield from the command zone.", "2", "3"),
            Card("Desecration Demon", "{2}{B}{B}", "Creature — Demon",
                "Flying\nAt the beginning of each combat, any opponent may sacrifice a creature of their choice. If a player does, tap this creature and " +
                "put a +1/+1 counter on it.", "6", "6"),
            Card("Desert", "", "Land — Desert",
                "{T}: Add {C}.\n{T}: This land deals 1 damage to target attacking creature. Activate only during the end of combat step."),
            Card("Desert Were-Worm", "{4}{R}{R}", "Creature — Dragon Wurm",
                "This creature gets +2/+0 for each Mountain you control.\nWhenever you attack with creatures with total power 12 or greater for the first time " +
                "each turn, untap all attacking creatures. After this phase, there is an additional combat phase.", "0", "5"),
            Card("Desmond Miles", "{1}{B}", "Legendary Creature — Human Assassin",
                "Menace\nDesmond Miles gets +1/+0 for each other Assassin you control and each Assassin card in your graveyard.\nWhenever Desmond Miles deals " +
                "combat damage to a player, surveil X, where X is the amount of damage it dealt to that player.", "1", "3"),
            Card("Desperate Plea", "{1}{B}", "Sorcery — Lesson",
                "As an additional cost to cast this spell, sacrifice a creature.\nChoose one or both —\n• Return target creature card from your graveyard " +
                "to the battlefield if its power is less than or equal to the sacrificed creature's power.\n• Destroy target creature."),
            Card("Desperate Ritual", "{1}{R}", "Instant — Arcane",
                "Add {R}{R}{R}.\nSplice onto Arcane {1}{R} (As you cast an Arcane spell, you may reveal this card from your hand and pay its splice cost. If you " +
                "do, add this card's effects to that spell.)"),
            Card("Detection Tower", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Until end of turn, your opponents and creatures your opponents control with hexproof can be the targets of spells and " +
                "abilities you control as though they didn't have hexproof."),
            Card("Detective's Phoenix", "{2}{R}", "Enchantment Creature — Phoenix",
                "Bestow—{R}, Collect evidence 6. (To pay this bestow cost, pay {R} and exile cards with total mana value 6 or greater from your " +
                "graveyard.)\nFlying, haste\nEnchanted creature gets +2/+2 and has flying and haste.\nYou may cast this card from your graveyard using its bestow " +
                "ability.", "2", "2"),
            Card("Detention Sphere", "{1}{W}{U}", "Enchantment",
                "When this enchantment enters, you may exile target nonland permanent not named Detention Sphere and all other permanents with the same name as " +
                "that permanent.\nWhen this enchantment leaves the battlefield, return the exiled cards to the battlefield under their owner's control."),
            Card("Determined Iteration", "{1}{R}", "Enchantment",
                "At the beginning of combat on your turn, populate. The token created this way gains haste. Sacrifice it at the beginning of the next end step. " +
                "(To populate, create a token that's a copy of a creature token you control.)"),
            Card("Devoted Druid", "{1}{G}", "Creature — Elf Druid",
                "{T}: Add {G}.\nPut a -1/-1 counter on this creature: Untap this creature.", "0", "2"),
            Card("Devourer of Destiny", "{5}{C}{C}", "Creature — Eldrazi",
                "You may reveal this card from your opening hand. If you do, at the beginning of your first upkeep, look at the top four cards of your " +
                "library. You may put one of those cards back on top of your library. Exile the rest.\nWhen you cast this spell, exile target permanent " +
                "that's one or more colors.", "6", "6"),
            Card("Dewdrop Cure", "{2}{W}", "Sorcery",
                "Gift a card (You may promise an opponent a gift as you cast this spell. If you do, they draw a card before its other effects.)\nReturn up to two " +
                "target creature cards each with mana value 2 or less from your graveyard to the battlefield. If the gift was promised, instead return up to three " +
                "target creature cards each with mana value 2 or less from your graveyard to the battlefield."),
            Card("Diabolic Vision", "{U}{B}", "Sorcery",
                "Look at the top five cards of your library. Put one of them into your hand and the rest on top of your library in any order."),
            Card("Diamond City", "", "Land",
                "This land enters with a shield counter on it. (If it would be dealt damage or destroyed, remove a shield counter from it instead.)\n{T}: Add " +
                "{C}.\n{T}: Move a shield counter from this land onto target creature. Activate only if two or more creatures entered the battlefield under your " +
                "control this turn."),
            Card("Dig Through Time", "{6}{U}{U}", "Instant",
                "Delve (Each card you exile from your graveyard while casting this spell pays for {1}.)\nLook at the top seven cards of your library. Put two of " +
                "them into your hand and the rest on the bottom of your library in any order."),
            Card("Dig Up", "{G}", "Sorcery",
                "Cleave {1}{B}{B}{G} (You may cast this spell for its cleave cost. If you do, remove the words in square brackets.)\nSearch your library for a " +
                "[basic land] card, [reveal it,] put it into your hand, then shuffle."),
            Card("Dihada, Binder of Wills", "{1}{R}{W}{B}", "Legendary Planeswalker — Dihada",
                "+2: Up to one target legendary creature gains vigilance, lifelink, and indestructible until your next turn.\n−3: Reveal the top four cards of " +
                "your library. Put any number of legendary cards from among them into your hand and the rest into your graveyard. Create a Treasure token for each " +
                "card put into your graveyard this way.\n−11: Gain control of all nonland permanents until end of turn. Untap them. They gain haste until end of " +
                "turn.\nDihada, Binder of Wills can be your commander.", loyalty: 5),
            Card("Dimir Charm", "{U}{B}", "Instant",
                "Choose one —\n• Counter target sorcery spell.\n• Destroy target creature with power 2 or less.\n• Look at the top three cards of target " +
                "player's library. Put one back and the rest into that player's graveyard."),
            Card("Dimir Keyrune", "{3}", "Artifact",
                "{T}: Add {U} or {B}.\n{U}{B}: This artifact becomes a 2/2 blue and black Horror artifact creature until end of turn and can't be blocked this " +
                "turn."),
            Card("Dina's Guidance", "{1}{B}{G}", "Instant",
                "Search your library for a creature card, reveal it, put it into your hand or graveyard, then shuffle."),
            Card("Dinosaurs on a Spaceship", "{4}{R}{W}", "Creature — Dinosaur",
                "Vigilance, trample\nOther Dinosaurs you control get +1/+1 and have vigilance and trample.\nSuspend 4—{3}{R}{W}\nWhenever a time counter is " +
                "removed from this card while it's exiled, create a 2/2 red and white Dinosaur creature token with flying and haste.", "7", "7"),
            Card("Dire Fleet Ravager", "{3}{B}{B}", "Creature — Orc Pirate Wizard",
                "Menace, deathtouch\nWhen this creature enters, each player loses a third of their life, rounded up.", "4", "4"),
            Card("Dire Tactics", "{W}{B}", "Instant",
                "Exile target creature. If you don't control a Human, you lose life equal to that creature's toughness."),
            Card("Dirge Bat", "{2}{B}{B}", "Creature — Bat",
                "Mutate {4}{B}{B} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nFlash\nFlying\nWhenever this creature mutates, destroy target creature or planeswalker an " +
                "opponent controls.", "3", "3"),
            Card("Disa the Restless", "{2}{B}{R}{G}", "Legendary Creature — Human Scout",
                "Whenever a Lhurgoyf permanent card is put into your graveyard from anywhere other than the battlefield, put it onto the " +
                "battlefield.\nWhenever one or more creatures you control deal combat damage to a player, create a Tarmogoyf token.", "5", "6"),
            Card("Discerning Financier", "{2}{W}", "Creature — Human Noble",
                "At the beginning of your upkeep, if an opponent controls more lands than you, create a Treasure token. (It's an artifact with \"{T}, " +
                "Sacrifice this token: Add one mana of any color.\")\n{2}{W}: Choose another player. That player gains control of target Treasure you " +
                "control. You draw a card.", "2", "3"),
            Card("Dispatch", "{W}", "Instant",
                "Tap target creature.\nMetalcraft — If you control three or more artifacts, exile that creature."),
            Card("Disrupt Decorum", "{2}{R}{R}", "Sorcery",
                "Goad all creatures you don't control. (Until your next turn, those creatures attack each combat if able and attack a player other than you if able.)"),
            Card("Disrupting Shoal", "{X}{U}{U}", "Instant — Arcane",
                "You may exile a blue card with mana value X from your hand rather than pay this spell's mana cost.\nCounter target spell if its mana value is X."),
            Card("Disruptor Flute", "{2}", "Artifact",
                "Flash\nAs this artifact enters, choose a card name.\nSpells with the chosen name cost {3} more to cast.\nActivated abilities of sources with the " +
                "chosen name can't be activated unless they're mana abilities."),
            Card("Dissection Tools", "{5}", "Artifact — Equipment",
                "When this Equipment enters, manifest dread, then attach this Equipment to that creature.\nEquipped creature gets +2/+2 and has deathtouch and " +
                "lifelink.\nEquip—Sacrifice a creature."),
            Card("Distortion Strike", "{U}", "Sorcery",
                "Target creature gets +1/+0 until end of turn and can't be blocked this turn.\nRebound (If you cast this spell from your hand, exile it as it " +
                "resolves. At the beginning of your next upkeep, you may cast this card from exile without paying its mana cost.)"),
            Card("District Mascot", "{G}", "Creature — Dog Mount",
                "This creature enters with a +1/+1 counter on it.\n{1}{G}, Remove two +1/+1 counters from this creature: Destroy target artifact.\nWhenever this " +
                "creature attacks while saddled, put a +1/+1 counter on it.\nSaddle 1", "0", "0"),
            Card("Divergent Transformations", "{6}{R}", "Instant",
                "Undaunted (This spell costs {1} less to cast for each opponent.)\nExile two target creatures. For each of those creatures, its controller " +
                "reveals cards from the top of their library until they reveal a creature card, puts that card onto the battlefield, then shuffles the " +
                "rest into their library."),
            Card("Divert Disaster", "{1}{U}", "Instant",
                "Counter target spell unless its controller pays {2}. If they do, you create a Lander token. (It's an artifact with \"{2}, {T}, Sacrifice this " +
                "token: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.\")"),
            Card("Divine Reckoning", "{2}{W}{W}", "Sorcery",
                "Each player chooses a creature they control. Destroy the rest.\nFlashback {5}{W}{W} (You may cast this card from your graveyard for its flashback " +
                "cost. Then exile it.)"),
            Card("Divine Visitation", "{3}{W}{W}", "Enchantment",
                "If one or more creature tokens would be created under your control, that many 4/4 white Angel creature tokens with flying and vigilance are " +
                "created instead."),
            Card("Diviner's Portent", "{X}{U}{U}{U}", "Instant",
                "Roll a d20 and add the number of cards in your hand.\n1—14 | Draw X cards.\n15+ | Scry X, then draw X cards."),
            Card("Djeru and Hazoret", "{2}{R}{R}{W}", "Legendary Creature — Human God",
                "As long as you have one or fewer cards in hand, Djeru and Hazoret has vigilance and haste.\nWhenever Djeru and Hazoret attacks, look at the top " +
                "six cards of your library. You may exile a legendary creature card from among them. Put the rest on the bottom of your library in a random order. " +
                "Until end of turn, you may cast the exiled card without paying its mana cost.", "5", "4"),
            Card("Doc Aurlock, Grizzled Genius", "{G}{U}", "Legendary Creature — Bear Druid",
                "Spells you cast from your graveyard or from exile cost {2} less to cast.\nPlotting cards from your hand costs {2} less.", "2", "3"),
            Card("Doc Samson, Super Psychiatrist", "{4}{G}", "Legendary Creature — Gamma Doctor Hero",
                "If you would put one or more counters on a permanent you control, put that many plus one of each of those kinds of counters on that " +
                "permanent instead.\n{T}: Add X mana of any one color, where X is Doc Samson's power.", "3", "6"),
            Card("Doctor Doom", "{4}{B}{B}", "Legendary Creature — Human Scientist Villain",
                "When Doctor Doom enters, create two 3/3 colorless Robot Villain artifact creature tokens named Doombot.\nAs long as you control an artifact " +
                "creature or a Plan, Doctor Doom has indestructible.\nAt the beginning of your end step, you draw a card and lose 1 life.", "3", "3"),
            Card("Doctor Octopus, Master Planner", "{5}{U}{B}", "Legendary Creature — Human Scientist Villain",
                "Other Villains you control get +2/+2.\nYour maximum hand size is eight.\nAt the beginning of your end step, if you have fewer than eight cards in " +
                "hand, draw cards equal to the difference.", "4", "8"),
            Card("Dogmeat, Ever Loyal", "{R}{G}{W}", "Legendary Creature — Dog",
                "When Dogmeat enters, mill five cards, then return an Aura or Equipment card from your graveyard to your hand.\nWhenever a creature you control " +
                "that's enchanted or equipped attacks, create a Junk token. (It's an artifact with \"{T}, Sacrifice this token: Exile the top card of your " +
                "library. You may play that card this turn. Activate only as a sorcery.\")", "3", "3"),
            Card("Domri, Anarch of Bolas", "{1}{R}{G}", "Legendary Planeswalker — Domri",
                "Creatures you control get +1/+0.\n+1: Add {R} or {G}. Creature spells you cast this turn can't be countered.\n−2: Target creature you control " +
                "fights target creature you don't control.", loyalty: 3),
            Card("Don't Make a Sound", "{1}{U}", "Instant",
                "Counter target spell unless its controller pays {2}. If they do, surveil 2. (Look at the top two cards of your library, then put any number of " +
                "them into your graveyard and the rest on top of your library in any order.)"),
            Card("Don't Move", "{3}{W}{W}", "Sorcery",
                "Destroy all tapped creatures. Until your next turn, whenever a creature becomes tapped, destroy it."),
            Card("Donatello, Gadget Master", "{2}{U}", "Legendary Creature — Mutant Ninja Turtle",
                "Sneak {1}{U} (You may cast this spell for {1}{U} if you also return an unblocked attacker you control to hand during the declare blockers step. " +
                "He enters tapped and attacking.)\nWhenever Donatello deals combat damage to a player, create a token that's a copy of target artifact you control.", "3", "2"),
            Card("Donatello, the Brains", "{2}{U}", "Legendary Creature — Mutant Ninja Turtle",
                "If one or more tokens would be created under your control, those tokens plus a Mutagen token are created instead.\nPartner—Character select (You " +
                "can have two commanders if both have this ability.)", "2", "4"),
            Card("Doom Blade", "{1}{B}", "Instant",
                "Destroy target nonblack creature."),
            Card("Doom Reigns Supreme", "{1}{B}", "Enchantment — Plan",
                "Whenever a Villain you control enters, each opponent loses 1 life and you gain 1 life. Put a plan counter on this enchantment.\nWhen the fifth " +
                "plan counter is put on this enchantment, sacrifice it. When you do, target opponent exiles the top five cards of their library. You may cast up " +
                "to two spells from among the exiled cards without paying their mana costs."),
            Card("Doom Weaver", "{4}{B}{B}", "Creature — Spider Horror",
                "Reach\nSoulbond (You may pair this creature with another unpaired creature when either enters. They remain paired for as long as you control both " +
                "of them.)\nAs long as Doom Weaver is paired with another creature, each of those creatures has \"When this creature dies, draw cards equal to its " +
                "power.\"", "1", "8"),
            Card("Doom's Time Platform", "{4}", "Artifact",
                "Whenever you attack, exile target nonland card from your graveyard with two time counters on it. If it doesn't have suspend, it gains suspend. " +
                "(At the beginning of your upkeep, remove a time counter. When the last is removed, you may cast it without paying its mana cost. If it's a " +
                "creature, it has haste.)"),
            Card("Doomsday", "{B}{B}{B}", "Sorcery",
                "Search your library and graveyard for five cards and exile the rest. Put the chosen cards on top of your library in any order. You lose half your " +
                "life, rounded up."),
            Card("Doomsday Excruciator", "{B}{B}{B}{B}{B}{B}", "Creature — Demon",
                "Flying\nWhen this creature enters, if it was cast, each player exiles all but the bottom six cards of their library face down.\nAt the beginning " +
                "of your upkeep, draw a card.", "6", "6"),
            Card("Doppelgang", "{X}{X}{X}{G}{U}", "Sorcery",
                "For each of X target permanents, create X tokens that are copies of that permanent."),
            Card("Doran, Besieged by Time", "{1}{W}{B}{G}", "Legendary Creature — Treefolk Druid",
                "Each creature spell you cast with toughness greater than its power costs {1} less to cast.\nWhenever a creature you control attacks or blocks, it " +
                "gets +X/+X until end of turn, where X is the difference between its power and toughness.", "0", "5"),
            Card("Doran, the Siege Tower", "{W}{B}{G}", "Legendary Creature — Treefolk Shaman",
                "Each creature assigns combat damage equal to its toughness rather than its power.", "0", "5"),
            Card("Dosan the Falling Leaf", "{1}{G}{G}", "Legendary Creature — Human Monk",
                "Players can cast spells only during their own turns.", "2", "2"),
            Card("Double Major", "{G}{U}", "Instant",
                "Copy target creature spell you control, except it isn't legendary if the spell is legendary. (A copy of a creature spell becomes a token.)"),
            Card("Doubling Cube", "{2}", "Artifact",
                "{3}, {T}: Double the amount of each type of unspent mana you have."),
            Card("Doubling Season", "{4}{G}", "Enchantment",
                "If an effect would create one or more tokens under your control, it creates twice that many of those tokens instead.\nIf an effect would put one " +
                "or more counters on a permanent you control, it puts twice that many of those counters on that permanent instead."),
            Card("Dovin, Hand of Control", "{2}{W/U}", "Legendary Planeswalker — Dovin",
                "Artifact, instant, and sorcery spells your opponents cast cost {1} more to cast.\n−1: Until your next turn, prevent all damage that would " +
                "be dealt to and dealt by target permanent an opponent controls.", loyalty: 5),
            Card("Dr. Eggman", "{2}{U}{B}{R}", "Legendary Creature — Human Scientist",
                "Flying\nAt the beginning of your end step, draw a card. Then each opponent faces a villainous choice — That player discards a card, or " +
                "you may put a Construct, Robot, or Vehicle card from your hand onto the battlefield.", "3", "6"),
            Card("Drag to the Roots", "{2}{B}{G}", "Instant",
                "Delirium — This spell costs {2} less to cast as long as there are four or more card types among cards in your graveyard.\nDestroy target nonland " +
                "permanent."),
            Card("Dragon Broodmother", "{2}{R}{R}{R}{G}", "Creature — Dragon",
                "Flying\nAt the beginning of each upkeep, create a 1/1 red and green Dragon creature token with flying and devour 2. (As the token enters, you may " +
                "sacrifice any number of creatures. It enters with twice that many +1/+1 counters on it.)", "4", "4"),
            Card("Dragonback Assault", "{3}{G}{U}{R}", "Enchantment",
                "When this enchantment enters, it deals 3 damage to each creature and each planeswalker.\nLandfall — Whenever a land you control enters, create a " +
                "4/4 red Dragon creature token with flying."),
            Card("Dragonborn Champion", "{2}{R}{G}", "Creature — Dragon Warrior",
                "Trample\nWhenever a source you control deals 5 or more damage to a player, draw a card.", "5", "3"),
            Card("Dragonfire Blade", "{1}", "Artifact — Equipment",
                "Equipped creature gets +2/+2 and has hexproof from monocolored.\nEquip {4}. This ability costs {1} less to activate for each color of the " +
                "creature it targets."),
            Card("Dragonhawk, Fate's Tempest", "{3}{R}{R}", "Legendary Creature — Bird Dragon",
                "Flying\nWhenever Dragonhawk enters or attacks, exile the top X cards of your library, where X is the number of creatures you control with power 4 " +
                "or greater. You may play those cards until your next end step. At the beginning of your next end step, Dragonhawk deals 2 damage to each opponent " +
                "for each of those cards that are still exiled.", "5", "5"),
            Card("Dragonlord Kolaghan", "{4}{B}{R}", "Legendary Creature — Elder Dragon",
                "Flying, haste\nOther creatures you control have haste.\nWhenever an opponent casts a creature or planeswalker spell with the same name as a card " +
                "in their graveyard, that player loses 10 life.", "6", "5"),
            Card("Dragonlord Silumgar", "{4}{U}{B}", "Legendary Creature — Elder Dragon",
                "Flying, deathtouch\nWhen Dragonlord Silumgar enters, gain control of target creature or planeswalker for as long as you control Dragonlord " +
                "Silumgar.", "3", "5"),
            Card("Dragoon's Lance", "{1}{W}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +1/+0 and is " +
                "a Knight in addition to its other types.\nDuring your turn, equipped creature has flying.\nGae Bolg — Equip {4}"),
            Card("Drana and Linvala", "{1}{W}{W}{B}", "Legendary Creature — Vampire Angel",
                "Flying, vigilance\nActivated abilities of creatures your opponents control can't be activated.\nDrana and Linvala has all activated abilities of " +
                "all creatures your opponents control. You may spend mana as though it were mana of any color to activate those abilities.", "3", "4"),
            Card("Drannith Magistrate", "{1}{W}", "Creature — Human Wizard",
                "Your opponents can't cast spells from anywhere other than their hands.", "1", "3"),
            Card("Dread Summons", "{X}{B}{B}", "Sorcery",
                "Each player mills X cards. For each creature card put into a graveyard this way, you create a tapped 2/2 black Zombie creature token. (To mill a " +
                "card, a player puts the top card of their library into their graveyard.)"),
            Card("Dread Tiller", "{1}{B}{G}", "Artifact Creature — Scarecrow",
                "When this creature enters, put a -1/-1 counter on target creature.\nWhenever a creature with a -1/-1 counter on it dies, you may put a land card " +
                "from your hand or graveyard onto the battlefield tapped.", "2", "4"),
            Card("Dreadhound", "{4}{B}{B}", "Creature — Demon Dog",
                "When this creature enters, mill three cards. (Put the top three cards of your library into your graveyard.)\nWhenever a creature dies or a " +
                "creature card is put into a graveyard from a library, each opponent loses 1 life.", "6", "6"),
            Card("Dreadmaw's Ire", "{R}", "Instant",
                "Until end of turn, target attacking creature gets +2/+2 and gains trample and \"Whenever this creature deals combat damage to a player, destroy " +
                "target artifact that player controls.\""),
            Card("Dreadship Reef", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Put a storage counter on this land.\n{1}, Remove X storage counters from this land: Add X mana in any combination of {U} " +
                "and/or {B}."),
            Card("Dream Cache", "{2}{U}", "Sorcery",
                "Draw three cards, then put two cards from your hand both on top of your library or both on the bottom of your library."),
            Card("Dream's Grip", "{U}", "Instant",
                "Choose one —\n• Tap target permanent.\n• Untap target permanent.\nEntwine {1} (Choose both if you pay the entwine cost.)"),
            Card("Dream-Thief's Bandana", "{2}", "Artifact — Equipment",
                "Whenever equipped creature deals combat damage to a player, look at the top card of their library, then exile it face down. For as long as it " +
                "remains exiled, you may play it, and mana of any type can be spent to cast that spell.\nEquip {1}"),
            Card("Dreamdew Entrancer", "{2}{G}{U}", "Creature — Frog Wizard",
                "Reach\nWhen this creature enters, tap up to one target creature and put three stun counters on it. If you control that creature, draw two cards.", "3", "4"),
            Card("Dreamtail Heron", "{4}{U}", "Creature — Elemental Bird",
                "Mutate {3}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nFlying\nWhenever this creature mutates, draw a card.", "3", "4"),
            Card("Dromoka's Command", "{G}{W}", "Instant",
                "Choose two —\n• Prevent all damage target instant or sorcery spell would deal this turn.\n• Target player sacrifices an enchantment of their " +
                "choice.\n• Put a +1/+1 counter on target creature.\n• Target creature you control fights target creature you don't control."),
            Card("Dromoka, the Eternal", "{3}{G}{W}", "Legendary Creature — Dragon",
                "Flying\nWhenever a Dragon you control attacks, bolster 2. (Choose a creature with the least toughness among creatures you control and put two " +
                "+1/+1 counters on it.)", "5", "5"),
            Card("Drownyard Temple", "", "Land",
                "{T}: Add {C}.\n{3}: Return this card from your graveyard to the battlefield tapped."),
            Card("Druid of Purification", "{3}{G}", "Creature — Human Druid",
                "When this creature enters, starting with you, each player may choose an artifact or enchantment you don't control. Destroy each permanent chosen " +
                "this way.", "2", "3"),
            Card("Dryad of the Ilysian Grove", "{2}{G}", "Enchantment Creature — Nymph Dryad",
                "You may play an additional land on each of your turns.\nLands you control are every basic land type in addition to their other types.", "2", "4"),
            Card("Dual Strike", "{R}{R}", "Instant",
                "When you next cast an instant or sorcery spell with mana value 4 or less this turn, copy that spell. You may choose new targets for the " +
                "copy.\nForetell {R} (During your turn, you may pay {2} and exile this card from your hand face down. Cast it on a later turn for its foretell " +
                "cost.)"),
            Card("Dualcaster Mage", "{1}{R}{R}", "Creature — Human Wizard",
                "Flash\nWhen this creature enters, copy target instant or sorcery spell. You may choose new targets for the copy.", "2", "2"),
            Card("Duke Ulder Ravengard", "{4}{R}{W}", "Legendary Creature — Human Noble Soldier",
                "At the beginning of combat on your turn, another target creature you control gains haste and myriad until end of turn. (Whenever it attacks, for " +
                "each opponent other than defending player, you may create a token copy that's tapped and attacking that player or a planeswalker they control. " +
                "Exile the tokens at end of combat.)", "5", "5"),
            Card("Duneblast", "{4}{W}{B}{G}", "Sorcery",
                "Choose up to one creature. Destroy the rest."),
            Card("Dungeon Delver", "{1}{U}", "Legendary Enchantment — Background",
                "Commander creatures you own have \"Room abilities of dungeons you own trigger an additional time.\""),
            Card("Dungeon Descent", "", "Land",
                "This land enters tapped.\n{T}: Add {C}.\n{4}, {T}, Tap an untapped legendary creature you control: Venture into the dungeon. Activate only as a " +
                "sorcery. (Enter the first room or advance to the next room.)"),
            Card("Dungeon Map", "{3}", "Artifact",
                "{T}: Add {C}.\n{3}, {T}: Venture into the dungeon. Activate only as a sorcery. (Enter the first room or advance to the next room.)"),
            Card("Duress", "{B}", "Sorcery",
                "Target opponent reveals their hand. You choose a noncreature, nonland card from it. That player discards that card."),
            Card("Dusk Legion Duelist", "{1}{W}", "Creature — Vampire Soldier",
                "Vigilance\nWhenever one or more +1/+1 counters are put on this creature, draw a card. This ability triggers only once each turn.", "2", "2"),
            Card("Duskmantle Guildmage", "{U}{B}", "Creature — Human Wizard",
                "{1}{U}{B}: Whenever a card is put into an opponent's graveyard from anywhere this turn, that player loses 1 life.\n{2}{U}{B}: Target player mills " +
                "two cards.", "2", "2"),
            Card("Dwalin, Weaponmaster", "{1}{R/W}", "Legendary Creature — Dwarf Warrior",
                "First strike\nWhenever Dwalin enters or attacks, put a hone counter on each Equipment you control. (Each hone counter on an Equipment grants " +
                "+1/+0 to equipped creature.)", "2", "1"),
            Card("Dwarven Mauler", "{R}", "Creature — Dwarf Warrior",
                "Equip abilities you activate that target this creature cost {2} less to activate.", "2", "1"),
            Card("Dwarven Mine", "", "Land — Mountain",
                "({T}: Add {R}.)\nThis land enters tapped unless you control three or more other Mountains.\nWhen this land enters untapped, create a 1/1 " +
                "red Dwarf creature token."),
            Card("Dwarven Recruiter", "{2}{R}", "Creature — Dwarf",
                "When this creature enters, search your library for any number of Dwarf cards, reveal them, then shuffle and put those cards on top in any order.", "2", "2"),
            Card("Dwarven Scorcher", "{R}", "Creature — Dwarf",
                "Sacrifice this creature: This creature deals 1 damage to target creature unless that creature's controller has this creature deal 2 " +
                "damage to them.", "1", "1"),
            Card("Dáin Ironfoot", "{2}{R}", "Legendary Creature — Dwarf Warrior",
                "When Dáin enters, create a colorless Equipment artifact token named Axe with \"Equipped creature gets +1/+0\" and equip {2}. When you do, attach " +
                "it to target creature you control.\nWhenever Dáin attacks, each equipped attacking creature gains double strike until end of turn.", "1", "4"),
            Card("Dáin, Lord of the Iron Hills", "{1}{W}", "Legendary Creature — Dwarf Noble",
                "Vigilance\nStoried (If you control three or more artifacts, legendaries, and/or Sagas, you have an enduring story for the rest of the game.)\nAs " +
                "long as you have an enduring story, creatures can't attack you unless their controller pays {1} for each of those creatures.", "2", "2"),
            Card("Eagle Vision", "{4}{U}", "Sorcery",
                "Freerunning {1}{U} (You may cast this spell for its freerunning cost if you dealt combat damage to a player this turn with an Assassin or " +
                "commander.)\nDraw three cards."),
            Card("Earth-Cult Elemental", "{4}{R}{R}", "Creature — Elemental",
                "Siege Monster — When this creature enters, roll a d20.\n1—9 | Each player sacrifices a permanent of their choice.\n10—19 | Each opponent " +
                "sacrifices a permanent of their choice.\n20 | Each opponent sacrifices two permanents of their choice.", "6", "6"),
            Card("Eater of Days", "{4}", "Artifact Creature — Leviathan",
                "Flying, trample\nWhen this creature enters, you skip your next two turns.", "9", "8"),
            Card("Eater of Virtue", "{1}", "Legendary Artifact — Equipment",
                "Whenever equipped creature dies, exile it.\nEquipped creature gets +2/+0.\nAs long as a card exiled with Eater of Virtue has flying, equipped " +
                "creature has flying. The same is true for first strike, double strike, deathtouch, haste, hexproof, indestructible, lifelink, menace, protection, " +
                "reach, trample, and vigilance.\nEquip {1}"),
            Card("Ebonblade Reaper", "{2}{B}", "Creature — Human Cleric",
                "Whenever this creature attacks, you lose half your life, rounded up.\nWhenever this creature deals combat damage to a player, that player loses " +
                "half their life, rounded up.\nMorph {3}{B}{B} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph " +
                "cost.)", "1", "1"),
            Card("Ebondeath, Dracolich", "{2}{B}{B}", "Legendary Creature — Zombie Dragon",
                "Flash\nFlying\nEbondeath enters tapped.\nYou may cast this card from your graveyard if a creature not named Ebondeath, Dracolich died this turn.", "5", "2"),
            Card("Ebony Fly", "{2}", "Artifact",
                "This artifact enters tapped.\n{T}: Add {C}.\n{4}: Roll a d6. Until end of turn, you may have this artifact become an X/X Insect artifact creature " +
                "with flying, where X is the result.\nWhenever this artifact attacks, another target attacking creature gains flying until end of turn."),
            Card("Echo of Eons", "{4}{U}{U}", "Sorcery",
                "Each player shuffles their hand and graveyard into their library, then draws seven cards.\nFlashback {2}{U} (You may cast this card from your " +
                "graveyard for its flashback cost. Then exile it.)"),
            Card("Echo, Perceptive Prodigy", "{2}{U}", "Legendary Creature — Human Hero",
                "Vigilance\n{1}, {T}: Copy target activated or triggered ability you control from a creature source. You may choose new targets for the copy. " +
                "(Mana abilities can't be targeted.)", "1", "4"),
            Card("Echocasting Symposium", "{4}{U}{U}", "Sorcery — Lesson",
                "Target player creates a token that's a copy of target creature you control.\nParadigm (Then exile this spell. After you first resolve a spell " +
                "with this name, you may cast a copy of it from exile without paying its mana cost at the beginning of each of your first main phases.)"),
            Card("Echoes of Eternity", "{3}{C}{C}{C}", "Kindred Enchantment — Eldrazi",
                "If a triggered ability of a colorless spell you control or another colorless permanent you control triggers, that ability triggers an additional " +
                "time.\nWhenever you cast a colorless spell, copy it. You may choose new targets for the copy. (A copy of a permanent spell becomes a token.)"),
            Card("Echoing Deeps", "", "Land — Cave",
                "You may have this land enter tapped as a copy of any land card in a graveyard, except it's a Cave in addition to its other types.\n{T}: Add {C}."),
            Card("Echoing Return", "{B}", "Sorcery",
                "Return target creature card and all other cards with the same name as that card from your graveyard to your hand."),
            Card("Echoing Truth", "{1}{U}", "Instant",
                "Return target nonland permanent and all other permanents with the same name as that permanent to their owners' hands."),
            Card("Eden, Seat of the Sanctum", "", "Land — Town",
                "{T}: Add {C}.\n{5}, {T}: Mill two cards. Then you may sacrifice this land. When you do, return another target permanent card from your graveyard " +
                "to your hand."),
            Card("Edgar Markov", "{3}{R}{W}{B}", "Legendary Creature — Vampire Knight",
                "Eminence — Whenever you cast another Vampire spell, if Edgar is in the command zone or on the battlefield, create a 1/1 black Vampire creature " +
                "token.\nFirst strike, haste\nWhenever Edgar attacks, put a +1/+1 counter on each Vampire you control.", "4", "4"),
            Card("Edgar, King of Figaro", "{4}{U}{U}", "Legendary Creature — Human Artificer Noble",
                "When Edgar enters, draw a card for each artifact you control.\nTwo-Headed Coin — The first time you flip one or more coins each turn, " +
                "those coins come up heads and you win those flips.", "4", "5"),
            Card("Edgewall Inn", "", "Land",
                "This land enters tapped.\nAs this land enters, choose a color.\n{T}: Add one mana of the chosen color.\n{3}, {T}, Sacrifice this land: " +
                "Return target card that has an Adventure from your graveyard to your hand."),
            Card("Edric, Spymaster of Trest", "{1}{G}{U}", "Legendary Creature — Elf Rogue",
                "Whenever a creature deals combat damage to one of your opponents, its controller may draw a card.", "2", "2"),
            Card("Eerie Interference", "{2}{W}", "Instant",
                "Prevent all damage that would be dealt to you and creatures you control this turn by creatures."),
            Card("Eerie Interlude", "{2}{W}", "Instant",
                "Exile any number of target creatures you control. Return those cards to the battlefield under their owner's control at the beginning of the next " +
                "end step."),
            Card("Eerie Ultimatum", "{W}{W}{B}{B}{B}{G}{G}", "Sorcery",
                "Return any number of permanent cards with different names from your graveyard to the battlefield."),
            Card("Eidolon of Countless Battles", "{1}{W}{W}", "Enchantment Creature — Spirit",
                "Bestow {2}{W}{W} (If you cast this card for its bestow cost, it's an Aura spell with enchant creature. It becomes a creature again if it's not " +
                "attached.)\nThis creature and enchanted creature each get +1/+1 for each creature you control and +1/+1 for each Aura you control.", "0", "0"),
            Card("Eiganjo Castle", "", "Legendary Land",
                "{T}: Add {W}.\n{W}, {T}: Prevent the next 2 damage that would be dealt to target legendary creature this turn."),
            Card("Eiganjo, Seat of the Empire", "", "Legendary Land",
                "{T}: Add {W}.\nChannel — {2}{W}, Discard this card: It deals 4 damage to target attacking or blocking creature. This ability costs {1} less to " +
                "activate for each legendary creature you control."),
            Card("Eladamri's Vineyard", "{G}", "Enchantment",
                "At the beginning of each player's first main phase, that player adds {G}{G}."),
            Card("Eladamri, Korvecdal", "{1}{G}{G}", "Legendary Creature — Elf Warrior",
                "You may look at the top card of your library any time.\nYou may cast creature spells from the top of your library.\n{G}, {T}, Tap two untapped " +
                "creatures you control: Reveal a card from your hand or the top card of your library. If you reveal a creature card this way, put it onto the " +
                "battlefield. Activate only during your turn.", "3", "3"),
            Card("Elder Deep-Fiend", "{8}", "Creature — Eldrazi Octopus",
                "Flash\nEmerge {5}{U}{U} (You may cast this spell by sacrificing a creature and paying the emerge cost reduced by that creature's mana " +
                "value.)\nWhen you cast this spell, tap up to four target permanents.", "5", "6"),
            Card("Eldritch Evolution", "{1}{G}{G}", "Sorcery",
                "As an additional cost to cast this spell, sacrifice a creature.\nSearch your library for a creature card with mana value X or less, where X is 2 " +
                "plus the sacrificed creature's mana value. Put that card onto the battlefield, then shuffle. Exile Eldritch Evolution."),
            Card("Electro, Assaulting Battery", "{1}{R}{R}", "Legendary Creature — Human Villain",
                "Flying\nYou don't lose unspent red mana as steps and phases end.\nWhenever you cast an instant or sorcery spell, add {R}.\nWhen Electro leaves " +
                "the battlefield, you may pay {X}. When you do, he deals X damage to target player.", "2", "3"),
            Card("Electroduplicate", "{2}{R}", "Sorcery",
                "Create a token that's a copy of target creature you control, except it has haste and \"At the beginning of the end step, sacrifice this " +
                "token.\"\nFlashback {2}{R}{R} (You may cast this card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Electrolyze", "{1}{U}{R}", "Instant",
                "Electrolyze deals 2 damage divided as you choose among one or two targets.\nDraw a card."),
            Card("Elegy Acolyte", "{2}{B}{B}", "Creature — Human Cleric",
                "Lifelink\nWhenever one or more creatures you control deal combat damage to a player, you draw a card and lose 1 life.\nVoid — At the beginning of " +
                "your end step, if a nonland permanent left the battlefield this turn or a spell was warped this turn, create a 2/2 colorless Robot artifact " +
                "creature token.", "4", "4"),
            Card("Elemental Teachings", "{4}{G}", "Instant — Lesson",
                "Search your library for up to four land cards with different names and reveal them. An opponent chooses two of those cards. Put the chosen cards " +
                "into your graveyard and the rest onto the battlefield tapped, then shuffle."),
            Card("Elenda and Azor", "{3}{W}{U}{B}", "Legendary Creature — Vampire Knight Sphinx",
                "Flying, ward {2}\nWhenever Elenda and Azor attacks, you may pay {X}{W}{U}{B}. If you do, draw X cards.\nAt the beginning of each end " +
                "step, you may pay 4 life. If you do, create a number of 1/1 black Vampire Knight creature tokens with lifelink equal to the number of " +
                "cards you've drawn this turn.", "6", "6"),
            Card("Elesh Norn, Grand Cenobite", "{5}{W}{W}", "Legendary Creature — Phyrexian Praetor",
                "Vigilance\nOther creatures you control get +2/+2.\nCreatures your opponents control get -2/-2.", "4", "7"),
            Card("Elesh Norn, Mother of Machines", "{4}{W}", "Legendary Creature — Phyrexian Praetor",
                "Vigilance\nIf a permanent entering causes a triggered ability of a permanent you control to trigger, that ability triggers an additional " +
                "time.\nPermanents entering don't cause abilities of permanents your opponents control to trigger.", "4", "7"),
            Card("Elite Scaleguard", "{4}{W}", "Creature — Human Soldier",
                "When this creature enters, bolster 2. (Choose a creature with the least toughness among creatures you control and put two +1/+1 counters on " +
                "it.)\nWhenever a creature you control with a +1/+1 counter on it attacks, tap target creature defending player controls.", "2", "3"),
            Card("Elsha of the Infinite", "{2}{U}{R}{W}", "Legendary Creature — Djinn Monk",
                "Prowess (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)\nYou may look at the top card of your " +
                "library any time.\nYou may cast noncreature spells from the top of your library. If you cast a spell this way, you may cast it as though " +
                "it had flash.", "3", "3"),
            Card("Elspeth Conquers Death", "{3}{W}{W}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Exile target permanent an opponent controls with " +
                "mana value 3 or greater.\nII — Noncreature spells your opponents cast cost {2} more to cast until your next turn.\nIII — Return target creature " +
                "or planeswalker card from your graveyard to the battlefield. Put a +1/+1 counter or a loyalty counter on it."),
            Card("Elspeth Tirel", "{3}{W}{W}", "Legendary Planeswalker — Elspeth",
                "+2: You gain 1 life for each creature you control.\n−2: Create three 1/1 white Soldier creature tokens.\n−5: Destroy all other permanents except " +
                "for lands and tokens.", loyalty: 4),
            Card("Elven Farsight", "{G}", "Sorcery",
                "Scry 3, then you may reveal the top card of your library. If a creature card is revealed this way, draw a card."),
            Card("Elven Passage", "", "Land",
                "{T}, Pay 1 life, Sacrifice this land: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle. You may behold " +
                "an Elf. If you do, untap that land. (To behold an Elf, choose an Elf you control or reveal an Elf card from your hand.)"),
            Card("Elvish Archdruid", "{1}{G}{G}", "Creature — Elf Druid",
                "Other Elf creatures you control get +1/+1.\n{T}: Add {G} for each Elf you control.", "2", "2"),
            Card("Elvish Spirit Guide", "{2}{G}", "Creature — Elf Spirit",
                "Exile this card from your hand: Add {G}.", "2", "2"),
            Card("Emergence Zone", "", "Land",
                "{T}: Add {C}.\n{1}, {T}, Sacrifice this land: You may cast spells this turn as though they had flash."),
            Card("Emergent Ultimatum", "{B}{B}{G}{G}{G}{U}{U}", "Sorcery",
                "Search your library for up to three monocolored cards with different names and exile them. An opponent chooses one of those cards. " +
                "Shuffle that card into your library. You may cast the other cards without paying their mana costs. Exile Emergent Ultimatum."),
            Card("Emergent Woodwurm", "{6}{G}", "Creature — Wurm",
                "Backup 3 (When this creature enters, put three +1/+1 counters on target creature. If that's another creature, it gains the following ability " +
                "until end of turn.)\nWhenever this creature attacks, look at the top X cards of your library, where X is its power. You may put a permanent card " +
                "with mana value X or less from among them onto the battlefield. Put the rest on the bottom of your library in a random order.", "4", "4"),
            Card("Emeria Shepherd", "{5}{W}{W}", "Creature — Angel",
                "Flying\nLandfall — Whenever a land you control enters, you may return target nonland permanent card from your graveyard to your hand. If that " +
                "land is a Plains, you may return that nonland permanent card to the battlefield instead.", "4", "4"),
            Card("Emissary Green", "{4}{G}", "Legendary Creature — Human Advisor",
                "Whenever Emissary Green attacks, starting with you, each player votes for profit or security. You create a number of Treasure tokens equal to " +
                "twice the number of profit votes. Put a number of +1/+1 counters on each creature you control equal to the number of security votes.", "3", "3"),
            Card("Emry, Lurker of the Loch", "{2}{U}", "Legendary Creature — Merfolk Wizard",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nWhen Emry enters, mill four cards.\n{T}: Choose target " +
                "artifact card in your graveyard. You may cast that card this turn. (You still pay its costs. Timing rules still apply.)", "1", "2"),
            Card("Endless Evil", "{2}{U}", "Enchantment — Aura",
                "Enchant creature you control\nAt the beginning of your upkeep, create a token that's a copy of enchanted creature, except the token is 1/1.\nWhen " +
                "enchanted creature dies, if that creature was a Horror, return this card to its owner's hand."),
            Card("Endless Foot Assault", "{2}{W}", "Enchantment",
                "Squad {1}{W} (As an additional cost to cast this spell, you may pay {1}{W} any number of times. When this enchantment enters, create that many " +
                "tokens that are copies of it.)\nWhenever you attack, for each opponent, create a 1/1 black Ninja creature token that's tapped and attacking that " +
                "player."),
            Card("Endrek Sahr, Master Breeder", "{4}{B}", "Legendary Creature — Human Wizard",
                "Whenever you cast a creature spell, create X 1/1 black Thrull creature tokens, where X is that spell's mana value.\nWhen you control " +
                "seven or more Thrulls, sacrifice Endrek Sahr.", "2", "2"),
            Card("Enduring Curiosity", "{2}{U}{U}", "Enchantment Creature — Cat Glimmer",
                "Flash\nWhenever a creature you control deals combat damage to a player, draw a card.\nWhen Enduring Curiosity dies, if it was a creature, return " +
                "it to the battlefield under its owner's control. It's an enchantment. (It's not a creature.)", "4", "3"),
            Card("Enduring Innocence", "{1}{W}{W}", "Enchantment Creature — Sheep Glimmer",
                "Lifelink\nWhenever one or more other creatures you control with power 2 or less enter, draw a card. This ability triggers only once each " +
                "turn.\nWhen Enduring Innocence dies, if it was a creature, return it to the battlefield under its owner's control. It's an enchantment. (It's not " +
                "a creature.)", "2", "1"),
            Card("Enduring Tenacity", "{2}{B}{B}", "Enchantment Creature — Snake Glimmer",
                "Whenever you gain life, target opponent loses that much life.\nWhen Enduring Tenacity dies, if it was a creature, return it to the battlefield " +
                "under its owner's control. It's an enchantment. (It's not a creature.)", "4", "3"),
            Card("Enduring Vitality", "{1}{G}{G}", "Enchantment Creature — Elk Glimmer",
                "Vigilance\nCreatures you control have \"{T}: Add one mana of any color.\"\nWhen Enduring Vitality dies, if it was a creature, return it to the " +
                "battlefield under its owner's control. It's an enchantment. (It's not a creature.)", "3", "3"),
            Card("Energybending", "{2}", "Instant — Lesson",
                "Lands you control gain all basic land types until end of turn.\nDraw a card."),
            Card("Enigma Sphinx", "{4}{W}{U}{B}", "Artifact Creature — Sphinx",
                "Flying\nWhen this creature is put into your graveyard from the battlefield, put it into your library third from the top.\nCascade (When " +
                "you cast this spell, exile cards from the top of your library until you exile a nonland card that costs less. You may cast it without " +
                "paying its mana cost. Put the exiled cards on the bottom in a random order.)", "5", "4"),
            Card("Ensoul Artifact", "{1}{U}", "Enchantment — Aura",
                "Enchant artifact\nEnchanted artifact is a creature with base power and toughness 5/5 in addition to its other types."),
            Card("Entangler", "{2}{W}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature can block any number of creatures."),
            Card("Enter the Avatar State", "{W}", "Instant — Lesson",
                "Until end of turn, target creature you control becomes an Avatar in addition to its other types and gains flying, first strike, lifelink, and " +
                "hexproof. (A creature with hexproof can't be the target of spells or abilities your opponents control.)"),
            Card("Enter the Infinite", "{8}{U}{U}{U}{U}", "Sorcery",
                "Draw cards equal to the number of cards in your library, then put a card from your hand on top of your library. You have no maximum hand size " +
                "until your next turn."),
            Card("Entity Tracker", "{2}{U}", "Creature — Human Scout",
                "Flash\nEerie — Whenever an enchantment you control enters and whenever you fully unlock a Room, draw a card.", "2", "3"),
            Card("Entropic Battlecruiser", "{3}{B}", "Artifact — Spacecraft",
                "Station (Tap another creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a sorcery. It's an artifact " +
                "creature at 8+.)\n1+ | Whenever an opponent discards a card, they lose 3 life.\n8+ | Flying, deathtouch\nWhenever this Spacecraft attacks, each " +
                "opponent discards a card. Each opponent who can't loses 3 life.", "3", "10"),
            Card("Eon Hub", "{5}", "Artifact",
                "Players skip their upkeep steps."),
            Card("Ephara, God of the Polis", "{2}{W}{U}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to white and blue is less than seven, Ephara isn't a creature.\nAt the beginning of each upkeep, if you " +
                "had another creature enter the battlefield under your control last turn, draw a card.", "6", "5"),
            Card("Ephemerate", "{W}", "Instant",
                "Exile target creature you control, then return it to the battlefield under its owner's control.\nRebound (If you cast this spell from your hand, " +
                "exile it as it resolves. At the beginning of your next upkeep, you may cast this card from exile without paying its mana cost.)"),
            Card("Epic Experiment", "{X}{U}{R}", "Sorcery",
                "Exile the top X cards of your library. You may cast instant and sorcery spells with mana value X or less from among them without paying their " +
                "mana costs. Then put all cards exiled this way that weren't cast into your graveyard."),
            Card("Erdwal Illuminator", "{1}{U}", "Creature — Spirit",
                "Flying\nWhenever you investigate for the first time each turn, investigate an additional time.", "1", "3"),
            Card("Eriette of the Charmed Apple", "{1}{W}{B}", "Legendary Creature — Human Warlock",
                "Each creature that's enchanted by an Aura you control can't attack you or planeswalkers you control.\nAt the beginning of your end step, each " +
                "opponent loses X life and you gain X life, where X is the number of Auras you control.", "2", "4"),
            Card("Eris, Roar of the Storm", "{8}{U}{R}", "Legendary Creature — Elemental Warlock",
                "This spell costs {2} less to cast for each different mana value among instant and sorcery cards in your graveyard.\nFlying, prowess\nWhenever you " +
                "cast your second spell each turn, create a 4/4 red Dragon Elemental creature token with flying and prowess.", "4", "4"),
            Card("Errant and Giada", "{1}{W}{U}", "Legendary Creature — Human Angel",
                "Flash\nFlying\nYou may look at the top card of your library any time.\nYou may cast spells with flash or flying from the top of your " +
                "library.", "2", "3"),
            Card("Errant, Street Artist", "{U}", "Legendary Creature — Human Rogue",
                "Flash\nDefender, haste\n{1}{U}, {T}: Copy target spell you control that wasn't cast. You may choose new targets for the copy.", "0", "3"),
            Card("Ertai Resurrected", "{2}{U}{B}", "Legendary Creature — Phyrexian Human Wizard",
                "Flash\nWhen Ertai Resurrected enters, choose up to one —\n• Counter target spell, activated ability, or triggered ability. Its controller draws a " +
                "card.\n• Destroy another target creature or planeswalker. Its controller draws a card.", "3", "2"),
            Card("Ertai's Scorn", "{1}{U}{U}", "Instant",
                "This spell costs {U} less to cast if an opponent cast two or more spells this turn.\nCounter target spell."),
            Card("Ertha Jo, Frontier Mentor", "{2}{R}{W}", "Legendary Creature — Kor Advisor",
                "When Ertha Jo enters, create a 1/1 red Mercenary creature token with \"{T}: Target creature you control gets +1/+0 until end of turn. " +
                "Activate only as a sorcery.\"\nWhenever you activate an ability that targets a creature or player, copy that ability. You may choose new " +
                "targets for the copy.", "2", "4"),
            Card("Eruth, Tormented Prophet", "{1}{U}{R}", "Legendary Creature — Human Wizard",
                "If you would draw a card, exile the top two cards of your library instead. You may play those cards this turn.", "2", "4"),
            Card("Esior, Wardwing Familiar", "{1}{U}", "Legendary Creature — Bird",
                "Flying\nSpells your opponents cast that target one or more commanders you control cost {3} more to cast.\nPartner (You can have two commanders if " +
                "both have partner.)", "1", "3"),
            Card("Esper Sentinel", "{W}", "Artifact Creature — Human Soldier",
                "Whenever an opponent casts their first noncreature spell each turn, draw a card unless that player pays {X}, where X is this creature's power.", "1", "1"),
            Card("Essence Channeler", "{1}{W}", "Creature — Bat Cleric",
                "As long as you've lost life this turn, this creature has flying and vigilance.\nWhenever you gain life, put a +1/+1 counter on this " +
                "creature.\nWhen this creature dies, put its counters on target creature you control.", "2", "1"),
            Card("Essence Flux", "{U}", "Instant",
                "Exile target creature you control, then return that card to the battlefield under its owner's control. If it's a Spirit, put a +1/+1 counter on it."),
            Card("Essence of Orthodoxy", "{3}{W}{W}", "Creature — Phyrexian",
                "Flying\nWhenever this creature or another Phyrexian you control enters, incubate 2. (Create an Incubator token with two +1/+1 counters on it and " +
                "\"{2}: Transform this token.\" It transforms into a 0/0 Phyrexian artifact creature.)", "3", "3"),
            Card("Etali, Primal Storm", "{4}{R}{R}", "Legendary Creature — Elder Dinosaur",
                "Whenever Etali attacks, exile the top card of each player's library, then you may cast any number of spells from among those cards without paying " +
                "their mana costs.", "6", "6"),
            Card("Etched Oracle", "{4}", "Artifact Creature — Wizard",
                "Sunburst (This creature enters with a +1/+1 counter on it for each color of mana spent to cast it.)\n{1}, Remove four +1/+1 counters from this " +
                "creature: Target player draws three cards.", "0", "0"),
            Card("Eternal Scourge", "{3}", "Creature — Eldrazi Horror",
                "You may cast this card from exile.\nWhen this creature becomes the target of a spell or ability an opponent controls, exile this creature.", "3", "3"),
            Card("Eternity Vessel", "{6}", "Artifact",
                "This artifact enters with X charge counters on it, where X is your life total.\nLandfall — Whenever a land you control enters, you may " +
                "have your life total become the number of charge counters on this artifact."),
            Card("Ethereal Investigator", "{3}{U}", "Creature — Spirit",
                "Flying\nWhen this creature enters, investigate X times, where X is the number of opponents you have. (To investigate, create a Clue token. It's " +
                "an artifact with \"{2}, Sacrifice this token: Draw a card.\")\nWhenever you draw your second card each turn, create a 1/1 white Spirit creature " +
                "token with flying.", "2", "3"),
            Card("Ethersworn Canonist", "{1}{W}", "Artifact Creature — Human Cleric",
                "Each player who has cast a nonartifact spell this turn can't cast additional nonartifact spells.", "2", "2"),
            Card("Eumidian Hatchery", "", "Land",
                "{T}, Pay 1 life: Add {B}. Put a hatchling counter on this land.\nWhen this land is put into a graveyard from the battlefield, for each hatchling " +
                "counter on it, create a 1/1 black Insect creature token with flying."),
            Card("Everflowing Chalice", "{0}", "Artifact",
                "Multikicker {2} (You may pay an additional {2} any number of times as you cast this spell.)\nThis artifact enters with a charge counter on it for " +
                "each time it was kicked.\n{T}: Add {C} for each charge counter on this artifact."),
            Card("Everlasting Torment", "{2}{B/R}", "Enchantment",
                "Players can't gain life.\nDamage can't be prevented.\nAll damage is dealt as though its source had wither. (A source with wither deals " +
                "damage to creatures in the form of -1/-1 counters.)"),
            Card("Everybody Lives!", "{1}{W}", "Instant",
                "All creatures gain hexproof and indestructible until end of turn. Players gain hexproof until end of turn. Players can't lose life this turn and " +
                "players can't lose the game or win the game this turn."),
            Card("Evie Frye", "{1}{U}", "Legendary Creature — Human Assassin",
                "Partner with Jacob Frye (When this creature enters, target player may put Jacob into their hand from their library, then shuffle.)\n{1}, " +
                "{T}: Draw a card, then discard a card. When you discard a creature card this way, target creature you control can't be blocked this turn.", "2", "1"),
            Card("Evil Twin", "{2}{U}{B}", "Creature — Shapeshifter",
                "You may have this creature enter as a copy of any creature on the battlefield, except it has \"{U}{B}, {T}: Destroy target creature with the same " +
                "name as this creature.\"", "0", "0"),
            Card("Evolution Witness", "{2}{G}", "Creature — Elf Shaman Mutant",
                "{1}{G}: Adapt 2. (If this creature has no +1/+1 counters on it, put two +1/+1 counters on it.)\nWhenever one or more +1/+1 counters are put on " +
                "this creature, return target permanent card from your graveyard to your hand.", "2", "1"),
            Card("Evolutionary Escalation", "{1}{G}", "Enchantment",
                "At the beginning of your upkeep, put three +1/+1 counters on target creature you control and three +1/+1 counters on target creature an " +
                "opponent controls."),
            Card("Exalted Flamer of Tzeentch", "{2}{U}{R}", "Creature — Demon",
                "Sorcerous Inspiration — At the beginning of your upkeep, return an instant or sorcery card at random from your graveyard to your hand.\nFire of " +
                "Tzeentch — Whenever you cast an instant or sorcery spell, this creature deals 1 damage to each opponent.", "2", "4"),
            Card("Excalibur, Sword of Eden", "{12}", "Legendary Artifact — Equipment",
                "This spell costs {X} less to cast, where X is the total mana value of historic permanents you control. (Artifacts, legendaries, and Sagas are " +
                "historic.)\nEquipped creature gets +10/+0 and has vigilance.\nEquip legendary creature {2}"),
            Card("Exhibition Tidecaller", "{U}", "Creature — Djinn Wizard",
                "Opus — Whenever you cast an instant or sorcery spell, target player mills three cards. If five or more mana was spent to cast that spell, that " +
                "player mills ten cards instead.", "0", "2"),
            Card("Exhume", "{1}{B}", "Sorcery",
                "Each player puts a creature card from their graveyard onto the battlefield."),
            Card("Exocrine", "{X}{2}{R}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nBio-plasmic Barrage — When this " +
                "creature enters, it deals X damage to each player and each other creature.", "2", "2"),
            Card("Expansion Algorithm", "{X}{U}{U}", "Sorcery",
                "Proliferate X times. (To proliferate, choose any number of permanents and/or players, then give each another counter of each kind already there.)"),
            Card("Expel the Interlopers", "{3}{W}{W}", "Sorcery",
                "Choose a number between 0 and 10. Destroy all creatures with power greater than or equal to the chosen number."),
            Card("Experiment Twelve", "{3}{G}", "Creature — Elf Lizard Warrior",
                "Trample\nWhenever this creature or another creature you control is turned face up, put +1/+1 counters on that creature equal to its " +
                "power.\nDisguise {4}{G} (You may cast this card face down for {3} as a 2/2 creature with ward {2}. Turn it face up any time for its " +
                "disguise cost.)", "4", "4"),
            Card("Exploding Barrel", "{3}", "Artifact",
                "{T}: Add one mana of any color. Put a pressure counter on this artifact.\n{8}, {T}, Sacrifice this artifact: It deals 20 damage to target " +
                "creature. This ability costs {1} less to activate for each pressure counter on this artifact. Activate only as a sorcery."),
            Card("Explore", "{1}{G}", "Sorcery",
                "You may play an additional land this turn.\nDraw a card."),
            Card("Explore the Underdark", "{4}{G}", "Sorcery",
                "Search your library for up to two basic land cards and/or Gate cards, put them onto the battlefield tapped, then shuffle.\nYou take the " +
                "initiative."),
            Card("Explosive Singularity", "{8}{R}{R}", "Sorcery",
                "As an additional cost to cast this spell, you may tap any number of untapped creatures you control. This spell costs {1} less to cast for each " +
                "creature tapped this way.\nExplosive Singularity deals 10 damage to any target."),
            Card("Exponential Growth", "{X}{X}{G}{G}", "Sorcery",
                "Until end of turn, double target creature's power X times."),
            Card("Expressive Iteration", "{U}{R}", "Sorcery",
                "Look at the top three cards of your library. Put one of them into your hand, put one of them on the bottom of your library, and exile one of them. " +
                "You may play the exiled card this turn."),
            Card("Expropriate", "{7}{U}{U}", "Sorcery",
                "Council's dilemma — Starting with you, each player votes for time or money. For each time vote, take an extra turn after this one. For each money " +
                "vote, choose a permanent owned by the voter and gain control of it. Exile Expropriate."),
            Card("Exsanguinate", "{X}{B}{B}", "Sorcery",
                "Each opponent loses X life. You gain life equal to the life lost this way."),
            Card("Extinction Event", "{3}{B}", "Sorcery",
                "Choose odd or even. Exile each creature with mana value of the chosen quality. (Zero is even.)"),
            Card("Extract from Darkness", "{3}{U}{B}", "Sorcery",
                "Each player mills two cards. Then you put a creature card from a graveyard onto the battlefield under your control."),
            Card("Extraplanar Lens", "{3}", "Artifact",
                "Imprint — When this artifact enters, you may exile target land you control.\nWhenever a land with the same name as the exiled card is tapped for " +
                "mana, its controller adds one mana of any type that land produced."),
            Card("Ezuri's Predation", "{5}{G}{G}{G}", "Sorcery",
                "For each creature your opponents control, create a 4/4 green Phyrexian Beast creature token. Each of those tokens fights a different one of those " +
                "creatures."),
            Card("Ezuri, Stalker of Spheres", "{2}{G}{U}", "Legendary Creature — Phyrexian Elf Warrior",
                "When Ezuri enters, you may pay {3}. If you do, proliferate twice.\nWhenever you proliferate, draw a card.", "3", "3"),
            Card("Fabrication Module", "{3}", "Artifact",
                "Whenever you get one or more {E} (energy counters), put a +1/+1 counter on target creature you control.\n{4}, {T}: You get {E}."),
            Card("Fact or Fiction", "{3}{U}", "Instant",
                "Reveal the top five cards of your library. An opponent separates those cards into two piles. Put one pile into your hand and the other into your " +
                "graveyard."),
            Card("Fade from History", "{2}{G}{G}", "Sorcery",
                "Each player who controls an artifact or enchantment creates a 2/2 green Bear creature token. Then destroy all artifacts and enchantments."),
            Card("Fae Offering", "{2}{G}", "Enchantment",
                "At the beginning of each end step, if you've cast both a creature spell and a noncreature spell this turn, create a Clue token, a Food token, and " +
                "a Treasure token."),
            Card("Faeburrow Elder", "{1}{G}{W}", "Creature — Treefolk Druid",
                "Vigilance\nThis creature gets +1/+1 for each color among permanents you control.\n{T}: For each color among permanents you control, add one mana " +
                "of that color.", "0", "0"),
            Card("Faerie Mastermind", "{1}{U}", "Creature — Faerie Rogue",
                "Flash\nFlying\nWhenever an opponent draws their second card each turn, you draw a card.\n{3}{U}: Each player draws a card.", "2", "1"),
            Card("Faith's Reward", "{3}{W}", "Instant",
                "Return to the battlefield all permanent cards in your graveyard that were put there from the battlefield this turn."),
            Card("Falco Spara, Pactweaver", "{1}{G}{W}{U}", "Legendary Creature — Bird Demon",
                "Flying, trample\nFalco Spara enters with a shield counter on it.\nYou may look at the top card of your library any time.\nYou may cast " +
                "spells from the top of your library by removing a counter from a creature you control in addition to paying their other costs.", "3", "3"),
            Card("Fall of Cair Andros", "{2}{R}", "Enchantment",
                "Whenever a creature an opponent controls is dealt excess noncombat damage, amass Orcs X, where X is that excess damage. (Put X +1/+1 counters on " +
                "an Army you control. It's also an Orc. If you don't control an Army, create a 0/0 black Orc Army creature token first.)\n{7}{R}: This enchantment " +
                "deals 7 damage to target creature."),
            Card("Fallen Shinobi", "{3}{U}{B}", "Creature — Zombie Ninja",
                "Ninjutsu {2}{U}{B} ({2}{U}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever this creature deals combat damage to a player, that player exiles the top two cards of their library. Until end of turn, " +
                "you may play those cards without paying their mana costs.", "5", "4"),
            Card("Famished Worldsire", "{5}{G}{G}{G}", "Creature — Leviathan",
                "Ward {3}\nDevour land 3 (As this creature enters, you may sacrifice any number of lands. It enters with three times that many +1/+1 counters on " +
                "it.)\nWhen this creature enters, look at the top X cards of your library, where X is this creature's power. Put any number of land cards from " +
                "among them onto the battlefield tapped, then shuffle.", "0", "0"),
            Card("Fanatic of Rhonas", "{1}{G}", "Creature — Snake Druid",
                "{T}: Add {G}.\nFerocious — {T}: Add {G}{G}{G}{G}. Activate only if you control a creature with power 4 or greater.\nEternalize {2}{G}{G} " +
                "({2}{G}{G}, Exile this card from your graveyard: Create a token that's a copy of it, except it's a 4/4 black Zombie Snake Druid with no mana cost. " +
                "Eternalize only as a sorcery.)", "1", "4"),
            Card("Fandaniel, Telophoroi Ascian", "{4}{B}", "Legendary Creature — Elder Wizard",
                "Whenever you cast an instant or sorcery spell, surveil 1.\nAt the beginning of your end step, each opponent may sacrifice a nontoken creature of " +
                "their choice. Each opponent who doesn't loses 2 life for each instant and sorcery card in your graveyard.", "4", "5"),
            Card("Fang, Fearless l'Cie", "{2}{B}", "Legendary Creature — Human Warrior",
                "Whenever one or more cards leave your graveyard, you draw a card and you lose 1 life. This ability triggers only once each turn.\n(Melds with " +
                "Vanille, Cheerful l'Cie.)", "2", "3"),
            Card("Fangs of Kalonia", "{1}{G}", "Sorcery",
                "Put a +1/+1 counter on target creature you control, then double the number of +1/+1 counters on each creature that had a +1/+1 counter put on it " +
                "this way.\nOverload {4}{G}{G} (You may cast this spell for its overload cost. If you do, change \"target\" in its text to \"each.\")"),
            Card("Farideh's Fireball", "{3}{R}{R}", "Instant",
                "Farideh's Fireball deals 5 damage to target creature or planeswalker. Roll a d20.\n1—9 | Farideh's Fireball deals 2 damage to each player.\n10—20 " +
                "| Farideh's Fireball deals 2 damage to each opponent."),
            Card("Fast Forward", "{4}{R}", "Sorcery",
                "This spell costs {1} less to cast for each opponent you attacked this turn.\nGoad all creatures your opponents control. (Until your next turn, " +
                "those creatures attack each combat if able and attack a player other than you if able.)"),
            Card("Fatal Push", "{B}", "Instant",
                "Destroy target creature if it has mana value 2 or less.\nRevolt — Destroy that creature if it has mana value 4 or less instead if a permanent " +
                "left the battlefield under your control this turn."),
            Card("Fateful Absence", "{1}{W}", "Instant",
                "Destroy target creature or planeswalker. Its controller investigates. (They create a Clue token. It's an artifact with \"{2}, Sacrifice this " +
                "token: Draw a card.\")"),
            Card("Fateful Handoff", "{3}{B}", "Sorcery",
                "Draw cards equal to the mana value of target artifact or creature you control. An opponent gains control of that permanent."),
            Card("Fatehold Charm", "{W}{U}", "Instant",
                "Choose one —\n• Draw a card. Empower Jace 2.\n• Return target spell or creature to its owner's hand.\n• Creatures you control get +1/+2 until end " +
                "of turn."),
            Card("Fathom Fleet Swordjack", "{3}{R}", "Creature — Orc Pirate",
                "Whenever this creature attacks, it deals damage to the player or planeswalker it's attacking equal to the number of artifacts you " +
                "control.\nEncore {5}{R} ({5}{R}, Exile this card from your graveyard: For each opponent, create a token copy that attacks that opponent " +
                "this turn if able. They gain haste. Sacrifice them at the beginning of the next end step. Activate only as a sorcery.)", "4", "3"),
            Card("Fblthp, the Lost", "{1}{U}", "Legendary Creature — Homunculus",
                "When Fblthp enters, draw a card. If it entered from your library or was cast from your library, draw two cards instead.\nWhen Fblthp " +
                "becomes the target of a spell, shuffle Fblthp into its owner's library.", "1", "1"),
            Card("Fear of Impostors", "{1}{U}{U}", "Enchantment Creature — Nightmare",
                "Flash\nWhen this creature enters, counter target spell. Its controller manifests dread. (That player looks at the top two cards of their library, " +
                "then puts one onto the battlefield face down as a 2/2 creature and the other into their graveyard. If it's a creature card, it can be turned face " +
                "up any time for its mana cost.)", "3", "2"),
            Card("Fear, Fire, Foes!", "{X}{R}", "Sorcery",
                "Damage can't be prevented this turn. Fear, Fire, Foes! deals X damage to target creature and 1 damage to each other creature with the " +
                "same controller."),
            Card("Feasting Hobbit", "{1}{G}", "Creature — Halfling Citizen",
                "Devour Food 3 (As this creature enters, you may sacrifice any number of Foods. It enters with three times that many +1/+1 counters on " +
                "it.)\nCreatures with power less than this creature's power can't block it.", "2", "2"),
            Card("Feed the Cycle", "{1}{B}", "Instant",
                "As an additional cost to cast this spell, forage or pay {B}. (To forage, exile three cards from your graveyard or sacrifice a " +
                "Food.)\nDestroy target creature or planeswalker."),
            Card("Felix Five-Boots", "{2}{B}{G}{U}", "Legendary Creature — Ooze Rogue",
                "Menace, ward {2}\nIf a creature you control dealing combat damage to a player causes a triggered ability of a permanent you control to trigger, " +
                "that ability triggers an additional time.", "5", "4"),
            Card("Fell Beast of Mordor", "{2}{B}{B}", "Creature — Drake Beast",
                "Flying\nDevour 1 (As this creature enters, you may sacrifice any number of creatures. It enters with that many +1/+1 counters on it.)\nWhenever " +
                "this creature enters or attacks, target opponent loses X life and you gain X life, where X is the number of +1/+1 counters on it.", "3", "3"),
            Card("Fell Stinger", "{2}{B}", "Creature — Zombie Scorpion",
                "Deathtouch\nExploit (When this creature enters, you may sacrifice a creature.)\nWhen this creature exploits a creature, target player draws two " +
                "cards and loses 2 life.", "3", "2"),
            Card("Felothar the Steadfast", "{1}{W}{B}{G}", "Legendary Creature — Human Warrior",
                "Each creature you control assigns combat damage equal to its toughness rather than its power.\nCreatures you control can attack as though they " +
                "didn't have defender.\n{3}, {T}, Sacrifice another creature: Draw cards equal to the sacrificed creature's toughness, then discard cards equal to " +
                "its power.", "0", "5"),
            Card("Feral Appetite", "{2}{G}", "Enchantment",
                "Attacking Pests you control get +1/+0 and have deathtouch.\n{1}{G}: Exile target card from a graveyard. If a creature card is exiled this way, " +
                "create a 1/1 black and green Pest creature token with \"When this token dies, you gain 1 life.\""),
            Card("Feral Ghoul", "{2}{B}", "Creature — Zombie Mutant",
                "Menace\nWhenever another creature you control dies, put a +1/+1 counter on this creature.\nWhen this creature dies, each opponent gets a number " +
                "of rad counters equal to its power.", "2", "2"),
            Card("Feral Hydra", "{X}{G}", "Creature — Hydra Beast",
                "This creature enters with X +1/+1 counters on it.\n{3}: Put a +1/+1 counter on this creature. Any player may activate this ability.", "0", "0"),
            Card("Ferrafor, Young Yew", "{6}{G}", "Legendary Creature — Treefolk Druid",
                "When Ferrafor enters, create a number of 1/1 green Saproling creature tokens equal to the number of counters among creatures target " +
                "player controls.\n{T}: Double the number of each kind of counter on target creature.", "4", "7"),
            Card("Fervent Champion", "{R}", "Creature — Human Knight",
                "First strike, haste\nWhenever this creature attacks, another target attacking Knight you control gets +1/+0 until end of turn.\nEquip abilities " +
                "you activate that target this creature cost {3} less to activate.", "1", "1"),
            Card("Fevered Suspicion", "{6}{B}{R}", "Sorcery",
                "Each opponent exiles cards from the top of their library until they exile a nonland card. You may cast any number of spells from among those " +
                "nonland cards without paying their mana costs.\nRebound (If you cast this spell from your hand, exile it as it resolves. At the beginning of your " +
                "next upkeep, you may cast this card from exile without paying its mana cost.)"),
            Card("Feywild Caretaker", "{4}{U}", "Creature — Orc Wizard",
                "When this creature enters, you take the initiative.\nAt the beginning of your end step, if you have the initiative, create a 1/1 blue Faerie " +
                "Dragon creature token with flying.", "3", "4"),
            Card("Field of Ruin", "", "Land",
                "{T}: Add {C}.\n{2}, {T}, Sacrifice this land: Destroy target nonbasic land an opponent controls. Each player searches their library for a basic " +
                "land card, puts it onto the battlefield, then shuffles."),
            Card("Field of the Dead", "", "Land",
                "This land enters tapped.\n{T}: Add {C}.\nWhenever this land or another land you control enters, if you control seven or more lands with different " +
                "names, create a 2/2 black Zombie creature token."),
            Card("Fierce Guardianship", "{2}{U}", "Instant",
                "If you control a commander, you may cast this spell without paying its mana cost.\nCounter target noncreature spell."),
            Card("Fiery Confluence", "{2}{R}{R}", "Sorcery",
                "Choose three. You may choose the same mode more than once.\n• Fiery Confluence deals 1 damage to each creature.\n• Fiery Confluence deals 2 " +
                "damage to each opponent.\n• Destroy target artifact."),
            Card("Fiery Emancipation", "{3}{R}{R}{R}", "Enchantment",
                "If a source you control would deal damage to a permanent or player, it deals triple that damage to that permanent or player instead."),
            Card("Fiery Temper", "{1}{R}{R}", "Instant",
                "Fiery Temper deals 3 damage to any target.\nMadness {R} (If you discard this card, discard it into exile. When you do, cast it for its madness " +
                "cost or put it into your graveyard.)"),
            Card("Filigree Vector", "{3}{W}", "Artifact Creature — Phyrexian Construct",
                "When this creature enters, put a +1/+1 counter on each of any number of target creatures and a charge counter on each of any number of target " +
                "artifacts.\n{1}, {T}, Sacrifice another artifact: Proliferate. (Choose any number of permanents and/or players, then give each another counter of " +
                "each kind already there.)", "1", "1"),
            Card("Final Act", "{4}{B}{B}", "Sorcery",
                "Choose one or more —\n• Destroy all creatures.\n• Destroy all planeswalkers.\n• Destroy all battles.\n• Exile all graveyards.\n• Each opponent " +
                "loses all counters."),
            Card("Final Showdown", "{W}", "Instant",
                "Spree (Choose one or more additional costs.)\n+ {1} — All creatures lose all abilities until end of turn.\n+ {1} — Choose a creature you control. " +
                "It gains indestructible until end of turn.\n+ {3}{W}{W} — Destroy all creatures."),
            Card("Final-Word Phantom", "{2}{U}", "Creature — Spirit Detective",
                "Flash\nFlying\nDuring each opponent's end step, you may cast spells as though they had flash.", "1", "4"),
            Card("Finale of Devastation", "{X}{G}{G}", "Sorcery",
                "Search your library and/or graveyard for a creature card with mana value X or less and put it onto the battlefield. If you search your library " +
                "this way, shuffle. If X is 10 or more, creatures you control get +X/+X and gain haste until end of turn."),
            Card("Finale of Eternity", "{X}{B}{B}", "Sorcery",
                "Destroy up to three target creatures with toughness X or less. If X is 10 or more, return all creature cards from your graveyard to the " +
                "battlefield."),
            Card("Firbolg Flutist", "{4}{R}{R}", "Creature — Giant Bard",
                "Enthralling Performance — When this creature enters, gain control of target creature you don't control until end of turn. Untap it. It gains " +
                "haste and myriad until end of turn. (Whenever it attacks, for each opponent other than defending player, you may create a token copy that's " +
                "tapped and attacking that player or a planeswalker they control. Exile the tokens at end of combat.)", "4", "4"),
            Card("Fire Covenant", "{1}{B}{R}", "Instant",
                "As an additional cost to cast this spell, pay X life.\nFire Covenant deals X damage divided as you choose among any number of target creatures."),
            Card("Fire Lord Zuko", "{R}{W}{B}", "Legendary Creature — Human Noble Ally",
                "Firebending X, where X is Fire Lord Zuko's power. (Whenever this creature attacks, add X {R}. This mana lasts until end of combat.)\nWhenever you " +
                "cast a spell from exile and whenever a permanent you control enters from exile, put a +1/+1 counter on each creature you control.", "2", "4"),
            Card("Fire Nation Turret", "{2}{R}", "Artifact",
                "At the beginning of combat on your turn, up to one target creature gets +2/+0 and gains firebending 2 until end of turn.\n{R}: Put a charge " +
                "counter on this artifact.\nRemove fifty charge counters from this artifact: It deals 50 damage to any target."),
            Card("Fire Prophecy", "{1}{R}", "Instant",
                "Fire Prophecy deals 3 damage to target creature. You may put a card from your hand on the bottom of your library. If you do, draw a card."),
            Card("Firebending Student", "{1}{R}", "Creature — Human Monk",
                "Prowess (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)\nFirebending X, where X is this creature's power. " +
                "(Whenever this creature attacks, add X {R}. This mana lasts until end of combat.)", "1", "2"),
            Card("Fireglass Mentor", "{B}{R}", "Creature — Lizard Warlock",
                "At the beginning of your second main phase, if an opponent lost life this turn, exile the top two cards of your library. Choose one of them. " +
                "Until end of turn, you may play that card.", "2", "1"),
            Card("Firemane Commando", "{3}{W}", "Creature — Angel Soldier",
                "Flying\nWhenever you attack with two or more creatures, draw a card.\nWhenever another player attacks with two or more creatures, they draw a " +
                "card if none of those creatures attacked you.", "4", "3"),
            Card("Firemind Vessel", "{4}", "Artifact",
                "This artifact enters tapped.\n{T}: Add two mana of different colors."),
            Card("Firja's Retribution", "{1}{W}{W}{B}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Create a 4/4 white Angel Warrior creature token " +
                "with flying and vigilance.\nII — Until end of turn, Angels you control gain \"{T}: Destroy target creature with power less than this creature's " +
                "power.\"\nIII — Angels you control gain double strike until end of turn."),
            Card("First Day of Class", "{1}{R}", "Instant",
                "Whenever a creature you control enters this turn, put a +1/+1 counter on it and it gains haste until end of turn.\nLearn. (You may reveal " +
                "a Lesson card you own from outside the game and put it into your hand, or discard a card to draw a card.)"),
            Card("Fishing Gear", "{3}", "Artifact — Equipment",
                "Whenever equipped creature deals combat damage to a player, exile the top card of that player's library. If it's a permanent card, you may put it " +
                "onto the battlefield under your control. If you don't, create a 1/1 blue Fish creature token.\nEquip {2}"),
            Card("Fist of Suns", "{3}", "Artifact",
                "You may pay {W}{U}{B}{R}{G} rather than pay the mana cost for spells you cast."),
            Card("Fix What's Broken", "{2}{W}{B}", "Sorcery",
                "As an additional cost to cast this spell, pay X life.\nReturn each artifact and creature card with mana value X from your graveyard to the " +
                "battlefield."),
            Card("Flameblast Dragon", "{4}{R}{R}", "Creature — Dragon",
                "Flying\nWhenever this creature attacks, you may pay {X}{R}. If you do, it deals X damage to any target.", "5", "5"),
            Card("Flamerush Rider", "{4}{R}", "Creature — Human Warrior",
                "Whenever this creature attacks, create a token that's a copy of another target attacking creature and that's tapped and attacking. Exile the " +
                "token at end of combat.\nDash {2}{R}{R} (You may cast this spell for its dash cost. If you do, it gains haste, and it's returned from the " +
                "battlefield to its owner's hand at the beginning of the next end step.)", "3", "3"),
            Card("Flare of Fortitude", "{2}{W}{W}", "Instant",
                "You may sacrifice a nontoken white creature rather than pay this spell's mana cost.\nUntil end of turn, your life total can't change, and " +
                "permanents you control gain hexproof and indestructible."),
            Card("Flare of Malice", "{2}{B}{B}", "Instant",
                "You may sacrifice a nontoken black creature rather than pay this spell's mana cost.\nEach opponent sacrifices a creature or planeswalker with the " +
                "greatest mana value among creatures and planeswalkers they control."),
            Card("Flash Photography", "{2}{U}{U}", "Sorcery",
                "You may cast this spell as though it had flash if it targets a permanent you control.\nCreate a token that's a copy of target " +
                "permanent.\nFlashback {4}{U}{U}"),
            Card("Flayer of Loyalties", "{8}{C}{C}", "Creature — Eldrazi",
                "When you cast this spell, gain control of target creature until end of turn. Untap that creature. Until end of turn, it has base power and " +
                "toughness 10/10 and gains trample, annihilator 2, and haste.\nAnnihilator 2 (Whenever this creature attacks, defending player sacrifices two " +
                "permanents of their choice.)\nTrample", "10", "10"),
            Card("Fleecemane Lion", "{G}{W}", "Creature — Cat",
                "{3}{G}{W}: Monstrosity 1. (If this creature isn't monstrous, put a +1/+1 counter on it and it becomes monstrous.)\nAs long as this creature is " +
                "monstrous, it has hexproof and indestructible.", "3", "3"),
            Card("Flesh Duplicate", "{U}{U}", "Creature — Shapeshifter Rebel",
                "You may have this creature enter as a copy of any creature on the battlefield, except it has vanishing 3 if that creature doesn't have " +
                "vanishing. (A permanent with vanishing 3 enters with three time counters on it. At the beginning of your upkeep, remove a time counter from " +
                "it. When the last is removed, sacrifice it.)", "0", "0"),
            Card("Flickerform", "{1}{W}", "Enchantment — Aura",
                "Enchant creature\n{2}{W}{W}: Exile enchanted creature and all Auras attached to it. At the beginning of the next end step, return that " +
                "card to the battlefield under its owner's control. If you do, return the other cards exiled this way to the battlefield under their " +
                "owners' control attached to that creature."),
            Card("Flickering Ward", "{W}", "Enchantment — Aura",
                "Enchant creature\nAs this Aura enters, choose a color.\nEnchanted creature has protection from the chosen color. This effect doesn't remove this " +
                "Aura.\n{W}: Return this Aura to its owner's hand."),
            Card("Flickerwisp", "{1}{W}{W}", "Creature — Elemental",
                "Flying\nWhen this creature enters, exile another target permanent. Return that card to the battlefield under its owner's control at the beginning " +
                "of the next end step.", "3", "1"),
            Card("Flitterwing Nuisance", "{U}", "Creature — Faerie Rogue",
                "Flying\nThis creature enters with a -1/-1 counter on it.\n{2}{U}, Remove a counter from this creature: Whenever a creature you control deals " +
                "combat damage to a player or planeswalker this turn, draw a card.", "2", "2"),
            Card("Floodpits Drowner", "{1}{U}", "Creature — Merfolk",
                "Flash\nVigilance\nWhen this creature enters, tap target creature an opponent controls and put a stun counter on it.\n{1}{U}, {T}: Shuffle " +
                "this creature and target creature with a stun counter on it into their owners' libraries.", "2", "1"),
            Card("Florian, Voldaren Scion", "{1}{B}{R}", "Legendary Creature — Vampire Noble",
                "First strike\nAt the beginning of each of your postcombat main phases, look at the top X cards of your library, where X is the total amount of " +
                "life your opponents lost this turn. Exile one of those cards and put the rest on the bottom of your library in a random order. You may play the " +
                "exiled card this turn.", "3", "3"),
            Card("Fluctuator", "{2}", "Artifact",
                "Cycling abilities you activate cost {2} less to activate."),
            Card("Flusterstorm", "{U}", "Instant",
                "Counter target instant or sorcery spell unless its controller pays {1}.\nStorm (When you cast this spell, copy it for each spell cast before it " +
                "this turn. You may choose new targets for the copies.)"),
            Card("Flux", "{2}{U}", "Sorcery",
                "Each player discards any number of cards, then draws that many cards.\nDraw a card."),
            Card("Fly", "{U}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature has flying and \"Whenever this creature deals combat damage to a player, venture into the dungeon.\" (Enter " +
                "the first room or advance to the next room.)"),
            Card("Fog", "{G}", "Instant",
                "Prevent all combat damage that would be dealt this turn."),
            Card("Fog Bank", "{1}{U}", "Creature — Wall",
                "Defender (This creature can't attack.)\nFlying\nPrevent all combat damage that would be dealt to and dealt by this creature.", "0", "2"),
            Card("Forbidden Orchard", "", "Land",
                "{T}: Add one mana of any color.\nWhenever you tap this land for mana, target opponent creates a 1/1 colorless Spirit creature token."),
            Card("Force of Negation", "{1}{U}{U}", "Instant",
                "If it's not your turn, you may exile a blue card from your hand rather than pay this spell's mana cost.\nCounter target noncreature spell. If that " +
                "spell is countered this way, exile it instead of putting it into its owner's graveyard."),
            Card("Forest", "", "Basic Land — Forest",
                "({T}: Add {G}.)"),
            Card("Forge Anew", "{2}{W}", "Enchantment",
                "When this enchantment enters, return target Equipment card from your graveyard to the battlefield.\nDuring your turn, you may activate equip " +
                "abilities any time you could cast an instant.\nYou may pay {0} rather than pay the equip cost of the first equip ability you activate during each " +
                "of your turns."),
            Card("Forge of Heroes", "", "Land",
                "{T}: Add {C}.\n{T}: Choose target commander that entered this turn. Put a +1/+1 counter on it if it's a creature and a loyalty counter on it if " +
                "it's a planeswalker."),
            Card("Forgotten Creation", "{3}{U}", "Creature — Zombie Horror",
                "Skulk (This creature can't be blocked by creatures with greater power.)\nAt the beginning of your upkeep, you may discard all the cards in your " +
                "hand. If you do, draw that many cards.", "3", "3"),
            Card("Fork", "{R}{R}", "Instant",
                "Copy target instant or sorcery spell, except that the copy is red. You may choose new targets for the copy."),
            Card("Forsaken Miner", "{B}", "Creature — Skeleton Rogue",
                "This creature can't block.\nWhenever you commit a crime, you may pay {B}. If you do, return this card from your graveyard to the " +
                "battlefield. (Targeting opponents, anything they control, and/or cards in their graveyards is a crime.)", "2", "2"),
            Card("Forsaken Monument", "{5}", "Legendary Artifact",
                "Colorless creatures you control get +2/+2.\nWhenever you tap a permanent for {C}, add an additional {C}.\nWhenever you cast a colorless spell, you " +
                "gain 2 life."),
            Card("Forsworn Paladin", "{B}", "Creature — Human Knight",
                "Menace\n{1}{B}, {T}, Pay 1 life: Create a Treasure token.\n{2}{B}: Target creature gets +2/+0 until end of turn. If mana from a Treasure " +
                "was spent to activate this ability, that creature also gains deathtouch until end of turn.", "1", "1"),
            Card("Forth Eorlingas!", "{X}{R}{W}", "Sorcery",
                "Create X 2/2 red Human Knight creature tokens with trample and haste.\nWhenever one or more creatures you control deal combat damage to one or " +
                "more players this turn, you become the monarch."),
            Card("Fractured Sanity", "{U}{U}{U}", "Sorcery",
                "Each opponent mills fourteen cards.\nCycling {1}{U} ({1}{U}, Discard this card: Draw a card.)\nWhen you cycle this card, each opponent mills four " +
                "cards."),
            Card("Frantic Search", "{2}{U}", "Instant",
                "Draw two cards, then discard two cards. Untap up to three lands."),
            Card("Fraying Omnipotence", "{3}{B}{B}", "Sorcery",
                "Each player loses half their life, then discards half the cards in their hand, then sacrifices half the creatures they control of their choice. " +
                "Round up each time."),
            Card("Fraying Sanity", "{2}{U}", "Enchantment — Aura Curse",
                "Enchant player\nAt the beginning of each end step, enchanted player mills X cards, where X is the number of cards put into their graveyard from " +
                "anywhere this turn."),
            Card("Frenzied Baloth", "{G}{G}", "Creature — Beast",
                "This spell can't be countered.\nTrample, haste\nCreature spells you control can't be countered.\nCombat damage can't be prevented.", "3", "2"),
            Card("Frenzied Saddlebrute", "{4}{R}", "Creature — Orc Warrior",
                "Haste\nAll creatures can attack your opponents and planeswalkers your opponents control as though those creatures had haste.", "5", "4"),
            Card("Freya Crescent", "{R}", "Legendary Creature — Rat Knight",
                "Jump — During your turn, Freya Crescent has flying.\n{T}: Add {R}. Spend this mana only to cast an Equipment spell or activate an equip ability.", "1", "1"),
            Card("Frogmyr Enforcer", "{7}", "Artifact Creature — Frog Myr",
                "Prototype {3}{R} — 2/2 (You may cast this spell with different mana cost, color, and size. It keeps its abilities and types.)\nAffinity for " +
                "artifacts (This spell costs {1} less to cast for each artifact you control.)", "4", "4"),
            Card("From the Catacombs", "{3}{B}{B}", "Sorcery",
                "Put target creature card from a graveyard onto the battlefield under your control with a corpse counter on it. You take the initiative. " +
                "If that creature would leave the battlefield, exile it instead of putting it anywhere else.\nEscape—{3}{B}{B}, Exile five other cards " +
                "from your graveyard. (You may cast this card from your graveyard for its escape cost.)"),
            Card("Frontier Siege", "{3}{G}", "Enchantment",
                "As this enchantment enters, choose Khans or Dragons.\n• Khans — At the beginning of each of your main phases, add {G}{G}.\n• Dragons — " +
                "Whenever a creature you control with flying enters, you may have it fight target creature you don't control."),
            Card("Frontline Medic", "{2}{W}", "Creature — Human Cleric",
                "Battalion — Whenever this creature and at least two other creatures attack, creatures you control gain indestructible until end of " +
                "turn.\nSacrifice this creature: Counter target spell with {X} in its mana cost unless its controller pays {3}.", "3", "3"),
            Card("Fugitive Droid", "{U}", "Artifact Creature — Robot Scientist",
                "This creature can't be blocked if an artifact entered the battlefield under your control this turn.\n{U}, Sacrifice this creature: " +
                "Counter target spell that targets an artifact or creature you control.", "1", "1"),
            Card("Full Flowering", "{X}{X}{G}", "Sorcery",
                "Populate X times. (To populate, create a token that's a copy of a creature token you control. Do this X times.)"),
            Card("Full Throttle", "{4}{R}{R}", "Sorcery",
                "After this main phase, there are two additional combat phases.\nAt the beginning of each combat this turn, untap all creatures that attacked this " +
                "turn."),
            Card("Fumigate", "{3}{W}{W}", "Sorcery",
                "Destroy all creatures. You gain 1 life for each creature destroyed this way."),
            Card("Fumiko the Lowblood", "{2}{R}{R}", "Legendary Creature — Human Samurai",
                "Fumiko has bushido X, where X is the number of attacking creatures. (Whenever this creature blocks or becomes blocked, it gets +X/+X until end of " +
                "turn.)\nCreatures your opponents control attack each combat if able.", "3", "2"),
            Card("Furious Rise", "{2}{R}", "Enchantment",
                "At the beginning of your end step, if you control a creature with power 4 or greater, exile the top card of your library. You may play that card " +
                "until you exile another card with this enchantment."),
            Card("Fury", "{3}{R}{R}", "Creature — Elemental Incarnation",
                "Double strike\nWhen this creature enters, it deals 4 damage divided as you choose among any number of target creatures and/or " +
                "planeswalkers.\nEvoke—Exile a red card from your hand.", "3", "3"),
            Card("Fíli the Pathfinder", "{3}{W}", "Legendary Creature — Dwarf Scout",
                "Storied (If you control three or more artifacts, legendaries, and/or Sagas, you have an enduring story for the rest of the game.)\nAs long as you " +
                "have an enduring story, creatures you control get +1/+1.\nWhenever Fíli or another nontoken Dwarf you control enters, create a 2/2 red Dwarf " +
                "creature token.", "2", "2"),
            Card("Fury Charm", "{1}{R}", "Instant",
                "Choose one —\n• Destroy target artifact.\n• Target creature gets +1/+1 and gains trample until end of turn.\n• Remove two time counters from " +
                "target permanent or suspended card."),
            Card("Gaddock Teeg", "{G}{W}", "Legendary Creature — Kithkin Advisor",
                "Noncreature spells with mana value 4 or greater can't be cast.\nNoncreature spells with {X} in their mana costs can't be cast.", "2", "2"),
            Card("Galadhrim Brigade", "{2}{G}", "Creature — Elf Soldier",
                "Squad {1}{G} (As an additional cost to cast this spell, you may pay {1}{G} any number of times. When this creature enters, create that many " +
                "tokens that are copies of it.)\nOther Elves you control get +1/+1.", "2", "2"),
            Card("Galadriel of Lothlórien", "{1}{G}{U}", "Legendary Creature — Elf Noble",
                "Whenever the Ring tempts you, if you chose a creature other than Galadriel as your Ring-bearer, scry 3.\nWhenever you scry, you may reveal the " +
                "top card of your library. If a land card is revealed this way, put it onto the battlefield tapped.", "3", "3"),
            Card("Gallifrey Council Chamber", "", "Legendary Land",
                "When Gallifrey Council Chamber enters, surveil 1. (Look at the top card of your library. You may put that card into your graveyard.)\n{T}: Add " +
                "{C}.\n{T}: Add one mana of any color. Spend this mana only to cast a Time Lord or Alien spell or activate an ability of a Time Lord or Alien."),
            Card("Galvanic Blast", "{R}", "Instant",
                "Galvanic Blast deals 2 damage to any target.\nMetalcraft — Galvanic Blast deals 4 damage instead if you control three or more artifacts."),
            Card("Galvanic Discharge", "{R}", "Instant",
                "Choose target creature or planeswalker. You get {E}{E}{E} (three energy counters), then you may pay any amount of {E}. Galvanic Discharge " +
                "deals that much damage to that permanent."),
            Card("Gamble", "{R}", "Sorcery",
                "Search your library for a card, put that card into your hand, discard a card at random, then shuffle."),
            Card("Game Over", "{3}{B}{B}", "Sorcery",
                "This spell costs {2} less to cast if a player's life total is less than or equal to half their starting life total.\nDestroy all creatures."),
            Card("Gandalf the Grey", "{3}{U}{R}", "Legendary Creature — Avatar Wizard",
                "Whenever you cast an instant or sorcery spell, choose one that hasn't been chosen —\n• You may tap or untap target permanent.\n• Gandalf deals 3 " +
                "damage to each opponent.\n• Copy target instant or sorcery spell you control. You may choose new targets for the copy.\n• Put Gandalf on top of " +
                "its owner's library.", "3", "4"),
            Card("Gandalf, Friend of the Shire", "{3}{U}", "Legendary Creature — Avatar Wizard",
                "Flash\nYou may cast sorcery spells as though they had flash.\nWhenever the Ring tempts you, if you chose a creature other than Gandalf as your " +
                "Ring-bearer, draw a card.", "2", "4"),
            Card("Gandalf, White Rider", "{3}{W}", "Legendary Creature — Avatar Wizard",
                "Vigilance\nWhenever you cast a spell, creatures you control get +1/+0 until end of turn. Scry 1.\nWhen Gandalf dies, you may put it into its " +
                "owner's library fifth from the top.", "3", "3"),
            Card("Gandalf's Sanction", "{1}{U}{R}", "Sorcery",
                "Gandalf's Sanction deals X damage to target creature, where X is the number of instant and sorcery cards in your graveyard. Excess damage is " +
                "dealt to that creature's controller instead."),
            Card("Garna, Bloodfist of Keld", "{1}{B}{R}{R}", "Legendary Creature — Human Berserker",
                "Whenever another creature you control dies, draw a card if it was attacking. Otherwise, Garna deals 1 damage to each opponent.", "4", "3"),
            Card("Garruk, Apex Predator", "{5}{B}{G}", "Legendary Planeswalker — Garruk",
                "+1: Destroy another target planeswalker.\n+1: Create a 3/3 black Beast creature token with deathtouch.\n−3: Destroy target creature. You gain " +
                "life equal to its toughness.\n−8: Target opponent gets an emblem with \"Whenever a creature attacks you, it gets +5/+5 and gains trample until " +
                "end of turn.\"", loyalty: 5),
            Card("Garruk, Curse Breaker", "{3}{G}{G}", "Legendary Planeswalker — Garruk",
                "Whenever a creature you control with power 4 or greater enters, draw a card.\n+2: Untap up to two target lands.\n−3: Create a 4/4 green Beast " +
                "creature token with trample.\n−4: Until your next turn, whenever one or more creatures attack one of your opponents, those creatures get +2/+2 " +
                "and gain trample until end of turn.", loyalty: 5),
            Card("Gathering Place", "", "Land",
                "{T}: Add {C}.\n{T}: Add {G} or {W}. Activate only if this land entered this turn or if you control a basic land."),
            Card("Gathering Stone", "{4}", "Artifact",
                "As this artifact enters, choose a creature type.\nSpells you cast of the chosen type cost {1} less to cast.\nWhen this artifact enters and at the " +
                "beginning of your upkeep, look at the top card of your library. If it's a card of the chosen type, you may reveal it and put it into your hand. " +
                "If you don't put the card into your hand, you may put it into your graveyard."),
            Card("Gauntlet of Power", "{5}", "Artifact",
                "As this artifact enters, choose a color.\nCreatures of the chosen color get +1/+1.\nWhenever a basic land is tapped for mana of the chosen color, " +
                "its controller adds an additional one mana of that color."),
            Card("Geistwave", "{1}{U}", "Instant",
                "Return target nonland permanent to its owner's hand. If you controlled that permanent, draw a card."),
            Card("Gemrazer", "{3}{G}", "Creature — Beast",
                "Mutate {1}{G}{G} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nReach, trample\nWhenever this creature mutates, destroy target artifact or enchantment an " +
                "opponent controls.", "4", "4"),
            Card("Gemstone Caverns", "", "Legendary Land",
                "If this card is in your opening hand and you're not the starting player, you may begin the game with Gemstone Caverns on the battlefield with a " +
                "luck counter on it. If you do, exile a card from your hand.\n{T}: Add {C}. If Gemstone Caverns has a luck counter on it, instead add one mana of " +
                "any color."),
            Card("Gemstone Mine", "", "Land",
                "This land enters with three mining counters on it.\n{T}, Remove a mining counter from this land: Add one mana of any color. If there are no " +
                "mining counters on this land, sacrifice it."),
            Card("General Marhault Elsdragon", "{2}{R}{G}", "Legendary Creature — Elf Warrior",
                "Whenever a creature you control becomes blocked, it gets +3/+3 until end of turn for each creature blocking it.", "4", "4"),
            Card("Generator Servant", "{1}{R}", "Creature — Elemental",
                "{T}, Sacrifice this creature: Add {C}{C}. If any of that mana is spent on a creature spell, it gains haste until end of turn. (That creature can " +
                "attack and {T} as soon as it comes under your control.)", "2", "1"),
            Card("Generous Patron", "{2}{G}", "Creature — Elf Advisor",
                "When this creature enters, support 2. (Put a +1/+1 counter on each of up to two other target creatures.)\nWhenever you put one or more counters " +
                "on a creature you don't control, draw a card.", "1", "4"),
            Card("Genesis", "{4}{G}", "Creature — Incarnation",
                "At the beginning of your upkeep, if this creature is in your graveyard, you may pay {2}{G}. If you do, return target creature card from your " +
                "graveyard to your hand.", "4", "4"),
            Card("Genesis Hydra", "{X}{G}{G}", "Creature — Plant Hydra",
                "When you cast this spell, reveal the top X cards of your library. You may put a nonland permanent card with mana value X or less from among them " +
                "onto the battlefield. Then shuffle the rest into your library.\nThis creature enters with X +1/+1 counters on it.", "0", "0"),
            Card("Genesis Ultimatum", "{G}{G}{U}{U}{U}{R}{R}", "Sorcery",
                "Look at the top five cards of your library. Put any number of permanent cards from among them onto the battlefield and the rest into your hand. " +
                "Exile Genesis Ultimatum."),
            Card("Genesis Wave", "{X}{G}{G}{G}", "Sorcery",
                "Reveal the top X cards of your library. You may put any number of permanent cards with mana value X or less from among them onto the battlefield. " +
                "Then put all cards revealed this way that weren't put onto the battlefield into your graveyard."),
            Card("Genji Glove", "{5}", "Artifact — Equipment",
                "Equipped creature has double strike.\nWhenever equipped creature attacks, if it's the first combat phase of the turn, untap it. After this phase, " +
                "there is an additional combat phase.\nEquip {3}"),
            Card("Geode Golem", "{5}", "Artifact Creature — Golem",
                "Trample\nWhenever this creature deals combat damage to a player, you may cast your commander from the command zone without paying its mana cost. " +
                "(You still pay any additional costs.)", "5", "3"),
            Card("Geometer's Arthropod", "{G}{U}", "Creature — Fractal Crab",
                "Whenever you cast a spell with {X} in its mana cost, look at the top X cards of your library. Put one of them into your hand and the rest on the " +
                "bottom of your library in a random order.", "1", "4"),
            Card("Geralf, the Fleshwright", "{2}{U}", "Legendary Creature — Human Warlock",
                "Whenever you cast a spell during your turn other than your first spell that turn, create a 2/2 blue and black Zombie Rogue creature " +
                "token.\nWhenever a Zombie you control enters, put a +1/+1 counter on it for each other Zombie that entered the battlefield under your control " +
                "this turn.", "2", "3"),
            Card("Germination Practicum", "{3}{G}{G}", "Sorcery — Lesson",
                "Put two +1/+1 counters on each creature you control.\nParadigm (Then exile this spell. After you first resolve a spell with this name, you may " +
                "cast a copy of it from exile without paying its mana cost at the beginning of each of your first main phases.)"),
            Card("Get Lost", "{1}{W}", "Instant",
                "Destroy target creature, enchantment, or planeswalker. Its controller creates two Map tokens. (They're artifacts with \"{1}, {T}, Sacrifice this " +
                "token: Target creature you control explores. Activate only as a sorcery.\")"),
            Card("Gev, Scaled Scorch", "{B}{R}", "Legendary Creature — Lizard Mercenary",
                "Ward—Pay 2 life.\nOther creatures you control enter with an additional +1/+1 counter on them for each opponent who lost life this turn.\nWhenever " +
                "you cast a Lizard spell, Gev deals 1 damage to target opponent.", "3", "2"),
            Card("Geyser Drake", "{2}{U}", "Creature — Drake",
                "Flying\nDuring turns other than yours, spells you cast cost {1} less to cast.", "2", "3"),
            Card("Ghalta, Primal Hunger", "{10}{G}{G}", "Legendary Creature — Elder Dinosaur",
                "This spell costs {X} less to cast, where X is the total power of creatures you control.\nTrample (This creature can deal excess combat damage to " +
                "the player or planeswalker it's attacking.)", "12", "12"),
            Card("Ghired's Belligerence", "{X}{R}{R}", "Sorcery",
                "Ghired's Belligerence deals X damage divided as you choose among any number of target creatures. Whenever a creature dealt damage this " +
                "way dies this turn, populate. (Create a token that's a copy of a creature token you control.)"),
            Card("Ghost Vacuum", "{1}", "Artifact",
                "{T}: Exile target card from a graveyard.\n{6}, {T}, Sacrifice this artifact: Put each creature card exiled with this artifact onto the " +
                "battlefield under your control with a flying counter on it. Each of them is a 1/1 Spirit in addition to its other types. Activate only as a " +
                "sorcery."),
            Card("Ghost of Ramirez DePietro", "{2}{U}", "Legendary Creature — Spirit Pirate",
                "Ghost of Ramirez DePietro can't be blocked by creatures with toughness 3 or greater.\nWhenever Ghost of Ramirez DePietro deals combat " +
                "damage to a player, choose up to one target card in a graveyard that was discarded or put there from a library this turn. Put that card " +
                "into its owner's hand.\nPartner (You can have two commanders if both have partner.)", "2", "3"),
            Card("Ghostly Prison", "{2}{W}", "Enchantment",
                "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."),
            Card("Giant Growth", "{G}", "Instant",
                "Target creature gets +3/+3 until end of turn."),
            Card("Giant Ox", "{1}{W}", "Creature — Ox",
                "This creature crews Vehicles using its toughness rather than its power.", "0", "6"),
            Card("Gideon's Sacrifice", "{W}", "Instant",
                "Choose a creature or planeswalker you control. All damage that would be dealt this turn to you and permanents you control is dealt to the " +
                "chosen permanent instead (if it's still on the battlefield)."),
            Card("Gifts Ungiven", "{3}{U}", "Instant",
                "Search your library for up to four cards with different names and reveal them. Target opponent chooses two of those cards. Put the chosen cards " +
                "into your graveyard and the rest into your hand. Then shuffle."),
            Card("Gigantoplasm", "{3}{U}", "Creature — Shapeshifter",
                "You may have this creature enter as a copy of any creature on the battlefield, except it has \"{X}: This creature has base power and toughness " +
                "X/X.\"", "0", "0"),
            Card("Giggling Skitterspike", "{4}", "Artifact Creature — Toy",
                "Indestructible\nWhenever this creature attacks, blocks, or becomes the target of a spell, it deals damage equal to its power to each " +
                "opponent.\n{5}: Monstrosity 5. (If this creature isn't monstrous, put five +1/+1 counters on it and it becomes monstrous.)", "1", "1"),
            Card("Gilanra, Caller of Wirewood", "{2}{G}", "Legendary Creature — Elf Druid",
                "{T}: Add {G}. When you spend this mana to cast a spell with mana value 6 or greater, draw a card.\nPartner (You can have two commanders if both " +
                "have partner.)", "1", "2"),
            Card("Ginger, Queen of Sweets", "{6}", "Legendary Artifact Creature — Food Noble",
                "When Ginger enters, you become the monarch.\n{2}, {T}, Sacrifice Ginger: You gain 6 life.\nAt the beginning of each upkeep, if you're the " +
                "monarch, create a Gingerbrute token. (It's a {1} 1/1 Food Golem artifact creature with haste, \"{1}: This token can't be blocked this " +
                "turn except by creatures with haste,\" and \"{2}, {T}, Sacrifice this token: You gain 3 life.\")", "6", "4"),
            Card("Gisa, Glorious Resurrector", "{2}{B}{B}", "Legendary Creature — Human Wizard",
                "If a creature an opponent controls would die, exile it instead.\nAt the beginning of your upkeep, put all creature cards exiled with Gisa onto " +
                "the battlefield under your control. They gain decayed. (A creature with decayed can't block. When it attacks, sacrifice it at end of combat.)", "4", "4"),
            Card("Gisa, the Hellraiser", "{3}{B}{B}", "Legendary Creature — Human Warlock",
                "Ward—{2}, Pay 2 life.\nSkeletons and Zombies you control get +1/+1 and have menace.\nWhenever you commit a crime, create two tapped 2/2 blue and " +
                "black Zombie Rogue creature tokens. This ability triggers only once each turn. (Targeting opponents, anything they control, and/or cards in their " +
                "graveyards is a crime.)", "4", "4"),
            Card("Gisela, Blade of Goldnight", "{4}{R}{W}{W}", "Legendary Creature — Angel",
                "Flying, first strike\nIf a source would deal damage to an opponent or a permanent an opponent controls, that source deals double that " +
                "damage to that player or permanent instead.\nIf a source would deal damage to you or a permanent you control, prevent half that damage, " +
                "rounded up.", "5", "5"),
            Card("Gisela, the Broken Blade", "{2}{W}{W}", "Legendary Creature — Angel Horror",
                "Flying, first strike, lifelink\nAt the beginning of your end step, if you both own and control Gisela and a creature named Bruna, the Fading " +
                "Light, exile them, then meld them into Brisela, Voice of Nightmares.", "4", "3"),
            Card("Gitaxian Probe", "{U/P}", "Sorcery",
                "({U/P} can be paid with either {U} or 2 life.)\nLook at target player's hand.\nDraw a card."),
            Card("Gix, Yawgmoth Praetor", "{1}{B}{B}", "Legendary Creature — Phyrexian Praetor",
                "Whenever a creature deals combat damage to one of your opponents, its controller may pay 1 life. If they do, they draw a card.\n{4}{B}{B}{B}, " +
                "Discard X cards: Exile the top X cards of target opponent's library. You may play lands and cast spells from among cards exiled this way without " +
                "paying their mana costs.", "3", "3"),
            Card("Glademuse", "{2}{G}", "Creature — Beast",
                "Whenever a player casts a spell, if it's not their turn, that player draws a card.", "2", "4"),
            Card("Glarb, Calamity's Augur", "{B}{G}{U}", "Legendary Creature — Frog Wizard Noble",
                "Deathtouch\nYou may look at the top card of your library any time.\nYou may play lands and cast spells with mana value 4 or greater from the top " +
                "of your library.\n{T}: Surveil 2.", "2", "4"),
            Card("Glaring Spotlight", "{1}", "Artifact",
                "Creatures your opponents control with hexproof can be the targets of spells and abilities you control as though they didn't have hexproof.\n{3}, " +
                "Sacrifice this artifact: Creatures you control gain hexproof until end of turn and can't be blocked this turn."),
            Card("Glass-Cast Heart", "{2}{B}", "Artifact",
                "Whenever one or more Vampires you control attack, create a Blood token. (It's an artifact with \"{1}, {T}, Discard a card, Sacrifice this token: " +
                "Draw a card.\")\n{B}, {T}, Pay 1 life: Create a 1/1 white and black Vampire creature token with lifelink.\n{B}{B}, {T}, Sacrifice this artifact " +
                "and thirteen Blood tokens: Each opponent loses 13 life and you gain 13 life."),
            Card("Gleaming Bastion", "", "Land",
                "{T}: Add {C}.\n{T}: Add {W} or {U}. Activate only if this land entered this turn or if you control a basic land."),
            Card("Gleeful Demolition", "{R}", "Sorcery",
                "Destroy target artifact. If you controlled that artifact, create three 1/1 red Phyrexian Goblin creature tokens."),
            Card("Glimmer Lens", "{1}{W}", "Artifact — Equipment",
                "For Mirrodin! (When this Equipment enters, create a 2/2 red Rebel creature token, then attach this to it.)\nWhenever equipped creature and at " +
                "least one other creature attack, draw a card.\nEquip {1}{W}"),
            Card("Glimpse of Nature", "{G}", "Sorcery",
                "Whenever you cast a creature spell this turn, draw a card."),
            Card("Glimpse the Impossible", "{2}{R}", "Sorcery",
                "Exile the top three cards of your library. You may play those cards this turn. At the beginning of the next end step, if any of those cards " +
                "remain exiled, put them into your graveyard, then create a 0/1 colorless Eldrazi Spawn creature token for each card put into your graveyard this " +
                "way. Those tokens have \"Sacrifice this token: Add {C}.\""),
            Card("Glissa's Retriever", "{5}{G}", "Creature — Phyrexian Beast",
                "Haste, toxic 3 (Players dealt combat damage by this creature also get three poison counters.)\nThis creature can't be blocked by " +
                "creatures with power 2 or less.\nCorrupted — When this creature dies, exile it. When you do, return up to X target cards from your " +
                "graveyard to your hand, where X is the number of opponents who have three or more poison counters.", "6", "6"),
            Card("Glissa, Herald of Predation", "{3}{B}{G}", "Legendary Creature — Phyrexian Zombie Elf",
                "At the beginning of combat on your turn, choose one —\n• Incubate 2 twice. (To incubate 2, create an Incubator token with two +1/+1 counters on " +
                "it and \"{2}: Transform this token.\" It transforms into a 0/0 Phyrexian artifact creature.)\n• Transform all Incubator tokens you control.\n• " +
                "Phyrexians you control gain first strike and deathtouch until end of turn.", "3", "5"),
            Card("Glittering Stockpile", "{2}{R}", "Artifact — Treasure",
                "{T}: Add {R}. Put a stash counter on this artifact.\n{T}, Sacrifice this artifact: Add X mana of any one color, where X is the number of stash " +
                "counters on this artifact."),
            Card("Gloomshrieker", "{1}{B}{G}", "Enchantment Creature — Cat Beast",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhen this creature enters, return target permanent card from your " +
                "graveyard to your hand.\nIf this creature would die, exile it instead.", "2", "1"),
            Card("Glorious Anthem", "{1}{W}{W}", "Enchantment",
                "Creatures you control get +1/+1."),
            Card("Glorious End", "{2}{R}", "Instant",
                "End the turn. (Exile all spells and abilities from the stack, including this card. The player whose turn it is discards down to their " +
                "maximum hand size. Damage wears off, and \"this turn\" and \"until end of turn\" effects end.)\nAt the beginning of your next end step, you " +
                "lose the game."),
            Card("Glowing One", "{2}{G}", "Creature — Zombie Mutant",
                "Deathtouch\nWhenever this creature deals combat damage to a player, they get four rad counters.\nWhenever a player mills a nonland card, you gain " +
                "1 life.", "2", "2"),
            Card("Glowstone Recluse", "{2}{G}", "Creature — Spider",
                "Mutate {3}{G} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nReach\nWhenever this creature mutates, put two +1/+1 counters on it.", "2", "3"),
            Card("Gluntch, the Bestower", "{1}{G}{W}", "Legendary Creature — Jellyfish",
                "Flying\nAt the beginning of your end step, choose a player. They put two +1/+1 counters on a creature they control. Choose a second player to " +
                "draw a card. Then choose a third player to create two Treasure tokens.", "0", "5"),
            Card("Gnarlid Colony", "{1}{G}", "Creature — Beast",
                "Kicker {2}{G} (You may pay an additional {2}{G} as you cast this spell.)\nIf this creature was kicked, it enters with two +1/+1 counters on " +
                "it.\nEach creature you control with a +1/+1 counter on it has trample. (It can deal excess combat damage to the player or planeswalker it's " +
                "attacking.)", "2", "2"),
            Card("Go-Shintai of Ancient Wars", "{2}{R}", "Legendary Enchantment Creature — Shrine",
                "First strike\nAt the beginning of your end step, you may pay {1}. When you do, Go-Shintai of Ancient Wars deals X damage to target player or " +
                "planeswalker, where X is the number of Shrines you control.", "2", "2"),
            Card("Go-Shintai of Hidden Cruelty", "{3}{B}", "Legendary Enchantment Creature — Shrine",
                "Deathtouch\nAt the beginning of your end step, you may pay {1}. When you do, destroy target creature with toughness X or less, where X is the " +
                "number of Shrines you control.", "2", "2"),
            Card("Go-Shintai of Lost Wisdom", "{1}{U}", "Legendary Enchantment Creature — Shrine",
                "Flying\nAt the beginning of your end step, you may pay {1}. When you do, target player mills X cards, where X is the number of Shrines you " +
                "control. (To mill a card, a player puts the top card of their library into their graveyard.)", "0", "4"),
            Card("Goblin Anarchomancer", "{R}{G}", "Creature — Goblin Shaman",
                "Each spell you cast that's red or green costs {1} less to cast.", "2", "2"),
            Card("Goblin Archaeologist", "{1}{R}", "Creature — Goblin Artificer",
                "{R}, {T}: Flip a coin. If you win the flip, destroy target artifact and untap this creature. If you lose the flip, sacrifice this creature.", "1", "2"),
            Card("Goblin Bombardment", "{1}{R}", "Enchantment",
                "Sacrifice a creature: This enchantment deals 1 damage to any target."),
            Card("Goblin Dark-Dwellers", "{3}{R}{R}", "Creature — Goblin",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhen this creature enters, you may cast target instant or sorcery card " +
                "with mana value 3 or less from your graveyard without paying its mana cost. If that spell would be put into your graveyard, exile it instead.", "4", "4"),
            Card("Goblin Negotiation", "{X}{R}{R}", "Sorcery",
                "Goblin Negotiation deals X damage to target creature. Create a number of 1/1 red Goblin creature tokens equal to the amount of excess damage " +
                "dealt to that creature this way."),
            Card("Goblin Recruiter", "{1}{R}", "Creature — Goblin",
                "When this creature enters, search your library for any number of Goblin cards, reveal them, then shuffle and put those cards on top in any order.", "1", "1"),
            Card("Goblin Traprunner", "{3}{R}", "Creature — Goblin",
                "Whenever this creature attacks, flip three coins. For each flip you win, create a 1/1 red Goblin creature token that's tapped and attacking.", "4", "2"),
            Card("Goblin War Party", "{3}{R}", "Sorcery",
                "Choose one —\n• Create three 1/1 red Goblin creature tokens.\n• Creatures you control get +1/+1 and gain haste until end of turn.\nEntwine {2}{R} " +
                "(Choose both if you pay the entwine cost.)"),
            Card("God-Eternal Bontu", "{3}{B}{B}", "Legendary Creature — Zombie God",
                "Menace\nWhen God-Eternal Bontu enters, sacrifice any number of other permanents, then draw that many cards.\nWhen God-Eternal Bontu dies or is " +
                "put into exile from the battlefield, you may put her into her owner's library third from the top.", "5", "6"),
            Card("God-Eternal Oketra", "{3}{W}{W}", "Legendary Creature — Zombie God",
                "Double strike\nWhenever you cast a creature spell, create a 4/4 black Zombie Warrior creature token with vigilance.\nWhen God-Eternal Oketra dies " +
                "or is put into exile from the battlefield, you may put it into its owner's library third from the top.", "3", "6"),
            Card("God-Eternal Rhonas", "{3}{G}{G}", "Legendary Creature — Zombie God",
                "Deathtouch\nWhen God-Eternal Rhonas enters, double the power of each other creature you control until end of turn. Those creatures gain vigilance " +
                "until end of turn.\nWhen God-Eternal Rhonas dies or is put into exile from the battlefield, you may put it into its owner's library third from " +
                "the top.", "5", "5"),
            Card("Godo, Bandit Warlord", "{5}{R}", "Legendary Creature — Human Barbarian",
                "When Godo enters, you may search your library for an Equipment card, put it onto the battlefield, then shuffle.\nWhenever Godo attacks for the " +
                "first time each turn, untap it and all Samurai you control. After this phase, there is an additional combat phase.", "3", "3"),
            Card("Goldspan Dragon", "{3}{R}{R}", "Creature — Dragon",
                "Flying, haste\nWhenever this creature attacks or becomes the target of a spell, create a Treasure token.\nTreasures you control have \"{T}, " +
                "Sacrifice this artifact: Add two mana of any one color.\"", "4", "4"),
            Card("Golgari Grave-Troll", "{4}{G}", "Creature — Troll Skeleton",
                "This creature enters with a +1/+1 counter on it for each creature card in your graveyard.\n{1}, Remove a +1/+1 counter from this creature: " +
                "Regenerate this creature.\nDredge 6 (If you would draw a card, you may mill six cards instead. If you do, return this card from your graveyard to " +
                "your hand.)", "0", "0"),
            Card("Golgari Thug", "{1}{B}", "Creature — Human Warrior",
                "When this creature dies, put target creature card from your graveyard on top of your library.\nDredge 4 (If you would draw a card, you may mill " +
                "four cards instead. If you do, return this card from your graveyard to your hand.)", "1", "1"),
            Card("Gond Gate", "", "Land — Gate",
                "Gates you control enter untapped.\n{T}: Add {C}.\n{T}: Add one mana of any color that a Gate you control could produce."),
            Card("Gonti, Canny Acquisitor", "{2}{B}{G}{U}", "Legendary Creature — Aetherborn Rogue",
                "Spells you cast but don't own cost {1} less to cast.\nWhenever one or more creatures you control deal combat damage to a player, look at the top " +
                "card of that player's library, then exile it face down. You may play that card for as long as it remains exiled, and mana of any type can be " +
                "spent to cast that spell.", "5", "5"),
            Card("Gorbag of Minas Morgul", "{1}{B}", "Legendary Creature — Orc Soldier",
                "Whenever a Goblin or Orc you control deals combat damage to a player, you may sacrifice it. When you do, choose one —\n• Draw a card.\n• Create a " +
                "Treasure token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")", "2", "2"),
            Card("Goreclaw, Terror of Qal Sisma", "{3}{G}", "Legendary Creature — Bear",
                "Creature spells you cast with power 4 or greater cost {2} less to cast.\nWhenever Goreclaw attacks, each creature you control with power 4 or " +
                "greater gets +1/+1 and gains trample until end of turn.", "4", "3"),
            Card("Gorilla Shaman", "{R}", "Creature — Ape Shaman",
                "{X}{X}{1}: Destroy target noncreature artifact with mana value X.", "1", "1"),
            Card("Gorma, the Gullet", "{1}{B}{G}", "Legendary Creature — Pest Frog",
                "Lifelink\nWhenever another creature you control dies, put a +1/+1 counter on Gorma.\nNontoken creatures you control enter with an additional " +
                "+1/+1 counter on them for each creature that died under your control this turn.", "1", "1"),
            Card("Gornog, the Red Reaper", "{2}{R}", "Legendary Creature — Minotaur Warrior",
                "Haste\nCowards can't block Warriors.\nWhenever one or more Warriors you control attack a player, target creature that player controls becomes a " +
                "Coward.\nAttacking Warriors you control get +X/+0, where X is the number of Cowards your opponents control.", "2", "3"),
            Card("Graf Rats", "{1}{B}", "Creature — Rat",
                "At the beginning of combat on your turn, if you both own and control this creature and a creature named Midnight Scavengers, exile them, then " +
                "meld them into Chittering Host.", "2", "1"),
            Card("Grafted Exoskeleton", "{4}", "Artifact — Equipment",
                "Equipped creature gets +2/+2 and has infect. (It deals damage to creatures in the form of -1/-1 counters and to players in the form of poison " +
                "counters.)\nWhenever this Equipment becomes unattached from a permanent, sacrifice that permanent.\nEquip {2}"),
            Card("Grafted Wargear", "{3}", "Artifact — Equipment",
                "Equipped creature gets +3/+2.\nWhenever this Equipment becomes unattached from a permanent, sacrifice that permanent.\nEquip {0} ({0}: Attach to " +
                "target creature you control. Equip only as a sorcery.)"),
            Card("Grand Abolisher", "{W}{W}", "Creature — Human Cleric",
                "During your turn, your opponents can't cast spells or activate abilities of artifacts, creatures, or enchantments.", "2", "2"),
            Card("Grapeshot", "{1}{R}", "Sorcery",
                "Grapeshot deals 1 damage to any target.\nStorm (When you cast this spell, copy it for each spell cast before it this turn. You may choose new " +
                "targets for the copies.)"),
            Card("Grave Pact", "{1}{B}{B}{B}", "Enchantment",
                "Whenever a creature you control dies, each other player sacrifices a creature of their choice."),
            Card("Grave Sifter", "{5}{G}", "Creature — Elemental Beast",
                "When this creature enters, each player chooses a creature type and returns any number of cards of that type from their graveyard to their " +
                "hand.", "5", "7"),
            Card("Gravecrawler", "{B}", "Creature — Zombie",
                "This creature can't block.\nYou may cast this card from your graveyard as long as you control a Zombie.", "2", "1"),
            Card("Gray Merchant of Asphodel", "{3}{B}{B}", "Creature — Zombie",
                "When this creature enters, each opponent loses X life, where X is your devotion to black. You gain life equal to the life lost this way. (Each {B} " +
                "in the mana costs of permanents you control counts toward your devotion to black.)", "2", "4"),
            Card("Grazilaxx, Illithid Scholar", "{1}{U}{U}", "Legendary Creature — Horror",
                "Whenever a creature you control becomes blocked, you may return it to its owner's hand.\nWhenever one or more creatures you control deal " +
                "combat damage to a player, draw a card.", "3", "2"),
            Card("Great Intelligence's Plan", "{4}{U}{B}", "Sorcery",
                "Draw three cards. Then target opponent faces a villainous choice — They discard three cards, or you may cast a spell from your hand without " +
                "paying its mana cost."),
            Card("Great Train Heist", "{R}", "Instant",
                "Spree (Choose one or more additional costs.)\n+ {2}{R} — Untap all creatures you control. If it's your combat phase, there is an additional " +
                "combat phase after this phase.\n+ {2} — Creatures you control get +1/+0 and gain first strike until end of turn.\n+ {R} — Choose target opponent. " +
                "Whenever a creature you control deals combat damage to that player this turn, create a tapped Treasure token."),
            Card("Greater Gargadon", "{9}{R}", "Creature — Beast",
                "Suspend 10—{R}\nSacrifice an artifact, creature, or land: Remove a time counter from this card. Activate only if this card is suspended.", "9", "7"),
            Card("Greater Good", "{2}{G}{G}", "Enchantment",
                "Sacrifice a creature: Draw cards equal to the sacrificed creature's power, then discard three cards."),
            Card("Green Sun's Zenith", "{X}{G}", "Sorcery",
                "Search your library for a green creature card with mana value X or less, put it onto the battlefield, then shuffle. Shuffle Green Sun's Zenith " +
                "into its owner's library."),
            Card("Gremlin Tamer", "{W}{U}", "Creature — Human Scout",
                "Eerie — Whenever an enchantment you control enters and whenever you fully unlock a Room, create a 1/1 red Gremlin creature token.", "2", "2"),
            Card("Grief", "{2}{B}{B}", "Creature — Elemental Incarnation",
                "Menace\nWhen this creature enters, target opponent reveals their hand. You choose a nonland card from it. That player discards that " +
                "card.\nEvoke—Exile a black card from your hand.", "3", "2"),
            Card("Grievous Wound", "{3}{B}{B}", "Enchantment — Aura",
                "Enchant player\nEnchanted player can't gain life.\nWhenever enchanted player is dealt damage, they lose half their life, rounded up."),
            Card("Grim Haruspex", "{2}{B}", "Creature — Human Wizard",
                "Morph {B} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph cost.)\nWhenever another nontoken " +
                "creature you control dies, draw a card.", "3", "2"),
            Card("Grim Hireling", "{3}{B}", "Creature — Tiefling Rogue",
                "Whenever one or more creatures you control deal combat damage to a player, create two Treasure tokens.\n{B}, Sacrifice X Treasures: Target " +
                "creature gets -X/-X until end of turn. Activate only as a sorcery.", "3", "2"),
            Card("Grim Reaper's Sprint", "{4}{R}", "Enchantment — Aura",
                "Morbid — This spell costs {3} less to cast if a creature died this turn.\nEnchant creature\nWhen this Aura enters, untap each creature you " +
                "control. If it's your main phase, there is an additional combat phase after this phase.\nEnchanted creature gets +2/+2 and has haste."),
            Card("Grindstone", "{1}", "Artifact",
                "{3}, {T}: Target player mills two cards. If two cards that share a color were milled this way, repeat this process."),
            Card("Grinning Ignus", "{2}{R}", "Creature — Elemental",
                "{R}, Return this creature to its owner's hand: Add {C}{C}{R}. Activate only as a sorcery.", "2", "2"),
            Card("Grizzly Bears", "{1}{G}", "Creature — Bear",
                "", "2", "2"),
            Card("Grolnok, the Omnivore", "{2}{G}{U}", "Legendary Creature — Frog",
                "Whenever a Frog you control attacks, mill three cards.\nWhenever a permanent card is put into your graveyard from your library, exile it " +
                "with a croak counter on it.\nYou may play lands and cast spells from among cards you own in exile with croak counters on them.", "3", "3"),
            Card("Grothama, All-Devouring", "{3}{G}{G}", "Legendary Creature — Wurm",
                "Other creatures have \"Whenever this creature attacks, you may have it fight Grothama, All-Devouring.\"\nWhen Grothama leaves the " +
                "battlefield, each player draws cards equal to the amount of damage dealt to Grothama this turn by sources they controlled.", "10", "8"),
            Card("Groundswell", "{G}", "Instant",
                "Target creature gets +2/+2 until end of turn.\nLandfall — If you had a land enter the battlefield under your control this turn, that " +
                "creature gets +4/+4 until end of turn instead."),
            Card("Grove of the Burnwillows", "", "Land",
                "{T}: Add {C}.\n{T}: Add {R} or {G}. Each opponent gains 1 life."),
            Card("Grunn, the Lonely King", "{4}{G}{G}", "Legendary Creature — Ape Warrior",
                "Kicker {3} (You may pay an additional {3} as you cast this spell.)\nIf Grunn was kicked, it enters with five +1/+1 counters on it.\nWhenever " +
                "Grunn attacks alone, double its power and toughness until end of turn.", "5", "5"),
            Card("Gryff's Boon", "{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +1/+0 and has flying.\n{3}{W}: Return this card from your graveyard to the battlefield attached to " +
                "target creature. Activate only as a sorcery."),
            Card("Gríma, Saruman's Footman", "{2}{U}{B}", "Legendary Creature — Human Advisor",
                "Gríma can't be blocked.\nWhenever Gríma deals combat damage to a player, that player exiles cards from the top of their library until they exile " +
                "an instant or sorcery card. You may cast that card without paying its mana cost. Then that player puts the exiled cards that weren't cast this " +
                "way on the bottom of their library in a random order.", "1", "4"),
            Card("Guardian Project", "{3}{G}", "Enchantment",
                "Whenever a nontoken creature you control enters, if it doesn't have the same name as another creature you control or a creature card in your " +
                "graveyard, draw a card."),
            Card("Guardian Scalelord", "{4}{W}", "Creature — Dragon",
                "Backup 1 (When this creature enters, put a +1/+1 counter on target creature. If that's another creature, it gains the following abilities until " +
                "end of turn.)\nFlying\nWhenever this creature attacks, return target nonland permanent card with mana value X or less from your graveyard to the " +
                "battlefield, where X is this creature's power.", "3", "4"),
            Card("Guardian Sunmare", "{3}{W}{W}", "Creature — Horse Mount",
                "Ward {2}\nWhenever this creature attacks while saddled, search your library for a nonland permanent card with mana value 3 or less, put it onto " +
                "the battlefield, then shuffle.\nSaddle 4", "5", "5"),
            Card("Gudul Lurker", "{U}", "Creature — Salamander",
                "This creature can't be blocked.\nMegamorph {U} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its " +
                "megamorph cost and put a +1/+1 counter on it.)", "1", "1"),
            Card("Guidelight Matrix", "{2}", "Artifact",
                "When this artifact enters, draw a card.\n{2}, {T}: Target Mount you control becomes saddled until end of turn. Activate only as a sorcery.\n{2}, " +
                "{T}: Target Vehicle you control becomes an artifact creature until end of turn."),
            Card("Guild Artisan", "{1}{R}", "Legendary Enchantment — Background",
                "Commander creatures you own have \"Whenever this creature attacks a player, if no opponent has more life than that player, you create two " +
                "Treasure tokens.\" (They're artifacts with \"{T}, Sacrifice this token: Add one mana of any color.\")"),
            Card("Guildmages' Forum", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Add one mana of any color. If that mana is spent on a multicolored creature spell, that creature enters with an " +
                "additional +1/+1 counter on it."),
            Card("Guiltfeeder", "{3}{B}{B}", "Creature — Horror",
                "Fear (This creature can't be blocked except by artifact creatures and/or black creatures.)\nWhenever this creature attacks and isn't blocked, " +
                "defending player loses 1 life for each card in their graveyard.", "0", "4"),
            Card("Gwaihir the Windlord", "{4}{W}{U}", "Legendary Creature — Bird Noble",
                "This spell costs {2} less to cast as long as you've drawn two or more cards this turn.\nFlying, vigilance\nOther Birds you control have vigilance.", "4", "4"),
            Card("Gwenom, Remorseless", "{3}{B}{B}", "Legendary Creature — Symbiote Spider Hero",
                "Deathtouch, lifelink\nWhenever Gwenom attacks, until end of turn, you may look at the top card of your library any time and you may play cards " +
                "from the top of your library. If you cast a spell this way, pay life equal to its mana value rather than pay its mana cost.", "4", "4"),
            Card("Gyome, Master Chef", "{2}{B}{G}", "Legendary Creature — Troll Warlock",
                "Trample\nAt the beginning of your end step, create a number of Food tokens equal to the number of nontoken creatures you had enter the " +
                "battlefield under your control this turn.\n{1}, Sacrifice a Food: Target creature gains indestructible until end of turn. Tap it.", "5", "3"),
            Card("Gyre Sage", "{1}{G}", "Creature — Elf Druid",
                "Evolve (Whenever a creature you control enters, if that creature has greater power or toughness than this creature, put a +1/+1 counter on this " +
                "creature.)\n{T}: Add {G} for each +1/+1 counter on this creature.", "1", "2"),
            Card("Gyruda, Doom of Depths", "{4}{U/B}{U/B}", "Legendary Creature — Demon Kraken",
                "Companion — Your starting deck contains only cards with even mana values. (If this card is your chosen companion, you may put it into your hand " +
                "from outside the game for {3} as a sorcery.)\nWhen Gyruda enters, each player mills four cards. Put a creature card with an even mana value from " +
                "among the milled cards onto the battlefield under your control.", "6", "6"),
            Card("HELIOS One", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: You get {E} (an energy counter).\n{3}, {T}, Pay X {E}, Sacrifice this land: Destroy target nonland permanent with mana " +
                "value X. Activate only as a sorcery."),
            Card("Haakon, Stromgald Scourge", "{1}{B}{B}", "Legendary Creature — Zombie Knight",
                "You may cast this card from your graveyard, but not from anywhere else.\nAs long as Haakon is on the battlefield, you may cast Knight spells from " +
                "your graveyard.\nWhen Haakon dies, you lose 2 life.", "3", "3"),
            Card("Hakbal of the Surging Soul", "{2}{G}{U}", "Legendary Creature — Merfolk Scout",
                "At the beginning of combat on your turn, each Merfolk creature you control explores. (Reveal the top card of your library. Put that card into " +
                "your hand if it's a land. Otherwise, put a +1/+1 counter on the exploring creature, then put the card back or put it into your " +
                "graveyard.)\nWhenever Hakbal attacks, you may put a land card from your hand onto the battlefield. If you don't, draw a card.", "3", "3"),
            Card("Haliya, Guided by Light", "{2}{W}", "Legendary Creature — Human Soldier",
                "Whenever Haliya or another creature or artifact you control enters, you gain 1 life.\nAt the beginning of your end step, draw a card if " +
                "you've gained 3 or more life this turn.\nWarp {W} (You may cast this card from your hand for its warp cost. Exile this creature at the " +
                "beginning of the next end step, then you may cast it from exile on a later turn.)", "3", "3"),
            Card("Hall of Storm Giants", "", "Land",
                "If you control two or more other lands, this land enters tapped.\n{T}: Add {U}.\n{5}{U}: Until end of turn, this land becomes a 7/7 blue Giant " +
                "creature with ward {3}. It's still a land. (Whenever it becomes the target of a spell or ability an opponent controls, counter it unless that " +
                "player pays {3}.)"),
            Card("Hall of Tagsin", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Add one mana of any color.\n{4}, {T}: Create a tapped Powerstone token. (It's an artifact with \"{T}: Add {C}. This mana " +
                "can't be spent to cast a nonartifact spell.\")"),
            Card("Hall of the Bandit Lord", "", "Legendary Land",
                "Hall of the Bandit Lord enters tapped.\n{T}, Pay 3 life: Add {C}. If that mana is spent on a creature spell, it gains haste."),
            Card("Hallowed Fountain", "", "Land — Plains Island",
                "({T}: Add {W} or {U}.)\nAs this land enters, you may pay 2 life. If you don't, it enters tapped."),
            Card("Halo Forager", "{1}{U}{B}", "Creature — Faerie Rogue",
                "Flying\nWhen this creature enters, you may pay {X}. When you do, you may cast target instant or sorcery card with mana value X from a graveyard " +
                "without paying its mana cost. If that spell would be put into a graveyard, exile it instead.", "3", "1"),
            Card("Hama Pashar, Ruin Seeker", "{1}{W}{U}", "Legendary Creature — Human Wizard",
                "Room abilities of dungeons you own trigger an additional time.", "2", "3"),
            Card("Hammer of Nazahn", "{4}", "Legendary Artifact — Equipment",
                "Whenever Hammer of Nazahn or another Equipment you control enters, you may attach that Equipment to target creature you control.\nEquipped " +
                "creature gets +2/+0 and has indestructible.\nEquip {4}"),
            Card("Hammerhead Tyrant", "{4}{U}{U}", "Creature — Dragon",
                "Flying\nWhenever you cast a spell, return up to one target nonland permanent an opponent controls with mana value less than or equal to that " +
                "spell's mana value to its owner's hand.", "6", "6"),
            Card("Hancock, Ghoulish Mayor", "{2}{B}", "Legendary Creature — Zombie Mutant Advisor",
                "Each other creature you control that's a Zombie or Mutant gets +X/+X, where X is the number of counters on Hancock.\nUndying (When this creature " +
                "dies, if it had no +1/+1 counters on it, return it to the battlefield under its owner's control with a +1/+1 counter on it.)", "2", "1"),
            Card("Hanweir Battlements", "", "Land",
                "{T}: Add {C}.\n{R}, {T}: Target creature gains haste until end of turn.\n{3}{R}{R}, {T}: If you both own and control this land and a creature " +
                "named Hanweir Garrison, exile them, then meld them into Hanweir, the Writhing Township."),
            Card("Hanweir Garrison", "{2}{R}", "Creature — Human Soldier",
                "Whenever this creature attacks, create two 1/1 red Human creature tokens that are tapped and attacking.\n(Melds with Hanweir Battlements.)", "2", "3"),
            Card("Harald, King of Skemfar", "{1}{B}{G}", "Legendary Creature — Elf Warrior",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhen Harald enters, look at the top five cards of your library. You may " +
                "reveal an Elf, Warrior, or Tyvar card from among them and put it into your hand. Put the rest on the bottom of your library in a random order.", "3", "2"),
            Card("Harmless Offering", "{2}{R}", "Sorcery",
                "Target opponent gains control of target permanent you control."),
            Card("Harmonic Prodigy", "{1}{R}", "Creature — Human Wizard",
                "Prowess (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)\nIf a triggered ability of a Shaman or another Wizard " +
                "you control triggers, that ability triggers an additional time.", "1", "3"),
            Card("Harper Recruiter", "{2}{W}", "Creature — Human Warrior",
                "Flying\nWhenever this creature attacks, look at the top four cards of your library. You may reveal a Cleric card, a Rogue card, a Warrior card, " +
                "and/or a Wizard card from among them and put those cards into your hand. Put the rest on the bottom of your library in a random order.", "3", "1"),
            Card("Harsh Mercy", "{2}{W}", "Sorcery",
                "Each player chooses a creature type. Destroy all creatures that aren't of a type chosen this way. They can't be regenerated."),
            Card("Haste Magic", "{1}{R}", "Instant",
                "Target creature gets +3/+1 and gains haste until end of turn. Exile the top card of your library. You may play it until your next end step."),
            Card("Hate Mirage", "{3}{R}", "Sorcery",
                "Choose up to two target creatures you don't control. For each of those creatures, create a token that's a copy of that creature. Those " +
                "tokens gain haste. Exile them at the beginning of the next end step."),
            Card("Hateful Eidolon", "{B}", "Enchantment Creature — Spirit",
                "Lifelink\nWhenever an enchanted creature dies, draw a card for each Aura you controlled that was attached to it.", "1", "2"),
            Card("Haunted Fengraf", "", "Land",
                "{T}: Add {C}.\n{3}, {T}, Sacrifice this land: Return a creature card at random from your graveyard to your hand."),
            Card("Havi, the All-Father", "{3}{R}{G}{W}", "Legendary Creature — God Warrior",
                "Havi has indestructible as long as there are four or more historic cards in your graveyard. (Artifacts, legendaries, and Sagas are " +
                "historic.)\nSage Project — Whenever Havi or another legendary creature you control dies, return target legendary creature card with lesser mana " +
                "value from your graveyard to the battlefield tapped.", "6", "6"),
            Card("Haze Frog", "{3}{G}{G}", "Creature — Frog",
                "Flash (You may cast this spell any time you could cast an instant.)\nWhen this creature enters, prevent all combat damage that other creatures " +
                "would deal this turn.", "2", "1"),
            Card("Hazel of the Rootbloom", "{2}{B}{G}", "Legendary Creature — Squirrel Druid",
                "{T}, Pay 2 life, Tap X untapped tokens you control: Add X mana in any combination of colors.\nAt the beginning of your end step, create a token " +
                "that's a copy of target token you control. If that token is a Squirrel, instead create two tokens that are copies of it.", "3", "5"),
            Card("Hazel's Brewmaster", "{3}{B}", "Creature — Squirrel Warlock",
                "Menace\nWhenever this creature enters or attacks, exile up to one target card from a graveyard and create a Food token.\nFoods you control have " +
                "all activated abilities of all creature cards exiled with this creature.", "3", "4"),
            Card("Headliner Scarlett", "{3}{R}", "Legendary Creature — Human Warlock",
                "Haste\nWhen Headliner Scarlett enters, creatures target player controls can't block this turn.\nAt the beginning of your upkeep, exile the top " +
                "card of your library face down. You may look at and play that card this turn.", "3", "3"),
            Card("Healing Salve", "{W}", "Instant",
                "Choose one —\n• Target player gains 3 life.\n• Prevent the next 3 damage that would be dealt to any target this turn."),
            Card("Hearthhull, the Worldseed", "{1}{B}{R}{G}", "Legendary Artifact — Spacecraft",
                "Station (Tap another creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a sorcery. It's an " +
                "artifact creature at 8+.)\n2+ | {1}, {T}, Sacrifice a land: Draw two cards. You may play an additional land this turn.\n8+ | Flying, " +
                "vigilance, haste\nWhenever you sacrifice a land, each opponent loses 2 life.", "6", "7"),
            Card("Heartless Hidetsugu", "{3}{R}{R}", "Legendary Creature — Ogre Shaman",
                "{T}: Heartless Hidetsugu deals damage to each player equal to half that player's life total, rounded down.", "4", "3"),
            Card("Heartwood Storyteller", "{1}{G}{G}", "Creature — Treefolk",
                "Whenever a player casts a noncreature spell, each of that player's opponents may draw a card.", "2", "3"),
            Card("Heat Shimmer", "{2}{R}", "Sorcery",
                "Create a token that's a copy of target creature, except it has haste and \"At the beginning of the end step, exile this token.\""),
            Card("Heiko Yamazaki, the General", "{3}{R}", "Legendary Creature — Human Samurai",
                "Trample\nWhenever a Samurai or Warrior you control attacks alone, you may cast target artifact card from your graveyard this turn.", "3", "3"),
            Card("Heirloom Blade", "{3}", "Artifact — Equipment",
                "Equipped creature gets +3/+1.\nWhenever equipped creature dies, you may reveal cards from the top of your library until you reveal a creature " +
                "card that shares a creature type with it. Put that card into your hand and the rest on the bottom of your library in a random order.\nEquip {1}"),
            Card("Helga, Skittish Seer", "{G}{W}{U}", "Legendary Creature — Frog Druid",
                "Whenever you cast a creature spell with mana value 4 or greater, you draw a card, gain 1 life, and put a +1/+1 counter on Helga.\n{T}: Add X mana " +
                "of any one color, where X is Helga's power. Spend this mana only to cast creature spells with mana value 4 or greater or creature spells with {X} " +
                "in their mana costs.", "1", "3"),
            Card("Heliod, Sun-Crowned", "{2}{W}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to white is less than five, Heliod isn't a creature.\nWhenever you gain life, put a +1/+1 counter on " +
                "target creature or enchantment you control.\n{1}{W}: Another target creature gains lifelink until end of turn.", "5", "5"),
            Card("Helitrooper", "{1}{W}", "Creature — Human Soldier",
                "Flying\nWhenever this creature attacks, another target attacking creature gains flying until end of turn.\nEquip abilities you activate that " +
                "target this creature cost {2} less to activate.", "1", "2"),
            Card("Hell to Pay", "{X}{R}", "Sorcery",
                "Hell to Pay deals X damage to target creature. Create a number of tapped Treasure tokens equal to the amount of excess damage dealt to that " +
                "creature this way."),
            Card("Hell's Caretaker", "{3}{B}", "Creature — Horror",
                "{T}, Sacrifice a creature: Return target creature card from your graveyard to the battlefield. Activate only during your upkeep.", "1", "1"),
            Card("Hellkite Courser", "{4}{R}{R}", "Creature — Dragon",
                "Flying\nWhen this creature enters, you may put a commander you own from the command zone onto the battlefield. It gains haste. Return it to the " +
                "command zone at the beginning of the next end step.", "6", "5"),
            Card("Hellkite Tyrant", "{4}{R}{R}", "Creature — Dragon",
                "Flying, trample\nWhenever this creature deals combat damage to a player, gain control of all artifacts that player controls.\nAt the beginning of " +
                "your upkeep, if you control twenty or more artifacts, you win the game.", "6", "5"),
            Card("Hellrider", "{2}{R}{R}", "Creature — Devil",
                "Haste\nWhenever a creature you control attacks, this creature deals 1 damage to the player or planeswalker it's attacking.", "3", "3"),
            Card("Helm of the Host", "{4}", "Legendary Artifact — Equipment",
                "At the beginning of combat on your turn, create a token that's a copy of equipped creature, except the token isn't legendary. That token gains " +
                "haste.\nEquip {5}"),
            Card("Herald of Amity", "{3}{W}", "Creature — Griffin",
                "Flying\nWhen this creature enters, exile the top eight cards of your library. You may cast an Aura spell from among them without paying its mana " +
                "cost. Then put the rest on the bottom of your library in a random order.\nWhenever this creature attacks, it gets +X/+X until end of turn, where " +
                "X is the number of Auras you control.", "2", "2"),
            Card("Herald of Secret Streams", "{3}{U}", "Creature — Merfolk Warrior",
                "Creatures you control with +1/+1 counters on them can't be blocked.", "2", "3"),
            Card("Heraldic Banner", "{3}", "Artifact",
                "As this artifact enters, choose a color.\nCreatures you control of the chosen color get +1/+0.\n{T}: Add one mana of the chosen color."),
            Card("Herd Heirloom", "{1}{G}", "Artifact",
                "{T}: Add one mana of any color. Spend this mana only to cast a creature spell.\n{T}: Until end of turn, target creature you control with power 4 " +
                "or greater gains trample and \"Whenever this creature deals combat damage to a player, draw a card.\""),
            Card("Here Comes a New Hero!", "{X}{2}{U}", "Sorcery",
                "Target player draws X cards. Create a token that's a copy of up to one target creature with mana value X or less."),
            Card("Hero of Iroas", "{1}{W}", "Creature — Human Soldier",
                "Aura spells you cast cost {1} less to cast.\nHeroic — Whenever you cast a spell that targets this creature, put a +1/+1 counter on this creature.", "2", "2"),
            Card("Heroes' Hangout", "{R}", "Sorcery",
                "Choose one —\n• Date Night — Exile the top two cards of your library. Choose one of them. Until the end of your next turn, you may play that " +
                "card.\n• Patrol Night — One or two target creatures each get +1/+0 and gain first strike until end of turn."),
            Card("Hex Magic", "{2}{R}", "Sorcery — Arcane",
                "Exile all the cards from your hand, then draw that many cards. Until the end of your next turn, you may play cards exiled this way."),
            Card("Hexgold Halberd", "{1}{R}", "Artifact — Equipment",
                "For Mirrodin! (When this Equipment enters, create a 2/2 red Rebel creature token, then attach this to it.)\nDuring your turn, equipped creature " +
                "has first strike and trample.\nEquip {2}{R}"),
            Card("Hexing Squelcher", "{1}{R}", "Creature — Goblin Sorcerer",
                "This spell can't be countered.\nWard—Pay 2 life.\nSpells you control can't be countered.\nOther creatures you control have \"Ward—Pay 2 life.\"", "2", "2"),
            Card("Hexplate Wallbreaker", "{3}{R}{R}", "Artifact — Equipment",
                "For Mirrodin! (When this Equipment enters, create a 2/2 red Rebel creature token, then attach this to it.)\nEquipped creature gets " +
                "+2/+2.\nWhenever equipped creature attacks, if it's the first combat phase of the turn, untap each attacking creature. After this phase, there is " +
                "an additional combat phase.\nEquip {3}{R}"),
            Card("Hickory Woodlot", "", "Land",
                "This land enters tapped with two depletion counters on it.\n{T}, Remove a depletion counter from this land: Add {G}{G}. If there are no depletion " +
                "counters on this land, sacrifice it."),
            Card("Hidden Lair", "", "Land",
                "{T}: Add {C}.\n{T}: Add {U} or {B}. Activate only if this land entered this turn or if you control a basic land."),
            Card("Hidden Strings", "{1}{U}", "Sorcery",
                "You may tap or untap target permanent, then you may tap or untap another target permanent.\nCipher (Then you may exile this spell card encoded on " +
                "a creature you control. Whenever that creature deals combat damage to a player, its controller may cast a copy of the encoded card without paying " +
                "its mana cost.)"),
            Card("Hide on the Ceiling", "{X}{U}", "Instant",
                "Exile X target artifacts and/or creatures. Return the exiled cards to the battlefield under their owners' control at the beginning of the next " +
                "end step."),
            Card("Hideous Taskmaster", "{6}{R}", "Creature — Eldrazi",
                "Devoid (This card has no color.)\nWhen you cast this spell, for each opponent, gain control of up to one target creature that player controls " +
                "until end of turn. Untap those creatures. They gain trample, haste, and annihilator 1 until end of turn.\nTrample, haste, annihilator 1 (Whenever " +
                "this creature attacks, defending player sacrifices a permanent of their choice.)", "7", "2"),
            Card("High Alert", "{1}{W}{U}", "Enchantment",
                "Each creature you control assigns combat damage equal to its toughness rather than its power.\nCreatures you control can attack as though " +
                "they didn't have defender.\n{2}{W}{U}: Untap target creature."),
            Card("High Fae Trickster", "{3}{U}", "Creature — Faerie Wizard",
                "Flash (You may cast this spell any time you could cast an instant.)\nFlying\nYou may cast spells as though they had flash.", "4", "2"),
            Card("High Ground", "{W}", "Enchantment",
                "Each creature you control can block an additional creature each combat."),
            Card("High Perfect Morcant", "{2}{B}{G}", "Legendary Creature — Elf Noble",
                "Whenever High Perfect Morcant or another Elf you control enters, each opponent blights 1. (They each put a -1/-1 counter on a creature they " +
                "control.)\nTap three untapped Elves you control: Proliferate. Activate only as a sorcery. (Choose any number of permanents and/or players, then " +
                "give each another counter of each kind already there.)", "4", "4"),
            Card("High Score", "{2}{G}", "Enchantment",
                "If one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters are put on it instead.\nAt the beginning " +
                "of your end step, draw a card if you control a creature with the greatest power among creatures on the battlefield."),
            Card("High Tide", "{U}", "Instant",
                "Until end of turn, whenever a player taps an Island for mana, that player adds an additional {U}."),
            Card("Highway Robbery", "{1}{R}", "Sorcery",
                "You may discard a card or sacrifice a land. If you do, draw two cards.\nPlot {1}{R} (You may pay {1}{R} and exile this card from your hand. Cast " +
                "it as a sorcery on a later turn without paying its mana cost. Plot only as a sorcery.)"),
            Card("Hinata, Dawn-Crowned", "{1}{U}{R}{W}", "Legendary Creature — Kirin Spirit",
                "Flying, trample\nSpells you cast cost {1} less to cast for each target.\nSpells your opponents cast cost {1} more to cast for each target.", "4", "4"),
            Card("Hissing Miasma", "{1}{B}{B}", "Enchantment",
                "Whenever a creature attacks you, its controller loses 1 life."),
            Card("Hit the Mother Lode", "{4}{R}{R}{R}", "Sorcery",
                "Discover 10. If the discovered card's mana value is less than 10, create a number of tapped Treasure tokens equal to the difference. (To discover " +
                "10, exile cards from the top of your library until you exile a nonland card with mana value 10 or less. Cast it without paying its mana cost or " +
                "put it into your hand. Put the rest on the bottom in a random order.)"),
            Card("Hive Mind", "{5}{U}", "Enchantment",
                "Whenever a player casts an instant or sorcery spell, each other player copies that spell. Each of those players may choose new targets " +
                "for their copy."),
            Card("Hive of the Eye Tyrant", "", "Land",
                "If you control two or more other lands, this land enters tapped.\n{T}: Add {B}.\n{3}{B}: Until end of turn, this land becomes a 3/3 black " +
                "Beholder creature with menace and \"Whenever this creature attacks, exile target card from defending player's graveyard.\" It's still a land."),
            Card("Hoarder's Greed", "{3}{B}", "Sorcery",
                "You lose 2 life and draw two cards, then clash with an opponent. If you win, repeat this process. (Each clashing player reveals the top " +
                "card of their library, then puts that card on their choice of the top or bottom. A player wins if their card had a greater mana value.)"),
            Card("Hoarding Broodlord", "{5}{B}{B}{B}", "Creature — Dragon",
                "Convoke\nFlying\nWhen this creature enters, search your library for a card, exile it face down, then shuffle. For as long as that card remains " +
                "exiled, you may play it.\nSpells you cast from exile have convoke.", "7", "6"),
            Card("Hoarding Dragon", "{3}{R}{R}", "Creature — Dragon",
                "Flying\nWhen this creature enters, you may search your library for an artifact card, exile it, then shuffle.\nWhen this creature dies, you may " +
                "put the exiled card into its owner's hand.", "4", "4"),
            Card("Hoarding Ogre", "{3}{R}", "Creature — Ogre",
                "Whenever this creature attacks, roll a d20.\n1—9 | Create a Treasure token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of " +
                "any color.\")\n10—19 | Create two Treasure tokens.\n20 | Create three Treasure tokens.", "3", "3"),
            Card("Hobbit's Sting", "{1}{W}", "Instant",
                "Hobbit's Sting deals X damage to target creature, where X is the number of creatures you control plus the number of Foods you control."),
            Card("Hollowmurk Siege", "{B}{G}", "Enchantment",
                "As this enchantment enters, choose Sultai or Abzan.\n• Sultai — Whenever a counter is put on a creature you control, draw a card. This ability " +
                "triggers only once each turn.\n• Abzan — Whenever you attack, put a +1/+1 counter on target attacking creature. It gains menace until end of turn."),
            Card("Homeward Path", "", "Land",
                "{T}: Add {C}.\n{T}: Each player gains control of all creatures they own."),
            Card("Hooded Hydra", "{X}{G}{G}", "Creature — Snake Hydra",
                "This creature enters with X +1/+1 counters on it.\nWhen this creature dies, create a 1/1 green Snake creature token for each +1/+1 counter on " +
                "it.\nMorph {3}{G}{G}\nAs this creature is turned face up, put five +1/+1 counters on it.", "0", "0"),
            Card("Hope of Ghirapur", "{1}", "Legendary Artifact Creature — Thopter",
                "Flying\nSacrifice Hope of Ghirapur: Until your next turn, target player who was dealt combat damage by Hope of Ghirapur this turn can't cast " +
                "noncreature spells.", "1", "1"),
            Card("Horizon Explorer", "{2}{G}", "Creature — Insect Scout",
                "Lands you control enter untapped.\nWhenever you attack a player, create a Lander token. (It's an artifact with \"{2}, {T}, Sacrifice this token: " +
                "Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.\")", "2", "4"),
            Card("Horizon Stone", "{5}", "Artifact",
                "If you would lose unspent mana, that mana becomes colorless instead."),
            Card("Hormagaunt Horde", "{X}{G}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nEndless Swarm — Whenever a land you " +
                "control enters, you may pay {2}{G}. If you do, return this card from your graveyard to your hand.", "1", "1"),
            Card("Horn of the Mark", "{2}", "Legendary Artifact",
                "Whenever two or more creatures you control attack a player, look at the top five cards of your library. You may reveal a creature card from among " +
                "them and put it into your hand. Put the rest on the bottom of your library in a random order."),
            Card("Host of the Hereafter", "{2}{B}{G}", "Creature — Zombie Warlock",
                "This creature enters with two +1/+1 counters on it.\nWhenever this creature or another creature you control dies, if it had counters on " +
                "it, put its counters on up to one target creature you control.", "2", "2"),
            Card("Hotshot Mechanic", "{W}", "Artifact Creature — Fox Pilot",
                "This creature crews Vehicles as though its power were 2 greater.", "2", "1"),
            Card("Hour of Reckoning", "{4}{W}{W}{W}", "Sorcery",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nDestroy all nontoken creatures."),
            Card("Hourglass of the Lost", "{2}{W}", "Artifact",
                "{T}: Add {W}. Put a time counter on this artifact.\n{T}, Remove X time counters from this artifact and exile it: Return each nonland permanent " +
                "card with mana value X from your graveyard to the battlefield. Activate only as a sorcery."),
            Card("Howlsquad Heavy", "{2}{R}", "Creature — Goblin Mercenary",
                "Start your engines!\nOther Goblins you control have haste.\nAt the beginning of combat on your turn, create a 1/1 red Goblin creature token. That " +
                "token attacks this combat if able.\nMax speed — {T}: Add {R} for each Goblin you control.", "2", "3"),
            Card("Hraesvelgr of the First Brood", "{4}{U}", "Legendary Creature — Elder Dragon",
                "Flying, vigilance, ward {2}\nShiva's Aid — When Hraesvelgr enters and whenever you cast a noncreature spell, target creature gets +1/+0 until end " +
                "of turn and can't be blocked this turn.", "5", "5"),
            Card("Huatli, Radiant Champion", "{2}{G}{W}", "Legendary Planeswalker — Huatli",
                "+1: Put a loyalty counter on Huatli for each creature you control.\n−1: Target creature gets +X/+X until end of turn, where X is the number of " +
                "creatures you control.\n−8: You get an emblem with \"Whenever a creature you control enters, you may draw a card.\"", loyalty: 3),
            Card("Hullbreaker Horror", "{5}{U}{U}", "Creature — Kraken Horror",
                "Flash\nThis spell can't be countered.\nWhenever you cast a spell, choose up to one —\n• Return target spell you don't control to its owner's " +
                "hand.\n• Return target nonland permanent to its owner's hand.", "7", "8"),
            Card("Humility", "{2}{W}{W}", "Enchantment",
                "All creatures lose all abilities and have base power and toughness 1/1."),
            Card("Hungering Hydra", "{X}{G}", "Creature — Hydra",
                "This creature enters with X +1/+1 counters on it.\nThis creature can't be blocked by more than one creature.\nWhenever this creature is dealt " +
                "damage, put that many +1/+1 counters on it. (It must survive the damage to get the counters.)", "0", "0"),
            Card("Hunted Bonebrute", "{2}{B}", "Creature — Skeleton Beast",
                "Menace\nWhen this creature enters, target opponent creates two 1/1 white Dog creature tokens.\nWhen this creature dies, each opponent loses 3 " +
                "life.\nDisguise {1}{B}", "6", "2"),
            Card("Hunter's Blowgun", "{1}", "Artifact — Equipment",
                "Equipped creature gets +1/+1.\nEquipped creature has deathtouch during your turn. Otherwise, it has reach.\nEquip {2} ({2}: Attach to target " +
                "creature you control. Equip only as a sorcery.)"),
            Card("Hunter's Prowess", "{4}{G}", "Sorcery",
                "Until end of turn, target creature gets +3/+3 and gains trample and \"Whenever this creature deals combat damage to a player, draw that many " +
                "cards.\""),
            Card("Hushbringer", "{1}{W}", "Creature — Faerie",
                "Flying, lifelink\nCreatures entering or dying don't cause abilities to trigger.", "1", "2"),
            Card("Huskburster Swarm", "{7}{B}", "Creature — Elemental Insect",
                "This spell costs {1} less to cast for each creature card you own in exile and in your graveyard.\nMenace, deathtouch", "6", "6"),
            Card("Hydra Broodmaster", "{4}{G}{G}", "Creature — Hydra",
                "{X}{X}{G}: Monstrosity X. (If this creature isn't monstrous, put X +1/+1 counters on it and it becomes monstrous.)\nWhen this creature becomes " +
                "monstrous, create X X/X green Hydra creature tokens.", "7", "7"),
            Card("Hylda of the Icy Crown", "{2}{W}{U}", "Legendary Creature — Human Warlock",
                "Whenever you tap an untapped creature an opponent controls, you may pay {1}. When you do, choose one —\n• Create a 4/4 white and blue Elemental " +
                "creature token.\n• Put a +1/+1 counter on each creature you control.\n• Scry 2, then draw a card.", "3", "4"),
            Card("Ice Magic", "{1}{U}", "Instant",
                "Tiered (Choose one additional cost.)\n• Blizzard — {0} — Return target creature to its owner's hand.\n• Blizzara — {2} — Target creature's owner " +
                "puts it on their choice of the top or bottom of their library.\n• Blizzaga — {5}{U} — Target creature's owner shuffles it into their library."),
            Card("Ice Out", "{1}{U}{U}", "Instant",
                "Bargain (You may sacrifice an artifact, enchantment, or token as you cast this spell.)\nThis spell costs {1} less to cast if it's " +
                "bargained.\nCounter target spell."),
            Card("Icebreaker Kraken", "{10}{U}{U}", "Snow Creature — Kraken",
                "Affinity for snow lands (This spell costs {1} less to cast for each snow land you control.)\nWhen this creature enters, artifacts and creatures " +
                "target opponent controls don't untap during that player's next untap step.\nReturn three snow lands you control to their owner's hand: Return " +
                "this creature to its owner's hand.", "8", "8"),
            Card("Icetill Explorer", "{2}{G}{G}", "Creature — Insect Scout",
                "You may play an additional land on each of your turns.\nYou may play lands from your graveyard.\nLandfall — Whenever a land you control enters, " +
                "mill a card.", "2", "4"),
            Card("Ichor Wellspring", "{2}", "Artifact",
                "When this artifact enters or is put into a graveyard from the battlefield, draw a card."),
            Card("Idol of Oblivion", "{2}", "Artifact",
                "{T}: Draw a card. Activate only if you created a token this turn.\n{8}, {T}, Sacrifice this artifact: Create a 10/10 colorless Eldrazi creature " +
                "token."),
            Card("Ignoble Hierarch", "{G}", "Creature — Goblin Shaman",
                "Exalted (Whenever a creature you control attacks alone, that creature gets +1/+1 until end of turn.)\n{T}: Add {B}, {R}, or {G}.", "0", "1"),
            Card("Ilharg, the Raze-Boar", "{3}{R}{R}", "Legendary Creature — Boar God",
                "Trample\nWhenever Ilharg attacks, you may put a creature card from your hand onto the battlefield tapped and attacking. Return that creature to " +
                "your hand at the beginning of the next end step.\nWhen Ilharg dies or is put into exile from the battlefield, you may put it into its owner's " +
                "library third from the top.", "6", "6"),
            Card("Ill-Timed Explosion", "{2}{U}{R}", "Sorcery",
                "Draw two cards. Then you may discard two cards. When you do, Ill-Timed Explosion deals X damage to each creature, where X is the greatest " +
                "mana value among cards discarded this way."),
            Card("Illuna, Apex of Wishes", "{2}{G}{U}{R}", "Legendary Creature — Beast Elemental Dinosaur",
                "Mutate {3}{R/G}{U}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nFlying, trample\nWhenever this creature mutates, exile cards from the top of your library " +
                "until you exile a nonland permanent card. Put that card onto the battlefield or into your hand.", "6", "6"),
            Card("Illusion of Choice", "{U}", "Instant",
                "You choose how each player votes this turn.\nDraw a card."),
            Card("Illusionist's Bracers", "{2}", "Artifact — Equipment",
                "Whenever an ability of equipped creature is activated, if it isn't a mana ability, copy that ability. You may choose new targets for the " +
                "copy.\nEquip {3}"),
            Card("Immerwolf", "{1}{R}{G}", "Creature — Wolf",
                "Intimidate (This creature can't be blocked except by artifact creatures and/or creatures that share a color with it.)\nEach other " +
                "creature you control that's a Wolf or a Werewolf gets +1/+1.\nNon-Human Werewolves you control can't transform.", "2", "2"),
            Card("Imoen, Mystic Trickster", "{2}{U}", "Legendary Creature — Human Rogue Wizard",
                "Ward {2} (Whenever this creature becomes the target of a spell or ability an opponent controls, counter it unless that player pays {2}.)\nAt the " +
                "beginning of your end step, if you have the initiative, draw a card. Draw another card if you've completed a dungeon.\nChoose a Background (You " +
                "can have a Background as a second commander.)", "2", "3"),
            Card("Imp's Mischief", "{1}{B}", "Instant",
                "Change the target of target spell with a single target. You lose life equal to that spell's mana value."),
            Card("Impending Flux", "{2}{R}", "Sorcery",
                "Paradox — Impending Flux deals X damage to each opponent and each creature they control, where X is 1 plus the number of spells you've cast from " +
                "anywhere other than your hand this turn.\nForetell {1}{R}{R} (During your turn, you may pay {2} and exile this card from your hand face down. " +
                "Cast it on a later turn for its foretell cost.)"),
            Card("Imposter Mech", "{1}{U}", "Artifact — Vehicle",
                "You may have this Vehicle enter as a copy of a creature an opponent controls, except it's a Vehicle artifact with crew 3 and it loses all other " +
                "card types.\nCrew 3", "3", "1"),
            Card("Imprisoned in the Moon", "{2}{U}", "Enchantment — Aura",
                "Enchant creature, land, or planeswalker\nEnchanted permanent is a colorless land with \"{T}: Add {C}\" and loses all other card types and " +
                "abilities."),
            Card("Improvisation Capstone", "{5}{R}{R}", "Sorcery — Lesson",
                "Exile cards from the top of your library until you exile cards with total mana value 4 or greater. You may cast any number of spells from among " +
                "them without paying their mana costs.\nParadigm (Then exile this spell. After you first resolve a spell with this name, you may cast a copy of it " +
                "from exile without paying its mana cost at the beginning of each of your first main phases.)"),
            Card("Impulsive Pilferer", "{R}", "Creature — Goblin Pirate",
                "When this creature dies, create a Treasure token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")\nEncore " +
                "{3}{R} ({3}{R}, Exile this card from your graveyard: For each opponent, create a token copy that attacks that opponent this turn if able. They " +
                "gain haste. Sacrifice them at the beginning of the next end step. Activate only as a sorcery.)", "1", "1"),
            Card("Impulsivity", "{6}{R}", "Creature — Elemental Incarnation",
                "When this creature enters, you may cast target instant or sorcery card from a graveyard without paying its mana cost. If that spell would be put " +
                "into a graveyard, exile it instead.\nEncore {7}{R}{R} ({7}{R}{R}, Exile this card from your graveyard: For each opponent, create a token copy " +
                "that attacks that opponent this turn if able. They gain haste. Sacrifice them at the beginning of the next end step. Activate only as a sorcery.)", "7", "5"),
            Card("Imskir Iron-Eater", "{6}{B}{R}", "Legendary Creature — Demon",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nWhen Imskir enters, you draw X cards and you lose X " +
                "life, where X is half the number of artifacts you control, rounded down.\n{3}{R}, Sacrifice an artifact: Imskir deals damage equal to the " +
                "sacrificed artifact's mana value to any target.", "5", "5"),
            Card("In Search of Greatness", "{G}{G}", "Enchantment",
                "At the beginning of your upkeep, you may cast a permanent spell from your hand with mana value equal to 1 plus the greatest mana value among " +
                "other permanents you control without paying its mana cost. If you don't, scry 1."),
            Card("In the Trenches", "{1}{W}{W}", "Enchantment",
                "Creatures you control get +1/+1.\n{5}{W}: Exile target nonland permanent you don't control until this enchantment leaves the battlefield. " +
                "Activate only as a sorcery and only once."),
            Card("Incarnation Technique", "{4}{B}", "Sorcery",
                "Demonstrate (When you cast this spell, you may copy it. If you do, choose an opponent to also copy it.)\nMill five cards, then return a creature " +
                "card from your graveyard to the battlefield."),
            Card("Increasing Ambition", "{4}{B}", "Sorcery",
                "Search your library for a card and put that card into your hand. If this spell was cast from a graveyard, instead search your library for " +
                "two cards and put those cards into your hand. Then shuffle.\nFlashback {7}{B} (You may cast this card from your graveyard for its " +
                "flashback cost. Then exile it.)"),
            Card("Increasing Confusion", "{X}{U}", "Sorcery",
                "Target player mills X cards. If this spell was cast from a graveyard, that player mills twice that many cards instead.\nFlashback {X}{U} " +
                "(You may cast this card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Increasing Vengeance", "{R}{R}", "Instant",
                "Copy target instant or sorcery spell you control. If this spell was cast from a graveyard, copy that spell twice instead. You may choose new " +
                "targets for the copies.\nFlashback {3}{R}{R} (You may cast this card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Incubation Druid", "{1}{G}", "Creature — Elf Druid",
                "{T}: Add one mana of any type that a land you control could produce. If this creature has a +1/+1 counter on it, add three mana of that type " +
                "instead.\n{3}{G}{G}: Adapt 3. (If this creature has no +1/+1 counters on it, put three +1/+1 counters on it.)", "0", "2"),
            Card("Indebted Spirit", "{W}", "Enchantment Creature — Spirit",
                "Bestow {2}{W} (If you cast this card for its bestow cost, it's an Aura spell with enchant creature. It becomes a creature again if it's not " +
                "attached.)\nAfterlife 1 (When this permanent is put into a graveyard from the battlefield, create a 1/1 white and black Spirit creature token " +
                "with flying.)\nEnchanted creature gets +1/+1 and has afterlife 1.", "1", "1"),
            Card("Indomitable Might", "{3}{G}", "Enchantment — Aura",
                "Flash\nEnchant creature\nEnchanted creature gets +3/+3.\nEnchanted creature's controller may have it assign its combat damage as though it " +
                "weren't blocked."),
            Card("Indoraptor, the Perfect Hybrid", "{1}{B/G}{R}", "Legendary Creature — Dinosaur Mutant",
                "Bloodthirst X (This creature enters with X +1/+1 counters on it, where X is the damage dealt to your opponents this " +
                "turn.)\nMenace\nEnrage — Whenever Indoraptor is dealt damage, choose an opponent at random. Indoraptor deals damage equal to its power to " +
                "that player unless they sacrifice a nontoken creature of their choice.", "3", "1"),
            Card("Industrial Advancement", "{3}{R}", "Enchantment",
                "At the beginning of your end step, you may sacrifice a creature. If you do, look at the top X cards of your library, where X is that creature's " +
                "mana value. You may put a creature card from among them onto the battlefield. Put the rest on the bottom of your library in a random order."),
            Card("Inevitable Betrayal", "", "Sorcery",
                "Suspend 3—{1}{U}{U} (Rather than cast this card from your hand, pay {1}{U}{U} and exile it with three time counters on it. At the beginning of " +
                "your upkeep, remove a time counter. When the last is removed, you may cast it without paying its mana cost.)\nSearch target opponent's library " +
                "for a creature card and put that card onto the battlefield under your control. Then that player shuffles."),
            Card("Infantry Shield", "{2}{R}", "Artifact — Equipment",
                "Equipped creature has menace and mobilize X, where X is its power. (Whenever it attacks, create X tapped and attacking 1/1 red Warrior creature " +
                "tokens. Sacrifice them at the beginning of the next end step.)\nEquip {2}"),
            Card("Inferno Titan", "{4}{R}{R}", "Creature — Giant",
                "{R}: This creature gets +1/+0 until end of turn.\nWhenever this creature enters or attacks, it deals 3 damage divided as you choose among one, " +
                "two, or three targets.", "6", "6"),
            Card("Infesting Radroach", "{2}{B}", "Creature — Insect Mutant",
                "Flying\nThis creature can't block.\nWhenever this creature deals combat damage to a player, they get that many rad counters.\nWhenever an " +
                "opponent mills a nonland card, if this creature is in your graveyard, you may return it to your hand.", "2", "2"),
            Card("Inga and Esika", "{2}{G}{U}", "Legendary Creature — Human God",
                "Creatures you control have vigilance and \"{T}: Add one mana of any color. Spend this mana only to cast a creature spell.\"\nWhenever you cast a " +
                "creature spell, if three or more mana from creatures was spent to cast it, draw a card.", "4", "4"),
            Card("Ingenious Infiltrator", "{2}{U}{B}", "Creature — Vedalken Ninja",
                "Ninjutsu {U}{B} ({U}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever a Ninja you control deals combat damage to a player, draw a card.", "2", "3"),
            Card("Ingris Stingerquill", "{B}{R}{R}", "Legendary Creature — Elder Sphinx",
                "Flying\nWhenever a creature you control attacks, that creature deals 1 damage to each opponent.\n{4}: Create a 2/2 colorless Wizard Soldier " +
                "creature token named Cadet. Then creatures you control gain haste until end of turn.", "1", "4"),
            Card("Ink-Eyes, Servant of Oni", "{4}{B}{B}", "Legendary Creature — Rat Ninja",
                "Ninjutsu {3}{B}{B} ({3}{B}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever Ink-Eyes deals combat damage to a player, you may put target creature card from that player's graveyard onto the " +
                "battlefield under your control.\n{1}{B}: Regenerate Ink-Eyes.", "5", "4"),
            Card("Inkshield", "{3}{W}{B}", "Instant",
                "Prevent all combat damage that would be dealt to you this turn. For each 1 damage prevented this way, create a 2/1 white and black Inkling " +
                "creature token with flying."),
            Card("Inquisition of Kozilek", "{B}", "Sorcery",
                "Target player reveals their hand. You choose a nonland card from it with mana value 3 or less. That player discards that card."),
            Card("Inquisitive Glimmer", "{W}{U}", "Enchantment Creature — Fox Glimmer",
                "Enchantment spells you cast cost {1} less to cast.\nUnlock costs you pay cost {1} less.", "2", "3"),
            Card("Inquisitorial Rosette", "{2}", "Artifact — Equipment",
                "Inquisition Agents — Whenever equipped creature attacks, create a 2/2 white Astartes Warrior creature token with vigilance that's attacking. Then " +
                "attacking creatures gain menace until end of turn.\nEquip {3} ({3}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Insatiable Avarice", "{B}", "Sorcery",
                "Spree (Choose one or more additional costs.)\n+ {2} — Search your library for a card, then shuffle and put that card on top.\n+ {B}{B} — Target " +
                "player draws three cards and loses 3 life."),
            Card("Insatiable Hemophage", "{3}{B}", "Creature — Nightmare",
                "Mutate {2}{B} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nDeathtouch\nWhenever this creature mutates, each opponent loses X life and you gain X life, where X is " +
                "the number of times this creature has mutated.", "3", "3"),
            Card("Inside Information", "{X}{B}{B}", "Sorcery",
                "Exile the top X cards of target opponent's library. You may play those cards this turn. If you cast a spell this way, pay life equal to its mana " +
                "value rather than pay its mana cost."),
            Card("Inside Out", "{1}{U/R}", "Instant",
                "Switch target creature's power and toughness until end of turn.\nDraw a card."),
            Card("Inspiring Call", "{2}{G}", "Instant",
                "Draw a card for each creature you control with a +1/+1 counter on it. Those creatures gain indestructible until end of turn. (Damage and effects " +
                "that say \"destroy\" don't destroy them.)"),
            Card("Inspiring Statuary", "{3}", "Artifact",
                "Nonartifact spells you cast have improvise. (Your artifacts can help cast those spells. Each artifact you tap after you're done activating mana " +
                "abilities pays for {1}.)"),
            Card("Inspirit, Flagship Vessel", "{U}{R}{W}", "Legendary Artifact — Spacecraft",
                "Station (Tap another creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a sorcery. It's an artifact " +
                "creature at 8+.)\n1+ | At the beginning of combat on your turn, put your choice of a +1/+1 counter or two charge counters on up to one other " +
                "target artifact.\n8+ | Flying\nOther artifacts you control have hexproof and indestructible.", "5", "5"),
            Card("Instill Energy", "{G}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature can attack as though it had haste.\n{0}: Untap enchanted creature. Activate only during your turn and only " +
                "once each turn."),
            Card("Intellectual Offering", "{4}{U}", "Instant",
                "Choose an opponent. You and that player each draw three cards.\nChoose an opponent. Untap all nonland permanents you control and all nonland " +
                "permanents that player controls."),
            Card("Interface Ace", "{1}{W}", "Artifact Creature — Robot Pilot",
                "This creature saddles Mounts and crews Vehicles using its toughness rather than its power.\nWhenever this creature becomes tapped during " +
                "your turn, untap it. This ability triggers only once each turn.", "0", "4"),
            Card("Interplanar Beacon", "", "Land",
                "Whenever you cast a planeswalker spell, you gain 1 life.\n{T}: Add {C}.\n{1}, {T}: Add two mana of different colors. Spend this mana only to cast " +
                "planeswalker spells."),
            Card("Inti, Seneschal of the Sun", "{1}{R}", "Legendary Creature — Human Knight",
                "Whenever you attack, you may discard a card. When you do, put a +1/+1 counter on target attacking creature. It gains trample until end of " +
                "turn.\nWhenever you discard one or more cards, exile the top card of your library. You may play that card until your next end step.", "2", "2"),
            Card("Into the Flood Maw", "{U}", "Instant",
                "Gift a tapped Fish (You may promise an opponent a gift as you cast this spell. If you do, they create a tapped 1/1 blue Fish creature token " +
                "before its other effects.)\nReturn target creature an opponent controls to its owner's hand. If the gift was promised, instead return target " +
                "nonland permanent an opponent controls to its owner's hand."),
            Card("Into the Story", "{5}{U}{U}", "Instant",
                "This spell costs {3} less to cast if an opponent has seven or more cards in their graveyard.\nDraw four cards."),
            Card("Invert Polarity", "{U}{U}{R}", "Instant",
                "Choose target spell, then flip a coin. If you win the flip, gain control of that spell and you may choose new targets for it. If you lose the " +
                "flip, counter that spell."),
            Card("Invigorated Rampage", "{1}{R}", "Instant",
                "Choose one —\n• Target creature gets +4/+0 and gains trample until end of turn.\n• Two target creatures each get +2/+0 and gain trample until end " +
                "of turn."),
            Card("Invoke Despair", "{1}{B}{B}{B}{B}", "Sorcery",
                "Target opponent sacrifices a creature of their choice. If they can't, they lose 2 life and you draw a card. Then repeat this process for " +
                "an enchantment and a planeswalker."),
            Card("Irencrag Feat", "{1}{R}{R}{R}", "Sorcery",
                "Add seven {R}. You can cast only one more spell this turn."),
            Card("Irma, Part-Time Mutant", "{2}{U}", "Legendary Creature — Human Mutant Shapeshifter",
                "At the beginning of combat on your turn, Irma becomes a copy of up to one other target creature you control, except her name is Irma, Part-Time " +
                "Mutant and she has this ability. Then put a +1/+1 counter on her.", "1", "1"),
            Card("Iron Apprentice", "{1}", "Artifact Creature — Construct",
                "This creature enters with a +1/+1 counter on it.\nWhen this creature dies, if it had counters on it, put those counters on target creature you " +
                "control.", "0", "0"),
            Card("Iron Hills Blacksmith", "{1}{W}", "Creature — Dwarf Artificer",
                "Double strike\nWhen this creature enters, create a colorless Equipment artifact token named Axe with \"Equipped creature gets +1/+0\" and equip " +
                "{2}.", "1", "1"),
            Card("Iron Maiden", "{3}", "Artifact",
                "At the beginning of each opponent's upkeep, this artifact deals X damage to that player, where X is the number of cards in their hand minus 4."),
            Card("Iron Mastiff", "{4}", "Artifact Creature — Dog",
                "Whenever this creature attacks, roll a d20 for each player being attacked and ignore all but the highest roll.\n1—9 | This creature deals " +
                "damage equal to its power to you.\n10—19 | This creature deals damage equal to its power to defending player.\n20 | This creature deals " +
                "damage equal to its power to each opponent.", "4", "4"),
            Card("Iron Monger, Sadistic Tycoon", "{2}{B}", "Legendary Artifact Creature — Human Villain",
                "Flying\nWhenever a creature you control connives, put a +1/+1 counter on each Villain you control.", "2", "2"),
            Card("Iron Spider, Stark Upgrade", "{3}", "Legendary Artifact Creature — Spider Hero",
                "Vigilance\n{T}: Put a +1/+1 counter on each artifact creature and/or Vehicle you control.\n{2}, Remove two +1/+1 counters from among artifacts " +
                "you control: Draw a card.", "2", "3"),
            Card("Ironscale Hydra", "{3}{G}{G}", "Creature — Hydra",
                "If a creature would deal combat damage to this creature, prevent that damage and put a +1/+1 counter on this creature.", "5", "5"),
            Card("Ironsoul Enforcer", "{4}{W}", "Artifact Creature — Human Samurai",
                "Whenever this creature or a commander you control attacks alone, return target artifact card from your graveyard to the battlefield.", "4", "4"),
            Card("Isildur's Fateful Strike", "{2}{B}{B}", "Legendary Instant",
                "(You may cast a legendary instant only if you control a legendary creature or planeswalker.)\nDestroy target creature. If its controller " +
                "has more than four cards in hand, they exile cards from their hand equal to the difference."),
            Card("Isochron Scepter", "{2}", "Artifact",
                "Imprint — When this artifact enters, you may exile an instant card with mana value 2 or less from your hand.\n{2}, {T}: You may copy the exiled " +
                "card. If you do, you may cast the copy without paying its mana cost."),
            Card("Isolated Watchtower", "", "Land",
                "{T}: Add {C}.\n{2}, {T}: Scry 1, then you may reveal the top card of your library. If a basic land card is revealed this way, put it onto " +
                "the battlefield tapped. Activate only if an opponent controls at least two more lands than you."),
            Card("Ivory Tower", "{1}", "Artifact",
                "At the beginning of your upkeep, you gain X life, where X is the number of cards in your hand minus 4."),
            Card("Ixhel, Scion of Atraxa", "{1}{W}{B}{G}", "Legendary Creature — Phyrexian Angel",
                "Flying, vigilance, toxic 2\nCorrupted — At the beginning of your end step, each opponent who has three or more poison counters exiles the top " +
                "card of their library face down. You may look at and play those cards for as long as they remain exiled, and you may spend mana as though it were " +
                "mana of any color to cast those spells.", "2", "5"),
            Card("Iymrith, Desert Doom", "{3}{U}{U}", "Legendary Creature — Dragon",
                "Flying\nIymrith has ward {4} as long as it's untapped.\nWhenever Iymrith deals combat damage to a player, draw a card. Then if you have fewer " +
                "than three cards in hand, draw cards equal to the difference.", "5", "5"),
            Card("J. Jonah Jameson", "{2}{R}", "Legendary Creature — Human Citizen",
                "When J. Jonah Jameson enters, suspect up to one target creature. (A suspected creature has menace and can't block.)\nWhenever a creature you " +
                "control with menace attacks, create a Treasure token.", "2", "2"),
            Card("Jace's Phantasm", "{U}", "Creature — Illusion",
                "Flying\nThis creature gets +4/+4 as long as an opponent has ten or more cards in their graveyard.", "1", "1"),
            Card("Jace, the Mind Sculptor", "{2}{U}{U}", "Legendary Planeswalker — Jace",
                "+2: Look at the top card of target player's library. You may put that card on the bottom of that player's library.\n0: Draw three cards, then put " +
                "two cards from your hand on top of your library in any order.\n−1: Return target creature to its owner's hand.\n−12: Exile all cards from target " +
                "player's library, then that player shuffles their hand into their library.", loyalty: 3),
            Card("Jackdaw Savior", "{2}{W}", "Creature — Bird Cleric",
                "Flying\nWhenever this creature or another creature you control with flying dies, return another target creature card with lesser mana value from " +
                "your graveyard to the battlefield.", "3", "1"),
            Card("Jacked Rabbit", "{X}{1}{W}", "Creature — Rabbit Warrior",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nWhenever this creature attacks, " +
                "create a number of 1/1 white Rabbit creature tokens equal to this creature's power.", "1", "2"),
            Card("Jadar, Ghoulcaller of Nephalia", "{1}{B}", "Legendary Creature — Human Wizard",
                "At the beginning of your end step, if you control no creatures with decayed, create a 2/2 black Zombie creature token with decayed. (It can't " +
                "block. When it attacks, sacrifice it at end of combat.)", "1", "1"),
            Card("Jadelight Spelunker", "{X}{G}", "Creature — Merfolk Scout",
                "When this creature enters, it explores X times. (To have it explore, reveal the top card of your library. Put that card into your hand if " +
                "it's a land. Otherwise, put a +1/+1 counter on that creature, then put the card back or put it into your graveyard.)", "1", "1"),
            Card("Jarad's Orders", "{2}{B}{G}", "Sorcery",
                "Search your library for up to two creature cards and reveal them. Put one into your hand and the other into your graveyard. Then shuffle."),
            Card("Jason Bright, Glowing Prophet", "{2}{U}", "Legendary Creature — Zombie Mutant Advisor",
                "Whenever a Zombie or Mutant you control dies, if its power was different from its base power, draw a card.\nCome Fly With Me — {2}, " +
                "Sacrifice a creature: Put a +1/+1 counter on target creature you control. It gains flying until end of turn.", "2", "3"),
            Card("Jaws of Defeat", "{3}{B}", "Enchantment",
                "Whenever a creature you control enters, target opponent loses life equal to the difference between that creature's power and its toughness."),
            Card("Jaxis, the Troublemaker", "{3}{R}", "Legendary Creature — Human Warrior",
                "{R}, {T}, Discard a card: Create a token that's a copy of another target creature you control. It gains haste and \"When this token dies, draw a " +
                "card.\" Sacrifice it at the beginning of the next end step. Activate only as a sorcery.\nBlitz {1}{R} (If you cast this spell for its blitz cost, " +
                "it gains haste and \"When this creature dies, draw a card.\" Sacrifice it at the beginning of the next end step.)", "2", "3"),
            Card("Jaya Ballard", "{2}{R}{R}{R}", "Legendary Planeswalker — Jaya",
                "+1: Add {R}{R}{R}. Spend this mana only to cast instant or sorcery spells.\n+1: Discard up to three cards, then draw that many cards.\n−8: You " +
                "get an emblem with \"You may cast instant and sorcery spells from your graveyard. If a spell cast this way would be put into your graveyard, " +
                "exile it instead.\"", loyalty: 5),
            Card("Jenova, Ancient Calamity", "{2}{B}{G}", "Legendary Creature — Alien",
                "At the beginning of combat on your turn, put a number of +1/+1 counters equal to Jenova's power on up to one other target creature. That creature " +
                "becomes a Mutant in addition to its other types.\nWhenever a Mutant you control dies during your turn, you draw cards equal to its power.", "1", "5"),
            Card("Jenson Carthalion, Druid Exile", "{G}{W}", "Legendary Creature — Human Druid",
                "Whenever you cast a multicolored spell, scry 1. If that spell was all colors, create a 4/4 white Angel creature token with flying and " +
                "vigilance.\n{5}, {T}: Add {W}{U}{B}{R}{G}.", "2", "2"),
            Card("Jeska's Will", "{2}{R}", "Sorcery",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Add {R} for each card in target opponent's hand.\n• " +
                "Exile the top three cards of your library. You may play them this turn."),
            Card("Jetmir, Nexus of Revels", "{1}{R}{G}{W}", "Legendary Creature — Cat Demon",
                "Creatures you control get +1/+0 and have vigilance as long as you control three or more creatures.\nCreatures you control also get +1/+0 and have " +
                "trample as long as you control six or more creatures.\nCreatures you control also get +1/+0 and have double strike as long as you control nine or " +
                "more creatures.", "5", "4"),
            Card("Jhoira of the Ghitu", "{1}{U}{R}", "Legendary Creature — Human Wizard",
                "{2}, Exile a nonland card from your hand: Put four time counters on the exiled card. If it doesn't have suspend, it gains suspend. (At the " +
                "beginning of your upkeep, remove a time counter. When the last is removed, you may cast it without paying its mana cost. If it's a creature, " +
                "it has haste.)", "2", "2"),
            Card("Jhoira, Weatherlight Corsair", "{4}{B}{B}", "Legendary Creature — Human Pirate",
                "Whenever Jhoira enters or attacks, target opponent reveals cards from the top of their library until they reveal a historic permanent card. You " +
                "put that card onto the battlefield under your control and lose life equal to that permanent's mana value. That player puts the rest of the " +
                "revealed cards on the bottom of their library in a random order. (Artifacts, legendaries, and Sagas are historic.)", "4", "5"),
            Card("Jhoira's Timebug", "{2}", "Artifact Creature — Insect",
                "{T}: Choose target permanent you control or suspended card you own. If that permanent or card has a time counter on it, you may remove a time " +
                "counter from it or put another time counter on it.", "1", "2"),
            Card("Jin Sakai, Ghost of Tsushima", "{1}{W}{U}{B}", "Legendary Creature — Human Samurai",
                "Whenever Jin Sakai deals combat damage to a player, draw a card.\nWhenever a creature you control attacks a player, if no other creatures are " +
                "attacking that player, choose one —\n• Standoff — It gains double strike until end of turn.\n• Ghost — It can't be blocked this turn.", "2", "4"),
            Card("Jodah, Archmage Eternal", "{1}{U}{R}{W}", "Legendary Creature — Human Wizard",
                "Flying\nYou may pay {W}{U}{B}{R}{G} rather than pay the mana cost for spells you cast.", "4", "3"),
            Card("Jodah, the Unifier", "{W}{U}{B}{R}{G}", "Legendary Creature — Human Wizard",
                "Legendary creatures you control get +X/+X, where X is the number of legendary creatures you control.\nWhenever you cast a legendary spell from " +
                "your hand, exile cards from the top of your library until you exile a legendary nonland card with lesser mana value. You may cast that card " +
                "without paying its mana cost. Put the rest on the bottom of your library in a random order.", "5", "5"),
            Card("Joraga Invocation", "{4}{G}{G}", "Sorcery",
                "Each creature you control gets +3/+3 until end of turn and must be blocked this turn if able."),
            Card("Joraga Treespeaker", "{G}", "Creature — Elf Druid",
                "Level up {1}{G} ({1}{G}: Put a level counter on this. Level up only as a sorcery.)\nLEVEL 1-4\n1/2\n{T}: Add {G}{G}.\nLEVEL 5+\n1/4\nElves you " +
                "control have \"{T}: Add {G}{G}.\"", "1", "1"),
            Card("Joraga Warcaller", "{G}", "Creature — Elf Warrior",
                "Multikicker {1}{G} (You may pay an additional {1}{G} any number of times as you cast this spell.)\nThis creature enters with a +1/+1 counter on " +
                "it for each time it was kicked.\nOther Elf creatures you control get +1/+1 for each +1/+1 counter on this creature.", "1", "1"),
            Card("Journey of Discovery", "{2}{G}", "Sorcery",
                "Choose one —\n• Search your library for up to two basic land cards, reveal them, put them into your hand, then shuffle.\n• You may play up to two " +
                "additional lands this turn.\nEntwine {2}{G} (Choose both if you pay the entwine cost.)"),
            Card("Jubilant Skybonder", "{1}{W/U}{W/U}", "Creature — Human Wizard",
                "Flying\nCreatures you control with flying have \"Spells your opponents cast that target this creature cost {2} more to cast.\"", "2", "2"),
            Card("Juggernaut", "{4}", "Artifact Creature — Juggernaut",
                "This creature attacks each combat if able.\nThis creature can't be blocked by Walls.", "5", "3"),
            Card("Jumbo Cactuar", "{5}{G}{G}", "Creature — Plant",
                "10,000 Needles — Whenever this creature attacks, it gets +9999/+0 until end of turn.", "1", "7"),
            Card("Juniper Order Ranger", "{3}{G}{W}", "Creature — Human Knight Ranger",
                "Whenever another creature you control enters, put a +1/+1 counter on that creature and a +1/+1 counter on this creature.", "2", "4"),
            Card("Junk Jet", "{1}{R}", "Artifact — Equipment",
                "When this Equipment enters, create a Junk token. (It's an artifact with \"{T}, Sacrifice this token: Exile the top card of your library. You may " +
                "play that card this turn. Activate only as a sorcery.\")\n{3}, Sacrifice another artifact: Double equipped creature's power until end of " +
                "turn.\nEquip {1}"),
            Card("Junk Winder", "{5}{U}{U}", "Creature — Serpent",
                "Affinity for tokens (This spell costs {1} less to cast for each token you control.)\nWhenever a token you control enters, tap target nonland " +
                "permanent an opponent controls. It doesn't untap during its controller's next untap step.", "5", "6"),
            Card("Junktown", "", "Land",
                "{T}: Add {C}.\n{4}{R}, {T}, Sacrifice this land: Create three Junk tokens. (They're artifacts with \"{T}, Sacrifice this token: Exile the top " +
                "card of your library. You may play that card this turn. Activate only as a sorcery.\")"),
            Card("K'rrik, Son of Yawgmoth", "{4}{B/P}{B/P}{B/P}", "Legendary Creature — Phyrexian Horror Minion",
                "({B/P} can be paid with either {B} or 2 life.)\nLifelink\nFor each {B} in a cost, you may pay 2 life rather than pay that mana.\nWhenever you " +
                "cast a black spell, put a +1/+1 counter on K'rrik.", "2", "2"),
            Card("Kaalia of the Vast", "{1}{R}{W}{B}", "Legendary Creature — Human Cleric",
                "Flying\nWhenever Kaalia attacks an opponent, you may put an Angel, Demon, or Dragon creature card from your hand onto the battlefield tapped and " +
                "attacking that opponent.", "2", "2"),
            Card("Kaalia, Zenith Seeker", "{R}{W}{B}", "Legendary Creature — Human Cleric",
                "Flying, vigilance\nWhen Kaalia enters, look at the top six cards of your library. You may reveal an Angel card, a Demon card, and/or a Dragon " +
                "card from among them and put them into your hand. Put the rest on the bottom of your library in a random order.", "3", "3"),
            Card("Kaheera, the Orphanguard", "{1}{G/W}{G/W}", "Legendary Creature — Cat Beast",
                "Companion — Each creature card in your starting deck is a Cat, Elemental, Nightmare, Dinosaur, or Beast card. (If this card is your chosen " +
                "companion, you may put it into your hand from outside the game for {3} as a sorcery.)\nVigilance\nEach other creature you control that's a Cat, " +
                "Elemental, Nightmare, Dinosaur, or Beast gets +1/+1 and has vigilance.", "3", "2"),
            Card("Kairi, the Swirling Sky", "{4}{U}{U}", "Legendary Creature — Dragon Spirit",
                "Flying, ward {3}\nWhen Kairi dies, choose one —\n• Return any number of target nonland permanents with total mana value 6 or less to their " +
                "owners' hands.\n• Mill six cards, then return up to two instant and/or sorcery cards from your graveyard to your hand.", "6", "6"),
            Card("Kalain, Reclusive Painter", "{B}{R}", "Legendary Creature — Human Elf Bard",
                "When Kalain enters, create a Treasure token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")\nOther creatures " +
                "you control enter with an additional +1/+1 counter on them for each mana from a Treasure spent to cast them.", "1", "2"),
            Card("Kalamax, the Stormsire", "{1}{G}{U}{R}", "Legendary Creature — Elemental Dinosaur",
                "Whenever you cast your first instant spell each turn, if Kalamax is tapped, copy that spell. You may choose new targets for the copy.\nWhenever " +
                "you copy an instant spell, put a +1/+1 counter on Kalamax.", "4", "4"),
            Card("Kamahl's Will", "{3}{G}", "Instant",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Until end of turn, any number of target lands you " +
                "control become 1/1 Elemental creatures with vigilance, indestructible, and haste. They're still lands.\n• Choose target creature you don't " +
                "control. Each creature you control deals damage equal to its power to that creature."),
            Card("Kambal, Profiteering Mayor", "{1}{W}{B}", "Legendary Creature — Human Advisor",
                "Whenever one or more tokens your opponents control enter, for each of them, create a tapped token that's a copy of it. This ability triggers only " +
                "once each turn.\nWhenever one or more tokens you control enter, each opponent loses 1 life and you gain 1 life.", "2", "4"),
            Card("Kamber, the Plunderer", "{3}{B}", "Legendary Creature — Vampire Rogue",
                "Partner with Laurine, the Diversion (When this creature enters, target player may put Laurine into their hand from their library, then " +
                "shuffle.)\nLifelink\nWhenever a creature an opponent controls dies, you gain 1 life and create a Blood token. (It's an artifact with \"{1}, {T}, " +
                "Discard a card, Sacrifice this token: Draw a card.\")", "3", "4"),
            Card("Kami of Transience", "{1}{G}", "Creature — Spirit",
                "Trample\nWhenever you cast an enchantment spell, put a +1/+1 counter on this creature.\nAt the beginning of each end step, if an enchantment was " +
                "put into your graveyard from the battlefield this turn, you may return this card from your graveyard to your hand.", "2", "2"),
            Card("Kami of Whispered Hopes", "{2}{G}", "Creature — Spirit",
                "If one or more +1/+1 counters would be put on a permanent you control, that many plus one +1/+1 counters are put on that permanent instead.\n{T}: " +
                "Add X mana of any one color, where X is this creature's power.", "1", "1"),
            Card("Kang, Temporal Tyrant", "{2}{U}{B}", "Legendary Creature — Human Villain",
                "Whenever Kang attacks, he connives. (Draw a card, then discard a card. If you discarded a nonland card, put a +1/+1 counter on this " +
                "creature.)\nWhenever you draw your second card each turn, each opponent loses 1 life and you gain 1 life.", "3", "4"),
            Card("Kappa Cannoneer", "{5}{U}", "Artifact Creature — Turtle Warrior",
                "Improvise (Your artifacts can help cast this spell. Each artifact you tap after you're done activating mana abilities pays for {1}.)\nWard " +
                "{4}\nWhenever this creature or another artifact you control enters, put a +1/+1 counter on this creature. It can't be blocked this turn.", "4", "4"),
            Card("Karametra's Blessing", "{W}", "Instant",
                "Target creature gets +2/+2 until end of turn. If it's an enchanted creature or enchantment creature, it also gains hexproof and indestructible " +
                "until end of turn. (It can't be the target of spells or abilities your opponents control. Damage and effects that say \"destroy\" don't destroy " +
                "it.)"),
            Card("Karazikar, the Eye Tyrant", "{3}{B}{R}", "Legendary Creature — Beholder",
                "Whenever you attack a player, tap target creature that player controls and goad it. (Until your next turn, that creature attacks each combat if " +
                "able and attacks a player other than you if able.)\nWhenever an opponent attacks another one of your opponents, you and the attacking player each " +
                "draw a card and lose 1 life.", "5", "5"),
            Card("Kardur, Doomscourge", "{2}{B}{R}", "Legendary Creature — Demon Berserker",
                "When Kardur enters, until your next turn, creatures your opponents control attack each combat if able and attack a player other than you if " +
                "able.\nWhenever an attacking creature dies, each opponent loses 1 life and you gain 1 life.", "4", "3"),
            Card("Karmic Guide", "{3}{W}{W}", "Creature — Angel Spirit",
                "Flying, protection from black\nEcho {3}{W}{W} (At the beginning of your upkeep, if this came under your control since the beginning of your last " +
                "upkeep, sacrifice it unless you pay its echo cost.)\nWhen this creature enters, return target creature card from your graveyard to the battlefield.", "2", "2"),
            Card("Karn, Legacy Reforged", "{5}", "Legendary Artifact Creature — Golem",
                "Karn's power and toughness are each equal to the greatest mana value among artifacts you control.\nAt the beginning of your upkeep, add {C} for " +
                "each artifact you control. This mana can't be spent to cast nonartifact spells. Until end of turn, you don't lose this mana as steps and phases " +
                "end.", "*", "*"),
            Card("Kasmina, Enigmatic Mentor", "{3}{U}", "Legendary Planeswalker — Kasmina",
                "Spells your opponents cast that target a creature or planeswalker you control cost {2} more to cast.\n−2: Create a 2/2 blue Wizard creature " +
                "token. Draw a card, then discard a card.", loyalty: 5),
            Card("Katara, Water Tribe's Hope", "{2}{W}{U}{U}", "Legendary Creature — Human Warrior Ally",
                "Vigilance\nWhen Katara enters, create a 1/1 white Ally creature token.\nWaterbend {X}: Creatures you control have base power and toughness X/X " +
                "until end of turn. X can't be 0. Activate only during your turn. (While paying a waterbend cost, you can tap your artifacts and creatures to " +
                "help. Each one pays for {1}.)", "3", "3"),
            Card("Kaya's Guile", "{1}{W}{B}", "Instant",
                "Choose two —\n• Each opponent sacrifices a creature of their choice.\n• Exile all opponents' graveyards.\n• Create a 1/1 white and black Spirit " +
                "creature token with flying.\n• You gain 4 life.\nEntwine {3} (Choose all if you pay the entwine cost.)"),
            Card("Kaya's Wrath", "{W}{W}{B}{B}", "Sorcery",
                "Destroy all creatures. You gain life equal to the number of creatures you controlled that were destroyed this way."),
            Card("Kediss, Emberclaw Familiar", "{1}{R}", "Legendary Creature — Elemental Lizard",
                "Whenever a commander you control deals combat damage to an opponent, it deals that much damage to each other opponent.\nPartner (You can have two " +
                "commanders if both have partner.)", "1", "1"),
            Card("Keen Duelist", "{1}{B}", "Creature — Human Wizard",
                "At the beginning of your upkeep, you and target opponent each reveal the top card of your library. You each lose life equal to the mana value of " +
                "the card revealed by the other player. You each put the card you revealed into your hand.", "2", "2"),
            Card("Keening Stone", "{6}", "Artifact",
                "{5}, {T}: Target player mills X cards, where X is the number of cards in that player's graveyard."),
            Card("Kelsien, the Plague", "{R}{W}{B}", "Legendary Creature — Human Assassin",
                "Vigilance, haste\nKelsien gets +1/+1 for each experience counter you have.\n{T}: Kelsien deals 1 damage to target creature you don't control. " +
                "When that creature dies this turn, you get an experience counter.", "2", "2"),
            Card("Kenrith's Transformation", "{1}{G}", "Enchantment — Aura",
                "Enchant creature\nWhen this Aura enters, draw a card.\nEnchanted creature loses all abilities and is a green Elk creature with base power and " +
                "toughness 3/3. (It loses all other card types and creature types.)"),
            Card("Keruga, the Macrosage", "{3}{G/U}{G/U}", "Legendary Creature — Dinosaur Hippo",
                "Companion — Your starting deck contains only cards with mana value 3 or greater and land cards. (If this card is your chosen companion, you may " +
                "put it into your hand from outside the game for {3} as a sorcery.)\nWhen Keruga enters, draw a card for each other permanent you control with " +
                "mana value 3 or greater.", "5", "4"),
            Card("Kethek, Crucible Goliath", "{2}{B}{R}", "Legendary Creature — Phyrexian Beast",
                "At the beginning of your end step, you may sacrifice another creature. If you do, reveal cards from the top of your library until you reveal a " +
                "nonlegendary creature card with lesser mana value, put it onto the battlefield, then put the rest on the bottom of your library in a random order.", "4", "4"),
            Card("Ketramose, the New Dawn", "{1}{W}{B}", "Legendary Creature — God",
                "Menace, lifelink, indestructible\nKetramose can't attack or block unless there are seven or more cards in exile.\nWhenever one or more " +
                "cards are put into exile from graveyards and/or the battlefield during your turn, you draw a card and lose 1 life.", "4", "4"),
            Card("Killian, Decisive Mentor", "{1}{W}{B}", "Legendary Creature — Human Warlock",
                "Whenever an enchantment you control enters, tap up to one target creature and goad it. (Until your next turn, that creature attacks each combat " +
                "if able and attacks a player other than you if able.)\nWhenever one or more creatures that are enchanted by an Aura you control attack, draw a " +
                "card.", "2", "3"),
            Card("Killian, Ink Duelist", "{W}{B}", "Legendary Creature — Human Warlock",
                "Lifelink\nMenace (This creature can't be blocked except by two or more creatures.)\nSpells you cast that target a creature cost {2} less to cast.", "2", "2"),
            Card("Kimahri, Valiant Guardian", "{2}{G}{U}", "Legendary Creature — Cat Warrior",
                "Vigilance\nRonso Rage — At the beginning of combat on your turn, put a +1/+1 counter on Kimahri and tap target creature an opponent controls. " +
                "Then you may have Kimahri become a copy of that creature, except its name is Kimahri, Valiant Guardian and it has vigilance and this ability.", "3", "3"),
            Card("Kinetic Ooze", "{X}{G}", "Creature — Ooze",
                "This creature enters with X +1/+1 counters on it.\nWhen this creature enters, destroy up to one target artifact or enchantment with mana value X " +
                "or less. If X is 5 or more, you draw a card. If X is 10 or more, double the number of +1/+1 counters on any number of other target creatures.", "0", "0"),
            Card("Kinscaer Sentry", "{1}{W}", "Creature — Kithkin Soldier",
                "First strike, lifelink\nWhenever this creature attacks, you may put a creature card with mana value X or less from your hand onto the battlefield " +
                "tapped and attacking, where X is the number of attacking creatures you control.", "2", "2"),
            Card("Kiora Bests the Sea God", "{5}{U}{U}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Create an 8/8 blue Kraken creature token with " +
                "hexproof.\nII — Tap all nonland permanents target opponent controls. They don't untap during their controller's next untap step.\nIII — Gain " +
                "control of target permanent an opponent controls. Untap it."),
            Card("Kiora, Master of the Depths", "{2}{G}{U}", "Legendary Planeswalker — Kiora",
                "+1: Untap up to one target creature and up to one target land.\n−2: Reveal the top four cards of your library. You may put a creature card and/or " +
                "a land card from among them into your hand. Put the rest into your graveyard.\n−8: You get an emblem with \"Whenever a creature you control " +
                "enters, you may have it fight target creature.\" Then create three 8/8 blue Octopus creature tokens.", loyalty: 4),
            Card("Kiora, the Crashing Wave", "{2}{G}{U}", "Legendary Planeswalker — Kiora",
                "+1: Until your next turn, prevent all damage that would be dealt to and dealt by target permanent an opponent controls.\n−1: Draw a card. You may " +
                "play an additional land this turn.\n−5: You get an emblem with \"At the beginning of your end step, create a 9/9 blue Kraken creature token.\"", loyalty: 2),
            Card("Kiora, the Rising Tide", "{2}{U}", "Legendary Creature — Merfolk Noble",
                "When Kiora enters, draw two cards, then discard two cards.\nThreshold — Whenever Kiora attacks, if there are seven or more cards in your " +
                "graveyard, you may create Scion of the Deep, a legendary 8/8 blue Octopus creature token.", "3", "2"),
            Card("Kitchen Finks", "{1}{G/W}{G/W}", "Creature — Ouphe",
                "When this creature enters, you gain 2 life.\nPersist (When this creature dies, if it had no -1/-1 counters on it, return it to the " +
                "battlefield under its owner's control with a -1/-1 counter on it.)", "3", "2"),
            Card("Kitsune's Technique", "{4}{U}{U}", "Instant",
                "Sneak {1}{U} (You may cast this spell for {1}{U} if you also return an unblocked attacker you control to hand during the declare blockers " +
                "step.)\nTarget opponent mills half their library, rounded up."),
            Card("Klauth, Unrivaled Ancient", "{5}{R}{G}", "Legendary Creature — Dragon",
                "Flying, haste\nWhenever Klauth attacks, add X mana in any combination of colors, where X is the total power of attacking creatures. Spend " +
                "this mana only to cast spells. Until end of turn, you don't lose this mana as steps and phases end.", "4", "4"),
            Card("Klothys, God of Destiny", "{1}{R}{G}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to red and green is less than seven, Klothys isn't a creature.\nAt the beginning of your first main " +
                "phase, exile target card from a graveyard. If it was a land card, add {R} or {G}. Otherwise, you gain 2 life and Klothys deals 2 damage to each " +
                "opponent.", "4", "5"),
            Card("Knight of New Alara", "{2}{G}{W}", "Creature — Human Knight",
                "Each other multicolored creature you control gets +1/+1 for each of its colors.", "2", "2"),
            Card("Knight of the White Orchid", "{W}{W}", "Creature — Human Knight",
                "First strike\nWhen this creature enters, if an opponent controls more lands than you, you may search your library for a Plains card, put it onto " +
                "the battlefield, then shuffle.", "2", "2"),
            Card("Kodama of the East Tree", "{4}{G}{G}", "Legendary Creature — Spirit",
                "Reach\nWhenever another permanent you control enters, if it wasn't put onto the battlefield with this ability, you may put a permanent card with " +
                "equal or lesser mana value from your hand onto the battlefield.\nPartner (You can have two commanders if both have partner.)", "6", "6"),
            Card("Kogla and Yidaro", "{2}{R}{R}{G}{G}", "Legendary Creature — Ape Dinosaur Turtle",
                "When Kogla and Yidaro enters, choose one —\n• It gains trample and haste until end of turn.\n• It fights target creature you don't " +
                "control.\n{2}{R}{G}, Discard this card: Destroy up to one target artifact or enchantment. Shuffle this card into your library from your " +
                "graveyard, then draw a card.", "7", "7"),
            Card("Koll, the Forgemaster", "{R}{W}", "Legendary Creature — Dwarf Warrior",
                "Whenever another nontoken creature you control dies, if it was enchanted or equipped, return it to its owner's hand.\nCreature tokens you control " +
                "that are enchanted or equipped get +1/+1.", "2", "2"),
            Card("Koma, Cosmos Serpent", "{3}{G}{G}{U}{U}", "Legendary Creature — Serpent",
                "This spell can't be countered.\nAt the beginning of each upkeep, create a 3/3 blue Serpent creature token named Koma's Coil.\nSacrifice another " +
                "Serpent: Choose one —\n• Tap target permanent. Its activated abilities can't be activated this turn.\n• Koma gains indestructible until end of " +
                "turn.", "6", "6"),
            Card("Komainu Battle Armor", "{2}{R}", "Artifact Creature — Equipment Dog",
                "Menace\nEquipped creature gets +2/+2 and has menace.\nWhenever this creature or equipped creature deals combat damage to a player, goad each " +
                "creature that player controls.\nReconfigure {4} ({4}: Attach to target creature you control; or unattach from a creature. Reconfigure only as a " +
                "sorcery. While attached, this isn't a creature.)", "2", "2"),
            Card("Kopala, Warden of Waves", "{1}{U}{U}", "Legendary Creature — Merfolk Wizard",
                "Spells your opponents cast that target a Merfolk you control cost {2} more to cast.\nAbilities your opponents activate that target a Merfolk you " +
                "control cost {2} more to activate.", "2", "2"),
            Card("Kormus Bell", "{4}", "Artifact",
                "All Swamps are 1/1 black creatures that are still lands."),
            Card("Koth of the Hammer", "{2}{R}{R}", "Legendary Planeswalker — Koth",
                "+1: Untap target Mountain. It becomes a 4/4 red Elemental creature until end of turn. It's still a land.\n−2: Add {R} for each Mountain you " +
                "control.\n−5: You get an emblem with \"Mountains you control have '{T}: This land deals 1 damage to any target.'\"", loyalty: 3),
            Card("Koth, Fire of Resistance", "{2}{R}{R}", "Legendary Planeswalker — Koth",
                "+2: Search your library for a basic Mountain card, reveal it, put it into your hand, then shuffle.\n−3: Koth deals damage to target creature " +
                "equal to the number of Mountains you control.\n−7: You get an emblem with \"Whenever a Mountain you control enters, this emblem deals 4 damage to " +
                "any target.\"", loyalty: 4),
            Card("Kothophed, Soul Hoarder", "{4}{B}{B}", "Legendary Creature — Demon",
                "Flying\nWhenever a permanent owned by another player is put into a graveyard from the battlefield, you draw a card and you lose 1 life.", "6", "6"),
            Card("Kotis, Sibsig Champion", "{B}{G}{U}", "Legendary Creature — Zombie Warrior",
                "Once during each of your turns, you may cast a creature spell from your graveyard by exiling three other cards from your graveyard in addition to " +
                "paying its other costs.\nWhenever one or more creatures you control enter, if one or more of them entered from a graveyard or was cast from a " +
                "graveyard, put two +1/+1 counters on Kotis.", "3", "3"),
            Card("Kotori, Pilot Prodigy", "{1}{W}{U}", "Legendary Creature — Moonfolk Pilot",
                "Vehicles you control have crew 2.\nAt the beginning of combat on your turn, target artifact creature you control gains lifelink and vigilance " +
                "until end of turn.", "2", "4"),
            Card("Kozilek's Command", "{X}{C}{C}", "Kindred Instant — Eldrazi",
                "Choose two —\n• Target player creates X 0/1 colorless Eldrazi Spawn creature tokens with \"Sacrifice this token: Add {C}.\"\n• Target player " +
                "scries X, then draws a card.\n• Exile target creature with mana value X or less.\n• Exile up to X target cards from graveyards."),
            Card("Kozilek's Unsealing", "{2}{U}", "Enchantment",
                "Devoid (This card has no color.)\nWhenever you cast a creature spell with mana value 4, 5, or 6, create two 0/1 colorless Eldrazi Spawn creature " +
                "tokens with \"Sacrifice this token: Add {C}.\"\nWhenever you cast a creature spell with mana value 7 or greater, draw three cards."),
            Card("Krang, Master Mind", "{6}{U}{U}", "Legendary Artifact Creature — Utrom Warrior",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nWhen Krang enters, if you have fewer than four cards " +
                "in hand, draw cards equal to the difference.\nKrang gets +1/+0 for each other artifact you control.", "1", "4"),
            Card("Krang, the All-Powerful", "{4}{U}", "Legendary Artifact Creature — Utrom Robot",
                "If a player drawing a card causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time.\nWhenever " +
                "a player draws their second card each turn, put a +1/+1 counter on Krang.", "3", "3"),
            Card("Krark's Thumb", "{2}", "Legendary Artifact",
                "If you would flip a coin, instead flip two coins and ignore one."),
            Card("Krark, the Thumbless", "{1}{R}", "Legendary Creature — Goblin Wizard",
                "Whenever you cast an instant or sorcery spell, flip a coin. If you lose the flip, return that spell to its owner's hand. If you win the flip, " +
                "copy that spell, and you may choose new targets for the copy.\nPartner (You can have two commanders if both have partner.)", "2", "2"),
            Card("Krenko, Tin Street Kingpin", "{2}{R}", "Legendary Creature — Goblin",
                "Whenever Krenko attacks, put a +1/+1 counter on it, then create a number of 1/1 red Goblin creature tokens equal to Krenko's power.", "1", "2"),
            Card("Krosan Grip", "{2}{G}", "Instant",
                "Split second (As long as this spell is on the stack, players can't cast spells or activate abilities that aren't mana abilities.)\nDestroy target " +
                "artifact or enchantment."),
            Card("Kroxa, Titan of Death's Hunger", "{B}{R}", "Legendary Creature — Elder Giant",
                "When Kroxa enters, sacrifice it unless it escaped.\nWhenever Kroxa enters or attacks, each opponent discards a card, then each opponent who " +
                "didn't discard a nonland card this way loses 3 life.\nEscape—{B}{B}{R}{R}, Exile five other cards from your graveyard. (You may cast this card " +
                "from your graveyard for its escape cost.)", "6", "6"),
            Card("Kunoros, Hound of Athreos", "{1}{W}{B}", "Legendary Creature — Dog",
                "Vigilance, menace, lifelink\nCreature cards in graveyards can't enter the battlefield.\nPlayers can't cast spells from graveyards.", "3", "3"),
            Card("Kutzil, Malamet Exemplar", "{1}{G}{W}", "Legendary Creature — Cat Warrior",
                "Your opponents can't cast spells during your turn.\nWhenever one or more creatures you control each with power greater than its base power deals " +
                "combat damage to a player, draw a card.", "3", "3"),
            Card("Kyler, Sigardian Emissary", "{3}{G}{W}", "Legendary Creature — Human Cleric",
                "Whenever another Human you control enters, put a +1/+1 counter on Kyler.\nOther Humans you control get +1/+1 for each counter on Kyler.", "2", "2"),
            Card("Kíli the Resourceful", "{1}{W}", "Legendary Creature — Dwarf Scout",
                "Storied (If you control three or more artifacts, legendaries, and/or Sagas, you have an enduring story for the rest of the game.)\nAs long as you " +
                "have an enduring story, you may pay {0} rather than pay the equip cost of the first equip ability you activate each turn.\nWhenever another Dwarf " +
                "or Equipment you control enters, draw a card. This ability triggers only once each turn.", "1", "2"),
            Card("Laboratory Maniac", "{2}{U}", "Creature — Human Wizard",
                "If you would draw a card while your library has no cards in it, you win the game instead.", "2", "2"),
            Card("Lady Octopus, Inspired Inventor", "{U}", "Legendary Creature — Human Scientist Villain",
                "Whenever you draw your first or second card each turn, put an ingenuity counter on Lady Octopus.\n{T}: You may cast an artifact spell from your " +
                "hand with mana value less than or equal to the number of ingenuity counters on Lady Octopus without paying its mana cost.", "0", "2"),
            Card("Laelia, the Blade Reforged", "{2}{R}", "Legendary Creature — Spirit Warrior",
                "Haste\nWhenever Laelia attacks, exile the top card of your library. You may play that card this turn.\nWhenever one or more cards are put into " +
                "exile from your library and/or your graveyard, put a +1/+1 counter on Laelia.", "2", "2"),
            Card("Lair of the Hydra", "", "Land",
                "If you control two or more other lands, this land enters tapped.\n{T}: Add {G}.\n{X}{G}: Until end of turn, this land becomes an X/X green Hydra " +
                "creature. It's still a land. X can't be 0."),
            Card("Lake of the Dead", "", "Land",
                "If this land would enter, sacrifice a Swamp instead. If you do, put this land onto the battlefield. If you don't, put it into its owner's " +
                "graveyard.\n{T}: Add {B}.\n{T}, Sacrifice a Swamp: Add {B}{B}{B}{B}."),
            Card("Land Tax", "{W}", "Enchantment",
                "At the beginning of your upkeep, if an opponent controls more lands than you, you may search your library for up to three basic land cards, reveal " +
                "them, put them into your hand, then shuffle."),
            Card("Lapis Orb of Dragonkind", "{2}{U}", "Artifact",
                "{T}: Add {U}. When you spend this mana to cast a Dragon creature spell, scry 2. (Look at the top two cards of your library, then put any number " +
                "of them on the bottom and the rest on top in any order.)"),
            Card("Lapse of Certainty", "{2}{W}", "Instant",
                "Counter target spell. If that spell is countered this way, put it on top of its owner's library instead of into that player's graveyard."),
            Card("Last March of the Ents", "{6}{G}{G}", "Sorcery",
                "This spell can't be countered.\nDraw cards equal to the greatest toughness among creatures you control, then put any number of creature cards from " +
                "your hand onto the battlefield."),
            Card("Lathiel, the Bounteous Dawn", "{2}{G}{W}", "Legendary Creature — Unicorn",
                "Lifelink\nAt the beginning of each end step, if you gained life this turn, distribute up to that many +1/+1 counters among any number of other " +
                "target creatures.", "2", "2"),
            Card("Lattice Library", "{X}{G}{G}", "Enchantment",
                "This enchantment enters with X study counters on it.\nWhen this enchantment enters and whenever you cast your first spell with {X} in its mana " +
                "cost each turn, create a 0/0 green and blue Fractal creature token. Put a number of +1/+1 counters on it equal to the number of study counters on " +
                "this enchantment."),
            Card("Launch the Fleet", "{W}", "Sorcery",
                "Strive — This spell costs {1} more to cast for each target beyond the first.\nUntil end of turn, any number of target creatures each gain " +
                "\"Whenever this creature attacks, create a 1/1 white Soldier creature token that's tapped and attacking.\""),
            Card("Lavaclaw Reaches", "", "Land",
                "This land enters tapped.\n{T}: Add {B} or {R}.\n{1}{B}{R}: Until end of turn, this land becomes a 2/2 black and red Elemental creature with " +
                "\"{X}: This creature gets +X/+0 until end of turn.\" It's still a land."),
            Card("Lavinia of the Tenth", "{3}{W}{U}", "Legendary Creature — Human Soldier",
                "Protection from red\nWhen Lavinia enters, detain each nonland permanent your opponents control with mana value 4 or less. (Until your next turn, " +
                "those permanents can't attack or block and their activated abilities can't be activated.)", "4", "4"),
            Card("Lavinia, Azorius Renegade", "{W}{U}", "Legendary Creature — Human Soldier",
                "Each opponent can't cast noncreature spells with mana value greater than the number of lands that player controls.\nWhenever an opponent casts a " +
                "spell, if no mana was spent to cast it, counter that spell.", "2", "2"),
            Card("Lavinia, Foil to Conspiracy", "{1}{W/U}{W/U}", "Legendary Creature — Human Detective",
                "Vigilance\nWhenever you cast your second spell each turn, investigate. (Create a Clue token. It's an artifact with \"{2}, Sacrifice this token: " +
                "Draw a card.\")\n{T}: Add {C}{C}. Activate only during an opponent's turn.", "2", "3"),
            Card("Lazav, Dimir Mastermind", "{U}{U}{B}{B}", "Legendary Creature — Shapeshifter",
                "Hexproof\nWhenever a creature card is put into an opponent's graveyard from anywhere, you may have Lazav become a copy of that card, except its " +
                "name is Lazav, Dimir Mastermind, it's legendary in addition to its other types, and it has hexproof and this ability.", "3", "3"),
            Card("Lazav, the Multifarious", "{U}{B}", "Legendary Creature — Shapeshifter",
                "When Lazav enters, surveil 1. (Look at the top card of your library. You may put it into your graveyard.)\n{X}: Lazav becomes a copy of target " +
                "creature card in your graveyard with mana value X, except its name is Lazav, the Multifarious, it's legendary in addition to its other types, and " +
                "it has this ability.", "1", "3"),
            Card("Lazotep Quarry", "", "Land — Desert",
                "{T}: Add {C}.\n{T}, Sacrifice a creature: Add one mana of any color.\n{X}{2}, {T}, Sacrifice a Desert: Exile target creature card with mana value " +
                "X from your graveyard. Create a token that's a copy of it, except it's a 4/4 black Zombie. Activate only as a sorcery."),
            Card("Leader's Talent", "{1}{W}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhenever you attack, put a +1/+1 counter on target attacking creature.\n{2}{W}: Level " +
                "2\nWhenever a creature you control leaves the battlefield, if it had a counter on it, you gain 2 life.\n{3}{W}: Level 3\nWhenever you cast a " +
                "spell, put a +1/+1 counter on each creature you control."),
            Card("Leadership Vacuum", "{2}{U}", "Instant",
                "Target player returns each commander they control from the battlefield to the command zone.\nDraw a card."),
            Card("Leaf-Crowned Visionary", "{G}{G}", "Creature — Elf Druid",
                "Other Elves you control get +1/+1.\nWhenever you cast an Elf spell, you may pay {G}. If you do, draw a card.", "1", "1"),
            Card("Leather Armor", "{1}", "Artifact — Equipment",
                "Equipped creature gets +0/+1 and has ward {1}. (Whenever equipped creature becomes the target of a spell or ability an opponent controls, counter " +
                "it unless that player pays {1}.)\nEquip {0}. Activate only once each turn."),
            Card("Ledger Shredder", "{1}{U}", "Creature — Bird Advisor",
                "Flying\nWhenever a player casts their second spell each turn, this creature connives. (Draw a card, then discard a card. If you discarded a " +
                "nonland card, put a +1/+1 counter on this creature.)", "1", "3"),
            Card("Legion Warboss", "{2}{R}", "Creature — Goblin Soldier",
                "Mentor (Whenever this creature attacks, put a +1/+1 counter on target attacking creature with lesser power.)\nAt the beginning of combat on your " +
                "turn, create a 1/1 red Goblin creature token. That token gains haste until end of turn and attacks this combat if able.", "2", "2"),
            Card("Legion's Initiative", "{R}{W}", "Enchantment",
                "Red creatures you control get +1/+0.\nWhite creatures you control get +0/+1.\n{R}{W}, Exile this enchantment: Exile all creatures you " +
                "control. At the beginning of the next combat, return those cards to the battlefield under their owner's control and those creatures gain " +
                "haste until end of turn."),
            Card("Legions to Ashes", "{1}{W}{B}", "Sorcery",
                "Exile target nonland permanent an opponent controls and all tokens that player controls with the same name as that permanent."),
            Card("Lembas", "{2}", "Artifact — Food",
                "When this artifact enters, scry 1, then draw a card.\n{2}, {T}, Sacrifice this artifact: You gain 3 life.\nWhen this artifact is put into a " +
                "graveyard from the battlefield, its owner shuffles it into their library."),
            Card("Leonardo, Cutting Edge", "{1}{W}", "Legendary Creature — Mutant Ninja Turtle",
                "Sneak {W} (You may cast this spell for {W} if you also return an unblocked attacker you control to hand during the declare blockers step. He " +
                "enters tapped and attacking.)\nLifelink\nWhenever you gain life, put a +1/+1 counter on Leonardo.", "1", "1"),
            Card("Leonardo, the Balance", "{3}{W}", "Legendary Creature — Mutant Ninja Turtle",
                "Whenever a token you control enters, you may put a +1/+1 counter on each creature you control. Do this only once each turn.\n{W}{U}{B}{R}{G}: " +
                "Creatures you control gain menace, trample, and lifelink until end of turn.\nPartner—Character select (You can have two commanders if both have " +
                "this ability.)", "3", "3"),
            Card("Leonin Arbiter", "{1}{W}", "Creature — Cat Cleric",
                "Players can't search libraries. Any player may pay {2} for that player to ignore this effect until end of turn.", "2", "2"),
            Card("Leonin Shikari", "{1}{W}", "Creature — Cat Soldier",
                "You may activate equip abilities any time you could cast an instant.", "2", "2"),
            Card("Let the Galaxy Burn", "{X}{5}{R}", "Sorcery",
                "Cascade (When you cast this spell, exile cards from the top of your library until you exile a nonland card that costs less. You may cast it " +
                "without paying its mana cost. Put the exiled cards on the bottom in a random order.)\nLet the Galaxy Burn deals X plus 2 damage to each creature " +
                "that didn't enter this turn."),
            Card("Lethal Scheme", "{2}{B}{B}", "Instant",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nDestroy target creature or planeswalker. Each creature that convoked this spell connives. (Draw a card, then discard a card. If you " +
                "discarded a nonland card, put a +1/+1 counter on that creature.)"),
            Card("Level Up", "{1}{G}", "Enchantment — Aura",
                "Enchant creature\nWhen this Aura enters, put a +1/+1 counter on enchanted creature.\nEnchanted creature has \"Whenever this creature attacks, " +
                "double the number of +1/+1 counters on it. Then if it has power 10 or greater, draw a card.\""),
            Card("Leveler", "{5}", "Artifact Creature — Juggernaut",
                "When this creature enters, exile all cards from your library.", "10", "10"),
            Card("Leyline Tyrant", "{2}{R}{R}", "Creature — Dragon",
                "Flying\nYou don't lose unspent red mana as steps and phases end.\nWhen this creature dies, you may pay any amount of {R}. When you do, it deals " +
                "that much damage to any target.", "4", "4"),
            Card("Leyline of Anticipation", "{2}{U}{U}", "Enchantment",
                "If this card is in your opening hand, you may begin the game with it on the battlefield.\nYou may cast spells as though they had flash."),
            Card("Leyline of Mutation", "{2}{G}{G}", "Enchantment",
                "If this card is in your opening hand, you may begin the game with it on the battlefield.\nYou may pay {W}{U}{B}{R}{G} rather than pay the mana " +
                "cost for spells you cast."),
            Card("Leyline of Punishment", "{2}{R}{R}", "Enchantment",
                "If this card is in your opening hand, you may begin the game with it on the battlefield.\nPlayers can't gain life.\nDamage can't be " +
                "prevented."),
            Card("Leyline of the Void", "{2}{B}{B}", "Enchantment",
                "If this card is in your opening hand, you may begin the game with it on the battlefield.\nIf a card would be put into an opponent's " +
                "graveyard from anywhere, exile it instead."),
            Card("Lich's Mastery", "{3}{B}{B}{B}", "Legendary Enchantment",
                "Hexproof\nYou can't lose the game.\nWhenever you gain life, draw that many cards.\nWhenever you lose life, for each 1 life you lost, " +
                "exile a permanent you control or a card from your hand or graveyard.\nWhen Lich's Mastery leaves the battlefield, you lose the game."),
            Card("Lich-Knights' Conquest", "{4}{B}", "Sorcery",
                "Sacrifice any number of artifacts, enchantments, and/or tokens. Return that many creature cards from your graveyard to the battlefield."),
            Card("Lier, Disciple of the Drowned", "{3}{U}{U}", "Legendary Creature — Human Wizard",
                "Spells can't be countered.\nEach instant and sorcery card in your graveyard has flashback. The flashback cost is equal to that card's mana cost.", "3", "4"),
            Card("Liesa, Forgotten Archangel", "{2}{W}{W}{B}", "Legendary Creature — Angel",
                "Flying, lifelink\nWhenever another nontoken creature you control dies, return that card to its owner's hand at the beginning of the next end " +
                "step.\nIf a creature an opponent controls would die, exile it instead.", "4", "5"),
            Card("Life from the Loam", "{1}{G}", "Sorcery",
                "Return up to three target land cards from your graveyard to your hand.\nDredge 3 (If you would draw a card, you may mill three cards instead. If " +
                "you do, return this card from your graveyard to your hand.)"),
            Card("Life of the Party", "{3}{R}", "Creature — Elemental",
                "First strike, trample, haste\nWhenever this creature attacks, it gets +X/+0 until end of turn, where X is the number of creatures you " +
                "control.\nWhen this creature enters, if it's not a token, each opponent creates a token that's a copy of it. The tokens are goaded for " +
                "the rest of the game. (They attack each combat if able and attack a player other than you if able.)", "0", "1"),
            Card("Lifeblood Hydra", "{X}{G}{G}{G}", "Creature — Hydra",
                "Trample\nThis creature enters with X +1/+1 counters on it.\nWhen this creature dies, you gain life and draw cards equal to its power.", "0", "0"),
            Card("Light-Paws, Emperor's Voice", "{1}{W}", "Legendary Creature — Fox Advisor",
                "Whenever an Aura you control enters, if you cast it, you may search your library for an Aura card with mana value less than or equal to that Aura " +
                "and with a different name than each Aura you control, put that card onto the battlefield attached to Light-Paws, then shuffle.", "2", "2"),
            Card("Lightfoot Rogue", "{1}{B}", "Creature — Halfling Rogue",
                "Sneak Attack — Whenever this creature attacks, roll a d20.\n1—9 | This creature gains deathtouch until end of turn.\n10—19 | It gets +1/+0 and " +
                "gains deathtouch until end of turn.\n20 | It gets +3/+0 and gains first strike and deathtouch until end of turn.", "2", "1"),
            Card("Lightning Bolt", "{R}", "Instant",
                "Lightning Bolt deals 3 damage to any target."),
            Card("Lightning, Security Sergeant", "{2}{R}", "Legendary Creature — Human Soldier",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhenever Lightning deals combat damage to a player, exile the top card " +
                "of your library. You may play that card for as long as you control Lightning.", "2", "3"),
            Card("Likeness Looter", "{U}{B}", "Creature — Faerie Shapeshifter",
                "Flying\n{T}: Draw a card, then discard a card.\n{X}: This creature becomes a copy of target creature card in your graveyard with mana value X, " +
                "except it has flying and this ability. Activate only as a sorcery.", "1", "1"),
            Card("Liliana of the Dark Realms", "{2}{B}{B}", "Legendary Planeswalker — Liliana",
                "+1: Search your library for a Swamp card, reveal it, put it into your hand, then shuffle.\n−3: Target creature gets +X/+X or -X/-X until end of " +
                "turn, where X is the number of Swamps you control.\n−6: You get an emblem with \"Swamps you control have '{T}: Add {B}{B}{B}{B}.'\"", loyalty: 3),
            Card("Liliana of the Veil", "{1}{B}{B}", "Legendary Planeswalker — Liliana",
                "+1: Each player discards a card.\n−2: Target player sacrifices a creature.\n−6: Separate all permanents target player controls into two piles. " +
                "That player sacrifices all permanents in the pile of their choice.", loyalty: 3),
            Card("Liliana's Triumph", "{1}{B}", "Instant",
                "Each opponent sacrifices a creature of their choice. If you control a Liliana planeswalker, each opponent also discards a card."),
            Card("Liliana, Waker of the Dead", "{2}{B}{B}", "Legendary Planeswalker — Liliana",
                "+1: Each player discards a card. Each opponent who can't loses 3 life.\n−3: Target creature gets -X/-X until end of turn, where X is the number " +
                "of cards in your graveyard.\n−7: You get an emblem with \"At the beginning of combat on your turn, put target creature card from a graveyard onto " +
                "the battlefield under your control. It gains haste.\"", loyalty: 4),
            Card("Lim-Dûl's Vault", "{U}{B}", "Instant",
                "Look at the top five cards of your library. As many times as you choose, you may pay 1 life, put those cards on the bottom of your library in any " +
                "order, then look at the top five cards of your library. Then shuffle and put the last cards you looked at this way on top in any order."),
            Card("Linvala, Shield of Sea Gate", "{1}{W}{U}", "Legendary Creature — Angel Wizard",
                "Flying\nAt the beginning of combat on your turn, if you have a full party, choose target nonland permanent an opponent controls. Until your next " +
                "turn, it can't attack or block, and its activated abilities can't be activated.\nSacrifice Linvala: Choose hexproof or indestructible. Creatures " +
                "you control gain that ability until end of turn.", "3", "3"),
            Card("Lion Sash", "{1}{W}", "Artifact Creature — Equipment Cat",
                "{W}: Exile target card from a graveyard. If it was a permanent card, put a +1/+1 counter on this permanent.\nEquipped creature gets +1/+1 for " +
                "each +1/+1 counter on this Equipment.\nReconfigure {2} ({2}: Attach to target creature you control; or unattach from a creature. Reconfigure only " +
                "as a sorcery. While attached, this isn't a creature.)", "1", "1"),
            Card("Lion's Eye Diamond", "{0}", "Artifact",
                "Discard your hand, Sacrifice this artifact: Add three mana of any one color. Activate only as an instant."),
            Card("Liquimetal Torque", "{2}", "Artifact",
                "{T}: Add {C}.\n{T}: Target nonland permanent becomes an artifact in addition to its other types until end of turn."),
            Card("Lita, Little Orphan Amphibian", "{1}{W}", "Legendary Creature — Mutant Ninja Turtle",
                "Alliance — Whenever another creature you control enters, choose one that hasn't been chosen this turn.\n• Put a +1/+1 counter on Lita.\n• Create " +
                "a Food token. (It's an artifact with \"{2}, {T}, Sacrifice this token: You gain 3 life.\")\n• Scry 1.", "2", "1"),
            Card("Lita, Mechanical Engineer", "{2}{W}", "Legendary Artifact Creature — Artificer",
                "Vigilance\nAt the beginning of your end step, untap each other artifact creature you control.\n{3}{W}, {T}: Create a 5/5 colorless " +
                "Vehicle artifact token named Zeppelin with flying and crew 3. (It has \"Tap any number of creatures you control with total power 3 or " +
                "more: This token becomes an artifact creature until end of turn.\")", "3", "3"),
            Card("Living Death", "{3}{B}{B}", "Sorcery",
                "Each player exiles all creature cards from their graveyard, then sacrifices all creatures they control, then puts all cards they exiled this way " +
                "onto the battlefield."),
            Card("Living Plane", "{2}{G}{G}", "World Enchantment",
                "All lands are 1/1 creatures that are still lands."),
            Card("Living Terrain", "{2}{G}{G}", "Enchantment — Aura",
                "Enchant land\nEnchanted land is a 5/6 green Treefolk creature that's still a land."),
            Card("Llanowar Elves", "{G}", "Creature — Elf Druid",
                "{T}: Add {G}.", "1", "1"),
            Card("Llanowar Reborn", "", "Land",
                "This land enters tapped.\n{T}: Add {G}.\nGraft 1 (This land enters with a +1/+1 counter on it. Whenever a creature enters, you may move a +1/+1 " +
                "counter from this land onto it.)"),
            Card("Lobelia Sackville-Baggins", "{2}{B}", "Legendary Creature — Halfling Citizen",
                "Flash\nMenace\nWhen Lobelia enters, exile target creature card from an opponent's graveyard that was put there from the battlefield this " +
                "turn, then create X Treasure tokens, where X is the exiled card's power.", "2", "3"),
            Card("Locket of Yesterdays", "{1}", "Artifact",
                "Spells you cast cost {1} less to cast for each card with the same name as that spell in your graveyard."),
            Card("Loki's Scepter", "{2}{R}", "Legendary Artifact",
                "When Loki's Scepter enters, gain control of target creature until end of turn. Untap that creature. Until end of turn, it becomes a Villain in " +
                "addition to its other types and gains haste.\n{T}: Add one mana of any color."),
            Card("Loki, Lord of Misrule", "{3}{U}", "Legendary Creature — God Sorcerer Villain",
                "{U}, {T}: Choose target creature you control. Each creature you control other than the chosen creature becomes a copy of that creature " +
                "until end of turn, except it isn't legendary. Activate only as a sorcery.", "3", "4"),
            Card("Loki, the Deceiver", "{1}{U}{B}{R}", "Legendary Creature — God Sorcerer Villain",
                "Whenever Loki attacks, create a tapped and attacking token that's a copy of another target Villain you control, except it isn't legendary and " +
                "it's an Illusion in addition to its other types. Sacrifice that token at the beginning of the next end step.\nWhenever one or more Villains you " +
                "control deal combat damage to a player, draw a card.", "4", "4"),
            Card("Long-Term Plans", "{2}{U}", "Instant",
                "Search your library for a card, then shuffle and put that card third from the top."),
            Card("Lonis, Cryptozoologist", "{G}{U}", "Legendary Creature — Snake Elf Scout",
                "Whenever another nontoken creature you control enters, investigate.\n{T}, Sacrifice X Clues: Target opponent reveals the top X cards of their " +
                "library. You may put a nonland permanent card with mana value X or less from among them onto the battlefield under your control. That player puts " +
                "the rest on the bottom of their library in a random order.", "1", "2"),
            Card("Loran of the Third Path", "{2}{W}", "Legendary Creature — Human Artificer",
                "Vigilance\nWhen Loran enters, destroy up to one target artifact or enchantment.\n{T}: You and target opponent each draw a card.", "2", "1"),
            Card("Lord Windgrace", "{2}{B}{R}{G}", "Legendary Planeswalker — Windgrace",
                "+2: Discard a card, then draw a card. If a land card is discarded this way, draw an additional card.\n−3: Return up to two target land cards from " +
                "your graveyard to the battlefield.\n−11: Destroy up to six target nonland permanents, then create six 2/2 green Cat Warrior creature tokens with " +
                "forestwalk.\nLord Windgrace can be your commander.", loyalty: 5),
            Card("Lord Xander, the Collector", "{4}{U}{B}{R}", "Legendary Creature — Vampire Demon Noble",
                "When Lord Xander enters, target opponent discards half the cards in their hand, rounded down.\nWhenever Lord Xander attacks, defending player " +
                "mills half their library, rounded down.\nWhen Lord Xander dies, target opponent sacrifices half the nonland permanents they control of their " +
                "choice, rounded down.", "6", "6"),
            Card("Lord of the Forsaken", "{4}{B}{B}", "Creature — Demon",
                "Flying, trample\n{B}, Sacrifice another creature: Target player mills three cards.\nPay 1 life: Add {C}. Spend this mana only to cast a spell " +
                "from your graveyard.", "6", "6"),
            Card("Lord of the Void", "{4}{B}{B}{B}", "Creature — Demon",
                "Flying\nWhenever this creature deals combat damage to a player, exile the top seven cards of that player's library, then put a creature card from " +
                "among them onto the battlefield under your control.", "7", "7"),
            Card("Lorehold, the Historian", "{3}{R}{W}", "Legendary Creature — Elder Dragon",
                "Flying, haste\nEach instant and sorcery card in your hand has miracle {2}. (You may cast a card for its miracle cost when you draw it if it's the " +
                "first card you drew this turn.)\nAt the beginning of each opponent's upkeep, you may discard a card. If you do, draw a card.", "5", "5"),
            Card("Lose Focus", "{1}{U}", "Instant",
                "Replicate {U} (When you cast this spell, copy it for each time you paid its replicate cost. You may choose new targets for the copies.)\nCounter " +
                "target spell unless its controller pays {2}."),
            Card("Lost Monarch of Ifnir", "{3}{B}", "Creature — Zombie Noble",
                "Afflict 3 (Whenever this creature becomes blocked, defending player loses 3 life.)\nOther Zombies you control have afflict 3.\nAt the beginning " +
                "of your second main phase, if a player was dealt combat damage by a Zombie this turn, mill three cards, then you may return a creature card from " +
                "your graveyard to your hand.", "4", "4"),
            Card("Lotho, Corrupt Shirriff", "{W}{B}", "Legendary Creature — Halfling Rogue",
                "Whenever a player casts their second spell each turn, you lose 1 life and create a Treasure token. (It's an artifact with \"{T}, Sacrifice this " +
                "token: Add one mana of any color.\")", "2", "1"),
            Card("Lotus Vale", "", "Land",
                "If this land would enter, sacrifice two untapped lands instead. If you do, put this land onto the battlefield. If you don't, put it into its " +
                "owner's graveyard.\n{T}: Add three mana of any one color."),
            Card("Lotuslight Dancers", "{2}{B}{G}{U}", "Creature — Zombie Bard",
                "Lifelink\nWhen this creature enters, search your library for a black card, a green card, and a blue card. Put those cards into your graveyard, " +
                "then shuffle.", "3", "6"),
            Card("Louisoix's Sacrifice", "{U}", "Instant",
                "As an additional cost to cast this spell, sacrifice a legendary creature or pay {2}.\nCounter target activated ability, triggered ability, or " +
                "noncreature spell."),
            Card("Love Song of Night and Day", "{2}{W}", "Enchantment — Saga",
                "Read ahead (Choose a chapter and start with that many lore counters. Add one after your draw step. Skipped chapters don't trigger. Sacrifice " +
                "after III.)\nI — You and target opponent each draw two cards.\nII — Create a 1/1 white Bird creature token with flying.\nIII — Put a +1/+1 " +
                "counter on each of up to two target creatures."),
            Card("Loyal Apprentice", "{1}{R}", "Creature — Human Artificer",
                "Haste\nLieutenant — At the beginning of combat on your turn, if you control your commander, create a 1/1 colorless Thopter artifact creature token " +
                "with flying. That token gains haste until end of turn.", "2", "1"),
            Card("Loyal Retainers", "{2}{W}", "Creature — Human Advisor",
                "Sacrifice this creature: Return target legendary creature card from your graveyard to the battlefield. Activate only during your turn, before " +
                "attackers are declared.", "1", "1"),
            Card("Lullmage Mentor", "{1}{U}{U}", "Creature — Merfolk Wizard",
                "Whenever a spell or ability you control counters a spell, you may create a 1/1 blue Merfolk creature token.\nTap seven untapped Merfolk you " +
                "control: Counter target spell.", "2", "2"),
            Card("Lunar Insight", "{2}{U}", "Sorcery",
                "Draw a card for each different mana value among nonland permanents you control."),
            Card("Lupine Prototype", "{2}", "Artifact Creature — Wolf Construct",
                "This creature can't attack or block unless a player has no cards in hand.", "5", "5"),
            Card("Lure", "{1}{G}{G}", "Enchantment — Aura",
                "Enchant creature\nAll creatures able to block enchanted creature do so."),
            Card("Lurrus of the Dream-Den", "{1}{W/B}{W/B}", "Legendary Creature — Cat Nightmare",
                "Companion — Each permanent card in your starting deck has mana value 2 or less. (If this card is your chosen companion, you may put it into your " +
                "hand from outside the game for {3} as a sorcery.)\nLifelink\nOnce during each of your turns, you may cast a permanent spell with mana value 2 or " +
                "less from your graveyard.", "3", "2"),
            Card("Mabel, Heir to Cragflame", "{1}{R}{W}", "Legendary Creature — Mouse Soldier",
                "Other Mice you control get +1/+1.\nWhen Mabel enters, create Cragflame, a legendary colorless Equipment artifact token with \"Equipped " +
                "creature gets +1/+1 and has vigilance, trample, and haste\" and equip {2}.", "3", "3"),
            Card("Machine God's Effigy", "{4}", "Artifact",
                "You may have this artifact enter as a copy of any creature on the battlefield, except it's an artifact and it has \"{T}: Add {U}.\" (It's not a " +
                "creature.)\n{T}: Add {U}."),
            Card("Machinist's Arsenal", "{4}{W}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +2/+2 for " +
                "each artifact you control and is an Artificer in addition to its other types.\nMachina — Equip {4} ({4}: Attach to target creature you control. " +
                "Equip only as a sorcery.)"),
            Card("Maddening Cacophony", "{1}{U}", "Sorcery",
                "Kicker {3}{U}\nEach opponent mills eight cards. If this spell was kicked, instead each opponent mills half their library, rounded up."),
            Card("Maelstrom Nexus", "{W}{U}{B}{R}{G}", "Enchantment",
                "The first spell you cast each turn has cascade. (When you cast your first spell, exile cards from the top of your library until you exile a " +
                "nonland card that costs less. You may cast it without paying its mana cost. Put the exiled cards on the bottom in a random order.)"),
            Card("Maelstrom Pulse", "{1}{B}{G}", "Sorcery",
                "Destroy target nonland permanent and all other permanents with the same name as that permanent."),
            Card("Maelstrom of the Spirit Dragon", "", "Land",
                "{T}: Add {C}.\n{T}: Add one mana of any color. Spend this mana only to cast a Dragon spell or an Omen spell.\n{4}, {T}, Sacrifice this land: " +
                "Search your library for a Dragon card, reveal it, put it into your hand, then shuffle."),
            Card("Maester Seymour", "{2}{G}", "Legendary Creature — Human Elf Cleric",
                "At the beginning of combat on your turn, put a number of +1/+1 counters equal to Maester Seymour's power on another target creature you " +
                "control.\n{3}{G}{G}: Monstrosity X, where X is the number of counters among creatures you control. (If this creature isn't monstrous, put X +1/+1 " +
                "counters on it and it becomes monstrous.)", "1", "3"),
            Card("Maestros Charm", "{U}{B}{R}", "Instant",
                "Choose one —\n• Look at the top five cards of your library. Put one of those cards into your hand and the rest into your graveyard.\n• Each " +
                "opponent loses 3 life and you gain 3 life.\n• Maestros Charm deals 5 damage to target creature or planeswalker."),
            Card("Mage Slayer", "{1}{R}{G}", "Artifact — Equipment",
                "Whenever equipped creature attacks, it deals damage equal to its power to the player or planeswalker it's attacking.\nEquip {3}"),
            Card("Magewright's Stone", "{2}", "Artifact",
                "{1}, {T}: Untap target creature that has an activated ability with {T} in its cost."),
            Card("Magister Sphinx", "{4}{W}{U}{B}", "Artifact Creature — Sphinx",
                "Flying\nWhen this creature enters, target player's life total becomes 10.", "5", "5"),
            Card("Magister of Worth", "{4}{W}{B}", "Creature — Angel",
                "Flying\nWill of the council — When this creature enters, starting with you, each player votes for grace or condemnation. If grace gets more " +
                "votes, each player returns each creature card from their graveyard to the battlefield. If condemnation gets more votes or the vote is tied, " +
                "destroy all creatures other than this creature.", "4", "4"),
            Card("Magma Opus", "{6}{U}{R}", "Instant",
                "Magma Opus deals 4 damage divided as you choose among any number of targets. Tap two target permanents. Create a 4/4 blue and red Elemental " +
                "creature token. Draw two cards.\n{U/R}{U/R}, Discard this card: Create a Treasure token."),
            Card("Magmaquake", "{X}{R}{R}", "Instant",
                "Magmaquake deals X damage to each creature without flying and each planeswalker."),
            Card("Magmatic Galleon", "{3}{R}{R}", "Artifact — Vehicle",
                "When this Vehicle enters, it deals 5 damage to target creature an opponent controls.\nWhenever one or more creatures your opponents " +
                "control are dealt excess noncombat damage, create a Treasure token.\nCrew 2", "5", "5"),
            Card("Magnetic Theft", "{R}", "Instant",
                "Attach target Equipment to target creature. (Control of the Equipment doesn't change.)"),
            Card("Magnus the Red", "{3}{U}{R}", "Legendary Creature — Demon Primarch",
                "Flying\nUnearthly Power — Instant and sorcery spells you cast cost {1} less to cast for each creature token you control.\nBlade of Magnus — " +
                "Whenever Magnus the Red deals combat damage to a player, create a 3/3 red Spawn creature token.", "4", "5"),
            Card("Magus of the Vineyard", "{G}", "Creature — Human Wizard",
                "At the beginning of each player's first main phase, that player adds {G}{G}.", "1", "1"),
            Card("Majestic Genesis", "{6}{G}{G}", "Sorcery",
                "Reveal the top X cards of your library, where X is the greatest mana value of a commander you own on the battlefield or in the command zone. You " +
                "may put any number of permanent cards from among them onto the battlefield. Put the rest on the bottom of your library in a random order."),
            Card("Make Your Own Luck", "{3}{G}{U}", "Sorcery",
                "Look at the top three cards of your library. You may exile a nonland card from among them. If you do, it becomes plotted. Put the rest into your " +
                "hand. (You may cast it as a sorcery on a later turn without paying its mana cost.)"),
            Card("Malcolm, Keen-Eyed Navigator", "{2}{U}", "Legendary Creature — Siren Pirate",
                "Flying\nWhenever one or more Pirates you control deal damage to your opponents, you create a Treasure token for each opponent dealt damage. (It's " +
                "an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")\nPartner (You can have two commanders if both have partner.)", "2", "2"),
            Card("Malignus", "{3}{R}{R}", "Creature — Elemental Spirit",
                "Malignus's power and toughness are each equal to half the highest life total among your opponents, rounded up.\nDamage that would be dealt by " +
                "this creature can't be prevented.", "*", "*"),
            Card("Mana Bloom", "{X}{G}", "Enchantment",
                "This enchantment enters with X charge counters on it.\nRemove a charge counter from this enchantment: Add one mana of any color. Activate only " +
                "once each turn.\nAt the beginning of your upkeep, if this enchantment has no charge counters on it, return it to its owner's hand."),
            Card("Mana Cannons", "{2}{R}", "Enchantment",
                "Whenever you cast a multicolored spell, this enchantment deals X damage to any target, where X is the number of colors that spell is."),
            Card("Mana Drain", "{U}{U}", "Instant",
                "Counter target spell. At the beginning of your next main phase, add an amount of {C} equal to that spell's mana value."),
            Card("Mana Geyser", "{3}{R}{R}", "Sorcery",
                "Add {R} for each tapped land your opponents control."),
            Card("Mana Vault", "{1}", "Artifact",
                "This artifact doesn't untap during your untap step.\nAt the beginning of your upkeep, you may pay {4}. If you do, untap this artifact.\nAt the " +
                "beginning of your draw step, if this artifact is tapped, it deals 1 damage to you.\n{T}: Add {C}{C}{C}."),
            Card("Manabarbs", "{3}{R}", "Enchantment",
                "Whenever a player taps a land for mana, this enchantment deals 1 damage to that player."),
            Card("Manaform Hellkite", "{2}{R}{R}", "Creature — Dragon",
                "Flying\nWhenever you cast a noncreature spell, create an X/X red Dragon Illusion creature token with flying and haste, where X is the amount of " +
                "mana spent to cast that spell. Exile that token at the beginning of the next end step.", "4", "4"),
            Card("Mandate of Abaddon", "{3}{B}", "Sorcery",
                "Choose target creature you control. Destroy all creatures with power less than that creature's power."),
            Card("Mandate of Peace", "{1}{W}", "Instant",
                "Cast this spell only during combat.\nYour opponents can't cast spells this turn.\nEnd the combat phase. (Remove all attackers and " +
                "blockers from combat. Exile all spells and abilities from the stack, including this spell.)"),
            Card("Mangara, the Diplomat", "{3}{W}", "Legendary Creature — Human Cleric",
                "Lifelink\nWhenever an opponent attacks with creatures, if two or more of those creatures are attacking you and/or planeswalkers you control, draw " +
                "a card.\nWhenever an opponent casts their second spell each turn, draw a card.", "2", "4"),
            Card("Mantle of the Ancients", "{3}{W}{W}", "Enchantment — Aura",
                "Enchant creature you control\nWhen this Aura enters, return any number of target Aura and/or Equipment cards from your graveyard to the " +
                "battlefield attached to enchanted creature.\nEnchanted creature gets +1/+1 for each Aura and Equipment attached to it."),
            Card("Maralen of the Mornsong", "{1}{B}{B}", "Legendary Creature — Elf Wizard",
                "Players can't draw cards.\nAt the beginning of each player's draw step, that player loses 3 life, searches their library for a card, puts it into " +
                "their hand, then shuffles.", "2", "3"),
            Card("Marauding Raptor", "{1}{R}", "Creature — Dinosaur",
                "Creature spells you cast cost {1} less to cast.\nWhenever another creature you control enters, this creature deals 2 damage to it. If a Dinosaur " +
                "is dealt damage this way, this creature gets +2/+0 until end of turn.", "2", "3"),
            Card("March of Otherworldly Light", "{X}{W}", "Instant",
                "As an additional cost to cast this spell, you may exile any number of white cards from your hand. This spell costs {2} less to cast for each card " +
                "exiled this way.\nExile target artifact, creature, or enchantment with mana value X or less."),
            Card("March of Progress", "{2}{U}", "Sorcery",
                "Choose target artifact creature you control. For each creature chosen this way, create a token that's a copy of it.\nOverload {6}{U} (You may " +
                "cast this spell for its overload cost. If you do, change its text by replacing all instances of \"target\" with \"each.\")"),
            Card("March of Reckless Joy", "{X}{R}", "Instant",
                "As an additional cost to cast this spell, you may exile any number of red cards from your hand. This spell costs {2} less to cast for each card " +
                "exiled this way.\nExile the top X cards of your library. You may play up to two of those cards until the end of your next turn."),
            Card("March of Swirling Mist", "{X}{U}", "Instant",
                "As an additional cost to cast this spell, you may exile any number of blue cards from your hand. This spell costs {2} less to cast for each card " +
                "exiled this way.\nUp to X target creatures phase out. (While they're phased out, they're treated as though they don't exist. Each one phases in " +
                "before its controller untaps during their next untap step.)"),
            Card("March of Wretched Sorrow", "{X}{B}", "Instant",
                "As an additional cost to cast this spell, you may exile any number of black cards from your hand. This spell costs {2} less to cast for each card " +
                "exiled this way.\nMarch of Wretched Sorrow deals X damage to target creature or planeswalker and you gain X life."),
            Card("March of the Machines", "{3}{U}", "Enchantment",
                "Each noncreature artifact is an artifact creature with power and toughness each equal to its mana value. (Equipment that's a creature can't " +
                "equip a creature.)"),
            Card("March of the World Ooze", "{3}{G}{G}{G}", "Enchantment",
                "Creatures you control have base power and toughness 6/6 and are Oozes in addition to their other types.\nWhenever an opponent casts a " +
                "spell, if it's not their turn, you create a 3/3 green Elephant creature token."),
            Card("Marina Vendrell's Grimoire", "{5}{U}", "Legendary Artifact — Book",
                "When Marina Vendrell's Grimoire enters, if you cast it, draw five cards.\nYou have no maximum hand size and don't lose the game for " +
                "having 0 or less life.\nWhenever you gain life, draw that many cards.\nWhenever you lose life, discard that many cards. Then if you have " +
                "no cards in hand, you lose the game."),
            Card("Marionette Apprentice", "{1}{B}", "Creature — Human Artificer",
                "Fabricate 1 (When this creature enters, put a +1/+1 counter on it or create a 1/1 colorless Servo artifact creature token.)\nWhenever another " +
                "creature or artifact you control is put into a graveyard from the battlefield, each opponent loses 1 life.", "1", "2"),
            Card("Marisi, Breaker of the Coil", "{1}{R}{G}{W}", "Legendary Creature — Cat Warrior",
                "Your opponents can't cast spells during combat.\nWhenever a creature you control deals combat damage to a player, goad each creature that player " +
                "controls. (Until your next turn, those creatures attack each combat if able and attack a player other than you if able.)", "5", "4"),
            Card("Markov Baron", "{2}{B}", "Creature — Vampire Noble",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nLifelink\nOther Vampires you control get +1/+1.\nMadness {2}{B} (If you discard this card, discard it into exile. When you do, cast it " +
                "for its madness cost or put it into your graveyard.)", "2", "2"),
            Card("Marshal's Anthem", "{2}{W}{W}", "Enchantment",
                "Multikicker {1}{W} (You may pay an additional {1}{W} any number of times as you cast this spell.)\nCreatures you control get +1/+1.\nWhen this " +
                "enchantment enters, return up to X target creature cards from your graveyard to the battlefield, where X is the number of times this enchantment " +
                "was kicked."),
            Card("Marshals' Pathcruiser", "{3}", "Artifact — Vehicle",
                "When this Vehicle enters, search your library for a basic land card, reveal it, put it into your hand, then shuffle.\nExhaust — " +
                "{W}{U}{B}{R}{G}: This Vehicle becomes an artifact creature. Put two +1/+1 counters on it. (Activate each exhaust ability only once.)\nCrew 5", "6", "5"),
            Card("Martha Jones", "{2}{U}", "Legendary Creature — Human Cleric",
                "Woman Who Walked the Earth — When Martha Jones enters, investigate. (Create a Clue token. It's an artifact with \"{2}, Sacrifice this token: Draw " +
                "a card.\")\nWhenever you sacrifice a Clue, Martha Jones and up to one other target creature can't be blocked this turn.\nDoctor's companion (You " +
                "can have two commanders if the other is the Doctor.)", "3", "2"),
            Card("Martial Impetus", "{2}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +1/+1 and is goaded. (It attacks each combat if able and attacks a player other than you if " +
                "able.)\nWhenever enchanted creature attacks, each other creature that's attacking one of your opponents gets +1/+1 until end of turn."),
            Card("Martyr's Cause", "{2}{W}", "Enchantment",
                "Sacrifice a creature: The next time a source of your choice would deal damage to any target this turn, prevent that damage."),
            Card("Marvin, Murderous Mimic", "{2}", "Legendary Artifact Creature — Toy",
                "Marvin has all activated abilities of creatures you control that don't have the same name as this creature.", "2", "2"),
            Card("Marvo, Deep Operative", "{3}{U}{B}", "Legendary Creature — Octopus Rogue",
                "Whenever Marvo attacks, clash with defending player. (Each clashing player reveals the top card of their library, then puts that card on " +
                "their choice of the top or bottom. A player wins if their card had a greater mana value.)\nWhenever you win a clash, draw a card. Then " +
                "you may cast a spell from your hand with mana value 8 or less without paying its mana cost.", "1", "8"),
            Card("Mask of Griselbrand", "{1}{B}{B}", "Legendary Artifact — Equipment",
                "Equipped creature has flying and lifelink.\nWhenever equipped creature dies, you may pay X life, where X is its power. If you do, draw X " +
                "cards.\nEquip {3}"),
            Card("Mass Diminish", "{1}{U}", "Sorcery",
                "Until your next turn, creatures target player controls have base power and toughness 1/1.\nFlashback {3}{U} (You may cast this card from your " +
                "graveyard for its flashback cost. Then exile it.)"),
            Card("Mass Polymorph", "{5}{U}", "Sorcery",
                "Exile all creatures you control, then reveal cards from the top of your library until you reveal that many creature cards. Put all creature cards " +
                "revealed this way onto the battlefield, then shuffle the rest of the revealed cards into your library."),
            Card("Massacre Girl", "{3}{B}{B}", "Legendary Creature — Human Assassin",
                "Menace\nWhen Massacre Girl enters, each other creature gets -1/-1 until end of turn. Whenever a creature dies this turn, each creature other than " +
                "Massacre Girl gets -1/-1 until end of turn.", "4", "4"),
            Card("Master of Ceremonies", "{3}{W}", "Creature — Rhino Druid",
                "At the beginning of your upkeep, each opponent chooses money, friends, or secrets. For each player who chose money, you and that player each " +
                "create a Treasure token. For each player who chose friends, you and that player each create a 1/1 green and white Citizen creature token. For " +
                "each player who chose secrets, you and that player each draw a card.", "3", "4"),
            Card("Master of Dark Rites", "{B}", "Creature — Vampire Cleric",
                "{T}, Sacrifice another creature: Add {B}{B}{B}. Spend this mana only to cast Vampire, Cleric, and/or Demon spells.", "1", "1"),
            Card("Master of Death", "{1}{U}{B}", "Creature — Zombie Wizard",
                "When this creature enters, surveil 2. (Look at the top two cards of your library, then put any number of them into your graveyard and the rest on " +
                "top of your library in any order.)\nAt the beginning of your upkeep, if this card is in your graveyard, you may pay 1 life. If you do, return it " +
                "to your hand.", "3", "1"),
            Card("Masterful Replication", "{5}{U}", "Instant",
                "Choose one —\n• Create two 3/3 colorless Golem artifact creature tokens.\n• Choose target artifact you control. Each other artifact you control " +
                "becomes a copy of that artifact until end of turn."),
            Card("Mastermind Plum", "{2}{B}", "Legendary Creature — Human Wizard",
                "Whenever Mastermind Plum attacks, exile up to one target card from a graveyard. If an artifact card was exiled this way, create a Treasure token. " +
                "(It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")\nWhenever you cast a spell, if mana from a Treasure was spent " +
                "to cast it, you draw a card and you lose 1 life.", "2", "2"),
            Card("Mathemagics", "{X}{X}{U}{U}", "Sorcery",
                "Target player draws 2ˣ cards. (2⁰ = 1, 2¹ = 2, 2² = 4, 2³ = 8, 2⁴ = 16, 2⁵ = 32, and so on.)"),
            Card("Matter Reshaper", "{2}{C}", "Creature — Eldrazi",
                "({C} represents colorless mana.)\nWhen this creature dies, reveal the top card of your library. You may put that card onto the battlefield if " +
                "it's a permanent card with mana value 3 or less. Otherwise, put that card into your hand.", "3", "2"),
            Card("Mawloc", "{X}{R}{G}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nTerror from the Deep — When this " +
                "creature enters, it fights up to one target creature an opponent controls. If that creature would die this turn, exile it instead.", "2", "2"),
            Card("Maze of Ith", "", "Land",
                "{T}: Untap target attacking creature. Prevent all combat damage that would be dealt to and dealt by that creature this turn."),
            Card("Meathook Massacre II", "{X}{X}{B}{B}{B}{B}", "Legendary Enchantment",
                "When Meathook Massacre II enters, each player sacrifices X creatures of their choice.\nWhenever a creature you control dies, you may pay 3 life. " +
                "If you do, return that card under your control with a finality counter on it.\nWhenever a creature an opponent controls dies, they may pay 3 " +
                "life. If they don't, return that card under your control with a finality counter on it."),
            Card("Mech Hangar", "", "Land",
                "{T}: Add {C}.\n{T}: Add one mana of any color. Spend this mana only to cast a Pilot or Vehicle spell.\n{3}, {T}: Target Vehicle becomes an " +
                "artifact creature until end of turn."),
            Card("Meditate", "{2}{U}", "Instant",
                "Draw four cards. You skip your next turn."),
            Card("Medomai the Ageless", "{4}{W}{U}", "Legendary Creature — Sphinx",
                "Flying\nWhenever Medomai deals combat damage to a player, take an extra turn after this one.\nMedomai can't attack during extra turns.", "4", "4"),
            Card("Megaton's Fate", "{5}{R}", "Sorcery",
                "Choose one —\n• Disarm — Destroy target artifact. Create four Treasure tokens.\n• Detonate — Megaton's Fate deals 8 damage to each creature. Each " +
                "player gets four rad counters."),
            Card("Melira, Sylvok Outcast", "{1}{G}", "Legendary Creature — Human Scout",
                "You can't get poison counters.\nCreatures you control can't have -1/-1 counters put on them.\nCreatures your opponents control lose infect.", "2", "2"),
            Card("Memorial Vault", "{3}{R}", "Artifact",
                "{T}, Sacrifice another artifact: Exile the top X cards of your library, where X is one plus the mana value of the sacrificed artifact. You " +
                "may play those cards this turn."),
            Card("Memory Deluge", "{2}{U}{U}", "Instant",
                "Look at the top X cards of your library, where X is the amount of mana spent to cast this spell. Put two of them into your hand and the rest on " +
                "the bottom of your library in a random order.\nFlashback {5}{U}{U} (You may cast this card from your graveyard for its flashback cost. Then exile " +
                "it.)"),
            Card("Memory Lapse", "{1}{U}", "Instant",
                "Counter target spell. If that spell is countered this way, put it on top of its owner's library instead of into that player's graveyard."),
            Card("Memory Plunder", "{U/B}{U/B}{U/B}{U/B}", "Instant",
                "You may cast target instant or sorcery card from an opponent's graveyard without paying its mana cost."),
            Card("Mendicant Core, Guidelight", "{W}{U}", "Legendary Artifact Creature — Robot",
                "Mendicant Core's power is equal to the number of artifacts you control.\nStart your engines! (If you have no speed, it starts at 1. It " +
                "increases once on each of your turns when an opponent loses life. Max speed is 4.)\nMax speed — Whenever you cast an artifact spell, you " +
                "may pay {1}. If you do, copy it. (The copy becomes a token.)", "*", "3"),
            Card("Merchant Raiders", "{3}{U}", "Creature — Human Pirate",
                "Whenever this creature or another Pirate you control enters, tap up to one target creature. That creature doesn't untap during its " +
                "controller's untap step for as long as you control this creature.", "2", "4"),
            Card("Mercurial Spelldancer", "{1}{U}", "Creature — Phyrexian Rogue",
                "This creature can't be blocked.\nWhenever you cast a noncreature spell, put an oil counter on this creature.\nWhenever this creature deals combat " +
                "damage to a player, you may remove two oil counters from it. If you do, when you next cast an instant or sorcery spell this turn, copy that " +
                "spell. You may choose new targets for the copy.", "2", "1"),
            Card("Meren of Clan Nel Toth", "{2}{B}{G}", "Legendary Creature — Human Shaman",
                "Whenever another creature you control dies, you get an experience counter.\nAt the beginning of your end step, choose target creature card in " +
                "your graveyard. If that card's mana value is less than or equal to the number of experience counters you have, return it to the battlefield. " +
                "Otherwise, put it into your hand.", "3", "4"),
            Card("Merfolk Cave-Diver", "{2}{U}", "Creature — Merfolk Scout",
                "Whenever a creature you control explores, this creature gets +1/+0 until end of turn and can't be blocked this turn.", "2", "4"),
            Card("Merfolk Windrobber", "{U}", "Creature — Merfolk Rogue",
                "Flying\nWhenever this creature deals combat damage to a player, that player mills a card. (They put the top card of their library into their " +
                "graveyard.)\nSacrifice this creature: Draw a card. Activate only if an opponent has eight or more cards in their graveyard.", "1", "1"),
            Card("Merry, Esquire of Rohan", "{R}{W}", "Legendary Creature — Halfling Knight",
                "Haste\nMerry has first strike as long as it's equipped.\nWhenever you attack with Merry and another legendary creature, draw a card.", "2", "2"),
            Card("Merry, Warden of Isengard", "{1}{G}{W}", "Legendary Creature — Halfling Advisor",
                "Partner with Pippin, Warden of Isengard (When this creature enters, target player may put Pippin into their hand from their library, then " +
                "shuffle.)\nWhenever one or more artifacts you control enter, create a 1/1 white Soldier creature token with lifelink. This ability triggers only " +
                "once each turn.", "1", "4"),
            Card("Metalwork Colossus", "{11}", "Artifact Creature — Construct",
                "This spell costs {X} less to cast, where X is the total mana value of noncreature artifacts you control.\nSacrifice two artifacts: Return this " +
                "card from your graveyard to your hand.", "10", "10"),
            Card("Michelangelo, Mutant BFF", "{2}{G}{G}", "Legendary Creature — Mutant Ninja Turtle",
                "Each creature you control with a counter on it can't be blocked by more than one creature.\nWhenever Michelangelo enters or attacks, create a " +
                "Mutagen token. (It's an artifact with \"{1}, {T}, Sacrifice this token: Put a +1/+1 counter on target creature. Activate only as a sorcery.\")", "4", "4"),
            Card("Michelangelo, Weirdness to 11", "{1}{G}", "Legendary Creature — Mutant Ninja Turtle",
                "When Michelangelo enters, create a Mutagen token. (It's an artifact with \"{1}, {T}, Sacrifice this token: Put a +1/+1 counter on target " +
                "creature. Activate only as a sorcery.\")\nIf one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters " +
                "are put on it instead.", "1", "1"),
            Card("Michelangelo, the Heart", "{1}{G}", "Legendary Creature — Mutant Ninja Turtle",
                "Trample\nRaid (the Fridge) — At the beginning of your second main phase, if you attacked this turn, put a +1/+1 counter on target creature and " +
                "create a Food token.\nPartner—Character select (You can have two commanders if both have this ability.)", "2", "1"),
            Card("Midnight Clock", "{2}{U}", "Artifact",
                "{T}: Add {U}.\n{2}{U}: Put an hour counter on this artifact.\nAt the beginning of each upkeep, put an hour counter on this artifact.\nWhen the " +
                "twelfth hour counter is put on this artifact, shuffle your hand and graveyard into your library, then draw seven cards. Exile this artifact."),
            Card("Midnight Pathlighter", "{2}{W}{U}", "Creature — Human Wizard",
                "Creatures you control can't be blocked except by legendary creatures.\nWhenever one or more creatures you control deal combat damage to a player, " +
                "venture into the dungeon. (Enter the first room or advance to the next room.)", "2", "3"),
            Card("Midnight Scavengers", "{4}{B}", "Creature — Human Rogue",
                "When this creature enters, you may return target creature card with mana value 3 or less from your graveyard to your hand.\n(Melds with Graf " +
                "Rats.)", "3", "3"),
            Card("Midnight Tilling", "{1}{G}", "Instant",
                "Mill four cards, then you may return a permanent card from among them to your hand. (To mill four cards, put the top four cards of your " +
                "library into your graveyard.)"),
            Card("Migratory Greathorn", "{3}{G}", "Creature — Beast",
                "Mutate {2}{G} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nWhenever this creature mutates, search your library for a basic land card, put it onto the battlefield " +
                "tapped, then shuffle.", "3", "4"),
            Card("Mikaeus, the Unhallowed", "{3}{B}{B}{B}", "Legendary Creature — Zombie Cleric",
                "Intimidate (This creature can't be blocked except by artifact creatures and/or creatures that share a color with it.)\nWhenever a Human deals " +
                "damage to you, destroy it.\nOther non-Human creatures you control get +1/+1 and have undying. (When a creature with undying dies, if it had no " +
                "+1/+1 counters on it, return it to the battlefield under its owner's control with a +1/+1 counter on it.)", "5", "5"),
            Card("Minas Morgul, Dark Fortress", "", "Legendary Land",
                "Minas Morgul enters tapped.\n{T}: Add {B}.\n{3}{B}, {T}: Put a shadow counter on target creature. For as long as that creature has a shadow " +
                "counter on it, it's a Wraith in addition to its other types. (A creature with shadow can block or be blocked by only creatures with shadow.)"),
            Card("Minas Tirith", "", "Legendary Land",
                "Minas Tirith enters tapped unless you control a legendary creature.\n{T}: Add {W}.\n{1}{W}, {T}: Draw a card. Activate only if you attacked with " +
                "two or more creatures this turn."),
            Card("Mind into Matter", "{X}{G}{U}", "Sorcery",
                "Draw X cards. Then you may put a permanent card with mana value X or less from your hand onto the battlefield tapped."),
            Card("Mind's Dilation", "{5}{U}{U}", "Enchantment",
                "Whenever an opponent casts their first spell each turn, that player exiles the top card of their library. If it's a nonland card, you may cast it " +
                "without paying its mana cost."),
            Card("Mindbreak Trap", "{2}{U}{U}", "Instant — Trap",
                "If an opponent cast three or more spells this turn, you may pay {0} rather than pay this spell's mana cost.\nExile any number of target spells."),
            Card("Mindleecher", "{4}{B}{B}", "Creature — Nightmare",
                "Mutate {4}{B} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nFlying\nWhenever this creature mutates, exile the top card of each opponent's library face down. You " +
                "may look at and play those cards for as long as they remain exiled.", "5", "5"),
            Card("Mindsplice Apparatus", "{3}{U}", "Artifact",
                "Flash\nAt the beginning of your upkeep, put an oil counter on this artifact.\nInstant and sorcery spells you cast cost {1} less to cast for each " +
                "oil counter on this artifact."),
            Card("Mines of Moria", "", "Legendary Land",
                "Mines of Moria enters tapped unless you control a legendary creature.\n{T}: Add {R}.\n{3}{R}, {T}, Exile three cards from your graveyard: Create " +
                "two Treasure tokens."),
            Card("Minimus Containment", "{2}{W}", "Enchantment — Aura",
                "Enchant nonland permanent\nEnchanted permanent is a Treasure artifact with \"{T}, Sacrifice this artifact: Add one mana of any color,\" and it " +
                "loses all other abilities. (If it was a creature, it's no longer a creature.)"),
            Card("Minion of the Mighty", "{R}", "Creature — Kobold",
                "Menace\nPack tactics — Whenever this creature attacks, if you attacked with creatures with total power 6 or greater this combat, you may put a " +
                "Dragon creature card from your hand onto the battlefield tapped and attacking.", "0", "1"),
            Card("Minn, Wily Illusionist", "{1}{U}{U}", "Legendary Creature — Gnome Wizard",
                "Whenever you draw your second card each turn, create a 1/1 blue Illusion creature token with \"This token gets +1/+0 for each other Illusion you " +
                "control.\"\nWhenever an Illusion you control dies, you may put a permanent card with mana value less than or equal to that creature's power from " +
                "your hand onto the battlefield.", "1", "3"),
            Card("Minsc & Boo, Timeless Heroes", "{2}{R}{G}", "Legendary Planeswalker — Minsc",
                "When Minsc & Boo enters and at the beginning of your upkeep, you may create Boo, a legendary 1/1 red Hamster creature token with trample and " +
                "haste.\n+1: Put three +1/+1 counters on up to one target creature with trample or haste.\n−2: Sacrifice a creature. When you do, Minsc & Boo " +
                "deals X damage to any target, where X is that creature's power. If the sacrificed creature was a Hamster, draw X cards.\nMinsc & Boo, Timeless " +
                "Heroes can be your commander.", loyalty: 3),
            Card("Minthara, Merciless Soul", "{2}{W}{B}", "Legendary Creature — Elf Cleric",
                "Minthara has ward {X}, where X is the number of experience counters you have.\nAt the beginning of your end step, if a permanent you controlled " +
                "left the battlefield this turn, you get an experience counter.\nCreatures you control get +1/+0 for each experience counter you have.", "2", "2"),
            Card("Mirage Mirror", "{3}", "Artifact",
                "{2}: This artifact becomes a copy of target artifact, creature, enchantment, or land until end of turn."),
            Card("Mirage Mockery", "{2}{U}", "Sorcery",
                "Choose one —\n• Create a token that's a copy of target artifact creature you control.\n• Create a token that's a copy of target nonartifact " +
                "creature you control.\nEntwine {2}{U} (Choose both if you pay the entwine cost.)"),
            Card("Mirari's Wake", "{3}{G}{W}", "Enchantment",
                "Creatures you control get +1/+1.\nWhenever you tap a land for mana, add one mana of any type that land produced."),
            Card("Mirelurk Queen", "{4}{U}", "Creature — Crab Mutant",
                "Vigilance\nWhen this creature enters, target player gets two rad counters.\nWhenever one or more nonland cards are milled, draw a card, then put " +
                "a +1/+1 counter on this creature. This ability triggers only once each turn.", "4", "4"),
            Card("Mirkwood Bats", "{3}{B}", "Creature — Bat",
                "Flying\nWhenever you create or sacrifice a token, each opponent loses 1 life.", "2", "3"),
            Card("Mirri, Weatherlight Duelist", "{1}{G}{W}", "Legendary Creature — Cat Warrior",
                "First strike\nWhenever Mirri attacks, each opponent can't block with more than one creature this combat.\nAs long as Mirri is tapped, no more " +
                "than one creature can attack you each combat.", "3", "2"),
            Card("Mirrodin Besieged", "{2}{U}", "Enchantment",
                "As this enchantment enters, choose Mirran or Phyrexian.\n• Mirran — Whenever you cast an artifact spell, create a 1/1 colorless Myr artifact " +
                "creature token.\n• Phyrexian — At the beginning of your end step, draw a card, then discard a card. Then if there are fifteen or more artifact " +
                "cards in your graveyard, target opponent loses the game."),
            Card("Mirror Gallery", "{5}", "Artifact",
                "The \"legend rule\" doesn't apply."),
            Card("Mirror March", "{5}{R}", "Enchantment",
                "Whenever a nontoken creature you control enters, flip a coin until you lose a flip. For each flip you won, create a token that's a copy of that " +
                "creature. Those tokens gain haste. Exile them at the beginning of the next end step."),
            Card("Mirrorform", "{4}{U}{U}", "Instant",
                "Each nonland permanent you control becomes a copy of target non-Aura permanent."),
            Card("Mishra's Command", "{X}{R}", "Sorcery",
                "Choose two —\n• Choose target player. They may discard up to X cards. Then they draw a card for each card discarded this way.\n• This " +
                "spell deals X damage to target creature.\n• This spell deals X damage to target planeswalker.\n• Target creature gets +X/+0 and gains " +
                "haste until end of turn."),
            Card("Mishra, Claimed by Gix", "{2}{B}{R}", "Legendary Creature — Phyrexian Human Artificer",
                "Whenever you attack, each opponent loses X life and you gain X life, where X is the number of attacking creatures. If Mishra, Claimed by Gix and " +
                "a creature named Phyrexian Dragon Engine are attacking, and you both own and control them, exile them, then meld them into Mishra, Lost to " +
                "Phyrexia. It enters tapped and attacking.", "3", "5"),
            Card("Mishra, Tamer of Mak Fawa", "{3}{B}{R}", "Legendary Creature — Human Artificer",
                "Permanents you control have \"Ward—Sacrifice a permanent.\"\nEach artifact card in your graveyard has unearth {1}{B}{R}. ({1}{B}{R}: Return the " +
                "card from your graveyard to the battlefield. It gains haste. Exile it at the beginning of the next end step or if it would leave the battlefield. " +
                "Unearth only as a sorcery.)", "4", "4"),
            Card("Mistbreath Elder", "{G}", "Creature — Frog Warrior",
                "At the beginning of your upkeep, return another creature you control to its owner's hand. If you do, put a +1/+1 counter on this " +
                "creature. Otherwise, you may return this creature to its owner's hand.", "2", "2"),
            Card("Mister Gutsy", "{2}", "Artifact Creature — Robot Soldier",
                "Whenever you cast an Aura or Equipment spell, put a +1/+1 counter on this creature.\nWhen this creature dies, create X Junk tokens, where X is " +
                "the number of +1/+1 counters on it. (They're artifacts with \"{T}, Sacrifice this token: Exile the top card of your library. You may play that " +
                "card this turn. Activate only as a sorcery.\")", "1", "1"),
            Card("Mister Negative", "{5}{W}{B}", "Legendary Creature — Human Villain",
                "Vigilance, lifelink\nDarkforce Inversion — When Mister Negative enters, you may exchange life totals with target opponent. If you lost " +
                "life this way, draw that many cards.", "5", "5"),
            Card("Misthollow Griffin", "{2}{U}{U}", "Creature — Griffin",
                "Flying\nYou may cast this card from exile.", "3", "3"),
            Card("Mistrise Village", "", "Land",
                "This land enters tapped unless you control a Mountain or a Forest.\n{T}: Add {U}.\n{U}, {T}: The next spell you cast this turn can't be countered."),
            Card("Mists of Lórien", "{2}{U}", "Sorcery",
                "Replicate {U} (When you cast this spell, copy it for each time you paid its replicate cost. You may choose new targets for the " +
                "copies.)\nReturn target nonland permanent and each other nonland permanent with the same mana value as that permanent to their owners' " +
                "hands."),
            Card("Mithril Coat", "{3}", "Legendary Artifact — Equipment",
                "Flash\nIndestructible\nWhen Mithril Coat enters, attach it to target legendary creature you control.\nEquipped creature has " +
                "indestructible.\nEquip {3}"),
            Card("Mitotic Slime", "{4}{G}", "Creature — Ooze",
                "When this creature dies, create two 2/2 green Ooze creature tokens. They have \"When this token dies, create two 1/1 green Ooze creature tokens.\"", "4", "4"),
            Card("Mizzix of the Izmagnus", "{2}{U}{R}", "Legendary Creature — Goblin Wizard",
                "Whenever you cast an instant or sorcery spell with mana value greater than the number of experience counters you have, you get an experience " +
                "counter.\nInstant and sorcery spells you cast cost {1} less to cast for each experience counter you have.", "2", "2"),
            Card("Mizzix's Mastery", "{3}{R}", "Sorcery",
                "Exile target card that's an instant or sorcery from your graveyard. For each card exiled this way, copy it, and you may cast the copy without " +
                "paying its mana cost. Exile Mizzix's Mastery.\nOverload {5}{R}{R}{R} (You may cast this spell for its overload cost. If you do, change \"target\" " +
                "in its text to \"each.\")"),
            Card("Mjölnir, Storm Hammer", "{4}", "Legendary Artifact — Equipment",
                "When Mjölnir enters, attach it to target legendary creature you control.\nWhenever equipped creature attacks, tap target creature defending " +
                "player controls and put a stun counter on it. Then Mjölnir deals damage to each opponent equal to the number of tapped creatures that opponent " +
                "controls.\nEquip {4}"),
            Card("Mm'menon, the Right Hand", "{3}{U}{U}", "Legendary Creature — Jellyfish Advisor",
                "Flying\nYou may look at the top card of your library any time.\nYou may cast artifact spells from the top of your library.\nArtifacts you control " +
                "have \"{T}: Add {U}. Spend this mana only to cast a spell from anywhere other than your hand.\"", "3", "4"),
            Card("Mnemonic Betrayal", "{1}{U}{B}", "Sorcery",
                "Exile all opponents' graveyards. You may cast spells from among those cards this turn, and mana of any type can be spent to cast them. At the " +
                "beginning of the next end step, if any of those cards remain exiled, return them to their owners' graveyards.\nExile Mnemonic Betrayal."),
            Card("Mobilizer Mech", "{1}{U}", "Artifact — Vehicle",
                "Flying\nWhenever this Vehicle becomes crewed, up to one other target Vehicle you control becomes an artifact creature until end of turn.\nCrew 3 " +
                "(Tap any number of creatures you control with total power 3 or more: This Vehicle becomes an artifact creature until end of turn.)", "3", "4"),
            Card("Mocking Doppelganger", "{3}{U}", "Creature — Shapeshifter",
                "Flash\nYou may have this creature enter as a copy of a creature an opponent controls, except it has \"Other creatures with the same name as this " +
                "creature are goaded.\" (They attack each combat if able and attack a player other than you if able.)", "0", "0"),
            Card("Mockingbird", "{X}{U}", "Creature — Bird Bard",
                "Flying\nYou may have this creature enter as a copy of any creature on the battlefield with mana value less than or equal to the amount of mana " +
                "spent to cast this creature, except it's a Bird in addition to its other types and it has flying.", "1", "1"),
            Card("Modify Memory", "{4}{U}", "Sorcery",
                "Exchange control of two target creatures controlled by different players. If you control neither creature, draw three cards."),
            Card("Mog, Moogle Warrior", "{1}{R}{W}", "Legendary Creature — Moogle Warrior",
                "Lifelink\nDance — At the beginning of your end step, each player may discard a card. Each player who discarded a card this way draws a card. If a " +
                "creature card was discarded this way, you create a 1/2 white Moogle creature token with lifelink. Then if a noncreature card was discarded this " +
                "way, put a +1/+1 counter on each Moogle you control.", "1", "2"),
            Card("Mogis, God of Slaughter", "{2}{B}{R}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to black and red is less than seven, Mogis isn't a creature.\nAt the beginning of each opponent's " +
                "upkeep, Mogis deals 2 damage to that player unless they sacrifice a creature of their choice.", "7", "5"),
            Card("Moldgraf Monstrosity", "{4}{G}{G}{G}", "Creature — Insect",
                "Trample\nWhen this creature dies, exile it, then return two creature cards at random from your graveyard to the battlefield.", "8", "8"),
            Card("Molecule Man", "{6}", "Legendary Creature — Human Villain",
                "Nonland cards in your hand have miracle {0}. (You may cast a card for its miracle cost when you draw it if it's the first card you drew this " +
                "turn.)", "5", "5"),
            Card("Molten Primordial", "{5}{R}{R}", "Creature — Avatar",
                "Haste\nWhen this creature enters, for each opponent, gain control of up to one target creature that player controls until end of turn. Untap " +
                "those creatures. They gain haste until end of turn.", "6", "4"),
            Card("Molten Slagheap", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Put a storage counter on this land.\n{1}, Remove X storage counters from this land: Add X mana in any combination of {B} " +
                "and/or {R}."),
            Card("Molten-Core Maestro", "{1}{R}", "Creature — Goblin Bard",
                "Menace\nOpus — Whenever you cast an instant or sorcery spell, put a +1/+1 counter on this creature. If five or more mana was spent to cast that " +
                "spell, add an amount of {R} equal to this creature's power.", "2", "2"),
            Card("Momentum Breaker", "{1}{B}", "Enchantment",
                "Start your engines! (If you have no speed, it starts at 1. It increases once on each of your turns when an opponent loses life. Max speed is " +
                "4.)\nWhen this enchantment enters, each opponent sacrifices a creature or Vehicle of their choice. Each opponent who can't discards a card.\n{2}, " +
                "Sacrifice this enchantment: You gain life equal to your speed."),
            Card("Monologue Tax", "{2}{W}", "Enchantment",
                "Whenever an opponent casts their second spell each turn, you create a Treasure token."),
            Card("Monstrous Rage", "{R}", "Instant",
                "Target creature gets +2/+0 until end of turn. Create a Monster Role token attached to it. (If you control another Role on it, put that one into " +
                "the graveyard. Enchanted creature gets +1/+1 and has trample.)"),
            Card("Monument to Endurance", "{3}", "Artifact",
                "Whenever you discard a card, choose one that hasn't been chosen this turn —\n• Draw a card.\n• Create a Treasure token.\n• Each opponent loses 3 " +
                "life."),
            Card("Moon-Circuit Hacker", "{1}{U}", "Enchantment Creature — Human Ninja",
                "Ninjutsu {U} ({U}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever this creature deals combat damage to a player, you may draw a card. If you do, discard a card unless this creature entered " +
                "this turn.", "2", "1"),
            Card("Moon-Vigil Adherents", "{2}{G}{G}", "Creature — Elf Druid",
                "Trample\nThis creature gets +1/+1 for each creature you control and each creature card in your graveyard.", "0", "0"),
            Card("Moonlight Hunt", "{1}{G}", "Instant",
                "Choose target creature you don't control. Each creature you control that's a Wolf or a Werewolf deals damage equal to its power to that creature."),
            Card("Moonsnare Prototype", "{U}", "Artifact",
                "{T}, Tap an untapped artifact or creature you control: Add {C}.\nChannel — {4}{U}, Discard this card: The owner of target nonland " +
                "permanent puts it on their choice of the top or bottom of their library."),
            Card("Moraug, Fury of Akoum", "{4}{R}{R}", "Legendary Creature — Minotaur Warrior",
                "Each creature you control gets +1/+0 for each time it has attacked this turn.\nLandfall — Whenever a land you control enters, if it's your main " +
                "phase, there's an additional combat phase after this phase. At the beginning of that combat, untap all creatures you control.", "6", "6"),
            Card("Morbid Opportunist", "{2}{B}", "Creature — Human Rogue",
                "Whenever one or more other creatures die, draw a card. This ability triggers only once each turn.", "1", "3"),
            Card("Morlun, Devourer of Spiders", "{X}{B}{B}", "Legendary Creature — Vampire Villain",
                "Lifelink\nMorlun enters with X +1/+1 counters on him.\nWhen Morlun enters, he deals X damage to target opponent.", "2", "1"),
            Card("Mornsong Aria", "{1}{B}{B}", "Legendary Enchantment",
                "Players can't draw cards or gain life.\nAt the beginning of each player's draw step, that player loses 3 life, searches their library for a card, " +
                "puts it into their hand, then shuffles."),
            Card("Moseo, Vein's New Dean", "{2}{B}", "Legendary Creature — Bird Skeleton Warlock",
                "Flying\nWhen Moseo enters, create a 1/1 black and green Pest creature token with \"Whenever this token attacks, you gain 1 life.\"\nInfusion — At " +
                "the beginning of your end step, if you gained life this turn, return up to one target creature card with mana value X or less from your graveyard " +
                "to the battlefield, where X is the amount of life you gained this turn.", "2", "1"),
            Card("Mossborn Hydra", "{2}{G}", "Creature — Elemental Hydra",
                "Trample (This creature can deal excess combat damage to the player or planeswalker it's attacking.)\nThis creature enters with a +1/+1 counter on " +
                "it.\nLandfall — Whenever a land you control enters, double the number of +1/+1 counters on this creature.", "0", "0"),
            Card("Mosswort Bridge", "", "Land",
                "Hideaway 4 (When this land enters, look at the top four cards of your library, exile one face down, then put the rest on the bottom in a random " +
                "order.)\nThis land enters tapped.\n{T}: Add {G}.\n{G}, {T}: You may play the exiled card without paying its mana cost if creatures you control " +
                "have total power 10 or greater."),
            Card("Mother of Runes", "{W}", "Creature — Human Cleric",
                "{T}: Target creature you control gains protection from the color of your choice until end of turn.", "1", "1"),
            Card("Mount Doom", "", "Legendary Land",
                "{T}, Pay 1 life: Add {B} or {R}.\n{1}{B}{R}, {T}: Mount Doom deals 1 damage to each opponent.\n{5}{B}{R}, {T}, Sacrifice Mount Doom and a " +
                "legendary artifact: Choose up to two creatures, then destroy the rest. Activate only as a sorcery."),
            Card("Mountain", "", "Basic Land — Mountain",
                "({T}: Add {R}.)"),
            Card("Mowu, Loyal Companion", "{3}{G}", "Legendary Creature — Dog",
                "Vigilance, trample\nIf one or more +1/+1 counters would be put on Mowu, that many plus one +1/+1 counters are put on it instead.", "3", "3"),
            Card("Mox Amber", "{0}", "Legendary Artifact",
                "{T}: Add one mana of any color among legendary creatures and planeswalkers you control."),
            Card("Mox Diamond", "{0}", "Artifact",
                "If this artifact would enter, you may discard a land card instead. If you do, put this artifact onto the battlefield. If you don't, put it into " +
                "its owner's graveyard.\n{T}: Add one mana of any color."),
            Card("Moxite Refinery", "{2}", "Artifact",
                "{2}, {T}, Remove X counters from an artifact or creature you control: Choose one. Activate only as a sorcery.\n• Put X charge counters on target " +
                "artifact.\n• Put X +1/+1 counters on target creature."),
            Card("Mr. Foxglove", "{2}{G}{W}{U}", "Legendary Creature — Fox Rogue",
                "Lifelink\nWhenever Mr. Foxglove attacks, draw cards equal to the number of cards in defending player's hand minus the number of cards in " +
                "your hand. If you didn't draw cards this way, you may put a creature card from your hand onto the battlefield.", "3", "5"),
            Card("Mu Yanling, Wind Rider", "{2}{U}{U}", "Legendary Creature — Human Wizard Pilot",
                "When Mu Yanling enters, create a 3/2 colorless Vehicle artifact token with crew 1.\nVehicles you control have flying.\nWhenever one or more " +
                "creatures you control with flying deal combat damage to a player, draw a card.", "2", "4"),
            Card("Muddle the Mixture", "{U}{U}", "Instant",
                "Counter target instant or sorcery spell.\nTransmute {1}{U}{U} ({1}{U}{U}, Discard this card: Search your library for a card with the same mana " +
                "value as this card, reveal it, put it into your hand, then shuffle. Transmute only as a sorcery.)"),
            Card("Muddle, the Ever-Changing", "{2}{U}{R}", "Legendary Creature — Elemental Otter Shapeshifter",
                "Whenever you cast an instant or sorcery spell, Muddle becomes a copy of up to one target nonlegendary creature you control until end of turn, " +
                "except it has myriad. (Whenever it attacks, for each opponent other than defending player, you may create a token copy that's tapped and " +
                "attacking that player or a planeswalker they control. Exile the tokens at end of combat.)", "3", "3"),
            Card("Muldrotha, the Gravetide", "{3}{B}{G}{U}", "Legendary Creature — Elemental Avatar",
                "During each of your turns, you may play a land and cast a permanent spell of each permanent type from your graveyard. (If a card has multiple " +
                "permanent types, choose one as you play it.)", "6", "6"),
            Card("Multiclass Baldric", "{1}", "Artifact — Equipment",
                "Equipped creature has lifelink if you control a Cleric, deathtouch if you control a Rogue, haste if you control a Warrior, and flying if " +
                "you control a Wizard.\nAs long as you have a full party, prevent all damage that would be dealt to equipped creature.\nEquip {2}"),
            Card("Multiversal Incursion", "{5}{U}{U}", "Sorcery",
                "For each nontoken creature you control, create a token that's a copy of that creature, except it isn't legendary."),
            Card("Multiversal Passage", "", "Land",
                "As this land enters, choose a basic land type. Then you may pay 2 life. If you don't, it enters tapped.\nThis land is the chosen type."),
            Card("Muraganda Petroglyphs", "{3}{G}", "Enchantment",
                "Creatures with no abilities get +2/+2."),
            Card("Muraganda Raceway", "", "Land",
                "Start your engines! (If you have no speed, it starts at 1. It increases once on each of your turns when an opponent loses life. Max speed is " +
                "4.)\n{T}: Add {C}.\nMax speed — {T}: Add {C}{C}."),
            Card("Mutagen Man, Living Ooze", "{X}{G}{G}", "Legendary Creature — Ooze Mutant",
                "Trample\nActivated abilities of artifact tokens you control cost {1} less to activate.\nWhen Mutagen Man enters, create X Mutagen tokens. " +
                "(They're artifacts with \"{1}, {T}, Sacrifice this token: Put a +1/+1 counter on target creature. Activate only as a sorcery.\")", "2", "3"),
            Card("Mutalith Vortex Beast", "{4}{U}{R}", "Creature — Mutant Beast",
                "Trample\nWarp Vortex — When this creature enters, flip a coin for each opponent you have. For each flip you win, draw a card. For each " +
                "flip you lose, this creature deals 3 damage to that player.", "6", "6"),
            Card("Mutational Advantage", "{1}{G}{U}", "Instant",
                "Permanents you control with counters on them gain hexproof and indestructible until end of turn. Prevent all damage that would be dealt to those " +
                "permanents this turn. Proliferate. (Choose any number of permanents and/or players, then give each another counter of each kind already there.)"),
            Card("Mutavault", "", "Land",
                "{T}: Add {C}.\n{1}: This land becomes a 2/2 creature with all creature types until end of turn. It's still a land."),
            Card("Mutinous Massacre", "{3}{B}{B}{R}{R}", "Sorcery",
                "Choose odd or even. Destroy each creature with mana value of the chosen quality. Then gain control of all creatures until end of turn. Untap " +
                "them. They gain haste until end of turn. (Zero is even.)"),
            Card("Muxus, Goblin Grandee", "{4}{R}{R}", "Legendary Creature — Goblin Noble",
                "When Muxus enters, reveal the top six cards of your library. Put all Goblin creature cards with mana value 5 or less from among them onto the " +
                "battlefield and the rest on the bottom of your library in a random order.\nWhenever Muxus attacks, it gets +1/+1 until end of turn for each other " +
                "Goblin you control.", "4", "4"),
            Card("Mycoloth", "{3}{G}{G}", "Creature — Fungus",
                "Devour 2 (As this creature enters, you may sacrifice any number of creatures. It enters with twice that many +1/+1 counters on it.)\nAt the " +
                "beginning of your upkeep, create a 1/1 green Saproling creature token for each +1/+1 counter on this creature.", "4", "4"),
            Card("Mycosynth Golem", "{11}", "Artifact Creature — Golem",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nArtifact creature spells you cast have affinity for " +
                "artifacts. (They cost {1} less to cast for each artifact you control.)", "4", "5"),
            Card("Myojin of Blooming Dawn", "{5}{W}{W}{W}", "Legendary Creature — Spirit",
                "Myojin of Blooming Dawn enters with an indestructible counter on it if you cast it from your hand.\nRemove an indestructible counter from Myojin " +
                "of Blooming Dawn: Create a 1/1 colorless Spirit creature token for each permanent you control.", "4", "6"),
            Card("Myojin of Cryptic Dreams", "{5}{U}{U}{U}", "Legendary Creature — Spirit",
                "Myojin of Cryptic Dreams enters with an indestructible counter on it if you cast it from your hand.\nRemove an indestructible counter from Myojin " +
                "of Cryptic Dreams: Copy target permanent spell you control three times. (The copies become tokens.)", "3", "3"),
            Card("Myojin of Roaring Blades", "{5}{R}{R}{R}", "Legendary Creature — Spirit",
                "Myojin of Roaring Blades enters with an indestructible counter on it if you cast it from your hand.\nRemove an indestructible counter from Myojin " +
                "of Roaring Blades: It deals 7 damage to each of up to three targets.", "7", "4"),
            Card("Myr Battlesphere", "{7}", "Artifact Creature — Myr Construct",
                "When this creature enters, create four 1/1 colorless Myr artifact creature tokens.\nWhenever this creature attacks, you may tap X untapped Myr " +
                "you control. If you do, this creature gets +X/+0 until end of turn and deals X damage to the player or planeswalker it's attacking.", "4", "7"),
            Card("Myr Welder", "{3}", "Artifact Creature — Myr",
                "Imprint — {T}: Exile target artifact card from a graveyard.\nThis creature has all activated abilities of all cards exiled with it.", "1", "4"),
            Card("Myriad Landscape", "", "Land",
                "This land enters tapped.\n{T}: Add {C}.\n{2}, {T}, Sacrifice this land: Search your library for up to two basic land cards that share a land type, " +
                "put them onto the battlefield tapped, then shuffle."),
            Card("Myrkul's Edict", "{1}{B}", "Sorcery",
                "Roll a d20.\n1—9 | Choose an opponent. That player sacrifices a creature of their choice.\n10—19 | Each opponent sacrifices a creature of their " +
                "choice.\n20 | Each opponent sacrifices a creature with the greatest power among creatures that player controls."),
            Card("Mysterio, Master of Illusion", "{3}{U}", "Legendary Creature — Human Villain",
                "When Mysterio enters, create a 3/3 blue Illusion Villain creature token for each nontoken Villain you control. Exile those tokens when " +
                "Mysterio leaves the battlefield.", "3", "3"),
            Card("Mystic Confluence", "{3}{U}{U}", "Instant",
                "Choose three. You may choose the same mode more than once.\n• Counter target spell unless its controller pays {3}.\n• Return target creature to " +
                "its owner's hand.\n• Draw a card."),
            Card("Mystic Forge", "{4}", "Artifact",
                "You may look at the top card of your library any time.\nYou may cast artifact spells and colorless spells from the top of your library.\n{T}, Pay " +
                "1 life: Exile the top card of your library."),
            Card("Mystic Remora", "{U}", "Enchantment",
                "Cumulative upkeep {1} (At the beginning of your upkeep, put an age counter on this permanent, then sacrifice it unless you pay its upkeep cost for " +
                "each age counter on it.)\nWhenever an opponent casts a noncreature spell, you may draw a card unless that player pays {4}."),
            Card("Mystic Sanctuary", "", "Land — Island",
                "({T}: Add {U}.)\nThis land enters tapped unless you control three or more other Islands.\nWhen this land enters untapped, you may put target " +
                "instant or sorcery card from your graveyard on top of your library."),
            Card("Nadaar, Selfless Paladin", "{2}{W}", "Legendary Creature — Dragon Knight",
                "Vigilance\nWhenever Nadaar enters or attacks, venture into the dungeon. (Enter the first room or advance to the next room.)\nOther creatures you " +
                "control get +1/+1 as long as you've completed a dungeon.", "3", "3"),
            Card("Naga Fleshcrafter", "{3}{U}", "Creature — Snake Shapeshifter",
                "You may have this creature enter as a copy of any creature on the battlefield.\nRenew — {2}{U}, Exile this card from your graveyard: Put a +1/+1 " +
                "counter on target nonlegendary creature you control. Each other creature you control becomes a copy of that creature until end of turn. Activate " +
                "only as a sorcery.", "0", "0"),
            Card("Namor the Sub-Mariner", "{1}{U}{U}", "Legendary Creature — Mutant Merfolk Villain",
                "Flying\nNamor's power is equal to the number of Merfolk you control.\nWhenever you cast a noncreature spell with one or more blue mana " +
                "symbols in its mana cost, create that many 1/1 blue Merfolk creature tokens.", "*", "4"),
            Card("Nanogene Conversion", "{3}{U}", "Sorcery",
                "Choose target creature you control. Each other creature becomes a copy of that creature until end of turn, except it isn't legendary."),
            Card("Nantuko Vigilante", "{3}{G}", "Creature — Insect Druid Mutant",
                "Morph {1}{G} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph cost.)\nWhen this creature is " +
                "turned face up, destroy target artifact or enchantment.", "3", "2"),
            Card("Narset's Reversal", "{U}{U}", "Instant",
                "Copy target instant or sorcery spell, then return it to its owner's hand. You may choose new targets for the copy."),
            Card("Narset, Enlightened Master", "{3}{U}{R}{W}", "Legendary Creature — Human Monk",
                "First strike, hexproof\nWhenever Narset attacks, exile the top four cards of your library. Until end of turn, you may cast noncreature spells " +
                "from among those cards without paying their mana costs.", "3", "2"),
            Card("Nashi, Moon Sage's Scion", "{1}{B}{B}", "Legendary Creature — Rat Ninja",
                "Ninjutsu {3}{B} ({3}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever Nashi deals combat damage to a player, exile the top card of each player's library. Until end of turn, you may play one of " +
                "those cards. If you cast a spell this way, pay life equal to its mana value rather than paying its mana cost.", "3", "2"),
            Card("Nashi, Searcher in the Dark", "{U}{B}", "Legendary Creature — Rat Ninja Wizard",
                "Menace\nWhenever Nashi deals combat damage to a player, you mill that many cards. You may put any number of legendary and/or enchantment " +
                "cards from among them into your hand. If you put no cards into your hand this way, put a +1/+1 counter on Nashi.", "2", "2"),
            Card("Nature's Rhythm", "{X}{G}{G}", "Sorcery",
                "Search your library for a creature card with mana value X or less, put it onto the battlefield, then shuffle.\nHarmonize {X}{G}{G}{G}{G} (You may " +
                "cast this card from your graveyard for its harmonize cost. You may tap a creature you control to reduce that cost by an amount of generic mana " +
                "equal to its power. Then exile this spell.)"),
            Card("Nautiloid Ship", "{4}", "Artifact — Vehicle",
                "Flying\nWhen this Vehicle enters, exile target player's graveyard.\nWhenever this Vehicle deals combat damage to a player, you may put a creature " +
                "card exiled with this Vehicle onto the battlefield under your control.\nCrew 3", "5", "5"),
            Card("Necrodominance", "{B}{B}{B}", "Legendary Enchantment",
                "Skip your draw step.\nAt the beginning of your end step, you may pay any amount of life. If you do, draw that many cards.\nYour maximum hand size " +
                "is five.\nIf a card or token would be put into your graveyard from anywhere, exile it instead."),
            Card("Necrogen Rotpriest", "{2}{B}{G}", "Creature — Phyrexian Zombie Cleric",
                "Toxic 2 (Players dealt combat damage by this creature also get two poison counters.)\nWhenever a creature you control with toxic deals combat " +
                "damage to a player, that player gets an additional poison counter.\n{1}{B}{G}: Target creature you control with toxic gains deathtouch until end " +
                "of turn.", "1", "5"),
            Card("Necrogoyf", "{3}{B}{B}", "Creature — Lhurgoyf",
                "Necrogoyf's power is equal to the number of creature cards in all graveyards.\nAt the beginning of each player's upkeep, that player discards a " +
                "card.\nMadness {1}{B}{B} (If you discard this card, discard it into exile. When you do, cast it for its madness cost or put it into your " +
                "graveyard.)", "*", "4"),
            Card("Necrologia", "{3}{B}{B}", "Instant",
                "Cast this spell only during your end step.\nAs an additional cost to cast this spell, pay X life.\nDraw X cards."),
            Card("Necromancy", "{2}{B}", "Enchantment",
                "You may cast this spell as though it had flash. If you cast it any time a sorcery couldn't have been cast, the controller of the permanent it " +
                "becomes sacrifices it at the beginning of the next cleanup step.\nWhen this enchantment enters, if it's on the battlefield, it becomes an Aura " +
                "with \"enchant creature put onto the battlefield with Necromancy.\" Put target creature card from a graveyard onto the battlefield under your " +
                "control and attach this enchantment to it. When this enchantment leaves the battlefield, that creature's controller sacrifices it."),
            Card("Necromantic Selection", "{4}{B}{B}{B}", "Sorcery",
                "Destroy all creatures, then return a creature card put into a graveyard this way to the battlefield under your control. It's a black Zombie in " +
                "addition to its other colors and types. Exile Necromantic Selection."),
            Card("Necropotence", "{B}{B}{B}", "Enchantment",
                "Skip your draw step.\nWhenever you discard a card, exile that card from your graveyard.\nPay 1 life: Exile the top card of your library face down. " +
                "Put that card into your hand at the beginning of your next end step."),
            Card("Necrosynthesis", "{1}{B}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature has \"Whenever another creature dies, put a +1/+1 counter on this creature.\"\nWhen enchanted creature dies, " +
                "look at the top X cards of your library, where X is its power. Put one of those cards into your hand and the rest on the bottom of your library " +
                "in a random order."),
            Card("Necrotic Ooze", "{2}{B}{B}", "Creature — Ooze",
                "As long as this creature is on the battlefield, it has all activated abilities of all creature cards in all graveyards.", "4", "3"),
            Card("Needle Drop", "{R}", "Instant",
                "Needle Drop deals 1 damage to any target that was dealt damage this turn.\nDraw a card."),
            Card("Neera, Wild Mage", "{4}{U}{R}", "Legendary Creature — Human Elf Shaman",
                "Whenever you cast a spell, you may put it on the bottom of its owner's library. If you do, reveal cards from the top of your library until you " +
                "reveal a nonland card. You may cast that card without paying its mana cost. Then put all revealed cards not cast this way on the bottom of your " +
                "library in a random order. This ability triggers only once each turn.", "2", "7"),
            Card("Neerdiv, Devious Diver", "{2}{U}", "Legendary Creature — Merfolk Rogue",
                "Whenever Neerdiv becomes tapped, target player mills cards equal to its power.\nWhenever you cast a spell from your graveyard or activate " +
                "an ability of a card in your graveyard, draw a card and put a +1/+1 counter on Neerdiv.", "2", "2"),
            Card("Neheb, the Eternal", "{3}{R}{R}", "Legendary Creature — Zombie Minotaur Warrior",
                "Afflict 3 (Whenever this creature becomes blocked, defending player loses 3 life.)\nAt the beginning of each of your postcombat main phases, add " +
                "{R} for each 1 life your opponents have lost this turn.", "4", "6"),
            Card("Nemata, Primeval Warden", "{2}{B}{G}", "Legendary Creature — Treefolk",
                "Reach\nIf a creature an opponent controls would die, exile it instead. When you do, create a 1/1 green Saproling creature token.\n{G}, Sacrifice " +
                "a Saproling: Nemata gets +2/+2 until end of turn.\n{1}{B}, Sacrifice two Saprolings: Draw a card.", "3", "4"),
            Card("Neoform", "{G}{U}", "Sorcery",
                "As an additional cost to cast this spell, sacrifice a creature.\nSearch your library for a creature card with mana value equal to 1 plus the " +
                "sacrificed creature's mana value, put that card onto the battlefield with an additional +1/+1 counter on it, then shuffle."),
            Card("Neriv, Heart of the Storm", "{1}{R}{W}{B}", "Legendary Creature — Spirit Dragon",
                "Flying\nIf a creature you control that entered this turn would deal damage, it deals twice that much damage instead.", "4", "5"),
            Card("Nesting Dovehawk", "{3}{W}", "Creature — Bird",
                "Flying\nAt the beginning of combat on your turn, populate. (Create a token that's a copy of a creature token you control.)\nWhenever a creature " +
                "token you control enters, put a +1/+1 counter on this creature.", "2", "2"),
            Card("Nesting Grounds", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Move a counter from target permanent you control onto a second target permanent. Activate only as a sorcery."),
            Card("Nether Traitor", "{B}{B}", "Creature — Spirit",
                "Haste\nShadow (This creature can block or be blocked by only creatures with shadow.)\nWhenever another creature is put into your graveyard " +
                "from the battlefield, you may pay {B}. If you do, return this card from your graveyard to the battlefield.", "1", "1"),
            Card("Netherese Puzzle-Ward", "{3}{U}", "Enchantment",
                "Focus Beam — At the beginning of your upkeep, roll a d4. Scry X, where X is the result.\nPerfect Illumination — Whenever you roll a die's " +
                "highest natural result, draw a card."),
            Card("Nethroi, Apex of Death", "{2}{W}{B}{G}", "Legendary Creature — Cat Nightmare Beast",
                "Mutate {4}{G/W}{B}{B} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nDeathtouch, lifelink\nWhenever this creature mutates, return any number of target creature " +
                "cards with total power 10 or less from your graveyard to the battlefield.", "5", "5"),
            Card("Nettlecyst", "{3}", "Artifact — Equipment",
                "Living weapon (When this Equipment enters, create a 0/0 black Phyrexian Germ creature token, then attach this to it.)\nEquipped creature gets " +
                "+1/+1 for each artifact and/or enchantment you control.\nEquip {2}"),
            Card("Nettling Nuisance", "{2}{B}", "Creature — Faerie Rogue",
                "Flying\nWhenever one or more Faeries you control deal combat damage to a player, that player creates a 4/2 red Pirate creature token with " +
                "\"This token can't block.\" The token is goaded for the rest of the game. (It attacks each combat if able and attacks a player other than " +
                "you if able.)", "3", "1"),
            Card("Nev, the Practical Dean", "{2}{G}", "Legendary Creature — Merfolk Wizard",
                "Creatures you control with counters on them have trample.\nWhenever you cast your first spell with {X} in its mana cost each turn, put X +1/+1 " +
                "counters on Nev.", "2", "2"),
            Card("New Generation's Technique", "{3}{G}", "Sorcery",
                "Sneak {2}{G} (You may cast this spell for {2}{G} if you also return an unblocked attacker you control to hand during the declare blockers " +
                "step.)\nSearch your library for up to two basic land cards, put them onto the battlefield tapped, then shuffle."),
            Card("Nexus of Becoming", "{6}", "Artifact",
                "At the beginning of combat on your turn, draw a card. Then you may exile an artifact or creature card from your hand. If you do, create a token " +
                "that's a copy of the exiled card, except it's a 3/3 Golem artifact creature in addition to its other types."),
            Card("Nexus of Fate", "{5}{U}{U}", "Instant",
                "Take an extra turn after this one.\nIf Nexus of Fate would be put into a graveyard from anywhere, reveal Nexus of Fate and shuffle it into its " +
                "owner's library instead."),
            Card("Neyali, Suns' Vanguard", "{2}{R}{W}", "Legendary Creature — Human Rebel",
                "Attacking tokens you control have double strike.\nWhenever one or more tokens you control attack a player, exile the top card of your library. " +
                "During any turn you attacked with a token, you may play that card.", "3", "3"),
            Card("Nicanzil, Current Conductor", "{G}{U}", "Legendary Creature — Merfolk Scout",
                "Whenever a creature you control explores a land card, you may put a land card from your hand onto the battlefield tapped.\nWhenever a creature " +
                "you control explores a nonland card, put a +1/+1 counter on Nicanzil.", "2", "3"),
            Card("Nico Minoru, Runaway", "{3}{R}", "Legendary Creature — Human Warlock Hero",
                "Whenever you cast a spell from anywhere other than your hand, Nico Minoru deals 2 damage to each opponent.\n{2}{R}, {T}, Discard a card: Exile " +
                "cards from the top of your library until you exile a nonland card. You may cast that card without paying its mana cost.", "2", "4"),
            Card("Nicol Bolas, Dragon-God", "{U}{B}{B}{B}{R}", "Legendary Planeswalker — Bolas",
                "Nicol Bolas has all loyalty abilities of all other planeswalkers on the battlefield.\n+1: You draw a card. Each opponent exiles a card from their " +
                "hand or a permanent they control.\n−3: Destroy target creature or planeswalker.\n−8: Each opponent who doesn't control a legendary creature or " +
                "planeswalker loses the game.", loyalty: 4),
            Card("Nicol Bolas, God-Pharaoh", "{4}{U}{B}{R}", "Legendary Planeswalker — Bolas",
                "+2: Target opponent exiles cards from the top of their library until they exile a nonland card. Until end of turn, you may cast that card without " +
                "paying its mana cost.\n+1: Each opponent exiles two cards from their hand.\n−4: Nicol Bolas deals 7 damage to target opponent, creature an " +
                "opponent controls, or planeswalker an opponent controls.\n−12: Exile each nonland permanent your opponents control.", loyalty: 7),
            Card("Nighthowler", "{1}{B}{B}", "Enchantment Creature — Horror",
                "Bestow {2}{B}{B} (If you cast this card for its bestow cost, it's an Aura spell with enchant creature. It becomes a creature again if it's not " +
                "attached.)\nThis creature and enchanted creature each get +X/+X, where X is the number of creature cards in all graveyards.", "0", "0"),
            Card("Nightkin Ambusher", "{2}{U}{B}", "Creature — Mutant Warrior",
                "Ward {2} (Whenever this creature becomes the target of a spell or ability an opponent controls, counter it unless that player pays " +
                "{2}.)\nWhen this creature enters, target player gets four rad counters.\nThis creature can't be blocked as long as defending player has a " +
                "rad counter.", "4", "4"),
            Card("Nightveil Specter", "{U/B}{U/B}{U/B}", "Creature — Specter",
                "Flying\nWhenever this creature deals combat damage to a player, that player exiles the top card of their library.\nYou may play lands and cast " +
                "spells from among cards exiled with this creature.", "2", "3"),
            Card("Nim Deathmantle", "{2}", "Artifact — Equipment",
                "Equipped creature gets +2/+2, has intimidate, and is a black Zombie. (A creature with intimidate can't be blocked except by artifact creatures " +
                "and/or creatures that share a color with it.)\nWhenever a nontoken creature is put into your graveyard from the battlefield, you may pay {4}. If " +
                "you do, return that card to the battlefield and attach this Equipment to it.\nEquip {4}"),
            Card("Nine Lives", "{1}{W}{W}", "Enchantment",
                "Hexproof\nIf a source would deal damage to you, prevent that damage and put an incarnation counter on this enchantment.\nWhen there are " +
                "nine or more incarnation counters on this enchantment, exile it.\nWhen this enchantment leaves the battlefield, you lose the game."),
            Card("Nine-Lives Familiar", "{1}{B}{B}", "Creature — Cat",
                "This creature enters with eight revival counters on it if you cast it.\nWhen this creature dies, if it had a revival counter on it, return it to " +
                "the battlefield with one fewer revival counter on it at the beginning of the next end step.", "1", "1"),
            Card("Ninja's Blades", "{2}{B}", "Artifact — Equipment",
                "Job select\nEquipped creature gets +1/+1, is a Ninja in addition to its other types, and has \"Whenever this creature deals combat damage " +
                "to a player, draw a card, then discard a card. That player loses life equal to the discarded card's mana value.\"\nMutsunokami — Equip {2}"),
            Card("Nissa, Leyline Tamer", "{3}{W}{U}{B}{R}", "Legendary Creature — Elf Wizard",
                "Deathtouch, vigilance\nLandfall — Whenever a land you control enters, draw a card. Then if this is the first time this ability has " +
                "resolved this turn, reveal cards from the top of your library until you reveal a creature card. Put that card onto the battlefield and " +
                "the rest on the bottom of your library in a random order.", "5", "5"),
            Card("Nissa, Vital Force", "{3}{G}{G}", "Legendary Planeswalker — Nissa",
                "+1: Untap target land you control. Until your next turn, it becomes a 5/5 Elemental creature with haste. It's still a land.\n−3: Return target " +
                "permanent card from your graveyard to your hand.\n−6: You get an emblem with \"Whenever a land you control enters, you may draw a card.\"", loyalty: 5),
            Card("Nissa, Voice of Zendikar", "{1}{G}{G}", "Legendary Planeswalker — Nissa",
                "+1: Create a 0/1 green Plant creature token.\n−2: Put a +1/+1 counter on each creature you control.\n−7: You gain X life and draw X cards, where " +
                "X is the number of lands you control.", loyalty: 3),
            Card("Nissa, Worldsoul Speaker", "{3}{G}", "Legendary Creature — Elf Druid",
                "Landfall — Whenever a land you control enters, you get {E}{E} (two energy counters).\nYou may pay eight {E} rather than pay the mana cost " +
                "for permanent spells you cast.", "3", "3"),
            Card("Nissa, Worldwaker", "{3}{G}{G}", "Legendary Planeswalker — Nissa",
                "+1: Target land you control becomes a 4/4 Elemental creature with trample. It's still a land.\n+1: Untap up to four target Forests.\n−7: Search " +
                "your library for any number of basic land cards, put them onto the battlefield, then shuffle. Those lands become 4/4 Elemental creatures with " +
                "trample. They're still lands.", loyalty: 3),
            Card("Niv-Mizzet Reborn", "{W}{U}{B}{R}{G}", "Legendary Creature — Dragon Avatar",
                "Flying\nWhen Niv-Mizzet enters, reveal the top ten cards of your library. For each color pair, choose a card that's exactly those colors from " +
                "among them. Put the chosen cards into your hand and the rest on the bottom of your library in a random order.", "6", "6"),
            Card("No More Lies", "{W}{U}", "Instant",
                "Counter target spell unless its controller pays {3}. If that spell is countered this way, exile it instead of putting it into its owner's " +
                "graveyard."),
            Card("Noble Hierarch", "{G}", "Creature — Human Druid",
                "Exalted (Whenever a creature you control attacks alone, that creature gets +1/+1 until end of turn.)\n{T}: Add {G}, {W}, or {U}.", "0", "1"),
            Card("Nogi, Draco-Zealot", "{1}{R}{R}", "Legendary Creature — Kobold Shaman",
                "Dragon spells you cast cost {1} less to cast.\nWhenever Nogi attacks, if you control three or more Dragons, until end of turn, Nogi becomes a " +
                "Dragon with base power and toughness 5/5 and gains flying.", "3", "3"),
            Card("Norin the Wary", "{R}", "Legendary Creature — Human Warrior",
                "When a player casts a spell or a creature attacks, exile Norin. Return it to the battlefield under its owner's control at the beginning of the " +
                "next end step.", "2", "1"),
            Card("Norn's Decree", "{2}{W}", "Enchantment",
                "Whenever one or more creatures an opponent controls deal combat damage to you, that opponent gets a poison counter.\nWhenever a player attacks, " +
                "if one or more players being attacked are poisoned, the attacking player draws a card."),
            Card("Norn's Inquisitor", "{1}{W}", "Creature — Phyrexian Knight",
                "When this creature enters, incubate 2. (Create an Incubator token with two +1/+1 counters on it and \"{2}: Transform this token.\" It " +
                "transforms into a 0/0 Phyrexian artifact creature.)\nWhenever a permanent you control transforms into a Phyrexian, put a +1/+1 counter on " +
                "it.", "1", "1"),
            Card("Northampton Farm", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Exile target creature you own.\n{2}, {T}, Sacrifice this land: Return a creature card exiled with this land to " +
                "the battlefield under your control. Return each other card exiled with this land to its owner's hand."),
            Card("Notion Thief", "{2}{U}{B}", "Creature — Human Rogue",
                "Flash\nIf an opponent would draw a card except the first one they draw in each of their draw steps, instead that player skips that draw and you " +
                "draw a card.", "3", "1"),
            Card("Nowhere to Run", "{1}{B}", "Enchantment",
                "Flash\nWhen this enchantment enters, target creature an opponent controls gets -3/-3 until end of turn.\nCreatures your opponents control can be " +
                "the targets of spells and abilities as though they didn't have hexproof. Ward abilities of those creatures don't trigger."),
            Card("Noxious Assault", "{3}{G}{G}", "Sorcery",
                "Creatures you control get +2/+2 until end of turn. Whenever a creature blocks this turn, its controller gets a poison counter."),
            Card("Noxious Gearhulk", "{4}{B}{B}", "Artifact Creature — Construct",
                "Menace\nWhen this creature enters, you may destroy another target creature. If a creature is destroyed this way, you gain life equal to its " +
                "toughness.", "5", "4"),
            Card("Nuclear Fallout", "{X}{B}{B}", "Sorcery",
                "Each creature gets twice -X/-X until end of turn. Each player gets X rad counters."),
            Card("Nykthos, Shrine to Nyx", "", "Legendary Land",
                "{T}: Add {C}.\n{2}, {T}: Choose a color. Add an amount of mana of that color equal to your devotion to that color. (Your devotion to a color is " +
                "the number of mana symbols of that color in the mana costs of permanents you control.)"),
            Card("Nylea, Keen-Eyed", "{3}{G}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to green is less than five, Nylea isn't a creature.\nCreature spells you cast cost {1} less to " +
                "cast.\n{2}{G}: Reveal the top card of your library. If it's a creature card, put it into your hand. Otherwise, you may put it into your graveyard.", "5", "6"),
            Card("Nymris, Oona's Trickster", "{3}{U}{B}", "Legendary Creature — Faerie Knight",
                "Flash\nFlying\nWhenever you cast your first spell during each opponent's turn, look at the top two cards of your library. Put one of those cards " +
                "into your hand and the other into your graveyard.", "1", "6"),
            Card("Nyxbloom Ancient", "{4}{G}{G}{G}", "Enchantment Creature — Elemental",
                "Trample\nIf you tap a permanent for mana, it produces three times as much of that mana instead.", "5", "5"),
            Card("Nyxborn Hydra", "{X}{G}", "Enchantment Creature — Hydra",
                "Bestow {X}{G}{G} (If you cast this card for its bestow cost, it's an Aura spell with enchant creature. It becomes a creature again if it's not " +
                "attached.)\nReach, trample\nThis permanent enters with X +1/+1 counters on it.\nEnchanted creature gets +1/+1 for each +1/+1 counter on this Aura " +
                "and has reach and trample.", "0", "1"),
            Card("O-Kagachi, Vengeful Kami", "{1}{W}{U}{B}{R}{G}", "Legendary Creature — Dragon Spirit",
                "Flying, trample\nWhenever O-Kagachi deals combat damage to a player, if that player attacked you during their last turn, exile target nonland " +
                "permanent that player controls.", "6", "6"),
            Card("O-Naginata", "{1}", "Artifact — Equipment",
                "This Equipment can be attached only to a creature with power 3 or greater.\nEquipped creature gets +3/+0 and has trample.\nEquip {2} " +
                "({2}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Oath of Teferi", "{3}{W}{U}", "Legendary Enchantment",
                "When Oath of Teferi enters, exile another target permanent you control. Return it to the battlefield under its owner's control at the beginning " +
                "of the next end step.\nYou may activate the loyalty abilities of planeswalkers you control twice each turn rather than only once."),
            Card("Ob Nixilis Reignited", "{3}{B}{B}", "Legendary Planeswalker — Nixilis",
                "+1: You draw a card and you lose 1 life.\n−3: Destroy target creature.\n−8: Target opponent gets an emblem with \"Whenever a player draws a card, " +
                "you lose 2 life.\"", loyalty: 5),
            Card("Obeka, Brute Chronologist", "{1}{U}{B}{R}", "Legendary Creature — Ogre Wizard",
                "{T}: The player whose turn it is may end the turn. (Exile all spells and abilities from the stack. The player whose turn it is discards down" +
                " to their maximum hand size. Damage wears off, and \"this turn\" and \"until end of turn\" effects end.)", "3", "4"),
            Card("Obeka, Splitter of Seconds", "{1}{U}{B}{R}", "Legendary Creature — Ogre Warlock",
                "Menace\nWhenever Obeka deals combat damage to a player, you get that many additional upkeep steps after this phase.", "2", "5"),
            Card("Oblivion Sower", "{6}", "Creature — Eldrazi",
                "When you cast this spell, target opponent exiles the top four cards of their library, then you may put any number of land cards that player owns " +
                "from exile onto the battlefield under your control.", "5", "8"),
            Card("Obsessive Search", "{U}", "Instant",
                "Draw a card.\nMadness {U} (If you discard this card, discard it into exile. When you do, cast it for its madness cost or put it into your " +
                "graveyard.)"),
            Card("Occult Epiphany", "{X}{U}", "Instant",
                "Draw X cards, then discard X cards. Create a 1/1 white Spirit creature token with flying for each card type among cards discarded this way."),
            Card("Octavia, Living Thesis", "{8}{U}{U}", "Legendary Creature — Elemental Octopus",
                "This spell costs {8} less to cast if you have eight or more instant and/or sorcery cards in your graveyard.\nWard {8}\nMagecraft — Whenever you " +
                "cast or copy an instant or sorcery spell, target creature has base power and toughness 8/8 until end of turn.", "8", "8"),
            Card("Octomancer", "{3}{G}{U}", "Creature — Frog Druid",
                "Gift an Octopus (You may promise an opponent a gift as you cast this spell. If you do, when it enters, they create an 8/8 blue Octopus creature " +
                "token.)\nAt the beginning of each end step, create a token that's a copy of target creature token that entered the battlefield this turn.", "3", "3"),
            Card("Officious Interrogation", "{W}{U}", "Instant",
                "This spell costs {W}{U} more to cast for each target beyond the first.\nChoose any number of target players. Investigate X times, where X " +
                "is the total number of creatures those players control."),
            Card("Okaun, Eye of Chaos", "{4}{R}", "Legendary Creature — Cyclops Berserker",
                "Partner with Zndrsplt, Eye of Wisdom (When this creature enters, target player may put Zndrsplt into their hand from their library, then " +
                "shuffle.)\nAt the beginning of combat on your turn, flip a coin until you lose a flip.\nWhenever a player wins a coin flip, double Okaun's power " +
                "and toughness until end of turn.", "3", "3"),
            Card("Oko, Thief of Crowns", "{1}{G}{U}", "Legendary Planeswalker — Oko",
                "+2: Create a Food token. (It's an artifact with \"{2}, {T}, Sacrifice this token: You gain 3 life.\")\n+1: Target artifact or creature loses all " +
                "abilities and becomes a green Elk creature with base power and toughness 3/3.\n−5: Exchange control of target artifact or creature you control " +
                "and target creature an opponent controls with power 3 or less.", loyalty: 4),
            Card("Old Stickfingers", "{X}{B}{G}", "Legendary Creature — Horror",
                "When you cast this spell, reveal cards from the top of your library until you reveal X creature cards. Put all creature cards revealed this way " +
                "into your graveyard, then put the rest on the bottom of your library in a random order.\nOld Stickfingers's power and toughness are each equal to " +
                "the number of creature cards in your graveyard.", "*", "*"),
            Card("Oloro, Ageless Ascetic", "{3}{W}{U}{B}", "Legendary Creature — Giant Soldier",
                "At the beginning of your upkeep, you gain 2 life.\nWhenever you gain life, you may pay {1}. If you do, draw a card and each opponent loses 1 " +
                "life.\nAt the beginning of your upkeep, if Oloro is in the command zone, you gain 2 life.", "4", "5"),
            Card("Omarthis, Ghostfire Initiate", "{X}{X}", "Legendary Creature — Spirit Snake",
                "Omarthis enters with X +1/+1 counters on it.\nWhenever you put one or more +1/+1 counters on another colorless creature, you may put a +1/+1 " +
                "counter on Omarthis.\nWhen Omarthis dies, manifest a number of cards from the top of your library equal to the number of counters on it.", "0", "0"),
            Card("Omega, Heartless Evolution", "{5}{G}{U}", "Legendary Artifact Creature — Robot",
                "Wave Cannon — When Omega enters, for each opponent, tap up to one target nonland permanent that opponent controls. Put X stun counters on each of " +
                "those permanents and you gain X life, where X is the number of nonbasic lands you control. (If a permanent with a stun counter would become " +
                "untapped, remove one from it instead.)", "8", "8"),
            Card("Ominous Cemetery", "", "Land",
                "{T}: Add {C}.\n{5}, {T}, Exile this land: Target creature's owner shuffles it into their library."),
            Card("Omnath, Locus of Mana", "{2}{G}", "Legendary Creature — Elemental",
                "You don't lose unspent green mana as steps and phases end.\nOmnath gets +1/+1 for each unspent green mana you have.", "1", "1"),
            Card("Omnath, Locus of the Void", "{7}", "Legendary Creature — Elemental",
                "Omnath gets +1/+1 for each unspent mana you have.\nIf you would lose unspent mana, that mana becomes colorless instead.\nLandfall — Whenever a " +
                "land you control enters, add {C}{C}.", "6", "6"),
            Card("Omniscience", "{7}{U}{U}{U}", "Enchantment",
                "You may cast spells from your hand without paying their mana costs."),
            Card("One Last Job", "{2}{W}", "Sorcery",
                "Spree (Choose one or more additional costs.)\n+ {2} — Return target creature card from your graveyard to the battlefield.\n+ {1} — Return " +
                "target Mount or Vehicle card from your graveyard to the battlefield.\n+ {1} — Return target Aura or Equipment card from your graveyard to " +
                "the battlefield attached to a creature you control."),
            Card("One Ring to Rule Them All", "{2}{B}{B}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — The Ring tempts you, then each player mills cards " +
                "equal to your Ring-bearer's power.\nII — Destroy all nonlegendary creatures.\nIII — Each opponent loses 1 life for each creature card in that " +
                "player's graveyard."),
            Card("Oni-Cult Anvil", "{B}{R}", "Artifact",
                "Whenever one or more artifacts you control leave the battlefield during your turn, create a 1/1 colorless Construct artifact creature token. This " +
                "ability triggers only once each turn.\n{T}, Sacrifice an artifact: This artifact deals 1 damage to each opponent. You gain 1 life."),
            Card("Opal Palace", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Add one mana of any color in your commander's color identity. If you spend this mana to cast your commander, it enters " +
                "with a number of additional +1/+1 counters on it equal to the number of times it's been cast from the command zone this game."),
            Card("Opalescence", "{2}{W}{W}", "Enchantment",
                "Each other non-Aura enchantment is a creature in addition to its other types and has base power and base toughness each equal to its mana " +
                "value."),
            Card("Open the Way", "{X}{G}{G}", "Sorcery",
                "X can't be greater than the number of players in the game.\nReveal cards from the top of your library until you reveal X land cards. Put those " +
                "land cards onto the battlefield tapped and the rest on the bottom of your library in a random order."),
            Card("Opera Love Song", "{1}{R}", "Instant",
                "Choose one —\n• Exile the top two cards of your library. You may play those cards until your next end step.\n• One or two target creatures each " +
                "get +2/+0 until end of turn."),
            Card("Opportunistic Dragon", "{2}{R}{R}", "Creature — Dragon",
                "Flying\nWhen this creature enters, choose target Human or artifact an opponent controls. For as long as this creature remains on the " +
                "battlefield, gain control of that permanent, it loses all abilities, and it can't attack or block.", "4", "3"),
            Card("Opposition Agent", "{2}{B}", "Creature — Human Rogue",
                "Flash\nYou control your opponents while they're searching their libraries.\nWhile an opponent is searching their library, they exile each card " +
                "they find. You may play those cards for as long as they remain exiled, and you may spend mana as though it were mana of any color to cast them.", "3", "2"),
            Card("Optimistic Scavenger", "{W}", "Creature — Human Scout",
                "Eerie — Whenever an enchantment you control enters and whenever you fully unlock a Room, put a +1/+1 counter on target creature.", "1", "1"),
            Card("Oracle of Mul Daya", "{3}{G}", "Creature — Elf Shaman",
                "You may play an additional land on each of your turns.\nPlay with the top card of your library revealed.\nYou may play lands from the top of your " +
                "library.", "2", "2"),
            Card("Oran-Rief, the Vastwood", "", "Land",
                "This land enters tapped.\n{T}: Add {G}.\n{T}: Put a +1/+1 counter on each green creature that entered this turn."),
            Card("Orcish Bowmasters", "{1}{B}", "Creature — Orc Archer",
                "Flash\nWhen this creature enters and whenever an opponent draws a card except the first one they draw in each of their draw steps, this creature " +
                "deals 1 damage to any target. Then amass Orcs 1.", "1", "1"),
            Card("Orcish Medicine", "{1}{B}", "Instant",
                "Target creature gains your choice of lifelink or indestructible until end of turn.\nAmass Orcs 1. (Put a +1/+1 counter on an Army you control. " +
                "It's also an Orc. If you don't control an Army, create a 0/0 black Orc Army creature token first.)"),
            Card("Orcus, Prince of Undeath", "{X}{2}{B}{R}", "Legendary Creature — Demon",
                "Flying, trample\nWhen Orcus enters, choose one —\n• Each other creature gets -X/-X until end of turn. You lose X life.\n• Return up to X target " +
                "creature cards with total mana value X or less from your graveyard to the battlefield. They gain haste until end of turn.", "5", "3"),
            Card("Orim's Chant", "{W}", "Instant",
                "Kicker {W} (You may pay an additional {W} as you cast this spell.)\nTarget player can't cast spells this turn. If this spell was kicked, " +
                "creatures can't attack this turn."),
            Card("Ornery Tumblewagg", "{2}{G}", "Creature — Brushwagg Mount",
                "At the beginning of combat on your turn, put a +1/+1 counter on target creature.\nWhenever this creature attacks while saddled, double the number " +
                "of +1/+1 counters on target creature.\nSaddle 2 (Tap any number of other creatures you control with total power 2 or more: This Mount becomes " +
                "saddled until end of turn. Saddle only as a sorcery.)", "2", "2"),
            Card("Orochi Soul-Reaver", "{5}{B}", "Creature — Snake Ninja Rogue",
                "Ninjutsu {3}{B} ({3}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever one or more creatures you control deal combat damage to a player, create a Treasure token and manifest the top card of that " +
                "player's library. (Put it onto the battlefield face down as a 2/2 creature. Turn it face up any time for its mana cost if it's a creature card.)", "5", "4"),
            Card("Orzhov Advokist", "{2}{W}", "Creature — Human Advisor",
                "At the beginning of your upkeep, each player may put two +1/+1 counters on a creature they control. If a player does, creatures that player " +
                "controls can't attack you or planeswalkers you control until your next turn.", "1", "4"),
            Card("Osgir, the Reconstructor", "{2}{R}{W}", "Legendary Creature — Giant Artificer",
                "Vigilance\n{1}, Sacrifice an artifact: Target creature you control gets +2/+0 until end of turn.\n{X}, {T}, Exile an artifact card with mana " +
                "value X from your graveyard: Create two tokens that are copies of the exiled card. Activate only as a sorcery.", "4", "4"),
            Card("Osseous Sticktwister", "{1}{B}", "Artifact Creature — Scarecrow",
                "Lifelink\nDelirium — At the beginning of your end step, if there are four or more card types among cards in your graveyard, each opponent " +
                "may sacrifice a nonland permanent of their choice or discard a card. Then this creature deals damage equal to its power to each opponent " +
                "who didn't sacrifice a permanent or discard a card this way.", "2", "2"),
            Card("Otawara, Soaring City", "", "Legendary Land",
                "{T}: Add {U}.\nChannel — {3}{U}, Discard this card: Return target artifact, creature, enchantment, or planeswalker to its owner's hand. This " +
                "ability costs {1} less to activate for each legendary creature you control."),
            Card("Otrimi, the Ever-Playful", "{3}{B}{G}{U}", "Legendary Creature — Nightmare Beast",
                "Mutate {1}{B}{G}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nTrample\nWhenever this creature deals combat damage to a player, return target creature card " +
                "with mutate from your graveyard to your hand.", "6", "6"),
            Card("Otterball Antics", "{1}{U}", "Sorcery",
                "Create a 1/1 blue and red Otter creature token with prowess. If this spell was cast from anywhere other than your hand, put a +1/+1 counter on " +
                "that creature. (Whenever you cast a noncreature spell, a creature with prowess gets +1/+1 until end of turn.)\nFlashback {3}{U} (You may cast " +
                "this card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Outcaster Trailblazer", "{2}{G}", "Creature — Human Druid",
                "When this creature enters, add one mana of any color.\nWhenever another creature you control with power 4 or greater enters, draw a card.\nPlot " +
                "{2}{G} (You may pay {2}{G} and exile this card from your hand. Cast it as a sorcery on a later turn without paying its mana cost. Plot only as a " +
                "sorcery.)", "4", "2"),
            Card("Outpost Siege", "{3}{R}", "Enchantment",
                "As this enchantment enters, choose Khans or Dragons.\n• Khans — At the beginning of your upkeep, exile the top card of your library. Until " +
                "end of turn, you may play that card.\n• Dragons — Whenever a creature you control leaves the battlefield, this enchantment deals 1 damage " +
                "to any target."),
            Card("Outrageous Robbery", "{X}{B}{B}", "Instant",
                "Target opponent exiles the top X cards of their library face down. You may look at and play those cards for as long as they remain exiled. If you " +
                "cast a spell this way, you may spend mana as though it were mana of any type to cast it."),
            Card("Over the Edge", "{1}{G}", "Sorcery",
                "Choose one —\n• Destroy target artifact or enchantment.\n• Target creature you control explores, then it explores again. (Reveal the top card of " +
                "your library. Put that card into your hand if it's a land. Otherwise, put a +1/+1 counter on that creature, then put the card back or put it into " +
                "your graveyard. Then repeat this process.)"),
            Card("Overcharged Amalgam", "{2}{U}{U}", "Creature — Zombie Horror",
                "Flash\nFlying\nExploit (When this creature enters, you may sacrifice a creature.)\nWhen this creature exploits a creature, counter target spell, " +
                "activated ability, or triggered ability.", "3", "3"),
            Card("Overlord of the Balemurk", "{3}{B}{B}", "Enchantment Creature — Avatar Horror",
                "Impending 5—{1}{B} (If you cast this spell for its impending cost, it enters with five time counters and isn't a creature until the last is " +
                "removed. At the beginning of your end step, remove a time counter from it.)\nWhenever this permanent enters or attacks, mill four cards, then you " +
                "may return a non-Avatar creature card or a planeswalker card from your graveyard to your hand.", "5", "5"),
            Card("Overpowering Attack", "{3}{R}{R}", "Sorcery",
                "Freerunning {2}{R} (You may cast this spell for its freerunning cost if you dealt combat damage to a player this turn with an Assassin or " +
                "commander.)\nUntap all creatures you control that attacked this turn. If it's your main phase, there is an additional combat phase after this " +
                "phase, followed by an additional main phase."),
            Card("Overwhelming Splendor", "{6}{W}{W}", "Enchantment — Aura Curse",
                "Enchant player\nCreatures enchanted player controls lose all abilities and have base power and toughness 1/1.\nEnchanted player can't " +
                "activate abilities that aren't mana abilities or loyalty abilities."),
            Card("Overwhelming Stampede", "{3}{G}{G}", "Sorcery",
                "Until end of turn, creatures you control gain trample and get +X/+X, where X is the greatest power among creatures you control."),
            Card("Overwhelming Victory", "{4}{R}", "Instant — Lesson",
                "Overwhelming Victory deals 5 damage to target creature. Each creature you control gains trample and gets +X/+0 until end of turn, where X is the " +
                "amount of excess damage dealt this way."),
            Card("Overwrite the Multiverse", "{4}{B}{B}", "Sorcery",
                "Exile all creatures. Empower Jace X, where X is the number of creatures exiled this way. (Put that many loyalty counters on a Jace token you " +
                "control. If you don't control one, first create a blue Jace planeswalker token with \"[−1]: Surveil 1\" and \"[−3]: Draw a card.\")"),
            Card("Ovika, Enigma Goliath", "{5}{U}{R}", "Legendary Creature — Phyrexian Nightmare",
                "Flying\nWard—{3}, Pay 3 life.\nWhenever you cast a noncreature spell, create X 1/1 red Phyrexian Goblin creature tokens, where X is the mana " +
                "value of that spell. They gain haste until end of turn.", "6", "6"),
            Card("Oviya, Automech Artisan", "{3}{G}", "Legendary Creature — Human Artificer",
                "Each creature that's attacking one of your opponents has trample.\n{G}, {T}: You may put a creature or Vehicle card from your hand onto the " +
                "battlefield. If you put an artifact onto the battlefield this way, put two +1/+1 counters on it.", "1", "2"),
            Card("Owlbear Cub", "{2}{G}", "Creature — Bird Bear",
                "Mama's Coming — Whenever this creature attacks a player who controls eight or more lands, look at the top eight cards of your library. You may " +
                "put a creature card from among them onto the battlefield tapped and attacking that player. Put the rest on the bottom of your library in a random " +
                "order.", "3", "3"),
            Card("Ozai, the Phoenix King", "{2}{B}{B}{R}{R}", "Legendary Creature — Human Noble",
                "Trample, firebending 4, haste\nIf you would lose unspent mana, that mana becomes red instead.\nOzai has flying and indestructible as long as you " +
                "have six or more unspent mana.", "7", "7"),
            Card("Pact of Negation", "{0}", "Instant",
                "Counter target spell.\nAt the beginning of your next upkeep, pay {3}{U}{U}. If you don't, you lose the game."),
            Card("Padeem, Consul of Innovation", "{3}{U}", "Legendary Creature — Vedalken Artificer",
                "Artifacts you control have hexproof. (They can't be the targets of spells or abilities your opponents control.)\nAt the beginning of your upkeep, " +
                "if you control the artifact with the greatest mana value or tied for the greatest mana value, draw a card.", "1", "4"),
            Card("Palace Guard", "{2}{W}", "Creature — Human Soldier",
                "This creature can block any number of creatures.", "1", "4"),
            Card("Paladin Elizabeth Taggerdy", "{1}{R}{W}", "Legendary Creature — Human Knight",
                "Battalion — Whenever Paladin Elizabeth Taggerdy and at least two other creatures attack, draw a card, then you may put a creature card with mana " +
                "value X or less from your hand onto the battlefield tapped and attacking, where X is Paladin Elizabeth Taggerdy's power.", "3", "2"),
            Card("Paladin's Arms", "{2}{W}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +2/+1, has " +
                "ward {1}, and is a Knight in addition to its other types.\nLightbringer and Hero's Shield — Equip {4} ({4}: Attach to target creature you " +
                "control. Equip only as a sorcery.)"),
            Card("Palantír of Orthanc", "{3}", "Legendary Artifact",
                "At the beginning of your end step, put an influence counter on Palantír of Orthanc and scry 2. Then target opponent may have you draw a card. If " +
                "that player doesn't, you mill X cards, where X is the number of influence counters on Palantír of Orthanc, and that player loses life equal to " +
                "the total mana value of those cards."),
            Card("Palisade Giant", "{4}{W}{W}", "Creature — Giant Soldier",
                "All damage that would be dealt to you and other permanents you control is dealt to this creature instead.", "2", "7"),
            Card("Panharmonicon", "{4}", "Artifact",
                "If an artifact or creature entering causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time."),
            Card("Panther Habit", "{4}", "Artifact — Equipment",
                "If equipped creature would be dealt damage, prevent that damage and put that many +1/+1 counters on it.\nEquip {2}"),
            Card("Papalymo Totolymo", "{W}{B}", "Legendary Creature — Dwarf Wizard",
                "Whenever you cast a noncreature spell, Papalymo Totolymo deals 1 damage to each opponent and you gain 1 life.\n{4}, {T}, Sacrifice Papalymo " +
                "Totolymo: Each opponent who lost life this turn sacrifices a creature with the greatest power among creatures they control.", "1", "2"),
            Card("Paradox Haze", "{2}{U}", "Enchantment — Aura",
                "Enchant player\nAt the beginning of enchanted player's first upkeep each turn, that player gets an additional upkeep step after this step."),
            Card("Paradoxical Outcome", "{3}{U}", "Instant",
                "Return any number of target nonland, nontoken permanents you control to their owners' hands. Draw a card for each card returned to your hand this " +
                "way."),
            Card("Parallel Lives", "{3}{G}", "Enchantment",
                "If an effect would create one or more tokens under your control, it creates twice that many of those tokens instead."),
            Card("Parcelbeast", "{2}{G}{U}", "Creature — Elemental Beast",
                "Mutate {G}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\n{1}, {T}: Look at the top card of your library. If it's a land card, you may put it onto the " +
                "battlefield. If you don't put the card onto the battlefield, put it into your hand.", "2", "4"),
            Card("Parhelion II", "{6}{W}{W}", "Legendary Artifact — Vehicle",
                "Flying, first strike, vigilance\nWhenever Parhelion II attacks, create two 4/4 white Angel creature tokens with flying and vigilance that are " +
                "attacking.\nCrew 4 (Tap any number of creatures you control with total power 4 or more: This Vehicle becomes an artifact creature until end of " +
                "turn.)", "5", "5"),
            Card("Pariah", "{2}{W}", "Enchantment — Aura",
                "Enchant creature\nAll damage that would be dealt to you is dealt to enchanted creature instead."),
            Card("Pariah's Shield", "{5}", "Artifact — Equipment",
                "All damage that would be dealt to you is dealt to equipped creature instead.\nEquip {3}"),
            Card("Party Dude", "{G}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhen this Class enters, each player creates a Food token.\n{1}{G}: Level " +
                "2\nWhenever an artifact an opponent controls is put into a graveyard from the battlefield, draw a card.\n{4}{G}: Level 3\nWhenever one or " +
                "more of your opponents are attacked, up to one target attacking creature gets +X/+X until end of turn, where X is the number of cards in " +
                "your hand."),
            Card("Party Thrasher", "{1}{R}", "Creature — Lizard Wizard",
                "Noncreature spells you cast from exile have convoke. (Each creature you tap while casting a noncreature spell from exile pays for {1} or one mana " +
                "of that creature's color.)\nAt the beginning of your first main phase, you may discard a card. If you do, exile the top two cards of your " +
                "library, then choose one of them. You may play that card this turn.", "1", "4"),
            Card("Path of Ancestry", "", "Land",
                "This land enters tapped.\n{T}: Add one mana of any color in your commander's color identity. When that mana is spent to cast a creature spell that " +
                "shares a creature type with your commander, scry 1. (Look at the top card of your library. You may put that card on the bottom.)"),
            Card("Patriarch's Bidding", "{3}{B}{B}", "Sorcery",
                "Each player chooses a creature type. Each player returns all creature cards of a type chosen this way from their graveyard to the battlefield."),
            Card("Pawpatch Recruit", "{G}", "Creature — Rabbit Warrior",
                "Offspring {2} (You may pay an additional {2} as you cast this spell. If you do, when this creature enters, create a 1/1 token copy of " +
                "it.)\nTrample\nWhenever a creature you control becomes the target of a spell or ability an opponent controls, put a +1/+1 counter on " +
                "target creature you control other than that creature.", "2", "1"),
            Card("Peacewalker Colossus", "{3}", "Artifact — Vehicle",
                "{1}{W}: Another target Vehicle you control becomes an artifact creature until end of turn.\nCrew 4 (Tap any number of creatures you control with " +
                "total power 4 or more: This Vehicle becomes an artifact creature until end of turn.)", "6", "6"),
            Card("Pearl-Ear, Imperial Advisor", "{1}{W}{W}", "Legendary Creature — Fox Advisor",
                "Lifelink\nEnchantment spells you cast have affinity for Auras. (They cost {1} less to cast for each Aura you control.)\nWhenever you cast " +
                "an Aura spell that targets a modified permanent you control, draw a card. (Equipment, Auras you control, and counters are modifications.)", "3", "4"),
            Card("Peat Bog", "", "Land",
                "This land enters tapped with two depletion counters on it.\n{T}, Remove a depletion counter from this land: Add {B}{B}. If there are no depletion " +
                "counters on this land, sacrifice it."),
            Card("Pemmin's Aura", "{1}{U}{U}", "Enchantment — Aura",
                "Enchant creature\n{U}: Untap enchanted creature.\n{U}: Enchanted creature gains flying until end of turn.\n{U}: Enchanted creature gains shroud " +
                "until end of turn. (It can't be the target of spells or abilities.)\n{1}: Enchanted creature gets +1/-1 or -1/+1 until end of turn."),
            Card("Pendelhaven", "", "Legendary Land",
                "{T}: Add {G}.\n{T}: Target 1/1 creature gets +1/+2 until end of turn."),
            Card("Pensive Professor", "{1}{U}{U}", "Creature — Human Wizard",
                "Increment (Whenever you cast a spell, if the amount of mana you spent is greater than this creature's power or toughness, put a +1/+1 counter on " +
                "this creature.)\nWhenever one or more +1/+1 counters are put on this creature, draw a card.", "0", "2"),
            Card("Pentad Prism", "{2}", "Artifact",
                "Sunburst (This artifact enters with a charge counter on it for each color of mana spent to cast it.)\nRemove a charge counter from this artifact: " +
                "Add one mana of any color."),
            Card("Perception Bobblehead", "{3}", "Artifact — Bobblehead",
                "{T}: Add one mana of any color.\n{3}, {T}: Look at the top X cards of your library, where X is the number of Bobbleheads you control. You may " +
                "cast a spell with mana value 3 or less from among them without paying its mana cost. Put the rest on the bottom of your library in a random order."),
            Card("Peregrin Took", "{2}{G}", "Legendary Creature — Halfling Citizen",
                "If one or more tokens would be created under your control, those tokens plus an additional Food token are created instead. (It's an artifact with " +
                "\"{2}, {T}, Sacrifice this token: You gain 3 life.\")\nSacrifice three Foods: Draw a card.", "2", "3"),
            Card("Peregrine Drake", "{4}{U}", "Creature — Drake",
                "Flying\nWhen this creature enters, untap up to five lands.", "2", "3"),
            Card("Perplex", "{1}{U}{B}", "Instant",
                "Counter target spell unless its controller discards their hand.\nTransmute {1}{U}{B} ({1}{U}{B}, Discard this card: Search your library for a " +
                "card with the same mana value as this card, reveal it, put it into your hand, then shuffle. Transmute only as a sorcery.)"),
            Card("Persistent Petitioners", "{1}{U}", "Creature — Human Advisor",
                "{1}, {T}: Target player mills a card. (They put the top card of their library into their graveyard.)\nTap four untapped Advisors you control: " +
                "Target player mills twelve cards.\nA deck can have any number of cards named Persistent Petitioners.", "1", "3"),
            Card("Pest Infestation", "{X}{X}{G}", "Sorcery",
                "Destroy up to X target artifacts and/or enchantments. Create twice X 1/1 black and green Pest creature tokens with \"When this token dies, you " +
                "gain 1 life.\""),
            Card("Pest Rescuer", "{2}{G}", "Creature — Dryad Druid",
                "At the beginning of each upkeep, if you don't control a Pest creature token, create a 1/1 black and green Pest creature token with \"When this " +
                "token dies, you gain 1 life.\"\nIf you would gain life, you gain that much life plus 1 instead.", "2", "2"),
            Card("Peter Parker's Camera", "{1}", "Artifact",
                "This artifact enters with three film counters on it.\n{2}, {T}, Remove a film counter from this artifact: Copy target activated or triggered " +
                "ability you control. You may choose new targets for the copy."),
            Card("Petrify", "{1}{W}", "Enchantment — Aura",
                "Enchant artifact or creature\nEnchanted permanent can't attack or block, and its activated abilities can't be activated."),
            Card("Phelia, Exuberant Shepherd", "{1}{W}", "Legendary Creature — Dog",
                "Flash\nWhenever Phelia attacks, exile up to one other target nonland permanent. At the beginning of the next end step, return that card to the " +
                "battlefield under its owner's control. If it entered under your control, put a +1/+1 counter on Phelia.", "2", "2"),
            Card("Phial of Galadriel", "{3}", "Legendary Artifact",
                "If you would draw a card while you have no cards in hand, draw two cards instead.\nIf you would gain life while you have 5 or less life, you gain " +
                "twice that much life instead.\n{T}: Add one mana of any color."),
            Card("Phyrexian Atlas", "{3}", "Artifact",
                "{T}: Add one mana of any color.\nCorrupted — Whenever this artifact becomes tapped, each opponent who has three or more poison counters loses 1 " +
                "life."),
            Card("Phyrexian Awakening", "{2}{W}", "Enchantment",
                "When this enchantment enters, incubate 4. (Create an Incubator token with four +1/+1 counters on it and \"{2}: Transform this token.\" It " +
                "transforms into a 0/0 Phyrexian artifact creature.)\nPhyrexians you control have vigilance."),
            Card("Phyrexian Dragon Engine", "{3}", "Artifact Creature — Phyrexian Dragon",
                "Double strike\nWhen this creature enters from your graveyard, you may discard your hand. If you do, draw three cards.\nUnearth {3}{R}{R}\n(Melds " +
                "with Mishra, Claimed by Gix.)", "2", "2"),
            Card("Phyrexian Dreadnought", "{1}", "Artifact Creature — Phyrexian Dreadnought",
                "Trample\nWhen this creature enters, sacrifice it unless you sacrifice any number of creatures with total power 12 or greater.", "12", "12"),
            Card("Phyrexian Fleshgorger", "{7}", "Artifact Creature — Phyrexian Wurm",
                "Prototype {1}{B}{B} — 3/3 (You may cast this spell with different mana cost, color, and size. It keeps its abilities and types.)\nMenace, " +
                "lifelink\nWard—Pay life equal to this creature's power.", "7", "5"),
            Card("Phyrexian Obliterator", "{B}{B}{B}{B}", "Creature — Phyrexian Horror",
                "Trample\nWhenever a source deals damage to this creature, that source's controller sacrifices that many permanents of their choice.", "5", "5"),
            Card("Phyrexian Processor", "{4}", "Artifact",
                "As this artifact enters, pay any amount of life.\n{4}, {T}: Create an X/X black Phyrexian Minion creature token, where X is the life paid " +
                "as this artifact entered."),
            Card("Phyrexian Revoker", "{2}", "Artifact Creature — Phyrexian Horror",
                "As this creature enters, choose a nonland card name.\nActivated abilities of sources with the chosen name can't be activated.", "2", "1"),
            Card("Phyrexian Scriptures", "{2}{B}{B}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Put a +1/+1 counter on up to one target creature. " +
                "That creature becomes an artifact in addition to its other types.\nII — Destroy all nonartifact creatures.\nIII — Exile all opponents' graveyards."),
            Card("Phyrexian Soulgorger", "{3}", "Snow Artifact Creature — Phyrexian Construct",
                "Cumulative upkeep—Sacrifice a creature. (At the beginning of your upkeep, put an age counter on this permanent, then sacrifice it unless you pay " +
                "its upkeep cost for each age counter on it.)", "8", "8"),
            Card("Phyrexian Swarmlord", "{4}{G}{G}", "Creature — Phyrexian Insect Horror",
                "Infect (This creature deals damage to creatures in the form of -1/-1 counters and to players in the form of poison counters.)\nAt the beginning " +
                "of your upkeep, create a 1/1 green Phyrexian Insect creature token with infect for each poison counter your opponents have.", "4", "4"),
            Card("Phyrexian Unlife", "{2}{W}", "Enchantment",
                "You don't lose the game for having 0 or less life.\nAs long as you have 0 or less life, all damage is dealt to you as though its source " +
                "had infect. (Damage is dealt to you in the form of poison counters.)"),
            Card("Phytotitan", "{4}{G}{G}", "Creature — Plant Elemental",
                "When this creature dies, return it to the battlefield tapped under its owner's control at the beginning of their next upkeep.", "7", "2"),
            Card("Pia Nalaar, Consul of Revival", "{R}{W}", "Legendary Creature — Human Artificer",
                "Thopters you control have haste.\nWhenever you play a land from exile or cast a spell from exile, create a 1/1 colorless Thopter artifact " +
                "creature token with flying.", "2", "3"),
            Card("Pia's Revolution", "{2}{R}", "Enchantment",
                "Whenever a nontoken artifact is put into your graveyard from the battlefield, return that card to your hand unless target opponent has " +
                "this enchantment deal 3 damage to them."),
            Card("Pilfer", "{1}{B}", "Sorcery",
                "Target opponent reveals their hand. You choose a nonland card from it. That player discards that card."),
            Card("Pili-Pala", "{2}", "Artifact Creature — Scarecrow",
                "Flying\n{2}, {Q}: Add one mana of any color. ({Q} is the untap symbol.)", "1", "1"),
            Card("Pillage the Bog", "{B}{G}", "Sorcery",
                "Look at the top X cards of your library, where X is twice the number of lands you control. Put one of them into your hand and the rest on the " +
                "bottom of your library in a random order.\nPlot {1}{B}{G} (You may pay {1}{B}{G} and exile this card from your hand. Cast it as a sorcery on a " +
                "later turn without paying its mana cost. Plot only as a sorcery.)"),
            Card("Piper Wright, Publick Reporter", "{1}{U}", "Legendary Creature — Human Detective",
                "Whenever Piper Wright deals combat damage to a player, investigate that many times. (To investigate, create a Clue token. It's an artifact with " +
                "\"{2}, Sacrifice this token: Draw a card.\")\nWhenever you sacrifice a Clue, put a +1/+1 counter on target creature you control.", "1", "2"),
            Card("Pippin, Guard of the Citadel", "{W}{U}", "Legendary Creature — Halfling Soldier",
                "Vigilance, ward {1}\n{T}: Another target creature you control gains protection from the card type of your choice until end of turn. (It can't be " +
                "blocked, targeted, dealt damage, enchanted, or equipped by anything of that type.)", "2", "2"),
            Card("Pippin, Warden of Isengard", "{B}{G}", "Legendary Creature — Halfling Advisor",
                "Partner with Merry, Warden of Isengard (When this creature enters, target player may put Merry into their hand from their library, then " +
                "shuffle.)\n{1}, {T}: Create a Food token.\n{T}, Sacrifice four Foods: Other creatures you control get +3/+3 and gain haste until end of turn. " +
                "Activate only as a sorcery.", "2", "2"),
            Card("Pit of Offerings", "", "Land — Cave",
                "This land enters tapped.\nWhen this land enters, exile up to three target cards from graveyards.\n{T}: Add {C}.\n{T}: Add one mana of any of the " +
                "exiled cards' colors."),
            Card("Pithing Needle", "{1}", "Artifact",
                "As this artifact enters, choose a card name.\nActivated abilities of sources with the chosen name can't be activated unless they're mana " +
                "abilities."),
            Card("Pitiless Carnage", "{3}{B}", "Sorcery",
                "Sacrifice any number of permanents you control, then draw that many cards.\nPlot {1}{B}{B} (You may pay {1}{B}{B} and exile this card from your " +
                "hand. Cast it as a sorcery on a later turn without paying its mana cost. Plot only as a sorcery.)"),
            Card("Plagon, Lord of the Beach", "{2}{U}", "Legendary Creature — Starfish Wizard",
                "When Plagon enters, draw a card for each creature you control with toughness greater than its power.\n{W/U}: Target creature you control assigns " +
                "combat damage equal to its toughness rather than its power this turn.", "0", "3"),
            Card("Plague Drone", "{3}{B}", "Creature — Demon",
                "Flying\nRot Fly — If an opponent would gain life, that player loses that much life instead.", "3", "3"),
            Card("Plague Reaver", "{2}{B}", "Creature — Beast",
                "At the beginning of your end step, sacrifice each other creature you control.\nDiscard two cards, Sacrifice this creature: Choose target " +
                "opponent. Return this creature to the battlefield under that player's control at the beginning of their next upkeep.", "6", "5"),
            Card("Plaguecrafter", "{2}{B}", "Creature — Human Shaman",
                "When this creature enters, each player sacrifices a creature or planeswalker of their choice. Each player who can't discards a card.", "3", "2"),
            Card("Planar Atlas", "{2}", "Artifact",
                "This artifact enters tapped.\nWhen this artifact enters, you may look at the top four cards of your library. If you do, reveal up to one land " +
                "card from among them, then put that card on top of your library and the rest on the bottom in a random order.\n{T}: Add {C}."),
            Card("Planar Chaos", "{2}{R}", "Enchantment",
                "At the beginning of your upkeep, flip a coin. If you lose the flip, sacrifice this enchantment.\nWhenever a player casts a spell, that player " +
                "flips a coin. If they lose the flip, counter that spell."),
            Card("Planar Disruption", "{1}{W}", "Enchantment — Aura",
                "Enchant artifact, creature, or planeswalker\nEnchanted permanent can't attack or block, and its activated abilities can't be activated."),
            Card("Planar Genesis", "{G}{U}", "Instant",
                "Look at the top four cards of your library. You may put a land card from among them onto the battlefield tapped. If you don't, put a card from " +
                "among them into your hand. Put the rest on the bottom of your library in a random order."),
            Card("Planar Nexus", "", "Land",
                "This land is every nonbasic land type. (Nonbasic land types include Cave, Desert, Gate, Lair, Locus, Mine, Power-Plant, Sphere, Tower, and " +
                "Urza's.)\n{T}: Add {C}.\n{1}, {T}: Add one mana of any color."),
            Card("Planetary Annihilation", "{3}{R}{R}", "Sorcery",
                "Each player chooses six lands they control, then sacrifices the rest. Planetary Annihilation deals 6 damage to each creature."),
            Card("Planewide Celebration", "{5}{G}{G}", "Sorcery",
                "Choose four. You may choose the same mode more than once.\n• Create a 2/2 Citizen creature token that's all colors.\n• Return target permanent " +
                "card from your graveyard to your hand.\n• Proliferate.\n• You gain 4 life."),
            Card("Plate Armor", "{2}{W}", "Artifact — Equipment",
                "Equipped creature gets +3/+3 and has ward {1}. (Whenever equipped creature becomes the target of a spell or ability an opponent controls, counter " +
                "it unless that player pays {1}.)\nEquip {3}. This ability costs {1} less to activate for each other Equipment you control. ({3}: Attach to target " +
                "creature you control. Equip only as a sorcery.)"),
            Card("Plaxcaster Frogling", "{1}{G}{U}", "Creature — Frog Mutant",
                "Graft 3 (This creature enters with three +1/+1 counters on it. Whenever another creature enters, you may move a +1/+1 counter from this creature " +
                "onto it.)\n{2}: Target creature with a +1/+1 counter on it gains shroud until end of turn. (It can't be the target of spells or abilities.)", "0", "0"),
            Card("Plaza of Heroes", "", "Land",
                "{T}: Add {C}.\n{T}: Add one mana of any color. Spend this mana only to cast a legendary spell.\n{T}: Add one mana of any color among legendary " +
                "permanents you control.\n{3}, {T}, Exile this land: Target legendary creature gains hexproof and indestructible until end of turn."),
            Card("Plea for Power", "{3}{U}", "Sorcery",
                "Will of the council — Starting with you, each player votes for time or knowledge. If time gets more votes, take an extra turn after this one. If " +
                "knowledge gets more votes or the vote is tied, draw three cards."),
            Card("Plumb the Forbidden", "{1}{B}", "Instant",
                "As an additional cost to cast this spell, you may sacrifice one or more creatures. When you do, copy this spell for each creature sacrificed this " +
                "way.\nYou draw a card and lose 1 life."),
            Card("Polliwallop", "{3}{G}", "Instant",
                "Affinity for Frogs (This spell costs {1} less to cast for each Frog you control.)\nTarget creature you control deals damage equal to twice its " +
                "power to target creature you don't control."),
            Card("Pollywog Symbiote", "{1}{U}", "Creature — Frog",
                "Each creature spell you cast costs {1} less to cast if it has mutate.\nWhenever you cast a creature spell, if it has mutate, draw a card, then " +
                "discard a card.", "1", "3"),
            Card("Polymorph", "{3}{U}", "Sorcery",
                "Destroy target creature. It can't be regenerated. Its controller reveals cards from the top of their library until they reveal a creature card. " +
                "The player puts that card onto the battlefield, then shuffles all other cards revealed this way into their library."),
            Card("Polymorphist's Jest", "{1}{U}{U}", "Instant",
                "Until end of turn, each creature target player controls loses all abilities and becomes a blue Frog with base power and toughness 1/1."),
            Card("Port Razer", "{3}{R}{R}", "Creature — Orc Pirate",
                "Whenever this creature deals combat damage to a player, untap each creature you control. After this phase, there is an additional combat " +
                "phase.\nThis creature can't attack a player it has already attacked this turn.", "4", "4"),
            Card("Portent", "{U}", "Sorcery",
                "Look at the top three cards of target player's library, then put them back in any order. You may have that player shuffle.\nDraw a card at the " +
                "beginning of the next turn's upkeep."),
            Card("Possession Engine", "{3}{U}{U}", "Artifact — Vehicle",
                "When this Vehicle enters, gain control of target creature an opponent controls for as long as you control this Vehicle. That creature can't " +
                "attack or block for as long as you control this Vehicle.\nCrew 3", "5", "5"),
            Card("Pouncing Shoreshark", "{4}{U}", "Creature — Shark Beast",
                "Mutate {3}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nFlash\nWhenever this creature mutates, you may return target creature an opponent controls to its " +
                "owner's hand.", "4", "3"),
            Card("Power Artifact", "{U}{U}", "Enchantment — Aura",
                "Enchant artifact\nEnchanted artifact's activated abilities cost {2} less to activate. This effect can't reduce the mana in that cost to " +
                "less than one mana."),
            Card("Power Sink", "{X}{U}", "Instant",
                "Counter target spell unless its controller pays {X}. If that player doesn't, they tap all lands with mana abilities they control and lose " +
                "all unspent mana."),
            Card("Powerbalance", "{R}{R}", "Enchantment",
                "Whenever an opponent casts a spell, you may reveal the top card of your library. If you do, you may cast that card without paying its mana cost " +
                "if the two spells have the same mana value."),
            Card("Pox", "{B}{B}{B}", "Sorcery",
                "Each player loses a third of their life, then discards a third of the cards in their hand, then sacrifices a third of the creatures they " +
                "control of their choice, then sacrifices a third of the lands they control of their choice. Round up each time."),
            Card("Pox Plague", "{B}{B}{B}{B}{B}", "Sorcery",
                "Each player loses half their life, then discards half the cards in their hand, then sacrifices half the permanents they control of their choice. " +
                "Round down each time."),
            Card("Practiced Offense", "{2}{W}", "Sorcery",
                "Put a +1/+1 counter on each creature target player controls. Target creature gains your choice of double strike or lifelink until end of " +
                "turn.\nFlashback {1}{W} (You may cast this card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Praetor's Grasp", "{1}{B}{B}", "Sorcery",
                "Search target opponent's library for a card and exile it face down. Then that player shuffles. You may play that card for as long as it remains " +
                "exiled."),
            Card("Preacher of the Schism", "{2}{B}", "Creature — Vampire Cleric",
                "Deathtouch\nWhenever this creature attacks the player with the most life or tied for most life, create a 1/1 white Vampire creature token with " +
                "lifelink.\nWhenever this creature attacks while you have the most life or are tied for most life, you draw a card and you lose 1 life.", "2", "4"),
            Card("Predators' Hour", "{1}{B}", "Sorcery",
                "Until end of turn, creatures you control gain menace and \"Whenever this creature deals combat damage to a player, exile the top card of that " +
                "player's library face down. You may look at and play that card for as long as it remains exiled, and you may spend mana as though it were mana of " +
                "any color to cast that spell.\""),
            Card("Preeminent Captain", "{2}{W}", "Creature — Kithkin Soldier",
                "First strike (This creature deals combat damage before creatures without first strike.)\nWhenever this creature attacks, you may put a Soldier " +
                "creature card from your hand onto the battlefield tapped and attacking.", "2", "2"),
            Card("Price of Fame", "{3}{B}", "Instant",
                "This spell costs {2} less to cast if it targets a legendary creature.\nDestroy target creature.\nSurveil 2. (Look at the top two cards of your " +
                "library, then put any number of them into your graveyard and the rest on top of your library in any order.)"),
            Card("Primal Empathy", "{1}{G}{U}", "Enchantment",
                "At the beginning of your upkeep, draw a card if you control a creature with the greatest power among creatures on the battlefield. Otherwise, put " +
                "a +1/+1 counter on a creature you control."),
            Card("Primal Surge", "{8}{G}{G}", "Sorcery",
                "Exile the top card of your library. If it's a permanent card, you may put it onto the battlefield. If you do, repeat this process."),
            Card("Primal Vigor", "{4}{G}", "Enchantment",
                "If one or more tokens would be created, twice that many of those tokens are created instead.\nIf one or more +1/+1 counters would be put on a " +
                "creature, twice that many +1/+1 counters are put on that creature instead."),
            Card("Primo, the Unbounded", "{X}{G}{G}{U}", "Legendary Creature — Fractal Wolf",
                "Trample\nPrimo enters with twice X +1/+1 counters on it.\nWhenever one or more creatures you control with base power 0 deal combat damage to a " +
                "player, create a 0/0 green and blue Fractal creature token. Put a number of +1/+1 counters on it equal to the damage dealt.", "0", "0"),
            Card("Prismari Charm", "{U}{R}", "Instant",
                "Choose one —\n• Surveil 2, then draw a card.\n• Prismari Charm deals 1 damage to each of one or two targets.\n• Return target nonland permanent " +
                "to its owner's hand."),
            Card("Prize Pig", "{1}{G}", "Creature — Boar",
                "Whenever you gain life, put that many ribbon counters on this creature. Then if there are three or more ribbon counters on this creature, remove " +
                "those counters and untap it.\n{T}: Add one mana of any color.", "0", "3"),
            Card("Prized Unicorn", "{3}{G}", "Creature — Unicorn",
                "All creatures able to block this creature do so.", "2", "2"),
            Card("Prodigy's Prototype", "{1}{W}{U}", "Artifact — Vehicle",
                "Whenever one or more Vehicles you control attack, create a 1/1 colorless Pilot creature token with \"This token crews Vehicles as though its " +
                "power were 2 greater.\"\nCrew 2 (Tap any number of creatures you control with total power 2 or more: This Vehicle becomes an artifact creature " +
                "until end of turn.)", "3", "4"),
            Card("Profane Command", "{X}{B}{B}", "Sorcery",
                "Choose two —\n• Target player loses X life.\n• Return target creature card with mana value X or less from your graveyard to the battlefield.\n• " +
                "Target creature gets -X/-X until end of turn.\n• Up to X target creatures gain fear until end of turn. (They can't be blocked except by artifact " +
                "creatures and/or black creatures.)"),
            Card("Professional Face-Breaker", "{2}{R}", "Creature — Human Warrior",
                "Menace\nWhenever one or more creatures you control deal combat damage to a player, create a Treasure token.\nSacrifice a Treasure: Exile the top " +
                "card of your library. You may play that card this turn.", "2", "3"),
            Card("Professor Onyx", "{4}{B}{B}", "Legendary Planeswalker — Liliana",
                "Magecraft — Whenever you cast or copy an instant or sorcery spell, each opponent loses 2 life and you gain 2 life.\n+1: You lose 1 life. Look at " +
                "the top three cards of your library. Put one of them into your hand and the rest into your graveyard.\n−3: Each opponent sacrifices a creature " +
                "with the greatest power among creatures that player controls.\n−8: Each opponent may discard a card. If they don't, they lose 3 life. Repeat this " +
                "process six more times.", loyalty: 5),
            Card("Progenitor Exarch", "{X}{X}{W}", "Creature — Phyrexian Cat Cleric",
                "When this creature enters, incubate 3 X times. (To incubate 3, create an Incubator token with three +1/+1 counters on it and \"{2}: " +
                "Transform this token.\" It transforms into a 0/0 Phyrexian artifact creature.)\n{T}: Transform target Incubator token you control.", "1", "2"),
            Card("Promise of Loyalty", "{4}{W}", "Sorcery",
                "Each player puts a vow counter on a creature they control and sacrifices the rest. Each of those creatures can't attack you or planeswalkers you " +
                "control for as long as it has a vow counter on it."),
            Card("Propaganda", "{2}{U}", "Enchantment",
                "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."),
            Card("Prophet of the Scarab", "{4}{U}", "Creature — Zombie Wizard",
                "Vigilance\nWhen this creature enters, draw cards equal to the number of Zombies you control or the number of Zombie cards in your graveyard, " +
                "whichever is greater.", "3", "4"),
            Card("Prosper, Tome-Bound", "{2}{B}{R}", "Legendary Creature — Tiefling Warlock",
                "Deathtouch\nMystic Arcanum — At the beginning of your end step, exile the top card of your library. Until the end of your next turn, you may play " +
                "that card.\nPact Boon — Whenever you play a card from exile, create a Treasure token.", "1", "4"),
            Card("Prossh, Skyraider of Kher", "{3}{B}{R}{G}", "Legendary Creature — Dragon",
                "When you cast this spell, create X 0/1 red Kobold creature tokens named Kobolds of Kher Keep, where X is the amount of mana spent to cast " +
                "it.\nFlying\nSacrifice another creature: Prossh gets +1/+0 until end of turn.", "5", "5"),
            Card("Protean Hulk", "{5}{G}{G}", "Creature — Beast",
                "When this creature dies, search your library for any number of creature cards with total mana value 6 or less, put them onto the battlefield, " +
                "then shuffle.", "6", "6"),
            Card("Protean Hydra", "{X}{G}", "Creature — Hydra",
                "This creature enters with X +1/+1 counters on it.\nIf damage would be dealt to this creature, prevent that damage and remove that many " +
                "+1/+1 counters from it.\nWhenever a +1/+1 counter is removed from this creature, put two +1/+1 counters on it at the beginning of the " +
                "next end step.", "0", "0"),
            Card("Protection Racket", "{2}{B}", "Enchantment",
                "At the beginning of your upkeep, repeat the following process for each opponent in turn order. Reveal the top card of your library. That " +
                "player may pay life equal to that card's mana value. If they do, exile that card. Otherwise, put it into your hand."),
            Card("Proteus Staff", "{3}", "Artifact",
                "{2}{U}, {T}: Put target creature on the bottom of its owner's library. That creature's controller reveals cards from the top of their library " +
                "until they reveal a creature card. The player puts that card onto the battlefield and the rest on the bottom of their library in any order. " +
                "Activate only as a sorcery."),
            Card("Psychomancer", "{1}{B}", "Artifact Creature — Necron Wizard",
                "Flying\nHarbinger of Despair — Whenever this creature or another nontoken artifact you control is put into a graveyard from the battlefield or is " +
                "put into exile from the battlefield, target opponent loses 1 life and you gain 1 life.", "1", "1"),
            Card("PuPu UFO", "{2}", "Artifact Creature — Construct Alien",
                "Flying\n{T}: You may put a land card from your hand onto the battlefield.\n{3}: Until end of turn, this creature's base power becomes equal to " +
                "the number of Towns you control.", "0", "4"),
            Card("Pugnacious Hammerskull", "{2}{G}", "Creature — Dinosaur",
                "Whenever this creature attacks while you don't control another Dinosaur, put a stun counter on it. (If a permanent with a stun counter would " +
                "become untapped, remove one from it instead.)", "6", "6"),
            Card("Puresteel Paladin", "{W}{W}", "Creature — Human Knight",
                "Whenever an Equipment you control enters, you may draw a card.\nMetalcraft — Equipment you control have equip {0} as long as you control three or " +
                "more artifacts.", "2", "2"),
            Card("Purphoros, Bronze-Blooded", "{4}{R}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to red is less than five, Purphoros isn't a creature.\nOther creatures you control have haste.\n{2}{R}: " +
                "You may put a red creature card or an artifact creature card from your hand onto the battlefield. Sacrifice it at the beginning of the next end " +
                "step.", "7", "6"),
            Card("Purphoros, God of the Forge", "{3}{R}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to red is less than five, Purphoros isn't a creature.\nWhenever another creature you control enters, " +
                "Purphoros deals 2 damage to each opponent.\n{2}{R}: Creatures you control get +1/+0 until end of turn.", "6", "5"),
            Card("Pursue the Past", "{R}{W}", "Sorcery",
                "You gain 2 life. You may discard a card. If you do, draw two cards.\nFlashback {2}{R}{W} (You may cast this card from your graveyard for its " +
                "flashback cost. Then exile it.)"),
            Card("Pym Particles", "{U}", "Sorcery",
                "Target creature gains vigilance until end of turn and can't be blocked this turn.\nDraw a card."),
            Card("Pyroblast", "{R}", "Instant",
                "Choose one —\n• Counter target spell if it's blue.\n• Destroy target permanent if it's blue."),
            Card("Pyromancer's Goggles", "{5}", "Legendary Artifact",
                "{T}: Add {R}. When that mana is spent to cast a red instant or sorcery spell, copy that spell and you may choose new targets for the copy."),
            Card("Qala, Ajani's Pridemate", "{3}{W}", "Legendary Creature — Cat Warrior",
                "Whenever Qala attacks, other attacking creatures you control get +X/+0 until end of turn, where X is the number of counters on Qala.\nWhenever " +
                "you gain life, put a +1/+1 counter on Qala.\n{3}{W}: You gain 1 life.", "3", "3"),
            Card("Quantum Riddler", "{3}{U}{U}", "Creature — Sphinx",
                "Flying\nWhen this creature enters, draw a card.\nAs long as you have one or fewer cards in hand, if you would draw one or more cards, you " +
                "draw that many cards plus one instead.\nWarp {1}{U}", "4", "6"),
            Card("Quartzwood Crasher", "{2}{R}{R}{G}", "Creature — Dinosaur Beast",
                "Trample\nWhenever one or more creatures you control with trample deal combat damage to a player, create an X/X green Dinosaur Beast creature " +
                "token with trample, where X is the amount of damage those creatures dealt to that player.", "6", "6"),
            Card("Queen Allenal of Ruadach", "{G}{W}{W}", "Legendary Creature — Elf Noble",
                "Queen Allenal of Ruadach's power and toughness are each equal to the number of creatures you control.\nIf one or more creature tokens would be " +
                "created under your control, those tokens plus a 1/1 white Soldier creature token are created instead.", "*", "*"),
            Card("Queen Marchesa", "{1}{R}{W}{B}", "Legendary Creature — Human Assassin",
                "Deathtouch, haste\nWhen Queen Marchesa enters, you become the monarch.\nAt the beginning of your upkeep, if an opponent is the monarch, create a " +
                "1/1 black Assassin creature token with deathtouch and haste.", "3", "3"),
            Card("Quest for Pure Flame", "{R}", "Enchantment",
                "Whenever a source you control deals damage to an opponent, you may put a quest counter on this enchantment.\nRemove four quest counters " +
                "from this enchantment and sacrifice it: If any source you control would deal damage to a permanent or player this turn, it deals double " +
                "that damage to that permanent or player instead."),
            Card("Questing Beast", "{2}{G}{G}", "Legendary Creature — Beast",
                "Vigilance, deathtouch, haste\nQuesting Beast can't be blocked by creatures with power 2 or less.\nCombat damage that would be dealt by creatures " +
                "you control can't be prevented.\nWhenever Questing Beast deals combat damage to an opponent, it deals that much damage to target planeswalker " +
                "that player controls.", "4", "4"),
            Card("Quicken", "{U}", "Instant",
                "The next sorcery spell you cast this turn can be cast as though it had flash. (It can be cast any time you could cast an instant.)\nDraw a card."),
            Card("Quintorius Kand", "{3}{R}{W}", "Legendary Planeswalker — Quintorius",
                "Whenever you cast a spell from exile, Quintorius Kand deals 2 damage to each opponent and you gain 2 life.\n+1: Create a 3/2 red and white Spirit " +
                "creature token.\n−3: Discover 4.\n−6: Exile any number of target cards from your graveyard. Add {R} for each card exiled this way. You may play " +
                "those cards this turn.", loyalty: 4),
            Card("Quirion Beastcaller", "{1}{G}", "Creature — Dryad Warrior",
                "Whenever you cast a creature spell, put a +1/+1 counter on this creature.\nWhen this creature dies, distribute X +1/+1 counters among any number " +
                "of target creatures you control, where X is the number of +1/+1 counters on this creature.", "2", "2"),
            Card("Quistis Trepe", "{2}{U}", "Legendary Creature — Human Wizard",
                "Blue Magic — When Quistis Trepe enters, you may cast target instant or sorcery card from a graveyard, and mana of any type can be spent to cast " +
                "that spell. If that spell would be put into a graveyard, exile it instead.", "2", "2"),
            Card("Rabble Rousing", "{4}{W}", "Enchantment",
                "Hideaway 5 (When this enchantment enters, look at the top five cards of your library, exile one face down, then put the rest on the bottom in a " +
                "random order.)\nWhenever you attack with one or more creatures, create that many 1/1 green and white Citizen creature tokens. Then if you control " +
                "ten or more creatures, you may play the exiled card without paying its mana cost."),
            Card("Radagast of Rhosgobel", "{2}{G}{G}", "Legendary Creature — Avatar Wizard",
                "The first creature spell you cast each turn costs {2} less to cast and can be cast as though it had flash.", "2", "5"),
            Card("Radha, Heart of Keld", "{1}{R}{G}", "Legendary Creature — Elf Warrior",
                "During your turn, Radha has first strike.\nYou may look at the top card of your library any time, and you may play lands from the top of your " +
                "library.\n{4}{R}{G}: Radha gets +X/+X until end of turn, where X is the number of lands you control.", "3", "3"),
            Card("Radiant Scrollwielder", "{2}{R}{W}", "Creature — Dwarf Cleric",
                "Instant and sorcery spells you control have lifelink.\nAt the beginning of your upkeep, exile an instant or sorcery card at random from your " +
                "graveyard. You may cast it this turn. If a spell cast this way would be put into your graveyard, exile it instead.", "2", "4"),
            Card("Radiant Solar", "{5}{W}", "Creature — Angel",
                "Flying, lifelink\nWhenever this creature or another nontoken creature you control enters, venture into the dungeon. (Enter the first room or " +
                "advance to the next room.)\n{W}, Discard this card: Venture into the dungeon and you gain 3 life.", "3", "6"),
            Card("Raffine, Scheming Seer", "{W}{U}{B}", "Legendary Creature — Sphinx Demon",
                "Flying, ward {1}\nWhenever you attack, target attacking creature connives X, where X is the number of attacking creatures. (Draw X cards, then " +
                "discard X cards. Put a +1/+1 counter on that creature for each nonland card discarded this way.)", "1", "4"),
            Card("Ragavan, Nimble Pilferer", "{R}", "Legendary Creature — Monkey Pirate",
                "Whenever Ragavan deals combat damage to a player, create a Treasure token and exile the top card of that player's library. Until end of turn, you " +
                "may cast that card.\nDash {1}{R} (You may cast this spell for its dash cost. If you do, it gains haste, and it's returned from the battlefield to " +
                "its owner's hand at the beginning of the next end step.)", "2", "1"),
            Card("Raggadragga, Goreguts Boss", "{2}{R}{G}", "Legendary Creature — Human Boar",
                "Each creature you control with a mana ability gets +2/+2.\nWhenever a creature you control with a mana ability attacks, untap it.\nWhenever you " +
                "cast a spell, if at least seven mana was spent to cast it, untap target creature. It gets +7/+7 and gains trample until end of turn.", "4", "4"),
            Card("Raging Ravine", "", "Land",
                "This land enters tapped.\n{T}: Add {R} or {G}.\n{2}{R}{G}: Until end of turn, this land becomes a 3/3 red and green Elemental creature with " +
                "\"Whenever this creature attacks, put a +1/+1 counter on it.\" It's still a land."),
            Card("Raid Bombardment", "{2}{R}", "Enchantment",
                "Whenever a creature you control with power 2 or less attacks, this enchantment deals 1 damage to the player or planeswalker that creature is " +
                "attacking."),
            Card("Raise the Alarm", "{1}{W}", "Instant",
                "Create two 1/1 white Soldier creature tokens."),
            Card("Raise the Draugr", "{1}{B}", "Instant",
                "Choose one —\n• Return target creature card from your graveyard to your hand.\n• Return two target creature cards that share a creature type from " +
                "your graveyard to your hand."),
            Card("Raiyuu, Storm's Edge", "{2}{R}{W}", "Legendary Creature — Human Samurai",
                "First strike\nWhenever a Samurai or Warrior you control attacks alone, untap it. If it's the first combat phase of the turn, there is an " +
                "additional combat phase after this phase.", "3", "3"),
            Card("Rakdos Charm", "{B}{R}", "Instant",
                "Choose one —\n• Exile target player's graveyard.\n• Destroy target artifact.\n• Each creature deals 1 damage to its controller."),
            Card("Rakdos, Lord of Riots", "{B}{B}{R}{R}", "Legendary Creature — Demon",
                "You can't cast Rakdos unless an opponent lost life this turn.\nFlying, trample\nCreature spells you cast cost {1} less to cast for each 1 life " +
                "your opponents have lost this turn.", "6", "6"),
            Card("Rakdos, Patron of Chaos", "{4}{B}{R}", "Legendary Creature — Demon",
                "Flying, trample\nAt the beginning of your end step, target opponent may sacrifice two nonland, nontoken permanents of their choice. If they " +
                "don't, you draw two cards.", "6", "6"),
            Card("Rakshasa Debaser", "{4}{B}{B}", "Creature — Demon",
                "Whenever this creature attacks, put target creature card from defending player's graveyard onto the battlefield under your control.\nEncore " +
                "{6}{B}{B} ({6}{B}{B}, Exile this card from your graveyard: For each opponent, create a token copy that attacks that opponent this turn if able. " +
                "They gain haste. Sacrifice them at the beginning of the next end step. Activate only as a sorcery.)", "6", "6"),
            Card("Ram Through", "{1}{G}", "Instant",
                "Target creature you control deals damage equal to its power to target creature you don't control. If the creature you control has trample, excess " +
                "damage is dealt to that creature's controller instead."),
            Card("Ramos, Dragon Engine", "{6}", "Legendary Artifact Creature — Dragon",
                "Flying\nWhenever you cast a spell, put a +1/+1 counter on Ramos for each of that spell's colors.\nRemove five +1/+1 counters from Ramos: Add " +
                "{W}{W}{U}{U}{B}{B}{R}{R}{G}{G}. Activate only once each turn.", "4", "4"),
            Card("Rampaging Aetherhood", "{4}{G}", "Creature — Snake Hydra",
                "Trample, ward {2}\nAt the beginning of your upkeep, you get an amount of {E} (energy counters) equal to this creature's power. Then you " +
                "may pay one or more {E}. If you do, put that many +1/+1 counters on this creature.", "4", "4"),
            Card("Rampaging War Mammoth", "{5}{R}{R}", "Creature — Elephant",
                "Trample\nCycling {X}{2}{R} ({X}{2}{R}, Discard this card: Draw a card.)\nWhen you cycle this card, destroy up to X target artifacts.", "9", "7"),
            Card("Rampaging Yao Guai", "{X}{G}{G}{G}", "Creature — Bear Mutant",
                "Vigilance, trample\nThis creature enters with X +1/+1 counters on it.\nWhen this creature enters, destroy any number of target artifacts and/or " +
                "enchantments with total mana value X or less.", "2", "2"),
            Card("Rampant Rejuvenator", "{3}{G}", "Creature — Plant Hydra",
                "This creature enters with two +1/+1 counters on it.\nWhen this creature dies, search your library for up to X basic land cards, where X is this " +
                "creature's power, put them onto the battlefield, then shuffle.", "0", "0"),
            Card("Ramunap Excavator", "{2}{G}", "Creature — Snake Cleric",
                "You may play lands from your graveyard.", "2", "3"),
            Card("Ranger-Captain of Eos", "{1}{W}{W}", "Creature — Human Soldier Ranger",
                "When this creature enters, you may search your library for a creature card with mana value 1 or less, reveal it, put it into your hand, then " +
                "shuffle.\nSacrifice this creature: Your opponents can't cast noncreature spells this turn.", "3", "3"),
            Card("Rangers' Refueler", "{1}{U}", "Artifact — Vehicle",
                "Whenever you activate an exhaust ability, draw a card.\nExhaust — {4}: This Vehicle becomes an artifact creature. Put a +1/+1 counter on " +
                "it. (Activate each exhaust ability only once.)\nCrew 2", "3", "3"),
            Card("Raph & Mikey, Troublemakers", "{5}{R/G}{R/G}", "Legendary Creature — Mutant Ninja Turtle",
                "Trample, haste\nWhenever Raph & Mikey attack, reveal cards from the top of your library until you reveal a creature card. Put that card onto the " +
                "battlefield tapped and attacking and the rest on the bottom of your library in a random order.", "7", "7"),
            Card("Raphael, Tag Team Tough", "{4}{R}{R}", "Legendary Creature — Mutant Ninja Turtle",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhenever Raphael deals combat damage to a player for the first time " +
                "each turn, untap all attacking creatures. After this combat phase, there is an additional combat phase.", "5", "6"),
            Card("Raphael, the Muscle", "{4}{R}", "Legendary Creature — Mutant Ninja Turtle",
                "Double all damage that creatures you control with counters on them would deal.\nWhen Raphael enters, create a Mutagen token.\nPartner—Character " +
                "select (You can have two commanders if both have this ability.)", "4", "4"),
            Card("Raphael, the Nightwatcher", "{2}{R}{R}", "Legendary Creature — Mutant Ninja Turtle",
                "Sneak {1}{R}{R} (You may cast this spell for {1}{R}{R} if you also return an unblocked attacker you control to hand during the declare blockers " +
                "step. He enters tapped and attacking.)\nAttacking creatures you control have double strike.", "2", "3"),
            Card("Rapid Augmenter", "{1}{U}{R}", "Creature — Otter Artificer",
                "Haste\nWhenever another creature you control with base power 1 enters, it gains haste until end of turn.\nWhenever another creature you control " +
                "enters, if it wasn't cast, put a +1/+1 counter on this creature and this creature can't be blocked this turn.", "1", "3"),
            Card("Rasaad yn Bashir", "{2}{W}", "Legendary Creature — Human Monk",
                "Each creature you control assigns combat damage equal to its toughness rather than its power.\nWhenever Rasaad yn Bashir attacks, if you have the " +
                "initiative, double the toughness of each creature you control until end of turn.\nChoose a Background (You can have a Background as a second " +
                "commander.)", "0", "3"),
            Card("Rashmi, Eternities Crafter", "{2}{G}{U}", "Legendary Creature — Elf Druid",
                "Whenever you cast your first spell each turn, reveal the top card of your library. You may cast it without paying its mana cost if it's a spell " +
                "with lesser mana value. If you don't cast it, put it into your hand.", "2", "3"),
            Card("Rat King, Verminister", "{1}{B}", "Legendary Creature — Rat Avatar",
                "Disappear — At the beginning of your end step, if a permanent left the battlefield under your control this turn, create a 1/1 black Rat creature " +
                "token and put a +1/+1 counter on Rat King.\n{T}, Sacrifice three Rats: Return target creature card and all other cards with the same name as that " +
                "card from your graveyard to the battlefield tapped.", "1", "1"),
            Card("Ratadrabik of Urborg", "{2}{W}{B}", "Legendary Creature — Zombie Wizard",
                "Vigilance, ward {2}\nOther Zombies you control have vigilance.\nWhenever another legendary creature you control dies, create a token that's " +
                "a copy of that creature, except it's not legendary and it's a 2/2 black Zombie in addition to its other colors and types.", "3", "3"),
            Card("Rattleclaw Mystic", "{1}{G}", "Creature — Human Shaman",
                "{T}: Add {G}, {U}, or {R}.\nMorph {2} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph " +
                "cost.)\nWhen this creature is turned face up, add {G}{U}{R}.", "2", "1"),
            Card("Raubahn, Bull of Ala Mhigo", "{1}{R}", "Legendary Creature — Human Warrior",
                "Ward—Pay life equal to Raubahn's power.\nWhenever Raubahn attacks, attach up to one target Equipment you control to target attacking creature.", "2", "2"),
            Card("Raven Eagle", "{2}{B}", "Creature — Bird Assassin",
                "Flying\nWhenever this creature enters or attacks, exile up to one target card from a graveyard. If a creature card is exiled this way, create a " +
                "Clue token. (It's an artifact with \"{2}, Sacrifice this token: Draw a card.\")\nWhenever you draw your second card each turn, each opponent " +
                "loses 1 life and you gain 1 life.", "2", "3"),
            Card("Ravenous Tyrannosaurus", "{4}{R}{G}", "Creature — Dinosaur",
                "Devour 3 (As this creature enters, you may sacrifice any number of creatures. It enters with three times that many +1/+1 counters on it.)\n" +
                "Whenever this creature attacks, it deals damage equal to its power to up to one other target creature. Excess damage is dealt to that " +
                "creature's controller instead.", "6", "6"),
            Card("Razorkin Needlehead", "{R}{R}", "Creature — Human Assassin",
                "This creature has first strike during your turn.\nWhenever an opponent draws a card, this creature deals 1 damage to them.", "2", "2"),
            Card("Reality Acid", "{2}{U}", "Enchantment — Aura",
                "Enchant permanent\nVanishing 3 (This Aura enters with three time counters on it. At the beginning of your upkeep, remove a time counter from it. " +
                "When the last is removed, sacrifice it.)\nWhen this Aura leaves the battlefield, enchanted permanent's controller sacrifices it."),
            Card("Reality Scramble", "{2}{R}{R}", "Sorcery",
                "Put target permanent you own on the bottom of your library. Reveal cards from the top of your library until you reveal a card that shares a card " +
                "type with that permanent. Put that card onto the battlefield and the rest on the bottom of your library in a random order.\nRetrace (You may cast " +
                "this card from your graveyard by discarding a land card in addition to paying its other costs.)"),
            Card("Reality Shift", "{1}{U}", "Instant",
                "Exile target creature. Its controller manifests the top card of their library. (That player puts the top card of their library onto the " +
                "battlefield face down as a 2/2 creature. If it's a creature card, it can be turned face up any time for its mana cost.)"),
            Card("Realms Uncharted", "{2}{G}", "Instant",
                "Search your library for up to four land cards with different names and reveal them. An opponent chooses two of those cards. Put the chosen cards " +
                "into your graveyard and the rest into your hand. Then shuffle."),
            Card("Realmwalker", "{2}{G}", "Creature — Shapeshifter",
                "Changeling (This card is every creature type.)\nAs this creature enters, choose a creature type.\nYou may look at the top card of your library any " +
                "time.\nYou may cast creature spells of the chosen type from the top of your library.", "2", "3"),
            Card("Reaper's Scythe", "{2}{B}", "Artifact — Equipment",
                "Job select\nAt the beginning of your end step, put a soul counter on this Equipment for each player who lost life this turn.\nEquipped creature " +
                "gets +1/+1 for each soul counter on this Equipment and is an Assassin in addition to its other types.\nDeath Sickle — Equip {2}"),
            Card("Reassembling Skeleton", "{1}{B}", "Creature — Skeleton Warrior",
                "{1}{B}: Return this card from your graveyard to the battlefield tapped.", "1", "1"),
            Card("Reckless Endeavor", "{5}{R}{R}", "Sorcery",
                "Roll two d12 and choose one result. Reckless Endeavor deals damage equal to that result to each creature. Then create a number of Treasure tokens " +
                "equal to the other result."),
            Card("Reckless Handling", "{1}{R}", "Sorcery",
                "Search your library for an artifact card, reveal it, put it into your hand, shuffle, then discard a card at random. If an artifact card was " +
                "discarded this way, Reckless Handling deals 2 damage to each opponent."),
            Card("Recommission", "{1}{W}", "Sorcery",
                "Return target artifact or creature card with mana value 3 or less from your graveyard to the battlefield. If a creature enters this way, " +
                "it enters with an additional +1/+1 counter on it."),
            Card("Reconnaissance", "{W}", "Enchantment",
                "{0}: Remove target attacking creature you control from combat and untap it. (If you activate during end of combat, the creature will untap after " +
                "it deals combat damage.)"),
            Card("Recruitment Drive", "{2}{W}", "Sorcery",
                "Roll a d20.\n1—9 | Create two 1/1 white Soldier creature tokens.\n10—19 | Create two 2/2 white Knight creature tokens.\n20 | Create three 2/2 " +
                "white Knight creature tokens."),
            Card("Red Hulk", "{4}{R}{R}", "Legendary Creature — Gamma Berserker Villain",
                "Reach, trample\nEnrage — Whenever Red Hulk is dealt damage, put a +1/+1 counter on him. When you do, he deals damage equal to the number of +1/+1 " +
                "counters on him to any other target.", "6", "7"),
            Card("Red Mage's Rapier", "{1}{R}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature has \"Whenever " +
                "you cast a noncreature spell, this creature gets +2/+0 until end of turn\" and is a Wizard in addition to its other types.\nEquip {3}"),
            Card("Redirect Lightning", "{R}", "Instant — Lesson",
                "As an additional cost to cast this spell, pay 5 life or pay {2}.\nChange the target of target spell or ability with a single target."),
            Card("Redoubled Stormsinger", "{2}{R}", "Creature — Orc Wizard",
                "First strike\nWhenever this creature attacks, for each creature token you control that entered this turn, create a tapped and attacking token " +
                "that's a copy of that token. At the beginning of the next end step, sacrifice those tokens.", "3", "3"),
            Card("Redshift, Rocketeer Chief", "{R}{G}", "Legendary Creature — Goblin Pilot",
                "Vigilance\n{T}: Add X mana of any one color, where X is Redshift's power. Spend this mana only to activate abilities.\nExhaust — " +
                "{10}{R}{G}: Put any number of permanent cards from your hand onto the battlefield. (Activate each exhaust ability only once.)", "2", "3"),
            Card("Reenact the Crime", "{1}{U}{U}{U}", "Instant",
                "Exile target nonland card in a graveyard that was put there from anywhere this turn. Copy it. You may cast the copy without paying its " +
                "mana cost."),
            Card("Reflecting Pool", "", "Land",
                "{T}: Add one mana of any type that a land you control could produce."),
            Card("Reflections of Littjara", "{4}{U}", "Enchantment",
                "As this enchantment enters, choose a creature type.\nWhenever you cast a spell of the chosen type, copy that spell. (A copy of a permanent spell " +
                "becomes a token.)"),
            Card("Reforge the Soul", "{3}{R}{R}", "Sorcery",
                "Each player discards their hand, then draws seven cards.\nMiracle {1}{R} (You may cast this card for its miracle cost when you draw it if it's " +
                "the first card you drew this turn.)"),
            Card("Refurbished Familiar", "{3}{B}", "Artifact Creature — Zombie Rat",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nFlying\nWhen this creature enters, each opponent " +
                "discards a card. For each opponent who can't, you draw a card.", "2", "1"),
            Card("Regal Behemoth", "{4}{G}{G}", "Creature — Dinosaur",
                "Trample\nWhen this creature enters, you become the monarch.\nWhenever you tap a land for mana while you're the monarch, add an additional one " +
                "mana of any color.", "5", "5"),
            Card("Reinterpret", "{2}{U}{R}", "Instant",
                "Counter target spell. You may cast a spell with equal or lesser mana value from your hand without paying its mana cost."),
            Card("Release to Memory", "{3}{W}", "Instant",
                "Exile target opponent's graveyard. For each creature card exiled this way, create a 1/1 colorless Spirit creature token."),
            Card("Release to the Wind", "{2}{U}", "Instant",
                "Exile target nonland permanent. For as long as that card remains exiled, its owner may cast it without paying its mana cost."),
            Card("Relentless Dead", "{B}{B}", "Creature — Zombie",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhen this creature dies, you may pay {B}. If you do, return it " +
                "to its owner's hand.\nWhen this creature dies, you may pay {X}. If you do, return another target Zombie creature card with mana value X " +
                "from your graveyard to the battlefield.", "2", "2"),
            Card("Relic Golem", "{3}", "Artifact Creature — Golem",
                "This creature can't attack or block unless an opponent has eight or more cards in their graveyard.\n{2}, {T}: Target player mills two cards. " +
                "(They put the top two cards of their library into their graveyard.)", "6", "6"),
            Card("Relic of Legends", "{3}", "Artifact",
                "{T}: Add one mana of any color.\nTap an untapped legendary creature you control: Add one mana of any color."),
            Card("Relic of Progenitus", "{1}", "Artifact",
                "{T}: Target player exiles a card from their graveyard.\n{1}, Exile this artifact: Exile all graveyards. Draw a card."),
            Card("Reluctant Role Model", "{1}{W}", "Creature — Human Survivor",
                "Survival — At the beginning of your second main phase, if this creature is tapped, put a flying, lifelink, or +1/+1 counter on it.\nWhenever this " +
                "creature or another creature you control dies, if it had counters on it, put those counters on up to one target creature.", "2", "2"),
            Card("Rem Karolus, Stalwart Slayer", "{1}{R}{W}", "Legendary Creature — Human Knight",
                "Flying, haste\nIf a spell would deal damage to you or another permanent you control, prevent that damage.\nIf a spell would deal damage to an " +
                "opponent or a permanent an opponent controls, it deals that much damage plus 1 instead.", "2", "3"),
            Card("Remand", "{1}{U}", "Instant",
                "Counter target spell. If that spell is countered this way, put it into its owner's hand instead of into that player's graveyard.\nDraw a card."),
            Card("Remote Farm", "", "Land",
                "This land enters tapped with two depletion counters on it.\n{T}, Remove a depletion counter from this land: Add {W}{W}. If there are no depletion " +
                "counters on this land, sacrifice it."),
            Card("Render Silent", "{W}{U}{U}", "Instant",
                "Counter target spell. Its controller can't cast spells this turn."),
            Card("Repay in Kind", "{5}{B}{B}", "Sorcery",
                "Each player's life total becomes the lowest life total among all players."),
            Card("Repel Calamity", "{1}{W}", "Instant",
                "Destroy target creature with power or toughness 4 or greater."),
            Card("Replication Technique", "{4}{U}", "Sorcery",
                "Demonstrate (When you cast this spell, you may copy it. If you do, choose an opponent to also copy it. Players may choose new targets for their " +
                "copies.)\nCreate a token that's a copy of target permanent you control."),
            Card("Repulsive Mutation", "{X}{G}{U}", "Instant",
                "Put X +1/+1 counters on target creature you control. Then counter up to one target spell unless its controller pays mana equal to the greatest " +
                "power among creatures you control."),
            Card("Resolute Archangel", "{5}{W}{W}", "Creature — Angel",
                "Flying\nWhen this creature enters, if your life total is less than your starting life total, it becomes equal to your starting life total.", "4", "4"),
            Card("Resonating Lute", "{2}{U}{R}", "Artifact",
                "Lands you control have \"{T}: Add two mana of any one color. Spend this mana only to cast instant and sorcery spells.\"\n{T}: Draw a card. " +
                "Activate only if you have seven or more cards in your hand."),
            Card("Resourceful Defense", "{2}{W}", "Enchantment",
                "Whenever a permanent you control leaves the battlefield, if it had counters on it, put those counters on target permanent you control.\n{4}{W}: " +
                "Move any number of counters from target permanent you control onto a second target permanent you control."),
            Card("Rest in Peace", "{1}{W}", "Enchantment",
                "When this enchantment enters, exile all graveyards.\nIf a card or token would be put into a graveyard from anywhere, exile it instead."),
            Card("Restart Sequence", "{3}{B}", "Sorcery",
                "Freerunning {1}{B} (You may cast this spell for its freerunning cost if you dealt combat damage to a player this turn with an Assassin or " +
                "commander.)\nReturn target creature card from your graveyard to the battlefield."),
            Card("Restless Spire", "", "Land",
                "This land enters tapped.\n{T}: Add {U} or {R}.\n{U}{R}: Until end of turn, this land becomes a 2/1 blue and red Elemental creature with \"During " +
                "your turn, this creature has first strike.\" It's still a land.\nWhenever this land attacks, scry 1."),
            Card("Restoration Magic", "{W}", "Instant",
                "Tiered (Choose one additional cost.)\n• Cure — {0} — Target permanent gains hexproof and indestructible until end of turn.\n• Cura — {1} — Target " +
                "permanent gains hexproof and indestructible until end of turn. You gain 3 life.\n• Curaga — {3}{W} — Permanents you control gain hexproof and " +
                "indestructible until end of turn. You gain 6 life."),
            Card("Restoration Seminar", "{5}{W}{W}", "Sorcery — Lesson",
                "Return target nonland permanent card from your graveyard to the battlefield.\nParadigm (Then exile this spell. After you first resolve a spell " +
                "with this name, you may cast a copy of it from exile without paying its mana cost at the beginning of each of your first main phases.)"),
            Card("Return the Favor", "{R}{R}", "Instant",
                "Spree (Choose one or more additional costs.)\n+ {1} — Copy target instant spell, sorcery spell, activated ability, or triggered ability. You may " +
                "choose new targets for the copy.\n+ {1} — Change the target of target spell or ability with a single target."),
            Card("Return to Action", "{1}{B}", "Instant",
                "Until end of turn, target creature gets +1/+0 and gains lifelink and \"When this creature dies, return it to the battlefield tapped under its " +
                "owner's control.\""),
            Card("Reunion of the House", "{5}{W}{W}", "Sorcery",
                "Return any number of target creature cards with total power 10 or less from your graveyard to the battlefield. Exile Reunion of the House."),
            Card("Rev, Tithe Extractor", "{3}{B}", "Legendary Creature — Human Rogue",
                "Whenever you attack, target creature gains deathtouch until end of turn.\nWhenever one or more creatures you control deal combat damage to a " +
                "player, create a Treasure token, then look at the top card of that player's library and exile it face down. You may cast that card for as long as " +
                "it remains exiled. (A Treasure token is an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")", "3", "3"),
            Card("Reverberate", "{R}{R}", "Instant",
                "Copy target instant or sorcery spell. You may choose new targets for the copy."),
            Card("Reverse the Polarity", "{1}{U}{U}", "Instant",
                "Choose one —\n• Counter all other spells.\n• Switch each creature's power and toughness until end of turn.\n• Creatures can't be blocked this " +
                "turn."),
            Card("Rewind", "{2}{U}{U}", "Instant",
                "Counter target spell. Untap up to four lands."),
            Card("Rex, Cyber-Hound", "{1}{W}{U}", "Legendary Artifact Creature — Robot Dog",
                "Whenever Rex deals combat damage to a player, they mill two cards and you get {E}{E} (two energy counters).\nPay {E}{E}: Choose target " +
                "creature card in a graveyard. Exile it with a brain counter on it. Activate only as a sorcery.\nRex has all activated abilities of all " +
                "cards in exile with brain counters on them.", "2", "2"),
            Card("Reyav, Master Smith", "{R}{W}", "Legendary Creature — Dwarf Artificer",
                "Whenever a creature you control that's enchanted or equipped attacks, that creature gains double strike until end of turn.", "2", "2"),
            Card("Rhet-Tomb Mystic", "{1}{U}", "Creature — Zombie Bird Wizard",
                "Flying\nEach creature card in your hand has cycling {1}{U}. ({1}{U}, Discard that card: Draw a card.)", "2", "1"),
            Card("Rhythm of the Wild", "{1}{R}{G}", "Enchantment",
                "Creature spells you control can't be countered.\nNontoken creatures you control have riot. (They enter with your choice of a +1/+1 counter or " +
                "haste.)"),
            Card("Ride the Shoopuf", "{1}{G}", "Enchantment",
                "Landfall — Whenever a land you control enters, put a +1/+1 counter on target creature you control.\n{5}{G}{G}: This enchantment becomes a " +
                "7/7 Beast creature in addition to its other types."),
            Card("Rielle, the Everwise", "{1}{U}{R}", "Legendary Creature — Human Wizard",
                "Rielle gets +1/+0 for each instant and sorcery card in your graveyard.\nWhenever you discard one or more cards for the first time each turn, draw " +
                "that many cards.", "0", "3"),
            Card("Rikku, Resourceful Guardian", "{2}{U}", "Legendary Creature — Human Artificer",
                "Whenever you put one or more counters on a creature, until end of turn, that creature can't be blocked by creatures your opponents " +
                "control.\nSteal — {1}, {T}: Move a counter from target creature an opponent controls onto target creature you control. Activate only as a sorcery.", "2", "3"),
            Card("Rilsa Rael, Kingpin", "{3}{U}{B}", "Legendary Creature — Human Rogue",
                "Deathtouch\nWhen Rilsa Rael enters, you take the initiative.\nWhenever you attack, target attacking creature gains deathtouch until end of turn. " +
                "If you've completed a dungeon, that creature also gets +5/+0 and gains first strike and menace until end of turn.", "2", "5"),
            Card("Ringsight", "{1}{U}{B}", "Sorcery",
                "The Ring tempts you. Search your library for a card that shares a color with a legendary creature you control, reveal it, put it into your hand, " +
                "then shuffle."),
            Card("Rionya, Fire Dancer", "{3}{R}{R}", "Legendary Creature — Human Wizard",
                "At the beginning of combat on your turn, create X tokens that are copies of another target creature you control, where X is one plus the number " +
                "of instant and sorcery spells you've cast this turn. They gain haste. Exile them at the beginning of the next end step.", "3", "4"),
            Card("Ripples of Potential", "{1}{U}", "Instant",
                "Proliferate, then choose any number of permanents you control that had a counter put on them this way. Those permanents phase out. (To " +
                "proliferate, choose any number of permanents and/or players, then give each another counter of each kind already there. Treat phased-out " +
                "permanents and anything attached to them as though they don't exist until their controller's next turn.)"),
            Card("Riptide Gearhulk", "{1}{W}{W}{U}{U}", "Artifact Creature — Construct",
                "Double strike\nProwess (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)\nWhen this creature enters, for each " +
                "opponent, put up to one target nonland permanent that player controls into its owner's library third from the top.", "2", "5"),
            Card("Rishkar's Expertise", "{4}{G}{G}", "Sorcery",
                "Draw cards equal to the greatest power among creatures you control.\nYou may cast a spell with mana value 5 or less from your hand without paying " +
                "its mana cost."),
            Card("Rishkar, Peema Renegade", "{2}{G}", "Legendary Creature — Elf Druid",
                "When Rishkar enters, put a +1/+1 counter on each of up to two target creatures.\nEach creature you control with a counter on it has \"{T}: Add " +
                "{G}.\"", "2", "2"),
            Card("Risk Factor", "{2}{R}", "Instant",
                "Target opponent may have Risk Factor deal 4 damage to them. If that player doesn't, you draw three cards.\nJump-start (You may cast this " +
                "card from your graveyard by discarding a card in addition to paying its other costs. Then exile this card.)"),
            Card("Rite of Flame", "{R}", "Sorcery",
                "Add {R}{R}, then add {R} for each card named Rite of Flame in each graveyard."),
            Card("Rite of Harmony", "{G}{W}", "Instant",
                "Whenever a creature or enchantment you control enters this turn, draw a card.\nFlashback {2}{G}{W} (You may cast this card from your graveyard " +
                "for its flashback cost. Then exile it.)"),
            Card("Rite of the Raging Storm", "{3}{R}{R}", "Enchantment",
                "Creatures named Lightning Rager can't attack you or planeswalkers you control.\nAt the beginning of each player's upkeep, that player creates a " +
                "5/1 red Elemental creature token named Lightning Rager. It has trample, haste, and \"At the beginning of the end step, sacrifice this token.\""),
            Card("Rivaz of the Claw", "{1}{B}{R}", "Legendary Creature — Lizard Warlock",
                "Menace\n{T}: Add two mana in any combination of colors. Spend this mana only to cast Dragon creature spells.\nOnce during each of your turns, you " +
                "may cast a Dragon creature spell from your graveyard.\nWhenever you cast a Dragon creature spell from your graveyard, it gains \"When this " +
                "creature dies, exile it.\"", "3", "3"),
            Card("River Kelpie", "{3}{U}{U}", "Creature — Beast",
                "Whenever this creature or another permanent enters from a graveyard, draw a card.\nWhenever a player casts a spell from a graveyard, draw a " +
                "card.\nPersist (When this creature dies, if it had no -1/-1 counters on it, return it to the battlefield under its owner's control with a -1/-1 " +
                "counter on it.)", "3", "3"),
            Card("River of Tears", "", "Land",
                "{T}: Add {U}. If you played a land this turn, add {B} instead."),
            Card("Riverchurn Monument", "{1}{U}", "Artifact",
                "{1}, {T}: Any number of target players each mill two cards. (Each of them puts the top two cards of their library into their graveyard.)\nExhaust " +
                "— {2}{U}{U}, {T}: Any number of target players each mill cards equal to the number of cards in their graveyard. (Activate each exhaust ability " +
                "only once.)"),
            Card("Riveteers Ascendancy", "{B}{R}{G}", "Enchantment",
                "Whenever you sacrifice a creature, you may return target creature card with lesser mana value from your graveyard to the battlefield tapped. Do " +
                "this only once each turn."),
            Card("Riveteers Charm", "{B}{R}{G}", "Instant",
                "Choose one —\n• Target opponent sacrifices a creature or planeswalker they control with the greatest mana value among creatures and planeswalkers " +
                "they control.\n• Exile the top three cards of your library. Until your next end step, you may play those cards.\n• Exile target player's " +
                "graveyard."),
            Card("Riveteers Overlook", "", "Land",
                "When this land enters, sacrifice it. When you do, search your library for a basic Swamp, Mountain, or Forest card, put it onto the battlefield " +
                "tapped, then shuffle and you gain 1 life."),
            Card("Roamer's Routine", "{2}{G}", "Sorcery",
                "Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.\nHarmonize {4}{G} (You may cast this card from your " +
                "graveyard for its harmonize cost. You may tap a creature you control to reduce that cost by {X}, where X is its power. Then exile this spell.)"),
            Card("Roaring Earth", "{1}{G}", "Enchantment",
                "Landfall — Whenever a land you control enters, put a +1/+1 counter on target creature or Vehicle you control.\nChannel — {X}{G}{G}, Discard this " +
                "card: Put X +1/+1 counters on target land you control. It becomes a 0/0 green Spirit creature with haste. It's still a land."),
            Card("Rob the Archives", "{1}{R}", "Sorcery",
                "Casualty 1 (As you cast this spell, you may sacrifice a creature with power 1 or greater. When you do, copy this spell.)\nExile the top two cards " +
                "of your library. You may play those cards this turn."),
            Card("Rocket-Powered Goblin Glider", "{3}", "Artifact — Equipment",
                "When this Equipment enters, if it was cast from your graveyard, attach it to target creature you control.\nEquipped creature gets +2/+0 and has " +
                "flying and haste.\nEquip {2}\nMayhem {2}"),
            Card("Rocksteady, Mutant Marauder", "{2}{G}", "Legendary Creature — Rhino Mutant",
                "Partner with Bebop, Skull & Crossbones (When this creature enters, target player may put Bebop into their hand from their library, then " +
                "shuffle.)\nTrample\nWhenever another nontoken creature you control enters, put a +1/+1 counter on target creature.", "3", "3"),
            Card("Rocky Roads", "", "Land",
                "This land enters tapped unless you control a Mount or Vehicle.\n{T}: Add {R}.\n{1}{R}, {T}, Sacrifice this land: Create a 1/1 colorless Pilot " +
                "creature token with \"This token saddles Mounts and crews Vehicles as though its power were 2 greater.\" Activate only as a sorcery."),
            Card("Rodolf Duskbringer", "{5}{B}", "Legendary Creature — Vampire Angel",
                "Flying, deathtouch, lifelink\nWhenever you gain life, Rodolf Duskbringer gains indestructible until end of turn.\nAt the beginning of your end " +
                "step, you may pay {1}{W/B}. When you do, return target creature card with mana value X or less from your graveyard to the battlefield, where X is " +
                "the amount of life you gained this turn.", "4", "4"),
            Card("Rofellos's Gift", "{G}", "Sorcery",
                "Reveal any number of green cards in your hand. Return an enchantment card from your graveyard to your hand for each card revealed this way."),
            Card("Roil Elemental", "{3}{U}{U}{U}", "Creature — Elemental",
                "Flying\nLandfall — Whenever a land you control enters, you may gain control of target creature for as long as you control this creature.", "3", "2"),
            Card("Role Reversal", "{U}{U}{R}", "Sorcery",
                "Exchange control of two target permanents that share a permanent type."),
            Card("Rooftop Storm", "{5}{U}", "Enchantment",
                "You may pay {0} rather than pay the mana cost for Zombie creature spells you cast."),
            Card("Rootha, Mastering the Moment", "{2}{U}{R}", "Legendary Creature — Orc Sorcerer",
                "At the beginning of combat on your turn, if you've cast an instant or sorcery spell this turn, create an X/X blue and red Elemental " +
                "creature token with flying and haste, where X is the greatest mana value among instant and sorcery spells you've cast this turn.", "3", "4"),
            Card("Rot Hulk", "{5}{B}{B}", "Creature — Zombie",
                "Menace\nWhen this creature enters, return up to X target Zombie cards from your graveyard to the battlefield, where X is the number of opponents " +
                "you have.", "5", "5"),
            Card("Rotating Fireplace", "{3}", "Artifact",
                "This artifact enters tapped with a time counter on it.\n{T}: Add an amount of {C} equal to the number of time counters on this artifact.\n{4}, " +
                "{T}: Time travel. Activate only as a sorcery. (For each suspended card you own and each permanent you control with a time counter on it, you may " +
                "add or remove a time counter.)"),
            Card("Rottenmouth Viper", "{5}{B}", "Creature — Elemental Snake",
                "As an additional cost to cast this spell, you may sacrifice any number of nonland permanents. This spell costs {1} less to cast for each " +
                "permanent sacrificed this way.\nWhenever this creature enters or attacks, put a blight counter on it. Then for each blight counter on it, each " +
                "opponent loses 4 life unless that player sacrifices a nonland permanent of their choice or discards a card.", "6", "6"),
            Card("Rousing Refrain", "{3}{R}{R}", "Sorcery",
                "Add {R} for each card in target opponent's hand. Until end of turn, you don't lose this mana as steps and phases end. Exile Rousing Refrain with " +
                "three time counters on it.\nSuspend 3—{1}{R} (Rather than cast this card from your hand, you may pay {1}{R} and exile it with three time counters " +
                "on it. At the beginning of your upkeep, remove a time counter. When the last is removed, you may cast it without paying its mana cost.)"),
            Card("Rout", "{3}{W}{W}", "Sorcery",
                "You may cast this spell as though it had flash if you pay {2} more to cast it. (You may cast it any time you could cast an instant.)\nDestroy all " +
                "creatures. They can't be regenerated."),
            Card("Rowan's Grim Search", "{2}{B}", "Instant",
                "Bargain (You may sacrifice an artifact, enchantment, or token as you cast this spell.)\nIf this spell was bargained, look at the top four cards " +
                "of your library, then put up to two of them back on top of your library in any order and the rest into your graveyard.\nYou draw two cards and " +
                "you lose 2 life."),
            Card("Roxanne, Starfall Savant", "{3}{R}{G}", "Legendary Creature — Cat Druid",
                "Whenever Roxanne enters or attacks, create a tapped colorless artifact token named Meteorite with \"When this token enters, it deals 2 damage to " +
                "any target\" and \"{T}: Add one mana of any color.\"\nWhenever you tap an artifact token for mana, add one mana of any type that artifact token " +
                "produced.", "4", "3"),
            Card("Royal Treatment", "{G}", "Instant",
                "Target creature you control gains hexproof until end of turn. Create a Royal Role token attached to that creature. (If you control another Role " +
                "on it, put that one into the graveyard. Enchanted creature gets +1/+1 and has ward {1}.)"),
            Card("Rubinia Soulsinger", "{2}{G}{W}{U}", "Legendary Creature — Faerie",
                "You may choose not to untap Rubinia Soulsinger during your untap step.\n{T}: Gain control of target creature for as long as you control " +
                "Rubinia Soulsinger and Rubinia Soulsinger remains tapped.", "2", "3"),
            Card("Rude Awakening", "{4}{G}", "Sorcery",
                "Choose one —\n• Untap all lands you control.\n• Until end of turn, lands you control become 2/2 creatures that are still lands.\nEntwine {2}{G} " +
                "(Choose both if you pay the entwine cost.)"),
            Card("Rug of Smothering", "{3}", "Artifact Creature — Construct",
                "Flying\nWhenever a player casts a spell, they lose 1 life for each spell they've cast this turn.", "1", "3"),
            Card("Run Away Together", "{1}{U}", "Instant",
                "Choose two target creatures controlled by different players. Return those creatures to their owners' hands."),
            Card("Runadi, Behemoth Caller", "{2}{G}", "Legendary Creature — Cat Shaman",
                "Whenever you cast a creature spell with mana value 5 or greater, that creature enters with X additional +1/+1 counters on it, where X is its mana " +
                "value minus 4.\nCreatures you control with three or more +1/+1 counters on them have haste.\n{T}: Add {G}.", "1", "3"),
            Card("Rush of Dread", "{1}{B}{B}", "Sorcery",
                "Spree (Choose one or more additional costs.)\n+ {1} — Target opponent sacrifices half the creatures they control of their choice, rounded up.\n+ " +
                "{2} — Target opponent discards half the cards in their hand, rounded up.\n+ {2} — Target opponent loses half their life, rounded up."),
            Card("Rushed Rebirth", "{B}{G}", "Instant",
                "Choose target creature. When that creature dies this turn, search your library for a creature card with lesser mana value, put it onto the " +
                "battlefield tapped, then shuffle."),
            Card("Rust Elemental", "{4}", "Artifact Creature — Elemental",
                "Flying\nAt the beginning of your upkeep, sacrifice another artifact. If you can't, tap this creature and you lose 4 life.", "4", "4"),
            Card("Ruthless Technomancer", "{3}{B}", "Creature — Human Wizard",
                "When this creature enters, you may sacrifice another creature you control. If you do, create a number of Treasure tokens equal to that creature's " +
                "power.\n{2}{B}, Sacrifice X artifacts: Return target creature card with power X or less from your graveyard to the battlefield. X can't be 0.", "2", "4"),
            Card("Ruxa, Patient Professor", "{2}{G}{G}", "Legendary Creature — Bear Druid",
                "Whenever Ruxa enters or attacks, return target creature card with no abilities from your graveyard to your hand.\nCreatures you control with no " +
                "abilities get +1/+1.\nFor each creature you control with no abilities, you may have that creature assign its combat damage as though it weren't " +
                "blocked.", "4", "4"),
            Card("Rydia, Summoner of Mist", "{R}{G}", "Legendary Creature — Human Shaman",
                "Landfall — Whenever a land you control enters, you may discard a card. If you do, draw a card.\nSummon — {X}, {T}: Return target Saga card with " +
                "mana value X from your graveyard to the battlefield with a finality counter on it. It gains haste until end of turn. Activate only as a sorcery.", "1", "2"),
            Card("Safe Passage", "{2}{W}", "Instant",
                "Prevent all damage that would be dealt to you and creatures you control this turn."),
            Card("Saffi Eriksdotter", "{G}{W}", "Legendary Creature — Human Scout",
                "Sacrifice Saffi Eriksdotter: When target creature is put into your graveyard this turn, return that card to the battlefield.", "2", "2"),
            Card("Sage of the Beyond", "{5}{U}{U}", "Creature — Spirit Giant",
                "Flying\nSpells you cast from anywhere other than your hand cost {2} less to cast.\nForetell {4}{U} (During your turn, you may pay {2} and exile " +
                "this card from your hand face down. Cast it on a later turn for its foretell cost.)", "5", "5"),
            Card("Sage of the Maze", "{2}{G}", "Creature — Elf Wizard",
                "{T}: Add two mana in any combination of colors.\n{T}: Until end of turn, target land you control becomes an X/X Citizen creature with haste in " +
                "addition to its other types, where X is twice the number of Gates you control. Activate only as a sorcery.\nTap an untapped Gate you control: " +
                "Untap this creature.", "1", "3"),
            Card("Sage's Reverie", "{3}{W}", "Enchantment — Aura",
                "Enchant creature\nWhen this Aura enters, draw a card for each Aura you control that's attached to a creature.\nEnchanted creature gets +1/+1 for " +
                "each Aura you control that's attached to a creature."),
            Card("Saheeli Rai", "{1}{U}{R}", "Legendary Planeswalker — Saheeli",
                "+1: Scry 1. Saheeli Rai deals 1 damage to each opponent.\n−2: Create a token that's a copy of target artifact or creature you control, " +
                "except it's an artifact in addition to its other types. That token gains haste. Exile it at the beginning of the next end step.\n−7: " +
                "Search your library for up to three artifact cards with different names, put them onto the battlefield, then shuffle.", loyalty: 3),
            Card("Saheeli, Filigree Master", "{2}{U}{R}", "Legendary Planeswalker — Saheeli",
                "+1: Scry 1. You may tap an untapped artifact you control. If you do, draw a card.\n−2: Create two 1/1 colorless Thopter artifact creature tokens " +
                "with flying. They gain haste until end of turn.\n−4: You get an emblem with \"Artifact creatures you control get +1/+1\" and \"Artifact spells " +
                "you cast cost {1} less to cast.\"", loyalty: 3),
            Card("Saheeli, Radiant Creator", "{1}{G}{U}{R}", "Legendary Creature — Human Artificer",
                "Whenever you cast an Artificer or artifact spell, you get {E} (an energy counter).\nAt the beginning of combat on your turn, you may pay " +
                "{E}{E}{E}. When you do, create a token that's a copy of target permanent you control, except it's a 5/5 artifact creature in addition to its " +
                "other types and has haste. Sacrifice it at the beginning of the next end step.", "4", "4"),
            Card("Saheeli, Sublime Artificer", "{1}{U/R}{U/R}", "Legendary Planeswalker — Saheeli",
                "Whenever you cast a noncreature spell, create a 1/1 colorless Servo artifact creature token.\n−2: Target artifact you control becomes a copy of " +
                "another target artifact or creature you control until end of turn, except it's an artifact in addition to its other types.", loyalty: 5),
            Card("Sail into the West", "{2}{G}{U}", "Instant",
                "Will of the council — Starting with you, each player votes for return or embark. If return gets more votes, each player returns up to two cards " +
                "from their graveyard to their hand, then you exile Sail into the West. If embark gets more votes or the vote is tied, each player may discard " +
                "their hand and draw seven cards."),
            Card("Sakashima of a Thousand Faces", "{3}{U}", "Legendary Creature — Human Rogue",
                "You may have Sakashima enter as a copy of another creature you control, except it has Sakashima's other abilities.\nThe \"legend rule\" doesn't " +
                "apply to permanents you control.\nPartner (You can have two commanders if both have partner.)", "3", "1"),
            Card("Sakashima the Impostor", "{2}{U}{U}", "Legendary Creature — Human Rogue",
                "You may have Sakashima the Impostor enter as a copy of any creature on the battlefield, except its name is Sakashima the Impostor, it's legendary " +
                "in addition to its other types, and it has \"{2}{U}{U}: Return Sakashima the Impostor to its owner's hand at the beginning of the next end step.\"", "3", "1"),
            Card("Sakashima's Will", "{3}{U}", "Sorcery",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Target opponent chooses a creature they " +
                "control. You gain control of it.\n• Choose a creature you control. Each other creature you control becomes a copy of that creature until " +
                "end of turn."),
            Card("Sam, Loyal Attendant", "{1}{G}{W}", "Legendary Creature — Halfling Peasant",
                "Partner with Frodo, Adventurous Hobbit (When this creature enters, target player may put Frodo into their hand from their library, then " +
                "shuffle.)\nAt the beginning of combat on your turn, create a Food token. (It's an artifact with \"{2}, {T}, Sacrifice this token: You gain 3 " +
                "life.\")\nActivated abilities of Foods you control cost {1} less to activate.", "2", "4"),
            Card("Samurai's Katana", "{2}{R}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +2/+2, has " +
                "trample and haste, and is a Samurai in addition to its other types.\nMurasame — Equip {5}"),
            Card("Samut, Tyrant of Naktamun", "{1}{U}", "Legendary Creature — Human Wizard",
                "Instant and sorcery spells you control have split second. (As long as a spell with split second is on the stack, players can't cast spells or " +
                "activate abilities that aren't mana abilities.)", "2", "1"),
            Card("Samut, Vizier of Naktamun", "{1}{R}{G}", "Legendary Creature — Human Warrior Cleric",
                "First strike, vigilance, haste\nWhenever a creature you control deals combat damage to a player, if that creature entered this turn, draw a card.", "2", "3"),
            Card("Samwise the Stouthearted", "{1}{W}", "Legendary Creature — Halfling Peasant",
                "Flash\nWhen Samwise enters, choose up to one target permanent card in your graveyard that was put there from the battlefield this turn. Return it " +
                "to your hand. Then the Ring tempts you.", "2", "1"),
            Card("Sanctuary Warden", "{4}{W}{W}", "Creature — Angel Soldier",
                "Flying\nThis creature enters with two shield counters on it.\nWhenever this creature enters or attacks, you may remove a counter from a creature " +
                "or planeswalker you control. If you do, draw a card and create a 1/1 green and white Citizen creature token.", "5", "5"),
            Card("Sanctum Prelate", "{1}{W}{W}", "Creature — Human Cleric",
                "As this creature enters, choose a number.\nNoncreature spells with mana value equal to the chosen number can't be cast.", "2", "2"),
            Card("Sanctum Weaver", "{1}{G}", "Enchantment Creature — Dryad",
                "{T}: Add X mana of any one color, where X is the number of enchantments you control.", "0", "2"),
            Card("Sanctum of Eternity", "", "Land",
                "{T}: Add {C}.\n{2}, {T}: Return target commander you own from the battlefield to your hand. Activate only during your turn."),
            Card("Sandman, Shifting Scoundrel", "{1}{G}{G}", "Legendary Creature — Sand Elemental Villain",
                "Sandman's power and toughness are each equal to the number of lands you control.\nSandman can't be blocked by creatures with power 2 or " +
                "less.\n{3}{G}{G}: Return this card and target land card from your graveyard to the battlefield tapped.", "*", "*"),
            Card("Sandstone Needle", "", "Land",
                "This land enters tapped with two depletion counters on it.\n{T}, Remove a depletion counter from this land: Add {R}{R}. If there are no depletion " +
                "counters on this land, sacrifice it."),
            Card("Sandstone Oracle", "{7}", "Artifact Creature — Sphinx",
                "Flying\nWhen this creature enters, choose an opponent. If that player has more cards in hand than you, draw cards equal to the difference.", "4", "4"),
            Card("Sandwurm Convergence", "{6}{G}{G}", "Enchantment",
                "Creatures with flying can't attack you or planeswalkers you control.\nAt the beginning of your end step, create a 5/5 green Wurm creature token."),
            Card("Sapling Nursery", "{6}{G}{G}", "Enchantment",
                "Affinity for Forests (This spell costs {1} less to cast for each Forest you control.)\nLandfall — Whenever a land you control enters, create a " +
                "3/4 green Treefolk creature token with reach.\n{1}{G}, Exile this enchantment: Treefolk and Forests you control gain indestructible until end of " +
                "turn."),
            Card("Saprazzan Skerry", "", "Land",
                "This land enters tapped with two depletion counters on it.\n{T}, Remove a depletion counter from this land: Add {U}{U}. If there are no depletion " +
                "counters on this land, sacrifice it."),
            Card("Saproling Symbiosis", "{3}{G}", "Sorcery",
                "You may cast this spell as though it had flash if you pay {2} more to cast it. (You may cast it any time you could cast an instant.)\nCreate a " +
                "1/1 green Saproling creature token for each creature you control."),
            Card("Sarevok's Tome", "{4}", "Artifact — Book",
                "When this artifact enters, you take the initiative.\n{T}: Add {C}. If you have the initiative, add {C}{C} instead.\n{3}, {T}: Exile cards from " +
                "the top of your library until you exile a nonland card. You may cast that card without paying its mana cost. Activate only if you've completed a " +
                "dungeon."),
            Card("Sarinth Steelseeker", "{1}{G}", "Creature — Human Artificer Scout",
                "Whenever an artifact you control enters, look at the top card of your library. If it's a land card, you may reveal it and put it into your hand. " +
                "If you don't put the card into your hand, you may put it into your graveyard.", "1", "2"),
            Card("Sarkhan, Soul Aflame", "{1}{U}{R}", "Legendary Creature — Human Shaman",
                "Dragon spells you cast cost {1} less to cast.\nWhenever a Dragon you control enters, you may have Sarkhan become a copy of it until end of turn, " +
                "except its name is Sarkhan, Soul Aflame and it's legendary in addition to its other types.", "2", "4"),
            Card("Sauron, the Dark Lord", "{3}{U}{B}{R}", "Legendary Creature — Avatar Horror",
                "Ward—Sacrifice a legendary artifact or legendary creature.\nWhenever an opponent casts a spell, amass Orcs 1.\nWhenever an Army you control deals " +
                "combat damage to a player, the Ring tempts you.\nWhenever the Ring tempts you, you may discard your hand. If you do, draw four cards.", "7", "6"),
            Card("Savage Beating", "{3}{R}{R}", "Instant",
                "Cast this spell only during combat on your turn.\nChoose one —\n• Creatures you control gain double strike until end of turn.\n• Untap all " +
                "creatures you control. After this phase, there is an additional combat phase.\nEntwine {1}{R} (Choose both if you pay the entwine cost.)"),
            Card("Savage Stomp", "{2}{G}", "Sorcery",
                "This spell costs {2} less to cast if it targets a Dinosaur you control.\nPut a +1/+1 counter on target creature you control. Then that creature " +
                "fights target creature you don't control. (Each deals damage equal to its power to the other.)"),
            Card("Saving Grace", "{1}{W}", "Enchantment — Aura",
                "Flash\nEnchant creature you control\nWhen this Aura enters, all damage that would be dealt this turn to you and permanents you control is " +
                "dealt to enchanted creature instead.\nEnchanted creature gets +0/+3."),
            Card("Savor the Moment", "{1}{U}{U}", "Sorcery",
                "Take an extra turn after this one. Skip the untap step of that turn."),
            Card("Saw It Coming", "{1}{U}{U}", "Instant",
                "Counter target spell.\nForetell {1}{U} (During your turn, you may pay {2} and exile this card from your hand face down. Cast it on a later turn " +
                "for its foretell cost.)"),
            Card("Saw in Half", "{2}{B}", "Instant",
                "Destroy target creature. If that creature dies this way, its controller creates two tokens that are copies of that creature, except their power is " +
                "half that creature's power and their toughness is half that creature's toughness. Round up each time."),
            Card("Sawtusk Demolisher", "{4}{G}{G}", "Creature — Beast",
                "Mutate {3}{G} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nTrample\nWhenever this creature mutates, destroy target noncreature permanent. Its controller creates " +
                "a 3/3 green Beast creature token.", "6", "6"),
            Card("Scale Up", "{G}", "Sorcery",
                "Until end of turn, target creature you control becomes a green Wurm with base power and toughness 6/4.\nOverload {4}{G}{G} (You may cast this " +
                "spell for its overload cost. If you do, change \"target\" in its text to \"each.\")"),
            Card("Scaled Nurturer", "{1}{G}", "Creature — Dragon Druid",
                "{T}: Add {G}. When you spend this mana to cast a Dragon creature spell, you gain 2 life.", "0", "2"),
            Card("Scarlet Witch, Chaotic Avenger", "{2}{U}{R}", "Legendary Creature — Mutant Warlock Hero",
                "Flying\nWhenever Scarlet Witch deals combat damage to a player, look at the top two cards of your library, then exile them face down. " +
                "Then you may cast a Hero or noncreature spell from among cards exiled with Scarlet Witch without paying its mana cost.", "3", "3"),
            Card("Scheming Aspirant", "{1}{B}", "Creature — Phyrexian Advisor",
                "Whenever you proliferate, each opponent loses 2 life and you gain 2 life.", "1", "3"),
            Card("Scholar of New Horizons", "{1}{W}", "Creature — Human Scout",
                "This creature enters with a +1/+1 counter on it.\n{T}, Remove a counter from a permanent you control: Search your library for a Plains card and " +
                "reveal it. If an opponent controls more lands than you, you may put that card onto the battlefield tapped. If you don't put the card onto the " +
                "battlefield, put it into your hand. Then shuffle.", "1", "1"),
            Card("Scorched Ruins", "", "Land",
                "If this land would enter, sacrifice two untapped lands instead. If you do, put this land onto the battlefield. If you don't, put it into its " +
                "owner's graveyard.\n{T}: Add {C}{C}{C}{C}."),
            Card("Scorn-Blade Berserker", "{B}", "Creature — Human Berserker",
                "Backup 1 (When this creature enters, put a +1/+1 counter on target creature. If that's another creature, it gains the following ability until end " +
                "of turn.)\n{1}, Sacrifice this creature: Draw a card.", "0", "1"),
            Card("Scourge of Nel Toth", "{5}{B}{B}", "Creature — Zombie Dragon",
                "Flying\nYou may cast this creature from your graveyard by paying {B}{B} and sacrificing two creatures rather than paying its mana cost.", "6", "6"),
            Card("Scourge of the Throne", "{4}{R}{R}", "Creature — Dragon",
                "Flying\nDethrone (Whenever this creature attacks the player with the most life or tied for most life, put a +1/+1 counter on it.)\nWhenever " +
                "this creature attacks for the first time each turn, if it's attacking the player with the most life or tied for most life, untap all " +
                "attacking creatures. After this phase, there is an additional combat phase.", "5", "5"),
            Card("Scourglass", "{3}{W}{W}", "Artifact",
                "{T}, Sacrifice this artifact: Destroy all permanents except for artifacts and lands. Activate only during your upkeep."),
            Card("Scrabbling Claws", "{1}", "Artifact",
                "{T}: Target player exiles a card from their graveyard.\n{1}, Sacrifice this artifact: Exile target card from a graveyard. Draw a card."),
            Card("Scrambleverse", "{6}{R}{R}", "Sorcery",
                "For each nonland permanent, choose a player at random. Then each player gains control of each permanent for which they were chosen. Untap " +
                "those permanents."),
            Card("Scrap Mastery", "{3}{R}{R}", "Sorcery",
                "Each player exiles all artifact cards from their graveyard, then sacrifices all artifacts they control, then puts all cards they exiled " +
                "this way onto the battlefield."),
            Card("Scrap Trawler", "{3}", "Artifact Creature — Construct",
                "Whenever this creature dies or another artifact you control is put into a graveyard from the battlefield, return to your hand target artifact " +
                "card in your graveyard with lesser mana value.", "3", "2"),
            Card("Scrapshooter", "{1}{G}{G}", "Creature — Raccoon Archer",
                "Gift a card (You may promise an opponent a gift as you cast this spell. If you do, when it enters, they draw a card.)\nReach\nWhen this creature " +
                "enters, if the gift was promised, destroy target artifact or enchantment an opponent controls.", "4", "4"),
            Card("Screeching Scorchbeast", "{4}{B}{B}", "Creature — Bat Mutant",
                "Flying, menace\nWhenever this creature attacks, each player gets two rad counters.\nWhenever one or more nonland cards are milled, you may create " +
                "that many 2/2 black Zombie Mutant creature tokens. Do this only once each turn.", "5", "5"),
            Card("Scroll Rack", "{2}", "Artifact",
                "{1}, {T}: Exile any number of cards from your hand face down. Put that many cards from the top of your library into your hand. Then look at the " +
                "exiled cards and put them on top of your library in any order."),
            Card("Scroll of Fate", "{3}", "Artifact",
                "{T}: Manifest a card from your hand. (Put that card onto the battlefield face down as a 2/2 creature. Turn it face up any time for its mana cost " +
                "if it's a creature card.)"),
            Card("Scroll of Isildur", "{2}{U}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Gain control of up to one target artifact for as " +
                "long as you control this Saga. The Ring tempts you.\nII — Tap up to two target creatures. Put a stun counter on each of them.\nIII — Draw a card " +
                "for each tapped creature target opponent controls."),
            Card("Scrounging Bandar", "{1}{G}", "Creature — Cat Monkey",
                "This creature enters with two +1/+1 counters on it.\nAt the beginning of your upkeep, you may move any number of +1/+1 counters from this " +
                "creature onto another target creature.", "0", "0"),
            Card("Scrying Sheets", "", "Snow Land",
                "{T}: Add {C}.\n{1}{S}, {T}: Look at the top card of your library. If that card is snow, you may reveal it and put it into your hand. ({S} can be " +
                "paid with one mana from a snow source.)"),
            Card("Scuttlemutt", "{3}", "Artifact Creature — Scarecrow",
                "{T}: Add one mana of any color.\n{T}: Target creature becomes the color or colors of your choice until end of turn.", "2", "2"),
            Card("Scuzzback Scrounger", "{1}{R}", "Creature — Goblin Warrior",
                "At the beginning of your first main phase, you may blight 1. If you do, create a Treasure token. (To blight 1, put a -1/-1 counter on a creature " +
                "you control. A Treasure token is an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")", "3", "2"),
            Card("Scytheclaw Raptor", "{2}{R}", "Creature — Dinosaur",
                "Whenever a player casts a spell, if it's not their turn, this creature deals 4 damage to them.", "4", "3"),
            Card("Sea-Dasher Octopus", "{1}{U}{U}", "Creature — Octopus",
                "Mutate {1}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nFlash\nWhenever this creature deals combat damage to a player, draw a card.", "2", "2"),
            Card("Season of Gathering", "{4}{G}{G}", "Sorcery",
                "Choose up to five {P} worth of modes. You may choose the same mode more than once.\n{P} — Put a +1/+1 counter on a creature you control. It gains " +
                "vigilance and trample until end of turn.\n{P}{P} — Choose artifact or enchantment. Destroy all permanents of the chosen type.\n{P}{P}{P} — Draw " +
                "cards equal to the greatest power among creatures you control."),
            Card("Season of Weaving", "{4}{U}{U}", "Sorcery",
                "Choose up to five {P} worth of modes. You may choose the same mode more than once.\n{P} — Draw a card.\n{P}{P} — Choose an artifact or creature " +
                "you control. Create a token that's a copy of it.\n{P}{P}{P} — Return each nonland, nontoken permanent to its owner's hand."),
            Card("Season of the Burrow", "{3}{W}{W}", "Sorcery",
                "Choose up to five {P} worth of modes. You may choose the same mode more than once.\n{P} — Create a 1/1 white Rabbit creature token.\n{P}{P} — " +
                "Exile target nonland permanent. Its controller draws a card.\n{P}{P}{P} — Return target permanent card with mana value 3 or less from your " +
                "graveyard to the battlefield with an indestructible counter on it."),
            Card("Seasoned Dungeoneer", "{3}{W}", "Creature — Human Warrior",
                "When this creature enters, you take the initiative.\nWhenever you attack, target attacking Cleric, Rogue, Warrior, or Wizard gains protection " +
                "from creatures until end of turn. It explores. (Reveal the top card of your library. Put that card into your hand if it's a land. Otherwise, put " +
                "a +1/+1 counter on the creature, then put the card back or put it into your graveyard.)", "3", "4"),
            Card("Seasoned Pyromancer", "{1}{R}{R}", "Creature — Human Shaman",
                "When this creature enters, discard two cards, then draw two cards. For each nonland card discarded this way, create a 1/1 red Elemental creature " +
                "token.\n{3}{R}{R}, Exile this card from your graveyard: Create two 1/1 red Elemental creature tokens.", "2", "2"),
            Card("Seasons Past", "{4}{G}{G}", "Sorcery",
                "Return any number of cards with different mana values from your graveyard to your hand. Put Seasons Past on the bottom of its owner's " +
                "library."),
            Card("Seat of the Synod", "", "Artifact Land",
                "{T}: Add {U}."),
            Card("Second Harvest", "{2}{G}{G}", "Instant",
                "For each token you control, create a token that's a copy of that permanent."),
            Card("Second Sunrise", "{1}{W}{W}", "Instant",
                "Each player returns to the battlefield all artifact, creature, enchantment, and land cards in their graveyard that were put there from " +
                "the battlefield this turn."),
            Card("Secret Identity", "{U}", "Instant",
                "Choose one —\n• Conceal — Until end of turn, target creature you control becomes a Citizen with base power and toughness 1/1 and gains " +
                "hexproof.\n• Reveal — Until end of turn, target creature you control becomes a Hero with base power and toughness 3/4 and gains flying and " +
                "vigilance."),
            Card("Secret Plans", "{G}{U}", "Enchantment",
                "Face-down creatures you control get +0/+1.\nWhenever a permanent you control is turned face up, draw a card."),
            Card("Secret Tunnel", "", "Land — Cave",
                "This land can't be blocked.\n{T}: Add {C}.\n{4}, {T}: Two target creatures you control that share a creature type can't be blocked this turn."),
            Card("Securitron Squadron", "{1}{W}", "Artifact Creature — Robot",
                "Squad {3} (As an additional cost to cast this spell, you may pay {3} any number of times. When this creature enters, create that many tokens that " +
                "are copies of it.)\nVigilance\nWhenever a creature token you control enters, put a +1/+1 counter on it.", "2", "2"),
            Card("Security Bypass", "{1}{U}", "Enchantment — Aura",
                "Enchant creature\nAs long as enchanted creature is attacking alone, it can't be blocked.\nEnchanted creature has \"Whenever this creature deals " +
                "combat damage to a player, it connives.\" (Its controller draws a card, then discards a card. If they discarded a nonland card, they put a +1/+1 " +
                "counter on this creature.)"),
            Card("See Double", "{2}{U}{U}", "Instant",
                "This spell can't be copied.\nChoose one. If an opponent has eight or more cards in their graveyard, you may choose both instead.\n• Copy target " +
                "spell. You may choose new targets for the copy. (A copy of a permanent spell becomes a token.)\n• Create a token that's a copy of target creature."),
            Card("See the Truth", "{1}{U}", "Sorcery",
                "Look at the top three cards of your library. Put one of those cards into your hand and the rest on the bottom of your library in any order. If " +
                "this spell was cast from anywhere other than your hand, put each of those cards into your hand instead."),
            Card("Seedborn Muse", "{3}{G}{G}", "Creature — Spirit",
                "Untap all permanents you control during each other player's untap step.", "2", "4"),
            Card("Seedtime", "{1}{G}", "Instant",
                "Cast this spell only during your turn.\nTake an extra turn after this one if an opponent cast a blue spell this turn."),
            Card("Sefris of the Hidden Ways", "{W}{U}{B}", "Legendary Creature — Human Wizard",
                "Whenever one or more creature cards are put into your graveyard from anywhere, venture into the dungeon. This ability triggers only once each " +
                "turn. (To venture into the dungeon, enter the first room or advance to the next room.)\nCreate Undead — Whenever you complete a dungeon, return " +
                "target creature card from your graveyard to the battlefield.", "2", "3"),
            Card("Seifer Almasy", "{3}{R}", "Legendary Creature — Human Knight",
                "Whenever a creature you control attacks alone, it gains double strike until end of turn.\nFire Cross — Whenever Seifer Almasy deals combat damage " +
                "to a player, you may cast target instant or sorcery card with mana value 3 or less from your graveyard without paying its mana cost. If that " +
                "spell would be put into your graveyard, exile it instead.", "3", "4"),
            Card("Seismic Sense", "{G}", "Sorcery — Lesson",
                "Look at the top X cards of your library, where X is the number of lands you control. You may reveal a creature or land card from among them and " +
                "put it into your hand. Put the rest on the bottom of your library in a random order."),
            Card("Selective Obliteration", "{3}{C}{C}", "Sorcery",
                "Each player chooses a color. Then exile each permanent unless it's colorless or it's only the color its controller chose."),
            Card("Selfless Squire", "{3}{W}", "Creature — Human Soldier",
                "Flash\nWhen this creature enters, prevent all damage that would be dealt to you this turn.\nWhenever damage that would be dealt to you is " +
                "prevented, put that many +1/+1 counters on this creature.", "1", "1"),
            Card("Selvala's Stampede", "{4}{G}{G}", "Sorcery",
                "Council's dilemma — Starting with you, each player votes for wild or free. Reveal cards from the top of your library until you reveal a creature " +
                "card for each wild vote. Put those creature cards onto the battlefield, then shuffle the rest into your library. You may put a permanent card " +
                "from your hand onto the battlefield for each free vote."),
            Card("Selvala, Heart of the Wilds", "{1}{G}{G}", "Legendary Creature — Elf Scout",
                "Whenever another creature enters, its controller may draw a card if its power is greater than each other creature's power.\n{G}, {T}: Add X mana " +
                "in any combination of colors, where X is the greatest power among creatures you control.", "2", "3"),
            Card("Semblance Anvil", "{3}", "Artifact",
                "Imprint — When this artifact enters, you may exile a nonland card from your hand.\nSpells you cast that share a card type with the exiled card " +
                "cost {2} less to cast."),
            Card("Semester's End", "{3}{W}", "Instant",
                "Exile any number of target creatures and/or planeswalkers you control. At the beginning of the next end step, return each of them to the " +
                "battlefield under its owner's control. Each of them enters with an additional +1/+1 counter on it if it's a creature and an additional loyalty " +
                "counter on it if it's a planeswalker."),
            Card("Serra the Benevolent", "{2}{W}{W}", "Legendary Planeswalker — Serra",
                "+2: Creatures you control with flying get +1/+1 until end of turn.\n−3: Create a 4/4 white Angel creature token with flying and vigilance.\n−6: " +
                "You get an emblem with \"If you control a creature, damage that would reduce your life total to less than 1 reduces it to 1 instead.\"", loyalty: 4),
            Card("Serra's Emissary", "{4}{W}{W}{W}", "Creature — Angel",
                "Flying\nAs this creature enters, choose a card type.\nYou and creatures you control have protection from the chosen card type.", "7", "7"),
            Card("Serum Snare", "{1}{U}", "Instant",
                "Return target nonland permanent to its owner's hand. If that permanent had mana value 3 or less, proliferate. (Choose any number of permanents " +
                "and/or players, then give each another counter of each kind already there.)"),
            Card("Settle the Wreckage", "{2}{W}{W}", "Instant",
                "Exile all attacking creatures target player controls. That player may search their library for that many basic land cards, put those cards onto " +
                "the battlefield tapped, then shuffle."),
            Card("Sevinne's Reclamation", "{2}{W}", "Sorcery",
                "Return target permanent card with mana value 3 or less from your graveyard to the battlefield. If this spell was cast from a graveyard, you may " +
                "copy this spell and may choose a new target for the copy.\nFlashback {4}{W} (You may cast this card from your graveyard for its flashback cost. " +
                "Then exile it.)"),
            Card("Shabraz, the Skyshark", "{3}{W}{U}", "Legendary Creature — Shark Bird",
                "Partner with Brallin, Skyshark Rider\nFlying\nWhenever you draw a card, put a +1/+1 counter on Shabraz and you gain 1 life.\n{W/U}: Target Human " +
                "gains flying until end of turn.", "3", "3"),
            Card("Shadow Puppeteers", "{6}{U}", "Creature — Faerie Wizard",
                "Flying, ward {2}\nWhen this creature enters, create two 1/1 black Faerie Rogue creature tokens with flying.\nWhenever a creature you control with " +
                "flying attacks, you may have it become a red Dragon with base power and toughness 4/4 in addition to its other colors and types until end of turn.", "4", "4"),
            Card("Shadow of the Goblin", "{1}{R}", "Enchantment",
                "Unreliable Visions — At the beginning of your first main phase, discard a card. If you do, draw a card.\nUndying Vengeance — Whenever you play a " +
                "land or cast a spell from anywhere other than your hand, this enchantment deals 1 damage to each opponent."),
            Card("Shadow of the Grave", "{1}{B}", "Instant",
                "Return to your hand all cards in your graveyard that you cycled or discarded this turn."),
            Card("Shadow of the Second Sun", "{4}{U}{U}", "Enchantment — Aura",
                "Enchant player\nAt the beginning of each of enchanted player's postcombat main phases, there is an additional beginning phase after this phase. " +
                "(The end step happens after the added untap, upkeep, and draw steps.)"),
            Card("Shadowgrange Archfiend", "{6}{B}", "Creature — Demon",
                "When this creature enters, each opponent sacrifices a creature with the greatest power among creatures they control. You gain life equal " +
                "to the greatest power among creatures sacrificed this way.\nMadness—{2}{B}, Pay 8 life. (If you discard this card, discard it into exile. " +
                "When you do, cast it for its madness cost or put it into your graveyard.)", "8", "4"),
            Card("Shadowheart, Dark Justiciar", "{3}{B}", "Legendary Creature — Human Elf Cleric",
                "{1}{B}, {T}, Sacrifice another creature: Draw X cards, where X is that creature's power.\nChoose a Background (You can have a Background as a " +
                "second commander.)", "3", "4"),
            Card("Shadowspear", "{1}", "Legendary Artifact — Equipment",
                "Equipped creature gets +1/+1 and has trample and lifelink.\n{1}: Permanents your opponents control lose hexproof and indestructible until end of " +
                "turn.\nEquip {2}"),
            Card("Shakedown Heavy", "{2}{B}", "Creature — Ogre Warrior",
                "Menace\nWhenever this creature attacks, defending player may have you draw a card. If they do, untap this creature and remove it from " +
                "combat.", "6", "4"),
            Card("Shallow Grave", "{1}{B}", "Instant",
                "Return the top creature card of your graveyard to the battlefield. That creature gains haste until end of turn. Exile it at the beginning " +
                "of the next end step."),
            Card("Shaman of Forgotten Ways", "{2}{G}", "Creature — Human Shaman",
                "{T}: Add two mana in any combination of colors. Spend this mana only to cast creature spells.\nFormidable — {9}{G}{G}, {T}: Each player's life " +
                "total becomes the number of creatures they control. Activate only if creatures you control have total power 8 or greater.", "2", "3"),
            Card("Shang-Chi and the Ten Rings", "{1}{W}{U}", "Legendary Creature — Human Warrior Hero",
                "First strike\nWhenever you draw a card, put a +1/+1 counter on Shang-Chi.\nWhen the tenth +1/+1 counter is put on Shang-Chi, you draw " +
                "five cards and gain 5 life.", "2", "2"),
            Card("Shantotto, Tactician Magician", "{1}{U}{R}", "Legendary Creature — Dwarf Wizard",
                "Whenever you cast a noncreature spell, Shantotto gets +X/+0 until end of turn, where X is the amount of mana spent to cast that spell. If X is 4 " +
                "or more, draw a card.", "0", "4"),
            Card("Sharae of Numbing Depths", "{2}{W}{U}", "Legendary Creature — Merfolk Wizard",
                "When Sharae enters, tap target creature an opponent controls and put a stun counter on it. (If a permanent with a stun counter would become " +
                "untapped, remove one from it instead.)\nWhenever you tap one or more untapped creatures your opponents control, draw a card. This ability " +
                "triggers only once each turn.", "2", "3"),
            Card("Shared Animosity", "{2}{R}", "Enchantment",
                "Whenever a creature you control attacks, it gets +1/+0 until end of turn for each other attacking creature that shares a creature type with it."),
            Card("Shared Summons", "{3}{G}{G}", "Instant",
                "Search your library for up to two creature cards with different names, reveal them, put them into your hand, then shuffle."),
            Card("Shark Typhoon", "{5}{U}", "Enchantment",
                "Whenever you cast a noncreature spell, create an X/X blue Shark creature token with flying, where X is that spell's mana value.\nCycling " +
                "{X}{1}{U} ({X}{1}{U}, Discard this card: Draw a card.)\nWhen you cycle this card, create an X/X blue Shark creature token with flying."),
            Card("Shatter the Sky", "{2}{W}{W}", "Sorcery",
                "Each player who controls a creature with power 4 or greater draws a card. Then destroy all creatures."),
            Card("Shattering Spree", "{R}", "Sorcery",
                "Replicate {R} (When you cast this spell, copy it for each time you paid its replicate cost. You may choose new targets for the copies.)\nDestroy " +
                "target artifact."),
            Card("Shaun, Father of Synths", "{3}{U}{R}", "Legendary Creature — Human Scientist",
                "Whenever you attack, you may create a tapped and attacking token that's a copy of target attacking legendary creature you control other than " +
                "Shaun, except it's not legendary and it's a Synth artifact creature in addition to its other types.\nWhen Shaun leaves the battlefield, exile all " +
                "Synth tokens you control.", "3", "4"),
            Card("Shelinda, Yevon Acolyte", "{G}{W}", "Legendary Creature — Human Cleric",
                "Lifelink\nWhenever another creature you control enters, put a +1/+1 counter on that creature if its power is less than Shelinda's power. " +
                "Otherwise, put a +1/+1 counter on Shelinda.", "2", "2"),
            Card("Shenanigans", "{1}{R}", "Sorcery",
                "Destroy target artifact.\nDredge 1 (If you would draw a card, you may mill a card instead. If you do, return this card from your graveyard to " +
                "your hand.)"),
            Card("Shield Sphere", "{0}", "Artifact Creature — Wall",
                "Defender\nWhenever this creature blocks, put a -0/-1 counter on it.", "0", "6"),
            Card("Shielding Plax", "{2}{G/U}", "Enchantment — Aura",
                "({G/U} can be paid with either {G} or {U}.)\nEnchant creature\nWhen this Aura enters, draw a card.\nEnchanted creature can't be the target of " +
                "spells or abilities your opponents control."),
            Card("Shifting Ceratops", "{2}{G}{G}", "Creature — Dinosaur",
                "This spell can't be countered.\nProtection from blue (This creature can't be blocked, targeted, dealt damage, enchanted, or equipped by anything " +
                "blue.)\n{G}: This creature gains your choice of reach, trample, or haste until end of turn.", "5", "4"),
            Card("Shifting Grift", "{U}{U}", "Sorcery",
                "Spree (Choose one or more additional costs.)\n+ {2} — Exchange control of two target creatures.\n+ {1} — Exchange control of two target " +
                "artifacts.\n+ {1} — Exchange control of two target enchantments."),
            Card("Shifting Woodland", "", "Land",
                "This land enters tapped unless you control a Forest.\n{T}: Add {G}.\nDelirium — {2}{G}{G}: This land becomes a copy of target permanent card in " +
                "your graveyard until end of turn. Activate only if there are four or more card types among cards in your graveyard."),
            Card("Shilgengar, Sire of Famine", "{3}{B}{B}", "Legendary Creature — Elder Demon",
                "Flying\nSacrifice another creature: Create a Blood token. If you sacrificed an Angel this way, create a number of Blood tokens equal to its " +
                "toughness instead.\n{W/B}{W/B}{W/B}, Sacrifice six Blood tokens: Return each creature card from your graveyard to the battlefield with a finality " +
                "counter on it. Those creatures are Vampires in addition to their other types.", "6", "6"),
            Card("Shimmerwilds Growth", "{1}{G}", "Enchantment — Aura",
                "Enchant land\nAs this Aura enters, choose a color.\nEnchanted land is the chosen color.\nWhenever enchanted land is tapped for mana, its " +
                "controller adds an additional one mana of the chosen color."),
            Card("Shipbreaker Kraken", "{4}{U}{U}", "Creature — Kraken",
                "{6}{U}{U}: Monstrosity 4. (If this creature isn't monstrous, put four +1/+1 counters on it and it becomes monstrous.)\nWhen this creature " +
                "becomes monstrous, tap up to four target creatures. Those creatures don't untap during their controllers' untap steps for as long as you " +
                "control this creature.", "6", "6"),
            Card("Shoot the Sheriff", "{1}{B}", "Instant",
                "Destroy target non-outlaw creature. (Assassins, Mercenaries, Pirates, Rogues, and Warlocks are outlaws. Everyone else is fair game.)"),
            Card("Shorikai, Genesis Engine", "{2}{W}{U}", "Legendary Artifact — Vehicle",
                "{1}, {T}: Draw two cards, then discard a card. Create a 1/1 colorless Pilot creature token with \"This token crews Vehicles as though its power " +
                "were 2 greater.\"\nCrew 8 (Tap any number of creatures you control with total power 8 or more: This Vehicle becomes an artifact creature until " +
                "end of turn.)", "8", "8"),
            Card("Show and Tell", "{2}{U}", "Sorcery",
                "Each player may put an artifact, creature, enchantment, or land card from their hand onto the battlefield."),
            Card("Shredder's Technique", "{2}{B}", "Sorcery",
                "Sneak {B} (You may cast this spell for {B} if you also return an unblocked attacker you control to hand during the declare blockers " +
                "step.)\nDestroy target creature or enchantment. If an enchantment was destroyed this way, you lose 2 life."),
            Card("Shriekwood Devourer", "{5}{G}{G}", "Creature — Treefolk",
                "Trample\nWhenever you attack with one or more creatures, untap up to X lands, where X is the greatest power among those creatures.", "7", "5"),
            Card("Shuri, Wakandan Inventor", "{1}{U}", "Legendary Creature — Human Artificer Hero",
                "Artifact spells you cast cost {1} less to cast.\n{1}, {T}: Target artifact you control becomes a copy of a second target artifact you control " +
                "until end of turn, except it isn't legendary. Activate only as a sorcery.", "2", "1"),
            Card("Sicarian Infiltrator", "{2}{U}", "Artifact Creature — Human Soldier",
                "Flash\nSquad {2} (As an additional cost to cast this spell, you may pay {2} any number of times. When this creature enters, create that many " +
                "tokens that are copies of it.)\nBenediction of the Omnissiah — When this creature enters, draw a card.", "1", "2"),
            Card("Sidar Jabari of Zhalfir", "{1}{W}{U}{B}", "Legendary Creature — Human Knight",
                "Eminence — Whenever you attack with one or more Knights, if Sidar Jabari is in the command zone or on the battlefield, draw a card, then discard " +
                "a card.\nFlying, first strike\nWhenever Sidar Jabari deals combat damage to a player, return target Knight creature card from your graveyard to " +
                "the battlefield.", "4", "3"),
            Card("Sidisi, Undead Vizier", "{3}{B}{B}", "Legendary Creature — Zombie Snake",
                "Deathtouch\nExploit (When this creature enters, you may sacrifice a creature.)\nWhen Sidisi exploits a creature, you may search your library for " +
                "a card, put it into your hand, then shuffle.", "4", "6"),
            Card("Siege Behemoth", "{5}{G}{G}", "Creature — Beast",
                "Hexproof\nAs long as this creature is attacking, for each creature you control, you may have that creature assign its combat damage as though it " +
                "weren't blocked.", "7", "4"),
            Card("Sigarda's Aid", "{W}", "Enchantment",
                "You may cast Aura and Equipment spells as though they had flash.\nWhenever an Equipment you control enters, you may attach it to target creature " +
                "you control."),
            Card("Sigarda's Splendor", "{2}{W}{W}", "Enchantment",
                "As this enchantment enters, note your life total.\nAt the beginning of your upkeep, draw a card if your life total is greater than or " +
                "equal to the last noted life total for this enchantment. Then note your life total.\nWhenever you cast a white spell, you gain 1 life."),
            Card("Sigarda's Vanguard", "{4}{W}", "Creature — Angel",
                "Flash\nFlying\nWhenever this creature enters or attacks, choose any number of creatures with different powers. Those creatures gain " +
                "double strike until end of turn.", "3", "3"),
            Card("Sigiled Sword of Valeron", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+0, has vigilance, and is a Knight in addition to its other types.\nWhenever equipped creature attacks, create a 2/2 " +
                "white Knight creature token with vigilance that's attacking.\nEquip {3}"),
            Card("Signature Slam", "{2}{G}", "Instant",
                "Put a +1/+1 counter on target creature you control, then each modified creature you control deals damage equal to its power to target creature " +
                "you don't control. (Equipment, Auras you control, and counters are modifications.)"),
            Card("Silence", "{W}", "Instant",
                "Your opponents can't cast spells this turn."),
            Card("Silent Arbiter", "{4}", "Artifact Creature — Construct",
                "No more than one creature can attack each combat.\nNo more than one creature can block each combat.", "1", "5"),
            Card("Silent Hallcreeper", "{1}{U}", "Enchantment Creature — Horror",
                "This creature can't be blocked.\nWhenever this creature deals combat damage to a player, choose one that hasn't been chosen —\n• Put two +1/+1 " +
                "counters on this creature.\n• Draw a card.\n• This creature becomes a copy of another target creature you control.", "1", "1"),
            Card("Silent-Blade Oni", "{3}{U}{U}{B}{B}", "Creature — Demon Ninja",
                "Ninjutsu {4}{U}{B} ({4}{U}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever this creature deals combat damage to a player, look at that player's hand. You may cast a spell from among those cards " +
                "without paying its mana cost.", "6", "5"),
            Card("Silk, Web Weaver", "{2}{G}{W}", "Legendary Creature — Spider Human Hero",
                "Web-slinging {1}{G}{W} (You may cast this spell for {1}{G}{W} if you also return a tapped creature you control to its owner's hand.)\nWhenever " +
                "you cast a creature spell, create a 1/1 green and white Human Citizen creature token.\n{3}{G}{W}: Creatures you control get +2/+2 and gain " +
                "vigilance until end of turn.", "3", "5"),
            Card("Silver Scrutiny", "{X}{U}{U}", "Sorcery",
                "You may cast this spell as though it had flash if X is 3 or less.\nDraw X cards."),
            Card("Silver-Fur Master", "{U}{B}", "Creature — Rat Ninja",
                "Ninjutsu {U}{B} ({U}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nNinjutsu abilities you activate cost {1} less to activate.\nOther Ninja and Rogue creatures you control get +1/+1.", "2", "2"),
            Card("Silverblade Paladin", "{1}{W}{W}", "Creature — Human Knight",
                "Soulbond (You may pair this creature with another unpaired creature when either enters. They remain paired for as long as you control both of " +
                "them.)\nAs long as this creature is paired with another creature, both creatures have double strike.", "2", "2"),
            Card("Silverfur Partisan", "{2}{G}", "Creature — Wolf Warrior",
                "Trample\nWhenever a Wolf or Werewolf you control becomes the target of an instant or sorcery spell, create a 2/2 green Wolf creature " +
                "token.", "2", "2"),
            Card("Silverquill Lecturer", "{4}{W}", "Creature — Kor Wizard",
                "Creature spells you cast have demonstrate. (Whenever you cast a creature spell, you may copy it. If you do, choose an opponent to also copy it. " +
                "Each copy becomes a token.)", "3", "3"),
            Card("Silverquill, the Disputant", "{2}{W}{B}", "Legendary Creature — Elder Dragon",
                "Flying, vigilance\nEach instant and sorcery spell you cast has casualty 1. (As you cast that spell, you may sacrifice a creature with power 1 or " +
                "greater. When you do, copy the spell and you may choose new targets for the copy.)", "4", "4"),
            Card("Simian Spirit Guide", "{2}{R}", "Creature — Ape Spirit",
                "Exile this card from your hand: Add {R}.", "2", "2"),
            Card("Sin Prodder", "{2}{R}", "Creature — Devil",
                "Menace\nAt the beginning of your upkeep, reveal the top card of your library. Any opponent may have you put that card into your " +
                "graveyard. If a player does, this creature deals damage to that player equal to that card's mana value. Otherwise, put that card into " +
                "your hand.", "3", "2"),
            Card("Single Combat", "{3}{W}{W}", "Sorcery",
                "Each player chooses a creature or planeswalker they control, then sacrifices the rest. Players can't cast creature or planeswalker spells until " +
                "the end of your next turn."),
            Card("Sinister Gnarlbark", "{2}{B}", "Creature — Treefolk Warlock",
                "At the beginning of your end step, draw a card and blight 1. (Put a -1/-1 counter on a creature you control.)", "0", "4"),
            Card("Sinkhole Surveyor", "{1}{B}", "Creature — Bird Scout",
                "Flying\nWhenever this creature attacks, you lose 1 life and this creature endures 1. (Put a +1/+1 counter on it or create a 1/1 white Spirit " +
                "creature token.)", "1", "3"),
            Card("Siphon Insight", "{U}{B}", "Instant",
                "Look at the top two cards of target opponent's library. Exile one of them face down and put the other on the bottom of that library. You may play " +
                "the exiled card for as long as it remains exiled, and you may spend mana as though it were mana of any color to cast that spell.\nFlashback " +
                "{1}{U}{B}"),
            Card("Siren's Ruse", "{1}{U}", "Instant",
                "Exile target creature you control, then return that card to the battlefield under its owner's control. If a Pirate was exiled this way, draw a " +
                "card."),
            Card("Sivriss, Nightmare Speaker", "{3}{B}", "Legendary Creature — Snake Cleric Warlock",
                "{T}, Sacrifice another creature or an artifact: For each opponent, you mill a card, then return that card from your graveyard to your " +
                "hand unless that player pays 3 life. (To mill a card, put the top card of your library into your graveyard.)\nChoose a Background (You " +
                "can have a Background as a second commander.)", "3", "3"),
            Card("Six", "{2}{G}", "Legendary Creature — Treefolk",
                "Reach\nWhenever Six attacks, mill three cards. You may put a land card from among them into your hand.\nDuring your turn, nonland permanent cards " +
                "in your graveyard have retrace. (You may cast permanent cards from your graveyard by discarding a land card in addition to paying their other " +
                "costs.)", "2", "4"),
            Card("Six-Sided Die", "{2}{B}", "Instant",
                "Choose target creature. Roll a six-sided die.\n1 — It has base toughness 1 until end of turn.\n2 — Put two -1/-1 counters on it.\n3 — " +
                "Six-Sided Die deals 3 damage to it and you gain 3 life.\n4 — It gets -4/-4 until end of turn.\n5 — Destroy it.\n6 — Exile it."),
            Card("Skeleton Crew", "{3}{B}", "Creature — Skeleton Pirate",
                "Each other creature you control that's a Skeleton or Pirate gets +1/+1.\nWhenever one or more creature cards leave your graveyard, create a 2/2 " +
                "black Skeleton Pirate creature token. (This ability triggers only from the battlefield.)\n{5}{B}: Return this card from your graveyard to the " +
                "battlefield tapped.", "3", "3"),
            Card("Skemfar Shadowsage", "{3}{B}", "Creature — Elf Cleric",
                "When this creature enters, choose one —\n• Each opponent loses X life, where X is the greatest number of creatures you control that have a " +
                "creature type in common.\n• You gain X life, where X is the greatest number of creatures you control that have a creature type in common.", "2", "5"),
            Card("Skitterbeam Battalion", "{9}", "Artifact Creature — Construct",
                "Prototype {3}{R}{R} — 2/2 (You may cast this spell with different mana cost, color, and size. It keeps its abilities and types.)\nTrample, " +
                "haste\nWhen this creature enters, if you cast it, create two tokens that are copies of it.", "4", "4"),
            Card("Skrelv, Defector Mite", "{W}", "Legendary Artifact Creature — Phyrexian Mite",
                "Toxic 1 (Players dealt combat damage by this creature also get a poison counter.)\nSkrelv can't block.\n{W/P}, {T}: Choose a color. Another " +
                "target creature you control gains toxic 1 and hexproof from that color until end of turn. It can't be blocked by creatures of that color this " +
                "turn. ({W/P} can be paid with either {W} or 2 life.)", "1", "1"),
            Card("Skullcrack", "{1}{R}", "Instant",
                "Players can't gain life this turn. Damage can't be prevented this turn. Skullcrack deals 3 damage to target player or planeswalker."),
            Card("Skullsnatcher", "{1}{B}", "Creature — Rat Ninja",
                "Ninjutsu {B} ({B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever this creature deals combat damage to a player, exile up to two target cards from that player's graveyard.", "2", "1"),
            Card("Skyclave Apparition", "{1}{W}{W}", "Creature — Kor Spirit",
                "When this creature enters, exile up to one target nonland, nontoken permanent you don't control with mana value 4 or less.\nWhen this creature " +
                "leaves the battlefield, the exiled card's owner creates an X/X blue Illusion creature token, where X is the mana value of the exiled card.", "2", "2"),
            Card("Skyclave Relic", "{3}", "Artifact",
                "Kicker {3}\nIndestructible\nWhen this artifact enters, if it was kicked, create two tapped tokens that are copies of this artifact.\n{T}: " +
                "Add one mana of any color."),
            Card("Skycoach Waypoint", "", "Land",
                "{T}: Add {C}.\n{3}, {T}: Target creature becomes prepared. (Only creatures with prepare spells can become prepared.)"),
            Card("Skyserpent Seeker", "{G}{U}", "Creature — Snake",
                "Flying, deathtouch\nExhaust — {4}: Reveal cards from the top of your library until you reveal two land cards. Put those land cards onto the " +
                "battlefield tapped and the rest on the bottom of your library in a random order. Put a +1/+1 counter on this creature. (Activate each exhaust " +
                "ability only once.)", "1", "1"),
            Card("Slagstone Refinery", "{4}", "Artifact",
                "Whenever this artifact or another nontoken artifact you control is put into a graveyard from the battlefield or is put into exile from the " +
                "battlefield, create a tapped Powerstone token. (It's an artifact with \"{T}: Add {C}. This mana can't be spent to cast a nonartifact spell.\")"),
            Card("Slash of Light", "{1}{W}", "Instant",
                "Slash of Light deals damage equal to the number of creatures you control plus the number of Equipment you control to target creature."),
            Card("Slash the Ranks", "{3}{W}{W}", "Sorcery",
                "Destroy all creatures and planeswalkers except for commanders."),
            Card("Slaughter the Strong", "{1}{W}{W}", "Sorcery",
                "Each player chooses any number of creatures they control with total power 4 or less, then sacrifices all other creatures they control."),
            Card("Slime Against Humanity", "{2}{G}", "Sorcery",
                "Create a 0/0 green Ooze creature token with trample. Put X +1/+1 counters on it, where X is two plus the total number of cards you own in " +
                "exile and in your graveyard that are Oozes or are named Slime Against Humanity.\nA deck can have any number of cards named Slime Against " +
                "Humanity."),
            Card("Slimefoot and Squee", "{B}{R}{G}", "Legendary Creature — Fungus Goblin",
                "Whenever Slimefoot and Squee enters or attacks, create a 1/1 green Saproling creature token.\n{1}{B}{R}{G}, Sacrifice a Saproling: Return " +
                "this card and up to one other target creature card from your graveyard to the battlefield. Activate only as a sorcery.", "3", "3"),
            Card("Slinn Voda, the Rising Deep", "{6}{U}{U}", "Legendary Creature — Leviathan",
                "Kicker {1}{U} (You may pay an additional {1}{U} as you cast this spell.)\nWhen Slinn Voda enters, if it was kicked, return all creatures to their " +
                "owners' hands except for Merfolk, Krakens, Leviathans, Octopuses, and Serpents.", "8", "8"),
            Card("Slithermuse", "{2}{U}{U}", "Creature — Elemental",
                "When this creature leaves the battlefield, choose an opponent. If that player has more cards in hand than you, draw cards equal to the " +
                "difference.\nEvoke {3}{U} (You may cast this spell for its evoke cost. If you do, it's sacrificed when it enters.)", "3", "3"),
            Card("Sliver Hivelord", "{W}{U}{B}{R}{G}", "Legendary Creature — Sliver",
                "Sliver creatures you control have indestructible. (Damage and effects that say \"destroy\" don't destroy them.)", "5", "5"),
            Card("Sliver Legion", "{W}{U}{B}{R}{G}", "Legendary Creature — Sliver",
                "All Sliver creatures get +1/+1 for each other Sliver on the battlefield.", "7", "7"),
            Card("Sliver Overlord", "{W}{U}{B}{R}{G}", "Legendary Creature — Sliver Mutant",
                "{3}: Search your library for a Sliver card, reveal that card, put it into your hand, then shuffle.\n{3}: Gain control of target Sliver. (This " +
                "effect lasts indefinitely.)", "7", "7"),
            Card("Sliver Queen", "{W}{U}{B}{R}{G}", "Legendary Creature — Sliver",
                "{2}: Create a 1/1 colorless Sliver creature token.", "7", "7"),
            Card("Slurrk, All-Ingesting", "{5}{G}", "Legendary Creature — Ooze",
                "Slurrk enters with five +1/+1 counters on it.\nWhenever Slurrk or another creature you control dies, if it had a +1/+1 counter on it, put " +
                "a +1/+1 counter on each creature you control that has a +1/+1 counter on it.\nPartner (You can have two commanders if both have partner.)", "0", "0"),
            Card("Smaug the Impenetrable", "{5}{B}{R}", "Legendary Creature — Dragon",
                "Flying, indestructible, haste\nWhenever Smaug is dealt noncombat damage, create that many Treasure tokens.", "8", "7"),
            Card("Smaug, Wicked Worm", "{3}{B}{R}", "Legendary Creature — Dragon",
                "Flying\nWhen Smaug enters, create X tapped Treasure tokens, where X is the number of artifacts your opponents control.\nWhenever you cast a " +
                "spell, if mana from a Treasure was spent to cast it, you draw a card and lose 1 life.", "5", "5"),
            Card("Smirking Spelljacker", "{4}{U}", "Creature — Djinn Wizard Rogue",
                "Flash\nFlying\nWhen this creature enters, exile target spell an opponent controls.\nWhenever this creature attacks, if a card is exiled " +
                "with it, you may cast the exiled card without paying its mana cost.", "3", "3"),
            Card("Smite the Deathless", "{1}{R}", "Instant",
                "Smite the Deathless deals 3 damage to target creature. That creature loses indestructible until end of turn. If that creature would die this " +
                "turn, exile it instead."),
            Card("Smoke", "{R}{R}", "Enchantment",
                "Players can't untap more than one creature during their untap steps."),
            Card("Smuggler's Copter", "{2}", "Artifact — Vehicle",
                "Flying\nWhenever this Vehicle attacks or blocks, you may draw a card. If you do, discard a card.\nCrew 1 (Tap any number of creatures you control " +
                "with total power 1 or more: This Vehicle becomes an artifact creature until end of turn.)", "3", "3"),
            Card("Sméagol, Helpful Guide", "{1}{B}{G}", "Legendary Creature — Halfling Horror",
                "At the beginning of your end step, if a creature died under your control this turn, the Ring tempts you.\nWhenever the Ring tempts you, target " +
                "opponent reveals cards from the top of their library until they reveal a land card. Put that card onto the battlefield tapped under your control " +
                "and the rest into their graveyard.", "4", "2"),
            Card("Snap", "{1}{U}", "Instant",
                "Return target creature to its owner's hand. Untap up to two lands."),
            Card("Snapcaster Mage", "{1}{U}", "Creature — Human Wizard",
                "Flash\nWhen this creature enters, target instant or sorcery card in your graveyard gains flashback until end of turn. The flashback cost is equal " +
                "to its mana cost. (You may cast that card from your graveyard for its flashback cost. Then exile it.)", "2", "1"),
            Card("Snuff Out", "{3}{B}", "Instant",
                "If you control a Swamp, you may pay 4 life rather than pay this spell's mana cost.\nDestroy target nonblack creature. It can't be regenerated."),
            Card("Soaring Lightbringer", "{4}{W}", "Enchantment Creature — Bird Glimmer",
                "Flying\nOther enchantment creatures you control have flying.\nWhenever you attack a player, create a 1/1 white Glimmer enchantment creature token " +
                "that's tapped and attacking that player.", "4", "5"),
            Card("Sokenzan, Crucible of Defiance", "", "Legendary Land",
                "{T}: Add {R}.\nChannel — {3}{R}, Discard this card: Create two 1/1 colorless Spirit creature tokens. They gain haste until end of turn. This " +
                "ability costs {1} less to activate for each legendary creature you control."),
            Card("Sokka, Bold Boomeranger", "{U}{R}", "Legendary Creature — Human Warrior Ally",
                "When Sokka enters, discard up to two cards, then draw that many cards.\nWhenever you cast an artifact or Lesson spell, put a +1/+1 counter on " +
                "Sokka.", "1", "1"),
            Card("Sol Talisman", "", "Artifact",
                "Suspend 3—{1} (Rather than cast this card from your hand, pay {1} and exile it with three time counters on it. At the beginning of your upkeep, " +
                "remove a time counter. When the last is removed, you may cast it without paying its mana cost.)\n{T}: Add {C}{C}."),
            Card("Solemnity", "{2}{W}", "Enchantment",
                "Players can't get counters.\nCounters can't be put on artifacts, creatures, enchantments, or lands."),
            Card("Solitary Sanctuary", "{2}{W}", "Enchantment",
                "When this enchantment enters, tap target creature an opponent controls and put a stun counter on it. (If a permanent with a stun counter would " +
                "become untapped, remove one from it instead.)\nWhenever you tap an untapped creature an opponent controls, put a +1/+1 counter on target creature " +
                "you control."),
            Card("Solphim, Mayhem Dominus", "{2}{R}{R}", "Legendary Creature — Phyrexian Horror",
                "If a source you control would deal noncombat damage to an opponent or a permanent an opponent controls, it deals double that damage to that player " +
                "or permanent instead.\n{1}{R/P}{R/P}, Discard two cards: Put an indestructible counter on Solphim. ({R/P} can be paid with either {R} or 2 life.)", "5", "4"),
            Card("Solstice Revelations", "{2}{R}", "Instant — Lesson",
                "Exile cards from the top of your library until you exile a nonland card. You may cast that card without paying its mana cost if the spell's mana " +
                "value is less than the number of Mountains you control. If you don't cast that card this way, put it into your hand.\nFlashback {6}{R} (You may " +
                "cast this card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Song of Freyalise", "{1}{G}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI, II — Until your next turn, creatures you control " +
                "gain \"{T}: Add one mana of any color.\"\nIII — Put a +1/+1 counter on each creature you control. Those creatures gain vigilance, trample, and " +
                "indestructible until end of turn."),
            Card("Song of the Dryads", "{2}{G}", "Enchantment — Aura",
                "Enchant permanent\nEnchanted permanent is a colorless Forest land."),
            Card("Songbirds' Blessing", "{3}{W}", "Enchantment — Aura",
                "Enchant creature\nWhenever enchanted creature attacks, reveal cards from the top of your library until you reveal an Aura card. You may put that " +
                "card onto the battlefield. If you don't, put it into your hand. Put the rest on the bottom of your library in a random order."),
            Card("Sorcerous Squall", "{6}{U}{U}{U}", "Sorcery",
                "Delve (Each card you exile from your graveyard while casting this spell pays for {1}.)\nTarget opponent mills nine cards, then you may " +
                "cast an instant or sorcery spell from that player's graveyard without paying its mana cost. If that spell would be put into a graveyard, " +
                "exile it instead."),
            Card("Sorin the Mirthless", "{2}{B}{B}", "Legendary Planeswalker — Sorin",
                "+1: Look at the top card of your library. You may reveal that card and put it into your hand. If you do, you lose life equal to its mana " +
                "value.\n−2: Create a 2/3 black Vampire creature token with flying and lifelink.\n−7: Sorin deals 13 damage to any target. You gain 13 life.", loyalty: 4),
            Card("Sorin, Grim Nemesis", "{4}{W}{B}", "Legendary Planeswalker — Sorin",
                "+1: Reveal the top card of your library and put that card into your hand. Each opponent loses life equal to its mana value.\n−X: Sorin deals X " +
                "damage to target creature or planeswalker and you gain X life.\n−9: Create a number of 1/1 black Vampire Knight creature tokens with lifelink " +
                "equal to the highest life total among all players.", loyalty: 6),
            Card("Sorin, Vengeful Bloodlord", "{2}{W}{B}", "Legendary Planeswalker — Sorin",
                "During your turn, creatures and planeswalkers you control have lifelink.\n+2: Sorin deals 1 damage to target player or planeswalker.\n−X: Return " +
                "target creature card with mana value X from your graveyard to the battlefield. That creature is a Vampire in addition to its other types.", loyalty: 4),
            Card("Soul Partition", "{1}{W}", "Instant",
                "Exile target nonland permanent. For as long as that card remains exiled, its owner may play it. A spell cast by an opponent this way costs {2} " +
                "more to cast."),
            Card("Soul Snare", "{W}", "Enchantment",
                "{W}, Sacrifice this enchantment: Exile target creature that's attacking you or a planeswalker you control."),
            Card("Soul Warden", "{W}", "Creature — Human Cleric",
                "Whenever another creature enters, you gain 1 life.", "1", "1"),
            Card("Soul of Windgrace", "{1}{B}{R}{G}", "Legendary Creature — Cat Avatar",
                "Whenever Soul of Windgrace enters or attacks, you may put a land card from a graveyard onto the battlefield tapped under your control.\n{G}, " +
                "Discard a land card: You gain 3 life.\n{1}{R}, Discard a land card: Draw a card.\n{2}{B}, Discard a land card: Soul of Windgrace gains " +
                "indestructible until end of turn. Tap it.", "5", "4"),
            Card("Soul's Majesty", "{4}{G}", "Sorcery",
                "Draw cards equal to the power of target creature you control."),
            Card("Soulless Jailer", "{2}", "Artifact Creature — Phyrexian Golem",
                "Permanent cards in graveyards can't enter the battlefield.\nPlayers can't cast noncreature spells from graveyards or exile.", "0", "4"),
            Card("Souvenir Snatcher", "{4}{U}", "Creature — Bird",
                "Mutate {5}{U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the creature " +
                "on top plus all abilities from under it.)\nFlying\nWhenever this creature mutates, gain control of target noncreature artifact.", "4", "4"),
            Card("Sovereign Okinec Ahau", "{2}{G}{W}", "Legendary Creature — Cat Noble",
                "Ward {2}\nWhenever Sovereign Okinec Ahau attacks, for each creature you control with power greater than that creature's base power, put a number " +
                "of +1/+1 counters on that creature equal to the difference.", "3", "4"),
            Card("Sower of Temptation", "{2}{U}{U}", "Creature — Faerie Wizard",
                "Flying\nWhen this creature enters, gain control of target creature for as long as this creature remains on the battlefield.", "2", "2"),
            Card("Sowing Mycospawn", "{3}{G}", "Creature — Eldrazi Fungus",
                "Devoid (This card has no color.)\nKicker {1}{C} (You may pay an additional {1}{C} as you cast this spell.)\nWhen you cast this spell, search your " +
                "library for a land card, put it onto the battlefield, then shuffle.\nWhen you cast this spell, if it was kicked, exile target land.", "3", "3"),
            Card("Space Marine Devastator", "{3}{W}", "Creature — Astartes Warrior",
                "Squad {2} (As an additional cost to cast this spell, you may pay {2} any number of times. When this creature enters, create that many tokens that " +
                "are copies of it.)\nGrav-cannon — When this creature enters, destroy up to one target artifact or enchantment.", "3", "3"),
            Card("Spark Double", "{3}{U}", "Creature — Illusion",
                "You may have this creature enter as a copy of a creature or planeswalker you control, except it enters with an additional +1/+1 counter on " +
                "it if it's a creature, it enters with an additional loyalty counter on it if it's a planeswalker, and it isn't legendary.", "0", "0"),
            Card("Spawnbed Protector", "{7}", "Creature — Eldrazi",
                "At the beginning of your end step, return up to one target Eldrazi creature card from your graveyard to your hand. Create two 1/1 colorless " +
                "Eldrazi Scion creature tokens with \"Sacrifice this token: Add {C}.\"", "6", "8"),
            Card("Spear of Heliod", "{1}{W}{W}", "Legendary Enchantment Artifact",
                "Creatures you control get +1/+1.\n{1}{W}{W}, {T}: Destroy target creature that dealt damage to you this turn."),
            Card("Spectacular Showdown", "{1}{R}", "Sorcery",
                "Put a double strike counter on target creature, then goad each creature that had a double strike counter put on it this way. (Until your next " +
                "turn, those creatures attack each combat if able and attack a player other than you if able.)\nOverload {4}{R}{R}{R} (You may cast this spell for " +
                "its overload cost. If you do, change \"target\" in its text to \"each.\")"),
            Card("Spectra Ward", "{3}{W}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +2/+2 and has protection from each color. This effect doesn't remove Auras. (It can't be blocked, " +
                "targeted, or dealt damage by anything that's white, blue, black, red, or green.)"),
            Card("Spectral Searchlight", "{3}", "Artifact",
                "{T}: Choose a player. That player adds one mana of any color they choose."),
            Card("Spell Burst", "{X}{U}", "Instant",
                "Buyback {3} (You may pay an additional {3} as you cast this spell. If you do, put this card into your hand as it resolves.)\nCounter target spell " +
                "with mana value X."),
            Card("Spell Stutter", "{1}{U}", "Instant",
                "Counter target spell unless its controller pays {2} plus an additional {1} for each Faerie you control."),
            Card("Spellskite", "{2}", "Artifact Creature — Phyrexian Horror",
                "{U/P}: Change a target of target spell or ability to this creature. ({U/P} can be paid with either {U} or 2 life.)", "0", "4"),
            Card("Spellstutter Sprite", "{1}{U}", "Creature — Faerie Wizard",
                "Flash\nFlying\nWhen this creature enters, counter target spell with mana value X or less, where X is the number of Faeries you control.", "1", "1"),
            Card("Spelunking", "{2}{G}", "Enchantment",
                "When this enchantment enters, draw a card, then you may put a land card from your hand onto the battlefield. If you put a Cave onto the " +
                "battlefield this way, you gain 4 life.\nLands you control enter untapped."),
            Card("Sphere of Safety", "{4}{W}", "Enchantment",
                "Creatures can't attack you or planeswalkers you control unless their controller pays {X} for each of those creatures, where X is the number of " +
                "enchantments you control."),
            Card("Sphinx of Foresight", "{2}{U}{U}", "Creature — Sphinx",
                "You may reveal this card from your opening hand. If you do, scry 3 at the beginning of your first upkeep.\nFlying\nAt the beginning of " +
                "your upkeep, scry 1.", "4", "4"),
            Card("Sphinx of the Second Sun", "{6}{U}{U}", "Creature — Sphinx",
                "Flying\nAt the beginning of each of your postcombat main phases, there is an additional beginning phase after this phase. (The beginning phase " +
                "includes the untap, upkeep, and draw steps.)", "6", "6"),
            Card("Sphinx's Tutelage", "{2}{U}", "Enchantment",
                "Whenever you draw a card, target opponent mills two cards. If two nonland cards that share a color were milled this way, repeat this " +
                "process.\n{5}{U}: Draw a card, then discard a card."),
            Card("Spider-Man India", "{3}{G}{W}", "Legendary Creature — Spider Human Hero",
                "Web-slinging {1}{G}{W} (You may cast this spell for {1}{G}{W} if you also return a tapped creature you control to its owner's hand.)\nPavitr's " +
                "Sevā — Whenever you cast a creature spell, put a +1/+1 counter on target creature you control. It gains flying until end of turn.", "4", "4"),
            Card("Spider-Man Noir", "{4}{B}", "Legendary Creature — Spider Human Hero",
                "Menace\nWhenever a creature you control attacks alone, put a +1/+1 counter on it. Then surveil X, where X is the number of counters on it. (Look " +
                "at the top X cards of your library, then put any number of them into your graveyard and the rest on top of your library in any order.)", "4", "4"),
            Card("Spider-Man, Brooklyn Visionary", "{4}{G}", "Legendary Creature — Spider Human Hero",
                "Web-slinging {2}{G} (You may cast this spell for {2}{G} if you also return a tapped creature you control to its owner's hand.)\nWhen Spider-Man " +
                "enters, search your library for a basic land card, put it onto the battlefield tapped, then shuffle.", "4", "3"),
            Card("Spider-Punk", "{1}{R}", "Legendary Creature — Spider Human Hero",
                "Riot (This creature enters with your choice of a +1/+1 counter or haste.)\nOther Spiders you control have riot.\nSpells and abilities can't be " +
                "countered.\nDamage can't be prevented.", "2", "1"),
            Card("Spider-Sense", "{1}{U}", "Instant",
                "Web-slinging {U} (You may cast this spell for {U} if you also return a tapped creature you control to its owner's hand.)\nCounter target instant " +
                "spell, sorcery spell, or triggered ability."),
            Card("Spider-UK", "{3}{W}", "Legendary Creature — Spider Human Hero",
                "Web-slinging {2}{W} (You may cast this spell for {2}{W} if you also return a tapped creature you control to its owner's hand.)\nAt the beginning " +
                "of your end step, if two or more creatures entered the battlefield under your control this turn, you draw a card and gain 2 life.", "3", "4"),
            Card("Spinerock Knoll", "", "Land",
                "Hideaway 4 (When this land enters, look at the top four cards of your library, exile one face down, then put the rest on the bottom in a random " +
                "order.)\nThis land enters tapped.\n{T}: Add {R}.\n{R}, {T}: You may play the exiled card without paying its mana cost if an opponent was dealt 7 " +
                "or more damage this turn."),
            Card("Spinner of Souls", "{2}{G}", "Creature — Spider Spirit",
                "Reach\nWhenever another nontoken creature you control dies, you may reveal cards from the top of your library until you reveal a creature card. " +
                "Put that card into your hand and the rest on the bottom of your library in a random order.", "4", "3"),
            Card("Spinneret and Spiderling", "{R}", "Legendary Creature — Spider Human Hero",
                "Whenever you attack with two or more Spiders, put a +1/+1 counter on Spinneret and Spiderling.\nWhenever Spinneret and Spiderling deals 4 or more " +
                "damage, exile the top card of your library. Until the end of your next turn, you may play that card.", "1", "2"),
            Card("Spirit Water Revival", "{1}{U}{U}", "Sorcery",
                "As an additional cost to cast this spell, you may waterbend {6}. (While paying a waterbend cost, you can tap your artifacts and creatures to " +
                "help. Each one pays for {1}.)\nDraw two cards. If this spell's additional cost was paid, instead shuffle your graveyard into your library, draw " +
                "seven cards, and you have no maximum hand size for the rest of the game.\nExile Spirit Water Revival."),
            Card("Spit Flame", "{2}{R}", "Instant",
                "Spit Flame deals 4 damage to target creature.\nWhenever a Dragon you control enters, you may pay {R}. If you do, return this card from your " +
                "graveyard to your hand."),
            Card("Splash Portal", "{U}", "Sorcery",
                "Exile target creature you control, then return it to the battlefield under its owner's control. If that creature is a Bird, Frog, Otter, or Rat, " +
                "draw a card."),
            Card("Splinter's Technique", "{3}{B}", "Sorcery",
                "Sneak {1}{B} (You may cast this spell for {1}{B} if you also return an unblocked attacker you control to hand during the declare blockers " +
                "step.)\nSearch your library for a card, put that card into your hand, then shuffle."),
            Card("Splinter, Hamato Yoshi", "{1}{B}", "Legendary Creature — Mutant Ninja Rat",
                "Sneak {B} (You may cast this spell for {B} if you also return an unblocked attacker you control to hand during the declare blockers step. He " +
                "enters tapped and attacking.)\nMenace (This creature can't be blocked except by two or more creatures.)\nOther Ninjas you control get +1/+1.", "1", "3"),
            Card("Splinter, the Mentor", "{1}{B}", "Legendary Creature — Mutant Ninja Rat",
                "Menace\nWhenever Splinter or another nontoken creature you control leaves the battlefield, create a Mutagen token.\nPartner—Character select (You " +
                "can have two commanders if both have this ability.)", "2", "2"),
            Card("Sporocyst", "{X}{X}{G}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nDefender\nSpore Chimney — When this " +
                "creature enters, search your library for up to X basic land cards, put them onto the battlefield tapped, then shuffle.", "0", "0"),
            Card("Spreading Seas", "{1}{U}", "Enchantment — Aura",
                "Enchant land\nWhen this Aura enters, draw a card.\nEnchanted land is an Island."),
            Card("Springheart Nantuko", "{1}{G}", "Enchantment Creature — Insect Monk",
                "Bestow {1}{G}\nEnchanted creature gets +1/+1.\nLandfall — Whenever a land you control enters, you may pay {1}{G} if this permanent is attached to " +
                "a creature you control. If you do, create a token that's a copy of that creature. If you didn't create a token this way, create a 1/1 green " +
                "Insect creature token.", "1", "1"),
            Card("Springleaf Drum", "{1}", "Artifact",
                "{T}, Tap an untapped creature you control: Add one mana of any color."),
            Card("Squee, Dubious Monarch", "{2}{R}", "Legendary Creature — Goblin Noble",
                "Haste\nWhenever Squee attacks, create a 1/1 red Goblin creature token that's tapped and attacking.\nYou may cast this card from your " +
                "graveyard by paying {3}{R} and exiling four other cards from your graveyard rather than paying its mana cost.", "2", "2"),
            Card("Squee, the Immortal", "{1}{R}{R}", "Legendary Creature — Goblin",
                "You may cast this card from your graveyard or from exile.", "2", "1"),
            Card("Stab Wound", "{2}{B}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets -2/-2.\nAt the beginning of the upkeep of enchanted creature's controller, that player loses 2 life."),
            Card("Staff of Eden, Vault's Key", "{6}", "Legendary Artifact",
                "When Staff of Eden enters, put target legendary permanent card not named Staff of Eden, Vault's Key from a graveyard onto the battlefield under " +
                "your control.\n{T}: Draw a card for each permanent you control but don't own."),
            Card("Stalking Stones", "", "Land",
                "{T}: Add {C}.\n{6}: This land becomes a 3/3 Elemental artifact creature that's still a land. (This effect lasts indefinitely.)"),
            Card("Star Athlete", "{1}{R}{R}", "Creature — Human Warrior",
                "Menace\nWhenever this creature attacks, choose up to one target nonland permanent. Its controller may sacrifice it. If they don't, this creature " +
                "deals 5 damage to that player.\nBlitz {3}{R} (If you cast this spell for its blitz cost, it gains haste and \"When this creature dies, draw a " +
                "card.\" Sacrifice it at the beginning of the next end step.)", "3", "2"),
            Card("Star Compass", "{2}", "Artifact",
                "This artifact enters tapped.\n{T}: Add one mana of any color that a basic land you control could produce."),
            Card("Star of Extinction", "{5}{R}{R}", "Sorcery",
                "Destroy target land. Star of Extinction deals 20 damage to each creature and each planeswalker."),
            Card("Starfall Invocation", "{3}{W}{W}", "Sorcery",
                "Gift a card (You may promise an opponent a gift as you cast this spell. If you do, they draw a card before its other effects.)\nDestroy all " +
                "creatures. If the gift was promised, return a creature card put into your graveyard this way to the battlefield under your control."),
            Card("Starfield of Nyx", "{4}{W}", "Enchantment",
                "At the beginning of your upkeep, you may return target enchantment card from your graveyard to the battlefield.\nAs long as you control " +
                "five or more enchantments, each other non-Aura enchantment you control is a creature in addition to its other types and has base power and " +
                "base toughness each equal to its mana value."),
            Card("Starting Town", "", "Land — Town",
                "This land enters tapped unless it's your first, second, or third turn of the game.\n{T}: Add {C}.\n{T}, Pay 1 life: Add one mana of any color."),
            Card("Starwinder", "{5}{U}{U}", "Creature — Leviathan",
                "Whenever a creature you control deals combat damage to a player, you may draw that many cards.\nWarp {2}{U}{U} (You may cast this card from " +
                "your hand for its warp cost. Exile this creature at the beginning of the next end step, then you may cast it from exile on a later turn.)", "7", "7"),
            Card("Stasis", "{1}{U}", "Enchantment",
                "Players skip their untap steps.\nAt the beginning of your upkeep, sacrifice this enchantment unless you pay {U}."),
            Card("Steal Enchantment", "{U}{U}", "Enchantment — Aura",
                "Enchant enchantment\nYou control enchanted enchantment."),
            Card("Steal the Show", "{2}{R}", "Sorcery",
                "Choose one or both —\n• Target player discards any number of cards, then draws that many cards.\n• Steal the Show deals damage equal to the " +
                "number of instant and sorcery cards in your graveyard to target creature or planeswalker."),
            Card("Steel Hellkite", "{6}", "Artifact Creature — Dragon",
                "Flying\n{2}: This creature gets +1/+0 until end of turn.\n{X}: Destroy each nonland permanent with mana value X whose controller was dealt combat " +
                "damage by this creature this turn. Activate only once each turn.", "5", "5"),
            Card("Steel Seraph", "{6}", "Artifact Creature — Angel",
                "Prototype {1}{W}{W} — 3/3 (You may cast this spell with different mana cost, color, and size. It keeps its abilities and types.)\nFlying\nAt the " +
                "beginning of combat on your turn, target creature you control gains your choice of flying, vigilance, or lifelink until end of turn.", "5", "4"),
            Card("Stensia Masquerade", "{2}{R}", "Enchantment",
                "Attacking creatures you control have first strike.\nWhenever a Vampire you control deals combat damage to a player, put a +1/+1 counter on " +
                "it.\nMadness {2}{R} (If you discard this card, discard it into exile. When you do, cast it for its madness cost or put it into your graveyard.)"),
            Card("Steward of the Harvest", "{3}{G}", "Creature — Human Druid",
                "When this creature enters, exile up to three target land cards from your graveyard.\nCreatures you control have all activated abilities of all " +
                "land cards exiled with this creature.", "3", "3"),
            Card("Stick Together", "{3}{W}{W}", "Sorcery",
                "Each player chooses a party from among creatures they control, then sacrifices the rest. (To choose a party, choose up to one each of " +
                "Cleric, Rogue, Warrior, and Wizard.)"),
            Card("Sting, Bilbo's Sword", "{2}", "Legendary Artifact — Equipment",
                "Flash\nWhen Sting enters, put a hone counter on Sting for each creature target opponent controls. Attach Sting to up to one target creature you " +
                "control. (Each hone counter on an Equipment grants +1/+0 to equipped creature.)\nEquip {3}"),
            Card("Sting, the Glinting Dagger", "{2}", "Legendary Artifact — Equipment",
                "Equipped creature gets +1/+1 and has haste.\nAt the beginning of each combat, untap equipped creature.\nEquipped creature has first strike as " +
                "long as it's blocking or blocked by a Goblin or Orc.\nEquip {2}"),
            Card("Stinging Study", "{4}{B}", "Instant",
                "You draw X cards and you lose X life, where X is the mana value of a commander you own on the battlefield or in the command zone."),
            Card("Stinkweed Imp", "{2}{B}", "Creature — Imp",
                "Flying\nWhenever this creature deals combat damage to a creature, destroy that creature.\nDredge 5 (If you would draw a card, you may mill five " +
                "cards instead. If you do, return this card from your graveyard to your hand.)", "1", "2"),
            Card("Stitch in Time", "{1}{U}{R}", "Sorcery",
                "Flip a coin. If you win the flip, take an extra turn after this one."),
            Card("Stolen Goods", "{3}{U}", "Sorcery",
                "Target opponent exiles cards from the top of their library until they exile a nonland card. Until end of turn, you may cast that card without " +
                "paying its mana cost."),
            Card("Stolen Identity", "{4}{U}{U}", "Sorcery",
                "Create a token that's a copy of target artifact or creature.\nCipher (Then you may exile this spell card encoded on a creature you control. " +
                "Whenever that creature deals combat damage to a player, its controller may cast a copy of the encoded card without paying its mana cost.)"),
            Card("Stolen by the Fae", "{X}{U}{U}", "Sorcery",
                "Return target creature with mana value X to its owner's hand. You create X 1/1 blue Faerie creature tokens with flying."),
            Card("Stonehewer Giant", "{3}{W}{W}", "Creature — Giant Warrior",
                "Vigilance\n{1}{W}, {T}: Search your library for an Equipment card, put it onto the battlefield, attach it to a creature you control, then shuffle.", "4", "4"),
            Card("Stonehorn Dignitary", "{3}{W}", "Creature — Rhino Soldier",
                "When this creature enters, target opponent skips their next combat phase.", "1", "4"),
            Card("Storm Fleet Negotiator", "{2}{U}", "Creature — Siren Pirate",
                "Flying\nParley — Whenever this creature attacks, each player reveals the top card of their library. For each nonland card revealed this way, you " +
                "create a Map token. Then each player draws a card. (A Map token is an artifact with \"{1}, {T}, Sacrifice this token: Target creature you control " +
                "explores. Activate only as a sorcery.\")", "2", "2"),
            Card("Storm King's Thunder", "{X}{R}{R}{R}", "Instant",
                "When you next cast an instant or sorcery spell this turn, copy that spell X times. You may choose new targets for the copies."),
            Card("Storm of Souls", "{4}{W}{W}", "Sorcery",
                "Return all creature cards from your graveyard to the battlefield. Each of them is a 1/1 Spirit with flying in addition to its other types. Exile " +
                "Storm of Souls."),
            Card("Storm's Wrath", "{2}{R}{R}", "Sorcery",
                "Storm's Wrath deals 4 damage to each creature and each planeswalker."),
            Card("Storm-Kiln Artist", "{3}{R}", "Creature — Dwarf Shaman",
                "This creature gets +1/+0 for each artifact you control.\nMagecraft — Whenever you cast or copy an instant or sorcery spell, create a Treasure " +
                "token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")", "2", "2"),
            Card("Stormbreath Dragon", "{3}{R}{R}", "Creature — Dragon",
                "Flying, haste, protection from white\n{5}{R}{R}: Monstrosity 3. (If this creature isn't monstrous, put three +1/+1 counters on it and it becomes " +
                "monstrous.)\nWhen this creature becomes monstrous, it deals damage to each opponent equal to the number of cards in that player's hand.", "4", "4"),
            Card("Stormchaser Drake", "{1}{U}", "Creature — Drake",
                "Flying\nWhenever this creature becomes the target of a spell you control, draw a card.", "2", "1"),
            Card("Stormtide Leviathan", "{5}{U}{U}{U}", "Creature — Leviathan",
                "Islandwalk (This creature can't be blocked as long as defending player controls an Island.)\nAll lands are Islands in addition to their other " +
                "types.\nCreatures without flying or islandwalk can't attack.", "8", "8"),
            Card("Stranglehold", "{3}{R}", "Enchantment",
                "Your opponents can't search libraries.\nIf an opponent would begin an extra turn, that player skips that turn instead."),
            Card("Strata Scythe", "{3}", "Artifact — Equipment",
                "Imprint — When this Equipment enters, search your library for a land card, exile it, then shuffle.\nEquipped creature gets +1/+1 for each land on " +
                "the battlefield with the same name as the exiled card.\nEquip {3}"),
            Card("Stratus Dancer", "{1}{U}", "Creature — Djinn Monk",
                "Flying\nMegamorph {1}{U} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its megamorph cost and put a " +
                "+1/+1 counter on it.)\nWhen this creature is turned face up, counter target instant or sorcery spell.", "2", "1"),
            Card("Strefan, Maurer Progenitor", "{2}{B}{R}", "Legendary Creature — Vampire Noble",
                "Flying\nAt the beginning of your end step, create a Blood token for each player who lost life this turn.\nWhenever Strefan attacks, you may " +
                "sacrifice two Blood tokens. If you do, you may put a Vampire card from your hand onto the battlefield tapped and attacking. It gains " +
                "indestructible until end of turn.", "3", "2"),
            Card("Strionic Resonator", "{2}", "Artifact",
                "{2}, {T}: Copy target triggered ability you control. You may choose new targets for the copy. (A triggered ability uses the words \"when,\" " +
                "\"whenever,\" or \"at.\")"),
            Card("Stromkirk Occultist", "{2}{R}", "Creature — Vampire Horror",
                "Trample\nWhenever this creature deals combat damage to a player, exile the top card of your library. Until end of turn, you may play that " +
                "card.\nMadness {1}{R} (If you discard this card, discard it into exile. When you do, cast it for its madness cost or put it into your graveyard.)", "3", "2"),
            Card("Strong Back", "{2}{G}", "Enchantment — Aura",
                "Enchant creature\nEquip abilities you activate that target enchanted creature cost {3} less to activate.\nAura spells you cast that target " +
                "enchanted creature cost {3} less to cast.\nEnchanted creature gets +2/+2 for each Aura and Equipment attached to it."),
            Card("Stuffy Doll", "{5}", "Artifact Creature — Construct",
                "Indestructible\nAs this creature enters, choose a player.\nWhenever this creature is dealt damage, it deals that much damage to the chosen " +
                "player.\n{T}: This creature deals 1 damage to itself.", "0", "1"),
            Card("Su-Chi Cave Guard", "{8}", "Artifact Creature — Construct",
                "Vigilance\nWard {4} (Whenever this creature becomes the target of a spell or ability an opponent controls, counter it unless that player pays " +
                "{4}.)\nWhen this creature dies, add eight {C}. Until end of turn, you don't lose this mana as steps and phases end.", "8", "8"),
            Card("Subira, Tulzidi Caravanner", "{2}{R}", "Legendary Creature — Human Shaman",
                "Haste\n{1}: Another target creature with power 2 or less can't be blocked this turn.\n{1}{R}, {T}, Discard your hand: Until end of turn, whenever " +
                "a creature you control with power 2 or less deals combat damage to a player, draw a card.", "2", "3"),
            Card("Subjugate the Hobbits", "{5}{U}{U}", "Sorcery",
                "Gain control of each noncommander creature with mana value 3 or less."),
            Card("Subtlety", "{2}{U}{U}", "Creature — Elemental Incarnation",
                "Flash\nFlying\nWhen this creature enters, choose up to one target creature spell or planeswalker spell. Its owner puts it on their choice of the " +
                "top or bottom of their library.\nEvoke—Exile a blue card from your hand.", "3", "3"),
            Card("Sudden Spoiling", "{1}{B}{B}", "Instant",
                "Split second (As long as this spell is on the stack, players can't cast spells or activate abilities that aren't mana abilities.)\nUntil end of " +
                "turn, creatures target player controls lose all abilities and have base power and toughness 0/2."),
            Card("Summary Dismissal", "{2}{U}{U}", "Instant",
                "Exile all other spells and counter all abilities."),
            Card("Summon: Fenrir", "{2}{G}", "Enchantment Creature — Saga Wolf",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Crescent Fang — Search your library for a basic " +
                "land card, put it onto the battlefield tapped, then shuffle.\nII — Heavenward Howl — When you next cast a creature spell this turn, that creature " +
                "enters with an additional +1/+1 counter on it.\nIII — Ecliptic Growl — Draw a card if you control the creature with the greatest power or tied " +
                "for the greatest power.", "3", "2"),
            Card("Summon: G.F. Cerberus", "{2}{R}{R}", "Enchantment Creature — Saga Dog",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Surveil 1. (Look at the top card of your library. " +
                "You may put it into your graveyard.)\nII — Double — When you next cast an instant or sorcery spell this turn, copy it. You may choose new targets " +
                "for the copy.\nIII — Triple — When you next cast an instant or sorcery spell this turn, copy it twice. You may choose new targets for the copies.", "3", "3"),
            Card("Summon: Good King Mog XII", "{4}{W}", "Enchantment Creature — Saga Moogle",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after IV.)\nI — Create two 1/2 white Moogle creature tokens with " +
                "lifelink.\nII, III — Whenever you cast a noncreature spell this turn, create a token that's a copy of a non-Saga token you control.\nIV — Put two " +
                "+1/+1 counters on each other Moogle you control.\nFlying, lifelink", "4", "4"),
            Card("Summon: Kujata", "{5}{R}", "Enchantment Creature — Saga Ox",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Lightning — This creature deals 3 damage to " +
                "each of up to two target creatures.\nII — Ice — Up to three target creatures can't block this turn.\nIII — Fire — Discard a card, then " +
                "draw two cards. When you discard a card this way, this creature deals damage equal to that card's mana value to each opponent.\nTrample, " +
                "haste", "7", "5"),
            Card("Summon: Leviathan", "{4}{U}{U}", "Enchantment Creature — Saga Leviathan",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Return each creature that isn't a Kraken, " +
                "Leviathan, Merfolk, Octopus, or Serpent to its owner's hand.\nII, III — Until end of turn, whenever a Kraken, Leviathan, Merfolk, Octopus, or " +
                "Serpent attacks, draw a card.\nWard {2}", "6", "6"),
            Card("Summon: Primal Odin", "{4}{B}{B}", "Enchantment Creature — Saga Knight",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Gungnir — Destroy target creature an opponent " +
                "controls.\nII — Zantetsuken — This creature gains \"Whenever this creature deals combat damage to a player, that player loses the game.\"\nIII — " +
                "Hall of Sorrow — Draw two cards. Each player loses 2 life.", "5", "3"),
            Card("Summon: Titan", "{3}{G}{G}", "Enchantment Creature — Saga Giant",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Mill five cards.\nII — Return all land cards from " +
                "your graveyard to the battlefield tapped.\nIII — Until end of turn, another target creature you control gains trample and gets +X/+X, where X is " +
                "the number of lands you control.\nReach, trample", "7", "7"),
            Card("Summon: Yojimbo", "{3}{W}", "Enchantment Creature — Saga Samurai",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after IV.)\nI — Exile target artifact, enchantment, or tapped " +
                "creature an opponent controls.\nII, III — Until your next turn, creatures can't attack you unless their controller pays {2} for each of those " +
                "creatures.\nIV — Create X Treasure tokens, where X is the number of opponents who control a creature with power 4 or greater.\nVigilance", "5", "5"),
            Card("Sun Droplet", "{2}", "Artifact",
                "Whenever you're dealt damage, put that many charge counters on this artifact.\nAt the beginning of each upkeep, you may remove a charge counter " +
                "from this artifact. If you do, you gain 1 life."),
            Card("Sun Warriors", "{2}{R}{W}", "Creature — Human Warrior Ally",
                "Firebending X, where X is the number of creatures you control. (Whenever this creature attacks, add X {R}. This mana lasts until end of " +
                "combat.)\n{5}: Create a 1/1 white Ally creature token.", "3", "5"),
            Card("Sunbird's Invocation", "{5}{R}", "Enchantment",
                "Whenever you cast a spell from your hand, reveal the top X cards of your library, where X is that spell's mana value. You may cast a spell with " +
                "mana value X or less from among cards revealed this way without paying its mana cost. Put the rest on the bottom of your library in a random " +
                "order."),
            Card("Sundial of the Infinite", "{2}", "Artifact",
                "{1}, {T}: End the turn. Activate only during your turn. (Exile all spells and abilities from the stack. Discard down to your maximum hand " +
                "size. Damage wears off, and \"this turn\" and \"until end of turn\" effects end.)"),
            Card("Sunfall", "{3}{W}{W}", "Sorcery",
                "Exile all creatures. Incubate X, where X is the number of creatures exiled this way. (Create an Incubator token with X +1/+1 counters on it and " +
                "\"{2}: Transform this token.\" It transforms into a 0/0 Phyrexian artifact creature.)"),
            Card("Sunfrill Imitator", "{2}{G}", "Creature — Dinosaur",
                "Whenever this creature attacks, you may have it become a copy of another target Dinosaur you control, except its name is Sunfrill Imitator and it " +
                "has this ability.", "3", "3"),
            Card("Sunken Citadel", "", "Land — Cave",
                "This land enters tapped. As it enters, choose a color.\n{T}: Add one mana of the chosen color.\n{T}: Add two mana of the chosen color. Spend this " +
                "mana only to activate abilities of land sources."),
            Card("Super Combo", "{1}{G}", "Sorcery",
                "Replicate {2} (When you cast this spell, copy it for each time you paid its replicate cost. You may choose new targets for the copies.)\nTarget " +
                "creature you control deals damage equal to its power to target creature an opponent controls."),
            Card("Super Intelligence", "{U}", "Enchantment — Aura",
                "Enchant creature\nAt the beginning of the upkeep of enchanted creature's controller, that player draws a card."),
            Card("Super-Soldier Serum", "{1}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +2/+2, has first strike and vigilance, and is a legendary Soldier in addition to its other " +
                "types.\nWhenever enchanted creature attacks or blocks, attach any number of target Equipment you control to it."),
            Card("Suplex", "{1}{R}", "Sorcery",
                "Choose one —\n• Suplex deals 3 damage to target creature. If that creature would die this turn, exile it instead.\n• Exile target artifact."),
            Card("Surge of Brilliance", "{1}{U}", "Instant",
                "Paradox — Draw a card for each spell you've cast this turn from anywhere other than your hand.\nForetell {1}{U} (During your turn, you may pay " +
                "{2} and exile this card from your hand face down. Cast it on a later turn for its foretell cost.)"),
            Card("Surge of Salvation", "{W}", "Instant",
                "You and permanents you control gain hexproof until end of turn. Prevent all damage that black and/or red sources would deal to creatures you " +
                "control this turn."),
            Card("Surveyor's Scope", "{2}", "Artifact",
                "{T}, Exile this artifact: Search your library for up to X basic land cards, where X is the number of players who control at least two " +
                "more lands than you. Put those cards onto the battlefield, then shuffle."),
            Card("Suspend", "{U}", "Instant",
                "Exile target creature and put two time counters on it. If it doesn't have suspend, it gains suspend. (At the beginning of its owner's upkeep, " +
                "they remove a time counter. When the last is removed, they may play it without paying its mana cost. If it's a creature, it has haste.)"),
            Card("Svella, Ice Shaper", "{1}{R}{G}", "Legendary Snow Creature — Troll Warrior",
                "{3}, {T}: Create a colorless snow artifact token named Icy Manalith with \"{T}: Add one mana of any color.\"\n{6}{R}{G}, {T}: Look at the top " +
                "four cards of your library. You may cast a spell from among them without paying its mana cost. Put the rest on the bottom of your library in a " +
                "random order.", "2", "4"),
            Card("Swallowed by Leviathan", "{2}{U}", "Instant",
                "Choose target spell. Surveil 2, then counter the chosen spell unless its controller pays {1} for each card in your graveyard. (To surveil " +
                "2, look at the top two cards of your library, then put any number of them into your graveyard and the rest on top of your library in any " +
                "order.)"),
            Card("Swarming Goblins", "{4}{R}", "Creature — Goblin",
                "When this creature enters, roll a d20.\n1—9 | Create a 1/1 red Goblin creature token.\n10—19 | Create two of those tokens.\n20 | Create three of " +
                "those tokens.", "4", "3"),
            Card("Swarmyard", "", "Land",
                "{T}: Add {C}.\n{T}: Regenerate target Insect, Rat, Spider, or Squirrel. (The next time it would be destroyed this turn, instead tap it, remove it " +
                "from combat, and heal all damage on it.)"),
            Card("Swift Reconfiguration", "{W}", "Enchantment — Aura",
                "Flash\nEnchant creature or Vehicle\nEnchanted permanent is a Vehicle artifact with crew 5 and it loses all other card types. (It's not a creature " +
                "unless it's crewed.)"),
            Card("Sword Coast Sailor", "{1}{U}", "Legendary Enchantment — Background",
                "Commander creatures you own have \"Whenever this creature attacks a player, if no opponent has more life than that player, this creature can't be " +
                "blocked this turn.\""),
            Card("Sword of Feast and Famine", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+2 and has protection from black and from green.\nWhenever equipped creature deals combat damage to a player, that " +
                "player discards a card and you untap all lands you control.\nEquip {2}"),
            Card("Sword of Fire and Ice", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+2 and has protection from red and from blue.\nWhenever equipped creature deals combat damage to a player, this " +
                "Equipment deals 2 damage to any target and you draw a card.\nEquip {2}"),
            Card("Sword of Hearth and Home", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+2 and has protection from green and from white.\nWhenever equipped creature deals combat damage to a player, exile up " +
                "to one target creature you own, then search your library for a basic land card. Put both cards onto the battlefield under your control, then " +
                "shuffle.\nEquip {2}"),
            Card("Sword of Kaldra", "{4}", "Legendary Artifact — Equipment",
                "Equipped creature gets +5/+5.\nWhenever equipped creature deals damage to a creature, exile that creature. (Exile it only if it's still " +
                "on the battlefield.)\nEquip {4} ({4}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Sword of Sinew and Steel", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+2 and has protection from black and from red.\nWhenever equipped creature deals combat damage to a player, destroy up " +
                "to one target planeswalker and up to one target artifact.\nEquip {2}"),
            Card("Sword of Wealth and Power", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+2 and has protection from instants and from sorceries.\nWhenever equipped creature deals combat damage to a player, " +
                "create a Treasure token. When you next cast an instant or sorcery spell this turn, copy that spell. You may choose new targets for the " +
                "copy.\nEquip {2}"),
            Card("Sword of the Meek", "{2}", "Artifact — Equipment",
                "Equipped creature gets +1/+2.\nEquip {2}\nWhenever a 1/1 creature you control enters, you may return this card from your graveyard to the " +
                "battlefield, then attach it to that creature."),
            Card("Sylvan Advocate", "{1}{G}", "Creature — Elf Druid Ally",
                "Vigilance\nAs long as you control six or more lands, this creature and land creatures you control get +2/+2.", "2", "3"),
            Card("Sylvan Awakening", "{2}{G}", "Sorcery",
                "Until your next turn, all lands you control become 2/2 Elemental creatures with reach, indestructible, and haste. They're still lands."),
            Card("Sylvan Library", "{1}{G}", "Enchantment",
                "At the beginning of your draw step, you may draw two additional cards. If you do, choose two cards in your hand drawn this turn. For each of those " +
                "cards, pay 4 life or put the card on top of your library."),
            Card("Symmetry Matrix", "{4}", "Artifact",
                "Whenever a creature you control with power equal to its toughness enters, you may pay {1}. If you do, draw a card."),
            Card("Syncopate", "{X}{U}", "Instant",
                "Counter target spell unless its controller pays {X}. If that spell is countered this way, exile it instead of putting it into its owner's " +
                "graveyard."),
            Card("Synth Eradicator", "{2}{R}", "Artifact Creature — Synth Soldier",
                "Haste\nWhenever this creature attacks, exile the top card of your library. You may get {E}{E} (two energy counters). If you don't, you may play " +
                "that card this turn.\n{T}, Pay {E}{E}{E}: This creature deals 3 damage to any target.", "3", "3"),
            Card("Synthetic Destiny", "{4}{U}{U}", "Instant",
                "Exile all creatures you control. At the beginning of the next end step, reveal cards from the top of your library until you reveal that many " +
                "creature cards, put all creature cards revealed this way onto the battlefield, then shuffle the rest of the revealed cards into your library."),
            Card("Syphon Flesh", "{4}{B}", "Sorcery",
                "Each other player sacrifices a creature of their choice. You create a 2/2 black Zombie creature token for each creature sacrificed this way."),
            Card("Syphon Mind", "{3}{B}", "Sorcery",
                "Each other player discards a card. You draw a card for each card discarded this way."),
            Card("Syr Konrad, the Grim", "{3}{B}{B}", "Legendary Creature — Human Knight",
                "Whenever another creature dies, or a creature card is put into a graveyard from anywhere other than the battlefield, or a creature card leaves " +
                "your graveyard, Syr Konrad deals 1 damage to each opponent.\n{1}{B}: Each player mills a card. (They each put the top card of their library into " +
                "their graveyard.)", "5", "4"),
            Card("Szarekh, the Silent King", "{1}{B}{B}{B}", "Legendary Artifact Creature — Necron",
                "Flying\nMy Will Be Done — Whenever Szarekh attacks, mill three cards. You may put an artifact creature card or Vehicle card from among the cards " +
                "milled this way into your hand.", "3", "4"),
            Card("Szarel, Genesis Shepherd", "{2}{B}{R}{G}", "Legendary Creature — Insect Druid",
                "Flying\nYou may play lands from your graveyard.\nWhenever you sacrifice another nontoken permanent during your turn, put a number of +1/+1 " +
                "counters equal to Szarel's power on up to one other target creature.", "2", "5"),
            Card("Szat's Will", "{4}{B}", "Instant",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Each opponent sacrifices a creature they control " +
                "with the greatest power.\n• Exile all opponents' graveyards, then create X 0/1 black Thrull creature tokens, where X is the greatest power among " +
                "creature cards exiled this way."),
            Card("T-45 Power Armor", "{2}", "Artifact — Equipment",
                "When this Equipment enters, you get {E}{E} (two energy counters).\nEquipped creature gets +3/+3 and doesn't untap during its controller's untap " +
                "step.\nAt the beginning of your upkeep, you may pay {E}. If you do, untap equipped creature, then put your choice of a menace, trample, or " +
                "lifelink counter on it.\nEquip {3}"),
            Card("Taborax, Hope's Demise", "{2}{B}", "Legendary Creature — Demon Cleric",
                "Flying\nTaborax has lifelink as long as it has five or more +1/+1 counters on it.\nWhenever another nontoken creature you control dies, " +
                "put a +1/+1 counter on Taborax. If that creature was a Cleric, you may draw a card. If you do, you lose 1 life.", "2", "2"),
            Card("Taigam, Master Opportunist", "{1}{U}", "Legendary Creature — Human Monk",
                "Flurry — Whenever you cast your second spell each turn, copy it, then exile the spell you cast with four time counters on it. If it doesn't " +
                "have suspend, it gains suspend. (At the beginning of its owner's upkeep, they remove a time counter. When the last is removed, they may play " +
                "it without paying its mana cost. If it's a creature, it has haste.)", "2", "2"),
            Card("Tail Swipe", "{G}", "Instant",
                "Choose target creature you control and target creature you don't control. If you cast this spell during your main phase, the creature you control " +
                "gets +1/+1 until end of turn. Then those creatures fight each other. (Each deals damage equal to its power to the other.)"),
            Card("Tainted Indulgence", "{U}{B}", "Instant",
                "Draw two cards. Then discard a card unless there are five or more mana values among cards in your graveyard."),
            Card("Tainted Pact", "{1}{B}", "Instant",
                "Exile the top card of your library. You may put that card into your hand unless it has the same name as another card exiled this way. Repeat this " +
                "process until you put a card into your hand or you exile two cards with the same name, whichever comes first."),
            Card("Tainted Remedy", "{2}{B}", "Enchantment",
                "If an opponent would gain life, that player loses that much life instead."),
            Card("Tainted Sigil", "{1}{W}{B}", "Artifact",
                "{T}, Sacrifice this artifact: You gain life equal to the total life lost by all players this turn. (Damage causes loss of life.)"),
            Card("Take the Bait", "{2}{R}{W}", "Instant",
                "Cast this spell only during combat on an opponent's turn.\nPrevent all combat damage that would be dealt to you and planeswalkers you control " +
                "this turn. Untap all attacking creatures and goad them. After this phase, there is an additional combat phase."),
            Card("Takenuma, Abandoned Mire", "", "Legendary Land",
                "{T}: Add {B}.\nChannel — {3}{B}, Discard this card: Mill three cards, then return a creature or planeswalker card from your graveyard to your " +
                "hand. This ability costs {1} less to activate for each legendary creature you control."),
            Card("Tale's End", "{1}{U}", "Instant",
                "Counter target activated ability, triggered ability, or legendary spell."),
            Card("Talion's Messenger", "{2}{U}", "Creature — Faerie Noble",
                "Flying\nWhenever you attack with one or more Faeries, draw a card, then discard a card. When you discard a card this way, put a +1/+1 " +
                "counter on target Faerie you control.", "1", "3"),
            Card("Talion, the Kindly Lord", "{2}{U}{B}", "Legendary Creature — Faerie Noble",
                "Flying\nAs Talion enters, choose a number between 1 and 10.\nWhenever an opponent casts a spell with mana value, power, or toughness equal to the " +
                "chosen number, that player loses 2 life and you draw a card.", "3", "4"),
            Card("Talon Gates of Madara", "", "Land — Gate",
                "When this land enters, up to one target creature phases out.\n{T}: Add {C}.\n{1}, {T}: Add one mana of any color.\n{4}: Put this card from your " +
                "hand onto the battlefield."),
            Card("Tam, the Possibility", "{1}{G}{U}", "Legendary Creature — Gorgon Wizard",
                "Planeswalker spells you cast cost {1} less to cast.\n{W}{U}{B}{R}{G}, {T}: Proliferate X times, where X is the number of planeswalker " +
                "types among planeswalkers you control. (To proliferate, choose any number of permanents and/or players, then give each another counter of " +
                "each kind already there.)", "2", "4"),
            Card("Tamiyo, Field Researcher", "{1}{G}{W}{U}", "Legendary Planeswalker — Tamiyo",
                "+1: Choose up to two target creatures. Until your next turn, whenever either of those creatures deals combat damage, you draw a card.\n−2: Tap up " +
                "to two target nonland permanents. They don't untap during their controller's next untap step.\n−7: Draw three cards. You get an emblem with \"You " +
                "may cast spells from your hand without paying their mana costs.\"", loyalty: 4),
            Card("Tandem Lookout", "{2}{U}", "Creature — Human Scout",
                "Soulbond (You may pair this creature with another unpaired creature when either enters. They remain paired for as long as you control both of " +
                "them.)\nAs long as Tandem Lookout is paired with another creature, each of those creatures has \"Whenever this creature deals damage to an " +
                "opponent, draw a card.\"", "2", "1"),
            Card("Tangle", "{1}{G}", "Instant",
                "Prevent all combat damage that would be dealt this turn.\nEach attacking creature doesn't untap during its controller's next untap step."),
            Card("Tangletrove Kelp", "{5}{U}{U}", "Artifact Creature — Clue Plant",
                "Ward {2}\nAt the beginning of each combat, other Clues you control become 6/6 Plant creatures in addition to their other types until end of " +
                "turn.\n{2}, Sacrifice this creature: Draw a card.", "6", "6"),
            Card("Tanuki Transplanter", "{3}{G}", "Artifact Creature — Equipment Dog",
                "Whenever this creature or equipped creature attacks, add an amount of {G} equal to its power. Until end of turn, you don't lose this mana as " +
                "steps and phases end.\nReconfigure {3} ({3}: Attach to target creature you control; or unattach from a creature. Reconfigure only as a sorcery. " +
                "While attached, this isn't a creature.)", "2", "4"),
            Card("Tarmogoyf Nest", "{2}{G}", "Kindred Enchantment — Lhurgoyf Aura",
                "Enchant land\nEnchanted land has \"{1}{G}, {T}: Create a Tarmogoyf token.\" (It's a {1}{G} Lhurgoyf creature with \"Tarmogoyf's power is " +
                "equal to the number of card types among cards in all graveyards and its toughness is equal to that number plus 1.\")"),
            Card("Tasha's Hideous Laughter", "{1}{U}{U}", "Sorcery",
                "Each opponent exiles cards from the top of their library until that player has exiled cards with total mana value 20 or greater."),
            Card("Tasigur, the Golden Fang", "{5}{B}", "Legendary Creature — Human Shaman",
                "Delve (Each card you exile from your graveyard while casting this spell pays for {1}.)\n{2}{G/U}{G/U}: Mill two cards, then return a " +
                "nonland card of an opponent's choice from your graveyard to your hand.", "4", "5"),
            Card("Tataru Taru", "{1}{W}", "Legendary Creature — Dwarf Advisor",
                "When Tataru Taru enters, you draw a card and target opponent may draw a card.\nScions' Secretary — Whenever an opponent draws a card, if it isn't " +
                "that player's turn, create a tapped Treasure token. This ability triggers only once each turn.", "0", "3"),
            Card("Tatyova, Steward of Tides", "{G}{G}{U}", "Legendary Creature — Merfolk Druid",
                "Land creatures you control have flying.\nWhenever a land you control enters, if you control seven or more lands, up to one target land you " +
                "control becomes a 3/3 Elemental creature with haste. It's still a land.", "3", "3"),
            Card("Taunting Elf", "{G}", "Creature — Elf",
                "All creatures able to block this creature do so.", "0", "1"),
            Card("Tavern Scoundrel", "{1}{R}", "Creature — Human Rogue",
                "Whenever you win a coin flip, create two Treasure tokens. (They're artifacts with \"{T}, Sacrifice this token: Add one mana of any " +
                "color.\")\n{1}, {T}, Sacrifice another permanent: Flip a coin.", "1", "3"),
            Card("Tax Collector", "{1}{W}", "Creature — Human Advisor",
                "When this creature enters, choose one —\n• Tax — Until your next turn, spells your opponents cast cost {1} more to cast.\n• Arrest — Detain " +
                "target creature an opponent controls. (Until your next turn, that creature can't attack or block and its activated abilities can't be activated.)", "2", "2"),
            Card("Tear Asunder", "{1}{G}", "Instant",
                "Kicker {1}{B} (You may pay an additional {1}{B} as you cast this spell.)\nExile target artifact or enchantment. If this spell was kicked, exile " +
                "target nonland permanent instead."),
            Card("Technodrome", "{2}", "Artifact Creature — Construct",
                "Reach, trample\nThis creature can't attack or block unless its power is 6 or greater.\n{T}, Sacrifice another artifact: Draw a card. Put a +1/+1 " +
                "counter on this creature.", "3", "3"),
            Card("Tectonic Giant", "{2}{R}{R}", "Creature — Elemental Giant",
                "Whenever this creature attacks or becomes the target of a spell an opponent controls, choose one —\n• This creature deals 3 damage to each " +
                "opponent.\n• Exile the top two cards of your library. Choose one of them. Until the end of your next turn, you may play that card.", "3", "4"),
            Card("Tectonic Reformation", "{1}{R}", "Enchantment",
                "Each land card in your hand has cycling {R}.\nCycling {2} ({2}, Discard this card: Draw a card.)"),
            Card("Teething Wurmlet", "{G}", "Creature — Wurm",
                "This creature has deathtouch as long as you control three or more artifacts.\nWhenever an artifact you control enters, you gain 1 life. " +
                "If this is the first time this ability has resolved this turn, put a +1/+1 counter on this creature.", "1", "1"),
            Card("Teferi's Ageless Insight", "{2}{U}{U}", "Legendary Enchantment",
                "If you would draw a card except the first one you draw in each of your draw steps, draw two cards instead."),
            Card("Teferi's Protection", "{2}{W}", "Instant",
                "Until your next turn, your life total can't change and you gain protection from everything. All permanents you control phase out. (While they're " +
                "phased out, they're treated as though they don't exist. They phase in before you untap during your untap step.)\nExile Teferi's Protection."),
            Card("Teferi's Puzzle Box", "{4}", "Artifact",
                "At the beginning of each player's draw step, that player puts the cards in their hand on the bottom of their library in any order, then draws " +
                "that many cards."),
            Card("Teferi's Time Twist", "{1}{U}", "Instant",
                "Exile target permanent you control. Return that card to the battlefield under its owner's control at the beginning of the next end step. If it " +
                "enters as a creature, it enters with an additional +1/+1 counter on it."),
            Card("Teferi, Hero of Dominaria", "{3}{W}{U}", "Legendary Planeswalker — Teferi",
                "+1: Draw a card. At the beginning of the next end step, untap up to two lands.\n−3: Put target nonland permanent into its owner's library third " +
                "from the top.\n−8: You get an emblem with \"Whenever you draw a card, exile target permanent an opponent controls.\"", loyalty: 4),
            Card("Teferi, Mage of Zhalfir", "{2}{U}{U}{U}", "Legendary Creature — Human Wizard",
                "Flash\nCreature cards you own that aren't on the battlefield have flash.\nEach opponent can cast spells only any time they could cast a sorcery.", "3", "4"),
            Card("Teferi, Master of Time", "{2}{U}{U}", "Legendary Planeswalker — Teferi",
                "You may activate loyalty abilities of Teferi on any player's turn any time you could cast an instant.\n+1: Draw a card, then discard a card.\n−3: " +
                "Target creature you don't control phases out. (Treat it and anything attached to it as though they don't exist until its controller's next " +
                "turn.)\n−10: Take two extra turns after this one.", loyalty: 3),
            Card("Teferi, Temporal Archmage", "{4}{U}{U}", "Legendary Planeswalker — Teferi",
                "+1: Look at the top two cards of your library. Put one of them into your hand and the other on the bottom of your library.\n−1: Untap up to four " +
                "target permanents.\n−10: You get an emblem with \"You may activate loyalty abilities of planeswalkers you control on any player's turn any time " +
                "you could cast an instant.\"\nTeferi, Temporal Archmage can be your commander.", loyalty: 5),
            Card("Teferi, Temporal Pilgrim", "{3}{U}{U}", "Legendary Planeswalker — Teferi",
                "Whenever you draw a card, put a loyalty counter on Teferi.\n0: Draw a card.\n−2: Create a 2/2 blue Spirit creature token with vigilance and " +
                "\"Whenever you draw a card, put a +1/+1 counter on this token.\"\n−12: Target opponent chooses a permanent they control and returns it to its " +
                "owner's hand. Then they shuffle each nonland permanent they control into its owner's library.", loyalty: 4),
            Card("Tellah, Great Sage", "{3}{U}{R}", "Legendary Creature — Human Wizard",
                "Whenever you cast a noncreature spell, create a 1/1 colorless Hero creature token. If four or more mana was spent to cast that spell, " +
                "draw two cards. If eight or more mana was spent to cast that spell, sacrifice Tellah and it deals that much damage to each opponent.", "3", "3"),
            Card("Telling Time", "{1}{U}", "Instant",
                "Look at the top three cards of your library. Put one of those cards into your hand, one on top of your library, and one on the bottom of your " +
                "library."),
            Card("Temple Altisaur", "{4}{W}", "Creature — Dinosaur",
                "If a source would deal damage to another Dinosaur you control, prevent all but 1 of that damage.", "3", "4"),
            Card("Temple of Mystery", "", "Land",
                "This land enters tapped.\nWhen this land enters, scry 1. (Look at the top card of your library. You may put that card on the bottom.)\n{T}: " +
                "Add {G} or {U}."),
            Card("Temporal Mastery", "{5}{U}{U}", "Sorcery",
                "Take an extra turn after this one. Exile Temporal Mastery.\nMiracle {1}{U} (You may cast this card for its miracle cost when you draw it if it's " +
                "the first card you drew this turn.)"),
            Card("Tempt with Discovery", "{3}{G}", "Sorcery",
                "Tempting offer — Search your library for a land card and put it onto the battlefield. Each opponent may search their library for a land card and " +
                "put it onto the battlefield. For each opponent who searches a library this way, search your library for a land card and put it onto the " +
                "battlefield. Then each player who searched a library this way shuffles."),
            Card("Tempt with Reflections", "{3}{U}", "Sorcery",
                "Tempting offer — Choose target creature you control. Create a token that's a copy of that creature. Each opponent may create a token that's a " +
                "copy of that creature. For each opponent who does, create a token that's a copy of that creature."),
            Card("Tempting Contract", "{4}", "Artifact",
                "At the beginning of your upkeep, each opponent may create a Treasure token. For each opponent who does, you create a Treasure token."),
            Card("Temur War Shaman", "{4}{G}{G}", "Creature — Human Shaman",
                "When this creature enters, manifest the top card of your library. (Put that card onto the battlefield face down as a 2/2 creature. Turn it face " +
                "up any time for its mana cost if it's a creature card.)\nWhenever a permanent you control is turned face up, if it's a creature, you may have it " +
                "fight target creature you don't control.", "4", "5"),
            Card("Tend the Pests", "{B}{G}", "Instant",
                "As an additional cost to cast this spell, sacrifice a creature.\nCreate X 1/1 black and green Pest creature tokens with \"When this token dies, " +
                "you gain 1 life,\" where X is the sacrificed creature's power."),
            Card("Tendershoot Dryad", "{4}{G}", "Creature — Dryad",
                "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)\nAt the beginning of each upkeep, create a " +
                "1/1 green Saproling creature token.\nSaprolings you control get +2/+2 as long as you have the city's blessing.", "2", "2"),
            Card("Terisiare's Devastation", "{X}{2}{B}{B}", "Sorcery",
                "You lose X life and create X tapped Powerstone tokens. Then all creatures get -1/-1 until end of turn for each artifact you control. (The tokens " +
                "are artifacts with \"{T}: Add {C}. This mana can't be spent to cast a nonartifact spell.\")"),
            Card("Termagant Swarm", "{X}{G}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nDeath Frenzy — When this creature " +
                "dies, create a number of 1/1 green Tyranid creature tokens equal to this creature's power.", "0", "0"),
            Card("Terminal Agony", "{2}{B}{R}", "Sorcery",
                "Destroy target creature.\nMadness {B}{R} (If you discard this card, discard it into exile. When you do, cast it for its madness cost or put it " +
                "into your graveyard.)"),
            Card("Territory Culler", "{4}{G}", "Creature — Eldrazi",
                "Devoid (This card has no color.)\nReach\nLandfall — Whenever a land you control enters, look at the top card of your library. If it's a creature " +
                "card, you may reveal it and put it into your hand. If you don't put the card into your hand, you may put it into your graveyard.", "7", "5"),
            Card("Terror of the Peaks", "{3}{R}{R}", "Creature — Dragon",
                "Flying\nSpells your opponents cast that target this creature cost an additional 3 life to cast.\nWhenever another creature you control enters, " +
                "this creature deals damage equal to that creature's power to any target.", "5", "4"),
            Card("Tersa Lightshatter", "{2}{R}", "Legendary Creature — Orc Wizard",
                "Haste\nWhen Tersa Lightshatter enters, discard up to two cards, then draw that many cards.\nWhenever Tersa Lightshatter attacks, if there are " +
                "seven or more cards in your graveyard, exile a card at random from your graveyard. You may play that card this turn.", "3", "3"),
            Card("Tervigon", "{X}{1}{G}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nTrample\nSpawn Termagants — Whenever " +
                "this creature deals combat damage to a player, create that many 1/1 green Tyranid creature tokens.", "0", "0"),
            Card("Tevesh Szat, Doom of Fools", "{4}{B}", "Legendary Planeswalker — Szat",
                "+2: Create two 0/1 black Thrull creature tokens.\n+1: You may sacrifice another creature or planeswalker. If you do, draw two cards, then draw " +
                "another card if the sacrificed permanent was a commander.\n−10: Gain control of all commanders. Put all commanders from the command zone onto the " +
                "battlefield under your control.\nTevesh Szat, Doom of Fools can be your commander.\nPartner", loyalty: 4),
            Card("Teysa Karlov", "{2}{W}{B}", "Legendary Creature — Human Advisor",
                "If a creature dying causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time.\nCreature tokens " +
                "you control have vigilance and lifelink.", "2", "4"),
            Card("Tezzeret, Master of the Bridge", "{4}{U}{B}", "Legendary Planeswalker — Tezzeret",
                "Creature and planeswalker spells you cast have affinity for artifacts. (They cost {1} less to cast for each artifact you control.)\n+2: Tezzeret " +
                "deals X damage to each opponent, where X is the number of artifacts you control. You gain X life.\n−3: Return target artifact card from your " +
                "graveyard to your hand.\n−8: Exile the top ten cards of your library. Put all artifact cards from among them onto the battlefield.", loyalty: 5),
            Card("Thassa's Oracle", "{U}{U}", "Creature — Merfolk Wizard",
                "When this creature enters, look at the top X cards of your library, where X is your devotion to blue. Put up to one of them on top of your library " +
                "and the rest on the bottom of your library in a random order. If X is greater than or equal to the number of cards in your library, you win the " +
                "game. (Each {U} in the mana costs of permanents you control counts toward your devotion to blue.)", "1", "3"),
            Card("The Ancient One", "{U}{B}", "Legendary Creature — Spirit God",
                "Descend 8 — The Ancient One can't attack or block unless there are eight or more permanent cards in your graveyard.\n{2}{U}{B}: Draw a " +
                "card, then discard a card. When you discard a card this way, target player mills cards equal to its mana value.", "8", "8"),
            Card("The Apprentice's Folly", "{2}{U}{R}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI, II — Choose target nontoken creature you " +
                "control that doesn't have the same name as a token you control. Create a token that's a copy of it, except it isn't legendary, is a " +
                "Reflection in addition to its other types, and has haste.\nIII — Sacrifice all Reflections you control."),
            Card("The Balrog, Durin's Bane", "{5}{B}{R}", "Legendary Creature — Avatar Demon",
                "This spell costs {1} less to cast for each permanent sacrificed this turn.\nHaste\nThe Balrog can't be blocked except by legendary " +
                "creatures.\nWhen The Balrog dies, destroy target artifact or creature an opponent controls.", "7", "5"),
            Card("The Black Gate", "", "Legendary Land — Gate",
                "As The Black Gate enters, you may pay 3 life. If you don't, it enters tapped.\n{T}: Add {B}.\n{1}{B}, {T}: Choose a player with the most life or " +
                "tied for most life. Target creature can't be blocked by creatures that player controls this turn."),
            Card("The Blue Spirit", "{3}{U}", "Legendary Creature — Human Rogue Ally",
                "You may cast the first creature spell you cast each turn as though it had flash.\nWhenever a nontoken creature you control enters during combat, " +
                "draw a card.", "2", "4"),
            Card("The Book of Exalted Deeds", "{W}{W}{W}", "Legendary Artifact — Book",
                "At the beginning of your end step, if you gained 3 or more life this turn, create a 3/3 white Angel creature token with flying.\n{W}{W}{W}, {T}, " +
                "Exile The Book of Exalted Deeds: Put an enlightened counter on target Angel. It gains \"You can't lose the game and your opponents can't win the " +
                "game.\" Activate only as a sorcery."),
            Card("The Celestus", "{3}", "Legendary Artifact",
                "If it's neither day nor night, it becomes day as The Celestus enters.\n{T}: Add one mana of any color.\n{3}, {T}: If it's night, it becomes day. " +
                "Otherwise, it becomes night. Activate only as a sorcery.\nWhenever day becomes night or night becomes day, you gain 1 life. You may draw a card. " +
                "If you do, discard a card."),
            Card("The Circle of Loyalty", "{4}{W}{W}", "Legendary Artifact",
                "Affinity for Knights (This spell costs {1} less to cast for each Knight you control.)\nCreatures you control get +1/+1.\nWhenever you cast a " +
                "legendary spell, create a 2/2 white Knight creature token with vigilance.\n{3}{W}, {T}: Create a 2/2 white Knight creature token with vigilance."),
            Card("The Cruelty of Gix", "{3}{B}{B}", "Enchantment — Saga",
                "Read ahead (Choose a chapter and start with that many lore counters. Add one after your draw step. Skipped chapters don't trigger. Sacrifice " +
                "after III.)\nI — Target opponent reveals their hand. You choose a creature or planeswalker card from it. That player discards that card.\nII — " +
                "Search your library for a card, put that card into your hand, then shuffle. You lose 3 life.\nIII — Put target creature card from a graveyard " +
                "onto the battlefield under your control."),
            Card("The Dalek Emperor", "{5}{B}{R}", "Legendary Artifact Creature — Dalek",
                "Affinity for Daleks (This spell costs {1} less to cast for each Dalek you control.)\nOther Daleks you control have haste.\nAt the " +
                "beginning of combat on your turn, each opponent faces a villainous choice — That player sacrifices a creature of their choice, or you " +
                "create a 3/3 black Dalek artifact creature token with menace.", "6", "6"),
            Card("The Darkness Crystal", "{2}{B}{B}", "Legendary Artifact",
                "Black spells you cast cost {1} less to cast.\nIf a nontoken creature an opponent controls would die, instead exile it and you gain 2 " +
                "life.\n{4}{B}{B}, {T}: Put target creature card exiled with The Darkness Crystal onto the battlefield tapped under your control with two " +
                "additional +1/+1 counters on it."),
            Card("The Dawning Archaic", "{10}", "Legendary Creature — Avatar",
                "This spell costs {1} less to cast for each instant and sorcery card in your graveyard.\nReach\nWhenever The Dawning Archaic attacks, you may cast " +
                "target instant or sorcery card from your graveyard without paying its mana cost. If that spell would be put into your graveyard, exile it instead.", "7", "7"),
            Card("The Earth Crystal", "{2}{G}{G}", "Legendary Artifact",
                "Green spells you cast cost {1} less to cast.\nIf one or more +1/+1 counters would be put on a creature you control, twice that many +1/+1 counters " +
                "are put on that creature instead.\n{4}{G}{G}, {T}: Distribute two +1/+1 counters among one or two target creatures you control."),
            Card("The Elder Dragon War", "{2}{R}{R}", "Enchantment — Saga",
                "Read ahead (Choose a chapter and start with that many lore counters. Add one after your draw step. Skipped chapters don't trigger. Sacrifice " +
                "after III.)\nI — This Saga deals 2 damage to each creature and each opponent.\nII — Discard any number of cards, then draw that many cards.\nIII " +
                "— Create a 4/4 red Dragon creature token with flying."),
            Card("The Eleventh Doctor", "{1}{W}{U}", "Legendary Creature — Time Lord Doctor",
                "I. AM. TALKING! — Whenever The Eleventh Doctor deals combat damage to a player, you may exile a card from your hand with a number of time " +
                "counters on it equal to its mana value. If it doesn't have suspend, it gains suspend.\n{2}: Target creature with power 3 or less can't be " +
                "blocked this turn.", "3", "2"),
            Card("The Endstone", "{7}", "Legendary Artifact",
                "Whenever you play a land or cast a spell, draw a card.\nAt the beginning of your end step, your life total becomes half your starting life total, " +
                "rounded up."),
            Card("The Eternal Wanderer", "{4}{W}{W}", "Legendary Planeswalker",
                "No more than one creature can attack The Eternal Wanderer each combat.\n+1: Exile up to one target artifact or creature. Return that card to the " +
                "battlefield under its owner's control at the beginning of that player's next end step.\n0: Create a 2/2 white Samurai creature token with double " +
                "strike.\n−4: For each player, choose a creature that player controls. Each player sacrifices all creatures they control not chosen this way.", loyalty: 5),
            Card("The Fire Crystal", "{2}{R}{R}", "Legendary Artifact",
                "Red spells you cast cost {1} less to cast.\nCreatures you control have haste.\n{4}{R}{R}, {T}: Create a token that's a copy of target creature you " +
                "control. Sacrifice it at the beginning of the next end step."),
            Card("The Flux", "{2}{R}{R}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after VI.)\nI — This Saga deals 4 damage to target creature an " +
                "opponent controls.\nII, III, IV, V — Exile the top card of your library. You may play that card this turn.\nVI — Add six {R}."),
            Card("The Gitrog Monster", "{3}{B}{G}", "Legendary Creature — Frog Horror",
                "Deathtouch\nAt the beginning of your upkeep, sacrifice The Gitrog Monster unless you sacrifice a land.\nYou may play an additional land on each of " +
                "your turns.\nWhenever one or more land cards are put into your graveyard from anywhere, draw a card.", "6", "6"),
            Card("The Gold Saucer", "", "Land — Town",
                "{T}: Add {C}.\n{2}, {T}: Flip a coin. If you win the flip, create a Treasure token.\n{3}, {T}, Sacrifice two artifacts: Draw a card."),
            Card("The Goose Mother", "{X}{G}{U}", "Legendary Creature — Bird Hydra",
                "Flying\nThe Goose Mother enters with X +1/+1 counters on it.\nWhen The Goose Mother enters, create half X Food tokens, rounded up.\nWhenever The " +
                "Goose Mother attacks, you may sacrifice a Food. If you do, draw a card.", "2", "2"),
            Card("The Great Henge", "{7}{G}{G}", "Legendary Artifact",
                "This spell costs {X} less to cast, where X is the greatest power among creatures you control.\n{T}: Add {G}{G}. You gain 2 life.\nWhenever a " +
                "nontoken creature you control enters, put a +1/+1 counter on it and draw a card."),
            Card("The Great Mound", "", "Land",
                "{T}: Add {C}.\n{3}, {T}: Create a tapped Vibranium token. (It's an artifact with indestructible and \"{T}: Add {C}. This mana can't be spent to " +
                "cast a nonartifact spell.\")\n{6}, {T}: Draw a card."),
            Card("The Hunger Tide Rises", "{2}{G}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after IV.)\nI, II, III — Create a 1/1 black and green Insect " +
                "creature token.\nIV — Sacrifice any number of creatures. Search your library and/or graveyard for a creature card with mana value less than or " +
                "equal to the number of creatures sacrificed this way and put it onto the battlefield. If you search your library this way, shuffle."),
            Card("The Huntsman's Redemption", "{2}{G}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Create a 3/3 green Beast creature token.\nII — You " +
                "may sacrifice a creature. If you do, search your library for a creature or basic land card, reveal it, put it into your hand, then shuffle.\nIII " +
                "— Up to two target creatures each get +2/+2 and gain trample until end of turn."),
            Card("The Immortal Sun", "{6}", "Legendary Artifact",
                "Players can't activate planeswalkers' loyalty abilities.\nAt the beginning of your draw step, draw an additional card.\nSpells you cast cost {1} " +
                "less to cast.\nCreatures you control get +1/+1."),
            Card("The Kenriths' Royal Funeral", "{2}{W}{B}", "Legendary Enchantment",
                "When The Kenriths' Royal Funeral enters, exile up to two target legendary creature cards from your graveyard. You draw X cards and you " +
                "lose X life, where X is the greatest mana value among cards exiled this way.\nLegendary spells you cast cost {1} less to cast for each " +
                "card exiled with The Kenriths' Royal Funeral."),
            Card("The Key to the Vault", "{1}{U}", "Legendary Artifact — Equipment",
                "Whenever equipped creature deals combat damage to a player, look at that many cards from the top of your library. You may exile a nonland card " +
                "from among them. Put the rest on the bottom of your library in a random order. You may cast the exiled card without paying its mana cost.\nEquip " +
                "{2}{U}"),
            Card("The Last Agni Kai", "{1}{R}", "Instant",
                "Target creature you control fights target creature an opponent controls. If the creature the opponent controls is dealt excess damage this way, " +
                "add that much {R}.\nUntil end of turn, you don't lose unspent red mana as steps and phases end."),
            Card("The Lord of Pain", "{3}{B}{R}", "Legendary Creature — Human Assassin",
                "Menace\nYour opponents can't gain life.\nWhenever a player casts their first spell each turn, choose another target player. The Lord of Pain " +
                "deals damage equal to that spell's mana value to the chosen player.", "5", "5"),
            Card("The Master of Lake-town", "{1}{B}{B}", "Legendary Creature — Human Advisor",
                "Deathtouch\nWhenever a player loses life, that player mills that many cards. (Damage causes loss of life.)\nWhen The Master of Lake-town dies, " +
                "draw a card for each graveyard with seven or more cards in it.", "3", "2"),
            Card("The Meathook Massacre", "{X}{B}{B}", "Legendary Enchantment",
                "When The Meathook Massacre enters, each creature gets -X/-X until end of turn.\nWhenever a creature you control dies, each opponent loses 1 " +
                "life.\nWhenever a creature an opponent controls dies, you gain 1 life."),
            Card("The Mightstone and Weakstone", "{5}", "Legendary Artifact — Powerstone",
                "When The Mightstone and Weakstone enters, choose one —\n• Draw two cards.\n• Target creature gets -5/-5 until end of turn.\n{T}: Add {C}{C}. This " +
                "mana can't be spent to cast nonartifact spells.\n(Melds with Urza, Lord Protector.)"),
            Card("The Mind Stone", "{1}{W}", "Legendary Artifact — Infinity Stone",
                "Indestructible\n{T}: Add {W}.\n{5}{W}, {T}: Harness The Mind Stone. (Once harnessed, its ∞ ability is active.)\n∞ — At the beginning of your end " +
                "step, exile up to one other target nonland permanent you control, then return that card to the battlefield under its owner's control."),
            Card("The Mindskinner", "{U}{U}{U}", "Legendary Enchantment Creature — Nightmare",
                "The Mindskinner can't be blocked.\nIf a source you control would deal damage to an opponent, prevent that damage and each opponent mills that " +
                "many cards.", "10", "1"),
            Card("The Motherlode, Excavator", "{3}{R}{R}", "Legendary Artifact Creature — Robot",
                "When The Motherlode enters, choose target opponent. You get an amount of {E} (energy counters) equal to the number of nonbasic lands that " +
                "player controls.\nWhenever The Motherlode attacks, you may pay {E}{E}{E}{E}. When you do, destroy target nonbasic land defending player " +
                "controls, and creatures that player controls without flying can't block this turn.", "5", "5"),
            Card("The Mouth of Sauron", "{3}{U}{B}", "Legendary Creature — Human Advisor",
                "When The Mouth of Sauron enters, target player mills three cards. Then amass Orcs X, where X is the number of instant and sorcery cards in that " +
                "player's graveyard. (Put X +1/+1 counters on an Army you control. It's also an Orc. If you don't control an Army, create a 0/0 black Orc Army " +
                "creature token first.)", "3", "4"),
            Card("The Mycosynth Gardens", "", "Land — Sphere",
                "{T}: Add {C}.\n{1}, {T}: Add one mana of any color.\n{X}, {T}: This land becomes a copy of target nontoken artifact you control with mana value X."),
            Card("The Necrobloom", "{1}{W}{B}{G}", "Legendary Creature — Plant",
                "Landfall — Whenever a land you control enters, create a 0/1 green Plant creature token. If you control seven or more lands with different names, " +
                "create a 2/2 black Zombie creature token instead.\nLand cards in your graveyard have dredge 2. (You may return a land card from your graveyard to " +
                "your hand and mill two cards instead of drawing a card.)", "2", "7"),
            Card("The Night of the Doctor", "{4}{W}{W}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after II.)\nI — Destroy all creatures.\nII — Return target legendary " +
                "creature card from your graveyard to the battlefield. Put your choice of a first strike, vigilance, or lifelink counter on it."),
            Card("The Ninth Doctor", "{1}{U}{R}", "Legendary Creature — Time Lord Doctor",
                "Haste\nInto the TARDIS — Whenever The Ninth Doctor becomes untapped during your untap step, you get an additional upkeep step after this step.", "2", "4"),
            Card("The Notary Hobbits", "{3}{G}{G}", "Legendary Creature — Halfling Advisor",
                "When The Notary Hobbits enter, if they're not a token, create two tokens that are copies of them, except the tokens aren't legendary.\n{T}: Add " +
                "{C} for each Halfling you control.", "1", "1"),
            Card("The One Ring", "{4}", "Legendary Artifact",
                "Indestructible\nWhen The One Ring enters, if you cast it, you gain protection from everything until your next turn.\nAt the beginning of your " +
                "upkeep, you lose 1 life for each burden counter on The One Ring.\n{T}: Put a burden counter on The One Ring, then draw a card for each burden " +
                "counter on The One Ring."),
            Card("The Ooze", "{2}", "Legendary Artifact",
                "Whenever a creature you control with a +1/+1 counter on it leaves the battlefield, create a Mutagen token for each +1/+1 counter on it. (A " +
                "Mutagen token is an artifact with \"{1}, {T}, Sacrifice this token: Put a +1/+1 counter on target creature. Activate only as a sorcery.\")\n{T}: " +
                "Exile target card from a graveyard. Create a Mutagen token."),
            Card("The Ozolith", "{1}", "Legendary Artifact",
                "Whenever a creature you control leaves the battlefield, if it had counters on it, put those counters on The Ozolith.\nAt the beginning of combat " +
                "on your turn, if The Ozolith has counters on it, you may move all counters from The Ozolith onto target creature."),
            Card("The Parting of the Ways", "{4}{R}{R}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Exile the top five cards of your library. For " +
                "each nonland card exiled this way, put a number of time counters on that card equal to its mana value. If it doesn't have suspend, it gains " +
                "suspend.\nII — Time travel, then time travel.\nIII — For each opponent, destroy up to one target artifact that player controls."),
            Card("The Queen of Dale", "{1}{W}", "Legendary Creature — Human Noble",
                "Whenever an opponent casts their first noncreature spell each turn, you recruit. (Draw a card, then discard a card. If you discarded a nonland " +
                "card, create a 1/1 white Human Soldier creature token.)", "2", "1"),
            Card("The Reaver Cleaver", "{2}{R}", "Legendary Artifact — Equipment",
                "Equipped creature gets +1/+1 and has trample and \"Whenever this creature deals combat damage to a player or planeswalker, create that many " +
                "Treasure tokens.\"\nEquip {3}"),
            Card("The Red Terror", "{3}{R}", "Legendary Creature — Tyranid",
                "Advanced Species — Whenever a red source you control deals damage to one or more permanents and/or players, put a +1/+1 counter on The " +
                "Red Terror.", "4", "3"),
            Card("The Revelations of Ezio", "{2}{B}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Destroy target tapped creature an opponent " +
                "controls.\nII — Whenever an Assassin you control attacks this turn, put a +1/+1 counter on it.\nIII — Return target Assassin creature card from " +
                "your graveyard to the battlefield with an additional +1/+1 counter on it."),
            Card("The Ring Goes South", "{3}{G}", "Sorcery",
                "The Ring tempts you. Then reveal cards from the top of your library until you reveal X land cards, where X is the number of legendary creatures " +
                "you control. Put those land cards onto the battlefield tapped and the rest on the bottom of your library in a random order."),
            Card("The Scarlet Witch", "{2}{R}", "Legendary Creature — Mutant Warlock Hero",
                "Instant and sorcery spells you cast with mana value 4 or greater cost {X} less to cast, where X is The Scarlet Witch's power.", "2", "3"),
            Card("The Seedcore", "", "Land — Sphere",
                "{T}: Add {C}.\n{T}: Add one mana of any color. Spend this mana only to cast Phyrexian creature spells.\nCorrupted — {T}: Target 1/1 creature gets " +
                "+2/+1 until end of turn. Activate only if an opponent has three or more poison counters."),
            Card("The Sentry, Golden Guardian", "{3}{W}", "Legendary Creature — Human Hero",
                "Flying, vigilance, indestructible\nWhen The Sentry enters, target opponent creates The Void, a legendary 5/5 black Horror Villain creature token " +
                "with flying, indestructible, and \"The Void attacks each combat if able.\"", "5", "5"),
            Card("The Seriema", "{1}{W}{W}", "Legendary Artifact — Spacecraft",
                "When The Seriema enters, search your library for a legendary creature card, reveal it, put it into your hand, then shuffle.\nStation (Tap another " +
                "creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a sorcery. It's an artifact creature at 7+.)\n7+ " +
                "| Flying\nOther tapped legendary creatures you control have indestructible.", "5", "5"),
            Card("The Skullspore Nexus", "{6}{G}{G}", "Legendary Artifact",
                "This spell costs {X} less to cast, where X is the greatest power among creatures you control.\nWhenever one or more nontoken creatures you " +
                "control die, create a green Fungus Dinosaur creature token with base power and toughness each equal to the total power of those creatures.\n{2}, " +
                "{T}: Double target creature's power until end of turn."),
            Card("The Soul Stone", "{1}{B}", "Legendary Artifact — Infinity Stone",
                "Indestructible\n{T}: Add {B}.\n{6}{B}, {T}, Exile a creature you control: Harness The Soul Stone. (Once harnessed, its ∞ ability is active.)\n∞ — " +
                "At the beginning of your upkeep, return target creature card from your graveyard to the battlefield."),
            Card("The Spear of Leonidas", "{2}{R}", "Legendary Artifact — Equipment",
                "Whenever equipped creature attacks, choose one —\n• Bull Rush — It gains double strike until end of turn.\n• Summon — Create Phobos, a legendary " +
                "3/2 red Horse creature token.\n• Revelation — Discard two cards, then draw two cards.\nEquip {2}"),
            Card("The Speed Demon", "{3}{B}{B}", "Legendary Creature — Demon",
                "Flying, trample\nStart your engines! (If you have no speed, it starts at 1. It increases once on each of your turns when an opponent loses life. " +
                "Max speed is 4.)\nAt the beginning of your end step, you draw X cards and lose X life, where X is your speed.", "5", "5"),
            Card("The Squadron Sinister", "{5}{U}{R}", "Legendary Creature — Human Villain",
                "Flying, haste\nOther Villains you control get +2/+2 and have flying and haste.\nMayhem {3}{U}{R} (You may cast this card from your graveyard for " +
                "{3}{U}{R} if you discarded it this turn. Timing rules still apply.)", "5", "5"),
            Card("The Ten Rings", "{8}", "Legendary Artifact",
                "Your maximum hand size is ten.\nAt the beginning of your end step, if you have fewer than ten cards in hand, draw cards equal to the difference."),
            Card("The Tenth Doctor", "{3}{U}{R}", "Legendary Creature — Time Lord Doctor",
                "Allons-y! — Whenever you attack, exile cards from the top of your library until you exile a nonland card. Put three time counters on it. If it " +
                "doesn't have suspend, it gains suspend.\nTimey-Wimey — {7}: Time travel three times. Activate only as a sorcery. (For each suspended card you " +
                "own and each permanent you control with a time counter on it, you may add or remove a time counter. Then do it two more times.)", "3", "5"),
            Card("The Theorist, Jace Beleren", "{2}{U}{U}", "Legendary Planeswalker — Jace",
                "At the beginning of each opponent's draw step, you draw a card.\n+1: Create a 1/1 blue Illusion creature token.\n−2: For each opponent, return up " +
                "to one target artifact or creature that player controls to its owner's hand.\n−6: Draw three cards. Then put X +1/+1 counters on each creature " +
                "you control, where X is the number of cards in your hand.", loyalty: 3),
            Card("The Third Doctor", "{2}{G}{U}", "Legendary Creature — Time Lord Doctor",
                "Trample\nThe Third Doctor gets +1/+1 for each noncreature token you control.\nWhen The Third Doctor enters, create your choice of a Clue token, a " +
                "Food token, or a Treasure token.", "2", "2"),
            Card("The Unagi of Kyoshi Island", "{3}{U}{U}", "Legendary Creature — Serpent",
                "Flash\nWard—Waterbend {4}. (Whenever this creature becomes the target of a spell or ability an opponent controls, counter it unless that player " +
                "pays {4}. They can tap their artifacts and creatures to help. Each one pays for {1}.)\nWhenever an opponent draws their second card each turn, " +
                "you draw two cards.", "5", "5"),
            Card("The Unbeatable Squirrel Girl", "{1}{G}{G}{G}", "Legendary Creature — Squirrel Human Hero",
                "Do You Like Squirrels? — Whenever The Unbeatable Squirrel Girl enters or attacks, create a 1/1 green Squirrel creature token.\nI LOVE Squirrels! " +
                "— {1}{G}{G}{G}: Create X 1/1 green Squirrel creature tokens, where X is the number of Squirrels you control.", "4", "4"),
            Card("The Ur-Dragon", "{4}{W}{U}{B}{R}{G}", "Legendary Creature — Dragon Avatar",
                "Eminence — As long as The Ur-Dragon is in the command zone or on the battlefield, other Dragon spells you cast cost {1} less to " +
                "cast.\nFlying\nWhenever one or more Dragons you control attack, draw that many cards, then you may put a permanent card from your hand onto the " +
                "battlefield.", "10", "10"),
            Card("The Valeyard", "{2}{U}{B}{R}", "Legendary Creature — Time Lord Noble",
                "If an opponent would face a villainous choice, they face that choice an additional time. (They can make the same or different " +
                "choices.)\nWhile voting, you may vote an additional time.", "4", "5"),
            Card("The Wandering Emperor", "{2}{W}{W}", "Legendary Planeswalker",
                "Flash\nAs long as The Wandering Emperor entered this turn, you may activate her loyalty abilities any time you could cast an instant.\n+1: Put a " +
                "+1/+1 counter on up to one target creature. It gains first strike until end of turn.\n−1: Create a 2/2 white Samurai creature token with " +
                "vigilance.\n−2: Exile target tapped creature. You gain 2 life.", loyalty: 3),
            Card("The Wandering Minstrel", "{G}{U}", "Legendary Creature — Human Bard",
                "Lands you control enter untapped.\nThe Minstrel's Ballad — At the beginning of combat on your turn, if you control five or more Towns, create a " +
                "2/2 Elemental creature token that's all colors.\n{3}{W}{U}{B}{R}{G}: Other creatures you control get +X/+X until end of turn, where X is the " +
                "number of Towns you control.", "1", "3"),
            Card("The Warring Triad", "{3}", "Legendary Artifact Creature — God",
                "Flying, trample, haste\nAs long as there are fewer than eight cards in your graveyard, The Warring Triad isn't a creature.\n{T}, Mill a card: " +
                "Target player adds one mana of any color. (Activate only as an instant.)", "5", "5"),
            Card("The Weatherseed Treaty", "{2}{G}", "Enchantment — Saga",
                "Read ahead (Choose a chapter and start with that many lore counters. Add one after your draw step. Skipped chapters don't trigger. Sacrifice " +
                "after III.)\nI — Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.\nII — Create a 1/1 green Saproling " +
                "creature token.\nIII — Domain — Target creature you control gets +X/+X and gains trample until end of turn, where X is the number of basic land " +
                "types among lands you control."),
            Card("The World Tree", "", "Land",
                "This land enters tapped.\n{T}: Add {G}.\nAs long as you control six or more lands, lands you control have \"{T}: Add one mana of any " +
                "color.\"\n{W}{W}{U}{U}{B}{B}{R}{R}{G}{G}, {T}, Sacrifice this land: Search your library for any number of God cards, put them onto the " +
                "battlefield, then shuffle."),
            Card("Thelonite Hermit", "{3}{G}", "Creature — Elf Shaman",
                "All Saprolings get +1/+1.\nMorph {3}{G}{G} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph " +
                "cost.)\nWhen this creature is turned face up, create four 1/1 green Saproling creature tokens.", "1", "1"),
            Card("Theoretical Duplication", "{2}{U}", "Instant",
                "Whenever a nontoken creature an opponent controls enters this turn, create a token that's a copy of that creature."),
            Card("Theorist's Sanctum", "", "Land — Island",
                "({T}: Add {U}.)\nAs this land enters, you may behold a Jace. If you don't, this land enters tapped. (To behold a Jace, choose a Jace you control " +
                "or reveal a Jace card from your hand.)\n{2}{U}, {T}: Empower Jace 2."),
            Card("There and Back Again", "{3}{R}{R}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Up to one target creature can't block for as long " +
                "as you control this Saga. The Ring tempts you.\nII — Search your library for a Mountain card, put it onto the battlefield, then shuffle.\nIII — " +
                "Create Smaug, a legendary 6/6 red Dragon creature token with flying, haste, and \"When Smaug dies, create fourteen Treasure tokens.\""),
            Card("Thespian's Stage", "", "Land",
                "{T}: Add {C}.\n{2}, {T}: This land becomes a copy of target land, except it has this ability."),
            Card("They Came from the Pipes", "{4}{U}", "Enchantment",
                "When this enchantment enters, manifest dread twice. (To manifest dread, look at the top two cards of your library. Put one onto the battlefield " +
                "face down as a 2/2 creature and the other into your graveyard. Turn it face up any time for its mana cost if it's a creature card.)\nWhenever a " +
                "face-down creature you control enters, draw a card."),
            Card("Thief of Sanity", "{1}{U}{B}", "Creature — Specter",
                "Flying\nWhenever this creature deals combat damage to a player, look at the top three cards of that player's library, exile one of them face " +
                "down, then put the rest into their graveyard. You may cast that card for as long as it remains exiled, and mana of any type can be spent to cast " +
                "that spell.", "2", "2"),
            Card("Thief's Knife", "{2}{U}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +1/+1, has " +
                "\"Whenever this creature deals combat damage to a player, draw a card,\" and is a Rogue in addition to its other types.\nEquip {4}"),
            Card("Thieves' Guild Enforcer", "{B}", "Creature — Human Rogue",
                "Flash\nWhenever this creature or another Rogue you control enters, each opponent mills two cards.\nAs long as an opponent has eight or more cards " +
                "in their graveyard, this creature gets +2/+1 and has deathtouch.", "1", "1"),
            Card("Thieving Amalgam", "{5}{B}{B}", "Creature — Ape Snake",
                "At the beginning of each opponent's upkeep, you manifest the top card of that player's library. (Put it onto the battlefield face down as a 2/2 " +
                "creature. Turn it face up any time for its mana cost if it's a creature card.)\nWhenever a creature you control but don't own dies, its owner " +
                "loses 2 life and you gain 2 life.", "6", "7"),
            Card("Thieving Varmint", "{1}{B}", "Creature — Varmint",
                "Deathtouch, lifelink\n{T}, Pay 1 life: Add two mana of any one color. Spend this mana only to cast spells you don't own.", "2", "1"),
            Card("This Town Ain't Big Enough", "{4}{U}", "Instant",
                "This spell costs {3} less to cast if it targets a permanent you control.\nReturn up to two target nonland permanents to their owners' hands."),
            Card("Thopter Spy Network", "{2}{U}{U}", "Enchantment",
                "At the beginning of your upkeep, if you control an artifact, create a 1/1 colorless Thopter artifact creature token with flying.\nWhenever one or " +
                "more artifact creatures you control deal combat damage to a player, draw a card."),
            Card("Thorin Oakenshield", "{R}{W}", "Legendary Creature — Dwarf Noble",
                "Trample\nStoried (If you control three or more artifacts, legendaries, and/or Sagas, you have an enduring story for the rest of the game.)\nAs " +
                "long as you have an enduring story, artifacts and creatures you control have ward {1}.", "3", "2"),
            Card("Thornbite Staff", "{2}", "Kindred Artifact — Shaman Equipment",
                "Equipped creature has \"{2}, {T}: This creature deals 1 damage to any target\" and \"Whenever a creature dies, untap this creature.\"\nWhenever a " +
                "Shaman creature enters, you may attach this Equipment to it.\nEquip {4}"),
            Card("Thorough Investigation", "{2}{W}", "Enchantment",
                "Whenever you attack, investigate. (Create a Clue token. It's an artifact with \"{2}, Sacrifice this token: Draw a card.\")\nWhenever you " +
                "sacrifice a Clue, venture into the dungeon. (Enter the first room or advance to the next room.)"),
            Card("Thought-Knot Seer", "{3}{C}", "Creature — Eldrazi",
                "({C} represents colorless mana.)\nWhen this creature enters, target opponent reveals their hand. You choose a nonland card from it and exile that " +
                "card.\nWhen this creature leaves the battlefield, target opponent draws a card.", "4", "4"),
            Card("Thoughtseize", "{B}", "Sorcery",
                "Target player reveals their hand. You choose a nonland card from it. That player discards that card. You lose 2 life."),
            Card("Thousand-Faced Shadow", "{U}", "Creature — Human Ninja",
                "Ninjutsu {2}{U}{U} ({2}{U}{U}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nFlying\nWhen this creature enters from your hand, if it's attacking, create a token that's a copy of another target attacking " +
                "creature. The token enters tapped and attacking.", "1", "1"),
            Card("Thousand-Year Elixir", "{3}", "Artifact",
                "You may activate abilities of creatures you control as though those creatures had haste.\n{1}, {T}: Untap target creature."),
            Card("Thousand-Year Storm", "{4}{U}{R}", "Enchantment",
                "Whenever you cast an instant or sorcery spell, copy it for each other instant and sorcery spell you've cast before it this turn. You may choose " +
                "new targets for the copies."),
            Card("Thranduil, the Elvenking", "{2}{B}{G}{U}", "Legendary Creature — Elf Noble",
                "Thranduil has all activated abilities of all Elf cards in your graveyard.\nWhenever another legendary Elf you control enters, draw two cards, " +
                "then discard a card.", "5", "6"),
            Card("Threats Around Every Corner", "{3}{G}", "Enchantment",
                "When this enchantment enters, manifest dread.\nWhenever a face-down permanent you control enters, search your library for a basic land card, put " +
                "it onto the battlefield tapped, then shuffle."),
            Card("Threats Undetected", "{2}{G}", "Sorcery",
                "Search your library for up to four creature cards with different powers and reveal them. An opponent chooses two of those cards. Shuffle " +
                "the chosen cards into your library and put the rest into your hand."),
            Card("Three Dreams", "{4}{W}", "Sorcery",
                "Search your library for up to three Aura cards with different names, reveal them, put them into your hand, then shuffle."),
            Card("Three Steps Ahead", "{U}", "Instant",
                "Spree (Choose one or more additional costs.)\n+ {1}{U} — Counter target spell.\n+ {3} — Create a token that's a copy of target artifact or " +
                "creature you control.\n+ {2} — Draw two cards, then discard a card."),
            Card("Three Tree Mascot", "{2}", "Artifact Creature — Shapeshifter",
                "Changeling (This card is every creature type.)\n{1}: Add one mana of any color. Activate only once each turn.", "2", "1"),
            Card("Three Tree Scribe", "{1}{G}", "Creature — Frog Druid",
                "Whenever this creature or another creature you control leaves the battlefield without dying, put a +1/+1 counter on target creature you control.", "2", "3"),
            Card("Thrilling Discovery", "{R}{W}", "Sorcery",
                "You gain 2 life. Then you may discard two cards. If you do, draw three cards."),
            Card("Thrilling Encore", "{4}{B}", "Instant",
                "Put onto the battlefield under your control all creature cards in all graveyards that were put there from the battlefield this turn."),
            Card("Thriving Isle", "", "Land",
                "This land enters tapped. As it enters, choose a color other than blue.\n{T}: Add {U} or one mana of the chosen color."),
            Card("Throatseeker", "{2}{B}", "Creature — Vampire Ninja",
                "Unblocked attacking Ninjas you control have lifelink.", "3", "2"),
            Card("Throne of Eldraine", "{5}", "Legendary Artifact",
                "As Throne of Eldraine enters, choose a color.\n{T}: Add four mana of the chosen color. Spend this mana only to cast monocolored spells of that " +
                "color.\n{3}, {T}: Draw two cards. Spend only mana of the chosen color to activate this ability."),
            Card("Through the Forest Gate", "{6}{G}{G}", "Sorcery",
                "Look at the top twenty cards of your library, put any number of land cards from among them onto the battlefield tapped, then shuffle. You gain 8 " +
                "life."),
            Card("Thrull Parasite", "{B}", "Creature — Thrull",
                "Extort (Whenever you cast a spell, you may pay {W/B}. If you do, each opponent loses 1 life and you gain that much life.)\n{T}, Pay 2 life: " +
                "Remove a counter from target nonland permanent.", "1", "1"),
            Card("Thrumming Hivepool", "{6}", "Artifact",
                "Affinity for Slivers (This spell costs {1} less to cast for each Sliver you control.)\nSlivers you control have double strike and haste.\nAt the " +
                "beginning of your upkeep, create two 1/1 colorless Sliver creature tokens."),
            Card("Thrumming Stone", "{5}", "Legendary Artifact",
                "Spells you cast have ripple 4. (Whenever you cast a spell, you may reveal the top four cards of your library. You may cast spells with the same " +
                "name as that spell from among the revealed cards without paying their mana costs. Put the rest on the bottom of your library.)"),
            Card("Thrun, Breaker of Silence", "{3}{G}{G}", "Legendary Creature — Troll Shaman",
                "This spell can't be countered.\nTrample\nThrun can't be the target of nongreen spells your opponents control or abilities from nongreen sources " +
                "your opponents control.\nDuring your turn, Thrun has indestructible.", "5", "5"),
            Card("Thryx, the Sudden Storm", "{3}{U}{U}", "Legendary Creature — Elemental Giant",
                "Flash (You may cast this spell any time you could cast an instant.)\nFlying\nSpells you cast with mana value 5 or greater cost {1} less to cast " +
                "and can't be countered.", "4", "5"),
            Card("Thunder of Unity", "{R}{W}{B}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — You draw two cards and you lose 2 life.\nII, III — " +
                "Whenever a creature you control enters this turn, each opponent loses 1 life and you gain 1 life."),
            Card("Thunderbreak Regent", "{2}{R}{R}", "Creature — Dragon",
                "Flying\nWhenever a Dragon you control becomes the target of a spell or ability an opponent controls, this creature deals 3 damage to that " +
                "player.", "4", "4"),
            Card("Thunderclap Drake", "{1}{U}", "Creature — Drake",
                "Flying\nInstant and sorcery spells you cast cost {1} less to cast.\n{2}{U}, Sacrifice this creature: When you next cast an instant or sorcery " +
                "spell this turn, copy it for each time you've cast your commander from the command zone this game. You may choose new targets for the copies.", "2", "1"),
            Card("Thunderdrum Soloist", "{1}{R}", "Creature — Dwarf Bard",
                "Reach\nOpus — Whenever you cast an instant or sorcery spell, this creature deals 1 damage to each opponent. If five or more mana was spent to " +
                "cast that spell, this creature deals 3 damage to each opponent instead.", "1", "3"),
            Card("Thunderfoot Baloth", "{4}{G}{G}", "Creature — Beast",
                "Trample\nLieutenant — As long as you control your commander, this creature gets +2/+2 and other creatures you control get +2/+2 and have trample.", "5", "5"),
            Card("Thundermaw Hellkite", "{3}{R}{R}", "Creature — Dragon",
                "Flying\nHaste (This creature can attack and {T} as soon as it comes under your control.)\nWhen this creature enters, it deals 1 damage to each " +
                "creature with flying your opponents control. Tap those creatures.", "5", "5"),
            Card("Thunderwave", "{2}{R}{R}", "Sorcery",
                "Roll a d20.\n1—9 | Thunderwave deals 3 damage to each creature.\n10—19 | You may choose a creature. Thunderwave deals 3 damage to each creature " +
                "not chosen this way.\n20 | Thunderwave deals 6 damage to each creature your opponents control."),
            Card("Thwart the Grave", "{4}{B}{B}", "Sorcery",
                "This spell costs {1} less to cast for each creature in your party. (Your party consists of up to one each of Cleric, Rogue, Warrior, and " +
                "Wizard.)\nReturn target creature card and up to one target Cleric, Rogue, Warrior, or Wizard creature card from your graveyard to the " +
                "battlefield."),
            Card("Tiamat", "{2}{W}{U}{B}{R}{G}", "Legendary Creature — Dragon God",
                "Flying\nWhen Tiamat enters, if you cast it, search your library for up to five Dragon cards not named Tiamat that each have different names, " +
                "reveal them, put them into your hand, then shuffle.", "7", "7"),
            Card("Tibalt's Trickery", "{1}{R}", "Instant",
                "Counter target spell. Choose 1, 2, or 3 at random. Its controller mills that many cards, then exiles cards from the top of their library until " +
                "they exile a nonland card with a different name than that spell. They may cast that card without paying its mana cost. Then they put the exiled " +
                "cards on the bottom of their library in a random order."),
            Card("Tidus, Yuna's Guardian", "{G}{W}{U}", "Legendary Creature — Human Warrior",
                "At the beginning of combat on your turn, you may move a counter from target creature you control onto a second target creature you " +
                "control.\nCheer — Whenever one or more creatures you control with counters on them deal combat damage to a player, you may draw a card and " +
                "proliferate. Do this only once each turn.", "3", "3"),
            Card("Tifa, Martial Artist", "{1}{R}{G}{W}", "Legendary Creature — Human Monk",
                "Melee (Whenever this creature attacks, it gets +1/+1 until end of turn for each opponent you attacked this combat.)\nWhenever one or more " +
                "creatures you control with power 7 or greater deal combat damage to a player, untap all creatures you control. If it's the first combat phase of " +
                "your turn, there is an additional combat phase after this phase.", "4", "4"),
            Card("Time Beetle", "{1}{U}", "Creature — Alien Insect",
                "Skulk (This creature can't be blocked by creatures with greater power.)\nParallel Universe — Whenever this creature deals combat damage to a " +
                "player, time travel. (For each suspended card you own and each permanent you control with a time counter on it, you may add or remove a time " +
                "counter.)", "1", "1"),
            Card("Time Stop", "{4}{U}{U}", "Instant",
                "End the turn. (Exile all spells and abilities, including this spell. The player whose turn it is discards down to their maximum hand size. " +
                "Damage heals and \"this turn\" and \"until end of turn\" effects end.)"),
            Card("Time Walk", "{1}{U}", "Sorcery",
                "Take an extra turn after this one."),
            Card("Timely Ward", "{2}{W}", "Enchantment — Aura",
                "You may cast this spell as though it had flash if it targets a commander.\nEnchant creature\nEnchanted creature has indestructible."),
            Card("Tinder Wall", "{G}", "Creature — Plant Wall",
                "Defender (This creature can't attack.)\nSacrifice this creature: Add {R}{R}.\n{R}, Sacrifice this creature: It deals 2 damage to target creature " +
                "it's blocking.", "0", "3"),
            Card("Tinybones, Trinket Thief", "{1}{B}", "Legendary Creature — Skeleton Rogue",
                "At the beginning of each end step, if an opponent discarded a card this turn, you draw a card and you lose 1 life.\n{4}{B}{B}: Each opponent with " +
                "no cards in hand loses 10 life.", "1", "2"),
            Card("Tinybones, the Pickpocket", "{B}", "Legendary Creature — Skeleton Rogue",
                "Deathtouch\nWhenever Tinybones deals combat damage to a player, you may cast target nonland permanent card from that player's graveyard, and mana " +
                "of any type can be spent to cast that spell.", "1", "1"),
            Card("Tip the Scales", "{2}{B}", "Sorcery",
                "Sacrifice a creature. When you do, all creatures get -X/-X until end of turn, where X is the sacrificed creature's toughness."),
            Card("Tireless Provisioner", "{2}{G}", "Creature — Elf Scout",
                "Landfall — Whenever a land you control enters, create a Food token or a Treasure token. (Food is an artifact with \"{2}, {T}, Sacrifice this " +
                "token: You gain 3 life.\" Treasure is an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")", "3", "2"),
            Card("Titania's Command", "{4}{G}{G}", "Sorcery",
                "Choose two —\n• Exile target player's graveyard. You gain 1 life for each card exiled this way.\n• Search your library for up to two land cards, " +
                "put them onto the battlefield tapped, then shuffle.\n• Create two 2/2 green Bear creature tokens.\n• Put two +1/+1 counters on each creature you " +
                "control."),
            Card("Titania, Nature's Force", "{4}{G}{G}", "Legendary Creature — Elemental",
                "You may play Forests from your graveyard.\nWhenever a Forest you control enters, create a 5/3 green Elemental creature token.\nWhenever an " +
                "Elemental you control dies, you may mill three cards.", "6", "6"),
            Card("Titania, Voice of Gaea", "{1}{G}{G}", "Legendary Creature — Elemental",
                "Reach\nWhenever one or more land cards are put into your graveyard from anywhere, you gain 2 life.\nAt the beginning of your upkeep, if there are " +
                "four or more land cards in your graveyard and you both own and control Titania, Voice of Gaea and a land named Argoth, Sanctum of Nature, exile " +
                "them, then meld them into Titania, Gaea Incarnate.", "3", "4"),
            Card("Titanic Brawl", "{1}{G}", "Instant",
                "This spell costs {1} less to cast if it targets a creature you control with a +1/+1 counter on it.\nTarget creature you control fights target " +
                "creature you don't control. (Each deals damage equal to its power to the other.)"),
            Card("Titanoth Rex", "{7}{G}{G}", "Creature — Dinosaur Beast",
                "Trample\nCycling {1}{G} ({1}{G}, Discard this card: Draw a card.)\nWhen you cycle this card, put a trample counter on target creature you " +
                "control.", "11", "11"),
            Card("Tithe Taker", "{1}{W}", "Creature — Human Soldier",
                "During your turn, spells your opponents cast cost {1} more to cast and abilities your opponents activate cost {1} more to activate unless " +
                "they're mana abilities.\nAfterlife 1 (When this creature dies, create a 1/1 white and black Spirit creature token with flying.)", "2", "1"),
            Card("Tivit, Seller of Secrets", "{3}{W}{U}{B}", "Legendary Creature — Sphinx Rogue",
                "Flying, ward {3}\nCouncil's dilemma — Whenever Tivit enters or deals combat damage to a player, starting with you, each player votes for evidence " +
                "or bribery. For each evidence vote, investigate. For each bribery vote, create a Treasure token.\nWhile voting, you may vote an additional time. " +
                "(The votes can be for different choices or for the same choice.)", "6", "6"),
            Card("Toby, Beastie Befriender", "{2}{W}", "Legendary Creature — Human Wizard",
                "When Toby enters, create a 4/4 white Beast creature token with \"This token can't attack or block alone.\"\nAs long as you control four or more " +
                "creature tokens, creature tokens you control have flying.", "1", "1"),
            Card("Tocasia's Welcome", "{2}{W}", "Enchantment",
                "Whenever one or more creatures you control with mana value 3 or less enter, draw a card. This ability triggers only once each turn."),
            Card("Together Forever", "{W}{W}", "Enchantment",
                "When this enchantment enters, support 2. (Put a +1/+1 counter on each of up to two target creatures.)\n{1}: Choose target creature with a counter " +
                "on it. When that creature dies this turn, return that card to its owner's hand."),
            Card("Toggo, Goblin Weaponsmith", "{2}{R}", "Legendary Creature — Goblin Artificer",
                "Landfall — Whenever a land you control enters, create a colorless Equipment artifact token named Rock with \"Equipped creature has '{1}, {T}, " +
                "Sacrifice Rock: This creature deals 2 damage to any target'\" and equip {1}.\nPartner (You can have two commanders if both have partner.)", "2", "2"),
            Card("Tolsimir Wolfblood", "{4}{G}{W}", "Legendary Creature — Elf Warrior",
                "Other green creatures you control get +1/+1.\nOther white creatures you control get +1/+1.\n{T}: Create Voja, a legendary 2/2 green and white " +
                "Wolf creature token.", "3", "4"),
            Card("Tomb of Horrors Adventurer", "{5}{U}", "Creature — Elf Monk",
                "When this creature enters, you take the initiative.\nWhenever you cast your second spell each turn, copy it. If you've completed a dungeon, copy " +
                "that spell twice instead. You may choose new targets for the copies. (A copy of a permanent spell becomes a token.)", "4", "4"),
            Card("Tooth and Nail", "{5}{G}{G}", "Sorcery",
                "Choose one —\n• Search your library for up to two creature cards, reveal them, put them into your hand, then shuffle.\n• Put up to two creature " +
                "cards from your hand onto the battlefield.\nEntwine {2} (Choose both if you pay the entwine cost.)"),
            Card("Toothy, Imaginary Friend", "{3}{U}", "Legendary Creature — Illusion",
                "Partner with Pir, Imaginative Rascal (When this creature enters, target player may put Pir into their hand from their library, then " +
                "shuffle.)\nWhenever you draw a card, put a +1/+1 counter on Toothy.\nWhen Toothy leaves the battlefield, draw a card for each +1/+1 counter on it.", "1", "1"),
            Card("Toph, Greatest Earthbender", "{2}{R}{G}", "Legendary Creature — Human Warrior Ally",
                "When Toph enters, earthbend X, where X is the amount of mana spent to cast her.\nLand creatures you control have double strike.", "3", "3"),
            Card("Toph, the Blind Bandit", "{2}{G}", "Legendary Creature — Human Warrior Ally",
                "When Toph enters, earthbend 2. (Target land you control becomes a 0/0 creature with haste that's still a land. Put two +1/+1 counters on it. When " +
                "it dies or is exiled, return it to the battlefield tapped.)\nToph's power is equal to the number of +1/+1 counters on lands you control.", "*", "3"),
            Card("Topiary Lecturer", "{2}{G}", "Creature — Elf Druid",
                "Increment (Whenever you cast a spell, if the amount of mana you spent is greater than this creature's power or toughness, put a +1/+1 counter on " +
                "this creature.)\n{T}: Add an amount of {G} equal to this creature's power.", "1", "2"),
            Card("Topiary Stomper", "{1}{G}{G}", "Creature — Plant Dinosaur",
                "Vigilance (Attacking doesn't cause this creature to tap.)\nWhen this creature enters, search your library for a basic land card, put it onto the " +
                "battlefield tapped, then shuffle.\nThis creature can't attack or block unless you control seven or more lands.", "4", "4"),
            Card("Torbran, Thane of Red Fell", "{1}{R}{R}{R}", "Legendary Creature — Dwarf Noble",
                "If a red source you control would deal damage to an opponent or a permanent an opponent controls, it deals that much damage plus 2 instead.", "2", "4"),
            Card("Torment of Hailfire", "{X}{B}{B}", "Sorcery",
                "Repeat the following process X times. Each opponent loses 3 life unless that player sacrifices a nonland permanent of their choice or discards a " +
                "card."),
            Card("Torment of Scarabs", "{3}{B}", "Enchantment — Aura Curse",
                "Enchant player\nAt the beginning of enchanted player's upkeep, that player loses 3 life unless they sacrifice a nonland permanent of their choice " +
                "or discard a card."),
            Card("Torpor Orb", "{2}", "Artifact",
                "Creatures entering don't cause abilities to trigger."),
            Card("Torrential Gearhulk", "{4}{U}{U}", "Artifact Creature — Construct",
                "Flash\nWhen this creature enters, you may cast target instant card from your graveyard without paying its mana cost. If that spell would be put " +
                "into your graveyard, exile it instead.", "5", "6"),
            Card("Town Greeter", "{1}{G}", "Creature — Human Citizen",
                "When this creature enters, mill four cards. You may put a land card from among them into your hand. If you put a Town card into your hand " +
                "this way, you gain 2 life. (To mill four cards, a player puts the top four cards of their library into their graveyard.)", "1", "1"),
            Card("Toxic Deluge", "{2}{B}", "Sorcery",
                "As an additional cost to cast this spell, pay X life.\nAll creatures get -X/-X until end of turn."),
            Card("Toxrill, the Corrosive", "{5}{B}{B}", "Legendary Creature — Slug Horror",
                "At the beginning of each end step, put a slime counter on each creature you don't control.\nCreatures you don't control get -1/-1 for each slime " +
                "counter on them.\nWhenever a creature you don't control with a slime counter on it dies, create a 1/1 black Slug creature token.\n{U}{B}, " +
                "Sacrifice a Slug: Draw a card.", "7", "7"),
            Card("Tragic Arrogance", "{3}{W}{W}", "Sorcery",
                "For each player, you choose from among the permanents that player controls an artifact, a creature, an enchantment, and a planeswalker. Then each " +
                "player sacrifices all other nonland permanents they control."),
            Card("Tragic Slip", "{B}", "Instant",
                "Target creature gets -1/-1 until end of turn.\nMorbid — That creature gets -13/-13 until end of turn instead if a creature died this turn."),
            Card("Trail of Crumbs", "{1}{G}", "Enchantment",
                "When this enchantment enters, create a Food token. (It's an artifact with \"{2}, {T}, Sacrifice this token: You gain 3 life.\")\nWhenever you " +
                "sacrifice a Food, you may pay {1}. If you do, look at the top two cards of your library. You may reveal a permanent card from among them and put " +
                "it into your hand. Put the rest on the bottom of your library in any order."),
            Card("Trail of Mystery", "{1}{G}", "Enchantment",
                "Whenever a face-down creature you control enters, you may search your library for a basic land card, reveal it, put it into your hand, then " +
                "shuffle.\nWhenever a permanent you control is turned face up, if it's a creature, it gets +2/+2 until end of turn."),
            Card("Trailblazer's Boots", "{2}", "Artifact — Equipment",
                "Equipped creature has nonbasic landwalk. (It can't be blocked as long as defending player controls a nonbasic land.)\nEquip {2}"),
            Card("Training Compound", "", "Land",
                "{T}: Add {C}.\n{T}: Add {R} or {G}. Activate only if this land entered this turn or if you control a basic land."),
            Card("Training Grounds", "{U}", "Enchantment",
                "Activated abilities of creatures you control cost {2} less to activate. This effect can't reduce the mana in that cost to less than one mana."),
            Card("Transit Mage", "{2}{U}", "Creature — Human Wizard",
                "When this creature enters, you may search your library for an artifact card with mana value 4 or 5, reveal it, put it into your hand, then " +
                "shuffle.", "2", "2"),
            Card("Transmogrify", "{3}{R}", "Sorcery",
                "Exile target creature. That creature's controller reveals cards from the top of their library until they reveal a creature card. That player puts " +
                "that card onto the battlefield, then shuffles the rest into their library."),
            Card("Transpose", "{2}{B}", "Instant",
                "Draw a card, then discard a card. You lose 1 life. If this spell was cast from your hand, create a 0/1 black Wizard creature token with " +
                "\"Whenever you cast a noncreature spell, this token deals 1 damage to each opponent.\"\nRebound (If you cast this spell from your hand, exile it " +
                "as it resolves. At the beginning of your next upkeep, you may cast this card from exile without paying its mana cost.)"),
            Card("Travel the Overworld", "{5}{U}{U}", "Sorcery",
                "Affinity for Towns (This spell costs {1} less to cast for each Town you control.)\nDraw four cards."),
            Card("Traverse the Outlands", "{4}{G}", "Sorcery",
                "Search your library for up to X basic land cards, where X is the greatest power among creatures you control. Put those cards onto the battlefield " +
                "tapped, then shuffle."),
            Card("Traxos, Scourge of Kroog", "{4}", "Legendary Artifact Creature — Dragon Construct",
                "Trample\nTraxos enters tapped and doesn't untap during your untap step.\nWhenever you cast a historic spell, untap Traxos. (Artifacts, " +
                "legendaries, and Sagas are historic.)", "7", "7"),
            Card("Trazyn the Infinite", "{4}{B}{B}", "Legendary Artifact Creature — Necron",
                "Deathtouch\nPrismatic Gallery — As long as Trazyn is on the battlefield, it has all activated abilities of all artifact cards in your graveyard.", "4", "6"),
            Card("Treasure Cruise", "{7}{U}", "Sorcery",
                "Delve (Each card you exile from your graveyard while casting this spell pays for {1}.)\nDraw three cards."),
            Card("Treasure Nabber", "{2}{R}", "Creature — Goblin Rogue",
                "Whenever an opponent taps an artifact for mana, gain control of that artifact until the end of your next turn.", "3", "2"),
            Card("Tree of Perdition", "{3}{B}", "Creature — Plant",
                "Defender\n{T}: Exchange target opponent's life total with this creature's toughness.", "0", "13"),
            Card("Tree of Redemption", "{3}{G}", "Creature — Plant",
                "Defender\n{T}: Exchange your life total with this creature's toughness.", "0", "13"),
            Card("Trenzalore Clocktower", "", "Legendary Land",
                "{T}: Add {U}. Put a time counter on Trenzalore Clocktower.\n{1}{U}, {T}, Remove twelve time counters from Trenzalore Clocktower and exile it: " +
                "Shuffle your graveyard and hand into your library, then draw seven cards. Activate only if you control a Time Lord."),
            Card("Trespasser's Curse", "{1}{B}", "Enchantment — Aura Curse",
                "Enchant player\nWhenever a creature enchanted player controls enters, that player loses 1 life and you gain 1 life."),
            Card("Tribute to the World Tree", "{G}{G}{G}", "Enchantment",
                "Whenever a creature you control enters, draw a card if its power is 3 or greater. Otherwise, put two +1/+1 counters on it."),
            Card("Trickster's Elk", "{2}{G}", "Enchantment Creature — Elk",
                "Bestow {1}{G} (If you cast this card for its bestow cost, it's an Aura spell with enchant creature. It becomes a creature again if it's not " +
                "attached.)\nEnchanted creature loses all abilities and is a green Elk creature with base power and toughness 3/3.", "3", "3"),
            Card("Triumphant Adventurer", "{W}{B}", "Creature — Human Knight",
                "Deathtouch\nDuring your turn, this creature has first strike.\nWhenever this creature attacks, venture into the dungeon. (Enter the first room or " +
                "advance to the next room.)", "1", "1"),
            Card("Troll of Khazad-dûm", "{5}{B}", "Creature — Troll",
                "This creature can't be blocked except by three or more creatures.\nSwampcycling {1} ({1}, Discard this card: Search your library for a Swamp " +
                "card, reveal it, put it into your hand, then shuffle.)", "6", "5"),
            Card("Tromell, Seymour's Butler", "{2}{G}", "Legendary Creature — Elf Advisor",
                "Each other nontoken creature you control enters with an additional +1/+1 counter on it.\n{1}, {T}: Proliferate X times, where X is the number of " +
                "nontoken creatures you control that entered this turn. (To proliferate, choose any number of permanents and/or players, then give each another " +
                "counter of each kind already there.)", "2", "3"),
            Card("Troop of Ponies", "{2}", "Creature — Horse",
                "{2}, {T}, Sacrifice this creature: Search your library for up to two basic land cards, reveal them, put one onto the battlefield tapped and the " +
                "other into your hand, then shuffle.", "2", "1"),
            Card("Trouble in Pairs", "{2}{W}{W}", "Enchantment",
                "If an opponent would begin an extra turn, that player skips that turn instead.\nWhenever an opponent attacks you with two or more creatures, " +
                "draws their second card each turn, or casts their second spell each turn, you draw a card."),
            Card("Troyan, Gutsy Explorer", "{1}{G}{U}", "Legendary Creature — Vedalken Scout",
                "{T}: Add {G}{U}. Spend this mana only to cast spells with mana value 5 or greater or spells with {X} in their mana costs.\n{U}, {T}: Draw a card, " +
                "then discard a card.", "1", "3"),
            Card("Trumpeting Gnarr", "{1}{G}{U}", "Creature — Beast",
                "Mutate {3}{G/U}{G/U} (If you cast this spell for its mutate cost, put it over or under target non-Human creature you own. They mutate into the " +
                "creature on top plus all abilities from under it.)\nWhenever this creature mutates, create a 3/3 green Beast creature token.", "3", "3"),
            Card("Turn to Frog", "{1}{U}", "Instant",
                "Until end of turn, target creature loses all abilities and becomes a blue Frog with base power and toughness 1/1."),
            Card("Turtleshell Changeling", "{3}{U}", "Creature — Shapeshifter",
                "Changeling (This card is every creature type.)\n{1}{U}: Switch this creature's power and toughness until end of turn.", "1", "4"),
            Card("Twenty-Toed Toad", "{3}{U}", "Creature — Frog Wizard",
                "Your maximum hand size is twenty.\nWhenever you attack with two or more creatures, put a +1/+1 counter on this creature and draw a " +
                "card.\nWhenever this creature attacks, you win the game if there are twenty or more counters on it or you have twenty or more cards in hand.", "3", "3"),
            Card("Twinferno", "{1}{R}", "Instant",
                "Choose one —\n• When you cast your next instant or sorcery spell this turn, copy that spell. You may choose new targets for the copy.\n• Target " +
                "creature you control gains double strike until end of turn. (It deals both first-strike and regular combat damage.)"),
            Card("Twinflame", "{1}{R}", "Sorcery",
                "Strive — This spell costs {2}{R} more to cast for each target beyond the first.\nChoose any number of target creatures you control. For each of " +
                "them, create a token that's a copy of that creature, except it has haste. Exile those tokens at the beginning of the next end step."),
            Card("Twinflame Tyrant", "{3}{R}{R}", "Creature — Dragon",
                "Flying\nIf a source you control would deal damage to an opponent or a permanent an opponent controls, it deals double that damage instead.", "3", "5"),
            Card("Twinning Staff", "{3}", "Artifact",
                "If you would copy a spell one or more times, instead copy it that many times plus an additional time. You may choose new targets for the " +
                "additional copy.\n{7}, {T}: Copy target instant or sorcery spell you control. You may choose new targets for the copy."),
            Card("Twist Reality", "{1}{U}{U}", "Instant",
                "Choose one —\n• Counter target spell.\n• Manifest dread. (Look at the top two cards of your library. Put one onto the battlefield face down as a " +
                "2/2 creature and the other into your graveyard. Turn it face up any time for its mana cost if it's a creature card.)"),
            Card("Twisted Sewer-Witch", "{3}{B}{B}", "Creature — Human Warlock",
                "When this creature enters, create a 1/1 black Rat creature token with \"This creature can't block.\" Then for each Rat you control, " +
                "create a Wicked Role token attached to that Rat. (If you control another Role on it, put that one into the graveyard. Enchanted creature " +
                "gets +1/+1. When this token is put into a graveyard, each opponent loses 1 life.)", "3", "4"),
            Card("Twitching Doll", "{1}{G}", "Artifact Creature — Spider Toy",
                "{T}: Add one mana of any color. Put a nest counter on this creature.\n{T}, Sacrifice this creature: Create a 2/2 green Spider creature token with " +
                "reach for each counter on this creature. Activate only as a sorcery.", "2", "2"),
            Card("Two-Headed Giant of Foriys", "{4}{R}", "Creature — Giant",
                "Trample\nThis creature can block an additional creature each combat.", "4", "4"),
            Card("Tyrant Guard", "{X}{2}{G}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nShieldwall — Sacrifice this " +
                "creature: Creatures you control with counters on them gain hexproof and indestructible until end of turn.", "3", "3"),
            Card("Ugin's Insight", "{3}{U}{U}", "Sorcery",
                "Scry X, where X is the greatest mana value among permanents you control, then draw three cards."),
            Card("Ugin's Mastery", "{4}", "Enchantment",
                "Whenever you cast a colorless creature spell, manifest the top card of your library. (Put it onto the battlefield face down as a 2/2 creature. " +
                "Turn it face up any time for its mana cost if it's a creature card.)\nWhenever you attack with creatures with total power 6 or greater, you may " +
                "turn a face-down creature you control face up."),
            Card("Ugin, the Ineffable", "{6}", "Legendary Planeswalker — Ugin",
                "Colorless spells you cast cost {2} less to cast.\n+1: Exile the top card of your library face down and look at it. Create a 2/2 colorless Spirit " +
                "creature token. When that token leaves the battlefield, put the exiled card into your hand.\n−3: Destroy target permanent that's one or more " +
                "colors.", loyalty: 4),
            Card("Ukkima, Stalking Shadow", "{1}{U}{B}", "Legendary Creature — Whale Wolf",
                "Partner with Cazur, Ruthless Stalker (When this creature enters, target player may put Cazur into their hand from their library, then " +
                "shuffle.)\nUkkima can't be blocked.\nWhen Ukkima leaves the battlefield, it deals X damage to target player and you gain X life, where X is its " +
                "power.", "2", "2"),
            Card("Ulamog's Dreadsire", "{10}", "Creature — Eldrazi",
                "Vigilance\nWard—Sacrifice a permanent with mana value 1 or greater.\n{T}: Create a 10/10 colorless Eldrazi creature token.", "10", "10"),
            Card("Ulamog, the Defiler", "{10}", "Legendary Creature — Eldrazi",
                "When you cast this spell, target opponent exiles the top half of their library, rounded up.\nWard—Sacrifice two permanents.\nUlamog enters with a " +
                "number of +1/+1 counters on it equal to the greatest mana value among cards in exile.\nUlamog has annihilator X, where X is the number of +1/+1 " +
                "counters on it.", "7", "7"),
            Card("Ulamog, the Infinite Gyre", "{11}", "Legendary Creature — Eldrazi",
                "When you cast this spell, destroy target permanent.\nIndestructible\nAnnihilator 4 (Whenever this creature attacks, defending player " +
                "sacrifices four permanents of their choice.)\nWhen Ulamog is put into a graveyard from anywhere, its owner shuffles their graveyard into " +
                "their library.", "10", "10"),
            Card("Ultimate Green Goblin", "{1}{B/R}{B/R}", "Legendary Creature — Goblin Villain",
                "At the beginning of your upkeep, discard a card, then create a Treasure token.\nMayhem {2}{B/R} (You may cast this card from your graveyard for " +
                "{2}{B/R} if you discarded it this turn. Timing rules still apply.)", "5", "4"),
            Card("Ultimate Magic: Holy", "{2}{W}", "Instant",
                "Permanents you control gain indestructible until end of turn. If this spell was cast from exile, prevent all damage that would be dealt to you " +
                "this turn.\nForetell {2}{W} (During your turn, you may pay {2} and exile this card from your hand face down. Cast it on a later turn for its " +
                "foretell cost.)"),
            Card("Ultramarines Honour Guard", "{3}{W}", "Creature — Astartes Warrior",
                "Squad {2} (As an additional cost to cast this spell, you may pay {2} any number of times. When this creature enters, create that many tokens that " +
                "are copies of it.)\nOther creatures you control get +1/+1.", "2", "2"),
            Card("Ultron, Artificial Malevolence", "{3}", "Legendary Artifact Creature — Robot Villain",
                "Whenever another nontoken artifact you control enters, you may pay {2}. If you do, create a token that's a copy of it. If the token isn't a " +
                "creature, it becomes a 2/2 Robot Villain creature in addition to its other types.", "2", "4"),
            Card("Ultron, Unlimited", "{1}{U}{B}", "Legendary Artifact Creature — Robot Villain",
                "Flying\nWhenever Ultron attacks, he connives. (Draw a card, then discard a card. If you discarded a nonland card, put a +1/+1 counter on this " +
                "creature.)\nWhenever a creature you control connives, you may pay {1}. If you do, create a 2/2 colorless Robot Villain artifact creature token.", "2", "2"),
            Card("Umbra Mystic", "{2}{W}", "Creature — Human Wizard",
                "Auras attached to permanents you control have umbra armor. (If an enchanted permanent you control would be destroyed, instead remove all damage " +
                "from it and destroy an Aura attached to it.)", "2", "2"),
            Card("Umbral Mantle", "{3}", "Artifact — Equipment",
                "Equipped creature has \"{3}, {Q}: This creature gets +2/+2 until end of turn.\" ({Q} is the untap symbol.)\nEquip {0}"),
            Card("Umbris, Fear Manifest", "{3}{U}{B}", "Legendary Creature — Nightmare Horror",
                "Umbris gets +1/+1 for each card your opponents own in exile.\nWhenever Umbris or another Nightmare or Horror you control enters, target opponent " +
                "exiles cards from the top of their library until they exile a land card.", "1", "1"),
            Card("Umori, the Collector", "{2}{B/G}{B/G}", "Legendary Creature — Ooze",
                "Companion — Each nonland card in your starting deck shares a card type. (If this card is your chosen companion, you may put it into your hand " +
                "from outside the game for {3} as a sorcery.)\nAs Umori enters, choose a card type.\nSpells you cast of the chosen type cost {1} less to cast.", "4", "5"),
            Card("Unbounded Potential", "{1}{W}", "Instant",
                "Choose one —\n• Put a +1/+1 counter on each of up to two target creatures.\n• Proliferate. (Choose any number of permanents and/or players, then " +
                "give each another counter of each kind already there.)\nEntwine {3}{W} (Choose both if you pay the entwine cost.)"),
            Card("Unbreakable Formation", "{2}{W}", "Instant",
                "Creatures you control gain indestructible until end of turn.\nAddendum — If you cast this spell during your main phase, put a +1/+1 counter on " +
                "each of those creatures and they gain vigilance until end of turn."),
            Card("Unbreathing Horde", "{2}{B}", "Creature — Zombie",
                "This creature enters with a +1/+1 counter on it for each other Zombie you control and each Zombie card in your graveyard.\nIf this creature would " +
                "be dealt damage, prevent that damage and remove a +1/+1 counter from it.", "0", "0"),
            Card("Unbury", "{1}{B}", "Instant",
                "Choose one —\n• Return target creature card from your graveyard to your hand.\n• Return two target creature cards that share a creature type from " +
                "your graveyard to your hand."),
            Card("Unctus, Grand Metatect", "{1}{U}{U}", "Legendary Artifact Creature — Phyrexian Vedalken",
                "Other blue creatures you control have \"Whenever this creature becomes tapped, draw a card, then discard a card.\"\nOther artifact creatures you " +
                "control get +1/+1.\n{U/P}: Until end of turn, target creature you control becomes a blue artifact in addition to its other colors and types. " +
                "Activate only as a sorcery. ({U/P} can be paid with either {U} or 2 life.)", "2", "4"),
            Card("Under the Skin", "{2}{G}", "Sorcery",
                "Manifest dread. (Look at the top two cards of your library. Put one onto the battlefield face down as a 2/2 creature and the other into your " +
                "graveyard. Turn it face up any time for its mana cost if it's a creature card.)\nYou may return a permanent card from your graveyard to your hand."),
            Card("Undergrowth Champion", "{1}{G}{G}", "Creature — Elemental",
                "If damage would be dealt to this creature while it has a +1/+1 counter on it, prevent that damage and remove a +1/+1 counter from this " +
                "creature.\nLandfall — Whenever a land you control enters, put a +1/+1 counter on this creature.", "2", "2"),
            Card("Underrealm Lich", "{3}{B}{G}", "Creature — Zombie Elf Shaman",
                "If you would draw a card, instead look at the top three cards of your library, then put one into your hand and the rest into your graveyard.\nPay " +
                "4 life: This creature gains indestructible until end of turn. Tap it.", "4", "3"),
            Card("Underworld Breach", "{1}{R}", "Enchantment",
                "Each nonland card in your graveyard has escape. The escape cost is equal to the card's mana cost plus exile three other cards from your graveyard. " +
                "(You may cast cards from your graveyard for their escape cost.)\nAt the beginning of the end step, sacrifice this enchantment."),
            Card("Unending Whisper", "{U}", "Sorcery",
                "Draw a card.\nHarmonize {5}{U} (You may cast this card from your graveyard for its harmonize cost. You may tap a creature you control to reduce " +
                "that cost by {X}, where X is its power. Then exile this spell.)"),
            Card("Unholy Heat", "{R}", "Instant",
                "Unholy Heat deals 2 damage to target creature or planeswalker.\nDelirium — Unholy Heat deals 6 damage instead if there are four or more card " +
                "types among cards in your graveyard."),
            Card("Unlicensed Hearse", "{2}", "Artifact — Vehicle",
                "{T}: Exile up to two target cards from a single graveyard.\nUnlicensed Hearse's power and toughness are each equal to the number of cards exiled " +
                "with it.\nCrew 2", "*", "*"),
            Card("Unnatural Growth", "{1}{G}{G}{G}{G}", "Enchantment",
                "At the beginning of each combat, double the power and toughness of each creature you control until end of turn."),
            Card("Unquenchable Fury", "{2}{R}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature has \"Whenever this creature attacks, it deals X damage to defending player, where X is the number of cards " +
                "in their hand.\"\nWhen this Aura is put into your graveyard from the battlefield, return it to your hand."),
            Card("Unstable Amulet", "{1}{R}", "Artifact",
                "When this artifact enters, you get {E}{E} (two energy counters).\nWhenever you cast a spell from anywhere other than your hand, this artifact " +
                "deals 1 damage to each opponent.\n{T}, Pay {E}{E}: Exile the top card of your library. You may play it until you exile another card with this " +
                "artifact."),
            Card("Unsubstantiate", "{1}{U}", "Instant",
                "Return target spell or creature to its owner's hand."),
            Card("Untimely Malfunction", "{1}{R}", "Instant",
                "Choose one —\n• Destroy target artifact.\n• Change the target of target spell or ability with a single target.\n• One or two target creatures " +
                "can't block this turn."),
            Card("Unwanted Remake", "{W}", "Instant",
                "Destroy target creature. Its controller manifests dread. (That player looks at the top two cards of their library, then puts one onto the " +
                "battlefield face down as a 2/2 creature and the other into their graveyard. If it's a creature card, it can be turned face up any time for its " +
                "mana cost.)"),
            Card("Unwinding Clock", "{4}", "Artifact",
                "Untap all artifacts you control during each other player's untap step."),
            Card("Urborg, Tomb of Yawgmoth", "", "Legendary Land",
                "Each land is a Swamp in addition to its other land types."),
            Card("Urza's Bauble", "{0}", "Artifact",
                "{T}, Sacrifice this artifact: Look at a card at random in target player's hand. You draw a card at the beginning of the next turn's upkeep."),
            Card("Urza's Command", "{2}{U}{U}", "Instant",
                "Choose two —\n• Creatures you don't control get -2/-0 until end of turn.\n• Create a tapped Powerstone token.\n• Create a tapped 0/0 colorless " +
                "Construct artifact creature token with \"This token gets +1/+1 for each artifact you control.\"\n• Scry 1, then draw a card."),
            Card("Urza's Mine", "", "Land — Urza's Mine",
                "{T}: Add {C}. If you control an Urza's Power-Plant and an Urza's Tower, add {C}{C} instead."),
            Card("Urza's Power Plant", "", "Land — Urza's Power-Plant",
                "{T}: Add {C}. If you control an Urza's Mine and an Urza's Tower, add {C}{C} instead."),
            Card("Urza's Saga", "", "Enchantment Land — Urza's Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — This Saga gains \"{T}: Add {C}.\"\nII — This Saga " +
                "gains \"{2}, {T}: Create a 0/0 colorless Construct artifact creature token with 'This token gets +1/+1 for each artifact you control.'\"\nIII — " +
                "Search your library for an artifact card with mana cost {0} or {1}, put it onto the battlefield, then shuffle."),
            Card("Urza's Tower", "", "Land — Urza's Tower",
                "{T}: Add {C}. If you control an Urza's Mine and an Urza's Power-Plant, add {C}{C}{C} instead."),
            Card("Urza, Chief Artificer", "{3}{W}{U}{B}", "Legendary Creature — Human Artificer",
                "Affinity for artifact creatures (This spell costs {1} less to cast for each artifact creature you control.)\nArtifact creatures you control have " +
                "menace.\nAt the beginning of your end step, create a 0/0 colorless Construct artifact creature token with \"This token gets +1/+1 for each " +
                "artifact you control.\"", "4", "5"),
            Card("Urza, Lord High Artificer", "{2}{U}{U}", "Legendary Creature — Human Artificer",
                "When Urza enters, create a 0/0 colorless Construct artifact creature token with \"This token gets +1/+1 for each artifact you control.\"\nTap an " +
                "untapped artifact you control: Add {U}.\n{5}: Shuffle your library, then exile the top card. Until end of turn, you may play that card without " +
                "paying its mana cost.", "1", "4"),
            Card("Urza, Lord Protector", "{1}{W}{U}", "Legendary Creature — Human Artificer",
                "Artifact, instant, and sorcery spells you cast cost {1} less to cast.\n{7}: If you both own and control Urza, Lord Protector and an artifact " +
                "named The Mightstone and Weakstone, exile them, then meld them into Urza, Planeswalker. Activate only as a sorcery.", "2", "4"),
            Card("Uthros Psionicist", "{2}{U}", "Creature — Jellyfish Scientist",
                "The second spell you cast each turn costs {2} less to cast.", "2", "4"),
            Card("Uthros Research Craft", "{2}{U}", "Artifact — Spacecraft",
                "Station (Tap another creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a sorcery. It's an " +
                "artifact creature at 12+.)\n3+ | Whenever you cast an artifact spell, draw a card. Put a charge counter on this Spacecraft.\n12+ | " +
                "Flying\nThis Spacecraft gets +1/+0 for each artifact you control.", "0", "8"),
            Card("Uthros, Titanic Godcore", "", "Land — Planet",
                "This land enters tapped.\n{T}: Add {U}.\nStation (Tap another creature you control: Put charge counters equal to its power on this Planet. " +
                "Station only as a sorcery.)\n12+ | {U}, {T}: Add {U} for each artifact you control."),
            Card("Utopia Sprawl", "{G}", "Enchantment — Aura",
                "Enchant Forest\nAs this Aura enters, choose a color.\nWhenever enchanted Forest is tapped for mana, its controller adds an additional one mana of " +
                "the chosen color."),
            Card("Valakut Exploration", "{2}{R}", "Enchantment",
                "Landfall — Whenever a land you control enters, exile the top card of your library. You may play that card for as long as it remains exiled.\nAt " +
                "the beginning of your end step, if there are cards exiled with this enchantment, put them into their owner's graveyard, then this enchantment " +
                "deals that much damage to each opponent."),
            Card("Valakut, the Molten Pinnacle", "", "Land",
                "This land enters tapped.\nWhenever a Mountain you control enters, if you control at least five other Mountains, you may have this land deal " +
                "3 damage to any target.\n{T}: Add {R}."),
            Card("Valgavoth's Onslaught", "{X}{X}{G}", "Sorcery",
                "Manifest dread X times, then put X +1/+1 counters on each of those creatures. (To manifest dread, look at the top two cards of your library, then " +
                "put one onto the battlefield face down as a 2/2 creature and the other into your graveyard. Turn it face up any time for its mana cost if it's a " +
                "creature card.)"),
            Card("Valgavoth, Harrower of Souls", "{2}{B}{R}", "Legendary Creature — Elder Demon",
                "Flying\nWard—Pay 2 life.\nWhenever an opponent loses life for the first time during each of their turns, put a +1/+1 counter on Valgavoth " +
                "and draw a card.", "4", "4"),
            Card("Valgavoth, Terror Eater", "{6}{B}{B}{B}", "Legendary Creature — Elder Demon",
                "Flying, lifelink\nWard—Sacrifice three nonland permanents.\nIf a card you didn't control would be put into an opponent's graveyard from anywhere, " +
                "exile it instead.\nDuring your turn, you may play cards exiled with Valgavoth. If you cast a spell this way, pay life equal to its mana value " +
                "rather than pay its mana cost.", "9", "9"),
            Card("Valkyrie's Call", "{3}{W}{W}", "Enchantment",
                "Whenever a nontoken, non-Angel creature you control dies, return that card to the battlefield under its owner's control with a +1/+1 counter on " +
                "it. It has flying and is an Angel in addition to its other types."),
            Card("Valley Floodcaller", "{2}{U}", "Creature — Otter Wizard",
                "Flash\nYou may cast noncreature spells as though they had flash.\nWhenever you cast a noncreature spell, Birds, Frogs, Otters, and Rats you " +
                "control get +1/+1 until end of turn. Untap them.", "2", "2"),
            Card("Valley Rotcaller", "{1}{B}", "Creature — Squirrel Warlock",
                "Menace\nWhenever this creature attacks, each opponent loses X life and you gain X life, where X is the number of other Squirrels, Bats, Lizards, " +
                "and Rats you control.", "1", "3"),
            Card("Valor Made Real", "{W}", "Instant",
                "Target creature can block any number of creatures this turn."),
            Card("Valor's Flagship", "{4}{W}{W}{W}", "Legendary Artifact — Vehicle",
                "Flying, first strike, lifelink\nCrew 3\nCycling {X}{2}{W} ({X}{2}{W}, Discard this card: Draw a card.)\nWhen you cycle this card, create X 1/1 " +
                "colorless Pilot creature tokens with \"This token saddles Mounts and crews Vehicles as though its power were 2 greater.\"", "7", "7"),
            Card("Vanguard Seraph", "{3}{W}", "Creature — Angel Warrior",
                "Flying\nWhenever you gain life for the first time each turn, surveil 1. (Look at the top card of your library. You may put it into your " +
                "graveyard.)", "3", "3"),
            Card("Vanguard Suppressor", "{3}{U}", "Creature — Astartes Warrior",
                "Squad {2} (As an additional cost to cast this spell, you may pay {2} any number of times. When this creature enters, create that many tokens that " +
                "are copies of it.)\nFlying\nSuppressing Fire — Whenever this creature deals combat damage to a player, draw a card.", "3", "2"),
            Card("Vanguard of the Restless", "{2}{W}", "Creature — Spirit Knight",
                "Flying\nSpirits you control get +1/+1 for each time you've cast your commander from the command zone this game.\nWhenever a Spirit you control " +
                "enters, you may pay {2}{W}. If you do, return this card from your graveyard to the battlefield.", "2", "2"),
            Card("Vanille, Cheerful l'Cie", "{3}{G}", "Legendary Creature — Human Cleric",
                "When Vanille enters, mill two cards, then return a permanent card from your graveyard to your hand.\nAt the beginning of your first main phase, " +
                "if you both own and control Vanille and a creature named Fang, Fearless l'Cie, you may pay {3}{B}{G}. If you do, exile them, then meld them into " +
                "Ragnarok, Divine Deliverance.", "3", "2"),
            Card("Vannifar, Evolved Enigma", "{2}{G}{U}", "Legendary Creature — Elf Ooze Wizard",
                "At the beginning of combat on your turn, choose one —\n• Cloak a card from your hand. (Put it onto the battlefield face down as a 2/2 creature " +
                "with ward {2}. Turn it face up any time for its mana cost if it's a creature card.)\n• Put a +1/+1 counter on each colorless creature you control.", "3", "4"),
            Card("Vedalken Humiliator", "{3}{U}", "Creature — Vedalken Wizard",
                "Metalcraft — Whenever this creature attacks, if you control three or more artifacts, creatures your opponents control lose all abilities and have " +
                "base power and toughness 1/1 until end of turn.", "3", "4"),
            Card("Veil of Summer", "{G}", "Instant",
                "Draw a card if an opponent has cast a blue or black spell this turn. Spells you control can't be countered this turn. You and permanents you " +
                "control gain hexproof from blue and from black until end of turn. (You and they can't be the targets of blue or black spells or abilities your " +
                "opponents control.)"),
            Card("Vein Ripper", "{3}{B}{B}{B}", "Creature — Vampire Assassin",
                "Flying\nWard—Sacrifice a creature.\nWhenever a creature dies, target opponent loses 2 life and you gain 2 life.", "6", "5"),
            Card("Velomachus Lorehold", "{5}{R}{W}", "Legendary Creature — Elder Dragon",
                "Flying, vigilance, haste\nWhenever Velomachus Lorehold attacks, look at the top seven cards of your library. You may cast an instant or sorcery " +
                "spell with mana value less than or equal to Velomachus Lorehold's power from among them without paying its mana cost. Put the rest on the bottom " +
                "of your library in a random order.", "5", "5"),
            Card("Vengeful Possession", "{2}{R}", "Sorcery",
                "Gain control of target creature until end of turn. Untap it. It gains haste until end of turn. You may discard a card. If you do, draw a card."),
            Card("Vengeful Warchief", "{4}{B}", "Creature — Orc Warrior",
                "Whenever you lose life for the first time each turn, put a +1/+1 counter on this creature. (Damage causes loss of life.)", "4", "4"),
            Card("Venture Forth", "{3}{G}", "Sorcery",
                "Exile cards from the top of your library until you exile a land card. Put that card onto the battlefield and the rest on the bottom of your " +
                "library in a random order. Exile Venture Forth with three time counters on it.\nSuspend 3—{1}{G}"),
            Card("Verdant Command", "{1}{G}", "Instant",
                "Choose two —\n• Target player creates two tapped 1/1 green Squirrel creature tokens.\n• Counter target loyalty ability of a planeswalker.\n• " +
                "Exile target card from a graveyard.\n• Target player gains 3 life."),
            Card("Verdeloth the Ancient", "{4}{G}{G}", "Legendary Creature — Treefolk",
                "Kicker {X} (You may pay an additional {X} as you cast this spell.)\nSaproling creatures and other Treefolk creatures get +1/+1.\nWhen Verdeloth " +
                "enters, if it was kicked, create X 1/1 green Saproling creature tokens.", "4", "7"),
            Card("Verdurous Gearhulk", "{3}{G}{G}", "Artifact Creature — Construct",
                "Trample\nWhen this creature enters, distribute four +1/+1 counters among any number of target creatures you control.", "4", "4"),
            Card("Verix Bladewing", "{2}{R}{R}", "Legendary Creature — Dragon",
                "Kicker {3} (You may pay an additional {3} as you cast this spell.)\nFlying\nWhen Verix Bladewing enters, if it was kicked, create Karox " +
                "Bladewing, a legendary 4/4 red Dragon creature token with flying.", "4", "4"),
            Card("Veronica, Dissident Scribe", "{2}{R}", "Legendary Creature — Human Artificer Rogue",
                "Menace\nWhenever Veronica attacks, you may discard a card. If you do, draw a card.\nWhenever you discard one or more nonland cards for the first " +
                "time each turn, create a Junk token. (It's an artifact with \"{T}, Sacrifice this token: Exile the top card of your library. You may play that " +
                "card this turn. Activate only as a sorcery.\")", "3", "3"),
            Card("Vesuva", "", "Land",
                "You may have this land enter tapped as a copy of any land on the battlefield."),
            Card("Vesuvan Drifter", "{2}{U}", "Creature — Shapeshifter",
                "Flying\nYou may look at the top card of your library any time.\nAt the beginning of each combat, you may reveal the top card of your library. If " +
                "you reveal a creature card this way, this creature becomes a copy of that card until end of turn, except it has flying.", "2", "4"),
            Card("Vexing Puzzlebox", "{3}", "Artifact",
                "Whenever you roll one or more dice, put a number of charge counters on this artifact equal to the result.\n{T}: Add one mana of any color. Roll a " +
                "d20.\n{T}, Remove 100 charge counters from this artifact: Search your library for an artifact card, put that card onto the battlefield, then " +
                "shuffle."),
            Card("Vexing Shusher", "{R/G}{R/G}", "Creature — Goblin Shaman",
                "This spell can't be countered.\n{R/G}: Target spell can't be countered.", "2", "2"),
            Card("Veyran, Voice of Duality", "{1}{U}{R}", "Legendary Creature — Efreet Wizard",
                "Magecraft — Whenever you cast or copy an instant or sorcery spell, Veyran gets +1/+1 until end of turn.\nIf you casting or copying an instant or " +
                "sorcery spell causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time.", "2", "2"),
            Card("Viconia, Drow Apostate", "{2}{B}", "Legendary Creature — Elf Cleric",
                "At the beginning of your upkeep, if there are four or more creature cards in your graveyard, return a creature card at random from your graveyard " +
                "to your hand.\nChoose a Background (You can have a Background as a second commander.)", "2", "3"),
            Card("Victimize", "{2}{B}", "Sorcery",
                "Choose two target creature cards in your graveyard. Sacrifice a creature. If you do, return the chosen cards to the battlefield tapped."),
            Card("Victor, Valgavoth's Seneschal", "{1}{W}{B}", "Legendary Creature — Human Warlock",
                "Eerie — Whenever an enchantment you control enters and whenever you fully unlock a Room, surveil 2 if this is the first time this ability has " +
                "resolved this turn. If it's the second time, each opponent discards a card. If it's the third time, put a creature card from a graveyard onto the " +
                "battlefield under your control.", "3", "3"),
            Card("Victory Chimes", "{3}", "Artifact",
                "Untap this artifact during each other player's untap step.\n{T}: A player of your choice adds {C}."),
            Card("Vigor", "{3}{G}{G}{G}", "Creature — Elemental Incarnation",
                "Trample\nIf damage would be dealt to another creature you control, prevent that damage. Put a +1/+1 counter on that creature for each 1 damage " +
                "prevented this way.\nWhen Vigor is put into a graveyard from anywhere, shuffle it into its owner's library.", "6", "6"),
            Card("Villainous Hideout", "", "Land",
                "{T}: Add {C}.\n{T}: Add one mana of any color. Spend this mana only to cast a Villain spell or to activate an ability of a Villain source.\n{3}, " +
                "{T}: Target Villain you control connives. Activate only as a sorcery. (Draw a card, then discard a card. If you discarded a nonland card, put a " +
                "+1/+1 counter on that creature.)"),
            Card("Villainous Wealth", "{X}{B}{G}{U}", "Sorcery",
                "Target opponent exiles the top X cards of their library. You may cast any number of spells with mana value X or less from among them without " +
                "paying their mana costs."),
            Card("Viridian Revel", "{1}{G}{G}", "Enchantment",
                "Whenever an artifact is put into an opponent's graveyard from the battlefield, you may draw a card."),
            Card("Virtus the Veiled", "{2}{B}", "Legendary Creature — Azra Assassin",
                "Partner with Gorm the Great (When this creature enters, target player may put Gorm into their hand from their library, then " +
                "shuffle.)\nDeathtouch\nWhenever Virtus deals combat damage to a player, that player loses half their life, rounded up.", "1", "1"),
            Card("Vishgraz, the Doomhive", "{2}{W}{B}{G}", "Legendary Creature — Phyrexian Insect",
                "Menace, toxic 1 (Players dealt combat damage by this creature also get a poison counter.)\nWhen Vishgraz enters, create three 1/1 colorless " +
                "Phyrexian Mite artifact creature tokens with toxic 1 and \"This token can't block.\"\nVishgraz gets +1/+1 for each poison counter your opponents " +
                "have.", "3", "3"),
            Card("Vision of Love", "{1}{R}", "Instant",
                "You may sacrifice an artifact or discard a card. If you do, draw two cards."),
            Card("Visions of Beyond", "{U}", "Instant",
                "Draw a card. If a graveyard has twenty or more cards in it, draw three cards instead."),
            Card("Visions of Phyrexia", "{2}{R}{R}", "Enchantment",
                "At the beginning of your upkeep, exile the top card of your library. You may play that card this turn.\nAt the beginning of your end step, if you " +
                "didn't play a card from exile this turn, create a tapped Powerstone token. (It's an artifact with \"{T}: Add {C}. This mana can't be spent to " +
                "cast a nonartifact spell.\")"),
            Card("Vito, Fanatic of Aclazotz", "{2}{W}{B}", "Legendary Creature — Vampire Demon",
                "Flying\nWhenever you sacrifice another permanent, you gain 2 life if this is the first time this ability has resolved this turn. If it's the " +
                "second time, each opponent loses 2 life. If it's the third time, create a 4/3 white and black Vampire Demon creature token with flying.", "4", "4"),
            Card("Vivi Ornitier", "{1}{U}{R}", "Legendary Creature — Wizard",
                "{0}: Add X mana in any combination of {U} and/or {R}, where X is Vivi Ornitier's power. Activate only during your turn and only once each " +
                "turn.\nWhenever you cast a noncreature spell, put a +1/+1 counter on Vivi Ornitier and it deals 1 damage to each opponent.", "0", "3"),
            Card("Vivi's Persistence", "{1}{R}", "Instant",
                "Create a 0/1 black Wizard creature token with \"Whenever you cast a noncreature spell, this token deals 1 damage to each opponent.\"\nWhenever " +
                "your commander enters or attacks, you may pay {2}. If you do, return this card from your graveyard to your hand."),
            Card("Vivid Crag", "", "Land",
                "This land enters tapped with two charge counters on it.\n{T}: Add {R}.\n{T}, Remove a charge counter from this land: Add one mana of any color."),
            Card("Vivien on the Hunt", "{4}{G}{G}", "Legendary Planeswalker — Vivien",
                "+2: You may sacrifice a creature. If you do, search your library for a creature card with mana value equal to 1 plus the sacrificed " +
                "creature's mana value, put it onto the battlefield, then shuffle.\n+1: Mill five cards, then put any number of creature cards milled this " +
                "way into your hand.\n−1: Create a 4/4 green Rhino Warrior creature token.", loyalty: 4),
            Card("Vivien, Champion of the Wilds", "{2}{G}", "Legendary Planeswalker — Vivien",
                "You may cast creature spells as though they had flash.\n+1: Until your next turn, up to one target creature gains reach and vigilance.\n−2: Look " +
                "at the top three cards of your library. Exile one face down and put the rest on the bottom of your library in any order. For as long as it " +
                "remains exiled, you may cast it if it's a creature spell.", loyalty: 4),
            Card("Vivien, Monsters' Advocate", "{3}{G}{G}", "Legendary Planeswalker — Vivien",
                "You may look at the top card of your library any time.\nYou may cast creature spells from the top of your library.\n+1: Create a 3/3 green Beast " +
                "creature token. Put your choice of a reach counter, a vigilance counter, or a trample counter on it.\n−2: When you next cast a creature spell " +
                "this turn, search your library for a creature card with lesser mana value, put it onto the battlefield, then shuffle.", loyalty: 3),
            Card("Vizkopa Guildmage", "{W}{B}", "Creature — Human Wizard",
                "{1}{W}{B}: Target creature gains lifelink until end of turn.\n{1}{W}{B}: Whenever you gain life this turn, each opponent loses that much life.", "2", "2"),
            Card("Vohar, Vodalian Desecrator", "{U}{B}", "Legendary Creature — Phyrexian Merfolk Wizard",
                "{T}: Draw a card, then discard a card. If you discarded an instant or sorcery card this way, each opponent loses 1 life and you gain 1 " +
                "life.\n{2}, Sacrifice Vohar: You may cast target instant or sorcery card from your graveyard this turn. If that spell would be put into your " +
                "graveyard, exile it instead. Activate only as a sorcery.", "1", "2"),
            Card("Voice of Resurgence", "{G}{W}", "Creature — Elemental",
                "Whenever an opponent casts a spell during your turn and when this creature dies, create a green and white Elemental creature token with \"This " +
                "token's power and toughness are each equal to the number of creatures you control.\"", "2", "2"),
            Card("Voice of Victory", "{1}{W}", "Creature — Human Bard",
                "Mobilize 2 (Whenever this creature attacks, create two tapped and attacking 1/1 red Warrior creature tokens. Sacrifice them at the beginning of " +
                "the next end step.)\nYour opponents can't cast spells during your turn.", "1", "3"),
            Card("Void Winnower", "{9}", "Creature — Eldrazi",
                "Your opponents can't cast spells with even mana values. (Zero is even.)\nYour opponents can't block with creatures with even mana values.", "11", "9"),
            Card("Volcanic Salvo", "{10}{R}{R}", "Sorcery",
                "This spell costs {X} less to cast, where X is the total power of creatures you control.\nVolcanic Salvo deals 6 damage to each of up to two " +
                "target creatures and/or planeswalkers."),
            Card("Volo, Guide to Monsters", "{2}{G}{U}", "Legendary Creature — Human Wizard",
                "Whenever you cast a creature spell that doesn't share a creature type with a creature you control or a creature card in your graveyard, " +
                "copy that spell. (A copy of a creature spell becomes a token.)", "3", "2"),
            Card("Vona's Hunger", "{2}{B}", "Instant",
                "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)\nEach opponent sacrifices a creature of " +
                "their choice. If you have the city's blessing, instead each opponent sacrifices half the creatures they control of their choice, rounded up."),
            Card("Voracious Bibliophile", "{3}{U}", "Creature — Dragon",
                "Flying, vigilance\nWhenever you cast a spell with one or more targets, draw that many cards.", "3", "3"),
            Card("Voracious Fell Beast", "{4}{B}{B}", "Creature — Drake Beast",
                "Flying\nWhen this creature enters, each opponent sacrifices a creature of their choice. Create a Food token for each creature sacrificed this " +
                "way. (It's an artifact with \"{2}, {T}, Sacrifice this token: You gain 3 life.\")", "4", "4"),
            Card("Vorinclex, Monstrous Raider", "{4}{G}{G}", "Legendary Creature — Phyrexian Praetor",
                "Trample, haste\nIf you would put one or more counters on a permanent or player, put twice that many of each of those kinds of counters on " +
                "that permanent or player instead.\nIf an opponent would put one or more counters on a permanent or player, they put half that many of each " +
                "of those kinds of counters on that permanent or player instead, rounded down.", "6", "6"),
            Card("Vorinclex, Voice of Hunger", "{6}{G}{G}", "Legendary Creature — Phyrexian Praetor",
                "Trample\nWhenever you tap a land for mana, add one mana of any type that land produced.\nWhenever an opponent taps a land for mana, that " +
                "land doesn't untap during its controller's next untap step.", "7", "6"),
            Card("Vraska, Betrayal's Sting", "{4}{B}{B/P}", "Legendary Planeswalker — Vraska",
                "Compleated ({B/P} can be paid with {B} or 2 life. If life was paid, this planeswalker enters with two fewer loyalty counters.)\n0: You draw a " +
                "card and lose 1 life. Proliferate.\n−2: Target creature becomes a Treasure artifact with \"{T}, Sacrifice this artifact: Add one mana of any " +
                "color\" and loses all other card types and abilities.\n−9: If target player has fewer than nine poison counters, they get a number of poison " +
                "counters equal to the difference.", loyalty: 6),
            Card("Vraska, Relic Seeker", "{4}{B}{G}", "Legendary Planeswalker — Vraska",
                "+2: Create a 2/2 black Pirate creature token with menace.\n−3: Destroy target artifact, creature, or enchantment. Create a Treasure token. (It's " +
                "an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")\n−10: Target player's life total becomes 1.", loyalty: 6),
            Card("Vraska, the Silencer", "{1}{B}{G}", "Legendary Creature — Gorgon Assassin",
                "Deathtouch\nWhenever a nontoken creature an opponent controls dies, you may pay {1}. If you do, return that card to the battlefield tapped under " +
                "your control. It's a Treasure artifact with \"{T}, Sacrifice this artifact: Add one mana of any color,\" and it loses all other card types.", "3", "3"),
            Card("Wake the Dragon", "{4}{B}{R}", "Sorcery",
                "Create a 6/6 black and red Dragon creature token with flying, menace, and \"Whenever this token deals combat damage to a player, gain control of " +
                "target artifact that player controls.\"\nFlashback {6}{B}{R} (You may cast this card from your graveyard for its flashback cost. Then exile it.)"),
            Card("Wake the Past", "{5}{R}{W}", "Sorcery",
                "Return all artifact cards from your graveyard to the battlefield. They gain haste until end of turn."),
            Card("Walking Ballista", "{X}{X}", "Artifact Creature — Construct",
                "This creature enters with X +1/+1 counters on it.\n{4}: Put a +1/+1 counter on this creature.\nRemove a +1/+1 counter from this creature: It" +
                " deals 1 damage to any target.", "0", "0"),
            Card("Wall of Glare", "{1}{W}", "Creature — Wall",
                "Defender (This creature can't attack.)\nThis creature can block any number of creatures.", "0", "5"),
            Card("Wall of Reverence", "{3}{W}", "Creature — Spirit Wall",
                "Defender, flying\nAt the beginning of your end step, you may gain life equal to the power of target creature you control.", "1", "6"),
            Card("Wall of Roots", "{1}{G}", "Creature — Plant Wall",
                "Defender\nPut a -0/-1 counter on this creature: Add {G}. Activate only once each turn.", "0", "5"),
            Card("Wall of Shards", "{1}{W}", "Snow Creature — Wall",
                "Defender, flying\nCumulative upkeep—An opponent gains 1 life. (At the beginning of your upkeep, put an age counter on this permanent, then " +
                "sacrifice it unless you pay its upkeep cost for each age counter on it.)", "1", "8"),
            Card("Waltz of Rage", "{3}{R}{R}", "Sorcery",
                "Target creature you control deals damage equal to its power to each other creature. Until end of turn, whenever a creature you control dies, " +
                "exile the top card of your library. You may play it until the end of your next turn."),
            Card("Wand of Orcus", "{2}{B}", "Legendary Artifact — Equipment",
                "Whenever equipped creature attacks or blocks, it and Zombies you control gain deathtouch until end of turn.\nWhenever equipped creature deals " +
                "combat damage to a player, create that many 2/2 black Zombie creature tokens.\nEquip {3}"),
            Card("Wandering Fumarole", "", "Land",
                "This land enters tapped.\n{T}: Add {U} or {R}.\n{2}{U}{R}: Until end of turn, this land becomes a 1/4 blue and red Elemental creature with \"{0}: " +
                "Switch this creature's power and toughness until end of turn.\" It's still a land."),
            Card("War Report", "{3}{W}", "Instant",
                "You gain life equal to the number of creatures on the battlefield plus the number of artifacts on the battlefield."),
            Card("War Room", "", "Land",
                "{T}: Add {C}.\n{3}, {T}, Pay life equal to the number of colors in your commanders' color identity: Draw a card."),
            Card("Ward Sliver", "{4}{W}", "Creature — Sliver",
                "As this creature enters, choose a color.\nAll Slivers have protection from the chosen color.", "2", "2"),
            Card("Warden of the Grove", "{2}{G}", "Creature — Hydra",
                "At the beginning of your end step, put a +1/+1 counter on this creature.\nWhenever another nontoken creature you control enters, it endures X, " +
                "where X is the number of counters on this creature. (Put X +1/+1 counters on the creature that entered or create an X/X white Spirit creature " +
                "token.)", "2", "2"),
            Card("Warkite Marauder", "{1}{U}", "Creature — Human Pirate",
                "Flying\nWhenever this creature attacks, target creature defending player controls loses all abilities and has base power and toughness 0/1 until " +
                "end of turn.", "2", "1"),
            Card("Warstorm Surge", "{5}{R}", "Enchantment",
                "Whenever a creature you control enters, it deals damage equal to its power to any target."),
            Card("Wash Away", "{U}", "Instant",
                "Cleave {1}{U}{U} (You may cast this spell for its cleave cost. If you do, remove the words in square brackets.)\nCounter target spell [that " +
                "wasn't cast from its owner's hand]."),
            Card("Wash Out", "{3}{U}", "Sorcery",
                "Return all permanents of the color of your choice to their owners' hands."),
            Card("Wasteland Raider", "{2}{B}{B}", "Creature — Human Mercenary",
                "Squad {2} (As an additional cost to cast this spell, you may pay {2} any number of times. When this creature enters, create that many tokens that " +
                "are copies of it.)\nWhen this creature enters, each player sacrifices a creature of their choice.", "4", "3"),
            Card("Wastescape Battlemage", "{1}{C}", "Creature — Eldrazi Wizard",
                "Kicker {G} and/or {1}{U}\nWhen you cast this spell, if it was kicked with its {G} kicker, exile target artifact or enchantment an " +
                "opponent controls.\nWhen you cast this spell, if it was kicked with its {1}{U} kicker, return target creature an opponent controls to its " +
                "owner's hand.", "2", "2"),
            Card("Watcher in the Web", "{4}{G}", "Creature — Spider",
                "Reach (This creature can block creatures with flying.)\nThis creature can block an additional seven creatures each combat.", "2", "5"),
            Card("Watcher of Hours", "{5}{U}", "Creature — Sphinx",
                "Flying, ward {3}\nWhenever you remove a time counter from this card while it's exiled, surveil 1.\nSuspend 6—{1}{U} (Rather than cast this " +
                "card from your hand, you may pay {1}{U} and exile it with six time counters on it. At the beginning of your upkeep, remove a time counter. " +
                "When the last is removed, you may cast it without paying its mana cost. It has haste.)", "6", "6"),
            Card("Watery Grasp", "{U}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature doesn't untap during its controller's untap step.\nWaterbend {5}: Enchanted creature's owner shuffles it " +
                "into their library. (While paying a waterbend cost, you can tap your artifacts and creatures to help. Each one pays for {1}.)"),
            Card("Wave of Rats", "{3}{B}", "Creature — Rat",
                "Trample\nWhen this creature dies, if it dealt combat damage to a player this turn, return it to the battlefield under its owner's control.\nBlitz " +
                "{4}{B} (If you cast this spell for its blitz cost, it gains haste and \"When this creature dies, draw a card.\" Sacrifice it at the beginning of " +
                "the next end step.)", "4", "2"),
            Card("Wave of Reckoning", "{4}{W}", "Sorcery",
                "Each creature deals damage to itself equal to its power."),
            Card("Wavebreak Hippocamp", "{2}{U}", "Enchantment Creature — Horse Fish",
                "Whenever you cast your first spell during each opponent's turn, draw a card.", "2", "2"),
            Card("Way of the Necromancer", "{1}{B}", "Legendary Enchantment",
                "When Way of the Necromancer enters, empower Jace 2. (Put two loyalty counters on a Jace token you control. If you don't control one, first create " +
                "a blue Jace planeswalker token with \"[−1]: Surveil 1\" and \"[−3]: Draw a card.\")\nWhenever a creature you control dies, put a loyalty counter " +
                "on each planeswalker you control."),
            Card("Way of the Paradox", "{2}{G}", "Legendary Enchantment",
                "When Way of the Paradox enters, empower Jace 5. (Put five loyalty counters on a Jace token you control. If you don't control one, first create a " +
                "blue Jace planeswalker token with \"[−1]: Surveil 1\" and \"[−3]: Draw a card.\")\nWhenever you activate a loyalty ability, you gain 1 life. You " +
                "may play an additional land this turn."),
            Card("Wayward Swordtooth", "{2}{G}", "Creature — Dinosaur",
                "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)\nYou may play an additional land on each of " +
                "your turns.\nThis creature can't attack or block unless you have the city's blessing.", "5", "5"),
            Card("We Ride at Dawn", "{2}{W}", "Enchantment",
                "Legendary creature spells you cast have convoke. (Your creatures can help cast those spells. Each creature you tap while casting a legendary " +
                "creature spell pays for {1} or one mana of that creature's color.)\nWhenever your commander attacks, create a 1/1 red Mercenary creature token " +
                "with \"{T}: Target creature you control gets +1/+0 until end of turn. Activate only as a sorcery.\""),
            Card("Weapons Vendor", "{3}{W}", "Creature — Human Artificer",
                "When this creature enters, draw a card.\nAt the beginning of combat on your turn, if you control an Equipment, you may pay {1}. When you do, " +
                "attach target Equipment you control to target creature you control.", "2", "2"),
            Card("Weaver of Harmony", "{1}{G}", "Enchantment Creature — Snake Druid",
                "Other enchantment creatures you control get +1/+1.\n{G}, {T}: Copy target activated or triggered ability you control from an enchantment source. " +
                "You may choose new targets for the copy. (Mana abilities can't be targeted.)", "2", "2"),
            Card("Wedding Invitation", "{2}", "Artifact",
                "When this artifact enters, draw a card.\n{T}, Sacrifice this artifact: Target creature can't be blocked this turn. If it's a Vampire, it also " +
                "gains lifelink until end of turn."),
            Card("Wedding Ring", "{2}{W}{W}", "Artifact",
                "When this artifact enters, if it was cast, target opponent creates a token that's a copy of it.\nWhenever an opponent who controls an artifact " +
                "named Wedding Ring draws a card during their turn, you draw a card.\nWhenever an opponent who controls an artifact named Wedding Ring gains life " +
                "during their turn, you gain that much life."),
            Card("Welcome the Dead", "{3}{B}", "Sorcery",
                "Draw two cards, then discard a card and you lose 2 life. Create X tapped 2/2 black Zombie Druid creature tokens, where X is the number of " +
                "cards that were put into your graveyard from your hand or library this turn.\nFlashback {5}{B} (You may cast this card from your " +
                "graveyard for its flashback cost. Then exile it.)"),
            Card("Welcome to Sweettooth", "{1}{G}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Create a 1/1 white Human creature token.\nII — " +
                "Create a Food token.\nIII — Put X +1/+1 counters on target creature you control, where X is one plus the number of Foods you control."),
            Card("Welcoming Vampire", "{2}{W}", "Creature — Vampire",
                "Flying\nWhenever one or more other creatures you control with power 2 or less enter, draw a card. This ability triggers only once each turn.", "2", "3"),
            Card("Well of Lost Dreams", "{4}", "Artifact",
                "Whenever you gain life, you may pay {X}, where X is less than or equal to the amount of life you gained. If you do, draw X cards."),
            Card("Werewolf Pack Leader", "{G}{G}", "Creature — Human Werewolf",
                "Pack tactics — Whenever this creature attacks, if you attacked with creatures with total power 6 or greater this combat, draw a card.\n{3}{G}: " +
                "Until end of turn, this creature has base power and toughness 5/3, gains trample, and is a Werewolf.", "3", "3"),
            Card("What Must Be Done", "{3}{W}{W}", "Sorcery",
                "Choose one —\n• Let the World Burn — Destroy all artifacts and creatures.\n• Release Juno — Return target historic permanent card from " +
                "your graveyard to the battlefield. It enters with two additional +1/+1 counters on it if it's a creature. (Artifacts, legendaries, and " +
                "Sagas are historic.)"),
            Card("Wheel of Fortune", "{2}{R}", "Sorcery",
                "Each player discards their hand, then draws seven cards."),
            Card("Whip of Erebos", "{2}{B}{B}", "Legendary Enchantment Artifact",
                "Creatures you control have lifelink.\n{2}{B}{B}, {T}: Return target creature card from your graveyard to the battlefield. It gains haste. Exile it " +
                "at the beginning of the next end step. If it would leave the battlefield, exile it instead of putting it anywhere else. Activate only as a sorcery."),
            Card("Whispering Madness", "{2}{U}{B}", "Sorcery",
                "Each player discards their hand, then draws cards equal to the greatest number of cards a player discarded this way.\nCipher (Then you may exile " +
                "this spell card encoded on a creature you control. Whenever that creature deals combat damage to a player, its controller may cast a copy of the " +
                "encoded card without paying its mana cost.)"),
            Card("Whispersilk Cloak", "{3}", "Artifact — Equipment",
                "Equipped creature can't be blocked and has shroud. (It can't be the target of spells or abilities.)\nEquip {2}"),
            Card("Whisperwood Elemental", "{3}{G}{G}", "Creature — Elemental",
                "At the beginning of your end step, manifest the top card of your library. (Put it onto the battlefield face down as a 2/2 creature. Turn it face " +
                "up any time for its mana cost if it's a creature card.)\nSacrifice this creature: Until end of turn, face-up nontoken creatures you control gain " +
                "\"When this creature dies, manifest the top card of your library.\"", "4", "4"),
            Card("White Lotus Tile", "{4}", "Artifact",
                "This artifact enters tapped.\n{T}: Add X mana of any one color, where X is the greatest number of creatures you control that have a creature type " +
                "in common."),
            Card("White Mage's Staff", "{1}{W}", "Artifact — Equipment",
                "Job select (When this Equipment enters, create a 1/1 colorless Hero creature token, then attach this to it.)\nEquipped creature gets +1/+1, has " +
                "\"Whenever this creature attacks, you gain 1 life,\" and is a Cleric in addition to its other types.\nEquip {3} ({3}: Attach to target creature " +
                "you control. Equip only as a sorcery.)"),
            Card("White Plume Adventurer", "{2}{W}", "Creature — Orc Cleric",
                "When this creature enters, you take the initiative.\nAt the beginning of each opponent's upkeep, untap a creature you control. If you've " +
                "completed a dungeon, untap all creatures you control instead.", "3", "3"),
            Card("Wibbly-wobbly, Timey-wimey", "{1}{U}", "Sorcery",
                "Time travel. (For each suspended card you own and each permanent you control with a time counter on it, you may add or remove a time " +
                "counter.)\nDraw a card."),
            Card("Wick, the Whorled Mind", "{3}{B}", "Legendary Creature — Rat Warlock",
                "Whenever Wick or another Rat you control enters, create a 1/1 black Snail creature token if you don't control a Snail. Otherwise, put a +1/+1 " +
                "counter on a Snail you control.\n{U}{B}{R}, Sacrifice a Snail: Wick deals damage equal to the sacrificed creature's power to each opponent. Then " +
                "draw cards equal to the sacrificed creature's power.", "2", "4"),
            Card("Widespread Brutality", "{1}{B}{R}{R}", "Sorcery",
                "Amass Zombies 2, then the Army you amassed deals damage equal to its power to each non-Army creature. (To amass Zombies 2, put two +1/+1 " +
                "counters on an Army you control. It's also a Zombie. If you don't control an Army, create a 0/0 black Zombie Army creature token first.)"),
            Card("Wild Growth", "{G}", "Enchantment — Aura",
                "Enchant land\nWhenever enchanted land is tapped for mana, its controller adds an additional {G}."),
            Card("Wild Ride", "{R}", "Sorcery",
                "Target creature gets +3/+0 and gains haste until end of turn.\nHarmonize {4}{R} (You may cast this card from your graveyard for its harmonize " +
                "cost. You may tap a creature you control to reduce that cost by {X}, where X is its power. Then exile this spell.)"),
            Card("Wildborn Preserver", "{1}{G}", "Creature — Elf Archer",
                "Flash (You may cast this spell any time you could cast an instant.)\nReach (This creature can block creatures with flying.)\nWhenever another " +
                "non-Human creature you control enters, you may pay {X}. When you do, put X +1/+1 counters on this creature.", "2", "2"),
            Card("Wildfire Devils", "{3}{R}", "Creature — Devil",
                "When this creature enters and at the beginning of your upkeep, choose a player at random. That player exiles an instant or sorcery card " +
                "from their graveyard. Copy that card. You may cast the copy without paying its mana cost.", "4", "2"),
            Card("Wilhelt, the Rotcleaver", "{2}{U}{B}", "Legendary Creature — Zombie Warrior",
                "Whenever another Zombie you control dies, if it didn't have decayed, create a 2/2 black Zombie creature token with decayed. (It can't block. When " +
                "it attacks, sacrifice it at end of combat.)\nAt the beginning of your end step, you may sacrifice a Zombie. If you do, draw a card.", "3", "3"),
            Card("Will of the Mardu", "{2}{W}", "Instant",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Create a number of 1/1 red Warrior creature tokens " +
                "equal to the number of creatures target player controls.\n• Will of the Mardu deals damage to target creature equal to the number of creatures " +
                "you control."),
            Card("Willbender", "{1}{U}", "Creature — Human Wizard",
                "Morph {1}{U} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph cost.)\nWhen this creature is " +
                "turned face up, change the target of target spell or ability with a single target.", "1", "2"),
            Card("Windborn Muse", "{3}{W}", "Creature — Spirit",
                "Flying\nCreatures can't attack you unless their controller pays {2} for each creature they control that's attacking you.", "2", "3"),
            Card("Windbrisk Heights", "", "Land",
                "Hideaway 4 (When this land enters, look at the top four cards of your library, exile one face down, then put the rest on the bottom in a random " +
                "order.)\nThis land enters tapped.\n{T}: Add {W}.\n{W}, {T}: You may play the exiled card without paying its mana cost if you attacked with three " +
                "or more creatures this turn."),
            Card("Windcrag Siege", "{1}{R}{W}", "Enchantment",
                "As this enchantment enters, choose Mardu or Jeskai.\n• Mardu — If a creature attacking causes a triggered ability of a permanent you " +
                "control to trigger, that ability triggers an additional time.\n• Jeskai — At the beginning of your upkeep, create a 1/1 red Goblin creature " +
                "token. It gains lifelink and haste until end of turn."),
            Card("Windfall", "{2}{U}", "Sorcery",
                "Each player discards their hand, then draws cards equal to the greatest number of cards a player discarded this way."),
            Card("Windgrace's Judgment", "{3}{B}{G}", "Instant",
                "For any number of opponents, destroy target nonland permanent that player controls."),
            Card("Winding Constrictor", "{B}{G}", "Creature — Snake",
                "If one or more counters would be put on an artifact or creature you control, that many plus one of each of those kinds of counters are put " +
                "on that permanent instead.\nIf you would get one or more counters, you get that many plus one of each of those kinds of counters instead.", "2", "3"),
            Card("Winding Way", "{1}{G}", "Sorcery",
                "Choose creature or land. Reveal the top four cards of your library. Put all cards of the chosen type revealed this way into your hand and the " +
                "rest into your graveyard."),
            Card("Winds of Abandon", "{1}{W}", "Sorcery",
                "Exile target creature you don't control. For each creature exiled this way, its controller searches their library for a basic land card. Those " +
                "players put those cards onto the battlefield tapped, then shuffle.\nOverload {4}{W}{W} (You may cast this spell for its overload cost. If you do, " +
                "change \"target\" in its text to \"each.\")"),
            Card("Windswift Slice", "{2}{G}", "Instant",
                "Target creature you control deals damage equal to its power to target creature you don't control. Create a number of 1/1 green Elf Warrior " +
                "creature tokens equal to the amount of excess damage dealt this way."),
            Card("Wingcrafter", "{U}", "Creature — Human Wizard",
                "Soulbond (You may pair this creature with another unpaired creature when either enters. They remain paired for as long as you control both of " +
                "them.)\nAs long as this creature is paired with another creature, both creatures have flying.", "1", "1"),
            Card("Wingmantle Chaplain", "{3}{W}", "Creature — Human Cleric",
                "Defender\nWhen this creature enters, create a 1/1 white Bird creature token with flying for each creature with defender you control.\nWhenever " +
                "another creature you control with defender enters, create a 1/1 white Bird creature token with flying.", "0", "3"),
            Card("Winota, Joiner of Forces", "{2}{R}{W}", "Legendary Creature — Human Warrior",
                "Whenever a non-Human creature you control attacks, look at the top six cards of your library. You may put a Human creature card from among them " +
                "onto the battlefield tapped and attacking. It gains indestructible until end of turn. Put the rest of the cards on the bottom of your library in " +
                "a random order.", "4", "4"),
            Card("Winter Moon", "{2}", "Artifact",
                "Players can't untap more than one nonbasic land during their untap steps."),
            Card("Winter Orb", "{2}", "Artifact",
                "As long as this artifact is untapped, players can't untap more than one land during their untap steps."),
            Card("Winternight Stories", "{2}{U}", "Sorcery",
                "Draw three cards. Then discard two cards unless you discard a creature card.\nHarmonize {4}{U} (You may cast this card from your graveyard for " +
                "its harmonize cost. You may tap a creature you control to reduce that cost by {X}, where X is its power. Then exile this spell.)"),
            Card("Wishclaw Talisman", "{1}{B}", "Artifact",
                "This artifact enters with three wish counters on it.\n{1}, {T}, Remove a wish counter from this artifact: Search your library for a card, put it " +
                "into your hand, then shuffle. An opponent gains control of this artifact. Activate only during your turn."),
            Card("Witch's Clinic", "", "Land",
                "{T}: Add {C}.\n{2}, {T}: Target commander gains lifelink until end of turn."),
            Card("Witch's Cottage", "", "Land — Swamp",
                "({T}: Add {B}.)\nThis land enters tapped unless you control three or more other Swamps.\nWhen this land enters untapped, you may put target " +
                "creature card from your graveyard on top of your library."),
            Card("Witch's Oven", "{1}", "Artifact",
                "{T}, Sacrifice a creature: Create a Food token. If the sacrificed creature's toughness was 4 or greater, create two Food tokens instead. (They're " +
                "artifacts with \"{2}, {T}, Sacrifice this token: You gain 3 life.\")"),
            Card("Witch-king of Angmar", "{3}{B}{B}", "Legendary Creature — Wraith Noble",
                "Flying\nWhenever one or more creatures deal combat damage to you, each opponent sacrifices a creature of their choice that dealt combat damage to " +
                "you this turn. The Ring tempts you.\nDiscard a card: Witch-king of Angmar gains indestructible until end of turn. Tap him.", "5", "3"),
            Card("Witch-king, Bringer of Ruin", "{4}{B}{B}", "Legendary Creature — Wraith Noble",
                "Flying\nWhenever Witch-king attacks, defending player sacrifices a creature with the least power among creatures they control.", "5", "3"),
            Card("Witherbloom, the Balancer", "{6}{B}{G}", "Legendary Creature — Elder Dragon",
                "Affinity for creatures (This spell costs {1} less to cast for each creature you control.)\nFlying, deathtouch\nInstant and sorcery spells you " +
                "cast have affinity for creatures.", "5", "5"),
            Card("Within Range", "{3}{B}", "Enchantment",
                "When this enchantment enters, create two 1/1 red Warrior creature tokens.\nWhenever you attack, each opponent loses life equal to the number of " +
                "creatures attacking them."),
            Card("Wizard Class", "{U}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nYou have no maximum hand size.\n{2}{U}: Level 2\nWhen this Class becomes level 2, draw two " +
                "cards.\n{4}{U}: Level 3\nWhenever you draw a card, put a +1/+1 counter on target creature you control."),
            Card("Wizard's Spellbook", "{5}{U}{U}", "Artifact — Book",
                "{T}: Exile target instant or sorcery card from a graveyard. Roll a d20. Activate only as a sorcery.\n1—9 | Copy that card. You may cast " +
                "the copy.\n10—19 | Copy that card. You may cast the copy by paying {1} rather than paying its mana cost.\n20 | Copy each card exiled with " +
                "this artifact. You may cast any number of the copies without paying their mana costs."),
            Card("Wojek Investigator", "{2}{W}", "Creature — Angel Detective",
                "Flying, vigilance\nAt the beginning of your upkeep, investigate once for each opponent who has more cards in hand than you. (To investigate, " +
                "create a Clue token. It's an artifact with \"{2}, Sacrifice this token: Draw a card.\")", "2", "4"),
            Card("Wolfcaller's Howl", "{3}{G}", "Enchantment",
                "At the beginning of your upkeep, create X 2/2 green Wolf creature tokens, where X is the number of your opponents with four or more cards " +
                "in hand."),
            Card("Wonder", "{3}{U}", "Creature — Incarnation",
                "Flying\nAs long as this card is in your graveyard and you control an Island, creatures you control have flying.", "2", "2"),
            Card("Wondrous Crucible", "{7}", "Artifact",
                "Permanents you control have ward {2}.\nAt the beginning of your end step, mill two cards, then exile a nonland card at random from your " +
                "graveyard. Copy it. You may cast the copy without paying its mana cost. (A copy of a permanent spell becomes a token.)"),
            Card("World at War", "{3}{R}{R}", "Sorcery",
                "After the second main phase this turn, there's an additional combat phase followed by an additional main phase. At the beginning of that combat, " +
                "untap all creatures that attacked this turn.\nRebound (If you cast this spell from your hand, exile it as it resolves. At the beginning of your " +
                "next upkeep, you may cast this card from exile without paying its mana cost.)"),
            Card("Worldfire", "{6}{R}{R}{R}", "Sorcery",
                "Exile all permanents. Exile all cards from all hands and graveyards. Each player's life total becomes 1."),
            Card("Worldly Tutor", "{G}", "Instant",
                "Search your library for a creature card, reveal it, then shuffle and put the card on top."),
            Card("Wrath of God", "{2}{W}{W}", "Sorcery",
                "Destroy all creatures. They can't be regenerated."),
            Card("Wrath of the Skies", "{X}{W}{W}", "Sorcery",
                "You get X {E} (energy counters), then you may pay any amount of {E}. Destroy each artifact, creature, and enchantment with mana value " +
                "less than or equal to the amount of {E} paid this way."),
            Card("Wren's Run Hydra", "{X}{G}", "Creature — Hydra",
                "Reach\nThis creature enters with X +1/+1 counters on it.\nReinforce X—{X}{G}{G} ({X}{G}{G}, Discard this card: Put X +1/+1 counters on target " +
                "creature.)", "0", "0"),
            Card("Wrenn and Realmbreaker", "{1}{G}{G}", "Legendary Planeswalker — Wrenn",
                "Lands you control have \"{T}: Add one mana of any color.\"\n+1: Up to one target land you control becomes a 3/3 Elemental creature with " +
                "vigilance, hexproof, and haste until your next turn. It's still a land.\n−2: Mill three cards. You may put a permanent card from among the milled " +
                "cards into your hand.\n−7: You get an emblem with \"You may play lands and cast permanent spells from your graveyard.\"", loyalty: 4),
            Card("Wrexial, the Risen Deep", "{3}{U}{U}{B}", "Legendary Creature — Kraken",
                "Islandwalk, swampwalk (This creature can't be blocked as long as defending player controls an Island or a Swamp.)\nWhenever Wrexial deals combat " +
                "damage to a player, you may cast target instant or sorcery card from that player's graveyard without paying its mana cost. If that spell would be " +
                "put into a graveyard, exile it instead.", "5", "8"),
            Card("Wrong Turn", "{2}{U}", "Instant",
                "Target opponent gains control of target creature. (If an attacking or blocking creature changes controllers, it's removed from combat.)"),
            Card("Wyll, Blade of Frontiers", "{1}{R}", "Legendary Creature — Human Warlock",
                "If you would roll one or more dice, instead roll that many dice plus one and ignore the lowest roll.\nWhenever you roll one or more dice, put a " +
                "+1/+1 counter on Wyll.\nChoose a Background (You can have a Background as a second commander.)", "1", "1"),
            Card("Xenagos, the Reveler", "{2}{R}{G}", "Legendary Planeswalker — Xenagos",
                "+1: Add X mana in any combination of {R} and/or {G}, where X is the number of creatures you control.\n0: Create a 2/2 red and green Satyr " +
                "creature token with haste.\n−6: Exile the top seven cards of your library. You may put any number of creature and/or land cards from among them " +
                "onto the battlefield.", loyalty: 3),
            Card("Xolatoyac, the Smiling Flood", "{4}{G}{U}", "Legendary Creature — Salamander Serpent",
                "Whenever Xolatoyac enters or attacks, put a flood counter on target land. That land is an Island in addition to its other types for as long as it " +
                "has a flood counter on it.\nAt the beginning of your end step, untap each permanent you control with a counter on it.", "6", "6"),
            Card("Xorn", "{2}{R}", "Creature — Elemental",
                "If you would create one or more Treasure tokens, instead create those tokens plus an additional Treasure token.", "3", "2"),
            Card("Y'shtola Rhul", "{4}{U}{U}", "Legendary Creature — Cat Druid",
                "At the beginning of your end step, exile target creature you control, then return it to the battlefield under its owner's control. Then if it's " +
                "the first end step of the turn, there is an additional end step after this step.", "3", "5"),
            Card("Yarok, the Desecrated", "{2}{B}{G}{U}", "Legendary Creature — Elemental Horror",
                "Deathtouch, lifelink\nIf a permanent entering causes a triggered ability of a permanent you control to trigger, that ability triggers an " +
                "additional time.", "3", "5"),
            Card("Yawgmoth's Will", "{2}{B}", "Sorcery",
                "Until end of turn, you may play lands and cast spells from your graveyard.\nIf a card would be put into your graveyard from anywhere this turn, " +
                "exile that card instead."),
            Card("Yenna, Redtooth Regent", "{2}{G}{W}", "Legendary Creature — Elf Noble",
                "{2}, {T}: Choose target enchantment you control that doesn't have the same name as another permanent you control. Create a token that's a copy of " +
                "it, except it isn't legendary. If the token is an Aura, untap Yenna, then scry 2. Activate only as a sorcery.", "4", "4"),
            Card("Yennett, Cryptic Sovereign", "{2}{W}{U}{B}", "Legendary Creature — Sphinx",
                "Flying, vigilance, menace\nWhenever Yennett attacks, reveal the top card of your library. You may cast it without paying its mana cost if its " +
                "mana value is odd. If you don't cast it, draw a card.", "3", "5"),
            Card("Ygra, Eater of All", "{3}{B}{G}", "Legendary Creature — Elemental Cat",
                "Ward—Sacrifice a Food.\nOther creatures are Food artifacts in addition to their other types and have \"{2}, {T}, Sacrifice this permanent: You " +
                "gain 3 life.\"\nWhenever a Food is put into a graveyard from the battlefield, put two +1/+1 counters on Ygra.", "6", "6"),
            Card("You Come to a River", "{1}{U}", "Instant",
                "Choose one —\n• Fight the Current — Return target nonland permanent to its owner's hand.\n• Find a Crossing — Target creature gets +1/+0 until " +
                "end of turn and can't be blocked this turn."),
            Card("You Find Some Prisoners", "{1}{R}", "Instant",
                "Choose one —\n• Break Their Chains — Destroy target artifact.\n• Interrogate Them — Exile the top three cards of target opponent's library. " +
                "Choose one of them. Until the end of your next turn, you may play that card, and you may spend mana as though it were mana of any color to cast " +
                "it."),
            Card("You Look Upon the Tarrasque", "{4}{G}", "Instant",
                "Choose one —\n• Run and Hide — Prevent all combat damage that would be dealt to you and creatures you control this turn.\n• Gather Your " +
                "Courage — Target creature gets +5/+5 and gains indestructible until end of turn. All creatures your opponents control able to block that " +
                "creature this turn do so."),
            Card("Yuna's Whistle", "{1}{G}{G}", "Instant",
                "Reveal cards from the top of your library until you reveal a creature card. Put that card into your hand and the rest on the bottom of " +
                "your library in a random order. When you reveal a creature card this way, put X +1/+1 counters on target creature you control, where X is " +
                "the mana value of that card."),
            Card("Yuna, Hope of Spira", "{3}{G}{W}", "Legendary Creature — Human Cleric",
                "During your turn, Yuna and enchantment creatures you control have trample, lifelink, and ward {2}.\nAt the beginning of your end step, return up " +
                "to one target enchantment card from your graveyard to the battlefield with a finality counter on it. (If a permanent with a finality counter on " +
                "it would be put into a graveyard from the battlefield, exile it instead.)", "3", "5"),
            Card("Zada, Hedron Grinder", "{3}{R}", "Legendary Creature — Goblin Ally",
                "Whenever you cast an instant or sorcery spell that targets only Zada, copy that spell for each other creature you control that the spell could " +
                "target. Each copy targets a different one of those creatures.", "3", "3"),
            Card("Zaxara, the Exemplary", "{1}{B}{G}{U}", "Legendary Creature — Nightmare Hydra",
                "Deathtouch\n{T}: Add two mana of any one color.\nWhenever you cast a spell with {X} in its mana cost, create a 0/0 green Hydra creature token, " +
                "then put X +1/+1 counters on it.", "2", "3"),
            Card("Zedruu the Greathearted", "{1}{U}{R}{W}", "Legendary Creature — Minotaur Monk",
                "At the beginning of your upkeep, you gain X life and draw X cards, where X is the number of permanents you own that your opponents " +
                "control.\n{U}{R}{W}: Target opponent gains control of target permanent you control.", "2", "4"),
            Card("Zenith Festival", "{X}{R}{R}", "Sorcery",
                "Exile the top X cards of your library. You may play them until the end of your next turn.\nHarmonize {X}{R}{R} (You may cast this card from your " +
                "graveyard for its harmonize cost. You may tap a creature you control to reduce that cost by an amount of generic mana equal to its power. Then " +
                "exile this spell.)"),
            Card("Zero Point Ballad", "{X}{B}", "Sorcery",
                "Destroy all creatures with toughness X or less. You lose X life. If X is 6 or more, return a creature card put into a graveyard this way to the " +
                "battlefield under your control."),
            Card("Zhulodok, Void Gorger", "{5}{C}", "Legendary Creature — Eldrazi",
                "Colorless spells you cast from your hand with mana value 7 or greater have \"Cascade, cascade.\" (When you cast one, exile cards from the top of " +
                "your library until you exile a nonland card that costs less. You may cast it without paying its mana cost. Put the exiled cards on the bottom in " +
                "a random order. Then do it again.)", "7", "4"),
            Card("Zilortha, Strength Incarnate", "{3}{R}{G}", "Legendary Creature — Dinosaur",
                "Trample\nLethal damage dealt to creatures you control is determined by their power rather than their toughness.", "7", "3"),
            Card("Zimone, Mystery Unraveler", "{2}{G}{U}", "Legendary Creature — Human Wizard",
                "Landfall — Whenever a land you control enters, manifest dread if this is the first time this ability has resolved this turn. Otherwise, " +
                "you may turn a permanent you control face up. (To manifest dread, look at the top two cards of your library. Put one onto the battlefield " +
                "face down as a 2/2 creature and the other into your graveyard. Turn it face up any time for its mana cost if it's a creature card.)", "3", "3"),
            Card("Zirda, the Dawnwaker", "{1}{R/W}{R/W}", "Legendary Creature — Elemental Fox",
                "Companion — Each permanent card in your starting deck has an activated ability. (If this card is your chosen companion, you may put it into your " +
                "hand from outside the game for {3} as a sorcery.)\nAbilities you activate that aren't mana abilities cost {2} less to activate. This effect can't " +
                "reduce the mana in that cost to less than one mana.\n{1}, {T}: Target creature can't block this turn.", "3", "3"),
            Card("Zoanthrope", "{X}{U}{R}", "Creature — Tyranid",
                "Ravenous (This creature enters with X +1/+1 counters on it. If X is 5 or more, draw a card when it enters.)\nFlying, ward {2}\nWarp Blast — When " +
                "this creature enters, it deals X damage to any target.", "0", "0"),
            Card("Zodiark, Umbral God", "{B}{B}{B}{B}{B}", "Legendary Creature — God",
                "Indestructible\nWhen Zodiark enters, each player sacrifices half the non-God creatures they control of their choice, rounded down.\nWhenever a " +
                "player sacrifices another creature, put a +1/+1 counter on Zodiark.", "5", "5"),
            Card("Zoetic Cavern", "", "Land",
                "{T}: Add {C}.\nMorph {2} (You may cast this card face down as a 2/2 creature for {3}. Turn it face up any time for its morph cost.)"),
            Card("Zoyowa Lava-Tongue", "{B}{R}", "Legendary Creature — Goblin Warlock",
                "Deathtouch\nAt the beginning of your end step, if you descended this turn, each opponent may discard a card or sacrifice a permanent of " +
                "their choice. Zoyowa deals 3 damage to each opponent who didn't. (You descended if a permanent card was put into your graveyard from " +
                "anywhere.)", "2", "2"),
            Card("Zuko, Firebending Master", "{1}{R}", "Legendary Creature — Human Noble Ally",
                "First strike\nFirebending X, where X is the number of experience counters you have. (Whenever this creature attacks, add X {R}. This mana lasts " +
                "until end of combat.)\nWhenever you cast a spell during combat, you get an experience counter.", "2", "2"),
            Card("Zurgo Stormrender", "{R}{W}{B}", "Legendary Creature — Orc Warrior",
                "Mobilize 1 (Whenever this creature attacks, create a tapped and attacking 1/1 red Warrior creature token. Sacrifice it at the beginning of the " +
                "next end step.)\nWhenever a creature token you control leaves the battlefield, draw a card if it was attacking. Otherwise, each opponent loses 1 " +
                "life.", "3", "3"),
            Card("Zurgo, Thunder's Decree", "{R}{W}{B}", "Legendary Creature — Orc Warrior",
                "Mobilize 2 (Whenever this creature attacks, create two tapped and attacking 1/1 red Warrior creature tokens. Sacrifice them at the beginning of " +
                "the next end step.)\nDuring your end step, Warrior tokens you control have \"This token can't be sacrificed.\"", "2", "4"),
            Card("Éomer, King of Rohan", "{3}{R}{W}", "Legendary Creature — Human Noble",
                "Double strike\nÉomer enters with a +1/+1 counter on it for each other Human you control.\nWhen Éomer enters, target player becomes the monarch. " +
                "Éomer deals damage equal to its power to any target.", "2", "2"),
            Card("Éowyn, Fearless Knight", "{2}{R}{W}", "Legendary Creature — Human Knight",
                "Haste\nWhen Éowyn enters, exile target creature an opponent controls with greater power. Legendary creatures you control gain protection from " +
                "each of that creature's colors until end of turn.", "3", "4"),
            Card("Éowyn, Lady of Rohan", "{2}{W}", "Legendary Creature — Human Noble",
                "At the beginning of combat on your turn, target creature gains your choice of first strike or vigilance until end of turn. If that creature is " +
                "equipped, it gains first strike and vigilance until end of turn instead.\nEquip abilities you activate cost {1} less to activate.", "2", "4"),
            Card("Óin the Brave", "{1}{R}", "Legendary Creature — Dwarf Warrior",
                "Storied (If you control three or more artifacts, legendaries, and/or Sagas, you have an enduring story for the rest of the game.)\nAs long as you " +
                "have an enduring story, Óin gets +1/+0 and has haste.\n{1}, {T}, Discard a card: Draw a card.", "1", "3"),
        }.ToDictionary(c => c.Name);

        public static IEnumerable<string> Names => ByName.Keys;

        public static CardDefinition Real(string name) => ByName[name];

        internal static CardDefinition Card(string name, string cost, string typeLine, string text, string power = null, string toughness = null, int? loyalty = null)
        {
            var card = MockDecks.Card(name, cost, typeLine, text, loyalty: loyalty);
            return power == null ? card : TestCards.WithStats(card, power, toughness);
        }
    }

    /// <summary>Every line of these cards has to be understood. The other tests check that the cards do what they say.</summary>
    public sealed class RealCardsTests
    {
        [TestCaseSource(typeof(RealCards), nameof(RealCards.Names))]
        public void WorksCompletely(string name) => AssertIsFull(RealCards.Real(name));

        [TestCaseSource(typeof(RealTwoFacedCards), nameof(RealTwoFacedCards.Names))]
        public void BothFacesWorkCompletely(string name) => AssertIsFull(RealTwoFacedCards.Real(name));

        private static void AssertIsFull(CardDefinition card)
        {
            var report = DeckCoverageReport.Create("One card", new[] { card }).Cards.Single();
            Assert.That(report.UnimplementedLines, Is.Empty);
            Assert.That(report.Level, Is.EqualTo(CoverageLevel.Full));
        }
    }
}

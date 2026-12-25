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
            Card("About Face", "{R}", "Instant",
                "Switch target creature's power and toughness until end of turn."),
            Card("Academy Manufactor", "{3}", "Artifact Creature — Assembly-Worker",
                "If you would create a Clue, Food, or Treasure token, instead create one of each.", "1", "3"),
            Card("Adeline, Resplendent Cathar", "{1}{W}{W}", "Legendary Creature — Human Knight",
                "Vigilance\nAdeline's power is equal to the number of creatures you control.\nWhenever you attack, for each opponent, create a 1/1 white Human " +
                "creature token that's tapped and attacking that player or a planeswalker they control.", "*", "4"),
            Card("Adrenaline Jockey", "{2}{R}", "Creature — Minotaur Pilot",
                "Whenever a player casts a spell, if it's not their turn, this creature deals 4 damage to them.\nWhenever you activate an exhaust ability, " +
                "put a +1/+1 counter on this creature.", "3", "3"),
            Card("Aetherflux Reservoir", "{4}", "Artifact",
                "Whenever you cast a spell, you gain 1 life for each spell you've cast this turn.\nPay 50 life: This artifact deals 50 damage to any target."),
            Card("Afterburner Expert", "{2}{G}", "Creature — Goblin Artificer",
                "Exhaust — {2}{G}{G}: Put two +1/+1 counters on this creature. (Activate each exhaust ability only once.)\nWhenever you activate an exhaust " +
                "ability, return this card from your graveyard to the battlefield.", "4", "2"),
            Card("Agate Instigator", "{1}{R}", "Creature — Lizard Rogue",
                "Offspring {1}{R} (You may pay an additional {1}{R} as you cast this spell. If you do, when this creature enters, create a 1/1 token copy of " +
                "it.)\nWhenever another creature you control enters, this creature deals 1 damage to each opponent.", "1", "3"),
            Card("Agent of Treachery", "{5}{U}{U}", "Creature — Human Rogue",
                "When this creature enters, gain control of target permanent.\nAt the beginning of your end step, if you control three or more permanents " +
                "you don't own, draw three cards.", "2", "3"),
            Card("Aggravated Assault", "{2}{R}", "Enchantment",
                "{3}{R}{R}: Untap all creatures you control. After this main phase, there is an additional combat phase followed by an additional main phase. " +
                "Activate only as a sorcery."),
            Card("Akroma's Will", "{3}{W}", "Instant",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Creatures you control gain flying, vigilance, and " +
                "double strike until end of turn.\n• Creatures you control gain lifelink, indestructible, and protection from each color until end of turn."),
            Card("Alhammarret's Archive", "{5}", "Legendary Artifact",
                "If you would gain life, you gain twice that much life instead.\nIf you would draw a card except the first one you draw in each of your draw steps, " +
                "draw two cards instead."),
            Card("All Is Dust", "{7}", "Kindred Sorcery — Eldrazi",
                "Each player sacrifices all permanents they control that are one or more colors."),
            Card("Altar of Dementia", "{2}", "Artifact",
                "Sacrifice a creature: Target player mills cards equal to the sacrificed creature's power."),
            Card("Ancestral Vision", "", "Sorcery",
                "Suspend 4—{U} (Rather than cast this card from your hand, pay {U} and exile it with four time counters on it. At the beginning of your upkeep, " +
                "remove a time counter. When the last is removed, you may cast it without paying its mana cost.)\nTarget player draws three cards."),
            Card("Ancient Copper Dragon", "{4}{R}{R}", "Creature — Elder Dragon",
                "Flying\nWhenever this creature deals combat damage to a player, roll a d20. You create a number of Treasure tokens equal to the result.", "6", "5"),
            Card("Ancient Greenwarden", "{4}{G}{G}", "Creature — Elemental",
                "Reach (This creature can block creatures with flying.)\nYou may play lands from your graveyard.\nIf a land entering causes a triggered ability of " +
                "a permanent you control to trigger, that ability triggers an additional time.", "5", "7"),
            Card("Angelic Accord", "{3}{W}", "Enchantment",
                "At the beginning of each end step, if you gained 4 or more life this turn, create a 4/4 white Angel creature token with flying."),
            Card("Angel of Suffering", "{3}{B}{B}", "Creature — Nightmare Angel",
                "Flying\nIf damage would be dealt to you, prevent that damage and mill twice that many cards.", "5", "3"),
            Card("Anger", "{3}{R}", "Creature — Incarnation",
                "Haste\nAs long as this card is in your graveyard and you control a Mountain, creatures you control have haste.", "2", "2"),
            Card("Apex Devastator", "{8}{G}{G}", "Creature — Chimera Hydra",
                "Cascade, cascade, cascade, cascade (When you cast this spell, exile cards from the top of your library until you exile a nonland card that costs " +
                "less. You may cast it without paying its mana cost. Put the exiled cards on the bottom in a random order. Multiple instances of cascade each " +
                "trigger separately.)", "10", "10"),
            Card("Appa, Steadfast Guardian", "{2}{W}{W}", "Legendary Creature — Bison Ally",
                "Flash\nFlying\nWhen Appa enters, airbend any number of other target nonland permanents you control. (Exile them. While each one is exiled, its " +
                "owner may cast it for {2} rather than its mana cost.)\nWhenever you cast a spell from exile, create a 1/1 white Ally creature token.", "3", "4"),
            Card("Approach of the Second Sun", "{6}{W}", "Sorcery",
                "If this spell was cast from your hand and you've cast another spell named Approach of the Second Sun this game, you win the game. Otherwise, put " +
                "Approach of the Second Sun into its owner's library seventh from the top and you gain 7 life."),
            Card("Arcades, the Strategist", "{1}{G}{W}{U}", "Legendary Creature — Elder Dragon",
                "Flying, vigilance\nWhenever a creature you control with defender enters, draw a card.\nEach creature you control with defender assigns " +
                "combat damage equal to its toughness rather than its power and can attack as though it didn't have defender.", "3", "5"),
            Card("Arcane Adaptation", "{2}{U}", "Enchantment",
                "As this enchantment enters, choose a creature type.\nCreatures you control are the chosen type in addition to their other types. The same is" +
                " true for creature spells you control and creature cards you own that aren't on the battlefield."),
            Card("Arcane Denial", "{1}{U}", "Instant",
                "Counter target spell. Its controller may draw up to two cards at the beginning of the next turn's upkeep.\nYou draw a card at the beginning of the " +
                "next turn's upkeep."),
            Card("Arcane Lighthouse", "", "Land",
                "{T}: Add {C}.\n{1}, {T}: Until end of turn, creatures your opponents control lose hexproof and shroud and can't have hexproof or shroud."),
            Card("Arch of Orazca", "", "Land",
                "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)\n{T}: Add {C}.\n{5}, {T}: Draw a card. " +
                "Activate only if you have the city's blessing."),
            Card("Archaeomancer's Map", "{2}{W}", "Artifact",
                "When this artifact enters, search your library for up to two basic Plains cards, reveal them, put them into your hand, then shuffle.\nWhenever a " +
                "land an opponent controls enters, if that player controls more lands than you, you may put a land card from your hand onto the battlefield."),
            Card("Archetype of Imagination", "{4}{U}{U}", "Enchantment Creature — Human Wizard",
                "Creatures you control have flying.\nCreatures your opponents control lose flying and can't have or gain flying.", "3", "2"),
            Card("Archfiend of Depravity", "{3}{B}{B}", "Creature — Demon",
                "Flying\nAt the beginning of each opponent's end step, that player chooses up to two creatures they control, then sacrifices the rest.", "5", "4"),
            Card("Archivist of Oghma", "{1}{W}", "Creature — Halfling Cleric",
                "Flash\nWhenever an opponent searches their library, you gain 1 life and draw a card.", "2", "2"),
            Card("Archmage Emeritus", "{2}{U}{U}", "Creature — Human Wizard",
                "Magecraft — Whenever you cast or copy an instant or sorcery spell, draw a card.", "2", "2"),
            Card("Archway of Innovation", "", "Land",
                "This land enters tapped unless you control an Island.\n{T}: Add {U}.\n{U}, {T}: The next spell you cast this turn has improvise. (Your artifacts " +
                "can help cast that spell. Each artifact you tap after you're done activating mana abilities pays for {1}.)"),
            Card("Arwen Undómiel", "{G}{U}", "Legendary Creature — Elf Noble",
                "Whenever you scry, put a +1/+1 counter on target creature.\n{4}{G}{U}: Scry 2.", "2", "2"),
            Card("Asceticism", "{3}{G}{G}", "Enchantment",
                "Creatures you control have hexproof.\n{1}{G}: Regenerate target creature. (The next time it would be destroyed this turn, instead tap it, remove " +
                "it from combat, and heal all damage on it.)"),
            Card("Ashaya, Soul of the Wild", "{3}{G}{G}", "Legendary Creature — Elemental",
                "Ashaya's power and toughness are each equal to the number of lands you control.\nNontoken creatures you control are Forest lands in addition to " +
                "their other types. (They're still affected by summoning sickness.)", "*", "*"),
            Card("Assault Formation", "{1}{G}", "Enchantment",
                "Each creature you control assigns combat damage equal to its toughness rather than its power.\n{G}: Target creature with defender can attack" +
                " this turn as though it didn't have defender.\n{2}{G}: Creatures you control get +0/+1 until end of turn."),
            Card("Athreos, God of Passage", "{1}{W}{B}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to white and black is less than seven, Athreos isn't a creature.\nWhenever another creature you own " +
                "dies, return it to your hand unless target opponent pays 3 life.", "5", "4"),
            Card("Attended Healer", "{3}{W}", "Creature — Kor Cleric",
                "Whenever you gain life for the first time each turn, create a 1/1 white Cat creature token.\n{2}{W}: Another target Cleric gains lifelink " +
                "until end of turn.", "2", "3"),
            Card("Aurelia, the Warleader", "{2}{R}{R}{W}{W}", "Legendary Creature — Angel",
                "Flying, vigilance, haste\nWhenever Aurelia attacks for the first time each turn, untap all creatures you control. After this phase, there is an " +
                "additional combat phase.", "3", "4"),
            Card("Badgermole Cub", "{1}{G}", "Creature — Badger Mole",
                "When this creature enters, earthbend 1. (Target land you control becomes a 0/0 creature with haste that's still a land. Put a +1/+1 counter on " +
                "it. When it dies or is exiled, return it to the battlefield tapped.)\nWhenever you tap a creature for mana, add an additional {G}.", "2", "2"),
            Card("Barrow-Blade", "{1}", "Artifact — Equipment",
                "Equipped creature gets +1/+1.\nWhenever equipped creature blocks or becomes blocked by a creature, that creature loses all abilities until end of " +
                "turn.\nEquip {1} ({1}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Bastion Protector", "{2}{W}", "Creature — Human Soldier",
                "Commander creatures you control get +2/+2 and have indestructible.", "3", "3"),
            Card("Bear Umbra", "{2}{G}{G}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature gets +2/+2 and has \"Whenever this creature attacks, untap all lands you control.\"\nUmbra armor (If " +
                "enchanted creature would be destroyed, instead remove all damage from it and destroy this Aura.)"),
            Card("Beastmaster Ascension", "{2}{G}", "Enchantment",
                "Whenever a creature you control attacks, you may put a quest counter on this enchantment.\nAs long as this enchantment has seven or more quest " +
                "counters on it, creatures you control get +5/+5."),
            Card("Bello, Bard of the Brambles", "{1}{R}{G}", "Legendary Creature — Raccoon Bard",
                "During your turn, each non-Equipment artifact and non-Aura enchantment you control with mana value 4 or greater is a 4/4 Elemental creature " +
                "in addition to its other types and has indestructible, haste, and \"Whenever this creature deals combat damage to a player, draw a card.\"", "3", "3"),
            Card("Bender's Waterskin", "{3}", "Artifact",
                "Untap this artifact during each other player's untap step.\n{T}: Add one mana of any color."),
            Card("Bident of Thassa", "{2}{U}{U}", "Legendary Enchantment Artifact",
                "Whenever a creature you control deals combat damage to a player, you may draw a card.\n{1}{U}, {T}: Creatures your opponents control attack this " +
                "turn if able."),
            Card("Bitter Triumph", "{1}{B}", "Instant",
                "As an additional cost to cast this spell, discard a card or pay 3 life.\nDestroy target creature or planeswalker."),
            Card("Black Market", "{3}{B}{B}", "Enchantment",
                "Whenever a creature dies, put a charge counter on this enchantment.\nAt the beginning of your first main phase, add {B} for each charge counter on " +
                "this enchantment."),
            Card("Blade of Selves", "{2}", "Artifact — Equipment",
                "Equipped creature has myriad. (Whenever it attacks, for each opponent other than defending player, you may create a token copy that's tapped and " +
                "attacking that player or a planeswalker they control. Exile the tokens at end of combat.)\nEquip {4}"),
            Card("Blasphemous Edict", "{3}{B}{B}", "Sorcery",
                "You may pay {B} rather than pay this spell's mana cost if there are thirteen or more creatures on the battlefield.\nEach player sacrifices " +
                "thirteen creatures of their choice."),
            Card("Blightsteel Colossus", "{12}", "Artifact Creature — Phyrexian Golem",
                "Trample, infect, indestructible\nIf Blightsteel Colossus would be put into a graveyard from anywhere, reveal Blightsteel Colossus and shuffle it " +
                "into its owner's library instead.", "11", "11"),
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
            Card("Bloom Tender", "{1}{G}", "Creature — Elf Druid",
                "Vivid — {T}: For each color among permanents you control, add one mana of that color.", "1", "1"),
            Card("Bolas's Citadel", "{3}{B}{B}{B}", "Legendary Artifact",
                "You may look at the top card of your library any time.\nYou may play lands and cast spells from the top of your library. If you cast a spell this " +
                "way, pay life equal to its mana value rather than pay its mana cost.\n{T}, Sacrifice ten nonland permanents: Each opponent loses 10 life."),
            Card("Bolt Bend", "{3}{R}", "Instant",
                "This spell costs {3} less to cast if you control a creature with power 4 or greater.\nChange the target of target spell or ability with a single " +
                "target."),
            Card("Bone Miser", "{4}{B}", "Creature — Zombie Wizard",
                "Whenever you discard a creature card, create a 2/2 black Zombie creature token.\nWhenever you discard a land card, add {B}{B}.\nWhenever you " +
                "discard a noncreature, nonland card, draw a card.", "4", "4"),
            Card("Boommobile", "{2}{R}{R}", "Artifact — Vehicle",
                "When this Vehicle enters, add four mana of any one color. Spend this mana only to activate abilities.\nExhaust — {X}{2}{R}: This Vehicle " +
                "deals X damage to any target. Put a +1/+1 counter on this Vehicle. (Activate each exhaust ability only once.)\nCrew 2", "5", "5"),
            Card("Borne Upon a Wind", "{1}{U}", "Instant",
                "You may cast spells this turn as though they had flash.\nDraw a card."),
            Card("Boseiju, Who Endures", "", "Legendary Land",
                "{T}: Add {G}.\nChannel — {1}{G}, Discard this card: Destroy target artifact, enchantment, or nonbasic land an opponent controls. That player may " +
                "search their library for a land card with a basic land type, put it onto the battlefield, then shuffle. This ability costs {1} less to activate " +
                "for each legendary creature you control."),
            Card("Braids, Arisen Nightmare", "{1}{B}{B}", "Legendary Creature — Nightmare",
                "At the beginning of your end step, you may sacrifice an artifact, creature, enchantment, land, or planeswalker. If you do, each opponent may " +
                "sacrifice a permanent of their choice that shares a card type with it. For each opponent who doesn't, that player loses 2 life and you draw a " +
                "card.", "3", "3"),
            Card("Brain Freeze", "{1}{U}", "Instant",
                "Target player mills three cards.\nStorm (When you cast this spell, copy it for each spell cast before it this turn. You may choose new targets for " +
                "the copies.)"),
            Card("Brash Taunter", "{4}{R}", "Creature — Goblin",
                "Indestructible\nWhenever this creature is dealt damage, it deals that much damage to target opponent.\n{2}{R}, {T}: This creature fights another " +
                "target creature.", "1", "1"),
            Card("Brave the Sands", "{1}{W}", "Enchantment",
                "Creatures you control have vigilance.\nEach creature you control can block an additional creature each combat."),
            Card("Breach the Multiverse", "{5}{B}{B}", "Sorcery",
                "Each player mills ten cards. For each player, choose a creature or planeswalker card in that player's graveyard. Put those cards onto the " +
                "battlefield under your control. Then each creature you control becomes a Phyrexian in addition to its other types."),
            Card("Brineborn Cutthroat", "{1}{U}", "Creature — Merfolk Pirate",
                "Flash (You may cast this spell any time you could cast an instant.)\nWhenever you cast a spell during an opponent's turn, put a +1/+1 counter on " +
                "this creature.", "2", "1"),
            Card("Bristly Bill, Spine Sower", "{1}{G}", "Legendary Creature — Plant Druid",
                "Landfall — Whenever a land you control enters, put a +1/+1 counter on target creature.\n{3}{G}{G}: Double the number of +1/+1 counters on each " +
                "creature you control.", "2", "2"),
            Card("Brotherhood Regalia", "{2}", "Artifact — Equipment",
                "Equipped creature has ward {2}, is an Assassin in addition to its other types, and can't be blocked.\nEquip legendary creature {1}\nEquip {3} " +
                "({3}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Bruenor Battlehammer", "{2}{R}{W}", "Legendary Creature — Dwarf Warrior",
                "Each creature you control gets +2/+0 for each Equipment attached to it.\nYou may pay {0} rather than pay the equip cost of the first equip " +
                "ability you activate each turn.", "5", "3"),
            Card("Bruna, the Fading Light", "{5}{W}{W}", "Legendary Creature — Angel Horror",
                "When you cast this spell, you may return target Angel or Human creature card from your graveyard to the battlefield.\nFlying, " +
                "vigilance\n(Melds with Gisela, the Broken Blade.)", "5", "7"),
            Card("Bruvac the Grandiloquent", "{2}{U}", "Legendary Creature — Human Advisor",
                "If an opponent would mill one or more cards, they mill twice that many cards instead. (To mill a card, a player puts the top card of their " +
                "library into their graveyard.)", "1", "4"),
            Card("Burgeoning", "{G}", "Enchantment",
                "Whenever an opponent plays a land, you may put a land card from your hand onto the battlefield."),
            Card("Buster Sword", "{3}", "Artifact — Equipment",
                "Equipped creature gets +3/+2.\nWhenever equipped creature deals combat damage to a player, draw a card, then you may cast a spell from your hand " +
                "with mana value less than or equal to that damage without paying its mana cost.\nEquip {2}"),
            Card("Cabal Ritual", "{1}{B}", "Instant",
                "Add {B}{B}{B}.\nThreshold — Add {B}{B}{B}{B}{B} instead if there are seven or more cards in your graveyard."),
            Card("Cabaretti Courtyard", "", "Land",
                "When this land enters, sacrifice it. When you do, search your library for a basic Mountain, Forest, or Plains card, put it onto the battlefield " +
                "tapped, then shuffle and you gain 1 life."),
            Card("Caged Sun", "{6}", "Artifact",
                "As this artifact enters, choose a color.\nCreatures you control of the chosen color get +1/+1.\nWhenever a land's ability causes you to add one or " +
                "more mana of the chosen color, add an additional one mana of that color."),
            Card("Call of the Ring", "{1}{B}", "Enchantment",
                "At the beginning of your upkeep, the Ring tempts you.\nWhenever you choose a creature as your Ring-bearer, you may pay 2 life. If you do, draw a " +
                "card."),
            Card("Cankerbloom", "{1}{G}", "Creature — Phyrexian Fungus",
                "{1}, Sacrifice this creature: Choose one —\n• Destroy target artifact.\n• Destroy target enchantment.\n• Proliferate. (Choose any number of " +
                "permanents and/or players, then give each another counter of each kind already there.)", "3", "2"),
            Card("Canopy Gargantuan", "{5}{G}{G}", "Creature — Dragon",
                "Flying, ward {2}\nAt the beginning of your upkeep, put a number of +1/+1 counters on each other creature you control equal to that creature's " +
                "toughness.", "7", "7"),
            Card("Caretaker's Talent", "{2}{W}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nWhenever one or more tokens you control enter, draw a card. This ability triggers only " +
                "once each turn.\n{W}: Level 2\nWhen this Class becomes level 2, create a token that's a copy of target token you control.\n{3}{W}: Level " +
                "3\nCreature tokens you control get +2/+2."),
            Card("Carpet of Flowers", "{G}", "Enchantment",
                "At the beginning of each of your main phases, if you haven't added mana with this ability this turn, you may add X mana of any one color, where X " +
                "is the number of Islands target opponent controls."),
            Card("Carrot Cake", "{1}{W}", "Artifact — Food",
                "When this artifact enters and when you sacrifice it, create a 1/1 white Rabbit creature token and scry 1. (Look at the top card of your library. " +
                "You may put that card on the bottom.)\n{2}, {T}, Sacrifice this artifact: You gain 3 life."),
            Card("Castle Garenbrig", "", "Land",
                "This land enters tapped unless you control a Forest.\n{T}: Add {G}.\n{2}{G}{G}, {T}: Add six {G}. Spend this mana only to cast creature spells or " +
                "activate abilities of creatures."),
            Card("Cat Collector", "{2}{W}", "Creature — Human Citizen",
                "When this creature enters, create a Food token. (It's an artifact with \"{2}, {T}, Sacrifice this token: You gain 3 life.\")\nWhenever you " +
                "gain life for the first time during each of your turns, create a 1/1 white Cat creature token.", "3", "2"),
            Card("Cave of the Frost Dragon", "", "Land",
                "If you control two or more other lands, this land enters tapped.\n{T}: Add {W}.\n{4}{W}: This land becomes a 3/4 white Dragon creature with " +
                "flying until end of turn. It's still a land."),
            Card("Chain of Vapor", "{U}", "Instant",
                "Return target nonland permanent to its owner's hand. Then that permanent's controller may sacrifice a land of their choice. If the player does, " +
                "they may copy this spell and may choose a new target for that copy."),
            Card("Champion of Lambholt", "{1}{G}{G}", "Creature — Human Warrior",
                "Creatures with power less than this creature's power can't block creatures you control.\nWhenever another creature you control enters, put a +1/+1 " +
                "counter on this creature.", "1", "1"),
            Card("Champion's Helm", "{3}", "Artifact — Equipment",
                "Equipped creature gets +2/+2.\nAs long as equipped creature is legendary, it has hexproof. (It can't be the target of spells or abilities your " +
                "opponents control.)\nEquip {1}"),
            Card("Chandra's Ignition", "{3}{R}{R}", "Sorcery",
                "Target creature you control deals damage equal to its power to each other creature and each opponent."),
            Card("Charismatic Conqueror", "{1}{W}", "Creature — Vampire Soldier",
                "Vigilance\nWhenever an artifact or creature an opponent controls enters untapped, they may tap that permanent. If they don't, you create a 1/1 " +
                "white Vampire creature token with lifelink.", "2", "2"),
            Card("Chart a Course", "{1}{U}", "Sorcery",
                "Draw two cards. Then discard a card unless you attacked this turn."),
            Card("Chimil, the Inner Sun", "{6}", "Legendary Artifact",
                "Spells you control can't be countered.\nAt the beginning of your end step, discover 5. (Exile cards from the top of your library until you exile a " +
                "nonland card with mana value 5 or less. Cast it without paying its mana cost or put it into your hand. Put the rest on the bottom in a random " +
                "order.)"),
            Card("Chord of Calling", "{X}{G}{G}{G}", "Instant",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nSearch your library for a creature card with mana value X or less, put it onto the battlefield, then shuffle."),
            Card("Chrome Mox", "{0}", "Artifact",
                "Imprint — When this artifact enters, you may exile a nonartifact, nonland card from your hand.\n{T}: Add one mana of any of the exiled card's " +
                "colors."),
            Card("Circle of Protection: Red", "{1}{W}", "Enchantment",
                "{1}: The next time a red source of your choice would deal damage to you this turn, prevent that damage."),
            Card("City on Fire", "{5}{R}{R}{R}", "Enchantment",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nIf a source you control would deal damage to a permanent or player, it deals triple that damage instead."),
            Card("Clever Concealment", "{2}{W}{W}", "Instant",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nAny number of target nonland permanents you control phase out. (Treat them and anything attached to them as though they don't exist until " +
                "your next turn.)"),
            Card("Clone", "{3}{U}", "Creature — Shapeshifter",
                "You may have this creature enter as a copy of any creature on the battlefield.", "0", "0"),
            Card("Cloud Key", "{3}", "Artifact",
                "As this artifact enters, choose artifact, creature, enchantment, instant, or sorcery.\nSpells you cast of the chosen type cost {1} less to cast."),
            Card("Cloudshift", "{W}", "Instant",
                "Exile target creature you control, then return that card to the battlefield under your control."),
            Card("Coat of Arms", "{5}", "Artifact",
                "Each creature gets +1/+1 for each other creature on the battlefield that shares at least one creature type with it. (For example, if two Goblin " +
                "Warriors and a Goblin Shaman are on the battlefield, each gets +2/+2.)"),
            Card("Collective Resistance", "{1}{G}", "Instant",
                "Escalate {G} (Pay this cost for each mode chosen beyond the first.)\nChoose one or more —\n• Destroy target artifact.\n• Destroy target " +
                "enchantment.\n• Target creature gains hexproof and indestructible until end of turn."),
            Card("Colossus Hammer", "{1}", "Artifact — Equipment",
                "Equipped creature gets +10/+10 and loses flying.\nEquip {8} ({8}: Attach to target creature you control. Equip only as a sorcery.)"),
            Card("Combat Celebrant", "{2}{R}", "Creature — Human Warrior",
                "If this creature hasn't been exerted this turn, you may exert it as it attacks. When you do, untap all other creatures you control and after this " +
                "phase, there is an additional combat phase. (An exerted creature won't untap during your next untap step.)", "4", "1"),
            Card("Command Beacon", "", "Land",
                "{T}: Add {C}.\n{T}, Sacrifice this land: Put your commander into your hand from the command zone."),
            Card("Command Tower", "", "Land",
                "{T}: Add one mana of any color in your commander's color identity."),
            Card("Conduit of Worlds", "{2}{G}{G}", "Artifact",
                "You may play lands from your graveyard.\n{T}: Choose target nonland permanent card in your graveyard. If you haven't cast a spell this turn, you " +
                "may cast that card. If you do, you can't cast additional spells this turn. Activate only as a sorcery."),
            Card("Control Magic", "{2}{U}{U}", "Enchantment — Aura",
                "Enchant creature\nYou control enchanted creature."),
            Card("Coruscation Mage", "{1}{R}", "Creature — Otter Wizard",
                "Offspring {2} (You may pay an additional {2} as you cast this spell. If you do, when this creature enters, create a 1/1 token copy of " +
                "it.)\nWhenever you cast a noncreature spell, this creature deals 1 damage to each opponent.", "2", "2"),
            Card("Court of Ambition", "{2}{B}{B}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, each opponent loses 3 life unless they discard a card. If " +
                "you're the monarch, instead each opponent loses 6 life unless they discard two cards."),
            Card("Court of Grace", "{2}{W}{W}", "Enchantment",
                "When this enchantment enters, you become the monarch.\nAt the beginning of your upkeep, create a 1/1 white Spirit creature token with flying. If " +
                "you're the monarch, create a 4/4 white Angel creature token with flying instead."),
            Card("Craterhoof Behemoth", "{5}{G}{G}{G}", "Creature — Beast",
                "Haste\nWhen this creature enters, creatures you control gain trample and get +X/+X until end of turn, where X is the number of creatures you " +
                "control.", "5", "5"),
            Card("Crossroads Village", "", "Land — Town",
                "This land enters tapped. As it enters, choose a color.\n{T}: Add one mana of the chosen color."),
            Card("Crowded Crypt", "{2}{B}", "Artifact",
                "{T}: Add {B}.\nWhenever a creature you control dies, put a corpse counter on this artifact.\n{4}{B}{B}, {T}, Sacrifice this artifact: Create a " +
                "2/2 black Zombie creature token with decayed for each corpse counter on this artifact. (A creature with decayed can't block. When it attacks, " +
                "sacrifice it at end of combat.)"),
            Card("Crucible of Worlds", "{3}", "Artifact",
                "You may play lands from your graveyard."),
            Card("Crypt Ghast", "{3}{B}", "Creature — Spirit",
                "Extort (Whenever you cast a spell, you may pay {W/B}. If you do, each opponent loses 1 life and you gain that much life.)\nWhenever you tap a " +
                "Swamp for mana, add an additional {B}.", "2", "2"),
            Card("Culling Ritual", "{2}{B}{G}", "Sorcery",
                "Destroy each nonland permanent with mana value 2 or less. Add {B} or {G} for each permanent destroyed this way."),
            Card("Cultivator Colossus", "{4}{G}{G}{G}", "Creature — Plant Beast",
                "Trample\nCultivator Colossus's power and toughness are each equal to the number of lands you control.\nWhen this creature enters, you may put a " +
                "land card from your hand onto the battlefield tapped. If you do, draw a card and repeat this process.", "*", "*"),
            Card("Curse of the Swine", "{X}{U}{U}", "Sorcery",
                "Exile X target creatures. For each creature exiled this way, its controller creates a 2/2 green Boar creature token."),
            Card("Cursed Mirror", "{2}{R}", "Artifact",
                "{T}: Add {R}.\nAs this artifact enters, you may have it become a copy of any creature on the battlefield until end of turn, except it has haste."),
            Card("Cut a Deal", "{2}{W}", "Sorcery",
                "Each opponent draws a card, then you draw a card for each opponent who drew a card this way."),
            Card("Cyberdrive Awakener", "{5}{U}", "Artifact Creature — Construct",
                "Flying\nOther artifact creatures you control have flying.\nWhen this creature enters, each noncreature artifact you control becomes a 4/4 artifact " +
                "creature until end of turn.", "4", "4"),
            Card("Cyclonic Rift", "{1}{U}", "Instant",
                "Return target nonland permanent you don't control to its owner's hand.\nOverload {6}{U} (You may cast this spell for its overload cost. If you do, " +
                "change \"target\" in its text to \"each.\")"),
            Card("Darien, King of Kjeldor", "{4}{W}{W}", "Legendary Creature — Human Soldier",
                "Whenever you're dealt damage, you may create that many 1/1 white Soldier creature tokens.", "3", "3"),
            Card("Dark Depths", "", "Legendary Snow Land",
                "Dark Depths enters with ten ice counters on it.\n{3}: Remove an ice counter from Dark Depths.\nWhen Dark Depths has no ice counters on it, " +
                "sacrifice it. If you do, create Marit Lage, a legendary 20/20 black Avatar creature token with flying and indestructible."),
            Card("Darksteel Mutation", "{1}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature is an Insect artifact creature with base power and toughness 0/1 and has indestructible, and it loses all " +
                "other abilities, card types, and creature types."),
            Card("Dawn's Truce", "{1}{W}", "Instant",
                "Gift a card (You may promise an opponent a gift as you cast this spell. If you do, they draw a card before its other effects.)\nYou and " +
                "permanents you control gain hexproof until end of turn. If the gift was promised, permanents you control also gain indestructible until end of " +
                "turn."),
            Card("Deadly Allure", "{B}", "Sorcery",
                "Target creature gains deathtouch until end of turn and must be blocked this turn if able.\nFlashback {G} (You may cast this card from your " +
                "graveyard for its flashback cost. Then exile it.)"),
            Card("Decimate", "{2}{R}{G}", "Sorcery",
                "Destroy target artifact, target creature, target enchantment, and target land. (You can't cast this spell unless you have legal choices for all " +
                "its targets.)"),
            Card("Deflecting Palm", "{R}{W}", "Instant",
                "The next time a source of your choice would deal damage to you this turn, prevent that damage. If damage is prevented this way, Deflecting Palm " +
                "deals that much damage to that source's controller."),
            Card("Deflecting Swat", "{2}{R}", "Instant",
                "If you control a commander, you may cast this spell without paying its mana cost.\nYou may choose new targets for target spell or ability."),
            Card("Delney, Streetwise Lookout", "{2}{W}", "Legendary Creature — Human Scout",
                "Creatures you control with power 2 or less can't be blocked by creatures with power 3 or greater.\nIf a triggered ability of a creature you " +
                "control with power 2 or less triggers, that ability triggers an additional time.", "2", "2"),
            Card("Demand Answers", "{1}{R}", "Instant",
                "As an additional cost to cast this spell, sacrifice an artifact or discard a card.\nDraw two cards."),
            Card("Demonic Consultation", "{B}", "Instant",
                "Choose a card name. Exile the top six cards of your library, then reveal cards from the top of your library until you reveal a card with the " +
                "chosen name. Put that card into your hand and exile all other cards revealed this way."),
            Card("Desert Were-Worm", "{4}{R}{R}", "Creature — Dragon Wurm",
                "This creature gets +2/+0 for each Mountain you control.\nWhenever you attack with creatures with total power 12 or greater for the first time " +
                "each turn, untap all attacking creatures. After this phase, there is an additional combat phase.", "0", "5"),
            Card("Devoted Druid", "{1}{G}", "Creature — Elf Druid",
                "{T}: Add {G}.\nPut a -1/-1 counter on this creature: Untap this creature.", "0", "2"),
            Card("Dig Through Time", "{6}{U}{U}", "Instant",
                "Delve (Each card you exile from your graveyard while casting this spell pays for {1}.)\nLook at the top seven cards of your library. Put two of " +
                "them into your hand and the rest on the bottom of your library in any order."),
            Card("Dispatch", "{W}", "Instant",
                "Tap target creature.\nMetalcraft — If you control three or more artifacts, exile that creature."),
            Card("Disrupt Decorum", "{2}{R}{R}", "Sorcery",
                "Goad all creatures you don't control. (Until your next turn, those creatures attack each combat if able and attack a player other than you if able.)"),
            Card("Divine Visitation", "{3}{W}{W}", "Enchantment",
                "If one or more creature tokens would be created under your control, that many 4/4 white Angel creature tokens with flying and vigilance are " +
                "created instead."),
            Card("Doom Blade", "{1}{B}", "Instant",
                "Destroy target nonblack creature."),
            Card("Doran, the Siege Tower", "{W}{B}{G}", "Legendary Creature — Treefolk Shaman",
                "Each creature assigns combat damage equal to its toughness rather than its power.", "0", "5"),
            Card("Dosan the Falling Leaf", "{1}{G}{G}", "Legendary Creature — Human Monk",
                "Players can cast spells only during their own turns.", "2", "2"),
            Card("Doubling Season", "{4}{G}", "Enchantment",
                "If an effect would create one or more tokens under your control, it creates twice that many of those tokens instead.\nIf an effect would put one " +
                "or more counters on a permanent you control, it puts twice that many of those counters on that permanent instead."),
            Card("Dovin, Hand of Control", "{2}{W/U}", "Legendary Planeswalker — Dovin",
                "Artifact, instant, and sorcery spells your opponents cast cost {1} more to cast.\n−1: Until your next turn, prevent all damage that would " +
                "be dealt to and dealt by target permanent an opponent controls.", loyalty: 5),
            Card("Dragonlord Silumgar", "{4}{U}{B}", "Legendary Creature — Elder Dragon",
                "Flying, deathtouch\nWhen Dragonlord Silumgar enters, gain control of target creature or planeswalker for as long as you control Dragonlord " +
                "Silumgar.", "3", "5"),
            Card("Drannith Magistrate", "{1}{W}", "Creature — Human Wizard",
                "Your opponents can't cast spells from anywhere other than their hands.", "1", "3"),
            Card("Dreadhound", "{4}{B}{B}", "Creature — Demon Dog",
                "When this creature enters, mill three cards. (Put the top three cards of your library into your graveyard.)\nWhenever a creature dies or a " +
                "creature card is put into a graveyard from a library, each opponent loses 1 life.", "6", "6"),
            Card("Drownyard Temple", "", "Land",
                "{T}: Add {C}.\n{3}: Return this card from your graveyard to the battlefield tapped."),
            Card("Druid of Purification", "{3}{G}", "Creature — Human Druid",
                "When this creature enters, starting with you, each player may choose an artifact or enchantment you don't control. Destroy each permanent chosen " +
                "this way.", "2", "3"),
            Card("Dryad of the Ilysian Grove", "{2}{G}", "Enchantment Creature — Nymph Dryad",
                "You may play an additional land on each of your turns.\nLands you control are every basic land type in addition to their other types.", "2", "4"),
            Card("Dualcaster Mage", "{1}{R}{R}", "Creature — Human Wizard",
                "Flash\nWhen this creature enters, copy target instant or sorcery spell. You may choose new targets for the copy.", "2", "2"),
            Card("Dusk Legion Duelist", "{1}{W}", "Creature — Vampire Soldier",
                "Vigilance\nWhenever one or more +1/+1 counters are put on this creature, draw a card. This ability triggers only once each turn.", "2", "2"),
            Card("Dwarven Mine", "", "Land — Mountain",
                "({T}: Add {R}.)\nThis land enters tapped unless you control three or more other Mountains.\nWhen this land enters untapped, create a 1/1 " +
                "red Dwarf creature token."),
            Card("Eater of Days", "{4}", "Artifact Creature — Leviathan",
                "Flying, trample\nWhen this creature enters, you skip your next two turns.", "9", "8"),
            Card("Echo of Eons", "{4}{U}{U}", "Sorcery",
                "Each player shuffles their hand and graveyard into their library, then draws seven cards.\nFlashback {2}{U} (You may cast this card from your " +
                "graveyard for its flashback cost. Then exile it.)"),
            Card("Edric, Spymaster of Trest", "{1}{G}{U}", "Legendary Creature — Elf Rogue",
                "Whenever a creature deals combat damage to one of your opponents, its controller may draw a card.", "2", "2"),
            Card("Eerie Interlude", "{2}{W}", "Instant",
                "Exile any number of target creatures you control. Return those cards to the battlefield under their owner's control at the beginning of the next " +
                "end step."),
            Card("Eerie Ultimatum", "{W}{W}{B}{B}{B}{G}{G}", "Sorcery",
                "Return any number of permanent cards with different names from your graveyard to the battlefield."),
            Card("Eiganjo Castle", "", "Legendary Land",
                "{T}: Add {W}.\n{W}, {T}: Prevent the next 2 damage that would be dealt to target legendary creature this turn."),
            Card("Eiganjo, Seat of the Empire", "", "Legendary Land",
                "{T}: Add {W}.\nChannel — {2}{W}, Discard this card: It deals 4 damage to target attacking or blocking creature. This ability costs {1} less to " +
                "activate for each legendary creature you control."),
            Card("Eldritch Evolution", "{1}{G}{G}", "Sorcery",
                "As an additional cost to cast this spell, sacrifice a creature.\nSearch your library for a creature card with mana value X or less, where X is 2 " +
                "plus the sacrificed creature's mana value. Put that card onto the battlefield, then shuffle. Exile Eldritch Evolution."),
            Card("Elesh Norn, Grand Cenobite", "{5}{W}{W}", "Legendary Creature — Phyrexian Praetor",
                "Vigilance\nOther creatures you control get +2/+2.\nCreatures your opponents control get -2/-2.", "4", "7"),
            Card("Elesh Norn, Mother of Machines", "{4}{W}", "Legendary Creature — Phyrexian Praetor",
                "Vigilance\nIf a permanent entering causes a triggered ability of a permanent you control to trigger, that ability triggers an additional " +
                "time.\nPermanents entering don't cause abilities of permanents your opponents control to trigger.", "4", "7"),
            Card("Elvish Archdruid", "{1}{G}{G}", "Creature — Elf Druid",
                "Other Elf creatures you control get +1/+1.\n{T}: Add {G} for each Elf you control.", "2", "2"),
            Card("Elvish Spirit Guide", "{2}{G}", "Creature — Elf Spirit",
                "Exile this card from your hand: Add {G}.", "2", "2"),
            Card("Emergence Zone", "", "Land",
                "{T}: Add {C}.\n{1}, {T}, Sacrifice this land: You may cast spells this turn as though they had flash."),
            Card("Emry, Lurker of the Loch", "{2}{U}", "Legendary Creature — Merfolk Wizard",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nWhen Emry enters, mill four cards.\n{T}: Choose target " +
                "artifact card in your graveyard. You may cast that card this turn. (You still pay its costs. Timing rules still apply.)", "1", "2"),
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
            Card("Ensoul Artifact", "{1}{U}", "Enchantment — Aura",
                "Enchant artifact\nEnchanted artifact is a creature with base power and toughness 5/5 in addition to its other types."),
            Card("Entangler", "{2}{W}{W}", "Enchantment — Aura",
                "Enchant creature\nEnchanted creature can block any number of creatures."),
            Card("Eon Hub", "{5}", "Artifact",
                "Players skip their upkeep steps."),
            Card("Ephemerate", "{W}", "Instant",
                "Exile target creature you control, then return it to the battlefield under its owner's control.\nRebound (If you cast this spell from your hand, " +
                "exile it as it resolves. At the beginning of your next upkeep, you may cast this card from exile without paying its mana cost.)"),
            Card("Ertai Resurrected", "{2}{U}{B}", "Legendary Creature — Phyrexian Human Wizard",
                "Flash\nWhen Ertai Resurrected enters, choose up to one —\n• Counter target spell, activated ability, or triggered ability. Its controller draws a " +
                "card.\n• Destroy another target creature or planeswalker. Its controller draws a card.", "3", "2"),
            Card("Esper Sentinel", "{W}", "Artifact Creature — Human Soldier",
                "Whenever an opponent casts their first noncreature spell each turn, draw a card unless that player pays {X}, where X is this creature's power.", "1", "1"),
            Card("Essence Flux", "{U}", "Instant",
                "Exile target creature you control, then return that card to the battlefield under its owner's control. If it's a Spirit, put a +1/+1 counter on it."),
            Card("Etali, Primal Storm", "{4}{R}{R}", "Legendary Creature — Elder Dinosaur",
                "Whenever Etali attacks, exile the top card of each player's library, then you may cast any number of spells from among those cards without paying " +
                "their mana costs.", "6", "6"),
            Card("Everlasting Torment", "{2}{B/R}", "Enchantment",
                "Players can't gain life.\nDamage can't be prevented.\nAll damage is dealt as though its source had wither. (A source with wither deals " +
                "damage to creatures in the form of -1/-1 counters.)"),
            Card("Evolution Witness", "{2}{G}", "Creature — Elf Shaman Mutant",
                "{1}{G}: Adapt 2. (If this creature has no +1/+1 counters on it, put two +1/+1 counters on it.)\nWhenever one or more +1/+1 counters are put on " +
                "this creature, return target permanent card from your graveyard to your hand.", "2", "1"),
            Card("Excalibur, Sword of Eden", "{12}", "Legendary Artifact — Equipment",
                "This spell costs {X} less to cast, where X is the total mana value of historic permanents you control. (Artifacts, legendaries, and Sagas are " +
                "historic.)\nEquipped creature gets +10/+0 and has vigilance.\nEquip legendary creature {2}"),
            Card("Explore", "{1}{G}", "Sorcery",
                "You may play an additional land this turn.\nDraw a card."),
            Card("Expressive Iteration", "{U}{R}", "Sorcery",
                "Look at the top three cards of your library. Put one of them into your hand, put one of them on the bottom of your library, and exile one of them. " +
                "You may play the exiled card this turn."),
            Card("Exsanguinate", "{X}{B}{B}", "Sorcery",
                "Each opponent loses X life. You gain life equal to the life lost this way."),
            Card("Ezuri's Predation", "{5}{G}{G}{G}", "Sorcery",
                "For each creature your opponents control, create a 4/4 green Phyrexian Beast creature token. Each of those tokens fights a different one of those " +
                "creatures."),
            Card("Fact or Fiction", "{3}{U}", "Instant",
                "Reveal the top five cards of your library. An opponent separates those cards into two piles. Put one pile into your hand and the other into your " +
                "graveyard."),
            Card("Faeburrow Elder", "{1}{G}{W}", "Creature — Treefolk Druid",
                "Vigilance\nThis creature gets +1/+1 for each color among permanents you control.\n{T}: For each color among permanents you control, add one mana " +
                "of that color.", "0", "0"),
            Card("Faerie Mastermind", "{1}{U}", "Creature — Faerie Rogue",
                "Flash\nFlying\nWhenever an opponent draws their second card each turn, you draw a card.\n{3}{U}: Each player draws a card.", "2", "1"),
            Card("Fallen Shinobi", "{3}{U}{B}", "Creature — Zombie Ninja",
                "Ninjutsu {2}{U}{B} ({2}{U}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever this creature deals combat damage to a player, that player exiles the top two cards of their library. Until end of turn, " +
                "you may play those cards without paying their mana costs.", "5", "4"),
            Card("Fanatic of Rhonas", "{1}{G}", "Creature — Snake Druid",
                "{T}: Add {G}.\nFerocious — {T}: Add {G}{G}{G}{G}. Activate only if you control a creature with power 4 or greater.\nEternalize {2}{G}{G} " +
                "({2}{G}{G}, Exile this card from your graveyard: Create a token that's a copy of it, except it's a 4/4 black Zombie Snake Druid with no mana cost. " +
                "Eternalize only as a sorcery.)", "1", "4"),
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
            Card("Finale of Devastation", "{X}{G}{G}", "Sorcery",
                "Search your library and/or graveyard for a creature card with mana value X or less and put it onto the battlefield. If you search your library " +
                "this way, shuffle. If X is 10 or more, creatures you control get +X/+X and gain haste until end of turn."),
            Card("Fire Covenant", "{1}{B}{R}", "Instant",
                "As an additional cost to cast this spell, pay X life.\nFire Covenant deals X damage divided as you choose among any number of target creatures."),
            Card("Flare of Fortitude", "{2}{W}{W}", "Instant",
                "You may sacrifice a nontoken white creature rather than pay this spell's mana cost.\nUntil end of turn, your life total can't change, and " +
                "permanents you control gain hexproof and indestructible."),
            Card("Flare of Malice", "{2}{B}{B}", "Instant",
                "You may sacrifice a nontoken black creature rather than pay this spell's mana cost.\nEach opponent sacrifices a creature or planeswalker with the " +
                "greatest mana value among creatures and planeswalkers they control."),
            Card("Flickerwisp", "{1}{W}{W}", "Creature — Elemental",
                "Flying\nWhen this creature enters, exile another target permanent. Return that card to the battlefield under its owner's control at the beginning " +
                "of the next end step.", "3", "1"),
            Card("Flusterstorm", "{U}", "Instant",
                "Counter target instant or sorcery spell unless its controller pays {1}.\nStorm (When you cast this spell, copy it for each spell cast before it " +
                "this turn. You may choose new targets for the copies.)"),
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
            Card("Forsaken Miner", "{B}", "Creature — Skeleton Rogue",
                "This creature can't block.\nWhenever you commit a crime, you may pay {B}. If you do, return this card from your graveyard to the " +
                "battlefield. (Targeting opponents, anything they control, and/or cards in their graveyards is a crime.)", "2", "2"),
            Card("Forsaken Monument", "{5}", "Legendary Artifact",
                "Colorless creatures you control get +2/+2.\nWhenever you tap a permanent for {C}, add an additional {C}.\nWhenever you cast a colorless spell, you " +
                "gain 2 life."),
            Card("Frantic Search", "{2}{U}", "Instant",
                "Draw two cards, then discard two cards. Untap up to three lands."),
            Card("Frenzied Baloth", "{G}{G}", "Creature — Beast",
                "This spell can't be countered.\nTrample, haste\nCreature spells you control can't be countered.\nCombat damage can't be prevented.", "3", "2"),
            Card("Frontier Siege", "{3}{G}", "Enchantment",
                "As this enchantment enters, choose Khans or Dragons.\n• Khans — At the beginning of each of your main phases, add {G}{G}.\n• Dragons — " +
                "Whenever a creature you control with flying enters, you may have it fight target creature you don't control."),
            Card("Frontline Medic", "{2}{W}", "Creature — Human Cleric",
                "Battalion — Whenever this creature and at least two other creatures attack, creatures you control gain indestructible until end of " +
                "turn.\nSacrifice this creature: Counter target spell with {X} in its mana cost unless its controller pays {3}.", "3", "3"),
            Card("Fumigate", "{3}{W}{W}", "Sorcery",
                "Destroy all creatures. You gain 1 life for each creature destroyed this way."),
            Card("Fury", "{3}{R}{R}", "Creature — Elemental Incarnation",
                "Double strike\nWhen this creature enters, it deals 4 damage divided as you choose among any number of target creatures and/or " +
                "planeswalkers.\nEvoke—Exile a red card from your hand.", "3", "3"),
            Card("Gamble", "{R}", "Sorcery",
                "Search your library for a card, put that card into your hand, discard a card at random, then shuffle."),
            Card("Genesis Wave", "{X}{G}{G}{G}", "Sorcery",
                "Reveal the top X cards of your library. You may put any number of permanent cards with mana value X or less from among them onto the battlefield. " +
                "Then put all cards revealed this way that weren't put onto the battlefield into your graveyard."),
            Card("Genji Glove", "{5}", "Artifact — Equipment",
                "Equipped creature has double strike.\nWhenever equipped creature attacks, if it's the first combat phase of the turn, untap it. After this phase, " +
                "there is an additional combat phase.\nEquip {3}"),
            Card("Get Lost", "{1}{W}", "Instant",
                "Destroy target creature, enchantment, or planeswalker. Its controller creates two Map tokens. (They're artifacts with \"{1}, {T}, Sacrifice this " +
                "token: Target creature you control explores. Activate only as a sorcery.\")"),
            Card("Ghalta, Primal Hunger", "{10}{G}{G}", "Legendary Creature — Elder Dinosaur",
                "This spell costs {X} less to cast, where X is the total power of creatures you control.\nTrample (This creature can deal excess combat damage to " +
                "the player or planeswalker it's attacking.)", "12", "12"),
            Card("Ghostly Prison", "{2}{W}", "Enchantment",
                "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."),
            Card("Giant Growth", "{G}", "Instant",
                "Target creature gets +3/+3 until end of turn."),
            Card("Gifts Ungiven", "{3}{U}", "Instant",
                "Search your library for up to four cards with different names and reveal them. Target opponent chooses two of those cards. Put the chosen cards " +
                "into your graveyard and the rest into your hand. Then shuffle."),
            Card("Gisela, Blade of Goldnight", "{4}{R}{W}{W}", "Legendary Creature — Angel",
                "Flying, first strike\nIf a source would deal damage to an opponent or a permanent an opponent controls, that source deals double that " +
                "damage to that player or permanent instead.\nIf a source would deal damage to you or a permanent you control, prevent half that damage, " +
                "rounded up.", "5", "5"),
            Card("Gitaxian Probe", "{U/P}", "Sorcery",
                "({U/P} can be paid with either {U} or 2 life.)\nLook at target player's hand.\nDraw a card."),
            Card("Glademuse", "{2}{G}", "Creature — Beast",
                "Whenever a player casts a spell, if it's not their turn, that player draws a card.", "2", "4"),
            Card("Gloomshrieker", "{1}{B}{G}", "Enchantment Creature — Cat Beast",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhen this creature enters, return target permanent card from your " +
                "graveyard to your hand.\nIf this creature would die, exile it instead.", "2", "1"),
            Card("Glorious Anthem", "{1}{W}{W}", "Enchantment",
                "Creatures you control get +1/+1."),
            Card("Glorious End", "{2}{R}", "Instant",
                "End the turn. (Exile all spells and abilities from the stack, including this card. The player whose turn it is discards down to their " +
                "maximum hand size. Damage wears off, and \"this turn\" and \"until end of turn\" effects end.)\nAt the beginning of your next end step, you " +
                "lose the game."),
            Card("Goblin Anarchomancer", "{R}{G}", "Creature — Goblin Shaman",
                "Each spell you cast that's red or green costs {1} less to cast.", "2", "2"),
            Card("Goblin Bombardment", "{1}{R}", "Enchantment",
                "Sacrifice a creature: This enchantment deals 1 damage to any target."),
            Card("Goldspan Dragon", "{3}{R}{R}", "Creature — Dragon",
                "Flying, haste\nWhenever this creature attacks or becomes the target of a spell, create a Treasure token.\nTreasures you control have \"{T}, " +
                "Sacrifice this artifact: Add two mana of any one color.\"", "4", "4"),
            Card("Goreclaw, Terror of Qal Sisma", "{3}{G}", "Legendary Creature — Bear",
                "Creature spells you cast with power 4 or greater cost {2} less to cast.\nWhenever Goreclaw attacks, each creature you control with power 4 or " +
                "greater gets +1/+1 and gains trample until end of turn.", "4", "3"),
            Card("Grand Abolisher", "{W}{W}", "Creature — Human Cleric",
                "During your turn, your opponents can't cast spells or activate abilities of artifacts, creatures, or enchantments.", "2", "2"),
            Card("Grapeshot", "{1}{R}", "Sorcery",
                "Grapeshot deals 1 damage to any target.\nStorm (When you cast this spell, copy it for each spell cast before it this turn. You may choose new " +
                "targets for the copies.)"),
            Card("Grave Pact", "{1}{B}{B}{B}", "Enchantment",
                "Whenever a creature you control dies, each other player sacrifices a creature of their choice."),
            Card("Gravecrawler", "{B}", "Creature — Zombie",
                "This creature can't block.\nYou may cast this card from your graveyard as long as you control a Zombie.", "2", "1"),
            Card("Gray Merchant of Asphodel", "{3}{B}{B}", "Creature — Zombie",
                "When this creature enters, each opponent loses X life, where X is your devotion to black. You gain life equal to the life lost this way. (Each {B} " +
                "in the mana costs of permanents you control counts toward your devotion to black.)", "2", "4"),
            Card("Grazilaxx, Illithid Scholar", "{1}{U}{U}", "Legendary Creature — Horror",
                "Whenever a creature you control becomes blocked, you may return it to its owner's hand.\nWhenever one or more creatures you control deal " +
                "combat damage to a player, draw a card.", "3", "2"),
            Card("Greater Good", "{2}{G}{G}", "Enchantment",
                "Sacrifice a creature: Draw cards equal to the sacrificed creature's power, then discard three cards."),
            Card("Green Sun's Zenith", "{X}{G}", "Sorcery",
                "Search your library for a green creature card with mana value X or less, put it onto the battlefield, then shuffle. Shuffle Green Sun's Zenith " +
                "into its owner's library."),
            Card("Grim Hireling", "{3}{B}", "Creature — Tiefling Rogue",
                "Whenever one or more creatures you control deal combat damage to a player, create two Treasure tokens.\n{B}, Sacrifice X Treasures: Target " +
                "creature gets -X/-X until end of turn. Activate only as a sorcery.", "3", "2"),
            Card("Grizzly Bears", "{1}{G}", "Creature — Bear",
                "", "2", "2"),
            Card("Guardian Project", "{3}{G}", "Enchantment",
                "Whenever a nontoken creature you control enters, if it doesn't have the same name as another creature you control or a creature card in your " +
                "graveyard, draw a card."),
            Card("Gyre Sage", "{1}{G}", "Creature — Elf Druid",
                "Evolve (Whenever a creature you control enters, if that creature has greater power or toughness than this creature, put a +1/+1 counter on this " +
                "creature.)\n{T}: Add {G} for each +1/+1 counter on this creature.", "1", "2"),
            Card("Haliya, Guided by Light", "{2}{W}", "Legendary Creature — Human Soldier",
                "Whenever Haliya or another creature or artifact you control enters, you gain 1 life.\nAt the beginning of your end step, draw a card if " +
                "you've gained 3 or more life this turn.\nWarp {W} (You may cast this card from your hand for its warp cost. Exile this creature at the " +
                "beginning of the next end step, then you may cast it from exile on a later turn.)", "3", "3"),
            Card("Hallowed Fountain", "", "Land — Plains Island",
                "({T}: Add {W} or {U}.)\nAs this land enters, you may pay 2 life. If you don't, it enters tapped."),
            Card("Hammer of Nazahn", "{4}", "Legendary Artifact — Equipment",
                "Whenever Hammer of Nazahn or another Equipment you control enters, you may attach that Equipment to target creature you control.\nEquipped " +
                "creature gets +2/+0 and has indestructible.\nEquip {4}"),
            Card("Harmonic Prodigy", "{1}{R}", "Creature — Human Wizard",
                "Prowess (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)\nIf a triggered ability of a Shaman or another Wizard " +
                "you control triggers, that ability triggers an additional time.", "1", "3"),
            Card("Hearthhull, the Worldseed", "{1}{B}{R}{G}", "Legendary Artifact — Spacecraft",
                "Station (Tap another creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a sorcery. It's an " +
                "artifact creature at 8+.)\n2+ | {1}, {T}, Sacrifice a land: Draw two cards. You may play an additional land this turn.\n8+ | Flying, " +
                "vigilance, haste\nWhenever you sacrifice a land, each opponent loses 2 life.", "6", "7"),
            Card("Healing Salve", "{W}", "Instant",
                "Choose one —\n• Target player gains 3 life.\n• Prevent the next 3 damage that would be dealt to any target this turn."),
            Card("Heliod, Sun-Crowned", "{2}{W}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to white is less than five, Heliod isn't a creature.\nWhenever you gain life, put a +1/+1 counter on " +
                "target creature or enchantment you control.\n{1}{W}: Another target creature gains lifelink until end of turn.", "5", "5"),
            Card("Hellkite Courser", "{4}{R}{R}", "Creature — Dragon",
                "Flying\nWhen this creature enters, you may put a commander you own from the command zone onto the battlefield. It gains haste. Return it to the " +
                "command zone at the beginning of the next end step.", "6", "5"),
            Card("Hellkite Tyrant", "{4}{R}{R}", "Creature — Dragon",
                "Flying, trample\nWhenever this creature deals combat damage to a player, gain control of all artifacts that player controls.\nAt the beginning of " +
                "your upkeep, if you control twenty or more artifacts, you win the game.", "6", "5"),
            Card("Helm of the Host", "{4}", "Legendary Artifact — Equipment",
                "At the beginning of combat on your turn, create a token that's a copy of equipped creature, except the token isn't legendary. That token gains " +
                "haste.\nEquip {5}"),
            Card("Herald of Secret Streams", "{3}{U}", "Creature — Merfolk Warrior",
                "Creatures you control with +1/+1 counters on them can't be blocked.", "2", "3"),
            Card("Heraldic Banner", "{3}", "Artifact",
                "As this artifact enters, choose a color.\nCreatures you control of the chosen color get +1/+0.\n{T}: Add one mana of the chosen color."),
            Card("Herd Heirloom", "{1}{G}", "Artifact",
                "{T}: Add one mana of any color. Spend this mana only to cast a creature spell.\n{T}: Until end of turn, target creature you control with power 4 " +
                "or greater gains trample and \"Whenever this creature deals combat damage to a player, draw a card.\""),
            Card("Hero of Iroas", "{1}{W}", "Creature — Human Soldier",
                "Aura spells you cast cost {1} less to cast.\nHeroic — Whenever you cast a spell that targets this creature, put a +1/+1 counter on this creature.", "2", "2"),
            Card("Hexing Squelcher", "{1}{R}", "Creature — Goblin Sorcerer",
                "This spell can't be countered.\nWard—Pay 2 life.\nSpells you control can't be countered.\nOther creatures you control have \"Ward—Pay 2 life.\"", "2", "2"),
            Card("High Alert", "{1}{W}{U}", "Enchantment",
                "Each creature you control assigns combat damage equal to its toughness rather than its power.\nCreatures you control can attack as though " +
                "they didn't have defender.\n{2}{W}{U}: Untap target creature."),
            Card("High Fae Trickster", "{3}{U}", "Creature — Faerie Wizard",
                "Flash (You may cast this spell any time you could cast an instant.)\nFlying\nYou may cast spells as though they had flash.", "4", "2"),
            Card("High Ground", "{W}", "Enchantment",
                "Each creature you control can block an additional creature each combat."),
            Card("High Tide", "{U}", "Instant",
                "Until end of turn, whenever a player taps an Island for mana, that player adds an additional {U}."),
            Card("Hissing Miasma", "{1}{B}{B}", "Enchantment",
                "Whenever a creature attacks you, its controller loses 1 life."),
            Card("Homeward Path", "", "Land",
                "{T}: Add {C}.\n{T}: Each player gains control of all creatures they own."),
            Card("Horizon Explorer", "{2}{G}", "Creature — Insect Scout",
                "Lands you control enter untapped.\nWhenever you attack a player, create a Lander token. (It's an artifact with \"{2}, {T}, Sacrifice this token: " +
                "Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.\")", "2", "4"),
            Card("Horizon Stone", "{5}", "Artifact",
                "If you would lose unspent mana, that mana becomes colorless instead."),
            Card("Horn of the Mark", "{2}", "Legendary Artifact",
                "Whenever two or more creatures you control attack a player, look at the top five cards of your library. You may reveal a creature card from among " +
                "them and put it into your hand. Put the rest on the bottom of your library in a random order."),
            Card("Hour of Reckoning", "{4}{W}{W}{W}", "Sorcery",
                "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's " +
                "color.)\nDestroy all nontoken creatures."),
            Card("Hullbreaker Horror", "{5}{U}{U}", "Creature — Kraken Horror",
                "Flash\nThis spell can't be countered.\nWhenever you cast a spell, choose up to one —\n• Return target spell you don't control to its owner's " +
                "hand.\n• Return target nonland permanent to its owner's hand.", "7", "8"),
            Card("Humility", "{2}{W}{W}", "Enchantment",
                "All creatures lose all abilities and have base power and toughness 1/1."),
            Card("Hungering Hydra", "{X}{G}", "Creature — Hydra",
                "This creature enters with X +1/+1 counters on it.\nThis creature can't be blocked by more than one creature.\nWhenever this creature is dealt " +
                "damage, put that many +1/+1 counters on it. (It must survive the damage to get the counters.)", "0", "0"),
            Card("Hushbringer", "{1}{W}", "Creature — Faerie",
                "Flying, lifelink\nCreatures entering or dying don't cause abilities to trigger.", "1", "2"),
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
            Card("Illusionist's Bracers", "{2}", "Artifact — Equipment",
                "Whenever an ability of equipped creature is activated, if it isn't a mana ability, copy that ability. You may choose new targets for the " +
                "copy.\nEquip {3}"),
            Card("Imp's Mischief", "{1}{B}", "Instant",
                "Change the target of target spell with a single target. You lose life equal to that spell's mana value."),
            Card("Impulsive Pilferer", "{R}", "Creature — Goblin Pirate",
                "When this creature dies, create a Treasure token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")\nEncore " +
                "{3}{R} ({3}{R}, Exile this card from your graveyard: For each opponent, create a token copy that attacks that opponent this turn if able. They " +
                "gain haste. Sacrifice them at the beginning of the next end step. Activate only as a sorcery.)", "1", "1"),
            Card("Incubation Druid", "{1}{G}", "Creature — Elf Druid",
                "{T}: Add one mana of any type that a land you control could produce. If this creature has a +1/+1 counter on it, add three mana of that type " +
                "instead.\n{3}{G}{G}: Adapt 3. (If this creature has no +1/+1 counters on it, put three +1/+1 counters on it.)", "0", "2"),
            Card("Ingenious Infiltrator", "{2}{U}{B}", "Creature — Vedalken Ninja",
                "Ninjutsu {U}{B} ({U}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever a Ninja you control deals combat damage to a player, draw a card.", "2", "3"),
            Card("Inkshield", "{3}{W}{B}", "Instant",
                "Prevent all combat damage that would be dealt to you this turn. For each 1 damage prevented this way, create a 2/1 white and black Inkling " +
                "creature token with flying."),
            Card("Insatiable Avarice", "{B}", "Sorcery",
                "Spree (Choose one or more additional costs.)\n+ {2} — Search your library for a card, then shuffle and put that card on top.\n+ {B}{B} — Target " +
                "player draws three cards and loses 3 life."),
            Card("Inside Out", "{1}{U/R}", "Instant",
                "Switch target creature's power and toughness until end of turn.\nDraw a card."),
            Card("Inspiring Call", "{2}{G}", "Instant",
                "Draw a card for each creature you control with a +1/+1 counter on it. Those creatures gain indestructible until end of turn. (Damage and effects " +
                "that say \"destroy\" don't destroy them.)"),
            Card("Inspiring Statuary", "{3}", "Artifact",
                "Nonartifact spells you cast have improvise. (Your artifacts can help cast those spells. Each artifact you tap after you're done activating mana " +
                "abilities pays for {1}.)"),
            Card("Into the Flood Maw", "{U}", "Instant",
                "Gift a tapped Fish (You may promise an opponent a gift as you cast this spell. If you do, they create a tapped 1/1 blue Fish creature token " +
                "before its other effects.)\nReturn target creature an opponent controls to its owner's hand. If the gift was promised, instead return target " +
                "nonland permanent an opponent controls to its owner's hand."),
            Card("Jadar, Ghoulcaller of Nephalia", "{1}{B}", "Legendary Creature — Human Wizard",
                "At the beginning of your end step, if you control no creatures with decayed, create a 2/2 black Zombie creature token with decayed. (It can't " +
                "block. When it attacks, sacrifice it at end of combat.)", "1", "1"),
            Card("Jaxis, the Troublemaker", "{3}{R}", "Legendary Creature — Human Warrior",
                "{R}, {T}, Discard a card: Create a token that's a copy of another target creature you control. It gains haste and \"When this token dies, draw a " +
                "card.\" Sacrifice it at the beginning of the next end step. Activate only as a sorcery.\nBlitz {1}{R} (If you cast this spell for its blitz cost, " +
                "it gains haste and \"When this creature dies, draw a card.\" Sacrifice it at the beginning of the next end step.)", "2", "3"),
            Card("Jeska's Will", "{2}{R}", "Sorcery",
                "Choose one. If you control a commander as you cast this spell, you may choose both instead.\n• Add {R} for each card in target opponent's hand.\n• " +
                "Exile the top three cards of your library. You may play them this turn."),
            Card("Joraga Invocation", "{4}{G}{G}", "Sorcery",
                "Each creature you control gets +3/+3 until end of turn and must be blocked this turn if able."),
            Card("Juggernaut", "{4}", "Artifact Creature — Juggernaut",
                "This creature attacks each combat if able.\nThis creature can't be blocked by Walls.", "5", "3"),
            Card("K'rrik, Son of Yawgmoth", "{4}{B/P}{B/P}{B/P}", "Legendary Creature — Phyrexian Horror Minion",
                "({B/P} can be paid with either {B} or 2 life.)\nLifelink\nFor each {B} in a cost, you may pay 2 life rather than pay that mana.\nWhenever you " +
                "cast a black spell, put a +1/+1 counter on K'rrik.", "2", "2"),
            Card("Kami of Whispered Hopes", "{2}{G}", "Creature — Spirit",
                "If one or more +1/+1 counters would be put on a permanent you control, that many plus one +1/+1 counters are put on that permanent instead.\n{T}: " +
                "Add X mana of any one color, where X is this creature's power.", "1", "1"),
            Card("Kappa Cannoneer", "{5}{U}", "Artifact Creature — Turtle Warrior",
                "Improvise (Your artifacts can help cast this spell. Each artifact you tap after you're done activating mana abilities pays for {1}.)\nWard " +
                "{4}\nWhenever this creature or another artifact you control enters, put a +1/+1 counter on this creature. It can't be blocked this turn.", "4", "4"),
            Card("Kardur, Doomscourge", "{2}{B}{R}", "Legendary Creature — Demon Berserker",
                "When Kardur enters, until your next turn, creatures your opponents control attack each combat if able and attack a player other than you if " +
                "able.\nWhenever an attacking creature dies, each opponent loses 1 life and you gain 1 life.", "4", "3"),
            Card("Karmic Guide", "{3}{W}{W}", "Creature — Angel Spirit",
                "Flying, protection from black\nEcho {3}{W}{W} (At the beginning of your upkeep, if this came under your control since the beginning of your last " +
                "upkeep, sacrifice it unless you pay its echo cost.)\nWhen this creature enters, return target creature card from your graveyard to the battlefield.", "2", "2"),
            Card("Kediss, Emberclaw Familiar", "{1}{R}", "Legendary Creature — Elemental Lizard",
                "Whenever a commander you control deals combat damage to an opponent, it deals that much damage to each other opponent.\nPartner (You can have two " +
                "commanders if both have partner.)", "1", "1"),
            Card("Kenrith's Transformation", "{1}{G}", "Enchantment — Aura",
                "Enchant creature\nWhen this Aura enters, draw a card.\nEnchanted creature loses all abilities and is a green Elk creature with base power and " +
                "toughness 3/3. (It loses all other card types and creature types.)"),
            Card("Kitchen Finks", "{1}{G/W}{G/W}", "Creature — Ouphe",
                "When this creature enters, you gain 2 life.\nPersist (When this creature dies, if it had no -1/-1 counters on it, return it to the " +
                "battlefield under its owner's control with a -1/-1 counter on it.)", "3", "2"),
            Card("Klauth, Unrivaled Ancient", "{5}{R}{G}", "Legendary Creature — Dragon",
                "Flying, haste\nWhenever Klauth attacks, add X mana in any combination of colors, where X is the total power of attacking creatures. Spend " +
                "this mana only to cast spells. Until end of turn, you don't lose this mana as steps and phases end.", "4", "4"),
            Card("Knight of the White Orchid", "{W}{W}", "Creature — Human Knight",
                "First strike\nWhen this creature enters, if an opponent controls more lands than you, you may search your library for a Plains card, put it onto " +
                "the battlefield, then shuffle.", "2", "2"),
            Card("Kodama of the East Tree", "{4}{G}{G}", "Legendary Creature — Spirit",
                "Reach\nWhenever another permanent you control enters, if it wasn't put onto the battlefield with this ability, you may put a permanent card with " +
                "equal or lesser mana value from your hand onto the battlefield.\nPartner (You can have two commanders if both have partner.)", "6", "6"),
            Card("Koma, Cosmos Serpent", "{3}{G}{G}{U}{U}", "Legendary Creature — Serpent",
                "This spell can't be countered.\nAt the beginning of each upkeep, create a 3/3 blue Serpent creature token named Koma's Coil.\nSacrifice another " +
                "Serpent: Choose one —\n• Tap target permanent. Its activated abilities can't be activated this turn.\n• Koma gains indestructible until end of " +
                "turn.", "6", "6"),
            Card("Kormus Bell", "{4}", "Artifact",
                "All Swamps are 1/1 black creatures that are still lands."),
            Card("Krenko, Tin Street Kingpin", "{2}{R}", "Legendary Creature — Goblin",
                "Whenever Krenko attacks, put a +1/+1 counter on it, then create a number of 1/1 red Goblin creature tokens equal to Krenko's power.", "1", "2"),
            Card("Krosan Grip", "{2}{G}", "Instant",
                "Split second (As long as this spell is on the stack, players can't cast spells or activate abilities that aren't mana abilities.)\nDestroy target " +
                "artifact or enchantment."),
            Card("Kutzil, Malamet Exemplar", "{1}{G}{W}", "Legendary Creature — Cat Warrior",
                "Your opponents can't cast spells during your turn.\nWhenever one or more creatures you control each with power greater than its base power deals " +
                "combat damage to a player, draw a card.", "3", "3"),
            Card("Laboratory Maniac", "{2}{U}", "Creature — Human Wizard",
                "If you would draw a card while your library has no cards in it, you win the game instead.", "2", "2"),
            Card("Land Tax", "{W}", "Enchantment",
                "At the beginning of your upkeep, if an opponent controls more lands than you, you may search your library for up to three basic land cards, reveal " +
                "them, put them into your hand, then shuffle."),
            Card("Last March of the Ents", "{6}{G}{G}", "Sorcery",
                "This spell can't be countered.\nDraw cards equal to the greatest toughness among creatures you control, then put any number of creature cards from " +
                "your hand onto the battlefield."),
            Card("Leaf-Crowned Visionary", "{G}{G}", "Creature — Elf Druid",
                "Other Elves you control get +1/+1.\nWhenever you cast an Elf spell, you may pay {G}. If you do, draw a card.", "1", "1"),
            Card("Ledger Shredder", "{1}{U}", "Creature — Bird Advisor",
                "Flying\nWhenever a player casts their second spell each turn, this creature connives. (Draw a card, then discard a card. If you discarded a " +
                "nonland card, put a +1/+1 counter on this creature.)", "1", "3"),
            Card("Leyline of Anticipation", "{2}{U}{U}", "Enchantment",
                "If this card is in your opening hand, you may begin the game with it on the battlefield.\nYou may cast spells as though they had flash."),
            Card("Leyline of Punishment", "{2}{R}{R}", "Enchantment",
                "If this card is in your opening hand, you may begin the game with it on the battlefield.\nPlayers can't gain life.\nDamage can't be " +
                "prevented."),
            Card("Leyline of the Void", "{2}{B}{B}", "Enchantment",
                "If this card is in your opening hand, you may begin the game with it on the battlefield.\nIf a card would be put into an opponent's " +
                "graveyard from anywhere, exile it instead."),
            Card("Liesa, Forgotten Archangel", "{2}{W}{W}{B}", "Legendary Creature — Angel",
                "Flying, lifelink\nWhenever another nontoken creature you control dies, return that card to its owner's hand at the beginning of the next end " +
                "step.\nIf a creature an opponent controls would die, exile it instead.", "4", "5"),
            Card("Lightning Bolt", "{R}", "Instant",
                "Lightning Bolt deals 3 damage to any target."),
            Card("Lion Sash", "{1}{W}", "Artifact Creature — Equipment Cat",
                "{W}: Exile target card from a graveyard. If it was a permanent card, put a +1/+1 counter on this permanent.\nEquipped creature gets +1/+1 for " +
                "each +1/+1 counter on this Equipment.\nReconfigure {2} ({2}: Attach to target creature you control; or unattach from a creature. Reconfigure only " +
                "as a sorcery. While attached, this isn't a creature.)", "1", "1"),
            Card("Lion's Eye Diamond", "{0}", "Artifact",
                "Discard your hand, Sacrifice this artifact: Add three mana of any one color. Activate only as an instant."),
            Card("Liquimetal Torque", "{2}", "Artifact",
                "{T}: Add {C}.\n{T}: Target nonland permanent becomes an artifact in addition to its other types until end of turn."),
            Card("Living Death", "{3}{B}{B}", "Sorcery",
                "Each player exiles all creature cards from their graveyard, then sacrifices all creatures they control, then puts all cards they exiled this way " +
                "onto the battlefield."),
            Card("Living Plane", "{2}{G}{G}", "World Enchantment",
                "All lands are 1/1 creatures that are still lands."),
            Card("Living Terrain", "{2}{G}{G}", "Enchantment — Aura",
                "Enchant land\nEnchanted land is a 5/6 green Treefolk creature that's still a land."),
            Card("Llanowar Elves", "{G}", "Creature — Elf Druid",
                "{T}: Add {G}.", "1", "1"),
            Card("Loran of the Third Path", "{2}{W}", "Legendary Creature — Human Artificer",
                "Vigilance\nWhen Loran enters, destroy up to one target artifact or enchantment.\n{T}: You and target opponent each draw a card.", "2", "1"),
            Card("Lotho, Corrupt Shirriff", "{W}{B}", "Legendary Creature — Halfling Rogue",
                "Whenever a player casts their second spell each turn, you lose 1 life and create a Treasure token. (It's an artifact with \"{T}, Sacrifice this " +
                "token: Add one mana of any color.\")", "2", "1"),
            Card("Loyal Apprentice", "{1}{R}", "Creature — Human Artificer",
                "Haste\nLieutenant — At the beginning of combat on your turn, if you control your commander, create a 1/1 colorless Thopter artifact creature token " +
                "with flying. That token gains haste until end of turn.", "2", "1"),
            Card("Lure", "{1}{G}{G}", "Enchantment — Aura",
                "Enchant creature\nAll creatures able to block enchanted creature do so."),
            Card("Maddening Cacophony", "{1}{U}", "Sorcery",
                "Kicker {3}{U}\nEach opponent mills eight cards. If this spell was kicked, instead each opponent mills half their library, rounded up."),
            Card("Maelstrom Nexus", "{W}{U}{B}{R}{G}", "Enchantment",
                "The first spell you cast each turn has cascade. (When you cast your first spell, exile cards from the top of your library until you exile a " +
                "nonland card that costs less. You may cast it without paying its mana cost. Put the exiled cards on the bottom in a random order.)"),
            Card("Mana Drain", "{U}{U}", "Instant",
                "Counter target spell. At the beginning of your next main phase, add an amount of {C} equal to that spell's mana value."),
            Card("Mana Geyser", "{3}{R}{R}", "Sorcery",
                "Add {R} for each tapped land your opponents control."),
            Card("Mana Vault", "{1}", "Artifact",
                "This artifact doesn't untap during your untap step.\nAt the beginning of your upkeep, you may pay {4}. If you do, untap this artifact.\nAt the " +
                "beginning of your draw step, if this artifact is tapped, it deals 1 damage to you.\n{T}: Add {C}{C}{C}."),
            Card("Manabarbs", "{3}{R}", "Enchantment",
                "Whenever a player taps a land for mana, this enchantment deals 1 damage to that player."),
            Card("Mangara, the Diplomat", "{3}{W}", "Legendary Creature — Human Cleric",
                "Lifelink\nWhenever an opponent attacks with creatures, if two or more of those creatures are attacking you and/or planeswalkers you control, draw " +
                "a card.\nWhenever an opponent casts their second spell each turn, draw a card.", "2", "4"),
            Card("March of the Machines", "{3}{U}", "Enchantment",
                "Each noncreature artifact is an artifact creature with power and toughness each equal to its mana value. (Equipment that's a creature can't " +
                "equip a creature.)"),
            Card("March of the World Ooze", "{3}{G}{G}{G}", "Enchantment",
                "Creatures you control have base power and toughness 6/6 and are Oozes in addition to their other types.\nWhenever an opponent casts a " +
                "spell, if it's not their turn, you create a 3/3 green Elephant creature token."),
            Card("Marionette Apprentice", "{1}{B}", "Creature — Human Artificer",
                "Fabricate 1 (When this creature enters, put a +1/+1 counter on it or create a 1/1 colorless Servo artifact creature token.)\nWhenever another " +
                "creature or artifact you control is put into a graveyard from the battlefield, each opponent loses 1 life.", "1", "2"),
            Card("Marisi, Breaker of the Coil", "{1}{R}{G}{W}", "Legendary Creature — Cat Warrior",
                "Your opponents can't cast spells during combat.\nWhenever a creature you control deals combat damage to a player, goad each creature that player " +
                "controls. (Until your next turn, those creatures attack each combat if able and attack a player other than you if able.)", "5", "4"),
            Card("Marshals' Pathcruiser", "{3}", "Artifact — Vehicle",
                "When this Vehicle enters, search your library for a basic land card, reveal it, put it into your hand, then shuffle.\nExhaust — " +
                "{W}{U}{B}{R}{G}: This Vehicle becomes an artifact creature. Put two +1/+1 counters on it. (Activate each exhaust ability only once.)\nCrew 5", "6", "5"),
            Card("Martyr's Cause", "{2}{W}", "Enchantment",
                "Sacrifice a creature: The next time a source of your choice would deal damage to any target this turn, prevent that damage."),
            Card("Massacre Girl", "{3}{B}{B}", "Legendary Creature — Human Assassin",
                "Menace\nWhen Massacre Girl enters, each other creature gets -1/-1 until end of turn. Whenever a creature dies this turn, each creature other than " +
                "Massacre Girl gets -1/-1 until end of turn.", "4", "4"),
            Card("Maze of Ith", "", "Land",
                "{T}: Untap target attacking creature. Prevent all combat damage that would be dealt to and dealt by that creature this turn."),
            Card("Meditate", "{2}{U}", "Instant",
                "Draw four cards. You skip your next turn."),
            Card("Melira, Sylvok Outcast", "{1}{G}", "Legendary Creature — Human Scout",
                "You can't get poison counters.\nCreatures you control can't have -1/-1 counters put on them.\nCreatures your opponents control lose infect.", "2", "2"),
            Card("Memorial Vault", "{3}{R}", "Artifact",
                "{T}, Sacrifice another artifact: Exile the top X cards of your library, where X is one plus the mana value of the sacrificed artifact. You " +
                "may play those cards this turn."),
            Card("Mendicant Core, Guidelight", "{W}{U}", "Legendary Artifact Creature — Robot",
                "Mendicant Core's power is equal to the number of artifacts you control.\nStart your engines! (If you have no speed, it starts at 1. It " +
                "increases once on each of your turns when an opponent loses life. Max speed is 4.)\nMax speed — Whenever you cast an artifact spell, you " +
                "may pay {1}. If you do, copy it. (The copy becomes a token.)", "*", "3"),
            Card("Meren of Clan Nel Toth", "{2}{B}{G}", "Legendary Creature — Human Shaman",
                "Whenever another creature you control dies, you get an experience counter.\nAt the beginning of your end step, choose target creature card in " +
                "your graveyard. If that card's mana value is less than or equal to the number of experience counters you have, return it to the battlefield. " +
                "Otherwise, put it into your hand.", "3", "4"),
            Card("Merry, Esquire of Rohan", "{R}{W}", "Legendary Creature — Halfling Knight",
                "Haste\nMerry has first strike as long as it's equipped.\nWhenever you attack with Merry and another legendary creature, draw a card.", "2", "2"),
            Card("Metalwork Colossus", "{11}", "Artifact Creature — Construct",
                "This spell costs {X} less to cast, where X is the total mana value of noncreature artifacts you control.\nSacrifice two artifacts: Return this " +
                "card from your graveyard to your hand.", "10", "10"),
            Card("Midnight Clock", "{2}{U}", "Artifact",
                "{T}: Add {U}.\n{2}{U}: Put an hour counter on this artifact.\nAt the beginning of each upkeep, put an hour counter on this artifact.\nWhen the " +
                "twelfth hour counter is put on this artifact, shuffle your hand and graveyard into your library, then draw seven cards. Exile this artifact."),
            Card("Mikaeus, the Unhallowed", "{3}{B}{B}{B}", "Legendary Creature — Zombie Cleric",
                "Intimidate (This creature can't be blocked except by artifact creatures and/or creatures that share a color with it.)\nWhenever a Human deals " +
                "damage to you, destroy it.\nOther non-Human creatures you control get +1/+1 and have undying. (When a creature with undying dies, if it had no " +
                "+1/+1 counters on it, return it to the battlefield under its owner's control with a +1/+1 counter on it.)", "5", "5"),
            Card("Minas Tirith", "", "Legendary Land",
                "Minas Tirith enters tapped unless you control a legendary creature.\n{T}: Add {W}.\n{1}{W}, {T}: Draw a card. Activate only if you attacked with " +
                "two or more creatures this turn."),
            Card("Mindbreak Trap", "{2}{U}{U}", "Instant — Trap",
                "If an opponent cast three or more spells this turn, you may pay {0} rather than pay this spell's mana cost.\nExile any number of target spells."),
            Card("Mines of Moria", "", "Legendary Land",
                "Mines of Moria enters tapped unless you control a legendary creature.\n{T}: Add {R}.\n{3}{R}, {T}, Exile three cards from your graveyard: Create " +
                "two Treasure tokens."),
            Card("Mirage Mirror", "{3}", "Artifact",
                "{2}: This artifact becomes a copy of target artifact, creature, enchantment, or land until end of turn."),
            Card("Mirari's Wake", "{3}{G}{W}", "Enchantment",
                "Creatures you control get +1/+1.\nWhenever you tap a land for mana, add one mana of any type that land produced."),
            Card("Mirkwood Bats", "{3}{B}", "Creature — Bat",
                "Flying\nWhenever you create or sacrifice a token, each opponent loses 1 life.", "2", "3"),
            Card("Mirrodin Besieged", "{2}{U}", "Enchantment",
                "As this enchantment enters, choose Mirran or Phyrexian.\n• Mirran — Whenever you cast an artifact spell, create a 1/1 colorless Myr artifact " +
                "creature token.\n• Phyrexian — At the beginning of your end step, draw a card, then discard a card. Then if there are fifteen or more artifact " +
                "cards in your graveyard, target opponent loses the game."),
            Card("Mirror Gallery", "{5}", "Artifact",
                "The \"legend rule\" doesn't apply."),
            Card("Mistrise Village", "", "Land",
                "This land enters tapped unless you control a Mountain or a Forest.\n{T}: Add {U}.\n{U}, {T}: The next spell you cast this turn can't be countered."),
            Card("Mithril Coat", "{3}", "Legendary Artifact — Equipment",
                "Flash\nIndestructible\nWhen Mithril Coat enters, attach it to target legendary creature you control.\nEquipped creature has " +
                "indestructible.\nEquip {3}"),
            Card("Mogis, God of Slaughter", "{2}{B}{R}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to black and red is less than seven, Mogis isn't a creature.\nAt the beginning of each opponent's " +
                "upkeep, Mogis deals 2 damage to that player unless they sacrifice a creature of their choice.", "7", "5"),
            Card("Monologue Tax", "{2}{W}", "Enchantment",
                "Whenever an opponent casts their second spell each turn, you create a Treasure token."),
            Card("Monstrous Rage", "{R}", "Instant",
                "Target creature gets +2/+0 until end of turn. Create a Monster Role token attached to it. (If you control another Role on it, put that one into " +
                "the graveyard. Enchanted creature gets +1/+1 and has trample.)"),
            Card("Monument to Endurance", "{3}", "Artifact",
                "Whenever you discard a card, choose one that hasn't been chosen this turn —\n• Draw a card.\n• Create a Treasure token.\n• Each opponent loses 3 " +
                "life."),
            Card("Morbid Opportunist", "{2}{B}", "Creature — Human Rogue",
                "Whenever one or more other creatures die, draw a card. This ability triggers only once each turn.", "1", "3"),
            Card("Mossborn Hydra", "{2}{G}", "Creature — Elemental Hydra",
                "Trample (This creature can deal excess combat damage to the player or planeswalker it's attacking.)\nThis creature enters with a +1/+1 counter on " +
                "it.\nLandfall — Whenever a land you control enters, double the number of +1/+1 counters on this creature.", "0", "0"),
            Card("Mosswort Bridge", "", "Land",
                "Hideaway 4 (When this land enters, look at the top four cards of your library, exile one face down, then put the rest on the bottom in a random " +
                "order.)\nThis land enters tapped.\n{T}: Add {G}.\n{G}, {T}: You may play the exiled card without paying its mana cost if creatures you control " +
                "have total power 10 or greater."),
            Card("Mother of Runes", "{W}", "Creature — Human Cleric",
                "{T}: Target creature you control gains protection from the color of your choice until end of turn.", "1", "1"),
            Card("Mountain", "", "Basic Land — Mountain",
                "({T}: Add {R}.)"),
            Card("Mox Amber", "{0}", "Legendary Artifact",
                "{T}: Add one mana of any color among legendary creatures and planeswalkers you control."),
            Card("Muddle the Mixture", "{U}{U}", "Instant",
                "Counter target instant or sorcery spell.\nTransmute {1}{U}{U} ({1}{U}{U}, Discard this card: Search your library for a card with the same mana " +
                "value as this card, reveal it, put it into your hand, then shuffle. Transmute only as a sorcery.)"),
            Card("Muldrotha, the Gravetide", "{3}{B}{G}{U}", "Legendary Creature — Elemental Avatar",
                "During each of your turns, you may play a land and cast a permanent spell of each permanent type from your graveyard. (If a card has multiple " +
                "permanent types, choose one as you play it.)", "6", "6"),
            Card("Muraganda Petroglyphs", "{3}{G}", "Enchantment",
                "Creatures with no abilities get +2/+2."),
            Card("Muraganda Raceway", "", "Land",
                "Start your engines! (If you have no speed, it starts at 1. It increases once on each of your turns when an opponent loses life. Max speed is " +
                "4.)\n{T}: Add {C}.\nMax speed — {T}: Add {C}{C}."),
            Card("Mutavault", "", "Land",
                "{T}: Add {C}.\n{1}: This land becomes a 2/2 creature with all creature types until end of turn. It's still a land."),
            Card("Mycosynth Golem", "{11}", "Artifact Creature — Golem",
                "Affinity for artifacts (This spell costs {1} less to cast for each artifact you control.)\nArtifact creature spells you cast have affinity for " +
                "artifacts. (They cost {1} less to cast for each artifact you control.)", "4", "5"),
            Card("Myr Battlesphere", "{7}", "Artifact Creature — Myr Construct",
                "When this creature enters, create four 1/1 colorless Myr artifact creature tokens.\nWhenever this creature attacks, you may tap X untapped Myr " +
                "you control. If you do, this creature gets +X/+0 until end of turn and deals X damage to the player or planeswalker it's attacking.", "4", "7"),
            Card("Myriad Landscape", "", "Land",
                "This land enters tapped.\n{T}: Add {C}.\n{2}, {T}, Sacrifice this land: Search your library for up to two basic land cards that share a land type, " +
                "put them onto the battlefield tapped, then shuffle."),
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
            Card("Narset's Reversal", "{U}{U}", "Instant",
                "Copy target instant or sorcery spell, then return it to its owner's hand. You may choose new targets for the copy."),
            Card("Necropotence", "{B}{B}{B}", "Enchantment",
                "Skip your draw step.\nWhenever you discard a card, exile that card from your graveyard.\nPay 1 life: Exile the top card of your library face down. " +
                "Put that card into your hand at the beginning of your next end step."),
            Card("Neheb, the Eternal", "{3}{R}{R}", "Legendary Creature — Zombie Minotaur Warrior",
                "Afflict 3 (Whenever this creature becomes blocked, defending player loses 3 life.)\nAt the beginning of each of your postcombat main phases, add " +
                "{R} for each 1 life your opponents have lost this turn.", "4", "6"),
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
            Card("Nettlecyst", "{3}", "Artifact — Equipment",
                "Living weapon (When this Equipment enters, create a 0/0 black Phyrexian Germ creature token, then attach this to it.)\nEquipped creature gets " +
                "+1/+1 for each artifact and/or enchantment you control.\nEquip {2}"),
            Card("Nine Lives", "{1}{W}{W}", "Enchantment",
                "Hexproof\nIf a source would deal damage to you, prevent that damage and put an incarnation counter on this enchantment.\nWhen there are " +
                "nine or more incarnation counters on this enchantment, exile it.\nWhen this enchantment leaves the battlefield, you lose the game."),
            Card("Nicanzil, Current Conductor", "{G}{U}", "Legendary Creature — Merfolk Scout",
                "Whenever a creature you control explores a land card, you may put a land card from your hand onto the battlefield tapped.\nWhenever a creature " +
                "you control explores a nonland card, put a +1/+1 counter on Nicanzil.", "2", "3"),
            Card("Noble Hierarch", "{G}", "Creature — Human Druid",
                "Exalted (Whenever a creature you control attacks alone, that creature gets +1/+1 until end of turn.)\n{T}: Add {G}, {W}, or {U}.", "0", "1"),
            Card("Norin the Wary", "{R}", "Legendary Creature — Human Warrior",
                "When a player casts a spell or a creature attacks, exile Norin. Return it to the battlefield under its owner's control at the beginning of the " +
                "next end step.", "2", "1"),
            Card("Notion Thief", "{2}{U}{B}", "Creature — Human Rogue",
                "Flash\nIf an opponent would draw a card except the first one they draw in each of their draw steps, instead that player skips that draw and you " +
                "draw a card.", "3", "1"),
            Card("Noxious Gearhulk", "{4}{B}{B}", "Artifact Creature — Construct",
                "Menace\nWhen this creature enters, you may destroy another target creature. If a creature is destroyed this way, you gain life equal to its " +
                "toughness.", "5", "4"),
            Card("Nykthos, Shrine to Nyx", "", "Legendary Land",
                "{T}: Add {C}.\n{2}, {T}: Choose a color. Add an amount of mana of that color equal to your devotion to that color. (Your devotion to a color is " +
                "the number of mana symbols of that color in the mana costs of permanents you control.)"),
            Card("Nyxbloom Ancient", "{4}{G}{G}{G}", "Enchantment Creature — Elemental",
                "Trample\nIf you tap a permanent for mana, it produces three times as much of that mana instead.", "5", "5"),
            Card("Obeka, Brute Chronologist", "{1}{U}{B}{R}", "Legendary Creature — Ogre Wizard",
                "{T}: The player whose turn it is may end the turn. (Exile all spells and abilities from the stack. The player whose turn it is discards down" +
                " to their maximum hand size. Damage wears off, and \"this turn\" and \"until end of turn\" effects end.)", "3", "4"),
            Card("Omniscience", "{7}{U}{U}{U}", "Enchantment",
                "You may cast spells from your hand without paying their mana costs."),
            Card("Oni-Cult Anvil", "{B}{R}", "Artifact",
                "Whenever one or more artifacts you control leave the battlefield during your turn, create a 1/1 colorless Construct artifact creature token. This " +
                "ability triggers only once each turn.\n{T}, Sacrifice an artifact: This artifact deals 1 damage to each opponent. You gain 1 life."),
            Card("Opalescence", "{2}{W}{W}", "Enchantment",
                "Each other non-Aura enchantment is a creature in addition to its other types and has base power and base toughness each equal to its mana " +
                "value."),
            Card("Oracle of Mul Daya", "{3}{G}", "Creature — Elf Shaman",
                "You may play an additional land on each of your turns.\nPlay with the top card of your library revealed.\nYou may play lands from the top of your " +
                "library.", "2", "2"),
            Card("Oran-Rief, the Vastwood", "", "Land",
                "This land enters tapped.\n{T}: Add {G}.\n{T}: Put a +1/+1 counter on each green creature that entered this turn."),
            Card("Orcish Bowmasters", "{1}{B}", "Creature — Orc Archer",
                "Flash\nWhen this creature enters and whenever an opponent draws a card except the first one they draw in each of their draw steps, this creature " +
                "deals 1 damage to any target. Then amass Orcs 1.", "1", "1"),
            Card("Otawara, Soaring City", "", "Legendary Land",
                "{T}: Add {U}.\nChannel — {3}{U}, Discard this card: Return target artifact, creature, enchantment, or planeswalker to its owner's hand. This " +
                "ability costs {1} less to activate for each legendary creature you control."),
            Card("Outcaster Trailblazer", "{2}{G}", "Creature — Human Druid",
                "When this creature enters, add one mana of any color.\nWhenever another creature you control with power 4 or greater enters, draw a card.\nPlot " +
                "{2}{G} (You may pay {2}{G} and exile this card from your hand. Cast it as a sorcery on a later turn without paying its mana cost. Plot only as a " +
                "sorcery.)", "4", "2"),
            Card("Outpost Siege", "{3}{R}", "Enchantment",
                "As this enchantment enters, choose Khans or Dragons.\n• Khans — At the beginning of your upkeep, exile the top card of your library. Until " +
                "end of turn, you may play that card.\n• Dragons — Whenever a creature you control leaves the battlefield, this enchantment deals 1 damage " +
                "to any target."),
            Card("Overwhelming Stampede", "{3}{G}{G}", "Sorcery",
                "Until end of turn, creatures you control gain trample and get +X/+X, where X is the greatest power among creatures you control."),
            Card("Pact of Negation", "{0}", "Instant",
                "Counter target spell.\nAt the beginning of your next upkeep, pay {3}{U}{U}. If you don't, you lose the game."),
            Card("Padeem, Consul of Innovation", "{3}{U}", "Legendary Creature — Vedalken Artificer",
                "Artifacts you control have hexproof. (They can't be the targets of spells or abilities your opponents control.)\nAt the beginning of your upkeep, " +
                "if you control the artifact with the greatest mana value or tied for the greatest mana value, draw a card.", "1", "4"),
            Card("Palace Guard", "{2}{W}", "Creature — Human Soldier",
                "This creature can block any number of creatures.", "1", "4"),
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
            Card("Parallel Lives", "{3}{G}", "Enchantment",
                "If an effect would create one or more tokens under your control, it creates twice that many of those tokens instead."),
            Card("Pariah", "{2}{W}", "Enchantment — Aura",
                "Enchant creature\nAll damage that would be dealt to you is dealt to enchanted creature instead."),
            Card("Pariah's Shield", "{5}", "Artifact — Equipment",
                "All damage that would be dealt to you is dealt to equipped creature instead.\nEquip {3}"),
            Card("Path of Ancestry", "", "Land",
                "This land enters tapped.\n{T}: Add one mana of any color in your commander's color identity. When that mana is spent to cast a creature spell that " +
                "shares a creature type with your commander, scry 1. (Look at the top card of your library. You may put that card on the bottom.)"),
            Card("Patriarch's Bidding", "{3}{B}{B}", "Sorcery",
                "Each player chooses a creature type. Each player returns all creature cards of a type chosen this way from their graveyard to the battlefield."),
            Card("Pearl-Ear, Imperial Advisor", "{1}{W}{W}", "Legendary Creature — Fox Advisor",
                "Lifelink\nEnchantment spells you cast have affinity for Auras. (They cost {1} less to cast for each Aura you control.)\nWhenever you cast " +
                "an Aura spell that targets a modified permanent you control, draw a card. (Equipment, Auras you control, and counters are modifications.)", "3", "4"),
            Card("Peregrin Took", "{2}{G}", "Legendary Creature — Halfling Citizen",
                "If one or more tokens would be created under your control, those tokens plus an additional Food token are created instead. (It's an artifact with " +
                "\"{2}, {T}, Sacrifice this token: You gain 3 life.\")\nSacrifice three Foods: Draw a card.", "2", "3"),
            Card("Peregrine Drake", "{4}{U}", "Creature — Drake",
                "Flying\nWhen this creature enters, untap up to five lands.", "2", "3"),
            Card("Persistent Petitioners", "{1}{U}", "Creature — Human Advisor",
                "{1}, {T}: Target player mills a card. (They put the top card of their library into their graveyard.)\nTap four untapped Advisors you control: " +
                "Target player mills twelve cards.\nA deck can have any number of cards named Persistent Petitioners.", "1", "3"),
            Card("Pest Infestation", "{X}{X}{G}", "Sorcery",
                "Destroy up to X target artifacts and/or enchantments. Create twice X 1/1 black and green Pest creature tokens with \"When this token dies, you " +
                "gain 1 life.\""),
            Card("Peter Parker's Camera", "{1}", "Artifact",
                "This artifact enters with three film counters on it.\n{2}, {T}, Remove a film counter from this artifact: Copy target activated or triggered " +
                "ability you control. You may choose new targets for the copy."),
            Card("Phelia, Exuberant Shepherd", "{1}{W}", "Legendary Creature — Dog",
                "Flash\nWhenever Phelia attacks, exile up to one other target nonland permanent. At the beginning of the next end step, return that card to the " +
                "battlefield under its owner's control. If it entered under your control, put a +1/+1 counter on Phelia.", "2", "2"),
            Card("Phial of Galadriel", "{3}", "Legendary Artifact",
                "If you would draw a card while you have no cards in hand, draw two cards instead.\nIf you would gain life while you have 5 or less life, you gain " +
                "twice that much life instead.\n{T}: Add one mana of any color."),
            Card("Phyrexian Obliterator", "{B}{B}{B}{B}", "Creature — Phyrexian Horror",
                "Trample\nWhenever a source deals damage to this creature, that source's controller sacrifices that many permanents of their choice.", "5", "5"),
            Card("Phyrexian Unlife", "{2}{W}", "Enchantment",
                "You don't lose the game for having 0 or less life.\nAs long as you have 0 or less life, all damage is dealt to you as though its source " +
                "had infect. (Damage is dealt to you in the form of poison counters.)"),
            Card("Pia Nalaar, Consul of Revival", "{R}{W}", "Legendary Creature — Human Artificer",
                "Thopters you control have haste.\nWhenever you play a land from exile or cast a spell from exile, create a 1/1 colorless Thopter artifact " +
                "creature token with flying.", "2", "3"),
            Card("Plaguecrafter", "{2}{B}", "Creature — Human Shaman",
                "When this creature enters, each player sacrifices a creature or planeswalker of their choice. Each player who can't discards a card.", "3", "2"),
            Card("Planar Genesis", "{G}{U}", "Instant",
                "Look at the top four cards of your library. You may put a land card from among them onto the battlefield tapped. If you don't, put a card from " +
                "among them into your hand. Put the rest on the bottom of your library in a random order."),
            Card("Plaza of Heroes", "", "Land",
                "{T}: Add {C}.\n{T}: Add one mana of any color. Spend this mana only to cast a legendary spell.\n{T}: Add one mana of any color among legendary " +
                "permanents you control.\n{3}, {T}, Exile this land: Target legendary creature gains hexproof and indestructible until end of turn."),
            Card("Praetor's Grasp", "{1}{B}{B}", "Sorcery",
                "Search target opponent's library for a card and exile it face down. Then that player shuffles. You may play that card for as long as it remains " +
                "exiled."),
            Card("Primal Vigor", "{4}{G}", "Enchantment",
                "If one or more tokens would be created, twice that many of those tokens are created instead.\nIf one or more +1/+1 counters would be put on a " +
                "creature, twice that many +1/+1 counters are put on that creature instead."),
            Card("Prized Unicorn", "{3}{G}", "Creature — Unicorn",
                "All creatures able to block this creature do so.", "2", "2"),
            Card("Professional Face-Breaker", "{2}{R}", "Creature — Human Warrior",
                "Menace\nWhenever one or more creatures you control deal combat damage to a player, create a Treasure token.\nSacrifice a Treasure: Exile the top " +
                "card of your library. You may play that card this turn.", "2", "3"),
            Card("Propaganda", "{2}{U}", "Enchantment",
                "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."),
            Card("Prosper, Tome-Bound", "{2}{B}{R}", "Legendary Creature — Tiefling Warlock",
                "Deathtouch\nMystic Arcanum — At the beginning of your end step, exile the top card of your library. Until the end of your next turn, you may play " +
                "that card.\nPact Boon — Whenever you play a card from exile, create a Treasure token.", "1", "4"),
            Card("Protean Hulk", "{5}{G}{G}", "Creature — Beast",
                "When this creature dies, search your library for any number of creature cards with total mana value 6 or less, put them onto the battlefield, " +
                "then shuffle.", "6", "6"),
            Card("Protean Hydra", "{X}{G}", "Creature — Hydra",
                "This creature enters with X +1/+1 counters on it.\nIf damage would be dealt to this creature, prevent that damage and remove that many " +
                "+1/+1 counters from it.\nWhenever a +1/+1 counter is removed from this creature, put two +1/+1 counters on it at the beginning of the " +
                "next end step.", "0", "0"),
            Card("Puresteel Paladin", "{W}{W}", "Creature — Human Knight",
                "Whenever an Equipment you control enters, you may draw a card.\nMetalcraft — Equipment you control have equip {0} as long as you control three or " +
                "more artifacts.", "2", "2"),
            Card("Purphoros, God of the Forge", "{3}{R}", "Legendary Enchantment Creature — God",
                "Indestructible\nAs long as your devotion to red is less than five, Purphoros isn't a creature.\nWhenever another creature you control enters, " +
                "Purphoros deals 2 damage to each opponent.\n{2}{R}: Creatures you control get +1/+0 until end of turn.", "6", "5"),
            Card("Pyroblast", "{R}", "Instant",
                "Choose one —\n• Counter target spell if it's blue.\n• Destroy target permanent if it's blue."),
            Card("Queen Allenal of Ruadach", "{G}{W}{W}", "Legendary Creature — Elf Noble",
                "Queen Allenal of Ruadach's power and toughness are each equal to the number of creatures you control.\nIf one or more creature tokens would be " +
                "created under your control, those tokens plus a 1/1 white Soldier creature token are created instead.", "*", "*"),
            Card("Queen Marchesa", "{1}{R}{W}{B}", "Legendary Creature — Human Assassin",
                "Deathtouch, haste\nWhen Queen Marchesa enters, you become the monarch.\nAt the beginning of your upkeep, if an opponent is the monarch, create a " +
                "1/1 black Assassin creature token with deathtouch and haste.", "3", "3"),
            Card("Questing Beast", "{2}{G}{G}", "Legendary Creature — Beast",
                "Vigilance, deathtouch, haste\nQuesting Beast can't be blocked by creatures with power 2 or less.\nCombat damage that would be dealt by creatures " +
                "you control can't be prevented.\nWhenever Questing Beast deals combat damage to an opponent, it deals that much damage to target planeswalker " +
                "that player controls.", "4", "4"),
            Card("Ragavan, Nimble Pilferer", "{R}", "Legendary Creature — Monkey Pirate",
                "Whenever Ragavan deals combat damage to a player, create a Treasure token and exile the top card of that player's library. Until end of turn, you " +
                "may cast that card.\nDash {1}{R} (You may cast this spell for its dash cost. If you do, it gains haste, and it's returned from the battlefield to " +
                "its owner's hand at the beginning of the next end step.)", "2", "1"),
            Card("Raise the Alarm", "{1}{W}", "Instant",
                "Create two 1/1 white Soldier creature tokens."),
            Card("Rakdos Charm", "{B}{R}", "Instant",
                "Choose one —\n• Exile target player's graveyard.\n• Destroy target artifact.\n• Each creature deals 1 damage to its controller."),
            Card("Ram Through", "{1}{G}", "Instant",
                "Target creature you control deals damage equal to its power to target creature you don't control. If the creature you control has trample, excess " +
                "damage is dealt to that creature's controller instead."),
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
            Card("Raphael, Tag Team Tough", "{4}{R}{R}", "Legendary Creature — Mutant Ninja Turtle",
                "Menace (This creature can't be blocked except by two or more creatures.)\nWhenever Raphael deals combat damage to a player for the first time " +
                "each turn, untap all attacking creatures. After this combat phase, there is an additional combat phase.", "5", "6"),
            Card("Ratadrabik of Urborg", "{2}{W}{B}", "Legendary Creature — Zombie Wizard",
                "Vigilance, ward {2}\nOther Zombies you control have vigilance.\nWhenever another legendary creature you control dies, create a token that's " +
                "a copy of that creature, except it's not legendary and it's a 2/2 black Zombie in addition to its other colors and types.", "3", "3"),
            Card("Razorkin Needlehead", "{R}{R}", "Creature — Human Assassin",
                "This creature has first strike during your turn.\nWhenever an opponent draws a card, this creature deals 1 damage to them.", "2", "2"),
            Card("Realmwalker", "{2}{G}", "Creature — Shapeshifter",
                "Changeling (This card is every creature type.)\nAs this creature enters, choose a creature type.\nYou may look at the top card of your library any " +
                "time.\nYou may cast creature spells of the chosen type from the top of your library.", "2", "3"),
            Card("Reassembling Skeleton", "{1}{B}", "Creature — Skeleton Warrior",
                "{1}{B}: Return this card from your graveyard to the battlefield tapped.", "1", "1"),
            Card("Reconnaissance", "{W}", "Enchantment",
                "{0}: Remove target attacking creature you control from combat and untap it. (If you activate during end of combat, the creature will untap after " +
                "it deals combat damage.)"),
            Card("Redirect Lightning", "{R}", "Instant — Lesson",
                "As an additional cost to cast this spell, pay 5 life or pay {2}.\nChange the target of target spell or ability with a single target."),
            Card("Redshift, Rocketeer Chief", "{R}{G}", "Legendary Creature — Goblin Pilot",
                "Vigilance\n{T}: Add X mana of any one color, where X is Redshift's power. Spend this mana only to activate abilities.\nExhaust — " +
                "{10}{R}{G}: Put any number of permanent cards from your hand onto the battlefield. (Activate each exhaust ability only once.)", "2", "3"),
            Card("Reflecting Pool", "", "Land",
                "{T}: Add one mana of any type that a land you control could produce."),
            Card("Reflections of Littjara", "{4}{U}", "Enchantment",
                "As this enchantment enters, choose a creature type.\nWhenever you cast a spell of the chosen type, copy that spell. (A copy of a permanent spell " +
                "becomes a token.)"),
            Card("Reforge the Soul", "{3}{R}{R}", "Sorcery",
                "Each player discards their hand, then draws seven cards.\nMiracle {1}{R} (You may cast this card for its miracle cost when you draw it if it's " +
                "the first card you drew this turn.)"),
            Card("Relic of Legends", "{3}", "Artifact",
                "{T}: Add one mana of any color.\nTap an untapped legendary creature you control: Add one mana of any color."),
            Card("Rest in Peace", "{1}{W}", "Enchantment",
                "When this enchantment enters, exile all graveyards.\nIf a card or token would be put into a graveyard from anywhere, exile it instead."),
            Card("Restoration Magic", "{W}", "Instant",
                "Tiered (Choose one additional cost.)\n• Cure — {0} — Target permanent gains hexproof and indestructible until end of turn.\n• Cura — {1} — Target " +
                "permanent gains hexproof and indestructible until end of turn. You gain 3 life.\n• Curaga — {3}{W} — Permanents you control gain hexproof and " +
                "indestructible until end of turn. You gain 6 life."),
            Card("Return the Favor", "{R}{R}", "Instant",
                "Spree (Choose one or more additional costs.)\n+ {1} — Copy target instant spell, sorcery spell, activated ability, or triggered ability. You may " +
                "choose new targets for the copy.\n+ {1} — Change the target of target spell or ability with a single target."),
            Card("Reverberate", "{R}{R}", "Instant",
                "Copy target instant or sorcery spell. You may choose new targets for the copy."),
            Card("Rewind", "{2}{U}{U}", "Instant",
                "Counter target spell. Untap up to four lands."),
            Card("Rhythm of the Wild", "{1}{R}{G}", "Enchantment",
                "Creature spells you control can't be countered.\nNontoken creatures you control have riot. (They enter with your choice of a +1/+1 counter or " +
                "haste.)"),
            Card("Ride the Shoopuf", "{1}{G}", "Enchantment",
                "Landfall — Whenever a land you control enters, put a +1/+1 counter on target creature you control.\n{5}{G}{G}: This enchantment becomes a " +
                "7/7 Beast creature in addition to its other types."),
            Card("Rielle, the Everwise", "{1}{U}{R}", "Legendary Creature — Human Wizard",
                "Rielle gets +1/+0 for each instant and sorcery card in your graveyard.\nWhenever you discard one or more cards for the first time each turn, draw " +
                "that many cards.", "0", "3"),
            Card("Rishkar's Expertise", "{4}{G}{G}", "Sorcery",
                "Draw cards equal to the greatest power among creatures you control.\nYou may cast a spell with mana value 5 or less from your hand without paying " +
                "its mana cost."),
            Card("Rishkar, Peema Renegade", "{2}{G}", "Legendary Creature — Elf Druid",
                "When Rishkar enters, put a +1/+1 counter on each of up to two target creatures.\nEach creature you control with a counter on it has \"{T}: Add " +
                "{G}.\"", "2", "2"),
            Card("Rite of Flame", "{R}", "Sorcery",
                "Add {R}{R}, then add {R} for each card named Rite of Flame in each graveyard."),
            Card("River Kelpie", "{3}{U}{U}", "Creature — Beast",
                "Whenever this creature or another permanent enters from a graveyard, draw a card.\nWhenever a player casts a spell from a graveyard, draw a " +
                "card.\nPersist (When this creature dies, if it had no -1/-1 counters on it, return it to the battlefield under its owner's control with a -1/-1 " +
                "counter on it.)", "3", "3"),
            Card("Riveteers Overlook", "", "Land",
                "When this land enters, sacrifice it. When you do, search your library for a basic Swamp, Mountain, or Forest card, put it onto the battlefield " +
                "tapped, then shuffle and you gain 1 life."),
            Card("Roil Elemental", "{3}{U}{U}{U}", "Creature — Elemental",
                "Flying\nLandfall — Whenever a land you control enters, you may gain control of target creature for as long as you control this creature.", "3", "2"),
            Card("Rooftop Storm", "{5}{U}", "Enchantment",
                "You may pay {0} rather than pay the mana cost for Zombie creature spells you cast."),
            Card("Royal Treatment", "{G}", "Instant",
                "Target creature you control gains hexproof until end of turn. Create a Royal Role token attached to that creature. (If you control another Role " +
                "on it, put that one into the graveyard. Enchanted creature gets +1/+1 and has ward {1}.)"),
            Card("Rubinia Soulsinger", "{2}{G}{W}{U}", "Legendary Creature — Faerie",
                "You may choose not to untap Rubinia Soulsinger during your untap step.\n{T}: Gain control of target creature for as long as you control " +
                "Rubinia Soulsinger and Rubinia Soulsinger remains tapped.", "2", "3"),
            Card("Safe Passage", "{2}{W}", "Instant",
                "Prevent all damage that would be dealt to you and creatures you control this turn."),
            Card("Sage of the Beyond", "{5}{U}{U}", "Creature — Spirit Giant",
                "Flying\nSpells you cast from anywhere other than your hand cost {2} less to cast.\nForetell {4}{U} (During your turn, you may pay {2} and exile " +
                "this card from your hand face down. Cast it on a later turn for its foretell cost.)", "5", "5"),
            Card("Samut, Tyrant of Naktamun", "{1}{U}", "Legendary Creature — Human Wizard",
                "Instant and sorcery spells you control have split second. (As long as a spell with split second is on the stack, players can't cast spells or " +
                "activate abilities that aren't mana abilities.)", "2", "1"),
            Card("Sanctum Weaver", "{1}{G}", "Enchantment Creature — Dryad",
                "{T}: Add X mana of any one color, where X is the number of enchantments you control.", "0", "2"),
            Card("Sandwurm Convergence", "{6}{G}{G}", "Enchantment",
                "Creatures with flying can't attack you or planeswalkers you control.\nAt the beginning of your end step, create a 5/5 green Wurm creature token."),
            Card("Saw It Coming", "{1}{U}{U}", "Instant",
                "Counter target spell.\nForetell {1}{U} (During your turn, you may pay {2} and exile this card from your hand face down. Cast it on a later turn " +
                "for its foretell cost.)"),
            Card("Saw in Half", "{2}{B}", "Instant",
                "Destroy target creature. If that creature dies this way, its controller creates two tokens that are copies of that creature, except their power is " +
                "half that creature's power and their toughness is half that creature's toughness. Round up each time."),
            Card("Scheming Aspirant", "{1}{B}", "Creature — Phyrexian Advisor",
                "Whenever you proliferate, each opponent loses 2 life and you gain 2 life.", "1", "3"),
            Card("Scourge of the Throne", "{4}{R}{R}", "Creature — Dragon",
                "Flying\nDethrone (Whenever this creature attacks the player with the most life or tied for most life, put a +1/+1 counter on it.)\nWhenever " +
                "this creature attacks for the first time each turn, if it's attacking the player with the most life or tied for most life, untap all " +
                "attacking creatures. After this phase, there is an additional combat phase.", "5", "5"),
            Card("Scrap Trawler", "{3}", "Artifact Creature — Construct",
                "Whenever this creature dies or another artifact you control is put into a graveyard from the battlefield, return to your hand target artifact " +
                "card in your graveyard with lesser mana value.", "3", "2"),
            Card("Scroll Rack", "{2}", "Artifact",
                "{1}, {T}: Exile any number of cards from your hand face down. Put that many cards from the top of your library into your hand. Then look at the " +
                "exiled cards and put them on top of your library in any order."),
            Card("Scytheclaw Raptor", "{2}{R}", "Creature — Dinosaur",
                "Whenever a player casts a spell, if it's not their turn, this creature deals 4 damage to them.", "4", "3"),
            Card("Seat of the Synod", "", "Artifact Land",
                "{T}: Add {U}."),
            Card("Second Harvest", "{2}{G}{G}", "Instant",
                "For each token you control, create a token that's a copy of that permanent."),
            Card("Seedborn Muse", "{3}{G}{G}", "Creature — Spirit",
                "Untap all permanents you control during each other player's untap step.", "2", "4"),
            Card("Selfless Squire", "{3}{W}", "Creature — Human Soldier",
                "Flash\nWhen this creature enters, prevent all damage that would be dealt to you this turn.\nWhenever damage that would be dealt to you is " +
                "prevented, put that many +1/+1 counters on this creature.", "1", "1"),
            Card("Selvala, Heart of the Wilds", "{1}{G}{G}", "Legendary Creature — Elf Scout",
                "Whenever another creature enters, its controller may draw a card if its power is greater than each other creature's power.\n{G}, {T}: Add X mana " +
                "in any combination of colors, where X is the greatest power among creatures you control.", "2", "3"),
            Card("Settle the Wreckage", "{2}{W}{W}", "Instant",
                "Exile all attacking creatures target player controls. That player may search their library for that many basic land cards, put those cards onto " +
                "the battlefield tapped, then shuffle."),
            Card("Sevinne's Reclamation", "{2}{W}", "Sorcery",
                "Return target permanent card with mana value 3 or less from your graveyard to the battlefield. If this spell was cast from a graveyard, you may " +
                "copy this spell and may choose a new target for the copy.\nFlashback {4}{W} (You may cast this card from your graveyard for its flashback cost. " +
                "Then exile it.)"),
            Card("Shadowspear", "{1}", "Legendary Artifact — Equipment",
                "Equipped creature gets +1/+1 and has trample and lifelink.\n{1}: Permanents your opponents control lose hexproof and indestructible until end of " +
                "turn.\nEquip {2}"),
            Card("Shared Animosity", "{2}{R}", "Enchantment",
                "Whenever a creature you control attacks, it gets +1/+0 until end of turn for each other attacking creature that shares a creature type with it."),
            Card("Shark Typhoon", "{5}{U}", "Enchantment",
                "Whenever you cast a noncreature spell, create an X/X blue Shark creature token with flying, where X is that spell's mana value.\nCycling " +
                "{X}{1}{U} ({X}{1}{U}, Discard this card: Draw a card.)\nWhen you cycle this card, create an X/X blue Shark creature token with flying."),
            Card("Shifting Woodland", "", "Land",
                "This land enters tapped unless you control a Forest.\n{T}: Add {G}.\nDelirium — {2}{G}{G}: This land becomes a copy of target permanent card in " +
                "your graveyard until end of turn. Activate only if there are four or more card types among cards in your graveyard."),
            Card("Sigarda's Aid", "{W}", "Enchantment",
                "You may cast Aura and Equipment spells as though they had flash.\nWhenever an Equipment you control enters, you may attach it to target creature " +
                "you control."),
            Card("Silence", "{W}", "Instant",
                "Your opponents can't cast spells this turn."),
            Card("Silent Arbiter", "{4}", "Artifact Creature — Construct",
                "No more than one creature can attack each combat.\nNo more than one creature can block each combat.", "1", "5"),
            Card("Silent-Blade Oni", "{3}{U}{U}{B}{B}", "Creature — Demon Ninja",
                "Ninjutsu {4}{U}{B} ({4}{U}{B}, Return an unblocked attacker you control to hand: Put this card onto the battlefield from your hand tapped and " +
                "attacking.)\nWhenever this creature deals combat damage to a player, look at that player's hand. You may cast a spell from among those cards " +
                "without paying its mana cost.", "6", "5"),
            Card("Simian Spirit Guide", "{2}{R}", "Creature — Ape Spirit",
                "Exile this card from your hand: Add {R}.", "2", "2"),
            Card("Six", "{2}{G}", "Legendary Creature — Treefolk",
                "Reach\nWhenever Six attacks, mill three cards. You may put a land card from among them into your hand.\nDuring your turn, nonland permanent cards " +
                "in your graveyard have retrace. (You may cast permanent cards from your graveyard by discarding a land card in addition to paying their other " +
                "costs.)", "2", "4"),
            Card("Skullcrack", "{1}{R}", "Instant",
                "Players can't gain life this turn. Damage can't be prevented this turn. Skullcrack deals 3 damage to target player or planeswalker."),
            Card("Skeleton Crew", "{3}{B}", "Creature — Skeleton Pirate",
                "Each other creature you control that's a Skeleton or Pirate gets +1/+1.\nWhenever one or more creature cards leave your graveyard, create a 2/2 " +
                "black Skeleton Pirate creature token. (This ability triggers only from the battlefield.)\n{5}{B}: Return this card from your graveyard to the " +
                "battlefield tapped.", "3", "3"),
            Card("Skyclave Apparition", "{1}{W}{W}", "Creature — Kor Spirit",
                "When this creature enters, exile up to one target nonland, nontoken permanent you don't control with mana value 4 or less.\nWhen this creature " +
                "leaves the battlefield, the exiled card's owner creates an X/X blue Illusion creature token, where X is the mana value of the exiled card.", "2", "2"),
            Card("Skyclave Relic", "{3}", "Artifact",
                "Kicker {3}\nIndestructible\nWhen this artifact enters, if it was kicked, create two tapped tokens that are copies of this artifact.\n{T}: " +
                "Add one mana of any color."),
            Card("Slaughter the Strong", "{1}{W}{W}", "Sorcery",
                "Each player chooses any number of creatures they control with total power 4 or less, then sacrifices all other creatures they control."),
            Card("Smuggler's Copter", "{2}", "Artifact — Vehicle",
                "Flying\nWhenever this Vehicle attacks or blocks, you may draw a card. If you do, discard a card.\nCrew 1 (Tap any number of creatures you control " +
                "with total power 1 or more: This Vehicle becomes an artifact creature until end of turn.)", "3", "3"),
            Card("Snap", "{1}{U}", "Instant",
                "Return target creature to its owner's hand. Untap up to two lands."),
            Card("Snapcaster Mage", "{1}{U}", "Creature — Human Wizard",
                "Flash\nWhen this creature enters, target instant or sorcery card in your graveyard gains flashback until end of turn. The flashback cost is equal " +
                "to its mana cost. (You may cast that card from your graveyard for its flashback cost. Then exile it.)", "2", "1"),
            Card("Snuff Out", "{3}{B}", "Instant",
                "If you control a Swamp, you may pay 4 life rather than pay this spell's mana cost.\nDestroy target nonblack creature. It can't be regenerated."),
            Card("Sokenzan, Crucible of Defiance", "", "Legendary Land",
                "{T}: Add {R}.\nChannel — {3}{R}, Discard this card: Create two 1/1 colorless Spirit creature tokens. They gain haste until end of turn. This " +
                "ability costs {1} less to activate for each legendary creature you control."),
            Card("Sol Talisman", "", "Artifact",
                "Suspend 3—{1} (Rather than cast this card from your hand, pay {1} and exile it with three time counters on it. At the beginning of your upkeep, " +
                "remove a time counter. When the last is removed, you may cast it without paying its mana cost.)\n{T}: Add {C}{C}."),
            Card("Solemnity", "{2}{W}", "Enchantment",
                "Players can't get counters.\nCounters can't be put on artifacts, creatures, enchantments, or lands."),
            Card("Solphim, Mayhem Dominus", "{2}{R}{R}", "Legendary Creature — Phyrexian Horror",
                "If a source you control would deal noncombat damage to an opponent or a permanent an opponent controls, it deals double that damage to that player " +
                "or permanent instead.\n{1}{R/P}{R/P}, Discard two cards: Put an indestructible counter on Solphim. ({R/P} can be paid with either {R} or 2 life.)", "5", "4"),
            Card("Song of the Dryads", "{2}{G}", "Enchantment — Aura",
                "Enchant permanent\nEnchanted permanent is a colorless Forest land."),
            Card("Soul Warden", "{W}", "Creature — Human Cleric",
                "Whenever another creature enters, you gain 1 life.", "1", "1"),
            Card("Sower of Temptation", "{2}{U}{U}", "Creature — Faerie Wizard",
                "Flying\nWhen this creature enters, gain control of target creature for as long as this creature remains on the battlefield.", "2", "2"),
            Card("Spark Double", "{3}{U}", "Creature — Illusion",
                "You may have this creature enter as a copy of a creature or planeswalker you control, except it enters with an additional +1/+1 counter on " +
                "it if it's a creature, it enters with an additional loyalty counter on it if it's a planeswalker, and it isn't legendary.", "0", "0"),
            Card("Spellskite", "{2}", "Artifact Creature — Phyrexian Horror",
                "{U/P}: Change a target of target spell or ability to this creature. ({U/P} can be paid with either {U} or 2 life.)", "0", "4"),
            Card("Sphere of Safety", "{4}{W}", "Enchantment",
                "Creatures can't attack you or planeswalkers you control unless their controller pays {X} for each of those creatures, where X is the number of " +
                "enchantments you control."),
            Card("Spinerock Knoll", "", "Land",
                "Hideaway 4 (When this land enters, look at the top four cards of your library, exile one face down, then put the rest on the bottom in a random " +
                "order.)\nThis land enters tapped.\n{T}: Add {R}.\n{R}, {T}: You may play the exiled card without paying its mana cost if an opponent was dealt 7 " +
                "or more damage this turn."),
            Card("Spreading Seas", "{1}{U}", "Enchantment — Aura",
                "Enchant land\nWhen this Aura enters, draw a card.\nEnchanted land is an Island."),
            Card("Springleaf Drum", "{1}", "Artifact",
                "{T}, Tap an untapped creature you control: Add one mana of any color."),
            Card("Stalking Stones", "", "Land",
                "{T}: Add {C}.\n{6}: This land becomes a 3/3 Elemental artifact creature that's still a land. (This effect lasts indefinitely.)"),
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
            Card("Steel Hellkite", "{6}", "Artifact Creature — Dragon",
                "Flying\n{2}: This creature gets +1/+0 until end of turn.\n{X}: Destroy each nonland permanent with mana value X whose controller was dealt combat " +
                "damage by this creature this turn. Activate only once each turn.", "5", "5"),
            Card("Stonehorn Dignitary", "{3}{W}", "Creature — Rhino Soldier",
                "When this creature enters, target opponent skips their next combat phase.", "1", "4"),
            Card("Storm-Kiln Artist", "{3}{R}", "Creature — Dwarf Shaman",
                "This creature gets +1/+0 for each artifact you control.\nMagecraft — Whenever you cast or copy an instant or sorcery spell, create a Treasure " +
                "token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")", "2", "2"),
            Card("Stormchaser Drake", "{1}{U}", "Creature — Drake",
                "Flying\nWhenever this creature becomes the target of a spell you control, draw a card.", "2", "1"),
            Card("Stranglehold", "{3}{R}", "Enchantment",
                "Your opponents can't search libraries.\nIf an opponent would begin an extra turn, that player skips that turn instead."),
            Card("Strionic Resonator", "{2}", "Artifact",
                "{2}, {T}: Copy target triggered ability you control. You may choose new targets for the copy. (A triggered ability uses the words \"when,\" " +
                "\"whenever,\" or \"at.\")"),
            Card("Sudden Spoiling", "{1}{B}{B}", "Instant",
                "Split second (As long as this spell is on the stack, players can't cast spells or activate abilities that aren't mana abilities.)\nUntil end of " +
                "turn, creatures target player controls lose all abilities and have base power and toughness 0/2."),
            Card("Sun Droplet", "{2}", "Artifact",
                "Whenever you're dealt damage, put that many charge counters on this artifact.\nAt the beginning of each upkeep, you may remove a charge counter " +
                "from this artifact. If you do, you gain 1 life."),
            Card("Sunbird's Invocation", "{5}{R}", "Enchantment",
                "Whenever you cast a spell from your hand, reveal the top X cards of your library, where X is that spell's mana value. You may cast a spell with " +
                "mana value X or less from among cards revealed this way without paying its mana cost. Put the rest on the bottom of your library in a random " +
                "order."),
            Card("Sundial of the Infinite", "{2}", "Artifact",
                "{1}, {T}: End the turn. Activate only during your turn. (Exile all spells and abilities from the stack. Discard down to your maximum hand " +
                "size. Damage wears off, and \"this turn\" and \"until end of turn\" effects end.)"),
            Card("Swarmyard", "", "Land",
                "{T}: Add {C}.\n{T}: Regenerate target Insect, Rat, Spider, or Squirrel. (The next time it would be destroyed this turn, instead tap it, remove it " +
                "from combat, and heal all damage on it.)"),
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
            Card("Sylvan Library", "{1}{G}", "Enchantment",
                "At the beginning of your draw step, you may draw two additional cards. If you do, choose two cards in your hand drawn this turn. For each of those " +
                "cards, pay 4 life or put the card on top of your library."),
            Card("Syphon Mind", "{3}{B}", "Sorcery",
                "Each other player discards a card. You draw a card for each card discarded this way."),
            Card("Syr Konrad, the Grim", "{3}{B}{B}", "Legendary Creature — Human Knight",
                "Whenever another creature dies, or a creature card is put into a graveyard from anywhere other than the battlefield, or a creature card leaves " +
                "your graveyard, Syr Konrad deals 1 damage to each opponent.\n{1}{B}: Each player mills a card. (They each put the top card of their library into " +
                "their graveyard.)", "5", "4"),
            Card("Tainted Pact", "{1}{B}", "Instant",
                "Exile the top card of your library. You may put that card into your hand unless it has the same name as another card exiled this way. Repeat this " +
                "process until you put a card into your hand or you exile two cards with the same name, whichever comes first."),
            Card("Takenuma, Abandoned Mire", "", "Legendary Land",
                "{T}: Add {B}.\nChannel — {3}{B}, Discard this card: Mill three cards, then return a creature or planeswalker card from your graveyard to your " +
                "hand. This ability costs {1} less to activate for each legendary creature you control."),
            Card("Talon Gates of Madara", "", "Land — Gate",
                "When this land enters, up to one target creature phases out.\n{T}: Add {C}.\n{1}, {T}: Add one mana of any color.\n{4}: Put this card from your " +
                "hand onto the battlefield."),
            Card("Tataru Taru", "{1}{W}", "Legendary Creature — Dwarf Advisor",
                "When Tataru Taru enters, you draw a card and target opponent may draw a card.\nScions' Secretary — Whenever an opponent draws a card, if it isn't " +
                "that player's turn, create a tapped Treasure token. This ability triggers only once each turn.", "0", "3"),
            Card("Taunting Elf", "{G}", "Creature — Elf",
                "All creatures able to block this creature do so.", "0", "1"),
            Card("Tear Asunder", "{1}{G}", "Instant",
                "Kicker {1}{B} (You may pay an additional {1}{B} as you cast this spell.)\nExile target artifact or enchantment. If this spell was kicked, exile " +
                "target nonland permanent instead."),
            Card("Teferi's Ageless Insight", "{2}{U}{U}", "Legendary Enchantment",
                "If you would draw a card except the first one you draw in each of your draw steps, draw two cards instead."),
            Card("Teferi's Protection", "{2}{W}", "Instant",
                "Until your next turn, your life total can't change and you gain protection from everything. All permanents you control phase out. (While they're " +
                "phased out, they're treated as though they don't exist. They phase in before you untap during your untap step.)\nExile Teferi's Protection."),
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
            Card("Tendershoot Dryad", "{4}{G}", "Creature — Dryad",
                "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)\nAt the beginning of each upkeep, create a " +
                "1/1 green Saproling creature token.\nSaprolings you control get +2/+2 as long as you have the city's blessing.", "2", "2"),
            Card("Terror of the Peaks", "{3}{R}{R}", "Creature — Dragon",
                "Flying\nSpells your opponents cast that target this creature cost an additional 3 life to cast.\nWhenever another creature you control enters, " +
                "this creature deals damage equal to that creature's power to any target.", "5", "4"),
            Card("Teysa Karlov", "{2}{W}{B}", "Legendary Creature — Human Advisor",
                "If a creature dying causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time.\nCreature tokens " +
                "you control have vigilance and lifelink.", "2", "4"),
            Card("Thassa's Oracle", "{U}{U}", "Creature — Merfolk Wizard",
                "When this creature enters, look at the top X cards of your library, where X is your devotion to blue. Put up to one of them on top of your library " +
                "and the rest on the bottom of your library in a random order. If X is greater than or equal to the number of cards in your library, you win the " +
                "game. (Each {U} in the mana costs of permanents you control counts toward your devotion to blue.)", "1", "3"),
            Card("The Earth Crystal", "{2}{G}{G}", "Legendary Artifact",
                "Green spells you cast cost {1} less to cast.\nIf one or more +1/+1 counters would be put on a creature you control, twice that many +1/+1 counters " +
                "are put on that creature instead.\n{4}{G}{G}, {T}: Distribute two +1/+1 counters among one or two target creatures you control."),
            Card("The Fire Crystal", "{2}{R}{R}", "Legendary Artifact",
                "Red spells you cast cost {1} less to cast.\nCreatures you control have haste.\n{4}{R}{R}, {T}: Create a token that's a copy of target creature you " +
                "control. Sacrifice it at the beginning of the next end step."),
            Card("The Gitrog Monster", "{3}{B}{G}", "Legendary Creature — Frog Horror",
                "Deathtouch\nAt the beginning of your upkeep, sacrifice The Gitrog Monster unless you sacrifice a land.\nYou may play an additional land on each of " +
                "your turns.\nWhenever one or more land cards are put into your graveyard from anywhere, draw a card.", "6", "6"),
            Card("The Great Henge", "{7}{G}{G}", "Legendary Artifact",
                "This spell costs {X} less to cast, where X is the greatest power among creatures you control.\n{T}: Add {G}{G}. You gain 2 life.\nWhenever a " +
                "nontoken creature you control enters, put a +1/+1 counter on it and draw a card."),
            Card("The Meathook Massacre", "{X}{B}{B}", "Legendary Enchantment",
                "When The Meathook Massacre enters, each creature gets -X/-X until end of turn.\nWhenever a creature you control dies, each opponent loses 1 " +
                "life.\nWhenever a creature an opponent controls dies, you gain 1 life."),
            Card("The Mindskinner", "{U}{U}{U}", "Legendary Enchantment Creature — Nightmare",
                "The Mindskinner can't be blocked.\nIf a source you control would deal damage to an opponent, prevent that damage and each opponent mills that " +
                "many cards.", "10", "1"),
            Card("The One Ring", "{4}", "Legendary Artifact",
                "Indestructible\nWhen The One Ring enters, if you cast it, you gain protection from everything until your next turn.\nAt the beginning of your " +
                "upkeep, you lose 1 life for each burden counter on The One Ring.\n{T}: Put a burden counter on The One Ring, then draw a card for each burden " +
                "counter on The One Ring."),
            Card("The Reaver Cleaver", "{2}{R}", "Legendary Artifact — Equipment",
                "Equipped creature gets +1/+1 and has trample and \"Whenever this creature deals combat damage to a player or planeswalker, create that many " +
                "Treasure tokens.\"\nEquip {3}"),
            Card("The Seriema", "{1}{W}{W}", "Legendary Artifact — Spacecraft",
                "When The Seriema enters, search your library for a legendary creature card, reveal it, put it into your hand, then shuffle.\nStation (Tap another " +
                "creature you control: Put charge counters equal to its power on this Spacecraft. Station only as a sorcery. It's an artifact creature at 7+.)\n7+ " +
                "| Flying\nOther tapped legendary creatures you control have indestructible.", "5", "5"),
            Card("The Skullspore Nexus", "{6}{G}{G}", "Legendary Artifact",
                "This spell costs {X} less to cast, where X is the greatest power among creatures you control.\nWhenever one or more nontoken creatures you " +
                "control die, create a green Fungus Dinosaur creature token with base power and toughness each equal to the total power of those creatures.\n{2}, " +
                "{T}: Double target creature's power until end of turn."),
            Card("The World Tree", "", "Land",
                "This land enters tapped.\n{T}: Add {G}.\nAs long as you control six or more lands, lands you control have \"{T}: Add one mana of any " +
                "color.\"\n{W}{W}{U}{U}{B}{B}{R}{R}{G}{G}, {T}, Sacrifice this land: Search your library for any number of God cards, put them onto the " +
                "battlefield, then shuffle."),
            Card("Thespian's Stage", "", "Land",
                "{T}: Add {C}.\n{2}, {T}: This land becomes a copy of target land, except it has this ability."),
            Card("Thopter Spy Network", "{2}{U}{U}", "Enchantment",
                "At the beginning of your upkeep, if you control an artifact, create a 1/1 colorless Thopter artifact creature token with flying.\nWhenever one or " +
                "more artifact creatures you control deal combat damage to a player, draw a card."),
            Card("Thousand-Year Elixir", "{3}", "Artifact",
                "You may activate abilities of creatures you control as though those creatures had haste.\n{1}, {T}: Untap target creature."),
            Card("Thousand-Year Storm", "{4}{U}{R}", "Enchantment",
                "Whenever you cast an instant or sorcery spell, copy it for each other instant and sorcery spell you've cast before it this turn. You may choose " +
                "new targets for the copies."),
            Card("Three Steps Ahead", "{U}", "Instant",
                "Spree (Choose one or more additional costs.)\n+ {1}{U} — Counter target spell.\n+ {3} — Create a token that's a copy of target artifact or " +
                "creature you control.\n+ {2} — Draw two cards, then discard a card."),
            Card("Thriving Isle", "", "Land",
                "This land enters tapped. As it enters, choose a color other than blue.\n{T}: Add {U} or one mana of the chosen color."),
            Card("Thunderbreak Regent", "{2}{R}{R}", "Creature — Dragon",
                "Flying\nWhenever a Dragon you control becomes the target of a spell or ability an opponent controls, this creature deals 3 damage to that " +
                "player.", "4", "4"),
            Card("Tibalt's Trickery", "{1}{R}", "Instant",
                "Counter target spell. Choose 1, 2, or 3 at random. Its controller mills that many cards, then exiles cards from the top of their library until " +
                "they exile a nonland card with a different name than that spell. They may cast that card without paying its mana cost. Then they put the exiled " +
                "cards on the bottom of their library in a random order."),
            Card("Time Stop", "{4}{U}{U}", "Instant",
                "End the turn. (Exile all spells and abilities, including this spell. The player whose turn it is discards down to their maximum hand size. " +
                "Damage heals and \"this turn\" and \"until end of turn\" effects end.)"),
            Card("Time Walk", "{1}{U}", "Sorcery",
                "Take an extra turn after this one."),
            Card("Tireless Provisioner", "{2}{G}", "Creature — Elf Scout",
                "Landfall — Whenever a land you control enters, create a Food token or a Treasure token. (Food is an artifact with \"{2}, {T}, Sacrifice this " +
                "token: You gain 3 life.\" Treasure is an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")", "3", "2"),
            Card("Titanoth Rex", "{7}{G}{G}", "Creature — Dinosaur Beast",
                "Trample\nCycling {1}{G} ({1}{G}, Discard this card: Draw a card.)\nWhen you cycle this card, put a trample counter on target creature you " +
                "control.", "11", "11"),
            Card("Tocasia's Welcome", "{2}{W}", "Enchantment",
                "Whenever one or more creatures you control with mana value 3 or less enter, draw a card. This ability triggers only once each turn."),
            Card("Topiary Stomper", "{1}{G}{G}", "Creature — Plant Dinosaur",
                "Vigilance (Attacking doesn't cause this creature to tap.)\nWhen this creature enters, search your library for a basic land card, put it onto the " +
                "battlefield tapped, then shuffle.\nThis creature can't attack or block unless you control seven or more lands.", "4", "4"),
            Card("Torbran, Thane of Red Fell", "{1}{R}{R}{R}", "Legendary Creature — Dwarf Noble",
                "If a red source you control would deal damage to an opponent or a permanent an opponent controls, it deals that much damage plus 2 instead.", "2", "4"),
            Card("Torment of Hailfire", "{X}{B}{B}", "Sorcery",
                "Repeat the following process X times. Each opponent loses 3 life unless that player sacrifices a nonland permanent of their choice or discards a " +
                "card."),
            Card("Torpor Orb", "{2}", "Artifact",
                "Creatures entering don't cause abilities to trigger."),
            Card("Toxic Deluge", "{2}{B}", "Sorcery",
                "As an additional cost to cast this spell, pay X life.\nAll creatures get -X/-X until end of turn."),
            Card("Toxrill, the Corrosive", "{5}{B}{B}", "Legendary Creature — Slug Horror",
                "At the beginning of each end step, put a slime counter on each creature you don't control.\nCreatures you don't control get -1/-1 for each slime " +
                "counter on them.\nWhenever a creature you don't control with a slime counter on it dies, create a 1/1 black Slug creature token.\n{U}{B}, " +
                "Sacrifice a Slug: Draw a card.", "7", "7"),
            Card("Tragic Slip", "{B}", "Instant",
                "Target creature gets -1/-1 until end of turn.\nMorbid — That creature gets -13/-13 until end of turn instead if a creature died this turn."),
            Card("Trailblazer's Boots", "{2}", "Artifact — Equipment",
                "Equipped creature has nonbasic landwalk. (It can't be blocked as long as defending player controls a nonbasic land.)\nEquip {2}"),
            Card("Training Grounds", "{U}", "Enchantment",
                "Activated abilities of creatures you control cost {2} less to activate. This effect can't reduce the mana in that cost to less than one mana."),
            Card("Traverse the Outlands", "{4}{G}", "Sorcery",
                "Search your library for up to X basic land cards, where X is the greatest power among creatures you control. Put those cards onto the battlefield " +
                "tapped, then shuffle."),
            Card("Traxos, Scourge of Kroog", "{4}", "Legendary Artifact Creature — Dragon Construct",
                "Trample\nTraxos enters tapped and doesn't untap during your untap step.\nWhenever you cast a historic spell, untap Traxos. (Artifacts, " +
                "legendaries, and Sagas are historic.)", "7", "7"),
            Card("Treasure Cruise", "{7}{U}", "Sorcery",
                "Delve (Each card you exile from your graveyard while casting this spell pays for {1}.)\nDraw three cards."),
            Card("Treasure Nabber", "{2}{R}", "Creature — Goblin Rogue",
                "Whenever an opponent taps an artifact for mana, gain control of that artifact until the end of your next turn.", "3", "2"),
            Card("Tree of Perdition", "{3}{B}", "Creature — Plant",
                "Defender\n{T}: Exchange target opponent's life total with this creature's toughness.", "0", "13"),
            Card("Tribute to the World Tree", "{G}{G}{G}", "Enchantment",
                "Whenever a creature you control enters, draw a card if its power is 3 or greater. Otherwise, put two +1/+1 counters on it."),
            Card("Troll of Khazad-dûm", "{5}{B}", "Creature — Troll",
                "This creature can't be blocked except by three or more creatures.\nSwampcycling {1} ({1}, Discard this card: Search your library for a Swamp " +
                "card, reveal it, put it into your hand, then shuffle.)", "6", "5"),
            Card("Turtleshell Changeling", "{3}{U}", "Creature — Shapeshifter",
                "Changeling (This card is every creature type.)\n{1}{U}: Switch this creature's power and toughness until end of turn.", "1", "4"),
            Card("Twinflame Tyrant", "{3}{R}{R}", "Creature — Dragon",
                "Flying\nIf a source you control would deal damage to an opponent or a permanent an opponent controls, it deals double that damage instead.", "3", "5"),
            Card("Two-Headed Giant of Foriys", "{4}{R}", "Creature — Giant",
                "Trample\nThis creature can block an additional creature each combat.", "4", "4"),
            Card("Ugin, the Ineffable", "{6}", "Legendary Planeswalker — Ugin",
                "Colorless spells you cast cost {2} less to cast.\n+1: Exile the top card of your library face down and look at it. Create a 2/2 colorless Spirit " +
                "creature token. When that token leaves the battlefield, put the exiled card into your hand.\n−3: Destroy target permanent that's one or more " +
                "colors.", loyalty: 4),
            Card("Ulamog, the Infinite Gyre", "{11}", "Legendary Creature — Eldrazi",
                "When you cast this spell, destroy target permanent.\nIndestructible\nAnnihilator 4 (Whenever this creature attacks, defending player " +
                "sacrifices four permanents of their choice.)\nWhen Ulamog is put into a graveyard from anywhere, its owner shuffles their graveyard into " +
                "their library.", "10", "10"),
            Card("Unbreakable Formation", "{2}{W}", "Instant",
                "Creatures you control gain indestructible until end of turn.\nAddendum — If you cast this spell during your main phase, put a +1/+1 counter on " +
                "each of those creatures and they gain vigilance until end of turn."),
            Card("Undergrowth Champion", "{1}{G}{G}", "Creature — Elemental",
                "If damage would be dealt to this creature while it has a +1/+1 counter on it, prevent that damage and remove a +1/+1 counter from this " +
                "creature.\nLandfall — Whenever a land you control enters, put a +1/+1 counter on this creature.", "2", "2"),
            Card("Underworld Breach", "{1}{R}", "Enchantment",
                "Each nonland card in your graveyard has escape. The escape cost is equal to the card's mana cost plus exile three other cards from your graveyard. " +
                "(You may cast cards from your graveyard for their escape cost.)\nAt the beginning of the end step, sacrifice this enchantment."),
            Card("Unnatural Growth", "{1}{G}{G}{G}{G}", "Enchantment",
                "At the beginning of each combat, double the power and toughness of each creature you control until end of turn."),
            Card("Untimely Malfunction", "{1}{R}", "Instant",
                "Choose one —\n• Destroy target artifact.\n• Change the target of target spell or ability with a single target.\n• One or two target creatures " +
                "can't block this turn."),
            Card("Unwinding Clock", "{4}", "Artifact",
                "Untap all artifacts you control during each other player's untap step."),
            Card("Urborg, Tomb of Yawgmoth", "", "Legendary Land",
                "Each land is a Swamp in addition to its other land types."),
            Card("Urza's Mine", "", "Land — Urza's Mine",
                "{T}: Add {C}. If you control an Urza's Power-Plant and an Urza's Tower, add {C}{C} instead."),
            Card("Urza's Power Plant", "", "Land — Urza's Power-Plant",
                "{T}: Add {C}. If you control an Urza's Mine and an Urza's Tower, add {C}{C} instead."),
            Card("Urza's Tower", "", "Land — Urza's Tower",
                "{T}: Add {C}. If you control an Urza's Mine and an Urza's Power-Plant, add {C}{C}{C} instead."),
            Card("Urza, Lord High Artificer", "{2}{U}{U}", "Legendary Creature — Human Artificer",
                "When Urza enters, create a 0/0 colorless Construct artifact creature token with \"This token gets +1/+1 for each artifact you control.\"\nTap an " +
                "untapped artifact you control: Add {U}.\n{5}: Shuffle your library, then exile the top card. Until end of turn, you may play that card without " +
                "paying its mana cost.", "1", "4"),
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
            Card("Valakut, the Molten Pinnacle", "", "Land",
                "This land enters tapped.\nWhenever a Mountain you control enters, if you control at least five other Mountains, you may have this land deal " +
                "3 damage to any target.\n{T}: Add {R}."),
            Card("Valgavoth, Harrower of Souls", "{2}{B}{R}", "Legendary Creature — Elder Demon",
                "Flying\nWard—Pay 2 life.\nWhenever an opponent loses life for the first time during each of their turns, put a +1/+1 counter on Valgavoth " +
                "and draw a card.", "4", "4"),
            Card("Valley Floodcaller", "{2}{U}", "Creature — Otter Wizard",
                "Flash\nYou may cast noncreature spells as though they had flash.\nWhenever you cast a noncreature spell, Birds, Frogs, Otters, and Rats you " +
                "control get +1/+1 until end of turn. Untap them.", "2", "2"),
            Card("Valor Made Real", "{W}", "Instant",
                "Target creature can block any number of creatures this turn."),
            Card("Vanguard Seraph", "{3}{W}", "Creature — Angel Warrior",
                "Flying\nWhenever you gain life for the first time each turn, surveil 1. (Look at the top card of your library. You may put it into your " +
                "graveyard.)", "3", "3"),
            Card("Veil of Summer", "{G}", "Instant",
                "Draw a card if an opponent has cast a blue or black spell this turn. Spells you control can't be countered this turn. You and permanents you " +
                "control gain hexproof from blue and from black until end of turn. (You and they can't be the targets of blue or black spells or abilities your " +
                "opponents control.)"),
            Card("Vengeful Warchief", "{4}{B}", "Creature — Orc Warrior",
                "Whenever you lose life for the first time each turn, put a +1/+1 counter on this creature. (Damage causes loss of life.)", "4", "4"),
            Card("Vesuva", "", "Land",
                "You may have this land enter tapped as a copy of any land on the battlefield."),
            Card("Veyran, Voice of Duality", "{1}{U}{R}", "Legendary Creature — Efreet Wizard",
                "Magecraft — Whenever you cast or copy an instant or sorcery spell, Veyran gets +1/+1 until end of turn.\nIf you casting or copying an instant or " +
                "sorcery spell causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time.", "2", "2"),
            Card("Victimize", "{2}{B}", "Sorcery",
                "Choose two target creature cards in your graveyard. Sacrifice a creature. If you do, return the chosen cards to the battlefield tapped."),
            Card("Vigor", "{3}{G}{G}{G}", "Creature — Elemental Incarnation",
                "Trample\nIf damage would be dealt to another creature you control, prevent that damage. Put a +1/+1 counter on that creature for each 1 damage " +
                "prevented this way.\nWhen Vigor is put into a graveyard from anywhere, shuffle it into its owner's library.", "6", "6"),
            Card("Villainous Wealth", "{X}{B}{G}{U}", "Sorcery",
                "Target opponent exiles the top X cards of their library. You may cast any number of spells with mana value X or less from among them without " +
                "paying their mana costs."),
            Card("Viridian Revel", "{1}{G}{G}", "Enchantment",
                "Whenever an artifact is put into an opponent's graveyard from the battlefield, you may draw a card."),
            Card("Vivi Ornitier", "{1}{U}{R}", "Legendary Creature — Wizard",
                "{0}: Add X mana in any combination of {U} and/or {R}, where X is Vivi Ornitier's power. Activate only during your turn and only once each " +
                "turn.\nWhenever you cast a noncreature spell, put a +1/+1 counter on Vivi Ornitier and it deals 1 damage to each opponent.", "0", "3"),
            Card("Vivid Crag", "", "Land",
                "This land enters tapped with two charge counters on it.\n{T}: Add {R}.\n{T}, Remove a charge counter from this land: Add one mana of any color."),
            Card("Voice of Resurgence", "{G}{W}", "Creature — Elemental",
                "Whenever an opponent casts a spell during your turn and when this creature dies, create a green and white Elemental creature token with \"This " +
                "token's power and toughness are each equal to the number of creatures you control.\"", "2", "2"),
            Card("Voice of Victory", "{1}{W}", "Creature — Human Bard",
                "Mobilize 2 (Whenever this creature attacks, create two tapped and attacking 1/1 red Warrior creature tokens. Sacrifice them at the beginning of " +
                "the next end step.)\nYour opponents can't cast spells during your turn.", "1", "3"),
            Card("Vorinclex, Monstrous Raider", "{4}{G}{G}", "Legendary Creature — Phyrexian Praetor",
                "Trample, haste\nIf you would put one or more counters on a permanent or player, put twice that many of each of those kinds of counters on " +
                "that permanent or player instead.\nIf an opponent would put one or more counters on a permanent or player, they put half that many of each " +
                "of those kinds of counters on that permanent or player instead, rounded down.", "6", "6"),
            Card("Vorinclex, Voice of Hunger", "{6}{G}{G}", "Legendary Creature — Phyrexian Praetor",
                "Trample\nWhenever you tap a land for mana, add one mana of any type that land produced.\nWhenever an opponent taps a land for mana, that " +
                "land doesn't untap during its controller's next untap step.", "7", "6"),
            Card("Wake the Past", "{5}{R}{W}", "Sorcery",
                "Return all artifact cards from your graveyard to the battlefield. They gain haste until end of turn."),
            Card("Walking Ballista", "{X}{X}", "Artifact Creature — Construct",
                "This creature enters with X +1/+1 counters on it.\n{4}: Put a +1/+1 counter on this creature.\nRemove a +1/+1 counter from this creature: It" +
                " deals 1 damage to any target.", "0", "0"),
            Card("Wall of Glare", "{1}{W}", "Creature — Wall",
                "Defender (This creature can't attack.)\nThis creature can block any number of creatures.", "0", "5"),
            Card("War Room", "", "Land",
                "{T}: Add {C}.\n{3}, {T}, Pay life equal to the number of colors in your commanders' color identity: Draw a card."),
            Card("Warstorm Surge", "{5}{R}", "Enchantment",
                "Whenever a creature you control enters, it deals damage equal to its power to any target."),
            Card("Watcher in the Web", "{4}{G}", "Creature — Spider",
                "Reach (This creature can block creatures with flying.)\nThis creature can block an additional seven creatures each combat.", "2", "5"),
            Card("Wavebreak Hippocamp", "{2}{U}", "Enchantment Creature — Horse Fish",
                "Whenever you cast your first spell during each opponent's turn, draw a card.", "2", "2"),
            Card("Wayward Swordtooth", "{2}{G}", "Creature — Dinosaur",
                "Ascend (If you control ten or more permanents, you get the city's blessing for the rest of the game.)\nYou may play an additional land on each of " +
                "your turns.\nThis creature can't attack or block unless you have the city's blessing.", "5", "5"),
            Card("Welcoming Vampire", "{2}{W}", "Creature — Vampire",
                "Flying\nWhenever one or more other creatures you control with power 2 or less enter, draw a card. This ability triggers only once each turn.", "2", "3"),
            Card("Well of Lost Dreams", "{4}", "Artifact",
                "Whenever you gain life, you may pay {X}, where X is less than or equal to the amount of life you gained. If you do, draw X cards."),
            Card("Wheel of Fortune", "{2}{R}", "Sorcery",
                "Each player discards their hand, then draws seven cards."),
            Card("Whip of Erebos", "{2}{B}{B}", "Legendary Enchantment Artifact",
                "Creatures you control have lifelink.\n{2}{B}{B}, {T}: Return target creature card from your graveyard to the battlefield. It gains haste. Exile it " +
                "at the beginning of the next end step. If it would leave the battlefield, exile it instead of putting it anywhere else. Activate only as a sorcery."),
            Card("Whispersilk Cloak", "{3}", "Artifact — Equipment",
                "Equipped creature can't be blocked and has shroud. (It can't be the target of spells or abilities.)\nEquip {2}"),
            Card("Wild Growth", "{G}", "Enchantment — Aura",
                "Enchant land\nWhenever enchanted land is tapped for mana, its controller adds an additional {G}."),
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
            Card("Winding Constrictor", "{B}{G}", "Creature — Snake",
                "If one or more counters would be put on an artifact or creature you control, that many plus one of each of those kinds of counters are put " +
                "on that permanent instead.\nIf you would get one or more counters, you get that many plus one of each of those kinds of counters instead.", "2", "3"),
            Card("Wishclaw Talisman", "{1}{B}", "Artifact",
                "This artifact enters with three wish counters on it.\n{1}, {T}, Remove a wish counter from this artifact: Search your library for a card, put it " +
                "into your hand, then shuffle. An opponent gains control of this artifact. Activate only during your turn."),
            Card("Witch's Clinic", "", "Land",
                "{T}: Add {C}.\n{2}, {T}: Target commander gains lifelink until end of turn."),
            Card("Witch's Cottage", "", "Land — Swamp",
                "({T}: Add {B}.)\nThis land enters tapped unless you control three or more other Swamps.\nWhen this land enters untapped, you may put target " +
                "creature card from your graveyard on top of your library."),
            Card("Wizard Class", "{U}", "Enchantment — Class",
                "(Gain the next level as a sorcery to add its ability.)\nYou have no maximum hand size.\n{2}{U}: Level 2\nWhen this Class becomes level 2, draw two " +
                "cards.\n{4}{U}: Level 3\nWhenever you draw a card, put a +1/+1 counter on target creature you control."),
            Card("Wonder", "{3}{U}", "Creature — Incarnation",
                "Flying\nAs long as this card is in your graveyard and you control an Island, creatures you control have flying.", "2", "2"),
            Card("Worldly Tutor", "{G}", "Instant",
                "Search your library for a creature card, reveal it, then shuffle and put the card on top."),
            Card("Wrath of God", "{2}{W}{W}", "Sorcery",
                "Destroy all creatures. They can't be regenerated."),
            Card("Xorn", "{2}{R}", "Creature — Elemental",
                "If you would create one or more Treasure tokens, instead create those tokens plus an additional Treasure token.", "3", "2"),
            Card("Yarok, the Desecrated", "{2}{B}{G}{U}", "Legendary Creature — Elemental Horror",
                "Deathtouch, lifelink\nIf a permanent entering causes a triggered ability of a permanent you control to trigger, that ability triggers an " +
                "additional time.", "3", "5")
        }.ToDictionary(c => c.Name);

        public static IEnumerable<string> Names => ByName.Keys;

        public static CardDefinition Real(string name) => ByName[name];

        private static CardDefinition Card(string name, string cost, string typeLine, string text, string power = null, string toughness = null, int? loyalty = null)
        {
            var card = MockDecks.Card(name, cost, typeLine, text, loyalty: loyalty);
            return power == null ? card : TestCards.WithStats(card, power, toughness);
        }
    }

    /// <summary>Every line of these cards has to be understood. The other tests check that the cards do what they say.</summary>
    public sealed class RealCardsTests
    {
        [TestCaseSource(typeof(RealCards), nameof(RealCards.Names))]
        public void WorksCompletely(string name)
        {
            var report = DeckCoverageReport.Create("One card", new[] { RealCards.Real(name) }).Cards.Single();
            Assert.That(report.UnimplementedLines, Is.Empty);
            Assert.That(report.Level, Is.EqualTo(CoverageLevel.Full));
        }
    }
}

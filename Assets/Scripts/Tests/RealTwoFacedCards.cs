using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Tests
{
    /// <summary>Cards with two faces or halves and their official text, as in <see cref="RealCards"/>. All of them have to stay Full.</summary>
    internal static class RealTwoFacedCards
    {
        private static readonly Dictionary<string, CardDefinition> ByName = new[]
        {
            TestCards.TwoFaced("transform",
                Card("Aang, at the Crossroads", "{2}{G}{W}{U}", "Legendary Creature — Human Avatar Ally",
                    "Flying\nWhen Aang enters, look at the top five cards of your library. You may put a creature card with mana value 4 or less from among them " +
                    "onto the battlefield. Put the rest on the bottom of your library in a random order.\nWhen another creature you control leaves the " +
                    "battlefield, transform Aang at the beginning of the next upkeep.", "3", "3"),
                Card("Aang, Destined Savior", "", "Legendary Creature — Avatar Ally",
                    "Flying\nLand creatures you control have vigilance.\nAt the beginning of combat on your turn, earthbend 2. (Target land you control becomes a " +
                    "0/0 creature with haste that's still a land. Put two +1/+1 counters on it. When it dies or is exiled, return it to the battlefield tapped.)", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Aang, Swift Savior", "{1}{W}{U}", "Legendary Creature — Human Avatar Ally",
                    "Flash\nFlying\nWhen Aang enters, airbend up to one other target creature or spell. (Exile it. While it's exiled, its owner may cast it for {2} " +
                    "rather than its mana cost.)\nWaterbend {8}: Transform Aang.", "2", "3"),
                Card("Aang and La, Ocean's Fury", "", "Legendary Creature — Avatar Spirit Ally",
                    "Reach, trample\nWhenever Aang and La attack, put a +1/+1 counter on each tapped creature you control.", "5", "5")),
            TestCards.TwoFaced("transform",
                Card("Aclazotz, Deepest Betrayal", "{3}{B}{B}", "Legendary Creature — Bat God",
                    "Flying, lifelink\nWhenever Aclazotz attacks, each opponent discards a card. For each opponent who can't, you draw a card.\nWhenever an " +
                    "opponent discards a land card, create a 1/1 black Bat creature token with flying.\nWhen Aclazotz dies, return it to the battlefield tapped " +
                    "and transformed under its owner's control.", "4", "4"),
                Card("Temple of the Dead", "", "Land",
                    "(Transforms from Aclazotz, Deepest Betrayal.)\n{T}: Add {B}.\n{2}{B}, {T}: Transform this land. Activate only if a player has one or fewer " +
                    "cards in hand and only as a sorcery.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Agadeem's Awakening", "{X}{B}{B}{B}", "Sorcery",
                    "Return from your graveyard to the battlefield any number of target creature cards that each have a different mana value X or less."),
                Card("Agadeem, the Undercrypt", "", "Land",
                    "As this land enters, you may pay 3 life. If you don't, it enters tapped.\n{T}: Add {B}.")),
            TestCards.TwoFaced("transform",
                Card("Ajani, Nacatl Pariah", "{1}{W}", "Legendary Creature — Cat Warrior",
                    "When Ajani enters, create a 2/1 white Cat Warrior creature token.\nWhenever one or more other Cats you control die, you may exile Ajani, then " +
                    "return him to the battlefield transformed under his owner's control.", "1", "2"),
                Card("Ajani, Nacatl Avenger", "", "Legendary Planeswalker — Ajani",
                    "+2: Put a +1/+1 counter on each Cat you control.\n0: Create a 2/1 white Cat Warrior creature token. When you do, if you control a red permanent " +
                    "other than Ajani, he deals damage equal to the number of creatures you control to any target.\n−4: Each opponent chooses an artifact, a creature, " +
                    "an enchantment, and a planeswalker from among the nonland permanents they control, then sacrifices the rest.", loyalty: 3)),
            TestCards.TwoFaced("adventure",
                Card("Altar of Bhaal", "{1}{B}", "Artifact",
                    "{2}{B}, {T}, Exile a creature you control: Return target creature card from your graveyard to the battlefield. Activate only as a sorcery."),
                Card("Bone Offering", "{2}{B}", "Sorcery — Adventure",
                    "Create a tapped 4/1 black Skeleton creature token with menace. (Then exile this card. You may cast the artifact later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Altar of the Wretched", "{2}{B}", "Artifact",
                    "When this artifact enters, you may sacrifice a nontoken creature. If you do, draw X cards, then mill X cards, where X is that creature's " +
                    "power.\nCraft with one or more creatures {2}{B}{B}\n{2}{B}: Return this card from your graveyard to your hand."),
                Card("Wretched Bonemass", "", "Creature — Skeleton Horror",
                    "Wretched Bonemass's power and toughness are each equal to the total power of the exiled cards used to craft it.\nThis creature has flying as " +
                    "long as an exiled card used to craft it has flying. The same is true for first strike, double strike, deathtouch, haste, hexproof, " +
                    "indestructible, lifelink, menace, protection, reach, trample, and vigilance.", "*", "*")),
            TestCards.TwoFaced("adventure",
                Card("An Unexpected Party", "{2}{W}{W}", "Enchantment",
                    "As this enchantment enters, choose a creature type.\nCreatures you control of the chosen type get +2/+2."),
                Card("At the Door", "{X}{2}{W}", "Sorcery — Adventure",
                    "Create X 2/2 red Dwarf creature tokens. (Then exile this card. You may cast the enchantment later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Archangel Avacyn", "{3}{W}{W}", "Legendary Creature — Angel",
                    "Flash\nFlying, vigilance\nWhen Archangel Avacyn enters, creatures you control gain indestructible until end of turn.\nWhen a non-Angel " +
                    "creature you control dies, transform Archangel Avacyn at the beginning of the next upkeep.", "4", "4"),
                Card("Avacyn, the Purifier", "", "Legendary Creature — Angel",
                    "Flying\nWhen this creature transforms into Avacyn, the Purifier, it deals 3 damage to each other creature and each opponent.", "6", "5")),
            TestCards.TwoFaced("transform",
                Card("Arguel's Blood Fast", "{1}{B}", "Legendary Enchantment",
                    "{1}{B}, Pay 2 life: Draw a card.\nAt the beginning of your upkeep, if you have 5 or less life, you may transform Arguel's Blood Fast."),
                Card("Temple of Aclazotz", "", "Legendary Land",
                    "(Transforms from Arguel's Blood Fast.)\n{T}: Add {B}.\n{T}, Sacrifice a creature: You gain life equal to the sacrificed creature's toughness.")),
            TestCards.TwoFaced("transform",
                Card("Arlinn Kord", "{2}{R}{G}", "Legendary Planeswalker — Arlinn",
                    "+1: Until end of turn, up to one target creature gets +2/+2 and gains vigilance and haste.\n0: Create a 2/2 green Wolf creature token. " +
                    "Transform Arlinn Kord.", loyalty: 3),
                Card("Arlinn, Embraced by the Moon", "", "Legendary Planeswalker — Arlinn",
                    "+1: Creatures you control get +1/+1 and gain trample until end of turn.\n−1: Arlinn deals 3 damage to any target. Transform Arlinn.\n−6: You " +
                    "get an emblem with \"Creatures you control have haste and '{T}: This creature deals damage equal to its power to any target.'\"")),
            TestCards.TwoFaced("transform",
                Card("Arlinn, the Pack's Hope", "{2}{R}{G}", "Legendary Planeswalker — Arlinn",
                    "Daybound (If a player casts no spells during their own turn, it becomes night next turn.)\n+1: Until your next turn, you may cast " +
                    "creature spells as though they had flash, and each creature you control enters with an additional +1/+1 counter on it.\n−3: Create " +
                    "two 2/2 green Wolf creature tokens.", loyalty: 4),
                Card("Arlinn, the Moon's Fury", "", "Legendary Planeswalker — Arlinn",
                    "Nightbound (If a player casts at least two spells during their own turn, it becomes day next turn.)\n+2: Add {R}{G}.\n0: Until end of " +
                    "turn, Arlinn becomes a 5/5 Werewolf creature with trample, indestructible, and haste.", loyalty: 4)),
            TestCards.TwoFaced("transform",
                Card("Ashling, Rekindled", "{1}{R}", "Legendary Creature — Elemental Sorcerer",
                    "Whenever this creature enters or transforms into Ashling, Rekindled, you may discard a card. If you do, draw a card.\nAt the beginning of " +
                    "your first main phase, you may pay {U}. If you do, transform Ashling.", "1", "3"),
                Card("Ashling, Rimebound", "", "Legendary Creature — Elemental Wizard",
                    "Whenever this creature transforms into Ashling, Rimebound and at the beginning of your first main phase, add two mana of any one color. " +
                    "Spend this mana only to cast spells with mana value 4 or greater.\nAt the beginning of your first main phase, you may pay {R}. If you do, " +
                    "transform Ashling.", "1", "3")),
            TestCards.TwoFaced("transform",
                Card("Avabruck Caretaker", "{4}{G}{G}", "Creature — Human Werewolf",
                    "Hexproof\nAt the beginning of combat on your turn, put two +1/+1 counters on another target creature you control.\nDaybound (If a player " +
                    "casts no spells during their own turn, it becomes night next turn.)", "4", "4"),
                Card("Hollowhenge Huntmaster", "", "Creature — Werewolf",
                    "Hexproof\nOther permanents you control have hexproof.\nAt the beginning of combat on your turn, put two +1/+1 counters on each creature you " +
                    "control.\nNightbound (If a player casts at least two spells during their own turn, it becomes day next turn.)", "6", "6")),
            TestCards.TwoFaced("transform",
                Card("Avatar Aang", "{R}{G}{W}{U}", "Legendary Creature — Human Avatar Ally",
                    "Flying, firebending 2\nWhenever you waterbend, earthbend, firebend, or airbend, draw a card. Then if you've done all four this turn, transform " +
                    "Avatar Aang.", "4", "4"),
                Card("Aang, Master of Elements", "", "Legendary Creature — Avatar Ally",
                    "Flying\nSpells you cast cost {W}{U}{B}{R}{G} less to cast. (This can reduce generic costs.)\nAt the beginning of each upkeep, you may transform " +
                    "Aang, Master of Elements. If you do, you gain 4 life, draw four cards, put four +1/+1 counters on him, and he deals 4 damage to each opponent.", "6", "6")),
            TestCards.TwoFaced("transform",
                Card("Ayara, Widow of the Realm", "{1}{B}{B}", "Legendary Creature — Elf Noble",
                    "{T}, Sacrifice another creature or artifact: Ayara deals X damage to target opponent or battle and you gain X life, where X is the " +
                    "sacrificed permanent's mana value.\n{5}{R/P}: Transform Ayara. Activate only as a sorcery. ({R/P} can be paid with either {R} or 2 " +
                    "life.)", "3", "3"),
                Card("Ayara, Furnace Queen", "", "Legendary Creature — Phyrexian Elf Noble",
                    "At the beginning of combat on your turn, return up to one target artifact or creature card from your graveyard to the battlefield. It " +
                    "gains haste. Exile it at the beginning of the next end step.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Azor's Gateway", "{2}", "Legendary Artifact",
                    "{1}, {T}: Draw a card, then exile a card from your hand. If cards with five or more different mana values are exiled with Azor's " +
                    "Gateway, you gain 5 life, untap Azor's Gateway, and transform it."),
                Card("Sanctum of the Sun", "", "Legendary Land",
                    "(Transforms from Azor's Gateway.)\n{T}: Add X mana of any one color, where X is your life total.")),
            TestCards.TwoFaced("transform",
                Card("Azusa's Many Journeys", "{1}{G}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — You may play an additional land this turn.\nII — You gain 3 life.\n" +
                    "III — Exile this Saga, then return it to the battlefield transformed under your control."),
                Card("Likeness of the Seeker", "", "Enchantment Creature — Human Monk",
                    "Whenever this creature becomes blocked, untap up to three lands you control.", "3", "3")),
            TestCards.TwoFaced("modal_dfc",
                Card("Bala Ged Recovery", "{2}{G}", "Sorcery",
                    "Return target card from your graveyard to your hand."),
                Card("Bala Ged Sanctuary", "", "Land",
                    "This land enters tapped.\n{T}: Add {G}.")),
            TestCards.TwoFaced("transform",
                Card("Balamb Garden, SeeD Academy", "", "Land — Town",
                    "This land enters tapped.\n{T}: Add {G} or {U}.\n{5}{G}{U}, {T}: Transform this land. This ability costs {1} less to activate for each other " +
                    "Town you control."),
                Card("Balamb Garden, Airborne", "", "Legendary Artifact — Vehicle",
                    "Flying\nWhenever Balamb Garden attacks, draw a card.\nCrew 1 (Tap any number of creatures you control with total power 1 or more: This Vehicle " +
                    "becomes an artifact creature until end of turn.)", "5", "4")),
            TestCards.TwoFaced("adventure",
                Card("Beanstalk Giant", "{6}{G}", "Creature — Giant",
                    "Beanstalk Giant's power and toughness are each equal to the number of lands you control.", "*", "*"),
                Card("Fertile Footsteps", "{2}{G}", "Sorcery — Adventure",
                    "Search your library for a basic land card, put it onto the battlefield, then shuffle. (Then exile this card. You may cast the creature later " +
                    "from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Beanstalk Wurm", "{4}{G}", "Creature — Plant Wurm",
                    "Reach", "5", "4"),
                Card("Plant Beans", "{1}{G}", "Sorcery — Adventure",
                    "You may play an additional land this turn. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Bilbo, Luckwearer", "{1}{U}", "Legendary Creature — Halfling Rogue",
                    "Bilbo can't be blocked.\nWhenever Bilbo deals combat damage to a player, draw a card, then discard a card.", "1", "1"),
                Card("Burglar's Plot", "{4}{U}", "Sorcery — Adventure",
                    "Exchange control of two target nonland permanents that share a card type. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Birgi, God of Storytelling", "{2}{R}", "Legendary Creature — God",
                    "Whenever you cast a spell, add {R}. Until end of turn, you don't lose this mana as steps and phases end.\nCreatures you control can boast " +
                    "twice during each of your turns rather than once.", "3", "3"),
                Card("Harnfel, Horn of Bounty", "{4}{R}", "Legendary Artifact",
                    "Discard a card: Exile the top two cards of your library. You may play those cards this turn.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Blackbloom Rogue", "{2}{B}", "Creature — Human Rogue",
                    "Menace (This creature can't be blocked except by two or more creatures.)\nThis creature gets +3/+0 as long as an opponent has eight or more " +
                    "cards in their graveyard.", "2", "3"),
                Card("Blackbloom Bog", "", "Land",
                    "This land enters tapped.\n{T}: Add {B}.")),
            TestCards.TwoFaced("prepare",
                Card("Blazing Firesinger", "{2}{R}", "Creature — Dwarf Bard",
                    "This creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "2", "3"),
                Card("Seething Song", "{2}{R}", "Instant",
                    "Add {R}{R}{R}{R}{R}.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Blex, Vexing Pest", "{2}{G}", "Legendary Creature — Pest",
                    "Other Pests, Bats, Insects, Snakes, and Spiders you control get +1/+1.\nWhen Blex dies, you gain 4 life.", "3", "2"),
                Card("Search for Blex", "{2}{B}{B}", "Sorcery",
                    "Look at the top five cards of your library. You may put any number of them into your hand and the rest into your graveyard. You lose " +
                    "3 life for each card you put into your hand this way.")),
            TestCards.TwoFaced("transform",
                Card("Blitzwing, Cruel Tormentor", "{5}{B}", "Legendary Artifact Creature — Robot",
                    "More Than Meets the Eye {3}{B} (You may cast this card converted for {3}{B}.)\nAt the beginning of your end step, target opponent " +
                    "loses life equal to the life that player lost this turn. If no life is lost this way, convert Blitzwing.", "6", "5"),
                Card("Blitzwing, Adaptive Assailant", "", "Legendary Artifact — Vehicle",
                    "Living metal (During your turn, this Vehicle is also a creature.)\nAt the beginning of combat on your turn, choose flying or " +
                    "indestructible at random. Blitzwing gains that ability until end of turn.\nWhenever Blitzwing deals combat damage to a player, " +
                    "convert it.", "3", "5")),
            TestCards.TwoFaced("transform",
                Card("Bloodline Keeper", "{2}{B}{B}", "Creature — Vampire",
                    "Flying\n{T}: Create a 2/2 black Vampire creature token with flying.\n{B}: Transform this creature. Activate only if you control five or more " +
                    "Vampires.", "3", "3"),
                Card("Lord of Lineage", "", "Creature — Vampire",
                    "Flying\nOther Vampire creatures you control get +2/+2.\n{T}: Create a 2/2 black Vampire creature token with flying.", "5", "5")),
            TestCards.TwoFaced("prepare",
                Card("Bloodline Recollector", "{1}{B}", "Creature — Vampire Warlock",
                    "At the beginning of each end step, if three or more creatures died this turn, this creature becomes prepared. (While it's prepared, you may " +
                    "cast a copy of its spell. Doing so unprepares it.)", "2", "2"),
                Card("Ancestral Craving", "{B}", "Instant",
                    "Target player draws three cards and loses 3 life.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Bloodsoaked Insight", "{5}{B/R}{B/R}", "Sorcery",
                    "This spell costs {1} less to cast for each 1 life your opponents have lost this turn.\nTarget opponent exiles the top three cards of their " +
                    "library. Until the end of your next turn, you may play those cards. If you cast a spell this way, mana of any type can be spent to cast it."),
                Card("Sanguine Morass", "", "Land",
                    "This land enters tapped.\n{T}: Add {B} or {R}.")),
            TestCards.TwoFaced("adventure",
                Card("Bloomvine Regent", "{3}{G}{G}", "Creature — Dragon",
                    "Flying\nWhenever this creature or another Dragon you control enters, you gain 3 life.", "4", "5"),
                Card("Claim Territory", "{2}{G}", "Sorcery — Omen",
                    "Search your library for up to two basic Forest cards, reveal them, put one onto the battlefield tapped and the other into your hand, then " +
                    "shuffle. (Also shuffle this card.)")),
            TestCards.TwoFaced("adventure",
                Card("Bofur, Reliable Guardian", "{W}", "Legendary Creature — Dwarf Scout",
                    "Lifelink", "1", "1"),
                Card("Concerted Care", "{1}{W}", "Instant — Adventure",
                    "Target artifact or creature you control gains hexproof and indestructible until end of turn. (Then exile this card. You may cast the creature " +
                    "later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Bonecrusher Giant", "{2}{R}", "Creature — Giant",
                    "Whenever this creature becomes the target of a spell, this creature deals 2 damage to that spell's controller.", "4", "3"),
                Card("Stomp", "{1}{R}", "Instant — Adventure",
                    "Damage can't be prevented this turn. Stomp deals 2 damage to any target.")),
            TestCards.TwoFaced("split",
                Card("Bottomless Pool", "{U}", "Enchantment — Room",
                    "When you unlock this door, return up to one target creature to its owner's hand.\n(You may cast either half. That door unlocks on the " +
                    "battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Locker Room", "{4}{U}", "Enchantment — Room",
                    "Whenever one or more creatures you control deal combat damage to a player, draw a card.\n(You may cast either half. That door unlocks on " +
                    "the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("adventure",
                Card("Bramble Familiar", "{1}{G}", "Creature — Elemental Raccoon",
                    "{T}: Add {G}.\n{1}{G}, {T}, Discard a card: Return this creature to its owner's hand.", "2", "2"),
                Card("Fetch Quest", "{5}{G}{G}", "Sorcery — Adventure",
                    "Mill seven cards. Then put a creature, enchantment, or land card from among the milled cards onto the battlefield.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Branchloft Pathway", "", "Land",
                    "{T}: Add {G}."),
                Card("Boulderloft Pathway", "", "Land",
                    "{T}: Add {W}.")),
            TestCards.TwoFaced("transform",
                Card("Brass's Tunnel-Grinder", "{2}{R}", "Legendary Artifact",
                    "When Brass's Tunnel-Grinder enters, discard any number of cards, then draw that many cards plus one.\nAt the beginning of your end step, if " +
                    "you descended this turn, put a bore counter on Brass's Tunnel-Grinder. Then if there are three or more bore counters on it, remove those " +
                    "counters and transform it. (You descended if a permanent card was put into your graveyard from anywhere.)"),
                Card("Tecutlan, the Searing Rift", "", "Legendary Land — Cave",
                    "(Transforms from Brass's Tunnel-Grinder.)\n{T}: Add {R}.\nWhenever you cast a permanent spell using mana produced by Tecutlan, discover X, " +
                    "where X is that spell's mana value.")),
            TestCards.TwoFaced("adventure",
                Card("Brazen Borrower", "{1}{U}{U}", "Creature — Faerie Rogue",
                    "Flash\nFlying\nThis creature can block only creatures with flying.", "3", "1"),
                Card("Petty Theft", "{1}{U}", "Instant — Adventure",
                    "Return target nonland permanent an opponent controls to its owner's hand.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Bridgeworks Battle", "{2}{G}", "Sorcery",
                    "Target creature you control gets +2/+2 until end of turn. It fights up to one target creature you don't control. (Each deals damage equal to " +
                    "its power to the other.)"),
                Card("Tanglespan Bridgeworks", "", "Land",
                    "As this land enters, you may pay 3 life. If you don't, it enters tapped.\n{T}: Add {G}.")),
            TestCards.TwoFaced("adventure",
                Card("Brightcap Badger", "{3}{G}", "Creature — Badger Druid",
                    "Each Fungus and Saproling you control has \"{T}: Add {G}.\"\nAt the beginning of your end step, create a 1/1 green Saproling creature token.", "3", "4"),
                Card("Fungus Frolic", "{2}{G}", "Instant — Adventure",
                    "Create two 1/1 green Saproling creature tokens. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Brigid, Clachan's Heart", "{2}{W}", "Legendary Creature — Kithkin Warrior",
                    "Whenever this creature enters or transforms into Brigid, Clachan's Heart, create a 1/1 green and white Kithkin creature token.\nAt the beginning " +
                    "of your first main phase, you may pay {G}. If you do, transform Brigid.", "3", "2"),
                Card("Brigid, Doun's Mind", "", "Legendary Creature — Kithkin Soldier",
                    "{T}: Add X {G} or X {W}, where X is the number of other creatures you control.\nAt the beginning of your first main phase, you may pay {W}. If " +
                    "you do, transform Brigid.", "3", "2")),
            TestCards.TwoFaced("modal_dfc",
                Card("Bruce Banner", "{U}", "Legendary Creature — Human Scientist Hero",
                    "{X}{X}, {T}: Draw X cards. Activate only as a sorcery.\n{2}{R}{R}{G}{G}: Transform Bruce Banner. Activate only as a sorcery.", "1", "1"),
                Card("The Incredible Hulk", "{2}{R}{R}{G}{G}", "Legendary Creature — Gamma Berserker Hero",
                    "Reach, trample\nEnrage — Whenever The Incredible Hulk is dealt damage, put a +1/+1 counter on him. If he's attacking, untap him and " +
                    "there is an additional combat phase after this phase.", "8", "8")),
            TestCards.TwoFaced("transform",
                Card("Cecil, Dark Knight", "{B}", "Legendary Creature — Human Knight",
                    "Deathtouch\nDarkness — Whenever Cecil deals damage, you lose that much life. Then if your life total is less than or equal to half " +
                    "your starting life total, untap Cecil and transform it.", "2", "3"),
                Card("Cecil, Redeemed Paladin", "", "Legendary Creature — Human Knight",
                    "Lifelink\nProtect — Whenever Cecil attacks, other attacking creatures gain indestructible until end of turn.", "4", "4")),
            TestCards.TwoFaced("split",
                Card("Central Elevator", "{3}{U}", "Enchantment — Room",
                    "When you unlock this door, search your library for a Room card that doesn't have the same name as a Room you control, reveal it, put " +
                    "it into your hand, then shuffle.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana " +
                    "cost of a locked door to unlock it.)"),
                Card("Promising Stairs", "{2}{U}", "Enchantment — Room",
                    "At the beginning of your upkeep, surveil 1. You win the game if there are eight or more different names among unlocked doors of Rooms " +
                    "you control.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked " +
                    "door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Chalice of Life", "{3}", "Artifact",
                    "{T}: You gain 1 life. Then if you have at least 10 life more than your starting life total, transform this artifact."),
                Card("Chalice of Death", "", "Artifact",
                    "{T}: Target player loses 5 life.")),
            TestCards.TwoFaced("split",
                Card("Charred Foyer", "{3}{R}", "Enchantment — Room",
                    "At the beginning of your upkeep, exile the top card of your library. You may play it this turn.\n(You may cast either half. That door unlocks " +
                    "on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Warped Space", "{4}{R}{R}", "Enchantment — Room",
                    "Once each turn, you may pay {0} rather than pay the mana cost for a spell you cast from exile.\n(You may cast either half. That door unlocks " +
                    "on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Clive, Ifrit's Dominant", "{4}{R}{R}", "Legendary Creature — Human Noble Warrior",
                    "When Clive enters, you may discard your hand, then draw cards equal to your devotion to red. (Each {R} in the mana costs of permanents you " +
                    "control counts toward your devotion to red.)\n{4}{R}{R}, {T}: Exile Clive, then return it to the battlefield transformed under its owner's " +
                    "control. Activate only as a sorcery.", "5", "5"),
                Card("Ifrit, Warden of Inferno", "", "Legendary Enchantment Creature — Saga Demon",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Lunge — Ifrit fights up to one other target creature.\nII, III — " +
                    "Brimstone — Add {R}{R}{R}{R}. If Ifrit has three or more lore counters on it, exile it, then return it to the battlefield (front face up).", "9", "9")),
            TestCards.TwoFaced("split",
                Card("Commit", "{3}{U}", "Instant",
                    "Put target spell or nonland permanent into its owner's library second from the top."),
                Card("Memory", "{4}{U}{U}", "Sorcery",
                    "Aftermath (Cast this spell only from your graveyard. Then exile it.)\nEach player shuffles their hand and graveyard into their library, then " +
                    "draws seven cards.")),
            TestCards.TwoFaced("split",
                Card("Connive", "{2}{U/B}{U/B}", "Sorcery",
                    "Gain control of target creature with power 2 or less."),
                Card("Concoct", "{3}{U}{B}", "Sorcery",
                    "Surveil 3, then return a creature card from your graveyard to the battlefield.")),
            TestCards.TwoFaced("transform",
                Card("Conqueror's Galleon", "{4}", "Artifact — Vehicle",
                    "When this Vehicle attacks, exile it at end of combat, then return it to the battlefield transformed under your control.\nCrew 4 (Tap any " +
                    "number of creatures you control with total power 4 or more: This Vehicle becomes an artifact creature until end of turn.)", "2", "10"),
                Card("Conqueror's Foothold", "", "Land",
                    "(Transforms from Conqueror's Galleon.)\n{T}: Add {C}.\n{2}, {T}: Draw a card, then discard a card.\n{4}, {T}: Draw a card.\n{6}, {T}: Return " +
                    "target card from your graveyard to your hand.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Cosima, God of the Voyage", "{2}{U}", "Legendary Creature — God",
                    "At the beginning of your upkeep, you may exile Cosima. If you do, it gains \"Whenever a land you control enters, if Cosima is exiled, you may put " +
                    "a voyage counter on it. If you don't, return Cosima to the battlefield with X +1/+1 counters on it and draw X cards, where X is the number of " +
                    "voyage counters on it.\"", "2", "4"),
                Card("The Omenkeel", "{1}{U}", "Legendary Artifact — Vehicle",
                    "Whenever a Vehicle you control deals combat damage to a player, that player exiles that many cards from the top of their library. You may play " +
                    "lands from among those cards for as long as they remain exiled.\nCrew 1", "3", "3")),
            TestCards.TwoFaced("split",
                Card("Cramped Vents", "{3}{B}", "Enchantment — Room",
                    "When you unlock this door, this Room deals 6 damage to target creature an opponent controls. You gain life equal to the excess damage " +
                    "dealt this way.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked " +
                    "door to unlock it.)"),
                Card("Access Maze", "{5}{B}{B}", "Enchantment — Room",
                    "Once during each of your turns, you may cast a spell from your hand by paying life equal to its mana value rather than paying its " +
                    "mana cost.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door " +
                    "to unlock it.)")),
            TestCards.TwoFaced("adventure",
                Card("Cruel Somnophage", "{1}{B}", "Creature — Nightmare",
                    "Cruel Somnophage's power and toughness are each equal to the number of creature cards in all graveyards.", "*", "*"),
                Card("Can't Wake Up", "{1}{U}", "Sorcery — Adventure",
                    "Target player mills four cards. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Cryptolith Fragment", "{3}", "Artifact",
                    "This artifact enters tapped.\n{T}: Add one mana of any color. Each player loses 1 life.\nAt the beginning of your upkeep, if each player has " +
                    "10 or less life, transform this artifact."),
                Card("Aurora of Emrakul", "", "Creature — Eldrazi Reflection",
                    "Flying, deathtouch\nWhenever this creature attacks, each opponent loses 3 life.", "1", "4")),
            TestCards.TwoFaced("transform",
                Card("Crystal Fragments", "{W}", "Artifact — Equipment",
                    "Equipped creature gets +1/+1.\n{5}{W}{W}: Exile this Equipment, then return it to the battlefield transformed under its owner's control. " +
                    "Activate only as a sorcery.\nEquip {1}"),
                Card("Summon: Alexander", "", "Enchantment Creature — Saga Construct",
                    "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI, II — Prevent all damage that would be dealt to " +
                    "creatures you control this turn.\nIII — Tap all creatures your opponents control.\nFlying", "4", "3")),
            TestCards.TwoFaced("transform",
                Card("Curious Homunculus", "{1}{U}", "Creature — Homunculus",
                    "{T}: Add {C}. Spend this mana only to cast an instant or sorcery spell.\nAt the beginning of your upkeep, if there are three or more instant " +
                    "and/or sorcery cards in your graveyard, transform this creature.", "1", "1"),
                Card("Voracious Reader", "", "Creature — Eldrazi Homunculus",
                    "Prowess (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)\nInstant and sorcery spells you cast cost {1} " +
                    "less to cast.", "3", "4")),
            TestCards.TwoFaced("split",
                Card("Cut", "{1}{R}", "Sorcery",
                    "Cut deals 4 damage to target creature."),
                Card("Ribbons", "{X}{B}{B}", "Sorcery",
                    "Aftermath (Cast this spell only from your graveyard. Then exile it.)\nEach opponent loses X life.")),
            TestCards.TwoFaced("split",
                Card("Dazzling Theater", "{3}{W}", "Enchantment — Room",
                    "Creature spells you cast have convoke. (Your creatures can help cast those spells. Each creature you tap while casting a creature spell pays " +
                    "for {1} or one mana of that creature's color.)\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay " +
                    "the mana cost of a locked door to unlock it.)"),
                Card("Prop Room", "{2}{W}", "Enchantment — Room",
                    "Untap each creature you control during each other player's untap step.\n(You may cast either half. That door unlocks on the battlefield. As a " +
                    "sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("adventure",
                Card("Decadent Dragon", "{2}{R}{R}", "Creature — Dragon",
                    "Flying, trample\nWhenever this creature attacks, create a Treasure token.", "4", "4"),
                Card("Expensive Taste", "{2}{B}", "Instant — Adventure",
                    "Exile the top two cards of target opponent's library face down. You may look at and play those cards for as long as they remain exiled.")),
            TestCards.TwoFaced("prepare",
                Card("Defacing Duskmage", "{W}{B}", "Creature — Dog Warlock",
                    "Deathtouch\nWhenever an opponent draws their second card each turn, this creature becomes prepared. (While it's prepared, you may cast a " +
                    "copy of its spell. Doing so unprepares it.)", "2", "2"),
                Card("Vandal's Edit", "{1}{W}{B}", "Instant",
                    "Draw two cards. Each player loses 2 life.")),
            TestCards.TwoFaced("split",
                Card("Defiled Crypt", "{3}{B}", "Enchantment — Room",
                    "Whenever one or more cards leave your graveyard, create a 2/2 black Horror enchantment creature token. This ability triggers only once each " +
                    "turn.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock " +
                    "it.)"),
                Card("Cadaver Lab", "{B}", "Enchantment — Room",
                    "When you unlock this door, return target creature card from your graveyard to your hand.\n(You may cast either half. That door unlocks on " +
                    "the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("split",
                Card("Derelict Attic", "{2}{B}", "Enchantment — Room",
                    "When you unlock this door, you draw two cards and you lose 2 life.\n(You may cast either half. That door unlocks on the battlefield. As a " +
                    "sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Widow's Walk", "{3}{B}", "Enchantment — Room",
                    "Whenever a creature you control attacks alone, it gets +1/+0 and gains deathtouch until end of turn.\n(You may cast either half. That door " +
                    "unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Dion, Bahamut's Dominant", "{3}{W}", "Legendary Creature — Human Noble Knight",
                    "Dragonfire Dive — During your turn, Dion and other Knights you control have flying.\nWhen Dion enters, create a 2/2 white Knight creature " +
                    "token.\n{4}{W}{W}, {T}: Exile Dion, then return it to the battlefield transformed under its owner's control. Activate only as a sorcery.", "3", "3"),
                Card("Bahamut, Warden of Light", "", "Legendary Enchantment Creature — Saga Dragon",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI, II — Wings of Light — Put a +1/+1 counter on each other creature " +
                    "you control. Those creatures gain flying until end of turn.\nIII — Gigaflare — Destroy target permanent. Exile Bahamut, then return it to " +
                    "the battlefield (front face up).\nFlying", "5", "5")),
            TestCards.TwoFaced("prepare",
                Card("Dirgur Focusmage", "{2}{U}", "Creature — Djinn Monk",
                    "Instant and sorcery spells you cast cost {1} less to cast.\nWhenever you cast an instant or sorcery spell with mana value 5 or greater from " +
                    "your hand, this creature becomes prepared.", "1", "4"),
                Card("Braingeyser", "{X}{U}{U}", "Sorcery",
                    "Target player draws X cards.")),
            TestCards.TwoFaced("adventure",
                Card("Dirgur Island Dragon", "{5}{U}", "Creature — Dragon",
                    "Flying\nWard {2} (Whenever this creature becomes the target of a spell or ability an opponent controls, counter it unless that player pays " +
                    "{2}.)", "4", "4"),
                Card("Skimming Strike", "{1}{U}", "Instant — Omen",
                    "Tap up to one target creature. Draw a card. (Then shuffle this card into its owner's library.)")),
            TestCards.TwoFaced("transform",
                Card("Docent of Perfection", "{3}{U}{U}", "Creature — Insect Horror",
                    "Flying\nWhenever you cast an instant or sorcery spell, create a 1/1 blue Human Wizard creature token. Then if you control three or more " +
                    "Wizards, transform this creature.", "5", "4"),
                Card("Final Iteration", "", "Creature — Eldrazi Insect",
                    "Flying\nWizards you control get +2/+1 and have flying.\nWhenever you cast an instant or sorcery spell, create a 1/1 blue Human Wizard creature " +
                    "token.", "6", "5")),
            TestCards.TwoFaced("split",
                Card("Dollmaker's Shop", "{1}{W}", "Enchantment — Room",
                    "Whenever one or more non-Toy creatures you control attack a player, create a 1/1 white Toy artifact creature token.\n(You may cast either " +
                    "half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Porcelain Gallery", "{4}{W}{W}", "Enchantment — Room",
                    "Creatures you control have base power and toughness each equal to the number of creatures you control.\n(You may cast either half. That door " +
                    "unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Dormant Grove", "{3}{G}", "Enchantment",
                    "At the beginning of combat on your turn, put a +1/+1 counter on target creature you control. Then if that creature has toughness 6 or " +
                    "greater, transform this enchantment."),
                Card("Gnarled Grovestrider", "", "Creature — Treefolk",
                    "Vigilance\nOther creatures you control have vigilance.", "3", "6")),
            TestCards.TwoFaced("transform",
                Card("Dowsing Device", "{1}{R}", "Artifact",
                    "Whenever this artifact or another artifact you control enters, up to one target creature you control gets +1/+0 and gains haste until end of " +
                    "turn. Then transform this artifact if you control four or more artifacts."),
                Card("Geode Grotto", "", "Land — Cave",
                    "(Transforms from Dowsing Device.)\n{T}: Add {R}.\n{2}{R}, {T}: Until end of turn, target creature gains haste and gets +X/+0, where X is the " +
                    "number of artifacts you control. Activate only as a sorcery.")),
            TestCards.TwoFaced("adventure",
                Card("Dread Linnorm", "{6}{G}", "Creature — Snake Dragon",
                    "This creature can't be blocked by creatures with power 3 or less.", "7", "6"),
                Card("Scale Deflection", "{3}{G}", "Instant — Adventure",
                    "Put two +1/+1 counters on target creature and untap it. It gains hexproof until end of turn. (Then exile this card. You may cast the creature " +
                    "later from exile.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Drowner of Truth", "{5}{G/U}{G/U}", "Creature — Eldrazi",
                    "Devoid (This card has no color.)\nWhen you cast this spell, if {C} was spent to cast it, create two 0/1 colorless Eldrazi Spawn creature " +
                    "tokens with \"Sacrifice this token: Add {C}.\"", "7", "6"),
                Card("Drowned Jungle", "", "Land",
                    "This land enters tapped.\n{T}: Add {G} or {U}.")),
            TestCards.TwoFaced("split",
                Card("Dusk", "{2}{W}{W}", "Sorcery",
                    "Destroy all creatures with power 3 or greater."),
                Card("Dawn", "{3}{W}{W}", "Sorcery",
                    "Aftermath (Cast this spell only from your graveyard. Then exile it.)\nReturn all creature cards with power 2 or less from your graveyard to " +
                    "your hand.")),
            TestCards.TwoFaced("transform",
                Card("Duskwatch Recruiter", "{1}{G}", "Creature — Human Warrior Werewolf",
                    "{2}{G}: Look at the top three cards of your library. You may reveal a creature card from among them and put it into your hand. Put the rest on " +
                    "the bottom of your library in any order.\nAt the beginning of each upkeep, if no spells were cast last turn, transform this creature.", "2", "2"),
                Card("Krallenhorde Howler", "", "Creature — Werewolf",
                    "Creature spells you cast cost {1} less to cast.\nAt the beginning of each upkeep, if a player cast two or more spells last turn, transform " +
                    "this creature.", "3", "3")),
            TestCards.TwoFaced("prepare",
                Card("Eccentric Pestfinder", "{2}{B}{G}", "Creature — Troll Druid",
                    "Trample\nAt the beginning of each end step, if you gained life this turn, this creature becomes prepared. (While it's prepared, you may " +
                    "cast a copy of its spell. Doing so unprepares it.)", "5", "5"),
                Card("Turn Stones", "{B}{G}", "Sorcery",
                    "For each opponent, you create a 1/1 black and green Pest creature token with \"When this token dies, you gain 1 life.\"")),
            TestCards.TwoFaced("modal_dfc",
                Card("Eddie Brock", "{2}{B}", "Legendary Creature — Human Hero Villain",
                    "When Eddie Brock enters, return target creature card with mana value 1 or less from your graveyard to the battlefield.\n{3}{B}{R}{G}: " +
                    "Transform Eddie Brock. Activate only as a sorcery.", "3", "3"),
                Card("Venom, Lethal Protector", "{3}{B}{R}{G}", "Legendary Creature — Symbiote Hero Villain",
                    "Menace, trample, haste\nWhenever Venom attacks, you may sacrifice another creature. If you do, draw X cards, then you may put a permanent " +
                    "card with mana value X or less from your hand onto the battlefield, where X is the sacrificed creature's mana value.", "5", "5")),
            TestCards.TwoFaced("transform",
                Card("Edgar, Charmed Groom", "{2}{W}{B}", "Legendary Creature — Vampire Noble",
                    "Other Vampires you control get +1/+1.\nWhen Edgar dies, return it to the battlefield transformed under its owner's control.", "4", "4"),
                Card("Edgar Markov's Coffin", "", "Legendary Artifact",
                    "At the beginning of your upkeep, create a 1/1 white and black Vampire creature token with lifelink and put a bloodline counter on Edgar " +
                    "Markov's Coffin. Then if there are three or more bloodline counters on it, remove those counters and transform it.")),
            TestCards.TwoFaced("prepare",
                Card("Eiganjo Dynastorian", "{2}{W}", "Creature — Fox Advisor",
                    "Vigilance\nWhenever you attack with two or more creatures, this creature becomes prepared. (While it's prepared, you may cast a copy of its " +
                    "spell. Doing so unprepares it.)", "2", "3"),
                Card("Replenish", "{3}{W}", "Sorcery",
                    "Return all enchantment cards from your graveyard to the battlefield.")),
            TestCards.TwoFaced("transform",
                Card("Eirdu, Carrier of Dawn", "{3}{W}{W}", "Legendary Creature — Elemental God",
                    "Flying, lifelink\nCreature spells you cast have convoke. (Your creatures can help cast those spells. Each creature you tap while casting a " +
                    "creature spell pays for {1} or one mana of that creature's color.)\nAt the beginning of your first main phase, you may pay {B}. If you do, " +
                    "transform Eirdu.", "5", "5"),
                Card("Isilu, Carrier of Twilight", "", "Legendary Creature — Elemental God",
                    "Flying, lifelink\nEach other nontoken creature you control has persist. (When it dies, if it had no -1/-1 counters on it, return it to the " +
                    "battlefield under its owner's control with a -1/-1 counter on it.)\nAt the beginning of your first main phase, you may pay {W}. If you do, " +
                    "transform Isilu.", "5", "5")),
            TestCards.TwoFaced("transform",
                Card("Elbrus, the Binding Blade", "{7}", "Legendary Artifact — Equipment",
                    "Equipped creature gets +1/+0.\nWhen equipped creature deals combat damage to a player, unattach Elbrus, then transform it.\nEquip {1}"),
                Card("Withengar Unbound", "", "Legendary Creature — Demon",
                    "Flying, intimidate, trample (A creature with intimidate can't be blocked except by artifact creatures and/or creatures that share a " +
                    "color with it.)\nWhenever a player loses the game, put thirteen +1/+1 counters on Withengar Unbound.", "13", "13")),
            TestCards.TwoFaced("transform",
                Card("Elesh Norn", "{2}{W}{W}", "Legendary Creature — Phyrexian Praetor",
                    "Vigilance\nWhenever a source an opponent controls deals damage to you or a permanent you control, that source's controller loses 2 life unless " +
                    "they pay {1}.\n{2}{W}, Sacrifice three other creatures: Exile Elesh Norn, then return it to the battlefield transformed under its owner's " +
                    "control. Activate only as a sorcery.", "3", "5"),
                Card("The Argent Etchings", "", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Incubate 2 five times, then transform all Incubator tokens you " +
                    "control.\nII — Creatures you control get +1/+1 and gain double strike until end of turn.\nIII — Destroy all other permanents except for " +
                    "artifacts, lands, and Phyrexians. Exile this Saga, then return it to the battlefield (front face up).")),
            TestCards.TwoFaced("adventure",
                Card("Elusive Otter", "{U}", "Creature — Otter",
                    "Prowess (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)\nCreatures with power less than this creature's " +
                    "power can't block it.", "1", "1"),
                Card("Grove's Bounty", "{X}{G}", "Sorcery — Adventure",
                    "Distribute X +1/+1 counters among any number of target creatures you control. (Then exile this card. You may cast the creature later from " +
                    "exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Embereth Shieldbreaker", "{1}{R}", "Creature — Human Knight",
                    "", "2", "1"),
                Card("Battle Display", "{R}", "Sorcery — Adventure",
                    "Destroy target artifact. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("prepare",
                Card("Emeritus of Abundance", "{2}{G}", "Creature — Elf Druid",
                    "Vigilance\nThis creature enters prepared.\nWhenever this creature attacks, if you control eight or more lands, this creature becomes " +
                    "prepared.", "3", "4"),
                Card("Regrowth", "{1}{G}", "Sorcery",
                    "Return target card from your graveyard to your hand.")),
            TestCards.TwoFaced("prepare",
                Card("Emeritus of Conflict", "{1}{R}", "Creature — Human Wizard",
                    "First strike\nWhenever you cast your third spell each turn, this creature becomes prepared. (While it's prepared, you may cast a copy of " +
                    "its spell. Doing so unprepares it.)", "2", "2"),
                Card("Lightning Bolt", "{R}", "Instant",
                    "Lightning Bolt deals 3 damage to any target.")),
            TestCards.TwoFaced("prepare",
                Card("Emeritus of Ideation", "{3}{U}{U}", "Creature — Human Wizard",
                    "Flying, ward {2}\nThis creature enters prepared.\nWhenever this creature attacks, you may exile eight cards from your graveyard. If you do, " +
                    "this creature becomes prepared.", "5", "5"),
                Card("Ancestral Recall", "{U}", "Instant",
                    "Target player draws three cards.")),
            TestCards.TwoFaced("prepare",
                Card("Emeritus of Truce", "{1}{W}{W}", "Creature — Cat Cleric",
                    "When this creature enters, target player creates a 1/1 white and black Inkling creature token with flying. Then if an opponent controls " +
                    "more creatures than you, this creature becomes prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "3", "3"),
                Card("Swords to Plowshares", "{W}", "Instant",
                    "Exile target creature. Its controller gains life equal to its power.")),
            TestCards.TwoFaced("prepare",
                Card("Emeritus of Woe", "{3}{B}", "Creature — Vampire Warlock",
                    "This creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)\nAt the beginning of your " +
                    "end step, if two or more creatures died this turn, this creature becomes prepared.", "5", "4"),
                Card("Demonic Tutor", "{1}{B}", "Sorcery",
                    "Search your library for a card, put that card into your hand, then shuffle.")),
            TestCards.TwoFaced("transform",
                Card("Emet-Selch, Unsundered", "{1}{U}{B}", "Legendary Creature — Elder Wizard",
                    "Vigilance\nWhenever Emet-Selch enters or attacks, draw a card, then discard a card.\nAt the beginning of your upkeep, if there are fourteen or " +
                    "more cards in your graveyard, you may transform Emet-Selch.", "2", "4"),
                Card("Hades, Sorcerer of Eld", "", "Legendary Creature — Avatar",
                    "Vigilance\nEcho of the Lost — During your turn, you may play cards from your graveyard.\nIf a card or token would be put into your graveyard " +
                    "from anywhere, exile it instead.", "6", "6")),
            TestCards.TwoFaced("transform",
                Card("Enduring Angel", "{2}{W}{W}{W}", "Creature — Angel",
                    "Flying, double strike\nYou have hexproof.\nIf your life total would be reduced to 0 or less, instead transform this creature and your " +
                    "life total becomes 3. Then if this creature didn't transform this way, you lose the game.", "3", "3"),
                Card("Angelic Enforcer", "", "Creature — Angel",
                    "Flying\nYou have hexproof.\nAngelic Enforcer's power and toughness are each equal to your life total.\nWhenever this creature " +
                    "attacks, double your life total.", "*", "*")),
            TestCards.TwoFaced("modal_dfc",
                Card("Esika, God of the Tree", "{1}{G}{G}", "Legendary Creature — God",
                    "Vigilance\n{T}: Add one mana of any color.\nOther legendary creatures you control have vigilance and \"{T}: Add one mana of any color.\"", "1", "4"),
                Card("The Prismatic Bridge", "{W}{U}{B}{R}{G}", "Legendary Enchantment",
                    "At the beginning of your upkeep, reveal cards from the top of your library until you reveal a creature or planeswalker card. Put that card " +
                    "onto the battlefield and the rest on the bottom of your library in a random order.")),
            TestCards.TwoFaced("transform",
                Card("Esper Origins", "{1}{G}", "Sorcery",
                    "Surveil 2. You gain 2 life. If this spell was cast from a graveyard, exile it, then put it onto the battlefield transformed under its owner's " +
                    "control with a finality counter on it. (If a creature with a finality counter on it would die, exile it instead.)\nFlashback {3}{G} (You may cast " +
                    "this card from your graveyard for its flashback cost. Then exile it.)"),
                Card("Summon: Esper Maduin", "", "Enchantment Creature — Saga Elemental",
                    "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — Reveal the top card of your library. If it's a " +
                    "permanent card, put it into your hand.\nII — Add {G}{G}.\nIII — Other creatures you control get +2/+2 and gain trample until end of turn.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Etali, Primal Conqueror", "{5}{R}{R}", "Legendary Creature — Elder Dinosaur",
                    "Trample\nWhen Etali enters, each player exiles cards from the top of their library until they exile a nonland card. You may cast any number of " +
                    "spells from among the nonland cards exiled this way without paying their mana costs.\n{9}{G/P}: Transform Etali. Activate only as a sorcery.", "7", "7"),
                Card("Etali, Primal Sickness", "", "Legendary Creature — Phyrexian Elder Dinosaur",
                    "Trample, indestructible\nWhenever Etali deals combat damage to a player, they get that many poison counters. (A player with ten or more poison " +
                    "counters loses the game.)", "11", "11")),
            TestCards.TwoFaced("split",
                Card("Expansion", "{U/R}{U/R}", "Instant",
                    "Copy target instant or sorcery spell with mana value 4 or less. You may choose new targets for the copy."),
                Card("Explosion", "{X}{U}{U}{R}{R}", "Instant",
                    "Explosion deals X damage to any target. Target player draws X cards.")),
            TestCards.TwoFaced("split",
                Card("Experimental Lab", "{3}{G}", "Enchantment — Room",
                    "When you unlock this door, manifest dread, then put two +1/+1 counters and a trample counter on that creature.\n(You may cast either " +
                    "half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Staff Room", "{2}{G}", "Enchantment — Room",
                    "Whenever a creature you control deals combat damage to a player, turn that creature face up or put a +1/+1 counter on it.\n(You may " +
                    "cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Fable of the Mirror-Breaker", "{2}{R}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Create a 2/2 red Goblin Shaman creature token with \"Whenever this " +
                    "token attacks, create a Treasure token.\"\nII — You may discard up to two cards. If you do, draw that many cards.\nIII — Exile this Saga, then " +
                    "return it to the battlefield transformed under your control."),
                Card("Reflection of Kiki-Jiki", "", "Enchantment Creature — Goblin Shaman",
                    "{1}, {T}: Create a token that's a copy of another target nonlegendary creature you control, except it has haste. Sacrifice it at the beginning " +
                    "of the next end step.", "2", "2")),
            TestCards.TwoFaced("adventure",
                Card("Feral Deathgorger", "{5}{B}", "Creature — Dragon",
                    "Flying, deathtouch\nWhen this creature enters, exile up to two target cards from a single graveyard.", "3", "5"),
                Card("Dusk Sight", "{1}{B}", "Sorcery — Omen",
                    "Put a +1/+1 counter on up to one target creature. Draw a card. (Then shuffle this card into its owner's library.)")),
            TestCards.TwoFaced("split",
                Card("Find", "{B/G}{B/G}", "Sorcery",
                    "Return up to two target creature cards from your graveyard to your hand."),
                Card("Finality", "{4}{B}{G}", "Sorcery",
                    "You may put two +1/+1 counters on a creature you control. Then all creatures get -4/-4 until end of turn.")),
            TestCards.TwoFaced("transform",
                Card("Flamewar, Brash Veteran", "{1}{B}{R}", "Legendary Artifact Creature — Robot",
                    "More Than Meets the Eye {B}{R} (You may cast this card converted for {B}{R}.)\nSacrifice another artifact: Put a +1/+1 counter on " +
                    "Flamewar and convert it. Activate only as a sorcery.\n{1}, Discard your hand: Put all exiled cards you own with intel counters on " +
                    "them into your hand.", "3", "2"),
                Card("Flamewar, Streetwise Operative", "", "Legendary Artifact — Vehicle",
                    "Living metal (During your turn, this Vehicle is also a creature.)\nMenace, deathtouch\nWhenever Flamewar deals combat damage to a " +
                    "player, exile that many cards from the top of your library face down. Put an intel counter on each of them. Convert Flamewar.", "2", "1")),
            TestCards.TwoFaced("adventure",
                Card("Foulmire Knight", "{B}", "Creature — Zombie Knight",
                    "Deathtouch", "1", "1"),
                Card("Profane Insight", "{2}{B}", "Instant — Adventure",
                    "You draw a card and you lose 1 life. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Frolicking Familiar", "{2}{U}", "Creature — Otter Wizard",
                    "Flying\nWhenever you cast an instant or sorcery spell, this creature gets +1/+1 until end of turn.", "2", "2"),
                Card("Blow Off Steam", "{R}", "Instant — Adventure",
                    "Blow Off Steam deals 1 damage to any target. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("split",
                Card("Funeral Room", "{2}{B}", "Enchantment — Room",
                    "Whenever a creature you control dies, each opponent loses 1 life and you gain 1 life.\n(You may cast either half. That door unlocks on the " +
                    "battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Awakening Hall", "{6}{B}{B}", "Enchantment — Room",
                    "When you unlock this door, return all creature cards from your graveyard to the battlefield.\n(You may cast either half. That door unlocks " +
                    "on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("split",
                Card("Gallifrey Falls", "{4}{R}{R}", "Instant",
                    "Gallifrey Falls deals 4 damage to each creature. If a creature dealt damage this way would die this turn, exile it instead.\nFuse (You may " +
                    "cast one or both halves of this card from your hand.)"),
                Card("No More", "{2}{W}", "Instant",
                    "Any number of target creatures you control phase out.\nFuse (You may cast one or both halves of this card from your hand.)")),
            TestCards.TwoFaced("adventure",
                Card("Gandalf, Goblins' Bane", "{2}{R}", "Legendary Creature — Avatar Wizard",
                    "Whenever you cast a noncreature spell, Gandalf gets +1/+1 until end of turn and deals 1 damage to each opponent.", "2", "3"),
                Card("Flameshape", "{1}{R}", "Sorcery — Adventure",
                    "Look at the top two cards of your library and exile them face down. For as long as they remain exiled, you may play them if you control a Wizard.")),
            TestCards.TwoFaced("transform",
                Card("Garland, Knight of Cornelia", "{B}{R}", "Legendary Creature — Human Knight",
                    "Whenever you cast a noncreature spell, surveil 1. (Look at the top card of your library. You may put it into your graveyard.)\n{3}{B}{B}{R}{R}: " +
                    "Return this card from your graveyard to the battlefield transformed. Activate only as a sorcery.", "3", "2"),
                Card("Chaos, the Endless", "", "Legendary Creature — Demon",
                    "Flying\nWhen Chaos dies, put it on the bottom of its owner's library.", "5", "5")),
            TestCards.TwoFaced("adventure",
                Card("Ghost Lantern", "{B}", "Artifact — Equipment",
                    "Whenever a creature you control dies, put a +1/+1 counter on equipped creature.\nEquip {1}"),
                Card("Bind Spirit", "{1}{B}", "Instant — Adventure",
                    "Return target creature card from your graveyard to your hand. (Then exile this card. You may cast the artifact later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Giant Killer", "{W}", "Creature — Human Peasant",
                    "{1}{W}, {T}: Tap target creature.", "1", "2"),
                Card("Chop Down", "{2}{W}", "Instant — Adventure",
                    "Destroy target creature with power 4 or greater. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Glamdring, Foe-hammer", "{2}", "Legendary Artifact — Equipment",
                    "Instant and sorcery spells you cast cost {X} less to cast, where X is equipped creature's power.\nEquip {2}"),
                Card("Gleam of Death", "{3}{U}", "Sorcery — Adventure",
                    "Mill six cards, then put all instant and sorcery cards from among them into your hand. (Then exile this card. You may cast the artifact later " +
                    "from exile.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Glasspool Mimic", "{2}{U}", "Creature — Shapeshifter Rogue",
                    "You may have this creature enter as a copy of a creature you control, except it's a Shapeshifter Rogue in addition to its other types.", "0", "0"),
                Card("Glasspool Shore", "", "Land",
                    "This land enters tapped.\n{T}: Add {U}.")),
            TestCards.TwoFaced("split",
                Card("Glassworks", "{2}{R}", "Enchantment — Room",
                    "When you unlock this door, this Room deals 4 damage to target creature an opponent controls.\n(You may cast either half. That door unlocks " +
                    "on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Shattered Yard", "{4}{R}", "Enchantment — Room",
                    "At the beginning of your end step, this Room deals 1 damage to each opponent.\n(You may cast either half. That door unlocks on the " +
                    "battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("adventure",
                Card("Glóin the Mighty", "{3}{R}", "Legendary Creature — Dwarf Warrior",
                    "At the beginning of your first main phase, add {R}{R}.", "4", "3"),
                Card("Easy Pickings", "{2}{R}", "Sorcery — Adventure",
                    "Easy Pickings deals 1 damage to each creature your opponents control. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("prepare",
                Card("Goblin Glasswright", "{1}{R}", "Creature — Goblin Sorcerer",
                    "This creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "2", "2"),
                Card("Craft with Pride", "{R}", "Sorcery",
                    "Create a Treasure token. (It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")")),
            TestCards.TwoFaced("transform",
                Card("Golden Guardian", "{4}", "Artifact Creature — Golem",
                    "Defender\n{2}: This creature fights another target creature you control. When this creature dies this turn, return it to the " +
                    "battlefield transformed under your control.", "4", "4"),
                Card("Gold-Forge Garrison", "", "Land",
                    "(Transforms from Golden Guardian.)\n{T}: Add two mana of any one color.\n{4}, {T}: Create a 4/4 colorless Golem artifact creature " +
                    "token.")),
            TestCards.TwoFaced("prepare",
                Card("Grave Researcher", "{2}{B}", "Creature — Troll Warlock",
                    "At the beginning of your upkeep, surveil 1. Then if there are three or more creature cards in your graveyard, this creature becomes " +
                    "prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "3", "3"),
                Card("Reanimate", "{B}", "Sorcery",
                    "Put target creature card from a graveyard onto the battlefield under your control. You lose life equal to that card's mana value.")),
            TestCards.TwoFaced("split",
                Card("Greenhouse", "{2}{G}", "Enchantment — Room",
                    "Lands you control have \"{T}: Add one mana of any color.\"\n(You may cast either half. That door unlocks on the battlefield. As a " +
                    "sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Rickety Gazebo", "{3}{G}", "Enchantment — Room",
                    "When you unlock this door, mill four cards, then return up to two permanent cards from among them to your hand.\n(You may cast either " +
                    "half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Grist, Voracious Larva", "{G}", "Legendary Creature — Insect",
                    "Deathtouch\nWhenever Grist or another creature you control enters, if it entered from your graveyard or you cast it from your graveyard, you may " +
                    "pay {G}. If you do, exile Grist, then return it to the battlefield transformed under its owner's control.", "1", "2"),
                Card("Grist, the Plague Swarm", "", "Legendary Planeswalker — Grist",
                    "+1: Create a 1/1 black and green Insect creature token, then mill two cards. Put a deathtouch counter on the token if a black card was milled " +
                    "this way.\n−2: Destroy target artifact or enchantment.\n−6: For each creature card in your graveyard, create a token that's a copy of it, except " +
                    "it's a 1/1 black and green Insect.", loyalty: 3)),
            TestCards.TwoFaced("transform",
                Card("Growing Rites of Itlimoc", "{2}{G}", "Legendary Enchantment",
                    "When Growing Rites of Itlimoc enters, look at the top four cards of your library. You may reveal a creature card from among them and put it " +
                    "into your hand. Put the rest on the bottom of your library in any order.\nAt the beginning of your end step, if you control four or more " +
                    "creatures, transform Growing Rites of Itlimoc."),
                Card("Itlimoc, Cradle of the Sun", "", "Legendary Land",
                    "(Transforms from Growing Rites of Itlimoc.)\n{T}: Add {G}.\n{T}: Add {G} for each creature you control.")),
            TestCards.TwoFaced("transform",
                Card("Grub, Storied Matriarch", "{2}{B}", "Legendary Creature — Goblin Warlock",
                    "Menace\nWhenever this creature enters or transforms into Grub, Storied Matriarch, return up to one target Goblin card from your " +
                    "graveyard to your hand.\nAt the beginning of your first main phase, you may pay {R}. If you do, transform Grub.", "2", "1"),
                Card("Grub, Notorious Auntie", "", "Legendary Creature — Goblin Warrior",
                    "Menace\nWhenever Grub attacks, you may blight 1. If you do, create a tapped and attacking token that's a copy of the blighted " +
                    "creature, except it has \"At the beginning of the end step, sacrifice this token.\"\nAt the beginning of your first main phase, you " +
                    "may pay {B}. If you do, transform Grub.", "2", "1")),
            TestCards.TwoFaced("modal_dfc",
                Card("Gwen Stacy", "{1}{R}", "Legendary Creature — Human Performer Hero",
                    "When Gwen Stacy enters, exile the top card of your library. You may play that card for as long as you control this creature.\n{2}{U}{R}{W}: " +
                    "Transform Gwen Stacy. Activate only as a sorcery.", "2", "1"),
                Card("Ghost-Spider", "{2}{U}{R}{W}", "Legendary Creature — Spider Human Hero",
                    "Flying, vigilance, haste\nWhenever you play a land from exile or cast a spell from exile, put a +1/+1 counter on Ghost-Spider.\nRemove two " +
                    "counters from Ghost-Spider: Exile the top card of your library. You may play that card this turn.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Hadana's Climb", "{1}{G}{U}", "Legendary Enchantment",
                    "At the beginning of combat on your turn, put a +1/+1 counter on target creature you control. Then if that creature has three or more +1/+1 " +
                    "counters on it, transform Hadana's Climb."),
                Card("Winged Temple of Orazca", "", "Legendary Land",
                    "(Transforms from Hadana's Climb.)\n{T}: Add one mana of any color.\n{1}{G}{U}, {T}: Target creature you control gains flying and gets +X/+X " +
                    "until end of turn, where X is its power.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Hagra Mauling", "{2}{B}{B}", "Instant",
                    "This spell costs {1} less to cast if an opponent controls no basic lands.\nDestroy target creature."),
                Card("Hagra Broodpit", "", "Land",
                    "This land enters tapped.\n{T}: Add {B}.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Halvar, God of Battle", "{2}{W}{W}", "Legendary Creature — God",
                    "Creatures you control that are enchanted or equipped have double strike.\nAt the beginning of each combat, you may attach target Aura or " +
                    "Equipment attached to a creature you control to target creature you control.", "4", "4"),
                Card("Sword of the Realms", "{1}{W}", "Legendary Artifact — Equipment",
                    "Equipped creature gets +2/+0 and has vigilance.\nWhenever equipped creature dies, return it to its owner's hand.\nEquip {1}{W}")),
            TestCards.TwoFaced("transform",
                Card("Hanweir Militia Captain", "{1}{W}", "Creature — Human Soldier",
                    "At the beginning of your upkeep, if you control four or more creatures, transform this creature.", "2", "2"),
                Card("Westvale Cult Leader", "", "Creature — Human Cleric",
                    "Westvale Cult Leader's power and toughness are each equal to the number of creatures you control.\nAt the beginning of your end step, create a " +
                    "1/1 white and black Human Cleric creature token.", "*", "*")),
            TestCards.TwoFaced("prepare",
                Card("Harmonized Trio", "{U}", "Creature — Merfolk Bard Wizard",
                    "{T}, Tap two untapped creatures you control: This creature becomes prepared. (While it's prepared, you may cast a copy of its spell. Doing " +
                    "so unprepares it.)", "1", "1"),
                Card("Brainstorm", "{U}", "Instant",
                    "Draw three cards, then put two cards from your hand on top of your library in any order.")),
            TestCards.TwoFaced("transform",
                Card("Havengul Laboratory", "", "Legendary Land",
                    "{T}: Add {C}.\n{4}, {T}: Investigate. (Create a colorless Clue artifact token with \"{2}, Sacrifice this artifact: Draw a " +
                    "card.\")\nAt the beginning of your end step, if you sacrificed three or more Clues this turn, transform Havengul Laboratory."),
                Card("Havengul Mystery", "", "Legendary Land",
                    "When this land transforms into Havengul Mystery, return target creature card from your graveyard to the battlefield.\nWhen the " +
                    "creature put onto the battlefield with Havengul Mystery leaves the battlefield, transform Havengul Mystery.\n{T}, Pay 1 life: Add {B}.")),
            TestCards.TwoFaced("prepare",
                Card("Heartwood Crafter", "{G}", "Creature — Elf Artificer",
                    "This creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)\n{T}: Add {C}. This " +
                    "mana can't be spent to cast spells from your hand.", "1", "1"),
                Card("Soul Tether", "{2}{R/G}", "Sorcery",
                    "Create a Heartwood token. (It's a red and green artifact with \"{T}: Add {R} or {G}.\")")),
            TestCards.TwoFaced("transform",
                Card("Heliod, the Radiant Dawn", "{2}{W}{W}", "Legendary Enchantment Creature — God",
                    "When Heliod enters, return target enchantment card that isn't a God from your graveyard to your hand.\n{3}{U/P}: Transform Heliod. Activate " +
                    "only as a sorcery. ({U/P} can be paid with either {U} or 2 life.)", "4", "4"),
                Card("Heliod, the Warped Eclipse", "", "Legendary Enchantment Creature — Phyrexian God",
                    "You may cast spells as though they had flash.\nSpells you cast cost {1} less to cast for each card your opponents have drawn this turn.", "4", "6")),
            TestCards.TwoFaced("transform",
                Card("Henrika Domnathi", "{2}{B}{B}", "Legendary Creature — Vampire",
                    "Flying\nAt the beginning of combat on your turn, choose one that hasn't been chosen —\n• Each player sacrifices a creature of their " +
                    "choice.\n• You draw a card and you lose 1 life.\n• Transform Henrika.", "1", "3"),
                Card("Henrika, Infernal Seer", "", "Legendary Creature — Vampire",
                    "Flying, deathtouch, lifelink\n{1}{B}{B}: Each creature you control with flying, deathtouch, and/or lifelink gets +1/+0 until end of turn.", "3", "4")),
            TestCards.TwoFaced("split",
                Card("Hide", "{R}{W}", "Instant",
                    "Put target artifact or enchantment on the bottom of its owner's library."),
                Card("Seek", "{W}{B}", "Instant",
                    "Search target opponent's library for a card and exile it. You gain life equal to its mana value. Then that player shuffles.")),
            TestCards.TwoFaced("adventure",
                Card("Hildibrand Manderville", "{1}{W}", "Legendary Creature — Human Detective",
                    "Creature tokens you control get +1/+1.\nWhen Hildibrand Manderville dies, you may cast it from your graveyard as an Adventure until " +
                    "the end of your next turn.", "2", "2"),
                Card("Gentleman's Rise", "{2}{B}", "Instant — Adventure",
                    "Create a 2/2 black Zombie creature token. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Horn of Valhalla", "{1}{W}", "Artifact — Equipment",
                    "Equipped creature gets +1/+1 for each creature you control.\nEquip {3}"),
                Card("Ysgard's Call", "{X}{W}{W}", "Sorcery — Adventure",
                    "Create X 1/1 white Soldier creature tokens. (Then exile this card. You may cast the artifact later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Horned Loch-Whale", "{4}{U}{U}", "Creature — Whale",
                    "Flash\nWard {2}\nThis creature enters tapped unless it's your turn.", "6", "6"),
                Card("Lagoon Breach", "{1}{U}", "Instant — Adventure",
                    "The owner of target attacking creature you don't control puts it on their choice of the top or bottom of their library.")),
            TestCards.TwoFaced("transform",
                Card("Hound Tamer", "{2}{G}", "Creature — Human Werewolf",
                    "Trample\n{3}{G}: Put a +1/+1 counter on target creature.\nDaybound (If a player casts no spells during their own turn, it becomes night " +
                    "next turn.)", "3", "3"),
                Card("Untamed Pup", "", "Creature — Werewolf",
                    "Trample\nOther Wolves and Werewolves you control have trample.\n{3}{G}: Put a +1/+1 counter on target creature.\nNightbound (If a player " +
                    "casts at least two spells during their own turn, it becomes day next turn.)", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Howlpack Piper", "{3}{G}", "Creature — Human Werewolf",
                    "This spell can't be countered.\n{1}{G}, {T}: You may put a creature card from your hand onto the battlefield. If it's a Wolf or Werewolf, " +
                    "untap this creature. Activate only as a sorcery.\nDaybound (If a player casts no spells during their own turn, it becomes night next turn.)", "2", "2"),
                Card("Wildsong Howler", "", "Creature — Werewolf",
                    "Whenever this creature enters or transforms into Wildsong Howler, look at the top six cards of your library. You may reveal a creature card " +
                    "from among them and put it into your hand. Put the rest on the bottom of your library in a random order.\nNightbound (If a player casts at " +
                    "least two spells during their own turn, it becomes day next turn.)", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Huatli, Poet of Unity", "{2}{G}", "Legendary Creature — Human Warrior Bard",
                    "When Huatli enters, search your library for a basic land card, reveal it, put it into your hand, then shuffle.\n{3}{R/W}{R/W}: Exile Huatli, " +
                    "then return her to the battlefield transformed under her owner's control. Activate only as a sorcery.", "2", "3"),
                Card("Roar of the Fifth People", "", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after IV.)\nI — Create two 3/3 green Dinosaur creature " +
                    "tokens.\nII — This Saga gains \"Creatures you control have '{T}: Add {R}, {G}, or {W}.'\"\nIII — Search your library for a Dinosaur card, " +
                    "reveal it, put it into your hand, then shuffle.\nIV — Dinosaurs you control gain double strike and trample until end of turn.")),
            TestCards.TwoFaced("transform",
                Card("Huntmaster of the Fells", "{2}{R}{G}", "Creature — Human Werewolf",
                    "Whenever this creature enters or transforms into Huntmaster of the Fells, create a 2/2 green Wolf creature token and you gain 2 " +
                    "life.\nAt the beginning of each upkeep, if no spells were cast last turn, transform this creature.", "2", "2"),
                Card("Ravager of the Fells", "", "Creature — Werewolf",
                    "Trample\nWhenever this creature transforms into Ravager of the Fells, it deals 2 damage to target opponent or planeswalker and 2 " +
                    "damage to up to one target creature that player or that planeswalker's controller controls.\nAt the beginning of each upkeep, if a " +
                    "player cast two or more spells last turn, transform this creature.", "4", "4")),
            TestCards.TwoFaced("modal_dfc",
                Card("Hydroelectric Specimen", "{2}{U}", "Creature — Weird",
                    "Flash\nWhen this creature enters, you may change the target of target instant or sorcery spell with a single target to this creature.", "1", "4"),
                Card("Hydroelectric Laboratory", "", "Land",
                    "As this land enters, you may pay 3 life. If you don't, it enters tapped.\n{T}: Add {U}.")),
            TestCards.TwoFaced("adventure",
                Card("Hypnotic Sprite", "{U}{U}", "Creature — Faerie",
                    "Flying", "2", "1"),
                Card("Mesmeric Glare", "{2}{U}", "Instant — Adventure",
                    "Counter target spell with mana value 3 or less. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Ill-Tempered Loner", "{2}{R}{R}", "Creature — Human Werewolf",
                    "Whenever this creature is dealt damage, it deals that much damage to any target.\n{1}{R}: This creature gets +2/+0 until end of " +
                    "turn.\nDaybound (If a player casts no spells during their own turn, it becomes night next turn.)", "3", "3"),
                Card("Howlpack Avenger", "", "Creature — Werewolf",
                    "Whenever a permanent you control is dealt damage, this creature deals that much damage to any target.\n{1}{R}: This creature gets +2/+0 " +
                    "until end of turn.\nNightbound (If a player casts at least two spells during their own turn, it becomes day next turn.)", "4", "4")),
            TestCards.TwoFaced("adventure",
                Card("Illithid Harvester", "{4}{U}", "Creature — Horror",
                    "Ceremorphosis — When this creature enters, turn any number of target tapped nontoken creatures face down. They're 2/2 Horror " +
                    "creatures.", "4", "4"),
                Card("Plant Tadpoles", "{X}{U}{U}", "Sorcery — Adventure",
                    "Tap X target creatures. They don't untap during their controllers' next untap steps. (Then exile this card. You may cast the creature " +
                    "later from exile.)")),
            TestCards.TwoFaced("prepare",
                Card("Inspired Skypainter", "{U}{R}", "Creature — Lizard Wizard",
                    "Flying\nWhen this creature enters and whenever one or more creature tokens you control deal combat damage to a player, this creature " +
                    "becomes prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "2", "2"),
                Card("Maestro's Gift", "{3}{U}{R}", "Sorcery",
                    "Create a token that's a copy of target creature you control. That token gains haste until end of turn.")),
            TestCards.TwoFaced("split",
                Card("Insult", "{2}{R}", "Sorcery",
                    "Damage can't be prevented this turn. If a source you control would deal damage this turn, it deals double that damage instead."),
                Card("Injury", "{2}{R}", "Sorcery",
                    "Aftermath (Cast this spell only from your graveyard. Then exile it.)\nInjury deals 2 damage to target creature and 2 damage to target player or " +
                    "planeswalker.")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Amonkhet", "{1}{U}{B}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it " +
                    "transformed.)\nWhen this Siege enters, each player mills three cards, then each opponent discards a card and you draw a card. (To mill three " +
                    "cards, a player puts the top three cards of their library into their graveyard.)", defense: "4"),
                Card("Lazotep Convert", "", "Creature — Zombie",
                    "You may have this creature enter as a copy of any creature card in a graveyard, except it's a 4/4 black Zombie in addition to its other " +
                    "colors and types.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Fiora", "{4}{B}{B}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it transformed.)\n" +
                    "When this Siege enters, choose one or both —\n• Destroy all legendary creatures.\n• Destroy all nonlegendary creatures.", defense: "4"),
                Card("Marchesa, Resolute Monarch", "", "Legendary Creature — Human Noble",
                    "Menace, deathtouch\nWhenever Marchesa attacks, remove all counters from up to one target permanent.\nAt the beginning of your upkeep, if you " +
                    "haven't been dealt combat damage since your last turn, you draw a card and you lose 1 life.", "3", "6")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Gobakhan", "{1}{W}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it " +
                    "transformed.)\nWhen this Siege enters, look at target opponent's hand. You may exile a nonland card from it. For as long as that card " +
                    "remains exiled, its owner may play it. A spell cast this way costs {2} more to cast.", defense: "3"),
                Card("Lightshield Array", "", "Enchantment",
                    "At the beginning of your end step, put a +1/+1 counter on each creature that attacked this turn.\nSacrifice this enchantment: " +
                    "Creatures you control gain hexproof and indestructible until end of turn.")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Ikoria", "{X}{G}{G}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it " +
                    "transformed.)\nWhen this Siege enters, search your library and/or graveyard for a non-Human creature card with mana value X or less and put " +
                    "it onto the battlefield. If you search your library this way, shuffle.", defense: "6"),
                Card("Zilortha, Apex of Ikoria", "", "Legendary Creature — Dinosaur",
                    "Reach\nFor each non-Human creature you control, you may have that creature assign its combat damage as though it weren't blocked.", "8", "8")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Kaldheim", "{3}{R}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it " +
                    "transformed.)\nWhen this Siege enters, exile all cards from your hand, then draw that many cards. Until the end of your next turn, you may " +
                    "play cards exiled this way.", defense: "4"),
                Card("Pyre of the World Tree", "", "Enchantment",
                    "Discard a land card: This enchantment deals 2 damage to any target.\nWhenever you discard a land card, exile the top card of your library. " +
                    "You may play that card this turn.")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Segovia", "{2}{U}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it transformed.)\n" +
                    "When this Siege enters, create two 1/1 blue Kraken creature tokens with trample.", defense: "4"),
                Card("Caetus, Sea Tyrant of Segovia", "", "Legendary Creature — Serpent",
                    "Noncreature spells you cast have convoke. (Your creatures can help cast those spells. Each creature you tap while casting a noncreature spell " +
                    "pays for {1} or one mana of that creature's color.)\nAt the beginning of your end step, untap up to four target creatures.", "3", "3")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Shandalar", "{3}{G}{G}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it transformed.)\n" +
                    "When this Siege enters, return up to three target permanent cards from your graveyard to your hand.", defense: "4"),
                Card("Leyline Surge", "", "Enchantment",
                    "At the beginning of your upkeep, you may put a permanent card from your hand onto the battlefield.")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Tarkir", "{1}{R}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it " +
                    "transformed.)\nWhen this Siege enters, reveal any number of Dragon cards from your hand. When you do, this Siege deals X plus 2 " +
                    "damage to any other target, where X is the number of cards revealed this way. (X can be 0.)", defense: "5"),
                Card("Defiant Thundermaw", "", "Creature — Dragon",
                    "Flying, trample\nWhenever a Dragon you control attacks, it deals 2 damage to any target.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Theros", "{2}{W}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it transformed.)\n" +
                    "When this Siege enters, search your library for an Aura, God, or Demigod card, reveal it, put it into your hand, then shuffle.", defense: "4"),
                Card("Ephara, Ever-Sheltering", "", "Legendary Enchantment Creature — God",
                    "Ephara has lifelink and indestructible as long as you control at least three other enchantments.\nWhenever another enchantment you control " +
                    "enters, draw a card.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Tolvada", "{3}{W}{B}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it transformed.)\n" +
                    "When this Siege enters, return target nonbattle permanent card from your graveyard to the battlefield.", defense: "5"),
                Card("The Broken Sky", "", "Enchantment",
                    "Creature tokens you control get +1/+0 and have lifelink.\nAt the beginning of your end step, create a 1/1 white and black Spirit creature " +
                    "token with flying.")),
            TestCards.TwoFaced("transform",
                Card("Invasion of Zendikar", "{3}{G}", "Battle — Siege",
                    "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it " +
                    "transformed.)\nWhen this Siege enters, search your library for up to two basic land cards, put them onto the battlefield tapped, then shuffle.", defense: "3"),
                Card("Awakened Skyclave", "", "Creature — Elemental",
                    "Vigilance, haste\nAs long as this creature is on the battlefield, it's a land in addition to its other types.\n{T}: Add one mana of any color.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Inventive Iteration", "{3}{U}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Return up to one target creature or planeswalker to its " +
                    "owner's hand.\nII — Return an artifact card from your graveyard to your hand. If you can't, draw a card.\nIII — Exile this Saga, then " +
                    "return it to the battlefield transformed under your control."),
                Card("Living Breakthrough", "", "Enchantment Creature — Moonfolk",
                    "Flying\nWhenever you cast a spell, your opponents can't cast spells with the same mana value as that spell until your next turn.", "3", "3")),
            TestCards.TwoFaced("adventure",
                Card("Ishgard, the Holy See", "", "Land — Town",
                    "This land enters tapped.\n{T}: Add {W}."),
                Card("Faith & Grief", "{3}{W}{W}", "Sorcery — Adventure",
                    "Return up to two target artifact and/or enchantment cards from your graveyard to your hand. (Then exile this card. You may play the land later " +
                    "from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Jace, Vryn's Prodigy", "{1}{U}", "Legendary Creature — Human Wizard",
                    "{T}: Draw a card, then discard a card. If there are five or more cards in your graveyard, exile Jace, then return him to the battlefield " +
                    "transformed under his owner's control.", "0", "2"),
                Card("Jace, Telepath Unbound", "", "Legendary Planeswalker — Jace",
                    "+1: Up to one target creature gets -2/-0 until your next turn.\n−3: You may cast target instant or sorcery card from your graveyard this " +
                    "turn. If that spell would be put into your graveyard, exile it instead.\n−9: You get an emblem with \"Whenever you cast a spell, target " +
                    "opponent mills five cards.\"", loyalty: 5)),
            TestCards.TwoFaced("transform",
                Card("Jade Seedstones", "{3}{G}", "Artifact",
                    "When this artifact enters, distribute three +1/+1 counters among one, two, or three target creatures you control.\nCraft with creature " +
                    "{5}{G}{G} ({5}{G}{G}, Exile this artifact, Exile a creature you control or a creature card from your graveyard: Return this card transformed " +
                    "under its owner's control. Craft only as a sorcery.)"),
                Card("Jadeheart Attendant", "", "Artifact Creature — Golem",
                    "When this creature enters, you gain life equal to the mana value of the exiled card used to craft it.", "7", "7")),
            TestCards.TwoFaced("adventure",
                Card("James, Wandering Dad", "{2}{U}", "Legendary Creature — Human Scientist",
                    "{T}: Add {C}{C}. Spend this mana only to activate abilities.", "2", "4"),
                Card("Follow Him", "{X}{U}{U}", "Instant — Adventure",
                    "Investigate X times. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Jecht, Reluctant Guardian", "{3}{B}", "Legendary Creature — Human Warrior",
                    "Menace\nWhenever Jecht deals combat damage to a player, you may exile it, then return it to the battlefield transformed under its owner's " +
                    "control.", "4", "3"),
                Card("Braska's Final Aeon", "", "Legendary Enchantment Creature — Saga Nightmare",
                    "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI, II — Jecht Beam — Each opponent discards a card " +
                    "and you draw a card.\nIII — Ultimate Jecht Shot — Each opponent sacrifices two creatures of their choice.\nMenace", "7", "7")),
            TestCards.TwoFaced("modal_dfc",
                Card("Jennifer Walters", "{1}{W}", "Legendary Creature — Human Advisor Hero",
                    "Your opponents can't cast spells during your turn.\n{3}{G}{W}{W}: Transform Jennifer Walters. Activate only as a sorcery.", "2", "3"),
                Card("The Sensational She-Hulk", "{3}{G}{W}{W}", "Legendary Creature — Gamma Hero",
                    "Reach, trample\nYour opponents can't cast spells during your turn.\nWhenever a creature you control is dealt damage, you may have The " +
                    "Sensational She-Hulk deal that much damage to any target. Do this only once each turn.", "6", "6")),
            TestCards.TwoFaced("adventure",
                Card("Jidoor, Aristocratic Capital", "", "Land — Town",
                    "This land enters tapped.\n{T}: Add {U}."),
                Card("Overture", "{4}{U}{U}", "Sorcery — Adventure",
                    "Target opponent mills half their library, rounded down. (Then exile this card. You may play the land later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Jin-Gitaxias", "{3}{U}{U}", "Legendary Creature — Phyrexian Praetor",
                    "Ward {2}\nWhenever you cast a noncreature spell with mana value 3 or greater, draw a card.\n{3}{U}: Exile Jin-Gitaxias, then return it to the " +
                    "battlefield transformed under its owner's control. Activate only as a sorcery and only if you have seven or more cards in hand.", "5", "5"),
                Card("The Great Synthesis", "", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Draw cards equal to the number of cards in your hand. You have no " +
                    "maximum hand size for as long as you control this Saga.\nII — Return all non-Phyrexian creatures to their owners' hands.\nIII — You may cast " +
                    "any number of spells from your hand without paying their mana costs. Exile this Saga, then return it to the battlefield (front face up).")),
            TestCards.TwoFaced("prepare",
                Card("Joined Researchers", "{1}{W}", "Creature — Human Cleric Wizard",
                    "First strike\nAt the beginning of each end step, if an opponent has more cards in hand than you, this creature becomes prepared. (While " +
                    "it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "2", "2"),
                Card("Secret Rendezvous", "{1}{W}{W}", "Sorcery",
                    "You and target opponent each draw three cards.")),
            TestCards.TwoFaced("transform",
                Card("Joshua, Phoenix's Dominant", "{1}{R}{W}", "Legendary Creature — Human Noble Wizard",
                    "When Joshua enters, discard up to two cards, then draw that many cards.\n{3}{R}{W}, {T}: Exile Joshua, then return it to the battlefield " +
                    "transformed under its owner's control. Activate only as a sorcery.", "3", "4"),
                Card("Phoenix, Warden of Fire", "", "Legendary Enchantment Creature — Saga Phoenix",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI, II — Rising Flames — Phoenix deals 2 damage to each opponent.\nIII — " +
                    "Flames of Rebirth — Return any number of target creature cards with total mana value 6 or less from your graveyard to the battlefield. Exile " +
                    "Phoenix, then return it to the battlefield (front face up).\nFlying, lifelink", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Journey to Eternity", "{1}{B}{G}", "Legendary Enchantment — Aura",
                    "Enchant creature you control\nWhen enchanted creature dies, return it to the battlefield under your control, then return this card to the " +
                    "battlefield transformed under your control."),
                Card("Atzal, Cave of Eternity", "", "Legendary Land",
                    "(Transforms from Journey to Eternity.)\n{T}: Add one mana of any color.\n{3}{B}{G}, {T}: Return target creature card from your graveyard to " +
                    "the battlefield.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Jwari Disruption", "{1}{U}", "Instant",
                    "Counter target spell unless its controller pays {1}."),
                Card("Jwari Ruins", "", "Land",
                    "This land enters tapped.\n{T}: Add {U}.")),
            TestCards.TwoFaced("transform",
                Card("Katilda, Dawnhart Martyr", "{1}{W}{W}", "Legendary Creature — Spirit Warlock",
                    "Flying, lifelink, protection from Vampires\nKatilda's power and toughness are each equal to the number of permanents you control that are " +
                    "Spirits and/or enchantments.\nDisturb {3}{W}{W} (You may cast this card from your graveyard transformed for its disturb cost.)", "*", "*"),
                Card("Katilda's Rising Dawn", "", "Legendary Enchantment — Aura",
                    "Enchant creature\nEnchanted creature has flying, lifelink, and protection from Vampires, and it gets +X/+X, where X is the number of " +
                    "permanents you control that are Spirits and/or enchantments.\nIf Katilda's Rising Dawn would be put into a graveyard from anywhere, exile " +
                    "it instead.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Kazandu Mammoth", "{1}{G}{G}", "Creature — Elephant",
                    "Landfall — Whenever a land you control enters, this creature gets +2/+2 until end of turn.", "3", "3"),
                Card("Kazandu Valley", "", "Land",
                    "This land enters tapped.\n{T}: Add {G}.")),
            TestCards.TwoFaced("transform",
                Card("Kefka, Court Mage", "{2}{U}{B}{R}", "Legendary Creature — Human Wizard",
                    "Whenever Kefka enters or attacks, each player discards a card. Then you draw a card for each card type among cards discarded this way.\n{8}: " +
                    "Each opponent sacrifices a permanent of their choice. Transform Kefka. Activate only as a sorcery.", "4", "5"),
                Card("Kefka, Ruler of Ruin", "", "Legendary Creature — Avatar Wizard",
                    "Flying\nWhenever an opponent loses life during your turn, you draw that many cards.", "5", "7")),
            TestCards.TwoFaced("adventure",
                Card("Kellan, Inquisitive Prodigy", "{2}{G}{U}", "Legendary Creature — Human Faerie Detective",
                    "Flying, vigilance\nWhenever Kellan attacks, destroy up to one target artifact. If you controlled that permanent, draw a card.", "3", "4"),
                Card("Tail the Suspect", "{G}{U}", "Sorcery — Adventure",
                    "Investigate. You may play an additional land this turn. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Kellan, the Fae-Blooded", "{2}{R}", "Legendary Creature — Human Faerie",
                    "Double strike\nOther creatures you control get +1/+0 for each Aura and Equipment attached to Kellan.", "2", "2"),
                Card("Birthright Boon", "{1}{W}", "Sorcery — Adventure",
                    "Search your library for an Aura or Equipment card, reveal it, put it into your hand, then shuffle.")),
            TestCards.TwoFaced("transform",
                Card("Kessig Naturalist", "{R}{G}", "Creature — Human Werewolf",
                    "Whenever this creature attacks, add {R} or {G}. Until end of turn, you don't lose this mana as steps and phases end.\nDaybound (If a " +
                    "player casts no spells during their own turn, it becomes night next turn.)", "2", "2"),
                Card("Lord of the Ulvenwald", "", "Creature — Werewolf",
                    "Other Wolves and Werewolves you control get +1/+1.\nWhenever this creature attacks, add {R} or {G}. Until end of turn, you don't lose " +
                    "this mana as steps and phases end.\nNightbound (If a player casts at least two spells during their own turn, it becomes day next " +
                    "turn.)", "3", "3")),
            TestCards.TwoFaced("modal_dfc",
                Card("Kolvori, God of Kinship", "{2}{G}{G}", "Legendary Creature — God",
                    "As long as you control three or more legendary creatures, Kolvori gets +4/+2 and has vigilance.\n{1}{G}, {T}: Look at the top six cards of " +
                    "your library. You may reveal a legendary creature card from among them and put it into your hand. Put the rest on the bottom of your library " +
                    "in a random order.", "2", "4"),
                Card("The Ringhart Crest", "{1}{G}", "Legendary Artifact",
                    "As The Ringhart Crest enters, choose a creature type.\n{T}: Add {G}. Spend this mana only to cast a creature spell of the chosen type or a " +
                    "legendary creature spell.")),
            TestCards.TwoFaced("transform",
                Card("Kruin Outlaw", "{1}{R}{R}", "Creature — Human Rogue Werewolf",
                    "First strike\nAt the beginning of each upkeep, if no spells were cast last turn, transform this creature.", "2", "2"),
                Card("Terror of Kruin Pass", "", "Creature — Werewolf",
                    "Double strike\nWerewolves you control have menace. (A creature with menace can't be blocked except by two or more creatures.)\nAt the " +
                    "beginning of each upkeep, if a player cast two or more spells last turn, transform this creature.", "3", "3")),
            TestCards.TwoFaced("transform",
                Card("Kuja, Genome Sorcerer", "{2}{B}{R}", "Legendary Creature — Human Mutant Wizard",
                    "At the beginning of your end step, create a tapped 0/1 black Wizard creature token with \"Whenever you cast a noncreature spell, this token " +
                    "deals 1 damage to each opponent.\" Then if you control four or more Wizards, transform Kuja.", "3", "4"),
                Card("Trance Kuja, Fate Defied", "", "Legendary Creature — Avatar Wizard",
                    "Flare Star — If a Wizard you control would deal damage to a permanent or player, it deals double that damage instead.", "4", "6")),
            TestCards.TwoFaced("transform",
                Card("Legion's Landing", "{W}", "Legendary Enchantment",
                    "When Legion's Landing enters, create a 1/1 white Vampire creature token with lifelink.\nWhen you attack with three or more creatures, " +
                    "transform Legion's Landing."),
                Card("Adanto, the First Fort", "", "Legendary Land",
                    "(Transforms from Legion's Landing.)\n{T}: Add {W}.\n{2}{W}, {T}: Create a 1/1 white Vampire creature token with lifelink.")),
            TestCards.TwoFaced("split",
                Card("Life", "{G}", "Sorcery",
                    "All lands you control become 1/1 creatures until end of turn. They're still lands."),
                Card("Death", "{1}{B}", "Sorcery",
                    "Return target creature card from your graveyard to the battlefield. You lose life equal to its mana value.")),
            TestCards.TwoFaced("transform",
                Card("Liliana, Heretical Healer", "{1}{B}{B}", "Legendary Creature — Human Cleric",
                    "Lifelink\nWhenever another nontoken creature you control dies, exile Liliana, Heretical Healer, then return her to the battlefield transformed " +
                    "under her owner's control. If you do, create a 2/2 black Zombie creature token.", "2", "3"),
                Card("Liliana, Defiant Necromancer", "", "Legendary Planeswalker — Liliana",
                    "+2: Each player discards a card.\n−X: Return target nonlegendary creature card with mana value X from your graveyard to the battlefield.\n−8: You " +
                    "get an emblem with \"Whenever a creature dies, return it to the battlefield under your control at the beginning of the next end step.\"", loyalty: 3)),
            TestCards.TwoFaced("adventure",
                Card("Lindblum, Industrial Regency", "", "Land — Town",
                    "This land enters tapped.\n{T}: Add {R}."),
                Card("Mage Siege", "{2}{R}", "Instant — Adventure",
                    "Create a 0/1 black Wizard creature token with \"Whenever you cast a noncreature spell, this token deals 1 damage to each opponent.\"")),
            TestCards.TwoFaced("prepare",
                Card("Lluwen, Exchange Student", "{2}{B}{G}", "Legendary Creature — Elf Druid",
                    "Lluwen enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)\nExile a creature card from your " +
                    "graveyard: Lluwen becomes prepared. Activate only as a sorcery.", "3", "4"),
                Card("Pest Friend", "{B/G}", "Sorcery",
                    "Create a 1/1 black and green Pest creature token with \"Whenever this token attacks, you gain 1 life.\"")),
            TestCards.TwoFaced("transform",
                Card("Lunarch Veteran", "{W}", "Creature — Human Cleric",
                    "Whenever another creature you control enters, you gain 1 life.\nDisturb {1}{W} (You may cast this card from your graveyard transformed for " +
                    "its disturb cost.)", "1", "1"),
                Card("Luminous Phantom", "", "Creature — Spirit Cleric",
                    "Flying\nWhenever another creature you control leaves the battlefield, you gain 1 life.\nIf Luminous Phantom would be put into a graveyard " +
                    "from anywhere, exile it instead.", "1", "1")),
            TestCards.TwoFaced("modal_dfc",
                Card("Malakir Rebirth", "{B}", "Instant",
                    "Choose target creature. You lose 2 life. Until end of turn, that creature gains \"When this creature dies, return it to the battlefield tapped " +
                    "under its owner's control.\""),
                Card("Malakir Mire", "", "Land",
                    "This land enters tapped.\n{T}: Add {B}.")),
            TestCards.TwoFaced("transform",
                Card("Malevolent Hermit", "{1}{U}", "Creature — Human Wizard",
                    "{U}, Sacrifice this creature: Counter target noncreature spell unless its controller pays {3}.\nDisturb {2}{U} (You may cast this card from " +
                    "your graveyard transformed for its disturb cost.)", "2", "1"),
                Card("Benevolent Geist", "", "Creature — Spirit Wizard",
                    "Flying\nNoncreature spells you control can't be countered.\nIf Benevolent Geist would be put into a graveyard from anywhere, exile it " +
                    "instead.", "2", "2")),
            TestCards.TwoFaced("adventure",
                Card("Marang River Regent", "{4}{U}{U}", "Creature — Dragon",
                    "Flying\nWhen this creature enters, return up to two other target nonland permanents to their owners' hands.", "6", "7"),
                Card("Coil and Catch", "{3}{U}", "Instant — Omen",
                    "Draw three cards, then discard a card. (Then shuffle this card into its owner's library.)")),
            TestCards.TwoFaced("transform",
                Card("Matzalantli, the Great Door", "{3}", "Legendary Artifact",
                    "{T}: Draw a card, then discard a card.\n{4}, {T}: Transform Matzalantli. Activate only if there are four or more permanent types among " +
                    "cards in your graveyard. (Artifact, battle, creature, enchantment, land, and planeswalker are permanent types.)"),
                Card("The Core", "", "Legendary Land",
                    "(Transforms from Matzalantli.)\nFathomless descent — {T}: Add X mana of any one color, where X is the number of permanent cards in your " +
                    "graveyard.")),
            TestCards.TwoFaced("transform",
                Card("Mayor of Avabruck", "{1}{G}", "Creature — Human Advisor Werewolf",
                    "Other Human creatures you control get +1/+1.\nAt the beginning of each upkeep, if no spells were cast last turn, transform this creature.", "1", "1"),
                Card("Howlpack Alpha", "", "Creature — Werewolf",
                    "Each other creature you control that's a Werewolf or a Wolf gets +1/+1.\nAt the beginning of your end step, create a 2/2 green Wolf creature " +
                    "token.\nAt the beginning of each upkeep, if a player cast two or more spells last turn, transform this creature.", "3", "3")),
            TestCards.TwoFaced("split",
                Card("Meat Locker", "{2}{U}", "Enchantment — Room",
                    "When you unlock this door, tap up to one target creature and put two stun counters on it. (If a permanent with a stun counter would become " +
                    "untapped, remove one from it instead.)\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana " +
                    "cost of a locked door to unlock it.)"),
                Card("Drowned Diner", "{3}{U}{U}", "Enchantment — Room",
                    "When you unlock this door, draw three cards, then discard a card.\n(You may cast either half. That door unlocks on the battlefield. As a " +
                    "sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("adventure",
                Card("Midgar, City of Mako", "", "Land — Town",
                    "This land enters tapped.\n{T}: Add {B}."),
                Card("Reactor Raid", "{2}{B}", "Sorcery — Adventure",
                    "You may sacrifice an artifact or creature. If you do, draw two cards. (Then exile this card. You may play the land later from exile.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Mila, Crafty Companion", "{1}{W}{W}", "Legendary Creature — Fox",
                    "Whenever an opponent attacks one or more planeswalkers you control, put a loyalty counter on each planeswalker you control.\nWhenever " +
                    "a permanent you control becomes the target of a spell or ability an opponent controls, you may draw a card.", "2", "3"),
                Card("Lukka, Wayward Bonder", "{4}{R}{R}", "Legendary Planeswalker — Lukka",
                    "+1: You may discard a card. If you do, draw a card. If a creature card was discarded this way, draw two cards instead.\n−2: Return " +
                    "target creature card from your graveyard to the battlefield. It gains haste. Exile it at the beginning of your next upkeep.\n−7: You " +
                    "get an emblem with \"Whenever a creature you control enters, it deals damage equal to its power to any target.\"", loyalty: 5)),
            TestCards.TwoFaced("modal_dfc",
                Card("Miles Morales", "{1}{G}", "Legendary Creature — Human Citizen Hero",
                    "When Miles Morales enters, put a +1/+1 counter on each of up to two target creatures.\n{3}{R}{G}{W}: Transform Miles Morales. Activate only " +
                    "as a sorcery.", "1", "2"),
                Card("Ultimate Spider-Man", "{3}{R}{G}{W}", "Legendary Creature — Spider Human Hero",
                    "First strike, haste\nCamouflage — {2}: Put a +1/+1 counter on Ultimate Spider-Man. He gains hexproof and becomes colorless until end of " +
                    "turn.\nWhenever you attack, double the number of each kind of counter on each Spider and legendary creature you control.", "4", "3")),
            TestCards.TwoFaced("split",
                Card("Mirror Room", "{2}{U}", "Enchantment — Room",
                    "When you unlock this door, create a token that's a copy of target creature you control, except it's a Reflection in addition to its other " +
                    "creature types.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door " +
                    "to unlock it.)"),
                Card("Fractured Realm", "{5}{U}{U}", "Enchantment — Room",
                    "If a triggered ability of a permanent you control triggers, that ability triggers an additional time.\n(You may cast either half. That door " +
                    "unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Mirrorhall Mimic", "{3}{U}", "Creature — Spirit",
                    "You may have this creature enter as a copy of any creature on the battlefield, except it's a Spirit in addition to its other " +
                    "types.\nDisturb {3}{U}{U} (You may cast this card from your graveyard transformed for its disturb cost.)", "0", "0"),
                Card("Ghastly Mimicry", "", "Enchantment — Aura",
                    "Enchant creature\nAt the beginning of your upkeep, create a token that's a copy of enchanted creature, except it's a Spirit in addition to " +
                    "its other types.\nIf Ghastly Mimicry would be put into a graveyard from anywhere, exile it instead.")),
            TestCards.TwoFaced("split",
                Card("Moldering Gym", "{2}{G}", "Enchantment — Room",
                    "When you unlock this door, search your library for a basic land card, put it onto the battlefield tapped, then shuffle.\n(You may cast either " +
                    "half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Weight Room", "{5}{G}", "Enchantment — Room",
                    "When you unlock this door, manifest dread, then put three +1/+1 counters on that creature.\n(You may cast either half. That door unlocks on " +
                    "the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("adventure",
                Card("Monster Manual", "{3}{G}", "Artifact — Book",
                    "{1}{G}, {T}: You may put a creature card from your hand onto the battlefield."),
                Card("Zoological Study", "{2}{G}", "Sorcery — Adventure",
                    "Mill five cards, then return a creature card milled this way to your hand. (Then exile this card. You may cast the artifact later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Mosswood Dreadknight", "{1}{G}", "Creature — Human Knight",
                    "Trample\nWhen this creature dies, you may cast it from your graveyard as an Adventure until the end of your next turn.", "3", "2"),
                Card("Dread Whispers", "{1}{B}", "Sorcery — Adventure",
                    "You draw a card and you lose 1 life. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Murderous Rider", "{1}{B}{B}", "Creature — Zombie Knight",
                    "Lifelink\nWhen this creature dies, put it on the bottom of its owner's library.", "2", "3"),
                Card("Swift End", "{1}{B}{B}", "Instant — Adventure",
                    "Destroy target creature or planeswalker. You lose 2 life. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("My Precious", "{3}", "Legendary Artifact — Equipment",
                    "Equipped creature has hexproof and can't be blocked.\nEquip—{2}, Pay 2 life."),
                Card("Allure of Power", "{1}{B}", "Instant — Adventure",
                    "As an additional cost to cast this spell, sacrifice a creature.\nDraw two cards.")),
            TestCards.TwoFaced("prepare",
                Card("Naktamun Lorespinner", "{2}{R}", "Creature — Jackal Wizard",
                    "At the beginning of your upkeep, if a player has one or fewer cards in hand, this creature becomes prepared. (While it's prepared, you may " +
                    "cast a copy of its spell. Doing so unprepares it.)", "3", "3"),
                Card("Wheel of Fortune", "{2}{R}", "Sorcery",
                    "Each player discards their hand, then draws seven cards.")),
            TestCards.TwoFaced("transform",
                Card("Nicol Bolas, the Ravager", "{1}{U}{B}{R}", "Legendary Creature — Elder Dragon",
                    "Flying\nWhen Nicol Bolas enters, each opponent discards a card.\n{4}{U}{B}{R}: Exile Nicol Bolas, then return him to the battlefield " +
                    "transformed under his owner's control. Activate only as a sorcery.", "4", "4"),
                Card("Nicol Bolas, the Arisen", "", "Legendary Planeswalker — Bolas",
                    "+2: Draw two cards.\n−3: Nicol Bolas deals 10 damage to target creature or planeswalker.\n−4: Put target creature or planeswalker " +
                    "card from a graveyard onto the battlefield under your control.\n−12: Exile all but the bottom card of target player's library.", loyalty: 7)),
            TestCards.TwoFaced("transform",
                Card("Nissa, Vastwood Seer", "{2}{G}", "Legendary Creature — Elf Scout",
                    "When Nissa enters, you may search your library for a basic Forest card, reveal it, put it into your hand, then shuffle.\nWhenever a " +
                    "land you control enters, if you control seven or more lands, exile Nissa, then return her to the battlefield transformed under her " +
                    "owner's control.", "2", "2"),
                Card("Nissa, Sage Animist", "", "Legendary Planeswalker — Nissa",
                    "+1: Reveal the top card of your library. If it's a land card, put it onto the battlefield. Otherwise, put it into your hand.\n−2: " +
                    "Create Ashaya, the Awoken World, a legendary 4/4 green Elemental creature token.\n−7: Untap up to six target lands. They become 6/6 " +
                    "Elemental creatures. They're still lands.", loyalty: 3)),
            TestCards.TwoFaced("modal_dfc",
                Card("Norman Osborn", "{1}{U}", "Legendary Creature — Human Scientist Villain",
                    "Norman Osborn can't be blocked.\nWhenever Norman Osborn deals combat damage to a player, he connives. (Draw a card, then discard a card. If you " +
                    "discarded a nonland card, put a +1/+1 counter on this creature.)\n{1}{U}{B}{R}: Transform Norman Osborn. Activate only as a sorcery.", "1", "1"),
                Card("Green Goblin", "{1}{U}{B}{R}", "Legendary Creature — Goblin Human Villain",
                    "Flying, menace\nSpells you cast from your graveyard cost {2} less to cast.\nGoblin Formula — Each nonland card in your graveyard has mayhem. The " +
                    "mayhem cost is equal to its mana cost. (You may cast a card from your graveyard for its mayhem cost if you discarded it this turn. Timing rules " +
                    "still apply.)", "3", "3")),
            TestCards.TwoFaced("transform",
                Card("Ojer Axonil, Deepest Might", "{2}{R}{R}", "Legendary Creature — God",
                    "Trample\nIf a red source you control would deal an amount of noncombat damage less than Ojer Axonil's power to an opponent, that source deals " +
                    "damage equal to Ojer Axonil's power instead.\nWhen Ojer Axonil dies, return it to the battlefield tapped and transformed under its owner's " +
                    "control.", "4", "4"),
                Card("Temple of Power", "", "Land",
                    "(Transforms from Ojer Axonil, Deepest Might.)\n{T}: Add {R}.\n{2}{R}, {T}: Transform this land. Activate only if red sources you controlled " +
                    "dealt 4 or more noncombat damage this turn and only as a sorcery.")),
            TestCards.TwoFaced("transform",
                Card("Ojer Kaslem, Deepest Growth", "{3}{G}{G}", "Legendary Creature — God",
                    "Trample\nWhenever Ojer Kaslem deals combat damage to a player, reveal that many cards from the top of your library. You may put a creature " +
                    "card and/or a land card from among them onto the battlefield. Put the rest on the bottom in a random order.\nWhen Ojer Kaslem dies, return it " +
                    "to the battlefield tapped and transformed under its owner's control.", "6", "5"),
                Card("Temple of Cultivation", "", "Land",
                    "(Transforms from Ojer Kaslem, Deepest Growth.)\n{T}: Add {G}.\n{2}{G}, {T}: Transform this land. Activate only if you control ten or more " +
                    "permanents and only as a sorcery.")),
            TestCards.TwoFaced("transform",
                Card("Ojer Pakpatiq, Deepest Epoch", "{2}{U}{U}", "Legendary Creature — God",
                    "Flying\nWhenever you cast an instant spell from your hand, it gains rebound. (Exile it as it resolves. At the beginning of your next upkeep, you " +
                    "may cast it from exile without paying its mana cost.)\nWhen Ojer Pakpatiq dies, return it to the battlefield tapped and transformed under its " +
                    "owner's control with three time counters on it.", "4", "3"),
                Card("Temple of Cyclical Time", "", "Land",
                    "(Transforms from Ojer Pakpatiq, Deepest Epoch.)\n{T}: Add {U}. Remove a time counter from this land.\n{2}{U}, {T}: Transform this land. Activate " +
                    "only if it has no time counters on it and only as a sorcery.")),
            TestCards.TwoFaced("transform",
                Card("Ojer Taq, Deepest Foundation", "{4}{W}{W}", "Legendary Creature — God",
                    "Vigilance\nIf one or more creature tokens would be created under your control, three times that many of those tokens are created " +
                    "instead.\nWhen Ojer Taq dies, return it to the battlefield tapped and transformed under its owner's control.", "6", "6"),
                Card("Temple of Civilization", "", "Land",
                    "(Transforms from Ojer Taq, Deepest Foundation.)\n{T}: Add {W}.\n{2}{W}, {T}: Transform this land. Activate only if you attacked with " +
                    "three or more creatures this turn and only as a sorcery.")),
            TestCards.TwoFaced("transform",
                Card("Oko, Lorwyn Liege", "{2}{U}", "Legendary Planeswalker — Oko",
                    "At the beginning of your first main phase, you may pay {G}. If you do, transform Oko.\n+2: Up to one target creature gains all creature types. " +
                    "(This effect doesn't end.)\n+1: Target creature gets -2/-0 until your next turn.", loyalty: 3),
                Card("Oko, Shadowmoor Scion", "", "Legendary Planeswalker — Oko",
                    "At the beginning of your first main phase, you may pay {U}. If you do, transform Oko.\n−1: Mill three cards. You may put a permanent card from " +
                    "among them into your hand.\n−3: Create two 3/3 green Elk creature tokens.\n−6: Choose a creature type. You get an emblem with \"Creatures you " +
                    "control of the chosen type get +3/+3 and have vigilance and hexproof.\"", loyalty: 3)),
            TestCards.TwoFaced("transform",
                Card("Optimus Prime, Hero", "{3}{U}{R}{W}", "Legendary Artifact Creature — Robot",
                    "More Than Meets the Eye {2}{U}{R}{W} (You may cast this card converted for {2}{U}{R}{W}.)\nAt the beginning of each end step, bolster " +
                    "1. (Choose a creature with the least toughness among creatures you control and put a +1/+1 counter on it.)\nWhen Optimus Prime dies, " +
                    "return it to the battlefield converted under its owner's control.", "4", "8"),
                Card("Optimus Prime, Autobot Leader", "", "Legendary Artifact — Vehicle",
                    "Living metal (During your turn, this Vehicle is also a creature.)\nTrample\nWhenever you attack, bolster 2. The chosen creature gains " +
                    "trample until end of turn. When that creature deals combat damage to a player this turn, convert Optimus Prime.", "6", "8")),
            TestCards.TwoFaced("transform",
                Card("Outland Liberator", "{1}{G}", "Creature — Human Werewolf",
                    "{1}, Sacrifice this creature: Destroy target artifact or enchantment.\nDaybound (If a player casts no spells during their own turn, it " +
                    "becomes night next turn.)", "2", "2"),
                Card("Frenzied Trapbreaker", "", "Creature — Werewolf",
                    "{1}, Sacrifice this creature: Destroy target artifact or enchantment.\nWhenever this creature attacks, destroy target artifact or " +
                    "enchantment defending player controls.\nNightbound (If a player casts at least two spells during their own turn, it becomes day next turn.)", "3", "3")),
            TestCards.TwoFaced("prepare",
                Card("Paradox Shaper", "{1}{U/B}", "Creature — Octopus Wizard",
                    "At the beginning of your upkeep, if this creature isn't prepared, it becomes prepared.\n{2}: Put target card from your graveyard on the bottom of " +
                    "your library.", "1", "3"),
                Card("Omit Variables", "{U/B}", "Sorcery",
                    "Mill three cards. (Put the top three cards of your library into your graveyard.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Pelakka Predation", "{2}{B}", "Sorcery",
                    "Target opponent reveals their hand. You choose a card from it with mana value 3 or greater. That player discards that card."),
                Card("Pelakka Caverns", "", "Land",
                    "This land enters tapped.\n{T}: Add {B}.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Peter Parker", "{1}{W}", "Legendary Creature — Human Scientist Hero",
                    "When Peter Parker enters, create a 2/1 green Spider creature token with reach.\n{1}{G}{W}{U}: Transform Peter Parker. Activate only as a sorcery.", "0", "1"),
                Card("Amazing Spider-Man", "{1}{G}{W}{U}", "Legendary Creature — Spider Human Hero",
                    "Vigilance, reach\nEach legendary spell you cast that's one or more colors has web-slinging {G}{W}{U}. (You may cast a spell for its web-slinging " +
                    "cost if you also return a tapped creature you control to its owner's hand.)", "4", "4")),
            TestCards.TwoFaced("adventure",
                Card("Picklock Prankster", "{1}{U}", "Creature — Faerie Rogue",
                    "Flying, vigilance", "1", "3"),
                Card("Free the Fae", "{1}{U}", "Instant — Adventure",
                    "Mill four cards. Then put an instant, sorcery, or Faerie card from among the milled cards into your hand.")),
            TestCards.TwoFaced("adventure",
                Card("Pollen-Shield Hare", "{1}{W}", "Creature — Rabbit",
                    "Creature tokens you control get +1/+1.", "2", "2"),
                Card("Hare Raising", "{G}", "Sorcery — Adventure",
                    "Target creature you control gains vigilance and gets +X/+X until end of turn, where X is the number of creatures you control.")),
            TestCards.TwoFaced("split",
                Card("Polluted Cistern", "{1}{B}", "Enchantment — Room",
                    "Whenever one or more cards are put into your graveyard from your library, each opponent loses 1 life for each card type among those " +
                    "cards.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to " +
                    "unlock it.)"),
                Card("Dim Oubliette", "{4}{B}", "Enchantment — Room",
                    "When you unlock this door, mill three cards, then return a creature card from your graveyard to the battlefield.\n(You may cast " +
                    "either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Primal Amulet", "{4}", "Artifact",
                    "Instant and sorcery spells you cast cost {1} less to cast.\nWhenever you cast an instant or sorcery spell, put a charge counter on this " +
                    "artifact. Then if there are four or more charge counters on it, you may remove those counters and transform it."),
                Card("Primal Wellspring", "", "Land",
                    "(Transforms from Primal Amulet.)\n{T}: Add one mana of any color. When that mana is spent to cast an instant or sorcery spell, copy that " +
                    "spell and you may choose new targets for the copy.")),
            TestCards.TwoFaced("adventure",
                Card("Promise of Aclazotz", "{1}{B}", "Enchantment",
                    "At the beginning of your end step, you may sacrifice a non-Demon creature. If you do, populate. (Create a token that's a copy of a creature " +
                    "token you control.)"),
                Card("Foul Rebirth", "{2}{B}", "Sorcery — Adventure",
                    "Sacrifice a non-Demon creature. If you do, create a 4/3 white and black Vampire Demon creature token with flying.")),
            TestCards.TwoFaced("prepare",
                Card("Pyre Rhymer", "{1}{R}{R}", "Creature — Elemental Sorcerer",
                    "Prowess\nThis creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "3", "3"),
                Card("Molten Tide", "{R}", "Instant",
                    "Until end of turn, whenever you tap a Mountain for mana, add an additional {R}.")),
            TestCards.TwoFaced("adventure",
                Card("Questing Druid", "{1}{G}", "Creature — Human Druid",
                    "Whenever you cast a spell that's white, blue, black, or red, put a +1/+1 counter on this creature.", "1", "1"),
                Card("Seek the Beast", "{1}{R}", "Instant — Adventure",
                    "Exile the top two cards of your library. Until your next end step, you may play those cards.")),
            TestCards.TwoFaced("transform",
                Card("Ral, Monsoon Mage", "{1}{R}", "Legendary Creature — Human Wizard",
                    "Instant and sorcery spells you cast cost {1} less to cast.\nWhenever you cast an instant or sorcery spell during your turn, flip a coin. If you " +
                    "lose the flip, Ral deals 1 damage to you. If you win the flip, you may exile Ral. If you do, return him to the battlefield transformed under his " +
                    "owner's control.", "1", "3"),
                Card("Ral, Leyline Prodigy", "", "Legendary Planeswalker — Ral",
                    "Ral enters with an additional loyalty counter on him for each instant and sorcery spell you've cast this turn.\n+1: Until your next turn, instant " +
                    "and sorcery spells you cast cost {1} less to cast.\n−2: Ral deals 2 damage divided as you choose among one or two targets. Draw a card if you " +
                    "control a blue permanent other than Ral.\n−8: Exile the top eight cards of your library. You may cast instant and sorcery spells from among them " +
                    "this turn without paying their mana costs.", loyalty: 2)),
            TestCards.TwoFaced("transform",
                Card("Ratchet, Field Medic", "{2}{W}", "Legendary Artifact Creature — Robot",
                    "More Than Meets the Eye {1}{W} (You may cast this card converted for {1}{W}.)\nLifelink\nWhenever you gain life, you may convert Ratchet. When " +
                    "you do, return target artifact card with mana value less than or equal to the amount of life you gained this turn from your graveyard to the " +
                    "battlefield tapped.", "2", "4"),
                Card("Ratchet, Rescue Racer", "", "Legendary Artifact — Vehicle",
                    "Living metal (During your turn, this Vehicle is also a creature.)\nLifelink\nWhenever one or more nontoken artifacts you control are put into a " +
                    "graveyard from the battlefield, convert Ratchet. This ability triggers only once each turn.", "1", "4")),
            TestCards.TwoFaced("modal_dfc",
                Card("Razorgrass Ambush", "{1}{W}", "Instant",
                    "Razorgrass Ambush deals 3 damage to target attacking or blocking creature."),
                Card("Razorgrass Field", "", "Land",
                    "As this land enters, you may pay 3 life. If you don't, it enters tapped.\n{T}: Add {W}.")),
            TestCards.TwoFaced("adventure",
                Card("Realm-Cloaked Giant", "{5}{W}{W}", "Creature — Giant",
                    "Vigilance", "7", "7"),
                Card("Cast Off", "{3}{W}{W}", "Sorcery — Adventure",
                    "Destroy all non-Giant creatures. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Reckless Stormseeker", "{2}{R}", "Creature — Human Werewolf",
                    "At the beginning of combat on your turn, target creature you control gets +1/+0 and gains haste until end of turn.\nDaybound (If a player " +
                    "casts no spells during their own turn, it becomes night next turn.)", "2", "3"),
                Card("Storm-Charged Slasher", "", "Creature — Werewolf",
                    "At the beginning of combat on your turn, target creature you control gets +2/+0 and gains trample and haste until end of turn.\nNightbound " +
                    "(If a player casts at least two spells during their own turn, it becomes day next turn.)", "3", "4")),
            TestCards.TwoFaced("modal_dfc",
                Card("Reidane, God of the Worthy", "{2}{W}", "Legendary Creature — God",
                    "Flying, vigilance\nSnow lands your opponents control enter tapped.\nNoncreature spells your opponents cast with mana value 4 or greater cost {2} " +
                    "more to cast.", "2", "3"),
                Card("Valkmira, Protector's Shield", "{3}{W}", "Legendary Artifact",
                    "If a source an opponent controls would deal damage to you or a permanent you control, prevent 1 of that damage.\nWhenever you or another " +
                    "permanent you control becomes the target of a spell or ability an opponent controls, counter that spell or ability unless its controller pays {1}.")),
            TestCards.TwoFaced("split",
                Card("Repudiate", "{G/U}{G/U}", "Instant",
                    "Counter target activated or triggered ability. (Mana abilities can't be targeted.)"),
                Card("Replicate", "{1}{G}{U}", "Sorcery",
                    "Create a token that's a copy of target creature you control.")),
            TestCards.TwoFaced("split",
                Card("Response", "{R/W}{R/W}", "Instant",
                    "Response deals 5 damage to target attacking or blocking creature."),
                Card("Resurgence", "{3}{R}{W}", "Sorcery",
                    "Creatures you control gain first strike and vigilance until end of turn. After this main phase, there is an additional combat phase followed " +
                    "by an additional main phase.")),
            TestCards.TwoFaced("split",
                Card("Restricted Office", "{2}{W}{W}", "Enchantment — Room",
                    "When you unlock this door, destroy all creatures with power 3 or greater.\n(You may cast either half. That door unlocks on the battlefield. " +
                    "As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Lecture Hall", "{5}{U}{U}", "Enchantment — Room",
                    "Other permanents you control have hexproof.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the " +
                    "mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("split",
                Card("Revival", "{W/B}{W/B}", "Sorcery",
                    "Return target creature card with mana value 3 or less from your graveyard to the battlefield."),
                Card("Revenge", "{4}{W}{B}", "Sorcery",
                    "Double your life total. Target opponent loses half their life, rounded up.")),
            TestCards.TwoFaced("split",
                Card("Roaring Furnace", "{1}{R}", "Enchantment — Room",
                    "When you unlock this door, this Room deals damage equal to the number of cards in your hand to target creature an opponent controls.\n(You " +
                    "may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Steaming Sauna", "{3}{U}{U}", "Enchantment — Room",
                    "You have no maximum hand size.\nAt the beginning of your end step, draw a card.\n(You may cast either half. That door unlocks on the " +
                    "battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Rona, Herald of Invasion", "{1}{U}", "Legendary Creature — Human Wizard",
                    "Whenever you cast a legendary spell, untap Rona.\n{T}: Draw a card, then discard a card.\n{5}{B/P}: Transform Rona. Activate only as a sorcery. " +
                    "({B/P} can be paid with either {B} or 2 life.)", "1", "3"),
                Card("Rona, Tolarian Obliterator", "", "Legendary Creature — Phyrexian Wizard",
                    "Trample\nWhenever a source deals damage to Rona, that source's controller exiles a card from their hand at random. If it's a land card, you may " +
                    "put it onto the battlefield under your control. Otherwise, you may cast it without paying its mana cost.", "5", "5")),
            TestCards.TwoFaced("adventure",
                Card("Rosethorn Acolyte", "{2}{G}", "Creature — Elf Druid",
                    "{T}: Add one mana of any color.", "2", "3"),
                Card("Seasonal Ritual", "{G}", "Sorcery — Adventure",
                    "Add one mana of any color. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Runescale Stormbrood", "{3}{R}", "Creature — Dragon",
                    "Flying\nWhenever you cast a noncreature spell or a Dragon spell, this creature gets +2/+0 until end of turn.", "2", "4"),
                Card("Chilling Screech", "{1}{U}", "Instant — Omen",
                    "Counter target spell with mana value 2 or less. (Then shuffle this card into its owner's library.)")),
            TestCards.TwoFaced("flip",
                Card("Rune-Tail, Kitsune Ascendant", "{2}{W}", "Legendary Creature — Fox Monk",
                    "When you have 30 or more life, flip Rune-Tail.", "2", "2"),
                Card("Rune-Tail's Essence", "", "Legendary Enchantment",
                    "Prevent all damage that would be dealt to creatures you control.")),
            TestCards.TwoFaced("transform",
                Card("Runo Stromkirk", "{1}{U}{B}", "Legendary Creature — Vampire Cleric",
                    "Flying\nWhen Runo enters, put up to one target creature card from your graveyard on top of your library.\nAt the beginning of your " +
                    "upkeep, look at the top card of your library. You may reveal that card. If a creature card with mana value 6 or greater is revealed " +
                    "this way, transform Runo.", "1", "4"),
                Card("Krothuss, Lord of the Deep", "", "Legendary Creature — Kraken Horror",
                    "Flying\nWhenever Krothuss attacks, create a tapped and attacking token that's a copy of another target attacking creature. If that " +
                    "creature is a Kraken, Leviathan, Octopus, or Serpent, create two of those tokens instead.", "3", "5")),
            TestCards.TwoFaced("adventure",
                Card("Sagu Wildling", "{4}{G}", "Creature — Dragon",
                    "Flying\nWhen this creature enters, you gain 3 life.", "3", "3"),
                Card("Roost Seek", "{G}", "Sorcery — Omen",
                    "Search your library for a basic land card, reveal it, put it into your hand, then shuffle. (Also shuffle this card.)")),
            TestCards.TwoFaced("prepare",
                Card("Sanar, Unfinished Genius", "{U}{R}", "Legendary Creature — Goblin Sorcerer",
                    "Sanar enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)\n{T}: Create a Treasure token. " +
                    "Activate only if you've cast an instant or sorcery spell this turn.", "0", "4"),
                Card("Wild Idea", "{3}{U}{R}", "Sorcery",
                    "Search your library for an instant or sorcery card, reveal it, put it into your hand, then shuffle.")),
            TestCards.TwoFaced("adventure",
                Card("Scalding Viper", "{1}{R}", "Creature — Elemental Snake",
                    "Whenever an opponent casts a spell with mana value 3 or less, this creature deals 1 damage to that player.", "2", "1"),
                Card("Steam Clean", "{1}{U}", "Sorcery — Adventure",
                    "Return target nonland permanent to its owner's hand. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Scavenger Regent", "{3}{B}", "Creature — Dragon",
                    "Flying\nWard—Discard a card.", "4", "4"),
                Card("Exude Toxin", "{X}{B}{B}", "Sorcery — Omen",
                    "Each non-Dragon creature gets -X/-X until end of turn. (Then shuffle this card into its owner's library.)")),
            TestCards.TwoFaced("prepare",
                Card("Scheming Silvertongue", "{1}{B}", "Creature — Vampire Warlock",
                    "Flying, lifelink\nAt the beginning of your second main phase, if you gained 2 or more life this turn, this creature becomes prepared. " +
                    "(While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "1", "3"),
                Card("Sign in Blood", "{B}{B}", "Sorcery",
                    "Target player draws two cards and loses 2 life.")),
            TestCards.TwoFaced("transform",
                Card("Scorned Villager", "{1}{G}", "Creature — Human Werewolf",
                    "{T}: Add {G}.\nAt the beginning of each upkeep, if no spells were cast last turn, transform this creature.", "1", "1"),
                Card("Moonscarred Werewolf", "", "Creature — Werewolf",
                    "Vigilance\n{T}: Add {G}{G}.\nAt the beginning of each upkeep, if a player cast two or more spells last turn, transform this creature.", "2", "2")),
            TestCards.TwoFaced("transform",
                Card("Search for Azcanta", "{1}{U}", "Legendary Enchantment",
                    "At the beginning of your upkeep, surveil 1. Then if you have seven or more cards in your graveyard, you may transform Search for Azcanta. " +
                    "(Look at the top card of your library. You may put that card into your graveyard.)"),
                Card("Azcanta, the Sunken Ruin", "", "Legendary Land",
                    "(Transforms from Search for Azcanta.)\n{T}: Add {U}.\n{2}{U}, {T}: Look at the top four cards of your library. You may reveal a noncreature, " +
                    "nonland card from among them and put it into your hand. Put the rest on the bottom of your library in any order.")),
            TestCards.TwoFaced("split",
                Card("Secret Arcade", "{4}{W}", "Enchantment — Room",
                    "Nonland permanents you control and permanent spells you control are enchantments in addition to their other types.\n(You may cast either half. " +
                    "That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Dusty Parlor", "{2}{W}", "Enchantment — Room",
                    "Whenever you cast an enchantment spell, put a number of +1/+1 counters equal to that spell's mana value on up to one target creature.\n(You may " +
                    "cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Sephiroth, Fabled SOLDIER", "{2}{B}", "Legendary Creature — Human Avatar Soldier",
                    "Whenever Sephiroth enters or attacks, you may sacrifice another creature. If you do, draw a card.\nWhenever another creature dies, target " +
                    "opponent loses 1 life and you gain 1 life. If this is the fourth time this ability has resolved this turn, transform Sephiroth.", "3", "3"),
                Card("Sephiroth, One-Winged Angel", "", "Legendary Creature — Angel Nightmare Avatar",
                    "Flying\nSuper Nova — As this creature transforms into Sephiroth, One-Winged Angel, you get an emblem with \"Whenever a creature dies, target " +
                    "opponent loses 1 life and you gain 1 life.\"\nWhenever Sephiroth attacks, you may sacrifice any number of other creatures. If you do, draw " +
                    "that many cards.", "5", "5")),
            TestCards.TwoFaced("transform",
                Card("Sheoldred", "{3}{B}{B}", "Legendary Creature — Phyrexian Praetor",
                    "Menace\nWhen Sheoldred enters, each opponent sacrifices a nontoken creature or planeswalker of their choice.\n{4}{B}: Exile Sheoldred, then " +
                    "return it to the battlefield transformed under its owner's control. Activate only as a sorcery and only if an opponent has eight or more " +
                    "cards in their graveyard.", "4", "5"),
                Card("The True Scriptures", "", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — For each opponent, destroy up to one target creature or " +
                    "planeswalker that player controls.\nII — Each opponent discards three cards, then mills three cards.\nIII — Put all creature cards from all " +
                    "graveyards onto the battlefield under your control. Exile this Saga, then return it to the battlefield (front face up).")),
            TestCards.TwoFaced("transform",
                Card("Sidequest: Card Collection", "{3}{U}", "Enchantment",
                    "When this enchantment enters, draw three cards, then discard two cards.\nAt the beginning of your end step, if eight or more cards are in your " +
                    "graveyard, transform this enchantment."),
                Card("Magicked Card", "", "Artifact — Vehicle",
                    "Flying\nCrew 1 (Tap any number of creatures you control with total power 1 or more: This Vehicle becomes an artifact creature until end of turn.)", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Sidequest: Catch a Fish", "{2}{W}", "Enchantment",
                    "At the beginning of your upkeep, look at the top card of your library. If it's an artifact or creature card, you may reveal it and " +
                    "put it into your hand. If you put a card into your hand this way, create a Food token and transform this enchantment."),
                Card("Cooking Campsite", "", "Land",
                    "{T}: Add {W}.\n{3}, {T}, Sacrifice an artifact: Put a +1/+1 counter on each creature you control. Activate only as a sorcery.")),
            TestCards.TwoFaced("transform",
                Card("Sidequest: Hunt the Mark", "{3}{B}{B}", "Enchantment",
                    "When this enchantment enters, destroy up to one target creature.\nAt the beginning of your end step, if a creature died under an opponent's " +
                    "control this turn, create a Treasure token. Then if you control three or more Treasures, transform this enchantment."),
                Card("Yiazmat, Ultimate Mark", "", "Legendary Creature — Dragon",
                    "{1}{B}, Sacrifice another creature or artifact: Yiazmat gains indestructible until end of turn. Tap it.", "5", "6")),
            TestCards.TwoFaced("transform",
                Card("Sidequest: Play Blitzball", "{2}{R}", "Enchantment",
                    "At the beginning of combat on your turn, target creature you control gets +2/+0 until end of turn.\nAt the end of combat on your turn, if a " +
                    "player was dealt 6 or more combat damage this turn, transform this enchantment, then attach it to a creature you control."),
                Card("World Champion, Celestial Weapon", "", "Legendary Artifact — Equipment",
                    "Double Overdrive — Equipped creature gets +2/+0 and has double strike.\nEquip {3} ({3}: Attach to target creature you control. Equip only as a " +
                    "sorcery.)")),
            TestCards.TwoFaced("transform",
                Card("Sidequest: Raise a Chocobo", "{1}{G}", "Enchantment",
                    "When this enchantment enters, create a 2/2 green Bird creature token with \"Whenever a land you control enters, this token gets +1/+0 until " +
                    "end of turn.\"\nAt the beginning of your first main phase, if you control four or more Birds, transform this enchantment."),
                Card("Black Chocobo", "", "Creature — Bird",
                    "When this permanent transforms into Black Chocobo, search your library for a land card, put it onto the battlefield tapped, then shuffle.\n" +
                    "Landfall — Whenever a land you control enters, Birds you control get +1/+0 until end of turn.", "2", "2")),
            TestCards.TwoFaced("prepare",
                Card("Skycoach Conductor", "{2}{U}", "Creature — Bird Pilot",
                    "Flash\nFlying, vigilance\nThis creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "2", "3"),
                Card("All Aboard", "{U}", "Instant",
                    "Exile target non-Pilot creature you control, then return that card to the battlefield under its owner's control.")),
            TestCards.TwoFaced("transform",
                Card("Slicer, Hired Muscle", "{4}{R}", "Legendary Artifact Creature — Robot",
                    "More Than Meets the Eye {2}{R} (You may cast this card converted for {2}{R}.)\nDouble strike, haste\nAt the beginning of each opponent's upkeep, " +
                    "you may have that player gain control of Slicer until end of turn. If you do, untap Slicer, goad it, and it can't be sacrificed this turn. If you " +
                    "don't, convert it.", "3", "4"),
                Card("Slicer, High-Speed Antagonist", "", "Legendary Artifact — Vehicle",
                    "Living metal (During your turn, this Vehicle is also a creature.)\nFirst strike, haste\nWhenever Slicer deals combat damage to a player, convert " +
                    "it at end of combat.", "3", "2")),
            TestCards.TwoFaced("adventure",
                Card("Smitten Swordmaster", "{1}{B}", "Creature — Human Knight",
                    "Lifelink", "2", "1"),
                Card("Curry Favor", "{B}", "Sorcery — Adventure",
                    "You gain X life and each opponent loses X life, where X is the number of Knights you control.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Song-Mad Treachery", "{3}{R}{R}", "Sorcery",
                    "Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn."),
                Card("Song-Mad Ruins", "", "Land",
                    "This land enters tapped.\n{T}: Add {R}.")),
            TestCards.TwoFaced("transform",
                Card("Sorin of House Markov", "{1}{B}", "Legendary Creature — Human Noble",
                    "Lifelink\nExtort (Whenever you cast a spell, you may pay {W/B}. If you do, each opponent loses 1 life and you gain that much life.)\nAt the " +
                    "beginning of each of your postcombat main phases, if you gained 3 or more life this turn, exile Sorin, then return him to the battlefield " +
                    "transformed under his owner's control.", "1", "4"),
                Card("Sorin, Ravenous Neonate", "", "Legendary Planeswalker — Sorin",
                    "Extort (Whenever you cast a spell, you may pay {W/B}. If you do, each opponent loses 1 life and you gain that much life.)\n+2: Create a Food " +
                    "token.\n−1: Sorin deals damage equal to the amount of life you gained this turn to any target.\n−6: Gain control of target creature. It becomes a " +
                    "Vampire in addition to its other types. Put a lifelink counter on it if you control a white permanent other than that creature or Sorin.", loyalty: 3)),
            TestCards.TwoFaced("split",
                Card("Spiked Corridor", "{3}{R}", "Enchantment — Room",
                    "When you unlock this door, create three 1/1 red Devil creature tokens with \"When this token dies, it deals 1 damage to any target.\"\n(You " +
                    "may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Torture Pit", "{3}{R}", "Enchantment — Room",
                    "If a source you control would deal noncombat damage to an opponent, it deals that much damage plus 2 instead.\n(You may cast either half. " +
                    "That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Spikefield Hazard", "{R}", "Instant",
                    "Spikefield Hazard deals 1 damage to any target. If a permanent dealt damage this way would die this turn, exile it instead."),
                Card("Spikefield Cave", "", "Land",
                    "This land enters tapped.\n{T}: Add {R}.")),
            TestCards.TwoFaced("transform",
                Card("Starscream, Power Hungry", "{3}{B}", "Legendary Artifact Creature — Robot",
                    "More Than Meets the Eye {2}{B} (You may cast this card converted for {2}{B}.)\nFlying\nWhenever you draw a card, if you're the monarch, target " +
                    "opponent loses 2 life.\nWhenever one or more creatures deal combat damage to you, convert Starscream.", "2", "3"),
                Card("Starscream, Seeker Leader", "", "Legendary Artifact — Vehicle",
                    "Living metal (During your turn, this Vehicle is also a creature.)\nFlying, menace, haste\nWhenever Starscream deals combat damage to a player, if " +
                    "there is no monarch, that player becomes the monarch.\nWhenever you become the monarch, convert Starscream.", "2", "3")),
            TestCards.TwoFaced("prepare",
                Card("Stensian Sanguinist", "{1}{B}", "Creature — Vampire Cleric",
                    "Whenever you attack, target creature gains deathtouch until end of turn. Whenever that creature deals combat damage to a player this combat, this " +
                    "creature becomes prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "2", "2"),
                Card("Exsanguinate", "{X}{B}{B}", "Sorcery",
                    "Each opponent loses X life. You gain life equal to the life lost this way.")),
            TestCards.TwoFaced("prepare",
                Card("Stingerquill Voxmancer", "{B/R}", "Creature — Goblin Sorcerer",
                    "At the beginning of your upkeep, if this creature isn't prepared, it becomes prepared. (While it's prepared, you may cast a copy of its spell. " +
                    "Doing so unprepares it.)", "1", "2"),
                Card("Vicious Verse", "{B/R}", "Sorcery",
                    "Vicious Verse deals 1 damage to target opponent.")),
            TestCards.TwoFaced("adventure",
                Card("Stormkeld Vanguard", "{4}{G}{G}", "Creature — Giant Warrior",
                    "This creature can't be blocked by creatures with power 2 or less.", "6", "7"),
                Card("Bear Down", "{1}{G}", "Sorcery — Adventure",
                    "Destroy target artifact or enchantment. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Stormshriek Feral", "{4}{R}", "Creature — Dragon",
                    "Flying, haste\n{1}{R}: This creature gets +1/+0 until end of turn.", "3", "3"),
                Card("Flush Out", "{1}{R}", "Sorcery — Omen",
                    "Discard a card. If you do, draw two cards. (Then shuffle this card into its owner's library.)")),
            TestCards.TwoFaced("prepare",
                Card("Striding Shotcaller", "{G}{U}", "Creature — Troll Druid",
                    "Reach\nWhenever one or more creatures you control deal combat damage to a player, this creature becomes prepared. (While it's prepared, you " +
                    "may cast a copy of its spell. Doing so unprepares it.)", "0", "4"),
                Card("Run the Play", "{X}{G}{U}", "Sorcery",
                    "Put a +1/+1 counter on each of up to X target creatures. Those creatures gain flying until end of turn. Draw a card.")),
            TestCards.TwoFaced("prepare",
                Card("Studious First-Year", "{G}", "Creature — Bear Wizard",
                    "This creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "1", "1"),
                Card("Rampant Growth", "{1}{G}", "Sorcery",
                    "Search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Suppression Ray", "{3}{W/U}{W/U}", "Sorcery",
                    "Tap all creatures target player controls. You may pay any amount of {E}. If you do, choose up to that many creatures tapped this way. " +
                    "Put a stun counter on each of them. (If a permanent with a stun counter would become untapped, remove one from it instead.)"),
                Card("Orderly Plaza", "", "Land",
                    "This land enters tapped.\n{T}: Add {W} or {U}.")),
            TestCards.TwoFaced("split",
                Card("Surgical Suite", "{1}{W}", "Enchantment — Room",
                    "When you unlock this door, return target creature card with mana value 3 or less from your graveyard to the battlefield.\n(You may cast " +
                    "either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)"),
                Card("Hospital Room", "{3}{W}", "Enchantment — Room",
                    "Whenever you attack, put a +1/+1 counter on target attacking creature.\n(You may cast either half. That door unlocks on the battlefield. As " +
                    "a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("adventure",
                Card("Sword Coast Serpent", "{5}{U}{U}", "Creature — Serpent Dragon",
                    "This creature can't be blocked as long as you've cast a noncreature spell this turn.", "6", "6"),
                Card("Capsizing Wave", "{1}{U}", "Instant — Adventure",
                    "Return target creature to its owner's hand. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("prepare",
                Card("Tam, Observant Sequencer", "{2}{G}{U}", "Legendary Creature — Gorgon Wizard",
                    "Landfall — Whenever a land you control enters, Tam becomes prepared. (While it's prepared, you may cast a copy of its spell. Doing so " +
                    "unprepares it.)", "4", "3"),
                Card("Deep Sight", "{G}{U}", "Sorcery",
                    "You draw a card and gain 1 life.")),
            TestCards.TwoFaced("transform",
                Card("Tamiyo, Inquisitive Student", "{U}", "Legendary Creature — Moonfolk Wizard",
                    "Flying\nWhenever Tamiyo attacks, investigate. (Create a Clue token. It's an artifact with \"{2}, Sacrifice this token: Draw a card.\")\nWhen " +
                    "you draw your third card in a turn, exile Tamiyo, then return her to the battlefield transformed under her owner's control.", "0", "3"),
                Card("Tamiyo, Seasoned Scholar", "", "Legendary Planeswalker — Tamiyo",
                    "+2: Until your next turn, whenever a creature attacks you or a planeswalker you control, it gets -1/-0 until end of turn.\n−3: Return target " +
                    "instant or sorcery card from your graveyard to your hand. If it's a green card, add one mana of any color.\n−7: Draw cards equal to half the " +
                    "number of cards in your library, rounded up. You get an emblem with \"You have no maximum hand size.\"", loyalty: 2)),
            TestCards.TwoFaced("transform",
                Card("Tarrian's Journal", "{1}{B}", "Legendary Artifact — Book",
                    "{T}, Sacrifice another artifact or creature: Draw a card. Activate only as a sorcery.\n{2}, {T}, Discard your hand: Transform Tarrian's Journal."),
                Card("The Tomb of Aclazotz", "", "Legendary Land — Cave",
                    "(Transforms from Tarrian's Journal.)\n{T}: Add {B}.\n{T}: You may cast a creature spell from your graveyard this turn. If you do, it enters with " +
                    "a finality counter on it and is a Vampire in addition to its other types. (If a creature with a finality counter on it would die, exile it " +
                    "instead.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Tergrid, God of Fright", "{3}{B}{B}", "Legendary Creature — God",
                    "Menace\nWhenever an opponent sacrifices a nontoken permanent or discards a permanent card, you may put that card from a graveyard onto the " +
                    "battlefield under your control.", "4", "5"),
                Card("Tergrid's Lantern", "{3}{B}", "Legendary Artifact",
                    "{T}: Target player loses 3 life unless they sacrifice a nonland permanent of their choice or discard a card.\n{3}{B}: Untap Tergrid's Lantern.")),
            TestCards.TwoFaced("transform",
                Card("Terra, Magical Adept", "{1}{R}{G}", "Legendary Creature — Human Wizard Warrior",
                    "When Terra enters, mill five cards. Put up to one enchantment card milled this way into your hand.\nTrance — {4}{R}{G}, {T}: Exile Terra, then " +
                    "return it to the battlefield transformed under its owner's control. Activate only as a sorcery.", "4", "2"),
                Card("Esper Terra", "", "Legendary Enchantment Creature — Saga Wizard",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI, II, III — Create a token that's a copy of target nonlegendary enchantment " +
                    "you control. It gains haste. If it's a Saga, put up to three lore counters on it. Sacrifice it at the beginning of your next end step.\nIV — Add " +
                    "{W}{W}, {U}{U}, {B}{B}, {R}{R}, and {G}{G}. Exile Esper Terra, then return it to the battlefield (front face up).\nFlying", "6", "6")),
            TestCards.TwoFaced("transform",
                Card("Thaumatic Compass", "{2}", "Artifact",
                    "{3}, {T}: Search your library for a basic land card, reveal it, put it into your hand, then shuffle.\nAt the beginning of your end step, if you " +
                    "control seven or more lands, transform this artifact."),
                Card("Spires of Orazca", "", "Land",
                    "(Transforms from Thaumatic Compass.)\n{T}: Add {C}.\n{T}: Untap target attacking creature an opponent controls and remove it from combat.")),
            TestCards.TwoFaced("adventure",
                Card("The Arkenstone", "{5}", "Legendary Artifact",
                    "Creatures you control get +1/+1.\nAt the beginning of your end step, draw a card."),
                Card("Seek the Heart", "{2}{W}", "Sorcery — Adventure",
                    "Search your library for a legendary creature card, reveal it, put it into your hand, then shuffle. (Then exile this card. You may cast the " +
                    "artifact later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("The Emperor of Palamecia", "{U}{R}", "Legendary Creature — Human Noble Wizard",
                    "{T}: Add {U} or {R}. Spend this mana only to cast a noncreature spell.\nWhenever you cast a noncreature spell, if at least four mana was spent to " +
                    "cast it, put a +1/+1 counter on The Emperor of Palamecia. Then if it has three or more +1/+1 counters on it, transform it.", "2", "2"),
                Card("The Lord Master of Hell", "", "Legendary Creature — Demon Noble Wizard",
                    "Starfall — Whenever The Lord Master of Hell attacks, it deals X damage to each opponent, where X is the number of noncreature, nonland cards in " +
                    "your graveyard.", "3", "3")),
            TestCards.TwoFaced("transform",
                Card("The Enigma Jewel", "{U}", "Legendary Artifact",
                    "The Enigma Jewel enters tapped.\n{T}: Add {C}{C}. Spend this mana only to activate abilities.\nCraft with four or more nonlands with " +
                    "activated abilities {8}{U} ({8}{U}, Exile this artifact, Exile the four or more from among other permanents you control and/or cards in your " +
                    "graveyard: Return this card transformed under its owner's control. Craft only as a sorcery.)"),
                Card("Locus of Enlightenment", "", "Legendary Artifact",
                    "Locus of Enlightenment has each activated ability of the exiled cards used to craft it. You may activate each of those abilities only once " +
                    "each turn.\nWhenever you activate an ability that isn't a mana ability, copy it. You may choose new targets for the copy.")),
            TestCards.TwoFaced("transform",
                Card("The Everflowing Well", "{2}{U}", "Legendary Artifact",
                    "When The Everflowing Well enters, mill two cards, then draw two cards.\nDescend 8 — At the beginning of your upkeep, if there are eight or " +
                    "more permanent cards in your graveyard, transform The Everflowing Well."),
                Card("The Myriad Pools", "", "Legendary Artifact Land",
                    "(Transforms from The Everflowing Well.)\n{T}: Add {U}.\nWhenever you cast a permanent spell using mana produced by The Myriad Pools, up to " +
                    "one other target permanent you control becomes a copy of that spell until end of turn.")),
            TestCards.TwoFaced("transform",
                Card("The Kami War", "{1}{W}{U}{B}{R}{G}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Exile target nonland permanent an opponent controls.\nII — Return up to " +
                    "one other target nonland permanent to its owner's hand. Then each opponent discards a card.\nIII — Exile this Saga, then return it to the " +
                    "battlefield transformed under your control."),
                Card("O-Kagachi Made Manifest", "", "Enchantment Creature — Dragon Spirit",
                    "O-Kagachi Made Manifest is all colors.\nFlying, trample\nWhenever this creature attacks, defending player chooses a nonland card in your " +
                    "graveyard. Return that card to your hand. This creature gets +X/+0 until end of turn, where X is the mana value of that card.", "6", "6")),
            TestCards.TwoFaced("transform",
                Card("The Legend of Kuruk", "{2}{U}{U}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI, II — Scry 2, then draw a card.\nIII — Exile this Saga, then return it to " +
                    "the battlefield transformed under your control."),
                Card("Avatar Kuruk", "", "Legendary Creature — Avatar",
                    "Whenever you cast a spell, create a 1/1 colorless Spirit creature token with \"This token can't block or be blocked by non-Spirit " +
                    "creatures.\"\nExhaust — Waterbend {20}: Take an extra turn after this one. (While paying a waterbend cost, you can tap your artifacts and " +
                    "creatures to help. Each one pays for {1}. Activate each exhaust ability only once.)", "4", "3")),
            TestCards.TwoFaced("transform",
                Card("The Legend of Kyoshi", "{4}{G}{G}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Draw cards equal to the greatest power among creatures you " +
                    "control.\nII — Earthbend X, where X is the number of cards in your hand. That land becomes an Island in addition to its other types.\nIII — " +
                    "Exile this Saga, then return it to the battlefield transformed under your control."),
                Card("Avatar Kyoshi", "", "Legendary Creature — Avatar",
                    "Lands you control have trample and hexproof.\n{T}: Add X mana of any one color, where X is the greatest power among creatures you control.", "5", "4")),
            TestCards.TwoFaced("transform",
                Card("The Legend of Roku", "{2}{R}{R}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Exile the top three cards of your library. Until the end of your next " +
                    "turn, you may play those cards.\nII — Add one mana of any color.\nIII — Exile this Saga, then return it to the battlefield transformed under " +
                    "your control."),
                Card("Avatar Roku", "", "Legendary Creature — Avatar",
                    "Firebending 4 (Whenever this creature attacks, add {R}{R}{R}{R}. This mana lasts until end of combat.)\n{8}: Create a 4/4 red Dragon creature " +
                    "token with flying and firebending 4.", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("The Legend of Yangchen", "{3}{W}{W}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Starting with you, each player chooses up to one permanent with mana " +
                    "value 3 or greater from among permanents your opponents control. Exile those permanents.\nII — You may have target opponent draw three cards. If " +
                    "you do, draw three cards.\nIII — Exile this Saga, then return it to the battlefield transformed under your control."),
                Card("Avatar Yangchen", "", "Legendary Creature — Avatar",
                    "Flying\nWhenever you cast your second spell each turn, airbend up to one other target nonland permanent. (Exile it. While it's exiled, its owner " +
                    "may cast it for {2} rather than its mana cost.)", "4", "5")),
            TestCards.TwoFaced("transform",
                Card("The Restoration of Eiganjo", "{2}{W}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Search your library for a basic Plains card, reveal it, put it into " +
                    "your hand, then shuffle.\nII — You may discard a card. When you do, return target permanent card with mana value 2 or less from your graveyard " +
                    "to the battlefield tapped.\nIII — Exile this Saga, then return it to the battlefield transformed under your control."),
                Card("Architect of Restoration", "", "Enchantment Creature — Fox Monk",
                    "Vigilance\nWhenever this creature attacks or blocks, create a 1/1 colorless Spirit creature token.", "3", "4")),
            TestCards.TwoFaced("transform",
                Card("The Rise of Sozin", "{4}{B}{B}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Destroy all creatures.\nII — Choose a card name. Search target " +
                    "opponent's graveyard, hand, and library for up to four cards with that name and exile them. Then that player shuffles.\nIII — Exile this Saga, " +
                    "then return it to the battlefield transformed under your control."),
                Card("Fire Lord Sozin", "", "Legendary Creature — Human Noble",
                    "Menace, firebending 3 (Whenever this creature attacks, add {R}{R}{R}. This mana lasts until end of combat.)\nWhenever Fire Lord Sozin deals " +
                    "combat damage to a player, you may pay {X}. When you do, put any number of target creature cards with total mana value X or less from that " +
                    "player's graveyard onto the battlefield under your control.", "5", "5")),
            TestCards.TwoFaced("transform",
                Card("Thing in the Ice", "{1}{U}", "Creature — Horror",
                    "Defender\nThis creature enters with four ice counters on it.\nWhenever you cast an instant or sorcery spell, remove an ice counter from this " +
                    "creature. Then if it has no ice counters on it, transform it.", "0", "4"),
                Card("Awoken Horror", "", "Creature — Kraken Horror",
                    "When this creature transforms into Awoken Horror, return all non-Horror creatures to their owners' hands.", "7", "8")),
            TestCards.TwoFaced("transform",
                Card("Thousand Moons Smithy", "{2}{W}{W}", "Legendary Artifact",
                    "When Thousand Moons Smithy enters, create a white Gnome Soldier artifact creature token with \"This token's power and toughness are each " +
                    "equal to the number of artifacts and/or creatures you control.\"\nAt the beginning of your first main phase, you may tap five untapped " +
                    "artifacts and/or creatures you control. If you do, transform Thousand Moons Smithy."),
                Card("Barracks of the Thousand", "", "Legendary Artifact Land",
                    "(Transforms from Thousand Moons Smithy.)\n{T}: Add {W}.\nWhenever you cast an artifact or creature spell using mana produced by Barracks of " +
                    "the Thousand, create a white Gnome Soldier artifact creature token with \"This token's power and toughness are each equal to the number of " +
                    "artifacts and/or creatures you control.\"")),
            TestCards.TwoFaced("adventure",
                Card("Thranduil, Sindarin Liege", "{2}{G/U}{G/U}", "Legendary Creature — Elf Noble",
                    "Other Elves you control get +1/+1.\nLandfall — Whenever a land you control enters, create a 1/1 green Elf creature token.", "2", "3"),
                Card("Silvan Rally", "{1}{G/U}{G/U}", "Sorcery — Adventure",
                    "Mill four cards, then put up to two land cards from among them into your hand. (Then exile this card. You may cast the creature later from " +
                    "exile.)")),
            TestCards.TwoFaced("transform",
                Card("Throne of the Grim Captain", "{2}", "Legendary Artifact",
                    "{T}: Mill two cards.\nCraft with a Dinosaur, a Merfolk, a Pirate, and a Vampire {4} ({4}, Exile this artifact, Exile the four from among " +
                    "permanents you control and/or cards in your graveyard: Return this card transformed under its owner's control. Craft only as a sorcery.)"),
                Card("The Grim Captain", "", "Legendary Creature — Skeleton Spirit Pirate",
                    "Menace, trample, lifelink, hexproof\nWhenever The Grim Captain attacks, each opponent sacrifices a nonland permanent of their choice. Then " +
                    "you may put an exiled creature card used to craft The Grim Captain onto the battlefield under your control tapped and attacking.", "7", "7")),
            TestCards.TwoFaced("transform",
                Card("Tithing Blade", "{1}{B}", "Artifact",
                    "When this artifact enters, each opponent sacrifices a creature of their choice.\nCraft with creature {4}{B} ({4}{B}, Exile this artifact, " +
                    "Exile a creature you control or a creature card from your graveyard: Return this card transformed under its owner's control. Craft only as a " +
                    "sorcery.)"),
                Card("Consuming Sepulcher", "", "Artifact",
                    "At the beginning of your upkeep, each opponent loses 1 life and you gain 1 life.")),
            TestCards.TwoFaced("adventure",
                Card("Tlincalli Hunter", "{5}{G}{G}", "Creature — Scorpion Scout",
                    "Trample\nOnce each turn, you may pay {0} rather than pay the mana cost for a creature spell you cast from exile.", "7", "7"),
                Card("Retrieve Prey", "{1}{G}", "Sorcery — Adventure",
                    "Exile target creature card from your graveyard. Until the end of your next turn, you may cast that card. (Then exile this card. You may cast the " +
                    "creature later from exile.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Tony Stark", "{1}{U}", "Legendary Creature — Human Artificer Hero",
                    "{1}, {T}: Look at the top four cards of your library. You may reveal an artifact card from among them and put it into your hand. Put the rest " +
                    "on the bottom of your library in a random order.\n{4}{U}{R}: Transform Tony Stark. Activate only as a sorcery.", "1", "3"),
                Card("The Invincible Iron Man", "{4}{U}{R}", "Legendary Artifact Creature — Human Hero",
                    "Flying, haste\nAt the beginning of combat on your turn, you may put an artifact card from your hand onto the battlefield. If it's an " +
                    "Equipment, attach it to The Invincible Iron Man.", "5", "5")),
            TestCards.TwoFaced("modal_dfc",
                Card("Toralf, God of Fury", "{2}{R}{R}", "Legendary Creature — God",
                    "Trample\nWhenever a creature or planeswalker an opponent controls is dealt excess noncombat damage, Toralf deals damage equal to the excess to " +
                    "any target other than that permanent.", "5", "4"),
                Card("Toralf's Hammer", "{1}{R}", "Legendary Artifact — Equipment",
                    "Equipped creature has \"{1}{R}, {T}, Unattach Toralf's Hammer: It deals 3 damage to any target. Return Toralf's Hammer to its owner's " +
                    "hand.\"\nEquipped creature gets +3/+0 as long as it's legendary.\nEquip {1}{R}")),
            TestCards.TwoFaced("transform",
                Card("Tovolar's Huntmaster", "{4}{G}{G}", "Creature — Human Werewolf",
                    "When this creature enters, create two 2/2 green Wolf creature tokens.\nDaybound (If a player casts no spells during their own turn, it " +
                    "becomes night next turn.)", "6", "6"),
                Card("Tovolar's Packleader", "", "Creature — Werewolf",
                    "Whenever this creature enters or attacks, create two 2/2 green Wolf creature tokens.\n{2}{G}{G}: Another target Wolf or Werewolf you " +
                    "control fights target creature you don't control.\nNightbound (If a player casts at least two spells during their own turn, it becomes day " +
                    "next turn.)", "7", "7")),
            TestCards.TwoFaced("transform",
                Card("Tovolar, Dire Overlord", "{1}{R}{G}", "Legendary Creature — Human Werewolf",
                    "Whenever a Wolf or Werewolf you control deals combat damage to a player, draw a card.\nAt the beginning of your upkeep, if you " +
                    "control three or more Wolves and/or Werewolves, it becomes night. Then transform any number of Human Werewolves you control.\nDaybound", "3", "3"),
                Card("Tovolar, the Midnight Scourge", "", "Legendary Creature — Werewolf",
                    "Whenever a Wolf or Werewolf you control deals combat damage to a player, draw a card.\n{X}{R}{G}: Target Wolf or Werewolf you control " +
                    "gets +X/+0 and gains trample until end of turn.\nNightbound", "4", "4")),
            TestCards.TwoFaced("transform",
                Card("Treasure Map", "{2}", "Artifact",
                    "{1}, {T}: Scry 1. Put a landmark counter on this artifact. Then if there are three or more landmark counters on it, remove those counters, " +
                    "transform this artifact, and create three Treasure tokens. (They're artifacts with \"{T}, Sacrifice this token: Add one mana of any color.\")"),
                Card("Treasure Cove", "", "Land",
                    "(Transforms from Treasure Map.)\n{T}: Add {C}.\n{T}, Sacrifice a Treasure: Draw a card.")),
            TestCards.TwoFaced("transform",
                Card("Trystan, Callous Cultivator", "{2}{G}", "Legendary Creature — Elf Druid",
                    "Deathtouch\nWhenever this creature enters or transforms into Trystan, Callous Cultivator, mill three cards. Then if there is an Elf card in your " +
                    "graveyard, you gain 2 life.\nAt the beginning of your first main phase, you may pay {B}. If you do, transform Trystan.", "3", "4"),
                Card("Trystan, Penitent Culler", "", "Legendary Creature — Elf Warlock",
                    "Deathtouch\nWhenever this creature transforms into Trystan, Penitent Culler, mill three cards, then you may exile an Elf card from your " +
                    "graveyard. If you do, each opponent loses 2 life.\nAt the beginning of your first main phase, you may pay {G}. If you do, transform Trystan.", "3", "4")),
            TestCards.TwoFaced("modal_dfc",
                Card("Turntimber Symbiosis", "{4}{G}{G}{G}", "Sorcery",
                    "Look at the top seven cards of your library. You may put a creature card from among them onto the battlefield. If that card has mana value 3 " +
                    "or less, it enters with three additional +1/+1 counters on it. Put the rest on the bottom of your library in a random order."),
                Card("Turntimber, Serpentine Wood", "", "Land",
                    "As this land enters, you may pay 3 life. If you don't, it enters tapped.\n{T}: Add {G}.")),
            TestCards.TwoFaced("adventure",
                Card("Twice Upon a Time", "{4}{U}{U}", "Sorcery",
                    "Cast this spell only if you control two or more Doctors.\nTake an extra turn after this one. Exile Twice Upon a Time."),
                Card("Unlikely Meeting", "{2}{U}", "Sorcery — Adventure",
                    "Search your library for a Doctor card, reveal it, put it into your hand, then shuffle.")),
            TestCards.TwoFaced("adventure",
                Card("Two-Handed Axe", "{2}{R}", "Artifact — Equipment",
                    "Whenever equipped creature attacks, double its power until end of turn.\nEquip {1}{R}"),
                Card("Sweeping Cleave", "{1}{R}", "Instant — Adventure",
                    "Target creature you control gains double strike until end of turn. (Then exile this card. You may cast the artifact later from exile.)")),
            TestCards.TwoFaced("split",
                Card("Unholy Annex", "{2}{B}", "Enchantment — Room",
                    "At the beginning of your end step, draw a card. If you control a Demon, each opponent loses 2 life and you gain 2 life. Otherwise, you lose " +
                    "2 life.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a locked door to " +
                    "unlock it.)"),
                Card("Ritual Chamber", "{3}{B}{B}", "Enchantment — Room",
                    "When you unlock this door, create a 6/6 black Demon creature token with flying.\n(You may cast either half. That door unlocks on the " +
                    "battlefield. As a sorcery, you may pay the mana cost of a locked door to unlock it.)")),
            TestCards.TwoFaced("transform",
                Card("Unstable Glyphbridge", "{3}{W}{W}", "Artifact",
                    "When this artifact enters, if you cast it, for each player, choose a creature with power 2 or less that player controls. Then destroy " +
                    "all creatures except creatures chosen this way.\nCraft with artifact {3}{W}{W} ({3}{W}{W}, Exile this artifact, Exile another " +
                    "artifact you control or an artifact card from your graveyard: Return this card transformed under its owner's control. Craft only as a " +
                    "sorcery.)"),
                Card("Sandswirl Wanderglyph", "", "Artifact Creature — Golem",
                    "Flying\nWhenever an opponent casts a spell during their turn, they can't attack you or planeswalkers you control this turn.\nEach " +
                    "opponent who attacked you or a planeswalker you control this turn can't cast spells.", "5", "3")),
            TestCards.TwoFaced("transform",
                Card("Urabrask", "{2}{R}{R}", "Legendary Creature — Phyrexian Praetor",
                    "First strike\nWhenever you cast an instant or sorcery spell, Urabrask deals 1 damage to target opponent. Add {R}.\n{R}: Exile Urabrask, then " +
                    "return it to the battlefield transformed under its owner's control. Activate only as a sorcery and only if you've cast three or more instant " +
                    "and/or sorcery spells this turn.", "4", "4"),
                Card("The Great Work", "", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — This Saga deals 3 damage to target opponent and each creature they " +
                    "control.\nII — Create three Treasure tokens.\nIII — Until end of turn, you may cast instant and sorcery spells from any graveyard. If a spell " +
                    "cast this way would be put into a graveyard, exile it instead. Exile this Saga, then return it to the battlefield (front face up).")),
            TestCards.TwoFaced("modal_dfc",
                Card("Valakut Awakening", "{2}{R}", "Instant",
                    "Put any number of cards from your hand on the bottom of your library, then draw that many cards plus one."),
                Card("Valakut Stoneforge", "", "Land",
                    "This land enters tapped.\n{T}: Add {R}.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Valentin, Dean of the Vein", "{B}", "Legendary Creature — Vampire Warlock",
                    "Menace, lifelink\nIf a nontoken creature an opponent controls would die, exile it instead. When you do, you may pay {2}. If you do, " +
                    "create a 1/1 black and green Pest creature token with \"When this token dies, you gain 1 life.\"", "1", "1"),
                Card("Lisette, Dean of the Root", "{2}{G}{G}", "Legendary Creature — Human Druid",
                    "Whenever you gain life, you may pay {1}. If you do, put a +1/+1 counter on each creature you control and those creatures gain trample " +
                    "until end of turn.", "4", "4")),
            TestCards.TwoFaced("modal_dfc",
                Card("Valki, God of Lies", "{1}{B}", "Legendary Creature — God",
                    "When Valki enters, each opponent reveals their hand. For each opponent, exile a creature card they revealed this way until Valki leaves the " +
                    "battlefield.\n{X}: Choose a creature card exiled with Valki with mana value X. Valki becomes a copy of that card.", "2", "1"),
                Card("Tibalt, Cosmic Impostor", "{5}{B}{R}", "Legendary Planeswalker — Tibalt",
                    "As Tibalt enters, you get an emblem with \"You may play cards exiled with Tibalt, Cosmic Impostor, and you may spend mana as though it were mana " +
                    "of any color to cast those spells.\"\n+2: Exile the top card of each player's library.\n−3: Exile target artifact or creature.\n−8: Exile all " +
                    "graveyards. Add {R}{R}{R}.", loyalty: 5)),
            TestCards.TwoFaced("prepare",
                Card("Vastlands Scavenger", "{1}{G}{G}", "Creature — Bear Druid",
                    "Deathtouch\nThis creature enters prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "4", "4"),
                Card("Bind to Life", "{4}{G}", "Instant",
                    "Mill seven cards. Then put a creature card from among them onto the battlefield.")),
            TestCards.TwoFaced("transform",
                Card("Venat, Heart of Hydaelyn", "{1}{W}{W}", "Legendary Creature — Elder Wizard",
                    "Whenever you cast a legendary spell, draw a card. This ability triggers only once each turn.\nHero's Sundering — {7}, {T}: Exile target " +
                    "nonland permanent. Transform Venat. Activate only as a sorcery.", "3", "3"),
                Card("Hydaelyn, the Mothercrystal", "", "Legendary Creature — God",
                    "Indestructible\nBlessing of Light — At the beginning of combat on your turn, put a +1/+1 counter on another target creature you control. Until " +
                    "your next turn, it gains indestructible. If that creature is legendary, draw a card.", "4", "4")),
            TestCards.TwoFaced("adventure",
                Card("Virtue of Courage", "{3}{R}{R}", "Enchantment",
                    "Whenever a source you control deals noncombat damage to an opponent, you may exile that many cards from the top of your library. You may play " +
                    "those cards this turn."),
                Card("Embereth Blaze", "{1}{R}", "Instant — Adventure",
                    "Embereth Blaze deals 2 damage to any target. (Then exile this card. You may cast the enchantment later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Virtue of Knowledge", "{4}{U}", "Enchantment",
                    "If a permanent entering causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time."),
                Card("Vantress Visions", "{1}{U}", "Instant — Adventure",
                    "Copy target activated or triggered ability you control. You may choose new targets for the copy.")),
            TestCards.TwoFaced("adventure",
                Card("Virtue of Loyalty", "{3}{W}{W}", "Enchantment",
                    "At the beginning of your end step, put a +1/+1 counter on each creature you control. Untap those creatures."),
                Card("Ardenvale Fealty", "{1}{W}", "Instant — Adventure",
                    "Create a 2/2 white Knight creature token with vigilance. (Then exile this card. You may cast the enchantment later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Virtue of Persistence", "{5}{B}{B}", "Enchantment",
                    "At the beginning of your upkeep, put target creature card from a graveyard onto the battlefield under your control."),
                Card("Locthwain Scorn", "{1}{B}", "Sorcery — Adventure",
                    "Target creature gets -3/-3 until end of turn. You gain 2 life.")),
            TestCards.TwoFaced("adventure",
                Card("Virtue of Strength", "{5}{G}{G}", "Enchantment",
                    "If you tap a basic land for mana, it produces three times as much of that mana instead."),
                Card("Garenbrig Growth", "{G}", "Sorcery — Adventure",
                    "Return target creature or land card from your graveyard to your hand. (Then exile this card. You may cast the enchantment later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Voldaren Bloodcaster", "{1}{B}", "Creature — Vampire Wizard",
                    "Flying\nWhenever this creature or another nontoken creature you control dies, create a Blood token. (It's an artifact with \"{1}, {T}, Discard " +
                    "a card, Sacrifice this token: Draw a card.\")\nWhenever you create a Blood token, if you control five or more Blood tokens, transform this " +
                    "creature.", "2", "1"),
                Card("Bloodbat Summoner", "", "Creature — Vampire Wizard",
                    "Flying\nAt the beginning of combat on your turn, up to one target Blood token you control becomes a 2/2 black Bat creature with flying and " +
                    "haste in addition to its other types.", "3", "3")),
            TestCards.TwoFaced("transform",
                Card("Vorinclex", "{3}{G}{G}", "Legendary Creature — Phyrexian Praetor",
                    "Reach, trample\nWhen Vorinclex enters, search your library for up to two Forest cards, reveal them, put them into your hand, then " +
                    "shuffle.\n{6}{G}{G}: Exile Vorinclex, then return it to the battlefield transformed under its owner's control. Activate only as a sorcery.", "6", "6"),
                Card("The Grand Evolution", "", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — Mill ten cards. Put up to two creature cards from among the milled " +
                    "cards onto the battlefield.\nII — Distribute seven +1/+1 counters among any number of target creatures you control.\nIII — Until end of turn, " +
                    "creatures you control gain \"{1}: This creature fights target creature you don't control.\" Exile this Saga, then return it to the " +
                    "battlefield (front face up).")),
            TestCards.TwoFaced("split",
                Card("Walk-In Closet", "{2}{G}", "Enchantment — Room",
                    "You may play lands from your graveyard.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana " +
                    "cost of a locked door to unlock it.)"),
                Card("Forgotten Cellar", "{3}{G}{G}", "Enchantment — Room",
                    "When you unlock this door, you may cast spells from your graveyard this turn, and if a card would be put into your graveyard from anywhere " +
                    "this turn, exile it instead.\n(You may cast either half. That door unlocks on the battlefield. As a sorcery, you may pay the mana cost of a " +
                    "locked door to unlock it.)")),
            TestCards.TwoFaced("modal_dfc",
                Card("Wandering Archaic", "{5}", "Creature — Avatar",
                    "Whenever an opponent casts an instant or sorcery spell, they may pay {2}. If they don't, you may copy that spell. You may choose new targets " +
                    "for the copy.", "4", "4"),
                Card("Explore the Vastlands", "{3}", "Sorcery",
                    "Each player looks at the top five cards of their library and may reveal a land card and/or an instant or sorcery card from among them. Each " +
                    "player puts the cards they revealed this way into their hand and the rest on the bottom of their library in a random order. Each player gains " +
                    "3 life.")),
            TestCards.TwoFaced("modal_dfc",
                Card("Waterlogged Teachings", "{3}{U/B}", "Instant",
                    "Search your library for an instant card or a card with flash, reveal it, put it into your hand, then shuffle."),
                Card("Inundated Archive", "", "Land",
                    "This land enters tapped.\n{T}: Add {U} or {B}.")),
            TestCards.TwoFaced("split",
                Card("Wear", "{1}{R}", "Instant",
                    "Destroy target artifact.\nFuse (You may cast one or both halves of this card from your hand.)"),
                Card("Tear", "{W}", "Instant",
                    "Destroy target enchantment.\nFuse (You may cast one or both halves of this card from your hand.)")),
            TestCards.TwoFaced("transform",
                Card("Weaver of Blossoms", "{2}{G}", "Creature — Human Werewolf",
                    "{T}: Add one mana of any color.\nDaybound (If a player casts no spells during their own turn, it becomes night next turn.)", "2", "3"),
                Card("Blossom-Clad Werewolf", "", "Creature — Werewolf",
                    "{T}: Add two mana of any one color.\nNightbound (If a player casts at least two spells during their own turn, it becomes day next turn.)", "3", "4")),
            TestCards.TwoFaced("transform",
                Card("Wedding Announcement", "{2}{W}", "Enchantment",
                    "At the beginning of your end step, put an invitation counter on this enchantment. If you attacked with two or more creatures this turn, draw a " +
                    "card. Otherwise, create a 1/1 white Human creature token. Then if this enchantment has three or more invitation counters on it, transform it."),
                Card("Wedding Festivity", "", "Enchantment",
                    "Creatures you control get +1/+1.")),
            TestCards.TwoFaced("transform",
                Card("Welcome to . . .", "{1}{G}{G}", "Enchantment — Saga",
                    "(As this Saga enters and after your draw step, add a lore counter.)\nI — For each opponent, up to one target noncreature artifact they " +
                    "control becomes a 0/4 Wall artifact creature with defender for as long as you control this Saga.\nII — Create a 3/3 green Dinosaur creature " +
                    "token with trample. It gains haste until end of turn.\nIII — Destroy all Walls. Exile this Saga, then return it to the battlefield " +
                    "transformed under your control."),
                Card("Jurassic Park", "", "Legendary Land",
                    "(Transforms from Welcome to ....)\nEach Dinosaur card in your graveyard has escape. The escape cost is equal to the card's mana cost plus " +
                    "exile three other cards from your graveyard. (You may cast cards from your graveyard for their escape cost.)\n{T}: Add {G} for each Dinosaur " +
                    "you control.")),
            TestCards.TwoFaced("adventure",
                Card("Whirlwing Stormbrood", "{4}{U}", "Creature — Dragon",
                    "Flash\nFlying\nYou may cast sorcery spells and Dragon spells as though they had flash.", "4", "3"),
                Card("Dynamic Soar", "{2}{G}", "Sorcery — Omen",
                    "Put three +1/+1 counters on target creature you control. (Then shuffle this card into its owner's library.)")),
            TestCards.TwoFaced("prepare",
                Card("Woodwork Prodigy", "{2}{R/G}", "Creature — Cat Druid",
                    "At the beginning of your upkeep, if this creature isn't prepared, it becomes prepared. (While it's prepared, you may cast a copy of " +
                    "its spell. Doing so unprepares it.)", "3", "3"),
                Card("Soul Tether", "{2}{R/G}", "Sorcery",
                    "Create a Heartwood token. (It's a red and green artifact with \"{T}: Add {R} or {G}.\")")),
            TestCards.TwoFaced("prepare",
                Card("Yavimaya Bloomsage", "{2}{G}", "Creature — Dryad Druid",
                    "At the beginning of your end step, put a +1/+1 counter on target creature you control. Then if that creature has power 7 or greater, " +
                    "this creature becomes prepared. (While it's prepared, you may cast a copy of its spell. Doing so unprepares it.)", "2", "2"),
                Card("Channel", "{G}{G}", "Sorcery",
                    "Until end of turn, any time you could activate a mana ability, you may pay 1 life. If you do, add {C}.")),
            TestCards.TwoFaced("adventure",
                Card("Young Blue Dragon", "{4}{U}", "Creature — Dragon",
                    "Flying", "3", "3"),
                Card("Sand Augury", "{1}{U}", "Sorcery — Adventure",
                    "Scry 1, then draw a card. (Then exile this card. You may cast the creature later from exile.)")),
            TestCards.TwoFaced("adventure",
                Card("Zanarkand, Ancient Metropolis", "", "Land — Town",
                    "This land enters tapped.\n{T}: Add {G}."),
                Card("Lasting Fayth", "{4}{G}{G}", "Sorcery — Adventure",
                    "Create a 1/1 colorless Hero creature token. Put a +1/+1 counter on it for each land you control. (Then exile this card. You may play the land " +
                    "later from exile.)")),
            TestCards.TwoFaced("transform",
                Card("Zenos yae Galvus", "{3}{B}{B}", "Legendary Creature — Human Noble Warrior",
                    "My First Friend — When Zenos yae Galvus enters, choose a creature an opponent controls. Until end of turn, creatures other than Zenos yae Galvus " +
                    "and the chosen creature get -2/-2.\nWhen the chosen creature leaves the battlefield, transform Zenos yae Galvus.", "4", "4"),
                Card("Shinryu, Transcendent Rival", "", "Legendary Creature — Dragon",
                    "Flying\nAs this creature transforms into Shinryu, choose an opponent.\nBurning Chains — When the chosen player loses the game, you win the game.", "8", "8")),
        }.ToDictionary(c => c.CardFaces[0].Name);

        /// <summary>The names of the front faces.</summary>
        public static IEnumerable<string> Names => ByName.Keys;

        /// <summary>A card by the name of its front face.</summary>
        public static CardDefinition Real(string name) => ByName[name];

        private static CardDefinition Card(string name, string cost, string type, string text, string power = null, string toughness = null, int? loyalty = null, string defense = null)
        {
            var card = RealCards.Card(name, cost, type, text, power, toughness, loyalty);
            card.Defense = defense;
            return card;
        }
    }
}

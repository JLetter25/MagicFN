# Changelog

What each version of ManaFN contains. Up to 0.16.0 it was called MagicFN, newest first.

## How versions work

Versions look like `0.2.0`. The version of the code you have is the first numbered one below.

- **The middle number** goes up when there is something new to play with, such as a screen, a mechanic or a batch of cards.
- **The last number** goes up when a version only fixes things.
- **1.0.0** is for the first version that is finished enough to give to other players.

Changes are first listed under Unreleased. To make a version:

1. Give the Unreleased list a number and a date, and start a new empty Unreleased list above it.
2. Put the same number in `bundleVersion` in `ProjectSettings/ProjectSettings.asset` (in Unity: Project Settings > Player >
   Version) and in `UserAgent` in `Assets/Scripts/Services/ServiceHttp.cs`.

`VersionTests` fails when these three differ, or when the README names another Unity version than the project uses.

## Unreleased

- **A combat that is added to your turn is no longer skipped** (500.8). After Aggravated Assault in your second main phase, the only button was End Turn, and it went past the added combat without asking you to
  attack, as long as you had anything left to play. That was so since version 0.4.0, and for every card that adds a combat after a main phase, such as Relentless Assault or Moraug, Fury of Akoum. Now the button
  says Go to Combat whenever a combat is still to come, End Turn stands above it, and the table says how many combats you have. It also says Go to Combat when a creature only comes as combat begins, such as with
  Helm of the Host.
- When a card asks whether it transforms, such as Dowsing Dagger, the question says what is on the other side. The side panel tells what became of it, also when somebody turns a card face up.
- **You see what an ability does before you use it.** Click a card, and a list opens right beside it instead of at the edge of the screen. Each line has the cost with mana symbols, what it does in the words of the
  card, and what comes of it now, such as how much loyalty is left. Point at a line, and everything it could be aimed at lights up. Abilities that you cannot use now are there as well, with the reason.
- **You see what each option does before you choose it.** Every way to cast a spell, such as kicker, overload or flashback, has its whole price and what is different with it. Modes that cannot be chosen are shown with
  the reason instead of missing. While you choose a target, the table says what will happen to it.
- What keywords mean is a small line below, which goes away with "Explain words" in the settings.
- **Unspent mana is hard to miss.** It is shown right above the buttons, too, and turns yellow when it would be lost if you go on. Mana that can only be spent on some things has a golden ring, with an explanation. The
  mana of your opponents is larger and says that it is mana.
- Rules text in questions has round mana symbols instead of {2}{U}.
- Online play has a new version number (15), so everybody needs the new version to play together.
- **Better arrows for attacks and blocks.** An arrow grows straight out of a socket in the middle of the edge of its card, instead of beginning somewhere beside it, and comes down on its target, where light spreads.
  A block ends in a shield before the attacker, and an attack that is blocked steps back. Arrows to the same target end next to each other in the order of their cards.
- **A play mat in all colors of your deck.** Until you choose a mat, a deck with several colors gets the mats of all of them as one picture, each flowing into the next, and so do the bots. Before, it got only one of its
  colors. Both commanders of a pair count. A mat that you have chosen stays.
- In the lobby there is a gap between Mats & Backs and Settings.
- **Assist** (702.132): another player can help to pay for a spell, such as The Crowd Goes Wild or Game Plan. You choose whom you ask, and they decide how much of the generic mana they pay. All 17 cards with
  it work, also Yume, Chronicler of Valor, who gives assist to your first spell each turn. The game offers it with "Click it to ask another player to help pay for it", and asks only people and no bots.
- **Banding and "bands with other"** (702.22), the last old combat keyword that was missing. While you attack, you are asked who attacks in a band. Whoever blocks one of them blocks all, and you divide the damage of
  what fights your band. About 70 more cards work with it, also those that change blocks after they were made, such as Balduvian Warlord, Sorrow's Path, General Jarkeld, Curtain of Light and Choking Vines, those
  whose effects last until the end of combat, such as Jade Statue and Serene Master, and those that burn out when they are used too often, such as Dragon Whelp.
- **Corrected:**
  - A creature goes on blocking when the attacker that it blocked is gone (509.1g), so it is still a target for what hits a blocking creature.
  - In Thrall to the Pit asks as it resolves whether it was kicked, and sets up the sacrifice only then.
  - Warp works only from your hand (702.185a), and no longer for a commander in the command zone or for the card in exile that was warped before.
  - Offering takes the mana cost of what you sacrifice off everything that the spell costs, also off commander tax (702.48c).
  - Emerge, harmonize and offering say what you pay in the end, let you choose between creatures with the same name, and do not ask twice for the same creature.
  - Melee counts whom you attacked, also when that creature is gone, and not whom a creature attacks that has entered attacking (702.121a).
  - Nothing connives 0 (701.50e), and when several creatures connive at once, you choose which one is next (701.50c). Nobody can blight who has no creature that can get the counters (701.68b), and
    nothing evolves that is no creature (702.100c).
  - Something that makes the first equip ability in your turn free no longer does so in the turns of others.
  - **An ability that names the Equipment, Aura or other permanent which gives it means that one and nothing else** (201.5a). Blazing Torch and Ninja's Kunai deal their damage themselves, Trusty Boomerang comes
    back instead of the creature, and Rakdos Riteknife gets the blood counters. Two permanents with the same name on one creature are no longer mixed up, and copies of the tokens of Gutter Grime and Saproling Burst
    count on the right one.
  - The tokens of Rekindling Phoenix and Deathpact Angel find the card that they return, the Wolf of Sound the Call grows with each card of that name, and Food Fight counts itself.
  - Costs that name one card say so without an article, such as "Sacrifice Blazing Torch", and the game does not ask which one.
  - "Blocks or becomes blocked by a creature" is about the other creature both times (Mirror Shield, Barrow-Blade). When the creature with the Mirror Shield blocked, it destroyed itself.
  - What was paid for a spell and which colors it had is still known after it was countered (608.2h): Ancient Cellarspawn, Tellah, Great Sage, Mana Cannons and others. Toph, Greatest Earthbender knows what was
    paid for her when she has died in response. Narset, Enlightened Exile and Jaws of Defeat look at creatures that are gone as they were on the battlefield.
  - A power below 0 takes away from the total of several creatures (107.1b), such as with Genesis of the Daleks.
  - Counters that can't be removed, such as with Fear of Sleep Paralysis, are neither offered nor moved, and nobody can pay with them. Eventide's Shadow removes all counters at the same time.
  - With two commanders you choose which one Command Beacon, Netherborn Altar and Stinging Study mean. Nobody is asked any more whether a commander that comes out of the command zone goes right back there.
  - Firemane Commando counts what was attacked, also when an attacker has died since, and Roar of Resistance the creatures that attack planeswalkers. Verity Circle looks at how a creature was tapped.
  - Saw in Half copies only what has died, and Kardur, Doomscourge makes creatures attack without goading them. Kaya's emblem leaves out cards that are exiled face down. Mana that Upwelling keeps still comes from
    a Treasure.
  - **What was really lost counts, and not what somebody was meant to lose** (608.2c). Gray Merchant of Asphodel, Exsanguinate, Kokusho, the Evening Star, extort, Debt to the Deathless and others give you
    twice as much life with Bloodletter of Aclazotz, and nothing for a player whose life total cannot change.
  - Life that is paid in the middle of an effect is paid, and not only lost (119.4). So Font of Agonies sees what you pay for Sylvan Library, Killing Wave, Lim-Dûl's Vault, Plague of Vermin and Protection
    Racket.
  - **Counters that are put somewhere at the same time are one event** (603.2c), also when they are of several kinds or come from several creatures with toxic or wither. So All Will Be One deals its
    damage once for all of them, and Generous Patron, Hapatra, Vizier of Poisons, Nest of Scarabs, The Great Goblin and about 35 others trigger once. Call the Spirit Dragons and Vastwood Hydra put all of
    theirs somewhere at the same time.
  - The copies of Renewed Solidarity are created together, so each of them sees the others enter.
  - The mana of Thieving Varmint pays for spells that you don't own. Before, it could not pay for anything. Nightkin Ambusher looks at the protector of a battle that it attacks (508.5), and Mangara, the
    Diplomat still counts attackers that have died since.
  - "If this is the second time this ability has resolved this turn" begins to count again for a permanent that has left and come back (400.7), such as Omnath, Locus of Creation.
  - Eumidian Wastewaker draws no card for a token that is a land. Wheel of Potential asks only players who can draw that many cards (121.3), and the cascade of Bigger on the Inside knows the X of a spell
    that has left the stack.
- **Every official keyword has a test of its own now,** written from the rules and the rulings of its cards. What is left out are only Attractions, and what belongs to other formats.
- 35 more cards work completely: those with fading, such as Parallax Wave and Saproling Burst, Equipment and Auras that name themselves in what they give, such as Shuriken, Spare Dagger, Shifting Shadow,
  Hold for Ransom and Heliod's Punishment, cards that exile a hand face down, such as Bottled Cloister, Ignorant Bliss, Moonring Mirror, Knowledge Vault and Duplicity, and Aegis of the Legion, Savior of Ollenbock,
  Dragonkin Berserker, Frenzied Raider, Steamflogger Boss, Mind Carver, Bride's Gown, Groom's Finery, Precipitous Drop, and Wolverine, Fierce Fighter.

## 0.18.0 - 2026-12-26

- **Play mats and card backs.** Choose them under Mats & Backs, in the main menu, in the lobby and in the settings, also in the middle of a game.
  - Six mats come with the game, one for each color and one for colorless decks, and seven card backs that were drawn for it. Until you choose, you get what fits your commander, and so do the bots.
  - You can add your own pictures (JPEG or PNG). They are made smaller, and what a camera has noted in them, such as the place, is left out.
  - Online, everybody sees everybody's mat and back, also their own pictures. A switch hides the pictures that others have added.
- **Face-down cards show the back of their owner's deck** in place of a gray frame, with their power and toughness on it. Only you see the name of your own ones there, and pointing at one still shows you the card.
- **You call heads or tails yourself, and everybody sees the coin.** Before, the game called for you and told the result only in the log.
  - The coin turns in the middle of the table, between the card that says so and the creature it is for, with who called what and whether the flip was won. The game waits until it can be read.
  - "Won" or "Lost" then appears on the creature, and as long as it matters, the creature says "next damage doubled" or "next damage prevented" (Impulsive Maneuvers). The side panel tells it, too.
  - From your second coin in a turn on, "Heads All Turn" calls the rest of them for you.
  - Nobody calls when a card only asks for heads or tails, such as Mana Clash, or when a card decides the flip, such as Edgar, King of Figaro.
- **Dice are shown in the same way,** with what is added to them and which ones do not count (Pixie Guide, Krark's Thumb for coins).
- **The board of a player who loses stays where it is.** With two players the game ends at once and nothing is cleared away, so you can look at the last board. When others play on, the cards of whoever is
  out turn gray and stay visible to the end. For the rules they are gone, as the official rules want it.
- Online, everybody needs this version: it cannot play with 0.17.0.
- **Stop Hosting is easy to find.** In the lobby it is a red button instead of plain red words, and the main menu has it, too, as long as your game is open. For guests both say Leave Game.
- **About 480 more cards work completely,** nearly all of them seldom played, and with them almost every official keyword that no card could use before:
  - Unleash, tribute, amplify, rampage, provoke, soulshift, ingest, surge, conspire, transfigure, absorb, frenzy, recover, ripple, epic, haunt, aura swap, fortify, fateseal, beam me up, assimilate, and
    landwalk of every kind.
  - Keywords that one card gives to the spells of its controller, such as Anhelo, the Painter, Wort, the Raidmother and Threefold Signal.
  - Cards that search a graveyard, a hand and a library of somebody else, such as Surgical Extraction, Extirpate, Jester's Cap and Haunting Echoes.
  - Spells that can only be cast at a certain moment (506.8), and cards that ask what has happened earlier in the turn: crimes, dilemmas, and creatures that have entered.
  - Kinship, radiance, chroma, grandeur and federation, a spell whose modes an opponent chooses (700.2e), and Riku of Many Paths.
- **A spell can have several extra costs at once** (601.2b), such as kicker and casualty, or miracle and squad. They are chosen one after the other. Only one cost can take the place of the mana cost
  (118.9a). Before, a card that had flashback because of Snapcaster Mage could also be overloaded.
- **Looking at cards** (701.20). You see the cards also when you cannot take any of them. A hand that only you look at, such as with Peek, is no longer shown to everybody, and what is revealed is in the
  log. "You may put a creature card from among them onto the battlefield" is one question and no longer two.
- **Everybody is told which modes were chosen for a spell** (601.2b), such as Boros Charm or Cryptic Command: on the table while it waits to happen, in the side panel and in the log. Before, you
  had to guess what you respond to.
- **Decks with a rulebreaker commander** (903.5e), such as Seluma, Light of Aysen: the menu knows exactly which cards of other colors are allowed. Before, it only warned about them.
- **Corrected:**
  - Power-up abilities work once, and cost less in the turn in which the permanent has entered (702.193). Neither was true for the 40 cards that have one.
  - What a spell needs so that it can be cast does not count the spell itself, such as Swift Reckoning in the graveyard (601.2a).
  - Angels that enter at the same time do not count each other for the counters of Giada, Font of Hope (614.12).
  - "At the beginning of that turn's end step" is about the extra turn, and about no other one (Final Fortune, Last Chance, Alchemist's Gambit).
  - Six Spacecraft whose cards do not explain station, such as U.S.S. Discovery, become creatures. Vehicles with living metal are artifact creatures.
  - "If this isn't a creature, put a counter on it" is about this card (Romulan Bird-of-Prey, Sarcophagus).
  - A card that is face down in exile has no type, so nothing counts it (406.3).
  - Ashiok, Dream Render and Opposition Agent care only about players who search their own library.
  - A cost that is reduced by hybrid mana is reduced by either half of it (118.7e).
  - Whoever leaves the game while they choose targets for a copy gets no copy (800.4b).
- **You can make mana in the middle of paying for something** (601.2g, 605.3a), also with what the game never uses by itself because it costs you something else: Ashnod's Altar, Phyrexian Altar,
  Krark-Clan Ironworks, Spirit Guides, storage lands, Urza, Lord High Artificer and others.
  - What a spell costs stays as it is, whatever you give up for it, as the official rulings say. With three creatures on the battlefield Blasphemous Act costs {5}{R}, and you can still sacrifice them for
    it. The same goes for Ghalta, affinity, and what makes spells dearer.
  - A card that the game cannot pay for says "Click it to make the rest of the mana yourself". An altar offers what would cost more after a sacrifice, and an answer to a spell that needs an altar glows.
  - Only mana that the cost still needs is offered. When there is enough, the game taps your lands for the rest. Cancel takes the spell back, but not what you have given up.
  - It works for Rhystic Study and Mana Leak, too, and for what attacks and blocks cost (Propaganda, Archangel of Tithes), even with one of the creatures that attack or block. Before, whoever could
    only pay in this way was not asked at all.
- **The automatic payment uses more cards:**
  - Cards that make mana without being tapped, or that do something besides, are used when nothing else is enough: Vivi Ornitier, Pentad Prism, Druids' Repository, Grove of the Burnwillows, Yuna,
    Grand Summoner, Energy Refractor, Blood Celebrant and others. Before, you had to use them yourself.
  - Treasures pay for spells and abilities that also need a sacrifice, such as Deadly Dispute, Village Rites and Trading Post, and only the Treasures that are left over. Before, you had to use
    them yourself first. What you cannot do without is not offered as the sacrifice. A creature that is sacrificed anyway is tapped for its mana before that.
- **The page on GitHub is called ManaFN, too.** Old links to it still work. Apps up to version 0.16.0 can no longer update themselves, so download the newest version once by hand if you still have one.
- **What finished cards do was read next to their texts:** those that had no test of their own, and the parts that were written for one card each. That corrected:
  - Kaalia of the Vast, Owlbear Cub and Najeela, the Blade-Blossom let creatures attack whom the card says, also a planeswalker. The tokens of Adeline, Resplendent Cathar, Mirror March and Goblin
    Traprunner come at the same time. One with the Kami triggers once for a creature that is enchanted and modified.
  - Descendants' Path, Zenith Chronicler, Moxite Refinery and Halo Forager did something else than their texts say, or nothing.
  - **Another cost for spells counts wherever you cast them from,** also the graveyard and exile: Rooftop Storm, Dracogenesis, Fist of Suns, Jodah, Archmage Eternal, Leyline of Mutation, As Foretold,
    Aluren, Nissa, Worldsoul Speaker and World War Hulk.
  - **"This turn" is about the permanent that is there now** (400.7). After it left and came back, it has not attacked, dealt damage or crewed anything yet, such as with Moraug, Fury of Akoum, Angel of
    Destiny, Steel Hellkite, Port Razer, Wave of Rats and Golden Argosy. A card with mayhem that has died was not discarded since.
  - Thousand-Year Storm counts the instant side of a card that is a creature now, and Smuggler's Share a land that has left again.
  - Deep Gnome Terramancer no longer triggers when an opponent plays a land. Subterranean Schooner finds every creature that crewed it this turn.
  - Counters that move from or onto several creatures all move at once (Forgotten Ancient, Slippery Bogbonder, Goldberry, River-Daughter, Scrounging Bandar), and you can stop at any time.
  - What happens for each coin, die or vote happens at once (608.2f), as do the damage of Yusri, Fortune's Flame and the cards that Smuggler's Surprise puts into your hand.
  - Hellrider, Raid Bombardment, Mage Slayer, Myr Battlesphere and others hurt nobody when a battle is attacked. Kazuul, Tyrant of the Cliffs also protects your battles.
  - An exchange of a life total does not happen when a player can't gain or lose what it takes (119.7, 119.8).
  - Agitator Ant and Promise of Loyalty let each player put their own counters, for cards such as Vorinclex, Monstrous Raider. Tempt with Discovery asks only players who can search.
  - **What returns or is created "with a counter on it" has the counter from the start** (122.6a), as with undying, persist, Neoform, Aberrant Return, Ghost Vacuum and about 65 more cards. So Mentor of
    the Meek and Elemental Bond see the power that it really has, and Hardened Scales counts once for all counters that it enters with.
  - Cosima, God of the Voyage gains its ability in exile, and comes back. Before, it stayed there forever.
  - Terastodon gives an Elephant only for what really went into a graveyard. Braids, Arisen Nightmare and Wild Magic Surge know kindred as a card type.
  - **Krark's Thumb lets you choose which coin counts** (705.3), when all results are known. Nobody wins or loses a flip that only asks for heads or tails (705.2), and Edgar, King of Figaro wins all coins
    that are flipped at the same time.
  - Auras and Equipment that enter attached to something enter together, and an Aura that can't be there stays where it is (303.4i): Unfinished Business, Retether, Flickerform and Arna Kennerüd, Skycaptain.
  - What happens to several cards, tokens or players happens at once for Mardu Siegebreaker, Shredder, Shadow Master, Echoing Assault, Cybership, Inventory Management, Whirlwind Denial and Hex Parasite.
  - Oona, Queen of the Fae makes a Faerie for each card that really has the color, Danse Macabre returns only creature cards, This Is How It Ends also takes a token as the other creature, and Kozilek's
    Return stays where it is after it has left the graveyard. Players who can't gain or lose life exchange nothing with Profane Transfusion, and pay nothing for Plague of Vermin.
  - **Whoever puts a card onto the battlefield controls it,** unless its text says "under its owner's control" (110.2a). That was wrong when you had borrowed a card, such as Tom, Bert, and William,
    Risen Reef or a Saga that exiles itself. Nicol Bolas, the Ravager and others go back to their owner with their other side up, and a card without another side stays in exile (712.11a).
  - **What one instruction creates comes at the same time** (111.2): the tokens of encore, myriad and Furygale Flocking, and the Roles of Asinine Antics and Twisted Sewer-Witch. So Peregrin Took adds
    one Food for all of them, and nobody is asked whom that Food attacks. A token with devour enters with its counters (Dragon Broodmother).
  - A battle is no planeswalker of its protector for cards that say who can be attacked, such as Pramikon, Sky Rampart, Xantcha, Sleeper Agent, Illusionist's Gambit and The Second Doctor. The roll of
    Chaos Dragon counts for one combat, and not for the whole turn.
  - What you play in the middle of an effect can be any side of a card: a land on its back (hideaway, Gix, Yawgmoth Praetor), a prototype, or both halves of a split card with fuse. Powerbalance compares
    the spells and not the cards, and Spelltwine has to cast its copies if it can.
  - Oblivion Sower no longer takes face-down cards. Valakut Exploration counts what really reached a graveyard. G'raha Tia, Scion Reborn also makes a Hero when you pay 0 life. Gluntch, the Bestower
    and blight let the right player put the counters. Yusri, Fortune's Flame draws all its cards at once.
  - **When several players choose, the active player begins** and the others follow in turn order (101.4), whoever controls the spell.
  - Winds of Abandon lets a player search once for all of the lands. The tokens of Curse of the Swine, Rampage of the Clans and Chaos Mutation come at the same time.
  - Sylvan Library and Vivien, Champion of the Wilds let you put cards back in any order. Gryff's Boon and Smoke Shroud return attached, so nobody is asked first what they enchant. Nine-Lives
    Familiar comes back to whoever had borrowed it. Necrodominance lets you pay for more cards than your library has.
  - Archfiend of Depravity lets a player keep fewer than two creatures, as "up to two" says.
  - **"Noncombat damage" is not combat damage any more:** Niv-Mizzet, Visionary, Chandra's Incinerator, Virtue of Courage and Fear of Burning Alive also triggered for creatures that attacked.
  - **Final Fortune, Last Chance, Warrior's Oath and Chance for Glory end the game only in the extra turn that they gave you** (500.7), and not when that turn is skipped (Stranglehold) or ends early
    (Sundial of the Infinite). Savor the Moment skips the untap step of its own extra turn.
  - **Creatures that you have had since your turn began can attack, also when your untap step was skipped** (302.6), such as with Stasis. Echo asks for its cost then, too.
  - **Damage belongs to whoever controlled its source as it was dealt,** also when the source is gone by now (113.7a): Phyrexian Obliterator, Archfiend of Spite, Shelob, Child of Ungoliant and Elesh Norn.
    What Olivia's Attendants and others say about their own damage needs them to be there.
  - A creature that has left and come back has dealt no damage and blocked nothing yet (400.7), for Predator Ooze, Wolverine, Best There Is, Markov Enforcer, Tinder Wall and Barrow-Blade.
  - "Those creatures" and "that many" after an attack are the ones that attacked, and not what has come or gone since: Champions from Beyond, Frontier Warmonger, Zurzoth, Chaos Rider, Varina, Lich Queen and
    Rabble Rousing. Jin Sakai looks for other creatures that attack the same player.
  - **Spells with a side of their own count as that side:** Glamdring casts Stomp when 2 damage was dealt, although Bonecrusher Giant costs 3, and In Search of Greatness, Lady Octopus and Buster Sword do the same.
    Amped Raptor and Bismuth Mindrender say how much energy or life each side costs.
  - **More creatures than necessary can crew a Vehicle or saddle a Mount** (702.122a), also those without power. The game asks about that when something looks at them, such as Luxurious Locomotive, Golden
    Argosy, Mighty Servant of Leuk-o, Calamity, Galloping Inferno or Gran-Gran. Before, it stopped as soon as there was enough power.
  - Green Slime also counters an ability whose artifact was sacrificed for it, whatever it looked like last (113.7a), and Scourge of the Throne attacks again when it is gone before its ability resolves (608.2h).
  - What Legion Loyalist says about blocks also counts for creatures that come later in the turn (611.2c), the price of Champions of Minas Tirith is for one combat, and Shiko and Narset, Unified copies only
    spells that target a permanent or a player. Aurora Phoenix also sees cascade that another card has given.
- **Questions and buttons say more.** They name what was chosen ("Return Grizzly Bears to your hand?"), what each way to cast a spell costs, and how much mana an ability gives now. "Activate only ..." on a
  card is the reason when its ability cannot be used.
  - When you look at the top card of your library, one question shows the card and names everything that can happen to it: "Forest is on top of your library", with "Put it onto the battlefield tapped"
    and "Put it into your hand". Before, Risen Reef only asked "Use it?", Gathering Stone and others asked twice, and Explorer's Scope and Raiders' Karve did not show a card that stays there.
  - Questions about "it", "that spell" or "that many" name it in about 190 cards: "Copy Lightning Bolt?", "Draw 3 cards?" and "Have Cub fight Grothama, All-Devouring?". The answers name the side of a card that
    is cast, such as "Cast Stomp".

## 0.17.0 - 2026-12-26

- **The game is called ManaFN now,** with a logo of its own: a crown of three crystals. It was MagicFN before.
  - An app from before updates itself as usual, and keeps your decks and settings. Its file is still called MagicFN on your computer, so that shortcuts go on working. On a Mac you can rename it in the Finder.
- **Cards, arrows and magic in three dimensions.** What lies on the table looks as before, and what moves has height now:
  - Cards are lifted, lean into their flight, cast a shadow, and turn over when they come from a library or a hidden hand. Attackers draw back and then hit their target together with what is attached to them, and what is hit gives way.
  - Arrows are solid, rise over the table, and light runs along them to their target.
  - Spells arrive in a circle of light in their color. Damage flies as a bolt with a trail and bursts. Creatures that die, are exiled or countered, large creatures, tokens, counters and life each have
    their own look, and a board wipe or a player who is out shakes the table a little.
  - Nothing takes longer than before: the game waits only for the cards, as always, and never for the light. Lands and abilities stay quiet. A slow computer gets fewer sparks by itself.
  - "Special effects" in the settings turns off the light, the sparks and the shaking. "Animations" still turns off everything.
- **The battlefield is easier to read,** as Javon's friends wished:
  - A damaged creature shows the toughness that it has left: a 4/4 with 1 damage is a red 4/3 until the turn ends.
  - Abilities have symbols on the card, with a golden edge when another card gives them. The large card at the side says their names. They are drawn for this game, because Wizards of the Coast does not
    allow its own symbols.
  - Artifacts and enchantments have a place of their own: next to your lands, and beside the creatures of an opponent.
  - Tokens that are the same share a place with their number on it, as lands did before. When you attack or block, each click takes one of them.
  - Auras and Equipment lie partly under the card that they are attached to, also on lands and on the cards of another player.
  - Mana that is not spent yet is shown as colored circles next to the player's name.
- **Choose the monitor** in Settings > Display, when there is more than one. The game goes there right away, in full screen or in a window, and also when it starts.
- **Scry, surveil and other looks at hidden cards show the cards themselves,** not only their names. All of them lie next to each other, with what you have decided about each. Cards that you
  see but may not take are there too, a little darker. A card whose picture is still loading shows its text.
- **Stats.** When a turn ends, one line below the name of the next player says what was done in it, such as cards drawn, creatures cast, tokens made, and damage. The game does not wait for it, and
  the line stays in the side panel. **S** shows the numbers of this turn, the last turn and the whole game for each player, and so does the end of a game.
- Online games of this version cannot be played together with 0.15.0 and 0.16.0, because guests are sent the new pictures and numbers.
- **Automatic payment finds every way to pay, and loses as little as possible.** It knows what Signets, filter lands, Cabal Coffers, Cascading Cataracts and others can make together, and what
  they no longer count when something was sacrificed for them. A Treasure, a counter, energy or life is only used when nothing else is enough, and so is an artifact that stays tapped, such as Mana Vault.
  - It leaves enough for as many of the other cards in your hand as it can.
  - What you choose for convoke, improvise and delve is always used. Before, the game sometimes tapped lands instead.
  - Spells get the mana that they do more with: as many colors as possible for converge and sunburst, three mana of one color for adamant, {B}{R} for Mythos of Snapdax, and that of Cavern of Souls,
    Path of Ancestry or Pyromancer's Goggles when it helps them.
  - It never kills you. The damage of City of Brass, Manabarbs and Burning Earth counts, also when something doubles or triples it.
- **Other cards change what mana abilities cost** (605.3, 601.2f), such as Training Grounds, Heartstone, Blossoming Tortoise, Forensic Gadgeteer, Tezzeret, Betrayer of Flesh for the first ability of
  an artifact in a turn, and K'rrik for {B}. The buttons show the price and the mana as they are now, such as "Tap Cabal Coffers for {B} x 4 (pay {1})".
- **What a spell costs is certain before the mana is made for it** (601.2f), so a Treasure that makes it cheaper can still be sacrificed for it.
- Cascading Cataracts asks for one color after the other. Before, it had 126 buttons.
- The game stays fast with many lands and artifacts and a full hand.
- **Creatures that have to attack or block do as much of it as the rules ask for, all of them together** (508.1d, 509.1c). When only two creatures can attack somebody (Crawlspace), two of your
  goaded creatures have to, and you choose which. Before, none had to. What has to attack goes before what only wants to, also with Silent Arbiter, Dueling Grounds, The Eternal Wanderer and
  Master of Cruelties, and a creature that can't attack alone takes another one along. The same goes for blocks: with several "must be blocked" attackers, menace, and creatures that block two.
- **The limit of creatures that can block counts for each player alone** (802.4b), so a block of another player no longer takes the only place away.
- The game says why an attack or block is not enough: "Goaded Bear has to attack Anna instead of Elf, because it is goaded."
- A creature with Lure no longer makes the game stop for a minute when there are 30 creatures that can block.
- **Phasing works as the rules say** (502.1, 702.26). Permanents with phasing leave and come back in each untap step of their controller, with their Auras and Equipment, and they come back
  properly when somebody else had them or a player has left. The side panel tells it. 13 more cards work with it, such as Breezekeeper, Teferi's Imp, Taniwha and Warping Wurm.
- **Somebody else chooses for a player who has left the game** (800.4g), such as the piles of Fact or Fiction. Before, the game took the last answer. Votes of players who have left no longer
  count, and a battle whose protector has left gets another one (310.11).
- **You can look again at cards that you were shown before they were hidden** (406.3), such as with Hideaway, and a card says what it hides and what it has exiled. When a player leaves and at the
  end of the game, face-down cards are shown to everybody (708.9).
- **Loot, the Pathfinder, Yurlok of Scorch Thrash and Empowered Autogenerator make their mana at once,** so nobody can respond to it (605.3b).
- **Nobody can choose to draw more cards than they can** (121.2b, 121.3), such as with Narset, Parter of Veils on the table.
- **Attackers with trample that share a blocker have to give it lethal damage only together** (510.1e).
- The game no longer hangs when somebody pays with thousands of mana, and no longer fails when a player's time runs out while they divide combat damage by hand.
- **Often played cards together, and every part of a card that nothing had ever used:** 182 tests ask what judges are often asked about popular cards that meet, and play famous
  combos. For another 335 tests, every ability, amount and condition of the 10,500 most played cards was checked for whether a test or a game had ever used it. That corrected:
  - Reanimate, Phyrexian Delver, Death and Sister Hospitaller count the mana value that the card had in the graveyard, also when it could not enter. Cleric Class counts the toughness of the
    creature that is on the battlefield.
  - Laboratory Maniac, Jace, Wielder of Mysteries and Out of the Tombs work as well when the library runs out in the middle of a draw.
  - Veil of Summer protects you from blue and from black spells that are already on the stack.
  - Creatures that are cast from the graveyard with Underworld Breach, The Master of Keys or Jurassic Park have escaped (702.138c), so Uro and Kroxa stay.
  - A card that was cast as an Adventure can be played from exile by whoever has cast it (716.3d), and only by them. That counts for lands with an Adventure, too.
  - Harsh Mentor, Rings of Brighthearth and Locus of Enlightenment leave mana abilities alone.
  - Echoes of Eternity also doubles the abilities of colorless spells, such as "when you cast this spell". With Gandalf the White, what leaves the battlefield counts twice and no longer
    three times.
  - How many targets there are is decided once (608.2b). Ureni, the Song Unending had none, and did nothing.
  - "When you do, if ..." asks its condition for everything that follows (Earthbender Ascension, Ajani, Nacatl Avenger). Currency Converter no longer makes a Rogue for a land.
  - Cards that Green Sun's Twilight and Empty the Laboratory put onto the battlefield enter as usual, with their counters, and tapped if they say so.
  - "That player", "it" and "those cards" are the right ones for Dalek Drone, Brainstealer Dragon, Mirrorshell Crab, Sage of Hours, Beifong's Bounty Hunters and Polluted Cistern.
  - Skrelv's Hive and Necrogen Rotpriest find creatures with toxic, Bothersome Quasit stops goaded creatures from blocking, and The Grim Captain's Locker gives escape to the cards in
    your graveyard. All of that did nothing before.
  - Questions, answers, emblems and the log name the card instead of "~".
- **Words on cards can change** (612). Mind Bend, Magical Hack, Sleight of Mind, Artificial Evolution, Glamerdye and others exchange a color, a basic land type or a creature type everywhere on a
  card, and Exchange of Words exchanges two texts. Volrath's Shapeshifter has the full text of the top card of your graveyard, and a creature with Spy Kit has the names of all nonlegendary creatures.
- **"When" waits for everything that a card can ask with "if"** (603.8), such as Last Laugh, Hidden Predators and Opal Avenger.
- **Creatures that can attack only some players** (508.1c), such as Dandân, Goblin Goon and Crown-Hunter Hireling.
- **What can't happen is no way to pay** (614.17). While your opponents can't gain life, nobody can cast Invigorate by letting one gain life.
- **Tokens without a name of their own are called after their type and "Token"** (111.4), so a creature card named Elf no longer has the same name as an Elf token.
- The sectors of Space Beleren (702.158), counters that a permanent can only have so many of (Rasputin Dreamweaver), several creatures that deal damage together (Allies at Last), all others with
  the same name (Declaration in Stone), any number of counters as a cost (Geistflame Reservoir), and "your team", which is you alone (102.4).
- 122 more cards are Full with these rules. Nearly all of them are seldom played.
- The game stays fast when somebody uses a free ability hundreds of times (Opal Acrolith).

## 0.16.0 - 2026-12-26

- **All but one of the 10,500 most played cards are Full now** (10,426 before). What is left is _____ Goblin, which needs a sheet of stickers.
- **Mechanics that single cards need,** for cards among the 3,501st to 7,000th most played, each with tests from its official text and rulings:
  - Tokens that you may turn into other tokens: Jinnie Fay, Esix, Moonlit Meditation, Mirrormind Crown, Draconic Visitor. That counts for tokens that come with something else, too,
    such as the Zombies of Kalitas, and Divine Visitation makes Angels of what Treasures have become.
  - Daybreak Coronet, Unable to Scream, Abstruse Appropriation, Monastery Siege, Pyre of Heroes, Shelob, Sorceress's Schemes, Season of Loss, Season of the Bold, Magus
    Sisters, Terra, Magical Adept, Cybership and Gilgamesh work completely.
  - What is chosen as a card enters, transforms, is attached or is turned face up, and what permanents become: Sower of Discord, Greymond, Mariposa Military Base,
    Neverwinter Hydra, Sin, Unending Cataclysm, Zenos, Psychic Paper, Thran Portal, Gift of Doom, Crucible of the Spirit Dragon, New Blood, Bloatfly Swarm, Khârn, The
    Irencrag, Gemcutter Buccaneer, Secret Arcade, Squandered Resources, Tyvar the Bellicose and Ninja Teen work completely.
  - Cards that are cast from unusual places: Share the Spoils, Fblthp, Lost on the Range, Maralen, Havengul Lich, Tarrian's Journal, Gale, Surge to Victory, Triple Triad,
    The Omenkeel and Emrakul, the Exigent Doom work completely.
  - Chainer, Nightmare Adept and Court of Locthwain let you cast one spell each time, and not any number. Cait Sith and Tavern Brawler count the exiled card.
  - "A spell with mana value 3 or less" looks at the half or side that is cast. "If that spell would be put into a graveyard, exile it instead" no longer exiles a spell that
    goes back to a hand. Suspending follows the times and the rules for casting, and split second does not stop foretelling, plotting and suspending.
  - Turning a card face up, foretell, plot, suspend, unlocking a door and a companion are no abilities: neither discounts nor mana for abilities count for them any more.
  - Mana for "abilities of Dragons" only counts for permanents, and mana for "abilities of Dragon sources" also for cards elsewhere (Crucible of the Spirit Dragon).
  - A card with sneak that you may play from exile can also be cast with sneak.
  - "Mana of any type" pays for colorless symbols, and "mana of any color" does not. Chromatic Orrery and its like also count for abilities and other payments.
  - What a spell costs more or less for its targets only counts players and what is on the battlefield (Killian).
  - Spells and abilities that change hands or are copied: Valki and Tibalt, Chef's Kiss, Sudden Substitution, Aboleth Spawn, Stensian Sanguinist, Guff Rewrites History,
    Entreat the Angels, Jade Orb of Dragonkind and Sunken Palace work completely.
  - Whoever takes a spell has not cast it. The One Ring, Approach of the Second Sun, Apex of Power, storm and rebound ask who has. A copy was not cast either (Unbreakable Formation).
  - "Choose new targets": only a new target becomes a target again, for ward and the like, and two targets can change places.
  - A copy of a split card or an adventure that has already left the stack has the side that was cast.
  - Mana that gives something to a spell also pays for abilities and for "unless you pay" (Path of Ancestry, Hall of the Bandit Lord).
  - Miracle and foretell costs that other cards give may have an {X}, and what makes them cheaper also counts for it (Aminatou, Dream Devourer).
  - A token that leaves the battlefield is never found among cards, and a commander that is shuffled into a library is not on top of it.
  - Only the Role of a card is attached, and not a Food that is created with it (Peregrin Took).
  - Cards with a rule of their own: The Master, Multiplied, Mystic Reflection, Senu, The Deck of Many Things, Burning-Rune Demon, Sokrates, Intuition, Mechtitan Core, Faerie
    Artisans, Omnath, Locus of All, Comet, Territorial Hellkite, Hofri Ghostforge, Tranquil Frillback, Avatar Aang and The Rise of Sozin work completely.
  - Abilities can trigger when you waterbend, earthbend, firebend or airbend.
  - "Costs {W}{U}{B}{R}{G} less" and the like also take off commander tax and {X}, where the cost does not have that color. A symbol such as {W/U} or {2/W} is taken off by
    its best half (Morophon), and K'rrik and the Defilers let you pay life for the half of their color.
  - A goaded creature attacks a player if it can, and not a planeswalker or a battle. When several effects say whom a creature has to attack, it does as much of it as possible. One
    that can attack nothing but a planeswalker has to do that, and when only one creature may attack, it is one that has to.
  - "Attacks this combat if able" is over with that combat, also when there is another one in the same turn.
  - When you cannot be made to sacrifice anything (Sigarda, Tamiyo), nobody offers it to you any more, such as for Desecration Demon. What can't be sacrificed gives no mana
    that way (Assault Suit), and a Saga that can't be sacrificed stays.
  - Bots do not exile valuable permanents to pay for an ability.
- **Milled, discarded, destroyed and sacrificed cards count wherever they go,** such as into exile because of Rest in Peace or Dauthi Voidwalker:
  - "A land card milled this way", "if you discarded a creature card this way" and the like find the card in exile, too, but not in a library or a hand. Before, they only looked in
    the graveyard.
  - "Exile that card from your graveyard" (Necropotence, Containment Construct, Tinybones, Bag of Holding) leaves a card alone that never went there.
  - A card with madness that you do not cast is still the discarded card for Necropotence, Conspiracy Theorist and others.
  - Tablet of Discovery lets you play the milled card. Before, it let you play the Tablet.
- **Extra mana counts everywhere:**
  - "One mana of any type that land produced" (Mirari's Wake, Kinnan, Vorinclex, Mana Flare) asks you when a land makes several types, and "one mana of any color" (Fertile
    Ground, Dawn's Reflection, Regal Behemoth) always does. When the game pays for you, it counts this mana and chooses what the cost needs.
  - Abilities with an X are changed by other cards too, such as those of storage lands by Nyxbloom Ancient.
  - "Tapped for mana" only counts abilities with a tap symbol, and not Lion's Eye Diamond. A creature that is sacrificed for the mana adds nothing to it.
  - The damage of Overabundance and Barbflare Gremlin, and the mana of Groundchuck & Dirtbag, come at once and not on the stack.
  - When several cards change the mana of a land (Damping Sphere, Contamination, Mana Reflection), you get the order that gives the most.
  - Fellwar Stone, Reflecting Pool and their like see what the lands would make right now, also with Contamination.
  - Roaming Throne doubles these abilities, too.
- **Cards that look for others outside the game** do everything else that they say, such as Karn, the Great Creator and Mastermind's Acquisition. The official rules give a
  Commander game no cards outside the game, so they find none there. The deck check says so for every such card.
- **Opening a deck takes about a sixth of the time.** Reading the texts of its cards stopped the app for one to two seconds, and now for a few tenths of one. Every card is read exactly as before.
- With Gaddock Teeg in the game, a card without a mana cost, such as Ancestral Vision, no longer causes an error.
- A spell stays on the stack while its controller decides where it goes instead of the graveyard, such as with buyback and rebound. Before, it was nowhere to be seen for that moment.
- Nobody is asked any more whether to create a copy of something that is the same as what is created anyway (two Moonlit Meditations on one permanent).
- **An ability that moves a card to or from a library is no mana ability any more,** as in the rules of 2026: Millikin, Deranged Assistant, Chromatic Sphere and Selvala, Explorer
  Returned use the stack, and cannot be used while something is paid.
- **Rules that were missing or shortened are now as they are in the official rules:**
  - Exert and enlist are chosen while you declare attackers, and nobody can respond in between (Glorybringer, Combat Celebrant).
  - You can divide the combat damage of a creature as you like with "Divide It Yourself", also with trample over one blocker.
  - Copies have everything of what they copy. A token copy of a double-faced card can also transform when it is a copy "except ...", a copy of a flip card can flip,
    and a copy of a Room starts with both doors locked. A copy is shown with the picture of what it copies.
  - A split card has both names, all colors and types, and the whole mana cost, except while it is a spell. So Roaring Furnace // Steaming Sauna is also a blue card for Force of Will. Only the
    half that you cast counts for what casting it costs and whether it is allowed.
  - Cards without a name, such as face-down creatures and Rooms with two locked doors, have the same name as nothing else, and each half or side of a card can be named.
  - The owner chooses the order of cards that go on top or on the bottom of a library together (Impulse, Terminus, scry), and in a graveyard when a card looks at it (Shallow
    Grave). The game puts them on the bottom of a large library in any order unless you stop at every step (E).
  - The legend rule happens at the same moment as other deaths, so a creature that dies then still sees the other legend leave.
  - When several players search, scry, get tokens or counters, or pay life for something, all of them choose first (Scheming Symmetry, Orzhov Advokist, Killing Wave, Kozilek).
  - When several effects change the same thing, the player it happens to chooses between them: the Zombie of Kalitas or the void counter of Dauthi Voidwalker, buyback or rebound, Progenitus into the library
    or into exile, which of two Umbras is destroyed, regeneration or an Umbra. You are only asked when more than one answer can be good for you. Rest in Peace no longer takes the extra turn of
    Ugin's Nexus away, and Feather, the Redeemed also returns a spell that was cast with flashback.
  - Numbers are worked out in the best order: Xorn adds a Treasure before Academy Manufactor makes one of each, and Vorinclex of an opponent halves your counters when that costs the least.
  - Cards that go to a hand or library together with a commander wait until its owner has decided, and then all of them leave at the same moment (Evacuation). That also works when the commander is
    countered (Remand), drawn, or shuffled into the library (Chaos Warp).
  - When damage is about to be dealt, whoever would be dealt it decides what happens to it when that can matter: which of two Palisade Giants takes it, whether Vigor turns it into counters before
    Furnace of Rath doubles it, or which attackers a shield against "the next 3 damage" stops. One answer counts for all attackers when the effect is about all of the damage.
  - Damage can be redirected or prevented for a while in every way that the rules know: the next damage, the next time, a source of your choice, damage from sources of a color or type, and
    what else happens for the damage that was prevented. 94 more cards that are seldom played work because of that, such as Captain's Maneuver, Harm's Way and General's Regalia. When you
    choose the source of the damage, what is most likely to hurt you comes first.
  - "The damage can't be prevented" also works as a part of a spell (Combust, Banefire, Demonfire, Urza's Rage).
  - Gatta and Luzzu prevents only the damage to the creature that you choose. Before, it prevented all damage to everybody.
  - Dredge mills, and so does the cost of Millikin, so "whenever you mill" and Bruvac count for them.
  - What Banisher Priest and similar cards have exiled is back at once when they die of damage, before anybody can do anything.
  - What you put on top of your library with Library of Leng is not named in the log, and does not count as a discarded creature or land card.
  - Life, counters and power stop at 100 million, so that endless doubling no longer makes them negative.
  - Opposition Agent, Aven Mindcensor and Leonin Arbiter count for every card that searches a library, such as Doomsday, Intuition and Long-Term Plans.
  - Tokens of several kinds enter together (Wurmcoil Engine, Farmer Cotton). What an effect says about its tokens, such as tapped or with counters, also counts for tokens that
    Chatterfang or Peregrin Took add. Two Academy Manufactors make three of each. An Incubator enters with its counters, so Doubling Season counts for them.
  - Tempt with Reflections copies the target for everybody, and no longer the token that you got first.
- **Bots no longer aim something harmful at their own side** just because nobody else is left: Inferno Titan leaves its third target out, and Murder stays in the hand.
- **When you choose a card, the question tells what for,** such as "Return a land you control to its owner's hand. Choose a land you control." for Simic Growth Chamber.
- **Finished cards ranked 8,201 to 9,300 were compared with their official rulings,** and what did not match is fixed:
  - **Everybody decides before anything happens.** When several players choose, such as for Torment of Hailfire, Painful Quandary, Pox Plague, Rottenmouth Viper or Tempt with
    Discovery, they choose in turn order, and then all of it happens at the same time. Creatures that several players sacrifice see each other die, and lands that several
    players search for enter together. Before, each player was finished before the next one chose.
  - "At the beginning of your second main phase" (survival, Estinien, Ninja Pizza) and "after this main phase, there is an additional combat phase" (Relentless Assault, Seize the Day,
    Full Throttle) count the main phases of the turn. Before, they also worked in the first or in no main phase at all.
  - A copy of a spell for each creature has only that creature as its target, and none is made where that is not allowed (Zada, Mirrorwing Dragon, Ivy, Frontline Heroism). The additional copy
    of Twinning Staff may get new targets.
  - Effects of a player who has left the game last until their next turn would have begun.
  - What a permanent says about itself counts as it enters (Mowu, Loyal Companion), and exploit sees the creature that is sacrificed for it (Colonel Autumn).
  - "If it is tapped", "if it is equipped" and counters are remembered as they were when the card has left (Cynical Loner, Anthropological Mission, Plasma Caster).
  - A Mount remembers who saddled it when it has left (Fortune, Loyal Steed).
  - Flashback for "each card in your graveyard" is only for the cards that are there at that time (Past in Flames, Will of the Jeskai).
  - Matter Reshaper and Fecund Greenshell put the card into your hand also when you do not want it on the battlefield.
  - Mana abilities count for "whenever you activate an ability" (Elrond, Avalanche of Sector 7, Neerdiv), unless the card leaves them out.
  - An alternative cost of exiling a card with mana value X works (Disrupting Shoal), and so does an exiled card that is face down for Pull from Eternity: it is no target.
  - Two Yurloks do not add up. Confounding Conundrum looks at each land that enters. Wayta makes a spell cheaper that targets two of your creatures.
  - Breeches chooses its targets after the flip. "That card" after a target is the card that was moved (Yuna's Whistle, Cait Sith). Adaptive Training Post copies the right spell.
  - "Creatures that player controls can't block" also counts for creatures that come later (Headliner Scarlett).
  - An enduring story begins before the game looks at what triggers, so Bifur triggers twice when the story begins with Bifur.
  - What reduces generic mana also counts for {2/W} and similar symbols (Reaper King). A card without a mana cost no longer causes an error with Ethereal Valkyrie or Namor.
  - A card with madness that you discarded and did not cast counts as discarded this turn (Shadow of the Grave).
  - A spell or ability with X in its target is only offered when some X that you can pay fits (Lazav, the Multifarious).
  - A permanent that becomes a copy again can use the abilities again that work once each turn (Lazav, Likeness Looter).
  - A spell is no target for itself when it gets new targets (Redirect). Hexproof from abilities does not stop a spell that resolves (Volatile Stormdrake), and "can't be the
    targets of blue spells" does stop one that is on the stack already (Autumn's Veil).
  - Skullbriar has its counters in every zone and loses them together with its abilities. Myth Unbound helps everybody who casts your commander.
- **Finished cards ranked 9,301 to 10,500 were compared with their official rulings,** and with that those of all 10,500 most played cards. What did not match is fixed:
  - A creature that has to attack also attacks a planeswalker when nothing else is possible. Attacks have to do as much as possible of what creatures are told, so a goaded creature
    attacks somebody else than the player who goaded it if it can (Spinneret, Furygale Flocking).
  - Counters are only moved when the other permanent can get them and the first one can lose them (Nesting Grounds, The Ozolith, Costume Closet).
  - "The damage dealt this way" is what was really dealt, after everything that adds to it or prevents it (Corrupt, Rite of Consumption, Creeping Bloodsucker).
  - What was exiled until something leaves the battlefield returns at once, also in the middle of an effect.
  - Permanents that enter at the same moment do not count for each other as they enter (Bloodspore Thrinax, Unbreathing Horde, The Unicomplex).
  - Tokens are never cards, wherever they are for a moment, so they are neither drawn nor counted in a graveyard.
  - The X that was chosen counts for everything that allows or forbids spells by their mana value (Sanctum Prelate, Void Winnower, Lurrus, Serra Paragon, Glarb, Lavinia).
  - "Do this only once each turn" counts how often you did it, and not how often the ability triggered.
  - "For each opponent, target ..." needs a target for everybody who has one (Blatant Thievery, Vaevictis Asmadi), and targets of "that player" have to belong to the player who was
    chosen. So Yosei, the Morning Star now taps something, and Gaea's Blessing no longer takes cards of somebody else.
  - A copy of a face-down creature has no name and cannot be turned face up. A copy of a spell was not cast, so it is not from your main phase either (Might of Old Krosa, Return to Dust).
  - What a permanent copied is remembered when it leaves (Identity Thief with a Clone).
  - "That many" and "for each card discarded this way" mean the right effect when others follow (Pyretic Charge, Balin).
  - "Sacrifice it at the beginning of the next end step if ..." looks at the "if" then (Angrath, the Flame-Chained). Flash with a condition counts wherever the card is cast from
    (Colossal Rattlewurm).
  - "Before attackers are declared" is only about the first combat phase of a turn. Whoever wins the game does so before anybody can lose it in the same moment (Fblthp, Impossibly Lost).
  - Mana for "abilities of creatures" only pays for permanents, and the creature that is tapped for mana cannot be the "another" one that is tapped for the cost (Saruli Caretaker).
  - Costs no longer count the card that you cast as one in your graveyard or hand.
  - These did nothing or something wrong, and work now: Grappling Hook, Calix (Guided by Fate), Deepfathom Echo, Phyrexian Dreadnought, Gollum (Scheming Guide), Thieves' Auction, Dead Man's
    Chest, Siona, Rowan's, Liliana's and Teferi's Talent, Savage Summoning, Null Rod, Daxos the Returned, Krothuss, Party Dude, Bonecache Overseer, Curses that give something to
    everybody who attacks that player, and Auras that an effect puts onto the battlefield without anything that they could enchant.
- **Scavenge** is a new keyword.

## 0.15.0 - 2026-12-26

This version cannot play online with 0.14.0 or older ones, so everybody in a game needs it.

- **122 more cards work completely,** and with them all but one of the cards ranked 7,001 to 10,500. Of the first 10,500 it is now 10,426. Among them are Painter's Servant,
  Karn Liberated, Garth One-Eye, The Mimeoplasm, Sen Triplets, Koh, Volo, Galactus, Thrasta, Omen Machine, Pulmonic Sliver, Vesuvan Shapeshifter, God-Eternal Kefnet, Arlinn,
  Optimus Prime, Enduring Angel, Monk Class, and more planeswalkers. Each one has a test from its official text and rulings. Only Mastermind's Acquisition is left out: it looks for a card
  outside the game, and a Commander game has none.
- **New rules came with them:** restarting the game (Karn Liberated), trample over planeswalkers, targets that somebody else chooses, colors and types for cards in every zone,
  copies of cards that are not in the game, costs in life for attacking, what goes on top of a library instead of into a graveyard, and what happens instead of a life total of 0.
- **On the table** you see the hand of an opponent as a pile when you may look at it, and the top card of their library when it lies open. What a card has noted, such as the
  creature types of Volo's Journal, is written on it. When you hover over a card, 48 more words are explained, such as transform, suspend, unearth and escape.
- **Rules that were not quite right, also for cards that worked before:**
  - Freerunning works. Before, it could never be used (Overpowering Attack, Eagle Vision, Achilles Davenport).
  - Every die counts by itself for "whenever you roll a 6", and what is added to a die belongs to its result (Critical Hit, Revivify, Gale's Redirection).
  - Trample counts what other attackers deal to a blocker that they share. Before, too little went on to the player when one creature blocked several.
  - An ability turns its own card over only if that has not happened since. Before, two of them could turn it back.
  - Double-faced cards that have become a copy of something can transform.
  - Both limits of an ability count, as in "only during your turn and only if ..." (Tomb Tyrant, Essence Anchor).
  - When a card stops being a copy, a later copy effect on the same card stays.
  - Abilities that a permanent has from another card only know what they exiled themselves.
  - A spell that has to be cast cannot be called off.
  - Somebody who is asked to pay can use the same mana ability several times for it.
  - "Players play with the top card of their libraries revealed" (Lantern of Insight) shows the top cards of all players. Before, only your own was shown.
  - Questions name the card, where about 16 cards showed "~".
- **155 more cards work completely,** nearly all of them among the 3,501st to 7,000th most played Commander cards. Of the first 7,000 it is now 6,927. Among them are Slicer, Urabrask, Lolth, Kaya, Kellan, Gollum, Feather, Superior Spider-Man, Mr. House, Knowledge Pool, Possibility Storm, Telepathy,
  Master Warcraft, Thaumatic Compass, Rogue Class, The Kami War, and more planeswalkers. Each one has a test from its official text and rulings.
- **Nobody can choose "You may ..." any more when it is impossible.** The game asked anyway, and what follows after "If you do" happened although nothing had been done. This
  concerns about 290 cards: a card that has left the graveyard cannot be exiled from it, a tapped permanent cannot be tapped, and who can draw only one card cannot choose
  to draw two. "Tap or untap" and fabricate offer only what is possible.
- **Cards that worked before, but not quite right,** are corrected with them:
  - Akiri, Fearless Voyager taps and protects the creature that had the Equipment, and not the Equipment.
  - Sarulf, Realm Eater exiles nothing when it is gone before its ability resolves.
  - Whoever may look at a card that is exiled face down goes on knowing it (Gonti, Edward Kenway, Dream-Thief's Bandana, Blightwing Bandit).
  - The Ragavan from Baral and Kari Zev has haste, and not the card that made it.
  - What is phased out leaves the game with its owner, and does not come back.
- With Telepathy, the names of the cards in the hands of your opponents are in their details on the table.
- **Drawing cards works the same for everything that draws.** Dredge, Notion Thief, Alms Collector, Abundance, Thought Reflection and similar cards now count for every
  effect that lets somebody draw. What is about the whole number of cards comes first (Quantum Riddler, Alms Collector), and then what is about a single card. Whoever draws
  chooses when several of them want to change the same draw.
- **"Any number of targets" is any number.** It was at most 6 for divided damage and 20 for the rest. A new answer, "All of them", chooses many targets at once, such as for
  Crackle with Power or Comet Storm.
- **Lists in which every part has words of its own were read as one,** such as "creature or basic land card", "artifact spells and colorless spells", and "artifact, enchantment,
  or creature with flying". This is right now on 28 cards, among them Mystic Forge, Gandalf the White, Vivien Reid, Broken Wings, Circuitous Route and Acclaimed Contender.
- **What happens to several things at the same time also counts that way:** milling by several players (The Wise Mothman), copies made by myriad, which may also attack a
  planeswalker, and triggers for "one or more" that last a turn (Basri Ket).
- **The right player puts counters, taps, sacrifices and discards,** also for costs, damage, attacks and effects that tell another player to do it (Hylda, Sharae, Tangle Wire,
  Sigarda, Host of Herons). "If you would put counters" therefore counts for loyalty costs, infect, wither and Sagas (Vorinclex, Lae'zel, Winding Constrictor), and Doubling
  Season doubles the first lore counter of a Saga but no costs.
- **Finished cards ranked 7,001 to 8,200, and the newest ones up to 7,000, were compared with their official rulings,** and what did not match is fixed:
  - "When you do" does nothing when it could not be done (Riveteers Overlook, Minsc & Boo, Smoke Bomb), and happens once for every time that it was done.
  - What has left the battlefield is remembered as it was: loyalty (Nissa, Ascended Animist), power (Dragon's Fire), what was attached (Wyleth), and what is copied (Lazav,
    Dimir Mastermind, Niko, Vesuvan Duplimancy).
  - Costs and bans that look at the mana value count the chosen X (Reidane, Brisela).
  - "For each opponent who lost life this turn" also counts players who are out of the game.
  - Cards that are exiled face down are not counted by what is printed on them (Slime Against Humanity).
  - What gets all creature types does not have changeling (Faceless Haven). A face-down permanent that would have no abilities face up cannot be turned up for its morph cost.
  - Spectra Ward and similar Auras stay attached only because of their own protection, and O-Naginata falls off below power 3.
  - "For as long as you control" ends in the moment in which somebody else gets it (Thancred Waters).
  - "Each of those creatures" after combat damage are only those that dealt it to that player (Heroes in a Half Shell).
  - "When enchanted creature dies, return this card" works, but only from your own graveyard (Screams from Within).
  - Only Equipment and Auras that could be attached are offered (Armed and Armored, Battlefield Improvisation), and Ardenn can move Curses to a player.
  - A negative number for X counts as 0 (Death's Shadow with negative life).
  - Hardened Scales and similar cards count once for a permanent that enters with counters from several sources, and also for tokens that are copies.
  - "Don't untap during that player's next untap step" also counts for what comes later (Icebreaker Kraken).
  - Station counts the power of the tapped creature when the ability resolves (Deep Space 9).
  - Tokens count as permanents for Warp World, gravestorm and Anzrag's Rampage. Red Sun's Twilight copies each destroyed artifact once.
  - Primal Surge stops at an Aura that cannot be attached, and Kwain gives life to whoever really drew a card.
  - You choose the order of the cards that Congregation at Dawn puts on top, and in which Soulfire Eruption deals its damage to the targets of one player.
- **Finished cards ranked 3,501 to 7,000 were compared with their official rulings,** and what did not match is fixed:
  - Ghostway and Legion's Initiative bring the creatures back, Birthing Ritual finds its creature, Soldevi Adnate and Illuminor Szeras give their mana, and Vizkopa
    Guildmage makes opponents lose life. Before, these abilities did nothing.
  - "Destroy all other creatures" after making or choosing a creature leaves that creature alone (Martial Coup, White Sun's Twilight, Avatar's Wrath, Nibelheim Aflame).
  - "A red or artifact source" and "a black or artifact creature" need only one of both (Mechanized Warfare, Purphoros, Bronze-Blooded).
  - A copy cannot copy what enters together with it.
  - Searching an opponent's library does not count as searching your own (Ob Nixilis, Unshackled).
  - Cosmic Intervention also saves what you control but do not own. Ajani's Chosen attaches the right Aura. Raid Bombardment works when the attacker is gone.
  - Changes of the hand size count in the order in which they began (Necrodominance and Spellbook). What Archetype of Courage takes away does not come back later.
  - A copy of a spell with adamant no longer stops the game.
  - A spell that costs more because of its target, and that you cannot pay, says so at once.
  - Detention Sphere and Worldgorger Dragon give back what they exiled, and Oloro gives life from the command zone. Before, they did not.
  - Dack Fayden's emblem takes what the spell targets, Epic Experiment casts any number of spells, and a saddled Caustic Bronco makes opponents lose the right amount.
  - "Creatures can't be blocked this turn" also counts for creatures that come later (Venser, the Sojourner, Temur Charm, Glaring Spotlight).
  - Whoever searches a library simply for "a card" has to take one.
  - A draw that is not possible cannot be replaced by something else (Spirit of the Labyrinth).
  - A copy of a spell was not cast, so what counts only for cast spells no longer counts for it (See the Truth, Otterball Antics).
  - Pack tactics looks at the power that the attackers had when they attacked.
  - Michiko Konda makes the player sacrifice whose source dealt the damage. Breath of Fury needs a creature that it can move to.
  - Tokens have their right names (Ajani's Pridemate from Ajani Resolute, Marit Lage from Marit Lage's Slumber).
  - Genesis, Master of Death and Infesting Radroach work from the graveyard, and Captain Howler counts the discarded cards. Before, these abilities did nothing.
  - Blightwing Bandit exiles the top card of the player whose turn it is. Loki, God of Mischief draws once each turn in all, and not once for players and once for permanents.

## 0.14.0 - 2026-12-25

- **260 more cards work completely,** nearly all of them among the 3,501st to 7,000th most played Commander cards. Of the first 7,000 it is now 6,774.
  Among them are Najeela, Kefka, Yuffie, Tymna, Alesha, Kalitas, Orvar, Rakdos the Muscle, Trinisphere, Static Orb, Metalworker, Angel of Jubilation, and
  many planeswalkers and Backgrounds. Each one has a test from its official text and rulings.
- **Cards that worked before, but not quite right,** are corrected with them:
  - Clackbridge Troll and Desecration Demon ask every opponent, and not only until one of them sacrifices a creature.
  - Frost Titan, Diffusion Sliver and Minthara ask whoever controls the spell or the permanent to pay, and not always the same player.
  - Sigil of Valor counts only your other creatures.
  - A planeswalker that phased out can be used again when it comes back.
- **23 more words on cards are explained** beside the card, such as split second, ninjutsu, foretell, explore, amass and investigate.
- **Finished cards ranked 2,001 to 3,500 were compared with their official rulings,** and what did not match is fixed:
  - Cloud, Ex-SOLDIER and Amy Rose attach their Equipment, and Sanctuary Warden draws its card. Before, these abilities did nothing.
  - Oko makes an artifact a creature that is no artifact any more.
  - What returns "as an enchantment" or "as a Zombie" already is one as it enters, so everything that looks at what enters sees it that way. Grave Betrayal makes
    Zombies at last.
  - "Whenever this creature is dealt damage" triggers once for all damage of the same moment (Ripjaw Raptor). Cards that name a source still trigger for each one.
  - Permanents that enter together do not change how each other enter (Manglehorn, Conclave Mentor).
  - Ocelot Pride, Redoubled Stormsinger, Hazel of the Rootbloom and Abyssal Harvester copy and keep the right tokens.
  - Ulvenwald Tracker can choose itself as the second creature. Spider-Sense counters sorceries. Emiel, Zurgo Stormrender and Semester's End count correctly.
- **412 more cards work fully,** nearly all of them seldom played ones. Of the 10,500 most played cards 10,149 are Full now. Among the new ones are Warp World, Tangle Wire, Thieves' Auction, Uba Mask,
  Progenitor Mimic, Vendilion Clique, Nicol Bolas, Planeswalker, The Horus Heresy, Hazezon, Shaper of Sand, Jared Carthalion and Skullbriar.
- Awaken, gravestorm and enlist are new, and so are planeswalkers with a loyalty cost of X, and emblems with abilities that you activate.
- Parts that many cards share are fixed:
  - What was exiled "until" a permanent leaves goes back to where it came from, also to a hand or a graveyard.
  - "Choose both instead" gives both modes, and is no longer something you may do.
  - Abilities remember what their own card looked like when they moved it away.

## 0.13.0 - 2026-12-25

- **Rules that were missing or shortened now work as written.** Damage and counters are divided while a spell is cast, so opponents can answer it. A card with
  miracle can stay hidden. A defeated Siege is cast, so it can be countered, and you may leave it in exile. Any card in exile can gain suspend.
- **A player can control another player's turn** (Mindslaver, Emrakul, Sorin Markov, Worst Fears, Secret of Bloodbending). You see what they see and decide everything for
  them, with their cards in front of you, also online. They watch, and can still leave the game. Bots do as little as possible with a turn of yours.
- **Finished cards were compared with their official rulings,** those of the 2,000 most played cards. What did not match is fixed. For example, Mana Drain, Guardian Project,
  riot, fabricate, Combustible Gearhulk, Training Grounds with {X}, Ocelot Pride with the city's blessing, Academy Manufactor and Divine Visitation with copied tokens, dethrone and
  boast. Nobody wins while an opponent has a Platinum Angel.
- Champion, forecast and votes for a player are new (Mistbind Clique, Skyscribing, Mob Verdict, Círdan). The game also stops in your upkeep now for a card that works only then.
- Victory Chimes and Spectral Searchlight pay for your own spells by themselves. You choose who gets a gift while you cast the spell, so everybody knows before it resolves.
- "Whenever one or more creatures enter" happens once for creatures that come back together, not once for each.
- Pointing at a creature also explains -0/-1 counters and other rare counters.
- Creatures can enter the battlefield blocking (Brimaz), excess damage can go to a creature's controller (Gandalf's Sanction), and flip cards flip.
- Hone counters make the equipped creature stronger. Cards with them counted as finished, but the counters did nothing.
- **177 more cards work fully,** most of them cards that are played now and then.
- Cards can give keywords with a cost to other cards: prowl, evoke, replicate, emerge, warp, offspring, ninjutsu, foretell, miracle, mayhem, encore
  and more, as Ashling, Satoru, Tannuk and Green Goblin do. Prowl, renown, flanking and poisonous are new, and pointing at them explains them.
- Abilities about the final chapter of a Saga work (Tom Bombadil, Narci), and so do copies with exceptions, such as a creature that comes back as Food.
- Damage by several creatures at the same time counts as one loss of life, as in the rules. Before, "whenever an opponent loses life" triggered for each of them.
- **About 285 more cards work fully, most of them seldom played ones.** Among them are Hive Mind, Aluren, Contamination, Saffi Eriksdotter, Marvo, Lich's Mastery,
  Phyrexian Processor, Wizard's Spellbook and the Chancellors and other cards that you reveal from your opening hand. Clashes, foraging, learning and the end of a
  combat phase are new.
- Finished cards that did something wrong are fixed: Animal Friend counted itself, and "another target creature" could be the creature that set off the ability.
- About 25 more cards work, such as Delay, Jhoira of the Ghitu, The Tenth Doctor, Deep Forest Hermit and Gideon's Sacrifice.
- **102 more often played cards work fully,** so that only one of the 3,500 most played ones is left: Karn, the Great Creator.
  Among the new ones are Food Chain, Goblin Welder, Gilded Drake, The Chain Veil, Mycosynth Lattice, Serra Paragon, Wheel of Misfortune, Mimic Vat, Sunforger,
  Library of Leng, Comet Storm, Druid Class and Deadpool, Trading Card. Of the 10,500 most played cards 9,477 are Full now.
- **New kinds of rules:** two permanents that exchange their controllers or their texts, creatures that are taxed when they block, creatures with defender that
  attack anyway, planeswalkers that act once more, somebody else who chooses the blocks, an attack that is turned around, and lands that can be played with mayhem.
- **Fixed:** a planeswalker could use its abilities twice in a turn. A spell that was kicked several times affected only its first target. "Destroy target creature
  if its power is ..." asked about the spell and not about the creature. An ability that sacrifices or exiles something as its cost did not know what it was.

## 0.12.0 - 2026-12-25

- **The lobby shows what counts in the match.** Starting life, time to respond, the bracket limit and whether banned cards are allowed are next to
  the deck, with one click for each, and the other rules in a list below. Friends who join see everything that the host has set.
- **A bracket limit.** Allow all of the official Commander brackets or set the highest one. Lower brackets are always fine. The rules and the Game Changers
  are those of December 14, 2026. The game works out the lowest bracket that the cards of a deck allow, and you say how strong the deck is meant to be.
  Combos of two cards are not checked, and the game says so. A deck above the limit cannot start, and the lobby says why.
- **Starting life can be changed.** Cards that name the starting life total count with it.
- **The time to respond is part of the match now,** the same for everybody, instead of a setting of each player. Your old choice is kept.
- When the host changes the rules after you have chosen a deck, you are told at once if it no longer fits.
- Online, both players need this version.
- **53 more cards work fully.** Of the 10,500 most played cards 8,882 are Full now, of the first 3,500 it is 3,402, and of the first 2,000 it is 1,985.
- **More kinds of sentences are understood:** spells that do more when they were not cast from your hand, creatures that fight after something else happened,
  detained permanents, reinforce, protection that keeps your Auras, Equipment that takes its creature with it, one die more, and mana for as many
  counters as you like.
- **Fixed:** cumulative upkeep that is something to do, such as "Add {R}" or "Sacrifice a creature", never worked.
- **Fixed:** a creature that enters attacking with ninjutsu is attacking already when its own abilities look at it.
- **Fixed:** some cards that roll a die did not count as rolling one for other cards.

## 0.11.0 - 2026-12-25

- **36 more cards work fully**, among them all that were unfinished in two decks that are really played. Of the 10,500 most played cards 8,829 are Full
  now, of the first 3,500 it is 3,384, and of the first 2,000 it is 1,983.
- **A blocked creature can hit the player** when a card says so (Indomitable Might, Siege Behemoth). The table asks who gets the damage.
- **Abilities that any player may activate** (Feral Hydra) can be used on a card of an opponent, and so can effects that you pay to ignore (Leonin Arbiter).
- **More kinds of sentences are understood:** spells that nobody can cast, protection from spells and abilities of some colors only, exiled cards that
  their owner may play, tables of die rolls that let you roll again, searches for one card of each color, abilities that work only once, and losing
  a third or half of something.
- **Fixed:** "Create one of those tokens" now makes a token that attacks, if the first one did.

## 0.10.0 - 2026-12-25

- **Fix:** on a Mac, the app also updates itself when it was opened right where it was downloaded. Before, it only did so after it had been moved to
  another folder. If it still cannot change its place, the menu says to move it to Applications.
- **A real main menu.** The game opens with Play, Play Online, Decks, Settings, How to Play and Quit, next to your deck with the art of its commander.
  Choosing a deck, bots and the start of a match come after that, on a screen of their own, and Escape goes back from there.
- **The version is in the main menu,** with whether it is up to date, Check for Updates, and What's New, which opens the page with all versions.
  Check for Updates also works when automatic updates are turned off.
- **113 more cards work fully.** Of the 10,500 most played cards 8,797 are Full now, of the first 3,500 it is 3,381, and of the first 2,000 it is 1,981.
- **Passages are read as a whole.** Many cards say something in two or three sentences that mean little alone: "Exile target spell. It becomes
  plotted", piles that a player chooses between, choices for each player, cards that stay exiled until somebody else's end step.
- **More kinds of sentences are understood:** mana that depends on a chosen color or an exiled land, additional end steps, attacks by only one creature,
  hexproof and ward that are switched off, players with protection, limits on X, and tokens with an ability of their own.
- **Fixed:** a token with devour did not ask what it devours (Dragon Broodmother). Copies of several tokens now enter together, so "whenever one or
  more tokens enter" counts them once.
- A step of a card that was not understood can no longer hide in a passage that was.

## 0.9.0 - 2026-12-25

- **139 more cards work fully.** Of the 10,500 most played cards 8,684 are Full now, of the first 3,500 it is 3,272, and of the first 2,000 it is 1,957.
- **Companions.** A card that Archidekt marks as the companion of a deck waits next to the commander, if the deck keeps to what it asks for.
  You can pay {3} once to put it into your hand. If the deck does not fit, the menu says which cards are the reason, and you play without it.
- **Level up** and **cipher** work.
- **More kinds of sentences are understood:** abilities for cards in a hand or a graveyard (cycling, miracle, unearth, dredge), keywords for all
  spells of a player (ripple, casualty, demonstrate, lifelink), spells that may be cast at any time if they target a commander or if X is small, "you can't play
  lands", "players can't draw cards", "loses that much life instead", damage that stays or costs no life, and annihilator, ward, mobilize and bushido with a number that changes.
- **Fixes:** "enchanted permanent" is still known after the Aura has left the battlefield. Players can lose poison counters.
- Words such as level up, cipher, companion, ripple, annihilator and mobilize are explained beside the card.
- Online: apps of this version and of 0.8.0 cannot play together, because decks are sent with their companion.
- **Stable or Beta:** the settings (Your Game) have a choice of versions. Beta gets new things first, and Stable only what has been tried. Going
  back to Stable brings the stable version back, also when it is older. The menu says when you are playing a beta.
- When a friend's version does not fit yours, the message says what each of you can do.

## 0.8.0 - 2026-12-25

- **The app updates itself.** It looks for a new version on the project's download page, gets it while you play, and installs it when you quit.
  **Restart Now** in the main menu does it right away. "Update by itself" in the settings turns it off. The version is shown at the bottom of the menu.
- **107 more cards work fully.** Of the 10,500 most played cards 8,545 are Full now, and of the first 3,500 it is 3,263.
- **Craft** can be used on all 24 cards that have it (one of them, Unstable Glyphbridge, is still only partly read), and **meld** for all 7 pairs. Two melded cards are one permanent, and two cards again when it leaves.
- **More kinds of sentences are understood:** "if you don't", "discard a card or sacrifice a land", modes after "when you do" (Caesar, Hylda),
  "whichever is greater", a card at random from a graveyard, creatures that are exiled instead of dying, "return it transformed", odd and even
  numbers, exchanges between two other players, coins that others flip, Krark's Thumb, additional upkeep steps (Obeka), and gifts on creatures.
- **Fixes:** "that spell" is the spell that was cast, also after a sentence about the creature itself. "You may sacrifice it" is about the creature
  that dealt the damage, and not about the card that says so.
- The label of a player shows the sizes of the hand and library beside the name, so that poison and the damage of several commanders
  have room of their own.
- The tags of attackers can be read when one player has many small creatures.
- The line under the large picture shows everything about a card that is face down only for others.
- A creature that several cards became with mutate names all of them.
- "Is back" and other news from an online game are gone from the menu when the next game starts.
- The explanation of a question shows long card texts to the end.
- Online: apps of this version and of 0.7.0 cannot play together, because the labels of the players are sent differently.

## 0.7.0 - 2026-12-25

- **1,821 more cards work fully,** because the game understands more kinds of sentences and mechanics, not because each was added
  by itself. Of the 10,500 most played cards 8,438 are Full now (6,617 before), and of the first 3,500 it is 3,256 (2,839 before).
- **Sentences close to ones that worked before:** "half the creatures they control", "with lesser power", "the least power", "the highest life total",
  counts of two things at once, "triggers an additional time" for one kind of event (Felix Five-Boots, Krang), exchanged life totals, behold,
  mana of two different colors, and tokens that are Vehicles or Equipment (Toggo's rocks).
- **Fixes:** "that player" is whoever said yes when each opponent may do something. An Equipment that gives an ability with "Sacrifice Rock"
  is sacrificed itself, and not the creature. "When this leaves, return all cards exiled with it" returns them. A card that comes back and is
  attached to "that creature" goes onto the one that entered.
- **Mutate** works: a creature spell goes over or under one of your creatures, and the two are one creature from then on. The table shows the card on
  top and says which cards are in it.
- **More kinds of sentences are understood:** "for each opponent, ... target ... that player controls", "all other permanents with the same name"
  (Maelstrom Pulse), copies "except ..." in many forms (Lazav, Irma), villainous choices, suspected creatures, targets "with total power 10 or
  less", "each player puts ... from their hand or graveyard" (Exhume, Show and Tell), excess damage, graft, devour for lands and Food,
  more overloaded spells, and creatures that can't attack or block alone.
- **Fixes:** with fewer than four players, "for each opponent" no longer offers a player twice. A card that finds a land for the controller of an
  exiled creature finds it. After "when you do", a limit that comes from a die roll is known when the targets are chosen. "Put a counter on it" after
  "becomes a copy" is about the copy.
- **Cards from the top of a library:** whatever is looked at, revealed or exiled there is now understood sentence by sentence, so that new
  combinations work without anybody adding them (Genesis Ultimatum, Atraxa, Chaos Wand, Primal Surge). Nobody is asked to take a card when none fits.
- **Other things that work now:** drawing something else instead (Underrealm Lich, Abundance), casting a card from exile (Squee), abilities
  borrowed from other cards (Necrotic Ooze), what the mana for a spell came from (Inga and Esika), paying {W}{U}{B}{R}{G} for any spell
  (Fist of Suns), and giving your permanents to others (Harmless Offering).
- **Fixes:** "you own" means the owner and no longer whoever controls it, "if you attacked with a ..." looks at your own attackers, an Equipment
  that is found and attached goes onto the creature you choose, and "that many" is remembered until the end step.
- **Soulbond, strive, Cases, Seasons and empower** work, and so do tables of die rolls, emblems for opponents, and "choose one that hasn't
  been chosen". The table shows which creatures are paired, whether a Case is solved, and which player a card has chosen.
- **More rules of the kind "for everybody":** attacks that are not allowed, a limit on what untaps (Winter Orb, Smoke), loyalty abilities in the
  turns of others (Teferi), spells with even mana values (Void Winnower), and taking over a spell (Commandeer).
- **Fixes:** "unless its controller pays {X}" on a spell with X asks for the mana (Condescend), it was free before. Cards that were exiled from
  the top of a library count as "exiled with" the permanent that did it. The controller of a permanent can sacrifice it for somebody else's card.
- **All of the 1,050 most played cards work fully,** among them Mox Diamond, Urza's Saga, Animate Dead, The Ozolith, Isochron Scepter,
  Opposition Agent and Moraug. The words "harness" and "splice" are explained when you point at them.
- **Fixes:** double-faced cards that can be cast from either side can also transform, "the exiled card" is the one that was exiled as a cost,
  X can only be what fits the cards that a cost needs, and what cards count during a turn is always up to date.
- **More sentences are understood,** such as "the difference", "life total becomes", "third from the top", "for each 1 life lost", costs with the
  untap symbol, abilities of planeswalkers that count something, and numbers that differ for every player. New words: incubate, endure and recruit.
- **New mechanics:** Rooms, preparation cards, day and night, Mounts and saddle, monstrosity, exploit, devour, ravenous, madness,
  dredge, multikicker, squad, replicate, casualty, entwine, demonstrate, emerge, disturb, aftermath, mayhem, harmonize, sunburst,
  read ahead, bargain, sneak, radiation, Curses, flipping coins and rolling dice.
- **Face-down cards:** morph, megamorph, disguise, manifest, manifest dread and cloak. Only their controller sees which card it is, and
  turning it face up is a button on the card. That makes 41 more cards Full.
- **Dungeons and the initiative:** you choose a dungeon and your path through its rooms, and Undercity comes with the initiative.
- **Votes,** also with more votes than one, and **bestow, prototype, cleave and backup.** Sentences with "your choice of" ask you while they
  happen.
- Costs that depend on the target, on the mana spent or on exiled cards work, and so do exchanges of control and cards that
  you may play from another player's library. The words on these cards are explained when you point at them.
- Prossh makes Kobolds for all the mana spent on it, and cards that ask what happens "if you don't" take the right card.
- Guests of an online game need this version too, because they are shown more than before.
- **Eminence:** Edgar Markov, The Ur-Dragon, Arahbo and Sidar Jabari already work from the command zone.
- **Naming a card** as something enters, for Pithing Needle, Phyrexian Revoker and Disruptor Flute. You choose from the cards that you may
  know: those that lie open and those of your own deck.
- **Cards remember more:** what was exiled, destroyed, sacrificed or discarded "this way", what happened in the last turn, how often an
  ability has already happened this turn, and whether mana came from a Treasure.
- **Some creatures can block several attackers at once**, as with Brave the Sands, High Ground, Palace Guard or Valor Made Real.
  Click the creature again to give it another attacker, or first the attackers and then the creature. You divide its damage. For
  online games everybody needs this version.
- **Cards react to more things:** a spell that you counter, a creature that connives, cards that go into exile, and enchanted or equipped
  creatures.
- **Sentences that several cards share:** "it deals 4 damage instead" (Burst Lightning), an X that is paid while an ability happens, the X of
  the spell that you cast (Zaxara), "cast this spell only during combat", mana abilities that also do something else, and choosing an
  opponent without a target.
- **Paradigm, bolster and time travel** work.
- A creature that was sacrificed for "when you do" still counts with its power and toughness.
- The label of a player shows the numbers of commander damage before the names, so that they are never cut off, also with several
  commanders and poison. Small attackers only say whom they attack.

## 0.6.0 - 2026-12-25

- **Abilities that need something special were tried too.** More than 200 abilities of the 3,500 most played cards that no test
  game had set off before were played and compared with their text, and many of the rarest now have tests of their own. An
  Equipment that turns into a land (Dowsing Dagger) comes off, and creatures cast for their warp, dash or blitz cost no longer
  ask for the order of something that only happens at the end of the turn.
- **The game understands card text in a more general way.** It now puts together when something happens (who does what, to whom,
  from where, how often and in whose turn) and what is always true (costs by zone or by number of spells, how creatures fight and
  block, what happens instead) from parts, instead of knowing each sentence. That made 316 of the 10,500 most played cards Full,
  such as Doran, Edric, Norin the Wary, Torpor Orb, Primal Vigor, Maelstrom Nexus, Questing Beast and the Vivid lands. Of the
  first 3,500, 2,839 are Full now (2,769 before).
- **More room for the cards:** the empty row in the middle of the table is gone, so the creatures of your opponents are larger.
  When a player has too many for one row, they lie in two or three, so that every power and toughness can be read.
  Spells appear next to your creatures while they wait to happen. Your own label is next to your lands and shows everything,
  with commander damage first.
- **Sharper on large screens:** at 1440p, 4K and on wide screens there is more room for cards, and text grows with the screen
  without taking all of it. The large card at the side gets larger too.
- **The settings are sorted** into Match Rules, Your Game, Sound and Display. The interface can be smaller or larger.
- The list of resolutions opened over the other settings and out of its window. It is now a row of buttons, and Automatic is new.
- **Tokens have pictures:** those of the printed token with the same name, colors, power and toughness.
- **Saved decks can be removed** from the list in the menu.
- With many cards in your hand they get smaller instead of covering each other's costs. The card you point at is as large as before.
- Long names of players, decks and commanders fit on the end screen, in the lobby, in the menu and in the labels of the players.
- Rules text in the menu has colored letters for mana instead of braces, and losing life flashes less.
- Poison and commander damage come first in the label of a player, so that they are never cut off, and creatures that attack you say so.
- A window is put in the middle of the screen when its size changes, so that none of its edges are out of reach.
- Leaving full screen gives a window that fits on the screen, and going back uses the whole screen in its own resolution.
- **Questions are in the middle of the table,** with their answers as buttons. For surveil, scry and explore the card in question
  is shown there too. Before, it was only a line in the side panel, and nobody could see the card.
- **Every question is asked there now,** also about your opening hand. Cards to choose from, such as from your library or a graveyard,
  are shown as pictures instead of a list of names, and so are the cards in a pile that you look through. "Look at the Table" puts
  the question aside for a moment. What to click on the table, such as a target, is said next to your creatures.
- A spell says what it is aimed at ("Lightning Bolt on your Bear"), and scry which of the cards it asks about.
- **What happened tells more in games with several players:** who attacks you, that nothing was blocked, and damage to planeswalkers.
  What was paid for a spell is told after the spell.
- When you are out of an online game and watch the others, the end of their game is told too, with who has won.
- **Buttons of a guest always work.** A question could have dead buttons after somebody else had lost the connection.
- **A mistake in one card can no longer freeze a game.** What went wrong is left out, the table says so, and everybody plays on.
- A game no longer stops with an error when Mystic Remora meets a card that forbids counters (Solemnity).
- Start Game asks once more when another game is still waiting, because that one ends then.
- When you block, the game says if you have nothing that can block an attacker. A hand with two lands is no longer called good.
- Give Up waits five seconds for the second click. Before, every move of a bot took the "Really?" away.
- Bots no longer put an Aura that helps its creature on a creature of yours.
- **Artifacts, enchantments and lands that are creatures** because another card says so work now, such as with Bello, Opalescence,
  March of the Machines and Living Plane. So do abilities that turn a card into a creature for good.
- **More kinds of sentences are understood:** "for the first time each turn" for gaining and losing life, "if it's not their turn",
  exhaust, mana that may only be spent on some things, and "the mana value of the sacrificed artifact". With all of this, 56 more
  cards work fully, most of them rarely played.
- "Deals 4 damage to them", after a player cast a spell, means that player. It did nothing before.
- **You can see why a card has changed.** Under the large card is what changed its numbers, types and abilities, and until when,
  such as "+1/+1 from Glorious Anthem". Numbers are green or red when they are higher or lower than what is printed.
- **A card says which of its lines do nothing in this game yet,** when you point at it.
- **The game always says whom it waits for and what they decide,** in the middle of the table, beside it, and on the panel of
  that player.
- **Questions explain themselves:** which ability asks, in its own words, and what the answers lead to.
- What happened tells more: what a triggered ability does, why a creature died, counters, and who takes control of what.
- Both players need the new version for an online game.
- **Cards that change other cards work together as the official rules say,** whatever order they came into play in. The engine
  now works out which effect depends on which. Examples are Blood Moon with Urborg, Ashaya or Dryad of the Ilysian Grove, and
  lords with cards that change creature types.
- Lands that become another basic land type lose their other types and abilities (Blood Moon, Spreading Seas, Song of the Dryads).
- Abilities that a card gives to another one now also work when they change other cards.
- Permanents that would lose their abilities at once, such as a Temple under Blood Moon, enter without them.
- "If a card would be put into a graveyard" (Leyline of the Void) no longer exiles tokens, and Vorinclex counts who controls the
  permanent that enters, not whose turn it is.
- **Cards that were called Full but did something else than their text now do what it says:** Auras that come back when their
  creature dies (Angelic Destiny), Gleeful Arsonist, counters that count a number the counters themselves change (Ouroboroid),
  tokens whose number or size is a spell's mana value (Shark Typhoon, Endrek Sahr, Spell Swindle), and Harsh Mentor.
- Damage that you divide no longer takes more targets than there is damage (Fury, Fire Covenant).
- Questions say the right thing: a search that puts a card into your graveyard no longer says "on top of your library", and when
  you have to sacrifice something, you read what it may be and how many are left.
- All 438 cards of the ready-made decks were compared with their official text in a test game, with every mode, kicker, flashback
  and planeswalker ability. New tests keep it that way.
- **New rules:** creatures that must be blocked or have to block (Lure), damage that is dealt to something else (Pariah), skipped
  turns, steps and combat phases (Stasis, Meditate), ending the turn (Time Stop), switching power and toughness (Inside Out), and
  combat damage equal to toughness (Doran). Blocks that have to be made are chosen for you from the start.
- Effects that last "for as long as you control" something (Sower of Temptation), permanents that you may leave tapped, and counters
  that can't be put on something (Solemnity, Melira).
- "If you control five other Mountains" (Valakut) no longer counts the Mountain that has just entered.
- **Preventing damage works as the official rules say:** the next damage (Healing Salve), half of it (Gisela), all but 1 (Temple
  Altisaur), the next time a source of your choice deals damage (Circle of Protection), and what else happens then (Nine Lives).
  Damage that can't be prevented (Skullcrack) now also goes through protection and shield counters.
- Phyrexian Unlife and Everlasting Torment. With the changes to damage, 22 more cards work fully.
- **Only your own hand:** Smuggler's Surprise, Anticausal Vestige and Brass's Tunnel-Grinder offered the cards in your opponents'
  hands too, and Fable of the Mirror-Breaker did when you discarded for it. Silent-Blade Oni now casts from the hand of the player it hit.
- "Discard up to two cards, then draw that many cards" works (Daretti, Scrap Savant).
- What a token can do is no longer told as if the card that makes it did it, and the reason why an ability cannot be used names the card.
- New tests play the same game with the ready-made decks twice, once on one computer and once online as host and guests. Every
  line of the log has to be the same.

## 0.5.0 - 2026-12-25

- **A richer look:** the art of the commander on every deck in the menu and as the picture of each player, and a background in
  the colors of your commander. Buttons, windows and the glow of cards are softer.
- **The hand is a fan,** and the card you point at comes up so that you can see all of it.
- **The end of a game** has a screen of its own: who has won, how everybody stands, and Play Again.
- Players flare up when they lose life, and tokens and other cards without a picture have a proper face.
- **248 more cards work fully**, among the 4,200 most played in Commander. Of the 1,050 most played, 1,015 are Full now (984
  before), and of the first 2,000, 1,837 (1,678 before). New are cards that ask you to choose one of two sides as they enter
  (the Sieges), exert, boast, and many cards with a wording of their own, such as Demonic Consultation, Muldrotha, Genesis
  Wave, K'rrik, Notion Thief, Vigor, Dark Depths and Terror of the Peaks.
- **Scry and surveil show all the cards at once**, and you choose the order of those that stay on top.
- **Every card exiled face down can be played from the table** by whoever may play it. In 0.4.0 that worked for foretold cards.
- Abilities that trigger because something is so, damage that can't be prevented, and what happens for prevented damage.
- Online games need the same version on all computers, because a guest is shown more than before.
- **Apps for Windows** are always made for normal PCs (x64). A Mac could make one that only starts on ARM processors.

## 0.4.0 - 2026-12-25

- **Playing with friends, made clearer:** when somebody loses the connection, everybody reads why the game stands still. If you
  cannot get back to the host for a while, the table says what you can do. The host is told when the code has changed, and when
  somebody comes too late for a running game. Quitting or removing a friend in a running online game takes a second try.
- **Back to Menu** is on the main button once a game is over.
- **More to see:** energy, experience and other counters of players, the monarch, the city's blessing, speed and the Ring are listed
  with the player, and suspended cards show their time counters.
- Fixed: you could not see or cast your own foretold cards. Everybody else still only sees a face-down card.
- An online game keeps real time while the window is hidden or drawn slowly.
- **Fewer pauses.** The game asks you to respond only when an answer makes sense: when you can counter something, when it is
  about your own cards or about everybody, after the blocks when you are attacked, and at the end of the turn before yours. In
  24 test games that was a third of the pauses. You now get 6 seconds instead of 3.
- **Stop at every step:** E at the table, or a switch in the settings. The game then waits wherever you can do something, also
  after your own spells.
- **Help for new players:** a page about how to play (H), which opens by itself the first time, what the words on a card mean
  next to the card you point at, advice about your opening hand, and a reminder when you can still play a land.
- **Cards say why they cannot be played**, such as "Bear costs 2 mana, and you have 1 left".
- **Space** presses the large button, and W is Wait. A button that has just changed ignores a double click.
- Your triggered abilities can go on the stack in any order with one click, and a question shows the card that asks it.
- Bots no longer play a land that can only return itself to their hand, again and again.
- Online games need the same version on all computers, because the messages have changed.

## 0.3.0 - 2026-12-25

The first version to play with friends, each on their own computer.

- **Playing with friends on other computers:** Play Online in the main menu hosts a game for up to three friends, or joins
  one with a code. It works over the internet through Unity's relay servers, or directly between computers in the same
  network. Everybody chooses their own deck, the host sets the rules of the match, and bots take the places you give them.
- **Lost connections:** the game waits up to 60 seconds and then a bot plays on, until the player is back. That also works
  after a crash. Everybody is told.
- **Fair online games:** the host's computer checks every move, and nobody else is sent a card that they may not see.
- **An app for people without Unity.** MagicFN > Build App for Friends in the Unity editor makes a zip file for Mac and one
  for Windows, each with a note about opening it. The app has an icon, a window that can be resized, and a Quit button.
- **Many more cards.** Of the 1,050 most played Commander cards, 984 are Full now, up from 629, and of the 3,500 most played
  2,531, up from 1,427.
- **New mechanics:** effects at the beginning of a later step, copies of spells and abilities, new targets, permanents that
  become copies, convoke, delve, improvise, storm, cascade, vehicles, hideaway, face-down exile, regeneration, phasing out,
  goad, emblems, extra combat phases, Classes, attack costs, and choosing a color as a card enters.
- **Things that players have:** the monarch, the city's blessing, energy, experience counters, the Ring, and speed.
- **More ways to cast:** suspend, foretell, plot, miracle, impending, ninjutsu, encore, gifts, and spells whose modes each cost
  something or can be chosen more than once (spree, tiered, escalate and the Confluences).
- **More mechanics:** station, exploring, damage divided among targets, Role tokens, reconfigure, decayed, earthbend, airbend
  and firebending.
- **From the graveyard:** escape, retrace, jump-start, unearth, embalm, and abilities that work there.
- **Extra mana** from lands, such as with Mirari's Wake and Wild Growth, also counts when lands are tapped automatically.
- **Table:** a card that is exiled face down stays hidden, and a seat shows how many of its permanents are phased out.
- **Match settings:** mulligan rules, commander damage and poison on or off with their amounts, a turn timer with time-outs,
  and banned cards. The official rules stay the default. A deck with a banned card cannot start unless you allow it.
- **Your own settings:** 3, 6 or 10 seconds or no limit to respond, volumes, sounds, frame rate, and in the finished app
  resolution and full screen. They are remembered. Escape or the Settings button opens them, and the game waits meanwhile.
- **First sounds and music.** They are simple ones that the game works out itself, until there are better ones.
- **A tool for measuring** (`DotNet/Commander.Tools`): how many cards are Full, which lines are missing, and random games and
  bot games that are checked after every action.
- **A modern look** for all screens: new colors, rounder buttons, the Barlow font, and a tidier main menu.
- **A new board:** a play mat with marked places for each kind of card, cards with round corners, large life totals that show
  what changed, a place for each player's picture, and a note about the spell or ability that is about to happen.
- **Three views:** the full board (B), one player (1 to 4, or select a player) and a free view with zoom (F). L shows the log.
- **Choosing whom to attack:** click a creature and then a player, anywhere in their part of the table, or a planeswalker. Or
  click the player first, and then every creature that should go there. The side panel lists whom you can attack, with their
  life. Blocking works the same way, and says how much damage you take without more blocks.
- **Arrows** show who attacks and blocks whom, and what a spell aims at. A creature that cannot attack or block says why.
- **What happened:** the side panel lists in short sentences what everybody did since your last turn. Point at a line to see its
  card. The name of the next player is shown when a turn begins. L still shows the full log.
- **Animations:** cards fly between hand, stack, battlefield and piles, attackers strike, damage shows as a number where it is
  dealt, and spells shoot at what they damage. The game waits for them. The settings can make them faster or turn them off.
- **Better bots:** they keep instants for other players' turns, counter spells, help their creatures in fights, and use
  abilities, equipment, vehicles and planeswalkers. They also attack planeswalkers.
- **Games between bots end.** Bots used to stay at home behind full boards. Now they risk more the longer a game lasts.
- **Five more ready-made decks:** Blue Skies, Restless Dead, Token Parade, Sparks and Spells, and Iron Banner. You can open
  all eight in the main menu, and play them yourself or give them to a bot.
- **Table:** tapped cards in a very full row no longer hang over the side.
- **Tests** with the official text of 406 cards, and of all cards in the ready-made decks.

## 0.2.0 - 2026-12-24

The first version with a game against bots.

- **Main menu** with saved decks, a look through each deck, and who plays which deck.
- **Card table** seen from above, with card images, and turns that move on by themselves when there is nothing to do.
- **Bots:** one to three opponents, and three practice decks of cards that all work fully.
- **Automatic mana:** lands are tapped for whatever you play.
- **More cards:** flashback, evoke, copies of permanents, linked exile, proliferate, changeling, and "choose a creature type"
  with the cards that depend on it.
- **Rules checked** against the official rules of November 6, 2026, with more than 20 fixes, such as for deathtouch, lifelink
  and stun counters. `RULES.md` lists what is tested and what is missing.
- **Play Game** on the deck import screen opens the rules test screen.
- **Tests without Unity**, which GitHub runs on pull requests.

## 0.1.0 - 2026-12-23

The first version.

- **Deck import** from Archidekt, card data and images from Scryfall, and a check against the Commander rules.
- **Rules engine** for 2 to 4 players: turns, priority, the stack, mana, combat, commander tax and commander damage.
- **Card text parser**, and a coverage report that says which lines of a card do nothing.
- Two test screens, one for decks and one for the rules.

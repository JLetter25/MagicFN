# ManaFN

A Unity game for playing the Commander format of Magic: The Gathering with 2 to 4 players. You play against basic
bots, with friends on other computers, or both. Unity version: **6000.7.1f1**. The language
is C# 9.

`README.md` says what works and how to run it, and `CHANGELOG.md` what each version contains and how versions are numbered.
When a change affects either one, update it in the same commit: add a line under Unreleased in `CHANGELOG.md`.

## The goal

A desktop client for Commander only, automated like MTG Arena or YGO Omega: the game enforces the rules and carries out
the cards. It is **not** a manual tabletop where players move cards themselves. Decks come from Archidekt links, and card
data and images from Scryfall.

People play each other online, each at their own screen. It is **not** a game for several people at one screen.
Bots take the free places, and are there to test against. They only have to play simply, not well.

## Decisions to keep

- **Rules apart from Unity.** `Core` is plain, deterministic C#: the same seed and decks give the same game.
  `GameEngine.SubmitAction` is the only way to change a game, and `LegalActionGenerator` lists what is allowed.
- **Honest coverage.** `DeckCoverageReport` says Full, Partial or Unimplemented and names the exact lines that do
  nothing. Never let a card count as Full when a line of it does not work.
- **Reusable mechanics** instead of one-off code per card. `CardRegistry` is for cards written down by hand.
- **Loop guards stay on.** An endless loop once froze the Unity editor. `LoopGuard` ends a runaway game as a draw.
- **A mistake in one card does not end a game of people.** With `GameOptions.SkipsFaults` the engine leaves out what threw an
  exception and goes on. Tests leave it off, so that they find such mistakes. The app's log has the exception.
- **Sideboards are left out by default**, with a warning and an "Include sideboard" checkbox. Tokens are recognised by
  card type or Archidekt's own flag, not by category name, because people file real cards under "Tokens".
- **Doubtful commanders and pairings are warnings, not errors.**
- **The main menu comes first** (`MainMenu`), and only what you choose there leads to decks and players (`MatchMenu`). Javon asked for this on 2026-12-25: opening the app must
  not land in the deck choice. The version and updates are in the main menu only.
- **The menu comes before the table.** You choose a deck and look through it before any cards are dealt, and a game cannot
  start without one. Bots play practice decks unless you give them another deck.
- **Every card in the practice decks is Full**, so that a problem in a test game is not caused by a bot's card.
  `PracticeDeckTests` checks this with the official text in `PracticeCards.cs`. A new card in a deck needs its text there. The
  tests do not check color identity, so open a changed deck in the menu and see whether it is legal.
- **Bots play simply, but always finish.** Highly competent bots are for another time. From round 12 on they accept even
  trades, from 18 on they attack into full boards, and from 25 on everything attacks. See `BasicBot`.
- **Bots spread their attacks.** They attack the opponent with the most life, so that they do not all go for the person.
- **You set the pace of your own turn, and nobody passes priority by hand.** One button, named after what it does ("Go to
  Combat", "End Turn"), goes to the next part. Parts in which you can do nothing go by themselves, and a bar at the top
  always shows the current part. In every main phase it says Go to Combat as long as a combat is still to come, also one that a card has added (`GameState.CombatsAhead`,
  `LegalActionGenerator.CanGoToCombat`). Only the other button, End Turn, may go past a combat.
- **Responses are timed, and only asked for when an answer makes sense:** to counter something, when it is about your own
  things or everybody (`LegalActionGenerator.IsUsefulAnswer`), after the blocks when you are attacked, and at the end of the
  turn before yours. The cards you can use glow for 6 seconds and the game goes on by itself after that. Wait stops the time.
  "Stop at every step" (E) stops wherever you can do anything, without a time. Expect the timing to change.
- **The screen explains itself** to people who do not know the rules: `HelpPanel`, `WordHelp` for words on cards, and the reason
  why a card cannot be played (`Table.ExplainWhyNotPlay`). New mechanics that players see need a line in `WordHelp`.
- **Nobody has to guess what is going on,** as host or guest: whom the game waits for and what they decide (`Table.WaitingFor`),
  why you are asked something (`Table.Explanation`, from `QuestionHelp`), and why a card is not what is printed on it
  (`TableCard.Reasons`, from `CardReasons`, which asks `LayerSystem` and so cannot differ from the game). What others decide is
  told by its kind only, because the question may name a hidden card. `ClarityTests` checks all of this in whole games. A new
  `ChoiceType` or `StateBasedAction` needs its words there.
- **Every question is asked in one place.** `Table.GetQuestion` sorts it: answers and pictures of cards in the middle of the table, and
  what is clicked on the table beside your creatures. Each answer has to be possible there; `ClarityTests` checks that.
- **Attacks and blocks work both ways around:** creatures first and then whom, or first whom and then creatures. Any permanent
  of an opponent stands for that player. Nothing is sent before you confirm it, and arrows show it. See `CombatPicks`.
- **Animations explain the game and never decide it.** `TableMotion` compares two layouts and gets what happened between them as
  `TableEvent`s, which name no card that the viewer may not know. The game waits while cards move. The settings can turn it off.
- **Large moments look great, and simple things stay quick** (Javon, 2026-12-26). Light and sparks (`TableEffect`) only decorate: the game never waits for them, lands and abilities are quiet, and most of the
  light is under the cards, so that they can be read. The pictures of cards are not colored, cut or dissolved, because Scryfall does not allow that. All effects are our own shapes, without official symbols.
- **The camera has perspective, but looks straight down,** so what lies on the table is where it would be without it. Only `CardLift.Height` makes a card look closer. `GameTable.Project` finds where a lifted card
  is on the screen, for its texts.
- **The side panel tells what everybody did** since your last turn (`TableStory`). The full log is behind L.
- **Cards you look at are shown and not only named.** An effect that lets a player look at cards passes them to its question with `ChoiceRequest.Showing`, with a note for what was decided about each.
  `TableQuestion.Shown` has those that the viewer may see. `ShownCardTests` checks it. A new effect of this kind needs it too. Where nothing is asked, because none of the cards can be taken,
  `IGameEffects.LookAt` shows them, and only to the player who looks at them.
- **Coins and dice are shown to everybody** (Javon's test game with a friend, 2026-12-26: the result and the target were not clear). `CoinFlips` asks for the call and raises `CoinFlipped`, `RollDice` raises `DiceRolled`, and
  both say what it is for (`ChanceSubject`). `TableChance` is what the table shows of it, and `TableMotion` lets everything that follows wait until it was seen. New effects that flip or roll have to go through these two.
- **The board of a player who has lost stays on the table** (the same test game). With one player left nothing leaves the game (104.2a). Otherwise the cards are gone for the engine, and `TableGame` keeps the last
  `SeatView` of that player (`GameEngine.PlayersLeaving`), over which `GameTable.ShowVeils` lays gray glass. The pictures themselves are not changed.
- **Mats and card backs** (Javon, 2026-12-26: some that come with the game, own pictures, and everybody online sees them). `TableStyles` lists them, and their ids are saved and sent, so they never change. Javon's six mats
  are in `Resources/Mats`. The backs in `Resources/Backs` are our own drawings, because the official back of the cards must not be used. Without a choice, `FindAutomatic` takes what fits the commanders, from what
  guests know as well: one back, and the mats of all their colors, which `MatBlend` lays side by side and `MatBlender` draws as one picture. So there are no extra mats for combinations of colors, which would
  fill the choice (Javon left that to us, 2026-12-26). Every mat is darkened by its brightness (`MatShape.FindShade`), so that cards can be read on all of them.
- **Pictures of other players are not trusted.** `PictureFile.Check` accepts only a small, plain JPEG file with one picture in it, before Unity reads any of it, and `PictureExchange` gets it in small parts
  that the receiver asks for. The host passes them on. The own pictures of others can be hidden, and then guests do not even fetch them. `OnlineTests.Styles.cs` tries what a changed app could send.
- **A face-down card shows its owner's back** (`TableCard.IsTurned`), also to its controller, who reads the name on it.
- **Stats do not stop the game.** `TableStats` counts from the events of the engine. One line under the turn banner and in the side panel sums up a turn, S opens `StatsPanel`, and the end screen has the
  whole game. That it does not stop is Claude's reading of the friend's wish for "a stats screen at the end of turn" (2026-12-26). Javon has not confirmed it.
- **Cards you can play glow**, and one click plays them. Lands are tapped for mana automatically.
- **What you can choose says what it does before you choose it** (Javon, 2026-12-26: obvious to new players without holding the hand of experienced ones). A list beside the card has a line for each ability
  (`ActionRow`): price, name and the words of the card first, and what only new players need smaller below. "Explain words" in the settings turns the meaning of keywords off. What cannot be chosen now is there, too, with
  the reason. One click still plays a card that can do only one thing. `ActionFacts` in `Core` finds the facts, and `ActionDetails` adds what players read. Guests get both as text.
- **Unspent mana is shown where you would lose it,** above the main button (`GameTable.Actions.cs`), and next to every player's name. `FloatingMana` has what it may be spent on and whether it stays. Going on never asks
  whether you are sure.
- **The board is seen straight from above.** Your own cards are large enough to read, opponents are small at the top, and
  the card you point at is shown large at the side. B is the full board, 1 to 4 one player, and F a free view with zoom.
  When you suddenly need your own cards, such as for a response, the full board comes back.
- **Numbers count now.** The toughness on a creature is what is left of it this turn (`CardInstance.ToughnessLeft`), and red when it is damaged. `CardReasons` says how much damage it was.
- **Ability symbols are our own.** `AbilitySymbols` has the outlines, `AbilityBadge` draws them. Wizards' policy does not allow the official symbols. A golden edge means that another card gives the ability.
  The order of the list is sent to guests, so a change of it raises `Protocol.Version`.
- **Each kind of card has its row:** creatures, planeswalkers and battles (`SeatView.FrontRow`), other artifacts and enchantments (`SideRow`), and lands (`BackRow`). What is attached lies partly under its host
  (`TableCard.IsTucked`), on the host's side. Tokens, lands and the side row share a place when they look the same (`SeatView.FindLook`), and `Table.Divide` parts such a stack while you choose attacks and blocks.
- **Large screens show more, and not only the same in larger.** `ScreenScale` decides how many pixels a unit of the interface
  takes. The layout is made for 1920 x 1080 and up. Creatures shrink by their number, then lie in two or three rows, and never
  change because they are tapped. The table has no row for the stack: it appears at the right end of your creatures (`TableLayout`).
- **One look for all screens.** `Look.uss` has the colors, type, buttons and fields, and its first lines list the classes. Use
  them for new screens instead of new colors. The layout stays simple, with few windows, for new and experienced players.
- **Apps for friends** are made by `AppBuilder` (ManaFN > Build App for Friends), and only `GameTable` is in them. Never commit
  a build. Wizards' Fan Content Policy does not allow their cards in other games, so sharing it is Javon's choice, and Releases is the only place.
- **The game is called ManaFN** since 2026-12-26 (Javon's choice). Up to version 0.16.0 it was MagicFN, which was too close to a trademark of Wizards. The logo is a crown of three crystals, our own drawing:
  `Wordmark` in the menu, `Assets/Icon/AppIcon.png` and `.github/banner.svg`, so change all three together. The old name stays only where something depends on it: the app id, `Protocol.Greeting`, Unity's cloud project,
  and `EarlierName`, which finds decks and settings saved under it. An app that was installed before keeps its file name (`AppPlace`). The repository on GitHub was renamed after version 0.17.0, which had zip files under both names.
  GitHub forwards the old address, so never make a new repository called MagicFN. Apps up to 0.16.0 can no longer update themselves, because they accept downloads only from the old address. Newer ones find the page by its number.
- **The company name (`DefaultCompany`) and the app id (`com.jletter25.magicfn`) stay.** They name the folders with saved decks,
  so other names would lose them. On a Mac the app and the Unity editor have different folders, so each has its own decks.
- **The app updates itself from GitHub Releases.** Javon chose on 2026-12-25 that finished versions go on that public page. `Updater` in
  `Services/Updates` does it, `ReleasePage` finds and checks the download, and `AppPlace` exchanges the apps with a script after quitting. `Tools/publish.sh`
  publishes. Betas are GitHub's pre-releases, with ordinary numbers, and `--stable` turns one into the stable version without building it again. Everything
  still goes into `main`. Betas and stable versions can play together as long as `Protocol.Version` is the same. The tag (`v0.8.0`) and the names of the zip files must stay as they are, or older apps no longer find new ones.
- **The app contacts Unity only for online play** over the internet: signing in without a name, Relay, and the message channel
  of the multiplayer package. It must not report how it is used. Its analytics are off in the settings, and `NoReports` in
  `AppBuilder.cs` turns off, in every build, the diagnostics that Unity 6.7 turns on by itself for a project that is linked to
  its cloud. Make apps with the menu item anyway, because only that adds the note and the zip file.
- **The art of commanders** stands for decks and players until there are pictures of our own. Scryfall allows art without its
  frame only with the artist's name or the full card nearby, and without other colors, blur or anything drawn over it.
  `CardArt` shows it. The background therefore takes only the colors of the commander, not the art (`BackdropPainter`).
- **Fonts and the app icon are not in Git LFS**, unlike other binary files, because they must arrive on computers without it.
- **The official rules are the default.** `MatchRules` has what players may change before a game. The engine has no clock:
  the turn timer and the time to respond are in `TableGame`, so the same actions still give the same game.
- **The lobby shows what counts.** `MatchPanel` is always in sight in `MatchMenu`, because Javon could not see what was set (2026-12-25). `MatchSettings.Describe` lists
  every rule for hosts and guests, so a new one needs a line there. The time to respond belongs to the match and is the same for everybody.
- **Brackets are an agreement and not a proof.** `CommanderBrackets` has the official rules and Game Changers of December 14, 2026, which change a few times a year.
  `BracketReport` finds only the lowest bracket that the cards allow, and the owner says the rest. Never claim more than that on the screen. Wizards names no list
  for mass land denial and extra turns, so those two were chosen by Claude. A deck above the limit cannot start, and lower brackets are always allowed.
- **A time-out gives 30 more seconds** when your turn time runs out, by itself. After the last one the turn ends, and
  `BasicBot` answers open questions. This meaning was chosen by Claude, so it may change.
- **No controls that do nothing.** Chat settings wait for a chat, and Two-Headed Giant for its rules.
- **One computer runs an online game.** The host has the only `GameEngine`. Every person has a `TableGame` on it, and a guest
  is sent only what their own one shows (`TableSender`) and answers with the number of an offer. So a changed app can neither
  see hidden cards nor break the rules. Guests send only the names of their cards, and the host looks them up.
- **The way to connect can be exchanged.** `IOnlineService` is all that the rest knows. `OnlineWays` lists the ones there are:
  Unity Relay for the internet (chosen because it is free for a small game, needs no server and works behind routers), and
  direct TCP for the same network. `Protocol.Version` has to go up when the messages change, or when what a guest is shown does.
- **An online game never stops for one person's screen.** It goes on while you look at the menu, the settings or an animation.
  After 60 seconds without a connection a bot plays for the player until they are back.
- **Scryfall limits:** at least 500 ms between API requests, 75 cards per batch, a 30-second pause after HTTP 429, and
  its required headers. Data is cached on disk. Do not crop or cover the artist and copyright lines on card images.
- **Damage to several blockers** is divided freely, as in the current rules. There is no blocker order.
- Work in small steps, with tests, and without compiler errors or warnings.

## Roadmap

| Step | What | Status |
| --- | --- | --- |
| 1 | Deck import, card data and images, deck validation | Done |
| 2 | Rules engine: turns, priority, stack, mana, combat, state-based actions | Done |
| 3A | Effects, triggers, keywords, costs, card text parser, coverage report | Done |
| 3B | Remaining mechanics and more cards | **Mostly done**, see below |
| 4 | The real client: hand fan, battlefield, stack, animations, targeting arrows, large card previews | Begun early by PR 3. A main menu, bots, the flow of a turn and a new board were added on request. The rest waits for step 3B. |
| Later | Online play | A first version: host, join with a code, drop out and come back. Not tried by two people yet. |

### Interface wishes from Javon's friend (2026-12-25)

Javon wants a simple, modern look now. Art and details made for this game come later.

| Wish | When |
| --- | --- |
| Camera views with hotkeys: full board, one player, free view | Done |
| Play mat with marked card areas | Done |
| Play mat background image | Done, with card backs: see "Mats and card backs". Play Mat Picture on the Game Table object is what lies behind all mats |
| Avatar (profile picture) | The art of the player's commander, or a picture (Player Pictures on the Game Table object). The 2D avatars themselves: later |
| Life counter large enough for 100 | Done as a plain number. |
| Life counter themes: Swamp, a human skull with the counter in its eyes; Forest, a brown squirrel holding an acorn with the numbers on it; Island, an orange or pale crab with its pinchers up, snapping at the life; Mountain, a flaming torch with a brown oak handle; Plains, a rectangular green and black banner hanging from a bright silver handle | Later |
| 1v1 life counter that turns towards whoever looks at it | Later |
| Match settings: mulligan rules, turn timers, time-outs, banned cards, commander damage and poison (on or off, and how much) | Done in the settings |
| Free-for-all or Two-Headed Giant | Free-for-all is the game now. Two-Headed Giant: later, a large change of the rules |
| Own settings: volume, sound effects, music, and each kind of sound (creature, damage to creatures, damage to players, board wipe, instant, sorcery) | Done in the settings |
| Display: resolution and frame rate limit | Done in the settings |
| Choosing the monitor (2026-12-26) | Done in the settings, only shown when there is more than one |
| Scry shows the card, and not only its name (2026-12-26) | Done, for everything that looks at hidden cards |
| Stats at the end of a turn: cards drawn, damage dealt and taken, creatures cast, tokens made (2026-12-26) | Done, without stopping the game |
| Chat settings | Later, with a chat |

### Step 3B, checked on 2026-12-25

The rules part is done, with tests that use the official text of real cards. What is left is on the rules screen, and in
cards that need something of their own.

| Item | Status |
| --- | --- |
| Flashback, escape, retrace, jump-start, unearth | Done, also when another card grants it (Snapcaster Mage, Underworld Breach). |
| Copies of permanents, and becoming a copy later | Done |
| Copying spells and abilities, with new targets | Done, with storm, cascade and changing targets |
| Delayed triggers ("at the beginning of the next end step / upkeep / combat") | Done |
| Delve, convoke, improvise, cascade | Done |
| Changeling, and "choose a creature type" | Done |
| Vehicles and crew, hideaway, Classes | Done |
| Regeneration, phasing out, goad, emblems, extra phases, attack costs | Done |
| Monarch, city's blessing, energy, experience, the Ring, speed | Done. The table lists them in the player's details, without a place of their own. |
| Suspend, foretell, plot, miracle, impending, ninjutsu, encore, gift, spree, tiered, escalate | Done |
| Station, explore, divided damage, Roles, reconfigure, earthbend, airbend, firebending | Done |
| Rooms, preparation cards, day and night, Mounts, monstrosity, madness, dredge, multikicker, squad, casualty, emerge, Curses, coins, dice, radiation | Done, in `MechanicFamilyTests` |
| Morph, disguise, manifest, cloak | Done, in `FaceDownTests`. A face-down card is a `SpecialFace`, so everything that works with faces works with it. |
| Bestow, prototype, cleave, backup | Done, in `AlternateFaceTests`. The first three are one more `SpecialFace`, made by `AlternateFace`. |
| Dungeons, the initiative, voting | Done, in `DungeonTests` and `VoteTests`. |
| Controlling another player's turn, champion, forecast, votes for a player or creature | Done, in `ControlledTurnTests` and `RareRulesTests`. `GameState.DecisionPlayerId` is whose decision it is, and `DeciderId` who makes it. The table of whoever decides puts the controlled player's cards in front (`Table.NearSeat`). |
| Soulbond, strive, Cases, Seasons, tables of die rolls | Done, in `LateFamilyTests`. Pairs are in `CardInstance.FindPartner`. |
| Cards from the top of a library, in any combination of sentences | Done, in `LibraryPileTests`. `LibraryPile` is what the sentences are about, and `OracleParser.LibraryPiles.cs` reads them. |
| Drawing something else, casting from exile, borrowed abilities, where mana came from | Done, in `OtherWordsTests`. `Draws` asks what happens instead of a draw. |
| Mutate | Done, in `MutateTests`. The host has the merged `CopiedFace`, and the other cards lie in `ZoneType.Merged`. See `GameEngine.Merge.cs`. |
| "For each player, ... target", same names, exceptions of copies, villainous choices, suspect, total power | Done, in `WiderWordsTests`. `OracleParser.WiderWords.cs` reads them. |
| Half of what somebody has, "lesser" power or toughness, what triggers once more, behold, tokens that are Equipment or Vehicles | Done, in `NearWordsTests`. `OracleParser.NearWords.cs` and `OracleParser.NearSentences.cs` read them. |
| Craft and meld | Done, in `CraftAndMeldTests`. `MeldedCards` has the seven results, which Scryfall lists as cards of their own, and `CraftMaterials` finds what can be exiled. |
| "If you don't", one of two costs, modes after "when you do", odd and even, coins of others, additional upkeep steps | Done, in `PlainWordsTests`. `OracleParser.PlainWords.cs` and `OracleParser.PlainFamilies.cs` read them. |
| Level up, cipher and companion | Done, in `LevelCipherCompanionTests`. `Companions` checks a deck. The companion lies in the command zone with `IsCompanion`. |
| Abilities for cards in a hand or a graveyard, keywords for all spells, no lands or draws, "as though it had flash if" | Done, in `BroadWordsTests`. `OracleParser.BroadWords.cs` reads them, and `GivenAbilities` gives them to cards that are not on the battlefield. |
| Passages that only mean something as a whole, mana by a choice, additional end steps, switched off hexproof and ward, attacks by one creature | Done, in `RemainingWordsTests` and `WholeSceneTests`. `OracleParser.RemainingWords.cs` and `OracleParser.WholeScenes.cs` read them. |
| Damage as though it was not blocked, abilities for any player, effects that a player pays to ignore, what an owner may play from exile | Done, in `SharedWordsTests`. `OracleParser.SharedWords.cs` reads them. `RuleType.DamageAsUnblocked` and `ActivatedAbility.IsForOthers` are the new parts. |
| Cast from somewhere else than the hand, "then those creatures fight each other", detain, reinforce, one die more, protection that keeps Auras, "becomes unattached", mana for X counters, one creature per blocker | Done, in `ThirdSharedWordsTests`, read by `OracleParser.SharedWords.cs`. `CardBehavior.KeepsAttached`, `TriggerType.BecomesUnattached` and `RuleType.RollsOneMore` are the new parts. |
| Keywords that a card gives to other spells and cards (prowl, evoke, replicate, emerge, warp, ninjutsu, foretell, miracle, mayhem, encore), the final chapter of a Saga, exceptions of copies, renown, flanking | Done, in `MiddleWordsTests`. `OracleParser.MiddleWords.cs` and `OracleParser.MiddleSentences.cs` read them. `RuleType.SpellsHaveAbilities` and `CastingOption.Given` give ways to cast, and `GivenAbilities.Of` abilities to cards elsewhere. |
| Wordings that only seldom played cards have: clash, forage, learn, teamwork, bloodthirst, cards revealed from an opening hand, the end of a combat phase, costs for each target, and what a card remembers | Done, in `SeldomWordsTests`, read by `OracleParser.Seldom*.cs`. These rules are only used for a line that nothing else explains (`_isSeldom`): the text is read once without them, and then again with them for the lines that were missed. So they cannot change a card that already works. |
| Exchanged control and texts, costs that reveal, unattach or have two parts, taxes on blocks, "act once more" for planeswalkers, blocks that somebody else chooses, attacks that are turned around, lands with mayhem | Done, in `LastStaplesTests`, `LastTextsTests` and `LastScenesTests`. `OracleParser.LastStaples.cs`, `OracleParser.LastWords.cs` and `OracleParser.LastTexts.cs` read them. `CardInstance.ExchangeText` exchanges two texts. |
| What less played cards add to these: counters that count for something, who has to pay, cards of an opponent that you may play, "becomes" a creature and nothing else, the drawn card, what was sacrificed or spent, keywords for the first spell of a kind, costs that nobody may pay | Done, in `MoreMiddleWordsTests` (five files), read by `OracleParser.MoreMiddleWords.cs` and `OracleParser.MoreMiddleSentences.cs`. Like the ones for seldom played cards, these rules are only used for lines that nothing else explains. |
| Awaken, gravestorm, enlist, X as a loyalty cost, abilities of emblems, and about 400 more wordings of seldom played cards | Done, in `SeldomSentencesTests`, read by the newer `OracleParser.Seldom*.cs` (Deeds, Twists, Steps, Lines, Offers, Rest, Ends). Like the older ones, they are only used for lines that nothing else explains. |
| "You may X. If you do, Y" when X is impossible | Done, in `ImpossibleChoiceTests`. `Effect.IsPossible` says it, and `IfYouDo` is the cost with what follows. A new effect that can be impossible needs its own `IsPossible`, and an `Act` or `Script` its `Needs`. |
| Loyalty abilities, two-faced cards, Classes and Sagas of less played cards, revealed hands, attacks and blocks that need everybody, spells from piles of several players | Done, in `MoreMiddleWordsTests.Sixth.cs` to `.Ninth.cs`, read by `OracleParser.LateMiddle*.cs`, `OracleParser.LateWordings.cs` and `OracleParser.LateMechanics.cs`. The rules in `LateMiddle` are only used for lines that nothing else explains. |
| What was left of the seldom played cards: restarting the game, copies of cards that are not in the game, trample over planeswalkers, targets that somebody else chooses, colors and types of cards in every zone, piles that lie face down, what goes on top of a library instead of into a graveyard | Done, in `SeldomSentencesTests.Own*.cs`, `.Odd*.cs` and `RestartTests`, read by `OracleParser.SeldomOwn*.cs` and `OracleParser.SeldomRare*.cs`. `CopiesForAWhile` are copies that end, and `Origin` which card an ability came from. |
| Cards with a mechanic of their own: other tokens instead of those you create, what is chosen as something is attached, transforms or is turned face up, copies as others enter, spells that change hands, cards that look for others outside the game | Done, in `MoreMiddleWordsTests.Tenth.cs` to `.Eighteenth.cs`, read by `OracleParser.LastMiddle*.cs`, only for lines that nothing else explains. `CardBehavior.AsHappens` is for "As ... is attached", and `TokenKind` is what is created. `OutsideTheGame` finds cards that look there and find nothing (903.11). |
| Words on cards that change (Mind Bend, Artificial Evolution, Exchange of Words), and the full text or all names of other cards (Volrath's Shapeshifter, Spy Kit) | Done, in `TextChangeTests`. `CardInstance.ChangeText` reads the changed text again. |
| Mana that other cards add or change (Mirari's Wake, Fertile Ground, Mana Reflection, Contamination) | Done, in `ExtraManaTests`. `ManaUses.FindYield` is all that comes from tapping a permanent, for the player, for automatic payment and for Fellwar Stone. |
| "This way" when a milled, discarded or destroyed card went somewhere else | Done, in `MovedElsewhereTests`. `CardSnapshot.Cause` says why a card has moved. |
| Old keywords (unleash, tribute, amplify, landwalk, rampage, provoke, soulshift, ingest, surge, conspire, transfigure, absorb, frenzy, recover, ripple, epic, haunt, aura swap, fortify, fateseal, beam me up) and keywords that a card gives to spells | Done, in `RareKeywordTests`, `OldKeywordTests` and `GivenKeywordTests`. `OracleParser.RareKeywords.cs`, `OracleParser.OldFamilies.cs` and `OracleParser.GivenKeywords.cs` read them. |
| Several extra costs for one spell (601.2b), such as kicker and casualty | Done, in `PaidTogetherTests`. `CastingOption.IsInsteadOfMana` says which ones exclude each other. |
| Assist | Done, in `AssistTests` and `TableTests.Assist.cs`. `CastSpell.Assistants` names the players who may be asked, which are only people. `Announcement.Assist.cs` counts what one of them could pay, and `GameEngine.Assist.cs` asks. |
| Banding, and effects that change what blocks what | Done, in `BandingTests` and `TableTests.Banding.cs`, read by `OracleParser.Banding.cs`. `Banding` decides who may be one band and who divides damage, and `BlockScripts` has what cards do with blocks. `CombatState.IsBlocking` is what counts for "blocking creature", also when its attacker is gone. `Duration.EndOfCombat` ends with the combat phase. |
| Searching a graveyard, a hand and a library of somebody else | Done, in `ExtractionTests`, read by `OracleParser.Extractions.cs`. |
| Ability words (kinship, radiance, chroma, grandeur, federation), crimes, dilemmas, casting times, what has entered earlier in the turn, power-up, assimilate, modes that an opponent chooses, rulebreaker commanders | Done, in `AbilityWordTests`, `EarlierThisTurnTests`, `DilemmaTests`, `CastingTimeTests`, `PowerUpTests`, `AssimilationTests`, `ModeChoiceTests` and `RulebreakerTests`. An ability word is dropped while a text is read, so a new keyword that looks like one ("Power-up —") has to be known to `OracleParser`, or a line counts as Full without what the keyword means. |
| Hands and top cards of opponents that you may see | Done. They lie on the table as a pile or an open card (`TableCard.IsPile`, `SeatView.FindPile`). `CardNotes` writes on a card what it has noted. |
| Choosing a color or a card name as a card enters | Done, in `ConditionFamilyTests`. Names come from the cards that the player may know. |
| Card image preview on the rules screen | Missing there. The card table, the main menu and the import screen have one. The last two share `CardPreview`, which can be used here too. |
| Clipped card labels on the rules screen ("3 x Island") | Not changed yet |

**Coverage on 2026-12-26**, measured with official card data:

| Most played Commander cards | Full in 0.3.0 | Full now | Partial | Unimplemented |
| --- | --- | --- | --- | --- |
| First 1,050 | 984 | 1,050 | 0 | 0 |
| First 2,000 | 1,678 | 2,000 | 0 | 0 |
| First 3,500 | 2,531 | 3,500 | 0 | 0 |
| First 7,000 | not measured | 6,999 | 0 | 1 |
| First 10,500 | not measured | 10,499 | 0 | 1 |

What each of the last 3,586 new Full cards did was printed with `Commander.Tools watch` and read next to its text, and they were played
in random games. That and the tests found about two hundred errors, which are fixed. Of the older ones 84 were picked at random and read the same way, with one error. "Full" alone only means that the text was understood, so do this for new
cards. Only _____ Goblin is left, which needs a sheet of stickers. Karn, the Great Creator, Mastermind's Acquisition and other cards that look for cards outside the game are Full, because a Commander
game has none there (rule 903.11): they find nothing and do everything else. `CommanderValidator` warns about them.

### How the card table (PR 3) fits step 4

It is a step towards the client, not a manual tabletop: every move goes through the rules engine and only legal actions
are offered. It already has card images, all zones, spells on the stack, and a preview when pointing at a card. Still
missing from step 4: cards for abilities on the stack. Its first look, a
table seen at an angle and shared by all players, was replaced on request by one seen from your own seat.

## Where things stand (2026-12-26, check before relying on it)

**`main` has everything that is finished.** Pull requests 1 to 116 are all in it, together with the work that was committed
directly on the branch `claude/project-thread-4uni4w`. Start new work from `main`, and aim pull requests at `main`.

- Version 0.4.0 has everything up to pull request 17: fewer pauses, help for new players, online play, the app for friends, choosing attacks, animations, many more
  cards, better bots, the settings and the new look. `CHANGELOG.md` lists it.
- On 2026-12-25 that pull request compiled in Unity 6000.7.1f1, and all its tests passed there. The menu, the board, its
  three views and the settings were looked at in pictures from a scripted game. Nobody has tried the mouse, the keys, the
  sound or the resolution by hand yet. Unity's analyzer gives 45 warnings about static fields (UAL0010 and UAL0013).
- The richer look after 0.4.0 (commander art, the fan of cards, the end screen) was looked at the same way. Clicks, keys and an
  online table were checked there with scripted input, not by hand.
- Version 0.5.0 has pull requests 18 (the richer look), 20 (248 more cards) and 21. Pull request 20 compiled in Unity and all 1,668 tests passed
  there. Its `Protocol.Version` is 3, so it cannot join a game of 0.4.0, which has 2.
- Version 0.6.0 has pull requests 23 to 39: the fixes from Javon's first game with a friend, questions in the middle of the table, reasons for
  changed cards, the layout for 1080p to 4K, sorted settings, and many cards and rules. `Protocol.Version` is 5. Trials of the finished Mac
  app played whole games against bots and online on one Mac. Full screen on and off could not be tried on the locked Mac.
- Version 0.7.0 has pull requests 41 to 51. `Protocol.Version` is 6. They are 41 (812 cards, dungeons, votes, face-down cards), 43 (blocking
  several attackers), 44 (sentences about "this way", eminence and card names), 45 (more events, paradigm),
  46 (the last of the 1,050 most played cards), 47 (sentences that stopped many of the first 3,500),
  48 (soulbond, strive, Cases, Seasons, tables of die rolls),
  49 (cards from the top of a library, drawing something else, borrowed abilities),
  50 (mutate, and sentences about several players or things at once), and 51 (wordings close to ones that worked before).
- Version 0.8.0 has pull requests 53 to 55. `Protocol.Version` is 7. They are 53 (small faults on the screen), 54 (craft, meld, and sentences that many old
  cards share, 107 more cards) and 55 (the app updates itself). It is the first version on the Releases page.
- Version 0.9.0 has pull requests 57 (Stable or Beta in the settings) and 58, 139 more cards with level up, cipher, companion and wider sentences. `Protocol.Version` is 8.
- Version 0.10.0 has pull requests 60 (the Mac app updates itself where it was downloaded: macOS runs such an app from a hidden read-only place, and `MacPlace` finds the real
  one), 61 (the main menu) and 62 (113 more cards, with passages that are read as a whole). `Protocol.Version` is still 8. There was no 0.9.1 on the Releases page.
- Version 0.11.0 has pull request 64 (`Protocol.Version` is still 8): 36 more cards with wordings that less played cards share, among them all of two decks that are really played.
- Version 0.12.0 has pull requests 66, the lobby with the rules of the match and the brackets, and 67, 53 more cards. `Protocol.Version` is 9. The lobby was looked at in Unity at 1080p and 1440p with scripted clicks.
- Version 0.13.0 has pull requests 69 to 73. `Protocol.Version` is 10, because a guest is asked new questions. All tests passed in Unity, and it was not played by hand. They are 69 (the rules
  that `RULES.md` listed as missing or shortened: `RulesGapTests`, `OracleParser.RulesGaps.cs`), 70 (177 more cards, most of them ranked 3,501 to 7,000: `MiddleWordsTests`),
  71 (283 more cards, nearly all of them between places 7,001 and 10,500: `OracleParser.Seldom*.cs`, `SeldomWordsTests`), 72 (finished cards compared with their official rulings: `RulingTests`
  and five more classes, named at the end of `RULES.md`; and a player can control another player's turn, which nobody has looked at on the screen yet), and 73 (102 more cards, all but one
  that were left of the 3,500 most played: `OracleParser.Last*.cs`, `LastStaplesTests`, `LastTextsTests`, `LastScenesTests`).
- Version 0.14.0 has pull requests 75 to 77. `Protocol.Version` is still 10, and on the screen only `WordHelp` has more words. They are 75 (the finished cards ranked 2,001 to 3,500 compared with
  their official rulings: `RulingTests2001To2500` and three more classes, named at the end of `RULES.md`), 76 (260 more cards, nearly all of them between places 3,501 and 7,000, with a test for
  each from the official text and rulings: `OracleParser.MoreMiddle*.cs`, `MoreMiddleWordsTests`) and 77 (412 more cards, nearly all of them between places 7,001 and 10,500: `SeldomSentencesTests`
  has a test for each).
- Version 0.15.0 has pull requests 79 to 83. `Protocol.Version` is 11, so it cannot play with 0.14.0.
- Pull request 79 compares the finished cards ranked 3,501 to 7,000 with their official rulings (`RulingTests3501To4500` and two more classes, named at the end of `RULES.md`), and
  sets off triggered abilities that no test game had set off before (`QuietTriggerTests`). It changes only `Core` and tests, and nothing on the screen or in the messages.
- Pull request 80 makes 155 more cards Full, nearly all of them between places 3,501 and 7,000 (`MoreMiddleWordsTests.Sixth.cs` to `.Ninth.cs`), and asks nobody about something impossible
  (`ImpossibleChoiceTests`). On the screen only a revealed hand is new, in the details of its player (`SeatView.Details`). The messages are the same, so `Protocol.Version` stays 10.
- Pull request 81 is the skill in `.claude/skills/run-manafn`, which runs the real app without Unity.
- Pull request 82 compares the finished cards ranked 7,001 to 8,200 with their official rulings (`RulingTests7001To8200`, and `NewCardRulingTests` for the cards of pull request 76). All effects now
  draw cards in one way (`Draws`), "any number of targets" is any number, lists whose parts have words of their own are read right (`CardFilter.Kinds`), and the right player puts counters and taps
  (`WhoActsTests`). It changes only `Core` and tests. New on the screen are only the answer "All of them" and a question about who draws, which old apps can show too, so `Protocol.Version` stays 10.
- Pull request 83 makes 122 more cards Full, all but one that were left of places 7,001 to 10,500, with the rules that they need and corrections for cards that worked before (`CHANGELOG.md` lists them).
  `Protocol.Version` is 11, because a guest is asked new questions and is shown open hands and top cards.
- Version 0.16.0 has pull requests 85 to 90. `Protocol.Version` is still 11, so it can play with 0.15.0.
- Pull request 85 compares the finished cards ranked 8,201 to 9,300 with their official rulings (`RulingTests8201To9300`). When several players choose, all of them do it before
  anything happens (`Effect.ForAll`, `IGameEffects.PayTogether`, `EachUnless`). It changes only `Core`, tests and one line of `WordHelp`. The questions are of the kinds that old apps know, so
  `Protocol.Version` stays 11.
- Pull request 86 builds rules that `RULES.md` listed as missing, shortened or different: exert and enlist while attackers are declared, combat damage divided freely (`CombatChoiceTests`),
  copies with all faces (`CopiedFacesTests`, `FaceSet`), split cards and names (`SplitCardTests`, `CardNames`), the order of cards that go somewhere together (`CardOrderTests`,
  `CardOrders`), and several players who do something at once (`TogetherTests`). Every search goes through `Searching`, and tokens that are made together through `GameEngine.CreateTokens`.
  New questions are sent as text like all others, so `Protocol.Version` stays 11. The new questions were looked at with the skill `run-manafn`.
- Pull request 87 compares the finished cards ranked 9,301 to 10,500 with their official rulings (`RulingTests9301To10500`), so those of all 10,500 are read now. Attacks have to do as much as
  possible of what creatures are told (`ActionRules`), costs are worked out without the card that is cast (`GameState.Without`), permanents that enter together do not see each other as they
  enter (`GameState.Before`), counters are moved with `IGameEffects.MoveCounters`, and `DealDamage` says how much was really dealt. It changes only `Core` and tests, and guests are asked
  nothing of a new kind, so `Protocol.Version` stays 11.
- Pull request 88 lets the player whom something happens to choose between several effects that change it (616.1, `ReplacementOrderTests`). Cards that move and permanents that are destroyed are
  a `HeldEvent` until everything about them is decided (`GameEngine.Moves.cs`, `GameEngine.Replacements.cs`). Effects override `Do` instead of `Run`, see "Good to know". The questions are new kinds
  that are sent as text, so `Protocol.Version` stays 11. They were looked at with the skill `run-manafn`.
- Pull request 89 decides what becomes of damage before any of it is dealt (`GameEngine.Damage.cs`): the order of effects that change it (616.1), which damage a shield
  stops (615.7), and damage that is dealt to something else (614.9). `OracleParser.DamageForNow.cs` reads such effects from their parts, `DamageShield` is one that is used up, and
  `DamageRedirectionTests`, `DamageShieldTests` and `DamageMomentTests` follow the official rulings. `ChoiceType` has three new kinds, which are sent as text, so `Protocol.Version` stays 11.
- Pull request 90 makes 73 more cards Full, so all but one of the 10,500 most played are (`MoreMiddleWordsTests.Tenth.cs` to `.Eighteenth.cs`). With them came mana that other cards add or change
  (`ExtraManaTests`), cards that went somewhere else than into the graveyard (`MovedElsewhereTests`), other tokens instead of those you create (`TokenKind`), and cards that look for others outside the
  game. Reading a deck takes about a sixth of the time, because .NET keeps the patterns of the text reader now (`OracleParser.KeptPatterns`). Guests are asked nothing of a new kind, so `Protocol.Version`
  stays 11. The new questions were looked at with the skill `run-manafn`.
- Version 0.17.0 has pull requests 92 to 100, and is the first one called ManaFN. `Protocol.Version` is 12, so it cannot play with 0.16.0.
- Pull request 92 decides for all attackers together, and for all blockers, what they have to do (508.1d, 509.1c). `AttackDemands` and `BlockDemands` look for what meets the most demands
  without breaking a restriction, and `GainNetwork` works that out. `CombatDemandTests` compares them on random boards with a plain count of all attacks and blocks. It changes only `Core`, `Table3D/Model`
  and one line of `Client`, and guests are sent nothing new, so `Protocol.Version` stays 11.
- Pull request 93 builds more rules that `RULES.md` listed as missing or different: phasing (`PhasingTests`), who may look at hidden cards (`HiddenCardTests`), who chooses for a player who has left
  (`PlayersWhoLeftTests`, `ChoiceRequest.OrSomebodyElse`), battles without a protector, mana abilities that do more than add mana (`UnusualManaAbilityTests`, `ActivatedAbility.IsManaAbility`), draws that
  are not possible, and damage of attackers that share a blocker (`CombatDivision`). The new questions are sent as text, so `Protocol.Version` stays 11.
- Pull request 94 tests popular cards that meet (`StapleInteractionTests`), and every ability, amount and condition of the 10,500 most played cards that no test and no watched game had used
  before (`QuietPartTests`). A throwaway build that noted what was ever used found those. With them came 22 corrections, which `CHANGELOG.md` lists. It changes only `Core`, tests and
  `Commander.Tools`, and guests are asked nothing of a new kind, so `Protocol.Version` stays 11.
- Pull request 95 builds text that changes (612: `TextChange`, `CardInstance.ChangeText`, `TextChangeTests`), "when" with any condition, attacks that depend on whom you attack, sectors
  (`GameEngine.Sectors.cs`), limits for counters, and what cannot happen (614.17: `Effect.IsPossible` and `GameState.CanGainLife`). `OracleParser.RareRules.cs` has the wordings, only for lines that nothing
  else explains, and `UnusualRuleTests` and `ReplacementRuleTests` the tests. A new question (`ChoiceType.Sector`) is sent as text, so `Protocol.Version` stays 11.
- Pull request 96 is a new automatic payment: `ManaPlanner` finds the best way to pay out of all there are, and leaves as much as possible for the other cards in the hand. `ManaPlannerTests` compares it
  on random boards with a plain search through all ways, and has the official texts of about 60 cards. What a spell or an ability costs is certain before its mana is made (601.2f), and other cards change what
  mana abilities cost. On the screen only the words on the buttons of mana abilities are new, and guests are sent nothing of a new kind, so `Protocol.Version` stays 11.
- Pull request 99 makes the animations three-dimensional: `ArrowObjects`, `EffectLayer`, `TableMotion.Effects.cs` and `CardLift`. It changes only `Table3D`, and guests are sent nothing new, so
  it does not change `Protocol.Version`. It compiled in Unity together with everything up to pull request 98, including 97, and was looked at there in scripted games. The free view, the look without special effects,
  a built Mac app and a direct online game between two of them were checked with scripted play. Not tried by hand, and not measured how much work it is for the graphics card.
- Pull request 98 adds the monitor choice, pictures of the cards that a question is about, and stats, from a list of Javon's friend. `Protocol.Version` is 12, because guests are sent the shown
  cards and the numbers, so it cannot play with 0.15.0 and 0.16.0. Looked at with the skill `run-manafn`, with the new styles put in by hand, and the monitor choice with two simulated screens in Wine. Not tried on real monitors.
- Pull request 97, the battlefield that is easier to read (`BattlefieldTests`) was looked at with the skill `run-manafn`. It shares `Protocol.Version` 12 with pull request 98.
- Version 0.18.0 has pull requests 102 to 107 and 109. `Protocol.Version` is 14, so it cannot play with 0.17.0.
- Pull request 103 lets players make mana in the middle of a payment (601.2g, 605.3a, 508.1i, 509.1e) with what the game never uses by itself, such as Ashnod's Altar and storage lands, also for costs
  while something resolves and for attacks and blocks (`ManaByHandTests`). Automatic payment uses Vivi Ornitier, Pentad Prism and other cards that make mana without being tapped, and Treasures next to a
  sacrifice. The plays that need this are offered by `TableGame.PlaysByHand`. They were looked at with the skill `run-manafn`, and random games play them, too. Guests answer with the same offers and questions as
  before, so `Protocol.Version` stays 12.
- Pull request 104 builds official keywords that no card could use, several extra costs for one spell, searches in the zones of other players, and what cards ask about earlier in the turn, with a test for
  nearly every one of its 479 new cards. It also corrects who sees cards that somebody looks at. On the screen only questions, labels and lines of `WordHelp` are new, and guests are sent nothing of a new
  kind, so `Protocol.Version` stays 12. The table, the side panel and the log now say which modes were chosen for a spell (`StackItem.DescribeModes`). Looked at with the skill `run-manafn`, also peeking at a
  hand, conspire, unleash and tribute.
- Pull request 105 calls and shows coins, shows dice, and keeps the board of a player who has lost (`CoinAndDiceTests`, `LosingTests`). `Protocol.Version` is 13, because guests are sent the coins and dice, so
  `main` cannot play with 0.17.0. Looked at with the skill `run-manafn`, with the new styles put in by hand. The styles themselves have not been seen in Unity yet.
- Pull request 106 makes Stop Hosting a red button in the lobby and offers it in the main menu, too (a friend of Javon could not find it). Guests are sent nothing new. Looked at with the skill `run-manafn`,
  with the new styles put in by hand, so the styles themselves have not been seen in Unity yet.
- Pull request 107 corrects about 180 finished cards, and words that were not clear in about 200 more. Everything that was written for one card or a few was read next to the texts of the cards, and so was
  the first third of the text reader. `QuietPartTests.Second.cs` and `.Third.cs` have a test for every kind of mistake (more than 200). New are extra turns that remember who gave them (`ExtraTurn`), crewing with
  more creatures than necessary, and questions that name what they are about. Guests get them as text, so `Protocol.Version` stays 13. Not looked at on the screen, and not compiled in Unity yet.
- Pull request 109 adds mats and card backs (`TableStyleTests`, `OnlineTests.Styles.cs`): `Protocol.Version` is 14, because guests are sent what everybody has chosen. Looked at with the skill `run-manafn`, also online between two copies and with the
  file window of Windows in Wine. A built Mac app was looked at with scripted clicks: the menu, the settings and a game with three bots. The file window of macOS has not been tried.
- On 2026-12-26 everything up to pull request 109 compiled in Unity 6000.7.1f1 on the Mac, and all 18,840 tests passed there. Nobody has played it by hand yet.
- Version 0.18.0 is the last version. What came after it is in `main`, and listed under Unreleased in `CHANGELOG.md`:
- Pull request 110 builds assist, banding and effects that change blocks (`AssistTests`, `BandingTests`). New on the screen are only questions, the note "in a band with" and lines of `WordHelp`, and guests are sent
  nothing of a new kind, so `Protocol.Version` stays 14. Bands were looked at with the skill `run-manafn`.
- Pull request 112: the default mat blends the mats of all colors of a deck (`MatBlend`, `MatBlender`, `TableStyleTests`). It is worked out on every computer from the commanders, and guests are sent nothing new, so `Protocol.Version` stays
  14. Looked at with the skill `run-manafn` with one to five colors and without any, in the settings and with four players. Not compiled in Unity yet.
- Pull request 111 gives a test to every part of a finished card that no test had run at all, and to many decisions that had always gone the same way (about 170 tests in `QuietPartTests.Third.cs`). A throwaway
  build that noted for each condition in `Core` whether it was ever true and ever false found those. Counters that are put somewhere together are one event now, and "the life lost this way" is what was really
  lost. It changes only `Core` and tests, and guests are sent nothing of a new kind, so `Protocol.Version` stays 14. Not compiled in Unity yet.
- Pull request 113 makes the arrows new (`ArrowObjects`, `GameTable.Combat.cs`): a socket at the card, a shield for a block, and ends next to each other. Only `Table3D` changed, so `Protocol.Version` stays 14. They were
  looked at in Unity in scripted games: several attackers and blockers, the target of a spell, the free view, and without special effects. This also compiled pull request 110 in Unity. Not tried by hand.
- Pull request 114 shows what abilities, ways to cast and modes do before you choose them, why others are not possible, and unspent mana (`ActionFacts`, `ActionDetails`, `ActionRow`, `SymbolText`, `FloatingMana`,
  `TableTests.Details.cs`). `Protocol.Version` is 15, because guests are sent all of this, so `main` cannot play with 0.18.0. Looked at with the skill `run-manafn`, with the new styles put in by hand, so the styles themselves
  have not been seen in Unity yet. Not compiled in Unity yet.
- Pull request 115 gives every official keyword but Attractions tests of its own (`KeywordTests`, five files, and a row for each in `RULES.md`), and builds rule 201.5a, which says what a name in quotation marks means
  (`GivenByNameTests`). It changes only `Core` and tests, and guests are sent nothing of a new kind, so `Protocol.Version` stays 15. Not compiled in Unity yet.
- Pull request 116 lets the button lead to every combat that a card adds (`TableTests.Combats.cs`). Friends of Javon could not use Aggravated Assault, because End Turn was the only button
  after it. The rules were right and had tests, and only clicking through the app showed it. It also reads the last third of the text reader next to the cards (`QuietPartTests.Fourth.cs`,
  with tests for abilities that cards only have because something gives them to them), says what is on the other side of a card that may transform, and tells in the side panel what it
  became. Guests are sent one new kind of `TableEvent`, for which `Protocol.Version` 15 is enough, because no version with 15 is out yet. Looked at with the skill `run-manafn`, also online.
  Not compiled in Unity yet.
- Unity's NUnit is older than the one `dotnet test` uses. `Has.Count` on arrays, `Has.None.AnyOf`, `Has.Exactly(n).Items`, and `Does.Not.Contain` for anything but text do not work there. It also
  does not see an `int?` and an `int` inside a pair as equal, so compare with `.Value`, and give both sides of a pair the same types, also for null.
  Before a pull request with new tests, find such mistakes without Unity: `dotnet build DotNet/Commander.Tests -p:NUnitVersion=3.5.0` shows what does not compile there, also what .NET has and Unity does not, and
  `dotnet test DotNet/Commander.Tests -p:NUnitVersion=3.7.1` what fails. Version 3.5.0 itself cannot run on .NET 10.
- Check the current state with `git status`, `git log --oneline -15` and the pull requests on GitHub. Update this section
  when it changes.

## Try it

- `Assets/Scenes/GameTable.unity` is the game: press Play for the main menu, choose Play, open a deck, press Play This Deck, choose 1, 2
  or 3 bots, then Start Game. The first start downloads the bots' cards. Menu keeps the game, and Continue Game goes
  back to it from both menus. This is the only scene in the build settings.
- The Settings button or Escape opens the settings: the rules of the next match, and sound and display.
- Bot Seconds and Fixed Seed on the Game Table object change the speed of the bots and the shuffle. They count from the next
  Start Game.
- `Assets/Scenes/SampleScene.unity` is for testing: press Play for the deck import screen, then Play Game for the rules
  screen, where all cards are face up. It works without loading a deck, because empty seats get mock decks.
- Two players on one Mac: `dotnet run --project DotNet/Commander.NetPlay` plays without a screen. With screens, one plays in
  the editor and one in the built app, and joins at `localhost` after Host on This Network.
- Decks come from public Archidekt links.

A Console error about `Assets/TutorialInfo/Icons/URP.png` only means that Git LFS is not installed. It is harmless.

## Run the tests

- In Unity: Window > General > Test Runner, Edit Mode.
- Without Unity, with the .NET 10 SDK: `dotnet test DotNet/Commander.Tests`

- Coverage, missing lines, random games and bot games: `DotNet/Commander.Tools`, explained in `README.md`. After adding cards,
  put their names in a file and run `play` with it. "Full" only means that the text was understood.

The tests without Unity do not compile `Client`, `Relay` or the Unity part of `Table3D`, so changes there need a look in the app. Without Unity,
the skill in `.claude/skills/run-manafn` compiles them into the published app and plays it on Linux, with clicks and screenshots. It cannot show changed `.uss` files, scenes or prefabs. Unity
cannot run tests from the command line on a folder that the editor has open.

## Where the code is

| Folder in `Assets/Scripts` | Contents |
| --- | --- |
| `Core` | The rules engine. No Unity code. `State` is the game state, `Engine` the turns, stack, combat, legal actions, automatic mana (`Mana*.cs`), `BasicBot` and `PracticeDecks`, `Effects` what cards do, and `Cards` the parser that turns rules text into abilities (`OracleParser.*.cs`). |
| `Services` | Archidekt and Scryfall downloads, with disk caches. No Unity code. |
| `Client` | The two test screens, `DeckImportTestUI` and `RulesTestHarnessUI`, and what they share with the menu: `DeckView`, `CardPreview` and `CardArt`, which shows the art of a card. Screens build their interface in code. |
| `Table3D/Model` | What the table shows, where cards lie, and what you can do. `Table` is what the screen uses, and `TableGame` the flow of a game on this computer: what waits for you, what goes by itself and when bots act. `CombatPicks` is who attacks and blocks whom while you choose, `TableArrow` what the arrows show, `TableEvent` what happened as far as you may know it, `TableStory` tells it, `TableEnd` how the game ended for you, `PlayerStats` the numbers of a turn and a game, and `TableMotion` moves the cards by it and finds the `TableEffect`s. `GameSetup` is who plays which deck. `MatchSettings` and `LocalSettings` are the settings, `SoundCues` decides what is heard and `SoundMaker` works out the sounds. No Unity code. |
| `Table3D` | `GameTable`, which draws that model with the card prefab, `MainMenu`, the first screen, and `MatchMenu`, the lobby, where decks and players are chosen, with `MatchPanel` for the rules of the match. `PlayMat` is what the cards lie on, `GameTable.Views.cs` the views and hotkeys, and `GameTable.Combat.cs` the choice of attacks and blocks, with `ArrowObjects`. `GameTable.Story.cs` shows the animations and what happened, `GameTable.Effects.cs` with `EffectLayer` the light and sparks (drawn by `EffectMesh` and `TableEffects.shader`), and `GameTable.Help.cs` has the help and the keys for the buttons. `StatsPanel` is the window with the numbers. `StylePicker` is for choosing mats and backs, `StylePictures` loads them, and `PictureImport` opens the file window of Windows or macOS and makes a chosen picture smaller. `GameTable.Look.cs` shows the commanders, the flash when somebody is hurt, and `EndPanel`, the end of a game. `GameTable.Question.cs` shows every question for you, as `TableQuestion` sorts it, and the cards of a pile that you look through. `Backdrop` is the background. `GameTable.Online.cs` and `OnlinePanel` are for playing with friends. |
| `Network` | Online games. `OnlinePlay` is what the screens use, `HostSession` and `GuestSession` the two sides, `TableSender`, `TableReceiver` and `RemoteTable` carry the table to a guest, and `TcpService` connects directly. No Unity code. |
| `Relay` | `UnityRelay`, the connection over the internet. The only code that knows Unity's online packages. |
| `Editor` | `AppBuilder`, which makes the apps for Mac and Windows. |
| `Tests` | NUnit tests. `CardInteractionTests.cs` is for real cards that meet each other. `PracticeCardTests` plays the cards of the ready-made decks, and `SameGameTests` the same game on one computer and online. `TestGame.cs` and `TestCards.cs` are the helpers. `RealCards.cs` has the official text of about 6,400 cards and `RealTwoFacedCards.cs` that of about 300 with two faces, which all have to stay Full. `MechanicFamilyTests` plays real cards for about 45 mechanics. |

How it fits together: screens show the engine's state and submit its legal actions. Rules belong in `Core`, not in a
screen. `Core`, `Services`, `Network` and `Table3D/Model` must stay free of `UnityEngine`.

## Good to know when changing things

- `RULES.md` lists which official rules are tested, partly built, missing or left out, and the known differences. Change it
  together with the engine. Tests for a rule follow the official text, not what the engine does now.
- Rules text the parser does not understand does nothing and is reported as unsupported. Some tests require certain
  wordings to stay unsupported. `OracleParserTests` has examples.
- Cards with a text of their own are in `OracleParser.SingleCards.cs`, found by that exact text, and their longer effects in
  `Effects/SingleCards.cs`. Try a shared wording in `OracleParser.Popular.cs` first. When a card does nothing, look for the kind
  of sentence behind it, as in `OracleParser.Playtest.cs`, so that all cards with that wording work. Each new one needs a test in
  `PopularCardTests`.
- `LayerSystem` applies what cards do to other cards, in the order of rules 613.1 to 613.8. It finds out by trying whether one effect depends
  on another. `LayerSystem.Explain` lists for one permanent what was applied to it, and by which card.
- Whole families of wordings are put together from parts: events in `OracleParser.Events.cs` (who, what, to whom, from where, when)
  and rules that are always true in `OracleParser.StaticFamilies.cs`. Prefer them over single sentences. `Commander.Tools why` lists
  the parts that are not understood and how many cards miss only that. `WordingFamilyTests` plays the real cards.
- **Effects draw cards only through `Draws.Take`,** which asks what happens instead (dredge, Notion Thief, "draws two cards instead"). `IGameEffects.DrawCards` just draws. Who puts counters or taps something is
  the player who is told to (`GameEngine.DoAs`), or else whoever controls the spell, the ability or the source of the damage.
- **Attacks and blocks are made complete by the game:** `ActionRules.CompleteAttacks` and `CompleteBlocks` add what has to be done and keep as much as possible of what was chosen. A new restriction or
  demand for combat has to be known to `AttackDemands` or `BlockDemands`, too, or the game may ask for something that it then refuses.
- **Paying by itself has four parts.** `ManaUses` finds the cards that can make mana and what comes of each (`ManaSupply`), `ManaSearch` tries them, `ManaPlanner` says how much each loss weighs and what is
  left for the hand, and `Announcement` knows the price and the wishes of a spell. A card that does more with certain mana needs a line in `CardBehavior.ManaWishes`. An amount of mana that depends on the
  game needs `ManaOption.DependsOnGame`, or what is sacrificed first still counts.
- **What the game does not pay with by itself, a player can use in the middle of the payment.** `GameEngine.AskToPay` asks about it, for spells and abilities, for attacks and blocks, and for what is paid
  while something resolves. It asks nobody who could not pay in any way. `PaysByHand` of an action asks for such a payment. `ManaByHand.FindPlays` finds what a player can do only like this, or for less, and
  `ManaUses.ByHand.cs` which abilities are offered: those whose mana the cost still needs. A new payment has to go through `AskToPay`, too.
- **`GameState.Ask` answers a question that changes nothing,** such as what a player can do. What `GameState.Recall` works out meanwhile is kept until the end of it, so use both for what is slow and needed for
  many cards. `GameState.WithoutPermanents` asks what would be true if some permanents were gone.
- **Cards that move may have to wait** for a decision, such as a commander on its way to a hand, or two effects that replace the graveyard. An effect overrides `Do`, and `Effect.Run` lets
  all of it happen before the next effect. Inside one effect, write `if (c.State.IsMoveOpen) yield return null;` before you look at what it has just moved, destroyed, discarded or damaged. `HOLD=1 dotnet test`
  lets every move wait and shows where that is missing.
- **Effects create tokens through `EffectContext.CreateTokens`,** which asks what is created instead (Jinnie Fay, Moonlit Meditation). Where nobody can be asked, such as in the middle of damage that is
  prevented, `IGameEffects.DoAtOnce` starts an effect, and from its first question on it waits until there is time for it.
- **Counters that are put somewhere at the same time are one event,** also of several kinds: use `EffectContext.PutCounters`, or `IGameEffects.PutTogether` around several `AddCounters`. "One or more
  counters are put on" is `IsOncePerMoment`, and its "that many" is `OracleParser.CountersPlaced`.
- **Count what really happened.** "The life lost this way", "that many" and the like are about what became of it after everything that changes it, so an effect sets `EffectContext.LastAmount` afterwards.
  Whoever *pays* life while something resolves does it with `IGameEffects.PayLife`, and not with `ChangeLife`.
- **What a rule does later must not read `_scope`.** `_scope` says what "it" and "that creature" are while the text is read. By the time the game runs it means something
  else, so put what you need into a variable while reading. To find such mistakes, set `_scope` to null at the end of `Parse` for one run of the tests.
- **A new way to cast, mode or ability explains itself** as long as its text has the usual form. An option that is chosen while casting needs `ChoiceOption.Way` or `ChoiceOption.Mode`, or it is only a button with its
  label. Rules text with symbols belongs into a `SymbolText`, and never into a label with braces.
- **A question names what it is about:** "Copy Lightning Bolt?" and not "Copy it?". `OracleParser.Questions.cs` makes it from the sentence on the card (`AskWhether`, `WithNames`), and `Question` fills in the
  names when it is asked. An effect that asks takes a `Question` and not a text.
- **What somebody did belongs to whoever and whatever it was then** (113.7a, 400.7). `TriggerEvent.SourceThen` is the source as it was when it dealt damage, `EffectContext.WasDoneBySource` says whether this very
  permanent did something, `StackItem.FindSource` finds what an ability came from, and `OracleParser.Together` which creatures attacked together with this trigger. Do not look at what is there now.
- **Lasting effects change only permanents** (`ChangeUntilEot`), and colors of spells. What gives something to cards in a hand or a graveyard for a while adds a rule for exactly the cards that are
  there now, as `OracleParser.GiveInGraveyard` does.
- **A name in quotation marks is what gives the ability** (201.5a). `Normalize` writes it as "the permanent named X" and not as "~", which means the new owner of the ability. `CardInstance.Give` binds such an ability
  to the one permanent that gives it (`Ability.Giver`), and `CardBehavior.Giver` a token to what has created it. `OracleParser.FindGiver` finds it.
- **Players must never read "~",** which stands for the card's name in the parser. `TestGame.CheckWords` makes every test look for it in questions, answers and the log.
- "The chosen type" is only understood on a card that chooses a type itself: a creature type, a card type or a basic land type. On
  all others it may mean something else, so those lines stay unsupported. `CreatureTypeTests` checks this.
- A face-down card must not reveal which card it is, to the table or in any button. `TableTests` checks this.
- Every file in `Assets` needs its `.meta` file committed with it.
- Unity changes `.vscode/settings.json` and `ProjectSettings/ProjectSettings.asset` by itself, and making an app also changes
  files in `Assets/Settings` and `ProjectSettings`. Leave those edits out of commits unless they are intended.
- The repository is public. Do not commit secrets or personal details.

## Known gaps

- **Cards:** see step 3B above. "As this enters, choose a land type", with all land types, is still missing.
- **Face-down cards:** a changed app of a guest could compare the number of a face-down card with one it was shown before. The game itself shows nothing.
- **Brackets:** combos of two cards are not found, and the bracket on Archidekt is not read.
- **Roaming Throne** does not double abilities that "trigger only once each turn". No official ruling was found for this.
- **Bots** respond only to a spell on top of the stack, in a fight, when attacked, and at the end of the turn before their own.
  They do not sacrifice anything of value for an ability. Token Parade wins most often and Sparks and Spells least.
- **Table:** the stack shows only its top ability,
  a token without a printed one that looks the same has no picture (`TokenPictures`), and the monarch, city's blessing, energy, speed and the Ring are only words in the player's details.
- **Rules screen:** a creature that can block several attackers can only be given one there. The card table can do it.
- **Menus:** saved decks cannot be sorted, and you have no name of your own. Saved decks are the files in the
  deck cache, so decks loaded on the test screens are listed too. Adding a link again fetches the deck's current version.
- **Shuffles** at the table differ in every game. The seed is shown above the log. To repeat a game, enter it as
  Fixed Seed on the Game Table object and choose the same decks.
- **Online play:** when the host leaves, the game is over. The host's computer knows all cards and the seed, and the seed has
  only 32 bits, so this is for people who trust each other. Direct connections are not encrypted. There is no chat and no list
  of open games, and nobody can come into a running game who was not there at the start.

## Possible next steps (suggestions, nothing is decided)

1. Play the game and fix what looks or works wrong.
2. Finish the rules screen and the cards that are left in step 3B.
3. Continue step 4 from the main menu and the card table.

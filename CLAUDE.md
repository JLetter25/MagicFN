# MagicFN

A Unity game for playing the Commander format of Magic: The Gathering with 2 to 4 players. Players share one screen;
there is no online play and there are no computer opponents. Unity version: **6000.7.1f1**. The language is C# 9.

`README.md` was written before the card table, the main menu and the Play Game button. Where the two differ, this file
is newer.

## The goal

A desktop client for Commander only, automated like MTG Arena or YGO Omega: the game enforces the rules and carries out
the cards. It is **not** a manual tabletop where players move cards themselves. Decks come from Archidekt links, and card
data and images from Scryfall. "Built with AI" means that AI writes the code, not that the game needs an AI opponent.

## Decisions to keep

- **Rules apart from Unity.** `Core` is plain, deterministic C#: the same seed and decks give the same game.
  `GameEngine.SubmitAction` is the only way to change a game, and `LegalActionGenerator` lists what is allowed.
- **Honest coverage.** `DeckCoverageReport` says Full, Partial or Unimplemented and names the exact lines that do
  nothing. Never let a card count as Full when a line of it does not work.
- **Reusable mechanics** instead of one-off code per card. `CardRegistry` is for cards written down by hand.
- **Loop guards stay on.** An endless loop once froze the Unity editor. `LoopGuard` ends a runaway game as a draw.
- **Sideboards are left out by default**, with a warning and an "Include sideboard" checkbox. Tokens are recognised by
  card type or Archidekt's own flag, not by category name, because people file real cards under "Tokens".
- **Doubtful commanders and pairings are warnings, not errors.**
- **The menu comes before the table.** Players choose a deck and look through it before any cards are dealt. A game cannot
  start until at least one deck was chosen. Players without one get a built-in deck, and the menu says so.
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
| 3B | Remaining mechanics and more cards | **In progress**, see below |
| 4 | The real client: hand fan, battlefield, stack, animations, targeting arrows, large card previews | Begun early by PR 3. A basic main menu was added on request. The rest waits for step 3B. |

### Step 3B, checked against the combined branch on 2026-12-24

Each mechanic was checked by running real cards through the coverage report. The rest is done in this order, one item at a
time: card pictures and clipped labels on the rules screen, delayed triggers, copying spells, then delve, convoke and
cascade, then vehicles and hideaway, and last the bot games and the cards that were never cast.

| Item | Status |
| --- | --- |
| Flashback | Done in PR 4. Granting it (Snapcaster Mage) is missing. |
| Copies of permanents | Entering as a copy, and token copies: done in PR 4. Becoming a copy later (Thespian's Stage) is missing. |
| Copying spells, with new targets | Missing |
| Delayed triggers ("at the beginning of the next end step / upkeep / combat") | Missing |
| Delve, convoke, cascade | Missing |
| Changeling, and "choose a creature type" | Done, with the cards that depend on them: lords, cost reductions, mana for the chosen type, Arcane Adaptation, Roaming Throne, spells such as Kindred Dominance. "Shares a creature type" (Coat of Arms, Path of Ancestry) is missing. |
| Vehicles and crew | Missing |
| Hideaway | Missing |
| Card image preview on the rules screen | Missing there. The card table, the main menu and the import screen have one. The last two share `CardPreview`, which can be used here too. |
| Clipped card labels on the rules screen ("3 x Island") | Not changed yet |
| Check of the 207 cards that were never cast in step 3A's bot games | No record that it was done |
| Repeat of the bot games with 42 real decks | Not in the repository. `FullGameTests` plays only the built-in decks. |

At the end of 3A, cards in real decks were on average 56% Full, 27% Partial and 17% Unimplemented. PR 4 measured
differently: 607 of the 1,050 most played cards are Full, up from 576. With creature types it is 629, and 120 of 317 cards
that mention creature types are Full, up from none.

### How the card table (PR 3) fits step 4

It is a step towards the client, not a manual tabletop: every move goes through the rules engine and only legal actions
are offered. It already has card images, all zones, spells on the stack, and a preview when pointing at a card. Still
missing from step 4: animations, targeting arrows, a hand fan, and cards for abilities on the stack. Whether its look, a
table seen at an angle, is right for an Arena-style client has not been decided.

## Where things stand (2026-12-24, check before relying on it)

Four pull requests are open against `main`, and none is merged. The branch `claude/project-thread-4uni4w` has all four
together, for trying them at once. **Stay on that branch** to see everything. `main` has none of it.

| PR | Branch | Adds |
| --- | --- | --- |
| 1 | `claude/project-thread-v3ve1u` | Tests that run on GitHub without Unity (`DotNet/`), and the README |
| 2 | `claude/project-thread-qnjyqu` | Play Game button on the deck import screen, and Back to Decks |
| 3 | `claude/project-thread-f8sqgv` | The card table: `Assets/Scripts/Table3D` and `GameTable.unity` |
| 4 | `claude/project-thread-caoqc9` | More cards that work: flashback, evoke, copies, linked exile, proliferate |

- The combined branch compiled in Unity 6000.7.1f1 with all 441 Edit Mode tests passing before step 3B went on there. Since
  then the tests have been run with `dotnet test` (498 pass), but not yet in the Unity Test Runner.
- Work on step 3B and the main menu is committed directly on the combined branch, so none of the four pull requests has it.
- The table has been opened in Unity with a real deck. It looked blurry, so card images now have mipmaps and
  `PC_RPAsset` has 4x edge smoothing (MSAA). Neither that nor the main menu has been seen in Unity yet.
- If the PRs are merged one by one, PR 1 goes before PR 3. PR 3 then also needs `DotNet/Commander.Table3D.Model` and the
  reference to it in `DotNet/Commander.Tests/Commander.Tests.csproj`, or the GitHub tests do not compile. Only the
  combined branch has those.
- Check the current state with `git status`, `git log --oneline -15` and the pull requests on GitHub. Update this section
  when it changes.

## Try it

- `Assets/Scenes/GameTable.unity` is the game: press Play for the main menu, choose decks, then Start Game for the card
  table. Hands stay face down until the deciding player opens theirs. Back to Menu keeps the game, and Continue Game goes
  back to it. This scene is not in the build settings.
- `Assets/Scenes/SampleScene.unity` is for testing: press Play for the deck import screen, then Play Game for the rules
  screen, where all cards are face up. It works without loading a deck, because empty seats get mock decks.
- Decks come from public Archidekt links.

A Console error about `Assets/TutorialInfo/Icons/URP.png` only means that Git LFS is not installed. It is harmless.

## Run the tests

- In Unity: Window > General > Test Runner, Edit Mode.
- Without Unity, with the .NET 10 SDK: `dotnet test DotNet/Commander.Tests`

The second one does not compile `Client` or the Unity part of `Table3D`, so changes there need a look in Unity. Unity
cannot run tests from the command line on a folder that the editor has open.

## Where the code is

| Folder in `Assets/Scripts` | Contents |
| --- | --- |
| `Core` | The rules engine. No Unity code. `State` is the game state, `Engine` the turns, stack, combat and legal actions, `Effects` what cards do, and `Cards` the parser that turns rules text into abilities (`OracleParser.*.cs`). |
| `Services` | Archidekt and Scryfall downloads, with disk caches. No Unity code. |
| `Client` | The two test screens, `DeckImportTestUI` and `RulesTestHarnessUI`, and what they share with the menu: `DeckView` and `CardPreview`. Screens build their interface in code. |
| `Table3D/Model` | What the table shows, where cards lie, and what players can do. `GameSetup` is who plays which deck. No Unity code. |
| `Table3D` | `GameTable`, which draws that model with the card prefab, and `MainMenu`, which comes before it. |
| `Tests` | NUnit tests. `TestGame.cs` and `TestCards.cs` are the helpers. |

How it fits together: screens show the engine's state and submit its legal actions. Rules belong in `Core`, not in a
screen. `Core`, `Services` and `Table3D/Model` must stay free of `UnityEngine`.

## Good to know when changing things

- Rules text the parser does not understand does nothing and is reported as unsupported. Some tests require certain
  wordings to stay unsupported, such as "Draw two cards at the beginning of the next end step" in `OracleParserTests`.
- "The chosen type" is only understood on a card that chooses a creature type itself. On all others it may mean a color, a
  card type or a land type, so those lines stay unsupported. `CreatureTypeTests` checks this.
- A face-down card must not reveal which card it is, to the table or in any button. `TableTests` checks this.
- Every file in `Assets` needs its `.meta` file committed with it.
- Unity changes `.vscode/settings.json` and `ProjectSettings/ProjectSettings.asset` by itself. Leave those edits out of
  commits unless they are intended.
- The repository is public. Do not commit secrets or personal details.

## Known gaps

- **Cards:** see step 3B above. "As this enters, choose a color / card name / card type / land type" is still missing. Only
  creature types can be chosen. PR 4's description lists more.
- **Roaming Throne** does not double abilities that "trigger only once each turn". No official ruling was found for this.
- **Table:** cards move without animation, combat damage can only be divided in the usual way or all to one blocker, and
  abilities on the stack appear only in the side panel. Seating (opponents in a row across the top) and the layout were
  first guesses and can change.
- **Main menu:** saved decks cannot be removed or sorted, and players have no names of their own. Saved decks are the files in
  the deck cache, so decks loaded on the test screens are listed too. Adding a link again fetches the deck's current version.
- **Shuffles** at the table differ in every game. The seed is shown above the log. To repeat a game, enter it as
  Fixed Seed on the Game Table object and choose the same decks.
- **Not built:** online play and computer opponents.

## Possible next steps (suggestions, nothing is decided)

1. Play the game and fix what looks or works wrong.
2. Merge the pull requests.
3. Finish step 3B in the order given there.
4. Continue step 4 from the main menu and the card table.

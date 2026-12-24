# MagicFN

A Unity game for playing the Commander format of Magic: The Gathering with 2 to 4 players. Players share one screen;
there is no online play and there are no computer opponents yet. Unity version: **6000.7.1f1**. The language is C# 9.

`README.md` was written before the card table and the Play Game button. Where the two differ, this file is newer.

## Where things stand (2026-12-24, check before relying on it)

Four pull requests are open against `main`, and none is merged. The branch `claude/project-thread-4uni4w` has all four
together, for trying them at once. **Stay on that branch** to see everything. `main` has none of it.

| PR | Branch | Adds |
| --- | --- | --- |
| 1 | `claude/project-thread-v3ve1u` | Tests that run on GitHub without Unity (`DotNet/`), and the README |
| 2 | `claude/project-thread-qnjyqu` | Play Game button on the deck import screen, and Back to Decks |
| 3 | `claude/project-thread-f8sqgv` | The card table: `Assets/Scripts/Table3D` and `GameTable.unity` |
| 4 | `claude/project-thread-caoqc9` | More cards that work: flashback, evoke, copies, linked exile, proliferate |

- The combined branch compiles in Unity 6000.7.1f1, and all 441 Edit Mode tests pass there.
- Neither scene has been confirmed by playing it. How the table looks and how clicking feels are still open.
- If the PRs are merged one by one, PR 1 goes before PR 3. PR 3 then also needs `DotNet/Commander.Table3D.Model` and the
  reference to it in `DotNet/Commander.Tests/Commander.Tests.csproj`, or the GitHub tests do not compile. Only the
  combined branch has those.
- Check the current state with `git status`, `git log --oneline -15` and the pull requests on GitHub. Update this section
  when it changes.

## Try it

- `Assets/Scenes/SampleScene.unity`: press Play for the deck import screen, then Play Game for the rules screen, where
  all cards are face up. It works without loading a deck, because empty seats get mock decks. Loaded decks come from
  public Archidekt links.
- `Assets/Scenes/GameTable.unity`: press Play for the card table. Hands stay face down until the deciding player opens
  theirs. This scene is not in the build settings.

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
| `Client` | The two test screens: `DeckImportTestUI` and `RulesTestHarnessUI`. They build their interface in code. |
| `Table3D/Model` | What the table shows, where cards lie, and what players can do. No Unity code. |
| `Table3D` | `GameTable`, which draws that model with the card prefab. |
| `Tests` | NUnit tests. `TestGame.cs` and `TestCards.cs` are the helpers. |

How it fits together: screens show the engine's state and submit its legal actions. Rules belong in `Core`, not in a
screen. `Core`, `Services` and `Table3D/Model` must stay free of `UnityEngine`.

## Good to know when changing things

- Rules text the parser does not understand does nothing and is reported as unsupported. Some tests require certain
  wordings to stay unsupported, such as "Draw two cards at the beginning of the next end step" in `OracleParserTests`.
- A face-down card must not reveal which card it is, to the table or in any button. `TableTests` checks this.
- Every file in `Assets` needs its `.meta` file committed with it.
- Unity changes `.vscode/settings.json` and `ProjectSettings/ProjectSettings.asset` by itself. Leave those edits out of
  commits unless they are intended.
- The repository is public. Do not commit secrets or personal details.

## Known gaps

- **Cards:** 607 of the 1,050 most played Commander cards are fully understood. The biggest missing piece is "As this
  enters, choose a creature type / color / card name". PR 4's description lists the rest.
- **Table:** cards move without animation, combat damage can only be divided in the usual way or all to one blocker, and
  abilities on the stack appear only in the side panel. Seating (opponents in a row across the top) and the layout were
  first guesses and can change.
- **Decks at the table:** the table does not take over decks loaded on the import screen; it has its own deck links.
- **Not built:** online play and computer opponents.

## Possible next steps (suggestions, nothing is decided)

1. Play both scenes and fix what looks or works wrong.
2. Merge the pull requests.
3. Open the card table from Play Game, instead of the plain rules screen.
4. Support "As this enters, choose ...".

# MagicFN

[![Tests](https://github.com/JLetter25/MagicFN/actions/workflows/tests.yml/badge.svg)](https://github.com/JLetter25/MagicFN/actions/workflows/tests.yml)

A Unity project for playing the Commander format of Magic: The Gathering, for 2 to 4 players. It is in an early
stage: the rules engine and deck import work, and are used through two plain test screens.

- **Rules engine:** turns, priority, the stack, mana, combat, commander tax and commander damage. It reads each card's
  rules text and carries out the wordings it knows.
- **Deck import:** loads public decks from [Archidekt](https://archidekt.com), looks the cards up on
  [Scryfall](https://scryfall.com), and checks the deck against the Commander rules.

## Open it

1. Install Unity **6000.7.1f1** through Unity Hub, and [Git LFS](https://git-lfs.com), which the repository uses for images.
2. Clone the repository, and add its folder to Unity Hub as a project.
3. Open `Assets/Scenes/SampleScene.unity` and press Play. This shows the deck import screen.

To play a game, with every player's cards face up:

1. Make a new scene with an empty GameObject.
2. Add the component **Commander > Rules Test Harness UI** to it, and press Play.

The game starts with built-in mock decks, which need no connection. To use real decks, paste Archidekt links into the
toolbar and click **New Game**. **Coverage** lists which cards in those decks the engine can fully play.

## Run the tests

Without Unity, using the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```
dotnet test DotNet/Commander.Tests
```

GitHub Actions runs the same command on every pull request and every push to `main`. It covers `Core` and `Services`,
but does not compile `Client`, which needs Unity.

In Unity, open the Test Runner window and run the Edit Mode tests.

## Where things are

| Folder | Contents |
| --- | --- |
| `Assets/Scripts/Core` | The rules engine and card text parser. No Unity code. |
| `Assets/Scripts/Services` | Archidekt and Scryfall, with disk caches. No Unity code. |
| `Assets/Scripts/Client` | The Unity test screens. |
| `Assets/Scripts/Tests` | The tests for `Core` and `Services`. |
| `DotNet` | Project files that build and test the scripts above without Unity. |

## Not built yet

- **A real game screen.** There is no 3D table, and the rules test screen is not in any scene.
- **Online play.** All players share one screen.
- **Computer opponents.** Someone has to make every player's decisions.
- **Every card.** Rules text that the engine does not know does nothing, and is written to the game log. There are no
  copy or text-changing effects.

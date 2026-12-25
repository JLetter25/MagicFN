# MagicFN

[![Tests](https://github.com/JLetter25/MagicFN/actions/workflows/tests.yml/badge.svg)](https://github.com/JLetter25/MagicFN/actions/workflows/tests.yml)

A desktop game for playing the Commander format of Magic: The Gathering, made with Unity. You play against one to three
simple bots. The game enforces the rules and carries out the cards, so nobody moves cards by hand. Decks come from
[Archidekt](https://archidekt.com), and card data and images from [Scryfall](https://scryfall.com).

**It is an early version (0.x).** You can play a game from start to finish, but many cards only work in part or not at
all. [CHANGELOG.md](CHANGELOG.md) says which version this is and what each version contains.

## What works

| Part | State |
| --- | --- |
| Deck import | Public Archidekt decks, with a check against the Commander rules. Decks and cards are saved, so they can be opened without a connection later. |
| Rules | Turns, priority, the stack, mana, combat, state-based actions, commander tax and commander damage. [RULES.md](RULES.md) says which official rules are tested and which are missing. |
| Main menu | Saved decks, a look through each deck, and who plays which deck. |
| Card table | A full game against bots, with card images, automatic mana, and a few seconds to respond to what a bot does. |
| Bots | They play lands and spells, attack and block, use abilities, equipment and vehicles, and respond with instants and counterspells. They play simply, but they finish their games. |
| Settings | The rules of a match, such as mulligans, a turn timer, commander damage and poison, and your own volume, picture and time to respond. |
| Sound | Simple sounds and music that the game works out itself. |
| Cards | **Partly.** See below. |
| Online play | Not built. |

### Cards

The game reads each card's rules text and carries out the wordings it knows. Every card is one of these:

- **Full:** every line of its text is understood.
- **Partial:** some lines work. The others do nothing.
- **Unimplemented:** none of its text works.

Full means that the game understood the text. It does not mean that somebody tested that card.

The main menu shows these numbers for the deck that is open. To see exactly which lines of a deck do nothing, use the
**Coverage** button on the rules test screen described below. It is always up to date.

Of the 1,050 most played Commander cards, 971 were Full on December 25, 2026. Among the things that do not work yet are morph
and other face-down creatures, choosing a card name as a card enters, energy, the monarch, dungeons, dice and coins, player
Curses, multikicker, bestow, ninjutsu, madness, suspend and foretell.
[CLAUDE.md](CLAUDE.md) has the detailed list, the other known gaps and the roadmap.

## Play it

There is no finished app to download. The game runs inside the Unity editor.

1. Install Unity **6000.7.1f1** through Unity Hub.
2. Clone the repository, and add its folder to Unity Hub as a project.
3. Open `Assets/Scenes/GameTable.unity` and press Play.
4. Open a ready-made or saved deck on the left, or paste a public Archidekt link and select **Add Deck**.
5. Select **Play This Deck**, choose the number of bots, and select **Start Game**.

At the table, **B** shows the full board, **1** to **4** one player, and **F** a free view: scroll to zoom, and drag to move.
**L** shows the full log, and **Escape** opens the settings.

To attack, click a creature and then the player it should attack, or click the player first and then your creatures. Blocks
work the same way. Arrows show who goes where, and nothing happens before you press the large button.

The side panel tells what everybody did since your last turn. Point at a line to see its card.

Bots play ready-made decks unless you give them another deck. There are eight, each with a style of its own. The first game needs a connection to download cards.

### The test screens

`Assets/Scenes/SampleScene.unity` opens the deck import screen, for trying out decks and rules. **Play Game** there opens
the rules test screen, where you make every player's decisions and all cards are face up. Seats without a deck get a mock
deck.

## Run the tests

Without Unity, using the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```
dotnet test DotNet/Commander.Tests
```

In Unity, open Window > General > Test Runner and run the Edit Mode tests. They are the same tests.

They cover the rules, the cards, the deck and card downloads, and the logic of the table and the menu. The parts that draw
the screens have no tests, so changes there have to be tried in Unity.

GitHub runs the tests on every pull request and every push to `main`. It does not run them for commits pushed straight to
another branch, unless that branch has an open pull request.

## Measure cards and play test games

`DotNet/Commander.Tools` is a small program for checking many cards and games at once. It needs the .NET 10 SDK, and the first
run downloads the most played Commander cards from Scryfall.

```
cd DotNet/Commander.Tools
dotnet run -c Release -- coverage 1050 2000 3500      how many of the most played cards are Full
dotnet run -c Release -- lines 3500 lines.txt         every line of those cards that does nothing yet
dotnet run -c Release -- play 40 1                    40 games with random legal moves, starting with seed 1
dotnet run -c Release -- bots 40 1                    40 games of the bots with their own decks
```

The games are checked after every action, and the same seed gives the same game again. `play 40 1 3500 names.txt` makes half
of each deck out of the cards in a list, which is how new cards are tried out.

## Versions of the tools

| Tool | Version | Set in |
| --- | --- | --- |
| Unity | 6000.7.1f1 | `ProjectSettings/ProjectVersion.txt` |
| .NET SDK, only for tests without Unity | 10.0 | `DotNet/Commander.Tests/Commander.Tests.csproj` |
| C# | 9 | `DotNet/Directory.Build.props`, to match Unity |

[Git LFS](https://git-lfs.com) is optional for now. Only one icon of the Unity template uses it. Without it, Unity shows a
harmless error about `Assets/TutorialInfo/Icons/URP.png`.

## Where things are

| Folder | Contents |
| --- | --- |
| `Assets/Scripts/Core` | The rules engine, the card text parser and the bots. No Unity code. |
| `Assets/Scripts/Services` | Archidekt and Scryfall, with disk caches. No Unity code. |
| `Assets/Scripts/Table3D` | The card table and the main menu. The logic is in `Model`, which has no Unity code. |
| `Assets/Scripts/Client` | The two test screens, and the deck view they share with the menu. |
| `Assets/Scripts/Tests` | The tests. |
| `DotNet` | Project files that build and test the code above without Unity. |

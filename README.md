<img src=".github/banner.svg" alt="ManaFN" width="640">

# ManaFN

[![Tests](https://github.com/JLetter25/ManaFN/actions/workflows/tests.yml/badge.svg)](https://github.com/JLetter25/ManaFN/actions/workflows/tests.yml)

ManaFN (called MagicFN up to version 0.16.0) is a desktop game for playing the Commander format of Magic: The Gathering, made with Unity. You play with friends on
other computers, against simple bots, or both. The game enforces the rules and carries out the cards, so nobody moves cards by hand. Decks come from
[Archidekt](https://archidekt.com), and card data and images from [Scryfall](https://scryfall.com).

**It is an early version (0.x).** You can play a game from start to finish, but many cards only work in part or not at
all. [CHANGELOG.md](CHANGELOG.md) says which version this is and what each version contains.

## What works

| Part | State |
| --- | --- |
| Deck import | Public Archidekt decks, with a check against the Commander rules. Decks and cards are saved, so they can be opened without a connection later. |
| Rules | Turns, priority, the stack, mana, combat, state-based actions, commander tax and commander damage. [RULES.md](RULES.md) says which official rules are tested and which are missing. |
| Main menu | Play, play online, decks, settings, help, the version and updates. A screen for the match follows, with saved decks, a look through each deck, and who plays which deck. |
| Card table | A full game against bots, with card images, automatic mana, a moment to respond when an answer makes sense, and explanations for new players. |
| Bots | They play lands and spells, attack and block, use abilities, equipment and vehicles, and respond with instants and counterspells. They play simply, but they finish their games. |
| Settings | The rules of a match, such as starting life, time to respond, a bracket limit, banned cards, mulligans, a turn timer, commander damage and poison, and your own volume, picture and monitor. Mats & Backs has the play mats and card backs, also from your own pictures. The lobby shows the rules next to the deck. |
| Sound | Simple sounds and music that the game works out itself. |
| Cards | **Partly.** See below. |
| Online play | **New.** Host a game for up to three friends, or join one with a code. A lost connection can come back. See below for its limits. |

### Cards

The game reads each card's rules text and carries out the wordings it knows. Every card is one of these:

- **Full:** every line of its text is understood.
- **Partial:** some lines work. The others do nothing.
- **Unimplemented:** none of its text works.

Full means that the game understood the text. It does not mean that somebody tested that card.

**Decks** in the main menu shows these numbers for the deck that is open. To see exactly which lines of a deck do nothing, use the
**Coverage** button on the rules test screen described below. It is always up to date.

Of the 10,500 most played Commander cards, all but one were Full on December 26, 2026. _____ Goblin needs a sheet of stickers.
[CLAUDE.md](CLAUDE.md) has the detailed list, the other known gaps and the roadmap.

## Play it

Finished apps for Mac and Windows are on the [Releases](https://github.com/JLetter25/ManaFN/releases) page, from version 0.8.0 on. `Read me
first.txt` in the zip file says how to open them. After that the app updates itself: it gets a new version while you play, and installs it when
you quit. The main menu shows the version, and **Check for Updates** looks right away. When it cannot change its own folder, the main menu links to the download instead.

To run the game inside the Unity editor, which can also [make the app](#make-an-app-for-friends):

1. Install Unity **6000.7.1f1** through Unity Hub.
2. Clone the repository, and add its folder to Unity Hub as a project.
3. Open `Assets/Scenes/GameTable.unity` and press Play.
4. Select **Play**, then open a ready-made or saved deck on the left, or paste a public Archidekt link and select **Add**.
5. Select **Play This Deck**, choose the number of bots, and select **Start Game**.

At the table, **B** shows the full board, **1** to **4** one player, and **F** a free view: scroll to zoom, and drag to move.
**L** shows the full log, **S** the stats of the turn and the game, **H** how to play, and **Escape** opens the settings. **Space** presses the large button.

When somebody does something that you can answer, your cards glow for a moment. **W** stops the time. For full control, **E** makes
the game stop at every step in which you can do something, also after your own spells. It then also asks what hardly ever matters: how a creature
with trample divides its damage, and in which order cards go to the bottom of a large library.

To attack, click a creature and then the player it should attack, or click the player first and then your creatures. Blocks
work the same way. Arrows show who goes where, and nothing happens before you press the large button.

Coins and dice appear in the middle of the table for everybody, with the card they are for. When a player is out and others play on, their cards stay there in gray.

The side panel tells what everybody did since your last turn. Point at a line to see its card.

Under the large card you read why its numbers, types or abilities are not what is printed, and which of its lines do nothing in
this game yet. When the game waits for another player, it says who that is and what they are deciding.

Bots play ready-made decks unless you give them another deck. There are eight, each with a style of its own. The first game needs a connection to download cards.

### Play with friends

Everybody needs the same version of the game.

1. One of you selects **Play Online** in the main menu, enters a name and selects **Host Online**.
2. The host sends the code at the top of the screen to the others. They select **Play Online** too, enter it and select **Join**.
3. Everybody opens a deck and selects **Play This Deck**. The host sets the number of bots and the match settings, and starts.

**Host on This Network** connects computers in the same home directly. There the code is an address such as `192.168.1.20`.

When somebody loses the connection, the game waits for up to a minute, and then a bot plays for them until they are back. The
host's computer runs the game, so the game ends when the host leaves. That computer also knows all cards, so play with people
you trust. A direct connection is not encrypted. There is no chat.

**For your own copy of the project:** Host Online needs a Unity project that is linked under Edit > Project Settings >
Services, with Relay turned on for it at [cloud.unity.com](https://cloud.unity.com).

### Make an app for friends

1. In Unity, select **ManaFN > Build App for Friends** in the menu at the top. The first time takes a while.
2. The folder `Builds` opens, with a zip file for Mac and one for Windows. Send your friend the one they need.

The Windows one is only made when **Windows Build Support (Mono)** is installed: Unity Hub > Installs > Add modules.

The app is not signed by a developer known to Apple or Microsoft, so your friend gets a warning the first time. `Read me first.txt`
in the zip file says what to do:

- **Mac:** open the app once, then go to System Settings > Privacy & Security and select Open Anyway.
- **Windows:** extract the zip file, open `ManaFN.exe`, then select More info and Run anyway. With Smart App Control on,
  Windows does not allow it at all.

### Publish a new version

An app only finds versions that are on the Releases page, with both zip files. After the steps for a new version in [CHANGELOG.md](CHANGELOG.md),
with that commit on `main` and the apps made from it, run this with the [GitHub CLI](https://cli.github.com) signed in:

```
Tools/publish.sh
```

It checks that everything fits together, and shows what it publishes before it asks. Everybody's app then updates itself.

For something that should be tried first, `Tools/publish.sh --beta` publishes the version only for people who chose **Beta** in the settings.
When it is good, `Tools/publish.sh --stable 0.9.1` gives the same files to everybody. A beta has an ordinary number, such as 0.9.1, and a fixed one gets the
next number.

Think before you share it widely. The [Fan Content Policy](https://company.wizards.com/en/legal/fancontentpolicy) of Wizards of
the Coast does not allow their cards and pictures in other games, not even in free ones.

### The test screens

`Assets/Scenes/SampleScene.unity` opens the deck import screen, for trying out decks and rules. **Play Game** there opens
the rules test screen, where you make every player's decisions and all cards are face up. Seats without a deck get a mock
deck.

## Run the tests

Without Unity, using the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```
dotnet test DotNet/Commander.Tests
```

Complete online games between separate programs, one of which crashes and one of which has a bad connection, take about two
minutes:

```
dotnet run --project DotNet/Commander.NetPlay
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
dotnet run -c Release -- why 3500 why.txt             which part of those lines is not understood, and how often
dotnet run -c Release -- play 40 1                    40 games with random legal moves, starting with seed 1
dotnet run -c Release -- bots 40 1                    40 games of the bots with their own decks
dotnet run -c Release -- ignored 3500                 words of Full cards that made no difference to what the game does
dotnet run -c Release -- watch 100 0                  what each of those Full cards does in a small test game
dotnet run -c Release -- watch more 1750 0            abilities that `watch` does not set off, in two longer games
dotnet run -c Release -- watch decks                  the same for every card in the ready-made decks
dotnet run -c Release -- explain 3500 0 "Sol Ring"    what the game understood of one card
```

"Full" only means that the text was understood. `ignored`, `watch` and `explain` are there to compare it with what the card
really does. `watch more` ends with what it could not set off either (NEVER SEEN), which needs a test of its own.

With `HOLD=1` in front of `watch`, `play` or `dotnet test`, all cards that move wait as if somebody had to decide about them first. A card that then does
something else looks at the result too early.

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
| `Assets/Scripts/Table3D` | The card table and the menus. The logic is in `Model`, which has no Unity code. |
| `Assets/Scripts/Network` | Online games: the host, the guests, and direct connections. No Unity code. |
| `Assets/Scripts/Relay` | The connection through Unity's relay servers. |
| `Assets/Scripts/Client` | The two test screens, and the deck view they share with the menu. |
| `Assets/Scripts/Tests` | The tests. |
| `DotNet` | Project files that build and test the code above without Unity. |

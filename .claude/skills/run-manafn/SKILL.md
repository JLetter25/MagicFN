---
name: run-manafn
description: Build, run, start, drive, play, test and screenshot the ManaFN app on Linux without Unity. Use when asked to run ManaFN, take a screenshot of the menu or table, click through a game, check that code in Client, Table3D or Relay compiles, try an online game between two players, or see what a card does.
---

ManaFN is a Unity game, and there is no Unity here. `driver.py` takes the newest published Windows app from GitHub Releases,
compiles the C# code of this working tree into it, and runs it with Wine on a virtual screen. `Bridge.cs` is compiled in too, and
lets the driver read the screen and use the mouse. So you see the real app with your changes, and you click the real buttons.

All paths are relative to the root of the repository.

## Which way to use

| You changed | Use |
| --- | --- |
| `Core`: rules, cards, the parser, bots | [Without the app](#without-the-app-cards-and-rules), which takes seconds |
| `Client`, `Table3D`, `Relay`, `Network`, `Services` | The driver. `build` alone already shows whether it compiles, which `dotnet test` does not for most of these. |
| Pictures in a `Resources` folder | The driver. `build` copies them, and `Bridge.cs` lets the code find those that the published app does not have. |
| `.uss`, scenes, prefabs, other pictures, `Packages`, `ProjectSettings` | Only Unity can put them into an app. `build` warns when they differ from the published ones. |

## Prerequisites

Ubuntu 24.04, as root. `gh api` has to work, because it downloads the app.

```bash
apt-get update
DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends dotnet-sdk-10.0 wine wine64 openbox xdotool xvfb unzip
```

## Run (agent path)

```bash
D=.claude/skills/run-manafn/driver.py
python3 $D build                       # about 20 s. Downloads the app the first time. Again after every change of code.
python3 $D start                       # about 12 s. Returns when the main menu is there. --size 2560x1440 for others
python3 $D new-game --bots 2 --seed 7  # clicks from the main menu to the opening hand
python3 $D click "Keep this hand"
python3 $D wait                        # until the table wants something from you
python3 $D click Forest
python3 $D state                       # what is on the screen, in words
python3 $D ss table                    # prints the path of the picture. Look at it.
python3 $D speed 3
python3 $D play --turns 2 --seconds 60 # plays on by itself
python3 $D errors                      # exceptions in the log. Exit code 1 if there are any.
python3 $D stop
```

Pictures are in `/tmp/manafn-run/shots/`, and the log is `/tmp/manafn-run/players/host/player.log`. `MANAFN_RUN` moves the folder.

| Command | What it does |
| --- | --- |
| `state` | The screen, visible buttons and fields. At the table also the prompt, answers, seats, and all open cards. USABLE cards glow. |
| `click X` | A real click on the button, card, player or text called X. Names are in `state`. Says so when X is covered or disabled. |
| `point X` | Only moves the mouse there, for the large card and the word help. |
| `key X` | A key: `space`, `escape`, `h`, `l`, `b`, `2`, `f`, `e`, `w`. |
| `set FIELD VALUE` | Fills in a field from the `fields` in `state`. |
| `wait [X] [--seconds N]` | Until X can be used. Without X, until it is your move. |
| `play --turns N --seconds N` | Clicks answers, glowing cards and attacks for N of your turns. Never blocks. |
| `log` | The log of the game. |
| `ss NAME` | A screenshot. |
| `speed N`, `seed N` | Faster game time, and the shuffle of the next game. |

To attack: `click "Go to Combat"`, `click` the creature, `click "Bot 1"`, `click main-button`.

### An online game between two copies

`--as guest` is a second app with its own decks and settings.

```bash
H="python3 .claude/skills/run-manafn/driver.py"; G="$H --as guest"
$H start --size 1280x720
$G start --size 1280x720
$H click play-online; $H set online-name Hosty; $H click host-1; $H wait online-code
$G click play-online; $G set online-name Guesty; $G set online-code localhost; $G click join-game
$G wait choose-deck; $G click choose-deck
$H wait choose-deck; $H click choose-deck; $H wait start-game; $H click start-game
$G wait table-area; $G state; $G ss guest
$G stop; $H stop
```

The first game of each copy opens the help over the table: `click close-help`. `host-1` is Host on This Network. `host-0` goes through Unity's servers and was not tried here.

## Without the app: cards and rules

The first run downloads card data from Scryfall.

```bash
cd DotNet/Commander.Tools
dotnet run -c Release -- explain 100 0 "Rhystic Study"   # what the game understood of the text
dotnet run -c Release -- watch 100 0 "Rhystic Study"     # what the card does in a small game
dotnet run -c Release -- bots 2 1                        # two whole bot games, about 25 s
cd ../..
```

The first number is how many of the most played cards are searched, so raise it for a rarer card. README.md has the other commands.

## Test

```bash
dotnet test DotNet/Commander.Tests -c Release --filter "FullyQualifiedName~TableTests"
dotnet test DotNet/Commander.Tests -c Release   # all of them, about 3 minutes
```

## Run (human path)

With Unity: open `Assets/Scenes/GameTable.unity` and press Play. That is not possible here.

## Gotchas

- **Card pictures are missing** unless the network allows `cards.scryfall.io`. Cards are then colored frames with their name.
  That is not a mistake in your change. Adding decks needs `archidekt.com`; the ready-made decks work without it.
- **Light and sparks are missing** when the published app is older than `TableEffects.shader`, because only Unity can put a shader into an app. Arrows and lifted cards are there without it.
- **The version on the screen** is that of the published app, whatever the working tree is.
- **Drawing is slow without a graphics card** (6 pictures per second at 1080p), and the game counts at most 0.1 seconds per picture. The bridge therefore
  draws only every 30th frame, and all of them for a screenshot. So this cannot tell you how smooth an animation is.
- **Clicks go into Unity's Input System, but keys through `xdotool`.** Wine lacks `EnableMouseInPointer`, so a mouse from outside does
  nothing. Keys that are only given to the Input System do not reach the interface (H, L, B).
- **Of two copies, only the window in front takes clicks.** The driver brings it to the front, so do not use both at the same moment.
- **Unity finds start methods only while building**, so `build` adds `Bridge.Begin` to `RuntimeInitializeOnLoads.json`.
- **Automatic updates are turned off** by the bridge. Otherwise the app would replace your code with a newer version when it quits.
- **Time to respond runs while you think.** After 6 seconds the game goes on. `click "No limit"` in the settings stops that.
- **`Bridge.cs` is a part of `GameTable`** and uses its private fields. When you rename one, `build` names the line to change.

## Troubleshooting

- **`it looks like wine32 is missing`** from `wine`: harmless, the app is 64-bit.
- **`click X: covered by 'online'`** or another name: a window is open over it. Close that first; `state` says which `screen` it is.
- **`d3d12: failed to create D3D12 device`, `FMOD failed to initialize any audio devices`, ALSA lines**: harmless. It uses Direct3D 11, without sound.

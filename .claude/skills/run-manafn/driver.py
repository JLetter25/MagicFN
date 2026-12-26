#!/usr/bin/env python3
"""Runs the real ManaFN app without Unity or a screen, and uses it. See SKILL.md next to this file.

It takes the newest published Windows app, puts the C# code of this working tree into it, and runs that with Wine.
"""
import argparse
import glob
import json
import os
import re
import shutil
import signal
import socket
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "../../.."))
RUN = os.environ.get("MANAFN_RUN", "/tmp/manafn-run")
DISPLAY = ":77"
APP = f"{RUN}/app/ManaFN"
MANAGED = f"{APP}/ManaFN_Data/Managed"
SHOTS = f"{RUN}/shots"
# In the order in which they need each other. The names are those of the .asmdef files.
ASSEMBLIES = [
    ("Commander.Core", "Core"), ("Commander.Services", "Services"), ("Commander.Table3D.Model", "Table3D/Model"),
    ("Commander.Network", "Network"), ("Commander.Client", "Client"), ("Commander.Relay", "Relay"), ("Commander.Table3D", "Table3D"),
]


def fail(text):
    sys.exit("PROBLEM " + text)


def run(*command, **options):
    return subprocess.run(command, check=True, **options)


class App:
    """One running copy. A second one, with its own saved decks and settings, is for online games."""

    def __init__(self, name):
        self.name = name
        self.home = f"{RUN}/players/{name}"
        self.port = 7700 + sum(name.encode()) % 200
        self.log = f"{self.home}/player.log"

    def environment(self):
        # Wine only works here with a clean environment. The proxy is needed for Scryfall.
        keep = {k: v for k, v in os.environ.items() if k.lower() in ("https_proxy", "http_proxy", "no_proxy")}
        return {**keep, "PATH": "/usr/bin:/bin", "HOME": self.home, "DISPLAY": DISPLAY, "WINEPREFIX": f"{self.home}/wine",
                "WINEARCH": "win64", "WINEDEBUG": "-all", "WINEDLLOVERRIDES": "mscoree,mshtml="}

    def ask(self, do, what="", timeout=60, **more):
        timeout = max(timeout, more.get("seconds", 0) + 10)
        with socket.create_connection(("127.0.0.1", self.port), timeout=5) as line:
            line.settimeout(timeout)
            line.sendall((json.dumps({"do": do, "what": what, **more}) + "\n").encode())
            answer = line.makefile(encoding="utf-8").readline()
        if not answer:
            fail(f"the app gave no answer, see {self.log}")
        return json.loads(answer)

    def do(self, do, what="", **more):
        answer = self.click(what) if do == "click" else self.ask(do, what, **more)
        if "error" in answer:
            fail(f"{do} {what}: {answer['error']}")
        return answer

    def is_running(self):
        try:
            socket.create_connection(("127.0.0.1", self.port), timeout=1).close()
            return True
        except OSError:
            return False

    def windows(self):
        found = subprocess.run(["xdotool", "search", "--name", "^ManaFN$"], env=self.environment(), capture_output=True, text=True)
        return set(found.stdout.split())

    def focus(self):
        """Of two copies, only the one in front takes clicks and keys."""
        with open(f"{self.home}/window") as file:
            run("xdotool", "windowactivate", "--sync", file.read(), env=self.environment())

    def click(self, what):
        self.focus()
        return self.ask("click", what)

    def key(self, key):
        """Through the window system: keys that are only given to Unity do not reach its interface."""
        self.focus()
        run("xdotool", "key", "--delay", "80", {"escape": "Escape", "enter": "Return"}.get(key.lower(), key), env=self.environment())
        time.sleep(0.3)

    def picture(self, name):
        os.makedirs(SHOTS, exist_ok=True)
        path = f"{SHOTS}/{name}.png"
        self.do("picture", path)  # Wine maps / to the drive that a path without a letter is on.
        return path

    def errors(self):
        """Exceptions in the log. That pictures of cards cannot be downloaded is known and left out."""
        with open(self.log, encoding="utf-8", errors="replace") as log:
            return [line.strip() for line in log if "Exception" in line and "Could not download the image" not in line]


# ---------------------------------------------------------------- Making the app


def setup():
    """Downloads the newest published app."""
    # As this copy calls the repository: a session that began before it was renamed may only use its old name.
    origin = run("git", "-C", REPO, "remote", "get-url", "origin", capture_output=True, text=True).stdout.strip()
    github = "repos/" + "/".join(re.split("[/:]", origin.removesuffix(".git"))[-2:])
    release = json.loads(run("gh", "api", f"{github}/releases/latest", capture_output=True).stdout)
    asset = next(a for a in release["assets"] if re.fullmatch(r"ManaFN-.*-Windows\.zip", a["name"]))
    os.makedirs(RUN, exist_ok=True)
    archive = f"{RUN}/{asset['name']}"
    if not os.path.exists(archive) or os.path.getsize(archive) != asset["size"]:
        with open(archive, "wb") as file:
            run("gh", "api", f"{github}/releases/assets/{asset['id']}", "-H", "Accept: application/octet-stream", stdout=file)
    shutil.rmtree(f"{RUN}/app", ignore_errors=True)
    shutil.rmtree(f"{RUN}/original", ignore_errors=True)
    run("unzip", "-q", archive, "-d", f"{RUN}/app")
    shutil.copytree(MANAGED, f"{RUN}/original")
    with open(f"{RUN}/release", "w") as file:
        file.write(release["tag_name"])
    print(f"{release['tag_name']} is in {APP}")


def build():
    """Compiles the working tree against the app, and puts it in."""
    if not os.path.exists(f"{RUN}/release") or not os.path.exists(APP):
        setup()
    compiler = sorted(glob.glob("/usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll"))[-1]
    libraries = [f for f in glob.glob(f"{RUN}/original/*.dll") if not os.path.basename(f).startswith("Commander.")]
    out = f"{RUN}/built"
    shutil.rmtree(out, ignore_errors=True)
    os.makedirs(out)
    built = []
    for name, folder in ASSEMBLIES:
        root = f"{REPO}/Assets/Scripts/{folder}"
        sources = [f for f in glob.glob(f"{root}/**/*.cs", recursive=True) if name != "Commander.Table3D" or not f.startswith(f"{root}/Model/")]
        if name == "Commander.Table3D":
            sources.append(f"{HERE}/Bridge.cs")
        arguments = ["-nostdlib+", "-target:library", "-langversion:9.0", "-optimize+", "-debug:portable", "-nologo", "-warn:0",
                     f"-out:{out}/{name}.dll", *(f'-r:"{f}"' for f in libraries + built), *(f'"{f}"' for f in sources)]
        with open(f"{out}/{name}.rsp", "w") as file:
            file.write("\n".join(arguments))
        result = subprocess.run(["dotnet", compiler, "-noconfig", f"@{out}/{name}.rsp"], capture_output=True, text=True)
        if result.returncode != 0:
            fail(f"{name} does not compile:\n{result.stdout[:4000]}{result.stderr[:1000]}")
        built.append(f"{out}/{name}.dll")
    for file in built:
        shutil.copy(file, MANAGED)
    add_bridge()
    add_pictures()
    print(f"The code of {REPO} is in the app.")
    warn_about_assets()


def add_bridge():
    path = f"{APP}/ManaFN_Data/RuntimeInitializeOnLoads.json"
    with open(path) as file:
        methods = json.load(file)
    if not any(m["className"] == "Bridge" for m in methods["root"]):
        methods["root"].append({"assemblyName": "Commander.Table3D", "nameSpace": "Commander.Table3D", "className": "Bridge",
                                "methodName": "Begin", "loadTypes": 0, "isUnityClass": False})
        with open(path, "w") as file:
            json.dump(methods, file)


def add_pictures():
    """The pictures that the code loads by name. Bridge.cs finds them here when the app does not have them."""
    place = f"{APP}/ManaFN_Data/BridgePictures"
    shutil.rmtree(place, ignore_errors=True)
    for file in glob.glob(f"{REPO}/Assets/**/Resources/**/*.jpg", recursive=True) + glob.glob(f"{REPO}/Assets/**/Resources/**/*.png", recursive=True):
        copy = f"{place}/{file.split('/Resources/')[-1]}"
        os.makedirs(os.path.dirname(copy), exist_ok=True)
        shutil.copy(file, copy)


def warn_about_assets():
    """Only code is replaced. Everything else in the app is what was published."""
    with open(f"{RUN}/release") as file:
        tag = file.read()
    git = ["git", "-C", REPO]
    subprocess.run([*git, "fetch", "-q", "--depth=1", "origin", f"refs/tags/{tag}:refs/tags/{tag}"], capture_output=True)
    result = subprocess.run([*git, "diff", "--name-only", tag, "--", "Assets", "Packages", "ProjectSettings", ":!*.cs", ":!*.meta"], capture_output=True, text=True)
    if result.returncode != 0:
        print(f"WARNING could not compare the other files with {tag}: {result.stderr.strip()}")
    elif result.stdout:
        print(f"WARNING these differ from {tag}, and the app still has the old ones. Only Unity can put them in:\n{result.stdout}")


# ---------------------------------------------------------------- Running it


def start(app, size):
    if app.is_running():
        fail(f"'{app.name}' is running already. Use stop first.")
    if not os.path.exists(f"{RUN}/built/Commander.Table3D.dll"):
        build()
    os.makedirs(app.home, exist_ok=True)
    quiet = {"stdout": subprocess.DEVNULL, "stderr": subprocess.DEVNULL, "start_new_session": True}
    if subprocess.run(["xdotool", "getdisplaygeometry"], env=app.environment(), capture_output=True).returncode != 0:
        # A paused container ends the screen, but leaves these behind.
        for left in (f"/tmp/.X11-unix/X{DISPLAY[1:]}", f"/tmp/.X{DISPLAY[1:]}-lock"):
            if os.path.exists(left):
                os.remove(left)
        subprocess.Popen(["Xvfb", DISPLAY, "-screen", "0", "3840x2160x24"], **quiet)
        time.sleep(1)
        subprocess.Popen(["openbox"], env=app.environment(), **quiet)
    if not os.path.exists(f"{app.home}/wine/system.reg"):
        run("wineboot", "-i", env=app.environment(), stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120)
    if os.path.exists(app.log):
        os.remove(app.log)
    others = app.windows()
    width, height = size.split("x")
    process = subprocess.Popen(["wine", f"{APP}/ManaFN.exe", "-logFile", "Z:" + app.log.replace("/", "\\"), "-screen-fullscreen", "0",
                                "-screen-width", width, "-screen-height", height, "-bridge-port", str(app.port)], env=app.environment(), cwd=app.home, **quiet)
    with open(f"{app.home}/pid", "w") as file:
        file.write(str(process.pid))
    for _ in range(120):
        time.sleep(0.5)
        if app.is_running():
            app.do("wait", "play", seconds=60)
            with open(f"{app.home}/window", "w") as file:
                file.write((app.windows() - others).pop())
            print(f"'{app.name}' shows the main menu. Log: {app.log}")
            return
        if process.poll() is not None:
            break
    fail(f"the app did not start, see {app.log}")


def stop(app):
    try:
        app.ask("quit", timeout=5)
    except (OSError, SystemExit):
        pass
    time.sleep(2)
    # Its own process group, and nothing else: another copy may be running.
    if os.path.exists(f"{app.home}/pid"):
        with open(f"{app.home}/pid") as file:
            pid = int(file.read())
        try:
            os.killpg(pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
        os.remove(f"{app.home}/pid")
    print(f"'{app.name}' is stopped.")


# ---------------------------------------------------------------- Playing


def new_game(app, bots, seed):
    """From the main menu to the first question at the table, by clicking."""
    app.do("seed", str(seed))
    app.do("click", "play")
    app.do("wait", "choose-deck", seconds=60)  # The first time, the cards are downloaded.
    app.do("click", "choose-deck")
    app.do("wait", "start-game", seconds=60)
    app.do("click", f"bots-{bots}")
    app.do("click", "start-game")
    app.do("wait", "table-area", seconds=60)
    time.sleep(0.5)
    if app.do("state")["screen"] == "help":
        app.do("click", "close-help")
    app.do("wait", seconds=30)


def play(app, turns, seconds):
    """Plays your turns with real clicks: the first answer, every card that glows, every creature that can attack."""
    end = time.time() + seconds
    yours, turn, tried, repeats, last = 0, None, set(), 0, None
    while time.time() < end:
        app.do("wait", seconds=60)
        state = app.do("state")
        if state["isOver"]:
            print("The game is over.")
            return
        is_yours = state["turn"] == "Your turn"
        now = max((int(n) for n in re.findall(r"Turn (\d+):", "\n".join(app.do("log")["log"]))), default=0)
        if is_yours and now != turn:
            yours, tried, turn = yours + 1, set(), now
            if yours > turns:
                print(f"Played {turns} of your turns.")
                return
        usable = [c for c in state["cards"] if c["usable"]]
        targets = [c["name"] for c in usable if not c["picked"]]
        if "question" in state:
            answers = state["answers"]
            what = targets[0] if state["question"] == "OnTable" and targets else answers[0] if state["question"] == "Answers" else answers[0].split(": ")[-1]
        elif state["fight"] == "attack" and state["mainButton"] is None:
            what = next(s.split(":")[0] for s in state["seats"][1:] if ": out," not in s)
        elif state["fight"] == "attack" and [t for t in targets if ("attack", t) not in tried]:
            what = next(t for t in targets if ("attack", t) not in tried)
            tried.add(("attack", what))
        elif is_yours and not state["fight"] and not state["responding"] and [c for c in usable if c["zone"] in ("Hand", "Command") and (c["zone"], c["name"], state["part"]) not in tried]:
            card = next(c for c in usable if c["zone"] in ("Hand", "Command") and (c["zone"], c["name"], state["part"]) not in tried)
            what = card["name"]
            tried.add((card["zone"], what, state["part"]))
        else:
            what = "main-button"
        same = json.dumps([what, state["prompt"], state["turn"], state["part"], state["seats"], state["cards"]])
        repeats = repeats + 1 if same == last else 0
        last = same
        if repeats == 5:
            fail(f"clicking {what} changes nothing. Picture: {app.picture('stuck')}")
        print(f"{state['turn']}, {state['part']}: {what}" + (f" ({state['mainButton']})" if what == "main-button" else ""), flush=True)
        answer = app.click(what)
        # While your cards can answer something, the time can run out between looking and clicking.
        if "error" in answer and app.do("state")["prompt"] == state["prompt"]:
            fail(f"click {what}: {answer['error']}. Picture: {app.picture('stuck')}")
    print("The time is up.")


def show(state):
    cards = state.pop("cards", [])
    for key, value in state.items():
        if value not in (None, "", []):
            print(f"{key}: " + ("".join(f"\n  {v}" for v in value) if isinstance(value, list) else str(value)))
    if cards:
        print("cards:")
        for card in cards:
            extra = [f"x{card['count']}" if card["count"] > 1 else "", card["stats"], card["notes"], "tapped" if card["tapped"] else "",
                     "USABLE" if card["usable"] else "", card["picked"] or ""]
            print(f"  {card['seat']} {card['zone']}: {card['name']} " + ", ".join(e for e in extra if e))


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--as", dest="player", default="host", help="which running copy, for online games")
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("setup")
    commands.add_parser("build")
    commands.add_parser("start").add_argument("--size", default="1920x1080")
    for name in ("stop", "state", "log", "errors"):
        commands.add_parser(name)
    game = commands.add_parser("new-game")
    game.add_argument("--bots", type=int, default=1)
    game.add_argument("--seed", type=int, default=1)
    auto = commands.add_parser("play")
    auto.add_argument("--turns", type=int, default=5)
    auto.add_argument("--seconds", type=float, default=100)
    for name in ("click", "point", "key", "seed", "speed", "ss"):
        commands.add_parser(name).add_argument("what")
    field = commands.add_parser("set")
    field.add_argument("what")
    field.add_argument("value")
    wait = commands.add_parser("wait")
    wait.add_argument("what", nargs="?", default="")
    wait.add_argument("--seconds", type=float, default=30)
    options = parser.parse_args()
    app = App(options.player)
    command = options.command
    if command == "setup": setup()
    elif command == "build": build()
    elif command == "start": start(app, options.size)
    elif command == "stop": stop(app)
    elif command == "new-game": new_game(app, options.bots, options.seed)
    elif command == "play": play(app, options.turns, options.seconds)
    elif command == "state": show(app.do("state"))
    elif command == "log": print("\n".join(app.do("log")["log"]))
    elif command == "errors":
        errors = app.errors()
        print("\n".join(errors) or "No exceptions in the log.")
        sys.exit(1 if errors else 0)
    elif command == "ss": print(app.picture(options.what))
    elif command == "key": app.key(options.what)
    elif command == "set": app.do("set", options.what, value=options.value)
    elif command == "wait": app.do("wait", options.what, seconds=options.seconds)
    else: app.do(command, options.what)


if __name__ == "__main__":
    main()

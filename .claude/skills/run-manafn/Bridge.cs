// Lets driver.py look at and use the running app. It is only compiled into the test copy of the app, never into the project:
// this folder is outside Assets, so Unity does not see it.
//
// It listens on 127.0.0.1 at the port given with -bridge-port. A request is one line of JSON, {"do": "click", "what": "play"},
// and so is the answer. Being a part of GameTable, it can read what the table shows.
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Commander.Core.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    internal sealed class Bridge : MonoBehaviour
    {
        private sealed class Request
        {
            public JObject Body;
            public JObject Answer;
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim();
        }

        /// <summary>
        /// Without a graphics card a picture takes about 0.16 seconds, and the game counts at most 0.1 for it, so it would be in
        /// slow motion. Therefore only every so many frames are drawn, and all of them for a screenshot.
        /// </summary>
        private const int FramesPerPicture = 30;

        private readonly BlockingCollection<Request> _requests = new BlockingCollection<Request>();
        private GameTable _table;

        // driver.py adds this method to RuntimeInitializeOnLoads.json, because Unity only finds such methods when it builds.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Begin()
        {
            var arguments = Environment.GetCommandLineArgs();
            var place = Array.IndexOf(arguments, "-bridge-port");
            if (place < 0) return;
            Application.runInBackground = true;
            ResourcesAPI.overrideAPI = new PicturesOfTree();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var bridge = new GameObject("Bridge").AddComponent<Bridge>();
            DontDestroyOnLoad(bridge.gameObject);
            bridge.Listen(int.Parse(arguments[place + 1]));
        }

        private void Listen(int port)
        {
            _table = FindAnyObjectByType<GameTable>();
            _table.BridgeTurnOffUpdates();
            OnDemandRendering.renderFrameInterval = FramesPerPicture;
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            new Thread(() =>
            {
                while (true)
                {
                    using (var client = listener.AcceptTcpClient())
                    {
                        try
                        {
                            var reader = new StreamReader(client.GetStream());
                            var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
                            var request = new Request { Body = JObject.Parse(reader.ReadLine()) };
                            _requests.Add(request);
                            request.Done.Wait();
                            writer.WriteLine(request.Answer.ToString(Formatting.None));
                        }
                        catch (Exception e) { Debug.LogWarning("BRIDGE " + e.Message); }
                    }
                }
            }) { IsBackground = true }.Start();
            StartCoroutine(Serve());
        }

        private IEnumerator Serve()
        {
            while (true)
            {
                if (!_requests.TryTake(out var request)) { yield return null; continue; }
                request.Answer = new JObject();
                var work = Answer(request.Body, request.Answer);
                while (true)
                {
                    object step;
                    try
                    {
                        if (!work.MoveNext()) break;
                        step = work.Current;
                    }
                    catch (Exception e)
                    {
                        request.Answer["error"] = e.GetType().Name + ": " + e.Message;
                        break;
                    }
                    yield return step;
                }
                request.Done.Set();
            }
        }

        private IEnumerator Answer(JObject request, JObject answer)
        {
            var what = (string)request["what"] ?? "";
            var until = Time.realtimeSinceStartup + ((float?)request["seconds"] ?? 30);
            switch ((string)request["do"])
            {
                case "state":
                    _table.BridgeDescribe(answer);
                    var (frames, since) = (Time.frameCount, Time.realtimeSinceStartup);
                    while (Time.frameCount < frames + 5) yield return null;
                    answer["framesPerSecond"] = Mathf.Round(5 / (Time.realtimeSinceStartup - since) * 10) / 10;
                    break;
                case "log":
                    answer["log"] = new JArray(_table.BridgeLog);
                    break;
                case "click":
                case "point":
                    // Something that is about to appear or to be enabled is worth a moment.
                    Vector2? place = null;
                    string problem = null;
                    var end = Time.realtimeSinceStartup + 3;
                    do
                    {
                        var target = _table.BridgeFind(what);
                        problem = target == null ? $"nothing visible is called or says '{what}'" : null;
                        if (target != null)
                        {
                            if (target.GetFirstAncestorOfType<ScrollView>() is ScrollView list) { list.ScrollTo(target); yield return null; yield return null; }
                            place = FindPlace(target, out problem);
                        }
                        if (problem != null) yield return null;
                    } while (problem != null && Time.realtimeSinceStartup < end);
                    if (problem != null) { answer["error"] = problem; break; }
                    while (!_table.BridgeIsMainButtonReady) yield return null; // It ignores clicks right after it has changed.
                    yield return Move(place.Value, false);
                    if ((string)request["do"] == "click")
                    {
                        yield return Move(place.Value, true);
                        yield return Move(place.Value, false);
                    }
                    yield return null;
                    break;
                case "set":
                    var field = _table.BridgeRoot.Query(what).ToList().FirstOrDefault(e => e is BaseField<string> || e is BaseField<bool> || e is BaseField<int> || e is BaseField<float>) ?? throw new Exception("no field is called " + what);
                    Set(field, (string)request["value"]);
                    yield return null;
                    break;
                case "wait":
                    // For something with this name or text that can be used, or without one until the table wants something from you.
                    while (!(what.Length > 0 ? _table.BridgeFind(what)?.enabledInHierarchy == true : _table.BridgeIsYourMove))
                    {
                        if (Time.realtimeSinceStartup > until) { answer["error"] = "timed out waiting for " + (what.Length > 0 ? what : "your move"); break; }
                        yield return null;
                    }
                    break;
                case "seed":
                    _table.BridgeSeed(int.Parse(what));
                    break;
                case "speed":
                    Time.timeScale = float.Parse(what, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "picture":
                    OnDemandRendering.renderFrameInterval = 1;
                    yield return null; yield return null;
                    yield return new WaitForEndOfFrame();
                    var picture = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(what, picture.EncodeToPNG());
                    answer["size"] = $"{picture.width}x{picture.height}";
                    Destroy(picture);
                    OnDemandRendering.renderFrameInterval = FramesPerPicture;
                    break;
                case "quit":
                    Application.Quit();
                    break;
                default:
                    answer["error"] = "unknown request";
                    break;
            }
        }

        /// <summary>The middle of the element, if a click there really reaches it.</summary>
        private static Vector2? FindPlace(VisualElement target, out string problem)
        {
            if (!target.enabledInHierarchy) { problem = $"'{target.name}' is disabled"; return null; }
            var place = target.worldBound.center;
            var hit = target.panel.Pick(place);
            for (var e = hit; e != null; e = e.parent)
            {
                if (e != target) continue;
                problem = null;
                return place;
            }
            // A text that ignores the mouse is on something that does not.
            if (hit != null && target.FindCommonAncestor(hit) == hit && hit.name != "table-area") { problem = null; return place; }
            problem = $"covered by '{(hit == null ? "nothing, it is outside" : string.IsNullOrEmpty(hit.name) ? string.Join(".", hit.GetClasses()) : hit.name)}'";
            return null;
        }

        private IEnumerator Move(Vector2 place, bool isPressed)
        {
            var size = _table.BridgeRoot.panel.visualTree.worldBound.size;
            var state = new MouseState { position = new Vector2(place.x / size.x * Screen.width, (1 - place.y / size.y) * Screen.height) };
            InputSystem.QueueStateEvent(Mouse.current, isPressed ? state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left) : state);
            yield return null;
            yield return null;
        }

        private static void Set(VisualElement field, string value)
        {
            switch (field)
            {
                case BaseField<string> text: text.value = value; break;
                case BaseField<bool> toggle: toggle.value = bool.Parse(value); break;
                case BaseField<int> number: number.value = int.Parse(value); break;
                case BaseField<float> number: number.value = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                default: throw new Exception($"'{field.name}' is a {field.GetType().Name}, which has no value");
            }
        }
    }

    /// <summary>Finds pictures of the working tree that are not in the published app. driver.py puts them next to its data.</summary>
    internal sealed class PicturesOfTree : ResourcesAPI
    {
        private readonly Dictionary<string, Texture2D> _loaded = new Dictionary<string, Texture2D>();

        protected override UnityEngine.Object Load(string path, Type type)
        {
            var found = base.Load(path, type);
            if (found != null || type != typeof(Texture2D)) return found;
            if (_loaded.TryGetValue(path, out var known) && known != null) return known;
            var file = new[] { ".jpg", ".png" }.Select(e => Path.Combine(Application.dataPath, "BridgePictures", path + e)).FirstOrDefault(File.Exists);
            if (file == null) return null;
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = path, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            picture.LoadImage(File.ReadAllBytes(file), true);
            return _loaded[path] = picture;
        }
    }

    public sealed partial class GameTable
    {
        internal VisualElement BridgeRoot => _root;
        internal IEnumerable<string> BridgeLog => _game?.Log ?? new List<string>();
        internal void BridgeSeed(int seed) => fixedSeed = seed;

        /// <summary>Otherwise the test copy would replace itself with the published version.</summary>
        internal void BridgeTurnOffUpdates() => _local.UpdatesItself = false;

        internal bool BridgeIsYourMove => _isAtTable && !_motion.IsBusy && (_game.IsOver || _game.IsWaitingForYou || _game.IsResponding);

        internal bool BridgeIsMainButtonReady => !_isAtTable || Time.unscaledTime - _mainTextSince > ButtonGuard;

        private static bool IsVisible(VisualElement element)
        {
            for (var e = element; e != null; e = e.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) return false;
            }
            return element.worldBound.width > 0 && element.worldBound.height > 0;
        }

        /// <summary>By name first, then a card on the table (one that can be used, if there is one), then by what it says.</summary>
        internal VisualElement BridgeFind(string what)
        {
            bool Is(string text) => string.Equals(text?.Replace('\u00A0', ' '), what, StringComparison.OrdinalIgnoreCase);
            var named = _root.Query<VisualElement>().Where(e => Is(e.name)).ToList().FirstOrDefault(IsVisible);
            if (named != null) return named;
            // Questions and windows lie over the table, so their pictures and buttons come before the cards there.
            var texts = _root.Query<TextElement>().ToList().Where(t => !string.IsNullOrEmpty(t.text) && IsVisible(t)).ToList();
            if (_isAtTable && !IsWindowOpen)
            {
                var answer = texts.FirstOrDefault(t => _questionPlace.Contains(t) && (Is(t.text) || Is(t.text.Split(new[] { "  ", "\n" }, StringSplitOptions.None)[0])));
                if (answer != null) return answer;
                var card = _cardLabels.Where(l => l.Card != null && IsVisible(l.Root) && Is(l.Card.Name))
                    .OrderByDescending(l => l.IsGlowing).ThenByDescending(l => l.Card.SeatId == TableGame.You).FirstOrDefault();
                if (card != null) return card.Root;
                var seat = _seatLabels.FirstOrDefault(s => IsVisible(s.Root) && Is(s.Name.text));
                if (seat != null) return seat.Root;
            }
            return texts.FirstOrDefault(t => Is(t.text));
        }

        internal void BridgeDescribe(JObject answer)
        {
            answer["version"] = Application.version;
            answer["window"] = $"{Screen.width}x{Screen.height}";
            answer["screen"] = _settings.IsOpen ? "settings" : _help.IsOpen ? "help" : _onlinePanel.IsOpen ? "online" : _isAtTable ? "table" : _match.IsOpen ? "lobby" : "main menu";
            answer["buttons"] = new JArray(_root.Query<Button>().ToList().Where(IsVisible).Select(b =>
                string.Join(" ", new[] { b.name, string.IsNullOrEmpty(b.text) ? null : $"\"{b.text}\"", b.enabledInHierarchy ? null : "(disabled)" }.Where(s => !string.IsNullOrEmpty(s)))));
            var fields = _root.Query<VisualElement>().Where(e => !string.IsNullOrEmpty(e.name) && !e.name.StartsWith("unity-", StringComparison.Ordinal) &&
                (e is BaseField<string> || e is BaseField<bool> || e is BaseField<int> || e is BaseField<float>)).ToList().Where(IsVisible).ToList();
            if (fields.Count > 0) answer["fields"] = new JArray(fields.Select(f => f.name));
            if (!_isAtTable)
            {
                answer["texts"] = new JArray(_root.Query<Label>().ToList().Where(l => !string.IsNullOrEmpty(l.text) && IsVisible(l)).Select(l => l.text).Distinct());
                return;
            }
            var view = _game.GetView();
            answer["turn"] = _turn.text;
            answer["part"] = _game.Part?.ToString();
            answer["yourMove"] = BridgeIsYourMove;
            answer["isOver"] = _game.IsOver;
            answer["prompt"] = _game.Prompt;
            answer["status"] = _status.text;
            answer["waitingFor"] = _game.WaitingFor;
            answer["mainButton"] = MainButtonText;
            answer["secondButton"] = _game.SecondButton?.Text;
            answer["responding"] = _game.IsResponding;
            answer["fight"] = _game.Picks == null ? null : _game.Picks.IsAttack ? "attack" : "block";
            if (_game.GetQuestion() is TableQuestion question)
            {
                answer["question"] = question.Look.ToString();
                answer["answers"] = new JArray(question.Cards.Select(a => $"{_game.GetCard(a).Name}: {a.Text}").Concat(question.Others.Select(a => a.Text)));
            }
            answer["seats"] = new JArray(view.Seats.Select(s => $"{NameOf(s.PlayerId)}: {(s.HasLost ? "out" : s.Life + " life")}, {s.Sizes}{(s.Details.Length > 0 ? ", " + s.Details : "")}"));
            answer["stack"] = new JArray(view.StackItems.Select(i => $"{NameOf(i.PlayerId)}: {i.Text}"));
            answer["cards"] = new JArray(_cardLabels.Where(l => l.Card != null && l.Card.IsFaceUp).Select(l => new JObject
            {
                ["name"] = l.Card.Name, ["seat"] = NameOf(l.Card.SeatId), ["zone"] = l.Card.Zone.ToString(), ["count"] = l.Card.Count,
                ["stats"] = l.Card.Stats, ["notes"] = string.Join(", ", l.Card.Notes), ["tapped"] = l.Card.IsTapped, ["usable"] = l.IsGlowing, ["picked"] = _game.DescribePick(l.Card)
            }));
        }
    }
}

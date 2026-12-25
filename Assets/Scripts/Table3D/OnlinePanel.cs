using System;
using System.Collections.Generic;
using Commander.Client;
using Commander.Network;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// The window for playing with friends: your name, a game of your own that they can join, or the code of theirs. It closes
    /// by itself once that has worked. The menu for the match shows how it goes on.
    /// </summary>
    internal sealed class OnlinePanel : VisualElement
    {
        private const string StyleSheetResource = "OnlinePanel";
        private const string NameKey = "Commander.Online.Name";
        private const string CodeKey = "Commander.Online.Code";
        private const string PlayerKey = "Commander.Online.Key";
        private const string TimeKey = "Commander.Online.Time";
        private const int LongestName = 20;

        /// <summary>For how many hours you can get your place back.</summary>
        private const double KeyHours = 12;

        private readonly OnlinePlay _online;
        private readonly Func<int> _getResponseSeconds;
        private readonly TextField _name;
        private readonly TextField _code;
        private readonly List<Button> _hostButtons = new List<Button>();
        private readonly Button _join;
        private readonly Button _cancel;
        private readonly Label _status;
        private readonly Action _onReady;
        private bool _wasReady;

        /// <param name="online">Hosts and joins.</param>
        /// <param name="getResponseSeconds">Your time to respond.</param>
        /// <param name="onReady">Called once your game is open or you have joined one.</param>
        public OnlinePanel(OnlinePlay online, Func<int> getResponseSeconds, Action onReady)
        {
            _onReady = onReady;
            _online = online;
            _getResponseSeconds = getResponseSeconds;
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("window-back");
            name = "online";

            var window = this.Add(new VisualElement(), "online-window");
            window.AddToClassList("window");
            var top = window.Add(new VisualElement(), "online-top");
            top.Add(new Label("Play Online"), "title");
            top.Add(new Button(Close) { text = "Close", name = "close-online" }, "plain-button");

            window.Add(new Label("Your name"), "heading");
            _name = window.Add(new TextField { name = "online-name", maxLength = LongestName }, "text-field");
            _name.SetValueWithoutNotify(PlayerPrefs.GetString(NameKey));
            _name.SetHint("What your friends call you");
            _name.RegisterValueChangedCallback(_ => ShowState());

            var state = window.Add(new VisualElement(), "online-row");
            _status = state.Add(new Label { name = "online-status" }, "status");
            _status.AddToClassList("online-status");
            _cancel = state.Add(new Button(() =>
            {
                _online.Stop();
                ShowState();
            }) { text = "Cancel", name = "cancel-online" }, "plain-button");

            window.Add(new Label("Host a game"), "heading").AddToClassList("online-part");
            window.Add(new Label("Your computer runs the game, so it has to stay on. You get a code for your friends. Up to three can join, and bots can take the free places."), "note");
            foreach (var way in OnlineWays.All)
            {
                var row = window.Add(new VisualElement(), "online-row");
                _hostButtons.Add(row.Add(new Button(() => Host(way.Service)) { text = way.Name, name = "host-" + _hostButtons.Count }, "primary-button"));
                row.Add(new Label(way.Note), "note").AddToClassList("online-way");
            }

            window.Add(new Label("Join a friend"), "heading").AddToClassList("online-part");
            var join = window.Add(new VisualElement(), "online-row");
            _code = join.Add(new TextField { name = "online-code" }, "text-field");
            _code.SetValueWithoutNotify(PlayerPrefs.GetString(CodeKey));
            _code.SetHint("The code from the host");
            _code.RegisterValueChangedCallback(_ => ShowState());
            _code.RegisterCallback<KeyDownEvent>(e =>
            {
                if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && _join.enabledSelf) Join();
            }, TrickleDown.TrickleDown);
            _join = join.Add(new Button(Join) { text = "Join", name = "join-game" }, "primary-button");

            style.display = DisplayStyle.None;
        }

        public bool IsOpen => style.display == DisplayStyle.Flex;

        public void Open()
        {
            style.display = DisplayStyle.Flex;
            ShowState();
        }

        public void Close() => style.display = DisplayStyle.None;

        /// <summary>Call it after every change of the connection.</summary>
        public void ShowState()
        {
            var isReady = _online.IsReady;
            var isNew = isReady && !_wasReady;
            _wasReady = isReady;
            if (isNew)
            {
                Close();
                _onReady();
            }

            var canBegin = !_online.IsOn && _name.value.Trim().Length > 0;
            foreach (var button in _hostButtons) button.SetEnabled(canBegin);
            _join.SetEnabled(canBegin && _code.value.Trim().Length > 0);
            _cancel.style.display = _online.IsOn ? DisplayStyle.Flex : DisplayStyle.None;
            _status.text = _online.IsOn ? _online.Status : _online.Problem ?? (_name.value.Trim().Length > 0 ? "" : "Enter your name first.");
            _status.EnableInClassList("status--error", !_online.IsOn && _online.Problem != null);
        }

        private void Host(IOnlineService service)
        {
            Save();
            _online.Host(service, _name.value);
            ShowState();
        }

        private void Join()
        {
            var code = _code.value.Trim();
            // With the key from last time you get your place back, also after a restart or when the host has a new code.
            var hasTime = long.TryParse(PlayerPrefs.GetString(TimeKey), out var ticks);
            if (!hasTime || Math.Abs((DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)).TotalHours) > KeyHours) PlayerPrefs.SetString(PlayerKey, GuestSession.CreateKey());
            PlayerPrefs.SetString(TimeKey, DateTime.UtcNow.Ticks.ToString());
            PlayerPrefs.SetString(CodeKey, code);
            Save();
            _online.Join(OnlineWays.Find(code), code, _name.value.Trim(), PlayerPrefs.GetString(PlayerKey), _getResponseSeconds());
            ShowState();
        }

        private void Save()
        {
            PlayerPrefs.SetString(NameKey, _name.value.Trim());
            PlayerPrefs.Save();
        }
    }
}

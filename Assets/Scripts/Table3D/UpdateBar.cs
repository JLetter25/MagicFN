using System;
using Commander.Client;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>A line in the main menu about a new version of the app. It is only there when there is one.</summary>
    internal sealed class UpdateBar : VisualElement
    {
        private readonly Updater _updater;
        private readonly Func<bool> _isGameRunning;
        private readonly Action _onRestart;
        private readonly Label _title;
        private readonly Label _note;
        private readonly Button _button;
        private bool _isSure;

        /// <param name="isGameRunning">Tells whether a game would be over with a restart.</param>
        public UpdateBar(Updater updater, Func<bool> isGameRunning, Action onRestart)
        {
            _updater = updater;
            _isGameRunning = isGameRunning;
            _onRestart = onRestart;
            name = "update-bar";
            AddToClassList("home-update");
            AddToClassList("panel");
            _title = this.Add(new Label { name = "update-title" }, "strong");
            _note = this.Add(new Label { name = "update-note" }, "note");
            _note.AddToClassList("home-update-note");
            _button = this.Add(new Button(Press) { name = "update-button" }, "plain-button");
            Show(isWanted: false);
        }

        /// <param name="isWanted">False when updates are turned off.</param>
        public void Show(bool isWanted)
        {
            var state = isWanted ? _updater.State : UpdateState.None;
            var version = _updater.Version;
            if (version == null) state = UpdateState.None;
            style.display = state == UpdateState.None ? DisplayStyle.None : DisplayStyle.Flex;
            if (state == UpdateState.None) return;
            if (!_isGameRunning()) _isSure = false;
            _button.style.display = state == UpdateState.Downloading ? DisplayStyle.None : DisplayStyle.Flex;
            if (state == UpdateState.Downloading)
            {
                _title.text = $"Getting version {version}";
                _note.text = $"{Mathf.FloorToInt(_updater.Progress * 100)}%. You can play in the meantime.";
            }
            else if (state == UpdateState.Ready)
            {
                _title.text = $"Version {version} is ready";
                _note.text = _updater.GoesBack ? "The stable version takes the place of this beta when you quit." : "It is installed when you quit. Friends need the same version to play together.";
                _button.text = _isSure ? "End the Game and Restart?" : "Restart Now";
            }
            else
            {
                _title.text = _updater.GoesBack ? $"Version {version} is the stable one" : $"Version {version} is out";
                _note.text = _updater.ShouldMove ? "Quit the game, drag its app to your Applications folder and open it there. Then it can update itself."
                    : "It could not be installed by itself here. Download it, and replace your old copy with it.";
                _button.text = "Open Download Page";
            }
        }

        /// <summary>A restart takes a second click while a game is running.</summary>
        private void Press()
        {
            if (_updater.State == UpdateState.ByHand)
            {
                Application.OpenURL(ReleasePage.Address);
                return;
            }
            if (!_isSure && _isGameRunning())
            {
                _isSure = true;
                return;
            }
            _onRestart();
        }
    }
}

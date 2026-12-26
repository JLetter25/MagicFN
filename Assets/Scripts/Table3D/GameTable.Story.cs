using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // Showing what happens: cards that move, numbers for damage, whose turn begins, and the list of what everybody did.
    public sealed partial class GameTable
    {
        private const int MostStoryLines = 80;

        /// <summary>How long the name of the next player is shown when a turn begins, in seconds.</summary>
        private const float BannerTime = 1.3f;

        /// <summary>The same when the numbers of the turn before stand below it.</summary>
        private const float SummaryTime = 3;

        /// <summary>How far a number rises, in parts of the table's depth of 10.</summary>
        private const float FlashRise = 0.5f;

        private const float DamageTime = 2;

        private readonly TableMotion _motion = new TableMotion();
        private readonly List<Label> _flashLabels = new List<Label>();
        private TableStory _story;
        private int _shownStory;
        private ScrollView _storyList;
        private bool _isStoryPointedAt;
        private Label _banner;
        private Label _turnSummary;
        private float _bannerUntil;

        /// <summary>Until when a number shows how much damage a player took. The label does not say the same again.</summary>
        private readonly Dictionary<int, float> _damageShownUntil = new Dictionary<int, float>();

        // What the last picture of the table looked like, to tell a card that moves from a table that is looked at in another way.
        private (float Width, int? Seat) _shownLook;

        private void BuildBanner()
        {
            _banner = _tableArea.Add(new Label { pickingMode = PickingMode.Ignore }, "turn-banner");
            _turnSummary = _banner.Add(new Label { name = "turn-summary", pickingMode = PickingMode.Ignore }, "turn-summary");
        }

        private void BuildStory(VisualElement side)
        {
            _flashLabels.Clear();
            _shownStory = -1;
            _storyList = side.Add(new ScrollView { name = "story", horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "story");
            // The newest line is at the bottom, and stays in view when the list or its lines change their size.
            _storyList.RegisterCallback<GeometryChangedEvent>(_ => ScrollStory());
            _storyList.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => ScrollStory());
            // A line is there as a whole or not at all, instead of being cut in half.
            _storyList.verticalScroller.valueChanged += HideCutLines;
        }

        private void StartStory()
        {
            _motion.Reset();
            StartEffects();
            _story = new TableStory(TableGame.You, NameOf);
            _shownStory = -1;
            _bannerUntil = 0;
            _chanceUntil = 0;
            _damageShownUntil.Clear();
        }

        /// <summary>Takes in what happened, and starts moving the cards there.</summary>
        private void ShowEvents()
        {
            var events = _game.TakeEvents();
            _story.Add(events);
            TakeChance(events);
            var look = (_tableWidth, _view.Seat);
            _motion.Speed = _local.AnimationSpeed;
            if (_motion.Speed > 0)
            {
                foreach (var hit in events.Where(e => e.Kind == TableEventKind.Damage && e.TargetPlayerId != null)) _damageShownUntil[hit.TargetPlayerId.Value] = Time.unscaledTime + DamageTime;
            }
            _motion.Show(_layout, events, look == _shownLook);
            _shownLook = look;
            _cardObjects.Show(_motion.DrawOrder, _images, FindBack);
            ShowEffects();

            var turn = events.LastOrDefault(e => e.Kind == TableEventKind.TurnBegins);
            // With only two players the game is over, and the window at its end tells it.
            var gone = _shownView.Seats.Count(s => !s.HasLost) > 1 ? events.Where(e => e.Kind == TableEventKind.PlayerOut && e.PlayerId != TableGame.You).Select(e => NameOf(e.PlayerId)).ToList() : new List<string>();
            if (turn == null && gone.Count == 0) return;
            _banner.BringToFront(); // The labels of cards are added later.
            _banner.text = gone.Count > 0 ? $"{string.Join(" and ", gone)} {(gone.Count == 1 ? "is" : "are")} out" : turn.PlayerId == TableGame.You ? "Your turn" : $"{NameOf(turn.PlayerId)}'s turn";
            _banner.EnableInClassList("turn-banner--yours", gone.Count == 0 && turn.PlayerId == TableGame.You);
            // Only a look back at the turn, so nothing waits for it.
            var summary = events.LastOrDefault(e => e.Kind == TableEventKind.TurnEnds);
            _turnSummary.style.display = summary == null ? DisplayStyle.None : DisplayStyle.Flex;
            _turnSummary.text = summary == null ? "" : $"{(summary.PlayerId == TableGame.You ? "Your turn" : NameOf(summary.PlayerId) + "'s turn")}: {summary.Text}";
            _bannerUntil = Time.unscaledTime + (summary == null ? BannerTime : SummaryTime);
        }

        /// <summary>What changes with every picture while something moves.</summary>
        private void Animate(float seconds)
        {
            // Spells lie in the same row, and are more important.
            ShowChance();
            _banner.style.opacity = _shownView.Stack.Count > 0 || _chance != null ? 0 : Mathf.Clamp01((_bannerUntil - Time.unscaledTime) * 3);
            var before = (_motion.IsBusy, _motion.IsBeforeHit);
            if (!_motion.Tick(seconds)) return;
            if (before != (_motion.IsBusy, _motion.IsBeforeHit))
            {
                Refresh(); // Now everybody may see what came of it, or cards have arrived that were only shown on their way.
                return;
            }
            _cardObjects.Place(_motion.DrawOrder);
            PlaceLabels();
        }

        private void PlaceFlashes()
        {
            while (_flashLabels.Count < _motion.Flashes.Count) _flashLabels.Add(_tableArea.Add(new Label { pickingMode = PickingMode.Ignore }, "flash"));
            for (var i = 0; i < _flashLabels.Count; i++)
            {
                var flash = i < _motion.Flashes.Count ? _motion.Flashes[i] : null;
                var label = _flashLabels[i];
                // A shot is only a dot when there is nothing better.
                label.style.display = flash?.Part == null || (flash.Text == null && HasEffects) ? DisplayStyle.None : DisplayStyle.Flex;
                if (!(flash?.Part is float part)) continue;
                var isShot = flash.Text == null;
                label.text = flash.Text ?? "";
                label.EnableInClassList("flash--shot", isShot);
                label.EnableInClassList("flash--good", flash.IsGood);
                var place = isShot ? ToTableArea(Mathf.Lerp(flash.FromX, flash.X, part), Mathf.Lerp(flash.FromZ, flash.Z, part)) : ToTableArea(flash.X, flash.Z + FlashRise * part);
                if (float.IsNaN(place.x)) continue;
                label.style.left = place.x;
                label.style.top = place.y;
                label.style.opacity = isShot ? 1 : Mathf.Clamp01((1 - part) * 3);
            }
        }

        /// <summary>What everybody did since your last turn began. Pointing at a line shows its card.</summary>
        private void ShowStory()
        {
            if (_story.Version == _shownStory || _motion.IsBeforeHit) return;
            _shownStory = _story.Version;
            if (_isStoryPointedAt) PointAt(null, null);
            _isStoryPointedAt = false;
            _storyList.Clear();
            foreach (var line in _story.Lines.Skip(Math.Max(0, _story.Lines.Count - MostStoryLines)))
            {
                var label = _storyList.Add(new Label(line.Text), line.IsTurn ? "story-turn" : "story-line");
                label.AddToClassList("player-color-" + line.PlayerId);
                if (line.Card == null) continue;
                label.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    _isStoryPointedAt = true;
                    PointAt(null, line.Card);
                });
                label.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    _isStoryPointedAt = false;
                    PointAt(null, null);
                });
            }
        }

        private void ScrollStory()
        {
            _storyList.scrollOffset = new Vector2(0, Mathf.Max(0, _storyList.contentContainer.layout.height - _storyList.contentViewport.layout.height));
            HideCutLines(_storyList.scrollOffset.y); // The place can be the same while the lines are new.
        }

        private void HideCutLines(float top)
        {
            var bottom = top + _storyList.contentViewport.layout.height;
            foreach (var line in _storyList.contentContainer.Children())
            {
                var isCut = (line.layout.yMin < top - 1 && line.layout.yMax > top + 1) || (line.layout.yMin < bottom - 1 && line.layout.yMax > bottom + 1);
                line.style.visibility = isCut ? Visibility.Hidden : Visibility.Visible;
            }
        }
    }
}

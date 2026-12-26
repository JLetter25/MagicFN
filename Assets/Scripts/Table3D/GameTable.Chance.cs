using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // Coins and dice, in the middle of the table for everybody: who flips or rolls, for which card, what it is about, and what came of it.
    public sealed partial class GameTable
    {
        /// <summary>How long they take to go away, in seconds. The other one is how long they lie there on a table without animations.</summary>
        private const float ChanceStays = 0.3f;
        private const float StillChanceStays = 3;

        private const int MostChanceRows = 4;
        private const int MostChancePieces = 10;
        private const float LargePiece = 92;
        private const float SmallPiece = 56;

        /// <summary>More pieces than this in one row are small.</summary>
        private const int MostLargePieces = 4;

        private VisualElement _chancePlace;
        private VisualElement _chanceBox;
        private Image _chanceSource;
        private Image _chanceAim;
        private VisualElement _chanceRows;
        private IReadOnlyList<TableEvent> _chance;
        private float _chanceUntil;
        private readonly List<ChanceFace> _chanceFaces = new List<ChanceFace>();

        /// <summary>What must not be read before the coins and dice lie there.</summary>
        private readonly List<VisualElement> _chanceResults = new List<VisualElement>();

        private void BuildChance()
        {
            _chance = null;
            _chancePlace = _tableArea.Add(new VisualElement { name = "chance-place", pickingMode = PickingMode.Ignore }, "chance-place");
            _chanceBox = _chancePlace.Add(new VisualElement { name = "chance", pickingMode = PickingMode.Ignore }, "chance");
            _chanceSource = _chanceBox.Add(new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore }, "chance-card");
            _chanceRows = _chanceBox.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "chance-rows");
            _chanceAim = _chanceBox.Add(new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore }, "chance-card");
            _chancePlace.style.display = DisplayStyle.None;
        }

        /// <summary>Takes the coins and dice out of what has just happened.</summary>
        private void TakeChance(IReadOnlyList<TableEvent> events)
        {
            var chance = events.Where(e => e.Kind == TableEventKind.Chance).ToList();
            if (chance.Count == 0) return;
            _chance = chance;
            _chanceUntil = Time.unscaledTime + StillChanceStays;

            _chanceRows.Clear();
            _chanceFaces.Clear();
            _chanceResults.Clear();
            var groups = new List<List<TableEvent>>();
            foreach (var one in chance)
            {
                var group = groups.Find(g => TableChance.IsAlikeOnTable(g[0], one));
                if (group == null) groups.Add(new List<TableEvent> { one });
                else group.Add(one);
            }
            foreach (var group in groups.Skip(groups.Count - MostChanceRows)) AddChanceRow(group);
        }

        private void AddChanceRow(IReadOnlyList<TableEvent> group)
        {
            string Who(int id, string verb) => TableStory.Say(id, verb, TableGame.You, NameOf);
            var row = _chanceRows.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "chance-row");
            row.Add(new Label(TableChance.DescribeStart(group, Who)), "chance-title");
            var about = TableChance.DescribeReason(group, id => id == TableGame.You ? "you" : NameOf(id));
            if (about.Length > 0) row.Add(new Label(about), "chance-reason");
            var line = row.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "chance-pieces");
            var pieces = group.SelectMany(e => Enumerable.Range(0, e.Chance.Pieces.Count).Select(i => (Event: e, Index: i))).ToList();
            var size = pieces.Count > MostLargePieces ? SmallPiece : LargePiece;
            foreach (var (one, index) in pieces.Take(MostChancePieces))
            {
                var place = line.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "chance-piece");
                var face = new ChanceFace();
                place.Add(face);
                face.Show(one.Chance, index, size);
                _chanceFaces.Add(face);
                // Each coin of several can be for something else.
                if (group.Count > 1 && group.Any(e => e.TargetCard?.Name != group[0].TargetCard?.Name) && one.TargetCard != null) place.Add(new Label(one.TargetCard.Name), "chance-name");
            }
            if (pieces.Count > MostChancePieces) line.Add(new Label($"+{pieces.Count - MostChancePieces}"), "chance-title");
            var result = row.Add(new Label(TableChance.DescribeResult(group, Who)), "chance-result");
            var hasWon = group.Count == 1 ? group[0].Chance.HasWon : null;
            result.EnableInClassList("chance-result--won", hasWon == true);
            result.EnableInClassList("chance-result--lost", hasWon == false);
            _chanceResults.Add(result);
        }

        /// <summary>The same with every picture, because the coins turn and the images of the cards may still be on their way.</summary>
        private void ShowChance()
        {
            if (_chance == null) return;
            var now = Time.unscaledTime;
            var isNew = _motion.Chance != null;
            if (isNew) _chanceUntil = now + ChanceStays;
            // The next question comes first.
            if (now >= _chanceUntil || (!isNew && IsAsking))
            {
                _chance = null;
                _chancePlace.style.display = DisplayStyle.None;
                return;
            }
            _chancePlace.style.display = DisplayStyle.Flex;
            if (_tableArea.IndexOf(_chancePlace) != _tableArea.childCount - 1) _chancePlace.BringToFront();
            _chanceBox.style.opacity = isNew ? 1 : Mathf.Clamp01((_chanceUntil - now) * 3);
            var part = isNew ? _motion.ChancePart : 1;
            foreach (var face in _chanceFaces) face.Toss(part);
            foreach (var result in _chanceResults) result.style.visibility = part < 1 ? Visibility.Hidden : Visibility.Visible;
            ShowChanceCard(_chanceSource, _chance[0].Card, _chance.All(e => e.Card?.Name == _chance[0].Card?.Name));
            ShowChanceCard(_chanceAim, _chance[0].TargetCard, _chance.All(e => e.TargetCard?.CardIds[0] == _chance[0].TargetCard?.CardIds[0]));
        }

        private void ShowChanceCard(Image place, TableCard card, bool isForAll)
        {
            var image = card == null || !isForAll ? null : _images.Get(card);
            place.image = image;
            place.style.display = image == null ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}

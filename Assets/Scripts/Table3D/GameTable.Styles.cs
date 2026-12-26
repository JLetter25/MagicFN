using System.Collections.Generic;
using System.IO;
using System.Linq;
using Commander.Client;
using UnityEngine;

namespace Commander.Table3D
{
    // The play mats and card backs of the players.
    public sealed partial class GameTable
    {
        private StylePictures _stylePictures;
        private OwnPictures _ownPictures;
        private PlayerStyle _yourStyle = PlayerStyle.Automatic;

        /// <summary>The commanders as they lay on the table when the game began. They decide what fits a deck.</summary>
        private readonly Dictionary<int, IReadOnlyList<TableCard>> _commanderCards = new Dictionary<int, IReadOnlyList<TableCard>>();

        private void LoadStyles()
        {
            _stylePictures = new StylePictures();
            _ownPictures = new OwnPictures(Path.Combine(EarlierName.DataFolder, "Pictures"));
        }

        private void UnloadStyles()
        {
            _stylePictures?.Dispose();
            _stylePictures = null;
        }

        /// <summary>After a change in the settings, also in the middle of a game. Everybody sees it at once.</summary>
        private void ApplyStyle()
        {
            if (!_yourStyle.Mat.Equals(_local.Mat) || !_yourStyle.Back.Equals(_local.Back))
            {
                _yourStyle = _ownPictures.Complete(_local.Mat, _local.Back);
                _online?.SetStyle(_yourStyle);
                _needsRefresh = true;
            }
            if (_online == null || _online.ShowsPictures == _local.ShowsOtherPictures) return;
            _online.ShowsPictures = _local.ShowsOtherPictures;
            _needsRefresh = true;
        }

        private StylePicture? FindPicture(StyleKind kind, int player)
        {
            var style = player == TableGame.You ? _yourStyle : IsOnlineGame ? _online.GetStyle(player) : null;
            return _stylePictures.Find(kind, style ?? PlayerStyle.Automatic, _commanderCards.TryGetValue(player, out var cards) ? cards : new TableCard[0]);
        }

        /// <summary>What you get without choosing anything: for the game at the table, or else for the deck you play next.</summary>
        private Texture2D FindFitting(StyleKind kind)
        {
            if (_isAtTable && _commanderCards.TryGetValue(TableGame.You, out var cards)) return _stylePictures.Get(TableStyles.FindAutomatic(kind, cards))?.Texture;
            var next = _match.FindCommanders(_match.YourDeck);
            return next.Count == 0 ? null : _stylePictures.Get(TableStyles.FindAutomatic(kind, next))?.Texture;
        }

        /// <returns>Null when it cannot be loaded. Then the back is drawn without a picture.</returns>
        private Texture2D FindBack(int player) => FindPicture(StyleKind.Back, player)?.Texture;

        private void OpenStyles() => _settings.OpenStyles(_isAtTable && !_game.IsOver, _online.IsGuest);
    }
}

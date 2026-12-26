using System;
using System.Threading.Tasks;
using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>All mats or all card backs as small pictures to choose from, with those that you have added yourself.</summary>
    internal sealed class StylePicker : VisualElement
    {
        private readonly StyleKind _kind;
        private readonly OwnPictures _own;
        private readonly StylePictures _pictures;
        private readonly Texture2D _fitting;
        private readonly Func<StyleChoice> _get;
        private readonly Action<StyleChoice> _set;
        private readonly VisualElement _tiles;
        private readonly Button _add;
        private readonly Label _status;

        /// <summary>Asks once more before a picture is thrown away.</summary>
        private string _asksAbout;

        /// <param name="kind">What to choose.</param>
        /// <param name="own">The pictures that you have added.</param>
        /// <param name="pictures">Loads all of them.</param>
        /// <param name="fitting">The one that fits your deck, or null.</param>
        /// <param name="get">What is chosen now.</param>
        /// <param name="set">Called with what is clicked.</param>
        public StylePicker(StyleKind kind, OwnPictures own, StylePictures pictures, Texture2D fitting, Func<StyleChoice> get, Action<StyleChoice> set)
        {
            _kind = kind;
            _own = own;
            _pictures = pictures;
            _fitting = fitting;
            _get = get;
            _set = set;
            AddToClassList("style-picker");
            _tiles = this.Add(new VisualElement(), "style-tiles");
            var below = this.Add(new VisualElement(), "style-below");
            _add = below.Add(new Button(AddPicture) { text = "Add Your Own Picture", name = $"add-{Name}" }, "plain-button");
            _status = below.Add(new Label { name = $"{Name}-status" }, "note");
            Tell("");
            ShowTiles();
        }

        private string Name => _kind == StyleKind.Mat ? "mat" : "back";

        private void ShowTiles()
        {
            _tiles.Clear();
            AddTile(StyleChoice.Automatic, "Fits your deck", _fitting, "auto").tooltip = _kind == StyleKind.Mat ? "The mats of all colors of your deck, as one picture." : "In a color of your deck.";
            foreach (var ready in TableStyles.Get(_kind)) AddTile(StyleChoice.Of(ready), ready.Name, _pictures.Get(ready), ready.Id);
            if (_kind == StyleKind.Mat) AddTile(StyleChoice.Plain, "No picture", null, "plain");
            var own = _own.GetAll(_kind);
            foreach (var picture in own)
            {
                if (!(_pictures.Get(picture) is Texture2D texture)) continue;
                var isAsked = _asksAbout == picture.Hash;
                var tile = AddTile(StyleChoice.Of(picture), isAsked ? "Remove it?" : "Yours", texture, "own");
                tile.Add(new Button(() => Remove(picture)) { text = isAsked ? "Yes" : "\u00D7", tooltip = "Remove this picture", name = $"remove-{Name}" }, "quiet-button").AddToClassList("style-remove");
            }
            _add.SetEnabled(own.Count < OwnPictures.Most);
        }

        private Button AddTile(StyleChoice choice, string text, Texture2D picture, string id)
        {
            var tile = _tiles.Add(new Button(() =>
            {
                _asksAbout = null;
                Tell("");
                _set(choice);
                ShowTiles();
            }) { name = $"{Name}-{id}" }, "choice");
            tile.AddToClassList("style-tile");
            tile.AddToClassList("style-tile--" + Name);
            tile.EnableInClassList("choice--on", _get().Equals(choice));
            var image = tile.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "style-image");
            if (picture != null) image.style.backgroundImage = picture;
            tile.Add(new Label(text) { pickingMode = PickingMode.Ignore }, "style-name");
            return tile;
        }

        private void Remove(OwnPicture picture)
        {
            var isSure = _asksAbout == picture.Hash;
            _asksAbout = isSure ? null : picture.Hash;
            if (isSure)
            {
                _own.Remove(picture);
                if (_get().OwnHash == picture.Hash) _set(StyleChoice.Automatic);
            }
            ShowTiles();
        }

        private async void AddPicture()
        {
            _add.SetEnabled(false);
            Tell("");
            try
            {
                if (!(await PictureImport.ChooseFileAsync() is string path)) return;
                if (panel != null) Tell("One moment...");
                await Task.Yield();
                if (PictureImport.Make(_kind, path, out var picture) is string problem)
                {
                    Tell(problem);
                    return;
                }
                _own.Add(picture);
                _set(StyleChoice.Of(picture));
                Tell("");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Tell("That did not work. Try another picture.");
            }
            finally
            {
                ShowTiles();
            }
        }

        private void Tell(string text)
        {
            _status.text = text;
            _status.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}

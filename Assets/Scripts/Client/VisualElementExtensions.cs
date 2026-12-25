using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>What the screens share for building their interface in code.</summary>
    internal static class VisualElementExtensions
    {
        private const string PanelSettingsResource = "CommanderPanelSettings";
        private const string SharedStyleSheetResource = "Look";

        /// <summary>Empties the document's screen and gives it the shared look plus the given style sheet.</summary>
        /// <param name="panelSettings">Changed settings for how it is drawn, or null for the usual ones. See <see cref="CopyPanelSettings"/>.</param>
        public static VisualElement OpenScreen(this UIDocument document, string styleSheetResource, PanelSettings panelSettings = null)
        {
            if (panelSettings != null) document.panelSettings = panelSettings;
            if (document.panelSettings == null)
            {
                document.panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
            }
            var root = document.rootVisualElement;
            root.Clear();
            root.styleSheets.Add(Resources.Load<StyleSheet>(SharedStyleSheetResource));
            root.styleSheets.Add(Resources.Load<StyleSheet>(styleSheetResource));
            root.AddToClassList("screen");
            return root;
        }

        /// <summary>The usual settings, to change them. The caller destroys the copy. Changes to the original would stay in the project.</summary>
        public static PanelSettings CopyPanelSettings() => Object.Instantiate(Resources.Load<PanelSettings>(PanelSettingsResource));

        /// <summary>Adds a child with a style class and returns the child.</summary>
        public static T Add<T>(this VisualElement parent, T child, string className) where T : VisualElement
        {
            child.AddToClassList(className);
            parent.Add(child);
            return child;
        }

        /// <summary>Shows what belongs in the field while it is empty, paler than what somebody enters. Call it after setting the text.</summary>
        public static void SetHint(this TextField field, string hint)
        {
            field.textEdition.placeholder = hint;
            field.EnableInClassList("text-field--empty", field.value.Length == 0);
            field.RegisterValueChangedCallback(e => field.EnableInClassList("text-field--empty", e.newValue.Length == 0));
        }
    }
}

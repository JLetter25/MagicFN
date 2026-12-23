using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>What the test screens share for building their interface in code.</summary>
    internal static class VisualElementExtensions
    {
        private const string PanelSettingsResource = "CommanderPanelSettings";
        private const string SharedStyleSheetResource = "TestScreen";

        /// <summary>Empties the document's screen and gives it the shared look plus the given style sheet.</summary>
        public static VisualElement OpenScreen(this UIDocument document, string styleSheetResource)
        {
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

        /// <summary>Adds a child with a style class and returns the child.</summary>
        public static T Add<T>(this VisualElement parent, T child, string className) where T : VisualElement
        {
            child.AddToClassList(className);
            parent.Add(child);
            return child;
        }
    }
}

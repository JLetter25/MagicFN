using System;
using Commander.Client;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// Something you can choose, with what it costs and what it does. What only new players need is smaller and paler, so that the rest can be
    /// read at a glance. Without a click it is what cannot be chosen now, and says why.
    /// </summary>
    internal sealed class ActionRow : Button
    {
        public ActionRow(ActionDetails details, bool explainsWords, Action click) : base(click ?? Nothing)
        {
            AddToClassList("plain-button");
            AddToClassList("action-row");
            EnableInClassList("action-row--closed", click == null);
            var hasName = details.Name.Length > 0;
            // A land of any color has five of these, so each has one line.
            if (!hasName && details.Text.StartsWith("Add ", StringComparison.Ordinal))
            {
                AddLine(details.Cost.Length == 0 ? details.Text : $"{details.Cost}: {details.Text}", "action-row-text");
                AddLine(click == null ? details.Problem : details.Now, click == null ? "action-row-problem" : "action-row-note");
                return;
            }
            if (hasName || details.Cost.Length > 0)
            {
                var top = this.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "action-row-top");
                if (hasName) top.Add(new Label(details.Name) { pickingMode = PickingMode.Ignore }, "action-row-name");
                if (details.Cost.Length > 0) top.Add(new SymbolText(details.Cost), "action-row-cost");
            }
            AddLine(details.Text, "action-row-text");
            if (explainsWords || details.Text.Length == 0) AddLine(details.Meaning, details.Text.Length == 0 ? "action-row-text" : "action-row-note");
            if (click != null) AddLine(details.Now, "action-row-note");
            AddLine(details.Problem, "action-row-problem");
        }

        private static void Nothing()
        {
        }

        private void AddLine(string text, string className)
        {
            if (text.Length > 0) this.Add(new SymbolText(text), className);
        }
    }
}

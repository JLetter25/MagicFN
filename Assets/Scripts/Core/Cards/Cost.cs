using System.Collections.Generic;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// What a player pays to activate an ability, as an additional or alternative cost, or to answer "unless you
    /// pay". Parts that are left at their default cost nothing.
    /// </summary>
    public sealed class Cost
    {
        public ManaCost Mana { get; internal set; }

        /// <summary>The {T} symbol.</summary>
        public bool TapsSource { get; internal set; }
        public int Life { get; internal set; }
        public bool SacrificesSource { get; internal set; }

        /// <summary>What to sacrifice, always from the player's own permanents.</summary>
        public CardFilter Sacrifice { get; internal set; }
        public int SacrificeCount { get; internal set; } = 1;
        public int DiscardCount { get; internal set; }

        /// <summary>Limits what can be discarded. Null allows every card.</summary>
        public CardFilter Discard { get; internal set; }

        /// <summary>For "exile a blue card from your hand".</summary>
        public int ExileCount { get; internal set; }

        /// <summary>Which cards in hand can be exiled. Null when nothing is.</summary>
        public CardFilter Exile { get; internal set; }

        /// <summary>As in cycling.</summary>
        public bool DiscardsSource { get; internal set; }
        public string RemovesCounterType { get; internal set; }
        public int RemovesCounterCount { get; internal set; }

        /// <summary>For loyalty abilities: how much loyalty is added or, if negative, removed.</summary>
        public int? Loyalty { get; internal set; }

        /// <summary>For "−X" loyalty abilities.</summary>
        public bool IsLoyaltyX { get; internal set; }

        public bool IsLoyalty => Loyalty != null || IsLoyaltyX;

        public static Cost OfMana(string mana) => new Cost { Mana = ManaCost.Parse(mana) };

        public bool HasX => IsLoyaltyX || Mana?.XCount > 0;

        public string Text
        {
            get
            {
                var parts = new List<string>();
                if (IsLoyalty) parts.Add(IsLoyaltyX ? "-X" : Loyalty >= 0 ? "+" + Loyalty : Loyalty.ToString());
                if (Mana != null) parts.Add(Mana.Text);
                if (TapsSource) parts.Add("{T}");
                if (Life > 0) parts.Add($"{Life} life");
                if (SacrificesSource) parts.Add("sacrifice this");
                if (Sacrifice != null) parts.Add($"sacrifice {SacrificeCount} {Sacrifice.Text}");
                if (DiscardsSource) parts.Add("discard this");
                if (DiscardCount > 0) parts.Add($"discard {DiscardCount} {Discard?.Text ?? "card(s)"}");
                if (ExileCount > 0) parts.Add($"exile {ExileCount} {Exile.Text}");
                if (RemovesCounterType != null) parts.Add($"remove {RemovesCounterCount} {RemovesCounterType} counter(s)");
                return string.Join(", ", parts);
            }
        }

        public override string ToString() => Text;
    }
}

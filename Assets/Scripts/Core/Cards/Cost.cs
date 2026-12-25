using System.Collections.Generic;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>What a player has to pick cards for.</summary>
    public enum CostKind { Sacrifice, Discard, Exile, ExileFromGraveyard, Tap, ReturnToHand }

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

        /// <summary>For "pay life equal to ...", or null.</summary>
        public Amount LifeAmount { get; internal set; }

        /// <summary>For "pay X life".</summary>
        public bool IsLifeX { get; internal set; }
        public bool SacrificesSource { get; internal set; }

        /// <summary>What to sacrifice, always from the player's own permanents.</summary>
        public CardFilter Sacrifice { get; internal set; }
        public int SacrificeCount { get; internal set; } = 1;

        /// <summary>For "sacrifice X Treasures".</summary>
        public bool IsSacrificeX { get; internal set; }
        public int DiscardCount { get; internal set; }

        /// <summary>Limits what can be discarded. Null allows every card.</summary>
        public CardFilter Discard { get; internal set; }

        /// <summary>For "exile a blue card from your hand".</summary>
        public int ExileCount { get; internal set; }

        /// <summary>Which cards in hand can be exiled. Null when nothing is.</summary>
        public CardFilter Exile { get; internal set; }

        /// <summary>For "exile a creature card from your graveyard".</summary>
        public int GraveyardExileCount { get; internal set; }
        public CardFilter GraveyardExile { get; internal set; }

        /// <summary>For "tap two untapped creatures you control". Summoning sickness does not matter for these.</summary>
        public int TapCount { get; internal set; }
        public CardFilter Tap { get; internal set; }

        /// <summary>For "return a land you control to its owner's hand".</summary>
        /// <summary>For crew: tap any number of creatures with at least this much power together.</summary>
        public int TapPower { get; internal set; }

        public int ReturnCount { get; internal set; }
        public CardFilter Return { get; internal set; }

        /// <summary>How many energy counters it takes.</summary>
        internal int Energy { get; set; }

        /// <summary>For "pay X {E}".</summary>
        internal bool IsEnergyX { get; set; }

        /// <summary>For "discard your hand".</summary>
        public bool DiscardsHand { get; internal set; }

        /// <summary>For "exile this card from your graveyard".</summary>
        public bool ExilesSource { get; internal set; }

        /// <summary>For "put a -1/-1 counter on this creature".</summary>
        public string AddsCounterType { get; internal set; }
        public int AddsCounterCount { get; internal set; }

        /// <summary>For "exert": the permanent does not untap in the next untap step.</summary>
        public bool ExertsSource { get; internal set; }

        /// <summary>For "mill a card".</summary>
        public int MillCount { get; internal set; }

        /// <summary>As in cycling.</summary>
        public bool DiscardsSource { get; internal set; }
        public string RemovesCounterType { get; internal set; }
        public int RemovesCounterCount { get; internal set; }

        /// <summary>For "remove X charge counters".</summary>
        public bool RemovesCounterX { get; internal set; }

        /// <summary>For loyalty abilities: how much loyalty is added or, if negative, removed.</summary>
        public int? Loyalty { get; internal set; }

        /// <summary>For "−X" loyalty abilities.</summary>
        public bool IsLoyaltyX { get; internal set; }

        public bool IsLoyalty => Loyalty != null || IsLoyaltyX;

        public static Cost OfMana(string mana) => new Cost { Mana = ManaCost.Parse(mana) };

        public bool HasX => IsLoyaltyX || IsLifeX || IsSacrificeX || RemovesCounterX || IsEnergyX || Mana?.XCount > 0;

        /// <summary>How many cards have to be picked for one part of the cost.</summary>
        internal int GetCount(CostKind kind, int x)
        {
            switch (kind)
            {
                case CostKind.Sacrifice: return Sacrifice == null ? 0 : IsSacrificeX ? x : SacrificeCount;
                case CostKind.Discard: return DiscardCount;
                case CostKind.Exile: return ExileCount;
                case CostKind.ExileFromGraveyard: return GraveyardExileCount;
                case CostKind.Tap: return TapCount;
                default: return ReturnCount;
            }
        }

        public string Text
        {
            get
            {
                var parts = new List<string>();
                if (IsLoyalty) parts.Add(IsLoyaltyX ? "-X" : Loyalty >= 0 ? "+" + Loyalty : Loyalty.ToString());
                if (Mana != null) parts.Add(Mana.Text);
                if (TapsSource) parts.Add("{T}");
                if (Energy > 0) parts.Add($"{Energy} energy");
                if (IsEnergyX) parts.Add("X energy");
                if (Life > 0) parts.Add($"{Life} life");
                if (IsLifeX) parts.Add("X life");
                if (LifeAmount != null) parts.Add("life equal to " + LifeAmount.Text);
                if (SacrificesSource) parts.Add("sacrifice this");
                if (Sacrifice != null) parts.Add($"sacrifice {(IsSacrificeX ? "X" : SacrificeCount.ToString())} {Sacrifice.Text}");
                if (DiscardsSource) parts.Add("discard this");
                if (DiscardCount > 0) parts.Add($"discard {(Discard == null ? Wording.Count(DiscardCount, "card") : $"{DiscardCount} {Discard.Text}")}");
                if (ExileCount > 0) parts.Add($"exile {ExileCount} {Exile.Text}");
                if (GraveyardExileCount > 0) parts.Add($"exile {GraveyardExileCount} {GraveyardExile.Text}");
                if (TapCount > 0) parts.Add($"tap {TapCount} {Tap.Text}");
                if (TapPower > 0) parts.Add($"tap creatures with total power {TapPower} or more");
                if (ReturnCount > 0) parts.Add($"return {ReturnCount} {Return.Text}");
                if (DiscardsHand) parts.Add("discard your hand");
                if (MillCount > 0) parts.Add($"mill {MillCount}");
                if (ExilesSource) parts.Add("exile this");
                if (ExertsSource) parts.Add("exert this");
                if (AddsCounterType != null) parts.Add($"put {Wording.Count(AddsCounterCount, AddsCounterType + " counter")} on this");
                if (RemovesCounterType != null) parts.Add($"remove {(RemovesCounterX ? $"X {RemovesCounterType} counters" : Wording.Count(RemovesCounterCount, RemovesCounterType + " counter"))}");
                return string.Join(", ", parts);
            }
        }

        public override string ToString() => Text;
    }
}

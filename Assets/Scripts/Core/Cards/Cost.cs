using System;
using System.Collections.Generic;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>What a player has to pick cards for.</summary>
    public enum CostKind { Sacrifice, Discard, Exile, ExileFromGraveyard, Tap, ReturnToHand, ExilePermanent, Untap, Blight, Reveal, Unattach, FromExile, ToLibrary }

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

        /// <summary>The same cost with a number for "life equal to its power", which the effect that asks for it knows and the payment does not.</summary>
        internal Cost For(EffectContext context)
        {
            if (LifeAmount == null) return this;
            var cost = (Cost)MemberwiseClone();
            cost.Life += Math.Max(0, LifeAmount.Evaluate(context));
            cost.LifeAmount = null;
            return cost;
        }

        /// <summary>What it takes to pay this several times, except for its mana.</summary>
        internal Cost Times(int times)
        {
            var cost = (Cost)MemberwiseClone();
            cost.SacrificeCount *= times;
            cost.DiscardCount *= times;
            cost.ExileCount *= times;
            cost.GraveyardExileCount *= times;
            cost.TapCount *= times;
            cost.ReturnCount *= times;
            cost.PermanentExileCount *= times;
            cost.UntapCount *= times;
            cost.RevealCount *= times;
            cost.TakesCounterCount *= times;
            cost.Life *= times;
            cost.Energy *= times;
            cost.Poison *= times;
            return cost;
        }

        /// <summary>Both this and another cost.</summary>
        internal Cost With(Cost other)
        {
            var cost = (Cost)MemberwiseClone();
            cost.Also = Also?.With(other) ?? other;
            return cost;
        }

        /// <summary>For "pay X life".</summary>
        public bool IsLifeX { get; internal set; }
        public bool SacrificesSource { get; internal set; }

        /// <summary>What to sacrifice, always from the player's own permanents.</summary>
        public CardFilter Sacrifice { get; internal set; }
        public int SacrificeCount { get; internal set; } = 1;

        /// <summary>For emerge, offering and "Sacrifice Blazing Torch": the way to cast the spell, or the ability, already says which card it is.</summary>
        internal bool IsNamed { get; set; }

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

        /// <summary>For "get five poison counters".</summary>
        internal int Poison { get; set; }

        /// <summary>For "tap X untapped artifacts you control".</summary>
        public bool IsTapX { get; internal set; }

        /// <summary>For "discard X cards".</summary>
        public bool IsDiscardX { get; internal set; }

        /// <summary>For "exile a creature you control".</summary>
        public int PermanentExileCount { get; internal set; }
        public CardFilter PermanentExile { get; internal set; }

        /// <summary>For "untap a tapped creature you control".</summary>
        public int UntapCount { get; internal set; }
        public CardFilter Untap { get; internal set; }

        /// <summary>The {Q} symbol.</summary>
        public bool UntapsSource { get; internal set; }

        /// <summary>For "put a creature card exiled with ~ into its owner's graveyard": how many, and which cards in exile.</summary>
        internal int FromExileCount { get; set; }
        internal CardFilter FromExile { get; set; }

        /// <summary>For "return ~ to its owner's hand".</summary>
        public bool ReturnsSource { get; internal set; }

        /// <summary>For blight: how many -1/-1 counters go on one creature of the player.</summary>
        public int Blight { get; internal set; }

        /// <summary>For "collect evidence": exile any number of cards from the player's graveyard with at least this much mana value together.</summary>
        public int Evidence { get; internal set; }

        /// <summary>For craft: what is exiled from among the player's other permanents and graveyard.</summary>
        internal CraftMaterials Craft { get; set; }

        /// <summary>For waterbend: artifacts and creatures can be tapped to help pay the mana.</summary>
        public bool IsWaterbend { get; internal set; }

        /// <summary>For "remove two counters from among creatures you control": from which permanents. The player picks them one by one.</summary>
        public CardFilter TakesCountersFrom { get; internal set; }

        /// <summary>For "remove X counters from a creature you control", without "among": all of them come from the same permanent.</summary>
        public bool TakesCountersFromOne { get; internal set; }
        public int TakesCounterCount { get; internal set; }
        public bool TakesCounterX { get; internal set; }

        /// <summary>Which kind of counter. Null allows every kind.</summary>
        public string TakesCounterType { get; internal set; }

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

        /// <summary>For "sacrifice a Swamp and a Forest": what else has to be paid. Its cards must be other ones.</summary>
        internal Cost Also { get; set; }

        /// <summary>For "reveal a colorless creature card from your hand". The card stays there.</summary>
        internal CardFilter Reveal { get; set; }
        internal int RevealCount { get; set; }

        /// <summary>For "behold a Dragon": what the player controls counts as well.</summary>
        internal bool IsBeheld { get; set; }

        /// <summary>For "discard a card with mana value X", "sacrifice an artifact with mana value X" and "exile a blue card with mana value X from your hand".</summary>
        internal bool IsOfValueX { get; set; }

        /// <summary>For casualty X: "sacrifice a creature with power X or greater".</summary>
        internal bool IsOfPowerX { get; set; }

        /// <summary>For "choose a creature type and behold two creatures of that type".</summary>
        internal bool SharesCreatureType { get; set; }

        /// <summary>For "sacrifice three artifact tokens with different names".</summary>
        internal bool HasDifferentNames { get; set; }

        /// <summary>For "unattach this Equipment".</summary>
        internal bool UnattachesSource { get; set; }

        /// <summary>For "unattach an Equipment from this creature".</summary>
        internal bool UnattachesEquipment { get; set; }

        /// <summary>For any number of cards that have to be something together. See <see cref="CostGathering"/>.</summary>
        internal CostGathering Gathering { get; set; }

        /// <summary>For "put a card from your hand on top of your library".</summary>
        internal int LibraryCount { get; set; }

        /// <summary>For an ability that an Equipment gives, "unattach Toralf's Hammer", "exile The Dominion Bracelet" or "tap Fishing Pole": the name of that Equipment. Null for none.</summary>
        internal string UsesGiver { get; set; }

        /// <summary>What happens to <see cref="UsesGiver"/>: it is unattached, exiled or tapped.</summary>
        internal CostKind GiverKind { get; set; }

        /// <summary>For "put this creature on the bottom of its owner's library".</summary>
        internal bool PutsSourceOnBottom { get; set; }

        /// <summary>For "exile X cards from your graveyard" and "blight X".</summary>
        internal bool IsGraveyardExileX { get; set; }
        internal bool IsBlightX { get; set; }

        /// <summary>For "have an opponent gain 3 life": who gains it, and how much.</summary>
        internal (PlayerState Player, int Life)? Gives { get; set; }

        public bool HasX => Gathering?.IsOfTotalX == true || IsLoyaltyX || IsLifeX || IsSacrificeX || IsTapX || IsDiscardX || TakesCounterX || RemovesCounterX || IsOfValueX || IsOfPowerX || IsEnergyX || IsGraveyardExileX || IsBlightX || Mana?.XCount > 0;

        /// <summary>Whether the card itself leaves for it.</summary>
        internal bool TakesSource => SacrificesSource || ReturnsSource || ExilesSource || PutsSourceOnBottom;

        /// <summary>Whether the card itself has to stay where it is until this is paid.</summary>
        internal bool NeedsSource => TakesSource || TapsSource || UntapsSource || DiscardsSource || ExertsSource || UnattachesSource || IsLoyalty || RemovesCounterType != null || AddsCounterType != null;

        /// <summary>Whether it takes nothing but counters of the card itself, or energy. Then nobody has to choose anything for it.</summary>
        internal bool TakesOnlyCounters => (Energy > 0 || RemovesCounterCount > 0) && Text == new Cost { Energy = Energy, RemovesCounterType = RemovesCounterType, RemovesCounterCount = RemovesCounterCount }.Text;

        /// <summary>How many cards have to be picked for one part of the cost.</summary>
        internal int GetCount(CostKind kind, int x)
        {
            switch (kind)
            {
                case CostKind.Sacrifice: return Sacrifice == null ? 0 : IsSacrificeX ? x : SacrificeCount;
                case CostKind.Discard: return IsDiscardX ? x : DiscardCount;
                case CostKind.Exile: return ExileCount;
                case CostKind.ExileFromGraveyard: return IsGraveyardExileX ? x : GraveyardExileCount;
                case CostKind.Tap: return IsTapX ? x : TapCount;
                case CostKind.ExilePermanent: return PermanentExileCount;
                case CostKind.Untap: return UntapCount;
                case CostKind.Blight: return Blight > 0 || (IsBlightX && x > 0) ? 1 : 0;
                case CostKind.Reveal: return RevealCount;
                case CostKind.FromExile: return FromExileCount;
                case CostKind.Unattach: return UnattachesEquipment ? 1 : 0;
                case CostKind.ToLibrary: return LibraryCount;
                default: return ReturnCount;
            }
        }

        /// <summary>"a creature", "another creature" or "two creatures".</summary>
        private static string Count(int count, CardFilter cards) => count == 1 ? Wording.One(cards.Text) : $"{Wording.Number(count)} {Wording.Several(cards.Text)}";

        public string Text => Describe(true);

        /// <summary>For the price of a spell, where the mana of all costs is already in one sum. Permanents can help to pay for waterbend, so that is still named.</summary>
        internal string TextWithoutMana => Describe(IsWaterbend);

        private string Describe(bool withMana)
        {
            var parts = new List<string>();
            if (IsLoyalty) parts.Add(IsLoyaltyX ? "-X" : Loyalty >= 0 ? "+" + Loyalty : Loyalty.ToString());
            if (Mana != null && withMana) parts.Add((IsWaterbend ? "waterbend " : "") + Mana.Text);
            if (TapsSource) parts.Add("{T}");
            if (UntapsSource) parts.Add("{Q}");
            if (Energy > 0) parts.Add($"{Energy} energy");
            if (IsEnergyX) parts.Add("X energy");
            if (Life > 0) parts.Add($"{Life} life");
            if (IsLifeX) parts.Add("X life");
            if (LifeAmount != null) parts.Add("life equal to " + LifeAmount.Text);
            if (Poison > 0) parts.Add($"get {Wording.Count(Poison, "poison counter")}");
            if (SacrificesSource) parts.Add("sacrifice this");
            if (Sacrifice != null) parts.Add($"sacrifice {(IsSacrificeX ? "X " + Wording.Several(Sacrifice.Text) : IsNamed ? Sacrifice.Text : Count(SacrificeCount, Sacrifice))}");
            if (DiscardsSource) parts.Add("discard this");
            if (IsDiscardX) parts.Add($"discard X {Discard?.Text ?? "cards"}");
            if (DiscardCount > 0) parts.Add($"discard {(Discard == null ? DiscardCount == 1 ? "a card" : Wording.Number(DiscardCount) + " cards" : Count(DiscardCount, Discard))}");
            if (ExileCount > 0) parts.Add($"exile {Count(ExileCount, Exile)}");
            if (GraveyardExileCount > 0) parts.Add($"exile {Count(GraveyardExileCount, GraveyardExile)}");
            if (PermanentExileCount > 0) parts.Add($"exile {Count(PermanentExileCount, PermanentExile)}");
            if (TapCount > 0 || IsTapX) parts.Add($"tap {(IsTapX ? "X " + Wording.Several(Tap.Text) : IsNamed ? Tap.Text : Count(TapCount, Tap))}");
            if (UntapCount > 0) parts.Add($"untap {Count(UntapCount, Untap)}");
            if (IsGraveyardExileX) parts.Add($"exile X {Wording.Several(GraveyardExile.Text)}");
            if (Blight > 0) parts.Add($"blight {Blight}");
            if (IsBlightX) parts.Add("blight X");
            if (Gives is var (player, life)) parts.Add($"{player.Name} gains {life} life");
            if (PutsSourceOnBottom) parts.Add("put this on the bottom of its owner's library");
            if (Evidence > 0) parts.Add($"collect evidence {Evidence}");
            if (TakesCountersFrom != null) parts.Add($"remove {(TakesCounterX ? "X counters" : Wording.Count(TakesCounterCount, (TakesCounterType + " counter").TrimStart()))} from {(TakesCountersFrom.Text == "this" ? "this" : TakesCountersFromOne || TakesCounterCount == 1 ? Wording.One(TakesCountersFrom.Text) : "among " + Wording.Several(TakesCountersFrom.Text))}");
            if (FromExileCount > 0) parts.Add($"put {Count(FromExileCount, FromExile)} into the owner's graveyard");
            if (ReturnsSource) parts.Add("return this to its owner's hand");
            if (TapPower > 0) parts.Add($"tap creatures with total power {TapPower} or more");
            if (ReturnCount > 0) parts.Add($"return {Count(ReturnCount, Return)} to {(ReturnCount == 1 ? "its owner's hand" : "their owner's hand")}");
            if (DiscardsHand) parts.Add("discard your hand");
            if (MillCount > 0) parts.Add($"mill {MillCount}");
            if (ExilesSource) parts.Add("exile this");
            if (Craft != null) parts.Add("exile " + Craft.Text);
            if (Gathering != null) parts.Add($"{(Gathering.Kind == CostKind.Sacrifice ? "sacrifice" : "exile")} {Gathering.Text}");
            if (UnattachesEquipment) parts.Add("unattach an Equipment");
            if (LibraryCount > 0) parts.Add("put a card from your hand on top of your library");
            if (ExertsSource) parts.Add("exert this");
            if (AddsCounterType != null) parts.Add($"put {Wording.Count(AddsCounterCount, AddsCounterType + " counter")} on this");
            if (RevealCount > 0) parts.Add($"{(IsBeheld ? "behold" : "reveal")} {Count(RevealCount, Reveal)}");
            if (UnattachesSource) parts.Add("unattach this");
            if (UsesGiver != null) parts.Add((GiverKind == CostKind.Unattach ? "unattach " : GiverKind == CostKind.Tap ? "tap " : "exile ") + UsesGiver);
            if (Also != null) parts.Add(Also.Describe(withMana));
            if (RemovesCounterType != null) parts.Add($"remove {(RemovesCounterX ? $"X {RemovesCounterType} counters" : Wording.Count(RemovesCounterCount, RemovesCounterType + " counter"))}");
            return string.Join(", ", parts);
        }

        public override string ToString() => Text;
    }
}

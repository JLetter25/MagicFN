using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// What a card can be cast as besides what is printed at its top: an Aura with bestow, a part of another creature
    /// with mutate, a smaller creature with prototype, or a spell without the words in brackets with cleave or that does something more with awaken. It is used like one more face of the card.
    /// </summary>
    internal sealed class AlternateFace
    {
        public const string Bestow = "Bestow";
        public const string Mutate = "Mutate";
        public const string Prototype = "Prototype";
        public const string Cleave = "Cleave";
        public const string Awaken = "Awaken";

        public AlternateFace(string name) => Name = name;

        public string Name { get; }

        /// <summary>Paid instead of the mana cost, which stays the same. Null for prototype, which has a mana cost of its own.</summary>
        public ManaCost Cost { get; set; }
        public Cost Extra { get; set; }
        public string ManaCost { get; set; }
        public string Power { get; set; }
        public string Toughness { get; set; }

        /// <summary>"You may cast this card from your graveyard using its bestow ability." Also for mutate.</summary>
        public bool IsFromGraveyardToo { get; set; }

        /// <summary>For cleave: the text without the words in brackets. For awaken: with one more sentence. Null means the same text.</summary>
        public string Text { get; set; }

        /// <summary>What that text does.</summary>
        public CardBehavior Meaning { get; set; }

        public string FindTypeLine(CardCharacteristics front) => Name != Bestow ? front.TypeLine
            : string.Join(" ", front.Types.Where(t => t == "Legendary" || t == "Snow" || t == "Artifact" || t == "Enchantment")) + " — Aura";

        public CardBehavior CreateBehavior(CardCharacteristics front)
        {
            var behavior = (Meaning ?? front.Behavior).With(new CardBehavior());
            if (Name == Bestow) behavior.Enchant = new TargetSpec("something to enchant", CardFilter.Creature);
            if (Name == Mutate)
            {
                behavior.IsMutating = true;
                // It has to belong to whoever owns the card, which need not be who casts it (702.140a).
                behavior.Enchant = new TargetSpec("target non-Human creature you own", new CardFilter("non-Human creature you own")
                {
                    Where = (card, context) => card.IsCreature && !card.Effective.HasType("Human") && card.OwnerId == (context.Source?.OwnerId ?? context.ControllerId)
                });
            }
            if (Cost == null) return behavior;
            behavior.NeedsOption = true;
            behavior.CastingOptions.Clear();
            behavior.CastingOptions.Add(new CastingOption(Name) { InsteadOfMana = Cost, Extra = Extra, IsOneOf = true });
            if (IsFromGraveyardToo) behavior.CastingOptions.Add(new CastingOption(Name + " from the graveyard") { InsteadOfMana = Cost, Extra = Extra, IsFromGraveyard = true, StaysAfterwards = true, IsOneOf = true });
            return behavior;
        }
    }
}

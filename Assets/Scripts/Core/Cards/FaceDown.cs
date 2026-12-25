using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>For morph, megamorph and disguise: what it costs to turn the card face up, and what happens then.</summary>
    internal sealed class TurnUpRule
    {
        public TurnUpRule(string name, Cost cost)
        {
            Name = name;
            Cost = cost;
        }

        /// <summary>"Morph", "Megamorph" or "Disguise".</summary>
        public string Name { get; }
        public Cost Cost { get; }
        public bool IsMegamorph => Name == "Megamorph";
        public bool IsDisguise => Name == "Disguise";
    }

    /// <summary>
    /// A card that lies face down as a spell or permanent (708): a 2/2 creature without a name, colors or abilities. Its
    /// controller may turn it face up at any time. That is a special action, so no ability is lost with it.
    /// </summary>
    public static class FaceDown
    {
        /// <summary>What it is called in the log and on the table, because the rules give it no name.</summary>
        public const string Name = "Face-down creature";

        /// <summary>The name of the way to cast a card face down.</summary>
        public const string Option = "Face down";
        private const string Ward = "Ward {2}";

#pragma warning disable UAL0010, UAL0013 // They never change.
        private static readonly CardDefinition Plain = CreateDefinition("");
        private static readonly CardDefinition Warded = CreateDefinition(Ward);
#pragma warning restore UAL0010, UAL0013

        private static CardDefinition CreateDefinition(string text) => new CardDefinition
        {
            Id = "face-down", OracleId = "face-down", Name = Name, Layout = "normal", TypeLine = "Creature", OracleText = text, Power = "2", Toughness = "2"
        };

        /// <summary>What others may know of such a card. It is the same for all of them, so that not even a number tells which card it is.</summary>
        public static CardDefinition GetPublicDefinition(bool hasWard) => hasWard ? Warded : Plain;

        /// <param name="front">The card itself.</param>
        /// <param name="hasWard">For disguise and cloak.</param>
        internal static CardBehavior Create(CardCharacteristics front, bool hasWard)
        {
            var behavior = new CardBehavior { NeedsOption = true };
            if (hasWard) behavior.Keywords.Add(Ward);
            var rule = front.Behavior.TurnUp;
            if (rule != null)
            {
                behavior.CastingOptions.Add(new CastingOption(Option) { InsteadOfMana = ManaCost.Parse("{3}") });
                behavior.Activated.Add(CreateTurn($"Turn {front.Name} face up for its {rule.Name.ToLowerInvariant()} cost ({rule.Cost.Text}).", rule.Cost, rule.IsMegamorph, new Condition("it is face down", c => c.Source.IsFaceDown)));
            }
            if (front.IsCreature && front.ManaCost != null)
            {
                behavior.Activated.Add(CreateTurn($"Turn {front.Name} face up for its mana cost ({front.ManaCost.Text}).", Cost.OfMana(front.ManaCost.Text), false,
                    new Condition("it was manifested or cloaked", c => c.Source.IsFaceDown && c.Source.IsManifested)));
            }
            return behavior;
        }

        private static ActivatedAbility CreateTurn(string text, Cost cost, bool withCounter, Condition condition) =>
            new ActivatedAbility(text, cost, new Mode(text, new Act(c => c.Game.TurnFaceUp(c.Source.InstanceId, c.X, withCounter))))
            {
                IsSpecialAction = true, IsTurnUp = true, Condition = condition
            };
    }
}

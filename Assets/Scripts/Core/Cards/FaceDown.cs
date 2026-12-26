using System;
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

        /// <summary>The same for a card that is a Forest while it is face down, as with Yedora.</summary>
        public const string LandName = "Face-down land";

        /// <summary>Whether this is what a face-down card looks like. A copy of one looks like it as well.</summary>
        public static bool Is(CardCharacteristics face) => IsName(face.Name);

        /// <summary>Whether this is only a description, and no name that counts for the rules.</summary>
        internal static bool IsName(string name) => name == Name || name == LandName;

        /// <summary>The name of the way to cast a card face down.</summary>
        public const string Option = "Face down";
        private const string Ward = "Ward {2}";

#pragma warning disable UAL0010, UAL0013 // They never change.
        private static readonly CardDefinition Plain = CreateDefinition("");
        private static readonly CardDefinition Warded = CreateDefinition(Ward);
        private static readonly CardDefinition Cyberman = CreateDefinition("", FindTypeLine(SpecialFace.FaceDownCyberman));
        private static readonly CardDefinition Horror = CreateDefinition("", FindTypeLine(SpecialFace.FaceDownHorror));
        private static readonly CardDefinition Forest = new CardDefinition { Id = "face-down-land", OracleId = "face-down-land", Name = LandName, Layout = "normal", TypeLine = "Land — Forest", OracleText = "({T}: Add {G}.)" };
#pragma warning restore UAL0010, UAL0013

        private static CardDefinition CreateDefinition(string text, string typeLine = "Creature") => new CardDefinition
        {
            Id = "face-down", OracleId = "face-down", Name = Name, Layout = "normal", TypeLine = typeLine, OracleText = text, Power = "2", Toughness = "2"
        };

        /// <summary>What a card is that lies face down because of an effect that says so.</summary>
        internal static string FindTypeLine(int faceIndex) => faceIndex == SpecialFace.FaceDownCyberman ? "Artifact Creature — Cyberman" : faceIndex == SpecialFace.FaceDownHorror ? "Creature — Horror" : "Creature";

        /// <summary>The face for "a 2/2 Cyberman artifact creature". Null for something else that an effect lists.</summary>
        internal static int? FindFace(string words)
        {
            var isSame = words.TrimEnd('s').Equals("2/2 Cyberman artifact creature", StringComparison.OrdinalIgnoreCase);
            return isSame ? SpecialFace.FaceDownCyberman : words.TrimEnd('s').Equals("2/2 Horror creature", StringComparison.OrdinalIgnoreCase) ? SpecialFace.FaceDownHorror : (int?)null;
        }

        /// <summary>What others may know of such a card. It is the same for all of them, so that not even a number tells which card it is.</summary>
        public static CardDefinition GetPublicDefinition(CardCharacteristics face) =>
            face.Name == LandName ? Forest : face.OracleText.Length > 0 ? Warded : face.HasType("Cyberman") ? Cyberman : face.HasType("Horror") ? Horror : Plain;

        /// <summary>It has only this one ability, but with morph it can still be turned face up (708.7).</summary>
        internal static CardBehavior CreateForest(CardCharacteristics front)
        {
            var behavior = Create(front, false);
            behavior.CastingOptions.Clear();
            behavior.ManaOptions.Add(new ManaOption(ManaType.G));
            return behavior;
        }

        /// <param name="front">The card itself.</param>
        /// <param name="hasWard">For disguise and cloak.</param>
        internal static CardBehavior Create(CardCharacteristics front, bool hasWard)
        {
            var behavior = new CardBehavior { NeedsOption = true };
            if (hasWard) behavior.Keywords.Add(Ward);
            var rule = front.Behavior.TurnUp;
            if (rule != null)
            {
                behavior.CastingOptions.Add(new CastingOption(Option) { InsteadOfMana = ManaCost.Parse("{3}"), IsOneOf = true });
                behavior.Activated.Add(CreateTurn($"Turn {front.Name} face up for its {rule.Name.ToLowerInvariant()} cost ({rule.Cost.Text}).", rule.Cost, rule.IsMegamorph, new Condition("it would have that ability face up", c => CanTurnUp(c) && c.Source.WouldHaveAbilitiesFaceUp())));
            }
            if (front.IsCreature && front.ManaCost != null)
            {
                behavior.Activated.Add(CreateTurn($"Turn {front.Name} face up for its mana cost ({front.ManaCost.Text}).", Cost.OfMana(front.ManaCost.Text), false,
                    new Condition("it was manifested or cloaked", c => CanTurnUp(c) && c.Source.IsManifested)));
            }
            return behavior;
        }

        private static bool CanTurnUp(EffectContext c) => c.Source.IsFaceDown && !IsHeldDown(c.State, c.Source);

        /// <summary>"It can't be turned face up."</summary>
        internal static bool IsHeldDown(GameState state, CardInstance card) => state.FindRules(RuleType.CannotTurnFaceUp).Any(r => r.Fits(r.Ability.Rule.Cards, card));

        private static ActivatedAbility CreateTurn(string text, Cost cost, bool withCounter, Condition condition) =>
            new ActivatedAbility(text, cost, new Mode(text, new Script(c => c.Game.TurnFaceUp(c.Source.InstanceId, c.X, withCounter))))
            {
                IsSpecialAction = true, IsTurnUp = true, Condition = condition
            };
    }
}

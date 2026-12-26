using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Made-up cards for the Rules...Tests. Their text has to be understood completely, so that a rule cannot seem
    /// to work only because a card does nothing.
    /// </summary>
    internal static class RulesText
    {
        public static CardDefinition Creature(int power, int toughness, string text = "", string subtype = "Beast") =>
            Understood(MockDecks.Creature($"{power}/{toughness} {subtype} {TestCards.Name(text)}".TrimEnd(), "{G}", subtype, power, toughness, text));

        public static CardDefinition Permanent(string typeLine, string text = "", string cost = "{G}") =>
            Understood(MockDecks.Card($"{typeLine}: {TestCards.Name(text)}", cost, typeLine, text));

        public static CardDefinition Planeswalker(int loyalty, string text = "") =>
            Understood(MockDecks.Card("Walker " + loyalty, "{G}", "Legendary Planeswalker — Walker", text, loyalty: loyalty));

        public static CardDefinition Instant(string text, string cost = "{G}") => Understood(TestCards.Instant(text, cost));
        public static CardDefinition Sorcery(string text, string cost = "{G}") => Understood(TestCards.Sorcery(text, cost));
        public static CardDefinition Enchantment(string text) => Permanent("Enchantment", text);
        public static CardDefinition Aura(string text) => Permanent("Enchantment — Aura", text);
        public static CardDefinition Equipment(string text) => Permanent("Artifact — Equipment", text);

        public static (int Power, int Toughness) Stats(CardInstance card) => (card.Power, card.Toughness);
        public static IGameEffects Effects(TestGame game) => game.Engine;

        private static CardDefinition Understood(CardDefinition card)
        {
            var missing = CardCharacteristics.Of(card, 0).Behavior.UnimplementedLines;
            Assert.That(missing, Is.Empty, "The engine does not understand the test card: " + string.Join(" / ", missing));
            return card;
        }
    }
}

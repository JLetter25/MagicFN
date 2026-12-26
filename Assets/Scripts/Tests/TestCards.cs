using Commander.Core.Engine;
using Commander.Core.Models;

namespace Commander.Tests
{
    /// <summary>Real cards with the text that Scryfall returns for them.</summary>
    internal static class TestCards
    {
        public static CardDefinition LightningBolt => MockDecks.Card("Lightning Bolt", "{R}", "Instant", "Lightning Bolt deals 3 damage to any target.");
        public static CardDefinition Counterspell => MockDecks.Card("Counterspell", "{U}{U}", "Instant", "Counter target spell.");
        public static CardDefinition SwordsToPlowshares => MockDecks.Card("Swords to Plowshares", "{W}", "Instant",
            "Exile target creature. Its controller gains life equal to its power.");
        public static CardDefinition PathToExile => MockDecks.Card("Path to Exile", "{W}", "Instant",
            "Exile target creature. Its controller may search their library for a basic land card, put that card onto the battlefield tapped, then shuffle.");
        public static CardDefinition BeastWithin => MockDecks.Card("Beast Within", "{2}{G}", "Instant",
            "Destroy target permanent. Its controller creates a 3/3 green Beast creature token.");
        public static CardDefinition ChaosWarp => MockDecks.Card("Chaos Warp", "{2}{R}", "Instant",
            "The owner of target permanent shuffles it into their library, then reveals the top card of their library. If it's a permanent card, they put it onto the battlefield.");
        public static CardDefinition SwanSong => MockDecks.Card("Swan Song", "{U}", "Instant",
            "Counter target enchantment, instant, or sorcery spell. Its controller creates a 2/2 blue Bird creature token with flying.");
        public static CardDefinition CyclonicRift => MockDecks.Card("Cyclonic Rift", "{1}{U}", "Instant",
            "Return target nonland permanent you don't control to its owner's hand.\n" +
            "Overload {6}{U} (You may cast this spell for its overload cost. If you do, change \"target\" in its text to \"each.\")");
        public static CardDefinition WrathOfGod => MockDecks.Card("Wrath of God", "{2}{W}{W}", "Sorcery", "Destroy all creatures. They can't be regenerated.");
        public static CardDefinition BlasphemousAct => MockDecks.Card("Blasphemous Act", "{8}{R}", "Sorcery",
            "This spell costs {1} less to cast for each creature on the battlefield.\nBlasphemous Act deals 13 damage to each creature.");
        public static CardDefinition Dismember => MockDecks.Card("Dismember", "{1}{B/P}{B/P}", "Instant",
            "({B/P} can be paid with either {B} or 2 life.)\nTarget creature gets -5/-5 until end of turn.");

        public static CardDefinition RaiseTheAlarm => MockDecks.Card("Raise the Alarm", "{1}{W}", "Instant", "Create two 1/1 white Soldier creature tokens.");
        public static CardDefinition NightsWhisper => MockDecks.Card("Night's Whisper", "{1}{B}", "Sorcery", "You draw two cards and you lose 2 life.");
        public static CardDefinition TimeWarp => MockDecks.Card("Time Warp", "{3}{U}{U}", "Sorcery", "Target player takes an extra turn after this one.");
        public static CardDefinition RhysticStudy => MockDecks.Card("Rhystic Study", "{2}{U}", "Enchantment",
            "Whenever an opponent casts a spell, you may draw a card unless that player pays {1}.");
        public static CardDefinition SmotheringTithe => MockDecks.Card("Smothering Tithe", "{3}{W}", "Enchantment",
            "Whenever an opponent draws a card, that player may pay {2}. If the player doesn't, you create a Treasure token. " +
            "(It's an artifact with \"{T}, Sacrifice this token: Add one mana of any color.\")");
        public static CardDefinition Tarmogoyf => WithStats(MockDecks.Card("Tarmogoyf", "{1}{G}", "Creature — Lhurgoyf",
            "Tarmogoyf's power is equal to the number of card types among cards in all graveyards and its toughness is equal to that number plus 1."), "*", "1+*");

        public static CardDefinition Cultivate => MockDecks.Card("Cultivate", "{2}{G}", "Sorcery",
            "Search your library for up to two basic land cards, reveal those cards, put one onto the battlefield tapped and the other into your hand, then shuffle.");
        public static CardDefinition NaturesLore => MockDecks.Card("Nature's Lore", "{1}{G}", "Sorcery",
            "Search your library for a Forest card, put that card onto the battlefield, then shuffle.");
        public static CardDefinition EvolvingWilds => MockDecks.Card("Evolving Wilds", "", "Land",
            "{T}, Sacrifice this land: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.");
        public static CardDefinition StompingGround => MockDecks.Card("Stomping Ground", "", "Land — Mountain Forest",
            "({T}: Add {R} or {G}.)\nAs this land enters, you may pay 2 life. If you don't, it enters tapped.");
        public static CardDefinition GlacialFortress => MockDecks.Card("Glacial Fortress", "", "Land",
            "This land enters tapped unless you control a Plains or an Island.\n{T}: Add {W} or {U}.");
        public static CardDefinition TempleOfMystery => MockDecks.Card("Temple of Mystery", "", "Land",
            "This land enters tapped.\nWhen this land enters, scry 1.\n{T}: Add {G} or {U}.");
        public static CardDefinition CommandTower => MockDecks.Card("Command Tower", "", "Land", "{T}: Add one mana of any color in your commander's color identity.");
        public static CardDefinition ArcaneSignet => MockDecks.Card("Arcane Signet", "{2}", "Artifact", "{T}: Add one mana of any color in your commander's color identity.");
        public static CardDefinition FellwarStone => MockDecks.Card("Fellwar Stone", "{2}", "Artifact",
            "{T}: Add one mana of any color that a land an opponent controls could produce.");
        public static CardDefinition MindStone => MockDecks.Card("Mind Stone", "{2}", "Artifact", "{T}: Add {C}.\n{1}, {T}, Sacrifice this artifact: Draw a card.");
        public static CardDefinition ReliquaryTower => MockDecks.Card("Reliquary Tower", "", "Land", "You have no maximum hand size.\n{T}: Add {C}.");

        public static CardDefinition Skullclamp => MockDecks.Card("Skullclamp", "{1}", "Artifact — Equipment",
            "Equipped creature gets +1/-1.\nWhenever equipped creature dies, draw two cards.\nEquip {1}");
        public static CardDefinition LightningGreaves => MockDecks.Card("Lightning Greaves", "{2}", "Artifact — Equipment",
            "Equipped creature has haste and shroud. (It can't be the target of spells or abilities.)\nEquip {0}");
        public static CardDefinition SolemnSimulacrum => MockDecks.Card("Solemn Simulacrum", "{4}", "Artifact Creature — Golem",
            "When this creature enters, you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.\n" +
            "When this creature dies, you may draw a card.", 2, 2);

        public static CardDefinition Enchantment(string text) => MockDecks.Card("Enchantment: " + Name(text), "{G}", "Enchantment", text);

        /// <summary>A text as the name of a made-up card. Only the texts of cards may have a "~" for the card itself.</summary>
        internal static string Name(string text) => text.Replace("~", "This card");

        public static CardDefinition Sorcery(string text, string cost = "{G}") => MockDecks.Card("Sorcery: " + Name(text), cost, "Sorcery", text);
        public static CardDefinition Instant(string text, string cost = "{G}") => MockDecks.Card("Instant: " + Name(text), cost, "Instant", text);

        /// <summary>For cards with a star in the corner.</summary>
        public static CardDefinition WithStats(CardDefinition card, string power, string toughness)
        {
            card.Power = power;
            card.Toughness = toughness;
            return card;
        }

        /// <summary>A card with two faces or halves.</summary>
        public static CardDefinition TwoFaced(string layout, CardDefinition front, CardDefinition back)
        {
            var card = MockDecks.Card($"{front.Name} // {back.Name}", front.ManaCost, $"{front.TypeLine} // {back.TypeLine}");
            card.Layout = layout;
            card.CardFaces = new[] { ToFace(front), ToFace(back) };
            return card;
        }

        private static CardFace ToFace(CardDefinition card) => new CardFace
        {
            Name = card.Name,
            ManaCost = card.ManaCost,
            TypeLine = card.TypeLine,
            OracleText = card.OracleText,
            Power = card.Power,
            Toughness = card.Toughness,
            Loyalty = card.Loyalty,
            Defense = card.Defense
        };
    }
}

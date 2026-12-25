using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

// A table that never changes.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    /// <summary>Two cards that become one permanent.</summary>
    internal sealed class MeldPair
    {
        public MeldPair(string name, string partner, string partnerType, CardDefinition result)
        {
            Name = name;
            Partner = partner;
            PartnerType = partnerType;
            Result = result;
        }

        /// <summary>The card whose ability melds them.</summary>
        public string Name { get; }
        public string Partner { get; }

        /// <summary>The type that the ability asks for: creature, land or artifact.</summary>
        public string PartnerType { get; }
        public CardDefinition Result { get; }
    }

    /// <summary>
    /// The seven pairs of rule 713.2, with the official text of what they become. A deck has only the front faces, and Scryfall
    /// lists each result as a card of its own, so it is written down here. Its picture comes with those of the tokens.
    /// </summary>
    internal static class MeldedCards
    {
        private static readonly MeldPair[] Pairs =
        {
            new MeldPair("Gisela, the Broken Blade", "Bruna, the Fading Light", "Creature", Create("Brisela, Voice of Nightmares", "Legendary Creature — Eldrazi Angel", "",
                "Flying, first strike, vigilance, lifelink\nYour opponents can't cast spells with mana value 3 or less.", "9", "10")),
            new MeldPair("Hanweir Battlements", "Hanweir Garrison", "Creature", Create("Hanweir, the Writhing Township", "Legendary Creature — Eldrazi Ooze", "",
                "Trample, haste\nWhenever Hanweir attacks, create two 3/2 colorless Eldrazi Horror creature tokens that are tapped and attacking.", "7", "4")),
            new MeldPair("Graf Rats", "Midnight Scavengers", "Creature", Create("Chittering Host", "Creature — Eldrazi Horror", "",
                "Haste\nMenace\nWhen this creature enters, other creatures you control get +1/+0 and gain menace until end of turn.", "5", "6")),
            new MeldPair("Titania, Voice of Gaea", "Argoth, Sanctum of Nature", "Land", Create("Titania, Gaea Incarnate", "Legendary Creature — Elemental Avatar", "G",
                "Reach, vigilance, trample, haste\nTitania's power and toughness are each equal to the number of lands you control.\n" +
                "When Titania enters, return all land cards from your graveyard to the battlefield tapped.\n" +
                "{3}{G}: Put four +1/+1 counters on target land you control. It becomes a 0/0 Elemental creature with haste. It's still a land.", "*", "*")),
            new MeldPair("Mishra, Claimed by Gix", "Phyrexian Dragon Engine", "Creature", Create("Mishra, Lost to Phyrexia", "Legendary Artifact Creature — Phyrexian Artificer", "BR",
                "Whenever Mishra enters or attacks, choose three —\n• Target opponent discards two cards.\n• Mishra deals 3 damage to any target.\n• Destroy target artifact or planeswalker.\n" +
                "• Creatures you control gain menace and trample until end of turn.\n• Creatures you don't control get -1/-1 until end of turn.\n• Create two tapped Powerstone tokens.", "9", "9")),
            new MeldPair("Urza, Lord Protector", "The Mightstone and Weakstone", "Artifact", Create("Urza, Planeswalker", "Legendary Planeswalker — Urza", "WU",
                "You may activate the loyalty abilities of Urza twice each turn rather than only once.\n" +
                "+2: Artifact, instant, and sorcery spells you cast this turn cost {2} less to cast. You gain 2 life.\n+1: Draw two cards, then discard a card.\n" +
                "0: Create two 1/1 colorless Soldier artifact creature tokens.\n−3: Exile target nonland permanent.\n" +
                "−10: Artifacts and planeswalkers you control gain indestructible until end of turn. Destroy all nonland permanents.", null, null, "7")),
            new MeldPair("Vanille, Cheerful l'Cie", "Fang, Fearless l'Cie", "Creature", Create("Ragnarok, Divine Deliverance", "Legendary Creature — Beast Avatar", "BG",
                "Reach, vigilance, menace, trample, haste\nWhen Ragnarok dies, destroy target permanent and return target nonlegendary permanent card from your graveyard to the battlefield.", "7", "6"))
        };

        /// <summary>The pair of a card whose own ability melds it, or null.</summary>
        public static MeldPair Find(string name) => Pairs.FirstOrDefault(p => p.Name == name.Replace('’', '\''));

        /// <summary>What two cards become, whichever comes first, or null when they do not belong together (701.42b).</summary>
        public static CardDefinition FindResult(CardDefinition one, CardDefinition other) => Pairs.FirstOrDefault(p =>
            (IsCalled(one, p.Name) && IsCalled(other, p.Partner)) || (IsCalled(one, p.Partner) && IsCalled(other, p.Name)))?.Result;

        public static IEnumerable<CardDefinition> Results => Pairs.Select(p => p.Result);

        private static bool IsCalled(CardDefinition card, string name) => card.Name.Replace('’', '\'') == name;

        private static CardDefinition Create(string name, string typeLine, string colors, string text, string power, string toughness, string loyalty = null) => new CardDefinition
        {
            Id = "meld:" + name,
            OracleId = "meld:" + name,
            Name = name,
            Layout = "meld",
            TypeLine = typeLine,
            OracleText = text,
            Colors = colors.Select(c => c.ToString()).ToArray(),
            Power = power,
            Toughness = toughness,
            Loyalty = loyalty
        };
    }
}

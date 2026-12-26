using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>A small picture that stands for an ability, with what the ability means.</summary>
    public sealed class AbilitySymbol
    {
        internal AbilitySymbol(string name, AbilitySymbols.Shape shape, string meaning, bool isLimit = false, bool isForAll = false)
        {
            Name = name;
            Meaning = meaning ?? WordHelp.FindMeaning(name);
            Fill = SymbolPath.Read(shape.Fill);
            Line = SymbolPath.Read(shape.Line);
            IsLimit = isLimit;
            IsForAll = isForAll;
        }

        public string Name { get; }
        public string Meaning { get; }

        /// <summary>What is filled, where an area inside another one is a hole, and what is only a line.</summary>
        public IReadOnlyList<SymbolPath> Fill { get; }
        public IReadOnlyList<SymbolPath> Line { get; }

        /// <summary>For something that the card cannot do or has to do.</summary>
        public bool IsLimit { get; }

        /// <summary>It matters for all permanents, and not only for creatures.</summary>
        internal bool IsForAll { get; }
    }

    /// <summary>A symbol on a card.</summary>
    public readonly struct AbilityMark
    {
        public AbilityMark(AbilitySymbol symbol, bool isGiven)
        {
            Symbol = symbol;
            IsGiven = isGiven;
        }

        public AbilitySymbol Symbol { get; }

        /// <summary>True when the card does not have the ability by itself.</summary>
        public bool IsGiven { get; }
    }

    /// <summary>One step of the outline of a symbol. The outline lies in a square of <see cref="Size"/>, with Y going down.</summary>
    public readonly struct SymbolPath
    {
        public const float Size = 24;

        private SymbolPath(char kind, float[] numbers)
        {
            Kind = kind;
            Numbers = numbers;
        }

        /// <summary>M begins somewhere, L is a line, C a curve with two points that pull at it, and Z goes back to the beginning.</summary>
        public char Kind { get; }

        /// <summary>X and Y of each point.</summary>
        public IReadOnlyList<float> Numbers { get; }

        /// <summary>Reads "M 1 2 L 3 4 Z", as in SVG but only with these four letters.</summary>
        internal static IReadOnlyList<SymbolPath> Read(string text)
        {
            var steps = new List<SymbolPath>();
            var words = text.Replace("M", " M ").Replace("L", " L ").Replace("C", " C ").Replace("Z", " Z ").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length;)
            {
                var kind = words[i++][0];
                var count = kind == 'Z' ? 0 : kind == 'C' ? 6 : 2;
                steps.Add(new SymbolPath(kind, words.Skip(i).Take(count).Select(w => float.Parse(w, CultureInfo.InvariantCulture)).ToArray()));
                i += count;
            }
            return steps;
        }
    }

    /// <summary>
    /// The symbols for abilities. They are drawn for this game: Wizards of the Coast does not allow its own symbols in other games.
    /// </summary>
    public static class AbilitySymbols
    {
        internal readonly struct Shape
        {
            public Shape(string fill, string line = "")
            {
                Fill = fill;
                Line = line;
            }

            public string Fill { get; }
            public string Line { get; }
        }

        private static readonly Shape Wing = new Shape("M2 6 C8 3 16 3 22 5 C21 8 19 9.5 16.5 10 C18 10.5 18.5 11 18.5 11 C17.5 13.5 15 14.5 12.5 14.5 C13.5 15.2 14 15.6 14 15.6 C12.5 18.5 9.5 19.5 6.5 20 C8 16 7 11 2 6 Z");
        private static readonly Shape Upwards = new Shape("M12 2 L18 9 L14 9 L14 18 L10 18 L10 9 L6 9 Z M4 20 L20 20 L20 22 L4 22 Z");
        private static readonly Shape Face = new Shape("M3 4 L10.5 9.5 L9.5 12.5 C6 12.5 3.5 10 3 4 Z M21 4 L13.5 9.5 L14.5 12.5 C18 12.5 20.5 10 21 4 Z M4 15 L20 15 L17.5 20 L15 16.5 L12 21 L9 16.5 L6.5 20 Z");
        private static readonly Shape Sword = new Shape("M12 1.5 L14.5 5 L14.5 14 L9.5 14 L9.5 5 Z M6 14.5 L18 14.5 L18 17 L6 17 Z M10.7 17.5 L13.3 17.5 L13.3 22.5 L10.7 22.5 Z");
        private static readonly Shape Swords = new Shape("M7 1.5 L9.2 4.5 L9.2 14 L4.8 14 L4.8 4.5 Z M2 14.5 L12 14.5 L12 17 L2 17 Z M5.8 17.5 L8.2 17.5 L8.2 22 L5.8 22 Z M17 1.5 L19.2 4.5 L19.2 14 L14.8 14 L14.8 4.5 Z M13 14.5 L22 14.5 L22 17 L13 17 Z M15.8 17.5 L18.2 17.5 L18.2 22 L15.8 22 Z");
        private static readonly Shape Skull = new Shape("M12 2 C6 2 3 6 3 10.5 C3 13.5 4.5 15.5 7 17 L7 21 L17 21 L17 17 C19.5 15.5 21 13.5 21 10.5 C21 6 18 2 12 2 Z M6 11 C6 9 10.5 9 10.5 11 C10.5 14 6 14 6 11 Z M13.5 11 C13.5 9 18 9 18 11 C18 14 13.5 14 13.5 11 Z M12 13.5 L13.5 16.5 L10.5 16.5 Z M9.6 18.5 L10.6 18.5 L10.6 21 L9.6 21 Z M13.4 18.5 L14.4 18.5 L14.4 21 L13.4 21 Z");
        private static readonly Shape Through = new Shape("M1.5 9.5 L13 9.5 L13 5 L22.5 12 L13 19 L13 14.5 L1.5 14.5 Z M6 2 L9 2 L9 7.5 L6 7.5 Z M6 16.5 L9 16.5 L9 22 L6 22 Z");
        private static readonly Shape Heart = new Shape("M12 21.5 C4 15.5 1.5 12 1.5 8 C1.5 4.5 4 2.5 6.8 2.5 C9 2.5 11 3.8 12 6 C13 3.8 15 2.5 17.2 2.5 C20 2.5 22.5 4.5 22.5 8 C22.5 12 20 15.5 12 21.5 Z M10.7 7.5 L10.7 10.2 L8 10.2 L8 12.8 L10.7 12.8 L10.7 15.5 L13.3 15.5 L13.3 12.8 L16 12.8 L16 10.2 L13.3 10.2 L13.3 7.5 Z");
        private static readonly Shape Eye = new Shape("M1 12 C5 6 8.5 4.5 12 4.5 C15.5 4.5 19 6 23 12 C19 18 15.5 19.5 12 19.5 C8.5 19.5 5 18 1 12 Z M12 7 C5.5 7 5.5 17 12 17 C18.5 17 18.5 7 12 7 Z M12 9.5 C8.8 9.5 8.8 14.5 12 14.5 C15.2 14.5 15.2 9.5 12 9.5 Z");
        private static readonly Shape Forward = new Shape("M2 4 L6 4 L12 12 L6 20 L2 20 L8 12 Z M11 4 L15 4 L21.5 12 L15 20 L11 20 L17 12 Z");
        private static readonly Shape Shield = new Shape("M12 1.5 L21 5 C21 13 18 19 12 22.5 C6 19 3 13 3 5 Z M12 6.5 L7.5 9 L7.5 14 L12 16.5 L16.5 14 L16.5 9 Z");
        private static readonly Shape Ghost = new Shape("M12 1.5 C6.5 1.5 4 6 4 11 L4 22 L7 19.5 L9.5 22 L12 19.5 L14.5 22 L17 19.5 L20 22 L20 11 C20 6 17.5 1.5 12 1.5 Z M7.2 10 C7.2 7.5 10.8 7.5 10.8 10 C10.8 13 7.2 13 7.2 10 Z M13.2 10 C13.2 7.5 16.8 7.5 16.8 10 C16.8 13 13.2 13 13.2 10 Z");
        private static readonly Shape Lock = new Shape("M4 10.5 L20 10.5 L20 21.5 L4 21.5 Z M12 13 C9.8 13 9.8 16.2 11 16.6 L11 19 L13 19 L13 16.6 C14.2 16.2 14.2 13 12 13 Z", "M7.5 10.5 L7.5 7.5 C7.5 1.5 16.5 1.5 16.5 7.5 L16.5 10.5");
        private static readonly Shape HalfShield = new Shape("M12 1.5 L21 5 C21 13 18 19 12 22.5 C6 19 3 13 3 5 Z M12 4.2 L12 19.4 C16.2 16.5 18.3 12.3 18.6 6.8 Z");
        private static readonly Shape Gem = new Shape("M6 3 L18 3 L23 9.5 L12 22 L1 9.5 Z M4.6 9 L8 9 L7.2 5.2 Z M16 9 L19.4 9 L16.8 5.2 Z M9.8 11 L14.2 11 L12 18 Z");
        private static readonly Shape Tower = new Shape("M3 3 L7 3 L7 6 L10 6 L10 3 L14 3 L14 6 L17 6 L17 3 L21 3 L21 11 L19 11 L19 21.5 L14.5 21.5 L14.5 17 C14.5 13.5 9.5 13.5 9.5 17 L9.5 21.5 L5 21.5 L5 11 L3 11 Z");
        private static readonly Shape Drop = new Shape("M12 1.5 C16.5 8 19 11 19 15 C19 19.5 16 22.5 12 22.5 C8 22.5 5 19.5 5 15 C5 11 7.5 8 12 1.5 Z M8 14.5 C8 18 9.5 19.8 12 20 C10.3 18.7 9.8 17 9.8 14.5 Z");
        private static readonly Shape Around = new Shape("M16 2 L23 7.5 L16 13 Z M10.5 14 L13.5 14 L13.5 22 L10.5 22 Z", "M2 19 C3 11 7 7.5 16 7.5");
        private static readonly Shape Barred = new Shape("", "M12 3 C24 3 24 21 12 21 C0 21 0 3 12 3 Z M6 6 L18 18");
        private static readonly Shape CutSword = new Shape("M12 1.5 L14.5 5 L14.5 7 L9.5 10 L9.5 5 Z M9.5 12.8 L14.5 9.8 L14.5 14 L9.5 14 Z M6 14.5 L18 14.5 L18 17 L6 17 Z M10.7 17.5 L13.3 17.5 L13.3 22.5 L10.7 22.5 Z");
        private static readonly Shape CutShield = new Shape("M12 1.5 L20.5 4.8 L3.9 14 C3.2 11 3 8 3 5 Z M20.9 7.8 L5 16.6 C6.5 19 9 21 12 22.5 C17 19.5 20.3 14 20.9 7.8 Z");
        private static readonly Shape Warning = new Shape("M12 1.5 L23 21.5 L1 21.5 Z M10.6 8.5 L11.2 15.5 L12.8 15.5 L13.4 8.5 Z M10.7 17 L10.7 19.3 L13.3 19.3 L13.3 17 Z");

        /// <summary>In the order in which they are on a card. Guests are sent the numbers, so <c>Protocol.Version</c> goes up when this list changes.</summary>
        public static readonly IReadOnlyList<AbilitySymbol> All = new[]
        {
            new AbilitySymbol(Keyword.Flying, Wing, null),
            new AbilitySymbol(Keyword.Reach, Upwards, null),
            new AbilitySymbol(Keyword.FirstStrike, Sword, null),
            new AbilitySymbol(Keyword.DoubleStrike, Swords, null),
            new AbilitySymbol(Keyword.Deathtouch, Skull, null),
            new AbilitySymbol(Keyword.Trample, Through, null),
            new AbilitySymbol(Keyword.Lifelink, Heart, null),
            new AbilitySymbol(Keyword.Vigilance, Eye, null),
            new AbilitySymbol(Keyword.Haste, Forward, null),
            new AbilitySymbol(Keyword.Menace, Face, null),
            new AbilitySymbol(Keyword.CannotBeBlocked, Around, "No creature can block it."),
            new AbilitySymbol(Keyword.Fear, Around, null),
            new AbilitySymbol(Keyword.Intimidate, Around, "Only artifact creatures and creatures that share a color with it can block it."),
            new AbilitySymbol(Keyword.Shadow, Around, "It can only block creatures with shadow, and only be blocked by them."),
            new AbilitySymbol(Keyword.Skulk, Around, null),
            new AbilitySymbol(Keyword.Horsemanship, Around, "Only creatures with horsemanship can block it."),
            new AbilitySymbol(Landwalk, Around, "It cannot be blocked while the defending player controls such a land."),
            new AbilitySymbol(Keyword.Infect, Drop, null),
            new AbilitySymbol(Keyword.Wither, Drop, "Deals damage to creatures as -1/-1 counters."),
            new AbilitySymbol(Keyword.Toxic, Drop, null),
            new AbilitySymbol(Keyword.Indestructible, Gem, null, isForAll: true),
            new AbilitySymbol(Keyword.Hexproof, Shield, null, isForAll: true),
            new AbilitySymbol(Keyword.Shroud, Ghost, null, isForAll: true),
            new AbilitySymbol(Keyword.Ward, Lock, null, isForAll: true),
            new AbilitySymbol("Protection", HalfShield, null, isForAll: true),
            new AbilitySymbol(Keyword.Defender, Tower, null),
            new AbilitySymbol(Keyword.CannotAttack, CutSword, "It cannot attack.", isLimit: true),
            new AbilitySymbol(Keyword.CannotBlock, CutShield, "It cannot block.", isLimit: true),
            new AbilitySymbol(CannotFight, Barred, "It can neither attack nor block.", isLimit: true),
            new AbilitySymbol("Has to attack", Warning, "It attacks each combat if it can.", isLimit: true)
        };

        private const string Landwalk = "Landwalk";
        private const string CannotFight = "Can't attack or block";

        /// <summary>What a permanent has at this moment, wherever that comes from.</summary>
        internal static IReadOnlyList<AbilityMark> Find(CardInstance card)
        {
            if (card.Zone != Core.Models.ZoneType.Battlefield) return Array.Empty<AbilityMark>();
            var own = card.Face.Behavior.Keywords;
            var isHeldBack = card.HasKeyword(Keyword.CannotAttack) && card.HasKeyword(Keyword.CannotBlock);
            string Join(string keyword) => isHeldBack && (IsWord(keyword, Keyword.CannotAttack) || IsWord(keyword, Keyword.CannotBlock)) ? CannotFight : keyword;
            return card.Effective.Keywords.Select(k => (Symbol: FindSymbol(Join(k)), IsGiven: !own.Contains(k, StringComparer.OrdinalIgnoreCase)))
                .Where(m => m.Symbol != null && (card.IsCreature || m.Symbol.IsForAll) && !(m.Symbol.Name == Keyword.FirstStrike && card.HasKeyword(Keyword.DoubleStrike)))
                .GroupBy(m => m.Symbol).Select(g => new AbilityMark(g.Key, g.All(m => m.IsGiven))).OrderBy(m => IndexOf(m.Symbol)).ToList();
        }

        internal static int IndexOf(AbilitySymbol symbol) => ((IList<AbilitySymbol>)All).IndexOf(symbol);

        private static AbilitySymbol FindSymbol(string keyword)
        {
            bool Begins(string text) => keyword.StartsWith(text, StringComparison.OrdinalIgnoreCase);
            var name = Begins(Keyword.ProtectionFrom) ? "Protection" : Begins(Keyword.HexproofFrom) ? Keyword.Hexproof : Begins(Keyword.Ward) ? Keyword.Ward : Begins(Keyword.Toxic) ? Keyword.Toxic
                : keyword.EndsWith("walk", StringComparison.OrdinalIgnoreCase) ? Landwalk
                : Begins(Keyword.MustAttack) || Begins(Keyword.GoadedBy) ? "Has to attack" : keyword;
            return All.FirstOrDefault(s => IsWord(s.Name, name));
        }

        private static bool IsWord(string text, string other) => string.Equals(text, other, StringComparison.OrdinalIgnoreCase);
    }
}

namespace Commander.Table3D
{
    public enum TableEffectKind
    {
        /// <summary>A spell arrives on the stack.</summary>
        Cast,

        /// <summary>A permanent enters the battlefield. Lands do so quietly.</summary>
        Land,
        Token,

        /// <summary>An ability is used or goes off.</summary>
        Ability,

        /// <summary>Damage outside of combat flies to its target.</summary>
        Bolt,

        /// <summary>Damage arrives.</summary>
        Strike,

        /// <summary>A permanent goes to the graveyard, into exile, or anywhere else.</summary>
        Destroy,
        Exile,
        Return,

        /// <summary>A spell or ability is countered.</summary>
        Counter,

        /// <summary>A permanent gets counters that make it stronger, or others.</summary>
        Grow,
        Shrink,
        Heal,

        /// <summary>A player loses life without damage.</summary>
        Drain,

        /// <summary>Many permanents leave at once.</summary>
        Wave,
        PlayerOut
    }

    /// <summary>What the light of an effect looks like: the color of the card that did it.</summary>
    public enum TableEffectColor { None, White, Blue, Black, Red, Green, Many }

    /// <summary>
    /// Something to see for a moment that only decorates the table. The game never waits for it, and it says nothing that
    /// the events do not say.
    /// </summary>
    public sealed class TableEffect
    {
        internal TableEffect(TableEffectKind kind, float x, float z, float delay, float strength, TableEffectColor color)
        {
            Kind = kind;
            X = FromX = x;
            Z = FromZ = z;
            Delay = delay;
            Strength = strength;
            Color = color;
        }

        public TableEffectKind Kind { get; }
        public float X { get; }
        public float Z { get; }

        /// <summary>Where a bolt or a hit comes from. Otherwise the place itself.</summary>
        public float FromX { get; internal set; }
        public float FromZ { get; internal set; }

        /// <summary>The size and turn of the card it is about, as in <see cref="CardPose"/>, or a size of 0 for a player.</summary>
        public float Scale { get; internal set; }
        public float Turn { get; internal set; }

        /// <summary>In seconds from now, at the speed of <see cref="TableMotion.Speed"/>.</summary>
        public float Delay { get; }

        /// <summary>How long a bolt is on its way.</summary>
        public float Time { get; internal set; }

        /// <summary>From 0 for hardly worth a look to 1 for the largest moments.</summary>
        public float Strength { get; internal set; }
        public TableEffectColor Color { get; }
    }
}

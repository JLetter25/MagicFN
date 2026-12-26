namespace Commander.Core.Models
{
    public enum ZoneType
    {
        Library,
        Hand,
        Battlefield,
        Graveyard,
        Exile,
        Stack,
        Command,

        /// <summary>Not a zone in the rules: permanents that are phased out are treated as though they did not exist, which being somewhere else does.</summary>
        PhasedOut,

        /// <summary>Not a zone in the rules either: cards that are part of a creature after mutating. The permanent itself is the card that was there first.</summary>
        Merged,

        /// <summary>Outside the game: a copy of a card that nobody has, until it is cast (707.13).</summary>
        Outside
    }
}

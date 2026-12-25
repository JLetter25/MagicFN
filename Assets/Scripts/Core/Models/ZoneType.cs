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
        PhasedOut
    }
}

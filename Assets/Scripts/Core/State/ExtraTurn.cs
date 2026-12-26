namespace Commander.Core.State
{
    /// <summary>A turn that an effect has added (500.7). What a card says about "that turn" belongs to it, whenever it comes, and never happens if it is skipped.</summary>
    public sealed class ExtraTurn
    {
        internal ExtraTurn(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }

        /// <summary>"Skip the untap step of that turn."</summary>
        internal bool SkipsUntapStep { get; set; }
    }
}

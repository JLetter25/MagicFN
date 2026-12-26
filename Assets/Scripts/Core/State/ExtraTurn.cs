using System;

namespace Commander.Core.State
{
    /// <summary>A turn that an effect has added (500.7). What a card says about "that turn" belongs to it, whenever it comes, and never happens if it is skipped.</summary>
    public sealed class ExtraTurn
    {
        /// <param name="playerId">Whose turn it will be.</param>
        /// <param name="asItBegins">See <see cref="AsItBegins"/>.</param>
        internal ExtraTurn(int playerId, Action<ExtraTurn> asItBegins = null)
        {
            PlayerId = playerId;
            AsItBegins = asItBegins;
        }

        public int PlayerId { get; }

        /// <summary>What has been said about the turn, such as "During that turn, damage can't be prevented." Null most of the time.</summary>
        internal Action<ExtraTurn> AsItBegins { get; }

        /// <summary>"Skip the untap step of that turn."</summary>
        internal bool SkipsUntapStep { get; set; }
    }
}

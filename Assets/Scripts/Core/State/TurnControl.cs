namespace Commander.Core.State
{
    /// <summary>One "you control target player during that player's next turn" (724). It waits until that turn really begins.</summary>
    public sealed class TurnControl
    {
        public TurnControl(int controllerId)
        {
            ControllerId = controllerId;
        }

        /// <summary>Who decides.</summary>
        public int ControllerId { get; }

        /// <summary>For "during their next combat phase".</summary>
        public bool IsOnlyForCombat { get; set; }

        /// <summary>"After that turn, that player takes an extra turn."</summary>
        public bool GivesExtraTurn { get; set; }
        public bool IsRunning { get; internal set; }
    }
}

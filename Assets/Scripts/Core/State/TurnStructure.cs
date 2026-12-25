namespace Commander.Core.State
{
    public enum TurnPhase
    {
        /// <summary>The game has not started: players are still deciding on their opening hands.</summary>
        Setup,
        Beginning,
        PrecombatMain,
        Combat,
        PostcombatMain,
        Ending
    }

    /// <summary>The steps of a turn in order. Main phases have no steps, so each counts as one step here.</summary>
    public enum TurnStep
    {
        Setup,
        Untap,
        Upkeep,
        Draw,
        PrecombatMain,
        BeginningOfCombat,
        DeclareAttackers,
        DeclareBlockers,
        /// <summary>Only happens when a creature in combat has first strike or double strike.</summary>
        FirstStrikeDamage,
        CombatDamage,
        EndOfCombat,
        PostcombatMain,
        EndStep,
        Cleanup
    }

    public static class TurnStepExtensions
    {
        public static TurnPhase GetPhase(this TurnStep step)
        {
            switch (step)
            {
                case TurnStep.Setup: return TurnPhase.Setup;
                case TurnStep.Untap:
                case TurnStep.Upkeep:
                case TurnStep.Draw: return TurnPhase.Beginning;
                case TurnStep.PrecombatMain: return TurnPhase.PrecombatMain;
                case TurnStep.PostcombatMain: return TurnPhase.PostcombatMain;
                case TurnStep.EndStep:
                case TurnStep.Cleanup: return TurnPhase.Ending;
                default: return TurnPhase.Combat;
            }
        }

        public static bool IsMainPhase(this TurnStep step) =>
            step == TurnStep.PrecombatMain || step == TurnStep.PostcombatMain;

        public static bool IsCombat(this TurnStep step) => step >= TurnStep.BeginningOfCombat && step <= TurnStep.EndOfCombat;
    }
}

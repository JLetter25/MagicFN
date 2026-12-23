using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Upper limits that no real game comes near. They exist because an endless loop would freeze Unity, and
    /// because some card combinations really do go on forever.
    /// </summary>
    public sealed class GameLimits
    {
        /// <summary>Rounds of state-based actions before a player gets priority.</summary>
        public int StateBasedActionRounds { get; set; } = 500;

        /// <summary>Recalculations of continuous effects while carrying out one action.</summary>
        public int Recalculations { get; set; } = 50000;

        /// <summary>Things the engine does on its own between two player decisions.</summary>
        public int StepsPerAction { get; set; } = 20000;

        /// <summary>Triggered abilities that go on the stack in one turn.</summary>
        public int TriggersPerTurn { get; set; } = 2000;

        /// <summary>Permanents on the battlefield, because tokens can multiply without end.</summary>
        public int Permanents { get; set; } = 2000;
    }

    /// <summary>Thrown inside the engine when a limit is reached. GameEngine catches it and ends the game safely.</summary>
    public sealed class GameLoopException : Exception
    {
        public GameLoopException(string limit, int value, string message) : base(message)
        {
            Limit = limit;
            Value = value;
        }

        /// <summary>The property of <see cref="GameLimits"/> that was reached.</summary>
        public string Limit { get; }
        public int Value { get; }
    }

    /// <summary>Counts repeated work and stops it when there is far too much of it.</summary>
    internal sealed class LoopGuard
    {
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>();

        public LoopGuard(GameLimits limits)
        {
            Limits = limits;
        }

        public GameLimits Limits { get; }

        public void Reset(params string[] names)
        {
            foreach (var name in names) _counts.Remove(name);
        }

        /// <summary>Counts one more of something.</summary>
        /// <param name="name">The property of <see cref="GameLimits"/> that applies.</param>
        /// <param name="limit">Its value.</param>
        /// <param name="describe">What was going on, for the diagnostic message.</param>
        public void Count(string name, int limit, Func<string> describe)
        {
            _counts.TryGetValue(name, out var count);
            _counts[name] = ++count;
            Check(name, count, limit, describe);
        }

        public static void Check(string name, int value, int limit, Func<string> describe)
        {
            if (value > limit) throw new GameLoopException(name, limit, $"Stopped after {limit} {ToWords(name)}. {describe()}");
        }

        private static string ToWords(string name) =>
            string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
    }
}

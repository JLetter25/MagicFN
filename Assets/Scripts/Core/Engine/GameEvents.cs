using System;
using System.Collections.Generic;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Something that happened in the game. Events carry their own data, because the game may already have
    /// moved on by the time a listener receives them.
    /// </summary>
    public abstract class GameEvent
    {
        /// <summary>Counts up from 1 over the whole game.</summary>
        public int Sequence { get; internal set; }

        /// <summary>The line in the game log, or null for events that are too frequent to log.</summary>
        public string Text { get; internal set; }
    }

    public sealed class PhaseChanged : GameEvent
    {
        internal PhaseChanged(int turnNumber, int activePlayerId, TurnStep step)
        {
            TurnNumber = turnNumber;
            ActivePlayerId = activePlayerId;
            Step = step;
        }

        public int TurnNumber { get; }
        public int ActivePlayerId { get; }
        public TurnStep Step { get; }
        public TurnPhase Phase => Step.GetPhase();
    }

    /// <summary>An effect has ended this game without a winner, and a new one begins with the same cards.</summary>
    public sealed class GameRestarted : GameEvent
    {
        internal GameRestarted(int startingPlayerId)
        {
            StartingPlayerId = startingPlayerId;
        }

        public int StartingPlayerId { get; }
    }

    public sealed class PriorityChanged : GameEvent
    {
        internal PriorityChanged(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }
    }

    public sealed class ChoiceRequested : GameEvent
    {
        internal ChoiceRequested(PendingChoice choice)
        {
            Choice = choice;
        }

        public PendingChoice Choice { get; }
    }

    public sealed class CardMoved : GameEvent
    {
        internal CardMoved(int cardId, int ownerId, ZoneType from, ZoneType to)
        {
            CardId = cardId;
            OwnerId = ownerId;
            From = from;
            To = to;
        }

        public int CardId { get; }
        public int OwnerId { get; }
        public ZoneType From { get; }
        public ZoneType To { get; }
    }

    /// <summary>Follows the move of a card that was drawn. The cards of an opening hand do not count.</summary>
    public sealed class CardDrawn : GameEvent
    {
        internal CardDrawn(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }
    }

    public sealed class CreatureDied : GameEvent
    {
        internal CreatureDied(int cardId, int controllerId)
        {
            CardId = cardId;
            ControllerId = controllerId;
        }

        public int CardId { get; }

        /// <summary>Who controlled it on the battlefield.</summary>
        public int ControllerId { get; }
    }

    public sealed class CardTapped : GameEvent
    {
        internal CardTapped(int cardId, bool isTapped)
        {
            CardId = cardId;
            IsTapped = isTapped;
        }

        public int CardId { get; }

        /// <summary>False when the card was untapped.</summary>
        public bool IsTapped { get; }
    }

    public sealed class SpellCast : GameEvent
    {
        internal SpellCast(StackItem item)
        {
            Item = item;
        }

        public StackItem Item { get; }
    }

    /// <summary>An activated ability went on the stack. Mana abilities do not use the stack.</summary>
    public sealed class AbilityActivated : GameEvent
    {
        internal AbilityActivated(StackItem item)
        {
            Item = item;
        }

        public StackItem Item { get; }
    }

    /// <summary>A triggered ability went on the stack.</summary>
    public sealed class AbilityTriggered : GameEvent
    {
        internal AbilityTriggered(StackItem item)
        {
            Item = item;
        }

        public StackItem Item { get; }
    }

    /// <summary>A spell or ability left the stack without resolving.</summary>
    public sealed class StackItemRemoved : GameEvent
    {
        internal StackItemRemoved(StackItem item, bool isCountered, bool hasLostTargets = false)
        {
            Item = item;
            IsCountered = isCountered;
            HasLostTargets = hasLostTargets;
        }

        public StackItem Item { get; }

        /// <summary>False when it stops for another reason, such as an "if" that is not true any more.</summary>
        public bool IsCountered { get; }

        /// <summary>True when it had no legal targets left.</summary>
        public bool HasLostTargets { get; }
    }

    public sealed class TokenCreated : GameEvent
    {
        internal TokenCreated(int cardId, int playerId)
        {
            CardId = cardId;
            PlayerId = playerId;
        }

        public int CardId { get; }
        public int PlayerId { get; }
    }

    public sealed class CountersChanged : GameEvent
    {
        internal CountersChanged(int cardId, string counterType, int count, int change)
        {
            CardId = cardId;
            CounterType = counterType;
            Count = count;
            Change = change;
        }

        public int CardId { get; }
        public string CounterType { get; }

        /// <summary>The new number of these counters.</summary>
        public int Count { get; }

        /// <summary>How many more or, below 0, fewer there are than before.</summary>
        public int Change { get; }
    }

    public sealed class PermanentAttached : GameEvent
    {
        internal PermanentAttached(int cardId, int? attachedToId)
        {
            CardId = cardId;
            AttachedToId = attachedToId;
        }

        public int CardId { get; }

        /// <summary>Null when it came off.</summary>
        public int? AttachedToId { get; }
    }

    public sealed class ControlChanged : GameEvent
    {
        internal ControlChanged(int cardId, int controllerId)
        {
            CardId = cardId;
            ControllerId = controllerId;
        }

        public int CardId { get; }
        public int ControllerId { get; }
    }

    /// <summary>Permanents phased out or in. By that they have not left the battlefield or entered it (702.26d).</summary>
    public sealed class PermanentsPhased : GameEvent
    {
        internal PermanentsPhased(IReadOnlyList<int> cardIds, bool isOut)
        {
            CardIds = cardIds;
            IsOut = isOut;
        }

        public IReadOnlyList<int> CardIds { get; }
        public bool IsOut { get; }
    }

    public sealed class CardTransformed : GameEvent
    {
        internal CardTransformed(int cardId, int faceIndex, string before)
        {
            CardId = cardId;
            FaceIndex = faceIndex;
            Before = before;
        }

        public int CardId { get; }
        public int FaceIndex { get; }

        /// <summary>Its name until then. Null for a face-down permanent that was turned face up.</summary>
        public string Before { get; }
    }

    /// <summary>Something could not be carried out because of a mistake in this program, and the game goes on without it.</summary>
    public sealed class FaultSkipped : GameEvent
    {
        internal FaultSkipped(string name, Exception fault)
        {
            Name = name;
            Fault = fault;
        }

        /// <summary>The spell or ability that it happened in, or null.</summary>
        public string Name { get; }
        public Exception Fault { get; }
    }

    /// <summary>
    /// The engine stopped a loop that would have gone on forever. The game ends as a draw, which is also what the
    /// rules of Magic say about a loop that nobody can stop.
    /// </summary>
    public sealed class LoopGuardTripped : GameEvent
    {
        internal LoopGuardTripped(string limit, int value, string diagnostics)
        {
            Limit = limit;
            Value = value;
            Diagnostics = diagnostics;
        }

        /// <summary>The property of <see cref="GameLimits"/> that was reached.</summary>
        public string Limit { get; }
        public int Value { get; }

        /// <summary>What was going on.</summary>
        public string Diagnostics { get; }
    }

    public sealed class StackResolved : GameEvent
    {
        internal StackResolved(StackItem item)
        {
            Item = item;
        }

        public StackItem Item { get; }
    }

    public sealed class ManaAdded : GameEvent
    {
        internal ManaAdded(int playerId, int? sourceCardId, IReadOnlyList<ManaType> mana)
        {
            PlayerId = playerId;
            SourceCardId = sourceCardId;
            Mana = mana;
        }

        public int PlayerId { get; }
        public int? SourceCardId { get; }
        public IReadOnlyList<ManaType> Mana { get; }
    }

    public sealed class AttackersDeclared : GameEvent
    {
        internal AttackersDeclared(int playerId, IReadOnlyList<AttackDeclaration> attacks)
        {
            PlayerId = playerId;
            Attacks = attacks;
        }

        public int PlayerId { get; }
        public IReadOnlyList<AttackDeclaration> Attacks { get; }
    }

    public sealed class BlockersDeclared : GameEvent
    {
        internal BlockersDeclared(int playerId, IReadOnlyList<BlockDeclaration> blocks)
        {
            PlayerId = playerId;
            Blocks = blocks;
        }

        public int PlayerId { get; }
        public IReadOnlyList<BlockDeclaration> Blocks { get; }
    }

    public sealed class DamageDealt : GameEvent
    {
        internal DamageDealt(int sourceCardId, int sourceControllerId, GameTarget target, int amount, bool isCombatDamage)
        {
            SourceCardId = sourceCardId;
            SourceControllerId = sourceControllerId;
            Target = target;
            Amount = amount;
            IsCombatDamage = isCombatDamage;
        }

        public int SourceCardId { get; }

        /// <summary>Who controlled the source at that moment.</summary>
        public int SourceControllerId { get; }
        public GameTarget Target { get; }
        public int Amount { get; }
        public bool IsCombatDamage { get; }
    }

    public sealed class LifeChanged : GameEvent
    {
        internal LifeChanged(int playerId, int change, int life)
        {
            PlayerId = playerId;
            Change = change;
            Life = life;
        }

        public int PlayerId { get; }
        public int Change { get; }

        /// <summary>The new total.</summary>
        public int Life { get; }
    }

    public enum StateBasedAction
    {
        ZeroLife,
        EmptyLibraryDraw,
        TenPoison,
        CommanderDamage,
        ZeroToughness,
        LethalDamage,
        ZeroLoyalty,
        LegendRule,
        CommanderReturn,
        ZeroDefense,
        /// <summary>An Aura that is not attached to anything it can enchant goes to the graveyard.</summary>
        IllegalAura,
        /// <summary>An Equipment on something that is not a creature, or one that has become a creature itself, comes off and stays on the battlefield.</summary>
        IllegalEquipment,
        /// <summary>+1/+1 and -1/-1 counters remove each other in pairs.</summary>
        CounterCancellation,
        /// <summary>A permanent that can't have more than a number of counters loses the others.</summary>
        CounterLimit,
        /// <summary>A token outside the battlefield ceases to exist.</summary>
        TokenCeased,
        /// <summary>A Saga is sacrificed after its last chapter.</summary>
        SagaFinished,
        /// <summary>"You lose the game" and "you win the game".</summary>
        CardEffect,
        /// <summary>Only the newest permanent with the supertype "World" stays.</summary>
        WorldRule,
        /// <summary>A battle that nobody protects gets another protector, or goes to the graveyard if nobody can be one.</summary>
        BattleProtector
    }

    public sealed class SbaTriggered : GameEvent
    {
        internal SbaTriggered(StateBasedAction action, int playerId, int? cardId)
        {
            Action = action;
            PlayerId = playerId;
            CardId = cardId;
        }

        public StateBasedAction Action { get; }
        public int PlayerId { get; }
        public int? CardId { get; }
    }

    /// <summary>One coin of a flip.</summary>
    public readonly struct CoinResult
    {
        internal CoinResult(bool isHeads, bool isIgnored) => (IsHeads, IsIgnored) = (isHeads, isIgnored);

        public bool IsHeads { get; }

        /// <summary>True for the coins that do not count, as with Krark's Thumb.</summary>
        public bool IsIgnored { get; }
    }

    /// <summary>A player has flipped a coin (705).</summary>
    public sealed class CoinFlipped : GameEvent
    {
        internal CoinFlipped(int playerId, int sourceCardId, GameTarget subject, IReadOnlyList<CoinResult> coins, bool? calledHeads, bool? hasWon)
        {
            PlayerId = playerId;
            SourceCardId = sourceCardId;
            Subject = subject;
            Coins = coins;
            CalledHeads = calledHeads;
            HasWon = hasWon;
        }

        public int PlayerId { get; }
        public int SourceCardId { get; }

        /// <summary>The card or player that it is for, or None.</summary>
        public GameTarget Subject { get; }

        /// <summary>All but one of them are ignored.</summary>
        public IReadOnlyList<CoinResult> Coins { get; }

        /// <summary>Null when nobody called, because the card only asks for heads or tails, or because an effect decides the flip.</summary>
        public bool? CalledHeads { get; }

        /// <summary>Null when nobody wins or loses the flip.</summary>
        public bool? HasWon { get; }
    }

    /// <summary>One die of a roll, before anything is added to it.</summary>
    public readonly struct DieResult
    {
        internal DieResult(int number, bool isIgnored) => (Number, IsIgnored) = (number, isIgnored);

        public int Number { get; }
        public bool IsIgnored { get; }
    }

    /// <summary>A player has rolled dice, or changed what they show (706).</summary>
    public sealed class DiceRolled : GameEvent
    {
        internal DiceRolled(int playerId, int sourceCardId, GameTarget subject, int sides, IReadOnlyList<DieResult> dice, IReadOnlyList<int> results, bool isChange)
        {
            PlayerId = playerId;
            SourceCardId = sourceCardId;
            Subject = subject;
            Sides = sides;
            Dice = dice;
            Results = results;
            IsChange = isChange;
        }

        public int PlayerId { get; }
        public int SourceCardId { get; }

        /// <summary>The card or player that it is for, or None.</summary>
        public GameTarget Subject { get; }
        public int Sides { get; }
        public IReadOnlyList<DieResult> Dice { get; }

        /// <summary>What the dice that count have become, with what was added to them.</summary>
        public IReadOnlyList<int> Results { get; }

        /// <summary>True when a player has changed the results of the roll before.</summary>
        public bool IsChange { get; }
    }

    public sealed class PlayerLost : GameEvent
    {
        internal PlayerLost(int playerId, string reason)
        {
            PlayerId = playerId;
            Reason = reason;
        }

        public int PlayerId { get; }
        public string Reason { get; }
    }

    public sealed class GameEnded : GameEvent
    {
        internal GameEnded(int? winnerId)
        {
            WinnerId = winnerId;
        }

        /// <summary>Null for a draw: the last players lost at the same time, or the game was stuck in a loop.</summary>
        public int? WinnerId { get; }
    }
}

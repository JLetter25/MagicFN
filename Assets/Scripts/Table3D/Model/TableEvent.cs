using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    public enum TableEventKind
    {
        TurnBegins,

        /// <summary>What the player did in the turn that is over, in numbers, which is the text.</summary>
        TurnEnds,
        CardMoved,
        TokenMade,
        SpellCast,
        AbilityUsed,

        /// <summary>An ability that went off by itself.</summary>
        AbilityTriggered,

        /// <summary>A spell or ability was countered, or has lost its targets.</summary>
        Stopped,
        Attack,
        Block,
        Damage,
        LifeChanged,
        PlayerOut,

        /// <summary>Counters were put on a permanent or taken away.</summary>
        CountersChanged,

        /// <summary>A permanent now belongs to the side of another player.</summary>
        ControlChanged,

        /// <summary>A permanent phased "out" or "in", which is the text.</summary>
        Phased,

        /// <summary>Somebody flipped a coin or rolled dice. The card is what says so, and the target what it is for.</summary>
        Chance,

        /// <summary>A permanent turned over to its other side. The text is its name until then, and empty when it was turned face up.</summary>
        Turned
    }

    /// <summary>
    /// Something that happened, as far as one player may know it. The table moves its cards by these, and tells what went on.
    /// It is plain data that does not depend on the game, so it can come from another computer.
    /// </summary>
    public sealed class TableEvent
    {
        /// <summary>The text of <see cref="TableEventKind.Stopped"/> when it was countered.</summary>
        internal const string Countered = "is countered";

        public TableEvent(TableEventKind kind, int playerId)
        {
            Kind = kind;
            PlayerId = playerId;
        }

        public TableEventKind Kind { get; }

        /// <summary>Who did it or whom it happened to. For a card that moved, its owner.</summary>
        public int PlayerId { get; }

        /// <summary>The card it is about, or the one that did it. Null when you may not know which one it is.</summary>
        public TableCard Card { get; set; }

        /// <summary>What was attacked, blocked or damaged, or what a spell or ability aims at.</summary>
        public TableCard TargetCard { get; set; }
        public int? TargetPlayerId { get; set; }

        /// <summary>For cards that moved.</summary>
        public ZoneType FromZone { get; set; }
        public ZoneType ToZone { get; set; }

        /// <summary>Damage, or the change of a life total or of the number of counters.</summary>
        public int Amount { get; set; }

        /// <summary>What an ability does, why a player is out or a permanent dies, or the kind of counter.</summary>
        public string Text { get; set; } = "";

        /// <summary>What the coin or the dice showed. Null for everything else.</summary>
        public TableChance Chance { get; set; }

        /// <summary>For combat damage.</summary>
        public bool IsCombat { get; set; }

        /// <summary>True for what always happens or follows from the event before it: the opening hands, the card of each turn, and life lost to damage.</summary>
        public bool IsRoutine { get; set; }
    }

    /// <summary>Turns the events of the rules engine into those that one player may see.</summary>
    internal sealed class TableEventRecorder
    {
        private readonly int _viewerId;
        private readonly List<TableEvent> _waiting = new List<TableEvent>();
        private GameEvent _last;
        private int _turn;
        private int? _activePlayerId;
        private bool _isDrawStep;
        private StatsCounter _stats;

        /// <summary>Why permanents are about to leave, by card.</summary>
        private readonly Dictionary<int, string> _causes = new Dictionary<int, string>();

        public TableEventRecorder(int viewerId)
        {
            _viewerId = viewerId;
        }

        /// <summary>What happened since the last time.</summary>
        public IReadOnlyList<TableEvent> Take()
        {
            if (_waiting.Count == 0) return Array.Empty<TableEvent>();
            var events = _waiting.ToList();
            _waiting.Clear();
            return events;
        }

        /// <summary>The numbers of the game so far.</summary>
        public TableStats GetStats(GameState state) => (_stats ?? new StatsCounter(state.Players.Count)).Get();

        public void Listen(GameEvent gameEvent, GameState state)
        {
            (_stats ??= new StatsCounter(state.Players.Count)).Listen(gameEvent, state);
            var events = Translate(gameEvent, state).ToList();
            var place = _waiting.Count;
            if (gameEvent is SpellCast || gameEvent is AbilityActivated)
            {
                // What it cost has happened before, but is understood better after what it was for.
                while (place > 0 && IsPayment(_waiting[place - 1], events[0].PlayerId)) place--;
            }
            _waiting.InsertRange(place, events);
            _last = gameEvent;
        }

        private static bool IsPayment(TableEvent item, int playerId) => item.PlayerId == playerId && !item.IsRoutine &&
            ((item.Kind == TableEventKind.LifeChanged && item.Amount < 0) || (item.Kind == TableEventKind.CountersChanged && item.Amount < 0) ||
             (item.Kind == TableEventKind.CardMoved && item.Text.Length == 0 && (item.ToZone == ZoneType.Graveyard || item.ToZone == ZoneType.Exile) &&
              (item.FromZone == ZoneType.Battlefield || item.FromZone == ZoneType.Hand || item.FromZone == ZoneType.Graveyard)));

        private IEnumerable<TableEvent> Translate(GameEvent gameEvent, GameState state)
        {
            // Also for a card that has left the game since, such as a token that died.
            TableCard Show(int cardId)
            {
                var card = state.GetCard(cardId);
                return TableCard.FaceUp(state, card.OwnerId, new[] { card }, _viewerId);
            }

            TableEvent Aim(TableEvent item, IReadOnlyList<GameTarget> targets)
            {
                var target = targets.FirstOrDefault(t => t.CardId != null || t.PlayerId != null);
                item.TargetPlayerId = target.PlayerId;
                item.TargetCard = target.CardId is int id ? Show(id) : null;
                return item;
            }

            switch (gameEvent)
            {
                case GameRestarted _: (_turn, _activePlayerId) = (0, null); break;
                case PhaseChanged phase:
                    _isDrawStep = phase.Step == TurnStep.Draw;
                    if (phase.TurnNumber == _turn) yield break;
                    _turn = phase.TurnNumber;
                    var numbers = _stats.EndTurn();
                    if (_activePlayerId is int last && numbers[last].Describe() is string summary && summary.Length > 0) yield return new TableEvent(TableEventKind.TurnEnds, last) { Text = summary };
                    _activePlayerId = phase.ActivePlayerId;
                    yield return new TableEvent(TableEventKind.TurnBegins, phase.ActivePlayerId) { Amount = phase.TurnNumber };
                    break;
                case SbaTriggered rule:
                    if (rule.CardId is int subject && DescribeCause(rule.Action) is string cause) _causes[subject] = cause;
                    break;
                case CardMoved moved:
                    var why = moved.From == ZoneType.Battlefield && _causes.TryGetValue(moved.CardId, out var known) ? known : "";
                    _causes.Remove(moved.CardId);
                    yield return new TableEvent(TableEventKind.CardMoved, moved.OwnerId)
                    {
                        Card = IsKnown(moved, state) ? Show(moved.CardId) : null, FromZone = moved.From, ToZone = moved.To, Text = why,
                        IsRoutine = (_isDrawStep || _turn == 0) && moved.From == ZoneType.Library && moved.To == ZoneType.Hand
                    };
                    break;
                case TokenCreated token:
                    yield return new TableEvent(TableEventKind.TokenMade, token.PlayerId) { Card = Show(token.CardId), ToZone = ZoneType.Battlefield };
                    break;
                case SpellCast cast:
                    yield return Aim(new TableEvent(TableEventKind.SpellCast, cast.Item.ControllerId) { Card = Show(cast.Item.SourceCardId), Text = cast.Item.DescribeModes() }, cast.Item.Targets);
                    break;
                case AbilityActivated used: yield return FromAbility(TableEventKind.AbilityUsed, used.Item); break;
                case AbilityTriggered triggered: yield return FromAbility(TableEventKind.AbilityTriggered, triggered.Item); break;
                case StackItemRemoved removed:
                    yield return new TableEvent(TableEventKind.Stopped, removed.Item.ControllerId)
                    {
                        Card = Show(removed.Item.SourceCardId), Text = removed.IsCountered ? TableEvent.Countered : removed.HasLostTargets ? "has no target any more" : "no longer applies"
                    };
                    break;
                case AttackersDeclared attack:
                    foreach (var one in attack.Attacks) yield return Aim(new TableEvent(TableEventKind.Attack, attack.PlayerId) { Card = Show(one.AttackerId) }, new[] { one.Target });
                    break;
                case BlockersDeclared block:
                    foreach (var one in block.Blocks)
                    {
                        yield return Aim(new TableEvent(TableEventKind.Block, block.PlayerId) { Card = Show(one.BlockerId) }, new[] { GameTarget.Card(one.AttackerId) });
                    }
                    break;
                case DamageDealt damage:
                    var source = state.GetCard(damage.SourceCardId);
                    yield return Aim(new TableEvent(TableEventKind.Damage, source.ControllerId)
                    {
                        Card = Show(damage.SourceCardId), Amount = damage.Amount, IsCombat = damage.IsCombatDamage
                    }, new[] { damage.Target });
                    break;
                case LifeChanged life:
                    yield return new TableEvent(TableEventKind.LifeChanged, life.PlayerId)
                    {
                        Amount = life.Change, IsRoutine = life.Change < 0 && _last is DamageDealt hit && hit.Target.PlayerId == life.PlayerId
                    };
                    break;
                case CountersChanged counters when IsWorthTelling(counters):
                    var bearer = state.GetCard(counters.CardId);
                    yield return new TableEvent(TableEventKind.CountersChanged, bearer.ControllerId) { Card = Show(counters.CardId), Amount = counters.Change, Text = counters.CounterType };
                    break;
                case ControlChanged control:
                    yield return new TableEvent(TableEventKind.ControlChanged, control.ControllerId) { Card = Show(control.CardId) };
                    break;
                case CardTransformed turned:
                    yield return new TableEvent(TableEventKind.Turned, state.GetCard(turned.CardId).ControllerId) { Card = Show(turned.CardId), Text = turned.Before ?? "" };
                    break;
                case PermanentsPhased phased:
                    foreach (var id in phased.CardIds) yield return new TableEvent(TableEventKind.Phased, state.GetCard(id).ControllerId) { Card = Show(id), Text = phased.IsOut ? "out" : "in" };
                    break;
                case CoinFlipped coin:
                    yield return FromChance(coin.PlayerId, coin.SourceCardId, coin.Subject, new TableChance(0, coin.Coins.Select(c => new ChancePiece(c.IsHeads ? 1 : 0, c.IsIgnored)).ToList(), Array.Empty<int>())
                    {
                        CalledHeads = coin.CalledHeads, HasWon = coin.HasWon
                    });
                    break;
                case DiceRolled roll:
                    yield return FromChance(roll.PlayerId, roll.SourceCardId, roll.Subject,
                        new TableChance(roll.Sides, roll.Dice.Select(d => new ChancePiece(d.Number, d.IsIgnored)).ToList(), roll.Results) { IsChange = roll.IsChange });
                    break;
                case PlayerLost lost: yield return new TableEvent(TableEventKind.PlayerOut, lost.PlayerId) { Text = lost.Reason }; break;
            }

            TableEvent FromChance(int playerId, int sourceId, GameTarget subject, TableChance chance)
            {
                var source = state.GetCard(sourceId);
                var isKnown = source.HasLeftGame || (source.Zone != ZoneType.Library && source.IsKnownTo(_viewerId));
                return Aim(new TableEvent(TableEventKind.Chance, playerId) { Card = isKnown ? Show(sourceId) : null, Chance = chance }, new[] { subject });
            }

            TableEvent FromAbility(TableEventKind kind, StackItem item)
            {
                // "Elf: Draw a card" becomes "Draw a card".
                var text = item.Describe();
                var result = new TableEvent(kind, item.ControllerId) { Text = text.StartsWith(item.Name + ": ", StringComparison.Ordinal) ? text.Substring(item.Name.Length + 2) : "" };
                // An ability from a hand has been shown to everybody by using it, but from a library it may not have been.
                result.Card = state.TryGetCard(item.SourceCardId, out var card) && card.Zone != ZoneType.Library && card.IsKnownTo(_viewerId) ? Show(item.SourceCardId) : null;
                return Aim(result, item.Targets);
            }
        }

        /// <summary>The numbers that planeswalkers, battles and Sagas go by change all the time, and are on the card.</summary>
        private static bool IsWorthTelling(CountersChanged counters) => counters.CounterType != CounterType.Loyalty && counters.CounterType != CounterType.Defense &&
            counters.CounterType != CounterType.Lore && counters.CounterType != CounterType.Time;

        /// <summary>Goes after "Bear dies" and the like. Null for what needs no reason.</summary>
        private static string DescribeCause(StateBasedAction action)
        {
            switch (action)
            {
                case StateBasedAction.LethalDamage: return "from damage";
                case StateBasedAction.ZeroToughness: return "with no toughness left";
                case StateBasedAction.ZeroLoyalty: return "with no loyalty left";
                case StateBasedAction.LegendRule: return "by the legend rule";
                case StateBasedAction.WorldRule: return "for a newer world";
                case StateBasedAction.IllegalAura: return "with nothing to enchant";
                case StateBasedAction.BattleProtector: return "with nobody to protect it";
                case StateBasedAction.SagaFinished: return "after its last chapter";
                default: return null;
            }
        }

        /// <summary>
        /// Whether the player may know which card moved. In doubt they may not. Events arrive after the whole action, so a card
        /// that went through exile and on may have been there face down.
        /// </summary>
        private bool IsKnown(CardMoved moved, GameState state)
        {
            bool IsOpen(ZoneType zone) => zone != ZoneType.Hand && zone != ZoneType.Library && zone != ZoneType.Exile;
            if (IsOpen(moved.From) || IsOpen(moved.To)) return true;
            var card = state.GetCard(moved.CardId);
            if (moved.To == ZoneType.Exile) return card.Zone == ZoneType.Exile && card.IsKnownTo(_viewerId);
            return moved.OwnerId == _viewerId && (moved.From == ZoneType.Hand || moved.To == ZoneType.Hand);
        }
    }
}

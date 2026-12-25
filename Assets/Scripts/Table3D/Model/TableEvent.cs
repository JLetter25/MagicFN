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
        PlayerOut
    }

    /// <summary>
    /// Something that happened, as far as one player may know it. The table moves its cards by these, and tells what went on.
    /// It is plain data that does not depend on the game, so it can come from another computer.
    /// </summary>
    public sealed class TableEvent
    {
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

        /// <summary>Damage, or the change of a life total.</summary>
        public int Amount { get; set; }

        /// <summary>What an ability does, or why a player is out.</summary>
        public string Text { get; set; } = "";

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
        private bool _isDrawStep;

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

        public void Listen(GameEvent gameEvent, GameState state)
        {
            _waiting.AddRange(Translate(gameEvent, state));
            _last = gameEvent;
        }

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
                case PhaseChanged phase:
                    _isDrawStep = phase.Step == TurnStep.Draw;
                    if (phase.TurnNumber == _turn) yield break;
                    _turn = phase.TurnNumber;
                    yield return new TableEvent(TableEventKind.TurnBegins, phase.ActivePlayerId) { Amount = phase.TurnNumber };
                    break;
                case CardMoved moved:
                    yield return new TableEvent(TableEventKind.CardMoved, moved.OwnerId)
                    {
                        Card = IsKnown(moved, state) ? Show(moved.CardId) : null, FromZone = moved.From, ToZone = moved.To,
                        IsRoutine = (_isDrawStep || _turn == 0) && moved.From == ZoneType.Library && moved.To == ZoneType.Hand
                    };
                    break;
                case TokenCreated token:
                    yield return new TableEvent(TableEventKind.TokenMade, token.PlayerId) { Card = Show(token.CardId), ToZone = ZoneType.Battlefield };
                    break;
                case SpellCast cast:
                    yield return Aim(new TableEvent(TableEventKind.SpellCast, cast.Item.ControllerId) { Card = Show(cast.Item.SourceCardId) }, cast.Item.Targets);
                    break;
                case AbilityActivated used: yield return FromAbility(TableEventKind.AbilityUsed, used.Item); break;
                case AbilityTriggered triggered: yield return FromAbility(TableEventKind.AbilityTriggered, triggered.Item); break;
                case StackItemRemoved removed:
                    yield return new TableEvent(TableEventKind.Stopped, removed.Item.ControllerId)
                    {
                        Card = Show(removed.Item.SourceCardId), Text = removed.IsCountered ? "is countered" : "has no target any more"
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
                case PlayerLost lost: yield return new TableEvent(TableEventKind.PlayerOut, lost.PlayerId) { Text = lost.Reason }; break;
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

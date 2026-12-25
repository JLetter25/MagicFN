using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>The kinds of sounds in a game. Each can be turned off by itself.</summary>
    public enum SoundType
    {
        /// <summary>A creature enters the battlefield.</summary>
        Creature,
        CreatureDamage,
        PlayerDamage,

        /// <summary>A spell or ability takes several creatures off the battlefield at once.</summary>
        BoardWipe,
        Instant,
        Sorcery
    }

    /// <summary>Decides which sounds fit what happens in a game. Each is heard once per action, however often it applies.</summary>
    internal sealed class SoundCues
    {
        /// <summary>Fewer creatures than this are not a board wipe.</summary>
        private const int WipedCreatures = 3;

        private readonly HashSet<SoundType> _action = new HashSet<SoundType>();
        private readonly HashSet<SoundType> _waiting = new HashSet<SoundType>();
        private int _creaturesGone;
        private bool _isCombatOrLoss;

        public void Listen(GameEvent gameEvent, GameState state)
        {
            switch (gameEvent)
            {
                case SpellCast cast:
                    // The card may have left the stack since. Its text is the same everywhere.
                    var spell = state.GetCard(cast.Item.SourceCardId).Face;
                    if (spell.HasType("Instant")) _action.Add(SoundType.Instant);
                    else if (spell.HasType("Sorcery")) _action.Add(SoundType.Sorcery);
                    break;
                case TokenCreated token when state.GetCard(token.CardId).Face.IsCreature:
                case CardMoved moved when moved.To == ZoneType.Battlefield && moved.From != ZoneType.PhasedOut && state.GetCard(moved.CardId).Face.IsCreature:
                    _action.Add(SoundType.Creature);
                    break;
                case CardMoved left when left.From == ZoneType.Battlefield && left.To != ZoneType.PhasedOut && state.GetCard(left.CardId).Face.IsCreature:
                    _creaturesGone++;
                    break;
                case DamageDealt damage:
                    if (damage.IsCombatDamage) _isCombatOrLoss = true;
                    if (damage.Target.PlayerId != null) _action.Add(SoundType.PlayerDamage);
                    else if (damage.Target.CardId is int id && state.GetCard(id).Face.IsCreature) _action.Add(SoundType.CreatureDamage);
                    break;
                case PlayerLost _:
                    _isCombatOrLoss = true;
                    break;
            }
        }

        /// <summary>Ends the action that the last events belong to.</summary>
        public void FinishAction()
        {
            if (_creaturesGone >= WipedCreatures && !_isCombatOrLoss) _action.Add(SoundType.BoardWipe);
            _waiting.UnionWith(_action);
            _action.Clear();
            _creaturesGone = 0;
            _isCombatOrLoss = false;
        }

        /// <summary>What there is to hear since the last time.</summary>
        public IReadOnlyList<SoundType> Take()
        {
            if (_waiting.Count == 0) return Array.Empty<SoundType>();
            var sounds = _waiting.OrderBy(s => s).ToList();
            _waiting.Clear();
            return sounds;
        }
    }
}

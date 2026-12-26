using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>What there is to count about a player. The numbers go over the network in this order.</summary>
    public enum StatKind { CardsDrawn, SpellsCast, CreaturesCast, TokensMade, DamageToPlayers, DamageToPermanents, DamageTaken, LifeGained, CreaturesLost }

    /// <summary>What one player did and suffered in some time, in numbers that everybody may know.</summary>
    public sealed class PlayerStats
    {
        private static readonly (StatKind Kind, string Name, string One, string Many)[] Words =
        {
            (StatKind.CardsDrawn, "Cards drawn", "card drawn", "cards drawn"),
            (StatKind.SpellsCast, "Spells cast", "spell cast", "spells cast"),
            (StatKind.CreaturesCast, "Creatures cast", "creature cast", "creatures cast"),
            (StatKind.TokensMade, "Tokens made", "token made", "tokens made"),
            (StatKind.DamageToPlayers, "Damage to players", "damage to players", "damage to players"),
            (StatKind.DamageToPermanents, "Damage to permanents", "damage to permanents", "damage to permanents"),
            (StatKind.DamageTaken, "Damage taken", "damage taken", "damage taken"),
            (StatKind.LifeGained, "Life gained", "life gained", "life gained"),
            (StatKind.CreaturesLost, "Creatures lost", "creature lost", "creatures lost")
        };

        public static IReadOnlyList<StatKind> Kinds { get; } = Words.Select(w => w.Kind).ToArray();

        private readonly int[] _numbers;

        public PlayerStats() => _numbers = new int[Words.Length];

        /// <summary>For numbers that come from another computer.</summary>
        internal PlayerStats(IReadOnlyList<int> numbers)
        {
            if (numbers.Count != Words.Length) throw new ArgumentException("There is one number for each kind.", nameof(numbers));
            _numbers = numbers.ToArray();
        }

        internal IReadOnlyList<int> Numbers => _numbers;

        public int this[StatKind kind] => _numbers[(int)kind];

        internal void Add(StatKind kind, int amount) => _numbers[(int)kind] += amount;

        internal PlayerStats Copy() => new PlayerStats(_numbers);

        /// <summary>For example "Cards drawn".</summary>
        public static string NameOf(StatKind kind) => Words[(int)kind].Name;

        /// <summary>Everything that is not zero, such as "2 cards drawn, 1 spell cast". Empty when there is nothing.</summary>
        public string Describe() => string.Join(", ", Words.Where(w => this[w.Kind] > 0).Select(w => $"{this[w.Kind]} {(this[w.Kind] == 1 ? w.One : w.Many)}"));
    }

    /// <summary>The numbers of all players, by player.</summary>
    public sealed class TableStats
    {
        internal TableStats(IReadOnlyList<PlayerStats> turn, IReadOnlyList<PlayerStats> lastTurn, IReadOnlyList<PlayerStats> game)
        {
            Turn = turn;
            LastTurn = lastTurn;
            Game = game;
        }

        /// <summary>Since the turn began that is going on.</summary>
        public IReadOnlyList<PlayerStats> Turn { get; }

        /// <summary>The turn before that.</summary>
        public IReadOnlyList<PlayerStats> LastTurn { get; }
        public IReadOnlyList<PlayerStats> Game { get; }
    }

    /// <summary>Counts what happens in a game.</summary>
    internal sealed class StatsCounter
    {
        private readonly List<PlayerStats> _turn;
        private readonly List<PlayerStats> _game;
        private List<PlayerStats> _lastTurn;

        public StatsCounter(int players)
        {
            List<PlayerStats> Create() => Enumerable.Range(0, players).Select(_ => new PlayerStats()).ToList();
            (_turn, _lastTurn, _game) = (Create(), Create(), Create());
        }

        public TableStats Get() => new TableStats(_turn.Select(s => s.Copy()).ToList(), _lastTurn, _game.Select(s => s.Copy()).ToList());

        /// <returns>The numbers of the turn that is over, by player.</returns>
        public IReadOnlyList<PlayerStats> EndTurn()
        {
            _lastTurn = _turn.ToList();
            for (var i = 0; i < _turn.Count; i++) _turn[i] = new PlayerStats();
            return _lastTurn;
        }

        public void Listen(GameEvent gameEvent, GameState state)
        {
            switch (gameEvent)
            {
                case GameRestarted _:
                    EndTurn();
                    EndTurn();
                    for (var i = 0; i < _game.Count; i++) _game[i] = new PlayerStats();
                    break;
                case CardDrawn drawn: Add(drawn.PlayerId, StatKind.CardsDrawn, 1); break;
                case SpellCast cast:
                    Add(cast.Item.ControllerId, StatKind.SpellsCast, 1);
                    if (state.GetCard(cast.Item.SourceCardId).Face.IsCreature) Add(cast.Item.ControllerId, StatKind.CreaturesCast, 1);
                    break;
                case TokenCreated token: Add(token.PlayerId, StatKind.TokensMade, 1); break;
                case DamageDealt damage:
                    Add(damage.SourceControllerId, damage.Target.PlayerId == null ? StatKind.DamageToPermanents : StatKind.DamageToPlayers, damage.Amount);
                    if (damage.Target.PlayerId is int hurt) Add(hurt, StatKind.DamageTaken, damage.Amount);
                    break;
                case LifeChanged life when life.Change > 0: Add(life.PlayerId, StatKind.LifeGained, life.Change); break;
                case CreatureDied died: Add(died.ControllerId, StatKind.CreaturesLost, 1); break;
            }
        }

        private void Add(int playerId, StatKind kind, int amount)
        {
            _turn[playerId].Add(kind, amount);
            _game[playerId].Add(kind, amount);
        }
    }
}

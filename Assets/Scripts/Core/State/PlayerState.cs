using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Core.State
{
    public sealed class PlayerState
    {
        public const int MaximumHandSize = 7;

        private readonly Dictionary<ZoneType, List<CardInstance>> _zones = new Dictionary<ZoneType, List<CardInstance>>();
        private readonly Dictionary<int, int> _commanderTax = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _commanderDamage = new Dictionary<int, int>();

        internal PlayerState(int playerId, string name, int life)
        {
            PlayerId = playerId;
            Name = name;
            Life = life;
            foreach (ZoneType zone in Enum.GetValues(typeof(ZoneType)))
            {
                if (zone != ZoneType.Stack) _zones[zone] = new List<CardInstance>();
            }
        }

        /// <summary>The seat number, starting at 0. Turn order follows it.</summary>
        public int PlayerId { get; }
        public string Name { get; }

        public int Life { get; internal set; }
        public int PoisonCounters { get; internal set; }

        private readonly Dictionary<string, int> _counters = new Dictionary<string, int>();

        /// <summary>Energy, experience and other counters that players have, except for poison.</summary>
        public IReadOnlyDictionary<string, int> Counters => _counters;

        internal int GetCounters(string type) => _counters.TryGetValue(type, out var count) ? count : 0;

        internal void ChangeCounters(string type, int amount)
        {
            var before = GetCounters(type);
            _counters[type] = Math.Max(0, Numbers.Add(before, amount));
            if (type == CounterType.Energy && amount < 0) EnergyLostThisTurn += before - _counters[type];
        }

        /// <summary>For "if you've paid or lost four or more {E} this turn", whoever's turn it is.</summary>
        internal int EnergyLostThisTurn { get; set; }

        /// <summary>The turn in which this player last would have drawn a card, also when something else happened instead. Zero for never.</summary>
        internal int LastDrawTurn { get; set; }

        /// <summary>The same without the first card that the player draws in each of their draw steps.</summary>
        internal int LastFurtherDrawTurn { get; set; }

        /// <summary>The names of all cards that this player has cycled this game.</summary>
        internal List<string> Cycled { get; } = new List<string>();

        /// <summary>For ascend: true for the rest of the game once this player has controlled ten permanents.</summary>
        public bool HasCitysBlessing { get; internal set; }

        /// <summary>For storied: three or more artifacts, legendary permanents and Sagas at the same time, once in the game.</summary>
        public bool HasEnduringStory { get; internal set; }

        /// <summary>For "start your engines!": from 1 to 4, or 0 for none.</summary>
        public int Speed { get; internal set; }

        /// <summary>The names of the dungeons that this player has completed.</summary>
        internal List<string> CompletedDungeons { get; } = new List<string>();

        /// <summary>How often the Ring has tempted this player.</summary>
        public int TimesTempted { get; internal set; }

        internal (int CardId, int ZoneChanges)? RingBearerChoice { get; set; }

        /// <summary>The creature that carries the Ring, or null.</summary>
        public CardInstance RingBearer => RingBearerChoice is (int CardId, int ZoneChanges) choice && Game.TryGetCard(choice.CardId, out var card) &&
            card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == choice.ZoneChanges && card.ControllerId == PlayerId ? card : null;

        public int LandsPlayedThisTurn { get; internal set; }

        /// <summary>For "the first spell you've cast this game".</summary>
        internal int SpellsCastThisGame { get; set; }

        /// <summary>Counts the current one, if it is this player's.</summary>
        public int TurnsTaken { get; internal set; }

        /// <summary>The players that this one attacked during the last turn that they began, which may be the current one.</summary>
        internal HashSet<int> AttackedInLastTurn { get; } = new HashSet<int>();

        /// <summary>For "didn't attack during your last combat": the creatures that were declared as attackers of a player, with their zone changes.</summary>
        internal List<(int CardId, int ZoneChanges, int PlayerId)> AttacksInLastCombat { get; } = new List<(int, int, int)>();

        /// <summary>The same for the combat that goes on, or for the last one after it has ended.</summary>
        internal List<(int CardId, int ZoneChanges, int PlayerId)> AttacksInThisCombat { get; } = new List<(int, int, int)>();

        internal void BeginCombat()
        {
            AttacksInLastCombat.Clear();
            AttacksInLastCombat.AddRange(AttacksInThisCombat);
            AttacksInThisCombat.Clear();
        }

        /// <summary>For "skip your next turn". Extra turns count as well.</summary>
        internal int TurnsToSkip { get; set; }

        /// <summary>Who makes the decisions of this player now instead of them (724), or null.</summary>
        public int? ControlledById => TurnControls.LastOrDefault(c => c.IsRunning) is TurnControl control && control.ControllerId != PlayerId ? control.ControllerId : (int?)null;

        /// <summary>Who will decide for this player in their next turn or combat, or null.</summary>
        public TurnControl NextControl => TurnControls.LastOrDefault(c => !c.IsRunning);

        /// <summary>For "you control target player during that player's next turn", in the order in which they were made.</summary>
        internal List<TurnControl> TurnControls { get; } = new List<TurnControl>();

        /// <summary>For "skip your next untap step": one entry for each time.</summary>
        internal List<TurnStep> StepsToSkip { get; } = new List<TurnStep>();

        /// <summary>For "creatures you control don't untap during your next untap step": what stays tapped then.</summary>
        internal List<Func<CardInstance, bool>> StayTapped { get; } = new List<Func<CardInstance, bool>>();

        /// <summary>One in the player's own turn, plus what their permanents allow.</summary>
        public int LandPlaysRemaining => Game.ActivePlayerId != PlayerId ? 0
            : Math.Max(0, 1 + Game.FindStatics(this, s => s.ExtraLandPlays > 0 && !s.IsForEveryone).Concat(Game.FindStatics(s => s.ExtraLandPlays > 0 && s.IsForEveryone).Select(s => s.Ability))
                .Sum(s => s.ExtraLandPlays) - LandsPlayedThisTurn);

        /// <summary>For hexproof, shroud and protection, which a player can have as well.</summary>
        internal IEnumerable<string> Keywords => Game.FindRules(Cards.RuleType.PlayerHasKeyword, this).Select(r => r.Ability.Rule.Keyword);

        internal bool HasKeyword(string keyword) => Keywords.Any(k => Keyword.Is(k, keyword));

        internal bool IsProtectedFrom(CardInstance source) => HasQualityKeyword(Keyword.ProtectionFrom, source);

        /// <summary>For "protection from" and "hexproof from": whether one of them is about this card.</summary>
        internal bool HasQualityKeyword(string prefix, CardInstance source) => Keywords.Any(k =>
            k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Quality.Matches(k.Substring(prefix.Length), source, PlayerId));

        /// <summary>For "You have no maximum hand size."</summary>
        public bool HasNoMaximumHandSize => FindHandSizeLimit() == null;

        /// <summary>Seven, unless something changes it.</summary>
        public int HandSizeLimit => FindHandSizeLimit() ?? int.MaxValue;

        /// <summary>
        /// What changes the hand size is applied in the order in which it began. So after "your maximum hand size is five", a later "you have no
        /// maximum hand size" counts, and the other way around. Null when there is none.
        /// </summary>
        private int? FindHandSizeLimit()
        {
            int? size = MaximumHandSize;
            var since = NoMaximumHandSizeSince;
            foreach (var change in Game.FindStatics(s => s.RemovesMaximumHandSize || s.SetsHandSize != null || s.MaximumHandSize != 0).OrderBy(BeginOf))
            {
                if (BeginOf(change) > since) (size, since) = (null, null);
                var (ability, isYours) = (change.Ability, change.ControllerId == PlayerId);
                if (ability.RemovesMaximumHandSize) size = isYours || ability.IsForEveryone ? null : size;
                else if (!Cards.RuleChange.IsAbout(ability.HandSizeOf, change.ControllerId, PlayerId)) continue;
                else if (ability.SetsHandSize != null) size = ability.SetsHandSize.Evaluate(new Effects.EffectContext(Game, change.Source, change.ControllerId));
                else size += ability.MaximumHandSize;
            }
            return size == null || since != null ? null : (int?)Math.Max(0, size.Value);
        }

        private static int BeginOf(Cards.ActiveStatic change) => change.Source.Zone == ZoneType.Battlefield ? change.Source.Timestamp
            // The number of an emblem says when it was made.
            : change.Source.IsEmblem ? change.Source.InstanceId : int.MaxValue;

        /// <summary>When "you have no maximum hand size for the rest of the game" began, or null.</summary>
        internal int? NoMaximumHandSizeSince { get; set; }

        /// <summary>Paying life means losing it, so it does not work when the life total can't change.</summary>
        internal bool CanPayLife(int amount) => amount <= 0 || (Life >= amount && !Game.FindRules(Cards.RuleType.LifeCannotChange, this).Any() && !Game.FindRules(Cards.RuleType.CannotLoseLife, this).Any());
        public ManaPool ManaPool { get; } = new ManaPool();
        public bool AttemptedDrawFromEmptyLibrary { get; internal set; }
        public bool HasLost { get; internal set; }

        /// <summary>Set by effects such as "you lose the game" and "you win the game", which make players lose.</summary>
        internal string ReasonToLose { get; set; }

        /// <summary>The reason is that somebody else wins the game, which is not the same as losing it (104.2b).</summary>
        internal bool LosesToWinner { get; set; }

        /// <summary>Extra generic mana to cast each of this player's commanders from the command zone.</summary>
        public IReadOnlyDictionary<int, int> CommanderTaxByCardId => _commanderTax;

        /// <summary>Combat damage dealt to this player by each commander, never added up across commanders.</summary>
        public IReadOnlyDictionary<int, int> CommanderDamageReceivedByCardId => _commanderDamage;

        /// <summary>The first card is the top of the library.</summary>
        public IReadOnlyList<CardInstance> Library => _zones[ZoneType.Library];
        public IReadOnlyList<CardInstance> Hand => _zones[ZoneType.Hand];

        /// <summary>The permanents this player controls, whoever owns them.</summary>
        public IReadOnlyList<CardInstance> Battlefield => _zones[ZoneType.Battlefield];
        public IReadOnlyList<CardInstance> Graveyard => _zones[ZoneType.Graveyard];
        public IReadOnlyList<CardInstance> Exile => _zones[ZoneType.Exile];
        public IReadOnlyList<CardInstance> CommandZone => _zones[ZoneType.Command];

        public int MulligansTaken { get; internal set; }
        public bool HasKeptHand { get; internal set; }

        /// <summary>Colors in the combined color identity of this player's commanders.</summary>
        public IReadOnlyCollection<string> CommanderColorIdentity { get; internal set; } = Array.Empty<string>();

        internal GameState Game { get; set; }
        internal bool HasDecidedMulligan { get; set; }
        internal int CardsToPutOnBottom { get; set; }
        internal bool HasPassedPriority { get; set; }

        /// <summary>Forgets the game so far, because it begins anew. Whoever has lost it does not come back.</summary>
        internal void Restart(int life)
        {
            (Life, PoisonCounters, EnergyLostThisTurn, LastDrawTurn, LastFurtherDrawTurn, Speed, TimesTempted, LandsPlayedThisTurn, SpellsCastThisGame, TurnsTaken, TurnsToSkip, MulligansTaken, CardsToPutOnBottom) = (life, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            (HasCitysBlessing, HasEnduringStory, AttemptedDrawFromEmptyLibrary, HasKeptHand, HasDecidedMulligan, HasPassedPriority, LosesToWinner) = (false, false, false, false, false, false, false);
            (RingBearerChoice, ReasonToLose, NoMaximumHandSizeSince) = (null, null, null);
            foreach (var zone in _zones.Values) zone.Clear();
            _commanderTax.Clear();
            _commanderDamage.Clear();
            _counters.Clear();
            Cycled.Clear();
            CompletedDungeons.Clear();
            AttackedInLastTurn.Clear();
            AttacksInLastCombat.Clear();
            AttacksInThisCombat.Clear();
            TurnControls.Clear();
            StepsToSkip.Clear();
            StayTapped.Clear();
            ManaPool.Clear();
        }

        /// <summary>The stack is shared by all players, so it is not available here.</summary>
        public IReadOnlyList<CardInstance> GetZone(ZoneType zone) => _zones[zone];

        internal List<CardInstance> MutableZone(ZoneType zone) => _zones[zone];

        /// <summary>Puts another list in the place of a zone, and returns the one that was there. Whoever is going through that one is not disturbed.</summary>
        internal List<CardInstance> ExchangeZone(ZoneType zone, List<CardInstance> cards)
        {
            var before = _zones[zone];
            _zones[zone] = cards;
            return before;
        }

        internal void AddCommanderTax(int cardId, int amount) =>
            _commanderTax[cardId] = (_commanderTax.TryGetValue(cardId, out var tax) ? tax : 0) + amount;

        internal void AddCommanderDamage(int cardId, int amount) =>
            _commanderDamage[cardId] = Numbers.Add(_commanderDamage.TryGetValue(cardId, out var damage) ? damage : 0, amount);

        public override string ToString() => Name;
    }
}

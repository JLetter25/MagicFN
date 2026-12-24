using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// A simple opponent. It plays lands, casts what it can afford in its main phases, attacks when that looks good and
    /// blocks when it has to. It does not use activated abilities and never responds to anything.
    /// </summary>
    /// <remarks>
    /// It looks only at what its player may see, and plays the same way every time. It tries each card once per turn,
    /// so it cannot go round in circles.
    /// </remarks>
    public sealed class BasicBot
    {
        private const int LowLife = 10;
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        private static readonly Regex Harm = new Regex(
            @"\bdestroy|\bexile|\bdeals? .*damage|\breturn .* to (its|their) owner|\bgets? [+-]\d+/-\d|\btap (up to )?(one |two )?target|\bgain control|" +
            @"\bcan't (attack|block)|\bdoesn't untap|\bloses?\b|\bdiscards?\b|\bsacrifices?\b|\bcounter target|-1/-1 counter|\bfights?\b|\bmills?\b", Options);
        private static readonly Regex Damage = new Regex(@"\bdeals (\d+) damage", Options);
        private static readonly Regex SweepsCreatures = new Regex(@"\b(destroy|exile) all (other )?creatures|\bdamage to each (other )?creature|\ball creatures get -", Options);

        private readonly int _playerId;
        private readonly HashSet<(int CardId, int ZoneChanges)> _tried = new HashSet<(int, int)>();
        private int _turn;

        public BasicBot(int playerId)
        {
            _playerId = playerId;
        }

        /// <summary>What to do now. Only for a moment when the game waits for this player.</summary>
        public GameAction Choose(GameState state)
        {
            if (_turn != state.TurnNumber)
            {
                _turn = state.TurnNumber;
                _tried.Clear();
            }
            switch (state.Decision)
            {
                case DecisionType.Choice: return Answer(state);
                case DecisionType.DeclareAttackers: return Attack(state);
                case DecisionType.DeclareBlockers: return Block(state);
                case DecisionType.AssignDamage:
                    var attack = state.Combat.Attackers.First(a => a.CardId == state.AssigningCardId);
                    return new AssignDamage(_playerId, attack.CardId, LegalActionGenerator.GetDefaultAssignment(state, attack).ToArray());
                default: return Play(state) ?? new PassPriority(_playerId);
            }
        }

        // ---------------------------------------------------------------- Playing cards

        private GameAction Play(GameState state)
        {
            var player = state.GetPlayer(_playerId);
            if (!ActionRules.IsSorceryTime(state, player)) return null;

            var plays = LegalActionGenerator.GetPlays(state, _playerId);
            var land = plays.OfType<PlayLand>().OrderByDescending(p => GetLandValue(player, state.GetCard(p.CardId).GetFace(p.FaceIndex))).FirstOrDefault();
            if (land != null && _tried.Add(KeyOf(state.GetCard(land.CardId)))) return land;

            var spells = plays.OfType<CastSpell>().Where(s => !_tried.Contains(KeyOf(state.GetCard(s.CardId))))
                .OrderByDescending(s => state.GetCard(s.CardId).GetFace(s.FaceIndex).ManaCost?.ManaValue ?? 0);
            foreach (var spell in spells)
            {
                var action = Prepare(state, player, spell);
                if (action == null) continue;
                _tried.Add(KeyOf(state.GetCard(spell.CardId)));
                return action;
            }
            return null;
        }

        private static (int, int) KeyOf(CardInstance card) => (card.InstanceId, card.ZoneChangeCount);

        /// <summary>Untapped lands that make something the hand needs come first.</summary>
        private static int GetLandValue(PlayerState player, CardCharacteristics land)
        {
            var owned = player.Battlefield.SelectMany(c => c.Effective.ManaOptions).SelectMany(o => o.Produces).ToList();
            return land.ManaOptions.SelectMany(o => o.Produces).Distinct().Count(type => !owned.Contains(type)) * 2 +
                   (land.OracleText.Contains("enters tapped") ? 0 : 1);
        }

        /// <summary>Picks modes and targets before casting.</summary>
        /// <returns>Null when casting the spell now would be a waste.</returns>
        private CastSpell Prepare(GameState state, PlayerState player, CastSpell spell)
        {
            var card = state.GetCard(spell.CardId);
            var face = card.GetFace(spell.FaceIndex);
            if (face.ManaCost?.XCount > 0 && ManaPlanner.CountAvailable(state, player) < face.ManaCost.ManaValue + 2 * face.ManaCost.XCount) return null;
            if (SweepsCreatures.IsMatch(face.OracleText) && GetCreatureValue(player) * 1.5 >= state.LivingPlayers.Where(p => p != player).Sum(GetCreatureValue)) return null;

            var context = new EffectContext(state, card, _playerId);
            // A permanent that has to hurt something as it enters would otherwise hurt its own side.
            var entering = face.Behavior.Triggers.Where(t => t.When.Type == TriggerType.EntersBattlefield && t.When.Subject == TriggerSubject.Source);
            if (face.IsPermanent && entering.Any(t => t.Modes.All(m => ChooseTargets(m.Targets, t.Text, context) == null))) return null;

            var modes = new List<int>();
            IReadOnlyList<GameTarget> targets = Array.Empty<GameTarget>();
            if (face.Behavior.Spell is SpellAbility ability)
            {
                var needed = Math.Max(1, ability.MinimumModes);
                var sensible = Enumerable.Range(0, ability.Modes.Count).Select(i => (Index: i, Targets:
                    ChooseTargets(ability.Modes[i].Targets, ability.IsModal ? ability.Modes[i].Text : face.OracleText, context))).Where(m => m.Targets != null).Take(needed).ToList();
                if (sensible.Count < needed) return null;
                if (ability.IsModal) modes = sensible.Select(m => m.Index).ToList();
                targets = sensible.SelectMany(m => m.Targets).ToList();
            }
            else if (face.Behavior.Enchant != null)
            {
                targets = ChooseTargets(new[] { face.Behavior.Enchant }, face.OracleText, context);
                if (targets == null) return null;
            }

            var action = new CastSpell(_playerId, spell.CardId, spell.FaceIndex, targets, modes, spell.Option) { TapsForMana = true };
            return ActionRules.GetError(state, action) == null ? action : null;
        }

        /// <returns>One target per specification, or null when one of them has no sensible target.</returns>
        private List<GameTarget> ChooseTargets(IEnumerable<TargetSpec> specs, string text, EffectContext context)
        {
            var chosen = new List<GameTarget>();
            foreach (var spec in specs)
            {
                var target = ChooseTarget(context.State, Targeting.GetLegalTargets(spec, context, chosen).ToList(), GetTextAbout(text, spec.Text));
                if (target == null && !spec.IsOptional) return null;
                chosen.Add(target ?? GameTarget.None);
            }
            return chosen;
        }

        /// <summary>The sentences that mention a target, because the others may do something quite different.</summary>
        private static string GetTextAbout(string text, string target)
        {
            var sentences = text.Split('.', '\n').Where(s => s.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return sentences.Count == 0 ? text : string.Join(". ", sentences);
        }

        /// <summary>Something good goes to its own side, and something bad to an opponent.</summary>
        private GameTarget? ChooseTarget(GameState state, IReadOnlyList<GameTarget> targets, string text)
        {
            // Losing life to draw cards is usually a good deal.
            var isHarmful = Harm.IsMatch(text) && text.IndexOf("draws", StringComparison.OrdinalIgnoreCase) < 0;
            var damage = Damage.Match(text) is Match match && match.Success ? int.Parse(match.Groups[1].Value) : (int?)null;
            var cards = targets.Where(t => t.CardId != null).Select(t => state.GetCard(t.CardId.Value)).ToList();
            var players = targets.Where(t => t.PlayerId != null).Select(t => state.GetPlayer(t.PlayerId.Value)).ToList();

            if (!isHarmful || (cards.Count + players.Count > 0 && cards.All(IsMine) && players.All(IsMine)))
            {
                var best = cards.Where(c => IsMine(c) || c.Zone == ZoneType.Graveyard).OrderByDescending(GetValue).FirstOrDefault();
                if (best != null) return GameTarget.Card(best.InstanceId);
                return players.Count == 0 ? (GameTarget?)null : GameTarget.Player((players.FirstOrDefault(IsMine) ?? players[0]).PlayerId);
            }

            var victims = cards.Where(c => !IsMine(c) && !(damage != null && c.IsCreature && c.Toughness - c.DamageMarked > damage) &&
                                           !(c.HasKeyword(Keyword.Indestructible) && Regex.IsMatch(text, "destroy|damage", Options)));
            var victim = victims.OrderByDescending(GetValue).FirstOrDefault();
            var opponent = players.Where(p => !IsMine(p)).OrderBy(p => p.Life).FirstOrDefault();
            // Damage goes to a player when that wins, or when there is nothing worth killing.
            if (opponent != null && (victim == null || opponent.Life <= damage)) return GameTarget.Player(opponent.PlayerId);
            return victim == null ? (GameTarget?)null : GameTarget.Card(victim.InstanceId);
        }

        private bool IsMine(PlayerState player) => player.PlayerId == _playerId;

        private bool IsMine(CardInstance card) =>
            (card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.Stack ? card.ControllerId : card.OwnerId) == _playerId;

        // ---------------------------------------------------------------- What things are worth

        /// <summary>A rough number for comparing cards with each other.</summary>
        private static double GetValue(CardInstance card)
        {
            var value = (card.IsToken ? 0 : 1) + card.ManaValue + (card.IsCommander ? 3 : 0) + (card.IsPlaneswalker ? 3 : 0);
            if (!card.IsCreature) return value + (card.Effective.HasType("Land") ? 1 : 0);
            return value + Math.Max(0, card.Power) + Math.Max(0, card.Toughness) * 0.5 + (card.HasKeyword(Keyword.Flying) ? 1 : 0);
        }

        private static double GetCreatureValue(PlayerState player) => player.Battlefield.Where(c => c.IsCreature).Sum(GetValue);

        /// <summary>What a card is worth in the hand: the first lands matter most, and later ones hardly at all.</summary>
        private static double GetHandValue(CardInstance card, PlayerState player)
        {
            if (!card.Effective.HasType("Land")) return 5 - Math.Abs(card.ManaValue - 3) * 0.5;
            var lands = player.Battlefield.Concat(player.Hand).Count(c => c.Effective.HasType("Land"));
            return lands <= 4 ? 10 : lands <= 6 ? 3 : 0;
        }

        // ---------------------------------------------------------------- Combat

        private GameAction Attack(GameState state)
        {
            var player = state.GetPlayer(_playerId);
            var possible = LegalActionGenerator.GetPossibleAttacks(state, _playerId).Where(a => a.Target.PlayerId != null).ToList();
            if (possible.Count == 0) return LegalActionGenerator.GetLegalActions(state, _playerId).First();
            var attackers = possible.Select(a => a.AttackerId).Distinct().Select(state.GetCard).ToList();
            var opponents = possible.Select(a => a.Target.PlayerId.Value).Distinct().Select(state.GetPlayer).ToList();

            // Everything goes in when the opponent cannot block enough of it.
            var doomed = opponents.FirstOrDefault(o => attackers.Select(a => a.Power).OrderByDescending(p => p)
                .Skip(o.Battlefield.Count(CanBlockNow)).Sum() >= o.Life);
            if (doomed != null) return Declare(attackers.Select(a => (a, doomed)));

            var good = attackers.ToDictionary(a => a, a => opponents.Where(o => IsGoodAttack(state, a, o)).ToList());
            // With enough power on one other side to lose to, creatures that tap to attack stay home.
            var isInDanger = opponents.Any(o => o.Battlefield.Where(c => c.IsCreature).Sum(c => Math.Max(0, c.Power)) >= player.Life);
            if (isInDanger) foreach (var attacker in attackers.Where(a => !a.HasKeyword(Keyword.Vigilance))) good[attacker].Clear();

            // One opponent gets most of it: the one that can be hurt most, or else the one with the least life.
            var main = opponents.OrderByDescending(o => good.Where(g => g.Value.Contains(o)).Sum(g => g.Key.Power)).ThenBy(o => o.Life).First();
            var forced = ActionRules.GetForcedAttackers(state, _playerId).ToList();
            return Declare(attackers.Where(a => good[a].Count > 0 || forced.Contains(a))
                .Select(a => (a, good[a].Count == 0 || good[a].Contains(main) ? main : good[a][0])));

            GameAction Declare(IEnumerable<(CardInstance Attacker, PlayerState Defender)> attacks)
            {
                var action = new DeclareAttackers(_playerId, attacks.Select(a =>
                    new AttackDeclaration(a.Attacker.InstanceId, GameTarget.Player(a.Defender.PlayerId))).ToArray());
                return ActionRules.GetError(state, action) == null ? action : LegalActionGenerator.GetLegalActions(state, _playerId).First();
            }
        }

        private static bool CanBlockNow(CardInstance card) => card.IsCreature && !card.IsTapped && !card.HasKeyword(Keyword.CannotBlock);

        /// <summary>Nobody can block it, or a block costs the opponent at least as much.</summary>
        private static bool IsGoodAttack(GameState state, CardInstance attacker, PlayerState opponent) => attacker.Power > 0 &&
            opponent.Battlefield.Where(b => CanBlockNow(b) && ActionRules.GetEvasionError(state, attacker, b) == null).All(blocker =>
                !Kills(blocker, attacker) || (Kills(attacker, blocker) && GetValue(blocker) >= GetValue(attacker)));

        /// <summary>True when the first creature destroys the second in a fight between the two.</summary>
        private static bool Kills(CardInstance source, CardInstance creature)
        {
            if (creature.HasKeyword(Keyword.Indestructible) || source.Power <= 0 || creature.IsProtectedFrom(source)) return false;
            if (HasFirstStrike(creature) && !HasFirstStrike(source) && creature.Power >= ActionRules.GetLethalDamage(creature, source) &&
                !source.HasKeyword(Keyword.Indestructible)) return false;
            var power = source.HasKeyword(Keyword.DoubleStrike) ? source.Power * 2 : source.Power;
            return power >= ActionRules.GetLethalDamage(source, creature);
        }

        private static bool HasFirstStrike(CardInstance card) => card.HasKeyword(Keyword.FirstStrike) || card.HasKeyword(Keyword.DoubleStrike);

        private GameAction Block(GameState state)
        {
            var player = state.GetPlayer(_playerId);
            var possible = LegalActionGenerator.GetPossibleBlocks(state, _playerId).ToList();
            var attackers = state.Combat.Attackers.Where(a => a.DefendingPlayerId == _playerId).Select(a => state.GetCard(a.CardId))
                .OrderByDescending(a => a.Power).ToList();
            var blocks = new List<BlockDeclaration>();
            IEnumerable<CardInstance> FreeBlockers(CardInstance attacker) => possible
                .Where(b => b.AttackerId == attacker.InstanceId && blocks.All(taken => taken.BlockerId != b.BlockerId)).Select(b => state.GetCard(b.BlockerId)).OrderBy(GetValue);

            bool IsUnblocked(CardInstance attacker) => blocks.All(b => b.AttackerId != attacker.InstanceId);
            bool IsDeadly() => attackers.Where(IsUnblocked).Sum(a => a.Power) >= player.Life || attackers.Where(IsUnblocked).Any(a => a.IsCommander && a.Power +
                (player.CommanderDamageReceivedByCardId.TryGetValue(a.InstanceId, out var taken) ? taken : 0) >= GameEngine.LethalCommanderDamage);

            void AddGoodBlocks()
            {
                foreach (var attacker in attackers.Where(a => IsUnblocked(a) && !a.HasKeyword(Keyword.Menace)))
                {
                    var blocker = FindGoodBlocker(attacker, FreeBlockers(attacker).ToList());
                    if (blocker != null) blocks.Add(new BlockDeclaration(blocker.InstanceId, attacker.InstanceId));
                }
            }

            AddGoodBlocks();
            if (IsDeadly())
            {
                // Staying alive comes first: anything that can stands in the way of the strongest attackers.
                blocks.Clear();
                foreach (var attacker in attackers)
                {
                    if (!IsDeadly()) break;
                    var free = FreeBlockers(attacker).ToList();
                    if (attacker.HasKeyword(Keyword.Menace))
                    {
                        if (free.Count > 1) blocks.AddRange(free.Take(2).Select(b => new BlockDeclaration(b.InstanceId, attacker.InstanceId)));
                    }
                    else if ((FindGoodBlocker(attacker, free) ?? free.FirstOrDefault()) is CardInstance blocker)
                    {
                        blocks.Add(new BlockDeclaration(blocker.InstanceId, attacker.InstanceId));
                    }
                }
                AddGoodBlocks();
            }
            var action = new DeclareBlockers(_playerId, blocks.ToArray());
            return ActionRules.GetError(state, action) == null ? action : new DeclareBlockers(_playerId);
        }

        /// <summary>One that wins the fight, or else survives it, or else is worth trading.</summary>
        private static CardInstance FindGoodBlocker(CardInstance attacker, IReadOnlyCollection<CardInstance> free) =>
            free.FirstOrDefault(b => Kills(b, attacker) && !Kills(attacker, b)) ?? free.FirstOrDefault(b => !Kills(attacker, b)) ??
            free.FirstOrDefault(b => Kills(b, attacker) && GetValue(b) <= GetValue(attacker));

        // ---------------------------------------------------------------- Questions

        private GameAction Answer(GameState state)
        {
            var choice = state.PendingChoice;
            var player = state.GetPlayer(_playerId);
            var options = choice.Options.Where(o => !o.IsCancel).ToList();
            var answer = options.Count == 0 ? choice.Options[0] : ChooseOption(state, player, choice, options) ?? options[0];
            return new ResolveChoice(_playerId, choice.Id, choice.Options.ToList().IndexOf(answer));
        }

        /// <returns>Null for the first option.</returns>
        private ChoiceOption ChooseOption(GameState state, PlayerState player, PendingChoice choice, List<ChoiceOption> options)
        {
            switch (choice.Type)
            {
                case ChoiceType.Mulligan:
                    var lands = player.Hand.Count(c => c.Effective.HasType("Land"));
                    return (lands >= 2 && lands <= 5) || player.MulligansTaken >= 2 ? options[0] : options.Last();

                case ChoiceType.PutCardOnBottom:
                case ChoiceType.DiscardToHandSize:
                    return options.OrderBy(o => GetHandValue(state.GetCard(o.CardId.Value), player)).First();

                case ChoiceType.X:
                    return options.OrderByDescending(o => o.Value).First();

                case ChoiceType.Target:
                    var source = choice.CardId is int id && state.TryGetCard(id, out var found) ? found : null;
                    var spec = choice.Prompt.Substring(choice.Prompt.IndexOf("choose ", StringComparison.Ordinal) + "choose ".Length).TrimEnd('.');
                    var target = ChooseTarget(state, options.Select(o => o.Target).Where(t => !t.IsNone).ToList(), GetTextAbout(source?.Face.OracleText ?? "", spec));
                    return target == null ? options.FirstOrDefault(o => o.Target.IsNone) : options.First(o => o.Target == target);

                case ChoiceType.Card:
                    return ChooseCard(state, player, options);

                case ChoiceType.YesOrNo:
                    // Scry and surveil, and lands that cost life to enter untapped.
                    var leavesOnTop = options.FirstOrDefault(o => o.Label == "Leave it on top");
                    if (leavesOnTop != null && options.Any(o => o.Label.StartsWith("Put it", StringComparison.Ordinal))) return leavesOnTop;
                    return choice.Prompt.StartsWith("Pay ", StringComparison.Ordinal) && player.Life <= LowLife ? options.Last() : options[0];

                case ChoiceType.Payment:
                    return options.FirstOrDefault(o => o.Value < 0) ?? options.Last();

                case ChoiceType.Color:
                    return options.FirstOrDefault(o => player.CommanderColorIdentity.Any(color => o.Label.Contains("{" + color + "}")));

                case ChoiceType.CreatureType:
                    // Its own deck is no secret to the player.
                    var cards = state.Cards.Where(c => c.OwnerId == _playerId && !c.IsToken && c.Face.IsCreature).ToList();
                    return options.OrderByDescending(o => cards.Count(c => c.Face.HasType(o.Label))).First();

                default:
                    return options[0];
            }
        }

        private ChoiceOption ChooseCard(GameState state, PlayerState player, List<ChoiceOption> options)
        {
            var cards = options.Where(o => o.CardId != null).ToList();
            var none = options.FirstOrDefault(o => o.CardId == null);
            if (cards.Count == 0) return none;
            bool IsAbout(string verb) => cards[0].Label.StartsWith(verb, StringComparison.Ordinal);
            CardInstance CardOf(ChoiceOption option) => state.GetCard(option.CardId.Value);

            if (IsAbout("Discard") || IsAbout("Exile")) return cards.OrderBy(o => GetHandValue(CardOf(o), player)).First();
            if (IsAbout("Sacrifice")) return cards.OrderBy(o => GetValue(CardOf(o))).First();
            if (IsAbout("Copy")) return cards.OrderByDescending(o => GetValue(CardOf(o))).First();
            // Everything else that asks for permanents is better given to its own.
            var mine = cards.Where(o => IsMine(CardOf(o))).ToList();
            if (mine.Count > 0) return mine.OrderByDescending(o => GetValue(CardOf(o))).First();
            return none ?? cards.OrderByDescending(o => GetValue(CardOf(o))).First();
        }
    }
}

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
    /// A simple opponent for trying out the game. It plays lands, casts what it can afford, attacks when that looks good and
    /// blocks when it has to. It keeps instants for the other players' turns, and uses the abilities of its cards.
    /// </summary>
    /// <remarks>
    /// It looks only at what its player may see, and plays the same way every time. It tries each card once per turn,
    /// so it cannot go round in circles. The longer a game lasts, the more it risks, so that every game ends.
    /// </remarks>
    public sealed partial class BasicBot
    {
        private const int LowLife = 10;

        private const int LandsForReserve = 4;

        /// <summary>From this round on, an even trade is good enough for an attack.</summary>
        private const int BoldRound = 12;

        /// <summary>From this round on, whatever is not needed at home attacks, even into a full board.</summary>
        private const int RecklessRound = 18;

        /// <summary>From this round on, everything attacks.</summary>
        private const int LastRound = 25;
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        private static readonly Regex Harm = new Regex(
            @"\bdestroy|\bexile|\bdeals? .*damage|\breturn .* to (its|their) owner|\bgets? [+-]\d+/-\d|\btap (up to )?(one |two )?target|\bgain control|" +
            @"\bcan't (attack|block)|\bdoesn't untap|\bloses?\b|\bdiscards?\b|\bsacrifices?\b|\bcounter target|-1/-1 counter|\bfights?\b|\bmills?\b", Options);
        private static readonly Regex Condition = new Regex(@"\bwhen(ever)? [^,.]*,", Options);
        private static readonly Regex Damage = new Regex(@"\bdeals (\d+) damage", Options);
        private static readonly Regex OwnSide = new Regex(@"\byou (control|own)\b|\byours?\b", Options);
        private static readonly Regex SweepsCreatures = new Regex(@"\b(destroy|exile) all (other )?creatures|\bdamage to each (other )?creature|\ball creatures get -", Options);

        private static readonly Regex PutsAway = new Regex(@"^Put (?:it|that card) (?:into your graveyard|on the bottom)", Options);
        private static readonly Regex BetterWay = new Regex(@"\b(without paying|kicker|offspring|overload)\b", Options);

        private readonly int _playerId;
        private readonly HashSet<(int CardId, int ZoneChanges)> _tried = new HashSet<(int, int)>();
        private (int Game, int Number) _turn;

        public BasicBot(int playerId)
        {
            _playerId = playerId;
        }

        /// <summary>What to do now. Only for a moment when the game waits for this player.</summary>
        public GameAction Choose(GameState state)
        {
            if (state.DecisionPlayerId != _playerId) return Idle(state);
            if (_turn != (state.Restarts, state.TurnNumber))
            {
                _turn = (state.Restarts, state.TurnNumber);
                _tried.Clear();
                _uses.Clear();
            }
            switch (state.Decision)
            {
                case DecisionType.Choice: return Answer(state);
                case DecisionType.DeclareAttackers: return Attack(state);
                case DecisionType.DeclareBlockers: return Block(state);
                case DecisionType.AssignDamage:
                    var creature = state.AssigningCardId.Value;
                    if (state.Combat.Attackers.FirstOrDefault(a => a.CardId == creature) is AttackingCreature attack && attack.DefendingPlayerId != _playerId && ActionRules.DamagesAsUnblocked(state, attack))
                    {
                        var goesOn = new AssignDamage(_playerId, creature, new DamageAssignment(attack.Target, ActionRules.GetCombatDamage(state, state.GetCard(creature))));
                        if (ActionRules.GetError(state, goesOn) == null) return goesOn;
                    }
                    return new AssignDamage(_playerId, creature, LegalActionGenerator.GetDefaultAssignment(state, creature).ToArray());
                default: return Play(state) ?? Respond(state) ?? new PassPriority(_playerId);
            }
        }

        /// <summary>For a player that the bot controls (724). It lets them do as little as possible.</summary>
        private static GameAction Idle(GameState state)
        {
            var player = state.DecisionPlayerId;
            switch (state.Decision)
            {
                case DecisionType.Priority: return new PassPriority(player);
                case DecisionType.DeclareAttackers: return LegalActionGenerator.GetSmallestAttack(state, player);
                case DecisionType.DeclareBlockers: return LegalActionGenerator.GetSmallestBlock(state, player);
                // Options for doing nothing always come last.
                case DecisionType.Choice: return new ResolveChoice(player, state.PendingChoice.Id, state.PendingChoice.Options.Count - 1);
                default: return new BasicBot(player).Choose(state);
            }
        }

        // ---------------------------------------------------------------- Playing cards

        private GameAction Play(GameState state)
        {
            var player = state.GetPlayer(_playerId);
            if (!ActionRules.IsSorceryTime(state, player)) return null;

            var plays = LegalActionGenerator.GetPlays(state, _playerId);
            var land = plays.OfType<PlayLand>().Where(p => !WouldReturnItself(player, state.GetCard(p.CardId).GetFace(p.FaceIndex))).OrderByDescending(p => GetLandValue(player, state.GetCard(p.CardId).GetFace(p.FaceIndex))).FirstOrDefault();
            if (land != null && _tried.Add(KeyOf(state.GetCard(land.CardId)))) return land;

            // Instants wait for somebody else's turn, where they can do more. What is left of the mana is still there then.
            var spare = ManaPlanner.CountAvailable(state, player) - GetReserve(player);
            return CastBest(state, player, plays.OfType<CastSpell>().Where(s => !IsFast(state, s) && (state.GetCard(s.CardId).IsCommander || (state.GetCard(s.CardId).GetFace(s.FaceIndex).ManaCost?.ManaValue ?? 0) <= spare)))
                ?? UseAbility(state, player, plays, Moment.MainPhase);
        }

        /// <summary>"When this land enters, return a land you control to its owner's hand" needs another land.</summary>
        private static bool WouldReturnItself(PlayerState player, CardCharacteristics land) =>
            land.OracleText.Contains("return a land you control") && !player.Battlefield.Any(c => c.Effective.HasType("Land"));

        /// <summary>With enough lands, it leaves the mana for one instant untapped. Otherwise it would hardly ever cast any.</summary>
        private static int GetReserve(PlayerState player)
        {
            if (player.Battlefield.Count(c => c.Effective.HasType("Land")) < LandsForReserve) return 0;
            return player.Hand.Where(c => (c.Face.HasType("Instant") && !IsTrick(c.Face.OracleText)) || c.Face.HasKeyword(Keyword.Flash)).Select(c => c.ManaValue).DefaultIfEmpty(0).Min();
        }

        /// <summary>The most expensive spell that is of any use now, or null.</summary>
        private CastSpell CastBest(GameState state, PlayerState player, IEnumerable<CastSpell> spells)
        {
            var untried = spells.Where(s => !_tried.Contains(KeyOf(state.GetCard(s.CardId))))
                .OrderByDescending(s => state.GetCard(s.CardId).GetFace(s.FaceIndex).ManaCost?.ManaValue ?? 0);
            foreach (var spell in untried)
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
                // How many modes there are depends on X, so the game asks for them.
                if (ability.IsModal && !ability.ChoosesXModes) modes = sensible.Select(m => m.Index).ToList();
                if (!ability.ChoosesXModes) targets = sensible.SelectMany(m => m.Targets).ToList();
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
                var target = ChooseTarget(context.State, Targeting.GetLegalTargets(spec, context, chosen).ToList(), text, spec.Text);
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
        /// <param name="text">What the whole card or ability says.</param>
        /// <param name="wanted">What the target has to be, such as "target creature you control".</param>
        /// <returns>Null when nothing is a sensible target.</returns>
        private GameTarget? ChooseTarget(GameState state, IReadOnlyList<GameTarget> targets, string text, string wanted)
        {
            // "Whenever enchanted creature deals damage" does no harm to that creature.
            text = Condition.Replace(GetTextAbout(text, wanted), "");
            // Losing life to draw cards is usually a good deal.
            var isHarmful = Harm.IsMatch(text) && text.IndexOf("draws", StringComparison.OrdinalIgnoreCase) < 0;
            var damage = Damage.Match(text) is Match match && match.Success ? int.Parse(match.Groups[1].Value) : (int?)null;
            var cards = targets.Where(t => t.CardId != null).Select(t => state.GetCard(t.CardId.Value)).ToList();
            var players = targets.Where(t => t.PlayerId != null).Select(t => state.GetPlayer(t.PlayerId.Value)).ToList();

            var isAllMine = cards.Count + players.Count > 0 && cards.All(IsMine) && players.All(IsMine);
            // "Target creature you control fights ..." is meant for its own side. Anything else that is harmful only gets there when nobody else is left.
            if (isHarmful && isAllMine && !OwnSide.IsMatch(wanted) && cards.All(c => c.Zone == ZoneType.Battlefield)) return null;
            if (!isHarmful || isAllMine)
            {
                var best = cards.Where(c => IsMine(c) || c.Zone == ZoneType.Graveyard).OrderByDescending(GetValue).FirstOrDefault();
                if (best != null) return GameTarget.Card(best.InstanceId);
                return players.Count == 0 ? (GameTarget?)null : GameTarget.Player((players.FirstOrDefault(IsMine) ?? players[0]).PlayerId);
            }

            var victims = cards.Where(c => !IsMine(c) && _isWanted?.Invoke(c) != false && !(damage != null && c.IsCreature && c.Toughness - c.DamageMarked > damage) &&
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
        internal static double GetValue(CardInstance card)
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
            if (possible.Count == 0) return LegalActionGenerator.GetSmallestAttack(state, _playerId);
            var attackers = possible.Select(a => a.AttackerId).Distinct().Select(state.GetCard).ToList();
            // Whoever has the most life comes first, and then the next in turn order, so that the bots do not gang up on one player.
            // An attack that costs mana or life comes last.
            int GetTax(PlayerState p) => ActionRules.GetAttackTax(state, new[] { new AttackDeclaration(attackers[0].InstanceId, GameTarget.Player(p.PlayerId)) }) is Cost tax ? (tax.Mana?.ManaValue ?? 0) + tax.Life : 0;
            var opponents = state.TurnOrderFrom(_playerId).Where(p => possible.Any(a => a.Target.PlayerId == p.PlayerId))
                .OrderBy(GetTax).ThenByDescending(p => p.Life).ToList();
            bool CanAttack(CardInstance attacker, PlayerState opponent) => possible.Any(a => a.AttackerId == attacker.InstanceId && a.Target.PlayerId == opponent.PlayerId);
            var forced = ActionRules.GetForcedAttackers(state, _playerId, isAttacking: true).ToList();

            // Everything goes in when the opponent cannot block enough of it.
            var doomed = opponents.FirstOrDefault(o => attackers.Where(a => CanAttack(a, o)).Select(a => a.Power).OrderByDescending(p => p)
                .Skip(o.Battlefield.Count(CanBlockNow)).Sum() >= o.Life);
            if (doomed != null) return Declare(attackers.Where(a => CanAttack(a, doomed) || forced.Contains(a)).Select(a => (a, CanAttack(a, doomed) ? doomed : FindAny(a))), isFinal: true);

            // Players who only defend would never finish a game, so everybody risks more as it goes on.
            var round = GetRound(state);
            var attacks = new List<(CardInstance Attacker, PlayerState Defender)>();
            foreach (var attacker in attackers)
            {
                var defender = opponents.FirstOrDefault(o => CanAttack(attacker, o) && IsGoodAttack(state, attacker, o, round));
                if (defender == null && forced.Contains(attacker)) defender = FindAny(attacker);
                if (defender != null) attacks.Add((attacker, defender));
            }
            while (round < LastRound && IsInDanger(attacks))
            {
                // Creatures that tap to attack stay home, beginning with the weakest, until there are enough blockers.
                var weakest = attacks.Where(a => ActionRules.TapsToAttack(state, a.Attacker) && !forced.Contains(a.Attacker)).OrderBy(a => a.Attacker.Power).FirstOrDefault();
                if (weakest.Attacker == null) break;
                attacks.Remove(weakest);
            }
            return Declare(attacks);

            PlayerState FindAny(CardInstance attacker) => opponents.First(o => CanAttack(attacker, o));

            bool IsInDanger(List<(CardInstance Attacker, PlayerState Defender)> leaving)
            {
                var blockers = player.Battlefield.Count(c => CanBlockNow(c) && !(leaving.Any(a => a.Attacker == c) && ActionRules.TapsToAttack(state, c)));
                return opponents.Any(o => o.Battlefield.Where(c => c.IsCreature).Select(c => Math.Max(0, c.Power)).OrderByDescending(p => p).Skip(blockers).Sum() >= player.Life);
            }

            GameAction Declare(IEnumerable<(CardInstance Attacker, PlayerState Defender)> chosen, bool isFinal = false)
            {
                var list = chosen.OrderByDescending(a => forced.Contains(a.Attacker)).ThenByDescending(a => a.Attacker.Power)
                    .Select(a => new AttackDeclaration(a.Attacker.InstanceId, GameTarget.Player(a.Defender.PlayerId))).ToList();
                if (!isFinal) AttackPlaneswalkers(state, list);
                for (; list.Count > 0; list.RemoveAt(list.Count - 1))
                {
                    // Too many of them may cost more than there is mana. What has to attack but can attack no player goes at a planeswalker or a battle.
                    var action = new DeclareAttackers(_playerId, ActionRules.CompleteAttacks(state, _playerId, list));
                    if (ActionRules.GetError(state, action) == null) return action;
                }
                return LegalActionGenerator.GetSmallestAttack(state, _playerId);
            }
        }

        /// <summary>Everybody's turns so far, divided by the number of players.</summary>
        private static int GetRound(GameState state) => (state.TurnNumber - 1) / state.Players.Count + 1;

        /// <summary>Sends as many attackers as it takes at the planeswalkers of a player who is attacked anyway.</summary>
        private static void AttackPlaneswalkers(GameState state, List<AttackDeclaration> attacks)
        {
            foreach (var walker in state.Battlefield.Where(c => c.IsPlaneswalker).OrderByDescending(c => c.Loyalty).ToList())
            {
                var left = walker.Loyalty;
                for (var i = 0; i < attacks.Count && left > 0; i++)
                {
                    if (attacks[i].Target.PlayerId != walker.ControllerId) continue;
                    var attack = new AttackDeclaration(attacks[i].AttackerId, GameTarget.Card(walker.InstanceId));
                    if (ActionRules.GetAttackerError(state, state.ActivePlayerId, attack) != null) continue;
                    attacks[i] = attack;
                    left -= state.GetCard(attack.AttackerId).Power;
                }
            }
        }

        private static bool CanBlockNow(CardInstance card) => card.IsCreature && !card.IsTapped && !card.HasKeyword(Keyword.CannotBlock);

        /// <summary>Nobody can block it, or a block costs the opponent at least as much.</summary>
        private static bool IsGoodAttack(GameState state, CardInstance attacker, PlayerState opponent, int round) => attacker.Power > 0 && (round >= RecklessRound ||
            opponent.Battlefield.Where(b => CanBlockNow(b) && ActionRules.GetEvasionError(state, attacker, b) == null).All(blocker =>
                !Kills(blocker, attacker) || (Kills(attacker, blocker) && (round >= BoldRound || GetValue(blocker) >= GetValue(attacker)))));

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
            // Creatures that can block several attackers only do so when it is about staying alive.
            var isAboutLife = false;
            bool IsFree(int blocker) => blocks.Count(taken => taken.BlockerId == blocker) < (isAboutLife ? ActionRules.GetMostBlocks(state.GetCard(blocker)) : 1);
            IEnumerable<CardInstance> FreeBlockers(CardInstance attacker) => possible
                .Where(b => b.AttackerId == attacker.InstanceId && IsFree(b.BlockerId)).Select(b => state.GetCard(b.BlockerId)).OrderBy(GetValue);

            bool IsUnblocked(CardInstance attacker) => blocks.All(b => b.AttackerId != attacker.InstanceId);
            bool IsDeadly() => attackers.Where(IsUnblocked).Sum(a => a.Power) >= player.Life || attackers.Where(IsUnblocked).Any(a => a.IsCommander && a.Power +
                (player.CommanderDamageReceivedByCardId.TryGetValue(a.InstanceId, out var taken) ? taken : 0) >= state.Rules.LethalCommanderDamage);

            void AddGoodBlocks()
            {
                foreach (var attacker in attackers.Where(a => IsUnblocked(a) && !a.HasKeyword(Keyword.Menace) && !a.HasKeyword(Keyword.NeedsThreeBlockers) && !a.HasKeyword(Keyword.NeedsAllBlockers)))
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
                isAboutLife = true;
                foreach (var attacker in attackers)
                {
                    if (!IsDeadly()) break;
                    var free = FreeBlockers(attacker).ToList();
                    var needed = attacker.HasKeyword(Keyword.NeedsAllBlockers) ? player.Battlefield.Count(o => o.IsCreature) : attacker.HasKeyword(Keyword.NeedsThreeBlockers) ? 3 : attacker.HasKeyword(Keyword.Menace) ? 2 : 1;
                    if (needed > 1)
                    {
                        if (free.Count >= needed) blocks.AddRange(free.Take(needed).Select(b => new BlockDeclaration(b.InstanceId, attacker.InstanceId)));
                    }
                    else if ((FindGoodBlocker(attacker, free) ?? free.FirstOrDefault()) is CardInstance blocker)
                    {
                        blocks.Add(new BlockDeclaration(blocker.InstanceId, attacker.InstanceId));
                    }
                }
                isAboutLife = false;
                AddGoodBlocks();
            }
            var action = new DeclareBlockers(_playerId, ActionRules.CompleteBlocks(state, _playerId, blocks));
            return ActionRules.GetError(state, action) == null ? action : LegalActionGenerator.GetSmallestBlock(state, _playerId);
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

                case ChoiceType.CastingOption:
                    return options.FirstOrDefault(o => BetterWay.IsMatch(o.Label)) ?? options.FirstOrDefault(o => !o.Label.Contains(Keyword.Evoke));

                case ChoiceType.X:
                    // Everybody takes damage who has the highest number, so a small one is enough for new cards.
                    if (choice.Prompt.Contains("secretly")) return options.OrderBy(o => o.Value).ElementAt(Math.Min(options.Count - 1, player.Life > 2 * LowLife ? 2 : 1));

                    // Life is the one thing it must not spend all of, and it buys no more cards than there are.
                    var isLife = options.Any(o => o.Label.EndsWith(" life", StringComparison.Ordinal)) ||
                        choice.CardId is int payer && state.TryGetCard(payer, out var paying) && paying.Face.OracleText.IndexOf("pay X life", StringComparison.OrdinalIgnoreCase) >= 0;
                    return options.OrderByDescending(o => o.Value).FirstOrDefault(o => !isLife || o.Value <= Math.Min(player.Life - LowLife, player.Library.Count - 1));

                case ChoiceType.Miracle: return options[0];

                // Another card is worth as much as the same one again.
                case ChoiceType.LibraryInstead: return options[options.Count - 1];

                // It does not pay for the spells of others.
                case ChoiceType.Assistance:

                // And its creatures attack one by one.
                case ChoiceType.Band:
                    return options[options.Count - 1];

                // The usual division is good enough, and "Cancel" leads back to it.
                case ChoiceType.CombatDamage: return choice.Options.First(o => o.IsCancel);

                case ChoiceType.Division:
                    // Just enough damage for this one, and the rest goes to the others.
                    var harmed = choice.CardId is int shareId && state.TryGetCard(shareId, out var sharing) && !IsMine(sharing) && sharing.IsCreature ? sharing : null;
                    return options.FirstOrDefault(o => o.Value >= harmed?.Toughness - harmed?.DamageMarked) ?? options[(options.Count - 1) / 2];

                case ChoiceType.Target:
                    var source = choice.CardId is int id && state.TryGetCard(id, out var found) ? found : null;
                    var spec = choice.Prompt.Substring(choice.Prompt.IndexOf("choose ", StringComparison.Ordinal) + "choose ".Length).TrimEnd('.');
                    var target = ChooseTarget(state, options.Select(o => o.Target).Where(t => !t.IsNone).ToList(), source?.Face.OracleText ?? "", spec);
                    if (target != null) return options.First(o => o.Target == target);
                    // When it has to be somebody, then what it would miss the least.
                    return options.FirstOrDefault(o => o.Target.IsNone && o.AllTargets == null) ??
                           options.Where(o => o.Target.CardId != null).OrderBy(o => GetValue(state.GetCard(o.Target.CardId.Value))).FirstOrDefault();

                case ChoiceType.Card:
                    return ChooseCard(state, player, options);

                // Of cards that go on top of its library, the best one first. It does not think about any other order.
                case ChoiceType.CardOrder:
                    return options.Any(o => o.Label == "Any order") ? options.Last() : ChooseCard(state, player, options.Where(o => o.CardId != null).ToList());

                case ChoiceType.YesOrNo:
                    // Scry and surveil, and lands that cost life to enter untapped.
                    var leavesOnTop = options.FirstOrDefault(o => o.Label == "Leave it on top");
                    if (leavesOnTop != null && options.FirstOrDefault(o => o != leavesOnTop) is ChoiceOption other && PutsAway.IsMatch(other.Label)) return leavesOnTop;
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
            var none = options.LastOrDefault(o => o.CardId == null);
            if (cards.Count == 0) return none;
            bool IsAbout(string verb) => cards[0].Label.StartsWith(verb, StringComparison.Ordinal);
            CardInstance CardOf(ChoiceOption option) => state.GetCard(option.CardId.Value);

            if (IsAbout("Discard") || IsAbout("Exile")) return cards.OrderBy(o => GetHandValue(CardOf(o), player)).First();
            // Convoke and the like: the mana comes from elsewhere when that is enough. Crew: those who do the least tap.
            if (IsAbout("Tap")) return none ?? cards.OrderBy(o => GetValue(CardOf(o))).First();
            // Of several lands, the one that makes the least mana goes back, and rather a tapped one.
            if (IsAbout("Return") && none == null)
            {
                return cards.OrderBy(o => GetValue(CardOf(o))).ThenBy(o => CardOf(o).Effective.ManaOptions.Select(m => m.Produces.Count).DefaultIfEmpty(0).Max())
                    .ThenByDescending(o => CardOf(o).IsTapped).First();
            }
            if (IsAbout("Cast")) return cards.OrderByDescending(o => GetValue(CardOf(o))).First();
            if (IsAbout("Sacrifice")) return cards.OrderBy(o => GetValue(CardOf(o))).First();
            if (IsAbout("Copy")) return cards.OrderByDescending(o => GetValue(CardOf(o))).First();
            // Everything else that asks for permanents is better given to its own.
            var mine = cards.Where(o => IsMine(CardOf(o))).ToList();
            if (mine.Count > 0) return mine.OrderByDescending(o => GetValue(CardOf(o))).First();
            return none ?? cards.OrderByDescending(o => GetValue(CardOf(o))).First();
        }
    }
}

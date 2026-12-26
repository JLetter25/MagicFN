using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>Lists what a player may do right now.</summary>
    public static class LegalActionGenerator
    {
        /// <summary>
        /// Every returned action is accepted by <see cref="GameEngine.SubmitAction"/>. A player who does not
        /// have to act can only concede.
        /// </summary>
        /// <remarks>
        /// The list is complete except for attacks, blocks and damage, where the number of combinations explodes.
        /// For those it holds the smallest possible one first, then each single creature, and for attacks
        /// everything at one opponent. Build other combinations from <see cref="GetPossibleAttacks"/> and
        /// <see cref="GetPossibleBlocks"/>. Spells and abilities come without targets and other choices, because
        /// the game asks for those afterwards.
        /// </remarks>
        public static IReadOnlyList<GameAction> GetLegalActions(GameState state, int playerId) => state.Ask(() => FindLegalActions(state, playerId));

        private static List<GameAction> FindLegalActions(GameState state, int playerId)
        {
            var candidates = new List<GameAction>();
            if (state.DecisionPlayerId == playerId)
            {
                switch (state.Decision)
                {
                    case DecisionType.Choice:
                        candidates.AddRange(state.PendingChoice.Options.Select((_, i) => new ResolveChoice(playerId, state.PendingChoice.Id, i)));
                        break;
                    case DecisionType.DeclareAttackers:
                        AddAttacks(state, playerId, candidates);
                        break;
                    case DecisionType.DeclareBlockers:
                        candidates.Add(GetSmallestBlock(state, playerId));
                        var known = new Dictionary<(int BlockerId, int AttackerId), bool>();
                        candidates.AddRange(GetPossibleBlocks(state, playerId).Select(b => new DeclareBlockers(playerId, ActionRules.CompleteBlocks(state, playerId, new[] { b }, known))));
                        break;
                    case DecisionType.AssignDamage:
                        AddAssignments(state, playerId, candidates);
                        break;
                    case DecisionType.Priority:
                        AddPriorityActions(state, playerId, candidates);
                        break;
                }
            }
            candidates.Add(new Concede(playerId));
            return candidates.Where(a => ActionRules.GetError(state, a) == null).ToList();
        }

        /// <summary>
        /// The lands, spells and abilities the player can use right now when the game taps for the mana. This is what
        /// makes a difference to a player who has priority: passing, conceding and making mana are left out.
        /// </summary>
        public static IReadOnlyList<GameAction> GetPlays(GameState state, int playerId)
        {
            if (state.IsGameOver || state.PriorityPlayerId != playerId) return Array.Empty<GameAction>();
            var player = state.GetPlayer(playerId);
            return state.Ask(() => GetCardPlays(state, player, tapsForMana: true).Concat(GetAbilities(state, player, tapsForMana: true)).Where(a => ActionRules.GetError(state, a) == null).ToList());
        }

        /// <summary>
        /// The spells and abilities for which a player can make the mana by hand while they cast or activate them, where that makes a difference. Either the
        /// game cannot pay for them by itself, or they would cost more after something has been sacrificed for mana.
        /// </summary>
        public static IReadOnlyList<PlayByHand> GetPlaysByHand(GameState state, int playerId)
        {
            if (state.IsGameOver || state.PriorityPlayerId != playerId) return Array.Empty<PlayByHand>();
            var player = state.GetPlayer(playerId);
            return state.Ask(() => ManaByHand.FindPlays(state, player, GetCardPlays(state, player, tapsForMana: true).Where(p => p is CastSpell).Concat(GetAbilities(state, player, tapsForMana: true))));
        }

        /// <summary>The spells with assist that a player can only cast when another one helps to pay for them (702.132a).</summary>
        /// <param name="state">The game.</param>
        /// <param name="playerId">Who has priority.</param>
        /// <param name="assistants">Who can be asked for help.</param>
        public static IReadOnlyList<CastSpell> GetPlaysWithHelp(GameState state, int playerId, IReadOnlyList<int> assistants)
        {
            if (state.IsGameOver || state.PriorityPlayerId != playerId || assistants.Count == 0) return Array.Empty<CastSpell>();
            var player = state.GetPlayer(playerId);
            bool NeedsHelp(CastSpell play)
            {
                if (ActionRules.GetError(state, play) == null) return false;
                play.Assistants = assistants;
                if (!ActionRules.GetWaysToCast(state, player, state.GetCard(play.CardId), play).Any(w => w.Assistants.Count > 0)) return false;
                if (ActionRules.GetError(state, play) == null) return true;
                // Both of them together may have to do something that the game never does by itself.
                play.PaysByHand = true;
                return ActionRules.GetError(state, play) == null;
            }
            return state.Ask(() => GetCardPlays(state, player, tapsForMana: true).OfType<CastSpell>().Where(NeedsHelp).ToList());
        }

        /// <summary>
        /// Whether most people would think of using this in answer to what is about to happen: because it can counter it, or
        /// because it is about the player's own things or about everybody.
        /// </summary>
        public static bool IsUsefulAnswer(GameState state, GameAction play)
        {
            var top = state.Stack.LastOrDefault();
            if (top == null || top.ControllerId == play.PlayerId) return false;
            Ability ability = null;
            var isFromHand = false;
            if (play is CastSpell cast) ability = state.GetCard(cast.CardId).GetFace(cast.FaceIndex).Behavior.Spell;
            if (play is ActivateAbility use)
            {
                var card = state.GetCard(use.CardId);
                if (card.ControllerId != play.PlayerId) return false; // What any player may activate can wait.
                ability = card.Effective.Activated[use.AbilityIndex];
                isFromHand = card.Zone == ZoneType.Hand;
            }
            if (ability?.Modes.SelectMany(m => m.Targets).Any(t => t.Zone == ZoneType.Stack || t.Abilities != null || t.AlsoSpells != null) == true) return true;
            return !isFromHand && Concerns(state, top, play.PlayerId); // Cycling and the like can wait.
        }

        private static readonly Regex OnlyInOneStep = new Regex("^Forecast —|only during (?:your (?:upkeep|draw step|end step)|the declare attackers step)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Whether the text allows it only in one short step, such as "Activate only during your upkeep", or only does something there.</summary>
        public static bool IsOnlyForThisStep(GameState state, GameAction play)
        {
            var text = play is CastSpell cast ? state.GetCard(cast.CardId).GetFace(cast.FaceIndex).OracleText
                : play is ActivateAbility use ? state.GetCard(use.CardId).Effective.Activated[use.AbilityIndex].Text : "";
            return OnlyInOneStep.IsMatch(text) || (state.Step == TurnStep.DeclareAttackers && text.IndexOf("enters during the declare attackers step", StringComparison.Ordinal) >= 0);
        }

        private static bool Concerns(GameState state, StackItem item, int playerId)
        {
            var targets = item.Targets.Where(t => !t.IsNone).ToList();
            if (targets.Count > 0) return targets.Any(t => t.PlayerId == playerId || (t.CardId is int id && state.TryGetCard(id, out var card) && card.ControllerId == playerId));
            var isSpell = item.Kind == StackItemKind.Spell && state.TryGetCard(item.SourceCardId, out _);
            if (isSpell && state.GetCard(item.SourceCardId).Face.IsPermanent) return false;
            var text = isSpell ? state.GetCard(item.SourceCardId).Face.OracleText : item.Ability?.Text;
            return CastingOption.Includes(item.CastingOption, "Overload") || AboutEverybody.IsMatch(text ?? "");
        }

        private static readonly Regex AboutEverybody = new Regex(@"\b(each|all|opponents?|players?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Why the player cannot play the card from their hand or the command zone now, or null when they can.</summary>
        public static string ExplainNoPlay(GameState state, int playerId, int cardId)
        {
            string reason = null;
            if (state.GetCard(cardId) is CardInstance companion && companion.IsCompanion && companion.Zone == ZoneType.Command)
            {
                return GetAbilities(state, state.GetPlayer(playerId), true).OfType<ActivateAbility>().Where(a => a.CardId == cardId).Select(a => ActionRules.GetError(state, a)).FirstOrDefault();
            }
            foreach (var face in state.GetCard(cardId).PlayableFaces)
            {
                var action = state.GetCard(cardId).GetFace(face).IsLand ? new PlayLand(playerId, cardId, face) : (GameAction)new CastSpell(playerId, cardId, face) { TapsForMana = true };
                var error = ActionRules.GetError(state, action);
                if (error == null) return null;
                reason = reason ?? error;
            }
            return reason;
        }

        /// <summary>Every legal pair of an attacker and something it can attack.</summary>
        public static IReadOnlyList<AttackDeclaration> GetPossibleAttacks(GameState state, int playerId)
        {
            var targets = ActionRules.FindAttackTargets(state, playerId);
            return state.GetPlayer(playerId).Battlefield.Where(c => c.IsCreature)
                .SelectMany(card => targets.Select(target => new AttackDeclaration(card.InstanceId, target)))
                .Where(attack => ActionRules.GetAttackerError(state, playerId, attack) == null).ToList();
        }

        /// <summary>
        /// Whether it makes a difference for the player of this turn to go on to a combat phase, seen from a main phase: a creature can attack, a card has added a combat, or one of
        /// their abilities triggers as combat begins, which may well give them an attacker (Helm of the Host).
        /// </summary>
        public static bool CanGoToCombat(GameState state, int playerId)
        {
            var combats = state.CombatsAhead;
            return combats > 0 && (combats > 1 || state.CombatsThisTurn > 0 || GetPossibleAttacks(state, playerId).Count > 0 ||
                state.Ask(() => GameEngine.IsAwaited(state, playerId, new TriggerEvent(TriggerType.BeginningOfCombat) { PlayerId = playerId })));
        }

        /// <summary>
        /// Every pair of a blocker and an attacker it could block. An attacker with menace is included, although
        /// it takes two blockers.
        /// </summary>
        public static IReadOnlyList<BlockDeclaration> GetPossibleBlocks(GameState state, int playerId)
        {
            if (state.Combat == null) return new List<BlockDeclaration>();
            return state.GetPlayer(playerId).Battlefield.Where(c => c.IsCreature)
                .SelectMany(card => state.Combat.Attackers.Select(a => new BlockDeclaration(card.InstanceId, a.CardId)))
                .Where(block => ActionRules.GetBlockerError(state, playerId, block) == null).ToList();
        }

        /// <summary>How much combat damage a creature deals, which is not its power with cards such as Doran.</summary>
        public static int GetCombatDamage(GameState state, CardInstance creature) => ActionRules.GetCombatDamage(state, creature);

        /// <summary>How many attackers a creature can block at once.</summary>
        public static int GetMostBlocks(CardInstance creature) => ActionRules.GetMostBlocks(creature);

        /// <summary>Only the attacks that have to be made. Usually there are none.</summary>
        public static DeclareAttackers GetSmallestAttack(GameState state, int playerId) =>
            new DeclareAttackers(playerId, ActionRules.CompleteAttacks(state, playerId, Array.Empty<AttackDeclaration>()));

        /// <summary>Only the blocks that have to be made. Usually there are none.</summary>
        public static DeclareBlockers GetSmallestBlock(GameState state, int playerId) =>
            new DeclareBlockers(playerId, ActionRules.CompleteBlocks(state, playerId, Array.Empty<BlockDeclaration>()));

        /// <summary>Why the creature can attack nobody at all, or null when it can.</summary>
        public static string ExplainNoAttack(GameState state, int playerId, int creatureId)
        {
            var errors = state.LivingPlayers.Where(p => p.PlayerId != playerId)
                .Select(p => ActionRules.GetAttackerError(state, playerId, new AttackDeclaration(creatureId, GameTarget.Player(p.PlayerId)))).ToList();
            return errors.Contains(null) ? null : errors.FirstOrDefault();
        }

        /// <summary>Why the creature can block none of the attackers, or null when it can.</summary>
        public static string ExplainNoBlock(GameState state, int playerId, int creatureId)
        {
            var attackers = state.Combat?.Attackers.Where(a => a.DefendingPlayerId == playerId) ?? Enumerable.Empty<AttackingCreature>();
            var errors = attackers.Select(a => ActionRules.GetBlockerError(state, playerId, new BlockDeclaration(creatureId, a.CardId))).ToList();
            return errors.Contains(null) ? null : errors.FirstOrDefault();
        }

        /// <summary>
        /// The usual way to divide an attacker's damage: lethal damage to each blocker in turn, and the rest to the
        /// last one or, with trample, to whatever is attacked.
        /// </summary>
        public static IReadOnlyList<DamageAssignment> GetDefaultAssignment(GameState state, AttackingCreature attack)
        {
            var attacker = state.GetCard(attack.CardId);
            if (Banding.IsLeftToDefender(state, attack)) return Banding.SpareMost(state, attacker, attack.BlockerIds.Select(state.GetCard));
            if (CombatDivision.IsShared(state, attack)) return CombatDivision.DivideAsUsual(state, attack);
            if (ActionRules.TramplesOverPlaneswalker(state, attack)) return DivideOverPlaneswalker(state, attack, attacker);

            // An attacker with trample whose blockers are all gone deals its damage to what it attacks.
            var tramples = attacker.HasKeyword(Keyword.Trample) && ActionRules.CanDamageTarget(state, attack);
            return DivideInOrder(state, attacker, attack.BlockerIds, tramples ? attack.Target : (GameTarget?)null, victim => ActionRules.GetDamageBeforeTrample(state, attack, victim));
        }

        /// <summary>Trample over planeswalkers: enough for each blocker, enough for the planeswalker, and the rest for its controller.</summary>
        private static List<DamageAssignment> DivideOverPlaneswalker(GameState state, AttackingCreature attack, CardInstance attacker)
        {
            var before = ActionRules.GetDamageBeforePlayer(state, attack);
            // A planeswalker that is a creature as well can block what attacks it. It needs the greater of both.
            var needs = attack.BlockerIds.Select(id => (Target: GameTarget.Card(id), Amount: Math.Max(ActionRules.GetDamageBeforeTrample(state, attack, state.GetCard(id)), attack.Target.CardId == id ? before : 0))).ToList();
            if (ActionRules.CanDamageTarget(state, attack) && needs.All(n => n.Target != attack.Target)) needs.Add((attack.Target, before));
            var left = Math.Max(0, ActionRules.GetCombatDamage(state, attacker));
            var parts = new List<DamageAssignment>();
            foreach (var (target, needed) in needs)
            {
                parts.Add(new DamageAssignment(target, Math.Min(left, needed)));
                left -= parts[parts.Count - 1].Amount;
            }
            if (left > 0) parts.Add(new DamageAssignment(GameTarget.Player(attack.DefendingPlayerId), left));
            return parts;
        }

        /// <summary>The same for a creature that either attacks or blocks.</summary>
        public static IReadOnlyList<DamageAssignment> GetDefaultAssignment(GameState state, int creatureId)
        {
            if (state.Combat.Attackers.FirstOrDefault(a => a.CardId == creatureId) is AttackingCreature attack) return GetDefaultAssignment(state, attack);
            var blocker = state.GetCard(creatureId);
            var blocked = state.Combat.FindBlockedBy(creatureId).Select(a => state.GetCard(a.CardId)).ToList();
            if (Banding.DividesDamage(blocked)) return Banding.SpareMost(state, blocker, blocked);
            return DivideInOrder(state, blocker, blocked.Select(c => c.InstanceId), null, victim => ActionRules.GetLethalDamage(blocker, victim));
        }

        /// <summary>Lethal damage to each in turn, and the rest beyond them, or to the last one when there is nothing.</summary>
        private static List<DamageAssignment> DivideInOrder(GameState state, CardInstance creature, IEnumerable<int> victims, GameTarget? beyond, Func<CardInstance, int> getLethal)
        {
            var left = Math.Max(0, ActionRules.GetCombatDamage(state, creature));
            var parts = new List<DamageAssignment>();
            foreach (var victim in victims.Select(state.GetCard))
            {
                var amount = Math.Min(left, getLethal(victim));
                parts.Add(new DamageAssignment(GameTarget.Card(victim.InstanceId), amount));
                left -= amount;
            }
            if (beyond != null && left > 0) parts.Add(new DamageAssignment(beyond.Value, left));
            else if (parts.Count > 0) parts[parts.Count - 1] = new DamageAssignment(parts[parts.Count - 1].Target, parts[parts.Count - 1].Amount + left);
            return parts;
        }

        private static void AddAttacks(GameState state, int playerId, List<GameAction> candidates)
        {
            var (attacks, known) = (GetPossibleAttacks(state, playerId), new Dictionary<(int AttackerId, GameTarget Target), bool>());
            // Creatures that have to attack are part of every option.
            DeclareAttackers Complete(IEnumerable<AttackDeclaration> chosen) => new DeclareAttackers(playerId, ActionRules.CompleteAttacks(state, playerId, chosen.ToList(), known));

            candidates.Add(GetSmallestAttack(state, playerId));
            candidates.AddRange(attacks.GroupBy(a => a.Target).Where(g => g.Count() > 1).Select(Complete));
            candidates.AddRange(attacks.Select(a => Complete(new[] { a })));
        }

        /// <summary>Whether the creature that deals damage now may deal it as though it was not blocked.</summary>
        public static bool CanDamageAsUnblocked(GameState state) => state.AssigningCardId is int id &&
            state.Combat.Attackers.FirstOrDefault(a => a.CardId == id) is AttackingCreature attack && ActionRules.DamagesAsUnblocked(state, attack);

        /// <summary>Whether the creature that deals damage now can deal some of it to the player whose planeswalker it attacks.</summary>
        public static bool CanTrampleOverPlaneswalker(GameState state) => state.AssigningCardId is int id &&
            state.Combat.Attackers.FirstOrDefault(a => a.CardId == id) is AttackingCreature attack && ActionRules.TramplesOverPlaneswalker(state, attack);

        private static void AddAssignments(GameState state, int playerId, List<GameAction> candidates)
        {
            var creature = state.AssigningCardId.Value;
            candidates.Add(new AssignDamage(playerId, creature, GetDefaultAssignment(state, creature).ToArray()));
            var damage = ActionRules.GetCombatDamage(state, state.GetCard(creature));
            if (state.Combat.Attackers.FirstOrDefault(a => a.CardId == creature) is AttackingCreature attack && ActionRules.DamagesAsUnblocked(state, attack))
            {
                candidates.Add(new AssignDamage(playerId, creature, new DamageAssignment(attack.Target, damage)));
            }
            var attacking = state.Combat.Attackers.FirstOrDefault(a => a.CardId == creature);
            if (attacking != null && ActionRules.TramplesOverPlaneswalker(state, attacking) && ActionRules.CanDamageTarget(state, attacking))
            {
                // The usual division, but the planeswalker gets what would go on to the player.
                var parts = GetDefaultAssignment(state, attacking).Where(p => p.Target.PlayerId == null).ToList();
                var last = parts.FindIndex(p => p.Target == attacking.Target);
                parts[last] = new DamageAssignment(attacking.Target, damage - parts.Where((_, i) => i != last).Sum(p => p.Amount));
                candidates.Add(new AssignDamage(playerId, creature, parts.ToArray()));
            }
            var victims = attacking?.BlockerIds ?? state.Combat.FindBlockedBy(creature).Select(a => a.CardId);
            candidates.AddRange(victims.Select(id => new AssignDamage(playerId, creature, new DamageAssignment(GameTarget.Card(id), damage))));
            candidates.Add(new AssignDamage(playerId, creature));
        }

        /// <summary>
        /// Whether the damage that is divided now is that of a creature with trample and one blocker. Nearly always the blocker gets enough to
        /// die and the player the rest, so nobody has to be asked who does not want to.
        /// </summary>
        public static bool IsPlainTrample(GameState state) => state.AssigningCardId is int id && state.Combat.Attackers.FirstOrDefault(a => a.CardId == id) is AttackingCreature attack &&
            attack.BlockerIds.Count == 1 && !ActionRules.DamagesAsUnblocked(state, attack) && !ActionRules.TramplesOverPlaneswalker(state, attack);

        /// <summary>Whether what the blockers do not need, of the damage that is divided now, goes on to whom the creature attacks.</summary>
        public static bool CanTrample(GameState state) => state.AssigningCardId is int id && state.Combat.Attackers.FirstOrDefault(a => a.CardId == id) is AttackingCreature attack &&
            ActionRules.Tramples(state, attack) && ActionRules.CanDamageTarget(state, attack);

        /// <summary>Whether the damage that is divided now is that of a creature of somebody else, because of banding.</summary>
        public static bool IsDividedByVictim(GameState state) => state.AssigningCardId is int id && Banding.FindDivider(state, id) != state.GetCard(id).ControllerId;

        /// <summary>
        /// Whether the question that is open now is how cards lie on the bottom of a library that is still large. Hardly anybody ever gets there,
        /// so nobody has to be asked who does not want to. The last answer leaves the order to the game.
        /// </summary>
        public static bool IsPlainOrder(GameState state) => Effects.CardOrders.HardlyMatters(state);

        private static void AddPriorityActions(GameState state, int playerId, List<GameAction> candidates)
        {
            var player = state.GetPlayer(playerId);
            candidates.Add(new PassPriority(playerId));
            candidates.AddRange(GetCardPlays(state, player, tapsForMana: false));
            candidates.AddRange(ManaByHand.FindOptions(player));
            candidates.AddRange(GetAbilities(state, player, tapsForMana: false));
        }

        /// <summary>Whether a card can be played as a land or cast is left to the rules check.</summary>
        private static IEnumerable<GameAction> GetCardPlays(GameState state, PlayerState player, bool tapsForMana)
        {
            var playable = player.Hand.Concat(player.CommandZone).Concat(player.Exile.Where(c => c.IsCastableFromExile))
                .Concat(state.Players.SelectMany(p => p.Exile).Where(c => ActionRules.IsBackFromAdventure(player, c)))
                .Concat(player.Graveyard.Where(c => c.HasFlashback || ActionRules.HasGivenFlashback(state, player, c))).Concat(FindPermittedCards(state, player)).Distinct()
                .SelectMany(card => card.PlayableFaces.Select(face => (card.InstanceId, Face: face))).ToList();
            return playable.Select(p => (GameAction)new PlayLand(player.PlayerId, p.InstanceId, p.Face))
                .Concat(playable.Select(p => new CastSpell(player.PlayerId, p.InstanceId, p.Face,
                    option: GetGraveyardOption(state, player, state.GetCard(p.InstanceId), p.Face)) { TapsForMana = tapsForMana }));
        }

        /// <summary>"Flashback" or "Escape" for a card in the graveyard with one way to cast it from there. The game asks when there are more.</summary>
        private static string GetGraveyardOption(GameState state, PlayerState player, CardInstance card, int faceIndex)
        {
            if (card.Zone != ZoneType.Graveyard || ActionRules.FindPermissions(state, player, card, card.GetFace(faceIndex)).Any()) return null;
            var options = card.GetFace(faceIndex).Behavior.CastingOptions.Where(o => o.IsFromGraveyard).ToList();
            return options.Count == 1 ? options[0].Name : null;
        }

        /// <summary>Cards that something allows the player to play from an unusual place.</summary>
        private static IEnumerable<CardInstance> FindPermittedCards(GameState state, PlayerState player)
        {
            var cards = state.PlayPermissions.Where(p => p.PlayerId == player.PlayerId && state.TryGetCard(p.CardId, out var card) && p.IsFor(card)).Select(p => state.GetCard(p.CardId)).ToList();
            cards.AddRange(player.Graveyard.Where(c => c.PlayableFaces.Any(i => c.GetFace(i).Behavior.PlaysFromGraveyardIf != null)));
            // Another cost for a card allows nothing by itself.
            var rules = state.FindRules(RuleType.PlayFromZone, player).Where(r => !r.Ability.Rule.OnlyIfCastable).ToList();
            cards.AddRange(rules.Where(r => r.Ability.Rule.OnlyExiledWithIt).SelectMany(r => OracleParser.FindExiledWith(state, r.Source)));
            foreach (var rule in rules.Select(r => r.Ability.Rule).Where(r => r.ZoneOf != null))
            {
                var from = state.GetPlayer(rule.ZoneOf.Value).GetZone(rule.Zone.Value);
                cards.AddRange(rule.Zone == ZoneType.Library ? from.Take(1) : from);
            }
            foreach (var zone in rules.Where(r => r.Ability.Rule.OfAnyOwner && r.Ability.Rule.ZoneOf == null).Select(r => r.Ability.Rule.Zone.Value).Distinct()) cards.AddRange(state.LivingPlayers.Where(p => p != player).SelectMany(p => p.GetZone(zone)));
            foreach (var zone in rules.Where(r => !r.Ability.Rule.OnlyExiledWithIt && r.Ability.Rule.ZoneOf == null).Select(r => r.Ability.Rule.Zone.Value).Distinct())
            {
                cards.AddRange(zone == ZoneType.Library ? player.Library.Take(1) : player.GetZone(zone));
            }
            return cards;
        }

        private static IEnumerable<GameAction> GetAbilities(GameState state, PlayerState player, bool tapsForMana) =>
            player.Battlefield.Concat(player.Hand).Concat(player.Graveyard).Concat(player.CommandZone.Where(c => c.IsCommander || c.IsCompanion || c.IsEmblem)).Concat(player.Exile.Where(c => c.IsSuspended))
                .Concat(player.Library.Take(1).Where(c => ActionRules.CanPlotFromLibrary(state, player, c))).SelectMany(card => card.Effective.Activated.Select((_, i) =>
                new ActivateAbility(player.PlayerId, card.InstanceId, i) { TapsForMana = tapsForMana }))
                // "Any player may activate this ability."
                .Concat(state.Battlefield.Where(c => c.ControllerId != player.PlayerId).SelectMany(card => card.Effective.Activated.Select((ability, i) => (ability, i)).Where(a => a.ability.IsForOthers).Select(a =>
                    new ActivateAbility(player.PlayerId, card.InstanceId, a.i) { TapsForMana = tapsForMana })));
    }
}

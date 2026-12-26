using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Decides whether an action is allowed. Both <see cref="GameEngine.SubmitAction"/> and
    /// <see cref="LegalActionGenerator"/> ask here, so they always agree.
    /// </summary>
    internal static class ActionRules
    {
        /// <returns>Why the action is not allowed, or null when it is.</returns>
        public static string GetError(GameState state, GameAction action)
        {
            if (state.IsGameOver) return "The game is over.";
            if (state.Decision == DecisionType.None) return "The game has not started.";
            if (action.PlayerId < 0 || action.PlayerId >= state.Players.Count) return "There is no such player.";

            var player = state.GetPlayer(action.PlayerId);
            if (player.HasLost) return $"{player.Name} is no longer in the game.";
            if (action is Concede) return null; // Allowed at any time, even for someone else's decision.
            if (state.DecisionPlayerId != action.PlayerId)
            {
                return $"The game is waiting for {state.GetPlayer(state.DecisionPlayerId).Name}, not {player.Name}.";
            }

            switch (state.Decision)
            {
                case DecisionType.Choice:
                    return action is ResolveChoice choice ? GetChoiceError(state, choice) : "A choice has to be made first.";
                case DecisionType.DeclareAttackers:
                    return action is DeclareAttackers attack ? GetAttackError(state, attack) : "Attackers have to be declared first.";
                case DecisionType.DeclareBlockers:
                    return action is DeclareBlockers block ? GetBlockError(state, block) : "Blockers have to be declared first.";
                case DecisionType.AssignDamage:
                    return action is AssignDamage assign ? GetAssignmentError(state, assign) : "Combat damage has to be assigned first.";
            }

            switch (action)
            {
                case PassPriority _: return null;
                case PlayLand play: return GetPlayLandError(state, player, play);
                case TapForMana tap: return GetTapForManaError(state, player, tap);
                case CastSpell cast: return GetCastError(state, player, cast);
                case ActivateAbility activate: return GetActivateError(state, player, activate);
                default: return "That is not possible while holding priority.";
            }
        }

        /// <summary>The tax for casting a card now: nothing unless it is a commander in the command zone.</summary>
        public static int GetCommanderTax(GameState state, int playerId, int cardId)
        {
            var isInCommandZone = state.TryGetCard(cardId, out var card) && card.IsCommander && card.Zone == ZoneType.Command;
            return isInCommandZone && state.GetPlayer(playerId).CommanderTaxByCardId.TryGetValue(cardId, out var tax) ? tax : 0;
        }

        // ---------------------------------------------------------------- Combat

        /// <summary>Why this creature may not attack that player, planeswalker or battle, or null when it may.</summary>
        public static string GetAttackerError(GameState state, int playerId, AttackDeclaration attack) => FindAttackRestriction(state, playerId, attack) ?? FindBetterAttack(state, playerId, attack);

        /// <summary>The same without what is required of the creature (508.1c).</summary>
        private static string FindAttackRestriction(GameState state, int playerId, AttackDeclaration attack)
        {
            if (!state.TryGetCard(attack.AttackerId, out var card) || card.Zone != ZoneType.Battlefield ||
                card.ControllerId != playerId || !card.IsCreature)
            {
                return "Only a creature you control can attack.";
            }
            if (card.IsTapped) return $"{card.Name} is tapped.";
            if (card.IsHeldBySummoningSickness && !state.FindRules(RuleType.AttacksWithoutHaste).Any(r => r.Fits(r.Ability.Rule.Cards, card) && !(r.Ability.Rule.OnlyAgainstOpponents && GetDefendingPlayer(state, attack.Target) == r.ControllerId))) return $"{card.Name} has summoning sickness.";
            if (card.HasKeyword(Keyword.Defender) && !card.HasKeyword(Keyword.AttacksDespiteDefender) &&
                !(attack.Target.PlayerId is int whom && state.FindRules(RuleType.AttacksDespiteDefender).Any(r => r.Fits(r.Ability.Rule.Cards, card) && r.Ability.Rule.OnlyPlayersWho(state, whom)))) return $"{card.Name} has defender.";
            if (card.HasKeyword(Keyword.CannotAttack)) return $"{card.Name} can't attack.";
            if (state.ChosenAttackers != null && !state.ChosenAttackers.Contains(card.InstanceId) && state.AttacksChosenBy is int chooser) return $"{state.GetPlayer(chooser).Name} chooses who attacks, and not {card.Name}.";
            if (attack.Target.PlayerId is int attacked && state.GetPlayer(attacked) is PlayerState target && !target.HasLost &&
                state.FindRules(RuleType.AttackLimit, target).Any(r => r.Ability.Rule.Number == 0 && r.Fits(r.Ability.Rule.Cards, card)))
            {
                return $"{card.Name} can't attack {target.Name}.";
            }
            if (attack.Target.CardId is int walkerId && state.TryGetCard(walkerId, out var walker) && walker.IsPlaneswalker &&
                state.FindRules(RuleType.AttackLimit, state.GetPlayer(walker.ControllerId)).Any(r => r.Ability.Rule.IncludesPlaneswalkers && r.Fits(r.Ability.Rule.Cards, card)))
            {
                return $"{card.Name} can't attack {walker.Name}.";
            }
            if (GetDefendingPlayer(state, attack.Target) is int attackedId && attackedId != playerId && IsAttackBanned(state, card, attack.Target, attackedId))
            {
                return $"{card.Name} can't attack {(attack.Target.CardId is int id ? state.GetCard(id).Name : state.GetPlayer(attackedId).Name)}.";
            }
            return GetDefendingPlayer(state, attack.Target) is int defender && defender != playerId
                ? null
                : "Only an opponent, an opponent's planeswalker or a battle that an opponent protects can be attacked.";
        }

        /// <summary>For "can't attack its owner" and "can't be attacked".</summary>
        private static bool IsAttackBanned(GameState state, CardInstance attacker, GameTarget target, int defenderId) => state.FindRules(RuleType.AttackBan).Any(r =>
        {
            var rule = r.Ability.Rule;
            if (rule.ForbidsBySource != null) return rule.ForbidsBySource(r.Source, state, attacker, target, defenderId);
            if (rule.Forbids != null) return r.Fits(rule.Cards, attacker) && rule.Forbids(state, attacker, target, defenderId);
            return rule.Number == 0 && target.CardId is int id && r.Fits(rule.OtherCards, state.GetCard(id));
        });

        /// <summary>
        /// What is required of a creature, as one demand for each effect (508.1d): that it attacks, that it attacks a certain player, or anybody but a
        /// certain player. A goaded creature has two of them for each player who goaded it, and nothing more when that player goads it again (701.15).
        /// </summary>
        /// <param name="isAll">For "all creatures that opponent controls attack if able".</param>
        private static List<Func<GameTarget, bool>> FindAttackDuties(CardInstance card, bool isAll = false)
        {
            var duties = new List<Func<GameTarget, bool>>();
            if (isAll || card.HasKeyword(Keyword.MustAttack) || card.Game.ChosenAttackers?.Contains(card.InstanceId) == true) duties.Add(_ => true);
            var goaders = new HashSet<string>();
            foreach (var keyword in card.Effective.Keywords)
            {
                if (keyword.StartsWith(Keyword.MustAttackPlayer, StringComparison.Ordinal))
                {
                    // One of several for "an opponent with the most life".
                    var wanted = keyword.Substring(Keyword.MustAttackPlayer.Length).Split(',').Select(int.Parse).ToList();
                    duties.Add(t => t.PlayerId is int p && wanted.Contains(p));
                    continue;
                }
                var isGoaded = keyword.StartsWith(Keyword.GoadedBy, StringComparison.Ordinal);
                if (isGoaded ? !goaders.Add(keyword) : !keyword.StartsWith(Keyword.AttacksOthersThan, StringComparison.Ordinal)) continue;
                var other = int.Parse(keyword.Substring((isGoaded ? Keyword.GoadedBy : Keyword.AttacksOthersThan).Length));
                if (isGoaded) duties.Add(_ => true);
                duties.Add(t => t.PlayerId is int p && p != other);
            }
            return duties;
        }

        /// <summary>
        /// Whom a creature has to attack instead, because that does more of what is required of it, or null when nobody is better (508.1d). A creature
        /// that all opponents have goaded therefore attacks one of them, and not a planeswalker.
        /// </summary>
        private static string FindBetterAttack(GameState state, int playerId, AttackDeclaration attack)
        {
            var card = state.GetCard(attack.AttackerId);
            var duties = FindAttackDuties(card);
            var met = duties.Count(d => d(attack.Target));
            if (met == duties.Count) return null;
            var paid = GetAttackTax(state, new[] { attack })?.Text;
            // An attack on a planeswalker or a battle never does more than one on a player.
            var better = state.LivingPlayers.Select(p => (Player: p, Met: duties.Count(d => d(GameTarget.Player(p.PlayerId)))))
                .Where(b => b.Met > met && CanBeRequired(state, playerId, new AttackDeclaration(card.InstanceId, GameTarget.Player(b.Player.PlayerId)), paid)).ToList();
            if (better.Count == 0) return null;
            var names = better.Where(b => b.Met == better.Max(o => o.Met)).Select(b => b.Player.Name);
            var isGoaded = card.Effective.Keywords.Any(k => k.StartsWith(Keyword.GoadedBy, StringComparison.Ordinal));
            return $"{card.Name} has to attack {string.Join(" or ", names)}{(isGoaded ? ", because it is goaded" : "")}.";
        }

        /// <summary>Whether an attack is possible and does not cost anything that the player would not pay anyway. Nobody has to pay for what is required (508.1d).</summary>
        /// <param name="paid">What the player pays for another attack with the same creature, or null for nothing.</param>
        private static bool CanBeRequired(GameState state, int playerId, AttackDeclaration attack, string paid = null)
        {
            // When only so many creatures can attack somebody, others may take these places.
            if (FindAttackRestriction(state, playerId, attack) != null || IsAttackLimited(state, attack.Target)) return false;
            var tax = GetAttackTax(state, new[] { attack });
            return tax == null || tax.Text == paid;
        }

        /// <summary>Whether no more than so many creatures can attack a player, or a certain planeswalker, in one combat.</summary>
        private static bool IsAttackLimited(GameState state, GameTarget target) => target.PlayerId is int player
            ? state.FindRules(RuleType.AttackLimit, state.GetPlayer(player)).Any(r => r.Ability.Rule.Number > 0)
            : state.FindRules(RuleType.AttackBan).Any(r => r.Ability.Rule.Number > 0 && r.Fits(r.Ability.Rule.OtherCards, state.GetCard(target.CardId.Value)));

        /// <summary>The opponents, and their planeswalkers and battles.</summary>
        internal static List<GameTarget> FindAttackTargets(GameState state, int playerId) => state.LivingPlayers.Where(p => p.PlayerId != playerId).Select(p => GameTarget.Player(p.PlayerId))
            .Concat(state.Battlefield.Where(c => c.IsPlaneswalker || c.IsBattle).Select(c => GameTarget.Card(c.InstanceId)))
            .Where(t => GetDefendingPlayer(state, t) is int defender && defender != playerId).ToList();

        /// <summary>The living player who defends against an attack on this target, or null if it cannot be attacked.</summary>
        public static int? GetDefendingPlayer(GameState state, GameTarget target)
        {
            if (target.PlayerId is int playerId)
            {
                return playerId >= 0 && playerId < state.Players.Count && !state.GetPlayer(playerId).HasLost ? playerId : (int?)null;
            }
            if (!(target.CardId is int cardId) || !state.TryGetCard(cardId, out var card) || card.Zone != ZoneType.Battlefield) return null;
            if (card.IsBattle) return card.ProtectorId;
            return card.IsPlaneswalker ? card.ControllerId : (int?)null;
        }

        /// <summary>False when the player, planeswalker or battle that this creature attacks is no longer there to be damaged. A battle may be without a protector.</summary>
        public static bool CanDamageTarget(GameState state, AttackingCreature attack) => !attack.HasLostTarget &&
            (GetDefendingPlayer(state, attack.Target) != null || (attack.Target.CardId is int id && state.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield && card.IsBattle));

        /// <summary>Checks one blocker by itself. Menace also depends on the other blocks.</summary>
        public static string GetBlockerError(GameState state, int playerId, BlockDeclaration block)
        {
            if (!state.TryGetCard(block.BlockerId, out var blocker) || blocker.Zone != ZoneType.Battlefield ||
                blocker.ControllerId != playerId || !blocker.IsCreature)
            {
                return "Only a creature you control can block.";
            }
            if (blocker.IsTapped) return $"{blocker.Name} is tapped.";
            if (blocker.HasKeyword(Keyword.CannotBlock) || blocker.HasKeyword(Keyword.Decayed)) return $"{blocker.Name} can't block.";

            var attack = state.Combat?.Attackers.FirstOrDefault(a => a.CardId == block.AttackerId);
            if (attack == null || attack.DefendingPlayerId != playerId) return "That creature is not attacking you.";
            return GetEvasionError(state, state.GetCard(block.AttackerId), blocker);
        }

        /// <summary>Why a creature can never block another one, whoever is attacking now, or null when it can.</summary>
        public static string GetEvasionError(GameState state, CardInstance attacker, CardInstance blocker)
        {
            if (attacker.HasKeyword(Keyword.CannotBeBlocked)) return $"{attacker.Name} can't be blocked.";
            if (blocker.HasKeyword(Keyword.BlocksOnlyFlying) && !attacker.HasKeyword(Keyword.Flying)) return $"{blocker.Name} can block only creatures with flying.";
            if (attacker.IsProtectedFrom(blocker)) return $"{attacker.Name} has protection from {blocker.Name}.";
            if (attacker.HasKeyword(Keyword.Flying) && !blocker.HasKeyword(Keyword.Flying) && !blocker.HasKeyword(Keyword.Reach))
            {
                return $"{attacker.Name} has flying, and {blocker.Name} has neither flying nor reach.";
            }
            foreach (var rule in state.FindRules(RuleType.BlockRestriction).Where(r => r.Fits(r.Ability.Rule.Cards, attacker)))
            {
                if (rule.Ability.Rule.OtherCards == null || !rule.Fits(rule.Ability.Rule.OtherCards, blocker)) return $"{blocker.Name} can't block {attacker.Name}.";
            }
            var walk = attacker.Effective.Keywords.Select(Keyword.GetLandwalkType).FirstOrDefault(t => t != null &&
                state.GetPlayer(blocker.ControllerId).Battlefield.Any(c => c.Effective.HasType(t)));
            if (attacker.HasKeyword(Keyword.NonbasicLandwalk) && state.GetPlayer(blocker.ControllerId).Battlefield.Any(c => c.Effective.HasType("Land") && !c.Effective.HasType("Basic")))
            {
                return $"{attacker.Name} can't be blocked by somebody with a nonbasic land.";
            }
            if (walk != null) return $"{attacker.Name} can't be blocked by somebody with {Wording.AddArticle(walk)}.";
            if (attacker.HasKeyword(Keyword.Shadow) != blocker.HasKeyword(Keyword.Shadow)) return "Creatures with shadow only fight among themselves.";
            if (attacker.HasKeyword(Keyword.Horsemanship) && !blocker.HasKeyword(Keyword.Horsemanship)) return $"{attacker.Name} has horsemanship.";
            if (attacker.HasKeyword(Keyword.Skulk) && blocker.Power > attacker.Power) return $"{attacker.Name} has skulk.";

            var isArtifact = blocker.Effective.HasType("Artifact");
            if (attacker.HasKeyword(Keyword.Fear) && !isArtifact && !blocker.Effective.Colors.Contains(ManaType.B)) return $"{attacker.Name} has fear.";
            if (attacker.HasKeyword(Keyword.Intimidate) && !isArtifact && !blocker.Effective.Colors.Any(attacker.Effective.Colors.Contains))
            {
                return $"{attacker.Name} has intimidate.";
            }
            return null;
        }

        /// <summary>For "can't attack alone" and "can only attack alone".</summary>
        private static string FindLonely(GameState state, IReadOnlyList<int> attackers)
        {
            if (attackers.Count == 0) return null;
            var wrong = attackers.Select(state.GetCard).FirstOrDefault(c => c.HasKeyword(attackers.Count == 1 ? Keyword.CannotAttackAlone : Keyword.OnlyAttacksAlone));
            return wrong == null ? null : attackers.Count == 1 ? $"{wrong.Name} can't attack alone." : $"{wrong.Name} can only attack alone.";
        }

        private static string GetAttackError(GameState state, DeclareAttackers action)
        {
            if (HasDuplicates(action.Attacks.Select(a => a.AttackerId))) return "A creature can only attack once.";
            var error = action.Attacks.Select(a => GetAttackerError(state, action.PlayerId, a)).FirstOrDefault(e => e != null);
            if (error != null) return error;
            if (FindLonely(state, action.Attacks.Select(a => a.AttackerId).ToList()) is string lonely) return lonely;
            var most = GetCombatLimit(state, "attack");
            if (action.Attacks.Count > most) return $"No more than {most} creature(s) can attack.";

            foreach (var group in action.Attacks.Where(a => a.Target.PlayerId != null).GroupBy(a => state.GetPlayer(a.Target.PlayerId.Value)))
            {
                var limit = state.FindRules(RuleType.AttackLimit, group.Key).Where(r => r.Ability.Rule.Cards == null).Select(r => r.Ability.Rule.Number).DefaultIfEmpty(int.MaxValue).Min();
                if (group.Count() > limit) return $"Only {Wording.Count(limit, "creature")} can attack {group.Key.Name}.";
            }
            foreach (var group in action.Attacks.Where(a => a.Target.CardId != null).GroupBy(a => state.GetCard(a.Target.CardId.Value)))
            {
                var limit = state.FindRules(RuleType.AttackBan).Where(r => r.Ability.Rule.Number > 0 && r.Fits(r.Ability.Rule.OtherCards, group.Key)).Select(r => r.Ability.Rule.Number).DefaultIfEmpty(int.MaxValue).Min();
                if (group.Count() > limit) return $"Only {Wording.Count(limit, "creature")} can attack {group.Key.Name}.";
            }
            var tax = GetAttackTax(state, action.Attacks);
            if (tax != null && CreateAttackPayment(state, action, tax).FindProblem() != null) return $"You cannot pay {tax.Text} for these attacks.";

            var forced = GetForcedAttackers(state, action.PlayerId, action.Attacks.Count > 0).Select(c => c.InstanceId).ToList();
            var missing = forced.Except(action.Attacks.Select(a => a.AttackerId)).ToList();
            // When no more creatures can attack, it is enough that all of them have to.
            return missing.Count == 0 || (action.Attacks.Count == most && action.Attacks.All(a => forced.Contains(a.AttackerId))) ? null : $"{state.GetCard(missing[0]).Name} has to attack.";
        }

        /// <summary>For "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you." Null when nothing has to be paid.</summary>
        public static Cost GetAttackTax(GameState state, IEnumerable<AttackDeclaration> attacks)
        {
            var (generic, symbols, life) = (0, "", 0);
            var rules = state.FindRules(RuleType.AttackTax).ToList();
            foreach (var attack in rules.Count == 0 ? Array.Empty<AttackDeclaration>() : attacks)
            {
                if (!(GetDefendingPlayer(state, attack.Target) is int defender)) continue;
                foreach (var rule in rules.Where(r => r.IsAbout(state.GetPlayer(defender)) && !(r.Ability.Rule.OnlyToPlayers && attack.Target.PlayerId == null) && !(r.Ability.Rule.OnlyToPlaneswalkers && attack.Target.PlayerId != null) &&
                    (r.Ability.Rule.Cards == null || r.Fits(r.Ability.Rule.Cards, state.GetCard(attack.AttackerId))) &&
                    !(attack.Target.CardId is int id && state.GetCard(id).IsBattle)))
                {
                    if (rule.Ability.Rule.PaysLifeInstead) life += rule.Ability.Rule.Number;
                    else if (rule.Ability.Rule.ManaSymbol is string symbol) symbols += symbol;
                    else generic += Math.Max(0, rule.Ability.Rule.AmountFor?.Invoke(state.GetCard(attack.AttackerId)) ?? rule.Ability.Rule.Amount.Evaluate(new EffectContext(state, rule.Source, rule.ControllerId)));
                }
            }
            if (generic == 0 && symbols.Length == 0 && life == 0) return null;
            return new Cost { Mana = generic == 0 && symbols.Length == 0 ? null : ManaCost.Parse((generic > 0 ? $"{{{generic}}}" : "") + symbols), Life = life };
        }

        /// <summary>Attackers are tapped before the payment, so they cannot help with it.</summary>
        public static Announcement CreateAttackPayment(GameState state, DeclareAttackers action, Cost tax)
        {
            var attackers = action.Attacks.Select(a => state.GetCard(a.AttackerId)).ToList();
            var payment = Announcement.ForPayment(state, state.GetPlayer(action.PlayerId), attackers[0], tax, tapsForMana: true);
            payment.Reserved = attackers.Where(c => !c.HasKeyword(Keyword.Vigilance)).ToList();
            return payment;
        }

        /// <summary>For "Creatures can't block unless their controller pays {1} for each of those creatures." Null when nothing has to be paid.</summary>
        public static ManaCost GetBlockTax(GameState state, IEnumerable<BlockDeclaration> blocks)
        {
            var each = state.FindRules(RuleType.BlockTax).Sum(r => r.Ability.Rule.Number);
            var count = each == 0 ? 0 : blocks.Select(b => b.BlockerId).Distinct().Count();
            return count == 0 ? null : ManaCost.Parse($"{{{each * count}}}");
        }

        public static Announcement CreateBlockPayment(GameState state, DeclareBlockers action, ManaCost tax) =>
            Announcement.ForPayment(state, state.GetPlayer(action.PlayerId), state.GetCard(action.Blocks[0].BlockerId), new Cost { Mana = tax }, tapsForMana: true);

        /// <summary>Whether its {T} abilities have to wait for the next turn.</summary>
        public static bool IsHeldBySummoningSickness(GameState state, CardInstance card) => card.IsHeldBySummoningSickness &&
            !state.FindRules(RuleType.IgnoresSummoningSickness, state.GetPlayer(card.ControllerId)).Any(r => r.Fits(r.Ability.Rule.Cards, card));

        /// <summary>Whether something requires this creature itself to attack.</summary>
        internal static bool HasToAttack(CardInstance card) => FindAttackDuties(card).Count > 0;

        /// <summary>Creatures that attack each combat if able, and are able to. Nobody has to pay for that, and one that has to attack a certain player does not have to attack others.</summary>
        /// <param name="isAttacking">Whether any creature attacks, for "If a creature an opponent controls attacks, all creatures that opponent controls attack if able."</param>
        public static IEnumerable<CardInstance> GetForcedAttackers(GameState state, int playerId, bool isAttacking = false)
        {
            var isAll = isAttacking && state.FindRules(RuleType.AttacksTogether, state.GetPlayer(playerId)).Any();
            var targets = FindAttackTargets(state, playerId);
            bool CanAttackFor(CardInstance card, Func<GameTarget, bool> isWanted) => targets.Any(t => isWanted(t) && CanBeRequired(state, playerId, new AttackDeclaration(card.InstanceId, t)));
            var forced = state.GetPlayer(playerId).Battlefield.Where(card => FindAttackDuties(card, isAll) is var duties && duties.Count > 0 && CanAttackFor(card, t => duties.Any(d => d(t)))).ToList();
            // What a creature is not allowed to do counts more than what it has to do (508.1d).
            if (forced.Count > 1 && forced.Any(c => c.HasKeyword(Keyword.OnlyAttacksAlone))) forced.RemoveAll(c => c.HasKeyword(Keyword.OnlyAttacksAlone));
            if (forced.Count == 1 && forced[0].HasKeyword(Keyword.CannotAttackAlone) && !state.GetPlayer(playerId).Battlefield.Any(c => c != forced[0] && CanAttackFor(c, _ => true))) forced.Clear();
            return forced;
        }

        /// <summary>How much combat damage a creature deals: its power, or its toughness with cards such as Doran.</summary>
        public static int GetCombatDamage(GameState state, CardInstance creature) => creature.HasKeyword(Keyword.NoCombatDamage) ? 0 :
            creature.HasKeyword(Keyword.DamageByToughness) || state.FindRules(RuleType.DamageByToughness).Any(r => r.Fits(r.Ability.Rule.Cards, creature)) ? creature.Toughness : creature.Power;

        /// <summary>Whether the attacking player may have a blocked creature assign its combat damage as though it weren't blocked. (510.1c)</summary>
        internal static bool DamagesAsUnblocked(GameState state, AttackingCreature attack) => attack.IsBlocked && CanDamageTarget(state, attack) &&
            state.FindRules(RuleType.DamageAsUnblocked).Any(r => r.Fits(r.Ability.Rule.Cards, state.GetCard(attack.CardId)));

        internal static bool HasFirstStrike(CardInstance card) => card.HasKeyword(Keyword.FirstStrike) || card.HasKeyword(Keyword.DoubleStrike);

        /// <summary>Whether a creature in a fight deals its damage in the damage step that it is now.</summary>
        internal static bool DealsDamageNow(GameState state, CardInstance card) => state.Step == TurnStep.FirstStrikeDamage
            ? HasFirstStrike(card)
            : !state.Combat.FirstStrikers.Contains(card.InstanceId) || card.HasKeyword(Keyword.DoubleStrike);

        /// <summary>
        /// Whether damage of this attacker can go on to the player whose planeswalker it attacks (702.19c). Also when that planeswalker was
        /// removed from combat (702.19e).
        /// </summary>
        internal static bool TramplesOverPlaneswalker(GameState state, AttackingCreature attack) => attack.IsAtPlaneswalker &&
            state.GetCard(attack.CardId).HasKeyword(Keyword.TrampleOverPlaneswalkers) && !state.GetPlayer(attack.DefendingPlayerId).HasLost;

        /// <summary>
        /// For trample over planeswalkers: how much the planeswalker has to get before the rest may go to the player. Its loyalty, less what
        /// other attackers deal to it at the same time.
        /// </summary>
        internal static int GetDamageBeforePlayer(GameState state, AttackingCreature attack)
        {
            if (!CanDamageTarget(state, attack)) return 0;
            int FromOther(AttackingCreature other)
            {
                var attacker = state.GetCard(other.CardId);
                if (!DealsDamageNow(state, attacker)) return 0;
                if (other.Assignment == null && !other.IsBlocked) return other.Target != attack.Target || TramplesOverPlaneswalker(state, other) ? 0 : Math.Max(0, GetCombatDamage(state, attacker));
                if (other.Assignment == null && TramplesOverPlaneswalker(state, other)) return 0; // It counts this one.
                return (other.Assignment ?? LegalActionGenerator.GetDefaultAssignment(state, other)).Where(p => p.Target == attack.Target).Sum(p => p.Amount);
            }

            // Also from one that is blocked by the planeswalker, which is a creature then.
            var others = state.Combat.Attackers.Where(o => o != attack).Sum(FromOther);
            return Math.Max(0, state.GetCard(attack.Target.CardId.Value).GetCounters(CounterType.Loyalty) - others);
        }

        /// <summary>
        /// Whether there is anything to choose about the damage of an attacker. Not when one that tramples over planeswalkers has nothing left
        /// for the player, or when the planeswalker is gone and nothing blocks it.
        /// </summary>
        internal static bool CanDivideDamage(GameState state, AttackingCreature attack)
        {
            if (attack.BlockerIds.Count > 1 || DamagesAsUnblocked(state, attack)) return true;
            if (CombatDivision.IsShared(state, attack))
            {
                var (targets, damage) = (CombatDivision.FindLevels(state, attack).Select(l => l.Target).ToList(), GetCombatDamage(state, state.GetCard(attack.CardId)));
                return targets.Count(t => CombatDivision.CanBeLegal(state, attack, new[] { new DamageAssignment(t, 1) }, targets, damage - 1)) > 1;
            }
            var usual = LegalActionGenerator.GetDefaultAssignment(state, attack);
            if (TramplesOverPlaneswalker(state, attack)) return usual.Count(p => p.Amount > 0) > 1 && usual.Any(p => p.Target.PlayerId != null && p.Amount > 0);
            // With trample, the only blocker can get more than it needs. When it needs everything, there is nothing to choose.
            return attack.BlockerIds.Count == 1 && usual.Any(p => p.Target == attack.Target && p.Amount > 0);
        }

        /// <summary>
        /// Who can get damage of a creature that fights, and how much each needs before any may go to those on a higher level. The blockers are
        /// level 0, what is attacked level 1, and for trample over planeswalkers the player is level 2.
        /// </summary>
        internal static List<(GameTarget Target, int Needs, int Level)> GetDamageShares(GameState state, int creatureId)
        {
            var attack = state.Combat.Attackers.FirstOrDefault(a => a.CardId == creatureId);
            if (attack == null)
            {
                return state.Combat.FindBlockedBy(creatureId).Select(a => (GameTarget.Card(a.CardId), GetLethalDamage(state.GetCard(creatureId), state.GetCard(a.CardId)), 0)).ToList();
            }
            var before = TramplesOverPlaneswalker(state, attack) ? GetDamageBeforePlayer(state, attack) : 0;
            // A planeswalker that is a creature as well can block what attacks it. It needs the greater of both.
            return CombatDivision.FindLevels(state, attack)
                .Select(l => (l.Target, Math.Max(l.Level == 0 ? GetDamageBeforeTrample(state, attack, state.GetCard(l.Target.CardId.Value)) : 0, l.Target == attack.Target ? before : 0), l.Level)).ToList();
        }

        internal static string GetBlockError(GameState state, DeclareBlockers action)
        {
            if (GetBlockProblem(state, action) is string problem) return problem;
            var tax = GetBlockTax(state, action.Blocks);
            if (tax != null) return CreateBlockPayment(state, action, tax).FindProblem() != null ? $"You cannot pay {tax.Text} for these blocks." : null;
            var better = FindBetterBlocks(state, action.PlayerId, action.Blocks);
            if (better == null) return null;
            var missing = better.First(b => !action.Blocks.Any(o => o.BlockerId == b.BlockerId && o.AttackerId == b.AttackerId));
            return $"{state.GetCard(missing.BlockerId).Name} has to block {state.GetCard(missing.AttackerId).Name}.";
        }

        /// <summary>Adds the blocks that have to be made, such as those of a creature with Lure, and changes others for them.</summary>
        public static BlockDeclaration[] CompleteBlocks(GameState state, int playerId, IReadOnlyList<BlockDeclaration> blocks)
        {
            // Every round follows more of the requirements than the one before, so this comes to an end.
            while (FindBetterBlocks(state, playerId, blocks) is IReadOnlyList<BlockDeclaration> better) blocks = better;
            return blocks.ToArray();
        }

        /// <summary>
        /// Blocks that follow more requirements than these, or null when there are none. As many requirements as possible have to be
        /// followed, but no more than the restrictions allow (509.1c). It tries every creature with another attacker, and all of them
        /// together with one, which menace needs.
        /// </summary>
        private static IReadOnlyList<BlockDeclaration> FindBetterBlocks(GameState state, int playerId, IReadOnlyList<BlockDeclaration> blocks)
        {
            var attackers = state.Combat.Attackers.Where(a => a.DefendingPlayerId == playerId).Select(a => state.GetCard(a.CardId)).ToList();
            var wantAll = attackers.Where(c => c.HasKeyword(Keyword.MustBeBlockedByAll)).Select(c => c.InstanceId).ToList();
            var wantOne = attackers.Where(c => c.HasKeyword(Keyword.MustBeBlocked)).Select(c => c.InstanceId).ToList();
            var eager = state.GetPlayer(playerId).Battlefield.Where(c => c.IsCreature && c.HasKeyword(Keyword.MustBlock)).Select(c => c.InstanceId).ToList();
            // Creatures that have to block a certain attacker.
            var bound = new HashSet<(int BlockerId, int AttackerId)>(state.GetPlayer(playerId).Battlefield.Where(c => c.IsCreature)
                .SelectMany(c => attackers.Where(a => c.HasKeyword(Keyword.MustBlockCard + a.InstanceId)).Select(a => (c.InstanceId, a.InstanceId))));
            // Nobody has to pay for a block that would otherwise be required.
            var asked = state.Combat.RequiredBlocks;
            if (wantAll.Count + wantOne.Count + eager.Count + asked.Count + bound.Count == 0 || state.FindRules(RuleType.BlockTax).Any()) return null;

            int Count(IReadOnlyCollection<BlockDeclaration> tried) => tried.Count(b => wantAll.Contains(b.AttackerId)) + tried.Select(b => b.BlockerId).Distinct().Count(eager.Contains) +
                wantOne.Count(id => tried.Any(b => b.AttackerId == id)) + tried.Count(asked.Contains) + tried.Count(b => bound.Contains((b.BlockerId, b.AttackerId)));
            var possible = LegalActionGenerator.GetPossibleBlocks(state, playerId);
            var now = Count(blocks);

            // A creature that can block no more attackers gives up others, but the ones that it has to block last.
            List<BlockDeclaration> Add(IReadOnlyCollection<BlockDeclaration> chosen)
            {
                var attackerByBlocker = chosen.ToDictionary(b => b.BlockerId, b => b.AttackerId);
                var kept = blocks.GroupBy(b => b.BlockerId).SelectMany(own => !attackerByBlocker.TryGetValue(own.Key, out var added) ? own
                    : own.Where(b => b.AttackerId != added).OrderBy(b => wantAll.Contains(b.AttackerId) || wantOne.Contains(b.AttackerId) ? 0 : 1)
                        .Take(GetMostBlocks(state.GetCard(own.Key)) - 1));
                return kept.Concat(chosen).ToList();
            }

            bool IsBetter(List<BlockDeclaration> tried) => Count(tried) > now && GetBlockProblem(state, new DeclareBlockers(playerId, tried.ToArray())) == null;

            foreach (var block in possible)
            {
                var tried = Add(new[] { block });
                if (IsBetter(tried)) return tried;
            }
            foreach (var group in possible.GroupBy(b => b.AttackerId))
            {
                for (var count = 2; count <= group.Count(); count++)
                {
                    // Those that can still do it without giving up another block go first.
                    var tried = Add(group.OrderBy(b => blocks.Count(o => o.BlockerId == b.BlockerId) < GetMostBlocks(state.GetCard(b.BlockerId)) ? 0 : 1).Take(count).ToList());
                    if (IsBetter(tried)) return tried;
                }
            }
            return null;
        }

        /// <summary>How many attackers a creature can block at once. That is one, unless a card says otherwise.</summary>
        public static int GetMostBlocks(CardInstance creature)
        {
            if (creature.HasKeyword(Keyword.BlocksAnyNumber)) return int.MaxValue;
            return 1 + creature.Effective.Keywords.Where(k => k.StartsWith(Keyword.BlocksMore, StringComparison.Ordinal)).Sum(k => int.Parse(k.Substring(Keyword.BlocksMore.Length)));
        }

        private static string GetBlockProblem(GameState state, DeclareBlockers action)
        {
            foreach (var own in action.Blocks.GroupBy(b => b.BlockerId))
            {
                if (HasDuplicates(own.Select(b => b.AttackerId))) return "A creature can block the same attacker only once.";
                if (own.Count() == 1 || !state.TryGetCard(own.Key, out var blocker)) continue;
                var limit = GetMostBlocks(blocker);
                if (own.Count() > limit) return limit == 1 ? "A creature can only block one attacker." : $"{blocker.Name} can block no more than {limit} attackers.";
            }
            var error = action.Blocks.Select(b => GetBlockerError(state, action.PlayerId, b)).FirstOrDefault(e => e != null);
            if (error != null) return error;
            var most = GetCombatLimit(state, "block") - state.Combat.Attackers.SelectMany(a => a.BlockerIds).Distinct().Count();
            if (action.Blocks.Select(b => b.BlockerId).Distinct().Count() > most) return $"No more than {GetCombatLimit(state, "block")} creature(s) can block.";

            // "Each opponent can't block with more than one creature."
            var each = state.FindRules(RuleType.CombatLimit, state.GetPlayer(action.PlayerId)).Where(r => r.Ability.Rule.Keyword == "block each").Select(r => r.Ability.Rule.Number).DefaultIfEmpty(int.MaxValue).Min();
            if (action.Blocks.Select(b => b.BlockerId).Distinct().Count() > each) return $"You can block with no more than {each} creature(s).";

            if (action.Blocks.Count > 0 && action.Blocks.Select(b => b.BlockerId).Concat(state.Combat.Attackers.SelectMany(a => a.BlockerIds)).Distinct().Count() == 1 &&
                state.GetCard(action.Blocks[0].BlockerId) is CardInstance lonely && lonely.HasKeyword(Keyword.CannotBlockAlone)) return $"{lonely.Name} can't block alone.";

            foreach (var group in action.Blocks.GroupBy(b => b.AttackerId))
            {
                var attacker = state.GetCard(group.Key);
                if (attacker.HasKeyword(Keyword.NeedsThreeBlockers) && group.Count() < 3) return $"It takes three or more creatures to block {attacker.Name}.";
                if (attacker.HasKeyword(Keyword.NeedsAllBlockers) && group.Select(b => b.BlockerId).Distinct().Count() < state.GetPlayer(action.PlayerId).Battlefield.Count(o => o.IsCreature)) return $"{attacker.Name} can only be blocked by all of your creatures together.";
                if (attacker.HasKeyword(Keyword.OnlyOneBlocker) && group.Count() > 1) return $"{attacker.Name} can't be blocked by more than one creature.";
            }
            var menace = action.Blocks.GroupBy(b => b.AttackerId).Where(g => g.Count() == 1)
                .Select(g => state.GetCard(g.Key)).FirstOrDefault(c => c.HasKeyword(Keyword.Menace));
            return menace == null ? null : $"{menace.Name} has menace, so it takes two or more creatures to block it.";
        }

        /// <summary>
        /// A player may divide the damage of a creature among those it fights in any way. Only trample is stricter:
        /// every blocker has to get lethal damage before the rest may go to whatever is being attacked.
        /// </summary>
        private static string GetAssignmentError(GameState state, AssignDamage action)
        {
            if (action.CreatureId != state.AssigningCardId) return "That creature's damage is not being assigned.";
            if (action.Parts.Count == 0) return null; // The game asks for each of them.
            var attacker = state.GetCard(action.CreatureId);
            var attack = state.Combat.Attackers.FirstOrDefault(a => a.CardId == action.CreatureId);
            if (action.Parts.Any(p => p.Amount < 0) || action.Parts.Sum(p => p.Amount) != GetCombatDamage(state, attacker)) return $"Assign exactly {GetCombatDamage(state, attacker)} damage.";
            if (action.Parts.GroupBy(p => p.Target).Any(g => g.Count() > 1)) return "Name each creature once.";

            if (attack == null)
            {
                var blocked = state.Combat.FindBlockedBy(action.CreatureId).Select(a => GameTarget.Card(a.CardId)).ToList();
                return action.Parts.All(p => blocked.Contains(p.Target) || p.Amount == 0) ? null : "Damage can only go to creatures that it blocks.";
            }
            var blockers = attack.BlockerIds.Select(GameTarget.Card).ToList();
            int For(GameTarget target) => action.Parts.Where(p => p.Target == target).Sum(p => p.Amount);
            var beyond = action.Parts.Where(p => !blockers.Contains(p.Target) && p.Amount > 0).ToList();
            var isLegal = CombatDivision.CanBeLegal(state, attack, action.Parts, Array.Empty<GameTarget>(), 0);
            if (beyond.Count == 0) return isLegal ? null : "Damage of another attacker goes on past one of these creatures, so it needs lethal damage.";
            // As though it weren't blocked: then everything goes to what it attacks.
            var isUnblocked = DamagesAsUnblocked(state, attack) && blockers.All(b => For(b) == 0);
            var isOverPlaneswalker = TramplesOverPlaneswalker(state, attack);
            var player = GameTarget.Player(attack.DefendingPlayerId);
            if (beyond.Any(p => !(p.Target == attack.Target && CanDamageTarget(state, attack)) && !(p.Target == player && isOverPlaneswalker)) ||
                !(isUnblocked || !attack.IsBlocked || attacker.HasKeyword(Keyword.Trample) || isOverPlaneswalker))
            {
                return "Damage can only go to creatures that block this attacker.";
            }
            if (isLegal) return null;
            var hasEnough = isUnblocked || blockers.All(b => For(b) >= GetDamageBeforeTrample(state, attack, state.GetCard(b.CardId.Value)));
            return hasEnough && isOverPlaneswalker && For(player) > 0 && For(attack.Target) < GetDamageBeforePlayer(state, attack)
                ? $"{state.GetCard(attack.Target.CardId.Value).Name} needs {GetDamageBeforePlayer(state, attack)} damage before the rest can go to its controller."
                : "Every blocker needs lethal damage before the rest can trample over.";
        }

        /// <summary>For "no more than one creature can attack each combat".</summary>
        public static int GetCombatLimit(GameState state, string what) =>
            state.FindRules(RuleType.CombatLimit).Where(r => r.Ability.Rule.Keyword == what).Select(r => r.Ability.Rule.Number).DefaultIfEmpty(int.MaxValue).Min();

        /// <summary>How much damage from this source kills a creature, given the damage it already has.</summary>
        public static int GetLethalDamage(CardInstance source, CardInstance creature)
        {
            var left = Math.Max(0, GetDamageToDie(creature) - creature.DamageMarked);
            return source.HasKeyword(Keyword.Deathtouch) ? Math.Min(1, left) : left;
        }

        /// <summary>
        /// How much damage of an attacker a creature that blocks it needs before the rest may trample over. What other attackers deal to it in
        /// the same step counts too (702.19b), as far as that is certain by now.
        /// </summary>
        internal static int GetDamageBeforeTrample(GameState state, AttackingCreature attack, CardInstance blocker)
        {
            var others = state.Combat.Attackers.Where(o => o != attack && o.BlockerIds.Contains(blocker.InstanceId))
                .Select(o => (Attacker: state.GetCard(o.CardId), Amount: GetCertainDamage(state, o, blocker))).Where(o => o.Amount > 0).ToList();
            if (others.Any(o => o.Attacker.HasKeyword(Keyword.Deathtouch))) return 0;
            var left = Math.Max(0, GetDamageToDie(blocker) - blocker.DamageMarked - others.Sum(o => o.Amount));
            return state.GetCard(attack.CardId).HasKeyword(Keyword.Deathtouch) ? Math.Min(1, left) : left;
        }

        private static int GetCertainDamage(GameState state, AttackingCreature attack, CardInstance blocker)
        {
            var attacker = state.GetCard(attack.CardId);
            if (!DealsDamageNow(state, attacker)) return 0;
            if (attack.Assignment != null) return attack.Assignment.Where(p => p.Target == GameTarget.Card(blocker.InstanceId)).Sum(p => p.Amount);
            // All of it, when it can go nowhere else.
            return attack.BlockerIds.Count == 1 && !CanGoBeyondBlockers(state, attack) ? GetCombatDamage(state, attacker) : 0;
        }

        /// <summary>Whether some of an attacker's damage may go to what it attacks although it is blocked.</summary>
        internal static bool CanGoBeyondBlockers(GameState state, AttackingCreature attack) =>
            state.GetCard(attack.CardId).HasKeyword(Keyword.Trample) || TramplesOverPlaneswalker(state, attack) || DamagesAsUnblocked(state, attack);

        /// <summary>How much marked damage is lethal: as much as the toughness, unless a card says otherwise.</summary>
        internal static int GetDamageToDie(CardInstance creature) =>
            creature.Game.FindRules(RuleType.LethalByPower).Any(r => r.Fits(r.Ability.Rule.Cards, creature)) ? Math.Max(0, creature.Power) : creature.Toughness;

        // ---------------------------------------------------------------- Playing cards and using abilities

        private static string GetChoiceError(GameState state, ResolveChoice action)
        {
            if (action.ChoiceId != state.PendingChoice.Id) return "That question has already been answered.";
            return action.OptionIndex >= 0 && action.OptionIndex < state.PendingChoice.Options.Count
                ? null
                : "There is no such option.";
        }

        private static string GetPlayLandError(GameState state, PlayerState player, PlayLand action)
        {
            if (!state.TryGetCard(action.CardId, out var card) || !((card.Zone == ZoneType.Hand && card.OwnerId == player.PlayerId) ||
                FindPermissions(state, player, card, card.GetFace(card.PlayableFaces.Contains(action.FaceIndex) ? action.FaceIndex : 0)).Any(p => p.ForLands)))
            {
                return "That card is not in your hand.";
            }
            if (!card.PlayableFaces.Contains(action.FaceIndex) || !card.GetFace(action.FaceIndex).IsLand) return "That is not a land.";
            if (state.FindRules(RuleType.CannotPlayLands, player).Select(r => r.Source).FirstOrDefault() is CardInstance ban) return $"You can't play lands because of {ban.Name}.";
            if (!IsSorceryTime(state, player)) return "Lands can only be played in your main phase while the stack is empty.";
            return player.LandPlaysRemaining > 0 ? null : "You have already played a land this turn.";
        }

        private static string GetTapForManaError(GameState state, PlayerState player, TapForMana action)
        {
            if (!state.TryGetCard(action.CardId, out var card) || (card.Zone != ZoneType.Battlefield && card.Zone != ZoneType.Hand && !card.IsEmblem) ||
                card.ControllerId != player.PlayerId)
            {
                return "You do not control that permanent.";
            }
            var options = card.Effective.ManaOptions;
            return action.OptionIndex >= 0 && action.OptionIndex < options.Count
                ? GetManaError(state, player, card, options[action.OptionIndex])
                : $"{card.Name} has no such mana ability.";
        }

        /// <summary>Why a mana ability cannot be used now, or null when it can.</summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who would use it.</param>
        /// <param name="card">The permanent.</param>
        /// <param name="option">The mana ability.</param>
        /// <param name="ignoresMana">True to leave out whether the mana that the ability itself costs is there.</param>
        public static string GetManaError(GameState state, PlayerState player, CardInstance card, ManaOption option, bool ignoresMana = false)
        {
            if (card.Zone != option.Zone && !(card.IsEmblem && option.Zone == ZoneType.Battlefield)) return $"{card.Name} cannot be used for mana from there.";
            if (option.TapsSource)
            {
                if (card.IsTapped) return $"{card.Name} is already tapped.";
                if (IsHeldBySummoningSickness(state, card)) return $"{card.Name} has summoning sickness.";
            }
            if (state.FindRules(RuleType.CannotActivate, player).Any(r => !r.Ability.Rule.AllowsMana && !r.Ability.Rule.OnlyLoyalty && r.Fits(r.Ability.Rule.Cards, card))) return $"Abilities of {card.Name} can't be activated.";
            if (option.NeedsCommanderColor && !player.CommanderColorIdentity.Contains(option.Produces[0].ToString()))
            {
                return "That color is not in your commander's color identity.";
            }
            if (option.NeedsOpponentLandColor && !CanLandsProduce(state, state.LivingPlayers.Where(p => p != player), option.Produces[0]))
            {
                return "No land of an opponent could produce that color.";
            }
            if (option.NeedsOwnLandColor && !CanLandsProduce(state, new[] { player }, option.Produces[0], land => option.OwnLands?.Matches(land, new EffectContext(state, card, player.PlayerId)) != false)) return "None of your lands could produce that mana.";
            if (option.Extra != null && Announcement.ForMana(state, player, card, option).FindCostProblem() is string problem) return problem;
            if (!player.CanPayLife(option.LifeCost)) return "You do not have enough life.";
            if (option.LifeCost > 0 && !card.IsEmblem && state.FindRules(RuleType.CannotPayWith).Any()) return "You cannot pay life now.";
            if (option.SacrificesSource && (card.HasKeyword(Keyword.CannotBeSacrificed) || IsBarredAsCost(state, card))) return $"{card.Name} can't be sacrificed for that.";
            if (option.Sacrifice != null && !GetSacrificesForMana(state, player, card, option).Any()) return "There is nothing you could sacrifice.";
            var context = new EffectContext(state, card, player.PlayerId);
            if (option.Condition?.IsMet(context) == false) return $"{card.Name} can only be tapped for that with {option.Condition.Text}.";
            if (option.OnceFor != null && card.WasUsedThisTurn(option.OnceFor)) return $"{card.Name} can only be used for that once each turn.";
            // How much a sacrifice brings is only known once it has been made.
            if (option.Sacrifice == null && option.CountOf?.Evaluate(context) <= 0) return $"{card.Name} would not produce any mana.";
            return option.Cost == null || ignoresMana || option.Cost.TryPay(player.ManaPool, new PaymentTerms { Purpose = ManaPurpose.Activate(card) }, out _)
                ? null
                : "You cannot pay for that ability.";
        }

        public static IEnumerable<CardInstance> GetSacrificesForMana(GameState state, PlayerState player, CardInstance card, ManaOption option)
        {
            var context = new EffectContext(state, card, player.PlayerId);
            return player.Battlefield.Where(c => option.Sacrifice.Matches(c, context) && !c.HasKeyword(Keyword.CannotBeSacrificed) && !IsBarredAsCost(state, c) &&
                (!option.IsOfSacrificed || (option.Produces.Count > 0 ? CouldProduce(state, c, option.Produces[0]) : !AllTypes.Any(type => CouldProduce(state, c, type)))));
        }

        /// <summary>"Players can't pay life or sacrifice creatures to cast spells or activate abilities."</summary>
        internal static bool IsBarredAsCost(GameState state, CardInstance card) => state.FindRules(RuleType.CannotPayWith).Any(r => r.Fits(r.Ability.Rule.Cards, card));

        /// <summary>
        /// Two such cards that look at each other produce nothing, so they are left out. Whether the land could be used now
        /// does not matter, but what its ability looks for does.
        /// </summary>
        private static bool CanLandsProduce(GameState state, IEnumerable<PlayerState> players, ManaType color, Func<CardInstance, bool> isWanted = null) =>
            players.Any(p => p.Battlefield.Where(c => c.Effective.HasType("Land") && isWanted?.Invoke(c) != false).Any(land => CouldProduce(state, land, color)));

        private static readonly ManaType[] AllTypes = { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G, ManaType.C };

        /// <summary>
        /// Whether a mana ability of this land would make such mana if it happened now, whatever it costs and whether or not it could be used (106.7).
        /// An ability that would make none now, such as "for each creature you control" without any, does not count.
        /// </summary>
        private static bool CouldProduce(GameState state, CardInstance land, ManaType type)
        {
            var controller = state.GetPlayer(land.ControllerId);
            // "If a land is tapped for mana, it produces {B} instead" counts, too, but there is seldom such a card.
            var isChanged = state.FindRules(RuleType.LandsProduceOnly).Any();
            return land.Effective.ManaOptions.Any(option =>
            {
                if (option.NeedsOpponentLandColor || option.NeedsOwnLandColor) return false;
                var context = new EffectContext(state, land, land.ControllerId);
                if (option.IsColorCondition && !option.Condition.IsMet(context)) return false;
                if (option.NeedsCommanderColor && !controller.CommanderColorIdentity.Contains(option.Produces[0].ToString())) return false;
                bool IsMade(ManaType one) => option.AnyCombinationOf?.Contains(one) ?? (option.ProducesNow?.Invoke(context) ?? option.Produces).Contains(one);
                if (!isChanged && !IsMade(type)) return false;
                var mana = ManaPlanner.FindOwnMana(state, controller, land, option);
                if (!isChanged) return mana.Count > 0;
                if (option.AnyCombinationOf != null) mana = mana.Select(u => u.As(option.AnyCombinationOf.Contains(type) ? type : option.AnyCombinationOf[0])).ToList();
                return ManaPlanner.FindChanges(state, controller, land, option).Apply(mana).Own.Any(u => u.Type == type);
            });
        }

        private static string GetCastError(GameState state, PlayerState player, CastSpell action)
        {
            if (!state.TryGetCard(action.CardId, out var card)) return "That card is gone.";
            if (!card.PlayableFaces.Contains(action.FaceIndex)) return "That side of the card cannot be cast.";
            if (action.FaceIndex == card.Definition.CardFaces.Length && action.FaceIndex > 0 && (card.Zone != ZoneType.Hand || card.OwnerId != player.PlayerId)) return "Only cards in your hand can be fused.";

            var face = card.GetFace(action.FaceIndex);
            if (!IsCastableByItself(player, card) && !HasGivenFlashback(state, player, card) && !FindPermissions(state, player, card, face).Any(p => p.ForSpells))
            {
                return "You can only cast cards from your hand and your commanders from the command zone, and cards with flashback from your graveyard.";
            }
            if (face.IsLand) return "Lands are played, not cast.";
            if (FindCastingBan(state, player, card, action.FaceIndex) is string ban) return ban;
            if (!IsTimeToCast(state, player, card, action.FaceIndex) && !face.Behavior.CastingOptions.Any(o => o.IsAnyTime) && !FindPermissions(state, player, card, face).Any(p => p.ForSpells && p.IsAnyTime) && !FindGivenOptions(state, player, card, face).Any(o => o.IsAnyTime))
            {
                return $"{face.Name} can only be cast in your main phase while the stack is empty.";
            }

            if (face.IsLegendary && !face.IsPermanent && !player.Battlefield.Any(c => c.Effective.HasType("Legendary") && (c.IsCreature || c.IsPlaneswalker)))
            {
                return $"{face.Name} can only be cast while you control a legendary creature or planeswalker.";
            }

            string firstProblem = null;
            foreach (var spell in GetWaysToCast(state, player, card, action))
            {
                var problem = spell.FindProblem() ?? GetGivenChoicesError(spell, action.Targets, action.Modes, action.X, action.PhyrexianPaidWithLife);
                if (problem == null) return null;
                firstProblem = firstProblem ?? problem;
            }
            return firstProblem ?? $"{face.Name} cannot be cast this way.";
        }

        /// <summary>The usual places to cast a card from.</summary>
        private static bool IsCastableByItself(PlayerState player, CardInstance card) => card.OwnerId == player.PlayerId &&
            (card.Zone == ZoneType.Hand || (card.Zone == ZoneType.Command && card.IsCommander) || (card.Zone == ZoneType.Exile && (card.IsOnAdventure || card.IsCastableFromExile)) ||
             (card.Zone == ZoneType.Graveyard && card.HasFlashback));

        /// <summary>For cards in a graveyard that something else gives a way to be cast from there.</summary>
        internal static bool HasGivenFlashback(GameState state, PlayerState player, CardInstance card) => card.Zone == ZoneType.Graveyard && card.OwnerId == player.PlayerId &&
            card.PlayableFaces.Any(i => FindGivenOptions(state, player, card, card.GetFace(i)).Any(o => o.IsFromGraveyard));

        private static bool FitsSpell(GameState state, PlayerState player, ActiveStatic rule, CardInstance card, int faceIndex, int? manaValueWithX = null) =>
            rule.Ability.Rule.Cards?.MatchesSpell(card, faceIndex, new EffectContext(state, rule.Source, player.PlayerId), manaValueWithX) != false;

        /// <summary>The mana values that a spell with {X} can have, up to an X that says enough about all of them. Only one for any other spell.</summary>
        private static IEnumerable<int> FindPossibleValues(CardCharacteristics face) =>
            Enumerable.Range(0, face.ManaCost?.XCount > 0 ? 21 : 1).Select(x => (face.ManaCost?.ManaValue ?? 0) + x * (face.ManaCost?.XCount ?? 0));

        /// <summary>The card that forbids to cast this, for a spell with {X} once X has been chosen. Without that, only what forbids it for every X counts.</summary>
        internal static CardInstance FindForbidding(GameState state, PlayerState player, CardInstance card, int faceIndex, int? manaValueWithX = null)
        {
            var hasOpenX = manaValueWithX == null && card.GetFace(faceIndex).ManaCost?.XCount > 0;
            foreach (var rule in state.FindRules(RuleType.CannotCast, player))
            {
                var change = rule.Ability.Rule;
                if (change.Zone != null && change.Zone == card.Zone) continue;
                if (change.NotFrom != null && !change.NotFrom.Contains(card.Zone)) continue;
                if (hasOpenX ? FindPossibleValues(card.GetFace(faceIndex)).All(v => FitsSpell(state, player, rule, card, faceIndex, v)) : FitsSpell(state, player, rule, card, faceIndex, manaValueWithX)) return rule.Source;
            }
            return null;
        }

        /// <summary>For "can't cast spells", whichever way a spell would be cast.</summary>
        public static string FindCastingBan(GameState state, PlayerState player, CardInstance card, int faceIndex)
        {
            if (IsFrozen(state)) return SplitSecondError;
            var face = card.GetFace(faceIndex);
            if (face.Behavior.CastOnlyIf?.IsMet(new EffectContext(state, card, player.PlayerId)) == false) return $"{face.Name} can be cast only if {face.Behavior.CastOnlyIf.Text}.";
            if (FindForbidding(state, player, card, faceIndex) is CardInstance forbidding) return $"You can't cast that because of {forbidding.Name}.";
            if (!IsSorceryTime(state, player))
            {
                foreach (var timing in state.FindRules(RuleType.OnlySorceryTiming, player)) return $"You can cast spells only when you could cast a sorcery because of {timing.Source.Name}.";
            }
            if (state.ActivePlayerId != player.PlayerId)
            {
                foreach (var own in state.FindRules(RuleType.OnlyOwnTurn, player)) return $"You can cast spells only during your own turn because of {own.Source.Name}.";
            }
            foreach (var rule in state.FindRules(RuleType.SpellLimit, player).Where(r => FitsSpell(state, player, r, card, faceIndex)))
            {
                var context = new EffectContext(state, rule.Source, player.PlayerId);
                var count = state.History.Count(e => e.Type == TriggerType.CastSpell && e.PlayerId == player.PlayerId && rule.Ability.Rule.Cards?.MatchesSnapshot(e.Snapshot, context) != false);
                if (count >= rule.Ability.Rule.Number) return $"You can't cast more spells this turn because of {rule.Source.Name}.";
            }
            return null;
        }

        /// <summary>What lets a player play a card from an unusual place, or in an unusual way.</summary>
        public static IEnumerable<PlayPermission> FindPermissions(GameState state, PlayerState player, CardInstance card, CardCharacteristics face)
        {
            var own = state.PlayPermissions.Where(p => p.PlayerId == player.PlayerId && p.IsFor(card) && state.TurnNumber >= p.FirstTurn && !(p.OnlyType != null && !face.HasType(p.OnlyType)) && !(p.IsSorcerySpeed && !IsSorceryTime(state, player))).ToList();
            foreach (var permission in own) yield return permission;
            if ((card.Zone != ZoneType.Hand && card.Zone != ZoneType.Graveyard && card.Zone != ZoneType.Library && card.Zone != ZoneType.Exile && !(card.Zone == ZoneType.Command && card.IsCommander))) yield break;
            if (face.IsLand && card.Zone == ZoneType.Graveyard && card.OwnerId == player.PlayerId && face.Behavior.PlaysFromGraveyardIf?.IsMet(new EffectContext(state, card, player.PlayerId)) == true)
            {
                yield return new PlayPermission { PlayerId = player.PlayerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = true };
            }
            var rules = state.FindRules(RuleType.PlayFromZone, player).Where(r => IsAllowedBy(state, player, r, card, face)).ToList();
            foreach (var active in rules.Where(r => !r.Ability.Rule.OnlyIfCastable)) yield return PermitBy(player, active, card);
            if (face.IsLand || !rules.Any(r => r.Ability.Rule.OnlyIfCastable)) yield break;

            // Another cost for what can be cast from there anyway. Only one such cost can be paid, so not for what already has one.
            bool IsUsual(PlayPermission p) => p.ForSpells && !p.IsFree && !p.PaysLifeInstead && p.InsteadOfMana == null;
            var usual = own.Where(IsUsual).Concat(rules.Where(r => !r.Ability.Rule.OnlyIfCastable).Select(r => PermitBy(player, r, card)).Where(IsUsual)).ToList();
            if (IsCastableByItself(player, card)) usual.Add(null);
            foreach (var active in rules.Where(r => r.Ability.Rule.OnlyIfCastable))
            {
                foreach (var from in usual.GroupBy(p => p?.Extra?.Text ?? "").Select(g => g.First()))
                {
                    var free = PermitBy(player, active, card);
                    (free.ExilesAfterwards, free.Extra, free.Gift) = (from?.ExilesAfterwards == true, from?.Extra, from?.Gift);
                    free.AlsoUses = from;
                    yield return free;
                }
            }
        }

        private static bool IsAllowedBy(GameState state, PlayerState player, ActiveStatic active, CardInstance card, CardCharacteristics face)
        {
            var rule = active.Ability.Rule;
            if (rule.Zone != card.Zone || (card.OwnerId != player.PlayerId && !rule.OfAnyOwner && !rule.OnlyExiledWithIt) || (rule.Zone == ZoneType.Library && state.GetPlayer(rule.ZoneOf ?? player.PlayerId).Library.FirstOrDefault() != card)) return false;
            if (rule.ZoneOf != null && card.OwnerId != rule.ZoneOf) return false;
            if (rule.OnlyExiledWithIt && !OracleParser.FindExiledWith(state, active.Source).Contains(card)) return false;
            if (rule.OnlyOwnCards && card.OwnerId != player.PlayerId) return false;
            if (face.IsLand ? !rule.ForLands : !rule.ForSpells) return false;
            if (rule.OnlyInOwnTurn && state.ActivePlayerId != player.PlayerId) return false;
            if (rule.IsOncePerTurn && active.Source.WasUsedThisTurn(rule.SharedLimit ?? rule)) return false;
            if (rule.SharedLimit is PlayLimit limit && limit.Left < 1) return false;
            if (rule.Cards == null) return true;
            var index = card.PlayableFaces.FirstOrDefault(i => card.GetFace(i) == face);
            return face.ManaCost?.XCount > 0 ? FindPossibleValues(face).Any(v => FitsSpell(state, player, active, card, index, v)) : FitsSpell(state, player, active, card, index);
        }

        private static PlayPermission PermitBy(PlayerState player, ActiveStatic active, CardInstance card)
        {
            var rule = active.Ability.Rule;
            return new PlayPermission
            {
                PlayerId = player.PlayerId,
                CardId = card.InstanceId,
                ZoneChanges = card.ZoneChangeCount,
                ForLands = rule.ForLands,
                ForSpells = rule.ForSpells,
                PaysLifeInstead = rule.PaysLifeInstead,
                IsFree = rule.IsFree,
                IsAnyTime = rule.IsAnyTime,
                InsteadOfMana = rule.InsteadOfMana,
                ExilesAfterwards = rule.ExilesAfterwards,
                Spends = rule.Spends,
                Gift = rule.Gift,
                Extra = rule.Extra,
                OnceFrom = rule.IsOncePerTurn ? active.Source : null,
                As = rule.IsOneOfEachType ? rule.Cards.Text : null,
                From = active.Source.Name,
                WhenPlayed = rule.WhenPlayed == null ? ((TriggeredAbility, CardInstance, int)?)null : (rule.WhenPlayed, active.Source, active.ControllerId),
                OnceKey = rule.SharedLimit ?? rule,
                AllowsManaValue = rule.Cards == null ? null : (faceIndex, value) => FitsSpell(player.Game, player, active, card, faceIndex, value)
            };
        }

        /// <summary>The ways to cast a spell that its text and the action allow. Not all of them have to be affordable.</summary>
        public static IEnumerable<Announcement> GetWaysToCast(GameState state, PlayerState player, CardInstance card, CastSpell action)
        {
            var face = card.GetFace(action.FaceIndex);
            var ways = new List<Announcement>();
            var isTime = IsTimeToCast(state, player, card, action.FaceIndex);
            if (IsCastableByItself(player, card) || HasGivenFlashback(state, player, card))
            {
                ways.AddRange(FindOptions(state, player, card, face, card.Zone == ZoneType.Graveyard)
                    .Where(o => isTime || o?.IsAnyTime == true).Where(o => action.Option == null || action.Option == (o?.Name ?? CastSpell.Normally))
                    .Select(o => Announcement.ForSpell(state, player, card, action.FaceIndex, o, action.TapsForMana)));
            }
            foreach (var permission in FindPermissions(state, player, card, face).Where(p => p.ForSpells))
            {
                ways.AddRange(GetWaysToCast(state, player, card, action.FaceIndex, permission, action.TapsForMana)
                    .Where(w => isTime || permission.IsAnyTime || w.Option?.IsAnyTime == true)
                    .Where(w => action.Option == null || action.Option == (permission.Name ?? w.Option?.Name ?? CastSpell.Normally)));
            }
            return ways;
        }

        /// <summary>
        /// The ways to cast a spell with a permission. Only one alternative cost can be paid, so a permission that is one
        /// itself only goes together with extra costs such as kicker.
        /// </summary>
        public static IEnumerable<Announcement> GetWaysToCast(GameState state, PlayerState player, CardInstance card, int faceIndex, PlayPermission permission, bool tapsForMana)
        {
            var isAlternative = permission.IsFree || permission.InsteadOfMana != null || permission.PaysLifeInstead;
            return FindOptions(state, player, card, card.GetFace(faceIndex), false).Where(o => !isAlternative || o == null || (o.InsteadOfMana == null && !o.IsWithoutMana))
                .Select(o => Announcement.ForSpell(state, player, card, faceIndex, o, tapsForMana, permission));
        }

        /// <summary>
        /// Splice: cards from the hand add their text to a spell, for a price, and stay in the hand. No more than three are
        /// offered, because each set of them is a way of its own to cast the spell.
        /// </summary>
        private static IEnumerable<CastingOption> FindSplices(PlayerState player, CardInstance card, CardCharacteristics face)
        {
            // The parts happen one after the other, so all modes of both have to be the kind that is not chosen.
            bool IsPlain(SpellAbility spell) => spell != null && spell.MinimumModes == spell.Modes.Count;
            if (!IsPlain(face.Behavior.Spell)) return Enumerable.Empty<CastingOption>();
            var usable = player.Hand.Where(c => c != card && c.Face.Behavior.Splice is (string onto, ManaCost _) && face.HasType(onto) && IsPlain(c.Face.Behavior.Spell)).Take(3).ToList();
            return Enumerable.Range(1, (1 << usable.Count) - 1).Select(set => usable.Where((_, i) => (set & (1 << i)) != 0).ToList()).Select(added =>
            {
                var spells = new[] { face.Behavior.Spell }.Concat(added.Select(c => c.Face.Behavior.Spell)).ToList();
                var modes = spells.SelectMany(s => s.Modes).ToArray();
                return new CastingOption("Splice " + string.Join(" and ", added.Select(c => c.Name)))
                {
                    Extra = new Cost { Mana = added.Select(c => c.Face.Behavior.Splice.Value.Cost).Aggregate((sum, one) => sum.Plus(one)) },
                    Ability = new SpellAbility(string.Join("\n", spells.Select(s => s.Text)), modes) { MinimumModes = modes.Length, MaximumModes = modes.Length }
                };
            });
        }

        /// <summary>"Each instant and sorcery spell you cast has casualty 1." The permanent that says so copies the spell.</summary>
        private static IEnumerable<CastingOption> FindGivenCasualty(GameState state, PlayerState player, CardInstance card, CardCharacteristics face)
        {
            var index = card.GetFace(0) == face ? 0 : 1;
            var given = state.FindRules(RuleType.SpellsHaveKeyword, player).Where(r => r.Ability.Rule.Keyword == "Casualty" && FitsSpell(state, player, r, card, index)).Select(r => r.Ability.Rule.Number).ToList();
            if (given.Count == 0) yield break;
            var power = given.Min();
            yield return new CastingOption(OracleParser.GivenCasualtyName)
            {
                Extra = new Cost { SacrificeCount = 1, Sacrifice = new CardFilter($"creature with power {power} or greater", "Creature") { Where = (c, _) => c.Power >= power } }
            };
        }

        /// <summary>"Each Sliver spell you cast has replicate": ways to cast a card that something else gives to it.</summary>
        internal static IEnumerable<CastingOption> FindGivenOptions(GameState state, PlayerState player, CardInstance card, CardCharacteristics face)
        {
            if (face.IsLand) return Enumerable.Empty<CastingOption>();
            var index = card.PlayableFaces.FirstOrDefault(i => card.GetFace(i) == face);
            var options = state.FindRules(RuleType.SpellsHaveAbilities, player).Where(r => (r.Ability.Rule.Zone ?? card.Zone) == card.Zone && FitsSpell(state, player, r, card, index))
                .Select(r => r.Ability.Rule.Gives(card)).Where(given => given != null).SelectMany(given => given.CastingOptions);
            if (card.Zone != ZoneType.Graveyard) return options;
            var usable = state.FindRules(RuleType.GraveyardSpellsUse, player).Where(r => FitsSpell(state, player, r, card, index)).Select(r => r.Ability.Rule.Keyword).ToList();
            if (usable.Count == 0) return options;
            var all = options.ToList();
            return all.Concat(face.Behavior.CastingOptions.Concat(all).Where(o => !o.IsFromGraveyard && usable.Contains(o.Name)).Select(o => o.FromGraveyard()).ToList());
        }

        private static IEnumerable<CastingOption> FindOptions(GameState state, PlayerState player, CardInstance card, CardCharacteristics face, bool isFlashback)
        {
            var context = new EffectContext(state, card, player.PlayerId);
            // The back of a card can only be cast in its own way.
            var isBack = card.OnlyFace == null && card.Definition.Layout == "transform" && card.GetFace(0).Behavior.BackOption != null && face == card.GetFace(1);
            var options = isBack ? new[] { card.GetFace(0).Behavior.BackOption }
                : (face.Behavior.NeedsOption ? Array.Empty<CastingOption>() : new CastingOption[] { null }).Concat(face.Behavior.CastingOptions).Concat(FindSplices(player, card, face)).Concat(FindGivenCasualty(state, player, card, face)).Concat(FindGivenOptions(state, player, card, face));
            return options.Where(o => (o?.IsFromGraveyard == true) == isFlashback && o?.Condition?.IsMet(context) != false).SelectMany(o =>
            {
                if (o?.Variants == null) return new List<CastingOption> { o };
                var variants = o.Variants(context).ToList();
                foreach (var variant in variants) variant.Given = o.Given;
                return variants;
            });
        }

        /// <summary>Instants and flash work at any time, and everything else when a sorcery could be cast.</summary>
        private static bool IsTimeToCast(GameState state, PlayerState player, CardInstance card, int faceIndex) => IsSorceryTime(state, player) ||
            card.GetFace(faceIndex).HasType("Instant") || HasFlash(state, player, card, card.GetFace(faceIndex)) ||
            state.FindRules(RuleType.CastAsThoughFlash, player).Any(r => FitsSpell(state, player, r, card, faceIndex));

        /// <summary>Also for "this has flash as long as you control a Desert", which counts wherever the card is cast from.</summary>
        private static bool HasFlash(GameState state, PlayerState player, CardInstance card, CardCharacteristics face) => face.HasKeyword(Keyword.Flash) ||
            face.Behavior.Statics.Any(s => s.AppliesTo == TriggerSubject.Source && s.Change?.Keywords.Contains(Keyword.Flash) == true && s.Condition?.IsMet(new EffectContext(state, card, player.PlayerId)) != false);

        /// <summary>Checks the choices that came along with an action. The game asks for the others.</summary>
        public static string GetGivenChoicesError(Announcement spell, IReadOnlyList<GameTarget> targets, IReadOnlyList<int> modes, int? x, int? phyrexianPaidWithLife)
        {
            if (!spell.IsKnown) return targets.All(t => Exists(spell.State, t)) ? null : "A target does not exist.";

            if (modes.Count > 0)
            {
                if (spell.Ability == null || modes.Any(m => m < 0 || m >= spell.Ability.Modes.Count) || (HasDuplicates(modes) && !spell.Ability.MayRepeatModes)) return "There is no such mode.";
                if (spell.Ability.ChoosesXModes ? modes.Count != x : modes.Count < spell.Ability.GetMinimumModes(spell.Context) || modes.Count > spell.Ability.GetMaximumModes(spell.Context)) return "Choose a different number of modes.";
                if (spell.Ability.IsWorthTooMuch(modes)) return "These modes are worth too much together.";
                if (modes.Except(spell.GetPossibleModes()).Any()) return "There is no legal target for that mode.";
                if (!spell.CanPayFor(modes)) return "There is not enough mana for these modes.";
            }
            if (x != null && (!spell.HasX || x < spell.MinimumX || x > spell.GetMaximumX() || !spell.AllowsX(x.Value))) return "X cannot have that value.";
            if (phyrexianPaidWithLife != null && !spell.GetPhyrexianChoices(x ?? 0).Contains(phyrexianPaidWithLife.Value)) return "You cannot pay that much life.";
            if (targets.Count == 0) return null;

            var (chosenModes, chosenX, wasOpen) = (spell.Modes, spell.X, spell.Context.IsXOpen);
            spell.Modes = GetImpliedModes(spell.Ability, modes);
            spell.X = x ?? chosenX;
            var error = spell.Modes == null ? "Choose the modes first." : spell.FindTargetError(targets);
            (spell.Modes, spell.X) = (chosenModes, chosenX);
            spell.Context.IsXOpen = wasOpen;
            return error;
        }

        /// <summary>The modes of a spell when there is nothing to choose about them, or null.</summary>
        public static List<int> GetImpliedModes(Ability ability, IReadOnlyList<int> given)
        {
            if (given.Count > 0) return given.OrderBy(m => m).ToList();
            if (ability == null) return new List<int>();
            return ability.MinimumModes == ability.Modes.Count && !ability.MayRepeatModes ? Enumerable.Range(0, ability.Modes.Count).ToList() : null;
        }

        private static string GetActivateError(GameState state, PlayerState player, ActivateAbility action)
        {
            if (!state.TryGetCard(action.CardId, out var card) || (card.ControllerId != player.PlayerId && card.Zone != ZoneType.Battlefield)) return "You do not control that card.";
            var abilities = card.Effective.Activated;
            if (action.AbilityIndex < 0 || action.AbilityIndex >= abilities.Count) return $"{card.Name} has no such ability.";

            var ability = abilities[action.AbilityIndex];
            if (card.ControllerId != player.PlayerId && !ability.IsForOthers) return "You do not control that card.";
            if (card.ControllerId == player.PlayerId && ability.IsOnlyForOthers) return $"Only opponents can use that ability of {card.Name}.";
            // Special actions and mana abilities are still possible with split second (702.61b).
            if (!ability.IsSpecialAction && IsFrozen(state)) return SplitSecondError;
            // Whoever could begin to cast it from the hand can suspend it (702.62a).
            if (ability.IsSuspend && (FindCastingBan(state, player, card, 0) ?? (IsTimeToCast(state, player, card, 0) ? null : $"{card.Name} can only be suspended while you could cast it.")) is string ban) return ban;
            if (card.Zone != ability.Zone && !(card.IsEmblem && ability.Zone == ZoneType.Battlefield) && !(ability.IsPlot && CanPlotFromLibrary(state, player, card))) return $"That ability only works while {card.Name} is {(ability.Zone == ZoneType.Battlefield ? "on" : "in")} the {ability.Zone.ToString().ToLowerInvariant()}.";
            if ((ability.IsSorcerySpeed || ability.IsLoyalty) && !IsSorceryTime(state, player) && !state.FindRules(RuleType.ActivatesAnyTime, player).Any(r =>
                (ability.IsEquip ? r.Ability.Rule.OnlyEquip : ability.IsLoyalty && r.Ability.Rule.OnlyLoyalty) && r.Fits(r.Ability.Rule.Cards, card)))
            {
                return "That ability can only be used in your main phase while the stack is empty.";
            }
            if (!ability.IsNoAbility && state.FindRules(RuleType.CannotActivate, player).Any(r => !(ability.IsManaAbility && r.Ability.Rule.AllowsMana) &&
                (ability.IsLoyalty ? !r.Ability.Rule.AllowsLoyalty : !r.Ability.Rule.OnlyLoyalty) && r.Fits(r.Ability.Rule.Cards, card))) return $"Abilities of {card.Name} can't be activated.";
            if (card.IsExhausted(ability)) return ability.IsExhaust ? "Each exhaust ability can only be used once." : "That ability can only be used once.";
            if (IsUsedUp(state, card, ability)) return $"That can only be used once each turn.";
            if (ability.Condition?.IsMet(new EffectContext(state, card, player.PlayerId)) == false) return $"That ability {(char.IsDigit(ability.Condition.Text[0]) ? "needs" : "only works if")} {ability.Condition.Text.Replace("~", card.Name)}.";

            var announcement = Announcement.ForActivated(state, player, card, ability, action.TapsForMana);
            return announcement.FindProblem() ?? GetGivenChoicesError(announcement, action.Targets, action.Modes, action.X, null);
        }

        private const string SplitSecondError = "Nobody can cast spells or use abilities while a spell with split second is on the stack.";

        private static bool IsFrozen(GameState state) => state.Stack.Any(i => i.Kind == StackItemKind.Spell && (state.GetCard(i.SourceCardId).HasKeyword(Keyword.SplitSecond) ||
            state.FindRules(RuleType.SpellsHaveKeyword, state.GetPlayer(i.ControllerId)).Any(r => Keyword.Is(r.Ability.Rule.Keyword, Keyword.SplitSecond) && r.Fits(r.Ability.Rule.Cards, state.GetCard(i.SourceCardId)) && (r.Ability.Rule.IsFrom == null || (i.CastFrom is ZoneType zone && r.Ability.Rule.IsFrom(zone))))));

        private static bool IsUsedUp(GameState state, CardInstance card, ActivatedAbility ability) => card.WasUsedThisTurn(GetLimitKey(ability)) &&
            !(ability.IsBoast && !card.WasUsedThisTurn((ability, 2)) && state.FindRules(RuleType.BoastsTwice, state.GetPlayer(card.ControllerId)).Any(r => r.Fits(r.Ability.Rule.Cards, card))) &&
            !(ability.IsLoyalty && GetLoyaltyLimit(state, card, ability) is var limit && limit > 1 && !card.WasUsedThisTurn((CounterType.Loyalty, limit)));

        /// <summary>How many loyalty abilities of a planeswalker may have been activated this turn, so that this one is the last. "Twice" is only said once, but every "one more time" counts.</summary>
        private static int GetLoyaltyLimit(GameState state, CardInstance card, ActivatedAbility ability)
        {
            var controller = state.GetPlayer(card.ControllerId);
            return 1 + (state.FindRules(RuleType.LoyaltyTwice, controller).Any(r => r.Fits(r.Ability.Rule.Cards, card)) ? 1 : 0) + state.FindRules(RuleType.LoyaltyOnceMore, controller).Count(r => (r.Ability.Rule.OnlyAbility ?? ability.Text) == ability.Text && r.Fits(r.Ability.Rule.Cards, card));
        }

        /// <summary>Notes that a "once each turn" ability was used. Boasting twice needs a second note.</summary>
        internal static void UseUp(CardInstance card, ActivatedAbility ability)
        {
            if (card.UseOncePerTurn(GetLimitKey(ability))) return;
            if (ability.IsBoast) card.UseOncePerTurn((ability, 2));
            if (!ability.IsLoyalty) return;
            for (var time = 2; !card.UseOncePerTurn((CounterType.Loyalty, time)); time++) { }
        }

        /// <summary>For Carth the Lion: what a loyalty ability of this player costs more. A number above 0 is more loyalty.</summary>
        internal static int FindMoreLoyalty(GameState state, PlayerState player) => state.FindRules(RuleType.LoyaltyCostsMore, player).Sum(r => r.Ability.Rule.Number);

        /// <summary>For "You may plot nonland cards from the top of your library."</summary>
        internal static bool CanPlotFromLibrary(GameState state, PlayerState player, CardInstance card) => card.Zone == ZoneType.Library && player.Library.Count > 0 && player.Library[0] == card &&
            state.FindRules(RuleType.PlotsFromLibrary, player).Any(r => r.Fits(r.Ability.Rule.Cards, card));

        /// <summary>What is used up by a "once each turn" ability. All loyalty abilities of a planeswalker share it.</summary>
        public static object GetLimitKey(ActivatedAbility ability) => ability.IsLoyalty ? (object)CounterType.Loyalty : ability;

        public static bool IsSorceryTime(GameState state, PlayerState player) =>
            state.ActivePlayerId == player.PlayerId && state.Step.IsMainPhase() && state.Stack.Count == 0;

        private static bool Exists(GameState state, GameTarget target) => target.AbilityId is int abilityId ? state.Stack.Any(i => i.Id == abilityId) : target.PlayerId is int playerId
            ? playerId >= 0 && playerId < state.Players.Count && !state.GetPlayer(playerId).HasLost
            : target.CardId is int cardId && state.TryGetCard(cardId, out _);

        private static bool HasDuplicates(IEnumerable<int> ids)
        {
            var list = ids.ToList();
            return list.Distinct().Count() != list.Count;
        }
    }
}

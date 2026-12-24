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

        public static string GetAttackerError(GameState state, int playerId, AttackDeclaration attack)
        {
            if (!state.TryGetCard(attack.AttackerId, out var card) || card.Zone != ZoneType.Battlefield ||
                card.ControllerId != playerId || !card.IsCreature)
            {
                return "Only a creature you control can attack.";
            }
            if (card.IsTapped) return $"{card.Name} is tapped.";
            if (card.IsHeldBySummoningSickness) return $"{card.Name} has summoning sickness.";
            if (card.HasKeyword(Keyword.Defender)) return $"{card.Name} has defender.";
            if (card.HasKeyword(Keyword.CannotAttack)) return $"{card.Name} can't attack.";
            return GetDefendingPlayer(state, attack.Target) is int defender && defender != playerId
                ? null
                : "Only an opponent, an opponent's planeswalker or a battle that an opponent protects can be attacked.";
        }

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

        /// <summary>False when the player, planeswalker or battle that this creature attacks is no longer there to be damaged.</summary>
        public static bool CanDamageTarget(GameState state, AttackingCreature attack) => !attack.HasLostTarget && GetDefendingPlayer(state, attack.Target) != null;

        /// <summary>Checks one blocker by itself. Menace also depends on the other blocks.</summary>
        public static string GetBlockerError(GameState state, int playerId, BlockDeclaration block)
        {
            if (!state.TryGetCard(block.BlockerId, out var blocker) || blocker.Zone != ZoneType.Battlefield ||
                blocker.ControllerId != playerId || !blocker.IsCreature)
            {
                return "Only a creature you control can block.";
            }
            if (blocker.IsTapped) return $"{blocker.Name} is tapped.";
            if (blocker.HasKeyword(Keyword.CannotBlock)) return $"{blocker.Name} can't block.";

            var attack = state.Combat?.Attackers.FirstOrDefault(a => a.CardId == block.AttackerId);
            if (attack == null || attack.DefendingPlayerId != playerId) return "That creature is not attacking you.";
            return GetEvasionError(state, state.GetCard(block.AttackerId), blocker);
        }

        /// <summary>Why a creature can never block another one, whoever is attacking now, or null when it can.</summary>
        public static string GetEvasionError(GameState state, CardInstance attacker, CardInstance blocker)
        {
            if (attacker.HasKeyword(Keyword.CannotBeBlocked)) return $"{attacker.Name} can't be blocked.";
            if (attacker.IsProtectedFrom(blocker)) return $"{attacker.Name} has protection from {blocker.Name}.";
            if (attacker.HasKeyword(Keyword.Flying) && !blocker.HasKeyword(Keyword.Flying) && !blocker.HasKeyword(Keyword.Reach))
            {
                return $"{attacker.Name} has flying, and {blocker.Name} has neither flying nor reach.";
            }
            var walk = attacker.Effective.Keywords.Select(Keyword.GetLandwalkType).FirstOrDefault(t => t != null &&
                state.GetPlayer(blocker.ControllerId).Battlefield.Any(c => c.Effective.HasType(t)));
            if (walk != null) return $"{attacker.Name} can't be blocked by somebody with a {walk}.";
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

        private static string GetAttackError(GameState state, DeclareAttackers action)
        {
            if (HasDuplicates(action.Attacks.Select(a => a.AttackerId))) return "A creature can only attack once.";
            var error = action.Attacks.Select(a => GetAttackerError(state, action.PlayerId, a)).FirstOrDefault(e => e != null);
            if (error != null) return error;

            var missing = GetForcedAttackers(state, action.PlayerId).FirstOrDefault(c => action.Attacks.All(a => a.AttackerId != c.InstanceId));
            return missing == null ? null : $"{missing.Name} has to attack.";
        }

        /// <summary>Creatures that attack each combat if able, and are able to.</summary>
        public static IEnumerable<CardInstance> GetForcedAttackers(GameState state, int playerId) =>
            state.GetPlayer(playerId).Battlefield.Where(card => card.HasKeyword(Keyword.MustAttack) &&
                state.LivingPlayers.Any(p => GetAttackerError(state, playerId, new AttackDeclaration(card.InstanceId, GameTarget.Player(p.PlayerId))) == null));

        private static string GetBlockError(GameState state, DeclareBlockers action)
        {
            if (HasDuplicates(action.Blocks.Select(b => b.BlockerId))) return "A creature can only block one attacker.";
            var error = action.Blocks.Select(b => GetBlockerError(state, action.PlayerId, b)).FirstOrDefault(e => e != null);
            if (error != null) return error;

            var menace = action.Blocks.GroupBy(b => b.AttackerId).Where(g => g.Count() == 1)
                .Select(g => state.GetCard(g.Key)).FirstOrDefault(c => c.HasKeyword(Keyword.Menace));
            return menace == null ? null : $"{menace.Name} has menace, so it takes two or more creatures to block it.";
        }

        /// <summary>
        /// The attacking player may divide the damage among the blockers in any way. Only trample is stricter:
        /// every blocker has to get lethal damage before the rest may go to whatever is being attacked.
        /// </summary>
        private static string GetAssignmentError(GameState state, AssignDamage action)
        {
            if (action.AttackerId != state.AssigningCardId) return "That creature's damage is not being assigned.";
            var attacker = state.GetCard(action.AttackerId);
            var attack = state.Combat.Attackers.First(a => a.CardId == action.AttackerId);
            if (action.Parts.Any(p => p.Amount < 0) || action.Parts.Sum(p => p.Amount) != attacker.Power) return $"Assign exactly {attacker.Power} damage.";
            if (action.Parts.GroupBy(p => p.Target).Any(g => g.Count() > 1)) return "Name each creature once.";

            var blockers = attack.BlockerIds.Select(GameTarget.Card).ToList();
            var beyond = action.Parts.Where(p => !blockers.Contains(p.Target) && p.Amount > 0).ToList();
            if (beyond.Count == 0) return null;
            if (!attacker.HasKeyword(Keyword.Trample) || beyond.Any(p => p.Target != attack.Target) || !CanDamageTarget(state, attack)) return "Damage can only go to creatures that block this attacker.";
            return blockers.All(b => action.Parts.Where(p => p.Target == b).Sum(p => p.Amount) >= GetLethalDamage(attacker, state.GetCard(b.CardId.Value)))
                ? null
                : "Every blocker needs lethal damage before the rest can trample over.";
        }

        /// <summary>How much damage from this source kills a creature, given the damage it already has.</summary>
        public static int GetLethalDamage(CardInstance source, CardInstance creature)
        {
            var left = Math.Max(0, creature.Toughness - creature.DamageMarked);
            return source.HasKeyword(Keyword.Deathtouch) ? Math.Min(1, left) : left;
        }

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
            if (!state.TryGetCard(action.CardId, out var card) || card.Zone != ZoneType.Hand || card.OwnerId != player.PlayerId)
            {
                return "That card is not in your hand.";
            }
            if (!card.PlayableFaces.Contains(action.FaceIndex) || !card.GetFace(action.FaceIndex).IsLand) return "That is not a land.";
            if (!IsSorceryTime(state, player)) return "Lands can only be played in your main phase while the stack is empty.";
            return player.LandPlaysRemaining > 0 ? null : "You have already played a land this turn.";
        }

        private static string GetTapForManaError(GameState state, PlayerState player, TapForMana action)
        {
            if (!state.TryGetCard(action.CardId, out var card) || card.Zone != ZoneType.Battlefield ||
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
            if (option.TapsSource)
            {
                if (card.IsTapped) return $"{card.Name} is already tapped.";
                if (card.IsHeldBySummoningSickness) return $"{card.Name} has summoning sickness.";
            }
            if (option.NeedsCommanderColor && !player.CommanderColorIdentity.Contains(option.Produces[0].ToString()))
            {
                return "That color is not in your commander's color identity.";
            }
            if (option.NeedsOpponentLandColor && !CanOpponentsLandsProduce(state, player, option.Produces[0]))
            {
                return "No land of an opponent could produce that color.";
            }
            if (option.LifeCost > player.Life) return "You do not have enough life.";
            if (option.Sacrifice != null && !GetSacrificesForMana(state, player, card, option).Any()) return "There is nothing you could sacrifice.";
            var context = new EffectContext(state, card, player.PlayerId);
            if (option.Condition?.IsMet(context) == false) return $"{card.Name} can only be tapped for that with {option.Condition.Text}.";
            if (option.CountOf?.Evaluate(context) <= 0) return $"{card.Name} would not produce any mana.";
            return option.Cost == null || ignoresMana || option.Cost.TryPay(player.ManaPool, new PaymentTerms { Purpose = ManaPurpose.Activate(card) }, out _)
                ? null
                : "You cannot pay for that ability.";
        }

        public static IEnumerable<CardInstance> GetSacrificesForMana(GameState state, PlayerState player, CardInstance card, ManaOption option)
        {
            var context = new EffectContext(state, card, player.PlayerId);
            return player.Battlefield.Where(c => option.Sacrifice.Matches(c, context));
        }

        /// <summary>Two such cards that look at each other produce nothing, so they are left out.</summary>
        private static bool CanOpponentsLandsProduce(GameState state, PlayerState player, ManaType color) =>
            state.LivingPlayers.Where(p => p != player).Any(p => p.Battlefield.Where(c => c.Effective.HasType("Land")).Any(land =>
                land.Effective.ManaOptions.Any(o => !o.NeedsOpponentLandColor && o.Produces.Contains(color) &&
                    (!o.NeedsCommanderColor || p.CommanderColorIdentity.Contains(color.ToString())))));

        private static string GetCastError(GameState state, PlayerState player, CastSpell action)
        {
            if (!state.TryGetCard(action.CardId, out var card) || card.OwnerId != player.PlayerId ||
                !(card.Zone == ZoneType.Hand || (card.Zone == ZoneType.Command && card.IsCommander) || (card.Zone == ZoneType.Exile && card.IsOnAdventure) ||
                  (card.Zone == ZoneType.Graveyard && card.HasFlashback)))
            {
                return "You can only cast cards from your hand and your commanders from the command zone, and cards with flashback from your graveyard.";
            }
            if (!card.PlayableFaces.Contains(action.FaceIndex)) return "That side of the card cannot be cast.";
            if (action.FaceIndex == card.Definition.CardFaces.Length && action.FaceIndex > 0 && card.Zone != ZoneType.Hand) return "Only cards in your hand can be fused.";

            var face = card.GetFace(action.FaceIndex);
            if (face.IsLand) return "Lands are played, not cast.";
            if (!face.HasType("Instant") && !face.HasKeyword(Keyword.Flash) && !IsSorceryTime(state, player))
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

        /// <summary>The ways to cast a spell that its text and the action allow. Not all of them have to be affordable.</summary>
        public static IEnumerable<Announcement> GetWaysToCast(GameState state, PlayerState player, CardInstance card, CastSpell action)
        {
            var behavior = card.GetFace(action.FaceIndex).Behavior;
            return new CastingOption[] { null }.Concat(behavior.CastingOptions)
                .Where(o => action.Option == null || action.Option == (o?.Name ?? CastSpell.Normally))
                .Where(o => (o?.IsFromGraveyard == true) == (card.Zone == ZoneType.Graveyard))
                .Where(o => o?.Condition?.IsMet(new EffectContext(state, card, player.PlayerId)) != false)
                .Select(o => Announcement.ForSpell(state, player, card, action.FaceIndex, o, action.TapsForMana));
        }

        /// <summary>Checks the choices that came along with an action. The game asks for the others.</summary>
        public static string GetGivenChoicesError(Announcement spell, IReadOnlyList<GameTarget> targets, IReadOnlyList<int> modes, int? x, int? phyrexianPaidWithLife)
        {
            if (!spell.IsKnown) return targets.All(t => Exists(spell.State, t)) ? null : "A target does not exist.";

            if (modes.Count > 0)
            {
                if (spell.Ability == null || modes.Any(m => m < 0 || m >= spell.Ability.Modes.Count) || HasDuplicates(modes)) return "There is no such mode.";
                if (modes.Count < spell.Ability.MinimumModes || modes.Count > spell.Ability.MaximumModes) return "Choose a different number of modes.";
                if (modes.Except(spell.GetPossibleModes()).Any()) return "There is no legal target for that mode.";
            }
            if (x != null && (!spell.HasX || x < 0 || x > spell.GetMaximumX())) return "X cannot have that value.";
            if (phyrexianPaidWithLife != null && !spell.GetPhyrexianChoices(x ?? 0).Contains(phyrexianPaidWithLife.Value)) return "You cannot pay that much life.";
            if (targets.Count == 0) return null;

            var chosen = spell.Modes;
            spell.Modes = GetImpliedModes(spell.Ability, modes);
            var error = spell.Modes == null ? "Choose the modes first." : Targeting.GetError(spell.TargetSpecs, targets, spell.Context);
            spell.Modes = chosen;
            return error;
        }

        /// <summary>The modes of a spell when there is nothing to choose about them, or null.</summary>
        public static List<int> GetImpliedModes(Ability ability, IReadOnlyList<int> given)
        {
            if (given.Count > 0) return given.OrderBy(m => m).ToList();
            if (ability == null) return new List<int>();
            return ability.MinimumModes == ability.Modes.Count ? Enumerable.Range(0, ability.Modes.Count).ToList() : null;
        }

        private static string GetActivateError(GameState state, PlayerState player, ActivateAbility action)
        {
            if (!state.TryGetCard(action.CardId, out var card) || card.ControllerId != player.PlayerId) return "You do not control that card.";
            var abilities = card.Effective.Activated;
            if (action.AbilityIndex < 0 || action.AbilityIndex >= abilities.Count) return $"{card.Name} has no such ability.";

            var ability = abilities[action.AbilityIndex];
            if (card.Zone != ability.Zone) return $"That ability only works while {card.Name} is in the {ability.Zone.ToString().ToLowerInvariant()}.";
            if ((ability.IsSorcerySpeed || ability.IsLoyalty) && !IsSorceryTime(state, player))
            {
                return "That ability can only be used in your main phase while the stack is empty.";
            }
            if (card.WasUsedThisTurn(GetLimitKey(ability))) return $"That can only be used once each turn.";
            if (ability.Condition?.IsMet(new EffectContext(state, card, player.PlayerId)) == false) return $"That ability needs {ability.Condition.Text}.";

            var announcement = Announcement.ForActivated(state, player, card, ability, action.TapsForMana);
            return announcement.FindProblem() ?? GetGivenChoicesError(announcement, action.Targets, action.Modes, action.X, null);
        }

        /// <summary>What is used up by a "once each turn" ability. All loyalty abilities of a planeswalker share it.</summary>
        public static object GetLimitKey(ActivatedAbility ability) => ability.IsLoyalty ? (object)CounterType.Loyalty : ability;

        public static bool IsSorceryTime(GameState state, PlayerState player) =>
            state.ActivePlayerId == player.PlayerId && state.Step.IsMainPhase() && state.Stack.Count == 0;

        private static bool Exists(GameState state, GameTarget target) => target.PlayerId is int playerId
            ? playerId >= 0 && playerId < state.Players.Count && !state.GetPlayer(playerId).HasLost
            : target.CardId is int cardId && state.TryGetCard(cardId, out _);

        private static bool HasDuplicates(IEnumerable<int> ids)
        {
            var list = ids.ToList();
            return list.Distinct().Count() != list.Count;
        }
    }
}

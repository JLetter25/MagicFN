using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using UnityEngine.UIElements;

namespace Commander.Client
{
    // The buttons for whatever the current player has to decide.
    public sealed partial class RulesTestHarnessUI
    {
        /// <summary>The attacks or blocks picked so far, by creature. Nothing is submitted until they are confirmed.</summary>
        private readonly Dictionary<int, GameTarget> _combatPicks = new Dictionary<int, GameTarget>();

        /// <summary>The same for dividing combat damage.</summary>
        private readonly Dictionary<GameTarget, int> _damagePicks = new Dictionary<GameTarget, int>();

        private void ClearPicks()
        {
            _combatPicks.Clear();
            _damagePicks.Clear();
        }

        private void ShowActions()
        {
            _actions.Clear();
            if (State.IsGameOver) return;
            var player = State.DecisionPlayerId;
            var actions = LegalActionGenerator.GetLegalActions(State, player);

            switch (State.Decision)
            {
                case DecisionType.Choice:
                    ShowOptions(actions.OfType<ResolveChoice>());
                    break;
                case DecisionType.DeclareAttackers:
                    ShowCombatPicks(LegalActionGenerator.GetPossibleAttacks(State, player).ToLookup(a => a.AttackerId, a => a.Target), "attacks",
                        "Declare Attackers", picks => new DeclareAttackers(player, picks.Select(p => new AttackDeclaration(p.Key, p.Value)).ToArray()) { PaysByHand = true });
                    break;
                case DecisionType.DeclareBlockers:
                    ShowCombatPicks(LegalActionGenerator.GetPossibleBlocks(State, player).ToLookup(b => b.BlockerId, b => GameTarget.Card(b.AttackerId)), "blocks",
                        "Declare Blockers", picks => new DeclareBlockers(player, picks.Select(p => new BlockDeclaration(p.Key, p.Value.CardId.Value)).ToArray()) { PaysByHand = true });
                    break;
                case DecisionType.AssignDamage:
                    ShowDamagePicks(player);
                    break;
                case DecisionType.Priority:
                    ShowGroup("", actions.OfType<PassPriority>());
                    ShowGroup("Play a card", actions.Where(a => a is PlayLand || a is CastSpell));
                    ShowGroup("Use an ability", actions.OfType<ActivateAbility>());
                    ShowGroup("Get mana", actions.OfType<TapForMana>());
                    ShowGroup("Get mana while you play it", LegalActionGenerator.GetPlaysByHand(State, player).Select(p => p.Play));
                    break;
            }
            ShowGroup("", actions.OfType<Concede>());
        }

        /// <summary>Actions that read the same, like tapping one of seven Forests, share a button.</summary>
        private void ShowGroup(string title, IEnumerable<GameAction> actions)
        {
            var groups = actions.GroupBy(a => a.Describe(State)).ToList();
            if (groups.Count > 0 && title.Length > 0) _actions.Add(new Label(title), "zone-title");
            foreach (var group in groups) AddAction(group.Key, group.First(), group.Count(), group.First() is Concede);
        }

        /// <summary>The answers to a question: X, targets, modes, "may", how to pay, and so on.</summary>
        private void ShowOptions(IEnumerable<ResolveChoice> answers)
        {
            var options = State.PendingChoice.Options;
            foreach (var group in answers.GroupBy(a => DescribeOption(options[a.OptionIndex])))
            {
                AddAction(group.Key, group.First(), group.Count(), options[group.First().OptionIndex].IsCancel);
            }
        }

        /// <summary>Two Bears are not the same when one of them is tapped, so permanents come with their state.</summary>
        private string DescribeOption(ChoiceOption option)
        {
            if (!((option.CardId ?? option.Target.CardId) is int id) || !State.TryGetCard(id, out var card) || card.Zone != ZoneType.Battlefield) return option.Label;
            var notes = GetNotes(card);
            if (card.IsCreature) notes.Insert(0, $"{card.Power}/{card.Toughness}");
            return option.Label + (notes.Count == 0 ? "" : $" [{string.Join(", ", notes)}]");
        }

        private void AddAction(string text, GameAction action, int count, bool isQuiet)
        {
            var button = _actions.Add(new Button(() => Submit(action)) { text = count == 1 ? text : $"{text}  (x{count})" }, "plain-button");
            button.EnableInClassList("plain-button--quiet", isQuiet);
        }

        // ---------------------------------------------------------------- Combat

        /// <summary>One button per creature that steps through its possible targets, and one that submits them all.</summary>
        private void ShowCombatPicks(ILookup<int, GameTarget> targets, string verb, string confirmText,
            Func<IReadOnlyDictionary<int, GameTarget>, GameAction> createAction)
        {
            _actions.Add(new Button(() => Submit(createAction(_combatPicks))) { text = $"{confirmText} ({_combatPicks.Count})", name = "confirm-combat" }, "primary-button");
            foreach (var creature in targets)
            {
                var options = creature.ToList();
                var picked = _combatPicks.TryGetValue(creature.Key, out var target) ? options.IndexOf(target) : -1;
                var text = DescribePermanent(State.GetCard(creature.Key)) + ": ";
                if (picked < 0) text += "stays back";
                else text += $"{verb} {NameOf(target)}" + (options.Count == 1 ? "" : $" ({picked + 1} of {options.Count})");
                var button = _actions.Add(new Button(() =>
                {
                    if (picked + 1 < options.Count) _combatPicks[creature.Key] = options[picked + 1];
                    else _combatPicks.Remove(creature.Key);
                    _needsRefresh = true;
                }) { text = text }, "plain-button");
                button.EnableInClassList("plain-button--chosen", picked >= 0);
            }
        }

        /// <summary>A row per creature or player that can get damage. It starts with the usual division.</summary>
        private void ShowDamagePicks(int player)
        {
            var creature = State.GetCard(State.AssigningCardId.Value);
            var attack = State.Combat.Attackers.FirstOrDefault(a => a.CardId == creature.InstanceId); // Null for a creature that blocks several attackers.
            var suggestion = LegalActionGenerator.GetDefaultAssignment(State, creature.InstanceId);
            if (_damagePicks.Count == 0)
            {
                foreach (var part in suggestion) _damagePicks[part.Target] = part.Amount;
            }

            _actions.Add(new Button(() => Submit(new AssignDamage(player, creature.InstanceId, suggestion.ToArray()))) { text = "Auto-Assign", name = "auto-assign" }, "primary-button");
            _actions.Add(new Button(() => Submit(new AssignDamage(player, creature.InstanceId, _damagePicks.Select(p => new DamageAssignment(p.Key, p.Value)).ToArray())))
            {
                text = $"Assign Damage ({_damagePicks.Values.Sum()} of {creature.Power})",
                name = "confirm-damage"
            }, "primary-button");

            var targets = (attack?.BlockerIds ?? State.Combat.FindBlockedBy(creature.InstanceId).Select(a => a.CardId)).Select(GameTarget.Card).ToList();
            if (attack != null && creature.HasKeyword(Keyword.Trample)) targets.Add(attack.Target);
            foreach (var target in targets)
            {
                _damagePicks.TryGetValue(target, out var amount);
                var row = _actions.Add(new VisualElement(), "damage-row");
                row.Add(new Label(target.CardId is int id ? DescribePermanent(State.GetCard(id)) : NameOf(target)), "damage-name");
                AddStep(row, "-", target, amount - 1);
                row.Add(new Label(amount.ToString()), "damage-amount");
                AddStep(row, "+", target, amount + 1);
            }
        }

        private void AddStep(VisualElement row, string text, GameTarget target, int newAmount)
        {
            var button = row.Add(new Button(() =>
            {
                _damagePicks[target] = newAmount;
                _needsRefresh = true;
            }) { text = text }, "plain-button");
            button.SetEnabled(newAmount >= 0);
        }
    }
}

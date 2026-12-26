using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Keywords about how a card is cast, and those that say the same for any kind of thing, such as affinity and ward.
    internal sealed partial class OracleParser
    {
        private static readonly Regex KeywordWithCost = new Regex($@"^(?<name>[a-z][a-z' -]*?)(?: (?<n>\d+))?(?: (?<cost>{Mana})|—(?<cost>.+?)\.?)?$", Options);

        private bool TryCastingKeyword(string text)
        {
            var match = Regex.Match(text, "^affinity for (?<what>.+)$", Options);
            if (match.Success)
            {
                var kind = ParseThings(match.Groups["what"].Value);
                if (kind == null) return false;
                kind.Side = Side.You;
                AddDiscount(text, Amount.CountOf(kind));
                return true;
            }
            match = Regex.Match(text, $@"^prototype (?<cost>{Mana}) — (?<p>\d+)/(?<t>\d+)$", Options);
            if (match.Success)
            {
                _behavior.Alternate = new AlternateFace(AlternateFace.Prototype) { ManaCost = match.Groups["cost"].Value, Power = match.Groups["p"].Value, Toughness = match.Groups["t"].Value };
                return !_isSpell;
            }
            match = Regex.Match(text, "^partner with (?<name>.+)$", Options);
            if (match.Success) return !_isSpell && AddPartnerSearch(match.Groups["name"].Value, text);
            match = Regex.Match(text, $"^equip (?<cost>{Mana})\\. (?<more>.+)$", Options);
            if (match.Success) return TryEquipWithMore(match.Groups["cost"].Value, match.Groups["more"].Value, text);
            if (Regex.IsMatch(text, "^partner—[A-Z].+$", Options)) return true; // It only matters when a deck is built.
            match = Regex.Match(text, "^ward—(?<cost>.+?)\\.?$", Options);
            if (match.Success)
            {
                if (_isSpell || Ward.ParseCost(match.Groups["cost"].Value) == null) return false;
                _behavior.Keywords.Add(Keyword.Ward + "—" + match.Groups["cost"].Value.Replace("~", "this creature"));
                return true;
            }

            match = KeywordWithCost.Match(text);
            if (!match.Success) return false;
            var name = match.Groups["name"].Value.ToLowerInvariant();
            var number = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 0;
            if (!match.Groups["cost"].Success) return TryPlainKeyword(name, number, text);

            var cost = ParseCost(match.Groups["cost"].Value);
            if (cost == null || number > 0 || cost.TapsSource || cost.SacrificesSource || cost.RemovesCounterType != null) return false;
            var isOnlyMana = WithoutManaIsEmpty(cost);
            switch (name)
            {
                case "bestow":
                    if (_isSpell || cost.Mana == null) return false;
                    _behavior.Alternate = new AlternateFace(AlternateFace.Bestow) { Cost = cost.Mana, Extra = WithoutMana(cost) };
                    return true;

                case "mutate":
                    if (_isSpell || cost.Mana == null) return false;
                    _behavior.Alternate = new AlternateFace(AlternateFace.Mutate) { Cost = cost.Mana, Extra = WithoutMana(cost) };
                    _behavior.Keywords.Add(AlternateFace.Mutate);
                    return true;

                case "cleave":
                    if (!_isSpell || !isOnlyMana) return false;
                    _behavior.Alternate = new AlternateFace(AlternateFace.Cleave) { Cost = cost.Mana };
                    return true;

                case "morph":
                case "megamorph":
                case "disguise":
                    if (_isSpell) return false;
                    _behavior.TurnUp = new TurnUpRule(Wording.Capitalize(name), cost);
                    return true;

                case "madness":
                    _behavior.Madness = new CastingOption(Wording.Capitalize(cost.Text)) { InsteadOfMana = cost.Mana ?? ManaCost.Parse("{0}"), Extra = WithoutMana(cost) };
                    return true;

                case "multikicker":
                case "replicate":
                case "squad":
                    // The X of a replicate cost that is like the mana cost is the X of the spell.
                    if ((cost.HasX && !(name == "replicate" && isOnlyMana)) || (name == "squad" && _isSpell) || (!isOnlyMana && !(_isSeldom && name == "replicate"))) return false;
                    _behavior.CastingOptions.Add(new CastingOption(name == "multikicker" ? Keyword.Kicker : Wording.Capitalize(name)) { Extra = cost, IsRepeatable = true });
                    if (name == "replicate")
                    {
                        AddTrigger(text, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new CopyOnStack(StackTargets.OfTrigger, TimesPaid("Replicate")) { MayChooseTargets = true }, WasPaid("Replicate"));
                    }
                    if (name == "squad") AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new CreateTokenCopy(CardSet.Source, TimesPaid("Squad"), null, new CopyChanges()), Condition.CastWith("Squad"));
                    return true;

                case "entwine":
                    if (_behavior.Spell == null || _behavior.Spell.Modes.Count < 2 || cost.HasX) return false;
                    var all = _behavior.Spell.Modes.Count;
                    _behavior.CastingOptions.Add(new CastingOption("Entwine") { Extra = cost, Ability = new SpellAbility(_behavior.Spell.Text, _behavior.Spell.Modes.ToArray()) { MinimumModes = all, MaximumModes = all, HasAllModesChosen = true } });
                    return true;

                case "freerunning":
                    AddAlternative("Freerunning", cost, new Condition("an Assassin or commander of yours dealt combat damage to a player this turn", c => c.State.History.Any(e =>
                        e.Type == TriggerType.DealsCombatDamage && !e.IsAllDamage && e.PlayerId != null && e.Card != null && (e.Snapshot?.ControllerId ?? e.Card.ControllerId) == c.ControllerId &&
                        (e.Card.IsCommander || (e.Snapshot?.Looks ?? e.Card.Effective).HasType("Assassin")))));
                    return true;

                case "prowl":
                    AddAlternative("Prowl", cost, new Condition("a creature that shares a type with it dealt combat damage to a player this turn", MiddleScripts.HasHitWithTypeOf));
                    return true;

                case "web-slinging":
                    cost.ReturnCount = 1;
                    cost.Return = new CardFilter("tapped creature you control", "Creature") { Side = Side.You, Where = (card, _) => card.IsTapped };
                    AddAlternative("Web-slinging", cost);
                    return true;

                case "sneak":
                    cost.ReturnCount = 1;
                    cost.Return = CreateUnblockedAttacker(onlyInBlockersStep: true);
                    AddAlternative("Sneak", cost, Condition.YourTurn);
                    _behavior.CastingOptions.Last().IsAnyTime = true;
                    return true;

                case "mayhem":
                    _behavior.CastingOptions.Add(new CastingOption("Mayhem")
                    {
                        InsteadOfMana = cost.Mana, IsWithoutMana = cost.Mana == null, Extra = WithoutMana(cost), IsFromGraveyard = true, StaysAfterwards = true, Condition = DiscardedThisTurn
                    });
                    return true;

                case "harmonize":
                    if (!_isSpell || !isOnlyMana) return false;
                    AddWithHelper("Harmonize", cost.Mana, c => c.Controller.Battlefield.Where(o => o.IsCreature && !o.IsTapped && o.Power > 0), only => new Cost { TapCount = 1, Tap = only, IsNamed = true }, card => card.Power, isFromGraveyard: true);
                    return true;

                case "emerge":
                    if (!isOnlyMana) return false;
                    AddWithHelper("Emerge", cost.Mana, c => c.Controller.Battlefield.Where(o => o.IsCreature), only => new Cost { SacrificeCount = 1, Sacrifice = only, IsNamed = true }, card => card.ManaValue, isFromGraveyard: false);
                    return true;

                case "emerge from artifact":
                    if (!isOnlyMana) return false;
                    AddWithHelper("Emerge", cost.Mana, c => c.Controller.Battlefield.Where(o => o.Effective.HasType("Artifact")), only => new Cost { SacrificeCount = 1, Sacrifice = only, IsNamed = true }, card => card.ManaValue, isFromGraveyard: false);
                    return true;

                case "disturb":
                    if (!isOnlyMana) return false;
                    _behavior.BackOption = new CastingOption("Disturb") { InsteadOfMana = cost.Mana, IsFromGraveyard = true, StaysAfterwards = true };
                    return true;

                case "more than meets the eye":
                    if (!isOnlyMana) return false;
                    _behavior.BackOption = new CastingOption("More Than Meets the Eye") { InsteadOfMana = cost.Mana };
                    return true;
            }
            return false;
        }

        /// <summary>Keywords without a cost.</summary>
        private bool TryPlainKeyword(string name, int number, string text)
        {
            switch (name)
            {
                case "backup" when number > 0 && !_isSpell:
                    _backups.Add(number);
                    return true;

                case "bargain":
                    _behavior.CastingOptions.Add(new CastingOption("Bargain")
                    {
                        Extra = new Cost { SacrificeCount = 1, Sacrifice = new CardFilter("artifact, enchantment, or token") { Where = (card, _) => card.IsToken || card.Effective.HasType("Artifact") || card.Effective.HasType("Enchantment") } }
                    });
                    return true;

                case "casualty" when number > 0:
                    _behavior.CastingOptions.Add(new CastingOption("Casualty")
                    {
                        Extra = new Cost { SacrificeCount = 1, Sacrifice = new CardFilter($"creature with power {number} or greater", "Creature") { Where = (card, _) => card.Power >= number } }
                    });
                    AddTrigger(text, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new CopyOnStack(StackTargets.OfTrigger) { MayChooseTargets = true }, WasPaid("Casualty"));
                    return true;

                case "demonstrate":
                    AddTrigger(text, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new Demonstrate());
                    return true;

                case "bloodthirst" when number > 0:
                    return Expand($"If an opponent was dealt damage this turn, ~ enters with {number} +1/+1 counters on it.");

                case "sunburst":
                    if (_isSpell || _behavior.Enters?.CounterType != null) return false;
                    _behavior.Enters = _behavior.Enters ?? new EntersRule();
                    _behavior.Enters.CounterType = _typeLine.Contains("Creature") ? CounterType.PlusOnePlusOne : "charge";
                    _behavior.Enters.CounterCount = new Amount(text, c => c.Item?.ManaSpent.Where(m => m != ManaType.C).Distinct().Count() ?? 0);
                    return true;

                case "dredge" when number > 0:
                    _behavior.Keywords.Add("Dredge " + number);
                    return true;

                case "compleated":
                case "storied":
                case "read ahead":
                    if (_isSpell) return false;
                    _behavior.Keywords.Add(Wording.Capitalize(name));
                    return true;

                case "aftermath":
                    if (!_isSpell) return false;
                    _behavior.CastingOptions.Add(new CastingOption("Aftermath") { IsFromGraveyard = true });
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Parts

        /// <summary>How often a cost such as multikicker was paid, for the spell and for the permanent it becomes.</summary>
        private static Amount TimesPaid(string option) => new Amount("the times it was paid", c =>
        {
            var paid = c.Trigger?.Type == TriggerType.CastSpell && c.Trigger.Item != null && c.Trigger.Card == c.Source ? c.Trigger.Item.TimesPaid : c.Item?.Kind == StackItemKind.Spell ? c.Item.TimesPaid : c.Remember(c.Source).TimesPaid;
            return paid != null && paid.TryGetValue(option, out var times) ? times : 0;
        });

        /// <summary>For abilities that trigger when the card itself is cast.</summary>
        private static Condition WasPaid(string option) => new Condition($"its {option.ToLowerInvariant()} cost was paid", c => CastingOption.Includes(c.Trigger?.Item?.CastingOption, option));

        private static readonly Condition DiscardedThisTurn = new Condition("you discarded it this turn",
            c => c.State.History.Any(e => e.Type == TriggerType.Discards && e.IsAbout(c.Source)));

        private void AddDiscount(string text, Amount less)
        {
            var before = _behavior.CostsLess;
            _behavior.CostsLess = before == null ? less : new Amount(text, c => before.Evaluate(c) + less.Evaluate(c));
        }

        /// <summary>An attacker whose controller knows by now that nobody blocks it.</summary>
        private static CardFilter CreateUnblockedAttacker(bool onlyInBlockersStep) => new CardFilter("unblocked attacker you control")
        {
            Where = (card, c) => c.State.Step >= TurnStep.DeclareBlockers && c.State.Step <= (onlyInBlockersStep ? TurnStep.DeclareBlockers : TurnStep.EndOfCombat) && c.State.Combat?.DefendersToDeclare.Count == 0 &&
                c.State.Combat.Attackers.Any(a => a.CardId == card.InstanceId && !a.IsBlocked)
        };

        /// <summary>
        /// A cost that is lower by the power or the mana value of the one creature that helps. Each creature is a way of its own, but those
        /// with the same name that help as much are only one, and which of them it is, is asked afterwards.
        /// </summary>
        private void AddWithHelper(string name, ManaCost mana, Func<EffectContext, IEnumerable<CardInstance>> find, Func<CardFilter, Cost> pay, Func<CardInstance, int> getValue, bool isFromGraveyard)
        {
            _behavior.CastingOptions.Add(new CastingOption(name)
            {
                InsteadOfMana = mana, IsFromGraveyard = isFromGraveyard,
                Variants = c => (isFromGraveyard ? new CastingOption[] { new CastingOption(name) { InsteadOfMana = mana, IsFromGraveyard = true } } : new CastingOption[0]).Concat(find(c).GroupBy(card => (card.Name, Value: getValue(card))).Select(same => new CastingOption(name)
                {
                    InsteadOfMana = mana, IsFromGraveyard = isFromGraveyard, CostsLess = same.Key.Value, Extra = pay(NameOneOf(same.Key.Name, same))
                }))
            });
        }

        /// <summary>For a way to cast a spell that already says by its name which card helps to pay.</summary>
        private static CardFilter NameOneOf(string name, IEnumerable<CardInstance> cards)
        {
            var ids = cards.Select(c => c.InstanceId).ToList();
            return new CardFilter(name) { Where = (card, _) => ids.Contains(card.InstanceId) };
        }

        /// <summary>"Equip {4}. This ability costs {3} less to activate if you're the monarch."</summary>
        private bool TryEquipWithMore(string cost, string more, string text)
        {
            Amount less = null;
            var forTarget = Regex.Match(more, @"^This ability costs \{(?:(?<n>\d+)\} less to activate for each color of|X\} less to activate, where X is the power of) the creature it targets\.?$", Options);
            if (forTarget.Success)
            {
                if (!TryEquip(cost, TargetSpec.YourCreature, text)) return false;
                var each = forTarget.Groups["n"].Success ? int.Parse(forTarget.Groups["n"].Value) : 0;
                _behavior.Activated.Last().CostsLessForTarget = (target, _) => each > 0 ? target.Effective.Colors.Count * each : Math.Max(0, target.Power);
                return true;
            }
            var forCounters = Regex.Match(more, @"^This ability costs \{(?<n>\d+)\} less to activate for each (?<type>[^ ]+) counter on the creature it targets\.?$", Options);
            if (forCounters.Success)
            {
                if (!TryEquip(cost, TargetSpec.YourCreature, text)) return false;
                var (each, type) = (int.Parse(forCounters.Groups["n"].Value), forCounters.Groups["type"].Value.ToLowerInvariant());
                _behavior.Activated.Last().CostsLessForTarget = (target, _) => target.GetCounters(type) * each;
                return true;
            }
            var isOnce = Regex.IsMatch(more, "^Activate only once each turn\\.?$", Options);
            var match = Regex.Match(more, @"^This ability costs \{(?<n>\d+)\} less to activate (?:for each (?<each>[^.]+)|if (?<if>[^.]+))\.?$", Options);
            if (match.Success && match.Groups["each"].Success) less = ParseCount(match.Groups["each"].Value)?.Times(int.Parse(match.Groups["n"].Value));
            else if (match.Success && ParseCondition(match.Groups["if"].Value) is Condition condition)
            {
                var number = int.Parse(match.Groups["n"].Value);
                less = new Amount(more, c => condition.IsMet(c) ? number : 0);
            }
            if ((less == null && !isOnce) || !TryEquip(cost, TargetSpec.YourCreature, text)) return false;
            _behavior.Activated.Last().CostsLess = less;
            _behavior.Activated.Last().IsOncePerTurn = isOnce;
            return true;
        }

        /// <summary>"When this creature enters, target player may put Pir into their hand from their library, then shuffle."</summary>
        private bool AddPartnerSearch(string name, string text)
        {
            var who = PlayerSet.Target();
            var search = new OptionalMay($"Search your library for {name}?", new SearchLibrary(new CardFilter(name) { Where = (card, _) => card.IsNamed(name) }, ZoneType.Hand) { Who = who }) { Who = who };
            _behavior.Triggers.Add(new TriggeredAbility(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Mode(text, search, TargetSpec.Player)));
            return true;
        }
    }
}

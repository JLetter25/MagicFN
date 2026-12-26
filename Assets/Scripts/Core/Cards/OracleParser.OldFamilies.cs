#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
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
    // Old keywords and ability words that a dozen cards or fewer have: recover, ripple, epic, haunt, aura swap, fortify and fateseal.
    internal sealed partial class OracleParser
    {
        private const string BeamMeUp = "Beam me up";

        /// <summary>What can be returned to a hand to pay for beam me up (702.196).</summary>
        /// <param name="except">For "Scotty can't be beamed up to cast a spell this way": that one, or null.</param>
        private static CardFilter WhoCanBeBeamedUp(CardInstance except = null) => new CardFilter(except == null ? "creature you control" : $"creature you control other than {except.Name}", "Creature")
        {
            Side = Side.You, Where = (card, _) => card != except && !card.HasKeyword(Keyword.CannotBeBeamedUp)
        };

        /// <summary>Those without a number or a cost.</summary>
        private bool TryOldKeyword(string name, string text)
        {
            if (name != "haunt") return false;
            var when = _isSpell
                // Only a spell that resolves haunts something, and not one that is countered or has lost all of its targets (702.55a).
                ? new TriggerCondition(TriggerType.PutIntoGraveyard, TriggerSubject.Source) { Fits = (e, c) => c.State.Moves.LastOrDefault(m => m.Card.CardId == e.Card.InstanceId).Card?.Cause == MoveCause.Resolved }
                : new TriggerCondition(TriggerType.Dies, TriggerSubject.Source);
            _behavior.Triggers.Add(new TriggeredAbility(text, when, new Mode(text, OldScripts.Haunt, new TargetSpec("target creature", CardFilter.Creature))));
            return true;
        }

        private bool TryOldNumberKeyword(string name, int number, string text)
        {
            if (name != "ripple") return false;
            AddTrigger(text, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new Script(c => OldScripts.Ripple(c, number)));
            return true;
        }

        private bool TryOldCostKeyword(string name, Cost cost, string costText, string text)
        {
            if (cost.HasX) return false;
            switch (name)
            {
                case "recover":
                    var pay = Regex.IsMatch(costText, @"^\{", Options) ? "pay " + costText : Uncapitalize(costText);
                    return Expand($"Whenever a creature is put into your graveyard from the battlefield, you may {pay}. If you do, return ~ from your graveyard to your hand. Otherwise, exile ~.");

                case "beam me up":
                    if (!_isSpell) return false;
                    var mana = cost.Mana;
                    (cost.Mana, cost.ReturnCount, cost.Return) = (null, 1, WhoCanBeBeamedUp());
                    _behavior.CastingOptions.Add(new CastingOption(BeamMeUp) { InsteadOfMana = mana, IsWithoutMana = mana == null, Extra = cost, IsFromGraveyard = true });
                    return true;

                case "aura swap":
                    if (_isSpell) return false;
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, new Script(OldScripts.SwapAura))));
                    return true;

                case "fortify":
                    if (_isSpell) return false;
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, new AttachTo(CardSet.Source, CardSet.Target()),
                        new TargetSpec("target land you control", new CardFilter("lands you control", "Land") { Side = Side.You }))) { IsSorcerySpeed = true });
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Lines

        private static readonly Reading<object>[] OldFamilyLines =
        {
            // The line of an instant or sorcery that works while the card is in exile.
            new Reading<object>("When the creature (?:it|~) haunts dies, .+", (p, m) => p._isSpell && p.TryTrigger(m.Value) ? (object)true : null),
        };

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] OldFamilySentences =
        {
            new Rule(@"fateseal (?<n>\d+)", (p, m) => p.ParseEffect(m.Groups["n"].Value == "1"
                ? "Choose an opponent. Look at the top card of that player's library. You may put that card on the bottom of that library."
                : $"Choose an opponent. Look at the top {m.Groups["n"].Value} cards of that player's library, then put any number of them on the bottom of that library in any order and the rest on top in any order.")),
        };

        // ---------------------------------------------------------------- Events

        private static readonly Reading<List<TriggerCondition>>[] OldFamilyEvents =
        {
            // Whatever it haunts is still "the creature it haunts" when that is no creature any more (702.55b), and the ability works in exile (702.55c).
            new Reading<List<TriggerCondition>>("(?<enters>~ enters or )?the creature (?:it|~) haunts dies", (p, m) =>
            {
                var dies = new TriggerCondition(TriggerType.Dies)
                {
                    WorksIn = ZoneType.Exile, Fits = (e, c) => c.Source.Haunts is (int id, int moves) && e.Card.InstanceId == id && e.Snapshot.ZoneChangeCount == moves
                };
                return m.Groups["enters"].Success ? new List<TriggerCondition> { new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), dies } : One(dies);
            }),
        };

        // ---------------------------------------------------------------- Conditions

        private static readonly Reading<Condition>[] OldFamilyConditions =
        {
            new Reading<Condition>("(?<cards>that creature|it) shares a color with the mana that land produced", (p, m) => !(p.FindMeant(m.Groups["cards"].Value) is CardSet cards) ? null
                : new Condition(m.Value, c => c.Trigger != null && cards.Recall(c).Any(o => c.Remember(o).Looks.Colors.Intersect(c.Trigger.Produced).Any()))),
        };

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] OldFamilyStatics =
        {
            new StaticRule(@"Each card in your graveyard has beam me up\. The beam me up cost is equal to that spell's mana cost\. ~ can't be beamed up to cast a spell this way", (p, m) => Only(m, new RuleChange(RuleType.PlayFromZone)
            {
                Player = Side.You, Zone = ZoneType.Graveyard, ForSpells = true, Cards = new CardFilter("instant and sorcery spells", "Instant", "Sorcery"),
                ExtraFrom = source => new Cost { ReturnCount = 1, Return = WhoCanBeBeamedUp(source) }, ExilesAfterwards = true, WayToCast = BeamMeUp, IsInsteadOfMana = true
            })),
            new StaticRule("(?<main>enchanted (?:creature|permanent) doesn't untap during its controller's untap step) and can't be beamed up", (p, m) => !(p.ParseModification(m.Groups["main"].Value, m.Value) is StaticAbility main) ? null
                : new[] { main, new StaticAbility(m.Value) { AppliesTo = main.AppliesTo, Cards = main.Cards, Change = new Modification { Keywords = new[] { Keyword.CannotBeBeamedUp } } } }),
        };
    }
}

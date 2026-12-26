using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Keywords that stand for a whole sentence. Most are simply replaced by that sentence.
    internal sealed partial class OracleParser
    {
        private static readonly Regex LongKeyword = new Regex($@"^(?<name>[a-z][a-z' !-]*?)(?: (?<n>\d+)| (?<cost>{Mana})|—(?<cost>.+?)\.?)?$", Options);

        /// <summary>Keywords that other cards can grant, because everything they need is on the permanent itself.</summary>
        private static readonly Regex Grantable = new Regex(@"^(?:prowess|extort|afterlife \d+|annihilator \d+|exalted|evolve|mobilize \d+|myriad|battle cry|training|mentor|dethrone|melee|afflict \d+|firebending \d+|cascade|storm|undying|persist|flanking|renown \d+|bushido \d+|rampage \d+|provoke|soulshift \d+|ingest|absorb \d+|frenzy \d+)$", Options);

        private bool TryLongKeyword(string text)
        {
            var match = LongKeyword.Match(text);
            if (!match.Success) return false;
            if (TryNewKeyword(match, text) || TryRareKeyword(match, text)) return true;
            var name = match.Groups["name"].Value.ToLowerInvariant();
            var number = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 0;
            var costText = match.Groups["cost"].Success ? match.Groups["cost"].Value : null;

            if (number > 0)
            {
                switch (name)
                {
                    case "mobilize":
                        return Expand($"Whenever ~ attacks, create {number} tapped and attacking 1/1 red Warrior creature token{(number == 1 ? "" : "s")}. Sacrifice {(number == 1 ? "it" : "them")} at the beginning of the next end step.");
                    case "afflict": return Expand($"Whenever ~ becomes blocked, defending player loses {number} life.");
                    case "vanishing":
                        Suspend.AddVanishing(_behavior, number, text);
                        return true;
                    case "fading": return AddFading(text, number);
                    case "modular": return AddModular(text, number);
                    case "bushido": return Expand($"Whenever ~ blocks or becomes blocked, it gets +{number}/+{number} until end of turn.");
                    case "fabricate":
                        var servos = new CreateToken(Tokens.Creature("Servo", 1, 1, new string[0], "", new[] { "Artifact" }), number);
                        AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Conditional(
                            new Condition("it can get a counter", c => CardSet.Source.Find(c).Any(card => c.Game.CanGetCounters(card.InstanceId, CounterType.PlusOnePlusOne))),
                            new ModalChoice(PlayerSet.You, ($"Put {Wording.Count(number, "+1/+1 counter")} on it", new AddCounters(CardSet.Source, CounterType.PlusOnePlusOne, number)),
                                ($"Create {Wording.Count(number, "Servo")}", servos)), servos));
                        return true;
                    case "hideaway":
                        AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Hideaway(number));
                        return true;
                    case "crew":
                        _behavior.Activated.Add(new ActivatedAbility(text, new Cost { TapPower = number },
                            new Mode(text, new ChangeUntilEot(CardSet.Source, _ => new Modification { AddTypes = new[] { "Creature" } }))));
                        return true;
                }
                return false;
            }

            switch (name)
            {
                case "exalted": return costText == null && Expand("Whenever a creature you control attacks alone, that creature gets +1/+1 until end of turn.");
                case "evolve":
                    if (costText != null || !Expand("Whenever a creature you control enters, if that creature has greater power or toughness than ~, put a +1/+1 counter on ~.")) return false;
                    _behavior.Triggers[_behavior.Triggers.Count - 1].Keyword = name;
                    return true;
                case "battle cry": return costText == null && Expand("Whenever ~ attacks, each other attacking creature gets +1/+0 until end of turn.");
                case "living weapon": return Expand("When ~ enters, create a 0/0 black Phyrexian Germ creature token, then attach ~ to it.");
                case "for mirrodin!": return Expand("When ~ enters, create a 2/2 red Rebel creature token, then attach ~ to it.");
                case "mentor":
                    if (costText != null || !Expand("Whenever ~ attacks, put a +1/+1 counter on target attacking creature with lesser power.")) return false;
                    var mentor = _behavior.Triggers[_behavior.Triggers.Count - 1];
                    var mode = mentor.Modes[0];
                    _behavior.Triggers[_behavior.Triggers.Count - 1] = new TriggeredAbility(mentor.Text, mentor.When, new Mode(mode.Text, new Sequence(mode.Effect, Mentoring), mode.Targets.ToArray()));
                    return true;
                case "myriad":
                    AddTrigger(text, new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source), new Myriad());
                    return true;
                case "training":
                    // What is part of the event is only looked at when it happens, and not again when the ability resolves.
                    AddTrigger(text, new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source)
                    {
                        Fits = (e, c) => c.State.Combat?.Attackers.Any(a => a.CardId != c.Source.InstanceId && c.State.GetCard(a.CardId).Power > c.Source.Power) == true
                    }, new AddCounters(CardSet.Source, CounterType.PlusOnePlusOne, 1));
                    _behavior.Triggers[_behavior.Triggers.Count - 1].Keyword = name;
                    return true;
                case "dethrone":
                    AddTrigger(text, new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source)
                    {
                        Fits = (e, c) => c.State.Combat?.Attackers.Any(a => a.CardId == c.Source.InstanceId && a.Target.PlayerId is int id &&
                            c.State.LivingPlayers.All(p => p.Life <= c.State.GetPlayer(id).Life)) == true
                    }, new AddCounters(CardSet.Source, CounterType.PlusOnePlusOne, 1));
                    return true;
                case "melee":
                    AddTrigger(text, new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source), new ModifyStatsUntilEot(CardSet.Source, AttackedOpponents, AttackedOpponents));
                    return true;
                case "storm":
                    if (costText != null) return false;
                    AddTrigger(text, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new CopyOnStack(StackTargets.OfTrigger, SpellsBefore) { MayChooseTargets = true });
                    return true;
                case "cascade":
                    AddTrigger(text, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new DigForSpell(Amount.ManaValueOf(CardSet.TriggerCard).Plus(-1), isDiscover: false));
                    return true;
                case "undying":
                case "persist":
                    return AddReturningOnce(text, name == "undying" ? CounterType.PlusOnePlusOne : CounterType.MinusOneMinusOne);
                case "retrace":
                    if (!_isSpell) return false;
                    _behavior.CastingOptions.Add(new CastingOption("Retrace") { IsFromGraveyard = true, StaysAfterwards = true, Extra = new Cost { DiscardCount = 1, Discard = new CardFilter("land card", "Land") } });
                    return true;
                case "jump-start":
                    if (!_isSpell) return false;
                    _behavior.CastingOptions.Add(new CastingOption("Jump-start") { IsFromGraveyard = true, Extra = new Cost { DiscardCount = 1 } });
                    return true;
            }
            return costText != null && TryCostKeyword(name, costText, text);
        }

        private bool TryCostKeyword(string name, string costText, string text)
        {
            var cost = ParseCost(costText);
            if (cost == null) return false;
            // These costs pay for a spell, or for an ability in another zone, where the card is no permanent.
            if (name != "outlast" && name != "cumulative upkeep" && (cost.TapsSource || cost.SacrificesSource || cost.RemovesCounterType != null || (cost.HasX && !(_isSeldom && name == "warp")))) return false;
            var isPermanent = !_isSpell;
            switch (name)
            {
                case "outlast":
                    if (!isPermanent || cost.TapsSource) return false;
                    cost.TapsSource = true;
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, new AddCounters(CardSet.Source, CounterType.PlusOnePlusOne, 1))) { IsSorcerySpeed = true });
                    return true;

                case "cumulative upkeep":
                    return isPermanent && AddCumulativeUpkeep(cost, text);

                case "echo":
                    if (!isPermanent) return false;
                    AddTrigger(text, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }, new UnlessPays(PlayerSet.You, cost, new Sacrifice(CardSet.Source)),
                        new Condition("it came under your control since your last upkeep", c => c.Source.IsNewThisTurn));
                    return true;

                case "unearth":
                    if (!isPermanent) return false;
                    AddFromGraveyard(text, cost, new Sequence(new MoveToZone(CardSet.Source, ZoneType.Battlefield) { SelectsCards = true },
                        new ChangeUntilEot(CardSet.Selected, _ => new Modification { Keywords = new[] { Keyword.Haste } }) { Duration = Duration.Permanent },
                        new ExileWhenLeaving(CardSet.Selected),
                        new SetUpTrigger("Exile it.", new TriggerCondition(TriggerType.EndStep), new ExilePermanent(CardSet.Selected))));
                    return true;

                case "embalm":
                case "eternalize":
                    if (!isPermanent) return false;
                    cost.ExilesSource = true;
                    var changes = new CopyChanges { HasNoManaCost = true, Colors = new[] { name == "embalm" ? ManaType.W : ManaType.B } };
                    if (name == "eternalize") (changes.Power, changes.Toughness) = (4, 4);
                    changes.AddTypes.Add("Zombie");
                    AddFromGraveyard(text, cost, new CreateTokenCopy(CardSet.Source, 1, null, changes));
                    return true;

                case "transmute":
                    cost.DiscardsSource = true;
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, new SearchLibrary(new CardFilter("card with the same mana value")
                    {
                        Where = (card, context) => card.ManaValue == context.Remember(context.Source).ManaValue
                    }, ZoneType.Hand))) { Zone = ZoneType.Hand, IsSorcerySpeed = true });
                    return true;

                case "buyback":
                    if (isPermanent) return false;
                    _behavior.CastingOptions.Add(new CastingOption(Keyword.Buyback) { Extra = cost });
                    return true;

                case "escape":
                    _behavior.CastingOptions.Add(new CastingOption("Escape") { InsteadOfMana = cost.Mana, IsWithoutMana = cost.Mana == null, Extra = WithoutMana(cost), IsFromGraveyard = true, StaysAfterwards = true });
                    return true;

                case "spectacle":
                    AddAlternative("Spectacle", cost, new Condition("an opponent lost life this turn", c =>
                        c.State.History.Any(e => e.Type == TriggerType.LoseLife && e.PlayerId != c.ControllerId)));
                    return true;

                case "offspring":
                    if (!isPermanent) return false;
                    _behavior.CastingOptions.Add(new CastingOption("Offspring") { Extra = cost });
                    AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source),
                        new CreateTokenCopy(CardSet.Source, 1, null, new CopyChanges { Power = 1, Toughness = 1 }), Condition.CastWith("Offspring"));
                    return true;

                case "dash":
                    if (!isPermanent) return false;
                    AddAlternative("Dash", cost);
                    AddHasteWhenCastWith("Dash", text);
                    AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source),
                        new SetUpTrigger("Return it to its owner's hand.", new TriggerCondition(TriggerType.EndStep), new ReturnToHand(CardSet.Source)), Condition.CastWith("Dash"));
                    return true;

                case "blitz":
                    if (!isPermanent) return false;
                    AddAlternative("Blitz", cost);
                    AddHasteWhenCastWith("Blitz", text);
                    AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source),
                        new SetUpTrigger("Sacrifice it.", new TriggerCondition(TriggerType.EndStep), new Sacrifice(CardSet.Source)), Condition.CastWith("Blitz"));
                    AddTrigger(text, new TriggerCondition(TriggerType.Dies, TriggerSubject.Source), new DrawCards(PlayerSet.You, 1),
                        new Condition("its blitz cost was paid", c => CastingOption.Includes(c.Remember(c.Source).CastingOption, "Blitz")));
                    return true;

                case "warp":
                    if (!isPermanent) return false;
                    AddAlternative("Warp", cost);
                    _behavior.CastingOptions[_behavior.CastingOptions.Count - 1].IsOnlyFromHand = true;
                    AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new SetUpTrigger("Exile it. You may cast it on a later turn.",
                        new TriggerCondition(TriggerType.EndStep), new Sequence(new ExilePermanent(CardSet.Source) { SelectsCards = true },
                            new AllowPlaying(CardSet.Selected, Duration.Permanent) { OnlySpells = true, IsForLaterTurns = true })), Condition.CastWith("Warp"));
                    return true;
            }
            return false;
        }

        private static readonly Amount SpellsBefore = new Amount("the spells cast before it this turn",
            c => c.State.History.TakeWhile(e => e != c.Trigger).Count(e => e.Type == TriggerType.CastSpell));

        /// <summary>For melee. Only what was declared counts, but also when the attacker or that player is gone by now.</summary>
        private static readonly Amount AttackedOpponents = new Amount("the opponents you attacked this combat", c => c.Controller.AttacksInThisCombat.Select(a => a.PlayerId).Distinct().Count());

        /// <summary>"Whenever equipped creature mentors a creature" (702.134c).</summary>
        private static readonly Effect Mentoring = new Act(c =>
        {
            foreach (var card in CardSet.Target(0).Find(c)) c.Game.Report(new TriggerEvent(TriggerType.Mentors) { Card = c.Source, Source = card, PlayerId = c.ControllerId });
        });

        /// <summary>Reads the sentences that a keyword stands for.</summary>
        private bool Expand(params string[] lines) => lines.All(line =>
        {
            _scope = new Scope();
            return TryLine(line);
        });

        private void AddTrigger(string text, TriggerCondition when, Effect effect, Condition condition = null) =>
            _behavior.Triggers.Add(new TriggeredAbility(text, when, new Mode(text, effect)) { Condition = condition, IsForLater = effect is SetUpTrigger });

        private void AddFromGraveyard(string text, Cost cost, Effect effect) =>
            _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, effect)) { Zone = ZoneType.Graveyard, IsSorcerySpeed = true });

        private void AddAlternative(string name, Cost cost, Condition condition = null) => _behavior.CastingOptions.Add(new CastingOption(name)
        {
            InsteadOfMana = cost.Mana, IsWithoutMana = cost.Mana == null, Extra = WithoutMana(cost), Condition = condition
        });

        private void AddHasteWhenCastWith(string option, string text) => _behavior.Statics.Add(new StaticAbility(text)
        {
            AppliesTo = TriggerSubject.Source, Change = new Modification { Keywords = new[] { Keyword.Haste } }, Condition = new Condition("cast with " + option, c => CastingOption.Includes(c.Source.CastingOption, option))
        });

        /// <summary>Lasts one turn longer than vanishing: it is only sacrificed when there is nothing left to remove.</summary>
        private bool AddFading(string text, int number)
        {
            const string counter = "fade";
            if (_behavior.Enters?.CounterType != null) return false;
            _behavior.Enters = _behavior.Enters ?? new EntersRule();
            (_behavior.Enters.CounterType, _behavior.Enters.CounterCount) = (counter, number);
            var isEmpty = new Condition("it has no counters left", c => c.Source.GetCounters(counter) == 0);
            AddTrigger(text, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }, new Conditional(isEmpty, new Sacrifice(CardSet.Source), new RemoveCounters(CardSet.Source, counter, 1)));
            return true;
        }

        private bool AddModular(string text, int number)
        {
            if (_behavior.Enters?.CounterType != null) return false;
            _behavior.Enters = _behavior.Enters ?? new EntersRule();
            (_behavior.Enters.CounterType, _behavior.Enters.CounterCount) = (CounterType.PlusOnePlusOne, number);
            var counters = Amount.CountersOn(CardSet.TriggerCard, CounterType.PlusOnePlusOne);
            var filter = new CardFilter("artifact creature") { AllOf = new[] { "Artifact", "Creature" } };
            _behavior.Triggers.Add(new TriggeredAbility(text, new TriggerCondition(TriggerType.Dies, TriggerSubject.Source),
                new Mode(text, new OptionalMay("Put ~'s +1/+1 counters on target artifact creature?", new AddCounters(CardSet.Target(), CounterType.PlusOnePlusOne, counters)), new TargetSpec("target artifact creature", filter))));
            return true;
        }

        /// <summary>Undying and persist: it comes back once, with a counter that stops it from doing so again.</summary>
        private bool AddReturningOnce(string text, string counter)
        {
            AddTrigger(text, new TriggerCondition(TriggerType.Dies, TriggerSubject.Source), EnterWith.Create(new MoveToZone(CardSet.TriggerCard, ZoneType.Battlefield), counter, 1),
                new Condition($"it had no {counter} counters", c => !c.Remember(c.Source).Counters.TryGetValue(counter, out var n) || n == 0));
            return true;
        }

        private bool AddCumulativeUpkeep(Cost cost, string text)
        {
            var (mana, life) = (cost.Mana, cost.Life);
            cost.Mana = null;
            cost.Life = 0;
            // Other costs, such as "draw a card", cannot simply be multiplied.
            if (cost.Text.Length > 0 || (mana == null && life == 0)) return false;
            Cost CostFor(int count) => new Cost { Mana = mana == null ? null : Enumerable.Repeat(mana, count - 1).Aggregate(mana, (total, more) => total.Plus(more)), Life = life * count };
            AddTrigger(text, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }, new CumulativeUpkeep(CostFor));
            return true;
        }

        /// <summary>"Has flying and myriad": simple keywords are granted as they are, and others with the abilities that they stand for.</summary>
        private static bool GrantKeywords(string text, Modification change)
        {
            var keywords = new List<string>();
            CardBehavior abilities = null;
            foreach (var part in Regex.Split(text.Trim(), @", and |, | and (?!from)", Options))
            {
                if (ParseKeywords(part) is string[] simple)
                {
                    keywords.AddRange(simple);
                    continue;
                }
                var granted = Grantable.IsMatch(part) ? ParseQuoted(part) : null;
                if (granted == null) return false;
                abilities = abilities ?? new CardBehavior();
                abilities.Include(granted);
            }
            change.Keywords = keywords.ToArray();
            if (abilities != null) change.Abilities = abilities;
            return true;
        }
    }
}

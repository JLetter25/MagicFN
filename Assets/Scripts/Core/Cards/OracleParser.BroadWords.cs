using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Kinds of sentences that each stopped several cards: abilities for spells and for cards that are not on the battlefield, keywords
    // with "X, where X is", other costs for cumulative upkeep, "as though it had flash if", "destroy the rest", and "all colors".
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] BroadRewords = new[]
        {
            (@"\bcreature tokens? that(?:'s| are) all colors\b", "creature token that's white, blue, black, red, and green"),
            (@"\b(create an? (?:tapped )?\d+/\d+) ([A-Z][A-Za-z ]*?creature token) that's white, blue, black, red, and green\b", "$1 white, blue, black, red, and green $2"),
            (@"\b(Equipped creature has [a-z ]+?) and mobilize X, where X is its power\.",
                "$1 and \"Whenever this creature attacks, create X tapped and attacking 1/1 red Warrior creature tokens, where X is this creature's power. Sacrifice them at the beginning of the next end step.\""),
            (@"^~ has bushido X, where X is ([^.]+)\.$", "Whenever ~ blocks or becomes blocked, it gets +X/+X until end of turn, where X is $1."),
            (@"^~ has ward \{X\}, where X is ([^.]+)\.$", "Whenever ~ becomes the target of a spell or ability an opponent controls, counter that spell or ability unless its controller pays {X}, where X is $1."),
            (@"\binvestigate an additional time\.", "investigate."),
            (@"\bgets an additional poison counter\b", "gets a poison counter"),
            (@"\b([Tt]arget creature|[Ee]nchanted creature)'s owner shuffles it into their library\.", "shuffle $1 into its owner's library."),
            (@"\bexplores, then it explores again\.", "explores. It explores."),
            (@"\bcreate (a [A-Z][a-z]+ token), (a [A-Z][a-z]+ token), and (a [A-Z][a-z]+ token)\.", "create $1 and $2. Create $3."),
            (@"\bwith one or more creatures, untap up to X lands, where X is the greatest power among those creatures\.", ", untap up to X lands, where X is the greatest power among attacking creatures you control."),
            (@"\bEach opponent sacrifices a creature they control with the greatest power\.", "Each opponent sacrifices a creature with the greatest power among creatures they control."),
            (@"\bif your life total is less than your starting life total, it becomes equal to your starting life total\.", "if your life total is less than your starting life total, your life total becomes your starting life total."),
            (@"\bTwo target creatures each get ([+-]\d+/[+-]\d+) and gain\b", "Two target creatures get $1 and gain"),
            (@"\bwould be put into their graveyard, exile it instead\.", "would be put into a graveyard, exile it instead."),
            (@"\b(put an? [+-]1/[+-]1 counter on [^.,]+?) and (an? [a-z]+ counter on ~)\.", "$1. Put $2."),
            (@"\bthe next (instant or sorcery|instant|sorcery|creature) spell you cast this turn has storm\.",
                "when you next cast an $1 spell this turn, copy it for each spell cast before it this turn. You may choose new targets for the copies."),
            (@"\bdestroy ([^.,]+?)\. Its controller investigates\.", "destroy $1. Its controller creates a Clue token."),
            (@"\byou create an? ([A-Z][a-z]+) token for each\b", "create a $1 token for each"),
            (@"\bChoose (first strike|vigilance)\b", "Choose $1"),
            (@"\btransform (~|it) at the beginning of the next upkeep\b", "transform $1 at the beginning of the next turn's upkeep"),
            (@"\bdraw two cards, then draw another card if the sacrificed permanent was a commander\.", "draw two cards. If the sacrificed permanent was a commander, draw a card."),
            (@"^Gain control of each ([^.]+)\.$", "Gain control of all $1."),
            (@"\bNinjas you control have lifelink\.$", "Ninjas you control have lifelink."),
            (@"\bit's bargained\.$", "it was bargained."),
            (@"^(Until end of turn, )double target creature's power X times\.$", "Double target creature's power until end of turn X times."),
            (@"^(Exile all opponents' graveyards), then create ", "$1. Create ")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex AnnihilatorX = new Regex("^~ has annihilator X, where X is (?<x>[^.]+)\\.$", Options);
        private static readonly Regex FlashIf = new Regex(@"^You may cast ~ as though it had flash if (?:it targets (?<what>an? [^.]+)|X is (?<n>\d+) or less)\.$", Options);
        private static readonly Regex UpkeepOtherwise = new Regex("^Cumulative upkeep(?:—| )(?<what>[^.]+)\\.$", Options);
        private static readonly Regex OnlyFromGraveyard = new Regex("^You may cast ~ from your graveyard, but not from anywhere else\\.$", Options);
        private static readonly Regex BargainedCostsLess = new Regex(@"^~ costs \{(?<n>\d+)\} less to cast if it was bargained\.$", Options);
        private static readonly Regex ColoredCostsLess = new Regex(@"^~ costs (?<cost>(?:\{[WUBRG]\})+) less to cast if (?<if>[^.]+)\.$", Options);
        private static readonly Regex TurnedByTurn = new Regex(@"^(?<who>Equipped creature|Enchanted creature|~) (?<one>has [a-z ]+?) during your turn\. Otherwise, (?:it|~) (?<two>has [a-z ]+)\.$", Options);
        private static readonly Regex TwoLooks = new Regex(@"^(?<who>Equipped creature|Enchanted creature) (?<one>gets [^,]+, has [a-z ]+), and (?<two>is an? [a-z]+ [A-Z][a-z]+)\.$", Options);
        private static readonly Regex BeholdsToEnter = new Regex(@"^As ~ enters, you may behold an? (?<type>[A-Z][a-z]+)\. If you don't, ~ enters tapped\.$", Options);
        private static readonly Regex UncounterableIf = new Regex(@"^If (?<if>[^,.]+), ~ can't be countered and the damage can't be prevented\.$", Options);
        private static readonly Regex GivenElsewhere = new Regex(
            @"^(?:Each )?(?<what>[A-Za-z ,]+? cards?) in (?<where>your hand|your graveyard|each player's hand) (?:has|have) (?<ability>(?:[a-z]*cycling|unearth|dredge|miracle) [^.]+)\.$", Options);
        private static readonly Regex GivenCasualty = new Regex(@"^(?:Each )?(?<what>[A-Za-z ,]*?spells?) you cast (?:has|have) casualty (?<n>\d+)\.$", Options);
        private static readonly Regex GivenRipple = new Regex(@"^Spells you cast have ripple (?<n>\d+)\.$", Options);
        private static readonly Regex GivenDemonstrate = new Regex(@"^(?<what>[A-Za-z ,]*?spells) you cast have demonstrate\.$", Options);

        private bool TryBroadLine(string line)
        {
            var match = AnnihilatorX.Match(line);
            if (match.Success)
            {
                _scope.Mention(CardSet.Source);
                var x = ParseExpression(match.Groups["x"].Value);
                if (x == null) return false;
                AddTrigger(line, new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source), new Sacrifice(PlayerSet.TriggerPlayer, x, new CardFilter("permanent")));
                return true;
            }
            match = FlashIf.Match(line);
            if (match.Success)
            {
                var option = new CastingOption("As though it had flash")
                {
                    IsAnyTime = true, Condition = new Condition("a sorcery can't be cast now", c => !ActionRules.IsSorceryTime(c.State, c.Controller))
                };
                if (match.Groups["n"].Success) option.MaximumX = int.Parse(match.Groups["n"].Value);
                else if (Regex.IsMatch(match.Groups["what"].Value, "^a commander$", Options)) option.OnlyTargets = new CardFilter("a commander") { Where = (card, _) => card.IsCommander };
                else if ((option.OnlyTargets = ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options))) == null) return false;
                _behavior.CastingOptions.Add(option);
                return true;
            }
            if (OnlyFromGraveyard.IsMatch(line))
            {
                _behavior.CastOnlyIf = And(_behavior.CastOnlyIf, new Condition("it is in your graveyard", c => c.Source.Zone == ZoneType.Graveyard || c.Source.Zone == ZoneType.Stack));
                return TryRareEntersLine("You may cast ~ from your graveyard.");
            }
            match = BargainedCostsLess.Match(line);
            if (match.Success)
            {
                var bargain = _behavior.CastingOptions.FirstOrDefault(o => o.Name == "Bargain");
                if (bargain == null || bargain.CostsLess != null) return false;
                bargain.CostsLess = int.Parse(match.Groups["n"].Value);
                return true;
            }
            match = ColoredCostsLess.Match(line);
            if (match.Success)
            {
                var condition = ParseCondition(match.Groups["if"].Value);
                if (condition == null || _behavior.ColoredCostsLess != null) return false;
                _behavior.ColoredCostsLess = (ManaCost.Parse(match.Groups["cost"].Value), condition);
                return true;
            }
            match = TurnedByTurn.Match(line);
            if (match.Success)
            {
                var who = match.Groups["who"].Value;
                return TryBoth($"{who} {match.Groups["one"].Value} as long as it's your turn.", $"{who} {match.Groups["two"].Value} as long as it's not your turn.");
            }
            match = TwoLooks.Match(line);
            if (match.Success)
            {
                var who = match.Groups["who"].Value;
                return TryBoth($"{who} {match.Groups["one"].Value.Replace(", has", " and has")}.", $"{who} {match.Groups["two"].Value}.");
            }
            match = BeholdsToEnter.Match(line);
            if (match.Success)
            {
                var type = ParseType(match.Groups["type"].Value);
                if (type == null || _behavior.Enters != null) return false;
                _behavior.Enters = new EntersRule { IsTapped = true, IsBeheld = true, RevealToEnterUntapped = new CardFilter(type, type) };
                return true;
            }
            match = UncounterableIf.Match(line);
            if (match.Success && _isSpell) return (_behavior.IsSureIf = ParseCondition(match.Groups["if"].Value)) != null;
            return TryGivenLine(line);
        }

        /// <summary>Abilities that a permanent gives to spells, and to cards in a hand or a graveyard.</summary>
        private bool TryGivenLine(string line)
        {
            var match = GivenElsewhere.Match(line);
            if (match.Success)
            {
                var filter = ParsePileCards(Regex.Replace(match.Groups["what"].Value, "cards$", "card"));
                var abilities = filter == null ? null : ParseGiven(match.Groups["ability"].Value);
                if (abilities == null) return false;
                var where = match.Groups["where"].Value.ToLowerInvariant();
                _behavior.Statics.Add(new StaticAbility(line)
                {
                    GivesElsewhere = new GivenAbilities(filter, where.EndsWith("graveyard", StringComparison.Ordinal) ? ZoneType.Graveyard : ZoneType.Hand, where.StartsWith("each", StringComparison.Ordinal), abilities)
                });
                return true;
            }
            match = GivenCasualty.Match(line);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                if (spells == null) return false;
                var filter = spells.Value.Filter ?? new CardFilter("spells");
                _behavior.Statics.Add(new StaticAbility(line) { Rule = new RuleChange(RuleType.SpellsHaveKeyword) { Player = Side.You, Cards = filter, Keyword = "Casualty", Number = int.Parse(match.Groups["n"].Value) } });
                var when = new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, filter)
                {
                    // A spell with casualty of its own copies itself.
                    Player = Side.You, Fits = (e, _) => e.Item?.CastingOption == GivenCasualtyName
                };
                _behavior.Triggers.Add(new TriggeredAbility(line, when, new Mode(line, new CopyOnStack(StackTargets.OfTrigger) { MayChooseTargets = true })));
                return true;
            }
            match = GivenRipple.Match(line);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                _behavior.Triggers.Add(new TriggeredAbility(line, new TriggerCondition(TriggerType.CastSpell) { Player = Side.You }, new Mode(line, new Script(c => BroadScripts.Ripple(c, n)))));
                return true;
            }
            match = GivenDemonstrate.Match(line);
            if (!match.Success) return false;
            var cast = ParseSpells(match.Groups["what"].Value);
            if (cast == null) return false;
            _behavior.Triggers.Add(new TriggeredAbility(line, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, cast.Value.Filter ?? new CardFilter("spells")) { Player = Side.You }, new Mode(line, new Demonstrate())));
            return true;
        }

        /// <summary>The way to cast a spell with casualty from a permanent, which has to be told apart from the casualty of the card itself.</summary>
        internal const string GivenCasualtyName = "Casualty for another card";

        /// <summary>A keyword that only works in a hand or graveyard. It is read as if it stood on a creature card.</summary>
        private static CardBehavior ParseGiven(string text)
        {
            var parser = new OracleParser("", "", "Creature");
            parser.ParseLine(text);
            parser.WriteNames("that card");
            return parser._behavior.UnimplementedLines.Count == 0 ? parser._behavior : null;
        }

        /// <summary>"Cumulative upkeep—Add {R}": a cost that is something to do, once for each age counter.</summary>
        private bool AddUnusualUpkeep(string line, string what)
        {
            Func<int, Cost> cost = null;
            Effect effect = null;
            var sacrifice = Regex.Match(what, "^sacrifice an? (?<noun>.+)$", Options);
            if (sacrifice.Success)
            {
                var filter = ParseThings(sacrifice.Groups["noun"].Value);
                if (filter == null) return false;
                cost = n => new Cost { Sacrifice = filter, SacrificeCount = n };
            }
            else if (Regex.IsMatch(what, "^an opponent gains 1 life$", Options)) effect = new Script(BroadScripts.OpponentGainsLife) { Needs = c => PlayerSet.Opponents.Find(c).Any(c.State.CanGainLife) };
            else
            {
                var mana = Regex.Match(what, @"^add (?<mana>(?:\{[WUBRGC]\})+)$", Options);
                if (!mana.Success) return false;
                effect = ParseClause(what);
            }
            if (cost == null && effect == null) return false;
            AddTrigger(line, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You },
                cost != null ? new CumulativeUpkeep(cost) : (Effect)new Script(c => BroadScripts.UpkeepByDoing(c, UpperFirst(what), effect)));
            return true;
        }

        // ---------------------------------------------------------------- Amounts, conditions and players

        private Amount ParseBroadAmount(string text)
        {
            var match = Regex.Match(text, @"^(?<what>the number of .+?) minus (?<n>\d+)$", Options);
            if (match.Success)
            {
                var count = ParseExpression(match.Groups["what"].Value);
                var less = int.Parse(match.Groups["n"].Value);
                return count == null ? null : new Amount(text, c => Math.Max(0, count.Evaluate(c) - less));
            }
            if (Regex.IsMatch(text, "^the greatest power among creature cards exiled this way$", Options))
            {
                return new Amount(text, c => c.MovedCards.Where(m => m.To == ZoneType.Exile && m.Card.Looks.HasType("Creature")).Select(m => m.Card.Power).DefaultIfEmpty(0).Max());
            }
            if (Regex.IsMatch(text, "^the total life lost by all players this turn$", Options)) return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.LoseLife).Sum(e => e.Amount));
            if (Regex.IsMatch(text, "^the number of colors that (?:spell|permanent|creature) is$", Options) && (_scope.That ?? _scope.It) is CardSet colored)
            {
                return new Amount(text, c => colored.Recall(c).Take(1).Sum(o => o.Effective.Colors.Count(color => color != ManaType.C)));
            }
            return null;
        }

        private Amount ParseBroadCount(string text)
        {
            if (Regex.IsMatch(text, "^creatures? that convoked (?:it|~)$", Options)) return new Amount(text, c => c.Source.ConvokedBy);
            if (Regex.IsMatch(text, "^spells? they've cast this turn$", Options) && _scope.ThatPlayer is PlayerSet caster)
            {
                return new Amount(text, c => caster.Find(c).Take(1).Sum(p => c.State.History.Count(e => e.Type == TriggerType.CastSpell && e.PlayerId == p.PlayerId)));
            }
            if (Regex.IsMatch(text, "^players? being attacked$", Options))
            {
                return new Amount(text, c => c.State.Combat?.Attackers.Select(a => a.Target.PlayerId).Where(p => p != null).Distinct().Count() ?? 0);
            }
            if (Regex.IsMatch(text, "^opponents? who controls? fewer creatures than you$", Options))
            {
                return new Amount(text, c => PlayerSet.Opponents.Find(c).Count(p => p.Battlefield.Count(o => o.IsCreature) < c.Controller.Battlefield.Count(o => o.IsCreature)));
            }
            if (Regex.IsMatch(text, "^Auras? you controlled that (?:was|were) attached to it$", Options) && _scope.It is CardSet it)
            {
                return new Amount(text, c => it.Find(c).Take(1).Sum(o => c.Remember(o).Attachments.Count(a => a.Type == "Aura" && a.ControllerId == c.ControllerId)));
            }
            return null;
        }

        private Condition ParseBroadCondition(string text)
        {
            var paid = Regex.Match(text, @"^the (?<cost>(?:\{[^}]+\})+) cost was paid$", Options);
            if (paid.Success && _behavior.CastingOptions.Any(o => o.Name == "Alternative cost" && o.InsteadOfMana?.Text == paid.Groups["cost"].Value)) return Condition.CastWith("Alternative cost");
            if (Regex.IsMatch(text, "^(?:~|this spell) was cast from your hand$", Options)) return new Condition(text, c => c.Item?.IsFromHandOf(c.ControllerId) == true);
            if (Regex.IsMatch(text, "^the sacrificed (?:permanent|creature) was a commander$", Options)) return new Condition(text, c => CardSet.Sacrificed.Recall(c).Any(o => o.IsCommander));
            if (Regex.IsMatch(text, "^(?:~|it) entered this turn$", Options) && _scope.This?.Text == CardSet.Source.Text) return new Condition(text, c => c.Source.Zone == ZoneType.Battlefield && c.State.History.Any(e => e.Type == TriggerType.EntersBattlefield && e.Card == c.Source));
            if (Regex.IsMatch(text, "^enchanted creature is attacking alone$", Options))
            {
                return new Condition(text, c => c.State.Combat?.Attackers.Count() == 1 && c.State.Combat.Attackers.Any(a => a.CardId == c.Source.AttachedToId));
            }
            if (Regex.IsMatch(text, "^a player has no cards in hand$", Options)) return new Condition(text, c => c.State.LivingPlayers.Any(p => p.Hand.Count == 0));
            var size = Regex.Match(text, @"^its power is (?<n>\d+) or greater$", Options);
            if (size.Success && _scope.It == null) return new Condition(text, c => c.Source.Power >= int.Parse(size.Groups["n"].Value));
            var value = Regex.Match(text, "^its mana value is X$", Options);
            if (value.Success && _hasX && _scope.It is CardSet it) return new Condition(text, c => it.Recall(c).Any(o => o.ManaValue == c.X));
            var either = Regex.Match(text, "^you control (?<one>an? [A-Za-z ]+?) or (?<two>an? [A-Za-z ]+)$", Options);
            if (!either.Success) return null;
            var (one, two) = (ParseCondition("you control " + either.Groups["one"].Value), ParseCondition("you control " + either.Groups["two"].Value));
            return one == null || two == null ? null : new Condition(text, c => one.IsMet(c) || two.IsMet(c));
        }

        private PlayerSet ParseBroadPlayers(string text)
        {
            if (Regex.IsMatch(text, "^each of its controller's opponents$", Options) && _scope.It is CardSet it)
            {
                return new PlayerSet(text, c => it.Find(c).Take(1).Select(o => c.Remember(o).ControllerId).SelectMany(id => c.State.LivingPlayers.Where(p => p.PlayerId != id)).ToList());
            }
            return null;
        }

        private List<TriggerCondition> ParseBroadEvent(string text)
        {
            var match = Regex.Match(text, @"^you roll a natural (?<n>\d+)$", Options);
            if (!match.Success) return null;
            var n = int.Parse(match.Groups["n"].Value);
            return One(new TriggerCondition(TriggerType.RollsDie) { Player = Side.You, Fits = (e, _) => e.Die.Natural == n });
        }

        // ---------------------------------------------------------------- Kinds of cards

        private static readonly Regex BroadQualifier = new Regex(@"^(?<noun>.+?) (?:(?<hurt>that dealt damage to you this turn)|(?<new>that didn't enter this turn)|" +
            @"(?<attacks>that's attacking you)(?<walker> or a planeswalker you control)?|not named (?<name>~)|(?<owned>you own and control))$", Options);

        private bool AddBroadQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var adjective = Regex.Match(text, "^(?<other>(?:other |another )?)(?<which>noncommander|unblocked) (?<noun>.+)$", Options);
            if (adjective.Success)
            {
                if (adjective.Groups["which"].Value.Equals("noncommander", StringComparison.OrdinalIgnoreCase)) conditions.Add((card, _) => !card.IsCommander);
                else conditions.Add((card, c) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId && !a.IsBlocked) == true && c.State.Step >= TurnStep.DeclareBlockers);
                text = adjective.Groups["other"].Value + adjective.Groups["noun"].Value;
                return true;
            }
            var match = BroadQualifier.Match(text);
            if (!match.Success) return false;
            if (match.Groups["hurt"].Success) conditions.Add((card, c) => c.State.History.Any(e => e.Type == TriggerType.DealsDamage && e.IsAbout(card) && e.PlayerId == c.ControllerId && !e.IsAllDamage));
            else if (match.Groups["new"].Success) conditions.Add((card, c) => !c.State.History.Any(e => e.Type == TriggerType.EntersBattlefield && e.Card == card));
            else if (match.Groups["owned"].Success) conditions.Add((card, c) => card.OwnerId == c.ControllerId && card.ControllerId == c.ControllerId);
            else if (match.Groups["name"].Success)
            {
                // The name that is printed there, also when the card has another one by now.
                var name = _name;
                conditions.Add((card, _) => !card.IsNamed(name));
            }
            else
            {
                var orWalker = match.Groups["walker"].Success;
                conditions.Add((card, c) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId && (a.Target.PlayerId == c.ControllerId ||
                    (orWalker && a.Target.CardId is int id && c.State.GetCard(id) is CardInstance walker && walker.IsPlaneswalker && walker.ControllerId == c.ControllerId))) == true);
            }
            text = match.Groups["noun"].Value;
            return true;
        }

        // ---------------------------------------------------------------- Whole passages

        private static readonly string[] ColorNames = { "white", "blue", "black", "red", "green" };

        private static readonly Rule[] BroadPassages =
        {
            // Each color is read as a mode of its own.
            new Rule(@"(?<before>(?:Return|Destroy|Exile|Tap) (?:all|each) )(?<what>permanents|creatures|artifacts|enchantments)(?<of> of the color of your choice)(?<after>[^.]*\.)(?<rest>.*)", (p, m) =>
            {
                var modes = new List<(string, Effect)>();
                foreach (var color in ColorNames)
                {
                    var effect = p.Try(() => p.ParseEffect($"{m.Groups["before"].Value}{color} {m.Groups["what"].Value}{m.Groups["after"].Value}"));
                    if (effect == null) return null;
                    modes.Add((UpperFirst(color), effect));
                }
                return p.Then(m, new ModalChoice(PlayerSet.You, modes.ToArray()));
            }),
            new Rule(@"Choose up to one creature\. (?:Destroy|(?<exile>Exile)) the rest\.", (p, m) => new Script(c => BroadScripts.SpareOne(c, spared =>
            {
                var rest = new CardSet("the rest", x => x.State.Battlefield.Where(o => o.IsCreature && o != spared).ToList());
                return m.Groups["exile"].Success ? new ExilePermanent(rest) : (Effect)new DestroyPermanent(rest);
            }))),
            new Rule(@"You may choose a creature\. ~ deals (?<n>\d+) damage to each creature not chosen this way\.", (p, m) =>
            {
                var n = int.Parse(m.Groups["n"].Value);
                return new Script(c => BroadScripts.SpareOne(c, spared => new DealDamage(n, new CardSet("the rest", x => x.State.Battlefield.Where(o => o.IsCreature && o != spared).ToList()))));
            }),
            new Rule(@"Sacrifice (?<what>an? [^.,]+?|another [^.,]+?)\. If you can't, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var does = p.ParseSentence("Sacrifice " + m.Groups["what"].Value);
                var filter = does == null ? null : p.ParseThings(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                var then = filter == null ? null : p.ParseSentence(m.Groups["then"].Value);
                if (then == null) return null;
                return p.Then(m, new Conditional(new Condition("there is something to sacrifice", c => c.Controller.Battlefield.Any(o => filter.Matches(o, c) && o.CanBeSacrificed)), does, then));
            }),
            new Rule(@"Double target creature's power until end of turn X times\.", (p, m) =>
            {
                var once = p.ParseSentence("Double target creature's power until end of turn.");
                p._scope.UsesX = true;
                return once == null ? null : new Repeat(Amount.X, once);
            }),
            new Rule(@"Draw (?<n>[a-z]+) cards, then choose X cards in your hand and discard the rest\.", (p, m) =>
            {
                var n = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                p._scope.UsesX = true;
                return n < 1 ? null : new Sequence(new DrawCards(PlayerSet.You, n), new DiscardCards(PlayerSet.You, new Amount("the rest", c => Math.Max(0, c.Controller.Hand.Count - c.X))));
            }),
            new Rule(@"Search your library and graveyard for five cards and exile the rest\. Put the chosen cards on top of your library in any order\.(?<rest>.*)", (p, m) => p.Then(m, new Script(BroadScripts.KeepFive))),
            new Rule(@"Gain control of all commanders\. Put all commanders from the command zone onto the battlefield under your control\.", (p, m) =>
                new Sequence(p.ParseSentence("Gain control of all commanders."), new Script(BroadScripts.TakeCommanders))),
            new Rule(@"Counter (?<what>target [^.]*?spell) unless its controller discards their hand\.", (p, m) =>
            {
                var target = p.ParseCards(m.Groups["what"].Value);
                return target == null ? null : new UnlessPays(PlayerSet.ControllerOf(target), new Cost { DiscardsHand = true }, new CounterSpell(target));
            }),
            new Rule(@"~ deals X plus (?<n>\d+) damage to (?<whom>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var before = p._scope.X;
                p._scope.X = (before ?? Amount.X).Plus(int.Parse(m.Groups["n"].Value));
                var effect = p.ParseSentence($"~ deals X damage to {m.Groups["whom"].Value}.");
                p._scope.X = before;
                p._scope.UsesX = true;
                return p.Then(m, effect);
            }),
            new Rule(@"Each player mills (?<n>[a-z]+) cards\. Put an? (?<what>[^.]*?card[^.]*?) from among the milled cards onto the battlefield under your control\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value);
                var n = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return filter == null || n < 1 ? null : new Sequence(new Mill(PlayerSet.Everyone, n) { SelectsCards = true }, new Script(c => BroadScripts.PutMilled(c, filter)));
            }),
            new Rule(@"Exile all other spells and counter all abilities\.", (p, m) => new Act(BroadScripts.ClearTheStack)),
            new Rule(@"Add (?<mana>[^.]+)\. You can cast only one more spell this turn\.", (p, m) =>
            {
                var mana = p.ParseSentence("Add " + m.Groups["mana"].Value + ".");
                return mana == null ? null : new Sequence(mana, new Act(c => c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("You can cast only one more spell this turn.")
                {
                    Rule = new RuleChange(RuleType.SpellLimit) { Player = Side.You, Number = 1 + c.State.History.Count(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId) }
                }, Duration.EndOfTurn)));
            })
        };

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex AttachesMany = new Regex(@"^(?<may>you may )?attach (?<what>any number of target Equipment(?: you control)?) to (?<to>it|~)$", Options);
        private static readonly Regex DealsToThree = new Regex(@"^(?<from>~|it) deals (?<n>\d+) damage to each of up to three targets$", Options);
        private static readonly Regex DealsToHurt = new Regex(@"^~ deals (?<n>\d+) damage to any target that was dealt damage this turn$", Options);
        private static readonly Regex DiscardsAndDraws = new Regex("^(?<who>each player|target player|you) discards? any number of cards, then draws? that many cards$", Options);
        private static readonly Regex OwnersOther = new Regex("^target player other than ~'s owner gains control of (?:it|~)$", Options);
        private static readonly Regex LosesCountersAll = new Regex("^(?<who>each opponent|target player|target opponent) loses all counters$", Options);
        private static readonly Regex BothUnblockable = new Regex("^~ and (?<more>up to one other target creature) can't be blocked this turn$", Options);
        private static readonly Regex LifeBecomesCount = new Regex("^each player's life total becomes the number of (?<what>creatures|lands|permanents) they control$", Options);
        private static readonly Regex TheirSacrifice = new Regex("^enchanted (?:permanent|creature|artifact|land)'s controller sacrifices it$", Options);
        private static readonly Regex MovesAnyNumber = new Regex(@"^you may move any number of \+1/\+1 counters from ~ onto (?<cards>(?:another )?target creature)$", Options);
        private static readonly Regex ReturnsBoth = new Regex("^return ~ and (?<card>target land card from your graveyard) to the battlefield tapped$", Options);
        private static readonly Regex CountersLoyalty = new Regex("^counter target loyalty ability of a planeswalker$", Options);
        private static readonly Regex GrowsPerBlocker = new Regex(@"^(?<cards>it|that creature) gets \+(?<p>\d+)/\+(?<t>\d+) until end of turn for each creature blocking it$", Options);
        private static readonly Regex HalfXRadiation = new Regex("^you get half X rad counters, rounded up$", Options);
        private static readonly Regex DrawsPower = new Regex("^(?<who>target player|you) draws? 2ˣ cards$", Options);
        private static readonly Regex AttachedReturn = new Regex("^return ~ from your graveyard to the battlefield attached to (?<cards>target creature)$", Options);
        private static readonly Regex NextAnyTime = new Regex("^the next (?<what>[a-z ]+?spell) you cast this turn can be cast as though it had flash$", Options);
        private static readonly Regex JustRolls = new Regex(@"^roll a d(?<n>\d+)$", Options);

        private Effect ParseBroadSentence(string text)
        {
            var match = AttachesMany.Match(text);
            if (match.Success)
            {
                var to = match.Groups["to"].Value == "~" ? _scope.This : _scope.It;
                var what = to == null ? null : ParseCards(match.Groups["what"].Value);
                if (what == null) return null;
                return new Act(c =>
                {
                    var host = to.Find(c).FirstOrDefault();
                    if (host == null) return;
                    foreach (var equipment in what.Find(c).ToList()) c.Game.Attach(equipment.InstanceId, host.InstanceId);
                });
            }
            match = DealsToThree.Match(text);
            if (match.Success)
            {
                if (match.Groups["from"].Value != "~" && _scope.It != null && _scope.It.Text != CardSet.Source.Text) return null;
                var first = _scope.Targets.Count;
                for (var i = 0; i < 3; i++)
                {
                    var target = TargetSpec.AnyTarget;
                    (target.IsOptional, target.IsDistinct) = (true, true);
                    _scope.Targets.Add(target);
                }
                var n = int.Parse(match.Groups["n"].Value);
                return new Act(c => c.Game.DealDamage(c.Source.InstanceId, c.Targets.Skip(first).Take(3).Where(t => !t.IsNone).ToList(), n));
            }
            match = DealsToHurt.Match(text);
            if (match.Success)
            {
                _scope.Targets.Add(new TargetSpec("any target that was dealt damage this turn", new CardFilter("any target that was dealt damage", "Creature", "Planeswalker", "Battle")
                {
                    Where = (card, c) => c.State.History.Any(e => e.Type == TriggerType.IsDealtDamage && e.IsAbout(card))
                })
                {
                    Players = Side.Any, PlayersWho = (player, c) => c.State.History.Any(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId == player.PlayerId)
                });
                var (index, n) = (_scope.Targets.Count - 1, int.Parse(match.Groups["n"].Value));
                return new Act(c =>
                {
                    if (!c.Targets[index].IsNone) c.Game.DealDamage(c.Source.InstanceId, c.Targets[index], n);
                });
            }
            match = DiscardsAndDraws.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new Script(c => BroadScripts.DiscardAndDraw(c, who));
            }
            if (OwnersOther.IsMatch(text))
            {
                _scope.Targets.Add(new TargetSpec("target player who doesn't own it", null) { Players = Side.Any, PlayersWho = (player, c) => player.PlayerId != c.Source.OwnerId });
                var who = _scope.ThatPlayer = PlayerSet.Target(_scope.Targets.Count - 1);
                return new GainControl(CardSet.Source, Duration.Permanent) { Who = who };
            }
            match = LosesCountersAll.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new Act(c => BroadScripts.LoseCounters(c, who));
            }
            match = BothUnblockable.Match(text);
            if (match.Success)
            {
                var other = ParseClause(match.Groups["more"].Value + " can't be blocked this turn");
                var self = other == null ? null : new ChangeUntilEot(CardSet.Source, _ => new Modification { Keywords = new[] { Keyword.CannotBeBlocked } });
                return self == null ? null : new Sequence(self, other);
            }
            match = LifeBecomesCount.Match(text);
            if (match.Success)
            {
                var what = ParsePermanents(match.Groups["what"].Value);
                return what == null ? null : new Act(c => BroadScripts.LifeBecomes(c, what));
            }
            if (TheirSacrifice.IsMatch(text)) return new Act(BroadScripts.SacrificeEnchanted);
            match = MovesAnyNumber.Match(text);
            if (match.Success) return On(match, cards => new Script(c => BroadScripts.MoveAny(c, cards)));
            match = ReturnsBoth.Match(text);
            if (match.Success)
            {
                var card = ParseCards(match.Groups["card"].Value);
                return card == null ? null : new Script(c => c.Game.PutOntoBattlefieldTogether(new[] { c.Source }.Where(o => o.Zone == ZoneType.Graveyard && c.IsSourceStillThere).Concat(card.Find(c)).Select(o => o.InstanceId).ToList(), _ => c.ControllerId, true));
            }
            if (CountersLoyalty.IsMatch(text))
            {
                _scope.Targets.Add(new TargetSpec("target loyalty ability", null) { Abilities = (item, _) => item?.Ability is ActivatedAbility used && used.IsLoyalty });
                return new CounterOnStack(_scope.Targets.Count - 1);
            }
            match = GrowsPerBlocker.Match(text);
            if (match.Success)
            {
                var (p, t) = (int.Parse(match.Groups["p"].Value), int.Parse(match.Groups["t"].Value));
                return On(match, cards =>
                {
                    int Blockers(EffectContext c) => c.State.Combat == null ? 0 : cards.Find(c).Take(1).Sum(o => c.State.Combat.Attackers.Where(a => a.CardId == o.InstanceId).Sum(a => a.BlockerIds.Count));
                    return new ModifyStatsUntilEot(cards, new Amount("the blockers", c => p * Blockers(c)), new Amount("the blockers", c => t * Blockers(c)));
                });
            }
            if (HalfXRadiation.IsMatch(text))
            {
                _scope.UsesX = true;
                return new AddPlayerCounters(PlayerSet.You, CounterType.Rad, new Amount("half X", c => (c.X + 1) / 2));
            }
            match = DrawsPower.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                _scope.UsesX = true;
                // Nobody has more cards than this.
                return who == null ? null : new DrawCards(who, new Amount("two to the power of X", c => 1 << Math.Min(10, c.X)));
            }
            match = AttachedReturn.Match(text);
            if (match.Success) return On(match, cards => new Script(c => BroadScripts.ReturnAttached(c, cards)));
            match = NextAnyTime.Match(text);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                return spells == null ? null : new ChangeRules(new[] { new StaticAbility(text) { Rule = new RuleChange(RuleType.CastAsThoughFlash) { Player = Side.You, Cards = spells.Value.Filter, IsOnlyNext = true } } }, Duration.EndOfTurn);
            }
            if (_scope.IsAboutCastSpell && Regex.IsMatch(text, "^copy it for each spell cast before it this turn$", Options))
            {
                return _scope.Copied = new CopyOnStack(StackTargets.OfTrigger, SpellsBefore);
            }
            if (Regex.IsMatch(text, "^double its controller's life total$", Options) && _scope.It is CardSet it)
            {
                return new Act(c =>
                {
                    foreach (var player in PlayerSet.ControllerOf(it).Find(c).ToList()) c.Game.ChangeLife(player.PlayerId, player.Life);
                });
            }
            if (Regex.IsMatch(text, "^flip a coin$", Options)) return new FlipCoin(null, null);
            if (Regex.IsMatch(text, "^you may have it connive$", Options) && AskWhether(PlayerSet.You, "have it connive") is var whether && ParseClause("it connives") is Effect connives) return new OptionalMay(whether, connives);
            match = JustRolls.Match(text);
            if (match.Success)
            {
                _scope.HasRolled = true;
                return new RollDice(1, int.Parse(match.Groups["n"].Value));
            }
            return null;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] BroadStaticRules =
        {
            new StaticRule("(?<what>cycling|ninjutsu) abilities you activate cost \\{(?<n>\\d+)\\} less to activate", (p, m) =>
            {
                var isCycling = m.Groups["what"].Value.Equals("cycling", StringComparison.OrdinalIgnoreCase);
                return Only(m, new RuleChange(RuleType.AbilitiesCostLess)
                {
                    Player = Side.You, Amount = int.Parse(m.Groups["n"].Value), OnlyAbilities = a => isCycling ? a.IsCycling : a.Modes.Any(mode => mode.Effect is Ninjutsu)
                });
            }),
            new StaticRule("you can't win the game and your opponents can't lose the game", (p, m) => Only(m, new RuleChange(RuleType.CannotLoseTheGame) { Player = Side.Opponent })),
            new StaticRule("if an opponent would gain life, that player loses that much life instead", (p, m) => Only(m, new RuleChange(RuleType.LosesInsteadOfGaining) { Player = Side.Opponent })),
            new StaticRule("damage doesn't cause you to lose life", (p, m) => Only(m, new RuleChange(RuleType.DamageCostsNoLife) { Player = Side.You })),
            new StaticRule("(?<who>you|players) can't play lands", (p, m) => Only(m, new RuleChange(RuleType.CannotPlayLands) { Player = ParseSide(m.Groups["who"].Value) })),
            new StaticRule("(?<who>you|players) can't draw cards(?<life> or gain life)?", (p, m) =>
            {
                var who = ParseSide(m.Groups["who"].Value);
                var rules = new List<StaticAbility> { new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.DrawLimit) { Player = who, Number = 0 } } };
                if (m.Groups["life"].Success) rules.Add(new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.CannotGainLife) { Player = who } });
                return rules.ToArray();
            }),
            new StaticRule("damage isn't removed from (?<what>~|enchanted creature|creatures) during cleanup steps", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["what"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.DamageStays) { Cards = cards });
            }),
            new StaticRule("(?<what>~|enchanted creature|creatures you control) can attack as though (?:it|they) had haste", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["what"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.AttacksWithoutHaste) { Cards = cards });
            }),
            new StaticRule("(?<what>[a-z ]*?spells) you control have (?<keyword>lifelink|deathtouch)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                if (spells == null) return null;
                var filter = spells.Value.Filter ?? new CardFilter("spells");
                return Only(m, new RuleChange(RuleType.DamageHasKeyword)
                {
                    Cards = new CardFilter(filter.Text) { Where = (card, c) => card.ControllerId == c.ControllerId && filter.Matches(card, c) }, Keyword = Capitalize(m.Groups["keyword"].Value.ToLowerInvariant())
                });
            }),
            new StaticRule("(?<who>enchanted (?:land|creature|permanent)) is the chosen color", (p, m) => !p._choosesColor ? null
                : new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Attached, Change = new Modification { SetsChosenColor = true } } }),
            new StaticRule("(?<who>enchanted|equipped) creature is an? (?<color>white|blue|black|red|green) (?<type>[A-Z][a-z]+)", (p, m) =>
            {
                var type = ParseType(m.Groups["type"].Value);
                if (type == null || !(ParseColor(m.Groups["color"].Value) is ManaType color)) return null;
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Attached, Change = new Modification { SetColors = new[] { color }, RemovesCreatureTypes = true, AddTypes = new[] { type } } } };
            }),
            new StaticRule(@"each creature you control gets \+1/\+1 for each (?<type>\+1/\+1|[a-z]+) counter on it", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                var count = new Amount("its counters", c => c.Affected?.GetCounters(type) ?? 0);
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = CardFilter.YourCreatures, Change = new Modification { Power = count, Toughness = count } } };
            }),
            new StaticRule("~ has all activated abilities of all cards exiled with it", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { ActivatedOf = c => FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile) } }
            }),
            new StaticRule("Auras attached to permanents you control have umbra armor", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    AppliesTo = TriggerSubject.Matching, Change = new Modification { Keywords = new[] { Keyword.UmbraArmor } },
                    Cards = new CardFilter("Auras attached to permanents you control", "Aura")
                    {
                        Where = (card, c) => card.AttachedToId is int id && c.State.TryGetCard(id, out var host) && host.Zone == ZoneType.Battlefield && host.ControllerId == c.ControllerId
                    }
                }
            }),
            new StaticRule("~ can't attack or block unless (?<if>.+)", (p, m) =>
            {
                var condition = p.ParseBroadCondition(m.Groups["if"].Value);
                return condition == null ? null : new[]
                {
                    new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Condition = condition.Not, Change = new Modification { Keywords = new[] { Keyword.CannotAttack, Keyword.CannotBlock } } }
                };
            }),
            new StaticRule("(?<who>creatures|permanents|artifacts|lands) your opponents control enter tapped", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["who"].Value + " your opponents control");
                return filter == null ? null : new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.EntersTapped) { Cards = filter } } };
            }),
            new StaticRule("(?<what>.+?) have protection from the chosen color", (p, m) =>
            {
                var filter = p._choosesColor ? p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^all ", "", Options)) : null;
                return filter == null ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = TriggerSubject.Matching, Cards = filter,
                        Change = new Modification { KeywordsOf = c => c.Source.ChosenType == null ? Enumerable.Empty<string>() : new[] { Keyword.ProtectionFrom + c.Source.ChosenType.ToLowerInvariant() } }
                    }
                };
            })
        };

        private static readonly (Regex When, Func<GameState, int, bool> IsNow)[] Moments = new (string, Func<GameState, int, bool>)[]
        {
            ("^During your end step, ", (state, you) => state.ActivePlayerId == you && state.Step == TurnStep.EndStep),
            ("^During each opponent's end step, ", (state, you) => state.ActivePlayerId != you && state.Step == TurnStep.EndStep),
            ("^During (?:turns other than yours|each opponent's turn), ", (state, you) => state.ActivePlayerId != you)
        }.Select(m => (new Regex(m.Item1, Options), m.Item2)).ToArray();

        /// <summary>"During each opponent's end step, ...": the condition, and the text without it.</summary>
        private static Condition ParseMoment(ref string text)
        {
            foreach (var (when, isNow) in Moments)
            {
                var match = when.Match(text);
                if (!match.Success) continue;
                text = UpperFirst(text.Substring(match.Length));
                return new Condition(match.Value.Trim().TrimEnd(','), c => isNow(c.State, c.ControllerId));
            }
            return null;
        }
    }
}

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
    /// <summary>
    /// Cards that are seldom played and say something that no other card says in the same way: whole lines, costs, conditions and events.
    /// Only used for lines that nothing else explains. OracleParser.SeldomOwnScenes.cs has their sentences, and <see cref="SeldomOwn"/> what
    /// the longer ones do.
    /// </summary>
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] OwnRewords = new[]
        {
            (@"\byour life total is (\d+) or (less|more)\b", "you have $1 or $2 life"),
            (@"^Enchanted creature is an? ([A-Z][a-z]+) with base power and toughness (\d+/\d+)\. It has ([a-z]+) and loses all other abilities\.", "Enchanted creature loses all abilities and is a $1 with base power and toughness $2 and $3."),
            // A comma would begin another cost.
            (@"\b(sacrifice half the lands you control), rounded up\b", "$1 rounded up"),
            // What was in quotation marks itself.
            (@"^((?:[+-]?\d+: )?You get an emblem with )'(.+)'$", "$1\"$2\""),
            (@"\b(create an? [^.""]+? creature token(?: named [^.""]+?)?)\. It has (?=[a-z ]+ and "")", "$1 with "),
            (@"\bIf the creature would leave the battlefield,", "If that creature would leave the battlefield,"),
            (@"\b(that player|its controller|target player) investigates(?=\.| for each )", "$1 creates a Clue token"),
            (@"^([^""]*?)\bRemove any number of ([^ ]+ )counters from ~: ([^""]*?)\bthat (?:many|much)\b", "$1Remove X $2counters from ~: $3X"),
            (@"\b((?:(?:one or |up to )?(?:one|two|three|four) )?target [a-z ]+ you control) each (?=gets? |gains? )", "$1 "),
            // Without teams, "your team" is you (102.4).
            (@"\byour team controls\b", "you control"),
            (@"\byour team gained\b", "you gained"),
            (@"\beach player on your team may discard a card, then each player who discarded a card this way draws a card\b", "you may discard a card. If you do, draw a card"),
            // Like the rows of a table for a die.
            (@"\n• (\d+) — ", "\n$1 | ")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private bool TryOwnLine(string line) => (ReadFrom(OwnLines, line) ?? ReadFrom(OddLines, line) ?? ReadFrom(UnusualLines, line) ?? ReadFrom(RareKeywordLines, line) ?? ReadFrom(GivenKeywordLines, line) ?? ReadFrom(AbilityWordLines, line) ?? ReadFrom(OldFamilyLines, line) ?? ReadFrom(BandLines, line)) is bool isDone && isDone;

        private static readonly Reading<object>[] OwnLines =
        {
            // Some lines are reworded into two.
            new Reading<object>("(?<one>[^\\n\"•]+)\\n(?<two>[^\\n\"•]+)", (p, m) => p.TryLine(m.Groups["one"].Value) && p.TryLine(m.Groups["two"].Value) ? (object)true : null),
            new Reading<object>(@"As ~ enters, you may exile two creature cards from graveyards\. If you do, it enters as a copy of one of those cards with a number of additional \+1/\+1 counters on it equal to the power of the other card\.", (p, m) =>
            {
                if (p._behavior.EntersAsCopy != null) return null;
                p._behavior.EntersAsCopy = new CopyRule(new CardFilter("creature card", "Creature")) { Zone = ZoneType.Graveyard, ExilesTwo = true };
                return true;
            }),
            new Reading<object>(@"As ~ enters, it becomes your choice of (?<forms>an? \d+/\d+ .+?)\.", (p, m) =>
            {
                var forms = Regex.Split(m.Groups["forms"].Value, @"(?:,? or |, )(?=an? \d+/\d+ )").Select(ParseForm).ToList();
                if (p._behavior.EntersAsOneOf != null || forms.Count < 2 || forms.Contains(null)) return null;
                p._behavior.EntersAsOneOf = forms;
                return true;
            }),
            new Reading<object>(@"Casualty X\. The copy isn't legendary and has starting loyalty X\.", (p, m) =>
            {
                p._behavior.CastingOptions.Add(new CastingOption("Casualty") { Extra = new Cost { SacrificeCount = 1, IsOfPowerX = true, Sacrifice = new CardFilter("creature with power X or greater", "Creature") } });
                p.AddTrigger(m.Value, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source),
                    new CopyOnStack(StackTargets.OfTrigger) { MayChooseTargets = true, FindChanges = spell => new CopyChanges { IsNotLegendary = true, Loyalty = spell.X } }, WasPaid("Casualty"));
                return true;
            }),
            new Reading<object>(@"You may reveal the first card you draw each turn as you draw it\. Whenever you reveal an? (?<what>[^,.]+? card) this way, copy that card and you may cast the copy\. That copy costs \{(?<n>\d+)\} less to cast\.", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                var less = WordIn(m, "n");
                p.AddTrigger(m.Value, new TriggerCondition(TriggerType.RevealsFirstDraw, TriggerSubject.Matching, noun.Filter), new Script(c => SeldomOwn.CastCopyFromHand(c, less)));
                return true;
            }),
            new Reading<object>(@"As ~ enters or is turned face up, you may choose another (?<cards>[^,.]+?) on the battlefield\. If you do, until ~ is turned face down, it becomes a copy of that [a-z]+(?:, except (?<except>.+?))?(?:\.|(?<=""))", (p, m) =>
            {
                var changes = m.Groups["except"].Success ? ParseCopyChanges(m.Groups["except"].Value) : null;
                if (p._behavior.EntersAsCopy != null || !(p.ParsePermanents(m.Groups["cards"].Value) is CardFilter filter) || (m.Groups["except"].Success && changes == null)) return null;
                p._behavior.EntersAsCopy = new CopyRule(filter, changes) { AlsoWhenTurnedUp = true };
                return true;
            }),
            new Reading<object>("Enchanted creature loses all abilities and is an? (?<type>[A-Z][a-z]+) with base power and toughness (?<p>[0-9]+)/(?<t>[0-9]+) and (?:(?<word>[a-z]+)|\"(?<quote>[^\"]+)\")(?: named (?<name>[^.\"]+))?\\.", (p, m) =>
            {
                var (type, given) = (ParseType(m.Groups["type"].Value), ParseQuoted(m.Groups["quote"].Success ? m.Groups["quote"].Value : Wording.Capitalize(m.Groups["word"].Value)));
                if (type == null || given == null) return null;
                p._behavior.Statics.Add(new StaticAbility(m.Value)
                {
                    AppliesTo = TriggerSubject.Attached,
                    Change = new Modification { RemovesAbilities = true, Abilities = given, RemovesCreatureTypes = true, AddTypes = new[] { type }, SetPower = WordIn(m, "p"), SetToughness = WordIn(m, "t") }
                });
                if (m.Groups["name"].Success) p._behavior.NewNameOfHost = m.Groups["name"].Value;
                return true;
            }),
            new Reading<object>("(?<rest>.+, choose one at random)\\. Create an? (?<colors>[a-z]+(?: and [a-z]+)?) creature token with those characteristics\\.(?<rows>(?:\\n• .+)+)", (p, m) =>
            {
                var tokens = Regex.Matches(m.Groups["rows"].Value, "\\n• (?<size>\\d+/\\d+) (?<types>[A-Z][A-Za-z ]+?)(?<with> with .+)?(?=\\n|$)").Cast<Match>()
                    .Select(r => $"\n• Create a {r.Groups["size"].Value} {m.Groups["colors"].Value} {r.Groups["types"].Value} creature token{r.Groups["with"].Value.TrimEnd('.')}{(r.Value.EndsWith(".\"", StringComparison.Ordinal) ? "" : ".")}").ToList();
                return tokens.Count == m.Groups["rows"].Value.Count(c => c == '•') && p.TryLine($"{m.Groups["rest"].Value} —{string.Concat(tokens)}") ? (object)true : null;
            }),
            new Reading<object>(@"\{X\}, \{T\}, Sacrifice ~: (?<add>Add X mana in any combination of colors)\.", (p, m) =>
            {
                // Like the ones that remove X counters: a mana ability whose amount is only known once X is chosen.
                var cost = p.ParseCost("{X}, {T}, Sacrifice ~");
                p._scope = new Scope { X = Amount.X };
                var add = cost == null ? null : p.ParseSentence(m.Groups["add"].Value);
                if (add == null) return null;
                p._behavior.Activated.Add(new ActivatedAbility(m.Value, cost, new Mode(m.Groups["add"].Value, add)) { IsSpecialAction = true });
                return true;
            }),
            new Reading<object>(@"\{X\}, \{T\}: Create a token that's a copy of the exiled card\. X is the mana value of that card\.", (p, m) =>
            {
                p._behavior.Activated.Add(new ActivatedAbility(m.Value, p.ParseCost("{X}, {T}"), new Mode("Create a token that's a copy of the exiled card.", new CreateTokenCopy(CardSet.ExiledWithSource, 1)))
                {
                    OnlyX = new Amount("the mana value of the exiled card", c => FindExiledWith(c).Select(o => o.ManaValue).FirstOrDefault()),
                    Condition = new Condition("a card is exiled with it", c => FindExiledWith(c).Any())
                });
                return true;
            }),
            new Reading<object>(@"Remove all \+1/\+1 counters from ~: For each (?<n>[a-z]+) counters removed this way, take an extra turn after this one\.", (p, m) =>
            {
                var each = WordIn(m, "n");
                p._behavior.Activated.Add(new ActivatedAbility(m.Value, new Cost { RemovesCounterType = CounterType.PlusOnePlusOne, RemovesCounterX = true }, new Mode("", new Act(c =>
                {
                    for (var n = c.X / each; n > 0; n--) c.Game.AddExtraTurn(c.ControllerId);
                })))
                {
                    OnlyX = Amount.CountersOn(CardSet.Source, CounterType.PlusOnePlusOne),
                    Condition = new Condition("it has a +1/+1 counter", c => c.Source.GetCounters(CounterType.PlusOnePlusOne) > 0)
                });
                return true;
            }),
            new Reading<object>(@"Reveal the player you chose: Exile target creature that's attacking you if it's controlled by the chosen player\. Activate only once\.", (p, m) =>
            {
                var attacker = new TargetSpec("target creature that's attacking you", new CardFilter("creature that's attacking you", "Creature") { Where = (card, c) => card.AttackTarget.PlayerId == c.ControllerId });
                // Nobody but the player who chose can reveal it, for example after somebody else has taken this permanent.
                p._behavior.Activated.Add(new ActivatedAbility(m.Value, new Cost(), new Mode("", new Act(c => SeldomLine.ExileOfSecret(c, CardSet.Target())), attacker))
                {
                    IsOnlyOnceEver = true, Condition = new Condition("you chose an opponent", c => c.Source.NotedNumber > 0 && c.Source.NotedBy == c.ControllerId)
                });
                return true;
            }),
            new Reading<object>("(?<rest>.+), equipped creature or a creature you control named (?<name>[A-Z][A-Za-z ]*?) gets \\+X/\\+X until end of turn, where X is (?<x>[^.]+)\\.", (p, m) =>
            {
                var count = p._behavior.Triggers.Count;
                if (!(p.ParseExpression(m.Groups["x"].Value) is Amount x) || !p.TryTrigger(m.Groups["rest"].Value + ", draw a card.") || p._behavior.Triggers.Count != count + 1) return null;
                var when = p._behavior.Triggers[count].When;
                p._behavior.Triggers.RemoveAt(count);
                p.AddTrigger(m.Value, when, new Script(c => SeldomEnds.PumpOne(c, m.Groups["name"].Value, x)));
                return true;
            }),
            new Reading<object>("Cumulative upkeep—Flip a coin\\.", (p, m) =>
            {
                p.AddTrigger(m.Value, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }, new Script(c => BroadScripts.UpkeepByDoing(c, "Flip a coin", new FlipCoin(null, null))));
                return true;
            }),
            new Reading<object>("Whenever an? (?<what>[^.]+?) enters, its controller chooses target permanent another player controls that shares a card type with it\\. Exchange control of those permanents\\.", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter)) return null;
                var spec = new TargetSpec("target permanent another player controls that shares a card type with it", new CardFilter("permanent of somebody else that shares a card type")
                {
                    Where = (card, c) => c.Trigger?.Card is CardInstance entered && card.ControllerId != entered.ControllerId && SeldomOwn.CardTypes.Any(t => card.Effective.HasType(t) && entered.Effective.HasType(t))
                }) { ChosenBy = (c, _) => c.Trigger?.Card == null ? Enumerable.Empty<int>() : new[] { c.Trigger.Card.ControllerId } };
                p._behavior.Triggers.Add(new TriggeredAbility(m.Value, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Matching, filter), new Mode("", new ExchangeControl(CardSet.TriggerCard, CardSet.Target()), spec)));
                return true;
            }),
            new Reading<object>(@"Exile a face-down permanent you control face up: You may play that card this turn\.", (p, m) =>
            {
                var cost = new Cost { PermanentExileCount = 1, PermanentExile = new CardFilter("face-down permanent") { IsFaceDown = true, Side = Side.You } };
                p._behavior.Activated.Add(new ActivatedAbility(m.Value, cost, new Mode("You may play that card this turn.", new AllowPlaying(PaidWith(CostKind.ExilePermanent), Duration.EndOfTurn))));
                return true;
            }),
            new Reading<object>(@"As an additional cost to cast ~, you may (?<cost>sacrifice any number of artifacts and/or creatures|remove any number of \+1/\+1 counters from among creatures you control)\. ~ costs \{(?<n>\d+)\} less to cast for each (?:permanent sacrificed|counter removed) this way(?<also> and \{\k<n>\} less to cast for each other artifact or creature you've sacrificed this turn)?\.", (p, m) =>
            {
                var (n, isSacrifice) = (int.Parse(m.Groups["n"].Value), m.Groups["cost"].Value.StartsWith("s", StringComparison.OrdinalIgnoreCase));
                var such = new CardFilter("artifact or creature", "Artifact", "Creature") { Side = Side.You };
                var extra = isSacrifice ? new Cost { Sacrifice = such } : new Cost { TakesCountersFrom = CardFilter.YourCreatures, TakesCounterCount = 1, TakesCounterType = CounterType.PlusOnePlusOne };
                p._behavior.CastingOptions.Add(new CastingOption(isSacrifice ? "Sacrifice artifacts and creatures" : "Remove +1/+1 counters") { Extra = extra, IsRepeatable = true, LessEachTime = n });
                if (m.Groups["also"].Success != isSacrifice || p._behavior.CostsLess != null) return null;
                if (isSacrifice)
                {
                    p._behavior.CostsLess = new Amount("what you have sacrificed", c => n * c.State.History.Count(e => e.Type == TriggerType.Sacrificed && e.PlayerId == c.ControllerId && e.Snapshot != null &&
                        (e.Snapshot.Looks.HasType("Artifact") || e.Snapshot.Looks.HasType("Creature"))));
                }
                return true;
            })
        };

        /// <summary>The cards that were moved, revealed or tapped as a cost, wherever they are by now.</summary>
        private static CardSet PaidWith(CostKind kind) => new CardSet("that card", c => c.Paid.Where(p => p.Kind == kind).Select(p => c.State.GetCard(p.Card.CardId)));

        // ---------------------------------------------------------------- Costs

        private static readonly Regex GathersTotal = new Regex(@"^exile any number of historic cards from your graveyard with total mana value (?<n>\d+) or greater$", Options);
        private static readonly Regex GathersTypes = new Regex("^exile any number of other cards from your graveyard with (?<n>[a-z]+) or more card types among them$", Options);
        private static readonly Regex GathersUpTo = new Regex("^sacrifice up to (?<n>[a-z]+) permanents$", Options);
        private static readonly Regex GathersHalf = new Regex("^sacrifice half the lands you control rounded up$", Options);
        private static readonly Regex GathersOfX = new Regex("^exile one or more other artifacts you control with total mana value X$", Options);
        private static readonly Regex UnattachesOne = new Regex("^unattach an Equipment from ~$", Options);
        private static readonly Regex PutsOnLibrary = new Regex("^put a card from your hand on top of your library$", Options);

        private bool AddOwnCost(Cost cost, string part)
        {
            if (!_isSeldom) return false;
            if (UnattachesOne.IsMatch(part)) return cost.UnattachesEquipment = true;
            if (PutsOnLibrary.IsMatch(part))
            {
                cost.LibraryCount = 1;
                return true;
            }
            if (cost.Gathering != null) return false;
            var match = GathersTotal.Match(part);
            if (match.Success)
            {
                var least = int.Parse(match.Groups["n"].Value);
                cost.Gathering = new CostGathering($"historic cards with total mana value {least} or greater", CostKind.ExileFromGraveyard,
                    new CardFilter("historic card") { AnyOf = new[] { "Artifact", "Legendary", "Saga" } }, (cards, _) => cards.Sum(c => c.ManaValue) >= least);
                return true;
            }
            match = GathersTypes.Match(part);
            if (match.Success)
            {
                var least = WordIn(match, "n");
                cost.Gathering = new CostGathering($"cards with {least} or more card types among them", CostKind.ExileFromGraveyard, new CardFilter("other card") { ExcludesSource = true },
                    (cards, _) => SeldomOwn.CardTypes.Count(t => cards.Any(c => c.Effective.HasType(t))) >= least);
                return true;
            }
            match = GathersUpTo.Match(part);
            if (match.Success)
            {
                var most = WordIn(match, "n");
                cost.Gathering = new CostGathering($"up to {most} permanents", CostKind.Sacrifice, new CardFilter("permanent"), (cards, _) => true) { Most = _ => most };
                return true;
            }
            if (GathersHalf.IsMatch(part))
            {
                int Half(EffectContext c) => (c.Controller.Battlefield.Count(o => o.Effective.HasType("Land")) + 1) / 2;
                cost.Gathering = new CostGathering("half the lands you control", CostKind.Sacrifice, new CardFilter("land", "Land"), (cards, c) => cards.Count >= Half(c)) { Most = Half };
                return true;
            }
            if (!GathersOfX.IsMatch(part)) return false;
            cost.Gathering = new CostGathering("artifacts with total mana value X", CostKind.ExilePermanent, new CardFilter("other artifact", "Artifact") { ExcludesSource = true }, (cards, _) => false) { IsOfTotalX = true };
            return true;
        }

        // ---------------------------------------------------------------- Conditions, amounts and events

        /// <summary>"A 3/3 creature with flying"</summary>
        private static CopyChanges ParseForm(string text)
        {
            var match = Regex.Match(text, @"^an? (?<p>\d+)/(?<t>\d+) (?<artifact>artifact )?creature(?: with (?<words>[a-z ,]+))?$", Options);
            var words = match.Groups["words"].Success ? ParseKeywords(match.Groups["words"].Value) : Array.Empty<string>();
            if (!match.Success || words == null) return null;
            var form = new CopyChanges { Power = WordIn(match, "p"), Toughness = WordIn(match, "t"), Form = text };
            if (match.Groups["artifact"].Success) form.AddTypes.Add("Artifact");
            form.Abilities.Keywords.AddRange(words);
            return form;
        }

        private static readonly Reading<Condition>[] OwnConditions =
        {
            new Reading<Condition>("there are (?<n>[a-z-]+) or more (?<type>[a-z]+) counters among (?<what>[^,.]+)", (p, m) =>
            {
                var (least, type, what) = (WordIn(m, "n"), m.Groups["type"].Value.ToLowerInvariant(), p.ParsePermanents(m.Groups["what"].Value));
                return least < 1 || what == null ? null : new Condition(m.Value, c => what.FindIn(ZoneType.Battlefield, c).Sum(o => o.GetCounters(type)) >= least);
            }),
            new Reading<Condition>("you put an? (?<type>[a-z]+) counter on ~ this turn", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return new Condition(m.Value, c => c.State.History.Any(e => e.Type == TriggerType.CounterPlaced && c.HappenedToSource(e) && e.CounterType == type && (e.DoneBy ?? e.PlayerId) == c.ControllerId));
            }),
            new Reading<Condition>("there were (?<n>[a-z]+) or more card types among the sacrificed permanents", (p, m) =>
            {
                var least = WordIn(m, "n");
                return new Condition(m.Value, c => SeldomOwn.CardTypes.Count(t => c.Paid.Any(o => o.Kind == CostKind.Sacrifice && o.Card.Looks.HasType(t))) >= least);
            })
        };

        /// <summary>For the Equipment that was unattached as a cost.</summary>
        private static Amount EquipmentValue => new Amount("that Equipment's mana value", c => c.Paid.Where(o => o.Kind == CostKind.Unattach).Take(1).Sum(o => o.Card.ManaValue));

        private static readonly Reading<Amount>[] OwnAmounts =
        {
            new Reading<Amount>("that Equipment's mana value", (p, m) => EquipmentValue),
            new Reading<Amount>(@"the number of \{E\} you've paid or lost this turn", (p, m) => new Amount(m.Value, c => c.Controller.EnergyLostThisTurn)),
            new Reading<Amount>(@"the amount of \{S\} spent to cast ~", (p, m) =>
            {
                p._behavior.CountsSnowMana = true;
                return new Amount(m.Value, c => c.Item?.Payment.Count(u => u.IsSnow) ?? 0);
            })
        };

        private static readonly Regex TypeOrFreerunning = new Regex("^(?<type>[A-Z][a-z]+) card or card with freerunning$", RegexOptions.CultureInvariant);

        private bool AddOwnQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = TypeOrFreerunning.Match(text);
            if (!match.Success || !(ParseType(match.Groups["type"].Value) is string type)) return false;
            conditions.Add((card, _) => card.Effective.HasType(type) || card.Face.Behavior.CastingOptions.Any(o => o.Name == "Freerunning"));
            text = "card";
            return true;
        }

        private static readonly Reading<List<TriggerCondition>>[] OwnEvents =
        {
            new Reading<List<TriggerCondition>>("one or more other permanents phase out", (p, m) =>
                One(new TriggerCondition(TriggerType.PhasesOut) { IsOncePerMoment = true, Fits = (e, c) => e.Card != c.Source })),
            new Reading<List<TriggerCondition>>("an opponent gains control of an? (?<what>[a-z]+) from you", (p, m) => p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter
                ? One(new TriggerCondition(TriggerType.ChangesControl) { Fits = (e, c) => e.PlayerId == c.ControllerId && e.DoneBy != c.ControllerId && filter.Matches(e.Card, c) }) : null),
            new Reading<List<TriggerCondition>>("an? (?<what>.+? card) is put into your graveyard from your hand or library", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                p._scope.Mention(CardSet.TriggerCard);
                p._scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.PutIntoGraveyard, TriggerSubject.Matching, noun.Filter)
                {
                    Fits = (e, c) => (e.CameFrom == ZoneType.Hand || e.CameFrom == ZoneType.Library) && e.Card.OwnerId == c.ControllerId
                });
            })
        };

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] OwnStatics =
        {
            new StaticRule("~ attacks an opponent with the most life among your opponents each combat if able(?: unless you control a creature named (?<name>.+))?", (p, m) =>
            {
                // The name of the other card has the first name of this one in it.
                var name = m.Groups["name"].Success ? m.Groups["name"].Value.Replace("~", p._name.Split(',')[0]) : null;
                return new[]
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = TriggerSubject.Source,
                        Condition = name == null ? null : new Condition($"you don't control a creature named {name}", c => !c.Controller.Battlefield.Any(o => o.IsCreature && o.IsNamed(name))),
                        Change = new Modification
                        {
                            KeywordsOf = c =>
                            {
                                var opponents = PlayerSet.Opponents.Find(c).ToList();
                                return opponents.Count == 0 ? Enumerable.Empty<string>()
                                    : new[] { Keyword.MustAttackPlayer + string.Join(",", opponents.Where(o => o.Life == opponents.Max(p2 => p2.Life)).Select(o => o.PlayerId)) };
                            }
                        }
                    }
                };
            }),
            new StaticRule("All cards that aren't on the battlefield, spells, and permanents are the chosen color in addition to their other colors", (p, m) => p._behavior.ChoosesTypeFrom?.Contains("White") != true ? null : new[]
            {
                Rules(m, new RuleChange(RuleType.EverythingIsChosenColor)),
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = new CardFilter("permanents"), Change = new Modification { SetsChosenColor = true, AddsColors = true } }
            }),
            new StaticRule("You may spend (?<color>white|blue|black|red|green) mana as though it were mana of any color to pay the activation costs of ~'s abilities", (p, m) => Only(m, new RuleChange(RuleType.SpendsManaAsAnyColor)
            {
                Player = Side.You, ForAbilities = true, SpendsOnly = ParseColor(m.Groups["color"].Value), Cards = new CardFilter("~") { Where = (card, c) => card == c.Source }
            })),
            new StaticRule("During each of your turns, you may play a land and cast a spell from among cards in graveyards that were put there from libraries this turn", (p, m) =>
            {
                var cards = new CardFilter("card that was put there from a library this turn")
                {
                    Where = (card, c) => c.State.Moves.LastOrDefault(o => o.Card.CardId == card.InstanceId) is var move && move.Card != null && move.From == ZoneType.Library && move.To == ZoneType.Graveyard
                };
                RuleChange Play(bool isLand) => new RuleChange(RuleType.PlayFromZone) { Zone = ZoneType.Graveyard, OfAnyOwner = true, ForLands = isLand, ForSpells = !isLand, Cards = cards };
                return Once(m, Condition.YourTurn, Play(true)).Concat(Once(m, Condition.YourTurn, Play(false))).ToList();
            }),
            new StaticRule("each opponent's maximum hand size is equal to (?<n>[a-z]+) minus the number of those card types", (p, m) =>
            {
                var n = WordIn(m, "n");
                return new[]
                {
                    new StaticAbility(m.Value) { HandSizeOf = Side.Opponent, SetsHandSize = new Amount(m.Value, c => n - SeldomOwn.CardTypes.Count(t => c.Controller.Graveyard.Any(o => o.Effective.HasType(t)))) }
                };
            }),
            new StaticRule("(?<who>[A-Za-z ]+? you control) have protection from each mana value among (?<what>[A-Za-z ]+? you control)", (p, m) =>
            {
                var (who, what) = (p.ParsePermanents(m.Groups["who"].Value), p.ParsePermanents(m.Groups["what"].Value));
                return who == null || what == null ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = TriggerSubject.Matching, Cards = who,
                        Change = new Modification { KeywordsOf = c => c.State.Battlefield.Where(o => what.Matches(o, c)).Select(o => o.ManaValue).Distinct().OrderBy(v => v).Select(v => $"{Keyword.ProtectionFrom}mana value {v}") }
                    }
                };
            })
        };
    }
}

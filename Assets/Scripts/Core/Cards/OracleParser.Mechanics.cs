using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Keywords and designations with rules of their own: the monarch, energy, the Ring, suspend, ninjutsu, station, spree, gifts and so on.
    internal sealed partial class OracleParser
    {
        private const string Energy = @"(?:\{E\})+";

        /// <summary>For Spacecraft: "It's an artifact creature at 8+", which is only in the reminder text of station.</summary>
        private static readonly Regex CreatureAt = new Regex(@"It's an artifact creature at (?<n>\d+)\+", Options);
        private static readonly Regex OnlyWith = new Regex(@"^(?:(?<max>Max speed) — |(?<on>∞) — |(?<n>\d+)\+ \| )(?<text>.+)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

        private static readonly Regex StationSymbol = new Regex(@"^(?<n>\d+)\+ \| ", Options | RegexOptions.Multiline);

        private static StaticAbility IsCreatureAt(int needed) => new StaticAbility($"It's an artifact creature at {needed}+.")
        {
            AppliesTo = TriggerSubject.Source, Change = new Modification { AddTypes = new[] { "Creature" } }, Condition = HasCharges(needed)
        };

        /// <summary>
        /// The size of a Spacecraft is printed next to its last station symbol, and makes it a creature from then on (722.2b). Cards with a long text have
        /// no reminder text that says so.
        /// </summary>
        /// <param name="behavior">What the text says.</param>
        /// <param name="hasSize">Whether a power and a toughness are printed on the card.</param>
        internal static void AddBodyOfStation(CardBehavior behavior, bool hasSize, string typeLine, string oracleText)
        {
            if (!hasSize || string.IsNullOrEmpty(oracleText) || typeLine.Contains("Creature") || CreatureAt.IsMatch(oracleText)) return;
            var symbols = StationSymbol.Matches(oracleText);
            if (symbols.Count > 0 && behavior.Activated.Any(a => a.Text == Station)) behavior.Statics.Add(IsCreatureAt(int.Parse(symbols[symbols.Count - 1].Groups["n"].Value)));
        }

        // ---------------------------------------------------------------- Lines

        /// <summary>"Max speed — ...", "∞ — ..." and "12+ | ...", which are abilities that are not always there.</summary>
        private bool? TryConditionalLine(string original)
        {
            if (CreatureAt.Match(original) is Match becomes && becomes.Success && !_isSpell) _behavior.Statics.Add(IsCreatureAt(int.Parse(becomes.Groups["n"].Value)));
            if (_isSpell) return null;
            if (TryLevelerLine(original) is bool isLeveler) return isLeveler;
            var match = OnlyWith.Match(original);
            if (match.Groups["n"].Success)
            {
                // The results of a die are written like this as well.
                if (!_behavior.Activated.Any(a => a.Text == Station)) return null;
                _chargesNeeded = int.Parse(match.Groups["n"].Value);
            }
            // The lines below a station symbol belong to it, until the next one.
            if (!match.Success && _chargesNeeded == null) return null;
            return TryLineWhile(match.Groups["on"].Success ? Harnessed : match.Groups["max"].Success ? new Condition("you have max speed", c => c.Controller.Speed >= Designations.MaximumSpeed) : HasCharges(_chargesNeeded.Value),
                match.Success ? match.Groups["text"].Value : original, original);
        }

        /// <summary>A line whose abilities only count while the condition is met.</summary>
        private bool TryLineWhile(Condition condition, string text, string original)
        {
            var line = Normalize(text);
            if (ParseKeywords(line) is string[] keywords)
            {
                _behavior.Statics.Add(new StaticAbility(original) { AppliesTo = TriggerSubject.Source, Change = new Modification { Keywords = keywords }, Condition = condition });
                return true;
            }

            var added = new OracleParser(_name, "", _typeLine) { _seldomLines = SeldomLikeThis(line), _lastLines = LastLikeThis(line) };
            added.ParseLine(line);
            var behavior = added._behavior;
            if (behavior.UnimplementedLines.Count > 0 || behavior.Enters != null || behavior.EntersAsCopy != null || behavior.Keywords.Count > 0 || behavior.CastingOptions.Count > 0 || behavior.Spell != null) return false;
            foreach (var one in behavior.Triggers) one.Condition = And(condition, one.Condition);
            foreach (var one in behavior.Statics) one.Condition = And(condition, one.Condition);
            foreach (var one in behavior.Activated) one.Condition = And(condition, one.Condition);
            foreach (var one in behavior.ManaOptions) one.Condition = And(condition, one.Condition);
            behavior.ImplementedLines.Clear();
            _behavior.Include(behavior);
            return true;
        }

        private const string Station = "Station";

        /// <summary>The creature as it is now, or as it was when it left. What changes this has to be there as the ability resolves.</summary>
        private static int FindStationPower(EffectContext c, CardSnapshot tapped) =>
            tapped.Toughness > tapped.Power && c.State.FindRules(RuleType.StationsWithToughness, c.Controller).Any() ? tapped.Toughness : tapped.Power;
        private int? _chargesNeeded;

        private static Condition HasCharges(int number) => new Condition($"{number} or more charge counters", c => c.Source.GetCounters(CounterType.Charge) >= number);

        private static readonly Regex Priced = new Regex($@"^(?<name>Spree|Tiered)\n(?<modes>.+)$", Options | RegexOptions.Singleline);
        private static readonly Regex Repeated = new Regex(@"^Choose (?<upto>up to )?(?<n>two|three|four|five|X)\. You may choose the same mode more than once\.\n(?<modes>.+)$", Options | RegexOptions.Singleline);
        private static readonly Regex PricedMode = new Regex($@"^(?:\+ |[A-Z][^.\n]*? — )(?<cost>{Mana}) — (?<text>.+)$", Options);

        /// <summary>Spells whose modes cost something, or can be chosen more than once.</summary>
        private bool TryMechanicLines(string line)
        {
            if (!_isSpell || _behavior.Spell != null || _spellModes.Count > 0) return false;
            var priced = Priced.Match(line);
            var repeated = Repeated.Match(line);
            if (!priced.Success && !repeated.Success) return false;
            var isX = repeated.Groups["n"].Value == "X";
            if (isX && (!_hasX || repeated.Groups["upto"].Success)) return false;
            var modes = new List<Mode>();
            foreach (var option in (priced.Success ? priced : repeated).Groups["modes"].Value.Split('\n').Select(m => m.TrimStart('•', ' ')))
            {
                var parts = priced.Success ? PricedMode.Match(option) : Match.Empty;
                if (priced.Success && !parts.Success) return false;
                _scope = new Scope();
                var effect = ParseEffect(parts.Success ? parts.Groups["text"].Value : option);
                if (effect == null || (_scope.UsesX && !_hasX && _scope.X == null)) return false;
                modes.Add(new Mode(option, effect, _scope.Targets.ToArray()) { Cost = parts.Success ? ManaCost.Parse(parts.Groups["cost"].Value) : null });
            }
            var ability = new SpellAbility(line, modes.ToArray());
            if (repeated.Success)
            {
                ability.MinimumModes = ability.MaximumModes = isX ? 1 : ParseWord(repeated.Groups["n"].Value.ToLowerInvariant());
                if (repeated.Groups["upto"].Success) ability.MinimumModes = 0;
                ability.ChoosesXModes = isX;
                ability.MayRepeatModes = true;
            }
            else if (priced.Groups["name"].Value == "Spree")
            {
                ability.MaximumModes = modes.Count;
            }
            _behavior.Spell = ability;
            return true;
        }

        // ---------------------------------------------------------------- Keywords

        private bool TryMechanicKeyword(string text)
        {
            if (TryLevelUp(text) || TryCipher(text)) return true;
            if (Keyword.Is(text, "Soulbond") && !_isSpell)
            {
                AddSoulbond();
                return true;
            }
            if (Keyword.Is(text, Keyword.StartYourEngines))
            {
                _behavior.Keywords.Add(Keyword.StartYourEngines);
                return true;
            }
            if (Keyword.Is(text, Station) && !_isSpell)
            {
                var other = new CardFilter("other creature", "Creature") { ExcludesSource = true };
                _behavior.Activated.Add(new ActivatedAbility(Station, new Cost { TapCount = 1, Tap = other },
                    new Mode("Put charge counters equal to the tapped creature's power on it.", new AddCounters(CardSet.Source, CounterType.Charge,
                        new Amount("the power of the tapped creature", c => Math.Max(0, c.Paid.Where(p => p.Kind == CostKind.Tap).Select(p => FindStationPower(c, c.Update(p.Card))).FirstOrDefault()))))) { IsSorcerySpeed = true });
                return true;
            }
            var match = Regex.Match(text, @"^firebending (?:(?<n>\d+)|X, where X is (?<what>.+?)\.?)$", Options);
            if (match.Success)
            {
                var count = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : ParseExpression(match.Groups["what"].Value);
                if (count == null) return false;
                AddTrigger(text, new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source), new Act(c =>
                {
                    c.Game.AddCombatMana(c.ControllerId, ManaType.R, Math.Max(0, count.Evaluate(c)));
                    Bending.Report(c, "fire");
                }));
                return true;
            }
            match = Regex.Match(text, $@"^(?<name>[a-z]+(?: ninjutsu)?)(?: (?<n>\d+))?(?: (?<cost>{Mana})|—(?<cost>.+?)\.?)$", Options);
            if (!match.Success) return false;
            var cost = ParseCost(match.Groups["cost"].Value);
            // X in a foretell or miracle cost is chosen as the spell is cast, so "it" can be used in the text of the spell.
            var isCastWithX = _isSeldom && cost?.Mana?.XCount > 0 && Regex.IsMatch(match.Groups["name"].Value, "^(?:foretell|miracle)$", Options);
            if (cost == null || (cost.HasX && !isCastWithX) || cost.TapsSource || cost.SacrificesSource) return false;
            var isOnlyMana = WithoutManaIsEmpty(cost);
            var number = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 0;
            var isFast = _typeLine.Contains("Instant") || _behavior.Keywords.Contains(Keyword.Flash);
            switch (match.Groups["name"].Value.ToLowerInvariant())
            {
                case "escalate":
                    if (!_isSpell || (cost.Mana != null && !isOnlyMana)) return false;
                    (_escalate, _escalateCost) = (cost.Mana, isOnlyMana ? null : cost);
                    return true;

                case "ninjutsu":
                case "commander ninjutsu":
                    if (_isSpell) return false;
                    foreach (var zone in match.Groups["name"].Value.StartsWith("c", StringComparison.OrdinalIgnoreCase) ? new[] { ZoneType.Hand, ZoneType.Command } : new[] { ZoneType.Hand })
                    {
                        var price = ParseCost(match.Groups["cost"].Value);
                        price.ReturnCount = 1;
                        price.Return = CreateUnblockedAttacker(onlyInBlockersStep: false);
                        _behavior.Activated.Add(new ActivatedAbility(text, price, new Mode(text, new Ninjutsu())) { Zone = zone });
                    }
                    return true;

                case "suspend":
                    if (number < 1) return false;
                    AddSpecialAction(text, cost, new ExileWithTimeCounters(CardSet.Source, number), false);
                    _behavior.Activated.Last().IsSuspend = true;
                    _behavior.HasSuspend = true;
                    _behavior.Triggers.AddRange(Suspend.CreateTriggers(text));
                    return true;

                case "foretell":
                    if (!isOnlyMana) return false;
                    AddSpecialAction(text, Cost.OfMana("{2}"), new Sequence(new ExileFaceDown(CardSet.Source), new Act(c => c.Game.Report(new TriggerEvent(TriggerType.Foretells) { PlayerId = c.ControllerId })),
                        new AllowPlaying(CardSet.Selected, Duration.Permanent) { OnlySpells = true, IsForLaterTurns = true, InsteadOfMana = cost.Mana, Name = "Foretell" }), false);
                    _behavior.Activated.Last().Condition = Condition.YourTurn;
                    _behavior.ForetellCost = cost.Mana;
                    return true;

                case "plot":
                    AddSpecialAction(text, cost, new Sequence(new ExilePermanent(CardSet.Source) { SelectsCards = true },
                        new AllowPlaying(CardSet.Selected, Duration.Permanent) { OnlySpells = true, IsForLaterTurns = true, IsFree = true, IsSorcerySpeed = true, Name = "Plot" }), true);
                    _behavior.Activated.Last().IsPlot = true;
                    return true;

                case "miracle":
                    if (!isOnlyMana) return false;
                    _behavior.Triggers.Add(new TriggeredAbility(text, new TriggerCondition(TriggerType.DrawsCard, TriggerSubject.Source),
                        new Mode(text, new CastNow(CardSet.Source) { IsFree = false, InsteadOfMana = cost.Mana, Name = "Miracle" })) { Zone = ZoneType.Hand });
                    return true;

                case "encore":
                    if (_isSpell) return false;
                    cost.ExilesSource = true;
                    AddFromGraveyard(text, cost, new Encore());
                    return true;

                case "scavenge":
                    if (_isSpell) return false;
                    cost.ExilesSource = true;
                    // The power that the card last had in the graveyard counts (702.97a, 608.2h).
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode("Put +1/+1 counters equal to its power on target creature.",
                        new AddCounters(CardSet.Target(), CounterType.PlusOnePlusOne, new Amount("its power", c => c.Remember(c.Source).Power)), new TargetSpec("target creature", new CardFilter("creature", "Creature"))))
                    {
                        Zone = ZoneType.Graveyard, IsSorcerySpeed = true
                    });
                    return true;

                case "reconfigure":
                    if (_isSpell) return false;
                    _behavior.IsReconfigurable = true;
                    var isAttached = new Condition("it is attached", c => c.Source.AttachedToId != null);
                    var filter = new CardFilter("other creature you control", "Creature") { Side = Side.You, ExcludesSource = true };
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode("Attach it to target creature you control.", new AttachTo(CardSet.Source, CardSet.Target()),
                        new TargetSpec("target creature you control", filter))) { IsSorcerySpeed = true });
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode("Unattach it.", new Act(c => c.Game.Unattach(c.Source.InstanceId)))) { IsSorcerySpeed = true, Condition = isAttached });
                    _behavior.Statics.Add(new StaticAbility(text) { AppliesTo = TriggerSubject.Source, Condition = isAttached, Change = new Modification { RemoveTypes = new[] { "Creature" } } });
                    return true;

                case "impending":
                    if (number < 1 || _isSpell) return false;
                    AddAlternative("Impending", cost);
                    var isImpending = new Condition("its impending cost was paid", c => CastingOption.Includes(c.Source.CastingOption, "Impending") && c.Source.GetCounters(CounterType.Time) > 0);
                    _behavior.Enters = _behavior.Enters ?? new EntersRule();
                    _behavior.Enters.MoreCounters.Add((CounterType.Time, new Amount("impending", c => Condition.CastWith("Impending").IsMet(c) ? number : 0)));
                    _behavior.Statics.Add(new StaticAbility(text) { AppliesTo = TriggerSubject.Source, Condition = isImpending, Change = new Modification { RemoveTypes = new[] { "Creature" } } });
                    AddTrigger(text, new TriggerCondition(TriggerType.EndStep) { Player = Side.You }, new RemoveCounters(CardSet.Source, CounterType.Time, 1), isImpending);
                    return true;
            }
            return false;
        }

        /// <summary>Set by "Escalate {G}", which comes before the modes.</summary>
        private ManaCost _escalate;
        private Cost _escalateCost;

        private static bool WithoutManaIsEmpty(Cost cost) => cost.Mana != null && cost.Text == cost.Mana.Text;

        /// <summary>Suspend, foretell and plot: from the hand, and without the stack.</summary>
        private void AddSpecialAction(string text, Cost cost, Effect effect, bool isSorcerySpeed) =>
            _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, effect)) { Zone = ZoneType.Hand, IsSpecialAction = true, IsSorcerySpeed = isSorcerySpeed });

        // ---------------------------------------------------------------- Gifts

        private static readonly Regex Gift = new Regex(@"^Gift (?<what>an? .+?)(?: \([^\n]*\))?$", Options | RegexOptions.Multiline);
        private static readonly Regex Promised = new Regex(@"If the gift (?<how>was|wasn't) promised, (?<instead>instead )?(?<text>[^.]+(?:\.""?|(?= instead)))(?<late> instead\.)?", Options);

        /// <summary>A permanent with a gift gives it when it enters (702.174b).</summary>
        private bool TryGiftOfPermanent(string line)
        {
            var gift = Gift.Match(line);
            if (_isSpell || !gift.Success) return false;
            var what = gift.Groups["what"].Value;
            var present = ParsePresent(this, what);
            if (present == null) return false;
            _behavior.CastingOptions.Add(new CastingOption("Gift " + what) { IsGift = true });
            AddTrigger(line, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new GiveGift(present), Condition.CastWith("Gift " + what));
            return true;
        }

        private static Effect ParsePresent(OracleParser parser, string what) => parser.ParsePredicate(PlayerSet.Deciding, what == "a card" ? "draw a card" : what == "an extra turn" ? "take an extra turn after this one"
            : what == "an Octopus" ? "create an 8/8 blue Octopus creature token" : $"create {what}{(what.Contains("Fish") ? "" : " token")}".Replace("a tapped Fish", "a tapped 1/1 blue Fish creature token"));

        /// <summary>
        /// A spell with a gift is read twice, once with the promise and once without it, because the promise can change its
        /// targets.
        /// </summary>
        private static CardBehavior ParseWithGift(string name, string manaCost, string typeLine, string oracleText)
        {
            var gift = Gift.Match(oracleText);
            if (!gift.Success || !(typeLine.Contains("Instant") || typeLine.Contains("Sorcery"))) return null;
            // "If the gift was promised, do this, and until your next turn, do that": both parts need the promise.
            var text = Regex.Replace(Gift.Replace(oracleText, "").Trim(), @"(If the gift was promised, )([^.]+), and (until your next turn, )", "$1$2. $1$3", Options);
            // "Put a counter on it if the gift was promised" says the same in the other order.
            text = Regex.Replace(text, @"(?<=^|\. |\n)([A-Z][^.\n]*?) if the gift was promised\.", m => $"If the gift was promised, {char.ToLowerInvariant(m.Groups[1].Value[0])}{m.Groups[1].Value.Substring(1)}.");
            text = Regex.Replace(text, @"\bThen if the gift was promised and (that creature isn't legendary), ", "If the gift was promised, if $1, ");
            string Rewrite(bool isPromised) => string.Join("\n", text.Split('\n').Select(line =>
            {
                while (Promised.Match(line) is Match match && match.Success)
                {
                    var applies = (match.Groups["how"].Value == "was") == isPromised;
                    var before = line.Substring(0, match.Index).Trim();
                    // "Instead" replaces the sentence before it.
                    if (applies && (match.Groups["instead"].Success || match.Groups["late"].Success)) before = string.Join(" ", SplitSentences(before).Reverse().Skip(1).Reverse());
                    var then = applies ? Capitalize(match.Groups["text"].Value.Substring(0, 1)) + match.Groups["text"].Value.Substring(1).Replace(" also ", " ") : "";
                    line = string.Join(" ", new[] { before, then, line.Substring(match.Index + match.Length).Trim() }.Where(t => t.Length > 0));
                }
                return line;
            }));

            var (without, with) = (Parse(name, manaCost, typeLine, Rewrite(false)), Parse(name, manaCost, typeLine, Rewrite(true)));
            var receiver = new OracleParser(name, manaCost, typeLine);
            var what = gift.Groups["what"].Value;
            var present = ParsePresent(receiver, what);
            if (present == null || without.UnimplementedLines.Count + with.UnimplementedLines.Count > 0 || without.Spell == null || with.Spell == null || with.Spell.MinimumModes != with.Spell.Modes.Count) return null;
            var modes = new[] { new Mode($"Gift {what}", new GiveGift(present)) }.Concat(with.Spell.Modes).ToArray();
            without.CastingOptions.Add(new CastingOption("Gift " + what) { IsGift = true, Ability = new SpellAbility(with.Spell.Text, modes) { MinimumModes = modes.Length, MaximumModes = modes.Length } });
            without.ImplementedLines.Clear();
            without.ImplementedLines.AddRange(SplitLines(oracleText));
            return without;
        }

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] MechanicPlayerRules =
        {
            new Rule("become the monarch", (p, m) =>
            {
                var who = p._who;
                return new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList()) c.Game.BecomeMonarch(player.PlayerId);
                });
            }),
            new Rule($"get (?<e>{Energy})", (p, m) => new AddPlayerCounters(p._who, CounterType.Energy, m.Groups["e"].Length / 3)),
            new Rule(@"get (?<n>#|an amount of) \{E\}(?: equal to (?<what>.+))?", (p, m) => m.Groups["what"].Success
                ? p.WithExpression(m, n => new AddPlayerCounters(p._who, CounterType.Energy, n)) : p.With(m, n => new AddPlayerCounters(p._who, CounterType.Energy, n))),
            new Rule("gets? (?<n>#|that many) rad counters?", (p, m) =>
            {
                var count = m.Groups["n"].Value.Equals("that many", StringComparison.OrdinalIgnoreCase) ? p._scope.ThatMuch : p.ParseNumber(m.Groups["n"].Value);
                return count == null ? null : new AddPlayerCounters(p._who, CounterType.Rad, count);
            }),
            new Rule("get (?<n>#) experience counters?", (p, m) => p.With(m, n => new AddPlayerCounters(p._who, CounterType.Experience, n))),
            new Rule("earthbend (?<n>#|X)", (p, m) =>
            {
                if (!p.IsYou) return null;
                p._scope.Targets.Add(new TargetSpec("target land you control", new CardFilter("land you control", "Land") { Side = Side.You }));
                var land = p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1));
                return p.With(m, n => new Sequence(
                    new ChangeUntilEot(land, _ => new Modification { AddTypes = new[] { "Creature" }, Keywords = new[] { Keyword.Haste }, SetPower = 0, SetToughness = 0 }) { Duration = Duration.Permanent },
                    new AddCounters(land, CounterType.PlusOnePlusOne, n),
                    new SetUpTrigger("Return it to the battlefield tapped.", new TriggerCondition(TriggerType.LeavesBattlefield) { Fits = (e, _) => e.MovesTo == ZoneType.Graveyard || e.MovesTo == ZoneType.Exile },
                        new MoveToZone(CardSet.TriggerCard, ZoneType.Battlefield) { IsTapped = true, UnderYourControl = true }) { Cards = land },
                    // Without the land there is no such trigger, and then nobody has earthbent (701.66b).
                    new Act(c =>
                    {
                        if (land.Find(c).Count > 0) Bending.Report(c, "earth");
                    })));
            }),
        };

        private static readonly Rule[] MechanicRules =
        {
            new Rule("the Ring tempts (?<who>you|that player|target player|each player)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : new RingTempts(who);
            }),
            new Rule("airbend (?<cards>up to one (?:other )?target creature or spell)", (p, m) =>
            {
                var isOther = m.Value.Contains("other");
                p._scope.Targets.Add(new TargetSpec("up to one creature or spell", new CardFilter("creature", "Creature") { ExcludesSource = isOther }) { AlsoSpells = new CardFilter("spell"), IsOptional = true });
                return new Airbend(p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1)));
            }),
            new Rule("airbend (?<cards>.+)", (p, m) => p.On(m, c => new Airbend(c), allowGroups: true)),
            new Rule("create an? (?<role>[A-Z][a-z]+(?: Hero)?) Role token attached to (?<cards>.+)", (p, m) =>
            {
                var role = Tokens.FindRole(m.Groups["role"].Value);
                return role == null ? null : p.On(m, c => new CreateRole(role, c));
            }),
            new Rule(@"exile ~ with (?<n>#) time counters on it", (p, m) =>
            {
                var number = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return number < 1 ? null : new Act(c =>
                {
                    c.Game.MoveCard(c.Source.InstanceId, ZoneType.Exile);
                    if (c.Source.Zone == ZoneType.Exile) c.Game.AddCounters(c.Source.InstanceId, CounterType.Time, number);
                });
            })
        };

        private Condition ParseMechanicCondition(string text)
        {
            var match = Regex.Match(text, "^(?<who>you're|you are|an opponent is|that player is|you aren't|you're not|there is no|no one is|the monarch isn't you)(?: the)?(?: monarch)?$", Options);
            if (match.Success && text.Contains("monarch"))
            {
                switch (match.Groups["who"].Value.ToLowerInvariant())
                {
                    case "you're":
                    case "you are": return new Condition(text, c => c.State.MonarchId == c.ControllerId);
                    case "an opponent is": return new Condition(text, c => c.State.MonarchId != null && c.State.MonarchId != c.ControllerId);
                    case "you're not":
                    case "you aren't": return new Condition(text, c => c.State.MonarchId != c.ControllerId);
                    case "there is no":
                    case "no one is": return new Condition(text, c => c.State.MonarchId == null);
                    case "that player is":
                        var who = _scope.ThatPlayer;
                        return who == null ? null : new Condition(text, c => who.Find(c).Any(o => o.PlayerId == c.State.MonarchId));
                }
                return null;
            }
            if (Regex.IsMatch(text, "^you have the city's blessing$", Options)) return new Condition(text, c => c.Controller.HasCitysBlessing);
            if (Regex.IsMatch(text, "^you have an enduring story$", Options)) return new Condition(text, c => c.Controller.HasEnduringStory);
            if (Regex.IsMatch(text, "^you don't have the city's blessing$", Options)) return new Condition(text, c => !c.Controller.HasCitysBlessing);
            if (Regex.IsMatch(text, "^you have max speed$", Options)) return new Condition(text, c => c.Controller.Speed >= Designations.MaximumSpeed);
            match = Regex.Match(text, "^(?:~|this spell) was (?<name>foretold|suspended)$", Options);
            if (match.Success) return Condition.CastWith(match.Groups["name"].Value == "foretold" ? "Foretell" : "Suspend");
            match = Regex.Match(text, "^you have (?<n>[a-z]+) or more (?<type>energy|experience) counters$", Options);
            if (match.Success && ParseWord(match.Groups["n"].Value.ToLowerInvariant()) is int count && count > 0) return new Condition(text, c => c.Controller.GetCounters(match.Groups["type"].Value) >= count);
            if (Regex.IsMatch(text, "^~ is your Ring-bearer$", Options)) return new Condition(text, c => c.Controller.RingBearer == c.Source);
            return null;
        }

        private List<TriggerCondition> ParseMechanicEvent(string text)
        {
            var match = Regex.Match(text, "^(?<who>you|an opponent|a player) becomes? the monarch$", Options);
            if (match.Success)
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.BecomesMonarch) { Player = ParseSide(match.Groups["who"].Value) });
            }
            if (Regex.IsMatch(text, "^the Ring tempts you$", Options))
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.TemptedByRing) { Player = Side.You });
            }
            match = Regex.Match(text, "^you choose a creature as your Ring-bearer$", Options);
            if (match.Success)
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.TemptedByRing) { Player = Side.You, Fits = (e, _) => e.Card != null });
            }
            return null;
        }

        private static readonly CardSet RingBearer = new CardSet("your Ring-bearer", c => c.Controller.RingBearer is CardInstance card ? new[] { card } : Enumerable.Empty<CardInstance>());
    }
}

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
    // Keywords, events and rules that are always true, as cards that are seldom played word them.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Whole lines

        private static readonly (Regex From, string To)[] SeldomLines = new[]
        {
            (@"^Bloodthirst X$", "~ enters with X +1/+1 counters on it, where X is the total amount of damage dealt to your opponents this turn."),
            (@"^Bloodthirst (\d+)$", "If an opponent was dealt damage this turn, ~ enters with $1 +1/+1 counters on it."),
            (@"^Gravestorm$", "When you cast ~, copy it for each permanent put into a graveyard from the battlefield this turn. You may choose new targets for the copies."),
            (@"^(~ can't be blocked) if (an? .+ this turn)\.$", "$1 as long as $2."),
            (@"^You have no maximum hand size and don't lose the game for having 0 or less life\.$", "You have no maximum hand size. You don't lose the game for having 0 or less life."),
            (@"^You can't lose the game\.$", "You can't lose the game and your opponents can't win the game."),
            (@"^You may play lands and cast spells from among cards exiled with ~\. If you cast a spell this way, you may spend mana as though it were mana of any color to cast it\.$",
                "You may play lands and cast spells from among cards exiled with ~, and you may spend mana as though it were mana of any color to cast those spells."),
            (@"^As an additional cost to cast ~, forage or pay (\{[^}]+\})\.$", "As an additional cost to cast ~, exile three cards from your graveyard, sacrifice a Food, or pay $1.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        /// <summary>Keywords that would otherwise be taken for ones that do nothing yet.</summary>
        private static readonly Regex SeldomKeyword = new Regex(@"^(?:Bloodthirst|Cumulative upkeep—Flip a coin|Gravestorm|Enlist|Teamwork|Crew \d+\. Activate|Ward—Discard a card at random|Warp \{X\}|Reconfigure—Pay|Exhaust — [^:]+: Add |Kicker .+ and/or )", Options);
        private static readonly Regex NotesSomething = new Regex(@"^As ~ enters, (?:(?<life>note your life total)|(?<pay>pay any amount of life)|choose another creature you control)\.$", Options);
        private static readonly Regex OftenLimitedCrew = new Regex(@"^(?<crew>Crew \d+)\. Activate only once each turn\.$", Options);
        private static readonly Regex KickerAndOr = new Regex($@"^Kicker (?<one>{Mana}) and/or (?<two>{Mana})$", Options);
        private static readonly Regex FlashByTapping = new Regex(@"^You may cast ~ as though it had flash by tapping (?<what>[^.]+) in addition to paying its other costs\.$", Options);
        private static readonly Regex TapsATeam = new Regex(@"^Teamwork (?<n>\d+)$", Options);
        private static readonly Regex HasIfYouControl = new Regex("^(?<who>Equipped creature|Enchanted creature) has (?<list>[a-z ]+ if you control an? [A-Za-z]+(?:, [a-z ]+ if you control an? [A-Za-z]+)+), and (?<last>[a-z ]+ if you control an? [A-Za-z]+)\\.$", Options);
        private static readonly Regex EntersWithMany = new Regex(@"^~ enters with (?<list>an? [a-z0-9+/-]+ counter(?:, an? [a-z0-9+/-]+ counter)+), and (?<last>an? [a-z0-9+/-]+ counter) on it\.$", Options);
        private static readonly Regex RevealsAtStart = new Regex(@"^You may reveal ~ from your opening hand\. If you do, (?<then>.+)$", Options);
        private static readonly Regex PaysToCastBuried = new Regex(@"^You may cast ~ from your graveyard by (?<cost>[^.]+?) (?<how>in addition to paying its other costs|rather than paying its mana cost)\.$", Options);

        private bool TrySeldomLine(string line)
        {
            if (TryGraveyardTrigger(line) || TryRestLine(line) || TryEndLine(line) || TryOwnLine(line)) return true;
            // An ability that triggers as the spell is cast, and is put onto the stack above it.
            if (_isSpell && line.StartsWith("When you cast ~, ", StringComparison.OrdinalIgnoreCase)) return TryTrigger(line);
            foreach (var (from, to) in SeldomLines)
            {
                if (from.IsMatch(line)) return from.Replace(line, to).Split('\n').All(TryLine);
            }
            if (string.Equals(line, "Enlist", StringComparison.OrdinalIgnoreCase))
            {
                _scope.Mention(CardSet.Source);
                var tapping = ParseEffect("you may tap an untapped nonattacking creature you control without summoning sickness. When you do, ~ gets +X/+0 until end of turn, where X is the tapped creature's power.");
                if (tapping != null) _behavior.Statics.Add(new StaticAbility(line) { AsItAttacks = new Enlist(tapping) });
                return tapping != null;
            }
            var match = NotesSomething.Match(line);
            if (match.Success)
            {
                _behavior.Notes = match.Groups["life"].Success ? EnteringNote.LifeTotal : match.Groups["pay"].Success ? EnteringNote.LifePaid : EnteringNote.OtherCreature;
                return true;
            }
            match = OftenLimitedCrew.Match(line);
            if (match.Success)
            {
                if (!TryKeywordLine(match.Groups["crew"].Value, line) && !TryLine(match.Groups["crew"].Value)) return false;
                _behavior.Activated.Last().IsOncePerTurn = true;
                return true;
            }
            match = KickerAndOr.Match(line);
            if (match.Success)
            {
                foreach (var mana in new[] { match.Groups["one"].Value, match.Groups["two"].Value })
                {
                    if (!ManaCost.Parse(mana).IsSupported) return false;
                    _behavior.CastingOptions.Add(new CastingOption(KickedWith + mana) { Extra = Cost.OfMana(mana) });
                }
                return true;
            }
            match = FlashByTapping.Match(line);
            if (match.Success)
            {
                var tapping = ParseCost("Tap " + match.Groups["what"].Value);
                if (tapping == null) return false;
                _behavior.CastingOptions.Add(new CastingOption("With flash") { Extra = tapping, IsAnyTime = true });
                return true;
            }
            match = TapsATeam.Match(line);
            if (match.Success)
            {
                _behavior.CastingOptions.Add(new CastingOption("Teamwork") { Extra = new Cost { TapPower = int.Parse(match.Groups["n"].Value) } });
                return true;
            }
            match = HasIfYouControl.Match(line);
            if (match.Success)
            {
                return match.Groups["list"].Value.Split(new[] { ", " }, StringSplitOptions.None).Append(match.Groups["last"].Value).All(part =>
                {
                    var at = part.IndexOf(" if ", StringComparison.Ordinal);
                    return TryLine($"As long as {part.Substring(at + 4)}, {match.Groups["who"].Value.ToLowerInvariant()} has {part.Substring(0, at)}.");
                });
            }
            match = EntersWithMany.Match(line);
            if (match.Success && !_isSpell)
            {
                _behavior.Enters = _behavior.Enters ?? new EntersRule();
                foreach (var part in match.Groups["list"].Value.Split(new[] { ", " }, StringSplitOptions.None).Append(match.Groups["last"].Value))
                {
                    _behavior.Enters.MoreCounters.Add((Regex.Match(part, "^an? (?<type>.+) counter$", Options).Groups["type"].Value.ToLowerInvariant(), 1));
                }
                return true;
            }
            match = RevealsAtStart.Match(line);
            if (match.Success) return TryOpeningReveal(match.Groups["then"].Value, line);
            match = PaysToCastBuried.Match(line);
            if (match.Success)
            {
                var text = Regex.Replace(Regex.Replace(match.Groups["cost"].Value, @"\bpaying ", "pay ", Options), @"\b(sacrific|discard|exil)ing ", x => x.Groups[1].Value + (x.Groups[1].Value.ToLowerInvariant() == "discard" ? " " : "e "), Options);
                var cost = ParseCost(text.Replace(" and ", ", "));
                if (cost == null || cost.HasX || cost.TapsSource) return false;
                var isInstead = match.Groups["how"].Value.StartsWith("rather", StringComparison.OrdinalIgnoreCase);
                if (isInstead == (cost.Mana == null)) return false;
                _behavior.CastingOptions.Add(new CastingOption("Cast from the graveyard")
                {
                    IsFromGraveyard = true, StaysAfterwards = true, InsteadOfMana = isInstead ? cost.Mana : null, Extra = isInstead ? WithoutMana(cost) : cost
                });
                return true;
            }
            return false;
        }

        /// <summary>The names of kickers of which a card has two, such as "Kicker {G}".</summary>
        internal const string KickedWith = Keyword.Kicker + " ";

        /// <summary>What a card that was shown from the opening hand does later.</summary>
        private bool TryOpeningReveal(string then, string line)
        {
            var upkeep = Regex.Match(then, @"^(?:at the beginning of your first upkeep, (?<does>.+)|(?<does>[^.]+) at the beginning of your first upkeep\.)$", Options);
            var spells = Regex.Match(then, "^when each opponent casts their first spell of the game, (?<does>.+)$", Options);
            if (!upkeep.Success && !spells.Success) return false;
            _scope = new Scope();
            if (spells.Success)
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                _scope.Mention(CardSet.TriggerCard);
            }
            var does = (upkeep.Success ? upkeep : spells).Groups["does"].Value.TrimEnd('.') + ".";
            var effect = ParseEffect(Wording.Capitalize(does));
            if (effect == null || _scope.Targets.Count > 0) return false;
            var when = upkeep.Success ? new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }
                : new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("spells")) { Player = Side.Opponent, Fits = (e, c) => c.State.SpellsCast.Count(s => s.PlayerId == e.PlayerId) == 1 };
            _behavior.OpeningReveal = new SetUpTrigger(Wording.Capitalize(does), when, effect) { IsRepeated = spells.Success };
            return true;
        }

        // ---------------------------------------------------------------- Events

        private static readonly Regex HurtsAttached = new Regex("^(?:(?<by>an? [a-z ]+?)|(?<it>equipped creature|enchanted creature)) deals damage to (?:(?<walker>enchanted planeswalker|enchanted creature)|(?<any>an? [a-z ]+))$", Options);
        private static readonly Regex ExactlyKills = new Regex("^a source you control deals noncombat damage to a creature equal to that creature's toughness$", Options);
        private static readonly Regex HurtsMany = new Regex("^an? (?<what>[a-z]+) source you control deals damage to one or more permanents and/or players$", Options);
        private static readonly Regex OwnedByYou = new Regex("^an? (?<what>[a-z ]+) you own but don't control (?<does>attacks|dies|enters)$", Options);
        private static readonly Regex UsesTheirs = new Regex("^an opponent activates an ability of an? (?<what>[a-z ]+?)(?: they control)?$", Options);
        private static readonly Regex AimedBySpells = new Regex("^(?<who>an? .+?) becomes the target of an instant or sorcery spell$", Options);
        private static readonly Regex AbilityAims = new Regex("^you activate an ability that targets a creature or player$", Options);
        private static readonly Regex SpellWithSymbols = new Regex("^you cast an? (?<what>[a-z ]*?)spell with one or more (?<color>[a-z]+) mana symbols in its mana cost$", Options);
        private static readonly Regex TwoKindsOfSpell = new Regex("^you cast an? (?<one>[A-Za-z]+) creature or (?<two>[a-z]+ creature) spell$", Options);
        private static readonly Regex NewKindOfCreature = new Regex("^you cast a creature spell that doesn't share a creature type with a creature you control or a creature card in your graveyard$", Options);
        private static readonly Regex UsesGraveyard = new Regex("^you cast a spell from your graveyard or activate an ability of a card in your graveyard$", Options);
        private static readonly Regex ManyHurt = new Regex("^one or more of your opponents are dealt combat damage(?<own> during your turn)?$", Options);
        private static readonly Regex ExcessHurt = new Regex("^(?<group>one or more|an?) (?<what>creatures? (?:your opponents control|an opponent controls)) (?:are|is) dealt excess noncombat damage$", Options);
        private static readonly Regex Exiled = new Regex("^one or more (?<other>other )?cards are put into exile from (?<from>graveyards and/or the battlefield|anywhere)(?<own> during your turn)?$", Options);
        private static readonly Regex RollsExactly = new Regex(@"^you roll (?:an? (?<n>\d+)|(?<best>a die's highest natural result))$", Options);
        private static readonly Regex TransformsInto = new Regex("^an? (?<what>[a-z ]+ you control) transforms into an? (?<into>[A-Z][a-z]+)$", Options);
        private static readonly Regex CountersReach = new Regex(@"^the (?<n>sixth|seventh|eighth|ninth|tenth|eleventh|twelfth) (?<type>[+-]1/[+-]1|[a-z]+) counter is put on ~$", Options);
        private static readonly Regex CastByAnyone = new Regex("^an? (?<what>[a-z ]*?spell) is cast during your turn$", Options);
        private static readonly Regex HeldByAnother = new Regex("^a player other than ~'s owner controls it$", Options);
        private static readonly Regex Attacked = new Regex("^one or more of your opponents are attacked$", Options);
        private static readonly Regex WinsClash = new Regex("^you win a clash$", Options);
        private static readonly Regex DressedHits = new Regex("^(?<who>an? creature you control) with an? (?<what>legendary Equipment|Aura|Equipment) attached to it (?<does>.+)$", Options);

        private static readonly CardSet DamageSource = new CardSet("that creature", c => c.Trigger?.Source is CardInstance card && card.Zone == ZoneType.Battlefield ? new[] { card } : Array.Empty<CardInstance>());

        private List<TriggerCondition> ParseSeldomEvent(string text)
        {
            if ((ParseRestEvent(text) ?? ParseEndEvent(text) ?? ReadFrom(OwnEvents, text) ?? ReadFrom(OddEvents, text) ?? ReadFrom(OldFamilyEvents, text) ?? ReadFrom(AbilityWordEvents, text) ?? ReadFrom(NewSetEvents, text)) is List<TriggerCondition> rest) return rest;
            var match = HurtsAttached.Match(text);
            if (match.Success && match.Groups["it"].Success != match.Groups["walker"].Success)
            {
                var by = match.Groups["by"].Success ? ParseDamageSource(match.Groups["by"].Value) : null;
                var hurt = match.Groups["any"].Success ? ParsePermanents(Regex.Replace(match.Groups["any"].Value, "^an? ", "", Options)) : null;
                if (match.Groups["by"].Success ? by == null : hurt == null) return null;
                _scope.Mention(hurt == null ? DamageSource : CardSet.TriggerCard);
                _scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.IsDealtDamage, hurt == null ? TriggerSubject.Attached : TriggerSubject.Matching, hurt)
                {
                    IsForEachSource = true, Fits = (e, c) => e.Source != null && (by == null ? e.Source.InstanceId == c.Source.AttachedToId : by.Matches(e.Source, c))
                });
            }
            if (ExactlyKills.IsMatch(text))
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.IsDealtDamage, TriggerSubject.Matching, CardFilter.Creature)
                {
                    IsForEachSource = true, Fits = (e, c) => !e.IsCombatDamage && e.Source?.ControllerId == c.ControllerId && e.Amount == e.Snapshot.Toughness
                });
            }
            match = HurtsMany.Match(text);
            if (match.Success)
            {
                var color = ParseColor(match.Groups["what"].Value);
                return color == null ? null : One(new TriggerCondition(TriggerType.DealsDamage) { Fits = (e, c) => e.IsAllDamage && e.Snapshot?.ControllerId == c.ControllerId && e.Snapshot.Looks.Colors.Contains(color.Value) });
            }
            match = OwnedByYou.Match(text);
            if (match.Success)
            {
                var found = ParseEvent($"a {match.Groups["what"].Value} {match.Groups["does"].Value}");
                return found == null ? null : Demand(found, (e, c) => e.Card.OwnerId == c.ControllerId && (e.Snapshot?.ControllerId ?? e.Card.ControllerId) != c.ControllerId);
            }
            match = UsesTheirs.Match(text);
            if (match.Success)
            {
                var what = ParsePermanents(match.Groups["what"].Value);
                if (what == null) return null;
                _scope.Mention(CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return new[] { TriggerType.ActivatesAbility, TriggerType.ActivatesManaAbility }.Select(type => new TriggerCondition(type)
                {
                    Player = Side.Opponent, Fits = (e, c) => (e.Snapshot?.ControllerId ?? e.Card.ControllerId) == e.PlayerId && what.MatchesSnapshot(e.Snapshot, c)
                }).ToList();
            }
            match = AimedBySpells.Match(text);
            if (match.Success)
            {
                return Demand(ParseEvent(match.Groups["who"].Value + " becomes the target of a spell"), (e, c) => e.Item?.Kind == StackItemKind.Spell && c.State.GetCard(e.Item.SourceCardId) is CardInstance spell && (spell.Face.HasType("Instant") || spell.Face.HasType("Sorcery")));
            }
            if (AbilityAims.IsMatch(text))
            {
                return One(new TriggerCondition(TriggerType.ActivatesAbility)
                {
                    Player = Side.You,
                    Fits = (e, c) => e.Item?.Targets.Any(t => t.PlayerId != null || (t.CardId is int id && c.State.TryGetCard(id, out var aimed) && aimed.Zone == ZoneType.Battlefield && aimed.IsCreature)) == true
                });
            }
            match = SpellWithSymbols.Match(text);
            if (match.Success)
            {
                var color = ParseColor(match.Groups["color"].Value);
                var found = color == null ? null : ParseEvent($"you cast a {match.Groups["what"].Value}spell");
                if (found == null) return null;
                _scope.ThatMuch = new Amount("its mana symbols", c => c.Trigger?.Card?.Face.ManaCost?.CountSymbols(color.Value) ?? 0);
                return Demand(found, (e, _) => e.Card.Face.ManaCost?.CountSymbols(color.Value) > 0);
            }
            match = TwoKindsOfSpell.Match(text);
            if (match.Success)
            {
                var (one, two) = (ParseSpells(match.Groups["one"].Value + " creature spell"), ParseSpells(match.Groups["two"].Value + " spell"));
                var found = one == null || two == null ? null : ParseEvent("you cast a creature spell");
                return found == null ? null : Demand(found, (e, c) => one.Value.Filter.MatchesSnapshot(e.Snapshot, c) || two.Value.Filter.MatchesSnapshot(e.Snapshot, c));
            }
            if (NewKindOfCreature.IsMatch(text))
            {
                return Demand(ParseEvent("you cast a creature spell"), (e, c) => !c.Controller.Battlefield.Where(o => o.IsCreature).Concat(c.Controller.Graveyard.Where(o => o.Face.IsCreature))
                    .Any(o => o != e.Card && Subtypes.ShareCreatureType(o.Effective, e.Card.Effective)));
            }
            if (UsesGraveyard.IsMatch(text))
            {
                var cast = ParseEvent("you cast a spell from your graveyard");
                return cast?.Append(new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, c) => (e.Item?.Ability as ActivatedAbility)?.Zone == ZoneType.Graveyard && e.Card.OwnerId == c.ControllerId })
                    .Append(new TriggerCondition(TriggerType.ActivatesManaAbility) { Player = Side.You, Fits = (e, c) => e.CameFrom == ZoneType.Graveyard && e.Card.OwnerId == c.ControllerId }).ToList();
            }
            match = ManyHurt.Match(text);
            if (match.Success)
            {
                var isOwn = match.Groups["own"].Success;
                return One(new TriggerCondition(TriggerType.PlayerIsDealtDamage)
                {
                    Player = Side.Opponent, IsOncePerMoment = true, IsOnceForAllPlayers = true, Fits = (e, c) => e.IsCombatDamage && (!isOwn || c.State.ActivePlayerId == c.ControllerId)
                });
            }
            match = ExcessHurt.Match(text);
            if (match.Success)
            {
                return One(new TriggerCondition(TriggerType.IsDealtDamage, TriggerSubject.Matching, new CardFilter("creature an opponent controls", "Creature") { Side = Side.Opponent })
                {
                    IsOncePerMoment = match.Groups["group"].Value.StartsWith("one", StringComparison.OrdinalIgnoreCase), Fits = (e, _) => !e.IsCombatDamage && e.Excess > 0
                });
            }
            match = Exiled.Match(text);
            if (match.Success)
            {
                var (isOther, isAnywhere, isOwn) = (match.Groups["other"].Success, match.Groups["from"].Value.Equals("anywhere", StringComparison.OrdinalIgnoreCase), match.Groups["own"].Success);
                return One(new TriggerCondition(TriggerType.PutIntoExile)
                {
                    IsOncePerMoment = true, IsOnceForAllPlayers = true,
                    Fits = (e, c) => !e.Card.IsToken && !(isOther && e.Card == c.Source) && (isAnywhere || e.CameFrom == ZoneType.Graveyard || e.CameFrom == ZoneType.Battlefield) && (!isOwn || c.State.ActivePlayerId == c.ControllerId)
                });
            }
            match = RollsExactly.Match(text);
            if (match.Success)
            {
                var n = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 0;
                return One(new TriggerCondition(TriggerType.RollsDie) { Player = Side.You, Fits = (e, _) => n > 0 ? e.Die.Result == n : e.Die.Natural == e.Die.Sides });
            }
            match = TransformsInto.Match(text);
            if (match.Success && ParseType(match.Groups["into"].Value) is string into)
            {
                var what = Regex.Replace(match.Groups["what"].Value, " you control$", "", Options);
                return Demand(ParseEvent($"a {what} you control transforms"), (e, _) => e.Card.Effective.HasType(into));
            }
            match = CountersReach.Match(text);
            if (match.Success)
            {
                var number = 6 + Array.IndexOf(new[] { "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth" }, match.Groups["n"].Value.ToLowerInvariant());
                return One(new TriggerCondition(TriggerType.CounterPlaced, TriggerSubject.Source) { CounterType = match.Groups["type"].Value.ToLowerInvariant(), CounterNumber = number });
            }
            match = CastByAnyone.Match(text);
            if (match.Success) return Demand(ParseEvent("a player casts a " + match.Groups["what"].Value), (_, c) => c.State.ActivePlayerId == c.ControllerId);
            if (HeldByAnother.IsMatch(text))
            {
                _scope.Mention(CardSet.Source);
                _scope.ThatPlayer = PlayerSet.You;
                return One(new TriggerCondition(TriggerType.StateHolds) { Fits = (_, c) => c.Source.Zone == ZoneType.Battlefield && c.Source.ControllerId != c.Source.OwnerId });
            }
            // Once for all of them, and not once for each.
            if (Attacked.IsMatch(text)) return ParseEvent("one or more creatures attack one or more of your opponents");
            if (WinsClash.IsMatch(text)) return One(new TriggerCondition(TriggerType.WinsClash) { Player = Side.You });
            match = DressedHits.Match(text);
            if (match.Success)
            {
                var what = match.Groups["what"].Value;
                var isLegend = what.StartsWith("legendary", StringComparison.OrdinalIgnoreCase);
                var type = Capitalize(isLegend ? "Equipment" : what);
                return Demand(ParseEvent($"{match.Groups["who"].Value} {match.Groups["does"].Value}"), (e, c) => c.State.Battlefield.Any(o => o.AttachedToId == e.Card.InstanceId && o.Effective.HasType(type) && (!isLegend || o.Effective.HasType("Legendary"))));
            }
            return null;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] SeldomStaticRules =
        {
            // Costs.
            new StaticRule(@"(?<who>enchanted [a-z]+|equipped creature)'s activated abilities cost \{(?<n>\d+)\} less to activate(?<limit>\. This effect can't reduce the mana in that cost to less than one mana)?", (p, m) =>
                Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.Any, Cards = p.ParseRuleCards(m.Groups["who"].Value.Contains("quipped") ? "equipped creature" : "enchanted permanent"), Amount = int.Parse(m.Groups["n"].Value), LeavesOneMana = m.Groups["limit"].Success })),
            new StaticRule(@"spells your opponents cast cost (?<spells>\{\d+\}) more to cast and abilities your opponents activate cost \{(?<n>\d+)\} more to activate unless they're mana abilities", (p, m) => new[]
            {
                new StaticAbility(m.Value) { CostChange = new CostChange(new CardFilter("spells"), Side.Opponent, null, ManaCost.Parse(m.Groups["spells"].Value)) },
                Rules(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.Opponent, Amount = -int.Parse(m.Groups["n"].Value), OnlyAbilities = a => !a.IsSpecialAction })
            }),
            new StaticRule(@"spells you cast cost \{(?<n>\d+)\} less to cast for each card with the same name as that spell in your graveyard", (p, m) => new[]
            {
                new StaticAbility(m.Value) { CostChange = new CostChange(new CardFilter("spells"), Side.You, ManaCost.Parse($"{{{m.Groups["n"].Value}}}")) { TimesFor = (c, card) => c.Controller.Graveyard.Count(o => o != card && o.HasNameOf(card)) } }
            }),
            new StaticRule(@"your commander costs \{(?<n>\d+)\} less to cast for each time it's been cast from the command zone this game", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    CostChange = new CostChange(new CardFilter("your commander") { Where = (card, c) => card.IsCommander && card.OwnerId == c.Source.ControllerId }, Side.Any, ManaCost.Parse($"{{{m.Groups["n"].Value}}}")) { TimesFor = (c, card) => c.Controller.CommanderTaxByCardId.TryGetValue(card.InstanceId, out var tax) ? tax / GameEngine.CommanderTaxStep : 0 }
                }
            }),
            new StaticRule(@"spells (?<who>you|your opponents) cast cost \{(?<n>\d+)\} (?<how>less|more) to cast for each target", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    CostChange = m.Groups["how"].Value.Equals("less", StringComparison.OrdinalIgnoreCase)
                        ? new CostChange(new CardFilter("spells"), ParseSide(m.Groups["who"].Value), ManaCost.Parse($"{{{m.Groups["n"].Value}}}")) { IsForEachTarget = true }
                        : new CostChange(new CardFilter("spells"), ParseSide(m.Groups["who"].Value), null, ManaCost.Parse($"{{{m.Groups["n"].Value}}}")) { IsForEachTarget = true }
                }
            }),
            new StaticRule(@"you may pay (?<n>[a-z]+) \{E\} rather than pay the mana cost for (?<what>(?:[a-z]+ )?spells) you cast", (p, m) =>
            {
                var (n, spells) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), p.ParseSpells(m.Groups["what"].Value));
                return n < 1 || spells == null ? null : new[] { ZoneType.Hand, ZoneType.Command }.Select(zone => Rules(m, new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.You, Zone = zone, ForSpells = true, InsteadOfMana = ManaCost.Parse("{0}"), Extra = new Cost { Energy = n }, Cards = spells.Value.Filter
                }));
            }),

            // Casting from elsewhere.
            new StaticRule(@"you may (?<lands>play lands and )?cast (?<what>[a-z ]*?spells) from among cards (?<whose>you own in exile|in exile) with (?<type>[a-z]+) counters on them", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                if (spells == null) return null;
                var (type, filter) = (m.Groups["type"].Value.ToLowerInvariant(), spells.Value.Filter);
                bool HasOne(CardInstance card) => card.GetCounters(type) > 0;
                RuleChange Create(CardFilter cards) => new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Exile, OfAnyOwner = m.Groups["whose"].Value.StartsWith("in", StringComparison.OrdinalIgnoreCase), Cards = cards };
                var rule = Create(new CardFilter("spells with such counters") { Where = (card, c) => HasOne(card) && filter?.Matches(card, c) != false });
                rule.ForSpells = true;
                if (!m.Groups["lands"].Success) return Only(m, rule);
                var lands = Create(new CardFilter("lands with such counters") { Where = (card, _) => HasOne(card) });
                lands.ForLands = true;
                return new[] { Rules(m, rule), Rules(m, lands) };
            }),
            new StaticRule(@"you may cast (?<what>[a-z ]*?spells(?: with [a-z ]+)?) from the top of your library(?:(?<flash>\. If you cast a spell this way, you may cast it as though it had flash)| by (?<cost>removing a counter from an? (?<from>[a-z ]+ you control)) in addition to paying their other costs)?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                if (spells == null) return null;
                var filter = spells.Value.Filter;
                var rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Library, ForSpells = true, Cards = filter };
                if (m.Groups["from"].Success && (rule.Extra = p.ParseCost($"remove a counter from a {m.Groups["from"].Value}")) == null) return null;
                if (!m.Groups["flash"].Success) return Only(m, rule);
                return new[]
                {
                    Rules(m, rule), Rules(m, new RuleChange(RuleType.CastAsThoughFlash) { Player = Side.You, Cards = new CardFilter("spells on top of your library") { Where = (card, c) => card.Zone == ZoneType.Library && filter?.Matches(card, c) != false } })
                };
            }),
            new StaticRule(@"any player may cast (?<what>[a-z ]*?spells(?: with mana value \d+ or less)?) without paying their mana costs and as though they had flash", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : new[] { ZoneType.Hand, ZoneType.Command }.Select(zone => Rules(m, new RuleChange(RuleType.PlayFromZone) { Player = Side.Any, Zone = zone, ForSpells = true, IsFree = true, IsAnyTime = true, Cards = spells.Value.Filter }));
            }),
            new StaticRule(@"each player may play lands and cast spells from among cards they exiled with ~ this turn", (p, m) => Only(m, new RuleChange(RuleType.PlayFromZone)
            {
                Player = Side.Any, Zone = ZoneType.Exile, ForLands = true, ForSpells = true, OnlyExiledWithIt = true,
                Cards = new CardFilter("cards they exiled this turn") { Where = (card, c) => c.State.History.Any(e => e.Type == TriggerType.PutIntoExile && e.Card == card) }, OnlyOwnCards = true
            })),
            new StaticRule(@"your opponents can't cast spells with the same name as a card exiled with ~", (p, m) => Only(m, new RuleChange(RuleType.CannotCast)
            {
                Player = Side.Opponent, Cards = new CardFilter("spells with such a name") { Where = (card, c) => FindExiledWith(c.State, c.Source).Any(o => o.Zone == ZoneType.Exile && !o.IsHidden && o.HasNameOf(card)) }
            })),
            new StaticRule(@"players can't cast spells from graveyards or activate abilities of cards in graveyards", (p, m) => new[]
            {
                Rules(m, new RuleChange(RuleType.CannotCast) { Player = Side.Any, NotFrom = new[] { ZoneType.Graveyard } }),
                Rules(m, new RuleChange(RuleType.CannotActivate) { Player = Side.Any, Cards = new CardFilter("cards in graveyards") { Where = (card, _) => card.Zone == ZoneType.Graveyard } })
            }),
            new StaticRule(@"enchanted player can't activate abilities that aren't mana abilities or loyalty abilities", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotActivate) { Player = Side.Any, IsOnlyForEnchanted = true, AllowsMana = true, AllowsLoyalty = true })),

            // Fighting.
            new StaticRule(@"all creatures can attack your opponents and planeswalkers your opponents control as though those creatures had haste", (p, m) =>
                Only(m, new RuleChange(RuleType.AttacksWithoutHaste) { Cards = new CardFilter("creatures", "Creature"), OnlyAgainstOpponents = true })),
            new StaticRule(@"~ (?<how>saddles Mounts and crews Vehicles|crews Vehicles) using its toughness rather than its power", (p, m) =>
                Only(m, new RuleChange(RuleType.CrewsWithToughness) { Player = Side.You, Cards = p.ParseRuleCards("~"), Keyword = m.Groups["how"].Value.StartsWith("saddles", StringComparison.OrdinalIgnoreCase) ? null : "crew" })),
            new StaticRule(@"lethal damage dealt to (?<what>[a-z ]+) is determined by their power rather than their toughness", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.LethalByPower) { Cards = cards });
            }),
            new StaticRule(@"~ can be attached only to a creature with power (?<n>\d+) or greater", (p, m) =>
            {
                var n = int.Parse(m.Groups["n"].Value);
                return Only(m, new RuleChange(RuleType.AttachesOnlyTo) { Cards = new CardFilter($"creature with power {n} or greater", "Creature") { Where = (card, _) => card.Power >= n } });
            }),

            // What permanents look like.
            new StaticRule(@"enchanted creature gets \+(?<n>\d+)/\+\k<n> for each other creature on the battlefield that shares a creature type with it", (p, m) =>
            {
                var others = new Amount("the other creatures that share a type with it", c => !((c.Affected ?? FindHost(c)) is CardInstance host) ? 0 : c.State.Battlefield.Count(o => o != host && o.IsCreature && Subtypes.ShareCreatureType(o.Effective, host.Effective)));
                var each = others.Times(int.Parse(m.Groups["n"].Value));
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Attached, Change = new Modification { Power = each, Toughness = each } } };
            }),
            new StaticRule(@"each (?<what>[a-z ]+ you control) gets \+1/\+1 for each of its colors", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                var colors = new Amount("its colors", c => c.Affected?.Effective.Colors.Count ?? 0);
                return cards == null ? null : new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = cards, Change = new Modification { Power = colors, Toughness = colors } } };
            }),
            new StaticRule(@"~ isn't legendary if it's a token", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Condition = new Condition("it is a token", c => c.Source.IsToken), Change = new Modification { RemoveTypes = new[] { "Legendary" } } }
            }),
            new StaticRule(@"~ has all activated abilities of all cards in exile with (?<type>[a-z]+) counters on them", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { ActivatedOf = c => c.State.Cards.Where(o => o.Zone == ZoneType.Exile && !o.IsHidden && o.GetCounters(type) > 0) } } };
            }),
            new StaticRule(@"other permanents enter tapped", (p, m) => Replace(m, new ReplacementEffect(ReplacementType.EntersTapped) { Cards = new CardFilter("other permanents") { ExcludesSource = true } })),
            new StaticRule(@"(?<what>[A-Za-z -]+ you control) can't transform", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.CannotTransform) { Cards = cards });
            }),

            // Instead.
            new StaticRule(@"if you would create an? (?<one>[A-Z][a-z]+) token, (?:instead create an? (?<same>[A-Z][a-z]+) token and an? (?<more>[A-Z][a-z]+) token|create an? (?<other>\d+/\d+ [a-z]+ [A-Z][a-z]+ creature token) instead)", (p, m) =>
            {
                var name = m.Groups["one"].Value;
                if (m.Groups["other"].Success)
                {
                    var token = p.ParseTokenDefinition(m.Groups["other"].Value);
                    return token == null ? null : Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, InsteadToken = token(null), OnlyTokenName = name });
                }
                var extra = Tokens.FindArtifact(m.Groups["more"].Value);
                return extra == null || m.Groups["same"].Value != name ? null : Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, ExtraToken = extra, IsExtraForEach = true, OnlyWithTokensOf = name });
            }),
            new StaticRule(@"if you would put one or more counters on (?<what>an? .+? you control), put that many plus one of each of those kinds of counters on that permanent instead", (p, m) =>
            {
                var cards = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                return cards == null ? null : Replace(m, new ReplacementEffect(ReplacementType.PlaceCounters) { Player = Side.You, Cards = cards, Plus = 1, IsAboutWhoPuts = true });
            }),
            new StaticRule(@"if one or more (?<type>[+-]1/[+-]1|[a-z]+) counters would be put on ~, that many plus one \k<type> counters are put on it instead", (p, m) =>
                Replace(m, new ReplacementEffect(ReplacementType.PlaceCounters) { Cards = p.ParseRuleCards("~"), CounterType = m.Groups["type"].Value, Plus = 1 })),
            new StaticRule(@"if you would scry a number of cards, scry that many cards plus one instead", (p, m) => Replace(m, new ReplacementEffect(ReplacementType.Scry) { Player = Side.You, Plus = 1 })),
            new StaticRule(@"if you would draw one or more cards, you draw that many cards plus one instead", (p, m) => Replace(m, new ReplacementEffect(ReplacementType.DrawSeveral) { Player = Side.You, Plus = 1 })),
            new StaticRule(@"if a source would deal damage to enchanted player, it deals double that damage to that player instead", (p, m) =>
                Only(m, new RuleChange(RuleType.Damage) { Times = 2, OnlyToPlayers = true, HarmsEnchantedPlayer = true })),
            new StaticRule(@"if an opponent would face a villainous choice, they face that choice an additional time", (p, m) => Only(m, new RuleChange(RuleType.FacesChoicesAgain) { Player = Side.Opponent })),
            new StaticRule(@"if a land is tapped for mana, it produces \{(?<color>[WUBRGC])\} instead of any other type and amount", (p, m) => Only(m, new RuleChange(RuleType.LandsProduceOnly) { OnlyFor = ParseManaLetter(m.Groups["color"].Value) })),
            new StaticRule(@"the first time you flip one or more coins each turn, those coins come up heads and you win those flips", (p, m) => Only(m, new RuleChange(RuleType.WinsFirstFlips) { Player = Side.You })),
            new StaticRule(@"spells and abilities your opponents control can't cause you to discard cards or sacrifice permanents", (p, m) => new[]
            {
                Rules(m, new RuleChange(RuleType.CannotMakeYou) { Player = Side.You, Keyword = "discard" }), Rules(m, new RuleChange(RuleType.CannotMakeYou) { Player = Side.You, Keyword = "sacrifice" })
            })
        };

        private static CardInstance FindHost(EffectContext c) => c.Source.AttachedToId is int id && c.State.TryGetCard(id, out var host) ? host : null;
        private static ManaType ParseManaLetter(string letter) => (ManaType)Enum.Parse(typeof(ManaType), letter);
    }
}

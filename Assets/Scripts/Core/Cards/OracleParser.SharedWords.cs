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
    // Wordings that several of the less often played cards share: tables of die rolls with an open end, abilities that any player may
    // activate, spells that cannot be cast, taxes on attacks, searches for one card of each kind, and effects that a player can avoid.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] SharedRewords = new[]
        {
            (@"\bunless its controller pays \{1\} for each ([^.]+)\.", "unless its controller pays {X}, where X is the number of $1."),
            (@"^(Noncreature spells|[A-Z][a-z]+ spells) with ([^.]+) can't be cast\.$", "Players can't cast $1 with $2."),
            (@"^Until end of turn, (target player|target opponent) can't cast ([a-z ]*spells), and that player can't activate abilities that aren't mana abilities\.", "$1 can't cast $2 this turn. That player can't activate abilities that aren't mana abilities this turn."),
            (@", then roll a d20\.\n", ". Roll a d20.\n"),
            (@"\bRoll a d20 and add ([^.\n]+)\.\n", "Roll a d20, plus $1.\n"),
            (@"^Creature cards in graveyards can't enter(?: the battlefield)?\.", "Creature cards that are in graveyards can't enter."),
            (@"^You may cast the first creature spell you cast each turn as though it had flash\.$", "You may cast your first creature spell each turn as though it had flash."),
            (@"^(The first creature spell you cast each turn costs \{\d+\} less to cast) and can be cast as though it had flash\.$", "$1. You may cast your first creature spell each turn as though it had flash."),
            (@"\bhalf their life, then discards half the cards in their hand, then sacrifices half the (creatures|permanents) they control of their choice\. Round (up|down) each time\.",
                "half their life, rounded $2. Each player discards half the cards in their hand, rounded $2. Each player sacrifices half the $1 they control, rounded $2."),
            (@"\bput (?:her|him) into (?:her|his|its) owner's\b", "put it into its owner's"),
            (@"^(As long as equipped creature is attacking, it) has ([a-z ]+) and must be blocked if able\.$", "$1 has $2. $1 must be blocked if able."),
            (@"^(~ deals damage) (to each creature[^.]*?) equal to ((?![^.]*\b(?:they|its|their|that)\b)[^.]+)\.$", "$1 equal to $3 $2."),
            (@"\benchanted player mills X cards, where X is the number of cards put into their graveyard\b", "enchanted player mills X cards, where X is the number of cards put into enchanted player's graveyard"),
            (@"\bput that number of (\+1/\+1 counters)", "put that many $1"),
            (@"\bcreate a token that's a copy of ([^.]+)\. The token enters tapped and attacking\.", "create a tapped and attacking token that's a copy of $1."),
            (@"^Madness—Pay six \{C\}\.$", "Madness {C}{C}{C}{C}{C}{C}"),
            (@"\bcan't be countered by (blue|black) or (blue|black) spells this turn, and (creatures you control) can't be the targets of", "can't be countered by $1 or $2 spells this turn. $3 can't be the targets of"),
            (@"\band put one onto the battlefield tapped and the rest into your hand\. Then shuffle\.", "put one onto the battlefield tapped and the other into your hand, then shuffle."),
            (@"^Until end of turn, (target creature [^,.]*?)(?: gets \+0/\+0 and)? assigns combat damage equal to its toughness rather than its power\.", "$1 assigns combat damage equal to its toughness rather than its power this turn."),
            (@"\bYou may play up to two additional lands this turn\.", "You may play two additional lands this turn."),
            (@"\bUntil end of turn, (lands you control become \d+/\d+ creatures) that are still lands\.", "All $1 until end of turn. They're still lands."),
            (@"\bChoose (target creature you don't control)\. (Each creature you control[^,.]*?) deals damage equal to its power to that creature\.", "$2 deals damage equal to its power to $1."),
            (@"^(Whenever one or more [^,.]+? deal combat damage to an opponent, .*?\btarget [a-z ]+?) that opponent controls\b", "$1 that player controls"),
            (@"\bdeals combat damage to a player, you mill\b", "deals combat damage to a player, mill"),
            (@"\bSearch your library for (an? [^.,]+? card), (an? [^.,]+? card), and (an? [^.,]+? card)\. (Reveal|Put) those cards", "Search your library for $1, $2, $3. $4 those cards"),
            (@"\bSearch your library for (an? [^.,]+? card), (an? [^.,]+? card), (an? [^.,]+? card), (an? [^.,]+? card), and (an? [^.,]+? card)\. (Reveal|Put) those cards", "Search your library for $1, $2, $3, $4, $5. $6 those cards")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Who may activate it, and how often

        private static readonly Regex AnyoneActivates = new Regex(@" (?:Any player|(?<only>Only your opponents)) may activate this ability(?: and (?<when>only as a sorcery))?\.", Options);
        private static readonly Regex OnlyOnceEver = new Regex(@" Activate only once\.", Options);

        private static readonly Regex PaysToIgnore = new Regex(@"^(?<rule>Players can't .+)\. Any player may pay (?<cost>(?:\{[^}]+\})+) for that player to ignore this effect until end of turn\.$", Options);

        private static readonly Regex Reinforces = new Regex(@"^Reinforce (?<n>X|\d+)—(?<cost>[^.]+)\.?$", Options);
        private static readonly Regex Arrests = new Regex("^(?<what>Enchanted [a-z]+) can't attack or block, and its activated abilities can't be activated\\.$", Options);
        private static readonly Regex KeepsAttached = new Regex("^(?<rule>Enchanted creature [^.]*?has protection from [^.]+)\\. This effect doesn't remove (?:this Aura|~|(?<all>Auras)|(?<yours>Auras and Equipment you control that are already attached to it))\\.$", Options);
        private static readonly Regex Unattaches = new Regex("^Whenever ~ becomes unattached from a permanent, sacrifice that permanent\\.$", Options);
        private static readonly Regex CannotCopy = new Regex("^~ can't be copied\\.$", Options);
        private static readonly Regex ManaForCounters = new Regex(@"^(?<cost>[^:""]*\b(?:Remove X [a-z]+ counters from ~|Tap X untapped [a-z ]+ you control)): (?<add>Add X mana in any combination of (?:colors|(?:\{[WUBRG]\})(?: and/or \{[WUBRG]\}))\.(?: Spend this mana only [^.""]+\.)?)$", Options);

        private bool TrySharedLine(string line)
        {
            var match = Reinforces.Match(line);
            if (match.Success)
            {
                var n = match.Groups["n"].Value;
                return TryLine($"{match.Groups["cost"].Value}, Discard ~: Put {(n == "1" ? "a" : n)} +1/+1 counter{(n == "1" ? "" : "s")} on target creature.");
            }
            match = KeepsAttached.Match(line);
            if (match.Success)
            {
                if (!TryLine(match.Groups["rule"].Value + ".")) return false;
                var (isAll, isYours) = (match.Groups["all"].Success, match.Groups["yours"].Success);
                _behavior.KeepsAttached = (kept, aura) => isAll ? kept.IsAura : isYours ? kept.ControllerId == aura.ControllerId : kept == aura;
                return true;
            }
            if (Unattaches.IsMatch(line))
            {
                CardInstance FindHost(EffectContext c) => c.Trigger?.Type == TriggerType.BecomesUnattached ? c.State.GetCard(c.Trigger.Amount)
                    : c.Trigger?.Snapshot?.Host is (CardInstance card, int zoneChanges) && card.ZoneChangeCount == zoneChanges ? card : null;
                var sacrifice = new Mode(line, new Act(c =>
                {
                    if (FindHost(c) is CardInstance host && host.Zone == ZoneType.Battlefield && host.ControllerId == c.ControllerId) c.Game.Sacrifice(new[] { host.InstanceId });
                }));
                _behavior.Triggers.Add(new TriggeredAbility(line, new TriggerCondition(TriggerType.BecomesUnattached, TriggerSubject.Source), sacrifice));
                _behavior.Triggers.Add(new TriggeredAbility(line, new TriggerCondition(TriggerType.LeavesBattlefield, TriggerSubject.Source) { Fits = (e, _) => e.Snapshot?.Host != null }, sacrifice));
                return true;
            }
            match = Arrests.Match(line);
            if (match.Success)
            {
                if (!TryLine(match.Groups["what"].Value + " can't attack or block.")) return false;
                _behavior.Statics.Add(new StaticAbility(line) { Rule = new RuleChange(RuleType.CannotActivate) { Player = Side.Any, Cards = new CardFilter("the enchanted permanent") { Where = (card, c) => c.Source.AttachedToId == card.InstanceId } } });
                return true;
            }
            if (CannotCopy.IsMatch(line)) return _isSpell && (_behavior.CannotBeCopied = true);
            match = ManaForCounters.Match(line);
            if (match.Success)
            {
                // The amount is only known once X is chosen, so it is no option of the automatic payment. It still does not use the stack. (605.3b)
                var cost = ParseCost(match.Groups["cost"].Value);
                _scope = new Scope();
                var add = cost == null || !cost.HasX ? null : ParseEffect(match.Groups["add"].Value);
                if (add == null) return false;
                _behavior.Activated.Add(new ActivatedAbility(line, cost, new Mode(line, add)) { IsSpecialAction = true });
                return true;
            }
            match = PaysToIgnore.Match(line);
            if (!match.Success) return false;
            var start = _behavior.Statics.Count;
            if (!TryStatic(match.Groups["rule"].Value + ".")) return false;
            foreach (var rule in _behavior.Statics.Skip(start)) rule.Rule.CanBeIgnored = true;
            _behavior.Activated.Add(new ActivatedAbility(line, Cost.OfMana(match.Groups["cost"].Value), new Mode("Ignore this effect until end of turn", new Act(c => c.Source.UseOncePerTurn(RuleChange.IgnoreKey(c.ControllerId)))))
            {
                IsSpecialAction = true, IsForOthers = true, Condition = new Condition("you don't ignore it already", c => !c.Source.WasUsedThisTurn(RuleChange.IgnoreKey(c.ControllerId)))
            });
            return true;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] SharedStaticRules =
        {
            new StaticRule(@"creature cards that are in graveyards can't enter", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotEnterFromGraveyardOrLibrary) { Cards = new CardFilter("creature cards in graveyards") { Where = (card, _) => card.Zone == ZoneType.Graveyard && card.Face.IsCreature } })),
            new StaticRule(@"you may cast your first creature spell each turn as though it had flash", (p, m) => Only(m, new RuleChange(RuleType.CastAsThoughFlash)
            {
                Player = Side.You, Cards = new CardFilter("your first creature spell each turn", "Creature") { Where = (card, c) => !c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && (e.Snapshot?.Looks.HasType("Creature") ?? e.Card.IsCreature)) }
            })),
            new StaticRule(@"players can't cast (?<what>noncreature spells) with \{X\} in their mana costs", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotCast) { Player = Side.Any, Cards = new CardFilter("noncreature spells with {X}") { NoneOf = new[] { "Creature" }, Where = (card, _) => card.Face.ManaCost.XCount > 0 } })),
            new StaticRule(@"players can't cast noncreature spells with mana value equal to the chosen number", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotCast) { Player = Side.Any, Cards = new CardFilter("noncreature spells of the chosen number") { NoneOf = new[] { "Creature" }, Where = (card, c) => c.ChosenType == card.ManaValue.ToString() } })),
            new StaticRule(@"(?<cards>~|enchanted creature) can't be the targets? of (?:non(?<not>[a-z]+) )?spells(?: your opponents control)? or abilities(?: from non(?<same>[a-z]+) sources)? your opponents control", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["cards"].Value);
                var color = m.Groups["not"].Success ? ParseColor(m.Groups["not"].Value) : null;
                if (cards == null || m.Groups["not"].Value != m.Groups["same"].Value || (m.Groups["not"].Success && color == null)) return null;
                return Only(m, new RuleChange(RuleType.CannotBeTargeted)
                {
                    Player = Side.Opponent, Cards = cards, OtherCards = color == null ? null : new CardFilter("other sources") { Where = (card, _) => !card.Effective.Colors.Contains(color.Value) }
                });
            }),
            new StaticRule(@"(?:enchanted creature's controller may have it|for each (?<each>[^,]+?), you may have that creature|(?<one>~'s controller|you) may have ~) assign its combat damage as though it weren't blocked", (p, m) =>
            {
                var cards = m.Groups["each"].Success ? p.ParsePermanents(m.Groups["each"].Value) : p.ParseRuleCards(m.Groups["one"].Success ? "~" : "enchanted creature");
                return cards == null ? null : Only(m, new RuleChange(RuleType.DamageAsUnblocked) { Cards = cards });
            }),
            new StaticRule(@"spells and abilities your opponents control can't cause their controller to search their library", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotSearchLibraries) { Player = Side.Opponent, OnlyByOwnEffects = true })),
            new StaticRule(@"enchanted creature has protection from the chosen color", (p, m) => !p._choosesColor ? null : new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Attached, Change = new Modification { KeywordsOf = c => c.Source.ChosenType == null ? Enumerable.Empty<string>() : new[] { Keyword.ProtectionFrom + c.Source.ChosenType.ToLowerInvariant() } } }
            }),
            new StaticRule(@"unlock costs you pay cost \{(?<n>\d+)\} less", (p, m) => Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.You, Amount = int.Parse(m.Groups["n"].Value), OnlyAbilities = a => a.IsUnlock })),
            new StaticRule(@"plotting cards from your hand costs \{(?<n>\d+)\} less", (p, m) => Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.You, Amount = int.Parse(m.Groups["n"].Value), OnlyAbilities = a => a.IsPlot, Cards = new CardFilter("cards from your hand") { Where = (card, _) => card.Zone == ZoneType.Hand } })),
            new StaticRule(@"if you would roll one or more dice, instead roll that many dice plus one and ignore the lowest roll", (p, m) => Only(m, new RuleChange(RuleType.RollsOneMore) { Player = Side.You })),
            new StaticRule(@"spells you cast but don't own cost \{(?<n>\d+)\} less to cast", (p, m) => new[]
            {
                new StaticAbility(m.Value) { CostChange = new CostChange(new CardFilter("spells you don't own") { Where = (card, c) => card.OwnerId != c.ControllerId }, Side.You, ManaCost.Parse($"{{{m.Groups["n"].Value}}}")) }
            })
        };

        // ---------------------------------------------------------------- Conditions and kinds of cards

        private static readonly Regex WasBuried = new Regex("^(?<what>an? [^,]+?) was put into your graveyard from the battlefield this turn$", Options);

        private static readonly Regex CastFromElsewhere = new Regex("^spells? you've cast (?:this turn from anywhere other than your hand|from anywhere other than your hand this turn)$", Options);
        private static readonly Regex PlayedFromElsewhere = new Regex("^you've played a land or cast a spell this turn from anywhere other than your hand$", Options);

        private static int CountCastFromElsewhere(EffectContext c) => c.State.History.Count(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Item != null && e.Item.CastFrom != ZoneType.Hand);

        private Condition ParseSharedCondition(string text)
        {
            if (PlayedFromElsewhere.IsMatch(text))
            {
                return new Condition(text, c => CountCastFromElsewhere(c) > 0 || c.State.History.Any(e => e.Type == TriggerType.PlaysLand && e.PlayerId == c.ControllerId && e.CameFrom != ZoneType.Hand));
            }
            var match = WasBuried.Match(text);
            var filter = match.Success ? ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options)) : null;
            return filter == null || filter.Side != Side.Any ? null : new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.LeavesBattlefield && e.MovesTo == ZoneType.Graveyard && e.Card.OwnerId == c.ControllerId && filter.MatchesSnapshot(e.Snapshot, c)));
        }

        private static readonly Regex SharedQualifier = new Regex("^(?<noun>.+?) (?:with the same name as the (?<exiled>exiled card))$", Options);

        private static bool AddSharedQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = SharedQualifier.Match(text);
            if (!match.Success) return false;
            conditions.Add((card, c) => FindExiledWith(c.State, c.Source).Any(o => o.Zone == ZoneType.Exile && !o.IsFaceDown && o.Name == card.Name));
            text = match.Groups["noun"].Value;
            return true;
        }

        private static readonly Regex TotalOfSpells = new Regex("^the total mana value of (?<other>other )?spells you've cast this turn$", Options);

        /// <summary>For "if the mana spent was less than its mana value, ... equal to the difference". Null when no difference was mentioned.</summary>
        private Amount _manaSaved;

        /// <summary>What the condition of a trigger says can be meant again by "that many" or "the difference".</summary>
        private void RememberFromCondition(string condition)
        {
            if (SpentLess.IsMatch(condition)) _manaSaved = new Amount("the difference", c => c.Trigger?.Card is CardInstance card ? Math.Max(0, card.ManaValue - card.ManaSpent.Count) : 0);
            if (HadSome.IsMatch(condition) && _scope.ThatMuch == null) _scope.ThatMuch = new Amount("that many", c => c.Trigger?.Snapshot?.Counters.Values.Sum() ?? 0);
            if (HasExiledSome.IsMatch(condition) && _scope.Those == null)
            {
                _scope.Those = new CardSet("the cards exiled with it", c => FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile).ToList());
                if (_scope.It == null) _scope.It = _scope.This;
            }
            var had = HadSomeOf.Match(condition);
            if (!had.Success || _scope.ThatMuch != null) return;
            var type = had.Groups["type"].Value.ToLowerInvariant();
            _scope.ThatMuch = new Amount("that many", c => c.Trigger?.Snapshot != null && c.Trigger.Snapshot.Counters.TryGetValue(type, out var n) ? n : 0);
        }

        private static readonly Regex HadSomeOf = new Regex("^it had (?:one or more|an?|two or more|three or more) (?<type>[+-]1/[+-]1|[a-z]+) counters? on it$", Options);
        private static readonly Regex HasExiledSome = new Regex("^(?:there are )?[a-z]+ or more cards (?:have been )?exiled with ~$", Options);
        private static readonly Regex HadSome = new Regex("^it had (?:one or more )?counters on it$", Options);
        private static readonly Regex PutThereThisTurn = new Regex("^the number of cards put into (?:their|enchanted player's) graveyard from anywhere this turn$", Options);

        private Amount ParseSharedAmount(string text)
        {
            if (text.Equals("the difference", StringComparison.OrdinalIgnoreCase)) return _manaSaved;
            if (PutThereThisTurn.IsMatch(text))
            {
                var whose = text.Contains("enchanted player's") ? ParsePlayers("enchanted player") : _who;
                if (whose == null) return null;
                return new Amount(text, c => whose.Find(c).Sum(p => c.State.History.Count(e => e.Type == TriggerType.PutIntoGraveyard && e.PlayerId == p.PlayerId)));
            }
            var match = TotalOfSpells.Match(text);
            if (!match.Success) return null;
            var isOther = match.Groups["other"].Success;
            return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && !(isOther && e.Item?.Id == c.Item?.Id)).Sum(e => e.Snapshot?.ManaValue ?? 0));
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex LosesThird = new Regex("^(?<who>each player|each opponent|target player|target opponent) loses a third of their life, rounded up$", Options);
        private static readonly Regex HitsWithToughness = new Regex("^(?<cards>.+?) assigns? combat damage equal to (?:its|their) toughness rather than (?:its|their) power this turn$", Options);
        private static readonly Regex CannotBeStopped = new Regex("^(?<what>target [a-z ]*?spell) can't be countered$", Options);
        private static readonly Regex DamageForThisTurn = new Regex(@"^if (?<source>.+?) would deal (?<kind>.*?)damage(?<to> to .+?)? this turn, (?<then>it deals .+? instead)$", Options);
        private static readonly Regex MayHaveFight = new Regex("^you may have (?<who>enchanted creature|equipped creature|~) fight (?<whom>.+)$", Options);
        private static readonly Regex OnlyManaAbilities = new Regex("^(?<who>target player|target opponent|that player) can't activate abilities that aren't mana abilities this turn$", Options);
        private static readonly Regex CannotCastLonger = new Regex("^(?<who>target player|target opponent|that player)(?<hurt> who was dealt combat damage by ~ this turn)? can't cast (?<what>(?:[a-z]+ )*spells) until your next turn$", Options);
        private static readonly Regex OneBlocker = new Regex("^each opponent can't block with more than one creature this combat$", Options);
        private static readonly Regex NoTargetsOfColors = new Regex("^(?<cards>[a-z ]+ you control) can't be the targets of (?<one>[a-z]+) or (?<two>[a-z]+) spells this turn$", Options);
        private static readonly Regex NoCounterOfColors = new Regex("^spells you control can't be countered by (?<one>[a-z]+) or (?<two>[a-z]+) spells this turn$", Options);
        private static readonly Regex ReturnsTwoOfType = new Regex("^return two target creature cards that share a creature type from your graveyard to your hand$", Options);
        private static readonly Regex EachDealsItsPower = new Regex("^(?<who>each [^,.]+?) deals damage equal to its power to (?<to>target [^,.]+)$", Options);
        private static readonly Regex Detains = new Regex("^detain (?<cards>target .+|each .+)$", Options);
        private static readonly Regex HeldUntilYourTurn = new Regex("^(?<cards>it|that permanent|that creature|target .+?) can't attack or block, and its activated abilities can't be activated until your next turn$", Options);
        private static readonly Regex OwnersCalls = new Regex("^~'s controller (?<does>.+)$", Options);

        private Effect ParseSharedSentence(string text)
        {
            var match = LosesThird.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new ForEachOwnAmount(who, (o, _) => (Math.Max(0, o.Life) + 2) / 3, (o, n) => new LoseLife(o, n));
            }
            match = HitsWithToughness.Match(text);
            if (match.Success)
            {
                return On(match, cards => new Act(c =>
                {
                    var those = Fixed(cards.Find(c), cards.Text);
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.DamageByToughness) { Cards = those } }, Duration.EndOfTurn);
                }), allowGroups: true);
            }
            match = CannotBeStopped.Match(text);
            if (match.Success)
            {
                var index = AddStackTarget(match.Groups["what"].Value);
                return index < 0 ? null : new Act(c =>
                {
                    if (!(StackTargets.Find(c, index) is StackItem item)) return;
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.SpellsCannotBeCountered) { Player = Side.Any, Cards = Fixed(new[] { c.State.GetCard(item.SourceCardId) }, "that spell") } }, Duration.EndOfTurn);
                });
            }
            match = DamageForThisTurn.Match(text);
            if (match.Success) return ForThisTurn($"If {match.Groups["source"].Value} would deal {match.Groups["kind"].Value}damage{match.Groups["to"].Value}, {match.Groups["then"].Value}.");
            match = MayHaveFight.Match(text);
            if (match.Success)
            {
                var fight = ParseSentence($"{match.Groups["who"].Value} fights {match.Groups["whom"].Value}");
                return fight == null ? null : new OptionalMay($"Have {(match.Groups["who"].Value == "~" ? "~" : "the " + match.Groups["who"].Value)} fight?", fight);
            }
            match = OnlyManaAbilities.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new Act(c =>
                {
                    var ids = who.Find(c).Select(o => o.PlayerId).ToList();
                    if (ids.Count > 0) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("A player can only activate mana abilities this turn.") { Rule = new RuleChange(RuleType.CannotActivate) { Player = Side.Any, OnlyPlayerIds = ids, AllowsMana = true } }, Duration.EndOfTurn);
                });
            }
            if (ReturnsTwoOfType.IsMatch(text))
            {
                var first = _scope.Targets.Count;
                var back = ParseSentence("return two target creature cards from your graveyard to your hand");
                if (back == null) return null;
                foreach (var target in _scope.Targets.Skip(first)) target.SharesCreatureType = true;
                return back;
            }
            match = EachDealsItsPower.Match(text);
            if (match.Success)
            {
                var from = ParsePermanents(Regex.Replace(match.Groups["who"].Value, "^each ", "", Options));
                var index = _scope.Targets.Count;
                var to = from == null ? null : ParseCards(match.Groups["to"].Value);
                return to == null || _scope.Targets.Count != index + 1 ? null : new Act(c =>
                {
                    foreach (var card in from.FindIn(ZoneType.Battlefield, c).ToList())
                    {
                        foreach (var hurt in to.Find(c).ToList()) c.Game.DealDamage(card.InstanceId, GameTarget.Card(hurt.InstanceId), card.Power);
                    }
                });
            }
            match = Detains.Match(text);
            if (!match.Success) match = HeldUntilYourTurn.Match(text);
            if (match.Success)
            {
                return On(match, cards => new Act(c =>
                {
                    var held = cards.Find(c).ToList();
                    c.Game.AddContinuousEffect(new ContinuousEffect(held, new Modification { Keywords = new[] { Keyword.CannotAttack, Keyword.CannotBlock } }, Duration.UntilYourNextTurn, c.ControllerId));
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("Its activated abilities can't be activated.") { Rule = new RuleChange(RuleType.CannotActivate) { Player = Side.Any, Cards = Fixed(held, cards.Text) } }, Duration.UntilYourNextTurn);
                }), allowGroups: true);
            }
            match = CannotCastLonger.Match(text);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                PlayerSet who;
                if (match.Groups["hurt"].Success)
                {
                    if (match.Groups["who"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase) || spells == null) return null;
                    var isOpponent = match.Groups["who"].Value.EndsWith("opponent", StringComparison.OrdinalIgnoreCase);
                    _scope.Targets.Add(new TargetSpec("target player who was dealt combat damage by it this turn", null)
                    {
                        Players = isOpponent ? Side.Opponent : Side.Any,
                        PlayersWho = (o, c) => c.State.History.Any(e => e.Type == TriggerType.DealsCombatDamage && e.Card == c.Source && e.PlayerId == o.PlayerId)
                    });
                    who = PlayerSet.Target(_scope.Targets.Count - 1);
                }
                else who = ParsePlayers(match.Groups["who"].Value);
                return who == null || spells == null ? null : new ForbidSpells(who, spells.Value.Filter) { Duration = Duration.UntilYourNextTurn };
            }
            if (OneBlocker.IsMatch(text))
            {
                return new Act(c =>
                {
                    var combat = c.State.Combat;
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text)
                    {
                        Rule = new RuleChange(RuleType.CombatLimit) { Player = Side.Opponent, Keyword = "block each", Number = 1, OnlyPlayersWho = (_, __) => c.State.Combat == combat }
                    }, Duration.EndOfTurn);
                });
            }
            match = NoTargetsOfColors.Match(text);
            if (match.Success)
            {
                var cards = ParsePermanents(match.Groups["cards"].Value);
                var isOfColor = OfColors(match);
                return cards == null || isOfColor == null ? null : new Act(c =>
                {
                    var those = Fixed(c.State.Battlefield.Where(o => cards.Matches(o, c)).ToList(), cards.Text);
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.CannotBeTargeted) { Player = Side.Any, Cards = those, OtherCards = isOfColor, OnlyBySpells = true } }, Duration.EndOfTurn);
                });
            }
            match = NoCounterOfColors.Match(text);
            if (match.Success)
            {
                var isOfColor = OfColors(match);
                return isOfColor == null ? null : new Act(c => c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.SpellsCannotBeCountered) { Player = Side.You, OtherCards = isOfColor, OnlyBySpells = true } }, Duration.EndOfTurn));
            }
            match = OwnersCalls.Match(text);
            if (match.Success)
            {
                var before = _scope.ThatPlayer;
                _scope.ThatPlayer = new PlayerSet("its controller", c => new[] { c.State.GetPlayer(c.IsSourceStillThere ? c.Source.ControllerId : c.Item.SourceSnapshot.ControllerId) });
                var does = ParseSentence("that player " + match.Groups["does"].Value);
                _scope.ThatPlayer = before;
                return does;
            }
            return null;
        }

        /// <summary>Cards of one of two colors. Null if a color is unknown.</summary>
        private static CardFilter OfColors(Match match)
        {
            var colors = new[] { ParseColor(match.Groups["one"].Value), ParseColor(match.Groups["two"].Value) };
            return colors.Any(o => o == null) ? null : new CardFilter("spells of these colors") { Where = (card, _) => colors.Any(o => card.Effective.Colors.Contains(o.Value)) };
        }

        /// <summary>These cards, as long as they do not move.</summary>
        private static CardFilter Fixed(IEnumerable<CardInstance> cards, string text)
        {
            var those = cards.ToDictionary(o => o.InstanceId, o => o.ZoneChangeCount);
            return new CardFilter(text) { Where = (card, _) => those.TryGetValue(card.InstanceId, out var count) && count == card.ZoneChangeCount };
        }

        /// <summary>The permanent that a spell becomes. It is another object than the spell (400.7).</summary>
        private static CardFilter Arriving(CardInstance spell)
        {
            var (id, count) = (spell.InstanceId, spell.ZoneChangeCount + 1);
            return new CardFilter(spell.Name) { Where = (card, _) => card.InstanceId == id && card.ZoneChangeCount == count };
        }

        /// <summary>A sentence that a permanent could have too, as an effect until the end of the turn. Null if it is unknown.</summary>
        private Effect ForThisTurn(string line)
        {
            var start = _behavior.Statics.Count;
            var isKnown = TryStatic(line);
            var added = _behavior.Statics.Skip(start).ToList();
            _behavior.Statics.RemoveRange(start, added.Count);
            return isKnown && added.Count > 0 && added.All(s => s.Rule != null) ? new ChangeRules(added, Duration.EndOfTurn) : null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Regex OpenDieRow = new Regex(@"^(?<from>\d+)(?:(?<open>\+)|[—–-](?<to>\d+))? (?:\||—) (?<text>.+?)(?<again> You may roll again\.)?$", Options);

        private static readonly Rule[] SharedPassages =
        {
            new Rule(@"(?<before>[\s\S]+? )?Roll a (?:d(?<sides>\d+)|(?<six>six-sided die))(?:, plus (?<plus>[^.\n]+))?\.(?<table>\n[\s\S]+)", (p, m) =>
            {
                var before = m.Groups["before"].Success ? p.ParseEffect(m.Groups["before"].Value.Trim()) : null;
                var plus = m.Groups["plus"].Success ? p.ParseExpression(m.Groups["plus"].Value) : null;
                if ((before == null && m.Groups["before"].Success) || (plus == null && m.Groups["plus"].Success)) return null;
                var rows = new List<(int, int, Effect)>();
                var again = new HashSet<int>();
                foreach (var line in m.Groups["table"].Value.Trim().Split('\n'))
                {
                    var row = OpenDieRow.Match(line);
                    if (!row.Success) return null;
                    var (it, that, player) = (p._scope.It, p._scope.That, p._scope.ThatPlayer);
                    var effect = p.ParseEffect(row.Groups["text"].Value);
                    if (effect == null) return null;
                    (p._scope.It, p._scope.That, p._scope.ThatPlayer) = (it, that, player);
                    var from = int.Parse(row.Groups["from"].Value);
                    if (row.Groups["again"].Success) again.Add(from);
                    rows.Add((from, row.Groups["open"].Success ? int.MaxValue : row.Groups["to"].Success ? int.Parse(row.Groups["to"].Value) : from, effect));
                }
                var roll = new Script(c => SharedScripts.RollOnTable(c, m.Groups["six"].Success ? 6 : int.Parse(m.Groups["sides"].Value), plus, rows, again));
                return before == null ? (Effect)roll : new Sequence(before, roll);
            }),
            new Rule(@"Choose target creature you control and target creature (?:you don't control|an opponent controls)\. (?<more>.+?\. )?Then those creatures fight each other\.", (p, m) =>
            {
                var index = p._scope.Targets.Count;
                p._scope.Targets.Add(new TargetSpec("target creature you control", new CardFilter("creature you control", "Creature") { Side = Side.You }));
                p._scope.Targets.Add(new TargetSpec("target creature you don't control", new CardFilter("creature you don't control", "Creature") { Side = Side.Opponent }));
                var (yours, other) = (CardSet.Target(index), CardSet.Target(index + 1));
                var fight = new Fight(yours, other);
                if (!m.Groups["more"].Success) return fight;
                p._scope.Mention(yours);
                var more = p.ParseEffect(Regex.Replace(m.Groups["more"].Value.Trim(), "\\bthe creature you control\\b", "that creature", Options));
                return more == null || p._scope.Targets.Count != index + 2 ? null : new Sequence(more, fight);
            }),
            new Rule(@"(?<first>Look at the top (?<n>[a-z]+) cards of your library\. [^.]+\.) If (?<if>[^.,]+), put each of those cards into your hand instead\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var first = condition == null ? null : p.ParseEffect(m.Groups["first"].Value);
                var count = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return first == null ? null : new Conditional(condition, new Act(c =>
                {
                    // They are put there and not drawn.
                    foreach (var card in c.Controller.Library.Take(count).ToList()) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                }), first);
            }),
            new Rule(@"You may mill that many cards\. (?:If you do, )?(?<then>(?:you may )?put .+)", (p, m) =>
            {
                var all = p.ParseEffect("Mill that many cards. " + UpperFirst(m.Groups["then"].Value));
                return all == null ? null : new OptionalMay("Mill that many cards?", all);
            }),
            new Rule(@"After the second main phase this turn, there's (?<what>an additional combat phase followed by an additional main phase\..*)", (p, m) =>
            {
                var then = p.ParseEffect("After this main phase, there's " + m.Groups["what"].Value);
                return then == null || p._scope.Targets.Count > 0 ? null : new Script(c => SharedScripts.AfterSecondMain(c, m.Value, then));
            }),
            new Rule(@"After this main phase, there(?:'s| is) an additional combat phase followed by an additional main phase\. At the beginning of that combat, (?<then>.+)", (p, m) =>
            {
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null || p._scope.Targets.Count > 0 ? null : new AddCombatWith(m.Groups["then"].Value, then, TurnStep.PostcombatMain);
            }),
            new Rule(@"(?:You may )?cast (?<what>an? [a-z ]*?spell) from your hand with mana value (?:equal to (?<exact>[^.]+?)|less than or equal to (?<most>[^.]+?)) without paying its mana cost\.(?: If you don't, (?<else>[^.]+)\.)?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                var isExact = m.Groups["exact"].Success;
                var value = p.ParseExpression(m.Groups[isExact ? "exact" : "most"].Value);
                var otherwise = m.Groups["else"].Success ? p.ParseSentence(m.Groups["else"].Value) : null;
                if (spells == null || value == null || (m.Groups["else"].Success && otherwise == null)) return null;
                var cards = new CardSet("cards in your hand", c =>
                {
                    var n = value.Evaluate(c);
                    return c.Controller.Hand.Where(o => isExact ? o.ManaValue == n : o.ManaValue <= n).ToList();
                });
                var cast = new Sequence(new Act(c => c.LastAmount = 0), new CastNow(cards, spells.Value.Filter));
                return otherwise == null ? cast : new Sequence(cast, new Conditional(new Condition("you didn't", c => c.LastAmount == 0), otherwise));
            }),
            new Rule(@"(?<first>Exile target [^.]+)\. For as long as that card remains exiled, its owner may (?<verb>play|cast) it(?<free> without paying its mana cost)?\.(?: A spell cast by an opponent this way costs (?<more>\{\d+\}) more to cast\.)?", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                if (!(first is ExilePermanent exile)) return null;
                exile.SelectsCards = true;
                return new Sequence(first, new AllowPlaying(CardSet.Selected, Duration.Permanent)
                {
                    Who = PlayerSet.OwnerOf(CardSet.Selected), OnlySpells = m.Groups["verb"].Value == "cast", IsFree = m.Groups["free"].Success, MoreForOpponents = m.Groups["more"].Success ? ManaCost.Parse(m.Groups["more"].Value) : null
                });
            }),
            new Rule(@"Reveal any number of (?<what>[a-z ]*?cards) in your hand\. Return an? (?<back>[a-z ]*?card) from your graveyard to your hand for each card revealed this way\.", (p, m) =>
            {
                var (what, back) = (p.ParsePileCards(m.Groups["what"].Value), p.ParsePileCards(m.Groups["back"].Value));
                return what == null || back == null ? null : new Script(c => SharedScripts.RevealToReturn(c, what, back));
            }),
            new Rule(@"Search your library for (?<list>an? [^.,]+? card(?:, an? [^.,]+? card){2,4})\. (?<reveal>Reveal those cards, put them into your hand|Put those cards into your graveyard), then shuffle\.(?<rest>.*)", (p, m) =>
            {
                var nouns = m.Groups["list"].Value.Split(new[] { ", " }, StringSplitOptions.None).Select(n => p.ParseNoun(Regex.Replace(n, "^an? ", "", Options))).ToList();
                if (nouns.Any(n => n == null || !n.IsCard || n.HasZone || n.HasOpenLimit)) return null;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new SearchForEach(nouns.Select(n => n.Filter).ToArray(), m.Groups["reveal"].Value.StartsWith("R", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard, false));
            })
        };
    }
}

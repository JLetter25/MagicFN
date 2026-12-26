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
    /// <summary>
    /// The last wordings that one or two seldom played cards share. Only used for lines that nothing else explains. The longer
    /// effects are in <see cref="SeldomEnds"/>.
    /// </summary>
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] EndRewords = new[]
        {
            (@"(?<=^(equipped|enchanted) creature (?:gets|has) [^""]+)\. As long as it's ([a-z]+), it (gets|has) ", ". As long as $1 creature is $2, $1 creature $3 "),
            (@"\bcreate ((?:[A-Z][a-z]+, )?an? (?:legendary )?\d+/\d+) ([A-Z][a-z]+ (?:artifact )?creature token(?: with [a-z, ]+?)?) (?:that's all colors|that's white, blue, black, red, and green|and it's all colors)", "create $1 white, blue, black, red, and green $2"),
            (@"\ban? ([a-z]+), ([a-z]+), ([a-z]+), or ([a-z]+) you control(?=:)", "a permanent that's one of $1/$2/$3/$4 you control"),
            (@"\breturn them to the battlefield\. They're an artifact\.", "return ~ to the battlefield under its owner's control. It's an artifact."),
            (@"\bat the beginning of the next end step, target land deals (\d+) damage to that creature\.", "it is dealt $1 damage by target land at the beginning of the next end step."),
            (@"\bcreate ([A-Z~][^,.""]+), a ((?:legendary )?colorless (?:[A-Z][a-z]+ )?artifact token) with ", "create a $2 named $1 with "),
            (@"\bThat player or that planeswalker's controller discards\b", "The player who was dealt damage discards"),
            (@"^(Whenever another )([A-Z][a-z]+)( you control enters, it gains [a-z ]+ until end of turn\.) Put a \+1/\+1 counter on that \2 and a \+1/\+1 counter on ~\.$", "$1$2$3 Put a +1/+1 counter on it and a +1/+1 counter on ~."),
            (@"^(Whenever an? )([A-Z][a-z]+)( you control becomes blocked, put a \+1/\+1 counter on) that \2 for each creature blocking it\.$", "$1$2$3 it for each creature blocking it."),
            (@"~'s owner shuffles (?:him|her|it|~) into their library\b", "shuffle ~ into its owner's library"),
            (@"(?<=\bthe number of quest counters on ~, put a quest counter on )it\b", "~")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex ChoosesLandName = new Regex("^When ~ enters, choose an? (?<kind>land |nonland |creature )?card name\\.$", Options);
        private static readonly Regex ChoosesOtherKind = new Regex("^As ~ enters, choose a card type other than (?<one>[a-z]+)(?: or (?<two>[a-z]+))?\\.$", Options);
        private static readonly Regex PlaysSpecially = new Regex(@"^(?<rule>(?:Once during each of your turns, you|You) may cast [^.""]+)\. If you cast a spell this way, that (?:artifact|creature|permanent) enters (?:(?<tapped>tapped)|with an? (?<type>[a-z]+|\+1/\+1) counter on it)\.$", Options);
        private static readonly Regex PaysReconfigure = new Regex(@"^Reconfigure—Pay (?<one>\{\d+\}) or (?<two>(?:\{E\})+)\.$", Options);
        private static readonly Regex DiesAndThen = new Regex(@"^If (?<what>an? [^,]*?creature[^,]*?) would die, exile it instead\. When you do, (?<then>.+)$", Options);
        private static readonly Regex TypedSpellsCostLess = new Regex(@"^Spells you cast of the chosen type cost (?<less>(?:\{\d+\})+) less to cast\.$", Options);
        private static readonly Regex FirstSpellIsFree = new Regex("^If ~ is the first spell you've cast this game, you may cast it without paying its mana cost\\.$", Options);
        private static readonly Regex EntersWithReturned = new Regex(@"^If ~ was cast using web-slinging, (?:he|she|it) enters with X \+1/\+1 counters on (?:him|her|it), where X is the mana value of the returned creature\.$", Options);
        private static readonly Regex EntersWithChosenCounter = new Regex(@"^~ enters with your choice of an? (?<types>[a-z0-9+/ -]+(?:, [a-z0-9+/ -]+)*,? or [a-z0-9+/ -]+?) counter on it\.$", Options);
        private static readonly Regex PaysRandomly = new Regex("^Ward—Discard a card at random\\.$", Options);
        private static readonly Regex GivesCycling = new Regex(@"^Each (?<type>[A-Z][a-z]+) card in each player's hand has (?<ability>[a-z]+cycling \{[^ ]+\})\.$", Options);
        private static readonly Regex EntersWithXMore = new Regex(@"^(?:Each )?(?<what>[^,.]+?) enters? with (?:an additional X|X additional) \+1/\+1 counters on (?:it|them), where X is (?<x>[^.]+)\.$", Options);
        private static readonly Regex DrawsInsteadIf = new Regex("^As long as (?<if>[^,]+), (?<rule>if you would draw a card, .+)$", Options);
        private static readonly Regex ExhaustsForMana = new Regex("^Exhaust — (?<cost>[^:]+): (?<mana>Add .+)$", Options);
        private static readonly Regex ChoosesUpTo = new Regex("^(?<start>[^\n]+?, )choose up to X, where X is (?<x>[^—\n]+) —(?<modes>\n.+)$", Options | RegexOptions.Singleline);
        private static readonly Regex CostsLessForCommander = new Regex(@"^(?<name>[A-Z][a-z]+) costs you pay cost \{1\} less for each time you've cast your commander from the command zone this game\.$", Options);

        private bool TryEndLine(string line)
        {
            var match = ChoosesLandName.Match(line);
            if (match.Success && !_isSpell && _behavior.ChoosesTypeFrom == null)
            {
                var kind = match.Groups["kind"].Value.Trim().ToLowerInvariant();
                AddTrigger(line, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Script(c => SeldomEnds.RememberName(c, kind)));
                return _choosesName = true;
            }
            match = ChoosesOtherKind.Match(line);
            if (match.Success && _behavior.ChoosesTypeFrom == null)
            {
                var except = new[] { match.Groups["one"], match.Groups["two"] }.Where(g => g.Success).Select(g => ParseType(g.Value)).ToList();
                if (except.Contains(null)) return false;
                _behavior.ChoosesTypeFrom = new[] { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Land", "Planeswalker", "Sorcery" }.Except(except).ToArray();
                return true;
            }
            match = TypedSpellsCostLess.Match(line);
            if (match.Success && _behavior.ChoosesTypeFrom != null && !_choosesName && !_choosesColor)
            {
                var such = new CardFilter("spells of the chosen type") { Where = (card, c) => c.ChosenType != null && (card.Zone == ZoneType.Stack ? card.Effective.HasType(c.ChosenType) : card.Face.HasType(c.ChosenType)) };
                _behavior.Statics.Add(new StaticAbility(line) { CostChange = new CostChange(such, Side.You, ManaCost.Parse(match.Groups["less"].Value)) });
                return true;
            }
            match = PlaysSpecially.Match(line);
            if (match.Success)
            {
                var rules = ParseStaticRules(match.Groups["rule"].Value);
                if (rules == null || rules.Any(r => r.Rule?.Type != RuleType.PlayFromZone)) return false;
                foreach (var rule in rules) rule.Rule.Gift = new ManaGift { EntersTapped = match.Groups["tapped"].Success, Counter = match.Groups["type"].Success ? match.Groups["type"].Value.ToLowerInvariant() : null };
                _behavior.Statics.AddRange(rules);
                return true;
            }
            match = PaysReconfigure.Match(line);
            if (match.Success)
            {
                var count = _behavior.Activated.Count;
                if (!TryKeywordLine("Reconfigure " + match.Groups["one"].Value, line) && !TryLine("Reconfigure " + match.Groups["one"].Value)) return false;
                var energy = ParseCost("Pay " + match.Groups["two"].Value);
                if (energy == null) return false;
                foreach (var ability in _behavior.Activated.Skip(count).ToList())
                {
                    _behavior.Activated.Add(new ActivatedAbility(ability.Text, energy, ability.Modes.ToArray()) { IsSorcerySpeed = ability.IsSorcerySpeed, Condition = ability.Condition });
                }
                return true;
            }
            match = DiesAndThen.Match(line);
            if (match.Success)
            {
                var filter = ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", ""));
                var then = filter == null ? null : ParseWhenYouDo(match.Groups["then"].Value);
                if (then == null) return false;
                _behavior.Statics.Add(new StaticAbility(line)
                {
                    Replacement = new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard)
                    {
                        Cards = filter, OnlyFromBattlefield = true, ExilesFor = (game, source, _) => then.SetUp(game, new EffectContext(source.Game, source, source.ControllerId))
                    }
                });
                return true;
            }
            if (FirstSpellIsFree.IsMatch(line))
            {
                _behavior.CastingOptions.Add(new CastingOption("Without paying its mana cost")
                {
                    IsWithoutMana = true, Condition = new Condition("it is the first spell you cast this game", c => c.Controller.SpellsCastThisGame == 0)
                });
                return true;
            }
            if (EntersWithReturned.IsMatch(line))
            {
                _behavior.Enters = _behavior.Enters ?? new EntersRule();
                _behavior.Enters.MoreCounters.Add((CounterType.PlusOnePlusOne, new Amount("the mana value of the returned creature", c =>
                    c.Item?.PaidCards.Where(p => p.Kind == CostKind.ReturnToHand).Select(p => p.Card.ManaValue).DefaultIfEmpty(0).First() ?? 0)));
                return true;
            }
            match = EntersWithChosenCounter.Match(line);
            if (match.Success && !_isSpell)
            {
                (_behavior.Enters = _behavior.Enters ?? new EntersRule()).CounterChoice = Regex.Split(match.Groups["types"].Value, ", or |, | or ").Select(t => t.ToLowerInvariant()).ToArray();
                return true;
            }
            if (PaysRandomly.IsMatch(line))
            {
                AddTrigger(line, new TriggerCondition(TriggerType.BecomesTarget, TriggerSubject.Source) { Player = Side.Opponent }, new Script(SeldomEnds.DiscardAtRandomOrCounter));
                return true;
            }
            match = GivesCycling.Match(line);
            if (match.Success && ParseType(match.Groups["type"].Value) is string held && ParseGiven(Wording.Capitalize(match.Groups["ability"].Value)) is CardBehavior cycling)
            {
                _behavior.Statics.Add(new StaticAbility(line) { GivesElsewhere = new GivenAbilities(new CardFilter(held + " cards", held), ZoneType.Hand, true, cycling) });
                return true;
            }
            match = EntersWithXMore.Match(line);
            if (match.Success)
            {
                var (cards, x) = (ParsePermanents(match.Groups["what"].Value), ParseExpression(match.Groups["x"].Value));
                if (cards == null || x == null) return false;
                _behavior.Statics.Add(new StaticAbility(line) { Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters) { Cards = cards, CounterType = CounterType.PlusOnePlusOne, Amount = x } });
                return true;
            }
            match = DrawsInsteadIf.Match(line);
            if (match.Success)
            {
                var (condition, count) = (ParseCondition(match.Groups["if"].Value), _behavior.Statics.Count);
                if (condition == null || !TryLine(Wording.Capitalize(match.Groups["rule"].Value))) return false;
                foreach (var rule in _behavior.Statics.Skip(count)) rule.Condition = rule.Condition == null ? condition : And(rule.Condition, condition);
                return _behavior.Statics.Count > count;
            }
            match = ExhaustsForMana.Match(line);
            if (match.Success)
            {
                // No option of the automatic payment, which knows no such limit. It still does not use the stack. (605.3b)
                var (cost, mana) = (ParseCost(match.Groups["cost"].Value), ParseEffect(match.Groups["mana"].Value));
                if (cost == null || mana == null || _scope.Targets.Count > 0) return false;
                _behavior.Activated.Add(new ActivatedAbility(line, cost, new Mode(match.Groups["mana"].Value, mana)) { IsExhaust = true, IsSpecialAction = IsUnusualManaAbility(cost, match.Groups["mana"].Value) });
                return true;
            }
            match = ChoosesUpTo.Match(line);
            if (match.Success)
            {
                var most = ParseExpression(match.Groups["x"].Value);
                var count = _behavior.Triggers.Count;
                if (most == null || !TryTrigger($"{match.Groups["start"].Value}choose any number —{match.Groups["modes"].Value}") || _behavior.Triggers.Count != count + 1) return false;
                _behavior.Triggers[count].ModeCount = most;
                return true;
            }
            match = CostsLessForCommander.Match(line);
            if (match.Success)
            {
                var name = Wording.Capitalize(match.Groups["name"].Value.ToLowerInvariant());
                _behavior.Statics.Add(new StaticAbility(line)
                {
                    Rule = new RuleChange(RuleType.OptionCostsLess) { Player = Side.You, Keyword = name, Amount = new Amount("the times you cast your commander", c => c.Controller.CommanderTaxByCardId.Values.Sum() / 2) }
                });
                return true;
            }
            return false;
        }

        private static readonly Regex BeholdsOne = new Regex("^(?:behold an? (?<type>[A-Z][a-z]+)|reveal an? (?<type>[A-Z][a-z]+) card from your hand or choose an? \\k<type> you control)$", Options);

        private static readonly Regex BeholdsTwoOfAType = new Regex("^choose a creature type and behold two creatures of that type$", Options);

        private static readonly Regex LifeForEach = new Regex("^pay 1 life for each (?<what>[^.]+)$", Options);
        private static readonly Regex TapsHost = new Regex("^tap enchanted creature$", Options);

        private bool AddEndCost(Cost cost, string part)
        {
            var match = LifeForEach.Match(part);
            if (match.Success && _isSeldom && cost.LifeAmount == null) return (cost.LifeAmount = ParseExpression("the number of " + Regex.Replace(match.Groups["what"].Value, "^([a-z]+) ", "$1s "))) != null;
            if (TapsHost.IsMatch(part) && _isSeldom && cost.TapCount == 0)
            {
                (cost.TapCount, cost.Tap) = (1, new CardFilter("enchanted creature") { Where = (card, c) => card.InstanceId == c.Source.AttachedToId });
                return true;
            }
            if (BeholdsTwoOfAType.IsMatch(part) && _isSeldom && cost.Reveal == null)
            {
                (cost.Reveal, cost.RevealCount, cost.IsBeheld, cost.SharesCreatureType) = (new CardFilter("creature", "Creature"), 2, true, true);
                return true;
            }
            match = BeholdsOne.Match(part);
            if (!match.Success || cost.Reveal != null || !(ParseType(match.Groups["type"].Value) is string type)) return false;
            (cost.Reveal, cost.RevealCount, cost.IsBeheld) = (new CardFilter(type, type), 1, true);
            return true;
        }

        // ---------------------------------------------------------------- Conditions and events

        private static readonly Regex OneWasBeheld = new Regex("^(?:an? (?<type>[A-Z][a-z]+) was beheld|you revealed an? (?<type>[A-Z][a-z]+) card or chose an? \\k<type> as you cast ~)$", Options);
        private static readonly Regex AttackedYou = new Regex("^they attacked you and/or a planeswalker you control$", Options);
        private static readonly Regex LeavesSomebodyAlone = new Regex("^that player has another opponent who isn't being attacked$", Options);
        private static readonly Regex CastThemAnd = new Regex("^you cast them and (?<other>there are .+)$", Options);
        private static readonly Regex WhoseHost = new Regex("^(?:(?<you>you) control|(?:an opponent|another player) controls) enchanted creature$", Options);
        private static readonly Regex MadnessWasPaid = new Regex("^~'s madness cost was paid$", Options);

        private Condition ParseEndCondition(string text)
        {
            var match = OneWasBeheld.Match(text);
            if (match.Success && ParseType(match.Groups["type"].Value) is string type) return _behavior.CastingOptions.Any(o => o.Name == MorePaid && o.Extra?.IsBeheld == true && o.Extra.Reveal.Text == type) ? Condition.CastWith(MorePaid) : null;
            match = WhoseHost.Match(text);
            if (match.Success)
            {
                var isYours = match.Groups["you"].Success;
                return new Condition(text, c => c.Source.AttachedToId is int id && (c.State.GetCard(id).ControllerId == c.ControllerId) == isYours);
            }
            if (MadnessWasPaid.IsMatch(text)) return Condition.CastWith("Madness");
            if (AttackedYou.IsMatch(text))
            {
                return new Condition(text, c => c.State.Combat?.Attackers.Any(a => a.Target.PlayerId == c.ControllerId ||
                    (a.Target.CardId is int id && c.State.GetCard(id) is CardInstance walker && walker.IsPlaneswalker && walker.ControllerId == c.ControllerId)) == true);
            }
            if (LeavesSomebodyAlone.IsMatch(text))
            {
                return new Condition(text, c => (c.Trigger?.Card?.ControllerId ?? c.State.ActivePlayerId) is var attacker && c.State.LivingPlayers.Any(p => p.PlayerId != attacker && p.PlayerId != c.ControllerId &&
                    c.State.Combat?.Attackers.Any(a => a.Target.PlayerId == p.PlayerId) != true));
            }
            match = CastThemAnd.Match(text);
            if (match.Success)
            {
                var (cast, other) = (ParseCondition("you cast it"), ParseCondition(match.Groups["other"].Value));
                return cast == null || other == null ? null : And(cast, other);
            }
            return null;
        }

        private static readonly Regex DealToPlayerOrBattle = new Regex("^(?<start>one or more .+? deal combat damage to a player) or battle$", Options);
        private static readonly Regex PlaysOfTwoTypes = new Regex("^you play a card with two or more card types$", Options);
        private static readonly Regex ReturnsToCommand = new Regex("^your commander is put into the command zone from anywhere$", Options);
        private static readonly Regex CastDuringYours = new Regex("^an instant or sorcery spell is cast during your turn$", Options);
        private static readonly Regex SameNameHits = new Regex("^~ or another creature with the same name deals combat damage to a player$", Options);
        private static readonly Regex GoneOrBroken = new Regex("^an? (?<what>[a-z ]+?) is sacrificed or destroyed$", Options);

        private List<TriggerCondition> ParseEndEvent(string text)
        {
            var match = DealToPlayerOrBattle.Match(text);
            // Nobody controls a battle in a game that has none, and those of the table are attacked like players.
            if (match.Success) return ParseEvent(match.Groups["start"].Value);
            if (PlaysOfTwoTypes.IsMatch(text))
            {
                bool HasTwo(CardSnapshot card) => new[] { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery" }.Count(card.Looks.HasType) > 1;
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.CastSpell) { Player = Side.You, Fits = (e, _) => e.Snapshot != null && HasTwo(e.Snapshot) },
                    new TriggerCondition(TriggerType.PlaysLand) { Player = Side.You, Fits = (e, _) => e.Snapshot != null && HasTwo(e.Snapshot) }
                };
            }
            if (ReturnsToCommand.IsMatch(text)) return One(new TriggerCondition(TriggerType.PutIntoCommandZone) { Fits = (e, c) => e.Card != null && e.Card.IsCommander && e.Card.OwnerId == c.ControllerId });
            if (CastDuringYours.IsMatch(text))
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.CastSpell) { Fits = (e, c) => c.State.ActivePlayerId == c.ControllerId && e.Snapshot != null && (e.Snapshot.Looks.HasType("Instant") || e.Snapshot.Looks.HasType("Sorcery")) });
            }
            if (SameNameHits.IsMatch(text))
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.DealsCombatDamage) { OnlyToPlayers = true, Fits = (e, c) => e.Card != null && e.Card.IsCreature && e.Card.HasNameOf(c.Source) });
            }
            match = GoneOrBroken.Match(text);
            if (match.Success && ParsePermanents(match.Groups["what"].Value) is CardFilter gone)
            {
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.Sacrificed) { Fits = (e, c) => e.Snapshot != null && gone.MatchesSnapshot(e.Snapshot, c) },
                    new TriggerCondition(TriggerType.IsDestroyed) { Fits = (e, c) => e.Snapshot != null && gone.MatchesSnapshot(e.Snapshot, c) }
                };
            }
            return null;
        }

        private static readonly Regex TappedStat = new Regex("^the tapped creature's (?<stat>power|toughness)$", Options);
        private static readonly Regex CursesOnThem = new Regex("^the number of Curses attached to (?:that player|them|enchanted player)$", Options);
        private static readonly Regex CastBefore = new Regex("^(?<n>[a-z0-9]+) plus the number of (?<what>[a-z ]+?) spells cast before that spell this turn$", Options);

        private Amount ParseEndAmount(string text)
        {
            var match = CastBefore.Match(text);
            var tapped = TappedStat.Match(text);
            if (tapped.Success)
            {
                var isPower = tapped.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                return new Amount(text, c => c.Paid.Where(p => p.Kind == CostKind.Tap).Take(1).Select(p => c.Update(p.Card)).Sum(o => isPower ? o.Power : o.Toughness));
            }
            if (CursesOnThem.IsMatch(text) && _scope.ThatPlayer is PlayerSet cursed)
            {
                return new Amount(text, c => c.State.Battlefield.Count(o => o.Effective.HasType("Curse") && o.AttachedToPlayerId is int id && cursed.Find(c).Any(p => p.PlayerId == id)));
            }
            if (match.Success && ParseSpells(match.Groups["what"].Value + " spells") is var spells && spells != null)
            {
                var (n, filter) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), spells.Value.Filter);
                return new Amount(text, c => n + c.State.History.TakeWhile(e => e != c.Trigger).Count(e => e.Type == TriggerType.CastSpell && (filter == null || filter.MatchesSnapshot(e.Snapshot, c))));
            }
            return null;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly StaticRule[] SeldomEndStatics =
        {
            new StaticRule(@"(?:your )?opponents can't cast spells with the same name as (?:a card|cards) exiled with ~", (p, m) => Only(m, new RuleChange(RuleType.CannotCast)
            {
                Player = Side.Opponent, Cards = new CardFilter("spells with that name") { Where = (card, c) => FindExiledWith(c.State, c.Source).Any(o => o.HasNameOf(card)) }
            }))
        };

        private static readonly Rule[] SeldomEndRules =
        {
            new Rule(@"(?<before>[^.]*?\btargets? [^.]*?) (?:each )?controlled by (?:a )?different players?(?<after>[^.]*)", (p, m) =>
            {
                var count = p._scope.Targets.Count;
                var effect = p.ParseSentence(m.Groups["before"].Value + m.Groups["after"].Value);
                if (effect == null || p._scope.Targets.Count < count + 2) return null;
                foreach (var spec in p._scope.Targets.Skip(count)) spec.HasOwnController = true;
                return effect;
            }),
            new Rule(@"equipped creature or a creature you control named (?<name>[A-Z][A-Za-z ]*?) gets \+X/\+X until end of turn", (p, m) =>
                p._scope.X is Amount x ? new Script(c => SeldomEnds.PumpOne(c, m.Groups["name"].Value, x)) : null),
            new Rule(@"(?<who>target opponent|target player|that player|you) skips? (?:their|your) next X turns", (p, m) =>
            {
                if (!(p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who)) return null;
                var x = p._scope.X ?? Amount.X;
                p._scope.UsesX = true;
                return new Act(c =>
                {
                    var n = x.Evaluate(c);
                    if (n > 0) foreach (var player in who.Find(c)) c.Game.SkipNext(player.PlayerId, null, n);
                });
            }),
            new Rule(@"(?<who>that source's controller|that player) loses that much life unless they sacrifice that many permanents(?: of their choice)?", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who && p._scope.ThatMuch is Amount much ? new Script(c => SeldomEnds.LoseOrSacrifice(c, who, much)) : null),
            new Rule(@"(?<cards>it|~|that Vehicle|target Vehicle(?: you control)?) becomes an artifact creature until end of turn", (p, m) =>
                (m.Groups["cards"].Value.Equals("that Vehicle", StringComparison.OrdinalIgnoreCase) ? p._scope.It ?? p._scope.That : p.ParseCards(m.Groups["cards"].Value)) is CardSet cards ?  new Act(c => c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { AddTypes = new[] { "Artifact", "Creature" } }, Duration.EndOfTurn, c.ControllerId))) : null),
            new Rule(@"each of that player's opponents (?<does>[^.]+)", (p, m) =>
            {
                if (!(p._scope.ThatPlayer is PlayerSet player)) return null;
                p._scope.ThatPlayer = new PlayerSet("each of that player's opponents", c => player.Find(c).Take(1).SelectMany(one => c.State.LivingPlayers.Where(o => o != one)));
                var effect = p.ParseSentence("that player " + m.Groups["does"].Value);
                p._scope.ThatPlayer = player;
                return effect;
            }),
            new Rule(@"any number of target players other than that player each draw cards equal to (?<n>[^.]+)", (p, m) =>
            {
                if (!(p._scope.ThatPlayer is PlayerSet cursed) || !(p.ParseExpression(m.Groups["n"].Value) is Amount n)) return null;
                p._scope.Targets.Add(new TargetSpec("any number of target players other than that player", (CardFilter)null)
                {
                    Players = Side.Any, IsOptional = true, IsDistinct = true, CanStop = true, Number = new Amount("the number of players", c => c.State.LivingPlayers.Count()), PlayersWho = (player, c) => !cursed.Find(c).Contains(player)
                });
                return new DrawCards(new PlayerSet("those players", c => c.Targets.Where(t => t.PlayerId != null).Select(t => c.State.GetPlayer(t.PlayerId.Value))), n);
            }),
            new Rule(@"prevent all combat damage that would be dealt to you this combat", (p, m) => new Act(c =>
            {
                var combat = c.State.Combat;
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                {
                    Condition = new Condition("it is still this combat", now => combat != null && now.State.Combat == combat),
                    Rule = new RuleChange(RuleType.Damage) { Player = Side.Any, Harmed = Side.You, OnlyToPlayers = true, OnlyCombat = true, Prevents = true }
                }, Duration.EndOfTurn);
            })),
            new Rule(@"return one of those [A-Z]?[a-z]+ to its owner's hand", (p, m) =>
                (p._scope.TriggeredTogether ?? p._scope.Those) is CardSet those ? new Script(c => SeldomEnds.ReturnOne(c, those)) : null),
            new Rule(@"you may exile one of those creatures", (p, m) => p._scope.Those is CardSet those ? new Script(c => SeldomEnds.ExileOne(c, those)) : null),
            new Rule(@"it is dealt (?<n>\d+) damage by target land at the beginning of the next end step", (p, m) =>
            {
                if (!(p._scope.It is CardSet it)) return null;
                var land = new TargetSpec("target land", new CardFilter("land", "Land"));
                var n = int.Parse(m.Groups["n"].Value);
                return new Script(c => SeldomEnds.HurtLater(c, it, land, n));
            }),
            new Rule(@"put an? (?<type>[a-z]+) counter on target (?<what>[^.]+?) or remove one from it", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter)) return null;
                p._scope.Targets.Add(new TargetSpec("target " + m.Groups["what"].Value, filter));
                return new Script(c => SeldomEnds.AddOrRemove(c, m.Groups["type"].Value.ToLowerInvariant()));
            }),
            new Rule(@"remove all but one \+1/\+1 counter from it, then you gain 1 life for each \+1/\+1 counter removed this way", (p, m) => new Act(c =>
            {
                var removed = c.Source.GetCounters(CounterType.PlusOnePlusOne) - 1;
                if (removed < 1) return;
                c.Game.AddCounters(c.Source.InstanceId, CounterType.PlusOnePlusOne, -removed);
                c.Game.ChangeLife(c.ControllerId, removed);
            })),
            new Rule(@"mill (?<n>[a-z]+) cards, then you may put an? (?<what>[^.]+? card) from among (?:the milled cards|them) on top of your library", (p, m) =>
            {
                var (n, filter) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), p.ParsePileCards(m.Groups["what"].Value));
                return n < 1 || filter == null ? null : new Sequence(new Mill(PlayerSet.You, n) { SelectsCards = true }, new Script(c => SeldomEnds.PutSelectedOnTop(c, filter)));
            }),
            new Rule(@"the player who was dealt damage (?<does>discards [^.]+)", (p, m) =>
            {
                var harmed = new PlayerSet("that player", c => c.Item?.Targets.Take(1).Select(t => t.PlayerId ?? (t.CardId is int id ? c.Remember(c.State.GetCard(id)).ControllerId : (int?)null)).Where(o => o != null).Select(o => c.State.GetPlayer(o.Value)) ?? Enumerable.Empty<PlayerState>());
                var player = p._scope.ThatPlayer;
                p._scope.ThatPlayer = harmed;
                var effect = p.ParseSentence("that player " + m.Groups["does"].Value);
                p._scope.ThatPlayer = player;
                return effect;
            }),
        };

        /// <summary>
        /// "Whenever you cast a spell this turn, put a +1/+1 counter on target creature you control." The event may have commas of its own,
        /// so every one of them could be where it ends. Targets are chosen each time that it triggers.
        /// </summary>
        private Effect ParseWheneverThisTurn(string text, string original, Duration lasts = Duration.EndOfTurn)
        {
            var isUntil = original.StartsWith("Until", StringComparison.OrdinalIgnoreCase);
            for (var comma = text.IndexOf(", ", StringComparison.Ordinal); comma > 0; comma = text.IndexOf(", ", comma + 1, StringComparison.Ordinal))
            {
                var when = text.Substring(0, comma);
                if (!isUntil && !when.EndsWith(" this turn", StringComparison.OrdinalIgnoreCase)) continue;
                if (!isUntil) when = when.Substring(0, when.Length - " this turn".Length);
                var outer = _scope;
                _scope = new Scope { X = outer.X };
                var events = ParseEvent(when);
                var effect = events == null || events.Count != 1 ? null : ParseEffect(Wording.Capitalize(text.Substring(comma + 2)));
                var (isUsable, targets) = (effect != null && !(_scope.UsesX && _scope.X == null), _scope.Targets.ToArray());
                _scope = outer;
                if (isUsable) return new SetUpTrigger(original, events[0], effect) { IsRepeated = true, Lasts = lasts, KeepsNewEvent = true, Targets = targets };
            }
            return null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] SeldomEndPassages =
        {
            new Rule(@"You may pay (?<cost>(?:\{[^}]+\})+)\. If you do, (?<then>[^.""]+""[^""]+"")\.?", (p, m) =>
            {
                var (cost, then) = (p.ParseCost(m.Groups["cost"].Value), p.ParseSentence(m.Groups["then"].Value));
                return cost == null || then == null ? null : new OptionalMay($"Pay {m.Groups["cost"].Value}?", then) { Cost = cost };
            }),
            new Rule(@"Return target (?<what>[^.,]+?) to its owner's hand(?:, then|\.) that player (?<does>[^.]+)\.", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter)) return null;
                p._scope.Targets.Add(new TargetSpec("target " + m.Groups["what"].Value, filter));
                var player = p._scope.ThatPlayer;
                p._scope.ThatPlayer = new PlayerSet("its owner", c => c.Item.Targets.Take(1).Where(t => t.CardId != null).Select(t => c.State.GetPlayer(c.State.GetCard(t.CardId.Value).OwnerId)));
                var then = p.ParseSentence("that player " + m.Groups["does"].Value);
                p._scope.ThatPlayer = player;
                return then == null ? null : new Sequence(new ReturnToHand(CardSet.Target()), then);
            }),
            new Rule(@"Return ~ to the battlefield under its owner's control\. It's an (?<type>artifact|enchantment)\.", (p, m) => new Script(c => SeldomEnds.ReturnAs(c, Wording.Capitalize(m.Groups["type"].Value)))),
            new Rule(@"Put up to one target creature card from that player's graveyard onto the battlefield under your control\. It enters tapped and attacking that player\.", (p, m) =>
            {
                if (!(p._scope.ThatPlayer is PlayerSet harmed)) return null;
                p._scope.Targets.Add(new TargetSpec("up to one target creature card from that player's graveyard", new CardFilter("creature card", "Creature") { Where = (card, c) => harmed.Find(c).Any(o => o.PlayerId == card.OwnerId) }, ZoneType.Graveyard) { IsOptional = true });
                return new Script(c => SeldomEnds.EnterAttacking(c, harmed));
            }),
            new Rule(@"(?:Until end of turn, )?whenever (?<all>.+)", (p, m) => p.ParseWheneverThisTurn(m.Groups["all"].Value, m.Value)),
            new Rule(@"Look at the top card of your library\. If it's an? (?<what>[^.]+? card), you may put it onto the battlefield\. If you don't put the card onto the battlefield, you may put it on the bottom of your library\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter ? new Script(c => SeldomEnds.EnterOrSink(c, filter)) : null),
            new Rule(@"You may look at the top card of your library\. If it's an? (?<what>[^.]+? card), you may reveal it(?: and|\. If you do,) (?<then>[^.]+)\.", (p, m) =>
            {
                var (filter, then) = (p.ParsePileCards(m.Groups["what"].Value), p.ParseSentence(m.Groups["then"].Value));
                return filter == null || then == null ? null : new OptionalMay("Look at the top card of your library?", new Script(c => SeldomEnds.RevealFor(c, filter, then)));
            }),
            new Rule(@"If (?<one>[a-z]+) gets more votes, (?<first>[^.]+)\. If (?<two>[a-z]+) gets more votes or the vote is tied, (?<second>copy the spell)\. You may choose new targets for the copy\.", (p, m) =>
            {
                var words = p._scope.Votes;
                if (words.Length != 2 || words[0] != m.Groups["one"].Value.ToLowerInvariant() || words[1] != m.Groups["two"].Value.ToLowerInvariant()) return null;
                var (first, second) = (p.ParseSentence(m.Groups["first"].Value.Replace("the spell", "that spell")), (Effect)new CopyOnStack(c => c.Item.Targets.Select(t => c.State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == t.CardId)).FirstOrDefault(i => i != null)) { MayChooseTargets = true });
                return first == null || second == null ? null : new Conditional(new Condition(words[0] + " got more votes", c => c.Votes.Count(v => v.Choice == 0) > c.Votes.Count(v => v.Choice == 1)), first, second);
            }),
            new Rule(@"(?<first>Create (?:[a-z]+) .+? tokens?) and you gain (?<n>\d+) life\. If ~'s madness cost was paid, instead create X of those tokens and you gain X life\.", (p, m) =>
            {
                var plain = p.ParseSentence(m.Groups["first"].Value + " and you gain " + m.Groups["n"].Value + " life");
                var more = p.ParseSentence(Regex.Replace(m.Groups["first"].Value, "^Create [a-z]+ ", "Create X ") + " and you gain X life");
                return plain == null || more == null ? null : new Conditional(Condition.CastWith("Madness"), more, plain);
            }),
            new Rule(@"(?<first>~ deals \d+ damage to target creature or planeswalker)\. If you revealed an? (?<type>[A-Z][a-z]+) card or chose an? \k<type> as you cast ~, ~ deals damage equal to the power of that card or creature instead\.", (p, m) =>
            {
                var plain = p.ParseSentence(m.Groups["first"].Value);
                var beheld = p.ParseEndCondition($"a {m.Groups["type"].Value} was beheld");
                if (plain == null || p._scope.Targets.Count != 1 || beheld == null) return null;
                return new Conditional(beheld, new Act(SeldomEnds.HurtLikeBeheld), plain);
            })
        };
    }
}

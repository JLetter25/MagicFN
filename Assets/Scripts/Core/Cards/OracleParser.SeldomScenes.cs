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
    // What cards that are seldom played do: paying energy, copies of cards in exile, what another player may prevent or allow,
    // and choices that an opponent makes. The parts that other wordings know are left to them.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- One sentence

        private static readonly Regex ReturnsTheirChoice = new Regex("^return an? (?<what>[a-z ]*?card) of an opponent's choice from your graveyard to your hand$", Options);
        private static readonly Regex TheyExile = new Regex("^(?<who>that player|target opponent|target player|each opponent|each player|defending player) exiles an? (?<what>[a-z ]*?card) from their (?<where>graveyard|hand)(?<until> until ~ leaves the battlefield)?(?<down> face down)?$", Options);
        private static readonly Regex Clashes = new Regex("^clash with (?:an opponent|(?<who>defending player|that player|target opponent))$", Options);
        private static readonly Regex UnlessTheyDo = new Regex("^(?<does>.+?) unless (?<who>target opponent|that player|that creature's controller|its controller|any player|they|defending player) (?<what>(?:has ~ deal|have ~ deal|sacrifices?|discards?) .+)$", Options);
        private static readonly Regex StaysTapped = new Regex("^(?:that creature doesn't|those creatures don't) untap during (?:its controller's|their controllers') untap steps? for as long as you control ~$", Options);
        private static readonly Regex TheyChooseOwn = new Regex("^(?<who>target opponent|that player|defending player|target player) chooses an? (?<what>[a-z ]+?) (?:they control|that player controls)$", Options);

        private static readonly Regex CountersAimed = new Regex("^counter target (?<what>[a-z ]*?spell) that targets an? (?<aim>.+)$", Options);
        private static readonly Regex CountersEither = new Regex("^counter target triggered ability or (?<what>[a-z ]*?spell)$", Options);
        private static readonly Regex CopiesUncast = new Regex("^copy target spell you control that wasn't cast$", Options);
        private static readonly Regex CopiesInColor = new Regex("^copy target instant or sorcery spell, except that the copy is (?<color>white|blue|black|red|green)$", Options);
        private static readonly Regex DoesSeveral = new Regex("^(?<verb>destroy|exile|tap|untap) (?<list>(?:up to one )?target [^,]+?(?:, (?:up to one )?target [^,]+?)+), and (?<last>(?:up to one )?target [^,]+)$", Options);
        private static readonly Regex TakesFromGraveyard = new Regex("^exile an? (?<what>[a-z ]*?card) from a graveyard$", Options);
        private static readonly Regex LaterReturns = new Regex("^return (?<what>it|~) to the battlefield(?<tapped> tapped)? under (?<whose>its owner's|that player's) control at the beginning of their next upkeep$", Options);
        private static readonly Regex ExilesHands = new Regex("^exile all cards from all hands$", Options);
        private static readonly Regex LosesParts = new Regex("^each player loses a third of their life, then discards a third of the cards in their hand, then sacrifices a third of the creatures they control of their choice, then sacrifices a third of the lands they control of their choice$", Options);

        private Effect ParseSeldomSentence(string text)
        {
            if (_behavior.Notes == EnteringNote.OtherCreature && (_scope.That == null || Regex.IsMatch(text, @"\bthe chosen creature\b", Options)) && Regex.IsMatch(text, @"\b(?:the chosen|that) creature\b", Options))
            {
                _scope.That = new CardSet("the chosen creature", c => c.Remember(c.Source).NotedCard is (int CardId, int ZoneChanges) noted && c.State.TryGetCard(noted.CardId, out var card) && card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == noted.ZoneChanges
                    ? new[] { card } : Array.Empty<CardInstance>());
                return ParseSentence(Regex.Replace(text, @"\bthe chosen creature\b", "that creature", Options));
            }
            if (ParseSeldomTable(text) is Effect found) return found;
            if (ParseSeldomStackSentence(text) is Effect onStack) return onStack;
            var match = ReturnsTheirChoice.Match(text);
            if (match.Success)
            {
                var filter = ParsePileCards(match.Groups["what"].Value);
                if (filter == null) return null;
                _scope.Mention(CardSet.Selected);
                return new Script(c => SeldomScripts.LetOpponentReturn(c, filter));
            }
            match = TheyExile.Match(text);
            if (match.Success)
            {
                var (who, filter) = (ParsePlayers(match.Groups["who"].Value), ParsePileCards(match.Groups["what"].Value));
                var (zone, isUntil, isDown) = (match.Groups["where"].Value.Equals("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard, match.Groups["until"].Success, match.Groups["down"].Success);
                if (who == null || filter == null || (_isSpell && isUntil)) return null;
                _scope.Mention(CardSet.Selected);
                return new Script(c => SeldomScripts.ExileTheirChoice(c, who, filter, zone, isUntil, isDown));
            }
            match = Clashes.Match(text);
            if (match.Success)
            {
                var with = match.Groups["who"].Success ? ParsePlayers(match.Groups["who"].Value) : null;
                return with == null && match.Groups["who"].Success ? null : new Script(c => SeldomScripts.Clash(c, with));
            }
            match = UnlessTheyDo.Match(text);
            if (match.Success)
            {
                // "That much damage" is what it would deal otherwise.
                var much = Regex.Match(match.Groups["does"].Value, "deals damage equal to (?<x>.+?) to ", Options);
                var isAboutIt = much.Success && match.Groups["what"].Value.Contains("that much damage");
                var (before, value) = (_scope.ThatMuch, isAboutIt ? ParseExpression(much.Groups["x"].Value) : null);
                if (isAboutIt && value == null) return null;
                var does = ParseSentence(match.Groups["does"].Value);
                var isAny = match.Groups["who"].Value.StartsWith("any", StringComparison.OrdinalIgnoreCase);
                var who = does == null ? null : isAny ? PlayerSet.Everyone : ParsePlayers(match.Groups["who"].Value);
                if (isAboutIt) _scope.ThatMuch = value;
                var unless = who == null ? null : ParseMayLet(who, isAny, match.Groups["what"].Value, null, does);
                _scope.ThatMuch = before;
                return unless;
            }
            if (StaysTapped.IsMatch(text))
            {
                var cards = text.StartsWith("those", StringComparison.OrdinalIgnoreCase) ? _scope.Those ?? _scope.That : _scope.That;
                return _isSpell || cards == null ? null : new ForAsLongAs(new Act(c =>
                    c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { Keywords = new[] { Keyword.DoesNotUntap } }, Duration.Permanent, c.ControllerId))), (card, controllerId) => card.ControllerId == controllerId);
            }
            match = DoesSeveral.Match(text);
            if (match.Success)
            {
                var parts = Regex.Split(match.Groups["list"].Value, ", (?=(?:up to one )?target )", Options).Append(match.Groups["last"].Value).Select(ParseCards).ToList();
                if (parts.Contains(null)) return null;
                // They leave together, so that each can see the others go.
                var all = _scope.Mention(new CardSet("the targets", c => parts.SelectMany(o => o.Find(c)).Distinct()));
                switch (match.Groups["verb"].Value.ToLowerInvariant())
                {
                    case "destroy": return _scope.Destroyed = new DestroyPermanent(all);
                    case "exile": return new ExilePermanent(all);
                    case "tap": return new TapPermanent(all);
                    default: return new UntapPermanent(all);
                }
            }
            match = TakesFromGraveyard.Match(text);
            if (match.Success)
            {
                var filter = ParsePileCards(match.Groups["what"].Value);
                if (filter == null) return null;
                _scope.Mention(CardSet.Selected);
                return new Script(c => SeldomScripts.ExileFromAnyGraveyard(c, filter));
            }
            match = LaterReturns.Match(text);
            if (match.Success)
            {
                var cards = match.Groups["what"].Value == "~" ? _scope.This : _scope.It;
                var isOwner = match.Groups["whose"].Value.StartsWith("its", StringComparison.OrdinalIgnoreCase);
                var who = isOwner ? cards == null ? null : PlayerSet.OwnerOf(cards) : _scope.ThatPlayer;
                var isTapped = match.Groups["tapped"].Success;
                return cards == null || who == null ? null : new Act(c => SeldomScripts.ReturnInUpkeepOf(c, cards, who, isTapped));
            }
            if (ExilesHands.IsMatch(text)) return new Act(c => c.Game.MoveCards(c.State.LivingPlayers.SelectMany(o => o.Hand).Select(o => o.InstanceId).ToList(), ZoneType.Exile));
            if (LosesParts.IsMatch(text)) return new Script(SeldomScripts.LoseThirds);
            match = TheyChooseOwn.Match(text);
            if (match.Success)
            {
                var (who, filter) = (ParsePlayers(match.Groups["who"].Value), ParsePermanents(match.Groups["what"].Value));
                if (who == null || filter == null || filter.Side != Side.Any) return null;
                _scope.Mention(CardSet.Selected);
                return new Script(c => SeldomScripts.ChooseOwn(c, who, filter));
            }
            return null;
        }

        /// <summary>Spells and abilities that are countered or copied, with a limit that few cards have.</summary>
        private Effect ParseSeldomStackSentence(string text)
        {
            var match = CountersAimed.Match(text);
            if (match.Success)
            {
                var (spells, aim) = (ParseSpells(match.Groups["what"].Value), ParsePermanents(match.Groups["aim"].Value));
                if (spells == null || aim == null) return null;
                var kind = spells.Value.Filter;
                bool Aims(CardInstance card, EffectContext c) => c.State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId) is StackItem item &&
                    item.Targets.Any(t => t.CardId is int id && c.State.TryGetCard(id, out var aimed) && aimed.Zone == ZoneType.Battlefield && aim.Matches(aimed, c));
                _scope.Targets.Add(new TargetSpec(text.Substring("counter ".Length), null) { AlsoSpells = new CardFilter("spell") { Where = (card, c) => kind?.Matches(card, c) != false && Aims(card, c) } });
                return new CounterOnStack(_scope.Targets.Count - 1);
            }
            match = CountersEither.Match(text);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                if (spells == null) return null;
                _scope.Targets.Add(new TargetSpec(text.Substring("counter ".Length), null) { AlsoSpells = spells.Value.Filter ?? new CardFilter("spell"), Abilities = (item, _) => item.Ability is TriggeredAbility });
                return new CounterOnStack(_scope.Targets.Count - 1);
            }
            var isUncast = CopiesUncast.IsMatch(text);
            match = CopiesInColor.Match(text);
            if (!isUncast && !match.Success) return null;
            var index = AddStackTarget(isUncast ? "target spell you control" : "target instant or sorcery spell");
            if (index < 0) return null;
            if (isUncast)
            {
                // Nobody casts a copy of a spell, and everything else on the stack was cast. (707.10)
                var filter = _scope.Targets[index].Cards;
                var before = filter.Where;
                filter.Where = (card, c) => before?.Invoke(card, c) != false && c.State.Stack.Any(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId && i.IsCopy);
            }
            return _scope.Copied = new CopyOnStack(c => StackTargets.Find(c, index)) { Changes = isUncast ? null : new CopyChanges { Colors = new[] { ParseColor(match.Groups["color"].Value).Value } } };
        }

        private static readonly Regex HurtsThem = new Regex("^ha(?:ve|s) ~ deals? (?<n>[a-z0-9]+|X|that much) damage to them$", Options);
        private static readonly Regex LetsYou = new Regex("^have you (?<does>.+)$", Options);

        /// <summary>
        /// What a player may do or let happen, and what follows then or otherwise. With "any player" each of them may do it, unless it is
        /// something that you do for all of them, such as "have you put that card into your graveyard".
        /// </summary>
        private Effect ParseMayLet(PlayerSet who, bool isAny, string what, Effect then, Effect otherwise)
        {
            var before = _scope.ThatPlayer;
            var question = WithNames(Regex.Replace(PutAsQuestion(who, AskedOf(what)), @" to them\?$", " to you?", Options));
            _scope.ThatPlayer = PlayerSet.Deciding;
            var (hurts, lets) = (HurtsThem.Match(what), LetsYou.Match(what));
            Effect yes = null;
            Cost cost = null;
            if (hurts.Success) yes = ParseSentence($"~ deals {hurts.Groups["n"].Value} damage to that player");
            else if (lets.Success) yes = ParseSentence("you " + lets.Groups["does"].Value) ?? ParseSentence(lets.Groups["does"].Value);
            else cost = ParseCost(Regex.Replace(Regex.Replace(what, " of their choice$", "", Options), "^(sacrifice|discard|pay)s ", "$1 ", Options));
            _scope.ThatPlayer = before;
            if (yes == null && (cost == null || cost.HasX)) return null;
            return new Script(c => SeldomScripts.LetThem(c, who, isAny, isAny && lets.Success, question, yes, cost, then, otherwise));
        }

        // ---------------------------------------------------------------- Several sentences

        private static Amount EnergyPaid => new Amount("the energy paid", c => c.ChosenNumber);

        private static readonly Rule[] SeldomPassages =
        {
            new Rule(@"(?<what>[^.]+), then clash with an opponent\. If you win, repeat this process\.", (p, m) =>
                p.ParseEffect(m.Groups["what"].Value + ".") is Effect each && p._scope.Targets.Count == 0 ? new Script(c => SeldomScripts.RepeatWhileWinning(c, each)) : null),
            new Rule(@"(?<what>.*?\bclash with an opponent\.) If you win, (?<then>.+)", (p, m) => p.ParseEffect($"{m.Groups["what"].Value} If you win the clash, {m.Groups["then"].Value}")),

            // "You may pay any amount of {E}. If you do, put that many +1/+1 counters on ~."
            new Rule(@"You may pay (?<n>any amount of|one or more|an amount of|X|[a-z]+) \{E\}(?: equal to (?<what>[^.]+?))?\.(?: (?<how>If|When) you do, (?<then>.+)| (?<rest>.+)|$)", (p, m) =>
            {
                var n = m.Groups["n"].Value.ToLowerInvariant();
                Amount amount = null;
                CardSet kept = null;
                if (n == "an amount of")
                {
                    var ofTarget = Regex.Match(m.Groups["what"].Value, "^(?<cards>target .+)'s mana value$", Options);
                    if (ofTarget.Success) kept = p.ParseCards(ofTarget.Groups["cards"].Value);
                    amount = kept != null ? Amount.ManaValueOf(kept) : ofTarget.Success ? null : p.ParseExpression(m.Groups["what"].Value);
                    if (amount == null) return null;
                }
                else if (m.Groups["what"].Success) return null;
                else if (n != "any amount of" && n != "one or more")
                {
                    amount = n == "x" ? null : ParseWord(n) is int number && number > 0 ? number : (Amount)null;
                    if (amount == null) return null;
                }
                p._scope.ThatMuch = EnergyPaid;
                Effect then = null;
                if (m.Groups["how"].Value.Equals("When", StringComparison.OrdinalIgnoreCase))
                {
                    var when = p.ParseWhenYouDo(m.Groups["then"].Value, kept == null ? null : CardSet.Selected);
                    then = when == null || kept == null ? when : new Sequence(new Act(c =>
                    {
                        c.Selected.Clear();
                        c.Selected.AddRange(kept.Find(c).Select(o => o.InstanceId));
                    }), when);
                }
                else if (m.Groups["then"].Success || m.Groups["rest"].Success) then = p.ParseEffect(m.Groups[m.Groups["then"].Success ? "then" : "rest"].Value);
                else if (p._isSpell && n == "any amount of") then = new Sequence(); // The next lines of the spell say what for.
                if (then == null) return null;
                var isAlways = !m.Groups["then"].Success;
                return new Script(c => SeldomScripts.PayEnergy(c, amount, n == "one or more" ? 1 : 0, then, isAlways));
            }),
            // "Copy it. You may cast the copy without paying its mana cost." The card was exiled before.
            new Rule(@"Copy (?<cards>it|that card|those cards|each card exiled with ~|the exiled card)\. (?:You may cast (?:any number of )?the cop(?:y|ies)|(?<must>Cast the copies if able))(?<free> without paying (?:its|their) mana costs?)?(?: by paying (?<pay>(?:\{[^}]+\})+) rather than paying its mana cost)?\.(?<rest>.*)", (p, m) =>
            {
                var which = m.Groups["cards"].Value.ToLowerInvariant();
                var cards = which.StartsWith("each", StringComparison.Ordinal) ? p._isSpell ? null : CardSet.ExiledWithSource : p.ParseCards(which);
                if (cards == null) return null;
                var pay = m.Groups["pay"].Success ? ManaCost.Parse(m.Groups["pay"].Value) : null;
                return p.Then(m, new Script(c => SeldomScripts.CastCopies(c, cards, m.Groups["free"].Success, pay, m.Groups["must"].Success)));
            }),
            new Rule(@"(?<who>Any player|Any opponent|Target opponent|Defending player|That player|Each opponent) may (?<what>[^.]+)\.(?: If (?:they|a player|that player|the player) do(?:es)?, (?<then>[^.]+)\.)?(?: (?:If (?:no one does|that player doesn't|they don't)|Otherwise), (?<else>[^.]+)\.)?(?<rest>.*)", (p, m) =>
            {
                if (!m.Groups["then"].Success && !m.Groups["else"].Success) return null;
                var name = m.Groups["who"].Value.ToLowerInvariant();
                var isAny = name.StartsWith("any", StringComparison.Ordinal);
                var who = name == "any player" ? PlayerSet.Everyone : name == "any opponent" ? PlayerSet.Opponents : p.ParsePlayers(name);
                if (who == null) return null;
                Effect Read(string group, PlayerSet that)
                {
                    if (!m.Groups[group].Success) return null;
                    var (player, it, those) = (p._scope.ThatPlayer, p._scope.It, p._scope.That);
                    p._scope.ThatPlayer = that;
                    var effect = p.ParseSentence(Regex.Replace(m.Groups[group].Value, @"\bto the player\b", "to that player", Options));
                    (p._scope.ThatPlayer, p._scope.It, p._scope.That) = (player, it, those);
                    return effect;
                }
                var then = Read("then", PlayerSet.Deciding);
                var otherwise = Read("else", isAny || name.StartsWith("each", StringComparison.Ordinal) ? null : who);
                if ((then == null && m.Groups["then"].Success) || (otherwise == null && m.Groups["else"].Success)) return null;
                return p.ParseMayLet(who, isAny, m.Groups["what"].Value, then, otherwise) is Effect effect ? p.Then(m, effect) : null;
            }),
            // "Each opponent may discard a card or sacrifice a permanent of their choice. ~ deals 3 damage to each opponent who didn't."
            new Rule(@"Each opponent may (?<one>(?:discard|sacrifice) [^.]+?) or (?<two>(?:discard|sacrifice) [^.]+?)\. (?:Then )?(?<does>~ deals (?:\d+ damage|damage equal to its power) to )each opponent who didn't(?: (?:sacrifice|discard) [^.]+ this way)?\.", (p, m) =>
            {
                var ways = new[] { "one", "two" }.Select(g => Regex.Replace(m.Groups[g].Value, " of their choice$", "", Options)).Select(t => (Text: Wording.Capitalize(t), Cost: p.ParseCost(t))).ToArray();
                p._scope.ThatPlayer = PlayerSet.Deciding;
                var hurt = p.ParseSentence(m.Groups["does"].Value + "that player");
                return hurt == null || ways.Any(w => w.Cost == null || w.Cost.HasX) ? null : new EachUnless(PlayerSet.Opponents, ways, hurt);
            }),
            new Rule(@"Choose a number between (?<from>\d+) and (?<to>\d+)\. (?<then>.+)", (p, m) =>
            {
                p._scope.ThatMuch = new Amount("the chosen number", c => c.ChosenNumber);
                var then = p.ParseEffect(m.Groups["then"].Value);
                var (from, to) = (int.Parse(m.Groups["from"].Value), int.Parse(m.Groups["to"].Value));
                return then == null ? null : new Sequence(new Script(c => SeldomScripts.ChooseNumber(c, from, to)), then);
            }),
            new Rule(@"Choose a permanent type\. Return all cards of the chosen type from your graveyard to your hand\.", (p, m) => new Script(SeldomScripts.ReturnAllOfType)),
            new Rule(@"Choose any number of (?<what>[a-z ]+?) with different powers\. (?<then>Those .+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Script(c => SeldomScripts.ChooseDifferentPowers(c, filter)), then);
            }),
            new Rule(@"Choose a (?:kind of )?counter on (?<from>an? [^.]+?)\. Put a counter of that kind on (?<to>[^.]+?)(?<new> if it doesn't have a counter of that kind on it)?\.", (p, m) =>
            {
                var from = p.ParsePermanents(Regex.Replace(m.Groups["from"].Value, "^an? ", "", Options));
                var to = from == null ? null : p.ParseCards(m.Groups["to"].Value);
                return to == null ? null : new Script(c => SeldomScripts.CopyKindOfCounter(c, from, to, m.Groups["new"].Success));
            }),
            new Rule(@"Choose target player\. They may discard up to X cards\. Then they draw a card for each card discarded this way\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                p._scope.UsesX = true;
                var x = p._scope.X ?? Amount.X;
                return new Script(c => SeldomScripts.DiscardToDraw(c, who, x));
            }),
            new Rule(@"Each player chooses a creature type\. Destroy all creatures that aren't of a type chosen this way\.(?<never> They can't be regenerated\.)?", (p, m) => new Script(c => SeldomScripts.DestroyOtherTypes(c, !m.Groups["never"].Success))),
            new Rule(@"Each player exiles all (?<what>[a-z]+) cards from their graveyard, then sacrifices all (?<same>[a-z]+)s they control, then puts all cards they exiled this way onto the battlefield\.", (p, m) =>
                m.Groups["what"].Value == m.Groups["same"].Value && ParseType(m.Groups["what"].Value) is string type && CardTypes.Contains(type) ? new SwapWithGraveyard(new CardFilter(type.ToLowerInvariant() + " cards", type)) : null),
            new Rule(@"Draw (?<n>[a-z]+) cards, then put two cards from your hand both on top of your library or both on the bottom of your library\.", (p, m) =>
            {
                var top = p.ParseEffect("Put two cards from your hand on top of your library in any order.");
                var bottom = p.ParseEffect("Put two cards from your hand on the bottom of your library in any order.");
                var n = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return top == null || bottom == null || n < 1 ? null : new Sequence(new DrawCards(PlayerSet.You, n), new ModalChoice(PlayerSet.You, ("Put two cards on top of your library", top), ("Put two cards on the bottom of your library", bottom)));
            }),
            new Rule(@"Choose a player at random\. (?<then>That player .+)", (p, m) =>
            {
                p._scope.ThatPlayer = ChooseOpponent.Chosen;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new ChooseOpponent(PlayerSet.Everyone, true), then);
            })
        };
    }
}

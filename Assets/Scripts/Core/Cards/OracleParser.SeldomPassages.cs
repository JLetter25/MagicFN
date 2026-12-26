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
    internal sealed partial class OracleParser
    {
        /// <summary>Lets all mana of an effect stay until the turn ends. False if it adds none.</summary>
        private static bool KeepMana(Effect effect)
        {
            switch (effect)
            {
                case AddMana mana: return mana.IsKept = true;
                case ModalChoice choice: return choice.Effects.Select(KeepMana).ToList().Any(k => k);
                case Sequence sequence: return sequence.Steps.Select(KeepMana).ToList().Any(k => k);
                case IfYouDo both: return both.Effects.Select(KeepMana).ToList().Any(k => k);
                default: return false;
            }
        }

        /// <summary>Reads what happens to things that were chosen first, and are "the chosen creature" or "that creature" from then on.</summary>
        private Effect ParseAboutChosen(string then, CardSet chosen = null)
        {
            // "You may sacrifice an artifact. If you do, return the chosen card": "that card" would be the artifact by then.
            if (chosen != null && Regex.IsMatch(then, @"\bthe chosen (?:card|creature|permanent)\b", Options))
            {
                var exact = Try(() =>
                {
                    _scope.Chosen = chosen;
                    return ParseEffect(then);
                });
                if (exact != null || SacrificesOthers.IsMatch(then)) return exact;
            }
            return ParseEffect(Regex.Replace(Regex.Replace(then, @"\bthe chosen (?=creature|card|permanent|land|artifact|spell|opponent|player)", "that ", Options), "^that ", "That "));
        }

        private static readonly Regex SacrificesOthers = new Regex(@"\b(?:sacrifice|discard|exile) an?\b", Options);

        /// <summary>A card from a pile or library, "with different names" and the like: what may not be the same twice.</summary>
        /// <summary>Says of two cards whether they differ in this.</summary>
        private static Func<CardInstance, CardInstance, bool> FindDifference(string what)
        {
            switch (what.ToLowerInvariant())
            {
                case "names": return (one, other) => one.HasOtherNameThan(other);
                case "powers": return (one, other) => one.Power != other.Power;
                case "mana values": return (one, other) => one.ManaValue != other.ManaValue;
                default: return null;
            }
        }

        private static readonly Rule[] SeldomStories =
        {
            new Rule(@"(?<first>(?:.+ )?add\b[^.]*)\. Until end of turn, you don't lose this mana as steps and phases end\.", (p, m) =>
                p.ParseSentence(m.Groups["first"].Value) is Effect first && KeepMana(first) ? first : null),

            // ------------------------------------------------------------ Dice

            new Rule(@"(?<first>.+?[.,] (?:then )?)?roll (?<n>an?|#) d(?<sides>\d+)(?:(?: and add|, plus) (?<plus>[^.\n]+?)| and subtract (?<minus>[^.\n]+?)| for each player being attacked(?<highest> and ignore all but the highest roll)| and ignore the (?<lowest>lower|lowest) roll)?\.(?: If the result is 0 or less, (?<none>[^.\n]+)\.)?(?<table>\n[\s\S]+)", (p, m) =>
            {
                Effect first = null;
                if (m.Groups["first"].Success && (first = p.ParseEffect(Regex.Replace(m.Groups["first"].Value, @",? ?(?:then )?$", "", Options).Trim().TrimEnd('.') + ".")) == null) return null;
                var plus = m.Groups["plus"].Success ? p.ParseExpression(m.Groups["plus"].Value) : m.Groups["minus"].Success ? p.ParseExpression(m.Groups["minus"].Value)?.Negate() : 0;
                var none = m.Groups["none"].Success ? p.ParseSentence(m.Groups["none"].Value) : null;
                var count = m.Groups["highest"].Success ? new Amount("players being attacked", c => c.State.Combat?.Attackers.Select(a => a.Target.PlayerId).Where(o => o != null).Distinct().Count() ?? 0) : p.ParseNumber(m.Groups["n"].Value) ?? 1;
                if (plus == null) return null;
                var those = Regex.Match(m.Groups["plus"].Value, "^the number of (?<cards>.+? cards in your graveyard.*)$", Options);
                var table = p.ParseDieTable(m.Groups["table"].Value, those.Success ? row => Regex.Replace(row, "^Return those cards from your graveyard to ", $"Return all {those.Groups["cards"].Value} to ", Options) : (Func<string, string>)null);
                if (table == null || (none == null && m.Groups["none"].Success)) return null;
                if (none != null) table = table.With(int.MinValue, 0, none);
                var roll = new RollDice(count, int.Parse(m.Groups["sides"].Value)) { Plus = plus, OnlyHighest = m.Groups["highest"].Success || m.Groups["lowest"].Success };
                return first == null ? new Sequence(roll, table) : new Sequence(first, roll, table);
            }),
            new Rule(@"Choose (?<card>target [^.]+)\. Roll a six-sided die\.(?<table>\n[\s\S]+)", (p, m) =>
            {
                if (p.ParseCards(m.Groups["card"].Value) == null) return null;
                var table = p.ParseDieTable(m.Groups["table"].Value);
                return table == null ? null : new Sequence(new RollDice(1, 6), table);
            }),
            new Rule(@"return (?<n>an?|up to two) (?<what>[a-z ]*?cards?) put into (?:a )?graveyards? this way to the battlefield under your control\.", (p, m) =>
            {
                var filter = p.ParseMoved(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options));
                var most = m.Groups["n"].Value.StartsWith("up", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                return filter == null ? null : new Script(c => SeldomPlays.ReturnBuried(c, filter, most, most > 1));
            }),
            new Rule(@"flip a coin for each opponent you have\. For each flip you win, (?<win>[^.]+)\. For each flip you lose, (?<lose>[^.]+)\.", (p, m) =>
            {
                var win = p.ParseSentence(m.Groups["win"].Value);
                p._scope.ThatPlayer = PlayerSet.Deciding;
                var lose = win == null ? null : p.ParseSentence(m.Groups["lose"].Value);
                return lose == null ? null : new ForEachPlayer(PlayerSet.Opponents, new Script(c => (FlipCoin.Flip(c) ? win : lose).Run(c)));
            }),

            // ------------------------------------------------------------ Because of something "this way"

            new Rule(@"(?<first>.+?\.) When you (?<how>discard|sacrifice|reveal|exile) (?:an? |one or more )(?<what>[a-z ]*?(?:cards?|creatures?|artifacts?|permanents?)) this way, (?<then>.+)", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                var filter = first == null ? null : p.ParseMoved(Regex.Replace(m.Groups["what"].Value, "(?<!s)s$", "", Options));
                if (filter == null) return null;
                var how = m.Groups["how"].Value.ToLowerInvariant();
                var (from, to) = how == "discard" ? (ZoneType.Hand, ZoneType.Graveyard) : how == "sacrifice" ? (ZoneType.Battlefield, ZoneType.Graveyard) : how == "reveal" ? (ZoneType.Library, ZoneType.Hand) : ((ZoneType?)null, ZoneType.Exile);
                var moved = new CardSet("the card", c => c.MovedCards.Where(o => (from == null || o.From == from) && o.To == to && (how == "sacrifice" ? o.Card.ControllerId : o.Card.OwnerId) == c.ControllerId && filter.MatchesSnapshot(o.Card, c))
                    .Select(o => c.State.TryGetCard(o.Card.CardId, out var card) ? card : null).Where(o => o != null));
                p._scope.Mention(moved);
                p._scope.ThatMuch = Amount.ThatMany;
                // "Put X counters on target creature, where X is that card's mana value": the card, and not the target that was named after it.
                p._scope.Chosen = moved;
                var text = Regex.Replace(m.Groups["then"].Value, @"(\btarget (?:creature|planeswalker|permanent|artifact|player|opponent)\b[^.]*? )that card(?='s| *\.|,)", "$1the chosen card", Options);
                var then = p.ParseWhenYouDo(text, moved);
                return then == null ? null : new Sequence(first, new Script(c =>
                {
                    var found = moved.Find(c);
                    if (found.Count == 0) return Enumerable.Empty<ChoiceRequest>();
                    c.LastAmount = found.Count;
                    c.Selected.Clear();
                    c.Selected.AddRange(found.Select(o => o.InstanceId));
                    return then.Run(c);
                }));
            }),
            new Rule(@"(?<first>.+?\.) (?<verb>Tap) each creature dealt damage this way\.(?<rest>.*)", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                return first == null ? null : p.Then(m, new Sequence(first, new TapPermanent(SeldomPlays.Hurt)));
            }),
            new Rule(@"Players dealt damage this way (?<cannot>can't cast [a-z ]+ spells) this turn\.", (p, m) =>
            {
                var rules = p.ParseStaticRules("Your opponents " + m.Groups["cannot"].Value);
                if (rules == null || rules.Any(r => r.Rule?.Type != RuleType.CannotCast)) return null;
                return new Act(c =>
                {
                    var ids = c.State.History.Skip(c.EventsBefore).Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId != null).Select(e => e.PlayerId.Value).Distinct().ToList();
                    foreach (var rule in rules)
                    {
                        var limited = new RuleChange(rule.Rule.Type) { Player = Side.Any, Cards = rule.Rule.Cards, OnlyPlayerIds = ids };
                        c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { Rule = limited }, Duration.EndOfTurn);
                    }
                });
            }),
            new Rule(@"(?<first>.+?\.) Whenever a creature dealt damage this way dies this turn, (?<then>[^.]+)\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Sequence(first, new SetUpTrigger(Wording.Capitalize(m.Groups["then"].Value) + ".", new TriggerCondition(TriggerType.Dies), then) { Cards = SeldomPlays.Hurt, IsRepeated = true, IsOnlyThisTurn = true });
            }),
            new Rule(@"you may tap any number of untapped (?<what>[A-Za-z ]+? you control)\. (?<then>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                p._scope.HasTappedSome = true;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Script(c => SeldomPlays.TapAnyNumber(c, filter)), then);
            }),
            new Rule(@"(?<who>That player|Target opponent) sacrifices (?<what>an? [a-z ,]+?)(?: of their choice)?\. If (?:they|that player|the player) can't, (?<then>[^.]+)\.(?: Then repeat this process for an? (?<two>[a-z]+)(?: and an? (?<three>[a-z]+))?\.)?", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                if (who == null) return null;
                var filters = new[] { Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options) }.Concat(new[] { "two", "three" }.Where(g => m.Groups[g].Success).Select(g => m.Groups[g].Value)).Select(p.ParsePermanents).ToList();
                p._scope.ThatPlayer = who;
                var then = filters.Contains(null) ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Script(c => SeldomPlays.SacrificeOrElse(c, who, filters, then));
            }),

            // ------------------------------------------------------------ "Instead", "if you do" and "otherwise"

            // "If that creature was a Cleric, you may draw a card. If you do, you lose 1 life."
            new Rule(@"If (?<if>[^,.]+), (?<may>you may [^.]+\. (?:If|When) you do, [^.]+\.)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var then = condition == null ? null : p.ParseEffect(Wording.Capitalize(m.Groups["may"].Value));
                return then == null ? null : new Conditional(condition, then);
            }),
            new Rule(@"Search your library for (?<one>[^.]+?)(?: and put (?:that card|those cards) into your hand)?\. If (?<if>[^,.]+), (?:instead )?(?:you may )?search your library for (?<two>an additional [A-Za-z ]+ card|[^.]+?)(?: and put (?:that card|those cards) into your hand)?\. (?:(?<reveal>Reveal (?:that card|those cards), )?put (?:it|them|that card|those cards) into your hand, then shuffle|Then shuffle)\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                if (condition == null) return null;
                Effect Search(string what)
                {
                    var many = !Regex.IsMatch(what, "^an? ", Options);
                    var shows = m.Groups["reveal"].Success ? many ? "reveal them, " : "reveal it, " : "";
                    return p.ParseSentence($"search your library for {what}, {shows}put {(many ? "them" : "it")} into your hand, then shuffle");
                }
                var one = m.Groups["one"].Value;
                var two = Regex.Replace(m.Groups["two"].Value, "^an additional (?<what>.+) card$", "up to two ${what} cards", Options);
                var (usual, instead) = (Search(one), Search(two));
                return usual == null || instead == null ? null : new Conditional(condition, instead, usual);
            }),
            new Rule(@"(?<who>Target player) mills (?<n>X|#) cards\. If (?<if>[^,.]+), that player mills twice that many cards instead\.", (p, m) =>
            {
                var (who, condition) = (p.ParsePlayers(m.Groups["who"].Value), p.ParseCondition(m.Groups["if"].Value));
                return who == null || condition == null ? null : p.With(m, n => new Mill(who, new Amount("the cards", c => n.Evaluate(c) * (condition.IsMet(c) ? 2 : 1))));
            }),
            new Rule(@"Counter target spell unless its controller pays \{X\}\. If that player doesn't, they tap all lands with mana abilities they control and lose all unspent mana\.", (p, m) =>
            {
                p._scope.UsesX = true;
                p._scope.Targets.Add(TargetSpec.Spell());
                var spell = CardSet.Target(p._scope.Targets.Count - 1);
                return new Script(c => SeldomPlays.PowerSink(c, spell));
            }),
            new Rule(@"you may exchange life totals with target opponent\. If you lost life this way, (?<then>[^.]+)\.", (p, m) =>
            {
                var exchange = p.ParseSentence("exchange life totals with target opponent");
                p._scope.ThatMuch = Amount.ThatMany;
                var then = exchange == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new OptionalMay("Exchange life totals?", new Script(c => SeldomPlays.AfterLosing(c, exchange, then)));
            }),
            new Rule(@"you may reveal your hand\. If (?<if>cards with at least (?<n>[a-z]+) different mana values are revealed this way), (?<then>[^.]+)\.", (p, m) =>
            {
                var (n, then) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), p.ParseSentence(m.Groups["then"].Value));
                return n < 1 || then == null ? null : new OptionalMay("Reveal your hand?", new Sequence(new Act(c => c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", c.Controller.Hand.Select(o => o.Name))}.")),
                    new Conditional(new Condition(m.Groups["if"].Value, c => c.Controller.Hand.Select(o => o.ManaValue).Distinct().Count() >= n), then)));
            }),
            new Rule(@"return another (?<what>[a-z]+) you control to its owner's hand\. If you do, (?<yes>[^.]+)\. Otherwise, (?<no>[^.]+)\.", (p, m) =>
            {
                var filter = p.ParsePermanents("other " + m.Groups["what"].Value + "s you control");
                var (yes, no) = (p.ParseSentence(m.Groups["yes"].Value), p.ParseSentence(m.Groups["no"].Value));
                return filter == null || yes == null || no == null ? null : new Script(c => SeldomPlays.ReturnOwnOrElse(c, filter, yes, no));
            }),
            new Rule(@"Destroy (?<what>target creature)\. If its controller has more than (?<n>[a-z]+) cards in hand, they exile cards from their hand equal to the difference\.", (p, m) =>
            {
                var (cards, n) = (p.ParseCards(m.Groups["what"].Value), ParseWord(m.Groups["n"].Value.ToLowerInvariant()));
                return cards == null || n < 1 ? null : new Sequence(new DestroyPermanent(cards), new Script(c => SeldomPlays.ExileDownTo(c, PlayerSet.ControllerOf(cards), n)));
            }),

            // ------------------------------------------------------------ Chosen first

            new Rule(@"Choose any number of target players\. (?<then>.+)", (p, m) =>
            {
                const int Most = 6;
                var start = p._scope.Targets.Count;
                for (var i = 0; i < Most; i++) p._scope.Targets.Add(Optional(TargetSpec.Player));
                p._scope.ThatPlayer = new PlayerSet("the target players", c => Enumerable.Range(start, Most).SelectMany(i => PlayerSet.Target(i).Find(c)).Distinct());
                return p.ParseEffect(m.Groups["then"].Value);
            }),
            new Rule(@"Choose target opponent\. (?<then>.+)", (p, m) =>
            {
                p._scope.Targets.Add(TargetSpec.Opponent);
                p._scope.ThatPlayer = PlayerSet.Target(p._scope.Targets.Count - 1);
                return p.ParseAboutChosen(m.Groups["then"].Value);
            }),
            new Rule(@"Choose (?<what>(?:another )?target [^.]+)\. (?<then>.+)", (p, m) =>
                p.ParseCards(m.Groups["what"].Value) is CardSet cards && p._scope.Mention(cards) != null ? p.ParseAboutChosen(m.Groups["then"].Value, cards) : null),
            new Rule(@"Choose a creature\. (?<then>.+)", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseAboutChosen(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Script(c => SeldomPlays.ChooseOne(c, CardFilter.Creature, "choose a creature")), then);
            }),
            new Rule(@"Choose a player\. That player adds (?<n>#) mana of any (?:one )?color(?: they choose)?\.", (p, m) => p.With(m, n =>
                new Sequence(new ChooseOpponent(new PlayerSet("each player", c => c.State.LivingPlayers), false), new Script(c => SeldomPlays.LetAddMana(c, ChooseOpponent.Chosen, n))))),
            new Rule(@"Look at the top (?<n>#) cards of target player's library\. Put one back and the rest into that player's graveyard\.", (p, m) =>
            {
                var who = p.ParsePlayers("target player");
                return who == null ? null : p.With(m, n => new Script(c => SeldomPlays.KeepOneOfTheirs(c, who, n)));
            }),

            // ------------------------------------------------------------ Different ones

            new Rule(@"Search your library for up to (?<n>#) (?<what>[a-z ]+? cards) with different (?<by>names|powers|mana values)(?: and (?:reveal|exile) them|, (?<put>put them onto the battlefield), then shuffle)\.(?<rest>.*)", (p, m) =>
            {
                var (filter, differ) = (p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options)), FindDifference(m.Groups["by"].Value));
                if (filter == null) return null;
                var rest = m.Groups["rest"].Value.Trim();
                if (m.Groups["put"].Success)
                {
                    p._scope.Mention(CardSet.Selected);
                    return p.With(m, n => p.Then(m, new Script(c => SeldomPlays.SearchDifferent(c, filter, n, differ, SeldomPlays.FoundCards.Enter))));
                }
                if (Regex.IsMatch(rest, @"^An opponent chooses two of those cards\. Shuffle the chosen cards into your library and put the rest into your hand\.$", Options))
                    return p.With(m, n => new Script(c => SeldomPlays.SearchDifferent(c, filter, n, differ, SeldomPlays.FoundCards.LoseTwo)));
                if (Regex.IsMatch(rest, @"^An opponent chooses one of those cards\. Shuffle that card into your library\. You may cast the other cards without paying their mana costs\. Exile ~\.$", Options))
                    return p.With(m, n => new Sequence(new Script(c => SeldomPlays.SearchDifferent(c, filter, n, differ, SeldomPlays.FoundCards.CastOthers)), new ExilePermanent(CardSet.Source)));
                return null;
            }),
            new Rule(@"Return any number of (?<what>[a-z ]*?cards) with (?:different (?<by>names|powers|mana values)|total (?<stat>mana value|power) (?<most>\d+) or less) from your graveyard to (?<to>your hand|the battlefield)\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options));
                if (filter == null) return null;
                var differ = m.Groups["by"].Success ? FindDifference(m.Groups["by"].Value) : null;
                var worth = m.Groups["stat"].Success ? m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase) ? (Func<CardInstance, int>)(o => o.Power) : o => o.ManaValue : null;
                var most = m.Groups["most"].Success ? int.Parse(m.Groups["most"].Value) : 0;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new Script(c => SeldomPlays.ReturnSome(c, filter, differ, worth, most, m.Groups["to"].Value.StartsWith("the", StringComparison.OrdinalIgnoreCase))));
            }),

            // ------------------------------------------------------------ Everybody

            new Rule(@"Each player chooses a creature type and returns any number of cards of that type from their graveyard to their hand\.", (p, m) => new Script(SeldomPlays.ReturnTribes)),
            new Rule(@"Each player chooses a party from among creatures they control, then sacrifices the rest\.", (p, m) => new Script(SeldomPlays.KeepParty)),
            new Rule(@"Each player creates an? (?<token>.+? creature token) and puts a number of \+1/\+1 counters on it equal to the total power of creatures they controlled that were exiled this way\.", (p, m) =>
            {
                var token = p.ParseTokenDefinition(m.Groups["token"].Value);
                return token == null ? null : new Script(c => SeldomPlays.CreateGrown(c, token(null)));
            }),
            new Rule(@"Each player draws cards equal to the amount of damage dealt to ~ this turn by sources they controlled\.", (p, m) => new Script(c => SeldomPlays.DrawForHurting(c))),
            new Rule(@"Each player may exile their hand and draw a number of cards equal to the amount of \{E\} paid this way\. If seven or more \{E\} was paid this way, you may play cards you own exiled this way until the end of your next turn\.", (p, m) => new Script(SeldomPlays.WheelOfPotential)),
            new Rule(@"For each nonland permanent, choose a player at random\. Then each player gains control of each permanent for which they were chosen\. Untap those permanents\.", (p, m) => new Act(SeldomPlays.Scramble)),
            new Rule(@"For each opponent, you mill a card, then return that card from your graveyard to your hand unless that player pays (?<n>\d+) life\.", (p, m) => new Script(c => SeldomPlays.MillForPrice(c, int.Parse(m.Groups["n"].Value)))),
            new Rule(@"For each player, choose friend or foe\. Each friend (?<friend>[^.]+)\. ~ deals damage to each foe equal to the number of cards in their hand\.", (p, m) =>
            {
                var chosen = new PlayerSet("each friend", c => c.Votes.Where(v => v.Choice == 1).Select(v => c.State.GetPlayer(v.PlayerId)));
                p._scope.ThatPlayer = PlayerSet.Deciding;
                var friend = p.ParseSentence("that player " + m.Groups["friend"].Value);
                return friend == null ? null : new Script(c => SeldomPlays.FriendsAndFoes(c, new ForEachPlayer(chosen, friend)));
            }),
            new Rule(@"(?:Then )?repeat the following process for each opponent in turn order\. Reveal the top card of your library\. That player may pay life equal to that card's mana value\. If they do, exile that card\. Otherwise, put it into your hand\.", (p, m) => new Script(SeldomPlays.Racket)),
            new Rule(@"(?<exile>Exile .+?)\. For each (?:of those creatures|creature exiled this way), its controller reveals cards from the top of their library until they reveal an? (?<what>[a-z ]+?) card, puts that card onto the battlefield, then (?:(?<shuffles>shuffles the rest into their library)|puts the rest on the bottom of their library in a random order)\.", (p, m) =>
            {
                var (exile, filter) = (p.ParseSentence(m.Groups["exile"].Value), p.ParsePileCards(m.Groups["what"].Value + " card"));
                return exile == null || filter == null ? null : new Sequence(exile, new Script(c => SeldomPlays.RevealReplacements(c, filter, m.Groups["shuffles"].Success)));
            }),

            // ------------------------------------------------------------ The rest

            new Rule(@"Each player loses a third of their life, (?<more>.+?)\. Round up each time\.", (p, m) => p.ParseSentence(m.Value.Substring(0, m.Value.IndexOf(". Round", StringComparison.OrdinalIgnoreCase)))),
            new Rule(@"(?:you )?reveal any number of (?<what>[A-Za-z]+ cards) from your hand\. When you do, (?<then>.+), where X is the number of cards revealed this way\.", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options));
                if (filter == null) return null;
                var before = (p._scope.X, p._scope.UsesX);
                p._scope.X = Amount.ThatMany;
                var then = p.ParseWhenYouDo(m.Groups["then"].Value + ".");
                (p._scope.X, p._scope.UsesX) = before;
                return then == null ? null : new Script(c => SeldomPlays.RevealSome(c, filter, then));
            }),
            new Rule(@"you may forage\. (?:When|If) you do, (?<then>.+)", (p, m) =>
            {
                Effect then = m.Value.IndexOf("When you do", StringComparison.OrdinalIgnoreCase) > 0 ? p.ParseWhenYouDo(m.Groups["then"].Value) : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Script(c => SeldomMoves.Forage(c, then));
            }),
            new Rule(@"Take an extra turn after this one\. Skip the untap step of that turn\.", (p, m) => new Act(c =>
            {
                c.Game.AddExtraTurn(c.ControllerId);
                c.Game.SkipNext(c.ControllerId, TurnStep.Untap, 1);
            })),
            new Rule(@"Exile enchanted creature and all Auras attached to it\. At the beginning of the next end step, return that card to the battlefield under its owner's control\. If you do, return the other cards exiled this way to the battlefield under their owners' control attached to that creature\.", (p, m) => new Script(SeldomPlays.Flicker)),
            new Rule(@"(?<how>Return|Put) target (?<what>[^.]*?card[^.]*?) (?:from (?<from>your graveyard|a graveyard|an opponent's graveyard) )(?:to|onto) the battlefield(?<under> under (?:your|their|its owner's) control)? with an? (?<type>[+-]1/[+-]1|[a-z]+) counter on it\.(?<rest>.*)", (p, m) =>
            {
                var card = p.ParseCards($"target {m.Groups["what"].Value} from {m.Groups["from"].Value}");
                if (card == null) return null;
                var isYours = !Regex.IsMatch(m.Groups["under"].Value, "their|owner", Options);
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new Script(c => SeldomPlays.ReturnWithCounter(c, card, m.Groups["type"].Value.ToLowerInvariant(), isYours)));
            }),
            new Rule(@"(?<first>.+? to the battlefield[^.]*)\. (?:It enters with (?<n>#) additional \+1/\+1 counters? on it if it's (?<if>[^.,]+)|If an? (?<if2>[a-z ]+?) enters this way, it enters with (?<n2>an|#) additional \+1/\+1 counters? on it)\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var isFirst = m.Groups["if"].Success;
                var filter = first == null ? null : p.ParsePermanents(isFirst ? Regex.Replace(m.Groups["if"].Value, "^an? ", "", Options) : m.Groups["if2"].Value);
                var n = p.ParseNumber(m.Groups[isFirst ? "n" : "n2"].Value) ?? 1;
                var it = p._scope.It ?? p._scope.That;
                return filter == null || it == null ? null : new Sequence(first, new AddCounters(new CardSet("it", c => it.Find(c).Where(o => o.Zone == ZoneType.Battlefield && filter.Matches(o, c))), CounterType.PlusOnePlusOne, n));
            })
        };

        private DieTable ParseDieTable(string text, Func<string, string> reword = null)
        {
            var results = new List<(int, int, Effect)>();
            foreach (var line in text.Trim().Split('\n'))
            {
                var row = DieRow.Match(line);
                if (!row.Success) return null;
                var (it, that, those) = (_scope.It, _scope.That, _scope.Those);
                var what = row.Groups["text"].Value;
                var effect = ParseEffect(reword == null ? what : reword(what));
                if (effect == null) return null;
                (_scope.It, _scope.That, _scope.Those) = (it, that, those);
                var from = int.Parse(row.Groups["from"].Value);
                results.Add((from, row.Groups["more"].Success ? int.MaxValue : row.Groups["to"].Success ? int.Parse(row.Groups["to"].Value) : from, effect));
            }
            return new DieTable(results);
        }
    }
}

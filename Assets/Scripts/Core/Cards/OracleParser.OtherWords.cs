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
    // Other words for what the parser knows already, and rules that several cards share: other ways to draw, cards exiled with a
    // permanent that can be played, activated abilities of other cards, and where mana came from.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] OtherMeanings = new[]
        {
            ("^(?<then>you win the game|draw a card|~ deals damage .+|draw [a-z]+ cards) if (?<if>there are .+|it was attacking|you have .+)$", "if ${if}, ${then}"),
            ("^(?<rest>.+? deals (?<n>(?:[0-9]+|X) damage)) to (?<who>target opponent|target player) and each creature (?:they control|that player controls)$", "${rest} to ${who}. ~ deals ${n} to each creature that player controls"),
            ("^(?<rest>search your library for .+? cards) with different names(?<more>, .+)$", "${rest} that have different names${more}"),
            ("^(?<rest>return .+? cards) each with (?<more>(?:mana value|power|toughness) .+)$", "${rest} with ${more}"),
            ("^put (?<one>an? [^ ]+ counters? on (?:that creature|it)) and (?<two>an? [^ ]+ counters? on .+)$", "put ${one}. Put ${two}"),
            ("^(?<rest>.+? deals .+? damage to each creature) and each (?<other>planeswalker)$", "${rest} and ${other}"),
            ("^(?<rest>(?<deal>.+? deals (?:[0-9]+|X) damage) to each [a-z ]*creature[^,]*?) and (?<other>each (?:planeswalker|player|opponent))$", "${rest}. ${deal} to ${other}"),
            ("^search your library for (?<what>.+? card), put it onto the battlefield, attach it to (?<to>.+?), then shuffle$", "search your library for ${what}, put it onto the battlefield, then shuffle. Attach it to ${to}"),
            ("^search your library for (?<what>.+? card) and put it into your graveyard$", "search your library for ${what}, put it into your graveyard"),
            ("^until end of turn, (?<rest>target [^\"]+)$", "${rest} until end of turn"),
            ("^(?<rest>.+? deals (?:[0-9]+|X) damage) to each of (?<cards>(?:up to )?[a-z]+ target .+)$", "${rest} to ${cards}"),
            ("^exile all opponents' graveyards$", "exile each opponent's graveyard"),
            ("^(?<who>each player|each opponent|target player|that player) mills cards equal to (?<x>.+)$", "${who} mills X cards, where X is ${x}"),
            ("^(?<rest>search your library for .+?), shuffle, then (?<then>.+)$", "${rest}, then shuffle. Then ${then}"),
            ("^put a number of (?<type>[^ ]+) counters on (?<it>~|it) equal to the result$", "put that many ${type} counters on ${it}"),
            ("^(?<who>target opponent|that player|each opponent) chooses (?<what>an? .+? they control) and returns it to its owner's hand$", "${who} returns ${what} to its owner's hand"),
            ("^for each (?<what>[a-z ]+?) target player controls, create a token that's a copy of that [a-z]+$", "choose target player. For each ${what} that player controls, create a token that's a copy of it"),
            ("^until end of turn, that (?<what>creature|permanent) can't be blocked by creatures your opponents control$", "that ${what} can't be blocked this turn"),
            ("^return (?<it>~|it) to the battlefield tapped and transformed under its owner's control with (?<n>[a-z]+) (?<type>[a-z]+) counters on it$", "return ${it} to the battlefield tapped and transformed under its owner's control. Put ${n} ${type} counters on ${it}"),
            ("^if a card would be put into (?<whose>your|a|an opponent's) graveyard from anywhere this turn, exile (?:it|that card) instead$", "this turn, if a card would be put into ${whose} graveyard from anywhere, exile it instead"),
            ("^look at the top (?<n>[a-z]+) cards of your library, then put one into your hand and the rest (?<where>into your graveyard|on the bottom of your library in any order|on the bottom of your library in a random order)$", "look at the top ${n} cards of your library. Put one of them into your hand and the rest ${where}"),
            ("^(?<rest>(?:you may )?(?:return|put|cast|exile|destroy) .+? with (?:mana value|power|toughness)) less than or equal to (?<x>~'s (?:power|toughness)|the number of [^,.]+? you control|the amount of life you (?:gained|lost) this turn|that damage)(?<more> from .+| to .+| onto .+| and .+)?$", "${rest} X or less${more}, where X is ${x}")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex DrawsOtherwise = new Regex(@"^(?:If you would draw a card(?<empty> while your library has no cards in it)?|(?<first>The first time you would draw a card each turn)), (?:(?<may>you may )?instead (?<does>.+)|(?<does>[^.]+?) instead\.(?<rest>.*))$", Options);
        private static readonly Regex ActivateOnlyIt = new Regex(@"^(?<start>.+ Activate only if )it(?<rest> has .+)$", Options);

        private static readonly Regex FromExileToo = new Regex(@"^You may cast ~ from (?<grave>your graveyard or from )?exile\.$", Options);

        private bool TryOtherLine(string line)
        {
            var match = DrawsOtherwise.Match(line);
            if (match.Success && !_isSpell)
            {
                var scope = _scope;
                _scope = new Scope();
                var does = ParseEffect(Capitalize(match.Groups["does"].Value) + (match.Groups["rest"].Success ? "." + match.Groups["rest"].Value : ""));
                var isUsable = does != null && _scope.Targets.Count == 0 && !_scope.UsesX;
                _scope = scope;
                if (!isUsable) return false;
                var rule = new RuleChange(RuleType.DrawsOtherwise) { Player = Side.You, Instead = does, IsChoice = match.Groups["may"].Success, OnlyWithoutLibrary = match.Groups["empty"].Success, OnlyFirstDraw = match.Groups["first"].Success };
                _behavior.Statics.Add(new StaticAbility(line) { Rule = rule });
                return true;
            }
            if (FromExileToo.Match(line) is Match exile && exile.Success)
            {
                if (exile.Groups["grave"].Success && !TryRareEntersLine("You may cast ~ from your graveyard.")) return false;
                return _behavior.IsCastFromExile = true;
            }
            match = ActivateOnlyIt.Match(line);
            return match.Success && !_isSpell && TryLine(match.Groups["start"].Value + "~" + match.Groups["rest"].Value);
        }

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly Regex HasActivated = new Regex(@"^(?<what>.+?)(?<other> that don't have the same name as (?:~|this creature))?$", Options);

        private static readonly StaticRule[] OtherStaticRules =
        {
            new StaticRule(@"If a card would be put into (?<whose>a|your|an opponent's) graveyard from anywhere, exile (?:it|that card) instead", (p, m) =>
            {
                var whose = m.Groups["whose"].Value.ToLowerInvariant();
                return Replace(m, new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Player = whose == "a" ? Side.Any : whose == "your" ? Side.You : Side.Opponent, OnlyCards = true });
            }),
            new StaticRule(@"(?<when>During your turn, |Once during each of your turns, |Once each turn, )?you may (?:play (?<cards>cards)|(?<lands>play lands and )?cast (?:an? )?(?<what>[A-Za-z, ]*?spells?)(?: from among cards)?) exiled with ~(?<free> without paying (?:their|its) mana costs?)?" +
                @"(?<life>\. If you cast a spell this way, pay life equal to its mana value rather than pay its mana cost)?(?<any>, and (?:you may spend mana as though it were mana of any (?:color|type) to cast (?:those|them|that) ?(?:spells?)?|mana of any type can be spent to cast (?:them|those spells|that spell)))?", (p, m) =>
            {
                if (p._isSpell || m.Groups["any"].Success) return null;
                var when = m.Groups["when"].Value.ToLowerInvariant();
                var isAll = m.Groups["cards"].Success;
                var spells = isAll ? null : p.ParseSpells(m.Groups["what"].Value);
                if (!isAll && spells == null) return null;
                RuleChange Create() => new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.You, Zone = ZoneType.Exile, OnlyExiledWithIt = true, IsFree = m.Groups["free"].Success, PaysLifeInstead = m.Groups["life"].Success, IsOncePerTurn = when.StartsWith("once", StringComparison.Ordinal)
                };
                var rules = new List<StaticAbility>();
                var first = Create();
                (first.ForSpells, first.ForLands, first.Cards) = (true, isAll, spells?.Filter);
                rules.Add(Rules(m, first));
                if (m.Groups["lands"].Success)
                {
                    if (first.IsOncePerTurn) return null;
                    var second = Create();
                    second.ForLands = true;
                    rules.Add(Rules(m, second));
                }
                if (when.Contains("your turn")) foreach (var rule in rules) rule.Condition = Condition.YourTurn;
                return rules;
            }),
            new StaticRule(@"You may pay (?<cost>(?:\{[^{}E]+\})+) rather than pay the mana cost for (?<what>(?:[a-z ]+ )?spells) you cast", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : new[] { ZoneType.Hand, ZoneType.Command }.Select(zone =>
                    Rules(m, new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = zone, ForSpells = true, InsteadOfMana = ManaCost.Parse(m.Groups["cost"].Value), Cards = spells.Value.Filter }));
            }),
            new StaticRule(@"(?<when>Once each turn|Once during each of your turns), you may cast an? (?<what>[a-z ]+ spell) by paying life equal to its mana value rather than paying its mana cost", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                if (spells == null) return null;
                var rule = Rules(m, new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Hand, ForSpells = true, PaysLifeInstead = true, IsOncePerTurn = true, Cards = spells.Value.Filter });
                if (m.Groups["when"].Value.Contains("your")) rule.Condition = Condition.YourTurn;
                return new[] { rule };
            }),
            new StaticRule(@"(?<who>.+?) (?:has|have) all (?<kind>activated|loyalty) abilities of (?<all>all |each )?(?<what>.+)", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                var part = HasActivated.Match(m.Groups["what"].Value);
                var what = part.Groups["what"].Value;
                Func<EffectContext, IEnumerable<CardInstance>> find;
                if (Regex.IsMatch(what, "^(?:the exiled card|the exiled cards)$", Options)) find = c => FindExiledWith(c);
                else
                {
                    var noun = p.ParseNoun(what);
                    if (noun == null || noun.IsSpell || noun.HasOpenLimit) return null;
                    var filter = noun.Filter;
                    if (!noun.IsCard) find = c => c.State.Battlefield.Where(o => filter.Matches(o, c));
                    else if (noun.HasZone) find = c => c.State.Cards.Where(o => o.Zone == noun.Zone && !o.IsFaceDown && filter.Matches(o, c));
                    else return null;
                }
                var (differs, isLoyalty) = (part.Groups["other"].Success, m.Groups["kind"].Value.Equals("loyalty", StringComparison.OrdinalIgnoreCase));
                return new[]
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = subject, Cards = cards,
                        Change = new Modification { ActivatedOf = c => find(c).Where(o => o != c.Affected && (!differs || o.HasOtherNameThan(c.Source))), OnlyLoyaltyOf = isLoyalty }
                    }
                };
            })
        };

        // ---------------------------------------------------------------- Conditions, amounts and events

        private static readonly Regex HasManyCounters = new Regex(@"^there are (?<n>[a-z]+) or more (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters on (?:it|~)$", Options);
        private static readonly Regex UnspentMana = new Regex(@"^(?:you have (?<n>[a-z]+) or more )?unspent (?:(?<color>white|blue|black|red|green) )?mana(?: you have)?$", Options);
        private static readonly Regex PaidByCreatures = new Regex(@"^(?:(?<n>[a-z]+) or more )?mana from (?<what>creatures?|a treasure|a creature|treasures) was spent to cast (?:it|that spell)$", Options);
        private static readonly Regex WithManaOfThis = new Regex(@"^(?<rest>you cast .+?) using mana (?:produced by|from) ~$", Options);

        private static readonly Regex OpponentDid = new Regex(@"^an opponent (?:has )?(?:cast (?<cast>[a-z]+) or more spells|drawn (?<drew>[a-z]+) or more cards) this turn$", Options);

        private Condition ParseOtherCondition(string text)
        {
            var did = OpponentDid.Match(text);
            if (did.Success)
            {
                var (type, least) = did.Groups["cast"].Success ? (TriggerType.CastSpell, ParseWord(did.Groups["cast"].Value.ToLowerInvariant())) : (TriggerType.DrawsCard, ParseWord(did.Groups["drew"].Value.ToLowerInvariant()));
                return least < 1 ? null : new Condition(text, c => c.State.LivingPlayers.Any(p => p.PlayerId != c.ControllerId && c.State.History.Count(e => e.Type == type && e.PlayerId == p.PlayerId) >= least));
            }
            if (Regex.IsMatch(text, "^(?:it|that creature|that permanent) was attacking$", Options)) return new Condition(text, c => c.Trigger?.Snapshot?.Attacks.IsNone == false);
            var match = HasManyCounters.Match(text);
            if (match.Success && (_scope.It == null || _scope.It.Text == CardSet.Source.Text))
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var type = match.Groups["type"].Success ? match.Groups["type"].Value.ToLowerInvariant() : null;
                return n < 1 ? null : new Condition(text, c => (type == null ? c.Remember(c.Source).Counters.Values.Sum() : c.Remember(c.Source).Counters.TryGetValue(type, out var count) ? count : 0) >= n);
            }
            match = UnspentMana.Match(text);
            if (match.Success && match.Groups["n"].Success && ParseOtherAmount(Regex.Replace(text, "^you have [a-z]+ or more ", "", Options)) is Amount mana)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => mana.Evaluate(c) >= n);
            }
            if (Regex.IsMatch(text, "^no opponent has more life than that player$", Options) && _scope.ThatPlayer is PlayerSet rich)
            {
                return new Condition(text, c => rich.Find(c).Any(p => c.State.LivingPlayers.All(o => o.PlayerId == c.ControllerId || o.Life <= p.Life)));
            }
            match = PaidByCreatures.Match(text);
            if (match.Success)
            {
                var n = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 1;
                var isCreature = match.Groups["what"].Value.IndexOf("creature", StringComparison.OrdinalIgnoreCase) >= 0;
                return n < 1 ? null : new Condition(text, c => (c.Trigger?.Item ?? c.Item)?.Payment.Count(u => isCreature ? u.IsFromCreature : u.IsFromTreasure) >= n);
            }
            return null;
        }

        private static readonly Regex PlusSome = new Regex(@"^(?<n>one|two|three|four|five|six|\d+) plus (?<rest>the .+)$", Options);

        /// <summary>What happened this turn, for "for each ...".</summary>
        private static Amount ParseTurnCount(string text)
        {
            if (Regex.IsMatch(text, "^permanents? sacrificed this turn$", Options)) return new Amount(text, c => c.State.History.Count(e => e.Type == TriggerType.Sacrificed));
            if (Regex.IsMatch(text, "^opponents? you attacked this turn$", Options))
            {
                return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.Attacks && e.DoneTo is int id && id != c.ControllerId && e.Snapshot?.ControllerId == c.ControllerId).Select(e => e.DoneTo).Distinct().Count());
            }
            if (Regex.IsMatch(text, "^other spells? cast this turn$", Options)) return new Amount(text, c => c.State.History.Count(e => e.Type == TriggerType.CastSpell && (c.Item == null || e.Item != c.Item)));
            return null;
        }

        /// <summary>"The player or planeswalker it's attacking".</summary>
        private Effect ParseDamageToAttacked(Amount amount, string to)
        {
            if (!AttackedByIt.IsMatch(to)) return null;
            var attacker = _scope.It ?? _scope.That;
            if (attacker == null) return null;
            // An attacker that has left combat still counts for what it was attacking.
            GameTarget Find(EffectContext c) => attacker.Recall(c).FirstOrDefault() is CardInstance card ? c.Remember(card).Attacks : GameTarget.None;
            return new DealDamage(amount, new CardSet("what it attacks", c => Find(c).CardId is int id ? new[] { c.State.GetCard(id) }.Where(card => card.Zone == ZoneType.Battlefield) : Array.Empty<CardInstance>()),
                new PlayerSet("the player it attacks", c => Find(c).PlayerId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>()));
        }

        private static readonly Regex AttackedByIt = new Regex("^the player or planeswalker (?:it's|that creature is) attacking$", Options);

        private Amount ParseOtherAmount(string text)
        {
            if (Regex.IsMatch(text, "^your Ring-bearer's power$", Options)) return new Amount(text, c => c.Controller.RingBearer?.Power ?? 0);
            var match = PlusSome.Match(text);
            if (match.Success)
            {
                var rest = ParseExpression(match.Groups["rest"].Value);
                var more = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return rest == null || more < 1 ? null : new Amount(text, c => rest.Evaluate(c) + more);
            }
            match = UnspentMana.Match(text);
            if (!match.Success || match.Groups["n"].Success) return null;
            if (!match.Groups["color"].Success) return new Amount(text, c => c.Controller.ManaPool.Total);
            return ManaCost.TryParseColor(match.Groups["color"].Value, out var color) ? new Amount(text, c => c.Controller.ManaPool[color]) : null;
        }

        private List<TriggerCondition> ParseManaEvent(string text)
        {
            var match = WithManaOfThis.Match(text);
            if (match.Success) return Demand(ParseEvent(match.Groups["rest"].Value), (e, c) => e.Item?.Payment.Any(u => u.From == c.Source) == true);
            match = Regex.Match(text, "^damage is dealt to (?<who>.+)$", Options);
            return match.Success ? ParseEvent(match.Groups["who"].Value + " is dealt damage") : null;
        }

        /// <summary>"With mana value less than or equal to ~'s power", and other numbers that something says.</summary>
        private bool AddOtherQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            if (text.EndsWith(" an opponent owns", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add((card, c) => card.OwnerId != c.ControllerId);
                text = text.Substring(0, text.Length - " an opponent owns".Length);
                return true;
            }
            var match = ComparedTo.Match(text);
            if (!match.Success) return false;
            var number = ParseExpression(match.Groups["x"].Value);
            if (number == null) return false;
            var (what, how) = (match.Groups["what"].Value.ToLowerInvariant(), match.Groups["how"].Value.ToLowerInvariant());
            conditions.Add((card, c) =>
            {
                var own = what == "power" ? card.Power : what == "toughness" ? card.Toughness : card.ManaValue;
                var other = number.Evaluate(c);
                return how == "less than" ? own < other : how == "greater than" ? own > other : how.StartsWith("less", StringComparison.Ordinal) ? own <= other : own >= other;
            });
            text = match.Groups["rest"].Value;
            return true;
        }

        private static readonly Regex ComparedTo = new Regex(@"^(?<rest>.+?) with (?<what>mana value|power|toughness) (?<how>less than or equal to|greater than or equal to|less than|greater than) (?<x>~'s (?:power|toughness)|your life total|the number of .+? you control)$", Options);

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex NextAttack = new Regex(@"^when you next attack this turn, (?<then>.+)$", Options);
        private static readonly Regex OthersMana = new Regex(@"^(?<who>target player|target opponent|a player of your choice|that player|each player) adds (?:one mana of (?<any>any color)|(?<mana>(?:\{[WUBRGC]\})+))$", Options);
        private static readonly Regex ExilesMarked = new Regex(@"^exile (?<what>(?:it|that card)(?: from (?:your|their|that player's) graveyard)?|~|(?:up to one )?target [^,.]+?) with (?<n>an?|two|three|four) (?<type>[a-z]+) counters? on it$", Options);
        private static readonly Regex MovesOne = new Regex(@"^move (?:a|one) (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counter from (?<from>~|(?:another )?target .+?) (?:on)?to (?<to>~|that creature|(?:a second |another )?target .+)$", Options);
        private static readonly Regex MayPutOnOwn = new Regex(@"^(?<who>each player|each opponent) may put (?<n>an?|two|three) (?<type>[+-]1/[+-]1|[a-z]+) counters? on an? (?<what>[a-z ]+?) they control$", Options);
        private static readonly Regex PutsExiled = new Regex(@"^(?<may>you may )?put an? (?<what>(?:[a-z]+ )?card) exiled with ~ (?<where>onto the battlefield under your control(?<attacks> tapped and attacking)?|into its owner's (?:graveyard|hand))$", Options);
        private static readonly Regex PutsAllExiled = new Regex(@"^(?<rest>put each .+? onto the battlefield under your control) with an? (?<type>[^ ]+) counter on it$", Options);
        private static readonly Regex AnyGraveyards = new Regex(@"^until end of turn, you may cast (?<what>[a-z ]+ spells) from any graveyard$", Options);

        private static readonly Regex ReturnsOwn = new Regex(@"^(?<who>target opponent|target player|that player|each opponent|each player|defending player) returns? (?<n>an?|two|three) (?<what>[a-z ]+?) they control to (?:its|their) owner's hand$", Options);

        private static readonly Regex GivesControl = new Regex(@"^(?<who>target opponent|target player|that player) gains control of (?<cards>(?:another )?target .+?|~|it|that [a-z]+)(?<now> until end of turn)?$", Options);
        private static readonly Regex UntilNextTurn = new Regex(@"^until your next turn, (?<rest>when(?:ever)? .+)$", Options);
        private static readonly Regex CastsLater = new Regex(@"^you may cast (?<what>target [^.]*?cards?(?: with [^.]*?)? (?:from|in) (?:your|a|an opponent's|that player's) graveyard)(?<now> this turn)?$", Options);

        private static readonly Regex TwoPartEmblem = new Regex(@"^you get an emblem with ""(?<one>[^""]+)"" and ""(?<two>[^""]+)""$", Options);

        private static readonly Regex AttachesTo = new Regex("^attach (?:it|that Equipment|that Aura) to an? (?<to>(?!target ).+)$", Options);

        private Effect ParseOtherClause(string text)
        {
            // Both the Equipment and the creature are chosen as this happens, so one choice may not replace the other.
            if (AttachesTo.Match(text) is var attaches && attaches.Success)
            {
                var (what, to) = (ParseCards("it"), ParsePermanents(attaches.Groups["to"].Value));
                return what == null || to == null ? null : new Script(c => OtherScripts.AttachToOne(c, what, to));
            }
            var match = NextAttack.Match(text);
            if (match.Success)
            {
                var outer = _scope;
                _scope = new Scope { X = outer.X };
                var events = ParseEvent("you attack");
                var then = events?.Count == 1 ? ParseClause(match.Groups["then"].Value) : null;
                var isUsable = then != null && _scope.Targets.Count == 0;
                _scope = outer;
                return !isUsable ? null : new SetUpTrigger(Capitalize(match.Groups["then"].Value) + ".", events[0], then) { IsOnlyThisTurn = true };
            }
            match = GivesControl.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                var cards = who == null ? null : ParseCards(match.Groups["cards"].Value);
                var duration = match.Groups["now"].Success ? Duration.EndOfTurn : Duration.Permanent;
                return cards == null ? null : new GainControl(cards, duration) { Who = who };
            }
            match = UntilNextTurn.Match(text);
            if (match.Success && ParseUntilWhenever(Regex.Replace(match.Groups["rest"].Value, "^when(?:ever)? ", "", Options), text) is SetUpTrigger later)
            {
                later.Lasts = Duration.UntilYourNextTurn;
                return later;
            }
            match = CastsLater.Match(text);
            if (match.Success)
            {
                var cards = ParseCards(match.Groups["what"].Value);
                if (cards == null) return null;
                if (!match.Groups["now"].Success) return new CastNow(cards) { IsFree = false };
                return _scope.Permission = new AllowPlaying(cards, Duration.EndOfTurn) { OnlySpells = true };
            }
            match = TwoPartEmblem.Match(text);
            if (match.Success && IsYou) return CreateEmblemOf(match.Groups["one"].Value + "\n" + match.Groups["two"].Value) is CardDefinition emblem ? new CreateEmblem(emblem) : null;
            match = OthersMana.Match(text);
            if (match.Success)
            {
                var isChoice = match.Groups["who"].Value.StartsWith("a player", StringComparison.OrdinalIgnoreCase);
                var who = isChoice ? ChooseOpponent.Chosen : ParsePlayers(match.Groups["who"].Value);
                if (who == null) return null;
                var mana = match.Groups["any"].Success ? null : ParseMana(match.Groups["mana"].Value);
                var add = new Script(c => OtherScripts.GiveMana(c, who, mana));
                return isChoice ? new Sequence(new ChooseOpponent(new PlayerSet("each player", c => c.State.LivingPlayers), false), add) : (Effect)add;
            }
            match = ExilesMarked.Match(text);
            if (match.Success)
            {
                var (n, type) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["type"].Value.ToLowerInvariant());
                if (BuriedCard.IsMatch(match.Groups["what"].Value))
                {
                    // A card that was in exile before gets no counter.
                    var buried = ParseCards(match.Groups["what"].Value);
                    return buried == null ? null : new Act(c =>
                    {
                        var found = buried.Find(c);
                        c.Game.MoveCards(found.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
                        OtherScripts.MarkExiled(c, new CardSet(buried.Text, _ => found), type, n);
                    }) { Needs = buried.IsThere };
                }
                var exile = ParseClause("exile " + match.Groups["what"].Value);
                var cards = _scope.It ?? _scope.That;
                if (exile == null || cards == null) return null;
                return new Sequence(exile, new Act(c => OtherScripts.MarkExiled(c, cards, type, n)));
            }
            match = MovesOne.Match(text);
            if (match.Success)
            {
                var from = match.Groups["from"].Value == "~" ? CardSet.Source : ParseCards(match.Groups["from"].Value);
                if (from == null) return null;
                var target = match.Groups["to"].Value;
                var to = target == "~" ? CardSet.Source : target.StartsWith("a second", StringComparison.OrdinalIgnoreCase) ? ParseSecondTarget(target) : ParseCards(target);
                return to == null ? null : new MoveCounter(from, to) { Type = match.Groups["type"].Success ? match.Groups["type"].Value.ToLowerInvariant() : null };
            }
            match = MayPutOnOwn.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                var filter = ParsePermanents(match.Groups["what"].Value);
                if (who == null || filter == null || filter.Side != Side.Any) return null;
                var (n, type) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["type"].Value);
                _scope.Mention(CardSet.Selected);
                return new Script(c => OtherScripts.EachMayGrow(c, who, filter, type, n));
            }
            match = PutsExiled.Match(text);
            if (match.Success && !_isSpell && IsYou)
            {
                var noun = ParseNoun(match.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit) return null;
                var where = match.Groups["where"].Value;
                var zone = where.StartsWith("onto", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : where.EndsWith("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard;
                var isOptional = match.Groups["may"].Success;
                _scope.Mention(CardSet.Selected);
                var attacks = match.Groups["attacks"].Success;
                var take = new Script(c => OtherScripts.TakeExiledWith(c, noun.Filter, zone, isOptional, attacks));
                return attacks ? new Sequence(take, new JoinAttack(CardSet.Selected)) : (Effect)take;
            }
            match = PutsAllExiled.Match(text);
            if (match.Success)
            {
                var put = ParseClause(match.Groups["rest"].Value);
                var type = match.Groups["type"].Value;
                return put == null ? null : new Sequence(put, new Act(c =>
                {
                    foreach (var card in c.MovedCards.Where(x => x.To == ZoneType.Battlefield).Select(x => c.State.GetCard(x.Card.CardId)).Where(o => o.Zone == ZoneType.Battlefield).Distinct().ToList()) c.Game.AddCounters(card.InstanceId, type, 1);
                }));
            }
            match = AnyGraveyards.Match(text);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                return spells == null ? null : new ChangeRules(new[]
                {
                    new StaticAbility(text) { Rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Graveyard, ForSpells = true, Cards = spells.Value.Filter, OfAnyOwner = true } }
                }, Duration.EndOfTurn);
            }
            match = ReturnsOwn.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                var filter = who == null ? null : ParsePermanents(match.Groups["what"].Value);
                if (filter == null || filter.Side != Side.Any) return null;
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                _scope.Mention(CardSet.Selected);
                return new Script(c => OtherScripts.ReturnOwn(c, who, filter, n));
            }
            if (Regex.IsMatch(text, "^double the amount of each type of unspent mana you have$", Options))
            {
                return new Act(c =>
                {
                    foreach (var unit in c.Controller.ManaPool.Units.ToList()) c.Game.AddMana(c.ControllerId, new[] { unit.Type });
                });
            }
            return null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] OtherPassages =
        {
            // The quotation marks may stand before or after "until end of turn".
            new Rule(@"(?:(?<first>Until end of turn), )?(?<who>target [^""]+?|it|that creature) (?:(?<stats>gets [+-]\w+/[+-]\w+) and )?gains (?:(?<words>[a-z ,]+?),? and )?""(?<text>[^""]+?)\.?""(?<last> until end of turn\.)?(?<rest>.*)", (p, m) =>
            {
                if (m.Groups["first"].Success == m.Groups["last"].Success || !(m.Groups["stats"].Success || m.Groups["words"].Success || m.Groups["first"].Success)) return null;
                var steps = new List<Effect>();
                var who = m.Groups["who"].Value;
                if (m.Groups["stats"].Success || m.Groups["words"].Success)
                {
                    var plain = string.Join(" and ", new[] { m.Groups["stats"].Value, m.Groups["words"].Success ? "gains " + m.Groups["words"].Value : "" }.Where(t => t.Length > 0));
                    steps.Add(p.ParseSentence($"{who} {plain} until end of turn"));
                    who = "it";
                }
                if (steps.Contains(null)) return null;
                steps.Add(p.ParseSentence($"{who} gains \"{m.Groups["text"].Value}\" until end of turn"));
                return steps.Contains(null) ? null : p.Then(m, new Sequence(steps.ToArray()));
            }),
            new Rule(@"You may cast (?<what>target [^.]*?cards?(?: with [^.]*?)? from (?:your|that player's|a|an opponent's) graveyard)(?<free> without paying its mana cost)?\. If that (?:spell|card) would be put into (?:your|a) graveyard(?: this turn)?, exile it instead\.(?<rest>.*)", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["what"].Value);
                return cards == null ? null : p.Then(m, new CastNow(cards) { ExilesAfterwards = true, IsFree = m.Groups["free"].Success });
            }),
            new Rule(@"Choose (?<cards>up to [a-z]+ target [^.]+)\. (?<each>For each of them, )?(?<then>.+)", (p, m) =>
            {
                if (p.ParseCards(m.Groups["cards"].Value) == null) return null;
                var then = m.Groups["then"].Value;
                return p.ParseEffect(m.Groups["each"].Success ? Capitalize(Regex.Replace(then, @"a copy of that [a-z]+\b", "a copy of each of those creatures", Options)) : then);
            }),
            new Rule(@"Choose (?:a|target) player\. (?<then>.+)", (p, m) =>
            {
                p._scope.ThatPlayer = ChooseOpponent.Chosen;
                if (m.Value.StartsWith("Choose target", StringComparison.OrdinalIgnoreCase))
                {
                    p._scope.Targets.Add(TargetSpec.Player);
                    p._scope.ThatPlayer = PlayerSet.Target(p._scope.Targets.Count - 1);
                    return p.ParseEffect(m.Groups["then"].Value);
                }
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new ChooseOpponent(new PlayerSet("each player", c => c.State.LivingPlayers), false), then);
            })
        };
    }
}

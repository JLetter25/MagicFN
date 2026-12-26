#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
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
    // Ability words that a dozen cards or fewer have: kinship, radiance, chroma, grandeur and federation. And what players have done with their
    // spells and abilities: whether they have faced a dilemma (700.17) or committed a crime (700.13).
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] AbilityWordRewords = new[]
        {
            (@"\bfor every (?=(?:two|three|four|five|six|seven|eight|nine|ten) )", "for each "),
            (@"\b([Ii]f) (?:his|her) (?=(?:power|toughness) is )", "$1 ~'s "),
            (@"\b([Tt]arget player can't cast spells this turn), and creatures that player controls (can't [^.]+)\.", "$1. Creatures that player controls $2."),
            (@"\b([Tt]arget player returns) a creature (they control to its owner's hand), then repeats this process for an artifact, an enchantment, and a land\.",
                "$1 a creature $2. That player returns an artifact $2. That player returns an enchantment $2. That player returns a land $2."),
            (@"\bthe cards you revealed this way\b", "those cards"),
            (@"\bput (the exiled cards) onto (the battlefield under their owners' control)\b", "return $1 to $2"),
            (@"^(?:~|This spell) has flash as long as ([^.""]+)\.$", "You may cast ~ as though it had flash if $1."),
            (@"^(?:If|As long as) ([^,.""]+), you may cast ~ as though it had flash\.$", "You may cast ~ as though it had flash if $1."),
            (@"^([^,.""]+ can't be blocked) if ([^.""]+)\.$", "$1 as long as $2."),
            (@"^(Whenever (?:an?|another|one or more) [^,.""]+?) enters? under an opponent's control, if ", "$1 an opponent controls enters, if "),
            // A list has commas of its own, so the condition goes to the end.
            (@"(?<=^|\. )If (you control an? (?:[a-z]+, ){2,}or [a-z]+), ([^,.""]+)\.", "$2 if $1."),
            // To detain a permanent is just that (701.35a).
            (@"\bUntil your next turn, (target [^,.""]+?) can't attack or block and its activated abilities can't be activated\.", "Detain $1."),
            // Nobody is asked about what cannot transform (701.27d).
            (@"\bIf it's a double-faced card, you may transform it\.", "You may transform it."),
            (@"\bone of the ((?:[a-z]+ )*card)s revealed this way\b", "a $1 from among them"),
            (@"\b(each (?:opponent|player) puts) the other cards they revealed this way\b", "$1 the rest"),
            // Fading (702.32) and others that keep cards for a while.
            (@"\beach player returns all cards they own exiled with (?:~|it) to the battlefield\.", "return all cards exiled with ~ to the battlefield under their owners' control."),
            (@"\beach player returns to their hand all cards they own exiled with (?:~|it)\.", "return all cards exiled with ~ to their owners' hands."),
            // What enters at the same moment is never counted (614.12).
            (@"\b(for each [^.]+? among [^.]+? you) already control\b", "$1 control")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Costs

        /// <summary>Grandeur: "Discard another card named ~". The name is the one in the text, whatever the permanent is called by now.</summary>
        private bool AddGrandeurCost(Cost cost, string part)
        {
            if (cost.DiscardCount > 0 || !Regex.IsMatch(part, "^discard another card named ~$", Options)) return false;
            var name = _name;
            cost.Discard = new CardFilter("another card named " + name) { Where = (card, c) => card != c.Source && card.IsNamed(name) };
            cost.DiscardCount = 1;
            return true;
        }

        // ---------------------------------------------------------------- Whole passages

        private static readonly Rule[] AbilityWordPassages =
        {
            // Kinship. The card stays on top of the library, unless it is played.
            new Rule(@"you may look at the top card of your library\. If it shares a creature type with ~, you may reveal it\. If you do, (?<then>.+)", (p, m) =>
            {
                p._scope.It = p._scope.This;
                p._scope.That = CardSet.Selected;
                var then = p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value));
                return then == null ? null : new Script(c => AbilityWordScripts.Kinship(c, then));
            }),
            new Rule(@"Reveal any number of (?<what>[a-z ]*?cards) (?:in|from) your hand\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options));
                if (filter == null) return null;
                p._scope.HasPile = true;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new Script(c => AbilityWordScripts.RevealAnyNumber(c, filter)));
            }),
            // The same as with "instead" at the end.
            new Rule(@"(?<first>.+?\.) If (?<if>(?![^,.]*\bwould\b)[^,.]+), instead (?<then>[^.""]+)\.", (p, m) => p.ParseEffect($"{m.Groups["first"].Value} If {m.Groups["if"].Value}, {m.Groups["then"].Value} instead."))
        };

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] AbilityWordSentences =
        {
            new Rule("(?:you may )?play that card without paying its mana cost", (p, m) => p._scope.That is CardSet card ? new CastNow(card) { IncludesLands = true } : null),
            new Rule("exile all cards (?:from|in) your hand face down", (p, m) =>
            {
                var hand = p.ParseCards("each card in your hand");
                if (hand == null) return null;
                // "Those cards" are the ones that were exiled, and not what is in the hand by then.
                p._scope.Mention(CardSet.Selected);
                return new ExileFaceDown(hand);
            }),
            // "Other" than the ones that were exiled just before.
            new Rule("put all other cards you own exiled with ~ into your hand", (p, m) => new Act(c => c.Game.MoveCards(CardSet.ExiledWithSource.Find(c)
                .Where(card => card.OwnerId == c.ControllerId && !c.Selected.Contains(card.InstanceId)).Select(card => card.InstanceId).ToList(), ZoneType.Hand))),
            // What gave the ability deals the damage, and not the creature that has it (201.5a).
            new Rule("the permanent named (?<giver>.+?) deals (?<n>#) damage to (?<to>.+)", (p, m) => p.With(m, n =>
            {
                var damage = p.ParseDamage(n, m.Groups["to"].Value) as DealDamage;
                if (damage != null) damage.From = ParseGiver(m.Groups["giver"].Value);
                return damage;
            })),
            new Rule("the permanent named (?<giver>.+?)'s controller sacrifices it and draws a card", (p, m) =>
            {
                var giver = ParseGiver(m.Groups["giver"].Value);
                return new Script(c => AbilityWordScripts.SacrificeAndDraw(c, giver));
            }),
            new Rule("that creature's controller gains control of the permanent named (?<giver>.+?) unless it was unattached from an? (?<type>[A-Z][a-z]+)", (p, m) =>
            {
                var type = m.Groups["type"].Value;
                return p.FindMeant("that creature") is CardSet creature && ParseType(type) != null
                    ? new Conditional(new Condition($"it was not unattached from a {type}", c => !c.Remember(c.Source).Looks.HasType(type)),
                        new GainControl(ParseGiver(m.Groups["giver"].Value), Duration.Permanent) { Who = PlayerSet.ControllerOf(creature) })
                    : null;
            }),
            // Two targets of which the second belongs to the first. "Instead", with other numbers, is about the same two.
            new Rule("(?:~|it) deals (?<n>#|X) damage to target (?<who>player|opponent) or planeswalker and (?<two>#|X) damage to (?<upto>up to one )?target creature that player or that planeswalker's controller controls", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                var isOpponent = m.Groups["who"].Value.Equals("opponent", StringComparison.OrdinalIgnoreCase);
                p._scope.Targets.Add(new TargetSpec(isOpponent ? "target opponent or planeswalker" : "target player or planeswalker", new CardFilter("planeswalker", "Planeswalker")) { Players = isOpponent ? Side.Opponent : Side.Any });
                p._scope.Targets.Add(new TargetSpec("target creature that player or that planeswalker's controller controls", new CardFilter("creature", "Creature")
                {
                    // While targets are still chosen, FitsAfter decides which ones go together.
                    Where = (card, c) => (c.Item == null && c.Targets.Count <= first) || card.ControllerId == FindPlayerOf(c.Targets[first], c.State)
                })
                {
                    IsOptional = m.Groups["upto"].Success,
                    FitsAfter = (target, before, state) => target.CardId is int id && before.Count > first && state.GetCard(id).ControllerId == FindPlayerOf(before[first], state)
                });
                p._scope.Mention(CardSet.Target(first + 1));
                return p.HitBoth(m, first);
            }),
            new Rule("(?:~|it) deals (?<n>#|X) damage to that player or planeswalker and (?<two>#|X) damage to that creature", (p, m) =>
            {
                var first = p._scope.Targets.Count - 2;
                return first >= 0 && p._scope.Targets[first].Players != null && p._scope.Targets[first + 1].FitsAfter != null ? p.HitBoth(m, first) : null;
            }),
            new Rule("(?<cards>target .+?|other creatures|creatures (?:that player controls|your opponents control)) can't attack this turn", (p, m) =>
            {
                var who = m.Groups["cards"].Value;
                Modification Stay(EffectContext c) => new Modification { Keywords = new[] { Keyword.CannotAttack } };
                if (who.StartsWith("target", StringComparison.OrdinalIgnoreCase)) return p.On(m, cards => new ChangeUntilEot(cards, Stay));
                // It changes the rules and not the creatures, so it counts for those that come later as well (611.2c).
                if (who.StartsWith("other", StringComparison.OrdinalIgnoreCase))
                {
                    var one = p._scope.That;
                    return one == null ? null : new Script(c => AbilityWordScripts.OthersCannotAttack(c, one));
                }
                var players = who.EndsWith("opponents control", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : p.ParsePlayers("that player");
                return players == null ? null : new Script(c => AbilityWordScripts.TheirsCannotAttack(c, players));
            })
        };

        /// <summary>The player whom a target is about: the target itself, or whoever controls the planeswalker.</summary>
        private static int? FindPlayerOf(GameTarget target, GameState state) => target.PlayerId ?? (target.CardId is int id ? state.GetCard(id).ControllerId : (int?)null);

        /// <summary>Damage to two targets at the same moment. When one of them is not legal any more, the other is still hit.</summary>
        private Effect HitBoth(Match m, int first)
        {
            var (one, two) = (ParseNumber(m.Groups["n"].Value), ParseNumber(m.Groups["two"].Value));
            return one == null || two == null ? null : new Act(c => c.Game.DealDamage(c.Source.InstanceId,
                new[] { (c.Targets[first], one.Evaluate(c)), (c.Targets[first + 1], two.Evaluate(c)) }.Where(h => !h.Item1.IsNone).ToList()));
        }

        // ---------------------------------------------------------------- Cards

        private static readonly Reading<CardSet>[] AbilityWordCards =
        {
            // Radiance. There is only one target, and the others are found when it happens. What is colorless shares a color with nothing.
            new Reading<CardSet>("(?<one>target (?<what>[a-z]+)) and each other (?<other>[a-z]+) that shares a color with it", (p, m) =>
            {
                var others = p.ParsePermanents(m.Groups["other"].Value);
                var one = others == null || m.Groups["what"].Value != m.Groups["other"].Value ? null : p.ParseCards(m.Groups["one"].Value);
                return one == null ? null : p._scope.Mention(new CardSet(m.Value, c => AbilityWordScripts.Radiate(c, one, others)));
            })
        };

        // ---------------------------------------------------------------- Numbers

        /// <summary>How many mana symbols of a color there are in the mana cost of a card. A hybrid symbol of two colors is one of each.</summary>
        private static int CountSymbols(CardCharacteristics face, ManaType color) => face?.ManaCost?.Symbols.Count(s => s.Types.Contains(color)) ?? 0;

        private static readonly Reading<Amount>[] AbilityWordAmounts =
        {
            // Chroma. Only mana costs count, and not the symbols in the text of a card.
            new Reading<Amount>("the number of (?<color>white|blue|black|red|green) mana symbols? in (?:the mana costs? of (?<cards>.+)|(?<those>those cards' mana costs|the sacrificed creature's mana cost))", (p, m) =>
            {
                var color = ParseColor(m.Groups["color"].Value).Value;
                if (m.Groups["those"].Value.StartsWith("the sacrificed", StringComparison.OrdinalIgnoreCase))
                {
                    return new Amount(m.Value, c => c.Paid.Where(o => o.Kind == CostKind.Sacrifice).Sum(o => CountSymbols(o.Card.Face, color)));
                }
                var cards = m.Groups["cards"].Value;
                if (m.Groups["those"].Success || Regex.IsMatch(cards, "^(?:the revealed|those) cards$", Options))
                {
                    return p._scope.HasPile ? new Amount(m.Value, c => c.Pile?.All.Sum(o => CountSymbols(o.Face, color)) ?? 0) : null;
                }
                var noun = p.ParseNoun(cards);
                return noun == null || noun.IsSpell || (noun.IsCard && !noun.HasZone) ? null : new Amount(m.Value, c => noun.Filter.FindIn(noun.Zone, c).Sum(o => CountSymbols(o.Face, color)));
            }),
            // Federation. A creature of every type has all of them.
            new Reading<Amount>("the number of creature types? among (?<cards>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["cards"].Value);
                return filter == null ? null : new Amount(m.Value, c =>
                {
                    var found = filter.FindIn(ZoneType.Battlefield, c).Select(o => o.Effective).ToList();
                    return found.Any(o => o.IsEveryCreatureType) ? Subtypes.CreatureTypes.Count : found.SelectMany(o => o.Types).Where(Subtypes.IsCreatureType).Distinct().Count();
                });
            }),
            new Reading<Amount>("the number of (?<n>two|three|four|five|six|seven|eight|nine|ten) (?<what>.+)", (p, m) =>
            {
                var (n, count) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), p.ParseCount(m.Groups["what"].Value));
                return count == null ? null : new Amount(m.Value, c => count.Evaluate(c) / n);
            }),
            new Reading<Amount>("the number of (?:(?<dilemma>dilemmas? you've faced)|crimes? you've committed) this turn", (p, m) => HowOften(m.Groups["dilemma"].Success)),
            // The same mode chosen twice counts twice, and what an opponent has chosen does not count. (700.2e)
            new Reading<Amount>("the number of times you chose a mode for that spell", (p, m) => new Amount(m.Value, c => c.Trigger?.Item is StackItem spell && spell.ModeChooserId == null ? spell.Modes.Count : 0))
        };

        /// <summary>How many dilemmas you have faced, or crimes you have committed, this turn.</summary>
        private static Amount HowOften(bool isDilemma)
        {
            var type = isDilemma ? TriggerType.FacesDilemma : TriggerType.CommitsCrime;
            return new Amount(isDilemma ? "the dilemmas you've faced this turn" : "the crimes you've committed this turn", c => c.State.History.Count(e => e.Type == type && e.PlayerId == c.ControllerId));
        }

        // ---------------------------------------------------------------- Events

        private static readonly Reading<List<TriggerCondition>>[] AbilityWordEvents =
        {
            new Reading<List<TriggerCondition>>("(?<who>you|an opponent|a player) faces? a dilemma", (p, m) =>
            {
                p._scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.FacesDilemma) { Player = m.Groups["who"].Value == "you" ? Side.You : ParseSide(m.Groups["who"].Value) });
            }),
            new Reading<List<TriggerCondition>>("(?<who>~|equipped creature|a creature you control) mentors a creature", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["who"].Value);
                p._scope.Mention(CardSet.TriggerSource);
                return One(new TriggerCondition(TriggerType.Mentors, subject, cards));
            }),
            new Reading<List<TriggerCondition>>("(?<who>you cast|an opponent casts|a player casts) a modal spell", (p, m) => p.DemandOfSpell($"{m.Groups["who"].Value} a spell", (e, c) => e.Item?.Ability?.HasModesToChoose == true))
        };

        // ---------------------------------------------------------------- Conditions

        private static readonly Reading<Condition>[] AbilityWordConditions =
        {
            new Reading<Condition>("an? (?<what>Equipment|Aura) named (?<name>.+?) is attached to an? (?<host>[^.]+)", (p, m) =>
            {
                var (type, name, host) = (Wording.Capitalize(m.Groups["what"].Value), m.Groups["name"].Value, p.ParsePermanents(m.Groups["host"].Value));
                return host == null ? null : new Condition(m.Value, c => c.State.Battlefield.Any(o => o.Effective.HasType(type) && o.IsNamed(name) &&
                    o.AttachedToId is int id && c.State.TryGetCard(id, out var on) && host.Matches(on, c)));
            }),
            new Reading<Condition>("you(?:'ve| have)? (?:(?<dilemma>faced a dilemma)|committed a crime) this turn", (p, m) =>
            {
                var times = HowOften(m.Groups["dilemma"].Success);
                return new Condition(m.Value, c => times.Evaluate(c) > 0);
            }),
            new Reading<Condition>("you (?:draw|drew) (?<n>#) or more cards this way", (p, m) => ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0
                ? new Condition(m.Value, c => DrawnThisWay(c).Count(e => e.PlayerId == c.ControllerId) >= n) : null),
            // What entered counts as what it was then, and also when it is gone by now. "Another" is any other object than this one.
            new Reading<Condition>("(?<who>you|an opponent) had (?<count>another|an?|(?<n>#) or more) (?<what>[^.]+) enter under (?:your|their) control this turn", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var least = m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : 1;
                if (filter == null || least < 1) return null;
                var who = m.Groups["who"].Value.Equals("you", StringComparison.OrdinalIgnoreCase) ? PlayerSet.You : PlayerSet.Opponents;
                var isAnother = m.Groups["count"].Value.Equals("another", StringComparison.OrdinalIgnoreCase);
                return new Condition(m.Value, c => who.Find(c).Any(player => c.State.History.Count(e =>
                    e.Type == TriggerType.EntersBattlefield && e.PlayerId == player.PlayerId && filter.MatchesSnapshot(e.Snapshot, c) &&
                    !(isAnother && e.Card == c.Source && e.Snapshot.ZoneChangeCount == c.Source.ZoneChangeCount)) >= least));
            }),
            // Attacking a planeswalker of a player is not attacking the player.
            new Reading<Condition>("you've been attacked this step", (p, m) => new Condition(m.Value,
                c => c.State.Step == TurnStep.DeclareAttackers && c.State.GetPlayer(c.State.ActivePlayerId).AttacksInThisCombat.Any(a => a.PlayerId == c.ControllerId)))
        };

        // ---------------------------------------------------------------- Rules that are always true

        private const string Host = "(?<who>(?:Enchanted|Equipped) (?:creature|permanent))";

        private static readonly Reading<object>[] AbilityWordLines =
        {
            // Two sentences about what the Aura or Equipment is attached to.
            new Reading<object>(Host + @" (?<one>[^.""]+)\. It (?<two>(?:loses|can't|has) .+)", (p, m) =>
                p.TryBoth($"{m.Groups["who"].Value} {m.Groups["one"].Value}.", $"{m.Groups["who"].Value} {m.Groups["two"].Value}") ? (object)true : null),
            new Reading<object>(Host + @" gets (?<one>[+-]\d+/[+-]\d+)\. It gets (?:(?<two>[+-]\d+/[+-]\d+) instead|an additional (?<more>[+-]\d+/[+-]\d+[^.""]*?)) as long as (?<if>[^.""]+)\.", (p, m) =>
            {
                var (who, first) = (m.Groups["who"].Value, p._behavior.Statics.Count);
                var then = m.Groups["two"].Success ? m.Groups["two"].Value : m.Groups["more"].Value;
                if (!p.TryBoth($"{who} gets {m.Groups["one"].Value}.", $"{who} gets {then} as long as {m.Groups["if"].Value}.")) return null;
                if (!m.Groups["two"].Success) return true;
                var (always, instead) = (p._behavior.Statics[first], p._behavior.Statics[p._behavior.Statics.Count - 1]);
                if (instead == always || !(instead.Condition is Condition condition)) return null;
                always.Condition = new Condition("not " + condition.Text, c => !condition.IsMet(c));
                return true;
            })
        };

        private static readonly StaticRule[] AbilityWordStatics =
        {
            // Chroma for each creature on its own.
            new StaticRule(@"Each (?<cards>creature[^.]*?) gets \+1/\+1 for each (?<color>white|blue|black|red|green) mana symbol in its mana cost", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["cards"].Value) is CardFilter cards)) return null;
                var color = ParseColor(m.Groups["color"].Value).Value;
                var symbols = new Amount("the symbols in its mana cost", c => CountSymbols(c.Affected?.Face, color));
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = cards, Change = new Modification { Power = symbols, Toughness = symbols } } };
            }),
            // Nothing in the rules lets anybody assemble a Contraption (701.45), so this never has anything to change.
            new StaticRule("If a Rigger you control would assemble a Contraption, it assembles two Contraptions instead", (p, m) => new[] { new StaticAbility(m.Value) }),
            new StaticRule("If damage would be dealt to ~, instead that damage is dealt, but all other damage already dealt to (?:him|her|it|them|~) is healed",
                (p, m) => Only(m, new RuleChange(RuleType.HealsFirst) { Cards = p.ParseRuleCards("~") })),
            new StaticRule(@"boast abilities you activate cost \{(?<n>\d+)\} less to activate(?: for each (?<each>[^.]+))?", (p, m) =>
            {
                var times = m.Groups["each"].Success ? p.ParseCount(m.Groups["each"].Value) : 1;
                return times == null ? null : Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.You, Amount = times.Times(int.Parse(m.Groups["n"].Value)), OnlyAbilities = a => a.IsBoast });
            }),
            // Power-up
            new StaticRule(@"power-up abilities of (?<who>[^.]+?) cost \{(?<n>\d+)\} less to activate", (p, m) => p.ParseRuleCards(m.Groups["who"].Value) is CardFilter cards
                ? Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.Any, Cards = cards, Amount = int.Parse(m.Groups["n"].Value), OnlyAbilities = a => a.IsPowerUp }) : null),
            new StaticRule(@"each power-up ability of (?<who>[^.]+?) can be activated an additional time", (p, m) => p.ParseRuleCards(m.Groups["who"].Value) is CardFilter cards
                ? Only(m, new RuleChange(RuleType.PowersUpOnceMore) { Player = Side.Any, Cards = cards }) : null),
            new StaticRule(@"you may pay \{0\} rather than pay the power-up cost of the first power-up ability you activate during each of your turns", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Condition = Condition.YourTurn, Rule = new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.You, IsFree = true, Amount = 0, OnlyAbilities = a => a.IsPowerUp } }
            }),
            new StaticRule(@"power-up abilities can't be activated", (p, m) => Only(m, new RuleChange(RuleType.CannotActivate) { Player = Side.Any, OnlyAbilities = a => a.IsPowerUp }))
        };
    }
}

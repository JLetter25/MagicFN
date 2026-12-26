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
    // Sentences with the words of OracleParser.MoreMiddleWords.cs. What they do is in Effects/MoreMiddleEffects.cs when it takes more than a few lines.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] MoreMiddleSentences =
        {
            new Rule("(?:~|it) assigns no combat damage this (?:turn|combat)", (p, m) => new GrantKeywordUntilEot(CardSet.Source, Keyword.NoCombatDamage)),
            new Rule(@"for each (?<other>other )?opponent, create (?<tapped>a tapped token|a token) that's a copy of (?<card>[^.]+?)(?: tapped and)? attacking that (?:opponent|player)(?<but>, except [^.]+)?", (p, m) =>
            {
                var who = !m.Groups["other"].Success ? PlayerSet.Opponents : p._scope.ThatPlayer is PlayerSet not ? new PlayerSet("each other opponent", c => PlayerSet.Opponents.Find(c).Except(not.Find(c)).ToList()) : null;
                if (who == null || p.ParseTokenCopy($"a tapped token that's a copy of {m.Groups["card"].Value}{m.Groups["but"].Value}") is not Effect create) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return new Script(c => MiddleScripts.AttackEach(c, who, create));
            }),
            new Rule(@"put a number of \+1/\+1 counters on (?<to>~) equal to the difference", (p, m) =>
            {
                if (!((p._scope.That ?? p._scope.It) is CardSet other)) return null;
                return new AddCounters(CardSet.Source, CounterType.PlusOnePlusOne, new Amount("the difference", c => Math.Max(0, other.Recall(c).Select(o => c.Remember(o).Power).DefaultIfEmpty(0).First() - c.Remember(c.Source).Power)));
            }),
            new Rule(@"each creature your opponents control gets -1/-1 until end of turn for each poison counter its controller has", (p, m) => new Act(c =>
            {
                foreach (var player in PlayerSet.Opponents.Find(c).Where(o => o.PoisonCounters > 0).ToList())
                {
                    var less = -player.PoisonCounters;
                    c.Game.AddContinuousEffect(new ContinuousEffect(player.Battlefield.Where(o => o.IsCreature).ToList(), new Modification { Power = less, Toughness = less }, Duration.EndOfTurn, c.ControllerId));
                }
            })),
            new Rule("the player to your right gains control of ~", (p, m) => new GiveControl(CardSet.Source, new PlayerSet("the player to your right", c => c.State.TurnOrderFrom(c.ControllerId).Skip(1).Reverse().Take(1).ToList()))),
            new Rule("attach ~ to another one of your opponents chosen at random", (p, m) => new Act(c =>
            {
                var options = PlayerSet.Opponents.Find(c).Where(o => o.PlayerId != c.Source.AttachedToPlayerId).ToList();
                if (c.IsSourceStillThere && c.Source.Zone == ZoneType.Battlefield && options.Count > 0) c.Game.AttachToPlayer(c.Source.InstanceId, options[c.State.Random.Next(options.Count)].PlayerId);
            })),
            new Rule("sacrifice (?<cards>that token|it|them|those tokens|~) at the beginning of the next upkeep", (p, m) => p.On(m, cards =>
                new SetUpTrigger("Sacrifice it.", new TriggerCondition(TriggerType.BeginningOfUpkeep), new Sacrifice(cards)), allowGroups: true)),
            new Rule(@"(?<turn>until end of turn, )?(?<cards>[^,.]+?) gets? \+(?<p>\d+)/\+(?<t>\d+) for each (?<each>[^,.]+?) and gains? (?<keywords>[a-z, ]+?)(?<end> until end of turn)?", (p, m) =>
            {
                if (m.Groups["turn"].Success == m.Groups["end"].Success) return null;
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                if (keywords == null) return null;
                return p.On(m, cards =>
                {
                    var each = p.ParseCount(m.Groups["each"].Value);
                    if (m.Groups["each"].Value.StartsWith("other ", StringComparison.OrdinalIgnoreCase)) each = each?.OtherThanReceiver();
                    var (power, toughness) = (int.Parse(m.Groups["p"].Value), int.Parse(m.Groups["t"].Value));
                    return each == null ? null : new ModifyStatsUntilEot(cards, each.Times(power), each.Times(toughness), keywords);
                }, allowGroups: true);
            }),
            new Rule("you and (?<other>that opponent|target opponent) each gain control of all creatures the other controls until end of turn", (p, m) =>
            {
                var other = p.ParsePlayers(m.Groups["other"].Value);
                if (other == null) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return new Act(c => MiddleScripts.SwapCreatures(c, other));
            }),
            new Rule("exile (?<cards>target creature an opponent controls) until an opponent becomes the monarch", (p, m) => p.On(m, cards => new Act(c =>
            {
                var ids = cards.Find(c).Select(o => o.InstanceId).ToList();
                c.Game.MoveCards(ids, ZoneType.Exile);
                var (you, last) = (c.ControllerId, c.State.MonarchId);
                c.Game.LinkExiledCards(c.Item, ids, false, state =>
                {
                    if (state.MonarchId == last) return false;
                    last = state.MonarchId;
                    return last != null && last != you;
                });
            }))),
            new Rule("exile (?<cards>target [^.]+?) until (?<until>target [^.]+?) leaves the battlefield", (p, m) => p.On(m, cards =>
            {
                var until = p.ParseCards(m.Groups["until"].Value);
                return until == null ? null : new Act(c =>
                {
                    var stays = until.Find(c).FirstOrDefault();
                    if (stays == null) return;
                    var ids = cards.Find(c).Select(o => o.InstanceId).ToList();
                    var zoneChanges = stays.ZoneChangeCount;
                    c.Game.MoveCards(ids, ZoneType.Exile);
                    c.Game.LinkExiledCards(c.Item, ids, false, _ => stays.Zone != ZoneType.Battlefield || stays.ZoneChangeCount != zoneChanges);
                });
            })),
            new Rule(@"create a token that's a copy of that artifact or creature(?<but>, except [^.]+)?", (p, m) =>
            {
                if (!p._scope.IsAboutCastSpell) return null;
                p._scope.Mention(new CardSet("that permanent", c => (c.Trigger?.Item?.Targets ?? Array.Empty<GameTarget>()).Where(t => t.CardId != null).Select(t => c.State.GetCard(t.CardId.Value)).Where(o => o.Zone == ZoneType.Battlefield).Distinct()));
                return p.ParseTokenCopy($"a token that's a copy of it{m.Groups["but"].Value}");
            }),
            new Rule(@"add an amount of (?<mana>\{[WUBRGC]\}) equal to (?<x>[^.]+)", (p, m) =>
            {
                var (count, mana) = (p.ParseExpression(m.Groups["x"].Value), ParseMana(m.Groups["mana"].Value));
                return count == null || mana == null ? null : new Act(c => c.Game.AddMana(c.ControllerId, Enumerable.Repeat(mana[0], Math.Max(0, count.Evaluate(c))).ToArray()));
            }),
            new Rule("(?<cards>target .+?) can't be the target of spells or abilities your opponents control this turn", (p, m) => p.On(m, cards => new Act(c =>
            {
                var those = Fixed(cards.Find(c), "that permanent");
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.CannotBeTargeted) { Player = Side.Opponent, Cards = those } }, Duration.EndOfTurn);
            }))),
            new Rule("discard a card unless you waterbend MANA", (p, m) => new UnlessPays(PlayerSet.You, new Cost { Mana = ManaCost.Parse(m.Value.Substring(m.Value.IndexOf('{'))), IsWaterbend = true }, new DiscardCards(PlayerSet.You, 1))),
            new Rule("(?<one>return [^.]+? from your graveyard to your hand) or (?<two>unlock a locked door of a Room you control)", (p, m) =>
            {
                var (one, two) = (p.ParseSentence(m.Groups["one"].Value), p.ParseSentence(m.Groups["two"].Value));
                return one == null || two == null ? null : new ModalChoice(PlayerSet.You, (m.Groups["one"].Value, one), (m.Groups["two"].Value, two));
            }),
            new Rule("(?:then )?(?:you )?move any number of counters from among creatures you control onto that creature", (p, m) => p._scope.That is CardSet to ? new Script(c => MiddleScripts.GatherCounters(c, to)) : null),
            new Rule("that spell deals damage to each opponent equal to (?<x>[^.]+)", (p, m) =>
            {
                var much = p._scope.IsAboutCastSpell ? p.ParseExpression(m.Groups["x"].Value) : null;
                return much == null ? null : new Act(c =>
                {
                    if (c.Trigger?.Card is CardInstance spell) c.Game.DealDamage(spell.InstanceId, PlayerSet.Opponents.Find(c).Select(o => GameTarget.Player(o.PlayerId)).ToList(), much.Evaluate(c));
                });
            }),
            new Rule("(?<who>target player|that player|each player) shuffles", (p, m) => p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who ? new Act(c =>
            {
                foreach (var player in who.Find(c).ToList()) c.Game.Shuffle(player.PlayerId);
            }) : null),
            new Rule("(?<may>you may )?remove an? (?<type>[a-z]+) counter from each of any number of (?<what>[^.]+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return filter == null ? null : new Script(c => MiddleScripts.RemoveFromEach(c, filter, type));
            }),
            new Rule("exile (?:that many|X) cards from the top of your library", (p, m) =>
            {
                if (m.Value.IndexOf("X", StringComparison.Ordinal) >= 0) p._scope.UsesX = true;
                var count = m.Value.IndexOf("X", StringComparison.Ordinal) >= 0 ? p._scope.X ?? Amount.X : p._scope.ThatMuch ?? Amount.ThatMany;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return new ExileTop(PlayerSet.You, count);
            }),
            new Rule("(?<back>return .+? from your graveyard to the battlefield) tapped and attacking(?<with> with an? .+? counter on it)?", (p, m) =>
            {
                var back = p.ParseSentence(m.Groups["back"].Value + " tapped" + m.Groups["with"].Value);
                if (back == null) return null;
                var cards = p._scope.It ?? CardSet.Source;
                return new Sequence(back, new JoinAttack(cards));
            }),
            new Rule("exile each creature that crewed it this turn", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return new Act(c =>
                {
                    var crew = c.State.History.Where(e => e.Type == TriggerType.ActivatesAbility && e.Card == c.Source && e.Item?.Ability is ActivatedAbility ability && ability.Cost.TapPower > 0)
                        .SelectMany(e => e.Item.PaidCards.Where(o => o.Kind == CostKind.Tap)).Select(o => (Card: c.State.GetCard(o.Card.CardId), o.Card.ZoneChangeCount))
                        .Where(o => o.Card.Zone == ZoneType.Battlefield && o.Card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.Card.InstanceId).Distinct().ToList();
                    c.Game.MoveCards(crew, ZoneType.Exile);
                    c.Selected.Clear();
                    c.Selected.AddRange(crew.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
                });
            }),
            new Rule("flip a coin for each (?<what>[^.]+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return filter == null ? null : new Script(c => MiddleScripts.FlipForEach(c, filter));
            }),
            new Rule("destroy each creature whose coin comes up tails", (p, m) => new DestroyPermanent(CardSet.Selected)),
            new Rule("support X", (p, m) =>
            {
                p._scope.UsesX = true;
                return p.ParseSentence($"put a +1/+1 counter on each of up to X {(p._isSpell ? "" : "other ")}target creatures");
            }),
            new Rule("counter ~", (p, m) => new Act(c =>
            {
                if (c.Source.Zone == ZoneType.Stack) c.Game.CounterSpell(c.Source.InstanceId);
            })),
            new Rule("exile ~ from your graveyard", (p, m) => new MoveToZone(new CardSet("it", c => new[] { c.Source }.Where(o => o.Zone == ZoneType.Graveyard && o.OwnerId == c.ControllerId)), ZoneType.Exile)),
            new Rule("that spell gains (?<one>deathtouch|lifelink)(?: and (?<two>deathtouch|lifelink))?", (p, m) => !p._scope.IsAboutCastSpell ? null : new Act(c =>
            {
                var spell = c.Trigger?.Item == null ? null : c.State.GetCard(c.Trigger.Item.SourceCardId);
                if (spell == null || spell.Zone != ZoneType.Stack) return;
                foreach (var group in new[] { "one", "two" }.Where(g => m.Groups[g].Success))
                {
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{spell.Name} has {m.Groups[group].Value}.")
                    {
                        Rule = new RuleChange(RuleType.DamageHasKeyword) { Player = Side.Any, Keyword = Capitalize(m.Groups[group].Value.ToLowerInvariant()), Cards = Fixed(new[] { spell }, spell.Name) }
                    }, Duration.EndOfTurn);
                }
            })),
            new Rule("(?<put>(?:you may )?put an? .+? onto the battlefield(?: under your control)?) with (?<n>an?|two|three)(?: additional)? (?<type>[+-]1/[+-]1|[a-z]+) counters? on it", (p, m) =>
            {
                var put = p.ParseSentence(m.Groups["put"].Value);
                if (put == null) return null;
                p._scope.Mention(CardSet.Selected);
                var isCount = m.Groups["n"].Value.StartsWith("a", StringComparison.OrdinalIgnoreCase);
                return new Script(c => MiddleScripts.PutWithCounters(c, put, m.Groups["type"].Value.ToLowerInvariant(), isCount ? 1 : WordIn(m, "n")));
            }),
            new Rule("you may have (?<who>[^,.]+? you control) (?<does>(?:become|get|gain) .+)", (p, m) =>
            {
                var does = p.ParseSentence($"{m.Groups["who"].Value} {m.Groups["does"].Value}");
                return does == null ? null : new OptionalMay($"{Capitalize(m.Groups["who"].Value.Substring(0, 1))}{m.Groups["who"].Value.Substring(1)} {m.Groups["does"].Value}?", does);
            }),
            new Rule("defending player loses (?<n>#) life for each card they own in exile with an? (?<type>[a-z]+) counter on it", (p, m) =>
            {
                var who = p.ParsePlayers("defending player");
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return who == null ? null : p.With(m, n => new LoseLife(who, n.Times(new Amount("cards in exile", c => who.Find(c).Sum(o => c.State.Cards.Count(card => card.OwnerId == o.PlayerId && card.Zone == ZoneType.Exile && card.GetCounters(type) > 0))))));
            }),
            // The same for each of several players
            new Rule("(?:then )?for each opponent who (?<who>has less life than you|lost life this turn), (?<do>[^.]+)", (p, m) =>
            {
                var effect = p.ParseSentence(m.Groups["do"].Value);
                var isPoor = m.Groups["who"].Value.StartsWith("has", StringComparison.OrdinalIgnoreCase);
                return effect == null || p._scope.Targets.Count > 0 ? null : new ForEachPlayer(new PlayerSet("each such opponent", c => PlayerSet.Opponents.Find(c).Where(o => isPoor ? o.Life < c.Controller.Life
                    : c.State.History.Any(e => e.Type == TriggerType.LoseLife && e.PlayerId == o.PlayerId)).ToList()), effect);
            }),
            new Rule("investigate for each (?<each>[^.]+)", (p, m) =>
            {
                var (count, once) = (p.ParseCount(m.Groups["each"].Value), p.ParseSentence("investigate"));
                return count == null || once == null ? null : new Repeat(count, once);
            }),
            new Rule("you and (?<other>that player|that opponent|target opponent) each (?<verb>create|draw|gain|lose|mill|discard) (?<what>[^.]+)", (p, m) =>
            {
                var other = p.ParsePlayers(m.Groups["other"].Value);
                if (other == null) return null;
                var before = p._scope.ThatPlayer;
                p._scope.ThatPlayer = PlayerSet.Deciding;
                var does = p.ParseSentence($"that player {m.Groups["verb"].Value}s {m.Groups["what"].Value}");
                p._scope.ThatPlayer = before;
                return does == null ? null : new ForEachPlayer(new PlayerSet("you and that player", c => PlayerSet.You.Find(c).Concat(other.Find(c)).Distinct().ToList()), does);
            }),
            new Rule("you and the controller of those creatures each draw a card", (p, m) => new DrawCards(new PlayerSet("you and their controller", c =>
                PlayerSet.You.Find(c).Concat(c.State.LivingPlayers.Where(o => o.PlayerId == c.Trigger?.Snapshot?.ControllerId)).Distinct().ToList()), 1)),
            new Rule("each (?<who>[^.]+? you control) deals (?<n>#) damage to (?<to>that creature|that player|target [^.]+)", (p, m) =>
            {
                var (filter, to) = (p.ParsePermanents(m.Groups["who"].Value), m.Groups["to"].Value.Equals("that player", StringComparison.OrdinalIgnoreCase) ? null : p.ParseCards(m.Groups["to"].Value));
                var player = to == null ? p.ParsePlayers(m.Groups["to"].Value) : null;
                return filter == null || (to == null && player == null) ? null : p.With(m, n => new Act(c =>
                {
                    var targets = to != null ? to.Find(c).Select(o => GameTarget.Card(o.InstanceId)).ToList() : player.Find(c).Select(o => GameTarget.Player(o.PlayerId)).ToList();
                    foreach (var card in filter.FindIn(ZoneType.Battlefield, c).ToList()) c.Game.DealDamage(card.InstanceId, targets, n.Evaluate(c));
                }));
            }),
            // What a card becomes
            new Rule("(?:it|that spell) gains sunburst", (p, m) => !p._scope.IsAboutCastSpell ? null : new Act(c =>
            {
                if (!(c.Trigger?.Item is StackItem spell) || !c.State.TryGetCard(spell.SourceCardId, out var card) || card.Zone != ZoneType.Stack) return;
                var colors = spell.ManaSpent.Where(o => o != ManaType.C).Distinct().Count();
                if (colors > 0) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("Sunburst")
                {
                    Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters)
                    {
                        Cards = Arriving(card), CounterType = card.Effective.HasType("Creature") ? CounterType.PlusOnePlusOne : "charge", AmountFor = _ => colors
                    }
                }, Duration.EndOfTurn);
            })),
            new Rule("that creature enters with an additional (?<type>[+-]1/[+-]1) counter on it for each (?<each>[^.]+)", (p, m) =>
            {
                var each = !p._scope.IsAboutCastSpell ? null : p.ParseCount(m.Groups["each"].Value.Replace(" and/or ", " or "));
                return each == null ? null : new Act(c =>
                {
                    if (!(c.Trigger?.Card is CardInstance card) || card.Zone != ZoneType.Stack) return;
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                    {
                        Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters) { Cards = Arriving(card), CounterType = m.Groups["type"].Value, AmountFor = _ => each.Evaluate(c) }
                    }, Duration.EndOfTurn);
                });
            }),
            new Rule("they're (?:(?<color>white|blue|black|red|green) )?(?<type>[A-Z][a-z]+s) in addition to their other (?:colors and )?types", (p, m) =>
            {
                var type = Subtypes.Find(m.Groups["type"].Value);
                if (!((p._scope.Those ?? p._scope.That ?? p._scope.It) is CardSet those) || type == null) return null;
                var color = ParseColor(m.Groups["color"].Value);
                return new Act(c =>
                {
                    var cards = those.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList();
                    foreach (var card in cards)
                    {
                        var change = new Modification { AddTypes = new[] { type } };
                        if (color is ManaType more) change.SetColors = card.Effective.Colors.Append(more).Distinct().ToList();
                        c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, change, Duration.Permanent, c.ControllerId));
                    }
                });
            }),
            new Rule("it's an? (?<color>white|blue|black|red|green) (?<type>[A-Z][a-z]+) with base power and toughness (?<p>\\d+)/(?<t>\\d+)", (p, m) =>
            {
                var type = Subtypes.Find(m.Groups["type"].Value);
                if (!((p._scope.It ?? p._scope.That) is CardSet it) || type == null) return null;
                var color = ParseColor(m.Groups["color"].Value).Value;
                return new Act(c =>
                {
                    var cards = it.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList();
                    if (cards.Count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification
                    {
                        SetColors = new[] { color }, RemovesCreatureTypes = true, AddTypes = new[] { type }, SetPower = int.Parse(m.Groups["p"].Value), SetToughness = int.Parse(m.Groups["t"].Value)
                    }, Duration.Permanent, c.ControllerId));
                });
            }),
            new Rule("exile up to (?<n>[a-z]+) other target creatures from the battlefield and/or creature cards from graveyards", (p, m) =>
            {
                var (first, count) = (p._scope.Targets.Count, WordIn(m, "n"));
                for (var i = 0; i < count; i++)
                {
                    p._scope.Targets.Add(new TargetSpec("creatures and creature cards in graveyards", new CardFilter("creature", "Creature") { ExcludesSource = true })
                    {
                        AlsoInGraveyards = new CardFilter("creature card", "Creature"), IsOptional = true, CanStop = true, IsDistinct = true
                    });
                }
                return count < 1 ? null : new ExilePermanent(p._scope.Mention(TargetRange(first, count)));
            }),
            new Rule("(?<cards>target [^.]+?) becomes a creature in addition to its other types and has base power and toughness each equal to its mana value", (p, m) => p.On(m, cards => new Act(c =>
            {
                foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList())
                {
                    var worth = new Amount("its mana value", _ => card.ManaValue);
                    c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { AddTypes = new[] { "Creature" }, SetPower = worth, SetToughness = worth }, Duration.Permanent, c.ControllerId));
                }
            }))),
            new Rule("(?<cards>target [^.]+?) becomes all colors until end of turn", (p, m) => p.On(m, cards => new Act(c =>
            {
                var those = cards.Find(c).ToList();
                if (those.Count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(those, new Modification { SetColors = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G } }, Duration.EndOfTurn, c.ControllerId));
            }))),
            new Rule("triple (?<cards>target creature)'s power and toughness until end of turn", (p, m) => p.On(m, cards => new Act(c =>
            {
                foreach (var card in cards.Find(c).ToList()) c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Power = 2 * card.Power, Toughness = 2 * card.Toughness }, Duration.EndOfTurn, c.ControllerId));
            }))),
            // Rules for a while
            new Rule("(?<rule>[a-z ]+? enter tapped) this turn", (p, m) => p.ParseStaticRules(m.Groups["rule"].Value) is { } rules ? new ChangeRules(rules, Duration.EndOfTurn) : null),
            new Rule("until end of turn, (?<rule>if one or more tokens would be created under your control, [^.]+)", (p, m) => p.ParseStaticRules(m.Groups["rule"].Value) is { } rules ? new ChangeRules(rules, Duration.EndOfTurn) : null),
            new Rule("that creature's owner can't cast spells with the same name as that creature until your next turn", (p, m) => (p._scope.That ?? p._scope.It) is not CardSet that ? null : new Act(c =>
            {
                foreach (var card in that.Recall(c).Select(c.Remember).ToList())
                {
                    var (owner, name) = (card.OwnerId, card.Name);
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{c.State.GetPlayer(owner).Name} can't cast {name}.")
                    {
                        Rule = new RuleChange(RuleType.CannotCast) { Player = Side.Any, Cards = new CardFilter(name) { Where = (spell, _) => spell.Name == name && spell.ControllerId == owner } }
                    }, Duration.UntilYourNextTurn);
                }
            })),
            // Playing and casting
            new Rule("until end of turn, you may cast a spell from among (?:those cards|them)", (p, m) => (p._scope.Those ?? p._scope.That) is CardSet those ? new AllowPlaying(those, Duration.EndOfTurn) { OnlySpells = true, Most = 1 } : null),
            new Rule("you may cast a spell from among cards in exile with (?<type>[a-z]+) counters on them without paying its mana cost", (p, m) =>
                new CastNow(new CardSet("those cards", c => c.State.Cards.Where(o => o.Zone == ZoneType.Exile && o.GetCounters(m.Groups["type"].Value.ToLowerInvariant()) > 0)))),
            new Rule("you may play one of them without paying its mana cost", (p, m) => new CastNow(new CardSet("the exiled cards", c => FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile))) { IncludesLands = true }),
            new Rule("you may cast an? (?<what>[a-z ]*?spell) with equal or lesser mana value from your hand without paying its mana cost", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value)?.Filter;
                var than = p._scope.IsAboutCastSpell ? new CardSet("that spell", c => new[] { c.Trigger?.Card }.Where(o => o != null)) : p._scope.It ?? p._scope.That;
                return spells == null || than == null ? null : new CastNow(new CardSet("your hand", c => c.Controller.Hand), spells) { MaximumManaValue = Amount.ManaValueOf(than) };
            }),
            // Damage and other things for a player or a planeswalker
            new Rule("~ deals damage equal to (?<x>[^.]+) to that player or a planeswalker that player controls", (p, m) => p.ParseExpression(m.Groups["x"].Value) is Amount much && p._scope.ThatPlayer is PlayerSet who
                ? new Script(c => MiddleScripts.HurtPlayerOrWalker(c, who, much)) : null),
            new Rule("~ deals X damage divided evenly, rounded down, among any number of targets", (p, m) =>
            {
                p._scope.UsesX = true;
                var first = p._scope.Targets.Count;
                for (var i = 0; i < MaximumTargets; i++) p._scope.Targets.Add(new TargetSpec("any target", TargetSpec.AnyTarget.Cards) { Players = Side.Any, IsDistinct = true, IsOptional = true, CanStop = true });
                return new Act(c =>
                {
                    var targets = c.Targets.Skip(first).Where(t => !t.IsNone).ToList();
                    if (targets.Count > 0) c.Game.DealDamage(c.Source.InstanceId, targets, Amount.X.Evaluate(c) / targets.Count);
                });
            }),
            new Rule("(?<verb>destroy|exile) any number of target (?<what>[^.]+?) with different controllers", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                var first = p._scope.Targets.Count;
                for (var i = 0; i < MaximumTargets; i++) p._scope.Targets.Add(new TargetSpec("target " + m.Groups["what"].Value, filter) { IsDistinct = true, IsOptional = true, CanStop = true, HasOwnController = true });
                var cards = TargetRange(first, MaximumTargets);
                return m.Groups["verb"].Value.Equals("destroy", StringComparison.OrdinalIgnoreCase) ? new DestroyPermanent(cards) : (Effect)new MoveToZone(cards, ZoneType.Exile);
            }),
            new Rule("(?:then )?attach an? (?<what>(?:Equipment|Aura)[^.]*? you control) to (?<to>~|it|that creature)", (p, m) =>
            {
                var (filter, to) = (p.ParsePermanents(m.Groups["what"].Value), m.Groups["to"].Value == "~" ? CardSet.Source : m.Groups["to"].Value == "it" ? p._scope.It : p._scope.That);
                return filter == null || to == null ? null : new Script(c => MiddleScripts.AttachOne(c, filter, to));
            }),
            new Rule("(?:you may )?put an? (?<what>[^.]+? card) from your hand or graveyard onto the battlefield attached to ~", (p, m) => p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter
                ? new Script(c => MiddleScripts.PutAttachedToSource(c, filter)) : null),
            new Rule("target player mills three times X cards", (p, m) =>
            {
                p._scope.UsesX = true;
                return new Mill(p.AddPlayerTarget(TargetSpec.Player), Amount.X.Times(3));
            }),
            new Rule("draw a card and reveal it", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                return new Act(c =>
                {
                    var before = c.State.Moves.Count;
                    c.Game.DrawCards(c.ControllerId, 1);
                    c.Selected.Clear();
                    c.Selected.AddRange(c.State.Moves.Skip(before).Where(o => o.From == ZoneType.Library && o.To == ZoneType.Hand && o.Card.OwnerId == c.ControllerId).Select(o => o.Card.CardId).Take(1));
                    foreach (var id in c.Selected) c.Game.Write($"{c.Controller.Name} reveals {c.State.GetCard(id).Name}.");
                });
            }),
            new Rule("remove a number of loyalty counters equal to (?<x>[^.]+?) from ~", (p, m) => p.ParseExpression(m.Groups["x"].Value) is Amount much
                ? new Act(c => c.Game.AddCounters(c.Source.InstanceId, CounterType.Loyalty, -Math.Min(c.Source.GetCounters(CounterType.Loyalty), much.Evaluate(c)))) : null),
            new Rule("exile any number of (?<what>[^.]+?) you own and control", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value + " you control");
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return filter == null ? null : new Script(c => MiddleScripts.ExileAnyNumber(c, filter));
            }),
            new Rule("exile an? (?<what>[^.]+? card) from each graveyard", (p, m) => p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter ? new Script(c => MiddleScripts.ExileFromEachGraveyard(c, filter)) : null),
            new Rule("create a token that's a copy of one of those permanents", (p, m) => !p._scope.IsAboutCastSpell ? null : new Script(MiddleScripts.CopyOneTarget)),
            new Rule("(?:until end of turn, )?each other creature you control gets \\+1/\\+1 if it has flying, \\+1/\\+1 if it has first strike, and so on for (?<rest>[a-z, ]+)", (p, m) =>
            {
                var keywords = new[] { "flying", "first strike" }.Concat(Regex.Split(m.Groups["rest"].Value, ",? and |, ").Where(o => o.Length > 0)).ToList();
                return new Act(c => MiddleScripts.PraiseKeywords(c, keywords));
            }),
            new Rule("it and other creatures you control that share a creature type with it each (?<does>get [^.]+)", (p, m) =>
            {
                var before = (p._scope.It, p._scope.Those);
                p._scope.Those = new CardSet("it and its kin", c => c.Controller.Battlefield.Where(o => o.IsCreature && (o == c.Source || o.SharesCreatureType(c.Source))).ToList());
                var does = p.ParseSentence("those creatures " + m.Groups["does"].Value);
                (p._scope.It, p._scope.Those) = before;
                return does;
            }),
            new Rule("exile (?:a number of )?cards equal to (?<x>[^.]+?) from the top of (?<who>target player|target opponent|that player)'s library", (p, m) =>
            {
                var (count, who) = (p.ParseExpression(m.Groups["x"].Value), p.ParsePlayers(m.Groups["who"].Value));
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return count == null || who == null ? null : new ExileTop(who, count);
            }),
            new Rule("(?<may>you may )?search your library for up to that many (?<what>[a-z ]+? cards), put them onto the battlefield(?<tapped> tapped)?, then shuffle", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options));
                if (filter == null) return null;
                var search = new SearchForAmount(filter, p._scope.ThatMuch ?? Amount.ThatMany, ZoneType.Battlefield, m.Groups["tapped"].Success);
                return m.Groups["may"].Success ? new OptionalMay("Search your library?", search) : (Effect)search;
            }),
            new Rule("each player searches their library for up to X (?<what>[a-z ]+? cards), puts them onto the battlefield(?<tapped> tapped)?, then shuffles", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options));
                if (filter == null) return null;
                p._scope.UsesX = true;
                var x = p._scope.X ?? Amount.X;
                return new ForEachPlayer(PlayerSet.Everyone, new SearchForAmount(filter, x, ZoneType.Battlefield, m.Groups["tapped"].Success) { Who = PlayerSet.Deciding });
            }),
            new Rule("that player adds (?<mana>MANA) for each (?<what>[a-z]+) they control", (p, m) =>
            {
                var (who, filter, mana) = (p._scope.ThatPlayer, p.ParsePermanents(m.Groups["what"].Value), ParseMana(m.Groups["mana"].Value));
                return who == null || filter == null || mana == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList())
                    {
                        var count = player.Battlefield.Count(o => filter.Matches(o, c));
                        if (count > 0) c.Game.AddMana(player.PlayerId, Enumerable.Repeat(mana, count).SelectMany(o => o).ToArray());
                    }
                });
            }),
            new Rule("copy (?:it|~)", (p, m) => !m.Value.EndsWith("~", StringComparison.Ordinal) && p._scope.It?.Text != CardSet.Source.Text && p._scope.It?.Text != CardSet.TriggerCard.Text ? null : new CopyOnStack(c => c.State.Stack.FirstOrDefault(o => o.Kind == StackItemKind.Spell && o.SourceCardId == c.Source.InstanceId))),
            new Rule("you may cast (?<what>an? [^.]+? card exiled with ~)(?<any>,? and you may spend mana as though it were mana of any color to cast that spell)?", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "^an? | exiled with ~$", ""));
                return filter == null ? null : new CastNow(new CardSet("the exiled cards", c => FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile && filter.Matches(o, c)))) { IsFree = false, SpendsAnyMana = m.Groups["any"].Success };
            }),
            new Rule("you may have its controller create (?<token>an? [^.]+? token) that's tapped and attacking", (p, m) =>
            {
                var token = p.ParseTokenDefinition(Regex.Replace(m.Groups["token"].Value, "^an? ", ""));
                return token == null ? null : new Script(c => MiddleScripts.JoinTheAttacker(c, token));
            }),
            new Rule("you may distribute a number of \\+1/\\+1 counters equal to (?<x>[^.]+?) among any number of (?<what>creatures you control)", (p, m) =>
            {
                var (count, filter) = (p.ParseExpression(m.Groups["x"].Value), p.ParsePermanents(m.Groups["what"].Value));
                return count == null || filter == null ? null : new Script(c => MiddleScripts.SpreadCounters(c, count, filter));
            }),
            new Rule("copy all spells and abilities you control and you may choose new targets for the copies", (p, m) => new Script(MiddleScripts.CopyAllOfYours)),
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] MoreMiddlePassages =
        {
            new Rule(@"(?:Starting with you, )?each player may pay any amount of mana\. (?<then>[^.]+?), where X is the total amount of mana paid this way(?<rest>[^.]*)\.", (p, m) =>
            {
                const string total = "the total amount of mana paid this way";
                p._scope.X = new Amount(total, c => c.Recalled(total).FirstOrDefault());
                var then = p.ParseSentence(m.Groups["then"].Value + m.Groups["rest"].Value);
                return then == null ? null : new Sequence(new Script(c => MiddleScripts.JoinForces(c, total)), then);
            }),
            new Rule(@"(?<first>[^.]+)\. When they do, (?<then>[^.]+)\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var before = p._scope.Targets.Count;
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null || p._scope.Targets.Count != before ? null : new Script(c => MiddleScripts.IfDone(c, first, new WhenYouDo(m.Groups["then"].Value, new Mode(m.Groups["then"].Value, then))));
            }),
            new Rule(@"For each opponent, you may cast up to one target (?<what>[^.]+? card) from that player's graveyard without paying its mana cost\. If a spell cast this way would be put into a graveyard, exile it instead\.", (p, m) =>
                p.ParseSentence($"for each opponent, choose up to one target {m.Groups["what"].Value} in that player's graveyard") == null || !(p._scope.Those is CardSet those) ? null
                    : new CastNow(those) { IsAnyNumber = true, ExilesAfterwards = true }),
            new Rule(@"(?<once>[^.]+)\. (?:Then )?repeat this process (?:(?<n>X|#) more times?|(?<single>once))\.(?<rest>.*)", (p, m) =>
            {
                var once = p.ParseSentence(m.Groups["once"].Value);
                var more = m.Groups["single"].Success ? 1 : p.ParseNumber(m.Groups["n"].Value);
                return once == null || more == null ? null : p.Then(m, new Repeat(more.Plus(1), once));
            }),
            new Rule(@"Exile a card at random from each opponent's graveyard\. You may cast any number of spells from among cards exiled this way without paying their mana costs\. Then each player who owns a spell you cast this way loses life equal to its mana value\.", (p, m) =>
                new Script(MiddleScripts.DancingMad)),
            new Rule(@"Target opponent exiles the top card of their library, a card at random from their graveyard, and a card at random from their hand\. You may cast a spell from among cards exiled this way without paying its mana cost\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Opponent);
                return new Script(c => MiddleScripts.Crabomination(c, who));
            }),
            new Rule(@"Each player may put (?<n>[a-z]+) (?<type>\+1/\+1) counters on a creature they control\. For each opponent who does, you gain protection from that player until your next turn\.", (p, m) =>
                new Script(c => MiddleScripts.NobleHeritage(c, WordIn(m, "n")))),
            new Rule(@"Sacrifice X (?<what>lands)\. For each land sacrificed this way, (?<then>[^.]+)\. You may play X additional lands this turn\. (?<rest>.+)", (p, m) =>
            {
                p._scope.UsesX = true;
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                p._scope.Factor = Amount.ThatMany;
                var then = p.ParseSentence(m.Groups["then"].Value);
                p._scope.Factor = null;
                p._scope.UsesFactor = false;
                var more = p.ParseSentence("you may play X additional lands this turn");
                return then == null || more == null ? null : p.Then(m, new Sequence(new Sacrifice(PlayerSet.You, Amount.X, filter), new Act(c => c.LastAmount = c.MovedCards.Count(o => o.From == ZoneType.Battlefield && o.Card.Looks.HasType("Land"))), then, more));
            }),
            new Rule(@"(?<who>Target player) shuffles up to (?<n>two|three|four) target cards from their graveyard into their library\.(?<rest>.*)", (p, m) =>
            {
                var index = p._scope.Targets.Count;
                var who = p.AddPlayerTarget(TargetSpec.Player);
                var first = p._scope.Targets.Count;
                var filter = new CardFilter("cards in that player's graveyard") { Where = (card, c) => c.Targets.Count <= index || c.Targets[index].PlayerId == null || card.OwnerId == c.Targets[index].PlayerId };
                for (var i = 0; i < WordIn(m, "n"); i++) p._scope.Targets.Add(new TargetSpec("target card from their graveyard", filter, ZoneType.Graveyard) { IsOptional = true, CanStop = true, IsDistinct = true });
                var cards = TargetRange(first, WordIn(m, "n"));
                return p.Then(m, new Act(c =>
                {
                    c.Game.MoveCards(cards.Find(c).Select(o => o.InstanceId).ToList(), ZoneType.Library);
                    foreach (var player in who.Find(c).ToList()) c.Game.Shuffle(player.PlayerId);
                }));
            }),
            new Rule(@"any (?<who>player|opponent) may (?<cost>[^.]+?)(?: of their choice)?\. If a player does, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var text = m.Groups["cost"].Value;
                var isHalf = text.StartsWith("pay half their life", StringComparison.OrdinalIgnoreCase);
                var cost = isHalf ? null : p.ParseCost(text);
                var then = cost == null && !isHalf ? null : p.ParseSentence(m.Groups["then"].Value);
                if (then == null) return null;
                var who = m.Groups["who"].Value == "opponent" ? PlayerSet.Opponents : PlayerSet.Everyone;
                var question = Capitalize(text.Substring(0, 1)) + text.Substring(1) + "?";
                return p.Then(m, new Script(c => MiddleScripts.AskWhoPays(c, who, player => cost ?? new Cost { Life = (player.Life + 1) / 2 }, question, then)));
            }),
            new Rule(@"(?<pump>~ gets \+1/\+0 until end of turn)\. When its power becomes (?<n>\d+) this way, (?<then>.+)", (p, m) =>
            {
                var pump = p.ParseSentence(m.Groups["pump"].Value);
                var then = pump == null ? null : p.ParseWhenYouDo(Capitalize(m.Groups["then"].Value.Substring(0, 1)) + m.Groups["then"].Value.Substring(1));
                var n = int.Parse(m.Groups["n"].Value);
                return then == null ? null : new Script(c => MiddleScripts.ReachPower(c, pump, n, then));
            }),
            new Rule(@"(?<may>you may )?copy that spell\. The copy targets ~\.", (p, m) => !p._scope.IsAboutCastSpell ? null
                : m.Groups["may"].Success ? (Effect)new OptionalMay("Copy that spell?", new Script(MiddleScripts.CopyForItself)) : new Script(MiddleScripts.CopyForItself)),
            new Rule(@"(?<before>.+? )?Whenever that creature (?<event>deals combat damage(?: to a player)?|deals damage|is dealt damage|attacks|dies) this turn, (?<then>.+)", (p, m) =>
            {
                var before = m.Groups["before"].Success ? p.ParseEffect(m.Groups["before"].Value.Trim()) : new Sequence();
                if (before == null || !((p._scope.That ?? p._scope.It) is CardSet that)) return null;
                var outer = p._scope;
                p._scope = outer.Copy();
                var when = p.ParseEvent("~ " + m.Groups["event"].Value);
                p._scope.It = p._scope.That = CardSet.TriggerCard;
                var count = p._scope.Targets.Count;
                var then = when == null || when.Count != 1 ? null : p.ParseEffect(m.Groups["then"].Value);
                var isUsable = then != null && p._scope.Targets.Count == count;
                p._scope = outer;
                return !isUsable ? null : new Sequence(before, new SetUpTrigger(m.Value.Substring(m.Groups["before"].Length), when[0], then) { Cards = that, IsRepeated = true, IsOnlyThisTurn = true });
            }),
            new Rule(@"Exile each opponent's graveyard\. When you do, choose up to one target creature card exiled this way\. Create a token that's a copy of that card, except (?<but>[^.]+)\.", (p, m) =>
            {
                const string cards = "cards exiled this way";
                var changes = ParseCopyChanges(m.Groups["but"].Value);
                if (changes == null) return null;
                var target = new TargetSpec("up to one target creature card exiled this way", new CardFilter("creature card exiled this way") { Where = (card, c) => card.Face.IsCreature && c.Recalled(cards).Contains(card.InstanceId) }, ZoneType.Exile) { IsOptional = true, CanStop = true };
                var then = new WhenYouDo("Create a token that's a copy of it.", new Mode("Create a token that's a copy of it.", new CreateTokenCopy(CardSet.Target(0), 1, null, changes), target));
                return new Script(c => MiddleScripts.ExileGraveyards(c, cards, then));
            }),
            new Rule(@"Defending player chooses a (?<what>[a-z ]*?creature card) in your graveyard\. You return that card to the battlefield with an additional \+1/\+1 counter on it\. The creature is a (?<type>[A-Z][a-z]+) in addition to its other types\.", (p, m) =>
            {
                var (who, filter) = (p.ParsePlayers("defending player"), p.ParsePileCards(m.Groups["what"].Value));
                return who == null || filter == null ? null : new Script(c => MiddleScripts.ReturnByOther(c, who, filter, m.Groups["type"].Value));
            }),
            new Rule("(?<who>target creature you control) deals X damage to (?<to>any other target) and X damage to itself, where X is its power\\.", (p, m) =>
            {
                var hurts = p.ParseSentence($"{m.Groups["who"].Value} deals damage equal to its power to {m.Groups["to"].Value}");
                return hurts == null ? null : new Sequence(hurts, new Act(c =>
                {
                    var card = CardSet.Target(0).Find(c).FirstOrDefault();
                    if (card != null) c.Game.DealDamage(card.InstanceId, GameTarget.Card(card.InstanceId), card.Power);
                }));
            }),
            new Rule("destroy (?<what>target [^.]+?) unless its controller has ~ deal damage to them equal to (?:his|her|its|their) power\\.", (p, m) => p.On(m, cards => new Script(c => MiddleScripts.DestroyUnlessHurt(c, cards)))),
            // An amount that later sentences use again.
            new Rule(@"(?<first>[^."",]*\bX\b[^."",]*), where X is (?<x>[^.""]+)\. (?<rest>.*\bX\b.*)", (p, m) =>
            {
                if (m.Groups["rest"].Value.Contains("where X is") || p._scope.X != null) return null;
                var x = p.ParseExpression(m.Groups["x"].Value);
                if (x == null) return null;
                p._scope.X = x;
                var all = p.ParseEffect($"{m.Groups["first"].Value}. {m.Groups["rest"].Value}");
                p._scope.X = null;
                return all;
            }),
            new Rule(@"The owner of (?<cards>target [^.]+?) shuffles it into their library(?:, then (?<then>draws [^.]+)|\. Then that player (?<then>[^.]+))\.", (p, m) => p.On(m, cards =>
            {
                const string owner = "the owner";
                p._scope.ThatPlayer = new PlayerSet("its owner", c => c.Recalled(owner).Select(c.State.GetPlayer).ToList());
                var discovers = Regex.Match(m.Groups["then"].Value, "^discovers X, where X is its mana value$", Options);
                var then = discovers.Success ? new Script(c => MiddleScripts.OwnerDiscovers(c, owner)) : p.ParseSentence("that player " + m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Act(c =>
                {
                    var card = cards.Find(c).FirstOrDefault();
                    c.RememberAs(owner, card == null ? Array.Empty<int>() : new[] { card.OwnerId });
                    c.RememberAs(owner + "'s card", card == null ? Array.Empty<int>() : new[] { card.ManaValue });
                    if (card == null) return;
                    c.Game.MoveCard(card.InstanceId, ZoneType.Library);
                    c.Game.Shuffle(card.OwnerId);
                }), then);
            })),
            new Rule(@"(?<mill>Each player mills [^.]+)\. (?<middle>[^.]+\. )?Until end of turn, you may cast a spell from among those cards\.", (p, m) =>
            {
                const string milled = "the milled cards";
                var mill = p.ParseSentence(m.Groups["mill"].Value);
                var middle = m.Groups["middle"].Success ? p.ParseEffect(m.Groups["middle"].Value.Trim()) : new Sequence();
                return mill == null || middle == null ? null : new Sequence(mill, new Act(c => c.RememberAs(milled, c.MovedCards.Where(o => o.From == ZoneType.Library).Select(o => o.Card.CardId))), middle,
                    new AllowPlaying(new CardSet(milled, c => c.Recalled(milled).Select(c.State.GetCard).Where(o => o.Zone != ZoneType.Library && o.Zone != ZoneType.Hand)), Duration.EndOfTurn) { OnlySpells = true, Most = 1 });
            }),
            new Rule(@"You may discard any number of cards\. If you do, (?<then>[^.]+)\.(?<keeps> Until end of turn, you don't lose this mana as steps and phases end\.)?", (p, m) =>
            {
                p._scope.ThatMuch = Amount.ThatMany;
                var then = p.ParseEffect($"{Capitalize(m.Groups["then"].Value.Substring(0, 1))}{m.Groups["then"].Value.Substring(1)}.{m.Groups["keeps"].Value}");
                return then == null ? null : new Script(c => MiddleScripts.DiscardAnyNumber(c, then));
            }),
            new Rule(@"(?<then>[^.]+) unless (?<who>target opponent) sacrifices an? (?<what>creature|permanent|nonland permanent)(?: of their choice)? or pays (?<n>\d+) life\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var then = p.ParseSentence(m.Groups["then"].Value);
                var who = p.ParsePlayers(m.Groups["who"].Value);
                return filter == null || then == null || who == null ? null
                    : new EachUnless(who, new[] { ($"Sacrifice a {m.Groups["what"].Value}", new Cost { Sacrifice = filter }), ($"Pay {m.Groups["n"].Value} life", new Cost { Life = int.Parse(m.Groups["n"].Value) }) }, then);
            }),
            new Rule(@"You may choose new targets for (?<cards>target instant or sorcery spell)\. Then copy that spell and you may choose new targets for the copy\.", (p, m) => p.On(m, cards => new Script(c => MiddleScripts.RetargetAndCopy(c, cards)))),
            new Rule(@"(?<before>.+?\.) You may play lands and cast spells from among the exiled cards for as long as they remain exiled\.(?<any> If you cast a spell this way, you may spend mana as though it were mana of any (?:color|type) to cast it\.)?", (p, m) =>
            {
                var before = p.ParseEffect(m.Groups["before"].Value);
                return before == null ? null : new Sequence(before, new AllowPlaying(new CardSet("the exiled cards", c => c.MovedCards.Where(o => o.To == ZoneType.Exile).Select(o => c.State.GetCard(o.Card.CardId)).Where(o => o.Zone == ZoneType.Exile).Distinct()),
                    Duration.Permanent) { SpendsAnyMana = m.Groups["any"].Success });
            }),
            new Rule(@"(?<cards>Target artifact) becomes an artifact creature\. If it isn't a (?<type>Vehicle), it has base power and toughness (?<p>\d+)/(?<t>\d+)\.", (p, m) => p.On(m, cards => new Act(c =>
            {
                foreach (var card in cards.Find(c).ToList())
                {
                    var change = new Modification { AddTypes = new[] { "Artifact", "Creature" } };
                    if (!card.Effective.HasType(m.Groups["type"].Value)) (change.SetPower, change.SetToughness) = (int.Parse(m.Groups["p"].Value), int.Parse(m.Groups["t"].Value));
                    c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, change, Duration.Permanent, c.ControllerId));
                }
            }))),
            new Rule(@"You may have that player gain control of (?<cards>equipped creature|~) until end of turn\. If you do, untap it\.", (p, m) =>
            {
                var (who, cards) = (p._scope.ThatPlayer, p.ParseCards(m.Groups["cards"].Value));
                return who == null || cards == null ? null : new Conditional(new Condition("there is something to give", c => cards.Find(c).Count > 0), new OptionalMay("Let that player control it until end of turn?", new Act(c =>
                {
                    var (player, those) = (who.Find(c).FirstOrDefault(), cards.Find(c).ToList());
                    if (player == null || those.Count == 0) return;
                    c.Game.AddContinuousEffect(new ContinuousEffect(those, new Modification(), Duration.EndOfTurn, c.ControllerId) { NewControllerId = player.PlayerId });
                    foreach (var card in those) c.Game.SetTapped(card.InstanceId, false);
                })));
            }),
            new Rule(@"Each opponent chooses an? (?<what>creature) with the greatest (?<stat>mana value|power) among creatures they control\. (?<then>Return|Destroy|Exile) those creatures(?: to their owners' hands)?\.", (p, m) =>
                new Script(c => MiddleScripts.PickGreatest(c, m.Groups["stat"].Value == "power" ? (Func<CardInstance, int>)(o => o.Power) : o => o.ManaValue, m.Groups["then"].Value.ToLowerInvariant()))),
            new Rule(@"You may exile one of them from your graveyard\. If you do, you may cast it this turn\.", (p, m) => new Script(MiddleScripts.ExileOneDiscarded)),
            new Rule(@"Each player chooses a nonland permanent they control\. Return all nonland permanents not chosen this way to their owners' hands\. Then you draw a card for each opponent who has more cards in their hand than you\.", (p, m) =>
                p.ParsePermanents("nonland permanent") is not CardFilter filter ? null : new Sequence(new KeepChosen(filter, 1, "return"),
                    new DrawCards(PlayerSet.You, new Amount("opponents with more cards", c => PlayerSet.Opponents.Find(c).Count(o => o.Hand.Count > c.Controller.Hand.Count))))),
            new Rule(@"(?<who>Creatures you control) gain (?<keywords>[a-z ]+) until end of turn and can't be blocked by creature tokens this turn\.", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                return keywords == null ? null : new Act(c =>
                {
                    var those = c.Controller.Battlefield.Where(o => o.IsCreature).ToList();
                    if (those.Count == 0) return;
                    c.Game.AddContinuousEffect(new ContinuousEffect(those, new Modification { Keywords = keywords.ToArray() }, Duration.EndOfTurn, c.ControllerId));
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                    {
                        Rule = new RuleChange(RuleType.BlockRestriction) { Cards = Fixed(those, "those creatures"), OtherCards = new CardFilter("other creatures") { Where = (o, _) => !o.IsToken } }
                    }, Duration.EndOfTurn);
                });
            }),
            new Rule(@"Until end of turn, (?<cards>target creature with defender) gains haste, can attack as though it didn't have defender, and assigns combat damage equal to its toughness rather than its power\.", (p, m) => p.On(m, cards =>
                new GrantKeywordUntilEot(cards, "Haste", Keyword.AttacksDespiteDefender, Keyword.DamageByToughness))),
            new Rule(@"For each color, put a \+1/\+1 counter on an? (?<type>[A-Z][a-z]+) you control of that color\. If you put \+1/\+1 counters on five \k<type>s this way, you win the game\.", (p, m) =>
                new Script(c => MiddleScripts.CallSpirits(c, m.Groups["type"].Value))),
            new Rule(@"Each player may discard their hand and draw (?<n>[a-z]+) cards\. Then ~ deals (?<damage>\d+) damage to each opponent who discarded their hand this way\.", (p, m) =>
                new Script(c => MiddleScripts.NewHands(c, WordIn(m, "n"), int.Parse(m.Groups["damage"].Value)))),
            new Rule(@"(?<search>Search your library for .+?\.) When you search your library this way, (?<then>.+)", (p, m) =>
            {
                var search = p.ParseEffect(m.Groups["search"].Value);
                var then = search == null ? null : p.ParseWhenYouDo(Capitalize(m.Groups["then"].Value.Substring(0, 1)) + m.Groups["then"].Value.Substring(1));
                return then == null ? null : new Sequence(search, then);
            }),
            new Rule(@"whenever a player casts an? (?<what>[a-z ]+? spell) this turn, that player copies it and may choose new targets for the copy\.", (p, m) => p.ParseEvent($"a player casts a {m.Groups["what"].Value}") is not { Count: 1 } when ? null
                : new SetUpTrigger(m.Value, when[0], new Script(MiddleScripts.CasterCopies)) { IsRepeated = true, IsOnlyThisTurn = true }),
            new Rule(@"Exile all creatures except those that share a creature type with a creature that convoked ~, all artifacts, and all enchantments\.", (p, m) => new Act(MiddleScripts.TurnToDust)),
                        new Rule(@"Each player sacrifices all other creatures they control\. Then each player returns all creature cards from their graveyard that weren't put there this way to the battlefield\.", (p, m) => new Script(MiddleScripts.LastGift)),
            new Rule(@"(?<first>[^.]+)\. You may cast that card by (?<cost>discarding a card) rather than paying its mana cost\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                return first == null || !((p._scope.That ?? p._scope.It) is CardSet that) ? null
                    : new Sequence(first, new CastNow(that) { IsFree = false, InsteadOfMana = ManaCost.Parse("{0}"), Extra = new Cost { Discard = new CardFilter("card"), DiscardCount = 1 } });
            }),
            new Rule(@"~ deals (?<n>\d+) damage to any target\. Then that player or that permanent's controller may pay (?<cost>MANA)\. If the player does, they may copy ~ and may choose a new target for that copy\.", (p, m) =>
            {
                p._scope.Targets.Add(TargetSpec.AnyTarget);
                return new Script(c => MiddleScripts.Chain(c, int.Parse(m.Groups["n"].Value), Cost.OfMana(m.Groups["cost"].Value)));
            }),
            new Rule(@"Reveal the top two cards of your library\. An opponent chooses one of them\. Put that card into your hand and exile the other with an? (?<type>[a-z]+) counter on it\.", (p, m) =>
                new Script(c => MiddleScripts.OpponentPicks(c, m.Groups["type"].Value))),
            new Rule(@"Put a card you own with an? (?<type>[a-z]+) counter on it from exile into your hand\.", (p, m) => new Script(c => MiddleScripts.TakeMarked(c, m.Groups["type"].Value))),
            new Rule(@"Choose up to one target creature\. Put a \+1/\+1 counter and a counter from among (?<list>[a-z, ]+) on it\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("up to one target creature", CardFilter.Creature) { IsOptional = true });
                var kinds = Regex.Split(m.Groups["list"].Value, ", (?:or )?|,? or ").ToList();
                return new Script(c => MiddleScripts.CounterOfChoice(c, CardSet.Target(0), kinds));
            }),
            new Rule(@"Each player chooses an artifact, a creature, an enchantment, and a planeswalker from among the nonland permanents they control, then sacrifices the rest\.", (p, m) =>
                new Script(c => MiddleScripts.KeepOneOfEach(c, new[] { "Artifact", "Creature", "Enchantment", "Planeswalker" }))),
            new Rule(@"(?<first>[^.]+)\. You may play (?:that card|those cards|them) this turn\. You may cast (?<what>[A-Z][a-z]+ spells) this way without paying their mana costs\.", (p, m) =>
            {
                var (first, spells) = (p.ParseSentence(m.Groups["first"].Value), p.ParseSpells(m.Groups["what"].Value)?.Filter);
                return first == null || spells == null || !((p._scope.Those ?? p._scope.That ?? p._scope.It) is CardSet cards) ? null
                    : new Sequence(first, new AllowPlaying(cards, Duration.EndOfTurn), new AllowPlaying(cards, Duration.EndOfTurn) { OnlySpells = true, IsFree = true, Spells = spells });
            }),
            new Rule(@"Search that player's library for an? (?<what>[a-z ]+? card) and exile it\. Then that player shuffles\. Until end of turn, you may play that card\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter && p._scope.ThatPlayer is PlayerSet who ? new Script(c => MiddleScripts.StealFromLibrary(c, who, filter)) : null),
            new Rule(@"Starting with the next opponent in turn order, each player chooses a creature you don't control\. Destroy the chosen creatures\.", (p, m) => new Script(MiddleScripts.SadisticGame)),
            new Rule(@"You may search your library for an? (?<what>[a-z ]+? card), reveal it, then shuffle\. Put that card into your hand if (?<if>[^.]+)\. Otherwise, put that card on top of your library\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter && p.ParseCondition(m.Groups["if"].Value) is Condition condition ? new Script(c => MiddleScripts.FindForHandOrTop(c, filter, condition)) : null),
            new Rule(@"Surveil (?<n>\d+), then choose an instant or sorcery card in your graveyard\. You may cast it this turn\. If that spell would be put into your graveyard, exile it instead\.", (p, m) =>
                p.ParseSentence("surveil " + m.Groups["n"].Value) is Effect surveil ? new Sequence(surveil, new Script(MiddleScripts.ChooseToCastLater)) : null),
            new Rule(@"Look at defending player's hand\. You may put a creature card from it onto the battlefield under your control tapped and attacking that player or a planeswalker they control\. Return that creature to its owner's hand at the beginning of the next end step\.", (p, m) =>
                p.ParsePlayers("defending player") is PlayerSet who ? new Script(c => MiddleScripts.Recruit(c, who)) : null),
            new Rule(@"Choose up to one target artifact, up to one target creature, and up to one target land\. Untap the chosen permanents you control\. Tap the chosen permanents you don't control\.(?<rest>.*)", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                foreach (var type in new[] { "artifact", "creature", "land" }) p._scope.Targets.Add(new TargetSpec("up to one target " + type, new CardFilter(type, Capitalize(type))) { IsOptional = true });
                var cards = TargetRange(first, 3);
                return p.Then(m, new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList()) c.Game.SetTapped(card.InstanceId, card.ControllerId != c.ControllerId);
                }));
            }),
            new Rule(@"Choose up to one target (?<what>artifact or creature card in your graveyard)\. You get (?<gain>(?:\{E\})+)\. (?:Then )?you may pay an amount of \{E\} equal to that card's mana value\. If you do, return it from your graveyard to the battlefield\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("up to one target " + m.Groups["what"].Value, new CardFilter("artifact or creature card", "Artifact", "Creature") { Side = Side.You }, ZoneType.Graveyard) { IsOptional = true });
                return new Script(c => MiddleScripts.JoltAwake(c, m.Groups["gain"].Length / 3));
            }),
            new Rule(@"(?<what>Target artifact creature)'s controller sacrifices it\. That player may search their library for (?<card>[^,.]+ card), put it onto the battlefield, then shuffle\.", (p, m) =>
            {
                var (cards, filter) = (p.ParseCards(m.Groups["what"].Value), p.ParsePileCards(Regex.Replace(m.Groups["card"].Value, "^an? ", "")));
                return cards == null || filter == null ? null : new Script(c => MiddleScripts.TradeIn(c, cards, filter));
            }),
            new Rule(@"Two target players exchange life totals\. You create an X/X (?<token>[^.]+? token), where X is the difference between those players' life totals\.", (p, m) =>
            {
                p._scope.X = Amount.ThatMany;
                var token = p.ParseTokenDefinition("X/X " + m.Groups["token"].Value);
                (p._scope.X, p._scope.UsesX) = (null, false);
                if (token == null) return null;
                p._scope.Targets.Add(new TargetSpec("target player", null) { Players = Side.Any, IsDistinct = true });
                p._scope.Targets.Add(new TargetSpec("target player", null) { Players = Side.Any, IsDistinct = true });
                return new Act(c => MiddleScripts.Transfuse(c, token));
            }),
            new Rule(@"Each player exiles the top card of their library\. Until your next end step, each player may play the card they exiled this way\.", (p, m) => new Act(MiddleScripts.StreetFood)),
            new Rule(@"Flip (?<n>[a-z]+) coins\. Take an extra turn after this one for each coin that comes up heads\.", (p, m) => new FlipCoins(WordIn(m, "n"), new Act(c => c.Game.AddExtraTurn(c.ControllerId)), new Act(_ => { }))),
            new Rule(@"Counter target activated or triggered ability from an? (?<what>artifact or enchantment) source\. If a permanent's ability is countered this way, destroy that permanent\.", (p, m) =>
            {
                var types = Regex.Split(m.Groups["what"].Value, " or ").Select(Capitalize).ToList();
                p._scope.Targets.Add(new TargetSpec("target activated or triggered ability from an artifact or enchantment source", null) { Abilities = (item, c) => types.Any(c.State.GetCard(item.SourceCardId).Effective.HasType) });
                return new Act(MiddleScripts.CounterAndDestroy);
            }),
            new Rule(@"Add (?<n>two|three|four|five|six) \{(?<mana>[WUBRG])\}\. Until end of combat, you don't lose this mana as steps end\.", (p, m) =>
                new Act(c => c.Game.AddCombatMana(c.ControllerId, ParseManaLetter(m.Groups["mana"].Value), WordIn(m, "n")))),
            new Rule(@"Create a token that's a copy of (?<card>[^.]+)\. It enters tapped and attacking that player\.(?<rest>.*)", (p, m) =>
            {
                if (!(p._scope.ThatPlayer is PlayerSet who) || p.ParseTokenCopy($"a tapped token that's a copy of {m.Groups["card"].Value}") is not Effect create) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return p.Then(m, new Script(c => MiddleScripts.AttackEach(c, who, create)));
            }),
            new Rule(@"Exile all cards from that player's hand\. They draw that many cards\.(?<rest>.*)", (p, m) => !(p._scope.ThatPlayer is PlayerSet who) ? null : p.Then(m, new Act(c =>
            {
                foreach (var player in who.Find(c).ToList())
                {
                    var hand = player.Hand.Select(o => o.InstanceId).ToList();
                    c.Game.MoveCards(hand, ZoneType.Exile);
                    c.Game.DrawCards(player.PlayerId, hand.Count);
                }
            }))),
            new Rule(@"You may sacrifice one of them\. If you do, (?<then>.+)", (p, m) =>
            {
                var before = p._scope.Sacrificed;
                p._scope.Sacrificed = new CardSet("the sacrificed creature", c => c.Recalled("the sacrificed creature").Select(c.State.GetCard));
                var then = p.ParseEffect(Capitalize(m.Groups["then"].Value.Substring(0, 1)) + m.Groups["then"].Value.Substring(1));
                p._scope.Sacrificed = before;
                return then == null ? null : new Script(c => MiddleScripts.SacrificeOneOfThem(c, then));
            }),
            new Rule(@"Exile the top X cards of their library\. You may cast any number of spells with mana value X or less from among them without paying their mana costs\.", (p, m) =>
            {
                var (who, x) = (p._scope.ThatPlayer, p._scope.X);
                return who == null || x == null ? null : new Sequence(new ExileTop(who, x), new CastNow(CardSet.Selected) { IsAnyNumber = true, MaximumManaValue = x });
            }),
            new Rule(@"You may pay (?:X life, where X is (?<x>[^.]+)|that much life)\. If you do, (?<then>.+)", (p, m) =>
            {
                var life = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : p._scope.ThatMuch;
                if (life == null) return null;
                var before = p._scope.X;
                p._scope.X = life;
                var then = p.ParseEffect(Capitalize(m.Groups["then"].Value.Substring(0, 1)) + m.Groups["then"].Value.Substring(1));
                p._scope.X = before;
                return then == null ? null : new Script(c => MiddleScripts.PayLifeFor(c, life, then));
            }),
            new Rule(@"Choose (?<cards>target creature)\. Whenever that creature is dealt damage this turn, it deals that much damage to each other creature and each player\.", (p, m) => p.On(m, cards =>
                new SetUpTrigger(m.Value, new TriggerCondition(TriggerType.IsDealtDamage, TriggerSubject.Source), new Act(MiddleScripts.ArcBack)) { Cards = cards, IsRepeated = true, IsOnlyThisTurn = true })),
            new Rule(@"Pay any amount of mana\. Look at (?:that many cards from the top|the top that many cards) of your library, then put one of those cards into your hand and the rest on the bottom of your library in a random order\.", (p, m) =>
            {
                var before = (p._scope.X, p._scope.UsesX);
                p._scope.X = Amount.ThatMany;
                var then = p.ParseEffect("Look at the top X cards of your library. Put one of them into your hand and the rest on the bottom of your library in a random order.");
                (p._scope.X, p._scope.UsesX) = before;
                return then == null ? null : new PayAnyX("{X}", then);
            }),
            new Rule(@"(?<may>You may )?search your library and/or graveyard for (?<what>an? [^.,]+? card), put it onto the battlefield, and if you search your library this way, shuffle\.", (p, m) =>
            {
                if (!(p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "^an? ", "")) is CardFilter filter)) return null;
                var search = new SearchLibraryAndGraveyard(filter, ZoneType.Battlefield);
                return m.Groups["may"].Success ? new OptionalMay("Search for " + m.Groups["what"].Value + "?", search) : (Effect)search;
            }),
            new Rule(@"Return up to (?<n>[a-z]+) target (?<what>[a-z]+ cards) with different names from your graveyard to the battlefield\.", (p, m) =>
            {
                var (filter, first, n) = (p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options)), p._scope.Targets.Count, WordIn(m, "n"));
                if (filter == null) return null;
                var yours = new CardFilter(filter.Text + " in your graveyard") { Side = Side.You, Where = (card, c) => filter.Matches(card, c) };
                for (var i = 0; i < n; i++) p._scope.Targets.Add(new TargetSpec("target " + filter.Text, yours, ZoneType.Graveyard) { IsOptional = true, CanStop = true, IsDistinct = true, HasOwnName = true });
                var cards = TargetRange(first, n);
                return new Script(c => c.Game.PutOntoBattlefieldTogether(cards.Find(c).Select(o => o.InstanceId).ToList(), _ => c.ControllerId, false));
            }),
            new Rule(@"Exile the top X cards of (?<who>their|that player's) library, where X is the amount of damage dealt\. You may cast any number of spells with mana value X or less from among them without paying their mana costs\.", (p, m) =>
            {
                if (p._scope.ThatPlayer is not PlayerSet who) return null;
                var dealt = new Amount("the damage", c => c.Trigger?.Amount ?? 0);
                return new Sequence(new ExileTop(who, dealt), new CastNow(CardSet.Selected) { IsAnyNumber = true, IsFree = true, MaximumManaValue = dealt });
            }),
            new Rule(@"Spells you cast this turn that are (?<one>[a-z]+) and/or (?<two>[a-z]+) cost \{X\} less to cast, where X is (?<x>[^.]+)\.", (p, m) =>
            {
                var (x, colors) = (p.ParseExpression(m.Groups["x"].Value), new[] { ParseColor(m.Groups["one"].Value), ParseColor(m.Groups["two"].Value) });
                if (x == null || colors.Contains(null)) return null;
                var spells = new CardFilter("those spells") { Where = (card, _) => card.Effective.Colors.Any(c => colors.Contains(c)) };
                return new Act(c =>
                {
                    var less = Math.Max(0, x.Evaluate(c));
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { CostChange = new CostChange(spells, Side.You, ManaCost.Parse("{" + less + "}")) }, Duration.EndOfTurn);
                });
            }),
            new Rule(@"You may pay X life, where X is (?<x>[^.]+)\. If you do, (?<then>.+\.) Do this only once each turn\.", (p, m) =>
            {
                var x = p.ParseExpression(m.Groups["x"].Value);
                if (x == null) return null;
                var before = (p._scope.X, p._scope.UsesX);
                p._scope.X = x;
                var then = p.ParseEffect(m.Groups["then"].Value);
                (p._scope.X, p._scope.UsesX) = before;
                if (then == null) return null;
                var mark = new object();
                var marked = new Sequence(new Act(c => c.Source.UseOncePerTurn(mark)), then);
                return new Script(c => c.Source.WasUsedThisTurn(mark) ? Enumerable.Empty<ChoiceRequest>() : LateScripts.PayLifeFor(c, x, marked));
            }),
        };
    }
}

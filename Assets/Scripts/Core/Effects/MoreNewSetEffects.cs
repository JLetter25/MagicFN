using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What cards of the newest sets do when it takes more than a few lines. See OracleParser.NewSetsMore.cs.</summary>
    internal static class MoreNewSetScripts
    {
        /// <summary>"Each of those creatures has ... for as long as it has an odor counter on it": each of them looks at its own counters.</summary>
        public static IEnumerable<ChoiceRequest> EachWhileItHasCounter(EffectContext c, CardSet cards, Modification change, string type)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                var one = new CardSet(card.Name, _ => new[] { card });
                foreach (var request in new WhileItHasCounter(new ChangeUntilEot(one, _ => change), one, type).Run(c)) yield return request;
            }
        }

        /// <summary>
        /// "Put ten charge counters on it. If you do, remove ten charge counters from it at the beginning of the next end step." When it gets none, there
        /// is nothing to do later.
        /// </summary>
        public static IEnumerable<ChoiceRequest> PutForNow(EffectContext c, CardSet cards, string type, int count)
        {
            var before = cards.Find(c).ToDictionary(o => o, o => o.GetCounters(type));
            foreach (var card in before.Keys) c.Game.AddCounters(card.InstanceId, type, count);
            c.Selected.Clear();
            c.Selected.AddRange(before.Where(o => o.Key.GetCounters(type) > o.Value).Select(o => o.Key.InstanceId));
            if (c.Selected.Count == 0) yield break;
            var later = new SetUpTrigger($"At the beginning of the next end step, remove {Wording.Number(count)} {type} counters from it.", new TriggerCondition(TriggerType.EndStep), new RemoveCounters(CardSet.Selected, type, count));
            foreach (var request in later.Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Spells

        /// <summary>"If you cast a spell this way, ..." happens as soon as it is cast, before anything of it resolves.</summary>
        public static IEnumerable<ChoiceRequest> CastAndThen(EffectContext c, CastNow cast, Effect then)
        {
            c.LastAmount = 0;
            foreach (var request in cast.Run(c)) yield return request;
            if (c.LastAmount < 1) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"Create a copy of this card. You may cast the copy." It is paid for like any other spell, and a copy that is not cast is gone (704.5e).</summary>
        public static IEnumerable<ChoiceRequest> CastCopyOfItself(EffectContext c)
        {
            if (!c.IsSourceStillThere) yield break;
            var copy = c.Game.CopyCard(c.Source.InstanceId, c.ControllerId);
            foreach (var request in new CastNow(new CardSet(copy.Name, _ => new[] { copy })) { IsFree = false }.Run(c)) yield return request;
            if (copy.Zone == ZoneType.Exile) c.State.StrayTokens.Add(copy);
        }

        /// <summary>For Cmdr. Troi. Whoever casts nothing, or cannot, does not do it.</summary>
        /// <param name="who">Whose hand it is, and who casts.</param>
        /// <param name="otherwise">What happens when nothing is cast.</param>
        public static IEnumerable<ChoiceRequest> LetCastAndCopy(EffectContext c, PlayerSet who, Effect otherwise)
        {
            c.LastAmount = 0;
            var hand = new CardSet("the cards in their hand", x => who.Find(x).SelectMany(p => p.Hand).ToList());
            foreach (var request in new CastNow(hand) { Who = who }.Run(c)) yield return request;
            var spell = c.LastAmount > 0 ? c.State.Stack.LastOrDefault(i => i.Kind == StackItemKind.Spell) : null;
            var then = c.LastAmount > 0 ? new CopyOnStack(_ => spell) { MayChooseTargets = true } : otherwise;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Kuroki, Thief of Talents.</summary>
        /// <param name="who">Who may draw, and whose hand is looked at then.</param>
        /// <param name="otherwise">What happens when that player does not draw.</param>
        /// <param name="threat">The same in words.</param>
        public static IEnumerable<ChoiceRequest> DrawAndLend(EffectContext c, PlayerSet who, int count, Effect otherwise, Question threat)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var draws = new DrawCards(who, count);
            var isYes = false;
            if (draws.IsPossible(c))
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: draw {Wording.Count(count, "card")}? Then {c.Controller.Name} looks at your hand and may cast a spell from it without paying its mana cost. " +
                    $"If you don't, this happens: {threat.For(c, player)}", c.Source.InstanceId, "Draw", "Don't");
                yield return ask;
                isYes = ask.IsYes;
            }
            if (!isYes)
            {
                foreach (var request in otherwise.Run(c)) yield return request;
                yield break;
            }
            foreach (var request in draws.Run(c)) yield return request;
            c.Game.Write($"{c.Controller.Name} looks at the hand of {player.Name}.");
            c.Game.LookAt(c.ControllerId, player.Hand);
            foreach (var request in new CastNow(new CardSet("the cards in their hand", _ => player.Hand.ToList())).Run(c)) yield return request;
        }

        /// <summary>
        /// For Itazura, Lingering Wick. The opponents choose in turn order, but nobody hears a number before all of them have chosen. Whoever has the
        /// highest one is hurt first, and casts a spell only then.
        /// </summary>
        public static IEnumerable<ChoiceRequest> HighestBid(EffectContext c, int count)
        {
            foreach (var request in new ExileTop(PlayerSet.You, count).Run(c)) yield return request;
            var cards = c.FindSelected().Where(o => o.Zone == ZoneType.Exile).ToDictionary(o => o, o => o.ZoneChangeCount);
            IEnumerable<CardInstance> Left() => cards.Where(o => o.Key.Zone == ZoneType.Exile && o.Key.ZoneChangeCount == o.Value).Select(o => o.Key).ToList();

            var opponents = PlayerSet.Opponents.Find(c).ToList();
            var chosen = new List<(PlayerState Player, int Number)>();
            // A higher number than everybody's life changes nothing.
            var most = Math.Max(20, opponents.Select(p => p.Life).DefaultIfEmpty(0).Max() + 1);
            foreach (var opponent in opponents)
            {
                var ask = new ChoiceRequest(ChoiceType.X, opponent.PlayerId, $"{c.Source.Name}: secretly choose a number. Whoever has the highest number is dealt that much damage, and may cast one of the exiled cards without paying its mana cost.",
                    Enumerable.Range(0, most + 1).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId).Showing(cards.Keys);
                yield return ask;
                if (!ask.WasLeftOpen) chosen.Add((opponent, ask.Value));
            }
            foreach (var (player, number) in chosen) c.Game.Write($"{player.Name} chose {number}.");
            if (chosen.Count > 0)
            {
                var highest = chosen.Max(o => o.Number);
                var leader = chosen.First(o => o.Number == highest).Player;
                if (chosen.Count(o => o.Number == highest) > 1)
                {
                    var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: which opponent with the highest number, {highest}?",
                        chosen.Where(o => o.Number == highest).Select(o => new ChoiceOption(o.Player.Name, value: o.Player.PlayerId) { Target = GameTarget.Player(o.Player.PlayerId) }), c.Source.InstanceId);
                    yield return ask;
                    leader = c.State.GetPlayer(ask.Value);
                }
                c.Game.DealDamage(c.Source.InstanceId, new[] { GameTarget.Player(leader.PlayerId) }, highest);
                if (c.State.IsMoveOpen) yield return null;
                foreach (var request in new CastNow(new CardSet("those cards", _ => Left())) { Who = new PlayerSet("that player", _ => new[] { leader }) }.Run(c)) yield return request;
            }
            var rest = Left().ToList();
            if (rest.Count == 0) yield break;
            var take = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you put into your hand?", rest, "Take {0}").Showing(rest);
            if (rest.Count > 1) yield return take;
            c.Game.MoveCard(rest.Count > 1 ? take.CardId.Value : rest[0].InstanceId, ZoneType.Hand);
        }

        // ---------------------------------------------------------------- Later

        /// <summary>
        /// "At the beginning of the end step on your next turn, ..." This turn is not the next one, and a turn without that step does not put it off.
        /// </summary>
        public static IEnumerable<ChoiceRequest> AtEndOfNextTurn(EffectContext c, string text, Effect then)
        {
            var (turn, before, you) = (c.State.TurnNumber, c.State.PastTurns.Count, c.ControllerId);
            var when = new TriggerCondition(TriggerType.EndStep)
            {
                Player = Side.You, Fits = (_, x) => x.State.TurnNumber > turn && !x.State.PastTurns.Skip(before + 1).Any(t => t.PlayerId == you)
            };
            return new SetUpTrigger(text, when, then).Run(c);
        }

        /// <summary>
        /// "Each player may create ... Each opponent who does can't attack you during their next turn." They decide in turn order, and then everything is
        /// created at the same time. Your planeswalkers and battles can still be attacked.
        /// </summary>
        /// <param name="what">What they may do, for the question.</param>
        /// <param name="create">Does it for everybody who has voted 1.</param>
        public static IEnumerable<ChoiceRequest> OfferForPeace(EffectContext c, string what, Effect create)
        {
            c.Votes.Clear();
            foreach (var player in PlayerSet.Everyone.Find(c).ToList())
            {
                var isYou = player.PlayerId == c.ControllerId;
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: {what}?{(isYou ? "" : $" If you do, you can't attack {c.Controller.Name} during your next turn.")}", c.Source.InstanceId, "Create", "Don't");
                yield return ask;
                c.Votes.Add((player.PlayerId, ask.IsYes ? 1 : 0));
            }
            if (c.Votes.All(v => v.Choice == 0)) yield break;
            foreach (var request in create.Run(c)) yield return request;
            foreach (var (playerId, _) in c.Votes.Where(v => v.Choice == 1 && v.PlayerId != c.ControllerId).ToList()) MiddleScripts.KeepAway(c, playerId, onlyYou: true);
        }

        // ---------------------------------------------------------------- Colors and counters

        /// <summary>"Becomes the color of your choice and gains hexproof from that color": one color for both.</summary>
        /// <param name="keyword">Protection or hexproof, without the color.</param>
        public static IEnumerable<ChoiceRequest> BecomeColorSafely(EffectContext c, CardSet cards, string keyword)
        {
            var colors = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
            var ask = new ChoiceRequest(ChoiceType.Color, c.ControllerId, $"{c.Source.Name}: choose a color.", colors.Select((o, i) => new ChoiceOption(ManaCost.NameColor(o), value: i)), c.Source.InstanceId);
            yield return ask;
            var color = colors[ask.Value];
            c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c).ToList(), new Modification { SetColors = new[] { color }, Keywords = new[] { keyword + ManaCost.NameColor(color) } }, Duration.EndOfTurn, c.ControllerId));
        }

        /// <summary>The kinds of counters on a permanent or player. Null is poison.</summary>
        public static IEnumerable<string> FindKinds(EffectContext c, GameTarget target)
        {
            if (target.PlayerId is int id)
            {
                var player = c.State.GetPlayer(id);
                return player.Counters.Where(o => o.Value > 0).Select(o => o.Key).Concat(player.PoisonCounters > 0 ? new string[] { null } : Array.Empty<string>()).ToList();
            }
            return target.CardId is int cardId ? c.State.GetCard(cardId).Counters.Where(o => o.Value > 0).Select(o => o.Key).ToList() : new List<string>();
        }

        /// <summary>"For each kind of counter on target permanent or player, give that permanent or player another counter of that kind."</summary>
        public static void GiveOneOfEach(EffectContext c, GameTarget target)
        {
            var kinds = FindKinds(c, target).ToList();
            c.Game.PutTogether(() =>
            {
                foreach (var kind in kinds)
                {
                    if (target.CardId is int cardId) c.Game.AddCounters(cardId, kind, 1);
                    else if (kind == null) c.Game.AddPoison(target.PlayerId.Value, 1);
                    else c.Game.AddPlayerCounters(target.PlayerId.Value, kind, 1);
                }
            });
        }

        // ---------------------------------------------------------------- Cards

        /// <summary>One card from the graveyard of each opponent who has such a card. Nothing is targeted, and all of them are chosen before any of them moves.</summary>
        public static IEnumerable<ChoiceRequest> ChooseFromEachGraveyard(EffectContext c, CardFilter filter)
        {
            var chosen = new List<int>();
            foreach (var opponent in PlayerSet.Opponents.Find(c).ToList())
            {
                var cards = opponent.Graveyard.Where(o => filter.Matches(o, c)).ToList();
                if (cards.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card from {opponent.Name}'s graveyard do you put onto the battlefield?", cards, "{0}").Showing(cards);
                if (cards.Count > 1) yield return ask;
                chosen.Add(cards.Count > 1 ? ask.CardId.Value : cards[0].InstanceId);
            }
            c.Selected.Clear();
            c.Selected.AddRange(chosen);
        }

        /// <summary>For Cloak and Dagger, Entwined. A card returns to the hand from which it came, and a creature to the battlefield.</summary>
        /// <param name="who">Whose hand is revealed.</param>
        /// <param name="held">What can be exiled from it.</param>
        /// <param name="chosen">What can be exiled from the battlefield instead.</param>
        public static IEnumerable<ChoiceRequest> ExileFromHandOrBoard(EffectContext c, PlayerSet who, CardFilter held, CardSet chosen)
        {
            foreach (var request in new ShowHand(who).Run(c)) yield return request;
            // If the permanent is gone already, nothing is exiled (610.3b).
            if (!c.IsSourceStillThere) yield break;
            var hand = who.Find(c).SelectMany(p => p.Hand).ToList();
            var options = hand.Where(o => held.Matches(o, c)).Select(o => new ChoiceOption($"Exile {o.Name} from the hand", o.InstanceId))
                .Concat(chosen.Find(c).Select(o => new ChoiceOption($"Exile {o.Name} from the battlefield", o.InstanceId))).ToList();
            if (options.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Card, c.ControllerId, $"{c.Source.Name}: exile one of these until {c.Source.Name} leaves the battlefield?", options.Append(new ChoiceOption("Nothing")), c.Source.InstanceId).Showing(hand);
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            c.Game.MoveCards(new[] { id }, ZoneType.Exile);
            if (c.State.IsMoveOpen) yield return null;
            if (c.State.GetCard(id).Zone == ZoneType.Exile) c.Game.LinkExiledCards(c.Item, new[] { id }, true);
        }

        /// <summary>
        /// "Target opponent reveals X cards from their hand. You choose one of those cards. That player exiles it." They choose what they reveal, and
        /// reveal everything when they have no more than that. The chosen card is the one that "it" means afterwards.
        /// </summary>
        public static IEnumerable<ChoiceRequest> ChooseOfRevealed(EffectContext c, PlayerSet who, Amount count, bool isExiled)
        {
            c.Selected.Clear();
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var n = Math.Max(0, count.Evaluate(c));
            var (left, shown) = (player.Hand.ToList(), new List<CardInstance>());
            if (left.Count <= n) shown.AddRange(left);
            while (shown.Count < n && shown.Count < left.Count)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which {Wording.Count(n - shown.Count, shown.Count == 0 ? "card" : "more card")} do you reveal? {c.Controller.Name} chooses one of them.",
                    left.Except(shown), "Reveal {0}").Showing(left, o => shown.Contains(o) ? "revealed" : null);
                yield return ask;
                shown.Add(c.State.GetCard(ask.CardId.Value));
            }
            if (shown.Count == 0) yield break;
            c.Game.Write($"{player.Name} reveals {string.Join(", ", shown.Select(o => o.Name))}.");
            var one = shown[0];
            if (shown.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which of these cards does {player.Name} {(isExiled ? "exile" : "discard")}?", shown, "{0}").Showing(shown);
                yield return ask;
                one = c.State.GetCard(ask.CardId.Value);
            }
            if (!isExiled)
            {
                foreach (var request in c.Game.DiscardByEffect(player.PlayerId, new[] { one.InstanceId })) yield return request;
            }
            else
            {
                c.Game.MoveCards(new[] { one.InstanceId }, ZoneType.Exile);
                if (c.State.IsMoveOpen) yield return null;
                if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, new[] { one.InstanceId }, false);
            }
            c.Selected.Clear();
            if (!isExiled || one.Zone == ZoneType.Exile) c.Selected.Add(one.InstanceId);
        }

        /// <summary>"Exile up to one creature card from that player's graveyard." Nothing is targeted.</summary>
        public static IEnumerable<ChoiceRequest> ChooseFromGraveyardOf(EffectContext c, PlayerSet who, CardFilter filter, string does)
        {
            c.Selected.Clear();
            var cards = who.Find(c).SelectMany(p => p.Graveyard).Where(o => filter.Matches(o, c)).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you {does}?", cards, Wording.Capitalize(does) + " {0}", "None").Showing(cards);
            yield return ask;
            if (ask.CardId is int id) c.Selected.Add(id);
        }

        /// <summary>"You may put a land card from among them into your hand", for cards that were milled just now, and perhaps "If you don't, ...".</summary>
        /// <param name="otherwise">What happens when none of them was put into the hand, also when none could be. Null for nothing.</param>
        public static IEnumerable<ChoiceRequest> TakeMilled(EffectContext c, CardFilter filter, Effect otherwise)
        {
            if (c.State.IsMoveOpen) yield return null;
            var milled = c.FindSelected().ToList();
            var options = milled.Where(o => filter.Matches(o, c)).ToList();
            if (options.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: put {Wording.One(filter.Text)} into your hand?", options, "Take {0}", "Take nothing").Showing(milled);
                yield return ask;
                if (ask.CardId is int id)
                {
                    c.Game.MoveCard(id, ZoneType.Hand);
                    yield break;
                }
            }
            if (otherwise != null) foreach (var request in otherwise.Run(c)) yield return request;
        }

        /// <summary>For Sanar, Innovative First-Year.</summary>
        public static IEnumerable<ChoiceRequest> ExileOneOfEachColor(EffectContext c)
        {
            var (pile, chosen) = (c.Pile, new List<CardInstance>());
            c.Selected.Clear();
            var colors = c.Controller.Battlefield.SelectMany(o => o.Effective.Colors).Distinct().OrderBy(o => o).ToList();
            foreach (var color in pile == null ? new List<ManaType>() : colors)
            {
                var options = pile.Rest.Where(o => o.Effective.Colors.Contains(color) && !chosen.Contains(o)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: exile a {ManaCost.NameColor(color)} card? You may cast it this turn.", options, "Exile {0}", "None").Showing(pile.Rest, o => chosen.Contains(o) ? "chosen" : null);
                yield return ask;
                if (ask.CardId is int id) chosen.Add(c.State.GetCard(id));
            }
            c.Game.MoveCards(chosen.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            if (c.State.IsMoveOpen) yield return null;
            c.Game.Shuffle(c.ControllerId);
            c.Selected.AddRange(chosen.Where(o => o.Zone == ZoneType.Exile).Select(o => o.InstanceId));
        }

        // ---------------------------------------------------------------- Tokens

        /// <summary>A Curse token attached to a player. It is not created when it could not be there (303.4i).</summary>
        public static IEnumerable<ChoiceRequest> CreateCurse(EffectContext c, CardDefinition curse, PlayerSet who)
        {
            var trial = new CardInstance(c.State, 0, curse, c.ControllerId, false, true);
            var players = who.Find(c).Where(p => !p.HasLost && !p.IsProtectedFrom(trial)).ToList();
            foreach (var player in players)
            {
                var created = new List<int>();
                foreach (var request in c.CreateTokens(c.ControllerId, curse, 1, created: created)) yield return request;
                // With Doubling Season there are two of them, and another effect may have made something else of them.
                foreach (var id in created.Where(id => c.State.GetCard(id).IsAura)) c.Game.AttachToPlayer(id, player.PlayerId);
            }
        }
    }
}

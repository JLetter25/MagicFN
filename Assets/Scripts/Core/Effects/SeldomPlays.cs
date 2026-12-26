using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the passages in OracleParser.SeldomPassages.cs do.</summary>
    internal static class SeldomPlays
    {
        // ---------------------------------------------------------------- Damage "this way"

        /// <summary>The creatures that this spell or ability has dealt damage to so far.</summary>
        public static List<CardInstance> FindHurt(EffectContext c) => c.State.History.Skip(c.EventsBefore).Where(e => e.Type == TriggerType.IsDealtDamage && e.Card != null && e.Amount > 0 && (e.Snapshot?.Looks ?? e.Card.Effective).HasType("Creature"))
            .Select(e => e.Card).Distinct().ToList();

        public static CardSet Hurt => new CardSet("each creature dealt damage this way", c => FindHurt(c).Where(o => o.Zone == ZoneType.Battlefield));

        // ---------------------------------------------------------------- One card or player after the other

        public static IEnumerable<ChoiceRequest> ChooseOne(EffectContext c, CardFilter filter, string what)
        {
            c.Selected.Clear();
            var options = filter.FindIn(ZoneType.Battlefield, c).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: {what}.", options, "Choose {0}");
            yield return ask;
            c.Selected.Add(ask.CardId.Value);
        }

        /// <summary>Lets the player pick any number of cards, one at a time. The answer is in <see cref="EffectContext.Selected"/>.</summary>
        internal static IEnumerable<ChoiceRequest> PickAny(EffectContext c, int playerId, string prompt, string label, Func<IReadOnlyList<CardInstance>, IEnumerable<CardInstance>> findOptions, List<CardInstance> chosen, int most = int.MaxValue)
        {
            while (chosen.Count < most)
            {
                var options = findOptions(chosen).Except(chosen).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(playerId, $"{c.Source.Name}: {prompt} ({chosen.Count} so far)?", options, label, "Done");
                yield return ask;
                if (!(ask.CardId is int id)) yield break;
                chosen.Add(c.State.GetCard(id));
            }
        }

        /// <summary>"You may tap any number of untapped Gates you control." Later parts find the number as "that many".</summary>
        public static IEnumerable<ChoiceRequest> TapAnyNumber(EffectContext c, CardFilter filter)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in PickAny(c, c.ControllerId, "tap how many", "Tap {0}", _ => filter.FindIn(ZoneType.Battlefield, c).Where(o => !o.IsTapped), chosen)) yield return request;
            foreach (var card in chosen) c.Game.SetTapped(card.InstanceId, true);
            c.Selected.Clear();
            c.Selected.AddRange(chosen.Select(o => o.InstanceId));
            c.LastAmount = chosen.Count;
        }

        /// <summary>"That player sacrifices a creature. If they can't, ...", and the same again for other kinds.</summary>
        public static IEnumerable<ChoiceRequest> SacrificeOrElse(EffectContext c, PlayerSet who, IReadOnlyList<CardFilter> filters, Effect otherwise)
        {
            var players = who.Find(c).ToList();
            foreach (var filter in filters)
            {
                foreach (var player in players.Where(o => !o.HasLost))
                {
                    var before = c.State.History.Count;
                    foreach (var request in new Sacrifice(new PlayerSet(player.Name, _ => new[] { player }), 1, filter).Run(c)) yield return request;
                    if (c.State.History.Skip(before).Any(e => e.Type == TriggerType.Sacrificed && e.PlayerId == player.PlayerId)) continue;
                    foreach (var request in otherwise.Run(c)) yield return request;
                }
            }
        }

        public static IEnumerable<ChoiceRequest> ReturnOwnOrElse(EffectContext c, CardFilter filter, Effect yes, Effect no)
        {
            var options = filter.FindIn(ZoneType.Battlefield, c).Where(o => o != c.Source).ToList();
            var isDone = false;
            if (options.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which one do you return?", options, "Return {0} to its owner's hand");
                yield return ask;
                c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
                isDone = !c.State.TryGetCard(ask.CardId.Value, out var card) || card.Zone != ZoneType.Battlefield;
            }
            foreach (var request in (isDone ? yes : no).Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> ExileDownTo(EffectContext c, PlayerSet who, int most)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var count = player.Hand.Count - most;
                var chosen = new List<int>();
                while (chosen.Count < count)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: exile a card from your hand ({chosen.Count + 1} of {count}).", player.Hand.Where(o => !chosen.Contains(o.InstanceId)), "Exile {0}");
                    yield return ask;
                    chosen.Add(ask.CardId.Value);
                }
                c.Game.MoveCards(chosen, ZoneType.Exile);
            }
        }

        /// <summary>For Power Sink: what happens to somebody who does not pay.</summary>
        public static IEnumerable<ChoiceRequest> PowerSink(EffectContext c, CardSet spell)
        {
            if (!(spell.Find(c).FirstOrDefault() is CardInstance card)) yield break;
            var (player, payment, cost) = (c.State.GetPlayer(card.ControllerId), new Outcome(), Cost.OfMana("{" + Math.Max(0, c.X) + "}"));
            foreach (var request in c.Game.Pay(player.PlayerId, cost, Wording.DescribePayment(cost.Text) + "?", c.Source, payment)) yield return request;
            if (payment.IsSuccess) yield break;
            c.Game.CounterSpell(card.InstanceId);
            foreach (var land in player.Battlefield.Where(o => o.Effective.HasType("Land") && o.Effective.ManaOptions.Count > 0).ToList()) c.Game.SetTapped(land.InstanceId, true, player.PlayerId);
            c.Game.EmptyMana(player.PlayerId);
        }

        public static IEnumerable<ChoiceRequest> AfterLosing(EffectContext c, Effect first, Effect then)
        {
            var before = c.Controller.Life;
            foreach (var request in first.Run(c)) yield return request;
            c.LastAmount = Math.Max(0, before - c.Controller.Life);
            if (c.LastAmount > 0) foreach (var request in then.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> LetAddMana(EffectContext c, PlayerSet who, Amount count)
        {
            var colors = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
            foreach (var player in who.Find(c).ToList())
            {
                var ask = new ChoiceRequest(ChoiceType.Color, player.PlayerId, $"{c.Source.Name}: choose a color of mana.", colors.Select(o => new ChoiceOption("{" + o + "}", value: (int)o)), c.Source.InstanceId);
                yield return ask;
                c.Game.AddMana(player.PlayerId, Enumerable.Repeat((ManaType)ask.Value, Math.Max(0, count.Evaluate(c))).ToArray());
            }
        }

        // ---------------------------------------------------------------- Libraries, hands and graveyards

        public static IEnumerable<ChoiceRequest> KeepOneOfTheirs(EffectContext c, PlayerSet who, Amount count)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var cards = player.Library.Take(count.Evaluate(c)).ToList();
                if (cards.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card stays on top of {player.Name}'s library?", cards, "Put {0} back");
                yield return ask;
                c.Game.MoveCards(cards.Where(o => o.InstanceId != ask.CardId).Select(o => o.InstanceId).ToList(), ZoneType.Graveyard);
            }
        }

        /// <summary>Creature cards that this spell or ability put into graveyards.</summary>
        public static IEnumerable<ChoiceRequest> ReturnBuried(EffectContext c, CardFilter filter, int most, bool isUpTo)
        {
            var buried = c.MovedCards.Where(m => m.To == ZoneType.Graveyard && filter.MatchesSnapshot(m.Card, c)).Select(m => c.State.TryGetCard(m.Card.CardId, out var card) ? card : null)
                .Where(o => o != null && o.Zone == ZoneType.Graveyard && !o.IsToken).Distinct().ToList();
            var chosen = new List<int>();
            while (chosen.Count < most && buried.Count > chosen.Count)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you return?", buried.Where(o => !chosen.Contains(o.InstanceId)), "Return {0} to the battlefield", isUpTo ? "None" : null);
                yield return ask;
                if (!(ask.CardId is int id)) break;
                chosen.Add(id);
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(chosen, _ => c.ControllerId, false)) yield return request;
            c.Selected.Clear();
            c.Selected.AddRange(chosen);
        }

        /// <summary>What happens to cards that were found.</summary>
        public enum FoundCards { Enter, LoseTwo, CastOthers }

        /// <summary>"Search your library for up to three artifact cards with different names."</summary>
        public static IEnumerable<ChoiceRequest> SearchDifferent(EffectContext c, CardFilter filter, Amount count, Func<CardInstance, object> by, FoundCards then)
        {
            var you = c.Controller;
            c.Selected.Clear();
            if (!Searching.IsPossible(c, you))
            {
                c.Game.Shuffle(you.PlayerId);
                yield break;
            }
            var found = new List<CardInstance>();
            foreach (var request in PickAny(c, Searching.FindChooser(c, you, you), "which cards do you find", "Find {0}", before => Searching.FindCards(c, you, you).Where(o => filter.Matches(o, c) && before.All(b => !Equals(by(b), by(o)))).GroupBy(o => o.Name).Select(g => g.First()),
                found, count.Evaluate(c))) yield return request;
            Searching.GiveAway(c, you, you, found);
            c.Game.ReportSearch(you.PlayerId);
            if (then == FoundCards.Enter)
            {
                foreach (var request in c.Game.PutOntoBattlefieldTogether(found.Select(o => o.InstanceId).ToList(), _ => c.ControllerId, false)) yield return request;
                c.Selected.AddRange(found.Select(o => o.InstanceId));
                c.Game.Shuffle(you.PlayerId);
                yield break;
            }
            c.Game.Write($"{you.Name} reveals {(found.Count == 0 ? "nothing" : string.Join(", ", found.Select(o => o.Name)))}.");
            if (then == FoundCards.CastOthers) c.Game.MoveCards(found.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            var back = new List<CardInstance>();
            var opponents = PlayerSet.Opponents.Find(c);
            if (found.Count > 0 && opponents.Count > 0)
            {
                var chooser = opponents[0].PlayerId;
                if (opponents.Count > 1)
                {
                    var who = new ChoiceRequest(ChoiceType.Player, you.PlayerId, $"{c.Source.Name}: which opponent chooses?", opponents.Select(o => new ChoiceOption(o.Name, value: o.PlayerId)), c.Source.InstanceId);
                    yield return who;
                    chooser = who.Value;
                }
                for (var i = then == FoundCards.LoseTwo ? 2 : 1; i > 0 && back.Count < found.Count; i--)
                {
                    var ask = ChoiceRequest.ForCards(chooser, $"{c.Source.Name}: which card goes back into the library of {you.Name}?", found.Except(back), "Shuffle {0} into the library");
                    yield return ask;
                    back.Add(c.State.GetCard(ask.CardId.Value));
                }
            }
            var others = found.Except(back).Select(o => o.InstanceId).ToList();
            c.Game.MoveCards(back.Select(o => o.InstanceId).ToList(), ZoneType.Library);
            if (then == FoundCards.LoseTwo) c.Game.MoveCards(others, ZoneType.Hand);
            c.Game.Shuffle(you.PlayerId);
            c.Selected.AddRange(others);
            if (then == FoundCards.CastOthers) foreach (var request in new CastNow(CardSet.Selected) { IsAnyNumber = true, IsFree = true }.Run(c)) yield return request;
        }

        /// <summary>"Return any number of cards with different mana values from your graveyard", or with a limited sum.</summary>
        public static IEnumerable<ChoiceRequest> ReturnSome(EffectContext c, CardFilter filter, Func<CardInstance, object> by, Func<CardInstance, int> worth, int most, bool toBattlefield)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in PickAny(c, c.ControllerId, "which cards do you return", "Return {0}", before => c.Controller.Graveyard.Where(o => filter.Matches(o, c) &&
                (by == null || before.All(b => !Equals(by(b), by(o)))) && (worth == null || before.Sum(worth) + worth(o) <= most)), chosen)) yield return request;
            var ids = chosen.Select(o => o.InstanceId).ToList();
            if (toBattlefield) foreach (var request in c.Game.PutOntoBattlefieldTogether(ids, _ => c.ControllerId, false)) yield return request;
            else c.Game.MoveCards(ids, ZoneType.Hand);
            c.Selected.Clear();
            c.Selected.AddRange(ids);
        }

        /// <summary>For Grave Sifter.</summary>
        public static IEnumerable<ChoiceRequest> ReturnTribes(EffectContext c)
        {
            var all = new List<int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var ask = ChooseCreatureType.CreateRequest(c.State, player.PlayerId, c.Source, c.Source.Name, Subtypes.CreatureTypes);
                yield return ask;
                var type = ask.Answer.Label;
                var chosen = new List<CardInstance>();
                foreach (var request in PickAny(c, player.PlayerId, $"which {type} cards do you return", "Return {0}", _ => player.Graveyard.Where(o => o.Face.HasType(type) || o.Effective.HasType(type)), chosen)) yield return request;
                all.AddRange(chosen.Select(o => o.InstanceId));
            }
            c.Game.MoveCards(all, ZoneType.Hand);
        }

        /// <summary>For Stick Together: up to one Cleric, Rogue, Warrior and Wizard each. (700.8)</summary>
        public static IEnumerable<ChoiceRequest> KeepParty(EffectContext c)
        {
            var kept = new HashSet<int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                foreach (var type in new[] { "Cleric", "Rogue", "Warrior", "Wizard" })
                {
                    var options = player.Battlefield.Where(o => o.IsCreature && o.Effective.HasType(type) && !kept.Contains(o.InstanceId)).ToList();
                    if (options.Count == 0) continue;
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which {type} is in your party?", options, "Keep {0}", "None");
                    yield return ask;
                    if (ask.CardId is int id) kept.Add(id);
                }
            }
            c.Game.Sacrifice(c.State.Battlefield.Where(o => o.IsCreature && !kept.Contains(o.InstanceId)).Select(o => o.InstanceId).ToList());
        }

        /// <summary>For Oversimplify.</summary>
        public static void CreateGrown(EffectContext c, CardDefinition token)
        {
            var exiled = c.MovedCards.Where(m => m.From == ZoneType.Battlefield && m.To == ZoneType.Exile && m.Card.Looks.HasType("Creature")).Select(m => m.Card).ToList();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var power = Math.Max(0, exiled.Where(o => o.ControllerId == player.PlayerId).Sum(o => o.Power));
                foreach (var id in c.Game.CreateTokens(player.PlayerId, token, 1, false).ToList()) if (power > 0) c.Game.AddCounters(id, CounterType.PlusOnePlusOne, power);
            }
        }

        /// <summary>For Grothama: who hurt it this turn draws that many cards.</summary>
        public static IEnumerable<ChoiceRequest> DrawForHurting(EffectContext c)
        {
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var count = c.State.History.Where(e => e.Type == TriggerType.IsDealtDamage && !e.IsAllDamage && e.Card == c.Source && e.DoneBy == player.PlayerId).Sum(e => e.Amount);
                if (count == 0) continue;
                foreach (var request in new DrawCards(new PlayerSet(player.Name, _ => new[] { player }), count).Run(c)) yield return request;
            }
        }

        /// <summary>For Wheel of Potential.</summary>
        public static IEnumerable<ChoiceRequest> WheelOfPotential(EffectContext c)
        {
            var paid = c.ChosenNumber;
            var willing = new List<PlayerState>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: exile your hand and draw {paid} cards?", c.Source.InstanceId, "Exile my hand", "Keep my hand");
                yield return ask;
                if (ask.IsYes) willing.Add(player);
            }
            var own = c.Controller.Hand.Select(o => o.InstanceId).ToList();
            c.Game.MoveCards(willing.SelectMany(o => o.Hand).Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            foreach (var player in willing)
            {
                foreach (var request in new DrawCards(new PlayerSet(player.Name, _ => new[] { player }), paid).Run(c)) yield return request;
            }
            if (paid < 7 || !willing.Contains(c.Controller)) yield break;
            var exiled = new CardSet("cards you own exiled this way", x => own.Select(x.State.GetCard).Where(o => o.Zone == ZoneType.Exile));
            foreach (var request in new AllowPlaying(exiled, Duration.UntilEndOfYourNextTurn).Run(c)) yield return request;
        }

        /// <summary>For Scrambleverse.</summary>
        public static void Scramble(EffectContext c)
        {
            var players = c.State.LivingPlayers.ToList();
            var cards = c.State.Battlefield.Where(o => !o.Effective.HasType("Land")).ToList();
            var chosen = cards.Select(o => (Card: o, Player: players[c.State.Random.Next(players.Count)])).ToList();
            foreach (var (card, player) in chosen)
            {
                c.Game.Write($"{player.Name} gets {card.Name}.");
                c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification(), Duration.Permanent, c.ControllerId) { NewControllerId = player.PlayerId });
            }
            foreach (var card in cards) c.Game.SetTapped(card.InstanceId, false);
        }

        /// <summary>For Sivriss.</summary>
        public static IEnumerable<ChoiceRequest> MillForPrice(EffectContext c, int life)
        {
            foreach (var opponent in PlayerSet.Opponents.Find(c))
            {
                var before = c.State.Moves.Count;
                foreach (var request in new Mill(PlayerSet.You, 1).Run(c)) yield return request;
                var milled = c.State.Moves.Skip(before).Where(m => m.From == ZoneType.Library && m.To == ZoneType.Graveyard && m.Card.OwnerId == c.ControllerId).Select(m => m.Card.CardId).ToList();
                if (milled.Count == 0) continue;
                var back = new Act(x => x.Game.MoveCards(milled.Where(id => x.State.GetCard(id).Zone == ZoneType.Graveyard).ToList(), ZoneType.Hand));
                foreach (var request in new UnlessPays(new PlayerSet(opponent.Name, _ => new[] { opponent }), new Cost { Life = life }, back).Run(c)) yield return request;
            }
        }

        /// <summary>For Khorvath's Fury. The votes hold who is a friend.</summary>
        public static IEnumerable<ChoiceRequest> FriendsAndFoes(EffectContext c, Effect forFriends)
        {
            c.Votes.Clear();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: is {(player == c.Controller ? "yourself" : player.Name)} a friend or a foe?", c.Source.InstanceId, "Friend", "Foe");
                yield return ask;
                c.Votes.Add((player.PlayerId, ask.IsYes ? 1 : 0));
            }
            foreach (var request in forFriends.Run(c)) yield return request;
            foreach (var foe in c.Votes.Where(v => v.Choice == 0).Select(v => c.State.GetPlayer(v.PlayerId)).Where(o => !o.HasLost).ToList())
            {
                if (foe.Hand.Count > 0) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Player(foe.PlayerId), foe.Hand.Count);
            }
        }

        /// <summary>For Protection Racket.</summary>
        public static IEnumerable<ChoiceRequest> Racket(EffectContext c)
        {
            foreach (var opponent in PlayerSet.Opponents.Find(c))
            {
                var card = c.Controller.Library.FirstOrDefault();
                if (card == null) yield break;
                c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                var isPaid = false;
                if (opponent.CanPayLife(card.ManaValue))
                {
                    var ask = ChoiceRequest.YesOrNo(opponent.PlayerId, $"{c.Source.Name}: pay {card.ManaValue} life so that {card.Name} is exiled?", card.InstanceId, $"Pay {card.ManaValue} life", "Don't pay");
                    yield return ask;
                    isPaid = ask.IsYes;
                }
                if (isPaid && card.ManaValue > 0) c.Game.ChangeLife(opponent.PlayerId, -card.ManaValue);
                c.Game.MoveCard(card.InstanceId, isPaid ? ZoneType.Exile : ZoneType.Hand);
            }
        }

        /// <summary>"For each creature exiled this way, its controller reveals cards until they reveal a creature card."</summary>
        public static IEnumerable<ChoiceRequest> RevealReplacements(EffectContext c, CardFilter filter, bool shuffles)
        {
            var controllers = c.MovedCards.Where(m => m.From == ZoneType.Battlefield && m.To == ZoneType.Exile).Select(m => m.Card.ControllerId).ToList();
            foreach (var id in controllers)
            {
                var player = c.State.GetPlayer(id);
                var seen = new List<CardInstance>();
                CardInstance found = null;
                foreach (var card in player.Library.ToList())
                {
                    seen.Add(card);
                    if (!filter.Matches(card, c)) continue;
                    found = card;
                    break;
                }
                if (seen.Count > 0) c.Game.Write($"{player.Name} reveals {string.Join(", ", seen.Select(o => o.Name))}.");
                if (found != null) foreach (var request in c.Game.PutOntoBattlefield(found.InstanceId, player.PlayerId, false)) yield return request;
                var rest = seen.Where(o => o.Zone == ZoneType.Library).OrderBy(_ => c.State.Random.Next(int.MaxValue)).ToList();
                if (shuffles) c.Game.Shuffle(player.PlayerId);
                else foreach (var card in rest) c.Game.MoveCard(card.InstanceId, ZoneType.Library, toLibraryBottom: true);
            }
        }

        /// <summary>"Reveal any number of Dragon cards from your hand. When you do, ..."</summary>
        public static IEnumerable<ChoiceRequest> RevealSome(EffectContext c, CardFilter filter, Effect then)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in PickAny(c, c.ControllerId, "which cards do you reveal", "Reveal {0}", _ => c.Controller.Hand.Where(o => filter.Matches(o, c)), chosen)) yield return request;
            c.LastAmount = chosen.Count;
            if (chosen.Count > 0) c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", chosen.Select(o => o.Name))}.");
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Flickerform: what was enchanted comes back, and then its Auras attached to it.</summary>
        public static IEnumerable<ChoiceRequest> Flicker(EffectContext c)
        {
            var host = CardSet.Attached.Find(c).FirstOrDefault();
            if (host == null) yield break;
            var auras = c.State.Battlefield.Where(o => o.IsAura && o.AttachedToId == host.InstanceId).ToList();
            var all = auras.Prepend(host).ToList();
            c.Game.MoveCards(all.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            var gone = all.Where(o => o.Zone == ZoneType.Exile && !o.IsToken).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            var later = new SetUpTrigger("Return them to the battlefield.", new TriggerCondition(TriggerType.EndStep), new Script(x => ReturnFlickered(x, host, gone)));
            foreach (var request in later.Run(c)) yield return request;
        }

        private static IEnumerable<ChoiceRequest> ReturnFlickered(EffectContext c, CardInstance host, IReadOnlyList<(CardInstance Card, int ZoneChanges)> gone)
        {
            var there = gone.Where(o => o.Card.Zone == ZoneType.Exile && o.Card.ZoneChangeCount == o.ZoneChanges).Select(o => o.Card).ToList();
            if (!there.Contains(host)) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(host.InstanceId, host.OwnerId, false)) yield return request;
            if (host.Zone != ZoneType.Battlefield) yield break;
            foreach (var aura in there.Where(o => o != host && SceneScripts.CanBeAttached(o, host, c)))
            {
                foreach (var request in c.Game.PutOntoBattlefield(aura.InstanceId, aura.OwnerId, false))
                {
                    var option = aura.Zone != ZoneType.Battlefield && request?.Type == ChoiceType.Card ? request.Options.FirstOrDefault(o => o.CardId == host.InstanceId) : null;
                    if (option != null) request.Answer = option;
                    else yield return request;
                }
                if (aura.Zone == ZoneType.Battlefield && aura.AttachedToId != host.InstanceId) c.Game.Attach(aura.InstanceId, host.InstanceId);
            }
        }

        /// <summary>"Return target creature card from your graveyard to the battlefield with a finality counter on it."</summary>
        public static IEnumerable<ChoiceRequest> ReturnWithCounter(EffectContext c, CardSet cards, string counter, bool isYours)
        {
            c.Selected.Clear();
            foreach (var card in cards.Find(c).ToList())
            {
                foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, isYours ? c.ControllerId : card.OwnerId, false)) yield return request;
                if (card.Zone != ZoneType.Battlefield) continue;
                c.Game.AddCounters(card.InstanceId, counter, 1);
                c.Selected.Add(card.InstanceId);
            }
        }

        /// <summary>For Hive Mind and Curse of Echoes: the other players copy a spell, and may choose new targets.</summary>
        public static IEnumerable<ChoiceRequest> LetOthersCopy(EffectContext c, bool isMay)
        {
            var spell = c.Trigger?.Item;
            var caster = c.Trigger?.PlayerId;
            if (spell == null) yield break;
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(o => o.PlayerId != caster).ToList())
            {
                if (isMay)
                {
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: copy {spell.Name}? You may choose new targets for the copy.", c.Source.InstanceId, "Copy it", "Don't copy it");
                    yield return ask;
                    if (!ask.IsYes) continue;
                }
                foreach (var request in c.Game.CopyStackItem(spell, player.PlayerId, true)) yield return request;
            }
        }

        /// <summary>For Lich's Mastery.</summary>
        public static IEnumerable<ChoiceRequest> LoseToMastery(EffectContext c)
        {
            var count = c.Trigger?.Amount ?? 0;
            var chosen = new List<int>();
            while (chosen.Count < count)
            {
                var options = c.Controller.Battlefield.Concat(c.Controller.Hand).Concat(c.Controller.Graveyard).Where(o => !chosen.Contains(o.InstanceId)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what do you exile ({chosen.Count + 1} of {count})?", options, "Exile {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            c.Game.MoveCards(chosen, ZoneType.Exile);
        }

        /// <summary>"Return a creature card exiled with ~ to the battlefield under your control."</summary>
        public static IEnumerable<ChoiceRequest> ReturnExiled(EffectContext c, CardFilter filter, bool isAll, bool isYours)
        {
            var cards = CardSet.ExiledWithSource.Find(c).Where(o => filter.Matches(o, c)).ToList();
            c.Selected.Clear();
            if (cards.Count == 0) yield break;
            if (!isAll)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you return?", cards, "Return {0} to the battlefield");
                yield return ask;
                cards = cards.Where(o => o.InstanceId == ask.CardId).ToList();
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(cards.Select(o => o.InstanceId).ToList(), o => isYours ? c.ControllerId : o.OwnerId, false)) yield return request;
            c.Selected.AddRange(cards.Select(o => o.InstanceId));
        }

        /// <summary>"Put a menace counter on either of them."</summary>
        public static IEnumerable<ChoiceRequest> PutOnEither(EffectContext c, CardSet cards, string counter)
        {
            var options = cards.Recall(c).Where(o => o.Zone == ZoneType.Battlefield).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which one gets a {counter} counter?", options, "Put it on {0}");
            yield return ask;
            c.Game.AddCounters(ask.CardId.Value, counter, 1);
        }

        /// <summary>For Phyrexian Dreadnought. It can be one of the creatures, and you may also choose them when it is already gone.</summary>
        public static IEnumerable<ChoiceRequest> SacrificeForPower(EffectContext c, int power)
        {
            var isThere = c.IsSourceStillThere && c.Source.Zone == ZoneType.Battlefield;
            var prey = c.Controller.Battlefield.Where(o => o.IsCreature && !o.HasKeyword(Keyword.CannotBeSacrificed)).ToList();
            var chosen = new List<CardInstance>();
            if (prey.Sum(o => Math.Max(0, o.Power)) >= power)
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: sacrifice creatures with total power {power} or greater{(isThere ? $", or {c.Source.Name} itself" : "")}?", c.Source.InstanceId, "Creatures", isThere ? c.Source.Name : "Nothing");
                yield return ask;
                while (ask.IsYes)
                {
                    var sum = chosen.Sum(o => o.Power);
                    var left = prey.Where(o => !chosen.Contains(o) && (sum >= power ? sum + o.Power >= power : o.Power > 0)).ToList();
                    if (left.Count == 0) break;
                    var pick = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: sacrifice creatures ({sum} of {power} power).", left, "Sacrifice {0}", sum >= power ? "No more" : null);
                    yield return pick;
                    if (pick.CardId == null) break;
                    chosen.Add(c.State.GetCard(pick.CardId.Value));
                }
            }
            if (chosen.Count == 0 && isThere) chosen.Add(c.Source);
            c.Game.Sacrifice(chosen.Select(o => o.InstanceId).ToList());
        }

        /// <summary>"You may have any number of them phase out."</summary>
        public static IEnumerable<ChoiceRequest> PhaseOutAny(EffectContext c, CardSet cards)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in PickAny(c, c.ControllerId, "which ones phase out", "Phase out {0}", _ => cards.Recall(c).Where(o => o.Zone == ZoneType.Battlefield), chosen)) yield return request;
            c.Game.PhaseOut(chosen.Select(o => o.InstanceId).ToList());
        }

        /// <summary>"You may pay {X}. If you do, return target Zombie creature card with mana value X": pays as much as the target is worth.</summary>
        public static IEnumerable<ChoiceRequest> PayWhatItIsWorth(EffectContext c, CardSet target, Effect then)
        {
            var card = target.Find(c).FirstOrDefault();
            if (card == null) yield break;
            var payment = new Outcome();
            foreach (var request in c.Game.Pay(c.ControllerId, Cost.OfMana($"{{{card.ManaValue}}}"), $"Pay {{{card.ManaValue}}} for {card.Name}?", c.Source, payment)) yield return request;
            if (!payment.IsSuccess) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }
    }
}

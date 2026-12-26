using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// The list of card types never changes. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Effects
{
    /// <summary>
    /// What single cards do that no other card does. The parser finds them by their exact text (see OracleParser.SingleCards.cs),
    /// so a card with another wording never gets one of these by mistake.
    /// </summary>
    internal static class SingleCards
    {
        private static readonly string[] PermanentTypes = { "Artifact", "Battle", "Creature", "Enchantment", "Land", "Planeswalker" };

        private static ChoiceRequest Pick(EffectContext c, PlayerState who, string prompt, IEnumerable<CardInstance> cards, string label, string none = null) =>
            ChoiceRequest.ForCards(who.PlayerId, $"{c.Source.Name}: {prompt}", cards, label, none);

        private static ChoiceRequest YesOrNo(EffectContext c, PlayerState who, string prompt, string yes, string no) =>
            ChoiceRequest.YesOrNo(who.PlayerId, $"{c.Source.Name}: {prompt}", c.Source.InstanceId, yes, no);

        private static IEnumerable<PlayerState> OpponentsOf(EffectContext c) => PlayerSet.Opponents.Find(c);

        private static List<int> Ids(IEnumerable<CardInstance> cards) => cards.Select(o => o.InstanceId).ToList();

        private static CardSet These(IEnumerable<CardInstance> cards)
        {
            var list = cards.ToList();
            return new CardSet("those cards", _ => list);
        }

        /// <summary>Copies of the same card are interchangeable in a library, so each name is offered once.</summary>
        /// <param name="c">What makes the player search.</param>
        /// <param name="library">Whose library it is.</param>
        /// <param name="who">Who searches.</param>
        /// <param name="what">What for, in words.</param>
        /// <param name="fits">What can be found.</param>
        /// <param name="count">How many cards at most.</param>
        /// <param name="found">Gets the cards. They are still in the library.</param>
        /// <param name="hasDifferentNames">For "cards with different names".</param>
        /// <param name="isAllOrNothing">For "exactly two cards with different names": all of them, or none.</param>
        /// <param name="hasToFind">For "three cards", without saying which kind: as many as there are (701.23d).</param>
        internal static IEnumerable<ChoiceRequest> Search(EffectContext c, PlayerState library, PlayerState who, string what, Func<CardInstance, bool> fits, int count, List<CardInstance> found, bool hasDifferentNames = false,
            bool isAllOrNothing = false, bool hasToFind = false)
        {
            if (!Searching.IsPossible(c, who)) yield break;
            var chooser = c.State.GetPlayer(Searching.FindChooser(c, who, library));
            while (found.Count < count)
            {
                var options = Searching.FindCards(c, who, library).Except(found).Where(o => fits(o) && (!hasDifferentNames || found.All(f => f.Name != o.Name))).GroupBy(o => o.Name).Select(g => g.First()).ToList();
                if (options.Count == 0 || (isAllOrNothing && options.Count < count - found.Count)) break;
                var none = hasToFind || (isAllOrNothing && found.Count > 0) ? null : found.Count == 0 ? "Find nothing" : "Find nothing more";
                var ask = Pick(c, chooser, $"search for {what}{(count > 1 && count < 100 ? $" ({found.Count} of {count} found)" : "")}.", options, "Find {0}", none);
                yield return ask;
                if (ask.CardId == null) break;
                found.Add(c.State.GetCard(ask.CardId.Value));
            }
            Searching.GiveAway(c, who, library, found);
            c.Game.ReportSearch(who.PlayerId, library.PlayerId);
        }

        internal static List<CardInstance> ExileUntil(EffectContext c, PlayerState player, Func<CardInstance, bool> isIt)
        {
            var exiled = new List<CardInstance>();
            foreach (var card in player.Library.ToList())
            {
                exiled.Add(card);
                if (isIt(card)) break;
            }
            c.Game.MoveCards(Ids(exiled), ZoneType.Exile);
            return exiled.Where(o => o.Zone == ZoneType.Exile).ToList();
        }

        internal static void PutOnBottomAtRandom(EffectContext c, IEnumerable<CardInstance> cards)
        {
            var ids = Ids(cards);
            c.State.Random.Shuffle(ids);
            c.Game.MoveCards(ids, ZoneType.Library, toLibraryBottom: true);
        }

        private static string NamesOf(IEnumerable<CardInstance> cards) => string.Join(", ", cards.Select(o => o.Name));

        // ---------------------------------------------------------------- Sacrifices and what is left

        /// <summary>Pays for a copy of the creature that the source is attached to. Without one, something else happens.</summary>
        public static IEnumerable<ChoiceRequest> CopyHostOrElse(EffectContext c, ManaCost cost, Effect otherwise)
        {
            var host = c.Source.AttachedToId is int id && c.State.TryGetCard(id, out var found) && found.IsCreature && found.ControllerId == c.ControllerId ? found : null;
            if (host != null)
            {
                var payment = new Outcome();
                foreach (var request in c.Game.Pay(c.ControllerId, Cost.OfMana(cost.Text), $"Copy {host.Name}?", c.Source, payment)) yield return request;
                if (payment.IsSuccess) otherwise = new CreateTokenCopy(new CardSet("that creature", _ => new[] { host }), 1);
            }
            foreach (var request in otherwise.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> Braids(EffectContext c)
        {
            var own = c.Controller.Battlefield.Where(o => PermanentTypes.Any(o.Effective.HasType) && !o.IsBattle && o.CanBeSacrificed).ToList();
            if (own.Count == 0) yield break;
            var ask = Pick(c, c.Controller, "sacrifice a permanent?", own, "Sacrifice {0}", "Sacrifice nothing");
            yield return ask;
            if (ask.CardId == null) yield break;
            var types = PermanentTypes.Where(c.State.GetCard(ask.CardId.Value).Effective.HasType).ToList();
            c.Game.Sacrifice(new[] { ask.CardId.Value });
            var (gone, losers) = (new List<int>(), new List<PlayerState>());
            foreach (var opponent in OpponentsOf(c))
            {
                var options = opponent.Battlefield.Where(o => types.Any(o.Effective.HasType) && o.CanBeSacrificed).ToList();
                var answer = options.Count == 0 ? null : Pick(c, opponent, $"sacrifice a permanent that shares a type ({string.Join(", ", types)}), or lose 2 life and {c.Controller.Name} draws a card?", options, "Sacrifice {0}", "Lose 2 life");
                if (answer != null) yield return answer;
                if (answer?.CardId != null) gone.Add(answer.CardId.Value);
                else losers.Add(opponent);
            }
            c.Game.Sacrifice(gone);
            foreach (var loser in losers)
            {
                c.Game.ChangeLife(loser.PlayerId, -2);
                foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
            }
        }

        /// <summary>"Each opponent chooses a permanent they control of each permanent type and sacrifices the rest."</summary>
        public static IEnumerable<ChoiceRequest> KeepOneOfEachType(EffectContext c)
        {
            var gone = new List<int>();
            foreach (var opponent in OpponentsOf(c))
            {
                var kept = new HashSet<int>();
                foreach (var type in PermanentTypes)
                {
                    var options = opponent.Battlefield.Where(o => o.Effective.HasType(type)).ToList();
                    if (options.Count == 0) continue;
                    var ask = Pick(c, opponent, $"choose the {type.ToLowerInvariant()} that you keep.", options, "Keep {0}");
                    yield return ask;
                    kept.Add(ask.CardId.Value);
                }
                gone.AddRange(Ids(opponent.Battlefield.Where(o => !kept.Contains(o.InstanceId))));
            }
            c.Game.Sacrifice(gone);
        }

        /// <summary>"Each player chooses any number of creatures they control with total power 4 or less, then sacrifices all other creatures they control."</summary>
        public static IEnumerable<ChoiceRequest> KeepPowerFour(EffectContext c)
        {
            var gone = new List<int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var kept = new List<CardInstance>();
                while (true)
                {
                    var left = 4 - kept.Sum(o => o.Power);
                    var options = player.Battlefield.Where(o => o.IsCreature && !kept.Contains(o) && o.Power <= left).ToList();
                    if (options.Count == 0) break;
                    var ask = Pick(c, player, $"choose a creature to keep. The others are sacrificed ({left} power left).", options, "Keep {0}", "Keep nothing more");
                    yield return ask;
                    if (ask.CardId == null) break;
                    kept.Add(c.State.GetCard(ask.CardId.Value));
                }
                gone.AddRange(Ids(player.Battlefield.Where(o => o.IsCreature && !kept.Contains(o))));
            }
            c.Game.Sacrifice(gone);
        }

        public static IEnumerable<ChoiceRequest> RiseOfTheWitchKing(EffectContext c)
        {
            var gone = new List<CardInstance>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var options = player.Battlefield.Where(o => o.IsCreature && o.CanBeSacrificed).ToList();
                if (options.Count == 0) continue;
                var ask = Pick(c, player, "sacrifice a creature.", options, "Sacrifice {0}");
                yield return ask;
                gone.Add(c.State.GetCard(ask.CardId.Value));
            }
            var own = gone.FirstOrDefault(o => o.ControllerId == c.ControllerId);
            c.Game.Sacrifice(Ids(gone));
            if (own == null) yield break;
            var back = c.Controller.Graveyard.Where(o => o != own && o.Face.IsPermanent).ToList();
            if (back.Count == 0) yield break;
            var pick = Pick(c, c.Controller, "return a permanent card from your graveyard to the battlefield?", back, "Return {0}", "Return nothing");
            yield return pick;
            if (pick.CardId == null) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(pick.CardId.Value, c.ControllerId, false)) yield return request;
        }

        // ---------------------------------------------------------------- Counters

        /// <summary>"You may move any number of +1/+1 counters from this creature onto other creatures."</summary>
        public static IEnumerable<ChoiceRequest> MoveAnyCounters(EffectContext c)
        {
            if (!c.IsSourceStillThere) yield break;
            while (c.Source.GetCounters(CounterType.PlusOnePlusOne) > 0)
            {
                var others = c.State.Battlefield.Where(o => o.IsCreature && o != c.Source).ToList();
                if (others.Count == 0) yield break;
                var ask = Pick(c, c.Controller, $"move a +1/+1 counter onto another creature? It has {c.Source.GetCounters(CounterType.PlusOnePlusOne)} left.", others, "Move one onto {0}", "Move no more");
                yield return ask;
                if (ask.CardId == null) yield break;
                c.Game.AddCounters(c.Source.InstanceId, CounterType.PlusOnePlusOne, -1);
                c.Game.AddCounters(ask.CardId.Value, CounterType.PlusOnePlusOne, 1);
            }
        }

        // ---------------------------------------------------------------- Libraries

        public static IEnumerable<ChoiceRequest> PutMilledIntoHand(EffectContext c, Func<CardInstance, bool> fits, int count, bool isOptional)
        {
            var milled = c.FindSelected().Where(fits).ToList();
            for (var i = 0; i < count && milled.Count > 0; i++)
            {
                var ask = Pick(c, c.Controller, "put a card into your hand.", milled, "Take {0}", isOptional ? "Take nothing more" : null);
                yield return ask;
                if (ask.CardId == null) yield break;
                milled.RemoveAll(o => o.InstanceId == ask.CardId);
                c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
            }
        }

        /// <summary>"Search your library for a creature or land card and reveal it. Put it onto the battlefield tapped if it's a land card. Otherwise, put it into your hand. Then shuffle."</summary>
        public static IEnumerable<ChoiceRequest> FindLandOrCreature(EffectContext c)
        {
            var found = new List<CardInstance>();
            foreach (var request in Search(c, c.Controller, c.Controller, "a creature or land card", o => o.Face.IsLand || o.Face.IsCreature, 1, found)) yield return request;
            foreach (var card in found)
            {
                c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                if (!card.Face.IsLand) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                else foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, true)) yield return request;
            }
            c.Game.Shuffle(c.ControllerId);
        }

        public static IEnumerable<ChoiceRequest> TibaltsTrickery(EffectContext c)
        {
            var spell = CardSet.Target().Find(c).FirstOrDefault();
            if (spell == null) yield break;
            var (name, player) = (spell.Name, c.State.GetPlayer(c.Remember(spell).ControllerId));
            c.Game.CounterSpell(spell.InstanceId);
            foreach (var request in new Mill(new PlayerSet(player.Name, _ => new[] { player }), 1 + c.State.Random.Next(3)).Run(c)) yield return request;
            var exiled = ExileUntil(c, player, o => !o.Face.IsLand && o.Name != name);
            var last = exiled.LastOrDefault(o => !o.Face.IsLand && o.Name != name);
            if (last != null)
            {
                foreach (var request in new CastNow(These(new[] { last })) { Who = new PlayerSet(player.Name, _ => new[] { player }) }.Run(c)) yield return request;
            }
            PutOnBottomAtRandom(c, exiled.Where(o => o.Zone == ZoneType.Exile));
        }

        public static IEnumerable<ChoiceRequest> Etali(EffectContext c)
        {
            var spells = new List<CardInstance>();
            foreach (var player in PlayerSet.Everyone.Find(c)) spells.AddRange(ExileUntil(c, player, o => !o.Face.IsLand).Where(o => !o.Face.IsLand));
            foreach (var request in new CastNow(These(spells)) { IsAnyNumber = true }.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> PlarggAndNassari(EffectContext c)
        {
            var spells = new List<CardInstance>();
            foreach (var player in PlayerSet.Everyone.Find(c)) spells.AddRange(ExileUntil(c, player, o => !o.Face.IsLand).Where(o => !o.Face.IsLand));
            var opponent = OpponentsOf(c).FirstOrDefault();
            if (opponent == null || spells.Count == 0) yield break;
            var ask = Pick(c, opponent, $"choose a card that {c.Controller.Name} can't cast.", spells, "Choose {0}");
            yield return ask;
            spells.RemoveAll(o => o.InstanceId == ask.CardId);
            for (var i = 0; i < 2 && spells.Count > 0; i++)
            {
                foreach (var request in new CastNow(These(spells)).Run(c)) yield return request;
                spells.RemoveAll(o => o.Zone != ZoneType.Exile);
            }
        }

        public static IEnumerable<ChoiceRequest> BreachTheMultiverse(EffectContext c)
        {
            foreach (var request in new Mill(PlayerSet.Everyone, 10).Run(c)) yield return request;
            var chosen = new List<int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var options = player.Graveyard.Where(o => o.Face.IsCreature || o.Face.HasType("Planeswalker")).ToList();
                if (options.Count == 0) continue;
                var ask = Pick(c, c.Controller, $"choose a creature or planeswalker card in {player.Name}'s graveyard.", options, "Choose {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(chosen, _ => c.ControllerId, false)) yield return request;
            c.Game.AddContinuousEffect(new ContinuousEffect(c.Controller.Battlefield.Where(o => o.IsCreature), new Modification { AddTypes = new[] { "Phyrexian" } }, Duration.Permanent, c.ControllerId));
        }

        public static IEnumerable<ChoiceRequest> TaintedPact(EffectContext c)
        {
            var names = new HashSet<string>();
            while (c.Controller.Library.FirstOrDefault() is CardInstance card)
            {
                var name = card.Name;
                c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                c.Game.Write($"{c.Controller.Name} exiles {name}.");
                if (!names.Add(name)) yield break;
                if (card.Zone != ZoneType.Exile) continue;
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: put {name} into your hand? {c.Controller.Library.Count} cards are left in your library.", card.InstanceId, "Put it into your hand", "Go on");
                yield return ask;
                if (!ask.IsYes) continue;
                c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                yield break;
            }
        }

        /// <summary>Only the player's own cards make a difference. Any other name does the same as one that is not in the library.</summary>
        public static IEnumerable<ChoiceRequest> DemonicConsultation(EffectContext c)
        {
            const string other = "A card that is not in your deck";
            var names = c.State.Cards.Where(o => o.OwnerId == c.ControllerId && !o.IsToken && !o.IsEmblem && !o.HasLeftGame).Select(o => o.GetFace(0).Name).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: choose a card name.", names.Concat(new[] { other }).Select((n, i) => new ChoiceOption(n, value: i)), c.Source.InstanceId);
            yield return ask;
            c.Game.Write($"{c.Controller.Name} names {ask.Answer.Label}.");
            c.Game.MoveCards(Ids(c.Controller.Library.Take(6)), ZoneType.Exile);
            var library = c.Controller.Library.ToList();
            var found = library.FirstOrDefault(o => o.GetFace(0).Name == ask.Answer.Label);
            if (found == null)
            {
                c.Game.MoveCards(Ids(library), ZoneType.Exile);
                yield break;
            }
            c.Game.MoveCards(Ids(library.TakeWhile(o => o != found)), ZoneType.Exile);
            c.Game.MoveCard(found.InstanceId, ZoneType.Hand);
        }

        /// <summary>Everybody may do the same as the controller, who gets one more for each opponent who does.</summary>
        public static IEnumerable<ChoiceRequest> TemptWithDiscovery(EffectContext c)
        {
            var searched = new List<PlayerState>();
            IEnumerable<ChoiceRequest> FindLands(params PlayerState[] players)
            {
                // Everybody decides what to find before any of the lands enters (701.23i).
                var lands = new List<CardInstance>();
                foreach (var player in players)
                {
                    var found = new List<CardInstance>();
                    if (!searched.Contains(player)) searched.Add(player);
                    foreach (var request in Search(c, player, player, "a land card", o => o.Face.IsLand, 1, found)) yield return request;
                    lands.AddRange(found);
                }
                foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(lands), o => o.OwnerId, false)) yield return request;
            }
            foreach (var request in FindLands(c.Controller)) yield return request;
            var takers = new List<PlayerState>();
            foreach (var opponent in OpponentsOf(c))
            {
                var ask = YesOrNo(c, opponent, $"search your library for a land card? {c.Controller.Name} then finds one more.", "Search", "Don't search");
                yield return ask;
                if (ask.IsYes) takers.Add(opponent);
            }
            foreach (var request in FindLands(takers.ToArray())) yield return request;
            foreach (var _ in takers) foreach (var request in FindLands(c.Controller)) yield return request;
            foreach (var player in searched) c.Game.Shuffle(player.PlayerId);
        }

        /// <param name="c">The context.</param>
        /// <param name="question">What an opponent is asked.</param>
        /// <param name="reward">What everybody gets, for the player who decides.</param>
        public static IEnumerable<ChoiceRequest> Tempt(EffectContext c, string question, Effect reward)
        {
            IEnumerable<ChoiceRequest> Give(PlayerState player)
            {
                c.DecidingPlayerId = player.PlayerId;
                return reward.Run(c);
            }
            foreach (var request in Give(c.Controller)) yield return request;
            var takers = new List<PlayerState>();
            foreach (var opponent in OpponentsOf(c))
            {
                var ask = YesOrNo(c, opponent, $"{question} {c.Controller.Name} then gets the same once more.", "Yes", "No");
                yield return ask;
                if (ask.IsYes) takers.Add(opponent);
            }
            foreach (var opponent in takers) foreach (var request in Give(opponent)) yield return request;
            foreach (var _ in takers) foreach (var request in Give(c.Controller)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> SwordOfHearthAndHome(EffectContext c)
        {
            var both = CardSet.Target().Find(c);
            c.Game.MoveCards(Ids(both), ZoneType.Exile);
            both.RemoveAll(o => o.Zone != ZoneType.Exile || o.IsToken);
            var found = new List<CardInstance>();
            foreach (var request in Search(c, c.Controller, c.Controller, "a basic land card", o => o.Face.IsLand && o.Face.HasType("Basic"), 1, found)) yield return request;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(both.Concat(found)), _ => c.ControllerId, false)) yield return request;
            c.Game.Shuffle(c.ControllerId);
        }

        public static IEnumerable<ChoiceRequest> GenesisWave(EffectContext c)
        {
            var cards = c.Controller.Library.Take(c.X).ToList();
            c.Game.Write($"{c.Controller.Name} reveals {NamesOf(cards)}.");
            var chosen = new List<CardInstance>();
            while (true)
            {
                var options = cards.Where(o => o.Face.IsPermanent && o.ManaValue <= c.X && !chosen.Contains(o)).ToList();
                if (options.Count == 0) break;
                var ask = Pick(c, c.Controller, "put a permanent card onto the battlefield?", options, "Put {0} onto the battlefield", "Put nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(chosen), _ => c.ControllerId, false)) yield return request;
            c.Game.MoveCards(Ids(cards.Where(o => o.Zone == ZoneType.Library)), ZoneType.Graveyard);
        }

        public static IEnumerable<ChoiceRequest> ScrollRack(EffectContext c)
        {
            var exiled = new List<CardInstance>();
            while (true)
            {
                var options = c.Controller.Hand.Except(exiled).ToList();
                if (options.Count == 0) break;
                var ask = Pick(c, c.Controller, $"choose a card from your hand to exchange ({exiled.Count} so far).", options, "Exchange {0}", "Exchange nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                exiled.Add(c.State.GetCard(ask.CardId.Value));
            }
            if (exiled.Count == 0) yield break;
            c.Game.ExileFaceDown(Ids(exiled));
            c.Game.MoveCards(Ids(c.Controller.Library.Take(exiled.Count)), ZoneType.Hand);
            var order = new List<int>();
            foreach (var request in ArrangeTop.Arrange(c, c.Controller, exiled, order)) yield return request;
            c.Game.MoveCards(order.AsEnumerable().Reverse().ToList(), ZoneType.Library);
            c.Game.ArrangeLibraryTop(c.ControllerId, order);
        }

        public static IEnumerable<ChoiceRequest> Palantir(EffectContext c)
        {
            if (c.IsSourceStillThere) c.Game.AddCounters(c.Source.InstanceId, "influence", 1);
            foreach (var request in new Scry(2).Run(c)) yield return request;
            var opponent = PlayerSet.Target().Find(c).FirstOrDefault();
            if (opponent == null) yield break;
            var count = c.Remember(c.Source).Counters.TryGetValue("influence", out var n) ? n : 0;
            var ask = YesOrNo(c, opponent, $"let {c.Controller.Name} draw a card? Otherwise they mill {count} and you lose life equal to the total mana value.", "Let them draw", "Let them mill");
            yield return ask;
            if (ask.IsYes)
            {
                foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
                yield break;
            }
            foreach (var request in new Mill(PlayerSet.You, count) { SelectsCards = true }.Run(c)) yield return request;
            var total = c.FindSelected().Sum(o => o.ManaValue);
            if (total > 0) c.Game.ChangeLife(opponent.PlayerId, -total);
        }

        public static IEnumerable<ChoiceRequest> GiftsUngiven(EffectContext c) => SearchAndOpponentChooses(c, "cards with different names", _ => true, 4, 2, PlayerSet.Target(), true, false);

        /// <summary>"Search your library for up to four land cards with different names and reveal them. An opponent chooses two of those cards."</summary>
        /// <param name="who">The opponent that was targeted, or null when you choose one now.</param>
        /// <param name="toHand">Where the cards go that were not chosen: to the hand, or onto the battlefield.</param>
        public static IEnumerable<ChoiceRequest> SearchAndOpponentChooses(EffectContext c, string what, Func<CardInstance, bool> fits, int count, int chosen, PlayerSet who, bool toHand, bool isTapped)
        {
            var found = new List<CardInstance>();
            foreach (var request in Search(c, c.Controller, c.Controller, what, fits, count, found, hasDifferentNames: true)) yield return request;
            c.Game.Write($"{c.Controller.Name} reveals {NamesOf(found)}.");
            var opponent = who?.Find(c).FirstOrDefault();
            if (who == null && found.Count > 0)
            {
                foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                opponent = ChooseOpponent.Chosen.Find(c).FirstOrDefault();
            }
            var away = new List<CardInstance>();
            while (opponent != null && away.Count < Math.Min(chosen, found.Count))
            {
                var ask = Pick(c, opponent, $"choose a card that goes into {c.Controller.Name}'s graveyard.", found.Except(away), "Choose {0}");
                yield return ask;
                away.Add(c.State.GetCard(ask.CardId.Value));
            }
            c.Game.MoveCards(Ids(away), ZoneType.Graveyard);
            if (toHand) c.Game.MoveCards(Ids(found.Except(away)), ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found.Except(away)), _ => c.ControllerId, isTapped)) yield return request;
            c.Game.Shuffle(c.ControllerId);
        }

        public static IEnumerable<ChoiceRequest> Intuition(EffectContext c)
        {
            var found = new List<CardInstance>();
            foreach (var request in Search(c, c.Controller, c.Controller, "three cards", _ => true, 3, found, hasToFind: true)) yield return request;
            c.Game.Write($"{c.Controller.Name} reveals {NamesOf(found)}.");
            var opponent = PlayerSet.Target().Find(c).FirstOrDefault();
            if (opponent != null && found.Count > 0)
            {
                var ask = Pick(c, opponent, $"choose a card that goes into {c.Controller.Name}'s hand. The rest go into their graveyard.", found, "Choose {0}");
                yield return ask;
                c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
                found.RemoveAll(o => o.InstanceId == ask.CardId);
            }
            c.Game.MoveCards(Ids(found), ZoneType.Graveyard);
            c.Game.Shuffle(c.ControllerId);
        }

        public static IEnumerable<ChoiceRequest> UginSearch(EffectContext c)
        {
            var found = new List<CardInstance>();
            foreach (var request in Search(c, c.Controller, c.Controller, "colorless nonland cards", o => !o.Face.IsLand && !o.Effective.Colors.Any(color => color != ManaType.C), int.MaxValue, found)) yield return request;
            c.Game.MoveCards(Ids(found), ZoneType.Exile);
            c.Game.Shuffle(c.ControllerId);
            new AllowPlaying(These(found), Duration.EndOfTurn) { OnlySpells = true, IsFree = true }.Run(c).ToList();
        }

        public static IEnumerable<ChoiceRequest> PraetorsGrasp(EffectContext c)
        {
            var opponent = PlayerSet.Target().Find(c).FirstOrDefault();
            if (opponent == null) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Search(c, opponent, c.Controller, $"a card in {opponent.Name}'s library", _ => true, 1, found)) yield return request;
            c.Game.ExileFaceDown(Ids(found));
            c.Game.Shuffle(opponent.PlayerId);
            new AllowPlaying(These(found), Duration.Permanent).Run(c).ToList();
        }

        public static IEnumerable<ChoiceRequest> SchemingSymmetry(EffectContext c)
        {
            foreach (var player in PlayerSet.Target(0).Find(c).Concat(PlayerSet.Target(1).Find(c)))
            {
                var found = new List<CardInstance>();
                foreach (var request in Search(c, player, player, "a card to put on top of your library", _ => true, 1, found)) yield return request;
                c.Game.Shuffle(player.PlayerId);
                c.Game.ArrangeLibraryTop(player.PlayerId, Ids(found));
            }
        }

        /// <summary>"If an opponent controls more lands than you."</summary>
        public static bool HasFewestLands(EffectContext c)
        {
            int Lands(PlayerState player) => player.Battlefield.Count(o => o.Effective.HasType("Land"));
            return OpponentsOf(c).Any(o => Lands(o) > Lands(c.Controller));
        }

        public static IEnumerable<ChoiceRequest> ClaimJumper(EffectContext c)
        {
            var hasSearched = false;
            for (var i = 0; i < 2; i++)
            {
                if (!HasFewestLands(c)) break;
                var ask = YesOrNo(c, c.Controller, "search your library for a Plains card?", "Search", "Don't search");
                yield return ask;
                if (!ask.IsYes) break;
                hasSearched = true;
                var found = new List<CardInstance>();
                foreach (var request in Search(c, c.Controller, c.Controller, "a Plains card", o => o.Face.HasType("Plains"), 1, found)) yield return request;
                foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found), _ => c.ControllerId, true)) yield return request;
            }
            if (hasSearched) c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>"Reveal the top X cards ... You may cast a spell with mana value X or less from among them ... Put the rest on the bottom in a random order."</summary>
        public static IEnumerable<ChoiceRequest> SunbirdsInvocation(EffectContext c)
        {
            var x = c.Trigger?.Card == null ? 0 : c.Remember(c.Trigger.Card).ManaValue;
            var cards = c.Controller.Library.Take(x).ToList();
            if (cards.Count == 0) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {NamesOf(cards)}.");
            foreach (var request in new CastNow(These(cards)) { MaximumManaValue = x }.Run(c)) yield return request;
            PutOnBottomAtRandom(c, cards.Where(o => o.Zone == ZoneType.Library));
        }

        public static IEnumerable<ChoiceRequest> DescendantsPath(EffectContext c)
        {
            var card = c.Controller.Library.FirstOrDefault();
            if (card == null) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
            if (card.Face.IsCreature && c.Controller.Battlefield.Any(o => o.IsCreature && Subtypes.ShareCreatureType(o.Effective, card.Effective)))
            {
                foreach (var request in new CastNow(These(new[] { card })).Run(c)) yield return request;
                if (card.Zone == ZoneType.Library) c.Game.MoveCard(card.InstanceId, ZoneType.Library, toLibraryBottom: true);
            }
        }

        public static IEnumerable<ChoiceRequest> WildMagicSurge(EffectContext c)
        {
            var target = CardSet.Target().Find(c).FirstOrDefault();
            if (target == null) yield break;
            var player = c.State.GetPlayer(target.ControllerId);
            var types = PermanentTypes.Where(target.Effective.HasType).ToList();
            c.Game.Destroy(new[] { target.InstanceId });
            var revealed = new List<CardInstance>();
            CardInstance found = null;
            foreach (var card in player.Library.ToList())
            {
                revealed.Add(card);
                if (!card.Face.IsPermanent || !types.Any(card.Face.HasType)) continue;
                found = card;
                break;
            }
            c.Game.Write($"{player.Name} reveals {NamesOf(revealed)}.");
            if (found != null) foreach (var request in c.Game.PutOntoBattlefield(found.InstanceId, player.PlayerId, false)) yield return request;
            PutOnBottomAtRandom(c, revealed.Where(o => o.Zone == ZoneType.Library));
        }

        /// <summary>"Look at the top X cards of your library. Put one of those cards into your hand and the rest on the bottom of your library in a random order."</summary>
        public static IEnumerable<ChoiceRequest> CultivatorColossus(EffectContext c)
        {
            while (true)
            {
                var lands = c.Controller.Hand.Where(o => o.Face.IsLand).ToList();
                if (lands.Count == 0) yield break;
                var ask = Pick(c, c.Controller, "put a land card from your hand onto the battlefield tapped, and draw a card?", lands, "Put {0} onto the battlefield", "Put nothing");
                yield return ask;
                if (ask.CardId == null) yield break;
                foreach (var request in c.Game.PutOntoBattlefield(ask.CardId.Value, c.ControllerId, true)) yield return request;
                foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
            }
        }

        // ---------------------------------------------------------------- Fighting

        public static IEnumerable<ChoiceRequest> MyrBattlesphere(EffectContext c)
        {
            var tapped = 0;
            while (true)
            {
                var options = c.Controller.Battlefield.Where(o => !o.IsTapped && o.Effective.HasType("Myr")).ToList();
                if (options.Count == 0) break;
                var ask = Pick(c, c.Controller, $"tap a Myr? It gets +1/+0 and deals 1 damage for each ({tapped} so far).", options, "Use {0}", "Tap nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                c.Game.SetTapped(ask.CardId.Value, true);
                tapped++;
            }
            if (tapped == 0) yield break;
            foreach (var request in new ModifyStatsUntilEot(CardSet.Source, tapped, 0).Run(c)) yield return request;
            var target = c.Remember(c.Source).Attacks;
            if (!target.IsNone) c.Game.DealDamage(c.Source.InstanceId, target, tapped);
        }

        public static void RamThrough(EffectContext c)
        {
            var (from, to) = (CardSet.Target(0).Find(c).FirstOrDefault(), CardSet.Target(1).Find(c).FirstOrDefault());
            if (from == null || to == null) return;
            var power = Math.Max(0, from.Power);
            if (from.HasKeyword(Keyword.Trample)) c.Game.DealDamage(from.InstanceId, DealDamage.Spill(from, to, power).ToList());
            else c.Game.DealDamage(from.InstanceId, GameTarget.Card(to.InstanceId), power);
        }

        /// <summary>"For each creature your opponents control, create a 4/4 ... Each of those tokens fights a different one of those creatures."</summary>
        public static IEnumerable<ChoiceRequest> EzurisPredation(EffectContext c, CardDefinition token)
        {
            var theirs = c.State.Battlefield.Where(o => o.IsCreature && o.ControllerId != c.ControllerId).ToList();
            var created = new List<int>();
            foreach (var request in c.CreateTokens(c.ControllerId, token, theirs.Count, created: created)) yield return request;
            var tokens = created.Select(c.State.GetCard).ToList();
            for (var i = 0; i < Math.Min(theirs.Count, tokens.Count); i++) new Fight(These(new[] { tokens[i] }), These(new[] { theirs[i] })).Run(c).ToList();
        }

        public static IEnumerable<ChoiceRequest> Terastodon(EffectContext c, CardDefinition token)
        {
            var targets = Enumerable.Range(0, 3).SelectMany(i => CardSet.Target(i).Find(c)).Distinct().Select(o => (Card: o, o.ControllerId)).ToList();
            c.Game.Destroy(Ids(targets.Select(t => t.Card)));
            foreach (var (_, controller) in targets.Where(t => t.Card.Zone == ZoneType.Graveyard || (t.Card.IsToken && t.Card.Zone != ZoneType.Battlefield)).ToList())
            {
                foreach (var request in c.CreateTokens(controller, token, 1)) yield return request;
            }
        }

        // ---------------------------------------------------------------- Permanents that come and go

        public static IEnumerable<ChoiceRequest> ChainOfVapor(EffectContext c)
        {
            var target = CardSet.Target().Find(c).FirstOrDefault();
            if (target == null) yield break;
            var player = c.State.GetPlayer(target.ControllerId);
            c.Game.MoveCard(target.InstanceId, ZoneType.Hand);
            var lands = player.Battlefield.Where(o => o.Effective.HasType("Land") && o.CanBeSacrificed).ToList();
            if (lands.Count == 0) yield break;
            var ask = Pick(c, player, "sacrifice a land to copy this spell?", lands, "Sacrifice {0}", "Sacrifice nothing");
            yield return ask;
            if (ask.CardId == null) yield break;
            c.Game.Sacrifice(new[] { ask.CardId.Value });
            foreach (var request in c.Game.CopyStackItem(c.Item, player.PlayerId, true)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> KodamaOfTheEastTree(EffectContext c)
        {
            var limit = c.Remember(c.Trigger.Card).ManaValue;
            var options = c.Controller.Hand.Where(o => o.Face.IsPermanent && o.ManaValue <= limit).ToList();
            if (options.Count == 0) yield break;
            var ask = Pick(c, c.Controller, $"put a permanent card with mana value {limit} or less onto the battlefield?", options, "Put {0} onto the battlefield", "Put nothing");
            yield return ask;
            if (ask.CardId == null) yield break;
            // Its own ability does not trigger for what it puts onto the battlefield.
            c.Source.UseOncePerTurn((KodamaMark, ask.CardId.Value, c.State.GetCard(ask.CardId.Value).ZoneChangeCount + 1));
            foreach (var request in c.Game.PutOntoBattlefield(ask.CardId.Value, c.ControllerId, false)) yield return request;
        }

        private const string KodamaMark = "put by Kodama";
        public static bool WasPutByKodama(CardInstance source, CardInstance card) => source.WasUsedThisTurn((KodamaMark, card.InstanceId, card.ZoneChangeCount));

        public static IEnumerable<ChoiceRequest> EerieUltimatum(EffectContext c)
        {
            var chosen = new List<CardInstance>();
            while (true)
            {
                var options = c.Controller.Graveyard.Where(o => o.Face.IsPermanent && chosen.All(f => f.Name != o.Name)).ToList();
                if (options.Count == 0) break;
                var ask = Pick(c, c.Controller, "choose a permanent card to return to the battlefield.", options, "Return {0}", "Return nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(chosen), _ => c.ControllerId, false)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> LivelyDirge(EffectContext c)
        {
            var chosen = new List<CardInstance>();
            while (chosen.Count < 2)
            {
                var options = c.Controller.Graveyard.Where(o => o.Face.IsCreature && !chosen.Contains(o) && o.ManaValue + chosen.Sum(f => f.ManaValue) <= 4).ToList();
                if (options.Count == 0) break;
                var ask = Pick(c, c.Controller, "choose a creature card to return to the battlefield (total mana value 4 or less).", options, "Return {0}", "Return nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(chosen), _ => c.ControllerId, false)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> PatriarchsBidding(EffectContext c)
        {
            var types = new List<string>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var ask = ChooseCreatureType.CreateRequest(c.State, player.PlayerId, c.Source, c.Source.Name, Subtypes.CreatureTypes);
                yield return ask;
                c.Game.Write($"{player.Name} chooses {ask.Answer.Label}.");
                types.Add(ask.Answer.Label);
            }
            var back = c.State.LivingPlayers.SelectMany(p => p.Graveyard).Where(o => o.Face.IsCreature && types.Any(o.Effective.HasType)).ToList();
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(back), o => o.OwnerId, false)) yield return request;
        }

        /// <summary>"Exile up to one other target nonland permanent. At the beginning of the next end step, return that card to the battlefield under its owner's control. If it entered under your control, put a +1/+1 counter on Phelia."</summary>
        public static IEnumerable<ChoiceRequest> Phelia(EffectContext c)
        {
            var target = CardSet.Target().Find(c).FirstOrDefault();
            if (target == null) yield break;
            c.Game.MoveCard(target.InstanceId, ZoneType.Exile);
            c.Selected.Clear();
            if (target.Zone != ZoneType.Exile || target.IsToken) yield break;
            c.Selected.Add(target.InstanceId);
            new SetUpTrigger("Return that card to the battlefield.", new TriggerCondition(TriggerType.EndStep), new Script(PheliaReturns)).Run(c).ToList();
        }

        private static IEnumerable<ChoiceRequest> PheliaReturns(EffectContext c)
        {
            foreach (var card in c.Selected.Select(c.State.GetCard).ToList())
            {
                foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false)) yield return request;
                if (card.Zone == ZoneType.Battlefield && card.ControllerId == c.ControllerId && c.IsSourceStillThere) c.Game.AddCounters(c.Source.InstanceId, CounterType.PlusOnePlusOne, 1);
            }
        }

        public static IEnumerable<ChoiceRequest> Malcolm(EffectContext c)
        {
            if (c.IsSourceStillThere) c.Game.AddCounters(c.Source.InstanceId, "chorus", 1);
            foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
            if (c.Controller.Hand.Count == 0) yield break;
            var ask = Pick(c, c.Controller, "discard a card.", c.Controller.Hand, "Discard {0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            foreach (var request in c.Game.DiscardByEffect(c.ControllerId, new[] { card.InstanceId })) yield return request;
            // The card is found where it went, but not on top of a library (400.7j).
            if (!c.Remember(c.Source).Counters.TryGetValue("chorus", out var n) || n < 4 || !EffectContext.IsPublic(card.Zone)) yield break;
            foreach (var request in new CastNow(These(new[] { card })).Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> HellkiteCourser(EffectContext c)
        {
            var options = c.Controller.CommandZone.Where(o => o.IsCommander && o.OwnerId == c.ControllerId).ToList();
            if (options.Count == 0) yield break;
            var ask = Pick(c, c.Controller, "put your commander onto the battlefield until the next end step?", options, "Put {0} onto the battlefield", "Put nothing");
            yield return ask;
            if (ask.CardId == null) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(ask.CardId.Value, c.ControllerId, false)) yield return request;
            var card = c.State.GetCard(ask.CardId.Value);
            if (card.Zone != ZoneType.Battlefield) yield break;
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Keywords = new[] { Keyword.Haste } }, Duration.Permanent, c.ControllerId));
            c.Selected.Clear();
            c.Selected.Add(card.InstanceId);
            new SetUpTrigger("Return it to the command zone.", new TriggerCondition(TriggerType.EndStep), new Act(x => x.Game.MoveCards(x.Selected.ToList(), ZoneType.Command))).Run(c).ToList();
        }

        // ---------------------------------------------------------------- What players get

        public static IEnumerable<ChoiceRequest> WellOfLostDreams(EffectContext c)
        {
            var most = c.Trigger?.Amount ?? 0;
            var affordable = Enumerable.Range(1, Math.Min(most, 20)).TakeWhile(n => c.Game.CouldPay(c.ControllerId, Cost.OfMana("{" + n + "}"), c.Source)).ToList();
            if (affordable.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: pay how much to draw that many cards?", new[] { 0 }.Concat(affordable).Select(n => new ChoiceOption(n == 0 ? "Pay nothing" : $"Pay {{{n}}}", value: n)), c.Source.InstanceId);
            yield return ask;
            if (ask.Value == 0) yield break;
            var payment = new Outcome();
            foreach (var request in c.Game.Pay(c.ControllerId, Cost.OfMana("{" + ask.Value + "}"), "Draw cards?", c.Source, payment)) yield return request;
            if (payment.IsSuccess) foreach (var request in Draws.Take(c, c.ControllerId, ask.Value)) yield return request;
        }

        /// <summary>"If you haven't added mana with this ability this turn, you may add X mana of any one color, where X is the number of Islands target opponent controls."</summary>
        public static IEnumerable<ChoiceRequest> CarpetOfFlowers(EffectContext c)
        {
            var count = PlayerSet.Target().Find(c).Sum(o => o.Battlefield.Count(card => card.Effective.HasType("Island")));
            if (count == 0 || c.Source.WasUsedThisTurn(nameof(CarpetOfFlowers))) yield break;
            var ask = YesOrNo(c, c.Controller, $"add {count} mana of any one color?", "Add mana", "Add none now");
            yield return ask;
            if (!ask.IsYes) yield break;
            c.Source.UseOncePerTurn(nameof(CarpetOfFlowers));
            foreach (var request in new AddMana(count) { IsOneColor = true }.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> SmugglersShare(EffectContext c)
        {
            var opponents = OpponentsOf(c).ToList();
            var drew = opponents.Count(o => c.State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == o.PlayerId) >= 2);
            var lands = opponents.Count(o => c.State.History.Count(e => e.Type == TriggerType.EntersBattlefield && e.PlayerId == o.PlayerId && e.Card.Effective.HasType("Land")) >= 2);
            foreach (var request in Draws.Take(c, c.ControllerId, drew)) yield return request;
            foreach (var request in c.CreateTokens(c.ControllerId, Tokens.FindArtifact("Treasure"), lands)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> Selvala(EffectContext c)
        {
            var players = PlayerSet.Everyone.Find(c);
            var cards = players.Select(p => p.Library.FirstOrDefault()).Where(o => o != null).ToList();
            c.Game.Write($"The players reveal {NamesOf(cards)}.");
            var count = cards.Count(o => !o.Face.IsLand);
            if (count > 0)
            {
                c.Game.AddMana(c.ControllerId, Enumerable.Repeat(ManaType.G, count).ToArray());
                c.Game.ChangeLife(c.ControllerId, count);
            }
            foreach (var player in players) foreach (var request in Draws.Take(c, player.PlayerId, 1)) yield return request;
        }

        /// <summary>"Each player may draw a card, then each player who drew a card this way gains 1 life." Everybody decides before anybody draws (101.4).</summary>
        public static IEnumerable<ChoiceRequest> Kwain(EffectContext c)
        {
            var before = PlayerSet.Everyone.Find(c).Select(p => (Player: p, Drawn: Draws.CountThisTurn(c.State, p.PlayerId))).ToList();
            var willing = new List<PlayerState>();
            foreach (var (player, _) in before.Where(o => c.State.CanDraw(o.Player)))
            {
                var ask = YesOrNo(c, player, "draw a card and gain 1 life?", "Draw a card", "Don't draw");
                yield return ask;
                if (ask.IsYes) willing.Add(player);
            }
            foreach (var player in willing) foreach (var request in Draws.Take(c, player.PlayerId, 1)) yield return request;
            foreach (var (player, drawn) in before) if (Draws.CountThisTurn(c.State, player.PlayerId) > drawn) c.Game.ChangeLife(player.PlayerId, 1);
        }

        public static IEnumerable<ChoiceRequest> SeizeTheSpotlight(EffectContext c)
        {
            var (fame, fortune) = (new List<PlayerState>(), new List<PlayerState>());
            foreach (var opponent in OpponentsOf(c))
            {
                var ask = YesOrNo(c, opponent, $"choose fame ({c.Controller.Name} takes a creature of yours for the turn) or fortune (they draw a card and get a Treasure).", "Fame", "Fortune");
                yield return ask;
                (ask.IsYes ? fame : fortune).Add(opponent);
            }
            var taken = new List<CardInstance>();
            foreach (var opponent in fame)
            {
                var options = opponent.Battlefield.Where(o => o.IsCreature).ToList();
                if (options.Count == 0) continue;
                var ask = Pick(c, c.Controller, $"gain control of a creature of {opponent.Name}.", options, "Take {0}");
                yield return ask;
                taken.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var effect in new Effect[] { new GainControl(These(taken), Duration.EndOfTurn), new UntapPermanent(These(taken)), new GrantKeywordUntilEot(These(taken), Keyword.Haste) }) effect.Run(c).ToList();
            foreach (var _ in fortune)
            {
                foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
                foreach (var request in c.CreateTokens(c.ControllerId, Tokens.FindArtifact("Treasure"), 1)) yield return request;
            }
        }

        public static IEnumerable<ChoiceRequest> BattleAngels(EffectContext c)
        {
            var that = PlayerSet.TriggerPlayer.Find(c).FirstOrDefault();
            if (that == null) yield break;
            bool HasMost(Func<PlayerState, int> count) => c.State.LivingPlayers.All(o => o == that || count(o) < count(that));
            if (HasMost(o => o.Hand.Count))
            {
                foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
            }
            if (HasMost(o => o.Battlefield.Count(card => card.Effective.HasType("Land"))))
            {
                foreach (var request in c.CreateTokens(c.ControllerId, Tokens.FindArtifact("Treasure"), 1)) yield return request;
            }
            if (HasMost(o => o.Life)) c.Game.ChangeLife(c.ControllerId, 3);
        }

        public static void TreeOfPerdition(EffectContext c)
        {
            var opponent = PlayerSet.Target().Find(c).FirstOrDefault();
            if (opponent == null || !c.IsSourceStillThere) return;
            var (life, toughness) = (opponent.Life, c.Source.Toughness);
            c.Game.ChangeLife(opponent.PlayerId, toughness - life);
            if (opponent.Life != toughness) return;
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { c.Source }, new Modification { SetToughness = life }, Duration.Permanent, c.ControllerId));
        }

        public static IEnumerable<ChoiceRequest> Ardenn(EffectContext c)
        {
            var host = CardSet.Target().Find(c).FirstOrDefault();
            var player = PlayerSet.Target().Find(c).FirstOrDefault();
            if (host == null && player == null) yield break;
            var done = new List<CardInstance>();
            while (true)
            {
                var options = c.Controller.Battlefield.Where(o => (o.IsAura || o.IsEquipment) && !done.Contains(o) && (host != null
                    ? o.AttachedToId != host.InstanceId && SceneScripts.CanBeAttached(o, host, c)
                    : o.AttachedToPlayerId != player.PlayerId && SceneScripts.CanEnchant(o, player))).ToList();
                if (options.Count == 0) yield break;
                var ask = Pick(c, c.Controller, $"attach what to {host?.Name ?? player.Name}?", options, "Attach {0}", "Attach nothing more");
                yield return ask;
                if (ask.CardId == null) yield break;
                done.Add(c.State.GetCard(ask.CardId.Value));
                if (host != null) c.Game.Attach(ask.CardId.Value, host.InstanceId);
                else c.Game.AttachToPlayer(ask.CardId.Value, player.PlayerId);
            }
        }

        /// <summary>"Destroy each nonland permanent with mana value X whose controller was dealt combat damage by this creature this turn."</summary>
        public static void SteelHellkite(EffectContext c)
        {
            var hit = c.State.History.Where(e => e.Type == TriggerType.DealsCombatDamage && e.Card == c.Source && e.PlayerId != null).Select(e => e.PlayerId.Value).ToHashSet();
            c.Game.Destroy(Ids(c.State.Battlefield.Where(o => !o.Effective.HasType("Land") && o.ManaValue == c.X && hit.Contains(o.ControllerId))));
        }

        public static IEnumerable<ChoiceRequest> TapOrToken(EffectContext c, CardDefinition token)
        {
            var card = c.IsTriggerCardStillThere ? c.Trigger.Card : null;
            if (card != null && !card.IsTapped)
            {
                var owner = c.State.GetPlayer(card.ControllerId);
                var ask = YesOrNo(c, owner, $"tap {card.Name}? Otherwise {c.Controller.Name} creates {Wording.AddArticle(token.Name)}.", $"Tap {card.Name}", "Leave it untapped");
                yield return ask;
                if (ask.IsYes)
                {
                    c.Game.SetTapped(card.InstanceId, true, owner.PlayerId);
                    yield break;
                }
            }
            foreach (var request in c.CreateTokens(c.ControllerId, token, 1)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> UginTheIneffable(EffectContext c, CardDefinition token)
        {
            var card = c.Controller.Library.FirstOrDefault();
            if (card != null) c.Game.ExileFaceDown(new[] { card.InstanceId });
            var count = card?.ZoneChangeCount;
            var made = new List<int>();
            foreach (var request in c.CreateTokens(c.ControllerId, token, 1, created: made)) yield return request;
            var created = made.Select(c.State.GetCard).ToList();
            if (card == null) yield break;
            var back = new Act(x =>
            {
                if (card.Zone == ZoneType.Exile && card.ZoneChangeCount == count) x.Game.MoveCard(card.InstanceId, ZoneType.Hand);
            });
            new SetUpTrigger("Put the exiled card into your hand.", new TriggerCondition(TriggerType.LeavesBattlefield), back) { Cards = These(created) }.Run(c).ToList();
        }

        public static IEnumerable<ChoiceRequest> DeflectingPalm(EffectContext c) => PreventFromChosenSource(c, null, x => new[] { GameTarget.Player(x.ControllerId) },
            (game, x, from, _, amount) => game.DealDamage(x.Source.InstanceId, GameTarget.Player(from.ControllerId), amount));

        /// <summary>"The next time a source of your choice would deal damage this turn, prevent that damage."</summary>
        /// <param name="c">The spell or ability.</param>
        /// <param name="kind">Which sources can be chosen. Null for all.</param>
        /// <param name="to">Whom the damage would be dealt to. Null for anybody.</param>
        /// <param name="then">What else happens. Null for nothing.</param>
        public static IEnumerable<ChoiceRequest> PreventFromChosenSource(EffectContext c, CardFilter kind, Func<EffectContext, IEnumerable<GameTarget>> to, Action<IGameEffects, EffectContext, CardInstance, GameTarget, int> then)
        {
            var sources = c.State.Battlefield.Concat(c.State.Stack.Where(i => i.Kind == StackItemKind.Spell && i != c.Item).Select(i => c.State.GetCard(i.SourceCardId)))
                .Where(o => kind?.Matches(o, c) != false).OrderByDescending(o => o.ControllerId != c.ControllerId).ThenByDescending(o => !o.AttackTarget.IsNone).ToList();
            var targets = to?.Invoke(c).ToList();
            if (sources.Count == 0 || targets?.Count == 0) yield break;
            var ask = Pick(c, c.Controller, "choose the source whose next damage is prevented.", sources, "Choose {0}");
            yield return ask;
            var source = c.State.GetCard(ask.CardId.Value);
            var rule = new RuleChange(RuleType.Damage) { Prevents = true, Shield = new DamageShield(), Cards = new CardFilter(source.Name) { Where = (o, _) => o == source }, WhenPrevented = then };
            if (targets != null) rule.ProtectOnly(c.State, targets[0]);
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("Prevent the next damage") { Rule = rule }, Duration.EndOfTurn);
        }

        public static IEnumerable<ChoiceRequest> RenewedSolidarity(EffectContext c)
        {
            var entered = c.State.History.Where(e => e.Type == TriggerType.EntersBattlefield && e.Card != null).Select(e => e.Card).ToHashSet();
            var tokens = c.Controller.Battlefield.Where(o => o.IsToken && entered.Contains(o) && c.ChosenType != null && o.Effective.HasType(c.ChosenType)).ToList();
            foreach (var token in tokens) foreach (var request in new CreateTokenCopy(These(new[] { token }), 1).Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> Obliterator(EffectContext c)
        {
            var source = c.Trigger?.Source;
            if (source == null) yield break;
            var player = c.State.GetPlayer(c.Remember(source).ControllerId);
            var gone = new List<CardInstance>();
            while (gone.Count < c.Trigger.Amount)
            {
                var options = player.Battlefield.Where(o => o.CanBeSacrificed).Except(gone).ToList();
                if (options.Count == 0) break;
                var ask = Pick(c, player, $"sacrifice a permanent ({gone.Count + 1} of {c.Trigger.Amount}).", options, "Sacrifice {0}");
                yield return ask;
                gone.Add(c.State.GetCard(ask.CardId.Value));
            }
            c.Game.Sacrifice(Ids(gone));
        }

        public static IEnumerable<ChoiceRequest> SettleTheWreckage(EffectContext c)
        {
            var player = PlayerSet.Target().Find(c).FirstOrDefault();
            if (player == null) yield break;
            var attackers = player.Battlefield.Where(o => o.IsCreature && !o.AttackTarget.IsNone).ToList();
            c.Game.MoveCards(Ids(attackers), ZoneType.Exile);
            var count = attackers.Count(o => o.Zone != ZoneType.Battlefield);
            if (count == 0) yield break;
            var ask = YesOrNo(c, player, $"search your library for up to {count} basic land cards?", "Search", "Don't search");
            yield return ask;
            if (!ask.IsYes) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Search(c, player, player, "basic land cards", o => o.Face.IsLand && o.Face.HasType("Basic"), count, found)) yield return request;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found), _ => player.PlayerId, true)) yield return request;
            c.Game.Shuffle(player.PlayerId);
        }

        public static IEnumerable<ChoiceRequest> VillainousWealth(EffectContext c)
        {
            var opponent = PlayerSet.Target().Find(c).FirstOrDefault();
            if (opponent == null) yield break;
            var cards = opponent.Library.Take(c.X).ToList();
            c.Game.MoveCards(Ids(cards), ZoneType.Exile);
            foreach (var request in new CastNow(These(cards.Where(o => o.Zone == ZoneType.Exile))) { IsAnyNumber = true, MaximumManaValue = c.X }.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> ProteanHulk(EffectContext c)
        {
            var found = new List<CardInstance>();
            foreach (var request in Search(c, c.Controller, c.Controller, "creature cards with total mana value 6 or less", o => o.Face.IsCreature && o.ManaValue + found.Sum(f => f.ManaValue) <= 6, int.MaxValue, found)) yield return request;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found), _ => c.ControllerId, false)) yield return request;
            c.Game.Shuffle(c.ControllerId);
        }

        public static IEnumerable<ChoiceRequest> Thrasios(EffectContext c)
        {
            var card = c.Controller.Library.FirstOrDefault();
            if (card != null) c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
            if (card == null || !card.Face.IsLand) foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
            else foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, true)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> DruidOfPurification(EffectContext c)
        {
            var chosen = new HashSet<int>();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId))
            {
                var options = c.State.Battlefield.Where(o => o.ControllerId != c.ControllerId && (o.Effective.HasType("Artifact") || o.Effective.HasType("Enchantment"))).ToList();
                if (options.Count == 0) yield break;
                var ask = Pick(c, player, $"choose an artifact or enchantment to destroy, among those that {c.Controller.Name} doesn't control?", options, "Destroy {0}", "Choose nothing");
                yield return ask;
                if (ask.CardId != null) chosen.Add(ask.CardId.Value);
            }
            c.Game.Destroy(chosen.ToList());
        }

        public static IEnumerable<ChoiceRequest> AgitatorAnt(EffectContext c)
        {
            var chosen = new List<CardInstance>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var options = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (options.Count == 0) continue;
                var ask = Pick(c, player, "put two +1/+1 counters on a creature of yours? It is goaded then.", options, "Choose {0}", "Choose nothing");
                yield return ask;
                if (ask.CardId != null) chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var card in chosen) c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 2);
            new Goad(These(chosen)).Run(c).ToList();
        }

        public static IEnumerable<ChoiceRequest> WorldsoulsRage(EffectContext c)
        {
            var chosen = new List<CardInstance>();
            while (chosen.Count < c.X)
            {
                var options = c.Controller.Hand.Concat(c.Controller.Graveyard).Where(o => o.Face.IsLand && !chosen.Contains(o)).ToList();
                if (options.Count == 0) break;
                var ask = Pick(c, c.Controller, $"put a land card onto the battlefield tapped? ({chosen.Count} of up to {c.X})", options, "Put {0} onto the battlefield", "Put nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(chosen), _ => c.ControllerId, true)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> Gonti(EffectContext c)
        {
            var opponent = PlayerSet.Target().Find(c).FirstOrDefault();
            var cards = opponent?.Library.Take(4).ToList();
            if (opponent == null || cards.Count == 0) yield break;
            var ask = Pick(c, c.Controller, $"exile one of the top cards of {opponent.Name}'s library face down.", cards, "Exile {0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Game.ExileFaceDown(new[] { card.InstanceId });
            PutOnBottomAtRandom(c, cards.Where(o => o != card));
            if (card.Zone == ZoneType.Exile) c.Game.AllowPlaying(new PlayPermission { PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = false, Spends = ManaUse.AnyType, Duration = Duration.Permanent });
        }
    }
}

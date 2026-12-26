using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the texts in OracleParser.SeldomTwists.cs do.</summary>
    internal static class SeldomTwist
    {
        private static readonly string[] KindsToKeep = { "Artifact", "Creature", "Enchantment", "Planeswalker" };

        internal static ChoiceRequest AskForNumber(EffectContext c, int playerId, string question, int from, int to) =>
            new ChoiceRequest(ChoiceType.X, playerId, $"{c.Source.Name}: {question}", Enumerable.Range(from, to - from + 1).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);

        /// <summary>For Squee's Revenge.</summary>
        public static IEnumerable<ChoiceRequest> PressLuck(EffectContext c)
        {
            var ask = AskForNumber(c, c.ControllerId, "how many coins do you want to flip? You have to win all of them.", 0, 20);
            yield return ask;
            var flips = new CoinFlips(c);
            // One after the other, until one is lost.
            foreach (var request in flips.Call(ask.Value > 1 ? (int?)null : ask.Value)) yield return request;
            for (var i = 0; i < ask.Value; i++)
            {
                var coin = new Coin(c.Controller);
                foreach (var request in flips.Flip(coin)) yield return request;
                if (!coin.IsGood) yield break;
            }
            foreach (var request in new DrawCards(PlayerSet.You, 2 * ask.Value).Run(c)) yield return request;
        }

        /// <summary>For Boreas Charger.</summary>
        public static IEnumerable<ChoiceRequest> CatchUp(EffectContext c, CardFilter filter)
        {
            int Lands(PlayerState player) => player.Battlefield.Count(o => o.Effective.HasType("Land"));
            var richer = new PlayerSet("opponents with more lands", x => PlayerSet.Opponents.Find(x).Where(o => Lands(o) > Lands(x.Controller)));
            var more = 0;
            if (richer.Find(c).Count > 0)
            {
                foreach (var request in new ChooseOpponent(richer, false).Run(c)) yield return request;
                more = Lands(c.State.GetPlayer(c.ChosenPlayerId.Value)) - Lands(c.Controller);
            }
            var places = Enumerable.Range(0, more).Select(i => i == 0 ? ZoneType.Battlefield : ZoneType.Hand).ToArray();
            if (more == 0) c.Game.Shuffle(c.ControllerId);
            else foreach (var request in new SearchLibrary(filter, places) { IsTapped = true }.Run(c)) yield return request;
        }

        /// <summary>For Soulfire Eruption: one target after the other, in turn order. You choose the order among those of the same player.</summary>
        public static IEnumerable<ChoiceRequest> Erupt(EffectContext c, int firstTarget)
        {
            var exiled = new List<int>();
            var targets = c.Targets.Skip(firstTarget).Where(t => !t.IsNone).ToList();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                var theirs = targets.Where(t => (t.PlayerId ?? c.State.GetCard(t.CardId.Value).ControllerId) == player.PlayerId).ToList();
                while (theirs.Count > 0)
                {
                    var next = theirs[0];
                    if (theirs.Count > 1)
                    {
                        var ask = new ChoiceRequest(ChoiceType.Target, c.ControllerId, $"{c.Source.Name}: for which target do you exile the next card?",
                            theirs.Select((t, i) => new ChoiceOption(t.PlayerId == null ? c.State.GetCard(t.CardId.Value).Name : player.Name, t.CardId, i) { Target = t }), c.Source.InstanceId);
                        yield return ask;
                        next = theirs[ask.Value];
                    }
                    theirs.Remove(next);
                    foreach (var request in new ExileTop(PlayerSet.You, 1).Run(c)) yield return request;
                    if (!c.Selected.Any()) continue;
                    exiled.AddRange(c.Selected);
                    c.Game.DealDamage(c.Source.InstanceId, next, c.State.GetCard(c.Selected[0]).ManaValue);
                    if (c.State.IsMoveOpen) yield return null;
                }
            }
            c.Selected.Clear();
            c.Selected.AddRange(exiled);
        }

        /// <summary>The same for each of several cards. While it runs, "those cards" are only the one it is about.</summary>
        public static IEnumerable<ChoiceRequest> ForEachCard(EffectContext c, CardSet cards, Effect does)
        {
            foreach (var card in cards.Find(c))
            {
                c.Selected.Clear();
                c.Selected.Add(card.InstanceId);
                foreach (var request in does.Run(c)) yield return request;
            }
        }

        /// <summary>For Frontline Heroism: the copy gets the new token as its target.</summary>
        public static IEnumerable<ChoiceRequest> CopyForToken(EffectContext c, Effect create)
        {
            foreach (var request in create.Run(c)) yield return request;
            var spell = StackTargets.OfTrigger(c);
            if (spell == null) yield break;
            // Of several tokens one is chosen (707.10e). Those that the spell could not target are no choice.
            var tokens = c.Selected.Select(c.State.GetCard).Where(o => o.IsToken && c.Game.CouldOnlyTarget(spell, c.ControllerId, GameTarget.Card(o.InstanceId))).ToList();
            var target = tokens.FirstOrDefault();
            if (tokens.GroupBy(o => (o.Name, o.Power, o.Toughness)).Count() > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which token does the copy of {spell.Name} target?", tokens, "Target {0}");
                yield return ask;
                target = c.State.GetCard(ask.CardId.Value);
            }
            if (target == null) yield break;
            foreach (var request in new CopyOnStack(StackTargets.OfTrigger) { OnlyTarget = _ => target }.Run(c)) yield return request;
        }

        /// <summary>For Midnight Crusader Shuttle.</summary>
        public static IEnumerable<ChoiceRequest> Abduct(EffectContext c)
        {
            var victim = c.State.GetPlayer(c.DecidingPlayerId.Value);
            var creatures = victim.Battlefield.Where(o => o.IsCreature).ToList();
            if (creatures.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature of {victim.Name} do you take?", creatures, "Take {0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification(), Duration.EndOfTurn, c.ControllerId) { NewControllerId = c.ControllerId });
            if (card.ControllerId != c.ControllerId) yield break;
            c.Game.SetTapped(card.InstanceId, true);
            c.Game.PutIntoAttack(card.InstanceId, GameTarget.Player(victim.PlayerId));
        }

        /// <summary>For Anzrag's Rampage.</summary>
        public static IEnumerable<ChoiceRequest> Rampage(EffectContext c)
        {
            c.Game.Destroy(c.State.Battlefield.Where(o => o.Effective.HasType("Artifact") && o.ControllerId != c.ControllerId).Select(o => o.InstanceId).ToList());
            if (c.State.IsMoveOpen) yield return null;
            var broken = c.State.History.Count(e => e.Type == TriggerType.Dies && e.Snapshot?.Looks.HasType("Artifact") == true);
            foreach (var request in new ExileTop(PlayerSet.You, broken).Run(c)) yield return request;
            var creatures = c.Selected.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Exile && o.Face.HasType("Creature")).ToList();
            c.Selected.Clear();
            if (creatures.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature do you put onto the battlefield?", creatures, "{0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, false)) yield return request;
            if (c.State.GetCard(id).Zone != ZoneType.Battlefield) yield break;
            c.Selected.Add(id);
            foreach (var request in new ChangeUntilEot(CardSet.Selected, _ => new Modification { Keywords = new[] { "Haste" } }) { Duration = Duration.Permanent }.Run(c)) yield return request;
            foreach (var request in new SetUpTrigger("Return it to your hand.", new TriggerCondition(TriggerType.EndStep), new ReturnToHand(CardSet.Selected)).Run(c)) yield return request;
        }

        /// <summary>For Rootweaver Druid: everybody searches, and one card of each is yours.</summary>
        public static IEnumerable<ChoiceRequest> ShareLands(EffectContext c, CardFilter filter, int most)
        {
            var (searches, yours, theirs) = (new List<(PlayerState Player, List<CardInstance> Found)>(), new List<int>(), new List<int>());
            foreach (var player in PlayerSet.Opponents.Find(c).Where(p => Searching.IsPossible(c, p)))
            {
                var may = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: search your library for up to {most} {filter.Text}? One of them goes to {c.Controller.Name}.", c.Source.InstanceId);
                yield return may;
                if (!may.IsYes) continue;
                var found = new List<CardInstance>();
                foreach (var request in Searching.Choose(c, player, player, _ => Wording.One(filter.Text), o => filter.Matches(o, c), most, found)) yield return request;
                searches.Add((player, found));
            }
            foreach (var (player, found) in searches) Searching.Finish(c, player, player, found);
            foreach (var (player, found) in searches.Where(s => s.Found.Count > 0))
            {
                var kinds = found.GroupBy(o => o.Name).Select(g => g.First()).ToList();
                var give = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which one goes to {c.Controller.Name}?", kinds, "Give {0}");
                if (kinds.Count > 1) yield return give;
                var gift = kinds.Count > 1 ? give.CardId.Value : kinds[0].InstanceId;
                yours.Add(gift);
                theirs.AddRange(found.Select(o => o.InstanceId).Where(id => id != gift));
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(yours.Concat(theirs).ToList(), o => yours.Contains(o.InstanceId) ? c.ControllerId : o.OwnerId, true)) yield return request;
            foreach (var (player, _) in searches) c.Game.Shuffle(player.PlayerId);
        }

        /// <summary>For Mythos of Snapdax. One permanent can be kept for two of its types.</summary>
        public static IEnumerable<ChoiceRequest> KeepOneOfEach(EffectContext c, bool youChoose)
        {
            var kept = new List<int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                foreach (var type in KindsToKeep)
                {
                    var options = player.Battlefield.Where(o => o.Effective.HasType(type) && !o.Effective.HasType("Land")).ToList();
                    if (options.Count == 0) continue;
                    var ask = ChoiceRequest.ForCards(youChoose ? c.ControllerId : player.PlayerId, $"{c.Source.Name}: which {type.ToLowerInvariant()} does {player.Name} keep?", options, "Keep {0}");
                    yield return ask;
                    kept.Add(ask.CardId.Value);
                }
            }
            c.Game.Sacrifice(c.State.Battlefield.Where(o => !o.Effective.HasType("Land") && !kept.Contains(o.InstanceId)).Select(o => o.InstanceId).ToList());
        }

        public static IEnumerable<ChoiceRequest> WarpWorld(EffectContext c)
        {
            var counts = new Dictionary<int, int>();
            var players = PlayerSet.Everyone.Find(c);
            var permanents = c.State.Battlefield.ToList();
            foreach (var player in players) counts[player.PlayerId] = permanents.Count(o => o.OwnerId == player.PlayerId);
            c.Game.MoveCards(permanents.Select(o => o.InstanceId).ToList(), ZoneType.Library);
            foreach (var player in players) c.Game.Shuffle(player.PlayerId);
            if (c.State.IsMoveOpen) yield return null;
            // Tokens count as permanents, but they are no cards that could be revealed.
            var revealed = players.SelectMany(o => o.Library.Where(card => !card.IsToken).Take(counts[o.PlayerId])).ToList();
            foreach (var player in players) c.Game.Write($"{player.Name} reveals {string.Join(", ", revealed.Where(o => o.OwnerId == player.PlayerId).Select(o => o.Name).DefaultIfEmpty("nothing"))}.");
            var first = revealed.Where(o => new[] { "Artifact", "Creature", "Land" }.Any(o.Face.HasType)).Select(o => o.InstanceId).ToList();
            foreach (var request in c.Game.PutOntoBattlefieldTogether(first, o => o.OwnerId, false)) yield return request;
            var second = revealed.Where(o => o.Zone == ZoneType.Library && o.Face.HasType("Enchantment") && !first.Contains(o.InstanceId)).Select(o => o.InstanceId).ToList();
            foreach (var request in c.Game.PutOntoBattlefieldTogether(second, o => o.OwnerId, false)) yield return request;
            c.Game.MoveCards(revealed.Where(o => o.Zone == ZoneType.Library).Select(o => o.InstanceId).ToList(), ZoneType.Library, toLibraryBottom: true);
        }

        /// <summary>For Master of the Wild Hunt.</summary>
        public static IEnumerable<ChoiceRequest> Hunt(EffectContext c, CardFilter filter, CardSet prey)
        {
            var pack = filter.FindIn(ZoneType.Battlefield, c).Where(o => !o.IsTapped).ToList();
            foreach (var wolf in pack) c.Game.SetTapped(wolf.InstanceId, true);
            var tapped = pack.Where(o => o.IsTapped).ToList();
            var target = prey.Find(c).FirstOrDefault();
            if (target == null) yield break;
            c.Game.DealDamage(tapped.Select(wolf => (wolf.InstanceId, GameTarget.Card(target.InstanceId), wolf.Power)).ToList());
            if (c.State.IsMoveOpen) yield return null;
            var hits = new Dictionary<int, int>();
            for (var left = Math.Max(0, target.Power); left > 0 && tapped.Count > 0; left--)
            {
                var ask = ChoiceRequest.ForCards(target.ControllerId, $"{target.Name} deals {left} more damage. To which one does 1 of it go?", tapped, "{0}");
                yield return ask;
                hits[ask.CardId.Value] = (hits.TryGetValue(ask.CardId.Value, out var before) ? before : 0) + 1;
            }
            if (hits.Count > 0) c.Game.DealDamage(target.InstanceId, hits.Select(h => (GameTarget.Card(h.Key), h.Value)).ToList());
        }

        /// <summary>For Lightstall Inquisitor: each opponent may still play the card, but it costs more.</summary>
        public static IEnumerable<ChoiceRequest> TaxHands(EffectContext c, int more)
        {
            var chosen = new List<(PlayerState Player, int CardId)>();
            foreach (var player in PlayerSet.Opponents.Find(c).Where(o => o.Hand.Count > 0))
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which card do you exile?", player.Hand, "Exile {0}");
                yield return ask;
                chosen.Add((player, ask.CardId.Value));
            }
            c.Game.MoveCards(chosen.Select(o => o.CardId).ToList(), ZoneType.Exile);
            foreach (var (player, id) in chosen)
            {
                var card = c.State.GetCard(id);
                if (card.Zone != ZoneType.Exile) continue;
                c.Game.AllowPlaying(new PlayPermission
                {
                    PlayerId = player.PlayerId, CardId = id, ZoneChanges = card.ZoneChangeCount, Duration = Duration.Permanent, Extra = Cost.OfMana("{" + more + "}"), LandsEnterTapped = true
                });
            }
        }

        /// <summary>For Ethereal Valkyrie: a card from the hand becomes foretold, for less than its mana cost.</summary>
        public static IEnumerable<ChoiceRequest> ForetellOne(EffectContext c, int less)
        {
            if (c.Controller.Hand.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you exile face down?", c.Controller.Hand, "Exile {0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Game.ExileFaceDown(new[] { card.InstanceId }, c.ControllerId);
            if (card.Zone != ZoneType.Exile || card.Face.IsLand) yield break;
            SeldomRare.AllowForetoldCard(c, card, c.ControllerId, card.Face.ManaCost?.Minus(ManaCost.Parse("{" + less + "}")));
            // It can also be cast for a foretell cost of its own.
            SeldomRare.AllowForetoldCard(c, card, c.ControllerId, card.Face.Behavior.ForetellCost);
        }

        /// <summary>For Master of Predicaments. The card stays unknown to the others until it is cast.</summary>
        public static IEnumerable<ChoiceRequest> GuessManaValue(EffectContext c, PlayerSet who, int limit)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState guesser) || c.Controller.Hand.Count == 0) yield break;
            var pick = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card does {guesser.Name} have to guess?", c.Controller.Hand, "{0}");
            yield return pick;
            var card = c.State.GetCard(pick.CardId.Value);
            var guess = ChoiceRequest.YesOrNo(guesser.PlayerId, $"{c.Source.Name}: is the mana value of the chosen card in {c.Controller.Name}'s hand greater than {limit}?", c.Source.InstanceId, $"Greater than {limit}", $"{limit} or less").OrSomebodyElse();
            yield return guess;
            var isRight = guess.IsYes == card.ManaValue > limit;
            c.Game.Write($"{guesser.Name} guesses {(isRight ? "right" : "wrong")}.");
            if (isRight) yield break;
            c.Selected.Clear();
            c.Selected.Add(card.InstanceId);
            foreach (var request in new CastNow(CardSet.Selected).Run(c)) yield return request;
        }

        /// <summary>For Gollum, Scheming Guide.</summary>
        public static IEnumerable<ChoiceRequest> GuessTopCard(EffectContext c)
        {
            foreach (var request in new ArrangeTop(2).Run(c)) yield return request;
            var kind = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: do you choose land or nonland? An opponent guesses whether your top card is that.", c.Source.InstanceId, "Land", "Nonland");
            yield return kind;
            foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
            if (!(c.ChosenPlayerId is int guesser)) yield break;
            // Without a card nobody can guess right.
            if (c.Controller.Library.Count > 0)
            {
                var name = kind.IsYes ? "a land" : "a nonland card";
                var guess = ChoiceRequest.YesOrNo(guesser, $"{c.Source.Name}: is the top card of {c.Controller.Name}'s library {name}?", c.Source.InstanceId).OrSomebodyElse();
                yield return guess;
                var top = c.Controller.Library[0];
                c.Game.Write($"{c.Controller.Name} reveals {top.Name}.");
                if (guess.IsYes == (top.Face.IsLand == kind.IsYes))
                {
                    c.Game.RemoveFromCombat(c.Source.InstanceId);
                    yield break;
                }
            }
            foreach (var request in new DrawCards(PlayerSet.You, 1).Run(c)) yield return request;
            foreach (var request in new ChangeUntilEot(CardSet.Source, _ => new Modification { Keywords = new[] { Keyword.CannotBeBlocked } }).Run(c)) yield return request;
        }

        /// <summary>For Fortune, Loyal Steed.</summary>
        public static IEnumerable<ChoiceRequest> RideAway(EffectContext c)
        {
            // Also when the Mount itself is gone.
            var riders = c.Remember(c.Source).SaddledBy.Distinct().Select(r => (Card: c.State.GetCard(r.CardId), r.ZoneChanges))
                .Where(r => r.Card.ZoneChangeCount == r.ZoneChanges && r.Card.Zone == ZoneType.Battlefield && r.Card.IsCreature).Select(r => r.Card).ToList();
            var going = CardSet.Source.Find(c).Where(o => o.Zone == ZoneType.Battlefield).Select(o => o.InstanceId).ToList();
            if (riders.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature that saddled it leaves with it?", riders, "{0}", "None");
                yield return ask;
                if (ask.CardId is int id) going.Add(id);
            }
            c.Game.MoveCards(going, ZoneType.Exile);
            var back = going.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile).ToList();
            foreach (var request in c.Game.PutOntoBattlefieldTogether(back, o => o.OwnerId, false)) yield return request;
        }

        /// <summary>For Thorin, Mountain-king.</summary>
        public static IEnumerable<ChoiceRequest> Arm(EffectContext c, CardSet gear, CardSet host, Effect then)
        {
            var to = host.Find(c).FirstOrDefault();
            if (to == null) yield break;
            var isArmed = false;
            foreach (var item in gear.Find(c))
            {
                if (item.AttachedToId == to.InstanceId) continue;
                c.Game.Attach(item.InstanceId, to.InstanceId);
                isArmed |= item.AttachedToId == to.InstanceId;
            }
            if (!isArmed) yield break;
            c.Selected.Clear();
            c.Selected.Add(to.InstanceId);
            foreach (var request in then.Run(c)) yield return request;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the texts in OracleParser.SeldomRest.cs do.</summary>
    internal static class SeldomRest
    {
        private static IReadOnlyList<int> Ids(IEnumerable<CardInstance> cards) => cards.Select(o => o.InstanceId).ToList();

        private static ChoiceRequest Ask(EffectContext c, string question, IEnumerable<CardInstance> options, string label, string none = null) =>
            ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: {question}", options, label, none);

        // ---------------------------------------------------------------- Hands and libraries

        public static void ExchangeHandAndLibrary(EffectContext c)
        {
            var (hand, library) = (Ids(c.Controller.Hand), Ids(c.Controller.Library));
            c.Game.MoveCards(hand, ZoneType.Library);
            c.Game.MoveCards(library, ZoneType.Hand);
            c.Game.Shuffle(c.ControllerId);
        }

        public static IEnumerable<ChoiceRequest> ChooseName(EffectContext c)
        {
            var ask = ChooseCardName.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, "");
            yield return ask;
            c.ChosenType = ask.Answer.Label;
            c.Game.Write($"{c.Controller.Name} chooses {ask.Answer.Label}.");
        }

        public static CardFilter Named(string name) => new CardFilter($"creatures named {name}", "Creature") { Where = (card, _) => card.Name == name };

        /// <summary>For Tamiyo, Collector of Tales.</summary>
        public static IEnumerable<ChoiceRequest> NameAndTake(EffectContext c, int count)
        {
            var ask = ChooseCardName.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, "nonland");
            yield return ask;
            var cards = c.Controller.Library.Take(count).ToList();
            c.Game.Write($"{c.Controller.Name} chooses {ask.Answer.Label} and reveals {string.Join(", ", cards.Select(o => o.Name).DefaultIfEmpty("nothing"))}.");
            c.Game.MoveCards(Ids(cards.Where(o => o.Name == ask.Answer.Label)), ZoneType.Hand);
            c.Game.MoveCards(Ids(cards.Where(o => o.Zone == ZoneType.Library)), ZoneType.Graveyard);
        }

        /// <summary>For Jace, Architect of Thought: you search the library of each player for a nonland card and exile it.</summary>
        public static IEnumerable<ChoiceRequest> SearchEveryLibrary(EffectContext c)
        {
            var found = new List<int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                if (Searching.IsPossible(c, c.Controller))
                {
                    var options = Searching.FindCards(c, c.Controller, player).Where(o => !o.Face.IsLand).ToList();
                    if (options.Count > 0)
                    {
                        var ask = Ask(c, $"which card of {player.Name}'s library do you exile?", options, "Exile {0}", "None");
                        yield return ask;
                        if (ask.CardId is int id) found.Add(id);
                    }
                    c.Game.ReportSearch(c.ControllerId);
                }
                c.Game.MoveCards(found.Where(id => c.State.GetCard(id) is var card && card.Zone == ZoneType.Library && card.OwnerId == player.PlayerId).ToList(), ZoneType.Exile);
                c.Game.Shuffle(player.PlayerId);
            }
            c.Selected.Clear();
            c.Selected.AddRange(found.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
        }

        /// <summary>For Ashiok, Nightmare Muse: face-up cards that opponents own in exile.</summary>
        public static IEnumerable<ChoiceRequest> CastTheirExiled(EffectContext c, int most)
        {
            var cards = new CardSet("face-up cards your opponents own from exile", x => x.State.Cards.Where(o => o.Zone == ZoneType.Exile && !o.IsFaceDown && !o.IsHidden && o.OwnerId != x.ControllerId && !o.IsToken));
            return new CastNow(cards) { IsAnyNumber = true, Most = most }.Run(c);
        }

        public static IEnumerable<ChoiceRequest> ExileFromEachGraveyard(EffectContext c, CardFilter filter)
        {
            var chosen = new List<int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var options = player.Graveyard.Where(o => filter.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = Ask(c, $"which card do you exile from {player.Name}'s graveyard?", options, "Exile {0}", "None");
                yield return ask;
                if (ask.CardId is int id) chosen.Add(id);
            }
            c.Game.MoveCards(chosen, ZoneType.Exile);
            if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, chosen, false);
        }

        // ---------------------------------------------------------------- What each player chooses

        /// <summary>"Each player chooses three nonland permanents they control. Destroy all other nonland permanents."</summary>
        public static IEnumerable<ChoiceRequest> KeepSome(EffectContext c, CardFilter filter, int count)
        {
            var kept = new List<CardInstance>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                for (var i = 0; i < count; i++)
                {
                    var options = player.Battlefield.Where(o => filter.Matches(o, c) && !kept.Contains(o)).ToList();
                    if (options.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which permanent do you keep ({i + 1} of {count})?", options, "Keep {0}");
                    yield return ask;
                    kept.Add(c.State.GetCard(ask.CardId.Value));
                }
            }
            c.Game.Destroy(Ids(c.State.Battlefield.Where(o => filter.Matches(o, c) && !kept.Contains(o))));
        }

        /// <summary>"Starting with you, each player chooses a creature. Destroy each creature chosen this way." Two may choose the same one.</summary>
        public static IEnumerable<ChoiceRequest> DestroyChosen(EffectContext c)
        {
            var chosen = new List<int>();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).Where(o => !o.HasLost))
            {
                var options = c.State.Battlefield.Where(o => o.IsCreature).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which creature is destroyed?", options, "Destroy {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            c.Game.Destroy(chosen.Distinct().ToList());
        }

        // ---------------------------------------------------------------- Permanents

        /// <summary>For Battle for Bretagard.</summary>
        public static IEnumerable<ChoiceRequest> CopyDifferentTokens(EffectContext c)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, "which tokens do you copy", "Copy {0}", picked => c.Controller.Battlefield
                .Where(o => o.IsToken && (o.IsCreature || o.Effective.HasType("Artifact")) && picked.All(x => x.Name != o.Name)), chosen)) yield return request;
            foreach (var request in c.Game.CreateTokenCopies(c.ControllerId, chosen.Select(o => new CardSnapshot(o)).ToList(), 1, false, null, new List<int>())) yield return request;
        }

        public static IEnumerable<ChoiceRequest> AttachOne(EffectContext c, CardSet to)
        {
            if (!(to.Find(c).FirstOrDefault() is CardInstance host)) yield break;
            var options = c.Controller.Battlefield.Where(o => o.IsEquipment && o.AttachedToId != host.InstanceId && SceneScripts.CanBeAttached(o, host, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, $"which Equipment do you attach to {host.Name}?", options, "Attach {0}", "None");
            yield return ask;
            if (ask.CardId is int id) c.Game.Attach(id, host.InstanceId);
        }

        /// <summary>"You may put a creature card from your hand onto the battlefield. If that card is an enchantment card, it enters tapped and attacking."</summary>
        public static IEnumerable<ChoiceRequest> PutFromHand(EffectContext c, CardFilter filter, string attacksIf)
        {
            var options = c.Controller.Hand.Where(o => filter.Matches(o, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, "which card do you put onto the battlefield?", options, "Put {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            var isAttacking = c.State.GetCard(id).Face.HasType(attacksIf);
            foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, isAttacking)) yield return request;
            if (!isAttacking) yield break;
            c.Selected.Clear();
            c.Selected.Add(id);
            foreach (var request in new JoinAttack(CardSet.Selected).Run(c)) yield return request;
        }

        /// <summary>For Death in Heaven.</summary>
        public static IEnumerable<ChoiceRequest> ReturnFaceDown(EffectContext c, string type)
        {
            foreach (var card in CardSet.ExiledWithSource.Find(c).Where(o => o.Zone == ZoneType.Exile && o.Face.IsCreature).ToList())
            {
                foreach (var request in c.Game.PutFaceDown(card.InstanceId, c.ControllerId, false)) yield return request;
                // They are only what this says, and cannot be turned face up like manifested cards.
                card.IsManifested = false;
                if (card.Zone == ZoneType.Battlefield) c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { AddTypes = new[] { "Artifact", type } }, Duration.Permanent, c.ControllerId));
            }
        }

        public static IEnumerable<ChoiceRequest> EnterOrTake(EffectContext c, string type)
        {
            foreach (var card in CardSet.ExiledWithSource.Find(c).Where(o => o.Zone == ZoneType.Exile).ToList())
            {
                if (card.GetFace(0).HasType(type))
                {
                    var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: put {card.GetFace(0).Name} onto the battlefield?", card.InstanceId, "Onto the battlefield", "Into its owner's hand");
                    yield return ask;
                    if (ask.IsYes) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
                }
                if (card.Zone == ZoneType.Exile) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
            }
        }

        // ---------------------------------------------------------------- Coins

        /// <summary>Later parts find how many came up heads as "that many".</summary>
        public static IEnumerable<ChoiceRequest> FlipSeveral(EffectContext c, int count)
        {
            var heads = 0;
            for (var i = 0; i < count; i++) if (FlipCoin.Flip(c)) heads++;
            c.LastAmount = heads;
            yield break;
        }
    }
}

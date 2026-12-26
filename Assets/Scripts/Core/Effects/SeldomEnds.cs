using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the texts in OracleParser.SeldomEnds.cs do.</summary>
    internal static class SeldomEnds
    {
        private static ChoiceRequest Ask(EffectContext c, string question, IEnumerable<CardInstance> options, string label, string none = null) =>
            ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: {question}", options, label, none);

        /// <summary>For "When this enters, choose a land card name": the permanent remembers it like a name chosen as it entered.</summary>
        public static IEnumerable<ChoiceRequest> RememberName(EffectContext c, string kind)
        {
            var ask = ChooseCardName.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, kind);
            yield return ask;
            if (c.IsSourceStillThere) c.Source.ChosenType = ask.Answer.Label;
            c.State.Touch();
            c.Game.Write($"{c.Controller.Name} chooses {ask.Answer.Label}.");
        }

        /// <summary>"Ward—Discard a card at random."</summary>
        public static IEnumerable<ChoiceRequest> DiscardAtRandomOrCounter(EffectContext c)
        {
            var player = PlayerSet.TriggerPlayer.Find(c).FirstOrDefault();
            if (player != null && player.Hand.Count > 0)
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: discard a card at random? Otherwise the spell or ability is countered.", c.Source.InstanceId, "Discard", "Don't discard");
                yield return ask;
                if (ask.IsYes)
                {
                    foreach (var request in new DiscardAtRandom(new PlayerSet("that player", _ => new[] { player }), 1).Run(c)) yield return request;
                    yield break;
                }
            }
            foreach (var request in new CounterTriggeringItem().Run(c)) yield return request;
        }

        /// <summary>For Hand of Vecna: one of the two kinds of creatures, chosen as this happens.</summary>
        public static IEnumerable<ChoiceRequest> PumpOne(EffectContext c, string name, Amount amount)
        {
            var options = c.State.Battlefield.Where(o => o.IsCreature && (o.InstanceId == c.Source.AttachedToId || (o.ControllerId == c.ControllerId && o.Name == name))).ToList();
            if (options.Count == 0) yield break;
            var chosen = options[0];
            if (options.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature gets stronger?", options, "{0}");
                yield return ask;
                chosen = c.State.GetCard(ask.CardId.Value);
            }
            var x = amount.Evaluate(c);
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { chosen }, new Modification { Power = x, Toughness = x }, Duration.EndOfTurn, c.ControllerId));
        }

        /// <summary>For Dragon's Fire: as much damage as the revealed card or the chosen creature has power, even if it is gone by now.</summary>
        public static void HurtLikeBeheld(EffectContext c)
        {
            if (!(c.Paid.Where(p => p.Kind == CostKind.Reveal).Select(p => p.Card).FirstOrDefault() is CardSnapshot beheld)) return;
            var now = c.State.GetCard(beheld.CardId);
            var power = now.ZoneChangeCount == beheld.ZoneChangeCount ? now.Power : now.LastKnown?.ZoneChangeCount == beheld.ZoneChangeCount ? now.LastKnown.Power : beheld.Power;
            foreach (var card in CardSet.Target(0).Find(c)) if (power > 0) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Card(card.InstanceId), power);
        }

        /// <summary>For Archfiend of Spite: the player sacrifices that many permanents, or loses that much life. Nobody can sacrifice only some of them.</summary>
        public static IEnumerable<ChoiceRequest> LoseOrSacrifice(EffectContext c, PlayerSet who, Amount much)
        {
            var amount = much.Evaluate(c);
            if (!(who.Find(c).FirstOrDefault() is PlayerState player) || amount < 1) yield break;
            var own = player.Battlefield.Where(o => !o.HasKeyword(Keyword.CannotBeSacrificed)).ToList();
            if (own.Count >= amount)
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: sacrifice {Wording.Count(amount, "permanent")}?", c.Source.InstanceId, "Sacrifice", $"Lose {amount} life");
                yield return ask;
                if (ask.IsYes)
                {
                    var chosen = new List<int>();
                    while (chosen.Count < amount)
                    {
                        var pick = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: what do you sacrifice ({chosen.Count + 1} of {amount})?", own.Where(o => !chosen.Contains(o.InstanceId)), "Sacrifice {0}");
                        yield return pick;
                        chosen.Add(pick.CardId.Value);
                    }
                    c.Game.Sacrifice(chosen);
                    yield break;
                }
            }
            c.Game.ChangeLife(player.PlayerId, -amount);
        }

        /// <summary>For Swooping Pteranodon: the ability at the end of the turn targets a land, which deals the damage.</summary>
        public static IEnumerable<ChoiceRequest> HurtLater(EffectContext c, CardSet it, TargetSpec land, int damage)
        {
            var hurt = it.Find(c).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            var strike = new Act(later =>
            {
                foreach (var (card, count) in hurt.Where(h => h.Card.ZoneChangeCount == h.ZoneChangeCount && h.Card.Zone == ZoneType.Battlefield))
                {
                    if (CardSet.Target(0).Find(later).FirstOrDefault() is CardInstance source) later.Game.DealDamage(source.InstanceId, GameTarget.Card(card.InstanceId), damage);
                }
            });
            return new SetUpTrigger($"Target land deals {damage} damage to that creature.", new TriggerCondition(TriggerType.EndStep), strike) { Targets = new[] { land } }.Run(c);
        }

        /// <summary>For Sigurd, Jarl of Ravensthorpe.</summary>
        public static IEnumerable<ChoiceRequest> AddOrRemove(EffectContext c, string type)
        {
            if (!(CardSet.Target(0).Find(c).FirstOrDefault() is CardInstance card)) yield break;
            if (card.GetCounters(type) > 0)
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: what happens to {card.Name}?", card.InstanceId, $"Add a {type} counter", $"Remove a {type} counter");
                yield return ask;
                if (!ask.IsYes)
                {
                    c.Game.AddCounters(card.InstanceId, type, -1);
                    yield break;
                }
            }
            c.Game.AddCounters(card.InstanceId, type, 1);
        }

        public static IEnumerable<ChoiceRequest> PutSelectedOnTop(EffectContext c, CardFilter filter)
        {
            var options = c.Selected.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Graveyard && filter.Matches(o, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, "which card do you put on top of your library?", options, "Put {0}", "None");
            yield return ask;
            if (ask.CardId is int id) c.Game.MoveCard(id, ZoneType.Library);
        }

        /// <summary>For Kenessos: the top card enters, goes to the bottom, or stays.</summary>
        public static IEnumerable<ChoiceRequest> EnterOrSink(EffectContext c, CardFilter filter)
        {
            if (!(c.Controller.Library.FirstOrDefault() is CardInstance top)) yield break;
            if (filter.Matches(top, c))
            {
                var enter = Ask(c, "do you put the top card of your library onto the battlefield?", new[] { top }, "Put {0} onto the battlefield", "No");
                yield return enter;
                if (enter.CardId != null) foreach (var request in c.Game.PutOntoBattlefield(top.InstanceId, c.ControllerId, false)) yield return request;
            }
            if (top.Zone != ZoneType.Library) yield break;
            var sink = Ask(c, "do you put the top card on the bottom of your library?", new[] { top }, "Put {0} on the bottom", "Leave it on top");
            yield return sink;
            if (sink.CardId != null) c.Game.MoveCards(new[] { top.InstanceId }, ZoneType.Library, toLibraryBottom: true);
        }

        /// <summary>For Quest for Ula's Temple.</summary>
        public static IEnumerable<ChoiceRequest> RevealFor(EffectContext c, CardFilter filter, Effect then)
        {
            if (!(c.Controller.Library.FirstOrDefault() is CardInstance top)) yield break;
            var fits = filter.Matches(top, c);
            var ask = Ask(c, fits ? "do you reveal the top card of your library?" : "the top card of your library.", new[] { top }, fits ? "Reveal {0}" : "{0}", fits ? "Don't reveal it" : null);
            yield return ask;
            if (!fits || ask.CardId == null) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {top.Name}.");
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Shark Shredder: the creature attacks the player that was dealt damage.</summary>
        public static IEnumerable<ChoiceRequest> EnterAttacking(EffectContext c, PlayerSet whom)
        {
            var player = whom.Find(c).FirstOrDefault();
            if (!(CardSet.Target(0).Find(c).FirstOrDefault() is CardInstance card)) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, true)) yield return request;
            if (player != null && c.State.Combat != null && card.Zone == ZoneType.Battlefield && c.State.ActivePlayerId == c.ControllerId) c.Game.PutIntoAttack(card.InstanceId, GameTarget.Player(player.PlayerId));
        }

        /// <summary>For Godsend: later parts find the card as one exiled with this permanent.</summary>
        public static IEnumerable<ChoiceRequest> ExileOne(EffectContext c, CardSet those)
        {
            var options = those.Find(c).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, "which creature do you exile?", options, "Exile {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            c.Game.MoveCard(id, ZoneType.Exile);
            c.Game.LinkExiledCards(c.Item, new[] { id }, false);
        }

        /// <summary>For Tom, Bert, and William: what comes back has only this type.</summary>
        public static IEnumerable<ChoiceRequest> ReturnAs(EffectContext c, string type)
        {
            if (c.Source.Zone != ZoneType.Graveyard) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(c.Source.InstanceId, c.Source.OwnerId, false)) yield return request;
            if (c.Source.Zone != ZoneType.Battlefield) yield break;
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { c.Source }, new Modification { AddTypes = new[] { type }, RemoveTypes = new[] { "Creature" }, RemovesCreatureTypes = true }, Duration.Permanent, c.ControllerId));
        }

        public static IEnumerable<ChoiceRequest> ReturnOne(EffectContext c, CardSet those)
        {
            var options = those.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, "which one returns to its owner's hand?", options, "Return {0}");
            yield return ask;
            c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.LastMiddleSentences.cs do when it takes more than a few lines.</summary>
    /// <summary>
    /// "Put a card you own from outside the game into your hand." A Commander game has no such cards (903.11), so nobody is asked and nothing
    /// happens. CommanderValidator warns about cards that look for them.
    /// </summary>
    internal sealed class OutsideTheGame : SimpleEffect
    {
        internal override bool IsPossible(EffectContext context) => false;

        protected override void Apply(EffectContext context) { }
    }

    internal static class LastMiddleScripts
    {
        /// <summary>Face-up cards that you own in exile, whoever exiled them.</summary>
        internal static IEnumerable<CardInstance> FindOwnInExile(EffectContext c, CardFilter what) =>
            c.State.Cards.Where(o => o.Zone == ZoneType.Exile && o.OwnerId == c.ControllerId && !o.IsHidden && !o.IsFaceDown && what.Matches(o, c));

        /// <summary>"You may choose a face-up artifact card you own in exile. Put that card into your hand."</summary>
        public static IEnumerable<ChoiceRequest> TakeFromExile(EffectContext c, CardFilter what)
        {
            var options = FindOwnInExile(c, what).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you put into your hand?", options, "Take {0}", "None");
            yield return ask;
            if (ask.CardId is int chosen) c.Game.MoveCard(chosen, ZoneType.Hand);
        }

        /// <summary>What was put onto the battlefield this way and is still there.</summary>
        internal static List<CardInstance> FindEntered(EffectContext c, CardFilter what) => c.MovedCards.Where(m => m.To == ZoneType.Battlefield)
            .Select(m => (Card: c.State.GetCard(m.Card.CardId), Count: m.Card.ZoneChangeCount + 1)).Where(o => o.Card.Zone == ZoneType.Battlefield && o.Card.ZoneChangeCount == o.Count && what.Matches(o.Card, c))
            .Select(o => o.Card).ToList();

        /// <summary>"You may attach one of them to a Samurai you control."</summary>
        public static IEnumerable<ChoiceRequest> AttachOneOfThem(EffectContext c, CardFilter what, CardFilter to)
        {
            List<CardInstance> FindHosts(CardInstance card) => to.FindIn(ZoneType.Battlefield, c).Where(o => o.InstanceId != card.AttachedToId && SceneScripts.CanBeAttached(card, o, c)).ToList();
            var options = FindEntered(c, what).Where(o => FindHosts(o).Count > 0).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which one do you attach?", options, "Attach {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            var card = c.State.GetCard(id);
            var host = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what do you attach {card.Name} to?", FindHosts(card), "Attach it to {0}");
            yield return host;
            c.Game.Attach(id, host.CardId.Value);
        }

        // ---------------------------------------------------------------- What a permanent chooses as it enters, or as something happens to it

        /// <summary>What is chosen is written on the card, at once or when it is there.</summary>
        private static void WriteDown(EffectContext c, Action<CardInstance> note)
        {
            if (c.Source.Zone == ZoneType.Battlefield) note(c.Source);
            else c.OnEntering.Add(note);
        }

        /// <summary>"Choose two players." They are different ones.</summary>
        public static IEnumerable<ChoiceRequest> ChoosePlayers(EffectContext c, int count, bool onlyOpponents = false)
        {
            var chosen = new List<PlayerState>();
            while (chosen.Count < count)
            {
                var players = c.State.LivingPlayers.Where(o => !chosen.Contains(o) && !(onlyOpponents && o == c.Controller)).OrderBy(o => o == c.Controller ? 1 : 0).ToList();
                if (players.Count == 0) break;
                var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: choose {(onlyOpponents ? "an opponent" : count == 1 ? "a player" : $"player {chosen.Count + 1} of {count}")}.",
                    players.Select(o => new ChoiceOption(o.Name, value: o.PlayerId)), c.Source.InstanceId);
                yield return ask;
                chosen.Add(c.State.GetPlayer(ask.Value));
            }
            c.Game.Write($"{c.Controller.Name} chooses {(chosen.Count == 0 ? "nobody" : string.Join(" and ", chosen.Select(o => o.Name)))} for {c.Source.Name}.");
            WriteDown(c, card => card.ChosenPlayerIds = chosen.Select(o => o.PlayerId).ToArray());
        }

        /// <summary>"Choose two abilities from among first strike, vigilance, and lifelink."</summary>
        public static IEnumerable<ChoiceRequest> ChooseKeywords(EffectContext c, IReadOnlyList<string> all, int count)
        {
            var chosen = new List<string>();
            while (chosen.Count < count)
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: choose ability {chosen.Count + 1} of {count}.", all.Select((k, i) => new ChoiceOption(k, value: i)).Where(o => !chosen.Contains(o.Label)), c.Source.InstanceId);
                yield return ask;
                chosen.Add(all[ask.Value]);
            }
            c.Game.Write($"{c.Controller.Name} chooses {string.Join(" and ", chosen.Select(k => k.ToLowerInvariant()))} for {c.Source.Name}.");
            WriteDown(c, card => card.ChosenKeywords = chosen);
        }

        /// <summary>"Choose a creature card name and a creature type."</summary>
        public static IEnumerable<ChoiceRequest> ChooseNameAndType(EffectContext c)
        {
            var name = ChooseCardName.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, "creature");
            yield return name;
            var type = ChooseCreatureType.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, Subtypes.CreatureTypes);
            yield return type;
            c.Game.Write($"{c.Controller.Name} chooses the name {name.Answer.Label} and the type {type.Answer.Label} for {c.Source.Name}.");
            WriteDown(c, card => (card.ChosenName, card.ChosenType) = (name.Answer.Label, type.Answer.Label));
        }

        /// <summary>"Choose a creature an opponent controls." Other abilities of the card can say "the chosen creature".</summary>
        public static IEnumerable<ChoiceRequest> NoteCreature(EffectContext c, CardFilter filter)
        {
            var options = filter.FindIn(ZoneType.Battlefield, c).ToList();
            CardInstance chosen = null;
            if (options.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose {Wording.AddArticle(filter.Text)}.", options, "Choose {0}");
                yield return ask;
                chosen = c.State.GetCard(ask.CardId.Value);
                c.Game.Write($"{c.Controller.Name} chooses {chosen.Name} for {c.Source.Name}.");
            }
            c.Source.NotedCard = chosen == null ? ((int, int)?)null : (chosen.InstanceId, chosen.ZoneChangeCount);
        }

        /// <summary>"You may attach it to a creature." Nothing is targeted.</summary>
        public static IEnumerable<ChoiceRequest> MayAttach(EffectContext c, CardFilter to)
        {
            var hosts = to.FindIn(ZoneType.Battlefield, c).Where(o => o.InstanceId != c.Source.AttachedToId && SceneScripts.CanBeAttached(c.Source, o, c)).ToList();
            if (hosts.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what do you attach it to?", hosts, "Attach it to {0}", "Attach it to nothing");
            yield return ask;
            if (ask.CardId is int host) c.Game.Attach(c.Source.InstanceId, host);
        }

        /// <summary>"Remove all counters from any number of artifacts, creatures, and enchantments." Later parts find their number as "that many".</summary>
        public static IEnumerable<ChoiceRequest> RemoveAllCounters(EffectContext c, CardFilter filter)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, "remove all counters from which", "Remove all counters from {0}",
                _ => filter.FindIn(ZoneType.Battlefield, c).Where(o => !c.EntersWith.Contains(o) && o.Counters.Any(n => n.Value > 0)), chosen)) yield return request;
            var removed = 0;
            foreach (var card in chosen)
            {
                foreach (var (type, count) in card.Counters.Where(n => n.Value > 0).Select(n => (n.Key, n.Value)).ToList())
                {
                    c.Game.AddCounters(card.InstanceId, type, -count);
                    // Some counters can't be removed.
                    removed += count - card.GetCounters(type);
                }
            }
            c.LastAmount = removed;
        }

        /// <summary>"An opponent of your choice gains control of it", also in the middle of a spell or ability.</summary>
        public static IEnumerable<ChoiceRequest> GiveToOpponent(EffectContext c)
        {
            var opponents = c.State.TurnOrderFrom(c.ControllerId).Where(o => o != c.Controller).ToList();
            if (opponents.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: which opponent gains control of it?", opponents.Select(o => new ChoiceOption(o.Name, value: o.PlayerId)), c.Source.InstanceId);
            yield return ask;
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { c.Source }, new Modification(), Duration.Permanent, c.ControllerId) { NewControllerId = ask.Value });
        }

        /// <summary>"Change the text of that creature by replacing all instances of one creature type with Vampire."</summary>
        public static IEnumerable<ChoiceRequest> ReplaceType(EffectContext c, CardSet cards, string to)
        {
            foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield))
            {
                // Those that it has or names come first. Any other can be chosen too, but changes nothing.
                var types = Subtypes.CreatureTypes.Where(t => t != to).OrderBy(t => card.Face.HasType(t) ? 0 : OracleParser.ReplaceType(card.Face.OracleText, card.Face.Name, t, to) != card.Face.OracleText ? 1 : 2).ToList();
                var ask = new ChoiceRequest(ChoiceType.CreatureType, c.ControllerId, $"{c.Source.Name}: which creature type becomes {to} in the text of {card.Name}?", types.Select(t => new ChoiceOption(t)), card.InstanceId);
                yield return ask;
                card.ReplaceType(ask.Answer.Label, to);
                c.Game.Write($"{card.Name} says {to} instead of {ask.Answer.Label}.");
            }
        }

        /// <summary>"Put up to three lore counters on it."</summary>
        public static IEnumerable<ChoiceRequest> PutUpTo(EffectContext c, CardSet cards, string type, int most)
        {
            foreach (var card in cards.Find(c).Where(o => c.Game.CanGetCounters(o.InstanceId, type)))
            {
                var ask = SeldomTwist.AskForNumber(c, c.ControllerId, $"how many {type} counters do you put on {card.Name}?", 0, most);
                yield return ask;
                if (ask.Value > 0) c.Game.AddCounters(card.InstanceId, type, ask.Value);
            }
        }
    }
}

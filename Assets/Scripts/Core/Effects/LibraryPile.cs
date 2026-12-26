using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// The cards that an effect has looked at, revealed or exiled from libraries. The sentences after that take some of them,
    /// and then say what happens to "the rest": the cards that nothing has happened to yet.
    /// </summary>
    internal sealed class LibraryPile
    {
        private readonly List<(CardInstance Card, int ZoneChanges)> _cards;

        /// <param name="cards">The cards where they are now, after they were exiled if that is what happened.</param>
        public LibraryPile(IEnumerable<CardInstance> cards) => _cards = cards.Select(c => (c, c.ZoneChangeCount)).ToList();

        /// <summary>Chosen, but perhaps still in the library, such as those that go back on top.</summary>
        public HashSet<int> Taken { get; } = new HashSet<int>();
        public IEnumerable<CardInstance> All => _cards.Select(c => c.Card);
        public IEnumerable<CardInstance> Rest => _cards.Where(c => c.Card.ZoneChangeCount == c.ZoneChanges && !Taken.Contains(c.Card.InstanceId)).Select(c => c.Card);
        /// <summary>It has not gone anywhere yet, but it may have been chosen.</summary>
        public bool IsThere(int cardId) => _cards.Any(c => c.Card.InstanceId == cardId && c.Card.ZoneChangeCount == c.ZoneChanges);
        public bool IsUntouched(int cardId) => Rest.Any(c => c.InstanceId == cardId);

        /// <summary>For a prompt, because the player has to know what there was.</summary>
        public string Names => string.Join(", ", All.Select(c => c.Name));
    }

    internal enum PileSight { LookAt, Reveal, Exile, ExileFaceDown }

    /// <summary>Where a sentence puts cards.</summary>
    internal sealed class PilePlace
    {
        public ZoneType Zone { get; set; }
        public bool IsTapped { get; set; }
        public bool IsAttacking { get; set; }

        /// <summary>On the battlefield under the control of whoever controls the effect, and not of the owner.</summary>
        public bool IsYours { get; set; } = true;
        public string Counter { get; set; }
        public bool IsOnTop { get; set; }
        public bool IsRandom { get; set; }
        public bool IsFaceDown { get; set; }

        /// <summary>Shuffled into the library.</summary>
        public bool IsShuffled { get; set; }

        public IEnumerable<ChoiceRequest> Put(EffectContext c, List<CardInstance> cards)
        {
            var ids = cards.Select(o => o.InstanceId).ToList();
            if (Zone == ZoneType.Battlefield)
            {
                ids = cards.Where(o => o.Effective.IsPermanent).Select(o => o.InstanceId).ToList();
                Effect put = new Script(_ => c.Game.PutOntoBattlefieldTogether(ids, o => IsYours ? c.ControllerId : o.OwnerId, IsTapped));
                foreach (var request in (Counter == null ? put : EnterWith.Create(put, Counter, 1)).Run(c)) yield return request;
                if (IsAttacking) foreach (var request in new JoinAttack(new CardSet("them", _ => cards.Where(o => o.Zone == ZoneType.Battlefield))).Run(c)) yield return request;
            }
            else if (Zone == ZoneType.Exile)
            {
                if (IsFaceDown) c.Game.ExileFaceDown(ids, c.ControllerId);
                else c.Game.MoveCards(ids, ZoneType.Exile);
                if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, ids, false);
            }
            else if (Zone != ZoneType.Library)
            {
                c.Game.MoveCards(ids, Zone);
            }
            else if (IsShuffled)
            {
                var owners = cards.Select(o => o.OwnerId).Distinct().ToList();
                c.Game.MoveCards(cards.Where(o => o.Zone != ZoneType.Library).Select(o => o.InstanceId).ToList(), ZoneType.Library);
                foreach (var owner in owners) c.Game.Shuffle(owner);
            }
            else if (IsOnTop)
            {
                foreach (var owner in cards.GroupBy(o => o.OwnerId).ToList())
                {
                    var order = new List<int>();
                    foreach (var request in CardOrders.Arrange(c, c.Controller, owner, order)) yield return request;
                    c.Game.MoveCards(order.Where(id => c.State.GetCard(id).Zone != ZoneType.Library).ToList(), ZoneType.Library, isInOrder: true);
                    if (c.State.IsMoveOpen) yield return null;
                    c.Game.ArrangeLibraryTop(owner.Key, order);
                }
            }
            else if (IsRandom)
            {
                CardOrders.PutOnBottomAtRandom(c, cards);
            }
            else
            {
                c.Game.MoveCards(ids, ZoneType.Library, toLibraryBottom: true);
            }
        }
    }

    /// <summary>"Reveal the top four cards of your library", or cards until enough of a kind have come up.</summary>
    internal sealed class OpenPile : SimpleEffect
    {
        private readonly PlayerSet _whose;
        private readonly PileSight _sight;
        private readonly Amount _count;

        public OpenPile(PlayerSet whose, PileSight sight, Amount count)
        {
            _whose = whose;
            _sight = sight;
            _count = count;
        }

        /// <summary>For "until you reveal a creature card". The number is then how many of these have to come up.</summary>
        public CardFilter Until { get; set; }

        protected override void Apply(EffectContext c)
        {
            var count = Math.Max(0, _count.Evaluate(c));
            var (seen, found) = (new List<CardInstance>(), new List<CardInstance>());
            foreach (var player in _whose.Find(c).ToList())
            {
                var (cards, hits) = (new List<CardInstance>(), 0);
                foreach (var card in player.Library)
                {
                    if (hits >= count) break;
                    cards.Add(card);
                    if (Until != null && !Until.Matches(card, c)) continue;
                    hits++;
                    found.Add(card);
                }
                seen.AddRange(cards);
                if (cards.Count == 0) continue;
                if (_sight == PileSight.Reveal) c.Game.Write($"{player.Name} reveals {string.Join(", ", cards.Select(o => o.Name))}.");
                if (_sight == PileSight.LookAt) c.Game.LookAt(c.ControllerId, cards);
                if (_sight == PileSight.Exile) c.Game.Write($"{player.Name} exiles {string.Join(", ", cards.Select(o => o.Name))} from the top of the library.");
            }
            var ids = seen.Select(o => o.InstanceId).ToList();
            if (_sight == PileSight.Exile) c.Game.MoveCards(ids, ZoneType.Exile);
            if (_sight == PileSight.ExileFaceDown) c.Game.ExileFaceDown(ids, c.ControllerId);
            if (_sight >= PileSight.Exile)
            {
                if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, ids, false);
                // A commander may have gone somewhere else.
                seen.RemoveAll(o => o.Zone != ZoneType.Exile);
                found.RemoveAll(o => o.Zone != ZoneType.Exile);
            }
            c.Pile = new LibraryPile(seen);
            c.Selected.Clear();
            c.Selected.AddRange(found.Select(o => o.InstanceId));
        }
    }

    /// <summary>"You may put a creature card and/or a land card from among them onto the battlefield", and perhaps "and the rest into your graveyard".</summary>
    internal sealed class TakeFromPile : Effect
    {
        private readonly PilePlace _to;
        private readonly (CardFilter Filter, Amount Count)[] _kinds;

        /// <param name="to">Where the chosen cards go, or null when they are only chosen.</param>
        /// <param name="kinds">What can be taken, and how many of each. A null number means all of them.</param>
        public TakeFromPile(PilePlace to, params (CardFilter Filter, Amount Count)[] kinds)
        {
            _to = to;
            _kinds = kinds;
        }

        public bool IsOptional { get; set; }
        public PilePlace Rest { get; set; }

        /// <summary>For "with total mana value 4 or less".</summary>
        public Amount TotalManaValue { get; set; }

        /// <summary>The cards that were found, and not a choice from all of them.</summary>
        public bool TakesFound { get; set; }

        /// <summary>For "put a random creature card from among them onto the battlefield": nobody chooses.</summary>
        public bool IsAtRandom { get; set; }

        /// <summary>False when nothing fits, so that nobody is asked about it.</summary>
        internal override bool IsPossible(EffectContext c) => c.Pile != null && (TakesFound ? c.Selected.Any(c.Pile.IsThere) : c.Pile.Rest.Any(o => _kinds.Any(k => k.Filter.Matches(o, c))));

        protected override IEnumerable<ChoiceRequest> Do(EffectContext c)
        {
            if (c.Pile == null) yield break;
            var pile = c.Pile;
            var taken = new List<CardInstance>();
            if (TakesFound)
            {
                taken.AddRange(c.Selected.Select(c.State.GetCard).Where(o => pile.IsThere(o.InstanceId)));
            }
            else
            {
                var left = TotalManaValue?.Evaluate(c) ?? int.MaxValue;
                foreach (var (filter, amount) in _kinds)
                {
                    if (amount == null)
                    {
                        taken.AddRange(pile.Rest.Except(taken).Where(o => filter.Matches(o, c)).ToList());
                        continue;
                    }
                    var count = amount.Evaluate(c);
                    for (var i = 0; i < count; i++)
                    {
                        var options = pile.Rest.Except(taken).Where(o => filter.Matches(o, c) && o.ManaValue <= left).ToList();
                        if (options.Count == 0) break;
                        if (IsAtRandom)
                        {
                            taken.Add(options[c.State.Random.Next(options.Count)]);
                            c.Game.Write($"{taken[taken.Count - 1].Name} is chosen at random.");
                            continue;
                        }
                        var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: {_to.Describe(Wording.One(filter.Text))}. You see {pile.Names}.", options, _to == null ? "Choose {0}" : "{0}", IsOptional ? taken.Count == 0 ? "None" : "Nothing more" : null)
                            .Showing(pile.Rest, o => taken.Contains(o) ? "chosen" : null);
                        yield return ask;
                        if (ask.CardId == null) break;
                        var card = c.State.GetCard(ask.CardId.Value);
                        taken.Add(card);
                        left -= TotalManaValue == null ? 0 : card.ManaValue;
                    }
                }
            }
            foreach (var card in taken) pile.Taken.Add(card.InstanceId);
            c.Selected.Clear();
            c.Selected.AddRange(taken.Select(o => o.InstanceId));
            c.LastAmount = taken.Count;
            if (_to != null) foreach (var request in _to.Put(c, taken)) yield return request;
            if (_to?.Zone == ZoneType.Battlefield)
            {
                // An Aura that has nothing to enchant stays where it is, so nothing was done with it (303.4g).
                foreach (var card in taken.Where(o => pile.IsThere(o.InstanceId)))
                {
                    pile.Taken.Remove(card.InstanceId);
                    c.Selected.Remove(card.InstanceId);
                    c.LastAmount--;
                }
            }
            if (Rest != null) foreach (var request in Rest.Put(c, pile.Rest.ToList())) yield return request;
        }
    }

    /// <summary>"Put the rest on the bottom of your library in a random order."</summary>
    internal sealed class PutPileAway : Effect
    {
        private readonly PilePlace _to;
        public PutPileAway(PilePlace to) => _to = to;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext c) => c.Pile == null ? Enumerable.Empty<ChoiceRequest>() : _to.Put(c, c.Pile.Rest.ToList());
    }

    /// <summary>"... If you do, repeat this process."</summary>
    internal sealed class RepeatProcess : Effect
    {
        private const int Most = 1000;
        private readonly Effect _once;
        public RepeatProcess(Effect once) => _once = once;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext c)
        {
            var before = c.StartOver();
            for (var i = 0; i < Most; i++)
            {
                c.Repeats = false;
                foreach (var request in _once.Run(c)) yield return request;
                if (!c.Repeats) break;
                c.StartOver();
            }
            c.Repeats = false;
            // What comes after it is about all of the times together.
            c.StartOver(before);
        }
    }

    internal static class PilePlaceWords
    {
        /// <summary>"put a land card onto the battlefield", for the question which card it is.</summary>
        public static string Describe(this PilePlace place, string what)
        {
            if (place == null) return "choose " + what;
            switch (place.Zone)
            {
                case ZoneType.Hand: return $"put {what} into your hand";
                case ZoneType.Battlefield: return $"put {what} onto the battlefield";
                case ZoneType.Graveyard: return $"put {what} into the graveyard";
                case ZoneType.Exile: return "exile " + what;
                default: return $"put {what} on {(place.IsOnTop ? "top" : "the bottom")} of the library";
            }
        }
    }

    internal static class LibraryPiles
    {
        private static readonly string[] CardTypes = { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery" };

        public static (CardFilter, Amount)[] EachType => CardTypes.Select(t => (new CardFilter(t.ToLowerInvariant() + " card", t), (Amount)1)).ToArray();

        public static (CardFilter, Amount)[] EachColorPair
        {
            get
            {
                var colors = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
                return colors.SelectMany((one, i) => colors.Skip(i + 1).Select(two => (new CardFilter($"{CardReasons.NameColor(one)} and {CardReasons.NameColor(two)} card")
                {
                    Where = (card, _) => card.Effective.Colors.Count() == 2 && card.Effective.Colors.Contains(one) && card.Effective.Colors.Contains(two)
                }, (Amount)1))).ToArray();
            }
        }

        public static bool Share(Characteristics one, Characteristics other, string what)
        {
            if (what == "color") return one.Colors.Intersect(other.Colors).Any();
            return what == "card type" ? CardTypes.Any(t => one.HasType(t) && other.HasType(t)) : Subtypes.CreatureTypes.Any(t => one.HasType(t) && other.HasType(t));
        }

        /// <summary>"Choose land or nonland."</summary>
        public static IEnumerable<ChoiceRequest> ChooseKind(EffectContext c, string[] kinds)
        {
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: choose one.", kinds.Select((k, i) => new ChoiceOption(k.Substring(0, 1).ToUpperInvariant() + k.Substring(1), value: i)), c.Source.InstanceId);
            yield return ask;
            c.ChosenType = kinds[ask.Value];
            c.Game.Write($"{c.Controller.Name} chooses {c.ChosenType}.");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What happens in the passages of OracleParser.WholeScenes.cs.</summary>
    internal static class SceneScripts
    {
        // ---------------------------------------------------------------- What is attached to what

        /// <summary>Whether an Aura or Equipment could be on this permanent. (303.4, 301.5)</summary>
        public static bool CanBeAttached(CardInstance card, CardInstance host, EffectContext c)
        {
            if (host.Zone != ZoneType.Battlefield || host == card || host.IsProtectedFrom(card) || IsNoLongerAttachable(card)) return false;
            return IsAura(card) ? card.Face.Behavior.Enchant?.Cards?.Matches(host, new EffectContext(c.State, card, c.ControllerId)) == true : host.IsCreature && GameEngine.MayAttachTo(card, host);
        }

        /// <summary>Whether this is an Aura that could be on this player.</summary>
        public static bool CanEnchant(CardInstance card, PlayerState player) => IsAura(card) && !IsNoLongerAttachable(card) && !player.HasLost && !player.IsProtectedFrom(card) &&
            card.Face.Behavior.Enchant is TargetSpec enchant && enchant.Cards == null && (enchant.Players == Side.Any || (enchant.Players == Side.Opponent && player.PlayerId != card.ControllerId));

        private static bool IsAura(CardInstance card) => card.Zone == ZoneType.Battlefield ? card.Effective.HasType("Aura") : card.Face.HasType("Aura");

        /// <summary>An Aura or Equipment that is a creature as well cannot be attached to anything, except with reconfigure. (301.5c, 303.4d)</summary>
        private static bool IsNoLongerAttachable(CardInstance card) => card.Zone == ZoneType.Battlefield && card.IsCreature && !card.Face.Behavior.IsReconfigurable;

        /// <summary>Puts cards onto the battlefield attached to a permanent. An Aura that cannot be there stays where it is. (303.4i)</summary>
        public static IEnumerable<ChoiceRequest> PutAttached(EffectContext c, IReadOnlyList<CardInstance> cards, CardSet to)
        {
            var host = to.Find(c).FirstOrDefault();
            foreach (var card in cards)
            {
                var fits = host != null && CanBeAttached(card, host, c);
                if (!fits && card.Face.HasType("Aura")) continue;
                foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false))
                {
                    // What it enchants is not a choice here.
                    var there = fits && card.Zone != ZoneType.Battlefield && request.Type == ChoiceType.Card ? request.Options.FirstOrDefault(o => o.CardId == host.InstanceId) : null;
                    if (there != null) request.Answer = there;
                    else yield return request;
                }
                if (fits && card.Zone == ZoneType.Battlefield && card.AttachedToId != host.InstanceId) c.Game.Attach(card.InstanceId, host.InstanceId);
            }
        }

        /// <summary>For Light-Paws: an Aura with another name and no higher mana value, attached to the source.</summary>
        public static IEnumerable<ChoiceRequest> FindAura(EffectContext c)
        {
            if (!(c.Trigger?.Card is CardInstance entered) || !Searching.IsPossible(c, c.Controller)) yield break;
            var most = c.Remember(entered).ManaValue;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: search your library for an Aura with mana value {most} or less?", c.Source.InstanceId, "Search", "Don't search");
            yield return ask;
            if (!ask.IsYes) yield break;
            var names = new HashSet<string>(c.Controller.Battlefield.Where(o => o.IsAura).Select(o => o.Name));
            var options = Searching.FindCards(c, c.Controller, c.Controller).Where(o => o.Face.HasType("Aura") && o.ManaValue <= most && !names.Contains(o.Name) && c.IsSourceStillThere && CanBeAttached(o, c.Source, c))
                .GroupBy(o => o.Name).Select(g => g.First()).ToList();
            if (options.Count > 0)
            {
                var pick = ChoiceRequest.ForCards(Searching.FindChooser(c, c.Controller, c.Controller), $"{c.Source.Name}: which Aura do you put onto the battlefield?", options, "Find {0}", "Find nothing");
                yield return pick;
                if (pick.CardId is int id)
                {
                    foreach (var request in PutAttached(c, new[] { c.State.GetCard(id) }, CardSet.Source)) yield return request;
                }
            }
            c.Game.ReportSearch(c.ControllerId);
            c.Game.Shuffle(c.ControllerId);
        }

        // ---------------------------------------------------------------- Who keeps what

        /// <summary>For each player, one permanent of each kind is chosen by the controller of the effect. The others are sacrificed.</summary>
        /// <param name="types">The kinds.</param>
        /// <param name="isAtStake">What can be sacrificed.</param>
        public static IEnumerable<ChoiceRequest> KeepOneOfEach(EffectContext c, IReadOnlyList<string> types, Func<CardInstance, bool> isAtStake)
        {
            var kept = new HashSet<int>();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
            {
                foreach (var type in types)
                {
                    var options = player.Battlefield.Where(o => o.Effective.HasType(type)).ToList();
                    if (options.Count == 0) continue;
                    var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which {type.ToLowerInvariant()} does {player.Name} keep?", options, "Keep {0}");
                    yield return ask;
                    kept.Add(ask.CardId.Value);
                }
            }
            c.Game.Sacrifice(c.State.Battlefield.Where(o => isAtStake(o) && !kept.Contains(o.InstanceId)).Select(o => o.InstanceId).ToList());
        }

        public static IEnumerable<ChoiceRequest> KeepOneColor(EffectContext c)
        {
            var colors = new Dictionary<int, ManaType>();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                var ask = ChooseCreatureType.CreateRequest(c.State, player.PlayerId, c.Source, c.Source.Name, new[] { "White", "Blue", "Black", "Red", "Green" });
                yield return ask;
                colors[player.PlayerId] = (ManaType)ask.Value;
                c.Game.Write($"{player.Name} chooses {ask.Answer.Label}.");
            }
            c.Game.MoveCards(c.State.Battlefield.Where(o => o.Effective.Colors.Any(color => color != colors[o.ControllerId])).Select(o => o.InstanceId).ToList(), ZoneType.Exile);
        }

        public static IEnumerable<ChoiceRequest> KeepAlmostNothing(EffectContext c, PlayerSet who)
        {
            foreach (var player in who.Find(c).ToList())
            {
                if (player.Battlefield.Count > 0)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which permanent goes back to its owner's hand? Your other nonland permanents go into their owners' libraries.", player.Battlefield, "Return {0}");
                    yield return ask;
                    c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
                }
                var rest = player.Battlefield.Where(o => !o.Effective.HasType("Land")).ToList();
                c.Game.MoveCards(rest.Select(o => o.InstanceId).ToList(), ZoneType.Library);
                foreach (var owner in rest.Select(o => o.OwnerId).Append(player.PlayerId).Distinct().ToList()) c.Game.Shuffle(owner);
            }
        }

        /// <summary>The controller of the effect makes two piles of a player's permanents, and that player sacrifices one of them.</summary>
        public static IEnumerable<ChoiceRequest> SplitPermanents(EffectContext c, PlayerSet who)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var all = player.Battlefield.ToList();
                var first = new List<CardInstance>();
                while (first.Count < all.Count)
                {
                    var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which permanents go into the first pile ({first.Count} so far)? The others are the second pile.", all.Except(first), "Put {0} into the first pile", "The piles are finished");
                    yield return ask;
                    if (ask.CardId == null) break;
                    first.Add(c.State.GetCard(ask.CardId.Value));
                }
                var second = all.Except(first).ToList();
                string Describe(IEnumerable<CardInstance> pile) => pile.Any() ? string.Join(", ", pile.Select(o => o.Name)) : "nothing";
                var choose = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: which pile do you sacrifice?", c.Source.InstanceId, Describe(first), Describe(second));
                yield return choose;
                c.Game.Sacrifice((choose.IsYes ? first : second).Select(o => o.InstanceId).ToList());
            }
        }

        // ---------------------------------------------------------------- Cards from other places

        /// <summary>"You may play lands and cast spells from among them without paying their mana costs."</summary>
        public static IEnumerable<ChoiceRequest> PlayAny(EffectContext c, CardSet cards)
        {
            var mine = cards.Find(c).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            foreach (var (land, count) in mine)
            {
                if (land.ZoneChangeCount != count || !c.Game.CanPlayLand(c.ControllerId, land.InstanceId)) continue;
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: play {land.Name}?", land.InstanceId, "Play " + land.Name, "Don't play it");
                yield return ask;
                if (!ask.IsYes) continue;
                foreach (var request in c.Game.PlayLand(c.ControllerId, land.InstanceId)) yield return request;
            }
            var left = new CardSet("those cards", _ => mine.Where(o => o.Card.ZoneChangeCount == o.ZoneChangeCount && !o.Card.Face.IsLand).Select(o => o.Card).ToList());
            foreach (var request in new CastNow(left) { IsAnyNumber = true }.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> RevealCreature(EffectContext c)
        {
            var top = c.Controller.Library.FirstOrDefault();
            var options = c.Controller.Hand.Select(o => new ChoiceOption("Reveal " + o.Name, o.InstanceId)).ToList();
            if (top != null) options.Add(new ChoiceOption("Reveal the top card of your library"));
            if (options.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Card, c.ControllerId, $"{c.Source.Name}: which card do you reveal?", options);
            yield return ask;
            var card = ask.CardId is int id ? c.State.GetCard(id) : top;
            c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
            if (!card.Face.IsCreature) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
        }

        /// <summary>For Urza's Bauble. Only the player who looks gets to know the card.</summary>
        public static IEnumerable<ChoiceRequest> LookAtRandomCard(EffectContext c, PlayerSet who)
        {
            foreach (var player in who.Find(c).Where(o => o.Hand.Count > 0).ToList())
            {
                var card = player.Hand[c.State.Random.Next(player.Hand.Count)];
                yield return new ChoiceRequest(ChoiceType.YesOrNo, c.ControllerId, $"{c.Source.Name}: {card.Name} is in the hand of {player.Name}.", new[] { new ChoiceOption("Go on", value: 1) }, card.InstanceId) { IsAlwaysAsked = true };
            }
        }

        public static IEnumerable<ChoiceRequest> TakeLandsFromExile(EffectContext c, PlayerSet who)
        {
            var taken = new List<int>();
            foreach (var player in who.Find(c).ToList())
            {
                while (true)
                {
                    // Nobody knows what a face-down card is.
                    var options = player.Exile.Where(o => o.Face.IsLand && !o.IsFaceDown && !taken.Contains(o.InstanceId)).ToList();
                    if (options.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which lands do you put onto the battlefield ({taken.Count} so far)?", options, "Take {0}", "Nothing more");
                    yield return ask;
                    if (ask.CardId == null) break;
                    taken.Add(ask.CardId.Value);
                }
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(taken, _ => c.ControllerId, false)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> FindForEither(EffectContext c, CardFilter filter, Condition mayEnter)
        {
            if (Searching.IsPossible(c, c.Controller))
            {
                var options = Searching.FindCards(c, c.Controller, c.Controller).Where(o => filter.Matches(o, c)).GroupBy(o => o.Name).Select(g => g.First()).ToList();
                var pick = options.Count == 0 ? null : ChoiceRequest.ForCards(Searching.FindChooser(c, c.Controller, c.Controller), $"{c.Source.Name}: search for {Wording.One(filter.Text)}.", options, "Find {0}", "Find nothing");
                if (pick != null) yield return pick;
                if (pick?.CardId is int id)
                {
                    var card = c.State.GetCard(id);
                    c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                    var enters = false;
                    if (mayEnter.IsMet(c))
                    {
                        var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: where does {card.Name} go?", id, "Onto the battlefield tapped", "Into your hand");
                        yield return ask;
                        enters = ask.IsYes;
                    }
                    if (enters) foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, true)) yield return request;
                    else c.Game.MoveCard(id, ZoneType.Hand);
                }
                c.Game.ReportSearch(c.ControllerId);
            }
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Emeria Shepherd.</summary>
        public static IEnumerable<ChoiceRequest> ReturnToEither(EffectContext c, CardSet cards, bool mayEnter, bool mayStay = true)
        {
            var card = cards.Find(c).FirstOrDefault();
            if (card == null) yield break;
            var options = new List<ChoiceOption> { new ChoiceOption("To your hand", value: 1) };
            if (mayStay) options.Add(new ChoiceOption("It stays in the graveyard"));
            if (mayEnter) options.Insert(0, new ChoiceOption("To the battlefield", value: 2));
            var ask = new ChoiceRequest(ChoiceType.YesOrNo, c.ControllerId, $"{c.Source.Name}: where does {card.Name} go?", options, card.InstanceId);
            yield return ask;
            if (ask.Value == 1) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
            if (ask.Value != 2) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
        }

        /// <summary>For Lim-Dûl's Vault.</summary>
        public static IEnumerable<ChoiceRequest> LookAgain(EffectContext c)
        {
            var player = c.Controller;
            while (true)
            {
                var names = string.Join(", ", player.Library.Take(5).Select(o => o.Name));
                var options = new List<ChoiceOption> { new ChoiceOption("Keep these cards") };
                if (player.CanPayLife(1) && player.Library.Count > 0) options.Add(new ChoiceOption("Pay 1 life for the next five", value: 1));
                var ask = new ChoiceRequest(ChoiceType.YesOrNo, player.PlayerId, $"{c.Source.Name}: the top cards are {(names.Length == 0 ? "none" : names)}.", options, c.Source.InstanceId) { IsAlwaysAsked = true };
                yield return ask;
                if (!ask.IsYes) break;
                c.Game.ChangeLife(player.PlayerId, -1);
                c.Game.MoveCards(player.Library.Take(5).Select(o => o.InstanceId).ToList(), ZoneType.Library, toLibraryBottom: true);
            }
            var last = player.Library.Take(5).ToList();
            c.Game.Shuffle(player.PlayerId);
            var order = new List<int>();
            while (order.Count < last.Count)
            {
                var left = last.Where(o => !order.Contains(o.InstanceId)).ToList();
                var next = left[0].InstanceId;
                if (left.Count > 1)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which card is number {order.Count + 1} from the top?", left, "{0}");
                    yield return ask;
                    next = ask.CardId.Value;
                }
                order.Add(next);
            }
            c.Game.ArrangeLibraryTop(player.PlayerId, order);
        }

        /// <summary>For Arcane Bombardment.</summary>
        public static IEnumerable<ChoiceRequest> Bombard(EffectContext c)
        {
            var cards = c.Controller.Graveyard.Where(o => o.Face.HasType("Instant") || o.Face.HasType("Sorcery")).ToList();
            if (cards.Count > 0)
            {
                var card = cards[c.State.Random.Next(cards.Count)];
                c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                if (card.Zone == ZoneType.Exile) c.Game.LinkExiledCards(c.Item, new[] { card.InstanceId }, false);
            }
            var exiled = CardSet.ExiledWithSource.Find(c).Where(o => o.Zone == ZoneType.Exile).ToList();
            return StapleScripts.CastCopies(c, exiled);
        }

        /// <summary>For Ghost Vacuum.</summary>
        public static IEnumerable<ChoiceRequest> ReleaseGhosts(EffectContext c, IReadOnlyList<CardInstance> cards)
        {
            foreach (var request in c.Game.PutOntoBattlefieldTogether(cards.Select(o => o.InstanceId).ToList(), _ => c.ControllerId, false)) yield return request;
            var there = cards.Where(o => o.Zone == ZoneType.Battlefield).ToList();
            foreach (var card in there) c.Game.AddCounters(card.InstanceId, "flying", 1);
            if (there.Count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(there, new Modification { SetPower = 1, SetToughness = 1, AddTypes = new[] { "Spirit" } }, Duration.Permanent, c.ControllerId));
        }

        // ---------------------------------------------------------------- Everybody gets something

        private static ChoiceRequest WhichPlayer(EffectContext c, IEnumerable<PlayerState> among, string question) =>
            new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: {question}", among.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), c.Source.InstanceId);

        /// <summary>For Gluntch. With fewer than three players the last gifts are left out.</summary>
        public static IEnumerable<ChoiceRequest> Bestow(EffectContext c)
        {
            var left = c.State.TurnOrderFrom(c.ControllerId).ToList();
            var first = WhichPlayer(c, left, "who puts two +1/+1 counters on a creature?");
            yield return first;
            left.RemoveAll(p => p.PlayerId == first.Value);
            var creatures = c.State.GetPlayer(first.Value).Battlefield.Where(o => o.IsCreature).ToList();
            if (creatures.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(first.Value, $"{c.Source.Name}: which creature gets two +1/+1 counters?", creatures, "Choose {0}");
                yield return ask;
                c.Game.AddCounters(ask.CardId.Value, CounterType.PlusOnePlusOne, 2);
            }
            if (left.Count == 0) yield break;
            var second = WhichPlayer(c, left, "who draws a card?");
            yield return second;
            left.RemoveAll(p => p.PlayerId == second.Value);
            foreach (var request in Draws.Take(c, second.Value, 1)) yield return request;
            if (left.Count == 0) yield break;
            var third = WhichPlayer(c, left, "who creates two Treasure tokens?");
            yield return third;
            foreach (var request in c.CreateTokens(third.Value, Tokens.FindArtifact("Treasure"), 2)) yield return request;
        }

        /// <summary>For Master of Ceremonies.</summary>
        public static IEnumerable<ChoiceRequest> HoldCeremony(EffectContext c)
        {
            var words = new[] { "Money", "Friends", "Secrets" };
            var chosen = new List<(int PlayerId, int Choice)>();
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{c.Source.Name}: what do you and {c.Controller.Name} each get?", new[]
                {
                    new ChoiceOption("Money: a Treasure", value: 0), new ChoiceOption("Friends: a 1/1 Citizen", value: 1), new ChoiceOption("Secrets: a card", value: 2)
                }, c.Source.InstanceId);
                yield return ask;
                chosen.Add((player.PlayerId, ask.Value));
                c.Game.Write($"{player.Name} chooses {words[ask.Value].ToLowerInvariant()}.");
            }
            foreach (var (playerId, choice) in chosen.OrderBy(o => o.Choice))
            {
                foreach (var id in new[] { c.ControllerId, playerId })
                {
                    if (choice == 0) foreach (var request in c.CreateTokens(id, Tokens.FindArtifact("Treasure"), 1)) yield return request;
                    else if (choice == 1) foreach (var request in c.CreateTokens(id, Tokens.Creature("Citizen", 1, 1, new[] { "G", "W" }), 1)) yield return request;
                    else foreach (var request in Draws.Take(c, id, 1)) yield return request;
                }
            }
        }

        /// <summary>For Keen Duelist.</summary>
        public static void Duel(EffectContext c, PlayerSet who)
        {
            var other = who.Find(c).FirstOrDefault();
            if (other == null) return;
            var players = new[] { c.Controller, other };
            var cards = players.Select(p => p.Library.FirstOrDefault()).ToArray();
            for (var i = 0; i < 2; i++) if (cards[i] != null) c.Game.Write($"{players[i].Name} reveals {cards[i].Name}.");
            for (var i = 0; i < 2; i++) if (cards[1 - i]?.ManaValue > 0) c.Game.ChangeLife(players[i].PlayerId, -cards[1 - i].ManaValue);
            c.Game.MoveCards(cards.Where(o => o != null).Select(o => o.InstanceId).ToList(), ZoneType.Hand);
        }

        /// <summary>For Orzhov Advokist.</summary>
        public static IEnumerable<ChoiceRequest> Advocate(EffectContext c)
        {
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                var creatures = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (creatures.Count == 0) continue;
                var question = player == c.Controller ? "which creature gets two +1/+1 counters?" : $"which creature gets two +1/+1 counters? Your creatures then can't attack {c.Controller.Name} until their next turn.";
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: {question}", creatures, "Choose {0}", "No counters");
                yield return ask;
                if (ask.CardId == null) continue;
                c.Game.AddCounters(ask.CardId.Value, CounterType.PlusOnePlusOne, 2);
                var id = player.PlayerId;
                if (player == c.Controller) continue;
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"Creatures {player.Name} controls can't attack you or planeswalkers you control.")
                {
                    Rule = new RuleChange(RuleType.AttackLimit) { Player = Side.You, IncludesPlaneswalkers = true, Cards = new CardFilter($"creatures {player.Name} controls") { Where = (card, _) => card.IsCreature && card.ControllerId == id } }
                }, Duration.UntilYourNextTurn);
            }
        }

        // ---------------------------------------------------------------- Spells

        /// <summary>For Chain of Smog.</summary>
        public static IEnumerable<ChoiceRequest> LetCopy(EffectContext c, PlayerSet who)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: copy this spell? You may choose a new target for the copy.", c.Source.InstanceId, "Copy it", "Don't copy it");
                yield return ask;
                if (!ask.IsYes) continue;
                foreach (var request in c.Game.CopyStackItem(c.Item, player.PlayerId, true)) yield return request;
            }
        }

        /// <summary>For Zada: one copy for each other creature that could be the target.</summary>
        public static IEnumerable<ChoiceRequest> CopyForOthers(EffectContext c)
        {
            var spell = c.Trigger?.Item;
            var index = spell == null ? -1 : spell.Targets.ToList().FindIndex(t => !t.IsNone);
            if (index < 0 || index >= spell.TargetSpecs.Count) yield break;
            var context = new EffectContext(c.State, c.State.GetCard(spell.SourceCardId), c.ControllerId, spell.SourceSnapshot) { AnnouncedX = spell.X };
            var others = c.Controller.Battlefield.Where(o => o.IsCreature && o != c.Source && Targeting.GetError(spell.TargetSpecs[index], GameTarget.Card(o.InstanceId), context) == null).ToList();
            foreach (var other in others)
            {
                foreach (var request in c.Game.CopyStackItem(spell, c.ControllerId, false)) yield return request;
                c.Game.ChangeTarget(c.State.Stack[c.State.Stack.Count - 1], GameTarget.Card(other.InstanceId));
            }
        }

        /// <summary>For Counterbalance and Powerbalance: the top card and the spell that was cast.</summary>
        public static IEnumerable<ChoiceRequest> CompareTop(EffectContext c, bool isCast)
        {
            var (card, spell) = (c.Controller.Library.FirstOrDefault(), c.Trigger?.Item);
            if (card == null || spell == null) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: reveal the top card of your library?", c.Source.InstanceId, "Reveal it", "Don't reveal it");
            yield return ask;
            if (!ask.IsYes) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
            if (card.ManaValue != c.Remember(c.Trigger.Card).ManaValue) yield break;
            if (!isCast)
            {
                if (c.State.Stack.Contains(spell)) c.Game.CounterSpell(spell.SourceCardId);
                yield break;
            }
            foreach (var request in new CastNow(new CardSet("the revealed card", _ => card.Zone == ZoneType.Library ? new[] { card } : Array.Empty<CardInstance>())).Run(c)) yield return request;
        }

        /// <summary>For Repulsive Mutation: what it costs is only known after the counters.</summary>
        public static IEnumerable<ChoiceRequest> CounterUnlessPower(EffectContext c, int target)
        {
            var item = StackTargets.Find(c, target);
            if (item == null) return Enumerable.Empty<ChoiceRequest>();
            var price = Math.Max(0, c.Controller.Battlefield.Where(o => o.IsCreature).Select(o => o.Power).DefaultIfEmpty(0).Max());
            return new UnlessPays(new PlayerSet("its controller", x => new[] { x.State.GetPlayer(item.ControllerId) }), Cost.OfMana($"{{{price}}}"), new Act(x => x.Game.CounterSpell(item.SourceCardId))).Run(c);
        }

        // ---------------------------------------------------------------- Others

        /// <summary>For Reckless Endeavor.</summary>
        public static IEnumerable<ChoiceRequest> Endeavor(EffectContext c)
        {
            foreach (var request in new RollDice(2, 12).Run(c)) yield return request;
            var results = c.DieResults.ToList();
            var (damage, treasures) = (results[0], results[1]);
            if (damage != treasures)
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: which result is the damage to each creature?", c.Source.InstanceId, $"{damage} damage, {treasures} Treasures", $"{treasures} damage, {damage} Treasures");
                yield return ask;
                if (!ask.IsYes) (damage, treasures) = (treasures, damage);
            }
            c.Game.DealDamage(c.Source.InstanceId, c.State.Battlefield.Where(o => o.IsCreature).Select(o => GameTarget.Card(o.InstanceId)).ToList(), damage);
            foreach (var request in c.CreateTokens(c.ControllerId, Tokens.FindArtifact("Treasure"), treasures)) yield return request;
        }

        /// <summary>For Pippin: protection from the card type of the controller's choice.</summary>
        public static IEnumerable<ChoiceRequest> ProtectFromCardType(EffectContext c, CardSet cards, IReadOnlyList<string> types, Func<string, string> findKeyword)
        {
            if (cards.Find(c).Count == 0) yield break;
            var ask = ChooseCreatureType.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, types);
            yield return ask;
            foreach (var request in new GrantKeywordUntilEot(cards, findKeyword(ask.Answer.Label)).Run(c)) yield return request;
        }
    }
}

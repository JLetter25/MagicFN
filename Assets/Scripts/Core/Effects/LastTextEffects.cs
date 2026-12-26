using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the passages in OracleParser.LastTexts.cs do.</summary>
    internal static class LastTextScripts
    {
        private static List<int> Ids(IEnumerable<CardInstance> cards) => cards.Select(o => o.InstanceId).ToList();
        private static CardSet These(IReadOnlyList<CardInstance> cards) => new CardSet("those cards", _ => cards);

        /// <summary>Does something at the beginning of the next end step, with what is known now.</summary>
        private static void AtNextEndStep(EffectContext c, string text, Func<EffectContext, IEnumerable<ChoiceRequest>> what) =>
            new SetUpTrigger(text, new TriggerCondition(TriggerType.EndStep), new Script(what)).Run(c).ToList();

        /// <summary>"Each player secretly chooses a number": the numbers are only told once everybody has chosen.</summary>
        /// <param name="count">How many cards everybody draws who did not choose the lowest number.</param>
        public static IEnumerable<ChoiceRequest> SecretNumbers(EffectContext c, int count)
        {
            // A higher number than everybody's life changes nothing.
            var most = Math.Max(20, c.State.TurnOrderFrom(c.ControllerId).Max(p => p.Life) + 1);
            var chosen = new List<(PlayerState Player, int Number)>();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                var ask = new ChoiceRequest(ChoiceType.X, player.PlayerId, $"{c.Source.Name}: secretly choose a number. Whoever has the highest number is dealt that much damage, and whoever has the lowest gets no new cards.",
                    Enumerable.Range(0, most + 1).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);
                yield return ask;
                if (!ask.WasLeftOpen) chosen.Add((player, ask.Value));
            }
            foreach (var (player, number) in chosen) c.Game.Write($"{player.Name} chose {number}.");
            var (highest, lowest) = (chosen.Max(p => p.Number), chosen.Min(p => p.Number));
            c.Game.DealDamage(c.Source.InstanceId, chosen.Where(p => p.Number == highest).Select(p => GameTarget.Player(p.Player.PlayerId)).ToList(), highest);
            if (c.State.IsMoveOpen) yield return null;
            var others = chosen.Where(p => p.Number != lowest).Select(p => p.Player).ToList();
            foreach (var player in others) foreach (var request in c.Game.DiscardByEffect(player.PlayerId, Ids(player.Hand))) yield return request;
            foreach (var player in others) foreach (var request in Draws.Take(c, player.PlayerId, count)) yield return request;
        }

        /// <summary>"Each player looks at the top five cards of their library and may reveal a land card and/or an instant or sorcery card from among them."</summary>
        public static IEnumerable<ChoiceRequest> EachTakesTwoKinds(EffectContext c, int count, CardFilter one, CardFilter two)
        {
            var results = new List<(List<CardInstance> Seen, List<CardInstance> Taken)>();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                var (seen, taken) = (player.Library.Take(count).ToList(), new List<CardInstance>());
                c.Game.LookAt(player.PlayerId, seen);
                foreach (var kind in new[] { one, two })
                {
                    var options = seen.Where(o => !taken.Contains(o) && kind.Matches(o, c)).ToList();
                    if (options.Count == 0) continue;
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: reveal {kind.Text} and put it into your hand?", options, "Take {0}", "Take none").Showing(seen, o => taken.Contains(o) ? "taken" : null);
                    yield return ask;
                    if (ask.CardId is int id) taken.Add(c.State.GetCard(id));
                }
                results.Add((seen, taken));
            }
            foreach (var (seen, taken) in results)
            {
                if (taken.Count > 0) c.Game.Write($"{string.Join(" and ", taken.Select(o => o.Name))} {(taken.Count > 1 ? "are" : "is")} revealed.");
                c.Game.MoveCards(Ids(taken), ZoneType.Hand);
                CardOrders.PutOnBottomAtRandom(c, seen.Except(taken));
            }
        }

        /// <summary>"That player simultaneously sacrifices the artifact and returns the artifact card to the battlefield."</summary>
        public static IEnumerable<ChoiceRequest> Weld(EffectContext c, int target)
        {
            if (!(c.Targets[target].CardId is int there) || !(c.Targets[target + 1].CardId is int buried)) yield break;
            var (card, back) = (c.State.GetCard(there), c.State.GetCard(buried));
            if (card.Zone != ZoneType.Battlefield || back.Zone != ZoneType.Graveyard || back.OwnerId != card.ControllerId) yield break;
            var player = card.ControllerId;
            c.Game.Sacrifice(new[] { there });
            if (c.State.IsMoveOpen) yield return null;
            foreach (var request in c.Game.PutOntoBattlefield(buried, player, false)) yield return request;
        }

        /// <summary>For Gift of Immortality, once the creature is back: the Aura follows it from the graveyard.</summary>
        public static IEnumerable<ChoiceRequest> ReturnAttachedLater(EffectContext c)
        {
            var (aura, creature) = (c.Source, c.Trigger?.Card);
            if (creature == null || creature.Zone != ZoneType.Battlefield || aura.Zone != ZoneType.Graveyard) yield break;
            var (auraMoves, creatureMoves) = (aura.ZoneChangeCount, creature.ZoneChangeCount);
            AtNextEndStep(c, "Return ~ to the battlefield attached to that creature.", x => aura.ZoneChangeCount != auraMoves || creature.ZoneChangeCount != creatureMoves
                ? Enumerable.Empty<ChoiceRequest>() : SceneScripts.PutAttached(x, new[] { aura }, new CardSet(creature.Name, _ => new[] { creature })));
        }

        /// <summary>"For each nonland card type, you may cast a spell of that type from among the exiled cards without paying its mana cost."</summary>
        public static IEnumerable<ChoiceRequest> CastOneOfEachType(EffectContext c, bool withLand)
        {
            var cards = c.Selected.Select(id => c.State.GetCard(id)).Where(o => o.Zone == ZoneType.Exile).ToList();
            var lands = cards.Where(o => o.Face.HasType("Land")).ToList();
            if (withLand && lands.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: put a land card onto the battlefield?", lands, "Put {0} onto the battlefield", "Put none");
                yield return ask;
                if (ask.CardId is int land) foreach (var request in c.Game.PutOntoBattlefield(land, c.ControllerId, false)) yield return request;
            }
            var limits = new Dictionary<string, PlayLimit>();
            foreach (var card in cards.Where(o => o.Zone == ZoneType.Exile && !lands.Contains(o)))
            {
                // A card with two types can be the spell of either type.
                var types = CardTypes.Where(card.Face.HasType).ToList();
                foreach (var type in types)
                {
                    if (!limits.TryGetValue(type, out var limit)) limits[type] = limit = new PlayLimit { Left = 1 };
                    c.Game.AllowPlaying(new PlayPermission
                    {
                        PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = false, IsFree = true, OnceFrom = c.Source, OnceKey = limit,
                        Name = types.Count > 1 ? $"As your {type.ToLowerInvariant()} spell" : null
                    });
                }
            }
        }

        private static readonly string[] CardTypes = { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Planeswalker", "Sorcery" };

        /// <summary>"You may exile that card. If you do, return each other card exiled with ~ to its owner's graveyard."</summary>
        public static IEnumerable<ChoiceRequest> ImprintAnother(EffectContext c, CardSet what)
        {
            var card = what.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Graveyard);
            if (card == null) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: exile {card.Name}?", card.InstanceId, "Exile it", "Leave it");
            yield return ask;
            if (!ask.IsYes) yield break;
            var others = OracleParser.FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile).ToList();
            c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
            if (card.Zone != ZoneType.Exile) yield break;
            c.Game.LinkExiledCards(c.Item, new[] { card.InstanceId }, false);
            c.Game.MoveCards(Ids(others), ZoneType.Graveyard);
        }

        /// <summary>"Put ~'s counters on that creature and attach an Equipment that was attached to ~ to that creature."</summary>
        public static IEnumerable<ChoiceRequest> HandOver(EffectContext c, CardSet to)
        {
            var (creature, last) = (to.Find(c).FirstOrDefault(), c.Source.LastKnown);
            if (creature == null || last == null) yield break;
            foreach (var counter in last.Counters.Where(o => o.Value > 0).OrderBy(o => o.Key, StringComparer.Ordinal)) c.Game.AddCounters(creature.InstanceId, counter.Key, counter.Value);
            var equipment = last.AttachedIds.Select(id => c.State.GetCard(id)).Where(o => o.Zone == ZoneType.Battlefield && o.Effective.HasType("Equipment") && SceneScripts.CanBeAttached(o, creature, c)).ToList();
            if (equipment.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which Equipment does {creature.Name} get?", equipment, "Attach {0}");
            if (equipment.Count > 1) yield return ask;
            c.Game.Attach(equipment.Count > 1 ? ask.CardId.Value : equipment[0].InstanceId, creature.InstanceId);
        }

        /// <summary>Wand of Wonder. The table is only a number here: how many of the spells can be cast.</summary>
        public static IEnumerable<ChoiceRequest> WandOfWonder(EffectContext c)
        {
            foreach (var request in new RollDice(1, 20).Run(c)) yield return request;
            var count = c.DieResult >= 20 ? 3 : c.DieResult >= 10 ? 2 : 1;
            var spells = new List<CardInstance>();
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var exiled = SingleCards.ExileUntil(c, player, o => IsInstantOrSorcery(o));
                spells.AddRange(exiled.Where(IsInstantOrSorcery));
                c.Game.MoveCards(Ids(exiled.Where(o => !IsInstantOrSorcery(o))), ZoneType.Library);
                c.Game.Shuffle(player.PlayerId);
            }
            var cast = new CastNow(These(spells), new CardFilter("instant or sorcery") { Where = (o, _) => IsInstantOrSorcery(o) }) { Most = count, IsAnyNumber = true };
            foreach (var request in cast.Run(c)) yield return request;
        }

        private static bool IsInstantOrSorcery(CardInstance card) => card.Face.HasType("Instant") || card.Face.HasType("Sorcery");

        /// <summary>Lae'zel's Acrobatics: they come back at the next end step, and with a high roll once before that.</summary>
        public static IEnumerable<ChoiceRequest> Acrobatics(EffectContext c)
        {
            var creatures = c.Controller.Battlefield.Where(o => o.IsCreature && !o.IsToken).ToList();
            c.Game.MoveCards(Ids(creatures), ZoneType.Exile);
            foreach (var request in new RollDice(1, 20).Run(c)) yield return request;
            var exiled = creatures.Where(o => o.Zone == ZoneType.Exile).ToList();
            if (c.DieResult >= 10)
            {
                foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(exiled), o => o.OwnerId, false)) yield return request;
                c.Game.MoveCards(Ids(exiled.Where(o => o.Zone == ZoneType.Battlefield)), ZoneType.Exile);
                exiled.RemoveAll(o => o.Zone != ZoneType.Exile);
            }
            if (exiled.Count == 0) yield break;
            var moves = exiled.Select(o => o.ZoneChangeCount).ToList();
            AtNextEndStep(c, "Return those cards to the battlefield under their owner's control.", x =>
                x.Game.PutOntoBattlefieldTogether(Ids(exiled.Where((o, i) => o.ZoneChangeCount == moves[i])), o => o.OwnerId, false));
        }

        /// <summary>"You may reselect which player or permanent target attacking creature is attacking." Not its controller or what they control.</summary>
        public static IEnumerable<ChoiceRequest> Reselect(EffectContext c, CardSet cards, bool onlyPlayers = false)
        {
            foreach (var card in cards.Find(c).Where(o => c.State.Combat?.Attackers.Any(a => a.CardId == o.InstanceId) == true).ToList())
            {
                var current = card.AttackTarget;
                var options = c.State.TurnOrderFrom(c.ControllerId).Select(p => (p.Name, Target: GameTarget.Player(p.PlayerId)))
                    .Concat(c.State.Battlefield.Where(o => !onlyPlayers && (o.IsPlaneswalker || o.IsBattle)).Select(o => (o.Name, Target: GameTarget.Card(o.InstanceId))))
                    .Where(o => o.Target != current && ActionRules.GetDefendingPlayer(c.State, o.Target) is int defender && defender != card.ControllerId)
                    .Select(o => new ChoiceOption("Attack " + o.Name, o.Target.CardId) { Target = o.Target }).ToList();
                if (options.Count == 0) continue;
                options.Add(new ChoiceOption("Change nothing") { Target = GameTarget.None });
                var ask = new ChoiceRequest(ChoiceType.Target, c.ControllerId, $"{c.Source.Name}: choose what {card.Name} attacks.", options, card.InstanceId);
                yield return ask;
                if (!ask.Answer.Target.IsNone) c.Game.RedirectAttack(card.InstanceId, ask.Answer.Target);
            }
        }

        /// <summary>"You may return it to the battlefield face down under its owner's control. It's a Forest land." It has nothing else.</summary>
        public static IEnumerable<ChoiceRequest> ReturnAsForest(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Graveyard && !o.IsToken).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: return {card.Name} to the battlefield as a face-down Forest?", card.InstanceId);
                yield return ask;
                if (!ask.IsYes) continue;
                foreach (var request in c.Game.PutFaceDownAs(card.InstanceId, card.OwnerId, SpecialFace.FaceDownForest)) yield return request;
            }
        }

        /// <summary>"After this phase, there is an additional combat phase. Only land creatures can attack during that combat phase."</summary>
        public static void AddCombatOnlyFor(EffectContext c, Effect add, CardFilter filter)
        {
            // The new phase comes first, so it has begun once only those are left that were there before.
            int CountCombats() => c.State.ExtraPhases.Count(p => p == TurnStep.BeginningOfCombat);
            var before = CountCombats();
            foreach (var _ in add.Run(c)) { }
            if (CountCombats() == before) return;
            int? combat = null;
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"Only {filter.Text} can attack during that combat phase.")
            {
                Rule = new RuleChange(RuleType.AttackBan)
                {
                    Cards = new CardFilter("others") { Where = (card, x) => !filter.Matches(card, x) },
                    Forbids = (state, attacker, target, defender) =>
                    {
                        if (combat == null && CountCombats() == before) combat = state.CombatsThisTurn;
                        return combat == state.CombatsThisTurn;
                    }
                }
            }, Duration.EndOfTurn);
        }

        /// <summary>"Exile it, then return it to the battlefield (front face up)." It comes back under the control of whoever does this.</summary>
        public static IEnumerable<ChoiceRequest> ReturnItself(EffectContext c)
        {
            c.Game.MoveCard(c.Source.InstanceId, ZoneType.Exile);
            return c.Source.Zone == ZoneType.Exile && !c.Source.IsToken ? c.Game.PutOntoBattlefield(c.Source.InstanceId, c.ControllerId, false) : Array.Empty<ChoiceRequest>();
        }

        /// <summary>Wyll's Reversal: new targets, and with a high result a copy as well.</summary>
        public static IEnumerable<ChoiceRequest> Reversal(EffectContext c, int target)
        {
            if (!(StackTargets.Find(c, target) is StackItem item)) yield break;
            var more = Math.Max(0, c.Controller.Battlefield.Where(o => o.IsCreature).Select(o => o.Power).DefaultIfEmpty(0).Max());
            foreach (var request in new RollDice(1, 20) { Plus = more }.Run(c)) yield return request;
            var result = c.DieResult;
            foreach (var request in c.Game.ChooseNewTargets(item, c.ControllerId)) yield return request;
            if (result < 15) yield break;
            foreach (var request in c.Game.CopyStackItem(item, c.ControllerId, true)) yield return request;
        }
    }
}

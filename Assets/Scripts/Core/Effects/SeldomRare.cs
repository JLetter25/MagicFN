using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"Choose two colors": the ten pairs, such as "White and Blue", which a permanent remembers like a chosen color.</summary>
    internal static class ColorPair
    {
        private const string And = " and ";
        private static readonly string[] Names = { "White", "Blue", "Black", "Red", "Green" };

        public static IReadOnlyList<string> All { get; } = Names.SelectMany((one, i) => Names.Skip(i + 1).Select(two => one + And + two)).ToArray();

        /// <returns>The two colors, or none when it is not such a pair.</returns>
        public static IReadOnlyList<ManaType> Split(string pair) => pair == null || !All.Contains(pair) ? Array.Empty<ManaType>()
            : pair.Split(new[] { And }, StringSplitOptions.None).Select(name => ManaCost.TryParseColor(name, out var color) ? color : ManaType.C).ToArray();
    }

    /// <summary>What the last of the seldom played cards do. See OracleParser.SeldomRare.cs and OracleParser.SeldomRareScenes.cs.</summary>
    internal static class SeldomRare
    {
        private static CardSet These(IReadOnlyList<CardInstance> cards) => new CardSet("those cards", _ => cards);

        /// <summary>For "choose two colors": how many of them the spell of the trigger has, or had when it left the stack.</summary>
        public static int CountChosenColors(EffectContext c) => c.Trigger?.Card is CardInstance spell ? ColorPair.Split(c.ChosenType).Count(c.Remember(spell).Looks.Colors.Contains) : 0;

        /// <summary>The spell of the trigger does not go to a graveyard. Only as it resolves, so not when it is countered.</summary>
        public static void EndDifferently(EffectContext c, SpellEnd end)
        {
            if (!(c.Trigger?.Item is StackItem spell) || spell.Kind != StackItemKind.Spell || !c.State.Stack.Contains(spell)) return;
            (end.OnlyAsItResolves, end.ControllerId, end.Cause) = (true, c.ControllerId, c.Source.Name);
            c.State.GetCard(spell.SourceCardId).Ends.Add(end);
        }

        /// <summary>"That player can't cast spells or activate abilities this turn", and perhaps "plays with their hand revealed".</summary>
        public static void Silence(EffectContext c, PlayerSet who, string text, bool isOpen)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var types = new[] { RuleType.CannotCast, RuleType.CannotActivate, RuleType.HandIsRevealed };
                foreach (var type in types.Take(isOpen ? 3 : 2))
                {
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(type) { Player = Side.Any, OnlyPlayerIds = new[] { player.PlayerId } } }, Duration.EndOfTurn);
                }
            }
        }

        /// <summary>"You may play lands and cast spells from that player's hand this turn." Also cards that come there later.</summary>
        public static void ShareHand(EffectContext c, PlayerSet who, string text)
        {
            foreach (var player in who.Find(c).Where(p => p.PlayerId != c.ControllerId).ToList())
            {
                var rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Hand, ZoneOf = player.PlayerId, OfAnyOwner = true, ForLands = true, ForSpells = true };
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = rule }, Duration.EndOfTurn);
            }
        }

        /// <summary>"It gains this card's other abilities": all that are printed on it, except for the one that says so. Without an end.</summary>
        public static void HandOnAbilities(EffectContext c, CardSet to)
        {
            var others = new CardBehavior();
            others.Include(c.Source.Face.Behavior);
            others.Activated.RemoveAll(a => a.Text == c.Item?.Ability?.Text);
            foreach (var _ in new GainForGood(to, others).Run(c)) { }
        }

        /// <summary>
        /// "For as long as it remains exiled, it has "You may cast this card from exile as long as ..."." The card says that itself, so "you" is
        /// its owner, and it does not end when what exiled it leaves the battlefield.
        /// </summary>
        public static void LetOwnersCast(EffectContext c, CardSet cards, Condition condition)
        {
            foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Exile).ToList())
            {
                var own = new EffectContext(c.State, card, card.OwnerId);
                c.Game.AllowPlaying(new PlayPermission
                {
                    PlayerId = card.OwnerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = false, Duration = Duration.Permanent,
                    IsUsable = condition == null ? null : (Func<bool>)(() => condition.IsMet(own))
                });
            }
        }

        /// <summary>"Lock or unlock a door of target Room you control."</summary>
        public static IEnumerable<ChoiceRequest> TurnKey(EffectContext c, CardSet rooms)
        {
            foreach (var room in rooms.Find(c).Where(r => r.IsRoom).ToList())
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which door do you lock or unlock?",
                    Enumerable.Range(0, 2).OrderBy(i => room.IsUnlocked(i) ? 1 : 0).Select(i => new ChoiceOption((room.IsUnlocked(i) ? "Lock " : "Unlock ") + room.Doors[i].Name, room.InstanceId, i)), room.InstanceId);
                yield return ask;
                if (room.IsUnlocked(ask.Value)) c.Game.LockDoor(room.InstanceId, ask.Value);
                else c.Game.UnlockDoor(room.InstanceId, ask.Value);
            }
        }

        /// <summary>"After this main phase, there is an additional combat phase. Only the chosen creatures can attack during that combat phase."</summary>
        public static void AddCombatForChosen(EffectContext c, Effect add, CardSet chosen)
        {
            var those = chosen.Find(c).Select(o => (o.InstanceId, o.ZoneChangeCount)).ToList();
            LastTextScripts.AddCombatOnlyFor(c, add, new CardFilter("the chosen creatures") { Where = (card, _) => those.Contains((card.InstanceId, card.ZoneChangeCount)) });
        }

        /// <summary>"You may copy it. If you do, those spells gain wither. You may choose new targets for the copy." A copy of the copy does not have it.</summary>
        public static IEnumerable<ChoiceRequest> CopyAndGive(EffectContext c, string keyword, Func<IEnumerable<CardInstance>, CardFilter> only)
        {
            if (!(StackTargets.OfTrigger(c) is StackItem original)) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: copy {original.Name}? Both gain {keyword.ToLowerInvariant()}.", original.SourceCardId, "Copy it", "Don't copy it");
            yield return ask;
            if (!ask.IsYes) yield break;
            var before = c.State.Stack.ToList();
            foreach (var request in new CopyOnStack(_ => original) { MayChooseTargets = true }.Run(c)) yield return request;
            var copies = c.State.Stack.Except(before).ToList();
            if (copies.Count == 0) yield break;
            var those = copies.Append(original).Where(c.State.Stack.Contains).Select(o => c.State.GetCard(o.SourceCardId)).ToList();
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"Those spells have {keyword.ToLowerInvariant()}.")
            {
                Rule = new RuleChange(RuleType.DamageHasKeyword) { Player = Side.Any, Keyword = keyword, Cards = only(those) }
            }, Duration.EndOfTurn);
        }

        /// <summary>"Exile it face down. It becomes foretold." Its owner may cast it on a later turn for a foretell cost of its own, if it has one (702.143d).</summary>
        public static void BecomeForetold(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                c.Game.ExileFaceDown(new[] { card.InstanceId }, card.OwnerId);
                AllowForetoldCard(c, card, card.OwnerId, card.Face.Behavior.ForetellCost);
            }
        }

        public static void AllowForetoldCard(EffectContext c, CardInstance card, int playerId, ManaCost cost)
        {
            if (cost == null || card.Zone != ZoneType.Exile) return;
            c.Game.AllowPlaying(new PlayPermission
            {
                PlayerId = playerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = false, Duration = Duration.Permanent, Name = "Foretell",
                InsteadOfMana = cost, FirstTurn = c.State.TurnNumber + 1
            });
        }

        /// <summary>For Model of Unity: whoever shares a vote with you may scry like you, in turn order.</summary>
        public static IEnumerable<ChoiceRequest> ScryWithAllies(EffectContext c, int count)
        {
            var votes = c.Trigger?.Votes ?? Array.Empty<(int PlayerId, int Choice)>();
            var mine = votes.Where(v => v.PlayerId == c.ControllerId).Select(v => v.Choice).ToList();
            var willing = new List<PlayerState>();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(p => !p.HasLost && (p.PlayerId == c.ControllerId || votes.Any(v => v.PlayerId == p.PlayerId && mine.Contains(v.Choice)))).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: scry {count}?", c.Source.InstanceId, $"Scry {count}", "Don't scry");
                yield return ask;
                if (ask.IsYes) willing.Add(player);
            }
            foreach (var request in new Scry(count) { Who = new PlayerSet("the players who want to", _ => willing) }.Run(c)) yield return request;
        }

        /// <summary>Tokens that were returned count as well, although they are gone at once. A commander that goes to the command zone instead does not.</summary>
        public static IEnumerable<ChoiceRequest> ReturnAndCount(EffectContext c, CardSet cards, Effect then)
        {
            var returned = cards.Find(c).Select(o => (Card: o, Count: o.ZoneChangeCount)).ToList();
            c.Game.MoveCards(returned.Select(o => o.Card.InstanceId).ToList(), ZoneType.Hand);
            if (c.State.IsMoveOpen) yield return null;
            c.ChosenNumber = returned.Count(o => o.Card.ZoneChangeCount != o.Count && (o.Card.IsToken || o.Card.Zone == ZoneType.Hand));
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>The target opponent exiles cards until there is one of a kind, and you may cast it at once.</summary>
        public static IEnumerable<ChoiceRequest> CastFromTheirs(EffectContext c, CardFilter wanted, ManaGift gift)
        {
            var player = PlayerSet.Target().Find(c).FirstOrDefault();
            if (player == null) yield break;
            var found = SingleCards.ExileUntil(c, player, o => wanted.Matches(o, c)).Where(o => wanted.Matches(o, c)).ToList();
            foreach (var request in new CastNow(These(found)) { Gift = gift }.Run(c)) yield return request;
        }

        /// <summary>"You may sacrifice X Foods. When you do, ...": the number is chosen first, and nothing follows when it is 0.</summary>
        public static IEnumerable<ChoiceRequest> SacrificeX(EffectContext c, CardFilter filter, Effect then)
        {
            var possible = c.Controller.Battlefield.Where(o => filter.Matches(o, c) && !o.HasKeyword(Keyword.CannotBeSacrificed)).ToList();
            var chosen = new List<CardInstance>();
            while (chosen.Count < possible.Count)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: sacrifice {Wording.One(filter.Text)}?{(chosen.Count == 0 ? "" : $" ({chosen.Count} so far)")}", possible.Except(chosen), "Sacrifice {0}", chosen.Count == 0 ? "Sacrifice nothing" : "No more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            if (chosen.Count == 0) yield break;
            c.Game.Sacrifice(chosen.Select(o => o.InstanceId).ToList());
            if (c.State.IsMoveOpen) yield return null;
            c.LastAmount = chosen.Count;
            foreach (var request in then.Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- What returns as something else

        /// <summary>"Return it to the battlefield. It's an Aura enchantment with enchant creature you control and ..., and it loses all other abilities."</summary>
        /// <param name="c">For the trigger of the permanent that died.</param>
        /// <param name="enchant">What it can enchant.</param>
        /// <param name="given">The only other abilities that it has.</param>
        public static IEnumerable<ChoiceRequest> ReturnAsAura(EffectContext c, TargetSpec enchant, CardBehavior given)
        {
            if (!(c.Trigger?.Card is CardInstance dead) || dead.IsToken || dead.Zone != ZoneType.Graveyard || dead.ZoneChangeCount != c.Remember(dead).ZoneChangeCount + 1) yield break;
            c.Selected.Clear();
            // It keeps its name, its colors and its supertypes.
            var change = new Modification { ReplacesTypes = true, AddTypes = new[] { "Enchantment", "Aura" }, RemovesAbilities = true, Abilities = given };
            var enter = new MoveToZone(new CardSet(dead.Name, _ => new[] { dead }), ZoneType.Battlefield) { UnderYourControl = true };
            c.Game.EntersEnchanting = enchant;
            try
            {
                foreach (var request in EnterAs.Create(enter, new ChangeUntilEot(CardSet.Selected, _ => change) { Duration = Duration.Permanent }).Run(c)) yield return request;
            }
            finally
            {
                c.Game.EntersEnchanting = null;
            }
        }

        /// <summary>"Turn this creature face up. If you can't, exile it, then you may cast the exiled card without paying its mana cost."</summary>
        public static IEnumerable<ChoiceRequest> TurnUpOrCast(EffectContext c)
        {
            var card = c.Source;
            if (!c.IsSourceStillThere || card.Zone != ZoneType.Battlefield) yield break;
            // What is face up already cannot be turned face up either.
            var isTurned = card.IsFaceDown;
            foreach (var request in c.Game.TurnFaceUp(card.InstanceId)) yield return request;
            if (isTurned && !card.IsFaceDown) yield break;
            c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
            if (card.IsToken || card.Zone != ZoneType.Exile) yield break;
            foreach (var request in new CastNow(new CardSet(card.Name, _ => new[] { card })) { IsFree = true }.Run(c)) yield return request;
        }
    }
}

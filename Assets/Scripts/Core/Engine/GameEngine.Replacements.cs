using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // What effects make of an event that is about to happen (614 to 616): numbers, and what is destroyed instead of a permanent.
    // Where cards go instead of a graveyard is in GameEngine.Moves.cs, and damage in GameEngine.Effects.cs.
    public sealed partial class GameEngine
    {
        /// <param name="type">What is about to happen.</param>
        /// <param name="playerId">Who it happens to.</param>
        /// <param name="card">The card it happens to, if any.</param>
        /// <param name="except">Permanents whose abilities do not count, or null.</param>
        private IEnumerable<ActiveStatic> FindReplacers(ReplacementType type, int playerId, CardInstance card, IReadOnlyCollection<CardInstance> except = null) => FindReplacers(State, type, playerId, card, except);

        private static IEnumerable<ActiveStatic> FindReplacers(GameState state, ReplacementType type, int playerId, CardInstance card, IReadOnlyCollection<CardInstance> except) =>
            // As a permanent enters, its own effect counts only if it is about nothing but that permanent (614.12).
            state.FindStatics(s => s.Replacement?.Type == type).Where(s => except?.Contains(s.Source) != true || (s.Source == card && s.Ability.Replacement.Cards?.IsItself == true)).Where(s =>
            {
                var replacement = s.Ability.Replacement;
                if (replacement.OnlyPlayers || (replacement.IsOnlyForEnchanted && s.Source.AttachedToPlayerId != playerId)) return false;
                if (replacement.Player != Side.Any && (playerId == s.ControllerId) != (replacement.Player == Side.You)) return false;
                return replacement.Cards == null || (card != null && replacement.Cards.Matches(card, new EffectContext(state, s.Source, s.ControllerId)));
            });

        private IEnumerable<ReplacementEffect> FindReplacements(ReplacementType type, int playerId, CardInstance card, IReadOnlyCollection<CardInstance> except = null) =>
            FindReplacers(type, playerId, card, except).Select(s => s.Ability.Replacement);

        // ---------------------------------------------------------------- Numbers

        /// <summary>For "twice that many", "that many plus one" and "half that many" of anything but counters.</summary>
        /// <param name="type">What is about to happen.</param>
        /// <param name="playerId">Who it happens to.</param>
        /// <param name="amount">How much of it.</param>
        /// <param name="wantsFew">The player wants as little as possible of it.</param>
        private int ReplaceAmount(ReplacementType type, int playerId, int amount, bool wantsFew = false) => ChangeNumber(amount, FindReplacements(type, playerId, null), wantsFew);

        /// <summary>The number of counters that a permanent gets. Who puts them there can be another player than the one who controls it.</summary>
        private int CountCounters(CardInstance card, string type, int amount, int doneBy, IReadOnlyCollection<CardInstance> except = null, bool isByEffect = true) => CountCounters(State, card, type, amount, doneBy, except, isByEffect);

        /// <summary>How many counters there would be if an effect put some on a permanent now.</summary>
        internal static int CountNewCounters(GameState state, CardInstance card, string type, int amount, int doneBy) => CannotGetCounters(state, card, type) ? 0 : CountCounters(state, card, type, amount, doneBy, null, true);

        private static int CountCounters(GameState state, CardInstance card, string type, int amount, int doneBy, IReadOnlyCollection<CardInstance> except, bool isByEffect)
        {
            IEnumerable<ReplacementEffect> Find(int playerId, bool isAboutWhoPuts) => FindReplacers(state, ReplacementType.PlaceCounters, playerId, card, except).Select(s => s.Ability.Replacement).Where(r => r.IsAboutWhoPuts == isAboutWhoPuts);
            return ChangeNumber(amount, Find(card.ControllerId, false).Concat(Find(doneBy, true)).Where(r => (isByEffect || !r.OnlyByEffects) && (r.CounterType == null || r.CounterType == type)), IsUnwanted(card, type));
        }

        /// <summary>For "You can't get rad counters". Then nobody can pay with them either (118.3).</summary>
        internal static bool CannotGetCounters(GameState state, PlayerState player, string type) =>
            state.FindRules(RuleType.CannotGetCounters, player).Any(r => r.Ability.Rule.Cards == null && (r.Ability.Rule.CounterType == null || r.Ability.Rule.CounterType == type));

        /// <summary>The number of counters that a player gets.</summary>
        private int CountCounters(PlayerState player, string type, int amount)
        {
            if (CannotGetCounters(State, player, type)) return 0;
            // The same as for counters on permanents, but only for abilities that say "or player".
            var changes = State.FindStatics(s => s.Replacement?.IncludesPlayers == true).Where(s =>
            {
                var replacement = s.Ability.Replacement;
                var playerId = replacement.IsAboutWhoPuts ? ActingPlayerId : player.PlayerId;
                return (replacement.Player == Side.You) == (s.ControllerId == playerId) && (replacement.Cards == null || s.ControllerId == player.PlayerId);
            }).Select(s => s.Ability.Replacement);
            if (type == CounterType.Energy) changes = changes.Concat(FindReplacements(ReplacementType.GetEnergy, player.PlayerId, null));
            return ChangeNumber(amount, changes, type == "poison" || type == CounterType.Rad);
        }

        /// <summary>Whether the player who controls a permanent wants as few of these counters on it as possible.</summary>
        private static bool IsUnwanted(CardInstance card, string counterType)
        {
            if (counterType.StartsWith("-", StringComparison.Ordinal)) return true;
            if (counterType == CounterType.Defense) return card.ProtectorId != card.ControllerId;
            // It becomes a creature when the last one is gone.
            if (counterType == CounterType.Time) return CastingOption.Includes(card.CastingOption, "Impending");
            return CounterType.Unwanted.Contains(counterType);
        }

        /// <summary>
        /// Whoever is affected chooses the order of these effects (616.1). That is not asked, because all that matters is the number in the end,
        /// and this is the highest or the lowest one that is possible.
        /// </summary>
        private static int ChangeNumber(int amount, IEnumerable<ReplacementEffect> effects, bool wantsFew)
        {
            if (amount <= 0) return amount;
            var kinds = effects.GroupBy(e => (e.Times, e.Plus, e.IsHalved)).Select(g => (Effect: g.First(), Count: g.Count())).ToList();
            if (kinds.Count == 0) return amount;
            // With so many that all orders would take too long, halving comes first and adding before multiplying, or the other way around.
            if (kinds.Aggregate(1L, (all, k) => Math.Min(Numbers.Highest, all * (k.Count + 1))) > 10_000)
            {
                var order = kinds.OrderBy(k => k.Effect.IsHalved ? 0 : k.Effect.Times).SelectMany(k => Enumerable.Repeat(k.Effect, k.Count));
                return (wantsFew ? order.Reverse() : order).Aggregate(amount, Change);
            }
            // The best result once some of each kind have been applied, whichever ones those are. The index has one digit for each kind.
            var steps = new int[kinds.Count];
            var size = 1;
            for (var i = 0; i < kinds.Count; i++) (steps[i], size) = (size, size * (kinds[i].Count + 1));
            var best = new int[size];
            best[0] = amount;
            for (var index = 1; index < size; index++)
            {
                var results = Enumerable.Range(0, kinds.Count).Where(k => index / steps[k] % (kinds[k].Count + 1) > 0).Select(k => Change(best[index - steps[k]], kinds[k].Effect));
                best[index] = wantsFew ? results.Min() : results.Max();
            }
            return best[size - 1];
        }

        /// <summary>"One or more": of nothing there is no more than nothing.</summary>
        private static int Change(int amount, ReplacementEffect effect) => amount <= 0 ? 0 : effect.IsHalved ? amount / 2 : Numbers.Limit((long)amount * effect.Times + effect.Plus);

        // ---------------------------------------------------------------- Destroying

        private void DestroyCards(IReadOnlyList<CardInstance> cards, bool canRegenerate = true) => Begin(new Destruction(cards, canRegenerate));

        private static bool CanBeDestroyed(CardInstance card) => card.Zone == ZoneType.Battlefield && !card.HasLeftGame && !card.HasKeyword(Keyword.Indestructible);

        private HeldQuestion FindQuestion(Destruction destruction) => AskWhatSaves(destruction.FindCards().Where(CanBeDestroyed).ToList(), destruction.Chosen, destruction.CanRegenerate, isByEffect: true);

        private void Finish(Destruction destruction)
        {
            var destroyed = destruction.FindCards().Where(CanBeDestroyed).ToList();
            foreach (var (card, substitute) in FindSaved(destroyed, destruction.Chosen, destruction.CanRegenerate, isByEffect: true))
            {
                destroyed.Remove(card);
                Save(card, substitute, destruction.Moment);
            }
            foreach (var card in destroyed) WriteLog($"{card.Name} is destroyed.");
            foreach (var card in destroyed) Trigger(new TriggerEvent(TriggerType.IsDestroyed) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = card.ControllerId, DoneBy = State.Resolving?.ControllerId, Moment = destruction.Moment });
            MoveTogether(destroyed, ZoneType.Graveyard, moment: destruction.Moment, cause: MoveCause.Destroyed);
        }

        /// <summary>What can be lost instead of a permanent. Two Auras with the same name are as good as each other.</summary>
        private List<Substitute> FindSubstitutes(CardInstance card, bool canRegenerate, bool isByEffect)
        {
            var found = new List<Substitute>();
            if (canRegenerate && card.RegenerationShields > 0) found.Add(Substitute.Regeneration);
            if (isByEffect && card.GetCounters(CounterType.Shield) > 0) found.Add(Substitute.ShieldCounter);
            found.AddRange(State.Battlefield.Where(c => c.AttachedToId == card.InstanceId && c.HasKeyword(Keyword.UmbraArmor)).GroupBy(c => (c.Name, c.ControllerId)).Select(g => new Substitute(g.First())));
            found.AddRange(FindReplacers(ReplacementType.LosesCountersInstead, card.ControllerId, card).GroupBy(s => s.Ability.Replacement.CounterType).Select(g => new Substitute(g.First(), g.Key)));
            return found;
        }

        /// <summary>With more than one, the player who controls the permanent chooses (616.1).</summary>
        /// <param name="cards">What would be destroyed at the same moment.</param>
        /// <param name="chosen">What has been decided so far. The answer is added to it.</param>
        /// <param name="canRegenerate">False for "it can't be regenerated".</param>
        /// <param name="isByEffect">False for lethal damage, against which shield counters do not help.</param>
        /// <returns>Null when everything is decided.</returns>
        private HeldQuestion AskWhatSaves(IReadOnlyList<CardInstance> cards, IDictionary<CardInstance, Substitute> chosen, bool canRegenerate, bool isByEffect)
        {
            var open = cards.Where(c => !chosen.ContainsKey(c)).Select(c => (Card: c, Substitutes: FindSubstitutes(c, canRegenerate, isByEffect))).Where(c => c.Substitutes.Count > 1).ToList();
            if (open.Count == 0) return null;
            var player = State.TurnOrderFrom(State.ActivePlayerId).First(p => open.Any(c => c.Card.ControllerId == p.PlayerId));
            var (card, substitutes) = open.First(c => c.Card.ControllerId == player.PlayerId);
            // An Aura of somebody else can have the same name.
            string Describe(Substitute s) => s == Substitute.Regeneration ? "Regenerate it. It becomes tapped and leaves combat" : s == Substitute.ShieldCounter ? "Remove a shield counter from it"
                : s.Counters != null ? $"{s.Source.Source.Name}: remove all {s.Counters} counters from it"
                : $"Destroy {(s.Umbra.ControllerId == player.PlayerId ? s.Umbra.Name : $"{State.GetPlayer(s.Umbra.ControllerId).Name}'s {s.Umbra.Name}")} instead";
            return new HeldQuestion(ChoiceType.InsteadOfDestruction, player, $"{card.Name} would be destroyed. What happens instead?", substitutes.Select((s, i) => new ChoiceOption(Describe(s), value: i)),
                answer => chosen[card] = substitutes[answer.Value], card.InstanceId);
        }

        private List<(CardInstance Card, Substitute Substitute)> FindSaved(IEnumerable<CardInstance> cards, IDictionary<CardInstance, Substitute> chosen, bool canRegenerate, bool isByEffect) =>
            cards.Select(c => (Card: c, Substitute: chosen.TryGetValue(c, out var wanted) ? wanted : FindSubstitutes(c, canRegenerate, isByEffect).FirstOrDefault())).Where(c => c.Substitute != null).ToList();

        /// <summary>Gives up something else, so that the permanent stays.</summary>
        private void Save(CardInstance card, Substitute substitute, object moment)
        {
            if (substitute == Substitute.ShieldCounter)
            {
                UseShieldCounter(card);
                return;
            }
            WriteLog(substitute == Substitute.Regeneration ? $"{card.Name} regenerates." : substitute.Counters != null ? $"{substitute.Source.Source.Name} saves {card.Name}, which loses all {substitute.Counters} counters."
                : $"{substitute.Umbra.Name} protects {card.Name}.");
            card.DamageMarked = 0;
            card.HasDeathtouchDamage = false;
            if (substitute.Counters != null)
            {
                ChangeCounters(card, substitute.Counters, -card.GetCounters(substitute.Counters));
                State.Touch();
                return;
            }
            if (substitute != Substitute.Regeneration)
            {
                Begin(new Destruction(new[] { substitute.Umbra }, true, moment));
                return;
            }
            card.RegenerationShields--;
            State.Combat?.Remove(card.InstanceId);
            DoAs(card.ControllerId, () => SetTapped(card, true));
            State.Touch();
        }

        private void UseShieldCounter(CardInstance card)
        {
            WriteLog($"{card.Name} loses a shield counter instead.");
            ChangeCounters(card, CounterType.Shield, -1);
        }
    }
}

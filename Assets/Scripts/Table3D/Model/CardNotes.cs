using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>Short words for what a permanent is doing, because its card alone does not show that.</summary>
    /// <remarks>The viewer is called "you".</remarks>
    internal static class CardNotes
    {
        /// <summary>
        /// The numbers of a permanent as they count now. Damage is taken off the toughness until the turn ends, because a creature with
        /// 4 toughness and 1 damage dies from 3 more.
        /// </summary>
        public static string GetStats(CardInstance card)
        {
            if (card.IsCreature) return $"{card.Power}/{card.ToughnessLeft}";
            if (card.Zone != ZoneType.Battlefield) return "";
            return card.IsPlaneswalker ? card.Loyalty.ToString() : card.IsBattle ? card.Defense.ToString() : "";
        }

        /// <summary>A damaged creature counts as weaker, whatever makes it stronger.</summary>
        public static int GetStatsTrend(CardInstance card) => card.Zone == ZoneType.Battlefield && card.IsCreature && card.DamageMarked > 0 ? -1 : CardReasons.GetStatsTrend(card);

        /// <summary>Whether a note is about a fight, which is over for whoever is out of the game.</summary>
        public static bool IsAboutCombat(string note) => new[] { "attacks ", "in a band ", "blocks ", "next damage " }.Any(n => note.StartsWith(n, System.StringComparison.Ordinal));

        public static IReadOnlyList<string> Get(GameState state, CardInstance card, int viewerId)
        {
            var notes = new List<string>();
            if (card.IsHidden || (card.IsFaceDown && card.IsKnownTo(viewerId))) notes.Add(state.IsGameOver ? "face down" : "face down for others");
            if (card.Zone == ZoneType.Exile) AddCounters(notes, card); // Such as the time counters of a suspended card.
            if (card.Zone == ZoneType.Exile && card.FindHaunted() is CardInstance haunted) notes.Add($"haunts {haunted.Name}");
            if (card.Zone != ZoneType.Battlefield) return notes;

            var attack = state.Combat?.Attackers.FirstOrDefault(a => a.CardId == card.InstanceId);
            if (attack != null) notes.Add($"attacks {NameOf(state, attack.Target, viewerId)}");
            var band = attack == null ? null : state.Combat.FindBand(attack);
            if (band?.Count > 0) notes.Add($"in a band with {string.Join(" and ", band.Select(a => state.GetCard(a.CardId).Name))}");
            var blocked = state.Combat?.FindBlockedBy(card.InstanceId).Select(a => state.GetCard(a.CardId).Name).ToList();
            if (blocked?.Count > 0) notes.Add($"blocks {string.Join(" and ", blocked)}");
            if (state.FindNextDamage(card) is int times) notes.Add($"next damage {(times == 0 ? "prevented" : times == 2 ? "doubled" : times == 3 ? "tripled" : "x" + times)}");
            if (card.ChosenType != null) notes.Add($"chose {card.ChosenType}");
            if (card.NotedWords.Count > 0) notes.Add($"{(card.HasNotedTypes ? "noted" : "already chose")} {string.Join(", ", card.NotedWords)}");
            if (card.ChosenPlayerId is int chosen) notes.Add($"chose {state.GetPlayer(chosen).Name}");
            if (card.FindPartner() is CardInstance partner) notes.Add($"paired with {partner.Name}");
            var haunts = state.Cards.Where(c => c.Zone == ZoneType.Exile && c.FindHaunted() == card).Select(c => c.Name).ToList();
            if (haunts.Count > 0) notes.Add($"haunted by {string.Join(" and ", haunts)}");
            if (card.MeldedAs != null) notes.Add($"melded from {string.Join(" and ", new[] { card }.Concat(card.MergedCards).Select(c => c.GetFace(0).Name))}");
            else if (card.MergedCards.Count > 0 && !card.IsFaceDown)
            {
                notes.Add($"merged with {string.Join(" and ", new[] { card }.Concat(card.MergedCards).Where(c => c != card.TopPart).Select(c => c.GetFace(0).Name))}");
            }
            AddExiled(notes, card, viewerId);
            if (card.Sector != null) notes.Add($"{card.Sector} sector");
            if (card.IsSuspected) notes.Add("suspected");
            if (card.IsSolved) notes.Add("solved");
            if (card.DamageMarked > 0 && !card.IsCreature) notes.Add($"{card.DamageMarked} damage");
            AddCounters(notes, card);
            if (card.IsPrepared) notes.Add("prepared");
            if (card.IsSaddled) notes.Add("saddled");
            if (card.IsMonstrous) notes.Add("monstrous");
            if (card.IsHarnessed) notes.Add("harnessed");
            if (state.GetPlayer(card.ControllerId).RingBearer == card) notes.Add("carries the Ring");
            if (card.AttachedToPlayerId is int enchanted) notes.Add($"on {state.GetPlayer(enchanted).Name}");
            if (card.AttachedToId is int host)
            {
                notes.Add($"on {state.GetCard(host).Name}");
                // It lies next to that card, and so on the side of another player.
                if (state.GetCard(host).ControllerId != card.ControllerId) notes.Add(card.ControllerId == viewerId ? "yours" : $"from {state.GetPlayer(card.ControllerId).Name}");
            }
            if (card.IsCreature && card.SummoningSickness && !card.HasKeyword(Keyword.Haste)) notes.Add("summoning sick");
            if (card.IsToken) notes.Add("token");
            if (card.ProtectorId is int protector) notes.Add($"protected by {state.GetPlayer(protector).Name}");
            if (card.ControllerId != card.OwnerId) notes.Add($"owned by {state.GetPlayer(card.OwnerId).Name}");
            return notes;
        }

        /// <summary>What a permanent has exiled, if that still matters: it gives those cards back, or its text is about them. The newest come first.</summary>
        private static void AddExiled(List<string> notes, CardInstance card, int viewerId)
        {
            var text = card.Face.OracleText ?? "";
            var exiled = card.FindExiled(onlyWhatReturns: !text.Contains("exiled with") && !text.Contains("exiled card")).Reverse().ToList();
            var known = exiled.Where(c => c.IsHidden && c.IsKnownTo(viewerId)).ToList();
            var secrets = exiled.Count(c => !c.IsKnownTo(viewerId));
            if (exiled.Any(c => !c.IsHidden)) notes.Add($"exiled {TableStory.Join(exiled.Where(c => !c.IsHidden).Select(c => c.Name))}");
            if (known.Count > 0) notes.Add($"hides {TableStory.Join(known.Select(c => c.Name))}");
            if (secrets > 0) notes.Add(secrets == 1 ? $"hides {(known.Count > 0 ? "one more card" : "a card")}" : $"hides {secrets} {(known.Count > 0 ? "more " : "")}cards");
        }

        private static void AddCounters(List<string> notes, CardInstance card) =>
            notes.AddRange(card.Counters.Where(c => c.Value > 0 && c.Key != CounterType.Loyalty && c.Key != CounterType.Defense).Select(c => $"{c.Value} {c.Key}"));

        public static string NameOf(GameState state, GameTarget target, int viewerId) =>
            target.PlayerId is int player ? player == viewerId ? "you" : state.GetPlayer(player).Name : state.NameOf(target);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What melding and crafting do.</summary>
    internal static class MeldScripts
    {
        /// <summary>The permanents that could be melded with the source now. None when the source is not there itself any more.</summary>
        public static IReadOnlyList<CardInstance> FindPartners(EffectContext c, MeldPair pair, bool onlyAttacking)
        {
            bool IsAttacking(CardInstance card) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId) == true;
            bool IsReady(CardInstance card) => card.Zone == ZoneType.Battlefield && card.ControllerId == c.ControllerId && card.OwnerId == c.ControllerId && (!onlyAttacking || IsAttacking(card));
            var source = c.Source;
            if (!IsReady(source) || (c.Item?.SourceSnapshot != null && c.Item.SourceSnapshot.ZoneChangeCount != source.ZoneChangeCount)) return Array.Empty<CardInstance>();
            return c.State.Battlefield.Where(o => o != source && IsReady(o) && o.Name.Replace('’', '\'') == pair.Partner && o.Effective.HasType(pair.PartnerType)).ToList();
        }

        public static IEnumerable<ChoiceRequest> Meld(EffectContext c, MeldPair pair, bool isAttacking)
        {
            c.Selected.Clear();
            var partners = FindPartners(c, pair, isAttacking);
            if (partners.Count == 0) yield break;
            var partner = partners[0];
            if (partners.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{pair.Name}: choose what it melds with.", partners, "Meld with {0}");
                yield return ask;
                partner = c.State.GetCard(ask.CardId.Value);
            }
            foreach (var request in c.Game.Meld(c.Source.InstanceId, partner.InstanceId, c.ControllerId, isAttacking)) yield return request;
            if (c.Source.Zone == ZoneType.Battlefield && c.Source.MeldedAs != null) c.Selected.Add(c.Source.InstanceId);
        }

        /// <summary>The card comes back with its other side up. What was exiled for it stays linked to the new permanent (702.167c).</summary>
        public static IEnumerable<ChoiceRequest> ReturnCrafted(EffectContext c)
        {
            var (card, before) = (c.Source, c.Item?.SourceSnapshot);
            if (before == null || card.IsToken || card.Zone != ZoneType.Exile || card.ZoneChangeCount != before.ZoneChangeCount + 1 || card.Definition.CardFaces.Length < 2) yield break;
            // It is a new object once it is there, and has to know them while it enters.
            foreach (var paid in c.Paid.Where(p => p.Card.CardId != card.InstanceId))
            {
                if (c.State.TryGetCard(paid.Card.CardId, out var used) && !used.IsToken && used.Zone == ZoneType.Exile && used.ZoneChangeCount == paid.Card.ZoneChangeCount + 1)
                {
                    c.State.LinkedExiles.Add(new LinkedExile(card.InstanceId, card.ZoneChangeCount + 1, used));
                }
            }
            foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false, faceIndex: 1)) yield return request;
        }

        /// <summary>Those of the wanted keywords that a card has, with what follows them: "Protection from red".</summary>
        public static IEnumerable<string> FindKeywords(CardInstance card, IReadOnlyList<string> names)
        {
            var all = card.Zone == ZoneType.Battlefield ? card.Effective.Keywords : card.Face.Behavior.Keywords;
            return all.Where(k => names.Any(n => Keyword.Is(k, n) || k.StartsWith(n + " from ", StringComparison.OrdinalIgnoreCase)));
        }
    }
}

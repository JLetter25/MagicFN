using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Bands of attackers (702.22), and what blocks, becomes blocked or becomes unblocked without being declared (509.1h).
    public sealed partial class GameEngine
    {
        /// <summary>
        /// The attacking player says which creatures attack together as a band (508.1e). Whoever has banding is asked about once, so a creature that
        /// attacks on its own there is not offered again for the band of another.
        /// </summary>
        private IEnumerable<ChoiceRequest> FormBands(PlayerState player, IReadOnlyList<AttackingCreature> attackers)
        {
            var open = attackers.ToList();
            foreach (var first in attackers.Where(IsForBands).ToList())
            {
                if (!open.Remove(first)) continue; // It has joined a band already.
                var band = new List<AttackingCreature> { first };
                for (var partners = Banding.FindPartners(State, band, open); partners.Count > 0; partners = Banding.FindPartners(State, band, open))
                {
                    var isNew = band.Count == 1;
                    var options = partners.Select(p => new ChoiceOption(State.GetCard(p.CardId).Name, p.CardId)).Append(new ChoiceOption(isNew ? "Nobody" : "No more"));
                    var ask = new ChoiceRequest(ChoiceType.Band, player.PlayerId, $"Who {(isNew ? "" : "else ")}attacks in a band with {NameAll(band)}?", options, first.CardId);
                    yield return ask;
                    if (ask.CardId == null) break;
                    band.Add(partners.First(p => p.CardId == ask.CardId));
                    open.Remove(band.Last());
                }
                if (band.Count == 1) continue;
                foreach (var attack in band) attack.Band = first.CardId;
                WriteLog($"{NameAll(band)} attack in a band.");
            }
            State.Touch();
        }

        private bool CanFormBands(IReadOnlyList<AttackingCreature> attackers) => attackers.Any(a => IsForBands(a) && Banding.FindPartners(State, new[] { a }, attackers).Count > 0);

        /// <summary>Whether a band can begin with this attacker.</summary>
        private bool IsForBands(AttackingCreature attack) => Banding.CanBeBand(new[] { State.GetCard(attack.CardId) });

        private string NameAll(IEnumerable<AttackingCreature> attackers) => string.Join(" and ", attackers.Select(a => State.GetCard(a.CardId).Name));

        /// <summary>A creature blocks an attacker, and with it the rest of its band (702.22h).</summary>
        /// <returns>All that it did not block before.</returns>
        private List<BlockDeclaration> AddBlocks(int blockerId, AttackingCreature attack)
        {
            var isNew = WithBand(attack).Where(a => !a.BlockerIds.Contains(blockerId)).ToList();
            foreach (var one in isNew) State.Combat.AddBlock(one, blockerId);
            State.Touch();
            return isNew.Select(a => new BlockDeclaration(blockerId, a.CardId)).ToList();
        }

        private IEnumerable<AttackingCreature> WithBand(AttackingCreature attack) => new[] { attack }.Concat(State.Combat.FindBand(attack));

        // It is blocking, but it never "blocked", so only what is about the attacker triggers (509.3a, 509.3c, 509.3d).
        void IGameEffects.PutIntoBlock(int cardId, int attackerId) => BlockByEffect(cardId, new[] { attackerId }, countsAsBlocking: false);

        void IGameEffects.LetBlock(int cardId, IReadOnlyList<int> attackerIds) => BlockByEffect(cardId, attackerIds, countsAsBlocking: true);

        private void BlockByEffect(int cardId, IReadOnlyList<int> attackerIds, bool countsAsBlocking)
        {
            var card = State.GetCard(cardId);
            if (State.Combat == null || card.Zone != ZoneType.Battlefield || !card.IsCreature || card.IsBattle) return;
            // Whoever attacks nobody any more can still be blocked (506.4c), but not by a creature that enters blocking (506.3e).
            var attacks = State.Combat.Attackers.Where(a => attackerIds.Contains(a.CardId) && a.DefendingPlayerId == card.ControllerId && (countsAsBlocking || !a.HasLostTarget) && !a.BlockerIds.Contains(cardId)).ToList();
            if (attacks.Count == 0) return;
            var (wasBlocking, unblocked) = (State.Combat.IsBlocking(cardId), new HashSet<int>(State.Combat.Attackers.Where(a => !a.IsBlocked).Select(a => a.CardId)));
            var blocks = attacks.SelectMany(a => AddBlocks(cardId, a)).ToList();
            WriteLog($"{card.Name} blocks {string.Join(" and ", blocks.Select(b => State.GetCard(b.AttackerId).Name))}.");
            if (countsAsBlocking && !wasBlocking) Trigger(new TriggerEvent(TriggerType.Blocks) { Card = card, PlayerId = card.ControllerId });
            TriggerBlocks(card.ControllerId, blocks, blocks.Select(b => b.AttackerId).Where(unblocked.Contains), blocks, isEntering: !countsAsBlocking);
        }

        /// <summary>What triggers once for each blocker of an attacker, and what triggers once for each attacker that was not blocked before.</summary>
        private void TriggerBlocks(int playerId, IEnumerable<BlockDeclaration> blocks, IEnumerable<int> becameBlocked, object moment, bool isEntering = false)
        {
            foreach (var block in blocks)
            {
                var (attacker, blocker) = (State.GetCard(block.AttackerId), State.GetCard(block.BlockerId));
                Trigger(new TriggerEvent(TriggerType.IsBlockedBy) { Card = attacker, Source = blocker, PlayerId = playerId });
                if (!isEntering) Trigger(new TriggerEvent(TriggerType.BlocksCreature) { Card = blocker, Source = attacker, PlayerId = playerId });
            }
            foreach (var attacker in becameBlocked.Distinct().Select(State.GetCard))
            {
                Trigger(new TriggerEvent(TriggerType.BecomesBlocked) { Card = attacker, PlayerId = playerId, Moment = moment });
            }
        }

        void IGameEffects.BecomeBlocked(IReadOnlyList<int> attackerIds)
        {
            var open = State.Combat?.Attackers.Where(a => attackerIds.Contains(a.CardId)).SelectMany(WithBand).Distinct().Where(a => !a.IsBlocked).ToList();
            if (open == null || open.Count == 0) return;
            foreach (var attack in open) attack.BlockByEffect();
            State.Touch();
            WriteLog($"{NameAll(open)} {(open.Count == 1 ? "becomes" : "become")} blocked.");
            foreach (var attack in open) Trigger(new TriggerEvent(TriggerType.BecomesBlocked) { Card = State.GetCard(attack.CardId), PlayerId = attack.DefendingPlayerId, Moment = open });
        }

        void IGameEffects.StopBlocking(int cardId, int attackerId)
        {
            var attack = State.Combat?.Attackers.FirstOrDefault(a => a.CardId == attackerId);
            if (attack == null) return;
            foreach (var one in WithBand(attack)) one.RemoveBlocker(cardId);
            State.Touch();
        }

        // "Whenever this creature attacks and isn't blocked" does not trigger any more (509.3g).
        void IGameEffects.BecomeUnblocked(IReadOnlyList<int> attackerIds)
        {
            var blocked = State.Combat?.Attackers.Where(a => attackerIds.Contains(a.CardId) && a.IsBlocked).ToList();
            if (blocked == null || blocked.Count == 0) return;
            foreach (var attack in blocked) attack.Unblock();
            State.Touch();
            WriteLog($"{NameAll(blocked)} {(blocked.Count == 1 ? "becomes" : "become")} unblocked.");
        }
    }
}

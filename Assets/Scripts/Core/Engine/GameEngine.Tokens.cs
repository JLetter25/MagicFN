using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Creating tokens (111 and 701.7).
    public sealed partial class GameEngine
    {
        /// <summary>Tokens of one kind that a player is about to create.</summary>
        private sealed class NewTokens
        {
            public NewTokens(CardDefinition definition, CardCharacteristics face, int count, bool isTapped, CardSnapshot original = null)
            {
                Definition = definition;
                Face = face;
                Count = count;
                IsTapped = isTapped;
                Original = original;
            }

            /// <summary>What they are, or the card that they are a copy of.</summary>
            public CardDefinition Definition { get; }
            public CardCharacteristics Face { get; }
            public int Count { get; set; }
            public bool IsTapped { get; }

            /// <summary>What they are a copy of, or null.</summary>
            public CardSnapshot Original { get; }

            /// <summary>Two Treasures are the same, but not a Golem with flying and a Golem with trample.</summary>
            public bool IsSameAs(NewTokens other) => Original == null && other.Original == null && IsTapped == other.IsTapped && Definition.Name == other.Definition.Name && Definition.TypeLine == other.Definition.TypeLine &&
                Definition.OracleText == other.Definition.OracleText && Definition.Power == other.Definition.Power && Definition.Toughness == other.Definition.Toughness && Definition.Colors.SequenceEqual(other.Definition.Colors);
        }

        private static NewTokens ToTokens(CardDefinition token, int count, bool isTapped) => new NewTokens(token, CardCharacteristics.Of(token, 0), count, isTapped);

        private IReadOnlyList<CardInstance> CreateTokens(IEnumerable<(int PlayerId, CardDefinition Token, int Count, bool IsTapped)> tokens, int counters = 0)
        {
            var entered = new List<CardInstance>();
            foreach (var each in tokens.Where(t => t.Count > 0).GroupBy(t => t.PlayerId))
            {
                var player = State.GetPlayer(each.Key);
                if (player.HasLost) continue;
                foreach (var kind in ReplaceTokens(player, each.Select(t => ToTokens(t.Token, t.Count, t.IsTapped)))) PutTokens(player, kind, entered, counters);
            }
            AnnounceTokens(entered);
            return entered;
        }

        private IEnumerable<ChoiceRequest> CreateTokenCopies(IReadOnlyList<PlayerState> players, IReadOnlyList<CardSnapshot> originals, int each, bool isTapped, CopyChanges changes, List<int> created)
        {
            var entered = new List<CardInstance>();
            foreach (var player in players.Where(p => !p.HasLost && originals.Count > 0 && each > 0))
            {
                // The definition of a face-down card must not tell others what it is.
                var kinds = ReplaceTokens(player, originals.Select(o => new NewTokens(o.IsFaceDown ? FaceDown.GetPublicDefinition(o.Face) : State.GetCard(o.CardId).Definition, o.Face.With(changes), each, isTapped, o)));
                foreach (var kind in kinds.Where(k => k.Original != null)) foreach (var request in PutCopies(player, kind, changes, entered)) yield return request;
                foreach (var kind in kinds.Where(k => k.Original == null)) PutTokens(player, kind, entered);
            }
            created.AddRange(entered.Select(c => c.InstanceId));
            AnnounceTokens(entered);
        }

        /// <summary>
        /// What a player creates after all "... instead". They may choose in which order these count (616.1), and this is the one that gives the
        /// most: other tokens join in, then something else takes their place, and at the end the numbers go up.
        /// </summary>
        private List<NewTokens> ReplaceTokens(PlayerState player, IEnumerable<NewTokens> wanted)
        {
            var kinds = wanted.ToList();
            var isTapped = kinds[0].IsTapped;
            var replacements = FindReplacements(ReplacementType.CreateTokens, player.PlayerId, null).ToList();
            void Join(ReplacementEffect more)
            {
                var with = kinds.Where(k => more.OnlyWithTokensOf == null || k.Face.TypeLine.Contains(more.OnlyWithTokensOf)).Sum(k => k.Count);
                if (with > 0) kinds.Add(ToTokens(more.ExtraToken, more.IsExtraForEach ? with : 1, isTapped));
            }

            foreach (var more in replacements.Where(r => r.ExtraToken != null && !r.IsExtraForEach)) Join(more);
            foreach (var each in replacements.Where(r => r.OneOfEach != null))
            {
                kinds = kinds.SelectMany(k => each.OneOfEach.Contains(k.Face.Name) ? each.OneOfEach.Select(name => name == k.Face.Name ? k : ToTokens(Tokens.FindArtifact(name), k.Count, isTapped)) : new[] { k }).ToList();
            }
            foreach (var more in replacements.Where(r => r.ExtraToken != null && r.IsExtraForEach)) Join(more);
            foreach (var other in replacements.Where(r => r.InsteadToken != null))
            {
                bool IsReplaced(NewTokens k) => other.OnlyTokenName == null ? k.Face.TypeLine.Contains("Creature") : k.Face.Name == other.OnlyTokenName;
                kinds = kinds.Select(k => IsReplaced(k) ? ToTokens(other.InsteadToken, k.Count, isTapped) : k).ToList();
            }

            // "Plus an additional Treasure token" counts once for all Treasures.
            var result = new List<NewTokens>();
            foreach (var kind in kinds)
            {
                if (result.Find(kind.IsSameAs) is NewTokens same) same.Count += kind.Count;
                else result.Add(kind);
            }
            foreach (var kind in result) kind.Count = ReplaceAmount(ReplacementType.CreateTokens, player.PlayerId, null, kind.Count, token: kind.Face);
            LoopGuard.Check(nameof(GameLimits.Permanents), State.Battlefield.Count() + result.Sum(k => k.Count), _guard.Limits.Permanents, DescribeSituation);
            return result;
        }

        /// <summary>For cards that no deck has. The picture is all of a definition that is ever filled in later, and says nothing about the rules.</summary>
        private void AddPicture(CardDefinition definition)
        {
            if (definition.GetImageUris() == null) definition.ImageUris = _options.TokenPictures?.Find(definition);
        }

        /// <param name="player">Who creates them.</param>
        /// <param name="kind">What they are.</param>
        /// <param name="entered">What entered at the same moment. The new tokens are added to it.</param>
        /// <param name="counters">How many +1/+1 counters they enter with. That counts for tokens that something else adds, too.</param>
        private void PutTokens(PlayerState player, NewTokens kind, List<CardInstance> entered, int counters = 0)
        {
            AddPicture(kind.Definition);
            for (var i = 0; i < kind.Count; i++)
            {
                var token = CreateCard(player.PlayerId, kind.Definition, ZoneType.Battlefield, isToken: true);
                token.IsTapped = (kind.IsTapped || FindReplacements(ReplacementType.EntersTapped, player.PlayerId, token).Any()) && !FindReplacements(ReplacementType.EntersUntapped, player.PlayerId, token).Any();
                Raise(new TokenCreated(token.InstanceId, player.PlayerId));
                var gets = FindPrintedCounters(token).Concat(FindCountersForEntering(token, entered));
                GiveOnEntering(token, counters > 0 ? gets.Append((CounterType.PlusOnePlusOne, counters)) : gets, entered);
                entered.Add(token);
            }
            if (kind.Count > 0) WriteLog($"{player.Name} creates {kind.Count} {kind.Definition.Name} token{(kind.Count == 1 ? "" : "s")}.");
        }

        private IEnumerable<ChoiceRequest> PutCopies(PlayerState player, NewTokens kind, CopyChanges changes, List<CardInstance> entered)
        {
            var original = kind.Original;
            // A copy of a double-faced card has both faces, each with the exceptions, and the same one is up (707.8a). If the card was
            // something else when it was copied, the token is that whichever face is up.
            var faceIndex = !original.IsSomethingElse ? kind.Face.Index : original.FaceIndex < SpecialFace.First ? original.FaceIndex : 0;
            if (kind.Count > 0) WriteLog($"{player.Name} creates {kind.Count} token{(kind.Count == 1 ? "" : "s")} copying {original.Name}.");
            for (var i = 0; i < kind.Count; i++)
            {
                var token = new CardInstance(State, State.NextId++, kind.Definition, player.PlayerId, isCommander: false, isToken: true) { IsCopyOfMerged = original.IsMerged };
                if (!original.IsSomethingElse) token.OwnFaces = kind.Face.Faces;
                State.AddCard(token);
                foreach (var request in EnterBattlefield(token, player.PlayerId, kind.IsTapped, faceIndex, copiedFace: original.IsSomethingElse ? kind.Face : null, entered: entered, changes: changes)) yield return request;
                // An Aura with nothing to enchant is not created at all.
                if (token.Zone != ZoneType.Battlefield) token.HasLeftGame = true;
            }
        }

        /// <summary>All of them enter at the same moment, for "whenever one or more tokens enter".</summary>
        private void AnnounceTokens(List<CardInstance> entered)
        {
            foreach (var token in entered) AnnounceEntering(token, entered);
            foreach (var token in entered) Trigger(new TriggerEvent(TriggerType.TokenCreated) { Card = token, PlayerId = token.ControllerId, Moment = entered });
        }
    }
}

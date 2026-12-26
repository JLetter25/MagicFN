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
        /// What a player creates after all "... instead". They choose in which order these count (616.1). That is not asked: this is the order that
        /// gives the most, such as another Treasure before each Treasure becomes a Clue, a Food and a Treasure.
        /// </summary>
        private List<NewTokens> ReplaceTokens(PlayerState player, IEnumerable<NewTokens> wanted)
        {
            var effects = FindReplacements(ReplacementType.CreateTokens, player.PlayerId, null).ToList();
            // What multiplies all tokens is always best at the end.
            var multipliers = effects.Where(e => e.Times > 1 && !e.OnlyCreatureTokens && e.OnlyTokenName == null).ToList();
            var others = effects.Where(e => !multipliers.Contains(e)).ToList();
            List<NewTokens> best = null;
            var most = -1L;
            Try(Join(wanted), others);
            foreach (var kind in best) kind.Count = multipliers.Aggregate(kind.Count, Change);
            LoopGuard.Check(nameof(GameLimits.Permanents), Numbers.Add(State.Battlefield.Count(), best.Sum(k => k.Count)), _guard.Limits.Permanents, DescribeSituation);
            return best;

            void Try(List<NewTokens> kinds, List<ReplacementEffect> left)
            {
                // All of them have to be used, but one can come into play only because of another. The same one twice does not make another order.
                var next = left.Where(e => kinds.Any(k => IsReplacedBy(k, e))).ToList();
                if (next.Count == 0)
                {
                    var worth = kinds.Sum(k => k.Count * GetWorth(k));
                    if (worth > most) (best, most) = (kinds, worth);
                    return;
                }
                // With more than a few, all the orders would take too long.
                foreach (var effect in left.Count > MostTokenEffects ? next.OrderBy(GetRank).Take(1) : next.GroupBy(DescribeEffect).Select(g => g.First()).ToList())
                {
                    var rest = left.ToList();
                    rest.Remove(effect);
                    Try(Replace(kinds, effect), rest);
                }
            }
        }

        private const int MostTokenEffects = 6;

        private static bool IsReplacedBy(NewTokens kind, ReplacementEffect effect) =>
            effect.OneOfEach != null ? effect.OneOfEach.Contains(kind.Face.Name)
            : effect.InsteadToken != null && effect.OnlyTokenName == null ? kind.Face.TypeLine.Contains("Creature")
            : (effect.OnlyTokenName == null || kind.Face.Name == effect.OnlyTokenName) && (!effect.OnlyCreatureTokens || kind.Face.TypeLine.Contains("Creature")) &&
                (effect.OnlyWithTokensOf == null || kind.Face.TypeLine.Contains(effect.OnlyWithTokensOf));

        /// <summary>Applies one effect to everything that is created at the same time.</summary>
        private static List<NewTokens> Replace(List<NewTokens> kinds, ReplacementEffect effect)
        {
            var isTapped = kinds[0].IsTapped;
            var (own, others) = (kinds.Where(k => IsReplacedBy(k, effect)).ToList(), kinds.Where(k => !IsReplacedBy(k, effect)));
            if (effect.OneOfEach != null) return Join(others.Concat(own.SelectMany(k => effect.OneOfEach.Select(name => name == k.Face.Name ? k : ToTokens(Tokens.FindArtifact(name), k.Count, k.IsTapped)))));
            if (effect.InsteadToken != null) return Join(others.Concat(own.Select(k => ToTokens(effect.InsteadToken, k.Count, k.IsTapped))));
            if (effect.ExtraToken != null) return Join(kinds.Append(ToTokens(effect.ExtraToken, effect.IsExtraForEach ? own.Sum(k => k.Count) : 1, isTapped)));
            // "Those tokens plus an additional Treasure token" counts once for all Treasures.
            return Join(kinds.Select(k => new NewTokens(k.Definition, k.Face, !own.Contains(k) ? k.Count : Change(k.Count, effect) - (k == own[0] ? 0 : effect.Plus), k.IsTapped, k.Original)));
        }

        /// <summary>Adds up tokens of the same kind.</summary>
        private static List<NewTokens> Join(IEnumerable<NewTokens> kinds)
        {
            var result = new List<NewTokens>();
            foreach (var kind in kinds)
            {
                if (result.Find(kind.IsSameAs) is NewTokens same) same.Count += kind.Count;
                else result.Add(new NewTokens(kind.Definition, kind.Face, kind.Count, kind.IsTapped, kind.Original));
            }
            return result;
        }

        /// <summary>A rough idea of what a token is worth, for the choice between two orders: a creature by its size, and a Treasure more than a Food.</summary>
        private static long GetWorth(NewTokens kind) => kind.Face.IsCreature ? 2 + kind.Face.Power + kind.Face.Toughness : kind.Face.Name == "Treasure" ? 4 : 3;

        /// <summary>Other tokens join in, then something else takes their place.</summary>
        private static int GetRank(ReplacementEffect effect) => effect.Plus > 0 ? 0 : effect.ExtraToken != null && !effect.IsExtraForEach ? 1 : effect.OneOfEach != null ? 2 : effect.ExtraToken != null ? 3 : effect.InsteadToken != null ? 4 : 5;

        private static object DescribeEffect(ReplacementEffect effect) =>
            (effect.Times, effect.Plus, effect.OnlyTokenName, effect.OnlyCreatureTokens, effect.OnlyWithTokensOf, effect.IsExtraForEach, effect.ExtraToken?.Name, effect.InsteadToken?.Name, effect.OneOfEach?.Count);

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

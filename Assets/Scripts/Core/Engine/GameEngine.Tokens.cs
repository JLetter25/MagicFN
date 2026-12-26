using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Creating tokens (111 and 701.7), and everything that cards put in their place or add to them.
    public sealed partial class GameEngine
    {
        IReadOnlyList<int> IGameEffects.CreateTokens(int playerId, CardDefinition token, int count, bool isTapped)
        {
            var player = State.GetPlayer(playerId);
            if (player.HasLost || count <= 0) return Array.Empty<int>();
            var entered = new List<CardInstance>();
            foreach (var kind in CountTokens(player, ExchangeTokens(player, AddTokens(player, new List<TokenKind> { new TokenKind(token, count, isTapped) }))))
            {
                if (FindOpenMirrors(entered).Count == 0) MakeTokens(player, kind, entered);
                // Nobody can be asked here, so whatever such a copy could choose is the first that is possible.
                else foreach (var request in MakeOneByOne(player, kind, entered)) request.Answer = request.Options[0];
            }
            AnnounceTokens(entered);
            return entered.Select(c => c.InstanceId).ToList();
        }

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokens(IReadOnlyList<(int PlayerId, TokenKind Kind)> tokens, List<int> created, int counters)
        {
            // Everybody decides first (101.4).
            var ready = new List<(PlayerState Player, IReadOnlyList<TokenKind> Kinds)>();
            foreach (var own in tokens.Where(t => t.Kind.Count > 0).GroupBy(t => t.PlayerId))
            {
                var player = State.GetPlayer(own.Key);
                if (player.HasLost) continue;
                // First other tokens join in. Then the player decides what they become, and at last the numbers go up. The player may choose in
                // which order all of this counts (616.1), and this one gives the most.
                var kinds = AddTokens(player, own.Select(t => t.Kind).ToList());
                foreach (var request in LetPlayerExchange(player, kinds, r => r.MayBecome != null)) yield return request;
                kinds = ExchangeTokens(player, kinds);
                foreach (var request in LetPlayerExchange(player, kinds, r => r.MayCopy != null)) yield return request;
                ready.Add((player, CountTokens(player, kinds)));
            }

            // All of them enter at the same moment, for "whenever one or more tokens enter".
            var entered = new List<CardInstance>();
            foreach (var (player, kinds) in ready)
            {
                foreach (var kind in kinds)
                {
                    if (kind.Original == null && FindOpenMirrors(entered).Count == 0) MakeTokens(player, kind, entered, counters);
                    else foreach (var request in MakeOneByOne(player, kind, entered, counters)) yield return request;
                }
            }
            created.AddRange(entered.Select(c => c.InstanceId));
            AnnounceTokens(entered);
        }

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokenCopies(int playerId, IReadOnlyList<CardSnapshot> originals, int count, bool isTapped, CopyChanges changes, List<int> created) =>
            ((IGameEffects)this).CreateTokenCopies(new[] { State.GetPlayer(playerId) }, originals, count, isTapped, changes, created);

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokenCopies(IReadOnlyList<PlayerState> players, IReadOnlyList<CardSnapshot> originals, int count, bool isTapped, CopyChanges changes, List<int> created) =>
            ((IGameEffects)this).CreateTokens(players.SelectMany(p => originals.Select(o => (p.PlayerId, new TokenKind(o, count, isTapped, changes)))).ToList(), created);

        /// <summary>"Those tokens plus an additional Food token are created instead" and "instead create one of each".</summary>
        private List<TokenKind> AddTokens(PlayerState player, List<TokenKind> kinds)
        {
            var replacements = FindReplacements(ReplacementType.CreateTokens, player.PlayerId, null).ToList();
            void Join(ReplacementEffect more)
            {
                var with = kinds.Where(k => more.OnlyWithTokensOf == null || k.Face.TypeLine.Contains(more.OnlyWithTokensOf)).ToList();
                if (with.Count > 0) kinds.Add(new TokenKind(more.ExtraToken, more.IsExtraForEach ? with.Sum(k => k.Count) : 1, with[0].IsTapped));
            }

            foreach (var more in replacements.Where(r => r.ExtraToken != null && !r.IsExtraForEach)) Join(more);
            foreach (var each in replacements.Where(r => r.OneOfEach != null))
            {
                kinds = kinds.SelectMany(k => each.OneOfEach.Contains(k.Face.Name) ? each.OneOfEach.Select(name => name == k.Face.Name ? k : k.As(Tokens.FindArtifact(name))) : new[] { k }).ToList();
            }
            foreach (var more in replacements.Where(r => r.ExtraToken != null && r.IsExtraForEach)) Join(more);
            return kinds;
        }

        /// <summary>"That many 4/4 Angel tokens are created instead." Each of these counts only once, also for what another one has put there.</summary>
        private List<TokenKind> ExchangeTokens(PlayerState player, List<TokenKind> kinds)
        {
            bool IsAbout(ReplacementEffect instead, TokenKind kind) => instead.OnlyTokenName != null ? kind.Face.Name == instead.OnlyTokenName : kind.Face.TypeLine.Contains(instead.OnlyWithTokensOf ?? "Creature");
            var left = FindReplacements(ReplacementType.CreateTokens, player.PlayerId, null).Where(r => r.InsteadToken != null).ToList();
            while (left.FirstOrDefault(r => kinds.Any(k => IsAbout(r, k))) is ReplacementEffect next)
            {
                left.Remove(next);
                kinds = kinds.Select(k => IsAbout(next, k) ? k.As(next.InsteadToken) : k).ToList();
            }
            return kinds;
        }

        /// <summary>"You may instead create that many ...": asks for each card that says so.</summary>
        /// <param name="player">Who creates the tokens and decides.</param>
        /// <param name="kinds">What would be created. Everything in it is exchanged at once.</param>
        /// <param name="isWanted">Which cards it is about.</param>
        private IEnumerable<ChoiceRequest> LetPlayerExchange(PlayerState player, List<TokenKind> kinds, Func<ReplacementEffect, bool> isWanted)
        {
            var offers = State.FindStatics(s => s.Replacement?.Type == ReplacementType.CreateTokens && isWanted(s.Replacement))
                .Where(s => s.ControllerId == player.PlayerId && !(s.Ability.Replacement.OnlyFirstEachTurn && HasCreatedTokens(player))).ToList();
            foreach (var (source, ability) in offers)
            {
                var (count, usual) = (kinds.Sum(k => k.Count), string.Join(" and ", kinds));
                if (ability.Replacement.MayBecome is IReadOnlyList<CardDefinition> others)
                {
                    var options = others.Select((o, i) => new ChoiceOption($"Create {Describe(o, count)}", value: i)).Append(new ChoiceOption($"Create {usual}", value: -1));
                    var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{source.Name}: which tokens do you create?", options, source.InstanceId);
                    yield return ask;
                    if (ask.Value >= 0) ReplaceAll(kinds, k => k.As(others[ask.Value]));
                    continue;
                }
                var models = ability.Replacement.MayCopy.Find(new EffectContext(State, source, player.PlayerId)).Where(c => c.Zone == ZoneType.Battlefield).ToList();
                if (models.Count == 0) continue;
                var choose = ChoiceRequest.ForCards(player.PlayerId, $"{source.Name}: create {Wording.Count(count, "token")} copying {(models.Count == 1 ? models[0].Name : "a creature")}, instead of {usual}?", models, "Copy {0}", $"Create {usual}");
                yield return choose;
                if (choose.CardId is int id) ReplaceAll(kinds, k => k.AsCopyOf(new CardSnapshot(State.GetCard(id))));
            }
        }

        private static void ReplaceAll(List<TokenKind> kinds, Func<TokenKind, TokenKind> change)
        {
            for (var i = 0; i < kinds.Count; i++) kinds[i] = change(kinds[i]);
        }

        private static string Describe(CardDefinition token, int count)
        {
            var face = CardCharacteristics.Of(token, 0);
            var details = (face.IsCreature ? $"{face.Power}/{face.Toughness}" : "") + (token.OracleText?.Length > 0 && !token.OracleText.Contains(".") ? $", {token.OracleText.ToLowerInvariant()}" : "");
            return Wording.Count(count, token.Name) + (details.Length > 0 ? $" ({details})" : "");
        }

        /// <summary>For "the first time you would create one or more tokens each turn".</summary>
        private bool HasCreatedTokens(PlayerState player) => State.History.Any(e => e.Type == TriggerType.TokenCreated && e.PlayerId == player.PlayerId);

        /// <summary>How many of each are created in the end. "Plus an additional Treasure token" counts once for all Treasures.</summary>
        private IReadOnlyList<TokenKind> CountTokens(PlayerState player, IReadOnlyList<TokenKind> kinds)
        {
            var result = new List<TokenKind>();
            foreach (var kind in kinds)
            {
                var same = result.FindIndex(kind.IsSameAs);
                if (same < 0) result.Add(kind);
                else result[same] = result[same].WithCount(result[same].Count + kind.Count);
            }
            result = result.Select(k => k.WithCount(ReplaceAmount(ReplacementType.CreateTokens, player.PlayerId, null, k.Count, token: k.Face))).ToList();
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
        private void MakeTokens(PlayerState player, TokenKind kind, List<CardInstance> entered, int counters = 0)
        {
            AddPicture(kind.Token);
            for (var i = 0; i < kind.Count; i++)
            {
                var token = CreateCard(player.PlayerId, kind.Token, ZoneType.Battlefield, isToken: true);
                token.IsTapped = (kind.IsTapped || FindReplacements(ReplacementType.EntersTapped, player.PlayerId, token).Any()) && !FindReplacements(ReplacementType.EntersUntapped, player.PlayerId, token).Any();
                Raise(new TokenCreated(token.InstanceId, player.PlayerId));
                var gets = FindPrintedCounters(token).Concat(FindCountersForEntering(token, entered));
                GiveOnEntering(token, counters > 0 ? gets.Append((CounterType.PlusOnePlusOne, counters)) : gets, entered);
                entered.Add(token);
            }
            if (kind.Count > 0) WriteLog($"{player.Name} creates {Wording.Count(kind.Count, kind.Token.Name + " token")}.");
        }

        /// <summary>For copies, and for whatever else may have to ask something as it enters.</summary>
        private IEnumerable<ChoiceRequest> MakeOneByOne(PlayerState player, TokenKind kind, List<CardInstance> entered, int counters = 0)
        {
            var original = kind.Original;
            // The definition of a face-down card must not tell others what it is.
            var definition = original == null ? kind.Token : original.IsFaceDown ? FaceDown.GetPublicDefinition(original.Face) : State.GetCard(original.CardId).Definition;
            // A copy of a double-faced card has both faces, each with the exceptions, and the same one is up (707.8a). If the card was
            // something else when it was copied, the token is that whichever face is up.
            var isSomethingElse = original?.IsSomethingElse == true;
            var faceIndex = !isSomethingElse ? kind.Face.Index : original.FaceIndex < SpecialFace.First ? original.FaceIndex : 0;
            if (original == null) AddPicture(definition);
            if (kind.Count > 0) WriteLog($"{player.Name} creates {kind}.");
            for (var i = 0; i < kind.Count; i++)
            {
                var token = new CardInstance(State, State.NextId++, definition, player.PlayerId, isCommander: false, isToken: true) { IsCopyOfMerged = original?.IsMerged == true };
                if (original != null && !isSomethingElse) token.OwnFaces = kind.Face.Faces;
                State.AddCard(token);
                foreach (var request in EnterBattlefield(token, player.PlayerId, kind.IsTapped, faceIndex, copiedFace: isSomethingElse ? kind.Face : null, entered: entered, changes: kind.Changes, plusOneCounters: counters)) yield return request;
                // An Aura with nothing to enchant is not created at all.
                if (token.Zone != ZoneType.Battlefield) token.HasLeftGame = true;
            }
        }

        private void AnnounceTokens(List<CardInstance> entered)
        {
            foreach (var token in entered) AnnounceEntering(token, entered);
            foreach (var token in entered) Trigger(new TriggerEvent(TriggerType.TokenCreated) { Card = token, PlayerId = token.ControllerId, Moment = entered });
        }
    }
}

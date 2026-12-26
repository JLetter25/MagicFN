using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Creating tokens, and everything that cards put in their place or add to them.
    public sealed partial class GameEngine
    {
        IReadOnlyList<int> IGameEffects.CreateTokens(int playerId, CardDefinition token, int count, bool isTapped)
        {
            var player = State.GetPlayer(playerId);
            if (player.HasLost || count <= 0) return Array.Empty<int>();
            var entered = new List<CardInstance>();
            foreach (var kind in Merge(ExchangeTokens(player, AddTokens(player, new List<TokenKind> { new TokenKind(token, count, isTapped) }))))
            {
                if (FindOpenMirrors(entered).Count == 0) MakeTokens(player, kind, entered);
                // Nobody can be asked here, so whatever such a copy could choose is the first that is possible.
                else foreach (var request in MakeOneByOne(player, kind, entered)) request.Answer = request.Options[0];
            }
            AnnounceTokens(player, entered);
            return entered.Select(c => c.InstanceId).ToList();
        }

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokens(int playerId, IReadOnlyList<TokenKind> kinds, List<int> created)
        {
            var player = State.GetPlayer(playerId);
            var wanted = kinds.Where(k => k.Count > 0).ToList();
            if (player.HasLost || wanted.Count == 0) yield break;
            // First other tokens join in. Then the player decides what they become, and at last the numbers go up. That is the best order for the player.
            wanted = AddTokens(player, wanted);
            foreach (var request in LetPlayerExchange(player, wanted, r => r.MayBecome != null)) yield return request;
            wanted = ExchangeTokens(player, wanted);
            foreach (var request in LetPlayerExchange(player, wanted, r => r.MayCopy != null)) yield return request;

            var entered = new List<CardInstance>();
            foreach (var kind in Merge(wanted))
            {
                if (kind.Original == null && FindOpenMirrors(entered).Count == 0) MakeTokens(player, kind, entered);
                else foreach (var request in MakeOneByOne(player, kind, entered)) yield return request;
            }
            // All of them enter at the same moment, for "whenever one or more tokens enter".
            created.AddRange(entered.Select(c => c.InstanceId));
            AnnounceTokens(player, entered);
        }

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokenCopies(int playerId, IReadOnlyList<CardSnapshot> originals, int count, bool isTapped, CopyChanges changes, List<int> created) =>
            ((IGameEffects)this).CreateTokens(playerId, originals.Select(o => new TokenKind(o, count, isTapped, changes)).ToList(), created);

        /// <summary>"Those tokens plus an additional Food token are created instead" and "instead create one of each".</summary>
        private List<TokenKind> AddTokens(PlayerState player, List<TokenKind> kinds)
        {
            var replacements = FindReplacements(ReplacementType.CreateTokens, player.PlayerId, null).ToList();
            foreach (var each in replacements.Where(r => r.OneOfEach != null))
            {
                kinds = kinds.SelectMany(k => each.OneOfEach.Contains(k.Name) ? each.OneOfEach.Select(name => name == k.Name ? k : k.As(Tokens.FindArtifact(name))) : new[] { k }).ToList();
            }
            foreach (var more in replacements.Where(r => r.ExtraToken != null))
            {
                var with = kinds.Where(k => more.OnlyWithTokensOf == null || k.TypeLine.Contains(more.OnlyWithTokensOf)).ToList();
                if (with.Count > 0) kinds.Add(new TokenKind(more.ExtraToken, more.IsExtraForEach ? with.Sum(k => k.Count) : 1, with[0].IsTapped));
            }
            return kinds;
        }

        /// <summary>"That many 4/4 Angel tokens are created instead." Each of these counts only once, also for what another one has put there.</summary>
        private List<TokenKind> ExchangeTokens(PlayerState player, List<TokenKind> kinds)
        {
            bool IsAbout(ReplacementEffect instead, TokenKind kind) => instead.OnlyTokenName != null ? kind.Name == instead.OnlyTokenName : kind.TypeLine.Contains(instead.OnlyWithTokensOf ?? "Creature");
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

        /// <summary>The same tokens are counted together, so that "plus an additional Treasure token" adds only one.</summary>
        private static IEnumerable<TokenKind> Merge(IReadOnlyList<TokenKind> kinds)
        {
            foreach (var same in kinds.Where(k => k.Original == null).GroupBy(k => (k.Name, k.TypeLine, k.Token.OracleText, k.Token.Power, k.Token.Toughness, k.IsTapped))) yield return new TokenKind(same.First().Token, same.Sum(k => k.Count), same.Key.IsTapped);
            foreach (var copy in kinds.Where(k => k.Original != null)) yield return copy;
        }

        private void MakeTokens(PlayerState player, TokenKind kind, List<CardInstance> entered)
        {
            var definition = kind.Token;
            var count = ReplaceAmount(ReplacementType.CreateTokens, player.PlayerId, null, kind.Count, token: definition);
            LoopGuard.Check(nameof(GameLimits.Permanents), State.Battlefield.Count() + count, _guard.Limits.Permanents, DescribeSituation);

            AddPicture(definition);

            for (var i = 0; i < count; i++)
            {
                var token = CreateCard(player.PlayerId, definition, ZoneType.Battlefield, isToken: true);
                token.IsTapped = (kind.IsTapped || FindReplacements(ReplacementType.EntersTapped, player.PlayerId, token).Any()) && !FindReplacements(ReplacementType.EntersUntapped, player.PlayerId, token).Any();
                Raise(new TokenCreated(token.InstanceId, player.PlayerId));
                GiveOnEntering(token, FindPrintedCounters(token).Concat(FindCountersForEntering(token, entered)), entered);
                entered.Add(token);
            }
            if (count > 0) WriteLog($"{player.Name} creates {count} {definition.Name} token{(count == 1 ? "" : "s")}.");
        }

        /// <summary>For cards that no deck has. The picture is all of a definition that is ever filled in later, and says nothing about the rules.</summary>
        private void AddPicture(CardDefinition definition)
        {
            if (definition.GetImageUris() == null) definition.ImageUris = _options.TokenPictures?.Find(definition);
        }

        /// <summary>For copies, and for whatever else may have to ask something as it enters.</summary>
        private IEnumerable<ChoiceRequest> MakeOneByOne(PlayerState player, TokenKind kind, List<CardInstance> entered)
        {
            // A plain copy is a token of the same card, so that one of a double-faced card can still transform.
            var (original, definition) = (kind.Original, kind.Original == null ? kind.Token : State.GetCard(kind.Original.CardId).Definition);
            var count = ReplaceAmount(ReplacementType.CreateTokens, player.PlayerId, null, kind.Count, token: definition);
            LoopGuard.Check(nameof(GameLimits.Permanents), State.Battlefield.Count() + count, _guard.Limits.Permanents, DescribeSituation);
            var face = original?.Face.With(kind.Changes) ?? CardCharacteristics.Of(definition, 0);
            var faceIndex = Enumerable.Range(0, Math.Max(1, definition.CardFaces.Length)).Where(i => CardCharacteristics.Of(definition, i) == face).Select(i => (int?)i).FirstOrDefault();

            if (original == null) AddPicture(definition);
            if (count > 0) WriteLog(original == null ? $"{player.Name} creates {Wording.Count(count, definition.Name + " token")}." : $"{player.Name} creates {Wording.Count(count, "token")} copying {original.Name}.");
            for (var i = 0; i < count; i++)
            {
                var token = new CardInstance(State, State.NextId++, definition, player.PlayerId, isCommander: false, isToken: true);
                State.AddCard(token);
                foreach (var request in EnterBattlefield(token, player.PlayerId, kind.IsTapped, faceIndex ?? 0, copiedFace: faceIndex == null ? face : null, entered: entered, changes: kind.Changes)) yield return request;
                // An Aura with nothing to enchant is not created at all.
                if (token.Zone != ZoneType.Battlefield) token.HasLeftGame = true;
            }
        }

        private void AnnounceTokens(PlayerState player, List<CardInstance> entered)
        {
            foreach (var token in entered) AnnounceEntering(token, entered);
            foreach (var token in entered) Trigger(new TriggerEvent(TriggerType.TokenCreated) { Card = token, PlayerId = player.PlayerId, Moment = entered });
        }
    }
}

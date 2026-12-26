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
            var (created, wanted) = (new List<int>(), new TokenKind(token, count, isTapped));
            if (FindTokenOffers(player).Count > 0 || FindOpenMirrors(new List<CardInstance>()).Count > 0)
            {
                State.AsItHappened.Enqueue((playerId, () => ((IGameEffects)this).CreateTokens(new[] { (playerId, wanted) }, new List<int>())));
                return created;
            }
            var kinds = MultiplyTokens(player, ReplaceTokens(new[] { wanted }, FindTokenEffects(player)).Kinds);
            foreach (var request in MakeTokens(kinds.Select(k => (player, k)).ToList(), created, 0)) request.Answer = request.Options[0];
            return created;
        }

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokens(IReadOnlyList<(int PlayerId, TokenKind Kind)> tokens, List<int> created, int counters)
        {
            // Everybody decides first (101.4).
            var ready = new List<(PlayerState, TokenKind)>();
            foreach (var own in tokens.Where(t => t.Kind.Count > 0).GroupBy(t => t.PlayerId))
            {
                var player = State.GetPlayer(own.Key);
                if (!player.HasLost) foreach (var request in DecideTokens(player, own.Select(t => t.Kind), ready)) yield return request;
            }
            foreach (var request in MakeTokens(ready, created, counters)) yield return request;
        }

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokenCopies(int playerId, IReadOnlyList<CardSnapshot> originals, int count, bool isTapped, CopyChanges changes, List<int> created) =>
            ((IGameEffects)this).CreateTokenCopies(new[] { State.GetPlayer(playerId) }, originals, count, isTapped, changes, created);

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokenCopies(IReadOnlyList<PlayerState> players, IReadOnlyList<CardSnapshot> originals, int count, bool isTapped, CopyChanges changes, List<int> created) =>
            ((IGameEffects)this).CreateTokens(players.SelectMany(p => originals.Select(o => (p.PlayerId, new TokenKind(o, count, isTapped, changes)))).ToList(), created);

        // ---------------------------------------------------------------- What is created instead

        /// <summary>What a player creates after everything that says "instead". Asks about what the player may have instead.</summary>
        /// <param name="player">Who creates the tokens and decides.</param>
        /// <param name="wanted">What the effect says.</param>
        /// <param name="ready">What is really created is added to it.</param>
        private IEnumerable<ChoiceRequest> DecideTokens(PlayerState player, IEnumerable<TokenKind> wanted, List<(PlayerState, TokenKind)> ready)
        {
            var (kinds, left) = ReplaceTokens(wanted, FindTokenEffects(player));
            foreach (var (source, ability) in FindTokenOffers(player))
            {
                var usual = string.Join(" and ", MultiplyTokens(player, kinds));
                List<TokenKind> changed = null;
                if (ability.Replacement.MayBecome is IReadOnlyList<CardDefinition> others)
                {
                    var options = new List<ChoiceOption>();
                    foreach (var other in others)
                    {
                        // Something that is not about the tokens yet may be about what they become.
                        var result = MultiplyTokens(player, ReplaceTokens(kinds.Select(k => k.As(other)), left).Kinds);
                        options.Add(new ChoiceOption($"Create {string.Join(" and ", result.Select(Describe))}", value: options.Count));
                    }
                    var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{source.Name}: which tokens do you create?", options.Append(new ChoiceOption($"Create {usual}", value: -1)), source.InstanceId);
                    yield return ask;
                    if (ask.Value >= 0) changed = kinds.Select(k => k.As(others[ask.Value])).ToList();
                }
                else
                {
                    var models = ability.Replacement.MayCopy.Find(new EffectContext(State, source, player.PlayerId)).Where(c => c.Zone == ZoneType.Battlefield && !kinds.All(k => k.IsCopyOf(c))).ToList();
                    if (models.Count == 0) continue;
                    var count = Wording.Count(MultiplyTokens(player, kinds).Sum(k => k.Count), "token");
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{source.Name}: create {count} copying {(models.Count == 1 ? models[0].Name : "a creature")}, instead of {usual}?", models, "Copy {0}", $"Create {usual}");
                    yield return ask;
                    if (ask.CardId is int id) changed = kinds.Select(k => k.AsCopyOf(new CardSnapshot(State.GetCard(id)))).ToList();
                }
                if (changed != null) (kinds, left) = ReplaceTokens(changed, left);
            }
            ready.AddRange(MultiplyTokens(player, kinds).Select(k => (player, k)));
        }

        /// <summary>For "you may instead create ...", which only the player can decide.</summary>
        private List<ActiveStatic> FindTokenOffers(PlayerState player) => State.FindStatics(s => s.Replacement?.MayBecome != null || s.Replacement?.MayCopy != null)
            .Where(s => s.ControllerId == player.PlayerId && !(s.Ability.Replacement.OnlyFirstEachTurn && HasCreatedTokens(player))).OrderBy(s => s.Ability.Replacement.MayCopy != null).ToList();

        private static string Describe(TokenKind kind)
        {
            var token = kind.Token;
            var details = (kind.Face.IsCreature ? $"{kind.Face.Power}/{kind.Face.Toughness}" : "") + (token.OracleText?.Length > 0 && !token.OracleText.Contains(".") ? $", {token.OracleText.ToLowerInvariant()}" : "");
            return Wording.Count(kind.Count, token.Name) + (details.Length > 0 ? $" ({details})" : "");
        }

        /// <summary>For "the first time you would create one or more tokens each turn".</summary>
        private bool HasCreatedTokens(PlayerState player) => State.History.Any(e => e.Type == TriggerType.TokenCreated && e.PlayerId == player.PlayerId);

        /// <summary>What says "instead" about the tokens of a player, without what is asked and without what multiplies them.</summary>
        private List<ReplacementEffect> FindTokenEffects(PlayerState player) =>
            FindReplacements(ReplacementType.CreateTokens, player.PlayerId, null).Where(e => e.MayBecome == null && e.MayCopy == null && !IsMultiplier(e)).ToList();

        /// <summary>What multiplies all tokens is always best at the end.</summary>
        private static bool IsMultiplier(ReplacementEffect effect) => effect.Times > 1 && !effect.OnlyCreatureTokens && effect.OnlyTokenName == null;

        private List<TokenKind> MultiplyTokens(PlayerState player, List<TokenKind> kinds)
        {
            var multipliers = FindReplacements(ReplacementType.CreateTokens, player.PlayerId, null).Where(IsMultiplier).ToList();
            return multipliers.Count == 0 ? kinds : kinds.Select(k => k.WithCount(multipliers.Aggregate(k.Count, Change))).ToList();
        }

        /// <summary>
        /// What tokens become after all "... instead". Their player chooses in which order these count (616.1). That is not asked: this is the order that
        /// gives the most, such as another Treasure before each Treasure becomes a Clue, a Food and a Treasure.
        /// </summary>
        /// <param name="wanted">What would be created.</param>
        /// <param name="effects">Each of them counts only once.</param>
        /// <returns>What is created, and the effects that were not about it. They may still be about what it becomes later.</returns>
        private static (List<TokenKind> Kinds, List<ReplacementEffect> Left) ReplaceTokens(IEnumerable<TokenKind> wanted, List<ReplacementEffect> effects)
        {
            (List<TokenKind> Kinds, List<ReplacementEffect> Left) best = default;
            var most = -1L;
            Try(Join(wanted), effects);
            return best;

            void Try(List<TokenKind> kinds, List<ReplacementEffect> left)
            {
                // All of them have to be used, but one can come into play only because of another. The same one twice does not make another order.
                var next = left.Where(e => kinds.Any(k => IsReplacedBy(k, e))).ToList();
                if (next.Count == 0)
                {
                    var worth = kinds.Sum(k => k.Count * GetWorth(k));
                    if (worth > most) (best, most) = ((kinds, left), worth);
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

        private static bool IsReplacedBy(TokenKind kind, ReplacementEffect effect) =>
            effect.OneOfEach != null ? effect.OneOfEach.Contains(kind.Face.Name)
            : effect.InsteadToken != null && effect.OnlyTokenName == null ? kind.Face.TypeLine.Contains(effect.OnlyWithTokensOf ?? "Creature")
            : (effect.OnlyTokenName == null || kind.Face.Name == effect.OnlyTokenName) && (!effect.OnlyCreatureTokens || kind.Face.TypeLine.Contains("Creature")) &&
                (effect.OnlyWithTokensOf == null || kind.Face.TypeLine.Contains(effect.OnlyWithTokensOf));

        /// <summary>Applies one effect to everything that is created at the same time.</summary>
        private static List<TokenKind> Replace(List<TokenKind> kinds, ReplacementEffect effect)
        {
            var (own, others) = (kinds.Where(k => IsReplacedBy(k, effect)).ToList(), kinds.Where(k => !IsReplacedBy(k, effect)));
            if (effect.OneOfEach != null) return Join(others.Concat(own.SelectMany(k => effect.OneOfEach.Select(name => name == k.Face.Name ? k : k.As(Tokens.FindArtifact(name))))));
            if (effect.InsteadToken != null) return Join(others.Concat(own.Select(k => k.As(effect.InsteadToken))));
            if (effect.ExtraToken != null) return Join(kinds.Append(new TokenKind(effect.ExtraToken, effect.IsExtraForEach ? own.Sum(k => k.Count) : 1, own[0].IsTapped)));
            // "Those tokens plus an additional Treasure token" counts once for all Treasures.
            return Join(kinds.Select(k => !own.Contains(k) ? k : k.WithCount(Change(k.Count, effect) - (k == own[0] ? 0 : effect.Plus))));
        }

        /// <summary>Adds up tokens of the same kind.</summary>
        private static List<TokenKind> Join(IEnumerable<TokenKind> kinds)
        {
            var result = new List<TokenKind>();
            foreach (var kind in kinds)
            {
                var same = result.FindIndex(kind.IsSameAs);
                if (same < 0) result.Add(kind);
                else result[same] = result[same].WithCount(Numbers.Add(result[same].Count, kind.Count));
            }
            return result;
        }

        /// <summary>A rough idea of what a token is worth, for the choice between two orders: a creature by its size, and a Treasure more than a Food.</summary>
        private static long GetWorth(TokenKind kind) => kind.Face.IsCreature ? 2 + kind.Face.Power + kind.Face.Toughness : kind.Face.Name == "Treasure" ? 4 : 3;

        /// <summary>Other tokens join in, then something else takes their place.</summary>
        private static int GetRank(ReplacementEffect effect) => effect.Plus > 0 ? 0 : effect.ExtraToken != null && !effect.IsExtraForEach ? 1 : effect.OneOfEach != null ? 2 : effect.ExtraToken != null ? 3 : effect.InsteadToken != null ? 4 : 5;

        private static object DescribeEffect(ReplacementEffect effect) =>
            (effect.Times, effect.Plus, effect.OnlyTokenName, effect.OnlyCreatureTokens, effect.OnlyWithTokensOf, effect.IsExtraForEach, effect.ExtraToken?.Name, effect.InsteadToken?.Name, effect.OneOfEach?.Count);

        // ---------------------------------------------------------------- Putting them onto the battlefield

        /// <summary>All of them enter at the same moment, for "whenever one or more tokens enter".</summary>
        private IEnumerable<ChoiceRequest> MakeTokens(IReadOnlyList<(PlayerState Player, TokenKind Kind)> tokens, List<int> created, int counters)
        {
            LoopGuard.Check(nameof(GameLimits.Permanents), Numbers.Add(State.Battlefield.Count(), tokens.Sum(t => t.Kind.Count)), _guard.Limits.Permanents, DescribeSituation);
            var entered = new List<CardInstance>();
            foreach (var (player, kind) in tokens)
            {
                if (kind.Original == null && FindOpenMirrors(entered).Count == 0) MakeTogether(player, kind, entered, counters);
                else foreach (var request in MakeOneByOne(player, kind, entered, counters)) yield return request;
            }
            created.AddRange(entered.Select(c => c.InstanceId));
            foreach (var token in entered) AnnounceEntering(token, entered);
            foreach (var token in entered) Trigger(new TriggerEvent(TriggerType.TokenCreated) { Card = token, PlayerId = token.ControllerId, Moment = entered });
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
        private void MakeTogether(PlayerState player, TokenKind kind, List<CardInstance> entered, int counters)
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
        private IEnumerable<ChoiceRequest> MakeOneByOne(PlayerState player, TokenKind kind, List<CardInstance> entered, int counters)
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
    }
}

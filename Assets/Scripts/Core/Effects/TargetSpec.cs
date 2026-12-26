using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Damage or counters that a player divides among targets while choosing them (601.2d).</summary>
    internal sealed class Division
    {
        public Division(Amount total, string what)
        {
            Total = total;
            What = what;
        }

        public Amount Total { get; }

        /// <summary>"damage" or "+1/+1 counters".</summary>
        public string What { get; }
    }

    /// <summary>One "target ..." in rules text. "Two target creatures" are two of these.</summary>
    public sealed class TargetSpec
    {
        public TargetSpec(string text, CardFilter cards, ZoneType zone = ZoneType.Battlefield)
        {
            Text = text;
            Cards = cards;
            Zone = zone;
        }

        public string Text { get; internal set; }

        /// <summary>For the player who chooses: "up to one creature of Anna" and not "of opponent 2", for which seats would have to be counted.</summary>
        internal string Describe(EffectContext context) => Seat.Replace(Text, m => context.State.Players[(context.ControllerId + int.Parse(m.Groups["n"].Value)) % context.State.Players.Count].Name);

        private static readonly Regex Seat = new Regex(@"(?<=\bof )opponent (?<n>[1-3])$", RegexOptions.CultureInvariant);

        /// <summary>Null when only players can be targeted.</summary>
        public CardFilter Cards { get; private set; }
        public ZoneType Zone { get; }

        /// <summary>Which players can be targeted, or null for none.</summary>
        public Side? Players { get; internal set; }

        /// <summary>For "target activated or triggered ability": which abilities on the stack can be targeted. Null for none.</summary>
        internal Func<StackItem, EffectContext, bool> Abilities { get; set; }

        /// <summary>For "target spell or permanent": spells on the stack that can be targeted as well. Null for none.</summary>
        internal CardFilter AlsoSpells { get; set; }

        /// <summary>For "target permanent or suspended card": which cards in exile can be targeted as well. Null for none.</summary>
        internal CardFilter AlsoInExile { get; set; }

        /// <summary>For "target creatures and/or creature cards from graveyards": which cards in graveyards can be targeted as well. Null for none.</summary>
        internal CardFilter AlsoInGraveyards { get; set; }

        /// <summary>For "any target that was dealt damage this turn": which of the players can be chosen, or null for all.</summary>
        internal Func<PlayerState, EffectContext, bool> PlayersWho { get; set; }

        /// <summary>The same target with one more thing that it has to be.</summary>
        internal TargetSpec Narrow(CardFilter also)
        {
            var copy = (TargetSpec)MemberwiseClone();
            copy.Cards = new CardFilter(Cards?.Text ?? also.Text) { Where = (card, c) => Cards?.Matches(card, c) != false && also.Matches(card, c) };
            return copy;
        }

        /// <summary>How many targets of other modes come before those of its own mode.</summary>
        internal int Start { get; private set; }

        /// <summary>The same for a mode after others. What it says about other targets is only about those of its own mode (601.2c).</summary>
        internal TargetSpec StartingAt(int start)
        {
            var copy = (TargetSpec)MemberwiseClone();
            copy.Start = start;
            return copy;
        }

        /// <summary>For "up to one target".</summary>
        public bool IsOptional { get; internal set; }

        /// <summary>For "This ability still resolves if its target becomes illegal."</summary>
        internal bool MayBecomeIllegal { get; set; }

        /// <summary>For "for each player, target creature that player controls": it is only left out when there is none.</summary>
        internal bool IsNeededIfPossible { get; set; }

        /// <summary>
        /// For "for each player, choose target permanent that player controls", which has one of these for each seat: whether somebody sits
        /// there. Without a target for each of them, a spell cannot be cast and a triggered ability goes away.
        /// </summary>
        internal Func<EffectContext, bool> IsRequired { get; set; }

        /// <summary>
        /// For "target creature of an opponent's choice": the players of whom one chooses this target, with the targets that were chosen
        /// before it. Null when the controller of the spell or ability chooses, as usual.
        /// </summary>
        internal Func<EffectContext, IReadOnlyList<GameTarget>, IEnumerable<int>> ChosenBy { get; set; }

        /// <summary>For "target card from your graveyard chosen at random": nobody chooses it.</summary>
        internal bool IsAtRandom { get; set; }

        /// <summary>For "of an opponent's choice they control".</summary>
        internal bool OnlyOwnOfChooser { get; set; }

        /// <summary>For "X target creatures": the third of them is chosen when X is at least 3. 0 when X does not matter.</summary>
        internal int NeedsX { get; set; }

        /// <summary>For "up to X target creatures, where X is ...". Null for the X that was chosen for the cost.</summary>
        internal Amount Number { get; set; }

        /// <summary>For "divided as you choose among": the same for all of these targets. Null when nothing is divided.</summary>
        internal Division Division { get; set; }

        /// <summary>For "target creature with mana value X".</summary>
        internal bool DependsOnX { get; set; }

        /// <summary>For "if this spell was kicked, destroy target land": without the kicker there is no such target (601.2c, 702.33g). Null when it does not depend on what is paid.</summary>
        internal Condition OnlyIf { get; set; }

        /// <summary>Whether it belongs to a cost that was not chosen.</summary>
        internal bool IsUnpaid(EffectContext context) => OnlyIf?.IsMet(context) == false;

        /// <summary>Whether there is no such target: it is unpaid, or it is the fourth one when X is 3.</summary>
        internal bool IsLeftOut(EffectContext context) => IsUnpaid(context) || (NeedsX > 0 && NeedsX > (Number?.Evaluate(context) ?? context.X));

        /// <summary>For "up to X" and "any number of": the player may stop here even though X allows more.</summary>
        internal bool CanStop { get; set; }

        /// <summary>False when it may be the same target as another one, because the text says "target" again.</summary>
        public bool IsDistinct { get; internal set; }

        /// <summary>
        /// Which of the targets it has to differ from: this one and those after it. In "deals damage to any target. Tap two target permanents",
        /// the second word "target" may choose the first one again (601.2c).
        /// </summary>
        internal int DistinctFrom { get; set; }

        /// <summary>For "that each have a different mana value": none of the other targets may have the same.</summary>
        internal bool HasOwnManaValue { get; set; }

        /// <summary>For "with different names": none of the other targets may have the same.</summary>
        internal bool HasOwnName { get; set; }

        /// <summary>For "controlled by different players": none of the other targets may have the same controller.</summary>
        internal bool HasOwnController { get; set; }

        /// <summary>For "that share a card type": the targets have one that all of them are.</summary>
        internal bool SharesCardType { get; set; }

        /// <summary>For "that share a creature type".</summary>
        internal bool SharesCreatureType { get; set; }

        /// <summary>Whether it depends on the other targets which ones can be chosen.</summary>
        internal bool HasToFit => HasOwnManaValue || HasOwnController || SharesCardType || SharesCreatureType || FitsAfter != null;

        /// <summary>For "any number of target creatures with equal toughness".</summary>
        internal bool SharesToughness { get; set; }

        /// <summary>For "with total power 10 or less".</summary>
        internal TargetTotal Total { get; set; }

        /// <summary>For "target artifact card in that player's graveyard": what the targets before it say about this one. Null for nothing.</summary>
        internal Func<GameTarget, IReadOnlyList<GameTarget>, GameState, bool> FitsAfter { get; set; }

        /// <summary>Whether this target goes together with the ones that were chosen before it.</summary>
        internal bool GoesWith(GameTarget target, IEnumerable<GameTarget> before, EffectContext context)
        {
            var own = before.Skip(Start).ToList();
            return GoesWith(target, own, context.State) && FitsAfter?.Invoke(target, own, context.State) != false && (Total == null || Total.Allows(target, own, context));
        }

        private bool GoesWith(GameTarget target, IEnumerable<GameTarget> before, GameState state) => (!IsDistinct || !before.Skip(DistinctFrom).Contains(target)) &&
            (!HasOwnManaValue || !(target.CardId is int id) || before.All(b => !(b.CardId is int other) || state.GetCard(other).ManaValue != state.GetCard(id).ManaValue)) &&
            (!HasOwnName || !(target.CardId is int own) || CardNames.IsNew(state.GetCard(own), before.Where(b => b.CardId != null).Select(b => state.GetCard(b.CardId.Value)))) &&
            (!HasOwnController || !(target.CardId is int mine) || before.All(b => !(b.CardId is int other) || state.GetCard(other).ControllerId != state.GetCard(mine).ControllerId)) &&
            (!SharesCardType || !(target.CardId is int one) || before.All(b => !(b.CardId is int other) || CardTypesOf(state.GetCard(other)).Intersect(CardTypesOf(state.GetCard(one))).Any())) &&
            (!SharesCreatureType || !(target.CardId is int first) || before.All(b => !(b.CardId is int other) || LibraryPiles.Share(state.GetCard(first).Effective, state.GetCard(other).Effective, "creature type"))) &&
            (!SharesToughness || !(target.CardId is int single) || before.All(b => !(b.CardId is int other) || state.GetCard(other).Toughness == state.GetCard(single).Toughness));

        private static IEnumerable<string> CardTypesOf(CardInstance card) => new[] { "Artifact", "Battle", "Creature", "Enchantment", "Land", "Planeswalker" }.Where(card.Effective.HasType);

        public static TargetSpec AnyTarget =>
            new TargetSpec("any target", new CardFilter("any target", "Creature", "Planeswalker", "Battle")) { Players = Side.Any };

        public static TargetSpec Player => new TargetSpec("target player", null) { Players = Side.Any };
        public static TargetSpec Opponent => new TargetSpec("target opponent", null) { Players = Side.Opponent };
        public static TargetSpec Creature => new TargetSpec("target creature", CardFilter.Creature);
        public static TargetSpec YourCreature => new TargetSpec("target creature you control", CardFilter.YourCreatures);
        public static TargetSpec Permanent => new TargetSpec("target permanent", new CardFilter("permanent"));

        public static TargetSpec Spell(string text = "target spell", params string[] anyOf) =>
            new TargetSpec(text, new CardFilter("spell", anyOf), ZoneType.Stack);
    }

    /// <summary>
    /// Decides what may be targeted. It is asked when a target is chosen and again when the spell or ability
    /// resolves, so both follow the same rules.
    /// </summary>
    internal static class Targeting
    {
        /// <returns>Why this is not a legal target, or null when it is.</returns>
        public static string GetError(TargetSpec spec, GameTarget target, EffectContext context) =>
            FindError(spec, target, context) ?? (target.IsNone || context.CanPayWithTarget?.Invoke(target) != false ? null : $"You cannot pay the mana to target {GetName(context.State, target)}.");

        private static string GetName(GameState state, GameTarget target) => target.PlayerId is int playerId ? state.GetPlayer(playerId).Name
            : target.CardId is int id ? state.GetCard(id).Name : state.Stack.First(i => i.Kind == StackItemKind.Ability && i.Id == target.AbilityId).Name;

        private static string FindError(TargetSpec spec, GameTarget target, EffectContext context)
        {
            var state = context.State;
            if (target.IsNone) return (spec.IsOptional && (spec.NeedsX == 0 || spec.CanStop)) || spec.IsLeftOut(context) ? null : $"Choose {spec.Text}.";
            // On the stack there are as many targets as were chosen, whatever became of the number since then (608.2b).
            if (context.TargetsOf == null && spec.IsUnpaid(context)) return $"{Wording.Capitalize(spec.Text)} is only chosen when the cost for it is paid.";
            if (context.TargetsOf == null && spec.IsLeftOut(context)) return $"X is {spec.Number?.Evaluate(context) ?? context.X}, so there are not that many targets.";
            if (target.PlayerId is int playerId)
            {
                if (playerId < 0 || playerId >= state.Players.Count || state.GetPlayer(playerId).HasLost) return "A target does not exist.";
                var isRightSide = spec.Players == Side.Any || (spec.Players != null && (playerId == context.ControllerId) == (spec.Players == Side.You));
                if (!isRightSide || spec.PlayersWho?.Invoke(state.GetPlayer(playerId), context) == false) return $"{state.GetPlayer(playerId).Name} is not {spec.Text}.";
                var player = state.GetPlayer(playerId);
                if (player.HasKeyword(Keyword.Shroud)) return $"{player.Name} has shroud.";
                if (playerId != context.ControllerId && !IgnoresHexproof(context, null))
                {
                    if (player.HasKeyword(Keyword.Hexproof)) return $"{player.Name} has hexproof.";
                    if (player.HasQualityKeyword(Keyword.HexproofFrom, context.Source)) return $"{player.Name} has hexproof from {context.Source.Name}.";
                }
                return player.IsProtectedFrom(context.Source) ? $"{player.Name} has protection from {context.Source.Name}." : null;
            }
            if (target.AbilityId is int abilityId)
            {
                var item = state.Stack.FirstOrDefault(i => i.Id == abilityId && i.Kind == StackItemKind.Ability);
                if (item == null || spec.Abilities?.Invoke(item, context) != true) return $"That is not {spec.Text}.";
                if (item == context.TargetsOf) return $"{item.Name} cannot target itself.";
                return context.CanPayWithTarget?.Invoke(target) == false ? $"You cannot pay the mana to target {item.Name}." : null;
            }

            if (!state.TryGetCard(target.CardId.Value, out var card)) return "A target does not exist.";
            // A spell on the stack is no legal target for itself (115.5).
            if (card.Zone == ZoneType.Stack && context.TargetsOf?.Kind == StackItemKind.Spell && context.TargetsOf.SourceCardId == card.InstanceId) return $"{card.Name} cannot target itself.";
            if (card.Zone == ZoneType.Stack && spec.AlsoSpells != null) return spec.AlsoSpells.Matches(card, context) ? null : $"{card.Name} is not {spec.Text}.";
            if (card.Zone == ZoneType.Exile && spec.AlsoInExile != null) return spec.AlsoInExile.Matches(card, context) ? null : $"{card.Name} is not {spec.Text}.";
            if (card.Zone == ZoneType.Graveyard && spec.AlsoInGraveyards != null) return spec.AlsoInGraveyards.Matches(card, context) ? null : $"{card.Name} is not {spec.Text}.";
            if (spec.Cards == null || card.Zone != spec.Zone || !spec.Cards.Matches(card, context)) return $"{card.Name} is not {spec.Text}.";
            return card.Zone == ZoneType.Battlefield ? GetProtectionError(card, context) ?? GetPriceError(card, context) : null;
        }

        /// <summary>"Spells your opponents cast that target this creature cost an additional 3 life to cast."</summary>
        internal static int GetPrice(CardInstance card, EffectContext context) =>
            context.State.FindRules(RuleType.TargetingCostsLife).Where(r => r.Source == card && r.ControllerId != context.ControllerId).Sum(r => r.Ability.Rule.Number);

        private static string GetPriceError(CardInstance card, EffectContext context) =>
            context.IsAnnouncing && !context.State.GetPlayer(context.ControllerId).CanPayLife(GetPrice(card, context)) ? $"You cannot pay the life to target {card.Name}." : null;

        /// <summary>Hexproof does not count for this creature or, without one, for opponents themselves.</summary>
        private static bool IgnoresHexproof(EffectContext context, CardInstance card) => context.State.FindRules(RuleType.IgnoresHexproof).Any(r =>
            (r.Ability.Rule.Player == Side.Any || r.ControllerId == context.ControllerId) && (card == null ? r.Ability.Rule.AlsoPlayers : r.Fits(r.Ability.Rule.Cards, card)));

        /// <summary>Whether a spell chooses its targets, and not an ability.</summary>
        private static bool IsBySpell(EffectContext context) => (context.TargetsOf ?? context.Item) is StackItem item ? item.Kind == StackItemKind.Spell : context.IsAnnouncing;

        /// <summary>Hexproof, shroud and protection.</summary>
        private static string GetProtectionError(CardInstance card, EffectContext context)
        {
            var source = context.Source;
            if (card.HasKeyword(Keyword.Shroud)) return $"{card.Name} has shroud.";
            if (card.ControllerId != context.ControllerId && !IgnoresHexproof(context, card))
            {
                if (card.HasKeyword(Keyword.Hexproof)) return $"{card.Name} has hexproof.";
                if (card.HasKeyword(Keyword.HexproofFrom + Keyword.Abilities) && !IsBySpell(context)) return $"{card.Name} has hexproof from abilities.";
                if (card.HasQualityKeyword(Keyword.HexproofFrom, source)) return $"{card.Name} has hexproof from {source.Name}.";
            }
            var ban = context.State.FindRules(RuleType.CannotBeTargeted).FirstOrDefault(r => RuleChange.IsAbout(r.Ability.Rule.Player, r.ControllerId, context.ControllerId) && r.Fits(r.Ability.Rule.Cards, card) && r.Fits(r.Ability.Rule.OtherCards, source) &&
                (!r.Ability.Rule.OnlyBySpells || IsBySpell(context)));
            if (ban.Source != null) return $"{card.Name} can't be the target of {source.Name}.";
            return card.IsProtectedFrom(source) ? $"{card.Name} has protection from {source.Name}." : null;
        }

        public static IEnumerable<GameTarget> GetLegalTargets(TargetSpec spec, EffectContext context, IReadOnlyList<GameTarget> chosen = null)
        {
            var players = spec.Players == null
                ? Enumerable.Empty<GameTarget>()
                : context.State.TurnOrderFrom(context.ControllerId).Select(p => GameTarget.Player(p.PlayerId));
            var cards = spec.Cards == null
                ? Enumerable.Empty<GameTarget>()
                : spec.Cards.FindIn(spec.Zone, context).Select(c => GameTarget.Card(c.InstanceId));
            var abilities = spec.Abilities == null ? Enumerable.Empty<GameTarget>()
                : context.State.Stack.Where(i => i.Kind == StackItemKind.Ability).Select(i => GameTarget.Ability(i.Id));
            if (spec.AlsoSpells != null) cards = cards.Concat(spec.AlsoSpells.FindIn(ZoneType.Stack, context).Select(c => GameTarget.Card(c.InstanceId)));
            if (spec.AlsoInExile != null) cards = cards.Concat(spec.AlsoInExile.FindIn(ZoneType.Exile, context).Select(c => GameTarget.Card(c.InstanceId)));
            if (spec.AlsoInGraveyards != null) cards = cards.Concat(spec.AlsoInGraveyards.FindIn(ZoneType.Graveyard, context).Select(c => GameTarget.Card(c.InstanceId)));
            return players.Concat(cards).Concat(abilities).Where(t => GetError(spec, t, context) == null &&
                                                    (chosen == null || spec.GoesWith(t, chosen, context)));
        }

        /// <summary>True when every target that is not optional can be chosen.</summary>
        public static bool CanChooseAll(IReadOnlyList<TargetSpec> specs, EffectContext context)
        {
            for (var i = 0; i < specs.Count; i++)
            {
                // "X target creatures" are needed as soon as it is known how many there are.
                var isNeeded = !specs[i].IsOptional || specs[i].IsRequired?.Invoke(context) == true || (specs[i].Number != null && !specs[i].CanStop && !specs[i].IsNeededIfPossible && !specs[i].IsLeftOut(context));
                if (!isNeeded || specs[i].IsUnpaid(context)) continue;
                // Distinct targets with the same wording share one pool, so it has to be large enough for all of them.
                var needed = specs[i].IsDistinct ? specs.Take(i + 1).Count(s => s.Text == specs[i].Text && s.Start == specs[i].Start) : 1;
                if (GetLegalTargets(specs[i], context).Take(needed).Count() < needed) return false;
            }
            return CanChooseRest(specs, new List<GameTarget>(), context);
        }

        /// <summary>
        /// Whether what is left can still be chosen: "two target creatures that share a creature type" needs a pair, so that
        /// a creature that shares its types with no other is never offered.
        /// </summary>
        internal static bool CanChooseRest(IReadOnlyList<TargetSpec> specs, IReadOnlyList<GameTarget> chosen, EffectContext context)
        {
            if (!specs.Skip(chosen.Count).Any(s => s.HasToFit && !s.IsOptional)) return true;
            var spec = specs[chosen.Count];
            if (spec.IsOptional || spec.IsUnpaid(context)) return CanChooseRest(specs, chosen.Append(GameTarget.None).ToList(), context);
            return GetLegalTargets(spec, context, chosen).ToList().Any(t => CanChooseRest(specs, chosen.Append(t).ToList(), context));
        }

        /// <summary>
        /// Whoever names fewer targets than "any number of" or "X" allows does not have to spell out the rest, and nobody has to say that there is none
        /// for a cost that is not paid.
        /// </summary>
        internal static List<GameTarget> FillUp(IReadOnlyList<TargetSpec> specs, IReadOnlyList<GameTarget> targets, EffectContext context)
        {
            var all = targets.ToList();
            for (var i = 0; i < specs.Count && all.Count < specs.Count; i++)
            {
                if (specs[i].IsUnpaid(context) ? i >= all.Count || !all[i].IsNone : i >= all.Count && specs[i].IsOptional) all.Insert(i, GameTarget.None);
            }
            return all;
        }

        /// <summary>Checks a complete list of targets, one per specification.</summary>
        public static string GetError(IReadOnlyList<TargetSpec> specs, IReadOnlyList<GameTarget> targets, EffectContext context)
        {
            if (targets.Count != specs.Count) return $"It needs {Wording.Count(specs.Count, "target")}, not {targets.Count}.";
            for (var i = 0; i < specs.Count; i++)
            {
                var error = GetError(specs[i], targets[i], context);
                if (targets[i].IsNone && specs[i].IsNeededIfPossible && GetLegalTargets(specs[i], context, targets.Take(i).ToList()).Any()) error = $"It needs {specs[i].Text}.";
                if (error != null) return error;
                if (!targets[i].IsNone && !specs[i].GoesWith(targets[i], targets.Take(i), context)) return specs[i].Total != null || specs[i].FitsAfter != null ? $"Choose {specs[i].Text}." : specs[i].HasOwnManaValue ? "Choose targets with different mana values." : specs[i].HasOwnController ? "Choose targets of different players." : specs[i].SharesCardType ? "Choose targets that share a type." : "Choose different targets.";
            }
            return null;
        }
    }

    /// <summary>What the targets of one group may have together: "any number of target creature cards with total power 10 or less".</summary>
    internal sealed class TargetTotal
    {
        private readonly int _first;
        private readonly Amount _most;
        private readonly bool _isPower;

        /// <param name="first">The number of the first target of the group.</param>
        /// <param name="most">What they may have together.</param>
        /// <param name="isPower">Whether it is about power, and not about mana value.</param>
        public TargetTotal(int first, Amount most, bool isPower)
        {
            _first = first;
            _most = most;
            _isPower = isPower;
        }

        public bool Allows(GameTarget target, IEnumerable<GameTarget> before, EffectContext context) =>
            before.Skip(_first).Append(target).Where(t => t.CardId != null).Sum(t => Find(context.State.GetCard(t.CardId.Value))) <= _most.Evaluate(context);

        private int Find(CardInstance card) => !_isPower ? card.ManaValue : card.Zone == ZoneType.Battlefield ? card.Power : card.Face.Power;
    }
}

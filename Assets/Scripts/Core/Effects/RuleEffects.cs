using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"Your opponents can't cast spells this turn.": changes the rules of the game for a while.</summary>
    internal sealed class ChangeRules : SimpleEffect
    {
        private readonly IReadOnlyList<StaticAbility> _abilities;
        private readonly Duration _duration;
        internal IReadOnlyList<StaticAbility> Abilities => _abilities;

        public ChangeRules(IReadOnlyList<StaticAbility> abilities, Duration duration)
        {
            _abilities = abilities;
            _duration = duration;
        }

        protected override void Apply(EffectContext context)
        {
            var limit = new PlayLimit { Left = 1 };
            foreach (var ability in _abilities)
            {
                var now = ability.Rule?.IsForOneCard == true ? new StaticAbility(ability.Text) { Rule = ability.Rule.WithLimit(limit), Condition = ability.Condition } : ability;
                context.Game.AddRule(context.Source, context.ControllerId, now, _duration);
            }
        }
    }

    /// <summary>"You may play that card this turn."</summary>
    internal sealed class AllowPlaying : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly Duration _duration;

        public AllowPlaying(CardSet cards, Duration duration)
        {
            _cards = cards;
            _duration = duration;
        }

        /// <summary>Who may play them. Usually the controller of the effect.</summary>
        public PlayerSet Who { get; set; } = PlayerSet.You;

        /// <summary>For "cast": lands stay where they are.</summary>
        public bool OnlySpells { get; set; }
        internal bool OnlyLands { get; set; }

        // For airbend, foretell and plot.
        internal ManaCost InsteadOfMana { get; set; }
        internal string Name { get; set; }

        /// <summary>For flashback with a cost like the mana cost: no other cost can take the place of the mana cost as well. (118.9a)</summary>
        internal bool IsInsteadOfMana { get; set; }
        internal bool IsSorcerySpeed { get; set; }

        /// <summary>For warp: not in the turn in which it is given.</summary>
        public bool IsForLaterTurns { get; set; }

        // Sentences after the permission can add these.
        public ManaUse Spends { get; set; }
        public bool ExilesAfterwards { get; set; }
        internal bool GoesUnderLibrary { get; set; }
        public bool IsFree { get; set; }

        /// <summary>For "pay life equal to its mana value rather than pay its mana cost".</summary>
        public bool PaysLifeInstead { get; set; }

        /// <summary>For "you may play one of those cards": how many. Null for all of them.</summary>
        public Amount Most { get; set; }

        /// <summary>For "during any turn you attacked with a token".</summary>
        public Condition Whenever { get; set; }

        /// <summary>For "for as long as you control this creature": it ends for good when this is no longer so, and never starts when it is not so any more (611.2b).</summary>
        internal Condition AsLongAs { get; set; }

        /// <summary>Which spells can be cast, or null for all.</summary>
        public CardFilter Spells { get; set; }

        /// <summary>"A spell cast by an opponent this way costs {2} more to cast."</summary>
        internal ManaCost MoreForOpponents { get; set; }

        /// <summary>"Spells you cast this way cost {2} less to cast."</summary>
        internal Amount CostsLess { get; set; }

        /// <summary>For "by waterbending {X} rather than paying its mana cost, where X is its mana value": what else each of the cards costs. Null for nothing.</summary>
        internal Func<CardInstance, Cost> ExtraFor { get; set; }

        protected override void Apply(EffectContext context)
        {
            var limit = Most == null ? null : new PlayLimit { Left = Most.Evaluate(context) };
            if (limit?.Left < 1 || AsLongAs?.IsMet(context) == false) return;
            var isUsable = Whenever == null ? null : (Func<bool>)(() => Whenever.IsMet(context));
            var isOver = AsLongAs == null ? null : (Func<bool>)(() => !AsLongAs.IsMet(context));
            foreach (var player in Who.Find(context))
            {
                foreach (var card in _cards.Find(context).Where(c => Spells?.Matches(c, context) != false))
                {
                    context.Game.AllowPlaying(new PlayPermission
                    {
                        PlayerId = player.PlayerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = !OnlySpells, ForSpells = !OnlyLands, From = context.Source.Name, Duration = _duration,
                        Spends = Spends, ExilesAfterwards = ExilesAfterwards, GoesUnderLibrary = GoesUnderLibrary, IsFree = IsFree, InsteadOfMana = InsteadOfMana, IsInsteadOfMana = IsInsteadOfMana, Name = Name, IsSorcerySpeed = IsSorcerySpeed,
                        PaysLifeInstead = PaysLifeInstead, CostsLess = CostsLess, OnceFrom = limit == null ? null : context.Source, OnceKey = limit, IsUsable = isUsable, IsOver = isOver,
                        FirstTurn = IsForLaterTurns ? context.State.TurnNumber + 1 : 0,
                        Extra = ExtraFor?.Invoke(card) ?? (MoreForOpponents != null && player.PlayerId != context.ControllerId ? new Cost { Mana = MoreForOpponents } : null)
                    });
                }
            }
        }
    }

    /// <summary>"You may cast a spell from your hand without paying its mana cost.": it is cast in the middle of the effect.</summary>
    internal sealed class CastNow : Effect
    {
        private readonly CardSet _cards;
        private readonly CardFilter _spells;

        /// <param name="cards">The cards to choose from.</param>
        /// <param name="spells">What the spell has to be, or null for any.</param>
        public CastNow(CardSet cards, CardFilter spells = null)
        {
            _cards = cards;
            _spells = spells;
        }

        public PlayerSet Who { get; set; } = PlayerSet.You;

        /// <summary>For "any number of spells".</summary>
        public bool IsAnyNumber { get; set; }

        /// <summary>For "up to two spells". Null when the text does not say it so.</summary>
        internal Amount Most { get; set; }

        /// <summary>False for "you may cast it" without a word about its cost.</summary>
        public bool IsFree { get; set; } = true;

        // For miracle and suspend: what it costs instead, and how it counts as cast.
        internal ManaCost InsteadOfMana { get; set; }
        internal string Name { get; set; }

        /// <summary>For "That copy costs {2} less to cast."</summary>
        internal Amount CostsLess { get; set; }

        /// <summary>For "by discarding a card rather than paying its mana cost".</summary>
        internal Cost Extra { get; set; }

        /// <summary>For "If you cast a creature spell this way, it gains ...", or null.</summary>
        internal ManaGift Gift { get; set; }
        internal bool GoesUnderLibrary { get; set; }
        public bool ExilesAfterwards { get; set; }
        internal ManaUse Spends { get; set; }

        /// <summary>For "you may play it", which can also be a land.</summary>
        internal bool IncludesLands { get; set; }

        /// <summary>For "cast them if able". Only the order is up to the player then, and what still costs something.</summary>
        internal bool IsForced { get; set; }

        /// <summary>For "you may cast it transformed".</summary>
        internal bool IsTransformed { get; set; }

        /// <summary>For "by paying life equal to its mana value rather than paying its mana cost".</summary>
        internal bool PaysLifeInstead { get; set; }

        /// <summary>For "if an instant or sorcery spell cast this way would be put into your graveyard, exile it instead": which cards. Null for none.</summary>
        internal Func<CardInstance, bool> ExilesWhich { get; set; }

        /// <summary>A limit that is only known now, for "with mana value less than or equal to that damage".</summary>
        public Amount MaximumManaValue { get; set; }

        /// <summary>For "with mana value equal to": it has to be exactly that.</summary>
        internal bool IsExactManaValue { get; set; }

        /// <summary>For "any number of spells with total mana value 6 or less": what all of them may have together.</summary>
        internal Amount TotalManaValue { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // The side that is cast counts, which has a mana value of its own.
            var spells = MaximumManaValue?.Evaluate(context) is int maximum ? new CardFilter(_spells?.Text ?? "spells") { Where = (card, c) => (IsExactManaValue ? card.ManaValue == maximum : card.ManaValue <= maximum) && _spells?.Matches(card, c) != false } : _spells;
            var cards = _cards.Find(context).Select(c => (Card: c, Count: c.ZoneChangeCount)).ToList();
            var most = Most?.Evaluate(context) ?? int.MaxValue;
            var left = TotalManaValue?.Evaluate(context) ?? int.MaxValue;
            if (TotalManaValue != null)
            {
                var kind = spells;
                spells = new CardFilter(kind?.Text ?? "spells") { Where = (card, c) => card.ManaValue <= left && kind?.Matches(card, c) != false };
            }
            foreach (var player in Who.Find(context))
            {
                PlayPermission Permit(CardInstance card) => new PlayPermission
                {
                    PlayerId = player.PlayerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, CostsLess = CostsLess, IsFree = IsFree, IsForced = IsForced, PaysLifeInstead = PaysLifeInstead, ExilesAfterwards = ExilesAfterwards || ExilesWhich?.Invoke(card) == true, InsteadOfMana = InsteadOfMana, IsTransformed = IsTransformed, Name = Name, Spends = Spends, Extra = Extra, Gift = Gift, GoesUnderLibrary = GoesUnderLibrary
                };
                foreach (var land in IncludesLands ? cards.Where(c => c.Card.ZoneChangeCount == c.Count).Select(c => c.Card).ToList() : new List<CardInstance>())
                {
                    var played = new Outcome();
                    foreach (var request in context.Game.OfferLand(player.PlayerId, land.InstanceId, context.Source.Name, played)) yield return request;
                    if (played.IsSuccess) yield break;
                }
                while (most > 0)
                {
                    // The answers name the sides that can be cast: "Cast Stomp", if Bonecrusher Giant cannot be.
                    var options = cards.Where(c => c.Card.ZoneChangeCount == c.Count).Select(c => (c.Card, Sides: context.Game.FindSidesToCast(player.PlayerId, c.Card.InstanceId, Permit(c.Card), spells)))
                        .Where(c => c.Sides.Count > 0).Select(c => new ChoiceOption("Cast " + string.Join(" or ", c.Sides.Select(c.Card.NameSide).Distinct()), c.Card.InstanceId)).ToList();
                    if (options.Count == 0) break;
                    var question = IsForced ? "which spell do you cast now?" : $"cast {(IsTransformed ? context.State.GetCard(options[0].CardId.Value).NameSide(1) : "a spell")}{(IsFree ? " without paying its mana cost" : "")}?";
                    if (!IsForced) options.Add(new ChoiceOption("Cast nothing"));
                    var ask = new ChoiceRequest(ChoiceType.Card, player.PlayerId, $"{context.Source.Name}: {question}", options);
                    yield return ask;
                    if (ask.CardId == null) break;
                    var card = context.State.GetCard(ask.CardId.Value);
                    var outcome = new Outcome();
                    foreach (var request in context.Game.Cast(player.PlayerId, card.InstanceId, Permit(card), spells, outcome)) yield return request;
                    if (outcome.IsSuccess) (context.LastAmount, most, left) = (1, most - 1, left - (TotalManaValue == null ? 0 : card.ManaValue));
                    if (outcome.IsSuccess && !IsAnyNumber) break;
                    // Somebody who takes a spell back can still choose another one, but is not asked about the same one for ever.
                    if (!outcome.IsSuccess) cards.RemoveAll(c => c.Card == card);
                }
            }
        }
    }

    /// <summary>"Exile the top three cards of your library." The cards are the ones that "them" means afterwards.</summary>
    internal sealed class ExileTop : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;

        /// <summary>For "face down": nobody is told which cards they are.</summary>
        internal bool IsHidden { get; set; }

        /// <summary>For "look at" before that, or null: whoever has seen a card may go on looking at it (406.3).</summary>
        internal PlayerSet KnownTo { get; set; }

        /// <summary>For "from the bottom of your library" instead.</summary>
        internal bool FromBottom { get; set; }

        public ExileTop(PlayerSet who, Amount count)
        {
            _who = who;
            _count = count;
        }

        internal override bool IsPossible(EffectContext context) => _who.Find(context).Any(p => p.Library.Count > 0);

        protected override void Apply(EffectContext context)
        {
            var count = Math.Max(0, _count.Evaluate(context));
            var cards = _who.Find(context).SelectMany(p => FromBottom ? p.Library.Reverse().Take(count) : p.Library.Take(count)).Select(c => c.InstanceId).ToList();
            context.Selected.Clear();
            context.Pile = null;
            if (cards.Count == 0) return;
            var names = IsHidden ? $"{cards.Count} face-down {(cards.Count == 1 ? "card" : "cards")}" : string.Join(", ", cards.Select(id => context.State.GetCard(id).Name));
            context.Game.Write($"{names} {(cards.Count == 1 ? "is" : "are")} exiled.");
            if (IsHidden) context.Game.ExileFaceDown(cards, KnownTo?.Find(context).FirstOrDefault()?.PlayerId);
            else context.Game.MoveCards(cards, ZoneType.Exile);
            // For "cards exiled with this enchantment".
            if (context.Item?.SourceSnapshot != null) context.Game.LinkExiledCards(context.Item, cards, false);
            context.Selected.AddRange(cards);
            context.Pile = new LibraryPile(cards.Select(context.State.GetCard).Where(c => c.Zone == ZoneType.Exile));
        }
    }

    /// <summary>"After this phase, there is an additional combat phase."</summary>
    internal sealed class AddPhases : SimpleEffect
    {
        private readonly TurnStep[] _phases;
        private readonly string _after;

        /// <param name="after">"After this main phase" and "after this combat phase" add nothing in any other phase. "After this phase" always does.</param>
        /// <param name="phases">What begins after it.</param>
        public AddPhases(string after, params TurnStep[] phases) => (_after, _phases) = (after.ToLowerInvariant(), phases);

        protected override void Apply(EffectContext context)
        {
            var step = context.State.Step;
            if (_after.Contains("main") && step != TurnStep.PrecombatMain && step != TurnStep.PostcombatMain) return;
            if (_after.Contains("combat") && !step.IsCombat()) return;
            context.Game.AddExtraPhases(_phases);
        }
    }

    /// <summary>"It doesn't untap during its controller's next untap step."</summary>
    internal sealed class SkipUntap : SimpleEffect
    {
        private readonly CardSet _cards;
        public SkipUntap(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context)) context.Game.SkipNextUntap(card.InstanceId);
        }
    }

    /// <summary>"Exert ~": it does not untap during the next untap step of the player who does it (701.43a).</summary>
    internal sealed class Exert : SimpleEffect
    {
        private readonly CardSet _cards;
        public Exert(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context).ToList()) context.Game.Exert(card.InstanceId, context.ControllerId);
        }
    }

    /// <summary>
    /// "As this creature attacks, you may tap up to one untapped creature you control that you didn't choose to attack with ... When you do, ..."
    /// (702.154a). It is reported for "whenever this creature enlists a creature".
    /// </summary>
    internal sealed class Enlist : Effect
    {
        private readonly Effect _tapping;
        public Enlist(Effect tapping) => _tapping = tapping;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var untapped = context.State.GetPlayer(context.ControllerId).Battlefield.Where(c => c.IsCreature && !c.IsTapped).ToList();
            foreach (var request in _tapping.Run(context)) yield return request;
            foreach (var card in untapped.Where(c => c.IsTapped))
            {
                context.Game.Report(new TriggerEvent(TriggerType.Enlists) { Card = context.Source, PlayerId = context.ControllerId, Source = card, Amount = context.State.CombatsThisTurn });
            }
        }
    }

    /// <summary>"You have no maximum hand size for the rest of the game."</summary>
    internal sealed class RemoveMaximumHandSize : SimpleEffect
    {
        protected override void Apply(EffectContext context) => context.Game.RemoveMaximumHandSize(context.ControllerId);
    }

    /// <summary>"You get an emblem with ..."</summary>
    internal sealed class CreateEmblem : SimpleEffect
    {
        private readonly CardDefinition _emblem;
        public CreateEmblem(CardDefinition emblem) => _emblem = emblem;
        public PlayerSet Who { get; set; } = PlayerSet.You;

        protected override void Apply(EffectContext context)
        {
            foreach (var player in Who.Find(context).ToList()) context.Game.CreateEmblem(player.PlayerId, _emblem);
        }
    }

    /// <summary>"Copy target instant or sorcery spell. You may choose new targets for the copy."</summary>
    internal sealed class CopyOnStack : Effect
    {
        private readonly Func<EffectContext, StackItem> _find;
        private readonly Amount _count;

        public CopyOnStack(Func<EffectContext, StackItem> find, Amount count = null)
        {
            _find = find;
            _count = count ?? 1;
        }

        /// <summary>Set by the sentence "You may choose new targets for the copy."</summary>
        public bool MayChooseTargets { get; set; }
        public CopyChanges Changes { get; set; }

        /// <summary>The same for changes that depend on the spell, such as "has starting loyalty X".</summary>
        internal Func<StackItem, CopyChanges> FindChanges { get; set; }

        /// <summary>For "If it's a permanent spell, the copy gains haste".</summary>
        internal bool OnlyPermanentsChange { get; set; }

        /// <summary>For "The copy targets that token." Nothing is copied when that is not there or can't be the target.</summary>
        internal Func<EffectContext, CardInstance> OnlyTarget { get; set; }

        /// <summary>What is copied, for a question. Null when it is not there.</summary>
        internal string Describe(EffectContext context) => _find(context) is StackItem item ? item.Kind == StackItemKind.Ability ? item.Name + "'s ability" : item.Name : null;

        internal override bool IsPossible(EffectContext context) => _find(context) is StackItem item && (OnlyTarget == null ||
            (OnlyTarget(context) is CardInstance aim && context.Game.CouldOnlyTarget(item, context.ControllerId, GameTarget.Card(aim.InstanceId))));

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var original = _find(context);
            var aim = OnlyTarget?.Invoke(context);
            if (original == null || (OnlyTarget != null && aim == null)) yield break;
            var changes = OnlyPermanentsChange && !context.State.GetCard(original.SourceCardId).Face.IsPermanent ? null : FindChanges?.Invoke(original) ?? Changes;
            var count = _count.Evaluate(context);
            var usual = count;
            if (count > 0 && original.Kind == StackItemKind.Spell) count += context.State.FindRules(RuleType.CopiesSpellsMore, context.Controller).Count();
            var before = context.State.Stack.Count;
            for (var i = 0; i < count; i++)
            {
                var isMore = i >= usual;
                if (isMore && context.State.Stack.Count == before) yield break;
                foreach (var request in context.Game.CopyStackItem(original, context.ControllerId, MayChooseTargets || isMore, changes, aim == null || isMore ? (GameTarget?)null : GameTarget.Card(aim.InstanceId))) yield return request;
            }
        }

        /// <summary>"Copy that spell for each other creature that the spell could target. Each copy targets a different one of those creatures."</summary>
        /// <param name="context">Whose source is the creature that has the original as its target.</param>
        /// <param name="playerId">Who gets the copies, which are about the creatures of this player.</param>
        internal static IEnumerable<ChoiceRequest> ForOthers(EffectContext context, int playerId)
        {
            if (!(context.Trigger?.Item is StackItem spell)) yield break;
            var before = context.State.Stack.Count;
            foreach (var other in context.State.GetPlayer(playerId).Battlefield.Where(o => o.IsCreature && o != context.Source).ToList())
            {
                foreach (var request in context.Game.CopyStackItem(spell, playerId, false, null, GameTarget.Card(other.InstanceId))) yield return request;
            }
            if (spell.Kind != StackItemKind.Spell) yield break;
            for (var more = context.State.FindRules(RuleType.CopiesSpellsMore, context.State.GetPlayer(playerId)).Count(); more > 0 && context.State.Stack.Count > before; more--)
            {
                foreach (var request in context.Game.CopyStackItem(spell, playerId, true)) yield return request;
            }
        }
    }

    /// <summary>"You may choose new targets for target spell." and "Change the target of target spell with a single target."</summary>
    internal sealed class Retarget : Effect
    {
        private readonly int _target;
        public Retarget(int target) => _target = target;

        /// <summary>For "change the target of that spell to ~". It only works when that is a legal target.</summary>
        public CardSet To { get; set; }

        /// <summary>For "change the target": it only stays when there is no other legal one.</summary>
        public bool MustChange { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var item = StackTargets.Find(context, _target);
            if (item == null) yield break;
            if (To == null)
            {
                foreach (var request in context.Game.ChooseNewTargets(item, context.ControllerId, MustChange)) yield return request;
                yield break;
            }
            foreach (var card in To.Find(context).Take(1)) context.Game.ChangeTarget(item, GameTarget.Card(card.InstanceId));
        }
    }

    /// <summary>"Counter target activated or triggered ability."</summary>
    internal sealed class CounterOnStack : SimpleEffect
    {
        private readonly int _target;
        public CounterOnStack(int target) => _target = target;

        protected override void Apply(EffectContext context)
        {
            if (!(StackTargets.Find(context, _target) is StackItem item)) return;
            context.TargetControllers[_target] = item.ControllerId;
            context.Game.CounterStackItem(item.Id);
        }
    }

    /// <summary>Finds spells and abilities on the stack.</summary>
    internal static class StackTargets
    {
        /// <summary>The spell or ability that is the target with this number, or null.</summary>
        public static StackItem Find(EffectContext context, int target)
        {
            if (target >= context.Targets.Count) return null;
            var chosen = context.Targets[target];
            return context.State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Ability ? i.Id == chosen.AbilityId : i.SourceCardId == chosen.CardId);
        }

        /// <summary>Who controls it, for "counter target spell or ability unless its controller pays {3}", or did so before it was countered.</summary>
        public static int? FindController(EffectContext context, int target) =>
            Find(context, target) is StackItem item ? item.ControllerId : context.TargetControllers.TryGetValue(target, out var id) ? id : (int?)null;

        /// <summary>The spell that has just been cast, for "copy that spell". It can still be copied after it has left the stack.</summary>
        public static StackItem OfTrigger(EffectContext context) => context.Trigger?.Item;

        /// <summary>For "copy this spell": the spell itself, also when an ability of it does it that triggered as it was cast.</summary>
        public static StackItem ThisSpell(EffectContext context) =>
            context.Item?.Kind == StackItemKind.Ability && context.Trigger?.Item != null ? context.Trigger.Item : context.Item;

        /// <summary>Whether it targets a permanent or a player, and not only a spell or a card in a graveyard. A permanent that has left since then counts as well.</summary>
        public static bool HasPermanentOrPlayer(StackItem item, GameState state) => item.Targets.Where((t, i) => t.PlayerId != null ||
            (t.CardId is int id && (state.GetCard(id).Zone == ZoneType.Battlefield || (item.TargetSpecs[i].Zone == ZoneType.Battlefield && item.TargetSpecs[i].AlsoInGraveyards == null)))).Any();

        public static bool HasSingleTarget(StackItem item) => item.Targets.Count(t => !t.IsNone) == 1;
    }
}

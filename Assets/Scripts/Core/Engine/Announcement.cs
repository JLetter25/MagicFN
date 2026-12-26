using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// A spell or ability on its way to the stack, with everything that has been chosen for it so far. The rules
    /// check uses it to find out whether any way through all the choices exists, and the engine to ask for them.
    /// </summary>
    internal sealed partial class Announcement
    {
        private Announcement(GameState state, PlayerState player, CardInstance card, Ability ability, CardSnapshot snapshot = null)
        {
            State = state;
            Player = player;
            Card = card;
            Ability = ability;
            Context = new EffectContext(state, card, player.PlayerId, snapshot) { Origin = (snapshot?.Looks ?? card.Effective).FindOrigin(ability), Giver = ability?.Giver };
        }

        /// <param name="state">The game.</param>
        /// <param name="player">Who casts it.</param>
        /// <param name="card">Wherever it is now.</param>
        /// <param name="faceIndex">The face to cast.</param>
        /// <param name="option">An alternative or optional cost, or null for just the mana cost.</param>
        /// <param name="tapsForMana">Whether permanents are tapped for mana that is not in the pool.</param>
        /// <param name="permission">What allows the card to be cast from where it is, or in an unusual way. Null for the normal rules.</param>
        public static Announcement ForSpell(GameState state, PlayerState player, CardInstance card, int faceIndex, CastingOption option, bool tapsForMana, PlayPermission permission = null)
        {
            var face = card.GetFace(faceIndex);
            var behavior = face.Behavior;
            var spell = new Announcement(state, player, card, option?.Ability ?? behavior.Spell)
            {
                Face = face,
                FaceIndex = faceIndex,
                Option = option,
                Permission = permission,
                Costs = new[] { behavior.AdditionalCost }.Concat(option?.Parts.Select(p => p.Extra) ?? Enumerable.Empty<Cost>()).Append(permission?.Extra).SelectMany(WithAlso).ToList(),
                Tax = ActionRules.GetCommanderTax(state, player.PlayerId, card.InstanceId),
                TapsForMana = tapsForMana,
                _leastX = behavior.MinimumX
            };
            if (behavior.PaysLifeForTax && spell.Tax > 0)
            {
                // The tax is 2 each time, and so is the life.
                spell.Costs = spell.Costs.Concat(new[] { new Cost { Life = spell.Tax } }).ToList();
                spell.Tax = 0;
            }
            spell.Context.IsAnnouncing = true;
            spell.Context.AnnouncedFaceIndex = faceIndex;
            spell.Context.AnnouncedOption = () => spell.NamesOfOptions;
            spell.Context.AnnouncedTimes = name => spell.FindTimesPaid().TryGetValue(name, out var times) ? times : 0;
            var mana = permission?.InsteadOfMana ?? option?.InsteadOfMana ?? face.ManaCost;
            if (option?.IsWithoutMana == true || permission?.IsFree == true) mana = ManaCost.Parse("{0}");
            if ((permission?.PaysLifeInstead == true || permission?.PaysEnergyInstead == true) && face.ManaCost != null)
            {
                spell.Costs = spell.Costs.Concat(new[] { permission.PaysLifeInstead ? new Cost { Life = face.ManaCost.ManaValue } : new Cost { Energy = face.ManaCost.ManaValue } }).ToList();
                mana = ManaCost.Parse("{0}");
            }
            if (mana != null) spell.ApplyCostChanges(mana);
            spell.Mana = PayAsAllowed(spell.Mana, state, player, r => !r.Ability.Rule.ForAbilities &&
                r.Ability.Rule.Cards?.MatchesSpell(card, faceIndex, new EffectContext(state, r.Source, r.ControllerId)) != false, permission?.Spends ?? ManaUse.AsItIs);
            spell.Context.IsXOpen = spell.HasX;
            return spell;
        }

        public static Announcement ForActivated(GameState state, PlayerState player, CardInstance card, ActivatedAbility ability, bool tapsForMana)
        {
            var used = new Announcement(state, player, card, ability)
            {
                Costs = WithAlso(ability.Cost).ToList(),
                Mana = ability.Cost.Mana ?? ManaCost.Parse("{0}"),
                TapsForMana = tapsForMana
            };
            used._extraGeneric = -(ability.CostsLess?.Evaluate(used.Context) ?? 0);
            if (ability.IsPowerUp && card.Face.ManaCost is ManaCost own && state.HasEnteredThisTurn(card)) used.Mana = used.TakeOff(used.Mana, own, false);
            if (ability.CostsLessIf is (ManaCost lessIf, Condition so) && so.IsMet(used.Context)) used.Mana = used.TakeOff(used.Mana, lessIf, false);
            if (ability.CostsLessForTarget != null) used.AddTargetReduction(target => ability.CostsLessForTarget(target, used.Context));
            if (ability.CostsLessForTwo is (CardFilter two, int lessForTwo)) used.AddReductionForTwo(target => two.Matches(target, used.Context), lessForTwo);
            used.ChangeAbilityCost(ability, r => true);
            used.Context.IsXOpen = used.HasX;
            return used;
        }

        /// <summary>Applies what other cards change about the mana for an ability.</summary>
        /// <param name="ability">The ability, or null for a <see cref="ManaOption"/>. That is an activated ability like any other (605.3).</param>
        /// <param name="countsFirst">Whether a rule that is only for the first ability of a turn can be for this one.</param>
        private void ChangeAbilityCost(ActivatedAbility ability, Func<ActiveStatic, bool> countsFirst)
        {
            // What names a kind of abilities, such as equip, never means a mana ability.
            bool Fits(RuleChange rule, bool isForAny) => rule.OnlyAbilities == null ? isForAny || ability?.IsNoAbility != true : ability != null && rule.OnlyAbilities(ability);
            if (State.FindRules(RuleType.PaysLifeForBlack, Player).Any()) Mana = Mana.WithPhyrexianBlack();
            Mana = PayAsAllowed(Mana, State, Player, r => !r.Ability.Rule.ForSpells && Fits(r.Ability.Rule, !r.Ability.Rule.ForAbilities) && r.Fits(r.Ability.Rule.Cards, Card));
            foreach (var rule in State.FindRules(RuleType.AbilitiesCostLess, Player).Where(r => r.Fits(r.Ability.Rule.Cards, Card) && Fits(r.Ability.Rule, false) &&
                (!r.Ability.Rule.OnlyEquip || ability?.IsEquip == true) && (!r.Ability.Rule.IsForFirst || countsFirst(r))))
            {
                var ruleContext = new EffectContext(State, rule.Source, rule.ControllerId);
                if (rule.Ability.Rule.IfTarget is CardFilter target)
                {
                    var amount = rule.Ability.Rule.Amount;
                    AddTargetReduction(c => c.Zone == ZoneType.Battlefield && target.Matches(c, ruleContext) ? amount.Evaluate(ruleContext) : 0);
                    continue;
                }
                if (rule.Ability.Rule.IsFree)
                {
                    // Only the first ability of this kind in a turn.
                    if (State.History.Any(e => e.Type == TriggerType.ActivatesAbility && e.PlayerId == Player.PlayerId && e.Item?.Ability is ActivatedAbility other &&
                        (rule.Ability.Rule.OnlyEquip ? other.IsEquip : rule.Ability.Rule.OnlyAbilities?.Invoke(other) != false))) continue;
                    Mana = ManaCost.Parse("{0}");
                    _extraGeneric = 0;
                    break;
                }
                // One mana has to be left, but not necessarily a generic one. With X, that is only known once X is.
                if (rule.Ability.Rule.LeavesOneMana) _leavesOneMana = true;
                _extraGeneric -= rule.Ability.Rule.Amount.Evaluate(ruleContext);
            }
        }

        /// <summary>The same cost, with all the mana that the player may spend on it. What allows the most counts.</summary>
        private static ManaCost PayAsAllowed(ManaCost mana, GameState state, PlayerState player, Func<ActiveStatic, bool> fits, ManaUse least = ManaUse.AsItIs)
        {
            var rules = state.FindRules(RuleType.SpendsManaAsAnyColor, player).Where(fits).Select(r => r.Ability.Rule).ToList();
            return mana?.PaidWith(rules.Select(r => r.Spends).Append(least).Max(), rules.Where(r => r.SpendsOnly != null).Select(r => r.SpendsOnly.Value).ToList());
        }

        /// <summary>The cost and all that has to be paid with it.</summary>
        private static IEnumerable<Cost> WithAlso(Cost cost)
        {
            for (; cost != null; cost = cost.Also) yield return cost;
        }

        /// <summary>For a cost that a player may pay while something resolves.</summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who pays.</param>
        /// <param name="source">What asks for it.</param>
        /// <param name="cost">What there is to pay.</param>
        /// <param name="tapsForMana">Whether lands may be tapped for it.</param>
        /// <param name="taken">Cards that another payment at the same time already needs.</param>
        public static Announcement ForPayment(GameState state, PlayerState player, CardInstance source, Cost cost, bool tapsForMana = false, IReadOnlyCollection<int> taken = null) =>
            new Announcement(state, player, source, null)
            {
                Costs = WithAlso(cost).ToList(),
                // Rules about spells or abilities do not count for what is paid while something resolves.
                Mana = PayAsAllowed(cost.Mana ?? ManaCost.Parse("{0}"), state, player, r => !r.Ability.Rule.ForSpells && !r.Ability.Rule.ForAbilities),
                IsOnlyPayment = true,
                TapsForMana = tapsForMana,
                Taken = taken ?? Array.Empty<int>()
            };

        /// <summary>What a mana ability costs besides tapping or sacrificing its source, with what other cards change about it.</summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who uses it.</param>
        /// <param name="source">The permanent.</param>
        /// <param name="option">The mana ability.</param>
        /// <param name="begun">The permanent whose ability is paid for with the mana, or null. That was begun first, so what is only for the first ability of a turn is for that one.</param>
        /// <param name="countsFirst">False to leave out what is only for the first ability of a turn.</param>
        /// <param name="tapsForMana">Whether permanents are tapped for its price. That is so for what a player uses in the middle of a payment.</param>
        internal static Announcement ForMana(GameState state, PlayerState player, CardInstance source, ManaOption option, CardInstance begun = null, bool countsFirst = true, bool tapsForMana = false)
        {
            var used = new Announcement(state, player, source, null)
            {
                Costs = WithAlso(option.Extra).Concat(option.LifeCost > 0 ? new[] { new Cost { Life = option.LifeCost } } : Array.Empty<Cost>()).ToList(),
                Mana = option.Cost ?? ManaCost.Parse("{0}"),
                IsOnlyPayment = true,
                // What an emblem offers, as after Channel, is no ability that somebody activates.
                IsForMana = !source.IsEmblem,
                TapsForMana = tapsForMana,
                // What is tapped for {T} cannot be the other permanent that is tapped as well, and it cannot make mana for its own price.
                Taken = (option.TapsSource && option.Extra?.TapCount > 0) || option.SacrificesSource ? new[] { source.InstanceId } : Array.Empty<int>(),
                Reserved = option.TapsSource ? new[] { source } : Array.Empty<CardInstance>()
            };
            if (option.Cost != null) used.ChangeAbilityCost(null, r => countsFirst && !IsTakenBy(begun, r));
            return used;
        }

        /// <summary>Whether "the first ability of an artifact you activate each turn" is the one that is being paid for.</summary>
        private static bool IsTakenBy(CardInstance begun, ActiveStatic rule) => begun != null && rule.Fits(rule.Ability.Rule.Cards, begun);

        /// <summary>Whether the first mana ability of a turn that is used now would cost less.</summary>
        internal static bool IsFirstCheaper(GameState state, PlayerState player, CardInstance begun) =>
            state.FindRules(RuleType.AbilitiesCostLess, player).Any(r => r.Ability.Rule.IsForFirst && r.Ability.Rule.IfTarget == null && !IsTakenBy(begun, r));

        /// <summary>The ways to pay for a mana ability: with mana alone, or with life for some of it.</summary>
        internal IEnumerable<ManaPrice> FindPrices(int x = 0) => Enumerable.Range(0, Mana.PhyrexianCount + 1).Where(n => CanPayLife(Costs.Sum(c => GetLife(c, x)) + n * ManaCost.LifePerPhyrexianSymbol)).Select(n => new ManaPrice(Mana, GetTerms(x, n)));

        /// <summary>The mana that it costs now, without X, as it is written on a card.</summary>
        internal ManaCost FindPriceNow() => FindExtra(0) is var extra && extra < 0 ? Mana.Minus(ManaCost.Parse($"{{{-extra}}}")) : extra == 0 ? Mana : Mana.Plus(ManaCost.Parse($"{{{extra}}}"));

        /// <summary>Keeps to the mana that the automatic payment has chosen for a mana ability, if that is what it costs.</summary>
        internal void PlanPayment(ManaChoices choices)
        {
            PhyrexianPaidWithLife = choices.PaidWithLife;
            var pool = new ManaPool();
            foreach (var unit in choices.Price) pool.Add(unit);
            if (Mana.TryPay(pool, GetTerms(0, PhyrexianPaidWithLife), out var payment) && payment.Count == choices.Price.Count) _planned = choices.Price;
        }

        /// <param name="state">The game.</param>
        /// <param name="player">Who controls it.</param>
        /// <param name="card">The card with the ability.</param>
        /// <param name="ability">What triggered.</param>
        /// <param name="snapshot">The card as it was at that moment, because it may have left since.</param>
        /// <param name="happened">What set it off, for targets such as "with lesser mana value".</param>
        public static Announcement ForTriggered(GameState state, PlayerState player, CardInstance card, TriggeredAbility ability, CardSnapshot snapshot, TriggerEvent happened)
        {
            var announcement = new Announcement(state, player, card, ability, snapshot);
            announcement.Context.SetTrigger(happened);
            return announcement;
        }

        public GameState State { get; }
        public PlayerState Player { get; }
        public CardInstance Card { get; }

        /// <summary>Null for permanent spells and for spells the engine does not know.</summary>
        public Ability Ability { get; }
        public EffectContext Context { get; }

        /// <summary>Null for abilities.</summary>
        public CardCharacteristics Face { get; private set; }
        public int FaceIndex { get; private set; }
        public CastingOption Option { get; private set; }
        public PlayPermission Permission { get; private set; }

        /// <summary>Everything to pay besides <see cref="Mana"/>, which already contains their mana parts.</summary>
        public IReadOnlyList<Cost> Costs
        {
            get => _times.Count == 0 ? _costs : _costs.Select(c => Option.Repeated.FirstOrDefault(p => p.Extra == c) is CastingOption part && GetTimes(part) > 1 ? c.Times(GetTimes(part)) : c).ToList();
            internal set => _costs = value;
        }
        private IReadOnlyList<Cost> _costs = Array.Empty<Cost>();

        /// <summary>Null when there is no way to pay, as for a card without a mana cost.</summary>
        public ManaCost Mana
        {
            get => AddStrive(AddRepeats(AddModeCosts(TakeOffForTarget(_mana), Modes)));
            private set => _mana = value;
        }
        private ManaCost _mana;

        private readonly Dictionary<CastingOption, int> _times = new Dictionary<CastingOption, int>();

        /// <summary>How often this part of the option is paid, for multikicker and the like. Once is part of the mana already.</summary>
        private int GetTimes(CastingOption part) => _times.TryGetValue(part, out var times) ? times : 1;

        public void SetTimes(CastingOption part, int times) => _times[part] = times;

        /// <summary>How often each extra cost is paid that can be paid several times. Two abilities with the same name, such as two replicate abilities, count together.</summary>
        public IReadOnlyDictionary<string, int> FindTimesPaid() => (Option?.Repeated ?? Enumerable.Empty<CastingOption>()).GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.Sum(GetTimes));

        /// <summary>Whether there is enough mana for all of these targets.</summary>
        internal bool CanPayTargets(IReadOnlyList<GameTarget> targets)
        {
            if (!CostsByTargets) return true;
            var before = Targets;
            Targets = targets.ToList();
            var canPay = GetPhyrexianChoices(X).Any();
            Targets = before;
            return canPay;
        }

        /// <summary>Strive: more mana for each target beyond the first.</summary>
        private ManaCost AddStrive(ManaCost mana)
        {
            if (Face?.Behavior.Strive == null || mana == null || Targets == null) return mana;
            for (var i = Targets.Count(t => !t.IsNone); i > 1; i--) mana = mana.Plus(Face.Behavior.Strive);
            return mana;
        }

        private ManaCost AddRepeats(ManaCost mana)
        {
            foreach (var part in _times.Where(t => t.Key.Extra.Mana != null))
            {
                for (var i = 1; i < part.Value && mana != null; i++) mana = mana.Plus(part.Key.Extra.Mana);
            }
            return mana;
        }

        /// <summary>The numbers of times that the cost of this part of the option can be paid.</summary>
        public IEnumerable<int> GetPossibleTimes(CastingOption part)
        {
            var (before, extra) = (GetTimes(part), part.Extra);
            var isOnlyMana = extra.Mana != null && CostKinds.All(k => extra.GetCount(k, 0) == 0) && extra.TakesCounterCount == 0;
            for (var times = 1; ; times++)
            {
                SetTimes(part, times);
                // There are not enough cards or counters for more.
                var isOver = !isOnlyMana && FindCostProblem() != null;
                var isPossible = !isOver && GetPhyrexianChoices(X).Any();
                SetTimes(part, before);
                // A spell that costs less each time may be out of reach for a few times, and not for many.
                if (isOver || (!isPossible && part.LessEachTime == 0)) yield break;
                if (isPossible) yield return times;
                if (isOnlyMana && extra.Mana.ManaValue == 0) yield break;
            }
        }

        /// <summary>For spree, tiered and escalate, where the modes cost something themselves.</summary>
        private ManaCost AddModeCosts(ManaCost mana, IReadOnlyList<int> modes)
        {
            if (mana == null || Ability == null || modes.Count == 0) return mana;
            foreach (var mode in modes.Where(m => m >= 0 && m < Ability.Modes.Count && Ability.Modes[m].Cost != null)) mana = mana.Plus(Ability.Modes[mode].Cost);
            if (Ability.Escalate != null) for (var i = 1; i < modes.Count; i++) mana = mana.Plus(Ability.Escalate);
            return mana;
        }

        /// <summary>For escalate with another cost than mana: once for each mode after the first.</summary>
        internal IEnumerable<Cost> GetEscalateCosts(int modes) => Enumerable.Repeat(Ability?.EscalateCost, Ability?.EscalateCost == null ? 0 : Math.Max(0, modes - 1));

        /// <summary>Whether the mana for the spell with these modes is there, and what else they cost.</summary>
        public bool CanPayFor(IReadOnlyList<int> modes)
        {
            // Each mode after the first takes another card, so there have to be enough of them.
            if (Ability?.EscalateCost is Cost each && CostKinds.Any(k => each.GetCount(k, 0) > 0 && GetCostOptions(each, k).Count() < each.GetCount(k, 0) * (modes.Count - 1))) return false;
            if (Ability == null || Mana == null || (Ability.Escalate == null && Ability.Modes.All(m => m.Cost == null))) return true;
            var before = Modes;
            Modes = modes.ToList();
            var isPossible = GetPhyrexianChoices(0).Any();
            Modes = before;
            return isPossible;
        }
        public int Tax { get; private set; }

        private bool IsOnlyPayment { get; set; }

        /// <summary>It is for a <see cref="ManaOption"/>.</summary>
        private bool IsForMana { get; set; }

        /// <summary>True when mana that is not in the pool yet counts too, because permanents are tapped for it in the end.</summary>
        private bool TapsForMana { get; set; }

        /// <summary>Commander tax plus cost increases minus reductions.</summary>
        private int ExtraGeneric => _extraGeneric - TargetReduction - (Option?.LessEachTime > 0 ? Option.Repeated.Sum(p => p.LessEachTime * GetTimes(p)) : 0);
        private int _extraGeneric;

        /// <summary>For reductions that "can't reduce the mana in that cost to less than one mana".</summary>
        private bool _leavesOneMana;

        /// <summary>What is added to the generic mana, or taken off it, with this value of X.</summary>
        private int FindExtra(int x)
        {
            var generic = Mana.FindGeneric(x);
            var extra = ExtraGeneric + _extraByManaValue.Where(c => c.Spells(x)).Sum(c => c.More);
            return _leavesOneMana && generic > 0 && Mana.ManaValue == Mana.Generic ? Math.Max(extra, 1 - generic) : extra;
        }

        /// <summary>For spells with {X}, what costs more or less from a certain mana value on. X counts for that, and it is not known before it is chosen.</summary>
        private readonly List<(Func<int, bool> Spells, int More)> _extraByManaValue = new List<(Func<int, bool>, int)>();
        private bool HasXInManaCost => Face?.ManaCost?.XCount > 0;
        private int FindManaValue(int x) => Face.ManaCost.ManaValue + x * Face.ManaCost.XCount;

        /// <summary>False when something forbids the spell with this X or allows it only with another one, or when it costs too much only with this X.</summary>
        internal bool AllowsX(int x)
        {
            if (!HasXInManaCost) return true;
            if (ActionRules.FindForbidding(State, Player, Card, FaceIndex, FindManaValue(x)) != null) return false;
            for (var by = Permission; by != null; by = by.AlsoUses) if (by.AllowsManaValue?.Invoke(FaceIndex, FindManaValue(x)) == false) return false;
            return _extraByManaValue.Count == 0 || GetPhyrexianChoices(x).Any();
        }

        // What has been chosen so far.
        public List<int> Modes { get; set; } = new List<int>();
        public int X
        {
            get => Context.AnnouncedX;
            set
            {
                Context.AnnouncedX = value;
                Context.IsXOpen = false;
            }
        }
        public int PhyrexianPaidWithLife { get; set; }
        public List<GameTarget> Targets { get; set; } = new List<GameTarget>();

        /// <summary>See <see cref="StackItem.Shares"/>.</summary>
        public int[] Shares { get; set; } = Array.Empty<int>();

        /// <summary>The cards that were picked to pay with.</summary>
        public List<(CostKind Kind, int CardId)> CostCards { get; } = new List<(CostKind, int)>();

        /// <summary>Permanents that must stay untapped although they could make mana. Used for attack taxes.</summary>
        public IReadOnlyCollection<CardInstance> Reserved { get; set; } = Array.Empty<CardInstance>();

        /// <summary>What the player has chosen to tap or exile for convoke, improvise and delve. Null before that: anything goes.</summary>
        public List<CardInstance> ChosenHelpers { get; set; }

        /// <summary>Whether the player has just picked this way out of several.</summary>
        public bool WasPicked { get; set; }

        /// <summary>Set when the player takes the spell back while choosing these.</summary>
        public bool IsCancelled { get; set; }

        private bool HasKeyword(string keyword) => Face != null && (State.FindRules(RuleType.SpellsHaveKeyword, Player).Any(r =>
            Keyword.Is(r.Ability.Rule.Keyword, keyword) && r.Ability.Rule.IsFrom?.Invoke(Card.Zone) != false && r.Ability.Rule.Cards?.MatchesSpell(Card, FaceIndex, new EffectContext(State, r.Source, r.ControllerId)) != false) || Face.HasKeyword(keyword) || (FaceIndex == Card.CurrentFaceIndex && Card.HasKeyword(keyword)));

        /// <summary>Cards that can be exiled for delve.</summary>
        public List<CardInstance> FindDelveCards() => HasKeyword(Keyword.Delve)
            ? Player.Graveyard.Where(c => c != Card && IsFree(c)).ToList() : new List<CardInstance>();

        /// <summary>Permanents that can be tapped for convoke and improvise.</summary>
        public List<CardInstance> FindTapHelpers()
        {
            var (convokes, improvises) = (HasKeyword(Keyword.Convoke), HasKeyword(Keyword.Improvise));
            // Waterbending can use the same permanents.
            if (Costs.Any(c => c.IsWaterbend)) convokes = improvises = true;
            if (!convokes && !improvises) return new List<CardInstance>();
            return Player.Battlefield.Where(c => !c.IsTapped && !(c == Card && Costs.Any(cost => cost.TapsSource)) && IsFree(c) && ((convokes && c.IsCreature) || (improvises && c.Effective.HasType("Artifact")))).ToList();
        }

        private List<(CardInstance Card, ManaOption Option)> FindHelpers()
        {
            var helpers = new List<(CardInstance, ManaOption)>();
            if (Face == null && !Costs.Any(c => c.IsWaterbend)) return helpers;
            bool IsWanted(CardInstance card) => ChosenHelpers == null || ChosenHelpers.Contains(card);
            foreach (var card in FindDelveCards().Where(IsWanted)) helpers.Add((card, new ManaOption(ManaType.C) { Help = Keyword.Delve }));
            foreach (var card in FindTapHelpers().Where(IsWanted))
            {
                if (HasKeyword(Keyword.Convoke) && card.IsCreature)
                {
                    helpers.AddRange(card.Effective.Colors.Select(color => (card, new ManaOption(color) { Help = Keyword.Convoke })));
                }
                helpers.Add((card, new ManaOption(ManaType.C) { Help = Keyword.Convoke }));
            }
            return helpers;
        }

        /// <summary>
        /// How many permanents can help to pay. Those that are tapped for a waterbend cost pay for that cost only, and not for
        /// the rest of the spell. Null without a limit, as for convoke.
        /// </summary>
        public int? FindMostTapHelpers(int x) => HasKeyword(Keyword.Convoke) || HasKeyword(Keyword.Improvise) || !Costs.Any(c => c.IsWaterbend) ? (int?)null
            : Costs.Where(c => c.IsWaterbend).Sum(c => c.Mana.FindGeneric(x));

        /// <summary>The generic mana in the cost with the choices so far.</summary>
        public int GenericMana => CountGeneric(Terms);

        /// <summary>Whether the mana can be paid with the choices so far.</summary>
        public bool CanPayNow => CanPayMana(Terms);

        /// <summary>False when the engine does not know what the spell does. It then accepts any targets.</summary>
        public bool IsKnown => Ability != null || Face == null || Face.IsPermanent;
        public bool HasX => Mana?.XCount > 0 || Costs.Any(c => c.HasX);

        /// <summary>The targets for the chosen modes, or the thing that an Aura is going to enchant.</summary>
        public IReadOnlyList<TargetSpec> TargetSpecs
        {
            get
            {
                var specs = Ability != null ? Ability.FindTargets(Modes)
                    : Face?.Behavior.Enchant != null ? new[] { Face.Behavior.Enchant } : (IReadOnlyList<TargetSpec>)Array.Empty<TargetSpec>();
                return Option?.OnlyTargets == null ? specs : specs.Select(s => s.Narrow(Option.OnlyTargets)).ToList();
            }
        }

        /// <summary>Modes that could be chosen now, because there are targets for them.</summary>
        public IEnumerable<int> GetPossibleModes() => Ability == null
            ? Enumerable.Empty<int>()
            : Enumerable.Range(0, Ability.Modes.Count).Where(m => Targeting.CanChooseAll(Ability.Modes[m].Targets, Context) && !(Ability.OnlyNewModes && (Ability.OnlyNewModesForGood ? Card.IsExhausted((Ability.LimitKey, m)) : Card.WasUsedThisTurn((Ability.LimitKey, m)))) && !Ability.IsWorthTooMuch(Modes.Append(m)) && CanPayFor(Modes.Append(m).ToList()));

        /// <summary>Everything can be chosen and paid in at least one way.</summary>
        /// <returns>Why not, or null.</returns>
        public string FindProblem()
        {
            var name = Face?.Name ?? Card.Name;
            if (IsOnlyPayment)
            {
                // There is nothing to choose.
            }
            else if (Ability == null)
            {
                if (!Targeting.CanChooseAll(TargetSpecs, Context)) return $"There is no legal target for {name}.";
            }
            else if (GetPossibleModes().Count() < (Ability.MayRepeatModes ? 1 : Ability.GetMinimumModes(Context)))
            {
                return $"There is no legal target for {name}.";
            }
            if (Face != null && Mana == null) return $"{name} has no mana cost, so it cannot be cast this way.";
            if (FindCostProblem() is string problem) return problem;
            if (Option?.LessEachTime > 0 ? !GetPossibleTimes(Option.Repeated.First(p => p.LessEachTime > 0)).Any() : !GetPhyrexianChoices(0).Any()) return DescribeMissingMana(name);
            if (!HasX && !AllowsX(0)) return $"You can't cast {name} with that mana value now.";
            return Context.IsXOpen && !HasFittingX() ? $"No X that you can pay fits for {name}." : null;
        }

        private bool HasFittingX()
        {
            // What there is no choice about is known before it is announced.
            var chosen = Modes;
            if (Modes.Count == 0) Modes = ActionRules.GetImpliedModes(Ability, Modes) ?? Modes;
            var fits = (!NeedsFittingX && AllowsX(0)) || GetPossibleX().Any();
            Modes = chosen;
            return fits;
        }

        private string DescribeMissingMana(string name)
        {
            if (!TapsForMana) return $"There is not enough mana in your pool for {name}.";
            var price = Mana.ManaValue + FindExtra(0);
            var available = ManaPlanner.CountAvailable(State, Player, IsByHand);
            return available < price ? $"{name} costs {price} mana, and you have {available} left." : $"Your mana is not of the right kind for {name}.";
        }

        /// <summary>The Equipment that gave the ability and is unattached or exiled for it. Null when it is gone, or attached to nothing.</summary>
        internal CardInstance FindGiver(Cost cost) => State.Battlefield.FirstOrDefault(o => Ability?.Giver is (int, int) giver
            ? o.InstanceId == giver.CardId && o.ZoneChangeCount == giver.ZoneChanges && (o.AttachedToId != null || cost.GiverKind != CostKind.Unattach)
            : o.AttachedToId == Card.InstanceId && o.IsNamed(cost.UsesGiver));

        /// <summary>Checks everything about the costs except mana.</summary>
        public string FindCostProblem()
        {
            foreach (var cost in Costs)
            {
                if (cost.TapsSource && Card.IsTapped) return $"{Card.Name} is already tapped.";
                if (cost.TapsSource && ActionRules.IsHeldBySummoningSickness(State, Card)) return $"{Card.Name} has summoning sickness.";
                if (cost.UnattachesSource && Card.AttachedToId == null) return $"{Card.Name} is not attached to anything.";
                if (cost.UsesGiver != null && !(FindGiver(cost) is CardInstance giver && (cost.GiverKind != CostKind.Tap || !giver.IsTapped)))
                    return cost.GiverKind == CostKind.Tap ? $"{cost.UsesGiver} is not there to be tapped." : $"{cost.UsesGiver} is not attached to {Card.Name}.";
                if (cost.UntapsSource && !Card.IsTapped) return $"{Card.Name} is not tapped.";
                if (cost.UntapsSource && Card.HasKeyword(Keyword.CannotBecomeUntapped)) return $"{Card.Name} can't become untapped.";
                if (cost.UntapsSource && ActionRules.IsHeldBySummoningSickness(State, Card)) return $"{Card.Name} has summoning sickness.";
                if (cost.TakesCounterCount > 0 && CountCostCounters(cost) < cost.TakesCounterCount) return "There are not enough counters to remove.";
                if (cost.Evidence > 0 && FindEvidence().Sum(c => c.ManaValue) < cost.Evidence) return "The cards in your graveyard do not have enough mana value.";
                if (cost.SacrificesSource && !CanSacrifice(Card)) return $"{Card.Name} can't be sacrificed.";
                if (cost.SacrificesSource && IsOnlyPayment && (Card.Zone != ZoneType.Battlefield || Card.ControllerId != Player.PlayerId)) return $"{Card.Name} is not yours to sacrifice.";
                if (!CanPayLife(GetLife(cost, 0))) return GetLife(cost, 0) > Player.Life ? "You do not have enough life." : "You cannot pay life now.";
                if (cost.Energy > FreeEnergy) return "You do not have enough energy.";
                if (cost.Poison > 0 && GameEngine.CannotGetCounters(State, Player, "poison")) return "You can't get poison counters.";
                if (cost.Loyalty is int loyalty && !cost.IsLoyaltyX && Card.Loyalty + loyalty + ActionRules.FindMoreLoyalty(State, Player) < 0) return $"{Card.Name} does not have enough loyalty.";
                if (cost.RemovesCounterType != null && CountFree(Card, cost.RemovesCounterType) < cost.RemovesCounterCount)
                {
                    return $"{Card.Name} does not have enough {cost.RemovesCounterType} counters.";
                }
                foreach (var kind in CostKinds)
                {
                    var count = cost.GetCount(kind, 0);
                    if (count > 0 && CountCostOptions(cost, kind) < count) return DescribeMissing(kind);
                }
                if (cost.TapPower > 0 && FindCrew().Sum(GetCrewPower) < cost.TapPower) return "Your untapped creatures do not have enough power.";
                if (cost.Craft != null && !cost.Craft.CanComplete(Array.Empty<CardInstance>(), FindCraftMaterials().ToList(), Context)) return $"You do not have {cost.Craft.Text} to exile.";
                if (Player.Library.Count < cost.MillCount) return "There are not enough cards in your library.";
                if (cost.Gathering != null && !cost.Gathering.CanComplete(Array.Empty<CardInstance>(), FindToGather(cost).ToList(), Context)) return $"You do not have {cost.Gathering.Text}.";
                if (cost.ExilesSource && Card.HasLeftGame) return $"{Card.Name} is gone.";
                if (cost.ExilesSource && IsOnlyPayment && !Card.CanBeExiled) return $"{Card.Name} can't be exiled.";
            }
            return null;
        }

        /// <summary>The kinds in the order in which players are asked about them.</summary>
        public static readonly CostKind[] CostKinds = { CostKind.Sacrifice, CostKind.Discard, CostKind.Exile, CostKind.ExileFromGraveyard, CostKind.Tap, CostKind.ReturnToHand, CostKind.ExilePermanent, CostKind.Untap, CostKind.Blight, CostKind.Reveal, CostKind.FromExile, CostKind.Unattach, CostKind.ToLibrary };

        /// <summary>What could still be picked for one part of a cost.</summary>
        public IEnumerable<CardInstance> GetCostOptions(Cost cost, CostKind kind)
        {
            // Before X is chosen, any value may still fit.
            bool HasValue(CardInstance card) => Context.IsXOpen || ((!cost.IsOfValueX || card.ManaValue == X) && (!cost.IsOfPowerX || card.Power >= X));
            switch (kind)
            {
                case CostKind.Sacrifice: return Player.Battlefield.Where(c => IsFree(c) && HasValue(c) && LeavesOther(cost, c) && (!cost.HasDifferentNames || CardNames.IsNew(c, CostCards.Select(o => State.GetCard(o.CardId)))) && !(cost.SacrificesSource && c == Card) && CanSacrifice(c) &&
                    cost.Sacrifice.Matches(c, Context));
                case CostKind.Discard: return Player.Hand.Where(c => c != Card && IsFree(c) && HasValue(c) && LeavesOther(cost, c) && cost.Discard?.Matches(c, Context) != false);
                case CostKind.Exile: return Player.Hand.Where(c => c != Card && IsFree(c) && HasValue(c) && cost.Exile.Matches(c, Context));
                case CostKind.ExileFromGraveyard: return Player.Graveyard.Where(c => c != Card && IsFree(c) && cost.GraveyardExile.Matches(c, Context));
                case CostKind.Tap: return Player.Battlefield.Where(c => IsFree(c, true) && !c.IsTapped && !(cost.TapsSource && c == Card) && cost.Tap.Matches(c, Context));
                case CostKind.ExilePermanent: return Player.Battlefield.Where(c => IsFree(c) && !(cost.ExilesSource && c == Card) && (!IsOnlyPayment || c.CanBeExiled) && cost.PermanentExile.Matches(c, Context));
                case CostKind.Untap: return Player.Battlefield.Where(c => IsFree(c) && c.IsTapped && !c.HasKeyword(Keyword.CannotBecomeUntapped) && cost.Untap.Matches(c, Context));
                case CostKind.Blight: return Player.Battlefield.Where(c => c.IsCreature && !GameEngine.CannotGetCounters(State, c, CounterType.MinusOneMinusOne));
                case CostKind.Reveal: return Player.Hand.Concat(cost.IsBeheld ? Player.Battlefield : Enumerable.Empty<CardInstance>()).Where(c => c != Card && IsFree(c) && cost.Reveal.Matches(c, Context) && (!cost.SharesCreatureType || SharesType(cost, c)));
                case CostKind.FromExile: return State.LivingPlayers.SelectMany(p => p.Exile).Where(c => IsFree(c) && cost.FromExile.Matches(c, Context));
                case CostKind.ToLibrary: return Player.Hand.Where(c => c != Card && IsFree(c));
                case CostKind.Unattach: return Player.Battlefield.Concat(State.Battlefield.Where(c => c.ControllerId != Player.PlayerId)).Where(c => c.AttachedToId == Card.InstanceId && c.Effective.HasType("Equipment") && IsFree(c));
                default: return Player.Battlefield.Where(c => IsFree(c) && cost.Return.Matches(c, Context));
            }
        }

        /// <summary>The cards that another payment at the same time already needs.</summary>
        internal IReadOnlyCollection<int> Taken { get; set; } = Array.Empty<int>();

        /// <param name="card">The card.</param>
        /// <param name="isTapped">Whether it is only tapped and stays where it is.</param>
        private bool IsFree(CardInstance card, bool isTapped = false) => CostCards.All(c => c.CardId != card.InstanceId) && !Taken.Contains(card.InstanceId) && Around?.Needs(card, !isTapped) != true;

        /// <summary>What this is a part of, as when Molten Slagheap makes mana for a spell. What that needs is not used up for this. Null for anything else.</summary>
        private Announcement Around => State.Paying == this ? null : State.Paying;

        /// <summary>Whether a card is needed for the cost, so that it cannot be used up before that.</summary>
        /// <param name="card">The card.</param>
        /// <param name="isLeaving">Whether it would leave the place where it is. Otherwise it would be tapped.</param>
        internal bool Needs(CardInstance card, bool isLeaving) => (isLeaving ? FindNeeded().Staying : FindNeeded().Untapped).Contains(card);

        /// <summary>The cards that have to be untapped when the cost is paid, and those that still have to be where they are.</summary>
        private (HashSet<CardInstance> Untapped, HashSet<CardInstance> Staying) FindNeeded()
        {
            var untapped = new HashSet<CardInstance>(Reserved.Concat(FindPicked(CostKind.Tap)));
            var staying = new HashSet<CardInstance>(FindPicked(CostKinds).Concat(Taken.Select(State.GetCard)));
            if (Costs.Any(c => c.TapsSource)) untapped.Add(Card);
            // A spell is on the stack by then (601.2a).
            if (Face != null || Costs.Any(c => c.NeedsSource)) staying.Add(Card);
            if (Around?.FindNeeded() is (HashSet<CardInstance> alsoUntapped, HashSet<CardInstance> alsoStaying))
            {
                untapped.UnionWith(alsoUntapped);
                staying.UnionWith(alsoStaying);
            }
            return (untapped, staying);
        }

        /// <summary>The life that the cost takes, with that for Phyrexian mana.</summary>
        private int LifeToPay => Costs.Sum(c => GetLife(c, X)) + PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol;

        private List<CardInstance> FindBeheld(Cost cost) => CostCards.Where(p => p.Kind == CostKind.Reveal).Select(p => State.GetCard(p.CardId)).ToList();

        /// <summary>The creature types that everything beheld for a cost has.</summary>
        internal IEnumerable<string> FindSharedTypes(Cost cost)
        {
            var beheld = FindBeheld(cost);
            return Subtypes.CreatureTypes.Where(t => beheld.All(c => c.Effective.HasType(t)));
        }

        /// <summary>Whether a card has a creature type that those already picked have, and that enough others have as well.</summary>
        private bool SharesType(Cost cost, CardInstance card)
        {
            var picked = FindBeheld(cost).Append(card).ToList();
            var all = Player.Hand.Concat(Player.Battlefield).Where(c => c != Card && cost.Reveal.Matches(c, Context)).ToList();
            return Subtypes.CreatureTypes.Any(t => picked.All(c => c.Effective.HasType(t)) && all.Count(c => c.Effective.HasType(t)) >= cost.RevealCount);
        }

        /// <summary>The creature type that was chosen as a part of the cost, or null.</summary>
        internal string ChosenType { get; set; }

        /// <summary>How many cards can be picked together.</summary>
        private int CountCostOptions(Cost cost, CostKind kind)
        {
            var options = GetCostOptions(cost, kind);
            return kind == CostKind.Sacrifice && cost.HasDifferentNames ? CardNames.CountDifferent(options) : options.Count();
        }

        /// <summary>For "sacrifice a Swamp and a Forest" and "discard an Island card and another card": one card can only be one of them.</summary>
        private bool LeavesOther(Cost cost, CardInstance card) => cost.Also?.DiscardCount > 0
            ? Player.Hand.Count(o => o != card && o != Card && IsFree(o) && cost.Also.Discard?.Matches(o, Context) != false) >= cost.Also.DiscardCount
            : cost.Also?.Sacrifice == null ||
            Player.Battlefield.Any(o => o != card && IsFree(o) && CanSacrifice(o) && cost.Also.Sacrifice.Matches(o, Context));

        /// <summary>Some rules only forbid it as a cost of spells and abilities, and others only because of what resolves.</summary>
        private bool CanSacrifice(CardInstance card) => IsOnlyPayment && !IsForMana ? card.CanBeSacrificed : !card.HasKeyword(Keyword.CannotBeSacrificed) && !ActionRules.IsBarredAsCost(State, card);

        /// <summary>The counters that were picked to pay with, one by one.</summary>
        public List<(int CardId, string Type)> CostCounters { get; } = new List<(int, string)>();

        /// <summary>The counters that can still be picked for a cost, and how many of each there are.</summary>
        public IEnumerable<(CardInstance Card, string Type, int Count)> FindCostCounters(Cost cost)
        {
            var needed = cost.TakesCounterX ? X : cost.TakesCounterCount;
            // The first counter decides for all when they come from one permanent, which therefore has to have enough.
            return Player.Battlefield.Where(c => cost.TakesCountersFrom.Matches(c, Context) &&
                    (!cost.TakesCountersFromOne || (CostCounters.Count > 0 ? CostCounters[0].CardId == c.InstanceId : CountCounters(cost, c) >= needed)))
                .SelectMany(c => c.Counters.Where(n => cost.TakesCounterType == null || cost.TakesCounterType == n.Key)
                    .Select(n => (Card: c, Type: n.Key, Count: CountFree(c, n.Key) - CostCounters.Count(p => p.CardId == c.InstanceId && p.Type == n.Key)))).Where(n => n.Count > 0);
        }

        /// <summary>How many counters a cost can take.</summary>
        private int CountCostCounters(Cost cost)
        {
            var counts = Player.Battlefield.Where(c => cost.TakesCountersFrom.Matches(c, Context)).Select(c => CountCounters(cost, c)).DefaultIfEmpty(0);
            return cost.TakesCountersFromOne ? counts.Max() : counts.Sum();
        }

        private int CountCounters(Cost cost, CardInstance card) => card.Counters.Where(n => cost.TakesCounterType == null || cost.TakesCounterType == n.Key).Sum(n => CountFree(card, n.Key));

        /// <summary>The counters on a card that can be used up, without those that <see cref="Around"/> needs.</summary>
        private int CountFree(CardInstance card, string type) => card.GetCounters(type) - (Around?.CountNeeded(card, type) ?? 0);

        /// <summary>How many of the counters on a card this takes.</summary>
        private int CountNeeded(CardInstance card, string type) => CostCounters.Count(c => c.CardId == card.InstanceId && c.Type == type) + (Around?.CountNeeded(card, type) ?? 0) +
            (card == Card ? Costs.Where(c => c.RemovesCounterType == type).Sum(c => c.RemovesCounterX ? X : c.RemovesCounterCount) : 0);

        /// <summary>The energy that can be used up, without what <see cref="Around"/> needs.</summary>
        private int FreeEnergy => Player.GetCounters(CounterType.Energy) - (Around?.EnergyToPay ?? 0);
        private int EnergyToPay => Costs.Sum(c => c.IsEnergyX ? X : c.Energy) + (Around?.EnergyToPay ?? 0);

        /// <summary>The cards that can still be exiled to collect evidence.</summary>
        public IEnumerable<CardInstance> FindEvidence() => Player.Graveyard.Where(c => c != Card && c.ManaValue > 0 && IsFree(c));

        /// <summary>Everything for craft has been picked.</summary>
        internal bool HasMaterials { get; set; }

        /// <summary>The cards that can still be exiled for craft, whatever they are.</summary>
        public IEnumerable<CardInstance> FindCraftMaterials() => Player.Battlefield.Concat(Player.Graveyard).Where(c => c != Card && IsFree(c));

        /// <summary>The power that counts for crew and saddle.</summary>
        public int GetCrewPower(CardInstance card) => (CrewsWithToughness(card) ? card.Toughness : card.Power) + State.FindRules(RuleType.CrewsWithMorePower, Player).Where(r => r.Fits(r.Ability.Rule.Cards, card)).Sum(r => r.Ability.Rule.Number);

        private bool CrewsWithToughness(CardInstance card) => State.FindRules(RuleType.CrewsWithToughness, Player).Any(r => r.Fits(r.Ability.Rule.Cards, card) && (r.Ability.Rule.Keyword == null || Card.Effective.HasType("Vehicle")));

        /// <summary>The creatures that can still be tapped for crew. Those without power only come along when there is enough power without them.</summary>
        public IEnumerable<CardInstance> FindCrew(bool isEnough = false) => Player.Battlefield.Where(c => c != Card && c.IsCreature && !c.IsTapped && IsFree(c) && GetCrewPower(c) is var power && (isEnough ? power >= 0 : power > 0));

        /// <summary>Whether it can make a difference that more creatures are tapped than the power needs, because an ability looks at who crewed or at what is tapped.</summary>
        public bool MattersWhoElseTaps(IEnumerable<CardInstance> rest) => Player.Battlefield.Any(c =>
            c.Effective.Statics.Any(s => LooksAtCrew.IsMatch(s.Text)) || c.Effective.Activated.Any(a => LooksAtCrew.IsMatch(a.Text)) ||
            c.Effective.Triggers.Any(t => LooksAtCrew.IsMatch(t.Text) && (c == Card || t.When.Subject != TriggerSubject.Source || rest.Contains(c))));

        private static readonly Regex LooksAtCrew = new Regex(@"\b(?:(?:crewed|saddled) (?:it|by)|crews a vehicle|saddles a mount|becomes? (?:un)?tapped|tapped creatures?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>The cards that can still be picked for a cost of any number of cards.</summary>
        public IEnumerable<CardInstance> FindToGather(Cost cost)
        {
            var (gathering, isSacrifice) = (cost.Gathering, cost.Gathering.Kind == CostKind.Sacrifice);
            return (gathering.Kind == CostKind.ExileFromGraveyard ? Player.Graveyard : Player.Battlefield).Where(c => IsFree(c) &&
                !(c == Card && (Face != null || !isSacrifice || cost.SacrificesSource)) && gathering.Cards.Matches(c, Context) &&
                !(isSacrifice && !CanSacrifice(c)));
        }

        /// <summary>Everything for such a cost has been picked.</summary>
        internal bool HasGathered { get; set; }

        private static string DescribeMissing(CostKind kind)
        {
            switch (kind)
            {
                case CostKind.Sacrifice: return "There is nothing you could sacrifice.";
                case CostKind.Discard: return "You do not have enough cards to discard.";
                case CostKind.Exile: return "You do not have the cards to exile from your hand.";
                case CostKind.ExileFromGraveyard: return "You do not have the cards to exile from your graveyard.";
                case CostKind.Tap: return "You do not have enough untapped permanents.";
                case CostKind.Untap: return "You do not have enough tapped permanents.";
                case CostKind.ExilePermanent: return "There is nothing you could exile.";
                case CostKind.Blight: return "You have no creature for the counters.";
                case CostKind.Reveal: return "You do not have the card to reveal.";
                case CostKind.FromExile: return "There is no such card in exile.";
                case CostKind.ToLibrary: return "You do not have a card for the top of your library.";
                case CostKind.Unattach: return "There is no Equipment to unattach.";
                default: return "There is nothing you could return to your hand.";
            }
        }

        /// <summary>All the life that a cost comes to.</summary>
        public int GetLife(Cost cost, int x) => cost.Life + (cost.IsLifeX ? x : 0) + Math.Max(0, cost.LifeAmount?.Evaluate(Context) ?? 0);

        /// <summary>True when X may decide which targets or cards fit, and not only how much there is to pay.</summary>
        private bool NeedsFittingX => HasX && (OnlyX != null || Costs.Any(c => c.Gathering != null) || MinimumX > 0 || TargetSpecs.Any(s => s.DependsOnX) || Costs.Any(cost => CostKinds.Any(kind => cost.GetCount(kind, 0) > 0)));

        private bool HasEnough(Cost cost, CostKind kind, int x)
        {
            var count = cost.GetCount(kind, x);
            return count == 0 || CountCostOptions(cost, kind) >= count;
        }

        private int _leastX;

        internal int MinimumX => Math.Max(Math.Max(Ability?.MinimumX ?? 0, Option?.MinimumX ?? 0), _leastX);

        /// <summary>For an ability that says what X is although it is in its cost, such as "X is the mana value of that card".</summary>
        internal Amount OnlyX => (Ability as ActivatedAbility)?.OnlyX;

        /// <summary>The values of X that can be paid and that leave legal targets.</summary>
        public IEnumerable<int> GetPossibleX()
        {
            var all = Enumerable.Range(0, GetMaximumX() + 1).Where(n => n >= MinimumX);
            var specs = TargetSpecs;
            if (HasXInManaCost) all = all.Where(AllowsX);
            if (!NeedsFittingX) return all;
            if (OnlyX != null)
            {
                var only = OnlyX.Evaluate(Context);
                all = all.Where(n => n == only);
            }
            return all.Where(n =>
            {
                Context.AnnouncedX = n;
                Context.IsXOpen = false;
                // "Exile an artifact card with mana value X from your graveyard"
                var fits = Targeting.CanChooseAll(specs, Context) && Costs.All(cost => CostKinds.All(kind => HasEnough(cost, kind, n)) && cost.Gathering?.CanComplete(Array.Empty<CardInstance>(), FindToGather(cost).ToList(), Context) != false);
                Context.AnnouncedX = 0;
                Context.IsXOpen = true;
                return fits;
            }).ToList();
        }

        /// <summary>The largest X that can be paid.</summary>
        public int GetMaximumX()
        {
            if (Costs.Any(c => c.IsLoyaltyX)) return Card.Loyalty + ActionRules.FindMoreLoyalty(State, Player);
            var found = Option?.MaximumX is int most ? Math.Min(most, FindMaximumX()) : FindMaximumX();
            return Face?.Behavior.GreatestX is Func<GameState, int> limit ? Math.Min(found, limit(State)) : found;
        }

        private int FindMaximumX()
        {
            var limits = Costs.Where(c => c.IsSacrificeX).Select(c => GetCostOptions(c, CostKind.Sacrifice).Count()).Concat(Costs.Where(c => c.IsLifeX).Select(_ => CanPayLife(1) ? Player.Life : 0)).ToList();
            limits.AddRange(Costs.Where(c => c.IsTapX).Select(c => GetCostOptions(c, CostKind.Tap).Count()));
            limits.AddRange(Costs.Where(c => c.IsGraveyardExileX).Select(c => GetCostOptions(c, CostKind.ExileFromGraveyard).Count()));
            limits.AddRange(Costs.Where(c => c.IsBlightX).Select(c => GetCostOptions(c, CostKind.Blight).Select(o => o.Toughness).DefaultIfEmpty(0).Max()));
            limits.AddRange(Costs.Where(c => c.IsDiscardX).Select(c => GetCostOptions(c, CostKind.Discard).Count()));
            limits.AddRange(Costs.Where(c => c.TakesCounterX).Select(c => CountCostCounters(c)));
            limits.AddRange(Costs.Where(c => c.IsEnergyX).Select(c => FreeEnergy));
            limits.AddRange(Costs.Where(c => c.RemovesCounterX).Select(c => CountFree(Card, c.RemovesCounterType)));
            limits.AddRange(Costs.Where(c => c.IsOfValueX).Select(c => GetCostOptions(c, c.Sacrifice != null ? CostKind.Sacrifice : c.Exile != null ? CostKind.Exile : CostKind.Discard).Select(o => o.ManaValue).DefaultIfEmpty(0).Max()));
            limits.AddRange(Costs.Where(c => c.IsOfPowerX).Select(c => GetCostOptions(c, CostKind.Sacrifice).Select(o => o.Power).DefaultIfEmpty(0).Max()));
            limits.AddRange(Costs.Where(c => c.Gathering?.IsOfTotalX == true).Select(c => FindToGather(c).Sum(o => o.ManaValue)));
            if (limits.Count > 0 && Mana.XCount == 0) return limits.Min();
            var available = TapsForMana && Mana.XCount > 0 ? ManaPlanner.CountAvailable(State, Player, IsByHand) : Player.ManaPool.Total;
            if (Mana.XCount > 0) available += FindHelpers().Select(h => h.Card).Distinct().Count() + (CanBeAssisted ? MostAssistance : 0);
            var x = Mana.XCount == 0 ? 0 : (available + Mana.LessForX) / Mana.XCount + Math.Max(0, -ExtraGeneric) + _extraByManaValue.Sum(c => Math.Max(0, -c.More));
            while (x > 0 && !GetPhyrexianChoices(x).Any()) x--;
            return x;
        }

        /// <summary>For how many Phyrexian symbols life can be paid, given a value for X.</summary>
        public IEnumerable<int> GetPhyrexianChoices(int x) => Mana == null
            ? Enumerable.Empty<int>()
            : Enumerable.Range(0, Mana.PhyrexianCount + 1).Where(count =>
                CanPayLife(Costs.Sum(c => GetLife(c, x)) + count * ManaCost.LifePerPhyrexianSymbol) && CanPayMana(GetTerms(x, count)));

        /// <summary>Some cards forbid it for spells and abilities, but not for what is paid while something resolves.</summary>
        private bool CanPayLife(int amount) => amount <= 0 || (Player.CanPayLife(amount + (Around?.LifeToPay ?? 0)) && ((IsOnlyPayment && !IsForMana) || !State.FindRules(RuleType.CannotPayWith).Any()));

        private bool CanPayMana(PaymentTerms terms) => CanPayAlone(terms) || CanPayAssisted(terms);

        private bool CanPayAlone(PaymentTerms terms) => Mana.TryPay(Player.ManaPool, terms, out _) || ((TapsForMana || FindHelpers().Count > 0) && CreatePlanner(terms.X).CanPay(Mana, terms));

        /// <summary>
        /// Works out what to tap for the mana that is still missing, once everything has been chosen. After that, <see cref="FindPayment"/> keeps to
        /// the plan. If something that was sacrificed for mana was needed for more of it, this can be called again to go on with what is left.
        /// </summary>
        /// <returns>The mana abilities to use, in order. None when the pool is enough, or nothing is.</returns>
        public IReadOnlyList<(CardInstance Card, ManaOption Option)> PlanPayment()
        {
            if (Mana == null) return Array.Empty<(CardInstance, ManaOption)>();
            FixCost();
            var plan = CreatePlanner(X).FindPlan(Mana, _finalTerms, FindOtherCosts());
            _planned = plan?.Payment;
            return plan == null ? Array.Empty<(CardInstance, ManaOption)>() : (IReadOnlyList<(CardInstance, ManaOption)>)plan.Uses.Select(u => (u.Use.Card, u.Option)).ToList();
        }

        /// <summary>The cost is locked in before anything is tapped for it, even if that would change it (601.2f, 601.2g).</summary>
        internal void FixCost() => _finalTerms ??= GetTerms(X, PhyrexianPaidWithLife);

        private PaymentTerms _finalTerms;
        private IReadOnlyList<ManaUnit> _planned;

        /// <summary>What else the player could want to cast before their lands untap, so that the right mana is left for it.</summary>
        private IEnumerable<(ManaCost Cost, PaymentTerms Terms)> FindOtherCosts()
        {
            var isOwnTurn = State.ActivePlayerId == Player.PlayerId && State.Step < TurnStep.EndStep;
            foreach (var card in Player.Hand.Concat(Player.CommandZone.Where(c => c.IsCommander)).Where(c => c != Card))
            {
                foreach (var face in card.PlayableFaces.Where(i => !card.GetFace(i).IsLand && card.GetFace(i).ManaCost != null && (isOwnTurn || ActionRules.IsForAnyTime(State, Player, card, i))).Take(1))
                {
                    var spell = ForSpell(State, Player, card, face, null, true);
                    yield return (spell.Mana, spell.GetTerms(0, 0));
                }
            }
        }

        private ManaPlanner CreatePlanner(int x)
        {
            var (untapped, staying) = FindNeeded();
            // The same counters cannot pay twice either.
            var takesCounters = Costs.Any(c => c.RemovesCounterType != null || c.TakesCountersFrom != null);
            // An attacker is tapped by then. Only the player can decide to sacrifice it for the mana.
            bool IsNeeded(CardUse use, CardInstance card) => (untapped.Contains(card) && (use.Taps(card) || !IsByHand)) || (staying.Contains(card) && use.Removes(card));
            bool MayUse(CardUse use) => _usesOnlyOpenCards && use.Card.Zone == ZoneType.Hand ? false : use.TakesCard ? !IsNeeded(use, use.Card) && !(use.TakesBy && IsNeeded(use, use.By)) : !(takesCounters && use.Option.Extra != null);
            return new ManaPlanner(State, Player, use => (TapsForMana || use.Option.Help != null) && MayUse(use), FindHelpers(), ChosenHelpers != null, FindMostTapHelpers(x), FindRest(x), Begun, IsByHand);
        }

        /// <summary>
        /// Whether everything counts that the player could make mana with by hand, and not only what the game uses by itself. It is only about
        /// what is possible: the player has to do that before the cost can be paid.
        /// </summary>
        internal bool IsByHand { get; set; }

        /// <summary>Whether the player can pay for this, with the choices so far.</summary>
        /// <param name="tapsForMana">Whether permanents are tapped for mana that is not in the pool.</param>
        /// <param name="isByHand">See <see cref="IsByHand"/>.</param>
        internal bool CanBePaid(bool tapsForMana, bool isByHand = false)
        {
            var before = (TapsForMana, IsByHand);
            (TapsForMana, IsByHand) = (tapsForMana, isByHand);
            try
            {
                return IsOnlyPayment ? FindProblem() == null : CanPayNow;
            }
            finally
            {
                (TapsForMana, IsByHand) = before;
            }
        }

        /// <summary>The card whose ability is activated, or null for anything else that is paid for.</summary>
        internal CardInstance Begun => Ability is ActivatedAbility used && !used.IsNoAbility ? Card : null;

        private IEnumerable<CardInstance> FindPicked(params CostKind[] kinds) => CostCards.Where(c => kinds.Contains(c.Kind)).Select(c => State.GetCard(c.CardId));

        /// <summary>What the cost takes besides mana: what the player has picked for it, and what still has to be possible.</summary>
        private RestOfCost FindRest(int x)
        {
            var rest = new RestOfCost { Life = Costs.Sum(c => GetLife(c, x)) + (Around?.LifeToPay ?? 0), Energy = EnergyToPay };
            rest.Leaving.UnionWith(FindPicked(CostKind.Sacrifice, CostKind.ReturnToHand, CostKind.ExilePermanent));
            if (Costs.Any(c => c.TakesSource) && Card.Zone == ZoneType.Battlefield) rest.Leaving.Add(Card);
            var (tapped, others) = (FindOpenParts(x, CostKind.Tap), FindOpenParts(x, CostKind.Sacrifice, CostKind.ReturnToHand, CostKind.ExilePermanent, CostKind.Untap, CostKind.Blight, CostKind.Unattach));
            foreach (var cost in Costs.Where(c => c.Gathering != null && !HasGathered && !c.Gathering.IsEnough(FindPicked(c.Gathering.Kind).ToList(), Context)))
            {
                // How many the player is going to pick for it is not known before.
                (cost.Gathering.Kind == CostKind.Tap ? tapped : others).Add((FindHere(FindToGather(cost)), 0));
            }
            foreach (var cost in Costs.Where(c => c.Craft != null && !HasMaterials))
            {
                // Cards from the graveyard are just as good.
                var spare = cost.Craft.CountSpare(FindPicked(CostKind.ExilePermanent, CostKind.ExileFromGraveyard).Count(), FindCraftMaterials(), Context, out var wanted);
                others.Add((FindHere(wanted), Math.Min(FindHere(wanted).Count, spare)));
            }
            rest.Add(tapped, true);
            rest.Add(others, false);
            return rest;

            static List<CardInstance> FindHere(IEnumerable<CardInstance> cards) => cards.Where(c => c.Zone == ZoneType.Battlefield).ToList();
        }

        /// <summary>For each part of the cost of these kinds that has not been picked: which permanents fit, and how many more than needed.</summary>
        private List<(IReadOnlyList<CardInstance> Cards, int Spare)> FindOpenParts(int x, params CostKind[] kinds)
        {
            var parts = new List<(IReadOnlyList<CardInstance>, int)>();
            foreach (var kind in kinds)
            {
                // One part after the other is picked.
                var picked = CostCards.Count(c => c.Kind == kind);
                foreach (var cost in Costs)
                {
                    var open = cost.GetCount(kind, x);
                    var done = Math.Min(open, picked);
                    (open, picked) = (open - done, picked - done);
                    if (open > 0) parts.Add((GetCostOptions(cost, kind).ToList(), Math.Max(0, CountCostOptions(cost, kind) - open)));
                }
            }
            return parts;
        }

        /// <summary>Leaves out what cannot be picked for the cost because the mana for it could not be made any more, such as the only Treasure besides the lands.</summary>
        /// <returns>All of them if that is so for each, because then something else is missing.</returns>
        internal List<CardInstance> LeaveOutNeeded(CostKind kind, List<CardInstance> cards)
        {
            bool LeavesEnough(CardInstance card)
            {
                if (card.Zone != ZoneType.Battlefield || card.Effective.ManaOptions.Count == 0) return true;
                CostCards.Add((kind, card.InstanceId));
                var isEnough = CanPayNow;
                CostCards.RemoveAt(CostCards.Count - 1);
                return isEnough;
            }
            if (Mana == null) return cards;
            var kept = State.Ask(() => cards.Where(LeavesEnough).ToList());
            return kept.Count > 0 ? kept : cards;
        }

        /// <summary>The mana to spend with the current choices, or null.</summary>
        public IReadOnlyList<ManaUnit> FindPayment()
        {
            if (Mana == null) return null;
            if (_planned != null && Player.ManaPool.Contains(_planned)) return _planned;
            return Mana.TryPay(Player.ManaPool, Terms, out var payment) ? payment : null;
        }

        /// <summary>
        /// For "casts it if able": whether the player has to cast it this way. Nobody has to tap anything for mana, or to show that a hidden
        /// card fits (118.8c).
        /// </summary>
        internal bool IsOwed => (Mana == null || FindPayment() != null) && Costs.All(c => new[] { c.Discard, c.Exile, c.Reveal }.All(f => f == null || f.IsAnyCard));

        /// <summary>"Each spell that would cost less than three mana to cast costs three mana to cast": what is missing is generic mana.</summary>
        private int FindExtraGeneric(int x, int phyrexianPaidWithLife)
        {
            if (Mana == null) return ExtraGeneric;
            var extra = FindExtra(x);
            if (Face == null || IsOnlyPayment) return extra;
            var least = State.FindRules(RuleType.LeastSpellCost, Player).Select(r => r.Ability.Rule.Number).DefaultIfEmpty(0).Max();
            var generic = Mana.FindGeneric(x) + extra;
            var missing = least - (Mana.ManaValue - Mana.Generic - phyrexianPaidWithLife + Math.Max(0, generic));
            return missing <= 0 ? extra : extra + missing + Math.Max(0, -generic);
        }

        /// <summary>What changes the cost with the choices so far, and what the mana is for.</summary>
        internal PaymentTerms Terms => _finalTerms ?? GetTerms(X, PhyrexianPaidWithLife);

        /// <summary>So much mana it takes at least, with the choices so far.</summary>
        internal int LeastMana => Mana.CountLeast(Terms);

        /// <summary>What to pay for the mana cost with the choices so far, such as "{5}{R}" for Blasphemous Act with three creatures, or "{1}{U} and 2 life".</summary>
        internal string DescribePrice() => Mana.Describe(Terms) + (PhyrexianPaidWithLife == 0 ? "" : $" and {PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol} life");

        private PaymentTerms GetTerms(int x, int phyrexianPaidWithLife) => new PaymentTerms
        {
            X = x,
            PhyrexianPaidWithLife = phyrexianPaidWithLife,
            ExtraGeneric = FindExtraGeneric(x, phyrexianPaidWithLife) - (AssistedMana ?? 0),
            PrefersSnow = Face?.Behavior.CountsSnowMana == true,
            Wishes = Face?.Behavior.ManaWishes ?? Array.Empty<IReadOnlyList<ManaType>>(),
            OnlyColor = Ability is ActivatedAbility used && used.OnlyChosenColor && ManaCost.TryParseColor(Card.ChosenType, out var only) ? only : (Ability as ActivatedAbility)?.OnlyColor,
            Purpose = _assisted != null ? _assisted.CreatePurpose() : IsOnlyPayment && !IsForMana ? null : CreatePurpose()
        };

        private ManaPurpose CreatePurpose()
        {
            var purpose = Face != null ? ManaPurpose.Cast(Card, FaceIndex) : Ability is ActivatedAbility activated ? ManaPurpose.Activate(Card, activated) : ManaPurpose.Activate(Card);
            purpose.HasX = Mana?.XCount > 0;
            if (Face != null) (purpose.Option, purpose.CasterId) = (NamesOfOptions, Player.PlayerId);
            return purpose;
        }

        /// <summary>
        /// Colored mana comes off first, and what the cost does not have of it is generic mana. (118.7b, 118.7c) That also counts against
        /// commander tax and X, so it is kept apart.
        /// </summary>
        private ManaCost TakeOff(ManaCost mana, ManaCost less, bool isOnlyColored)
        {
            _extraGeneric -= less.Generic;
            if (less.Symbols.Count == 0) return mana;
            mana = mana.MinusColored(less, out var left);
            if (!isOnlyColored) _extraGeneric -= left;
            return mana;
        }

        /// <summary>What was chosen to cast it with, such as "Flashback + Kicker", or null.</summary>
        private string NamesOfOptions => CastingOption.JoinNames(Permission?.Name, Option?.Name);

        /// <summary>Adds commander tax and additional costs first, and then takes reductions off.</summary>
        private void ApplyCostChanges(ManaCost mana)
        {
            // Something like "costs {X} less, where X is the greatest toughness among creatures you control" can depend on the hand as well.
            var looksAtOthers = new[] { Face.Behavior.CostsLess, Option?.CostsLess, Permission?.CostsLess }.Any(a => a != null && (a.Text.Contains("power") || a.Text.Contains("toughness")));
            State.Without(Card, looksAtOthers, () => Card.WhenCastWith(NamesOfOptions, () => ChangeCosts(mana)));
        }

        private bool ChangeCosts(ManaCost mana)
        {
            foreach (var cost in Costs) mana = mana.Plus(cost.Mana);
            _extraGeneric = Tax;

            var changes = State.FindStatics(s => s.CostChange != null).Where(s =>
            {
                var change = s.Ability.CostChange;
                var isByX = HasXInManaCost && change.Spells.LimitsManaValue && change.Times == null && change.TimesFor == null && change.TimesForCaster == null && !change.IsForEachTarget && change.IfTarget == null && change.Less?.Colors.Any() != true;
                if (change.Caster != Side.Any && (s.ControllerId == Player.PlayerId) != (change.Caster == Side.You)) return false;
                if (change.Applies != null && !Card.AsSpell(FaceIndex, () => change.Applies(new EffectContext(State, s.Source, s.ControllerId), Player, Card))) return false;
                var context = new EffectContext(State, s.Source, change.Spells.Side == Side.Any ? Player.PlayerId : s.ControllerId);
                if (!isByX) return change.Spells.MatchesSpell(Card, FaceIndex, context);
                _extraByManaValue.Add((x => change.Spells.MatchesSpell(Card, FaceIndex, context, FindManaValue(x)), (change.More?.Generic ?? 0) - (change.Less?.Generic ?? 0)));
                return false;
            }).ToList();
            foreach (var found in changes.Where(s => s.Ability.CostChange.IsForTargets))
            {
                var (change, context) = (found.Ability.CostChange, new EffectContext(State, found.Source, found.ControllerId));
                // "A creature" is one on the battlefield, and not a creature card in a graveyard (109.2).
                AddTargetReduction((GameTarget t) => (change.IfTargetsYou && t.PlayerId == found.ControllerId) ||
                    (t.CardId is int id && State.GetCard(id).Zone == ZoneType.Battlefield && change.IfTarget?.Matches(State.GetCard(id), context) == true) ? (change.Less?.Generic ?? 0) - (change.More?.Generic ?? 0) : 0);
            }
            if (Face.Behavior.CostsLessForTarget != null) AddTargetReduction(c => Face.Behavior.CostsLessForTarget(c, Context));
            if (Face.Behavior.CostsLessForStackTarget != null) AddTargetReduction((StackItem i) => Face.Behavior.CostsLessForStackTarget(i, Context));
            foreach (var change in changes.Select(s => s.Ability.CostChange).Where(c => c.IsForEachTarget)) AddReductionForEachTarget((change.Less?.Generic ?? 0) - (change.More?.Generic ?? 0));
            var always = changes.Where(s => !s.Ability.CostChange.IsForTargets && !s.Ability.CostChange.IsForEachTarget).Select(s =>
            {
                var (change, context) = (s.Ability.CostChange, new EffectContext(State, s.Source, s.ControllerId));
                return (Change: change, Times: (change.TimesFor == null ? (int?)null : Card.AsSpell(FaceIndex, () => change.TimesFor(context, Card))) ?? change.TimesForCaster?.Invoke(Player) ?? change.Times?.Evaluate(context) ?? 1);
            }).ToList();

            foreach (var (change, times) in always.Where(c => c.Change.More != null))
            {
                for (var i = 0; i < times; i++) mana = mana.Plus(change.More);
            }
            foreach (var (change, times) in always.Where(c => c.Change.Less != null && c.Times > 0))
            {
                for (var i = 0; i < times; i++) mana = TakeOff(mana, change.Less, change.ReducesOnlyColored);
            }
            if (Face.Behavior.ColoredCostsLess is (ManaCost less, Condition when) && when.IsMet(Context)) mana = TakeOff(mana, less, false);
            if (Option?.TakesOff != null) mana = TakeOff(mana, Option.TakesOff, false);
            if (NamesOfOptions is string names)
            {
                foreach (var rule in State.FindRules(RuleType.OptionCostsLess, Player).Where(r => CastingOption.Includes(names, r.Ability.Rule.Keyword)))
                {
                    _extraGeneric -= rule.Ability.Rule.Amount.Evaluate(new EffectContext(State, rule.Source, rule.ControllerId));
                }
            }
            _extraGeneric -= (Face.Behavior.CostsLess?.Evaluate(Context) ?? 0) + (Option?.CostsLess?.Evaluate(Context) ?? 0) + (Permission?.CostsLess?.Evaluate(Context) ?? 0);
            if (State.FindRules(RuleType.PaysLifeForBlack, Player).Any()) mana = mana.WithPhyrexianBlack();
            foreach (var rule in State.FindRules(RuleType.PaysLifeForOneSymbol, Player).Where(r => r.Ability.Rule.Cards.MatchesSpell(Card, FaceIndex, new EffectContext(State, r.Source, r.ControllerId))))
            {
                mana = mana.WithOnePhyrexian(rule.Ability.Rule.ManaSymbol);
            }
            // The last reduction, because the symbols that are left matter for it.
            if (Face.Behavior.ColoredCostsLessForSpell is (ManaCost colored, CardFilter spells)) AddColoredTargetReduction(mana, colored, i => i.Kind == StackItemKind.Spell && spells.Matches(State.GetCard(i.SourceCardId), Context));
            Mana = mana;
            return true;
        }
    }
}

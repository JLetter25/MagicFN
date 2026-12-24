using System;
using System.Collections.Generic;
using System.Linq;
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
    internal sealed class Announcement
    {
        private Announcement(GameState state, PlayerState player, CardInstance card, Ability ability, CardSnapshot snapshot = null)
        {
            State = state;
            Player = player;
            Card = card;
            Ability = ability;
            Context = new EffectContext(state, card, player.PlayerId, snapshot);
        }

        /// <param name="state">The game.</param>
        /// <param name="player">Who casts it.</param>
        /// <param name="card">Wherever it is now.</param>
        /// <param name="faceIndex">The face to cast.</param>
        /// <param name="option">An alternative or optional cost, or null for just the mana cost.</param>
        /// <param name="tapsForMana">Whether permanents are tapped for mana that is not in the pool.</param>
        public static Announcement ForSpell(GameState state, PlayerState player, CardInstance card, int faceIndex, CastingOption option, bool tapsForMana)
        {
            var face = card.GetFace(faceIndex);
            var behavior = face.Behavior;
            var spell = new Announcement(state, player, card, option?.Ability ?? behavior.Spell)
            {
                Face = face,
                FaceIndex = faceIndex,
                Option = option,
                Costs = new[] { behavior.AdditionalCost, option?.Extra }.Where(c => c != null).ToList(),
                Tax = ActionRules.GetCommanderTax(state, player.PlayerId, card.InstanceId),
                TapsForMana = tapsForMana
            };
            var mana = option?.IsWithoutMana == true ? ManaCost.Parse("{0}") : option?.InsteadOfMana ?? face.ManaCost;
            if (mana != null) spell.ApplyCostChanges(mana);
            return spell;
        }

        public static Announcement ForActivated(GameState state, PlayerState player, CardInstance card, ActivatedAbility ability, bool tapsForMana) =>
            new Announcement(state, player, card, ability)
            {
                Costs = new[] { ability.Cost },
                Mana = ability.Cost.Mana ?? ManaCost.Parse("{0}"),
                TapsForMana = tapsForMana
            };

        /// <summary>For a cost that a player may pay while something resolves.</summary>
        public static Announcement ForPayment(GameState state, PlayerState player, CardInstance source, Cost cost, bool tapsForMana = false) =>
            new Announcement(state, player, source, null)
            {
                Costs = new[] { cost },
                Mana = cost.Mana ?? ManaCost.Parse("{0}"),
                IsOnlyPayment = true,
                TapsForMana = tapsForMana
            };

        /// <param name="state">The game.</param>
        /// <param name="player">Who controls it.</param>
        /// <param name="card">The card with the ability.</param>
        /// <param name="ability">What triggered.</param>
        /// <param name="snapshot">The card as it was at that moment, because it may have left since.</param>
        public static Announcement ForTriggered(GameState state, PlayerState player, CardInstance card, TriggeredAbility ability, CardSnapshot snapshot) =>
            new Announcement(state, player, card, ability, snapshot);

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

        /// <summary>Everything to pay besides <see cref="Mana"/>, which already contains their mana parts.</summary>
        public IReadOnlyList<Cost> Costs { get; private set; } = Array.Empty<Cost>();

        /// <summary>Null when there is no way to pay, as for a card without a mana cost.</summary>
        public ManaCost Mana { get; private set; }
        public int Tax { get; private set; }

        private bool IsOnlyPayment { get; set; }

        /// <summary>True when mana that is not in the pool yet counts too, because permanents are tapped for it in the end.</summary>
        private bool TapsForMana { get; set; }

        /// <summary>Commander tax plus cost increases minus reductions.</summary>
        private int ExtraGeneric { get; set; }

        // What has been chosen so far.
        public List<int> Modes { get; set; } = new List<int>();
        public int X
        {
            get => Context.AnnouncedX;
            set => Context.AnnouncedX = value;
        }
        public int PhyrexianPaidWithLife { get; set; }
        public List<GameTarget> Targets { get; set; } = new List<GameTarget>();
        public List<int> CardsToSacrifice { get; } = new List<int>();
        public List<int> CardsToDiscard { get; } = new List<int>();
        public List<int> CardsToExile { get; } = new List<int>();

        /// <summary>False when the engine does not know what the spell does. It then accepts any targets.</summary>
        public bool IsKnown => Ability != null || Face == null || Face.IsPermanent;
        public bool HasX => Mana?.XCount > 0 || Costs.Any(c => c.HasX);

        /// <summary>The targets for the chosen modes, or the thing that an Aura is going to enchant.</summary>
        public IReadOnlyList<TargetSpec> TargetSpecs
        {
            get
            {
                if (Ability != null) return Modes.SelectMany(m => Ability.Modes[m].Targets).ToList();
                return Face?.Behavior.Enchant != null ? new[] { Face.Behavior.Enchant } : Array.Empty<TargetSpec>();
            }
        }

        /// <summary>Modes that could be chosen now, because there are targets for them.</summary>
        public IEnumerable<int> GetPossibleModes() => Ability == null
            ? Enumerable.Empty<int>()
            : Enumerable.Range(0, Ability.Modes.Count).Where(m => Targeting.CanChooseAll(Ability.Modes[m].Targets, Context));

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
            else if (GetPossibleModes().Count() < Ability.MinimumModes)
            {
                return $"There is no legal target for {name}.";
            }
            if (Face != null && Mana == null) return $"{name} has no mana cost, so it cannot be cast this way.";
            return FindCostProblem() ?? (GetPhyrexianChoices(0).Any() ? null : $"There is not enough mana in your pool for {name}.");
        }

        /// <summary>Checks everything about the costs except mana.</summary>
        public string FindCostProblem()
        {
            foreach (var cost in Costs)
            {
                if (cost.TapsSource && Card.IsTapped) return $"{Card.Name} is already tapped.";
                if (cost.TapsSource && Card.IsHeldBySummoningSickness) return $"{Card.Name} has summoning sickness.";
                if (cost.Life > Player.Life) return "You do not have enough life.";
                if (cost.Loyalty < 0 && !cost.IsLoyaltyX && Card.Loyalty < -cost.Loyalty) return $"{Card.Name} does not have enough loyalty.";
                if (cost.RemovesCounterType != null && Card.GetCounters(cost.RemovesCounterType) < cost.RemovesCounterCount)
                {
                    return $"{Card.Name} does not have enough {cost.RemovesCounterType} counters.";
                }
                if (cost.Sacrifice != null && GetSacrificeOptions(cost).Count() < cost.SacrificeCount) return "There is nothing you could sacrifice.";
                if (GetDiscardOptions(cost).Count() < cost.DiscardCount) return "You do not have enough cards to discard.";
                if (cost.ExileCount > 0 && GetExileOptions(cost).Count() < cost.ExileCount) return "You do not have the cards to exile from your hand.";
            }
            return null;
        }

        public IEnumerable<CardInstance> GetSacrificeOptions(Cost cost) => Player.Battlefield.Where(c =>
            !CardsToSacrifice.Contains(c.InstanceId) && !(cost.SacrificesSource && c == Card) && cost.Sacrifice.Matches(c, Context));

        public IEnumerable<CardInstance> GetDiscardOptions(Cost cost) => Player.Hand.Where(c =>
            c != Card && !CardsToDiscard.Contains(c.InstanceId) && !CardsToExile.Contains(c.InstanceId) && cost.Discard?.Matches(c, Context) != false);

        public IEnumerable<CardInstance> GetExileOptions(Cost cost) => Player.Hand.Where(c =>
            c != Card && !CardsToDiscard.Contains(c.InstanceId) && !CardsToExile.Contains(c.InstanceId) && cost.Exile.Matches(c, Context));

        /// <summary>The largest X that can be paid.</summary>
        public int GetMaximumX()
        {
            if (Costs.Any(c => c.IsLoyaltyX)) return Card.Loyalty;
            var available = TapsForMana && Mana.XCount > 0 ? ManaPlanner.CountAvailable(State, Player) : Player.ManaPool.Total;
            var x = Mana.XCount == 0 ? 0 : available / Mana.XCount + Math.Max(0, -ExtraGeneric);
            while (x > 0 && !GetPhyrexianChoices(x).Any()) x--;
            return x;
        }

        /// <summary>For how many Phyrexian symbols life can be paid, given a value for X.</summary>
        public IEnumerable<int> GetPhyrexianChoices(int x) => Mana == null
            ? Enumerable.Empty<int>()
            : Enumerable.Range(0, Mana.PhyrexianCount + 1).Where(count =>
                Costs.Sum(c => c.Life) + count * ManaCost.LifePerPhyrexianSymbol <= Player.Life && CanPayMana(GetTerms(x, count)));

        private bool CanPayMana(PaymentTerms terms) => TapsForMana ? FindTaps(terms) != null : Mana.TryPay(Player.ManaPool, terms, out _);

        /// <summary>What to tap for the mana that is still missing with the current choices, or null when that is not possible.</summary>
        public IReadOnlyList<(CardInstance Card, ManaOption Option)> FindTaps() => TapsForMana && Mana != null ? FindTaps(GetTerms(X, PhyrexianPaidWithLife)) : null;

        private IReadOnlyList<(CardInstance Card, ManaOption Option)> FindTaps(PaymentTerms terms) => ManaPlanner.FindTaps(State, Player, Mana, terms,
            Costs.Any(c => c.TapsSource || c.SacrificesSource) ? Card : null, canSacrifice: Costs.All(c => c.Sacrifice == null));

        /// <summary>The mana to spend with the current choices, or null.</summary>
        public IReadOnlyList<ManaUnit> FindPayment() =>
            Mana != null && Mana.TryPay(Player.ManaPool, GetTerms(X, PhyrexianPaidWithLife), out var payment) ? payment : null;

        private PaymentTerms GetTerms(int x, int phyrexianPaidWithLife) => new PaymentTerms
        {
            X = x,
            PhyrexianPaidWithLife = phyrexianPaidWithLife,
            ExtraGeneric = ExtraGeneric,
            Purpose = IsOnlyPayment ? null : Face != null ? ManaPurpose.Cast(Face, FaceIndex == Card.CurrentFaceIndex ? Card : null) : ManaPurpose.Activate(Card)
        };

        /// <summary>Adds commander tax and additional costs first, and then takes reductions off.</summary>
        private void ApplyCostChanges(ManaCost mana)
        {
            foreach (var cost in Costs) mana = mana.Plus(cost.Mana);
            ExtraGeneric = Tax;

            var changes = State.FindStatics(s => s.CostChange != null).Where(s =>
            {
                var change = s.Ability.CostChange;
                if (change.Caster != Side.Any && (s.Source.ControllerId == Player.PlayerId) != (change.Caster == Side.You)) return false;
                return MatchesSpell(change.Spells, s.Source);
            }).Select(s => s.Ability.CostChange).ToList();

            foreach (var more in changes.Where(c => c.More != null)) mana = mana.Plus(more.More);
            foreach (var change in changes.Where(c => c.Less != null))
            {
                // Generic reductions also count against commander tax and X, so they are kept apart.
                if (change.Less.Colors.Any()) mana = mana.Minus(change.Less, change.ReducesOnlyColored);
                else ExtraGeneric -= change.Less.Generic;
            }
            ExtraGeneric -= Face.Behavior.CostsLess?.Evaluate(Context) ?? 0;
            Mana = mana;
        }

        /// <summary>The filter looks at the face that is being cast and not at the one that is up.</summary>
        private bool MatchesSpell(CardFilter spells, CardInstance source)
        {
            if (FaceIndex == Card.CurrentFaceIndex) return spells.Matches(Card, new EffectContext(State, source, Player.PlayerId));
            return (spells.AnyOf.Count == 0 || spells.AnyOf.Any(Face.HasType)) && spells.AllOf.All(Face.HasType) && !spells.NoneOf.Any(Face.HasType) &&
                   (spells.Colors.Count == 0 || spells.Colors.Any(Face.Colors.Contains)) && !spells.NotColors.Any(Face.Colors.Contains) &&
                   spells.FitsChosenType(Face.HasType, source.ChosenType);
        }
    }
}

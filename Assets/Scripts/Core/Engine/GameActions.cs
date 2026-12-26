using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Something a player wants to do. Actions are plain data, so a game can be replayed from its seed,
    /// its decks and its list of actions.
    /// </summary>
    public abstract class GameAction
    {
        protected GameAction(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }

        /// <summary>A short label for buttons and logs.</summary>
        public abstract string Describe(GameState state);
    }

    public sealed class PassPriority : GameAction
    {
        public PassPriority(int playerId) : base(playerId) { }

        public override string Describe(GameState state) => "Pass priority";
    }

    public sealed class Concede : GameAction
    {
        public Concede(int playerId) : base(playerId) { }

        public override string Describe(GameState state) => "Concede";
    }

    public sealed class PlayLand : GameAction
    {
        public PlayLand(int playerId, int cardId, int faceIndex = 0) : base(playerId)
        {
            CardId = cardId;
            FaceIndex = faceIndex;
        }

        public int CardId { get; }
        public int FaceIndex { get; }

        public override string Describe(GameState state) => $"Play land: {state.GetCard(CardId).GetFace(FaceIndex).Name}";
    }

    public sealed class TapForMana : GameAction
    {
        /// <param name="playerId">The controller of the permanent.</param>
        /// <param name="cardId">The permanent to tap.</param>
        /// <param name="optionIndex">Position in the <see cref="Characteristics.ManaOptions"/> of <see cref="CardInstance.Effective"/>.</param>
        public TapForMana(int playerId, int cardId, int optionIndex = 0) : base(playerId)
        {
            CardId = cardId;
            OptionIndex = optionIndex;
        }

        public int CardId { get; }
        public int OptionIndex { get; }

        public override string Describe(GameState state)
        {
            var card = state.GetCard(CardId);
            return Describe(state, card, card.Effective.ManaOptions[OptionIndex]);
        }

        /// <summary>"{W}{W}{W}", "12 x {G}" or "3 mana in any colors": what a mana ability adds now.</summary>
        internal static string DescribeMana(GameState state, CardInstance card, ManaOption option)
        {
            // How much it is can depend on what is sacrificed for it, which nobody has chosen yet.
            if (option.CountOf != null && option.Sacrifice != null) return $"{ManaCost.Format(option.Produces)} x {option.CountOf.Text}";
            var mana = ManaUses.FindOwnMana(state, state.GetPlayer(card.ControllerId), card, option).Select(unit => unit.Type).ToList();
            if (mana.Count == 0) return "no mana";
            if (option.AnyCombinationOf is IReadOnlyList<ManaType> types) return $"{mana.Count} mana in {(types.Count >= 5 ? "any colors" : $"any combination of {string.Join(" and ", types.Select(type => $"{{{type}}}"))}")}";
            return mana.Count <= 7 ? ManaCost.Format(mana) : $"{mana.Count / option.Produces.Count} x {ManaCost.Format(option.Produces)}";
        }

        internal static string Describe(GameState state, CardInstance card, ManaOption option)
        {
            // Other cards can change what it costs.
            var price = option.Cost == null ? null : Announcement.ForMana(state, state.GetPlayer(card.ControllerId), card, option).FindPriceNow();
            return $"{(option.TapsSource ? "Tap" : "Use")} {card.Name} for {DescribeMana(state, card, option)}" +
                (option.IsForAnother ? " for another player" : "") +
                (option.Restriction == null ? "" : " " + option.Restriction.For(card).Text) +
                (price == null || price.ManaValue == 0 ? "" : $" (pay {price.Text})") +
                (option.LifeCost == 0 ? "" : $" (pay {option.LifeCost} life)") +
                (option.Extra == null ? "" : $" ({Regex.Replace(option.Extra.Text, @"\bthis\b", "it")})") +
                (option.LifeGain == 0 ? "" : $" (gain {option.LifeGain} life)") +
                (option.SacrificesSource ? " (sacrifice it)" : "") +
                (option.Sacrifice == null ? "" : $" (sacrifice {Wording.One(option.Sacrifice.Text)})") +
                (option.DamageToController == 0 ? "" : $" (take {option.DamageToController} damage)");
        }
    }

    /// <summary>
    /// Casts a spell. Choices that are left out are asked for one after the other, and the spell can be taken
    /// back until it is paid for. When everything is given, it goes on the stack at once.
    /// </summary>
    public sealed class CastSpell : GameAction
    {
        /// <summary>The <see cref="Option"/> for paying just the mana cost.</summary>
        public const string Normally = "Normally";

        /// <param name="playerId">Who casts it.</param>
        /// <param name="cardId">The card.</param>
        /// <param name="faceIndex">See <see cref="CardInstance.PlayableFaces"/>.</param>
        /// <param name="targets">One per target in the chosen modes, with GameTarget.None for "up to one" that is not used.</param>
        /// <param name="modes">Positions of the modes of a "choose one" spell.</param>
        /// <param name="option">The name of a <see cref="Cards.CastingOption"/> such as "Overload", or <see cref="Normally"/>.</param>
        /// <param name="x">The value of {X}.</param>
        /// <param name="phyrexianPaidWithLife">How many Phyrexian symbols are paid with 2 life each.</param>
        public CastSpell(int playerId, int cardId, int faceIndex = 0, IReadOnlyList<GameTarget> targets = null,
            IReadOnlyList<int> modes = null, string option = null, int? x = null, int? phyrexianPaidWithLife = null) : base(playerId)
        {
            CardId = cardId;
            FaceIndex = faceIndex;
            Targets = targets ?? Array.Empty<GameTarget>();
            Modes = modes ?? Array.Empty<int>();
            Option = option;
            X = x;
            PhyrexianPaidWithLife = phyrexianPaidWithLife;
        }

        public int CardId { get; }
        public int FaceIndex { get; }

        /// <summary>For a card the engine does not know, it only checks that each target exists.</summary>
        public IReadOnlyList<GameTarget> Targets { get; }
        public IReadOnlyList<int> Modes { get; }
        public string Option { get; }
        public int? X { get; }
        public int? PhyrexianPaidWithLife { get; }

        /// <summary>
        /// The game taps permanents for the mana that is not in the pool, once everything else is settled. Taking the
        /// spell back until then costs nothing.
        /// </summary>
        public bool TapsForMana { get; set; }

        /// <summary>
        /// Once it is certain what the spell costs, the player makes mana for it themselves, also with what the game never uses by itself, such as Ashnod's
        /// Altar (601.2g). It taps only for the rest. Whoever takes the spell back then keeps the mana that they have made.
        /// </summary>
        public bool PaysByHand { get; set; }

        /// <summary>
        /// For a spell with assist: the players who can be asked to pay for some of its generic mana, once everything else about it is settled (702.132a). The player
        /// chooses one of them, who then says how much they pay. Nobody else is asked, so the spell can only be cast with their help when they are named here.
        /// </summary>
        public IReadOnlyList<int> Assistants { get; set; } = Array.Empty<int>();

        internal const string ByHand = " (make the mana yourself)";

        public override string Describe(GameState state)
        {
            var face = state.GetCard(CardId).GetFace(FaceIndex);
            var tax = ActionRules.GetCommanderTax(state, PlayerId, CardId);
            if (face.Name == Cards.FaceDown.Name) return $"Cast {state.GetCard(CardId).GetFace(0).Name} face down {{3}}" + (tax == 0 ? "" : $" + {{{tax}}} commander tax") + (PaysByHand ? ByHand : "");
            // With another cost, the mana cost in the corner would be misleading.
            var name = Option ?? (face.Behavior.NeedsOption && face.Behavior.CastingOptions.Count == 1 ? face.Behavior.CastingOptions[0].Name : null);
            var option = face.Behavior.CastingOptions.FirstOrDefault(o => o.Name == name);
            if (name == null && FaceIndex == SpecialFace.Alternate) name = Cards.AlternateFace.Prototype;
            var cost = option?.InsteadOfMana == null && option?.IsWithoutMana != true ? face.ManaCost?.Text
                : string.Join(", ", new[] { option.InsteadOfMana?.Text, option.Extra?.Text }.Where(t => t != null));
            return $"Cast {face.Name} {cost}" + (tax == 0 ? "" : $" + {{{tax}}} commander tax") + (name == null ? "" : $" ({name})") + (PaysByHand ? ByHand : "");
        }
    }

    /// <summary>
    /// Uses an ability that goes on the stack, including loyalty, equip and cycling abilities. Missing choices are
    /// asked for as with <see cref="CastSpell"/>. Mana abilities are <see cref="TapForMana"/> instead.
    /// </summary>
    public sealed class ActivateAbility : GameAction
    {
        /// <param name="playerId">The controller of the card.</param>
        /// <param name="cardId">The card with the ability.</param>
        /// <param name="abilityIndex">Position in the <see cref="Characteristics.Activated"/> of <see cref="CardInstance.Effective"/>.</param>
        /// <param name="targets">One per target.</param>
        /// <param name="modes">For "choose one".</param>
        /// <param name="x">The value of {X}, or the loyalty for "-X".</param>
        public ActivateAbility(int playerId, int cardId, int abilityIndex = 0, IReadOnlyList<GameTarget> targets = null,
            IReadOnlyList<int> modes = null, int? x = null) : base(playerId)
        {
            CardId = cardId;
            AbilityIndex = abilityIndex;
            Targets = targets ?? Array.Empty<GameTarget>();
            Modes = modes ?? Array.Empty<int>();
            X = x;
        }

        public int CardId { get; }
        public int AbilityIndex { get; }
        public IReadOnlyList<GameTarget> Targets { get; }
        public IReadOnlyList<int> Modes { get; }
        public int? X { get; }

        /// <inheritdoc cref="CastSpell.TapsForMana"/>
        public bool TapsForMana { get; set; }

        /// <inheritdoc cref="CastSpell.PaysByHand"/>
        public bool PaysByHand { get; set; }

        public override string Describe(GameState state)
        {
            var card = state.GetCard(CardId);
            return $"{card.Name}: {card.Effective.Activated[AbilityIndex].Text}" + (PaysByHand ? CastSpell.ByHand : "");
        }
    }

    public sealed class DeclareAttackers : GameAction
    {
        /// <param name="playerId">The active player.</param>
        /// <param name="attacks">Empty to attack with nothing.</param>
        public DeclareAttackers(int playerId, params AttackDeclaration[] attacks) : base(playerId)
        {
            Attacks = attacks;
        }

        public IReadOnlyList<AttackDeclaration> Attacks { get; }

        /// <summary>
        /// Whether the player is asked before they pay for the attack, if they could make mana for it that the game does not make by itself, such as with
        /// Ashnod's Altar. They can still take the attack back then.
        /// </summary>
        public bool PaysByHand { get; set; }

        public override string Describe(GameState state)
        {
            if (Attacks.Count == 0) return "Attack with nothing";
            return "Attack " + string.Join("; ", Attacks.GroupBy(a => a.Target).Select(group =>
                $"{NameOf(state, group.Key)} with {string.Join(", ", group.Select(a => state.GetCard(a.AttackerId).Name))}"));
        }

        internal static string NameOf(GameState state, GameTarget target) => state.NameOf(target);
    }

    public sealed class DeclareBlockers : GameAction
    {
        /// <param name="playerId">The defending player.</param>
        /// <param name="blocks">Empty to block nothing.</param>
        public DeclareBlockers(int playerId, params BlockDeclaration[] blocks) : base(playerId)
        {
            Blocks = blocks;
        }

        public IReadOnlyList<BlockDeclaration> Blocks { get; }

        /// <inheritdoc cref="DeclareAttackers.PaysByHand"/>
        public bool PaysByHand { get; set; }

        public override string Describe(GameState state) => Blocks.Count == 0
            ? "Block nothing"
            : "Block: " + string.Join("; ", Blocks.Select(b =>
                $"{state.GetCard(b.BlockerId).Name} blocks {state.GetCard(b.AttackerId).Name}"));
    }

    /// <summary>
    /// Divides an attacker's combat damage among several blockers and, with trample, what it attacks. Or a blocker's among several
    /// attackers. Without any parts the game asks for one after the other how much it gets.
    /// </summary>
    public sealed class AssignDamage : GameAction
    {
        public AssignDamage(int playerId, int creatureId, params DamageAssignment[] parts) : base(playerId)
        {
            CreatureId = creatureId;
            Parts = parts;
        }

        public int CreatureId { get; }
        public IReadOnlyList<DamageAssignment> Parts { get; }

        public override string Describe(GameState state) => Parts.Count == 0 ? "Divide It Yourself" : $"{state.GetCard(CreatureId).Name} deals " +
            string.Join(", ", Parts.Select(p => $"{p.Amount} to {DeclareAttackers.NameOf(state, p.Target)}"));
    }

    public sealed class ResolveChoice : GameAction
    {
        /// <param name="playerId">The player who was asked.</param>
        /// <param name="choiceId">The <see cref="PendingChoice.Id"/>, so that a late answer to an old question is refused.</param>
        /// <param name="optionIndex">Position in <see cref="PendingChoice.Options"/>.</param>
        public ResolveChoice(int playerId, int choiceId, int optionIndex) : base(playerId)
        {
            ChoiceId = choiceId;
            OptionIndex = optionIndex;
        }

        public int ChoiceId { get; }
        public int OptionIndex { get; }

        public override string Describe(GameState state) => state.PendingChoice?.Id == ChoiceId
            ? state.PendingChoice.Options[OptionIndex].Label
            : $"Option {OptionIndex + 1}";
    }

    public readonly struct ActionResult
    {
        private ActionResult(string error)
        {
            Error = error;
        }

        /// <summary>Why the action is not allowed, or null when it was carried out.</summary>
        public string Error { get; }
        public bool IsAccepted => Error == null;

        internal static ActionResult Accepted => default;
        internal static ActionResult Rejected(string error) => new ActionResult(error);

        public override string ToString() => Error ?? "Accepted";
    }
}

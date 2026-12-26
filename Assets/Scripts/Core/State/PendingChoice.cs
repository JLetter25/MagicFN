using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.State
{
    public enum ChoiceType
    {
        Mulligan,
        PutCardOnBottom,
        DiscardToHandSize,
        /// <summary>Which of several legendary permanents with the same name to keep.</summary>
        LegendRule,
        /// <summary>To which sector a creature belongs, for Space Beleren (702.158).</summary>
        Sector,
        /// <summary>A commander went to the graveyard or exile and may move on to the command zone.</summary>
        CommanderReturn,
        /// <summary>A commander is about to go to its owner's hand or library and may go to the command zone instead.</summary>
        CommanderRedirect,
        /// <summary>Which way to cast a spell, for example normally or with overload or kicker.</summary>
        CastingOption,
        /// <summary>"Choose one".</summary>
        Mode,
        /// <summary>The value of {X}.</summary>
        X,
        Target,
        /// <summary>How many Phyrexian mana symbols to pay with life.</summary>
        PhyrexianPayment,
        /// <summary>One of several cards or permanents, for example to discard, sacrifice or find.</summary>
        Card,
        /// <summary>"You may".</summary>
        YesOrNo,
        /// <summary>Whether to pay a cost while something resolves. Mana abilities are offered as well.</summary>
        Payment,
        Color,
        /// <summary>One of the creature types. The label of the option is the type.</summary>
        CreatureType,
        /// <summary>The name of a card.</summary>
        CardName,
        /// <summary>Which of several abilities that triggered at the same time goes on the stack first.</summary>
        TriggerOrder,
        /// <summary>One of several opponents, for example the protector of a battle.</summary>
        Player,
        /// <summary>How much of the damage or how many of the counters one of several targets gets.</summary>
        Division,
        /// <summary>Whether to reveal a card with miracle as it is drawn.</summary>
        Miracle,
        /// <summary>Whether a permanent goes on top of its owner's library instead of into the graveyard.</summary>
        LibraryInstead,
        /// <summary>Which of several things happens to a card instead of going to a graveyard.</summary>
        InsteadOfGraveyard,
        /// <summary>Which of several things is lost instead of a permanent that would be destroyed.</summary>
        InsteadOfDestruction,
        /// <summary>In which order several effects change damage before it is dealt.</summary>
        InsteadOfDamage,
        /// <summary>Which damage "the next 3 damage" is, when several sources deal damage at the same time.</summary>
        ShieldedDamage,
        /// <summary>"A source of your choice", which can deal damage later. What is most likely to deal it comes first.</summary>
        DamageSource,

        /// <summary>How much of its combat damage a creature deals to one of those that it fights.</summary>
        CombatDamage,

        /// <summary>Which of several cards that go to the same place of a library or to the same graveyard lies above the others.</summary>
        CardOrder,

        /// <summary>Heads or tails, before a coin is flipped.</summary>
        CoinCall,

        /// <summary>Which other player is asked to help pay for a spell with assist.</summary>
        Assistant,

        /// <summary>How much that player pays.</summary>
        Assistance,

        /// <summary>Which other attacker is in a band with a creature.</summary>
        Band
    }

    public sealed class ChoiceOption
    {
        /// <param name="label">What the player reads.</param>
        /// <param name="cardId">The card it stands for, if any.</param>
        /// <param name="value">A number for whoever asked, such as the value of X.</param>
        public ChoiceOption(string label, int? cardId = null, int value = 0)
        {
            Label = label;
            CardId = cardId;
            Value = value;
        }

        public string Label { get; }
        public int? CardId { get; }
        public int Value { get; }

        /// <summary>Set for the options of a Target question, otherwise None.</summary>
        public GameTarget Target { get; internal set; }

        /// <summary>For "All of them": the targets that are chosen at once. Otherwise null.</summary>
        internal IReadOnlyList<GameTarget> AllTargets { get; set; }

        /// <summary>For a way to cast a spell, or null.</summary>
        internal Engine.Announcement Way { get; set; }

        /// <summary>For one of the things that a spell or ability can do, or null.</summary>
        internal Cards.Mode Mode { get; set; }

        /// <summary>True for taking back a spell or ability before it is paid for.</summary>
        public bool IsCancel { get; internal set; }
    }

    /// <summary>
    /// A question that an effect asks in the middle of what it does. The effect yields it, and finds the answer
    /// in it when it goes on.
    /// </summary>
    public sealed class ChoiceRequest
    {
        public ChoiceRequest(ChoiceType type, int playerId, string prompt, IEnumerable<ChoiceOption> options, int? subjectCardId = null)
        {
            Type = type;
            PlayerId = playerId;
            Prompt = prompt;
            Options = options.ToList();
            SubjectCardId = subjectCardId;
        }

        public ChoiceType Type { get; }
        public int PlayerId { get; }
        public string Prompt { get; }
        public IReadOnlyList<ChoiceOption> Options { get; }

        /// <summary>The card the question is about, if there is a single one.</summary>
        public int? SubjectCardId { get; }

        /// <summary>
        /// The cards that the player looks at while they answer, with a word on each, such as those of a scry. Whoever is asked may know all of
        /// them. Empty when the question is only about its subject or about its options.
        /// </summary>
        public IReadOnlyList<(int CardId, string Note)> Shown { get; private set; } = Array.Empty<(int, string)>();

        /// <param name="cards">Only cards that the player may look at.</param>
        /// <param name="note">What to say about each, such as what was decided about it, or null.</param>
        internal ChoiceRequest Showing(IEnumerable<CardInstance> cards, Func<CardInstance, string> note = null)
        {
            Shown = cards.Select(c => (c.InstanceId, note?.Invoke(c) ?? "")).ToList();
            return this;
        }

        /// <summary>The same with more cards, behind those that are shown already.</summary>
        internal void ShowingMore(IEnumerable<CardInstance> cards) => Shown = Shown.Concat(cards.Select(c => (c.InstanceId, ""))).ToList();

        /// <summary>What happens if the player goes on, such as the text of the chosen mode, or null. For questions while something is cast or activated.</summary>
        public string Outcome { get; internal set; }

        /// <summary>Modes that cannot be chosen now, with the reason, so that a player does not look for them.</summary>
        public IReadOnlyList<(string Text, string Reason)> Closed { get; internal set; } = Array.Empty<(string, string)>();

        /// <summary>
        /// True when the question tells the player something. It is then asked even if there is only one answer.
        /// </summary>
        public bool IsAlwaysAsked { get; internal set; }

        /// <summary>Whether somebody else makes this choice when the player has left the game. See <see cref="OrSomebodyElse"/>.</summary>
        internal bool CanBePassedOn { get; private set; }

        /// <summary>
        /// For what a player chooses about the cards of others, such as "an opponent separates those cards into two piles". If that player has
        /// left the game, another one does it (800.4g). Payments, and what players choose for themselves, end with them.
        /// </summary>
        internal ChoiceRequest OrSomebodyElse()
        {
            CanBePassedOn = true;
            return this;
        }

        /// <summary>
        /// True when the player has left the game without answering. The answer is then the last option, which mostly means doing nothing. Where
        /// every option matters to others, such as "each player chooses a creature type", it must not count.
        /// </summary>
        internal bool WasLeftOpen { get; set; }

        /// <summary>Null until the player has answered.</summary>
        public ChoiceOption Answer { get; internal set; }

        /// <summary>The chosen card, or null for an option such as "Find nothing".</summary>
        public int? CardId => Answer.CardId;
        public int Value => Answer.Value;
        public bool IsYes => Answer.Value != 0;

        public static ChoiceRequest YesOrNo(int playerId, string prompt, int? subjectCardId, string yes = "Yes", string no = "No") =>
            new ChoiceRequest(ChoiceType.YesOrNo, playerId, prompt, new[] { new ChoiceOption(yes, value: 1), new ChoiceOption(no) }, subjectCardId);

        /// <param name="playerId">Who chooses.</param>
        /// <param name="prompt">The question.</param>
        /// <param name="cards">What can be chosen.</param>
        /// <param name="label">With {0} in place of the card's name.</param>
        /// <param name="noneLabel">The text for choosing no card, or null if that is not allowed.</param>
        public static ChoiceRequest ForCards(int playerId, string prompt, IEnumerable<CardInstance> cards, string label, string noneLabel = null)
        {
            var options = cards.Select(c => new ChoiceOption(string.Format(label, c.Name), c.InstanceId)).ToList();
            if (noneLabel != null) options.Add(new ChoiceOption(noneLabel));
            return new ChoiceRequest(ChoiceType.Card, playerId, prompt, options);
        }
    }

    /// <summary>
    /// A question that a player must answer before the game goes on. The answer is always one option; if
    /// several cards have to be picked, the game asks several times.
    /// </summary>
    public sealed class PendingChoice
    {
        internal PendingChoice(int id, ChoiceType type, int playerId, string prompt, IReadOnlyList<ChoiceOption> options,
            int? cardId = null)
        {
            Id = id;
            Type = type;
            PlayerId = playerId;
            Prompt = prompt;
            Options = options;
            CardId = cardId;
        }

        public int Id { get; }
        public ChoiceType Type { get; }
        public int PlayerId { get; }
        public string Prompt { get; }
        public IReadOnlyList<ChoiceOption> Options { get; }

        /// <summary>The card the question is about, if there is a single one.</summary>
        public int? CardId { get; }

        /// <summary>See <see cref="ChoiceRequest.Shown"/>.</summary>
        public IReadOnlyList<(int CardId, string Note)> Shown => Request?.Shown ?? Array.Empty<(int, string)>();

        /// <summary>See <see cref="ChoiceRequest.Outcome"/>.</summary>
        public string Outcome => Request?.Outcome;

        /// <summary>See <see cref="ChoiceRequest.Closed"/>.</summary>
        public IReadOnlyList<(string Text, string Reason)> Closed => Request?.Closed ?? Array.Empty<(string, string)>();

        /// <summary>Set when an effect asked, and null for questions from the rules of the game.</summary>
        internal ChoiceRequest Request { get; set; }
    }
}

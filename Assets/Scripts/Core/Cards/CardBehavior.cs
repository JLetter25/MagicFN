using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>How a permanent enters the battlefield.</summary>
    internal enum EnteringNote { LifeTotal, LifePaid, OtherCreature }

    public sealed class EntersRule
    {
        /// <summary>For "If ~ would enter, sacrifice two untapped lands instead. If you do, put ~ onto the battlefield.", or null.</summary>
        internal EntersPrice Price { get; set; }
        public bool IsTapped { get; internal set; }

        /// <summary>For "unless you control ...". Only matters with <see cref="IsTapped"/>.</summary>
        public Condition UntappedIf { get; internal set; }

        /// <summary>For "you may pay 2 life. If you don't, it enters tapped."</summary>
        public int LifeToEnterUntapped { get; internal set; }

        /// <summary>For "you may reveal an Island or Swamp card from your hand. If you don't, it enters tapped."</summary>
        public CardFilter RevealToEnterUntapped { get; internal set; }

        /// <summary>For "you may behold a Jace": one on the battlefield counts as well.</summary>
        internal bool IsBeheld { get; set; }
        /// <summary>For "As ~ enters, turn all other nontoken creatures face down." It is done before anybody can see it on the battlefield.</summary>
        internal Action<Engine.IGameEffects, CardInstance> Does { get; set; }

        /// <summary>For "enters with your choice of a flying or vigilance counter on it", or null.</summary>
        internal IReadOnlyList<string> CounterChoice { get; set; }

        public string CounterType { get; internal set; }
        public Amount CounterCount { get; internal set; }

        /// <summary>For "As ~ enters, roll X d6. It enters with ...": what is done before the counters are counted.</summary>
        internal Effect First { get; set; }

        /// <summary>What happens even before that: "look at an opponent's hand, then choose a card name".</summary>
        internal Effect BeforeChoosing { get; set; }

        /// <summary>For "You may have ~ enter tapped. If you do, you get two rad counters.": what follows then.</summary>
        internal Effect MayTapFor { get; set; }
        internal string MayTapForText { get; set; }

        /// <summary>For "enters under the control of an opponent of your choice".</summary>
        internal bool IsForOpponent { get; set; }

        /// <summary>For "enters prepared".</summary>
        internal bool IsPrepared { get; set; }

        /// <summary>For "If it's neither day nor night, it becomes day as this enters."</summary>
        internal bool StartsDay { get; set; }

        /// <summary>For "you may exchange his text box and another creature's".</summary>
        internal bool ExchangesText { get; set; }

        /// <summary>For devour: how many +1/+1 counters it gets for each creature that is sacrificed as it enters.</summary>
        internal int Devours { get; set; }

        /// <summary>For "devour land 3" and "devour Food 3". Null for creatures.</summary>
        internal Effects.CardFilter DevoursOnly { get; set; }

        /// <summary>For amplify: the counters for each revealed card. Every amplify ability works by itself (702.38b).</summary>
        internal List<int> Amplifies { get; } = new List<int>();

        /// <summary>For tribute: how many +1/+1 counters an opponent may put on it as it enters.</summary>
        internal int Tribute { get; set; }

        /// <summary>For cards with several such lines, and "if it was kicked, it enters with ...".</summary>
        internal List<(string Type, Amount Count)> MoreCounters { get; private set; } = new List<(string Type, Amount Count)>();

        /// <summary>The same with some more counters.</summary>
        internal EntersRule With(string counter, Amount count)
        {
            var copy = (EntersRule)MemberwiseClone();
            copy.MoreCounters = MoreCounters.Concat(new[] { (counter, count) }).ToList();
            return copy;
        }
    }

    /// <summary>What has to be given up, or the permanent goes to its owner's graveyard instead of entering.</summary>
    internal sealed class EntersPrice
    {
        public CardFilter Cards { get; set; }
        public int Count { get; set; }
        public bool IsDiscard { get; set; }
        public bool IsOptional { get; set; }
    }

    /// <summary>What is different about a copy: the part after "except". It belongs to what later copies copy.</summary>
    public sealed class CopyChanges
    {
        /// <summary>For "it's an artifact in addition to its other types".</summary>
        public List<string> AddTypes { get; } = new List<string>();
        public bool IsNotLegendary { get; internal set; }

        // For embalm, offspring and "except it's 1/1". Null leaves what is printed.
        public int? Power { get; internal set; }
        public int? Toughness { get; internal set; }

        /// <summary>For "its starting loyalty is 1" and "has starting loyalty X".</summary>
        internal int? Loyalty { get; set; }
        public IReadOnlyList<ManaType> Colors { get; internal set; }
        public bool HasNoManaCost { get; internal set; }

        /// <summary>For "except it has vanishing 3 if that creature doesn't have vanishing". 0 when nothing is said about it.</summary>
        internal int VanishingIfMissing { get; set; }

        /// <summary>For "except it's a 4/4 black Zombie": it loses the creature types that it had.</summary>
        internal bool ReplacesCreatureTypes { get; set; }

        /// <summary>For "except it's an artifact": it loses the card types that it had, and what belongs to them.</summary>
        internal bool ReplacesCardTypes { get; set; }

        /// <summary>For "in addition to its other colors".</summary>
        internal bool AddsColors { get; set; }

        /// <summary>For "except his name is ~": the card that enters as the copy keeps its own name.</summary>
        internal bool KeepsName { get; set; }
        internal bool LosesSoulbond { get; set; }

        /// <summary>For a token whose abilities name what has created it, which is not really a copy: see <see cref="CardBehavior.Giver"/>.</summary>
        internal (int CardId, int ZoneChanges)? Giver { get; set; }

        /// <summary>For the copies that epic makes: "except for its epic ability".</summary>
        internal bool LosesEpic { get; set; }

        /// <summary>For "its power and toughness are equal to ~'s": the card that enters as the copy keeps its own size.</summary>
        internal bool KeepsSize { get; set; }

        /// <summary>What was chosen for a card that "becomes your choice of" several things, for the player. Null for a copy of something.</summary>
        internal string Form { get; set; }

        /// <summary>The kind of counter for "except it enters with X additional +1/+1 counters on it".</summary>
        internal string CountersOfX { get; set; }

        /// <summary>For mutate: the text of the cards under it, which also counts. Null for all others.</summary>
        internal string MoreText { get; set; }

        /// <summary>For "it has haste" and abilities in quotation marks.</summary>
        public CardBehavior Abilities { get; } = new CardBehavior();

        /// <summary>Counters it enters with. With a type, only if the copy has that type.</summary>
        public List<(string Counter, string OnlyIfType)> Counters { get; } = new List<(string Counter, string OnlyIfType)>();
    }

    /// <summary>"You may have this creature enter as a copy of any creature on the battlefield."</summary>
    public sealed class CopyRule
    {
        public CopyRule(CardFilter cards, CopyChanges changes = null)
        {
            Cards = cards;
            Changes = changes;
        }

        /// <summary>The permanents that can be copied.</summary>
        public CardFilter Cards { get; }

        /// <summary>For "any creature card in a graveyard".</summary>
        internal ZoneType Zone { get; set; } = ZoneType.Battlefield;

        /// <summary>For "exile two creature cards from graveyards": it copies one, and gets +1/+1 counters for the power of the other.</summary>
        internal bool ExilesTwo { get; set; }

        /// <summary>Null for an exact copy.</summary>
        public CopyChanges Changes { get; }

        /// <summary>For exceptions that count only sometimes: gets how the card would look, what it copies, and whose it is.</summary>
        internal Func<CardCharacteristics, CardInstance, int, CopyChanges> ChangesFor { get; set; }

        /// <summary>For "When you do, exile that card." The card that was copied is what was selected.</summary>
        internal WhenYouDo WhenDone { get; set; }

        /// <summary>For "until end of turn".</summary>
        public bool IsUntilEndOfTurn { get; internal set; }

        /// <summary>It enters tapped when it copies something.</summary>
        public bool IsTapped { get; internal set; }

        /// <summary>For "enters or is turned face up". Such a copy ends when the permanent is turned face down.</summary>
        internal bool AlsoWhenTurnedUp { get; set; }
    }

    /// <summary>
    /// A way to cast a spell other than just paying its mana cost: an alternative cost such as overload, or an
    /// optional extra such as kicker.
    /// </summary>
    public sealed class CastingOption
    {
        /// <summary>Between the names of options that are used together.</summary>
        private const string Together = " + ";

        public CastingOption(string name)
        {
            Name = name;
            Parts = new[] { this };
        }

        public string Name { get; }

        /// <summary>What this consists of, such as kicker and casualty. For most only the option itself.</summary>
        internal IReadOnlyList<CastingOption> Parts { get; private set; }

        /// <summary>Whether it takes the place of the mana cost. A spell can have only one of these. (118.9a)</summary>
        internal bool IsInstead => InsteadOfMana != null || IsWithoutMana;

        /// <summary>For "as an additional cost, sacrifice a creature or pay {2}": exactly one of the options with this has to be used.</summary>
        internal bool IsOneOf { get; set; }

        /// <summary>The parts whose cost can be paid any number of times, such as multikicker and replicate.</summary>
        internal IEnumerable<CastingOption> Repeated => Parts.Where(p => p.IsRepeatable);

        /// <summary>Whether a spell was cast with this option, alone or together with others.</summary>
        /// <param name="names">What the spell or the permanent remembers, such as "Kicker + Casualty", or null.</param>
        /// <param name="name">The option to look for.</param>
        internal static bool Includes(string names, string name) => names != null && (names == name || Split(names).Contains(name));

        /// <summary>The names of all options that were used together. Empty for a spell that was cast normally.</summary>
        internal static IEnumerable<string> Split(string names) => names == null ? Enumerable.Empty<string>() : names.Split(new[] { Together }, StringSplitOptions.None);

        internal static string JoinNames(params string[] names) => names.All(n => n == null) ? null : string.Join(Together, names.Where(n => n != null));

        /// <summary>
        /// Options for one spell: any number of additional costs, and no more than one that takes the place of the mana cost. (601.2b)
        /// </summary>
        /// <returns>Null when they do not go together.</returns>
        internal static CastingOption Join(IReadOnlyList<CastingOption> parts)
        {
            if (parts.Count == 1) return parts[0];
            bool IsSeveral(Func<CastingOption, bool> has) => parts.Count(has) > 1;
            // Two texts for the same spell, such as those of overload and entwine, cannot be put together.
            if (IsSeveral(p => p.IsInstead) || IsSeveral(p => p.Ability != null) || IsSeveral(p => p.OnlyTargets != null)) return null;
            var less = parts.Where(p => p.CostsLess != null).Select(p => p.CostsLess).ToList();
            return new CastingOption(string.Join(Together, parts.Select(p => p.Name)))
            {
                Parts = parts,
                InsteadOfMana = parts.FirstOrDefault(p => p.InsteadOfMana != null)?.InsteadOfMana,
                IsWithoutMana = parts.Any(p => p.IsWithoutMana),
                IsGift = parts.Any(p => p.IsGift),
                IsFromGraveyard = parts.Any(p => p.IsFromGraveyard),
                StaysAfterwards = parts.Any(p => p.StaysAfterwards),
                Ability = parts.FirstOrDefault(p => p.Ability != null)?.Ability,
                IsRepeatable = parts.Any(p => p.IsRepeatable),
                LessEachTime = parts.Sum(p => p.LessEachTime),
                IsAnyTime = parts.Any(p => p.IsAnyTime),
                OnlyTargets = parts.FirstOrDefault(p => p.OnlyTargets != null)?.OnlyTargets,
                MaximumX = parts.Min(p => p.MaximumX),
                MinimumX = parts.Max(p => p.MinimumX),
                TakesOff = parts.FirstOrDefault(p => p.TakesOff != null)?.TakesOff,
                CostsLess = less.Count == 0 ? null : new Amount(string.Join(" and ", less.Select(a => a.Text)), c => less.Sum(a => a.Evaluate(c)))
            };
        }

        /// <summary>Paid instead of the mana cost. Null keeps the mana cost.</summary>
        public ManaCost InsteadOfMana { get; internal set; }

        /// <summary>For "without paying its mana cost" and costs without mana.</summary>
        public bool IsWithoutMana { get; internal set; }
        public Cost Extra { get; internal set; }

        /// <summary>For a promised gift: an opponent is chosen while the spell is cast.</summary>
        internal bool IsGift { get; set; }

        /// <summary>For flashback: it only works from the graveyard, and the card is exiled afterwards.</summary>
        public bool IsFromGraveyard { get; internal set; }

        /// <summary>For "you may cast this card from your graveyard" without a word about exiling it.</summary>
        public bool StaysAfterwards { get; internal set; }

        /// <summary>For warp: not for a commander in the command zone or a card in exile. (702.185a)</summary>
        internal bool IsOnlyFromHand { get; set; }

        /// <summary>What the spell does when it is cast this way. Null means the same as always.</summary>
        public SpellAbility Ability { get; internal set; }
        public Condition Condition { get; internal set; }

        /// <summary>For multikicker, replicate and squad: the extra cost can be paid any number of times.</summary>
        internal bool IsRepeatable { get; set; }

        /// <summary>For "This spell costs {2} less to cast for each permanent sacrificed this way."</summary>
        internal int LessEachTime { get; set; }

        /// <summary>For sneak: the spell can be cast then, even if it is no instant.</summary>
        internal bool IsAnyTime { get; set; }

        /// <summary>For "as though it had flash if it targets a commander": what each target has to be.</summary>
        internal Effects.CardFilter OnlyTargets { get; set; }

        /// <summary>For "as though it had flash if X is 3 or less".</summary>
        internal int? MaximumX { get; set; }

        /// <summary>For "X can't be 0".</summary>
        internal int MinimumX { get; set; }

        /// <summary>Taken off the generic mana.</summary>
        internal Amount CostsLess { get; set; }

        /// <summary>For offering: the mana cost of what is sacrificed, which is taken off everything that the spell costs. (702.48c)</summary>
        internal ManaCost TakesOff { get; set; }

        /// <summary>For emerge and harmonize: one way for each creature that can help to pay. They take the place of this one.</summary>
        internal Func<EffectContext, IEnumerable<CastingOption>> Variants { get; set; }

        /// <summary>For "Sliver spells you cast have replicate": the abilities that the card has once it is cast this way. Null for its own.</summary>
        internal CardBehavior Given { get; set; }

        /// <summary>The same way to cast the card, but from the graveyard.</summary>
        internal CastingOption FromGraveyard()
        {
            var copy = (CastingOption)MemberwiseClone();
            (copy.IsFromGraveyard, copy.IsOnlyFromHand, copy.StaysAfterwards, copy.Parts) = (true, false, true, new[] { copy });
            return copy;
        }
    }

    /// <summary>
    /// Everything one face of a card does, in a form the engine can carry out. It comes from
    /// <see cref="CardRegistry"/> when somebody has written it by hand, and otherwise from <see cref="OracleParser"/>.
    /// </summary>
    public sealed class CardBehavior
    {
        public List<string> Keywords { get; } = new List<string>();
        public SpellAbility Spell { get; internal set; }
        public List<TriggeredAbility> Triggers { get; } = new List<TriggeredAbility>();
        public List<ActivatedAbility> Activated { get; } = new List<ActivatedAbility>();
        public List<StaticAbility> Statics { get; } = new List<StaticAbility>();
        public List<ManaOption> ManaOptions { get; } = new List<ManaOption>();

        /// <summary>For abilities in quotation marks that name the permanent which gives them to others, or which creates a token with them.</summary>
        internal bool NamesGiver { get; set; }

        /// <summary>For a token whose abilities name what has created it: that permanent. Everything that copies the token means the same one (201.5a).</summary>
        internal (int CardId, int ZoneChanges)? Giver { get; private set; }

        /// <summary>The same abilities, given by this permanent. Only what a permanent can give to others is in it.</summary>
        internal CardBehavior GivenBy(CardInstance giver)
        {
            var given = new CardBehavior();
            given.Keywords.AddRange(Keywords);
            given.Triggers.AddRange(Triggers.Select(t => (TriggeredAbility)t.GivenBy(giver)));
            given.Activated.AddRange(Activated.Select(a => (ActivatedAbility)a.GivenBy(giver)));
            given.Statics.AddRange(Statics);
            given.ManaOptions.AddRange(ManaOptions);
            return given;
        }

        /// <summary>Whether something of it is a mana ability, either activated (605.1a) or triggered (605.1b).</summary>
        internal bool HasManaAbility => IsAnyForMana(ManaOptions, Activated, Statics);

        internal static bool IsAnyForMana(IEnumerable<ManaOption> options, IEnumerable<ActivatedAbility> activated, IEnumerable<StaticAbility> statics) =>
            options.Any() || activated.Any(a => a.IsManaAbility) || statics.Any(s => s.Rule?.Type == RuleType.ExtraMana && s.Rule.Times <= 1);

        public EntersRule Enters { get; internal set; }

        /// <summary>For permanents that may enter as a copy of another one.</summary>
        public CopyRule EntersAsCopy { get; internal set; }

        /// <summary>For "As ~ enters, it becomes your choice of a 3/3 creature with flying, a 2/5 creature with vigilance, or ...". Null for all others.</summary>
        internal IReadOnlyList<CopyChanges> EntersAsOneOf { get; set; }

        /// <summary>
        /// For "As this enters, choose a creature type": the types to choose from. Null when nothing is chosen.
        /// </summary>
        public IReadOnlyList<string> ChoosesTypeFrom { get; internal set; }

        /// <summary>For "If this would be put into a graveyard from anywhere, shuffle it into its owner's library instead."</summary>
        public bool ShufflesInsteadOfGraveyard { get; internal set; }

        /// <summary>For cards that become foretold in another way than from the hand. Null without foretell.</summary>
        internal ManaCost ForetellCost { get; set; }

        /// <summary>For spells that ask how much {S} was spent on them.</summary>
        internal bool CountsSnowMana { get; set; }

        /// <summary>
        /// For spells that do more when certain mana was spent on them, as in "if {B}{R} was spent to cast this spell". Converge and sunburst ask for
        /// one mana of each color, five times. The automatic payment fulfills as many of these as it can.
        /// </summary>
        internal IReadOnlyList<IReadOnlyList<ManaType>> ManaWishes { get; set; } = Array.Empty<IReadOnlyList<ManaType>>();

        /// <summary>For "You may cast this card from exile."</summary>
        internal bool IsCastFromExile { get; set; }

        /// <summary>For "If this would be put into a graveyard from anywhere, exile it instead."</summary>
        public bool ExiledInsteadOfGraveyard { get; internal set; }

        /// <summary>"If this creature would die, exile it instead." Only counts on the battlefield.</summary>
        public bool ExiledInsteadOfDying { get; internal set; }

        /// <summary>For "If this card is in your opening hand, you may begin the game with it on the battlefield."</summary>
        public bool MayBeginInPlay { get; internal set; }

        /// <summary>What a spell notes as it is cast, for "if you controlled a Faerie as you cast this spell". A condition counts as 1 or 0.</summary>
        internal List<Amount> AsCast { get; private set; } = new List<Amount>();

        /// <summary>What happens later when a player shows the card from their opening hand, or null.</summary>
        internal Effect OpeningReveal { get; set; }

        /// <summary>
        /// For "and you're not the starting player": only for the others, with a counter of this kind, and then they exile a card
        /// from their hand. Null for cards that may always begin in play.
        /// </summary>
        internal string BeginsLaterWith { get; set; }

        /// <summary>For splice: what kind of spell it goes onto, and what that costs. Null for other cards.</summary>
        internal (string Onto, ManaCost Cost)? Splice { get; set; }

        /// <summary>For "If you cast it any time a sorcery couldn't have been cast": it is sacrificed at the next cleanup step.</summary>
        internal bool IsSacrificedAfterFlash { get; set; }

        /// <summary>For reconfigure: this Equipment is a creature while it is not attached to one.</summary>
        internal bool IsReconfigurable { get; set; }

        /// <summary>For Auras: what they can enchant.</summary>
        public TargetSpec Enchant { get; internal set; }

        /// <summary>For a spell cast for its mutate cost: <see cref="Enchant"/> is the creature that it becomes a part of.</summary>
        internal bool IsMutating { get; set; }
        public Cost AdditionalCost { get; internal set; }
        public List<CastingOption> CastingOptions { get; } = new List<CastingOption>();

        /// <summary>For cards with suspend and a number. See <see cref="Cards.Suspend"/>.</summary>
        internal bool HasSuspend { get; set; }
        internal bool HasVanishing { get; set; }

        /// <summary>For madness: what the card costs when it is cast as it is discarded.</summary>
        internal CastingOption Madness { get; set; }

        /// <summary>"This effect doesn't remove this Aura": what stays on the enchanted creature in spite of its protection.</summary>
        internal Func<CardInstance, CardInstance, bool> KeepsAttached { get; set; }

        /// <summary>"This spell can't be copied."</summary>
        internal bool CannotBeCopied { get; set; }

        /// <summary>For bestow, mutate, prototype and cleave: what else the card can be cast as. Null for cards without them.</summary>
        internal AlternateFace Alternate { get; set; }

        /// <summary>For morph, megamorph and disguise. Null for cards without them.</summary>
        internal TurnUpRule TurnUp { get; set; }

        /// <summary>For "As this creature is turned face up, put five +1/+1 counters on it."</summary>
        internal int CountersWhenTurnedUp { get; set; }

        /// <summary>For disturb and "more than meets the eye": how the back of the card is cast. Without it only the front can be.</summary>
        internal CastingOption BackOption { get; set; }

        /// <summary>For companion: what the card asks of the deck that it starts next to.</summary>
        internal CompanionRule Companion { get; set; }

        /// <summary>For "as an additional cost, ... or ...": it cannot be cast without one of the options with <see cref="CastingOption.IsOneOf"/>.</summary>
        public bool NeedsOption { get; internal set; }

        /// <summary>For "Cast this spell only during combat". Null means whenever its type allows it.</summary>
        internal Condition CastOnlyIf { get; set; }

        /// <summary>Strive: what each target beyond the first costs, or null.</summary>
        internal ManaCost Strive { get; set; }

        /// <summary>For "Rather than pay {2} for each previous time you've cast this spell from the command zone this game, pay 2 life that many times."</summary>
        internal bool PaysLifeForTax { get; set; }

        /// <summary>For a spell with "X can't be 0".</summary>
        internal int MinimumX { get; set; }

        /// <summary>For "As this enters, choose a player": who can be chosen, or null.</summary>
        internal Side? ChoosesPlayer { get; set; }

        /// <summary>For "As ~ enters, pay any amount of life", "note your life total" and "choose another creature you control".</summary>
        internal EnteringNote? Notes { get; set; }

        /// <summary>For "This spell costs {1} less to cast for each ...".</summary>
        public Amount CostsLess { get; internal set; }

        /// <summary>For "This spell costs {2} less to cast if it targets a legendary creature."</summary>
        internal Func<CardInstance, EffectContext, int> CostsLessForTarget { get; set; }

        /// <summary>For "costs {7} less to cast if it targets a spell or ability that targets ...".</summary>
        internal Func<StackItem, EffectContext, int> CostsLessForStackTarget { get; set; }

        /// <summary>For "the greatest power among creatures you controlled as you cast this spell". Null for nothing to remember.</summary>
        internal Amount NotedAsCast { get; set; }

        /// <summary>For a land with mayhem: when its owner may play it from their graveyard.</summary>
        internal Condition PlaysFromGraveyardIf { get; set; }

        /// <summary>For "Counters remain on ~ as it moves to any zone other than a player's hand or library."</summary>
        internal bool KeepsCounters { get; set; }

        /// <summary>For "Enchanted creature is ... named Legitimate Businessperson". Null for no new name.</summary>
        internal string NewNameOfHost { get; set; }

        /// <summary>For "has all names of nonlegendary creature cards in addition to its name", about what this is attached to (612.7).</summary>
        internal bool GivesCreatureNames { get; set; }

        /// <summary>For "as long as the top card of your graveyard is a creature card, ~ has the full text of that card": what is added to that text (612.6). Null for all others.</summary>
        internal CopyChanges FullTextOfTopCard { get; set; }

        /// <summary>For "its name is the last chosen name".</summary>
        internal bool NamesHostAsChosen { get; set; }

        /// <summary>
        /// For "As ~ becomes attached to a creature, choose ...", "As ~ is turned face up, ..." and "As ~ transforms into ...": what is done
        /// when that happens to it, before anything else can. Nobody can respond to it.
        /// </summary>
        internal List<(TriggerType When, Effect Does)> AsHappens { get; } = new List<(TriggerType When, Effect Does)>();

        /// <summary>For "This spell costs {U} less to cast if ...".</summary>
        internal (ManaCost Less, Condition If)? ColoredCostsLess { get; set; }

        /// <summary>For "costs {1}{U} less to cast if it targets an instant or sorcery spell".</summary>
        internal (ManaCost Less, CardFilter Spells)? ColoredCostsLessForSpell { get; set; }

        /// <summary>For "If X is 5 or more, this spell can't be countered and the damage can't be prevented." Null without such a line.</summary>
        internal Condition IsSureIf { get; set; }

        /// <summary>For "X can't be greater than ...". Null for no limit.</summary>
        internal Func<State.GameState, int> GreatestX { get; set; }

        /// <summary>For a power or toughness of "*". These work in every zone.</summary>
        public Amount Power { get; internal set; }
        public Amount Toughness { get; internal set; }

        /// <summary>The number of the last chapter of a Saga, otherwise 0.</summary>
        public int LastChapter { get; internal set; }

        /// <summary>For "as long as this isn't on the battlefield, it's a 1/1 Insect creature in addition to its other types".</summary>
        internal Modification ElsewhereIs { get; set; }

        /// <summary>Lines of rules text that the engine carries out.</summary>
        public List<string> ImplementedLines { get; } = new List<string>();

        /// <summary>Lines of rules text that have no effect in the game.</summary>
        public List<string> UnimplementedLines { get; } = new List<string>();

        public bool IsRegistered { get; internal set; }

        /// <summary>Adds everything another behavior does to this one.</summary>
        internal void Include(CardBehavior other)
        {
            Keywords.AddRange(other.Keywords);
            Triggers.AddRange(other.Triggers);
            Activated.AddRange(other.Activated);
            Statics.AddRange(other.Statics);
            ManaOptions.AddRange(other.ManaOptions);
            AsHappens.AddRange(other.AsHappens);
            ImplementedLines.AddRange(other.ImplementedLines);
            UnimplementedLines.AddRange(other.UnimplementedLines);
            IsAboutExiledCard |= other.IsAboutExiledCard;
        }

        /// <summary>For an ability that a token is given and that says "the exiled card": it means what was exiled to create the token (607.1d).</summary>
        internal bool IsAboutExiledCard { get; set; }

        /// <summary>The same behavior with more abilities, for copies with exceptions.</summary>
        internal CardBehavior With(CardBehavior more)
        {
            var result = new CardBehavior
            {
                Spell = Spell,
                Enters = Enters,
                EntersAsCopy = EntersAsCopy,
                EntersAsOneOf = EntersAsOneOf,
                ChoosesTypeFrom = ChoosesTypeFrom,
                ChoosesPlayer = ChoosesPlayer,
                ForetellCost = ForetellCost,
                Notes = Notes,
                Strive = Strive, PaysLifeForTax = PaysLifeForTax, MinimumX = MinimumX,
                Enchant = Enchant,
                IsMutating = IsMutating,
                AdditionalCost = AdditionalCost,
                CostsLess = CostsLess,
                CostsLessForTarget = CostsLessForTarget,
                CostsLessForStackTarget = CostsLessForStackTarget,
                KeepsCounters = KeepsCounters,
                NewNameOfHost = NewNameOfHost,
                GivesCreatureNames = GivesCreatureNames,
                FullTextOfTopCard = FullTextOfTopCard,
                NamesHostAsChosen = NamesHostAsChosen,
                NotedAsCast = NotedAsCast,
                PlaysFromGraveyardIf = PlaysFromGraveyardIf,
                NeedsOption = NeedsOption,
                Power = Power,
                Toughness = Toughness,
                LastChapter = LastChapter,
                IsRegistered = IsRegistered,
                ShufflesInsteadOfGraveyard = ShufflesInsteadOfGraveyard,
                ExiledInsteadOfGraveyard = ExiledInsteadOfGraveyard,
                ExiledInsteadOfDying = ExiledInsteadOfDying,
                MayBeginInPlay = MayBeginInPlay,
                AsCast = AsCast,
                OpeningReveal = OpeningReveal,
                BeginsLaterWith = BeginsLaterWith,
                IsSacrificedAfterFlash = IsSacrificedAfterFlash,
                Splice = Splice,
                IsReconfigurable = IsReconfigurable,
                Madness = Madness,
                CannotBeCopied = CannotBeCopied,
                KeepsAttached = KeepsAttached,
                BackOption = BackOption,
                TurnUp = TurnUp,
                CountersWhenTurnedUp = CountersWhenTurnedUp,
                HasSuspend = HasSuspend,
                HasVanishing = HasVanishing || more.HasVanishing,
                Alternate = Alternate,
                Companion = Companion,
                CountsSnowMana = CountsSnowMana, ManaWishes = ManaWishes, IsCastFromExile = IsCastFromExile,
                CastOnlyIf = CastOnlyIf,
                ColoredCostsLess = ColoredCostsLess,
                ColoredCostsLessForSpell = ColoredCostsLessForSpell,
                IsSureIf = IsSureIf, GreatestX = GreatestX,
                ElsewhereIs = ElsewhereIs,
                NamesGiver = NamesGiver, Giver = Giver
            };
            result.CastingOptions.AddRange(CastingOptions);
            result.Include(this);
            result.Include(more);
            return result;
        }

        /// <summary>The same with the exceptions of a copy.</summary>
        internal CardBehavior With(CopyChanges changes)
        {
            var result = With(changes.Abilities);
            if (changes.Giver != null) result.Giver = changes.Giver;
            return result;
        }

        /// <summary>Both halves of a split card at once.</summary>
        internal static CardBehavior Fuse(CardBehavior first, CardBehavior second)
        {
            var modes = new[] { first.Spell, second.Spell }.Where(s => s != null).SelectMany(s => s.Modes).ToArray();
            var fused = new CardBehavior();
            // Both halves happen in order, which is what choosing exactly two of two modes means.
            if (modes.Length > 0) fused.Spell = new SpellAbility("Fuse", modes) { MinimumModes = modes.Length, MaximumModes = modes.Length };
            fused.Include(first);
            fused.Include(second);
            return fused;
        }
    }
}

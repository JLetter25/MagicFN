using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>One way a spell or ability can go: its targets, and what it does to them.</summary>
    public sealed class Mode
    {
        public Mode(string text, Effect effect, params TargetSpec[] targets)
        {
            Text = text;
            Effect = effect;
            Targets = targets;
        }

        public string Text { get; internal set; }
        public Effect Effect { get; }
        public IReadOnlyList<TargetSpec> Targets { get; }

        /// <summary>For spree and tiered: what choosing this mode costs in addition.</summary>
        internal ManaCost Cost { get; set; }

        /// <summary>How many {P} it is worth, for the Seasons.</summary>
        internal int Worth { get; set; }

        /// <summary>The same with the name of the card in its text, which players read.</summary>
        internal Mode With(string name) => Text.Contains("~") ? new Mode(Text.Replace("~", name), Effect, Targets.ToArray()) { Cost = Cost, Worth = Worth } : this;
    }

    /// <summary>
    /// Something that uses the stack. It has one mode unless the card says "choose one", and all choices are
    /// made when it goes on the stack.
    /// </summary>
    public abstract class Ability
    {
        protected Ability(string text, params Mode[] modes)
        {
            Text = text;
            Modes = modes;
        }

        /// <summary>What the player reads.</summary>
        public string Text { get; internal set; }
        public IReadOnlyList<Mode> Modes { get; }
        public int MinimumModes { get; internal set; } = 1;
        public int MaximumModes { get; internal set; } = 1;

        /// <summary>
        /// For an ability that names the permanent which gives it to others, as in "Unattach Heartseeker": that permanent (201.5a). Null for all others, see
        /// <see cref="CardInstance.Give"/>.
        /// </summary>
        internal (int CardId, int ZoneChanges)? Giver { get; private set; }

        /// <summary>The same ability, given by this permanent.</summary>
        internal Ability GivenBy(CardInstance giver)
        {
            var given = (Ability)MemberwiseClone();
            given.Giver = (giver.InstanceId, giver.ZoneChangeCount);
            return given;
        }

        /// <summary>For "choose one that hasn't been chosen this turn".</summary>
        public bool OnlyNewModes { get; internal set; }

        /// <summary>What a limit such as "once each turn" or "that hasn't been chosen" is counted for.</summary>
        internal virtual object LimitKey => this;

        /// <summary>For "Each mode must target a different player."</summary>
        internal bool HasOwnPlayerForEachMode { get; set; }

        /// <summary>For "you may choose two": none or that many.</summary>
        internal bool MayChooseNoMode { get; set; }

        /// <summary>For "Choose one at random": nobody is asked, only modes that are possible count, and it is known before anybody can respond.</summary>
        internal bool ChoosesAtRandom { get; set; }

        /// <summary>For "If you discarded a card this turn, you choose one instead", or null.</summary>
        internal Condition ChoosesItselfIf { get; set; }

        /// <summary>For "An opponent chooses one": if there are several, whoever casts it decides which of them does (700.2e).</summary>
        internal bool OpponentChoosesModes { get; set; }

        /// <summary>For "You may choose the same mode more than once."</summary>
        internal bool MayRepeatModes { get; set; }

        /// <summary>For "choose up to X, where X is the number of Lesson cards in your graveyard", or null.</summary>
        internal Amount ModeCount { get; set; }

        /// <summary>For "Choose X. You may choose the same mode more than once."</summary>
        internal bool ChoosesXModes { get; set; }

        /// <summary>For "choose up to five {P} worth of modes", or null.</summary>
        internal int? MaximumWorth { get; set; }

        /// <summary>For "choose one that hasn't been chosen": as long as the permanent stays, and not only this turn.</summary>
        internal bool OnlyNewModesForGood { get; set; }
        internal bool IsWorthTooMuch(IEnumerable<int> modes) => MaximumWorth is int most && modes.Sum(m => Modes[m].Worth) > most;

        /// <summary>For "This ability can't be copied".</summary>
        internal bool CannotBeCopied { get; set; }

        /// <summary>1 for "X can't be 0."</summary>
        internal int MinimumX { get; set; }

        /// <summary>For escalate: the cost of each mode after the first.</summary>
        internal ManaCost Escalate { get; set; }

        /// <summary>For escalate with another cost than mana, such as tapping a creature.</summary>
        internal Cost EscalateCost { get; set; }

        /// <summary>For "you may choose both instead": unless this is true, only one mode can be chosen.</summary>
        public Condition MoreModesIf { get; internal set; }

        /// <summary>Together with <see cref="MoreModesIf"/>, for "choose both instead" without "you may".</summary>
        internal bool NeedsMoreModes { get; set; }

        internal int GetMinimumModes(EffectContext context) => ChoosesXModes ? context.X : NeedsMoreModes && MoreModesIf?.IsMet(context) == true ? MaximumModes : MinimumModes;
        internal int GetMaximumModes(EffectContext context) => ChoosesXModes ? context.X : MoreModesIf?.IsMet(context) == false ? 1 : ModeCount != null ? System.Math.Min(MaximumModes, ModeCount.Evaluate(context)) : !HasOwnPlayerForEachMode ? MaximumModes
            : System.Math.Min(MaximumModes, Modes.SelectMany(m => m.Targets.Where(t => t.Players != null)).SelectMany(t => Targeting.GetLegalTargets(t, context)).Where(t => t.PlayerId != null).Distinct().Count());

        public bool IsModal => Modes.Count > 1;

        /// <summary>For entwine, with which the player chooses all modes of a list.</summary>
        internal bool HasAllModesChosen { get; set; }

        /// <summary>Whether a player chooses from a list what it does (700.2). Several parts that all happen, such as both halves of a fused card, are no such list.</summary>
        internal bool HasModesToChoose => IsModal && (MinimumModes < Modes.Count || MayRepeatModes || HasAllModesChosen);

        /// <summary>The targets of these modes, one after the other.</summary>
        internal List<TargetSpec> FindTargets(IEnumerable<int> modes)
        {
            var specs = new List<TargetSpec>();
            foreach (var mode in modes)
            {
                var start = specs.Count;
                specs.AddRange(start == 0 || HasOwnPlayerForEachMode ? Modes[mode].Targets : Modes[mode].Targets.Select(t => t.StartingAt(start)));
            }
            return specs;
        }

        public override string ToString() => Text;
    }

    /// <summary>What an instant or sorcery does. Permanent spells have none, and Auras only use its target.</summary>
    public sealed class SpellAbility : Ability
    {
        public SpellAbility(string text, params Mode[] modes) : base(text, modes) { }

        public SpellAbility(Effect effect, params TargetSpec[] targets) : base("", new Mode("", effect, targets)) { }
    }

    public sealed class ActivatedAbility : Ability
    {
        public ActivatedAbility(string text, Cost cost, params Mode[] modes) : base(text, modes)
        {
            Cost = cost;
        }

        public Cost Cost { get; }

        /// <summary>For "This ability costs {1} less to activate for each ...".</summary>
        public Amount CostsLess { get; internal set; }

        /// <summary>For "This ability costs {1} less to activate for each color of the creature it targets."</summary>
        internal Func<CardInstance, EffectContext, int> CostsLessForTarget { get; set; }

        /// <summary>For "This ability costs {2} less to activate if it targets two creatures you control."</summary>
        internal (CardFilter Cards, int Less)? CostsLessForTwo { get; set; }

        /// <summary>For "This ability costs {1}{U} less to activate if another creature entered under your control this turn."</summary>
        internal (ManaCost Less, Condition If)? CostsLessIf { get; set; }

        /// <summary>For "Activate only as a sorcery." Loyalty and equip abilities always are.</summary>
        public bool IsSorcerySpeed { get; internal set; }
        public bool IsOncePerTurn { get; internal set; }

        /// <summary>For boast: some cards let it be used twice each turn.</summary>
        internal bool IsBoast { get; set; }

        /// <summary>For "Spend only mana of the chosen color to activate this ability."</summary>
        internal bool OnlyChosenColor { get; set; }

        /// <summary>For "Spend only black mana on X." when the cost has no other mana. Null for any color.</summary>
        internal ManaType? OnlyColor { get; set; }

        /// <summary>For exhaust: only once as long as it stays the same object.</summary>
        public bool IsExhaust { get; internal set; }

        /// <summary>For power-up (702.193): only once, and cheaper by the mana cost of the permanent in the turn in which it entered.</summary>
        internal bool IsPowerUp { get; set; }

        /// <summary>Also for landcycling and the like.</summary>
        internal bool IsCycling { get; set; }
        internal bool IsEquip { get; set; }

        /// <summary>For suspend, foretell and plot, and for unusual mana abilities, which happen at once and do not use the stack.</summary>
        internal bool IsSpecialAction { get; set; }

        /// <summary>
        /// For the mana abilities (605.1a) that the automatic payment does not know, because how much they make is only known afterwards or because
        /// they do more than that. All that is said about activated abilities counts for them.
        /// </summary>
        internal bool IsManaAbility => IsSpecialAction && !IsNoAbility;

        /// <summary>For a mana ability with "Activate only as an instant." It cannot be used while a player pays for something, because they do not have priority then.</summary>
        internal bool NeedsPriority { get; set; }

        /// <summary>For the door of a Room: which half it unlocks.</summary>
        internal bool IsUnlock { get; set; }

        /// <summary>For "Plotting cards from your hand costs {2} less."</summary>
        internal bool IsPlot { get; set; }

        internal bool IsSuspend { get; set; }

        /// <summary>For turning a face-down permanent face up.</summary>
        internal bool IsTurnUp { get; set; }

        /// <summary>For paying {3} to put a companion into the hand.</summary>
        internal bool IsCompanionMove { get; set; }

        /// <summary>Whether it belongs to the permanent by the rules and not by its text, so that it cannot be lost or forbidden.</summary>
        internal bool IsByRules => IsUnlock || IsTurnUp || IsCompanionMove;

        /// <summary>Whether it is a special action (116.2) and no ability. What counts for activated abilities does not count for it.</summary>
        internal bool IsNoAbility => IsByRules || (IsSpecialAction && (Zone == ZoneType.Hand || IsForOthers));
        public bool IsLoyalty => Cost.IsLoyalty;

        /// <summary>Where the card has to be. Cycling works from the hand.</summary>
        /// <summary>Who may activate it besides its controller: nobody, "any player", or instead of the controller "only your opponents".</summary>
        /// <summary>"Activate only once." It works again only when the card becomes a new object.</summary>
        internal bool IsOnlyOnceEver { get; set; }

        /// <summary>For an X in the cost that nobody chooses, because the ability says what it is.</summary>
        internal Amount OnlyX { get; set; }
        internal bool IsForOthers { get; set; }
        internal bool IsOnlyForOthers { get; set; }
        public ZoneType Zone { get; internal set; } = ZoneType.Battlefield;

        /// <summary>For "Activate only if ...". Null means always.</summary>
        public Condition Condition { get; internal set; }
    }

    public sealed class TriggeredAbility : Ability
    {
        public TriggeredAbility(string text, TriggerCondition when, params Mode[] modes) : base(text, modes)
        {
            When = when;
        }

        public TriggerCondition When { get; }

        /// <summary>Where the card has to be. Most abilities only work on the battlefield.</summary>
        public ZoneType Zone { get; internal set; } = ZoneType.Battlefield;

        /// <summary>For eminence: it also works while the card is in the command zone.</summary>
        internal bool IsAlsoInCommandZone { get; set; }
        public bool IsOncePerTurn { get; internal set; }

        /// <summary>What counts for <see cref="IsOncePerTurn"/> and <see cref="Ability.OnlyNewModes"/>. An ability with several events ("enters or attacks") is one <see cref="TriggeredAbility"/> for each, and they share this.</summary>
        internal object SharedLimit { get; set; }
        internal override object LimitKey => SharedLimit ?? this;

        /// <summary>For "Do this only once each turn": it does not trigger any more once its controller has done it this turn (603.2h). See <see cref="EffectContext.WasDone"/>.</summary>
        internal object DoneOnce { get; set; }

        /// <summary>It only prepares something for later, such as the return of a dashed creature, so nobody has to put it in order.</summary>
        public bool IsForLater { get; internal set; }

        /// <summary>"Whenever ..., if ..., ...": checked when it triggers and again when it resolves.</summary>
        public Condition Condition { get; internal set; }

        /// <summary>For "whenever this creature evolves" and "trains": the keyword that this ability is.</summary>
        internal string Keyword { get; set; }
    }

    public enum TriggerType
    {
        EntersBattlefield,
        LeavesBattlefield,
        /// <summary>From the battlefield to the graveyard.</summary>
        Dies,
        CastSpell,
        /// <summary>A copy of a spell was put on the stack.</summary>
        CopiesSpell,
        /// <summary>A shorthand for CastSpell by an opponent.</summary>
        OpponentCastsSpell,
        Attacks,
        Blocks,
        BecomesBlocked,
        DealsCombatDamage,
        DealsDamage,
        BeginningOfUpkeep,
        DrawStep,
        PrecombatMain,
        BeginningOfCombat,
        PostcombatMain,
        /// <summary>Either main phase.</summary>
        MainPhase,
        EndOfCombat,
        EndStep,
        CleanupStep,
        GainLife,
        LoseLife,
        DrawsCard,
        Discards,
        /// <summary>A shorthand for EntersBattlefield of a land you control.</summary>
        Landfall,
        CounterPlaced,
        BecomesTarget,
        BecomesTapped,
        Sacrificed,

        /// <summary>A permanent is destroyed, whatever happens to it instead of going to the graveyard. DoneBy is whose spell or ability did it, or null for damage.</summary>
        IsDestroyed,

        /// <summary>The last defense counter was removed from a battle.</summary>
        Defeated,
        TokenCreated,
        IsDealtDamage,

        /// <summary>Damage that would have been dealt to a player.</summary>
        DamagePrevented,
        /// <summary>A Class reached the level in <see cref="TriggerCondition.Chapter"/>.</summary>
        ReachesLevel,

        /// <summary>A Saga reached the chapter in <see cref="TriggerCondition.Chapter"/>.</summary>
        ChapterReached,
        TapsForMana,
        PlaysLand,
        SearchesLibrary,

        /// <summary>From anywhere, including the battlefield.</summary>
        PutIntoGraveyard,
        LeavesGraveyard,
        BecomesUntapped,

        /// <summary>An Aura or Equipment comes off and stays on the battlefield. Amount is the number of the permanent it was on.</summary>
        BecomesUnattached,

        /// <summary>An Aura or Equipment is put onto a permanent, whose number is the Amount. Also an Aura that enters attached to it.</summary>
        BecomesAttached,

        /// <summary>A commander is put into the command zone.</summary>
        PutIntoCommandZone,

        /// <summary>A card was discarded for its own cycling ability. The amount is the X that was paid.</summary>
        Cycles,
        /// <summary>An ability was activated that is not a mana ability. The item is that ability.</summary>
        ActivatesAbility,
        /// <summary>A mana ability was activated. It has no item, because it does not use the stack.</summary>
        ActivatesManaAbility,

        /// <summary>An exhaust ability was activated, whether it is a mana ability or not.</summary>
        ActivatesExhaustAbility,
        /// <summary>A spell or ability was aimed at an opponent, something of theirs, or a card in their graveyard.</summary>
        CommitsCrime,

        /// <summary>A player chose one or more modes for a spell or ability (700.17), however many it was.</summary>
        FacesDilemma,
        BecomesMonarch,

        /// <summary>A player went into a room of a dungeon. The card is the dungeon, and the amount the number of the room.</summary>
        EntersRoom,
        CompletesDungeon,
        /// <summary>Also when that player has it already.</summary>
        TakesInitiative,

        /// <summary>The Ring tempts a player. The card is the creature that carries it.</summary>
        TemptedByRing,

        /// <summary>"When this land has no ice counters on it": something that is so, and not something that happens. See 603.8.</summary>
        StateHolds,

        /// <summary>A card was milled. The player is whose library it was.</summary>
        Mills,
        Scries,

        /// <summary>A player put cards on the bottom of their library while scrying. The amount is how many.</summary>
        ScriesToBottom,

        /// <summary>All votes of one vote are there. The event has them.</summary>
        FinishesVoting,
        Surveils,
        Proliferates,
        Investigates,

        /// <summary>The source is the card that was revealed, if there was one.</summary>
        Explores,
        Fights,

        /// <summary>A mentor ability resolved (702.134c). The card is the creature with mentor, and the source the one that got the counter.</summary>
        Mentors,
        Transforms,

        /// <summary>A permanent was exerted. The player is who did it.</summary>
        Exerts,

        /// <summary>A creature was tapped for enlist. The card is the attacker, the source the tapped creature, and the amount which combat of the turn it is.</summary>
        Enlists,

        /// <summary>A creature spell became a part of the creature.</summary>
        Mutates,

        /// <summary>A permanent was exiled for champion. The source is the one with champion.</summary>
        IsChampioned,

        /// <summary>All blocks were declared, and none of them for this attacker.</summary>
        IsUnblocked,

        /// <summary>Once for each pair: the card is the attacker, and the source the blocker.</summary>
        IsBlockedBy,

        /// <summary>All damage that a player was dealt at one moment.</summary>
        PlayerIsDealtDamage,
        PlayerBecomesTarget,

        /// <summary>Like BecomesTarget, for a spell on the stack.</summary>
        SpellBecomesTarget,
        CounterRemoved,
        LosesGame,

        /// <summary>Mana was spent. See <see cref="TriggerEvent.Total"/>.</summary>
        SpendsMana,

        /// <summary>A door of a Room was unlocked, also as it entered. The event has the name of that half.</summary>
        UnlocksDoor,

        /// <summary>A permanent became monstrous.</summary>
        BecomesMonstrous,

        /// <summary>Day became night, or night became day.</summary>
        DayChanges,

        /// <summary>A player got counters, such as energy. The event has their type and number.</summary>
        GetsCounters,

        /// <summary>A player flipped a coin. The amount is 1 when they won.</summary>
        FlipsCoin,

        /// <summary>A player rolled one or more dice. The amount is their total.</summary>
        RollsDice,

        /// <summary>The same for each of those dice, for "whenever you roll a 6".</summary>
        RollsDie,

        /// <summary>A creature with exploit sacrificed another creature with it, or itself.</summary>
        Exploits,

        /// <summary>A Mount was saddled.</summary>
        BecomesSaddled,

        /// <summary>A face-down permanent was turned face up. The amount is the X that was paid for it.</summary>
        TurnedFaceUp,

        /// <summary>Somebody else gets control of a permanent. The player is who had it before. Leaving the battlefield is an event of its own.</summary>
        LosesControl,

        /// <summary>A mana ability of a permanent has resolved. The amount is how much mana that permanent produced.</summary>
        ManaAbilityResolves,

        /// <summary>A spell was countered. The player is who did it.</summary>
        CountersSpell,

        /// <summary>A creature finished conniving.</summary>
        Connives,

        /// <summary>A card was exiled. The player is its owner.</summary>
        PutIntoExile,

        /// <summary>Permanents that phase out together have the same moment. They never leave the battlefield by it.</summary>
        PhasesOut,

        /// <summary>The same for those that phase in together.</summary>
        PhasesIn,

        /// <summary>For "Whenever you reveal ... this way" after "You may reveal the first card you draw each turn": the owner is asked, and nothing else triggers it.</summary>
        RevealsFirstDraw,

        /// <summary>An ability of a creature triggered because that creature attacked. The item is that ability.</summary>
        CausesTrigger,

        /// <summary>The last chapter ability of a Saga went on the stack, or has resolved.</summary>
        FinalChapterTriggers,
        FinalChapterResolves,

        /// <summary>A player paid life as a cost.</summary>
        PaysLife,

        /// <summary>A player exiled a card face down to cast it later for its foretell cost.</summary>
        Foretells,

        /// <summary>A player gains control of a permanent. PlayerId is who loses it, and DoneBy who gets it.</summary>
        ChangesControl,

        /// <summary>A player has won a clash.</summary>
        WinsClash,

        /// <summary>A player has airbent, earthbent, firebent or waterbent. The event says which.</summary>
        Bends,

        /// <summary>A card was put into a library from somewhere else. The player is its owner.</summary>
        PutIntoLibrary,

        /// <summary>For "at the beginning of the declare attackers step": the active player has declared all attackers, or that there are none (508.2).</summary>
        AttackersWereDeclared
    }

    /// <summary>Which card a trigger watches.</summary>
    public enum TriggerSubject
    {
        /// <summary>The event has no card, or it does not matter.</summary>
        Anything,
        /// <summary>"When this creature ..."</summary>
        Source,
        /// <summary>"Whenever equipped creature ..."</summary>
        Attached,
        /// <summary>"Whenever a creature you control ...": see <see cref="TriggerCondition.Cards"/>.</summary>
        Matching
    }

    /// <summary>The "When", "Whenever" or "At" part of a triggered ability.</summary>
    public sealed class TriggerCondition
    {
        public TriggerCondition(TriggerType type, TriggerSubject subject = TriggerSubject.Anything, CardFilter cards = null)
        {
            Type = type;
            Subject = subject;
            Cards = cards;
        }

        public TriggerType Type { get; }
        public TriggerSubject Subject { get; }
        public CardFilter Cards { get; }

        /// <summary>Whether it is the beginning of a step or phase, and not something that happens.</summary>
        internal bool IsAboutTime => (Type >= TriggerType.BeginningOfUpkeep && Type <= TriggerType.CleanupStep) || Type == TriggerType.StateHolds;

        /// <summary>
        /// Who it has to happen to or be done by: whose step begins, who casts, who draws, or who is dealt
        /// combat damage.
        /// </summary>
        public Side Player { get; internal set; }

        /// <summary>For DealsDamage and DealsCombatDamage: only damage to a player counts.</summary>
        public bool OnlyToPlayers { get; internal set; }

        /// <summary>
        /// For "whenever a source deals damage to this creature". What only says "is dealt damage" triggers once for all
        /// the damage of that moment, with its sum.
        /// </summary>
        public bool IsForEachSource { get; internal set; }

        /// <summary>Together with <see cref="OnlyToPlayers"/>, for "to a player or battle".</summary>
        public bool OrToBattles { get; internal set; }

        /// <summary>For BecomesTarget: "of a spell" leaves out abilities.</summary>
        public bool OnlyFromSpells { get; internal set; }

        /// <summary>For CastSpell: "cast or copy".</summary>
        public bool OrCopies { get; internal set; }

        /// <summary>For CounterPlaced.</summary>
        public string CounterType { get; internal set; }

        /// <summary>For ChapterReached.</summary>
        public int Chapter { get; internal set; }

        /// <summary>For "whenever one or more ...": once for everything that happens at the same time (to the same player).</summary>
        public bool IsOncePerMoment { get; internal set; }

        /// <summary>Together with <see cref="IsOncePerMoment"/>: once for each player. Damage always does that, unless it is for all of them.</summary>
        internal bool IsOncePerPlayer { get; set; }

        /// <summary>For "to one or more players" and "on one or more creatures".</summary>
        internal bool IsOnceForAllPlayers { get; set; }

        /// <summary>For "for the first time each turn", about everything that this ability is about.</summary>
        internal bool IsFirstOfItsKind { get; set; }

        /// <summary>For "their second spell each turn". 0 for any.</summary>
        public int NumberThisTurn { get; internal set; }

        /// <summary>For PutIntoGraveyard: "from anywhere other than the battlefield".</summary>
        public bool ExceptFromBattlefield { get; internal set; }

        /// <summary>For "enters untapped".</summary>
        public bool OnlyUntapped { get; internal set; }

        /// <summary>For "attacks for the first time each turn".</summary>
        public bool IsFirstThisTurn { get; internal set; }

        /// <summary>For "when the twelfth hour counter is put on this": how many there are then. 0 for any.</summary>
        public int CounterNumber { get; internal set; }

        /// <summary>Together with <see cref="OnlyToPlayers"/>, for "to a player or planeswalker".</summary>
        public bool OrToPlaneswalkers { get; internal set; }

        /// <summary>For "whenever a counter is put on": it triggers for each of them, even when they are put there together.</summary>
        internal bool IsForEach { get; set; }

        /// <summary>For anything the other properties cannot say. It gets the event, and the source and its controller.</summary>
        internal Func<TriggerEvent, EffectContext, bool> Fits { get; set; }

        /// <summary>For "attacks alone".</summary>
        public bool IsAlone { get; internal set; }

        /// <summary>Where the card has to be for this event, when that is not the battlefield, such as in exile for "the creature it haunts dies". Null for all others.</summary>
        internal ZoneType? WorksIn { get; set; }

        /// <summary>For "except the first one they draw in each of their draw steps".</summary>
        public bool ExceptFirstInDrawStep { get; internal set; }

        /// <summary>The same event, with one more thing that has to be true.</summary>
        internal TriggerCondition AndOnly(Func<TriggerEvent, EffectContext, bool> also)
        {
            var (copy, before) = ((TriggerCondition)MemberwiseClone(), Fits);
            copy.Fits = before == null ? also : (e, c) => before(e, c) && also(e, c);
            return copy;
        }
    }

    public enum ReplacementType
    {
        GainLife,
        CreateTokens,
        PlaceCounters,
        /// <summary>Matching permanents enter tapped.</summary>
        EntersTapped,
        /// <summary>Matching cards are exiled instead of going to a graveyard.</summary>
        ExileInsteadOfGraveyard,
        /// <summary>Matching permanents enter with more counters, as many as <see cref="ReplacementEffect.Plus"/>.</summary>
        EntersWithCounters,
        /// <summary>Triggered abilities of matching permanents trigger an additional time.</summary>
        TriggersAgain,
        /// <summary>Something does not make abilities of matching permanents trigger.</summary>
        DoesNotTrigger,
        LoseLife,
        /// <summary>The number of cards that a player mills at once.</summary>
        Mill,
        /// <summary>Matching permanents enter untapped, whatever else says that they enter tapped.</summary>
        EntersUntapped,
        /// <summary>How many times a player proliferates.</summary>
        Proliferate,
        GetEnergy,
        /// <summary>How many cards a player looks at for scry.</summary>
        Scry,
        /// <summary>How many cards a player draws at once, whatever the number.</summary>
        DrawSeveral,
        /// <summary>Whoever controls the permanent may put it on top of its owner's library instead of into a graveyard.</summary>
        MayGoToLibrary,
        /// <summary>A permanent that would be destroyed loses its counters of <see cref="ReplacementEffect.CounterType"/> and its damage instead.</summary>
        LosesCountersInstead
    }

    /// <summary>"If ... would ..., ... instead." for the kinds of events that the engine lets cards replace.</summary>
    public sealed class ReplacementEffect
    {
        public ReplacementEffect(ReplacementType type)
        {
            Type = type;
        }

        public ReplacementType Type { get; }

        /// <summary>Which player it is about.</summary>
        public Side Player { get; internal set; }

        /// <summary>Which cards it is about, or null for all.</summary>
        public CardFilter Cards { get; internal set; }

        /// <summary>For "would die", and not "would be put into a graveyard from anywhere".</summary>
        internal bool OnlyFromBattlefield { get; set; }
        public string CounterType { get; internal set; }
        public int Times { get; internal set; } = 1;
        public int Plus { get; internal set; }

        /// <summary>For "if an effect would put one or more counters": not for costs, combat damage and the lore counter of each turn.</summary>
        internal bool OnlyByEffects { get; set; }

        /// <summary>For "if a card would be put into a graveyard": tokens are no cards, so they still die.</summary>
        internal bool OnlyCards { get; set; }

        /// <summary>For amounts that belong to the card it happens to: "for each mana from a Treasure spent to cast it".</summary>
        internal Func<CardInstance, int> AmountFor { get; set; }

        /// <summary>For "instead exile it and you gain 2 life".</summary>
        internal int AlsoGainsLife { get; set; }

        /// <summary>For "exile it instead. When you do, ...".</summary>
        internal TriggeredAbility WhenDone { get; set; }

        /// <summary>For "instead exile that card and create a 2/2 black Zombie creature token".</summary>
        internal Func<EffectContext, CardDefinition> AlsoCreates { get; set; }

        /// <summary>For ExileInsteadOfGraveyard: what else happens to the card that is exiled.</summary>
        internal System.Action<Engine.IGameEffects, CardInstance> AfterExile { get; set; }

        /// <summary>For ExileInsteadOfGraveyard: what else happens then to the permanent that does it, for the one that is exiled as it last was.</summary>
        internal System.Action<Engine.IGameEffects, CardInstance, CardSnapshot> ExilesFor { get; set; }

        /// <summary>For ExileInsteadOfGraveyard: whether it does anything else than exiling the card.</summary>
        internal bool HasMore => CounterType != null || AlsoGainsLife > 0 || WhenDone != null || AlsoCreates != null || AfterExile != null || ExilesFor != null;

        // For tokens.
        public string OnlyTokenName { get; internal set; }
        public bool OnlyCreatureTokens { get; internal set; }

        /// <summary>"Those tokens plus an additional Food token are created instead."</summary>
        public CardDefinition ExtraToken { get; internal set; }

        /// <summary>The card type that the other tokens need for it, or null for any.</summary>
        internal string OnlyWithTokensOf { get; set; }

        /// <summary>Whether there is an extra token for each of the others, and not only one.</summary>
        public bool IsExtraForEach { get; internal set; }

        /// <summary>"Instead create one of each", if the token is one of them.</summary>
        public IReadOnlyList<string> OneOfEach { get; internal set; }

        /// <summary>For "that many 4/4 Angel tokens are created instead". It is about creature tokens, unless <see cref="OnlyWithTokensOf"/> or <see cref="OnlyTokenName"/> says something else.</summary>
        internal CardDefinition InsteadToken { get; set; }

        /// <summary>For "you may instead create that many ... or that many ...": the tokens to choose from.</summary>
        internal IReadOnlyList<CardDefinition> MayBecome { get; set; }

        /// <summary>For "you may instead create that many tokens that are copies of ...": what can be copied.</summary>
        internal CardSet MayCopy { get; set; }

        /// <summary>For "the first time you would create one or more tokens each turn".</summary>
        internal bool OnlyFirstEachTurn { get; set; }

        /// <summary>For counters: "if you would put", and not "if an effect would put". Who gets them does not matter then.</summary>
        internal bool IsAboutWhoPuts { get; set; }

        /// <summary>For "if you would get one or more counters", which is not about permanents.</summary>
        internal bool OnlyPlayers { get; set; }

        /// <summary>For Curses: only the player that the Aura enchants.</summary>
        internal bool IsOnlyForEnchanted { get; set; }

        /// <summary>For "a permanent or player": also for poison counters.</summary>
        internal bool IncludesPlayers { get; set; }

        /// <summary>For permanents that enter with as many counters as something says, instead of <see cref="Plus"/>.</summary>
        internal Amount Amount { get; set; }

        /// <summary>For "half that many ..., rounded down".</summary>
        internal bool IsHalved { get; set; }

        // For triggers: what has to cause them, or null for anything.
        public TriggerType? Cause { get; internal set; }
        public CardFilter CausedBy { get; internal set; }

        /// <summary>For "a triggered ability of this creature or an emblem you own": emblems of its controller count too.</summary>
        internal bool IncludesEmblems { get; set; }

        /// <summary>For "a triggered ability of a colorless spell you control". What does not say "spell" is about permanents only (109.2).</summary>
        internal bool IncludesSpells { get; set; }

        /// <summary>For "with additional counters and as a Mutant in addition to its other types". Null for no types.</summary>
        internal IReadOnlyList<string> AddsTypes { get; set; }

        /// <summary>For "As a historic permanent you control enters, it becomes a 7/7 Dinosaur creature": what it is from then on.</summary>
        internal Modification Becomes { get; set; }
    }

    /// <summary>Abilities for cards in a hand or a graveyard, such as "each land card in your hand has cycling {R}".</summary>
    internal sealed class GivenAbilities
    {
        public GivenAbilities(CardFilter cards, ZoneType zone, bool isForEverybody, CardBehavior abilities)
        {
            Cards = cards;
            Zone = zone;
            IsForEverybody = isForEverybody;
            Abilities = abilities;
        }

        public CardFilter Cards { get; }
        public ZoneType Zone { get; }

        /// <summary>For "in each player's hand". Otherwise only for the player who controls the permanent.</summary>
        public bool IsForEverybody { get; }
        public CardBehavior Abilities { get; }

        /// <summary>For "its miracle cost is equal to its mana cost": abilities that depend on the card. Null when all cards get the same ones.</summary>
        internal System.Func<CardInstance, CardBehavior> Of { get; set; }
    }

    /// <summary>What a static ability or a lasting effect changes about a permanent.</summary>
    public sealed class Modification
    {
        public Amount Power { get; internal set; }
        public Amount Toughness { get; internal set; }

        /// <summary>For "has base power and toughness X/Y".</summary>
        public Amount SetPower { get; internal set; }
        public Amount SetToughness { get; internal set; }

        /// <summary>For "switch its power and toughness". That comes after everything else that changes them (613.4d).</summary>
        public bool SwitchesStats { get; internal set; }
        public IReadOnlyList<string> Keywords { get; internal set; } = Array.Empty<string>();
        public bool RemovesAbilities { get; internal set; }
        public IReadOnlyList<string> AddTypes { get; internal set; } = Array.Empty<string>();

        /// <summary>For "is goaded": by whoever controls the ability.</summary>
        internal bool Goads { get; set; }

        /// <summary>For "is the chosen type": the creature type chosen for the permanent with the ability.</summary>
        public bool AddsChosenType { get; internal set; }

        /// <summary>For "has the creature types of the last creature card exiled with it": looked up when the types are worked out.</summary>
        internal Func<EffectContext, IEnumerable<string>> TypesOf { get; set; }

        /// <summary>For "is every creature type".</summary>
        public bool AddsEveryCreatureType { get; internal set; }

        /// <summary>For "loses all creature types". It happens before any are added.</summary>
        public bool RemovesCreatureTypes { get; internal set; }
        
        /// <summary>For "isn't a creature".</summary>
        public IReadOnlyList<string> RemoveTypes { get; internal set; } = Array.Empty<string>();

        /// <summary>For "loses all other card types and creature types": only supertypes and <see cref="AddTypes"/> are left.</summary>
        public bool ReplacesTypes { get; internal set; }

        /// <summary>
        /// For "nonbasic lands are Mountains": the land types in <see cref="AddTypes"/> take the place of the old ones, and the
        /// land loses the abilities that are written on it.
        /// </summary>
        public bool SetsLandTypes { get; internal set; }

        /// <summary>Whether nothing is left of the rules text of what it changes.</summary>
        internal bool TakesAllAbilities => RemovesAbilities || SetsLandTypes;

        /// <summary>For "loses flying".</summary>
        public IReadOnlyList<string> RemoveKeywords { get; internal set; } = Array.Empty<string>();

        /// <summary>For "and can't have hexproof": later effects do not give it back.</summary>
        public bool RemovesForGood { get; internal set; }

        /// <summary>Changeling that is given to something also changes its types.</summary>
        internal bool MakesEveryCreatureType => AddsEveryCreatureType || Keywords.Contains(Keyword.Changeling);
        internal bool ChangesTypes => TypesOf != null || AddTypes.Count > 0 || AddsChosenType || MakesEveryCreatureType || RemovesCreatureTypes || RemoveTypes.Count > 0 || ReplacesTypes || SetsLandTypes;

        /// <summary>Replaces all colors when it is not null.</summary>
        public IReadOnlyList<ManaType> SetColors { get; internal set; }

        /// <summary>For "enchanted land is the chosen color".</summary>
        internal bool SetsChosenColor { get; set; }

        /// <summary>For "in addition to their other colors".</summary>
        internal bool AddsColors { get; set; }

        /// <summary>Abilities in quotation marks, as in "Lands you control have '{T}: Add one mana of any color.'"</summary>
        public CardBehavior Abilities { get; internal set; }

        /// <summary>For "has all activated abilities of ...": the cards that have them. It is looked up when the abilities are worked out.</summary>
        internal Func<EffectContext, IEnumerable<CardInstance>> ActivatedOf { get; set; }

        /// <summary>For "has all activated and triggered abilities of ...".</summary>
        internal bool AlsoTriggeredOf { get; set; }

        /// <summary>For "you may activate each of those abilities only once each turn".</summary>
        internal bool OnceEachOf { get; set; }

        /// <summary>For "has flying as long as a card exiled with it has flying. The same is true for ...": looked up when the abilities are worked out.</summary>
        internal Func<EffectContext, IEnumerable<string>> KeywordsOf { get; set; }

        /// <summary>For "has all loyalty abilities of ...".</summary>
        internal bool OnlyLoyaltyOf { get; set; }

        /// <summary>For "becomes a legendary Equipment artifact named ...": its new name. Only for what resolved spells and abilities leave behind.</summary>
        internal string Name { get; set; }

        /// <summary>For "Mana abilities of this land cost an additional 1 life to activate."</summary>
        internal int LifeForMana { get; set; }

        /// <summary>Whether it only says which types and colors something has. Doing that again changes nothing more.</summary>
        private bool IsOnlyAboutLooks => Power == null && Toughness == null && SetPower == null && SetToughness == null && !SwitchesStats && Keywords.Count == 0 && RemoveKeywords.Count == 0
            && !TakesAllAbilities && Abilities == null && ActivatedOf == null && KeywordsOf == null && !Goads && !AddsChosenType && TypesOf == null && !SetsChosenColor && Name == null && LifeForMana == 0;

        /// <summary>Whether it says the same about types and colors as another one, and nothing else.</summary>
        internal bool Repeats(Modification other) => IsOnlyAboutLooks && other.IsOnlyAboutLooks
            && ReplacesTypes == other.ReplacesTypes && RemovesCreatureTypes == other.RemovesCreatureTypes && AddsEveryCreatureType == other.AddsEveryCreatureType && AddsColors == other.AddsColors
            && AddTypes.SequenceEqual(other.AddTypes) && RemoveTypes.SequenceEqual(other.RemoveTypes)
            && (SetColors == null ? other.SetColors == null : other.SetColors != null && SetColors.SequenceEqual(other.SetColors));
    }

    /// <summary>Changes what spells cost.</summary>
    public sealed class CostChange
    {
        public CostChange(CardFilter spells, Side caster, ManaCost less, ManaCost more = null)
        {
            Spells = spells;
            Caster = caster;
            Less = less;
            More = more;
        }

        /// <summary>For "This effect reduces only the amount of colored mana you pay."</summary>
        public bool ReducesOnlyColored { get; internal set; }

        /// <summary>For "for each ...": how many times it counts. It is counted for whoever controls the permanent.</summary>
        internal Amount Times { get; set; }

        /// <summary>For "Spells you cast that target a creature cost {2} less to cast."</summary>
        internal CardFilter IfTarget { get; set; }

        /// <summary>For "Spells your opponents cast that target you or a permanent you control cost {2} more to cast."</summary>
        internal bool IfTargetsYou { get; set; }

        internal bool IsForTargets => IfTarget != null || IfTargetsYou;

        /// <summary>For "for each target".</summary>
        internal bool IsForEachTarget { get; set; }

        /// <summary>For "the next spell you cast this turn costs {2} less to cast".</summary>
        internal bool IsOnlyNext { get; set; }

        /// <summary>For "for each card with the same name as that spell": how many times it counts for the card that is cast.</summary>
        internal Func<EffectContext, CardInstance, int> TimesFor { get; set; }

        /// <summary>The same for an amount that belongs to whoever casts the spell.</summary>
        internal Func<PlayerState, int> TimesForCaster { get; set; }

        /// <summary>For "during your turn" and "the first spell you cast each turn". It gets the permanent and the one who casts.</summary>
        internal Func<EffectContext, PlayerState, CardInstance, bool> Applies { get; set; }

        public CardFilter Spells { get; }
        public Side Caster { get; }
        public ManaCost Less { get; }
        public ManaCost More { get; }
    }

    /// <summary>Something that is simply true while the card is on the battlefield. Only the set parts apply.</summary>
    public sealed class StaticAbility
    {
        public StaticAbility(string text)
        {
            Text = text;
        }

        public string Text { get; }

        /// <summary>Which permanents <see cref="Change"/> applies to: Source, Attached or Matching.</summary>
        public TriggerSubject AppliesTo { get; internal set; }
        public CardFilter Cards { get; internal set; }
        public Modification Change { get; internal set; }

        /// <summary>For "each land card in your hand has cycling {R}".</summary>
        internal GivenAbilities GivesElsewhere { get; set; }

        /// <summary>
        /// For "The same is true for creature spells you control and creature cards you own that aren't on the
        /// battlefield." Only the types in <see cref="Change"/> apply there.
        /// </summary>
        public bool AppliesInAllZones { get; internal set; }

        /// <summary>For AppliesInAllZones: which cards outside the battlefield it is about, by what they look like. Creature cards if it is null.</summary>
        internal Func<Characteristics, bool> CardsElsewhere { get; set; }

        /// <summary>For AppliesInAllZones: only for spells besides the battlefield, as in "permanent spells you control are enchantments".</summary>
        internal bool OnlySpellsElsewhere { get; set; }

        /// <summary>
        /// For "Creature spells you control and creature cards you own in any zone other than the battlefield or the stack get +3/+3": how much
        /// power and toughness they get. Null for no such ability.
        /// </summary>
        internal (int Power, int Toughness)? CreaturesElsewhereGet { get; set; }

        /// <summary>For "You control enchanted creature."</summary>
        public bool GrantsControl { get; internal set; }
        public CostChange CostChange { get; internal set; }
        public ReplacementEffect Replacement { get; internal set; }
        public bool RemovesMaximumHandSize { get; internal set; }
        /// <summary>For "your maximum hand size is increased by one" and "each opponent's maximum hand size is reduced by seven".</summary>
        internal int MaximumHandSize { get; set; }
        internal Side HandSizeOf { get; set; } = Side.You;

        /// <summary>For "your maximum hand size is five".</summary>
        internal Amount SetsHandSize { get; set; }
        public int ExtraLandPlays { get; internal set; }
        public RuleChange Rule { get; internal set; }

        /// <summary>A cost that you may pay "as this creature attacks" (508.1g), such as exert, with the "when you do" that belongs to it.</summary>
        internal Effect AsItAttacks { get; set; }

        /// <summary>For land plays and the maximum hand size: "each player" and not only "you".</summary>
        public bool IsForEveryone { get; internal set; }

        /// <summary>For "As long as this card is in your graveyard".</summary>
        public bool WorksInGraveyard { get; internal set; }

        /// <summary>For eminence: "as long as this is in the command zone or on the battlefield".</summary>
        internal bool IsAlsoInCommandZone { get; set; }

        /// <summary>For "As long as ...". Null means always.</summary>
        public Condition Condition { get; internal set; }

        public override string ToString() => Text;
    }
}

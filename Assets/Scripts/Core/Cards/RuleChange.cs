using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    public enum Rounding { Up, Down }

    public enum RuleType
    {
        /// <summary>The controller may vote one more time whenever they vote.</summary>
        VotesAgain,
        /// <summary>The controller chooses how each player votes.</summary>
        ChoosesVotes,
        /// <summary>Players can't cast matching spells.</summary>
        CannotCast,
        /// <summary>Players can cast no more than <see cref="RuleChange.Number"/> matching spells each turn.</summary>
        SpellLimit,
        /// <summary>Abilities of matching permanents can't be activated.</summary>
        CannotActivate,
        /// <summary>Matching spells can be cast whenever an instant can.</summary>
        CastAsThoughFlash,
        /// <summary>Matching players can cast spells only when they could cast a sorcery.</summary>
        OnlySorceryTiming,
        SpellsCannotBeCountered,
        /// <summary>Matching cards can be played from <see cref="RuleChange.Zone"/>, which is the graveyard or the top of the library.</summary>
        PlayFromZone,
        /// <summary>The player sees the top card of their library, or everybody does.</summary>
        SeesTopOfLibrary,
        /// <summary>The player has hexproof, shroud or protection.</summary>
        PlayerHasKeyword,
        /// <summary>Creatures can only attack the player when their controller pays <see cref="RuleChange.Amount"/> for each.</summary>
        AttackTax,
        /// <summary>No more than <see cref="RuleChange.Number"/> creatures can attack the player each combat. With 0, matching creatures can't attack them at all.</summary>
        AttackLimit,
        /// <summary>Matching creatures can boast twice each turn.</summary>
        BoastsTwice,
        /// <summary>Each power-up ability of matching permanents can be activated an additional time.</summary>
        PowersUpOnceMore,
        /// <summary>The controller of the ability searches in place of the player, exiles what they find, and may play it.</summary>
        TakesSearches,
        /// <summary>Matching permanents also untap during the untap steps of other players.</summary>
        UntapsInOtherTurns,

        /// <summary>The player draws a card in the draw step of each opponent.</summary>
        DrawsInOtherTurns,

        /// <summary>Whenever the player would lose the game, the card is exiled and their life total becomes <see cref="RuleChange.Number"/>.</summary>
        InsteadOfLosing,
        LifeCannotChange,
        CannotGainLife,
        CannotLoseTheGame,
        /// <summary>The player loses no life, and so cannot pay any either.</summary>
        CannotLoseLife,
        /// <summary>Loyalty abilities of matching planeswalkers can be activated twice each turn.</summary>
        LoyaltyTwice,
        /// <summary>Damage from matching sources is multiplied, increased or prevented.</summary>
        Damage,
        /// <summary>Abilities with {T} of matching creatures can be used as if they had haste.</summary>
        IgnoresSummoningSickness,
        /// <summary>Matching attackers can only be blocked by creatures that fit <see cref="RuleChange.OtherCards"/>.</summary>
        BlockRestriction,
        /// <summary>Matching creatures, or all of them, can block as if attackers did not have the landwalk in <see cref="RuleChange.Keyword"/>, or any.</summary>
        BlocksDespiteLandwalk,
        /// <summary>Abilities of matching permanents cost <see cref="RuleChange.Amount"/> less.</summary>
        AbilitiesCostLess,
        /// <summary>Mana of any type can be spent as if it were any color.</summary>
        SpendsManaAsAnyColor,
        CannotSearchLibraries,
        /// <summary>Players can draw no more than <see cref="RuleChange.Number"/> cards each turn.</summary>
        DrawLimit,
        /// <summary>Players have no step or phase that begins with <see cref="RuleChange.Step"/>.</summary>
        SkipsStep,
        SkipsExtraTurns,
        /// <summary>Matching permanents or, without <see cref="RuleChange.Cards"/>, players can't get counters, or none of <see cref="RuleChange.CounterType"/>.</summary>
        CannotGetCounters,
        /// <summary>Matching creatures deal combat damage equal to their toughness.</summary>
        DamageByToughness,
        /// <summary>Matching cards can't enter the battlefield from graveyards and libraries.</summary>
        CannotEnterFromGraveyardOrLibrary,
        /// <summary>Matching spells have <see cref="RuleChange.Keyword"/> while they are cast, such as convoke.</summary>
        SpellsHaveKeyword,

        /// <summary>Matching cards can be cast in the ways that <see cref="RuleChange.Gives"/> has, such as for a prowl cost.</summary>
        SpellsHaveAbilities,

        /// <summary>"You may cast creature spells from your graveyard using their sneak abilities": <see cref="RuleChange.Keyword"/> is the name of the option.</summary>
        GraveyardSpellsUse,

        /// <summary>"You may plot nonland cards from the top of your library": <see cref="RuleChange.Cards"/>.</summary>
        PlotsFromLibrary,

        /// <summary>The next matching spell gets <see cref="RuleChange.Gift"/>, such as a counter that it enters with.</summary>
        SpellsGetMore,

        /// <summary>"Whenever you tap a land for mana, add an additional {G}" and "it produces twice as much".</summary>
        ExtraMana,

        IgnoresLegendRule,

        /// <summary>"If you would flip a coin, instead flip two coins and ignore one."</summary>
        FlipsTwoCoins,

        /// <summary>One die more is rolled, and the lowest result does not count.</summary>
        RollsOneMore,

        /// <summary>"After you roll a die, you may pay 1 life. If you do, increase or decrease the result by 1. Do this only once each turn." The number is the life.</summary>
        ShiftsDie,

        /// <summary>"Combat damage can't be prevented."</summary>
        DamageCannotBePrevented,

        /// <summary>"All damage is dealt as though its source had wither."</summary>
        DamageHasKeyword,

        /// <summary>"You don't lose the game for having 0 or less life."</summary>
        SurvivesWithoutLife,

        /// <summary>"If an opponent would draw a card ..., instead you draw a card."</summary>
        StealsDraws,

        /// <summary>"If a creature an opponent controls attacks, all creatures that opponent controls attack if able."</summary>
        AttacksTogether,

        /// <summary>"You gain life rather than lose life from radiation."</summary>
        RadiationGivesLife,

        /// <summary>"Planeswalkers you control aren't put into their owners' graveyards for having 0 loyalty."</summary>
        SurvivesWithoutLoyalty,

        /// <summary>Everybody sees the cards in the hands of these players.</summary>
        HandIsRevealed,

        /// <summary>"For each {B} in a cost, you may pay 2 life rather than pay that mana."</summary>
        PaysLifeForBlack,

        /// <summary>For Pilots: these creatures count as stronger when they crew a Vehicle or saddle a Mount.</summary>
        CrewsWithMorePower,

        /// <summary>For the Defilers: 2 life can be paid in place of one mana symbol of a spell.</summary>
        PaysLifeForOneSymbol,

        /// <summary>"Spells your opponents cast that target this creature cost an additional 3 life to cast."</summary>
        TargetingCostsLife,

        /// <summary>The player's unspent mana stays, as it is or as <see cref="RuleChange.BecomesMana"/>.</summary>
        KeepsMana,

        /// <summary>Matching players can only cast spells during their own turns.</summary>
        OnlyOwnTurn,

        /// <summary>No more than <see cref="RuleChange.Number"/> creatures can attack or block, as <see cref="RuleChange.Keyword"/> says.</summary>
        CombatLimit,

        /// <summary>"You may activate loyalty abilities of ~ any time you could cast an instant." See OnlyEquip and OnlyLoyalty.</summary>
        ActivatesAnyTime,

        /// <summary>
        /// "~ can't attack its owner", with Cards and Forbids, and "~ can't be attacked", with OtherCards. A Number is how many
        /// creatures can attack those each combat.
        /// </summary>
        AttackBan,

        /// <summary>"Attacking doesn't cause creatures you control to tap." The creatures do not have vigilance.</summary>
        AttacksWithoutTapping,

        /// <summary>"As long as enchanted creature is face down, it can't be turned face up."</summary>
        CannotTurnFaceUp,

        /// <summary>
        /// "If your life total would be reduced to 0 or less, instead transform this creature and your life total becomes 3. Then if this
        /// creature didn't transform this way, you lose the game." The number is the new life total.
        /// </summary>
        TransformsAtNoLife,

        /// <summary>
        /// "If damage dealt to a planeswalker you control of the chosen type would result in all loyalty counters on it being removed, instead all but one of those
        /// counters are removed."
        /// </summary>
        KeepsLastLoyalty,

        /// <summary>"Damage that would reduce your life total to less than 1 reduces it to 1 instead."</summary>
        DamageLeavesOneLife,

        /// <summary>"Players can't untap more than one land during their untap steps."</summary>
        UntapLimit,

        /// <summary>"If you would copy a spell one or more times, instead copy it that many times plus an additional time."</summary>
        CopiesSpellsMore,

        /// <summary>"If an opponent would search a library, that player searches the top four cards of that library instead."</summary>
        SearchesOnlyTop,

        /// <summary>"If you would draw a card, instead ...": <see cref="RuleChange.Instead"/>.</summary>
        DrawsOtherwise,

        /// <summary>"Creatures your opponents control can be the targets of spells and abilities as though they didn't have hexproof."</summary>
        IgnoresHexproof,

        /// <summary>"If a nontoken creature would enter and it wasn't cast, exile it instead."</summary>
        ExilesUncast,

        /// <summary>"If an opponent would gain life, that player loses that much life instead."</summary>
        LosesInsteadOfGaining,

        /// <summary>"Damage doesn't cause you to lose life."</summary>
        DamageCostsNoLife,

        /// <summary>"You can't play lands."</summary>
        CannotPlayLands,

        /// <summary>"Damage isn't removed from ~ during cleanup steps."</summary>
        DamageStays,

        /// <summary>"Enchanted creature can attack as though it had haste."</summary>
        AttacksWithoutHaste,
        /// <summary>The attacking player may have the damage of these creatures go to what they attack, as though they weren't blocked.</summary>
        DamageAsUnblocked,
        /// <summary>Creatures can only block when their controller pays <see cref="RuleChange.Number"/> for each.</summary>
        BlockTax,

        /// <summary>One more loyalty ability of matching planeswalkers can be activated each turn, for each time that this applies.</summary>
        LoyaltyOnceMore,

        /// <summary>What an effect makes the player discard can go on top of their library instead of into the graveyard.</summary>
        DiscardsOntoLibrary,

        /// <summary>Matching creatures can attack some players, <see cref="RuleChange.OnlyPlayersWho"/>, as though they didn't have defender.</summary>
        AttacksDespiteDefender,

        /// <summary>"All cards that aren't on the battlefield, spells, and permanents are colorless."</summary>
        EverythingIsColorless,

        /// <summary>All cards in all zones are also the color that was chosen for the source.</summary>
        EverythingIsChosenColor,

        /// <summary>These permanents can't be the targets of what a player does with the sources in <see cref="RuleChange.OtherCards"/>.</summary>
        CannotBeTargeted,

        /// <summary>These creatures crew Vehicles and saddle Mounts with their toughness. The Keyword "crew" is for Vehicles only.</summary>
        CrewsWithToughness,

        /// <summary>"Lethal damage dealt to creatures you control is determined by their power rather than their toughness."</summary>
        LethalByPower,

        /// <summary>For Equipment: the only creatures it can be attached to.</summary>
        AttachesOnlyTo,

        /// <summary>"Non-Human Werewolves you control can't transform."</summary>
        CannotTransform,

        /// <summary>"If an opponent would face a villainous choice, they face that choice an additional time."</summary>
        FacesChoicesAgain,

        /// <summary>"If a land is tapped for mana, it produces {C} instead of any other type and amount."</summary>
        LandsProduceOnly,

        /// <summary>The first coins that a player flips each turn come up heads.</summary>
        WinsFirstFlips,

        /// <summary>"If a creature you control would connive, instead you draw a card, then that creature connives."</summary>
        DrawsBeforeConniving,

        /// <summary>"As you cascade, you may put a land card from among the exiled cards onto the battlefield tapped."</summary>
        TakesLandWhileCascading,

        /// <summary>"A player losing unspent mana causes that player to lose that much life."</summary>
        UnspentManaHurts,

        /// <summary>"Blitz costs you pay cost {1} less ...": the way to cast is the <see cref="RuleChange.Keyword"/>.</summary>
        OptionCostsLess,

        /// <summary>"Sagas you control have read ahead."</summary>
        SagasReadAhead,

        /// <summary>What opponents control can't make the player discard cards or sacrifice permanents, as the Keyword says. See also <see cref="RuleChange.OnlyOwnTriggers"/>.</summary>
        CannotMakeYou,

        /// <summary>"The next time one or more creatures or planeswalkers enter this turn, they enter as copies of the chosen creature."</summary>
        NextEnterAsCopies,

        /// <summary>"Stun counters can't be removed from permanents your opponents control."</summary>
        KeepsCounters,

        /// <summary>"If a creature you control would explore, instead it explores, then it explores again."</summary>
        ExploresAgain,

        /// <summary>"Your devotion to each color and each combination of colors is increased by one."</summary>
        MoreDevotion,

        /// <summary>"Each spell that would cost less than three mana to cast costs three mana to cast."</summary>
        LeastSpellCost,

        /// <summary>"You may look at an additional two cards each time you surveil."</summary>
        SurveilsMore,

        /// <summary>"Planeswalkers' loyalty abilities you activate cost an additional [+1] to activate."</summary>
        LoyaltyCostsMore,

        /// <summary>"Players can't pay life or sacrifice creatures to cast spells or activate abilities."</summary>
        CannotPayWith,

        /// <summary>"If an opponent would draw two or more cards, instead you and that player each draw a card."</summary>
        SharesDraws,

        /// <summary>"~ can't have more than seven dream counters on it": the rest is removed as a state-based action (704.5r).</summary>
        CounterLimit,

        /// <summary>"If damage would be dealt to ~, instead that damage is dealt, but all other damage already dealt to it is healed" (701.69).</summary>
        DamageHeals,

        /// <summary>Creatures with toughness greater than their power count with their toughness when they are tapped for station.</summary>
        StationsWithToughness
    }

    /// <summary>Something that a card changes about the rules of the game, for a player or for certain cards.</summary>
    public sealed class RuleChange
    {
        public RuleChange(RuleType type)
        {
            Type = type;
        }

        public RuleType Type { get; }

        /// <summary>Whom it is about, seen from the controller of the ability.</summary>
        public Side Player { get; internal set; }

        /// <summary>For Curses: only the player that the Aura enchants.</summary>
        internal bool IsOnlyForEnchanted { get; set; }

        /// <summary>Which cards it is about. Null for all.</summary>
        public CardFilter Cards { get; internal set; }

        /// <summary>For BlockRestriction: what can still block.</summary>
        public CardFilter OtherCards { get; internal set; }
        public int Number { get; internal set; }
        public Amount Amount { get; internal set; }

        /// <summary>For AttackTax: an amount that differs from one attacker to another.</summary>
        internal System.Func<CardInstance, int> AmountFor { get; set; }
        public string Keyword { get; internal set; }

        /// <summary>For PlayFromZone. For CannotCast: the only zone that spells can still be cast from.</summary>
        public ZoneType? Zone { get; internal set; }

        /// <summary>For CannotCast: the zones it is about, or null for all.</summary>
        public ZoneType[] NotFrom { get; internal set; }

        /// <summary>For PlayFromZone: whether lands can be played, and whether spells can be cast.</summary>
        public bool ForLands { get; internal set; }
        public bool ForSpells { get; internal set; }

        /// <summary>For PlayFromZone: "pay life equal to its mana value rather than pay its mana cost".</summary>
        /// <summary>"Without paying their mana costs."</summary>
        public bool IsFree { get; internal set; }

        public bool PaysLifeInstead { get; internal set; }

        /// <summary>For PlayFromZone: what has to be paid as well.</summary>
        public Cost Extra { get; internal set; }

        /// <summary>The same when it depends on the permanent that has this ability, such as "return a creature other than this one". Null for all others.</summary>
        internal System.Func<CardInstance, Cost> ExtraFrom { get; set; }

        /// <summary>For PlayFromZone: "If a spell cast this way would be put into your graveyard, exile it instead."</summary>
        public bool ExilesAfterwards { get; internal set; }

        /// <summary>For PlayFromZone: the name of this way to cast a spell, such as "Escape", or null. A creature that was cast so has escaped (702.138c).</summary>
        internal string WayToCast { get; set; }

        /// <summary>For flashback and escape with a cost like the mana cost: it takes the place of the mana cost, so no other cost can do that as well. (118.9a)</summary>
        internal bool IsInsteadOfMana { get; set; }

        /// <summary>For PlayFromZone: only one card each turn.</summary>
        public bool IsOncePerTurn { get; internal set; }

        /// <summary>For CannotActivate: "unless they're mana abilities".</summary>
        public bool AllowsMana { get; internal set; }

        /// <summary>For CannotActivate: only loyalty abilities.</summary>
        internal bool OnlyLoyalty { get; set; }

        /// <summary>For LoyaltyOnceMore: only the ability with this text, and none that the planeswalker has from somewhere else. Null for all of them.</summary>
        internal string OnlyAbility { get; set; }

        /// <summary>For SpellsCannotBeCountered: abilities can't be countered either.</summary>
        internal bool AlsoAbilities { get; set; }

        /// <summary>For IgnoresHexproof: "Ward abilities of those creatures don't trigger."</summary>
        internal bool IgnoresWard { get; set; }

        /// <summary>For IgnoresHexproof: opponents too, and not only their creatures.</summary>
        internal bool AlsoPlayers { get; set; }

        /// <summary>For PlayFromZone: what several rules share when only one of them can be used each turn.</summary>
        internal object SharedLimit { get; set; }

        /// <summary>For "a permanent spell of each permanent type": the player chooses which type a card counts as.</summary>
        internal bool IsOneOfEachType { get; set; }

        /// <summary>For spells: only the next one that is cast, and then it is used up.</summary>
        public bool IsOnlyNext { get; internal set; }

        /// <summary>For "gains no life instead", which replaces something with nothing. So it can still be done, such as for a cost (614.17).</summary>
        internal bool IsInstead { get; set; }

        /// <summary>For AbilitiesCostLess: "This effect can't reduce the mana in that cost to less than one mana."</summary>
        public bool LeavesOneMana { get; internal set; }

        /// <summary>For SeesTopOfLibrary: all players see it.</summary>
        public bool IsRevealed { get; internal set; }

        /// <summary>For SpellsGetMore: where the card of the next spell goes as it resolves. Null for the usual place.</summary>
        internal ZoneType? EndsIn { get; set; }

        /// <summary>For SpellsHaveKeyword and the next spell: from where it has to be cast, or null for anywhere.</summary>
        internal System.Func<ZoneType, bool> IsFrom { get; set; }

        /// <summary>For CannotSearchLibraries: only their own spells and abilities do not let them search.</summary>
        internal bool OnlyByOwnEffects { get; set; }

        /// <summary>For CannotBeTargeted and SpellsCannotBeCountered: only what spells do counts, and not what abilities do.</summary>
        internal bool OnlyBySpells { get; set; }

        /// <summary>For DiscardsOntoLibrary: only what opponents control.</summary>
        internal bool OnlyByOpponents { get; set; }

        /// <summary>For NextEnterAsCopies: what they become copies of, as it is now or as it last was.</summary>
        internal System.Func<CardCharacteristics> Original { get; set; }

        /// <summary>For NextEnterAsCopies: the permanents that entered together when it was used, or null as long as it waits. It is about all of them and nothing later.</summary>
        internal object UsedFor { get; set; }

        /// <summary>For "triggered abilities you control can't cause you to ...", and not what opponents control.</summary>
        internal bool OnlyOwnTriggers { get; set; }

        /// <summary>For "Target player can't cast spells this turn": the players it is about, or null.</summary>
        internal System.Collections.Generic.IReadOnlyList<int> OnlyPlayerIds { get; set; }

        /// <summary>For "each opponent who attacked with a creature this turn". The number is the id of the player.</summary>
        internal System.Func<State.GameState, int, bool> OnlyPlayersWho { get; set; }

        /// <summary>For "Each opponent who attacked you or a planeswalker you control this turn can't cast spells."</summary>
        internal bool OnlyWhoAttackedYou { get; set; }

        /// <summary>For PaysLifeForOneSymbol, such as "{G}". For AttackTax, what has to be paid for each creature in place of <see cref="Amount"/>.</summary>
        internal string ManaSymbol { get; set; }

        /// <summary>For AbilitiesCostLess: only abilities that target one of these.</summary>
        internal CardFilter IfTarget { get; set; }

        /// <summary>For AbilitiesCostLess: only equip abilities.</summary>
        internal bool OnlyEquip { get; set; }

        /// <summary>For AbilitiesCostLess: only the first of them each turn. Its condition says whether there was one already.</summary>
        internal bool IsForFirst { get; set; }

        /// <summary>Whether players can do something to ignore this rule for a turn. See <see cref="IgnoreKey"/>.</summary>
        internal bool CanBeIgnored { get; set; }
        internal static object IgnoreKey(int playerId) => ("ignores the rule", playerId);

        /// <summary>For AbilitiesCostLess and CannotActivate: only abilities of this kind, such as cycling.</summary>
        internal System.Func<ActivatedAbility, bool> OnlyAbilities { get; set; }

        /// <summary>For PlayFromZone: "you may pay ... rather than pay the mana cost".</summary>
        internal ManaCost InsteadOfMana { get; set; }

        /// <summary>For SpellsHaveAbilities: what this card gets, or null for nothing. The cost can depend on the card.</summary>
        internal System.Func<CardInstance, CardBehavior> Gives { get; set; }

        /// <summary>For DrawsOtherwise: what happens instead of the draw.</summary>
        internal Effect Instead { get; set; }

        /// <summary>For "you may instead".</summary>
        internal bool IsChoice { get; set; }

        /// <summary>For "except the first one you draw in each of your draw steps".</summary>
        internal bool ExceptFirstInDrawStep { get; set; }

        /// <summary>For "while your library has no cards in it".</summary>
        internal bool OnlyWithoutLibrary { get; set; }

        /// <summary>For DrawsOtherwise: "The first time you would draw a card each turn".</summary>
        internal bool OnlyFirstDraw { get; set; }

        /// <summary>For PlayFromZone: only cards exiled with the permanent, whoever owns them.</summary>
        internal bool OnlyExiledWithIt { get; set; }

        /// <summary>For PlayFromZone: "mana of any type can be spent to cast it". For SpendsManaAsAnyColor: as which mana.</summary>
        internal ManaUse Spends { get; set; }

        /// <summary>For PlayFromZone: "If you cast a spell this way, it gains ...".</summary>
        internal ManaGift Gift { get; set; }

        /// <summary>For PlayFromZone: only spells that something else lets the player cast from there for their mana cost.</summary>
        internal bool OnlyIfCastable { get; set; }

        /// <summary>
        /// For PlayFromZone: the rule for spells from wherever the player casts them, as in "you may pay {0} rather than pay the mana cost for spells you cast".
        /// From anywhere but the hand and the command zone, something else has to let the player cast them.
        /// </summary>
        internal IEnumerable<RuleChange> ForEveryZone() => new[] { ZoneType.Hand, ZoneType.Command, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Library }.Select(zone =>
        {
            var rule = (RuleChange)MemberwiseClone();
            rule.Zone = zone;
            rule.OnlyIfCastable = rule.OfAnyOwner = zone != ZoneType.Hand && zone != ZoneType.Command;
            return rule;
        });

        /// <summary>For PlayFromZone in an effect: "you may cast a creature spell from your graveyard this turn" is about one card each time it happens.</summary>
        internal bool IsForOneCard { get; set; }

        /// <summary>The same rule with a limit of its own, for this one time.</summary>
        internal RuleChange WithLimit(State.PlayLimit limit)
        {
            var rule = (RuleChange)MemberwiseClone();
            rule.SharedLimit = limit;
            return rule;
        }

        /// <summary>For PlayFromZone: "During each player's turn, that player may ...".</summary>
        internal bool OnlyInOwnTurn { get; set; }

        /// <summary>For PlayFromZone: "When they do, ...". It is an ability of whoever controls the permanent.</summary>
        internal TriggeredAbility WhenPlayed { get; set; }

        /// <summary>For PlayFromZone: "from any graveyard".</summary>
        internal bool OfAnyOwner { get; set; }

        /// <summary>For SpendsManaAsAnyColor: only to activate abilities. <see cref="ForSpells"/> is only to cast spells.</summary>
        internal bool ForAbilities { get; set; }

        /// <summary>For SpendsManaAsAnyColor: only mana of this color counts as every color. Null for all mana.</summary>
        internal ManaType? SpendsOnly { get; set; }

        /// <summary>For the top card of the library, or the hand, of one certain player, to see it or to play from it. Null for one's own.</summary>
        internal int? ZoneOf { get; set; }

        /// <summary>For AttackLimit: the player's planeswalkers can't be attacked either.</summary>
        internal bool IncludesPlaneswalkers { get; set; }
        internal ManaType? BecomesMana { get; set; }

        /// <summary>For AttackBan: the attacker, what it would attack, and who defends that.</summary>
        internal System.Func<State.GameState, CardInstance, GameTarget, int, bool> Forbids { get; set; }

        /// <summary>The same with the permanent that says so first, for what it has chosen.</summary>
        internal System.Func<CardInstance, State.GameState, CardInstance, GameTarget, int, bool> ForbidsBySource { get; set; }

        /// <summary>For PlayFromZone: "as though they had flash".</summary>
        internal bool IsAnyTime { get; set; }

        /// <summary>For PlayFromZone: only the player's own cards, also of those that are exiled with the permanent.</summary>
        internal bool OnlyOwnCards { get; set; }

        /// <summary>For CannotActivate: "abilities that aren't mana abilities or loyalty abilities".</summary>
        internal bool AllowsLoyalty { get; set; }

        /// <summary>For AttacksWithoutHaste: only to attack somebody else than the controller of the permanent.</summary>
        internal bool OnlyAgainstOpponents { get; set; }

        // For Damage.
        internal bool HarmsEnchantedPlayer { get; set; }

        /// <summary>For Damage: only what is dealt to the player that the source has chosen, or to a permanent of that player.</summary>
        internal bool HarmsChosenPlayer { get; set; }

        /// <summary>For "if it would deal less than X damage, it deals X damage instead".</summary>
        internal Amount RaisesTo { get; set; }
        public int Times { get; internal set; } = 1;
        public bool Prevents { get; internal set; }

        /// <summary>For Prevents: "prevent 1 of that damage". Null for all of it.</summary>
        public int? PreventsOnly { get; internal set; }

        /// <summary>For Prevents: "prevent all but 1 of that damage".</summary>
        public int LeavesDamage { get; internal set; }

        /// <summary>For Prevents: "prevent half that damage, rounded up".</summary>
        public Rounding? PreventsHalf { get; internal set; }

        /// <summary>"The next 3 damage" or "the next time". Null for what does not get used up.</summary>
        internal DamageShield Shield { get; set; }

        /// <summary>For WhenPrevented: once for each source, and not once for all damage that is dealt at the same time.</summary>
        public bool IsForEachSource { get; internal set; }

        /// <summary>For WhenPrevented: also for damage that can't be prevented (615.12).</summary>
        public bool ActsOnAllDamage { get; internal set; }
        public bool OnlyCombat { get; internal set; }

        /// <summary>For "for each 1 damage prevented this way": gets what would have dealt it, who would have been dealt it, and how much.</summary>
        internal System.Action<Engine.IGameEffects, EffectContext, CardInstance, GameTarget, int> WhenPrevented { get; set; }

        /// <summary>For WhenPrevented: once for all damage of the moment, no matter to how many it would be dealt.</summary>
        internal bool CountsTogether { get; set; }

        /// <summary>For WhenPrevented: greater than zero when that is good for whoever would have been dealt the damage, less than zero when it is bad, and zero when that depends.</summary>
        internal int Worth { get; set; }
        public bool OnlyNoncombat { get; internal set; }

        /// <summary>For Damage: who is dealt it instead. Null when it is not redirected.</summary>
        internal DamageTaker Taker { get; set; }

        /// <summary>For Damage: only what one of these objects deals. Null for what the other properties say.</summary>
        internal System.Collections.Generic.IReadOnlyList<DamageDealer> DealtBy { get; set; }

        /// <summary>For SkipsStep. The beginning of combat stands for the whole combat phase.</summary>
        public TurnStep Step { get; internal set; }

        /// <summary>For CannotGetCounters. Null for all kinds.</summary>
        public string CounterType { get; internal set; }

        /// <summary>For Damage: whom it is dealt to, or who controls the permanent it is dealt to.</summary>
        public Side Harmed { get; internal set; }
        public bool OnlyToPlayers { get; internal set; }
        public bool OnlyToPermanents { get; internal set; }

        /// <summary>For Damage: which permanents it is dealt to. Null for all.</summary>
        public CardFilter HarmedCards { get; internal set; }

        /// <summary>For Damage: "you and creatures you control", so the player as well as those cards.</summary>
        public bool IncludesPlayer { get; internal set; }

        /// <summary>For Damage: only what would be dealt to one of these. A permanent that has left and come back is another one.</summary>
        internal System.Collections.Generic.IReadOnlyList<(GameTarget Target, int ZoneChanges)> HarmedOnly { get; private set; }

        /// <summary>For Prevents: the damage is replaced and not prevented, so damage that can't be prevented is too.</summary>
        internal bool IsReplacement { get; set; }

        /// <summary>For AttackTax: only attacks on planeswalkers.</summary>
        internal bool OnlyToPlaneswalkers { get; set; }

        /// <summary>For Damage: only this player and the permanents they control.</summary>
        internal int? HarmedSideOf { get; set; }

        /// <summary>For Damage: only what would be dealt to these players and permanents, as long as they stay there.</summary>
        internal void HarmOnly(GameState state, System.Collections.Generic.IEnumerable<GameTarget> targets) =>
            HarmedOnly = targets.Select(t => (t, t.CardId is int id ? state.GetCard(id).ZoneChangeCount : 0)).ToList();

        /// <summary>For an effect that creates the same rule each time, with a shield of its own.</summary>
        internal RuleChange Copy() => (RuleChange)MemberwiseClone();

        // For ExtraMana. The times are for what the permanent itself produces.
        public System.Collections.Generic.IReadOnlyList<ManaType> AddsMana { get; internal set; }

        /// <summary>For "one mana of any type that land produced".</summary>
        public bool AddsSameMana { get; internal set; }

        /// <summary>For "one mana of any color". The player is asked for it after the rest.</summary>
        public bool AddsAnyColor { get; internal set; }

        /// <summary>For "one mana of the chosen color".</summary>
        public bool AddsChosenColor { get; internal set; }

        /// <summary>For "whenever ... causes you to add one or more mana of the chosen color".</summary>
        public bool OnlyForChosenColor { get; internal set; }

        /// <summary>For "taps a permanent for {C}".</summary>
        public ManaType? OnlyFor { get; internal set; }

        /// <summary>For "whenever a land's ability causes you to add ...": also when {T} is not in the cost of that ability.</summary>
        internal bool CountsUntapped { get; set; }

        /// <summary>
        /// The damage to that player, for "that player adds one mana of any type that land produced, and ~ deals 1 damage to the player". It is
        /// a part of the mana ability, so nobody can respond to it (605.4a).
        /// </summary>
        internal int DamageWithMana { get; set; }

        /// <summary>For "Then that land deals 1 damage to that player": the land deals it, and not this card.</summary>
        internal bool IsDamageOfTapped { get; set; }

        internal static bool IsAbout(Side side, int controllerId, int playerId) => side == Side.Any || (controllerId == playerId) == (side == Side.You);
    }

    /// <summary>A static ability that applies now: from a permanent, an emblem, or a spell that has resolved.</summary>
    internal readonly struct ActiveStatic
    {
        public ActiveStatic(CardInstance source, StaticAbility ability, int controllerId)
        {
            Source = source;
            Ability = ability;
            ControllerId = controllerId;
        }

        public CardInstance Source { get; }
        public StaticAbility Ability { get; }
        public int ControllerId { get; }

        public void Deconstruct(out CardInstance source, out StaticAbility ability) => (source, ability) = (Source, Ability);

        public bool IsAbout(PlayerState player) => !(Ability.Rule.CanBeIgnored && Source.WasUsedThisTurn(RuleChange.IgnoreKey(player.PlayerId))) && Ability.Rule.OnlyPlayersWho?.Invoke(Source.Game, player.PlayerId) != false && (!Ability.Rule.OnlyWhoAttackedYou || HasAttacked(player.PlayerId)) && IsAboutAnyway(player);

        private bool HasAttacked(int playerId)
        {
            var you = ControllerId;
            return Source.Game.History.Any(e => e.Type == TriggerType.Attacks && e.Snapshot?.ControllerId == playerId && e.DoneTo == you);
        }

        private bool IsAboutAnyway(PlayerState player) => Ability.Rule.OnlyPlayerIds != null ? Ability.Rule.OnlyPlayerIds.Contains(player.PlayerId) : Ability.Rule.IsOnlyForEnchanted ? Source.AttachedToPlayerId == player.PlayerId : RuleChange.IsAbout(Ability.Rule.Player, ControllerId, player.PlayerId);

        public bool Fits(CardFilter cards, CardInstance card) => cards == null || cards.Matches(card, new EffectContext(card.Game, Source, ControllerId));
    }
}

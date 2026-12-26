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
    /// Carries out what instants, sorceries and abilities do. <see cref="CardEffectResolver"/> does this for all
    /// cards the engine knows; pass another implementation to <see cref="GameEngine"/> to replace it.
    /// </summary>
    public interface IEffectResolver
    {
        /// <summary>
        /// Called while a spell or ability resolves. A spell is still on the stack at this point; it goes to
        /// its owner's graveyard afterwards, unless the effect has moved it elsewhere.
        /// </summary>
        /// <returns>
        /// Questions for the players. The engine asks each one before it requests the next, so an iterator can
        /// read the answer right after "yield return".
        /// </returns>
        IEnumerable<ChoiceRequest> Resolve(StackItem item, IGameEffects game);
    }

    /// <summary>How much damage was really dealt. Known when nobody has to decide anything about it any more, see <see cref="GameState.IsMoveOpen"/>.</summary>
    public sealed class DealtDamage
    {
        /// <summary>To everybody together, after everything that adds to damage or prevents it.</summary>
        public int Total { get; internal set; }
    }

    /// <summary>
    /// The changes an effect can make. State-based actions are checked after the whole effect is done, and
    /// abilities that trigger wait until then as well.
    /// </summary>
    public interface IGameEffects
    {
        /// <summary>Called for every card that an effect puts onto the battlefield, before anything looks at it there. Null most of the time.</summary>
        Action<CardInstance> AsItEnters { get; set; }

        /// <summary>For "return it to the battlefield with a +1/+1 counter on it": with which counters a card enters that an effect puts there now (122.6a). Null most of the time.</summary>
        Func<CardInstance, IEnumerable<(string Type, int Amount)>> CountersForEntering { get; set; }

        /// <summary>For "If a land enters this way, it enters tapped": whether a card that an effect puts there now is tapped. Null most of the time.</summary>
        Func<CardInstance, bool> EntersTapped { get; set; }

        /// <summary>While something enters that "has no abilities": they do not change how it enters (614.12). False most of the time.</summary>
        bool IsEnteringWithoutAbilities { get; set; }

        /// <summary>For "It's an Aura enchantment with enchant creature you control": what the card that enters now can enchant. Null most of the time.</summary>
        TargetSpec EntersEnchanting { get; set; }

        /// <summary>For "put them onto the battlefield attached to that creature": what the Aura or Equipment that enters now is attached to, if anything. Null most of the time.</summary>
        Func<CardInstance, CardInstance> EntersAttachedTo { get; set; }

        GameState State { get; }

        DealtDamage DealDamage(int sourceCardId, GameTarget target, int amount);

        /// <summary>Deals this much to each of them at the same time.</summary>
        DealtDamage DealDamage(int sourceCardId, IReadOnlyList<GameTarget> targets, int amount);

        /// <summary>Deals a different amount to each of them at the same time.</summary>
        DealtDamage DealDamage(int sourceCardId, IReadOnlyList<(GameTarget Target, int Amount)> hits);

        /// <summary>Several sources deal damage at the same time.</summary>
        DealtDamage DealDamage(IReadOnlyList<(int SourceCardId, GameTarget Target, int Amount)> hits);
        void ChangeLife(int playerId, int change);

        /// <summary>For life that a player pays while something resolves. Whoever pays it is asked before, and has to be able to.</summary>
        void PayLife(int playerId, int life);

        /// <summary>The draws themselves. Effects use <see cref="Draws.Take(EffectContext, int, int)"/>, which knows what may happen instead of them.</summary>
        void DrawCards(int playerId, int count);

        /// <summary>How many cards a player draws who should draw this many, for "if you would draw one or more cards, you draw that many cards plus one instead".</summary>
        int CountDraws(int playerId, int count);
        bool IsFirstDrawInDrawStep(int playerId);

        /// <summary>Discards cards without a question, as a cost does. What an effect says uses <see cref="DiscardByEffect"/>.</summary>
        void Discard(int playerId, IReadOnlyList<int> cardIds);

        /// <summary>Discards cards because an effect says so. May ask whether they go on top of the library, for Library of Leng.</summary>
        IEnumerable<ChoiceRequest> DiscardByEffect(int playerId, IReadOnlyList<int> cardIds);
        void AddMana(int playerId, ManaType[] mana, bool isKept = false, ManaRestriction restriction = null);

        /// <summary>A negative amount removes counters.</summary>
        /// <param name="byPlayerId">Who puts them there, when that is not the player whose spell or ability resolves.</param>
        void AddCounters(int cardId, string counterType, int amount, int? byPlayerId = null);

        /// <summary>
        /// Everything that <paramref name="put"/> puts on a permanent or a player is put there at the same time, also counters of several kinds. So "whenever
        /// you put one or more counters on a permanent" triggers once for each permanent.
        /// </summary>
        void PutTogether(Action put);

        /// <summary>
        /// Moves counters from one permanent to another, and says how many. When one of the two parts is not possible, such as for a permanent that
        /// cannot have counters, nothing happens (122.5).
        /// </summary>
        int MoveCounters(int fromId, int toId, string counterType, int count = 1);

        /// <summary>Moves counters between several permanents at once. What comes to one of them from everywhere is put there together.</summary>
        int MoveCounters(IReadOnlyList<(int FromId, int ToId, string CounterType, int Count)> moves);

        /// <summary>False while something says that it cannot get counters of this kind.</summary>
        bool CanGetCounters(int cardId, string counterType);
        void AddPoison(int playerId, int amount);

        /// <summary>Energy, experience and the like.</summary>
        void AddPlayerCounters(int playerId, string type, int amount);
        void BecomeMonarch(int playerId);
        void TakeInitiative(int playerId);

        /// <summary>Puts the player into a room, numbered from 1, of the dungeon they are in, or else of this new one.</summary>
        void EnterRoom(int playerId, string dungeon, int number);
        void CompleteDungeon(int playerId);
        void LoseRadCounters(int playerId, int amount);

        /// <summary>One more ability for the Ring, before the player chooses who carries it.</summary>
        void ImproveRing(int playerId);
        void ChooseRingBearer(int playerId, int? cardId);
        void IncreaseSpeed(int playerId);

        /// <summary>Mana that lasts until the end of combat.</summary>
        void AddCombatMana(int playerId, ManaType type, int count);

        /// <summary>How many cards a player really mills when they would mill this many.</summary>
        int FindMillCount(int playerId, int count);

        /// <summary>How many cards a player really looks at for scry, after what changes the number.</summary>
        int FindScryCount(int playerId, int count);

        /// <summary>Puts cards from the top of one or more libraries into the graveyards, as milling. All of them go at the same time.</summary>
        void Mill(IReadOnlyList<int> cardIds);

        /// <summary>
        /// Moves a card to one of its owner's zones. A commander headed for a hand or library stays where it is
        /// until its owner has decided whether it goes to the command zone instead.
        /// </summary>
        void MoveCard(int cardId, ZoneType destination, bool toLibraryBottom = false);

        /// <summary>
        /// Moves several cards at the same time, so that their abilities see each other leave. Owners are asked how cards lie that go to the same
        /// place of a library together, unless the order is settled already (<paramref name="isInOrder"/>), such as at random.
        /// </summary>
        void MoveCards(IReadOnlyList<int> cardIds, ZoneType destination, bool toLibraryBottom = false, bool isInOrder = false);

        /// <summary>The same for cards of which some go on top of their owners' libraries, and others on the bottom.</summary>
        void PutIntoLibraries(IReadOnlyList<int> onTop, IReadOnlyList<int> onBottom);

        /// <summary>A card that was not cast for its madness cost goes to the graveyard. Effects still find it there as the card that was discarded (400.7k).</summary>
        void DeclineMadness(int cardId);

        /// <summary>Puts a card into its owner's library with this many cards on top of it: two for "third from the top". With fewer cards there, it is the last one (401.7).</summary>
        void PutBeneath(int cardId, int cardsAbove);

        /// <summary>May have to ask something, for example whether to pay life for a land that enters tapped.</summary>
        IEnumerable<ChoiceRequest> PutOntoBattlefield(int cardId, int controllerId, bool isTapped, int faceIndex = 0);

        /// <summary>Whether a card would enter if this player put it onto the battlefield: an Aura needs something that it can enchant, and other cards nothing (303.4g).</summary>
        bool HasSomethingToEnchant(int cardId, int controllerId);

        /// <summary>The same for cards that enter at the same time, so that their abilities see each other enter.</summary>
        IEnumerable<ChoiceRequest> PutOntoBattlefieldTogether(IReadOnlyList<int> cardIds, Func<CardInstance, int> findController, bool isTapped);

        /// <summary>Exiles two permanents and puts them onto the battlefield as one, if they are the two cards of a pair (701.42).</summary>
        IEnumerable<ChoiceRequest> Meld(int cardId, int partnerId, int controllerId, bool isTapped);

        /// <summary>Manifests or cloaks a card: it enters face down, whatever kind of card it is.</summary>
        IEnumerable<ChoiceRequest> PutFaceDown(int cardId, int controllerId, bool isCloaked, bool isTapped = false);

        /// <summary>The same for several cards that enter at the same moment.</summary>
        /// <param name="cards">What enters, and who gets it.</param>
        /// <param name="isCloaked">Whether they have ward {2}.</param>
        /// <param name="faceIndex">What the effect says that they are, or null when they are manifested or cloaked. See <see cref="PutFaceDownAs"/>.</param>
        IEnumerable<ChoiceRequest> PutFaceDownTogether(IReadOnlyList<(int CardId, int ControllerId)> cards, bool isCloaked, int? faceIndex = null);

        /// <summary>Puts a card onto the battlefield face down as what the effect says that it is, such as a Forest land or a 2/2 Cyberman artifact creature.</summary>
        /// <param name="cardId">The card.</param>
        /// <param name="controllerId">Who controls it then.</param>
        /// <param name="faceIndex">One of <see cref="SpecialFace"/>.</param>
        /// <param name="isTapped">Whether it enters tapped.</param>
        IEnumerable<ChoiceRequest> PutFaceDownAs(int cardId, int controllerId, int faceIndex, bool isTapped = false);

        /// <summary>Nothing happens to a permanent that is face up already. Instants and sorceries stay face down.</summary>
        IEnumerable<ChoiceRequest> TurnFaceUp(int cardId, int x = 0, bool withCounter = false);
        void TurnFaceDown(int cardId, int faceIndex = SpecialFace.FaceDown);

        /// <summary>For what a permanent does by itself as something happens to it: it is done before anything else, and nobody can respond to it.</summary>
        void DoAsItHappens(CardInstance card, Effect does);

        /// <summary>
        /// Does something in the middle of something else, where nobody can be asked anything, such as what happens for prevented damage. From the
        /// first question on it waits, and goes on before anything else.
        /// </summary>
        void DoAtOnce(int playerId, IEnumerable<ChoiceRequest> what);

        /// <summary>Does what still waits, between two parts of an effect.</summary>
        IEnumerable<ChoiceRequest> DoWhatHappened();

        void Destroy(IReadOnlyList<int> cardIds, bool canRegenerate = true);

        /// <param name="cardIds">What is sacrificed, if that is possible.</param>
        /// <param name="isByEffect">False when it is not the spell or ability that resolves that asks for it, but an ability of a permanent that enters.</param>
        void Sacrifice(IReadOnlyList<int> cardIds, bool isByEffect = true);
        void CounterSpell(int cardId);
        void CounterStackItem(int stackItemId);

        /// <summary>
        /// Creates tokens in a moment when nobody can be asked anything, such as when they come along with something that is replaced. When the player
        /// may have others instead, they are created right after that. Effects use the other one.
        /// </summary>
        /// <returns>What has been created already.</returns>
        IReadOnlyList<int> CreateTokens(int playerId, CardDefinition token, int count, bool isTapped);

        /// <summary>Creates tokens of one or more kinds, also for several players. All of them enter at the same moment.</summary>
        /// <param name="tokens">Who creates what.</param>
        /// <param name="created">Gets the new tokens, which may be others than those.</param>
        /// <param name="counters">How many +1/+1 counters each of them enters with.</param>
        IEnumerable<ChoiceRequest> CreateTokens(IReadOnlyList<(int PlayerId, TokenKind Kind)> tokens, List<int> created, int counters = 0);

        /// <summary>Creates tokens that are copies of permanents. They enter together, but may have to ask something.</summary>
        /// <param name="playerId">Who gets them.</param>
        /// <param name="originals">What to copy.</param>
        /// <param name="count">How many of each.</param>
        /// <param name="isTapped">Whether they enter tapped.</param>
        /// <param name="changes">What is different about the copies, or null.</param>
        /// <param name="created">Gets the new tokens.</param>
        IEnumerable<ChoiceRequest> CreateTokenCopies(int playerId, IReadOnlyList<CardSnapshot> originals, int count, bool isTapped, CopyChanges changes, List<int> created);

        /// <summary>The same for several players. The tokens of all of them enter at the same moment.</summary>
        IEnumerable<ChoiceRequest> CreateTokenCopies(IReadOnlyList<PlayerState> players, IReadOnlyList<CardSnapshot> originals, int count, bool isTapped, CopyChanges changes, List<int> created);

        /// <summary>Remembers which cards an ability of a permanent has exiled, and whether they come back when it leaves.</summary>
        /// <param name="isOver">For "until an opponent becomes the monarch": looked at again and again, and the cards return as soon as it is true.</param>
        /// <param name="isForController">For hideaway: whoever controls the permanent, now or later, may look at the cards.</param>
        void LinkExiledCards(StackItem ability, IReadOnlyList<int> cardIds, bool isUntilSourceLeaves, Func<GameState, bool> isOver = null, bool isForController = false);

        /// <summary>Returns what was exiled until something left the battlefield that has left it by now, which happens in the middle of an effect, too (610.3).</summary>
        IEnumerable<ChoiceRequest> ReturnExiledCards();

        /// <summary>Puts cards that are already on top of a library into this order, without moving them between zones.</summary>
        void ArrangeLibraryTop(int playerId, IReadOnlyList<int> cardIds);
        /// <param name="byPlayerId">Who taps it, when that is not the player whose spell or ability resolves.</param>
        void SetTapped(int cardId, bool isTapped, int? byPlayerId = null);
        void Attach(int cardId, int toCardId);
        /// <summary>For an Aura that moves to a player, also from another one.</summary>
        void AttachToPlayer(int cardId, int playerId);
        void Unattach(int cardId);

        /// <summary>Moves a spell somewhere else without countering it, so that it does not resolve.</summary>
        void TakeFromStack(int cardId, ZoneType destination);
        void AddContinuousEffect(ContinuousEffect effect);

        /// <param name="playerId">Whose turn it will be.</param>
        /// <param name="asItBegins">What is said about "that turn". It is forgotten when the turn is skipped.</param>
        void AddExtraTurn(int playerId, Action<ExtraTurn> asItBegins = null);

        /// <summary>For "you control target player during that player's next turn".</summary>
        void ControlNextTurn(int playerId, TurnControl control);

        /// <summary>For "skip your next turn", or a step or phase when it is not null.</summary>
        void SkipNext(int playerId, TurnStep? step, int count);

        /// <summary>Exiles everything on the stack and goes on with the cleanup step.</summary>
        void EndTurn();

        /// <summary>"Lose all unspent mana."</summary>
        void EmptyMana(int playerId);

        /// <summary>"End the combat phase." The turn goes on with the phase after it.</summary>
        void EndCombat();

        /// <summary>Changes the rules of the game for a while, as in "Your opponents can't cast spells this turn."</summary>
        void AddRule(CardInstance source, int controllerId, StaticAbility ability, Duration duration);

        /// <summary>For "you may play that card this turn".</summary>
        void AllowPlaying(PlayPermission permission);

        /// <summary>Puts phases after the current one.</summary>
        void AddExtraPhases(params TurnStep[] phases);

        /// <summary>For "there is an additional end step after this step".</summary>
        void AddEndStep();

        /// <summary>Upkeep steps after the current step, or else after the current phase.</summary>
        void AddUpkeepSteps(int count, bool isAfterThisStep);

        /// <summary>The permanent stays tapped in its controller's next untap step.</summary>
        void SkipNextUntap(int cardId);

        /// <summary>The permanent does not untap in the next untap step of the player who exerts it (701.43).</summary>
        void Exert(int cardId, int playerId);

        /// <summary>For "creatures target player controls don't untap during that player's next untap step", whichever they are by then.</summary>
        void SkipNextUntap(int playerId, Func<CardInstance, bool> which);

        /// <summary>For "You have no maximum hand size for the rest of the game."</summary>
        void RemoveMaximumHandSize(int playerId);
        /// <param name="playerId">Who gets it.</param>
        /// <param name="emblem">What is written on it.</param>
        /// <param name="onlyThisTurn">For an ability that is no emblem, and ends with the turn.</param>
        /// <param name="of">For "cards exiled with ~" on the emblem of a planeswalker: that one. Null when it makes no difference.</param>
        void CreateEmblem(int playerId, CardDefinition emblem, bool onlyThisTurn = false, CardInstance of = null);

        /// <summary>Which sides of a card a player could cast now, in the middle of an effect. None when it cannot be cast.</summary>
        /// <param name="playerId">Who would cast it.</param>
        /// <param name="cardId">The card, in any zone.</param>
        /// <param name="permission">How it can be cast, for example without paying its mana cost.</param>
        /// <param name="spells">What the spell has to be, or null for any.</param>
        IReadOnlyList<int> FindSidesToCast(int playerId, int cardId, PlayPermission permission, CardFilter spells);

        /// <summary>Casts a card in the middle of an effect. The player can still decide against it.</summary>
        IEnumerable<ChoiceRequest> Cast(int playerId, int cardId, PlayPermission permission, CardFilter spells, Outcome outcome);

        /// <summary>
        /// Asks whether a player plays a card as a land in the middle of an effect. That counts as the land for the turn, so nobody is asked when they
        /// could not play one now.
        /// </summary>
        /// <param name="asker">The card that allows it.</param>
        /// <param name="outcome">Says whether it was played.</param>
        IEnumerable<ChoiceRequest> OfferLand(int playerId, int cardId, string asker, Outcome outcome);
        void RemoveFromCombat(int cardId);

        /// <summary>Exiles cards face down.</summary>
        void ExileFaceDown(IReadOnlyList<int> cardIds, int? knownTo = null);

        /// <summary>Ends this game and begins a new one with the same cards.</summary>
        /// <param name="playerId">Who goes first, and who gets the cards that stay in exile.</param>
        /// <param name="staysInExile">These come onto the battlefield before the first turn.</param>
        void RestartGame(int playerId, IReadOnlyList<int> staysInExile);

        /// <summary>For "Level 2" on a Class.</summary>
        void SetClassLevel(int cardId, int level);

        /// <summary>Puts a copy of a spell or ability on the stack.</summary>
        /// <param name="original">What to copy.</param>
        /// <param name="controllerId">Who gets the copy.</param>
        /// <param name="mayChooseTargets">For "You may choose new targets for the copy."</param>
        /// <param name="changes">What is different about the copy, or null.</param>
        /// <param name="onlyTarget">
        /// For a copy that is made for one player or object: all of its targets become this one. When that is not legal for each of them,
        /// there is no copy (707.10d, 707.10e).
        /// </param>
        IEnumerable<ChoiceRequest> CopyStackItem(StackItem original, int controllerId, bool mayChooseTargets, CopyChanges changes = null, GameTarget? onlyTarget = null);

        /// <summary>Whether a player or object is legal for each target that a spell or ability has.</summary>
        /// <param name="item">The spell or ability.</param>
        /// <param name="controllerId">Who would control it, or a copy of it.</param>
        /// <param name="target">What it would be about.</param>
        bool CouldOnlyTarget(StackItem item, int controllerId, GameTarget target);

        /// <summary>For "You may choose new targets for target spell."</summary>
        IEnumerable<ChoiceRequest> ChooseNewTargets(StackItem item, int playerId, bool mustChange = false);

        /// <summary>Gives a spell or ability with a single target another one, if that is legal.</summary>
        void ChangeTarget(StackItem item, GameTarget target);

        /// <summary>For "reselect the targets at random": each target becomes a legal one. It only stays when there is none.</summary>
        /// <param name="item">The spell.</param>
        /// <param name="mayBe">What else the new targets have to be.</param>
        void ReselectTargets(StackItem item, Func<GameTarget, bool> mayBe);

        /// <summary>For "gain control of target spell". It lasts until somebody else gains control of it.</summary>
        void GiveSpell(StackItem item, int playerId);

        /// <summary>Sets up an ability that triggers later.</summary>
        void AddDelayedTrigger(DelayedTrigger trigger);

        /// <summary>Puts a creature into the current combat as an attacker, which does not count as declaring it.</summary>
        /// <summary>For "when you do": puts an ability on the stack the next time that somebody would get priority.</summary>
        void AddReflexiveTrigger(DelayedTrigger trigger, TriggerEvent happened);

        /// <summary>Permanents and what is attached to them stop existing until their controller's next untap step.</summary>
        void PhaseOut(IReadOnlyList<int> cardIds, CardInstance until = null, bool returnsTapped = false);

        /// <summary>Makes a permanent a copy, without it leaving the battlefield.</summary>
        void BecomeCopy(int cardId, CardCharacteristics face, Duration lasts = Duration.Permanent, int playerId = 0, Func<bool> isOver = null);

        /// <summary>Counters a spell and exiles it instead of putting it into a graveyard.</summary>
        void CounterAndExile(int cardId);
        void CounterInto(int cardId, ZoneType zone);

        /// <summary>For "whenever an opponent searches their library".</summary>
        void ReportSearch(int playerId, int? libraryOwnerId = null);

        /// <summary>For things that only abilities take notice of, such as scrying.</summary>
        void Report(TriggerEvent happened);

        void PutIntoAttack(int cardId, GameTarget target);

        /// <summary>Lets an attacking creature attack somebody else, which does not count as attacking again.</summary>
        void RedirectAttack(int cardId, GameTarget target);

        /// <summary>For tokens "that are blocking that creature". Nothing happens unless it attacks the token's controller (506.3e).</summary>
        void PutIntoBlock(int cardId, int attackerId);

        /// <summary>An effect has a creature that is on the battlefield already block these attackers, which counts as blocking (509.3a, 509.3b).</summary>
        void LetBlock(int cardId, IReadOnlyList<int> attackerIds);

        /// <summary>The creature goes on being a blocking creature, but it does not block this attacker any more. That one stays blocked.</summary>
        void StopBlocking(int cardId, int attackerId);

        /// <summary>These attackers become blocked although no creature blocks them, together with the rest of their bands (702.22i).</summary>
        void BecomeBlocked(IReadOnlyList<int> attackerIds);

        /// <summary>These attackers count as unblocked again.</summary>
        void BecomeUnblocked(IReadOnlyList<int> attackerIds);

        /// <summary>The card will be attacking when it enters, before anything triggers. Null for no card any more.</summary>
        void LetEnterAttacking(int? cardId, GameTarget target);
        void LoseGame(int playerId, string reason);
        void WinGame(int playerId, string reason);
        void Shuffle(int playerId);
        void Transform(int cardId);

        /// <summary>False when it has only one side, has turned over since the ability went on the stack, or something keeps it from turning over.</summary>
        bool CanTransform(int cardId);

        /// <summary>For flip cards. It cannot be undone.</summary>
        void Flip(int cardId);

        /// <summary>For "becomes prepared": its controller may cast a copy of its spell. Nothing happens when it has no such spell.</summary>
        void SetPrepared(int cardId, bool isPrepared);

        /// <summary>For paradigm: puts a copy of a card into exile, from where it can be cast. It is gone soon if nobody does.</summary>
        CardInstance CopyCard(int cardId, int playerId, ZoneType zone = ZoneType.Exile);

        /// <summary>A copy of a card that nobody has. It is outside the game until it is cast (707.13).</summary>
        CardInstance CopyCardByName(CardDefinition card, int playerId);

        /// <summary>Unlocks one half of a Room. Nothing happens when it is unlocked already.</summary>
        void UnlockDoor(int cardId, int half);

        /// <summary>Locks one half of a Room. Nothing happens when it is locked already.</summary>
        void LockDoor(int cardId, int half);

        /// <summary>Puts the counters on it and makes it monstrous, unless it is already.</summary>
        void BecomeMonstrous(int cardId, int counters);
        void Saddle(int cardId, IReadOnlyList<(int CardId, int ZoneChanges)> by);

        /// <summary>Makes it day or night. Permanents with daybound and nightbound turn over.</summary>
        void SetNight(bool isNight);

        /// <summary>
        /// Lets a player decide whether to pay a cost, and tap permanents for mana to do so. It does not ask when
        /// the player cannot pay anyway.
        /// </summary>
        IEnumerable<ChoiceRequest> Pay(int playerId, Cost cost, string question, CardInstance source, Outcome outcome);

        /// <summary>The same with several costs, of which the player pays one or none.</summary>
        /// <param name="playerId">Who pays.</param>
        /// <param name="ways">The costs with their names.</param>
        /// <param name="note">What is added to the question, such as how often it is asked. It can be empty.</param>
        /// <param name="refusal">What it says for a player to pay none of them, if there are several.</param>
        /// <param name="source">What asks for it.</param>
        /// <param name="outcome">Whether it was paid.</param>
        IEnumerable<ChoiceRequest> Pay(int playerId, IReadOnlyList<(string Text, Cost Cost)> ways, string note, string refusal, CardInstance source, Outcome outcome);

        /// <summary>Pays at the same moment what several players have chosen. See <see cref="Outcome.IsHeld"/>.</summary>
        void PayTogether(IReadOnlyCollection<Outcome> payments);

        /// <summary>Whether <see cref="Pay"/> would ask the player, because the cost looks payable.</summary>
        bool CouldPay(int playerId, Cost cost, CardInstance source);

        /// <summary>Adds a line to the game log.</summary>
        void Write(string text);

        /// <summary>Tells everybody about something that the table shows, with a line in the log.</summary>
        void Show(GameEvent happened, string text);

        /// <summary>
        /// A player looks at these cards, which are hidden from others. The next question to that player shows them. When there is nothing to ask,
        /// they are shown at the end of the spell or ability.
        /// </summary>
        void LookAt(int playerId, IEnumerable<CardInstance> cards);
    }

    /// <summary>Lets every spell and ability resolve without doing anything. Useful for tests of the basic rules.</summary>
    public sealed class NoEffectResolver : IEffectResolver
    {
        public IEnumerable<ChoiceRequest> Resolve(StackItem item, IGameEffects game) => Enumerable.Empty<ChoiceRequest>();
    }
}

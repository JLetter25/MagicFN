# Which rules the engine follows

This file compares the rules engine (`Assets/Scripts/Core`) with the official
[Comprehensive Rules](https://magic.wizards.com/en/rules), in the version that took effect on November 6, 2026. It is
about rules. Which cards work is a different question: see "Honest coverage" in `CLAUDE.md`.

| Status | Meaning |
| --- | --- |
| Tested | The engine follows the rule, and the tests named here check it. |
| Partly | Some of it works. The text says what does not. |
| Missing | Not built. Cards that need it are reported as Partial or Unimplemented. |
| Left out | Not wanted in this game. |

The expected results in the `Rules...Tests` come from the official rules and rulings, not from what the engine did.
`RulesRecordTests` fails if a test that is named here does not exist, or if one of the `Rules...Tests` is not named here.
Rules that are not listed have no effect on this game, such as those about the look of a card.

## Match settings

Everything here is about the official rules, which every game has unless the players change the match settings: starting life
(903.7), mulligans (103.5), poison (704.5c), commander damage (903.10a) and banned cards. `MatchRulesTests` checks what the changes do.

## Known differences

These situations can come up with cards that count as Full, and the engine then does not do exactly what the rules say:

- Face-down cards are only shown to everybody when they leave the battlefield, and not when their owner loses or the game ends.
- **Naming a card** (201.4): you choose from the cards that lie open and those of your own deck, not from all cards that exist. The names in
  other decks would tell you what is in them.
- **Mana for X counters or X tapped tokens** (Molten Slagheap, Hazel of the Rootbloom) is made without the stack, but only while you have priority and not
  in the middle of paying a cost. Automatic payment does not use it.
- Cards that go to the bottom of a library "in any order" are put there at random, because the order rarely matters.
- **Order of replacement effects** (616.1): the affected player is only asked about draws. For damage the engine tries every order and takes the one that is best
  for whoever is dealt it. For counters and tokens it adds before it multiplies, which is almost always the better order. Tokens that are created while
  something else is replaced (Kalitas, Inkshield) come without the question of Jinnie Fay or Esix whether they shall be others.
- **Exert and enlist** (701.43, 702.154): you are asked when the attack trigger resolves (Glorybringer, Combat Celebrant), and not while you declare the attackers.
- **Mana of exhaust abilities** (605.1a, 702.177): such an ability that makes mana uses the stack, so it cannot be used while you pay a cost.
- **Copies of double-faced cards** (707.8a): a token that is a copy with an exception, such as "except it's 1/1", cannot transform.
- **Copies of Rooms** (709.5b): a copy of a Room with both doors unlocked, and a card that enters as a copy of a Room, has the text of the doors that are
  unlocked on the original. It should have none until its controller unlocks them.
- **The legend rule** (704.5j) is asked after all other state-based actions of the same check, not together with them.
- **Trample over a single blocker** (702.19b): the blocker always gets just lethal damage. You cannot give it more.
- **Scry and surveil** (701.22, 701.25): you choose the order of the cards that stay on top, but not of those that go to the bottom.
- **Hideaway** (702.75): you see the card when you hide it. After that the table does not show it to you again.
- **Mutate** (731.3a): when a merged creature goes to a graveyard or library, you are not asked for the order of its cards.
- **Very large boards** end the game as a draw, at 2,000 permanents or 2,000 triggers in one turn. This is the loop guard,
  and not a rule. Token decks with cards such as Krenko, Mob Boss can get there.

## 1. Game concepts

| Rule | What | Status | Tests |
| --- | --- | --- | --- |
| 101.2 | "Can't" beats "can" | Tested | `StapleCardTests.WrathOfGodSparesOnlyTheIndestructible`, `RulesSpellTests.ASpellThatCannotBeCounteredStillResolves` |
| 101.4, 608.2e | Several players choose in turn order, then act together | Tested | `RulesInteractionTests.EverybodyChoosesBeforeAnybodyDiscards`, `RulesSpellTests.SacrificesOfAllPlayersHappenTogether`, `RulingTests8201To9300.EverybodyDecidesAboutTheTormentBeforeAnythingHappens`, `RulingTests8201To9300.SacrificedCreaturesOfSeveralPlayersSeeEachOther` |
| 103.4c, 103.5 | 40 life, seven cards | Tested | `RulesPlayerTests.EverybodyStartsWithFortyLifeAndSevenCards` |
| 103.5, 103.5c | London mulligan. The first one is free with three or more players | Tested | `RulesPlayerTests.TheFirstMulliganIsOnlyFreeWithMoreThanTwoPlayers`, `FullGameTests.TheFirstMulliganIsFreeAndLaterOnesCostACardEach`, `FullGameTests.MulligansEndWhenNoCardsWouldBeLeft` |
| 103.6 | Actions from the opening hand (Leylines, and cards that you reveal) | Tested | `RealEffectTests.ALeylineStartsOnTheBattlefield`, `SeldomWordsTests.DevourerOfDestinyKeepsOneOfFourCards`, `SeldomWordsTests.ChancellorOfTheAnnexTaxesTheFirstSpellOfAnOpponent` |
| 103.8 | The first draw is only skipped with two players | Tested | `TurnAndPriorityTests.OnlyTwoPlayerGamesSkipTheFirstDraw` |
| 104.2a | The last player in the game wins at once | Tested | `TurnAndPriorityTests.TheLastPlayerStandingWins`, `RulesPlayerTests.TheLastPlayerWinsAtOnceEvenWithSpellsOnTheStack` |
| 104.2b, 104.3e | "You win the game", "You lose the game" | Tested | `RealEffectTests.ThassasOracleNeedsEnoughDevotion`, `RealEffectTests.ApproachOfTheSecondSunWinsTheSecondTime`, `DelayedTriggerTests.PactOfNegationIsPaidInTheNextUpkeepOrTheGameIsLost` |
| 104.3a | Conceding at any time | Tested | `TurnAndPriorityTests.ConcedingSkipsThePlayerInPriorityAndTurnOrder`, `TurnAndPriorityTests.WhenTheLastPlayerToPassConcedesTheStepStillEnds` |
| 104.4a | Players who lose together draw | Tested | `StateBasedActionTests.PlayersWhoLoseTogetherDrawTheGame` |
| 104.4b | An endless loop that nobody can stop is a draw | Tested, by the loop guard | `LoopGuardTests.ATriggerThatSetsItselfOffForeverEndsTheGame` |
| 106, 106.4 | Mana, and that it is lost when a step ends | Tested | `TurnAndPriorityTests.UnspentManaIsLostWhenTheStepEnds`, `StackAndManaTests.CostsArePaidWithTheRightMana`, `CostTests.RestrictedManaOnlyPaysForWhatItAllows`, `WordingFamilyTests.HorizonStoneKeepsManaAsColorless` |
| 107.1b | A negative amount counts as zero | Tested | `RulesInteractionTests.LifeOfANegativeAmountIsNotGained`, `RulesCombatTests.PowerOfZeroOrLessDealsNoDamage` |
| 107.3 | X | Tested | `CostTests.XIsChosenUpToWhatThePoolCanPay`, `CostTests.XAndTheTargetCanComeAlongWithTheAction`, `StapleGapTests.OsgirIsNotOfferedWithoutEnoughManaForAnyArtifact`, `RemainingWordsTests.OpenTheWayIsLimitedByTheNumberOfPlayers`, `MoreMiddleWordsTests.ForetellCostWithXThatDreamDevourerMakesCheaper`, `MoreMiddleWordsTests.EntreatTheAngelsChoosesXForItsMiracleCost` |
| 107.4 | Hybrid, Phyrexian and snow mana | Tested | `CostTests.PhyrexianManaCostsAColorOrTwoLife`, `CostTests.PhyrexianManaNeedsEnoughLife`, `CostTests.SnowManaComesFromSnowPermanents`, `MoreMiddleWordsTests.OmnathMakesManaOfTheColorsOfACard`, `MoreMiddleWordsTests.MorophonTakesOffHybridSymbolsByTheirBestHalf`, `MoreMiddleWordsTests.KrrikPaysLifeForTheBlackHalfOfASymbol`, `MoreMiddleWordsTests.ADefilerPaysLifeForOneSymbolOfItsColor` |
| 107.4b | {X} is generic mana, so "its mana cost reduced by {4}" also lowers it | Tested | `MoreMiddleWordsTests.MiracleWithXForAnEnchantmentThatHasItFromAminatou` |
| 107.6 | The untap symbol | Tested | `TailFamilyTests.TheUntapSymbolNeedsATappedPermanent` |
| 107.4c, 609.4b | "Mana of any type" pays for {C}, and "mana of any color" does not | Tested | `MoreMiddleWordsTests.ManaOfAnyTypePaysForColorlessSymbolsAndAnyColorDoesNot`, `MoreMiddleWordsTests.ChromaticOrreryCountsForAbilitiesAndPaymentsToo` |
| 107.14 | Energy | Tested | `RulesMechanicTests.EnergyIsKeptAndPaid` |
| 111 | Tokens | Tested | `PermanentTests.TokensHaveAllCharacteristics`, `PermanentTests.AnExiledTokenDoesNotComeBack`, `RulesInteractionTests.ATokenThatLeavesIsNoticedAndThenCeasesToExist` |
| 111.2, 111.7, 111.8 | Tokens of one instruction are created together, and a token is no card in another zone (108.2b) | Tested | `MoreMiddleWordsTests.TokensThatAreCreatedTogetherEnterTogether`, `MoreMiddleWordsTests.JinnieFayCountsEveryTokenThatWouldBeCreated`, `MoreMiddleWordsTests.ATokenIsNoCardInALibrary`, `PermanentTests.TokensCeaseToExistOutsideTheBattlefield` |
| 114 | Emblems, also with abilities that you activate | Tested | `RealEffectTests.AnEmblemKeepsWorking`, `SeldomSentencesTests.AnEmblemHasItsOwnAbility`, `SeldomSentencesTests.ObNixilisHasAnEmblemThatCostsCreatures` |
| 115 | Targets | Tested | `TriggerTests.OnlyWhatTheTextAllowsCanBeTargeted`, `RulesSpellTests.TwoTargetsHaveToBeDifferent`, `RulingTests3001To3500.UlvenwaldTrackerNeedsTwoCreatures`, `RulingTests3001To3500.AnotherIsOtherThanTheCardItselfWhenTheFirstTargetIsSomethingElse` |
| 115.5 | A spell or ability is no target for itself | Tested | `RulingTests8201To9300.RedirectTurnsACounterspellToItself` |
| 115.7 | Changing targets | Tested | `SpellCopyTests.DeflectingSwatChangesTheTarget`, `RealEffectTests.SpellskiteTakesTheSpell`, `MoreMiddleWordsTests.TwoTargetsCanChangePlaces` |
| 115.7d | A target that is kept does not become the target again | Tested | `MoreMiddleWordsTests.OnlyANewTargetBecomesATarget` |
| 116 | Special actions | Tested | `RulesSpellTests.PlayingALandDoesNotUseTheStack`, `MechanicFamilyTests.ARoomEntersWithTheDoorThatWasCastAndTheOtherOneCanBeUnlocked`, `FaceDownTests.TurningItFaceUpUsesNoStackAndTriggers`, `MoreMiddleWordsTests.SplitSecondAllowsSpecialActions`, `MoreMiddleWordsTests.SuspendingNeedsTheTimeAndTheRightToCast` |
| 116.2 | Paying to ignore an effect until the end of the turn | Tested | `SharedWordsTests.LeoninArbiterIsIgnoredOnlyByWhoeverPaidAndOnlyThisTurn` |
| 117 | Priority | Tested | `TurnAndPriorityTests.PriorityGoesAroundFromTheActivePlayerAndThenTheStepEnds`, `TurnAndPriorityTests.ActingMeansThatEveryoneHasToPassAgain`, `TurnAndPriorityTests.OnlyTheHolderOfPriorityCanAct`, `RulesSpellTests.TheActivePlayerGetsPriorityAfterEachResolution` |
| 118 | Costs | Tested | `RulesSpellTests.CostsArePaidBeforeAnyoneCanRespond`, `RulesInteractionTests.OnePermanentCannotPayTwoCosts`, `CostTests.ReductionsOnlyLowerTheGenericPart`, `SeldomSentencesTests.DargoCostsLessForEachSacrifice`, `SeldomSentencesTests.HierophantBioTitanCostsLessForCounters`, `SeldomSentencesTests.FabricationFoundryExilesArtifactsWithTotalManaValueX` |
| 118.7b, 118.7c | A cost that is reduced by colored mana it does not have costs that much less generic mana, also of commander tax and {X} | Tested | `MoreMiddleWordsTests.TheMasterTakesOffColoredManaFirst`, `MoreMiddleWordsTests.TheMasterAlsoReducesCommanderTaxAndX`, `MoreMiddleWordsTests.TwoMastersTakeOffTwoOfEachColor` |
| 118.8c | A spell that has to be cast "if able", with a cost that shows a hidden card | Tested | `SeldomSentencesTests.NobodyHasToShowAHiddenCardToCastWhatOmenMachineExiles`, `SeldomSentencesTests.OmenMachineLeavesNoWayOutUnlessItCostsSomething` |
| 119.4 | Paying life | Tested | `RulesSpellTests.LifeCanBePaidDownToZeroAndThenYouLose`, `RulesSpellTests.YouCannotPayMoreLifeThanYouHave` |
| 119.5 | A life total becomes a number | Tested | `TailFamilyTests.ALifeTotalBecomesANumber` |
| 119.7, 119.8 | "Can't gain life", "can't lose life" | Tested | `RealEffectTests.NobodyGainsLifeWhenTheyCannot`, `RealEffectTests.TeferisProtectionPhasesOutUntilTheNextTurn` |
| 119.9 | Each source that gives life triggers by itself | Tested | `RulesCombatTests.SeveralSourcesWithLifelinkGainLifeSeparately` |
| 120.3 | What damage does to players, creatures, planeswalkers and battles | Tested | `WhoActsTests.WhoeverControlsADamagingCreaturePutsTheCounters`, `CombatTests.DamageToAPlaneswalkerRemovesLoyalty`, `RulesCombatTests.InfectOnlyMattersForPlayersAndCreatures`, `PermanentTests.ABattleCanBeAttackedAndDefeated` |
| 120.3 | Damage by several sources at the same time is one loss of life | Tested | `MiddleWordsTests.ObNixilisWantsExactlyOneLife` |
| 120.4 | Damage dealt at once by one source is one event | Tested | `RulesCombatTests.DamageThatOneSourceDealsAtOnceIsOneEvent`, `RulesCombatTests.ADamageTriggerForPlayersCountsEachPlayer` |
| 121.2 | Cards are drawn one at a time, by each player in turn order | Tested | `RulesSpellTests.EachCardOfADrawIsDrawnByItself`, `RulesInteractionTests.EverybodyDrawsInTurnOrder`, `SeldomSentencesTests.ScionOfHalasterLetsYouChooseBeforeTheFirstDrawOfATurn` |
| 121.2a | What is about the number of cards comes before anything about a single draw | Tested | `DrawTests.AlmsCollectorSharesOnlyDrawsOfSeveralCards`, `DrawTests.AlmsCollectorComesBeforeDredge`, `RulingTests7001To8200.QuantumRiddlerAddsOneToTheWholeDraw` |
| 121.2b | "Can't draw more than one card each turn" | Tested | `DrawTests.NarsetDoesNotCountDrawsThatWereReplaced` |
| 121.6c | "Draw a card and reveal it" is not about cards that are drawn instead | Tested | `DrawTests.PactWeaponGetsNothingFromAReplacedDraw` |
| 121.2b, 121.3 | Who can draw only one card cannot choose to draw two | Tested | `ImpossibleChoiceTests.WhoCanDrawOnlyOneCardCannotChooseToDrawTwo` |
| 122.1b | Keyword counters | Tested | `RulesInteractionTests.AKeywordCounterWorksIfItIsNewerThanTheLossOfAbilities` |
| 122.1c | Shield counters | Tested | `RulesInteractionTests.AShieldCounterStopsOneDestruction`, `RulesInteractionTests.OneShieldCounterStopsAllDamageDealtAtTheSameTime`, `RulesInteractionTests.AShieldCounterDoesNotSaveFromZeroToughnessOrASacrifice` |
| 122.1d | Stun counters | Tested | `RulesInteractionTests.AStunCounterIsRemovedInsteadOfUntapping`, `RulesInteractionTests.AStunCounterStaysOnAnUntappedPermanent` |
| 122.1h | Finality counters | Tested | `RulesInteractionTests.ACreatureWithAFinalityCounterIsExiledAndDoesNotDie` |
| 122.1i, 729 | Rad counters | Tested | `MechanicFamilyTests.RadiationMillsAndCostsLifeForNonlandCards` |
| 122.1j | Hone counters | Tested | `RulesGapTests.HoneCountersMakeTheEquippedCreatureStronger` |
| 122.2 | Counters are gone when a permanent leaves | Tested | `RulesObjectTests.EffectsDoNotFollowAPermanentThatLeaves`, `RulingTests8201To9300.SkullbriarKeepsItsCounters` |
| 122.5 | Moving counters | Tested | `StapleGapTests.TheOzolithKeepsCountersAndGivesThemAway`, `StapleGapTests.ResourcefulDefenseMovesAsManyCountersAsYouWant` |
| 122.6 | Counters that a permanent enters with | Tested | `WhoActsTests.EverythingThatACreatureEntersWithIsCountedOnce`, `RulesObjectTests.CountersThatAPermanentEntersWithAreDoubledToo`, `RulesObjectTests.LoyaltyIsAlsoAddedAsCounters`, `CardInteractionTests.VorinclexHalvesTheCountersThatAnOpponentsPermanentEntersWith`, `CardInteractionTests.WindingConstrictorAddsOneOfEachKindAlsoForPlayers` |
| 122 | Counters that can't be put on something | Tested | `CardInteractionTests.SolemnityLetsAPersistentCreatureReturnEveryTime`, `CardInteractionTests.DarkDepthsUnderSolemnityWakesUpAtOnce`, `CardInteractionTests.SolemnityDoesNotTouchPlaneswalkers`, `CardInteractionTests.MeliraStopsPoisonAndCountersThatMakeCreaturesSmaller` |

## 2 to 4. Cards and zones

| Rule | What | Status | Tests |
| --- | --- | --- | --- |
| 201.4 | Choosing a card name | Partly: see "Known differences" | `ConditionFamilyTests.PithingNeedleStopsOneNameButNotItsMana`, `ConditionFamilyTests.NamesFromHiddenCardsOfOthersAreNotOffered`, `ConditionFamilyTests.DisruptorFluteMakesOneNameMoreExpensive`, `SeldomSentencesTests.GarthCastsFamousCards`, `MoreMiddleWordsTests.SozinTakesUpToFourOfOneNameFromThreeZones` |
| 202.3 | Mana value, also of split and double-faced cards | Tested | `RulesInteractionTests.ManaValueLooksAtBothHalvesAndAtTheFront` |
| 205.1a | An effect that says what a permanent becomes replaces its types | Tested | `RulingTests2001To2500.OkoTakesEverythingAndLaterAbilitiesStay`, `MoreMiddleWordsTests.OkoLeavesNothingOfAnArtifact`, `MoreMiddleWordsTests.SarkhanTurnsPlaneswalkersIntoDragons`, `SeldomSentencesTests.SpiderManNoMoreAndHonestWorkLeaveACitizen` |
| 205.1b | "In addition to its other types", "still a land" and "artifact creature" keep what the permanent was | Tested | `PlaytestTests.BelloMakesCreaturesDuringYourTurnOnly`, `PlaytestTests.LandsCanBeCreaturesAndStayLands`, `MoreMiddleWordsTests.KothsMountainIsStillALand` |
| 205.4e | Legendary instants and sorceries need a legendary creature or planeswalker | Tested | `RulesSpellTests.ALegendarySorceryNeedsALegendaryCreatureOrPlaneswalker` |
| 205.3j | Choosing a planeswalker type | Tested | `SeldomSentencesTests.DeificationProtectsPlaneswalkersOfTheChosenType` |
| 301.5, 702.6 | Equipment | Tested | `PermanentTests.EquipmentStaysWhenItsCreatureLeaves`, `RulesSpellTests.EquipOnlyWorksOnYourOwnCreaturesAtSorcerySpeed`, `RulesObjectTests.AnEquipmentThatBecomesACreatureComesOff`, `RareTriggerTests.AnEquipmentThatBecomesALandComesOff` |
| 301.7 | Vehicles and crew | Tested | `RealKeywordTests.ACrewedVehicleIsACreatureUntilTheEndOfTheTurn` |
| 302.6 | Summoning sickness | Tested | `RulesSpellTests.SummoningSicknessStopsTapAbilitiesButNotOthers`, `CombatTests.OnlySuitableCreaturesCanAttack` |
| 303.4 | Auras | Tested, on permanents | `PermanentTests.AnAuraEntersAttachedToItsTarget`, `PermanentTests.AnAuraWithoutItsTargetNeverEnters`, `RulesInteractionTests.AnAuraNoticesTheDeathOfItsCreature` |
| 303.4 | Auras on a card in a graveyard (Animate Dead, Necromancy) | Tested | `StapleGapTests.AnimateDeadTakesTheCreatureAlongWhenItLeaves`, `StapleGapTests.AnimateDeadCannotStayOnACreatureWithProtectionFromBlack` |
| 303.4 | Auras on players (Curses) | Tested | `MechanicFamilyTests.ACurseGivesTheAttackersOfThatPlayerSomething`, `MechanicFamilyTests.CurseOfExhaustionAllowsOneSpellEachTurn` |
| 305.2 | One land each turn, and more with effects | Tested | `TurnAndPriorityTests.OneLandPerTurnAndOnlyInYourOwnMainPhase`, `RulesSpellTests.AnExtraLandDropAddsToTheNormalOne` |
| 305.6 | Basic land types make mana | Tested | `RulesInteractionTests.ALandWithAnotherBasicTypeAlsoMakesThatMana`, `RulingTests3001To3500.MachineGodsEffigyIsAnArtifactAndNoCreature` |
| 305.7 | Lands that become another basic land type (Blood Moon) | Tested | `CardInteractionTests.BloodMoonMakesNonbasicLandsMountainsAndNothingElse`, `CardInteractionTests.SongOfTheDryadsLeavesNothingOfACreature`, `RealEffectTests.ExtraLandTypesAlsoMakeMana` |
| 306, 606 | Planeswalkers and loyalty abilities | Tested | `TriggerTests.PlaneswalkersActOncePerTurnAtSorcerySpeed`, `LastStaplesTests.TheChainVeilLetsPlaneswalkersActAgain`, `SeldomSentencesTests.NissaStewardOfElementsPutsALandOrASmallCreatureOntoTheBattlefield`, `SeldomSentencesTests.KaitoActsTwiceAfterReturningACreature`, `MoreMiddleWordsTests.CometGoesOnTwoMoreTimes` |
| 306.8, 704.5i | Damage that would remove the last loyalty counter | Tested | `SeldomSentencesTests.DeificationLeavesOneLoyaltyCounterWhileThereIsACreature` |
| 309, 701.49 | Dungeons and venturing into them | Tested. Baldur's Gate Wilderness, which no card enters, is left out | `DungeonTests.YouChooseADungeonAndThenThePath`, `DungeonTests.TheLastRoomCompletesTheDungeon`, `DungeonTests.EveryRoomOfEveryDungeonIsUnderstood` |
| 310 | Battles | Tested | `PermanentTests.ABattleCanBeAttackedAndDefeated` |
| 310.12b | A defeated Siege is cast with its other side up | Tested | `RulesGapTests.ADefeatedSiegeIsCastWithItsOtherSideUp`, `RulesGapTests.TheOtherSideOfASiegeCanBeCountered`, `RulesGapTests.ADefeatedSiegeThatIsNotCastStaysInExile`, `RulesGapTests.TheOtherSideOfASiegeCanBeASorcery` |
| 400.7 | A card that changes zones is a new object | Tested | `RulesInteractionTests.ATargetThatLeftAndCameBackIsNotTheSameObject`, `TriggerTests.ACreatureThatLeftAndCameBackIsANewTarget`, `RulesCombatTests.APlaneswalkerThatLeftAndCameBackIsNotAttackedAnyMore`, `RulingTests8201To9300.ShadowOfTheGraveFindsEveryDiscardedCard` |
| 400.7j, 608.2h, 701.17c | What an effect or a cost has milled, discarded, destroyed or sacrificed is found in any public zone it went to, and not in a hidden one | Tested | `MovedElsewhereTests.AMilledLandIsTakenFromWhereverItWent`, `MovedElsewhereTests.ACardThatIsShuffledBackCannotBeFound`, `MovedElsewhereTests.GristCountsAnInsectThatIsExiled`, `MovedElsewhereTests.GrindstoneGoesOnForCardsThatAreExiled`, `MovedElsewhereTests.ManyWaysToTakeMilledCardsFindThemInExile`, `MovedElsewhereTests.ADiscardedCardCountsWhereverItWent`, `MovedElsewhereTests.WhatADiscardedCardWasIsKnownInExile`, `MovedElsewhereTests.ADestroyedCreatureCountsWhereverItWent`, `MovedElsewhereTests.ASacrificedCreatureCountsWhereverItWent` |
| 400.7j | "That card from your graveyard" is only found there | Tested | `MovedElsewhereTests.WhatWasNeverInAGraveyardIsNotExiledFromThere`, `MovedElsewhereTests.WhatIsPutOnTopOfALibraryIsNotExiledFromTheGraveyard` |
| 406.3 | Cards that are exiled face down | Tested | `RulesReplacementTests.OnlyWhoeverMayPlayAFaceDownCardMayLookAtIt`, `RealZoneTests.NecropotenceHidesTheCardAndGivesItBackLater`, `RealZoneTests.MosswortBridgePlaysTheHiddenCardWithEnoughPower` |
| 407 | Ante | Left out | |

## 5. Turns and combat

| Rule | What | Status | Tests |
| --- | --- | --- | --- |
| 500 | The order of steps and turns | Tested | `TurnAndPriorityTests.StepsFollowEachOtherAndTheTurnPassesToTheNextPlayer` |
| 500.7 | Extra turns | Tested | `TriggerTests.ExtraTurnsAreTakenLastInFirstOut`, `RulesInteractionTests.AfterAnExtraTurnTheNormalOrderGoesOn` |
| 500.8 | Extra phases, such as a second combat | Tested | `RealEffectTests.AggravatedAssaultAddsACombat`, `TailFamilyTests.TheAdditionalBeginningPhaseLeadsToTheEndStep`, `RemainingWordsTests.GreatTrainHeistUntapsForASecondCombat`, `SeldomSentencesTests.LastNightTogetherAddsACombatForTwoCreatures`, `SeldomSentencesTests.LastNightTogetherAfterCombatGivesOnlyOneMoreCombat` |
| 500.9 | Additional steps, such as a second upkeep | Tested | `PlainWordsTests.ObekaAddsUpkeepStepsAfterCombat`, `PlainWordsTests.TheNinthDoctorAddsOneUpkeepStepBeforeTheDraw`, `WholeSceneTests.ParadoxHazeGivesOneMoreUpkeep`, `RemainingWordsTests.YshtolaRhulAddsOnlyOneEndStep` |
| 502.3 | Untapping | Tested | `TurnAndPriorityTests.PermanentsUntapOnlyInTheirControllersUntapStep`, `CardInteractionTests.RubiniaKeepsTheCreatureWhileSheStaysTapped` |
| 502.4 | Nobody can act in the untap step | Tested | `TurnAndPriorityTests.UntapAndCleanupGiveNoPriority`, `RulesInteractionTests.AbilitiesThatTriggerWhileUntappingWaitForTheUpkeep` |
| 505.1a, 505.1b | The first main phase, and the second one, also when there are additional ones | Tested | `RulingTests8201To9300.SurvivalIsOnlyInTheSecondMainPhase`, `RulingTests8201To9300.WavesOfAggressionAddsPhasesOnlyInAMainPhase` |
| 506.2, 802 | Attacking several players, and their planeswalkers and battles | Tested | `RulesCombatTests.OneAttackCanSpreadOverSeveralPlayersAndPlaneswalkers`, `RulesCombatTests.YouCannotAttackYourOwnPlaneswalkerOrBlockForSomebodyElse` |
| 506.3, 508.4, 509.4 | Creatures that enter attacking or blocking | Tested | `RealKeywordTests.MyriadMakesAttackersForTheOtherOpponents`, `RealZoneTests.VoiceOfVictorySacrificesItsWarriors`, `RulesGapTests.BrimazBringsASecondBlocker`, `RulesGapTests.ACreatureThatEntersBlockingNeverBlocked`, `RulesGapTests.ATokenDoesNotBlockWhatIsGone`, `MoreMiddleWordsTests.SenuJoinsALegendThatIsNotBlocked`, `MoreMiddleWordsTests.SenuHasToBeExiledWhenTheBlocksAreMade` |
| 506.4 | What removes a permanent from combat | Tested | `RulesCombatTests.ACreatureThatStopsBeingOneLeavesCombat`, `RulesCombatTests.AnAttackerThatChangesControllerLeavesCombat`, `RulesCombatTests.APlaneswalkerThatChangesControllerIsNotAttackedAnyMore`, `RulesCombatTests.TheControllerOfALostPlaneswalkerStillBlocks` |
| 506.4b | Tapping a blocker does not stop it | Tested | `RulesCombatTests.TappingABlockerDoesNotStopItsBlockOrItsDamage` |
| 506.5, 506.6 | Attacking or blocking alone | Tested | `RealEffectTests.ExaltedOnlyCountsALoneAttacker`, `WiderWordsTests.TheBeastNeedsCompany` |
| 508.1c, 508.1d | Creatures that cannot attack or have to. As much as possible of what is required has to be done, but nobody has to pay for it | Tested | `CombatKeywordTests.SomeCreaturesHaveToAttack`, `SeldomSentencesTests.GalactusAttacksWhoeverHasTheMostLife`, `MoreMiddleWordsTests.AttacksThatCostTheSameHaveToGoToTheRightPlayer`, `MoreMiddleWordsTests.ACreatureThatHasToAttackCanFindOnlyAPlaneswalker`, `MoreMiddleWordsTests.OnlyTheOneThatHasToAttackMayAttackAlone`, `MoreMiddleWordsTests.TerritorialHellkiteAttacksAllInTurn`, `MoreMiddleWordsTests.TerritorialHellkiteAndWhoeverGoadsIt` |
| 508.1h, 509.1d | Costs to attack or block (Propaganda, Archangel of Tithes) | Tested | `RealCostTests.PropagandaTaxesEveryAttacker`, `LastStaplesTests.ArchangelOfTithesTaxesBlocksWhileAttacking`, `LastStaplesTests.NornsAnnexCanBePaidWithLife`, `SeldomSentencesTests.AttackingWhoeverHasSivitriCostsLifeUntilTheNextTurn`, `SeldomSentencesTests.ACreatureThatMustAttackNeedNotPayLifeForSivitri` |
| 508.1m, 508.3a | Attack triggers | Tested | `RulesInteractionTests.AttackingTriggersOnceForEachCreatureAndOnceForThePlayer`, `WordingFamilyTests.HissingMiasmaOnlyHurtsWhoeverAttacksItsController`, `WordingFamilyTests.BattalionNeedsTwoOtherAttackers` |
| 508.8 | No blocks and no damage without attackers | Tested | `TurnAndPriorityTests.WithoutAttackersThereAreNoBlocksAndNoDamage` |
| 509.1 | Blocks, declared by each attacked player in turn order | Tested | `CombatTests.EachAttackedPlayerDeclaresTheirOwnBlocksInTurnOrder` |
| 509.1 | Somebody else chooses which creatures block and how (Odric) | Tested | `LastScenesTests.OdricChoosesTheBlocks`, `SeldomSentencesTests.BerserkersFrenzyDecidesTheBlocks` |
| 508.7 | An attacking creature is turned to another player or permanent | Tested | `LastTextsTests.MisleadingSignpostTurnsAnAttackAround`, `SeldomSentencesTests.CapricopianIsSentOnByWhoeverItAttacks`, `SeldomSentencesTests.NobodySendsCapricopianOnFromAPlaneswalkerOrWhenItIsNotInTheFightAnyMore` |
| 509.1a | A creature that can block more than one attacker | Tested | `BlockSeveralTests.BraveTheSandsLetsEachCreatureBlockTwo`, `BlockSeveralTests.SeveralOfTheseCardsCountTogether`, `BlockSeveralTests.TwoLuredAttackersHaveToBeBlockedByOneThatCan`, `OnlineTests.AGuestCanBlockSeveralAttackersWithOneCreature` |
| 509.1b | Evasion only matters while blocks are declared | Tested | `RulesCombatTests.EvasionGainedAfterBlocksComesTooLate`, `RulesCombatTests.ACreatureWithMenaceStaysBlockedByOneOfTwoBlockers`, `WordingFamilyTests.TrollOfKhazadDumNeedsThreeBlockers`, `WordingFamilyTests.HungeringHydraTakesOnlyOneBlocker` |
| 509.1c | "Must be blocked", "blocks if able" | Tested | `CardInteractionTests.EverybodyWhoCanHasToBlockACreatureWithLure`, `CardInteractionTests.LureWithMenaceNeedsTwoBlockers`, `CardInteractionTests.OneBlockerIsEnoughForACreatureThatMustBeBlocked` |
| 509.1h | A blocked creature stays blocked | Tested | `CombatTests.AnAttackerStaysBlockedWhenItsBlockerIsGone` |
| 509.3 | Block triggers | Tested | `TriggerTests.BlockingTriggers`, `BlockSeveralTests.WheneverThisBlocksHappensOnceButPerCreatureForACreature` |
| 510.1 | Damage is divided freely among several blockers | Tested | `CombatTests.DamageIsSplitAmongSeveralBlockers`, `CombatKeywordTests.TheAttackingPlayerDividesDamageAmongSeveralBlockers`, `CombatKeywordTests.TheSuggestedDivisionIsAlwaysLegal` |
| 510.1d | The defending player divides the damage of a creature that blocks several | Tested | `BlockSeveralTests.TheDefendingPlayerDividesTheDamageOfTheBlocker`, `BlockSeveralTests.AnAttackerWithSeveralBlockersIsDividedBeforeTheBlocker` |
| 510.1c | A blocked creature that may deal its damage as though it was not blocked: all to what it attacks, or the usual division | Tested | `SharedWordsTests.IndomitableMightLetsABlockedCreatureHitThePlayer`, `SharedWordsTests.DamageThatGoesThroughIsNotSplitWithTheBlocker`, `SharedWordsTests.SiegeBehemothHelpsOnlyWhileItAttacks` |
| 510.2 | Combat damage is dealt at the same time | Tested | `RulesCombatTests.CombatDamageIsDealtAtTheSameTime` |
| 510.4 | The step for first strike | Tested | `CombatKeywordTests.TheExtraDamageStepOnlyExistsWhenItMatters`, `RulesCombatTests.LosingFirstStrikeAfterTheFirstStepDoesNotGiveASecondHit`, `RulesCombatTests.GainingFirstStrikeAfterTheFirstStepStillAllowsTheNormalHit`, `RulesCombatTests.DoubleStrikeGainedAfterTheFirstStepStillHitsOnce` |
| 513.2 | An end step ability that arrives too late waits a turn | Tested | `RulesInteractionTests.AnEndStepAbilityThatArrivesInTheEndStepWaitsForTheNextOne` |
| 514.1 | Discarding down to seven cards | Tested | `TurnAndPriorityTests.HandIsDiscardedToSevenAndDamageWearsOffInCleanup`, `TriggerTests.TheHandSizeCanBeUnlimited` |
| 514.2 | Damage and "until end of turn" end together | Tested | `RulesInteractionTests.DamageAndEffectsUntilEndOfTurnEndTogether` |
| 514.3a | Abilities that trigger at the beginning of the cleanup step | Tested | `StapleGapTests.NecromancyCastInAnotherTurnLastsUntilTheCleanupStep` |
| 514.3a | When something happens in the cleanup step, there is another one | Tested | `TurnAndPriorityTests.AStateBasedActionDuringCleanupGivesPriorityAndASecondCleanup`, `RulesInteractionTests.ADiscardInTheCleanupStepCanTriggerAndGivesPriority` |

## 6. Spells, abilities and effects

| Rule | What | Status | Tests |
| --- | --- | --- | --- |
| 601 | Casting spells | Tested | `StackAndManaTests.CastingSpendsTheManaAndNeedsEnoughOfIt`, `StackAndManaTests.SorceriesNeedYourMainPhaseAndAnEmptyStack`, `CostTests.CancellingASpellChangesNothing`, `SeldomSentencesTests.SenTripletsLetsYouPlayALandAndLaterCardsFromThatHand`, `SeldomSentencesTests.XanatharPlaysFromTheLibraryOfAnOpponent` |
| 601.2c | Targets that somebody else chooses | Tested | `SeldomSentencesTests.MoggAssassinLetsTheOpponentChooseTheOtherCreature`, `SeldomSentencesTests.ArenaLetsAnOpponentChooseTheirCreature`, `SeldomSentencesTests.BladegriffPrototypeLetsTheHurtPlayerChoose`, `SeldomSentencesTests.ConfusionInTheRanksExchangesWhatEnters` |
| 601.2c, 601.2d | Any number of targets | Tested | `AnyNumberTests.CrackleWithPowerHitsMoreThanTenTargets`, `AnyNumberTests.DamageIsDividedAmongNineCreatures`, `AnyNumberTests.AWholeGraveyardIsShuffledIntoTheLibrary` |
| 601.2d | Dividing damage or counters among targets, as the spell is cast | Tested | `RealEffectTests.DistributedCountersGoWhereThePlayerWants`, `RealWordingTests.FuryDividesItsDamage`, `RulesGapTests.DamageIsDividedWhileTheSpellIsCast`, `RulesGapTests.ATargetThatIsGoneTakesItsShareWithIt`, `RulesGapTests.ASingleTargetGetsEverythingWithoutAQuestion` |
| 707.10 | A copy of a spell keeps how it was divided | Tested | `RulesGapTests.ACopyKeepsTheDivision` |
| 707.10d, 707.10e | A copy for each player or object has only that one as a target | Tested | `RulingTests8201To9300.MirrorwingDragonSharesASpell`, `RulingTests8201To9300.ZadaAndTwinningStaff` |
| 601.2f | Costs that depend on the number of targets (strive, Hinata) | Tested | `SeldomWordsTests.HinataMakesTargetsCheaperForYouAndDearerForOthers`, `LateFamilyTests.StriveCostsMoreForEveryTargetAfterTheFirst` |
| 109.2, 601.2f | "Spells that target a creature" and the like only count what is on the battlefield, and players | Tested | `MoreMiddleWordsTests.KillianOnlyCountsCreaturesOnTheBattlefield`, `MoreMiddleWordsTests.MonasterySiegeOfTheDragonsTaxesASpellOnceAndNoAbility` |
| 601.3 | A permission to cast "a spell" is used up by one spell | Tested | `MoreMiddleWordsTests.ChainerCastsOneCreatureEachTime`, `MoreMiddleWordsTests.CourtOfLocthwainGivesOneFreeSpellToTheMonarch`, `MoreMiddleWordsTests.FblthpPlotsOnlyAtTheTimeForASorcery` |
| 601.3, 709.3a | Only the half or side that is cast has to be a spell of the right kind | Tested | `MoreMiddleWordsTests.MaralenJudgesTheHalfThatIsCast` |
| 602 | Activating abilities | Tested | `TriggerTests.ActivatedAbilitiesPayTheirCosts`, `RulesSpellTests.AnAbilityStaysOnTheStackWhenItsSourceIsDestroyed`, `TriggerTests.AnAbilityResolvesAlthoughItsSourceIsGone` |
| 602.2 | Abilities that any player may activate, "activate only once", and two limits for one ability | Tested | `SharedWordsTests.FeralHydraGrowsForAnyPlayer`, `SharedWordsTests.InTheTrenchesWorksOnlyOnce`, `TableTests.YouCanUseAnAbilityOfAnOpponentsCardThatIsForEverybody`, `SeldomSentencesTests.AnAbilityWithTwoLimitsNeedsBoth`, `SeldomSentencesTests.SenTripletsSilencesAnOpponentAndOpensTheirHand` |
| 603.2 | Abilities trigger once for each event | Tested | `TriggerTests.AbilitiesTriggerExactlyOnce`, `RulingTests2501To3000.RipjawRaptorDrawsOnceForTwoBlockers`, `RulingTests2501To3000.PainForAllCountsAllDamageOfOneMomentOnce`, `RulingTests3001To3500.SpiritLinkTriggersForEveryDamage` |
| 603.2d | Triggering additional times | Tested | `NearWordsTests.FelixDoublesWhatDamageCauses`, `NearWordsTests.KrangGrowsTwice` |
| 603.2c | "One or more" | Tested | `RealEffectTests.OneOrMoreTriggersOnceForEachPlayer` |
| 603.3a | Who controls a triggered ability | Tested | `RulesSpellTests.ATriggeredAbilityBelongsToWhoeverControlledItsSource` |
| 603.3b | Triggers go on the stack in turn order, and each player orders their own | Tested | `TriggerTests.SimultaneousTriggersGoOnTheStackInTurnOrder`, `TriggerTests.PlayersOrderTheirOwnTriggers`, `RulesInteractionTests.AbilitiesThatTriggerWhileOthersGoOnTheStackGoOnTop` |
| 603.3d | A trigger without a legal target is removed | Tested | `RulesSpellTests.ATriggerWithoutALegalTargetIsRemoved` |
| 603.4 | "If" right after the trigger is checked twice | Tested | `TriggerTests.AConditionIsCheckedTwice` |
| 603.6a | Permanents that enter together see each other | Tested | `RulesSpellTests.PermanentsThatEnterTogetherAllSeeEachOther`, `RulesSpellTests.APermanentSeesItselfAndOthersEnter` |
| 603.7 | Delayed triggers ("at the beginning of the next end step") | Tested | `DelayedTriggerTests.FlickerwispReturnsTheCardAtTheNextEndStep`, `DelayedTriggerTests.PactOfNegationIsPaidInTheNextUpkeepOrTheGameIsLost`, `DelayedTriggerTests.ArcaneDenialDrawsInTheNextUpkeepOfAnyone`, `WholeSceneTests.TheEternalWandererWaitsForTheOwnersEndStep`, `SeldomSentencesTests.ForgersFoundryStillExilesTheSpellAfterItHasLeft`, `SeldomSentencesTests.TheBatIsSacrificedAlsoWhenTheCardIsGone`, `MoreMiddleWordsTests.MechtitanIsBuiltAndFallsApart`, `MoreMiddleWordsTests.TheOwnerOfACreatureFromTheDeckLosesWhenItDies` |
| 603.8 | State triggers | Partly: how many counters it has, how many permanents you control, and your life | `RulesReplacementTests.AStateTriggerWaitsForItsLastOne`, `DamagePreventionTests.EndrekSahrIsSacrificedForTheSeventhThrull` |
| 603.10a | Creatures that die together see each other die | Tested | `TriggerTests.CreaturesThatDieTogetherSeeEachOther` |
| 603.10b, 603.10d | What phases out or is taken by an opponent is noticed as it was before | Tested | `SeldomSentencesTests.TheWarDoctorCountsWhatPhasesOutOrIsExiled`, `SeldomSentencesTests.ZidaneMakesTreasuresForWhatIsTaken` |
| 603.10f | What triggers when a player loses still sees what they had | Tested | `MoreMiddleWordsTests.ShareTheSpoilsTriggersWhenAnOpponentLoses` |
| 603.12 | "When you do" | Tested | `RealEffectTests.WhenYouDoOnlyTriggersAfterPaying`, `RulingTests7001To8200.CraigBooneCountsQuests`, `MoreMiddleWordsTests.TranquilFrillbackDoesAsMuchAsIsPaid` |
| 605 | Mana abilities do not use the stack, also when another player gets the mana | Tested | `RareRulesTests.VictoryChimesPaysForYourOwnSpellByItself`, `RareRulesTests.VictoryChimesGivesManaToAnotherPlayerWithoutTheStack`, `RareRulesTests.WhoeverGetsManaFromSpectralSearchlightChoosesTheColor`, `RulesSpellTests.ManaAbilitiesDoNotUseTheStack` |
| 605.1a | An ability whose cost or effect moves a card to or from a library is no mana ability (since 2026) | Tested | `MovedElsewhereTests.MillingAsACostIsMillingToo`, `SmallFamilyTests.ChromaticSphereIsNoManaAbility`, `RulingTests2001To2500.SelvalaMakesManaAndEverybodyDraws` |
| 605.3 | What a mana ability does besides mana happens right away, too | Tested | `SmallFamilyTests.GlitteringStockpileGrowsWhenItMakesMana`, `SeldomSentencesTests.NightShiftIsAlsoAskedDuringAManaAbility`, `SeldomSentencesTests.ChannelTurnsLifeIntoManaUntilTheEndOfTheTurn` |
| 605.4 | Triggered mana abilities ("whenever you tap a land for mana") | Tested | `RealEffectTests.MirarisWakeAddsManaOfTheSameType`, `RealEffectTests.WildGrowthCountsWhenPayingAutomatically`, `RealZoneTests.CagedSunOnlyAddsManaOfItsColor` |
| 607 | Linked abilities ("the exiled card") | Tested | `LinkedExileTests.TheCardComesBackWhenThePermanentLeaves`, `LinkedExileTests.ThePermanentMayLeaveInResponse`, `LateFamilyTests.ValakutExplorationEmptiesItselfAtTheEndOfYourTurn`, `SeldomSentencesTests.TheAesirEscapeValhallaRemembersTheExiledCard`, `MoreMiddleWordsTests.ShelobLosesWhatIsExiledAgainAndSeesWhatDiesWithIt`, `MoreMiddleWordsTests.ValkiBecomesACardThatHeHasExiled`, `MoreMiddleWordsTests.TibaltsEmblemIsAboutTheCardsOfThatTibalt` |
| 607.2e | What was noted for one object | Tested | `SeldomSentencesTests.VoloFillsAJournal`, `SeldomSentencesTests.VoloAsksWhichTypeAChangelingNotes` |
| 607.2 | What a permanent has created or exiled, and not what another one with the same name has | Tested | `MoreMiddleWordsTests.EachFaerieArtisansHasItsOwnTokens`, `MoreMiddleWordsTests.TwoMechtitansFromOneCore` |
| 607.5 | Linked abilities that another object gets only know about each other | Tested | `SeldomSentencesTests.KohDoesNotMixUpWhatTheAbilitiesOfOthersHaveExiled`, `SeldomSentencesTests.AbilitiesOfTheChosenCardOnlyKnowWhatTheyExiledThemselves`, `MoreMiddleWordsTests.EachSpiritOfHofriKnowsItsOwnCard`, `MoreMiddleWordsTests.WhatASpiritExilesItselfIsSomethingElse` |
| 610.3 | What was exiled "until" something leaves goes back to where it was, also to a hand | Tested | `SeldomSentencesTests.DeepCavernBatGivesTheCardBackToTheHand` |
| 608.2b | Illegal targets | Tested | `RulesSpellTests.NoPartOfASpellWithoutLegalTargetsHappens`, `TriggerTests.ASpellStillAffectsItsOtherLegalTargets`, `RulesSpellTests.ATargetThatGainsHexproofIsIllegalWhenTheSpellResolves` |
| 608.2h | What an object last looked like | Tested | `RulesSpellTests.ASpellUsesWhatItsTargetLastLookedLike`, `RulesCombatTests.LifelinkIsRememberedWhenTheSourceIsGone`, `RulesCombatTests.DeathtouchIsRememberedWhenTheSourceIsGone`, `RulesCombatTests.LifelinkOfABorrowedSourceGoesToItsLastController`, `LastCardRulingTests.JaradUsesThePowerItHadLast`, `RulingTests3001To3500.TrostaniAndTheRidersUseTheToughnessItHadLast`, `SeldomSentencesTests.RidersOfTheMarkBecomeSoldiers`, `RulingTests8201To9300.CynicalLonerHasToBeTapped`, `RulingTests8201To9300.AnthropologicalMissionKnowsItsLastCounters` |
| 608.2c | What was done "this way" | Tested | `ConditionFamilyTests.KayasWrathCountsOnlyYourOwnCreatures`, `ConditionFamilyTests.SiblingEffectsDoNotCountForEachOther`, `ConditionFamilyTests.ComeBackWrongDoesNotReturnAToken` |
| 608.2d | Nobody can choose what is impossible | Tested | `ImpossibleChoiceTests.CardsThatHaveLeftTheGraveyardCannotBeExiledFromIt`, `ImpossibleChoiceTests.OnlyWhatIsUntappedCanBeTapped`, `ImpossibleChoiceTests.AnEmptyLibraryDoesNotMakeDrawingImpossible`, `ImpossibleChoiceTests.OnlyPlayersWhoCanDoItAreAsked` |
| 608.3 | A permanent spell becomes a permanent, and a countered one never does | Tested | `RulesSpellTests.ACounteredPermanentSpellNeverEnters` |
| 611.2c, 611.2d | What a spell affects, and how much, is fixed when it resolves | Tested | `RulesObjectTests.ASpellOnlyAffectsWhatWasThereWhenItResolved`, `RulesObjectTests.ANumberIsFixedWhenTheSpellResolves`, `RulingTests8201To9300.HeadlinerScarlettStopsAllCreaturesOfThatPlayer` |
| 611.2e | What returns "as a Zombie" or "as an enchantment" already is one as it enters | Tested | `RulingTests2501To3000.LilianasCreatureEntersAsAZombie`, `RulingTests2501To3000.EnduringVitalityReturnsAsNoCreature`, `RulingTests3001To3500.GraveBetrayalReturnsABlackZombieAtTheEndOfTheTurn` |
| 611.3a | A static ability applies to whatever is there now | Tested | `RulesObjectTests.AStaticAbilityAlsoAffectsWhatComesLater` |
| 113.6b | Abilities that also work in the command zone (eminence) | Tested | `ConditionFamilyTests.EdgarMarkovMakesVampiresFromTheCommandZone`, `ConditionFamilyTests.OnlyTheOwnerHasEminence`, `ConditionFamilyTests.TheUrDragonMakesDragonsCheaperFromTheCommandZone` |
| 612 | Changing text | Partly: text boxes that are exchanged (612.5) and creature types that are replaced (New Blood), but not colors or land types | `LastTextsTests.DeadpoolTakesTheTextOfAnother`, `MoreMiddleWordsTests.NewBloodChangesATypeInTheWholeText`, `MoreMiddleWordsTests.NewBloodLeavesWhatOthersGiveAsItIs` |
| 611.2 | Effects "until your next turn" | Tested | `OtherWordsTests.DontMoveEndsAtYourNextTurn` |
| 108.3, 110.2 | The owner and the controller of a permanent are not the same | Tested | `OtherWordsTests.HarmlessOfferingGivesAPermanentAwayForGood`, `OtherWordsTests.ZedruuCountsWhatOthersControlOfYours` |
| 110.2b, 601 | Whoever takes a spell controls the permanent, but has not cast it and not from their hand | Tested | `MoreMiddleWordsTests.ASpellThatWasTradedBecomesAPermanentOfItsNewController`, `MoreMiddleWordsTests.WhoeverTakesTheOneRingHasNotCastIt`, `MoreMiddleWordsTests.ApproachOfTheSecondSunThatIsTakenIsNotCastFromYourHand`, `MoreMiddleWordsTests.ApexOfPowerThatIsTakenAddsNoMana` |
| 611.2b | Effects that last "for as long as" something is true | Tested | `CardInteractionTests.SowerGivesTheCreatureBackWhenItLeaves`, `CardInteractionTests.SowerThatIsAlreadyGoneTakesNothing`, `SeldomSentencesTests.AssimilationAegisMakesACopyForAsLongAsItStaysAttached` |
| 613.1b | Layer 2: control | Tested | `RulesObjectTests.TheLatestControlEffectWinsAndTheEarlierOneIsStillThere` |
| 613.1d, 613.1e | Layers 4 and 5: types and colors | Tested | `CardInteractionTests.AshayasCreaturesAreMountainsUnderBloodMoon`, `CreatureTypeTests.ConspiracyReplacesCreatureTypes`, `CreatureTypeTests.TypesCanChangeUntilEndOfTurn` |
| 105.3, 613 | Colors and types of spells and of cards that are not on the battlefield | Tested | `SeldomSentencesTests.PaintersServantAddsAColorToEverything`, `SeldomSentencesTests.RoshanMakesCreaturesAssassinsEverywhere`, `SeldomSentencesTests.EightAndAHalfTailsPaintsSpellsAndPermanents` |
| 613.1f | Layer 6: abilities | Tested | `RulesObjectTests.AbilitiesGainedAfterLosingAllOfThemStay` |
| 613.4 | Layer 7: power and toughness | Tested | `RulesObjectTests.ChangesOfPowerApplyAfterBasePowerIsSetWhateverTheirOrder`, `RulesObjectTests.CountersApplyOnTopOfASetBasePower`, `RulesObjectTests.TheLatestEffectThatSetsBasePowerWins`, `RulesObjectTests.ASetBasePowerReplacesAStar`, `RulesObjectTests.AStarIsZeroWhenItsAbilityIsLost` |
| 613.4d | Switching power and toughness | Tested | `CardInteractionTests.SwitchingComesAfterEverythingElse` |
| 613.8 | Dependency | Tested | `CardInteractionTests.UrborgIsOnlyAMountainUnderBloodMoon`, `CardInteractionTests.AshayasCreaturesAreLandsForEveryOtherEffect`, `CardInteractionTests.ALordSeesTypesThatAnotherCardGives`, `RulesInteractionTests.ALordThatLosesItsAbilitiesGivesNothingAnyMore`, `RulesInteractionTests.OfTwoCreaturesThatTakeAwayEachOthersAbilitiesTheOlderOneWins` |
| 614 | Replacement effects | Partly: cards drawn, life gained, tokens, counters, entering tapped, exile instead of a graveyard, extra triggers, draws that go to another player, the top of a library instead of a graveyard, and what happens instead of a life total of 0 | `RulesReplacementTests.TwoPlayersWhoTakeEachOthersDrawsDoNotGoOnForever`, `PermanentTests.ReplacementEffectsChangeWhatHappens`, `RulesObjectTests.ACardThatIsExiledInsteadDoesNotDie`, `WordingFamilyTests.PrimalVigorHelpsEverybody`, `WordingFamilyTests.GloomshriekerIsExiledInsteadOfDying`, `SeldomSentencesTests.PulmonicSliverPutsSliversOnTopOfTheLibraryInstead`, `SeldomSentencesTests.PulmonicSliverWorksForSliversThatLeaveTogetherWithIt`, `SeldomSentencesTests.ASliverThatIsSacrificedAsACostCanBeDrawnAgain`, `SeldomSentencesTests.EnduringAngelTurnsOverInsteadOfLettingYouDie`, `SeldomSentencesTests.EnduringAngelAlsoHelpsWhenYouPayWithYourLastLife` |
| 614.1a, 614.6 | Other tokens instead of those that would be created | Tested | `MoreMiddleWordsTests.JinnieFayOffersCatsAndDogsForAnyTokens`, `MoreMiddleWordsTests.JinnieFayKeepsWhatElseTheEffectSays`, `MoreMiddleWordsTests.EsixCopiesACreatureInsteadOfTheFirstTokensOfYourTurn`, `MoreMiddleWordsTests.EsixThatComesAfterTheFirstTokenHasToWait` |
| 614.5, 614.11 | Something else happens instead of a draw, once for each draw | Tested | `DrawTests.DredgeWorksForDrawsOfSingleCards`, `DrawTests.EachPhialAddsOneCard`, `DrawTests.YouChooseBetweenDredgeAndSomethingElse`, `OtherWordsTests.UnderrealmLichReplacesEachDrawAlone`, `OtherWordsTests.AbundanceAsksForEachDraw`, `OtherWordsTests.ReplacedDrawsDoNotLoseTheGameWithAnEmptyLibrary`, `SeldomSentencesTests.ArchmageAscensionSearchesInsteadOfEachDraw`, `SeldomSentencesTests.DredgeWorksWithDrawsInTheMiddleOfAnEffect`, `SeldomSentencesTests.WhoTakesADrawWithNotionThiefCanDredgeInstead` |
| 614.9 | Damage that is dealt to something else | Partly: all damage at once (Pariah) and excess damage, but not the next damage | `CardInteractionTests.PariahTakesTheDamageOfItsOwner`, `CardInteractionTests.PariahOnTheAttackerTurnsItsDamageAround`, `CardInteractionTests.PalisadeGiantAlsoTakesTheDamageOfOtherPermanents`, `CardInteractionTests.TwoGiantsDoNotPassDamageOnForever`, `RulesGapTests.ExcessDamageGoesToTheController`, `RulesGapTests.ExcessDamageIsDealtAtTheSameTime`, `RulesGapTests.SavingGraceTakesAllDamageOfTheTurn`, `RulesGapTests.GideonsSacrificeEndsWhenThePermanentLeaves` |
| 614.10 | Skipping a turn, phase or step | Tested | `RealEffectTests.ASkippedDrawStepDrawsNothing`, `CardInteractionTests.StasisLeavesEverythingTapped`, `CardInteractionTests.ASkippedTurnDoesNotBegin`, `CardInteractionTests.StrangleholdTakesAwayExtraTurnsOfOpponents`, `CardInteractionTests.StonehornDignitaryTakesAwayOneCombatPhase` |
| 614.12 | How a permanent enters | Tested | `PermanentTests.EnteringWithCountersHappensBeforeAnythingElse`, `CopyTests.ACopyEntersTheWayTheOriginalDoes`, `CardInteractionTests.ALandThatLosesItsAbilitiesEntersUntapped`, `CardInteractionTests.ACreatureThatLosesItsAbilitiesEntersWithoutItsCounters`, `WordingFamilyTests.VividCragEntersTappedAndWithCounters`, `WordingFamilyTests.HorizonExplorerLetsLandsEnterUntapped`, `RulingTests2001To2500.ManglehornDoesNotTapWhatEntersWithIt`, `RulingTests2001To2500.ConclaveMentorDoesNotHelpItselfToEnter`, `RulingTests2501To3000.DragonstormGlobeDoesNotHelpWhatEntersWithIt`, `RulingTests8201To9300.MowuEntersWithOneMore`, `MoreMiddleWordsTests.SinTakesCountersAsItEntersAndLeavesThem`, `MoreMiddleWordsTests.MariposaMilitaryBaseGivesRadiationOnlyWhenItEntersTapped`, `MoreMiddleWordsTests.GiftOfDoomIsAttachedAsItIsTurnedFaceUp`, `MoreMiddleWordsTests.MysticReflectionIsAboutAllThatEntersTogetherAndNothingLater`, `MoreMiddleWordsTests.MysticReflectionTakesAwayWhatTheCardItselfSaysAboutEntering` |
| 614.16 | "If an effect would put counters" is not about costs, and "if you would put counters" is | Tested | `WhoActsTests.DoublingSeasonDoesNotChangeCosts`, `WhoActsTests.VorinclexDoublesWhatALoyaltyAbilityCosts`, `WhoActsTests.SagasGetTheirCountersTwice` |
| 615 | Preventing damage | Partly: all of it, half, all but 1, the next damage, the next time a chosen source deals damage, and what else happens then. Not "when damage is prevented this way", with a target | `DamagePreventionTests.SafePassageProtectsYouAndYourCreaturesOnly`, `DamagePreventionTests.GiselaHalvesDamageToYouAndDoublesDamageToOpponents`, `DamagePreventionTests.TempleAltisaurLeavesOneDamageForOtherDinosaurs`, `RulesReplacementTests.PreventedDamageCanDoSomethingElse`, `RealEffectTests.PreventedCombatDamageNeverHappens`, `CombatKeywordTests.ProtectionStopsBlocksDamageAndTargets` |
| 615.5 | What happens because of prevented damage | Tested | `DamagePreventionTests.UndergrowthChampionLosesOneCounterForAllDamageAtOnce`, `DamagePreventionTests.NineLivesCountsEverySourceAndThenItIsOver`, `DamagePreventionTests.SelflessSquireAlsoSeesWhatOtherCardsPrevent` |
| 615.7 | Shields that are used up | Partly: when damage is dealt by several sources at once, nobody is asked which of it is prevented | `DamagePreventionTests.HealingSalveIsUsedUpByTheDamageItPrevents`, `DamagePreventionTests.ACircleOfProtectionStopsOneRedSourceOnce` |
| 615.12 | Damage that can't be prevented | Tested | `RulesReplacementTests.DamageThatCannotBePreventedIsDealt`, `DamagePreventionTests.SkullcrackGoesThroughSafePassage`, `DamagePreventionTests.ProtectionPreventsDamageUnlessThatIsImpossible`, `DamagePreventionTests.ProteanHydraLosesItsHeadsAlsoWhenDamageCannotBePrevented`, `MoreMiddleWordsTests.SokratesAndDamageThatCannotBePrevented` |
| 616.1 | Several replacement effects | Partly: see "Known differences" | `DrawTests.WhoeverDrawsChoosesBetweenWinningAndNotionThief`, `DrawTests.YouChooseAmongTwoAlmsCollectors`, `RulesObjectTests.TheAffectedPlayerGetsTheBetterOrderOfReplacements`, `RulesObjectTests.TwoDoublingsMultiply`, `DamagePreventionTests.WhoeverIsDealtTheDamageGetsTheBetterOrder`, `MoreMiddleWordsTests.WhoeverGetsTheCreatureChoosesBetweenTwoMysticReflections` |

## 7. Keywords, state-based actions and special cards

| Rule | What | Status | Tests |
| --- | --- | --- | --- |
| 700.2 | Modes, also with a cost, more than once or at random | Tested | `TriggerTests.ModesAreChosenWhileCasting`, `TriggerTests.ModesWithoutATargetAreNotOffered`, `RulesMechanicTests.AConfluenceCanUseOneModeThreeTimes`, `LateFamilyTests.ASeasonHasFivePawprints`, `LateFamilyTests.AModeThatWasChosenIsGoneForGood`, `SeldomSentencesTests.HulkSmashWithTeamwork`, `SeldomSentencesTests.DoomsdayConfluenceChoosesAsManyModesAsX`, `SeldomSentencesTests.BlitzwingGainsOneOfTwoAbilitiesAtRandomAndTurnsAround`, `SeldomSentencesTests.OutlawsMerrimentChoosesByChanceBeforeAnybodyResponds` |
| 700.3 | Piles, also face down | Tested | `SeldomSentencesTests.AbstractPerformanceHidesOnePile`, `SeldomSentencesTests.AbstractPerformanceWithASmallLibrary` |
| 701.3 | Attaching | Tested | `RulesObjectTests.AttachingToTheSameCreatureAgainDoesNothing`, `MoreMiddleWordsTests.GiftOfDoomCannotGoToACreatureWithProtection`, `MoreMiddleWordsTests.OnlyTheRoleIsAttachedAndNotTheFoodThatComesWithIt` |
| 701.3d | What becomes unattached, also by leaving the battlefield | Tested | `ThirdSharedWordsTests.GraftedWargearSacrificesTheCreatureItComesOff`, `ThirdSharedWordsTests.GraftedExoskeletonAlsoDoesThatWhenItIsDestroyed` |
| 701.30 | Clash | Tested | `SeldomWordsTests.MarvoDrawsWhenHisCardIsWorthMore`, `SeldomWordsTests.HoardersGreedGoesOnWhileYouWin` |
| 701.61 | Forage | Tested | `SeldomWordsTests.FeedTheCycleCanBePaidInThreeWays` |
| 701.35 | Detain | Tested | `ThirdSharedWordsTests.LaviniaDetainsUntilYourNextTurnAlsoWhenSheLeaves` |
| 701.6 | Countering | Tested | `StapleCardTests.CounterspellStopsASpell` |
| 701.4 | Behold | Tested | `NearWordsTests.ThePassageLooksForAnElf` |
| 701.8 | Destroying | Tested | `StapleCardTests.WrathOfGodSparesOnlyTheIndestructible` |
| 701.9c | Nothing is known of a card that is discarded onto a library without being shown | Tested | `MovedElsewhereTests.NobodyKnowsWhatWasPutOnTopOfALibrary`, `MovedElsewhereTests.NothingIsKnownOfACardThatNobodyHasSeen`, `MovedElsewhereTests.MalcolmCastsTheDiscardedCardIfItCanBeFound` |
| 701.12b | Exchanging control | Tested | `PlainWordsTests.ModifyMemoryNeedsTwoPlayersAndDrawsForTheThird`, `PlainWordsTests.RoleReversalNeedsASharedType`, `LastTextsTests.GildedDrakeExchangesOrDies`, `LastTextsTests.GildedDrakeIsSacrificedWhenTheTargetIsGone`, `MoreMiddleWordsTests.SuddenSubstitutionTradesASpellForACreature`, `MoreMiddleWordsTests.ASpellAndACreatureChangeHandsWithoutNewTargets`, `MoreMiddleWordsTests.PerplexingChimeraIsExchangedByWhoeverControlsItByThen` |
| 119.7, 701.12c | Exchanging life totals | Tested | `NearWordsTests.TwoPlayersExchangeTheirLife` |
| 701.14 | Fighting | Tested | `RulesInteractionTests.FightingDealsDamageBothWaysButIsNoCombatDamage`, `RulesInteractionTests.NobodyFightsWhenOneOfTheTwoIsGone` |
| 701.15 | Goad | Tested | `RealKeywordTests.DisruptDecorumGoads`, `DelayedTriggerTests.KardurAlsoForcesCreaturesThatComeLater`, `MoreMiddleWordsTests.FirkraagGoadsAndRewards`, `MoreMiddleWordsTests.AGoadedCreatureAttacksAPlayer`, `MoreMiddleWordsTests.ACreatureGoadedByAllAttacksAnyPlayer`, `MoreMiddleWordsTests.NobodyPaysForAGoadedCreature` |
| 701.17 | Milling, also as a cost and for what replaces something else | Tested | `MovedElsewhereTests.MillingAsACostIsMillingToo`, `MovedElsewhereTests.AngelOfSufferingMills`, `MovedElsewhereTests.TabletOfDiscoveryLetsYouPlayWhatWasExiled` |
| 701.19 | Regenerating | Tested | `RealKeywordTests.RegenerationSavesACreatureOnce` |
| 701.21 | Sacrificing | Tested | `RulesObjectTests.SacrificingIgnoresIndestructible`, `MoreMiddleWordsTests.TheMasterKeepsOnlyCreatureTokens`, `MoreMiddleWordsTests.SigardaTakesAwayTheChoiceToSacrifice`, `MoreMiddleWordsTests.WhatCannotBeSacrificedMakesNoManaThatWay`, `MoreMiddleWordsTests.ASagaThatCannotBeSacrificedStays` |
| 701.22, 701.25 | Scry and surveil | Partly: see "Known differences" | `StapleCardTests.TemplesEnterTappedAndScry`, `RulesReplacementTests.ScryShowsAllCardsAndTheKeptOnesCanBeOrdered` |
| 701.23, 701.24 | Searching and shuffling, also by several players together | Tested | `StapleCardTests.CultivateFindsTwoLandsAndShuffles`, `StapleCardTests.SearchingMayFindNothing`, `RulesGapTests.SearchingForAnyCardHasToFindOne`, `RulingTests8201To9300.VeteranExplorerLetsLandsEnterTogether`, `RulingTests8201To9300.TemptWithDiscoveryLetsLandsOfOpponentsEnterTogether`, `MoreMiddleWordsTests.IntuitionHasToFindThreeCards`, `MoreMiddleWordsTests.BurningRuneDemonDoesNotHaveToSearch`, `MoreMiddleWordsTests.SozinMayLeaveCardsWhereTheyAre`, `MoreMiddleWordsTests.SozinFindsNothingInALibraryThatHeCannotSearch` |
| 701.27 | Transforming, only once for each ability of the permanent itself (701.27g) | Tested | `PermanentTests.DoubleFacedCardsTransform`, `RulesInteractionTests.AnAbilityDoesNotTurnItsPermanentBackOver`, `SeldomSentencesTests.RatchetConvertsOnceWhenArtifactsAreDestroyed`, `SeldomSentencesTests.ACopyOfEnduringAngelOnlySavesYouWhenItHasAnotherSide`, `MoreMiddleWordsTests.AvatarAangTransformsOnlyOnceForTwoTriggers` |
| 701.34, 701.36 | Proliferate and populate | Tested | `PermanentTests.ProliferateAddsOneCounterOfEachKind`, `CopyTests.PopulateCopiesATokenOfYourChoice` |
| 701.38 | Voting, also for a player or a creature, and secret votes | Tested | `RareRulesTests.MobVerdictHurtsWhoGetsVotes`, `RareRulesTests.CirdanGivesCardsToWhoGetsVotesAndPermanentsToOthers`, `RareRulesTests.TrespassersGetAStunCounterForEachVote`, `VoteTests.EverybodyVotesInTurnOrderFromTheController`, `VoteTests.ATieGoesToTheSecondChoice`, `VoteTests.TivitVotesTwiceAndEachVoteCounts`, `VoteTests.CouncilsJudgmentExilesEverythingTiedForTheMost`, `SeldomSentencesTests.ElrondTakesACreatureForEachFellowshipVoteAndThenGivesCounters`, `SeldomSentencesTests.ModelOfUnityLetsThoseScryWhoVotedAlike` |
| 701.39, 701.56 | Bolster and time travel | Tested | `SmallFamilyTests.OnlyTheWeakestCreatureCanBeBolstered`, `SmallFamilyTests.TimeTravelAddsATimeCounter`, `SeldomSentencesTests.OptimusPrimeBolstersAndComesBackConverted` |
| 701.42, 713 | Meld | Tested | `CraftAndMeldTests.TwoCardsBecomeOnePermanentAtTheEndStep`, `CraftAndMeldTests.NothingHappensWithoutTheOtherCardOrWithOneOfAnotherPlayer`, `CraftAndMeldTests.BothCardsGoWhereTheMeldedPermanentGoes`, `CraftAndMeldTests.AMeldedCommanderIsStillTheCommander` |
| 701.44 | Explore | Tested | `RealWordingTests.AMapExploresAndFindsALand` |
| 701.53 | Incubate | Tested | `TailFamilyTests.AnIncubatorTransformsIntoAnArtifactCreature` |
| 701.54 | The Ring tempts you | Tested | `RulesMechanicTests.TheRingBearerIsLegendaryAndHardToBlock`, `RulesMechanicTests.TheRingGetsBetterEachTime`, `RulesMechanicTests.WhoeverBlocksTheRingBearerIsSacrificedAtEndOfCombat`, `RulesMechanicTests.ACreatureThatChangesControllerNoLongerCarriesTheRing`, `RulesMechanicTests.TheRingTemptsYouEvenWithoutCreatures` |
| 701.55 | Villainous choices, also of something impossible | Tested | `WiderWordsTests.WhoFacesAVillainousChoiceDecides`, `ImpossibleChoiceTests.AVillainousChoiceCanBeSomethingImpossible` |
| 701.60 | Suspect | Tested | `WiderWordsTests.ASuspectedCreatureHasMenaceAndCannotBlock`, `WiderWordsTests.TheCaseIsSolvedWithoutASuspectedSkeleton` |
| 701.63, 701.70 | Endure and recruit | Tested | `TailFamilyTests.EndureIsCountersOrASpirit`, `TailFamilyTests.RecruitGivesASoldierOnlyForANonlandCard` |
| 701.65, 701.66 | Airbend and earthbend, and what triggers on them | Tested | `RulesMechanicTests.AnAirbentCardCanBeCastForTwo`, `RulesMechanicTests.AnEarthbentLandComesBackWhenItDies`, `MoreMiddleWordsTests.AvatarAangDrawsForEachWayToBend`, `MoreMiddleWordsTests.AvatarAangLooksAtTheWholeTurn`, `MoreMiddleWordsTests.NothingIsBentWithoutAnObject`, `MoreMiddleWordsTests.SeveralAirbentTogetherAreOneTime`, `MoreMiddleWordsTests.ALandThatIsGoneIsNotEarthbent` |
| 701.37 | Monstrosity | Tested | `MechanicFamilyTests.ACreatureBecomesMonstrousOnlyOnce`, `MechanicFamilyTests.MonstrosityXCreatesXTokensOfThatSize` |
| 701.43 | Exert, which is no triggered ability | Tested, see "Known differences" | `SeldomSentencesTests.ExertIsNoTriggeredAbilityThatKohCouldHave` |
| 701.40, 701.58, 701.62 | Manifest, cloak and manifest dread | Tested, cloak only through the same code | `FaceDownTests.AManifestedCreatureCanBeTurnedUpForItsManaCostAndALandCannot`, `FaceDownTests.ManifestDreadPutsOneCardDownAndTheOtherIntoTheGraveyard` |
| 701.71 | Empower Jace | Tested | `LateFamilyTests.EmpowerMakesAJaceAndThenStrengthensIt`, `SeldomSentencesTests.JaceRealitySculptorEmpowersAndEmptiesLibraries` |
| 701.67 | Waterbend | Tested | `RareRulesTests.HelpersOfWaterbendingPayOnlyForThat`, `MoreMiddleWordsTests.EveryWaterbendCostIsWaterbending`, `MoreMiddleWordsTests.HelpersOfWaterbendingDoNotChangeThatItIsWaterbending` |
| 701 | All other keyword actions, such as venturing | Partly: investigate, amass, adapt, connive and support work, without tests in this list | |
| 702.2 | Deathtouch | Tested | `CombatKeywordTests.DeathtouchKillsAnythingThatCanBeDestroyed`, `RulesCombatTests.DeathtouchOnlyMattersUntilTheNextCheck`, `RulesInteractionTests.DeathtouchAlsoWorksWhenDamageBecomesCounters` |
| 702.4, 702.7 | Double strike and first strike | Tested | `CombatKeywordTests.FirstStrikeKillsABlockerBeforeItStrikesBack`, `CombatKeywordTests.DoubleStrikeDealsDamageTwice`, `CombatKeywordTests.DoubleStrikeAgainstABlockerThatDiesInBetween` |
| 702.9, 702.13, 702.14, 702.17, 702.28, 702.31, 702.36, 702.118 | Flying, intimidate, landwalk, reach, shadow, horsemanship, fear, skulk | Tested | `RulesCombatTests.EvasionDecidesWhoCanBlock` |
| 702.11, 702.18 | Hexproof and shroud on permanents | Tested | `CombatKeywordTests.HexproofAndShroudLimitWhoCanTarget`, `RemainingWordsTests.NowhereToRunSwitchesHexproofAndWardOff`, `RulingTests8201To9300.HexproofFromAbilitiesDoesNotStopASpell` |
| 702.11, 702.16, 702.18 | Hexproof, protection and shroud on players | Tested | `RealEffectTests.TheMeritOfTheOneRingIsProtection`, `RemainingWordsTests.SerrasEmissaryProtectsThePlayerToo` |
| 702.12 | Indestructible | Tested | `StateBasedActionTests.LethalDamageDestroysUnlessIndestructible`, `RulesCombatTests.DamageStaysWhenIndestructibleEnds` |
| 702.15 | Lifelink | Tested | `CombatKeywordTests.LifelinkSavesAPlayerWhoWouldDieFromTheSameCombat`, `RulesCombatTests.SeveralInstancesOfLifelinkCountOnce` |
| 702.16 | Protection of permanents | Tested | `CombatKeywordTests.ProtectionStopsBlocksDamageAndTargets`, `PermanentTests.ProtectionMakesAnAuraFallOff` |
| 702.16 | Protection that does not remove some Auras | Tested | `RulingTests7001To8200.SpectraWardKeepsAuras`, `ThirdSharedWordsTests.FlickeringWardStillRemovesOtherWhiteAuras`, `ThirdSharedWordsTests.BenevolentBlessingKeepsOnlyYourAuras`, `ThirdSharedWordsTests.SpectraWardKeepsAurasButNoColoredEquipment` |
| 702.54 | Bloodthirst, also with X | Tested | `SeldomWordsTests.IndoraptorAsksForACreatureOrDealsDamage`, `MoreMiddleWordsTests.TwinsOfDiscordGiveBloodthirst` |
| 702.24 | Cumulative upkeep that is something to do | Tested | `ThirdSharedWordsTests.BraidOfFireGivesOneManaMoreEachTurn`, `ThirdSharedWordsTests.PhyrexianSoulgorgerEatsAsManyCreaturesAsItHasAge`, `SeldomSentencesTests.KarplusanMinotaurFlipsForEachAgeCounter` |
| 702.25, 702.70 | Flanking and poisonous | Tested | `MiddleWordsTests.FlankingWeakensABlockerWithoutIt`, `MiddleWordsTests.PoisonousGivesThatManyCountersHoweverMuchDamageItIs` |
| 702.57 | Forecast | Tested | `RareRulesTests.ForecastWorksFromTheHandOnceInYourUpkeep` |
| 702.72 | Champion | Tested | `RareRulesTests.AChampionedCardIsAwayUntilTheChampionLeaves`, `RareRulesTests.WithoutAnotherOneItIsSacrificed`, `RareRulesTests.ProphetsTakeATurnForAMerfolk` |
| 702.76 | Prowl | Tested | `MiddleWordsTests.HuntingVelociraptorGivesDinosaursProwl`, `MiddleWordsTests.NotoriousThrongCountsDamageAndTakesATurnOnlyForItsProwlCost` |
| 702.112 | Renown | Tested | `MiddleWordsTests.AragornGivesRenownOnlyWhileTheyAttack` |
| 702 | Keywords with a cost that a card gives to other spells and cards | Tested | `MiddleWordsTests.HatcherySliverCopiesOtherSlivers`, `MiddleWordsTests.AshlingGivesEvokeAndCopiesWhatWasSacrificed`, `MiddleWordsTests.TannukGivesArtifactsAndRedCreaturesWarp`, `MiddleWordsTests.DreamDevourerForetellsForLess`, `MiddleWordsTests.SatoruGivesNinjutsuAndLooksOnce` |
| 702.77 | Reinforce | Tested | `ThirdSharedWordsTests.ReinforceXPutsXCountersFromTheHand` |
| 702.19 | Trample | Tested, see "Known differences" | `CombatKeywordTests.TrampleSendsOnlyTheExcessThrough`, `CombatKeywordTests.TrampleGoesOnToTheAttackedPlaneswalker`, `RulesCombatTests.TrampleAndDeathtouchNeedOnlyOneDamagePerBlocker`, `RulesCombatTests.TrampleCountsDamageThatTheBlockerAlreadyHas`, `RulesCombatTests.TrampleIgnoresThatTheBlockerIsProtectedOrIndestructible`, `RulesCombatTests.ATramplerWhoseBlockerIsGoneDealsAllItsDamage`, `BlockSeveralTests.TrampleCountsWhatOthersDealToTheSameBlocker`, `BlockSeveralTests.TheDivisionOfOneAttackerCountsForTheNext` |
| 702.19c, 702.19e | Trample over planeswalkers | Tested | `SeldomSentencesTests.ThrastaDealsWhatThePlaneswalkerDoesNotNeedToItsController`, `SeldomSentencesTests.ThrastaCountsWhatOthersDealToThePlaneswalker`, `SeldomSentencesTests.ThrastaTramplesOverABlockerAndThePlaneswalker`, `SeldomSentencesTests.ThrastaHitsThePlayerWhenThePlaneswalkerIsGone`, `SeldomSentencesTests.ThrastaCountsTheLoyaltyOfAPlaneswalkerThatIsACreature` |
| 702.20 | Vigilance | Tested | `RulesCombatTests.VigilanceLostAfterAttackingDoesNotTap` |
| 702.21 | Ward | Tested | `CombatKeywordTests.WardCountersUnlessItsCostIsPaid`, `CombatKeywordTests.WardCanCostLifeAndIgnoresItsOwnController`, `RulesSpellTests.EachInstanceOfWardTriggers` |
| 702.29, 702.33, 702.96 | Cycling, kicker, overload | Tested | `TriggerTests.CyclingWorksFromTheHand`, `CostTests.KickerIsOptionalAndRemembered`, `StapleCardTests.OverloadedCyclonicRiftReturnsEverythingOfTheOthers`, `WiderWordsTests.WindsOfAbandonGivesLandsForWhatItTakes`, `WiderWordsTests.CounterfluxCountersOnlyTheSpellsOfOthers` |
| 702.34, 702.74 | Flashback and evoke | Tested | `AlternativeCostTests.FlashbackWorksOnceFromTheGraveyard`, `AlternativeCostTests.ACounteredFlashbackSpellIsExiledToo`, `AlternativeCostTests.EvokeSacrificesTheCreatureButKeepsTheCards` |
| 702.73 | Changeling | Tested | `CreatureTypeTests.AChangelingIsEveryCreatureTypeInEveryZone` |
| 702.80, 702.90, 702.164 | Wither, infect, toxic | Tested | `CombatKeywordTests.InfectGivesPoisonToPlayersAndCountersToCreatures`, `RulesCombatTests.ToxicAddsPoisonToTheNormalDamage`, `SeldomSentencesTests.SpinerockTyrantCopiesASpellAndBothWither` |
| 702.111 | Menace | Tested | `CombatTests.FlyingAndMenaceRestrictBlocks` |
| 702.41, 702.86, 702.101, 702.108, 702.135 | Affinity for artifacts, annihilator, extort, prowess, afterlife | Tested | `RulesInteractionTests.AffinityCountsYourArtifacts`, `RulesInteractionTests.AnnihilatorMakesTheAttackedPlayerSacrifice`, `RulesInteractionTests.ExtortTakesOneLifeFromEachOpponent`, `RulesInteractionTests.ProwessTriggersForNoncreatureSpellsOnly`, `RulesInteractionTests.AfterlifeLeavesFlyingSpirits` |
| 702.51, 702.66, 702.126 | Convoke, delve and improvise | Tested | `RealCostTests.ConvokeTapsCreaturesForTheirColorOrGenericMana`, `RealCostTests.DelvePaysGenericManaWithTheGraveyard`, `RealKeywordTests.ImproviseTapsArtifacts`, `RemainingWordsTests.LethalSchemeLetsTheHelpersConnive` |
| 702.40, 702.85 | Storm and cascade | Tested | `SpellCopyTests.StormCountsTheSpellsBeforeIt`, `SpellCopyTests.CascadeCastsACheaperCardAndBottomsTheRest`, `WordingFamilyTests.MaelstromNexusGivesCascadeToTheFirstSpell`, `RemainingWordsTests.ZhulodokCascadesTwiceForLargeColorlessSpells`, `MoreMiddleWordsTests.StormBelongsToWhoeverCastTheSpellThatWasTaken` |
| 702.69 | Gravestorm | Tested | `SeldomSentencesTests.OminousHarvestHasGravestorm` |
| 702.113 | Awaken | Tested | `SeldomSentencesTests.PartTheWaterveilAlsoWakesALand` |
| 702.154 | Enlist, asked when the trigger resolves | Tested | `SeldomSentencesTests.EnlistAddsThePowerOfTheTappedCreature` |
| 702.61 | Split second | Tested | `WordingFamilyTests.SamutGivesSplitSecond`, `MoreMiddleWordsTests.ShadowGivesSplitSecondForArtifactMana`, `MoreMiddleWordsTests.SplitSecondAllowsSpecialActions` |
| 702.26 | Phasing out | Tested | `RealEffectTests.TeferisProtectionPhasesOutUntilTheNextTurn`, `RealEffectTests.PhasingOutDoesNotTriggerAnything`, `MoreMiddleWordsTests.KaitoHidesInHisFirstTurn` |
| 702.26k | What is phased out leaves with its owner | Tested | `MoreMiddleWordsTests.OutOfTimeOfAPlayerWhoLeavesGivesBackOnlyTheOthers` |
| 702.24, 702.30, 702.88 | Cumulative upkeep, echo and rebound | Tested | `RealKeywordTests.CumulativeUpkeepGrows`, `RealKeywordTests.EchoIsPaidOnce`, `RealKeywordTests.ReboundCastsTheSpellAgainInTheNextUpkeep`, `SeldomSentencesTests.NarsetGivesReboundToTheNextSpellFromTheHand`, `SeldomSentencesTests.NarsetDoesNotReboundASpellThatExilesItself`, `MoreMiddleWordsTests.ReboundIsOnlyForWhoeverHasCastTheSpell` |
| 702.53, 702.83, 702.116 | Transmute, exalted and myriad | Tested | `RealKeywordTests.TransmuteFindsTheSameManaValue`, `RealEffectTests.ExaltedOnlyCountsALoneAttacker`, `RealKeywordTests.MyriadMakesAttackersForTheOtherOpponents`, `RulingTests7001To8200.WyrmsCrossingPatrolSendsItsCopies` |
| 702.75 | Hideaway | Tested | `RealZoneTests.MosswortBridgePlaysTheHiddenCardWithEnoughPower` |
| 702.81, 702.133, 702.138 | Retrace, jump-start and escape | Tested | `RealZoneTests.EveryWayToCastFromTheGraveyardIsOffered`, `SeldomSentencesTests.NethergoyfEscapesForFourCardTypes` |
| 702.89 | Umbra armor | Tested | `RealZoneTests.UmbraArmorSavesTheCreatureFromDamageAndDestruction`, `SeldomSentencesTests.DogUmbraDependsOnWhoControlsTheCreature` |
| 702.49 | Ninjutsu and commander ninjutsu | Tested | `RulesMechanicTests.ANinjaTakesThePlaceOfAnUnblockedAttacker`, `RulesMechanicTests.ABlockedAttackerCannotBeReturnedForNinjutsu`, `ThirdSharedWordsTests.ThousandFacedShadowCopiesAnotherAttackerAfterNinjutsu` |
| 702.62 | Suspend, also when a card gains it, and what else removes its last counter | Tested | `RulesMechanicTests.ASuspendedSpellIsCastWhenTheLastCounterIsGone`, `RulesMechanicTests.ASuspendedCreatureHasHaste`, `RulesGapTests.TheLastTimeCounterMayBeRemovedByAnything`, `RulesGapTests.ASuspendedCardThatIsNotPlayedStaysInExile`, `RulesGapTests.ACreatureThatGainsSuspendComesBackWithHaste`, `RulesGapTests.DelaySuspendsTheCounteredSpell`, `RulesGapTests.DelayDoesNothingToACommanderThatGoesToTheCommandZone`, `RulesGapTests.TaigamCopiesTheSpellAndSuspendsIt`, `RulesGapTests.JhoiraSuspendsACardFromTheHand`, `RulesGapTests.ThePartingOfTheWaysSuspendsByManaValue`, `RulesGapTests.AbilitiesOfASuspendedCardWorkInExile`, `MoreMiddleWordsTests.SuspendingNeedsTheTimeAndTheRightToCast` |
| 702.63 | Vanishing | Tested | `RulesGapTests.VanishingEndsWithTheLastCounterHoweverItIsRemoved`, `RulesGapTests.FleshDuplicateOnlyGainsVanishingWhenTheOriginalHasNone` |
| 702.94 | Miracle, which you may keep hidden | Tested | `RulesMechanicTests.MiracleWorksForTheFirstCardOfATurnOnly`, `RulesGapTests.ACardWithMiracleCanStayHidden`, `RulesGapTests.MiracleIsAskedInTheMiddleOfASpellThatDrawsMore`, `MoreMiddleWordsTests.EntreatTheAngelsChoosesXForItsMiracleCost`, `MoreMiddleWordsTests.MiracleWithXForAnEnchantmentThatHasItFromAminatou` |
| 702.120, 702.172, 702.183 | Escalate, spree and tiered | Tested | `RulesMechanicTests.EscalateCostsMoreForEachFurtherMode`, `RulesMechanicTests.EachSpreeModeCostsItsOwnMana`, `RulesMechanicTests.TieredChoosesExactlyOneCost` |
| 702.131 | Ascend and the city's blessing | Tested | `RulesMechanicTests.TheCitysBlessingComesWithTenPermanentsAndStays`, `RulesMechanicTests.TheCitysBlessingNeedsAPermanentWithAscend` |
| 702.141 | Encore | Tested | `RulesMechanicTests.EncoreAttacksEachOpponentOnce` |
| 702.143, 702.170 | Foretell and plot | Tested | `RulesMechanicTests.AForetoldCardIsHiddenAndCastOnALaterTurn`, `RulesMechanicTests.ForetellIsOnlyPossibleInYourOwnTurn`, `RulesMechanicTests.APlottedCardIsFreeOnALaterTurn`, `MoreMiddleWordsTests.ForetellCostWithXThatDreamDevourerMakesCheaper`, `MoreMiddleWordsTests.FblthpPlotsTheTopCardForItsManaCost`, `MoreMiddleWordsTests.DocAurlockMakesOnlyPlottingFromTheHandCheaper` |
| 702.143d | What becomes foretold in exile | Tested | `SeldomSentencesTests.TheForetoldSoldierIsForetoldWhenItDealsDamage`, `SeldomSentencesTests.OnlyTheOwnerCastsTheForetoldSoldier`, `SeldomSentencesTests.ACopyOfTheForetoldSoldierIsExiledButCannotBeCast` |
| 702.147, 702.151 | Decayed and reconfigure | Tested | `RulesMechanicTests.ADecayedCreatureCannotBlockAndIsSacrificedAfterAttacking`, `RulesMechanicTests.AReconfiguredEquipmentIsNoCreatureWhileAttached` |
| 702.161, 702.162 | Living metal, and More Than Meets the Eye | Tested | `SeldomSentencesTests.OptimusPrimeCanBeCastConverted`, `SeldomSentencesTests.RatchetConvertsOnceWhenArtifactsAreDestroyed` |
| 702.167 | Craft | Tested | `CraftAndMeldTests.CraftNeedsItsMaterialsAndAMainPhase`, `CraftAndMeldTests.TheCaptainNeedsOneOfEach`, `CraftAndMeldTests.WretchedBonemassIsWhatItWasMadeOf`, `SeldomSentencesTests.MarketGnomeIsPaidForWhenItDiesOrIsUsedForCraft` |
| 702.174 | Gift, for an opponent who is chosen while the spell is cast | Tested | `RareRulesTests.ACopyKeepsTheGiftAndWhoHasLeftGetsNone`, `RulesMechanicTests.APromisedGiftChangesTheSpellAndGoesToAnOpponent`, `RulesMechanicTests.WithoutAPromiseNobodyGetsAGift`, `PlainWordsTests.ScrapshooterDestroysOnlyWithTheGift` |
| 702.176 | Impending | Tested | `RulesMechanicTests.AnImpendingCreatureWaitsForItsCounters` |
| 702.190 | Sneak, also for cards in a graveyard and with a permission to play the card | Tested | `MoreMiddleWordsTests.NinjaTeenCastsCreaturesFromTheGraveyardWithSneak`, `MoreMiddleWordsTests.NinjaTeenNeedsAnUnblockedAttackerAndTheThirdLevel`, `MoreMiddleWordsTests.SneakAlsoWorksWithAPermissionToPlayTheCard` |
| 702.177 | Exhaust, except on mana abilities | Tested | `PlaytestTests.ExhaustWorksOnceForEachObject` |
| 702.178, 702.179 | Max speed and start your engines! | Tested | `RulesMechanicTests.SpeedGoesUpOncePerTurnOfYourOwn` |
| 702.192 | Paradigm | Tested | `SmallFamilyTests.ParadigmOffersACopyInEveryFirstMainPhase` |
| 702.189 | Firebending | Tested | `RulesMechanicTests.FirebendingManaLastsUntilEndOfCombat`, `MoreMiddleWordsTests.FirebendingWithoutManaIsStillFirebending` |
| 702.33 | Multikicker, and kicker with X | Tested | `MechanicFamilyTests.MultikickerCanBePaidSeveralTimes`, `MechanicFamilyTests.KickerWithXCostsAsMuchAsYouChoose` |
| 400.7k, 702.35 | Madness. A card that was not cast is still the discarded card | Tested | `MechanicFamilyTests.AMadCardCanBeCastWhenItIsDiscarded`, `MechanicFamilyTests.AMadCardThatIsNotCastGoesToTheGraveyard`, `SeldomSentencesTests.FloorboardsAndStarnheimUseTheXOfTheOtherCost`, `MovedElsewhereTests.NecropotenceExilesACardWithMadnessOnlyFromTheGraveyard`, `MovedElsewhereTests.ConspiracyTheoristFindsWhatWasNotCastForMadness` |
| 702.37, 702.168 | Morph, megamorph and disguise | Tested | `FaceDownTests.MegamorphAddsACounter`, `FaceDownTests.ADisguisedCreatureHasWardUntilItIsTurned`, `SeldomSentencesTests.VesuvanShapeshifterIsACopyUntilItIsTurnedFaceDown`, `SeldomSentencesTests.ACopyOfVesuvanShapeshifterHasNoMorphOnceItIsFaceDown` |
| 702.42, 702.56 | Entwine and replicate | Tested | `MechanicFamilyTests.EntwineChoosesBothModes`, `MechanicFamilyTests.ReplicateCopiesTheSpellWithNewTargets`, `SeldomSentencesTests.ExterminateIsCopiedForEachDalek` |
| 702.47 | Splice onto Arcane | Tested | `StapleGapTests.DesperateRitualIsSplicedAndStaysInTheHand` |
| 702.44 | Sunburst | Tested | `MechanicFamilyTests.SunburstCountsTheColorsOfTheManaSpent` |
| 702.52 | Dredge | Tested | `DrawTests.ADredgedCardCanBringTheNextOne`, `MechanicFamilyTests.DredgeReplacesADraw`, `MechanicFamilyTests.DredgeNeedsEnoughCardsInTheLibrary`, `SeldomSentencesTests.ConnivingWithADredgedCardCanDiscardIt`, `MovedElsewhereTests.DredgingIsMilling` |
| 702.58 | Graft | Tested | `WiderWordsTests.GraftMovesACounterToANewCreature` |
| 702.82, 702.110 | Devour and exploit | Tested | `WiderWordsTests.LandsCanBeDevouredWhereItSaysSo`, `MechanicFamilyTests.DevourGivesCountersForEachCreatureAsItEnters`, `MechanicFamilyTests.ExploitIsAboutSacrificingAndDoesNothingWithoutIt`, `WholeSceneTests.DragonBroodmothersTokenDevours` |
| 702.119 | Emerge | Tested | `MechanicFamilyTests.EmergeCostsLessByTheManaValueOfTheSacrifice` |
| 702.127, 702.146 | Aftermath and disturb | Tested | `MechanicFamilyTests.AftermathIsOnlyCastFromTheGraveyard`, `MechanicFamilyTests.DisturbReturnsTheOtherFaceAndExilesItAfterwards` |
| 702.144, 702.153, 702.157 | Demonstrate, casualty and squad | Tested | `MechanicFamilyTests.DemonstrateGivesACopyToYouAndAnOpponent`, `MechanicFamilyTests.CasualtyCopiesTheSpellForASacrifice`, `MechanicFamilyTests.SquadCreatesATokenForEachPayment`, `SeldomSentencesTests.ObNixilisTheAdversaryIsCopiedWithTheLoyaltyThatWasChosen`, `SeldomSentencesTests.ObNixilisTheAdversaryLetsYouChooseLessThanThePower` |
| 702.145, 732 | Daybound, nightbound, and day and night | Tested | `MechanicFamilyTests.ItBecomesNightWhenNobodyCastASpellAndDayAfterTwoSpells`, `MechanicFamilyTests.AWerewolfThatEntersAtNightShowsItsOtherSide` |
| 702.155, 702.156 | Read ahead and ravenous | Tested | `MechanicFamilyTests.ReadAheadStartsWithTheChosenChapterAndSkipsTheOthers`, `MechanicFamilyTests.RavenousDrawsACardFromFiveOn` |
| 702.171 | Saddle | Tested | `MechanicFamilyTests.AMountHasToBeSaddledForItsBonus` |
| 702.173 | Freerunning | Tested | `SeldomSentencesTests.FreerunningNeedsDamageByAnAssassinOrACommander` |
| 702.180, 702.187 | Harmonize and mayhem | Tested | `MechanicFamilyTests.HarmonizeIsCheaperByThePowerOfATappedCreature`, `MechanicFamilyTests.MayhemNeedsACardThatWasDiscardedThisTurn` |
| 702.103 | Bestow | Tested | `AlternateFaceTests.ABestowedCreatureIsAnAuraAndABonus`, `AlternateFaceTests.ItBecomesACreatureWhenItsHostDies`, `AlternateFaceTests.ItBecomesACreatureWhenItsTargetIsGoneBeforeItArrives` |
| 702.148 | Cleave | Tested | `AlternateFaceTests.WashAwayNeedsCleaveForASpellFromTheHand`, `AlternateFaceTests.DigUpFindsAnyCardOnlyWithCleave` |
| 702.160, 718 | Prototype | Tested | `AlternateFaceTests.APrototypeIsSmallerColoredAndKeepsItsAbilities`, `AlternateFaceTests.APrototypeIsTheWholeCardAgainElsewhere`, `SeldomSentencesTests.HulkingMetamorphKeepsItsOwnSize` |
| 702.165 | Backup | Tested | `AlternateFaceTests.BackupLendsTheAbilitiesBelowToAnotherCreature`, `AlternateFaceTests.BackupOnItselfOnlyAddsTheCounter` |
| 702.97 | Scavenge | Tested | `RulingTests8201To9300.ScavengeCountsThePowerInTheGraveyard` |
| 702.95 | Soulbond | Tested | `LateFamilyTests.SoulbondPairsTwoCreaturesUntilOneLeaves`, `LateFamilyTests.APairedCreatureCannotBePairedAgain`, `LateFamilyTests.APairEndsWhenAnotherPlayerTakesOneOfThem`, `SeldomSentencesTests.MiragePhalanxCopiesBothOfThePair` |
| 702.60 | Ripple | Tested | `BroadWordsTests.ThrummingStoneLetsSpellsRipple` |
| 702.87, 711 | Level up and leveler cards | Tested | `LevelCipherCompanionTests.JoragaTreespeakerGrowsWithItsLevels`, `LevelCipherCompanionTests.LevelsSetTheBasePowerAndToughness`, `LevelCipherCompanionTests.LevelUpIsOnlyPossibleAsASorcery` |
| 702.99 | Cipher | Tested | `LevelCipherCompanionTests.HiddenStringsIsEncodedAndCastAgainAfterDamage`, `LevelCipherCompanionTests.CipherIsAChoiceAndNeedsACreature`, `LevelCipherCompanionTests.ACreatureThatLeavesLosesTheEncodedSpell`, `LevelCipherCompanionTests.WhoControlsTheEncodedCreatureCastsTheCopy` |
| 702 | All other keywords | Partly: some others work without a test of their own, such as buyback, dash, blitz, unearth, embalm, undying, persist, bargain and sneak | |
| 704.3 | Everything is checked at the same time, again and again, and not while something resolves | Tested | `RulesObjectTests.EverythingThatAppliesHappensTogether`, `RulesObjectTests.NothingIsCheckedWhileSomethingResolves` |
| 704.5a to 704.5c | Losing by life, by an empty library, by poison | Tested | `DamagePreventionTests.PhyrexianUnlifeTurnsDamageIntoPoisonOnceLifeIsGone`, `StateBasedActionTests.ZeroLifeLoses`, `StateBasedActionTests.DrawingFromAnEmptyLibraryLosesButAnEmptyLibraryDoesNot`, `StateBasedActionTests.TenPoisonLosesAndNineDoesNot` |
| 704.5d | Tokens outside the battlefield | Tested | `PermanentTests.TokensCeaseToExistOutsideTheBattlefield` |
| 704.5f to 704.5h | Toughness and lethal damage | Tested | `StateBasedActionTests.ZeroToughnessKillsEvenIndestructibleCreatures`, `StateBasedActionTests.LethalDamageDestroysUnlessIndestructible`, `RulesObjectTests.DamageStaysMarkedWhenToughnessShrinksLater`, `SeldomWordsTests.ZilorthaMeasuresDamageByPower` |
| 704.5j | The legend rule | Tested, see "Known differences" | `StateBasedActionTests.LegendRuleLetsTheControllerKeepOne`, `RulesObjectTests.TheLegendRuleLooksAtEachPlayerAlone`, `RulesObjectTests.TheLegendRuleDoesNotDestroy`, `RulesInteractionTests.TheLegendRuleAlsoCountsBorrowedPermanents` |
| 704.5k | The world rule | Tested | `RulesObjectTests.OnlyTheNewestWorldPermanentStays`, `RareRulesTests.WorldPermanentsThatEnterTogetherAllGo` |
| 704.5m to 704.5p | Auras and Equipment on something illegal | Tested | `RulesObjectTests.AnAuraWhoseCreatureStopsMatchingFallsOff`, `RulesObjectTests.AnEquipmentThatBecomesACreatureComesOff` |
| 704.5q | +1/+1 and -1/-1 counters cancel | Tested | `PermanentTests.OppositeCountersCancelInPairs` |
| 704.5z | Roles | Tested | `RulesMechanicTests.ANewerRoleReplacesTheOlderOne` |
| 704.5r, 704.5u | Counter limits, sectors | Missing | |
| 704.5t | A dungeon leaves after its last room | Tested | `DungeonTests.TheLastRoomCompletesTheDungeon` |
| 705, 706 | Flipping coins and rolling dice | Tested | `MechanicFamilyTests.EachWonFlipCounts`, `MechanicFamilyTests.EachDieGivesATokenOrACounter`, `PlainWordsTests.KrarksThumbWinsMoreFlips`, `PlainWordsTests.PlanarChaosAsksTheCoinOfWhoeverCasts`, `ThirdSharedWordsTests.WyllIgnoresTheLowestDie` |
| 706.2 | What changes the result of a die, and "whenever you roll a 6" | Tested | `SeldomSentencesTests.NightShiftChangesOneResultEachTurn`, `SeldomSentencesTests.NightShiftSeesAllDiceAndChangesOnlyOneOfThem`, `SeldomSentencesTests.WhatIsAddedToADieBelongsToTheResult`, `MoreMiddleWordsTests.TheDeckOfManyThingsSubtractsTheHand` |
| 707 | Copies of permanents, when they enter or are tokens | Tested | `CopyTests.CloneBecomesTheCreatureWithItsAbilities`, `CopyTests.ACopyOfACopyKeepsTheExceptions`, `CopyTests.ATokenCanBeACopy`, `SeldomSentencesTests.TheMimeoplasmTakesTwoCreatureCards`, `SeldomSentencesTests.CorruptedShapeshifterIsWhatYouChooseAndCopiesChooseAgain`, `SeldomSentencesTests.ACopyOfAPlainVesuvanShapeshifterChoosesForItself` |
| 707.4, 707.10 | Becoming a copy later, and copies of spells and abilities | Tested | `RealEffectTests.ThespiansStageStaysACopyAndMirageMirrorDoesNot`, `SpellCopyTests.ReverberateCopiesWithANewTarget`, `SpellCopyTests.StrionicResonatorCopiesATrigger`, `MoreMiddleWordsTests.MaliciousAfflictionCopiesItselfAfterADeath`, `MoreMiddleWordsTests.UlalekCopiesSpellsAndAbilities`, `SeldomSentencesTests.ACopyUntilTheEndOfTheTurnEndsBelowTheOneOfTheAegis`, `SeldomSentencesTests.TheAnimusLendsALegendWhatLiesInExile` |
| 707.10 | A copy was not cast, and a copy of a spell that has left the stack is made of what it was last | Tested | `MoreMiddleWordsTests.ACopyWithAddendumWasNotCast`, `MoreMiddleWordsTests.SunkenPalaceAlsoCopiesASpellThatWasCountered`, `MoreMiddleWordsTests.ACopyOfASpellThatHasLeftTheStackHasTheSameSide` |
| 707.10d, 707.10e | Copies for each object that a spell could target, and copies with a given target | Tested | `MoreMiddleWordsTests.ZadaCopiesForEachCreatureThatTheSpellCouldTarget`, `MoreMiddleWordsTests.MirrorwingDragonCopiesForWhoeverCastTheSpell`, `MoreMiddleWordsTests.IvyGetsNoCopyThatCannotTargetHer`, `MoreMiddleWordsTests.FrontlineHeroismCopiesForItsNewSoldier` |
| 707.12, 707.13 | Casting a copy of a card, also of one that is not in the game | Tested | `SeldomSentencesTests.KefnetCopiesTheFirstInstantOrSorceryYouDrawEachTurn`, `SeldomSentencesTests.ACopyFromKefnetThatIsNotCastIsGone`, `SeldomSentencesTests.JacobFryeCastsACopyOfAnAssassinCard`, `SeldomSentencesTests.GarthCastsFamousCards`, `SeldomSentencesTests.GarthMakesADragonOnlyForWhoControlsHim` |
| 708 | Face-down spells and permanents | Tested, see "Known differences" | `FaceDownTests.AMorphIsCastFaceDownAsATwoTwoWithoutAnything`, `FaceDownTests.TurningItFaceUpUsesNoStackAndTriggers`, `FaceDownTests.ItHasNoMorphCostWhenItWouldLoseItsAbilitiesFaceUp`, `FaceDownTests.AManifestedCreatureCanBeTurnedUpWithoutItsAbilities`, `FaceDownTests.AFaceDownCreatureThatDiesIsShownAndItsOwnAbilityDoesNothing`, `FaceDownTests.OnlyItsControllerSeesWhichCardItIs`, `FaceDownTests.HoodedHydraGetsItsCountersWhenTurnedUp`, `FaceDownTests.ALandWithMorphIsACreatureOnlyWhileItIsFaceDown`, `SeldomSentencesTests.EtrataCloaksAndTurnsUpOrCastsWhatIsUnderneath` |
| 709 | Split cards and fuse | Tested | `PermanentTests.SplitCardsWithFuseCanDoBoth` |
| 709.5 | Rooms, and locking and unlocking their doors | Tested, see "Known differences" | `MechanicFamilyTests.ARoomEntersWithTheDoorThatWasCastAndTheOtherOneCanBeUnlocked`, `MechanicFamilyTests.ALockedDoorDoesNothing`, `SeldomSentencesTests.MarinaTakesEnchantmentsAndTurnsKeys` |
| 717 | Class cards | Tested | `RealZoneTests.ClassesGainTheirAbilitiesLevelByLevel` |
| 710 | Flip cards | Tested | `RulesGapTests.RuneTailIsFlippedForGood` |
| 719 | Attraction cards | Missing | |
| 702.169, 720 | Case cards | Tested | `LateFamilyTests.ACaseIsSolvedAtTheEndOfYourTurnAndStaysSolved` |
| 723 | Preparation cards | Tested | `MechanicFamilyTests.APreparedCreatureGivesACopyOfItsSpellOnce` |
| 712 | Double-faced cards | Tested | `StackAndManaTests.ModalCardsCanBePlayedWithEitherFace`, `CopyTests.ATokenCopyOfADoubleFacedCardCanTransform`, `StapleGapTests.EddieBrockTurnsIntoVenom`, `SeldomSentencesTests.HavengulLaboratoryTurnsAroundAfterThreeCluesAndBack` |
| 715 | Sagas, and abilities about their final chapter | Tested | `PermanentTests.ASagaTellsItsChaptersAndEnds`, `RulesObjectTests.ASagaWithoutItsChaptersIsNotSacrificed`, `MiddleWordsTests.NarciCountsTheManaValueOfTheSagaThatEnds`, `MiddleWordsTests.HistoriansBoonMakesAnAngelAtTheEndOfASaga` |
| 716 | Adventures | Tested | `PermanentTests.AnAdventurerGoesOnAnAdventureFirst` |
| 721 | Omens | Tested | `RulesInteractionTests.AnOmenIsShuffledIntoTheLibrary` |
| 722, 702.184 | Station cards | Tested | `RulesMechanicTests.StationMakesASpacecraftACreature`, `RulesMechanicTests.LinesBelowAStationSymbolBelongToIt` |
| 724 | Controlling another player, for a turn, a combat phase or while they search | Tested | `ControlledTurnTests.MindslaverGivesYouTheirWholeNextTurn`, `ControlledTurnTests.TheirOwnCardsAndManaAreUsed`, `ControlledTurnTests.TheLastEffectCounts`, `ControlledTurnTests.ATurnThatIsSkippedDoesNotCount`, `ControlledTurnTests.SecretOfBloodbendingIsOnlyForCombatWithoutTheCost`, `ControlledTurnTests.ItEndsWhenThePlayerWhoDecidesLeaves`, `ControlledTurnTests.TheControlledPlayerCanStillConcede`, `ControlledTurnTests.WhoeverControlsAPlayerSeesWhatTheySee`, `StapleGapTests.OppositionAgentTakesWhatAnOpponentFinds` |
| 725 | Ending the turn or the combat phase | Tested | `SeldomWordsTests.MandateOfPeaceEndsTheCombatPhase`, `CardInteractionTests.TimeStopExilesTheStackAndTheTurnIsOver`, `CardInteractionTests.ATurnThatEndsInCombatDealsNoDamage`, `CardInteractionTests.SundialPutsOffWhatHappensAtTheNextEndStep` |
| 726 | The monarch | Tested | `RulesMechanicTests.TheMonarchDrawsACardInTheirEndStep`, `RulesMechanicTests.CombatDamageToTheMonarchTakesTheCrown`, `RulesMechanicTests.OtherDamageDoesNotTakeTheCrown`, `RulesMechanicTests.TheActivePlayerIsTheMonarchWhenTheMonarchLeaves`, `RulesMechanicTests.TheNextPlayerIsTheMonarchWhenTheActiveMonarchLeaves`, `RulesMechanicTests.QueenMarchesaMakesAssassinsWhenAnOpponentIsTheMonarch`, `RulesMechanicTests.CourtOfGraceMakesAnAngelInsteadForTheMonarch` |
| 727 | The initiative | Tested | `DungeonTests.TakingTheInitiativeEntersUndercityAtOnce`, `DungeonTests.TakingItAgainGoesOnToTheNextRoom`, `DungeonTests.SeveralCreaturesTakeTheInitiativeOnlyOnce`, `DungeonTests.TheInitiativeMovesOnWhenItsPlayerLeaves` |
| 728 | Restarting the game | Tested | `RestartTests.KarnRestartsTheGameWithWhatHeHasExiled`, `RestartTests.ARestartedGameKnowsNothingOfTheOneBefore`, `RestartTests.WhoHasLostStaysOutAndTheRestGoesOn`, `RestartTests.SpellsOnTheStackAndCardsElsewhereGoIntoTheirLibraries` |
| 730 | Subgames | Missing | |
| 702.140, 731 | Mutate and merged permanents | Tested | `MutateTests.TheCardOnTopGivesTheLooksAndBothGiveTheirAbilities`, `MutateTests.WithoutItsTargetItIsAnOrdinaryCreature`, `MutateTests.AllPartsDieTogetherButOnlyOneCreatureDies`, `MutateTests.AllPartsComeBackAsCreaturesOfTheirOwn`, `MutateTests.OnlyTheCommanderAmongThePartsGoesToTheCommandZone`, `MutateTests.ATokenUnderACardIsNoTokenAnyMore` |
| 123, 714 | Stickers, substitute cards | Left out | |

## 8. More than two players

| Rule | What | Status | Tests |
| --- | --- | --- | --- |
| 800.4a | Everything a player owns leaves with them, and what they borrowed goes back | Tested | `StateBasedActionTests.APlayerWhoLosesTakesTheirCardsAlong`, `RulesPlayerTests.BorrowedPermanentsGoBackWhenTheBorrowerLeaves`, `RulesPlayerTests.PermanentsThatEnteredUnderThePlayerWhoLeavesAreExiled`, `RulesPlayerTests.ThePermanentsOfAPlayerWhoLeavesLeaveTheBattlefieldButDoNotDie` |
| 800.4a | The same for the stack | Tested | `StackAndManaTests.TheSpellsOfAPlayerWhoLeavesDisappear`, `RulesPlayerTests.TheSpellsOfAPlayerWhoLeavesInResponseAreGoneButOthersResolve`, `RulesInteractionTests.APlayerWhoLosesDuringTheirOwnSpellStillLetsTheGameGoOn` |
| 800.4c | A permanent that would return to a player who left is exiled | Tested | `RulesPlayerTests.APermanentThatWouldReturnToAPlayerWhoLeftIsExiled` |
| 800.4e | No combat damage to a player who left | Tested | `CombatTests.AttackersOfAPlayerWhoLeavesDealNoDamage`, `RulesPlayerTests.CombatGoesOnWithoutAnAttackedPlayerOrTheAttackingOne` |
| 800.4g, 800.4h | Somebody else makes the choices of a player who left | Partly: the engine takes the last option instead | |
| 800.4j | The turn of a player who left goes on | Tested | `TurnAndPriorityTests.ATurnGoesOnWhenItsPlayerLeaves` |
| 800.4k | Their later turns do not begin | Tested | `RulesPlayerTests.ExtraTurnsOfAPlayerWhoLeftAreSkipped` |
| 800.4m | "Until your next turn" of a player who left | Tested | `RulesPlayerTests.EffectsUntilTheNextTurnOfAPlayerWhoLeftEndWhenThatTurnWouldBegin`, `RulingTests8201To9300.DovinStopsDamageUntilYourNextTurn` |
| 608.2b | A player who left is no legal target | Tested | `RulesPlayerTests.ASpellThatTargetsAPlayerWhoLeftDoesNothing` |
| 806 | Free-for-all | Tested | `FullGameTests.SensibleBotsFinishAGame` |
| 801, 803 to 805, 807 to 811 | Limited range of influence, attacking left or right, teams, Emperor, Two-Headed Giant | Left out | |

## 9. Commander

| Rule | What | Status | Tests |
| --- | --- | --- | --- |
| 903.3 | Who can be a commander | Tested, as a warning | `CommanderValidatorTests.IneligibleCommanderGetsAWarning` |
| 702.124 | Partners and Backgrounds | Tested, as a warning | `CommanderValidatorTests.PartnersCombineTheirColorIdentities`, `CommanderValidatorTests.UnrelatedCommandersGetAPairingWarning`, `CommanderValidatorTests.BackgroundPairsWithChooseABackground` |
| 903.3 | A copy of a commander is not a commander | Tested | `RulesPlayerTests.ACopyOfACommanderIsNotACommander` |
| 903.4, 903.5c | Color identity | Tested | `CommanderValidatorTests.OffColorCardIsAnError`, `StackAndManaTests.CommanderColorManaIsLimitedToTheColorIdentity` |
| 903.5a, 903.5b | 100 cards, one of each | Tested | `CommanderValidatorTests.WrongDeckSizeIsAnError`, `CommanderValidatorTests.DuplicatesAreCountedAcrossPrintings`, `CommanderValidatorTests.AnyBasicLandCanRepeat` |
| 903.8 | Commander tax | Tested | `StackAndManaTests.EachPartnerHasItsOwnCommanderTax`, `StackAndManaTests.ACommanderCastFromTheHandCostsNoTax`, `RulesPlayerTests.CommanderTaxAlsoCountsCastsThatWereCountered`, `RulesPlayerTests.ReductionsAlsoLowerCommanderTax` |
| 903.9a | From a graveyard or exile to the command zone | Tested | `StateBasedActionTests.ACommanderCanReturnToTheCommandZone`, `StateBasedActionTests.ACommanderLeftInTheGraveyardIsNotAskedAboutAgain`, `RulesPlayerTests.ACommanderDiesBeforeItGoesToTheCommandZone` |
| 903.9b | Instead of a hand or library | Tested | `StateBasedActionTests.ACommanderIsAskedAboutBeforeItReachesAHandOrLibrary`, `StateBasedActionTests.DrawingPastACommanderInTheLibraryStillDrawsTheOtherCards`, `MoreMiddleWordsTests.ACommanderThatIsShuffledAwayIsNotOnTop` |
| 903.10a | 21 combat damage by one commander | Tested | `StateBasedActionTests.TwentyOneCombatDamageFromOneCommanderLoses`, `StateBasedActionTests.DamageFromTwoPartnersIsNotAddedUp`, `StateBasedActionTests.OnlyCombatDamageCountsAsCommanderDamage`, `RulesPlayerTests.CommanderDamageCountsAcrossDeathsAndControllers`, `RulesPlayerTests.YourOwnCommanderCanKillYou`, `RulesPlayerTests.InfectFromACommanderIsStillCommanderDamage` |
| 903.11 | Cards from outside the game | Partly: only a companion. Cards that look for others outside the game find none | |
| 702.139 | Companions | Tested | `LevelCipherCompanionTests.LurrusWaitsOutsideTheGameAndComesForThree`, `LevelCipherCompanionTests.ACompanionThatDoesNotFitTheDeckStaysOut`, `LevelCipherCompanionTests.EachCompanionAsksForItsOwnDeck`, `LevelCipherCompanionTests.ACompanionNeedsTheColorsOfTheCommander` |
| 901, 902, 904, 905, 903.12, 903.13 | Planechase, Vanguard, Archenemy, Conspiracy Draft, Brawl, Commander Draft | Left out | |

## Whole games

- `RulesSpellTests.ACastTriggerResolvesBeforeTheSpell` and `RulesSpellTests.ACastTriggerHappensEvenIfTheSpellIsCountered`
  check cast triggers on the stack.
- `RandomGameTests.TheGameStaysValidWhateverPlayersDo` plays 40 games with random legal actions. After every action it checks
  that the game is in a valid state: every card is in exactly one zone, no state-based action is left undone, attachments and
  combat fit the battlefield, and so on.
- `RandomGameTests.TheSameActionsGiveTheSameRandomGame` checks that the same seed and actions give the same game.
- `FullGameTests.RandomPlayNeverBreaksTheGame` and `FullGameTests.SensibleBotsFinishAGame` play the built-in decks.

## Official rulings

Scryfall has the rulings of each card. Those of the 9,300 most played Commander cards were read and compared with what the engine does. About 3,350 checks
of the ones that looked most likely to go wrong are in `RulingTests`, `WiderRulingTests`, `LaterRulingTests`, `FurtherRulingTests`, `LongTailRulingTests` and
`DeepRulingTests` for the first 2,000, in `RulingTests2001To2500`, `RulingTests2501To3000` and `RulingTests3001To3500` for the next, in
`RulingTests3501To4500`, `RulingTests4501To5750`, `RulingTests5751To7000`, `RulingTests7001To8200` and `RulingTests8201To9300` for the rest, and in
`LastCardRulingTests` and `NewCardRulingTests` for cards that were finished later than their neighbors. The rulings of cards after place 9,300 were not read, except for
those that became Full with pull request 83.

`QuietTriggerTests` sets off triggered abilities of cards after place 3,500 that nothing sets off in the usual test games.

## Keeping this up to date

When you add a rule or a test for one, change its line here. New editions of the rules appear about every two months. Their
numbers change, so check them when you move this file to a newer edition.

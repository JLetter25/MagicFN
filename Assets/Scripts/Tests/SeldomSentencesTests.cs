using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Sentences that only a few seldom played cards have, continued from <see cref="SeldomWordsTests"/>: what happens to cards that were looked
    /// at, exiled or named, creatures that attack for others, prices that depend on the game, and planeswalkers and Sagas with their own words.
    /// With the official text of real cards, and what their rulings say.
    /// </summary>
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition TwoFaced(string name) => RealTwoFacedCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Tale => MockDecks.Card("Tale", "{B}", "Sorcery", "Each opponent loses 1 life.");
        private static CardDefinition Murder => MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Hymn => MockDecks.Card("Hymn", "{W}", "Instant", "You gain 3 life.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{3}", "Artifact", "{T}: Add {C}.");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Scry(int n) => MockDecks.Card("Look", "{U}", "Sorcery", $"Scry {n}.");
        private static CardDefinition Chapter => MockDecks.Card("Page", "{U}", "Instant", "Put a lore counter on target enchantment.");
        private static CardDefinition Walker(string type = "Jace") => MockDecks.Card("Walker", "{3}", $"Planeswalker — {type}", "+1: You gain 1 life.", loyalty: 4);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget At(CardInstance card) => TestGame.On(card);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static void AddCounters(TestGame game, CardInstance card, string type, int amount) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, type, amount);

        /// <summary>The first main phase of the first player, with empty hands.</summary>
        private static TestGame Start(int players = 3)
        {
            var game = new TestGame(players).Main();
            EmptyHands(game);
            return game;
        }

        private static void EmptyHands(TestGame game)
        {
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
        }

        /// <summary>Lets everything resolve. Answers with the first of these words that is offered, or with the first answer.</summary>
        private static void Finish(TestGame game, params string[] wanted)
        {
            for (var i = 0; i < 80 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(wanted.Select(w => game.Options.FindIndex(o => o.Contains(w))).Where(n => n >= 0).DefaultIfEmpty(0).First());
            }
        }

        private static bool CanCast(TestGame game, int player, CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
        private static bool CanPlay(TestGame game, int player, CardInstance card) => CanCast(game, player, card) || LegalActionGenerator.GetLegalActions(game.State, player).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId);
        private static bool CanAttack(TestGame game, CardInstance attacker, int player) =>
            LegalActionGenerator.GetPossibleAttacks(game.State, game.State.ActivePlayerId).Any(a => a.AttackerId == attacker.InstanceId && a.Target.PlayerId == player);

        /// <summary>Casts a spell from wherever it is, with the first way that is legal.</summary>
        private static void CastIt(TestGame game, int player, CardInstance card, params GameTarget[] targets)
        {
            var offer = LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().First(a => a.CardId == card.InstanceId);
            game.Submit(new CastSpell(player, card.InstanceId, targets: targets.Length == 0 ? null : targets, faceIndex: offer.FaceIndex));
        }

        // ---------------------------------------------------------------- Drawing, revealing and exiling

        [Test]
        public void KeranosRevealsTheFirstCardOfEachOfYourTurns()
        {
            var game = Start();
            game.Put(0, Real("Keranos, God of Storms"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PutOnTop(0, Bolt);
            game.PutOnTop(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EquivalentTo(new[] { "Forest", "Bolt" }), "A land is one card more. That second card is not revealed.");
            var life = game.Player(1).Life;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PutOnTop(0, Bolt);
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("P1");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(life - 3));
        }

        [Test]
        public void DeepCavernBatGivesTheCardBackToTheHand()
        {
            var game = Start();
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            var bat = game.Cast(0, Real("Deep-Cavern Bat"), "BB");
            Finish(game, "P1", "Bolt");
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Murder, "B", At(bat));
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Hand), "It returns to the zone it was in (610.3).");
        }

        [Test]
        public void IntellectDevourerPlaysWhatItExiledWithManaOfAnyColor()
        {
            var game = Start();
            var mine = game.Put(1, TestGame.Bear, ZoneType.Hand);
            var other = game.Put(2, Bolt, ZoneType.Hand);
            var devourer = game.Resolve(0, Real("Intellect Devourer"), "BBBB");
            Finish(game);
            Assert.That((mine.Zone, other.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "BB");
            Assert.That(CanCast(game, 0, mine), Is.True);
            CastIt(game, 0, mine);
            game.ResolveStack();
            Assert.That((mine.Zone, mine.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.Resolve(0, Murder, "B", At(devourer));
            Assert.That((mine.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand)));
        }

        [Test]
        public void AshiokCastsThreeSpellsOfOpponentsFromExile()
        {
            var game = Start();
            var ashiok = game.Put(0, Real("Ashiok, Nightmare Muse"));
            AddCounters(game, ashiok, CounterType.Loyalty, 5);
            var cards = Enumerable.Range(0, 4).Select(i => game.Put(1 + i % 2, TestGame.Bear, ZoneType.Exile)).ToList();
            game.Use(0, ashiok, "three spells");
            Finish(game, "Cast Bear");
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(3));
            Assert.That(cards.Count(c => c.Zone == ZoneType.Exile), Is.EqualTo(1));
        }

        [Test]
        public void LoamcrafterFaunReturnsOnlyYourOwnCards()
        {
            var game = Start();
            var (mine, theirs) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(1, TestGame.Bear, ZoneType.Graveyard));
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Cast(0, Real("Loamcrafter Faun"), "GGG");
            Finish(game, "Discard Forest", "Bear");
            Assert.That((mine.Zone, theirs.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void UbaMaskExilesDrawsAndLetsEverybodyPlayTheirOwnThatTurn()
        {
            var game = Start();
            game.Put(0, Real("Uba Mask"));
            var land = game.PutOnTop(1, TestGame.Forest);
            game.Main(1);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That((CanPlay(game, 1, land), CanPlay(game, 0, land)), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(game.State.GetPlayer(1).Exile, Does.Contain(land));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanPlay(game, 1, land), Is.False, "It was only for that turn.");
        }

        [Test]
        public void TheRuinousPowersHurtTheOwnerOfASpellThatYouCastThisWay()
        {
            var game = Start(2);
            game.Put(0, Real("The Ruinous Powers"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.PutOnTop(1, TestGame.Bear);
            // The next card is for their draw step, and the one after it for the upkeep of the first player.
            game.PutOnTop(1, TestGame.Forest);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var bear = game.Player(1).Exile.Single(c => c.Name == "Bear");
            game.GiveMana(0, "BB");
            CastIt(game, 0, bear);
            Finish(game);
            Assert.That((game.Player(1).Life, bear.ControllerId), Is.EqualTo((38, 0)));
        }

        [Test]
        public void SkullbriarKeepsItsCountersInTheCommandZone()
        {
            var game = Start();
            var skullbriar = game.Put(0, Real("Skullbriar, the Walking Grave"), isCommander: true);
            AddCounters(game, skullbriar, CounterType.PlusOnePlusOne, 3);
            game.Resolve(0, Murder, "B", At(skullbriar));
            Assert.That(Counters(skullbriar), Is.EqualTo(3));
            Finish(game, "Command zone", "command zone");
            Assert.That((skullbriar.Zone, Counters(skullbriar)), Is.EqualTo((ZoneType.Command, 3)));
            game.GiveMana(0, "BGBG");
            CastIt(game, 0, skullbriar);
            game.ResolveStack();
            Assert.That(skullbriar.Power, Is.EqualTo(4));
            game.Resolve(0, MockDecks.Card("Bounce", "{U}", "Instant", "Return target creature to its owner's hand."), "U", At(skullbriar));
            Finish(game, "Hand", "hand");
            Assert.That(Counters(skullbriar), Is.Zero);
        }

        [Test]
        public void DemonlordBelzenlokGoesOnWhileTheCardsAreExpensive()
        {
            var game = Start();
            foreach (var card in new[] { TestGame.Bear, Creature("Giant", "{4}{G}", 5, 5), TestGame.Forest, Creature("Wurm", "{5}{G}", 6, 6) }) game.PutOnTop(0, card);
            game.Cast(0, Real("Demonlord Belzenlok"), "BBBBBB");
            Finish(game);
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EquivalentTo(new[] { "Wurm", "Giant", "Bear" }));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void EnlightenedConfidantTakesACheapSurveiledCard()
        {
            var game = Start();
            game.Put(0, Real("Enlightened Confidant"));
            game.Resolve(0, Hymn, "W");
            game.PutOnTop(0, Rock);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "graveyard");
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EqualTo(new[] { "Rock" }));
        }

        // ---------------------------------------------------------------- Creatures that attack

        [Test]
        public void RendmawsBirdsAttackSomebodyElseForTheRestOfTheGame()
        {
            var game = Start();
            game.Cast(0, Real("Rendmaw, Creaking Nest"), "BBBBG");
            Finish(game);
            var bird = game.Named(1, "Bird").Single();
            game.Engine.MoveCard(game.Named(2, "Bird").Single(), ZoneType.Exile);
            game.Engine.MoveCard(game.Named(0, "Bird").Single(), ZoneType.Exile);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((CanAttack(game, bird, 0), CanAttack(game, bird, 2)), Is.EqualTo((false, true)));
            game.AssertRejected(new DeclareAttackers(1), "attack");
            game.Attack((bird, At(2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(CanAttack(game, bird, 0), Is.False, "Goad usually ends with the next turn of whoever goaded it.");
        }

        [Test]
        public void MilaAddsLoyaltyWhenAPlaneswalkerIsAttacked()
        {
            var game = Start();
            game.Put(0, TwoFaced("Mila, Crafty Companion"));
            var walkers = new[] { game.Put(0, Walker()), game.Put(0, Walker("Chandra")) };
            var before = walkers.Select(w => w.GetCounters(CounterType.Loyalty)).ToArray();
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bears[0], At(walkers[0])), (bears[1], At(walkers[0])));
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.ResolveStack();
            Assert.That(walkers.Select(w => w.GetCounters(CounterType.Loyalty)), Is.EqualTo(before.Select(n => n + 1)));
        }

        [Test]
        public void EstinienCountsOpponentsHurtByDragonsToo()
        {
            var game = Start();
            var (estinien, dragon) = (game.Put(0, Real("Estinien Varlineau")), game.Put(0, Creature("Wyrm", "{3}", 2, 2, "Dragon")));
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((estinien, At(1)), (dragon, At(2)), (bear, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((2, 38)));
        }

        [Test]
        public void JaceArchitectOfThoughtShrinksAttackersUntilYourNextTurn()
        {
            var game = Start();
            var jace = game.Put(0, Real("Jace, Architect of Thought"));
            var bear = game.Put(1, TestGame.Bear);
            game.Use(0, jace, "Until your next turn");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bear, At(2)));
            game.ResolveStack();
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((1, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bear, At(2)));
            Assert.That(game.State.Stack.Count, Is.Zero);
        }

        [Test]
        public void VraskaDestroysCreaturesThatDealCombatDamageToHer()
        {
            var game = Start();
            var vraska = game.Put(0, Real("Vraska the Unseen"));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.Use(0, vraska, "Until your next turn");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bears[0], At(vraska)), (bears[1], At(0)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(bears.Select(b => b.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void TheAkroanWarTakesTurnsAndHurtsTappedCreatures()
        {
            var game = Start();
            var (bear, wall) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ox", "{3}", 1, 4)));
            var war = game.Cast(0, Real("The Akroan War"), "RRRR");
            Finish(game, "Bear");
            Assert.That(bear.ControllerId, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1), "attack");
            game.Attack((wall, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((war.Zone, bear.ControllerId, wall.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 1, 1)));
        }

        [Test]
        public void CallForAidMayNotBeUsedAgainstThatPlayer()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Call for Aid"), "RRRRR", At(1));
            game.ResolveStack();
            Assert.That(bear.ControllerId, Is.EqualTo(0));
            var altar = game.Put(0, MockDecks.Card("Altar", "{1}", "Artifact", "Sacrifice a creature: You gain 1 life."));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == altar.InstanceId), Is.False);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That((CanAttack(game, bear, 1), CanAttack(game, bear, 2)), Is.EqualTo((false, true)));
        }

        [Test]
        public void ElephantGrassStopsBlackCreaturesAndTaxesOthers()
        {
            var game = Start();
            game.Put(0, Real("Elephant Grass"));
            var (rat, bear) = (game.Put(1, Creature("Rat", "{B}", 1, 1)), game.Put(1, TestGame.Bear));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((CanAttack(game, rat, 0), CanAttack(game, rat, 2)), Is.EqualTo((false, true)));
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "pay {2}");
        }

        [Test]
        public void SuppressorSkyguardHelpsWhenAnotherOpponentIsSpared()
        {
            var game = Start();
            game.Put(0, Real("Suppressor Skyguard"));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bears[0], At(0)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bears[0], At(0)), (bears[1], At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void ArchnemesisGoesToWhoeverAttacksYou()
        {
            var game = Start();
            var aura = game.Resolve(0, Real("Archnemesis"), "BUB", At(1));
            var (bear, theirs) = (game.Put(0, TestGame.Bear), game.Put(2, TestGame.Bear));
            game.Attack((bear, At(1)));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((38, 42, 1)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            game.Attack((theirs, At(0)));
            Finish(game, "Yes");
            Assert.That(aura.AttachedToPlayerId, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Permanents that change

        [Test]
        public void BeornsHospitalityBecomesABearAsLargeAsYourLands()
        {
            var game = Start();
            var bear = game.Put(0, Real("Beorn's Hospitality"));
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Forest);
            game.GiveMana(0, "GGGGGGG");
            game.Use(0, bear, "becomes a Bear");
            game.ResolveStack();
            Assert.That((bear.Power, bear.Toughness, bear.Effective.HasType("Enchantment")), Is.EqualTo((3, 3, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Put(0, TestGame.Forest);
            Assert.That(bear.Power, Is.EqualTo(4), "It lasts, and counts the lands that are there now.");
        }

        [Test]
        public void PucasMischiefExchangesForSomethingThatCostsNoMore()
        {
            var game = Start();
            game.Put(0, Real("Puca's Mischief"));
            var mine = game.Put(0, Rock);
            game.Put(0, Creature("Rat", "{B}", 1, 1));
            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Giant", "{4}{G}", 5, 5)));
            game.Put(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.Options, Has.None.Contains("Rat"), "Nothing could be exchanged for that.");
            game.Say("Rock");
            Assert.That(game.Options, Has.None.Contains("Giant"));
            Finish(game, "Bear", "Yes");
            Assert.That((mine.ControllerId, bear.ControllerId, giant.ControllerId), Is.EqualTo((1, 0, 1)));
        }

        [Test]
        public void ProgenitorMimicMakesACopyEachUpkeepAndTheCopiesDoNot()
        {
            var game = Start();
            game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Progenitor Mimic"), "GGGGGU");
            Finish(game, "Copy Bear");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(3));
        }

        [Test]
        public void SoulstoneSanctuaryStaysACreature()
        {
            var game = Start();
            var land = game.Put(0, Real("Soulstone Sanctuary"));
            game.GiveMana(0, "CCCC");
            game.Use(0, land, "3/3");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((land.IsCreature, land.Effective.HasType("Land"), land.Effective.HasType("Goblin"), land.Power), Is.EqualTo((true, true, true, 3)));
        }

        [Test]
        public void TenzaLooksAtWhoCarriesIt()
        {
            var game = Start();
            var tenza = game.Put(0, Real("Tenza, Godo's Maul"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{R}", "Legendary Creature — Human", "", 2, 2));
            game.GiveMana(0, "C");
            game.Use(0, tenza, "Equip", At(hero));
            game.ResolveStack();
            Assert.That((hero.Power, hero.Toughness, hero.HasKeyword(Keyword.Trample)), Is.EqualTo((5, 5, true)));
        }

        [Test]
        public void VihaanTurnsTreasuresIntoAssassinsThatAreOutlawsWithHaste()
        {
            var game = Start();
            game.Put(0, Real("Vihaan, Goldwaker"));
            game.Resolve(0, MockDecks.Card("Hoard", "{R}", "Sorcery", "Create two Treasure tokens."), "R");
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Yes");
            var treasures = game.Named(0, "Treasure");
            Assert.That(treasures.All(t => t.Power == 3 && t.HasKeyword(Keyword.Haste) && t.Effective.HasType("Treasure")), Is.True);
            game.Attack((treasures[0], At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void IronManArmorFallsOffWhenItBecomesACreature()
        {
            var game = Start();
            var (armor, bear) = (game.Put(0, Real("Iron Man Armor")), game.Put(0, TestGame.Bear));
            game.GiveMana(0, "CCCC");
            game.Use(0, armor, "Equip", At(bear));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(4));
            game.Use(0, armor, "becomes a 0/0");
            game.ResolveStack();
            Assert.That((bear.Power, armor.Power, armor.AttachedToId), Is.EqualTo((2, 1, (int?)null)));
        }

        [Test]
        public void IxidronTurnsNontokenCreaturesFaceDown()
        {
            var game = Start();
            var (mine, theirs) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Giant", "{4}", 5, 5)));
            game.Resolve(0, MockDecks.Card("Call", "{W}", "Sorcery", "Create a 1/1 white Soldier creature token."), "W");
            var ixidron = game.Resolve(0, Real("Ixidron"), "UUUUU");
            Assert.That((mine.IsFaceDown, theirs.IsFaceDown, theirs.Power, ixidron.Power), Is.EqualTo((true, true, 2, 2)));
            Assert.That(game.Named(0, "Soldier").Single().IsFaceDown, Is.False);
        }

        // ---------------------------------------------------------------- Spells that other cards change

        [Test]
        public void ElrondCountsTheCardsThatWereLookedAt()
        {
            var game = Start();
            game.Put(0, Real("Elrond, Master of Healing"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, TestGame.Bear)).ToList();
            game.Cast(0, Scry(2), "U");
            game.ResolveStack();
            Finish(game, "Bear");
            Assert.That(bears.Sum(Counters), Is.EqualTo(2));
            game.Main(1);
            var hand = game.Player(0).Hand.Count;
            game.Cast(1, Murder, "B", At(bears.First(b => Counters(b) > 0)));
            Finish(game, "Yes");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void AvernaKeepsALandFromTheCascade()
        {
            var game = Start();
            game.Put(0, Real("Averna, the Chaos Bloom"));
            game.PutOnTop(0, TestGame.Bear);
            game.PutOnTop(0, TestGame.Forest);
            game.Cast(0, MockDecks.Card("Storm", "{4}{R}", "Sorcery", "Cascade\nDraw a card."), "RRRRR");
            Finish(game, "Yes", "Put", "Forest", "Cast");
            Assert.That((game.Named(0, "Forest").Count(l => l.IsTapped), game.Named(0, "Bear").Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void WillMakesWhiteAndBlueSpellsCheaperByTheLifeYouGained()
        {
            var game = Start();
            var will = game.Put(0, Real("Will, Scion of Peace"));
            game.Resolve(0, Hymn, "W");
            game.Use(0, will, "cost {X} less");
            game.ResolveStack();
            var (angel, giant) = (game.Put(0, Creature("Angel", "{4}{W}", 4, 4), ZoneType.Hand), game.Put(0, Creature("Giant", "{4}{G}", 4, 4), ZoneType.Hand));
            game.GiveMana(0, "W");
            Assert.That((CanCast(game, 0, angel), CanCast(game, 0, giant)), Is.EqualTo((false, false)));
            game.GiveMana(0, "G");
            Assert.That((CanCast(game, 0, angel), CanCast(game, 0, giant)), Is.EqualTo((true, false)));
        }

        [Test]
        public void KazaHelpsOnlyTheNextInstantOrSorcery()
        {
            var game = Start();
            var kaza = game.Put(0, Real("Kaza, Roil Chaser"));
            game.Put(0, Creature("Mage", "{U}", 1, 1, "Wizard"));
            game.Use(0, kaza, "costs {X} less");
            game.ResolveStack();
            var spells = Enumerable.Range(0, 2).Select(_ => game.Put(0, MockDecks.Card("Study", "{2}{U}", "Sorcery", "You gain 1 life."), ZoneType.Hand)).ToList();
            game.GiveMana(0, "U");
            CastIt(game, 0, spells[0]);
            game.ResolveStack();
            game.GiveMana(0, "U");
            Assert.That((game.Player(0).Life, CanCast(game, 0, spells[1])), Is.EqualTo((41, false)));
        }

        [Test]
        public void HenzieGivesBlitzAndCountsCommanderCasts()
        {
            var game = Start();
            game.Put(0, Real("Henzie \"Toolbox\" Torre"));
            var giant = game.Put(0, Creature("Giant", "{4}{G}", 5, 5), ZoneType.Hand);
            game.GiveMana(0, "GGGGG");
            game.Cast(0, giant.Definition, "");
            Finish(game, "Blitz");
            var played = game.Named(0, "Giant").Single();
            Assert.That(played.HasKeyword(Keyword.Haste), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((played.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 2)), "It is sacrificed, and dying draws a card. The other Giant is still in the hand.");
        }

        [Test]
        public void YidrisGivesCascadeToSpellsFromTheHandOnly()
        {
            var game = Start();
            var yidris = game.Put(0, Real("Yidris, Maelstrom Wielder"));
            game.Attack((yidris, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, Rock, "CCC");
            Finish(game, "Cast Bear");
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(1));
        }

        [Test]
        public void AbaddonCascadesUpToTheLifeThatOpponentsLost()
        {
            var game = Start();
            game.Put(0, Real("Abaddon the Despoiler"));
            game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, Rock, "CCC");
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            Finish(game);
            game.Resolve(0, Bolt, "R", At(1));
            game.Cast(0, Rock, "CCC");
            Assert.That(game.State.Stack, Has.Count.EqualTo(2));
            Finish(game, "Cast Bear");
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(1));
        }

        [Test]
        public void JaceReawakenedCopiesSpellsAndWaitsForTheFourthTurn()
        {
            var game = Start();
            var hand = game.Put(0, Real("Jace Reawakened"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            Assert.That(CanCast(game, 0, hand), Is.False);
            var jace = game.Put(0, Real("Jace Reawakened"));
            AddCounters(game, jace, CounterType.Loyalty, 6);
            game.Use(0, jace, "whenever you cast a spell");
            game.ResolveStack();
            game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            for (var i = 0; i < 3; i++) game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "UU");
            Assert.That(CanCast(game, 0, hand), Is.True);
        }

        [Test]
        public void JaceReawakenedPlotsACard()
        {
            var game = Start();
            var jace = game.Put(0, Real("Jace Reawakened"));
            var (bear, giant) = (game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(0, Creature("Giant", "{4}{G}", 5, 5), ZoneType.Hand));
            game.Use(0, jace, "plotted");
            Finish(game, "Bear");
            Assert.That((bear.Zone, giant.Zone, CanCast(game, 0, bear)), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, false)), "Not on the turn it is plotted.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanCast(game, 0, bear), Is.True);
        }

        [Test]
        public void TheTwelfthDoctorGivesDemonstrateToTheFirstSpellFromElsewhere()
        {
            var game = Start();
            var doctor = game.Put(0, Real("The Twelfth Doctor"));
            var study = game.Put(0, MockDecks.Card("Study", "{U}", "Sorcery", "You gain 1 life.\nFlashback {U}"), ZoneType.Graveyard);
            game.GiveMana(0, "U");
            CastIt(game, 0, study);
            Finish(game, "Yes", "Copy", "P1");
            Assert.That((game.Player(0).Life, game.Player(1).Life, Counters(doctor)), Is.EqualTo((42, 41, 1)));
        }

        [Test]
        public void ThassasInterventionCountersUnlessTwiceXIsPaid()
        {
            var game = Start();
            var tale = game.Cast(0, Tale, "B");
            game.Pass();
            game.GiveMana(0, "CCC");
            var spell = game.Put(1, Real("Thassa's Intervention"), ZoneType.Hand);
            game.GiveMana(1, "UUUU");
            game.Submit(new CastSpell(1, spell.InstanceId));
            game.Say("Counter", "2");
            Finish(game, "Pay");
            Assert.That((tale.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)), "Three mana are not enough for {4}.");
        }

        [Test]
        public void DesertionTakesTheCreature()
        {
            var game = Start();
            var bear = game.Cast(0, TestGame.Bear, "GG");
            game.Pass();
            game.Cast(1, Real("Desertion"), "UUUUU", At(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void SplitDecisionCopiesTheSpellOnATie()
        {
            var game = Start(2);
            game.Main(1);
            var bolt = game.Cast(1, Bolt, "R", At(0));
            game.Pass();
            game.Cast(0, Real("Split Decision"), "UU", At(bolt));
            game.ResolveStack();
            game.Say("Denial", "Duplication");
            Finish(game, "P1");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((37, 37)));
        }

        [Test]
        public void DragonsFireUsesThePowerOfTheRevealedDragon()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{4}", 5, 5));
            game.Put(0, Creature("Wyrm", "{5}{R}", 6, 6, "Dragon"), ZoneType.Hand);
            var fire = game.Put(0, Real("Dragon's Fire"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, fire.InstanceId, targets: new[] { At(giant) }));
            Finish(game, "Additional cost", "Wyrm");
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void MirrorwingDragonSpreadsASpellToTheOthers()
        {
            var game = Start();
            var dragon = game.Put(0, Real("Mirrorwing Dragon"));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            var mine = game.Put(0, TestGame.Bear);
            game.Main(1);
            game.Cast(1, MockDecks.Card("Shrink", "{R}", "Instant", "Target creature gets +1/+1 until end of turn."), "R", At(dragon));
            Finish(game);
            Assert.That(bears.Append(mine).Append(dragon).Select(c => c.Power), Is.EqualTo(new[] { 3, 3, 2, 5 }), "Whoever cast it copies it for each other creature they control.");
        }

        [Test]
        public void FrontlineHeroismCopiesTheSpellForTheSoldier()
        {
            var game = Start();
            game.Put(0, Real("Frontline Heroism"));
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, MockDecks.Card("Growth", "{G}", "Instant", "Target creature gets +3/+3 until end of turn."), "G", At(bear));
            Finish(game);
            Assert.That((bear.Power, game.Named(0, "Soldier").Single().Power), Is.EqualTo((5, 4)));
        }

        [Test]
        public void ImodaneHurtsOpponentsWithSpellsThatTargetOneCreature()
        {
            var game = Start();
            game.Put(0, Real("Imodane, the Pyrohammer"));
            var giant = game.Put(1, Creature("Giant", "{4}", 5, 5));
            game.Resolve(0, Bolt, "R", At(giant));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((40, 37, 37)));
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That((game.State.Stack.Count, game.Player(2).Life), Is.EqualTo((0, 37)));
        }

        [Test]
        public void ShikoAndNarsetCopyOrDraw()
        {
            var game = Start();
            game.Put(0, Real("Shiko and Narset, Unified"));
            game.Resolve(0, Tale, "B");
            game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((33, 0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            EmptyHands(game);
            game.Resolve(0, Bolt, "R", At(1));
            game.Cast(0, Hymn, "W");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void DawnsReflectionAddsTwoManaOfAnyColors()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            game.Resolve(0, Real("Dawn's Reflection"), "GGGG", At(land));
            game.Submit(new TapForMana(0, land.InstanceId));
            Finish(game, "{U}{R}", "{U}");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void OnceUponATimeIsFreeOnlyAsTheFirstSpellOfTheGame()
        {
            var game = Start();
            var spells = new[] { game.Put(0, Real("Once Upon a Time"), ZoneType.Hand), game.Put(0, Real("Once Upon a Time"), ZoneType.Hand) };
            Assert.That(CanCast(game, 0, spells[0]), Is.True);
            CastIt(game, 0, spells[0]);
            Finish(game);
            Assert.That(CanCast(game, 0, spells[1]), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanCast(game, 0, spells[1]), Is.False);
        }

        // ---------------------------------------------------------------- Sagas, Rooms, votes and choices of others

        [Test]
        public void BarbaraWrightLetsSagasBeginLater()
        {
            var game = Start();
            game.Put(0, Real("Barbara Wright"));
            var saga = game.Cast(0, Real("Battle for Bretagard"), "GGW");
            game.ResolveStack();
            game.Say("2");
            Finish(game);
            Assert.That((saga.GetCounters("lore"), game.Named(0, "Elf Warrior").Count, game.Named(0, "Human Warrior").Count), Is.EqualTo((2, 1, 0)));
        }

        [Test]
        public void SigurdAddsLoreCountersAndGrowsSomebody()
        {
            var game = Start();
            var (sigurd, bear) = (game.Put(0, Real("Sigurd, Jarl of Ravensthorpe")), game.Put(0, TestGame.Bear));
            var saga = game.Cast(0, Real("Battle for Bretagard"), "GGW");
            Finish(game, "Bear");
            Assert.That(Counters(bear), Is.EqualTo(1), "The Saga enters with a lore counter that its controller puts on it.");
            game.Attack((sigurd, At(1)));
            game.GiveMana(0, "C");
            game.Use(0, sigurd, "lore counter", At(saga));
            Finish(game, "Put", "Bear");
            Assert.That((saga.GetCounters("lore"), Counters(bear)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void FallOfTheFirstCivilizationSparesThreePermanentsOfEach()
        {
            var game = Start(2);
            for (var i = 0; i < 4; i++)
            {
                game.Put(0, TestGame.Bear);
                game.Put(1, TestGame.Bear);
            }
            var land = game.Put(1, TestGame.Forest);
            var saga = game.Put(0, Real("Fall of the First Civilization"));
            for (var i = 0; i < 3; i++) game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            Assert.That((game.Named(0, "Bear").Count, game.Named(1, "Bear").Count, land.Zone), Is.EqualTo((3, 3, ZoneType.Battlefield)));
        }

        [Test]
        public void TheCreationOfAvacynShowsTheCardAndPutsItOntoTheBattlefield()
        {
            var game = Start();
            game.PutOnTop(0, Creature("Angel", "{5}{W}", 6, 6));
            game.Cast(0, Real("The Creation of Avacyn"), "BBB");
            Finish(game, "Angel");
            var angel = game.Player(0).Exile.Single(c => c.Name == "Angel");
            Assert.That((angel.IsKnownTo(0), angel.IsKnownTo(1)), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That((angel.IsKnownTo(1), game.Player(0).Life), Is.EqualTo((true, 34)));
            game.AdvanceTo(TurnStep.Draw, 0);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(angel.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void KingNarfisBetrayalCastsWhatItExiled()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear, ZoneType.Graveyard);
            game.Cast(0, Real("King Narfi's Betrayal"), "UUB");
            Finish(game, "Exile Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(CanCast(game, 0, bear), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            game.GiveMana(0, "BB");
            CastIt(game, 0, bear);
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void GenesisOfTheDaleksEndsWithAChoiceOfTheOpponent()
        {
            var game = Start(2);
            var saga = game.Put(0, Real("Genesis of the Daleks"));
            for (var i = 0; i < 3; i++)
            {
                game.Resolve(0, Chapter, "U", At(saga));
                Finish(game);
            }
            Assert.That(game.Named(0, "Dalek"), Has.Count.EqualTo(6), "One, two and three.");
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Chapter, "U", At(saga));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "non-Dalek");
            Assert.That((bear.Zone, game.Named(0, "Dalek").Count, saga.Zone), Is.EqualTo((ZoneType.Graveyard, 6, ZoneType.Graveyard)));
        }

        [Test]
        public void DavrosMakesADalekAndAsksThoseWhoLostThreeLife()
        {
            var game = Start();
            game.Put(0, Real("Davros, Dalek Creator"));
            game.Resolve(0, Bolt, "R", At(1));
            game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "discard");
            Assert.That((game.Named(0, "Dalek").Count, game.Player(1).Hand.Count, game.State.PendingChoice), Is.EqualTo((1, 0, (PendingChoice)null)));
        }

        [Test]
        public void ThisIsHowItEndsLetsTheOwnerChoose()
        {
            var game = Start();
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.Cast(0, Real("This Is How It Ends"), "BBBB", At(bears[0]));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "shuffle");
            Assert.That(bears.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Library));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void CentralElevatorFindsARoomYouDoNotHave()
        {
            var game = Start();
            game.PutOnTop(0, TwoFaced("Central Elevator"));
            var other = game.PutOnTop(0, TwoFaced("Cramped Vents"));
            game.GiveMana(0, "UUUU");
            var room = game.Put(0, TwoFaced("Central Elevator"), ZoneType.Hand);
            game.Submit(new CastSpell(0, room.InstanceId));
            game.ResolveStack();
            Assert.That(game.Options, Has.None.Contains("Elevator"));
            Finish(game, "Cramped");
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void AccessMazePaysWithLifeOnceEachTurn()
        {
            var game = Start();
            var room = game.Put(0, TwoFaced("Cramped Vents"));
            game.GiveMana(0, "BBBBBBB");
            game.Use(0, room, "Unlock Access Maze");
            game.ResolveStack();
            var bears = new[] { game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(0, TestGame.Bear, ZoneType.Hand) };
            game.Submit(new CastSpell(0, bears[0].InstanceId));
            Finish(game, "2 life");
            Assert.That((bears[0].Zone, game.Player(0).Life, CanCast(game, 0, bears[1])), Is.EqualTo((ZoneType.Battlefield, 38, false)));
        }

        [Test]
        public void KhorvathsFuryKnowsFriendsAndFoes()
        {
            var game = Start();
            for (var i = 0; i < 3; i++)
            {
                game.Put(1, TestGame.Bear, ZoneType.Hand);
                game.Put(2, TestGame.Bear, ZoneType.Hand);
            }
            game.Cast(0, Real("Khorvath's Fury"), "RRRRR");
            game.ResolveStack();
            game.Say("Friend", "Foe", "Friend");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Life, game.Player(1).Hand.Count, game.Player(2).Hand.Count), Is.EqualTo((1, 37, 3, 4)));
        }

        [Test]
        public void MasterOfPredicamentsCastsForFreeAfterAWrongGuess()
        {
            var game = Start();
            var master = game.Put(0, Real("Master of Predicaments"));
            game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Hand);
            game.Attack((master, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            for (var i = 0; i < 10 && game.State.PendingChoice?.PlayerId != 1; i++) if (game.State.PendingChoice != null) game.Choose(0); else game.ResolveStack();
            Finish(game, "4 or less", "Cast Giant");
            Assert.That(game.Named(0, "Giant"), Has.Count.EqualTo(1));
        }

        [Test]
        public void SphinxAmbassadorTakesACreatureThatWasNotNamed()
        {
            var game = Start();
            var sphinx = game.Put(0, Real("Sphinx Ambassador"));
            game.PutOnTop(1, Creature("Giant", "{6}", 6, 6));
            game.Attack((sphinx, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            game.Say("Giant");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "Forest", "Sphinx", "Yes", "Put");
            Assert.That(game.Named(0, "Giant"), Has.Count.EqualTo(1));
        }

        [Test]
        public void CuratorOfDestiniesHidesOnePile()
        {
            var game = Start();
            for (var i = 0; i < 5; i++) game.PutOnTop(0, MockDecks.Card("Card " + i, "{1}", "Sorcery", ""));
            game.Cast(0, Real("Curator of Destinies"), "UUUUUU");
            game.ResolveStack();
            Finish(game, "P1", "face-down");
            Assert.That(game.Player(0).Hand.Count + game.Player(0).Graveyard.Count, Is.EqualTo(5));
        }

        // ---------------------------------------------------------------- Cards in other places, and what is granted to them

        [Test]
        public void SurrakDrawsAlsoForACreatureSpell()
        {
            var game = Start();
            game.Put(0, Real("Surrak, Elusive Hunter"));
            var bear = game.Cast(0, TestGame.Bear, "GG");
            game.Pass();
            game.Resolve(1, MockDecks.Card("No", "{U}", "Instant", "Counter target spell."), "U", At(bear));
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void CanoptekWraithFindsBasicLandsWithTheNameOfYours()
        {
            var game = Start();
            var wraith = game.Put(0, Real("Canoptek Wraith"));
            game.Put(0, TestGame.Forest);
            game.PutOnTop(0, MockDecks.BasicLand('U'));
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, TestGame.Forest);
            game.GiveMana(0, "CCC");
            game.Attack((wraith, At(1)));
            game.GiveMana(0, "CCC");
            while (game.State.PendingChoice == null) { if (game.State.Decision == DecisionType.Priority) game.Pass(); else game.Submit(new DeclareBlockers(1)); if (game.State.Step == TurnStep.CombatDamage && game.Player(0).ManaPool.Total == 0) game.GiveMana(0, "CCC"); }
            Finish(game, "Pay", "Yes", "Forest");
            Assert.That((wraith.Zone, game.Named(0, "Forest").Count, game.Named(0, "Forest").Count(f => f.IsTapped)), Is.EqualTo((ZoneType.Graveyard, 3, 2)));
        }

        [Test]
        public void LilianaUntouchedByDeathLetsYouCastZombiesFromTheGraveyard()
        {
            var game = Start();
            var liliana = game.Put(0, Real("Liliana, Untouched by Death"));
            var zombies = new[] { game.Put(0, Creature("Zombie", "{B}", 2, 2, "Zombie"), ZoneType.Graveyard), game.Put(0, Creature("Ghoul", "{B}", 2, 2, "Zombie"), ZoneType.Graveyard) };
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Use(0, liliana, "graveyard this turn");
            game.ResolveStack();
            game.GiveMana(0, "BBGG");
            Assert.That(CanCast(game, 0, bear), Is.False);
            foreach (var zombie in zombies)
            {
                CastIt(game, 0, zombie);
                game.ResolveStack();
                Assert.That(zombie.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void OvergrownZealotPaysForTurningFaceUpOnly()
        {
            var game = Start();
            var zealot = game.Put(0, Real("Overgrown Zealot"));
            var raptor = game.Put(0, Real("Deathmist Raptor"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, raptor.InstanceId, faceIndex: raptor.PlayableFaces.Last()));
            game.ResolveStack();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            Assert.That(CanCast(game, 0, bear), Is.False, "This mana is only for turning permanents face up.");
            game.GiveMana(0, "GGG");
            game.Submit(new ActivateAbility(0, raptor.InstanceId, raptor.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("megamorph"))) { TapsForMana = true });
            Assert.That((raptor.IsFaceDown, zealot.IsTapped, Counters(raptor)), Is.EqualTo((false, true, 1)));
        }

        [Test]
        public void DeathmistRaptorComesBackFaceDownWhenAskedTo()
        {
            var game = Start();
            var raptor = game.Put(0, Real("Deathmist Raptor"), ZoneType.Graveyard);
            var protector = game.Put(0, Real("Nantuko Vigilante"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, protector.InstanceId, faceIndex: protector.PlayableFaces.Last()));
            game.ResolveStack();
            game.GiveMana(0, "GCCC");
            game.Use(0, protector, "morph cost");
            Finish(game, "Face down");
            Assert.That((raptor.Zone, raptor.IsFaceDown), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void NissaStewardOfElementsPutsALandOrASmallCreatureOntoTheBattlefield()
        {
            var game = Start();
            game.PutOnTop(0, TestGame.Bear);
            var nissa = game.Cast(0, Real("Nissa, Steward of Elements"), "GUG");
            Finish(game, "1");
            Assert.That(nissa.GetCounters(CounterType.Loyalty), Is.EqualTo(1));
            game.Use(0, nissa, "Look at the top card");
            Finish(game, "Put", "Yes");
            Assert.That(game.Named(0, "Bear"), Is.Empty, "Mana value 2 is more than one loyalty counter.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            AddCounters(game, nissa, CounterType.Loyalty, 1);
            game.PutOnTop(0, TestGame.Bear);
            game.Use(0, nissa, "Look at the top card");
            Finish(game, "Put", "Yes");
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(1));
        }

        [Test]
        public void UginsBindingReturnsEverythingFromTheGraveyard()
        {
            var game = Start();
            var binding = game.Put(0, Real("Ugin's Binding"), ZoneType.Graveyard);
            var mine = game.Put(0, TestGame.Bear);
            var theirs = new[] { game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear) };
            game.Cast(0, MockDecks.Card("Ball", "{6}", "Artifact", ""), "CCCCCC");
            Assert.That(game.State.Stack, Has.Count.EqualTo(1), "Its mana value is only 6.");
            game.ResolveStack();
            game.Cast(0, MockDecks.Card("Globe", "{7}", "Artifact", ""), "CCCCCCC");
            Finish(game, "Exile", "Yes");
            Assert.That((binding.Zone, mine.Zone, theirs[0].Zone, theirs[1].Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void FieldTestedFryingPanGivesItsAbilityToTheHalfling()
        {
            var game = Start();
            var pan = game.Resolve(0, Real("Field-Tested Frying Pan"), "WWW");
            Finish(game);
            var halfling = game.Named(0, "Halfling").Single();
            Assert.That((pan.AttachedToId, game.Named(0, "Food").Count), Is.EqualTo(((int?)halfling.InstanceId, 1)));
            game.Resolve(0, Hymn, "W");
            Finish(game);
            Assert.That((halfling.Power, halfling.Toughness), Is.EqualTo((4, 4)));
        }

        [Test]
        public void HomingSliverGivesSlivercyclingToEveryHand()
        {
            var game = Start();
            game.Put(0, Real("Homing Sliver"));
            var sliver = game.Put(1, Creature("Plated Sliver", "{W}", 1, 1, "Sliver"), ZoneType.Hand);
            var found = game.PutOnTop(1, Creature("Muscle Sliver", "{1}{G}", 1, 1, "Sliver"));
            game.Pass();
            game.GiveMana(1, "CCC");
            game.Use(1, sliver, "ycling");
            Finish(game, "Muscle");
            Assert.That((sliver.Zone, found.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void AnalyzeThePollenFindsACreatureWithEvidence()
        {
            var game = Start();
            var evidence = game.Put(0, Creature("Giant", "{8}", 6, 6), ZoneType.Graveyard);
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, Real("Analyze the Pollen"), "G");
            game.Say("ollect evidence");
            Finish(game, "Giant", "Bear");
            Assert.That((evidence.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand)));
        }

        [Test]
        public void IncineratorOfTheGuiltyChoosesHowMuchEvidence()
        {
            var game = Start();
            var dragon = game.Put(0, Real("Incinerator of the Guilty"));
            game.Put(0, Creature("Giant", "{3}", 6, 6), ZoneType.Graveyard);
            var (bear, wall) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Wall", "{4}", 0, 4)));
            var other = game.Put(2, TestGame.Bear);
            game.Attack((dragon, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That(game.Options, Has.Some.Contains("3"));
            Finish(game, "3", "Giant", "Collect", "Yes");
            Assert.That((bear.Zone, wall.Zone, other.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void NukaNukeLauncherCountsSpellsUntilTheEndOfTheirTurn()
        {
            var game = Start();
            var (launcher, bear) = (game.Put(0, Real("Nuka-Nuke Launcher")), game.Put(0, TestGame.Bear));
            launcher.AttachedToId = bear.InstanceId;
            game.Attack((bear, At(1)));
            game.ResolveStack();
            game.Pass();
            game.Resolve(1, Hymn, "W");
            Finish(game);
            Assert.That(game.Player(1).GetCounters("rad"), Is.EqualTo(2));
            game.Resolve(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That((game.Player(0).GetCounters("rad"), game.Player(1).GetCounters("rad")), Is.EqualTo((0, 2)));
            game.Main(2);
            game.Pass();
            game.Pass();
            game.Resolve(1, Hymn, "W");
            Finish(game);
            Assert.That(game.Player(1).GetCounters("rad"), Is.LessThanOrEqualTo(2), "The turn of that player has ended.");
        }

        [Test]
        public void BroodguardEliteGivesItsCountersAway()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var elite = game.Cast(0, Real("Broodguard Elite"), "GGGGG");
            Finish(game, "Normally", "3");
            Assert.That(Counters(elite), Is.EqualTo(3));
            game.Cast(0, Murder, "B", At(elite));
            Finish(game, "Bear");
            Assert.That(Counters(bear), Is.EqualTo(3));
        }

        [Test]
        public void EventidesShadowRemovesCountersOfEveryKind()
        {
            var game = Start();
            var (bear, walker) = (game.Put(1, TestGame.Bear), game.Put(1, Walker()));
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 2);
            game.Cast(0, Real("Eventide's Shadow"), "BBBBB");
            game.ResolveStack();
            for (var i = 0; i < 30 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Walker") || o.Contains("Bear") || o.Contains("All") || o.Contains("Remove"))));
            Assert.That((Counters(bear), walker.Zone, game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((0, ZoneType.Graveyard, 6, 34)));
        }

        [Test]
        public void SmokeShroudComesBackWithANinja()
        {
            var game = Start();
            var shroud = game.Put(0, Real("Smoke Shroud"), ZoneType.Graveyard);
            var ninja = game.Resolve(0, Creature("Shade", "{U}", 1, 1, "Ninja"), "U");
            Finish(game, "Return", "Yes");
            Assert.That((shroud.AttachedToId, ninja.Power, ninja.HasKeyword(Keyword.Flying)), Is.EqualTo(((int?)ninja.InstanceId, 2, true)));
        }

        [Test]
        public void NaturesChosenUsesTheEnchantedCreature()
        {
            var game = Start();
            var knight = game.Put(0, Creature("Knight", "{W}", 2, 2, "Knight"));
            var rock = game.Put(1, Rock);
            rock.IsTapped = true;
            var chosen = game.Put(0, Real("Nature's Chosen"));
            chosen.AttachedToId = knight.InstanceId;
            game.Use(0, chosen, "Untap target", At(rock));
            game.Say("Tap Knight");
            Assert.That(knight.IsTapped, Is.True, "It is the cost.");
            game.ResolveStack();
            Assert.That(rock.IsTapped, Is.False);
            game.Use(0, chosen, "Untap enchanted creature");
            game.ResolveStack();
            Assert.That(knight.IsTapped, Is.False);
            game.AssertRejected(new ActivateAbility(0, chosen.InstanceId, 0), "");
            var bear = game.Put(0, TestGame.Bear);
            chosen.AttachedToId = bear.InstanceId;
            game.AssertRejected(new ActivateAbility(0, chosen.InstanceId, 1, new[] { At(rock) }), "");
        }

        [Test]
        public void LobeliaPlaysAnExiledCardForFree()
        {
            var game = Start(2);
            var giant = game.PutOnTop(1, Creature("Giant", "{6}", 6, 6));
            var lobelia = game.Resolve(0, Real("Lobelia, Defender of Bag End"), "BBB");
            Finish(game);
            Assert.That((giant.Zone, giant.IsKnownTo(0), giant.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, false)));
            var food = game.Put(0, Rock);
            lobelia.SummoningSickness = false;
            game.Use(0, lobelia, "Choose one");
            Finish(game, "Rock", "play a card");
            Assert.That(food.Zone, Is.EqualTo(ZoneType.Graveyard));
            CastIt(game, 0, giant);
            game.ResolveStack();
            Assert.That((giant.Zone, giant.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void BaralAndKariZevCastSomethingSmallerOrMakeRagavan()
        {
            var game = Start(2);
            game.Put(0, Real("Baral and Kari Zev"));
            game.Put(0, Bolt, ZoneType.Hand);
            game.Cast(0, MockDecks.Card("Big Hymn", "{2}{W}", "Instant", "You gain 5 life."), "WWW");
            Finish(game, "Cast Bolt", "P1");
            Assert.That((game.Player(1).Life, game.Player(0).Life, game.Named(0, "First Mate Ragavan").Count), Is.EqualTo((37, 45, 0)));
            game.Main(0);
            EmptyHands(game);
            game.Cast(0, Hymn, "W");
            Finish(game);
            Assert.That(game.Named(0, "First Mate Ragavan"), Has.Count.EqualTo(1));
        }

        [Test]
        public void StarvingRevenantDrawsForWhatStaysOnTop()
        {
            var game = Start();
            game.PutOnTop(0, Bolt);
            game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, Real("Starving Revenant"), "BBBB");
            game.ResolveStack();
            var asked = game.State.PendingChoice.Prompt;
            Finish(game, "Keep", "top");
            var (hand, life) = (game.Player(0).Hand.Count, game.Player(0).Life);
            Assert.That((hand, life), Is.EqualTo((2, 34)), asked);
        }

        [Test]
        public void FuryStormCountsTheCommanderCasts()
        {
            var game = Start(2);
            var commander = game.Put(0, Creature("Chief", "{G}", 2, 2), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "G");
            CastIt(game, 0, commander);
            game.ResolveStack();
            var bolt = game.Cast(0, Bolt, "R", At(1));
            game.Cast(0, Real("Fury Storm"), "RRRR", At(bolt));
            Finish(game, "Keep", "No");
            Assert.That(game.Player(1).Life, Is.EqualTo(31), "The spell, one copy of it, and one more for the copy of Fury Storm.");
        }

        // ---------------------------------------------------------------- Combat, damage and turning into something

        [Test]
        public void WolverineGrowsAfterHurtingACreature()
        {
            var game = Start();
            var (wolverine, wall) = (game.Put(0, Real("Wolverine, Best There Is")), game.Put(1, Creature("Wall", "{4}", 0, 9)));
            game.Fight(wolverine, At(1), wall);
            game.PassAround();
            Assert.That(wall.DamageMarked, Is.EqualTo(4), "Twice its power.");
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(Counters(wolverine), Is.EqualTo(1));
        }

        [Test]
        public void SpiderVerseCopiesOneSpellFromElsewhereEachTurn()
        {
            var game = Start();
            game.Put(0, Real("Spider-Verse"));
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Spider-Hero", "{G}", "Legendary Creature — Spider", "", 1, 1));
            Assert.That(game.Named(0, "Spider-Hero"), Has.Count.EqualTo(2));
            var bear = game.Put(0, MockDecks.Card("Old Bear", "{G}", "Creature — Bear", "You may cast this card from your graveyard.", 2, 2), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            CastIt(game, 0, bear);
            Finish(game, "Copy", "Yes");
            var bears = game.Named(0, "Old Bear");
            Assert.That((bears.Count, bears.Count(b => b.HasKeyword(Keyword.Haste))), Is.EqualTo((2, 1)));
            game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "It was cast from the hand.");
        }

        [Test]
        public void FangornKeepsGreenManaFromAttacks()
        {
            var game = Start();
            var fangorn = game.Put(0, Real("Fangorn, Tree Shepherd"));
            var tree = game.Put(0, Creature("Sapling", "{G}", 1, 1, "Treefolk"));
            game.Attack((fangorn, At(1)), (tree, At(2)));
            Finish(game);
            game.GiveMana(0, "R");
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(4));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).ManaPool[ManaType.G], game.Player(0).ManaPool[ManaType.R], fangorn.IsTapped), Is.EqualTo((4, 0, false)));
        }

        [Test]
        public void BreCastsSomethingUpToTheLifeGained()
        {
            foreach (var isBig in new[] { false, true })
            {
                var game = Start();
                game.Put(0, Real("Bre of Clan Stoutarm"));
                var found = game.PutOnTop(0, isBig ? Creature("Giant", "{6}", 6, 6) : TestGame.Bear);
                game.PutOnTop(0, TestGame.Forest);
                game.Resolve(0, Hymn, "W");
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game, "Cast", "Yes");
                Assert.That(found.Zone, Is.EqualTo(isBig ? ZoneType.Hand : ZoneType.Battlefield));
            }
        }

        [Test]
        public void ImmortalObligationKeepsTheCreatureAwayFromYou()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear, ZoneType.Graveyard);
            var mine = game.Put(0, Creature("Knight", "{W}", 2, 2, "Knight"));
            game.Resolve(0, Real("Immortal Obligation"), "WW", At(bear));
            Assert.That((bear.Zone, bear.ControllerId, bear.GetCounters("duty")), Is.EqualTo((ZoneType.Battlefield, 1, 1)));
            game.Attack((mine, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(LegalActionGenerator.GetPossibleBlocks(game.State, 1).Any(b => b.BlockerId == bear.InstanceId), Is.False);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((CanAttack(game, bear, 0), CanAttack(game, bear, 2)), Is.EqualTo((false, true)));
            game.AssertRejected(new DeclareAttackers(1), "attack");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
        }

        [Test]
        public void KethisLetsYouPlayLegendaryCardsFromTheGraveyard()
        {
            var game = Start();
            var kethis = game.Put(0, Real("Kethis, the Hidden Hand"));
            CardDefinition Legend(string name) => MockDecks.Card(name, "{2}", "Legendary Artifact", "");
            var cards = new[] { "One", "Two", "Three" }.Select(n => game.Put(0, Legend(n), ZoneType.Graveyard)).ToList();
            game.Use(0, kethis, "Exile two legendary");
            game.Say("One", "Two");
            game.ResolveStack();
            game.GiveMana(0, "C");
            CastIt(game, 0, cards[2]);
            game.ResolveStack();
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield }), "It costs one less.");
        }

        [Test]
        public void EnlistAddsThePowerOfTheTappedCreature()
        {
            var game = Start();
            var (ape, giant) = (game.Put(0, Real("Yavimaya Steelcrusher")), game.Put(0, Creature("Giant", "{3}", 5, 5)));
            game.Attack((ape, At(1)));
            Finish(game, "Tap Giant", "Giant", "Yes");
            Assert.That((giant.IsTapped, ape.Power), Is.EqualTo((true, 7)));
        }

        [Test]
        public void WeepingAngelShufflesAwayWhatItWouldHurt()
        {
            var game = Start();
            var (angel, bear) = (game.Put(0, Real("Weeping Angel")), game.Put(1, TestGame.Bear));
            game.Fight(angel, At(1), bear);
            game.PassAround();
            Assert.That((bear.Zone, bear.DamageMarked, angel.Zone), Is.EqualTo((ZoneType.Library, 0, ZoneType.Battlefield)));
            game.Main(1);
            game.Cast(1, TestGame.Bear, "GG");
            game.ResolveStack();
            Assert.That(angel.IsCreature, Is.False);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(angel.IsCreature, Is.True);
        }

        [Test]
        public void YurlokHurtsThoseWhoLoseMana()
        {
            var game = Start();
            var yurlok = game.Put(0, Real("Yurlok of Scorch Thrash"));
            game.GiveMana(0, "C");
            game.Use(0, yurlok, "Each player adds");
            game.ResolveStack();
            game.Cast(0, Bolt, "", At(1));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game);
            Assert.That(new[] { 0, 1, 2 }.Select(i => game.Player(i).Life), Is.EqualTo(new[] { 38, 34, 37 }));
        }

        [Test]
        public void AlpharaelWardsWithARandomDiscardAndTakesHalfOfALife()
        {
            var game = Start();
            var alpharael = game.Put(0, Real("Alpharael, Stonechosen"));
            game.Attack((alpharael, At(1)));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "Nothing left the battlefield.");
            game.Pass();
            var card = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Cast(1, Bolt, "R", At(alpharael));
            Finish(game, "Pay", "Discard", "Yes");
            Assert.That((card.Zone, alpharael.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            var second = game.Put(0, Real("Alpharael, Stonechosen"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Murder, "B", At(game.Put(0, TestGame.Bear)));
            game.Player(1).Life = 33;
            game.Attack((second, At(1)));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(16));
        }

        [Test]
        public void DenryKlinSharesTheCounters()
        {
            var game = Start();
            var denry = game.Cast(0, Real("Denry Klin, Editor in Chief"), "WWUU");
            Finish(game, "first strike", "First strike");
            AddCounters(game, denry, CounterType.PlusOnePlusOne, 2);
            var bear = game.Resolve(0, TestGame.Bear, "GG");
            Finish(game);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((4, true)));
        }

        [Test]
        public void BumiChoosesUpToTheNumberOfLessons()
        {
            var game = Start();
            game.Put(0, TestGame.Forest);
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Lesson " + i, "{U}", "Sorcery — Lesson", ""), ZoneType.Graveyard);
            var bumi = game.Cast(0, Real("Bumi, King of Three Trials"), "GGGGGG");
            Finish(game, "Put three", "Earthbend", "Forest", "Done");
            Assert.That((Counters(bumi), game.Named(0, "Forest").Single().Power), Is.EqualTo((3, 3)));
        }

        [Test]
        public void PetrifiedHamletStopsTheNamedLand()
        {
            var game = Start();
            var crater = game.Put(1, MockDecks.Card("Crater", "", "Land", "{T}: Add {R}.\n{1}, {T}, Sacrifice this land: It deals 2 damage to any target."));
            var hamlet = game.Put(0, Real("Petrified Hamlet"), ZoneType.Hand);
            game.Submit(new PlayLand(0, hamlet.InstanceId));
            Finish(game, "Crater");
            game.Pass();
            game.GiveMana(1, "C");
            game.AssertRejected(new ActivateAbility(1, crater.InstanceId, 0, new[] { At(0) }), "");
            Assert.That(crater.Effective.ManaOptions.Select(o => o.Produces.Single()), Is.EquivalentTo(new[] { ManaType.R, ManaType.C }));
        }

        [Test]
        public void ArchfiendOfSpiteMakesThemPay()
        {
            var game = Start();
            game.Put(0, Real("Archfiend of Spite"));
            for (var i = 0; i < 3; i++) game.Put(1, Rock);
            var fiend = game.Named(0, "Archfiend of Spite").Single();
            game.Pass();
            game.Cast(1, Bolt, "R", At(fiend));
            Finish(game, "acrifice");
            Assert.That((game.Named(1, "Rock").Count, game.Player(1).Life), Is.EqualTo((0, 40)));
            game.Resolve(0, Hymn, "W");
            game.Pass();
            game.Cast(1, Bolt, "R", At(fiend));
            Finish(game);
            Assert.That((game.Player(1).Life, fiend.Zone), Is.EqualTo((37, ZoneType.Graveyard)));
        }

        [Test]
        public void ValentinExilesAndLisetteGrows()
        {
            var game = Start();
            game.Put(0, TwoFaced("Valentin, Dean of the Vein"));
            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "CC");
            game.Cast(0, Murder, "B", At(bear));
            Finish(game, "Pay", "Yes");
            Assert.That((bear.Zone, game.Named(0, "Pest").Count), Is.EqualTo((ZoneType.Exile, 1)));
        }

        [Test]
        public void KaraiReturnsTheCardToTheBattlefieldAfterSneak()
        {
            var game = Start();
            var (scout, karai) = (game.Put(0, Creature("Scout", "{W}", 1, 1, "Scout")), game.Put(0, Real("Karai, Future of the Foot"), ZoneType.Hand));
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard);
            game.Fight(scout, At(1));
            game.GiveMana(0, "WBBB");
            CastIt(game, 0, karai);
            Finish(game, "neak", "Scout");
            Assert.That((scout.Zone, karai.Zone, karai.IsTapped), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Giant");
            Assert.That((giant.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 37)));
        }

        [Test]
        public void SharkShredderAttacksWithWhatItTakes()
        {
            var game = Start();
            var shark = game.Put(0, Real("Shark Shredder, Killer Clone"));
            var giant = game.Put(1, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard);
            game.Attack((shark, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Giant");
            Assert.That((giant.Zone, giant.ControllerId, giant.IsTapped, game.State.Combat.Attackers.Any(a => a.CardId == giant.InstanceId)), Is.EqualTo((ZoneType.Battlefield, 0, true, true)));
        }

        [Test]
        public void SwoopingPteranodonDropsWhatItTook()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Swooping Pteranodon"), "WWWRR");
            Finish(game, "Bear");
            Assert.That((bear.ControllerId, bear.HasKeyword(Keyword.Flying)), Is.EqualTo((0, true)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Forest");
            Assert.That((bear.Zone, land.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void CurieBecomesACopyWithItsOwnAbility()
        {
            var game = Start();
            var curie = game.Put(0, Real("Curie, Emergent Intelligence"));
            game.Put(0, MockDecks.Card("Golem", "{5}", "Artifact Creature — Golem", "Trample", 4, 4));
            game.GiveMana(0, "UC");
            game.Use(0, curie, "becomes a copy");
            Finish(game, "Golem");
            Assert.That((curie.Name, curie.Power), Is.EqualTo(("Golem", 4)));
            AddCounters(game, curie, CounterType.PlusOnePlusOne, 1);
            game.Attack((curie, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((35, 4)), "Its base power does not count the counter.");
        }

        [Test]
        public void ElbrusBecomesWithengar()
        {
            var game = Start();
            var (elbrus, bear) = (game.Put(0, TwoFaced("Elbrus, the Binding Blade")), game.Put(0, TestGame.Bear));
            elbrus.AttachedToId = bear.InstanceId;
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That((elbrus.Name, elbrus.AttachedToId, elbrus.Power), Is.EqualTo(("Withengar Unbound", (int?)null, 13)));
            game.Player(2).Life = 1;
            game.Resolve(0, Bolt, "R", At(2));
            Finish(game);
            Assert.That(elbrus.Power, Is.EqualTo(26));
        }

        [Test]
        public void RiaIvorTurnsDamageIntoMites()
        {
            var game = Start();
            game.Put(0, Real("Ria Ivor, Bane of Bladehold"));
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Bear");
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Named(0, "Phyrexian Mite").Count), Is.EqualTo((40, 2)));
        }

        // ---------------------------------------------------------------- Prices, mana and triggers of others

        [Test]
        public void NoctisPaysLifeForArtifactsInTheGraveyard()
        {
            var game = Start();
            game.Put(0, Real("Noctis, Prince of Lucis"));
            var (rock, bear) = (game.Put(0, Rock, ZoneType.Graveyard), game.Put(0, TestGame.Bear, ZoneType.Graveyard));
            game.GiveMana(0, "GGGGG");
            Assert.That(CanCast(game, 0, bear), Is.False);
            CastIt(game, 0, rock);
            game.ResolveStack();
            Assert.That((rock.Zone, rock.GetCounters("finality"), game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 1, 37)));
        }

        [Test]
        public void EdgarCastsOneArtifactFromTheGraveyardEachTurn()
        {
            var game = Start();
            var edgar = game.Put(0, Real("Edgar, Master Machinist"));
            var rocks = new[] { game.Put(0, Rock, ZoneType.Graveyard), game.Put(0, Rock, ZoneType.Graveyard) };
            game.GiveMana(0, "CCCCCC");
            CastIt(game, 0, rocks[0]);
            game.ResolveStack();
            Assert.That((rocks[0].Zone, rocks[0].IsTapped, CanCast(game, 0, rocks[1])), Is.EqualTo((ZoneType.Battlefield, true, false)));
            game.Attack((edgar, At(1)));
            game.ResolveStack();
            Assert.That(edgar.Power, Is.EqualTo(5));
        }

        [Test]
        public void KolodinWakesVehiclesAndSaddlesMounts()
        {
            var game = Start();
            game.Put(0, Real("Kolodin, Triumph Caster"));
            var car = game.Resolve(0, MockDecks.Card("Car", "{2}", "Artifact — Vehicle", "Crew 3", 4, 4), "CC");
            Finish(game);
            var mount = game.Resolve(0, MockDecks.Card("Pony", "{W}", "Creature — Horse Mount", "Saddle 2", 2, 2), "W");
            Finish(game);
            Assert.That((car.IsCreature, car.HasKeyword(Keyword.Haste), mount.IsSaddled, mount.HasKeyword(Keyword.Haste)), Is.EqualTo((true, true, true, true)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That((car.IsCreature, mount.IsSaddled), Is.EqualTo((false, false)));
        }

        [Test]
        public void TitansNestPaysOnlyForColoredSpellsWithoutX()
        {
            var game = Start();
            var nest = game.Put(0, Real("Titans' Nest"));
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var ball = game.Put(0, MockDecks.Card("Ball", "{1}", "Artifact", ""), ZoneType.Hand);
            var x = game.Put(0, MockDecks.Card("Flood", "{X}{G}", "Sorcery", "Draw X cards."), ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That(CanCast(game, 0, ball), Is.True);
            Assert.That(nest.Effective.ManaOptions, Has.Count.EqualTo(1));
            game.Submit(new TapForMana(0, nest.InstanceId));
            Finish(game);
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Battlefield, 2)));
            game.Submit(new TapForMana(0, nest.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).ManaPool.Total, CanCast(game, 0, ball), CanCast(game, 0, x)), Is.EqualTo((1, false, false)));
        }

        [Test]
        public void FishersTalentTurnsFishIntoSharksAndOctopuses()
        {
            foreach (var (level, name) in new[] { (1, "Fish"), (2, "Shark"), (3, "Octopus") })
            {
                var game = Start();
                var talent = game.Put(0, Real("Fisher's Talent"));
                game.GiveMana(0, "GUGUCC");
                if (level > 1) game.Use(0, talent, "Level 2");
                game.ResolveStack();
                if (level > 2) game.Use(0, talent, "Level 3");
                game.ResolveStack();
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.PutOnTop(0, TestGame.Forest);
                Finish(game, "Reveal", "Yes");
                Assert.That((game.Named(0, name).Count, game.Player(0).Hand.Count(c => c.Name == "Forest")), Is.EqualTo((1, 1)));
            }
        }

        [Test]
        public void ShireiReturnsSmallCreaturesWhileItIsThere()
        {
            foreach (var isThere in new[] { true, false })
            {
                var game = Start();
                var shirei = game.Put(0, Real("Shirei, Shizo's Caretaker"));
                var (rat, bear) = (game.Put(0, Creature("Rat", "{B}", 1, 1)), game.Put(0, TestGame.Bear));
                game.Resolve(0, Murder, "B", At(bear));
                game.Resolve(0, Murder, "B", At(rat));
                Finish(game);
                if (!isThere) game.Resolve(0, Murder, "B", At(shirei));
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game, "Yes", "Return");
                Assert.That((rat.Zone, bear.Zone), Is.EqualTo((isThere ? ZoneType.Battlefield : ZoneType.Graveyard, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void SpellQuellerLetsTheOwnerCastTheSpellLater()
        {
            var game = Start();
            var queller = game.Put(0, Real("Spell Queller"), ZoneType.Hand);
            game.Main(1);
            var bear = game.Cast(1, TestGame.Bear, "GG");
            game.Pass();
            game.Pass();
            game.GiveMana(0, "WUU");
            game.Submit(new CastSpell(0, queller.InstanceId));
            game.PassAround();
            Finish(game, "Bear");
            Assert.That((queller.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            game.Resolve(1, Murder, "B", At(queller));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "Cast", "Yes");
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void TombstoneStairwellMakesTombspawnEachTurn()
        {
            var game = Start(2);
            for (var i = 0; i < 3; i++) game.Put(i % 2, TestGame.Bear, ZoneType.Graveyard);
            var stairwell = game.Put(0, Real("Tombstone Stairwell"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game);
            Assert.That((game.Named(0, "Tombspawn").Count, game.Named(1, "Tombspawn").Count), Is.EqualTo((2, 1)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Tombspawn").Concat(game.Named(1, "Tombspawn")), Is.Empty);
            Assert.That(stairwell.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void NikosShardsBecomeTheExiledCreatureForATurn()
        {
            var game = Start();
            var niko = game.Resolve(0, Real("Niko, Light of Hope"), "WWUU");
            Finish(game);
            var bear = game.Put(0, TestGame.Bear);
            niko.SummoningSickness = false;
            game.GiveMana(0, "CC");
            game.Use(0, niko, "Shards you control become", At(bear));
            Finish(game);
            Assert.That((bear.Zone, game.Named(0, "Bear").Count), Is.EqualTo((ZoneType.Exile, 2)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((bear.Zone, game.Named(0, "Bear").Count, game.Named(0, "Shard").Count), Is.EqualTo((ZoneType.Battlefield, 1, 2)));
        }

        [Test]
        public void ShapesharerCopiesUntilYourNextTurn()
        {
            var game = Start();
            var (sharer, giant) = (game.Put(0, Real("Shapesharer")), game.Put(1, Creature("Giant", "{6}", 6, 6)));
            game.GiveMana(0, "UCC");
            game.Use(0, sharer, "becomes a copy", At(sharer), At(giant));
            game.ResolveStack();
            Assert.That(sharer.Name, Is.EqualTo("Giant"));
            game.AdvanceTo(TurnStep.EndStep, 2);
            Assert.That(sharer.Name, Is.EqualTo("Giant"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(sharer.Name, Is.EqualTo("Shapesharer"));
        }

        [Test]
        public void RowanMakesBlackAndRedSpellsCheaper()
        {
            var game = Start();
            var rowan = game.Put(0, Real("Rowan, Scion of War"));
            game.Resolve(0, Bolt, "R", At(0));
            game.Use(0, rowan, "less to cast");
            game.ResolveStack();
            var (tale, bear) = (game.Put(0, MockDecks.Card("Long Tale", "{4}{B}", "Sorcery", "Each opponent loses 1 life."), ZoneType.Hand), game.Put(0, Creature("Ox", "{1}{W}", 2, 2), ZoneType.Hand));
            game.GiveMana(0, "B");
            Assert.That((CanCast(game, 0, tale), CanCast(game, 0, bear)), Is.EqualTo((false, false)));
            game.GiveMana(0, "C");
            Assert.That((CanCast(game, 0, tale), CanCast(game, 0, bear)), Is.EqualTo((true, false)), "{4}{B} for three less is two mana.");
        }

        [Test]
        public void TaigamCopiesAndSuspendsTheSecondSpell()
        {
            var game = Start();
            game.Put(0, Real("Taigam, Master Opportunist"));
            game.Resolve(0, Hymn, "W");
            var bolt = game.Cast(0, Bolt, "R", At(1));
            Finish(game, "Keep", "No");
            Assert.That((game.Player(1).Life, bolt.Zone, bolt.GetCounters("time"), bolt.IsSuspended), Is.EqualTo((37, ZoneType.Exile, 4, true)));
        }

        [Test]
        public void WinterNeedsFourTypesAmongTheExiledCards()
        {
            var game = Start();
            game.Put(0, Real("Winter, Cynical Opportunist"));
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard);
            foreach (var card in new[] { Rock, Bolt, Glow }) game.Put(0, card, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Yes", "Exile", "Giant", "Rock", "Bolt", "Glow", "Done");
            Assert.That((game.Player(0).Graveyard.Count, game.Player(0).Battlefield.Count(c => c.GetCounters("finality") == 1)), Is.EqualTo((0, 1)), giant.Zone.ToString());
        }

        [Test]
        public void SarulfEatsWhatIsSmallEnough()
        {
            var game = Start();
            var sarulf = game.Put(0, Real("Sarulf, Realm Eater"));
            var (bear, giant, land) = (game.Put(1, TestGame.Bear), game.Put(0, Creature("Giant", "{6}", 6, 6)), game.Put(1, TestGame.Forest));
            foreach (var _ in new[] { 0, 1 }) game.Resolve(0, Murder, "B", At(game.Put(2, TestGame.Bear)));
            Finish(game);
            Assert.That(Counters(sarulf), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Yes", "Remove");
            Assert.That((Counters(sarulf), bear.Zone, giant.Zone, land.Zone, sarulf.Zone), Is.EqualTo((0, ZoneType.Exile, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void BoxingRingPaysAfterAFight()
        {
            var game = Start();
            var ring = game.Put(0, Real("Boxing Ring"));
            var (same, other) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 6, 6)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == ring.InstanceId), Is.False);
            game.Resolve(0, Creature("Ox", "{1}{W}", 3, 3), "WW");
            game.ResolveStack();
            Assert.That(game.Options, Has.None.Contains("Giant"));
            Finish(game, "Bear");
            Assert.That((same.Zone, other.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 0)));
            game.Use(0, ring, "Treasure");
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure"), Has.Count.EqualTo(1));
        }

        [Test]
        public void ManaFromLandsHurtsWithOverabundanceAndATappedGremlin()
        {
            foreach (var name in new[] { "Overabundance", "Barbflare Gremlin" })
            {
                var game = Start();
                var card = game.Put(0, Real(name));
                var lands = new[] { game.Put(0, TestGame.Forest), game.Put(0, TestGame.Forest) };
                if (name != "Overabundance")
                {
                    game.Submit(new TapForMana(0, lands[1].InstanceId));
                    Finish(game);
                    Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Life), Is.EqualTo((1, 40)));
                    game.Player(0).ManaPool.Clear();
                }
                card.IsTapped = true;
                game.Submit(new TapForMana(0, lands[0].InstanceId));
                Finish(game);
                Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Life), Is.EqualTo((2, 39)));
            }
        }

        [Test]
        public void BelbeCountsOpponentsWhoLostLife()
        {
            var game = Start();
            game.Put(0, Real("Belbe, Corrupted Observer"));
            game.Resolve(0, Tale, "B");
            game.Player(0).ManaPool.Clear();
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Finish(game);
            Assert.That(game.Player(1).ManaPool.Total, Is.Zero, "Nobody lost life this turn.");
        }

        [Test]
        public void ConfoundingConundrumReturnsTheSecondLand()
        {
            var game = Start();
            game.Put(0, Real("Confounding Conundrum"));
            game.Main(1);
            EmptyHands(game);
            for (var i = 0; i < 2; i++)
            {
                game.Engine.MoveCard(game.Put(1, TestGame.Forest, ZoneType.Hand), ZoneType.Battlefield);
                game.Pass();
                Finish(game);
                game.Main(1);
                EmptyHands(game);
            }
            Assert.That(game.Named(1, "Forest"), Has.Count.EqualTo(2), "Each came in a turn of its own.");
        }

        [Test]
        public void WaytaDoublesTriggersOfDamage()
        {
            var game = Start();
            var wayta = game.Put(0, Real("Wayta, Trainer Prodigy"));
            var angry = game.Put(0, MockDecks.Card("Angry One", "{R}", "Creature — Bear", "Whenever this creature is dealt damage, you gain 1 life.", 2, 5));
            var wall = game.Put(0, Creature("Wall", "{4}", 1, 9));
            game.GiveMana(0, "G");
            game.Use(0, wayta, "fights another", At(angry), At(wall));
            Finish(game);
            Assert.That((game.Player(0).Life, angry.DamageMarked, wall.DamageMarked), Is.EqualTo((42, 1, 2)));
        }

        [Test]
        public void PanopticProjektorHelpsFaceDownCreatures()
        {
            var game = Start();
            var projektor = game.Put(0, Real("Panoptic Projektor"));
            var vigilante = game.Put(0, Real("Nantuko Vigilante"), ZoneType.Hand);
            var rocks = new[] { game.Put(1, Rock), game.Put(1, Rock) };
            game.Use(0, projektor, "next face-down");
            game.ResolveStack();
            game.Submit(new CastSpell(0, vigilante.InstanceId, faceIndex: vigilante.PlayableFaces.Last()));
            game.ResolveStack();
            game.GiveMana(0, "GC");
            game.Use(0, vigilante, "morph cost");
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            game.ResolveStack();
            Assert.That((vigilante.IsFaceDown, rocks.Count(r => r.Zone == ZoneType.Graveyard)), Is.EqualTo((false, 1)).Or.EqualTo((false, 2)));
        }

        [Test]
        public void PanopticMirrorCopiesItsImprintEachTurn()
        {
            var game = Start();
            var mirror = game.Put(0, Real("Panoptic Mirror"));
            var bolt = game.Put(0, Bolt, ZoneType.Hand);
            game.GiveMana(0, "C");
            game.Use(0, mirror, "You may exile");
            Finish(game, "1", "Exile", "Yes");
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            for (var turn = 1; turn < 3; turn++)
            {
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game, "Cast", "Yes", "P1");
                Assert.That((game.Player(1).Life, bolt.Zone), Is.EqualTo((40 - 3 * turn, ZoneType.Exile)));
            }
        }

        [Test]
        public void NephaliaAcademyKeepsTheDiscardedCard()
        {
            var game = Start();
            game.Put(1, Real("Nephalia Academy"));
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Cast(0, MockDecks.Card("Mind Rot", "{B}", "Sorcery", "Target player discards a card."), "B", At(1));
            Finish(game, "Put", "Yes", "Reveal");
            Assert.That((bear.Zone, game.Player(1).Library[0]), Is.EqualTo((ZoneType.Library, bear)));
        }

        [Test]
        public void TamiyoProtectsHandAndPermanents()
        {
            var game = Start();
            game.Put(1, Real("Tamiyo, Collector of Tales"));
            var (card, bear, other) = (game.Put(1, TestGame.Bear, ZoneType.Hand), game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            game.Cast(0, MockDecks.Card("Bad Day", "{B}", "Sorcery", "Each opponent discards a card.\nEach opponent sacrifices a creature."), "B");
            Finish(game);
            Assert.That((card.Zone, bear.Zone, other.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void HornedLochWhaleEntersTappedInTheTurnOfOthers()
        {
            foreach (var active in new[] { 0, 1 })
            {
                var game = Start();
                game.Main(active);
                if (active != 0) { game.Pass(); game.Pass(); }
                var whale = game.Put(0, TwoFaced("Horned Loch-Whale"), ZoneType.Hand);
                game.GiveMana(0, "UUUUUU");
                game.Submit(new CastSpell(0, whale.InstanceId, 0));
                game.ResolveStack();
                Assert.That((whale.Zone, whale.IsTapped), Is.EqualTo((ZoneType.Battlefield, active != 0)));
            }
        }

        // ---------------------------------------------------------------- Everybody at once, and what stays for a while

        [Test]
        public void VaevictisAsmadiTakesOnePermanentFromEachPlayer()
        {
            var game = Start();
            var dragon = game.Put(0, Real("Vaevictis Asmadi, the Dire"));
            var old = Enumerable.Range(0, 3).Select(i => game.Put(i, TestGame.Bear)).ToList();
            game.PutOnTop(0, Rock);
            game.PutOnTop(1, Creature("Giant", "{6}", 6, 6));
            var bolt = game.PutOnTop(2, Bolt);
            game.Attack((dragon, At(1)));
            Finish(game, "Bear");
            Assert.That(old.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Graveyard));
            Assert.That((game.Named(0, "Rock").Count, game.Named(1, "Giant").Count, bolt.Zone), Is.EqualTo((1, 1, ZoneType.Library)));
        }

        [Test]
        public void UbaMaskExilesWhatWouldBeDrawnAndOnlyForThisTurn()
        {
            var game = Start();
            game.Put(0, Real("Uba Mask"));
            var bolt = game.PutOnTop(0, Bolt);
            game.Resolve(0, MockDecks.Card("Peek", "{U}", "Sorcery", "Draw a card."), "U");
            Assert.That((bolt.Zone, bolt.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true)));
            game.GiveMana(0, "R");
            Assert.That((CanCast(game, 0, bolt), CanCast(game, 1, bolt)), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(0, "R");
            game.Pass();
            game.Pass();
            Assert.That((game.State.DecisionPlayerId, CanCast(game, 0, bolt)), Is.EqualTo((0, false)));
        }

        [Test]
        public void ThievesAuctionDealsOutEverything()
        {
            var game = Start(2);
            var cards = new[] { game.Put(0, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 6, 6)), game.Put(1, Rock) };
            game.Cast(0, Real("Thieves' Auction"), "RRRRRRR");
            game.ResolveStack();
            var asked = 0;
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(asked++ % 2));
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Giant"))));
                game.ResolveStack();
            }
            Assert.That(cards.Select(c => (c.Zone, c.IsTapped)), Is.All.EqualTo((ZoneType.Battlefield, true)));
            Assert.That((cards[1].ControllerId, cards.Count(c => c.ControllerId == 0)), Is.EqualTo((0, 2)));
        }

        [Test]
        public void AureliasFuryTapsAndSilences()
        {
            var game = Start();
            var wall = game.Put(1, Creature("Wall", "{4}", 0, 9));
            game.GiveMana(0, "RWCCC");
            var fury = game.Put(0, Real("Aurelia's Fury"), ZoneType.Hand);
            game.Submit(new CastSpell(0, fury.InstanceId));
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                var picks = new[] { "X = 3", "Wall", "P1", "No target" }.Select(w => game.Options.FindIndex(o => o.Contains(w))).Where(n => n >= 0).DefaultIfEmpty(0);
                game.Choose(picks.First());
            }
            game.PassAround();
            Finish(game);
            Assert.That((wall.IsTapped, wall.DamageMarked + 40 - game.Player(1).Life), Is.EqualTo((true, 3)));
            game.Pass();
            var (hymn, flash) = (game.Put(1, Hymn, ZoneType.Hand), game.Put(1, MockDecks.Card("Fast Bear", "{W}", "Creature — Bear", "Flash", 2, 2), ZoneType.Hand));
            game.GiveMana(1, "WW");
            Assert.That((CanCast(game, 1, hymn), CanCast(game, 1, flash)), Is.EqualTo((false, true)));
        }

        [Test]
        public void QuestForUlasTempleBringsASeaCreatureAtEveryEndStep()
        {
            var game = Start();
            var quest = game.Put(0, Real("Quest for Ula's Temple"));
            AddCounters(game, quest, "quest", 2);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PutOnTop(0, TestGame.Bear);
            Finish(game, "Yes", "Look", "Reveal");
            Assert.That(quest.GetCounters("quest"), Is.EqualTo(3));
            EmptyHands(game);
            var kraken = game.Put(0, Creature("Sea Beast", "{8}", 8, 8, "Kraken"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Sea Beast", "Yes");
            Assert.That(kraken.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RunoTurnsIntoKrothussAndCopiesSeaCreaturesTwice()
        {
            var game = Start();
            var runo = game.Put(0, TwoFaced("Runo Stromkirk"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PutOnTop(0, Creature("Sea Beast", "{8}", 8, 8, "Kraken"));
            Finish(game, "Reveal", "Yes");
            Assert.That(runo.Name, Is.EqualTo("Krothuss, Lord of the Deep"));
            var kraken = game.Put(0, Creature("Old Kraken", "{4}", 4, 4, "Kraken"));
            game.Main(0);
            var second = game.State.TurnNumber;
            game.Attack((runo, At(1)), (kraken, At(1)));
            Finish(game, "Old Kraken");
            Assert.That((game.Named(0, "Old Kraken").Count, game.State.Combat.Attackers.Count, second), Is.EqualTo((3, 4, second)));
        }

        [Test]
        public void ExcavaMakesSpiritsOfOldCards()
        {
            var game = Start();
            var (excava, rock) = (game.Put(0, Real("Excava, the Risen Past")), game.Put(0, Rock, ZoneType.Graveyard));
            game.Attack((excava, At(1)));
            Finish(game, "Rock");
            Assert.That((rock.Zone, rock.IsCreature, rock.Effective.HasType("Artifact"), rock.Power, rock.HasKeyword(Keyword.Flying), rock.GetCounters("finality")),
                Is.EqualTo((ZoneType.Battlefield, true, true, 1, true, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(rock.IsCreature, Is.True, "This has no end.");
        }

        [Test]
        public void WheelOfPotentialDrawsForTheEnergyPaid()
        {
            var game = Start();
            ((IGameEffects)game.Engine).AddPlayerCounters(0, "energy", 5);
            var mine = new[] { game.Put(0, Bolt, ZoneType.Hand), game.Put(0, TestGame.Forest, ZoneType.Hand) };
            var theirs = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Cast(0, Real("Wheel of Potential"), "RRR");
            Finish(game, "7", "Yes", "Exile");
            Assert.That((game.Player(0).GetCounters("energy"), game.Player(0).Hand.Count, game.Player(1).Hand.Count, theirs.Zone), Is.EqualTo((1, 7, 7, ZoneType.Exile)));
            game.GiveMana(0, "R");
            Assert.That((CanCast(game, 0, mine[0]), CanPlay(game, 0, mine[1]), CanCast(game, 0, theirs)), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void WildEvocationCastsForFreeInEachUpkeep()
        {
            var game = Start();
            game.Put(0, Real("Wild Evocation"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            foreach (var card in game.Player(1).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void AlacrianArmoryWakesMountsAndVehicles()
        {
            var game = Start();
            game.Put(0, Real("Alacrian Armory"));
            var car = game.Put(0, MockDecks.Card("Car", "{2}", "Artifact — Vehicle", "Crew 3", 4, 4));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Car");
            Assert.That((car.IsCreature, car.Toughness, car.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, 5, true)));
        }

        [Test]
        public void TrenchBehemothForcesAnAttack()
        {
            var game = Start();
            var (behemoth, land) = (game.Put(0, Real("Trench Behemoth")), game.Put(0, TestGame.Forest));
            var bear = game.Put(1, TestGame.Bear);
            behemoth.IsTapped = true;
            game.Use(0, behemoth, "Return a land");
            Finish(game, "Forest");
            Assert.That((land.Zone, behemoth.IsTapped, behemoth.HasKeyword(Keyword.Hexproof)), Is.EqualTo((ZoneType.Hand, false, true)));
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game, "Bear");
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1), "attack");
            game.Attack((bear, At(2)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Submit(new DeclareAttackers(1));
        }

        [Test]
        public void ProtectorOfTheWastesNeedsDifferentControllers()
        {
            var game = Start();
            var rocks = new[] { game.Put(1, Rock), game.Put(1, Glow), game.Put(2, Rock) };
            game.Cast(0, Real("Protector of the Wastes"), "WWWWWW");
            game.ResolveStack();
            game.Say("Glow");
            Assert.That(game.Options.Count(o => o.Contains("Rock")), Is.EqualTo(1));
            Finish(game, "Rock");
            Assert.That(rocks.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Exile, ZoneType.Exile }));
        }

        [Test]
        public void LivingBreakthroughForbidsTheSameManaValue()
        {
            var game = Start();
            var saga = game.Put(0, TwoFaced("Inventive Iteration"));
            for (var i = 0; i < 3; i++)
            {
                game.Resolve(0, Chapter, "U", At(saga));
                Finish(game, "Yes");
            }
            Assert.That(saga.Name, Is.EqualTo("Living Breakthrough"));
            game.Resolve(0, TestGame.Bear, "GG");
            Finish(game);
            game.Pass();
            var (two, one) = (game.Put(1, MockDecks.Card("Two", "{1}{W}", "Instant", "You gain 1 life."), ZoneType.Hand), game.Put(1, Hymn, ZoneType.Hand));
            game.GiveMana(1, "WW");
            Assert.That((CanCast(game, 1, two), CanCast(game, 1, one)), Is.EqualTo((false, true)));
        }

        [Test]
        public void LootUsesEachExhaustAbilityOnce()
        {
            var game = Start();
            var loot = game.Put(0, Real("Loot, the Pathfinder"));
            game.GiveMana(0, "UU");
            game.Use(0, loot, "Draw three");
            game.ResolveStack();
            loot.IsTapped = false;
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(3));
            game.AssertRejected(new ActivateAbility(0, loot.InstanceId, loot.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Draw three"))), "");
            game.GiveMana(0, "R");
            game.Use(0, loot, "3 damage", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void SaheeliGivesAffinityAndCopiesArtifacts()
        {
            var game = Start();
            var saheeli = game.Put(0, Real("Saheeli, the Gifted"));
            for (var i = 0; i < 3; i++) game.Put(0, Rock);
            game.Use(0, saheeli, "affinity");
            game.ResolveStack();
            var (ball, second) = (game.Put(0, Creature("Ogre", "{3}{R}", 3, 3), ZoneType.Hand), game.Put(0, Creature("Ogre", "{3}{R}", 3, 3), ZoneType.Hand));
            game.GiveMana(0, "RR");
            CastIt(game, 0, ball);
            game.ResolveStack();
            Assert.That((ball.Zone, CanCast(game, 0, second)), Is.EqualTo((ZoneType.Battlefield, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            AddCounters(game, saheeli, CounterType.Loyalty, 7);
            game.Use(0, saheeli, "For each artifact");
            game.ResolveStack();
            Assert.That(game.Named(0, "Rock"), Has.Count.EqualTo(6));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Rock"), Has.Count.EqualTo(3));
        }

        [Test]
        public void DauntlessBodyguardProtectsTheChosenCreature()
        {
            var game = Start();
            var (bear, other) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{1}{W}", 2, 2)));
            var guard = game.Cast(0, Real("Dauntless Bodyguard"), "W");
            Finish(game, "Bear");
            game.Use(0, guard, "Sacrifice");
            Finish(game);
            game.Resolve(0, Murder, "B", At(bear));
            game.Resolve(0, Murder, "B", At(other));
            Assert.That((bear.Zone, other.Zone, guard.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void GarnaReturnsWhatDiedOrWasDiscardedThisTurn()
        {
            var game = Start();
            var old = game.Put(0, TestGame.Bear);
            game.Resolve(0, Murder, "B", At(old));
            game.Main(0);
            EmptyHands(game);
            var (bear, card) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{1}{W}", 2, 2), ZoneType.Hand));
            game.Resolve(0, Murder, "B", At(bear));
            game.Cast(0, MockDecks.Card("Mind Rot", "{B}", "Sorcery", "Target player discards a card."), "B", At(0));
            Finish(game);
            game.Cast(0, Real("Garna, the Bloodflame"), "BBBBR");
            Finish(game);
            Assert.That((old.Zone, bear.Zone, card.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void KenessosScriesOneMore()
        {
            var game = Start();
            var kenessos = game.Put(0, Real("Kenessos, Priest of Thassa"));
            var cards = Enumerable.Range(0, 3).Select(i => game.PutOnTop(0, TestGame.Bear)).Reverse().ToList();
            game.Cast(0, Scry(1), "U");
            Finish(game, "bottom", "Bottom");
            Assert.That(game.Player(0).Library[0], Is.EqualTo(cards[2]), "Two cards went to the bottom.");
            var kraken = game.PutOnTop(0, Creature("Sea Beast", "{8}", 8, 8, "Kraken"));
            game.GiveMana(0, "GGGG");
            game.Use(0, kenessos, "Look at the top card");
            Finish(game, "Put", "Yes");
            Assert.That(kraken.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void HuntedByTheFamilyLetsEachControllerChoose()
        {
            var game = Start();
            var (giant, bear) = (game.Put(1, Creature("Giant", "{6}", 6, 6)), game.Put(2, TestGame.Bear));
            game.Cast(0, Real("Hunted by The Family"), "UUUUUUU", At(giant), At(bear));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            game.Choose(1);
            Finish(game);
            Assert.That((giant.Power, giant.Effective.HasType("Human"), bear.Power, game.Named(0, "Bear").Count), Is.EqualTo((1, true, 2, 1)));
        }

        [Test]
        public void HeroicFeastGrowsAsManyCreaturesAsLifeWasGained()
        {
            var game = Start();
            game.Put(0, Real("Heroic Feast"));
            var bears = Enumerable.Range(0, 4).Select(i => game.Put(0, Creature("Bear " + i, "{G}", 2, 2))).ToList();
            game.Cast(0, Hymn, "W");
            game.ResolveStack();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++) game.Choose(0);
            Finish(game);
            Assert.That(bears.Count(b => Counters(b) == 1), Is.EqualTo(3));
        }

        [Test]
        public void YidrisGivesCascadeForTheRestOfTheTurn()
        {
            var game = Start();
            var yidris = game.Put(0, Real("Yidris, Maelstrom Wielder"));
            game.Attack((yidris, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.PutOnTop(0, Tale);
            var life = game.Player(2).Life;
            game.Cast(0, TestGame.Bear, "GG");
            Finish(game, "Cast", "Yes");
            Assert.That(game.Player(2).Life, Is.EqualTo(life - 1));
        }

        [Test]
        public void CurseOfMisfortunesFindsAnotherCurse()
        {
            var game = Start();
            game.Cast(0, Real("Curse of Misfortunes"), "BBBBB", At(1));
            Finish(game);
            CardDefinition Curse(string name) => MockDecks.Card(name, "{B}", "Enchantment — Aura Curse", "Enchant player");
            game.PutOnTop(0, Real("Curse of Misfortunes"));
            var curse = game.PutOnTop(0, Curse("Curse of Rain"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            if (game.Options.Any(o => o.Contains("Yes"))) game.Say("Yes");
            Assert.That(game.Options, Has.None.Contains("Misfortunes"));
            Finish(game, "Curse of Rain");
            Assert.That((curse.Zone, curse.AttachedToPlayerId), Is.EqualTo((ZoneType.Battlefield, (int?)1)));
        }

        [Test]
        public void ReprocessDrawsForEachSacrifice()
        {
            var game = Start();
            var cards = new[] { game.Put(0, Rock), game.Put(0, TestGame.Bear), game.Put(0, TestGame.Forest), game.Put(0, Glow) };
            game.Cast(0, Real("Reprocess"), "BBBB");
            Finish(game, "Rock", "Forest", "Done");
            Assert.That((cards.Count(c => c.Zone == ZoneType.Graveyard), game.Player(0).Hand.Count), Is.EqualTo((2, 2)));
        }

        [Test]
        public void HuntingWildsWakesTheForestsItFound()
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.PutOnTop(0, TestGame.Forest);
            var old = game.Put(0, TestGame.Forest);
            old.IsTapped = true;
            var wilds = game.Put(0, Real("Hunting Wilds"), ZoneType.Hand);
            game.GiveMana(0, "GGGGGGGG");
            game.Submit(new CastSpell(0, wilds.InstanceId));
            Finish(game, "Kicker", "Forest");
            var found = game.Named(0, "Forest").Where(f => f != old).ToList();
            Assert.That(found.Select(f => (f.IsTapped, f.Power, f.HasKeyword(Keyword.Haste))), Is.EqualTo(new[] { (false, 3, true), (false, 3, true) }));
            Assert.That((old.IsTapped, old.IsCreature), Is.EqualTo((true, false)));
        }

        [Test]
        public void ConvertToSlimeCountsWhatItDestroyed()
        {
            var game = Start();
            foreach (var card in new[] { Bolt, Tale, TestGame.Forest }) game.Put(0, card, ZoneType.Graveyard);
            var (rock, bear) = (game.Put(1, Rock), game.Put(1, TestGame.Bear));
            game.Cast(0, Real("Convert to Slime"), "BGGGG", At(rock), At(bear));
            Finish(game);
            Assert.That(game.Named(0, "Ooze"), Is.Empty, "Instant, sorcery and land are three types, and this card is still on the stack.");
            game.Put(0, Rock, ZoneType.Graveyard);
            game.Cast(0, Real("Convert to Slime"), "BGGGG", At(game.Put(1, Rock)), At(game.Put(1, TestGame.Bear)));
            Finish(game);
            Assert.That(game.Named(0, "Ooze").Single().Power, Is.EqualTo(5));
        }

        [Test]
        public void GethsSummonsLooksForPoisonedOpponents()
        {
            var game = Start();
            var mine = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var theirs = new[] { game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(2, TestGame.Bear, ZoneType.Graveyard) };
            ((IGameEffects)game.Engine).AddPoison(1, 3);
            game.GiveMana(0, "BBBB");
            var summons = game.Put(0, Real("Geth's Summons"), ZoneType.Hand);
            game.Submit(new CastSpell(0, summons.InstanceId));
            Finish(game, "Bear");
            Assert.That((mine.Zone, theirs[0].Zone, theirs[0].ControllerId, theirs[1].Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0, ZoneType.Graveyard)));
        }

        [Test]
        public void KioraCastsSomethingSmallerThanTheSeaCreature()
        {
            var game = Start();
            game.Put(0, Real("Kiora, Sovereign of the Deep"));
            game.PutOnTop(0, Creature("Giant", "{6}", 6, 6));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, Creature("Eel", "{2}{U}", 3, 3, "Serpent"), "UUU");
            game.ResolveStack();
            Assert.That(game.Options, Has.None.Contains("Giant"));
            Finish(game, "Bear");
            Assert.That((bear.Zone, game.Named(0, "Giant").Count), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void JawsBitesForArtifactsThatAreDestroyedOrSacrificed()
        {
            var game = Start();
            game.Put(0, Real("Jaws, Relentless Predator"));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(game.Put(1, Rock)));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((39, 39)));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(game.Put(1, MockDecks.Card("Golem", "{5}", "Artifact Creature — Golem", "", 4, 4))));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(39), "That was a creature.");
        }

        [Test]
        public void SinRepeatsForEachLand()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Sin, Spira's Punishment"), "BBBBBGU");
            Finish(game);
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Forest").Count + game.Player(0).Graveyard.Count), Is.EqualTo((1, 3)));
            Assert.That(game.Named(0, "Bear").Single().IsTapped, Is.True);
        }

        [Test]
        public void MutatedCultistTurnsCountersIntoMana()
        {
            var game = Start();
            var walker = game.Put(1, Walker());
            game.Cast(0, Real("Mutated Cultist"), "BBB");
            Finish(game, "Walker");
            Assert.That(walker.Zone, Is.EqualTo(ZoneType.Graveyard));
            var (giant, second) = (game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Hand), game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Hand));
            game.GiveMana(0, "CCCC");
            CastIt(game, 0, giant);
            game.ResolveStack();
            Assert.That((giant.Zone, game.Player(0).ManaPool.Total, CanCast(game, 0, second)), Is.EqualTo((ZoneType.Battlefield, 2, false)));
        }

        [Test]
        public void VampireNocturnusLooksAtTheTopCard()
        {
            var game = Start();
            game.Put(0, Real("Vampire Nocturnus"));
            var vampire = game.Put(0, Creature("Bat Lord", "{B}", 1, 1, "Vampire"));
            game.PutOnTop(0, Tale);
            Assert.That((vampire.Power, vampire.HasKeyword(Keyword.Flying)), Is.EqualTo((3, true)));
            game.PutOnTop(0, Bolt);
            Assert.That((vampire.Power, vampire.HasKeyword(Keyword.Flying)), Is.EqualTo((1, false)));
        }

        [Test]
        public void AzogGivesAnArmyToTheController()
        {
            foreach (var owner in new[] { 0, 1 })
            {
                var game = Start();
                var giant = game.Put(owner, Creature("Giant", "{6}", 6, 5));
                game.Cast(0, Real("Azog, Moria's Ruin"), "BBB");
                Finish(game, "Giant");
                var army = game.Player(owner).Battlefield.Single(c => c.IsToken);
                Assert.That((giant.Zone, Counters(army), army.Effective.HasType("Goblin"), game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 6, true, owner == 0 ? 1 : 0)));
            }
        }

        [Test]
        public void QuakebringerWorksFromTheGraveyardWithAGiant()
        {
            foreach (var hasGiant in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Quakebringer"), ZoneType.Graveyard);
                if (hasGiant) game.Put(0, Creature("Big One", "{6}", 6, 6, "Giant"));
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Assert.That(game.Player(1).Life, Is.EqualTo(hasGiant ? 38 : 40));
            }
        }

        [Test]
        public void BloodlordGivesBloodthirstToVampireSpells()
        {
            var game = Start();
            game.Put(0, Real("Bloodlord of Vaasgoth"));
            var first = game.Cast(0, Creature("Bat Lord", "{B}", 1, 1, "Vampire"), "B");
            Finish(game);
            game.Resolve(0, Bolt, "R", At(1));
            var second = game.Cast(0, Creature("Bat Lord", "{B}", 1, 1, "Vampire"), "B");
            Finish(game);
            Assert.That((Counters(first), Counters(second)), Is.EqualTo((0, 3)));
        }

        [Test]
        public void MaliciousAfflictionIsCopiedAfterADeath()
        {
            var game = Start();
            game.Resolve(0, Murder, "B", At(game.Put(1, TestGame.Bear)));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, Creature("Ox", "{1}{W}", 2, 2)) };
            game.Cast(0, Real("Malicious Affliction"), "BB", At(bears[0]));
            Finish(game, "Copy", "Yes", "Ox");
            Assert.That(bears.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TamiyoCompleatedSageMakesACopyAndANotebook()
        {
            var game = Start();
            var tamiyo = game.Put(0, Real("Tamiyo, Compleated Sage"));
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.GiveMana(0, "");
            var minus = tamiyo.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Exile target nonland"));
            game.Submit(new ActivateAbility(0, tamiyo.InstanceId, minus));
            Finish(game, "X = 2", "Bear");
            Assert.That((game.Named(0, "Bear").Count(b => b.IsToken), tamiyo.Loyalty), Is.EqualTo((1, 3)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            AddCounters(game, tamiyo, CounterType.Loyalty, 7);
            game.Use(0, tamiyo, "Notebook");
            game.ResolveStack();
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            Assert.That((game.Named(0, "Tamiyo's Notebook").Count, CanCast(game, 0, giant)), Is.EqualTo((1, true)));
        }

        [Test]
        public void ChoreographedSparksCopiesACreatureSpell()
        {
            var game = Start();
            var ox = game.Cast(0, MockDecks.Card("Fast Ox", "{W}", "Creature — Ox", "", 2, 2), "W");
            var sparks = game.Put(0, Real("Choreographed Sparks"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, sparks.InstanceId));
            Finish(game, "Copy target creature", "Fast Ox");
            Assert.That((ox.Zone, game.Named(0, "Fast Ox").Count, game.Named(0, "Fast Ox").Count(c => c.HasKeyword(Keyword.Haste))), Is.EqualTo((ZoneType.Battlefield, 2, 1)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Fast Ox"), Is.EqualTo(new[] { ox }));
        }

        [Test]
        public void GeyadroneDihadaTakesWhatIsCorrupted()
        {
            var game = Start();
            var dihada = game.Put(0, Real("Geyadrone Dihada"));
            var (bear, ox) = (game.Put(1, TestGame.Bear), game.Put(2, Creature("Ox", "{1}{W}", 2, 2)));
            game.Submit(new ActivateAbility(0, dihada.InstanceId, 0, new[] { At(bear) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Life, bear.GetCounters("corruption")), Is.EqualTo((38, 42, 1)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(dihada))));
            var loyalty = dihada.Loyalty;
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(dihada.Loyalty, Is.EqualTo(loyalty), "It has protection from what has corruption counters.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            AddCounters(game, dihada, CounterType.Loyalty, 7);
            game.Use(0, dihada, "Gain control of each");
            game.ResolveStack();
            Assert.That((bear.ControllerId, ox.ControllerId), Is.EqualTo((0, 2)));
        }

        [Test]
        public void EtherealValkyrieForetellsForLess()
        {
            var game = Start();
            var giant = game.Put(0, Creature("Giant", "{4}{G}", 6, 6), ZoneType.Hand);
            game.Cast(0, Real("Ethereal Valkyrie"), "WWWWWU");
            Finish(game, "Giant");
            game.GiveMana(0, "GGG");
            Assert.That((giant.Zone, giant.IsKnownTo(1), CanCast(game, 0, giant)), Is.EqualTo((ZoneType.Exile, false, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GGG");
            CastIt(game, 0, giant);
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LightstallInquisitorTaxesTheExiledCards()
        {
            var game = Start();
            var (bear, land) = (game.Put(1, TestGame.Bear, ZoneType.Hand), game.Put(2, TestGame.Forest, ZoneType.Hand));
            game.Cast(0, Real("Lightstall Inquisitor"), "W");
            Finish(game);
            Assert.That((bear.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.Main(1);
            game.GiveMana(1, "GG");
            Assert.That(CanCast(game, 1, bear), Is.False);
            game.GiveMana(1, "G");
            CastIt(game, 1, bear);
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Main(2);
            game.Submit(new PlayLand(2, land.InstanceId));
            Assert.That((land.Zone, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void GollumPlaysAGuessingGame()
        {
            var game = Start();
            var gollum = game.Put(0, Real("Gollum, Scheming Guide"));
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, TestGame.Forest);
            game.Attack((gollum, At(1)));
            game.ResolveStack();
            while (game.State.PendingChoice.PlayerId == 0) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o == "Land" || o == "P1")));
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("a land?"));
            game.Say("No");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, gollum.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo((1, true)));
        }

        [Test]
        public void ZurgoAndOjutaiReturnOneOfTheDragons()
        {
            var game = Start();
            var zurgo = game.Resolve(0, Real("Zurgo and Ojutai"), "UURRW");
            Assert.That(zurgo.HasKeyword(Keyword.Hexproof), Is.True);
            var bolt = game.PutOnTop(0, Bolt);
            game.Attack((zurgo, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Bolt", "Return Zurgo", "Yes");
            Assert.That((bolt.Zone, zurgo.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void BelligerentYearlingTakesThePowerOfAnother()
        {
            var game = Start();
            var yearling = game.Put(0, Real("Belligerent Yearling"));
            game.Cast(0, Creature("Rex", "{G}", 7, 6, "Dinosaur"), "G");
            Finish(game, "Yes", "base power");
            Assert.That((yearling.Power, yearling.Toughness), Is.EqualTo((7, 2)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(yearling.Power, Is.EqualTo(3));
        }

        [Test]
        public void SpellsThatCopyThemselvesWhenTheyAreCast()
        {
            var game = Start();
            game.Cast(0, Real("Brass Knuckles"), "CCCC");
            Finish(game);
            Assert.That((game.Named(0, "Brass Knuckles").Count, game.Named(0, "Brass Knuckles").Count(c => c.IsToken)), Is.EqualTo((2, 1)));
            for (var i = 0; i < 8; i++) game.Put(0, Creature("Bear " + i, "{G}", 2, 2), ZoneType.Graveyard);
            var marvels = game.Cast(0, Real("Bygone Marvels"), "GG", At(game.Player(0).Graveyard[0]));
            Finish(game, "new target", "New", "Yes", "Bear 1", "Bear 2");
            Assert.That((marvels.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, 2)));
        }

        // ---------------------------------------------------------------- Choices of several players, and abilities that stay for a while

        [Test]
        public void ElvishMarinerCountsTheCardsLookedAt()
        {
            var game = Start();
            game.Put(0, Real("Elvish Mariner"));
            var rocks = Enumerable.Range(0, 3).Select(i => game.Put(1, Creature("Ox " + i, "{G}", 2, 2))).ToList();
            game.Cast(0, Scry(2), "U");
            Finish(game, "top", "Top", "Keep", "Ox 0", "Ox 1", "Ox 2");
            Assert.That(rocks.Count(r => r.IsTapped), Is.EqualTo(2));
        }

        [Test]
        public void MythosOfSnapdaxKeepsOneOfEachAndYouChooseForExtraMana()
        {
            foreach (var isYours in new[] { false, true })
            {
                var game = Start(2);
                var (bear, giant, rock) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 6, 6)), game.Put(1, Rock));
                game.Put(0, TestGame.Bear);
                game.Put(0, TestGame.Bear);
                game.Cast(0, Real("Mythos of Snapdax"), isYours ? "WWBR" : "WWGG");
                game.ResolveStack();
                for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
                {
                    if (game.Options.Any(o => o.Contains("Giant"))) Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(isYours ? 0 : 1));
                    game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(isYours ? "Bear" : "Giant"))));
                }
                Assert.That((bear.Zone, giant.Zone, rock.Zone, game.Named(0, "Bear").Count), Is.EqualTo((isYours ? ZoneType.Battlefield : ZoneType.Graveyard, isYours ? ZoneType.Graveyard : ZoneType.Battlefield, ZoneType.Battlefield, 1)));
            }
        }

        [Test]
        public void TheAesirEscapeValhallaRemembersTheExiledCard()
        {
            var game = Start();
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear);
            var saga = game.Cast(0, Real("The Aesir Escape Valhalla"), "GGG");
            Finish(game, "Giant");
            Assert.That((giant.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 46)));
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game, "Bear");
            Assert.That(Counters(bear), Is.EqualTo(6));
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            Assert.That((giant.Zone, saga.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void UnderdarkRiftPutsSomethingBeneathOtherCards()
        {
            var game = Start();
            var (rift, bear) = (game.Put(0, Real("Underdark Rift")), game.Put(1, TestGame.Bear));
            game.GiveMana(0, "CCCCC");
            game.Use(0, rift, "Roll a d10", At(bear));
            game.ResolveStack();
            var place = game.Player(1).Library.ToList().IndexOf(bear);
            Assert.That((rift.Zone, place >= 1 && place <= 10), Is.EqualTo((ZoneType.Exile, true)), place.ToString());
        }

        [Test]
        public void PlagueOfVerminRepeatsUntilNobodyPays()
        {
            var game = Start();
            game.Cast(0, Real("Plague of Vermin"), "BBBBBBB");
            game.ResolveStack();
            var answers = new System.Collections.Generic.Queue<string>(new[] { "3", "0", "2", "1", "0", "0", "0", "0", "0" });
            while (game.State.PendingChoice != null) game.Choose(game.Options.IndexOf(answers.Count > 0 ? answers.Dequeue() : "0"));
            Assert.That(new[] { 0, 1, 2 }.Select(i => (game.Player(i).Life, game.Named(i, "Rat").Count)), Is.EqualTo(new[] { (36, 4), (40, 0), (38, 2) }));
        }

        [Test]
        public void LeaderDrawsBeforeConniving()
        {
            var game = Start();
            var leader = game.Put(0, Real("Leader, Super-Genius"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.PutOnTop(0, TestGame.Bear);
            game.PutOnTop(0, TestGame.Bear);
            Finish(game, "Leader", "Bear");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, Counters(leader)), Is.EqualTo((1, 1, 1)));
        }

        [Test]
        public void AzulaPlaysWhatTheOpponentGaveUp()
        {
            var game = Start();
            var (bear, bolt) = (game.Put(1, TestGame.Bear), game.Put(1, Bolt, ZoneType.Graveyard));
            game.Cast(0, Real("Azula, Cunning Usurper"), "UUBBB");
            Finish(game, "P1");
            Assert.That((bear.Zone, bolt.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.GiveMana(0, "WWW");
            CastIt(game, 0, bear);
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId, CanCast(game, 0, bolt)), Is.EqualTo((ZoneType.Battlefield, 0, true)));
        }

        [Test]
        public void HavocEaterGoadsOneCreatureOfEachOpponent()
        {
            var game = Start();
            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(2, Creature("Giant", "{6}", 6, 6)));
            var eater = game.Cast(0, Real("Havoc Eater"), "RRRRRRR");
            Finish(game, "Bear", "Giant");
            Assert.That(Counters(eater), Is.EqualTo(8));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1), "attack");
            Assert.That(CanAttack(game, bear, 2) && giant.Zone == ZoneType.Battlefield, Is.True);
        }

        [Test]
        public void OversimplifyMakesOneFractalForEachPlayer()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            game.Put(1, Creature("Giant", "{6}", 6, 6));
            game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Oversimplify"), "GGGGU");
            Finish(game);
            Assert.That(new[] { 0, 1 }.Select(i => game.Named(i, "Fractal").Single().Power), Is.EqualTo(new[] { 2, 8 }));
            Assert.That(game.Named(2, "Fractal"), Is.Empty, "Nothing of the third player was exiled, so that Fractal is 0/0.");
        }

        [Test]
        public void VincentsLimitBreakBringsTheCreatureBack()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            ((IGameEffects)game.Engine).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            var mine = game.Put(0, TestGame.Bear);
            var spell = game.Put(0, Real("Vincent's Limit Break"), ZoneType.Hand);
            game.GiveMana(0, "BBCCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "Hellmasker", "Bear");
            Assert.That((mine.Power, mine.Toughness), Is.EqualTo((7, 2)));
            game.Resolve(0, Murder, "B", At(mine));
            Finish(game);
            Assert.That((mine.Zone, mine.IsTapped, mine.Power), Is.EqualTo((ZoneType.Battlefield, true, 2)));
        }

        [Test]
        public void TaskmasterCopiesUntilYourNextTurn()
        {
            var game = Start();
            var (taskmaster, giant) = (game.Put(0, Real("Taskmaster, Mercenary Mimic")), game.Put(1, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game, "Giant");
            Assert.That((taskmaster.Name, taskmaster.Power, taskmaster.Effective.HasType("Villain"), taskmaster.Effective.HasType("Legendary"), giant.Zone),
                Is.EqualTo(("Taskmaster, Mercenary Mimic", 6, true, true, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.EndStep, 2);
            Assert.That(taskmaster.Power, Is.EqualTo(6));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(taskmaster.Power, Is.EqualTo(3));
        }

        [Test]
        public void AnaxMakesTwoSatyrsForAStrongCreature()
        {
            var game = Start();
            var anax = game.Put(0, Real("Anax, Hardened in the Forge"));
            game.Resolve(0, Murder, "B", At(game.Put(0, TestGame.Bear)));
            Finish(game);
            Assert.That((anax.Power, game.Named(0, "Satyr").Count), Is.EqualTo((2, 1)));
            game.Resolve(0, Murder, "B", At(game.Put(0, Creature("Giant", "{6}", 6, 6))));
            Finish(game);
            Assert.That(game.Named(0, "Satyr"), Has.Count.EqualTo(3));
        }

        [Test]
        public void SpiderMan2099WaitsForYourFourthTurn()
        {
            var game = Start(2);
            for (var turn = 1; turn < 5; turn++)
            {
                EmptyHands(game);
                var spider = game.Put(0, Real("Spider-Man 2099"), ZoneType.Hand);
                game.GiveMana(0, "UR");
                Assert.That(CanCast(game, 0, spider), Is.EqualTo(turn == 4), "Turn " + turn);
                if (turn < 4) game.Main(0);
            }
            CastIt(game, 0, game.Player(0).Hand.Single());
            game.ResolveStack();
            var old = game.Put(0, MockDecks.Card("Old Bear", "{G}", "Creature — Bear", "You may cast this card from your graveyard.", 2, 2), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            CastIt(game, 0, old);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void TovolarMakesItNight()
        {
            var game = Start();
            var tovolar = game.Put(0, TwoFaced("Tovolar, Dire Overlord"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature("Wolf " + i, "{G}", 2, 2, "Wolf"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((tovolar.Name, game.State.IsNight.Value), Is.EqualTo(("Tovolar, the Midnight Scourge", true)));
            game.GiveMana(0, "RGCC");
            var wolf = game.Named(0, "Wolf 0").Single();
            game.Submit(new ActivateAbility(0, tovolar.InstanceId, 0, new[] { At(wolf) }));
            Finish(game, "X = 2");
            Assert.That((wolf.Power, wolf.HasKeyword(Keyword.Trample)), Is.EqualTo((4, true)));
        }

        [Test]
        public void SearchForBlexCostsLifeForEachCard()
        {
            var game = Start();
            for (var i = 0; i < 5; i++) game.PutOnTop(0, Creature("Card " + i, "{G}", 1, 1));
            var blex = game.Put(0, TwoFaced("Blex, Vexing Pest"), ZoneType.Hand);
            game.GiveMana(0, "BBBB");
            game.Submit(new CastSpell(0, blex.InstanceId, 1));
            game.ResolveStack();
            var labels = string.Join("/", game.Options);
            Finish(game, "Card 0", "Card 3", "Done", "No more", "rest", "Nothing");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life, game.Player(0).Graveyard.Count), Is.EqualTo((2, 34, 4)), labels);
        }

        [Test]
        public void EndlessDetourAlsoAimsAtSpellsAndGraveyards()
        {
            var game = Start();
            var dead = game.Put(1, TestGame.Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Endless Detour"), "GWU", At(dead));
            Finish(game, "op");
            Assert.That((dead.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Library, (PendingChoice)null)));
            var bolt = game.Cast(0, Bolt, "R", At(1));
            game.Cast(0, Real("Endless Detour"), "GWU", At(bolt));
            Finish(game);
            Assert.That((bolt.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Library, 40)));
        }

        [Test]
        public void HenzieGivesBlitz()
        {
            var game = Start();
            var henzie = game.Put(0, Real("Henzie \"Toolbox\" Torre"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "BRG");
            CastIt(game, 0, henzie);
            game.ResolveStack();
            var giant = game.Put(0, Creature("Giant", "{4}{G}", 6, 6), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, giant.InstanceId));
            Finish(game, "litz");
            Assert.That((giant.Zone, giant.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)), "One cast of the commander makes blitz {1} cheaper.");
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((giant.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void EtrataTheSilencerCountsThreeHits()
        {
            var game = Start();
            var targets = Enumerable.Range(0, 3).Select(i => game.Put(1, Creature("Ox " + i, "{G}", 0, 2))).ToList();
            for (var i = 0; i < 3; i++)
            {
                var etrata = game.Put(0, Real("Etrata, the Silencer"));
                game.Main(0);
                game.Attack((etrata, At(1)));
                game.AdvanceTo(TurnStep.CombatDamage);
                Finish(game, "Ox " + i);
                Assert.That((etrata.Zone, targets[i].Zone, game.Player(1).HasLost), Is.EqualTo((ZoneType.Library, ZoneType.Exile, i == 2)));
            }
        }

        [Test]
        public void AyaraDrainsAndReturnsThings()
        {
            var game = Start();
            var ayara = game.Put(0, TwoFaced("Ayara, Widow of the Realm"));
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6));
            game.Use(0, ayara, "Sacrifice another", At(1));
            Finish(game, "Giant");
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((34, 46)));
            game.GiveMana(0, "RRRRRR");
            game.Use(0, ayara, "Transform");
            Finish(game);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Giant");
            Assert.That((giant.Zone, giant.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void UnidentifiedHovershipGivesDreadToTheOwner()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var ship = game.Cast(0, Real("Unidentified Hovership"), "WWW");
            Finish(game, "Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(ship));
            Finish(game);
            Assert.That((bear.Zone, game.Player(1).Battlefield.Count(c => c.IsFaceDown)), Is.EqualTo((ZoneType.Exile, 1)));
        }

        [Test]
        public void AnzragsRampageCountsAllDestroyedArtifacts()
        {
            var game = Start();
            var mine = game.Put(0, Rock);
            for (var i = 0; i < 2; i++) game.Put(1, Rock);
            game.PutOnTop(0, Creature("Giant", "{6}", 6, 6));
            var top = game.PutOnTop(0, TestGame.Forest);
            game.Cast(0, Real("Anzrag's Rampage"), "RRRRR");
            Finish(game, "Giant", "Yes");
            var giant = game.Named(0, "Giant").Single();
            Assert.That((mine.Zone, top.Zone, giant.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void CacophonyUnleashedBecomesAGod()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var enchantment = game.Cast(0, Real("Cacophony Unleashed"), "BBBBBBB");
            Finish(game);
            Assert.That((bear.Zone, enchantment.IsCreature, enchantment.Power, enchantment.HasKeyword(Keyword.Menace)), Is.EqualTo((ZoneType.Graveyard, true, 6, true)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(enchantment.IsCreature, Is.False);
        }

        [Test]
        public void JonIrenicusGivesACreatureAwayForGood()
        {
            var game = Start();
            game.Put(0, Real("Jon Irenicus, Shattered One"));
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Bear", "P1");
            Assert.That((bear.ControllerId, Counters(bear), bear.IsTapped), Is.EqualTo((1, 2, true)));
            game.Main(1);
            game.Cast(1, MockDecks.Card("Bad Day", "{B}", "Sorcery", "Target player sacrifices a creature."), "B", At(1));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield), "It can't be sacrificed.");
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void GreatHallBecomesAWizardForGood()
        {
            var game = Start();
            var hall = game.Put(0, Real("Great Hall of the Biblioplex"));
            game.GiveMana(0, "CCCCC");
            game.Use(0, hall, "becomes a 2/4");
            game.ResolveStack();
            game.Resolve(0, Hymn, "W");
            Finish(game);
            Assert.That((hall.Power, hall.Toughness, hall.Effective.HasType("Land")), Is.EqualTo((3, 4, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((hall.IsCreature, hall.Power), Is.EqualTo((true, 2)));
        }

        [Test]
        public void FeastOfTheVictoriousDeadSharesItsCounters()
        {
            var game = Start();
            game.Put(0, Real("Feast of the Victorious Dead"));
            foreach (var player in new[] { 0, 1, 2 }) game.Resolve(0, Murder, "B", At(game.Put(player, TestGame.Bear)));
            var (ox, bear) = (game.Put(0, Creature("Ox", "{1}{W}", 2, 2)), game.Put(0, TestGame.Bear));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Ox");
            Assert.That((game.Player(0).Life, Counters(ox) + Counters(bear)), Is.EqualTo((43, 3)));
        }

        [Test]
        public void RootweaverDruidGetsOneOfTheLands()
        {
            var game = Start(2);
            for (var i = 0; i < 3; i++) game.PutOnTop(1, TestGame.Forest);
            game.Cast(0, Real("Rootweaver Druid"), "GGG");
            Finish(game, "Yes", "Search", "Forest");
            Assert.That((game.Named(0, "Forest").Count, game.Named(1, "Forest").Count, game.Named(1, "Forest").All(f => f.IsTapped)), Is.EqualTo((1, 2, true)));
        }

        [Test]
        public void DanseMacabreAddsTheToughness()
        {
            var game = Start(2);
            var wall = game.Put(0, Creature("Wall", "{4}", 0, 15));
            var giant = game.Put(1, Creature("Giant", "{6}", 6, 6));
            game.Cast(0, Real("Danse Macabre"), "BBBBB");
            Finish(game, "Giant", "Wall");
            Assert.That((wall.ControllerId, wall.Zone, giant.ControllerId, giant.Zone), Is.EqualTo((0, ZoneType.Battlefield, 0, ZoneType.Battlefield)), "At least 16 returns both.");
        }

        [Test]
        public void BismuthMindrenderPaysWithLife()
        {
            var game = Start();
            var eldrazi = game.Put(0, Real("Bismuth Mindrender"));
            game.PutOnTop(1, Creature("Giant", "{6}", 6, 6));
            game.PutOnTop(1, TestGame.Forest);
            game.Attack((eldrazi, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Cast", "Yes");
            Assert.That((game.Named(0, "Giant").Count, game.Player(0).Life), Is.EqualTo((1, 34)));
        }

        // ---------------------------------------------------------------- Equipment, planeswalkers and more cards in exile

        [Test]
        public void GodsendExilesABlockerAndForbidsItsName()
        {
            var game = Start();
            var (godsend, bear, wall) = (game.Put(0, Real("Godsend")), game.Put(0, TestGame.Bear), game.Put(1, Creature("Wall", "{W}", 0, 9)));
            godsend.AttachedToId = bear.InstanceId;
            game.Fight(bear, At(1), wall);
            Finish(game, "Wall", "Yes");
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(1);
            var (same, other) = (game.Put(1, Creature("Wall", "{W}", 0, 9), ZoneType.Hand), game.Put(1, Creature("Ox", "{W}", 2, 2), ZoneType.Hand));
            game.GiveMana(1, "WW");
            Assert.That((CanCast(game, 1, same), CanCast(game, 1, other)), Is.EqualTo((false, true)));
        }

        [Test]
        public void KaitoActsTwiceAfterReturningACreature()
        {
            var game = Start();
            var (kaito, bear) = (game.Put(0, Real("Kaito, Dancing Shadow")), game.Put(0, TestGame.Bear));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Return Bear", "Bear", "Yes");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            game.AdvanceTo(TurnStep.PostcombatMain);
            for (var i = 0; i < 2; i++)
            {
                game.Use(0, kaito, "Draw a card");
                game.ResolveStack();
            }
            game.AssertRejected(new ActivateAbility(0, kaito.InstanceId, 1), "");
        }

        [Test]
        public void UginsNexusTakesATurnWhenItIsDestroyed()
        {
            var game = Start();
            var nexus = game.Put(0, Real("Ugin's Nexus"));
            game.Resolve(0, MockDecks.Card("More Time", "{U}", "Sorcery", "Take an extra turn after this one."), "U");
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1), "The extra turn was skipped.");
            game.Main(1);
            game.Resolve(1, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(nexus));
            Finish(game);
            Assert.That(nexus.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
        }

        [Test]
        public void ArnaDoublesCountersAndCopiesAttachments()
        {
            var game = Start();
            game.Put(0, Real("Arna Kennerüd, Skycaptain"));
            var (bear, sword) = (game.Put(0, TestGame.Bear), game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}")));
            sword.AttachedToId = bear.InstanceId;
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 2);
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((Counters(bear), game.Named(0, "Sword").Count(s => s.AttachedToId == bear.InstanceId), bear.Power), Is.EqualTo((4, 2, 8)));
        }

        [Test]
        public void SuppressionRayStunsForEnergy()
        {
            var game = Start();
            ((IGameEffects)game.Engine).AddPlayerCounters(0, "energy", 2);
            var oxen = Enumerable.Range(0, 3).Select(i => game.Put(1, Creature("Ox " + i, "{G}", 2, 2))).ToList();
            var ray = game.Put(0, TwoFaced("Suppression Ray"), ZoneType.Hand);
            game.GiveMana(0, "WWWWW");
            game.Submit(new CastSpell(0, ray.InstanceId, 0, new[] { At(1) }));
            Finish(game, "2", "Ox 1", "Ox 2");
            Assert.That((oxen.Count(o => o.IsTapped), oxen.Sum(o => o.GetCounters("stun")), game.Player(0).GetCounters("energy")), Is.EqualTo((3, 2, 0)));
        }

        [Test]
        public void GerrardsHourglassPendantReturnsThisTurnsLosses()
        {
            var game = Start();
            var pendant = game.Put(0, Real("Gerrard's Hourglass Pendant"));
            var old = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var (bear, rock) = (game.Put(0, TestGame.Bear), game.Put(0, Rock));
            game.Resolve(0, Murder, "B", At(bear));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(rock));
            game.GiveMana(0, "CCCC");
            game.Use(0, pendant, "Exile Gerrard");
            Finish(game);
            Assert.That((bear.Zone, bear.IsTapped, rock.Zone, old.Zone, pendant.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void SphinxOfForgottenLoreGivesFlashback()
        {
            var game = Start();
            var (sphinx, bolt) = (game.Put(0, Real("Sphinx of Forgotten Lore")), game.Put(0, Bolt, ZoneType.Graveyard));
            game.Attack((sphinx, At(1)));
            Finish(game, "Bolt");
            game.GiveMana(0, "R");
            CastIt(game, 0, bolt, At(2));
            Finish(game);
            Assert.That((bolt.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Exile, 37)));
        }

        [Test]
        public void RadagastFindsCreaturesOfOtherTypes()
        {
            var game = Start();
            game.Put(0, Real("Radagast the Brown"));
            var ox = game.PutOnTop(0, Creature("Ox", "{1}{W}", 2, 2, "Ox"));
            game.PutOnTop(0, Creature("Other Bear", "{1}{G}", 2, 2));
            game.Cast(0, TestGame.Bear, "GG");
            game.ResolveStack();
            Assert.That(game.Options, Has.None.Contains("Other Bear"));
            Finish(game, "Ox");
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void SummonersGrimoirePutsACreatureOntoTheBattlefield()
        {
            var game = Start();
            var grimoire = game.Cast(0, Real("Summoner's Grimoire"), "GGGG");
            Finish(game);
            var hero = game.Named(0, "Hero").Single();
            Assert.That((grimoire.AttachedToId, hero.Effective.HasType("Shaman")), Is.EqualTo(((int?)hero.InstanceId, true)));
            hero.SummoningSickness = false;
            var god = game.Put(0, MockDecks.Card("Old God", "{8}", "Enchantment Creature — God", "", 7, 7), ZoneType.Hand);
            game.Attack((hero, At(1)));
            Finish(game, "Old God", "Yes");
            Assert.That((god.IsTapped, game.State.Combat.Attackers.Any(a => a.CardId == god.InstanceId)), Is.EqualTo((true, true)));
        }

        [Test]
        public void LilianaTheLastHopeMakesAnEmblem()
        {
            var game = Start();
            var (liliana, bear) = (game.Put(0, Real("Liliana, the Last Hope")), game.Put(1, TestGame.Bear));
            game.Use(0, liliana, "gets -2/-1", At(bear));
            game.ResolveStack();
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((0, 1)));
            game.AdvanceTo(TurnStep.EndStep, 2);
            Assert.That(bear.Power, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(bear.Power, Is.EqualTo(2));
            AddCounters(game, liliana, CounterType.Loyalty, 7);
            game.Use(0, liliana, "emblem");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.Named(0, "Zombie"), Has.Count.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.Named(0, "Zombie"), Has.Count.EqualTo(6));
        }

        [Test]
        public void CursecloothWrappingsGivesEmbalm()
        {
            var game = Start();
            var (wrappings, giant) = (game.Put(0, Real("Cursecloth Wrappings")), game.Put(0, Creature("Giant", "{4}{G}", 6, 6), ZoneType.Graveyard));
            game.Use(0, wrappings, "gains embalm", At(giant));
            game.ResolveStack();
            game.GiveMana(0, "GCCCC");
            var embalm = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == giant.InstanceId);
            game.Submit(embalm);
            Finish(game);
            var token = game.Named(0, "Giant").Single();
            Assert.That((giant.Zone, token.Power, token.Effective.HasType("Zombie"), token.ManaValue), Is.EqualTo((ZoneType.Exile, 7, true, 0)));
        }

        [Test]
        public void StennLeavesAndComesBack()
        {
            var game = Start();
            var stenn = game.Cast(0, Real("Stenn, Paranoid Partisan"), "WU");
            Finish(game, "Artifact");
            var rock = game.Put(0, Rock, ZoneType.Hand);
            game.GiveMana(0, "CC");
            Assert.That(CanCast(game, 0, rock), Is.True);
            game.GiveMana(0, "WUC");
            game.Use(0, stenn, "Exile Stenn");
            game.ResolveStack();
            Assert.That((stenn.Zone, CanCast(game, 0, rock)), Is.EqualTo((ZoneType.Exile, false)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(stenn.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SoulfireEruptionExilesACardForEachTarget()
        {
            var game = Start();
            var giant = game.PutOnTop(0, Creature("Giant", "{6}", 6, 6));
            game.PutOnTop(0, Rock);
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Soulfire Eruption"), "RRRRRRRRR", At(bear), At(2));
            Finish(game);
            Assert.That((bear.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 34)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCCC");
            Assert.That(CanCast(game, 0, giant), Is.True);
        }

        [Test]
        public void KellanJoinsUpPlotsACard()
        {
            var game = Start();
            var rock = game.Put(0, Rock, ZoneType.Hand);
            game.Cast(0, Real("Kellan Joins Up"), "GWU");
            Finish(game, "Rock", "Yes");
            Assert.That((rock.Zone, CanCast(game, 0, rock)), Is.EqualTo((ZoneType.Exile, false)));
            game.Main(0);
            CastIt(game, 0, rock);
            game.ResolveStack();
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ScarletSpiderGrowsByTheReturnedCreature()
        {
            var game = Start();
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6));
            giant.IsTapped = true;
            var spider = game.Put(0, Real("Scarlet Spider, Ben Reilly"), ZoneType.Hand);
            game.GiveMana(0, "RG");
            game.Submit(new CastSpell(0, spider.InstanceId));
            Finish(game, "eb-slinging", "Giant");
            Assert.That((spider.Zone, Counters(spider), giant.Zone), Is.EqualTo((ZoneType.Battlefield, 6, ZoneType.Hand)));
        }

        [Test]
        public void EumidianWastewakerDrawsForLands()
        {
            var game = Start();
            var insect = game.Put(0, Real("Eumidian Wastewaker"));
            var (land, rock) = (game.Put(0, TestGame.Forest), game.Put(1, Rock));
            game.Attack((insect, At(1)));
            Finish(game, "Forest", "Rock");
            Assert.That((land.Zone, rock.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void KamizMakesALittleHelper()
        {
            var game = Start();
            game.Put(0, Real("Kamiz, Obscura Oculus"));
            var (giant, bear) = (game.Put(0, Creature("Giant", "{6}", 6, 6)), game.Put(0, TestGame.Bear));
            game.Attack((giant, At(1)), (bear, At(1)));
            Finish(game, "Giant", "Bear");
            Assert.That((giant.HasKeyword(Keyword.CannotBeBlocked), bear.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, true)));
        }

        [Test]
        public void MotivatedPonyLovesFood()
        {
            var game = Start();
            var (pony, bear) = (game.Put(0, Real("Motivated Pony")), game.Put(0, TestGame.Bear));
            game.Resolve(0, MockDecks.Card("Lunch", "{G}", "Instant", "Create a Food token."), "G");
            game.Attack((pony, At(1)), (bear, At(1)));
            Finish(game);
            Assert.That((pony.Power, bear.Power, pony.IsTapped, bear.IsTapped), Is.EqualTo((6, 5, false, false)));
        }

        [Test]
        public void ArkOfHungerPlaysTheMilledCard()
        {
            var game = Start();
            var ark = game.Put(0, Real("Ark of Hunger"));
            var forest = game.PutOnTop(0, TestGame.Forest);
            game.Use(0, ark, "Mill a card");
            game.ResolveStack();
            Assert.That(forest.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Submit(new PlayLand(0, forest.InstanceId));
            Finish(game);
            Assert.That((forest.Zone, game.Player(1).Life, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 39, 41)));
        }

        [Test]
        public void SpelltwineCastsBothCopies()
        {
            var game = Start();
            var (hymn, bolt) = (game.Put(0, Hymn, ZoneType.Graveyard), game.Put(1, Bolt, ZoneType.Graveyard));
            var twine = game.Cast(0, Real("Spelltwine"), "UUUUUU", At(hymn), At(bolt));
            Finish(game, "Cast", "Yes", "P1");
            Assert.That((game.Player(0).Life, game.Player(1).Life, twine.Zone, hymn.Zone, bolt.Zone), Is.EqualTo((43, 37, ZoneType.Exile, ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void EzioEndsTheGameOfAWeakPlayer()
        {
            var game = Start();
            var ezio = game.Put(0, Real("Ezio Auditore da Firenze"));
            game.Player(1).Life = 12;
            game.Attack((ezio, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.GiveMana(0, "WUBRG");
            Finish(game, "Pay", "Yes");
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void RazorfieldRipperPaysWithEnergy()
        {
            var game = Start();
            var (ripper, bear) = (game.Put(0, Real("Razorfield Ripper")), game.Put(0, TestGame.Bear));
            ((IGameEffects)game.Engine).AddPlayerCounters(0, "energy", 3);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == ripper.InstanceId));
            Finish(game, "Bear");
            Assert.That((ripper.AttachedToId, ripper.IsCreature, game.Player(0).GetCounters("energy")), Is.EqualTo(((int?)bear.InstanceId, false, 0)));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((bear.Power, game.Player(0).GetCounters("energy")), Is.EqualTo((3, 1)));
        }

        [Test]
        public void CraigBooneThreatensTheController()
        {
            var game = Start();
            var (craig, bear, giant) = (game.Put(0, Real("Craig Boone, Novac Guard")), game.Put(0, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 6, 2)));
            game.Attack((craig, At(1)), (bear, At(2)));
            game.ResolveStack();
            Finish(game, "Giant", "damage to me", "Yes", "2 damage");
            Assert.That((craig.GetCounters("quest"), giant.Zone == ZoneType.Graveyard || game.Player(1).Life == 38), Is.EqualTo((2, true)));
        }

        [Test]
        public void RalZarekSkipsTurnsOfAnOpponent()
        {
            var game = Start();
            var ral = game.Put(0, Real("Ral Zarek, Guest Lecturer"));
            AddCounters(game, ral, CounterType.Loyalty, 7);
            game.Use(0, ral, "Flip five", At(1));
            Finish(game);
            var skipped = 0;
            for (var i = 0; i < 8; i++)
            {
                game.AdvanceTo(TurnStep.Upkeep);
                if (game.State.ActivePlayerId == 1) break;
                if (game.State.ActivePlayerId == 2) skipped++;
            }
            Assert.That(skipped, Is.InRange(0, 5), "As many as heads came up.");
        }

        [Test]
        public void KassandraFindsHerSpear()
        {
            var game = Start();
            var kassandra = game.Put(0, Real("Kassandra, Eagle Bearer"), ZoneType.Hand);
            var spear = game.PutOnTop(0, MockDecks.Card("The Spear of Leonidas", "{3}{R}", "Legendary Artifact — Equipment", "Equip {2}"));
            game.GiveMana(0, "RRW");
            game.Submit(new CastSpell(0, kassandra.InstanceId));
            Finish(game, "Spear");
            Assert.That(spear.Zone, Is.EqualTo(ZoneType.Battlefield));
            spear.AttachedToId = kassandra.InstanceId;
            game.Attack((kassandra, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(1));
        }

        [Test]
        public void CommanderLiaraPortyrCountsTheAttackedPlayers()
        {
            var game = Start();
            var (liara, bear) = (game.Put(0, Real("Commander Liara Portyr")), game.Put(0, TestGame.Bear));
            var ox = game.PutOnTop(0, Creature("Ox", "{3}{W}", 4, 4));
            game.PutOnTop(0, TestGame.Forest);
            game.Attack((liara, At(1)), (bear, At(2)));
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "WW");
            Assert.That((ox.Zone, CanCast(game, 0, ox)), Is.EqualTo((ZoneType.Exile, true)), "{3}{W} for two less.");
        }

        [Test]
        public void AmpedRaptorPaysWithEnergy()
        {
            var game = Start();
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.PutOnTop(0, TestGame.Forest);
            game.Cast(0, Real("Amped Raptor"), "RR");
            Finish(game, "Cast", "Yes");
            Assert.That((bear.Zone, game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void KidLokiHidesCreaturesWithNewCounters()
        {
            var game = Start();
            game.Put(0, Real("Kid Loki"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, MockDecks.Card("Grow", "{G}", "Instant", "Put a +1/+1 counter on target creature."), "G", At(bear));
            Assert.That(bear.HasKeyword(Keyword.Hexproof), Is.True);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(bear.HasKeyword(Keyword.Hexproof), Is.False);
        }

        [Test]
        public void PucasCovenantReturnsSomethingSmall()
        {
            var game = Start();
            game.Put(0, Real("Puca's Covenant"));
            var (bear, ox, giant) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{1}{W}", 2, 2), ZoneType.Graveyard), game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard));
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 2);
            game.Resolve(0, Murder, "B", At(bear));
            Finish(game, "Ox", "Yes");
            Assert.That((ox.Zone, giant.Zone, bear.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void RejoinTheFightLetsOpponentsChoose()
        {
            var game = Start();
            foreach (var i in new[] { 0, 1, 2 }) game.PutOnTop(0, Creature("Ox " + i, "{G}", 2, 2));
            game.Cast(0, Real("Rejoin the Fight"), "BBBBBB");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Ox 1");
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Any(o => o.Contains("Ox 1"))), Is.EqualTo((2, false)));
            Finish(game, "Ox 2");
            Assert.That((game.Named(0, "Ox 1").Count, game.Named(0, "Ox 2").Count, game.Named(0, "Ox 0").Count), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void FrodoGrowsUpInSteps()
        {
            var game = Start();
            var frodo = game.Put(0, Real("Frodo, Sauron's Bane"));
            game.GiveMana(0, "BBB");
            game.Use(0, frodo, "Rogue");
            game.ResolveStack();
            Assert.That((frodo.Power, frodo.Effective.HasType("Rogue")), Is.EqualTo((1, false)), "He is no Scout yet.");
            game.GiveMana(0, "WWBBB");
            game.Use(0, frodo, "base power");
            game.ResolveStack();
            Assert.That((frodo.Power, frodo.Toughness, frodo.HasKeyword(Keyword.Lifelink)), Is.EqualTo((2, 3, true)));
            game.GiveMana(0, "BBB");
            game.Use(0, frodo, "Rogue");
            game.ResolveStack();
            game.Player(1).Life = 40;
            for (var i = 0; i < 4; i++)
            {
                game.Resolve(0, MockDecks.Card("Temptation", "{B}", "Sorcery", "The Ring tempts you."), "B");
                Finish(game, "Frodo");
            }
            game.Attack((frodo, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void RavenousRotbellySacrificesZombies()
        {
            var game = Start();
            var zombies = new[] { game.Put(0, Creature("Ghoul", "{B}", 1, 1, "Zombie")), game.Put(0, Creature("Ghoul", "{B}", 1, 1, "Zombie")) };
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Ravenous Rotbelly"), "BBBBB");
            game.ResolveStack();
            game.Say("Ghoul", "Ghoul");
            game.Choose(game.Options.Count - 1);
            Finish(game);
            Assert.That((zombies.Count(z => z.Zone == ZoneType.Graveyard), game.Named(1, "Bear").Count), Is.EqualTo((2, 1)));
        }

        [Test]
        public void ParkerLuckSwapsTheRevealedCards()
        {
            var game = Start();
            game.Put(0, Real("Parker Luck"));
            game.AdvanceTo(TurnStep.EndStep);
            var (giant, bear) = (game.PutOnTop(0, Creature("Giant", "{6}", 6, 6)), game.PutOnTop(1, TestGame.Bear));
            Finish(game, "P0", "P1");
            Assert.That((game.Player(0).Life, game.Player(1).Life, giant.Zone, bear.Zone), Is.EqualTo((38, 34, ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void SpryAndMightyUsesTheDifference()
        {
            var game = Start();
            var (giant, bear) = (game.Put(0, Creature("Giant", "{6}", 6, 6)), game.Put(0, TestGame.Bear));
            game.Cast(0, Real("Spry and Mighty"), "GGGGG");
            Finish(game, "Giant", "Bear");
            Assert.That((game.Player(0).Hand.Count, giant.Power, bear.Power, bear.HasKeyword(Keyword.Trample)), Is.EqualTo((4, 10, 6, true)));
        }

        // ---------------------------------------------------------------- Vehicles, faces that are down, and rules for a while

        [Test]
        public void TheCyberControllerTurnsMilledCreaturesIntoCybermen()
        {
            var game = Start();
            var giant = game.PutOnTop(1, Creature("Giant", "{6}", 6, 6));
            game.PutOnTop(1, TestGame.Forest);
            var controller = game.Put(0, Real("The Cyber-Controller"), ZoneType.Hand);
            game.GiveMana(0, "UUBCC");
            game.Submit(new CastSpell(0, controller.InstanceId));
            Finish(game, "X = 2");
            Assert.That((giant.ControllerId, giant.IsFaceDown, giant.Power, giant.Effective.HasType("Cyberman"), giant.Effective.HasType("Artifact")), Is.EqualTo((0, true, 3, true, true)));
        }

        [Test]
        public void MordenkainenExchangesHandAndLibrary()
        {
            var game = Start();
            var walker = game.Put(0, Real("Mordenkainen"));
            AddCounters(game, walker, CounterType.Loyalty, 9);
            for (var i = 0; i < 2; i++) game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.Use(0, walker, "Dog Illusion");
            game.ResolveStack();
            var dog = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(dog.Power, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var (hand, library) = (game.Player(0).Hand.Count, game.Player(0).Library.Count);
            AddCounters(game, walker, CounterType.Loyalty, 9);
            game.Use(0, walker, "Exchange your hand");
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Library.Count), Is.EqualTo((library, hand)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(library), "The emblem lets you keep them.");
        }

        [Test]
        public void FaerieFencingLooksAtTheCast()
        {
            foreach (var hasFaerie in new[] { false, true })
            {
                var game = Start();
                if (hasFaerie) game.Put(0, Creature("Pixie", "{U}", 1, 1, "Faerie"));
                var giant = game.Put(1, Creature("Giant", "{6}", 6, 6));
                var spell = game.Put(0, Real("Faerie Fencing"), ZoneType.Hand);
                game.GiveMana(0, "BC");
                game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(giant) }));
                Finish(game, "X = 1");
                Assert.That(giant.Toughness, Is.EqualTo(hasFaerie ? 2 : 5));
            }
        }

        [Test]
        public void PiratedCopyDrawsForBoth()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var copy = game.Cast(0, Real("Pirated Copy"), "UUUUU");
            Finish(game, "Bear", "Yes");
            Assert.That((copy.Name, copy.Effective.HasType("Pirate")), Is.EqualTo(("Bear", true)));
            game.Main(0);
            EmptyHands(game);
            game.Attack((bear, At(1)), (copy, At(2)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(2));
        }

        [Test]
        public void StormGivesStormOnce()
        {
            var game = Start();
            var storm = game.Put(0, Real("Storm, Force of Nature"));
            game.Resolve(0, Hymn, "W");
            game.Attack((storm, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            game.Cast(0, Bolt, "R", At(1));
            Finish(game, "Keep", "No");
            Assert.That(game.Player(1).Life, Is.EqualTo(31), "3 from combat, and twice 3 because one spell was cast before.");
            game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(28));
        }

        [Test]
        public void ShowdownOfTheSkaldsGrowsForEachSpellThisTurn()
        {
            var game = Start();
            var (saga, bear) = (game.Put(0, Real("Showdown of the Skalds")), game.Put(0, TestGame.Bear));
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            Assert.That(game.Player(0).Exile.Count(c => CanPlay(game, 0, c)), Is.GreaterThan(0));
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Hymn, "W");
                Finish(game, "Bear");
            }
            Assert.That(Counters(bear), Is.EqualTo(2));
            game.Main(0);
            var before = Counters(bear);
            var lore = saga.GetCounters("lore");
            Finish(game);
            game.Cast(0, Hymn, "W");
            Finish(game, "Bear");
            Assert.That((lore, Counters(bear)), Is.EqualTo((3, before + 1)), "Chapter III counts for this turn, and chapter II is over.");
        }

        [Test]
        public void FortuneLeavesWithItsRider()
        {
            var game = Start();
            var (fortune, bear) = (game.Put(0, Real("Fortune, Loyal Steed")), game.Put(0, TestGame.Bear));
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 1);
            game.Use(0, fortune, "Saddle");
            Finish(game, "Bear");
            game.Attack((fortune, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Finish(game, "Bear");
            Assert.That((fortune.Zone, bear.Zone, Counters(bear), fortune.IsTapped), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0, false)));
        }

        [Test]
        public void RanAndShawBringATwin()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Card("Lesson " + i, "{U}", "Sorcery — Lesson", ""), ZoneType.Graveyard);
            game.Cast(0, Real("Ran and Shaw"), "RRRRR");
            Finish(game);
            var both = game.Named(0, "Ran and Shaw");
            Assert.That((both.Count, both.Count(c => c.Effective.HasType("Legendary"))), Is.EqualTo((2, 1)));
        }

        [Test]
        public void HazezonPlaysDesertsFromTheGraveyard()
        {
            var game = Start();
            var hazezon = game.Put(0, Real("Hazezon, Shaper of Sand"));
            var desert = game.Put(0, MockDecks.Card("Dunes", "", "Land — Desert", "{T}: Add {C}."), ZoneType.Graveyard);
            game.Put(1, MockDecks.Card("Dunes", "", "Land — Desert", "{T}: Add {C}."));
            game.Submit(new PlayLand(0, desert.InstanceId));
            Finish(game);
            Assert.That(game.Named(0, "Sand Warrior"), Has.Count.EqualTo(2));
            var bear = game.Put(1, TestGame.Bear);
            game.Attack((hazezon, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(LegalActionGenerator.GetPossibleBlocks(game.State, 1).Any(b => b.BlockerId == bear.InstanceId), Is.False);
        }

        [Test]
        public void TanazirSharesItsSize()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 1);
            var tanazir = game.Cast(0, Real("Tanazir Quandrix"), "GGGGU");
            Finish(game, "Bear");
            Assert.That(Counters(bear), Is.EqualTo(2));
            game.Main(0);
            game.Attack((tanazir, At(1)));
            Finish(game, "Yes");
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((6, 6)));
        }

        [Test]
        public void MirkoReturnsWeakerCreatures()
        {
            var game = Start();
            var mirko = game.Put(0, Real("Mirko, Obsessive Theorist"));
            var (bear, one) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Creature("Rat", "{B}", 1, 1), ZoneType.Graveyard));
            game.Resolve(0, MockDecks.Card("Look", "{U}", "Sorcery", "Surveil 1."), "U");
            Finish(game);
            Assert.That(mirko.Power, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Rat", "Yes");
            Assert.That((one.Zone, one.GetCounters("finality"), bear.Zone), Is.EqualTo((ZoneType.Battlefield, 1, ZoneType.Graveyard)));
        }

        [Test]
        public void KheruSpellsnatcherKeepsTheSpell()
        {
            var game = Start();
            var snake = game.Put(0, Real("Kheru Spellsnatcher"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, snake.InstanceId, faceIndex: snake.PlayableFaces.Last()));
            game.ResolveStack();
            game.Main(1);
            var giant = game.Cast(1, Creature("Giant", "{6}", 6, 6), "CCCCCC");
            game.Pass();
            game.Pass();
            game.GiveMana(0, "UUCCCC");
            game.Use(0, snake, "morph cost");
            Finish(game, "Giant");
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(0);
            CastIt(game, 0, giant);
            game.ResolveStack();
            Assert.That((giant.Zone, giant.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void TegwyllsScouringIsFastWithThreeFliers()
        {
            var game = Start();
            var birds = Enumerable.Range(0, 3).Select(i => game.Put(0, MockDecks.Card("Bird " + i, "{U}", "Creature — Bird", "Flying", 1, 1))).ToList();
            var spell = game.Put(0, Real("Tegwyll's Scouring"), ZoneType.Hand);
            game.Main(1);
            game.Pass();
            game.Pass();
            game.GiveMana(0, "BBBBBB");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId));
            Finish(game, "Tap", "Bird");
            Assert.That((birds.All(b => b.Zone == ZoneType.Graveyard), game.Named(0, "Faerie Rogue").Count), Is.EqualTo((true, 3)));
        }

        [Test]
        public void MidnightCrusaderShuttleTakesAPassenger()
        {
            var game = Start();
            var (shuttle, crew) = (game.Put(0, Real("Midnight Crusader Shuttle")), game.Put(0, TestGame.Bear));
            var giant = game.Put(1, Creature("Giant", "{6}", 6, 6));
            game.Use(0, shuttle, "Crew");
            Finish(game, "Bear");
            game.Attack((shuttle, At(1)));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "ontrol", "Giant");
            Assert.That((giant.ControllerId, giant.IsTapped, game.State.Combat.Attackers.Count, crew.IsTapped), Is.EqualTo((0, true, 2, true)));
        }

        [Test]
        public void DomineeringWillForcesBlocks()
        {
            var game = Start();
            var (giant, attacker) = (game.Put(2, Creature("Giant", "{6}", 6, 6)), game.Put(0, TestGame.Bear));
            giant.IsTapped = true;
            game.Attack((attacker, At(1)));
            game.Cast(0, Real("Domineering Will"), "UUUU", At(1), At(giant));
            Finish(game);
            Assert.That((giant.ControllerId, giant.IsTapped), Is.EqualTo((1, false)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1), "block");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(giant.InstanceId, attacker.InstanceId)));
        }

        [Test]
        public void ShadowKinBecomesAMilledCreature()
        {
            var game = Start(2);
            var kin = game.Put(0, Real("Shadow Kin"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var giant = game.PutOnTop(1, Creature("Giant", "{6}", 6, 6));
            Finish(game, "Giant", "Yes");
            Assert.That((kin.Name, kin.Power, giant.Zone), Is.EqualTo(("Giant", 6, ZoneType.Exile)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var ox = game.PutOnTop(1, Creature("Ox", "{1}{W}", 3, 3));
            Finish(game, "Ox", "Yes");
            Assert.That((kin.Name, ox.Zone), Is.EqualTo(("Ox", ZoneType.Exile)), "It still has this ability.");
        }

        [Test]
        public void ColonelAutumnTeachesExploit()
        {
            var game = Start();
            game.Put(0, Real("Colonel Autumn"));
            var bear = game.Put(0, TestGame.Bear);
            var legend = game.Cast(0, MockDecks.Card("Hero", "{W}", "Legendary Creature — Human", "", 2, 2), "W");
            Finish(game, "Bear", "Yes");
            Assert.That((bear.Zone, Counters(legend), Counters(game.Named(0, "Colonel Autumn").Single())), Is.EqualTo((ZoneType.Graveyard, 1, 1)));
        }

        [Test]
        public void UriangerPlaysHisArcana()
        {
            var game = Start();
            var urianger = game.Put(0, Real("Urianger Augurelt"));
            var ox = game.PutOnTop(0, Creature("Ox", "{3}{W}", 4, 4));
            game.Use(0, urianger, "Look at the top");
            Finish(game, "Exile", "Yes");
            Assert.That((ox.Zone, ox.IsKnownTo(1), CanCast(game, 0, ox)), Is.EqualTo((ZoneType.Exile, false, false)));
            urianger.IsTapped = false;
            game.Use(0, urianger, "you may play cards");
            game.ResolveStack();
            game.GiveMana(0, "WW");
            CastIt(game, 0, ox);
            Finish(game);
            Assert.That((ox.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 42)));
        }

        [Test]
        public void GethTakesACardWithThatManaValue()
        {
            var game = Start();
            var geth = game.Put(0, Real("Geth, Lord of the Vault"));
            var (bear, giant) = (game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(1, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard));
            game.GiveMana(0, "BCC");
            game.Submit(new ActivateAbility(0, geth.InstanceId, 0));
            Finish(game, "X = 2", "Bear");
            Assert.That((bear.ControllerId, bear.Zone, bear.IsTapped, giant.Zone, game.Player(1).Graveyard.Count), Is.EqualTo((0, ZoneType.Battlefield, true, ZoneType.Graveyard, 3)));
        }

        [Test]
        public void ThorinArmsSomebodyWhoStrikes()
        {
            var game = Start();
            var swords = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Card("Sword " + i, "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}"))).ToList();
            var (bear, giant) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 6, 4)));
            game.Cast(0, Real("Thorin, Mountain-king"), "RRRR");
            Finish(game, "Sword 0", "Sword 1", "Giant", "Bear", "No target");
            Assert.That((swords.Count(s => s.AttachedToId == bear.InstanceId), giant.Zone), Is.EqualTo((2, ZoneType.Graveyard)));
        }

        [Test]
        public void WakeTheDeadOnlyInTheirCombat()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var spell = game.Put(0, Real("Wake the Dead"), ZoneType.Hand);
            game.GiveMana(0, "BBB");
            Assert.That(CanCast(game, 0, spell), Is.False);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            game.Pass();
            game.Pass();
            game.GiveMana(0, "BBC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "X = 1", "Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SummonersSendingLikesBigCards()
        {
            foreach (var isBig in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Summoner's Sending"));
                var card = game.Put(1, isBig ? Creature("Giant", "{6}", 6, 6) : TestGame.Bear, ZoneType.Graveyard);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game, card.Name, "Yes");
                Assert.That((card.Zone, game.Named(0, "Spirit").Single().Power), Is.EqualTo((ZoneType.Exile, isBig ? 2 : 1)));
            }
        }

        [Test]
        public void NineFingersKeeneCollectsGates()
        {
            var game = Start();
            var keene = game.Put(0, Real("Nine-Fingers Keene"));
            CardDefinition Gate(int i) => MockDecks.Card("Gate " + i, "", "Land — Gate", "{T}: Add {C}.");
            for (var i = 0; i < 8; i++) game.Put(0, Gate(i));
            for (var i = 0; i < 9; i++) game.PutOnTop(0, i == 4 ? Gate(9) : TestGame.Bear);
            game.Attack((keene, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Gate 9");
            Assert.That((game.Named(0, "Gate 9").Count, game.Player(0).Hand.Count), Is.EqualTo((1, 8)));
        }

        [Test]
        public void LuxuriousLocomotivePaysItsCrew()
        {
            var game = Start();
            var train = game.Put(0, Real("Luxurious Locomotive"));
            game.Put(0, TestGame.Bear);
            game.Use(0, train, "Crew");
            Finish(game, "Bear");
            game.Attack((train, At(1)));
            Finish(game);
            Assert.That(game.Named(0, "Treasure"), Has.Count.EqualTo(1));
        }

        [Test]
        public void CrypticGatewayNeedsASharedType()
        {
            var game = Start();
            var gateway = game.Put(0, Real("Cryptic Gateway"));
            game.Put(0, Creature("Ox 1", "{W}", 2, 2, "Ox"));
            game.Put(0, Creature("Ox 2", "{W}", 2, 2, "Ox"));
            var (ox, bear) = (game.Put(0, Creature("Big Ox", "{9}", 9, 9, "Ox"), ZoneType.Hand), game.Put(0, TestGame.Bear, ZoneType.Hand));
            game.Submit(new ActivateAbility(0, gateway.InstanceId, 0));
            game.Say("Ox 1", "Ox 2");
            game.ResolveStack();
            Assert.That(game.Options, Has.None.Contains("Bear"));
            Finish(game, "Big Ox", "Yes");
            Assert.That((ox.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand)));
        }

        [Test]
        public void LocalizedDestructionSparesOnePower()
        {
            var game = Start();
            var (bear, ox, theirs) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{W}", 3, 3)), game.Put(1, TestGame.Bear));
            ((IGameEffects)game.Engine).AddPlayerCounters(0, "energy", 1);
            game.Cast(0, Real("Localized Destruction"), "WWWWW");
            Finish(game, "2");
            Assert.That((bear.Zone, ox.Zone, theirs.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void FaerieSlumberPartyCountsPlayers()
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.Put(1, TestGame.Bear);
            game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Faerie Slumber Party"), "UUUUUU");
            Finish(game);
            var faeries = game.Named(0, "Faerie");
            Assert.That((faeries.Count, game.Named(1, "Bear").Count, game.Named(0, "Bear").Count), Is.EqualTo((2, 0, 0)));
        }

        [Test]
        public void VenerableWarsingerUsesTheDamage()
        {
            var game = Start();
            var spirit = game.Put(0, Real("Venerable Warsinger"));
            var (rock, giant) = (game.Put(0, Creature("Ox", "{2}{W}", 4, 4), ZoneType.Graveyard), game.Put(0, Creature("Giant", "{3}{W}", 6, 6), ZoneType.Graveyard));
            game.Attack((spirit, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Ox", "Yes");
            Assert.That((rock.Zone, giant.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void InallaCopiesAWizardForATurn()
        {
            var game = Start();
            game.Put(0, Real("Inalla, Archmage Ritualist"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "UC");
            var wizard = game.Put(0, Creature("Adept", "{U}", 1, 1, "Wizard"), ZoneType.Hand);
            game.Submit(new CastSpell(0, wizard.InstanceId));
            Finish(game, "Pay", "Yes");
            Assert.That(game.Named(0, "Adept"), Has.Count.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Adept"), Is.EqualTo(new[] { wizard }));
        }

        [Test]
        public void DyadrineCountsManaAndMakesRobots()
        {
            var game = Start();
            var dyadrine = game.Put(0, Real("Dyadrine, Synthesis Amalgam"), ZoneType.Hand);
            game.GiveMana(0, "GWCC");
            game.Submit(new CastSpell(0, dyadrine.InstanceId));
            Finish(game, "X = 2");
            Assert.That(Counters(dyadrine), Is.EqualTo(4));
            var bear = game.Put(0, TestGame.Bear);
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 1);
            game.Attack((bear, At(1)));
            Finish(game, "Yes", "Remove", "Bear", "Dyadrine");
            Assert.That((Counters(dyadrine), Counters(bear), game.Named(0, "Robot").Count, game.Player(0).Hand.Count), Is.EqualTo((3, 0, 1, 1)));
        }

        [Test]
        public void ZimonesHypothesisAsksForOddOrEven()
        {
            var game = Start();
            var (bear, ox) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ox", "{W}", 3, 3)));
            game.Cast(0, Real("Zimone's Hypothesis"), "UUUUU");
            Finish(game, "Bear", "Odd", "odd");
            Assert.That((bear.Zone, ox.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)), "The bear has power 3 now.");
        }

        [Test]
        public void PullFromEternityAndAngelsTrumpet()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear, ZoneType.Exile);
            game.Resolve(0, Real("Pull from Eternity"), "W", At(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Put(0, Real("Angel's Trumpet"));
            var (ox, lazy) = (game.Put(0, Creature("Ox", "{W}", 2, 2)), game.Put(0, Creature("Sloth", "{W}", 2, 2)));
            game.Attack((ox, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((ox.IsTapped, lazy.IsTapped, game.Player(0).Life), Is.EqualTo((false, true, 39)));
        }

        [Test]
        public void LifeAndLimbMixesForestsAndSaprolings()
        {
            var game = Start();
            var (forest, saproling) = (game.Put(1, TestGame.Forest), game.Put(1, Creature("Sprout", "{G}", 2, 2, "Saproling")));
            game.Put(0, Real("Life and Limb"));
            Assert.That((forest.IsCreature, forest.Power, saproling.Effective.HasType("Land"), saproling.Power, saproling.Effective.ManaOptions.Count), Is.EqualTo((true, 1, true, 1, 1)));
        }

        [Test]
        public void TangleWireTapsLessEachTurn()
        {
            var game = Start();
            var wire = game.Put(0, Real("Tangle Wire"));
            AddCounters(game, wire, "fade", 2);
            for (var i = 0; i < 4; i++) game.Put(1, TestGame.Forest);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game);
            Assert.That(game.Named(1, "Forest").Count(f => f.IsTapped), Is.EqualTo(2));
        }

        [Test]
        public void RatonhnhaketonHidesUntilItHurts()
        {
            var game = Start();
            var hunter = game.Put(0, Real("Ratonhnhaké꞉ton"));
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}"), ZoneType.Graveyard);
            Assert.That((hunter.HasKeyword(Keyword.Hexproof), hunter.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo((true, true)));
            game.Attack((hunter, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Sword");
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((hunter.HasKeyword(Keyword.Hexproof), sword.AttachedToId, token.Power), Is.EqualTo((false, (int?)token.InstanceId, 2)));
        }

        [Test]
        public void SubterraneanSchoonerSendsItsCrewExploring()
        {
            var game = Start();
            var (ship, bear) = (game.Put(0, Real("Subterranean Schooner")), game.Put(0, TestGame.Bear));
            game.PutOnTop(0, Bolt);
            game.Use(0, ship, "Crew");
            Finish(game, "Bear");
            game.Attack((ship, At(1)));
            Finish(game, "Bear");
            Assert.That(Counters(bear), Is.EqualTo(1));
        }

        [Test]
        public void UnstableGlyphbridgeSparesOneSmallCreatureEach()
        {
            var game = Start();
            var (small, giant) = (new[] { game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) }, game.Put(2, Creature("Giant", "{6}", 6, 6)));
            var bridge = game.Put(0, TwoFaced("Unstable Glyphbridge"), ZoneType.Hand);
            game.GiveMana(0, "WWWWW");
            game.Submit(new CastSpell(0, bridge.InstanceId));
            Finish(game, "Bear");
            Assert.That((small.Count(b => b.Zone == ZoneType.Battlefield), small[0].Zone, giant.Zone), Is.EqualTo((2, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Planeswalkers, Sagas and costs of a rare kind

        [Test]
        public void FetchQuestPutsAMilledCardOntoTheBattlefield()
        {
            var game = Start();
            var (familiar, giant) = (game.Put(0, TwoFaced("Bramble Familiar"), ZoneType.Hand), game.PutOnTop(0, Creature("Giant", "{6}", 6, 6)));
            game.GiveMana(0, "GGGGGGG");
            game.Submit(new CastSpell(0, familiar.InstanceId, faceIndex: 1));
            Finish(game, "Giant");
            Assert.That((giant.Zone, familiar.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void NicolBolasRisesAndEmptiesALibrary()
        {
            var game = Start();
            var bolas = game.Put(0, TwoFaced("Nicol Bolas, the Ravager"));
            game.GiveMana(0, "UBRBBBB");
            game.Use(0, bolas, "Exile Nicol Bolas");
            game.ResolveStack();
            Assert.That((bolas.IsPlaneswalker, bolas.GetCounters(CounterType.Loyalty)), Is.EqualTo((true, 7)));
            AddCounters(game, bolas, CounterType.Loyalty, 5);
            game.Use(0, bolas, "Exile all but", At(1));
            game.ResolveStack();
            Assert.That((game.Player(1).Library.Count, bolas.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
        }

        [Test]
        public void YuffieStealsUntilSheLeaves()
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}"));
            var yuffie = game.Cast(0, Real("Yuffie, Materia Hunter"), "RRR");
            Finish(game, "Rock", "Sword", "Yes");
            Assert.That((rock.ControllerId, sword.AttachedToId), Is.EqualTo((0, (int?)yuffie.InstanceId)));
            game.Resolve(0, Murder, "B", At(yuffie));
            Assert.That(rock.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void WarpWorldReplacesEverything()
        {
            var game = Start(2);
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            var (lands, library) = (game.Player(1).Battlefield.Count, game.Player(1).Library.Count);
            game.Cast(0, Real("Warp World"), "RRRRRRRR");
            Finish(game);
            Assert.That((lands, game.Player(1).Battlefield.Count + game.Player(1).Library.Count, game.Player(1).Graveyard.Count), Is.EqualTo((3, library + 3, 0)));
        }

        [Test]
        public void NicolBolasPlaneswalkerHurtsAWalkersController()
        {
            var game = Start();
            var bolas = game.Put(0, Real("Nicol Bolas, Planeswalker"));
            AddCounters(game, bolas, CounterType.Loyalty, 9);
            for (var i = 0; i < 9; i++) game.Put(1, TestGame.Forest);
            var other = game.Put(1, MockDecks.Card("Walker", "{3}", "Planeswalker — Jace", "+1: Draw a card.", loyalty: 9));
            game.Use(0, bolas, "7 damage", At(other));
            Finish(game);
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Battlefield.Count, game.Player(1).Life), Is.EqualTo((0, 3, 40)));
        }

        [Test]
        public void MagmaticHellkiteGivesABasicLandWithAStunCounter()
        {
            var game = Start();
            var gate = game.Put(1, MockDecks.Card("Tower", "", "Land", "{T}: Add {C}."));
            game.Cast(0, Real("Magmatic Hellkite"), "RRRR");
            Finish(game, "Tower", "Forest");
            var land = game.Named(1, "Forest").Single();
            Assert.That((gate.Zone, land.IsTapped, land.GetCounters("stun")), Is.EqualTo((ZoneType.Graveyard, true, 1)));
        }

        [Test]
        public void VendilionCliqueTakesACard()
        {
            var game = Start();
            EmptyHands(game);
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Cast(0, Real("Vendilion Clique"), "UUU");
            Finish(game, "P1", "Bear", "Yes");
            Assert.That((bear.Zone, game.Player(1).Library.Last(), game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Library, bear, 1)));
        }

        [Test]
        public void FearOfBurningAliveSpreadsNoncombatDamage()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            foreach (var type in new[] { "Artifact", "Land", "Instant", "Enchantment" }) game.Put(0, MockDecks.Card("Old " + type, "", type, ""), ZoneType.Graveyard);
            game.Cast(0, Real("Fear of Burning Alive"), "RRRRRR");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, bear.Zone), Is.EqualTo((36, 36, ZoneType.Graveyard)));
        }

        [Test]
        public void TaleOfTinuvielProtectsUntilItIsOver()
        {
            var game = Start();
            var (saga, bear) = (game.Put(0, Real("Tale of Tinúviel")), game.Put(0, TestGame.Bear));
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game, "Bear");
            game.Main(1);
            Assert.That(bear.HasKeyword(Keyword.Indestructible), Is.True);
            game.Resolve(1, MockDecks.Card("Clear", "{W}", "Instant", "Destroy target enchantment."), "W", At(saga));
            Assert.That(bear.HasKeyword(Keyword.Indestructible), Is.False);
        }

        [Test]
        public void ExciseTheImperfectIncubates()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{6}", 6, 6));
            game.Resolve(0, Real("Excise the Imperfect"), "WWW", At(giant));
            Finish(game);
            var token = game.Player(1).Battlefield.Single(c => c.IsToken);
            Assert.That((giant.Zone, Counters(token)), Is.EqualTo((ZoneType.Exile, 6)));
        }

        [Test]
        public void TardisGivesTheNextSpellCascade()
        {
            var game = Start();
            var ship = game.Put(0, Real("TARDIS"));
            game.Put(0, Creature("Doctor", "{U}", 2, 2, "Time Lord"));
            game.Use(0, ship, "Crew");
            Finish(game, "Doctor");
            game.Attack((ship, At(1)));
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            var small = game.PutOnTop(0, Creature("Rat", "{B}", 1, 1));
            game.Cast(0, TestGame.Bear, "GG");
            Finish(game, "Cast", "Yes");
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LorthosFreezesEightPermanents()
        {
            var game = Start();
            var lorthos = game.Put(0, Real("Lorthos, the Tidemaker"));
            var lands = Enumerable.Range(0, 8).Select(i => game.Put(1, TestGame.Forest)).ToList();
            game.Attack((lorthos, At(1)));
            game.GiveMana(0, "CCCCCCCC");
            Finish(game, "Pay", "Yes", "Forest");
            Assert.That(lands.Count(l => l.IsTapped), Is.EqualTo(8));
            game.Main(1);
            Assert.That(lands.Count(l => l.IsTapped), Is.EqualTo(8));
            game.Main(1);
            Assert.That(lands.Count(l => l.IsTapped), Is.EqualTo(0));
        }

        [Test]
        public void UnluckyCabbageMerchantGoesToTheBottom()
        {
            var game = Start();
            var merchant = game.Cast(0, Real("Unlucky Cabbage Merchant"), "GG");
            Finish(game);
            game.GiveMana(0, "CC");
            game.Use(0, game.Named(0, "Food").Single(), "You gain 3 life");
            Finish(game, "Yes", "Forest");
            Assert.That((merchant.Zone, game.Named(0, "Forest").Count(l => l.IsTapped)), Is.EqualTo((ZoneType.Library, 1)));
        }

        [Test]
        public void PlazaOfHarmonyUsesTheColorsOfGates()
        {
            var game = Start();
            var plaza = game.Put(0, Real("Plaza of Harmony"));
            int CountWays() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == plaza.InstanceId);
            Assert.That(CountWays(), Is.EqualTo(1));
            game.Put(0, MockDecks.Card("Azorius Gate", "", "Land — Gate", "{T}: Add {W} or {U}.")).IsTapped = true;
            Assert.That(CountWays(), Is.EqualTo(3), "Colorless, white and blue, also while the Gate is tapped.");
        }

        [Test]
        public void ChissGoriaCastsAnArtifactForLess()
        {
            var game = Start();
            var dragon = game.Put(0, Real("Chiss-Goria, Forge Tyrant"));
            for (var i = 0; i < 3; i++) game.Put(0, Rock);
            var (big, other) = (game.PutOnTop(0, MockDecks.Card("Engine", "{6}", "Artifact", "")), game.PutOnTop(0, MockDecks.Card("Machine", "{6}", "Artifact", "")));
            game.Attack((dragon, At(1)));
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "CCC");
            Assert.That((CanCast(game, 0, big), CanCast(game, 0, other)), Is.EqualTo((true, true)));
            CastIt(game, 0, big);
            game.ResolveStack();
            game.GiveMana(0, "CCCCCC");
            Assert.That((big.Zone, CanCast(game, 0, other)), Is.EqualTo((ZoneType.Battlefield, false)), "Only one of them.");
        }

        [Test]
        public void ManaClashEndsWithTwoHeads()
        {
            var game = Start();
            game.Cast(0, Real("Mana Clash"), "R", At(1));
            Finish(game);
            Assert.That((game.State.Stack.Count, game.Player(2).Life), Is.EqualTo((0, 40)));
        }

        [Test]
        public void CurseOfHospitalityLendsCards()
        {
            var game = Start();
            var curse = game.Put(0, Real("Curse of Hospitality"));
            curse.AttachedToPlayerId = 1;
            var bear = game.Put(2, TestGame.Bear);
            game.Main(2);
            var bird = game.PutOnTop(1, Creature("Bird", "{U}", 1, 1));
            game.Attack((bear, At(1)));
            Assert.That(bear.HasKeyword(Keyword.Trample), Is.True);
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(2, "R");
            Assert.That((bird.Zone, CanCast(game, 2, bird), CanCast(game, 0, bird)), Is.EqualTo((ZoneType.Exile, true, false)));
        }

        [Test]
        public void FacelessHavenNeedsSnow()
        {
            var game = Start();
            var haven = game.Put(0, Real("Faceless Haven"));
            game.GiveMana(0, "CCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == haven.InstanceId), Is.False);
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", ""));
            game.Submit(new ActivateAbility(0, haven.InstanceId, 0) { TapsForMana = true });
            game.ResolveStack();
            Assert.That((haven.Power, haven.Effective.HasType("Goblin"), haven.Effective.HasType("Land"), haven.HasKeyword(Keyword.Vigilance)), Is.EqualTo((4, true, true, true)));
        }

        [Test]
        public void AmzuMakesOneInsectEachTurn()
        {
            var game = Start();
            game.Put(0, Real("Amzu, Swarm's Hunger"));
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            CardDefinition Take() => MockDecks.Card("Take", "{B}", "Instant", "Return target creature card from your graveyard to your hand.");
            game.Resolve(0, Take(), "B", At(giant));
            Finish(game, "Yes");
            game.Resolve(0, Take(), "B", At(bear));
            Finish(game, "Yes");
            Assert.That((game.Named(0, "Insect").Count, Counters(game.Named(0, "Insect")[0])), Is.EqualTo((1, 6)));
        }

        [Test]
        public void DreadhordeArcanistRecastsSmallSpells()
        {
            var game = Start();
            var zombie = game.Put(0, Real("Dreadhorde Arcanist"));
            var (bolt, big) = (game.Put(0, Bolt, ZoneType.Graveyard), game.Put(0, MockDecks.Card("Big", "{1}{R}", "Instant", "Draw a card."), ZoneType.Graveyard));
            game.Attack((zombie, At(1)));
            Finish(game, "Bolt", "Cast", "Yes", "P2");
            Assert.That((bolt.Zone, big.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 37)));
        }

        [Test]
        public void BackForSecondsWithBargain()
        {
            var game = Start();
            game.Put(0, Rock);
            var (giant, bear) = (game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard), game.Put(0, TestGame.Bear, ZoneType.Graveyard));
            var spell = game.Put(0, Real("Back for Seconds"), ZoneType.Hand);
            game.GiveMana(0, "BBB");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "argain", "Giant", "Rock", "Yes", "Bear");
            Assert.That((giant.Zone, bear.Zone, game.Named(0, "Rock").Count), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, 0)));
        }

        [Test]
        public void GrubCopiesTheBlightedCreature()
        {
            var game = Start();
            var grub = game.Put(0, TwoFaced("Grub, Storied Matriarch"));
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6));
            game.Main(1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "R");
            Finish(game, "Pay", "Yes");
            Assert.That(grub.Name, Is.EqualTo("Grub, Notorious Auntie"));
            game.Attack((grub, At(1)));
            Finish(game, "Giant", "Yes", "Blight");
            var token = game.Named(0, "Giant").Single(c => c.IsToken);
            Assert.That((giant.GetCounters("-1/-1"), token.Power, token.IsTapped, game.State.Combat.Attackers.Any(a => a.CardId == token.InstanceId)), Is.EqualTo((1, 6, true, true)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Giant"), Has.Count.EqualTo(1));
        }

        [Test]
        public void MosswoodDreadknightComesBackAsAnAdventure()
        {
            var game = Start();
            var knight = game.Put(0, TwoFaced("Mosswood Dreadknight"));
            game.Resolve(0, Murder, "B", At(knight));
            Finish(game, "Yes");
            game.GiveMana(0, "BB");
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == knight.InstanceId).ToList();
            Assert.That(offers.Select(o => o.FaceIndex).Distinct(), Is.EqualTo(new[] { 1 }));
            game.Submit(offers[0]);
            Finish(game);
            game.GiveMana(0, "GG");
            Assert.That((knight.Zone, game.Player(0).Life, CanCast(game, 0, knight)), Is.EqualTo((ZoneType.Exile, 39, true)));
        }

        [Test]
        public void BurningCuriosityExilesThreeWithBlight()
        {
            foreach (var isPaid in new[] { true, false })
            {
                var game = Start();
                var bear = game.Put(0, TestGame.Bear);
                var spell = game.Put(0, Real("Burning Curiosity"), ZoneType.Hand);
                var before = game.Player(0).Exile.Count;
                game.GiveMana(0, "RRR");
                game.Submit(new CastSpell(0, spell.InstanceId));
                if (isPaid) Finish(game, "light", "Bear");
                else Finish(game, "Normally");
                Assert.That((game.Player(0).Exile.Count - before, bear.GetCounters("-1/-1")), Is.EqualTo(isPaid ? (3, 1) : (2, 0)));
            }
        }

        [Test]
        public void RevivifyReturnsThisTurnsDead()
        {
            var game = Start();
            var (bear, old) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{W}", 2, 2), ZoneType.Graveyard));
            game.Resolve(0, Murder, "B", At(bear));
            game.Cast(0, Real("Revivify"), "WWW");
            Finish(game);
            Assert.That((bear.Zone == ZoneType.Hand || bear.Zone == ZoneType.Battlefield, old.Zone), Is.EqualTo((true, ZoneType.Graveyard)));
        }

        [Test]
        public void AureliaLooksAtColors()
        {
            foreach (var cost in new[] { "{R}", "{W}", "{G}" })
            {
                var game = Start();
                game.Put(0, Real("Aurelia, Exemplar of Justice"));
                var ox = game.Put(0, Creature("Ox", cost, 2, 2));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game, "Ox");
                Assert.That((ox.Power, ox.HasKeyword(Keyword.Trample), ox.HasKeyword(Keyword.Vigilance)), Is.EqualTo((4, cost == "{R}", cost == "{W}")));
            }
        }

        [Test]
        public void RidersOfTheMarkBecomeSoldiers()
        {
            var game = Start();
            var riders = game.Put(0, Real("Riders of the Mark"));
            AddCounters(game, riders, CounterType.PlusOnePlusOne, 1);
            game.Attack((riders, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((riders.Zone, game.Named(0, "Human Soldier").Count), Is.EqualTo((ZoneType.Hand, 5)));
        }

        [Test]
        public void DispellingExhaleWithADragon()
        {
            var game = Start();
            game.Put(0, Creature("Drake", "{R}", 4, 4, "Dragon"));
            game.Main(1);
            var bear = game.Cast(1, TestGame.Bear, "GG");
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Forest);
            game.Pass();
            game.Pass();
            var spell = game.Put(0, Real("Dispelling Exhale"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(bear) }));
            Finish(game, "ehold", "Drake", "Pay");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard), "Three lands are not enough for {4}.");
        }

        [Test]
        public void PhoenixFleetAirshipMultiplies()
        {
            var game = Start();
            for (var i = 0; i < 7; i++) game.Put(0, Real("Phoenix Fleet Airship"));
            var ship = game.Named(0, "Phoenix Fleet Airship")[0];
            Assert.That(ship.IsCreature, Is.False);
            var food = game.Put(0, TestGame.Bear);
            game.Resolve(0, MockDecks.Card("Give Up", "{B}", "Instant", "Sacrifice a creature."), "B");
            Finish(game);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((food.Zone, game.Named(0, "Phoenix Fleet Airship").Count >= 8, ship.IsCreature), Is.EqualTo((ZoneType.Graveyard, true, true)));
        }

        [Test]
        public void MasterOfTheWildHuntSendsWolves()
        {
            var game = Start();
            var master = game.Put(0, Real("Master of the Wild Hunt"));
            var wolves = Enumerable.Range(0, 2).Select(i => game.Put(0, Creature("Wolf " + i, "{G}", 2, 2, "Wolf"))).ToList();
            var giant = game.Put(1, Creature("Giant", "{6}", 3, 4));
            game.Use(0, master, "Tap all", At(giant));
            Finish(game);
            Assert.That((giant.Zone, wolves.All(w => w.IsTapped || w.Zone == ZoneType.Graveyard), wolves.Sum(w => w.Zone == ZoneType.Graveyard ? 2 : w.DamageMarked) >= 2), Is.EqualTo((ZoneType.Graveyard, true, true)));
        }

        [Test]
        public void GideonBlackbladeFightsOnYourTurn()
        {
            var game = Start();
            var (gideon, bear) = (game.Put(0, Real("Gideon Blackblade")), game.Put(0, TestGame.Bear));
            Assert.That((gideon.IsCreature, gideon.IsPlaneswalker, gideon.Power), Is.EqualTo((true, true, 4)));
            game.Resolve(0, Bolt, "R", At(gideon));
            Assert.That(gideon.GetCounters(CounterType.Loyalty), Is.EqualTo(4));
            game.Use(0, gideon, "gains your choice", At(bear));
            Finish(game, "ifelink");
            Assert.That((bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, false)));
            game.Main(1);
            game.Resolve(1, Bolt, "R", At(gideon));
            Assert.That((gideon.IsCreature, gideon.GetCounters(CounterType.Loyalty)), Is.EqualTo((false, 2)));
        }

        [Test]
        public void ChaosMutationTakesOneFromEachPlayer()
        {
            var game = Start();
            var (first, second) = (game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            var (a, b) = (game.PutOnTop(1, Creature("Ox", "{W}", 3, 3)), game.PutOnTop(2, Creature("Elk", "{W}", 3, 3)));
            game.PutOnTop(1, TestGame.Forest);
            game.Cast(0, Real("Chaos Mutation"), "URRRR", At(first), At(second));
            Finish(game);
            Assert.That((first.Zone, second.Zone, a.ControllerId, a.Zone, b.ControllerId, b.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 1, ZoneType.Battlefield, 2, ZoneType.Battlefield)));
        }

        [Test]
        public void ExtractBrainCastsASpellOfTheirs()
        {
            var game = Start();
            EmptyHands(game);
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Put(1, TestGame.Forest, ZoneType.Hand);
            var spell = game.Put(0, Real("Extract Brain"), ZoneType.Hand);
            game.GiveMana(0, "UBCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "X = 2", "P1", "Bear", "Yes");
            Assert.That((bear.Zone, bear.ControllerId, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void TomBertAndWilliamTurnToStone()
        {
            var game = Start();
            var trolls = game.Put(0, Real("Tom, Bert, and William"));
            game.Resolve(0, Murder, "B", At(trolls));
            Finish(game);
            Assert.That((trolls.Zone, trolls.IsCreature, trolls.Effective.HasType("Artifact")), Is.EqualTo((ZoneType.Battlefield, false, true)));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(trolls));
            Finish(game);
            Assert.That(trolls.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AzraOddsmakerBetsOnACreature()
        {
            var game = Start();
            game.Put(0, Real("Azra Oddsmaker"));
            var bear = game.Put(0, TestGame.Bear);
            EmptyHands(game);
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Yes", "Bear");
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(2));
        }

        [Test]
        public void TheirNumberIsLegionReturnsOnce()
        {
            var game = Start();
            var spell = game.Put(0, Real("Their Number Is Legion"), ZoneType.Graveyard);
            game.GiveMana(0, "BBBBCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "X = 2");
            Assert.That((game.Named(0, "Necron Warrior").Count(c => c.IsTapped), game.Player(0).Life, spell.Zone), Is.EqualTo((2, 42, ZoneType.Exile)));
        }

        [Test]
        public void GatewatchBeaconGivesLoyalty()
        {
            var game = Start();
            var beacon = game.Cast(0, Real("Gatewatch Beacon"), "WWW");
            Finish(game);
            var walker = game.Cast(0, MockDecks.Card("Walker", "{W}", "Planeswalker — Jace", "+1: Draw a card.", loyalty: 3), "W");
            Finish(game, "Yes");
            Assert.That((beacon.GetCounters(CounterType.Loyalty), walker.GetCounters(CounterType.Loyalty)), Is.EqualTo((2, 4)));
        }

        [Test]
        public void DragonsparkReactorHitsBoth()
        {
            var game = Start();
            var (reactor, giant) = (game.Put(0, Real("Dragonspark Reactor")), game.Put(1, Creature("Giant", "{6}", 6, 6)));
            for (var i = 0; i < 6; i++)
            {
                game.Cast(0, Rock, "CCC");
                Finish(game);
            }
            game.GiveMana(0, "CCCC");
            game.Use(0, reactor, "deals damage", At(1), At(giant));
            Finish(game);
            Assert.That((game.Player(1).Life, giant.Zone), Is.EqualTo((34, ZoneType.Graveyard)));
        }

        [Test]
        public void EverWatchingThresholdDrawsOnce()
        {
            var game = Start();
            game.Put(0, Real("Ever-Watching Threshold"));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.Main(1);
            var before = game.Player(0).Hand.Count;
            game.Attack((bears[0], At(0)), (bears[1], At(0)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 1));
        }

        // ---------------------------------------------------------------- Counters on lands, chosen numbers and more emblems

        [Test]
        public void InvasionOfGobakhanTaxesACard()
        {
            var game = Start();
            EmptyHands(game);
            var bird = game.Put(1, Creature("Bird", "{W}", 1, 1), ZoneType.Hand);
            var siege = game.Put(0, TwoFaced("Invasion of Gobakhan"), ZoneType.Hand);
            game.GiveMana(0, "WW");
            game.Submit(new CastSpell(0, siege.InstanceId));
            Finish(game, "P1", "Bird", "Yes");
            game.Main(1);
            game.GiveMana(1, "WW");
            Assert.That((bird.Zone, CanCast(game, 1, bird)), Is.EqualTo((ZoneType.Exile, false)));
            game.GiveMana(1, "W");
            Assert.That((CanCast(game, 1, bird), CanCast(game, 0, bird)), Is.EqualTo((true, false)));
        }

        [Test]
        public void AnthropologicalMissionStopsDiscarding()
        {
            var game = Start();
            var mission = game.Put(0, Real("Anthropological Mission"));
            EmptyHands(game);
            for (var i = 1; i <= 3; i++)
            {
                game.Cast(0, Hymn, "W");
                Finish(game);
                Assert.That((mission.GetCounters("quest"), game.Player(0).Hand.Count), Is.EqualTo((i, i < 3 ? 0 : 1)));
            }
        }

        [Test]
        public void BlackPantherMinesVibranium()
        {
            var game = Start();
            var (panther, forest) = (game.Put(0, Real("Black Panther, Wakandan King")), game.Put(0, TestGame.Forest));
            var bear = game.Cast(0, TestGame.Bear, "GG");
            Finish(game, "Forest");
            Assert.That(Counters(forest), Is.EqualTo(1));
            AddCounters(game, forest, CounterType.PlusOnePlusOne, 2);
            var before = game.Player(0).Hand.Count;
            game.GiveMana(0, "CCC");
            game.Use(0, panther, "Move all", At(forest), At(bear));
            Finish(game);
            Assert.That((Counters(forest), Counters(bear), game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((0, 3, 43, before + 1)));
        }

        [Test]
        public void MadameNullLendsPower()
        {
            var game = Start();
            game.Put(0, Real("Madame Null, Power Broker"));
            var bear = game.Cast(0, TestGame.Bear, "GG");
            Finish(game, "Pay", "Yes");
            Assert.That((game.Player(0).Life, Counters(bear)), Is.EqualTo((38, 2)));
        }

        [Test]
        public void SlumberingTrudgeSleepsWithoutMana()
        {
            foreach (var x in new[] { 1, 3 })
            {
                var game = Start();
                var trudge = game.Put(0, Real("Slumbering Trudge"), ZoneType.Hand);
                game.GiveMana(0, "G" + new string('C', x));
                game.Submit(new CastSpell(0, trudge.InstanceId));
                Finish(game, "X = " + x);
                Assert.That((trudge.IsTapped, trudge.GetCounters("stun")), Is.EqualTo(x == 1 ? (true, 2) : (false, 0)));
            }
        }

        [Test]
        public void CurseOfShakenFaithLeavesTheFirstSpellAlone()
        {
            var game = Start();
            var curse = game.Put(0, Real("Curse of Shaken Faith"));
            curse.AttachedToPlayerId = 1;
            game.Main(1);
            for (var i = 0; i < 3; i++)
            {
                game.Cast(1, Rock, "CCC");
                Finish(game);
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void AudaciousReshapersHurtYou()
        {
            var game = Start();
            var artificer = game.Put(0, Real("Audacious Reshapers"));
            game.Put(0, Rock);
            var engine = game.PutOnTop(0, MockDecks.Card("Engine", "{9}", "Artifact", ""));
            game.PutOnTop(0, TestGame.Forest);
            game.Use(0, artificer, "Reveal cards");
            Finish(game, "Rock");
            Assert.That((engine.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 38)));
        }

        [Test]
        public void SqueesRevengeDrawsOnlyWithoutALoss()
        {
            var game = Start();
            var before = game.Player(0).Hand.Count;
            game.Cast(0, Real("Squee's Revenge"), "UUR");
            Finish(game, "2");
            Assert.That(game.Player(0).Hand.Count - before, Is.EqualTo(0).Or.EqualTo(4));
        }

        [Test]
        public void SoulDivinerSpendsAnyCounter()
        {
            var game = Start();
            var (diviner, forest) = (game.Put(0, Real("Soul Diviner")), game.Put(0, TestGame.Forest));
            AddCounters(game, forest, "charge", 1);
            var before = game.Player(0).Hand.Count;
            game.Use(0, diviner, "Draw a card");
            Finish(game);
            Assert.That((forest.GetCounters("charge"), game.Player(0).Hand.Count), Is.EqualTo((0, before + 1)));
        }

        [Test]
        public void TaiiWakeenAimsExactly()
        {
            var game = Start();
            var (taii, bear) = (game.Put(0, Real("Taii Wakeen, Perfect Shot")), game.Put(1, Creature("Ox", "{W}", 2, 5)));
            var before = game.Player(0).Hand.Count;
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, taii.InstanceId, 0));
            Finish(game, "X = 2");
            game.Resolve(0, Bolt, "R", At(bear));
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, before + 1)));
        }

        [Test]
        public void TawnosCopiesBeastsAsArtifacts()
        {
            var game = Start();
            game.Put(0, Real("Tawnos, the Toymaker"));
            game.Cast(0, Creature("Elk", "{G}", 3, 3, "Beast"), "G");
            Finish(game, "Yes", "Copy");
            var both = game.Named(0, "Elk");
            Assert.That((both.Count, both.Single(c => c.IsToken).Effective.HasType("Artifact"), both.Single(c => !c.IsToken).Effective.HasType("Artifact")), Is.EqualTo((2, true, false)));
        }

        [Test]
        public void JaredCarthalionCountsColors()
        {
            var game = Start();
            var jared = game.Put(0, Real("Jared Carthalion"));
            var (ox, rock) = (game.Put(0, Creature("Ox", "{W}{U}{B}", 1, 1)), game.Put(0, Creature("Golem", "{3}", 1, 1)));
            game.Use(0, jared, "Choose up to two", At(ox), At(rock));
            Finish(game);
            Assert.That((Counters(ox), Counters(rock)), Is.EqualTo((3, 0)));
            game.Main(0);
            AddCounters(game, jared, CounterType.Loyalty, 6);
            var all = game.Put(0, Creature("Rainbow", "{W}{U}{B}{R}{G}", 1, 1), ZoneType.Graveyard);
            game.Use(0, jared, "multicolored", At(all));
            Finish(game);
            Assert.That((all.Zone, game.Named(0, "Treasure").Count), Is.EqualTo((ZoneType.Hand, 2)));
        }

        [Test]
        public void MysteriousStrangerCopiesOneAtRandom()
        {
            var game = Start();
            game.Put(0, Hymn, ZoneType.Graveyard);
            game.Put(1, Hymn, ZoneType.Graveyard);
            game.Cast(0, Real("Mysterious Stranger"), "RRRR");
            Finish(game, "Hymn", "Cast", "Yes");
            Assert.That((game.Player(0).Life, game.State.Cards.Count(c => c.Name == "Hymn" && c.Zone == ZoneType.Exile && !c.IsToken)), Is.EqualTo((43, 2)));
        }

        [Test]
        public void CelebornGrowsForEachCardSeen()
        {
            var game = Start();
            var celeborn = game.Put(0, Real("Celeborn the Wise"));
            game.Resolve(0, MockDecks.Card("Look", "{U}", "Sorcery", "Scry 3."), "U");
            Finish(game);
            Assert.That(celeborn.Power, Is.EqualTo(6));
        }

        [Test]
        public void GiantOpportunityBothWays()
        {
            var game = Start();
            game.Cast(0, Real("Giant Opportunity"), "GGG");
            Finish(game, "Yes");
            Assert.That(game.Named(0, "Food"), Has.Count.EqualTo(3));
            game.Cast(0, Real("Giant Opportunity"), "GGG");
            Finish(game, "Yes", "Sacrifice", "Food");
            Assert.That((game.Named(0, "Food").Count, game.Named(0, "Giant").Single().Power), Is.EqualTo((1, 7)));
        }

        [Test]
        public void FurygaleFlockingAttacksEverybody()
        {
            var game = Start();
            game.Cast(0, Real("Furygale Flocking"), "RRCCCCCCCC");
            Finish(game);
            var elementals = game.Named(0, "Elemental");
            Assert.That((elementals.Count, elementals.Count(e => CanAttack(game, e, 1)), elementals.All(e => e.HasKeyword(Keyword.Haste))), Is.EqualTo((4, 2, true)).Or.EqualTo((4, 4, true)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(elementals[0].InstanceId, At(1))), "attack");
        }

        [Test]
        public void VulpineHarvesterUsesTheTotalPower()
        {
            var game = Start();
            var (fox, other) = (game.Put(0, Real("Vulpine Harvester")), game.Put(0, Creature("Drone", "{1}", 2, 2, "Phyrexian")));
            var engine = game.Put(0, MockDecks.Card("Engine", "{5}", "Artifact", ""), ZoneType.Graveyard);
            game.Attack((fox, At(1)), (other, At(1)));
            Finish(game, "Engine");
            Assert.That(engine.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void IrohSharesAPermanent()
        {
            var game = Start();
            var (iroh, forest) = (game.Put(0, Real("Iroh, Tea Master")), game.Put(0, TestGame.Forest));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "P1", "Forest", "Yes");
            var ally = game.Named(0, "Ally").Single();
            Assert.That((forest.ControllerId, Counters(ally), iroh.ControllerId), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void NahiriForgesABlade()
        {
            var game = Start();
            var nahiri = game.Put(0, Real("Nahiri, the Lithomancer"));
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}"));
            game.Use(0, nahiri, "Kor Soldier");
            Finish(game, "Sword", "Yes");
            var kor = game.Named(0, "Kor Soldier").Single();
            Assert.That(sword.AttachedToId, Is.EqualTo((int?)kor.InstanceId));
            game.Main(0);
            AddCounters(game, nahiri, CounterType.Loyalty, 9);
            game.Use(0, nahiri, "Stoneforged Blade");
            Finish(game);
            var blade = game.Named(0, "Stoneforged Blade").Single();
            game.Submit(new ActivateAbility(0, blade.InstanceId, 0, new[] { At(kor) }));
            Finish(game);
            Assert.That((kor.Power, kor.HasKeyword(Keyword.DoubleStrike), blade.HasKeyword(Keyword.Indestructible)), Is.EqualTo((7, true, true)));
        }

        [Test]
        public void GuidelightPathmakerSortsByManaValue()
        {
            foreach (var isSmall in new[] { true, false })
            {
                var game = Start();
                var rock = game.PutOnTop(0, MockDecks.Card("Gear", isSmall ? "{2}" : "{3}", "Artifact", ""));
                game.Cast(0, Real("Guidelight Pathmaker"), "WUUUUU");
                Finish(game, "Gear", "Yes");
                Assert.That(rock.Zone, Is.EqualTo(isSmall ? ZoneType.Battlefield : ZoneType.Hand));
            }
        }

        [Test]
        public void JacesMachinationsMakesAQuickJace()
        {
            var game = Start();
            game.Main(1);
            game.Pass();
            game.Pass();
            game.Cast(0, Real("Jace's Machinations"), "UUU");
            Finish(game);
            var jace = game.Player(0).Battlefield.Single(c => c.IsPlaneswalker);
            Assert.That(jace.GetCounters(CounterType.Loyalty), Is.EqualTo(8));
            for (var i = 0; i < 3 && game.State.PriorityPlayerId != 0; i++) game.Pass();
            var before = game.Player(0).Hand.Count;
            game.Use(0, jace, "Draw a card");
            game.ResolveStack();
            Assert.That((jace.GetCounters(CounterType.Loyalty), game.Player(0).Hand.Count), Is.EqualTo((5, before + 1)));
        }

        [Test]
        public void SensationalSpiderManDrawsForStunCounters()
        {
            var game = Start();
            var (spider, bear) = (game.Put(0, Real("Sensational Spider-Man")), game.Put(1, TestGame.Bear));
            var before = game.Player(0).Hand.Count;
            game.Attack((spider, At(1)));
            Finish(game, "Bear", "1", "Yes");
            Assert.That((bear.IsTapped, bear.GetCounters("stun"), game.Player(0).Hand.Count), Is.EqualTo((true, 0, before + 1)));
        }

        [Test]
        public void KozileksReturnTwice()
        {
            var game = Start();
            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 5, 5)));
            var spell = game.Cast(0, Real("Kozilek's Return"), "RRR");
            Finish(game);
            Assert.That((bear.Zone, giant.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            game.Main(0);
            game.Cast(0, Creature("Titan", "{7}", 7, 7, "Eldrazi"), "CCCCCCC");
            Finish(game, "Yes");
            Assert.That((spell.Zone, giant.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void LavalancheHitsAWalkerAndItsFriends()
        {
            var game = Start();
            var (bear, other) = (game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            var walker = game.Put(1, MockDecks.Card("Walker", "{3}", "Planeswalker — Jace", "+1: Draw a card.", loyalty: 5));
            var spell = game.Put(0, Real("Lavalanche"), ZoneType.Hand);
            game.GiveMana(0, "BRGCC");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(walker) }));
            Finish(game, "X = 2");
            Assert.That((bear.Zone, other.Zone, walker.GetCounters(CounterType.Loyalty), game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 3, 40)));
        }

        [Test]
        public void BloodsporeThrinaxSharesItsSize()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            var thrinax = game.Cast(0, Real("Bloodspore Thrinax"), "GGGG");
            Finish(game, "Bear");
            Assert.That(Counters(thrinax), Is.EqualTo(1));
            var elk = game.Cast(0, Creature("Elk", "{G}", 1, 1), "G");
            Finish(game);
            Assert.That(Counters(elk), Is.EqualTo(1));
        }

        [Test]
        public void UrsineMonstrosityRages()
        {
            var game = Start();
            var bear = game.Put(0, Real("Ursine Monstrosity"));
            game.Put(0, Bolt, ZoneType.Graveyard);
            game.PutOnTop(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((5, true)));
            Assert.That(new[] { 1, 2 }.Count(p => CanAttack(game, bear, p)), Is.GreaterThan(0));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0), "attack");
        }

        [Test]
        public void ShellshockMakesMutagen()
        {
            var game = Start();
            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(2, Creature("Giant", "{6}", 6, 6)));
            var spell = game.Put(0, Real("Shellshock"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "X = 2", "Bear", "Giant");
            Assert.That((bear.Zone, giant.DamageMarked, game.Named(0, "Mutagen").Count), Is.EqualTo((ZoneType.Graveyard, 2, 2)));
        }

        [Test]
        public void TrepanationBladeCountsTheRevealedCards()
        {
            var game = Start();
            var (blade, bear) = (game.Put(0, Real("Trepanation Blade")), game.Put(0, TestGame.Bear));
            blade.AttachedToId = bear.InstanceId;
            var land = game.PutOnTop(1, TestGame.Forest);
            game.PutOnTop(1, Bolt);
            game.PutOnTop(1, Bolt);
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((bear.Power, bear.Toughness, land.Zone), Is.EqualTo((5, 2, ZoneType.Graveyard)));
        }

        [Test]
        public void TechnomancerReturnsSmallMachines()
        {
            var game = Start();
            var golems = new[] { 3, 3, 1 }.Select((n, i) => game.Put(0, MockDecks.Card("Golem " + i, "{" + n + "}", "Artifact Creature — Golem", "", n, n), ZoneType.Graveyard)).ToList();
            game.Cast(0, Real("Technomancer"), "BBBBBBB");
            Finish(game, "Golem 0", "Golem 1", "Golem 2");
            Assert.That(golems.Select(g => g.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { true, true, false }));
        }

        [Test]
        public void GalesRedirectionTakesASpell()
        {
            var game = Start();
            game.Main(1);
            var giant = game.Cast(1, Creature("Giant", "{6}", 6, 6), "CCCCCC");
            game.Pass();
            game.Pass();
            game.Cast(0, Real("Gale's Redirection"), "UUUUU", At(giant));
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(0);
            game.GiveMana(0, "RRRRRR");
            Assert.That((CanCast(game, 0, giant), CanCast(game, 1, giant)), Is.EqualTo((true, false)));
        }

        [Test]
        public void SpidersManNeedsTheWeb()
        {
            foreach (var isSlinging in new[] { true, false })
            {
                var game = Start();
                var bear = game.Put(0, TestGame.Bear);
                bear.IsTapped = true;
                var spiders = game.Put(0, Real("Spiders-Man, Heroic Horde"), ZoneType.Hand);
                game.GiveMana(0, "GGGGGG");
                game.Submit(new CastSpell(0, spiders.InstanceId));
                Finish(game, isSlinging ? "eb-slinging" : "Normally", "Bear");
                Assert.That((game.Player(0).Life, game.Named(0, "Spider").Count, bear.Zone), Is.EqualTo(isSlinging ? (43, 2, ZoneType.Hand) : (40, 0, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void SionaRewardsAuras()
        {
            var game = Start();
            game.Put(0, Real("Siona, Captain of the Pyleas"));
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, MockDecks.Card("Blessing", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1."), "W", At(bear));
            Finish(game);
            Assert.That((bear.Power, game.Named(0, "Human Soldier").Count), Is.EqualTo((3, 1)));
        }

        [Test]
        public void RealmSeekersCountEveryHand()
        {
            var game = Start();
            var hands = game.State.LivingPlayers.Sum(p => p.Hand.Count);
            var seekers = game.Cast(0, Real("Realm Seekers"), "GGGGGG");
            Finish(game);
            Assert.That(Counters(seekers), Is.EqualTo(hands));
        }

        [Test]
        public void OminousHarvestHasGravestorm()
        {
            var game = Start();
            foreach (var bear in new[] { game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear) }) game.Resolve(0, Murder, "B", At(bear));
            var before = game.Player(0).Hand.Count;
            game.Cast(0, Real("Ominous Harvest"), "BBB", At(0));
            Finish(game, "Keep", "No");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((before + 3, 37)));
        }

        [Test]
        public void EdECountsAttackers()
        {
            var game = Start();
            var robot = game.Put(0, Real("ED-E, Lonesome Eyebot"));
            AddCounters(game, robot, "quest", 1);
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear) };
            game.Attack((bears[0], At(1)), (bears[1], At(1)));
            Finish(game);
            Assert.That(robot.GetCounters("quest"), Is.EqualTo(2));
            var before = game.Player(0).Hand.Count;
            game.GiveMana(0, "CC");
            game.Use(0, robot, "Draw a card");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 3));
        }

        [Test]
        public void BaruSpeaksToBigWurms()
        {
            var game = Start();
            var (baru, wurm) = (game.Put(0, Real("Baru, Wurmspeaker")), game.Put(0, Creature("Old Wurm", "{G}", 4, 4, "Wurm")));
            Assert.That((wurm.Power, wurm.HasKeyword(Keyword.Trample)), Is.EqualTo((6, true)));
            game.GiveMana(0, "GC");
            game.Use(0, baru, "4/4 green Wurm");
            Finish(game);
            Assert.That(game.Named(0, "Wurm").Single().Power, Is.EqualTo(6));
        }

        [Test]
        public void YorvoGrowsTwiceForBigFriends()
        {
            var game = Start();
            var yorvo = game.Cast(0, Real("Yorvo, Lord of Garenbrig"), "GGG");
            Finish(game);
            game.Cast(0, TestGame.Bear, "GG");
            Finish(game);
            Assert.That(Counters(yorvo), Is.EqualTo(5));
            game.Cast(0, Creature("Elk", "{G}", 9, 9), "G");
            Finish(game);
            Assert.That(Counters(yorvo), Is.EqualTo(7));
        }

        [Test]
        public void TheUrSphinxPlaysFromEveryLibrary()
        {
            var game = Start();
            var sphinx = game.Put(0, Real("The Ur-Sphinx"));
            var (hymn, bear) = (game.PutOnTop(1, Hymn), game.PutOnTop(2, TestGame.Bear));
            game.Attack((sphinx, At(1)));
            Finish(game, "Cast", "Hymn", "Bear", "Yes");
            Assert.That((game.Player(0).Life, bear.ControllerId, bear.Zone, hymn.Zone), Is.EqualTo((43, 0, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void DepartedDeckhandHidesOthers()
        {
            var game = Start();
            var (deckhand, bear) = (game.Put(0, Real("Departed Deckhand")), game.Put(0, TestGame.Bear));
            var (wall, ghost) = (game.Put(1, Creature("Wall", "{W}", 0, 9)), game.Put(1, Creature("Ghost", "{W}", 1, 1, "Spirit")));
            game.GiveMana(0, "UUUU");
            game.Use(0, deckhand, "can't be blocked", At(bear));
            Finish(game);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(LegalActionGenerator.GetPossibleBlocks(game.State, 1).Select(b => b.BlockerId).Distinct(), Is.EqualTo(new[] { ghost.InstanceId }));
            game.Submit(new DeclareBlockers(1));
            game.Cast(0, MockDecks.Card("Pat", "{G}", "Instant", "Target creature gets +1/+1 until end of turn."), "G", At(deckhand));
            Finish(game);
            Assert.That((deckhand.Zone, wall.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void SavageSummoningIsFastAndSafe()
        {
            var game = Start();
            game.Main(1);
            game.Pass();
            game.Pass();
            game.Resolve(0, Real("Savage Summoning"), "G");
            for (var i = 0; i < 3 && game.State.PriorityPlayerId != 0; i++) game.Pass();
            var bear = game.Cast(0, TestGame.Bear, "GG");
            game.Pass();
            game.Cast(1, MockDecks.Card("No", "{U}", "Instant", "Counter target spell."), "U", At(bear));
            Finish(game);
            Assert.That((bear.Zone, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ObNixilisHasAnEmblemThatCostsCreatures()
        {
            var game = Start();
            var ob = game.Put(0, Real("Ob Nixilis of the Black Oath"));
            game.Use(0, ob, "Each opponent loses");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 39)));
            game.Main(0);
            AddCounters(game, ob, CounterType.Loyalty, 8);
            game.Use(0, ob, "emblem");
            game.ResolveStack();
            game.Put(0, Creature("Ox", "{W}", 3, 3));
            game.GiveMana(0, "BC");
            var before = game.Player(0).Hand.Count;
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => game.State.GetCard(a.CardId).Zone == ZoneType.Command));
            Finish(game, "Ox");
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((45, before + 3)));
        }

        [Test]
        public void WhiskervaleForerunnerFindsAFriend()
        {
            var game = Start();
            var mouse = game.Put(0, Real("Whiskervale Forerunner"));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, MockDecks.Card("Pat", "{G}", "Instant", "Target creature gets +1/+1 until end of turn."), "G", At(mouse));
            Finish(game, "Bear", "Yes");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AnEmblemHasItsOwnAbility()
        {
            var game = Start();
            var (karn, rock) = (game.Put(0, Real("Karn, Living Legacy")), game.Put(0, Rock));
            AddCounters(game, karn, CounterType.Loyalty, 7);
            game.Use(0, karn, "emblem");
            game.ResolveStack();
            var emblem = game.Player(0).CommandZone.Single(c => c.IsEmblem);
            game.Submit(new ActivateAbility(0, emblem.InstanceId, 0, new[] { At(1) }));
            Finish(game, "Rock");
            Assert.That((rock.IsTapped, game.Player(1).Life), Is.EqualTo((true, 39)));
        }

        [Test]
        public void KarnLooksAsFarAsYouPay()
        {
            var game = Start();
            var karn = game.Put(0, Real("Karn, Living Legacy"));
            var ox = game.PutOnTop(0, Creature("Ox", "{W}", 2, 2));
            game.PutOnTop(0, TestGame.Bear);
            game.GiveMana(0, "CCC");
            game.Use(0, karn, "any amount");
            Finish(game, "X = 2", "Ox", "Yes");
            Assert.That((ox.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 1)));
        }

        // ---------------------------------------------------------------- What was left without a test

        [Test]
        public void OildeepGearhulkReplacesACard()
        {
            var game = Start();
            EmptyHands(game);
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Cast(0, Real("Oildeep Gearhulk"), "UUBB");
            Finish(game, "P1", "Bear", "Yes");
            Assert.That((bear.Zone, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void FblthpDrawsOnYourTurn()
        {
            var game = Start();
            var fblthp = game.Put(0, Real("Fblthp, Impossibly Lost"));
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear) };
            var before = game.Player(0).Hand.Count;
            game.Attack((bears[0], At(1)), (bears[1], At(2)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, fblthp.Zone), Is.EqualTo((before + 2, ZoneType.Library)));
        }

        [Test]
        public void DragonsApproachFindsADragon()
        {
            var game = Start();
            var old = Enumerable.Range(0, 4).Select(i => game.Put(0, Real("Dragon's Approach"), ZoneType.Graveyard)).ToList();
            var dragon = game.PutOnTop(0, Creature("Drake", "{R}", 4, 4, "Dragon"));
            var spell = game.Cast(0, Real("Dragon's Approach"), "RRR");
            Finish(game, "Yes", "Drake");
            Assert.That((game.Player(1).Life, game.Player(2).Life, dragon.Zone, spell.Zone, old.Count(o => o.Zone == ZoneType.Exile)), Is.EqualTo((37, 37, ZoneType.Battlefield, ZoneType.Exile, 4)));
        }

        [Test]
        public void RankleAndTorbranMakeDamageWorse()
        {
            var game = Start();
            var both = game.Put(0, Real("Rankle and Torbran"));
            var (bear, theirs) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.Attack((both, At(1)), (bear, At(2)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage);
            Finish(game, "Treasure", "plus 2", "No more");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Named(0, "Treasure").Count, game.Named(1, "Treasure").Count, game.Player(2).Life, theirs.Zone), Is.EqualTo((1, 1, 36, ZoneType.Battlefield)), "First strike comes first.");
        }

        [Test]
        public void EvenTheScoreIsCheapAfterFourCards()
        {
            var game = Start();
            var spell = game.Put(0, Real("Even the Score"), ZoneType.Hand);
            Assert.That(CanCast(game, 0, spell), Is.False);
            game.Resolve(0, MockDecks.Card("Gift", "{U}", "Instant", "Target player draws four cards."), "U", At(1));
            var before = game.Player(0).Hand.Count - 1;
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "X = 2");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 2));
        }

        [Test]
        public void GhoulsNightOutRaisesOneFromEachGraveyard()
        {
            var game = Start();
            var bears = new[] { 0, 1, 2 }.Select(p => game.Put(p, TestGame.Bear, ZoneType.Graveyard)).ToList();
            var second = game.Put(1, Creature("Ox", "{W}", 2, 2), ZoneType.Graveyard);
            game.Cast(0, Real("Ghouls' Night Out"), "BBBBB");
            Finish(game, "Bear");
            Assert.That((bears.Count(b => b.ControllerId == 0 && b.Effective.HasType("Zombie") && b.HasKeyword(Keyword.Decayed)), second.Zone), Is.EqualTo((3, ZoneType.Graveyard)));
        }

        [Test]
        public void AnowonMillsForEachDamage()
        {
            var game = Start();
            game.Put(0, Real("Anowon, the Ruin Thief"));
            var rogues = Enumerable.Range(0, 2).Select(i => game.Put(0, Creature("Thief " + i, "{B}", 1, 1, "Rogue"))).ToList();
            for (var i = 0; i < 4; i++) game.PutOnTop(1, i == 1 ? TestGame.Bear : TestGame.Forest);
            var (hand, yard) = (game.Player(0).Hand.Count, game.Player(1).Graveyard.Count);
            game.Attack((rogues[0], At(1)), (rogues[1], At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(1).Graveyard.Count - yard, game.Player(0).Hand.Count - hand), Is.EqualTo((36, 4, 1)));
        }

        [Test]
        public void HulkSmashWithTeamwork()
        {
            var game = Start();
            var (hulk, bear, rock) = (game.Put(0, Creature("Hulk", "{G}", 5, 5)), game.Put(1, TestGame.Bear), game.Put(1, Rock));
            var spell = game.Put(0, Real("HULK SMASH!"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "eamwork", "Destroy", "Hulk", "Rock", "Bear", "Done");
            Assert.That((hulk.IsTapped, bear.Zone, rock.Zone), Is.EqualTo((true, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void TaigamGivesReboundAfterAttacking()
        {
            var game = Start();
            var taigam = game.Put(0, Real("Taigam, Ojutai Master"));
            game.Attack((taigam, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var hymn = game.Cast(0, Hymn, "W");
            Finish(game);
            Assert.That((hymn.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 43)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Cast", "Yes");
            Assert.That((hymn.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 46)));
        }

        [Test]
        public void WeatherlightCompleatedGrowsBySadness()
        {
            var game = Start();
            var ship = game.Put(0, Real("Weatherlight Compleated"));
            AddCounters(game, ship, "phyresis", 3);
            Assert.That(ship.IsCreature, Is.False);
            game.Resolve(0, Murder, "B", At(game.Put(0, TestGame.Bear)));
            Finish(game);
            Assert.That((ship.IsCreature, ship.Effective.HasType("Phyrexian"), ship.Effective.HasType("Artifact")), Is.EqualTo((true, true, true)));
            AddCounters(game, ship, "phyresis", 2);
            var before = game.Player(0).Hand.Count;
            game.Resolve(0, Murder, "B", At(game.Put(0, TestGame.Bear)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 1));
        }

        [Test]
        public void BrightPalmLendsItsAbility()
        {
            var game = Start();
            var (bear, small, big) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 6, 6)));
            game.Cast(0, Real("Bright-Palm, Soul Awakener"), "RGWG");
            Finish(game, "Bear");
            Assert.That(Counters(bear), Is.EqualTo(1));
            game.Attack((bear, At(1)));
            Finish(game, "Bear");
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That((Counters(bear), LegalActionGenerator.GetPossibleBlocks(game.State, 1).Any(b => b.BlockerId == small.InstanceId), LegalActionGenerator.GetPossibleBlocks(game.State, 1).Any(b => b.BlockerId == big.InstanceId)),
                Is.EqualTo((2, false, true)));
        }

        [Test]
        public void MindFuneralStopsAtTheFourthLand()
        {
            var game = Start();
            for (var i = 0; i < 6; i++) game.PutOnTop(1, i % 2 == 0 ? TestGame.Forest : TestGame.Bear);
            var before = game.Player(1).Graveyard.Count;
            game.Cast(0, Real("Mind Funeral"), "UBB");
            Finish(game, "P1");
            Assert.That(game.Player(1).Graveyard.Skip(before).Count(c => c.Name == "Forest"), Is.EqualTo(4));
        }

        [Test]
        public void EivorWolfKissedMillsByDamage()
        {
            var game = Start();
            var eivor = game.Put(0, Real("Eivor, Wolf-Kissed"));
            for (var i = 0; i < 7; i++) game.PutOnTop(0, i == 3 ? TestGame.Forest : i == 5 ? Real("Tale of Tinúviel") : TestGame.Bear);
            game.Attack((eivor, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Tinúviel", "Forest");
            Assert.That((game.Named(0, "Forest").Count, game.Named(0, "Tale of Tinúviel").Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void YavimayaDryadPlantsAForestElsewhere()
        {
            var game = Start();
            game.Cast(0, Real("Yavimaya Dryad"), "GGG");
            Finish(game, "P1", "Forest", "Yes");
            Assert.That((game.Named(1, "Forest").Count(f => f.IsTapped), game.Named(0, "Forest").Count), Is.EqualTo((1, 0)));
        }

        [Test]
        public void RavenousSlimeEatsTheirDead()
        {
            var game = Start();
            var (slime, giant, mine) = (game.Put(0, Real("Ravenous Slime")), game.Put(1, Creature("Giant", "{6}", 6, 6)), game.Put(0, TestGame.Bear));
            game.Resolve(0, Murder, "B", At(giant));
            game.Resolve(0, Murder, "B", At(mine));
            Assert.That((giant.Zone, Counters(slime), mine.Zone), Is.EqualTo((ZoneType.Exile, 6, ZoneType.Graveyard)));
        }

        [Test]
        public void SecretSalvageFindsTheSameName()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var others = Enumerable.Range(0, 3).Select(i => game.PutOnTop(0, TestGame.Bear)).ToList();
            game.Cast(0, Real("Secret Salvage"), "BBBBB", At(bear));
            Finish(game, "Bear");
            Assert.That((bear.Zone, others.Count(o => o.Zone == ZoneType.Hand)), Is.EqualTo((ZoneType.Exile, 3)));
        }

        [Test]
        public void SheHulkCountsBlockers()
        {
            var game = Start();
            var hulk = game.Put(0, Real("She-Hulk, Wallbreaker"));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.Attack((hulk, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, bears.Select(b => new BlockDeclaration(b.InstanceId, hulk.InstanceId)).ToArray()));
            Finish(game);
            Assert.That(Counters(hulk), Is.EqualTo(2));
        }

        [Test]
        public void BoreasChargerCatchesUpOnLands()
        {
            var game = Start();
            var pegasus = game.Put(0, Real("Boreas Charger"));
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Forest);
            var plains = MockDecks.Card("Plains", "", "Basic Land — Plains", "");
            for (var i = 0; i < 4; i++) game.PutOnTop(0, plains);
            game.Resolve(0, Murder, "B", At(pegasus));
            Finish(game, "P1", "Plains");
            Assert.That((game.Named(0, "Plains").Count(l => l.IsTapped), game.Player(0).Hand.Count(c => c.Name == "Plains")), Is.EqualTo((1, 2)));
        }

        [Test]
        public void DackFaydenHelpsEverybody()
        {
            var game = Start();
            game.PutOnTop(0, Creature("Ox", "{W}", 3, 3));
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, Creature("Elk", "{W}", 3, 3));
            game.Cast(0, Real("Dack Fayden, Helping Hand"), "WWWWWW");
            Finish(game);
            var both = new[] { "Ox", "Elk" }.Select(n => game.State.Battlefield.Single(c => c.Name == n)).ToList();
            Assert.That(both.Select(c => c.ControllerId).OrderBy(i => i), Is.EqualTo(new[] { 1, 2 }));
            game.Main(1);
            var first = both.Single(c => c.ControllerId == 1);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1), "attack");
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(first.InstanceId, At(0))), "");
        }

        [Test]
        public void CultivatorOfBladesLeads()
        {
            var game = Start();
            var elf = game.Put(0, Real("Cultivator of Blades"));
            AddCounters(game, elf, CounterType.PlusOnePlusOne, 2);
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((elf, At(1)), (bear, At(1)));
            Finish(game, "Yes");
            Assert.That((elf.Power, bear.Power), Is.EqualTo((3, 5)));
        }

        [Test]
        public void CallDamageControlReturnsTwoKinds()
        {
            var game = Start();
            var (bear, forest) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, TestGame.Forest, ZoneType.Graveyard));
            var spell = game.Put(0, Real("Call Damage Control"), ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "creature card", "land card", "Bear", "Forest", "Done");
            Assert.That((bear.Zone, forest.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void GrapplingHookPullsABlocker()
        {
            var game = Start();
            var (hook, bear, wall) = (game.Put(0, Real("Grappling Hook")), game.Put(0, TestGame.Bear), game.Put(1, Creature("Wall", "{W}", 0, 9)));
            hook.AttachedToId = bear.InstanceId;
            game.Attack((bear, At(1)));
            Finish(game, "Wall", "Yes");
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1), "block");
        }

        [Test]
        public void HolyAvengerDressesItsBearer()
        {
            var game = Start();
            var (sword, bear) = (game.Put(0, Real("Holy Avenger")), game.Put(0, TestGame.Bear));
            var aura = game.Put(0, MockDecks.Card("Blessing", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1."), ZoneType.Hand);
            sword.AttachedToId = bear.InstanceId;
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That(aura.AttachedToId == null || aura.AttachedToId == bear.InstanceId, Is.True);
            Assert.That((aura.AttachedToId, bear.Power), Is.EqualTo(((int?)bear.InstanceId, 3)));
        }

        [Test]
        public void ZameckGuildmageGrowsAndDraws()
        {
            var game = Start();
            var mage = game.Put(0, Real("Zameck Guildmage"));
            game.GiveMana(0, "GU");
            game.Use(0, mage, "additional +1/+1");
            game.ResolveStack();
            var bear = game.Cast(0, TestGame.Bear, "GG");
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(1));
            var before = game.Player(0).Hand.Count;
            game.GiveMana(0, "GU");
            game.Use(0, mage, "Draw a card");
            Finish(game, "Bear");
            Assert.That((Counters(bear), game.Player(0).Hand.Count), Is.EqualTo((0, before + 1)));
        }

        [Test]
        public void SurveyMechanCountsLandNames()
        {
            var game = Start();
            var mechan = game.Put(0, Real("Survey Mechan"));
            for (var i = 0; i < 6; i++) game.Put(0, MockDecks.Card("Land " + (i % 5), "", "Land", "{T}: Add {C}."));
            game.GiveMana(0, "CCCCC");
            var before = game.Player(0).Hand.Count;
            game.Use(0, mechan, "3 damage", At(1), At(0));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life, game.Player(0).Hand.Count, game.Player(0).ManaPool.Total), Is.EqualTo((37, 43, before + 3, 0)));
        }

        [Test]
        public void CurseOfSurveillanceServesTheOthers()
        {
            var game = Start();
            game.Put(0, Real("Curse of Surveillance")).AttachedToPlayerId = 1;
            game.Put(0, Real("Curse of Surveillance")).AttachedToPlayerId = 1;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var hands = game.State.LivingPlayers.Select(p => p.Hand.Count).ToList();
            Finish(game, "P0", "P2");
            Assert.That(game.State.LivingPlayers.Select((p, i) => p.Hand.Count - hands[i]), Is.EqualTo(new[] { 4, 0, 4 }).Or.EqualTo(new[] { 4, 0, 0 }));
        }

        [Test]
        public void AloyDiscovers()
        {
            var game = Start();
            game.Put(0, Real("Aloy, Savior of Meridian"));
            var machine = game.Put(0, MockDecks.Card("Strider", "{3}", "Artifact Creature — Robot", "", 3, 3));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.PutOnTop(0, Creature("Giant", "{6}", 6, 6));
            game.Attack((machine, At(1)));
            Finish(game, "Cast", "Yes");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void StandstillPunishesTheFirstSpell()
        {
            var game = Start();
            var still = game.Put(0, Real("Standstill"));
            game.Main(1);
            var hands = game.State.LivingPlayers.Select(p => p.Hand.Count).ToList();
            game.Cast(1, Hymn, "W");
            Finish(game);
            Assert.That((still.Zone, game.Player(0).Hand.Count - hands[0], game.Player(2).Hand.Count - hands[2], game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 3, 3, hands[1])));
        }

        [Test]
        public void MemoriesReturningIsShared()
        {
            var game = Start();
            var cards = Enumerable.Range(0, 5).Select(i => game.PutOnTop(0, Creature("Memory " + i, "{G}", 1, 1))).ToList();
            game.Cast(0, Real("Memories Returning"), "UUUU");
            Finish(game);
            Assert.That((cards.Count(c => c.Zone == ZoneType.Hand), cards.Count(c => c.Zone == ZoneType.Library)), Is.EqualTo((3, 2)));
        }

        [Test]
        public void TheHorusHeresyBorrowsCreatures()
        {
            var game = Start();
            var (first, second) = (game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            var saga = game.Cast(0, Real("The Horus Heresy"), "UUUUBR");
            Finish(game, "Bear");
            Assert.That((first.ControllerId, second.ControllerId), Is.EqualTo((0, 0)));
            var before = game.Player(0).Hand.Count;
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 2));
            game.Resolve(0, MockDecks.Card("Clear", "{W}", "Instant", "Destroy target enchantment."), "W", At(saga));
            Assert.That((first.ControllerId, second.ControllerId), Is.EqualTo((1, 2)));
        }

        [Test]
        public void DeathInHeavenRaisesCybermen()
        {
            var game = Start();
            var saga = game.Put(0, Real("Death in Heaven"));
            var giant = game.Put(1, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard);
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game, "P1");
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game, "P2");
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            Assert.That((giant.Zone, giant.ControllerId, giant.IsFaceDown, giant.Power, giant.Effective.HasType("Cyberman")), Is.EqualTo((ZoneType.Battlefield, 0, true, 2, true)));
        }

        [Test]
        public void FireLordOzaiBurnsAFriend()
        {
            var game = Start();
            var (ozai, giant) = (game.Put(0, Real("Fire Lord Ozai")), game.Put(0, Creature("Giant", "{6}", 6, 6)));
            game.Attack((ozai, At(1)));
            Finish(game, "Yes", "Giant");
            Assert.That((giant.Zone, game.Player(0).ManaPool[ManaType.R]), Is.EqualTo((ZoneType.Graveyard, 6)));
            var bird = game.PutOnTop(1, Creature("Bird", "{U}", 1, 1));
            game.PutOnTop(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(6));
            game.Use(0, ozai, "Exile the top card");
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            CastIt(game, 0, bird);
            Finish(game);
            Assert.That((bird.Zone, bird.ControllerId, game.Player(2).Exile.Any(c => CanCast(game, 0, c))), Is.EqualTo((ZoneType.Battlefield, 0, false)));
        }

        [Test]
        public void SentinelTowerCountsEarlierSpells()
        {
            var game = Start();
            game.Put(0, Real("Sentinel Tower"));
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Hymn, "W");
                Finish(game, "P1");
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void LucyMacLeanSharesTokens()
        {
            var game = Start();
            game.Put(0, Real("Lucy MacLean, Positively Armed"));
            var before = game.Player(0).Hand.Count;
            game.Resolve(0, MockDecks.Card("Lunch", "{G}", "Instant", "Create a Food token."), "G");
            Finish(game, "P1", "Yes");
            Assert.That((game.Named(1, "Food").Count, game.Named(0, "Food").Count, game.Player(0).Hand.Count), Is.EqualTo((1, 1, before + 1)));
        }

        [Test]
        public void CovetedFalconGivesAndTakes()
        {
            var game = Start();
            var falcon = game.Put(0, Real("Coveted Falcon"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, falcon.InstanceId, faceIndex: falcon.PlayableFaces.Last()));
            game.ResolveStack();
            var forests = new[] { game.Put(0, TestGame.Forest), game.Put(0, TestGame.Forest) };
            var before = game.Player(0).Hand.Count;
            game.GiveMana(0, "UU");
            game.Use(0, falcon, "disguise cost");
            Finish(game, "P1", "Forest", "No target");
            Assert.That((forests.Count(f => f.ControllerId == 1), game.Player(0).Hand.Count), Is.EqualTo((2, before + 2)));
        }

        [Test]
        public void ElminsterMakesSpellsCheaperByScrying()
        {
            var game = Start();
            var elminster = game.Put(0, Real("Elminster"));
            game.Use(0, elminster, "scry 2");
            Finish(game);
            var spell = game.Put(0, MockDecks.Card("Bang", "{2}{U}", "Sorcery", "You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "U");
            CastIt(game, 0, spell);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Main(0);
            game.PutOnTop(0, Creature("Giant", "{4}", 6, 6));
            game.Use(0, elminster, "Faerie Dragon");
            Finish(game);
            Assert.That(game.Named(0, "Faerie Dragon"), Has.Count.EqualTo(4));
        }

        [Test]
        public void KatsumasaAnimatesArtifacts()
        {
            var game = Start();
            var (master, rock) = (game.Put(0, Real("Katsumasa, the Animator")), game.Put(0, Rock));
            var ship = game.Put(0, MockDecks.Card("Boat", "{2}", "Artifact — Vehicle", "Crew 1", 4, 4));
            foreach (var target in new[] { rock, ship })
            {
                game.GiveMana(0, "UUU");
                game.Use(0, master, "becomes an artifact creature", At(target));
                Finish(game);
            }
            Assert.That((rock.Power, rock.HasKeyword(Keyword.Flying), ship.Power, ship.IsCreature), Is.EqualTo((1, true, 4, true)));
        }

        [Test]
        public void HuntmasterOfTheFellsTurnsAndReturns()
        {
            var game = Start();
            var werewolf = game.Cast(0, TwoFaced("Huntmaster of the Fells"), "RGGG");
            Finish(game);
            Assert.That((game.Named(0, "Wolf").Count, game.Player(0).Life), Is.EqualTo((1, 42)));
            var bear = game.Put(1, TestGame.Bear);
            game.Main(1);
            game.AdvanceTo(TurnStep.Upkeep);
            Finish(game, "P1", "Bear");
            Assert.That((werewolf.Name, game.Player(1).Life, bear.Zone), Is.EqualTo(("Ravager of the Fells", 38, ZoneType.Graveyard)));
        }

        [Test]
        public void IllithidHarvesterTurnsCreaturesFaceDown()
        {
            var game = Start();
            var (giant, bear) = (game.Put(1, Creature("Giant", "{6}", 6, 6)), game.Put(1, TestGame.Bear));
            giant.IsTapped = true;
            var illithid = game.Put(0, TwoFaced("Illithid Harvester"), ZoneType.Hand);
            game.GiveMana(0, "UUUUU");
            game.Submit(new CastSpell(0, illithid.InstanceId));
            Finish(game, "Giant", "Bear");
            Assert.That((giant.IsFaceDown, giant.Power, giant.Effective.HasType("Horror"), bear.IsFaceDown), Is.EqualTo((true, 2, true, false)));
        }

        // ---------------------------------------------------------------- The last ones

        [Test]
        public void DigsiteEngineerBuildsConstructs()
        {
            var game = Start();
            game.Put(0, Real("Digsite Engineer"));
            game.Cast(0, Rock, "CCCCC");
            Finish(game, "Pay", "Yes");
            Assert.That(game.Named(0, "Construct").Single().Power, Is.EqualTo(2));
        }

        [Test]
        public void PollutedCisternCountsCardTypes()
        {
            var game = Start();
            var cistern = game.Put(0, TwoFaced("Polluted Cistern"), ZoneType.Hand);
            game.GiveMana(0, "BB");
            game.Submit(new CastSpell(0, cistern.InstanceId));
            Finish(game);
            foreach (var card in new[] { TestGame.Bear, TestGame.Bear, Rock }) game.PutOnTop(0, card);
            game.Resolve(0, MockDecks.Card("Dump", "{U}", "Sorcery", "Mill three cards."), "U");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((38, 38)));
        }

        [Test]
        public void BindToLifePutsAMilledCreatureOntoTheBattlefield()
        {
            var game = Start();
            var scavenger = game.Put(0, TwoFaced("Vastlands Scavenger"), ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, scavenger.InstanceId));
            Finish(game);
            var giant = game.PutOnTop(0, Creature("Giant", "{6}", 6, 6));
            game.GiveMana(0, "GGGGG");
            CastIt(game, 0, game.State.GetCard(scavenger.PreparedCopyId.Value));
            Finish(game, "Giant");
            Assert.That((giant.Zone, scavenger.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void UnstableExperimentConnives()
        {
            var game = Start();
            EmptyHands(game);
            var bear = game.Put(0, TestGame.Bear);
            for (var i = 0; i < 2; i++) game.PutOnTop(0, Bolt);
            game.Cast(0, Real("Unstable Experiment"), "UU", At(0), At(bear));
            Finish(game);
            Assert.That((Counters(bear), game.Player(0).Hand.Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void CrashingWaveStunsWithWaterbending()
        {
            var game = Start();
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            var spell = game.Put(0, Real("Crashing Wave"), ZoneType.Hand);
            game.GiveMana(0, "UUCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "X = 2", "Bear");
            Assert.That((bears.All(b => b.IsTapped), bears.Sum(b => b.GetCounters("stun"))), Is.EqualTo((true, 3)));
        }

        [Test]
        public void ElixirShufflesNonlandCards()
        {
            var game = Start();
            var elixir = game.Cast(0, Real("Elixir"), "C");
            Finish(game);
            Assert.That(elixir.IsTapped, Is.True);
            game.Main(0);
            var (bear, forest) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, TestGame.Forest, ZoneType.Graveyard));
            game.GiveMana(0, "CCCCC");
            game.Use(0, elixir, "Shuffle all");
            Finish(game);
            Assert.That((bear.Zone, forest.Zone, elixir.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Library, ZoneType.Graveyard, ZoneType.Exile, 41)));
        }

        [Test]
        public void CommandersInsightCountsCasts()
        {
            var game = Start();
            var commander = game.Put(0, Creature("General", "{R}", 2, 2), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, commander.InstanceId));
            Finish(game);
            var spell = game.Put(0, Real("Commander's Insight"), ZoneType.Hand);
            var before = game.Player(0).Hand.Count - 1;
            game.GiveMana(0, "UUUCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "X = 2", "P0");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 3));
        }

        [Test]
        public void GuildSummitTapsGates()
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Gate " + i, "", "Land — Gate", "{T}: Add {C}."));
            var before = game.Player(0).Hand.Count;
            game.Cast(0, Real("Guild Summit"), "UUU");
            Finish(game, "Gate", "2", "Yes");
            Assert.That(game.Player(0).Hand.Count - before, Is.EqualTo(game.Player(0).Battlefield.Count(c => c.Name.StartsWith("Gate") && c.IsTapped)));
            Assert.That(game.Player(0).Hand.Count - before, Is.GreaterThan(0));
        }

        [Test]
        public void KabiraEvangelProtectsAllies()
        {
            var game = Start();
            var evangel = game.Put(0, Real("Kabira Evangel"));
            var ally = game.Cast(0, Creature("Friend", "{W}", 1, 1, "Ally"), "W");
            Finish(game, "Red", "red", "Yes");
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.Pass();
            game.GiveMana(1, "R");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { At(ally) }), "");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { At(evangel) }), "");
        }

        [Test]
        public void BreechesFlipsForTheSecondSpell()
        {
            var game = Start();
            game.Put(0, Real("Breeches, the Blastmaker"));
            game.Put(0, Rock);
            game.Cast(0, Hymn, "W");
            Finish(game);
            game.Cast(0, Hymn, "W");
            Finish(game, "Yes", "P1");
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Named(0, "Rock").Count), Is.EqualTo((49, 40, 0)).Or.EqualTo((46, 39, 0)));
        }

        [Test]
        public void PlasmaCasterShootsABlocker()
        {
            var game = Start();
            var (caster, bear, wall) = (game.Put(0, Real("Plasma Caster")), game.Put(0, TestGame.Bear), game.Put(1, Creature("Wall", "{W}", 0, 1)));
            caster.AttachedToId = bear.InstanceId;
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That(game.Player(0).GetCounters("energy"), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, bear.InstanceId)));
            game.Use(0, caster, "Flip a coin");
            Finish(game, "Wall");
            Assert.That((wall.Zone == ZoneType.Exile || wall.Zone == ZoneType.Graveyard, game.Player(0).GetCounters("energy")), Is.EqualTo((true, 0)));
        }

        [Test]
        public void LluwenPlantsAndFeedsWorms()
        {
            var game = Start();
            var land = game.PutOnTop(0, TestGame.Forest);
            var lluwen = game.Cast(0, Real("Lluwen, Imperfect Naturalist"), "GG");
            Finish(game, "Forest", "Yes");
            Assert.That(game.Player(0).Library[0].Name, Is.EqualTo("Forest"));
            lluwen.SummoningSickness = false;
            var before = game.Player(0).Graveyard.Count(c => c.Name == "Forest");
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.GiveMana(0, "GGGGG");
            game.Use(0, lluwen, "Worm");
            Finish(game, "Forest");
            Assert.That((game.Named(0, "Worm").Count, land.Zone != ZoneType.Battlefield), Is.EqualTo((before + 1, true)));
        }

        [Test]
        public void AngelicAberrationLooksAtBasePower()
        {
            var game = Start();
            var (small, big) = (game.Put(0, Creature("Rat", "{B}", 1, 3)), game.Put(0, Creature("Ox", "{W}", 3, 3)));
            AddCounters(game, small, CounterType.PlusOnePlusOne, 3);
            game.Cast(0, Real("Angelic Aberration"), "WWWWWW");
            Finish(game, "Rat", "1");
            Assert.That((small.Zone, big.Zone, game.Named(0, "Eldrazi Angel").Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void UneshSplitsCards()
        {
            var game = Start();
            var cards = Enumerable.Range(0, 4).Select(i => game.PutOnTop(0, Creature("Secret " + i, "{G}", 1, 1))).ToList();
            game.Cast(0, Real("Unesh, Criosphinx Sovereign"), "UUUUUU");
            Finish(game);
            Assert.That(cards.Count(c => c.Zone == ZoneType.Hand) + cards.Count(c => c.Zone == ZoneType.Graveyard), Is.EqualTo(4));
            var sphinx = game.Put(0, Creature("Riddler", "{2}{U}", 3, 3, "Sphinx"), ZoneType.Hand);
            game.GiveMana(0, "U");
            Assert.That(CanCast(game, 0, sphinx), Is.True);
        }

        [Test]
        public void AuroraAwakenerCountsColors()
        {
            var game = Start();
            game.Put(0, Creature("Ox", "{W}{U}", 1, 1));
            var (third, second, first) = (game.PutOnTop(0, Creature("Third", "{G}", 1, 1)), game.PutOnTop(0, Creature("Second", "{G}", 1, 1)), game.PutOnTop(0, Creature("First", "{G}", 1, 1)));
            var fourth = game.Player(0).Library[3];
            game.Cast(0, Real("Aurora Awakener"), "GGGGGGG");
            Finish(game, "First", "Second", "Third");
            Assert.That((first.Zone, second.Zone, third.Zone, fourth.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Library)));
        }

        [Test]
        public void FreeTheFaeFindsAFaerie()
        {
            var game = Start();
            var (prankster, pixie) = (game.Put(0, TwoFaced("Picklock Prankster"), ZoneType.Hand), game.PutOnTop(0, Creature("Pixie", "{U}", 1, 1, "Faerie")));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.GiveMana(0, "UU");
            game.Submit(new CastSpell(0, prankster.InstanceId, faceIndex: 1));
            Finish(game, "Pixie");
            Assert.That((pixie.Zone, bear.Zone, prankster.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void BristlebudFarmerEatsAndFinds()
        {
            var game = Start();
            var farmer = game.Cast(0, Real("Bristlebud Farmer"), "GGGG");
            Finish(game);
            Assert.That(game.Named(0, "Food"), Has.Count.EqualTo(2));
            game.Main(0);
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.Attack((farmer, At(1)));
            Finish(game, "Yes", "Food", "Bear");
            Assert.That((game.Named(0, "Food").Count, bear.Zone), Is.EqualTo((1, ZoneType.Hand)));
        }

        [Test]
        public void YuanTiMalisonSneaksAlone()
        {
            var game = Start();
            var (snake, wall) = (game.Put(0, Real("Yuan-Ti Malison")), game.Put(1, Creature("Wall", "{W}", 0, 9)));
            game.Attack((snake, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(LegalActionGenerator.GetPossibleBlocks(game.State, 1).Any(b => b.BlockerId == wall.InstanceId), Is.False);
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.Player(0).CommandZone.Count(Dungeons.IsDungeon), Is.EqualTo(1));
        }

        [Test]
        public void ForgingTheTyriteSwordFindsEquipment()
        {
            var game = Start();
            var saga = game.Cast(0, Real("Forging the Tyrite Sword"), "RRW");
            Finish(game);
            var sword = game.PutOnTop(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}"));
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Chapter, "U", At(saga));
                Finish(game, "Sword", "Yes");
            }
            Assert.That((game.Named(0, "Treasure").Count, sword.Zone, saga.Zone), Is.EqualTo((2, ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void PrintlifterOozeCountsTheOthers()
        {
            var game = Start();
            var ooze = game.Put(0, Real("Printlifter Ooze"), ZoneType.Hand);
            game.Put(0, TestGame.Bear);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, ooze.InstanceId, faceIndex: ooze.PlayableFaces.Last()));
            game.ResolveStack();
            game.GiveMana(0, "GGGG");
            game.Use(0, ooze, "disguise cost");
            Finish(game);
            Assert.That(game.Named(0, "Ooze").Single(c => c.IsToken).Power, Is.EqualTo(2));
        }

        [Test]
        public void BeardedAxeCountsEachPermanentOnce()
        {
            var game = Start();
            var axe = game.Put(0, Real("Bearded Axe"));
            var dwarf = game.Put(0, Creature("Miner", "{R}", 1, 1, "Dwarf"));
            axe.AttachedToId = dwarf.InstanceId;
            game.Put(0, MockDecks.Card("Cart", "{2}", "Artifact — Vehicle", "Crew 1", 2, 2));
            Assert.That(dwarf.Power, Is.EqualTo(4));
        }

        [Test]
        public void TheCloneSagaCopiesAndNames()
        {
            var game = Start();
            var saga = game.Put(0, Real("The Clone Saga"));
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game);
            game.Cast(0, MockDecks.Card("Hero", "{W}", "Legendary Creature — Human", "", 2, 2), "W");
            Finish(game);
            Assert.That((game.Named(0, "Hero").Count, game.Named(0, "Hero").Count(c => c.Effective.HasType("Legendary"))), Is.EqualTo((2, 1)));
            foreach (var hero in game.Named(0, "Hero")) hero.SummoningSickness = false;
            game.Resolve(0, Chapter, "U", At(saga));
            Finish(game, "Hero");
            var before = game.Player(0).Hand.Count;
            var both = game.Named(0, "Hero");
            game.Attack((both[0], At(1)), (both[1], At(2)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 2));
        }

        [Test]
        public void MythUnboundHelpsTheCommander()
        {
            var game = Start();
            game.Put(0, Real("Myth Unbound"));
            var commander = game.Put(0, Creature("General", "{3}{R}", 2, 2), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "RRRR");
            game.Submit(new CastSpell(0, commander.InstanceId));
            Finish(game);
            var before = game.Player(0).Hand.Count;
            game.Resolve(0, Murder, "B", At(commander));
            Finish(game, "ommand", "Yes");
            Assert.That((commander.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Command, before + 1)));
            game.GiveMana(0, "RRRRR");
            Assert.That(CanCast(game, 0, commander), Is.True, "Two more for the second time, and one less for the first.");
        }

        [Test]
        public void HildibrandReturnsAsAnAdventure()
        {
            var game = Start();
            var hildibrand = game.Put(0, TwoFaced("Hildibrand Manderville"));
            game.Resolve(0, Murder, "B", At(hildibrand));
            Finish(game, "Yes");
            game.GiveMana(0, "BBB");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == hildibrand.InstanceId));
            Finish(game);
            Assert.That((hildibrand.Zone, game.Named(0, "Zombie").Single().Power), Is.EqualTo((ZoneType.Exile, 2)));
            game.GiveMana(0, "WW");
            game.Submit(new CastSpell(0, hildibrand.InstanceId));
            Finish(game);
            Assert.That((hildibrand.Zone, game.Named(0, "Zombie").Single().Power), Is.EqualTo((ZoneType.Battlefield, 3)));
        }

        [Test]
        public void DracoIsCheaperWithBasicLandTypes()
        {
            var game = Start();
            var draco = game.Put(0, Real("Draco"), ZoneType.Hand);
            game.GiveMana(0, new string('C', 14));
            Assert.That(CanCast(game, 0, draco), Is.False);
            game.Put(0, TestGame.Forest);
            Assert.That(CanCast(game, 0, draco), Is.True);
        }

        [Test]
        public void ExperimentalLabManifestsDread()
        {
            var game = Start();
            var lab = game.Put(0, TwoFaced("Experimental Lab"), ZoneType.Hand);
            game.PutOnTop(0, TestGame.Bear);
            game.GiveMana(0, "GGGG");
            game.Submit(new CastSpell(0, lab.InstanceId));
            Finish(game, "Bear");
            var hidden = game.Player(0).Battlefield.Single(c => c.IsFaceDown);
            Assert.That((hidden.Power, hidden.HasKeyword(Keyword.Trample)), Is.EqualTo((4, true)));
            game.GiveMana(0, "GGG");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == lab.InstanceId));
            Finish(game);
            hidden.SummoningSickness = false;
            game.Attack((hidden, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "face up");
            Assert.That((hidden.IsFaceDown, hidden.Name), Is.EqualTo((false, "Bear")));
        }

        [Test]
        public void CaptainAmericaLeadsHeroes()
        {
            var game = Start();
            var captain = game.Put(0, Real("Captain America, Team Leader"));
            var hero = game.Cast(0, Creature("Wasp", "{U}", 1, 1, "Hero"), "U");
            Finish(game);
            Assert.That((Counters(captain), Counters(hero), hero.HasKeyword(Keyword.Haste), hero.HasKeyword(Keyword.Vigilance)), Is.EqualTo((1, 1, true, true)));
        }

        [Test]
        public void SoulTetherMakesAHeartwood()
        {
            var game = Start();
            var elf = game.Put(0, TwoFaced("Heartwood Crafter"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, elf.InstanceId));
            Finish(game);
            game.GiveMana(0, "RRR");
            CastIt(game, 0, game.State.GetCard(elf.PreparedCopyId.Value));
            Finish(game);
            Assert.That(game.Named(0, "Heartwood").Single().Effective.ManaOptions.Count, Is.EqualTo(2));
        }

        [Test]
        public void TitheFindsASecondPlains()
        {
            foreach (var isBehind in new[] { true, false })
            {
                var game = Start();
                if (isBehind) game.Put(1, TestGame.Forest);
                for (var i = 0; i < 3; i++) game.PutOnTop(0, MockDecks.Card("Plains", "", "Basic Land — Plains", ""));
                game.Cast(0, Real("Tithe"), "W", At(1));
                Finish(game, "Plains", "Yes");
                Assert.That(game.Player(0).Hand.Count(c => c.Name == "Plains"), Is.EqualTo(isBehind ? 2 : 1));
            }
        }

        [Test]
        public void CracklingSpellslingerBringsAStorm()
        {
            var game = Start();
            game.Cast(0, Real("Crackling Spellslinger"), "RRRRR");
            Finish(game);
            game.Cast(0, Bolt, "R", At(1));
            Finish(game, "Keep", "No");
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
        }

        [Test]
        public void MissyMakesCybermenOfTheDead()
        {
            var game = Start();
            game.Put(0, Real("Missy"));
            var (giant, machine) = (game.Put(1, Creature("Giant", "{6}", 6, 6)), game.Put(1, MockDecks.Card("Strider", "{3}", "Artifact Creature — Robot", "", 3, 3)));
            foreach (var victim in new[] { giant, machine })
            {
                game.Resolve(0, Murder, "B", At(victim));
                Finish(game);
            }
            Assert.That((giant.ControllerId, giant.IsFaceDown, giant.IsTapped, giant.Power, machine.Zone), Is.EqualTo((0, true, true, 2, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.EndStep);
            var before = game.Player(0).Hand.Count;
            Finish(game, "damage");
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).Hand.Count), Is.EqualTo((39, 39, before)));
        }

        [Test]
        public void UrborgAndHammerheimTakeWalksAway()
        {
            var game = Start();
            var (urborg, hammerheim) = (game.Put(0, Real("Urborg")), game.Put(0, Real("Hammerheim")));
            var walker = game.Put(1, MockDecks.Card("Bog Wraith", "{B}", "Creature — Wraith", "First strike, swampwalk, forestwalk", 3, 3));
            game.Use(0, urborg, "loses", At(walker));
            Finish(game, "irst strike");
            Assert.That((walker.HasKeyword(Keyword.FirstStrike), walker.HasKeyword("Swampwalk")), Is.EqualTo((false, true)));
            game.Use(0, hammerheim, "loses all landwalk", At(walker));
            Finish(game);
            Assert.That((walker.HasKeyword("Swampwalk"), walker.HasKeyword("Forestwalk")), Is.EqualTo((false, false)));
        }

        [Test]
        public void ThwartTheGraveReturnsBoth()
        {
            var game = Start();
            var (giant, wizard, other) = (game.Put(0, Creature("Giant", "{6}", 6, 6), ZoneType.Graveyard), game.Put(0, Creature("Adept", "{U}", 1, 1, "Wizard"), ZoneType.Graveyard), game.Put(0, TestGame.Bear, ZoneType.Graveyard));
            var spell = MockDecks.Card("Thwart the Grave", "{B}", "Sorcery",
                "Return target creature card and up to one target Cleric, Rogue, Warrior, or Wizard creature card from your graveyard to the battlefield.");
            game.Cast(0, spell, "B", At(giant), At(wizard));
            Finish(game);
            Assert.That((giant.Zone, wizard.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void PartTheWaterveilAlsoWakesALand()
        {
            var game = Start();
            var (forest, other) = (game.Put(0, TestGame.Forest), game.Put(0, TestGame.Forest));
            var card = game.Put(0, Real("Part the Waterveil"), ZoneType.Hand);
            game.GiveMana(0, "UUUCCCCCC");
            game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { At(forest) }));
            Finish(game);
            Assert.That(((forest.Power, forest.Toughness), forest.Effective.HasType("Creature"), forest.Effective.HasType("Land"), other.Effective.HasType("Creature")), Is.EqualTo(((6, 6), true, true, false)));
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((game.State.TurnNumber, forest.Effective.HasType("Creature")), Is.EqualTo((2, true)));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Often played cards with a wording of their own, with their official text.</summary>
    public sealed class PopularCardTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardInstance[] Fill(TestGame game, int player, ZoneType zone, params CardDefinition[] cards) => cards.Select(c => game.Put(player, c, zone)).ToArray();
        private static CardDefinition Land(char color) => MockDecks.BasicLand(color);
        private static GameTarget At(int player) => GameTarget.Player(player);

        // ---------------------------------------------------------------- Libraries

        [Test]
        public void DemonicConsultationExilesUntilTheNamedCard()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Library);
            for (var i = 0; i < 10; i++) game.PutOnTop(0, Land('U'));
            game.Resolve(0, Real("Demonic Consultation"), "B");
            game.Say("Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand).Or.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(0).Exile.Count(c => c.Name == "Island"), Is.EqualTo(10));
        }

        [Test]
        public void DemonicConsultationForACardThatIsNotThereExilesTheLibrary()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Demonic Consultation"), "B");
            game.Say("not in your deck");
            Assert.That(game.Player(0).Library, Is.Empty);
            Assert.That(game.Player(0).HasLost, Is.False);
        }

        [Test]
        public void TaintedPactGoesOnUntilTheSameNameComesTwice()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { Land('U'), Land('B'), Land('U') }) game.PutOnTop(0, card);
            game.Resolve(0, Real("Tainted Pact"), "BB");
            game.Say("Go on", "Go on");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Exile.Select(c => c.Name), Is.EquivalentTo(new[] { "Island", "Swamp", "Island" }));
        }

        [Test]
        public void TaintedPactCanStopWithACard()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { Land('U'), Land('B') }) game.PutOnTop(0, card);
            game.Resolve(0, Real("Tainted Pact"), "BB");
            game.Say("Go on", "Put it");
            Assert.That(game.Player(0).Hand.Any(c => c.Name == "Island"), Is.True);
            Assert.That(game.Player(0).Exile.Select(c => c.Name), Is.EquivalentTo(new[] { "Swamp" }));
        }

        [Test]
        public void GenesisWavePutsPermanentsOntoTheBattlefield()
        {
            var game = new TestGame().Main();
            var big = game.PutOnTop(0, MockDecks.Creature("Giant", "{6}{G}", "Giant", 7, 7));
            var bear = game.PutOnTop(0, TestGame.Bear);
            var wave = game.Put(0, Real("Genesis Wave"), ZoneType.Hand);
            game.GiveMana(0, "GGGCCC");
            game.Submit(new CastSpell(0, wave.InstanceId, x: 3));
            game.PassAround();
            game.Say("Bear", "Forest");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(big.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Named(0, "Forest"), Has.Exactly(1).Items);
        }

        [Test]
        public void ScrollRackExchangesCardsAndLetsYouOrderThem()
        {
            var game = new TestGame().Main();
            var rack = game.Put(0, Real("Scroll Rack"));
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            Fill(game, 0, ZoneType.Hand, Land('U'), Land('B'));
            foreach (var card in new[] { Land('W'), TestGame.Bear }) game.PutOnTop(0, card);
            game.GiveMana(0, "C");
            game.Use(0, rack, "Exile any number");
            game.ResolveStack();
            game.Say("Island", "Swamp");
            game.Say("Swamp");
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EquivalentTo(new[] { "Bear", "Plains" }));
            Assert.That(game.Player(0).Library.Take(2).Select(c => c.Name), Is.EqualTo(new[] { "Swamp", "Island" }));
        }

        [Test]
        public void GiftsUngivenLetsTheOpponentChoose()
        {
            var game = new TestGame().Main();
            Fill(game, 0, ZoneType.Library, Land('U'), Land('B'), Land('W'), TestGame.Bear);
            game.Resolve(0, Real("Gifts Ungiven"), "UCCC", At(1));
            game.Say("Island", "Swamp", "Plains", "Bear");
            game.Choose(ChoiceType.Card, "Bear", 1);
            game.Choose(ChoiceType.Card, "Island", 1);
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Does.Contain("Swamp").And.Contain("Plains").And.Not.Contain("Bear"));
            Assert.That(game.Player(0).Graveyard.Select(c => c.Name), Does.Contain("Bear").And.Contain("Island"));
        }

        [Test]
        public void TemptWithDiscoveryGivesOneMoreLandForEachTaker()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Tempt with Discovery"), "GCCC");
            game.Say("Forest");
            game.Choose(ChoiceType.YesOrNo, "Search", 1);
            game.Choose(ChoiceType.YesOrNo, "Don't", 2);
            game.Choose(ChoiceType.YesOrNo, "Don't", 3);
            game.Choose(ChoiceType.Card, "Forest", 1);
            game.Choose(ChoiceType.Card, "Forest", 0);
            Assert.That(game.Named(0, "Forest").Count, Is.EqualTo(2));
            Assert.That(game.Named(1, "Forest").Count, Is.EqualTo(1));
        }

        [Test]
        public void VillainousWealthCastsCardsOfTheOpponent()
        {
            var game = new TestGame().Main();
            var bear = game.PutOnTop(1, TestGame.Bear);
            var wealth = game.Put(0, Real("Villainous Wealth"), ZoneType.Hand);
            game.GiveMana(0, "BGUCC");
            game.Submit(new CastSpell(0, wealth.InstanceId, x: 2, targets: new[] { At(1) }));
            game.PassAround();
            game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(bear.ControllerId, Is.EqualTo(0));
            Assert.That(game.Player(1).Exile.Count, Is.EqualTo(1));
        }

        [Test]
        public void ProteanHulkFindsCreaturesUpToSix()
        {
            var game = new TestGame().Main();
            var hulk = game.Put(0, Real("Protean Hulk"));
            Fill(game, 0, ZoneType.Library, MockDecks.Creature("Four", "{4}", "Bear", 4, 4), TestGame.Bear, MockDecks.Creature("Three", "{3}", "Bear", 3, 3));
            RulesText.Effects(game).Destroy(new[] { hulk.InstanceId });
            game.Resolve(0, TestCards.Instant("You gain 1 life.", "{W}"), "W");
            game.ResolveStack();
            game.Say("Four");
            Assert.That(game.Options, Has.None.Contains("Three"));
            game.Say("Bear");
            Assert.That(game.Named(0, "Four").Concat(game.Named(0, "Bear")).Count(), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Graveyards

        [Test]
        public void MuldrothaPlaysOneCardOfEachTypeInYourTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Muldrotha, the Gravetide"));
            var cards = Fill(game, 0, ZoneType.Graveyard, TestGame.Bear, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5), MockDecks.Card("Rock", "{1}", "Artifact", ""), Land('U'));
            foreach (var card in new[] { cards[0], cards[2] })
            {
                game.GiveMana(0, "GG");
                game.Submit(new CastSpell(0, card.InstanceId));
                game.PassAround();
                Assert.That(card.Zone, Is.EqualTo(ZoneType.Battlefield), card.Name);
            }
            game.GiveMana(0, "GG");
            game.AssertRejected(new CastSpell(0, cards[1].InstanceId), "");
            game.Submit(new PlayLand(0, cards[3].InstanceId));
            Assert.That(cards[3].Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Main(1);
            Assert.That(game.State.FindRules(RuleType.PlayFromZone, game.Player(0)), Is.Empty);
        }

        [Test]
        public void BreachTheMultiverseTakesOneFromEachGraveyard()
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5), ZoneType.Graveyard);
            var own = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Breach the Multiverse"), "BBCCCCC");
            game.ResolveStack();
            Assert.That(theirs.ControllerId, Is.EqualTo(0));
            Assert.That(own.Effective.HasType("Phyrexian") && theirs.Effective.HasType("Phyrexian"), Is.True);
            Assert.That(game.Player(2).Graveyard.Count, Is.EqualTo(10));
        }

        [Test]
        public void MerenLooksAtExperience()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Meren of Clan Nel Toth"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void EerieUltimatumTakesEachNameOnce()
        {
            var game = new TestGame().Main();
            Fill(game, 0, ZoneType.Graveyard, TestGame.Bear, TestGame.Bear, Land('U'));
            game.Resolve(0, Real("Eerie Ultimatum"), "WWBBBGG");
            game.Say("Bear", "Island");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
            Assert.That(game.Named(0, "Island").Count, Is.EqualTo(1));
        }

        [Test]
        public void ScrapTrawlerReturnsSomethingCheaper()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Scrap Trawler"));
            var rock = game.Put(0, MockDecks.Card("Rock", "{2}", "Artifact", ""));
            var (cheap, same) = (game.Put(0, MockDecks.Card("Pebble", "{1}", "Artifact", ""), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Stone", "{2}", "Artifact", ""), ZoneType.Graveyard));
            game.Resolve(0, RulesText.Instant("Destroy target artifact."), "G", TestGame.On(rock));
            if (game.State.PendingChoice != null)
            {
                Assert.That(game.Options, Has.None.Contains("Stone"));
                game.Say("Pebble");
            }
            game.ResolveStack();
            Assert.That(cheap.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(same.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Fighting

        [Test]
        public void RamThroughSendsTheRestToThePlayer()
        {
            var game = new TestGame().Main();
            var (own, theirs) = (game.Put(0, RulesText.Creature(5, 5, "Trample")), game.Put(1, TestGame.Bear));
            game.Resolve(0, Real("Ram Through"), "GC", TestGame.On(own), TestGame.On(theirs));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void VigorTurnsDamageIntoCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vigor"));
            var bear = game.Put(0, TestGame.Bear);
            game.Fight(bear, At(1), game.Put(1, RulesText.Creature(4, 4)));
            game.PassAround();
            Assert.That(RulesText.Stats(bear), Is.EqualTo((6, 6)));
            Assert.That(bear.DamageMarked, Is.Zero);
        }

        [Test]
        public void MindskinnerMillsInsteadOfDamage()
        {
            var game = new TestGame().Main();
            var skinner = game.Put(0, Real("The Mindskinner"));
            game.Fight(skinner, At(1));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Graveyard.Count), Is.EqualTo(new[] { 0, 10, 10, 10 }));
        }

        [Test]
        public void InkshieldMakesTokens()
        {
            var game = new TestGame().Main(1);
            var attacker = game.Put(1, RulesText.Creature(3, 3));
            game.Fight(attacker, At(0));
            var spell = game.Put(0, Real("Inkshield"), ZoneType.Hand);
            game.GiveMana(0, "WBCCC");
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.ResolveStack();
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Assert.That(game.Named(0, "Inkling").Count, Is.EqualTo(3));
        }

        [Test]
        public void DeflectingPalmPreventsOnlyOnce()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, RulesText.Creature(3, 3, "{0}: ~ deals 3 damage to any target.".Replace("~", "This creature")));
            game.Resolve(0, Real("Deflecting Palm"), "RW");
            for (var i = 0; i < 2; i++)
            {
                game.Pass();
                game.Use(1, giant, "3 damage", At(0));
                game.ResolveStack();
                while (game.State.DecisionPlayerId != 0) game.Pass();
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void KedissSpreadsTheDamageOfACommander()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kediss, Emberclaw Familiar"));
            var commander = game.Put(0, RulesText.Creature(4, 4), isCommander: true);
            game.Fight(commander, At(1));
            game.PassAround();
            game.ResolveStack();
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 40, 36, 36, 36 }));
        }

        [Test]
        public void CombatCelebrantGivesASecondCombat()
        {
            var game = new TestGame().Main();
            var (celebrant, bear) = (game.Put(0, Real("Combat Celebrant")), game.Put(0, TestGame.Bear));
            game.Attack((celebrant, At(1)), (bear, At(1)));
            game.ResolveStack("Yes");
            Assert.That(bear.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.Main(1);
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(celebrant.IsTapped, Is.True);
        }

        [Test]
        public void MyrBattlesphereDealsDamageForTappedMyr()
        {
            var game = new TestGame().Main();
            var sphere = game.Put(0, Real("Myr Battlesphere"));
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Myr", "{1}", "Artifact — Myr", ""));
            game.Attack((sphere, At(1)));
            game.ResolveStack("Myr", "Myr");
            Assert.That(sphere.Power, Is.EqualTo(6));
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void SteelHellkiteDestroysWhatTheHitPlayerControls()
        {
            var game = new TestGame().Main();
            var hellkite = game.Put(0, Real("Steel Hellkite"));
            var (hit, other) = (game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            game.Attack((hellkite, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "CC");
            var index = hellkite.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Destroy each"));
            game.Submit(new ActivateAbility(0, hellkite.InstanceId, index, x: 2));
            game.ResolveStack();
            Assert.That(hit.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void PhyrexianObliteratorPunishesTheSource()
        {
            var game = new TestGame().Main();
            var obliterator = game.Put(1, Real("Phyrexian Obliterator"));
            Fill(game, 0, ZoneType.Battlefield, TestGame.Forest, TestGame.Forest, TestGame.Forest);
            game.Resolve(0, RulesText.Instant("This spell deals 2 damage to target creature."), "G", TestGame.On(obliterator));
            game.ResolveStack();
            game.Say("Forest", "Forest");
            Assert.That(game.Named(0, "Forest").Count, Is.EqualTo(1));
        }

        [Test]
        public void SettleTheWreckageExilesAttackersForLands()
        {
            var game = new TestGame().Main(1);
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.Attack(bears.Select(b => (b, At(0))).ToArray());
            var spell = game.Put(0, Real("Settle the Wreckage"), ZoneType.Hand);
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "WWCC");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(1) }));
            game.ResolveStack();
            game.Choose(ChoiceType.YesOrNo, "Search", 1);
            game.Say("Forest", "Forest");
            Assert.That(bears.All(b => b.Zone == ZoneType.Exile), Is.True);
            Assert.That(game.Named(1, "Forest").Count(c => c.IsTapped), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- What opponents choose

        [Test]
        public void BraidsAsksEachOpponent()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Braids, Arisen Nightmare"));
            game.Put(0, TestGame.Bear);
            var theirs = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            var hand = game.Player(0).Hand.Count;
            game.Choose(ChoiceType.Card, "Bear", 0);
            game.Choose(ChoiceType.Card, "Bear", 1);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void CharismaticConquerorLetsThemTapOrGivesAVampire()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Charismatic Conqueror"));
            var first = game.Resolve(1, TestGame.Bear, "GG");
            game.ResolveStack();
            game.Choose(ChoiceType.YesOrNo, "Tap", 1);
            Assert.That(first.IsTapped, Is.True);
            game.Resolve(1, TestGame.Bear, "GG");
            game.ResolveStack();
            game.Choose(ChoiceType.YesOrNo, "Leave", 1);
            Assert.That(game.Named(0, "Vampire").Count, Is.EqualTo(1));
        }

        [Test]
        public void SlaughterTheStrongKeepsPowerFour()
        {
            var game = new TestGame(2).Main();
            var giant = game.Put(1, RulesText.Creature(5, 5));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(1, TestGame.Bear)).ToList();
            game.Resolve(0, Real("Slaughter the Strong"), "WWC");
            game.Choose(ChoiceType.Card, "Bear", 1);
            game.Choose(ChoiceType.Card, "Bear", 1);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(bears.Count(b => b.Zone == ZoneType.Battlefield), Is.EqualTo(2));
        }

        [Test]
        public void DruidOfPurificationAsksEverybody()
        {
            var game = new TestGame(3).Main();
            var (rock, stone) = (game.Put(1, MockDecks.Card("Rock", "{1}", "Artifact", "")), game.Put(2, MockDecks.Card("Stone", "{1}", "Artifact", "")));
            game.Resolve(0, Real("Druid of Purification"), "GCCC");
            game.ResolveStack();
            game.Choose(ChoiceType.Card, "Rock", 0);
            game.Choose(ChoiceType.Card, "nothing", 1);
            game.Choose(ChoiceType.Card, "Rock", 2);
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(stone.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Mana and costs

        [Test]
        public void KrrikPaysBlackManaWithLife()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("K'rrik, Son of Yawgmoth"));
            var spell = game.Put(0, TestCards.Sorcery("You gain 1 life.", "{1}{B}{B}"), ZoneType.Hand);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, spell.InstanceId, phyrexianPaidWithLife: 2));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void LionsEyeDiamondGivesManaAtOnce()
        {
            var game = new TestGame().Main();
            var diamond = game.Put(0, Real("Lion's Eye Diamond"));
            game.Use(0, diamond, "Add three");
            game.Say("{U}");
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.Player(0).Hand, Is.Empty);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            Assert.That(diamond.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void IncubationDruidMakesMoreWithACounter()
        {
            var game = new TestGame().Main();
            var druid = game.Put(0, Real("Incubation Druid"));
            game.Put(0, TestGame.Forest);
            RulesText.Effects(game).AddCounters(druid.InstanceId, CounterType.PlusOnePlusOne, 1);
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == druid.InstanceId);
            game.Submit(action);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void TerrorOfThePeaksCostsLifeToTarget()
        {
            var game = new TestGame().Main();
            var terror = game.Put(1, Real("Terror of the Peaks"));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, RulesText.Instant("Target creature gets +1/+1 until end of turn."), "G", TestGame.On(bear));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Resolve(0, RulesText.Instant("Target creature gets +1/+1 until end of turn."), "G", TestGame.On(terror));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
            game.Pass();
            game.Resolve(1, RulesText.Instant("Target creature gets +1/+1 until end of turn."), "G", TestGame.On(terror));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void NotionThiefTakesDrawsExceptTheFirstInTheDrawStep()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Notion Thief"));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, RulesText.Instant("Target player draws two cards."), "G", At(1));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 2));
            var theirs = game.Player(1).Hand.Count;
            game.Main(1);
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(theirs + 1));
        }

        [Test]
        public void RooftopStormMakesZombiesFree()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rooftop Storm"));
            var zombie = game.Put(0, MockDecks.Creature("Ghoul", "{4}{B}", "Zombie", 4, 4), ZoneType.Hand);
            var free = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == zombie.InstanceId).ToList();
            Assert.That(free, Is.Not.Empty);
            game.Submit(free[0]);
            game.ResolveStack();
            Assert.That(zombie.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Permanents

        [Test]
        public void KodamaDoesNotAnswerItself()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kodama of the East Tree"));
            Fill(game, 0, ZoneType.Hand, MockDecks.Creature("Cub", "{1}", "Bear", 1, 1), MockDecks.Creature("Kitten", "{1}", "Cat", 1, 1));
            game.Resolve(0, TestGame.Bear, "GG");
            game.ResolveStack();
            game.Say("Cub");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.Named(0, "Cub").Count, Is.EqualTo(1));
            Assert.That(game.Named(0, "Kitten"), Is.Empty);
        }

        [Test]
        public void SkyclaveApparitionGivesAnIllusionToTheOwner()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            var apparition = game.Resolve(0, Real("Skyclave Apparition"), "WWC");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, RulesText.Instant("Destroy target creature."), "G", TestGame.On(apparition));
            game.ResolveStack();
            Assert.That(RulesText.Stats(game.Named(1, "Illusion").Single()), Is.EqualTo((2, 2)));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void MikaeusBringsNonHumansBack()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mikaeus, the Unhallowed"));
            var bear = game.Put(0, TestGame.Bear);
            Assert.That(RulesText.Stats(bear), Is.EqualTo((3, 3)));
            game.Resolve(0, RulesText.Instant("Destroy target creature."), "G", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(RulesText.Stats(game.Named(0, "Bear").Single()), Is.EqualTo((4, 4)));
        }

        [Test]
        public void HellkiteCourserLendsTheCommander()
        {
            var game = new TestGame().Main();
            var commander = game.Put(0, MockDecks.Creature("Boss", "{7}", "Dragon", 7, 7), ZoneType.Command, isCommander: true);
            game.Resolve(0, Real("Hellkite Courser"), "RRCCCC");
            game.ResolveStack();
            game.Say("Boss");
            Assert.That(commander.HasKeyword(Keyword.Haste) && commander.Zone == ZoneType.Battlefield, Is.True);
            game.Main(1);
            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Command));
        }

        [Test]
        public void PheliaGetsACounterForYourOwnCard()
        {
            var game = new TestGame().Main();
            var phelia = game.Put(0, Real("Phelia, Exuberant Shepherd"));
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((phelia, At(1)));
            game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(phelia.Power, Is.EqualTo(3));
        }

        [Test]
        public void UginTheIneffableGivesTheCardWhenTheSpiritLeaves()
        {
            var game = new TestGame().Main();
            var ugin = game.Put(0, Real("Ugin, the Ineffable"));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.Use(0, ugin, "Exile the top card");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, RulesText.Instant("Destroy target creature."), "G", TestGame.On(game.Named(0, "Spirit").Single()));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void ChainOfVaporCanBeCopiedByItsVictim()
        {
            var game = new TestGame().Main();
            var (theirs, own) = (game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Put(1, TestGame.Forest);
            game.Resolve(0, Real("Chain of Vapor"), "U", TestGame.On(theirs));
            game.Choose(ChoiceType.Card, "Forest", 1);
            game.Say("Bear (P0)");
            game.ResolveStack();
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(own.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void EzurisPredationFightsEachCreature()
        {
            var game = new TestGame().Main();
            var theirs = new[] { game.Put(1, TestGame.Bear), game.Put(2, RulesText.Creature(6, 6)) };
            game.Resolve(0, Real("Ezuri's Predation"), "GGGCCCCC");
            Assert.That(theirs[0].Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(theirs[1].DamageMarked, Is.EqualTo(4));
            Assert.That(game.Named(0, "Phyrexian Beast").Count, Is.EqualTo(1));
        }

        [Test]
        public void ThousandYearStormCountsEarlierSpells()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thousand-Year Storm"));
            var card = RulesText.Instant("You gain 1 life.");
            foreach (var expected in new[] { 41, 43, 46 })
            {
                game.Resolve(0, card, "G");
                game.ResolveStack();
                Assert.That(game.Player(0).Life, Is.EqualTo(expected));
            }
        }

        [Test]
        public void SiegesDoOnlyWhatWasChosen()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Mirrodin Besieged"), "UCC");
            game.Say("Mirran");
            game.Resolve(0, MockDecks.Card("Rock", "{1}", "Artifact", ""), "C");
            game.ResolveStack();
            Assert.That(game.Named(0, "Myr").Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack, Is.Empty);
        }

        // ---------------------------------------------------------------- More of them

        [Test]
        public void DarkDepthsBecomesMaritLage()
        {
            var game = new TestGame().Main();
            var depths = game.Put(0, Real("Dark Depths"), ZoneType.Hand);
            game.Submit(new PlayLand(0, depths.InstanceId));
            Assert.That(depths.GetCounters("ice"), Is.EqualTo(10));
            RulesText.Effects(game).AddCounters(depths.InstanceId, "ice", -10);
            game.Resolve(0, RulesText.Instant("You gain 1 life."), "G");
            game.ResolveStack();
            Assert.That(depths.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(RulesText.Stats(game.Named(0, "Marit Lage").Single()), Is.EqualTo((20, 20)));
        }

        [Test]
        public void SwordOfHearthAndHomeFindsALand()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var sword = game.Put(0, Real("Sword of Hearth and Home"));
            RulesText.Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            game.Fight(bear, At(1));
            game.PassAround();
            game.Say("No target");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say("Forest");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            Assert.That(game.Named(0, "Forest").Count, Is.EqualTo(1));
        }

        [TestCase("Let them draw", 1, 0)]
        [TestCase("Let them mill", 0, 2)]
        public void PalantirAsksTheOpponent(string answer, int drawn, int lost)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Palantír of Orthanc"));
            for (var i = 0; i < 3; i++) game.PutOnTop(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.Say("P1");
            game.PassAround();
            var hand = game.Player(0).Hand.Count;
            foreach (var card in game.Player(0).Library.Take(2).ToList()) game.Say("Leave it");
            while (game.State.PendingChoice != null && game.State.PendingChoice.PlayerId == 0) game.Choose(0);
            game.Choose(ChoiceType.YesOrNo, answer, 1);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(drawn));
            Assert.That(40 - game.Player(1).Life, Is.EqualTo(lost));
        }

        [Test]
        public void PraetorsGraspLetsYouPlayTheirCard()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear, ZoneType.Library);
            game.Resolve(0, Real("Praetor's Grasp"), "BBC", At(1));
            game.Say("Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(bear.IsHidden, Is.True);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That(bear.ControllerId, Is.EqualTo(0));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void CarpetOfFlowersGivesManaOncePerTurn()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Carpet of Flowers"));
            for (var i = 0; i < 2; i++) game.Put(1, Land('U'));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Say("P1");
            game.ResolveStack();
            game.Say("Add mana", "{G}");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void ViviMakesManaOnceInYourTurn()
        {
            var game = new TestGame().Main();
            var vivi = game.Put(0, Real("Vivi Ornitier"));
            RulesText.Effects(game).AddCounters(vivi.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Use(0, vivi, "Add X mana");
            for (var i = vivi.Power; i > 0 && game.State.PendingChoice != null; i--) game.Say("{U}");
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AssertRejected(new ActivateAbility(0, vivi.InstanceId), "once each turn");
        }

        [Test]
        public void ProsperMakesTreasureForCardsFromExile()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Prosper, Tome-Bound"));
            game.PutOnTop(0, TestGame.Forest);
            game.Resolve(0, RulesText.Instant("Exile the top card of your library. You may play it this turn."), "G");
            game.ResolveStack();
            var land = game.Player(0).Exile.Last();
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void WellOfLostDreamsAsksForUpToTheLifeGained()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Well of Lost Dreams"));
            game.Resolve(0, RulesText.Instant("You gain 3 life."), "G");
            game.GiveMana(0, "GGGG");
            game.ResolveStack();
            Assert.That(game.Options.Count, Is.EqualTo(4));
            var hand = game.Player(0).Hand.Count;
            game.Say("Pay {2}", "Pay");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 2));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
        }

        [Test]
        public void KutzilCountsOnlyCreaturesAboveTheirBasePower()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kutzil, Malamet Exemplar"));
            var (plain, big) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            RulesText.Effects(game).AddCounters(big.InstanceId, CounterType.PlusOnePlusOne, 1);
            var hand = game.Player(0).Hand.Count;
            game.Attack((plain, At(1)), (big, At(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void ReturnTheFavorCopiesAnAbility()
        {
            var game = new TestGame().Main();
            var source = game.Put(0, RulesText.Permanent("Artifact", "{0}: You gain 2 life."));
            game.Use(0, source, "gain 2");
            var spell = game.Put(0, Real("Return the Favor"), ZoneType.Hand);
            game.GiveMana(0, "RRC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0 }, targets: new[] { GameTarget.Ability(game.State.Stack.Last().Id) }));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [Test]
        public void TibaltsTrickeryGivesAnotherSpell()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 5; i++) game.PutOnTop(1, TestGame.Bear);
            game.PassAround();
            game.Main(1);
            var spell = game.Cast(1, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5), "G");
            game.Pass();
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Resolve(0, Real("Tibalt's Trickery"), "RC", TestGame.On(spell));
            game.Choose(ChoiceType.Card, "Bear", 1);
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Named(1, "Bear").Count, Is.EqualTo(1));
        }

        [Test]
        public void PatriarchsBiddingBringsBackAllChosenTypes()
        {
            var game = new TestGame(2).Main();
            Fill(game, 0, ZoneType.Graveyard, TestGame.Bear, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            game.Put(1, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Real("Patriarch's Bidding"), "BBCCC");
            game.Say("Bear", "Elf");
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
            Assert.That(game.Named(0, "Giant"), Is.Empty);
            Assert.That(game.Named(1, "Elf").Count, Is.EqualTo(1));
        }

        [Test]
        public void JaxisMakesACopyThatDrawsACard()
        {
            var game = new TestGame().Main();
            var jaxis = game.Put(0, Real("Jaxis, the Troublemaker"));
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "R");
            game.Use(0, jaxis, "Create a token", TestGame.On(bear));
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            var token = game.Named(0, "Bear").Single(c => c.IsToken);
            Assert.That(token.HasKeyword(Keyword.Haste), Is.True);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void MassacreGirlGoesOnWhileCreaturesDie()
        {
            var game = new TestGame().Main();
            var creatures = new[] { 1, 2, 3, 9 }.Select(n => game.Put(1, RulesText.Creature(n, n))).ToList();
            game.Resolve(0, Real("Massacre Girl"), "BBCCC");
            game.ResolveStack();
            Assert.That(creatures.Select(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { false, false, false, true }));
            Assert.That(creatures[3].Toughness, Is.EqualTo(5));
        }

        [Test]
        public void KomaStopsAbilities()
        {
            var game = new TestGame().Main();
            var koma = game.Put(0, Real("Koma, Cosmos Serpent"));
            var coil = game.Put(0, MockDecks.Creature("Koma's Coil", "", "Serpent", 3, 3));
            var theirs = game.Put(1, RulesText.Permanent("Artifact", "{0}: You gain 2 life."));
            game.Submit(new ActivateAbility(0, koma.InstanceId, 0, new[] { TestGame.On(theirs) }, new[] { 0 }));
            if (game.State.PendingChoice != null) game.Say("Koma's Coil");
            game.ResolveStack();
            Assert.That(coil.Zone, Is.Not.EqualTo(ZoneType.Battlefield));
            Assert.That(theirs.IsTapped, Is.True);
            game.Pass();
            game.AssertRejected(new ActivateAbility(1, theirs.InstanceId), "");
        }

        [Test]
        public void SuddenSpoilingMakesCreaturesHarmless()
        {
            var game = new TestGame().Main();
            var (theirs, own) = (game.Put(1, RulesText.Creature(5, 5, "Flying")), game.Put(0, TestGame.Bear));
            game.Resolve(0, Real("Sudden Spoiling"), "BBC", At(1));
            Assert.That(RulesText.Stats(theirs), Is.EqualTo((0, 2)));
            Assert.That(theirs.HasKeyword(Keyword.Flying), Is.False);
            Assert.That(own.Power, Is.EqualTo(2));
        }

        [Test]
        public void TreeOfPerditionExchangesLifeAndToughness()
        {
            var game = new TestGame().Main();
            var tree = game.Put(0, Real("Tree of Perdition"));
            game.Use(0, tree, "Exchange", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(13));
            Assert.That(tree.Toughness, Is.EqualTo(40));
        }

        [Test]
        public void CultivatorColossusRepeats()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            Fill(game, 0, ZoneType.Hand, Land('U'), Land('B'));
            for (var i = 0; i < 3; i++) game.PutOnTop(0, TestGame.Bear);
            game.Resolve(0, Real("Cultivator Colossus"), "GGGCCCC");
            game.ResolveStack();
            game.Say("Island", "Swamp");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(2));
        }

        [Test]
        public void NehebMakesManaForLostLife()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Neheb, the Eternal"));
            game.Resolve(0, RulesText.Instant("Each opponent loses 2 life."), "G");
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(6));
        }

        [Test]
        public void SkullsporeNexusAddsUpThePower()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Skullspore Nexus"));
            Fill(game, 0, ZoneType.Battlefield, RulesText.Creature(2, 2), RulesText.Creature(3, 3));
            game.Resolve(0, RulesText.Sorcery("Destroy all creatures."), "G");
            game.ResolveStack();
            Assert.That(RulesText.Stats(game.Named(0, "Fungus Dinosaur").Single()), Is.EqualTo((5, 5)));
        }

        [Test]
        public void SunbirdsInvocationCastsSomethingFromTheTop()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sunbird's Invocation"));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, MockDecks.Creature("Giant", "{2}{G}", "Giant", 5, 5), "GCC");
            game.ResolveStack();
            game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LiesaExilesOnlyWhatWouldDie()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Liesa, Forgotten Archangel"));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, RulesText.Instant("Destroy target creature."), "G", TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            var card = game.PutOnTop(1, TestGame.Bear);
            game.Resolve(0, RulesText.Instant("Target player mills a card."), "G", At(1));
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ToxrillShrinksCreaturesWithSlime()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Toxrill, the Corrosive"));
            var giant = game.Put(1, RulesText.Creature(5, 5));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(RulesText.Stats(giant), Is.EqualTo((4, 4)));
        }

        [TestCase(5, 5)]
        [TestCase(6, 12)]
        public void ShatterskullSmashingDoublesFromSix(int x, int damage)
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, RulesText.Creature(20, 20));
            var spell = game.Put(0, MockDecks.Card("Shatterskull Smashing", "{X}{R}{R}", "Sorcery", "Shatterskull Smashing deals X damage divided as you choose among up to two target creatures and/or planeswalkers. " +
                "If X is 6 or more, Shatterskull Smashing deals twice X damage divided as you choose among them instead."), ZoneType.Hand);
            game.GiveMana(0, "RR" + new string('C', x));
            game.Submit(new CastSpell(0, spell.InstanceId, x: x, targets: new[] { TestGame.On(giant), GameTarget.None }));
            game.ResolveStack();
            Assert.That(giant.DamageMarked, Is.EqualTo(damage));
        }

        [Test]
        public void ConduitOfWorldsAllowsOneSpell()
        {
            var game = new TestGame().Main();
            var conduit = game.Put(0, Real("Conduit of Worlds"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.GiveMana(0, "GGG");
            game.Use(0, conduit, "Choose target", TestGame.On(bear));
            game.ResolveStack("Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            var other = game.Put(0, RulesText.Instant("You gain 1 life."), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, other.InstanceId), "");
        }

        [Test]
        public void MangaraCountsOnlyAttackersAgainstYou()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Mangara, the Diplomat"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(1, TestGame.Bear)).ToList();
            var hand = game.Player(0).Hand.Count;
            game.Attack((bears[0], At(0)), (bears[1], At(2)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            game.Main(1);
            hand = game.Player(0).Hand.Count;
            game.Attack((bears[0], At(0)), (bears[1], At(0)), (bears[2], At(2)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }
    }
}

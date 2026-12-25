using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What happened before: this turn, last turn, or "this way". Also eminence and card names. With real cards and their official text.</summary>
    public sealed class ConditionFamilyTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string type, int power = 2, int toughness = 2) => MockDecks.Creature(type, "{2}", type, power, toughness);
        private static GameTarget At(int player) => GameTarget.Player(player);

        /// <summary>A game in the main phase of player 0, whose hand is empty.</summary>
        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        // ---------------------------------------------------------------- Eminence

        [TestCase(ZoneType.Command, 1)]
        [TestCase(ZoneType.Battlefield, 1)]
        [TestCase(ZoneType.Graveyard, 0)]
        [TestCase(ZoneType.Hand, 0)]
        public void EdgarMarkovMakesVampiresFromTheCommandZone(ZoneType zone, int vampires)
        {
            var game = Start();
            game.Put(0, Real("Edgar Markov"), zone, true);
            game.Resolve(0, Creature("Vampire"), "CC");
            game.ResolveStack();
            game.Resolve(0, Creature("Bear"), "CC");
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(vampires));
        }

        [Test]
        public void OnlyTheOwnerHasEminence()
        {
            var game = Start();
            game.Put(1, Real("Edgar Markov"), ZoneType.Command, true);
            game.Resolve(0, Creature("Vampire"), "CC");
            game.ResolveStack();
            Assert.That(game.State.Cards.Count(c => c.IsToken), Is.Zero);
        }

        [Test]
        public void TheUrDragonMakesDragonsCheaperFromTheCommandZone()
        {
            var game = Start();
            game.Put(0, Real("The Ur-Dragon"), ZoneType.Command, true);
            var dragon = game.Resolve(0, Creature("Dragon"), "C");
            Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ArahboStrengthensACatInEachOfYourCombats()
        {
            var game = Start();
            game.Put(0, Real("Arahbo, Roar of the World"), ZoneType.Command, true);
            var cat = game.Put(0, Creature("Cat"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            if (game.State.PendingChoice != null) game.Say("Cat");
            game.ResolveStack();
            Assert.That(cat.Power, Is.EqualTo(5));
        }

        // ---------------------------------------------------------------- This way

        [Test]
        public void KayasWrathCountsOnlyYourOwnCreatures()
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.Put(0, TestGame.Bear);
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Kaya's Wrath"), "WWBB");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void SiblingEffectsDoNotCountForEachOther()
        {
            // The first spell exiles a Pirate. The second one exiles something else and must not see that.
            var game = Start();
            var pirate = game.Put(0, Creature("Pirate"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Siren's Ruse"), "UC", TestGame.On(pirate));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
            game.Resolve(0, Real("Siren's Ruse"), "UC", TestGame.On(bear));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void ParadoxicalOutcomeDrawsOnlyForCardsInYourOwnHand()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var theirs = game.Put(1, TestGame.Bear);
            game.Resolve(0, TestCards.Sorcery("Gain control of target creature."), "G", TestGame.On(theirs));
            Assert.That(theirs.ControllerId, Is.Zero);
            game.Resolve(0, Real("Paradoxical Outcome"), "UCCC", TestGame.On(bear), TestGame.On(theirs));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void ComeBackWrongDoesNotReturnAToken()
        {
            var game = Start();
            game.Resolve(0, TestCards.RaiseTheAlarm, "WC");
            var token = game.Named(0, "Soldier").First();
            game.Resolve(0, Real("Come Back Wrong"), "BCC", TestGame.On(token));
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(1));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Come Back Wrong"), "BCC", TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(bear.ControllerId, Is.Zero);
        }

        [TestCase("Dinosaur", 4)]
        [TestCase("Bear", 2)]
        public void MaraudingRaptorGrowsOnlyForADinosaur(string type, int power)
        {
            var game = Start();
            var raptor = game.Put(0, Real("Marauding Raptor"));
            game.Resolve(0, Creature(type, 5, 5), "C");
            game.ResolveStack();
            Assert.That(raptor.Power, Is.EqualTo(power));
        }

        [TestCase("Angel", 5)]
        [TestCase("Bear", 1)]
        public void ShilgengarMakesMoreBloodFromAnAngel(string type, int blood)
        {
            var game = Start();
            var shilgengar = game.Put(0, Real("Shilgengar, Sire of Famine"));
            game.Put(0, Creature(type, 3, 5));
            game.Use(0, shilgengar, "Create a Blood token");
            if (game.State.PendingChoice != null) game.Say(type);
            game.ResolveStack();
            Assert.That(game.Named(0, "Blood").Count, Is.EqualTo(blood));
        }

        [Test]
        public void DeadlyBrewNeedsYourOwnSacrifice()
        {
            var game = Start();
            game.Put(1, TestGame.Bear);
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Deadly Brew"), "BG");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Hand, Is.Empty);
        }

        [Test]
        public void TheHungerTideRisesCountsWhatItSacrificed()
        {
            var game = Start();
            var saga = game.Put(0, Real("The Hunger Tide Rises"));
            var small = game.Put(0, Creature("Elf"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, TestGame.Bear);
            game.Resolve(0, TestCards.Sorcery("Put four lore counters on target permanent."), "G", TestGame.On(saga));
            for (var i = 0; i < 30 && small.Zone != ZoneType.Battlefield; i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                if (game.State.PendingChoice == null) break;
                var elf = game.Options.FindIndex(o => o.Contains("Elf"));
                game.Choose(elf >= 0 ? elf : 0);
            }
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- The number of times

        [Test]
        public void BelladonnaTookDoesSomethingElseEachTime()
        {
            var game = Start();
            var belladonna = game.Put(0, Real("Belladonna Took"));
            game.Resolve(0, TestCards.RaiseTheAlarm, "WC");
            game.ResolveStack();
            while (game.State.PendingChoice != null)
            {
                game.Choose(0);
                game.ResolveStack();
            }
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count, belladonna.Power), Is.EqualTo((41, 1, 2)));
            game.Resolve(0, TestCards.Sorcery("Create a Treasure token."), "G");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count, belladonna.Power), Is.EqualTo((41, 1, 3)));
            game.Resolve(0, TestCards.Sorcery("Create a Treasure token."), "G");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count, belladonna.Power), Is.EqualTo((41, 1, 3)));
        }

        // ---------------------------------------------------------------- Before and during this turn

        [Test]
        public void EpharaDrawsForACreatureOfTheLastTurn()
        {
            var game = Start();
            game.Put(0, Real("Ephara, God of the Polis"));
            game.Resolve(0, TestGame.Bear, "GC");
            game.Resolve(0, TestCards.Sorcery("Discard your hand."), "G");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OKagachiRemembersWhoAttackedYou(bool hasAttacked)
        {
            var game = new TestGame(2).Main(1);
            var bear = game.Put(1, TestGame.Bear);
            if (hasAttacked) game.Fight(bear, At(0));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Main(0);
            var kami = game.Put(0, Real("O-Kagachi, Vengeful Kami"));
            game.Fight(kami, At(1));
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(hasAttacked ? ZoneType.Exile : ZoneType.Battlefield));
        }

        [Test]
        public void CaptainAmericaUntapsEachCreatureOnce()
        {
            var game = Start();
            game.Put(0, Real("Captain America, Living Legend"));
            var bear = game.Put(0, TestGame.Bear);
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, TestCards.Sorcery("Tap target creature."), "G", TestGame.On(bear));
                game.ResolveStack();
                Assert.That(bear.IsTapped, Is.EqualTo(i == 1));
            }
        }

        [TestCase(false, 1)]
        [TestCase(true, 0)]
        public void WilheltNeedsAZombieWithoutDecayed(bool isDecayed, int tokens)
        {
            var game = Start();
            game.Put(0, Real("Wilhelt, the Rotcleaver"));
            var zombie = game.Put(0, isDecayed ? MockDecks.Card("Zombie", "{B}", "Creature — Zombie", "Decayed", 2, 2) : Creature("Zombie"));
            game.Resolve(0, TestCards.Sorcery("Destroy target creature."), "G", TestGame.On(zombie));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(tokens));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SmaugAsksForManaFromATreasure(bool usesTreasure)
        {
            var game = Start();
            game.Put(0, Real("Smaug, Wicked Worm"));
            game.Resolve(0, TestCards.Sorcery("Create a Treasure token."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            var spell = game.Put(0, TestCards.Sorcery("You gain 5 life.", "{1}"), ZoneType.Hand);
            if (usesTreasure)
            {
                var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => game.State.GetCard(a.CardId).Name == "Treasure");
                game.Submit(ability);
                while (game.State.PendingChoice != null) game.Choose(0);
            }
            else game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(usesTreasure ? 44 : 45));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(usesTreasure ? 1 : 0));
        }

        // ---------------------------------------------------------------- Another player's library, and names

        [Test]
        public void BriberyTakesACreatureOfAnOpponent()
        {
            var game = Start();
            var giant = game.PutOnTop(1, Creature("Giant", 7, 7));
            game.Resolve(0, Real("Bribery"), "UUCCC", At(1));
            Assert.That(game.State.DecisionPlayerId, Is.Zero);
            game.Say("Giant");
            Assert.That((giant.Zone, giant.ControllerId, giant.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void PithingNeedleStopsOneNameButNotItsMana()
        {
            var game = Start();
            var stone = game.Put(1, TestCards.MindStone);
            game.GiveMana(1, "C");
            var needle = game.Put(0, Real("Pithing Needle"), ZoneType.Hand);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, needle.InstanceId));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CardName));
            game.Say("Mind Stone");
            game.Main(1);
            game.GiveMana(1, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<ActivateAbility>().Any(a => a.CardId == stone.InstanceId), Is.False);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Any(a => a.CardId == stone.InstanceId), Is.True);
        }

        [Test]
        public void NamesFromHiddenCardsOfOthersAreNotOffered()
        {
            var game = Start();
            game.Put(1, Creature("Secret"), ZoneType.Hand);
            game.PutOnTop(1, Creature("Buried"));
            game.Put(0, Creature("Mine"), ZoneType.Hand);
            game.Resolve(0, Real("Phyrexian Revoker"), "CC");
            Assert.That(game.Options, Does.Contain("Mine"));
            Assert.That(game.Options.Any(o => o == "Secret" || o == "Buried" || o == "Forest"), Is.False);
        }

        [Test]
        public void DisruptorFluteMakesOneNameMoreExpensive()
        {
            var game = Start();
            var spell = game.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            game.Resolve(0, Real("Disruptor Flute"), "CC");
            game.Say("Lightning Bolt");
            game.GiveMana(0, "RCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.False);
            game.GiveMana(0, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.True);
        }
    }
}

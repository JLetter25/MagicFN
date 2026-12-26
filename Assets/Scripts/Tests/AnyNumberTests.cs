using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>"Any number of targets" really is any number, and "All of them" takes them at once.</summary>
    public sealed class AnyNumberTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static IGameEffects Effects(TestGame game) => (IGameEffects)game.Engine;

        private static List<CardInstance> PutMany(TestGame game, int player, int count, ZoneType zone = ZoneType.Battlefield, int toughness = 2) =>
            Enumerable.Range(1, count).Select(i => game.Put(player, MockDecks.Card("Creature " + i, "{1}{G}", "Creature — Bear", "", 2, toughness), zone)).ToList();

        // ---- Divided among them ----

        [Test]
        public void SevenCountersGoOnSevenCreatures()
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, RealTwoFacedCards.Real("Vorinclex"));
            Effects(game).Transform(saga.InstanceId);
            var creatures = PutMany(game, 0, 8);
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 2);
            game.Notice();
            // Both chapters trigger. The one with the counters asks for its targets as it is put on the stack.
            for (var i = 0; i < 20 && game.State.PendingChoice?.Type != ChoiceType.Target; i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            foreach (var creature in creatures.Take(7)) game.Say(creature.Name + " ");
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
                else game.ResolveStack();
            }

            Assert.That(creatures.Select(c => c.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo(new[] { 1, 1, 1, 1, 1, 1, 1, 0 }));
        }

        [TestCase("Aurelia's Fury", "RWCCCCCCCCC")]
        [TestCase("Ghired's Belligerence", "RRCCCCCCCCC")]
        [TestCase("Fire Covenant", "BRC")]
        public void DamageIsDividedAmongNineCreatures(string name, string mana)
        {
            var game = new TestGame().Main();
            var creatures = PutMany(game, 1, 10);
            var spell = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, spell.InstanceId, x: 9, targets: creatures.Take(9).Select(On).ToArray()));
            game.ResolveStack();

            Assert.That(creatures.Select(c => c.DamageMarked), Is.EqualTo(Enumerable.Repeat(1, 9).Append(0)));
        }

        [Test]
        public void ItCannotHaveMoreTargetsThanThereIsDamage()
        {
            var game = new TestGame().Main();
            var creatures = PutMany(game, 1, 4);
            var spell = game.Put(0, Real("Aurelia's Fury"), ZoneType.Hand);
            game.GiveMana(0, "RWCCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 3, targets: creatures.Select(On).ToArray()), "");
        }

        [Test]
        public void CrackleWithPowerHitsMoreThanTenTargets()
        {
            var game = new TestGame().Main();
            var creatures = PutMany(game, 1, 13, toughness: 100);
            var spell = game.Put(0, Real("Crackle with Power"), ZoneType.Hand);
            game.GiveMana(0, "RR" + new string('C', 36));
            game.Submit(new CastSpell(0, spell.InstanceId, x: 12, targets: creatures.Take(12).Select(On).ToArray()));
            game.ResolveStack();

            Assert.That(creatures.Select(c => c.DamageMarked), Is.EqualTo(Enumerable.Repeat(60, 12).Append(0)));
        }

        [Test]
        public void CometStormWithThirteenKicks()
        {
            var game = new TestGame().Main();
            var creatures = PutMany(game, 1, 15);
            var spell = game.Put(0, Real("Comet Storm"), ZoneType.Hand);
            game.GiveMana(0, "RR" + new string('C', 14));
            game.Submit(new CastSpell(0, spell.InstanceId, x: 1, option: "Kicker"));
            game.Say("13 times");
            foreach (var creature in creatures.Take(14)) game.Say(creature.Name + " ");
            game.ResolveStack();

            Assert.That(creatures.Select(c => c.DamageMarked), Is.EqualTo(Enumerable.Repeat(1, 14).Append(0)));
        }

        // ---- All of them ----

        [Test]
        public void AWholeGraveyardIsShuffledIntoTheLibrary()
        {
            var game = new TestGame().Main();
            var library = game.Player(0).Library.Count;
            var timepiece = game.Put(0, Real("Perpetual Timepiece"));
            var cards = PutMany(game, 0, 45, ZoneType.Graveyard);
            game.GiveMana(0, "CC");
            game.Use(0, timepiece, "Shuffle");
            game.Say("Creature 1 ");
            Assert.That(game.Options.Skip(44), Is.EqualTo(new[] { "All of them (44)", "No target", "Cancel" }));
            game.Say("All of them");
            Assert.That(game.State.PendingChoice, Is.Null, "Nothing is left to choose.");
            game.ResolveStack();

            Assert.That((cards.Count(c => c.Zone == ZoneType.Library), game.Player(0).Library.Count, game.Player(0).Graveyard.Count), Is.EqualTo((45, library + 45, 0)));
        }

        [Test]
        public void ThirtyCardsAreChosenOneByOne()
        {
            var game = new TestGame().Main();
            var timepiece = game.Put(0, Real("Perpetual Timepiece"));
            var cards = PutMany(game, 0, 45, ZoneType.Graveyard);
            game.GiveMana(0, "CC");
            game.Use(0, timepiece, "Shuffle");
            foreach (var card in cards.Take(30)) game.Say(card.Name + " ");
            game.Say("No target");
            game.ResolveStack();

            Assert.That(cards.Select(c => c.Zone == ZoneType.Library), Is.EqualTo(Enumerable.Range(1, 45).Select(i => i <= 30)));
        }

        [Test]
        public void YoursCanBeChosenApartFromThoseOfOthers()
        {
            var game = new TestGame().Main();
            var (mine, others) = (PutMany(game, 0, 3), PutMany(game, 1, 2));
            foreach (var creature in mine.Concat(others)) Effects(game).AddCounters(creature.InstanceId, CounterType.PlusOnePlusOne, 1);
            var skate = game.Put(0, Real("Deepglow Skate"), ZoneType.Hand);
            game.GiveMana(0, "UCCCC");
            game.Submit(new CastSpell(0, skate.InstanceId));
            game.ResolveStack();
            Assert.That(game.Options.Where(o => o.StartsWith("All")), Is.EqualTo(new[] { "All of yours (4)", "All of them (6)" }));
            game.Say("All of yours", "No target");
            game.ResolveStack();

            Assert.That(mine.Concat(others).Select(c => c.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo(new[] { 2, 2, 2, 1, 1 }));
        }

        [TestCase("Solidarity of Heroes", "GC")]
        [TestCase("Reunion of the House", "WWCCCCC")]
        [TestCase("V.A.T.S.", "BBCC")]
        public void ItIsNotOfferedWhereTheNumberMatters(string name, string mana)
        {
            var game = new TestGame().Main();
            PutMany(game, 0, 6);
            PutMany(game, 0, 6, ZoneType.Graveyard);
            var spell = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, mana + "GGGGGG");
            game.Submit(new CastSpell(0, spell.InstanceId));

            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Target));
            Assert.That(game.Options.Any(o => o.StartsWith("All")), Is.False);
        }

        [Test]
        public void ItIsAnAnswerAtTheTable()
        {
            var test = new TestGame(2).Main();
            var creatures = PutMany(test, 0, 5);
            var spell = test.Put(0, Real("Eerie Interlude"), ZoneType.Hand);
            for (var i = 0; i < 3; i++) test.Put(0, MockDecks.BasicLand('W'));
            var table = new TableGame(test.Engine);
            for (var i = 0; i < 2000 && !table.IsWaitingForYou; i++) table.Tick(0.1f);
            table.Submit(table.GetAllPlays().Single(a => a.CardId == spell.InstanceId));
            var question = table.GetQuestion();
            Assert.That(question.Others.Select(a => a.Text), Is.EqualTo(new[] { "All of them (5)", "No target", "Cancel" }));
            table.Submit(question.Others.First());
            test.ResolveStack();

            Assert.That(creatures.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ABotDoesNotTakeAllOfThem()
        {
            var game = new TestGame().Main();
            PutMany(game, 1, 5);
            var spell = game.Put(0, Instant("Tap any number of target creatures.", "{0}"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId));
            Assert.That(game.Options.Any(o => o.StartsWith("All of them")), Is.True);
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                var action = (ResolveChoice)new BasicBot(0).Choose(game.State);
                Assert.That(game.Options[action.OptionIndex], Does.Not.StartWith("All"));
                game.Submit(action);
            }
        }

        // ---- What can be attached ----

        [Test]
        public void ArdennMovesCursesToAPlayer()
        {
            var game = new TestGame().Main();
            var ardenn = game.Put(0, Real("Ardenn, Intrepid Archaeologist"));
            var curse = game.Put(0, Real("Curse of Bloodletting"));
            Effects(game).AttachToPlayer(curse.InstanceId, 1);
            game.Put(0, Equipment("Equipped creature gets +1/+1."));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            for (var i = 0; i < 10 && game.State.PendingChoice == null; i++) game.Pass();
            game.Say("P2");
            for (var i = 0; i < 10 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That(game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => game.State.GetCard(o.CardId.Value)), Is.EqualTo(new[] { curse }), "No Equipment can be attached to a player.");
            game.Choose(0);

            Assert.That((curse.AttachedToPlayerId, ardenn.Zone), Is.EqualTo(((int?)2, ZoneType.Battlefield)));
        }

        [Test]
        public void ArdennOffersOnlyWhatCanBeAttached()
        {
            var game = new TestGame().Main();
            var ardenn = game.Put(0, Real("Ardenn, Intrepid Archaeologist"));
            var forest = game.Put(0, Forest);
            var onLand = game.Put(0, Aura("Enchant land\nEnchanted land has \"{T}: Add {C}.\""));
            Effects(game).Attach(onLand.InstanceId, forest.InstanceId);
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1."));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            for (var i = 0; i < 10 && game.State.PendingChoice == null; i++) game.Pass();
            game.Say("Ardenn");
            for (var i = 0; i < 10 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That(game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => game.State.GetCard(o.CardId.Value)), Is.EqualTo(new[] { sword }));
            game.Choose(0);

            Assert.That((sword.AttachedToId, onLand.AttachedToId), Is.EqualTo(((int?)ardenn.InstanceId, (int?)forest.InstanceId)));
        }
    }
}

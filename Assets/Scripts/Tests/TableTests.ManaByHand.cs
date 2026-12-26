using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // What gives something up for mana, such as an altar, is never used by the game itself. The table shows where that would help. The rules for it are in ManaByHandTests.
    public sealed partial class TableTests
    {
        private const string ByHand = " (make the mana yourself)";

        private static void PutLands(TestGame test, char color, int count)
        {
            for (var i = 0; i < count; i++) test.Put(0, MockDecks.BasicLand(color));
        }

        /// <summary>Ashnod's Altar, three creatures and Blasphemous Act, which costs {5}{R} then.</summary>
        private static (CardInstance Altar, CardInstance Act) PutBlasphemousAct(TestGame test, int mountains)
        {
            PutLands(test, 'R', mountains);
            for (var i = 0; i < 3; i++) test.Put(0, RealCards.Real("Gravecrawler"));
            return (test.Put(0, RealCards.Real("Ashnod's Altar")), test.Put(0, RealCards.Real("Blasphemous Act"), ZoneType.Hand));
        }

        [Test]
        public void WhatTheGameCannotPayForIsFoundByClickingIt()
        {
            var test = CreateMain();
            var (altar, act) = PutBlasphemousAct(test, 4);
            var game = new TableGame(test.Engine);
            Assert.That(game.GetActions(Find(game, act)), Is.Empty, "It does not glow, because it costs more than a click.");
            Assert.That(game.Prompt, Is.EqualTo("Your turn. You can still play Blasphemous Act if you make the mana for it yourself. Click it to start."));
            Assert.That(game.ExplainWhyNotPlay(Find(game, act)), Is.EqualTo("Blasphemous Act costs 6 mana, and you have 4 left. Click it to make the rest of the mana yourself."));
            Assert.That(game.GetManaActions(Find(game, altar)).Select(a => a.Text), Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)" }));

            var offer = game.GetManaActions(Find(game, act)).Single();
            Assert.That(offer.Text, Is.EqualTo("Cast Blasphemous Act {8}{R}" + ByHand));
            Assert.That(game.Submit(offer).Error, Is.Null);
            Assert.That((game.Prompt, game.GetQuestion().Look), Is.EqualTo(("Blasphemous Act: pay {5}{R}?", QuestionLook.OnTable)));
            Assert.That(game.GetActions(Find(game, altar)).Single().Text, Does.StartWith("Use Ashnod's Altar"));
            Assert.That(game.Explanation, Does.StartWith("The price stays as it is now, whatever you give up for it."));
            Assert.That(game.ExplainWhyNotPlay(Find(game, act)), Is.Null, "You are playing it.");
            Assert.That(game.GetActions().Single(a => a.IsQuiet).Text, Is.EqualTo("Cancel"));
        }

        // One click plays what the game can pay for. That it is cheaper to make the mana only afterwards is said where the mana comes from.
        [Test]
        public void AnAltarOffersWhatWouldCostMoreAfterwards()
        {
            var test = CreateMain();
            var (altar, act) = PutBlasphemousAct(test, 6);
            var guide = test.Put(0, RealCards.Real("Simian Spirit Guide"), ZoneType.Hand);
            var game = new TableGame(test.Engine);
            Assert.That(game.GetActions(Find(game, act)).Single().Text, Is.EqualTo("Cast Blasphemous Act {8}{R}"));
            Assert.That(game.GetManaActions(Find(game, act)), Is.Empty);
            Assert.That(game.ExplainWhyNotPlay(Find(game, act)), Is.Null);
            Assert.That(game.GetManaActions(Find(game, altar)).Select(a => a.Text), Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)", "Cast Blasphemous Act {8}{R}" + ByHand }));
            Assert.That(game.GetManaActions(Find(game, guide)).Single().Text, Is.EqualTo("Use Simian Spirit Guide for {R} (exile it)"), "The spell costs the same without it.");
            Assert.That(game.Submit(game.GetManaActions(Find(game, altar)).Last()).Error, Is.Null);
            Assert.That(game.Prompt, Is.EqualTo("Blasphemous Act: pay {5}{R}?"));
        }

        [TestCase(4, true)]
        [TestCase(0, false)]
        public void TheSecondMainPhaseWaitsForThatToo(int mountains, bool isWaiting)
        {
            var test = CreateMain();
            PutBlasphemousAct(test, mountains);
            test.AdvanceTo(TurnStep.PostcombatMain);
            var game = new TableGame(test.Engine);
            for (var i = 0; i < 50 && !game.IsWaitingForYou && test.State.ActivePlayerId == 0; i++) game.Tick(1);
            Assert.That((game.IsWaitingForYou, test.State.Step == TurnStep.PostcombatMain), Is.EqualTo((isWaiting, isWaiting)), game.Prompt);
        }

        // There is not much time to answer something, so whatever helps glows and starts with a click.
        [TestCase("Phyrexian Altar; Gravecrawler", true)]
        [TestCase("Phyrexian Altar", false)]
        public void AnAnswerThatNeedsAnAltarGlows(string cards, bool isAsked)
        {
            var test = CreateMain(you: 1);
            foreach (var name in cards.Split(new[] { "; " }, System.StringSplitOptions.None)) test.Put(0, RealCards.Real(name));
            PutLands(test, 'U', 1);
            var counterspell = test.Put(0, RealCards.Real("Counterspell"), ZoneType.Hand);
            for (var i = 0; i < 2; i++) test.Put(1, TestGame.Forest);
            var bear = test.Put(1, TestGame.Bear, ZoneType.Hand);
            var game = new TableGame(test.Engine);
            for (var i = 0; i < 100 && !game.IsResponding && bear.Zone != ZoneType.Battlefield; i++) game.Tick(0.1f);
            Assert.That(game.IsResponding, Is.EqualTo(isAsked), game.Prompt);
            if (!isAsked) return;
            var answer = game.GetActions(Find(game, counterspell)).Single();
            Assert.That((answer.Text, answer.IsAbility), Is.EqualTo(("Cast Counterspell {U}{U}" + ByHand, false)));
            Assert.That(game.Submit(answer).Error, Is.Null);
            while (test.State.PendingChoice.Type != ChoiceType.Payment) Assert.That(game.Submit(game.GetActions().First(a => !a.IsQuiet)).Error, Is.Null);
            Assert.That(game.Prompt, Is.EqualTo("Counterspell: pay {U}{U}?"));
            Assert.That(game.Submit(game.GetActions().First(a => a.Text.Contains("Phyrexian Altar for {U}"))).Error, Is.Null);
            Assert.That(game.Submit(game.GetActions().First(a => a.Text == "Pay {U}{U}")).Error, Is.Null);
            for (var i = 0; i < 200 && test.State.Stack.Count > 0; i++) game.Tick(0.1f);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // Its own ability for mana works from the hand, so the card has two things to do.
        [Test]
        public void ASpiritGuideCanBeCastOrMakeMana()
        {
            var test = CreateMain();
            PutLands(test, 'R', 3);
            var guide = test.Put(0, RealCards.Real("Simian Spirit Guide"), ZoneType.Hand);
            var game = new TableGame(test.Engine);
            Assert.That(game.GetActions(Find(game, guide)).Single().Text, Is.EqualTo("Cast Simian Spirit Guide {2}{R}"));
            Assert.That(game.GetManaActions(Find(game, guide)).Single().Text, Is.EqualTo("Use Simian Spirit Guide for {R} (exile it)"));
        }

        // Whoever has given up the wrong thing can only take the spell back, and reads that the mana is still there.
        [Test]
        public void WhatIsNotEnoughAnyMoreCanBeTakenBack()
        {
            var test = CreateMain();
            foreach (var name in new[] { "Ashnod's Altar", "Phyrexian Altar", "Gravecrawler", "Gravecrawler" }) test.Put(0, RealCards.Real(name));
            var spell = test.Put(0, MockDecks.Creature("Test Goblin", "{2}{R}", "Goblin", 1, 1), ZoneType.Hand);
            var game = new TableGame(test.Engine);
            Assert.That(game.Submit(game.GetManaActions(Find(game, spell)).Single()).Error, Is.Null);
            Assert.That(game.Submit(game.GetActions().First(a => a.Text.Contains("for {B}"))).Error, Is.Null);
            Assert.That(game.Submit(game.GetActions().First()).Error, Is.Null);
            Assert.That(game.Prompt, Is.EqualTo("Test Goblin: pay {2}{R}? You cannot make enough mana for it any more."));
            Assert.That(game.Explanation, Is.EqualTo("The mana that you have made stays until this step is over. You can still use it for something else."));
            Assert.That(game.Submit(game.GetActions().Single()).Error, Is.Null);
            Assert.That((spell.Zone, test.Player(0).ManaPool.Total, game.IsWaitingForYou), Is.EqualTo((ZoneType.Hand, 1, true)));
        }

        // The others read what the game waits for, but not which card it is.
        [Test]
        public void TheOthersDoNotReadWhatIsPaidFor()
        {
            var test = CreateMain(you: 1);
            foreach (var name in new[] { "Phyrexian Altar", "Gravecrawler" }) test.Put(1, RealCards.Real(name));
            var spell = test.Put(1, MockDecks.Creature("Test Goblin", "{R}", "Goblin", 1, 1), ZoneType.Hand);
            test.Submit(new CastSpell(1, spell.InstanceId) { PaysByHand = true });
            var tables = TableGame.CreateShared(test.Engine, Enumerable.Range(0, 2).ToDictionary(i => i, _ => new TablePace()));
            Assert.That(tables[0].WaitingFor, Does.EndWith("makes mana to pay for something"));
        }
    }
}

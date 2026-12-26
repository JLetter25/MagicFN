using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Several effects that change the same event (616.1): whoever is affected chooses, and is asked when the choice matters. Nothing happens
    /// before everybody has decided, and then all of it happens at the same moment.
    /// </summary>
    public sealed class ReplacementOrderTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition TwoFaced(string name) => RealTwoFacedCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Hero(string name, string text = "") => MockDecks.Card(name, "{G}", "Legendary Creature — Elf", text, 2, 2);
        private static CardDefinition Destroy => Sorcery("Destroy target permanent.");
        private static CardDefinition DestroyMine => Sorcery("Destroy all creatures you control.");
        private static CardDefinition Bounce => Instant("Return target permanent to its owner's hand.");
        private static int Zombies(TestGame game) => game.State.Battlefield.Count(c => c.Name.Contains("Zombie"));

        private static void EmptyHand(TestGame game, int player = 0) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Exile);

        // ---------------------------------------------------------------- Instead of the graveyard

        [Test]
        public void RestInPeaceKeepsKalitasFromMakingAZombie()
        {
            // Ruling for such cards: the controller of the creature chooses which effect applies, and then the other one no longer does.
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(1, Real("Kalitas, Traitor of Ghet"));
            game.Put(1, Real("Rest in Peace"));
            game.Resolve(0, Destroy, "G", On(bear));
            Assert.That((game.State.PendingChoice, bear.Zone, Zombies(game)), Is.EqualTo(((PendingChoice)null, ZoneType.Exile, 0)), "Nobody would choose the Zombie for an opponent.");
            Assert.That(game.Engine.Log, Has.Some.EqualTo("Rest in Peace exiles Bear instead."));
        }

        [Test]
        public void KalitasAloneMakesTheZombie()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(1, Real("Kalitas, Traitor of Ghet"));
            game.Resolve(0, Destroy, "G", On(bear));
            Assert.That((bear.Zone, Zombies(game)), Is.EqualTo((ZoneType.Exile, 1)));
        }

        [TestCase("Kalitas", 1, 0)]
        [TestCase("Dauthi", 0, 1)]
        public void OfTwoOpponentsOneGetsWhatTheyWant(string chosen, int zombies, int counters)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(1, Real("Kalitas, Traitor of Ghet"));
            game.Put(2, Real("Dauthi Voidwalker"));
            game.Cast(0, Destroy, "G", On(bear));
            game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, bear.Zone, game.Options.Count), Is.EqualTo((0, ZoneType.Battlefield, 2)), "Nothing has happened yet.");
            game.Choose(ChoiceType.InsteadOfGraveyard, chosen, 0);
            Assert.That((bear.Zone, Zombies(game), bear.GetCounters("void")), Is.EqualTo((ZoneType.Exile, zombies, counters)));
        }

        [Test]
        public void OneAnswerCanCountForAllCardsThatGoTogether()
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear)).ToList();
            game.Put(1, Real("Kalitas, Traitor of Ghet"));
            game.Put(2, Real("Dauthi Voidwalker"));
            game.Cast(0, DestroyMine, "G");
            game.PassAround();
            Assert.That(game.Options.Count(o => o.StartsWith("The same for all 3 cards: ")), Is.EqualTo(2));
            game.Say("The same for all 3 cards: Dauthi");
            Assert.That((game.State.PendingChoice, bears.Sum(b => b.GetCounters("void")), Zombies(game)), Is.EqualTo(((PendingChoice)null, 3, 0)));
        }

        [Test]
        public void CardsThatGoTogetherCanBeDecidedOneByOne()
        {
            var game = new TestGame().Main();
            foreach (var _ in new int[2]) game.Put(0, Bear);
            game.Put(1, Real("Kalitas, Traitor of Ghet"));
            game.Put(2, Real("Dauthi Voidwalker"));
            game.Cast(0, DestroyMine, "G");
            game.PassAround();
            game.Say("Kalitas");
            Assert.That(game.State.Battlefield.Count(c => c.Name == "Bear"), Is.EqualTo(2), "Both of them go at the same moment.");
            game.Say("Dauthi");
            Assert.That((game.State.Battlefield.Count(c => c.Name == "Bear"), Zombies(game), game.State.PendingChoice), Is.EqualTo((0, 1, (PendingChoice)null)));
        }

        [TestCase("Shuffle it into your library", ZoneType.Library)]
        [TestCase("Rest in Peace", ZoneType.Exile)]
        public void ProgenitusMayBeShuffledInsteadOfExiled(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Rest in Peace"));
            var hydra = game.Put(0, Real("Progenitus"));
            game.Cast(0, Real("Damnation"), "BBCC");
            game.PassAround();
            game.Choose(ChoiceType.InsteadOfGraveyard, answer, 0);
            Assert.That(hydra.Zone, Is.EqualTo(zone));
        }

        [Test]
        public void ColossusHasToHaveItsAbilityAtThatMoment()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Real("Darksteel Colossus")), game.Put(0, Real("Darksteel Colossus")));
            game.Resolve(0, Sorcery("Target creature loses all abilities until end of turn."), "G", On(two));
            game.Resolve(0, Sorcery("Each player sacrifices all creatures they control."), "G");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Library, ZoneType.Graveyard)));
        }

        [Test]
        public void ColossusIsShuffledFromEverywhere()
        {
            var game = new TestGame().Main();
            EmptyHand(game);
            var inHand = game.Put(0, Real("Darksteel Colossus"), ZoneType.Hand);
            game.Resolve(0, Sorcery("Discard a card."), "G");
            var onTop = game.PutOnTop(0, Real("Darksteel Colossus"));
            game.Resolve(0, Sorcery("Mill a card."), "G");
            Assert.That((inHand.Zone, onTop.Zone), Is.EqualTo((ZoneType.Library, ZoneType.Library)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UginsNexusGivesItsTurnAlsoWithRestInPeace(bool isMine)
        {
            var game = new TestGame().Main();
            game.Put(isMine ? 0 : 1, Real("Rest in Peace"));
            var nexus = game.Put(0, Real("Ugin's Nexus"));
            game.Resolve(0, Destroy, "G", On(nexus));
            Assert.That((nexus.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, (PendingChoice)null)));
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0), "The extra turn.");
        }

        [Test]
        public void CosmicInterventionBringsBackWhatRestInPeaceWouldExile()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Rest in Peace"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Cosmic Intervention"), "WCCC");
            game.Resolve(0, Real("Damnation"), "BBCC");
            Assert.That((bear.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, (PendingChoice)null)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ATokenDiesWhenOnlyCardsAreExiled()
        {
            // "A card", as with Leyline of the Void, is no token.
            var game = new TestGame().Main();
            game.Put(1, Real("Leyline of the Void"));
            game.Put(0, Enchantment("Whenever a creature dies, you gain 1 life."));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.Put(0, Bear);
            game.Resolve(0, Real("Damnation"), "BBCC");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41), "Only the token died.");
        }

        // ---------------------------------------------------------------- Spells that end in another way

        [Test]
        public void ASpellWithFlashbackIsExiledWithoutACounter()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Dauthi Voidwalker"));
            var spell = game.Put(0, Real("Faithless Looting"), ZoneType.Graveyard);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new GameTarget[0], new int[0], "Flashback"));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((spell.Zone, spell.GetCounters("void")), Is.EqualTo((ZoneType.Exile, 0)), "Its owner lets flashback exile it.");
        }

        [Test]
        public void BuybackIsStrongerThanRestInPeace()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Rest in Peace"));
            var bear = game.Put(1, Bear);
            var spell = game.Put(0, Real("Capsize"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }, new int[0], "Buyback"));
            game.PassAround();
            Assert.That((spell.Zone, bear.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, (PendingChoice)null)));
        }

        [TestCase("buyback", ZoneType.Hand)]
        [TestCase("rebound", ZoneType.Exile)]
        public void BuybackAndReboundAreAChoice(string answer, ZoneType zone)
        {
            // Ruling for Cast Through Time: with buyback and rebound, the player chooses which one applies.
            var game = new TestGame().Main();
            var taigam = game.Put(0, Real("Taigam, Ojutai Master"));
            game.Attack((taigam, At(1)));
            game.Notice();
            game.AdvanceTo(TurnStep.PostcombatMain);
            var bear = game.Put(1, Bear);
            var spell = game.Put(0, Real("Capsize"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }, new int[0], "Buyback"));
            game.PassAround();
            if (game.State.PendingChoice == null) game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That((game.State.Stack.Count(i => i.SourceCardId == spell.InstanceId), GameChecks.FindProblem(game.State)), Is.EqualTo((1, (string)null)), "It is still on the stack.");
            game.Choose(ChoiceType.InsteadOfGraveyard, answer, 0);
            Assert.That((spell.Zone, game.State.Stack.Count), Is.EqualTo((zone, 0)));
        }

        [Test]
        public void AnAdventureGoesOnWithRestInPeace()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Rest in Peace"));
            var bear = game.Put(1, Bear);
            var borrower = game.Put(0, TwoFaced("Brazen Borrower"), ZoneType.Hand);
            game.GiveMana(0, "UC");
            game.Submit(new CastSpell(0, borrower.InstanceId, 1, new[] { On(bear) }));
            game.PassAround();
            Assert.That((borrower.Zone, bear.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, (PendingChoice)null)));
            game.GiveMana(0, "UUC");
            game.Submit(new CastSpell(0, borrower.InstanceId, 0, new GameTarget[0]));
            game.PassAround();
            Assert.That(borrower.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void MadnessWorksWithRestInPeace()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Rest in Peace"));
            EmptyHand(game);
            var temper = game.Put(0, Real("Fiery Temper"), ZoneType.Hand);
            game.Cast(0, Sorcery("Discard a card."), "G");
            game.GiveMana(0, "R");
            game.PassAround();
            Assert.That((temper.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Exile, 1)), "The ability that lets you cast it.");
            game.PassAround();
            game.Say("Cast", "P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void MadnessThatIsNotUsedEndsInTheGraveyard()
        {
            var game = new TestGame().Main();
            EmptyHand(game);
            var temper = game.Put(0, Real("Fiery Temper"), ZoneType.Hand);
            game.Resolve(0, Sorcery("Discard a card."), "G");
            Assert.That(temper.Zone, Is.EqualTo(ZoneType.Exile));
            game.ResolveStack();
            Assert.That((temper.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Graveyard, (PendingChoice)null)), "Without mana it can only go to the graveyard.");
        }

        [TestCase("Feather", ZoneType.Hand)]
        [TestCase("rebound", ZoneType.Exile)]
        public void FeatherAndReboundAreAChoice(string answer, ZoneType atTheEnd)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Feather, the Redeemed"));
            var taigam = game.Put(0, Real("Taigam, Ojutai Master"));
            game.Attack((taigam, At(1)));
            game.Notice();
            game.AdvanceTo(TurnStep.PostcombatMain);
            var spell = game.Cast(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(taigam));
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.TriggerOrder));
            game.Choose(0);
            game.ResolveStack();
            game.Choose(ChoiceType.InsteadOfGraveyard, answer, 0);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(atTheEnd));
        }

        [Test]
        public void FeatherReturnsASpellWithFlashback()
        {
            // Ruling: "If a spell with flashback is exiled by Feather, it is returned to your hand."
            var game = new TestGame().Main();
            var feather = game.Put(0, Real("Feather, the Redeemed"));
            var spell = game.Put(0, Instant("Target creature gets +1/+1 until end of turn.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(feather) }, new int[0], "Flashback"));
            game.ResolveStack();
            Assert.That((spell.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, (PendingChoice)null)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void NobodySeesWhatIsDiscardedOntoALibrary()
        {
            // 701.9c: without being revealed there, such a card has no name and no type.
            var game = new TestGame().Main();
            game.Put(0, Real("Library of Leng"));
            game.Put(0, Enchantment("Whenever you discard a card, you gain 1 life."));
            game.Put(0, Enchantment("Whenever you discard a creature card, you gain 10 life."));
            EmptyHand(game);
            var secret = game.Put(0, MockDecks.Creature("Secret Agent", "{G}", "Human", 1, 1), ZoneType.Hand);
            game.Cast(0, Sorcery("Discard a card."), "G");
            game.PassAround();
            game.Say("top");
            game.ResolveStack();
            Assert.That((secret.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Library, 41)));
            Assert.That(game.Engine.Log, Has.None.Contains("Secret Agent"));
        }

        // ---------------------------------------------------------------- Dredge

        [Test]
        public void DredgingIsMilling()
        {
            // 702.52a: "you may instead mill N cards and return this card from your graveyard to your hand".
            var game = new TestGame().Main();
            var imp = game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            game.Put(0, Enchantment("Whenever you mill one or more cards, you gain 1 life."));
            game.Cast(0, Sorcery("Draw a card."), "G");
            game.PassAround();
            game.Say("Stinkweed Imp");
            game.ResolveStack();
            Assert.That((imp.Zone, game.Player(0).Graveyard.Count(c => c.Name == "Forest"), game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 5, 41)));
        }

        [Test]
        public void DredgingTurnsOverTwiceAsManyCardsWithBruvac()
        {
            var game = new TestGame().Main();
            var imp = game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            game.Put(1, Real("Bruvac the Grandiloquent"));
            game.Cast(0, Sorcery("Draw a card."), "G");
            game.PassAround();
            game.Say("Stinkweed Imp");
            Assert.That((imp.Zone, game.Player(0).Graveyard.Count(c => c.Name == "Forest")), Is.EqualTo((ZoneType.Hand, 10)));
        }

        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void MillingAsACostIsMillingToo(bool hasBruvac, int milled)
        {
            var game = new TestGame().Main();
            var assistant = game.Put(0, Creature(1, 1, "{T}, Mill a card: Add {C}."));
            game.Put(0, Enchantment("Whenever you mill one or more cards, you gain 1 life."));
            if (hasBruvac) game.Put(1, Real("Bruvac the Grandiloquent"));
            // It is no mana ability, because its cost moves a card from a library. (605.1a)
            game.Use(0, assistant, "Mill");
            game.ResolveStack();
            Assert.That((game.Player(0).Graveyard.Count, game.Player(0).Life), Is.EqualTo((milled, 41)));
        }

        // ---------------------------------------------------------------- Commanders on their way to a hand or library

        [TestCase("Remand", "command zone", ZoneType.Command)]
        [TestCase("Remand", "Let it go", ZoneType.Hand)]
        [TestCase("Memory Lapse", "command zone", ZoneType.Command)]
        [TestCase("Memory Lapse", "Let it go", ZoneType.Library)]
        public void ACounteredCommanderMayGoToTheCommandZone(string counter, string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            var leader = game.Put(0, Hero("Leader"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, leader.InstanceId, 0, new GameTarget[0]));
            game.Pass();
            game.Cast(1, Real(counter), "UC", On(leader));
            var hand = game.Player(1).Hand.Count;
            game.PassAround();
            Assert.That((leader.Zone, GameChecks.FindProblem(game.State)), Is.EqualTo((ZoneType.Stack, (string)null)), "It waits for the answer.");
            game.Choose(ChoiceType.CommanderRedirect, answer, 0);
            Assert.That((leader.Zone, game.Player(1).Hand.Count - hand), Is.EqualTo((zone, counter == "Remand" ? 1 : 0)));
            if (zone == ZoneType.Library) Assert.That(game.Player(0).Library[0], Is.EqualTo(leader));
        }

        [TestCase("command zone", ZoneType.Command)]
        [TestCase("Let it go", ZoneType.Library)]
        public void ACommanderCanLieSecondFromTheTop(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            var leader = game.Put(0, Hero("Leader"), isCommander: true);
            game.Cast(0, TwoFaced("Commit"), "UCCC", On(leader));
            game.PassAround();
            game.Choose(ChoiceType.CommanderRedirect, answer, 0);
            Assert.That(leader.Zone, Is.EqualTo(zone));
            if (zone == ZoneType.Library) Assert.That(game.Player(0).Library[1], Is.EqualTo(leader));
        }

        [TestCase("command zone")]
        [TestCase("Let it go")]
        public void ChaosWarpShufflesACommanderInBeforeItReveals(string answer)
        {
            // With a library of nothing else, the card that is revealed is the commander itself.
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var leader = game.Put(0, Hero("Leader"), isCommander: true);
            game.Cast(0, Real("Chaos Warp"), "RCC", On(leader));
            game.PassAround();
            game.Choose(ChoiceType.CommanderRedirect, answer, 0);
            Assert.That(leader.Zone, Is.EqualTo(answer == "Let it go" ? ZoneType.Battlefield : ZoneType.Command));
        }

        [TestCase("command zone", ZoneType.Command)]
        [TestCase("Let it go", ZoneType.Library)]
        public void ProgenitusAsACommanderIsAskedAboutTheLibrary(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Progenitus"), isCommander: true);
            game.Cast(0, Real("Damnation"), "BBCC");
            game.PassAround();
            game.Choose(ChoiceType.CommanderRedirect, answer, 0);
            Assert.That(hydra.Zone, Is.EqualTo(zone));
            Assert.That(game.Engine.Log, Has.Some.Contains("shuffles their library"), "701.24c: also when the card goes somewhere else.");
        }

        [Test]
        public void ASliverThatIsACommanderHasTwoWaysToSurvive()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Pulmonic Sliver"));
            var leader = game.Put(0, MockDecks.Card("Hive Leader", "{G}", "Legendary Creature — Sliver", "", 2, 2), isCommander: true);
            game.Cast(0, Destroy, "G", On(leader));
            game.PassAround();
            game.Choose(ChoiceType.LibraryInstead, "Put Hive Leader on top", 0);
            game.Choose(ChoiceType.CommanderRedirect, "Put it into the command zone", 0);
            Assert.That(leader.Zone, Is.EqualTo(ZoneType.Command));
        }

        [TestCase("command zone", ZoneType.Command)]
        [TestCase("Let it go", ZoneType.Hand)]
        public void WhatLeavesTogetherWithACommanderSeesItLeave(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            var leader = game.Put(0, Hero("Leader"), isCommander: true);
            var watcher = game.Put(0, Creature(1, 1, "Whenever another creature you control leaves the battlefield, you gain 1 life."));
            game.Put(0, Bear);
            game.Cast(0, Real("Evacuation"), "UUCCC");
            game.PassAround();
            Assert.That((game.State.Battlefield.Count(), game.State.PendingChoice.Type), Is.EqualTo((3, ChoiceType.CommanderRedirect)), "All of them wait.");
            game.Say(answer);
            game.ResolveStack();
            Assert.That((leader.Zone, watcher.Zone, game.Player(0).Life), Is.EqualTo((zone, ZoneType.Hand, 42)));
        }

        [TestCase("command zone", ZoneType.Command)]
        [TestCase("Let it go", ZoneType.Hand)]
        public void ACommanderThatIsReturnedIsNotShuffledAwayWithTheRest(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            var (leader, bear) = (game.Put(1, Hero("Leader"), isCommander: true), game.Put(1, Bear));
            // The last ability of Teferi, Temporal Pilgrim.
            game.Resolve(0, Sorcery("Target opponent chooses a permanent they control and returns it to its owner's hand. Then they shuffle each nonland permanent they control into its owner's library."), "G", At(1));
            game.Say("Return Leader");
            game.Choose(ChoiceType.CommanderRedirect, answer, 1);
            Assert.That((leader.Zone, bear.Zone, game.State.PendingChoice == null), Is.EqualTo((zone, ZoneType.Library, true)));
        }

        [TestCase("command zone", ZoneType.Command)]
        [TestCase("Let it go", ZoneType.Hand)]
        public void ANamedCommanderDoesNotGoToTheGraveyardWithTheRest(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            var tamiyo = game.Put(0, Real("Tamiyo, Collector of Tales"));
            var leader = game.Put(0, Hero("Leader"), isCommander: true);
            game.Resolve(0, Sorcery("Put target creature on top of its owner's library."), "G", On(leader));
            game.Say("Let it go");
            game.Use(0, tamiyo, "Choose a nonland card name");
            game.PassAround();
            game.Say("Leader");
            game.Choose(ChoiceType.CommanderRedirect, answer, 0);
            Assert.That((leader.Zone, game.Player(0).Graveyard.Count(o => o.Name == "Forest")), Is.EqualTo((zone, 3)));
        }

        [TestCase("command zone", ZoneType.Command, 4)]
        [TestCase("Let it go", ZoneType.Library, 5)]
        public void DoomsdayMayKeepACommanderFromTheGraveyard(string answer, ZoneType zone, int cards)
        {
            var game = new TestGame().Main();
            var leader = game.Put(0, Hero("Leader"), ZoneType.Graveyard, isCommander: true);
            game.Cast(0, Real("Doomsday"), "BBB");
            game.PassAround();
            // After that only Forests are left, so there is nothing more to choose.
            game.Say("Forest", "Leader");
            game.Choose(ChoiceType.CommanderRedirect, answer, 0);
            Assert.That((leader.Zone, game.Player(0).Library.Count), Is.EqualTo((zone, cards)));
            if (zone == ZoneType.Library) Assert.That(game.Player(0).Library[1], Is.EqualTo(leader), "The second that was chosen.");
        }

        [Test]
        public void SeveralCommandersAreAskedAboutInTurnOrder()
        {
            var game = new TestGame().Main(1);
            var leaders = Enumerable.Range(0, 3).Select(i => game.Put(i, Hero("Leader " + i), isCommander: true)).ToList();
            game.Cast(1, Real("Evacuation"), "UUCCC");
            game.PassAround();
            game.Choose(ChoiceType.CommanderRedirect, "Put it", 1);
            game.Choose(ChoiceType.CommanderRedirect, "Let it go", 2);
            Assert.That(leaders.All(l => l.Zone == ZoneType.Battlefield), Is.True);
            game.Choose(ChoiceType.CommanderRedirect, "Put it", 0);
            Assert.That(string.Join(",", leaders.Select(l => l.Zone)), Is.EqualTo("Command,Command,Hand"));
        }

        [Test]
        public void ACommanderThatIsDrawnMayGoToTheCommandZone()
        {
            var game = new TestGame().Main();
            var leader = game.Put(0, Hero("Leader"), isCommander: true);
            game.Cast(0, Sorcery("Put target creature on top of its owner's library."), "G", On(leader));
            game.PassAround();
            game.Choose(ChoiceType.CommanderRedirect, "Let it go to your library", 0);
            game.Cast(0, Sorcery("Draw two cards. You gain 1 life for each card in your hand."), "G");
            var hand = game.Player(0).Hand.Count;
            game.PassAround();
            game.Choose(ChoiceType.CommanderRedirect, "Put it into the command zone", 0);
            Assert.That((leader.Zone, game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((ZoneType.Command, hand + 1, 41 + hand)));
        }

        // ---------------------------------------------------------------- Instead of being destroyed

        [TestCase("Hyena Umbra", 4, 4)]
        [TestCase("Bear Umbra", 3, 3)]
        public void OfTwoUmbrasOneIsDestroyed(string chosen, int power, int toughness)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Hyena Umbra"), "W", On(bear));
            game.Resolve(0, Real("Bear Umbra"), "GGCC", On(bear));
            game.Cast(0, Real("Damnation"), "BBCC");
            game.PassAround();
            game.Choose(ChoiceType.InsteadOfDestruction, $"Destroy {chosen} instead", 0);
            Assert.That((bear.Zone, Stats(bear)), Is.EqualTo((ZoneType.Battlefield, (power, toughness))));
        }

        [Test]
        public void LethalDamageAsksAboutUmbrasToo()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var hyena = game.Resolve(0, Real("Hyena Umbra"), "W", On(bear));
            var aura = game.Resolve(0, Real("Bear Umbra"), "GGCC", On(bear));
            game.Cast(0, Instant("~ deals 7 damage to target creature."), "G", On(bear));
            game.PassAround();
            game.Choose(ChoiceType.InsteadOfDestruction, "Destroy Bear Umbra instead", 0);
            Assert.That((bear.Zone, bear.DamageMarked, hyena.Zone, aura.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [TestCase("Regenerate it", true, ZoneType.Battlefield)]
        [TestCase("Destroy Hyena Umbra instead", false, ZoneType.Graveyard)]
        public void RegenerationOrTheUmbra(string answer, bool isTapped, ZoneType umbraZone)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var umbra = game.Resolve(0, Real("Hyena Umbra"), "W", On(bear));
            game.Resolve(0, Instant("Regenerate target creature."), "G", On(bear));
            game.Cast(0, Destroy, "G", On(bear));
            game.PassAround();
            game.Choose(ChoiceType.InsteadOfDestruction, answer, 0);
            Assert.That((bear.Zone, bear.IsTapped, umbra.Zone), Is.EqualTo((ZoneType.Battlefield, isTapped, umbraZone)));
        }

        [Test]
        public void WhatCannotBeRegeneratedNeedsTheUmbra()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var umbra = game.Resolve(0, Real("Hyena Umbra"), "W", On(bear));
            game.Resolve(0, Instant("Regenerate target creature."), "G", On(bear));
            game.Resolve(0, Real("Damnation"), "BBCC");
            Assert.That((bear.Zone, umbra.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, (PendingChoice)null)));
        }

        [Test]
        public void AShieldCounterDoesNotStopLethalDamageThatCannotBePrevented()
        {
            // 122.1c: "If this permanent would be destroyed as the result of an effect", and lethal damage is no effect.
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            bear.AddCounters(CounterType.Shield, 2);
            game.Resolve(0, Destroy, "G", On(bear));
            Assert.That((bear.Zone, bear.GetCounters(CounterType.Shield)), Is.EqualTo((ZoneType.Battlefield, 1)));
            bear.AddCounters(CounterType.Shield, 1);
            game.Resolve(0, Real("Skullcrack"), "RC", At(1));
            game.Resolve(0, Real("Lightning Bolt"), "R", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ThePlayerWhoControlsThePermanentChoosesWhatSavesIt()
        {
            var game = new TestGame().Main();
            var (mine, other) = (game.Put(0, Bear), game.Put(1, Bear));
            foreach (var bear in new[] { mine, other })
            {
                game.Resolve(0, Real("Hyena Umbra"), "W", On(bear));
                game.Resolve(0, Instant("Regenerate target creature."), "G", On(bear));
            }
            game.Cast(0, Sorcery("Destroy all creatures."), "G");
            game.PassAround();
            game.Choose(ChoiceType.InsteadOfDestruction, "Regenerate", 0);
            Assert.That(mine.IsTapped, Is.False, "Nothing happens before everybody has decided.");
            game.Choose(ChoiceType.InsteadOfDestruction, "Destroy", 1);
            Assert.That((mine.IsTapped, other.IsTapped, game.State.Battlefield.Count(c => c.Name == "Hyena Umbra")), Is.EqualTo((true, false, 1)));
        }

        // ---------------------------------------------------------------- Numbers

        [Test]
        public void WhoeverMillsChoosesTheOrderAndMillsLess()
        {
            // Twice as many and four more: 3 x 2 + 4 is better for them than (3 + 4) x 2.
            var game = new TestGame().Main();
            game.Put(0, Real("Bruvac the Grandiloquent"));
            game.Put(0, Real("The Water Crystal"));
            game.Resolve(0, Sorcery("Target player mills three cards."), "G", At(1));
            Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo(10));
        }

        [TestCase(1, 2)] // 1 + 1 = 2, half of it is 1, and twice that is 2.
        [TestCase(2, 4)] // Half of 2 is 1, 1 + 1 = 2, and twice that is 4.
        [TestCase(3, 4)] // 3 + 1 = 4, half of it is 2, and twice that is 4.
        [TestCase(5, 6)] // 5 + 1 = 6, half of it is 3, and twice that is 6. Half of 5 first gives 2 + 1 = 3 and then 6, too.
        public void CountersAreHalvedWhenThatCostsLeast(int number, int result)
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Hardened Scales", "Doubling Season" }) game.Put(0, Real(name));
            game.Put(1, Real("Vorinclex, Monstrous Raider"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery($"Put {new[] { "", "a +1/+1 counter", "two +1/+1 counters", "three +1/+1 counters", "", "five +1/+1 counters" }[number]} on target creature you control."), "G", On(bear));
            Assert.That(bear.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(result));
        }

        [TestCase(false, 2)]
        [TestCase(true, 0)]
        public void OfUnwantedCountersThePlayerTakesAsFewAsPossible(bool hasVorinclex, int result)
        {
            // Twice as many because of one Vorinclex, and half as many because of the other. Half of 1 is nothing, and then there is nothing to double.
            var game = new TestGame().Main(1);
            game.Put(1, Real("Vorinclex, Monstrous Raider"));
            if (hasVorinclex) game.Put(0, Real("Vorinclex, Monstrous Raider"));
            var hydra = game.Put(0, Creature(5, 5));
            game.Resolve(1, Sorcery("Put a -1/-1 counter on target creature."), "G", On(hydra));
            game.Resolve(1, Sorcery("Target player gets a poison counter."), "G", At(0));
            game.Resolve(1, Sorcery("Put a stun counter on target creature."), "G", On(hydra));
            Assert.That((hydra.GetCounters(CounterType.MinusOneMinusOne), game.Player(0).PoisonCounters, hydra.GetCounters(CounterType.Stun)), Is.EqualTo((result, result, result)));
        }

        [Test]
        public void EnergyIsAddedBeforeItIsDoubled()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Izzet Generatorium"));
            game.Put(0, Real("Vorinclex, Monstrous Raider"));
            game.Resolve(0, Sorcery("You get {E}{E}."), "G");
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(6));
        }

        [Test]
        public void DoublingAgainAndAgainStopsBeforeTheNumberIsTooLarge()
        {
            var game = new TestGame().Main();
            foreach (var _ in new int[35]) game.Put(0, MockDecks.Card("More Life", "{G}", "Enchantment", "If you would gain life, you gain twice that much life instead."));
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            Assert.That(game.Player(0).Life, Is.GreaterThan(1_000_000));
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            Assert.That((game.Player(0).Life > 1_000_000, game.State.IsGameOver), Is.EqualTo((true, false)));
        }

        // ---------------------------------------------------------------- Tokens

        /// <summary>For example "Clue 1, Food 1, Treasure 2".</summary>
        private static string Tokens(TestGame game, int player = 0) =>
            string.Join(", ", game.Player(player).Battlefield.Where(c => c.IsToken).GroupBy(c => c.Name).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));

        [TestCase("Create a Treasure token.", "Clue 2, Food 2, Squirrel 6, Treasure 2")]
        [TestCase("Create a Food token.", "Clue 1, Food 1, Squirrel 4, Treasure 2")]
        public void AnotherTreasureComesBeforeOneOfEach(string text, string tokens)
        {
            // A Food makes no Treasure at first, so Xorn has to wait until Academy Manufactor has added one.
            var game = new TestGame().Main();
            foreach (var name in new[] { "Chatterfang, Squirrel General", "Academy Manufactor", "Xorn" }) game.Put(0, Real(name));
            game.Resolve(0, Sorcery(text), "G");
            Assert.That(Tokens(game), Is.EqualTo(tokens));
        }

        [TestCase("Create a 1/1 green Elf creature token.", "Angel 2")]
        [TestCase("Create a Treasure token.", "Angel 1, Treasure 1")]
        public void SquirrelsJoinBeforeTheyBecomeAngels(string text, string tokens)
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Divine Visitation", "Chatterfang, Squirrel General" }) game.Put(0, Real(name));
            game.Resolve(0, Sorcery(text), "G");
            Assert.That(Tokens(game), Is.EqualTo(tokens));
        }

        [Test]
        public void TheSoldierIsMultipliedToo()
        {
            var game = new TestGame().Main();
            game.Put(0, TwoFaced("Ojer Taq, Deepest Foundation"));
            foreach (var name in new[] { "Doubling Season", "Queen Allenal of Ruadach" }) game.Put(0, Real(name));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            Assert.That(Tokens(game), Is.EqualTo("Elf 6, Soldier 6"));
        }

        [TestCase(1, false, "Fish 1")]
        [TestCase(2, false, "Shark 1")]
        [TestCase(3, false, "Octopus 1")]
        [TestCase(3, true, "Angel 1")]
        public void AFishGrowsStepByStep(int level, bool hasVisitation, string tokens)
        {
            // Every effect that counts for what it has become is used, so in the end Divine Visitation always makes an Angel of it.
            var game = new TestGame().Main();
            var talent = game.Put(0, Real("Fisher's Talent"));
            if (hasVisitation) game.Put(0, Real("Divine Visitation"));
            for (var i = 1; i < level; i++)
            {
                game.GiveMana(0, "GUCC");
                game.Use(0, talent, $"Level {i + 1}");
                game.ResolveStack();
            }
            game.Resolve(0, Sorcery("Create a 1/1 blue Fish creature token."), "G");
            Assert.That(Tokens(game), Is.EqualTo(tokens));
        }
    }
}

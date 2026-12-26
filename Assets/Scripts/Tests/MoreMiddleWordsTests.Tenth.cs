using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Cards with mechanics of their own: tokens that become other tokens, choices as a card enters, and what permanents are.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Hoard => MockDecks.Card("Hoard", "{R}", "Instant", "Create two Treasure tokens.");
        private static CardDefinition Banquet => MockDecks.Card("Banquet", "{R}", "Instant", "Create a Food token and a Treasure token.");

        // ---------------------------------------------------------------- Tokens that become other tokens

        [Test]
        public void JinnieFayOffersCatsAndDogsForAnyTokens()
        {
            var game = Start();
            game.Put(0, Real("Jinnie Fay, Jetmir's Second"));
            game.Resolve(0, Hoard, "R");
            Assert.That(game.Options.Count, Is.EqualTo(3));
            game.Say("Dogs");
            var dogs = game.Named(0, "Dog");
            Assert.That((dogs.Count, game.Named(0, "Treasure").Count), Is.EqualTo((2, 0)));
            Assert.That(dogs.All(o => (o.Power, o.Toughness) == (3, 1) && o.HasKeyword(Keyword.Vigilance) && !o.Effective.HasType("Artifact") && o.Effective.Colors.Single() == ManaType.G), Is.True);
            game.Resolve(0, Hoard, "R");
            game.Say("Cats");
            Assert.That(game.Named(0, "Cat").All(o => (o.Power, o.Toughness) == (2, 2) && o.HasKeyword(Keyword.Haste)), Is.True);
            game.Resolve(0, Hoard, "R");
            game.Say("Treasure");
            Assert.That((game.Named(0, "Cat").Count, game.Named(0, "Treasure").Count), Is.EqualTo((2, 2)));
        }

        [Test]
        public void JinnieFayKeepsWhatElseTheEffectSays()
        {
            var game = Start();
            game.Put(0, Real("Jinnie Fay, Jetmir's Second"));
            game.Resolve(0, MockDecks.Card("Chest", "{R}", "Instant", "Create a tapped Treasure token."), "R");
            game.Say("Dog");
            Assert.That(game.Named(0, "Dog").Single().IsTapped, Is.True);
            game.Resolve(0, MockDecks.Card("Egg", "{R}", "Instant", "Incubate 3."), "R");
            game.Say("Cat");
            var cat = game.Named(0, "Cat").Single();
            Assert.That((Counters(cat), cat.Power, game.Named(0, "Incubator").Count), Is.EqualTo((3, 5, 0)));
            // Copies of something are tokens too.
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, MockDecks.Card("Mirror", "{R}", "Instant", "Create a token that's a copy of target creature you control. It gains haste."), "R", On(bear));
            game.Say("Dog");
            Assert.That((game.Named(0, "Dog").Count, game.Named(0, "Bear").Count, game.Named(0, "Dog").Last().HasKeyword(Keyword.Haste)), Is.EqualTo((2, 1, true)));
        }

        [Test]
        public void JinnieFayCountsEveryTokenThatWouldBeCreated()
        {
            var game = Start();
            game.Put(0, Real("Jinnie Fay, Jetmir's Second"));
            game.Put(0, Real("Parallel Lives"));
            game.Resolve(0, Banquet, "R");
            game.Say("Dogs");
            Assert.That((game.Named(0, "Dog").Count, game.State.PendingChoice == null), Is.EqualTo((4, true)), "two different tokens, and twice that many");
            game.Put(1, MockDecks.Card("Chest", "{0}", "Artifact", "{0}: Create a Treasure token."));
            game.Use(0, game.Put(0, MockDecks.Card("Chest", "{0}", "Artifact", "{0}: Target player creates a Treasure token.")), "Target player", At(1));
            game.ResolveStack();
            Assert.That((game.Named(1, "Treasure").Count, game.Named(1, "Dog").Count), Is.EqualTo((1, 0)), "only what its controller creates");
        }

        [Test]
        public void EsixCopiesACreatureInsteadOfTheFirstTokensOfYourTurn()
        {
            var game = Start();
            var esix = game.Put(0, Real("Esix, Fractal Bloom"));
            var theirs = game.Put(1, Creature("Giant", "{4}{R}", 5, 5, "Giant"));
            game.Resolve(0, Banquet, "R");
            Assert.That(game.Options.Any(o => o.Contains("Esix")), Is.False);
            game.Say("Giant");
            var giants = game.Named(0, "Giant");
            Assert.That((giants.Count, giants.All(o => o.IsToken && o.Power == 5), theirs.ControllerId), Is.EqualTo((2, true, 1)), "both kinds of token at once");
            game.Resolve(0, Hoard, "R");
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Treasure").Count), Is.EqualTo((true, 2)), "only the first time each turn");
            // Not in the turns of others, and again in the next one of its controller.
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var chest = game.Put(0, MockDecks.Card("Chest", "{0}", "Artifact", "{0}: Create a Food token."));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Use(0, chest, "Food");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Food").Count), Is.EqualTo((true, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, chest, "Food");
            game.ResolveStack();
            game.Choose(game.Options.Count - 1);
            Assert.That(game.Named(0, "Food").Count, Is.EqualTo(2));
            game.Use(0, chest, "Food");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Food").Count, esix.Zone), Is.EqualTo((true, 3, ZoneType.Battlefield)), "whoever declines is not asked again");
        }

        /// <summary>
        /// "Once the chosen effect has been applied, this process is repeated (taking into account only replacement or prevention effects that would
        /// now be applicable)" (616.1f), so what makes Angels of creatures also does that with what Treasures have become.
        /// </summary>
        [TestCase("Esix, Fractal Bloom", "Copy Giant", "Angel", 2)]
        [TestCase("Esix, Fractal Bloom", "Create 2 Treasure", "Treasure", 2)]
        [TestCase("Jinnie Fay, Jetmir's Second", "Create 2 Angel", "Angel", 2)]
        [TestCase("Jinnie Fay, Jetmir's Second", "Create 2 Treasure", "Treasure", 2)]
        public void WhatTokensBecomeCanBecomeSomethingElse(string name, string answer, string token, int count)
        {
            var game = Start();
            game.Put(0, Real(name));
            game.Put(0, Real("Divine Visitation"));
            game.Put(1, Creature("Giant", "{4}{R}", 5, 5, "Giant"));
            game.Resolve(0, Hoard, "R");
            game.Say(answer);
            Assert.That((game.State.PendingChoice == null, game.Named(0, token).Count, game.State.Battlefield.Count(o => o.IsToken)), Is.EqualTo((true, count, count)));
        }

        [TestCase("Cat", 2)]
        [TestCase("Dog", 2)]
        [TestCase("Angel", 2)]
        public void EachEffectCountsOnceForTheSameTokens(string token, int count)
        {
            // The creatures are Angels first, and Cats or Dogs after that. Then the Visitation has had its turn (614.5).
            var game = Start();
            game.Put(0, Real("Jinnie Fay, Jetmir's Second"));
            game.Put(0, Real("Divine Visitation"));
            game.Resolve(0, MockDecks.Card("Call", "{R}", "Sorcery", "Create two 1/1 white Soldier creature tokens."), "R");
            game.Say(token);
            Assert.That((game.Named(0, token).Count, game.State.Battlefield.Count(o => o.IsToken)), Is.EqualTo((count, count)));
        }

        [Test]
        public void EsixCopiesWhatEverythingElseWouldAdd()
        {
            // Two Treasures and two Squirrels are four tokens, and then twice as many.
            var game = Start();
            foreach (var name in new[] { "Esix, Fractal Bloom", "Chatterfang, Squirrel General", "Parallel Lives" }) game.Put(0, Real(name));
            game.Put(1, Creature("Giant", "{4}{R}", 5, 5, "Giant"));
            game.Resolve(0, Hoard, "R");
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("8 tokens"));
            game.Say("Giant");
            Assert.That((game.Named(0, "Giant").Count, game.State.Battlefield.Count(o => o.IsToken)), Is.EqualTo((8, 8)));
        }

        [Test]
        public void EsixThatComesAfterTheFirstTokenHasToWait()
        {
            var game = Start();
            game.Resolve(0, Hoard, "R");
            game.Put(0, Real("Esix, Fractal Bloom"));
            game.Put(0, TestGame.Bear);
            game.Resolve(0, Hoard, "R");
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Treasure").Count), Is.EqualTo((true, 4)));
        }

        [Test]
        public void MoonlitMeditationCopiesTheEnchantedPermanentOnceEachTurn()
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            game.Resolve(0, Real("Moonlit Meditation"), "UUU", On(rock));
            game.Resolve(0, Hoard, "R");
            game.Say("Copy Rock");
            Assert.That((game.Named(0, "Rock").Count, game.Named(0, "Treasure").Count), Is.EqualTo((3, 0)));
            game.Resolve(0, Hoard, "R");
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(2));
            // Each turn, and not only each of yours.
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var chest = game.Put(0, MockDecks.Card("Chest", "{0}", "Artifact", "{0}: Create a Food token."));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Use(0, chest, "Food");
            game.ResolveStack();
            game.Say("Copy Rock");
            Assert.That((game.Named(0, "Rock").Count, game.Named(0, "Food").Count), Is.EqualTo((4, 0)));
        }

        [TestCase("Copy Rock", 3, 0)]
        [TestCase("Create 2 Treasure tokens", 1, 2)]
        public void NobodyIsAskedAboutACopyOfWhatIsCreatedAnyway(string answer, int rocks, int treasures)
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            foreach (var _ in new[] { 1, 2 }) game.Resolve(0, Real("Moonlit Meditation"), "UUU", On(rock));
            game.Resolve(0, Hoard, "R");
            game.Say(answer);
            // Two tokens copying Rock instead of two tokens copying Rock is no choice, but the other Aura still is one after a no.
            if (treasures > 0) game.Say(answer);
            Assert.That((game.Named(0, "Rock").Count, game.Named(0, "Treasure").Count, game.State.PendingChoice == null), Is.EqualTo((rocks, treasures, true)));
        }

        [Test]
        public void ACopyOfATreasureIsATreasure()
        {
            var game = Start();
            game.Resolve(0, Hoard, "R");
            game.Resolve(0, Real("Moonlit Meditation"), "UUU", On(game.Named(0, "Treasure")[0]));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Hoard, "R");
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Treasure").Count), Is.EqualTo((true, 4)));
        }

        /// <summary>The Zombies come along with something that is replaced. Whoever creates them is asked right after that, also when Kalitas is gone by then.</summary>
        [TestCase(true, 1, 1)]
        [TestCase(false, 0, 2)]
        public void TokensOfAReplacementEffectCanBeOthersToo(bool copies, int rocks, int zombies)
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            game.Resolve(0, Real("Moonlit Meditation"), "UUU", On(rock));
            var kalitas = game.Put(0, Real("Kalitas, Traitor of Ghet"));
            var theirs = Enumerable.Range(0, 2).Select(_ => game.Put(1, TestGame.Bear)).ToList();
            game.Resolve(0, MockDecks.Card("End", "{B}", "Sorcery", "Destroy all creatures. You gain 1 life for each creature you control."), "B");
            game.Choose(copies ? 0 : game.Options.Count - 1);
            Assert.That((game.Named(0, "Rock").Count - 1, game.Named(0, "Zombie").Count, game.State.PendingChoice == null), Is.EqualTo((rocks, zombies, true)));
            Assert.That((kalitas.Zone, theirs.All(o => o.Zone == ZoneType.Exile)), Is.EqualTo((ZoneType.Graveyard, true)));
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + zombies), "They are there before the next sentence.");
        }

        [Test]
        public void InklingsCanBeCopiesOfSomethingElse()
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            game.Resolve(0, Real("Moonlit Meditation"), "UUU", On(rock));
            game.Main(1);
            game.Fight(game.Put(1, Creature("Giant", "{4}{R}", 3, 3, "Giant")), At(0));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Cast(0, Real("Inkshield"), "WBCCC");
            game.ResolveStack();
            game.PassAround();
            game.Say("Copy Rock");
            Assert.That((game.Player(0).Life, game.Named(0, "Rock").Count, game.Named(0, "Inkling").Count), Is.EqualTo((40, 4, 0)));
        }

        [Test]
        public void MirrormindCrownOnlyWorksWhileItIsAttached()
        {
            var game = Start();
            var crown = game.Put(0, Real("Mirrormind Crown"));
            // X is 0 for the copies, and counters are not copied.
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1));
            Add(game, hydra, CounterType.PlusOnePlusOne, 4);
            game.Resolve(0, Hoard, "R");
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Treasure").Count), Is.EqualTo((true, 2)), "it is not attached");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CC");
            game.Use(0, crown, "Equip", On(hydra));
            game.PassAround();
            game.Resolve(0, Hoard, "R");
            game.Say("Copy Hydra");
            var copies = game.Named(0, "Hydra").Where(o => o != hydra).ToList();
            Assert.That((copies.Count, copies.All(o => (o.Power, Counters(o)) == (1, 0)), hydra.Power), Is.EqualTo((2, true, 5)));
        }

        [Test]
        public void DraconicVisitorTurnsArtifactTokensIntoDragons()
        {
            var game = Start();
            game.Put(0, Real("Draconic Visitor"));
            game.Resolve(0, Hoard, "R");
            var dragons = game.Named(0, "Dragon");
            Assert.That((dragons.Count, dragons.All(o => (o.Power, o.Toughness) == (5, 5) && o.HasKeyword(Keyword.Flying) && !o.Effective.HasType("Artifact")), game.State.PendingChoice == null), Is.EqualTo((2, true, true)));
            game.Resolve(0, MockDecks.Card("Call", "{R}", "Instant", "Create a 1/1 white Soldier creature token and a 1/1 colorless Thopter artifact creature token with flying."), "R");
            Assert.That((game.Named(0, "Soldier").Count, game.Named(0, "Thopter").Count, game.Named(0, "Dragon").Count), Is.EqualTo((1, 0, 3)));
        }

        [Test]
        public void TokensThatAreCreatedTogetherEnterTogether()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Watcher", "{G}", "Enchantment", "Whenever one or more tokens enter under your control, draw a card."));
            game.Resolve(0, Banquet, "R");
            game.ResolveStack();
            Assert.That((game.Named(0, "Food").Count, game.Named(0, "Treasure").Count, game.Player(0).Hand.Count), Is.EqualTo((1, 1, 1)));
            // The Angels also take the place of what another card adds.
            game.Put(0, Real("Divine Visitation"));
            game.Put(0, Real("Chatterfang, Squirrel General"));
            game.Resolve(0, Hoard, "R");
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Angel").Count, game.Named(0, "Squirrel").Count), Is.EqualTo((3, 2, 0)));
        }
    }
}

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
    /// <summary>The same as <see cref="RulingTests"/>, for the cards that follow in the list of the most played ones.</summary>
    public sealed class WiderRulingTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Back(string name) => RealTwoFacedCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Legend(int power) => RealCards.Card("Old Legend", "{2}{G}", "Legendary Creature — Bear", "", power.ToString(), power.ToString());

        private static void EmptyHand(TestGame game, int player)
        {
            foreach (var card in game.Player(player).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
        }

        // ---------------------------------------------------------------- Copies

        [TestCase(false, 1)]
        [TestCase(true, 0)]
        public void HelmOfTheHostCopiesOnlyWhatIsThere(bool isGone, int copies)
        {
            var game = new TestGame().Main();
            var (helm, bear) = (game.Put(0, Real("Helm of the Host")), game.Put(0, Legend(2)));
            Effects(game).Attach(helm.InstanceId, bear.InstanceId);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.Engine.MoveCard(isGone ? bear : helm, ZoneType.Graveyard);
            game.ResolveStack();
            var made = game.Named(0, "Old Legend").Where(c => c.IsToken).ToList();
            Assert.That(made.Count, Is.EqualTo(copies));
            if (copies > 0) Assert.That((made[0].HasKeyword(Keyword.Haste), made[0].Effective.HasType("Legendary"), bear.Zone), Is.EqualTo((true, false, ZoneType.Battlefield)));
        }

        [Test]
        public void EternalizedFanaticIsABlackZombieWithoutAManaCost()
        {
            var game = new TestGame().Main();
            var fanatic = game.Put(0, Real("Fanatic of Rhonas"), ZoneType.Graveyard);
            game.GiveMana(0, "GGCC");
            game.Use(0, fanatic, "Eternalize");
            Assert.That(fanatic.Zone, Is.EqualTo(ZoneType.Exile));
            game.ResolveStack();
            var token = game.Named(0, "Fanatic of Rhonas").Single();
            Assert.That((token.Power, token.Toughness, token.ManaValue, token.Effective.HasType("Zombie"), token.Effective.HasType("Snake")), Is.EqualTo((4, 4, 0, true, true)));
            Assert.That(token.Effective.Colors, Is.EquivalentTo(new[] { ManaType.B }));
        }

        [Test]
        public void CursedMirrorIsAMirrorAgainNextTurn()
        {
            var game = new TestGame().Main();
            game.Put(1, Creature(3, 3, "When this creature enters, you gain 3 life."));
            var mirror = game.Cast(0, Real("Cursed Mirror"), "RCC");
            game.PassAround();
            game.Say("Beast");
            game.ResolveStack();
            Assert.That((mirror.IsCreature, mirror.HasKeyword(Keyword.Haste), game.Player(0).Life, mirror.Effective.Activated.Count()), Is.EqualTo((true, true, 43, 0)));
            game.Main(1);
            Assert.That((mirror.Name, mirror.IsCreature), Is.EqualTo(("Cursed Mirror", false)));
        }

        [Test]
        public void ThespiansStageAsDarkDepthsHasNoIce()
        {
            var game = new TestGame().Main();
            var (stage, depths) = (game.Put(0, Real("Thespian's Stage")), game.Put(0, Real("Dark Depths")));
            Effects(game).AddCounters(depths.InstanceId, "ice", 10);
            game.GiveMana(0, "CC");
            game.Use(0, stage, "becomes a copy", On(depths));
            game.PassAround();
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Dark Depths")));
            game.ResolveStack();
            Assert.That(game.Named(0, "Marit Lage").Count, Is.LessThanOrEqualTo(1));
            Assert.That(game.State.Cards.Count(c => c.Name == "Dark Depths" && c.Zone == ZoneType.Battlefield), Is.LessThanOrEqualTo(1));
        }

        [TestCase(false, 2)]
        [TestCase(true, 0)]
        public void SawInHalfNeedsTheCreatureToDie(bool isExiled, int tokens)
        {
            var game = new TestGame().Main();
            if (isExiled) game.Put(0, Real("Leyline of the Void"));
            var beast = game.Put(1, Creature(5, 4));
            game.Resolve(0, Real("Saw in Half"), "BCC", On(beast));
            game.ResolveStack();
            var made = game.Player(1).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(made.Select(c => (c.Power, c.Toughness)), Is.EqualTo(Enumerable.Repeat((3, 2), tokens)));
        }

        [Test]
        public void SawInHalfForgetsWhatDefinesThePower()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 5; i++) game.Put(1, Forest);
            var beast = game.Put(1, RealCards.Card("Land Counter", "{G}", "Creature — Elemental", "Land Counter's power and toughness are each equal to the number of lands you control.", "*", "*"));
            game.Resolve(0, Real("Saw in Half"), "BCC", On(beast));
            for (var i = 0; i < 5; i++) game.Put(1, Forest);
            var made = game.Player(1).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(made.Select(c => (c.Power, c.Toughness)), Is.EqualTo(new[] { (3, 3), (3, 3) }));
        }

        [Test]
        public void TheCopyOfReflectionsOfLittjaraIsAToken()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Reflections of Littjara"), "UCCCC");
            game.PassAround();
            game.Say("Bear");
            game.Cast(0, Bear, "GG");
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Select(c => c.IsToken), Is.EquivalentTo(new[] { true, false }));
        }

        [Test]
        public void NarsetsReversalReturnsWhatCannotBeCountered()
        {
            var game = new TestGame().Main();
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", At(1));
            game.Pass();
            game.Cast(1, Real("Narset's Reversal"), "UU", On(bolt));
            game.PassAround();
            game.Choose(game.Options.IndexOf(game.Player(0).Name));
            game.ResolveStack();
            Assert.That((bolt.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Hand, 37, 40)));
        }

        [Test]
        public void SpringheartNantukoMakesAnInsectWhenNothingIsPaid()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var nantuko = game.Put(0, Real("Springheart Nantuko"));
            game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, game.Player(0).Hand.Last().InstanceId));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null, "It is not attached to anything.");
            Assert.That((game.Named(0, "Insect").Count, game.Named(0, "Bear").Count), Is.EqualTo((1, 1)));
        }

        // ---------------------------------------------------------------- What looks at creatures

        [Test]
        public void SelvalaComparesWithTheOthers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Selvala, Heart of the Wilds"));
            game.Put(2, Creature(4, 4));
            var cards = game.Player(1).Hand.Count;
            game.Main(1);
            cards = game.Player(1).Hand.Count;
            game.Cast(1, Creature(4, 4), "G");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.Player(1).Hand.Count), Is.EqualTo(((ChoiceRequest)null, cards)));
            game.Cast(1, Creature(5, 5), "G");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice?.PlayerId, Is.EqualTo(1), "Its controller may draw.");
            game.Say("Yes");
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(cards + 1));
        }

        [Test]
        public void SelvalaKnowsThePowerOfACreatureThatIsGone()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Selvala, Heart of the Wilds"));
            var cards = game.Player(0).Hand.Count;
            var beast = game.Resolve(0, Creature(5, 5), "G");
            game.Engine.MoveCard(beast, ZoneType.Graveyard);
            game.ResolveStack();
            game.Say("Yes");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [Test]
        public void DauthiVoidwalkerDoesNotExileTokens()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dauthi Voidwalker"));
            game.Put(1, Enchantment("Whenever a creature dies, you gain 1 life."));
            var bear = game.Put(1, Bear);
            Effects(game).CreateTokens(1, Creature(1, 1), 1, false);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.GetCounters("void"), game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 1, 42)), "The token and the Voidwalker died.");
        }

        [Test]
        public void KutzilComparesWithTheBasePower()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kutzil, Malamet Exemplar"));
            var (small, large) = (game.Put(0, Creature(2, 2)), game.Put(0, Creature(1, 1)));
            game.Resolve(0, Instant("Target creature has base power and toughness 5/5 until end of turn."), "G", On(small));
            var cards = game.Player(0).Hand.Count;
            game.Attack((small, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
            Effects(game).AddCounters(large.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Main(0);
            cards = game.Player(0).Hand.Count;
            game.Attack((small, At(1)), (large, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1), "Once, for the one with a counter.");
        }

        [Test]
        public void ElementalBondLooksAsTheCreatureEnters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Elemental Bond"));
            var cards = game.Player(0).Hand.Count;
            var pump = game.Put(0, Enchantment("Creatures you control get +1/+1."));
            var bear = game.Resolve(0, Bear, "GG");
            game.Engine.MoveCard(pump, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, bear.Power), Is.EqualTo((cards + 1, 2)));
        }

        [Test]
        public void SharedAnimosityCountsCreaturesAndNotTypes()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Shared Animosity"));
            CardDefinition Of(string types, string text = "") => RealCards.Card(types, "{G}", "Creature — " + types, text, "1", "1");
            var team = new[] { Of("Elf Shaman"), Of("Elf Warrior"), Of("Goblin Shaman"), Of("Elemental"), Of("Shapeshifter", "Changeling") }.Select(c => game.Put(0, c)).ToList();
            game.Attack(team.Select(c => (c, At(1))).ToArray());
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(team.Select(c => c.Power - 1), Is.EqualTo(new[] { 3, 2, 2, 1, 4 }));
        }

        [Test]
        public void GoreclawLooksAtThePowerInTheHand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Goreclaw, Terror of Qal Sisma"));
            var hydra = game.Put(0, MockDecks.Creature("Hydra", "{4}{G}", "Hydra", 3, 3, "This creature enters with three +1/+1 counters on it."), ZoneType.Hand);
            var beast = game.Put(0, MockDecks.Creature("Big", "{4}{G}", "Beast", 4, 4), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.AssertRejected(new CastSpell(0, hydra.InstanceId), "");
            game.Submit(new CastSpell(0, beast.InstanceId));
        }

        // ---------------------------------------------------------------- Everybody at once

        [Test]
        public void MarauderCanBeTheOnlyOneToGo()
        {
            var game = new TestGame().Main();
            Effects(game).CreateTokens(0, Creature(1, 1), 1, false);
            var theirs = new[] { game.Put(1, Creature(1, 1)), game.Put(1, Creature(2, 2)) };
            var marauder = game.Resolve(0, Real("Accursed Marauder"), "BC");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            game.ResolveStack();
            Assert.That((marauder.Zone, game.Player(0).Battlefield.Count, theirs.Count(c => c.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Graveyard, 1, 1)));
        }

        [Test]
        public void PlaguecrafterMakesOnlyThoseWithoutACreatureDiscard()
        {
            var game = new TestGame().Main();
            game.Put(1, Bear);
            var before = Enumerable.Range(0, 4).Select(i => game.Player(i).Hand.Count).ToList();
            game.Resolve(0, Real("Plaguecrafter"), "BCC");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(Enumerable.Range(0, 4).Select(i => before[i] - game.Player(i).Hand.Count), Is.EqualTo(new[] { 0, 0, 1, 1 }));
        }

        [Test]
        public void MassacreWurmSeesWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Massacre Wurm"));
            game.Put(1, Bear);
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void LivingDeathReturnsOnlyWhatWasInGraveyards()
        {
            var game = new TestGame().Main();
            var (old, living) = (game.Put(1, Creature(1, 1), ZoneType.Graveyard), game.Put(1, Creature(2, 2)));
            game.Put(0, Enchantment("If a card would be put into an opponent's graveyard from anywhere, exile it instead."));
            game.Resolve(0, Real("Living Death"), "BBCCC");
            game.ResolveStack();
            Assert.That((old.Zone, living.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void EnduringVitalityComesBackWithoutCreatureTypes()
        {
            var game = new TestGame().Main();
            var elk = game.Put(0, Real("Enduring Vitality"));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(elk));
            game.ResolveStack();
            Assert.That((elk.Zone, elk.IsCreature, elk.Effective.HasType("Elk"), elk.Effective.HasType("Enchantment")), Is.EqualTo((ZoneType.Battlefield, false, false, true)));
            game.Resolve(0, Sorcery("Destroy target enchantment."), "G", On(elk));
            game.ResolveStack();
            Assert.That(elk.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Cards and life

        [Test]
        public void ValakutAwakeningWithNothingDrawsOne()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Resolve(0, Back("Valakut Awakening"), "RCC");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [TestCase(1, 0)]
        [TestCase(3, 1)]
        public void VeilOfSummerDrawsOneCardAtMost(int spells, int drawn)
        {
            var game = new TestGame().Main(1);
            for (var i = 0; i < spells; i++) game.Resolve(1, i == 0 ? Sorcery("You gain 1 life.") : TestCards.Sorcery("You gain 1 life.", "{U}"), i == 0 ? "G" : "U");
            var cards = game.Player(0).Hand.Count;
            game.Pass(); game.Pass(); game.Pass();
            game.Cast(0, Real("Veil of Summer"), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + drawn));
        }

        [Test]
        public void NecropotenceGivesTheCardAlsoWhenItIsGone()
        {
            var game = new TestGame().Main();
            var necro = game.Put(0, Real("Necropotence"));
            var cards = game.Player(0).Hand.Count;
            game.Use(0, necro, "Pay 1 life");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
            game.Resolve(0, Sorcery("Discard a card."), "G");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Graveyard.Count(c => c.Name != "Sorcery: Discard a card."), Is.EqualTo(0), "It was exiled.");
            game.Engine.MoveCard(necro, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void ConsecratedSphinxesFeedEachOtherUntilSomebodyStops()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Consecrated Sphinx"));
            game.Put(1, Real("Consecrated Sphinx"));
            var cards = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Resolve(0, Sorcery("Draw a card."), "G");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice?.PlayerId, Is.EqualTo(1));
            game.Say("Yes");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice?.PlayerId, Is.EqualTo(0));
            game.Say("No");
            game.ResolveStack();
            game.Say("No");
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((cards.Item1 + 1, cards.Item2 + 2)));
        }

        [Test]
        public void TormentOfHailfireAsksEachTimeAgain()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 2);
            EmptyHand(game, 3);
            var hand = game.Player(1).Hand.Count;
            var card = game.Put(0, Real("Torment of Hailfire"), ZoneType.Hand);
            game.GiveMana(0, "BBCC");
            game.Submit(new CastSpell(0, card.InstanceId, x: 2));
            game.PassAround();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++) game.Choose(game.Options.FindIndex(o => o.Contains("iscard")) is var at && at >= 0 ? at : 0);
            Assert.That(new[] { game.Player(1).Life, game.Player(2).Life, game.Player(3).Life }, Is.EqualTo(new[] { 40, 34, 34 }));
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand - 2));
        }

        [Test]
        public void HowlingMineLooksTwice()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, Real("Howling Mine"));
            game.AdvanceTo(TurnStep.Draw, 1);
            var cards = game.Player(1).Hand.Count;
            Effects(game).SetTapped(mine.InstanceId, true);
            game.ResolveStack();
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void ArchivistOfOghmaTriggersForASearchThatFindsNothing()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Archivist of Oghma"));
            var cards = game.Player(0).Hand.Count;
            game.Resolve(1, Sorcery("Search your library for a basic land card, put it onto the battlefield tapped, then shuffle."), "G");
            if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((41, cards + 1)));
        }

        [TestCase(2, 2, 1)]
        [TestCase(1, 3, 0)]
        public void MangaraCountsWhoAttacksYou(int onYou, int onOthers, int drawn)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Mangara, the Diplomat"));
            var team = Enumerable.Range(0, onYou + onOthers).Select(_ => game.Put(1, Creature(1, 1))).ToList();
            var cards = game.Player(0).Hand.Count;
            game.Attack(team.Select((c, i) => (c, At(i < onYou ? 0 : 2))).ToArray());
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + drawn));
        }

        // ---------------------------------------------------------------- Spells

        [Test]
        public void MindbreakTrapNeedsThreeSpellsOfOneOpponent()
        {
            var game = new TestGame().Main(1);
            var trap = game.Put(0, Real("Mindbreak Trap"), ZoneType.Hand);
            CastSpell Free(CardInstance spell) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().FirstOrDefault(a => a.CardId == trap.InstanceId);
            for (var i = 0; i < 3; i++)
            {
                var spell = game.Cast(1, Sorcery("This spell can't be countered.\nYou gain 5 life."), "G");
                game.Pass(); game.Pass(); game.Pass();
                Assert.That(Free(spell) != null, Is.EqualTo(i == 2), "Spell " + (i + 1));
                if (i < 2) { game.Pass(); game.ResolveStack(); }
                else
                {
                    game.Submit(new CastSpell(0, trap.InstanceId, targets: new[] { On(spell) }, option: Free(spell).Option));
                    game.ResolveStack();
                    Assert.That((spell.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 50)));
                }
            }
        }

        [Test]
        public void TibaltsTrickeryStillGivesACardForASpellThatCannotBeCountered()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Sorcery("This spell can't be countered.\nYou gain 5 life."), "G");
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Creature(3, 3));
            game.Cast(0, Real("Tibalt's Trickery"), "RC", On(spell));
            game.PassAround();
            game.Say("Cast");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Battlefield.Count(c => c.Power == 3), spell.Zone), Is.EqualTo((45, 1, ZoneType.Graveyard)));
        }

        [Test]
        public void CullingRitualGivesAnyMixture()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(1, Bear);
            game.Put(1, MockDecks.Creature("Stone Bear", "{G}", "Bear", 2, 2, "Indestructible"));
            game.Resolve(0, Real("Culling Ritual"), "BGCC");
            game.ResolveStack();
            for (var i = 0; game.State.PendingChoice != null; i++) game.Choose(i == 0 ? 0 : game.Options.Count - 1);
            var pool = game.Player(0).ManaPool;
            Assert.That((pool.Total, pool[ManaType.B], pool[ManaType.G]), Is.EqualTo((3, 1, 2)).Or.EqualTo((3, 2, 1)));
        }

        [Test]
        public void BridgeworksBattleNeedsOnlyYourOwnCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Back("Bridgeworks Battle"), "GCC", On(bear));
            Assert.That((bear.Power, bear.DamageMarked), Is.EqualTo((4, 0)));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void ArchdruidsCharmWithOneCreatureGone(int gone)
        {
            var game = new TestGame().Main();
            var pair = new[] { game.Put(0, Creature(2, 2)), game.Put(1, Creature(1, 5)) };
            var charm = game.Put(0, Real("Archdruid's Charm"), ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, charm.InstanceId, targets: new[] { On(pair[0]), On(pair[1]) }, modes: new[] { 1 }));
            game.Engine.MoveCard(pair[gone], ZoneType.Hand);
            game.ResolveStack();
            Assert.That((pair[0].GetCounters(CounterType.PlusOnePlusOne), pair[1].DamageMarked), Is.EqualTo((gone == 0 ? 0 : 1, 0)));
        }

        [Test]
        public void MazeOfIthUntapsYourAttackerAfterTheDamage()
        {
            var game = new TestGame().Main();
            var maze = game.Put(0, Real("Maze of Ith"));
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.Use(0, maze, "Untap target attacking creature", On(bear));
            game.ResolveStack();
            Assert.That((bear.IsTapped, game.Player(1).Life), Is.EqualTo((false, 38)));
        }

        [Test]
        public void MayhemDevilIgnoresTheLegendRule()
        {
            var game = new TestGame().Main();
            var devil = game.Put(0, Real("Mayhem Devil"));
            game.Put(0, Legend(2));
            game.Resolve(0, Legend(2), "GCC");
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.State.Stack.Count, game.Named(0, "Old Legend").Count), Is.EqualTo((0, 1)));
            game.Resolve(0, Sorcery("Each player sacrifices a creature with power 3."), "G");
            Assert.That(devil.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.State.PendingChoice != null || game.State.Stack.Count == 1, Is.True, "Its own sacrifice counts.");
        }

        [Test]
        public void MarionetteApprenticeGetsNoServoAndCounterBoth()
        {
            var game = new TestGame().Main();
            var apprentice = game.Resolve(0, Real("Marionette Apprentice"), "BC");
            game.Engine.MoveCard(apprentice, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.Named(0, "Servo").Count), Is.EqualTo(((ChoiceRequest)null, 1)), "The counter cannot be put on it.");
        }

        [Test]
        public void ConduitOfWorldsNeedsATurnWithoutSpells()
        {
            var game = new TestGame().Main();
            var conduit = game.Put(0, Real("Conduit of Worlds"));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "GGG");
            game.Use(0, conduit, "Choose target nonland", On(bear));
            game.PassAround();
            game.Say("Cast");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            var more = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, more.InstanceId), "");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void UnbreakableFormationCountsWhereItWasCast(bool isYourMain)
        {
            var game = new TestGame().Main(isYourMain ? 0 : 1);
            var bear = game.Put(0, Bear);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Cast(0, Real("Unbreakable Formation"), "WCC");
            game.ResolveStack();
            Assert.That((bear.HasKeyword(Keyword.Indestructible), bear.HasKeyword(Keyword.Vigilance), bear.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((true, isYourMain, isYourMain ? 1 : 0)));
        }

        // ---------------------------------------------------------------- Lands

        [Test]
        public void DemolitionFieldHelpsBothAlsoWhenTheLandSurvives()
        {
            var game = new TestGame().Main();
            var field = game.Put(0, Real("Demolition Field"));
            var land = game.Put(1, MockDecks.Card("Stone Land", "", "Land", "Indestructible\n{T}: Add {C}."));
            game.PutOnTop(0, Forest);
            game.PutOnTop(1, Forest);
            game.GiveMana(0, "CC");
            game.Use(0, field, "Sacrifice", On(land));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((land.Zone, game.Named(0, "Forest").Count, game.Named(1, "Forest").Count), Is.EqualTo((ZoneType.Battlefield, 1, 1)));
        }

        [Test]
        public void KnightOfTheWhiteOrchidLooksTwice()
        {
            var game = new TestGame().Main();
            var land = game.Put(1, Forest);
            game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.Resolve(0, Real("Knight of the White Orchid"), "WW");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Engine.MoveCard(land, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.Named(0, "Plains").Count), Is.EqualTo(((ChoiceRequest)null, 0)));
        }

        [Test]
        public void WindbriskHeightsCountsDifferentCreaturesThatWereDeclared()
        {
            var game = new TestGame().Main();
            var heights = game.Put(0, Real("Windbrisk Heights"));
            var team = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            game.Attack(team.Select(c => (c, At(1))).ToArray());
            Effects(game).CreateTokens(0, Creature(1, 1), 1, true);
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "W");
            game.Use(0, heights, "You may play");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void TalonGatesMustStillBeInTheHand()
        {
            var game = new TestGame().Main();
            var gates = game.Put(0, Real("Talon Gates of Madara"), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Use(0, gates, "from your hand onto the battlefield");
            game.Engine.MoveCard(gates, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(gates.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void NestingGroundsMovesAnyCounterToAnything()
        {
            var game = new TestGame().Main();
            var grounds = game.Put(0, Real("Nesting Grounds"));
            var (bear, land) = (game.Put(0, Bear), game.Put(1, Forest));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).AddCounters(bear.InstanceId, "flying", 1);
            game.GiveMana(0, "C");
            game.Use(0, grounds, "Move a counter", On(bear), On(land));
            game.PassAround();
            game.Say("flying");
            Assert.That((bear.GetCounters("flying"), land.GetCounters("flying"), land.HasKeyword(Keyword.Flying), bear.Power), Is.EqualTo((0, 1, true, 3)));
        }

        [Test]
        public void MirarisWakeAddsOneOfTheProducedMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mirari's Wake"));
            var land = game.Put(0, MockDecks.Card("Triple Land", "", "Land", "{T}: Add {C}{C}{G}."));
            game.Submit(new TapForMana(0, land.InstanceId, 0));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- What a permanent becomes

        [Test]
        public void DarksteelMutationKeepsALegendAndWhatItGetsLater()
        {
            var game = new TestGame().Main();
            var legend = game.Put(1, RealCards.Card("Old Legend", "{2}{G}", "Legendary Creature — Bear", "Flying", "4", "4"));
            game.Resolve(0, Instant("Target creature gets +1/+1 and gains trample until end of turn."), "G", On(legend));
            game.Resolve(0, Real("Darksteel Mutation"), "WC", On(legend));
            Assert.That((legend.Power, legend.Toughness, legend.HasKeyword(Keyword.Flying), legend.HasKeyword(Keyword.Trample), legend.HasKeyword(Keyword.Indestructible)), Is.EqualTo((1, 2, false, false, true)));
            Assert.That((legend.Effective.HasType("Legendary"), legend.Effective.HasType("Artifact"), legend.Effective.HasType("Insect"), legend.Effective.HasType("Bear")), Is.EqualTo((true, true, true, false)));
            game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", On(legend));
            Assert.That(legend.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void ImprisonedInTheMoonMakesALandOfAnything()
        {
            var game = new TestGame().Main();
            var walker = game.Put(1, Planeswalker(4, "+1: You gain 1 life."));
            game.Resolve(0, Real("Imprisoned in the Moon"), "UCC", On(walker));
            Assert.That((walker.Effective.HasType("Land"), walker.Effective.HasType("Planeswalker"), walker.Effective.Colors.Count(), walker.Effective.Activated.Count()), Is.EqualTo((true, false, 0, 0)));
            game.Resolve(0, TestCards.LightningBolt, "R", At(1));
            Assert.That(walker.Zone, Is.EqualTo(ZoneType.Battlefield), "Its loyalty no longer matters.");
        }

        [Test]
        public void ChasmSkulkerCountsWhatItHadBefore()
        {
            var game = new TestGame().Main();
            var squid = game.Put(0, Real("Chasm Skulker"));
            Effects(game).AddCounters(squid.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Resolve(0, Sorcery("Put three -1/-1 counters on target creature."), "G", On(squid));
            game.ResolveStack();
            Assert.That((squid.Zone, game.Named(0, "Squid").Count), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void WhipOfErebosExilesInsteadOfAnythingElse()
        {
            var game = new TestGame().Main();
            var whip = game.Put(0, Real("Whip of Erebos"));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "BBCC");
            game.Use(0, whip, "Return target creature", On(bear));
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.Haste), Is.True);
            game.Resolve(0, Instant("Return target creature to its owner's hand."), "G", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void FlareOfFortitudeKeepsTheLifeTotal()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Flare of Fortitude"), "WWCC");
            game.Resolve(0, Sorcery("You gain 5 life."), "G");
            game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Main(1);
            game.Resolve(1, TestCards.LightningBolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void KayasGhostformReturnsWhatIsExiledButNoToken()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Kaya's Ghostform"), "B", On(bear));
            game.Resolve(0, Instant("Exile target creature."), "G", On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Effects(game).CreateTokens(0, Creature(1, 1), 1, false);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.Resolve(0, Real("Kaya's Ghostform"), "B", On(token));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(token));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Any(c => c.IsToken), Is.False);
        }

        [TestCase(2, 0, true)]
        [TestCase(1, 1, false)]
        public void BloodchiefAscensionLooksAtEachOpponent(int first, int second, bool triggers)
        {
            var game = new TestGame().Main();
            var quest = game.Put(0, Real("Bloodchief Ascension"));
            Effects(game).ChangeLife(1, -first);
            if (second > 0) Effects(game).ChangeLife(2, -second);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say("Yes");
            Assert.That(quest.GetCounters("quest"), Is.EqualTo(triggers ? 1 : 0));
        }

        [Test]
        public void StrionicResonatorCopiesATriggerWithNewTargets()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, Real("Strionic Resonator"));
            game.Resolve(0, Creature(1, 1, "When this creature enters, target opponent loses 3 life."), "G");
            game.Say(game.Player(1).Name);
            game.GiveMana(0, "CC");
            game.Use(0, stone, "Copy target triggered ability", GameTarget.Ability(game.State.Stack.Last().Id));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o == "Yes" || o == game.Player(2).Name));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 37)));
        }

        [Test]
        public void OppositionAgentTakesWhatIsFound()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Opposition Agent"));
            var land = game.PutOnTop(1, Forest);
            game.Resolve(1, Sorcery("Search your library for a basic land card, put it onto the battlefield tapped, then shuffle."), "G");
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0), "The Agent's controller decides.");
            game.Choose(0);
            game.ResolveStack();
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(0);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.ControllerId, Is.EqualTo(0));
        }
    }
}

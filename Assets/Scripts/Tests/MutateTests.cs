using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Creatures that become one creature (702.140 and 731), with the official text of real cards.
    /// </summary>
    public sealed class MutateTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        /// <summary>Puts cards on top of a library, the first one on top.</summary>
        private static CardInstance[] Stack(TestGame game, int player, params CardDefinition[] cards) => cards.Reverse().Select(c => game.PutOnTop(player, c)).Reverse().ToArray();
        private static ZoneType[] Zones(params CardInstance[] cards) => cards.Select(c => c.Zone).ToArray();

        private static CastSpell FindCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().FirstOrDefault(a => a.CardId == card.InstanceId);
        private static bool CanCast(TestGame game, int player, CardInstance card) => FindCast(game, player, card) != null;
        private static bool CanPlayLand(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId);

        private static void SetLoyalty(TestGame game, CardInstance card, int loyalty) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, "loyalty", loyalty);

        private static CardDefinition Ox => MockDecks.Card("Ox", "{1}{W}", "Creature — Ox", "Vigilance", 2, 2);

        /// <summary>Casts a card for its mutate cost.</summary>
        private static CardInstance Mutate(TestGame game, string name, string mana, CardInstance onto)
        {
            var card = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { TestGame.On(onto) }));
            return card;
        }

        [Test]
        public void TheCardOnTopGivesTheLooksAndBothGiveTheirAbilities()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            ((IGameEffects)game.Engine).AddCounters(ox.InstanceId, CounterType.PlusOnePlusOne, 1);
            var rock = game.Put(1, Rock);
            var card = Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            Assert.That((ox.Name, ox.Power, ox.Toughness), Is.EqualTo(("Gemrazer", 5, 5)));
            Assert.That((ox.HasKeyword(Keyword.Reach), ox.HasKeyword(Keyword.Trample), ox.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true, true)));
            Assert.That((card.Zone, rock.Zone), Is.EqualTo((ZoneType.Merged, ZoneType.Graveyard)));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsCreature), Is.EqualTo(1));
        }

        [TestCase("Ox")]
        [TestCase("Gemrazer")]
        public void TheOwnerArrangesTheCardsOfAMergedCreature(string higher)
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            game.Cast(0, Real("Terminus"), "WWCCCC");
            game.PassAround();
            game.Say(higher);
            var library = game.Player(0).Library;
            Assert.That((library.Count(c => c.Name == "Ox" || c.Name == "Gemrazer"), library[library.Count - 2].Name), Is.EqualTo((2, higher)));
        }

        [Test]
        public void TheTopCardOfAGraveyardCanBeEitherPartOfAMergedCreature()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            game.Put(0, Real("Shallow Grave"), ZoneType.Hand);
            game.Resolve(0, Kill, "B", TestGame.On(ox));
            game.Say("Ox");
            Assert.That(game.Player(0).Graveyard.Last(c => c.Name != "Kill").Name, Is.EqualTo("Ox"));
        }

        [Test]
        public void TheReasonsNameAllCardsAndTheOneOnTopFirst()
        {
            var game = Start();
            var over = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "CGG", over);
            game.ResolveStack("Gemrazer on top");
            Assert.That(CardReasons.Get(game.State, over, 0), Has.Some.Contains("Gemrazer on top, with Ox."));
            var under = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "CGG", under);
            game.ResolveStack("Ox on top");
            Assert.That(CardReasons.Get(game.State, under, 0), Has.Some.Contains("Ox on top, with Gemrazer."));
        }

        [Test]
        public void UnderneathOnlyItsAbilitiesCount()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Ox on top");
            Assert.That((ox.Name, ox.Power, ox.HasKeyword(Keyword.Trample), ox.HasKeyword(Keyword.Vigilance)), Is.EqualTo(("Ox", 2, true, true)));
        }

        [Test]
        public void NothingEntersTheBattlefieldAndTheCreatureCanAttackAtOnce()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Bell", "{1}", "Artifact", "Whenever a creature you control enters, draw a card."));
            var ox = game.Put(0, Ox);
            var hand = game.Player(0).Hand.Count;
            Mutate(game, "Dreamtail Heron", "CCCU", ox);
            game.ResolveStack("Heron on top");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1), "One card for mutating, and none for entering.");
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new[] { new AttackDeclaration(ox.InstanceId, At(1)) })), Is.Null);
        }

        [Test]
        public void ItCanOnlyMutateOntoYourOwnCreaturesThatAreNotHuman()
        {
            var game = Start();
            var human = game.Put(0, Creature("Baker", "{1}", 1, 1, "Human"));
            var other = game.Put(1, Ox);
            var card = game.Put(0, Real("Gemrazer"), ZoneType.Hand);
            game.GiveMana(0, "CGG");
            foreach (var target in new[] { human, other })
            {
                Assert.That(ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { TestGame.On(target) })), Is.Not.Null, target.Name);
            }
        }

        [Test]
        public void WithoutItsTargetItIsAnOrdinaryCreature()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            var card = Mutate(game, "Gemrazer", "CGG", ox);
            game.Cast(0, Kill, "B", TestGame.On(ox));
            game.ResolveStack();
            Assert.That((ox.Zone, card.Zone, card.Power), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 4)));
            Assert.That(card.MergedCards.Count, Is.Zero);
        }

        [Test]
        public void AllPartsDieTogetherButOnlyOneCreatureDies()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Bell", "{1}", "Artifact", "Whenever a creature dies, you gain 1 life."));
            var ox = game.Put(0, Ox);
            var card = Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            game.Cast(0, Kill, "B", TestGame.On(ox));
            game.ResolveStack();
            Assert.That(Zones(ox, card), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard }));
            Assert.That((ox.Name, card.Name, game.Player(0).Life), Is.EqualTo(("Ox", "Gemrazer", 41)));
        }

        [Test]
        public void AllPartsGoBackToTheHand()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            var card = Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Ox on top");
            game.Cast(0, Real("Echoing Truth"), "CU", TestGame.On(ox));
            game.ResolveStack();
            Assert.That(Zones(ox, card), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Hand }));
        }

        [Test]
        public void AllPartsComeBackAsCreaturesOfTheirOwn()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            var card = Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            game.Cast(0, MockDecks.Card("Blink", "{W}", "Instant", "Exile target creature you control, then return that card to the battlefield under its owner's control."), "W", TestGame.On(ox));
            game.ResolveStack();
            Assert.That((ox.Zone, ox.Name, card.Zone, card.Name), Is.EqualTo((ZoneType.Battlefield, "Ox", ZoneType.Battlefield, "Gemrazer")));
        }

        [Test]
        public void ItCountsHowOftenItHasMutated()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            Mutate(game, "Insatiable Hemophage", "CCB", ox);
            game.ResolveStack("Hemophage on top");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 39)));
            Mutate(game, "Glowstone Recluse", "CCCG", ox);
            game.ResolveStack("Recluse on top");
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((43, 37)));
            Assert.That((ox.Name, ox.Power, ox.HasKeyword(Keyword.Deathtouch), ox.HasKeyword(Keyword.Reach), ox.HasKeyword(Keyword.Vigilance)), Is.EqualTo(("Glowstone Recluse", 4, true, true, true)));
        }

        [Test]
        public void ACopyHasTheAbilitiesOfAllParts()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Ox on top");
            game.Cast(0, MockDecks.Card("Twin", "{U}", "Sorcery", "Create a token that's a copy of target creature."), "U", TestGame.On(ox));
            game.ResolveStack();
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.HasKeyword(Keyword.Trample), token.HasKeyword(Keyword.Vigilance), token.MergedCards.Count), Is.EqualTo(("Ox", true, true, 0)));
        }

        [Test]
        public void AMergedPermanentReturnsWithoutItsCommander()
        {
            var game = Start();
            var ox = game.Put(0, Ox, isCommander: true);
            var card = Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            game.Cast(0, RulesText.Instant("Return target permanent to its owner's hand."), "G", TestGame.On(ox));
            game.PassAround();
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Choose(ChoiceType.CommanderRedirect, "Put it into the command zone", 0);
            Assert.That((ox.Zone, card.Zone), Is.EqualTo((ZoneType.Command, ZoneType.Hand)));
        }

        [Test]
        public void OnlyTheCommanderAmongThePartsGoesToTheCommandZone()
        {
            var game = Start();
            var ox = game.Put(0, Ox, isCommander: true);
            var card = Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            Assert.That(ox.IsCommander, Is.True);
            game.Cast(0, Kill, "B", TestGame.On(ox));
            game.ResolveStack();
            game.Say("command zone");
            Assert.That(Zones(ox, card), Is.EqualTo(new[] { ZoneType.Command, ZoneType.Graveyard }));
        }

        [Test]
        public void ATokenUnderACardIsNoTokenAnyMore()
        {
            var game = Start();
            game.Resolve(0, MockDecks.Card("Hatch", "{G}", "Sorcery", "Create a 3/3 green Beast creature token."), "G");
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            var card = Mutate(game, "Gemrazer", "CGG", token);
            game.ResolveStack("Gemrazer on top");
            Assert.That(token.IsToken, Is.False, "The card on top decides it (731.2d).");
            game.Cast(0, Kill, "B", TestGame.On(token));
            game.ResolveStack();
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Graveyard.Contains(token), Is.False);
        }

        [Test]
        public void BrokkosMutatesFromTheGraveyard()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            var brokkos = game.Put(0, Real("Brokkos, Apex of Forever"), ZoneType.Graveyard);
            game.GiveMana(0, "CCUGG");
            var casts = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == brokkos.InstanceId).ToList();
            Assert.That(casts.Select(a => a.FaceIndex).Distinct().ToList(), Is.EqualTo(new[] { brokkos.PlayableFaces.Last() }));
            game.Submit(new CastSpell(0, brokkos.InstanceId, casts[0].FaceIndex, new[] { TestGame.On(ox) }));
            game.ResolveStack("Brokkos, Apex of Forever on top");
            Assert.That((ox.Name, ox.Power), Is.EqualTo(("Brokkos, Apex of Forever", 6)));
        }

        [Test]
        public void NethroiReturnsCreaturesWithAsMuchPowerAsItSays()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            var six = game.Put(0, Creature("Six", "{6}", 6, 6), ZoneType.Graveyard);
            var five = game.Put(0, Creature("Five", "{5}", 5, 5), ZoneType.Graveyard);
            var four = game.Put(0, Creature("Four", "{4}", 4, 4), ZoneType.Graveyard);
            Mutate(game, "Nethroi, Apex of Death", "CCCCGBB", ox);
            game.ResolveStack("Nethroi, Apex of Death on top", "Six");
            Assert.That(string.Join("|", game.Options), Does.Contain("Four").And.Not.Contain("Five"));
            game.ResolveStack("Four");
            Assert.That(Zones(six, five, four), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void PollywogMakesSpellsWithMutateCheaperAndDrawsForThem()
        {
            var game = Start();
            game.Put(0, Real("Pollywog Symbiote"));
            var ox = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "GG", ox);
            game.ResolveStack();
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(1), "It drew a card, and that was the only one to discard.");
            var plain = game.Put(0, Creature("Hog", "{1}", 1, 1), ZoneType.Hand);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, plain.InstanceId)), Is.Not.Null);
        }

        [Test]
        public void TheTableSaysWhichCardsAreInIt()
        {
            var game = Start();
            var ox = game.Put(0, Ox);
            Mutate(game, "Gemrazer", "CGG", ox);
            game.ResolveStack("Gemrazer on top");
            Assert.That(string.Join("|", CardReasons.Get(game.State, ox, 0)), Does.Contain("mutate").And.Contain("Gemrazer").And.Not.Contain("A copy"));
        }
    }
}

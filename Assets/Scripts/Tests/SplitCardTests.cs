using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Split cards, which are both halves together everywhere but on the stack (709), and what counts as the same name or a different one (201).</summary>
    public sealed class SplitCardTests
    {
        private const int Left = 0;
        private const int Right = 1;
        private const int Both = 2;

        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string leftName) => RealTwoFacedCards.Real(leftName);
        private static GameTarget On(CardInstance card) => GameTarget.Card(card.InstanceId);

        /// <summary>The halves that can be cast now, with the mana that is there.</summary>
        private static List<int> Castable(TestGame game, CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, card.OwnerId).OfType<CastSpell>()
            .Where(a => a.CardId == card.InstanceId).Select(a => a.FaceIndex).Distinct().OrderBy(i => i).ToList();

        private static void Name(TestGame game, string name)
        {
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CardName));
            game.Choose(ChoiceType.CardName, name);
        }

        /// <summary>A Room of this player with only this half unlocked, which was cast.</summary>
        private static CardInstance OpenRoom(TestGame game, int player, string leftName, int half, string mana)
        {
            var room = game.Put(player, Two(leftName), ZoneType.Hand);
            game.GiveMana(player, mana);
            game.Submit(new CastSpell(player, room.InstanceId, half));
            game.ResolveStack();
            Assert.That(room.Zone, Is.EqualTo(ZoneType.Battlefield));
            return room;
        }

        // ---------------------------------------------------------------- Everywhere but on the stack

        [Test]
        public void ASplitCardHasTheColorsTypesNamesAndManaValueOfBothHalves()
        {
            var game = new TestGame().Main();
            foreach (var zone in new[] { ZoneType.Hand, ZoneType.Library, ZoneType.Graveyard, ZoneType.Exile })
            {
                var wear = game.Put(0, Two("Wear"), zone);
                Assert.That(wear.Names, Is.EqualTo(new[] { "Wear", "Tear" }), zone.ToString());
                Assert.That(wear.Name, Is.EqualTo("Wear // Tear"));
                Assert.That(wear.Effective.Colors, Is.EquivalentTo(new[] { ManaType.R, ManaType.W }));
                Assert.That((wear.ManaValue, wear.Face.CostText), Is.EqualTo((3, "{1}{R} // {W}")));

                var commit = game.Put(0, Two("Commit"), zone);
                Assert.That((commit.Effective.HasType("Instant"), commit.Effective.HasType("Sorcery")), Is.EqualTo((true, true)));
                Assert.That((commit.Face.TypeLine, commit.ManaValue), Is.EqualTo(("Instant // Sorcery", 10)));
            }
        }

        [Test]
        public void OnTheStackOnlyTheHalfThatIsCastExists()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            var wear = game.Put(0, Two("Wear"), ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.Submit(new CastSpell(0, wear.InstanceId, Left, new[] { On(relic) }));
            Assert.That((wear.Zone, wear.Name, wear.ManaValue), Is.EqualTo((ZoneType.Stack, "Wear", 2)));
            Assert.That(wear.Names, Is.EqualTo(new[] { "Wear" }));
            Assert.That(wear.Effective.Colors, Is.EqualTo(new[] { ManaType.R }));
            game.ResolveStack();
            Assert.That((relic.Zone, wear.Zone, wear.Name, wear.ManaValue), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, "Wear // Tear", 3)));
        }

        /// <summary>A fused spell has the characteristics of both halves (709.4d).</summary>
        [Test]
        public void AFusedSpellIsBothHalves()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            var aura = game.Put(1, MockDecks.Card("Blessing", "{1}", "Enchantment", ""));
            var wear = game.Put(0, Two("Wear"), ZoneType.Hand);
            game.GiveMana(0, "CRW");
            game.Submit(new CastSpell(0, wear.InstanceId, Both, new[] { On(relic), On(aura) }));
            Assert.That((wear.Zone, wear.ManaValue), Is.EqualTo((ZoneType.Stack, 3)));
            Assert.That(wear.Names, Is.EqualTo(new[] { "Wear", "Tear" }));
            Assert.That(wear.Effective.Colors, Is.EquivalentTo(new[] { ManaType.R, ManaType.W }));
            game.ResolveStack();
            Assert.That((relic.Zone, aura.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ACardThatIsBlueOnItsRightHalfCanBeExiledForForceOfWill()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, TestGame.Bear, "GG");
            var force = game.Put(1, Real("Force of Will"), ZoneType.Hand);
            var furnace = game.Put(1, Two("Roaring Furnace"), ZoneType.Hand);
            game.Put(1, Two("Wear"), ZoneType.Hand);
            game.Pass();
            game.Submit(new CastSpell(1, force.InstanceId, 0, new[] { On(spell) }, option: "Alternative cost"));
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => o.CardId), Is.EqualTo(new int?[] { furnace.InstanceId }));
                game.Choose(0);
            }
            Assert.That((furnace.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 39)));
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ASearchForABlueInstantFindsACardWithOneSuchHalf()
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Wear", "Commit", "Roaring Furnace" }) game.PutOnTop(0, Two(name));
            game.Resolve(0, Real("Merchant Scroll"), "CU");
            Assert.That(game.Options.Where(o => o.Contains("//")), Is.EqualTo(new[] { "Find Commit // Memory" }));
        }

        /// <summary>One card with two card types counts for both (709.4c).</summary>
        [Test]
        public void ASplitCardInAGraveyardCountsForTheTypesOfBothHalves()
        {
            var game = new TestGame().Main();
            var goyf = game.Put(0, Real("Tarmogoyf"));
            game.Put(1, Two("Commit"), ZoneType.Graveyard);
            Assert.That((goyf.Power, goyf.Toughness), Is.EqualTo((2, 3)));
            game.Put(1, Two("Wear"), ZoneType.Graveyard);
            Assert.That((goyf.Power, goyf.Toughness), Is.EqualTo((2, 3)));
            game.Put(1, Two("Roaring Furnace"), ZoneType.Graveyard);
            Assert.That((goyf.Power, goyf.Toughness), Is.EqualTo((3, 4)));
        }

        /// <summary>It needs an instant card with mana value 2 or less, and the card has 3 (709.4b).</summary>
        [Test]
        public void IsochronScepterCannotTakeACardWhoseHalvesTogetherCostTooMuch()
        {
            var game = new TestGame().Main();
            var wear = game.Put(0, Two("Wear"), ZoneType.Hand);
            var bolt = game.Put(0, MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target."), ZoneType.Hand);
            game.Resolve(0, Real("Isochron Scepter"), "CC");
            while (bolt.Zone == ZoneType.Hand)
            {
                if (game.State.PendingChoice == null)
                {
                    game.PassAround();
                    continue;
                }
                Assert.That(game.State.PendingChoice.Options.Select(o => o.CardId), Has.None.EqualTo((int?)wear.InstanceId));
                game.Choose(0);
            }
            Assert.That((bolt.Zone, wear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand)));
        }

        // ---------------------------------------------------------------- Only the half that is cast counts for casting it (709.3a)

        [Test]
        public void CostsChangeOnlyForTheHalfThatHasTheColor()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sapphire Medallion"));
            var furnace = game.Put(0, Two("Roaring Furnace"), ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That(Castable(game, furnace), Is.Empty, "Roaring Furnace is red.");
            game.GiveMana(0, "C");
            Assert.That(Castable(game, furnace), Is.EqualTo(new[] { Left }));
            game.Player(0).ManaPool.Clear();
            game.GiveMana(0, "CCUU");
            Assert.That(Castable(game, furnace), Is.EqualTo(new[] { Right }), "Steaming Sauna is blue and costs one less.");
        }

        [Test]
        public void ManaForMulticoloredSpellsPaysForAFusedSpellAndForNeitherHalfAlone()
        {
            var game = new TestGame().Main();
            var pillar = game.Put(0, Real("Pillar of the Paruns"));
            game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            game.Put(1, MockDecks.Card("Blessing", "{1}", "Enchantment", ""));
            var wear = game.Put(0, Two("Wear"), ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == pillar.InstanceId && a.Describe(game.State).Contains("{W}")));
            Assert.That(Castable(game, wear), Is.EqualTo(new[] { Left, Both }), "Tear is only white.");
        }

        [Test]
        public void ABanOfExpensiveSpellsLooksAtOneHalf()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Lavinia, Azorius Renegade"));
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Forest);
            var furnace = game.Put(0, Two("Roaring Furnace"), ZoneType.Hand);
            game.GiveMana(0, "RCCCUU");
            Assert.That(Castable(game, furnace), Is.EqualTo(new[] { Left }), "Two is not more than three lands, and five is.");
        }

        // ---------------------------------------------------------------- Names

        /// <summary>"The player must choose the name of one of its halves, but not both." (201.4b)</summary>
        [Test]
        public void OneHalfOfASplitCardIsNamedAndOnlyThatHalfCostsMore()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            game.Put(1, MockDecks.Card("Blessing", "{1}", "Enchantment", ""));
            var wear = game.Put(0, Two("Wear"), ZoneType.Hand);
            game.Resolve(0, Real("Disruptor Flute"), "CC");
            Assert.That(game.Options, Does.Contain("Wear"));
            Assert.That(game.Options, Does.Contain("Tear"));
            Assert.That(game.Options.Any(o => o.Contains("//")), Is.False);
            Name(game, "Wear");

            game.GiveMana(0, "CRW");
            Assert.That(Castable(game, wear), Is.EqualTo(new[] { Right }));
            game.GiveMana(0, "CCC");
            Assert.That(Castable(game, wear), Is.EqualTo(new[] { Left, Right, Both }), "The fused spell has both names.");
        }

        /// <summary>Names of the back, of an Adventure and of the other half of a flip card can be chosen as well (201.4c, d and f).</summary>
        [Test]
        public void EverySideOfACardCanBeNamed()
        {
            var game = new TestGame().Main();
            foreach (var card in RealTwoFacedCards.Names.Select(RealTwoFacedCards.Real).GroupBy(c => c.Layout).Select(g => g.First()).ToList())
            {
                game.Put(0, card, ZoneType.Hand);
                game.Resolve(0, Real("Disruptor Flute"), "CC");
                foreach (var face in card.CardFaces) Assert.That(game.Options, Does.Contain(face.Name), card.Layout);
                Name(game, card.CardFaces[1].Name);
            }
        }

        [Test]
        public void DemonicConsultationFindsASplitCardByTheNameOfItsRightHalf()
        {
            var game = new TestGame().Main();
            var wear = game.PutOnTop(0, Two("Wear"));
            for (var i = 0; i < 8; i++) game.PutOnTop(0, TestGame.Forest);
            var consultation = game.Put(0, Real("Demonic Consultation"), ZoneType.Hand);
            game.GiveMana(0, "B");
            game.Submit(new CastSpell(0, consultation.InstanceId));
            game.ResolveStack("Tear");
            Assert.That((wear.Zone, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Hand, 8)));
        }

        /// <summary>One name in common is enough (201.2a). A Room has the names of its unlocked halves (709.5).</summary>
        [Test]
        public void AnOpenRoomSharesANameWithOneThatHasOneOfItsDoorsOpen()
        {
            var game = new TestGame().Main();
            var full = OpenRoom(game, 0, "Restricted Office", Left, "CCWW");
            game.GiveMana(0, "CCCCCUU");
            game.Use(0, full, "Unlock Lecture Hall");
            game.ResolveStack();
            var right = OpenRoom(game, 0, "Restricted Office", Right, "CCCCCUU");
            var locked = game.Put(0, Two("Restricted Office"));
            Assert.That((full.Names.Count, right.Names.Count, locked.Names.Count), Is.EqualTo((2, 1, 0)));

            var truth = game.Put(0, Real("Echoing Truth"), ZoneType.Hand);
            game.GiveMana(0, "CU");
            game.Submit(new CastSpell(0, truth.InstanceId, 0, new[] { On(right) }));
            game.ResolveStack();
            Assert.That((full.Zone, right.Zone, locked.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, ZoneType.Battlefield)));
        }

        /// <summary>"An object with no name doesn't have the same name as any other object, including another object with no name." (201.2a)</summary>
        [Test]
        public void WhatHasNoNameSharesItWithNothing()
        {
            var game = new TestGame().Main();
            var rooms = Enumerable.Range(0, 2).Select(_ => game.Put(1, Two("Restricted Office"))).ToList();
            var truth = game.Put(0, Real("Echoing Truth"), ZoneType.Hand);
            game.GiveMana(0, "CU");
            game.Submit(new CastSpell(0, truth.InstanceId, 0, new[] { On(rooms[0]) }));
            game.ResolveStack();
            Assert.That((rooms[0].Zone, rooms[1].Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        /// <summary>"Those objects have different names only if each of them has at least one name and no two objects in that group have a name in common." (201.2b)</summary>
        [Test]
        public void DifferentNamesAreCountedWithoutWhatHasNone()
        {
            var game = new TestGame().Main();
            int Count() => CardNames.CountDifferent(game.Player(0).Battlefield);
            var full = OpenRoom(game, 0, "Restricted Office", Left, "CCWW");
            game.GiveMana(0, "CCCCCUU");
            game.Use(0, full, "Unlock Lecture Hall");
            game.ResolveStack();
            Assert.That(Count(), Is.EqualTo(1), "It is one object with two names.");
            game.Put(0, Two("Restricted Office"));
            Assert.That(Count(), Is.EqualTo(1), "The locked one has no name.");
            OpenRoom(game, 0, "Restricted Office", Right, "CCCCCUU");
            Assert.That(Count(), Is.EqualTo(1));
            OpenRoom(game, 0, "Restricted Office", Left, "CCWW");
            Assert.That(Count(), Is.EqualTo(2), "The two that are half open have different names.");
        }

        /// <summary>A token that copies a face-down creature is a 2/2 without a name.</summary>
        [Test]
        public void ANamelessTokenIsNotDifferentlyNamed()
        {
            var game = new TestGame().Main();
            var hidden = game.Put(0, TestGame.Bear, ZoneType.Hand);
            foreach (var _ in ((IGameEffects)game.Engine).PutFaceDown(hidden.InstanceId, 0, false)) { }
            Assert.That((hidden.Zone, hidden.IsFaceDown, hidden.Names.Count), Is.EqualTo((ZoneType.Battlefield, true, 0)));
            var kiki = game.Put(0, Real("Kiki-Jiki, Mirror Breaker"));
            game.Use(0, kiki, "Create a token", On(hidden));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));

            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Audience with Trostani"), "CGW");
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(2));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1), "Only the Plant has a name.");
        }

        // ---------------------------------------------------------------- What players see

        [Test]
        public void TheTableShowsBothHalvesOfACardInYourHand()
        {
            var game = new TestGame().Main();
            var commit = game.Put(0, Two("Commit"), ZoneType.Hand);
            var shown = new TableView(game.State, 0).Seats[0].Hand.Single(c => c.CardIds.Contains(commit.InstanceId));
            Assert.That((shown.Name, shown.TypeLine, shown.ManaCost), Is.EqualTo(("Commit // Memory", "Instant // Sorcery", "{3}{U} // {4}{U}{U}")));
        }
    }
}

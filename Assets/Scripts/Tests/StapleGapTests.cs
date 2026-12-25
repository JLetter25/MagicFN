using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What the most played Commander cards needed last, with their official text.</summary>
    public sealed class StapleGapTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static CardInstance Play(TestGame game, CardDefinition land)
        {
            var card = game.Put(0, land, ZoneType.Hand);
            game.Submit(new PlayLand(0, card.InstanceId));
            return card;
        }

        /// <summary>Casts a spell with a value for X and lets it resolve.</summary>
        private static CardInstance CastX(TestGame game, CardDefinition spell, int x, string mana, params GameTarget[] targets)
        {
            var card = game.Put(0, spell, ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId, 0, targets, x: x));
            game.ResolveStack();
            return card;
        }

        // ---------------------------------------------------------------- A price for entering

        [Test]
        public void MoxDiamondNeedsALandCard()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest, ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            var mox = game.Resolve(0, Real("Mox Diamond"), "");
            game.Say("Discard");
            Assert.That((mox.Zone, land.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void MoxDiamondGoesToTheGraveyardWithoutALandCard()
        {
            var game = Start();
            game.Put(0, TestGame.Bear, ZoneType.Hand);
            var mox = game.Resolve(0, Real("Mox Diamond"), "");
            Assert.That(mox.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LotusValeTakesTwoUntappedLands()
        {
            var game = Start();
            game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest);
            var vale = Play(game, Real("Lotus Vale"));
            game.Say("Forest");
            Assert.That(vale.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Named(0, "Forest"), Is.Empty);
        }

        [Test]
        public void LotusValeIsLostWithOnlyOneUntappedLand()
        {
            var game = Start();
            game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest).IsTapped = true;
            var vale = Play(game, Real("Lotus Vale"));
            Assert.That(vale.Zone, Is.EqualTo(ZoneType.Graveyard));
            // As much as possible of an impossible instruction is done (rule 609.3), so the untapped one is sacrificed all the same.
            Assert.That(game.Named(0, "Forest").Single().IsTapped, Is.True);
        }

        // ---------------------------------------------------------------- Creatures from graveyards

        [Test]
        public void AnimateDeadTakesTheCreatureAlongWhenItLeaves()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{4}", 4, 5), ZoneType.Graveyard);
            var aura = game.Resolve(0, Real("Animate Dead"), "BB", TestGame.On(giant));
            game.ResolveStack();
            Assert.That((giant.Zone, giant.ControllerId, giant.Power, aura.AttachedToId), Is.EqualTo((ZoneType.Battlefield, 0, 3, (int?)giant.InstanceId)));
            game.Engine.MoveCard(aura, ZoneType.Hand);
            game.ResolveStack();
            game.PassAround();
            Assert.That((giant.Zone, giant.OwnerId), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void AnimateDeadCannotStayOnACreatureWithProtectionFromBlack()
        {
            var game = Start();
            var knight = game.Put(0, MockDecks.Card("Knight", "{W}{W}", "Creature — Knight", "Protection from black", 2, 2), ZoneType.Graveyard);
            var aura = game.Resolve(0, Real("Animate Dead"), "BB", TestGame.On(knight));
            game.ResolveStack();
            Assert.That((aura.Zone, knight.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void NecromancyCastInAnotherTurnLastsUntilTheCleanupStep()
        {
            var game = Start();
            game.AdvanceTo(TurnStep.Upkeep, 1);
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var giant = game.Put(1, Creature("Giant", "{4}", 4, 5), ZoneType.Graveyard);
            while (game.State.DecisionPlayerId != 0) game.Pass();
            var necromancy = game.Cast(0, Real("Necromancy"), "BBB");
            game.ResolveStack();
            Assert.That((giant.Zone, giant.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That((necromancy.Zone, giant.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void NecromancyCastAsASorceryStays()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{4}", 4, 5), ZoneType.Graveyard);
            var necromancy = game.Resolve(0, Real("Necromancy"), "BBB");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((necromancy.Zone, giant.Zone, giant.Power), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 4)));
        }

        [Test]
        public void AgadeemsAwakeningTakesOneCreatureOfEachManaValue()
        {
            var game = Start();
            var one = game.Put(0, Creature("One", "{B}", 1, 1), ZoneType.Graveyard);
            var two = game.Put(0, Creature("Two", "{1}{B}", 2, 2), ZoneType.Graveyard);
            var other = game.Put(0, Creature("Other", "{1}{R}", 2, 2), ZoneType.Graveyard);
            var three = game.Put(0, Creature("Three", "{2}{B}", 3, 3), ZoneType.Graveyard);
            var spell = game.Put(0, RealTwoFacedCards.Real("Agadeem's Awakening"), ZoneType.Hand);
            game.GiveMana(0, "BBBCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { TestGame.On(two), TestGame.On(other) }, x: 2), "");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { TestGame.On(three) }, x: 2), "");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { TestGame.On(one), TestGame.On(two) }, x: 2));
            game.ResolveStack();
            Assert.That((one.Zone, two.Zone, other.Zone, three.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void AscendFromAvernusKeepsToX()
        {
            var game = Start();
            var two = game.Put(0, Creature("Two", "{1}{B}", 2, 2), ZoneType.Graveyard);
            var three = game.Put(0, Creature("Three", "{2}{B}", 3, 3), ZoneType.Graveyard);
            var theirs = game.Put(1, Creature("Theirs", "{B}", 3, 3), ZoneType.Graveyard);
            var spell = CastX(game, Real("Ascend from Avernus"), 2, "WWWCC");
            Assert.That((two.Zone, three.Zone, theirs.Zone, spell.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void BodyDoubleCopiesACreatureCardInAGraveyard()
        {
            var game = Start();
            game.Put(1, Creature("Giant", "{4}", 4, 5), ZoneType.Graveyard);
            var body = game.Resolve(0, Real("Body Double"), "UCCCC");
            game.ResolveStack("Giant");
            Assert.That((body.Name, body.Power, body.Toughness), Is.EqualTo(("Giant", 4, 5)));
        }

        // ---------------------------------------------------------------- Costs with X and what was exiled for them

        [Test]
        public void OsgirCopiesTheArtifactThatWasExiledForIt()
        {
            var game = Start();
            var osgir = game.Put(0, Real("Osgir, the Reconstructor"));
            game.Put(0, MockDecks.Card("Clock", "{3}", "Artifact", "{T}: Add {C}."), ZoneType.Graveyard);
            game.GiveMana(0, "CCCCC");
            game.Use(0, osgir, "Create two tokens");
            // The only artifact card has mana value 3, so no other X can be paid.
            if (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Where(o => o.StartsWith("X")), Is.EqualTo(new[] { "X = 3" }));
                game.Say("X = 3");
            }
            game.ResolveStack("Clock");
            Assert.That(game.Named(0, "Clock"), Has.Count.EqualTo(2));
            Assert.That(osgir.IsTapped, Is.True);
        }

        [Test]
        public void OsgirIsNotOfferedWithoutEnoughManaForAnyArtifact()
        {
            var game = Start();
            var osgir = game.Put(0, Real("Osgir, the Reconstructor"));
            game.Put(0, MockDecks.Card("Clock", "{3}", "Artifact", "{T}: Add {C}."), ZoneType.Graveyard);
            game.GiveMana(0, "CC");
            var index = osgir.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Create two tokens"));
            game.AssertRejected(new ActivateAbility(0, osgir.InstanceId, index), "X");
        }

        // ---------------------------------------------------------------- Counters that move

        [Test]
        public void TheOzolithKeepsCountersAndGivesThemAway()
        {
            var game = Start();
            var ozolith = game.Put(0, Real("The Ozolith"));
            var bear = game.Put(0, TestGame.Bear);
            var ox = game.Put(0, Creature("Ox", "{2}", 1, 3));
            bear.AddCounters(CounterType.PlusOnePlusOne, 2);
            bear.AddCounters("flying", 1);
            game.Engine.MoveCard(bear, ZoneType.Graveyard);
            game.PassAround();
            Assert.That((ozolith.GetCounters(CounterType.PlusOnePlusOne), ozolith.GetCounters("flying")), Is.EqualTo((2, 1)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack("Yes");
            Assert.That((ozolith.Counters.Count, ox.Power, ox.HasKeyword(Keyword.Flying)), Is.EqualTo((0, 3, true)));
        }

        [Test]
        public void ResourcefulDefenseMovesAsManyCountersAsYouWant()
        {
            var game = Start();
            var defense = game.Put(0, Real("Resourceful Defense"));
            var bear = game.Put(0, TestGame.Bear);
            var ox = game.Put(0, Creature("Ox", "{2}", 1, 3));
            bear.AddCounters(CounterType.PlusOnePlusOne, 3);
            game.GiveMana(0, "WCCCC");
            game.Use(0, defense, "Move any number", TestGame.On(bear), TestGame.On(ox));
            game.ResolveStack("2");
            Assert.That((bear.Power, ox.Power), Is.EqualTo((3, 3)));
        }

        // ---------------------------------------------------------------- Becoming something else

        [Test]
        public void ImprisonedInTheMoonLeavesOnlyALand()
        {
            var game = Start();
            var bird = game.Put(1, MockDecks.Card("Bird", "{W}", "Legendary Creature — Bird", "Flying", 3, 4));
            game.Resolve(0, Real("Imprisoned in the Moon"), "UCC", TestGame.On(bird));
            Assert.That((bird.IsCreature, bird.Effective.HasType("Land"), bird.HasKeyword(Keyword.Flying), bird.Name), Is.EqualTo((false, true, false, "Bird")));
            Assert.That(bird.Effective.HasType("Legendary"), Is.True, "Supertypes stay.");
            Assert.That(bird.Effective.ManaOptions.Single().Produces, Is.EqualTo(new[] { ManaType.C }));
        }

        [Test]
        public void SakashimaKeepsHerOtherAbilities()
        {
            var game = Start();
            var king = game.Put(0, MockDecks.Card("King", "{4}", "Legendary Creature — Human", "Flying", 4, 4));
            var sakashima = game.Resolve(0, Real("Sakashima of a Thousand Faces"), "UCCC");
            game.ResolveStack("King");
            Assert.That((sakashima.Name, sakashima.Power, sakashima.HasKeyword(Keyword.Flying)), Is.EqualTo(("King", 4, true)));
            Assert.That((king.Zone, sakashima.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)), "The legend rule does not apply to them.");
        }

        [Test]
        public void EddieBrockTurnsIntoVenom()
        {
            var game = Start();
            var eddie = game.Put(0, RealTwoFacedCards.Real("Eddie Brock"));
            game.GiveMana(0, "BRGCCC");
            game.Use(0, eddie, "Transform");
            game.ResolveStack();
            Assert.That((eddie.Name, eddie.Power, eddie.HasKeyword(Keyword.Menace)), Is.EqualTo(("Venom, Lethal Protector", 5, true)));
        }

        [Test]
        public void TreasureMapTurnsOverWithTheThirdCounterOnly()
        {
            var game = Start();
            var map = game.Put(0, RealTwoFacedCards.Real("Treasure Map"));
            for (var i = 1; i <= 3; i++)
            {
                Assert.That((map.Name, map.GetCounters("landmark")), Is.EqualTo(("Treasure Map", i - 1)));
                game.GiveMana(0, "C");
                game.Use(0, map, "Scry");
                game.ResolveStack("Leave");
                map.IsTapped = false;
            }
            Assert.That((map.Name, map.GetCounters("landmark"), game.Named(0, "Treasure").Count), Is.EqualTo(("Treasure Cove", 0, 3)));
        }

        // ---------------------------------------------------------------- Copies that are cast

        [Test]
        public void IsochronScepterCastsACopyEachTime()
        {
            var game = Start();
            var bolt = game.Put(0, Real("Lightning Bolt"), ZoneType.Hand);
            var scepter = game.Resolve(0, Real("Isochron Scepter"), "CC");
            game.ResolveStack("Yes");
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            for (var i = 1; i <= 2; i++)
            {
                game.GiveMana(0, "CC");
                game.Use(0, scepter, "copy the exiled card");
                game.ResolveStack("Cast", TestPlayer(game, 1));
                Assert.That((game.Player(1).Life, bolt.Zone), Is.EqualTo((40 - 3 * i, ZoneType.Exile)));
                scepter.IsTapped = false;
            }
        }

        private static string TestPlayer(TestGame game, int player) => game.Player(player).Name;

        [Test]
        public void MizzixsMasteryExilesItselfAndTheCard()
        {
            var game = Start();
            var card = game.Put(0, MockDecks.Card("Insight", "{4}{U}", "Sorcery", "Draw three cards."), ZoneType.Graveyard);
            var mastery = game.Resolve(0, Real("Mizzix's Mastery"), "RCCC", TestGame.On(card));
            game.ResolveStack("Cast");
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(3));
            Assert.That((card.Zone, mastery.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BeseechTheMirrorCastsTheCardOnlyWhenBargained(bool isBargained)
        {
            var game = Start();
            var angel = game.PutOnTop(0, Creature("Angel", "{3}{W}", 4, 4));
            game.Put(0, MockDecks.Card("Trinket", "{1}", "Artifact", ""));
            var spell = game.Put(0, Real("Beseech the Mirror"), ZoneType.Hand);
            game.GiveMana(0, "BBBC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Say(isBargained ? "Bargain" : "Normally");
            if (isBargained) game.Say("Trinket");
            game.ResolveStack("Angel");
            if (isBargained) game.ResolveStack("Cast");
            Assert.That(angel.Zone, Is.EqualTo(isBargained ? ZoneType.Battlefield : ZoneType.Hand));
            Assert.That(angel.IsFaceDown, Is.False);
        }

        [Test]
        public void DesperateRitualIsSplicedAndStaysInTheHand()
        {
            var game = Start();
            var spliced = game.Put(0, Real("Desperate Ritual"), ZoneType.Hand);
            var ritual = game.Put(0, Real("Desperate Ritual"), ZoneType.Hand);
            game.GiveMana(0, "RRCC");
            game.Submit(new CastSpell(0, ritual.InstanceId));
            game.ResolveStack("plice");
            Assert.That((spliced.Zone, ritual.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, 6)));
        }

        // ---------------------------------------------------------------- Things that belong to a player

        [Test]
        public void PromiseOfLoyaltyForbidsAttacksWhileTheCounterIsThere()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            game.Put(1, Creature("Ox", "{2}", 1, 3));
            game.Resolve(0, Real("Promise of Loyalty"), "WCCCC");
            game.ResolveStack("Bear");
            Assert.That(game.Named(1, "Ox"), Is.Empty);
            Assert.That(bear.GetCounters("vow"), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1, new[] { new AttackDeclaration(bear.InstanceId, GameTarget.Player(0)) }), "");
            bear.AddCounters("vow", -1);
            game.Submit(new DeclareAttackers(1, new[] { new AttackDeclaration(bear.InstanceId, GameTarget.Player(0)) }));
        }

        [Test]
        public void OppositionAgentTakesWhatAnOpponentFinds()
        {
            var game = Start();
            game.Put(1, Real("Opposition Agent"));
            game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, MockDecks.Card("Call", "{G}", "Sorcery", "Search your library for a creature card, reveal it, put it into your hand, then shuffle."), "G");
            game.ResolveStack();
            game.Choose(game.State.PendingChoice.Type, "Bear", 1);
            game.ResolveStack();
            var bear = game.State.Cards.Single(c => c.Name == "Bear" && c.Zone == ZoneType.Exile);
            Assert.That(bear.OwnerId, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "RR");
            game.Submit(new CastSpell(1, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ThroneOfEldrainePaysOnlyForItsColor()
        {
            var game = Start();
            var throne = game.Resolve(0, Real("Throne of Eldraine"), "CCCCC");
            game.ResolveStack("Blue");
            throne.IsTapped = false;
            game.Submit(new TapForMana(0, throne.InstanceId, throne.Effective.ManaOptions.ToList().FindIndex(o => o.Produces.Contains(ManaType.U))));
            var red = game.Put(0, MockDecks.Card("Red", "{4}", "Sorcery", "Draw a card."), ZoneType.Hand);
            var both = game.Put(0, MockDecks.Card("Both", "{2}{U}{R}", "Sorcery", "Draw a card."), ZoneType.Hand);
            var blue = game.Put(0, MockDecks.Card("Blue", "{3}{U}", "Sorcery", "Draw a card."), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, red.InstanceId), "");
            game.AssertRejected(new CastSpell(0, both.InstanceId), "");
            game.Submit(new CastSpell(0, blue.InstanceId));
        }

        [Test]
        public void BirgiLetsCreaturesBoastTwice()
        {
            var game = Start();
            game.Put(0, RealTwoFacedCards.Real("Birgi, God of Storytelling"));
            var boaster = game.Put(0, MockDecks.Card("Boaster", "{R}", "Creature — Warrior", "Boast — {1}: Draw a card. (Activate only if this creature attacked this turn and only once each turn.)", 2, 2));
            game.Attack((boaster, GameTarget.Player(1)));
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "C");
                game.Use(0, boaster, "Draw a card");
                game.ResolveStack();
            }
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(2));
            game.GiveMana(0, "C");
            game.AssertRejected(new ActivateAbility(0, boaster.InstanceId), "");
        }

        // ---------------------------------------------------------------- Lands, Sagas and stones

        [Test]
        public void EachLandGivesMoraugACombat()
        {
            var game = Start();
            var moraug = game.Put(0, Real("Moraug, Fury of Akoum"));
            game.Engine.MoveCard(game.Put(0, TestGame.Forest, ZoneType.Hand), ZoneType.Battlefield);
            game.Engine.MoveCard(game.Put(0, TestGame.Forest, ZoneType.Hand), ZoneType.Battlefield);
            game.ResolveStack();
            for (var i = 1; i <= 2; i++)
            {
                game.Attack((moraug, GameTarget.Player(1)));
                Assert.That((moraug.Power, moraug.IsTapped), Is.EqualTo((6 + i, true)), $"In combat {i}");
                game.AdvanceTo(TurnStep.EndOfCombat);
            }
            // The ordinary combat comes last, and nothing untaps Moraug for it.
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That((game.State.TurnNumber, moraug.IsTapped), Is.EqualTo((1, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
        }

        [Test]
        public void UrzasSagaMakesConstructsAndFindsACheapArtifact()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Sol Ring", "{1}", "Artifact", "{T}: Add {C}{C}."), ZoneType.Library);
            game.Put(0, MockDecks.Card("Clock", "{3}", "Artifact", ""), ZoneType.Library);
            var saga = Play(game, Real("Urza's Saga"));
            game.ResolveStack();
            Assert.That(saga.Effective.ManaOptions.Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            game.GiveMana(0, "CC");
            game.Use(0, saga, "Construct");
            game.ResolveStack();
            Assert.That(game.Named(0, "Construct").Single().Power, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            if (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Any(o => o.Contains("Clock")), Is.False);
                game.ResolveStack("Sol Ring");
            }
            Assert.That((saga.Zone, game.Named(0, "Construct").Single().Power), Is.EqualTo((ZoneType.Graveyard, 2)));
            Assert.That(game.Named(0, "Sol Ring"), Has.Count.EqualTo(1));
        }

        [TestCase("Cave", 44)]
        [TestCase("Forest", 40)]
        public void SpelunkingGivesLifeForACave(string type, int life)
        {
            var game = Start();
            var land = game.Put(0, MockDecks.Card("Hollow", "", "Land — " + type, ""), ZoneType.Hand);
            game.Resolve(0, Real("Spelunking"), "GCC");
            game.ResolveStack("Yes", "Hollow");
            Assert.That((land.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, life)));
        }

        [Test]
        public void TheSoulStoneWorksOnceHarnessed()
        {
            var game = Start();
            var stone = game.Put(0, Real("The Soul Stone"));
            var giant = game.Put(0, Creature("Giant", "{4}", 4, 5), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Put(0, TestGame.Bear);
            game.GiveMana(0, "BCCCCCC");
            game.Use(0, stone, "Harness");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(stone.IsHarnessed, Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void DauthiVoidwalkerExilesAndPlays()
        {
            var game = Start();
            var walker = game.Put(0, Real("Dauthi Voidwalker"));
            var giant = game.Put(1, Creature("Giant", "{4}", 4, 5));
            var own = game.Put(0, TestGame.Bear);
            game.Engine.MoveCard(giant, ZoneType.Graveyard);
            game.Engine.MoveCard(own, ZoneType.Graveyard);
            Assert.That((giant.Zone, giant.GetCounters("void"), own.Zone), Is.EqualTo((ZoneType.Exile, 1, ZoneType.Graveyard)));
            game.Use(0, walker, "Choose an exiled card");
            game.ResolveStack();
            game.Submit(new CastSpell(0, giant.InstanceId));
            game.ResolveStack();
            Assert.That((giant.Zone, giant.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void TroubleInPairsCountsAttackersSpellsAndTurns()
        {
            var game = Start();
            var pairs = game.Put(1, Real("Trouble in Pairs"));
            var hand = game.Player(1).Hand.Count;
            for (var i = 1; i <= 3; i++)
            {
                game.Resolve(0, MockDecks.Card("Drip", "{U}", "Sorcery", "You gain 1 life."), "U");
                game.ResolveStack();
                Assert.That(game.Player(1).Hand.Count - hand, Is.EqualTo(i >= 2 ? 1 : 0), $"After spell {i}");
            }
            game.Resolve(0, MockDecks.Card("Walk", "{1}{U}", "Sorcery", "Take an extra turn after this one."), "UU");
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1), "The extra turn is skipped.");
            Assert.That(pairs.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RivazSendsTheDragonIntoExileWhenItDies()
        {
            var game = Start();
            game.Put(0, Real("Rivaz of the Claw"));
            var dragon = game.Put(0, Creature("Dragon", "{2}", 4, 4, "Dragon"), ZoneType.Graveyard);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, dragon.InstanceId));
            game.ResolveStack();
            Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Engine.MoveCard(dragon, ZoneType.Graveyard);
            game.PassAround();
            Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Exile));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards from Tezzeret, Betrayer of Flesh to Sab-Sunen, Luxa Embodied.
    public sealed partial class MoreMiddleWordsTests
    {
        // ---------------------------------------------------------------- What abilities and spells cost

        [Test]
        public void TezzeretReducesTheFirstAbilityOfAnArtifact()
        {
            var game = Start();
            game.Put(0, Real("Tezzeret, Betrayer of Flesh"));
            var wand = game.Put(0, MockDecks.Card("Wand", "{2}", "Artifact", "{3}: You gain 1 life."));
            game.GiveMana(0, "C");
            game.Use(0, wand, "You gain 1 life");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.GiveMana(0, "CC");
            Assert.That(CanUse(game, 0, wand), Is.False, "only the first one each turn");
        }

        [TestCase("Artifact", 4, 4)]
        [TestCase("Artifact — Vehicle", 1, 6)]
        public void TezzeretMakesAnArtifactACreature(string type, int power, int toughness)
        {
            var game = Start();
            var tezzeret = game.Put(0, Real("Tezzeret, Betrayer of Flesh"));
            var thing = game.Put(0, type.Contains("Vehicle") ? MockDecks.Card("Thing", "{2}", type, "", 1, 6) : MockDecks.Card("Thing", "{2}", type, ""));
            game.Use(0, tezzeret, "Target artifact becomes", On(thing));
            game.ResolveStack();
            Assert.That((thing.IsCreature, thing.Power, thing.Toughness), Is.EqualTo((true, power, toughness)));
        }

        [TestCase(true, 5)]
        [TestCase(false, 4)]
        public void TezzeretDiscardsOneArtifactOrTwoCards(bool hasArtifact, int left)
        {
            var game = Start();
            var tezzeret = game.Put(0, Real("Tezzeret, Betrayer of Flesh"));
            for (var i = 0; i < 4; i++) game.Put(0, hasArtifact && i == 0 ? Rock : Glow, ZoneType.Hand);
            game.Use(0, tezzeret, "Draw two cards");
            game.ResolveStack();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(left));
            Assert.That(game.Player(0).Graveyard.Any(c => c.Name == "Rock"), Is.EqualTo(hasArtifact));
        }

        [Test]
        public void ProfessorHojoHelpsTheFirstAbilityWithATarget()
        {
            var game = Start();
            game.Put(0, Real("Professor Hojo"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            var hers = game.Put(1, Creature("Hers", "{G}", 2, 2));
            var tool = game.Put(0, MockDecks.Card("Tool", "{0}", "Artifact", "{2}: Target creature gets +1/+0 until end of turn."));
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, tool.InstanceId, 0, new[] { On(hers) })), Is.Not.Null);
            game.Use(0, tool, "Target creature", On(bear));
            game.ResolveStack();
            Assert.That((bear.Power, game.Player(0).Hand.Count), Is.EqualTo((3, 1)));
            Assert.That(CanUse(game, 0, tool), Is.False, "only the first one is cheaper");
            game.GiveMana(0, "CC");
            game.Use(0, tool, "Target creature", On(bear));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1), "and draws a card");
        }

        [Test]
        public void DampingSphereTaxesSpellsAndLargeLands()
        {
            var game = Start();
            game.Resolve(0, Rock, "CC");
            var sphere = game.Resolve(0, Real("Damping Sphere"), "CC");
            Assert.That(sphere.Zone, Is.EqualTo(ZoneType.Battlefield));
            var bolt = game.Put(0, Bolt, ZoneType.Hand);
            game.GiveMana(0, "RC");
            Assert.That(FindError(game, 0, bolt, null, At(1)), Is.Not.Null, "the first two spells count although the sphere was not there");
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, bolt, null, At(1)), Is.Null);
            game.Player(0).ManaPool.Clear();
            TakeMana(game, 0, game.Put(0, MockDecks.Card("Large Land", "", "Land", "{T}: Add {G}{G}.")));
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.C]), Is.EqualTo((1, 1)));
            TakeMana(game, 0, game.Put(0, TestGame.Forest));
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(1));
        }

        [Test]
        public void ShadowOfMortalityCostsLessWithTheLifeYouLost()
        {
            var game = Start();
            var shadow = game.Put(0, Real("Shadow of Mortality"), ZoneType.Hand);
            game.GiveMana(0, "BB");
            Assert.That(FindError(game, 0, shadow), Is.Not.Null);
            ((IGameEffects)game.Engine).ChangeLife(0, -13);
            Assert.That(FindError(game, 0, shadow), Is.Null);
        }

        [Test]
        public void PaladinClassTaxesOpponentsInYourTurn()
        {
            var game = Start();
            game.Put(0, Real("Paladin Class"));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, null, At(0)), Is.Not.Null);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, null, At(0)), Is.Null);
        }

        [Test]
        public void PaladinClassAtLevelThreeLeadsTheAttack()
        {
            var game = Start();
            var paladin = game.Put(0, Real("Paladin Class"));
            var first = game.Put(0, Creature("First", "{G}", 1, 1));
            var second = game.Put(0, Creature("Second", "{G}", 1, 1));
            game.GiveMana(0, "CCW");
            game.Use(0, paladin, "Level 2");
            game.ResolveStack();
            game.GiveMana(0, "CCCCW");
            game.Use(0, paladin, "Level 3");
            game.ResolveStack();
            game.Attack((first, At(1)), (second, At(1)));
            game.ResolveStack("First");
            Assert.That((first.Power, first.HasKeyword(Keyword.DoubleStrike), second.Power), Is.EqualTo((3, true, 2)));
        }

        [Test]
        public void SigilOfValorCountsTheOthers()
        {
            var game = Start();
            var knight = game.Put(0, Creature("Knight", "{W}", 1, 1));
            game.Put(0, Creature("Second", "{G}", 1, 1));
            game.Put(0, Creature("Third", "{G}", 1, 1));
            var sigil = game.Put(0, Real("Sigil of Valor"));
            game.GiveMana(0, "C");
            game.Use(0, sigil, "Equip", On(knight));
            game.ResolveStack();
            game.Attack((knight, At(1)));
            game.ResolveStack();
            Assert.That(knight.Power, Is.EqualTo(3), "other than the creature, and not other than the Equipment");
        }

        // ---------------------------------------------------------------- Drawing and discarding

        [Test]
        public void AlmsCollectorSharesTheCards()
        {
            var game = Start(3);
            game.Put(0, Real("Alms Collector"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var (mine, hers) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Resolve(1, MockDecks.Card("Insight", "{U}", "Sorcery", "Draw three cards."), "U");
            Assert.That((game.Player(0).Hand.Count - mine, game.Player(1).Hand.Count - hers), Is.EqualTo((1, 1)));
            game.Resolve(1, MockDecks.Card("Glance", "{U}", "Sorcery", "Draw a card."), "U");
            Assert.That((game.Player(0).Hand.Count - mine, game.Player(1).Hand.Count - hers), Is.EqualTo((1, 2)), "one card is not affected");
        }

        [Test]
        public void SnortHurtsOnlyOpponentsWhoDiscarded()
        {
            var game = Start(3);
            game.Put(0, Glow, ZoneType.Hand);
            game.Resolve(0, Real("Snort"), "CCCR");
            game.Choose(0);
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            game.Choose(1);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 35, 40 }), "an empty hand can be discarded, too");
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 5, 5, 0 }));
        }

        [Test]
        public void KnollspineDragonDrawsForTheDamageOfTheTurn()
        {
            var game = Start();
            var glow = game.Put(0, Glow, ZoneType.Hand);
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, Real("Knollspine Dragon"), "CCCCCRR");
            game.Say(game.Player(1).Name);
            game.ResolveStack("Yes");
            Assert.That((glow.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void ConspiracyTheoristCastsWhatWasDiscarded()
        {
            var game = Start();
            var theorist = game.Put(0, Real("Conspiracy Theorist"));
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1), ZoneType.Hand);
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Forest);
            game.Attack((theorist, At(1)));
            Finish(game);
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "G");
            Assert.That(CanPlay(game, 0, elf), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            Assert.That(CanPlay(game, 0, elf), Is.False, "only this turn");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WaterbendingLessonKeepsTheCardsForWaterbend(bool pays)
        {
            var game = Start();
            game.Put(0, Creature("First", "{G}", 1, 1));
            game.Put(0, Rock);
            game.Resolve(0, Real("Waterbending Lesson"), "CCCU");
            game.Choose(pays ? 0 : game.Options.Count - 1);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(pays ? 3 : 2));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(pays ? 2 : 0));
        }

        // ---------------------------------------------------------------- Attacks and damage

        [Test]
        public void MarkedCreatureOfAssaultSuitFightsForOthers()
        {
            var game = Start(3);
            var suit = game.Put(0, Real("Assault Suit"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.GiveMana(0, "CCC");
            game.Use(0, suit, "Equip", On(bear));
            game.ResolveStack();
            bear.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack("Yes");
            Assert.That((bear.ControllerId, bear.IsTapped, bear.Power), Is.EqualTo((1, false, 4)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0)))), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2)))), Is.Null);
            game.Submit(new DeclareAttackers(1));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(bear.ControllerId, Is.EqualTo(0));
        }

        [Test]
        public void LegionLoyalistHidesCreaturesFromTokens()
        {
            var game = Start();
            var loyalist = game.Put(0, Real("Legion Loyalist"));
            var first = game.Put(0, Creature("First", "{G}", 1, 1));
            var second = game.Put(0, Creature("Second", "{G}", 1, 1));
            game.Resolve(0, MockDecks.Card("Muster", "{W}", "Instant", "Each opponent creates a 1/1 white Soldier creature token."), "W");
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            game.Attack((loyalist, At(1)), (first, At(1)), (second, At(1)));
            game.ResolveStack();
            Assert.That(first.HasKeyword(Keyword.FirstStrike) && first.HasKeyword(Keyword.Trample), Is.True);
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(game.Named(1, "Soldier")[0].InstanceId, first.InstanceId))), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, first.InstanceId))), Is.Null);
        }

        [Test]
        public void WalkingBulwarkLetsDefendersAttackWithTheirToughness()
        {
            var game = Start();
            var bulwark = game.Put(0, Real("Walking Bulwark"));
            game.GiveMana(0, "CC");
            game.Use(0, bulwark, "Until end of turn", On(bulwark));
            game.ResolveStack();
            Assert.That(bulwark.Power, Is.Zero);
            game.Fight(bulwark, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void ElturelSurvivorsCountTheLandsOfWhomTheyAttack()
        {
            var game = Start(3);
            var survivors = game.Put(0, Real("Elturel Survivors"));
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Forest);
            game.Put(2, TestGame.Forest);
            game.Attack((survivors, At(1)));
            Finish(game);
            var token = game.Named(0, "Elturel Survivors").Single(c => c.IsToken);
            Assert.That((survivors.Power, token.Power), Is.EqualTo((3, 1)));
        }

        [Test]
        public void SwashbucklerGivesDoubleStrikeForTreasures()
        {
            var game = Start();
            game.Resolve(0, Real("Swashbuckler Extraordinaire"), "CCR");
            game.ResolveStack();
            var first = game.Put(0, Creature("First", "{G}", 1, 1));
            game.Attack((first, At(1)));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(0);
            for (var i = 0; i < 5 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else if (game.Options.Any(o => o.Contains("First"))) game.Say("First");
                else game.Choose(0);
            }
            Assert.That(first.HasKeyword(Keyword.DoubleStrike), Is.True);
            Assert.That(game.Named(0, "Treasure"), Is.Empty);
        }

        [Test]
        public void AvatarRokusManaLastsUntilTheEndOfCombat()
        {
            var game = Start();
            var roku = game.Put(0, Real("Avatar Roku, Firebender"));
            game.Attack((roku, At(1)));
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(6));
            while (game.State.Decision != DecisionType.DeclareBlockers && game.State.Step != TurnStep.DeclareBlockers && game.State.Step != TurnStep.CombatDamage) game.Pass();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(6));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void StrixhavenStadiumWinsAtTenPoints()
        {
            var game = Start(3);
            var stadium = game.Put(0, Real("Strixhaven Stadium"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            Add(game, stadium, "point", 9);
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).HasLost, Is.True);
            Assert.That(stadium.GetCounters("point"), Is.Zero);
        }

        [Test]
        public void RoseMakesJunkForEachAttackedOpponent()
        {
            var game = Start();
            var rose = game.Put(0, Real("Rose, Cutthroat Raider"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.Attack((rose, At(1)), (bear, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var junk = game.Named(0, "Junk");
            Assert.That(junk.Count, Is.EqualTo(2));
            game.Use(0, junk[0], "Sacrifice");
            Finish(game);
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(1));
        }

        [Test]
        public void NellyBorcaRewardsFightsAmongOpponents()
        {
            var game = Start(3);
            var nelly = game.Put(0, Real("Nelly Borca, Impulsive Accuser"));
            var hers = game.Put(1, Creature("Hers", "{G}", 2, 2));
            game.Attack((nelly, At(2)));
            game.ResolveStack("Hers");
            Assert.That(hers.HasKeyword(Keyword.Menace) && hers.HasKeyword(Keyword.CannotBlock), Is.True);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            var (mine, theirs) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(hers.InstanceId, At(0)))), Is.Not.Null, "it is goaded");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(hers.InstanceId, At(2))));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Hand.Count - mine, game.Player(1).Hand.Count - theirs), Is.EqualTo((1, 1)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VexingRadgullGivesRadiationOnlyOnce(bool hasRadiation)
        {
            var game = Start();
            var gull = game.Put(0, Real("Vexing Radgull"));
            if (hasRadiation) ((IGameEffects)game.Engine).AddPlayerCounters(1, "rad", 1);
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            Add(game, bear, CounterType.PlusOnePlusOne, 1);
            game.Fight(gull, At(1));
            while (game.State.Step != TurnStep.CombatDamage) game.Pass();
            Finish(game);
            Assert.That((game.Player(1).GetCounters("rad"), Counters(bear)), Is.EqualTo(hasRadiation ? (2, 2) : (2, 1)));
        }

        [Test]
        public void TheGitrogSacrificesWhatSaddledIt()
        {
            var game = Start();
            var frog = game.Put(0, Real("The Gitrog, Ravenous Ride"));
            var rider = game.Put(0, Creature("Rider", "{G}", 3, 3));
            game.Put(0, Creature("Other", "{G}", 4, 4));
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Use(0, frog, "Saddle");
            game.Say("Rider");
            game.ResolveStack();
            game.Fight(frog, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game);
            Assert.That(rider.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Battlefield.Count(c => c.Face.IsLand && c.IsTapped), Is.EqualTo(1).Or.EqualTo(2).Or.EqualTo(3));
            Assert.That(game.Player(0).Hand.Count + game.Player(0).Battlefield.Count(c => c.Face.IsLand), Is.EqualTo(4), "three cards were drawn");
        }

        // ---------------------------------------------------------------- Cards from other places

        [Test]
        public void KastralReturnsABirdWithAFinalityCounter()
        {
            var game = Start();
            var kastral = game.Put(0, Real("Kastral, the Windcrested"));
            var gull = game.Put(0, Creature("Gull", "{W}", 1, 1, "Bird"), ZoneType.Graveyard);
            game.Fight(kastral, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            Finish(game);
            Assert.That((gull.Zone, gull.GetCounters("finality")), Is.EqualTo((ZoneType.Battlefield, 1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(0, Murder, "B", On(gull));
            Assert.That(gull.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void DescendantsFuryFindsARelative()
        {
            var game = Start();
            game.Put(0, Real("Descendants' Fury"));
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"));
            var champion = game.PutOnTop(0, Creature("Elf Champion", "{G}", 5, 5, "Elf Warrior"));
            var bear = game.PutOnTop(0, Creature("Grizzly", "{G}", 2, 2));
            game.Fight(elf, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            Finish(game);
            Assert.That((elf.Zone, champion.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Library)));
        }

        [Test]
        public void TashaCastsFromAmongHerPages()
        {
            var game = Start(3);
            var tasha = game.Put(0, Real("Tasha, the Witch Queen"));
            var first = game.Put(1, Bolt, ZoneType.Graveyard);
            var second = game.Put(2, Bolt, ZoneType.Graveyard);
            game.Submit(new ActivateAbility(0, tasha.InstanceId, 0, new[] { On(first), On(second) }));
            Finish(game);
            Assert.That((first.GetCounters("page"), second.GetCounters("page"), game.Player(0).Hand.Count), Is.EqualTo((1, 1, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, tasha, "You may cast a spell");
            Finish(game);
            Assert.That(game.Named(0, "Demon").Count, Is.EqualTo(1));
            Assert.That(new[] { first, second }.Count(c => c.Zone == ZoneType.Exile), Is.EqualTo(1), "one spell only");
        }

        [Test]
        public void TheaterOfHorrorsWaitsForLostLife()
        {
            var game = Start();
            game.Put(0, Real("Theater of Horrors"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 3);
            var elf = game.PutOnTop(0, Creature("Elf", "{G}", 1, 1));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "G");
            Assert.That(CanPlay(game, 0, elf), Is.False);
            ((IGameEffects)game.Engine).ChangeLife(2, -1);
            Assert.That(CanPlay(game, 0, elf), Is.True);
        }

        [Test]
        public void EsperValigarmandaCastsWhatItExiled()
        {
            var game = Start(3);
            var hers = game.Put(1, MockDecks.Card("Insight", "{2}{U}", "Sorcery", "Draw two cards."), ZoneType.Graveyard);
            var his = game.Put(2, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Summon: Esper Valigarmanda"), "CCCR");
            Finish(game);
            Assert.That(hers.Zone == ZoneType.Exile && his.Zone == ZoneType.Exile, Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Draw, 0);
            var cards = game.Player(0).Hand.Count;
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("Bolt");
            Finish(game);
            Assert.That(his.Zone, Is.EqualTo(ZoneType.Graveyard), "two red mana are enough for one red card");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void BringerOfTheLastGiftExchangesTheDead()
        {
            var game = Start(3);
            var mine = game.Put(0, Creature("Mine", "{G}", 1, 1));
            var old = game.Put(1, Creature("Old", "{G}", 1, 1), ZoneType.Graveyard);
            var hers = game.Put(1, Creature("Hers", "{G}", 1, 1));
            var bringer = game.Resolve(0, Real("Bringer of the Last Gift"), "CCCCCCBB");
            Finish(game);
            Assert.That((bringer.Zone, mine.Zone, old.Zone, hers.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void MissionBriefingGivesOneSpellBack()
        {
            var game = Start();
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Mission Briefing"), "UU");
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(game.Options.Any(o => o.Contains("Bolt")) ? game.Options.FindIndex(o => o.Contains("Bolt")) : 0);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            game.PassAround();
            Assert.That((bolt.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 37)));
        }

        [Test]
        public void ZaraBorrowsACreatureForTheAttack()
        {
            var game = Start();
            var zara = game.Put(0, Real("Zara, Renegade Recruiter"));
            var giant = game.Put(1, Creature("Giant", "{7}", 7, 7), ZoneType.Hand);
            game.Attack((zara, At(1)));
            game.ResolveStack("Giant");
            Assert.That((giant.ControllerId, giant.IsTapped, game.State.Combat.Attackers.Any(a => a.CardId == giant.InstanceId)), Is.EqualTo((0, true, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(29));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((giant.Zone, giant.OwnerId), Is.EqualTo((ZoneType.Hand, 1)));
        }

        [Test]
        public void EvercoatUrsineHidesTwoCardsAndPlaysOneEachTime()
        {
            var game = Start();
            for (var i = 0; i < 6; i++) game.PutOnTop(0, Creature("Hidden" + i, "{9}", 1, 1));
            var bear = game.Resolve(0, Real("Evercoat Ursine"), "CCCCG");
            Finish(game);
            Assert.That(game.Player(0).Exile.Count(c => c.Name.StartsWith("Hidden")), Is.EqualTo(2));
            bear.SummoningSickness = false;
            game.Fight(bear, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name.StartsWith("Hidden")), Is.EqualTo(1));
        }

        [Test]
        public void RakdosTheMusclePlaysTheCardsOfOthers()
        {
            var game = Start();
            var rakdos = game.Put(0, Real("Rakdos, the Muscle"));
            game.Put(0, Creature("Offering", "{1}{G}", 1, 1));
            var elf = game.PutOnTop(1, Creature("Their Elf", "{G}", 1, 1));
            var other = game.PutOnTop(1, Creature("Their Other", "{G}", 1, 1));
            game.Use(0, rakdos, "Sacrifice another creature");
            game.Say("Offering", "P1");
            game.ResolveStack();
            Assert.That((elf.Zone, other.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)), "the Offering has mana value 2");
            Assert.That(rakdos.HasKeyword(Keyword.Indestructible) && rakdos.IsTapped, Is.True);
            game.GiveMana(0, "BB");
            game.Submit(new CastSpell(0, elf.InstanceId));
            game.PassAround();
            Assert.That(elf.ControllerId, Is.EqualTo(0));
            game.GiveMana(0, "B");
            Assert.That(CanPlay(game, 0, other), Is.True, "until your next end step, with mana of any type");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            var third = game.PutOnTop(2, Creature("Their Third", "{G}", 1, 1));
            game.Use(0, rakdos, "Sacrifice another creature");
            game.Say("Their Elf", "P2");
            game.ResolveStack();
            Assert.That(third.Zone, Is.EqualTo(ZoneType.Exile), "in the turn of somebody else");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "B");
            Assert.That((CanPlay(game, 0, other), CanPlay(game, 0, third)), Is.EqualTo((false, true)), "the next end step after that is only now");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "B");
            Assert.That(CanPlay(game, 0, third), Is.False);
        }

        [Test]
        public void RakdosTheMuscleInTheTurnOfAnother()
        {
            var game = Start();
            var rakdos = game.Put(0, Real("Rakdos, the Muscle"));
            game.Put(0, Creature("Offering", "{G}", 1, 1));
            game.AdvanceTo(TurnStep.PrecombatMain, 3);
            var elf = game.PutOnTop(1, Creature("Their Elf", "{G}", 1, 1));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Use(0, rakdos, "Sacrifice another creature");
            game.Choose(0);
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(1).Name)));
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            Assert.That(CanPlay(game, 0, elf), Is.True, "until your next end step");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            Assert.That(CanPlay(game, 0, elf), Is.False);
        }

        [Test]
        public void OliviasGuestLeavesWithTheVampires()
        {
            var game = Start();
            var olivia = game.Put(0, Real("Olivia, Crimson Bride"));
            var giant = game.Put(0, Creature("Giant", "{7}", 7, 7), ZoneType.Graveyard);
            game.Attack((olivia, At(1)));
            Finish(game);
            Assert.That((giant.Zone, giant.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(0, Murder, "B", On(olivia));
            game.ResolveStack();
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void KotisCastsCheapSpellsOfTheLibrary()
        {
            var game = Start();
            var kotis = game.Put(0, Real("Kotis, the Fangkeeper"));
            var cheap = game.PutOnTop(1, Creature("Cheap", "{1}{G}", 1, 1));
            var dear = game.PutOnTop(1, Creature("Dear", "{2}{G}", 1, 1));
            game.Fight(kotis, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("Dear")), Is.False);
            game.Say("Cheap");
            Finish(game);
            Assert.That((cheap.ControllerId, cheap.Zone, dear.Zone), Is.EqualTo((0, ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void DanithaArrivesWithHerSword()
        {
            var game = Start();
            var blade = game.Put(0, MockDecks.Card("Blade", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {3}"), ZoneType.Graveyard);
            var danitha = game.Resolve(0, Real("Danitha, Benalia's Hope"), "CCCCW");
            Finish(game);
            Assert.That((blade.AttachedToId, danitha.Power), Is.EqualTo(((int?)danitha.InstanceId, 6)));
        }

        // ---------------------------------------------------------------- Copies and choices

        [Test]
        public void SylvanOfferingAsksForTwoOpponents()
        {
            var game = Start(3);
            var spell = game.Put(0, Real("Sylvan Offering"), ZoneType.Hand);
            game.GiveMana(0, "CCCG");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            game.PassAround();
            game.Choose(ChoiceType.Player, game.Player(1).Name, 0);
            game.Choose(ChoiceType.Player, game.Player(2).Name, 0);
            Assert.That(game.State.Players.Select(p => p.Battlefield.Count(c => c.Name == "Treefolk" && c.Power == 3)), Is.EqualTo(new[] { 1, 1, 0 }));
            Assert.That(game.State.Players.Select(p => p.Battlefield.Count(c => c.Name == "Elf Warrior")), Is.EqualTo(new[] { 3, 0, 3 }));
        }

        [Test]
        public void ConsumingTideAsksTheActivePlayerFirst()
        {
            var game = Start(3);
            var keep = game.Put(0, Glow);
            var gone = game.Put(0, Rock);
            var hers = game.Put(1, Rock);
            var hersToo = game.Put(1, Glow);
            var forest = game.Put(1, TestGame.Forest);
            game.Resolve(0, Real("Consuming Tide"), "CCUU");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Glow");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Rock");
            Finish(game);
            Assert.That((keep.Zone, gone.Zone, hers.Zone, hersToo.Zone, forest.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, ZoneType.Battlefield, ZoneType.Hand, ZoneType.Battlefield)));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1), "nobody has more cards than you");
        }

        [Test]
        public void BonusRoundCopiesForWhoeverCasts()
        {
            var game = Start();
            game.Resolve(0, Real("Bonus Round"), "CRR");
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            while (game.State.DecisionPlayerId != 1) game.Pass();
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say(game.Player(2).Name);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((37, 37)));
        }

        [Test]
        public void EverythingComesToDustSparesTheFamilyOfTheHelpers()
        {
            var game = Start();
            var helper = game.Put(0, Creature("Helper", "{W}", 1, 1, "Elf"));
            var cousin = game.Put(1, Creature("Cousin", "{W}", 1, 1, "Elf Warrior"));
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            var (rock, glow, forest) = (game.Put(1, Rock), game.Put(1, Glow), game.Put(1, TestGame.Forest));
            var spell = game.Put(0, Real("Everything Comes to Dust"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCCWW");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That((helper.IsTapped, helper.Zone, cousin.Zone), Is.EqualTo((true, ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That((bear.Zone, rock.Zone, glow.Zone, forest.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)));
        }

        [Test]
        public void ShredderAttacksEverybodyAndHalvesTheirLife()
        {
            var game = Start(3);
            var shredder = game.Put(0, Real("Shredder, Shadow Master"));
            game.Attack((shredder, At(1)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Shredder, Shadow Master").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((17, 17)));
            Assert.That(game.Named(0, "Shredder, Shadow Master").Count, Is.EqualTo(1));
        }

        [Test]
        public void BrassKnucklesComeInPairs()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.Resolve(0, Real("Brass Knuckles"), "CCCC");
            game.ResolveStack();
            var pair = game.Named(0, "Brass Knuckles");
            Assert.That(pair.Count, Is.EqualTo(2));
            game.GiveMana(0, "CC");
            game.Use(0, pair[0], "Equip", On(bear));
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.DoubleStrike), Is.False);
            game.Use(0, pair[1], "Equip", On(bear));
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.DoubleStrike), Is.True);
        }

        [Test]
        public void UlalekCopiesSpellsAndAbilities()
        {
            var game = Start();
            game.Put(0, Real("Ulalek, Fused Atrocity"));
            var eldrazi = game.Put(0, Creature("Drifter", "{4}", 4, 4, "Eldrazi"), ZoneType.Hand);
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Waste", "", "Land", "{T}: Add {C}."));
            game.GiveMana(0, "CCCC");
            game.Submit(new CastSpell(0, eldrazi.InstanceId));
            Finish(game);
            Assert.That(game.Named(0, "Drifter").Count, Is.EqualTo(2));
        }

        [Test]
        public void JudithMakesASpellDeadly()
        {
            var game = Start();
            game.Put(0, Real("Judith, Carnage Connoisseur"));
            var giant = game.Put(1, Creature("Giant", "{7}", 7, 7));
            game.Cast(0, Bolt, "R", On(giant));
            game.Choose(0);
            game.ResolveStack();
            Assert.That((giant.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 43)));
        }

        // ---------------------------------------------------------------- Sizes and counters

        [TestCase("Meteor Strikes", "CC", 4, 6)]
        [TestCase("Final Heaven", "CCCCCCG", 6, 9)]
        public void TifasLimitBreakMultiplies(string mode, string mana, int power, int toughness)
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 3));
            var spell = game.Put(0, Real("Tifa's Limit Break"), ZoneType.Hand);
            game.GiveMana(0, "G" + mana);
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Say(mode);
            Finish(game);
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((power, toughness)));
        }

        [Test]
        public void FireballDividesEvenlyAndCostsMoreForMoreTargets()
        {
            var game = Start();
            var spell = game.Put(0, Real("Fireball"), ZoneType.Hand);
            game.GiveMana(0, "RCCCCC");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, spell.InstanceId, targets: new[] { At(1), At(2) }, x: 5)), Is.Not.Null);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(1), At(2) }, x: 5));
            game.PassAround();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((38, 38)));
        }

        [Test]
        public void CallTheSpiritDragonsNeedsFiveDifferentDragons()
        {
            var game = Start(3);
            game.Put(0, Real("Call the Spirit Dragons"));
            var colors = new[] { "W", "U", "B", "R" };
            foreach (var color in colors) game.Put(0, Creature("Dragon " + color, "{" + color + "}", 4, 4, "Dragon"));
            var all = game.Put(0, Creature("Rainbow", "{W}{U}{B}{R}{G}", 4, 4, "Dragon"));
            Assert.That(all.HasKeyword(Keyword.Indestructible), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            for (var i = 0; i < 10 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass(); else game.Say("Rainbow");
            }
            Assert.That((Counters(all), game.State.IsGameOver), Is.EqualTo((5, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            for (var i = 0; i < 10 && !game.State.IsGameOver && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass(); else game.Choose(game.Options.FindIndex(o => o.Contains("Dragon ")) is var index && index >= 0 ? index : 0);
            }
            Assert.That(game.State.IsGameOver, Is.True);
        }

        [Test]
        public void GarnetTurnsLoreIntoStrength()
        {
            var game = Start();
            var garnet = game.Put(0, Real("Garnet, Princess of Alexandria"));
            var first = game.Put(0, MockDecks.Card("Tale", "{W}", "Enchantment — Saga", "I, II, III — You gain 1 life."));
            var second = game.Put(0, MockDecks.Card("Story", "{W}", "Enchantment — Saga", "I, II, III — You gain 1 life."));
            foreach (var saga in new[] { first, second }) Add(game, saga, "lore", 2);
            Finish(game);
            var lore = first.GetCounters("lore") + second.GetCounters("lore");
            game.Attack((garnet, At(1)));
            Finish(game);
            Assert.That((Counters(garnet), first.GetCounters("lore") + second.GetCounters("lore")), Is.EqualTo((2, lore - 2)));
        }

        [Test]
        public void FelisaCountsAllKindsOfCounters()
        {
            var game = Start();
            game.Put(0, Real("Felisa, Fang of Silverquill"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            Add(game, bear, CounterType.PlusOnePlusOne, 2);
            Add(game, bear, "charge", 1);
            game.Resolve(0, Murder, "B", On(bear));
            game.ResolveStack();
            Assert.That(game.Named(0, "Inkling").Count, Is.EqualTo(3));
            Assert.That(game.Named(0, "Inkling").All(c => c.IsTapped && c.HasKeyword(Keyword.Flying)), Is.True);
        }

        [Test]
        public void TorgalGreetsTheFirstHuman()
        {
            var game = Start();
            game.Put(0, Real("Torgal, A Fine Hound"));
            game.Put(0, Creature("Pup", "{G}", 1, 1, "Dog"));
            var first = game.Resolve(0, Creature("First", "{G}", 1, 1, "Human"), "G");
            game.ResolveStack();
            var second = game.Resolve(0, Creature("Second", "{G}", 1, 1, "Human"), "G");
            game.ResolveStack();
            Assert.That((Counters(first), Counters(second)), Is.EqualTo((2, 0)));
        }

        [Test]
        public void HauntedOneHelpsTheWholeFamily()
        {
            var game = Start();
            game.Put(0, Real("Haunted One"));
            var commander = game.Put(0, Creature("Captain", "{W}", 2, 2, "Elf"), isCommander: true);
            var cousin = game.Put(0, Creature("Cousin", "{W}", 1, 1, "Elf"));
            var other = game.Put(0, Creature("Other", "{W}", 1, 1));
            game.Attack((commander, At(1)));
            game.ResolveStack();
            Assert.That((commander.Power, cousin.Power, other.Power), Is.EqualTo((4, 3, 1)));
            game.Resolve(0, MockDecks.Card("Doom", "{B}", "Instant", "Destroy target creature."), "B", On(cousin));
            game.ResolveStack();
            Assert.That((cousin.Zone, Counters(cousin)), Is.EqualTo((ZoneType.Battlefield, 1)), "it has undying");
        }

        [Test]
        public void IridescentHornbeetleCountsCountersOfTheTurn()
        {
            var game = Start();
            game.Put(0, Real("Iridescent Hornbeetle"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.Resolve(0, MockDecks.Card("Growth", "{G}", "Sorcery", "Put three +1/+1 counters on target creature you control."), "G", On(bear));
            game.Resolve(0, Murder, "B", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(3));
        }

        [TestCase(40, 4, false)]
        [TestCase(41, 5, true)]
        [TestCase(50, 10, true)]
        public void ElendaGrowsWithYourLife(int life, int power, bool hasMenace)
        {
            var game = Start();
            var elenda = game.Put(0, Real("Elenda, Saint of Dusk"));
            if (life > 40) ((IGameEffects)game.Engine).ChangeLife(0, life - 40);
            Assert.That((elenda.Power, elenda.HasKeyword(Keyword.Menace)), Is.EqualTo((power, hasMenace)));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, null, On(elenda)), Is.Not.Null, "hexproof from instants");
        }

        [Test]
        public void AkromaCountsKeywords()
        {
            var game = Start();
            game.Put(0, Real("Akroma, Vision of Ixidor"));
            var bird = game.Put(0, MockDecks.Card("Bird", "{W}", "Creature — Bird", "Flying, vigilance\nProtection from black\nProtection from red", 1, 1));
            var plain = game.Put(0, Creature("Plain", "{W}", 1, 1));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That((bird.Power, plain.Power), Is.EqualTo((4, 1)));
        }

        [Test]
        public void IdolOfFalseGodsAwakesWithEightCounters()
        {
            var game = Start();
            var idol = game.Put(0, Real("Idol of False Gods"));
            Add(game, idol, CounterType.PlusOnePlusOne, 7);
            Assert.That(idol.IsCreature, Is.False);
            Add(game, idol, CounterType.PlusOnePlusOne, 1);
            Assert.That((idol.IsCreature, idol.Power, idol.Effective.HasType("Artifact")), Is.EqualTo((true, 8, true)));
            var theirs = game.Put(1, Rock);
            game.Attack((idol, At(1)));
            Finish(game);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard), "annihilator 2");
        }

        [TestCase(0, true)]
        [TestCase(1, false)]
        [TestCase(2, true)]
        public void SabSunenAttacksWithAnEvenNumberOfCounters(int counters, bool canAttack)
        {
            var game = Start();
            var god = game.Put(0, Real("Sab-Sunen, Luxa Embodied"));
            if (counters > 0) Add(game, god, CounterType.PlusOnePlusOne, 1);
            if (counters > 1) Add(game, god, "charge", 1);
            while (game.State.Step != TurnStep.DeclareAttackers && game.State.Step != TurnStep.EndOfCombat && game.State.Step != TurnStep.PostcombatMain) game.Pass();
            Assert.That(game.State.Decision == DecisionType.DeclareAttackers &&
                ActionRules.GetError(game.State, new DeclareAttackers(0, new AttackDeclaration(god.InstanceId, At(1)))) == null, Is.EqualTo(canAttack));
        }

        [Test]
        public void SabSunenDrawsWithAnOddNumberOfCounters()
        {
            var game = Start();
            var god = game.Put(0, Real("Sab-Sunen, Luxa Embodied"));
            Add(game, god, CounterType.PlusOnePlusOne, 1);
            Add(game, god, "charge", 1);
            game.AdvanceTo(TurnStep.PostcombatMain);
            var cards = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That((Counters(god), game.Player(0).Hand.Count - cards), Is.EqualTo((2, 3)), "three counters are odd, so two cards and the one of the turn");
        }

        // ---------------------------------------------------------------- Things that are not allowed

        [Test]
        public void ReflectorMageBansTheNameForATurn()
        {
            var game = Start();
            var hers = game.Put(1, Creature("Hers", "{0}", 2, 2));
            game.Resolve(0, Real("Reflector Mage"), "CWU");
            Finish(game);
            Assert.That(hers.Zone, Is.EqualTo(ZoneType.Hand));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanPlay(game, 1, hers), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanPlay(game, 1, hers), Is.True);
        }

        [Test]
        public void AngelOfJubilationBansPaymentsForEverybody()
        {
            var game = Start();
            game.Put(0, Real("Angel of Jubilation"));
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            var altar = game.Put(1, MockDecks.Card("Altar", "{0}", "Artifact", "Sacrifice a creature: You gain 1 life."));
            var well = game.Put(1, MockDecks.Card("Well", "{0}", "Artifact", "Pay 1 life: Draw a card."));
            var mill = game.Put(1, MockDecks.Card("Mill", "{0}", "Artifact", "Sacrifice an artifact: You gain 1 life."));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((CanUse(game, 1, altar), CanUse(game, 1, well), CanUse(game, 1, mill)), Is.EqualTo((false, false, true)));
            game.Resolve(1, MockDecks.Card("Edict", "{B}", "Sorcery", "Each player sacrifices a creature of their choice."), "B");
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard), "an effect can still do it");
        }

        [Test]
        public void HithlainRopeGoesRoundTheTable()
        {
            var game = Start();
            var rope = game.Put(0, Real("Hithlain Rope"));
            game.GiveMana(0, "CC");
            game.Use(0, rope, "Draw a card");
            game.ResolveStack();
            Assert.That((rope.ControllerId, game.Player(0).Hand.Count), Is.EqualTo((3, 1)));
            ((IGameEffects)game.Engine).Sacrifice(new[] { rope.InstanceId });
            Assert.That(rope.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Planeswalkers

        [Test]
        public void KaitoIsACreatureOnlyInYourTurn()
        {
            var game = Start();
            var kaito = game.Put(0, Real("Kaito, Bane of Nightmares"));
            Assert.That((kaito.IsCreature, kaito.Power, kaito.Toughness, kaito.HasKeyword(Keyword.Hexproof), kaito.Effective.HasType("Planeswalker")), Is.EqualTo((true, 3, 4, true, false)));
            var loyalty = kaito.GetCounters(CounterType.Loyalty);
            game.Use(0, kaito, "You get an emblem");
            game.ResolveStack();
            Assert.That((kaito.Power, kaito.GetCounters(CounterType.Loyalty)), Is.EqualTo((4, loyalty + 1)));
            game.Resolve(0, Bolt, "R", On(kaito));
            Assert.That(kaito.GetCounters(CounterType.Loyalty), Is.EqualTo(loyalty + 1), "damage does not take the loyalty of a creature");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((kaito.IsCreature, kaito.Effective.HasType("Planeswalker")), Is.EqualTo((false, true)));
        }

        [Test]
        public void SorinTakesWhatHeDestroys()
        {
            var game = Start();
            var sorin = game.Put(0, Real("Sorin, Lord of Innistrad"));
            Add(game, sorin, CounterType.Loyalty, 5);
            var hers = game.Put(1, Creature("Hers", "{G}", 2, 2));
            var walker = game.Put(1, Real("Tezzeret, Betrayer of Flesh"));
            game.Submit(new ActivateAbility(0, sorin.InstanceId, 2, new[] { On(hers), On(walker) }));
            Finish(game);
            Assert.That((hers.ControllerId, hers.Zone, walker.ControllerId, walker.Zone), Is.EqualTo((0, ZoneType.Battlefield, 0, ZoneType.Battlefield)));
        }

        [Test]
        public void YorionReturnsItsGuestsAtTheEndStep()
        {
            var game = Start();
            var glow = game.Put(0, Glow);
            var rock = game.Put(0, Rock);
            game.Resolve(0, Real("Yorion, Sky Nomad"), "CCCWW");
            Finish(game);
            Assert.That(new[] { glow, rock }.Any(c => c.Zone == ZoneType.Exile), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((glow.Zone, rock.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void LightningRunnerPaysForAnotherCombat()
        {
            var game = Start();
            var runner = game.Put(0, Real("Lightning Runner"));
            ((IGameEffects)game.Engine).AddPlayerCounters(0, "energy", 6);
            game.Attack((runner, At(1)));
            game.ResolveStack();
            game.Choose(0);
            Finish(game);
            Assert.That((runner.IsTapped, game.Player(0).GetCounters("energy")), Is.EqualTo((false, 0)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
        }
    }
}

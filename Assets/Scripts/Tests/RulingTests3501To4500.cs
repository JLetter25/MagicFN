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
    /// <summary>What the official rulings say about cards that are ranked 3,501 to 4,500 in Commander.</summary>
    public sealed class RulingTests3501To4500
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string name) => RealTwoFacedCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static CardDefinition Named(string name, int power, int toughness, string subtype = "Beast") => MockDecks.Creature(name, "{G}", subtype, power, toughness);
        private static CardDefinition Artifact(string name, int cost = 1) => MockDecks.Card(name, "{" + cost + "}", "Artifact", "");

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        /// <summary>The others pass until this player may act.</summary>
        private static void HandOver(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static void EmptyHand(TestGame game, int player) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);


        [Test]
        public void AzulasCopyOfACreatureIsNotCreated()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If an effect would create one or more tokens under your control, it creates twice that many of those tokens instead."));
            var azula = game.Put(0, Real("Fire Lord Azula"));
            game.Attack((azula, At(1)));
            AnswerAll(game);
            game.GiveMana(0, "G");
            game.Cast(0, MockDecks.Card("Owl", "{G}", "Creature — Bird", "Flash", 1, 1), "");
            AnswerAll(game);
            Assert.That(game.Named(0, "Owl").Count, Is.EqualTo(2));
        }

        [Test]
        public void GrievousWoundHalvesOnceForTheDamageOfACombat()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Creature(2, 2)), game.Put(0, Creature(2, 2)));
            game.Resolve(0, Real("Grievous Wound"), "BBCCC", At(1));
            game.Attack((one, At(1)), (two, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(18));
            game.Resolve(0, Instant("~ deals 1 damage to any target."), "G", At(1));
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(8), "17, and half of it rounded up is 9.");
            Effects(game).ChangeLife(1, 5);
            Assert.That(game.Player(1).Life, Is.EqualTo(8));
        }

        [Test]
        public void RiverKelpieDrawsForItselfAndForWhatReturnsWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("River Kelpie"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
            var spell = game.Put(0, Sorcery("You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Flashback"));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3), "A spell from a graveyard triggers one of them.");
            game.Put(0, Enchantment("You may play lands from your graveyard."));
            var land = game.Put(0, Forest, ZoneType.Graveyard);
            game.Submit(new PlayLand(0, land.InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(4));
        }

        [Test]
        public void CountersThatAreThereWhenItDiesCountBeforeTheyCancel()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Hooded Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGCCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 3));
            game.ResolveStack();
            Effects(game).AddCounters(hydra.InstanceId, CounterType.MinusOneMinusOne, 4);
            game.Pass();
            AnswerAll(game);
            Assert.That((hydra.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void ModularGivesTheCountersFromBeforeTheMinusCounters()
        {
            var game = new TestGame().Main();
            var golem = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            var ravager = game.Cast(0, Real("Arcbound Ravager"), "CC");
            game.ResolveStack();
            Effects(game).AddCounters(ravager.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Resolve(0, Instant("Put three -1/-1 counters on target creature."), "G", On(ravager));
            AnswerAll(game);
            Assert.That((ravager.Zone, Counters(golem)), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void HoodedHydraGetsFiveCountersAsItTurnsFaceUp()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Hooded Hydra"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, faceIndex: hydra.PlayableFaces.Last()));
            game.ResolveStack();
            Assert.That(Stats(hydra), Is.EqualTo((2, 2)));
            game.GiveMana(0, "CCCGG");
            game.Use(0, hydra, "morph cost");
            Assert.That((Stats(hydra), game.State.Stack.Count), Is.EqualTo(((5, 5), 0)));
        }

        [Test]
        public void PlagueBelcherSeesZombiesThatDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Plague Belcher"));
            game.Put(0, Creature(2, 2, subtype: "Zombie"));
            game.Put(1, Creature(2, 2, subtype: "Zombie"));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((40, 39, 39)));
        }

        [Test]
        public void EdricRewardsAnybodyWhoHurtsAnOpponentOfYours()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Edric, Spymaster of Trest"));
            var (one, two) = (game.Put(1, Creature(2, 2)), game.Put(1, Creature(3, 3)));
            var hands = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Attack((one, At(2)), (two, At(0)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hands.Item1, game.Player(1).Hand.Count - hands.Item2), Is.EqualTo((0, 1)));
        }

        [Test]
        public void ThryxHelpsOtherSpellsAndNotItself()
        {
            var game = new TestGame().Main();
            var thryx = game.Put(0, Real("Thryx, the Sudden Storm"), ZoneType.Hand);
            game.GiveMana(0, "UUCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == thryx.InstanceId), Is.False);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, thryx.InstanceId));
            game.ResolveStack();
            var (big, small) = (game.Put(0, MockDecks.Card("Large", "{4}{U}", "Sorcery", "You gain 5 life."), ZoneType.Hand), game.Put(0, MockDecks.Card("Small", "{3}{U}", "Sorcery", "You gain 3 life."), ZoneType.Hand));
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, big.InstanceId));
            game.Cast(0, Instant("Counter target spell."), "G", On(big));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, small.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
            game.Cast(0, Instant("Counter target spell."), "G", On(small));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void ArahboSeesTheCatsThatEnterWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Arahbo, the First Fang"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, Creature(2, 2, subtype: "Cat"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsToken), Stats(game.Player(0).Battlefield.First(c => c.IsToken))), Is.EqualTo((3, (2, 2))));
        }

        [Test]
        public void NimDeathmantleMakesABlackZombieAndNothingElse()
        {
            var game = new TestGame().Main();
            var mantle = game.Put(0, Real("Nim Deathmantle"));
            var elf = game.Put(0, MockDecks.Card("Steel Elf", "{G}{W}", "Artifact Creature — Elf Druid", "", 1, 1));
            game.GiveMana(0, "CCCC");
            game.Use(0, mantle, "Equip", On(elf));
            AnswerAll(game);
            Assert.That((string.Concat(elf.Effective.Colors), elf.Effective.HasType("Elf"), elf.Effective.HasType("Zombie"), elf.Effective.HasType("Artifact"), Stats(elf)), Is.EqualTo(("B", false, true, true, (3, 3))));
            game.GiveMana(0, "CCCC");
            game.Resolve(0, Instant("Destroy target creature."), "G", On(elf));
            AnswerAll(game);
            Assert.That((elf.Zone, mantle.AttachedToId, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, (int?)elf.InstanceId, 0)));
        }

        [Test]
        public void TifaGivesOneMoreCombatOnlyInTheFirst()
        {
            var game = new TestGame().Main();
            var tifa = game.Put(0, Real("Tifa, Martial Artist"));
            var giant = game.Put(0, Creature(7, 7));
            game.Attack((tifa, At(1)), (giant, At(2)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((tifa.IsTapped, giant.IsTapped), Is.EqualTo((false, false)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(giant.InstanceId, At(1))));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That(giant.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.PostcombatMain));
        }

        [Test]
        public void SpeciesSpecialistSeesThoseThatDieWithIt()
        {
            var game = new TestGame().Main();
            var specialist = game.Cast(0, Real("Species Specialist"), "BBCC");
            game.ResolveStack();
            game.Choose(ChoiceType.CreatureType, "Human");
            game.Put(1, Creature(1, 1, subtype: "Human"));
            game.Put(1, Creature(1, 1, subtype: "Elf"));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((specialist.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void SidisiMakesOneZombieForSeveralCreatureCards()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.PutOnTop(0, Bear);
            game.Cast(0, Real("Sidisi, Brood Tyrant"), "BGUC");
            AnswerAll(game);
            Assert.That((game.Player(0).Graveyard.Count, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((3, 1)));
        }

        [Test]
        public void ACreatureThatIsGoneStillExplores()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Path of Discovery"));
            var top = game.PutOnTop(0, Forest);
            var bear = game.Cast(0, Bear, "GG");
            while (bear.Zone != ZoneType.Battlefield) game.Pass();
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Graveyard);
            AnswerAll(game);
            Assert.That((bear.Zone, top.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void OzaiKeepsItsManaAsRed()
        {
            var game = new TestGame().Main();
            var ozai = game.Put(0, Real("Ozai, the Phoenix King"));
            game.GiveMana(0, "GGGWWU");
            Assert.That((ozai.HasKeyword(Keyword.Flying), ozai.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That((game.Player(0).ManaPool[ManaType.R], game.Player(0).ManaPool.Total), Is.EqualTo((6, 6)));
        }

        [Test]
        public void SpellstutterSpriteCountsAgainWhenItResolves()
        {
            foreach (var isKilled in new[] { false, true })
            {
                var game = new TestGame().Main(1);
                var faerie = game.Put(0, Creature(1, 1, subtype: "Faerie"));
                var spell = game.Cast(1, MockDecks.Card("Draught", "{1}{G}", "Sorcery", "You gain 4 life."), "GG");
                HandOver(game, 0);
                var sprite = game.Cast(0, Real("Spellstutter Sprite"), "UC");
                while (sprite.Zone != ZoneType.Battlefield) game.Pass();
                if (game.State.PendingChoice != null) game.Choose(0);
                Assert.That(game.State.Stack.Count, Is.EqualTo(2));
                if (isKilled) Effects(game).MoveCards(new[] { faerie.InstanceId }, ZoneType.Graveyard);
                AnswerAll(game);
                Assert.That((spell.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, isKilled ? 44 : 40)));
            }
        }

        [Test]
        public void WallOfRootsGivesManaOnceInEveryTurn()
        {
            var game = new TestGame().Main();
            var wall = game.Put(0, Real("Wall of Roots"));
            System.Collections.Generic.List<TapForMana> Mana() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == wall.InstanceId).ToList();
            game.Submit(Mana().Single());
            Assert.That((wall.Toughness, game.Player(0).ManaPool[ManaType.G], game.State.Stack.Count), Is.EqualTo((4, 1, 0)));
            Assert.That(Mana(), Is.Empty);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            HandOver(game, 0);
            game.Submit(Mana().Single());
            Assert.That(wall.Toughness, Is.EqualTo(3));
        }

        [Test]
        public void LeylineOfTheVoidLetsTokensDieAndCardsBeDiscarded()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Leyline of the Void"));
            game.Put(0, Enchantment("Whenever a creature an opponent controls dies, you gain 10 life.\nWhenever an opponent discards a card, you gain 1 life."));
            game.Resolve(0, Sorcery("Each opponent creates a 1/1 green Elf creature token."), "G");
            var bear = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 70)));
            game.Resolve(0, Sorcery("Target opponent discards a card."), "G", At(1));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Graveyard.Count, game.Player(1).Exile.Count), Is.EqualTo((71, 0, 2)));
        }

        [Test]
        public void TorporOrbStopsLandfallOnlyForCreatures()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Torpor Orb"));
            game.Put(0, Enchantment("Landfall — Whenever a land you control enters, you gain 1 life.\nWhenever a creature you control enters, you gain 1 life."));
            game.Resolve(0, Creature(1, 1, "~ enters with a +1/+1 counter on it.\nWhen ~ enters, you gain 1 life."), "G");
            var arbor = game.Put(0, MockDecks.Card("Arbor", "", "Land Creature — Forest Dryad", "", 1, 1), ZoneType.Hand);
            game.Submit(new PlayLand(0, arbor.InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Assert.That(game.Player(0).Battlefield.Count(c => Counters(c) == 1), Is.EqualTo(1));
            game.Put(0, Enchantment("You may play an additional land on each of your turns."));
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void NeyaliTriggersForEachPlayerThatTokensAttack()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Neyali, Suns' Vanguard"));
            game.Resolve(0, Sorcery("Create three 1/1 red Rebel creature tokens with haste."), "G");
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            game.Attack((tokens[0], At(1)), (tokens[1], At(1)), (tokens[2], At(2)));
            AnswerAll(game);
            Assert.That((game.Player(0).Exile.Count, tokens[0].HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((2, true)));
        }

        [Test]
        public void PutridGoblinComesBackAsLongAsItsCounterIsGone()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Real("Putrid Goblin"));
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Instant("Destroy target creature."), "G", On(goblin));
                AnswerAll(game);
                Assert.That((goblin.Zone, goblin.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((ZoneType.Battlefield, 1)));
                game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(goblin));
                Assert.That((Counters(goblin), goblin.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((0, 0)));
            }
        }

        [Test]
        public void KrarkReturnsTheSpellOrCopiesIt()
        {
            var results = new System.Collections.Generic.HashSet<int>();
            var game = new TestGame().Main();
            game.Put(0, Real("Krark, the Thumbless"));
            var spell = game.Put(0, Sorcery("You gain 3 life."), ZoneType.Hand);
            for (var i = 0; i < 12 && spell.Zone == ZoneType.Hand; i++)
            {
                var life = game.Player(0).Life;
                game.GiveMana(0, "G");
                game.Submit(new CastSpell(0, spell.InstanceId));
                AnswerAll(game);
                results.Add(game.Player(0).Life - life);
                Assert.That(game.Player(0).Life - life, Is.EqualTo(spell.Zone == ZoneType.Hand ? 0 : 6));
            }
            Assert.That(results.Contains(6), Is.True);
        }

        [Test]
        public void IncarnationTechniqueIsDemonstrated()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1 }) for (var i = 0; i < 10; i++) game.PutOnTop(player, Bear);
            game.Cast(0, Real("Incarnation Technique"), "BCCCC");
            game.Pass();
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count, game.Player(1).Battlefield.Count, game.Player(2).Battlefield.Count, game.Player(0).Graveyard.Count, game.Player(1).Graveyard.Count),
                Is.EqualTo((2, 1, 0, 9, 4)));
        }

        [Test]
        public void WhiteLotusTileCountsTheTypeThatMostShare()
        {
            var game = new TestGame().Main();
            var tile = game.Put(0, Real("White Lotus Tile"));
            foreach (var type in new[] { "Human Soldier", "Warrior Ally", "Warrior", "Human Warrior" }) game.Put(0, Creature(1, 1, subtype: type));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == tile.InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void AetherworksMarvelCountsItselfAndTokens()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Aetherworks Marvel"));
            game.Resolve(0, Sorcery("Create two 1/1 green Elf creature tokens."), "G");
            game.Put(0, Forest);
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(4));
        }

        [Test]
        public void OnlyTheKnightExemplarIsDestroyed()
        {
            foreach (var number in new[] { 1, 2 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < number; i++) game.Put(0, Real("Knight Exemplar"));
                var knight = game.Put(0, Creature(2, 2, subtype: "Knight"));
                game.Resolve(0, Sorcery("Destroy all creatures."), "G");
                Assert.That((knight.Zone, game.Named(0, "Knight Exemplar").Count), Is.EqualTo((ZoneType.Battlefield, number == 1 ? 0 : 2)));
            }
        }

        [Test]
        public void WhatStoneOfErechExilesDoesNotDie()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Stone of Erech"));
            var texts = "When ~ dies, you gain 5 life.";
            var (own, other) = (game.Put(0, Creature(1, 1, texts)), game.Put(1, Creature(1, 1, texts)));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((own.Zone, other.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, 45, 40)));
        }

        [Test]
        public void DetectionTowerFindsWhatHidesForItsControllerOnly()
        {
            var game = new TestGame().Main();
            var tower = game.Put(0, Real("Detection Tower"));
            var (hidden, black) = (game.Put(1, Creature(2, 2, "Hexproof")), game.Put(1, Creature(2, 2, "Hexproof from red")));
            game.Put(1, Enchantment("You have hexproof."));
            game.GiveMana(0, "C");
            game.Use(0, tower, "hexproof");
            AnswerAll(game);
            var late = game.Put(1, Creature(2, 2, "Hexproof"));
            var shock = MockDecks.Card("Spark", "{R}", "Instant", "Spark deals 2 damage to any target.");
            foreach (var target in new[] { On(hidden), On(black), On(late), At(1) }) game.Resolve(0, shock, "R", target);
            Assert.That((hidden.Zone, black.Zone, late.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, 38)));
        }

        [Test]
        public void FrontlineMedicHelpsThoseThatAreThere()
        {
            var game = new TestGame().Main();
            var medic = game.Put(0, Real("Frontline Medic"));
            var (one, two) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1)));
            game.Attack((medic, At(1)), (one, At(2)), (two, At(3)));
            AnswerAll(game);
            var late = game.Put(0, Creature(1, 1));
            Assert.That((medic.HasKeyword(Keyword.Indestructible), one.HasKeyword(Keyword.Indestructible), late.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void FrontlineMedicCountersOnlyWithXInTheCost()
        {
            var game = new TestGame().Main(1);
            var medic = game.Put(0, Real("Frontline Medic"));
            var plain = game.Cast(1, Sorcery("You gain 1 life."), "G");
            HandOver(game, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == medic.InstanceId), Is.False);
            game.ResolveStack();
            var spell = game.Put(1, MockDecks.Card("Torrent", "{X}{G}", "Sorcery", "You gain X life."), ZoneType.Hand);
            game.GiveMana(1, "GCC");
            game.Submit(new CastSpell(1, spell.InstanceId, x: 2));
            HandOver(game, 0);
            game.Use(0, medic, "Counter", On(spell));
            AnswerAll(game);
            Assert.That((plain.Zone, spell.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 41)));
        }

        [Test]
        public void NibelheimAflameUsesThePowerThatItHasNow()
        {
            var game = new TestGame().Main();
            var (own, other, second) = (game.Put(0, Creature(2, 2)), game.Put(1, Creature(4, 4)), game.Put(0, Creature(1, 5)));
            game.Cast(0, Real("Nibelheim Aflame"), "RRCC", On(own));
            game.Cast(0, Instant("Target creature gets +2/+0 until end of turn."), "G", On(own));
            AnswerAll(game);
            Assert.That((own.Zone, other.Zone, second.DamageMarked), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 4)));
        }

        [Test]
        public void OthersAreOtherThanTheCreaturesOfTheSpell()
        {
            foreach (var name in new[] { "Martial Coup", "White Sun's Twilight" })
            {
                var game = new TestGame().Main();
                var foe = game.Put(1, Bear);
                var spell = game.Put(0, Real(name), ZoneType.Hand);
                game.GiveMana(0, "WWCCCCC");
                game.Submit(new CastSpell(0, spell.InstanceId, x: 5));
                AnswerAll(game);
                Assert.That((foe.Zone, game.Player(0).Battlefield.Count), Is.EqualTo((ZoneType.Graveyard, 5)), name);
            }
            foreach (var (name, mana, zone, end) in new[]
            {
                ("Too Greedily, Too Deep", "BRCCCCC", ZoneType.Graveyard, ZoneType.Graveyard), ("Waltz of Rage", "RRCCC", ZoneType.Battlefield, ZoneType.Graveyard),
                ("Chandra's Ignition", "RRCCC", ZoneType.Battlefield, ZoneType.Graveyard), ("Avatar's Wrath", "WWCC", ZoneType.Battlefield, ZoneType.Exile)
            })
            {
                var game = new TestGame().Main();
                var (chosen, foe) = (game.Put(0, Creature(4, 4), zone), game.Put(1, Bear));
                game.Resolve(0, Real(name), mana, On(chosen));
                AnswerAll(game);
                Assert.That((chosen.Zone, foe.Zone, chosen.DamageMarked), Is.EqualTo((ZoneType.Battlefield, end, 0)), name);
            }
        }

        [Test]
        public void ContractualSafeguardGivesACounterToAllOthers()
        {
            var game = new TestGame().Main();
            var (one, two, three) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(2, 2)), game.Put(0, Creature(3, 3)));
            Effects(game).AddCounters(two.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Cast(0, Real("Contractual Safeguard"), "WCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            Assert.That(one.GetCounters("shield"), Is.EqualTo(1));
            game.Choose(game.Options.FindIndex(o => !o.Contains("shield")));
            Assert.That((Counters(one), Counters(two), Counters(three), three.GetCounters("shield")), Is.EqualTo((1, 1, 1, 0)));
        }

        [Test]
        public void DragonbornChampionWantsFiveFromOneSource()
        {
            var game = new TestGame().Main();
            var champion = game.Put(0, Real("Dragonborn Champion"));
            var (one, two) = (game.Put(0, Creature(3, 3)), game.Put(0, Creature(3, 3)));
            var hand = game.Player(0).Hand.Count;
            game.Attack((one, At(1)), (two, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0));
            game.Resolve(0, Sorcery("Target creature you control deals damage equal to its power to target player."), "G", On(champion), At(2));
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, champion.Zone, game.Player(2).Life), Is.EqualTo((1, ZoneType.Battlefield, 35)));
        }

        [Test]
        public void ShadowOfTheSecondSunBeginsTheTurnOnceMore()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            var pump = game.Put(0, Creature(1, 1));
            game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            game.Resolve(0, Instant("Until your next turn, target creature gets +1/+1."), "G", On(pump));
            game.Resolve(0, Real("Shadow of the Second Sun"), "UUCCCC", At(0));
            land.IsTapped = true;
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.PostcombatMain);
            AnswerAll(game);
            game.AdvanceTo(TurnStep.Upkeep);
            AnswerAll(game);
            Assert.That((game.State.ActivePlayerId, land.IsTapped, game.Player(0).Life, Stats(pump)), Is.EqualTo((0, false, 41, (2, 2))));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.State.ActivePlayerId, game.Player(0).Hand.Count - hand), Is.EqualTo((0, 1)));
        }

        [Test]
        public void TimetwisterStaysInTheGraveyard()
        {
            var game = new TestGame().Main();
            var old = game.Put(0, Bear, ZoneType.Graveyard);
            var twister = game.Resolve(0, Real("Timetwister"), "UCC");
            Assert.That((twister.Zone, old.Zone, game.Player(0).Graveyard.Count, game.Player(0).Hand.Count, game.Player(3).Hand.Count), Is.EqualTo((ZoneType.Graveyard, old.Zone, 1, 7, 7)));
            Assert.That(old.Zone, Is.Not.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LordOfExtinctionIsSavedByTheSpellItself()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(1, Bear, ZoneType.Graveyard);
            var lord = game.Put(0, Real("Lord of Extinction"));
            game.Resolve(0, Instant("~ deals 2 damage to target creature."), "G", On(lord));
            Assert.That((lord.Zone, Stats(lord)), Is.EqualTo((ZoneType.Battlefield, (3, 3))));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(lord));
            Assert.That((lord.Zone, lord.Power), Is.EqualTo((ZoneType.Graveyard, 5)));
        }

        [Test]
        public void RaidBombardmentStillHitsWhenTheAttackerIsGone()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Raid Bombardment"));
            var walker = game.Put(2, Planeswalker(4, "+1: You gain 1 life."));
            var (one, two, three) = (game.Put(0, Creature(2, 2)), game.Put(0, Creature(0, 2)), game.Put(0, Creature(3, 3)));
            game.Attack((one, At(1)), (two, On(walker)), (three, At(3)));
            Assert.That(game.State.Stack.Count + (game.State.PendingChoice == null ? 0 : 1), Is.GreaterThan(1));
            Effects(game).MoveCards(new[] { one.InstanceId, two.InstanceId }, ZoneType.Exile);
            while (game.State.Step == TurnStep.DeclareAttackers && (game.State.Stack.Count > 0 || game.State.PendingChoice != null)) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That((game.Player(1).Life, walker.GetCounters(CounterType.Loyalty), game.Player(3).Life), Is.EqualTo((39, 3, 40)));
        }

        [Test]
        public void PatronOfTheVeinLeavesTogetherWithTheOthers()
        {
            var game = new TestGame().Main();
            var patron = game.Put(0, Real("Patron of the Vein"));
            var vampire = game.Put(0, Creature(2, 2, "Indestructible", "Vampire"));
            var foe = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((patron.Zone, foe.Zone, Counters(vampire)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, 1)));
        }

        [Test]
        public void PatronOfTheVeinSeesWhatItDestroys()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var patron = game.Cast(0, Real("Patron of the Vein"), "BBCCCC");
            AnswerAll(game);
            Assert.That((foe.Zone, Stats(patron)), Is.EqualTo((ZoneType.Exile, (5, 5))));
        }

        [Test]
        public void FlourishingDefensesCountsEveryCounter()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Flourishing Defenses"));
            game.Resolve(0, Creature(4, 4, "~ enters with two -1/-1 counters on it."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(2));
            var goblin = game.Put(1, Real("Putrid Goblin"));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(goblin));
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(3));
        }

        [Test]
        public void PrisonersDilemmaPunishesTheSilentOnes()
        {
            foreach (var (choices, lives) in new[] { ("000", (36, 36, 36)), ("111", (32, 32, 32)), ("010", (28, 40, 28)) })
            {
                var game = new TestGame().Main();
                game.Cast(0, Real("Prisoner's Dilemma"), "RRCCC");
                for (var i = 0; i < 3; i++)
                {
                    while (game.State.PendingChoice == null) game.Pass();
                    Assert.That(game.State.DecisionPlayerId, Is.EqualTo(i + 1));
                    game.Choose(game.Options.FindIndex(o => o.ToLowerInvariant().Contains(choices[i] == '0' ? "silence" : "snitch")));
                }
                AnswerAll(game);
                Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(3).Life), Is.EqualTo(lives));
            }
        }

        [Test]
        public void IdolizedCountsOnlyALonelyAttack()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1)));
            game.Put(0, Forest);
            game.Resolve(0, Real("Idolized"), "WC", On(one));
            game.Attack((one, At(1)));
            AnswerAll(game);
            Assert.That((Stats(one), Stats(two)), Is.EqualTo(((4, 4), (1, 1))));
        }

        [Test]
        public void ScreamingNemesisTurnsTheDamageOfACombatIntoOne()
        {
            var game = new TestGame().Main();
            var nemesis = game.Put(0, Real("Screaming Nemesis"));
            var (one, two) = (game.Put(1, Creature(2, 2)), game.Put(1, Creature(3, 3)));
            game.Fight(nemesis, At(1), one, two);
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(2).Name)));
            AnswerAll(game);
            Assert.That((nemesis.Zone, game.Player(2).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 35, 40)));
            Effects(game).ChangeLife(2, 5);
            Effects(game).ChangeLife(1, 5);
            Assert.That((game.Player(2).Life, game.Player(1).Life), Is.EqualTo((35, 45)));
        }

        [Test]
        public void CharixAsksForTwoMoreOnlyOnce()
        {
            var game = new TestGame().Main(1);
            var charix = game.Put(0, Real("Charix, the Raging Isle"));
            var spell = game.Put(1, MockDecks.Card("Twice", "{U}", "Instant", "Target creature gets +1/+0 until end of turn. Another target creature gets +0/+1 until end of turn."), ZoneType.Hand);
            var bear = game.Put(1, Bear);
            game.GiveMana(1, "UC");
            game.AssertRejected(new CastSpell(1, spell.InstanceId, targets: new[] { On(charix), On(bear) }), "");
            game.GiveMana(1, "C");
            game.Submit(new CastSpell(1, spell.InstanceId, targets: new[] { On(charix), On(bear) }));
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void CharixKeepsTheNumberOfIslandsFromTheResolution()
        {
            var game = new TestGame().Main();
            var charix = game.Put(0, Real("Charix, the Raging Isle"));
            var island = MockDecks.BasicLand('U');
            for (var i = 0; i < 3; i++) game.Put(0, island);
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "CCC");
                game.Use(0, charix, "gets");
                AnswerAll(game);
                game.Put(0, island);
            }
            Assert.That(Stats(charix), Is.EqualTo((7, 10)));
        }

        [Test]
        public void PapalymoTakesTheStrongestOfThoseWhoLostLife()
        {
            var game = new TestGame().Main();
            var papalymo = game.Put(0, Real("Papalymo Totolymo"));
            var (weak, strong, safe) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(3, 3)), game.Put(2, Creature(5, 5)));
            Effects(game).ChangeLife(1, -2);
            game.GiveMana(0, "CCCC");
            game.Use(0, papalymo, "Sacrifice");
            AnswerAll(game);
            Assert.That((weak.Zone, strong.Zone, safe.Zone, papalymo.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void PolyraptorIsCopiedAlsoWhenItDies()
        {
            var game = new TestGame().Main();
            var raptor = game.Put(0, Real("Polyraptor"));
            Effects(game).AddCounters(raptor.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Instant("~ deals 7 damage to target creature."), "G", On(raptor));
            AnswerAll(game);
            var token = game.Named(0, "Polyraptor").Single();
            Assert.That((raptor.Zone, token.IsToken, Stats(token)), Is.EqualTo((ZoneType.Graveyard, true, (5, 5))));
            game.Resolve(0, Instant("~ deals 1 damage to target creature."), "G", On(token));
            AnswerAll(game);
            Assert.That(game.Named(0, "Polyraptor").Count, Is.EqualTo(2));
        }

        [Test]
        public void ShadowInTheWarpKnowsWhatWasCastBefore()
        {
            var game = new TestGame().Main(1);
            game.Cast(1, Instant("You gain 1 life."), "G");
            game.ResolveStack();
            game.Put(0, Real("Shadow in the Warp"));
            game.Cast(1, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(42));
            HandOver(game, 2);
            game.Cast(2, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(39));
        }

        [Test]
        public void DarkPetitionDoesNotCountItself()
        {
            foreach (var cards in new[] { 1, 2 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < cards; i++) game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
                game.Cast(0, Real("Dark Petition"), "BBCCC");
                AnswerAll(game);
                Assert.That(game.Player(0).ManaPool[ManaType.B], Is.EqualTo(cards == 1 ? 0 : 3));
            }
        }

        [Test]
        public void MnemonicDelugeCastsItsCopies()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you cast an instant or sorcery spell, you gain 1 life."));
            var card = game.Put(1, Sorcery("You gain 10 life."), ZoneType.Graveyard);
            var deluge = game.Cast(0, Real("Mnemonic Deluge"), "UUUCCCCCC", On(card));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, card.Zone, deluge.Zone, game.Player(1).Life), Is.EqualTo((74, ZoneType.Exile, ZoneType.Exile, 40)));
        }

        [Test]
        public void OmnathKeepsOnlyGreenManaAndOnlyWhileItIsThere()
        {
            var game = new TestGame().Main();
            var omnath = game.Put(0, Real("Omnath, Locus of Mana"));
            game.GiveMana(0, "GGGR");
            Assert.That(Stats(omnath), Is.EqualTo((4, 4)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((game.Player(0).ManaPool.Total, Stats(omnath)), Is.EqualTo((3, (4, 4))));
            Effects(game).MoveCards(new[] { omnath.InstanceId }, ZoneType.Exile);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.Draw, 1);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void RashmiTakesALandIntoTheHandAndWorksInEveryTurn()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Rashmi, Eternities Crafter"));
            var land = game.PutOnTop(0, Forest);
            HandOver(game, 0);
            game.Cast(0, MockDecks.Card("Hymn", "{2}{G}", "Instant", "You gain 1 life."), "GCC");
            AnswerAll(game);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Hand));
            game.Main(0);
            var cheap = game.PutOnTop(0, MockDecks.Card("Trifle", "{X}{G}", "Instant", "You gain 5 life."));
            var life = game.Player(0).Life;
            game.Cast(0, MockDecks.Card("Hymn", "{1}{G}", "Instant", "You gain 1 life."), "GC");
            AnswerAll(game);
            Assert.That((cheap.Zone, game.Player(0).Life - life), Is.EqualTo((ZoneType.Graveyard, 6)));
        }

        [Test]
        public void BlossomingBogbeastCountsAllLifeThatWasGained()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Real("Blossoming Bogbeast"));
            Effects(game).ChangeLife(0, -3);
            Effects(game).ChangeLife(0, 3);
            game.Attack((beast, At(1)));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Stats(beast)), Is.EqualTo((42, (8, 8))));
        }

        [Test]
        public void HapatraSeesTheCounterThatKillsHer()
        {
            var game = new TestGame().Main();
            var hapatra = game.Put(0, Real("Hapatra, Vizier of Poisons"));
            game.Resolve(0, Instant("Put two -1/-1 counters on target creature."), "G", On(hapatra));
            AnswerAll(game);
            Assert.That((hapatra.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void BalothPrimeSeesLandsThatAreSacrificedWithIt()
        {
            var game = new TestGame().Main();
            var baloth = game.Put(0, Real("Baloth Prime"));
            for (var i = 0; i < 2; i++) game.Put(0, Forest);
            game.Resolve(0, Sorcery("Sacrifice all permanents you control."), "G");
            AnswerAll(game);
            Assert.That((baloth.Zone, game.Player(0).Battlefield.Count(c => c.IsToken && c.IsTapped)), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void FlorianCountsWhatWasLostAlsoByThoseWhoAreOut()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Florian, Voldaren Scion"));
            Effects(game).ChangeLife(1, -2);
            Effects(game).ChangeLife(1, 8);
            Effects(game).ChangeLife(2, -1);
            game.Submit(new Concede(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Count, Is.EqualTo(3));
        }

        [Test]
        public void PackRatIsAsLargeAsTheRatsEverywhere()
        {
            var game = new TestGame().Main();
            var rat = game.Put(0, Real("Pack Rat"));
            game.Put(0, Creature(1, 1, subtype: "Rat"));
            game.Put(1, Creature(1, 1, subtype: "Rat"));
            var inHand = game.Put(0, Real("Pack Rat"), ZoneType.Hand);
            Assert.That((Stats(rat), Stats(inHand)), Is.EqualTo(((2, 2), (2, 2))));
            Effects(game).AddCounters(rat.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "BCC");
            game.Use(0, rat, "Discard");
            AnswerAll(game);
            var token = game.Named(0, "Pack Rat").Single(c => c.IsToken);
            Assert.That((Stats(rat), Stats(token)), Is.EqualTo(((4, 4), (3, 3))));
        }

        [Test]
        public void SatoruTriggersBeforeTheNinjaArrives()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Satoru Umezawa"));
            var attacker = game.Put(0, Creature(1, 1));
            EmptyHand(game, 0);
            var giant = game.Put(0, Creature(7, 7), ZoneType.Hand);
            game.Fight(attacker, At(1));
            game.GiveMana(0, "UBCC");
            game.Use(0, giant, "Ninjutsu");
            while (game.State.PendingChoice == null) game.Pass();
            if (game.Options.Any(o => o.Contains("Return"))) game.Choose(0);
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((giant.Zone, game.Options.Count), Is.EqualTo((ZoneType.Hand, 3)));
            game.Choose(0);
            AnswerAll(game);
            Assert.That((giant.Zone, giant.IsTapped, attacker.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Hand, 2)));
        }

        [Test]
        public void WildwoodScourgeGetsOneForManyCounters()
        {
            var game = new TestGame().Main();
            var scourge = game.Put(0, Real("Wildwood Scourge"));
            Effects(game).AddCounters(scourge.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Creature(1, 1, "~ enters with three +1/+1 counters on it."), "G");
            AnswerAll(game);
            Assert.That(Counters(scourge), Is.EqualTo(2));
            game.Resolve(0, Creature(1, 1, "~ enters with three +1/+1 counters on it.", "Hydra"), "G");
            AnswerAll(game);
            Assert.That(Counters(scourge), Is.EqualTo(2));
        }

        [Test]
        public void CurseOfVerbosityAsksWhoStillAttacks()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Curse of Verbosity"), "UCC", At(2));
            game.Main(1);
            var walker = game.Put(2, Planeswalker(4, "+1: You gain 1 life."));
            var (one, two, three) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)));
            var hands = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Attack((one, At(2)), (two, At(2)), (three, On(walker)));
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hands.Item1, game.Player(1).Hand.Count - hands.Item2), Is.EqualTo((1, 1)));
        }

        [Test]
        public void HeartstoneLeavesOneMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Heartstone"));
            var (cheap, dear, colored) = (game.Put(0, Creature(1, 1, "{1}: You gain 1 life.")), game.Put(1, Creature(1, 1, "{3}: You gain 1 life.")), game.Put(0, Creature(1, 1, "{1}{G}: You gain 1 life.")));
            game.GiveMana(0, "CG");
            game.Use(0, cheap, "gain");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            game.Use(0, colored, "gain");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
            HandOver(game, 1);
            game.GiveMana(1, "CC");
            game.Use(1, dear, "gain");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 41)));
        }

        [Test]
        public void TwoHexplateWallbreakersGiveTwoCombats()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Creature(2, 2)), game.Put(0, Creature(2, 2)));
            foreach (var creature in new[] { one, two })
            {
                var equipment = game.Put(0, Real("Hexplate Wallbreaker"));
                game.GiveMana(0, "RCCC");
                game.Use(0, equipment, "Equip", On(creature));
                AnswerAll(game);
            }
            var combats = 0;
            game.Attack((one, At(1)), (two, At(1)));
            combats++;
            AnswerAll(game);
            Assert.That((one.IsTapped, two.IsTapped), Is.EqualTo((false, false)));
            while (game.State.Step != TurnStep.PostcombatMain)
            {
                if (game.State.Decision == DecisionType.DeclareAttackers)
                {
                    game.Submit(new DeclareAttackers(0, new AttackDeclaration((combats == 1 ? one : two).InstanceId, At(1))));
                    combats++;
                }
                else if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
                else if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That((combats, game.Player(1).Life), Is.EqualTo((3, 40 - 16)));
        }

        [Test]
        public void InfiltrationLensTriggersForEveryBlocker()
        {
            var game = new TestGame().Main();
            var creature = game.Put(0, Creature(2, 2));
            var lens = game.Put(0, Real("Infiltration Lens"));
            game.GiveMana(0, "C");
            game.Use(0, lens, "Equip", On(creature));
            AnswerAll(game);
            var hand = game.Player(0).Hand.Count;
            game.Fight(creature, At(1), game.Put(1, Creature(0, 4)), game.Put(1, Creature(0, 4)));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(4));
        }

        [Test]
        public void JasperFlintMakesBorrowedCreaturesMercenaries()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Laughing Jasper Flint"));
            var elf = game.Put(1, Creature(1, 1, subtype: "Elf"));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(elf));
            game.Put(0, Creature(1, 1, subtype: "Human"));
            Assert.That((elf.Effective.HasType("Mercenary"), elf.Effective.HasType("Elf")), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That(Enumerable.Range(1, 3).Sum(p => game.Player(p).Exile.Count), Is.EqualTo(2));
        }

        [Test]
        public void TegwyllAndSpinnerSeeThoseThatDieWithThem()
        {
            foreach (var (name, cards, life) in new[] { ("Tegwyll, Duke of Splendor", 1, 39), ("Spinner of Souls", 1, 40) })
            {
                var game = new TestGame().Main();
                game.Put(0, Real(name));
                game.Put(0, Creature(1, 1, subtype: "Faerie"));
                game.PutOnTop(0, Bear);
                var hand = game.Player(0).Hand.Count;
                game.Resolve(0, Sorcery("Destroy all creatures."), "G");
                AnswerAll(game);
                Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((cards, life)), name);
            }
        }

        [Test]
        public void BlessedRespiteIsNotShuffledIn()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Graveyard);
            var respite = game.Resolve(0, Real("Blessed Respite"), "GC", At(0));
            Assert.That((respite.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.Attack((game.Put(0, Creature(3, 3)), At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void HeraldOfEternalDawnKeepsYouInTheGame()
        {
            var game = new TestGame().Main();
            var herald = game.Put(1, Real("Herald of Eternal Dawn"));
            Effects(game).ChangeLife(1, -45);
            Effects(game).AddPoison(1, 10);
            game.Resolve(0, Sorcery("You win the game."), "G");
            Assert.That((game.State.IsGameOver, game.Player(1).HasLost, game.Player(1).Life), Is.EqualTo((false, false, -5)));
            game.Resolve(0, Instant("Exile target creature."), "G", On(herald));
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void VincentLooksAtHisPowerWhenItResolves()
        {
            var game = new TestGame().Main();
            var vincent = game.Put(0, Real("Vincent, Vengeful Atoner"));
            Effects(game).AddCounters(vincent.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Attack((vincent, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(Stats(vincent), Is.EqualTo((7, 7)));
            Assert.That((game.Player(1).Life, new[] { 34, 40 }.Contains(game.Player(2).Life), game.Player(2).Life == game.Player(3).Life), Is.EqualTo((34, true, true)));
        }

        [Test]
        public void SvyelunNeedsTwoOtherMerfolk()
        {
            var game = new TestGame().Main();
            var svyelun = game.Put(0, Real("Svyelun of Sea and Sky"));
            var (one, two) = (game.Put(0, Creature(1, 1, subtype: "Merfolk")), game.Put(0, Creature(1, 1, subtype: "Merfolk")));
            game.Resolve(0, Instant("~ deals 4 damage to target creature."), "G", On(svyelun));
            Assert.That(svyelun.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(one));
            Assert.That((svyelun.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void GloriousSunriseLooksForThePowerWhenItResolves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Real("Glorious Sunrise"));
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains("Draw")));
            game.Cast(0, Instant("Target creature gets +1/+0 until end of turn."), "G", On(bear));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void PrimalMightWorksForOneCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var might = game.Put(0, Real("Primal Might"), ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, might.InstanceId, x: 2, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That((Stats(bear), bear.DamageMarked), Is.EqualTo(((4, 4), 0)));
        }

        [Test]
        public void ReplenishCannotEnchantWhatEntersWithTheAura()
        {
            var game = new TestGame().Main();
            var spirit = game.Put(0, MockDecks.Card("Spirit of the Hearth", "{1}{W}", "Enchantment Creature — Spirit", "", 1, 1), ZoneType.Graveyard);
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), ZoneType.Graveyard);
            game.Cast(0, Real("Replenish"), "WCCC");
            AnswerAll(game);
            Assert.That((spirit.Zone, aura.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            var other = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), ZoneType.Graveyard);
            game.Cast(0, Real("Replenish"), "WCCC");
            AnswerAll(game);
            Assert.That((aura.AttachedToId, other.AttachedToId, Stats(spirit)), Is.EqualTo(((int?)spirit.InstanceId, (int?)spirit.InstanceId, (3, 3))));
        }

        [Test]
        public void FlickACoinDoesNothingWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Flick a Coin"), "RCC", On(bear));
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count, game.Player(0).Hand.Count - hand), Is.EqualTo((0, 0)));
        }

        [Test]
        public void WhitemaneLionReturnsItselfWhenItIsAlone()
        {
            var game = new TestGame().Main();
            var lion = game.Cast(0, Real("Whitemane Lion"), "WC");
            AnswerAll(game);
            Assert.That(lion.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void BaralsExpertiseCastsWhatItReturned()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var stone = game.Put(0, MockDecks.Card("Stone", "{4}", "Artifact", "When Stone enters, you gain 2 life."));
            var (foe, second) = (game.Put(1, Bear), game.Put(1, Artifact("Mill")));
            game.Cast(0, Real("Baral's Expertise"), "UUCCC", On(stone), On(foe), On(second));
            AnswerAll(game);
            Assert.That((stone.Zone, foe.Zone, second.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, ZoneType.Hand, 42)));
        }

        [Test]
        public void SzarelSeesWhatIsSacrificedWithHer()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Szarel, Genesis Shepherd"));
            game.Put(0, Forest);
            var creature = game.Put(1, Creature(1, 1));
            game.Resolve(0, Sorcery("Sacrifice all permanents you control."), "G");
            AnswerAll(game);
            Assert.That(Counters(creature), Is.EqualTo(2));
        }

        [Test]
        public void SmotheringAbominationDrawsForItself()
        {
            var game = new TestGame().Main(3);
            var abomination = game.Put(0, Real("Smothering Abomination"));
            Assert.That(abomination.Effective.Colors, Is.Empty);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That((abomination.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void RalHurtsForTheCopyAsWell()
        {
            var game = new TestGame().Main();
            var ral = game.Put(0, Real("Ral, Storm Conduit"));
            game.Use(0, ral, "copy");
            AnswerAll(game);
            game.Cast(0, Sorcery("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Enumerable.Range(1, 3).Sum(p => 40 - game.Player(p).Life)), Is.EqualTo((42, 2)));
        }

        [Test]
        public void JenovaDrawsForMutantsThatDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Jenova, Ancient Calamity"));
            var beast = game.Put(0, Creature(2, 2));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            AnswerAll(game);
            Assert.That((Stats(beast), beast.Effective.HasType("Mutant")), Is.EqualTo(((3, 3), true)));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void SyggCountsLostLifeOnceForAllOpponents()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Sygg, River Cutthroat"));
            Effects(game).ChangeLife(1, -4);
            Effects(game).ChangeLife(1, 6);
            Effects(game).ChangeLife(2, -3);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void RoilElementalLosesWhatItTook()
        {
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame().Main();
                var elemental = game.Put(0, Real("Roil Elemental"));
                var bear = game.Put(1, Bear);
                game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
                if (isGone) Effects(game).MoveCards(new[] { elemental.InstanceId }, ZoneType.Graveyard);
                AnswerAll(game);
                Assert.That(bear.ControllerId, Is.EqualTo(isGone ? 1 : 0));
                Effects(game).MoveCards(new[] { elemental.InstanceId }, ZoneType.Graveyard);
                game.Pass();
                Assert.That(bear.ControllerId, Is.EqualTo(1));
            }
        }

        [Test]
        public void ShieldCountersGoAlsoWithDamageThatCannotBePrevented()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Creature(2, 2)), game.Put(0, Creature(2, 2)));
            game.Resolve(0, Real("Protection Magic"), "WC", On(one), On(two));
            Assert.That((one.GetCounters("shield"), two.GetCounters("shield")), Is.EqualTo((1, 1)));
            game.Resolve(0, Instant("~ deals 5 damage to target creature."), "G", On(one));
            Assert.That((one.Zone, one.DamageMarked, one.GetCounters("shield")), Is.EqualTo((ZoneType.Battlefield, 0, 0)));
            game.Resolve(0, Instant("Damage can't be prevented this turn."), "G");
            game.Resolve(0, Instant("~ deals 1 damage to target creature."), "G", On(two));
            Assert.That((two.DamageMarked, two.GetCounters("shield")), Is.EqualTo((1, 0)));
        }

        [Test]
        public void FelotharUsesTheRealPowerForTheDiscard()
        {
            var game = new TestGame().Main();
            var felothar = game.Put(0, Real("Felothar the Steadfast"));
            EmptyHand(game, 0);
            var wall = game.Put(0, Creature(1, 4, "Defender"));
            game.Attack((wall, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            game.GiveMana(0, "CCC");
            game.Use(0, felothar, "Draw");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count, wall.Zone), Is.EqualTo((3, ZoneType.Graveyard)));
        }

        [Test]
        public void ACopyOfDesecrateRealityHasNoAdamant()
        {
            var game = new TestGame().Main();
            var back = game.Put(0, MockDecks.Card("Odd One", "{2}{G}", "Creature — Elf", "", 3, 3), ZoneType.Graveyard);
            var foe = game.Put(1, Bear);
            var spell = game.Cast(0, Real("Desecrate Reality"), "CCCCCCC", On(foe));
            game.Cast(0, Instant("Copy target instant or sorcery spell. You may choose new targets for the copy."), "G", On(spell));
            var count = game.State.Stack.Count;
            while (game.State.Stack.Count >= count - 1 && spell.Zone == ZoneType.Stack && foe.Zone == ZoneType.Battlefield) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That((foe.Zone, spell.Zone, back.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Stack, ZoneType.Graveyard)));
        }

        [Test]
        public void DamageStaysMarkedOnIndestructibleSlivers()
        {
            var game = new TestGame().Main();
            var hivelord = game.Put(0, Real("Sliver Hivelord"));
            var sliver = game.Put(0, Creature(1, 1, subtype: "Sliver"));
            game.Resolve(0, Instant("~ deals 3 damage to target creature."), "G", On(sliver));
            Assert.That(sliver.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, Instant("Exile target creature."), "G", On(hivelord));
            Assert.That(sliver.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void FiendHunterThatLeavesTooEarlyExilesForGood()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var hunter = game.Cast(0, Real("Fiend Hunter"), "WWC");
            while (hunter.Zone != ZoneType.Battlefield) game.Pass();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Cast(0, Instant("Destroy target creature."), "G", On(hunter));
            AnswerAll(game);
            Assert.That((hunter.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void HuntingVelociraptorGivesProwlToDinosaurs()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Hunting Velociraptor"));
            var biter = game.Put(0, Creature(2, 2, subtype: "Dinosaur"));
            var dino = game.Put(0, MockDecks.Card("Giant Lizard", "{5}{G}{G}", "Creature — Dinosaur", "", 7, 7), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.AssertRejected(new CastSpell(0, dino.InstanceId, option: "Prowl"), "");
            game.Attack((biter, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, dino.InstanceId, option: "Prowl"));
            game.ResolveStack();
            Assert.That(dino.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void StargazeWithASmallLibraryStillCostsLife()
        {
            var game = new TestGame(librarySize: 8).Main();
            EmptyHand(game, 0);
            var cards = game.Player(0).Library.Count;
            Effects(game).MoveCards(game.Player(0).Library.Skip(3).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var spell = game.Put(0, Real("Stargaze"), ZoneType.Hand);
            game.GiveMana(0, "BBCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            AnswerAll(game);
            Assert.That((cards > 3, game.Player(0).Library.Count, game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, game.Player(0).Life), Is.EqualTo((true, 0, 2, 2, 38)));
        }

        [Test]
        public void DruidsDeliveranceProtectsOnlyYou()
        {
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(1, Creature(3, 3)), game.Put(1, Creature(3, 3)));
            game.Attack((one, At(0)), (two, At(2)));
            HandOver(game, 0);
            game.Cast(0, Real("Druid's Deliverance"), "GC");
            AnswerAll(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((40, 37)));
        }

        [Test]
        public void QuicksilverAmuletTakesXAsZero()
        {
            var game = new TestGame().Main();
            var amulet = game.Put(0, Real("Quicksilver Amulet"));
            EmptyHand(game, 0);
            var hydra = game.Put(0, Real("Hooded Hydra"), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Use(0, amulet, "creature card");
            AnswerAll(game);
            Assert.That((hydra.Zone, game.Player(0).Battlefield.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void HarmonicSliverGivesTheChoiceToWhoeverControlsTheSliver()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Harmonic Sliver"));
            var stone = game.Put(0, Artifact("Stone"));
            game.Cast(1, Creature(1, 1, subtype: "Sliver"), "G");
            while (game.State.PendingChoice == null && stone.Zone == ZoneType.Battlefield) game.Pass();
            if (game.State.PendingChoice != null)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                AnswerAll(game);
            }
            Assert.That(stone.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AlteredEgoWithoutACreatureHasNoCounters()
        {
            foreach (var copies in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(1, Named("Moose", 3, 3));
                var ego = game.Put(0, Real("Altered Ego"), ZoneType.Hand);
                game.GiveMana(0, "GUCCCC");
                game.Submit(new CastSpell(0, ego.InstanceId, x: 2));
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(copies ? 0 : game.Options.Count - 1);
                AnswerAll(game);
                Assert.That(ego.Zone, Is.EqualTo(copies ? ZoneType.Battlefield : ZoneType.Graveyard));
                if (copies) Assert.That((ego.Name, Stats(ego)), Is.EqualTo(("Moose", (5, 5))));
            }
        }

        [Test]
        public void SolemnityStopsCountersEverywhere()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Planeswalker(4, "+1: You gain 1 life."));
            game.Put(1, Real("Solemnity"));
            var hydra = game.Resolve(0, Creature(1, 1, "~ enters with two +1/+1 counters on it."), "G");
            var goblin = game.Put(0, Real("Putrid Goblin"));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(goblin));
            AnswerAll(game);
            game.Use(0, walker, "gain");
            AnswerAll(game);
            game.Resolve(0, Instant("Each player gets two poison counters."), "G");
            Assert.That((Counters(hydra), goblin.Zone, goblin.GetCounters(CounterType.MinusOneMinusOne), walker.GetCounters(CounterType.Loyalty), game.Player(1).PoisonCounters), Is.EqualTo((0, ZoneType.Battlefield, 0, 5, 0)));
            var infector = game.Put(0, Creature(2, 2, "Infect"));
            var wall = game.Put(1, Creature(0, 1));
            game.Attack((infector, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, game.Player(1).PoisonCounters, wall.Zone), Is.EqualTo((40, 0, ZoneType.Battlefield)));
        }

        [Test]
        public void ApexOfPowerGivesManaOnlyFromTheHand()
        {
            var game = new TestGame().Main();
            var apex = game.Cast(0, Real("Apex of Power"), "RRRCCCCCCC");
            game.Cast(0, Instant("Copy target instant or sorcery spell."), "G", On(apex));
            AnswerAll(game);
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Exile.Count), Is.EqualTo((10, 14)));
        }

        [Test]
        public void TeferisEmblemStillAllowsOneAbilityPerTurn()
        {
            var game = new TestGame().Main();
            var teferi = game.Put(0, Real("Teferi, Temporal Archmage"));
            Effects(game).AddCounters(teferi.InstanceId, CounterType.Loyalty, 10);
            game.Use(0, teferi, "emblem");
            AnswerAll(game);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            HandOver(game, 0);
            game.Use(0, teferi, "top two");
            AnswerAll(game);
            HandOver(game, 0);
            Assert.That((teferi.GetCounters(CounterType.Loyalty), game.CountActions<ActivateAbility>(0)), Is.EqualTo((6, 0)));
        }

        [Test]
        public void ACloneCannotCopyWhatEntersWithIt()
        {
            foreach (var isAlone in new[] { true, false })
            {
                var game = new TestGame().Main();
                if (!isAlone) game.Put(1, Named("Moose", 3, 3));
                var clone = game.Put(0, Real("Stunt Double"), ZoneType.Graveyard);
                var other = game.Put(0, Named("Hart", 2, 2), ZoneType.Graveyard);
                var second = game.Put(0, Real("Stunt Double"), ZoneType.Graveyard);
                game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
                while (game.State.PendingChoice != null)
                {
                    Assert.That(game.Options.Any(o => o.Contains("Hart")), Is.False);
                    game.Choose(0);
                }
                Assert.That((clone.Zone, second.Zone, other.Zone), Is.EqualTo(isAlone ? (ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield) : (ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void InnocentBloodWorksWithoutCreatures()
        {
            var game = new TestGame().Main();
            var (two, one) = (game.Put(2, Bear), game.Put(2, Creature(1, 1)));
            var blood = game.Cast(0, Real("Innocent Blood"), "B");
            AnswerAll(game);
            Assert.That((blood.Zone, new[] { two, one }.Count(c => c.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void DivineReckoningLetsEverybodyKeepOne()
        {
            var game = new TestGame().Main();
            for (var player = 0; player < 3; player++) for (var i = 0; i < 3; i++) game.Put(player, Bear);
            game.Cast(0, Real("Divine Reckoning"), "WWCC");
            AnswerAll(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Battlefield.Count).ToArray(), Is.EqualTo(new[] { 1, 1, 1, 0 }));
        }

        [Test]
        public void HeirloomBladeSeesItsWearerDieWithIt()
        {
            var game = new TestGame().Main();
            var blade = game.Put(0, Real("Heirloom Blade"));
            var cat = game.Put(0, Creature(1, 1, subtype: "Cat Wizard"));
            game.PutOnTop(0, Named("Knight", 2, 2, "Human Wizard"));
            game.PutOnTop(0, Creature(2, 2, subtype: "Human Soldier"));
            game.GiveMana(0, "C");
            game.Use(0, blade, "Equip", On(cat));
            AnswerAll(game);
            Assert.That(Stats(cat), Is.EqualTo((4, 2)));
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count(c => c.Name == "Knight"), blade.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
        }

        [Test]
        public void PestilenceStaysWhileThereIsACreature()
        {
            var game = new TestGame().Main();
            var pestilence = game.Put(0, Real("Pestilence"));
            var bear = game.Put(1, Bear);
            game.GiveMana(0, "BB");
            game.Use(0, pestilence, "damage");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(3).Life, bear.DamageMarked), Is.EqualTo((39, 39, 1)));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.State.Stack.Count, pestilence.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 1);
            AnswerAll(game);
            Assert.That(pestilence.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TwoFlailsMultiplyByFour()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 20));
            for (var i = 0; i < 2; i++)
            {
                var flail = game.Put(0, Real("Inquisitor's Flail"));
                game.GiveMana(0, "CC");
                game.Use(0, flail, "Equip", On(bear));
                AnswerAll(game);
            }
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(32));
            game.Main(1);
            bear.IsTapped = false;
            game.Fight(game.Put(1, Creature(3, 40)), At(0), bear);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(bear.DamageMarked, Is.EqualTo(12));
        }

        [Test]
        public void MuxusCountsGoblinsOnlyWhenHeAttacks()
        {
            var game = new TestGame().Main();
            var muxus = game.Put(0, Real("Muxus, Goblin Grandee"));
            var goblin = game.Put(0, Creature(1, 1, subtype: "Goblin"));
            var before = Stats(muxus).Item1;
            game.Attack((muxus, At(1)));
            AnswerAll(game);
            Effects(game).MoveCards(new[] { goblin.InstanceId }, ZoneType.Exile);
            Assert.That(Stats(muxus).Item1 - before, Is.EqualTo(1));
        }

        [Test]
        public void MoltenPsycheCountsAllCardsOfTheTurn()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, Artifact("Mill"));
            EmptyHand(game, 1);
            game.Resolve(0, Sorcery("Target player draws two cards."), "G", At(1));
            var hand = game.Player(2).Hand.Count;
            game.Resolve(0, Real("Molten Psyche"), "RRC");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).Life, game.Player(2).Hand.Count), Is.EqualTo((36, 40 - hand, 40, hand)));
        }

        [Test]
        public void ChildrenOfKorlisGiveBackAllThatWasLost()
        {
            var game = new TestGame().Main();
            var children = game.Put(0, Real("Children of Korlis"));
            Effects(game).ChangeLife(0, -5);
            Effects(game).ChangeLife(0, 3);
            game.Use(0, children, "gain");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void SwiftReconfigurationTakesAnAttackerOutOfCombat()
        {
            var game = new TestGame().Main(1);
            var attacker = game.Put(1, Creature(3, 3));
            game.Attack((attacker, At(0)));
            HandOver(game, 0);
            game.Cast(0, Real("Swift Reconfiguration"), "W", On(attacker));
            AnswerAll(game);
            Assert.That((attacker.IsCreature, attacker.Effective.HasType("Vehicle"), attacker.Effective.HasType("Artifact"), game.State.Combat?.Attackers.Count ?? 0), Is.EqualTo((false, true, true, 0)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void GisaAndGeralfAllowOneZombieInATurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Gisa and Geralf"));
            var (one, two, elf) = (game.Put(0, Creature(2, 2, subtype: "Zombie"), ZoneType.Graveyard), game.Put(0, Creature(2, 2, subtype: "Zombie"), ZoneType.Graveyard), game.Put(0, Creature(2, 2, subtype: "Elf"), ZoneType.Graveyard));
            game.GiveMana(0, "GGGGGGCCCCCC");
            game.AssertRejected(new CastSpell(0, elf.InstanceId), "");
            game.Submit(new CastSpell(0, one.InstanceId));
            game.ResolveStack();
            Assert.That(one.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AssertRejected(new CastSpell(0, two.InstanceId), "");
        }

        [Test]
        public void ForagersThatAreGoneExileNothing()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var foragers = game.Cast(0, Real("Bronzebeak Foragers"), "WCCC");
            while (foragers.Zone != ZoneType.Battlefield) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(0);
            Effects(game).MoveCards(new[] { foragers.InstanceId }, ZoneType.Graveyard);
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ForagersDoNotReturnWhatTheyTookOut()
        {
            var game = new TestGame().Main();
            var (bear, second) = (game.Put(1, Bear), game.Put(2, Bear));
            var foragers = game.Cast(0, Real("Bronzebeak Foragers"), "WCCC");
            AnswerAll(game);
            Assert.That((bear.Zone, second.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "WCC");
            game.Use(0, foragers, "graveyard");
            while (game.State.PendingChoice?.Type == ChoiceType.X) game.Choose(0);
            if (game.State.PendingChoice != null) game.Choose(0);
            AnswerAll(game);
            Effects(game).MoveCards(new[] { foragers.InstanceId }, ZoneType.Graveyard);
            game.Pass();
            Assert.That((bear.Zone, second.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void SearchForAzcantaTransformsOnlyAtItsOwnTrigger()
        {
            var game = new TestGame().Main(3);
            var search = game.Put(0, Two("Search for Azcanta"));
            for (var i = 0; i < 7; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.Pass();
            Assert.That(search.Name, Is.EqualTo("Search for Azcanta"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That(search.Name, Is.EqualTo("Azcanta, the Sunken Ruin"));
        }

        [Test]
        public void NestedShamblerUsesThePowerItHadLast()
        {
            foreach (var (change, tokens) in new[] { ("+2/+0", 3), ("-2/-0", 0) })
            {
                var game = new TestGame().Main();
                var shambler = game.Put(0, Real("Nested Shambler"));
                game.Resolve(0, Instant($"Target creature gets {change} until end of turn."), "G", On(shambler));
                game.Resolve(0, Instant("Destroy target creature."), "G", On(shambler));
                AnswerAll(game);
                Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken && c.IsTapped), Is.EqualTo(tokens));
            }
        }

        [Test]
        public void SubtletyPutsAwayWhatCannotBeCountered()
        {
            var game = new TestGame().Main(1);
            var spell = game.Cast(1, Creature(3, 3, "This spell can't be countered."), "G");
            HandOver(game, 0);
            game.Cast(0, Real("Subtlety"), "UUCC");
            while (spell.Zone == ZoneType.Stack)
            {
                if (game.State.PendingChoice != null)
                {
                    if (!game.Options.Any(o => o.Contains("target") || o.Contains("Creature"))) Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                    game.Choose(0);
                }
                else game.Pass();
            }
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void ObNixilisPunishesOnlyTheirOwnSearch()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Ob Nixilis, Unshackled"));
            game.Resolve(1, Sorcery("Search target opponent's library for a creature card and put that card onto the battlefield under your control. Then that player shuffles."), "G", At(2));
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            game.Resolve(1, Sorcery("Search your library for a basic land card, put it into your hand, then shuffle."), "G");
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(30));
        }

        [Test]
        public void HushbringerStopsEnteringAndDyingButNotSacrificing()
        {
            var game = new TestGame().Main();
            var hush = game.Put(1, Real("Hushbringer"));
            game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life.\nWhenever a creature you control dies, you gain 1 life.\nWhenever a permanent is put into a graveyard from the battlefield, you gain 1 life.\nWhenever a creature you control leaves the battlefield, you gain 1 life."));
            var hydra = game.Resolve(0, Creature(1, 1, "~ enters with a +1/+1 counter on it.\nWhen ~ enters, you gain 1 life.\nWhen ~ dies, you gain 1 life."), "G");
            Assert.That(Counters(hydra), Is.EqualTo(1));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(hydra));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Put(0, Enchantment("Whenever you sacrifice a creature, you gain 1 life."));
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Sacrifice all creatures you control."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, hush.Zone), Is.EqualTo((41, ZoneType.Graveyard)));
        }

        [Test]
        public void HarbingerOfTheSeasLetsLandsEnterUntapped()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Harbinger of the Seas"));
            var land = game.Put(0, MockDecks.Card("Tomb", "", "Legendary Land — Swamp", "Tomb enters tapped.\n{T}: Add {B}{B}."), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That((land.IsTapped, land.Name, land.Effective.HasType("Swamp"), land.Effective.HasType("Island"), land.Effective.HasType("Legendary")), Is.EqualTo((false, "Tomb", false, true, true)));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == land.InstanceId));
            Assert.That((game.Player(0).ManaPool[ManaType.U], game.Player(0).ManaPool.Total), Is.EqualTo((1, 1)));
        }

        [Test]
        public void BezaComparesWithEveryOpponent()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(1, Forest);
            Effects(game).ChangeLife(2, 5);
            EmptyHand(game, 0);
            EmptyHand(game, 1); EmptyHand(game, 2); EmptyHand(game, 3);
            var beza = game.Put(0, Real("Beza, the Bounding Spring"), ZoneType.Hand);
            game.GiveMana(0, "WWCC");
            game.Submit(new CastSpell(0, beza.InstanceId));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((44, 0, 1)));
        }

        [Test]
        public void EssenceChannelerHandsOnAllItsCounters()
        {
            var game = new TestGame().Main();
            var channeler = game.Put(0, Real("Essence Channeler"));
            var giant = game.Put(0, Creature(6, 6));
            Effects(game).AddCounters(channeler.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(channeler.InstanceId, "shield", 1);
            Assert.That(channeler.HasKeyword(Keyword.Flying), Is.False);
            Effects(game).ChangeLife(0, -1);
            Assert.That((channeler.HasKeyword(Keyword.Flying), channeler.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true)));
            game.Resolve(0, Instant("Put five -1/-1 counters on target creature."), "G", On(channeler));
            AnswerAll(game);
            Assert.That((channeler.Zone, giant.GetCounters("shield"), Stats(giant)), Is.EqualTo((ZoneType.Graveyard, 1, (3, 3))));
        }

        [Test]
        public void SowerOfTemptationKeepsWhatItTookUntilItLeaves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var sower = game.Cast(0, Real("Sower of Temptation"), "UUCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            AnswerAll(game);
            Assert.That(bear.ControllerId, Is.EqualTo(0));
            game.Main(2);
            game.Resolve(2, Sorcery("Gain control of target creature."), "G", On(sower));
            Assert.That((sower.ControllerId, bear.ControllerId), Is.EqualTo((2, 0)));
            game.Resolve(2, Instant("Destroy target creature."), "G", On(sower));
            Assert.That(bear.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void SuplexExilesWhateverKillsTheCreatureLater()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, Creature(8, 8));
            var suplex = game.Put(0, Real("Suplex"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, suplex.InstanceId, modes: new[] { 0 }, targets: new[] { On(giant) }));
            AnswerAll(game);
            Assert.That(giant.DamageMarked, Is.EqualTo(3));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(giant));
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void SkyknightVanguardsTokenWasNotDeclared()
        {
            var game = new TestGame().Main();
            var knight = game.Put(0, Real("Skyknight Vanguard"));
            game.Put(0, Enchantment("Whenever a creature you control attacks, you gain 1 life."));
            game.Attack((knight, At(1)));
            AnswerAll(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.IsTapped, token.AttackTarget.PlayerId, game.Player(0).Life), Is.EqualTo((true, (int?)1, 41)));
        }

        [Test]
        public void BagOfHoldingTakesOnlyWhatIsStillThere()
        {
            var game = new TestGame().Main();
            var bag = game.Put(0, Real("Bag of Holding"));
            EmptyHand(game, 0);
            var (one, two) = (game.Put(0, Bear, ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand));
            foreach (var card in new[] { one, two })
            {
                game.Cast(0, Sorcery("Discard a card."), "G");
                while (one.Zone == ZoneType.Hand && two.Zone == ZoneType.Hand || (card == two && game.Player(0).Hand.Count > 0)) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
                if (card == two) Effects(game).MoveCards(game.Player(0).Graveyard.Where(c => c.Name == "Bear").Select(c => c.InstanceId).ToList(), ZoneType.Library);
                AnswerAll(game);
            }
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(1));
            game.GiveMana(0, "CCCC");
            game.Use(0, bag, "Sacrifice");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count, bag.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
        }

        [Test]
        public void UnfinishedBusinessLeavesOtherEquipmentUnattached()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}"), ZoneType.Graveyard);
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +2/+2."), ZoneType.Graveyard);
            game.Cast(0, Real("Unfinished Business"), "WWCCC", On(bear), On(sword), On(aura));
            AnswerAll(game);
            Assert.That((bear.Zone, Stats(bear), sword.AttachedToId, aura.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (5, 5), (int?)bear.InstanceId, (int?)bear.InstanceId)));
        }

        [Test]
        public void CopyArtifactStaysAnEnchantment()
        {
            foreach (var hasOriginal in new[] { true, false })
            {
                var game = new TestGame().Main();
                if (hasOriginal) game.Put(1, MockDecks.Card("Red Golem", "{2}{R}", "Artifact Creature — Golem", "", 3, 3));
                var copy = game.Cast(0, Real("Copy Artifact"), "UC");
                AnswerAll(game);
                Assert.That((copy.Name, copy.Effective.HasType("Enchantment"), copy.Effective.HasType("Artifact"), string.Concat(copy.Effective.Colors)), Is.EqualTo(hasOriginal ? ("Red Golem", true, true, "R") : ("Copy Artifact", true, false, "U")));
            }
        }

        [Test]
        public void ObNixilisWithoutLoyaltyDoesNotHurtForHisOwnCards()
        {
            foreach (var (loyalty, life) in new[] { (2, 40), (3, 38) })
            {
                var game = new TestGame().Main();
                var nixilis = game.Put(0, Real("Ob Nixilis, the Hate-Twisted"));
                Effects(game).AddCounters(nixilis.InstanceId, CounterType.Loyalty, loyalty - 5);
                var bear = game.Put(1, Bear);
                game.Use(0, nixilis, "Destroy", On(bear));
                AnswerAll(game);
                Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, life)));
            }
        }

        [Test]
        public void HorizonStoneKeepsManaWithoutItsColor()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, Real("Horizon Stone"));
            game.GiveMana(0, "GGR");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((game.Player(0).ManaPool[ManaType.C], game.Player(0).ManaPool.Total), Is.EqualTo((3, 3)));
            Effects(game).MoveCards(new[] { stone.InstanceId }, ZoneType.Exile);
            game.AdvanceTo(TurnStep.Draw, 1);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void GaladrielsModesAreAllChosenOnlyOnce()
        {
            var game = new TestGame().Main();
            var galadriel = game.Put(0, Real("Galadriel, Light of Valinor"));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Create four 1/1 green Elf creature tokens."), "G");
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.PassAround();
            }
            Assert.That((game.Player(0).ManaPool[ManaType.G], Counters(galadriel), game.Player(0).Hand.Count - hand), Is.EqualTo((3, 1, 1)));
        }

        [Test]
        public void ViridianRevelLooksAtTheOwnerOfTheArtifact()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Viridian Revel"));
            var (mine, theirs) = (game.Put(0, Artifact("Mine")), game.Put(1, Artifact("Theirs")));
            game.Resolve(0, Sorcery("Gain control of target artifact."), "G", On(theirs));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Destroy all artifacts."), "G");
            AnswerAll(game);
            Assert.That((mine.Zone, theirs.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void BarrowgoyfCountsTypesAndNotCards()
        {
            var game = new TestGame().Main();
            var goyf = game.Put(0, Real("Barrowgoyf"));
            Assert.That(Stats(goyf), Is.EqualTo((0, 1)));
            for (var i = 0; i < 2; i++) game.Put(1, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3), ZoneType.Graveyard);
            Assert.That(Stats(goyf), Is.EqualTo((2, 3)));
        }

        [Test]
        public void AmaliaExploresForEveryLifelinkerAndEndsAtTwenty()
        {
            var game = new TestGame().Main();
            var amalia = game.Put(0, Real("Amalia Benavides Aguirre"));
            Effects(game).AddCounters(amalia.InstanceId, CounterType.PlusOnePlusOne, 16);
            var (one, two) = (game.Put(0, Creature(1, 1, "Lifelink")), game.Put(0, Creature(1, 1, "Lifelink")));
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Bear);
            game.Attack((one, At(1)), (two, At(2)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Stats(amalia), one.Zone, two.Zone), Is.EqualTo((42, (20, 20), ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void TheBattleMaceTakesWhatWasSacrificed()
        {
            foreach (var pays in new[] { true, false })
            {
                var game = new TestGame().Main();
                var mace = game.Put(0, Real("Nazgûl Battle-Mace"));
                var wearer = game.Put(0, Creature(2, 2));
                game.GiveMana(0, "CCC");
                game.Use(0, mace, "Equip", On(wearer));
                AnswerAll(game);
                game.Put(2, Enchantment("If a card would be put into a graveyard from anywhere, exile it instead."));
                var bear = game.Put(1, Bear);
                game.Resolve(0, Sorcery("Target player sacrifices a creature."), "G", At(1));
                while (game.State.PendingChoice == null) game.Pass();
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                game.Choose(pays ? 0 : 1);
                AnswerAll(game);
                Assert.That((bear.Zone, bear.ControllerId, game.Player(1).Life), Is.EqualTo(pays ? (ZoneType.Exile, 1, 37) : (ZoneType.Battlefield, 0, 40)));
            }
        }

        [Test]
        public void AjanisChosenHandsOverOnlyAurasThatFit()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ajani's Chosen"));
            var (land, foe) = (game.Put(1, Forest), game.Put(1, Bear));
            var onLand = game.Cast(0, Aura("Enchant land\nEnchanted land has \"{T}: Add {G}.\""), "G", On(land));
            AnswerAll(game);
            Assert.That((onLand.AttachedToId, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo(((int?)land.InstanceId, 1)));
            var onCreature = game.Cast(0, Aura("Enchant creature\nEnchanted creature gets +2/+2."), "G", On(foe));
            AnswerAll(game);
            var cats = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((cats.Count, onCreature.AttachedToId, Stats(foe)), Is.EqualTo((2, (int?)cats[1].InstanceId, (2, 2))));
        }

        [Test]
        public void ThatLandIsTheOneThatEntered()
        {
            foreach (var color in new[] { "R", "G" })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Akoum Hellkite"));
                game.Submit(new PlayLand(0, game.Put(0, MockDecks.BasicLand(color[0]), ZoneType.Hand).InstanceId));
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(1).Name)));
                AnswerAll(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(color == "R" ? 38 : 39));
            }
        }

        [Test]
        public void SoldeviAdnateTakesBlackOrArtifactCreatures()
        {
            var game = new TestGame().Main();
            var adnate = game.Put(0, Real("Soldevi Adnate"));
            var (stone, elf) = (game.Put(0, MockDecks.Card("Golem", "{4}", "Artifact Creature — Golem", "", 4, 4)), game.Put(0, Bear));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == adnate.InstanceId));
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
                game.Choose(game.Options.FindIndex(o => o.Contains("Golem")));
            }
            Assert.That((game.Player(0).ManaPool[ManaType.B], stone.Zone, elf.Zone), Is.EqualTo((4, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void AnArtifactLandMakesOneScarab()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Citadel", "", "Artifact Land", "{T}: Add {C}."), ZoneType.Graveyard);
            game.Put(1, Forest, ZoneType.Graveyard);
            game.Put(1, Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Canoptek Scarab Swarm"), "CCCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(1).Name)));
            AnswerAll(game);
            Assert.That((game.Player(1).Graveyard.Count, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((0, 2)));
        }

        [Test]
        public void ShayCormacSeesCreaturesWithABountyDie()
        {
            var game = new TestGame().Main();
            var shay = game.Put(0, Real("Shay Cormac"));
            var guarded = game.Put(1, Creature(2, 2, "Hexproof, indestructible"));
            game.GiveMana(0, "C");
            game.Use(0, shay, "lose");
            AnswerAll(game);
            var kill = game.Cast(0, Instant("Destroy target creature."), "G", On(guarded));
            AnswerAll(game);
            Assert.That((kill.Zone, guarded.Zone, Counters(shay)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 2)));
        }

        [Test]
        public void CosmicInterventionReturnsEverythingWithoutDying()
        {
            var game = new TestGame().Main();
            var (own, borrowed) = (game.Put(0, Creature(2, 2, "When ~ dies, you gain 5 life.")), game.Put(1, Bear));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(borrowed));
            game.Resolve(0, Real("Cosmic Intervention"), "WCCC");
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((own.Zone, borrowed.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 40)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((own.Zone, borrowed.Zone, borrowed.ControllerId), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void BanefireLooksAtTheChosenX()
        {
            foreach (var x in new[] { 4, 5 })
            {
                var game = new TestGame().Main();
                game.Resolve(0, Instant("Prevent all damage that would be dealt this turn."), "G");
                var fire = game.Put(0, Real("Banefire"), ZoneType.Hand);
                game.GiveMana(0, "RCCCCC".Substring(0, x + 1));
                game.Submit(new CastSpell(0, fire.InstanceId, x: x, targets: new[] { At(1) }));
                game.Cast(0, Instant("Counter target spell."), "G", On(fire));
                AnswerAll(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(x == 4 ? 40 : 35));
            }
        }

        [Test]
        public void HydraOmnivoreHurtsEverybodyOnce()
        {
            var game = new TestGame().Main();
            game.Attack((game.Put(0, Real("Hydra Omnivore")), At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Life).ToArray(), Is.EqualTo(new[] { 40, 32, 32, 32 }));
        }

        [Test]
        public void JourneyToEternityReturnsWithItsCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var journey = game.Resolve(0, Two("Journey to Eternity"), "BGC", On(bear));
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That((bear.Zone, journey.Zone, journey.Name), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, "Atzal, Cave of Eternity")));
        }

        [Test]
        public void MinnUsesThePowerThatTheIllusionHadLast()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Minn, Wily Illusionist"));
            EmptyHand(game, 0);
            var (small, large) = (game.Put(0, Bear, ZoneType.Hand), game.Put(0, Named("Moose", 3, 3), ZoneType.Hand));
            var illusion = game.Put(0, Creature(1, 1, subtype: "Illusion"));
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn."), "G", On(illusion));
            Assert.That(large.ManaValue, Is.EqualTo(1));
            var dear = game.Put(0, MockDecks.Card("Dear", "{3}", "Artifact", ""), ZoneType.Hand);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(illusion));
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            Assert.That(game.Options.Any(o => o.Contains(dear.Name)), Is.False);
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            AnswerAll(game);
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void MechanizedWarfareAddsToRedAndArtifactSources()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mechanized Warfare"));
            var walker = game.Put(1, Planeswalker(6, "+1: You gain 1 life."));
            foreach (var (color, target) in new[] { ("R", At(1)), ("G", At(1)), ("R", On(walker)), ("R", At(0)) }) game.Resolve(0, MockDecks.Card("Spark", "{" + color + "}", "Instant", "Spark deals 2 damage to any target."), color, target);
            Assert.That((game.Player(1).Life, walker.GetCounters(CounterType.Loyalty), game.Player(0).Life), Is.EqualTo((35, 3, 38)));
        }

        [Test]
        public void EmberwildeCaptainAnswersOncePerPlayer()
        {
            foreach (var target in new[] { "player", "planeswalker" })
            {
                var game = new TestGame().Main();
                game.Cast(0, Real("Emberwilde Captain"), "RCCC");
                AnswerAll(game);
                var walker = game.Put(0, Planeswalker(9, "+1: You gain 1 life."));
                game.Main(1);
                var (one, two) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)));
                var hand = game.Player(1).Hand.Count;
                var at = target == "player" ? At(0) : On(walker);
                game.Attack((one, at), (two, at));
                AnswerAll(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(target == "player" ? 40 - hand : 40));
            }
        }

        [Test]
        public void RealmsUnchartedWithTwoLandsGivesNothingToTheHand()
        {
            foreach (var number in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
                foreach (var color in "WUB".Substring(0, number)) game.PutOnTop(0, MockDecks.BasicLand(color));
                game.Cast(0, Real("Realms Uncharted"), "GCC");
                AnswerAll(game);
                Assert.That((game.Player(0).Graveyard.Count(c => c.Effective.HasType("Land")), game.Player(0).Hand.Count), Is.EqualTo((2, number - 2)));
            }
        }

        [Test]
        public void VanishingVerseWantsExactlyOneColor()
        {
            var game = new TestGame().Main();
            var (stone, gold, bear) = (game.Put(1, Artifact("Stone")), game.Put(1, MockDecks.Card("Gold", "{G}{W}", "Creature — Elf", "", 1, 1)), game.Put(1, Bear));
            var verse = game.Put(0, Real("Vanishing Verse"), ZoneType.Hand);
            game.GiveMana(0, "WB");
            foreach (var wrong in new[] { stone, gold }) game.AssertRejected(new CastSpell(0, verse.InstanceId, targets: new[] { On(wrong) }), "");
            game.Submit(new CastSpell(0, verse.InstanceId, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void TheUnstableAmuletsCardStaysPlayableWithoutIt()
        {
            var game = new TestGame().Main();
            var amulet = game.Put(0, Real("Unstable Amulet"));
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 4);
            var first = game.PutOnTop(0, MockDecks.Card("Ring", "{1}", "Artifact", ""));
            game.Use(0, amulet, "Exile");
            AnswerAll(game);
            amulet.IsTapped = false;
            var second = game.PutOnTop(0, MockDecks.Card("Bell", "{1}", "Artifact", ""));
            game.Use(0, amulet, "Exile");
            AnswerAll(game);
            game.GiveMana(0, "CC");
            game.AssertRejected(new CastSpell(0, first.InstanceId), "");
            Effects(game).MoveCards(new[] { amulet.InstanceId }, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Main(0);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, second.InstanceId));
            game.ResolveStack();
            Assert.That((first.Zone, second.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, 40)));
        }

        [Test]
        public void NornsDecreeRewardsAttacksOnThePoisoned()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Norn's Decree"));
            var (one, two) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)));
            Effects(game).AddPoison(2, 1);
            var hand = game.Player(1).Hand.Count;
            game.Attack((one, At(2)), (two, At(0)));
            AnswerAll(game);
            Assert.That(game.Player(1).Hand.Count - hand, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).PoisonCounters, game.Player(2).PoisonCounters), Is.EqualTo((1, 1)));
        }

        [Test]
        public void DressDownTakesOnlyTheAbilitiesFromBefore()
        {
            var game = new TestGame().Main();
            var bird = game.Put(1, Creature(1, 1, "Flying\nWhen ~ enters, you gain 1 life."));
            game.Cast(0, Real("Dress Down"), "UC");
            AnswerAll(game);
            Assert.That(bird.HasKeyword(Keyword.Flying), Is.False);
            game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", On(bird));
            Assert.That(bird.HasKeyword(Keyword.Flying), Is.True);
            game.Resolve(0, Creature(1, 1, "~ enters with a +1/+1 counter on it.\nWhen ~ enters, you gain 1 life."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(0).Battlefield.Count(c => Counters(c) > 0)), Is.EqualTo((40, 0)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Named(0, "Dress Down").Count, Is.EqualTo(0));
        }

        [Test]
        public void SmellFearNeedsNoSecondCreature()
        {
            var game = new TestGame().Main();
            var smell = game.Put(0, Real("Smell Fear"), ZoneType.Hand);
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, smell.InstanceId), "");
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Submit(new CastSpell(0, smell.InstanceId, targets: new[] { On(bear) }));
            AnswerAll(game);
            Assert.That((Counters(bear), bear.DamageMarked), Is.EqualTo((2, 0)));
        }

        [Test]
        public void VerityCircleIgnoresAttacksAndWhatEntersTapped()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Verity Circle"));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(1, Creature(1, 1, "~ enters tapped."), "G");
            var (one, guard) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1, "Vigilance")));
            game.Attack((one, At(2)), (guard, At(2)));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0));
            game.Resolve(1, Instant("Tap target creature."), "G", On(guard));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void TeferiMakesOthersCastAtSorceryTime()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Teferi, Mage of Zhalfir"));
            var answer = game.Put(2, Instant("You gain 1 life."), ZoneType.Hand);
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(2, "G");
            game.GiveMana(0, "GG");
            game.Cast(1, Instant("You gain 1 life."), "G");
            HandOver(game, 2);
            game.AssertRejected(new CastSpell(2, answer.InstanceId), "");
            HandOver(game, 0);
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void MurmurationCountsSpellsThatWereCountered()
        {
            var game = new TestGame().Main();
            var first = game.Cast(0, Sorcery("You gain 1 life."), "G");
            game.Cast(0, Instant("Counter target spell."), "G", On(first));
            AnswerAll(game);
            game.Put(0, Real("Murmuration"));
            game.AdvanceTo(TurnStep.EndStep);
            game.Cast(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That((game.Named(0, "Storm Crow").Count, Stats(game.Named(0, "Storm Crow")[0])), Is.EqualTo((3, (2, 3))));
        }

        [Test]
        public void TheMillenniumCalendarCountsWhatUntapped()
        {
            var game = new TestGame().Main(3);
            var calendar = game.Put(0, Real("The Millennium Calendar"));
            calendar.IsTapped = true;
            for (var i = 0; i < 2; i++) game.Put(0, Forest).IsTapped = true;
            game.Put(0, Forest);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((game.State.Stack.Count, calendar.GetCounters("time")), Is.EqualTo((1, 0)));
            AnswerAll(game);
            Assert.That(calendar.GetCounters("time"), Is.EqualTo(3));
            Effects(game).AddCounters(calendar.InstanceId, "time", 997);
            game.Pass();
            AnswerAll(game);
            Assert.That((calendar.Zone, game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((ZoneType.Graveyard, true, (int?)0)));
        }

        [Test]
        public void BenthicAnomalyAddsUpTheChosenCreatures()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Boss", "{2}{R}", "Legendary Creature — Ogre", "Flying", 2, 3));
            game.Put(2, Named("Moose", 3, 4));
            game.Cast(0, Real("Benthic Anomaly"), "UCCCCCC");
            while (game.State.Stack.Count < 2 && game.State.PendingChoice == null) game.Pass();
            while (!game.Player(0).Battlefield.Any(c => c.IsToken)) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            var token = game.Player(0).Battlefield.Single();
            Assert.That((Stats(token), token.Effective.HasType("Eldrazi"), token.Effective.HasType("Ogre") || token.Effective.HasType("Beast"), token.Effective.Colors.Count), Is.EqualTo(((5, 7), true, false, 0)));
        }

        [Test]
        public void BitterWorkDrawsForEachPlayer()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bitter Work"));
            var big = Enumerable.Range(0, 3).Select(_ => game.Put(0, Creature(4, 4))).ToList();
            var small = game.Put(0, Creature(3, 3));
            var hand = game.Player(0).Hand.Count;
            game.Attack((big[0], At(1)), (big[1], At(1)), (big[2], At(2)), (small, At(3)));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void WindswiftSliceKnowsThatDeathtouchNeedsOnlyOne()
        {
            var game = new TestGame().Main();
            var (own, foe) = (game.Put(0, Creature(5, 5, "Deathtouch")), game.Put(1, Creature(5, 5)));
            game.Resolve(0, Real("Windswift Slice"), "GCC", On(own), On(foe));
            Assert.That((foe.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 4)));
        }

        [Test]
        public void VolcanicTorrentCountsTheSpellOfItsCascade()
        {
            var game = new TestGame().Main();
            game.PutOnTop(0, Sorcery("You gain 1 life."));
            var giant = game.Put(1, Creature(9, 9));
            game.Cast(0, Real("Volcanic Torrent"), "RCCCC");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, giant.DamageMarked), Is.EqualTo((41, 2)));
        }

        [Test]
        public void HallOfEchoesSuspendsTheLegendRule()
        {
            var game = new TestGame().Main();
            var hall = game.Put(0, Real("Hall of Echoes"));
            var boss = game.Put(0, MockDecks.Card("Boss", "{2}{R}", "Legendary Creature — Ogre", "When Boss enters, you gain 1 life.", 2, 3));
            game.GiveMana(0, "CCCCC");
            game.Use(0, hall, "copy", On(boss));
            AnswerAll(game);
            Assert.That((hall.Name, hall.IsCreature, game.Named(0, "Boss").Count, game.Player(0).Life), Is.EqualTo(("Boss", true, 2, 40)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((hall.Name, hall.Zone, boss.Zone), Is.EqualTo(("Hall of Echoes", ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void AjaniGivesBothCountersToACreaturePlaneswalker()
        {
            var game = new TestGame().Main();
            var ajani = game.Put(0, Real("Ajani, the Greathearted"));
            var gideon = game.Put(0, Planeswalker(4, "0: Until end of turn, ~ becomes a 4/4 Human Soldier creature that's still a planeswalker."));
            game.Use(0, gideon, "becomes");
            AnswerAll(game);
            game.Use(0, ajani, "+1/+1 counter");
            AnswerAll(game);
            Assert.That((Counters(gideon), gideon.GetCounters(CounterType.Loyalty), ajani.GetCounters(CounterType.Loyalty)), Is.EqualTo((1, 5, 3)));
        }

        [Test]
        public void SludgeMonsterForgivesHorrors()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sludge Monster"));
            var (giant, horror) = (game.Put(1, Creature(8, 8, "Flying")), game.Put(1, Creature(7, 7, "Flying", "Horror")));
            foreach (var creature in new[] { giant, horror }) Effects(game).AddCounters(creature.InstanceId, "slime", 1);
            Assert.That((Stats(giant), giant.HasKeyword(Keyword.Flying), Stats(horror), horror.HasKeyword(Keyword.Flying)), Is.EqualTo(((2, 2), false, (7, 7), true)));
        }

        [Test]
        public void WellRestedWaitsForTheUpkeep()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Well Rested"), "GC", On(bear));
            bear.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((game.State.Stack.Count, Counters(bear)), Is.EqualTo((1, 0)));
            AnswerAll(game);
            Assert.That((Counters(bear), game.Player(0).Life), Is.EqualTo((2, 42)));
            game.Resolve(0, Instant("Tap target creature."), "G", On(bear));
            game.Resolve(0, Instant("Untap target creature."), "G", On(bear));
            AnswerAll(game);
            Assert.That((bear.IsTapped, Counters(bear)), Is.EqualTo((false, 2)));
        }

        [Test]
        public void TrashForTreasureCannotReturnWhatItCosts()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, Artifact("Stone"));
            var trash = game.Put(0, Real("Trash for Treasure"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.AssertRejected(new CastSpell(0, trash.InstanceId), "");
            var mill = game.Put(0, Artifact("Mill"), ZoneType.Graveyard);
            game.Submit(new CastSpell(0, trash.InstanceId, targets: new[] { On(mill) }));
            AnswerAll(game);
            Assert.That((stone.Zone, mill.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void TurnaboutChoosesWhenItResolves()
        {
            var game = new TestGame().Main();
            var (land, bear) = (game.Put(1, Forest), game.Put(1, Bear));
            game.Cast(0, Real("Turnabout"), "UUCC", At(1));
            Assert.That(game.State.PendingChoice, Is.Null);
            while (game.State.PendingChoice == null) game.Pass();
            var isTold = false;
            while (game.State.PendingChoice != null)
            {
                var land1 = game.Options.FindIndex(o => o.ToLowerInvariant().Contains("land"));
                isTold |= land1 >= 0;
                game.Choose(System.Math.Max(0, land1));
            }
            Assert.That((isTold, land.IsTapped, bear.IsTapped), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void BraidOfFireManaIsGoneBeforeTheDrawStep()
        {
            var game = new TestGame().Main();
            var braid = game.Put(0, Real("Braid of Fire"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That((game.Player(0).ManaPool[ManaType.R], braid.GetCounters("age")), Is.EqualTo((1, 1)));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void RiveteersAscendancyCanBeUsedLaterInTheTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Riveteers Ascendancy"));
            var altar = game.Put(0, Artifact("Altar"));
            var outlet = game.Put(0, Enchantment("Sacrifice a creature: You gain 1 life."));
            var (elf, one, two) = (game.Put(0, Named("Dear", 1, 1), ZoneType.Graveyard), game.Put(0, Bear), game.Put(0, Bear));
            var third = game.Put(0, Bear);
            game.Use(0, outlet, "Sacrifice");
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            AnswerAll(game, 1);
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Use(0, outlet, "Sacrifice");
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            AnswerAll(game);
            Assert.That((elf.Zone, elf.IsTapped, new[] { one, two, third }.Count(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo((ZoneType.Battlefield, true, 1)));
            game.Use(0, outlet, "Sacrifice");
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsCreature), Is.EqualTo(1));
            Assert.That(altar.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void QueenAllenalAddsOneSoldierForManyTokens()
        {
            var game = new TestGame().Main();
            var queen = game.Put(0, Real("Queen Allenal of Ruadach"));
            Assert.That(Stats(queen), Is.EqualTo((1, 1)));
            game.Resolve(0, Sorcery("Create three tapped 2/2 green Bear creature tokens with trample."), "G");
            var soldier = game.Named(0, "Soldier").Single();
            Assert.That((Stats(queen), soldier.IsTapped, soldier.HasKeyword(Keyword.Trample), game.Named(0, "Bear").Count), Is.EqualTo(((5, 5), true, false, 3)));
        }

        [Test]
        public void KataraDoublesTriggersOfAlliesThatEnterWithHer()
        {
            var game = new TestGame().Main();
            var katara = game.Put(0, Real("Katara, the Fearless"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1, "When this creature enters, you gain 1 life.", "Human Ally"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1, "When this creature enters, you gain 10 life.", "Human"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That((katara.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 52)));
        }

        [Test]
        public void SyrVondamSeesWhatLeavesWithIt()
        {
            foreach (var way in new[] { "Destroy", "Exile" })
            {
                var game = new TestGame().Main();
                var syr = game.Put(0, Real("Syr Vondam, Sunstar Exemplar"));
                game.Put(0, Bear);
                game.Put(0, Bear);
                game.Put(0, Bear, ZoneType.Graveyard);
                game.Resolve(0, Sorcery("Exile target card from a graveyard."), "G", On(game.Player(0).Graveyard.Last()));
                Assert.That(Counters(syr), Is.Zero);
                var stone = game.Put(1, Artifact("Stone"));
                Effects(game).AddCounters(syr.InstanceId, CounterType.PlusOnePlusOne, 2);
                game.Resolve(0, Sorcery(way + " all creatures."), "G");
                while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
                {
                    if (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Stone"))));
                    else game.ResolveStack();
                }
                Assert.That((game.Player(0).Life, stone.Zone), Is.EqualTo((42, ZoneType.Graveyard)), way);
            }
        }

        [Test]
        public void KataraOverwritesOlderBaseStatsOnly()
        {
            var game = new TestGame().Main();
            var katara = game.Put(0, Real("Katara, Water Tribe's Hope"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Target creature has base power and toughness 1/1 until end of turn."), "G", On(bear));
            game.Resolve(0, Sorcery("Target creature gets +1/+2 until end of turn."), "G", On(bear));
            game.GiveMana(0, "CCCC");
            game.Use(0, katara, "Waterbend");
            Assert.That(game.Options.Any(o => o == "0" || o == "X = 0"), Is.False);
            game.Choose(game.Options.FindIndex(o => o.EndsWith("4")));
            AnswerAll(game);
            var late = game.Put(0, Bear);
            Assert.That((Stats(bear), Stats(katara), Stats(late)), Is.EqualTo(((5, 6), (4, 4), (2, 2))));
        }

        [Test]
        public void NotoriousThrongCountsDamageOfAllSources()
        {
            foreach (var isProwl in new[] { false, true })
            {
                var game = new TestGame().Main();
                var rogue = game.Put(0, Creature(2, 2, subtype: "Human Rogue"));
                var other = game.Put(2, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
                game.Resolve(0, Sorcery("~ deals 3 damage to each player."), "G");
                HandOver(game, 2);
                game.Use(2, other, "damage", At(1));
                game.ResolveStack();
                game.Fight(rogue, At(1));
                game.AdvanceTo(TurnStep.PostcombatMain);
                var throng = game.Put(0, Real("Notorious Throng"), ZoneType.Hand);
                game.GiveMana(0, isProwl ? "UCCCCC" : "UCCC");
                game.Submit(new CastSpell(0, throng.InstanceId, option: isProwl ? "Prowl" : null));
                AnswerAll(game);
                Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(12));
                game.AdvanceTo(TurnStep.Upkeep);
                Assert.That(game.State.ActivePlayerId, Is.EqualTo(isProwl ? 0 : 1));
            }
        }

        [Test]
        public void AkroanHorseGivesSoldiersToTheOpponentsOfItsHolder()
        {
            var game = new TestGame().Main();
            var horse = game.Cast(0, Real("Akroan Horse"), "CCCC");
            game.ResolveStack();
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(1).Name)));
            AnswerAll(game);
            Assert.That(horse.ControllerId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            AnswerAll(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Named(p, "Soldier").Count).ToArray(), Is.EqualTo(new[] { 1, 0, 1, 1 }));
        }

        [Test]
        public void ResurrectionOrbWorksWithoutTheOrb()
        {
            var game = new TestGame().Main();
            var (orb, bear) = (game.Put(0, Real("Resurrection Orb")), game.Put(0, Bear));
            Effects(game).Attach(orb.InstanceId, bear.InstanceId);
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That((orb.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ClockspinningChoosesOnlyAtTheEnd()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Cast(0, Real("Clockspinning"), "U", On(bear));
            Assert.That(game.State.PendingChoice, Is.Null);
            AnswerAll(game, 1);
            Assert.That(Counters(bear), Is.EqualTo(2).Or.EqualTo(0));
            var bare = game.Put(0, Bear);
            var spell = game.Cast(0, Real("Clockspinning"), "U", On(bare));
            AnswerAll(game);
            Assert.That((spell.Zone, Counters(bare)), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void PermissionDeniedStopsAllOpponents()
        {
            var game = new TestGame().Main(1);
            var spell = game.Cast(1, Sorcery("This spell can't be countered.\nYou gain 1 life."), "G");
            HandOver(game, 0);
            game.Resolve(0, Real("Permission Denied"), "WU", On(spell));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
            foreach (var player in new[] { 1, 2, 3 })
            {
                var instant = game.Put(player, Instant("You gain 1 life."), ZoneType.Hand);
                HandOver(game, player);
                game.GiveMana(player, "G");
                game.AssertRejected(new CastSpell(player, instant.InstanceId), "");
            }
        }

        [Test]
        public void ThoughtseizeCostsLifeEvenWithoutACard()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            var land = game.Put(1, Forest, ZoneType.Hand);
            game.Resolve(0, Real("Thoughtseize"), "B", At(1));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, land.Zone), Is.EqualTo((38, ZoneType.Hand)));
        }

        [Test]
        public void ErebosSeesWhatDiesWithHimAndItsOwnTarget()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Altar" + i, "{B}{B}{B}", "Enchantment", ""));
            var erebos = game.Put(0, Real("Erebos, Bleak-Hearted"));
            var (one, two, three) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear));
            Assert.That(erebos.IsCreature, Is.True);
            game.GiveMana(0, "BC");
            var hand = game.Player(0).Hand.Count;
            game.Use(0, erebos, "Sacrifice", On(one));
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((1, 38)));
            game.Resolve(0, Sorcery("Exile all enchantments."), "G");
            Assert.That(erebos.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(new[] { one, two, three }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(2));
        }

        [Test]
        public void ErebosDrawsForThoseThatAreSacrificedWithHim()
        {
            var game = new TestGame().Main();
            var erebos = game.Put(0, Real("Erebos, Bleak-Hearted"));
            game.Put(0, Bear);
            game.Put(0, Bear);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Sacrifice all permanents you control."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, erebos.Zone), Is.EqualTo((2, ZoneType.Graveyard)));
        }

        [Test]
        public void OrdealOfNyleaTriggersForAnySacrifice()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var ordeal = game.Cast(0, Real("Ordeal of Nylea"), "GC", On(bear));
            game.ResolveStack();
            var lands = game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land"));
            game.Resolve(0, Sorcery("Sacrifice an enchantment."), "G");
            AnswerAll(game);
            Assert.That((ordeal.Zone, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")) - lands), Is.EqualTo((ZoneType.Graveyard, 2)));
            var second = game.Cast(0, Real("Ordeal of Nylea"), "GC", On(bear));
            game.ResolveStack();
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That((second.Zone, Counters(bear), game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")) - lands), Is.EqualTo((ZoneType.Graveyard, 3, 4)));
        }

        [Test]
        public void DissipationFieldReturnsAnyPermanent()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dissipation Field"));
            var own = game.Put(0, Artifact("Coffin"));
            var ping = game.Put(0, Enchantment("{G}: ~ deals 1 damage to you."));
            game.GiveMana(0, "G");
            game.Use(0, ping, "damage");
            AnswerAll(game);
            Assert.That((ping.Zone, own.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
            var bolt = game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            AnswerAll(game);
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void MoonmistLooksAtTheDamageOnly()
        {
            var game = new TestGame().Main();
            var (wolf, bear) = (game.Put(0, Creature(3, 3, subtype: "Wolf")), game.Put(0, Bear));
            game.Resolve(0, Real("Moonmist"), "GC");
            var late = game.Put(0, Creature(4, 4));
            game.Attack((wolf, At(1)), (bear, At(1)), (late, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void BoonReflectionDoublesALifeTotalThatRises()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Boon Reflection"));
            Effects(game).ChangeLife(0, -30);
            game.Resolve(0, Sorcery("Your life total becomes 20."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(30));
            game.Put(0, Real("Boon Reflection"));
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void NecrodominanceExilesItselfButNotTheSpell()
        {
            var game = new TestGame().Main();
            var necro = game.Put(0, Real("Necrodominance"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            var spell = game.Resolve(0, Sorcery("Destroy target enchantment."), "G", On(necro));
            Assert.That((necro.Zone, spell.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void NecrodominanceLimitsTheHandInTheOrderOfTime()
        {
            foreach (var isLast in new[] { true, false })
            {
                var game = new TestGame().Main();
                var free = Artifact("Spellbook");
                if (!isLast) game.Put(0, Real("Necrodominance"));
                game.Resolve(0, MockDecks.Card("Spellbook", "{0}", "Artifact", "You have no maximum hand size."), "");
                if (isLast) game.Put(0, Real("Necrodominance"));
                for (var i = 0; i < 4; i++) game.Put(0, Forest, ZoneType.Hand);
                Assert.That((game.Player(0).Hand.Count > 5, free.Name), Is.EqualTo((true, "Spellbook")));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game, 1);
                while (game.State.Step == TurnStep.EndStep && game.State.ActivePlayerId == 0) game.Pass();
                Assert.That(game.State.PendingChoice != null, Is.EqualTo(isLast));
            }
        }

        [Test]
        public void EnterTheInfiniteKeepsTheHandThisTurn()
        {
            var game = new TestGame(librarySize: 20).Main();
            game.Cast(0, Real("Enter the Infinite"), "UUUUCCCCCCCC");
            AnswerAll(game);
            Assert.That(game.Player(0).Library.Count, Is.EqualTo(1));
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        [Test]
        public void GargosFightsOnceForEachTargetedCreature()
        {
            var game = new TestGame().Main();
            var gargos = game.Put(0, Real("Gargos, Vicious Watcher"));
            var bear = game.Put(0, Bear);
            var (foe, other) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(2, 2)));
            game.Cast(0, Instant("Up to two target creatures each get +1/+1 until end of turn."), "G", On(gargos), On(bear));
            for (var i = 0; i < 30 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains(game.State.Stack.Count < 2 ? "1/1" : "2/2")));
                else game.ResolveStack();
            }
            Assert.That((foe.Zone, other.Zone, gargos.DamageMarked), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 3)));
        }

        [Test]
        public void StaffOfTitaniaMakesForests()
        {
            var game = new TestGame().Main();
            var (staff, bear) = (game.Put(0, Real("Staff of Titania")), game.Put(0, Bear));
            game.Put(0, Forest);
            Effects(game).Attach(staff.InstanceId, bear.InstanceId);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
            game.Attack((bear, At(1)));
            AnswerAll(game);
            var dryad = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(bear), Stats(dryad), dryad.Effective.HasType("Land"), dryad.Effective.ManaOptions.Count), Is.EqualTo(((4, 4), (1, 1), true, 1)));
        }

        [Test]
        public void ChaosWandStopsAtTheFirstSpell()
        {
            foreach (var isEmpty in new[] { false, true })
            {
                var game = new TestGame(librarySize: 10).Main();
                var wand = game.Put(0, Real("Chaos Wand"));
                var spell = isEmpty ? null : game.PutOnTop(1, Sorcery("You gain 5 life."));
                if (!isEmpty) game.PutOnTop(1, Bear);
                var count = game.Player(1).Library.Count;
                game.GiveMana(0, "CCCC");
                game.Use(0, wand, "Target opponent", At(1));
                AnswerAll(game);
                Assert.That((game.Player(0).Life, game.Player(1).Library.Count, game.Player(1).Exile.Count), Is.EqualTo((isEmpty ? 40 : 45, isEmpty ? count : count - 1, 0)));
                if (!isEmpty) Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            }
        }

        [Test]
        public void AncientAdamantoiseKeepsItsDamage()
        {
            var game = new TestGame().Main();
            var turtle = game.Put(0, Real("Ancient Adamantoise"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            game.Resolve(0, TestCards.LightningBolt, "R", On(bear));
            Assert.That((game.Player(0).Life, bear.Zone, turtle.DamageMarked), Is.EqualTo((40, ZoneType.Battlefield, 6)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(turtle.DamageMarked, Is.EqualTo(6));
            game.Resolve(1, Instant("~ deals 14 damage to target player."), "G", At(0));
            AnswerAll(game);
            Assert.That((turtle.Zone, game.Named(0, "Treasure").Count(c => c.IsTapped)), Is.EqualTo((ZoneType.Exile, 10)));
        }

        [Test]
        public void BirthingRitualNeedsACreatureTwice()
        {
            foreach (var case0 in new[] { "none", "lost", "kept" })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Birthing Ritual"));
                var bear = case0 == "none" ? null : game.Put(0, Bear);
                var (three, four) = (game.PutOnTop(0, MockDecks.Creature("Three", "{2}{G}", "Beast", 3, 3)), game.PutOnTop(0, MockDecks.Creature("Four", "{3}{G}", "Beast", 4, 4)));
                game.AdvanceTo(TurnStep.EndStep);
                Assert.That(game.State.Stack.Count, Is.EqualTo(case0 == "none" ? 0 : 1));
                if (case0 == "none") continue;
                if (case0 == "lost") game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
                while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
                {
                    if (game.State.PendingChoice == null) game.ResolveStack();
                    else
                    {
                        Assert.That((game.Options.Any(o => o.Contains("Four")), case0), Is.EqualTo((false, "kept")));
                        game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Three"))));
                    }
                }
                Assert.That((three.Zone, four.Zone), Is.EqualTo((case0 == "kept" ? ZoneType.Battlefield : ZoneType.Library, ZoneType.Library)));
            }
        }

        [Test]
        public void HamsphereCountsHamstersOnce()
        {
            var game = new TestGame().Main();
            var sphere = game.Put(0, Real("Rolling Hamsphere"));
            var driver = game.Put(0, Creature(3, 3));
            game.Use(0, sphere, "Crew");
            AnswerAll(game);
            Assert.That(driver.IsTapped, Is.True);
            game.Attack((sphere, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(2).Name)));
            AnswerAll(game);
            Assert.That((game.Player(2).Life, Stats(sphere)), Is.EqualTo((37, (7, 7))));
        }

        [Test]
        public void SwordOfBodyAndMindMillsWhatIsThere()
        {
            var game = new TestGame(librarySize: 12).Main();
            var (sword, bear) = (game.Put(0, Real("Sword of Body and Mind")), game.Put(0, MockDecks.Creature("Cub", "{R}", "Bear", 2, 2)));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            var left = game.Player(1).Library.Count;
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Graveyard.Count, game.Player(1).Library.Count, game.State.IsGameOver, game.Named(0, "Wolf").Count), Is.EqualTo((System.Math.Min(10, left), System.Math.Max(0, left - 10), false, 1)));
        }

        [Test]
        public void TimberwatchElfCountsAllElvesLate()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Real("Timberwatch Elf"));
            var bear = game.Put(0, Bear);
            game.Use(0, elf, "Target creature", On(bear));
            game.Put(1, Creature(1, 1, subtype: "Elf"));
            game.ResolveStack();
            game.Put(1, Creature(1, 1, subtype: "Elf"));
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
        }

        [Test]
        public void DarksteelJuggernautDiesWithoutToughness()
        {
            var game = new TestGame().Main();
            var juggernaut = game.Put(0, Real("Darksteel Juggernaut"));
            Assert.That(Stats(juggernaut), Is.EqualTo((1, 1)));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(juggernaut));
            Assert.That(juggernaut.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, Sorcery("Target creature gets -1/-1 until end of turn."), "G", On(juggernaut));
            Assert.That(juggernaut.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void RammasEchorCountsEarlierSpells()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Rammas Echor, Ancient Shield"), "WCCC");
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Named(0, "Wall").Count), Is.EqualTo((1, 1)));
            var second = new TestGame().Main();
            second.Resolve(0, Sorcery("You gain 1 life."), "G");
            second.Resolve(0, Real("Rammas Echor, Ancient Shield"), "WCCC");
            AnswerAll(second);
            Assert.That(second.Named(0, "Wall").Count, Is.Zero);
        }

        [Test]
        public void AnimationModuleSeesCountersThatThingsEnterWith()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Animation Module"));
            game.GiveMana(0, "CCC");
            game.Resolve(0, Creature(1, 1, "This creature enters with two +1/+1 counters on it."), "G");
            AnswerAll(game);
            Assert.That((game.Named(0, "Servo").Count, game.Player(0).ManaPool.Total <= 2), Is.EqualTo((1, true)));
        }

        [Test]
        public void NeyithDrawsOnceForSeveralFighters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Neyith of the Dire Hunt"));
            var (one, two) = (game.Put(0, Creature(3, 3)), game.Put(0, Creature(1, 5)));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Target creature fights another target creature."), "G", On(one), On(two));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            game.GiveMana(0, "CCG");
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(0);
            }
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void HelixPinnacleNeedsAHundredBeforeTheUpkeep()
        {
            foreach (var count in new[] { 99, 100 })
            {
                var game = new TestGame().Main();
                var helix = game.Put(0, Real("Helix Pinnacle"));
                Effects(game).AddCounters(helix.InstanceId, "tower", count);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                AnswerAll(game);
                Assert.That(game.State.IsGameOver, Is.EqualTo(count == 100));
            }
        }

        [Test]
        public void TeysaDoesNotSeeHerself()
        {
            var game = new TestGame().Main();
            var teysa = game.Put(0, Real("Teysa, Orzhov Scion"));
            var white = Enumerable.Range(0, 2).Select(_ => game.Put(0, MockDecks.Creature("Priest", "{W}{B}", "Cleric", 1, 1))).ToList();
            var foe = game.Put(1, Bear);
            game.Use(0, teysa, "Sacrifice", On(foe));
            AnswerAll(game);
            Assert.That((foe.Zone, teysa.Zone, game.Named(0, "Spirit").Count, white.Count(c => c.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 2, 2)));
        }

        [Test]
        public void DesertShootsAfterTheDamage()
        {
            var game = new TestGame().Main();
            var desert = game.Put(2, Real("Desert"));
            var elf = game.Put(0, Creature(1, 1));
            game.Attack((elf, At(1)));
            HandOver(game, 2);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 2).OfType<ActivateAbility>().Any(a => a.CardId == desert.InstanceId), Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat);
            HandOver(game, 2);
            game.Use(2, desert, "damage", On(elf));
            game.ResolveStack();
            Assert.That((elf.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 39)));
        }

        [Test]
        public void HydraBroodmasterNeedsToBeThere()
        {
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame().Main();
                var hydra = game.Put(0, Real("Hydra Broodmaster"));
                game.GiveMana(0, "CCCCG");
                game.Use(0, hydra, "Monstrosity");
                game.Choose(game.Options.FindIndex(o => o.EndsWith("2")));
                if (isGone) game.Resolve(0, Instant("Destroy target creature."), "G", On(hydra));
                AnswerAll(game);
                var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
                Assert.That((tokens.Count, tokens.All(t => Stats(t) == (2, 2)), Counters(hydra)), Is.EqualTo(isGone ? (0, true, 0) : (2, true, 2)));
            }
        }

        [Test]
        public void CanopyCoverStopsOpponentsOnly()
        {
            var game = new TestGame().Main();
            var (own, foe) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Cast(0, Real("Canopy Cover"), "GC", On(own));
            game.ResolveStack();
            game.Cast(0, Real("Canopy Cover"), "GC", On(foe));
            game.ResolveStack();
            game.Resolve(0, TestCards.LightningBolt, "R", On(foe));
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Graveyard));
            HandOver(game, 1);
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { On(own) }), "");
        }

        [Test]
        public void CompulsiveResearchLetsYouDiscardOneLand()
        {
            var game = new TestGame().Main();
            var hand = game.Player(1).Hand.Count;
            game.Cast(0, Real("Compulsive Research"), "UCC", At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            AnswerAll(game);
            Assert.That(game.Player(1).Hand.Count - hand, Is.EqualTo(2).Or.EqualTo(1));
        }

        [Test]
        public void CauldronOfSoulsReturnsWithoutThePersist()
        {
            var game = new TestGame().Main();
            var cauldron = game.Put(0, Real("Cauldron of Souls"));
            var (one, two) = (game.Put(0, Bear), game.Put(1, Bear));
            Effects(game).AddCounters(two.InstanceId, CounterType.MinusOneMinusOne, 1);
            game.Use(0, cauldron, "persist", On(one), On(two));
            game.ResolveStack();
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((one.Zone, Stats(one), two.Zone, one.Effective.Triggers.Any()), Is.EqualTo((ZoneType.Battlefield, (1, 1), ZoneType.Graveyard, false)));
        }

        [Test]
        public void HighSocietyHunterSeesWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("High-Society Hunter"));
            game.Put(0, Bear);
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void HornOfTheMarkTriggersForEachPlayer()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Horn of the Mark"));
            var cards = Enumerable.Range(0, 5).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack((cards[0], At(1)), (cards[1], At(1)), (cards[2], At(2)), (cards[3], At(2)), (cards[4], At(3)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
        }

        [Test]
        public void SiphonInsightAlsoPlaysLands()
        {
            var game = new TestGame().Main();
            game.PutOnTop(1, Bear);
            var land = game.PutOnTop(1, Forest);
            game.Cast(0, Real("Siphon Insight"), "UB", At(1));
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains("Forest")));
            AnswerAll(game);
            Assert.That((land.Zone, land.IsKnownTo(0), land.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, false)));
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That((land.Zone, land.ControllerId, land.IsFaceDown), Is.EqualTo((ZoneType.Battlefield, 0, false)));
        }

        [Test]
        public void RealmbreakerTakesALandThatWasThere()
        {
            var game = new TestGame().Main();
            var tree = game.Put(0, Real("Realmbreaker, the Invasion Tree"));
            for (var i = 0; i < 3; i++) game.PutOnTop(1, Bear);
            var land = game.Put(1, Forest, ZoneType.Graveyard);
            game.GiveMana(0, "CC");
            game.Use(0, tree, "Target opponent", At(1));
            AnswerAll(game);
            Assert.That((land.Zone, land.ControllerId, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, 0, true)));
            game.Resolve(0, Sorcery("Destroy target land."), "G", On(land));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void IfnirDeadlandsPaysWithItself()
        {
            var game = new TestGame().Main();
            var (land, foe) = (game.Put(0, Real("Ifnir Deadlands")), game.Put(1, Bear));
            game.GiveMana(0, "BBCC");
            game.Use(0, land, "-1/-1", On(foe));
            AnswerAll(game);
            Assert.That((land.Zone, foe.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void GhostwayReturnsWhatItExiled()
        {
            foreach (var isGhostway in new[] { true, false })
            {
                var game = new TestGame().Main();
                var (bear, stolen, foe) = (game.Put(0, Bear), game.Put(1, Bear), game.Put(1, Bear));
                game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(stolen));
                if (isGhostway) game.Resolve(0, Real("Ghostway"), "WCC");
                else
                {
                    var initiative = game.Put(0, Real("Legion's Initiative"));
                    game.GiveMana(0, "RW");
                    game.Use(0, initiative, "Exile");
                    game.ResolveStack();
                }
                Assert.That((bear.Zone, stolen.Zone, foe.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)));
                var late = game.Put(0, Bear);
                game.AdvanceTo(isGhostway ? TurnStep.EndStep : TurnStep.BeginningOfCombat);
                AnswerAll(game);
                Assert.That((bear.Zone, stolen.Zone, stolen.ControllerId, late.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 1, ZoneType.Battlefield)));
                Assert.That((bear.HasKeyword(Keyword.Haste), late.HasKeyword(Keyword.Haste)), Is.EqualTo((!isGhostway, false)));
            }
        }

        [Test]
        public void KroxaAsksForEveryDiscard()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            EmptyHand(game, 2);
            EmptyHand(game, 3);
            game.Put(1, Forest, ZoneType.Hand);
            game.Put(2, Bear, ZoneType.Hand);
            var kroxa = game.Cast(0, Real("Kroxa, Titan of Death's Hunger"), "BR");
            AnswerAll(game);
            Assert.That((kroxa.Zone, game.Player(1).Life, game.Player(2).Life, game.Player(3).Life), Is.EqualTo((ZoneType.Graveyard, 37, 40, 37)));
        }

        [Test]
        public void TheRavenManIsAsSlowAsASorcery()
        {
            var game = new TestGame().Main();
            var raven = game.Put(0, Real("The Raven Man"));
            game.Resolve(0, Sorcery("Target player discards a card."), "G", At(1));
            AnswerAll(game);
            game.GiveMana(0, "BCCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == raven.InstanceId), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            var bird = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(bird), bird.HasKeyword(Keyword.Flying)), Is.EqualTo(((1, 1), true)));
            game.GiveMana(0, "BCCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == raven.InstanceId), Is.False);
        }

        [Test]
        public void IvoryTowerCountsTheHandAtTheEnd()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ivory Tower"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var cards = game.Player(0).Hand.Count;
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + cards - 4));
        }
    }
}

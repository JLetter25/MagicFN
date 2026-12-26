using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Chroma, grandeur and federation, and cards that are revealed from a hand.
    public sealed partial class AbilityWordTests
    {
        private static CardDefinition Thing(string cost, string type = "Artifact") => MockDecks.Card("Thing", cost, type, "");
        private static string Names(IEnumerable<CardInstance> cards) => string.Join(", ", cards.Select(c => c.Name));

        /// <summary>Goes on until a player has priority again, with the same answer to everything that has it.</summary>
        private static void PassTo(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        // ---------------------------------------------------------------- Chroma

        [Test]
        public void ChromaCountsHybridSymbolsAndOnlyManaCosts()
        {
            // "A card with mana cost {3}{U/R}{U/R} has two red mana symbols in its mana cost." The text of a card does not count.
            var game = EmptyHands();
            game.Put(0, Thing("{1}{W}{W}"));
            game.Put(0, Thing("{W/B}{U}"));
            game.Put(0, MockDecks.Card("Talker", "{2}", "Artifact", "{W}{W}, {T}: You gain 1 life."));
            game.Put(1, Thing("{W}{W}{W}"));
            game.Resolve(0, Real("Springjack Shepherd"), "WCCC");
            game.ResolveStack();
            Assert.That(game.Named(0, "Goat").Count, Is.EqualTo(4), "Two, one, and one of its own.");
        }

        [Test]
        public void PrimalcruxCountsItselfOnlyOnTheBattlefield()
        {
            var game = EmptyHands();
            var crux = game.Put(0, Real("Primalcrux"));
            Assert.That(Sizes(crux), Is.EqualTo("6/6"));
            game.Put(0, Creature("{G}{G/W}"));
            game.Put(1, Creature("{G}{G}"));
            Assert.That(Sizes(crux), Is.EqualTo("8/8"));
            var other = InHand(game, Real("Primalcrux"));
            Assert.That((other.Power, other.Toughness), Is.EqualTo((8, 8)), "In a hand it counts what is on the battlefield, and not itself.");
        }

        [Test]
        public void UmbraStalkerCountsItselfInTheGraveyard()
        {
            var game = EmptyHands();
            var stalker = game.Put(0, Real("Umbra Stalker"), ZoneType.Hand);
            InGraveyard(game, Creature("{B}{B}"));
            InGraveyard(game, Thing("{B/G}"));
            InGraveyard(game, Creature("{B}{B}{B}"), 1);
            Assert.That((stalker.Power, stalker.Toughness), Is.EqualTo((3, 3)));
            game.Engine.MoveCard(stalker, ZoneType.Graveyard);
            Assert.That((stalker.Power, stalker.Toughness), Is.EqualTo((6, 6)), "You include the symbols in its own mana cost while it is in the graveyard.");
        }

        [Test]
        public void LightFromWithinLooksAtEachCreature()
        {
            // "{1}{W}{W} gets +2/+2 and {W/B}{W/B}{W/B}{W/B}{W/B} gets +5/+5."
            var game = EmptyHands();
            game.Put(0, Real("Light from Within"));
            var cards = new[] { game.Put(0, Creature("{1}{W}{W}")), game.Put(0, Creature("{W/B}{W/B}{W/B}{W/B}{W/B}")), game.Put(0, Creature("{G}")), game.Put(1, Creature("{W}")) };
            Assert.That(Sizes(cards), Is.EqualTo("4/4 7/7 2/2 2/2"));
        }

        [Test]
        public void SanityGrindingMillsForEachBlueSymbol()
        {
            var game = EmptyHands();
            for (var i = 0; i < 8; i++) game.PutOnTop(0, Forest);
            game.PutOnTop(0, Creature("{U}{U/R}"));
            game.PutOnTop(0, Creature("{2}{U}"));
            game.Resolve(0, Real("Sanity Grinding"), "UUU", GameTarget.Player(1));
            Finish(game);
            Assert.That((game.Player(1).Graveyard.Count, game.Player(0).Graveyard.Count), Is.EqualTo((3, 1)));
            Assert.That(Names(game.Player(0).Library.Skip(game.Player(0).Library.Count - 10).OrderBy(c => c.Name).Take(2)), Is.EqualTo("Beast, Beast"));
        }

        [Test]
        public void SanityGrindingWithFewerThanTenCards()
        {
            // "If there are fewer than ten cards in your library, reveal them all."
            var game = EmptyHands();
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.PutOnTop(0, Creature("{U}{U}"));
            game.PutOnTop(0, Forest);
            game.Resolve(0, Real("Sanity Grinding"), "UUU", GameTarget.Player(1));
            Finish(game);
            Assert.That((game.Player(1).Graveyard.Count, game.Player(0).Library.Count), Is.EqualTo((2, 2)));
        }

        [Test]
        public void PhosphorescentFeastCountsTheSymbolsOfTheRevealedCards()
        {
            var game = EmptyHands();
            InHand(game, Creature("{G}{G}", "Elf"));
            InHand(game, Creature("{G/W}{R}", "Goblin"));
            InHand(game, Creature("{G}{G}{G}", "Snake"));
            game.Resolve(0, Real("Phosphorescent Feast"), "GGGCC");
            game.Say("Reveal Elf", "Reveal Goblin", "Reveal no more");
            Assert.That(game.Player(0).Life, Is.EqualTo(46), "Three green symbols.");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3), "The cards stay in the hand.");
        }

        [Test]
        public void OutrageShamanAndHeartlashCinderCountTheirOwnSymbolsToo()
        {
            var game = EmptyHands();
            game.Put(0, Creature("{R}{R/G}"));
            var wall = game.Put(1, Creature("{W}", "Wall", 0, 9));
            game.Resolve(0, Real("Outrage Shaman"), "RRCCC");
            game.ResolveStack("Wall");
            Assert.That(wall.DamageMarked, Is.EqualTo(4));

            var cinder = game.Resolve(0, Real("Heartlash Cinder"), "RC");
            game.ResolveStack();
            Assert.That(Sizes(cinder), Is.EqualTo("6/1"), "Two of the beast, two of the shaman and one of its own.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(Sizes(cinder), Is.EqualTo("1/1"));
        }

        [Test]
        public void FieryBombardmentCountsTheSacrificedCreature()
        {
            var game = EmptyHands();
            var bombardment = game.Put(0, Real("Fiery Bombardment"));
            var goblin = game.Put(0, Creature("{R}{R}{R/W}", "Goblin"));
            game.GiveMana(0, "CC");
            game.Use(0, bombardment, "damage", GameTarget.Player(1));
            game.ResolveStack("Goblin");
            Assert.That((goblin.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 37)));

            game.Put(0, Bear);
            game.GiveMana(0, "CC");
            game.Use(0, bombardment, "damage", GameTarget.Player(1));
            game.ResolveStack("Bear");
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "No red symbol, no damage.");
        }

        // ---------------------------------------------------------------- Grandeur

        /// <summary>Uses the grandeur ability with the other card of that name in the hand.</summary>
        private static void Discard(TestGame game, CardInstance card, params GameTarget[] targets)
        {
            game.Use(0, card, "Discard another", targets);
            game.Say(card.Name);
        }

        [Test]
        public void GrandeurNeedsAnotherCardOfTheSameName()
        {
            var game = EmptyHands();
            var korlash = game.Put(0, Real("Korlash, Heir to Blackblade"));
            InHand(game, Bear);
            Assert.That(korlash.Zone, Is.EqualTo(ZoneType.Battlefield));
            foreach (var _ in Enumerable.Range(0, 3)) game.PutOnTop(0, MockDecks.BasicLand('B'));
            game.Put(0, MockDecks.BasicLand('B'));
            var index = korlash.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Discard another card named"));
            game.AssertRejected(new ActivateAbility(0, korlash.InstanceId, index), "");

            var second = InHand(game, Real("Korlash, Heir to Blackblade"));
            game.Submit(new ActivateAbility(0, korlash.InstanceId, index));
            game.Say("Korlash");
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack("Swamp", "Swamp");
            Assert.That((game.Named(0, "Swamp").Count, game.Named(0, "Swamp").Count(c => c.IsTapped), Sizes(korlash)), Is.EqualTo((3, 2, "3/3")));
        }

        [Test]
        public void PageLooseLeafFindsAnInstantOrSorcery()
        {
            var game = EmptyHands();
            var page = game.Put(0, Real("Page, Loose Leaf"));
            InHand(game, Real("Page, Loose Leaf"));
            game.PutOnTop(0, Counterspell);
            game.PutOnTop(0, LightningBolt);
            var first = new[] { game.PutOnTop(0, Bear), game.PutOnTop(0, Forest) };
            Discard(game, page);
            game.ResolveStack();
            Assert.That((Names(game.Player(0).Hand), game.Player(0).Library[0].Name), Is.EqualTo(("Lightning Bolt", "Counterspell")));
            Assert.That(first.All(c => game.Player(0).Library.ToList().IndexOf(c) >= game.Player(0).Library.Count - 2), Is.True);
        }

        [Test]
        public void SkoaSacrificesTwoMountainsAsWell()
        {
            var game = EmptyHands();
            var skoa = game.Put(0, Real("Skoa, Embermage"));
            InHand(game, Real("Skoa, Embermage"));
            var mountains = new[] { game.Put(0, MockDecks.BasicLand('R')), game.Put(0, MockDecks.BasicLand('R')) };
            game.Use(0, skoa, "Discard another", GameTarget.Player(1));
            game.ResolveStack("Mountain", "Mountain", "Skoa");
            Assert.That((Zones(mountains), game.Player(1).Life), Is.EqualTo(("Graveyard Graveyard", 36)));
        }

        [Test]
        public void BaruMakesAWurmAsLargeAsTheLandsAreThen()
        {
            var game = EmptyHands();
            var baru = game.Put(0, Real("Baru, Fist of Krosa"));
            InHand(game, Real("Baru, Fist of Krosa"));
            game.Put(0, Forest);
            Discard(game, baru);
            game.Put(0, Forest);
            game.ResolveStack();
            // "The size of the Wurm token is determined when the activated ability resolves. It won't change as the number of lands you control changes."
            Assert.That(Sizes(game.Named(0, "Wurm").Single()), Is.EqualTo("2/2"));
            var red = game.Put(0, Creature("{R}"));
            var forest = InHand(game, Forest);
            game.Submit(new PlayLand(0, forest.InstanceId));
            game.ResolveStack();
            Assert.That((Sizes(game.Named(0, "Wurm").Single(), baru, red), baru.HasKeyword("Trample")), Is.EqualTo(("3/3 5/5 2/2", true)), "The first ability is about green creatures.");
        }

        [Test]
        public void TaroxCountsItsPowerAsTheAbilityResolves()
        {
            var game = EmptyHands();
            var tarox = game.Put(0, Real("Tarox Bladewing"));
            InHand(game, Real("Tarox Bladewing"));
            Discard(game, tarox);
            var growth = Instant("Target creature gets +2/+2 until end of turn.");
            game.Resolve(0, growth, "G", On(tarox));
            Assert.That(Sizes(tarox), Is.EqualTo("6/5"));
            game.ResolveStack();
            Assert.That(Sizes(tarox), Is.EqualTo("12/11"));
            game.Resolve(0, growth, "G", On(tarox));
            Assert.That(Sizes(tarox), Is.EqualTo("14/13"), "The bonus does not change later in the turn.");
        }

        [Test]
        public void OrissSilencesAPlayerForTheTurn()
        {
            var game = EmptyHands();
            var oriss = game.Put(0, Real("Oriss, Samite Guardian"));
            InHand(game, Real("Oriss, Samite Guardian"));
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            Discard(game, oriss, GameTarget.Player(1));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "R");
            game.AssertRejected(new CastSpell(1, InHand(game, LightningBolt, 1).InstanceId, targets: new[] { GameTarget.Player(0) }), "");
            var late = game.Put(1, Bear);
            Assert.That((bear.HasKeyword(Keyword.CannotAttack), late.HasKeyword(Keyword.CannotAttack), oriss.HasKeyword(Keyword.CannotAttack)), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void LinessaTakesOneOfEachKindInOrder()
        {
            // "The permanents are returned one at a time, in a specific sequence. The player can't return an artifact creature and have that count
            // as both the artifact and the creature."
            var game = EmptyHands();
            var linessa = game.Put(0, Real("Linessa, Zephyr Mage"));
            InHand(game, Real("Linessa, Zephyr Mage"));
            var golem = game.Put(1, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            var (rock, charm, land, second) = (game.Put(1, Thing("{1}")), game.Put(1, Thing("{G}", "Enchantment")), game.Put(1, Forest), game.Put(1, Forest));
            Discard(game, linessa, GameTarget.Player(1));
            game.ResolveStack();
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "That player chooses.");
                game.Choose(0);
                game.ResolveStack();
            }
            Assert.That(Zones(golem, rock, charm), Is.EqualTo("Hand Hand Hand"));
            Assert.That(new[] { land, second }.Count(c => c.Zone == ZoneType.Hand), Is.EqualTo(1));
        }

        [Test]
        public void LinessaReturnsACreatureOfManaValueX()
        {
            var game = EmptyHands();
            var linessa = game.Put(0, Real("Linessa, Zephyr Mage"));
            var bear = game.Put(1, Bear);
            game.GiveMana(0, "UUCC");
            var index = linessa.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("mana value X"));
            game.Submit(new ActivateAbility(0, linessa.InstanceId, index, new[] { On(bear) }, x: 2));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
        }

        // ---------------------------------------------------------------- Federation

        [TestCase(1, 1)]
        [TestCase(4, 2)]
        [TestCase(6, 3)]
        public void SarekDrawsACardForEveryFiveTypes(int more, int cards)
        {
            var game = EmptyHands();
            var sarek = game.Put(0, Real("Sarek, Federation Ambassador"));
            var types = new[] { "Human Officer", "Elf Druid", "Goblin Warrior", "Dwarf Cleric", "Merfolk Wizard", "Orc Shaman", "Cat Rogue" };
            var others = types.Take(more + 1).Select(t => game.Put(0, Creature("{1}", t))).ToList();
            // Two of its own and two for each of the others.
            game.Put(0, Creature("{1}", "Borg Horror"));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards), $"{2 * more + 4} types");
            Assert.That((Sizes(sarek), Sizes(others[0])), Is.EqualTo(cards >= 3 ? ("2/7", "4/4") : ("0/5", "2/2")));
        }

        [Test]
        public void ABorgIsNotCountedButItsTypesMayBe()
        {
            // "If you control a Borg Noble and a Human Noble, the number of creature types among non-Borg creatures you control is two."
            var game = EmptyHands();
            var archer = game.Resolve(0, Real("Captain Jonathan Archer"), "GCC");
            game.ResolveStack();
            var porthos = game.Named(0, "Porthos").Single();
            Assert.That((Sizes(porthos), porthos.Effective.HasType("Legendary"), porthos.Effective.HasType("Dog")), Is.EqualTo(("1/1", true, true)));
            game.Put(0, Creature("{1}", "Borg Noble"));
            game.Put(0, Creature("{1}", "Human Noble"));
            archer.SummoningSickness = false;
            game.GiveMana(0, "G");
            game.Use(0, archer, "gets +X/+X", On(porthos));
            game.ResolveStack();
            Assert.That(Sizes(porthos), Is.EqualTo("5/5"), "Human, Officer, Dog and Noble.");
        }

        [Test]
        public void ArchersAbilityIsOnlyForTheOwnMainPhase()
        {
            var game = EmptyHands();
            var archer = game.Put(0, Real("Captain Jonathan Archer"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "G");
            var index = archer.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("+X/+X"));
            game.AssertRejected(new ActivateAbility(0, archer.InstanceId, index, new[] { On(archer) }), "");
        }

        [Test]
        public void JeanLucWelcomesFaeries()
        {
            var game = EmptyHands();
            var captain = game.Put(0, Real("Jean-Luc, Mon Capitaine"));
            var faerie = game.Resolve(0, Creature("{U}", "Faerie Rogue", 1, 1), "U");
            Assert.That(Sizes(faerie), Is.EqualTo("3/3"), "Human and Officer. Its own types are not on the battlefield yet.");
            var second = game.Resolve(0, Creature("{U}", "Faerie Wizard", 1, 1), "U");
            Assert.That(Sizes(second, faerie, captain), Is.EqualTo("5/5 3/3 5/3"), "Human, Officer, Faerie and Rogue.");
            var other = game.Resolve(0, Creature("{U}", "Bird", 1, 1), "U");
            Assert.That(Sizes(other), Is.EqualTo("1/1"));
        }

        [Test]
        public void JeanLucDoesNotCountWhatEntersAtTheSameTime()
        {
            var game = EmptyHands();
            game.Put(0, Real("Jean-Luc, Mon Capitaine"));
            var faerie = InGraveyard(game, Creature("{U}", "Faerie Rogue", 1, 1));
            InGraveyard(game, Creature("{U}", "Bird Knight", 1, 1));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That(Sizes(faerie), Is.EqualTo("3/3"));
        }

        [Test]
        public void AngelsThatEnterTogetherDoNotCountEachOther()
        {
            var game = EmptyHands();
            game.Put(0, Real("Giada, Font of Hope"));
            var first = game.Resolve(0, Creature("{W}", "Angel", 1, 1), "W");
            Assert.That(Sizes(first), Is.EqualTo("2/2"), "Giada is an Angel, too.");
            var others = new[] { InGraveyard(game, Creature("{W}", "Angel", 1, 1)), InGraveyard(game, Creature("{W}", "Angel", 1, 1)) };
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That(Sizes(others), Is.EqualTo("3/3 3/3"));
        }

        [Test]
        public void InfiniteDiversityCastsACopyForEachType()
        {
            var game = EmptyHands();
            game.Put(0, Creature("{1}", "Human Wizard"));
            game.Put(0, Bear);
            var bolt = InGraveyard(game, LightningBolt);
            var diversity = game.Cast(0, Real("Infinite Diversity"), "RRCCCCCCC", On(bolt));
            game.ResolveStack();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++) game.Say(game.Options.Any(o => o.StartsWith("Cast ")) ? "Cast " : "P1");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, Zones(bolt, diversity)), Is.EqualTo((31, "Exile Exile")), "Three copies.");
        }

        [Test]
        public void HoshiSatoLooksAtAsManyCards()
        {
            var game = EmptyHands();
            game.Put(0, Bear);
            var cards = new[] { Counterspell, LightningBolt, Forest, Bear }.Select(c => game.PutOnTop(0, c)).Reverse().ToArray();
            game.Resolve(0, Real("Hoshi Sato, Exolinguist"), "UCCCC");
            game.ResolveStack();
            Assert.That(game.Options.Count, Is.EqualTo(3), "Human, Scientist and Bear.");
            game.Say("Lightning Bolt");
            Assert.That((Names(game.Player(0).Hand), game.Player(0).Library[0]), Is.EqualTo(("Lightning Bolt", cards[3])));
        }

        [Test]
        public void StarfleetAcademyMakesManaWithoutTheStack()
        {
            var game = EmptyHands();
            var academy = game.Put(0, Real("Starfleet Academy"));
            game.Put(0, Creature("{1}", "Human Wizard"));
            game.Put(0, Creature("{1}", "Elf Wizard"));
            game.GiveMana(0, "WWWWW");
            var green = academy.Effective.ManaOptions.ToList().FindIndex(o => o.CountOf != null && o.Produces.Contains(ManaType.G));
            game.Submit(new TapForMana(0, academy.InstanceId, green));
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.G]), Is.EqualTo((0, 3, 3)));
        }

        [Test]
        public void SaavikDealsDamageToAnAttacker()
        {
            var game = EmptyHands();
            var ogre = game.Put(1, Creature("{1}", "Ogre", 4, 4));
            game.Put(0, Bear);
            game.Main(1);
            game.Attack((ogre, GameTarget.Player(0)));
            PassTo(game, 0);
            game.Resolve(0, Real("Saavik, Stoic Student"), "WCCCC");
            game.ResolveStack();
            Assert.That(ogre.DamageMarked, Is.EqualTo(3), "Vulcan, Advisor and Bear.");
        }

        // ---------------------------------------------------------------- Cards revealed from a hand

        /// <summary>Two green cards and one of each other color, in the hand of the first player.</summary>
        private static TestGame WithColors()
        {
            var game = EmptyHands();
            foreach (var (cost, name) in new[] { ("{G}", "Elf"), ("{G/U}", "Snake"), ("{W}", "Knight"), ("{U}", "Bird"), ("{B}", "Rat"), ("{R}", "Goblin"), ("{R}{R}", "Dragon"), ("{B}", "Zombie"), ("{W}", "Cat"), ("{2}", "Golem") }) InHand(game, Creature(cost, name));
            return game;
        }

        [Test]
        public void ScentsCountTheCardsThatAreRevealed()
        {
            var game = WithColors();
            var bear = game.Put(1, Creature("{G}", "Bear", 3, 3));
            game.Resolve(0, Real("Scent of Ivy"), "G", On(bear));
            Assert.That(string.Join(" | ", game.Options), Is.EqualTo("Reveal Elf | Reveal Snake | Reveal all 2 of them | Reveal no more"));
            game.Say("Reveal Elf", "Reveal Snake");
            Finish(game);
            Assert.That(Sizes(bear), Is.EqualTo("5/5"));

            game.Resolve(0, Real("Scent of Nightshade"), "BC", On(bear));
            game.Say("Reveal Rat", "Reveal no more");
            Assert.That(Sizes(bear), Is.EqualTo("4/4"));

            game.Resolve(0, Real("Scent of Jasmine"), "W");
            game.Say("Reveal Knight", "Reveal Cat");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44));

            game.Resolve(0, Real("Scent of Cinder"), "RC", GameTarget.Player(1));
            game.Say("Reveal Goblin", "Reveal Dragon");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((38, 10)));
        }

        [Test]
        public void ScentOfBrineAsksForAsMuchManaAsCardsWereRevealed()
        {
            foreach (var pays in new[] { true, false })
            {
                var game = WithColors();
                PassTo(game, 1);
                var bolt = game.Cast(1, LightningBolt, "R", GameTarget.Player(0));
                PassTo(game, 0);
                game.Cast(0, Real("Scent of Brine"), "UC", GameTarget.Card(bolt.InstanceId));
                game.GiveMana(1, "GG");
                game.ResolveStack("Reveal Snake", "Reveal Bird");
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
                game.Say(pays ? "Pay {2}" : "Don't pay");
                game.ResolveStack();
                Assert.That((bolt.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, pays ? 37 : 40)));
            }
        }

        [Test]
        public void SeersDoTheSameAgainAndAgain()
        {
            var game = WithColors();
            var bear = game.Put(1, Creature("{G}", "Bear", 3, 3));
            CardInstance Seer(string name) => game.Put(0, Real(name));
            game.GiveMana(0, "GCC");
            game.Use(0, Seer("Ivy Seer"), "Reveal", On(bear));
            game.ResolveStack("Reveal Elf", "Reveal no more");
            Assert.That(Sizes(bear), Is.EqualTo("4/4"));

            game.GiveMana(0, "BCC");
            game.Use(0, Seer("Nightshade Seer"), "Reveal", On(bear));
            game.ResolveStack("Reveal Rat", "Reveal Zombie");
            Finish(game);
            Assert.That(Sizes(bear), Is.EqualTo("2/2"));

            game.GiveMana(0, "WCC");
            game.Use(0, Seer("Jasmine Seer"), "Reveal");
            game.ResolveStack("Reveal Cat", "Reveal no more");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));

            game.GiveMana(0, "RCC");
            game.Use(0, Seer("Cinder Seer"), "Reveal", On(bear));
            game.ResolveStack("Reveal Goblin", "Reveal Dragon");
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));

            var spell = game.Cast(0, Bear, "GC");
            game.GiveMana(0, "UCC");
            game.Use(0, Seer("Brine Seer"), "Reveal", On(spell));
            game.ResolveStack("Reveal no more");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack).Or.EqualTo(ZoneType.Battlefield), "Nobody has to pay {0}.");
            Finish(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Creatures that cannot attack

        [Test]
        public void IntimidationBoltLeavesOnlyItsTargetToAttack()
        {
            // "If the targeted creature survives the damage, it can attack this turn, but no other creatures can."
            var game = EmptyHands();
            var (wall, bear) = (game.Put(0, Creature("{1}", "Giant", 2, 5)), game.Put(0, Bear));
            game.Resolve(0, Real("Intimidation Bolt"), "RWC", On(wall));
            var late = game.Put(0, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, GameTarget.Player(1))), "");
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(late.InstanceId, GameTarget.Player(1))), "");
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(wall.InstanceId, GameTarget.Player(1))));
        }

        [Test]
        public void IntimidationBoltStopsEveryoneWhenItsTargetIsGone()
        {
            // "If the targeted creature is destroyed, no creatures can attack this turn, including creatures that enter later on."
            var game = EmptyHands();
            var (bear, other) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Resolve(0, Real("Intimidation Bolt"), "RWC", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            var again = game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield. It gains haste."), "G", On(bear));
            Assert.That((bear.Zone, again.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            Assert.That((bear.HasKeyword(Keyword.CannotAttack), other.HasKeyword(Keyword.CannotAttack)), Is.EqualTo((true, true)));
        }

        [Test]
        public void SomeCardsKeepOneCreatureFromAttacking()
        {
            var game = EmptyHands();
            var bears = Enumerable.Range(0, 4).Select(_ => game.Put(1, Bear)).ToArray();
            var victim = game.Put(0, Bear);
            var (rusalka, netter) = (game.Put(0, Real("Martyred Rusalka")), game.Put(0, Real("Netter en-Dal")));
            InHand(game, Forest);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "WWWCCC");
            game.Use(0, rusalka, "can't attack", On(bears[0]));
            game.Say("Bear");
            game.Use(0, netter, "can't attack", On(bears[1]));
            game.Say("Forest");
            var heart = InHand(game, Real("Change of Heart"));
            game.Submit(new CastSpell(0, heart.InstanceId, targets: new[] { On(bears[2]) }, option: "Buyback"));
            game.ResolveStack();
            Assert.That(Zones(victim, heart), Is.EqualTo("Graveyard Hand"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(string.Join(" ", bears.Select(b => b.HasKeyword(Keyword.CannotAttack))), Is.EqualTo("True True True False"));
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bears[0].InstanceId, GameTarget.Player(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bears[3].InstanceId, GameTarget.Player(0))));
        }

        [Test]
        public void EdificeOfAuthorityDetainsWithThreeBricks()
        {
            var game = EmptyHands();
            var (edifice, tapper) = (game.Put(0, Real("Edifice of Authority")), game.Put(1, MockDecks.Creature("Tapper", "{1}", "Human", 1, 1, "{T}: You gain 1 life.")));
            var index = edifice.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("three or more"));
            for (var i = 0; i < 3; i++)
            {
                game.GiveMana(0, "C");
                game.AssertRejected(new ActivateAbility(0, edifice.InstanceId, index, new[] { On(tapper) }), "");
                game.Use(0, edifice, "Put a brick counter", On(tapper));
                game.ResolveStack();
                Assert.That((edifice.GetCounters("brick"), tapper.HasKeyword(Keyword.CannotAttack)), Is.EqualTo((i + 1, true)));
                edifice.IsTapped = false;
            }
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, edifice.InstanceId, index, new[] { On(tapper) }));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AssertRejected(new ActivateAbility(1, tapper.InstanceId, 0), "");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            PassTo(game, 1);
            game.Submit(new ActivateAbility(1, tapper.InstanceId, 0));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Cards with a rule that hardly any other card has, with their official texts and rulings.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Altar => MockDecks.Card("Altar", "{3}", "Artifact", "Sacrifice a creature: Add {C}{C}.");

        private static List<CardInstance> FindAll(TestGame game, int player, string name) => game.State.GetPlayer(player).Battlefield.Where(c => c.Name == name).ToList();

        // ---------------------------------------------------------------- The Master, Multiplied

        [Test]
        public void TheMasterMultiplies()
        {
            var game = Start(3);
            var master = game.Put(0, Real("The Master, Multiplied"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((master, At(1)));
            Answer(game, "Create a copy");
            // The legend rule does not count for the token, and it is not exiled at end of combat, because the ability cannot do that.
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            var token = FindAll(game, 0, master.Name).Single(c => c.IsToken);
            Assert.That((token.Zone, master.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));

            // Both attack the same player, and each of them makes one more against the other one.
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((master, At(1)), (token, At(1)));
            Answer(game, "Create a copy");
            Assert.That(FindAll(game, 0, master.Name).Count, Is.EqualTo(4));
            Assert.That(game.State.Combat.Attackers.Count(a => a.DefendingPlayerId == 2), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(FindAll(game, 0, master.Name).Count, Is.EqualTo(4));

            // The tokens have the same abilities. But without any of them the ability at end of combat would work.
            game.Engine.MoveCard(master, ZoneType.Graveyard);
            Finish(game);
            Assert.That(FindAll(game, 0, master.Name).Count, Is.EqualTo(3));
        }

        [Test]
        public void TheMasterKeepsOnlyCreatureTokens()
        {
            // "Sacrifice it at the beginning of the next end step."
            var game = Start(2);
            game.Put(0, Real("The Master, Multiplied"));
            var feldon = game.Put(0, Real("Feldon of the Third Path"));
            var ghoul = game.Put(0, Creature("Ghoul", "{2}{B}", 3, 3, "Zombie"), ZoneType.Graveyard);
            game.Put(0, Real("Sneak Attack"));
            game.Put(0, Creature("Ogre", "{2}{R}", 4, 2, "Ogre"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Use(0, feldon, "copy", On(ghoul));
            game.ResolveStack();
            game.GiveMana(0, "R");
            game.Use(0, game.Named(0, "Sneak Attack").Single(), "");
            game.ResolveStack("Yes");
            Assert.That(new[] { "Ghoul", "Ogre" }.Select(n => FindAll(game, 0, n).Count), Is.EqualTo(new[] { 1, 1 }));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(new[] { "Ghoul", "Ogre" }.Select(n => FindAll(game, 0, n).Count), Is.EqualTo(new[] { 1, 0 }));
        }

        [Test]
        public void TheMasterLeavesNoChoiceToSacrificeATokenForATrigger()
        {
            var game = Start(2);
            game.Put(0, Real("The Master, Multiplied"));
            var bear = game.Put(0, TestGame.Bear);
            var maker = MockDecks.Card("Maker", "{0}", "Sorcery", "Create a 1/1 white Soldier creature token.");
            var butcher = MockDecks.Creature("Butcher", "{0}", "Human", 1, 1, "When ~ enters, you may sacrifice another creature. If you do, draw two cards.");
            game.Resolve(0, maker, "");
            var hand = game.State.GetPlayer(0).Hand.Count;
            game.Cast(0, butcher, "");
            game.PassAround();
            game.PassAround();
            Assert.That(game.Options, Is.EqualTo(new[] { "Sacrifice another creature", "Don't pay" }));
            game.Choose(0);
            Assert.That(game.Options, Is.EqualTo(new[] { "Sacrifice The Master, Multiplied", "Sacrifice Bear" }));
            Answer(game, "Bear");
            Assert.That((bear.Zone, FindAll(game, 0, "Soldier").Count, game.State.GetPlayer(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 1, 2)));

            // What spells, activated abilities and opponents ask for is something else.
            game.Resolve(0, MockDecks.Card("Rites", "{0}", "Instant", "Sacrifice a creature token."), "");
            Assert.That(FindAll(game, 0, "Soldier").Count, Is.EqualTo(0));
        }

        [Test]
        public void ManaForATriggerMayStillComeFromATokenOfTheMaster()
        {
            // The sacrifice is the cost of the mana ability, and the trigger only asks for mana.
            var game = Start(2);
            game.Put(0, Real("The Master, Multiplied"));
            game.Put(0, Altar);
            game.Resolve(0, MockDecks.Card("Maker", "{0}", "Sorcery", "Create a 1/1 white Soldier creature token."), "");
            var hand = game.State.GetPlayer(0).Hand.Count;
            game.Cast(0, MockDecks.Creature("Scholar", "{0}", "Human", 1, 1, "When ~ enters, you may pay {2}. If you do, draw a card."), "");
            game.PassAround();
            game.PassAround();
            Answer(game, "Yes", "Altar", "Soldier", "Pay");
            Assert.That((FindAll(game, 0, "Soldier").Count, game.State.GetPlayer(0).Hand.Count - hand), Is.EqualTo((0, 1)), game.Engine.Log.Last());
        }

        // ---------------------------------------------------------------- What cannot be sacrificed

        [Test]
        public void SigardaTakesAwayTheChoiceToSacrifice()
        {
            // "If that spell or ability gives you the option to sacrifice a permanent (as Desecration Demon does), you can't take that option."
            var game = Start(2);
            game.Put(1, Real("Sigarda, Host of Herons"));
            var demon = game.Put(0, Real("Desecration Demon"));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That((demon.IsTapped, Counters(demon)), Is.EqualTo((false, 0)));
        }

        [Test]
        public void WhatCannotBeSacrificedMakesNoManaThatWay()
        {
            var game = Start(2);
            var spawn = game.Put(0, MockDecks.Creature("Spawn", "{0}", "Eldrazi Spawn", 0, 1, "Sacrifice ~: Add {C}."));
            game.Put(0, Altar);
            var suit = game.Put(0, Real("Assault Suit"));
            Assert.That(ManaActions(game, 0, spawn).Count, Is.EqualTo(1));
            game.GiveMana(0, "CCC");
            game.Use(0, suit, "Equip", On(spawn));
            game.ResolveStack();
            Assert.That(ManaActions(game, 0, spawn).Count, Is.EqualTo(0));
            Assert.That(ManaActions(game, 0, game.Named(0, "Altar").Single()).Count, Is.EqualTo(0));
        }

        [Test]
        public void ASagaThatCannotBeSacrificedStays()
        {
            var game = Start(2);
            var saga = game.Put(0, MockDecks.Card("Tale", "{1}", "Enchantment Creature — Saga Bird", "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after I.)\nI — You gain 2 life.", 2, 2));
            var suit = game.Put(0, Real("Assault Suit"));
            game.GiveMana(0, "CCC");
            game.Use(0, suit, "Equip", On(saga));
            game.ResolveStack();
            Add(game, saga, CounterType.Lore, 1);
            game.Notice();
            Finish(game);
            Assert.That((saga.Zone, game.State.GetPlayer(0).Life, game.State.IsGameOver), Is.EqualTo((ZoneType.Battlefield, 42, false)));
        }

        // ---------------------------------------------------------------- Mystic Reflection

        private static CardDefinition Angel => MockDecks.Creature("Angel", "{3}{W}{W}", "Angel", 4, 4, "Flying\nWhen ~ enters, you gain 3 life.");
        private static CardDefinition Muster => MockDecks.Card("Muster", "{0}", "Sorcery", "Create two 1/1 white Soldier creature tokens.");

        [Test]
        public void MysticReflectionIsAboutAllThatEntersTogetherAndNothingLater()
        {
            var game = Start(2);
            var angel = game.Put(1, Angel);
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(angel));
            // Neither a land nor an artifact is what it waits for.
            game.Resolve(0, Rock, "CC");
            var forest = game.Put(0, Land("Grove"), ZoneType.Hand);
            game.Submit(new PlayLand(0, forest.InstanceId));
            Assert.That((game.Named(0, "Rock").Count, game.Named(0, "Grove").Count), Is.EqualTo((1, 1)));

            game.Resolve(0, Muster, "");
            Finish(game);
            var angels = game.Named(0, "Angel");
            Assert.That(angels.Select(a => (a.IsToken, a.Power, a.HasKeyword(Keyword.Flying))), Is.EqualTo(new[] { (true, 4, true), (true, 4, true) }));
            Assert.That(game.State.GetPlayer(0).Life, Is.EqualTo(46), "both have triggered");
            game.Resolve(0, Muster, "");
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(2));
        }

        [Test]
        public void MysticReflectionOnlyLastsForTheTurn()
        {
            var game = Start(2);
            var angel = game.Put(1, Angel);
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(angel));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, TestGame.Bear, "GC");
            Assert.That(game.Named(1, "Bear").Count, Is.EqualTo(1));
        }

        [Test]
        public void MysticReflectionRemembersACreatureThatHasLeft()
        {
            // "Use the copiable values of the target creature as it last existed on the battlefield."
            var game = Start(2);
            var mimic = game.Put(1, MockDecks.Creature("Mimic", "{0}", "Shapeshifter", 0, 5, "{0}: ~ becomes a copy of target creature."));
            var angel = game.Put(1, Angel);
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(mimic));
            game.Pass();
            game.Use(1, mimic, "copy", On(angel));
            game.ResolveStack();
            game.Resolve(0, Murder, "B", On(mimic));
            Assert.That((mimic.Zone, mimic.Name), Is.EqualTo((ZoneType.Graveyard, "Mimic")));
            // A planeswalker counts, too. As a creature it has no loyalty.
            game.Resolve(0, MockDecks.Card("Walker", "{2}", "Legendary Planeswalker — Bear", "+1: You gain 1 life.\n−2: Draw a card."), "CC");
            Finish(game);
            var copy = game.State.GetPlayer(0).Battlefield.Single();
            Assert.That((copy.Name, copy.IsPlaneswalker, copy.GetCounters(CounterType.Loyalty), copy.Toughness), Is.EqualTo(("Angel", false, 0, 4)));
        }

        [Test]
        public void MysticReflectionTakesAwayWhatTheCardItselfSaysAboutEntering()
        {
            var game = Start(2);
            var angel = game.Put(1, Angel);
            var mimic = game.Put(1, Real("Metallic Mimic"));
            game.Put(1, MockDecks.Card("Slow Air", "{0}", "Enchantment", "Creatures your opponents control enter tapped."));
            // A Clone has no choice any more.
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(angel));
            game.Resolve(0, Real("Clone"), "UCCC");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Named(0, "Angel").Select(a => a.IsTapped), Is.EqualTo(new[] { true }), "what others say still counts");
            Finish(game);

            // Neither do its own counters come. What the original says is asked instead.
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(mimic));
            game.Resolve(0, MockDecks.Creature("Hydra", "{0}", "Hydra", 0, 0, "~ enters with three +1/+1 counters on it."), "");
            game.Say("Hydra");
            var copy = game.Named(0, "Metallic Mimic").Single();
            Assert.That((copy.ChosenType, Counters(copy), copy.Power), Is.EqualTo(("Hydra", 0, 2)));
        }

        [Test]
        public void WhoeverGetsTheCreatureChoosesBetweenTwoMysticReflections()
        {
            var game = Start(2);
            var (angel, bear) = (game.Put(1, Angel), game.Put(1, TestGame.Bear));
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(angel));
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(bear));
            game.Pass();
            game.Cast(1, MockDecks.Creature("Hawk", "{0}", "Bird", 1, 1, "Flash"), "");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Copy Bear");
            Finish(game);
            Assert.That(game.Named(1, "Bear").Count, Is.EqualTo(2));
            // Both have been used for it.
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.Resolve(0, Creature("Elk", "{0}", 3, 3, "Elk"), "");
            Assert.That(game.Named(0, "Elk").Count, Is.EqualTo(1));
        }

        [Test]
        public void MysticReflectionAndCreaturesOfSeveralPlayers()
        {
            // "Each player may put an artifact, creature, enchantment, or land card from their hand onto the battlefield": all of them enter together.
            var game = Start(2);
            var angel = game.Put(1, Angel);
            var (elk, ox) = (game.Put(0, Creature("Elk", "{5}", 3, 3, "Elk"), ZoneType.Hand), game.Put(1, Creature("Ox", "{5}", 2, 4, "Ox"), ZoneType.Hand));
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(angel));
            game.Cast(0, Real("Show and Tell"), "UCC");
            Answer(game, "Elk", "Ox");
            Assert.That((elk.Name, ox.Name), Is.EqualTo(("Angel", "Angel")));

            // Who controls it is decided before what it is a copy of (616.1b).
            game = Start(3);
            angel = game.Put(1, Angel);
            game.Resolve(0, Real("Mystic Reflection"), "UC", On(angel));
            game.Cast(0, Real("Xantcha, Sleeper Agent"), "BRC");
            Answer(game, "P2");
            Assert.That(game.Named(2, "Angel").Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Senu, Keen-Eyed Protector

        private static CardDefinition Walker(string name = "Walker") => MockDecks.Card(name, "{2}", "Legendary Planeswalker — Bear", "+1: You gain 1 life.");

        [Test]
        public void SenuJoinsALegendThatIsNotBlocked()
        {
            var game = Start(3);
            var senu = game.Put(0, Real("Senu, Keen-Eyed Protector"));
            var (hero, queen) = (game.Put(0, Legend("Hero")), game.Put(0, Legend("Queen")));
            game.Put(0, MockDecks.Card("Cheer", "{0}", "Enchantment", "Whenever a creature you control attacks, you gain 1 life."));
            var (bear, walker) = (game.Put(1, TestGame.Bear), game.Put(2, Walker()));
            Add(game, walker, CounterType.Loyalty, 6);
            game.Use(0, senu, "scry");
            Finish(game);
            Assert.That((senu.Zone, game.State.GetPlayer(0).Life), Is.EqualTo((ZoneType.Exile, 42)));

            game.Attack((hero, At(1)), (queen, At(1)));
            Finish(game);
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, hero.InstanceId)));
            // "You choose which player, planeswalker, or battle Senu is attacking. It doesn't have to be the same one."
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "one of the two is blocked");
            Answer(game, "Walker");
            var attack = game.State.Combat.Attackers.Single(a => a.CardId == senu.InstanceId);
            Assert.That((senu.Zone, senu.IsTapped, attack.DefendingPlayerId, attack.IsBlocked), Is.EqualTo((ZoneType.Battlefield, false, 2, false)));
            Assert.That(game.State.GetPlayer(0).Life, Is.EqualTo(44), "it was never declared as an attacker");
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            Assert.That(walker.GetCounters(CounterType.Loyalty), Is.EqualTo(4));
        }

        [Test]
        public void SenuHasToBeExiledWhenTheBlocksAreMade()
        {
            var game = Start(2);
            var senu = game.Put(0, Real("Senu, Keen-Eyed Protector"));
            var (hero, bear) = (game.Put(0, Legend("Hero")), game.Put(0, TestGame.Bear));
            game.Fight(hero, At(1));
            game.Use(0, senu, "scry");
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(senu.Zone, Is.EqualTo(ZoneType.Exile));
            // Only legendary creatures count.
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(senu.Zone, Is.EqualTo(ZoneType.Exile));

            // It triggers for each of several, and comes only once.
            var queen = game.Put(0, Legend("Queen"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((hero, At(1)), (queen, At(1)));
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.DeclareBlockers));
            Finish(game);
            Assert.That((senu.Zone, game.State.Combat.Attackers.Count), Is.EqualTo((ZoneType.Battlefield, 3)));
        }

        // ---------------------------------------------------------------- The Deck of Many Things

        /// <summary>Uses The Deck of Many Things with this many cards in the player's hand, and rolls this number.</summary>
        private static void DrawFromDeck(TestGame game, CardInstance deck, int cardsInHand, int number, params string[] answers)
        {
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            for (var i = 0; i < cardsInHand; i++) game.Put(0, TestGame.Forest, ZoneType.Hand);
            Effects(game).SetTapped(deck.InstanceId, false);
            game.GiveMana(0, "CC");
            game.Use(0, deck, "Roll a d20");
            game.LoadDice(20, number);
            Answer(game, answers);
        }

        [Test]
        public void TheDeckOfManyThingsSubtractsTheHand()
        {
            var game = Start(2);
            var deck = game.Put(0, Real("The Deck of Many Things"));
            var player = game.Player(0);
            // The table is about the result after everything that is added or subtracted, and not about what the die shows.
            DrawFromDeck(game, deck, 3, 3);
            Assert.That((player.Hand.Count, player.Graveyard.Count), Is.EqualTo((0, 3)), "a result of 0");
            DrawFromDeck(game, deck, 5, 2);
            Assert.That((player.Hand.Count, player.Graveyard.Count), Is.EqualTo((0, 8)), "less than 0");
            DrawFromDeck(game, deck, 4, 5);
            Assert.That((player.Hand.Count, player.Graveyard.Count), Is.EqualTo((5, 7)), "1 brings a card back");
            DrawFromDeck(game, deck, 1, 10);
            Assert.That((player.Hand.Count, player.Graveyard.Count), Is.EqualTo((2, 6)), "9 as well");
            DrawFromDeck(game, deck, 1, 11);
            Assert.That((player.Hand.Count, player.Graveyard.Count), Is.EqualTo((3, 6)), "10 draws two cards");
            DrawFromDeck(game, deck, 1, 20);
            Assert.That((player.Hand.Count, player.Graveyard.Count), Is.EqualTo((3, 6)), "so do 19");
        }

        [Test]
        public void TheOwnerOfACreatureFromTheDeckLosesWhenItDies()
        {
            var game = Start(3);
            var deck = game.Put(0, Real("The Deck of Many Things"));
            var (ox, elk) = (game.Put(1, Creature("Ox", "{4}", 3, 3, "Ox"), ZoneType.Graveyard), game.Put(2, Creature("Elk", "{4}", 3, 3, "Elk"), ZoneType.Graveyard));
            DrawFromDeck(game, deck, 0, 20, "Ox");
            Assert.That((ox.Zone, ox.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            // It has to die. And it is about this creature, not about one that the card becomes later.
            game.Resolve(0, Unsummon, "U", On(ox));
            game.Engine.MoveCard(ox, ZoneType.Battlefield);
            game.Resolve(0, Murder, "B", On(ox));
            Finish(game);
            Assert.That((ox.Zone, game.Player(1).HasLost), Is.EqualTo((ZoneType.Graveyard, false)));

            // It waits for as long as it takes, whoever has the creature by then and even without the Deck.
            DrawFromDeck(game, deck, 0, 20, "Elk");
            Assert.That(elk.ControllerId, Is.EqualTo(0));
            game.Engine.MoveCard(deck, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Theft, "U", On(elk));
            Assert.That(elk.ControllerId, Is.EqualTo(1));
            game.Resolve(1, Murder, "B", On(elk));
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.HasLost), Is.EqualTo(new[] { false, false, true }));
        }

        // ---------------------------------------------------------------- Sokrates, Athenian Teacher

        private static int[] Hands(TestGame game) => game.State.Players.Select(p => p.Hand.Count).ToArray();
        private static int[] Lives(TestGame game) => game.State.Players.Select(p => p.Life).ToArray();

        /// <summary>Sokrates talks to a creature, as often as the test wants.</summary>
        private static void Ask(TestGame game, CardInstance sokrates, CardInstance creature)
        {
            Effects(game).SetTapped(sokrates.InstanceId, false);
            game.Use(0, sokrates, "target creature gains", On(creature));
            Finish(game);
        }

        [Test]
        public void SokratesTurnsDamageIntoCards()
        {
            var game = Start(3);
            var sokrates = game.Put(0, Real("Sokrates, Athenian Teacher"));
            var (ox, elk) = (game.Put(0, Creature("Ox", "{4}", 5, 5, "Ox")), game.Put(1, Creature("Elk", "{4}", 6, 6, "Elk")));
            Assert.That(sokrates.HasKeyword(Keyword.Hexproof), Is.True);
            Ask(game, sokrates, ox);
            Assert.That(sokrates.HasKeyword(Keyword.Hexproof), Is.False, "only as long as it's untapped");
            game.Fight(ox, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            Assert.That(Hands(game), Is.EqualTo(new[] { 2, 2, 0 }), "half of 5, rounded down");
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 40, 40 }));

            // It is about the creature's controller and the player who would be damaged, whoever has Sokrates.
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            var before = Hands(game);
            game.Attack((elk, At(2)));
            game.Pass();
            game.Pass();
            Ask(game, sokrates, elk);
            game.AdvanceTo(TurnStep.EndOfCombat, 1);
            Assert.That(Hands(game).Select((n, i) => n - before[i]), Is.EqualTo(new[] { 0, 3, 3 }));
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 40, 40 }));

            // Only until end of turn.
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Fight(ox, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 35, 40 }));
        }

        [Test]
        public void SokratesOnlyPreventsDamageToPlayers()
        {
            var game = Start(2);
            var sokrates = game.Put(0, Real("Sokrates, Athenian Teacher"));
            var boar = game.Put(0, MockDecks.Creature("Boar", "{4}", "Boar", 5, 5, "Trample"));
            var bear = game.Put(1, TestGame.Bear);
            // Twice does not mean more: when all damage is prevented, none is left for the second time.
            Ask(game, sokrates, boar);
            Ask(game, sokrates, boar);
            game.Fight(boar, At(1), bear);
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
            Assert.That(Hands(game), Is.EqualTo(new[] { 1, 1 }), "half of the 3 that tramples over");
        }

        [Test]
        public void SokratesAndDamageThatCannotBePrevented()
        {
            var game = Start(2);
            var sokrates = game.Put(0, Real("Sokrates, Athenian Teacher"));
            var beast = game.Put(0, Real("Questing Beast"));
            Ask(game, sokrates, beast);
            game.Fight(beast, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            // The ruling: the players will still draw half that many cards.
            Assert.That((game.Player(1).Life, Hands(game)[0], Hands(game)[1]), Is.EqualTo((36, 2, 2)));

            // Here each of two such abilities does its part, because the damage is still there after the first one (615.12).
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var before = Hands(game);
            Ask(game, sokrates, beast);
            Ask(game, sokrates, beast);
            game.Fight(beast, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            Assert.That(Hands(game).Select((n, i) => n - before[i]), Is.EqualTo(new[] { 4, 4 }));
            Assert.That(game.Player(1).Life, Is.EqualTo(32));
        }

        // ---------------------------------------------------------------- An opponent chooses what you get

        [Test]
        public void BurningRuneDemonLetsAnOpponentChoose()
        {
            var game = Start(3);
            game.PutOnTop(0, Real("Burning-Rune Demon"));
            var (bolt, murder) = (game.PutOnTop(0, Bolt), game.PutOnTop(0, Murder));
            // "While in your library, a double-faced card has only the name of its front face."
            game.PutOnTop(0, Faces("Zenos yae Galvus"));
            game.PutOnTop(0, Faces("Zenos yae Galvus"));
            game.Resolve(0, Real("Burning-Rune Demon"), "BBCCCC");
            game.ResolveStack();
            game.Say("Yes");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Find nothing", "Find Zenos yae Galvus", "Find Murder", "Find Bolt", "Find Forest" }));
            game.Say("Murder");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Find Zenos yae Galvus", "Find Bolt", "Find Forest" }), "exactly two, with different names");
            game.Say("Bolt", "P2");
            game.Choose(ChoiceType.Card, "Bolt", 2);
            Assert.That((bolt.Zone, murder.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void BurningRuneDemonDoesNotHaveToSearch()
        {
            var game = Start(2);
            for (var i = 0; i < 4; i++) game.PutOnTop(0, i % 2 == 0 ? Bolt : Murder);
            var before = game.Player(0).Library.ToList();
            game.Resolve(0, Real("Burning-Rune Demon"), "BBCCCC");
            game.ResolveStack("No");
            // "If you choose not to search your library, no cards are revealed or put anywhere else, and you don't shuffle."
            Assert.That(game.Player(0).Library, Is.EqualTo(before));

            // With only one name there are no two cards to find, but the library is shuffled.
            foreach (var card in before.Where(c => c.Name != "Bolt" && c.Name != "Burning-Rune Demon")) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Resolve(0, Real("Burning-Rune Demon"), "BBCCCC");
            game.ResolveStack("Yes");
            Assert.That((game.State.PendingChoice, game.Player(0).Library.Count, game.Player(0).Hand.Count), Is.EqualTo(((PendingChoice)null, 2, 0)));
        }

        [Test]
        public void IntuitionHasToFindThreeCards()
        {
            var game = Start(3);
            var (bolt, murder, healing) = (game.PutOnTop(0, Bolt), game.PutOnTop(0, Murder), game.PutOnTop(0, Healing));
            game.Resolve(0, Real("Intuition"), "UCC", At(2));
            // Who searches only for a number of cards has to find them (701.23d).
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Find Healing", "Find Murder", "Find Bolt", "Find Forest" }));
            game.Say("Bolt", "Murder");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Find Healing", "Find Forest" }));
            game.Say("Healing");
            game.Choose(ChoiceType.Card, "Murder", 2);
            Assert.That((bolt.Zone, murder.Zone, healing.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, ZoneType.Graveyard)));

            // As many as there are.
            foreach (var card in game.Player(0).Library.Skip(2).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var last = game.Player(0).Library.ToList();
            game.Resolve(0, Real("Intuition"), "UCC", At(1));
            Answer(game, "Find", "Forest");
            Assert.That(last.Select(c => c.Zone), Is.EquivalentTo(new[] { ZoneType.Hand, ZoneType.Graveyard }));
        }

        // ---------------------------------------------------------------- Mechtitan Core

        private static CardDefinition Robot(string name) => MockDecks.Card(name, "{2}", "Artifact Creature — Robot", "", 2, 2);
        private static CardDefinition Truck => MockDecks.Card("Truck", "{2}", "Artifact — Vehicle", "Crew 3", 4, 4);

        [Test]
        public void MechtitanIsBuiltAndFallsApart()
        {
            var game = Start(2);
            var core = game.Put(0, Real("Mechtitan Core"));
            var (one, truck, two) = (game.Put(0, Robot("One")), game.Put(0, Truck), game.Put(1, Robot("Two")));
            game.Put(0, Rock);
            game.Put(0, TestGame.Bear);
            game.Resolve(0, Theft, "U", On(two));
            game.GiveMana(0, "CCCCC");
            Assert.That(CanUse(game, 0, core, "Create Mechtitan"), Is.False, "an artifact is not enough, and neither is a creature");
            game.Resolve(0, Mirror, "U", On(one));
            Assert.That(FindAll(game, 0, "One").Count, Is.EqualTo(2));

            game.Use(0, core, "Create Mechtitan");
            Finish(game);
            var titan = FindAll(game, 0, "Mechtitan").Single();
            Assert.That((titan.Power, titan.Toughness, titan.Effective.Colors.Count, titan.Effective.HasType("Legendary"), titan.Effective.HasType("Artifact"), titan.Effective.HasType("Construct")), Is.EqualTo((10, 10, 5, true, true, true)));
            Assert.That(new[] { Keyword.Flying, Keyword.Vigilance, Keyword.Trample, Keyword.Lifelink, Keyword.Haste }.All(titan.HasKeyword), Is.True);
            Assert.That(new[] { core, one, truck, two }.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            Assert.That(FindAll(game, 0, "One"), Is.Empty);

            // It is the same whoever has the token by then. The cards come back tapped to their owners, except the Core.
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Theft, "U", On(titan));
            game.Resolve(1, Unsummon, "U", On(titan));
            Finish(game);
            Assert.That(new[] { one, truck, two }.Select(c => (c.Zone, c.ControllerId, c.IsTapped)), Is.EqualTo(new[] { (ZoneType.Battlefield, 0, true), (ZoneType.Battlefield, 0, true), (ZoneType.Battlefield, 1, true) }));
            Assert.That((core.Zone, FindAll(game, 0, "One").Count), Is.EqualTo((ZoneType.Exile, 1)), "a token does not come back");
        }

        [Test]
        public void TwoMechtitansFromOneCore()
        {
            var game = Start(2);
            var core = game.Put(0, Real("Mechtitan Core"));
            game.Put(0, Real("Rings of Brighthearth"));
            var robots = Put(game, 0, 4, i => Robot("Robot " + i));
            game.GiveMana(0, "CCCCCCC");
            game.Use(0, core, "Create Mechtitan");
            // Only one of the two can stay. When the other one leaves, the cards of the one activation come back.
            Answer(game, "Exile Robot", "Pay", "Mechtitan");
            Assert.That(FindAll(game, 0, "Mechtitan").Count, Is.EqualTo(1));
            Assert.That(robots.Select(c => (c.Zone, c.IsTapped)), Is.All.EqualTo((ZoneType.Battlefield, true)));

            // The second time there is nothing left to return: these are other objects by now.
            game.Resolve(0, Path, "W", On(robots[0]));
            game.Resolve(0, Path, "W", On(FindAll(game, 0, "Mechtitan").Single()));
            Finish(game);
            Assert.That((robots[0].Zone, core.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
        }

        // ---------------------------------------------------------------- Faerie Artisans

        [Test]
        public void FaerieArtisansKeepOnlyTheNewestToken()
        {
            var game = Start(3);
            game.Put(0, Real("Faerie Artisans"));
            // Your own creatures and tokens do not count.
            game.Resolve(0, Creature("Ox", "{4}", 3, 3, "Ox"), "CCCC");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Muster, "");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.Zero);

            game.Resolve(1, TestGame.Bear, "GG");
            Finish(game);
            var bear = FindAll(game, 0, "Bear").Single();
            Assert.That((bear.IsToken, bear.Power, bear.Effective.HasType("Artifact"), bear.Effective.HasType("Creature")), Is.EqualTo((true, 2, true, true)));
            // What the token says about entering works as well. The older token is exiled after the new one is there.
            game.Resolve(1, Angel, "WWCCC");
            Finish(game);
            Assert.That(Lives(game), Is.EqualTo(new[] { 43, 43, 40 }));
            Assert.That(FindAll(game, 0, "Bear"), Is.Empty);
            var angel = FindAll(game, 0, "Angel").Single();

            // "The token is an artifact in addition to its other types. This is a copiable value".
            game.Resolve(1, Mirror, "U", On(angel));
            Finish(game);
            Assert.That(FindAll(game, 1, "Angel").Select(c => (c.IsToken, c.Effective.HasType("Artifact"))), Is.EquivalentTo(new[] { (false, false), (true, true) }));

            // It is still the token of the Artisans when somebody else has it.
            game.Resolve(1, Theft, "U", On(angel));
            Assert.That(angel.ControllerId, Is.EqualTo(1));
            game.Resolve(1, TestGame.Bear, "GG");
            Finish(game);
            Assert.That((FindAll(game, 0, "Bear").Count, FindAll(game, 1, "Angel").Count), Is.EqualTo((1, 2)));
        }

        [Test]
        public void EachFaerieArtisansHasItsOwnTokens()
        {
            var game = Start(2);
            var first = game.Put(0, Real("Faerie Artisans"));
            game.Put(0, Real("Faerie Artisans"));
            int Count(string name) => FindAll(game, 0, name).Count;
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Angel, "WWCCC");
            Finish(game);
            Assert.That(Count("Angel"), Is.EqualTo(2));
            // After it has left, it is another one.
            game.Resolve(1, Blink, "W", On(first));
            game.Resolve(1, TestGame.Bear, "GG");
            Finish(game);
            Assert.That((Count("Angel"), Count("Bear")), Is.EqualTo((1, 2)));

            // One that dies before its ability resolves still does all of it.
            game.Resolve(1, Creature("Ox", "{4}", 3, 3, "Ox"), "CCCC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.Resolve(1, Murder, "B", On(first));
            Finish(game);
            Assert.That((Count("Angel"), Count("Bear"), Count("Ox")), Is.EqualTo((1, 0, 2)));
        }

        [Test]
        public void WhatFaerieArtisansCopy()
        {
            var game = Start(2);
            game.Put(0, Real("Faerie Artisans"));
            var angel = game.Put(1, Angel);
            var hydra = game.Put(1, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "Hydra enters with X +1/+1 counters on it.\nWhen Hydra dies, you gain 1 life.", 0, 0), ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "GCCC");
            game.Submit(new CastSpell(1, hydra.InstanceId, x: 3));
            Finish(game);
            // "If the copied permanent has {X} in its mana cost, X is considered to be 0."
            Assert.That((Counters(hydra), FindAll(game, 0, "Hydra").Count, game.Player(0).Life), Is.EqualTo((3, 0, 41)));

            // The token enters as whatever the creature copied, without asking anybody.
            game.Resolve(1, Real("Clone"), "UCCC");
            game.Say("Angel");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That((FindAll(game, 0, "Angel").Count, FindAll(game, 1, "Angel").Count, game.Player(0).Life), Is.EqualTo((1, 2, 44)));

            // "A token creature that's a copy of a player's commander isn't a commander." And it does not matter whether that is still there.
            var hero = game.Put(1, Legend("Hero"), ZoneType.Command, isCommander: true);
            game.GiveMana(1, "R");
            game.Submit(new CastSpell(1, hero.InstanceId));
            game.PassAround();
            game.Resolve(1, Unsummon, "U", On(hero));
            Finish(game);
            var token = FindAll(game, 0, "Hero").Single();
            Assert.That((token.IsCommander, token.Effective.HasType("Legendary"), angel.Zone), Is.EqualTo((false, true, ZoneType.Battlefield)));
            Assert.That(FindAll(game, 0, "Angel"), Is.Empty);
        }
    }
}

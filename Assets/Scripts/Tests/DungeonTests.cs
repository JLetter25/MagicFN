using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Dungeons and the initiative with real cards. What should happen follows rules 309, 701.49 and 727.
    /// </summary>
    public sealed class DungeonTests
    {
        private const string Mine = "Lost Mine of Phandelver";
        private const string Mage = "Dungeon of the Mad Mage";
        private const string Tomb = "Tomb of Annihilation";

        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Venture => MockDecks.Card("Map", "{0}", "Enchantment", "{0}: Venture into the dungeon.");
        private static CardDefinition Initiative => MockDecks.Card("Take It", "{0}", "Sorcery", "You take the initiative.");
        private static string RoomOf(TestGame game, int player = 0) => Dungeons.FindRoom(game.Player(player))?.Name;

        private static void Go(TestGame game, CardInstance map, params string[] answers)
        {
            game.Use(0, map, "Venture");
            game.ResolveStack(answers);
        }

        [Test]
        public void EveryRoomOfEveryDungeonIsUnderstood()
        {
            var missing = new List<string>();
            foreach (var name in Dungeons.Names)
            {
                foreach (var room in Dungeons.GetRooms(name))
                {
                    var text = "When this creature enters, " + char.ToLowerInvariant(room.Text[0]) + room.Text.Substring(1);
                    var card = new TestGame().Put(0, MockDecks.Card("Room", "{1}", "Creature — Wall", text), ZoneType.Hand);
                    missing.AddRange(card.Face.Behavior.UnimplementedLines);
                }
            }
            Assert.That(string.Join("\n", missing), Is.Empty);
        }

        [Test]
        public void YouChooseADungeonAndThenThePath()
        {
            var game = new TestGame().Main();
            var map = game.Put(0, Venture);
            Go(game, map, Mine, "Leave it on top");
            Assert.That(RoomOf(game), Is.EqualTo("Cave Entrance"));
            Go(game, map, "Goblin Lair");
            Assert.That(RoomOf(game), Is.EqualTo("Goblin Lair"));
            Assert.That(game.Named(0, "Goblin").Count, Is.EqualTo(1));
            Go(game, map, "Dark Pool");
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((41, 39, 39)));
        }

        /// <summary>Walks through a whole dungeon from its first room. The answers are the choices on the way.</summary>
        private static TestGame Walk(string dungeon, int rooms, params string[] answers)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 20; i++) game.PutOnTop(0, TestGame.Bear);
            var map = game.Put(0, Venture);
            var left = answers.ToList();
            for (var i = 0; i < rooms; i++)
            {
                game.Use(0, map, "Venture");
                Settle(game, left);
            }
            Assert.That(left, Is.Empty, "Never asked");
            return game;
        }

        /// <summary>Resolves everything. Questions get one of the answers if it fits, and otherwise the first one there is.</summary>
        private static void Settle(TestGame game, List<string> left = null)
        {
            while (game.State.Stack.Count > 0 || game.State.PendingChoice != null)
            {
                if (game.State.PendingChoice == null)
                {
                    game.Pass();
                    continue;
                }
                var options = game.Options;
                var answer = left?.FirstOrDefault(a => options.Any(o => o.StartsWith(a, StringComparison.Ordinal)));
                if (answer != null) left.Remove(answer);
                game.Choose(answer == null ? 0 : options.FindIndex(o => o.StartsWith(answer, StringComparison.Ordinal)));
            }
        }

        [Test]
        public void TheLastRoomCompletesTheDungeon()
        {
            var game = Walk(Mine, 4, Mine, "Mine Tunnels", "Fungi Cavern");
            Assert.That(RoomOf(game), Is.Null);
            Assert.That(game.Player(0).CommandZone.Any(Dungeons.IsDungeon), Is.False);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void TheMadMageHasNineRoomsAndSevenOnTheWay()
        {
            var game = Walk(Mage, 7, Mage, "Goblin Bazaar", "Muiral's Graveyard");
            Assert.That(RoomOf(game), Is.Null);
            Assert.That((game.Player(0).Life, game.Named(0, "Treasure").Count, game.Named(0, "Skeleton").Count), Is.EqualTo((41, 1, 2)));
        }

        [Test]
        public void TheTombHurtsEverybodyAndMakesTheAtropal()
        {
            var game = Walk(Tomb, 4, Tomb, "Veils of Fear");
            Assert.That(RoomOf(game), Is.Null);
            var atropal = game.Named(0, "The Atropal").Single();
            Assert.That((atropal.Power, atropal.Toughness, atropal.HasKeyword(Keyword.Deathtouch), atropal.Effective.HasType("Legendary")), Is.EqualTo((4, 4, true, true)));
            Assert.That(game.Player(1).Life, Is.LessThan(40));
        }

        [Test]
        public void TheOublietteTakesACardAndThreePermanents()
        {
            var game = new TestGame().Main();
            game.Put(0, Venture);
            var map = game.Named(0, "Map").Single();
            var bear = game.Put(0, TestGame.Bear);
            var land = game.Put(0, TestGame.Forest);
            var relic = game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, map, "Venture");
            Settle(game, new List<string> { Tomb });
            game.Use(0, map, "Venture");
            game.PassAround();
            game.Choose(ChoiceType.Mode, game.Options.Single(o => o.StartsWith("Oubliette", StringComparison.Ordinal)));
            Settle(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand - 1));
            Assert.That(new[] { bear.Zone, land.Zone, relic.Zone }, Is.All.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TakingTheInitiativeEntersUndercityAtOnce()
        {
            var game = new TestGame().Main();
            game.Cast(0, Initiative, "");
            Settle(game);
            Assert.That((game.State.InitiativeId, RoomOf(game)), Is.EqualTo(((int?)0, "Secret Entrance")));
        }

        [Test]
        public void TakingItAgainGoesOnToTheNextRoom()
        {
            var game = new TestGame().Main();
            game.Cast(0, Initiative, "");
            Settle(game);
            game.Cast(0, Initiative, "");
            game.PassAround();
            game.PassAround();
            Assert.That(game.Options.Select(o => o.Split(':')[0]), Is.EqualTo(new[] { "Forge", "Lost Well" }));
        }

        [Test]
        public void TheInitiativeVenturesInEachUpkeepOfItsPlayer()
        {
            var game = new TestGame().Main();
            game.Cast(0, Initiative, "");
            Settle(game);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.Stack, Is.Empty);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void SeveralCreaturesTakeTheInitiativeOnlyOnce()
        {
            var game = new TestGame().Main();
            game.Cast(0, Initiative, "");
            Settle(game);
            var (one, two) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((one, GameTarget.Player(0)), (two, GameTarget.Player(0)));
            game.AdvanceTo(TurnStep.CombatDamage, 1);
            game.ResolveStack();
            Assert.That((game.State.InitiativeId, RoomOf(game, 1), RoomOf(game)), Is.EqualTo(((int?)1, "Secret Entrance", "Secret Entrance")), "Each stays in their own dungeon");
        }

        [Test]
        public void HamaPasharMakesRoomsWorkTwice()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Hama Pashar, Ruin Seeker"));
            var map = game.Put(0, Venture);
            Go(game, map, Mine, "Leave it on top", "Leave it on top");
            Go(game, map, "Goblin Lair");
            Assert.That(game.Named(0, "Goblin").Count, Is.EqualTo(2));
        }

        [Test]
        public void NadaarHelpsOnlyAfterADungeonIsCompleted()
        {
            var game = Walk(Mine, 3, Mine);
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, Real("Nadaar, Selfless Paladin"));
            Assert.That(bear.Power, Is.EqualTo(2));
            Go(game, game.Named(0, "Map").Single());
            Assert.That(bear.Power, Is.EqualTo(3));
        }

        [Test]
        public void SefrisReturnsACreatureWhenADungeonIsCompleted()
        {
            var game = Walk(Mine, 3, Mine);
            game.Put(0, Real("Sefris of the Hidden Ways"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            Go(game, game.Named(0, "Map").Single());
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheInitiativeMovesOnWhenItsPlayerLeaves()
        {
            var game = new TestGame().Main();
            game.Cast(0, Initiative, "");
            Settle(game);
            game.Submit(new Concede(0));
            Assert.That(game.State.InitiativeId, Is.EqualTo(1));
        }
    }
}

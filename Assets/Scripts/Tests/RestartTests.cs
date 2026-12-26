using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>"Restart the game" (728), which only Karn Liberated says.</summary>
    public sealed class RestartTests
    {
        private static CardDefinition Bear => TestGame.Bear;
        private static CardDefinition Angel => MockDecks.Card("Angel", "{3}{W}", "Creature — Angel", "Flying\nWhen this creature enters, you gain 2 life.", 5, 5);
        private static CardDefinition Halo => MockDecks.Card("Halo", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.");
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Chief(string name) => MockDecks.Card(name, "{2}{G}", "Legendary Creature — Bear", "", 3, 3);

        /// <summary>A game in which Karn has exiled these cards, and has enough loyalty for the last ability.</summary>
        private static (TestGame Game, CardInstance Karn) StartWithKarn(int players)
        {
            var game = new TestGame(players).Main();
            var karn = game.Put(0, RealCards.Real("Karn Liberated"));
            ((IGameEffects)game.Engine).AddCounters(karn.InstanceId, CounterType.Loyalty, 30);
            return (game, karn);
        }

        private static void Exile(TestGame game, CardInstance karn, CardInstance target)
        {
            game.Use(0, karn, "Exile target permanent", TestGame.On(target));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Say("Leave");
            Assert.That(target.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
        }

        private static void Restart(TestGame game, CardInstance karn)
        {
            game.Use(0, karn, "Restart the game");
            game.ResolveStack();
        }

        private static void KeepAll(TestGame game)
        {
            while (game.State.PendingChoice?.Type == ChoiceType.Mulligan) game.Say("Keep");
        }

        [Test]
        public void KarnRestartsTheGameWithWhatHeHasExiled()
        {
            var (game, karn) = StartWithKarn(3);
            var (angel, halo) = (game.Put(1, Angel), game.Put(1, Halo));
            var bear = game.Put(2, Bear);
            halo.AttachedToId = bear.InstanceId;
            Exile(game, karn, angel);
            Exile(game, karn, halo);
            var land = game.Put(1, MockDecks.BasicLand('W'), ZoneType.Hand);
            game.Use(0, karn, "Target player exiles", GameTarget.Player(1));
            game.ResolveStack();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == land.InstanceId));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var counts = game.State.Players.Select(p => game.State.Cards.Count(c => c.OwnerId == p.PlayerId && !c.HasLeftGame && !c.IsToken)).ToList();
            ((IGameEffects)game.Engine).ChangeLife(1, -15);

            // His last loyalty is enough, and he is in the graveyard when the ability resolves.
            ((IGameEffects)game.Engine).AddCounters(karn.InstanceId, CounterType.Loyalty, 14 - karn.Loyalty);
            Restart(game, karn);
            Assert.That((game.State.TurnNumber, game.State.Step, game.State.IsGameOver, game.State.StartingPlayerId), Is.EqualTo((0, TurnStep.Setup, false, 0)));
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Mulligan, 0)));
            foreach (var player in game.State.Players) Assert.That((player.Life, player.Hand.Count, player.Graveyard.Count, player.Battlefield.Count), Is.EqualTo((40, 7, 0, 0)), player.Name);
            // The Aura goes back into the library like everything else.
            Assert.That(game.State.Players.Select(p => p.Hand.Count + p.Library.Count + p.Exile.Count), Is.EqualTo(counts));
            Assert.That(game.Player(1).Exile.Select(c => c.Name), Is.EquivalentTo(new[] { "Angel", "Plains" }));
            Assert.That(game.State.Cards.Count(c => !c.HasLeftGame && c.Name == "Karn Liberated" && c.Zone != ZoneType.Battlefield), Is.EqualTo(1));

            KeepAll(game);
            Assert.That((game.State.TurnNumber, game.State.ActivePlayerId, game.State.Step), Is.EqualTo((1, 0, TurnStep.Upkeep)));
            Assert.That(game.Player(0).Battlefield.Select(c => (c.Name, c.OwnerId)), Is.EquivalentTo(new[] { ("Angel", 1), ("Plains", 1) }));
            // Its ability waits until somebody gets priority, which is in the first upkeep.
            Assert.That((game.State.Stack.Count, game.Player(0).Life), Is.EqualTo((1, 40)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));

            // It has been there since before the turn began, so it can attack.
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var returned = game.Named(0, "Angel").Single();
            game.Attack((returned, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void ARestartedGameKnowsNothingOfTheOneBefore()
        {
            var game = new TestGame(3).Main();
            var karn = game.Put(0, RealCards.Real("Karn Liberated"));
            ((IGameEffects)game.Engine).AddCounters(karn.InstanceId, CounterType.Loyalty, 30);
            var (mine, theirs) = (game.Put(0, Chief("Mine"), ZoneType.Command, isCommander: true), game.Put(1, Chief("Theirs"), isCommander: true));
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, mine.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).CommanderTaxByCardId[mine.InstanceId], Is.EqualTo(2));
            game.Resolve(0, MockDecks.Card("Sign", "{G}", "Sorcery", "You get an emblem with \"Creatures you control get +1/+1.\""), "G");
            game.Resolve(0, MockDecks.Card("Call", "{G}", "Sorcery", "Create three 1/1 green Saproling creature tokens."), "G");
            game.Resolve(0, MockDecks.Card("Ban", "{G}", "Sorcery", "Players can't gain life for the rest of the game."), "G");
            game.Player(1).PoisonCounters = 9;
            game.Player(1).AddCommanderDamage(mine.InstanceId, 20);
            Exile(game, karn, theirs);

            Restart(game, karn);
            Assert.That(game.State.Players.Select(p => p.CommandZone.Count(c => c.IsCommander)), Is.EqualTo(new[] { 1, 0, 0 }));
            Assert.That(game.State.Players.All(p => p.CommanderTaxByCardId.Count == 0 && p.CommanderDamageReceivedByCardId.Count == 0 && p.PoisonCounters == 0), Is.True);
            KeepAll(game);
            game.Main();
            var chief = game.Named(0, "Theirs").Single();
            Assert.That((chief.IsCommander, chief.OwnerId, chief.Power), Is.EqualTo((true, 1, 3)));
            Assert.That(game.State.Emblems.Any() || game.State.Battlefield.Any(c => c.IsToken), Is.False);
            var again = game.Player(0).CommandZone.Single();
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, again.InstanceId));
            game.ResolveStack();
            Assert.That((again.Zone, again.Power), Is.EqualTo((ZoneType.Battlefield, 3)));
        }

        [Test]
        public void WhoHasLostStaysOutAndTheRestGoesOn()
        {
            var (game, karn) = StartWithKarn(4);
            game.Submit(new Concede(2));
            var angel = game.Put(1, Angel);
            Exile(game, karn, angel);
            Restart(game, karn);
            KeepAll(game);
            Assert.That((game.Player(2).HasLost, game.Player(2).Hand.Count, game.State.LivingPlayers.Count()), Is.EqualTo((true, 0, 3)));
            for (var turn = 2; turn <= 6; turn++) game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.TurnNumber, Is.EqualTo(6));
            Assert.That(GameChecks.FindProblem(game.State), Is.Null);
            // Its owner leaves with it.
            game.Submit(new Concede(1));
            Assert.That(game.Named(0, "Angel"), Is.Empty);
        }

        [Test]
        public void SpellsOnTheStackAndCardsElsewhereGoIntoTheirLibraries()
        {
            var (game, karn) = StartWithKarn(2);
            var counts = game.State.Players.Select(p => game.State.Cards.Count(c => c.OwnerId == p.PlayerId)).ToList();
            game.Use(0, karn, "Restart the game");
            game.Put(1, MockDecks.Card("Ghost", "{1}", "Creature — Spirit", "", 1, 1), ZoneType.PhasedOut);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Hand.Count + p.Library.Count), Is.EqualTo(new[] { counts[0], counts[1] + 1 }));
            KeepAll(game);
            // With two players, the first one draws no card in the first turn of the new game either.
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((7, 7)));
        }

        [Test]
        public void TheSameActionsStillGiveTheSameGame()
        {
            string Play()
            {
                var (game, karn) = StartWithKarn(2);
                Restart(game, karn);
                KeepAll(game);
                game.AdvanceTo(TurnStep.EndStep, 1);
                return string.Join("\n", game.Engine.Log);
            }
            Assert.That(Play(), Is.EqualTo(Play()));
        }

        /// <summary>
        /// Everything that the state remembers is filled, forgotten and then compared with a game that has not begun. So something new
        /// that is not forgotten is found here.
        /// </summary>
        [Test]
        public void NothingInTheStateIsLeftOut()
        {
            GameState Create() => new GameEngine(1, new[] { new PlayerSeat("A", new CardDefinition[0], new[] { Bear }), new PlayerSeat("B", new CardDefinition[0], new[] { Bear }) }).State;
            var (used, fresh) = (Create(), Create());
            var stays = new[] { "_cards", "Random", "NextId", "Version", "Restarts", "Players", "Rules", "Seed", "Recalculating", "PlayerId", "Name", "Game", "HasLost", "CommanderColorIdentity", "_zones", "ManaPool", "CountLostLife" };
            // These are only worked out again when something has changed, which the version says.
            bool IsRemembered(FieldInfo field) => !field.Name.EndsWith("Version", StringComparison.Ordinal) && !new[] { "_given", "_typeChanges", "_appliedChanges", "_colorChanges" }.Contains(field.Name) && !stays.Contains(NameOf(field));
            foreach (var one in new object[] { used }.Concat(used.Players)) foreach (var field in FieldsOf(one).Where(IsRemembered)) Fill(one, field);
            used.GetPlayer(0).ManaPool.Add(ManaType.G);
            used.Restart();

            var checkedFields = 0;
            foreach (var (one, other) in new[] { ((object)used, (object)fresh) }.Concat(used.Players.Zip(fresh.Players, (a, b) => ((object)a, (object)b))))
            {
                foreach (var field in FieldsOf(one).Where(IsRemembered))
                {
                    var (now, usual) = (field.GetValue(one), field.GetValue(other));
                    // Life totals begin at what the players agreed on.
                    if (now is IEnumerable list && !(now is string)) Assert.That(list.Cast<object>().Count(), Is.EqualTo(0), field.Name);
                    else Assert.That(now, Is.EqualTo(usual), $"{one.GetType().Name}.{NameOf(field)}");
                    checkedFields++;
                }
            }
            Assert.That(checkedFields, Is.GreaterThan(80));
            Assert.That(used.Players.All(p => p.ManaPool.Total == 0 && Enum.GetValues(typeof(ZoneType)).Cast<ZoneType>().Where(z => z != ZoneType.Stack).All(z => p.GetZone(z).Count == 0)), Is.True);
        }

        private static IEnumerable<FieldInfo> FieldsOf(object one) => one.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        /// <summary>"Life" for the field behind the property Life.</summary>
        private static string NameOf(FieldInfo field) => field.Name.StartsWith("<", StringComparison.Ordinal) ? field.Name.Substring(1, field.Name.IndexOf('>') - 1) : field.Name;

        private static void Fill(object one, FieldInfo field)
        {
            var type = Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType;
            object Make(Type wanted) => wanted == typeof(string) ? "x" : wanted == typeof(int) ? 7 : wanted == typeof(bool) ? true : wanted.IsEnum ? Enum.GetValues(wanted).GetValue(1)
                : wanted.IsAbstract || wanted.IsInterface || typeof(Delegate).IsAssignableFrom(wanted) ? null : wanted.IsValueType ? Activator.CreateInstance(wanted) : RuntimeHelpers.GetUninitializedObject(wanted);
            var value = field.GetValue(one);
            if (value is IEnumerable && !(value is string) && type.GetMethod("Add") is MethodInfo add) add.Invoke(value, add.GetParameters().Select(p => Make(p.ParameterType)).ToArray());
            else if (Make(type) is object made) field.SetValue(one, made);
        }
    }
}

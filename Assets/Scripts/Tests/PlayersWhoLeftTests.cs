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
    /// <summary>What goes on without a player who has left the game: who chooses instead (800.4f and 800.4g), votes, and who protects a battle (310.11, 704.5x).</summary>
    public sealed class PlayersWhoLeftTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static void Leave(TestGame game, int player) => game.Submit(new Concede(player));
        private static (ChoiceType, int) Asked(TestGame game) => (game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId);

        private static CardInstance[] PutFive(TestGame game) => Enumerable.Range(1, 5).Reverse().Select(i => game.PutOnTop(0, Named($"Card {i}"))).Reverse().ToArray();

        private static CardDefinition Named(string name) => MockDecks.Creature(name, "{G}", "Elf", 1, 1);

        // ---------------------------------------------------------------- Somebody else chooses (800.4g)

        [Test]
        public void AnotherOpponentGoesOnWithThePiles()
        {
            var game = new TestGame().Main();
            var cards = PutFive(game);
            game.Resolve(0, Real("Fact or Fiction"), "UCCC");
            game.Choose(ChoiceType.Player, "P1", 0);
            game.Choose(ChoiceType.YesOrNo, "first pile", 1);
            Leave(game, 1);

            Assert.That((Asked(game), string.Join(", ", game.Options)), Is.EqualTo(((ChoiceType.Player, 0), "P2, P3")), "The controller of the spell says who does it instead.");
            game.Choose(ChoiceType.Player, "P3", 0);
            Assert.That(game.Engine.Log, Has.Some.EqualTo("P3 chooses instead of P1, who has left the game."));
            game.Choose(ChoiceType.YesOrNo, "first pile", 3);
            foreach (var _ in cards.Skip(2)) game.Choose(ChoiceType.YesOrNo, "second pile", 3);
            game.Choose(ChoiceType.YesOrNo, "Card 1, Card 2", 0);
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard }));
        }

        [Test]
        public void TheLastOpponentIsNotAskedFor()
        {
            var game = new TestGame().Main();
            var cards = PutFive(game);
            Leave(game, 2);
            game.Resolve(0, Real("Fact or Fiction"), "UCCC");
            game.Choose(ChoiceType.Player, "P1", 0);
            Leave(game, 1);
            foreach (var _ in cards) game.Choose(ChoiceType.YesOrNo, "first pile", 3);
            game.Choose(ChoiceType.YesOrNo, "Card 1", 0);
            Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void WhoeverChoosesInsteadCanLeaveAsWell()
        {
            var game = new TestGame().Main();
            var cards = PutFive(game);
            game.Resolve(0, Real("Fact or Fiction"), "UCCC");
            game.Choose(ChoiceType.Player, "P1", 0);
            Leave(game, 1);
            game.Choose(ChoiceType.Player, "P2", 0);
            game.Choose(ChoiceType.YesOrNo, "first pile", 2);
            Leave(game, 2);
            foreach (var _ in cards.Skip(1)) game.Choose(ChoiceType.YesOrNo, "second pile", 3);
            game.Choose(ChoiceType.YesOrNo, "Card 2, Card 3, Card 4, Card 5", 0);
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Hand, ZoneType.Hand, ZoneType.Hand, ZoneType.Hand }));
        }

        [Test]
        public void SomebodyWhoLeavesCanNoLongerBeChosen()
        {
            var game = new TestGame().Main();
            PutFive(game);
            game.Resolve(0, Real("Fact or Fiction"), "UCCC");
            Assert.That(game.Options, Is.EqualTo(new[] { "P1", "P2", "P3" }));
            Leave(game, 2);
            Assert.That((Asked(game), string.Join(", ", game.Options)), Is.EqualTo(((ChoiceType.Player, 0), "P1, P3")));
            Leave(game, 1);
            Assert.That(Asked(game), Is.EqualTo((ChoiceType.YesOrNo, 3)), "Only one is left.");
        }

        [Test]
        public void SomebodyElseChoosesTheCardForTasigur()
        {
            var game = new TestGame().Main();
            var tasigur = game.Put(0, Real("Tasigur, the Golden Fang"));
            var cards = new[] { game.PutOnTop(0, Named("Card 2")), game.PutOnTop(0, Named("Card 1")) };
            game.GiveMana(0, "CCGG");
            game.Use(0, tasigur, "Mill two cards");
            game.ResolveStack();
            game.Choose(ChoiceType.Player, "P2", 0);
            Leave(game, 2);
            game.Choose(ChoiceType.Player, "P1", 0);
            game.Choose(ChoiceType.Card, "Card 1", 1);
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Hand }));
        }

        [Test]
        public void YouSayWhichOpponentChoosesForPlarggAndNassari()
        {
            // Ruling: "In a multiplayer game, you choose an opponent, then that opponent chooses a nonland card exiled this way."
            var game = new TestGame().Main(3);
            for (var player = 0; player < 4; player++) game.PutOnTop(player, Named($"Spell {player}"));
            game.Put(0, Real("Plargg and Nassari"));
            game.AdvanceTo(TurnStep.Upkeep);
            game.ResolveStack();
            game.Choose(ChoiceType.Player, "P2", 0);
            game.Choose(ChoiceType.Card, "Spell 3", 2);
            Assert.That(game.Options, Is.EqualTo(new[] { "Cast Spell 0", "Cast Spell 1", "Cast Spell 2", "Cast nothing" }));
        }

        // ---------------------------------------------------------------- Payments (800.4f)

        [Test]
        public void NobodyPaysForAPlayerWhoHasLeft()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Enchantment("Whenever an opponent casts a spell, draw a card unless that player pays {1}."));
            game.GiveMana(1, "GGC");
            game.Cast(1, Bear, "GG");
            game.ResolveStack();
            Assert.That(Asked(game), Is.EqualTo((ChoiceType.Payment, 1)));
            var before = game.Player(0).Hand.Count;
            Leave(game, 1);
            Assert.That((game.Player(0).Hand.Count, game.State.PendingChoice), Is.EqualTo((before + 1, (PendingChoice)null)));
        }

        // ---------------------------------------------------------------- Votes

        [Test]
        public void AVoteThatWasNotCastDoesNotCount()
        {
            var game = new TestGame().Main();
            var (bear, elf) = (game.Put(1, Bear), game.Put(3, Named("Elf")));
            game.Cast(0, Real("Council's Judgment"), "WWC");
            game.ResolveStack();
            game.Choose(ChoiceType.Card, "Bear", 0);
            game.Choose(ChoiceType.Card, "Elf", 1);
            Assert.That(Asked(game), Is.EqualTo((ChoiceType.Card, 2)));
            Leave(game, 2);
            game.Choose(ChoiceType.Card, "Bear", 3);
            Assert.That((bear.Zone, elf.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            Assert.That(game.Engine.Log.Count(l => l.Contains(" votes for ")), Is.EqualTo(3));
        }

        // ---------------------------------------------------------------- What was not chosen does not count

        [TestCase("Silence", 36)]
        [TestCase("Snitch", 32)]
        public void OnlyThoseWhoAreLeftDecideThePrisonersDilemma(string answer, int life)
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Prisoner's Dilemma"), "RRCCC");
            game.Choose(ChoiceType.YesOrNo, answer, 1);
            Leave(game, 2);
            game.Choose(ChoiceType.YesOrNo, answer, 3);
            Assert.That((game.Player(1).Life, game.Player(3).Life), Is.EqualTo((life, life)));
        }

        [Test]
        public void ATypeThatNobodyChoseSavesNothing()
        {
            var game = new TestGame().Main();
            // The last type in the list, which was the answer before.
            var last = MockDecks.Creature("Last One", "{G}", Subtypes.CreatureTypes.Last(), 2, 2);
            var (elf, other) = (game.Put(1, Named("Elf")), game.Put(3, last));
            game.Resolve(0, Real("Harsh Mercy"), "WCC");
            game.Choose(ChoiceType.CreatureType, "Elf", 0);
            game.Choose(ChoiceType.CreatureType, "Elf", 1);
            Leave(game, 2);
            game.Choose(ChoiceType.CreatureType, "Elf", 3);
            Assert.That((elf.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void TheHighestNumberIsOneThatWasChosen()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Wheel of Misfortune"), "RCC");
            game.Choose(ChoiceType.X, "5", 0);
            game.Choose(ChoiceType.X, "0", 1);
            Leave(game, 2);
            game.Choose(ChoiceType.X, "3", 3);
            Assert.That(game.State.LivingPlayers.Select(p => p.Life), Is.EqualTo(new[] { 35, 40, 40 }));
        }

        [Test]
        public void NobodyDrawsForAVillainousChoiceThatWasNotMade()
        {
            var game = new TestGame().Main();
            var davros = game.Put(0, Real("Davros, Dalek Creator"));
            game.Resolve(0, Sorcery("Each opponent loses 3 life."), "G");
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            var hand = game.Player(0).Hand.Count;
            Assert.That(Asked(game), Is.EqualTo((ChoiceType.Mode, 1)));
            game.Choose(ChoiceType.Mode, "You draw a card", 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
            Leave(game, 2);
            Assert.That((game.Player(0).Hand.Count, Asked(game), davros.Zone), Is.EqualTo((hand + 1, (ChoiceType.Mode, 3), ZoneType.Battlefield)));
        }

        [Test]
        public void ACreatureThatNobodyChoseStaysInTheGraveyard()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 6; i++) game.PutOnTop(0, Forest);
            var cards = Enumerable.Range(1, 4).Select(i => game.Put(0, Named($"Card {i}"), ZoneType.Graveyard)).ToArray();
            game.Resolve(0, Real("Rejoin the Fight"), "BBCCCC");
            game.Choose(ChoiceType.Card, "Card 1", 1);
            Leave(game, 2);
            game.Choose(ChoiceType.Card, "Card 2", 3);
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard }));
        }

        [Test]
        public void WhatNobodyTookInThievesAuctionIsStillThere()
        {
            var game = new TestGame().Main();
            var cards = Enumerable.Range(1, 4).Select(i => game.Put(0, Named($"Card {i}"))).ToArray();
            game.Resolve(0, Real("Thieves' Auction"), "RRRCCCC");
            game.Choose(ChoiceType.Card, "Card 1", 0);
            game.Choose(ChoiceType.Card, "Card 2", 1);
            Leave(game, 2);
            game.Choose(ChoiceType.Card, "Card 3", 3);
            Assert.That(cards.Select(c => c.ControllerId), Is.EqualTo(new[] { 0, 1, 3, 0 }), "You take the last one.");
            Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Battles

        private static CardInstance PutSiege(TestGame game, string protector)
        {
            var front = MockDecks.Card("Siege of Tests", "{G}", "Battle — Siege", "When this Siege enters, you gain 2 life.");
            front.Defense = "5";
            var siege = game.Resolve(0, TestCards.TwoFaced("transform", front, MockDecks.Creature("Tested Hero", "", "Hero", 4, 4)), "G");
            game.Choose(ChoiceType.Player, protector, 0);
            game.ResolveStack();
            return siege;
        }

        [Test]
        public void ABattleGetsAnotherProtector()
        {
            var game = new TestGame().Main();
            var siege = PutSiege(game, "P2");
            Leave(game, 2);
            Assert.That((Asked(game), siege.ProtectorId, string.Join(", ", game.Options)), Is.EqualTo(((ChoiceType.Player, 0), (int?)null, "P1, P3")));
            game.Choose(ChoiceType.Player, "P3", 0);
            Assert.That((siege.ProtectorId, siege.Zone, siege.Defense), Is.EqualTo(((int?)3, ZoneType.Battlefield, 5)));
            Leave(game, 3);
            Assert.That((siege.ProtectorId, game.State.PendingChoice), Is.EqualTo(((int?)1, (PendingChoice)null)), "Nobody else can do it.");
        }

        [Test]
        public void AnAttackedBattleStaysWithoutAProtectorUntilTheAttackIsOver()
        {
            var game = new TestGame().Main();
            var siege = PutSiege(game, "P2");
            var (attacker, blocker) = (game.Put(0, Creature(3, 3)), game.Put(1, Bear));
            game.Attack((attacker, On(siege)));
            Leave(game, 2);
            Assert.That((siege.ProtectorId, game.State.PendingChoice), Is.EqualTo(((int?)null, (PendingChoice)null)));
            game.PassAround();
            Assert.That(game.State.Step, Is.Not.EqualTo(TurnStep.DeclareAttackers));
            Assert.That(game.State.Decision, Is.Not.EqualTo(DecisionType.DeclareBlockers), "Nobody protects it, so nobody blocks.");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((siege.Defense, Asked(game), blocker.Zone), Is.EqualTo((2, (ChoiceType.Player, 0), ZoneType.Battlefield)), "The damage is dealt all the same.");
            game.Choose(ChoiceType.Player, "P1", 0);
            Assert.That(siege.ProtectorId, Is.EqualTo(1));
        }

        [Test]
        public void ASiegeCannotBeProtectedByWhoeverControlsIt()
        {
            // 310.11 and 310.12a.
            var game = new TestGame().Main();
            var siege = PutSiege(game, "P2");
            game.Resolve(0, Sorcery("Target opponent gains control of target permanent."), "G", At(2), On(siege));
            Assert.That((siege.ControllerId, Asked(game), string.Join(", ", game.Options)), Is.EqualTo((2, (ChoiceType.Player, 2), "P3, P0, P1")));
            game.Choose(ChoiceType.Player, "P0", 2);
            Assert.That(siege.ProtectorId, Is.EqualTo(0));
        }

        [Test]
        public void ABattleWithoutATypeIsProtectedByItsController()
        {
            // 310.9a.
            var battle = MockDecks.Card("Plain Battle", "{G}", "Battle", "");
            battle.Defense = "4";
            var game = new TestGame().Main();
            var card = game.Resolve(0, battle, "G");
            Assert.That((card.ProtectorId, card.Defense), Is.EqualTo(((int?)0, 4)));
        }

        [Test]
        public void WhoeverLeavesWhileTheyChooseTargetsGetsNoCopy()
        {
            // 800.4b: "If an object would be put onto the battlefield or onto the stack under the control of a player who has left the game, that object remains in its current zone."
            var game = new TestGame(3).Main();
            var (bolt, twincast) = (game.Put(0, TestCards.LightningBolt, ZoneType.Hand), game.Put(1, Real("Twincast"), ZoneType.Hand));
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(2) }));
            game.Pass();
            game.GiveMana(1, "UU");
            game.Submit(new CastSpell(1, twincast.InstanceId, targets: new[] { On(bolt) }));
            for (var i = 0; i < 3; i++) game.Pass();
            Assert.That(Asked(game).Item2, Is.EqualTo(1));
            Leave(game, 1);
            Assert.That(string.Join(", ", game.State.Stack.Select(i => i.Name + " of P" + i.ControllerId)), Is.EqualTo("Lightning Bolt of P0"));
            game.ResolveStack();
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
        }

        [Test]
        public void ANewSiegeWithoutDefenseIsGoneAtOnce()
        {
            // A permanent that becomes a copy of a Siege has no defense counters, and 704.5v comes at the same time as 704.5x.
            var game = new TestGame().Main();
            var siege = PutSiege(game, "P2");
            var artifact = game.Put(0, Permanent("Artifact", "{G}: ~ becomes a copy of target permanent."));
            game.GiveMana(0, "G");
            game.Use(0, artifact, "becomes a copy", On(siege));
            game.ResolveStack();
            Assert.That((artifact.Zone, siege.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, (PendingChoice)null)));
        }
    }
}

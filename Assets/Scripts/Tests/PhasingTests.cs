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
    /// <summary>Phasing (702.26): what phases out and in during each untap step, together with what, and under whose control it comes back.</summary>
    public sealed class PhasingTests
    {
        private const ZoneType Out = ZoneType.PhasedOut;
        private const ZoneType Here = ZoneType.Battlefield;

        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Borrow => Sorcery("Gain control of target creature until end of turn.");
        private static CardDefinition Hide => Instant("Any number of target creatures phase out.");

        /// <summary>Phases permanents out by an instant of the player who has priority.</summary>
        private static void PhaseOut(TestGame game, int player, params CardInstance[] cards)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
            game.Resolve(player, Hide, "G", cards.Select(On).ToArray());
            Assert.That(cards.All(c => c.Zone == Out), Is.True);
        }

        private static string Zones(params CardInstance[] cards) => string.Join(",", cards.Select(c => c.Zone == Out ? "out" : c.Zone == Here ? "here" : c.Zone.ToString()));

        // ---------------------------------------------------------------- The keyword

        [Test]
        public void PhasingHappensInEachUntapStepOfItsController()
        {
            // 702.26a
            var game = new TestGame().Main();
            var djinn = game.Put(0, Real("Breezekeeper"));
            for (var player = 1; player < 4; player++)
            {
                game.AdvanceTo(TurnStep.Upkeep, player);
                Assert.That(djinn.Zone, Is.EqualTo(Here), "Only in the untap steps of its controller.");
            }
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((djinn.Zone, game.Player(0).Battlefield.Contains(djinn)), Is.EqualTo((Out, false)));
            game.AdvanceTo(TurnStep.Upkeep, 3);
            Assert.That(djinn.Zone, Is.EqualTo(Out));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(djinn.Zone, Is.EqualTo(Here));
            game.Attack((djinn, At(1)));
            Assert.That(game.State.Combat.Attackers.Count, Is.EqualTo(1), "It was there all the time as far as summoning sickness is concerned (702.26d).");
        }

        [Test]
        public void NothingPhasesInAnUntapStepThatIsSkipped()
        {
            // 702.26m
            var game = new TestGame(2).Main();
            var (djinn, bear, yosei) = (game.Put(0, Real("Breezekeeper")), game.Put(0, Bear), game.Put(1, Real("Yosei, the Morning Star")));
            PhaseOut(game, 0, bear);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(yosei));
            game.ResolveStack("P0");
            Assert.That(yosei.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Zones(djinn, bear), Is.EqualTo("here,out"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Zones(djinn, bear), Is.EqualTo("out,here"));
        }

        [Test]
        public void SomePhaseOutWhileOthersPhaseIn()
        {
            // 502.1: both happen at the same moment.
            var game = new TestGame().Main();
            var first = game.Put(0, Real("Teferi's Drake"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var (second, plain) = (game.Put(0, Real("Tolarian Drake")), game.Put(0, Bear));
            PhaseOut(game, 0, plain);
            Assert.That(Zones(first, second, plain), Is.EqualTo("out,here,out"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Zones(first, second, plain), Is.EqualTo("here,out,here"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Zones(first, second, plain), Is.EqualTo("out,here,here"));
        }

        [Test]
        public void AnAuraGivesPhasingAndGoesAlong()
        {
            // 702.26g: the Aura phases out indirectly, and comes back together with the creature, in the untap step of the creature's controller.
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var curse = game.Resolve(0, Real("Teferi's Curse"), "UUU", On(bear));
            Assert.That(curse.AttachedToId, Is.EqualTo(bear.InstanceId));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(Zones(bear, curse), Is.EqualTo("out,out"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Zones(bear, curse), Is.EqualTo("out,out"), "Not in the untap step of whoever controls the Aura.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((Zones(bear, curse), curse.AttachedToId, curse.ControllerId), Is.EqualTo(("here,here", (int?)bear.InstanceId, 0)));
        }

        [Test]
        public void TeferisImpDrawsAndDiscards()
        {
            var game = new TestGame().Main();
            var imp = game.Put(0, Real("Teferi's Imp"));
            foreach (var (zone, change) in new[] { (Out, -1), (Here, 1) })
            {
                game.AdvanceTo(TurnStep.Upkeep, 0);
                var hand = game.Player(0).Hand.Count;
                Assert.That((imp.Zone, game.State.Stack.Count), Is.EqualTo((zone, 1)));
                game.PassAround();
                if (game.State.PendingChoice != null) game.Choose(0);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + change));
            }
        }

        [Test]
        public void ShimmeringEfreetSendsSomebodyElseAway()
        {
            var game = new TestGame().Main();
            var efreet = game.Put(0, Real("Shimmering Efreet"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(efreet.Zone, Is.EqualTo(Out));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((efreet.Zone, game.State.Stack.Count), Is.EqualTo((Here, 1)), "With nobody else there it has to be the target itself.");
            game.ResolveStack();
            Assert.That(efreet.Zone, Is.EqualTo(Out));
            var bear = game.Put(2, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Say("Bear");
            game.ResolveStack();
            Assert.That(Zones(efreet, bear), Is.EqualTo("here,out"));
        }

        [Test]
        public void KingOfTheOathbreakersCountsEverySpiritThatPhasesInWithIt()
        {
            var game = new TestGame().Main();
            var king = game.Put(0, Real("King of the Oathbreakers"));
            var ghosts = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Creature("Ghost " + i, "{W}", "Spirit", 1, 1))).ToArray();
            Effects(game).PhaseOut(ghosts.Append(king).Append(game.Put(0, Bear)).Select(c => c.InstanceId).ToList());
            game.AdvanceTo(TurnStep.Upkeep, 0);
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((game.Named(0, "Spirit").Count, game.Named(0, "Spirit").All(t => t.IsTapped)), Is.EqualTo((3, true)));
        }

        [Test]
        public void TaniwhaTakesTheLandsAwayInEveryOtherTurn()
        {
            var game = new TestGame().Main();
            var fish = game.Put(0, Real("Taniwha"));
            var land = game.Put(0, Forest);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(Zones(fish, land), Is.EqualTo("out,here"), "Its ability does not trigger while it is away.");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(Zones(fish, land), Is.EqualTo("here,out"));
            land.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((Zones(fish, land), land.IsTapped), Is.EqualTo(("out,here", false)), "It phases in before permanents untap.");
        }

        [Test]
        public void WarpingWurmGrowsWhenItComesBack()
        {
            var game = new TestGame().Main();
            var wurm = game.Put(0, Real("Warping Wurm"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(wurm.Zone, Is.EqualTo(Here));
            game.Say("beginning of your upkeep"); // It resolves last.
            game.ResolveStack();
            Assert.That((wurm.Zone, wurm.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((Out, 1)), "Nobody has paid, so it is away again.");
        }

        // ---------------------------------------------------------------- What happens in the meantime

        [Test]
        public void DamageGoesAwayWhileItIsPhasedOut()
        {
            // 514.2: "all damage marked on permanents (including phased-out permanents) is removed".
            var game = new TestGame().Main(3);
            var bear = game.Put(0, Bear);
            game.Resolve(3, Instant("~ deals 1 damage to target creature."), "G", On(bear));
            PhaseOut(game, 0, bear);
            Assert.That(bear.DamageMarked, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((bear.Zone, bear.DamageMarked), Is.EqualTo((Here, 0)));
        }

        [Test]
        public void ItComesBackUnderTheControlOfItsOwnerInTheTurnOfWhoeverHadIt()
        {
            // Ruling of Guardian of Faith: "that creature phases in under your control as that opponent's next untap step begins."
            var game = new TestGame().Main(1);
            game.Put(0, MockDecks.Card("Diary", "{1}", "Artifact", "Whenever you lose control of a creature, you lose 1 life."));
            var bear = game.Put(0, Bear);
            game.Resolve(1, Borrow, "G", On(bear));
            PhaseOut(game, 1, bear);
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((Out, 0)), "The effect has ended.");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(bear.Zone, Is.EqualTo(Out), "It phased out under somebody else's control.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((bear.Zone, bear.ControllerId, game.Player(0).Battlefield.Contains(bear)), Is.EqualTo((Here, 0, true)));
        }

        [Test]
        public void WhenThatPlayerHasLeftItComesBackAfterTheirTurnWouldHaveBegun()
        {
            // 702.26n, and "if they leave the game before their next untap step, it phases in as the next untap step begins after their turn would have begun."
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear);
            game.Resolve(1, Borrow, "G", On(bear));
            PhaseOut(game, 1, bear);
            game.Submit(new Concede(1));
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((Out, 0)));
            foreach (var player in new[] { 2, 3, 0 })
            {
                game.AdvanceTo(TurnStep.Upkeep, player);
                Assert.That(bear.Zone, Is.EqualTo(Out), $"In the turn of player {player}.");
            }
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((Here, 0)));
        }

        [Test]
        public void WhatEnteredUnderThePlayerWhoLeavesIsExiledAlsoWhenPhasedOut()
        {
            // 800.4a: nobody else is left to control it.
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(1, Sorcery("Put target creature card from a graveyard onto the battlefield under your control."), "G", On(bear));
            Assert.That(bear.ControllerId, Is.EqualTo(1));
            var own = game.Put(1, Bear);
            PhaseOut(game, 1, bear, own);
            game.Submit(new Concede(1));
            Assert.That((bear.Zone, own.HasLeftGame), Is.EqualTo((ZoneType.Exile, true)));
        }

        [Test]
        public void AControllingAuraGoesAlong()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear);
            var magic = game.Resolve(1, Real("Control Magic"), "UUUU", On(bear));
            PhaseOut(game, 1, bear);
            Assert.That((Zones(bear, magic), bear.ControllerId), Is.EqualTo(("out,out", 1)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((Out, 1)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((Zones(bear, magic), bear.ControllerId, magic.AttachedToId), Is.EqualTo(("here,here", 1, (int?)bear.InstanceId)));
        }

        [Test]
        public void WithoutItsControllerAControllingAuraIsGone()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear);
            var magic = game.Resolve(1, Real("Control Magic"), "UUUU", On(bear));
            PhaseOut(game, 1, bear);
            game.Submit(new Concede(1));
            Assert.That((bear.Zone, bear.ControllerId, magic.HasLeftGame), Is.EqualTo((Out, 0, true)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(bear.Zone, Is.EqualTo(Out));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That((bear.Zone, bear.ControllerId, bear.AttachedToId), Is.EqualTo((Here, 0, (int?)null)));
        }

        [Test]
        public void AsLongAsItRemainsEndsWhenItPhasesOut()
        {
            // 702.26f: such effects can no longer see the permanent that they are about.
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear);
            var sower = game.Resolve(1, Real("Sower of Temptation"), "UUUU");
            game.ResolveStack("Bear");
            Assert.That(bear.ControllerId, Is.EqualTo(1));
            PhaseOut(game, 1, sower);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((Here, 0)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((sower.Zone, bear.ControllerId), Is.EqualTo((Here, 0)), "It does not begin again.");
        }

        [Test]
        public void ItGoesOnWhenOnlyTheOtherCreatureIsAway()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear);
            game.Resolve(1, Real("Sower of Temptation"), "UUUU");
            game.ResolveStack("Bear");
            PhaseOut(game, 1, bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(bear.Zone, Is.EqualTo(Out));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((Here, 1)));
        }

        [Test]
        public void WhatWasExiledUntilItLeavesStaysAway()
        {
            // 702.26d: phasing out is not leaving the battlefield.
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var ring = game.Resolve(0, Real("Oblivion Ring"), "WWW");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Instant("Target permanent phases out."), "G", On(ring));
            Assert.That((ring.Zone, bear.Zone), Is.EqualTo((Out, ZoneType.Exile)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Resolve(0, Instant("Destroy target permanent."), "G", On(ring));
            game.ResolveStack();
            Assert.That((ring.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, Here)));
        }

        // ---------------------------------------------------------------- What is attached

        [Test]
        public void AnAuraThatWasAwayAloneComesBackToTheSameCreature()
        {
            // 702.26i, and nothing becomes attached by it (702.26j).
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, MockDecks.Card("Tailor", "{1}", "Artifact", "Whenever an Aura becomes attached to a creature you control, you gain 1 life."));
            var aura = game.Resolve(0, Aura("Enchant creature\nEnchanted creature gets +2/+2."), "G", On(bear));
            game.ResolveStack();
            var life = game.Player(0).Life;
            game.Resolve(0, Instant("Target permanent phases out."), "G", On(aura));
            Assert.That((Zones(bear, aura), bear.Power), Is.EqualTo(("here,out", 2)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((Zones(bear, aura), bear.Power, game.Player(0).Life), Is.EqualTo(("here,here", 4, life)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ItIsNotAttachedToANewObject(bool isEquipment)
        {
            // 702.26i and 704.5m: the creature has left and come back in the meantime, so it is another one.
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var card = isEquipment ? game.Put(0, Permanent("Artifact — Equipment", "Equipped creature gets +2/+2.\nEquip {1}")) : game.Resolve(0, Aura("Enchant creature\nEnchanted creature gets +2/+2."), "G", On(bear));
            if (isEquipment)
            {
                game.GiveMana(0, "G");
                game.Use(0, card, "Equip", On(bear));
                game.ResolveStack();
            }
            Assert.That(bear.Power, Is.EqualTo(4));
            game.Resolve(0, Instant("Target permanent phases out."), "G", On(card));
            game.Resolve(0, Instant("Exile target creature you control, then return that card to the battlefield under your control."), "G", On(bear));
            game.ResolveStack();
            Assert.That(Zones(bear, card), Is.EqualTo("here,out"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((card.Zone, card.AttachedToId, bear.Power), Is.EqualTo((isEquipment ? Here : ZoneType.Graveyard, (int?)null, 2)));
        }

        [Test]
        public void EquipmentComesBackAloneWhenItsCreatureIsGoneForGood()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(1, Sorcery("Put target creature card from a graveyard onto the battlefield under your control."), "G", On(bear));
            var sword = game.Put(1, Permanent("Artifact — Equipment", "Equipped creature gets +2/+2.\nEquip {1}"));
            game.GiveMana(1, "G");
            game.Use(1, sword, "Equip", On(bear));
            game.ResolveStack();
            PhaseOut(game, 1, bear);
            Assert.That(Zones(bear, sword), Is.EqualTo("out,out"));
            game.Submit(new Concede(0));
            Assert.That((bear.HasLeftGame, sword.Zone), Is.EqualTo((true, Out)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((sword.Zone, sword.AttachedToId), Is.EqualTo((Here, (int?)null)));
        }

        [Test]
        public void ItLeavesCombatAndKeepsItsCounters()
        {
            // 702.26b and 702.26d
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            bear.AddCounters(CounterType.PlusOnePlusOne, 2);
            var token = game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G").Zone == ZoneType.Graveyard ? game.Named(0, "Elf").Single() : null;
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((bear, At(1)), (token, At(1)));
            PhaseOut(game, 0, bear, token);
            Assert.That(game.State.Combat?.Attackers.Count ?? 0, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((Zones(bear, token), bear.GetCounters(CounterType.PlusOnePlusOne), bear.IsTapped, game.Player(1).Life), Is.EqualTo(("here,here", 2, false, 40)));
        }

        [Test]
        public void WhatWasAwayAllTheTimeCanAttackAtOnce()
        {
            // 702.26d: as far as its history is concerned, it never left its controller's control.
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var prison = game.Resolve(0, Real("Oubliette"), "BBB");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(Out));
            bear.SummoningSickness = true;
            game.Main();
            Assert.That(bear.Zone, Is.EqualTo(Out));
            game.Resolve(0, Instant("Destroy target permanent."), "G", On(prison));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.IsTapped, bear.SummoningSickness), Is.EqualTo((Here, true, false)));
        }
    }
}

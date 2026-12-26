using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Conditions and numbers of finished cards that were read next to their texts.
    public sealed partial class QuietPartTests
    {
        // ---------------------------------------------------------------- What a permanent was when it left

        /// <summary>"Less than Narset's power" is about her power when she died, also for whether the target is still a legal one (608.2h).</summary>
        [Test]
        public void NarsetLooksAtHerLastPower()
        {
            var game = new TestGame(2).Main();
            var narset = game.Put(0, Real("Narset, Enlightened Exile"));
            Effects(game).AddCounters(narset.InstanceId, "+1/+1", 1);
            var spell = game.Put(1, Sorcery("You gain 3 life."), ZoneType.Graveyard);
            var large = game.Put(1, Instant("You gain 5 life.", "{2}{G}"), ZoneType.Graveyard);
            game.Attack((narset, At(1)));
            Answer(game, large.Name);
            Kill(game, narset);
            Finish(game, "Cast");
            Assert.That((large.Zone, spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 45)));
        }

        /// <summary>The difference between power and toughness is the one that it had on the battlefield.</summary>
        [Test]
        public void JawsOfDefeatLooksAtTheLastStats()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Jaws of Defeat"));
            game.Put(0, Enchantment("Creatures you control get +2/+0."));
            Play(game, 0, Named("Bear", 2, 2), "G");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Kill(game, game.Named(0, "Bear")[0]);
            Finish(game);
            Assert.That(Lost(game), Is.EqualTo("0 2"));
        }

        /// <summary>Mana Cannons and Crystal count the colors of the spell, also when it has been countered and shows its other face by now.</summary>
        [Test]
        public void TheColorsOfACounteredSpellStillCount()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Mana Cannons"));
            game.Put(0, Real("Crystal, Inhuman Princess"));
            var tibalt = Second(game, 0, Two("Valki, God of Lies"), "BRRRRRR");
            Answer(game, "P1");
            Effects(game).CounterSpell(tibalt.InstanceId);
            Assert.That(tibalt.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game, "P1");
            Assert.That(Lost(game), Is.EqualTo("0 4"));
        }

        /// <summary>The spell is gone, but it is still known what was paid for it, and its mana value with X on the stack.</summary>
        [Test]
        public void AncientCellarspawnRemembersACounteredSpell()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Ancient Cellarspawn"));
            var ghost = Play(game, 0, MockDecks.Creature("Ghost", "{3}{B}", "Horror", 2, 2), "BBB");
            Effects(game).CounterSpell(ghost.InstanceId);
            Finish(game);
            Assert.That((ghost.Zone, Lost(game)), Is.EqualTo((ZoneType.Graveyard, "0 1")));
            var hydra = Play(game, 0, game.Put(0, MockDecks.Creature("Many", "{X}{B}", "Horror", 2, 2), ZoneType.Hand), "BBB", null, 3);
            Effects(game).CounterSpell(hydra.InstanceId);
            Finish(game);
            Assert.That((hydra.Zone, Lost(game)), Is.EqualTo((ZoneType.Graveyard, "0 2")));
        }

        /// <summary>"It resolves even if that spell is countered", and the mana was still spent.</summary>
        [TestCase(3, 0, 0)]
        [TestCase(4, 2, 0)]
        [TestCase(8, 2, 8)]
        public void TellahRemembersACounteredSpell(int cost, int drawn, int lost)
        {
            var game = new TestGame(2).Main();
            var tellah = game.Put(0, Real("Tellah, Great Sage"));
            var cards = Drawn(game, 0, () =>
            {
                var spell = Play(game, 0, Artifact("Machine", cost), new string('R', cost));
                Effects(game).CounterSpell(spell.InstanceId);
                Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
                Finish(game);
            });
            Assert.That((cards, Lost(game), tellah.Zone == ZoneType.Graveyard, Tokens(game, 0, "Hero")), Is.EqualTo((drawn, "0 " + lost, lost > 0, 1)));
        }

        /// <summary>What was spent to cast her is still known when she has died in response.</summary>
        [Test]
        public void TophRemembersTheManaSpent()
        {
            var game = new TestGame(2).Main();
            var land = game.Put(0, Forest);
            var toph = Play(game, 0, Real("Toph, Greatest Earthbender"), "RRRG");
            game.PassAround();
            Answer(game, "Forest");
            Kill(game, toph);
            Finish(game);
            Assert.That((toph.Zone, land.IsCreature, Counters(land)), Is.EqualTo((ZoneType.Graveyard, true, 4)));
        }

        /// <summary>"If it's not in your hand any more, use its power as it last existed in your hand."</summary>
        [Test]
        public void TitansPresenceRemembersTheRevealedCard()
        {
            var game = new TestGame(2).Main();
            var titan = game.Put(0, TestCards.WithStats(MockDecks.Card("Titan", "{0}", "Creature — Eldrazi", "Flash\nThis creature enters with three +1/+1 counters on it."), "3", "3"), ZoneType.Hand);
            var (small, large) = (game.Put(1, Named("Small", 3, 3)), game.Put(1, Named("Large", 4, 4)));
            foreach (var target in new[] { large, small })
            {
                if (titan.Zone != ZoneType.Hand) Effects(game).MoveCards(new[] { titan.InstanceId }, ZoneType.Hand);
                Play(game, 0, Real("Titan's Presence"), "GGG", On(target));
                Answer(game, "Titan");
                Play(game, 0, titan, "");
                game.PassAround();
                Assert.That((titan.Zone, titan.Power), Is.EqualTo((ZoneType.Battlefield, 6)));
                Finish(game);
            }
            Assert.That((large.Zone, small.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
        }

        // ---------------------------------------------------------------- Attacks

        /// <summary>A battle is neither an opponent nor a planeswalker they control.</summary>
        [Test]
        public void RoarOfResistanceLeavesOutAttacksOnBattles()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Roar of Resistance"));
            var (siege, walker) = (Siege(game, 0, 1), game.Put(1, Walker("Walker")));
            var (one, two, three) = (game.Put(0, Named("One", 2, 2)), game.Put(0, Named("Two", 2, 2)), game.Put(0, Named("Three", 2, 2)));
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 5);
            game.Attack((one, At(1)), (two, On(walker)), (three, On(siege)));
            game.GiveMana(0, "RR");
            Finish(game, "Yes", "Pay");
            Assert.That((one.Power, two.Power, three.Power), Is.EqualTo((4, 4, 2)));
        }
        /// <summary>The last ability is no intervening condition: once it has triggered, it does not matter what happens to the attackers.</summary>
        [TestCase(2, false, 1)]
        [TestCase(0, false, 0)]
        [TestCase(0, true, 0)]
        public void FiremaneCommandoRemembersWhoWasAttacked(int secondTarget, bool dies, int drawn)
        {
            var game = new TestGame();
            game.Put(0, Real("Firemane Commando"));
            var (one, two) = (game.Put(1, Named("One", 2, 2)), game.Put(1, Named("Two", 2, 2)));
            game.Main(1);
            Assert.That(Drawn(game, 1, () =>
            {
                game.Attack((one, At(2)), (two, At(secondTarget)));
                if (dies) Effects(game).MoveCards(new[] { two.InstanceId }, ZoneType.Hand);
                Finish(game);
            }), Is.EqualTo(drawn));
        }

        /// <summary>"It doesn't matter if the attacking creatures are still attacking or even if they are still on the battlefield."</summary>
        [Test]
        public void MeleeCountsAttackersThatAreGone()
        {
            var game = new TestGame().Main();
            var (adriana, other) = (game.Put(0, Real("Adriana, Captain of the Guard")), game.Put(0, Named("Other", 1, 1)));
            game.Attack((adriana, At(1)), (other, At(2)));
            Kill(game, other);
            Assert.That((adriana.Power, adriana.Toughness), Is.EqualTo((6, 6)));
        }

        /// <summary>"Creatures that enter the battlefield attacking were never declared as attackers, so they won't count toward melee's effect."</summary>
        [Test]
        public void MeleeDoesNotCountCreaturesThatEnterAttacking()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Adeline, Resplendent Cathar"));
            var adriana = game.Put(0, Real("Adriana, Captain of the Guard"));
            game.Attack((adriana, At(1)));
            Finish(game, "Adeline", "Whenever you attack", "P");
            Assert.That((game.State.Combat.Attackers.Select(a => a.DefendingPlayerId).Distinct().Count(), adriana.Power), Is.EqualTo((3, 5)));
        }

        /// <summary>It lets nobody goad, so cards about goaded creatures do not count those creatures.</summary>
        [Test]
        public void KardurGoadsNobody()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Named("Bear", 2, 2));
            game.Put(0, Real("Vengeful Ancestor"));
            Play(game, 0, Real("Kardur, Doomscourge"), "BRRR");
            Finish(game);
            game.Main(1);
            GoTo(game, TurnStep.BeginningOfCombat, 1);
            game.Pass();
            while (game.State.Decision == DecisionType.Priority) game.Pass();
            Assert.That((CanAttack(game, bear, At(0)), CanAttack(game, bear, At(2))), Is.EqualTo((false, true)));
            game.Submit(new DeclareAttackers(1, new[] { new AttackDeclaration(bear.InstanceId, At(2)) }));
            Assert.That((game.State.Stack.Count, bear.Effective.Keywords.Any(k => k.StartsWith("Goaded"))), Is.EqualTo((0, false)));
        }

        /// <summary>A creature with vigilance that is tapped while it attacks was not tapped by being declared as an attacker.</summary>
        [TestCase("Vigilance", 1)]
        [TestCase("", 0)]
        public void VerityCircleTellsAttackingFromTapping(string keyword, int drawn)
        {
            var game = new TestGame(2);
            game.Put(0, Real("Verity Circle"));
            var bear = game.Put(1, Creature(2, 2, keyword));
            game.Main(1);
            Assert.That(Drawn(game, 0, () =>
            {
                game.Attack((bear, At(0)));
                Effects(game).SetTapped(bear.InstanceId, true);
                Finish(game, "Draw", "Yes");
            }), Is.EqualTo(drawn));
        }

        // ---------------------------------------------------------------- What came of something

        /// <summary>"Dies" means that it went to the graveyard, also for tokens.</summary>
        [TestCase(true, false, 2)]
        [TestCase(true, true, 0)]
        [TestCase(false, false, 2)]
        [TestCase(false, true, 0)]
        public void SawInHalfNeedsACreatureThatDied(bool isToken, bool isExiled, int halves)
        {
            var game = new TestGame(2).Main();
            if (isExiled) game.Put(1, Real("Rest in Peace"));
            var bear = game.Put(1, Named("Bear", 3, 5));
            if (isToken)
            {
                game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(bear));
                bear = game.Player(0).Battlefield.Single(c => c.IsToken);
            }
            var owner = bear.ControllerId;
            Play(game, 0, Real("Saw in Half"), "BBB", On(bear));
            Finish(game);
            Assert.That((Tokens(game, owner, "Bear"), string.Join(" ", game.Player(owner).Battlefield.Where(c => c.IsToken).Select(c => c.Power + "/" + c.Toughness))),
                Is.EqualTo((halves, halves == 0 ? "" : "2/3 2/3")));
        }

        /// <summary>A power below 0 takes away from the total, and only the total counts as 0 when it is less.</summary>
        [TestCase(0, 42)]
        [TestCase(2, 40)]
        [TestCase(9, 33)]
        public void GenesisOfTheDaleksAddsUpAllPowers(int less, int lost)
        {
            var game = new TestGame(2).Main();
            var saga = game.Put(0, Real("Genesis of the Daleks"));
            var (weak, strong) = (game.Put(0, Named("Weak", 1, 1, "Dalek")), game.Put(0, Named("Strong", 5, 5, "Dalek")));
            if (less > 0) game.Resolve(0, Instant($"Target creature gets -{less}/-0 until end of turn.", "{0}"), "", On(weak));
            // All chapters at once: twelve Daleks with a total power of 36 come before the last one.
            Effects(game).AddCounters(saga.InstanceId, "lore", 4);
            Finish(game, "Destroy all Dalek", "P2");
            Assert.That((strong.Zone, Lost(game)), Is.EqualTo((ZoneType.Graveyard, "0 " + lost)));
        }

        /// <summary>A Treasure that is sacrificed and an artifact that is destroyed count, and artifact creatures do not.</summary>
        [Test]
        public void JawsSeesArtifactsSacrificedOrDestroyed()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Jaws, Relentless Predator"));
            var (relic, golem, other) = (game.Put(1, Artifact("Relic")), game.Put(1, ArtifactCreature("Golem", 1, 1)), game.Put(1, Artifact("Other")));
            Kill(game, relic);
            Assert.That(Lost(game), Is.EqualTo("0 1 1"));
            Kill(game, golem);
            Assert.That(Lost(game), Is.EqualTo("0 1 1"));
            game.Resolve(0, Sorcery("Create a Treasure token."), "G");
            GetMana(game, game.Player(0).Battlefield.Single(c => c.Name == "Treasure"), "{R}");
            Finish(game);
            Assert.That(Lost(game), Is.EqualTo("0 2 2"));
            Effects(game).MoveCards(new[] { other.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            Assert.That(Lost(game), Is.EqualTo("0 2 2"));
        }

        // ---------------------------------------------------------------- Commanders

        private static CardInstance Leader(TestGame game, string name, int cost, ZoneType zone = ZoneType.Command) =>
            game.Put(0, MockDecks.Card(name, "{" + cost + "}", "Legendary Creature — Elf", "", 2, 2), zone, isCommander: true);

        /// <summary>"Command Beacon's effect puts one of your choice into your hand, not both."</summary>
        [TestCase("Command Beacon")]
        [TestCase("Netherborn Altar")]
        public void OneOfTwoCommandersComesBack(string name)
        {
            var game = new TestGame(2).Main();
            var (one, two) = (Leader(game, "One", 3), Leader(game, "Two", 5));
            game.Put(1, MockDecks.Card("Foe", "{1}", "Legendary Creature — Elf", "", 2, 2), ZoneType.Command, isCommander: true);
            game.Use(0, game.Put(0, Real(name)), "ommander into your hand");
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo(name + ": Put your commander into your hand from the command zone. Choose a commander you own. [Choose One | Choose Two]"));
            Finish(game, "Two");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Command, ZoneType.Hand)));
        }

        /// <summary>"If you own multiple commanders, you choose one of them as Stinging Study resolves to determine the value of X."</summary>
        [TestCase("One", 3)]
        [TestCase("Two", 5)]
        [TestCase(null, 3)]
        public void StingingStudyAsksWhichCommanderCounts(string chosen, int cards)
        {
            var game = new TestGame(2).Main();
            var one = Leader(game, "One", 3, ZoneType.Battlefield);
            if (chosen != null) Leader(game, "Two", 5);
            // It counts, whoever controls it.
            Take(game, 1, one);
            Assert.That(Drawn(game, 0, () =>
            {
                Play(game, 0, Real("Stinging Study"), "BBBBB");
                game.ResolveStack();
                Assert.That(Question(game), Is.EqualTo(chosen == null ? "" : "Stinging Study: X is the mana value of one of your commanders. Which one? [One (mana value 3) | Two (mana value 5)]"));
                Finish(game, chosen ?? "");
            }), Is.EqualTo(cards));
            Assert.That(Lost(game), Is.EqualTo(cards + " 0"));
        }

        // ---------------------------------------------------------------- Other cards

        /// <summary>A card that is exiled face down has no characteristics (406.3), so it is no legendary spell.</summary>
        [Test]
        public void KayasEmblemLeavesOutHiddenCards()
        {
            var game = new TestGame(2).Main();
            var kaya = game.Put(0, Real("Kaya the Inexorable"));
            Effects(game).AddCounters(kaya.InstanceId, "loyalty", 7);
            game.Use(0, kaya, "emblem");
            Finish(game);
            EmptyHand(game, 0);
            var (seen, hidden) = (game.Put(0, Legend("Seen"), ZoneType.Hand), game.Put(0, Legend("Hidden"), ZoneType.Hand));
            Effects(game).MoveCards(new[] { seen.InstanceId }, ZoneType.Exile);
            Effects(game).ExileFaceDown(new[] { hidden.InstanceId }, 0);
            GoTo(game, TurnStep.EndStep, 1);
            EmptyHand(game, 1);
            while (game.State.PendingChoice == null) { if (game.State.Stack.Count > 0) game.ResolveStack(); else game.Pass(); }
            Assert.That(Question(game), Does.Contain("Seen").And.Not.Contain("Hidden"));
            Finish(game, "Seen");
            Assert.That((seen.Zone, hidden.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
        }

        /// <summary>Mana that something keeps from being lost still is what it was, so that a card can ask whether it came from a Treasure.</summary>
        [TestCase(true, true)]
        [TestCase(false, false)]
        public void KeptManaStillCameFromATreasure(bool isFromTreasure, bool isDeadly)
        {
            var game = new TestGame(2);
            game.Put(0, Enchantment("Players don't lose unspent mana as steps and phases end."));
            var paladin = game.Put(0, Real("Forsworn Paladin"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (isFromTreasure)
            {
                game.Resolve(0, Instant("Create three Treasure tokens.", "{0}"), "");
                foreach (var treasure in game.Player(0).Battlefield.Where(c => c.Name == "Treasure").ToList())
                    game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == treasure.InstanceId && t.Describe(game.State).Contains("{B}")));
            }
            else game.GiveMana(0, "BBB");
            game.Main();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.Use(0, paladin, "+2/+0", On(paladin));
            Finish(game);
            Assert.That((paladin.Power, paladin.HasKeyword(Keyword.Deathtouch), game.Player(0).ManaPool.Total), Is.EqualTo((3, isDeadly, 0)));
        }

        /// <summary>A mana ability of a card in the graveyard is an ability of it as well, and one of a permanent is not.</summary>
        [Test]
        public void NeerdivSeesManaAbilitiesInTheGraveyard()
        {
            var game = new TestGame(2).Main();
            var neerdiv = game.Put(0, Real("Neerdiv, Devious Diver"));
            var lantern = game.Put(0, MockDecks.Card("Lantern", "{1}", "Artifact", "{1}, Exile this card from your graveyard: Add one mana of any color."), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).First(a => (a is TapForMana t && t.CardId == lantern.InstanceId) || (a is ActivateAbility b && b.CardId == lantern.InstanceId)));
            Finish(game);
            Assert.That((lantern.Zone, Counters(neerdiv), neerdiv.Power), Is.EqualTo((ZoneType.Exile, 1, 3)));
            GetMana(game, game.Put(0, Forest), "{G}");
            Finish(game);
            Assert.That(Counters(neerdiv), Is.EqualTo(1));
        }

        /// <summary>"If another player gains control of Lightning, you won't be able to play any of the exiled cards, even if you later regain control of Lightning."</summary>
        [Test]
        public void LightningsCardsAreLostForGood()
        {
            var game = new TestGame(2).Main();
            var lightning = game.Put(0, Real("Lightning, Security Sergeant"));
            var card = game.PutOnTop(0, Instant("Scry 1.", "{0}"));
            Strike(game, lightning, 1);
            Finish(game);
            Assert.That((card.Zone, CanCast(game, card)), Is.EqualTo((ZoneType.Exile, true)));
            HandOver(game, 1);
            game.Resolve(1, Instant("Gain control of target creature until end of turn.", "{0}"), "", On(lightning));
            HandOver(game, 0);
            Assert.That((lightning.ControllerId, CanCast(game, card)), Is.EqualTo((1, false)));
            game.Main(1);
            Assert.That(lightning.ControllerId, Is.EqualTo(0));
            HandOver(game, 0);
            Assert.That(CanCast(game, card), Is.False);
        }
        // ---------------------------------------------------------------- Counters that can't be removed

        /// <summary>A creature of player 0 with two stun counters and a +1/+1 counter, while Fear of Sleep Paralysis of player 1 keeps the stun counters where they are.</summary>
        private static CardInstance PutStunned(TestGame game)
        {
            game.Put(1, Real("Fear of Sleep Paralysis"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.Stun, 2);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            return bear;
        }

        [Test]
        public void EventidesShadowCountsOnlyWhatItRemoves()
        {
            var game = new TestGame().Main();
            var bear = PutStunned(game);
            Assert.That(Drawn(game, 0, () =>
            {
                Play(game, 0, Real("Eventide's Shadow"), "BCCCC");
                Finish(game, "Bear", "2", "1");
            }), Is.EqualTo(1));
            Assert.That((bear.GetCounters(CounterType.Stun), Counters(bear), game.Player(0).Life), Is.EqualTo((2, 0, 39)));
        }

        /// <summary>All of them are removed at once, so what counts them on the battlefield while the player still chooses sees them all.</summary>
        [Test]
        public void EventidesShadowRemovesEverythingTogether()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Named("One", 0, 0)), game.Put(1, Named("Two", 1, 1)));
            foreach (var card in new[] { one, two }) Effects(game).AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 2);
            Play(game, 0, Real("Eventide's Shadow"), "BCCCC");
            game.Notice();
            while (game.State.PendingChoice == null) game.Pass();
            var asked = AnswerFirst(game, () => Counters(one) + Counters(two) == 4, "One", "2", "Two");
            Assert.That((asked, Counters(one) + Counters(two), one.Zone, game.Player(0).Life), Is.EqualTo(("0", 0, ZoneType.Graveyard, 36)));
        }

        [Test]
        public void MutatedCultistCountsOnlyWhatItRemoves()
        {
            var game = new TestGame().Main();
            var bear = PutStunned(game);
            Play(game, 0, Real("Mutated Cultist"), "BCC");
            Finish(game, "Bear");
            var next = game.Put(0, Artifact("Relic", 3), ZoneType.Hand);
            game.GiveMana(0, "C");
            Assert.That((bear.GetCounters(CounterType.Stun), Counters(bear), CanCast(game, next)), Is.EqualTo((2, 0, false)));
            game.GiveMana(0, "C");
            Assert.That(CanCast(game, next), Is.True);
        }

        [Test]
        public void SpiderManTakesStunCountersOnlyWhereTheyCanBeRemoved()
        {
            var game = new TestGame().Main();
            var mine = PutStunned(game);
            var (spider, theirs) = (game.Put(0, Real("Sensational Spider-Man")), game.Put(1, Named("Theirs", 2, 2)));
            var drawn = Drawn(game, 0, () =>
            {
                game.Attack((spider, At(1)));
                Finish(game, "Theirs", "Yes", "Bear");
            });
            Assert.That((drawn, mine.GetCounters(CounterType.Stun), theirs.GetCounters(CounterType.Stun)), Is.EqualTo((1, 2, 0)));
        }

        [Test]
        public void SinGrowsOnlyForCountersThatAreGone()
        {
            var game = new TestGame().Main();
            var bear = PutStunned(game);
            var relic = game.Put(0, Artifact("Relic"));
            Effects(game).AddCounters(relic.InstanceId, CounterType.Stun, 1);
            game.Cast(0, Real("Sin, Unending Cataclysm"), "GUCCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(Offered(game, "Bear", "Relic"), Is.EqualTo("Bear"));
            Finish(game, "Bear");
            Assert.That((bear.GetCounters(CounterType.Stun), Counters(bear), Counters(game.Named(0, "Sin, Unending Cataclysm")[0])), Is.EqualTo((2, 0, 2)));
        }

        /// <summary>A cost that asks for a counter cannot be paid with one that can't be removed (118.3).</summary>
        [Test]
        public void NobodyPaysWithCountersThatCannotBeRemoved()
        {
            var game = new TestGame().Main();
            var bear = PutStunned(game);
            var conduit = game.Put(0, Real("Power Conduit"));
            Assert.That(CanUse(game, conduit), Is.True);
            game.Submit(new ActivateAbility(0, conduit.InstanceId, 0));
            Finish(game, "Put a +1/+1 counter", "Bear");
            Assert.That((bear.GetCounters(CounterType.Stun), Counters(bear)), Is.EqualTo((2, 1)));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, -1);
            Effects(game).SetTapped(conduit.InstanceId, false);
            Assert.That(CanUse(game, conduit), Is.False);
        }

        [TestCase("Vampire Hexmage", "")]
        [TestCase("Glissa Sunslayer", "Remove up to three")]
        public void RemovingAllCountersLeavesThoseThatStay(string name, string mode)
        {
            var game = new TestGame().Main();
            var bear = PutStunned(game);
            var remover = game.Put(0, Real(name));
            if (mode == "") game.Use(0, remover, "", On(bear));
            else Strike(game, remover, 1);
            Finish(game, mode == "" ? "Bear" : mode, "Bear", "2", "1");
            Assert.That((bear.GetCounters(CounterType.Stun), Counters(bear)), Is.EqualTo((2, 0)));
        }

        /// <summary>122.5: moving a counter means removing it from one permanent, so it is not possible where it can't be removed.</summary>
        [Test]
        public void CountersThatCannotBeRemovedDoNotMove()
        {
            var game = new TestGame().Main();
            var (bear, relic, grounds) = (PutStunned(game), game.Put(0, Artifact("Relic")), game.Put(0, Real("Nesting Grounds")));
            var bogbonder = Play(game, 0, Real("Slippery Bogbonder"), "UGCC");
            Finish(game, "Slippery Bogbonder", "+1/+1");
            Assert.That((bear.GetCounters(CounterType.Stun), Counters(bear), Counters(bogbonder)), Is.EqualTo((2, 0, 1)));
            game.GiveMana(0, "C");
            game.Use(0, grounds, "Move", On(bear), On(relic));
            game.ResolveStack();
            Assert.That((bear.GetCounters(CounterType.Stun), relic.GetCounters(CounterType.Stun)), Is.EqualTo((2, 0)));
        }
        // ---------------------------------------------------------------- Abilities that cards only gain: combat damage

        /// <summary>A 4/4 creature with this Aura or Equipment deals combat damage to player 1.</summary>
        [TestCase("The Reaver Cleaver", 5, 0, 5, 0)]
        [TestCase("Power Fist", 4, 0, 0, 4)]
        [TestCase("Sticky Fingers", 4, 0, 1, 0)]
        [TestCase("Staggering Insight", 5, 1, 0, 0)]
        [TestCase("Assassin Gauntlet", 5, 1, 0, 0)]
        [TestCase("Sixth Sense", 4, 1, 0, 0)]
        [TestCase("Curious Obsession", 5, 1, 0, 0)]
        [TestCase("Vibranium Strike Gauntlets", 7, 1, 0, 0)]
        [TestCase("Thief's Knife", 5, 1, 0, 0)]
        [TestCase("Snake Umbra", 5, 1, 0, 0)]
        public void CombatDamageWithAGainedAbility(string name, int lost, int drawn, int treasures, int counters)
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 4, 4));
            Equip(game, 0, Real(name), ox);
            var cards = Drawn(game, 0, () =>
            {
                Strike(game, ox, 1);
                Finish(game, "Draw", "Yes");
            });
            Assert.That((40 - game.Player(1).Life, cards, Tokens(game, 0, "Treasure"), Counters(ox)), Is.EqualTo((lost, drawn, treasures, counters)));
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(name == "Assassin Gauntlet" ? 1 : 0));
        }

        [Test]
        public void TheReaverCleaverCountsDamageToPlaneswalkers()
        {
            var game = new TestGame().Main();
            var (ox, walker) = (game.Put(0, Named("Ox", 4, 4)), game.Put(1, Walker("Walker")));
            Equip(game, 0, Real("The Reaver Cleaver"), ox);
            game.Fight(ox, On(walker));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That((Tokens(game, 0, "Treasure"), walker.Zone), Is.EqualTo((5, ZoneType.Graveyard)));
        }

        /// <summary>"Whenever this creature deals damage to an opponent": any damage, and only to an opponent.</summary>
        [TestCase(1, 1)]
        [TestCase(0, 0)]
        public void SnakeUmbraSeesEveryDamage(int target, int drawn)
        {
            var game = new TestGame().Main();
            var pinger = game.Put(0, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            Equip(game, 0, Real("Snake Umbra"), pinger);
            Assert.That(Drawn(game, 0, () =>
            {
                game.Use(0, pinger, "", At(target));
                Finish(game, "Draw", "Yes");
            }), Is.EqualTo(drawn));
        }

        [Test]
        public void HerdHeirloomHelpsOneStrongCreatureForOneTurn()
        {
            var game = new TestGame(2).Main();
            var (heirloom, ox, bear) = (game.Put(0, Real("Herd Heirloom")), game.Put(0, Named("Ox", 4, 4)), game.Put(0, Bear));
            var index = heirloom.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Until end of turn"));
            game.AssertRejected(new ActivateAbility(0, heirloom.InstanceId, index, targets: new[] { On(bear) }), "");
            game.Use(0, heirloom, "Until end of turn", On(ox));
            game.ResolveStack();
            Assert.That(ox.HasKeyword(Keyword.Trample), Is.True);
            Assert.That(Drawn(game, 0, () => { Strike(game, ox, 1); Finish(game); }), Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(Drawn(game, 0, () => { Strike(game, ox, 1); Finish(game); }), Is.EqualTo(0));
        }

        /// <summary>The second chapter lasts for as long as Odin is there.</summary>
        [Test]
        public void SummonPrimalOdinBeatsWhomeverItHits()
        {
            var game = new TestGame().Main();
            var odin = game.Put(0, Real("Summon: Primal Odin"));
            GoToChapter(game, odin, 2);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Effects(game).AddCounters(odin.InstanceId, "lore", -2);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Strike(game, odin, 1);
            Finish(game);
            Assert.That((game.Player(1).HasLost, game.Player(1).Life > 0, game.State.IsGameOver), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void VorpalSwordBeatsAPlayerInOneTurnOnly()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 1, 1));
            var sword = Equip(game, 0, Real("Vorpal Sword"), ox);
            Spend(game, sword, "Until end of turn", "CCCCCBBB");
            Strike(game, ox, 1);
            Finish(game);
            Assert.That((game.Player(1).HasLost, 40 - game.Player(1).Life), Is.EqualTo((true, 3)));
            GoTo(game, TurnStep.PrecombatMain, 2);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Strike(game, ox, 2);
            Finish(game);
            Assert.That((game.Player(2).HasLost, 40 - game.Player(2).Life), Is.EqualTo((false, 3)));
        }

        /// <summary>The Equipment gained the ability, so it goes on with another creature that wears it.</summary>
        [Test]
        public void VorpalSwordKeepsItsAbilityWithAnotherCreature()
        {
            var game = new TestGame().Main();
            var (ox, bear) = (game.Put(0, Named("Ox", 1, 1)), game.Put(0, Bear));
            var sword = Equip(game, 0, Real("Vorpal Sword"), ox);
            Spend(game, sword, "Until end of turn", "CCCCCBBB");
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            game.Attack((ox, At(1)), (bear, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That((game.Player(1).HasLost, game.Player(2).HasLost), Is.EqualTo((false, true)));
        }

        [Test]
        public void FlyVenturesIntoTheDungeon()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 1, 1));
            Equip(game, 0, Real("Fly"), ox);
            Strike(game, ox, 1);
            Finish(game, "Lost Mine");
            Assert.That((ox.HasKeyword(Keyword.Flying), Dungeons.FindRoom(game.Player(0))?.Name), Is.EqualTo((true, "Cave Entrance")));
        }

        // ---------------------------------------------------------------- Abilities that cards only gain: attacks

        [Test]
        public void DiamondPickAxeFindsATreasureEachTime()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 4, 4));
            Equip(game, 0, Real("Diamond Pick-Axe"), ox);
            game.Attack((ox, At(1)));
            Finish(game);
            Assert.That((Tokens(game, 0, "Treasure"), ox.Power), Is.EqualTo((1, 5)));
        }

        /// <summary>The defending player sacrifices, one permanent for each point of annihilator.</summary>
        [TestCase("Eldrazi Conscription", 2)]
        [TestCase("Nazgûl Battle-Mace", 1)]
        public void AttachedAnnihilator(string name, int sacrificed)
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 4, 4));
            Equip(game, 0, Real(name), ox);
            for (var i = 0; i < 3; i++) game.Put(1, Forest);
            game.Put(2, Forest);
            game.Attack((ox, At(1)));
            Finish(game, "Pay 3", "Pay");
            Assert.That((3 - game.Player(1).Battlefield.Count(), game.Player(2).Battlefield.Count()), Is.EqualTo((sacrificed, 1)));
        }

        /// <summary>"Put that card onto the battlefield under your control unless that player pays 3 life."</summary>
        [TestCase("Pay", 3, 0)]
        [TestCase("Don't", 0, 1)]
        public void NazgulBattleMaceTakesWhatWasSacrificed(string answer, int life, int taken)
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 0, 4));
            Equip(game, 0, Real("Nazgûl Battle-Mace"), ox);
            game.Put(1, Named("Lost", 2, 2));
            game.Attack((ox, At(1)));
            Finish(game, answer);
            Assert.That((40 - game.Player(1).Life, game.Named(0, "Lost").Count, game.Player(1).Graveyard.Count(c => c.Name == "Lost")), Is.EqualTo((life, taken, 1 - taken)));
        }

        /// <summary>The mana lasts until end of combat, and the ability until end of turn.</summary>
        [Test]
        public void FireNationPalaceMakesFourRedMana()
        {
            var game = new TestGame().Main();
            var (palace, ox) = (game.Put(0, Real("Fire Nation Palace")), game.Put(0, Named("Ox", 4, 4)));
            Spend(game, palace, "firebending", "CR", On(ox));
            game.Attack((ox, At(1)));
            Finish(game);
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.R]), Is.EqualTo((4, 4)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void SozinsCometGivesFirebendingToEachCreature()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)));
            game.Resolve(0, Real("Sozin's Comet"), "RRCCC");
            var late = game.Put(0, Named("Late", 1, 1));
            game.Attack((one, At(1)), (two, At(2)), (late, At(1)));
            Finish(game);
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(10));
        }

        /// <summary>"Each creature you control with a counter on it": any counter, at the beginning of combat.</summary>
        [Test]
        public void IrohGivesFirebendingToCreaturesWithCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Iroh, Dragon of the West"));
            var (one, two) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)));
            Effects(game).AddCounters(one.InstanceId, "charge", 1);
            GoTo(game, TurnStep.BeginningOfCombat, 0);
            Finish(game);
            game.Attack((one, At(1)), (two, At(1)));
            Finish(game);
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(2));
        }

        [Test]
        public void TyrantsFamiliarNeedsItsCommander()
        {
            foreach (var isThere in new[] { true, false })
            {
                var game = new TestGame().Main();
                Leader(game, "Captain", 3, isThere ? ZoneType.Battlefield : ZoneType.Command);
                var (dragon, victim, other) = (game.Put(0, Real("Tyrant's Familiar")), game.Put(1, Named("Victim", 7, 7)), game.Put(2, Named("Other", 7, 7)));
                game.Attack((dragon, At(1)));
                Finish(game, "Victim");
                Assert.That((dragon.Power, victim.Zone, other.Zone), Is.EqualTo((isThere ? 7 : 5, isThere ? ZoneType.Graveyard : ZoneType.Battlefield, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void WhiteMagesStaffHealsWhenItsClericAttacks()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 4, 4));
            Equip(game, 0, Real("White Mage's Staff"), ox);
            game.Attack((ox, At(1)));
            Finish(game);
            Assert.That((game.Player(0).Life, ox.Power, ox.Effective.HasType("Cleric"), ox.Effective.HasType("Beast")), Is.EqualTo((41, 5, true, true)));
        }

        /// <summary>The defending player is also the controller of an attacked planeswalker. The number is counted as it resolves.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void UnquenchableFuryCountsTheHandOfTheDefendingPlayer(bool isWalker)
        {
            var game = new TestGame().Main();
            var (ox, walker) = (game.Put(0, Named("Ox", 0, 4)), game.Put(1, Walker("Walker")));
            Equip(game, 0, Real("Unquenchable Fury"), ox);
            FillHand(game, 1, 5);
            FillHand(game, 2, 3);
            game.Attack((ox, isWalker ? On(walker) : At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            FillHand(game, 1, 4);
            Finish(game);
            Assert.That(Lost(game), Is.EqualTo("0 4 0 0"));
        }

        [Test]
        public void OctopusUmbraTapsSmallCreatures()
        {
            var game = new TestGame().Main();
            var (ox, small, large) = (game.Put(0, Named("Ox", 1, 1)), game.Put(1, Named("Small", 8, 8)), game.Put(1, Named("Large", 9, 9)));
            Equip(game, 0, Real("Octopus Umbra"), ox);
            game.Attack((ox, At(1)));
            Assert.That(Offered(game, "Small", "Large"), Is.EqualTo("Small"));
            Finish(game, "Small", "Tap", "Yes");
            Assert.That((ox.Power, ox.Toughness, small.IsTapped, large.IsTapped), Is.EqualTo((8, 8, true, false)));
        }

        [Test]
        public void CopycrookConnivesAsWhatItCopies()
        {
            var game = new TestGame().Main();
            game.Put(1, Named("Ox", 4, 4));
            var crook = game.Cast(0, Real("Copycrook"), "UUCC");
            Finish(game, "Ox");
            crook.SummoningSickness = false;
            FillHand(game, 0, 0);
            game.PutOnTop(0, Bear);
            game.Attack((crook, At(1)));
            Finish(game);
            Assert.That((crook.Name, Counters(crook), game.Player(0).Graveyard.Count(c => c.Name == "Bear")), Is.EqualTo(("Ox", 1, 1)));
        }
        /// <summary>Until end of turn, the stolen creature is a 10/10 with trample, annihilator 2 and haste.</summary>
        [Test]
        public void FlayerOfLoyaltiesLendsItsOwnPower()
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 1, 1));
            Effects(game).SetTapped(ox.InstanceId, true);
            for (var i = 0; i < 4; i++) game.Put(2, Forest);
            Play(game, 0, Real("Flayer of Loyalties"), "CCCCCCCCCC");
            Finish(game, "Ox");
            Assert.That((ox.ControllerId, ox.IsTapped, ox.Power, ox.HasKeyword(Keyword.Haste), ox.HasKeyword(Keyword.Trample)), Is.EqualTo((0, false, 10, true, true)));
            game.Attack((ox, At(2)));
            Finish(game);
            Assert.That(game.Player(2).Battlefield.Count(), Is.EqualTo(2));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((ox.ControllerId, ox.Power), Is.EqualTo((1, 1)));
        }

        [Test]
        public void HideousTaskmasterLendsAnnihilatorToEveryCreature()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(2, Named("Two", 1, 1)));
            for (var i = 0; i < 4; i++) game.Put(3, Forest);
            Play(game, 0, Real("Hideous Taskmaster"), "RCCCCCC");
            Finish(game, "One", "Two");
            Assert.That((one.ControllerId, two.ControllerId), Is.EqualTo((0, 0)));
            game.Attack((one, At(3)), (two, At(3)));
            Finish(game);
            Assert.That(game.Player(3).Battlefield.Count(), Is.EqualTo(2));
        }

        /// <summary>Only Scions and Spawns get annihilator, and all creatures the points.</summary>
        [Test]
        public void AzlaskMakesScionsAndSpawnsAnnihilators()
        {
            var game = new TestGame().Main();
            var azlask = game.Put(0, Real("Azlask, the Swelling Scourge"));
            var (scion, spawn, ox) = (game.Put(0, Named("Scion", 1, 1, "Eldrazi Scion")), game.Put(0, Named("Spawn", 0, 1, "Eldrazi Spawn")), game.Put(0, Named("Ox", 1, 1)));
            Effects(game).AddPlayerCounters(0, "experience", 3);
            for (var i = 0; i < 4; i++) game.Put(1, Forest);
            Spend(game, azlask, "", "WUBRG");
            game.Attack((scion, At(1)), (spawn, At(1)), (ox, At(1)));
            Finish(game);
            Assert.That((game.Player(1).Battlefield.Count(), scion.Power, spawn.Power, ox.Power, scion.HasKeyword(Keyword.Indestructible), ox.HasKeyword(Keyword.Indestructible)),
                Is.EqualTo((2, 4, 3, 4, true, false)));
        }

        /// <summary>Myriad that is only given: tokens for the other opponents, which are exiled at end of combat.</summary>
        [TestCase("Legion Loyalty")]
        [TestCase("Ironwill Forger")]
        [TestCase("Mass of Mysteries")]
        [TestCase("Duke Ulder Ravengard")]
        [TestCase("Auton Soldier")]
        public void GainedMyriad(string name)
        {
            var game = new TestGame().Main();
            Leader(game, "Captain", 3, ZoneType.Battlefield);
            var ox = game.Put(0, Named("Ox", 2, 2, "Elemental"));
            if (name == "Auton Soldier")
            {
                ox = game.Cast(0, Real(name), "UUCCCC");
                Finish(game, "Captain");
                Assert.That((ox.Name, ox.Effective.HasType("Legendary"), ox.Effective.HasType("Artifact")), Is.EqualTo(("Captain", false, true)));
            }
            else
            {
                game.Put(0, Real(name));
            }
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Ox");
            ox.SummoningSickness = false;
            var copied = ox.Name;
            game.Attack((ox, At(1)));
            Finish(game, "Create", "Yes");
            Assert.That(string.Join(" ", game.State.Combat.Attackers.Select(a => game.State.GetCard(a.CardId).Name + a.DefendingPlayerId)), Is.EqualTo($"{copied}1 {copied}2 {copied}3"));
            Assert.That(Tokens(game, 0), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((Tokens(game, 0), Lost(game)), Is.EqualTo((0, $"0 {ox.Power} {ox.Power} {ox.Power}")));
        }

        /// <summary>Melee for each opponent who was attacked, and only for artifact creatures.</summary>
        [Test]
        public void DepthshakerTitanSharesMelee()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Depthshaker Titan"));
            var (golem, ox) = (game.Put(0, ArtifactCreature("Golem", 1, 1)), game.Put(0, Named("Ox", 1, 1)));
            game.Attack((golem, At(1)), (ox, At(2)));
            Finish(game);
            Assert.That((golem.Power, golem.Toughness, golem.HasKeyword(Keyword.Trample), ox.Power), Is.EqualTo((3, 3, true, 1)));
        }

        /// <summary>Each creature with defender has exalted, so each of them gives the lonely attacker +1/+1.</summary>
        [Test]
        public void RammasEchorGivesExaltedToWalls()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rammas Echor, Ancient Shield"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature(0, 3, "Defender"));
            var ox = game.Put(0, Named("Ox", 1, 1));
            GoTo(game, TurnStep.BeginningOfCombat, 0);
            Finish(game);
            game.Attack((ox, At(1)));
            Finish(game);
            Assert.That((ox.Power, ox.Toughness), Is.EqualTo((3, 3)));
        }

        [Test]
        public void TorensMakesSoldiersThatTrain()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Torens, Fist of the Angels"));
            game.Resolve(0, Named("Ox", 4, 4), "G");
            Finish(game);
            var (soldier, ox) = (game.Named(0, "Human Soldier")[0], game.Named(0, "Ox")[0]);
            soldier.SummoningSickness = ox.SummoningSickness = false;
            game.Attack((soldier, At(1)), (ox, At(2)));
            Finish(game);
            Assert.That((soldier.Power, Counters(soldier), Counters(ox)), Is.EqualTo((2, 1, 0)));
        }

        /// <summary>The Soldier has firebending 1, and from the fourth quest counter on the ability can be copied.</summary>
        [Test]
        public void FirebenderAscensionCopiesTheAbilityOfItsSoldier()
        {
            var game = new TestGame().Main();
            var ascension = game.Cast(0, Real("Firebender Ascension"), "RC");
            Finish(game);
            Effects(game).AddCounters(ascension.InstanceId, "quest", 2);
            for (var turn = 0; turn < 2; turn++)
            {
                var soldier = game.Named(0, "Soldier")[0];
                soldier.SummoningSickness = false;
                Effects(game).SetTapped(soldier.InstanceId, false);
                game.Attack((soldier, At(1)));
                Finish(game, "Copy", "Yes");
                Assert.That((ascension.GetCounters("quest"), game.Player(0).ManaPool[ManaType.R]), Is.EqualTo(turn == 0 ? (3, 1) : (4, 2)));
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
        }

        [Test]
        public void FireNationAttacksMakesSoldiersThatBendFire()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Fire Nation Attacks"), "RCCCC");
            Finish(game);
            var soldiers = game.Named(0, "Soldier");
            foreach (var soldier in soldiers) soldier.SummoningSickness = false;
            game.Attack(soldiers.Select(s => (s, At(1))).ToArray());
            Finish(game);
            Assert.That((soldiers.Count, soldiers[0].Power, game.Player(0).ManaPool[ManaType.R]), Is.EqualTo((2, 2, 2)));
        }

        [Test]
        public void TokensThatDoSomethingWhenTheyAttack()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Two("Fable of the Mirror-Breaker"));
                GoToChapter(game, game.Player(0).Battlefield.Single(c => c.Effective.HasType("Saga")), 1);
                var shaman = game.Named(0, "Goblin Shaman")[0];
                shaman.SummoningSickness = false;
                game.Attack((shaman, At(1)));
                Finish(game);
                Assert.That((shaman.Power, Tokens(game, 0, "Treasure")), Is.EqualTo((2, 1)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Mole Man, Moloid Master"));
                PlayLand(game, game.Put(0, Forest, ZoneType.Hand));
                var moloid = game.Named(0, "Moloid")[0];
                moloid.SummoningSickness = false;
                Assert.That(Drawn(game, 0, () =>
                {
                    game.Attack((moloid, At(1)));
                    Finish(game, "Mill", "Yes");
                }), Is.EqualTo(1));
                Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(1));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Gwaihir, Greatest of the Eagles"));
                game.Resolve(0, Instant("You gain 3 life."), "G");
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
                var (bird, ox) = (game.Named(0, "Bird")[0], game.Put(0, Named("Ox", 1, 1)));
                bird.SummoningSickness = false;
                game.Attack((bird, At(1)), (ox, At(2)));
                Finish(game, "Ox");
                Assert.That((bird.Power, bird.HasKeyword(Keyword.Flying), ox.HasKeyword(Keyword.Flying)), Is.EqualTo((3, true, true)));
            }
            {
                var game = new TestGame().Main();
                var vendor = game.Put(0, Real("Spellbook Vendor"));
                game.GiveMana(0, "C");
                game.Put(0, Forest);
                GoTo(game, TurnStep.BeginningOfCombat, 0);
                Finish(game, "Pay", "Spellbook Vendor");
                Assert.That(vendor.Power, Is.EqualTo(3));
                game.Attack((vendor, At(1)));
                Assert.That(game.State.Stack.Count + (game.State.PendingChoice == null ? 0 : 1), Is.GreaterThan(0));
                game.ResolveStack();
                Assert.That(Question(game), Does.Contain("library"));
            }
        }

        /// <summary>"Each opponent exiles the top two cards of their library", as it attacks or blocks.</summary>
        [Test]
        public void AshioksNightmareExilesCardsAsItAttacksAndBlocks()
        {
            var game = new TestGame().Main();
            var ashiok = game.Put(0, Real("Ashiok, Nightmare Muse"));
            game.Use(0, ashiok, "+1");
            Finish(game);
            var nightmare = game.Named(0, "Nightmare")[0];
            nightmare.SummoningSickness = false;
            string Exiled() => string.Join(" ", game.State.Players.Select(p => p.Exile.Count));
            game.Attack((nightmare, At(1)));
            Finish(game);
            Assert.That(Exiled(), Is.EqualTo("0 2 2 2"));
            var ox = game.Put(1, Named("Ox", 1, 1));
            game.Main(1);
            Effects(game).SetTapped(nightmare.InstanceId, false);
            game.Fight(ox, At(0), nightmare);
            Finish(game);
            Assert.That(Exiled(), Is.EqualTo("0 4 4 4"));
        }

        [Test]
        public void HanweirAttacksWithTwoHorrors()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Hanweir Battlements"));
            game.Put(0, Real("Hanweir Garrison"));
            Spend(game, land, "meld", "CCCRR");
            land.SummoningSickness = false;
            game.Attack((land, At(1)));
            Finish(game, "P1");
            var horrors = game.Named(0, "Eldrazi Horror");
            Assert.That((horrors.Count, horrors.All(h => h.IsTapped && h.Power == 3 && h.Toughness == 2 && IsAttacking(game, h))), Is.EqualTo((2, true)));
        }

        /// <summary>It entered attacking, which is no attack, so its ability triggered only once. In the next turn it attacks.</summary>
        [Test]
        public void MeldedMishraAttacksAndChoosesThree()
        {
            var game = new TestGame().Main();
            var (mishra, engine) = (game.Put(0, Real("Mishra, Claimed by Gix")), game.Put(0, Real("Phyrexian Dragon Engine")));
            FillHand(game, 1, 2);
            game.Attack((mishra, At(1)), (engine, At(1)));
            Finish(game, "P1", "Creatures you control gain menace", "Creatures you don't control get", "tapped Powerstone");
            Assert.That((mishra.Name, Tokens(game, 0, "Powerstone")), Is.EqualTo(("Mishra, Lost to Phyrexia", 2)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var (small, relic) = (game.Put(2, Named("Small", 1, 1)), game.Put(2, Artifact("Relic")));
            game.Attack((mishra, At(2)));
            Finish(game, "Destroy target artifact", "Creatures you don't control get", "tapped Powerstone", "Relic");
            Assert.That((small.Zone, relic.Zone, Tokens(game, 0, "Powerstone")), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 4)));
        }
        // ---------------------------------------------------------------- Abilities that cards only gain: what dies or leaves

        private static void Destroy(TestGame game, CardInstance card, params string[] answers)
        {
            Effects(game).Destroy(new[] { card.InstanceId });
            Finish(game, answers);
        }

        [Test]
        public void SmaugLeavesFourteenTreasures()
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Real("There and Back Again"));
            GoToChapter(game, saga, 3);
            var smaug = game.Named(0, "Smaug")[0];
            Assert.That((smaug.Power, smaug.Effective.HasType("Legendary"), smaug.HasKeyword(Keyword.Flying), smaug.HasKeyword(Keyword.Haste), saga.Zone), Is.EqualTo((6, true, true, true, ZoneType.Graveyard)));
            Destroy(game, smaug);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(14));
        }

        /// <summary>There is no duration, so the ability stays for the rest of the game.</summary>
        [Test]
        public void ClavilenoTurnsVampiresIntoDemons()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Clavileño, First of the Blessed"));
            var (vampire, demon) = (game.Put(0, Named("Bat", 1, 1, "Vampire")), game.Put(0, Named("Fiend", 1, 1, "Vampire Demon")));
            game.Attack((vampire, At(1)), (demon, At(1)));
            Finish(game);
            Assert.That((vampire.Effective.HasType("Demon"), vampire.Effective.HasType("Vampire")), Is.EqualTo((true, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(Drawn(game, 0, () => Destroy(game, vampire)), Is.EqualTo(1));
            var token = game.Named(0, "Vampire Demon")[0];
            Assert.That((token.Power, token.Toughness, token.IsTapped, token.HasKeyword(Keyword.Flying), string.Concat(token.Effective.Colors)), Is.EqualTo((4, 3, true, true, "WB")));
        }

        [Test]
        public void GarruksWolvesGiveLoyalty()
        {
            var game = new TestGame().Main();
            var garruk = game.Put(0, Real("Garruk, Cursed Huntsman"));
            var before = garruk.Loyalty;
            game.Use(0, garruk, "0:");
            Finish(game);
            var wolves = game.Named(0, "Wolf");
            Destroy(game, wolves[0]);
            Assert.That((wolves.Count, garruk.Loyalty - before), Is.EqualTo((2, 1)));
        }

        /// <summary>"When this token dies, it deals 1 damage to any target."</summary>
        [TestCase("Spiked Corridor")]
        [TestCase("Zurzoth, Chaos Rider")]
        [TestCase("Raphael, Fiendish Savior")]
        [TestCase("Zariel, Archduke of Avernus")]
        [TestCase("Burn Down the House")]
        [TestCase("Ob Nixilis, the Adversary")]
        public void DevilsHurtSomebodyAsTheyDie(string name)
        {
            var game = new TestGame().Main();
            switch (name)
            {
                case "Spiked Corridor":
                    game.Cast(0, Two(name), "RCCC");
                    break;
                case "Zurzoth, Chaos Rider":
                    game.Put(0, Real(name));
                    Effects(game).DrawCards(1, 2);
                    break;
                case "Raphael, Fiendish Savior":
                    game.Put(0, Real(name));
                    Kill(game, game.Put(0, Bear));
                    GoTo(game, TurnStep.EndStep, 0);
                    break;
                case "Burn Down the House":
                    game.GiveMana(0, "RRCCC");
                    game.Submit(new CastSpell(0, game.Put(0, Real(name), ZoneType.Hand).InstanceId, modes: new[] { 1 }));
                    break;
                default:
                    game.Use(0, game.Put(0, Real(name)), "Create a 1/1 red Devil");
                    break;
            }
            Finish(game);
            var devils = game.Named(0, "Devil");
            Assert.That((devils.Count, string.Concat(devils[0].Effective.Colors)), Is.EqualTo((name == "Spiked Corridor" || name == "Burn Down the House" ? 3 : 1, "R")));
            Destroy(game, devils[0], "P2");
            Assert.That(40 - game.Player(2).Life, Is.EqualTo(1));
        }

        /// <summary>Leaving the battlefield is enough for these two.</summary>
        [Test]
        public void TokensThatDoSomethingWhenTheyLeave()
        {
            {
                var game = new TestGame().Main();
                var kaito = game.Put(0, Real("Kaito, Dancing Shadow"));
                game.Use(0, kaito, "2:");
                Finish(game);
                Effects(game).MoveCards(new[] { game.Named(0, "Drone")[0].InstanceId }, ZoneType.Exile);
                Finish(game);
                Assert.That(Lost(game), Is.EqualTo("-2 2 2 2"));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Weapons Manufacturing"));
                game.Resolve(0, Artifact("Relic", 0), "");
                Finish(game);
                Assert.That(Tokens(game, 0), Is.EqualTo(1), "Munitions is a token and makes no other.");
                Effects(game).MoveCards(new[] { game.Named(0, "Munitions")[0].InstanceId }, ZoneType.Hand);
                Finish(game, "P3");
                Assert.That(Lost(game), Is.EqualTo("0 0 0 2"));
            }
        }

        /// <summary>Creatures that come later do not get afterlife.</summary>
        [Test]
        public void AfterlifeInsuranceIsForCreaturesThatAreThere()
        {
            var game = new TestGame().Main();
            var (one, theirs) = (game.Put(0, Named("One", 1, 1)), game.Put(1, Named("Theirs", 1, 1)));
            Assert.That(Drawn(game, 0, () => game.Resolve(0, Real("Afterlife Insurance"), "WC")), Is.EqualTo(1));
            var late = game.Put(0, Named("Late", 1, 1));
            Kill(game, one, theirs, late);
            var spirits = game.State.Battlefield.Where(c => c.Name == "Spirit").ToList();
            Assert.That((spirits.Count, spirits[0].ControllerId, spirits[0].HasKeyword(Keyword.Flying), string.Concat(spirits[0].Effective.Colors)), Is.EqualTo((1, 0, true, "WB")));
        }

        [TestCase(ZoneType.Graveyard, ZoneType.Hand)]
        [TestCase(ZoneType.Exile, ZoneType.Hand)]
        [TestCase(ZoneType.Library, ZoneType.Library)]
        public void AshnodsInterventionReturnsWhatDiesOrIsExiled(ZoneType to, ZoneType end)
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 1, 1));
            Take(game, 0, ox);
            game.Resolve(0, Real("Ashnod's Intervention"), "B", On(ox));
            Assert.That(ox.Power, Is.EqualTo(3));
            Effects(game).MoveCards(new[] { ox.InstanceId }, to);
            Finish(game);
            Assert.That((ox.Zone, ox.OwnerId, game.Player(1).Hand.Contains(ox)), Is.EqualTo((end, 1, end == ZoneType.Hand)));
        }

        /// <summary>Both creatures of the pair have it, and it is the controller's next upkeep that counts.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void BreathkeeperSeraphBringsThePairBack(bool isSeraph)
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 1, 1));
            var seraph = game.Cast(0, Real("Breathkeeper Seraph"), "WWCCCC");
            Finish(game, "Ox", "Yes", "Pair");
            var gone = isSeraph ? seraph : ox;
            Destroy(game, gone, "Return", "Yes");
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(gone.Zone, Is.EqualTo(ZoneType.Graveyard));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((gone.Zone, gone.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void FallOfGilGaladPaysForTheFallenFighter()
        {
            var game = new TestGame().Main();
            var (saga, ox, giant) = (game.Put(0, Real("Fall of Gil-galad")), game.Put(0, Named("Ox", 1, 1)), game.Put(1, Named("Giant", 5, 5)));
            Effects(game).AddCounters(saga.InstanceId, "lore", 2);
            Finish(game);
            Assert.That(Drawn(game, 0, () => GoToChapter(game, saga, 3, "Ox", "Giant")), Is.EqualTo(2));
            Assert.That((ox.Zone, giant.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        /// <summary>"Commander creatures you own have ...": also while somebody else controls one.</summary>
        [Test]
        public void BackgroundsGiveAbilitiesToCommanders()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Candlekeep Sage"));
                var leader = Leader(game, "Captain", 1);
                Assert.That(Drawn(game, 0, () => { Play(game, 0, leader, "C"); Finish(game); }), Is.EqualTo(1));
                Assert.That(Drawn(game, 0, () => Destroy(game, leader, "Command")), Is.EqualTo(1));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Agent of the Iron Throne"));
                Leader(game, "Captain", 1, ZoneType.Battlefield);
                Kill(game, game.Put(0, Bear), game.Put(0, Artifact("Relic")), game.Put(0, Forest), game.Put(1, Bear));
                Assert.That(Lost(game), Is.EqualTo("0 2 2 2"));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Inspiring Leader"));
                var leader = Leader(game, "Captain", 1, ZoneType.Battlefield);
                game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
                var elf = game.Named(0, "Elf")[0];
                Assert.That((elf.Power, leader.Power), Is.EqualTo((3, leader.Definition.Power == null ? 0 : int.Parse(leader.Definition.Power))));
                Take(game, 1, leader);
                game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
                Assert.That(elf.Power, Is.EqualTo(1), "The commander says \"creature tokens you control\", and somebody else controls it now.");
            }
        }

        /// <summary>"For each opponent who does, you gain protection from that player until your next turn."</summary>
        [Test]
        public void NobleHeritageProtectsFromThoseWhoTakeCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Noble Heritage"));
            var leader = Leader(game, "Captain", 1);
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(2, Named("Two", 1, 1)));
            Play(game, 0, leader, "C");
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else if (game.State.DecisionPlayerId == 2) game.Choose(game.Options.Count - 1);
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("One") || o.Contains("Captain"))));
            }
            Assert.That((Counters(leader), Counters(one), Counters(two)), Is.EqualTo((2, 2, 0)));
            var bolt = Instant("~ deals 3 damage to target player.", "{0}");
            HandOver(game, 2);
            game.Cast(2, bolt, "", At(0));
            game.ResolveStack();
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, game.Put(1, bolt, ZoneType.Hand).InstanceId, targets: new[] { At(0) }), "");
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }
        // ---------------------------------------------------------------- Abilities that cards only gain: whenever something happens

        /// <summary>The creature deals the damage, so its lifelink counts.</summary>
        [Test]
        public void BlackMagesRodLetsTheCreatureDealDamage()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Creature(1, 1, "Lifelink"));
            Equip(game, 0, Real("Black Mage's Rod"), ox);
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            game.Resolve(0, Bear, "GC");
            Assert.That((Lost(game), ox.Effective.HasType("Wizard"), ox.Power), Is.EqualTo(("-4 1 1 1", true, 2)));
        }

        /// <summary>"For the first time each turn" counts for each creature on its own.</summary>
        [Test]
        public void DannyPinkDrawsOnceForEachCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Danny Pink"));
            var (one, two) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)));
            int Put(CardInstance card, string type) => Drawn(game, 0, () => { Effects(game).AddCounters(card.InstanceId, type, 2); Finish(game); });
            Assert.That((Put(one, CounterType.PlusOnePlusOne), Put(one, "charge"), Put(two, "charge")), Is.EqualTo((1, 0, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(Put(one, "charge"), Is.EqualTo(1));
        }

        [Test]
        public void TefferisSpiritGrowsWithEachCard()
        {
            var game = new TestGame().Main();
            var teferi = game.Put(0, Real("Teferi, Temporal Pilgrim"));
            game.Use(0, teferi, "2:");
            Finish(game);
            var spirit = game.Named(0, "Spirit")[0];
            Effects(game).DrawCards(0, 2);
            Finish(game);
            Assert.That((spirit.Power, spirit.HasKeyword(Keyword.Vigilance), string.Concat(spirit.Effective.Colors)), Is.EqualTo((4, true, "U")));
        }

        /// <summary>A 2/2 green Bird that gets +1/+0 for each land that enters under its controller's control.</summary>
        [TestCase("Chocobo Racetrack")]
        [TestCase("Summon: Fat Chocobo")]
        [TestCase("Sidequest: Raise a Chocobo")]
        [TestCase("Gysahl Greens")]
        public void ChocobosRunFasterWithLands(string name)
        {
            var game = new TestGame().Main();
            if (name == "Gysahl Greens") game.Resolve(0, Real(name), "GC");
            else
            {
                var card = game.Cast(0, name.StartsWith("Sidequest") ? Two(name) : Real(name), "GGCCCC".Substring(0, name.StartsWith("Sidequest") ? 2 : name.StartsWith("Summon") ? 5 : 6));
                Finish(game);
            }
            if (name == "Chocobo Racetrack") PlayLand(game, game.Put(0, Forest, ZoneType.Hand));
            var bird = game.Named(0, "Bird")[0];
            Assert.That((bird.Power, bird.Toughness), Is.EqualTo((2, 2)));
            foreach (var player in new[] { 0, 1, 0 })
            {
                game.Resolve(0, Sorcery(player == 0 ? "Search your library for a basic land card, put it onto the battlefield tapped, then shuffle." : "Target opponent draws a card.", "{0}"), "", player == 0 ? new GameTarget[0] : new[] { At(1) });
                Finish(game);
            }
            Assert.That(bird.Power, Is.EqualTo(4));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(bird.Power, Is.EqualTo(2));
        }

        /// <summary>Prowess that others have because of a card, and prowess of tokens.</summary>
        [TestCase("Bria, Riptide Rogue")]
        [TestCase("Sokka, Tenacious Tactician")]
        [TestCase("Elemental Eruption")]
        [TestCase("Eris, Roar of the Storm")]
        public void GainedProwess(string name)
        {
            var game = new TestGame().Main();
            var ally = game.Put(0, Named("Ally", 1, 1, "Ally"));
            if (name == "Elemental Eruption") game.Resolve(0, Real(name), "RRCCCC");
            else game.Put(0, Real(name));
            if (name.StartsWith("Eris")) for (var i = 0; i < 2; i++) game.Resolve(0, Named("Ox" + i, 1, 1), "G");
            Finish(game);
            var creature = name.StartsWith("E") ? game.Named(0, "Dragon Elemental")[0] : ally;
            var before = creature.Power;
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That((creature.Power - before, before), Is.EqualTo((1, name.StartsWith("E") ? 4 : 1)));
            game.Resolve(0, Named("Wolf", 1, 1), "G");
            Finish(game);
            Assert.That(creature.Power - before, Is.EqualTo(1), "No creature spells.");
        }

        [Test]
        public void StrengthOfWillTurnsDamageIntoCounters()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 1, 1));
            game.Resolve(0, Real("Strength of Will"), "GC", On(ox));
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Instant("~ deals 3 damage to target creature.", "{0}"), "", On(ox));
                Finish(game);
            }
            Assert.That((ox.Zone, Counters(ox)), Is.EqualTo((ZoneType.Battlefield, 6)));
        }

        /// <summary>Only for Sliver creatures you control, and the controller of the hurt Sliver chooses.</summary>
        [Test]
        public void SpitefulSliverPaysDamageBack()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Spiteful Sliver"));
            var (mine, theirs) = (game.Put(0, Named("Mine", 5, 5, "Sliver")), game.Put(1, Named("Theirs", 5, 5, "Sliver")));
            foreach (var sliver in new[] { mine, theirs })
            {
                game.Cast(0, Instant("~ deals 3 damage to target creature.", "{0}"), "", On(sliver));
                Finish(game, "P2");
            }
            Assert.That(Lost(game), Is.EqualTo("0 0 3 0"));
        }

        /// <summary>"Whenever a creature with deathtouch blocks or becomes blocked by this creature, destroy that creature."</summary>
        [TestCase(true, "Deathtouch", ZoneType.Graveyard)]
        [TestCase(false, "Deathtouch", ZoneType.Graveyard)]
        [TestCase(true, "", ZoneType.Battlefield)]
        [TestCase(false, "", ZoneType.Battlefield)]
        public void MirrorShieldDestroysDeathtouch(bool isAttacking, string keyword, ZoneType end)
        {
            var game = new TestGame().Main();
            var (ox, snake) = (game.Put(0, Named("Ox", 0, 1)), game.Put(1, Creature(1, 5, keyword)));
            Equip(game, 0, Real("Mirror Shield"), ox);
            if (isAttacking) game.Fight(ox, At(1), snake);
            else
            {
                game.Main(1);
                game.Fight(snake, At(0), ox);
            }
            Finish(game);
            Assert.That((snake.Zone, ox.Zone, ox.HasKeyword(Keyword.Hexproof)), Is.EqualTo((end, ZoneType.Battlefield, true)));
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.DeclareBlockers), "Before any damage.");
        }

        /// <summary>"Whenever equipped creature blocks or becomes blocked by a creature, that creature loses all abilities until end of turn."</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void BarrowBladeSilencesWhoeverFightsItsCreature(bool isAttacking)
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Creature(1, 1, "Vigilance"));
            Equip(game, 0, Real("Barrow-Blade"), ox);
            var (one, two) = (game.Put(1, Creature(1, 5, "First strike")), game.Put(1, Creature(1, 5, "Lifelink")));
            if (isAttacking) game.Fight(ox, At(1), one, two);
            else
            {
                game.Main(1);
                game.Fight(one, At(0), ox);
            }
            Finish(game);
            Assert.That((one.HasKeyword(Keyword.FirstStrike), two.HasKeyword(Keyword.Lifelink), ox.HasKeyword(Keyword.Vigilance), ox.Power), Is.EqualTo((false, !isAttacking, true, 2)));
            GoTo(game, TurnStep.Upkeep, isAttacking ? 1 : 2);
            Assert.That(one.HasKeyword(Keyword.FirstStrike), Is.True);
        }

        [Test]
        public void UnctusLootsWhenOtherBlueCreaturesAreTapped()
        {
            var game = new TestGame().Main();
            var unctus = game.Put(0, Real("Unctus, Grand Metatect"));
            var (blue, green) = (game.Put(0, Colored("U")), game.Put(0, Colored("G")));
            int Tap(CardInstance card) => Drawn(game, 0, () => { Effects(game).SetTapped(card.InstanceId, true); Finish(game); });
            Assert.That((Tap(blue), Tap(green), Tap(unctus), game.Player(0).Graveyard.Count), Is.EqualTo((1, 0, 0, 1)));
            Spend(game, unctus, "Until end of turn", "U", On(green));
            Effects(game).SetTapped(green.InstanceId, false);
            Assert.That((Tap(green), green.Effective.HasType("Artifact"), green.Power), Is.EqualTo((1, true, 3)));
        }

        [Test]
        public void EternalThirstFeedsOnCreaturesOfOpponents()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 1, 1));
            Equip(game, 0, Real("Eternal Thirst"), ox);
            Kill(game, game.Put(1, Bear), game.Put(2, Bear), game.Put(0, Bear));
            Assert.That((Counters(ox), ox.HasKeyword(Keyword.Lifelink)), Is.EqualTo((2, true)));
        }

        /// <summary>The first one each turn is countered, also your own, and each creature has its own first time.</summary>
        [Test]
        public void KiraCountersTheFirstSpellForEachCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kira, Great Glass-Spinner"));
            var (one, two, theirs) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)), game.Put(1, Named("Theirs", 1, 1)));
            var growth = Instant("Put a +1/+1 counter on target creature.", "{0}");
            foreach (var target in new[] { one, one, two, theirs })
            {
                game.Cast(0, growth, "", On(target));
                Finish(game);
            }
            Assert.That((Counters(one), Counters(two), Counters(theirs)), Is.EqualTo((1, 0, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Put(1, Creature(1, 1, "{0}: Put a +1/+1 counter on target creature."));
            var user = game.Named(1, "Creature").FirstOrDefault() ?? game.Player(1).Battlefield.Last(c => c.IsCreature);
            game.Use(1, user, "", On(one));
            Finish(game);
            Assert.That(Counters(one), Is.EqualTo(1), "A new turn, and abilities as well.");
        }

        /// <summary>"Whenever you cast a noncreature spell and whenever you draw your third card each turn"</summary>
        [Test]
        public void AstrologiansPlanisphereGrowsInTwoWays()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 1, 1));
            Equip(game, 0, Real("Astrologian's Planisphere"), ox);
            // The first card of the turn was drawn already.
            var before = game.State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == 0);
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That((Counters(ox), ox.Effective.HasType("Wizard")), Is.EqualTo((1, true)));
            for (var i = before; i < 5; i++)
            {
                Effects(game).DrawCards(0, 1);
                Finish(game);
                Assert.That(Counters(ox), Is.EqualTo(i + 1 >= 3 ? 2 : 1));
            }
        }

        [Test]
        public void WildfireAwakenersElementalsBurnWhenTheyAreTapped()
        {
            var game = new TestGame().Main();
            var awakener = game.Put(0, Real("Wildfire Awakener"), ZoneType.Hand);
            game.GiveMana(0, "RWCCC");
            game.Submit(new CastSpell(0, awakener.InstanceId, x: 2));
            Finish(game);
            var elementals = game.Named(0, "Elemental");
            Assert.That(elementals.Count, Is.EqualTo(2));
            foreach (var elemental in elementals) elemental.SummoningSickness = false;
            game.Attack(elementals.Select(e => (e, At(1))).ToArray());
            Finish(game, "P2");
            Assert.That(Lost(game), Is.EqualTo("0 0 2 0"));
        }

        /// <summary>The Sliver itself enters, too.</summary>
        [Test]
        public void SliversThatDoSomethingAsTheyEnter()
        {
            {
                var game = new TestGame().Main();
                game.Resolve(0, Real("Lavabelly Sliver"), "RWC");
                Finish(game, "P1");
                game.Resolve(0, Named("Second", 1, 1, "Sliver"), "G");
                Finish(game, "P1");
                game.Resolve(0, Named("Ox", 1, 1), "G");
                Finish(game, "P1");
                Assert.That(Lost(game), Is.EqualTo("-2 2 0 0"));
            }
            {
                var game = new TestGame().Main();
                var regal = game.Cast(0, Real("Regal Sliver"), "WCCC");
                Finish(game);
                Assert.That((game.State.MonarchId, regal.Power), Is.EqualTo(((int?)0, 3)));
                var second = game.Cast(0, Named("Second", 1, 1, "Sliver"), "G");
                Finish(game);
                Assert.That((regal.Power, second.Power), Is.EqualTo((4, 2)));
            }
        }

        /// <summary>Extort for each creature: {W/B} for each of them.</summary>
        [Test]
        public void PontiffOfBlightLetsEveryCreatureExtort()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Pontiff of Blight"));
            for (var i = 0; i < 2; i++) game.Put(0, Named("Ox" + i, 1, 1));
            game.GiveMana(0, "WBW");
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Finish(game, "Pay", "Yes");
            Assert.That((Lost(game), game.Player(0).ManaPool.Total), Is.EqualTo(("-10 3 3 3", 0)));
        }
    }
}

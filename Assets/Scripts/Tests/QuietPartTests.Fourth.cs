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
    }
}

using System.Linq;
using System.Reflection;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // The last cards that say something no other card says in the same way, continued from SeldomSentencesTests.OddEnd.cs.
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition Giant => MockDecks.Card("Giant", "{4}{G}", "Creature — Giant", "Flying", 5, 5);

        // ---------------------------------------------------------------- Assimilation Aegis

        [Test]
        public void AssimilationAegisMakesACopyForAsLongAsItStaysAttached()
        {
            var game = Start();
            var (giant, bear, elf) = (game.Put(1, Giant), game.Put(0, TestGame.Bear), game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf")));
            AddCounters(game, giant, CounterType.PlusOnePlusOne, 1);
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 1);
            var aegis = game.Resolve(0, Real("Assimilation Aegis"), "CWU");
            game.Say("Giant");
            game.ResolveStack();
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));

            game.GiveMana(0, "CCCC");
            game.Use(0, aegis, "Equip", At(bear));
            game.ResolveStack();
            Assert.That((bear.Name, bear.Effective.Power, bear.HasKeyword(Keyword.Flying), Counters(bear), bear.ControllerId), Is.EqualTo(("Giant", (int?)6, true, 1, 0)), "Its own counter stays, and that of the exiled one is gone.");
            Assert.That(game.State.PendingTriggers, Is.Empty);

            game.Use(0, aegis, "Equip", At(elf));
            game.ResolveStack();
            Assert.That((bear.Name, bear.Effective.Power, elf.Name, elf.Effective.Power), Is.EqualTo(("Bear", (int?)3, "Giant", (int?)5)));

            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(aegis));
            Assert.That((elf.Name, giant.Zone, giant.ControllerId, Counters(giant)), Is.EqualTo(("Elf", ZoneType.Battlefield, 1, 0)));
        }

        [Test]
        public void AssimilationAegisDoesNothingWithoutACreatureCardOrWhenItIsNotAttachedAnyMore()
        {
            var game = Start();
            var living = game.Put(1, MockDecks.Card("Idol", "{2}", "Artifact", "{0}: This artifact becomes a 3/3 Golem artifact creature until end of turn."));
            var (bear, elf) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf")));
            PassTo(game, 1);
            game.Use(1, living, "becomes a 3/3");
            game.ResolveStack();
            var aegis = game.Resolve(0, Real("Assimilation Aegis"), "CWU");
            game.Say("Idol");
            game.ResolveStack();
            Assert.That(living.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "CC");
            game.Use(0, aegis, "Equip", At(bear));
            game.ResolveStack();
            Assert.That((aegis.AttachedToId, bear.Name), Is.EqualTo(((int?)bear.InstanceId, "Bear")), "It was only a creature on the battlefield.");

            // Now with a creature card, but the Equipment moves on while the ability waits.
            var second = Start();
            (bear, elf) = (second.Put(0, TestGame.Bear), second.Put(0, Creature("Elf", "{G}", 1, 1, "Elf")));
            second.Put(1, Giant);
            aegis = second.Resolve(0, Real("Assimilation Aegis"), "CWU");
            second.Say("Giant");
            second.ResolveStack();
            second.GiveMana(0, "CC");
            second.Use(0, aegis, "Equip", At(bear));
            second.PassAround();
            Assert.That((second.State.Stack.Count, bear.Name), Is.EqualTo((1, "Bear")));
            second.Engine.MoveCard(bear, ZoneType.Hand);
            second.ResolveStack();
            Assert.That((aegis.AttachedToId, elf.Name), Is.EqualTo(((int?)null, "Elf")));
        }

        [Test]
        public void AssimilationAegisAsksEachTimeWhichOfSeveralCardsItIs()
        {
            var game = Start();
            game.Put(0, Real("Panharmonicon"));
            var (giant, dwarf) = (game.Put(1, Giant), game.Put(2, Creature("Dwarf", "{R}", 1, 2, "Dwarf")));
            var (bear, elf) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf")));
            var aegis = game.Resolve(0, Real("Assimilation Aegis"), "CWU");
            game.Say("Giant");
            game.Say("Dwarf");
            game.ResolveStack();
            Assert.That((giant.Zone, dwarf.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "CCCC");
            game.Use(0, aegis, "Equip", At(bear));
            game.ResolveStack("Copy Dwarf");
            Assert.That((bear.Name, bear.Effective.Toughness), Is.EqualTo(("Dwarf", (int?)2)));
            game.Use(0, aegis, "Equip", At(elf));
            game.ResolveStack("Copy Giant");
            Assert.That((bear.Name, elf.Name), Is.EqualTo(("Bear", "Giant")));
        }

        [Test]
        public void ACopyUntilTheEndOfTheTurnEndsBelowTheOneOfTheAegis()
        {
            var game = Start();
            var mirror = game.Put(0, Real("Mirage Mirror"));
            var bear = game.Put(0, TestGame.Bear);
            game.Put(1, Giant);
            var aegis = game.Resolve(0, Real("Assimilation Aegis"), "CWU");
            game.Say("Giant");
            game.ResolveStack();
            game.GiveMana(0, "CCCC");
            game.Use(0, mirror, "becomes a copy", At(bear));
            game.ResolveStack();
            Assert.That(mirror.Name, Is.EqualTo("Bear"));
            game.Use(0, aegis, "Equip", At(mirror));
            game.ResolveStack();
            Assert.That(mirror.Name, Is.EqualTo("Giant"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((mirror.Name, aegis.AttachedToId), Is.EqualTo(("Giant", (int?)mirror.InstanceId)), "What began later does not end with the turn.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CC");
            game.Use(0, aegis, "Equip", At(bear));
            game.ResolveStack();
            Assert.That((mirror.Name, bear.Name), Is.EqualTo(("Mirage Mirror", "Giant")), "It is not the copy from two turns ago.");
        }

        // ---------------------------------------------------------------- Koh, the Face Stealer

        private static CardDefinition Monk => MockDecks.Card("Monk", "{R}", "Creature — Monk", "Flying\nProwess\nWard {2}\n{T}: Add {G}.\n{1}: This creature gets +0/+1 until end of turn.\nOther creatures you control get +1/+1.", 1, 1);

        [Test]
        public void KohHasTheAbilitiesOfTheCreatureThatWasChosenLast()
        {
            var game = Start();
            var (monk, bear) = (game.Put(0, Monk), game.Put(0, TestGame.Bear));
            var fan = game.Put(2, MockDecks.Card("Fan", "{B}", "Creature — Human", "Whenever a creature dies, you gain 1 life.", 1, 1));
            var koh = game.Resolve(0, Real("Koh, the Face Stealer"), "CCCCBB");
            Assert.That(game.Options, Does.Not.Contain("Koh, the Face Stealer"));
            game.Say("Monk");
            game.ResolveStack();
            Assert.That((monk.Zone, koh.Effective.Triggers.Count, koh.Effective.ManaOptions.Count), Is.EqualTo((ZoneType.Exile, 2, 0)), "Nothing is chosen yet.");

            var life = game.Player(0).Life;
            game.Use(0, koh, "Choose a creature card");
            game.ResolveStack();
            Assert.That((life - game.Player(0).Life, koh.Effective.ManaOptions.Count, koh.Effective.Activated.Count), Is.EqualTo((1, 1, 2)));
            Assert.That((koh.HasKeyword(Keyword.Flying), bear.Effective.Power, koh.Effective.Keywords.Count(k => k.StartsWith("Ward"))), Is.EqualTo((false, (int?)2, 1)), "Neither flying nor the bonus is an activated or triggered ability.");
            game.Resolve(0, Hymn, "W");
            Assert.That(koh.Effective.Power, Is.EqualTo((int?)7), "Prowess");

            game.Resolve(0, Murder, "B", At(fan));
            Finish(game, "Yes", "Exile");
            Assert.That(fan.Zone, Is.EqualTo(ZoneType.Exile));
            game.Use(0, koh, "Choose a creature card");
            game.ResolveStack("Fan");
            Assert.That((koh.Effective.ManaOptions.Count, koh.Effective.Triggers.Count, koh.Effective.Keywords.Count(k => k.StartsWith("Ward"))), Is.EqualTo((0, 3, 0)));
            life = game.Player(0).Life;
            game.Resolve(0, Murder, "B", At(bear));
            Finish(game, "No", "Leave", "Don't");
            Assert.That(game.Player(0).Life - life, Is.EqualTo(1));

            // It is only about the card in exile.
            game.Engine.MoveCard(fan, ZoneType.Graveyard);
            Assert.That(koh.Effective.Triggers.Count, Is.EqualTo(2));
        }

        [Test]
        public void KohDoesNotExileACardThatHasLeftTheGraveyard()
        {
            var game = Start();
            var koh = game.Put(0, Real("Koh, the Face Stealer"));
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Murder, "B", At(bear));
            game.PassAround();
            Assert.That((bear.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.Engine.MoveCard(bear, ZoneType.Hand);
            Finish(game, "Yes", "Exile");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            game.Use(0, koh, "Choose a creature card");
            game.ResolveStack();
            Assert.That(koh.NotedCard, Is.Null);
        }

        [Test]
        public void KohDoesNotMixUpWhatTheAbilitiesOfOthersHaveExiled()
        {
            var game = Start();
            var (hunter, bear) = (game.Put(1, Real("Fiend Hunter")), game.Put(2, TestGame.Bear));
            var koh = game.Resolve(0, Real("Koh, the Face Stealer"), "CCCCBB");
            game.Say("Fiend Hunter");
            game.ResolveStack();
            game.Resolve(0, Murder, "B", At(bear));
            Finish(game, "Yes", "Exile");
            game.Use(0, koh, "Choose a creature card");
            game.ResolveStack("Fiend Hunter");
            Assert.That(koh.Effective.Triggers.Count, Is.EqualTo(4));
            // "Return the exiled card" is only about what the first ability of that same card has exiled.
            game.Resolve(0, Murder, "B", At(koh));
            Finish(game);
            Assert.That((koh.Zone, hunter.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void AbilitiesOfTheChosenCardOnlyKnowWhatTheyExiledThemselves()
        {
            var game = Start();
            var broker = game.Put(1, MockDecks.Card("Broker", "{U}", "Creature — Human", "{T}: Exile target card from a graveyard.\n{1}: Return target card exiled with this creature to its owner's hand.", 1, 3));
            var tale = game.Put(2, Tale, ZoneType.Graveyard);
            var koh = game.Resolve(0, Real("Koh, the Face Stealer"), "CCCCBB");
            game.Say("Broker");
            game.ResolveStack();
            game.Use(0, koh, "Choose a creature card");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CC");
            Assert.That(CanUse(game, 0, koh, "Return target card"), Is.False, "Koh exiled the Broker with an ability of its own.");
            game.Use(0, koh, "Exile target card", At(tale));
            game.ResolveStack();
            Assert.That((tale.Zone, CanUse(game, 0, koh, "Return target card")), Is.EqualTo((ZoneType.Exile, true)));
            game.AssertRejected(new ActivateAbility(0, koh.InstanceId, koh.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Return target card")), targets: new[] { At(broker) }), "");
            game.Use(0, koh, "Return target card", At(tale));
            game.ResolveStack();
            Assert.That((tale.Zone, broker.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Exile)));

            // Koh can choose only among what its own abilities have exiled.
            Assert.That(OracleParser.FindExiledWith(game.State, koh).Select(c => c.Name), Is.EqualTo(new[] { "Broker" }));
        }

        [Test]
        public void ExertIsNoTriggeredAbilityThatKohCouldHave()
        {
            var game = Start();
            game.Put(1, MockDecks.Card("Runner", "{R}", "Creature — Cat", "You may exert this creature as it attacks. When you do, you gain 5 life.\nWhenever this creature attacks, you gain 1 life.", 1, 1));
            var koh = game.Resolve(0, Real("Koh, the Face Stealer"), "CCCCBB");
            game.Say("Runner");
            game.ResolveStack();
            game.Use(0, koh, "Choose a creature card");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var life = game.Player(0).Life;
            game.Attack((koh, At(1)));
            Finish(game, "Exert");
            Assert.That(game.Player(0).Life - life, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Elrond of the White Council

        [Test]
        public void ElrondTakesACreatureForEachFellowshipVoteAndThenGivesCounters()
        {
            var game = Start();
            var own = game.Put(0, TestGame.Bear);
            var (elf, dwarf, orc) = (game.Put(1, Creature("Elf", "{G}", 1, 1, "Elf")), game.Put(1, Creature("Dwarf", "{R}", 1, 2, "Dwarf")), game.Put(2, Creature("Orc", "{B}", 3, 3, "Orc")));
            var elrond = game.Resolve(0, Real("Elrond of the White Council"), "CCCGU");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Aid");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Fellowship");
            game.Say("Fellowship");
            Assert.That((game.State.PendingChoice.PlayerId, string.Join("|", game.Options)), Is.EqualTo((1, "Choose Elf|Choose Dwarf")));
            game.Say("Choose Dwarf");
            game.ResolveStack();
            Assert.That((elf.ControllerId, dwarf.ControllerId, orc.ControllerId), Is.EqualTo((1, 0, 0)), "The other player had only one creature to choose.");
            Assert.That((Counters(own), Counters(elrond), Counters(dwarf), Counters(orc), Counters(elf)), Is.EqualTo((1, 1, 1, 1, 0)), "One vote for aid, also for those that came just now.");

            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((CanAttack(game, dwarf, 1), CanAttack(game, dwarf, 2), CanAttack(game, orc, 1), CanAttack(game, orc, 2), CanAttack(game, own, 1)), Is.EqualTo((false, true, true, false, true)));
        }

        [Test]
        public void ElrondLetsTheSameCreatureBeChosenForSeveralVotes()
        {
            var game = Start(2);
            game.Put(1, MockDecks.Card("Envoy", "{W}", "Creature — Human", "While voting, you may vote an additional time.", 1, 4));
            var orc = game.Put(1, Creature("Orc", "{B}", 3, 3, "Orc"));
            game.Resolve(0, Real("Elrond of the White Council"), "CCCGU");
            game.PassAround();
            foreach (var vote in new[] { "Fellowship", "Fellowship", "Fellowship" }) game.Say(vote);
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "The only creature of the other player is Elrond itself.");
            game.Say("Choose Orc");
            Assert.That(game.Options.Count(), Is.EqualTo(2), "It is still there to be chosen.");
            game.Say("Choose Orc");
            game.ResolveStack();
            Assert.That((orc.ControllerId, Counters(orc), game.Named(1, "Envoy").Count), Is.EqualTo((0, 0, 1)));
        }

        // ---------------------------------------------------------------- Deification

        private static CardInstance EnterDeification(TestGame game, string type)
        {
            var deification = game.Cast(0, Real("Deification"), "CW");
            game.PassAround();
            Assert.That(game.Options.Count(), Is.EqualTo(87));
            game.Say(type);
            return game.State.GetCard(deification.InstanceId);
        }

        [Test]
        public void DeificationProtectsPlaneswalkersOfTheChosenType()
        {
            var game = Start();
            var (jace, garruk) = (game.Put(0, Walker()), game.Put(0, Walker("Garruk")));
            Assert.That(EnterDeification(game, "Jace").ChosenType, Is.EqualTo("Jace"));
            Assert.That((jace.HasKeyword(Keyword.Hexproof), garruk.HasKeyword(Keyword.Hexproof)), Is.EqualTo((true, false)));
            PassTo(game, 1);
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { At(jace) }), "");
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(garruk) }));
            game.ResolveStack();
            Assert.That(garruk.Loyalty, Is.EqualTo(1));

            // Without a creature they die like any other.
            var ogre = game.Put(1, MockDecks.Card("Ogre", "{R}", "Creature — Ogre", "Lifelink", 6, 6));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Fight(ogre, At(jace));
            game.PassAround();
            Assert.That(jace.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DeificationLeavesOneLoyaltyCounterWhileThereIsACreature()
        {
            var game = Start();
            var (jace, garruk, bear) = (game.Put(0, Walker()), game.Put(0, Walker("Garruk")), game.Put(0, TestGame.Bear));
            EnterDeification(game, "Jace");
            var (ogre, orc) = (game.Put(1, MockDecks.Card("Ogre", "{R}", "Creature — Ogre", "Lifelink", 6, 6)), game.Put(1, Creature("Orc", "{B}", 3, 3, "Orc")));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var life = game.Player(1).Life;
            // The last creature dies in the same moment.
            game.Attack((ogre, At(jace)), (orc, At(0)));
            game.PassAround();
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(bear.InstanceId, orc.InstanceId)));
            game.PassAround();
            Assert.That((jace.Zone, jace.Loyalty, game.Player(1).Life - life, bear.Zone), Is.EqualTo((ZoneType.Battlefield, 1, 6, ZoneType.Graveyard)), "All of the damage is dealt.");

            // The other planeswalker is of another type, and now there is no creature any more.
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((ogre, At(jace)), (orc, At(garruk)));
            game.PassAround();
            game.PassAround();
            Assert.That((jace.Zone, garruk.Loyalty), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        // ---------------------------------------------------------------- Night Shift of the Living Dead

        /// <summary>Turns the generator on until the next dice will show these numbers.</summary>
        private static void Load(TestGame game, int sides, params int[] wanted)
        {
            var field = typeof(DeterministicRandom).GetField("_state", BindingFlags.NonPublic | BindingFlags.Instance);
            for (var i = 0; i < 200000; i++)
            {
                var before = field.GetValue(game.State.Random);
                if (!wanted.All(n => game.State.Random.Next(sides) + 1 == n)) continue;
                field.SetValue(game.State.Random, before);
                return;
            }
            Assert.Fail("These numbers never came.");
        }

        private static CardDefinition Cup(int sides, int dice = 1) => MockDecks.Card("Cup", "{1}", "Artifact", dice == 1 ? $"{{0}}: Roll a d{sides}." : $"{{0}}: Roll two d{sides}. You gain life equal to the result.");

        [Test]
        public void NightShiftChangesOneResultEachTurn()
        {
            var game = Start();
            var cup = game.Put(0, Cup(6));
            game.Put(0, Real("Night Shift of the Living Dead"));
            game.Put(0, Real("Netherese Puzzle-Ward"));
            var box = game.Put(0, Real("Vexing Puzzlebox"));
            int Zombies() => game.Named(0, "Zombie Employee").Count;

            // Not paying does not use it up.
            Load(game, 6, 6);
            game.Use(0, cup, "Roll");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("you rolled 6"));
            Finish(game, "Don't pay");
            Assert.That((Zombies(), game.Player(0).Life, game.Player(0).Hand.Count, box.GetCounters("charge")), Is.EqualTo((1, 40, 1, 6)));

            Load(game, 6, 5);
            game.Use(0, cup, "Roll");
            game.PassAround();
            game.Say("Pay 1 life");
            Assert.That(string.Join("|", game.Options), Is.EqualTo("5 becomes 6|5 becomes 4"));
            game.Say("5 becomes 6");
            Finish(game);
            Assert.That((Zombies(), game.Player(0).Life, game.Player(0).Hand.Count, box.GetCounters("charge")), Is.EqualTo((2, 39, 1, 12)), "The die itself did not show its highest number.");

            Load(game, 6, 5);
            game.Use(0, cup, "Roll");
            game.PassAround();
            Finish(game);
            Assert.That((Zombies(), game.Player(0).Life), Is.EqualTo((2, 39)), "Only once each turn.");

            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var hand = game.Player(0).Hand.Count;
            PassTo(game, 0);
            Load(game, 6, 6);
            game.Use(0, cup, "Roll");
            game.PassAround();
            game.Say("Pay 1 life");
            game.Say("6 becomes 5");
            Finish(game);
            Assert.That((Zombies(), game.Player(0).Hand.Count - hand), Is.EqualTo((2, 1)), "It was a natural 6 all the same.");
        }

        [Test]
        public void NightShiftSeesAllDiceAndChangesOnlyOneOfThem()
        {
            var game = Start();
            var cup = game.Put(0, Cup(6, 2));
            game.Put(0, Real("Night Shift of the Living Dead"));
            game.Put(0, Real("Netherese Puzzle-Ward"));
            Load(game, 6, 6, 5);
            game.Use(0, cup, "Roll");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("you rolled 6, 5"));
            game.Say("Pay 1 life");
            Assert.That(string.Join("|", game.Options), Is.EqualTo("6 becomes 7|6 becomes 5|5 becomes 6|5 becomes 4"));
            game.Say("5 becomes 6");
            Finish(game);
            Assert.That((game.Named(0, "Zombie Employee").Count, game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((2, 1, 51)), "Each die sets off the ability by itself.");

            // Nobody else is asked, and it does not work for the dice of others.
            PassTo(game, 1);
            var other = game.Put(1, Cup(6));
            Load(game, 6, 6);
            game.Use(1, other, "Roll");
            Finish(game);
            Assert.That((game.Named(0, "Zombie Employee").Count, game.Player(1).Life), Is.EqualTo((2, 40)));
        }

        [Test]
        public void WhatIsAddedToADieBelongsToTheResult()
        {
            var game = Start();
            game.Put(0, Real("Night Shift of the Living Dead"));
            var box = game.Put(0, Real("Vexing Puzzlebox"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var angel = game.Cast(1, Angel, "CCCW");
            PassTo(game, 0);
            // 10 and the mana value of 4 are one less than what the second row needs.
            Load(game, 20, 10);
            game.Cast(0, Real("Gale's Redirection"), "CCCUU", At(angel));
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("you rolled 14"));
            game.Say("Pay 1 life");
            game.Say("14 becomes 15");
            Finish(game);
            Assert.That((angel.Zone, box.GetCounters("charge")), Is.EqualTo((ZoneType.Exile, 15)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanCast(game, 0, angel), Is.True, "It is free.");
        }

        [Test]
        public void NightShiftIsAlsoAskedDuringAManaAbility()
        {
            var game = Start();
            game.Put(0, Real("Night Shift of the Living Dead"));
            var box = game.Put(0, Real("Vexing Puzzlebox"));
            Load(game, 20, 5);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == box.InstanceId));
            game.Say("Pay 1 life");
            game.Say("5 becomes 6");
            Finish(game);
            Assert.That((box.GetCounters("charge"), game.Player(0).ManaPool.Total, game.Named(0, "Zombie Employee").Count), Is.EqualTo((6, 1, 1)));
        }

        // ---------------------------------------------------------------- Abstract Performance

        [Test]
        public void AbstractPerformanceHidesOnePile()
        {
            foreach (var takesOpen in new[] { true, false })
            {
                var game = Start();
                EmptyHands(game);
                // The first four from the top are the face-down pile.
                var hidden = new[] { Real("Lightning Bolt"), Island, Giant, Murder }.Select(d => game.PutOnTop(0, d)).ToList();
                var open = new[] { Hymn, Island, Monk, Bolt }.Select(d => game.PutOnTop(0, d)).ToList();
                foreach (var card in hidden) game.Engine.MoveCard(card, ZoneType.Library);
                game.Cast(0, Real("Abstract Performance"), "CCCCCU");
                game.PassAround();
                game.Say("P2");
                Assert.That((game.State.PendingChoice.PlayerId, hidden.All(o => o.IsHidden), hidden.Any(o => o.IsKnownTo(0) || o.IsKnownTo(2)), open.Any(o => o.IsHidden)), Is.EqualTo((2, true, false, false)));
                Assert.That(string.Join("|", game.Options), Is.EqualTo($"Face up: {string.Join(", ", open.Select(o => o.Name).Reverse())}|Face down: 4 cards"));
                game.Choose(takesOpen ? 0 : 1);
                var (lost, kept) = takesOpen ? (open, hidden) : (hidden, open);
                Assert.That((lost.All(o => o.Zone == ZoneType.Graveyard && !o.IsHidden), kept.All(o => o.Zone == ZoneType.Exile && o.IsKnownTo(0)), kept.Any(o => o.IsHidden && o.IsKnownTo(2))), Is.EqualTo((true, true, false)));
                // The creature can be cast in the middle of a sorcery, and what is left goes to the hand.
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
                var creature = kept.First(o => o.IsCreature);
                game.Say("Cast " + creature.Name);
                Assert.That((creature.Zone, kept.Count(o => o.Zone == ZoneType.Hand)), Is.EqualTo((ZoneType.Stack, 3)));
                Finish(game);
                Assert.That((creature.Zone, game.Player(0).Hand.Count, kept.Any(o => o.Zone == ZoneType.Exile)), Is.EqualTo((ZoneType.Battlefield, 3, false)));
                // Nobody else reads what was in the face-down pile.
                Assert.That(!takesOpen || game.Engine.Log.All(line => !line.Contains("Murder")), Is.True);
            }
        }

        [Test]
        public void AbstractPerformanceWithASmallLibrary()
        {
            foreach (var size in new[] { 0, 3, 6 })
            {
                var game = Start();
                EmptyHands(game);
                foreach (var card in game.Player(0).Library.Skip(size).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
                var library = game.Player(0).Library.ToList();
                game.Cast(0, Real("Abstract Performance"), "CCCCCU");
                game.PassAround();
                game.Say("P1");
                if (size > 0)
                {
                    Assert.That(game.Options[0], Is.EqualTo("Face down: " + (size == 3 ? "3 cards" : "4 cards")));
                    Assert.That(game.Options[1], Does.StartWith("Face up: " + (size == 3 ? "no cards" : library[4].Name)));
                    game.Choose(0);
                }
                Finish(game, "Cast nothing");
                Assert.That((library.Take(4).All(o => o.Zone == ZoneType.Graveyard), library.Skip(4).All(o => o.Zone == ZoneType.Hand), game.Player(0).Library.Count), Is.EqualTo((true, true, 0)));
                Assert.That(game.Player(0).HasLost, Is.False, "Nothing was drawn.");
            }
        }

        // ---------------------------------------------------------------- Volo, Itinerant Scholar

        [Test]
        public void VoloFillsAJournal()
        {
            var game = Start();
            EmptyHands(game);
            game.Resolve(0, Real("Volo, Itinerant Scholar"), "CCU");
            Finish(game);
            var volo = game.Named(0, "Volo, Itinerant Scholar").Single();
            var journal = game.Named(0, "Volo's Journal").Single();
            Assert.That((journal.IsToken, journal.Effective.HasType("Legendary"), journal.Effective.HasType("Book"), journal.Effective.HasType("Artifact"), journal.IsCreature, journal.Effective.Colors.Any(), journal.HasKeyword(Keyword.Hexproof)),
                Is.EqualTo((true, true, true, true, false, false, true)));
            volo.SummoningSickness = false;

            // Two types, and one of them is noted each time.
            var wizard = Creature("Reader", "{U}", 1, 1, "Human Wizard");
            game.Cast(0, wizard, "U");
            game.PassAround();
            Assert.That(string.Join("|", game.Options.OrderBy(o => o)), Is.EqualTo("Human|Wizard"));
            game.Say("Wizard");
            Finish(game);
            Assert.That(string.Join(",", journal.NotedWords), Is.EqualTo("Wizard"));
            game.Cast(0, wizard, "U");
            Finish(game);
            Assert.That(string.Join(",", journal.NotedWords), Is.EqualTo("Wizard,Human"), "Only one was left.");
            game.Cast(0, wizard, "U");
            Finish(game);
            Assert.That(journal.NotedWords.Count, Is.EqualTo(2));

            // The spell may be countered in the meantime, and the types still are what they were.
            var bear = game.Cast(0, Creature("Bear", "{G}", 2, 2, "Bear"), "G");
            game.Pass();
            game.Cast(1, No, "U", GameTarget.Card(bear.InstanceId));
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game);
            Assert.That(string.Join(",", journal.NotedWords), Is.EqualTo("Wizard,Human,Bear"));

            // Spells of others and other spells note nothing.
            game.Resolve(0, Hymn, "W");
            Assert.That(CardNotes.Get(game.State, journal, 0), Does.Contain("noted Wizard, Human, Bear"));

            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "CC");
            game.Use(0, volo, "Draw a card for each");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, volo.IsTapped), Is.EqualTo((3, true)));
        }

        [Test]
        public void VoloAsksWhichTypeAChangelingNotes()
        {
            var game = Start();
            var early = game.Put(0, Real("Volo, Itinerant Scholar"));
            game.GiveMana(0, "CC");
            Assert.That(CanUse(game, 0, early, "Draw a card for each"), Is.False, "There is no Journal to target.");
            game.Engine.MoveCard(early, ZoneType.Exile);
            game.Resolve(0, Real("Volo, Itinerant Scholar"), "CCU");
            Finish(game);
            game.Cast(0, MockDecks.Card("Shape", "{G}", "Creature — Shapeshifter", "Changeling", 1, 1), "G");
            Finish(game);
            Assert.That(game.Named(0, "Volo's Journal").Single().NotedWords.Count, Is.EqualTo(1));
            var journal = game.Named(0, "Volo's Journal").Single();
            game.Cast(0, MockDecks.Card("Shape", "{G}", "Creature — Shapeshifter", "Changeling", 1, 1), "G");
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(Subtypes.CreatureTypes.Count - 1));
            game.Say("Elf");
            Finish(game);
            Assert.That(journal.NotedWords.Last(), Is.EqualTo("Elf"));

            // Another Journal is a new one, and the old one goes, because it is legendary.
            game.Resolve(0, MockDecks.Card("Twin", "{G}", "Sorcery", "Create a token that's a copy of target artifact you control."), "G", At(journal));
            Finish(game);
            Assert.That(game.Named(0, "Volo's Journal").Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Garth One-Eye

        [Test]
        public void GarthCastsFamousCards()
        {
            var game = Start();
            EmptyHands(game);
            var garth = game.Put(0, Real("Garth One-Eye"));
            void Choose(string name)
            {
                garth.IsTapped = false;
                game.Use(0, garth, "Choose a card name");
                game.PassAround();
                game.Say(game.Options.Single(o => o.StartsWith(name)));
            }

            // The Lotus costs nothing and becomes a token that was not created. Its mana can pay for the next one.
            Choose("Black Lotus");
            game.Say("Cast Black Lotus");
            Finish(game);
            var lotus = game.Named(0, "Black Lotus").Single();
            Assert.That((lotus.IsToken, game.State.History.Any(e => e.Type == TriggerType.TokenCreated), garth.NotedWords.Single()), Is.EqualTo((true, false, "Black Lotus")));

            // A sorcery in the middle of an ability, with X.
            game.GiveMana(0, "UUCC");
            Choose("Braingeyser");
            game.Say("Cast Braingeyser");
            while (game.State.PendingChoice?.Type == ChoiceType.X || game.State.PendingChoice?.Type == ChoiceType.Target) game.Say(game.State.PendingChoice.Type == ChoiceType.X ? "2" : "P0");
            Assert.That(game.State.Stack.Single().CastFrom, Is.EqualTo(ZoneType.Outside), "It is not cast from exile.");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.State.Cards.Any(o => o.Name == "Braingeyser" && !o.HasLeftGame)), Is.EqualTo((2, false)));

            // Not casting it uses the name up all the same.
            game.Put(1, Giant);
            game.GiveMana(0, "BC");
            Choose("Terror");
            game.Say("Cast nothing");
            Finish(game);
            Assert.That((game.Named(1, "Giant").Count, game.State.Cards.Any(o => o.Name == "Terror" && !o.HasLeftGame)), Is.EqualTo((1, false)));
            Assert.That(CardNotes.Get(game.State, garth, 0), Does.Contain("already chose Black Lotus, Braingeyser, Terror"));

            // What cannot be paid is not offered, and a name has to be chosen anyway.
            garth.IsTapped = false;
            game.Use(0, garth, "Choose a card name");
            game.PassAround();
            Assert.That(string.Join("|", game.Options), Is.EqualTo("Disenchant {1}{W}|Shivan Dragon {4}{R}{R}|Regrowth {1}{G}"));
            game.Say("Shivan Dragon {4}{R}{R}");
            Finish(game);
            Assert.That(game.Named(0, "Shivan Dragon").Count, Is.EqualTo(0));

            // Another player who controls it goes on with the same names, and with none left it does nothing.
            game.Put(0, Hymn, ZoneType.Graveyard);
            game.GiveMana(0, "GC");
            Choose("Regrowth");
            game.Say("Cast Regrowth");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(o => o.Name == Hymn.Name), Is.EqualTo(1));
            Choose("Disenchant");
            Finish(game);
            garth.IsTapped = false;
            game.Use(0, garth, "Choose a card name");
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, garth.NotedWords.Count), Is.EqualTo((true, 6)));

            // It forgets them when it leaves the battlefield.
            game.Engine.MoveCard(garth, ZoneType.Hand);
            Assert.That(garth.NotedWords, Is.Empty);
        }

        [Test]
        public void GarthMakesADragonOnlyForWhoControlsHim()
        {
            var game = Start();
            var garth = game.Put(0, Real("Garth One-Eye"));
            var twin = game.Put(1, Real("Garth One-Eye"));
            game.GiveMana(0, "RRCCCC");
            game.Use(0, garth, "Choose a card name");
            game.PassAround();
            game.Say("Shivan Dragon {4}{R}{R}");
            game.Say("Cast Shivan Dragon");
            Assert.That((game.State.Stack.Single().ControllerId, twin.NotedWords.Count), Is.EqualTo((0, 0)));
            Finish(game);
            var dragon = game.Named(0, "Shivan Dragon").Single();
            Assert.That((dragon.IsToken, dragon.Power, dragon.HasKeyword(Keyword.Flying)), Is.EqualTo((true, 5, true)));
            game.GiveMana(0, "R");
            game.Use(0, dragon, "+1/+0");
            game.PassAround();
            Assert.That(dragon.Power, Is.EqualTo(6));

            // Nobody may cast anything from outside the game now.
            PassTo(game, 1);
            game.Put(0, MockDecks.Card("Judge", "{W}", "Creature — Human", "Your opponents can't cast spells from anywhere other than their hands.", 1, 1));
            twin.SummoningSickness = false;
            game.Use(1, twin, "Choose a card name");
            game.PassAround();
            game.Say("Black Lotus {0}");
            Finish(game);
            Assert.That((game.Named(1, "Black Lotus").Count, twin.NotedWords.Single()), Is.EqualTo((0, "Black Lotus")));
        }
    }
}

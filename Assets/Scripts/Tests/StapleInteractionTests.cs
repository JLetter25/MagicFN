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
    /// <summary>What happens when often played Commander cards meet each other, as judges would answer it.</summary>
    public sealed class StapleInteractionTests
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

        /// <summary>Lets everything resolve. Each question gets the first of these words that one of its answers contains, or else its first answer.</summary>
        private static void Finish(TestGame game, params string[] wanted)
        {
            game.Notice();
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null)
                {
                    game.ResolveStack();
                    continue;
                }
                var options = game.Options;
                game.Choose(System.Math.Max(0, wanted.Select(w => options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
            }
        }

        /// <summary>The others pass until this player may act.</summary>
        private static void HandOver(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static void EmptyHand(TestGame game, int player) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);

        private static bool CanUse(TestGame game, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId);

        private static void Kill(TestGame game, params CardInstance[] cards)
        {
            Effects(game).Destroy(cards.Select(c => c.InstanceId).ToList());
            Finish(game);
        }

        /// <summary>Goes on until this turn and step, and answers everything with its first answer.</summary>
        private static void GoTo(TestGame game, TurnStep step, int player)
        {
            for (var i = 0; i < 200 && !game.State.IsGameOver && !(game.State.Step == step && game.State.ActivePlayerId == player && game.State.Stack.Count == 0 && game.State.PendingChoice == null); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else if (game.State.Decision == DecisionType.Priority) game.Pass();
                else game.AdvanceTo(step, player);
            }
        }

        private static bool IsAttacking(TestGame game, CardInstance card) => game.State.Combat.Attackers.Any(a => a.CardId == card.InstanceId);

        /// <summary>A player gets control of a permanent for as long as an Aura is there.</summary>
        private static void Take(TestGame game, int player, CardInstance card)
        {
            Effects(game).Attach(game.Put(player, Aura("Enchant permanent\nYou control enchanted permanent.")).InstanceId, card.InstanceId);
            game.Notice();
        }

        /// <summary>Answers all questions, before anything else resolves.</summary>
        private static void Answer(TestGame game, params string[] wanted)
        {
            for (var i = 0; i < 30 && game.State.PendingChoice != null; i++)
            {
                var options = game.Options;
                game.Choose(System.Math.Max(0, wanted.Select(w => options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
            }
        }

        /// <summary>A player casts a free instant, so that whatever counts spells sees one.</summary>
        private static TestGame CastFree(TestGame game, int player)
        {
            HandOver(game, player);
            game.Cast(player, Instant("You gain 1 life.", "{0}"), "");
            return game;
        }

        /// <summary>Answers until nobody is asked any more, and checks before each answer that nothing has happened yet.</summary>
        private static string AnswerFirst(TestGame game, System.Func<bool> isUntouched, params string[] wanted)
        {
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                Assert.That(isUntouched(), Is.True, "Nothing happens before everybody has chosen.");
                if (asked.Count == 0 || asked[asked.Count - 1] != game.State.DecisionPlayerId) asked.Add(game.State.DecisionPlayerId);
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => wanted.Any(o.Contains))));
            }
            return string.Join(",", asked);
        }

        /// <summary>A player casts a real card from a hand or another place, with these choices.</summary>
        private static CardInstance Play(TestGame game, int player, CardInstance card, string mana, string option = null, int? x = null, params GameTarget[] targets)
        {
            game.GiveMana(player, mana);
            HandOver(game, player);
            game.Submit(new CastSpell(player, card.InstanceId, 0, targets, option: option, x: x));
            return card;
        }

        private static CardInstance Play(TestGame game, int player, string name, string mana, string option = null, int? x = null, params GameTarget[] targets) =>
            Play(game, player, game.Put(player, Real(name), ZoneType.Hand), mana, option, x, targets);

        private static int Tokens(TestGame game, int player, string name = null) => game.Player(player).Battlefield.Count(c => c.IsToken && (name == null || c.Name == name));

        private static void FillHand(TestGame game, int player, int cards)
        {
            EmptyHand(game, player);
            for (var i = 0; i < cards; i++) game.Put(player, Forest, ZoneType.Hand);
        }

        private static void ClearLibrary(TestGame game, int player, int leave = 0) =>
            Effects(game).MoveCards(game.Player(player).Library.Skip(leave).Select(c => c.InstanceId).ToList(), ZoneType.Exile);

        // ---------------------------------------------------------------- What spells cost, and from where they are cast

        [Test]
        public void TrinisphereCountsForEveryWayToCast()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Trinisphere"));
            var commander = game.Put(0, Named("Boss", 2, 2), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "CG");
            game.AssertRejected(new CastSpell(0, commander.InstanceId), "");
            Play(game, 0, commander, "C");
            Finish(game);
            Assert.That((commander.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)), "One mana costs three.");

            Kill(game, commander);
            Finish(game);
            Effects(game).MoveCards(new[] { commander.InstanceId }, ZoneType.Command);
            Play(game, 0, commander, "CCG");
            Finish(game);
            Assert.That((commander.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)), "The tax makes it cost three already.");

            var spell = game.Cast(0, Real("Lightning Bolt"), "RCC", At(1));
            game.Put(1, Real("Counterspell"), ZoneType.Hand);
            HandOver(game, 1);
            var force = game.Put(1, Real("Force of Will"), ZoneType.Hand);
            game.GiveMana(1, "CC");
            game.AssertRejected(new CastSpell(1, force.InstanceId, 0, new[] { On(spell) }, option: "Alternative cost"), "");
            game.GiveMana(1, "C");
            game.Submit(new CastSpell(1, force.InstanceId, 0, new[] { On(spell) }, option: "Alternative cost"));
            Finish(game);
            Assert.That((spell.Zone, game.Player(1).Life, game.Player(1).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 39, 0)));
        }

        [Test]
        public void DrannithMagistrateKeepsCommandersInTheCommandZone()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Drannith Magistrate"));
            var commander = game.Put(0, Named("Boss", 2, 2), ZoneType.Command, isCommander: true);
            var looting = game.Put(0, Real("Faithless Looting"), ZoneType.Graveyard);
            game.GiveMana(0, "RRRGG");
            game.AssertRejected(new CastSpell(0, commander.InstanceId), "");
            game.AssertRejected(new CastSpell(0, looting.InstanceId, option: "Flashback"), "");
            var bear = game.Resolve(0, Bear, "");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void OmniscienceIsOnlyForTheHandAndXIsZero()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Omniscience"));
            var commander = game.Put(0, Named("Boss", 2, 2), ZoneType.Command, isCommander: true);
            game.AssertRejected(new CastSpell(0, commander.InstanceId), "");
            var ballista = game.Put(0, Real("Walking Ballista"), ZoneType.Hand);
            game.Submit(new CastSpell(0, ballista.InstanceId));
            game.Choose(ChoiceType.CastingOption, "Without paying its mana cost");
            if (game.State.PendingChoice != null) Assert.That(game.Options, Is.EqualTo(new[] { "X = 0" }));
            Finish(game);
            Assert.That(ballista.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void RuleOfLawStopsWhatCascadeFinds()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Rule of Law"));
            game.PutOnTop(0, Instant("You gain 5 life.", "{1}"));
            var elf = game.Cast(0, Real("Bloodbraid Elf"), "RGCC");
            Finish(game, "Cast");
            Assert.That((elf.Zone, game.Player(0).Life, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Battlefield, 40, 0)));
        }

        [Test]
        public void TeferiTimeRavelerStopsWhatCascadeFindsForHisOpponents()
        {
            foreach (var teferi in new[] { 0, 1 })
            {
                var game = new TestGame(2).Main();
                game.Put(teferi, Real("Teferi, Time Raveler"));
                game.PutOnTop(0, Sorcery("You gain 5 life.", "{1}"));
                game.Cast(0, Real("Bloodbraid Elf"), "RGCC");
                Finish(game, "Cast");
                Assert.That(game.Player(0).Life, Is.EqualTo(teferi == 0 ? 45 : 40), "While something resolves nobody could cast a sorcery.");
            }
        }

        [Test]
        public void ChaliceOfTheVoidCountsX()
        {
            var game = new TestGame(2).Main();
            var chalice = Play(game, 1 - 1, "Chalice of the Void", "CCCC", x: 2);
            Finish(game);
            Assert.That(chalice.GetCounters("charge"), Is.EqualTo(2));
            var small = Play(game, 0, "Walking Ballista", "CC", x: 1);
            Finish(game);
            var large = Play(game, 0, "Walking Ballista", "CCCC", x: 2);
            Finish(game);
            Assert.That((small.Zone, large.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)), "Two times X, so 2 and 4.");
        }

        [Test]
        public void VexingBaubleCountersWhatWasFree()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Vexing Bauble"));
            game.Put(0, Named("Boss", 2, 2), isCommander: true);
            var bolt = game.Cast(0, Real("Lightning Bolt"), "R", At(1));
            HandOver(game, 0);
            var free = Play(game, 0, "Fierce Guardianship", "", "Without paying its mana cost", null, On(bolt));
            Finish(game);
            Assert.That((free.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 37)));
            bolt = game.Cast(0, Real("Lightning Bolt"), "R", At(1));
            Play(game, 0, "Fierce Guardianship", "UCC", "Normally", null, On(bolt));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "This time the bolt was countered.");
        }

        [Test]
        public void BolasCitadelWantsLifeForTheManaValueAndXIsZero()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Bolas's Citadel"));
            game.Put(1, Real("Trinisphere"));
            var top = game.PutOnTop(0, Creature(5, 5, "", "Beast"));
            var rift = game.PutOnTop(0, Real("Cyclonic Rift"));
            var victim = game.Put(1, Creature(3, 3));
            game.GiveMana(0, "CC");
            game.AssertRejected(new CastSpell(0, rift.InstanceId, targets: new[] { On(victim) }), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, rift.InstanceId, targets: new[] { On(victim) }));
            Finish(game);
            Assert.That((victim.Zone, game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 38, 0)));
            Assert.That(game.Player(0).Library[0], Is.SameAs(top));
        }

        [Test]
        public void GrandAbolisherAlsoStopsTheManaOfTreasures()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Grand Abolisher"));
            var ring = game.Put(1, Real("Sol Ring"));
            var land = game.Put(1, Forest);
            var counter = game.Put(1, Real("Counterspell"), ZoneType.Hand);
            game.GiveMana(1, "UU");
            var bolt = game.Cast(0, Real("Lightning Bolt"), "R", At(1));
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, counter.InstanceId, targets: new[] { On(bolt) }), "");
            game.Submit(new TapForMana(1, land.InstanceId));
            game.AssertRejected(new TapForMana(1, ring.InstanceId), "");
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Submit(new TapForMana(1, ring.InstanceId));
            Assert.That(ring.IsTapped, Is.True);
        }

        // ---------------------------------------------------------------- What enters

        [Test]
        public void GrafdiggersCageLeavesWhatChordOfCallingFindsInTheLibrary()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Grafdigger's Cage"));
            var witness = game.PutOnTop(0, Real("Eternal Witness"));
            Play(game, 0, "Chord of Calling", "GGGCCC", x: 3);
            Finish(game, "Find Eternal");
            Assert.That(witness.Zone, Is.EqualTo(ZoneType.Library));
            var dead = game.Put(1, Named("Big One", 4, 4), ZoneType.Graveyard);
            Play(game, 0, "Reanimate", "B", null, null, On(dead));
            Finish(game);
            Assert.That((dead.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 39)), "It costs {G}, so one life.");
        }

        [Test]
        public void ContainmentPriestExilesWhatWasNotCast()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Containment Priest"));
            var dead = game.Put(1, Named("Big One", 4, 4), ZoneType.Graveyard);
            Play(game, 0, "Reanimate", "B", null, null, On(dead));
            Finish(game);
            Assert.That((dead.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 39)));
            var bear = game.Put(0, Bear);
            var guardian = Play(game, 0, "Felidar Guardian", "WCCC");
            Finish(game, "Bear", "Yes");
            Assert.That((guardian.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            var kiki = game.Put(0, Real("Kiki-Jiki, Mirror Breaker"));
            game.Use(0, kiki, "Create a token", On(guardian));
            Finish(game, "No target");
            Assert.That(Tokens(game, 0), Is.EqualTo(1), "Tokens may enter.");
        }

        [Test]
        public void TorporOrbLeavesNothingForPanharmonicon()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Panharmonicon"));
            FillHand(game, 0, 0);
            Play(game, 0, "Mulldrifter", "UCCCC", "Normally");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(4));
            game.Put(1, Real("Torpor Orb"));
            Play(game, 0, "Mulldrifter", "UCCCC", "Normally");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(4));
        }

        [Test]
        public void HardenedScalesAddNothingToNoCounters()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Hardened Scales"));
            var none = Play(game, 0, "Walking Ballista", "", x: 0);
            Finish(game);
            var one = Play(game, 0, "Walking Ballista", "CC", x: 1);
            Finish(game);
            Assert.That((none.Zone, Counters(one)), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void ReanimateCountsNoXAndTheCreatureStillDies()
        {
            var game = new TestGame(2).Main();
            var ballista = game.Put(0, Real("Walking Ballista"), ZoneType.Graveyard);
            Play(game, 0, "Reanimate", "B", null, null, On(ballista));
            Finish(game);
            Assert.That((ballista.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [Test]
        public void AnimateDeadCannotHoldACreatureWithProtectionFromBlack()
        {
            var game = new TestGame(2).Main();
            var guide = game.Put(0, Real("Karmic Guide"), ZoneType.Graveyard);
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            var aura = Play(game, 0, "Animate Dead", "BC", null, null, On(guide));
            Finish(game, "Bear");
            Assert.That((guide.Zone, aura.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)), "The guide still brings back another creature.");
        }

        [Test]
        public void LivingDeathExchangesCreaturesAtOnce()
        {
            var game = new TestGame(2).Main();
            var artist = game.Put(0, Real("Blood Artist"));
            var mine = game.Put(0, Bear);
            var theirs = game.Put(1, Creature(3, 3));
            var queen = game.Put(1, Real("Hornet Queen"), ZoneType.Graveyard);
            var guide = game.Put(0, Real("Eternal Witness"), ZoneType.Graveyard);
            Play(game, 0, "Living Death", "BBCCC");
            Finish(game, "P1", "Living");
            Assert.That((artist.Zone, mine.Zone, theirs.Zone, queen.Zone, guide.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That((game.Player(0).Life, game.Player(1).Life, Tokens(game, 1)), Is.EqualTo((43, 37, 4)), "The artist sees itself and the two others die.");
        }

        [Test]
        public void SneakAttackPutsBlightsteelColossusBackIntoTheLibrary()
        {
            var game = new TestGame(2).Main();
            var attack = game.Put(0, Real("Sneak Attack"));
            var colossus = game.Put(0, Real("Blightsteel Colossus"), ZoneType.Hand);
            game.GiveMana(0, "R");
            game.Use(0, attack, "put a creature card");
            Finish(game, "Yes", "Blightsteel");
            game.Attack((colossus, At(1)));
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)), "Eleven poison counters are enough.");

            game = new TestGame(3).Main();
            attack = game.Put(0, Real("Sneak Attack"));
            colossus = game.Put(0, Real("Blightsteel Colossus"), ZoneType.Hand);
            game.GiveMana(0, "R");
            game.Use(0, attack, "put a creature card");
            Finish(game, "Yes", "Blightsteel");
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((colossus.Zone, game.Player(0).Graveyard.Contains(colossus)), Is.EqualTo((ZoneType.Library, false)));
        }

        [Test]
        public void TheManaValueOfAReturnedCardIsThatInTheGraveyard()
        {
            // Rulings: the mana value of the card in the graveyard, and the toughness of the creature on the battlefield.
            var game = new TestGame(2).Main();
            game.Put(1, Bear);
            var clone = game.Put(0, Real("Clone"), ZoneType.Graveyard);
            Play(game, 0, "Reanimate", "B", null, null, On(clone));
            Finish(game, "Bear");
            Assert.That((clone.Name, clone.ManaValue, game.Player(0).Life), Is.EqualTo((Bear.Name, 2, 36)));
        }

        [Test]
        public void ClericClassCountsTheToughnessOnTheBattlefield()
        {
            var game = new TestGame(2).Main();
            var cleric = game.Put(0, Real("Cleric Class"));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Real("Glorious Anthem"));
            game.GiveMana(0, "WCCCWCCCC");
            game.Use(0, cleric, "Level 2");
            Finish(game);
            game.Use(0, cleric, "Level 3");
            Finish(game, "Bear");
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 44)), "Toughness 3, and 1 more for the first level.");
        }

        // ---------------------------------------------------------------- Famous combos

        private static CardInstance Equip(TestGame game, int player, CardDefinition equipment, CardInstance creature)
        {
            var card = game.Put(player, equipment);
            Effects(game).Attach(card.InstanceId, creature.InstanceId);
            return card;
        }

        /// <summary>Resolves abilities that set each other off, until the game is over. Every question gets its first answer.</summary>
        private static void RunOn(TestGame game, int most = 2000)
        {
            game.Notice();
            for (var i = 0; i < most && !game.State.IsGameOver && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.PassAround();
            }
        }

        [Test]
        public void ASharpshooterWithACollarShootsEveryCreature()
        {
            var game = new TestGame(2).Main();
            var goblin = game.Put(0, Real("Goblin Sharpshooter"));
            Equip(game, 0, Real("Basilisk Collar"), goblin);
            for (var i = 0; i < 3; i++)
            {
                var giant = game.Put(1, Named("Giant", 5, 5));
                game.Use(0, goblin, "1 damage", On(giant));
                Finish(game);
                Assert.That((giant.Zone, goblin.IsTapped), Is.EqualTo((ZoneType.Graveyard, false)));
            }
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void SplinterTwinOnACreatureThatUntapsItself()
        {
            var game = new TestGame(2).Main();
            var pest = game.Put(0, Creature(2, 1, "Flash\nFlying\nWhen this creature enters, you may tap or untap target permanent."));
            Effects(game).Attach(game.Put(0, Real("Splinter Twin")).InstanceId, pest.InstanceId);
            game.Notice();
            for (var i = 0; i < 4; i++)
            {
                game.Use(0, pest, "Create a token");
                Finish(game, "Yes", "Beast (P0)", "Untap", "untap");
                Assert.That(pest.IsTapped, Is.False, "Round " + i);
            }
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(t => t.HasKeyword(Keyword.Haste)), pest.HasKeyword(Keyword.Haste)), Is.EqualTo((4, true, false)));
            game.Attack(tokens.Select(t => (t, At(1))).ToArray());
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(32));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(Tokens(game, 0), Is.Zero);
        }

        [Test]
        public void KikiJikiWithACreatureThatUntapsHim()
        {
            var game = new TestGame(2).Main();
            var kiki = game.Put(0, Real("Kiki-Jiki, Mirror Breaker"));
            var conscripts = game.Put(0, Real("Zealous Conscripts"));
            for (var i = 0; i < 3; i++)
            {
                game.Use(0, kiki, "Create a token", On(conscripts));
                Finish(game, "Kiki-Jiki");
                Assert.That((kiki.IsTapped, kiki.ControllerId), Is.EqualTo((false, 0)));
            }
            Assert.That(Tokens(game, 0, "Zealous Conscripts"), Is.EqualTo(3));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((Tokens(game, 0), kiki.ControllerId), Is.EqualTo((0, 0)));
        }

        [Test]
        public void KarmicGuideAndReveillarkBringEachOtherBack()
        {
            var game = new TestGame(2).Main();
            var seer = game.Put(0, Real("Viscera Seer"));
            var lark = game.Put(0, Real("Reveillark"));
            var guide = game.Put(0, Real("Karmic Guide"), ZoneType.Graveyard);
            var artist = game.Put(0, Real("Blood Artist"));
            void Sacrifice(CardInstance card)
            {
                game.Submit(new ActivateAbility(0, seer.InstanceId, 0));
                Answer(game, card.Name, "P1");
            }
            for (var i = 0; i < 2; i++)
            {
                Sacrifice(lark);
                Finish(game, "Reveillark", "Karmic Guide", "P1");
                Assert.That((lark.Zone, guide.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)), "Round " + i);
                Sacrifice(guide);
                Finish(game, "P1");
            }
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((36, 44)), "Four creatures have died.");
        }

        [Test]
        public void TriskelionUnderMikaeusComesBackWithoutLimit()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Mikaeus, the Unhallowed"));
            var triskelion = Play(game, 0, "Triskelion", "CCCCCC");
            Finish(game);
            Assert.That((triskelion.Power, Counters(triskelion)), Is.EqualTo((5, 3)));
            for (var i = 0; i < 3; i++)
            {
                game.Use(0, triskelion, "1 damage", On(triskelion));
                game.Use(0, triskelion, "1 damage", On(triskelion));
                while (Counters(triskelion) > 0) game.Use(0, triskelion, "1 damage", At(1));
                Finish(game);
                Assert.That((triskelion.Zone, Counters(triskelion)), Is.EqualTo((ZoneType.Battlefield, 4)), "It died without a counter, so undying brings it back with one more.");
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 1 - 2 - 2));
        }

        [Test]
        public void HeliodAndWalkingBallistaShootWithoutLimit()
        {
            var game = new TestGame(2).Main();
            var heliod = game.Put(0, Real("Heliod, Sun-Crowned"));
            var ballista = Play(game, 0, "Walking Ballista", "CCCC", x: 2);
            Finish(game);
            game.GiveMana(0, "WC");
            game.Use(0, heliod, "lifelink", On(ballista));
            Finish(game);
            for (var i = 0; i < 6; i++)
            {
                game.Use(0, ballista, "1 damage", At(1));
                Finish(game, "Walking Ballista");
            }
            Assert.That((game.Player(1).Life, game.Player(0).Life, Counters(ballista)), Is.EqualTo((34, 46, 2)));
        }

        [Test]
        public void ExquisiteBloodAndSanguineBondEndTheGame([Values(2, 4)] int players)
        {
            var game = new TestGame(players).Main();
            game.Put(0, Real("Exquisite Blood"));
            game.Put(0, Real("Sanguine Bond"));
            game.Cast(0, Instant("You gain 1 life."), "G");
            RunOn(game);
            Assert.That((game.State.IsGameOver, game.State.WinnerId == null ? -1 : game.State.WinnerId.Value), Is.EqualTo((true, 0)));
        }

        [Test]
        public void DeadeyeNavigatorAndPeregrineDrakeUntapFiveLands()
        {
            var game = new TestGame(2).Main();
            var drake = game.Put(0, Real("Peregrine Drake"));
            var lands = Enumerable.Range(0, 5).Select(i => game.Put(0, MockDecks.BasicLand('U'))).ToList();
            var navigator = Play(game, 0, "Deadeye Navigator", "UUCCCC");
            Finish(game, "Peregrine Drake");
            foreach (var land in lands) game.Submit(new TapForMana(0, land.InstanceId));
            game.Use(0, drake, "Exile");
            Finish(game, "Island", "Deadeye Navigator", "Peregrine Drake", "Yes");
            Assert.That((lands.Count(l => l.IsTapped), game.Player(0).ManaPool.Total, drake.Zone), Is.EqualTo((0, 3, ZoneType.Battlefield)));
            foreach (var land in lands) game.Submit(new TapForMana(0, land.InstanceId));
            game.Use(0, drake, "Exile");
            Finish(game, "Island", "Deadeye Navigator", "Peregrine Drake", "Yes");
            Assert.That((lands.Count(l => l.IsTapped), game.Player(0).ManaPool.Total), Is.EqualTo((0, 6)), "They were paired again.");
        }

        [Test]
        public void DualcasterMageCopiesTwinflameThatCopiesHim()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var twinflame = Play(game, 0, "Twinflame", "RC", null, null, On(bear));
            var mage = Play(game, 0, "Dualcaster Mage", "RRC");
            for (var i = 0; i < 3; i++)
            {
                game.ResolveStack();
                Answer(game, "Dualcaster Mage");
            }
            for (var i = 0; i < 40 && Tokens(game, 0, "Dualcaster Mage") < 3; i++)
            {
                if (game.State.PendingChoice != null) Answer(game, "Dualcaster Mage");
                else game.PassAround();
            }
            Assert.That(twinflame.Zone, Is.EqualTo(ZoneType.Stack), "The card is still there to be copied again.");
            Finish(game, "Bear");
            Assert.That((Tokens(game, 0, "Dualcaster Mage"), Tokens(game, 0, "Bear")), Is.EqualTo((3, 2)));
        }

        [Test]
        public void IsochronScepterWithDramaticReversalUntapsItself()
        {
            var game = new TestGame(2).Main();
            var rocks = new[] { game.Put(0, Real("Sol Ring")), game.Put(0, Real("Sol Ring")) };
            FillHand(game, 0, 0);
            var reversal = game.Put(0, Real("Dramatic Reversal"), ZoneType.Hand);
            var scepter = Play(game, 0, "Isochron Scepter", "CC");
            Finish(game, "Dramatic Reversal", "Yes");
            Assert.That(reversal.Zone, Is.EqualTo(ZoneType.Exile));
            game.Put(0, Creature(1, 1, "Whenever you cast an instant or sorcery spell, you gain 1 life."));
            for (var i = 0; i < 3; i++)
            {
                foreach (var rock in rocks) game.Submit(new TapForMana(0, rock.InstanceId));
                game.Use(0, scepter, "copy the exiled card");
                Finish(game, "Cast", "Yes");
                Assert.That((scepter.IsTapped, rocks.Any(r => r.IsTapped)), Is.EqualTo((false, false)));
            }
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Life, reversal.Zone), Is.EqualTo((6, 43, ZoneType.Exile)), "The copy is cast, the card stays in exile.");
        }

        [Test]
        public void UnderworldBreachFeedsBrainFreeze()
        {
            var game = new TestGame(2).Main();
            var breach = game.Put(0, Real("Underworld Breach"));
            for (var i = 0; i < 5; i++) game.Put(0, Forest, ZoneType.Graveyard);
            var freeze = game.Put(0, Real("Brain Freeze"), ZoneType.Graveyard);
            CastFree(game, 0);
            Finish(game);
            var before = game.Player(0).Graveyard.Count;
            Play(game, 0, freeze, "UC", null, null, At(0));
            Finish(game, "Forest", "Keep");
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(3));
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(before - 3 + 6), "The spell and one copy mill three each, and the card goes back to the graveyard.");
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(breach.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ThassasOracleWinsEvenWhenSheIsGone([Values] bool isKilled)
        {
            var game = new TestGame(2).Main();
            var oracle = Play(game, 0, "Thassa's Oracle", "UU");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "The trigger waits.");
            Play(game, 0, "Demonic Consultation", "B");
            game.PassAround();
            Answer(game, "not in your deck");
            Assert.That(game.Player(0).Library, Is.Empty);
            if (isKilled)
            {
                HandOver(game, 1);
                game.Cast(1, Real("Swords to Plowshares"), "W", On(oracle));
                game.PassAround();
                Assert.That(oracle.Zone, Is.EqualTo(ZoneType.Exile));
            }
            RunOn(game);
            Assert.That((game.State.IsGameOver, game.State.WinnerId == null ? -1 : game.State.WinnerId.Value), Is.EqualTo((true, 0)), "Zero is at least the number of cards in an empty library.");
        }

        [Test]
        public void AmuletOfVigorUntapsABounceLandBeforeItGoesBack()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Amulet of Vigor"));
            var chamber = game.Put(0, Real("Simic Growth Chamber"), ZoneType.Hand);
            game.Submit(new PlayLand(0, chamber.InstanceId));
            game.Notice();
            Answer(game, "return a land", "Simic Growth Chamber: ");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That(chamber.IsTapped, Is.False);
            game.Submit(new TapForMana(0, chamber.InstanceId));
            Finish(game, "Simic Growth Chamber");
            Assert.That((chamber.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 2)));
        }

        [Test]
        public void FoodChainMakesManaOfACommanderWithoutTheStack()
        {
            var game = new TestGame(2).Main();
            var chain = game.Put(0, Real("Food Chain"));
            var commander = game.Put(0, Named("Boss", 2, 2), ZoneType.Command, isCommander: true);
            Play(game, 0, commander, "G");
            Finish(game);
            var pool = game.Player(0).ManaPool.Total;
            game.Use(0, chain, "Exile a creature");
            Answer(game, "Boss", "Green", "{G}", "Return it to the command zone");
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total - pool, commander.Zone), Is.EqualTo((0, 2, ZoneType.Command)));
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, commander.InstanceId));
            Finish(game);
            Assert.That((commander.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)), "The tax is two, and this mana may pay for creature spells.");
        }

        // ---------------------------------------------------------------- Many draws at once

        [Test]
        public void WheelOfFortuneWithSmotheringTithe()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Smothering Tithe"));
            Play(game, 0, "Wheel of Fortune", "RCC");
            RunOn(game);
            Assert.That((Tokens(game, 0, "Treasure"), game.Player(0).Hand.Count, game.Player(3).Hand.Count), Is.EqualTo((21, 7, 7)));
        }

        [Test]
        public void WheelOfFortuneWithNotionThief()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Notion Thief"));
            Play(game, 0, "Wheel of Fortune", "RCC");
            RunOn(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Hand.Count)), Is.EqualTo("28,0,0,0"));
        }

        [Test]
        public void WindfallUnderNarset()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Narset, Parter of Veils"));
            FillHand(game, 0, 2);
            FillHand(game, 1, 9);
            Play(game, 0, "Windfall", "UCC");
            RunOn(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Hand.Count)), Is.EqualTo("9,1,1,1"));
        }

        [Test]
        public void WindfallCountsWhatWasDiscardedAndNotWhatWasInTheHand()
        {
            var game = new TestGame(2).Main();
            FillHand(game, 0, 3);
            FillHand(game, 1, 1);
            var windfall = Play(game, 0, "Windfall", "UCC");
            RunOn(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count, windfall.Zone), Is.EqualTo((3, 3, ZoneType.Graveyard)), "The spell itself is not in the hand any more.");
        }

        [Test]
        public void TwoSphinxesDrawForEachOther()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Consecrated Sphinx"));
            game.Put(1, Real("Consecrated Sphinx"));
            FillHand(game, 0, 0);
            FillHand(game, 1, 0);
            game.Cast(0, Instant("You draw a card."), "G");
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count, game.State.Stack.Count), Is.EqualTo((1, 1)));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Answer(game, "Yes");
            Assert.That((game.Player(1).Hand.Count, game.State.Stack.Count), Is.EqualTo((2, 2)), "One trigger for each card.");
            game.PassAround();
            Answer(game, "Yes");
            Assert.That((game.Player(0).Hand.Count, game.State.Stack.Count), Is.EqualTo((3, 3)));
            for (var i = 0; i < 10 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice != null) Answer(game, "No");
                else game.PassAround();
            }
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((3, 2)));
        }

        [Test]
        public void SheoldredAndAWheel()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sheoldred, the Apocalypse"));
            Play(game, 0, "Wheel of Fortune", "RCC");
            RunOn(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("54,26,26,26"));
        }

        [Test]
        public void LaboratoryManiacWinsWithTheFirstCardThatIsNotThere()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Laboratory Maniac"));
            ClearLibrary(game, 0, 1);
            game.Cast(0, Instant("You draw two cards."), "G");
            RunOn(game);
            Assert.That((game.State.IsGameOver, game.State.WinnerId == null ? -1 : game.State.WinnerId.Value), Is.EqualTo((true, 0)));
        }

        [Test]
        public void AnEmptyLibraryLosesOnlyWithTheNextDraw()
        {
            var game = new TestGame(2).Main();
            ClearLibrary(game, 0);
            game.Notice();
            Assert.That(game.Player(0).HasLost, Is.False);
            game.Cast(0, Instant("You draw a card."), "G");
            RunOn(game);
            Assert.That((game.Player(0).HasLost, game.State.WinnerId == null ? -1 : game.State.WinnerId.Value), Is.EqualTo((true, 1)));
        }

        [Test]
        public void SylvanLibraryUnderNotionThiefLeavesOnlyTheNormalDraw()
        {
            var game = new TestGame(2).Main(1);
            game.Put(0, Real("Sylvan Library"));
            game.Put(1, Real("Notion Thief"));
            FillHand(game, 0, 0);
            FillHand(game, 1, 0);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count, game.Player(0).Life), Is.EqualTo((1, 2, 36)), "Two cards go to the thief. One card was drawn this turn, and the player pays for it.");
        }

        // ---------------------------------------------------------------- Exile, destroy, sacrifice

        [Test]
        public void ChaosWarpOnATokenAndOnACommander()
        {
            var game = new TestGame(2).Main();
            ClearLibrary(game, 1);
            for (var i = 0; i < 4; i++) game.PutOnTop(1, Bear);
            game.Cast(1 - 1, Sorcery("Target opponent creates a 5/5 green Beast creature token."), "G", At(1));
            Finish(game);
            var token = game.Player(1).Battlefield.Single(c => c.IsToken);
            Play(game, 0, "Chaos Warp", "RCC", null, null, On(token));
            Finish(game);
            Assert.That((Tokens(game, 1), game.Named(1, "Bear").Count, game.Player(1).Library.Count), Is.EqualTo((0, 1, 3)), "The token is shuffled in, ceases to exist, and a card is revealed.");

            var commander = game.Put(1, Named("Boss", 2, 2), isCommander: true);
            Play(game, 0, "Chaos Warp", "RCC", null, null, On(commander));
            Finish(game, "command zone");
            Assert.That((commander.Zone, game.Named(1, "Bear").Count, game.Player(1).Library.Count), Is.EqualTo((ZoneType.Command, 2, 2)));
        }

        [Test]
        public void ChaosWarpLeavesAnInstantOnTop()
        {
            var game = new TestGame(2).Main();
            ClearLibrary(game, 1);
            for (var i = 0; i < 3; i++) game.PutOnTop(1, TestCards.LightningBolt);
            var stolen = game.Put(1, Bear);
            Take(game, 0, stolen);
            Play(game, 0, "Chaos Warp", "RCC", null, null, On(stolen));
            Finish(game);
            Assert.That(game.Player(1).Library.Count + game.Player(1).Battlefield.Count(c => c.Name == "Bear"), Is.EqualTo(4), "It is the owner who shuffles, and only a permanent card enters.");
        }

        [Test]
        public void BeastWithinOnSomethingIndestructible()
        {
            var game = new TestGame(2).Main();
            var god = game.Put(1, Creature(4, 4, "Indestructible"));
            Play(game, 0, "Beast Within", "GCC", null, null, On(god));
            Finish(game);
            Assert.That((god.Zone, Tokens(game, 1)), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void TwoGravePactsGoBackAndForth()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Grave Pact"));
            game.Put(1, Real("Grave Pact"));
            var mine = Enumerable.Range(0, 3).Select(i => game.Put(0, Bear)).ToList();
            var theirs = Enumerable.Range(0, 4).Select(i => game.Put(1, Bear)).ToList();
            Kill(game, mine[0]);
            Assert.That((game.Named(0, "Bear").Count, game.Named(1, "Bear").Count), Is.EqualTo((0, 1)));
        }

        [Test]
        public void TergridTakesWhatAWheelDiscards()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Two("Tergrid, God of Fright"));
            FillHand(game, 1, 2);
            var bear = game.Put(1, Bear, ZoneType.Hand);
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            Play(game, 0, "Wheel of Fortune", "RCC");
            Finish(game, "Yes", "Put");
            Assert.That((bear.Zone, bear.ControllerId, bolt.Zone, game.Named(0, "Forest").Count), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Graveyard, 2)));
        }

        [Test]
        public void SwordsOnAStolenCreature()
        {
            var game = new TestGame(2).Main();
            var giant = game.Put(1, Named("Giant", 5, 5));
            Take(game, 0, giant);
            Play(game, 1, "Swords to Plowshares", "W", null, null, On(giant));
            Finish(game);
            Assert.That((giant.Zone, giant.OwnerId, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 1, 45, 40)));
        }

        [Test]
        public void AnOverloadedRiftHasNoTargets()
        {
            var game = new TestGame().Main();
            var hexproof = game.Put(1, Creature(4, 4, "Hexproof"));
            var land = game.Put(2, Forest);
            var mine = game.Put(0, Bear);
            var token = game.Cast(0, Sorcery("Each opponent creates a 1/1 green Saproling creature token."), "G");
            Finish(game);
            Play(game, 0, "Cyclonic Rift", "UCCCCCC", "Overload");
            Finish(game);
            Assert.That((hexproof.Zone, land.Zone, mine.Zone, Tokens(game, 1) + Tokens(game, 2) + Tokens(game, 3)), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, ZoneType.Battlefield, 0)));
        }

        // ---------------------------------------------------------------- More loops

        [Test]
        public void GrindstoneWithPaintersServantMillsAWholeLibrary()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, "Painter's Servant", "CC");
            Finish(game, "Blue");
            var stone = game.Put(0, Real("Grindstone"));
            game.GiveMana(0, "CCC");
            game.Use(0, stone, "mills two cards", At(1));
            Finish(game);
            Assert.That((game.Player(1).Library.Count, game.Player(1).HasLost), Is.EqualTo((0, false)));
        }

        [Test]
        public void RingsOfBrighthearthUntapBasaltMonolithTwice()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Rings of Brighthearth"));
            var monolith = game.Put(0, Real("Basalt Monolith"));
            game.GiveMana(0, "CC");
            game.Submit(new TapForMana(0, monolith.InstanceId));
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((0, 5)), "A mana ability does not set off the Rings.");
            game.Use(0, monolith, "Untap");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Answer(game, "Pay");
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((2, 0)), "The copy is above the ability.");
            game.PassAround();
            game.Submit(new TapForMana(0, monolith.InstanceId));
            game.PassAround();
            game.Submit(new TapForMana(0, monolith.InstanceId));
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((0, 6)));
        }

        [Test]
        public void HarshMentorDoesNotMindMana()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Harsh Mentor"));
            var (forest, elf, monolith) = (game.Put(0, Forest), game.Put(0, Creature(1, 1, "{T}: Add {G}.")), game.Put(0, Real("Basalt Monolith")));
            foreach (var card in new[] { forest, elf, monolith }) game.Submit(new TapForMana(0, card.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Use(0, monolith, "Untap");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void ZirdaUntapsBasaltMonolithForOneMana()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Zirda, the Dawnwaker"));
            var monolith = game.Put(0, Real("Basalt Monolith"));
            for (var i = 1; i <= 3; i++)
            {
                game.Submit(new TapForMana(0, monolith.InstanceId));
                game.Use(0, monolith, "Untap");
                Finish(game);
                Assert.That((monolith.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((false, 2 * i)));
            }
        }

        [Test]
        public void TheDivinationTopIsCastFromTheLibraryAgainAndAgain()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Bolas's Citadel"));
            var top = game.Put(0, Real("Sensei's Divining Top"));
            var reservoir = game.Put(0, Real("Aetherflux Reservoir"));
            for (var i = 1; i <= 4; i++)
            {
                game.Use(0, top, "Draw a card");
                Finish(game);
                Assert.That(top.Zone, Is.EqualTo(ZoneType.Library));
                game.Submit(new CastSpell(0, top.InstanceId));
                Finish(game);
                Assert.That(top.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
            Assert.That(game.Player(0).Life, Is.EqualTo(40 - 4 + 1 + 2 + 3 + 4));
            Assert.That(CanUse(game, reservoir), Is.False);
            game.Cast(0, Instant("You gain 4 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(55), "The fifth spell gives five more.");
            game.Use(0, reservoir, "50 damage", At(1));
            Finish(game);
            Assert.That((game.Player(0).Life, game.State.WinnerId == null ? -1 : game.State.WinnerId.Value), Is.EqualTo((5, 0)));
        }

        [Test]
        public void EarthcraftAndALandThatMakesSquirrels()
        {
            var game = new TestGame(2).Main();
            var earthcraft = game.Put(0, Real("Earthcraft"));
            var land = game.Put(0, Forest);
            Effects(game).Attach(game.Put(0, Aura("Enchant land\nEnchanted land has \"{T}: Create a 1/1 green Squirrel creature token.\"")).InstanceId, land.InstanceId);
            game.Notice();
            for (var i = 1; i <= 4; i++)
            {
                game.Use(0, land, "Squirrel");
                Finish(game);
                game.Use(0, earthcraft, "Untap target basic land", On(land));
                Finish(game);
                Assert.That((Tokens(game, 0), land.IsTapped), Is.EqualTo((i, false)), "A creature that has just come can be tapped for this cost.");
            }
        }

        [Test]
        public void DeathmantleAndAnAltarGoOnForever()
        {
            var game = new TestGame(2).Main();
            var altar = game.Put(0, Real("Ashnod's Altar"));
            var mantle = game.Put(0, Real("Nim Deathmantle"));
            var maker = game.Put(0, Named("Maker", 1, 1));
            var baker = game.Put(0, TestCards.WithStats(MockDecks.Card("Baker", "{2}", "Creature — Elf", "When this creature enters, create two 1/1 green Squirrel creature tokens."), "1", "1"));
            game.Notice();
            void Sacrifice(string name)
            {
                game.Submit(new TapForMana(0, altar.InstanceId));
                Answer(game, name);
            }
            Kill(game, maker);
            Finish(game, "Don't");
            game.GiveMana(0, "CC");
            for (var i = 0; i < 3; i++)
            {
                Sacrifice("Baker");
                Finish(game, "Pay");
                Assert.That((baker.Zone, mantle.AttachedToId.GetValueOrDefault(), Tokens(game, 0)), Is.EqualTo((ZoneType.Battlefield, baker.InstanceId, 2)), "Round " + i);
                Sacrifice("Squirrel");
                Sacrifice("Squirrel");
                Finish(game);
            }
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2 + 3 * (6 - 4)));
        }

        [Test]
        public void AnIntruderAlarmAndACreatureThatMakesCreatures()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Intruder Alarm"));
            var maker = game.Put(0, Creature(1, 1, "{T}: Create a 1/1 green Elf creature token."));
            var tapped = game.Put(1, Bear);
            tapped.IsTapped = true;
            for (var i = 1; i <= 3; i++)
            {
                game.Use(0, maker, "Create");
                Finish(game);
                Assert.That((Tokens(game, 0), maker.IsTapped, tapped.IsTapped), Is.EqualTo((i, false, false)));
            }
        }

        [Test]
        public void HullbreakerHorrorAndTwoRings()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Hullbreaker Horror"));
            var first = game.Put(0, Real("Sol Ring"));
            var second = game.Put(0, Real("Sol Ring"), ZoneType.Hand);
            for (var i = 0; i < 4; i++)
            {
                var (here, there) = i % 2 == 0 ? (first, second) : (second, first);
                game.Submit(new TapForMana(0, here.InstanceId));
                game.Submit(new CastSpell(0, there.InstanceId));
                game.Notice();
                for (var j = 0; j < 5 && game.State.PendingChoice != null; j++)
                {
                    var wanted = game.Options.FindIndex(o => o.Contains("nonland permanent"));
                    if (wanted < 0) wanted = game.State.PendingChoice.Options.ToList().FindIndex(o => o.Label.Contains("Sol Ring") && o.Label.Contains("P0"));
                    game.Choose(System.Math.Max(0, wanted));
                }
                Finish(game);
                Assert.That((here.Zone, there.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)), "Round " + i);
            }
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- Responses

        [Test]
        public void NobodyRespondsToKrosanGripExceptWithMana()
        {
            var game = new TestGame(2).Main();
            game.Put(1, TestCards.RhysticStudy);
            var ring = game.Put(1, Real("Sol Ring"));
            var key = game.Put(1, Real("Voltaic Key"));
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "RC");
            var before = game.Player(1).Hand.Count;
            Play(game, 0, "Krosan Grip", "GCC", null, null, On(ring));
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, 0, new[] { At(0) }), "");
            Assert.That(CanUse(game, key), Is.False);
            game.Submit(new TapForMana(1, ring.InstanceId));
            Finish(game);
            Assert.That((ring.Zone, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Graveyard, before + 1)), "What triggers still triggers.");
        }

        [Test]
        public void FlusterstormHasToBePaidForEachCopy()
        {
            var game = new TestGame(2).Main();
            CastFree(game, 0);
            Finish(game);
            var bolt = game.Cast(0, TestCards.LightningBolt, "RC", At(1));
            HandOver(game, 1);
            Play(game, 1, "Flusterstorm", "U", null, null, On(bolt));
            Finish(game, "Keep", "Pay");
            Assert.That((game.Player(1).Life, game.Player(0).ManaPool.Total, bolt.Zone), Is.EqualTo((40, 0, ZoneType.Graveyard)), "One mana pays only for the first of three.");
        }

        [Test]
        public void VeilOfSummerSavesFromWhatIsAlreadyOnTheStack()
        {
            var game = new TestGame(2).Main();
            FillHand(game, 1, 3);
            var tutor = Play(game, 0, MockDecks.Card("Mind Rot", "{B}", "Sorcery", "Target player discards two cards."), "B", At(1));
            Play(game, 1, "Veil of Summer", "G");
            Finish(game);
            Assert.That((game.Player(1).Hand.Count, tutor.Zone), Is.EqualTo((4, ZoneType.Graveyard)));
        }

        private static CardInstance Play(TestGame game, int player, CardDefinition card, string mana, params GameTarget[] targets) =>
            Play(game, player, game.Put(player, card, ZoneType.Hand), mana, null, null, targets);

        [Test]
        public void DressDownLetsADreadnoughtStay()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, "Dress Down", "UC");
            Finish(game);
            var dreadnought = Play(game, 0, "Phyrexian Dreadnought", "C");
            Finish(game);
            Assert.That((dreadnought.Zone, dreadnought.HasKeyword(Keyword.Trample)), Is.EqualTo((ZoneType.Battlefield, false)));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((dreadnought.Zone, dreadnought.HasKeyword(Keyword.Trample), dreadnought.Power), Is.EqualTo((ZoneType.Battlefield, true, 12)));
        }

        [Test]
        public void ABlasphemousActOnAStuffyDoll()
        {
            var game = new TestGame().Main();
            Play(game, 0, "Stuffy Doll", "CCCCC");
            Finish(game, "P2");
            for (var i = 0; i < 3; i++) game.Put(1, Bear);
            var act = Play(game, 0, TestCards.BlasphemousAct, "RCCCC");
            Finish(game);
            Assert.That((act.Zone, game.Player(2).Life, game.Named(1, "Bear").Count), Is.EqualTo((ZoneType.Graveyard, 27, 0)), "Four creatures, so it costs four less.");
        }

        // ---------------------------------------------------------------- Commanders

        private static CardInstance Commander(TestGame game, int player, CardDefinition card, ZoneType zone = ZoneType.Command) => game.Put(player, card, zone, isCommander: true);

        private static void Bounce(TestGame game, CardInstance card, string answer)
        {
            game.Cast(0, Instant("Return target permanent to its owner's hand."), "G", On(card));
            Finish(game, answer);
        }

        [Test]
        public void ACommanderCastFromTheHandCostsNoTaxAndRaisesNone()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 0, Named("Boss", 2, 2));
            Play(game, 0, boss, "G");
            Finish(game);
            Bounce(game, boss, "hand");
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Hand));
            Play(game, 0, boss, "G");
            Finish(game);
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Battlefield));
            Bounce(game, boss, "command zone");
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Command));
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, boss.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, boss.InstanceId));
            Finish(game);
            Assert.That((boss.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)), "Cast once from the command zone before this.");
        }

        [Test]
        public void ACommanderDiesFirstAndThenGoesToTheCommandZone()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Blood Artist"));
            var boss = Commander(game, 0, Creature(2, 2, "When this creature dies, you draw a card."), ZoneType.Battlefield);
            var before = game.Player(0).Hand.Count;
            game.Cast(0, Instant("Destroy target creature."), "G", On(boss));
            Finish(game, "Return it to the command zone", "P1");
            Assert.That((boss.Zone, game.Player(0).Hand.Count - before, game.Player(1).Life), Is.EqualTo((ZoneType.Command, 1, 39)));
        }

        [Test]
        public void ACommanderThatStaysInExileCannotLeaveItLater()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 0, Named("Boss", 2, 2), ZoneType.Battlefield);
            Play(game, 0, "Swords to Plowshares", "W", null, null, On(boss));
            Finish(game, "Leave");
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Exile));
            CastFree(game, 0);
            Finish(game);
            Assert.That((game.State.PendingChoice == null, boss.Zone), Is.EqualTo((true, ZoneType.Exile)));
        }

        [Test]
        public void AStolenCommanderAlsoKillsItsOwner()
        {
            var game = new TestGame(3).Main();
            var boss = Commander(game, 0, Named("Boss", 21, 21), ZoneType.Battlefield);
            Take(game, 1, boss);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Attack((boss, At(0)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((19, true)));
        }

        [Test]
        public void ACloneOfACommanderIsNoCommander()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 1, Named("Boss", 21, 21), ZoneType.Battlefield);
            var clone = Play(game, 0, "Clone", "UCCC");
            Finish(game, "Boss");
            Assert.That((clone.Name, clone.IsCommander), Is.EqualTo(("Boss", false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Attack((clone, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, game.Player(1).HasLost), Is.EqualTo((19, false)));
        }

        [Test]
        public void EachPartnerHasItsOwnTaxAndItsOwnDamage()
        {
            var game = new TestGame(2).Main();
            var left = Commander(game, 0, Named("Left", 11, 11));
            var right = Commander(game, 0, Named("Right", 11, 11));
            Play(game, 0, left, "G");
            Finish(game);
            Bounce(game, left, "command zone");
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, left.InstanceId), "");
            game.Submit(new CastSpell(0, right.InstanceId));
            Finish(game);
            Assert.That(right.Zone, Is.EqualTo(ZoneType.Battlefield));
            Play(game, 0, left, "GCC");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Attack((left, At(1)), (right, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, game.Player(1).HasLost), Is.EqualTo((18, false)), "Eleven from each is not 21 from one.");
        }

        [Test]
        public void ACommanderWithInfectGivesPoisonAndCommanderDamage()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 0, Creature(7, 7, "Infect"), ZoneType.Battlefield);
            for (var i = 0; i < 1; i++)
            {
                game.Attack((boss, At(1)));
                game.AdvanceTo(TurnStep.EndOfCombat);
            }
            Assert.That((game.Player(1).Life, game.Player(1).PoisonCounters, game.Player(1).CommanderDamageReceivedByCardId.Values.Sum()), Is.EqualTo((40, 7, 7)));
        }

        [Test]
        public void CommandBeaconPutsACommanderIntoTheHand()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 0, Named("Boss", 2, 2));
            Play(game, 0, boss, "G");
            Finish(game);
            Bounce(game, boss, "command zone");
            var beacon = game.Put(0, Real("Command Beacon"));
            game.Use(0, beacon, "Put your commander into your hand");
            Finish(game, "hand");
            Assert.That((boss.Zone, beacon.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
            Play(game, 0, boss, "G");
            Finish(game);
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Battlefield), "Without the tax.");
        }

        [Test]
        public void PathOfAncestryScriesOnlyForTheTypesOfTheCommander()
        {
            var game = new TestGame(2).Main();
            Commander(game, 0, Named("Boss", 2, 2, "Elf Warrior"));
            game.Player(0).CommanderColorIdentity = new[] { "G" };
            foreach (var (type, scries) in new[] { ("Elf", true), ("Goblin", false), ("Human Warrior", true) })
            {
                var path = game.Put(0, Real("Path of Ancestry"));
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == path.InstanceId));
                game.Submit(new CastSpell(0, game.Put(0, Named("One " + type, 1, 1, type), ZoneType.Hand).InstanceId));
                Assert.That(game.State.Stack.Count, Is.EqualTo(scries ? 2 : 1), type);
                Finish(game);
            }
        }

        [Test]
        public void OpalPalaceCountsHowOftenTheCommanderWasCast()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 0, Named("Boss", 2, 2));
            game.Player(0).CommanderColorIdentity = new[] { "G" };
            for (var i = 1; i <= 3; i++)
            {
                var palace = game.Put(0, Real("Opal Palace"));
                game.GiveMana(0, new string('C', 1 + 2 * (i - 1)));
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(a => a.CardId == palace.InstanceId));
                Answer(game, "Green");
                game.Submit(new CastSpell(0, boss.InstanceId));
                Finish(game);
                Assert.That((boss.Zone, Counters(boss), game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, i, 0)), "The cast itself counts.");
                Bounce(game, boss, "command zone");
            }
        }

        [Test]
        public void CommandTowerMakesNothingForAColorlessCommander()
        {
            var game = new TestGame(2).Main();
            Commander(game, 0, Artifact("Golem Boss"));
            var tower = game.Put(0, TestCards.CommandTower);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == tower.InstanceId), Is.False);
        }

        [Test]
        public void WarRoomCostsAsMuchLifeAsTheCommanderHasColors()
        {
            var game = new TestGame(2).Main();
            Commander(game, 0, MockDecks.Creature("Boss", "{W}{U}{B}", "Beast", 2, 2));
            game.Player(0).CommanderColorIdentity = new[] { "W", "U", "B" };
            var room = game.Put(0, Real("War Room"));
            game.GiveMana(0, "CCC");
            var before = game.Player(0).Hand.Count;
            game.Use(0, room, "Draw a card");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - before), Is.EqualTo((37, 1)));
        }

        [Test]
        public void CommandersPlateProtectsFromTheOtherColors()
        {
            var game = new TestGame(2).Main();
            Commander(game, 0, MockDecks.Creature("Boss", "{G}{W}", "Beast", 2, 2));
            game.Player(0).CommanderColorIdentity = new[] { "G", "W" };
            var bear = game.Put(0, Bear);
            Equip(game, 0, Real("Commander's Plate"), bear);
            game.Notice();
            Assert.That(bear.Power, Is.EqualTo(5));
            game.GiveMana(1, "RW");
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, game.Put(1, TestCards.LightningBolt, ZoneType.Hand).InstanceId, 0, new[] { On(bear) }), "");
            game.Submit(new CastSpell(1, game.Put(1, Real("Swords to Plowshares"), ZoneType.Hand).InstanceId, 0, new[] { On(bear) }));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void GildedDrakeTakesACommanderAndItsOwnerGetsItBackWhenItLeaves()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 1, Named("Boss", 6, 6), ZoneType.Battlefield);
            var drake = Play(game, 0, "Gilded Drake", "UC");
            Finish(game, "Boss");
            Assert.That((boss.ControllerId, drake.ControllerId), Is.EqualTo((0, 1)));
            game.Cast(0, Instant("Destroy target creature."), "G", On(boss));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "The owner decides.");
            Finish(game, "Return it to the command zone");
            Assert.That((boss.Zone, game.Player(1).CommandZone.Contains(boss)), Is.EqualTo((ZoneType.Command, true)));
        }

        [Test]
        public void HelmOfTheHostMakesNoSecondCommander()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 0, MockDecks.Card("Legend", "{G}", "Legendary Creature — Beast", ""), ZoneType.Command);
            boss = Commander(game, 0, TestCards.WithStats(MockDecks.Card("Boss", "{G}", "Legendary Creature — Beast", ""), "5", "5"), ZoneType.Battlefield);
            Equip(game, 0, Real("Helm of the Host"), boss);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.IsCommander, token.HasKeyword(Keyword.Haste), game.Named(0, "Boss").Count), Is.EqualTo(("Boss", false, true, 2)));
        }

        // ---------------------------------------------------------------- Lands

        [Test]
        public void CabalCoffersCountEveryLandUnderUrborg()
        {
            var game = new TestGame(2).Main();
            var coffers = game.Put(0, Real("Cabal Coffers"));
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            game.Put(0, MockDecks.BasicLand('B'));
            game.GiveMana(0, "CC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == coffers.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            coffers.IsTapped = false;
            game.Put(1, Real("Urborg, Tomb of Yawgmoth"));
            game.GiveMana(0, "C");
            game.Submit(new TapForMana(0, coffers.InstanceId, coffers.Effective.ManaOptions.ToList().FindIndex(o => o.CountOf != null)));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(5), "Four other lands and the Coffers themselves.");
        }

        [Test]
        public void SeedbornMuseUntapsAManaVault()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Seedborn Muse"));
            var vault = game.Put(0, Real("Mana Vault"));
            vault.IsTapped = true;
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(vault.IsTapped, Is.False, "It only stays tapped during your own untap step.");
        }

        [Test]
        public void WinterOrbIsOffWhileItIsTapped([Values] bool isTapped)
        {
            var game = new TestGame(2).Main();
            var orb = game.Put(0, Real("Winter Orb"));
            var lands = Enumerable.Range(0, 4).Select(i => game.Put(1, Forest)).ToList();
            foreach (var land in lands) land.IsTapped = true;
            orb.IsTapped = isTapped;
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(lands.Count(l => !l.IsTapped), Is.EqualTo(isTapped ? 4 : 1));
        }

        [Test]
        public void UrzasSagaIsAMountainUnderBloodMoonAndStays()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Blood Moon"));
            var saga = game.Put(0, Real("Urza's Saga"), ZoneType.Hand);
            game.Submit(new PlayLand(0, saga.InstanceId));
            Finish(game);
            for (var i = 0; i < 4; i++)
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
            Assert.That((saga.Zone, saga.Effective.HasType("Mountain"), saga.Effective.HasType("Enchantment")), Is.EqualTo((ZoneType.Battlefield, true, true)));
        }

        [Test]
        public void BloodMoonAfterTheSecondChapterLeavesTheConstructs()
        {
            var game = new TestGame(2).Main();
            var saga = game.Put(0, Real("Urza's Saga"), ZoneType.Hand);
            game.Submit(new PlayLand(0, saga.InstanceId));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((saga.GetCounters("lore"), CanUse(game, saga) || saga.Effective.Activated.Count > 0), Is.EqualTo((2, true)));
            game.Put(1, Real("Blood Moon"));
            game.Notice();
            Assert.That((saga.Zone, saga.Effective.Activated.Count), Is.EqualTo((ZoneType.Battlefield, 1)), "What other effects have given to a land stays (305.7).");
        }

        [Test]
        public void FieldOfTheDeadCountsNamesWhenTheLandEnters()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Field of the Dead"));
            foreach (var color in "WUBRG") game.Put(0, MockDecks.BasicLand(color));
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            Finish(game);
            Assert.That(Tokens(game, 0), Is.Zero, "Six names.");
            game.Cast(0, Sorcery("Search your library for a land card, put it onto the battlefield, then shuffle."), "G");
            game.PutOnTop(0, Real("Command Beacon"));
            Finish(game, "Command Beacon");
            Assert.That(Tokens(game, 0, "Zombie"), Is.EqualTo(1));
        }

        [Test]
        public void CrucibleOfWorldsPlaysTheSameLandAgain()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Crucible of Worlds"));
            var quarter = game.Put(0, Real("Ghost Quarter"));
            var target = game.Put(1, Real("Cabal Coffers"));
            game.Use(0, quarter, "Destroy target land", On(target));
            Finish(game, "Find", "Yes");
            Assert.That((target.Zone, game.Named(1, "Forest").Count, quarter.Zone), Is.EqualTo((ZoneType.Graveyard, 1, ZoneType.Graveyard)));
            game.Submit(new PlayLand(0, quarter.InstanceId));
            Finish(game);
            Assert.That(quarter.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void OracleOfMulDayaPlaysLandsFromTheTopTwice()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Oracle of Mul Daya"));
            var lands = new[] { game.PutOnTop(0, Forest), game.PutOnTop(0, Forest) };
            game.Submit(new PlayLand(0, lands[1].InstanceId));
            Finish(game);
            game.Submit(new PlayLand(0, lands[0].InstanceId));
            Finish(game);
            var third = game.PutOnTop(0, Forest);
            game.AssertRejected(new PlayLand(0, third.InstanceId), "");
            Assert.That(lands.All(l => l.Zone == ZoneType.Battlefield), Is.True);
        }

        // ---------------------------------------------------------------- Equipment, Auras and phasing

        [Test]
        public void LightningGreavesKeepOtherEquipmentAway()
        {
            var game = new TestGame(2).Main();
            var (bear, other) = (game.Put(0, Bear), game.Put(0, Bear));
            var greaves = Equip(game, 0, TestCards.LightningGreaves, bear);
            var clamp = game.Put(0, TestCards.Skullclamp);
            game.Notice();
            game.GiveMana(0, "C");
            game.AssertRejected(new ActivateAbility(0, clamp.InstanceId, 0, new[] { On(bear) }), "");
            game.AssertRejected(new ActivateAbility(0, greaves.InstanceId, 0, new[] { On(bear) }), "");
            game.Use(0, greaves, "Equip", On(other));
            Finish(game);
            game.Use(0, clamp, "Equip", On(bear));
            Finish(game);
            Assert.That((greaves.AttachedToId.Value, clamp.AttachedToId.Value), Is.EqualTo((other.InstanceId, bear.InstanceId)));
        }

        [Test]
        public void SkullclampOnASmallCreatureDrawsTwoCards()
        {
            var game = new TestGame(2).Main();
            FillHand(game, 0, 0);
            var clamp = game.Put(0, TestCards.Skullclamp);
            var small = game.Put(0, Named("Small", 1, 1));
            game.GiveMana(0, "C");
            game.Use(0, clamp, "Equip", On(small));
            Finish(game);
            Assert.That((small.Zone, game.Player(0).Hand.Count, clamp.Zone, clamp.AttachedToId == null), Is.EqualTo((ZoneType.Graveyard, 2, ZoneType.Battlefield, true)));
        }

        [Test]
        public void TeferisProtectionTakesAurasAlong()
        {
            var game = new TestGame(2).Main();
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var onTheirs = game.Put(0, Aura("Enchant creature\nEnchanted creature gets -1/-0."));
            var onMine = game.Put(1, Aura("Enchant creature\nEnchanted creature gets -1/-0."));
            Effects(game).Attach(onTheirs.InstanceId, theirs.InstanceId);
            Effects(game).Attach(onMine.InstanceId, mine.InstanceId);
            var boss = game.Put(0, Named("Boss", 2, 2), isCommander: true);
            game.Notice();
            var spell = Play(game, 0, "Teferi's Protection", "WCC");
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count, game.Player(1).Battlefield.Count, theirs.Power, spell.Zone), Is.EqualTo((0, 1, 2, ZoneType.Exile)));
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, game.Put(1, TestCards.LightningBolt, ZoneType.Hand).InstanceId, 0, new[] { At(0) }), "");
            game.Cast(1, Instant("Each opponent loses 5 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40), "The life total cannot change.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.PhasedOut));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((mine.Zone, onMine.AttachedToId.Value, onTheirs.AttachedToId.Value, theirs.Power, mine.Power, boss.Zone), Is.EqualTo((ZoneType.Battlefield, mine.InstanceId, theirs.InstanceId, 1, 1, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- Life and cards

        [Test]
        public void PhyrexianUnlifeAndPlatinumAngel()
        {
            var game = new TestGame(2).Main();
            var unlife = game.Put(0, Real("Phyrexian Unlife"));
            game.Cast(0, Instant("You lose 45 life."), "G");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((-5, false)));
            Play(game, 0, TestCards.LightningBolt, "R", At(0));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).PoisonCounters), Is.EqualTo((-5, 3)));
            var angel = game.Put(0, Real("Platinum Angel"));
            Kill(game, unlife);
            Assert.That(game.Player(0).HasLost, Is.False);
            game.Cast(0, Instant("Target player gets ten poison counters.\nDraw a card."), "G", At(0));
            Finish(game);
            Assert.That(game.Player(0).HasLost, Is.False);
            Kill(game, angel);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void AdNauseamStopsWhenThePlayerSaysSo()
        {
            var game = new TestGame(2).Main();
            foreach (var cost in new[] { 7, 3, 5 }) game.PutOnTop(0, Artifact("Thing " + cost, cost));
            FillHand(game, 0, 0);
            foreach (var cost in new[] { 7, 3, 5 }) game.PutOnTop(0, Artifact("Thing " + cost, cost));
            Play(game, 0, "Ad Nauseam", "BBCCC");
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((35, 1)), "The first card is not optional.");
            game.Choose(0);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((32, 2)));
            game.Choose(1);
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count, game.Player(0).Hand.Count), Is.EqualTo((true, 0, 2)));
        }

        [Test]
        public void NecropotenceSkipsTheDrawAndExilesWhatIsDiscarded()
        {
            var game = new TestGame(2).Main();
            var necro = game.Put(0, Real("Necropotence"));
            FillHand(game, 0, 5);
            for (var i = 0; i < 4; i++)
            {
                game.Use(0, necro, "Pay 1 life");
                Finish(game);
            }
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((36, 5)));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((7, 0)), "Four cards came in the end step, two were discarded in the cleanup step and exiled.");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(7));
        }

        [Test]
        public void BloodghastReturnsForEachLand()
        {
            var game = new TestGame(2).Main();
            var ghast = game.Put(0, Real("Bloodghast"), ZoneType.Graveyard);
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            Finish(game, "Yes");
            Assert.That((ghast.Zone, ghast.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, false)));
            game.Cast(0, Instant("Target player loses 30 life."), "G", At(1));
            Finish(game);
            Assert.That(ghast.HasKeyword(Keyword.Haste), Is.True);
        }

        [Test]
        public void GravecrawlerAndPhyrexianAltar()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Blood Artist"));
            var altar = game.Put(0, Real("Phyrexian Altar"));
            var crawler = game.Put(0, Real("Gravecrawler"));
            var zombie = game.Put(0, Named("Dead", 2, 2, "Zombie"));
            void Sacrifice(CardInstance card)
            {
                game.Submit(new TapForMana(0, altar.InstanceId, altar.Effective.ManaOptions.ToList().FindIndex(o => o.Produces.Contains(ManaType.B))));
                Answer(game, card.Name, "P1");
            }
            for (var i = 0; i < 3; i++)
            {
                Sacrifice(crawler);
                Finish(game, "P1");
                game.Submit(new CastSpell(0, crawler.InstanceId));
                Finish(game);
                Assert.That(crawler.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Sacrifice(crawler);
            Sacrifice(zombie);
            Finish(game, "P1");
            game.AssertRejected(new CastSpell(0, crawler.InstanceId), "");
        }

        // ---------------------------------------------------------------- Opening hands and other people's turns

        [Test]
        public void ForceOfNegationIsOnlyFreeInTheTurnsOfOthers()
        {
            var game = new TestGame(2).Main();
            var spell = Play(game, 0, Sorcery("You gain 1 life."), "G");
            game.Put(1, Real("Counterspell"), ZoneType.Hand);
            HandOver(game, 1);
            Play(game, 1, "Force of Negation", "", "Alternative cost", null, On(spell));
            Finish(game);
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 40)));
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", At(1));
            game.Put(0, Real("Counterspell"), ZoneType.Hand);
            HandOver(game, 0);
            var mine = game.Put(0, Real("Force of Negation"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, mine.InstanceId, 0, new[] { On(bolt) }, option: "Alternative cost"), "");
        }

        // ---------------------------------------------------------------- Staples of every color

        [Test]
        public void VictimizeNeedsACreatureToSacrifice([Values] bool hasOne)
        {
            var game = new TestGame(2).Main();
            var dead = new[] { game.Put(0, Named("One", 3, 3), ZoneType.Graveyard), game.Put(0, Named("Two", 3, 3), ZoneType.Graveyard) };
            var living = hasOne ? game.Put(0, Bear) : null;
            Play(game, 0, "Victimize", "BCC", null, null, dead.Select(On).ToArray());
            Finish(game);
            Assert.That(dead.Count(c => c.Zone == ZoneType.Battlefield && c.IsTapped), Is.EqualTo(hasOne ? 2 : 0));
            if (hasOne) Assert.That(living.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void EtaliCastsWhatEverybodyHadOnTop()
        {
            var game = new TestGame(3).Main();
            var etali = game.Put(0, Real("Etali, Primal Storm"));
            var bolt = game.PutOnTop(0, TestCards.LightningBolt);
            var giant = game.PutOnTop(1, Named("Giant", 5, 5));
            var ballista = game.PutOnTop(2, Real("Walking Ballista"));
            game.Attack((etali, At(1)));
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else
                {
                    var options = game.Options;
                    game.Choose(System.Math.Max(0, new[] { "Cast Lightning", "Cast Giant", "Cast Walking", "P2" }.Select(w => options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
                }
            }
            Assert.That((bolt.Zone, giant.Zone, giant.ControllerId, giant.OwnerId, ballista.Zone, ballista.OwnerId), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 0, 1, ZoneType.Graveyard, 2)), "X is zero.");
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
        }

        [Test]
        public void NykthosCountsAHybridSymbolOnceForEachColor()
        {
            var game = new TestGame(2).Main();
            var nykthos = game.Put(0, Real("Nykthos, Shrine to Nyx"));
            game.Put(0, MockDecks.Creature("Hybrid", "{G/W}{G/W}{G}", "Elf", 1, 1));
            game.Put(0, MockDecks.Creature("Green", "{2}{G}{G}", "Elf", 1, 1));
            game.GiveMana(0, "CC");
            var green = nykthos.Effective.ManaOptions.ToList().FindIndex(o => o.CountOf != null && o.Produces.Contains(ManaType.G));
            if (green >= 0) game.Submit(new TapForMana(0, nykthos.InstanceId, green));
            else
            {
                game.Use(0, nykthos, "devotion");
                Answer(game, "Green");
            }
            Assert.That((game.Player(0).ManaPool.Total, game.State.Stack.Count), Is.EqualTo((5, 0)));
        }

        [Test]
        public void CraterhoofCountsWhenItsTriggerResolves()
        {
            var game = new TestGame(2).Main();
            var bears = Enumerable.Range(0, 4).Select(i => game.Put(0, Bear)).ToList();
            Play(game, 0, "Craterhoof Behemoth", "GGGCCCCC");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            HandOver(game, 1);
            game.Cast(1, Instant("Destroy target creature."), "G", On(bears[0]));
            Finish(game);
            Assert.That((bears[1].Power, bears[1].HasKeyword(Keyword.Trample)), Is.EqualTo((2 + 4, true)), "Three bears and the Behemoth.");
            var late = game.Put(0, Bear);
            game.Notice();
            Assert.That(late.Power, Is.EqualTo(2));
        }

        [Test]
        public void TheGreatHengeCostsLessAndGrowsOnlyCards()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Named("Giant", 7, 7));
            var henge = Play(game, 0, "The Great Henge", "GG");
            Finish(game);
            Assert.That(henge.Zone, Is.EqualTo(ZoneType.Battlefield));
            var before = game.Player(0).Hand.Count;
            var bear = game.Resolve(0, Bear, "GC");
            Finish(game);
            game.Cast(0, Sorcery("Create a 1/1 green Saproling creature token."), "G");
            Finish(game);
            Assert.That((Counters(bear), game.Player(0).Hand.Count - before, Counters(game.Player(0).Battlefield.Single(c => c.IsToken))), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void ConjurersClosetKeepsWhatEphemerateGivesBack([Values] bool isCloset)
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Sorcery("Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn."), "G", On(bear));
            Finish(game);
            Assert.That(bear.ControllerId, Is.Zero);
            if (isCloset) game.Put(0, Real("Conjurer's Closet"));
            else
            {
                Play(game, 0, "Ephemerate", "W", null, null, On(bear));
                Finish(game);
            }
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, isCloset ? 0 : 1)));
        }

        [Test]
        public void SawInHalfNeedsTheCreatureToDie([Values] bool isExiled)
        {
            var game = new TestGame(2).Main();
            if (isExiled) game.Put(1, Real("Rest in Peace"));
            var boss = Commander(game, 0, Named("Boss", 5, 4), ZoneType.Battlefield);
            Counters(boss);
            Effects(game).AddCounters(boss.InstanceId, CounterType.PlusOnePlusOne, 2);
            Play(game, 0, "Saw in Half", "BCC", null, null, On(boss));
            Finish(game, "Return it to the command zone");
            var halves = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Command));
            Assert.That(string.Join(" ", halves.Select(h => $"{h.Name} {h.Power}/{h.Toughness} {h.IsCommander}")), Is.EqualTo(isExiled ? "" : "Boss 4/3 False Boss 4/3 False"), "Half of 7 and of 6, as it last was.");
        }

        [Test]
        public void ReprieveOnASpellWithFlashbackAndOnACopy()
        {
            var game = new TestGame(2).Main();
            FillHand(game, 0, 3);
            var looting = game.Put(0, Real("Faithless Looting"), ZoneType.Graveyard);
            Play(game, 0, looting, "RCC", "Flashback");
            Play(game, 1, "Reprieve", "WC", null, null, On(looting));
            Finish(game);
            Assert.That((looting.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, 3)));
        }

        [Test]
        public void NarsetsReversalTurnsASpellAround()
        {
            var game = new TestGame(2).Main();
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", At(1));
            Play(game, 1, "Narset's Reversal", "UU", null, null, On(bolt));
            Finish(game, "P0");
            Assert.That((bolt.Zone, bolt.OwnerId, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Hand, 0, 37, 40)));
        }

        [Test]
        public void MindbreakTrapDoesNotCounter()
        {
            var game = new TestGame(2).Main();
            for (var i = 0; i < 2; i++) CastFree(game, 0);
            var horror = Play(game, 0, Instant("This spell can't be countered.\nYou gain 10 life."), "G");
            Play(game, 1, "Mindbreak Trap", "", "Alternative cost", null, On(horror));
            Finish(game);
            Assert.That((horror.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 42)));
        }

        [Test]
        public void DarksteelMutationKeepsACommanderWhereItIs()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 1, Creature(5, 5, "Flying\n{T}: Draw a card."), ZoneType.Battlefield);
            Play(game, 0, "Darksteel Mutation", "WC", null, null, On(boss));
            Finish(game);
            Assert.That((boss.Power, boss.Toughness, boss.HasKeyword(Keyword.Flying), boss.Effective.Activated.Count, boss.HasKeyword(Keyword.Indestructible)), Is.EqualTo((0, 1, false, 0, true)));
            Assert.That((boss.Effective.HasType("Insect"), boss.Effective.HasType("Beast"), boss.Effective.HasType("Artifact"), boss.IsCommander), Is.EqualTo((true, false, true, true)));
            Play(game, 0, TestCards.WrathOfGod, "WWCC");
            Finish(game);
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void GreaterGoodDrawsBeforeItDiscards()
        {
            var game = new TestGame(2).Main();
            var good = game.Put(0, Real("Greater Good"));
            var giant = game.Put(0, Named("Giant", 5, 5));
            FillHand(game, 0, 1);
            game.Use(0, good, "Sacrifice a creature");
            Finish(game, "Giant");
            Assert.That((giant.Zone, game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Graveyard, 3, 4)));
        }

        [Test]
        public void GhostlyPrisonTaxesOnlyAttacksOnItsPlayer()
        {
            var game = new TestGame(3).Main();
            game.Put(1, Real("Ghostly Prison"));
            var walker = game.Put(1, Planeswalker(5));
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 5);
            var bears = Enumerable.Range(0, 4).Select(i => game.Put(0, Bear)).ToList();
            game.GiveMana(0, "CCC");
            while (game.State.Step != TurnStep.DeclareAttackers) game.Pass();
            game.GiveMana(0, "CCC");
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(bears[0].InstanceId, At(1)), new AttackDeclaration(bears[1].InstanceId, At(1))), "");
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(bears[0].InstanceId, At(1)), new AttackDeclaration(bears[1].InstanceId, On(walker)), new AttackDeclaration(bears[2].InstanceId, At(2))));
            Finish(game);
            Assert.That((game.State.Combat.Attackers.Count, game.Player(0).ManaPool.Total), Is.EqualTo((3, 1)), "Only the attack on the player costs two.");
        }

        [Test]
        public void ChampionOfLambholtGoesPastSmallerCreatures()
        {
            var game = new TestGame(2).Main();
            var champion = game.Put(0, Real("Champion of Lambholt"));
            var bear = game.Put(0, Bear);
            var (small, large) = (game.Put(1, Named("Small", 2, 2)), game.Put(1, Named("Large", 3, 3)));
            for (var i = 0; i < 2; i++) { game.Resolve(0, Bear, "GC"); Finish(game); }
            Finish(game);
            Assert.That(champion.Power, Is.EqualTo(3));
            game.Attack((bear, At(1)));
            if (game.State.Step == TurnStep.DeclareAttackers) game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(small.InstanceId, bear.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(large.InstanceId, bear.InstanceId)));
        }

        [Test]
        public void GrayMerchantCountsHimselfAndEveryOpponent()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Shrine", "{B}{B}", "Enchantment", ""));
            Play(game, 0, "Gray Merchant of Asphodel", "BBCCC");
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("52,36,36,36"));
        }

        [Test]
        public void RiseOfTheDarkRealmsTakesEverything()
        {
            var game = new TestGame(3).Main();
            var legend = TestCards.WithStats(MockDecks.Card("Legend", "{G}", "Legendary Creature — Beast", ""), "3", "3");
            var twins = new[] { game.Put(0, legend, ZoneType.Graveyard), game.Put(1, legend, ZoneType.Graveyard) };
            var bear = game.Put(2, Bear, ZoneType.Graveyard);
            game.Put(2, TestCards.LightningBolt, ZoneType.Graveyard);
            Play(game, 0, "Rise of the Dark Realms", "BBCCCCCCC");
            Finish(game);
            Assert.That((game.Named(0, "Legend").Count, bear.ControllerId, bear.Zone, twins.Count(t => t.Zone == ZoneType.Graveyard)), Is.EqualTo((1, 0, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void MentalMisstepCountsTheXThatWasChosen()
        {
            var game = new TestGame(2).Main();
            var ring = game.Cast(0, Real("Sol Ring"), "C");
            Play(game, 1, "Mental Misstep", "U", null, null, On(ring));
            Finish(game);
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Graveyard));
            var ballista = Play(game, 0, "Walking Ballista", "CC", x: 1);
            HandOver(game, 1);
            game.GiveMana(1, "U");
            game.AssertRejected(new CastSpell(1, game.Put(1, Real("Mental Misstep"), ZoneType.Hand).InstanceId, 0, new[] { On(ballista) }), "");
        }

        [Test]
        public void SyrKonradSeesCreaturesDieAndCardsMove()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Syr Konrad, the Grim"));
            var bear = game.Put(1, Bear);
            Kill(game, bear);
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            for (var i = 0; i < 2; i++) game.PutOnTop(1, Bear);
            game.PutOnTop(1, Forest);
            game.Cast(0, Sorcery("Target player mills three cards."), "G", At(1));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            var dead = game.Put(0, Bear, ZoneType.Graveyard);
            Play(game, 0, "Reanimate", "B", null, null, On(dead));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(36), "It left the graveyard.");
            game.Cast(0, Sorcery("Create a 1/1 green Saproling creature token.\nEach player sacrifices a creature token of their choice."), "G");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(35), "A token dies, but it is no card.");
            game.Cast(0, Sorcery("Target player discards a card."), "G", At(1));
            var hand = game.Put(1, Bear, ZoneType.Hand);
            Finish(game, "Bear");
            Assert.That((hand.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 34)));
        }

        [Test]
        public void MayhemDevilSeesTreasuresAndFetchLands()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Mayhem Devil"));
            game.Cast(0, Sorcery("Create a Treasure token."), "G");
            Finish(game);
            var treasure = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == treasure.InstanceId));
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            var wilds = game.Put(1, TestCards.EvolvingWilds);
            HandOver(game, 1);
            game.Use(1, wilds, "Search");
            Finish(game, "P1", "Find");
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void CursedMirrorIsACreatureOnlyThisTurn()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Creature(5, 5, "Trample"));
            var mirror = Play(game, 0, "Cursed Mirror", "RCC");
            Finish(game, "Beast", "Creature", "Yes");
            Assert.That((mirror.Power, mirror.HasKeyword(Keyword.Haste), mirror.HasKeyword(Keyword.Trample)), Is.EqualTo((5, true, true)));
            game.Attack((mirror, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((mirror.Name, mirror.IsCreature, mirror.Effective.ManaOptions.Count), Is.EqualTo(("Cursed Mirror", false, 1)));
        }

        [Test]
        public void ChannelingBoseijuIsNoSpell()
        {
            var game = new TestGame(2).Main();
            game.Put(0, TestCards.WithStats(MockDecks.Card("Legend", "{G}", "Legendary Creature — Beast", ""), "3", "3"));
            var boseiju = game.Put(0, Real("Boseiju, Who Endures"), ZoneType.Hand);
            var ring = game.Put(1, Real("Sol Ring"));
            game.GiveMana(0, "G");
            game.Use(0, boseiju, "Destroy target artifact", On(ring));
            Assert.That(boseiju.Zone, Is.EqualTo(ZoneType.Graveyard));
            HandOver(game, 1);
            game.GiveMana(1, "UU");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == game.Put(1, TestCards.Counterspell, ZoneType.Hand).InstanceId), Is.False);
            Finish(game, "Find Forest", "Yes");
            Assert.That((ring.Zone, game.Named(1, "Forest").Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        // ---------------------------------------------------------------- More staples

        [Test]
        public void GemstoneCavernsBeginOnTheBattlefieldForWhoeverDoesNotStart([Values] bool isStarting)
        {
            var seats = Enumerable.Range(0, 2).Select(i => new PlayerSeat("P" + i, new CardDefinition[0], Enumerable.Repeat(i == 0 ? Real("Gemstone Caverns") : Forest, 60))).ToList();
            var engine = new GameEngine(5, seats, new GameOptions { StartingPlayerId = isStarting ? 0 : 1 });
            engine.Start();
            var asked = 0;
            while (engine.State.PendingChoice != null)
            {
                var isMulligan = engine.State.PendingChoice.Type == ChoiceType.Mulligan;
                if (!isMulligan) asked++;
                Assert.That(engine.SubmitAction(new ResolveChoice(engine.State.DecisionPlayerId, engine.State.PendingChoice.Id, isMulligan || asked <= 2 ? 0 : 1)).IsAccepted);
            }
            var player = engine.State.GetPlayer(0);
            if (isStarting)
            {
                Assert.That((asked, player.Battlefield.Count, player.Hand.Count), Is.EqualTo((0, 0, 7)));
                return;
            }
            Assert.That((player.Battlefield.Count, player.Hand.Count, player.Battlefield[0].GetCounters("luck")), Is.EqualTo((1, 5, 1)), "One card is on the battlefield and one was exiled for it.");
        }

        [Test]
        public void AnOppositionAgentTakesWhatATutorFinds()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Opposition Agent"));
            var bolt = game.PutOnTop(0, TestCards.LightningBolt);
            Play(game, 0, "Demonic Tutor", "BC");
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "The agent's controller searches.");
            Finish(game, "Lightning Bolt");
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            Play(game, 1, bolt, "G", null, null, At(0));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "Mana of any color casts it.");
        }

        [Test]
        public void AFetchLandUnderAvenMindcensorLooksAtFourCards([Values(3, 4)] int bears)
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Aven Mindcensor"));
            for (var i = 0; i < bears; i++) game.PutOnTop(0, Bear);
            var land = game.Put(0, Real("Fabled Passage"));
            game.Use(0, land, "Search");
            Finish(game, "Forest");
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name == "Forest"), Is.EqualTo(4 - bears));
        }

        [Test]
        public void ASecondOneRingStartsWithoutBurden()
        {
            var game = new TestGame(2).Main();
            var first = game.Put(0, Real("The One Ring"));
            Effects(game).AddCounters(first.InstanceId, "burden", 3);
            var second = Play(game, 0, "The One Ring", "CCCC");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "The legend rule asks which one stays.");
            var index = game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == second.InstanceId);
            game.Choose(index < 0 ? 1 : index);
            Finish(game);
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }), "");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(40), "The new ring has no counters yet.");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "R");
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }));
        }

        [Test]
        public void MazeOfIthUntapsAnAttackerAfterItsDamage()
        {
            var game = new TestGame(2).Main();
            var maze = game.Put(0, Real("Maze of Ith"));
            var bear = game.Put(0, Bear);
            game.Fight(bear, At(1));
            while (game.State.Step != TurnStep.CombatDamage) game.Pass();
            Assert.That((game.Player(1).Life, bear.IsTapped), Is.EqualTo((38, true)));
            game.Use(0, maze, "Untap", On(bear));
            Finish(game);
            Assert.That(bear.IsTapped, Is.False);
        }

        [Test]
        public void AggravatedAssaultWithBearUmbraAttacksAgainAndAgain()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var assault = game.Put(0, Real("Aggravated Assault"));
            Effects(game).Attach(game.Put(0, Real("Bear Umbra")).InstanceId, bear.InstanceId);
            var lands = Enumerable.Range(0, 5).Select(i => game.Put(0, MockDecks.BasicLand('R'))).ToList();
            for (var round = 1; round <= 4; round++)
            {
                game.Fight(bear, At(1));
                Assert.That(lands.All(l => !l.IsTapped), Is.True);
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That((game.Player(1).Life, bear.IsTapped), Is.EqualTo((40 - 4 * round, true)));
                foreach (var land in lands) game.Submit(new TapForMana(0, land.InstanceId));
                game.Use(0, assault, "Untap all");
                Finish(game);
                Assert.That((bear.IsTapped, game.State.ActivePlayerId), Is.EqualTo((false, 0)));
            }
        }

        [Test]
        public void AdelineAttacksEveryOpponent([Values] bool isAdelineAttacking)
        {
            var game = new TestGame().Main();
            var adeline = game.Put(0, Real("Adeline, Resplendent Cathar"));
            var bear = game.Put(0, Bear);
            game.Attack((isAdelineAttacking ? adeline : bear, At(2)));
            Finish(game);
            var tokens = game.State.Combat.Attackers.Where(a => game.State.GetCard(a.CardId).IsToken).ToList();
            Assert.That(string.Join(",", tokens.Select(a => a.Target.PlayerId).OrderBy(i => i)), Is.EqualTo("1,2,3"));
            Assert.That((adeline.Power, tokens.All(t => game.State.GetCard(t.CardId).IsTapped)), Is.EqualTo((5, true)));
        }

        [Test]
        public void TerrorOfThePeaksCostsLifeAndRemembersPower()
        {
            var game = new TestGame(2).Main();
            var terror = game.Put(0, Real("Terror of the Peaks"));
            var giant = game.Cast(0, Named("Giant", 5, 5), "G");
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "The trigger wants a target.");
            game.Say("P1");
            Play(game, 1, Instant("Destroy target creature."), "G", On(giant));
            Finish(game);
            Assert.That((giant.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 35)), "The power it had last counts.");
            Effects(game).ChangeLife(1, -33);
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { On(terror) }), "");
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }));
        }

        [Test]
        public void TheMeathookMassacreSeesWhatItKills()
        {
            var game = new TestGame(3).Main();
            for (var i = 0; i < 2; i++) game.Put(0, Bear);
            for (var i = 0; i < 3; i++) game.Put(1, Bear);
            var giant = game.Put(2, Named("Giant", 3, 3));
            Play(game, 0, "The Meathook Massacre", "BBCC", null, 2);
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("43,38,38"));
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((1, 1)));
        }

        [Test]
        public void ToxicDelugeKillsWhatIsIndestructible()
        {
            var game = new TestGame(2).Main();
            var god = game.Put(1, Creature(3, 3, "Indestructible"));
            var spell = game.Put(0, Real("Toxic Deluge"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 41), "");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "The life is a cost.");
            Finish(game);
            Assert.That(god.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ArcaneDenialOnOnesOwnSpellDrawsThree()
        {
            var game = new TestGame(2).Main();
            var bear = game.Cast(0, Bear, "GC");
            Play(game, 0, "Arcane Denial", "UC", null, null, On(bear));
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            for (var i = 0; i < 40 && game.State.ActivePlayerId == 0; i++) game.Pass();
            Finish(game, "2", "two", "Draw");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3), "At the beginning of the next turn's upkeep, whoever's turn it is.");
        }

        [Test]
        public void ExsanguinateGainsWhatEverybodyLost()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(1, -37);
            Play(game, 0, "Exsanguinate", "BBCCCCC", null, 5);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).HasLost, game.Player(2).Life), Is.EqualTo((55, true, 35)));
        }

        [Test]
        public void TormentOfHailfireAsksEachOpponentEachTime()
        {
            var game = new TestGame(3).Main();
            FillHand(game, 1, 1);
            EmptyHand(game, 2);
            game.Put(1, Forest);
            var ring = game.Put(2, Artifact("Ring"));
            Play(game, 0, "Torment of Hailfire", "BBCCC", null, 3);
            Finish(game, "iscard", "acrifice");
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count, game.Player(1).Battlefield.Count), Is.EqualTo((34, 0, 1)), "Lands do not count.");
            Assert.That((game.Player(2).Life, ring.Zone), Is.EqualTo((34, ZoneType.Graveyard)));
        }

        [Test]
        public void AngerNeedsAMountainAndBloodMoonMakesOne()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Anger"), ZoneType.Graveyard);
            var land = game.Put(0, Real("Fabled Passage"));
            var bear = game.Put(0, Bear);
            Assert.That(bear.HasKeyword(Keyword.Haste), Is.False);
            game.Put(1, Real("Blood Moon"));
            Assert.That((bear.HasKeyword(Keyword.Haste), land.Effective.HasType("Mountain")), Is.EqualTo((true, true)));
        }

        [Test]
        public void PhyrexianMetamorphAsASkullclamp()
        {
            var game = new TestGame(2).Main();
            game.Put(1, TestCards.Skullclamp);
            var copy = Play(game, 0, "Phyrexian Metamorph", "UCCC");
            Finish(game, "Skullclamp");
            Assert.That((copy.Name, copy.IsCreature, copy.Effective.HasType("Artifact")), Is.EqualTo(("Skullclamp", false, true)));
            var elf = game.Put(0, Named("Elf", 1, 1));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "C");
            game.Use(0, copy, "Equip", On(elf));
            Finish(game);
            Assert.That((elf.Zone, copy.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 2)));
        }

        [Test]
        public void RoamingThroneAndPanharmoniconAddUp()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Panharmonicon"));
            var throne = Play(game, 0, "Roaming Throne", "CCCC");
            Finish(game, "Elemental");
            Assert.That(throne.Effective.HasType("Elemental"), Is.True);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Creature(2, 2, "When this creature enters, draw a card.", "Elemental"), "G");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
            game.Cast(0, Creature(2, 2, "When this creature enters, draw a card.", "Beast"), "G");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(5), "A Beast only counts for the Panharmonicon.");
        }

        [Test]
        public void GoldspanDragonMakesTreasuresWorthTwo()
        {
            var game = new TestGame(2).Main();
            var dragon = game.Put(0, Real("Goldspan Dragon"));
            game.Cast(0, Instant("Target creature gains trample until end of turn."), "G", On(dragon));
            Finish(game);
            var treasure = game.Player(0).Battlefield.Single(c => c.IsToken);
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(t => t.CardId == treasure.InstanceId).ToList();
            game.Submit(ways.Last());
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.Zero);
        }

        [Test]
        public void AkromasWillDoesBothWithACommander([Values] bool hasCommander)
        {
            var game = new TestGame(2).Main();
            var bear = hasCommander ? Commander(game, 0, Bear, ZoneType.Battlefield) : game.Put(0, Bear);
            var will = game.Put(0, Real("Akroma's Will"), ZoneType.Hand);
            game.GiveMana(0, "WCCC");
            if (!hasCommander)
            {
                game.AssertRejected(new CastSpell(0, will.InstanceId, modes: new[] { 0, 1 }), "");
                game.Submit(new CastSpell(0, will.InstanceId, modes: new[] { 1 }));
                Finish(game);
                Assert.That((bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Flying)), Is.EqualTo((true, false)));
                return;
            }
            game.Submit(new CastSpell(0, will.InstanceId, modes: new[] { 0, 1 }));
            Finish(game);
            Assert.That((bear.HasKeyword(Keyword.DoubleStrike), bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true, true)));
            var late = game.Put(0, Bear);
            Assert.That(late.HasKeyword(Keyword.Flying), Is.False, "Only creatures that were there then.");
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((44, 36)));
        }

        [Test]
        public void DisplacerKittenLetsAPlaneswalkerActAgain()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Displacer Kitten"));
            var walker = Play(game, 0, Planeswalker(3, "+1: You gain 2 life."), "G");
            Finish(game);
            for (var i = 1; i <= 3; i++)
            {
                game.Use(0, walker, "gain 2 life");
                Finish(game);
                Assert.That((walker.GetCounters("loyalty"), CanUse(game, walker)), Is.EqualTo((4, false)));
                game.Cast(0, Instant("You gain 1 life."), "G");
                Finish(game, walker.Name);
                Assert.That((walker.GetCounters("loyalty"), CanUse(game, walker)), Is.EqualTo((3, true)));
            }
            Assert.That(game.Player(0).Life, Is.EqualTo(49));
        }

        [Test]
        public void VandalblastSparesOnesOwnArtifacts()
        {
            var game = new TestGame(3).Main();
            var own = game.Put(0, Artifact("Own"));
            var others = new[] { game.Put(1, Artifact("First")), game.Put(2, Creature(1, 1, "Hexproof")), game.Put(2, MockDecks.Card("Third", "{1}", "Artifact", "Hexproof")) };
            Play(game, 0, "Vandalblast", "RCCCC", "Overload");
            Finish(game);
            Assert.That((own.Zone, others[0].Zone, others[1].Zone, others[2].Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void SunTitanReturnsACardWhoseXIsZero()
        {
            var game = new TestGame(2).Main();
            var hydra = game.Put(0, MockDecks.Card("Orb", "{X}{X}{2}", "Artifact", "This artifact enters with X charge counters on it."), ZoneType.Graveyard);
            var large = game.Put(0, Artifact("Large", 4), ZoneType.Graveyard);
            game.Put(0, Artifact("Small", 3), ZoneType.Graveyard);
            var titan = Play(game, 0, "Sun Titan", "WWCCCC");
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Large")), Is.False);
            Finish(game, "Orb");
            Assert.That((hydra.Zone, hydra.GetCounters("charge"), large.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Graveyard)));
            Kill(game, titan);
            Assert.That(titan.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void BlindObedienceTapsTokensAndExtorts()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Blind Obedience"));
            game.Cast(0, Instant("Target opponent creates two 1/1 green Saproling creature tokens."), "GW", At(1));
            Finish(game, "Pay");
            Assert.That((Tokens(game, 1), game.Player(1).Battlefield.All(c => c.IsTapped)), Is.EqualTo((2, true)));
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("42,39,39"), "Extort: each opponent loses 1 life.");
        }

        [Test]
        public void MirrorBoxKeepsLegendsAndMakesThemLarger()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Mirror Box"));
            var legend = MockDecks.Card("Hero", "{G}", "Legendary Creature — Human", "");
            var heroes = Enumerable.Range(0, 3).Select(i => game.Put(0, TestCards.WithStats(legend, "2", "2"))).ToList();
            Finish(game);
            Assert.That(heroes.All(h => h.Zone == ZoneType.Battlefield && h.Power == 5), Is.True, "One for a legend and one for each of the others.");
        }

        [Test]
        public void TalesEndCountersACommanderOrATrigger()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 0, TestCards.WithStats(MockDecks.Card("Hero", "{G}", "Legendary Creature — Human", "When Hero enters, draw a card."), "2", "2"));
            Play(game, 0, boss, "G");
            Play(game, 1, "Tale's End", "UC", null, null, On(boss));
            Finish(game, "Put it into the command zone");
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Command));
            Play(game, 0, boss, "GCC");
            game.PassAround();
            var hand = game.Player(0).Hand.Count;
            Play(game, 1, "Tale's End", "UC", null, null, GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game);
            Assert.That((boss.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void StrionicResonatorCopiesATriggerWithANewTarget()
        {
            var game = new TestGame(2).Main();
            var resonator = game.Put(0, Real("Strionic Resonator"));
            var (first, second) = (game.Put(1, Named("First", 4, 4)), game.Put(1, Named("Second", 4, 4)));
            game.Cast(0, Creature(2, 2, "When this creature enters, destroy target creature an opponent controls."), "G");
            game.PassAround();
            game.Say("First");
            game.GiveMana(0, "CC");
            game.Use(0, resonator, "Copy", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game, "Second", "new", "Change", "Yes");
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void CloudstoneCurioReturnsWhatSharesAType()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Cloudstone Curio"));
            var (land, elf) = (game.Put(0, Forest), game.Put(0, Named("Elf", 1, 1)));
            var second = game.Cast(0, Named("Second", 1, 1), "G");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Forest")), Is.False);
            Finish(game, "Elf", "Return", "Yes");
            Assert.That((elf.Zone, second.Zone, land.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, ZoneType.Battlefield)));
            var ring = game.Cast(0, Artifact("Ring"), "C");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, ring.Zone), Is.EqualTo(((PendingChoice)null, ZoneType.Battlefield)), "Artifacts do not count.");
        }

        [Test]
        public void PossibilityStormUnderRuleOfLawGivesNothing()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Possibility Storm"));
            game.Put(0, Real("Rule of Law"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var other = game.PutOnTop(1, Named("Other", 3, 3));
            var bear = game.Cast(1, Bear, "GC");
            Finish(game);
            Assert.That((bear.Zone, other.Zone, game.Player(1).Battlefield.Count), Is.EqualTo((ZoneType.Library, ZoneType.Library, 0)), "The second spell of the turn cannot be cast.");
        }

        [Test]
        public void KnowledgePoolWithTeferiLocksTheOpponents()
        {
            var game = new TestGame(2).Main();
            for (var p = 0; p < 2; p++) for (var i = 0; i < 3; i++) game.PutOnTop(p, Named("Pool" + p, 3, 3));
            Play(game, 0, "Knowledge Pool", "CCCCCC");
            Finish(game);
            game.Put(0, Real("Teferi, Time Raveler"));
            Assert.That(game.State.Players.SelectMany(p => p.Exile).Count(), Is.EqualTo(6));
            var own = game.Cast(0, Bear, "GC");
            Finish(game, "Pool");
            Assert.That((own.Zone, game.Player(0).Battlefield.Count(c => c.Name.StartsWith("Pool"))), Is.EqualTo((ZoneType.Exile, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bear = game.Cast(1, Bear, "GC");
            Finish(game, "Pool", "Bear");
            Assert.That((bear.Zone, game.Player(1).Battlefield.Count), Is.EqualTo((ZoneType.Exile, 0)), "Nobody else may cast while an ability resolves.");
        }

        [Test]
        public void JeskasWillWithACommander()
        {
            var game = new TestGame(3).Main();
            Commander(game, 0, Bear, ZoneType.Battlefield);
            FillHand(game, 1, 5);
            var will = game.Put(0, Real("Jeska's Will"), ZoneType.Hand);
            var top = Enumerable.Range(0, 3).Select(i => game.PutOnTop(0, TestCards.LightningBolt)).ToList();
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, will.InstanceId, targets: new[] { At(1) }, modes: new[] { 0, 1 }));
            Finish(game);
            Assert.That((game.Player(0).ManaPool.Total, top.All(c => c.Zone == ZoneType.Exile)), Is.EqualTo((5, true)));
            foreach (var bolt in top) game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(2) }));
            Finish(game);
            Assert.That((game.Player(2).Life, game.Player(0).ManaPool.Total), Is.EqualTo((31, 2)));
        }

        [Test]
        public void DeflectingSwatTakesACounterspellToItself()
        {
            var game = new TestGame(2).Main();
            Commander(game, 0, Named("Boss", 2, 2), ZoneType.Battlefield);
            var bear = game.Cast(0, Bear, "GC");
            HandOver(game, 1);
            var counterspell = game.Cast(1, TestCards.Counterspell, "UU", On(bear));
            var swat = Play(game, 0, "Deflecting Swat", "", "Without paying its mana cost", null, On(counterspell));
            Finish(game, "Deflecting Swat");
            Assert.That((bear.Zone, swat.Zone, counterspell.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void WhoeverLeavesGivesBackWhatWasStolen()
        {
            var game = new TestGame(3).Main();
            var stolen = game.Put(0, Named("Stolen", 3, 3));
            Take(game, 1, stolen);
            var dead = game.Put(2, Named("Dead", 3, 3), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Play(game, 1, "Reanimate", "B", null, null, On(dead));
            Finish(game);
            var lent = game.Put(1, Named("Lent", 3, 3));
            Take(game, 2, lent);
            Assert.That((stolen.ControllerId, dead.ControllerId, lent.ControllerId), Is.EqualTo((1, 1, 2)));
            game.Submit(new Concede(1));
            Finish(game);
            Assert.That((stolen.ControllerId, stolen.Zone), Is.EqualTo((0, ZoneType.Battlefield)), "The effect that gave control ends.");
            Assert.That(dead.Zone, Is.EqualTo(ZoneType.Exile), "Nothing gave control, so it is exiled.");
            Assert.That(game.State.Players[2].Battlefield.Any(c => c.Name == "Lent"), Is.False, "Cards of the player leave the game.");
        }

        [Test]
        public void FierceGuardianshipIsFreeWithAnyCommander()
        {
            var game = new TestGame(2).Main();
            var boss = Commander(game, 1, Named("Boss", 2, 2), ZoneType.Battlefield);
            Take(game, 0, boss);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var shock = game.Cast(1, TestCards.LightningBolt, "R", At(0));
            Play(game, 0, "Fierce Guardianship", "", "Without paying its mana cost", null, On(shock));
            Finish(game);
            Assert.That((game.Player(0).Life, shock.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void StonySilenceStopsTreasuresAndEquipment()
        {
            var game = new TestGame(2).Main();
            game.Cast(0, Instant("Create a Treasure token."), "G");
            Finish(game);
            var treasure = game.Player(0).Battlefield.Single(c => c.IsToken);
            var clamp = game.Put(0, TestCards.Skullclamp);
            game.Put(0, Bear);
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, clamp), Is.True);
            game.Put(1, Real("Stony Silence"));
            Assert.That(CanUse(game, clamp), Is.False);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(t => t.CardId == treasure.InstanceId), Is.False);
        }

        // ---------------------------------------------------------------- More combos

        private static void TapAll(TestGame game, System.Collections.Generic.IEnumerable<CardInstance> lands)
        {
            foreach (var land in lands.Where(l => l.Zone == ZoneType.Battlefield && !l.IsTapped).ToList()) game.Submit(new TapForMana(land.ControllerId, land.InstanceId));
        }

        [Test]
        public void WorldgorgerDragonAndAnimateDeadMakeManaWithoutLimit()
        {
            var game = new TestGame(2).Main();
            var lands = Enumerable.Range(0, 3).Select(i => game.Put(0, Forest)).ToList();
            var dragon = game.Put(0, Real("Worldgorger Dragon"), ZoneType.Graveyard);
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            var aura = Play(game, 0, "Animate Dead", "BC", null, null, On(dragon));
            game.PassAround();
            for (var round = 1; round <= 3; round++)
            {
                for (var i = 0; i < 20 && dragon.Zone != ZoneType.Battlefield; i++)
                {
                    if (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Worldgorger"))));
                    else game.PassAround();
                }
                Assert.That((dragon.Zone, aura.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
                Assert.That((dragon.Power, dragon.ControllerId), Is.EqualTo((6, 0)));
                TapAll(game, game.Player(0).Battlefield.Where(c => c.Name == "Forest"));
                Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3 * round));
                for (var i = 0; i < 20 && dragon.Zone == ZoneType.Battlefield; i++) game.PassAround();
            }
            Finish(game, "Bear");
            Assert.That((bear.Zone, bear.ControllerId, dragon.Zone, aura.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Graveyard, ZoneType.Battlefield)));
            Assert.That(lands.All(l => l.Zone == ZoneType.Battlefield && !l.IsTapped), Is.True);
        }

        [Test]
        public void ADragonThatLeavesFirstExilesForGood()
        {
            var game = new TestGame(2).Main();
            var land = game.Put(0, Forest);
            var dragon = game.Cast(0, Real("Worldgorger Dragon"), "RRRCCC");
            game.PassAround();
            Play(game, 1, Instant("Destroy target creature."), "G", On(dragon));
            Finish(game);
            Assert.That((dragon.Zone, land.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile)), "Its last ability had nothing to return yet.");
        }

        [Test]
        public void ARelicWarderAndAnimateDeadGoInCircles()
        {
            var game = new TestGame(2).Main();
            var warder = game.Put(0, Real("Leonin Relic-Warder"), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Drain", "{B}", "Enchantment", "Whenever a creature you control dies, each opponent loses 1 life."));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            Play(game, 0, "Animate Dead", "BC", null, null, On(warder));
            for (var i = 0; i < 100 && game.Player(1).Life > 35; i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Animate Dead") || o.Contains("Relic-Warder"))));
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
            Finish(game, "Bear");
            Assert.That((bear.Zone, warder.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void CombatCelebrantWithHelmOfTheHostWinsInOneTurn()
        {
            var game = new TestGame(2).Main();
            var celebrant = game.Put(0, Real("Combat Celebrant"));
            Equip(game, 0, Real("Helm of the Host"), celebrant);
            for (var combat = 1; combat <= 5; combat++)
            {
                for (var i = 0; i < 20 && game.State.Decision != DecisionType.DeclareAttackers; i++)
                {
                    if (game.State.PendingChoice != null) game.Choose(0);
                    else game.PassAround();
                }
                Assert.That(Tokens(game, 0), Is.EqualTo(combat));
                var attackers = game.Player(0).Battlefield.Where(c => c.Name == "Combat Celebrant" && !c.IsTapped).ToList();
                game.Submit(new DeclareAttackers(0, attackers.Select(a => new AttackDeclaration(a.InstanceId, At(1))).ToArray()));
                Finish(game, "xert");
                for (var i = 0; i < 30 && !game.State.IsGameOver && game.State.Step != TurnStep.EndOfCombat; i++)
                {
                    if (game.State.PendingChoice != null) game.Choose(0);
                    else if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1));
                    else game.Pass();
                }
                if (game.State.IsGameOver) break;
            }
            Assert.That((game.State.IsGameOver, game.State.WinnerId, game.State.TurnNumber), Is.EqualTo((true, (int?)0, 1)));
        }

        [Test]
        public void SqueeAndFoodChainMakeManaForCreatures()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Food Chain"));
            var squee = game.Put(0, Real("Squee, the Immortal"));
            for (var i = 1; i <= 4; i++)
            {
                var chain = game.Named(0, "Food Chain").Single();
                var way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().FirstOrDefault(t => t.CardId == chain.InstanceId);
                if (way != null) game.Submit(way);
                else game.Use(0, chain, "Exile a creature");
                Finish(game, "Red", "{R}", "R", "Squee");
                Assert.That((squee.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, 3 + i)), "Four mana for a card that costs three.");
                game.Submit(new CastSpell(0, squee.InstanceId));
                Finish(game);
                Assert.That(squee.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void StaffOfDominationWithFiveElves()
        {
            var game = new TestGame(2).Main();
            var staff = game.Put(0, Real("Staff of Domination"));
            var priest = game.Put(0, Real("Priest of Titania"));
            for (var i = 0; i < 4; i++) game.Put(0, Named("Elf", 1, 1, "Elf"));
            for (var i = 1; i <= 5; i++)
            {
                game.Submit(new TapForMana(0, priest.InstanceId));
                game.Use(0, staff, "Untap target creature", On(priest));
                game.Use(0, staff, "Untap Staff");
                Finish(game);
                Assert.That((game.Player(0).ManaPool.Total, staff.IsTapped, priest.IsTapped), Is.EqualTo((i, false, false)));
            }
        }

        [Test]
        public void SwordOfFeastAndFamineWithAggravatedAssault()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            Equip(game, 0, Real("Sword of Feast and Famine"), bear);
            var assault = game.Put(0, Real("Aggravated Assault"));
            var lands = Enumerable.Range(0, 5).Select(i => game.Put(0, MockDecks.BasicLand('R'))).ToList();
            for (var round = 1; round <= 3; round++)
            {
                TapAll(game, lands);
                game.Use(0, assault, "Untap all");
                Finish(game);
                game.Fight(bear, At(1));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Finish(game);
                Assert.That((game.Player(1).Life, game.Player(1).Hand.Count, lands.All(l => !l.IsTapped)), Is.EqualTo((40 - 4 * round, 7 - round, true)));
                if (round < 3) Assert.That(game.State.Step, Is.EqualTo(TurnStep.PostcombatMain));
            }
        }

        [Test]
        public void BloomTenderFreedFromTheReal()
        {
            var game = new TestGame(2).Main();
            var tender = game.Put(0, Real("Bloom Tender"));
            var aura = Equip(game, 0, Real("Freed from the Real"), tender);
            for (var i = 1; i <= 4; i++)
            {
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(t => t.CardId == tender.InstanceId));
                game.Use(0, aura, "Untap");
                Finish(game);
                Assert.That((game.Player(0).ManaPool.Total, tender.IsTapped), Is.EqualTo((i, false)), "Green and blue, and blue is spent.");
            }
        }

        [Test]
        public void ADevotedDruidThatIsAVehicleDoesNotDie()
        {
            var game = new TestGame(2).Main();
            var druid = game.Resolve(0, Real("Devoted Druid"), "GC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(t => t.CardId == druid.InstanceId), Is.False, "It is summoning sick.");
            Play(game, 0, "Swift Reconfiguration", "W", null, null, On(druid));
            Finish(game);
            for (var i = 1; i <= 5; i++)
            {
                game.Submit(new TapForMana(0, druid.InstanceId));
                game.Use(0, druid, "Untap");
                Finish(game);
                Assert.That((game.Player(0).ManaPool.Total, druid.GetCounters(CounterType.MinusOneMinusOne), druid.Zone, druid.IsCreature), Is.EqualTo((i, i, ZoneType.Battlefield, false)));
            }
        }

        [Test]
        public void PiliPalaAndGrandArchitect()
        {
            var game = new TestGame(2).Main();
            var architect = game.Put(0, Real("Grand Architect"));
            var pala = game.Put(0, Real("Pili-Pala"));
            game.GiveMana(0, "U");
            game.Use(0, architect, "becomes blue", On(pala));
            Finish(game);
            Assert.That(pala.Power, Is.EqualTo(2), "It is another blue creature now.");
            for (var i = 1; i <= 3; i++)
            {
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == architect.InstanceId));
                Finish(game, "Pili-Pala");
                Assert.That(pala.IsTapped, Is.True);
                var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(t => t.CardId == pala.InstanceId).ToList();
                Assert.That(ways, Is.Not.Empty);
                game.Submit(ways.First());
                Assert.That((pala.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((false, i)));
            }
        }

        [Test]
        public void PalinchronUnderHighTide()
        {
            var game = new TestGame(2).Main();
            var islands = Enumerable.Range(0, 7).Select(i => game.Put(0, MockDecks.BasicLand('U'))).ToList();
            Play(game, 0, "High Tide", "U");
            Finish(game);
            var bird = game.Put(0, Real("Palinchron"), ZoneType.Hand);
            for (var i = 1; i <= 3; i++)
            {
                TapAll(game, islands);
                game.Submit(new CastSpell(0, bird.InstanceId));
                Finish(game);
                for (var k = 0; k < 10 && game.State.PendingChoice != null; k++) game.Choose(0);
                Assert.That(islands.Count(l => !l.IsTapped), Is.EqualTo(7));
                game.Use(0, bird, "Return Palinchron");
                Finish(game);
                Assert.That((bird.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 3 * i)));
            }
        }

        [Test]
        public void RedcapCrusadeAndAnAltar()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Cathars' Crusade"));
            var altar = game.Put(0, Real("Ashnod's Altar"));
            var redcap = game.Cast(0, Real("Murderous Redcap"), "BRCC");
            Finish(game, "P1");
            Assert.That(redcap.Zone, Is.EqualTo(ZoneType.Battlefield));
            for (var i = 1; i <= 5; i++)
            {
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == altar.InstanceId));
                Finish(game, "P1", "Redcap");
                Assert.That((redcap.Zone, redcap.GetCounters(CounterType.MinusOneMinusOne), Counters(redcap)), Is.EqualTo((ZoneType.Battlefield, 0, 0)), "Counters of both kinds take each other away.");
            }
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(10));
            Assert.That(game.Player(1).Life, Is.LessThan(40 - 5));
        }

        [Test]
        public void ProteanHulkFindsCreaturesForSixManaTogether()
        {
            var game = new TestGame(2).Main();
            var hulk = game.Put(0, Real("Protean Hulk"));
            var found = new[] { game.PutOnTop(0, Artifact("Ring")), game.PutOnTop(0, MockDecks.Creature("One", "{1}", "Beast", 1, 1)), game.PutOnTop(0, MockDecks.Creature("Two", "{2}", "Beast", 1, 1)), game.PutOnTop(0, MockDecks.Creature("Three", "{3}", "Beast", 1, 1)), game.PutOnTop(0, MockDecks.Creature("Four", "{4}", "Beast", 1, 1)) };
            Effects(game).Destroy(new[] { hulk.InstanceId });
            game.Notice();
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Ring")), Is.False);
            game.Say("Three", "Two");
            Assert.That(game.State.PendingChoice == null || !game.Options.Any(o => o.Contains("Four")), Is.True, "One mana is left.");
            Finish(game, "One");
            Assert.That(string.Join(",", found.Where(c => c.Zone == ZoneType.Battlefield).Select(c => c.Name)), Is.EqualTo("One,Two,Three"));
        }

        [Test]
        public void MindOverMatterRingsATempleBellUntilALibraryIsEmpty()
        {
            var game = new TestGame(2).Main();
            var mind = game.Put(0, Real("Mind Over Matter"));
            var bell = game.Put(0, Real("Temple Bell"));
            ClearLibrary(game, 1, 5);
            for (var i = 0; i < 6 && !game.State.IsGameOver; i++)
            {
                game.Use(0, bell, "draws a card");
                Finish(game);
                if (game.State.IsGameOver) break;
                game.Use(0, mind, "tap or untap", On(bell));
                Finish(game, "Untap");
                Assert.That(bell.IsTapped, Is.False);
            }
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)));
        }

        [Test]
        public void ChainOfSmogOnOneselfWithAnEmptyHand([Values] bool isOnyx)
        {
            var game = new TestGame(3).Main();
            game.Put(0, isOnyx ? Real("Professor Onyx") : Real("Witherbloom Apprentice"));
            EmptyHand(game, 0);
            Play(game, 0, "Chain of Smog", "BC", null, null, At(0));
            for (var i = 0; i < 400 && game.State.Players.Count(p => !p.HasLost) > 1 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Copy") || o.Contains("Yes") || o.Contains("P0"))));
            }
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)));
        }

        [Test]
        public void TimeSieveAndThopterAssemblyTakeTurnsForever()
        {
            var game = new TestGame(2).Main();
            var sieve = game.Put(0, Real("Time Sieve"));
            var assembly = game.Put(0, Real("Thopter Assembly"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            for (var i = 1; i <= 3; i++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain);
                Assert.That((game.State.ActivePlayerId, assembly.Zone, Tokens(game, 0)), Is.EqualTo((0, ZoneType.Hand, 5)));
                game.Use(0, sieve, "extra turn");
                Finish(game, "Thopter");
                Assert.That(Tokens(game, 0), Is.Zero);
                game.GiveMana(0, "CCCCCC");
                game.Submit(new CastSpell(0, assembly.InstanceId));
                Finish(game);
                game.AdvanceTo(TurnStep.Upkeep);
            }
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
        }

        [Test]
        public void AdNauseamUnderAngelsGraceGoesBelowZero()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, "Angel's Grace", "W");
            Finish(game);
            Effects(game).ChangeLife(0, -35);
            ClearLibrary(game, 0, 0);
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Artifact("Ring" + i, 3));
            Play(game, 0, "Ad Nauseam", "BBCCC");
            for (var i = 0; i < 30 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Yes") || o.Contains("Reveal") || o.Contains("Repeat") || o.Contains("Continue"))));
            }
            Assert.That((game.Player(0).Life, game.Player(0).HasLost, game.Player(0).Hand.Count(c => c.Name.StartsWith("Ring"))), Is.EqualTo((-7, false, 4)));
            game.GiveMana(1, "R");
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            HandOver(game, 1);
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(-10), "The damage does not reduce it to less than 1, because it is less already.");
            game.AdvanceTo(TurnStep.Cleanup);
            for (var i = 0; i < 20 && !game.State.IsGameOver; i++) { if (game.State.PendingChoice != null) game.Choose(0); else if (game.State.Decision == DecisionType.Priority) game.Pass(); else break; }
            Assert.That(game.Player(0).HasLost, Is.True, "It ends with the turn.");
        }

        [Test]
        public void VitoAndExquisiteBlood()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Vito, Thorn of the Dusk Rose"));
            game.Put(0, Real("Exquisite Blood"));
            game.Cast(0, Instant("You gain 1 life."), "G");
            for (var i = 0; i < 1000 && !game.State.IsGameOver && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(0);
            }
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)));
        }

        [Test]
        public void NivMizzetWithCuriosity()
        {
            var game = new TestGame(2).Main();
            var niv = game.Put(0, Real("Niv-Mizzet, Parun"));
            Equip(game, 0, Real("Curiosity"), niv);
            game.Cast(0, Instant("You gain 1 life."), "G");
            for (var i = 0; i < 400 && !game.State.IsGameOver && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("P1") || o.Contains("Draw") || o.Contains("Yes"))));
            }
            Assert.That((game.State.IsGameOver, game.State.WinnerId, game.Player(1).Life), Is.EqualTo((true, (int?)0, 0)));
        }

        [Test]
        public void TheGitrogMonsterWithDakmorSalvage()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("The Gitrog Monster"));
            var outlet = game.Put(0, MockDecks.Card("Outlet", "{B}", "Enchantment", "Discard a card: Add {B}."));
            EmptyHand(game, 0);
            ClearLibrary(game, 0);
            for (var i = 0; i < 6; i++) game.PutOnTop(0, i % 2 == 0 ? Bear : Forest);
            var salvage = game.Put(0, Real("Dakmor Salvage"), ZoneType.Hand);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == outlet.InstanceId));
            Finish(game, "Dredge", "Dakmor");
            Assert.That(salvage.Zone, Is.EqualTo(ZoneType.Hand), "Dredged instead of the draw.");
            Assert.That(game.Player(0).Graveyard.Count(c => c.Name == "Forest"), Is.GreaterThanOrEqualTo(1));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1).Or.EqualTo(2));
        }

        [Test]
        public void SelvalaWithAnUmbralMantle()
        {
            var game = new TestGame(2).Main();
            var selvala = game.Put(0, Real("Selvala, Heart of the Wilds"));
            game.Put(0, Named("Giant", 5, 5));
            Equip(game, 0, Real("Umbral Mantle"), selvala);
            game.GiveMana(0, "G");
            for (var i = 1; i <= 4; i++)
            {
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == selvala.InstanceId));
                Answer(game, "Green", "{G}");
                game.Use(0, selvala, "+2/+2");
                Finish(game);
                Assert.That((selvala.IsTapped, selvala.Power), Is.EqualTo((false, 2 + 2 * i)));
            }
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1 + 1 + 1 + 2 + 4), "5, 5, 6 and 8 mana, and 4 spent each time.");
        }

        [Test]
        public void DereviComesFromTheCommandZoneWithoutBeingCast()
        {
            var game = new TestGame(2).Main();
            var derevi = Commander(game, 0, Real("Derevi, Empyrial Tactician"));
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "GWUC");
                game.Use(0, derevi, "Put Derevi");
                Finish(game);
                Assert.That((derevi.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
                Effects(game).Destroy(new[] { derevi.InstanceId });
                Finish(game, "command zone");
                Assert.That(derevi.Zone, Is.EqualTo(ZoneType.Command));
            }
            Play(game, 0, derevi, "GWU");
            Assert.That(derevi.Zone, Is.EqualTo(ZoneType.Stack), "No tax, because it was never cast.");
        }
    }
}

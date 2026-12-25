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
    /// <summary>What the official rulings say about cards that are ranked 4,501 to 5,750 in Commander.</summary>
    public sealed class RulingTests4501To5750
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

        /// <summary>The others pass until this player may act.</summary>
        private static void HandOver(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static void EmptyHand(TestGame game, int player) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);


        [Test]
        public void LilianasTriumphAsksForALilianaAtTheEnd()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Liliana", "{B}", "Legendary Planeswalker — Liliana", "", loyalty: 3));
            game.Put(1, Bear);
            var hands = game.Player(2).Hand.Count;
            game.Cast(0, Real("Liliana's Triumph"), "BC");
            AnswerAll(game);
            Assert.That((game.Player(2).Hand.Count - hands, game.Player(1).Battlefield.Count), Is.EqualTo((-1, 0)));
        }

        [Test]
        public void LightOfPromiseComesTooLateForLethalDamage()
        {
            var game = new TestGame().Main();
            var link = game.Put(0, Creature(2, 2, "Lifelink"));
            game.Cast(0, Real("Light of Promise"), "WCC", On(link));
            game.ResolveStack();
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            AnswerAll(game);
            Assert.That(Counters(link), Is.EqualTo(3));
            var foe = game.Put(1, Creature(5, 5));
            game.Fight(link, At(1), foe);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((link.Zone, foe.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 48)));
        }

        [Test]
        public void ViciousRumorsHurtsBeforeItDiscards()
        {
            var game = new TestGame().Main();
            var (library, hand) = (game.Player(1).Library.Count, game.Player(1).Hand.Count);
            game.Cast(0, Real("Vicious Rumors"), "B");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(1).Library.Count - library, game.Player(1).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((39, -1, -1, 41)));
        }

        [Test]
        public void GoblinRabblemasterCountsAttackersOnce()
        {
            var game = new TestGame().Main();
            var master = game.Put(0, Real("Goblin Rabblemaster"));
            var tired = game.Put(0, Creature(1, 1, subtype: "Goblin"));
            Effects(game).SetTapped(tired.InstanceId, true);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(master.InstanceId, At(1))), "");
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(master.InstanceId, At(1)), new AttackDeclaration(token.InstanceId, At(2))));
            game.ResolveStack();
            Assert.That(Stats(master), Is.EqualTo((3, 2)));
            Effects(game).Destroy(new[] { token.InstanceId });
            Assert.That(Stats(master), Is.EqualTo((3, 2)));
        }

        [Test]
        public void KeigaKeepsWhatItTook()
        {
            var game = new TestGame().Main();
            var (keiga, foe) = (game.Put(0, Real("Keiga, the Tide Star")), game.Put(1, Bear));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(keiga));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((keiga.Zone, foe.ControllerId), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void TidalBarracudaStopsOpponentsOnlyOnYourTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tidal Barracuda"));
            var instant = game.Put(1, Instant("You gain 1 life."), ZoneType.Hand);
            HandOver(game, 1);
            game.GiveMana(1, "G");
            game.AssertRejected(new CastSpell(1, instant.InstanceId), "");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var bear = game.Put(2, Bear, ZoneType.Hand);
            HandOver(game, 2);
            game.GiveMana(2, "GC");
            game.Submit(new CastSpell(2, bear.InstanceId));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void JackdawSaviorSeesOthersDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Jackdaw Savior"));
            game.Put(0, Creature(1, 1, "Flying"));
            var (one, two) = (game.Put(0, Named("One", 1, 1), ZoneType.Graveyard), game.Put(0, Named("Two", 1, 1), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            Assert.That(game.State.PendingChoice != null, Is.True);
            AnswerAll(game);
            Assert.That(new[] { one, two }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(1));
        }

        [Test]
        public void MerryDrawsWhenBothAttackDifferentPlayers()
        {
            var game = new TestGame().Main();
            var merry = game.Put(0, Real("Merry, Esquire of Rohan"));
            var legend = game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Human", "", 2, 2));
            var hand = game.Player(0).Hand.Count;
            game.Attack((merry, At(1)), (legend, At(2)));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void PhyrexianRebirthCountsOnlyWhatWasDestroyed()
        {
            var game = new TestGame().Main();
            game.Put(1, Creature(1, 1, "Indestructible"));
            game.Put(1, Bear);
            game.Put(0, Bear);
            game.Put(0, Enchantment("Whenever a creature dies, put a +1/+1 counter on target creature."));
            game.Cast(0, Real("Phyrexian Rebirth"), "WWCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("Horror")), Is.True);
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Horror")));
                else game.ResolveStack();
            }
            Assert.That(Stats(game.Player(0).Battlefield.Single(c => c.IsToken)), Is.EqualTo((4, 4)));
        }

        [Test]
        public void UmbraMysticSavesAurasOnAuras()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Umbra Mystic"));
            var bear = game.Put(0, Bear);
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(bear));
            Assert.That((bear.Zone, aura.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            var artifact = game.Put(0, Artifact("Stone"));
            var second = game.Put(0, Aura("Enchant artifact\nEnchanted artifact has \"{T}: Add {G}.\""));
            Effects(game).Attach(second.InstanceId, artifact.InstanceId);
            game.Resolve(0, Sorcery("Destroy target artifact."), "G", On(artifact));
            Assert.That((artifact.Zone, second.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void OmniChangelingKeepsChangeling()
        {
            var game = new TestGame().Main();
            game.Put(1, Creature(3, 3, "When this creature enters, you gain 4 life.", "Ox"));
            var clone = game.Cast(0, Real("Omni-Changeling"), "UUCCC");
            AnswerAll(game);
            Assert.That((Stats(clone), clone.Effective.HasType("Elf"), clone.Effective.HasType("Ox"), game.Player(0).Life), Is.EqualTo(((3, 3), true, true, 44)));
        }

        [Test]
        public void CeruleanWispsReplacesTheColors()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, MockDecks.Creature("Elf", "{G}{W}", "Elf", 1, 1));
            Effects(game).SetTapped(elf.InstanceId, true);
            game.Resolve(0, Real("Cerulean Wisps"), "U", On(elf));
            Assert.That((elf.IsTapped, string.Join("", elf.Effective.Colors)), Is.EqualTo((false, "U")));
        }

        [Test]
        public void ObNixilisLooksAtAllCombatDamageTogether()
        {
            var game = new TestGame().Main();
            var nix = game.Put(0, Real("Ob Nixilis, Captive Kingpin"));
            var small = Enumerable.Range(0, 3).Select(_ => game.Put(0, Creature(1, 1))).ToList();
            game.Attack((small[0], At(1)), (small[1], At(1)), (small[2], At(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Counters(nix), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(0, Sorcery("Each opponent loses 1 life."), "G");
            AnswerAll(game);
            Assert.That(Counters(nix), Is.EqualTo(2));
            game.Resolve(0, Sorcery("Each opponent loses 2 life."), "G");
            AnswerAll(game);
            Assert.That((Counters(nix), game.Player(0).Exile.Count), Is.EqualTo((2, 2)));
        }

        [Test]
        public void StormsplitterCopiesCanSplitAgain()
        {
            var game = new TestGame().Main();
            var otter = game.Put(0, Real("Stormsplitter"));
            Effects(game).AddCounters(otter.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Cast(0, Instant("You gain 1 life."), "G");
            game.Resolve(0, Instant("Destroy target creature."), "G", On(otter));
            AnswerAll(game);
            var tokens = game.Named(0, "Stormsplitter");
            Assert.That((tokens.Count, tokens.All(t => t.IsToken && Counters(t) == 0)), Is.EqualTo((2, true)));
            game.Cast(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Named(0, "Stormsplitter").Count, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Named(0, "Stormsplitter").Count, Is.Zero);
        }

        [Test]
        public void KitesailLarcenistNeedsToStay()
        {
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame().Main();
                var foe = game.Put(1, MockDecks.Card("Golem", "{4}", "Artifact Creature — Golem", "Flying", 4, 4));
                var pirate = game.Cast(0, Real("Kitesail Larcenist"), "UCC");
                while (game.State.PendingChoice == null) game.Pass();
                while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Golem"))));
                if (isGone) game.Resolve(0, Instant("Destroy target creature."), "G", On(pirate));
                AnswerAll(game);
                Assert.That((foe.IsCreature, foe.Effective.HasType("Treasure"), foe.Effective.HasType("Golem"), foe.HasKeyword(Keyword.Flying)), Is.EqualTo((isGone, !isGone, isGone, isGone)));
                if (isGone) continue;
                game.Resolve(0, Sorcery("Destroy target creature."), "G", On(pirate));
                Assert.That((foe.IsCreature, foe.Effective.HasType("Treasure")), Is.EqualTo((true, false)));
            }
        }

        [Test]
        public void DesecratedTombMakesOneBatPerMoment()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Desecrated Tomb"));
            for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Exile all cards from all graveyards."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void KayasWrathCountsDestroyedCreaturesOfYours()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(1, 1, "Indestructible"));
            game.Put(0, Bear);
            game.Put(0, Creature(1, 1, "If this creature would die, exile it instead."));
            game.Put(1, Bear);
            game.Resolve(0, Real("Kaya's Wrath"), "WWBB");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void GrimAfflictionProliferatesItsOwnCounter()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(3, 3));
            game.Cast(0, Real("Grim Affliction"), "BCC", On(foe));
            AnswerAll(game);
            Assert.That(foe.GetCounters(CounterType.MinusOneMinusOne), Is.EqualTo(2));
        }

        [Test]
        public void BrallinWorksWithoutBrallin()
        {
            var game = new TestGame().Main();
            var brallin = game.Put(0, Real("Brallin, Skyshark Rider"));
            game.Resolve(0, Sorcery("Discard two cards."), "G");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(brallin));
            AnswerAll(game);
            Assert.That((brallin.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void VizkopaGuildmageAddsUp()
        {
            var game = new TestGame().Main();
            var mage = game.Put(0, Real("Vizkopa Guildmage"));
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "WBC");
                game.Use(0, mage, "Whenever you gain life");
                game.ResolveStack();
            }
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(3).Life), Is.EqualTo((34, 34)));
        }

        [Test]
        public void HazeOfRageDoesNotCountCopies()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.Cast(0, Real("Haze of Rage"), "RC");
            AnswerAll(game);
            Assert.That(bear.Power, Is.EqualTo(4));
            game.Cast(0, Real("Haze of Rage"), "RC");
            AnswerAll(game);
            Assert.That(bear.Power, Is.EqualTo(7));
        }

        [Test]
        public void NighthowlerBecomesACreatureWhenItsHostDies()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(1, Bear, ZoneType.Graveyard);
            var howler = game.Put(0, Real("Nighthowler"), ZoneType.Hand);
            Assert.That(Stats(howler), Is.EqualTo((0, 0)));
            game.GiveMana(0, "BBCC");
            game.Submit(new CastSpell(0, howler.InstanceId, faceIndex: howler.PlayableFaces.Last(), targets: new[] { On(bear) }));
            AnswerAll(game);
            Assert.That((Stats(bear), howler.IsCreature), Is.EqualTo(((3, 3), false)));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(bear));
            Assert.That((howler.Zone, howler.IsCreature, Stats(howler)), Is.EqualTo((ZoneType.Battlefield, true, (2, 2))));
        }

        [Test]
        public void PensiveProfessorComparesTwice()
        {
            foreach (var grows in new[] { false, true })
            {
                var game = new TestGame().Main();
                var professor = game.Put(0, Real("Pensive Professor"));
                game.Resolve(0, Sorcery("You gain 1 life.", "{0}"), "");
                Assert.That(Counters(professor), Is.Zero);
                game.Cast(0, Sorcery("You gain 1 life."), "G");
                if (grows) Effects(game).AddCounters(professor.InstanceId, CounterType.PlusOnePlusOne, 2);
                AnswerAll(game);
                Assert.That(Counters(professor), Is.EqualTo(grows ? 2 : 1));
            }
        }

        [Test]
        public void SeafloorOracleSeesAnotherMerfolkHitAsItDies()
        {
            var game = new TestGame().Main();
            var oracle = game.Put(0, Real("Seafloor Oracle"));
            var other = game.Put(0, Creature(1, 1, subtype: "Merfolk"));
            var foe = game.Put(1, Creature(5, 5));
            var hand = game.Player(0).Hand.Count;
            game.Attack((oracle, At(1)), (other, At(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(foe.InstanceId, oracle.InstanceId)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((oracle.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void JoragaWarcallerCountsAllItsCounters()
        {
            var game = new TestGame().Main();
            var (caller, elf) = (game.Put(0, Real("Joraga Warcaller")), game.Put(0, Creature(1, 1, subtype: "Elf")));
            Assert.That(Stats(elf), Is.EqualTo((1, 1)));
            Effects(game).AddCounters(caller.InstanceId, CounterType.PlusOnePlusOne, 3);
            Assert.That((Stats(elf), Stats(caller)), Is.EqualTo(((4, 4), (4, 4))));
        }

        [Test]
        public void RemandAlsoTargetsWhatCannotBeCountered()
        {
            foreach (var isSafe in new[] { false, true })
            {
                var game = new TestGame().Main(1);
                var hand = game.Player(0).Hand.Count;
                var spell = game.Cast(1, Sorcery((isSafe ? "This spell can't be countered.\n" : "") + "You gain 1 life."), "G");
                HandOver(game, 0);
                game.Resolve(0, Real("Remand"), "UC", On(spell));
                AnswerAll(game);
                Assert.That((spell.Zone, game.Player(1).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((isSafe ? ZoneType.Graveyard : ZoneType.Hand, isSafe ? 41 : 40, 1)));
            }
        }

        [Test]
        public void NightmareShepherdMakesSmallCopies()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nightmare Shepherd"));
            var goyf = game.Put(0, TestCards.WithStats(MockDecks.Card("Counter", "{1}{G}", "Creature — Ooze", "Counter's power and toughness are each equal to the number of cards in your hand."), "*", "*"));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(goyf));
            AnswerAll(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((goyf.Zone, Stats(token), token.Effective.HasType("Nightmare"), token.Effective.HasType("Ooze")), Is.EqualTo((ZoneType.Exile, (1, 1), true, true)));
        }

        [Test]
        public void EowynNeedsANewHumanBeforeCombat()
        {
            foreach (var isNew in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Éowyn, Shieldmaiden"));
                for (var i = 0; i < 3; i++) game.Put(0, Creature(1, 1, subtype: "Human"));
                var hand = game.Player(0).Hand.Count;
                if (isNew) game.Resolve(0, Creature(1, 1, subtype: "Human"), "G");
                else game.AdvanceTo(TurnStep.PrecombatMain, 0);
                hand = game.Player(0).Hand.Count;
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                AnswerAll(game);
                Assert.That((game.Player(0).Battlefield.Count(c => c.IsToken), game.Player(0).Hand.Count - hand), Is.EqualTo(isNew ? (2, 1) : (0, 0)));
            }
        }

        [Test]
        public void GrumgullyLooksAtCopies()
        {
            var game = new TestGame().Main();
            var grumgully = game.Put(0, Real("Grumgully, the Generous"));
            var human = game.Put(1, Creature(2, 2, subtype: "Human"));
            var clone = game.Cast(0, MockDecks.Card("Copycat", "{G}", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.", 0, 0), "G");
            while (game.State.PendingChoice == null) game.Pass();
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("2/2"))));
            Assert.That((Counters(clone), clone.Name == human.Name), Is.EqualTo((0, true)));
            game.Resolve(0, Bear, "GC");
            Assert.That((Counters(game.Named(0, "Bear").Single()), Counters(grumgully)), Is.EqualTo((1, 0)));
        }

        [Test]
        public void GrumgullyComesTooLateForThoseNextToIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Grumgully, the Generous"), ZoneType.Graveyard);
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Assert.That((bear.Zone, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void UrzaPrinceOfKroogMakesCopiableSoldiers()
        {
            var game = new TestGame().Main();
            var (urza, stone) = (game.Put(0, Real("Urza, Prince of Kroog")), game.Put(0, Artifact("Stone", 2)));
            game.GiveMana(0, "CCCCCC");
            game.Use(0, urza, "Create a token", On(stone));
            game.ResolveStack();
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(token));
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(t => (t.Name, Stats(t), t.Effective.HasType("Soldier"))).ToArray(), Is.EqualTo(new[] { ("Stone", (3, 3), true), ("Stone", (3, 3), true) }));
        }

        [Test]
        public void MageSlayerHitsPlaneswalkersBeforeCombatDamage()
        {
            var game = new TestGame().Main();
            var (slayer, bear) = (game.Put(0, Real("Mage Slayer")), game.Put(0, Bear));
            var walker = game.Put(1, Planeswalker(7));
            Effects(game).Attach(slayer.InstanceId, bear.InstanceId);
            game.Attack((bear, On(walker)));
            game.ResolveStack();
            Assert.That(walker.GetCounters(CounterType.Loyalty), Is.EqualTo(5));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((walker.GetCounters(CounterType.Loyalty), game.Player(1).Life), Is.EqualTo((3, 40)));
        }

        [Test]
        public void ArchetypeOfCourageStopsWhatComesLater()
        {
            var game = new TestGame().Main();
            var archetype = game.Put(0, Real("Archetype of Courage"));
            var foe = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Target creature gains first strike until end of turn."), "G", On(foe));
            Assert.That(foe.HasKeyword(Keyword.FirstStrike), Is.False);
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(archetype));
            Assert.That(foe.HasKeyword(Keyword.FirstStrike), Is.False);
        }

        [Test]
        public void NanogeneConversionKeepsOtherEffects()
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Human", "Vigilance", 4, 4));
            var foe = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Target creature gets +3/+3 until end of turn."), "G", On(foe));
            Effects(game).AddCounters(hero.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Real("Nanogene Conversion"), "UCCC", On(hero));
            Assert.That((foe.Name, Stats(foe), foe.Effective.HasType("Legendary"), foe.HasKeyword(Keyword.Vigilance)), Is.EqualTo(("Hero", (7, 7), false, true)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((foe.Name, Stats(foe)), Is.EqualTo(("Bear", (2, 2))));
        }

        [Test]
        public void AtlaPalaniWithoutCreaturesKeepsTheLibrary()
        {
            var game = new TestGame().Main();
            var atla = game.Put(0, Real("Atla Palani, Nest Tender"));
            game.GiveMana(0, "CC");
            game.Use(0, atla, "Egg");
            game.ResolveStack();
            var count = game.Player(0).Library.Count;
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Library.Count, game.Player(0).Battlefield.Count(c => c.IsCreature)), Is.EqualTo((count, 0)));
        }

        [Test]
        public void ShriekingDrakeMayHaveToReturnItself()
        {
            var game = new TestGame().Main();
            var drake = game.Cast(0, Real("Shrieking Drake"), "U");
            AnswerAll(game);
            Assert.That(drake.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void IchorclawMyrGrowsOnceForTwoBlockers()
        {
            var game = new TestGame().Main();
            var myr = game.Put(0, Real("Ichorclaw Myr"));
            game.Fight(myr, At(1), game.Put(1, Creature(0, 9)), game.Put(1, Creature(0, 9)));
            game.ResolveStack();
            Assert.That(Stats(myr), Is.EqualTo((3, 3)));
        }

        [Test]
        public void CrypticCavesCountsItself()
        {
            var game = new TestGame().Main();
            var caves = game.Put(0, Real("Cryptic Caves"));
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            game.GiveMana(0, "C");
            bool CanDraw() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == caves.InstanceId);
            Assert.That(CanDraw(), Is.False);
            game.Put(0, Forest);
            Assert.That(CanDraw(), Is.True);
            game.Use(0, caves, "Draw a card");
            game.ResolveStack();
            Assert.That(caves.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LabyrinthOfSkophosLeavesTheAttackerBlocked()
        {
            var game = new TestGame().Main();
            var (labyrinth, bear, blocker) = (game.Put(1, Real("Labyrinth of Skophos")), game.Put(0, Bear), game.Put(1, Bear));
            game.Fight(bear, At(1), blocker);
            HandOver(game, 1);
            game.GiveMana(1, "CCCC");
            game.Use(1, labyrinth, "Remove", On(blocker));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, bear.Zone, blocker.Zone), Is.EqualTo((40, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void ShieldOfTheOversoulGoesAloneWhenBothAreDestroyed()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var shield = game.Put(0, Real("Shield of the Oversoul"));
            Effects(game).Attach(shield.InstanceId, bear.InstanceId);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            Assert.That((bear.Zone, shield.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void PhyrexianCensorKnowsTheWholeTurn()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.Resolve(0, Real("Phyrexian Censor"), "WCC");
            var spell = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.AssertRejected(new CastSpell(0, spell.InstanceId), "");
            var phyrexian = game.Resolve(0, Creature(1, 1, subtype: "Phyrexian Rat"), "");
            Assert.That(phyrexian.IsTapped, Is.False);
        }

        [Test]
        public void TaigamCopiesACounteredSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Taigam, Master Opportunist"));
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            var spell = game.Cast(0, Sorcery("You gain 10 life."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, spell.Zone, spell.GetCounters("time")), Is.EqualTo((51, ZoneType.Exile, 4)));
            var other = new TestGame().Main();
            other.Put(0, Real("Taigam, Master Opportunist"));
            other.Resolve(0, Sorcery("You gain 1 life."), "G");
            var second = other.Cast(0, Sorcery("You gain 10 life."), "G");
            other.Resolve(0, Instant("Counter target spell."), "G", On(second));
            AnswerAll(other);
            Assert.That((other.Player(0).Life, second.Zone), Is.EqualTo((51, ZoneType.Graveyard)));
        }

        [Test]
        public void VoidslimeStopsADelayedTriggerForGood()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Exile target creature. Return it to the battlefield under its owner's control at the beginning of the next end step."), "G", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            var trigger = game.State.Stack.Single();
            game.Resolve(0, Real("Voidslime"), "GUU", GameTarget.Ability(trigger.Id));
            game.AdvanceTo(TurnStep.EndStep, 1);
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void SecuritronSquadronBringsItsSquad()
        {
            var game = new TestGame().Main();
            var robot = game.Put(0, Real("Securitron Squadron"), ZoneType.Hand);
            game.GiveMana(0, "WCCCCCCC");
            game.Submit(new CastSpell(0, robot.InstanceId, option: "Squad"));
            AnswerAll(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(t => Counters(t) == 2), Counters(robot)), Is.EqualTo((1, true, 0)));
        }

        [Test]
        public void BrambleSovereignPaysOnlyOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bramble Sovereign"));
            game.GiveMana(0, "GGCCC");
            game.Resolve(0, Creature(3, 3), "");
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void SpikedCorridorAddsToEachDamage()
        {
            var game = new TestGame().Main();
            var room = game.Put(0, Two("Spiked Corridor"));
            game.GiveMana(0, "RCCC");
            game.Use(0, room, "Torture Pit");
            AnswerAll(game);
            game.Resolve(0, TestCards.LightningBolt, "R", At(1));
            game.Resolve(0, Sorcery("~ deals 1 damage to each player."), "G");
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((32, 39)));
        }

        [Test]
        public void LilianaHereticalHealerGoesOnlyOnce()
        {
            var game = new TestGame().Main();
            var liliana = game.Put(0, Two("Liliana, Heretical Healer"));
            game.Put(0, Bear);
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Destroy all Bears."), "G");
            AnswerAll(game);
            Assert.That((liliana.Name, liliana.GetCounters(CounterType.Loyalty), game.Named(0, "Zombie").Count), Is.EqualTo(("Liliana, Defiant Necromancer", 3, 1)));
        }

        [Test]
        public void Probe()
        {
            var game = new TestGame().Main();
            var robot = game.Put(0, Real("Securitron Squadron"), ZoneType.Hand);
            game.GiveMana(0, "WCCCCCCC");
            game.Submit(new CastSpell(0, robot.InstanceId));
            game.Choose(1);
            var x = game.State.PendingChoice == null ? "none" : game.State.PendingChoice.Prompt + string.Join("/", game.Options);
            AnswerAll(game);
            Assert.Fail(x + game.Named(0, "Securitron Squadron").Count);
        }
    }
}

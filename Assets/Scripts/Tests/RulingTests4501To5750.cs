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


        private static bool CanUse(TestGame game, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId);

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
        public void MindFlayerNeedsToStay()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = new TestGame().Main();
                var foe = game.Put(1, Bear);
                var flayer = game.Cast(0, Real("Mind Flayer"), "UUCCC");
                while (flayer.Zone != ZoneType.Battlefield) game.Pass();
                if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
                if (isGone) game.Resolve(0, Instant("Return target creature to its owner's hand."), "G", On(flayer));
                AnswerAll(game);
                Assert.That(foe.ControllerId, Is.EqualTo(isGone ? 1 : 0));
                if (isGone) continue;
                game.Resolve(0, Sorcery("Target opponent gains control of target creature you control."), "G", At(2), On(flayer));
                Assert.That((flayer.ControllerId, foe.ControllerId), Is.EqualTo((2, 1)));
            }
        }

        [Test]
        public void TrainingLooksOnlyAsAttackersAreDeclared()
        {
            var game = new TestGame().Main();
            var torens = game.Put(0, Real("Torens, Fist of the Angels"));
            var (big, small) = (game.Put(0, Creature(3, 3)), game.Put(0, Creature(1, 1)));
            game.Attack((torens, At(1)), (big, At(2)), (small, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(big));
            AnswerAll(game);
            Assert.That(Counters(torens), Is.EqualTo(1));
        }

        [Test]
        public void SliverLegionCountsAllSlivers()
        {
            var game = new TestGame().Main();
            var legion = game.Put(0, Real("Sliver Legion"));
            var (own, foe) = (game.Put(0, Creature(1, 1, subtype: "Sliver")), game.Put(1, Creature(1, 1, subtype: "Sliver")));
            Assert.That((Stats(legion), Stats(own), Stats(foe)), Is.EqualTo(((9, 9), (3, 3), (3, 3))));
        }

        [Test]
        public void GuardianScalelordKeepsItsAbilities()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var dragon = game.Cast(0, Real("Guardian Scalelord"), "WCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            AnswerAll(game);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Flying), dragon.HasKeyword(Keyword.Flying), bear.Effective.Triggers.Count), Is.EqualTo(((3, 3), true, true, 1)));
            var card = game.Put(0, Creature(2, 2), ZoneType.Graveyard);
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void VindictiveVampireSeesOthersDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vindictive Vampire"));
            game.Put(0, Bear);
            game.Put(0, Bear);
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void DeadlyBrewReturnsAnotherCard()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Named("Mine", 2, 2));
            game.Put(1, Bear);
            var brew = game.Cast(0, Real("Deadly Brew"), "BG");
            AnswerAll(game);
            Assert.That((bear.Zone, brew.Zone, game.Player(1).Battlefield.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 0)));
            var again = new TestGame().Main();
            var (mine, other) = (again.Put(0, Named("Mine", 2, 2)), again.Put(0, Named("Other", 2, 2), ZoneType.Graveyard));
            again.Cast(0, Real("Deadly Brew"), "BG");
            AnswerAll(again);
            Assert.That((mine.Zone, other.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void OlorinsSearingLightCountsOnlyOtherSpells()
        {
            foreach (var spells in new[] { 1, 2 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < spells; i++) game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard);
                var (big, small) = (game.Put(1, Creature(4, 4)), game.Put(1, Bear));
                game.Cast(0, Real("Olórin's Searing Light"), "RWCC");
                AnswerAll(game);
                Assert.That((big.Zone, small.Zone, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, spells == 2 ? 36 : 40, 40)));
            }
        }

        [Test]
        public void XuIfitTakesAwayTheEnteringAbilities()
        {
            var game = new TestGame().Main();
            var xu = game.Put(0, Real("Xu-Ifit, Osteoharmonist"));
            var card = game.Put(0, Creature(1, 1, "Flying\nThis creature enters with two +1/+1 counters on it.\nWhen this creature enters, you gain 5 life."), ZoneType.Graveyard);
            game.Use(0, xu, "Return", On(card));
            AnswerAll(game);
            Assert.That((card.Zone, Stats(card), game.Player(0).Life, card.Effective.HasType("Skeleton")), Is.EqualTo((ZoneType.Battlefield, (1, 1), 40, true)));
            game.Resolve(0, Sorcery("Target creature gains flying until end of turn."), "G", On(card));
            Assert.That(card.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void FurnaceOfRathDoublesAfterTheDivision()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Furnace of Rath"));
            var trampler = game.Put(0, Creature(5, 5, "Trample"));
            var blocker = game.Put(1, Creature(3, 3));
            game.Fight(trampler, At(1), blocker);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, trampler.Zone), Is.EqualTo((36, ZoneType.Graveyard)));
            game.Put(0, Real("Furnace of Rath"));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(0, TestCards.LightningBolt, "R", At(2));
            AnswerAll(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(28));
        }

        [Test]
        public void GimlisRecklessMightChecksTwice()
        {
            foreach (var isWeak in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Gimli's Reckless Might"));
                var (one, two) = (game.Put(0, Creature(4, 4)), game.Put(0, Creature(4, 4)));
                var foe = game.Put(1, Creature(2, 2));
                game.Attack((one, At(1)));
                while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("2/2"))));
                if (isWeak) game.Resolve(0, Instant("Destroy target creature."), "G", On(two));
                AnswerAll(game);
                Assert.That((foe.Zone, one.DamageMarked), Is.EqualTo(isWeak ? (ZoneType.Battlefield, 0) : (ZoneType.Graveyard, 2)));
            }
        }

        [Test]
        public void AngelOfSufferingMillsEvenWhenDamageCannotBePrevented()
        {
            var game = new TestGame(librarySize: 20).Main();
            game.Put(0, Real("Angel of Suffering"));
            var library = game.Player(0).Library.Count;
            game.Resolve(0, Sorcery("~ deals 2 damage to each player."), "G");
            Assert.That((game.Player(0).Life, library - game.Player(0).Library.Count), Is.EqualTo((40, 4)));
            game.Put(0, Enchantment("Damage can't be prevented."));
            game.Resolve(0, Sorcery("~ deals 2 damage to each player."), "G");
            Assert.That((game.Player(0).Life, library - game.Player(0).Library.Count), Is.EqualTo((38, 8)));
            var small = new TestGame(librarySize: 9).Main();
            small.Put(0, Real("Angel of Suffering"));
            small.Resolve(0, Sorcery("~ deals 9 damage to each player."), "G");
            Assert.That((small.Player(0).Life, small.Player(0).Library.Count), Is.EqualTo((40, 0)));
        }

        [Test]
        public void PolymorphistsJestKeepsOtherTypes()
        {
            var game = new TestGame().Main();
            var golem = game.Put(1, MockDecks.Card("Golem", "{4}", "Legendary Artifact Creature — Golem", "Flying", 4, 4));
            game.Resolve(0, Instant("Target creature gets +3/+3 until end of turn."), "G", On(golem));
            game.Resolve(0, Real("Polymorphist's Jest"), "UUC", At(1));
            Assert.That((Stats(golem), golem.HasKeyword(Keyword.Flying), golem.Effective.HasType("Artifact"), golem.Effective.HasType("Legendary"), golem.Effective.HasType("Golem"), golem.Effective.HasType("Frog")),
                Is.EqualTo(((4, 4), false, true, true, false, true)));
        }

        [Test]
        public void EntrapmentManeuverCountsTheLastToughness()
        {
            var game = new TestGame().Main(1);
            var (attacker, home) = (game.Put(1, Creature(1, 3)), game.Put(1, Creature(9, 9)));
            game.Attack((attacker, At(0)));
            HandOver(game, 0);
            game.Resolve(0, Instant("Target creature gets +0/+2 until end of turn."), "G", On(attacker));
            HandOver(game, 0);
            game.Cast(0, Real("Entrapment Maneuver"), "WCCC", At(1));
            AnswerAll(game);
            Assert.That((attacker.Zone, home.Zone, game.Named(0, "Soldier").Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 5)));
        }

        [Test]
        public void LongRangeSensorCountsAttackedPlayers()
        {
            var game = new TestGame().Main();
            var sensor = game.Put(0, Real("Long-Range Sensor"));
            var cards = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack((cards[0], At(1)), (cards[1], At(1)), (cards[2], At(2)));
            AnswerAll(game);
            Assert.That(sensor.GetCounters("charge"), Is.EqualTo(2));
        }

        [Test]
        public void CleaverSkaabCopiesASacrificedToken()
        {
            var game = new TestGame().Main();
            var skaab = game.Put(0, Real("Cleaver Skaab"));
            game.Resolve(0, Sorcery("Create a 2/2 black Zombie creature token with flying."), "G");
            var token = game.Named(0, "Zombie").Single();
            Effects(game).AddCounters(token.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "CCC");
            game.Use(0, skaab, "Create two tokens");
            AnswerAll(game);
            var copies = game.Named(0, "Zombie");
            Assert.That((copies.Count, copies.All(c => Stats(c) == (2, 2) && c.HasKeyword(Keyword.Flying))), Is.EqualTo((2, true)));
        }

        [Test]
        public void ObeliskSpiderCountsCreaturesAndNotCounters()
        {
            var game = new TestGame().Main();
            var spider = game.Put(0, Real("Obelisk Spider"));
            game.Put(1, Creature(3, 3));
            game.Put(1, Creature(3, 3));
            game.Resolve(0, Sorcery("Put two -1/-1 counters on each creature you don't control."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((42, 38)));
            var blocker = game.Put(1, Creature(4, 5));
            game.Fight(spider, At(1), blocker);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((spider.Zone, blocker.GetCounters(CounterType.MinusOneMinusOne), game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 1, 42)));
        }

        [Test]
        public void WitherCountsForWhoeverControlsTheCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Obelisk Spider"));
            var wither = game.Put(0, Creature(1, 5, "Wither"));
            game.Fight(wither, At(1), game.Put(1, Creature(1, 5)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void AncestralAngerDoesNotCountItself()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            for (var i = 1; i < 3; i++)
            {
                game.Resolve(0, Real("Ancestral Anger"), "R", On(bear));
                Assert.That(bear.Power, Is.EqualTo(i == 1 ? 3 : 5));
            }
        }

        [Test]
        public void MarisiGoadsEverythingOfThatPlayer()
        {
            var game = new TestGame().Main();
            var marisi = game.Put(0, Real("Marisi, Breaker of the Coil"));
            var (foe, other) = (game.Put(1, Bear), game.Put(2, Bear));
            Effects(game).SetTapped(foe.InstanceId, true);
            game.Attack((marisi, At(1)));
            var instant = game.Put(1, Instant("You gain 1 life."), ZoneType.Hand);
            HandOver(game, 1);
            game.GiveMana(1, "G");
            game.AssertRejected(new CastSpell(1, instant.InstanceId), "");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((foe.Effective.Keywords.Any(k => k.StartsWith("Goaded")), other.Effective.Keywords.Any(k => k.StartsWith("Goaded"))), Is.EqualTo((true, false)));
        }

        [Test]
        public void FumulusSeesItsOwnSacrifice()
        {
            var game = new TestGame().Main();
            var fumulus = game.Put(0, Real("Fumulus, the Infestation"));
            game.Resolve(0, Sorcery("Sacrifice a creature."), "G");
            AnswerAll(game);
            Assert.That((fumulus.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ToweringTitanDoesNotCountWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var titan = game.Put(0, Real("Towering Titan"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 7), ZoneType.Graveyard);
            var wall = game.Put(0, Creature(0, 4));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Assert.That(Counters(titan), Is.EqualTo(4));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(wall));
            Assert.That(Counters(titan), Is.EqualTo(4));
        }

        [Test]
        public void KishlaVillageLooksForLandsThatAreThere()
        {
            var game = new TestGame().Main();
            var village = game.Put(0, Real("Kishla Village"), ZoneType.Graveyard);
            game.Put(0, MockDecks.BasicLand('U'), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all land cards from your graveyard to the battlefield."), "G");
            Assert.That(village.IsTapped, Is.True);
            game.Submit(new PlayLand(0, game.Put(0, Real("Kishla Village"), ZoneType.Hand).InstanceId));
            Assert.That(game.Named(0, "Kishla Village").Count(c => !c.IsTapped), Is.EqualTo(1));
        }

        [Test]
        public void ShanidNeedsLandsToBePlayed()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Shanid, Sleepers' Scourge"));
            var tower = MockDecks.Card("Tower", "", "Legendary Land", "");
            var hand = game.Player(0).Hand.Count;
            game.Put(0, tower, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all land cards from your graveyard to the battlefield."), "G");
            Assert.That(game.State.Stack.Count, Is.Zero);
            game.Submit(new PlayLand(0, game.Put(0, MockDecks.Card("Castle", "", "Legendary Land", ""), ZoneType.Hand).InstanceId));
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((1, 39)));
        }

        [Test]
        public void CrawlingInfestationNeedsToBeThere()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Crawling Infestation"));
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count, Is.Zero);
        }

        [Test]
        public void SarinthSteelseekerMayHideALand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sarinth Steelseeker"));
            var land = game.PutOnTop(0, Forest);
            game.Resolve(0, Artifact("Stone"), "C");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(1);
            game.Choose(0);
            AnswerAll(game);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void RhonasStaysInCombatAlone()
        {
            var game = new TestGame().Main();
            var rhonas = game.Put(0, Real("Rhonas the Indomitable"));
            var other = game.Put(0, Creature(4, 4));
            game.Attack((rhonas, At(1)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(other));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void FrogifyLeavesLaterAbilities()
        {
            var game = new TestGame().Main();
            var golem = game.Put(1, MockDecks.Card("Golem", "{4}", "Legendary Artifact Creature — Golem", "Flying", 4, 4));
            game.Resolve(0, Instant("Target creature gains trample until end of turn."), "G", On(golem));
            game.Cast(0, Real("Frogify"), "UC", On(golem));
            game.ResolveStack();
            game.Resolve(0, Instant("Target creature gains vigilance until end of turn."), "G", On(golem));
            Assert.That((Stats(golem), golem.HasKeyword(Keyword.Trample), golem.HasKeyword(Keyword.Vigilance), golem.Effective.HasType("Artifact"), golem.Effective.HasType("Legendary")), Is.EqualTo(((1, 1), false, true, false, true)));
        }

        [Test]
        public void FloodOfTearsMayPutBackWhatItReturned()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var cards = Enumerable.Range(0, 4).Select(i => game.Put(0, Artifact("Stone" + i))).ToList();
            game.Cast(0, Real("Flood of Tears"), "UUCCCC");
            AnswerAll(game);
            Assert.That(cards.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(1));
        }

        [Test]
        public void WulfgarDoublesItsOwnMelee()
        {
            var game = new TestGame().Main();
            var (wulfgar, bear) = (game.Put(0, Real("Wulfgar of Icewind Dale")), game.Put(0, Bear));
            game.Attack((wulfgar, At(1)), (bear, At(2)));
            AnswerAll(game);
            Assert.That(Stats(wulfgar), Is.EqualTo((8, 8)));
        }

        [Test]
        public void WinotaIgnoresDefender()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Winota, Joiner of Forces"));
            var bear = game.Put(0, Bear);
            var guard = game.PutOnTop(0, Creature(2, 5, "Defender\nWhenever this creature attacks, you gain 9 life.", "Human"));
            game.Attack((bear, At(1)));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((guard.Zone, guard.IsTapped, game.Player(1).Life, game.Player(0).Life, guard.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Battlefield, true, 36, 40, true)));
        }

        [Test]
        public void RuricTharHurtsItsController()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ruric Thar, the Unbowed"));
            game.Cast(0, Sorcery("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(35));
        }

        [Test]
        public void MagmaOpusMayHitAndTapTheSame()
        {
            var game = new TestGame().Main();
            var (foe, land) = (game.Put(1, Creature(5, 5)), game.Put(1, Forest));
            var opus = game.Put(0, Real("Magma Opus"), ZoneType.Hand);
            game.GiveMana(0, "URCCCCCC");
            game.Submit(new CastSpell(0, opus.InstanceId, targets: new[] { On(foe), GameTarget.None, GameTarget.None, GameTarget.None, On(foe), On(land) }));
            AnswerAll(game);
            Assert.That((foe.DamageMarked, foe.IsTapped, land.IsTapped, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((4, true, true, 1)));
        }

        [Test]
        public void PreacherOfTheSchismTriggersTwiceForATie()
        {
            var game = new TestGame().Main();
            var preacher = game.Put(0, Real("Preacher of the Schism"));
            var hand = game.Player(0).Hand.Count;
            game.Attack((preacher, At(1)));
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Effects(game).ChangeLife(1, -10);
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsToken), game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((1, 1, 39)));
            var second = new TestGame().Main();
            var other = second.Put(0, Real("Preacher of the Schism"));
            second.Attack((other, On(second.Put(1, Planeswalker(3)))));
            Assert.That(second.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void SkulkLooksOnlyWhenBlocksAreChosen()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Behind the Scenes"));
            var bear = game.Put(0, Bear);
            var (small, big) = (game.Put(1, Creature(2, 2)), game.Put(1, Creature(3, 3)));
            game.Attack((bear, At(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(big.InstanceId, bear.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(small.InstanceId, bear.InstanceId)));
            game.Resolve(0, Instant("Target creature gets -2/-0 until end of turn."), "G", On(bear));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, bear.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void TendThePestsUsesOneSacrificeForAllCopies()
        {
            var game = new TestGame().Main();
            var big = game.Put(0, Creature(3, 3));
            game.Put(0, Creature(1, 1));
            var pests = game.Cast(0, Real("Tend the Pests"), "BG");
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("3/3")));
            Assert.That(big.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Resolve(0, Instant("Copy target instant or sorcery spell."), "G", On(pests));
            AnswerAll(game);
            Assert.That(game.Named(0, "Pest").Count, Is.EqualTo(6));
        }

        [Test]
        public void MagicMirrorRemembersItsCounters()
        {
            var game = new TestGame().Main(3);
            var mirror = game.Put(0, Real("The Magic Mirror"));
            Effects(game).AddCounters(mirror.InstanceId, "knowledge", 2);
            EmptyHand(game, 3);
            while (game.State.Step != TurnStep.Upkeep) game.Pass();
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("Destroy target artifact."), "G", On(mirror));
            game.PassAround();
            Assert.That((mirror.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void ArwenDiesWithoutHerCounter()
        {
            var game = new TestGame().Main();
            var arwen = game.Resolve(0, Real("Arwen, Mortal Queen"), "GWC");
            var bear = game.Put(0, Bear);
            game.Resolve(0, TestCards.LightningBolt, "R", On(arwen));
            Assert.That(arwen.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "C");
            game.Use(0, arwen, "gains indestructible", On(bear));
            Assert.That(arwen.Zone, Is.EqualTo(ZoneType.Graveyard));
            AnswerAll(game);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo(((3, 3), true, true)));
        }

        [Test]
        public void WallOfFrostFollowsTheCreature()
        {
            var game = new TestGame().Main(1);
            var wall = game.Put(0, Real("Wall of Frost"));
            var attacker = game.Put(1, Creature(2, 2));
            game.Fight(attacker, At(0), wall);
            AnswerAll(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(1, Sorcery("Target opponent gains control of target creature you control."), "G", At(2), On(attacker));
            game.Main(2);
            Assert.That((attacker.ControllerId, attacker.IsTapped), Is.EqualTo((2, true)));
            game.Main(3).Main(0).Main(1).Main(2);
            Assert.That(attacker.IsTapped, Is.False);
        }

        [Test]
        public void EverlastingTormentStopsLifeAndPrevention()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Everlasting Torment"));
            Effects(game).ChangeLife(0, -10);
            game.Resolve(0, Sorcery("Your life total becomes 40."), "G");
            game.Resolve(0, Sorcery("You gain 5 life."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(30));
            game.Resolve(0, Sorcery("Your life total becomes 20."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(20));
            var foe = game.Put(1, Creature(5, 5, "Prevent all damage that would be dealt to this creature."));
            game.Resolve(0, TestCards.LightningBolt, "R", On(foe));
            Assert.That((Stats(foe), foe.DamageMarked), Is.EqualTo(((2, 2), 0)));
        }

        [Test]
        public void TwoAnvilsWorkOneAfterTheOther()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Anvil of Bogardan"));
            game.Put(1, Real("Anvil of Bogardan"));
            EmptyHand(game, 3);
            var (hand, graveyard) = (game.Player(0).Hand.Count, game.Player(0).Graveyard.Count);
            while (game.State.Step != TurnStep.Draw || game.State.ActivePlayerId != 0) game.Pass();
            var questions = 0;
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                if (game.State.PendingChoice.Prompt.Contains("iscard")) questions++;
                game.Choose(0);
            }
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count - graveyard, questions), Is.EqualTo((1, 2, 2)));
        }

        [Test]
        public void DoomsdayNeedsAllFiveCards()
        {
            var game = new TestGame(librarySize: 10).Main();
            EmptyHand(game, 0);
            while (game.Player(0).Library.Count > 2) Effects(game).MoveCards(new[] { game.Player(0).Library[0].InstanceId }, ZoneType.Exile);
            while (game.Player(0).Graveyard.Count > 0) Effects(game).MoveCards(new[] { game.Player(0).Graveyard[0].InstanceId }, ZoneType.Exile);
            var cards = Enumerable.Range(0, 2).Select(_ => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            Effects(game).ChangeLife(0, -1);
            game.Cast(0, Real("Doomsday"), "BBB");
            AnswerAll(game);
            Assert.That((game.Player(0).Library.Count, cards.All(c => c.Zone == ZoneType.Library), game.Player(0).Life), Is.EqualTo((4, true, 19)));
        }

        [Test]
        public void ReunionLooksAtThePowerInTheGraveyard()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Creature(0, 0, "This creature enters with twelve +1/+1 counters on it."), ZoneType.Graveyard);
            var (five, other, third) = (game.Put(0, Creature(5, 5), ZoneType.Graveyard), game.Put(0, Creature(5, 5), ZoneType.Graveyard), game.Put(0, Creature(1, 1), ZoneType.Graveyard));
            var card = game.Put(0, Real("Reunion of the House"), ZoneType.Hand);
            game.GiveMana(0, "WWCCCCC");
            game.AssertRejected(new CastSpell(0, card.InstanceId, targets: new[] { On(five), On(other), On(third) }), "");
            game.Submit(new CastSpell(0, card.InstanceId, targets: new[] { On(five), On(other), On(hydra) }));
            AnswerAll(game);
            Assert.That((hydra.Zone, five.Zone, other.Zone, card.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void CyberConversionEndsWhenItIsTurnedUp()
        {
            var game = new TestGame().Main();
            var golem = game.Put(1, MockDecks.Card("Drake", "{4}{U}", "Creature — Drake", "Flying", 4, 4));
            game.Resolve(0, Real("Cyber Conversion"), "UU", On(golem));
            Assert.That((Stats(golem), golem.Effective.HasType("Cyberman"), golem.Effective.HasType("Artifact"), golem.HasKeyword(Keyword.Flying), golem.Effective.Colors.Count(), golem.IsKnownTo(0), golem.IsKnownTo(1)),
                Is.EqualTo(((2, 2), true, true, false, 0, false, true)));
            game.Resolve(0, Sorcery("Turn target face-down creature face up."), "G", On(golem));
            Assert.That((Stats(golem), golem.Effective.HasType("Cyberman"), golem.HasKeyword(Keyword.Flying)), Is.EqualTo(((4, 4), false, true)));
        }

        [Test]
        public void AllFatesScrollCountsNames()
        {
            var game = new TestGame().Main();
            var scroll = game.Put(0, Real("All-Fates Scroll"));
            foreach (var color in "WWGGU") game.Put(0, MockDecks.BasicLand(color));
            var lands = game.Player(0).Battlefield.Where(c => c.Effective.HasType("Land")).Select(c => c.Name).Distinct().Count();
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "CCCCCCC");
            game.Use(0, scroll, "Draw X");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(lands));
        }

        [Test]
        public void GideonsSacrificeEndsWithTheCreature()
        {
            var game = new TestGame().Main();
            var (guard, other) = (game.Put(0, Creature(3, 6)), game.Put(0, Creature(1, 1)));
            game.Cast(0, Real("Gideon's Sacrifice"), "W");
            game.PassAround();
            game.Choose(game.Options.FindIndex(o => o.Contains("3/6")));
            game.Resolve(0, Sorcery("~ deals 2 damage to each creature and each player."), "G");
            Assert.That((guard.DamageMarked, other.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((guard.Zone == ZoneType.Battlefield ? 6 : 0, ZoneType.Battlefield, 40, 38)));
            game.Resolve(0, Sorcery("~ deals 2 damage to each player."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void BatterskullStaysWithoutItsGerm()
        {
            var game = new TestGame().Main();
            var skull = game.Resolve(0, Real("Batterskull"), "CCCCC");
            AnswerAll(game);
            var germ = game.Named(0, "Phyrexian Germ").Single();
            Assert.That((Stats(germ), germ.HasKeyword(Keyword.Lifelink)), Is.EqualTo(((4, 4), true)));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(germ));
            Assert.That((skull.Zone, skull.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (int?)null)));
        }

        [Test]
        public void PhenaxUsesTheLastToughness()
        {
            var game = new TestGame().Main();
            var phenax = game.Put(0, Real("Phenax, God of Deception"));
            var bear = game.Put(0, Creature(2, 5));
            var graveyard = game.Player(1).Graveyard.Count;
            game.Submit(new ActivateAbility(0, bear.InstanceId, 0, targets: new[] { At(1) }));
            game.Resolve(0, Instant("Target creature gets +0/+2 until end of turn."), "G", On(bear));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
            game.PassAround();
            Assert.That(game.Player(1).Graveyard.Count - graveyard, Is.EqualTo(7));
            Assert.That(phenax.IsCreature, Is.False);
        }

        [Test]
        public void KroxaHurtsWhoCannotDiscard()
        {
            var game = new TestGame().Main();
            for (var i = 1; i < 4; i++) EmptyHand(game, i);
            var land = game.Put(1, Forest, ZoneType.Hand);
            var spell = game.Put(2, Bear, ZoneType.Hand);
            var kroxa = game.Cast(0, Real("Kroxa, Titan of Death's Hunger"), "BR");
            AnswerAll(game);
            Assert.That((kroxa.Zone, land.Zone, spell.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 40, 37, 40, 37 }));
        }

        [Test]
        public void ValleyMightcallerSeesWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var frog = game.Put(0, Real("Valley Mightcaller"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1, subtype: "Rabbit"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1, subtype: "Squirrel"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That(Counters(frog), Is.EqualTo(2));
        }

        [Test]
        public void FlayerOfTheHateboundUsesTheCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Flayer of the Hatebound"));
            Effects(game).ChangeLife(0, -10);
            var card = game.Put(0, Creature(3, 3, "Lifelink"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(card));
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, game.Options.First(o => o.Contains("Player 2") || o.Contains(game.Player(1).Name)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(card));
            game.PassAround();
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((37, 33)));
        }

        [Test]
        public void TobysBeastNeedsCompany()
        {
            var game = new TestGame().Main();
            var toby = game.Cast(0, Real("Toby, Beastie Befriender"), "WCC");
            AnswerAll(game);
            var beast = game.Named(0, "Beast").Single();
            var other = game.Put(0, Bear);
            game.Main(1).Main(2).Main(3).Main(0);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(beast.InstanceId, At(1))), "");
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(beast.InstanceId, At(1)), new AttackDeclaration(other.InstanceId, At(2))));
            Assert.That((beast.IsTapped, toby.Zone), Is.EqualTo((true, ZoneType.Battlefield)));
        }

        [Test]
        public void RagostSacrificesAnyArtifact()
        {
            var game = new TestGame().Main();
            var ragost = game.Put(0, Real("Ragost, Deft Gastronaut"));
            var (one, two) = (game.Put(0, Artifact("One")), game.Put(0, Artifact("Two")));
            Assert.That(one.Effective.HasType("Food"), Is.True);
            game.GiveMana(0, "C");
            game.Use(0, ragost, "3 damage");
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.GiveMana(0, "CC");
            game.Use(0, new[] { one, two }.Single(c => c.Zone == ZoneType.Battlefield), "gain 3 life");
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(ragost.IsTapped, Is.False);
        }

        [Test]
        public void CadricKeepsATokenBesideItsOriginal()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Cadric, Soul Kindler"));
            game.GiveMana(0, "C");
            var hero = game.Resolve(0, MockDecks.Card("Hero", "{1}", "Legendary Creature — Human", "", 2, 2), "C");
            game.PassAround();
            game.GiveMana(0, "C");
            game.Choose(0);
            AnswerAll(game);
            Assert.That((hero.Zone, game.Named(0, "Hero").Count, game.Named(0, "Hero").Count(c => c.HasKeyword(Keyword.Haste))), Is.EqualTo((ZoneType.Battlefield, 2, 1)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Named(0, "Hero").Count, Is.EqualTo(1));
        }

        [Test]
        public void DoranBesiegedByTimeUsesTheDifference()
        {
            var game = new TestGame().Main();
            var doran = game.Put(0, Real("Doran, Besieged by Time"));
            var (tall, strong) = (game.Put(0, Creature(1, 4)), game.Put(0, Creature(5, 2)));
            game.Attack((tall, At(1)), (strong, At(1)), (doran, At(1)));
            AnswerAll(game);
            Assert.That((Stats(tall), Stats(strong), Stats(doran)), Is.EqualTo(((4, 7), (8, 5), (5, 10))));
        }

        [Test]
        public void RuinGrinderAsksEveryPlayerFirst()
        {
            var game = new TestGame().Main();
            var grinder = game.Put(0, Real("Ruin Grinder"));
            for (var i = 0; i < 4; i++) EmptyHand(game, i);
            game.Put(1, Bear, ZoneType.Hand);
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(grinder));
            game.PassAround();
            for (var i = 0; i < 4; i++)
            {
                Assert.That((game.State.PendingChoice.PlayerId, game.Player(0).Hand.Count), Is.EqualTo((i, 0)));
                game.Choose(i % 2 == 0 ? 0 : 1);
            }
            AnswerAll(game);
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Hand.Count), Is.EqualTo(new[] { 7, 1, 7, 0 }));
        }

        [Test]
        public void PerplexWithAnEmptyHand()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var bear = game.Cast(0, Bear, "GC");
            HandOver(game, 1);
            game.Cast(1, Real("Perplex"), "UBC", On(bear));
            game.PassAround();
            game.Choose(0);
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void InstillEnergyUntapsAForeignCreature()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            Effects(game).SetTapped(foe.InstanceId, true);
            var energy = game.Resolve(0, Real("Instill Energy"), "G", On(foe));
            game.Use(0, energy, "Untap");
            game.PassAround();
            Assert.That(foe.IsTapped, Is.False);
            Assert.That(CanUse(game, energy), Is.False);
        }

        [Test]
        public void SkyknightSquireStaysBlocked()
        {
            var game = new TestGame().Main();
            var squire = game.Put(0, Real("Skyknight Squire"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That((Counters(squire), squire.HasKeyword(Keyword.Flying)), Is.EqualTo((2, false)));
            game.Main(1).Main(2).Main(3).Main(0);
            game.Fight(squire, At(1), game.Put(1, Creature(0, 9)));
            game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(squire));
            Assert.That((squire.HasKeyword(Keyword.Flying), squire.Effective.HasType("Knight")), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void SandScoutNeedsToBeThere()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Sand Scout"));
                game.Put(0, Forest);
                game.Resolve(0, Sorcery(isGone ? "Destroy all permanents." : "Destroy all lands."), "G");
                AnswerAll(game);
                Assert.That(game.Named(0, "Sand Warrior").Count, Is.EqualTo(isGone ? 0 : 1));
            }
        }

        [Test]
        public void ChainwhirlerHitsCreaturesOfProtectedPlayers()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(1, 1));
            game.Put(1, Enchantment("Prevent all damage that would be dealt to you."));
            game.Resolve(0, Real("Goblin Chainwhirler"), "RRR");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, foe.Zone), Is.EqualTo((40, 39, ZoneType.Graveyard)));
        }

        [Test]
        public void SplinterTwinInTheEndStep()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "When this creature enters, you gain 2 life."));
            var twin = game.Resolve(0, Real("Splinter Twin"), "RRCC", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            game.Use(0, bear, "copy");
            AnswerAll(game);
            var count = game.Player(0).Battlefield.Count(c => c.IsToken);
            Assert.That((count, game.Player(0).Life, twin.Zone), Is.EqualTo((1, 42, ZoneType.Battlefield)));
            game.Main(1);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.Zero);
        }

        [Test]
        public void GenerousPupGivesOneEach()
        {
            var game = new TestGame().Main();
            var (pup, bear) = (game.Put(0, Real("Generous Pup")), game.Put(0, Bear));
            game.Resolve(0, Sorcery("Put three +1/+1 counters on target creature."), "G", On(pup));
            AnswerAll(game);
            game.Resolve(0, Sorcery("Put three +1/+1 counters on target creature."), "G", On(pup));
            AnswerAll(game);
            Assert.That((Counters(pup), Counters(bear)), Is.EqualTo((6, 1)));
        }

        [Test]
        public void OblivionRingThatLeavesFirst()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var ring = game.Cast(0, Real("Oblivion Ring"), "WCC");
            while (ring.Zone != ZoneType.Battlefield) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.Resolve(0, Instant("Destroy target enchantment."), "G", On(ring));
            AnswerAll(game);
            Assert.That((foe.Zone, ring.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void AngelicArbiterLooksBack()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Bear);
            game.Resolve(1, Instant("You gain 1 life."), "G");
            var angel = game.Put(0, Real("Angelic Arbiter"));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(bear.IsTapped, Is.False);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<DeclareAttackers>().All(a => a.Attacks.Count == 0), Is.True);
            var second = new TestGame().Main(1);
            var other = second.Put(1, Bear);
            second.Attack((other, At(2)));
            second.Put(0, Real("Angelic Arbiter"));
            var instant = second.Put(1, Instant("You gain 1 life."), ZoneType.Hand);
            second.GiveMana(1, "G");
            second.AssertRejected(new CastSpell(1, instant.InstanceId), "");
            Assert.That(angel.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void GattaAndLuzzuWhenDamageCannotBePrevented()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 9));
            game.Resolve(0, Real("Gatta and Luzzu"), "WCC");
            game.Choose(game.Options.FindIndex(o => o.Contains("2/9")));
            game.PassAround();
            game.Put(1, Enchantment("Damage can't be prevented."));
            game.Resolve(0, TestCards.LightningBolt, "R", On(bear));
            Assert.That((bear.DamageMarked, Counters(bear)), Is.EqualTo((3, 3)));
        }

        [Test]
        public void ValkyriesCallSeesEverythingThatDiesWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Valkyrie's Call"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            var angel = game.Put(0, Creature(4, 4, subtype: "Angel"));
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That((one.Zone, two.Zone, angel.Zone, Stats(one), one.HasKeyword(Keyword.Flying), one.Effective.HasType("Angel")), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, (3, 3), true, true)));
        }

        [Test]
        public void ForbiddenAlchemyWithFewCards()
        {
            var game = new TestGame(librarySize: 10).Main();
            while (game.Player(0).Library.Count > 2) Effects(game).MoveCards(new[] { game.Player(0).Library[0].InstanceId }, ZoneType.Exile);
            var (hand, graveyard) = (game.Player(0).Hand.Count, game.Player(0).Graveyard.Count);
            game.Cast(0, Real("Forbidden Alchemy"), "UCC");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count - graveyard), Is.EqualTo((1, 2)));
        }

        [Test]
        public void SwordOfHoursNeedsALivingCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(12, 2));
            var sword = game.Put(0, Real("Sword of Hours"));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That(Counters(bear), Is.EqualTo(1));
            var wall = game.Put(1, Creature(9, 9));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, bear.InstanceId)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((bear.Zone, sword.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void ElementalTeachingsWithOneCard()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Elemental Teachings"), "GCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            var lands = game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land"));
            var graveyard = game.Player(0).Graveyard.Count;
            game.Choose(0);
            if (game.State.PendingChoice?.PlayerId == 0) game.Choose(game.Options.Count - 1);
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")) - lands, game.Player(0).Graveyard.Count(c => c.Face.HasType("Land"))), Is.EqualTo((0, 1)));
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(graveyard + 2));
        }

        [Test]
        public void ExploitedAmalgamCountersAnAbility()
        {
            var game = new TestGame().Main();
            var source = game.Put(1, Artifact("Stone"));
            game.Put(1, Enchantment("{0}: You gain 5 life."));
            var bear = game.Put(0, Bear);
            HandOver(game, 1);
            game.Submit(new ActivateAbility(1, game.Player(1).Battlefield.Last().InstanceId, 0));
            HandOver(game, 0);
            var amalgam = game.Cast(0, Real("Overcharged Amalgam"), "UUCC");
            while (amalgam.Zone != ZoneType.Battlefield) game.Pass();
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains("2/2") || o.Contains(bear.Name)));
            AnswerAll(game);
            Assert.That((game.Player(1).Life, bear.Zone, source.Zone), Is.EqualTo((40, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void SongOfCreationDoesNotSeeItself()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Song of Creation"), "CGUR");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            game.Resolve(0, Bear, "GC");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 2));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.Zero);
        }

        [Test]
        public void RelentlessDeadHasTwoAbilities()
        {
            var game = new TestGame().Main();
            var dead = game.Put(0, Real("Relentless Dead"));
            var other = game.Put(0, MockDecks.Card("Ghoul", "{1}{B}", "Creature — Zombie", "", 2, 2), ZoneType.Graveyard);
            game.GiveMana(0, "BBB");
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(dead));
            game.GiveMana(0, "BBB");
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var two = game.Options.FindIndex(o => o == "2" || o.Contains("{2}"));
                game.Choose(two < 0 ? 0 : two);
            }
            Assert.That((dead.Zone, other.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void NicolBolasLeavesAFreeSpell()
        {
            var game = new TestGame().Main();
            var bolas = game.Put(0, Real("Nicol Bolas, God-Pharaoh"));
            var spell = game.PutOnTop(1, Sorcery("You gain 7 life."));
            game.PutOnTop(1, Forest);
            game.Use(0, bolas, "Target opponent exiles", At(1));
            AnswerAll(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Sorcery("Destroy target planeswalker."), "G", On(bolas));
            game.Submit(new CastSpell(0, spell.InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(47));
        }

        [Test]
        public void CloudsteelKirinKeepsYouInTheGame()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            var kirin = game.Put(0, Real("Cloudsteel Kirin"));
            game.GiveMana(0, "CCCCC");
            game.Use(0, kirin, "", On(one));
            game.PassAround();
            Assert.That(kirin.AttachedToId, Is.EqualTo((int?)one.InstanceId));
            Effects(game).ChangeLife(0, -45);
            game.GiveMana(0, "CCCCC");
            game.Use(0, kirin, "", On(two));
            game.PassAround();
            Assert.That((game.Player(0).HasLost, kirin.AttachedToId), Is.EqualTo((false, (int?)two.InstanceId)));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(two));
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void RithRemembersExcessDamage()
        {
            foreach (var damage in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Rith, Liberated Primeval"));
                var foe = game.Put(1, Bear);
                game.Resolve(0, Sorcery($"~ deals {damage} damage to target creature."), "G", On(foe));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(game.Named(0, "Dragon").Count, Is.EqualTo(damage - 2));
            }
        }

        [Test]
        public void PackLeaderProtectsAfterItIsGone()
        {
            var game = new TestGame().Main();
            var leader = game.Put(0, Real("Pack Leader"));
            var dog = game.Put(0, Creature(2, 2, subtype: "Dog"));
            var wall = game.Put(1, Creature(9, 9));
            game.Attack((leader, At(1)), (dog, At(1)));
            game.ResolveStack();
            game.Resolve(0, Instant("Destroy target creature."), "G", On(leader));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, dog.InstanceId)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((dog.Zone, wall.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        [Test]
        public void MacabreWaltzWithoutTargets()
        {
            var game = new TestGame().Main();
            var waltz = game.Put(0, Real("Macabre Waltz"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "BC");
            game.Submit(new CastSpell(0, waltz.InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand - 2));
        }

        [Test]
        public void KulrathKnightLooksAtAnyCounter()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Kulrath Knight"));
            var (marked, other) = (game.Put(1, Bear), game.Put(1, Bear));
            Effects(game).AddCounters(marked.InstanceId, "charge", 1);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(marked.InstanceId, At(2))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(other.InstanceId, At(2))));
        }

        [Test]
        public void TwoFleetSwallowersTakeHalvesOneAfterTheOther()
        {
            var game = new TestGame(librarySize: 30).Main();
            var (one, two) = (game.Put(0, Real("Fleet Swallower")), game.Put(0, Real("Fleet Swallower")));
            while (game.Player(2).Library.Count > 15) Effects(game).MoveCards(new[] { game.Player(2).Library[0].InstanceId }, ZoneType.Exile);
            game.Attack((one, At(1)), (two, At(1)));
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(game.Player(2).Name))));
            }
            Assert.That(game.Player(2).Library.Count, Is.EqualTo(3));
        }

        [Test]
        public void OldRutsteinCountsEveryType()
        {
            var game = new TestGame().Main();
            game.PutOnTop(0, MockDecks.Card("Arbor", "", "Land Creature — Forest Dryad", "", 1, 1));
            game.Cast(0, Real("Old Rutstein"), "CBG");
            AnswerAll(game);
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Insect").Count, game.Named(0, "Blood").Count), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void KlothysAndTheKindOfCard()
        {
            foreach (var isLand in new[] { true, false })
            {
                var game = new TestGame().Main(3);
                EmptyHand(game, 3);
                game.Put(0, Real("Klothys, God of Destiny"));
                game.Put(1, isLand ? MockDecks.Card("Citadel", "", "Artifact Land", "") : Artifact("Stone"), ZoneType.Graveyard);
                while (game.State.ActivePlayerId != 0) game.Pass();
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(game.Options.FindIndex(o => o.Contains("Citadel") || o.Contains("Stone")));
                AnswerAll(game);
                Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life), Is.EqualTo(isLand ? (40, 40, 40) : (42, 38, 38)));
            }
        }

        [Test]
        public void XolatoyacMayLeave()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            var fish = game.Cast(0, Real("Xolatoyac, the Smiling Flood"), "CCCCGU");
            while (fish.Zone != ZoneType.Battlefield) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Forest")));
            game.PassAround();
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(fish));
            Assert.That((land.Effective.HasType("Island"), land.Effective.HasType("Forest"), land.Effective.ManaOptions.Count()), Is.EqualTo((true, true, 2)));
            game.Resolve(0, Sorcery("Remove all counters from target land."), "G", On(land));
            Assert.That(land.Effective.HasType("Island"), Is.False);
        }

        [Test]
        public void ToothyCountsBeforeItShrinks()
        {
            var game = new TestGame().Main();
            var toothy = game.Put(0, Real("Toothy, Imaginary Friend"));
            game.Resolve(0, Sorcery("Draw two cards."), "G");
            AnswerAll(game);
            Assert.That(Counters(toothy), Is.EqualTo(2));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Put three -1/-1 counters on target creature."), "G", On(toothy));
            AnswerAll(game);
            Assert.That((toothy.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void PainDistributorWatchesEveryTurn()
        {
            var game = new TestGame().Main(1);
            game.Resolve(1, Instant("You gain 1 life."), "G");
            game.Put(0, Real("Pain Distributor"));
            game.Resolve(1, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Named(1, "Treasure").Count, Is.Zero);
            HandOver(game, 0);
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void MarchOfProgressCopiesAll()
        {
            var game = new TestGame().Main();
            var robot = MockDecks.Card("Robot", "{2}", "Artifact Creature — Robot", "", 2, 2);
            var (one, _) = (game.Put(0, robot), game.Put(0, robot));
            Effects(game).AddCounters(one.InstanceId, CounterType.PlusOnePlusOne, 1);
            var march = game.Put(0, Real("March of Progress"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCU");
            game.Submit(new CastSpell(0, march.InstanceId, option: "Overload"));
            AnswerAll(game);
            Assert.That((game.Named(0, "Robot").Count, game.Named(0, "Robot").Count(c => c.IsToken && Stats(c) == (2, 2))), Is.EqualTo((4, 2)));
        }

        [Test]
        public void AncientAnimusWithoutALegend()
        {
            foreach (var isLegend in new[] { true, false })
            {
                var game = new TestGame().Main();
                var mine = game.Put(0, MockDecks.Card("Hero", "{1}", (isLegend ? "Legendary " : "") + "Creature — Human", "", 2, 5));
                var foe = game.Put(1, Creature(1, 5));
                game.Resolve(0, Real("Ancient Animus"), "GC", On(mine), On(foe));
                Assert.That((foe.DamageMarked, mine.DamageMarked), Is.EqualTo((isLegend ? 3 : 2, 1)));
            }
        }

        [Test]
        public void BroodSliverAsksTheOther()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Brood Sliver"));
            var sliver = game.Put(1, Creature(1, 1, subtype: "Sliver"));
            game.Attack((sliver, At(2)));
            game.PassAround();
            for (var i = 0; i < 10 && game.State.PendingChoice == null; i++) game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            AnswerAll(game);
            Assert.That((game.Named(1, "Sliver").Count(c => c.IsToken), game.Named(0, "Sliver").Count(c => c.IsToken)), Is.EqualTo((1, 0)));
        }

        [Test]
        public void DanithaAllowsOneSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Danitha, New Benalia's Light"));
            var sword = MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}");
            var (one, two) = (game.Put(0, sword, ZoneType.Graveyard), game.Put(0, sword, ZoneType.Graveyard));
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, one.InstanceId));
            AnswerAll(game);
            game.AssertRejected(new CastSpell(0, two.InstanceId), "");
            game.Put(0, MockDecks.Card("Danitha, New Benalia's Light", "{1}{G}{W}", "Legendary Creature — Human Knight", "Once during each of your turns, you may cast an Aura or Equipment spell from your graveyard.", 2, 2));
            AnswerAll(game);
            game.Submit(new CastSpell(0, two.InstanceId));
        }

        [Test]
        public void GoblinNegotiationCountsTheExcess()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(3, 3));
            game.Resolve(0, Sorcery("~ deals 1 damage to target creature."), "G", On(foe));
            var card = game.Put(0, Real("Goblin Negotiation"), ZoneType.Hand);
            game.GiveMana(0, "RRCCCCC");
            game.Submit(new CastSpell(0, card.InstanceId, targets: new[] { On(foe) }, x: 5));
            AnswerAll(game);
            Assert.That(game.Named(0, "Goblin").Count, Is.EqualTo(3));
        }

        [Test]
        public void MyriadPoolsCopyThePermanentSpell()
        {
            var game = new TestGame().Main();
            var well = game.Put(0, Two("The Everflowing Well"));
            game.Resolve(0, Sorcery("Transform target artifact."), "G", On(well));
            AnswerAll(game);
            Assert.That(well.Name, Is.EqualTo("The Myriad Pools"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "CCC");
            game.Submit(new TapForMana(0, well.InstanceId));
            var giant = game.Cast(0, MockDecks.Card("Giant", "{3}{U}", "Creature — Giant", "When this creature enters, you gain 4 life.", 5, 5), "");
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("3/3") || o.Contains("Bear")));
            AnswerAll(game);
            Assert.That((bear.Name, Stats(bear), giant.Zone, game.Player(0).Life), Is.EqualTo(("Giant", (6, 6), ZoneType.Battlefield, 44)));
            game.Main(1);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
        }

        [Test]
        public void IzoniCountsWhenTheAbilityResolves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Bear, ZoneType.Graveyard);
            var izoni = game.Cast(0, Real("Izoni, Thousand-Eyed"), "BBGGCC");
            while (izoni.Zone != ZoneType.Battlefield) game.Pass();
            game.GiveMana(0, "BG");
            game.Use(0, izoni, "Sacrifice another");
            AnswerAll(game);
            Assert.That((bear.Zone, game.Named(0, "Insect").Count), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void PerplexingChimeraTakesTheSpell()
        {
            var game = new TestGame().Main(1);
            var chimera = game.Put(0, Real("Perplexing Chimera"));
            var bear = game.Cast(1, Bear, "GC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            AnswerAll(game);
            Assert.That((chimera.ControllerId, bear.ControllerId, bear.OwnerId), Is.EqualTo((1, 0, 1)));
            HandOver(game, 0);
            var instant = game.Cast(0, Instant("You gain 5 life."), "G");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            AnswerAll(game);
            Assert.That((game.Player(1).Life, chimera.ControllerId, instant.Zone, game.Player(0).Graveyard.Contains(instant)), Is.EqualTo((45, 0, ZoneType.Graveyard, true)));
        }

        [Test]
        public void SanctumOfCalmWatersThatIsGone()
        {
            var game = new TestGame().Main(3);
            var sanctum = game.Put(0, Real("Sanctum of Calm Waters"));
            EmptyHand(game, 3);
            while (game.State.ActivePlayerId != 0 || game.State.Step != TurnStep.PrecombatMain) game.Pass();
            var hand = game.Player(0).Hand.Count;
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Resolve(0, Instant("Destroy target enchantment."), "G", On(sanctum));
            game.PassAround();
            game.Choose(0);
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand - 1));
        }

        [Test]
        public void AlBhedSalvagersSeesArtifactsDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Al Bhed Salvagers"));
            game.Put(0, Artifact("Stone"));
            game.Put(0, Bear);
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void BraidsIsTooLateForTheUpkeep()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Braids, Conjurer Adept"));
            EmptyHand(game, 0);
            EmptyHand(game, 3);
            var clock = game.Put(0, MockDecks.Card("Clock", "{9}", "Artifact", "At the beginning of your upkeep, you gain 3 life."), ZoneType.Hand);
            while (game.State.PendingChoice == null || game.State.ActivePlayerId != 0) game.Pass();
            game.Choose(0);
            while (game.State.Step != TurnStep.PrecombatMain) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That((clock.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 40)));
        }

        [Test]
        public void StarAthleteDrawsHoweverItDies()
        {
            var game = new TestGame().Main();
            var athlete = game.Put(0, Real("Star Athlete"), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.Submit(new CastSpell(0, athlete.InstanceId, option: "Blitz"));
            AnswerAll(game);
            var copy = game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(athlete));
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((athlete.HasKeyword(Keyword.Haste), token.HasKeyword(Keyword.Haste), copy.Zone), Is.EqualTo((true, false, ZoneType.Graveyard)));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void GrapplingKrakenStunsATappedCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Grappling Kraken"));
            var foe = game.Put(1, Bear);
            Effects(game).SetTapped(foe.InstanceId, true);
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            AnswerAll(game);
            Assert.That(foe.GetCounters("stun"), Is.EqualTo(1));
            game.Main(1);
            Assert.That((foe.GetCounters("stun"), foe.IsTapped), Is.EqualTo((0, true)));
        }

        [Test]
        public void RileWithPreventedDamage()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "Prevent all damage that would be dealt to this creature."));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Rile"), "R", On(bear));
            Assert.That((bear.HasKeyword(Keyword.Trample), bear.DamageMarked, game.Player(0).Hand.Count - hand), Is.EqualTo((true, 0, 1)));
        }

        [Test]
        public void SmallpoxGoesStepByStep()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++) EmptyHand(game, i);
            var hands = Enumerable.Range(0, 4).SelectMany(i => new[] { game.Put(i, Bear, ZoneType.Hand), game.Put(i, Bear, ZoneType.Hand) }).ToList();
            foreach (var i in new[] { 0, 1 }) { game.Put(i, Bear); game.Put(i, Creature(1, 1, "When this creature dies, each player draws a card.")); }
            game.Cast(0, Real("Smallpox"), "BB");
            while (game.State.PendingChoice == null) game.Pass();
            for (var i = 0; i < 4; i++)
            {
                Assert.That((game.State.PendingChoice.PlayerId, hands.Count(c => c.Zone == ZoneType.Graveyard), game.Player(i).Life), Is.EqualTo((i, 0, 39)));
                game.Choose(0);
            }
            Assert.That((hands.Count(c => c.Zone == ZoneType.Graveyard), game.State.PendingChoice.PlayerId), Is.EqualTo((4, 0)));
            game.Choose(0);
            Assert.That((game.State.PendingChoice.PlayerId, game.Player(0).Battlefield.Count(c => c.IsCreature)), Is.EqualTo((1, 2)));
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsCreature), game.Player(1).Battlefield.Count(c => c.IsCreature)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void KumenaUsesNewMerfolk()
        {
            var game = new TestGame().Main();
            var kumena = game.Cast(0, Real("Kumena, Tyrant of Orazca"), "GUC");
            game.PassAround();
            var others = Enumerable.Range(0, 2).Select(_ => game.Resolve(0, Creature(1, 1, subtype: "Merfolk"), "G")).ToList();
            var hand = game.Player(0).Hand.Count;
            game.Use(0, kumena, "Draw a card");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, kumena.IsTapped, others.All(c => c.IsTapped)), Is.EqualTo((1, true, true)));
        }

        [Test]
        public void SwordOfTheParunsChangesAtOnce()
        {
            var game = new TestGame().Main();
            var (holder, tapped, untapped) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear));
            var sword = game.Put(0, Real("Sword of the Paruns"));
            Effects(game).SetTapped(tapped.InstanceId, true);
            Effects(game).Attach(sword.InstanceId, holder.InstanceId);
            Assert.That((Stats(holder), Stats(tapped), Stats(untapped)), Is.EqualTo(((2, 4), (2, 2), (2, 4))));
            game.Resolve(0, Sorcery("~ deals 3 damage to target creature."), "G", On(untapped));
            Assert.That(untapped.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "CCC");
            game.Use(0, sword, "tap or untap");
            game.PassAround();
            game.Choose(0);
            AnswerAll(game);
            Assert.That((holder.IsTapped, Stats(holder), Stats(tapped), untapped.Zone), Is.EqualTo((true, (4, 2), (4, 2), ZoneType.Graveyard)));
        }

        [Test]
        public void SzatsWillLooksAtEachOpponentAlone()
        {
            var game = new TestGame().Main();
            var (four, five, six) = (game.Put(1, Creature(4, 4)), game.Put(1, Creature(5, 5)), game.Put(2, Creature(6, 6)));
            game.Put(0, Bear, isCommander: true);
            var will = game.Put(0, Real("Szat's Will"), ZoneType.Hand);
            game.GiveMana(0, "BCCCC");
            game.Submit(new CastSpell(0, will.InstanceId, modes: new[] { 0, 1 }));
            AnswerAll(game);
            Assert.That((four.Zone, five.Zone, six.Zone, game.Named(0, "Thrull").Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile, ZoneType.Exile, 6)));
        }

        [Test]
        public void PrizePigLosesAllCounters()
        {
            var game = new TestGame().Main();
            var pig = game.Put(0, Real("Prize Pig"));
            Effects(game).SetTapped(pig.InstanceId, true);
            game.Resolve(0, Sorcery("You gain 2 life."), "G");
            AnswerAll(game);
            Assert.That((pig.GetCounters("ribbon"), pig.IsTapped), Is.EqualTo((2, true)));
            game.Resolve(0, Sorcery("You gain 5 life."), "G");
            AnswerAll(game);
            Assert.That((pig.GetCounters("ribbon"), pig.IsTapped), Is.EqualTo((0, false)));
        }

        [Test]
        public void BonehoardCountsOnlyCards()
        {
            var game = new TestGame().Main();
            var hoard = game.Resolve(0, Real("Bonehoard"), "CCCC");
            AnswerAll(game);
            Assert.That((game.Named(0, "Phyrexian Germ").Count, hoard.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
            game.Put(1, Bear, ZoneType.Graveyard);
            var again = game.Resolve(0, Real("Bonehoard"), "CCCC");
            AnswerAll(game);
            Assert.That((Stats(game.Named(0, "Phyrexian Germ").Single()), again.Zone), Is.EqualTo(((1, 1), ZoneType.Battlefield)));
        }

        [Test]
        public void SylvanAwakeningEndsBeforeUntapping()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            Effects(game).SetTapped(land.InstanceId, true);
            game.Resolve(0, Real("Sylvan Awakening"), "GCC");
            Assert.That((Stats(land), land.IsTapped, land.HasKeyword(Keyword.Indestructible)), Is.EqualTo(((2, 2), true, true)));
            game.Main(3);
            Assert.That(land.IsCreature, Is.True);
            EmptyHand(game, 3);
            game.Main(0);
            Assert.That((land.IsCreature, land.IsTapped), Is.EqualTo((false, false)));
        }

        [Test]
        public void MistSyndicateNagaMayBeGone()
        {
            var game = new TestGame().Main();
            var naga = game.Put(0, Real("Mist-Syndicate Naga"));
            game.Attack((naga, At(1)));
            for (var i = 0; i < 20 && game.State.Stack.Count == 0; i++) game.Pass();
            game.Resolve(0, Instant("Destroy target creature."), "G", On(naga));
            AnswerAll(game);
            var copy = game.Named(0, "Mist-Syndicate Naga").Single();
            Assert.That((copy.IsToken, Stats(copy), copy.Effective.Triggers.Count), Is.EqualTo((true, (3, 1), 1)));
        }

        [Test]
        public void DinosaursOnASpaceshipInSuspension()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real("Dinosaurs on a Spaceship"), ZoneType.Hand);
            game.GiveMana(0, "RWCCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == card.InstanceId));
            AnswerAll(game);
            Assert.That((card.Zone, card.GetCounters("time")), Is.EqualTo((ZoneType.Exile, 4)));
            for (var i = 0; i < 4; i++)
            {
                for (var player = 0; player < 4; player++) EmptyHand(game, player);
                game.Main(1).Main(2).Main(3);
                while (game.State.ActivePlayerId != 0 || game.State.Step != TurnStep.PrecombatMain) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            }
            Assert.That((card.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Battlefield, 4)));
        }

        [Test]
        public void GriffinAerieNeedsTheLifeBefore()
        {
            foreach (var isEarly in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Griffin Aerie"));
                if (isEarly) game.Resolve(0, Instant("You gain 9 life."), "G");
                game.AdvanceTo(TurnStep.EndStep);
                Assert.That(game.State.Stack.Count, Is.EqualTo(isEarly ? 1 : 0));
                AnswerAll(game);
                Assert.That(game.Named(0, "Griffin").Count, Is.EqualTo(isEarly ? 1 : 0));
            }
        }

        [Test]
        public void PiliPalaNeedsToBeTapped()
        {
            var game = new TestGame().Main();
            var pala = game.Put(0, Real("Pili-Pala"));
            game.GiveMana(0, "CC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == pala.InstanceId), Is.False);
            Effects(game).SetTapped(pala.InstanceId, true);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == pala.InstanceId), Is.True);
        }

        [Test]
        public void SqueeReturnsAndComesAgain()
        {
            var game = new TestGame().Main();
            var squee = game.Put(0, Real("Squee, Dubious Monarch"), ZoneType.Graveyard);
            var cards = Enumerable.Range(0, 4).Select(_ => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            game.GiveMana(0, "RCCC");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == squee.InstanceId);
            game.Submit(cast);
            AnswerAll(game);
            Assert.That((squee.Zone, cards.All(c => c.Zone == ZoneType.Exile)), Is.EqualTo((ZoneType.Battlefield, true)));
            game.Attack((squee, At(1)));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Named(0, "Goblin").Count, game.Named(0, "Goblin").Single().IsTapped), Is.EqualTo((1, true)));
        }

        [Test]
        public void KrangTriggersAgainForDraws()
        {
            var game = new TestGame().Main();
            var krang = game.Put(0, Real("Krang, the All-Powerful"));
            game.Put(0, Enchantment("Whenever you draw a card, you gain 1 life."));
            game.Resolve(0, Sorcery("Draw a card."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Resolve(0, Sorcery("Draw a card."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Counters(krang)), Is.EqualTo((44, 2)));
        }

        [Test]
        public void DoomsdayExcruciatorLeavesSixCards()
        {
            var game = new TestGame(librarySize: 20).Main();
            while (game.Player(1).Library.Count > 4) Effects(game).MoveCards(new[] { game.Player(1).Library[0].InstanceId }, ZoneType.Graveyard);
            var bottom = game.Player(2).Library.Skip(game.Player(2).Library.Count - 6).ToList();
            game.Cast(0, Real("Doomsday Excruciator"), "BBBBBB");
            AnswerAll(game);
            Assert.That((game.Player(1).Library.Count, game.Player(2).Library.SequenceEqual(bottom), game.Player(2).Exile.All(c => !c.IsKnownTo(2))), Is.EqualTo((4, true, true)));
        }

        [Test]
        public void WrexialExilesTheSpell()
        {
            var game = new TestGame().Main();
            var wrexial = game.Put(0, Real("Wrexial, the Risen Deep"));
            var spell = game.Put(1, Sorcery("You gain 6 life."), ZoneType.Graveyard);
            game.Attack((wrexial, At(1)));
            for (var i = 0; i < 20 && game.State.Stack.Count == 0; i++) game.Pass();
            AnswerAll(game);
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 46)));
        }

        [Test]
        public void RaphAndMikeyBringAnAttacker()
        {
            var game = new TestGame().Main();
            var turtles = game.Put(0, Real("Raph & Mikey, Troublemakers"));
            var friend = game.PutOnTop(0, Creature(3, 3, "Whenever this creature attacks, you gain 9 life."));
            var land = game.PutOnTop(0, Forest);
            game.Attack((turtles, At(1)));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((friend.Zone, friend.IsTapped, game.Player(1).Life, game.Player(0).Life, game.Player(0).Library.Last() == land), Is.EqualTo((ZoneType.Battlefield, true, 30, 40, true)));
        }

        [Test]
        public void StellaLeeCountsSpellsBeforeHer()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Stella Lee, Wild Card"), "CUR");
            Assert.That(game.Player(0).Exile.Count, Is.Zero);
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(1));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(1));
        }

        [Test]
        public void KamahlHelpsOnlyWhoIsThere()
        {
            var game = new TestGame().Main();
            var (kamahl, land) = (game.Put(0, Real("Kamahl, Heart of Krosa")), game.Put(0, Forest));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            AnswerAll(game);
            game.GiveMana(0, "CG");
            game.Use(0, kamahl, "becomes a 1/1", On(land));
            game.PassAround();
            Assert.That((Stats(kamahl), Stats(land), land.HasKeyword(Keyword.Trample), land.HasKeyword(Keyword.Haste)), Is.EqualTo(((8, 8), (1, 1), false, true)));
        }

        [Test]
        public void WanderingEmperorActsOnceEachTurn()
        {
            var game = new TestGame().Main(1);
            HandOver(game, 0);
            var emperor = game.Resolve(0, Real("The Wandering Emperor"), "WWCC");
            HandOver(game, 0);
            game.Use(0, emperor, "Create a 2/2");
            AnswerAll(game);
            HandOver(game, 0);
            Assert.That((game.Named(0, "Samurai").Count, CanUse(game, emperor)), Is.EqualTo((1, false)));
            game.Main(2);
            HandOver(game, 0);
            Assert.That(CanUse(game, emperor), Is.False);
            game.Main(3).Main(0);
            Assert.That(CanUse(game, emperor), Is.True);
        }

        [Test]
        public void GravelighterLooksForADeath()
        {
            foreach (var hasDied in new[] { true, false })
            {
                var game = new TestGame().Main();
                if (hasDied) game.Resolve(0, Sorcery("Destroy target creature."), "G", On(game.Put(1, Bear)));
                var foe = game.Put(1, Bear);
                var hand = game.Player(0).Hand.Count;
                var spirit = game.Cast(0, Real("Gravelighter"), "BCC");
                AnswerAll(game);
                Assert.That((foe.Zone, spirit.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo(hasDied ? (ZoneType.Battlefield, ZoneType.Battlefield, 1) : (ZoneType.Graveyard, ZoneType.Graveyard, 0)));
            }
        }

        [Test]
        public void ScallywagCountsPermanentCardsFromAnywhere()
        {
            foreach (var kind in new[] { "token", "discard", "instant" })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Enterprising Scallywag"));
                EmptyHand(game, 0);
                if (kind == "token")
                {
                    game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
                    game.Resolve(0, Sorcery("Destroy target creature."), "G", On(game.Named(0, "Elf").Single()));
                }
                else
                {
                    var card = game.Put(0, kind == "discard" ? Forest : Instant("You gain 1 life."), ZoneType.Hand);
                    game.Resolve(0, Sorcery("Discard a card."), "G");
                    AnswerAll(game);
                    Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
                }
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(kind == "discard" ? 1 : 0), kind);
            }
        }

        [Test]
        public void ArchangelElspethChangesForGood()
        {
            var game = new TestGame().Main();
            var elspeth = game.Put(0, Real("Archangel Elspeth"));
            var land = game.Put(0, Forest);
            game.Resolve(0, Sorcery("Target land becomes a 1/1 creature until end of turn. It's still a land."), "G", On(land));
            game.Use(0, elspeth, "Put two +1/+1", On(land));
            game.PassAround();
            Assert.That((Stats(land), land.Effective.HasType("Angel"), land.HasKeyword(Keyword.Flying)), Is.EqualTo(((3, 3), true, true)));
            game.Main(1);
            Assert.That((land.IsCreature, land.Effective.HasType("Angel"), land.HasKeyword(Keyword.Flying)), Is.EqualTo((false, false, true)));
            game.Resolve(1, Sorcery("Target land becomes a 1/1 creature until end of turn. It's still a land."), "G", On(land));
            Assert.That((Stats(land), land.Effective.HasType("Angel")), Is.EqualTo(((3, 3), true)));
        }

        [Test]
        public void RinAndSeriCountAsTheAbilityResolves()
        {
            var game = new TestGame().Main();
            var pets = game.Cast(0, Real("Rin and Seri, Inseparable"), "CRGW");
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.Zero);
            game.Main(1).Main(2).Main(3).Main(0);
            var dog = game.Put(0, Creature(1, 1, subtype: "Dog"));
            game.GiveMana(0, "RGW");
            game.Use(0, pets, "damage", At(1));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(dog));
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((39, 41)));
        }

        [Test]
        public void SorinWorksAfterHeIsGone()
        {
            var game = new TestGame().Main();
            var sorin = game.Put(0, Real("Sorin, Vengeful Bloodlord"));
            game.Use(0, sorin, "deals 1 damage", At(1));
            game.Resolve(0, Instant("Destroy target planeswalker."), "G", On(sorin));
            game.PassAround();
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((39, 41)));
        }

        [Test]
        public void MaryReadCountsACardOnce()
        {
            var game = new TestGame().Main();
            var pirates = game.Put(0, Real("Mary Read and Anne Bonny"));
            EmptyHand(game, 0);
            game.Put(0, MockDecks.Card("Raft", "{2}", "Artifact Creature — Pirate Vehicle", "", 2, 2), ZoneType.Hand);
            game.Resolve(0, Sorcery("Discard a card."), "G");
            AnswerAll(game);
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Treasure").All(c => c.IsTapped), pirates.IsTapped), Is.EqualTo((1, true, false)));
        }

        [Test]
        public void AstridExploresEvenWhenSheIsGone()
        {
            var game = new TestGame().Main();
            var astrid = game.Put(0, Real("Astrid Peth"));
            game.Resolve(0, Sorcery("Create a Food token."), "G");
            var land = game.PutOnTop(0, Forest);
            game.GiveMana(0, "CC");
            game.Use(0, game.Named(0, "Food").Single(), "gain 3 life");
            game.Resolve(0, Instant("Destroy target creature."), "G", On(astrid));
            AnswerAll(game);
            Assert.That((astrid.Zone, land.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, 43)));
        }

        [Test]
        public void GeodeGrottoKeepsItsNumber()
        {
            var game = new TestGame().Main();
            var device = game.Cast(0, Two("Dowsing Device"), "RC");
            foreach (var name in "ABC") game.Put(0, Artifact("Stone" + name));
            var bear = game.Put(0, Bear);
            AnswerAll(game);
            Assert.That(device.Name, Is.EqualTo("Geode Grotto"));
            game.GiveMana(0, "RCC");
            game.Use(0, device, "+X/+0", On(bear));
            game.PassAround();
            var power = bear.Power;
            game.Put(0, Artifact("Later"));
            Assert.That((bear.Power, power), Is.EqualTo((power, bear.Power)));
            Assert.That(power, Is.GreaterThanOrEqualTo(5));
        }

        [Test]
        public void ConspiracyReplacesCreatureTypes()
        {
            var game = new TestGame().Main();
            var (elf, land) = (game.Put(0, Creature(1, 1, subtype: "Elf")), game.Put(0, Forest));
            var (inHand, theirs) = (game.Put(0, Creature(1, 1, subtype: "Elf"), ZoneType.Hand), game.Put(1, Creature(1, 1, subtype: "Elf")));
            game.Cast(0, Real("Conspiracy"), "BBCCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(ChoiceType.CreatureType, "Warrior");
            game.Resolve(0, Sorcery("Target land becomes a 1/1 creature until end of turn. It's still a land."), "G", On(land));
            Assert.That(new[] { elf, land, inHand, theirs }.Select(c => (c.Effective.HasType("Warrior"), c.Effective.HasType("Elf"))), Is.EqualTo(new[] { (true, false), (true, false), (true, false), (false, true) }));
            Assert.That(land.Effective.HasType("Forest"), Is.True);
        }

        [Test]
        public void MutagenManMakesAbilitiesFree()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mutagen Man, Living Ooze"));
            game.Resolve(0, Sorcery("Create a Food token."), "G");
            game.GiveMana(0, "C");
            game.Use(0, game.Named(0, "Food").Single(), "gain 3 life");
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void PraetorsCounselAndLaterLimits()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 12; i++) game.Put(0, Forest, ZoneType.Graveyard);
            var counsel = game.Resolve(0, Real("Praetor's Counsel"), "GGGCCCCC");
            Assert.That((counsel.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, 12)));
            game.Main(1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(12));
            game.Main(2).Main(3).Main(0);
            game.Put(0, Enchantment("Your maximum hand size is two."));
            game.AdvanceTo(TurnStep.EndStep);
            for (var i = 0; i < 40 && game.State.ActivePlayerId == 0; i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void HinderingLightWithAnUncounterableSpell()
        {
            var game = new TestGame().Main(1);
            var (bear, other) = (game.Put(0, Bear), game.Put(1, Bear));
            var light = game.Put(0, Real("Hindering Light"), ZoneType.Hand);
            var wrong = game.Cast(1, Instant("Target creature gets +1/+1 until end of turn."), "G", On(other));
            HandOver(game, 0);
            game.GiveMana(0, "WU");
            game.AssertRejected(new CastSpell(0, light.InstanceId, targets: new[] { On(wrong) }), "");
            AnswerAll(game);
            HandOver(game, 1);
            var sure = game.Cast(1, Instant("This spell can't be countered.\nDestroy target creature."), "G", On(bear));
            HandOver(game, 0);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "WU");
            game.Submit(new CastSpell(0, light.InstanceId, targets: new[] { On(sure) }));
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, hand)));
        }

        [Test]
        public void BanditsHaulCountsOneCrimeASpell()
        {
            var game = new TestGame().Main();
            var haul = game.Put(0, Real("Bandit's Haul"));
            var bear = game.Put(1, Bear);
            var spell = game.Cast(0, Instant("Destroy target creature."), "G", On(bear));
            Assert.That((game.State.Stack.Count, spell.Zone), Is.EqualTo((2, ZoneType.Stack)));
            AnswerAll(game);
            game.Resolve(0, Sorcery("~ deals 1 damage to target player."), "G", At(1));
            AnswerAll(game);
            Assert.That(haul.GetCounters("loot"), Is.EqualTo(1));
            game.Main(1);
            HandOver(game, 0);
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(haul.GetCounters("loot"), Is.EqualTo(1));
        }

        [Test]
        public void LeylineOfResonanceNeedsASingleTarget()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Leyline of Resonance"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(one));
            AnswerAll(game);
            Assert.That(one.Power + two.Power, Is.EqualTo(6));
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn. Target creature gets +2/+2 until end of turn."), "G", On(one), On(two));
            AnswerAll(game);
            Assert.That(one.Power + two.Power, Is.EqualTo(9));
        }

        [Test]
        public void WatcherInTheWaterHelpsItself()
        {
            var game = new TestGame().Main(1);
            var kraken = game.Put(0, Real("The Watcher in the Water"), ZoneType.Graveyard);
            game.Resolve(1, Sorcery("Put target creature card from a graveyard onto the battlefield under its owner's control."), "G", On(kraken));
            Assert.That((kraken.IsTapped, kraken.GetCounters("stun")), Is.EqualTo((true, 9)));
            HandOver(game, 0);
            game.Resolve(0, Instant("Draw a card."), "G");
            AnswerAll(game);
            var tentacle = game.Named(0, "Tentacle").Single();
            game.Resolve(1, Sorcery("Destroy target creature."), "G", On(tentacle));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Watcher"))));
            AnswerAll(game);
            Assert.That((kraken.IsTapped, kraken.GetCounters("stun")), Is.EqualTo((true, 9)));
        }

        [Test]
        public void AniktheasTokenIsCopiedAsAZombie()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, MockDecks.Card("Shrine", "{2}{W}", "Enchantment", "When this enchantment enters, you gain 4 life."), ZoneType.Graveyard);
            game.Cast(0, Real("Anikthea, Hand of Erebos"), "CCWBG");
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Shrine"))));
            }
            var token = game.Named(0, "Shrine").Single();
            Assert.That((Stats(token), token.Effective.Colors.Single(), token.Effective.HasType("Zombie"), token.HasKeyword(Keyword.Menace), game.Player(0).Life, card.Zone), Is.EqualTo(((3, 3), ManaType.B, true, true, 44, ZoneType.Exile)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(token));
            Assert.That(game.Named(0, "Shrine").All(c => Stats(c) == (3, 3)), Is.True);
        }

        [Test]
        public void CelestialColonnadeMayPayForItself()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Celestial Colonnade"));
            game.Main(1).Main(2).Main(3).Main(0);
            game.GiveMana(0, "WUCCC");
            game.Use(0, land, "4/4");
            game.PassAround();
            game.Attack((land, At(1)));
            Assert.That(land.IsTapped, Is.False);
            game.Submit(new TapForMana(0, land.InstanceId));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((land.IsTapped, game.Player(1).Life), Is.EqualTo((true, 36)));
        }

        [Test]
        public void SkinrenderAlone()
        {
            var game = new TestGame().Main();
            var skinrender = game.Cast(0, Real("Skinrender"), "BBCC");
            AnswerAll(game);
            Assert.That(skinrender.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ThopterAssemblyLooksForAnyThopter()
        {
            foreach (var hasOther in new[] { true, false })
            {
                var game = new TestGame().Main(3);
                EmptyHand(game, 3);
                var assembly = game.Put(0, Real("Thopter Assembly"));
                if (hasOther) game.Put(0, Creature(1, 1, subtype: "Thopter"));
                game.Main(0);
                Assert.That((assembly.Zone, game.Named(0, "Thopter").Count(c => c.IsToken)), Is.EqualTo(hasOther ? (ZoneType.Battlefield, 0) : (ZoneType.Hand, 5)));
            }
        }

        [Test]
        public void NicanzilSeesTheCardThatWasRevealed()
        {
            var game = new TestGame().Main();
            var nicanzil = game.Put(0, Real("Nicanzil, Current Conductor"));
            var bear = game.Put(0, Bear);
            game.PutOnTop(0, Bear);
            game.Resolve(0, Sorcery("Target creature you control explores."), "G", On(bear));
            AnswerAll(game);
            Assert.That((Counters(nicanzil), Counters(bear)), Is.EqualTo((1, 1)));
            var land = game.PutOnTop(0, Forest);
            game.Resolve(0, Sorcery("Target creature you control explores."), "G", On(bear));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0) { if (game.State.PendingChoice != null) game.Choose(0); else game.ResolveStack(); }
            Assert.That((game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land") && c.IsTapped), Counters(nicanzil), land.Zone == ZoneType.Library), Is.EqualTo((1, 1, false)));
        }

        [Test]
        public void TombTyrantMayReturnWhatItCost()
        {
            var game = new TestGame().Main();
            var tyrant = game.Put(0, Real("Tomb Tyrant"));
            var zombie = game.Put(0, Creature(2, 2, subtype: "Zombie"));
            game.GiveMana(0, "BCC");
            for (var i = 0; i < 2; i++) game.Put(0, Creature(1, 1, subtype: "Zombie"), ZoneType.Graveyard);
            Assert.That(CanUse(game, tyrant), Is.False);
            game.Put(0, Creature(1, 1, subtype: "Zombie"), ZoneType.Graveyard);
            game.Use(0, tyrant, "Return");
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(zombie.Name))));
            AnswerAll(game);
            Assert.That(game.Player(0).Graveyard.Count(c => c.IsCreature || c.Face.HasType("Zombie")), Is.EqualTo(3));
        }

        [Test]
        public void ChangeOfFortuneCountsTheWholeTurn()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            game.Resolve(0, Sorcery("Discard a card."), "G");
            AnswerAll(game);
            game.Cast(0, Real("Change of Fortune"), "RCCC");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
        }

        [Test]
        public void PestRescuerAddsOnceForOneGain()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Pest Rescuer"));
            game.Resolve(0, Sorcery("You gain 1 life for each creature you control."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Main(1);
            Assert.That(game.Named(0, "Pest").Count, Is.EqualTo(1));
            game.Main(2);
            Assert.That(game.Named(0, "Pest").Count, Is.EqualTo(1));
        }

        [Test]
        public void HellriderHitsWhoeverIsAttacked()
        {
            var game = new TestGame().Main();
            var rider = game.Put(0, Real("Hellrider"));
            var walker = game.Put(2, Planeswalker(5));
            game.Attack((rider, At(1)), (game.Put(0, Bear), On(walker)));
            AnswerAll(game);
            Assert.That((game.Player(1).Life, walker.GetCounters(CounterType.Loyalty), game.Player(2).Life), Is.EqualTo((39, 4, 40)));
        }

        [Test]
        public void ThievingAmalgamHidesTheCards()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thieving Amalgam"));
            game.Main(1);
            var hidden = game.Player(0).Battlefield.Single(c => c.IsFaceDown);
            Assert.That((hidden.OwnerId, hidden.IsKnownTo(0), hidden.IsKnownTo(1)), Is.EqualTo((1, true, false)));
            game.Resolve(1, Sorcery("Destroy target creature."), "G", On(hidden));
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life, hidden.Zone, game.Player(1).Graveyard.Contains(hidden)), Is.EqualTo((38, 42, ZoneType.Graveyard, true)));
        }

        [Test]
        public void CavalierOfNightAsksForTheTargetLater()
        {
            var game = new TestGame().Main();
            var (bear, foe) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Cast(0, Real("Cavalier of Night"), "BBBCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.Type, Is.Not.EqualTo(ChoiceType.Target));
            game.Choose(0);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((bear.Zone, foe.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
            AnswerAll(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TishanaCountsHerself()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var tishana = game.Cast(0, Real("Tishana, Voice of Thunder"), "GUCCCCC");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, Stats(tishana)), Is.EqualTo((1, (hand + 1, hand + 1))));
            var other = new TestGame().Main();
            EmptyHand(other, 0);
            var dead = other.Cast(0, Real("Tishana, Voice of Thunder"), "GUCCCCC");
            AnswerAll(other);
            Assert.That((dead.Zone, other.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void AgentVenomSeesOthersDieWithHim()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Agent Venom"));
            game.Put(0, Bear);
            game.Put(0, Bear);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((38, 2)));
        }

        [Test]
        public void ArmadilloCloakIsNotLifelink()
        {
            var game = new TestGame().Main(1);
            var foe = game.Put(1, Creature(2, 2, "Lifelink"));
            var cloak = game.Put(0, Real("Armadillo Cloak"));
            Effects(game).Attach(cloak.InstanceId, foe.InstanceId);
            game.Attack((foe, At(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((44, 44, 36)));
        }

        [Test]
        public void MockingDoppelgangerGoadsTheOriginal()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Named("Ogre", 4, 4));
            var copy = game.Cast(0, Real("Mocking Doppelganger"), "UCCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains("Ogre")));
            AnswerAll(game);
            Assert.That((copy.Name, foe.Effective.Keywords.Any(k => k.StartsWith("Goaded")), copy.Effective.Keywords.Any(k => k.StartsWith("Goaded"))), Is.EqualTo(("Ogre", true, false)));
        }

        [Test]
        public void SlimefootSeesSaprolingsDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Slimefoot, the Stowaway"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature(1, 1, subtype: "Saproling"));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(3).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void OverlordCountsAWolfOnce()
        {
            var game = new TestGame().Main(3);
            EmptyHand(game, 3);
            game.Put(0, Real("Hollowhenge Overlord"));
            game.Put(0, MockDecks.Card("Both", "{1}", "Creature — Wolf Werewolf", "", 2, 2));
            game.Main(0);
            Assert.That(game.Named(0, "Wolf").Count, Is.EqualTo(2));
        }

        [Test]
        public void EndlessSandsKeepsItsOwnCards()
        {
            var game = new TestGame().Main();
            var (sands, bear) = (game.Put(0, Real("Endless Sands")), game.Put(0, Bear));
            game.GiveMana(0, "CC");
            game.Use(0, sands, "Exile target", On(bear));
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(1).Main(2).Main(3).Main(0);
            game.GiveMana(0, "CCCC");
            game.Use(0, sands, "Return each");
            game.PassAround();
            Assert.That((bear.Zone, sands.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void SilumgarHurtsTheDefendingPlayer()
        {
            var game = new TestGame().Main();
            var (silumgar, dragon) = (game.Put(0, Real("Silumgar, the Drifting Death")), game.Put(0, Creature(2, 2, subtype: "Dragon")));
            var (one, two, three) = (game.Put(1, Creature(5, 5)), game.Put(2, Creature(5, 5)), game.Put(3, Creature(5, 5)));
            var walker = game.Put(2, Planeswalker(4));
            game.Attack((silumgar, At(1)), (dragon, On(walker)));
            AnswerAll(game);
            Assert.That((Stats(one), Stats(two), Stats(three)), Is.EqualTo(((4, 4), (4, 4), (5, 5))));
        }

        [Test]
        public void BarbedServitorStaysSuspected()
        {
            var game = new TestGame().Main();
            var servitor = game.Cast(0, Real("Barbed Servitor"), "BCCC");
            AnswerAll(game);
            Assert.That((servitor.HasKeyword(Keyword.Menace), servitor.IsSuspected), Is.EqualTo((true, true)));
            game.Resolve(0, TestCards.LightningBolt, "R", On(servitor));
            AnswerAll(game);
            Assert.That(Enumerable.Range(1, 3).Sum(i => game.Player(i).Life), Is.EqualTo(117));
            servitor = game.Cast(0, Real("Barbed Servitor"), "BCCC");
            AnswerAll(game);
            game.Resolve(0, Sorcery("Target creature loses all abilities until end of turn."), "G", On(servitor));
            Assert.That((servitor.HasKeyword(Keyword.Menace), servitor.IsSuspected), Is.EqualTo((false, true)));
        }

        [Test]
        public void SplinterfrightCountsItselfInTheGraveyard()
        {
            var game = new TestGame().Main();
            var fright = game.Put(0, Real("Splinterfright"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            Assert.That(Stats(fright), Is.EqualTo((2, 2)));
        }

        [Test]
        public void EomerSeesOthersDieWithHim()
        {
            var game = new TestGame().Main();
            var eomer = game.Put(0, Real("Éomer, Marshal of Rohan"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{1}", "Legendary Creature — Human", "", 2, 2));
            var home = game.Put(0, Bear);
            Effects(game).SetTapped(home.InstanceId, true);
            game.Attack((eomer, At(1)), (hero, At(1)));
            game.Resolve(0, Instant("Destroy all attacking creatures."), "G");
            AnswerAll(game);
            Assert.That(home.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.Pass();
            game.PassAround();
            for (var i = 0; i < 10 && game.State.Step == TurnStep.EndOfCombat; i++) game.Pass();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
        }

        [Test]
        public void JacesEmblemCountsEveryOpponent()
        {
            var game = new TestGame().Main();
            var jace = game.Put(0, Real("Jace, Unraveler of Secrets"));
            Effects(game).AddCounters(jace.InstanceId, CounterType.Loyalty, 5);
            game.Use(0, jace, "emblem");
            game.PassAround();
            foreach (var player in new[] { 1, 2 })
            {
                HandOver(game, player);
                var first = game.Cast(player, Instant("You gain 5 life."), "G");
                AnswerAll(game);
                HandOver(game, player);
                game.Cast(player, Instant("You gain 1 life."), "G");
                AnswerAll(game);
                Assert.That((game.Player(player).Life, first.Zone), Is.EqualTo((41, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void IntroductionToAnnihilationLetsTheOldControllerDraw()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var hand = game.Player(1).Hand.Count;
            game.Resolve(0, Real("Introduction to Annihilation"), "CCCCC", On(foe));
            Assert.That((foe.Zone, game.Player(1).Hand.Count - hand), Is.EqualTo((ZoneType.Exile, 1)));
        }

        [Test]
        public void MakeAnExampleSacrificesThePileYouChose()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(1, Named("Two", 2, 2)));
            game.Cast(0, Real("Make an Example"), "BCCC");
            var asked = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.ResolveStack(); continue; }
                asked.Add(game.State.PendingChoice.PlayerId);
                game.Choose(asked.Count == 2 ? 1 : 0);
            }
            Assert.That((asked.First(), asked.Last(), new[] { one, two }.Count(c => c.Zone == ZoneType.Graveyard)), Is.EqualTo((1, 0, 1)));
        }

        [Test]
        public void SpellshockHurtsItsControllerToo()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Spellshock"));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }

        [Test]
        public void VergeRangersFollowTheLandCount()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Verge Rangers"));
            var land = game.PutOnTop(0, Forest);
            game.AssertRejected(new PlayLand(0, land.InstanceId), "");
            game.Put(1, Forest);
            Assert.That(land.IsKnownTo(0), Is.True);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ChangingLoyaltyCopiesBecomeTokens()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(1, Named("Two", 2, 2)));
            var card = game.Put(0, Real("Changing Loyalty"), ZoneType.Hand);
            game.GiveMana(0, "BCCC");
            game.Submit(new CastSpell(0, card.InstanceId, targets: new[] { On(one) }, option: "Replicate"));
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.ResolveStack(); continue; }
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Two") || o == "1 time" || o.StartsWith("Yes") || o.Contains("Change"))));
            }
            Assert.That(game.Named(0, "Changing Loyalty").Count, Is.EqualTo(2));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((one.ControllerId, two.ControllerId, one.Zone), Is.EqualTo((0, 0, ZoneType.Battlefield)));
        }
    }
}

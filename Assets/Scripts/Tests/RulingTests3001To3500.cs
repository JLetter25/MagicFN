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
    /// <summary>What the official rulings say about cards that are ranked 3,001 to 3,500 in Commander.</summary>
    public sealed class RulingTests3001To3500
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

        // ---------------------------------------------------------------- What enters

        [Test]
        public void AVehicleThatIsNoCreatureCanBeTappedForManaAtOnce()
        {
            var game = new TestGame().Main();
            var caravan = game.Cast(0, Real("Cultivator's Caravan"), "CCC");
            game.ResolveStack();
            Assert.That(caravan.SummoningSickness, Is.True);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == caravan.InstanceId));
            Assert.That(caravan.IsTapped, Is.True);
        }

        [Test]
        public void TheWarringTriadEntersAsNoCreature()
        {
            foreach (var cards in new[] { 7, 8 })
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life."));
                game.Put(1, Enchantment("Creatures your opponents control enter tapped."));
                for (var i = 0; i < cards; i++) game.Put(0, Forest, ZoneType.Graveyard);
                var triad = game.Cast(0, Real("The Warring Triad"), "CCC");
                AnswerAll(game);
                Assert.That((triad.IsCreature, triad.IsTapped, game.Player(0).Life, triad.Effective.HasType("God")), Is.EqualTo((cards == 8, cards == 8, cards == 8 ? 41 : 40, cards == 8)));
                Assert.That(triad.Effective.HasType("Artifact"), Is.True);
            }
        }

        [Test]
        public void TrostaniAndTheRidersUseTheToughnessItHadLast()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Trostani, Selesnya's Voice"));
            game.Put(0, Real("Wolverine Riders"));
            var elf = game.Cast(0, Creature(1, 3, subtype: "Elf"), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
            var other = game.Cast(0, Creature(1, 3, subtype: "Elf"), "G");
            while (other.Zone != ZoneType.Battlefield) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            if (game.State.PendingChoice != null) game.Choose(0);
            Effects(game).AddCounters(other.InstanceId, CounterType.MinusOneMinusOne, 4);
            AnswerAll(game);
            Assert.That((elf.Zone, other.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 46)), "A toughness of -1 costs no life.");
        }

        [Test]
        public void MachineGodsEffigyIsAnArtifactAndNoCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life."));
            game.Put(1, MockDecks.Card("Arbor", "", "Land Creature — Forest Dryad", "", 1, 1));
            game.GiveMana(0, "CCCC");
            var effigy = game.Put(0, Real("Machine God's Effigy"), ZoneType.Hand);
            game.Submit(new CastSpell(0, effigy.InstanceId));
            AnswerAll(game);
            Assert.That((effigy.Name, effigy.IsCreature, effigy.Effective.HasType("Land"), effigy.Effective.HasType("Artifact"), effigy.Effective.HasType("Forest")), Is.EqualTo(("Arbor", false, false, true, false)));
            var mana = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == effigy.InstanceId).ToList();
            Assert.That(mana.Count, Is.EqualTo(1));
            game.Submit(mana[0]);
            Assert.That((game.Player(0).ManaPool[ManaType.U], game.Player(0).ManaPool[ManaType.G], game.Player(0).Life), Is.EqualTo((1, 0, 40)));
        }

        [Test]
        public void ArdynsDemonHasWhatTheCardDoesAsItEnters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ardyn, the Usurper"));
            game.Put(1, MockDecks.Card("Angel", "{3}{W}", "Creature — Angel", "Angel enters with two +1/+1 counters on it.\nWhen Angel enters, you gain 3 life.", 1, 1), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            AnswerAll(game);
            var demon = game.Named(0, "Angel").Single();
            Assert.That((Stats(demon), demon.Effective.HasType("Demon"), demon.Effective.HasType("Angel"), string.Concat(demon.Effective.Colors), game.Player(0).Life, demon.HasKeyword(Keyword.Haste)),
                Is.EqualTo(((7, 7), true, false, "B", 43, true)));
        }

        [Test]
        public void OviyaAddsCountersToWhatBecomesAnArtifact()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mycosynth Lattice"));
            var oviya = game.Put(0, Real("Oviya, Automech Artisan"));
            EmptyHand(game, 0);
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Use(0, oviya, "put a creature");
            AnswerAll(game);
            Assert.That((bear.Zone, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        [Test]
        public void RenataDoesNotHelpWhatEntersWithHer()
        {
            var game = new TestGame().Main();
            var (renata, bear) = (game.Put(0, Real("Renata, Called to the Hunt"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            var late = game.Cast(0, Bear, "GG");
            game.ResolveStack();
            Assert.That((renata.Zone, Counters(renata), Counters(bear), Counters(late)), Is.EqualTo((ZoneType.Battlefield, 0, 0, 1)));
        }

        [Test]
        public void SauronsArmyEntersAsZeroZero()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Sauron, the Dark Lord"));
            game.Put(0, Enchantment("Whenever a creature you control with power 1 or greater enters, you gain 1 life."));
            game.Cast(1, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            var army = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(army), army.Effective.HasType("Orc"), army.Effective.HasType("Army"), game.Player(0).Life), Is.EqualTo(((1, 1), true, true, 40)));
        }

        [Test]
        public void NecrodualityAndConjuringCopyWhatHappensAsItEnters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Necroduality"));
            game.Put(0, Real("Flameshadow Conjuring"));
            game.Cast(0, MockDecks.Card("Ghoul", "{G}", "Creature — Zombie", "Ghoul enters with a +1/+1 counter on it.\nWhen Ghoul enters, you gain 2 life.", 2, 2), "GR");
            AnswerAll(game);
            Assert.That((game.Named(0, "Ghoul").Count, game.Player(0).Life, game.Named(0, "Ghoul").All(c => Counters(c) == 1)), Is.EqualTo((3, 46, true)));
            Assert.That(game.Named(0, "Ghoul").Count(c => c.HasKeyword(Keyword.Haste)), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Named(0, "Ghoul").Count, Is.EqualTo(2));
        }

        [Test]
        public void AConjuredTokenOfTheEndStepStaysForATurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Flameshadow Conjuring"));
            game.AdvanceTo(TurnStep.EndStep);
            game.GiveMana(0, "GR");
            game.Cast(0, MockDecks.Card("Owl", "{G}", "Creature — Bird", "Flash", 1, 1), "");
            AnswerAll(game);
            Assert.That(game.Named(0, "Owl").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Owl").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep, 1);
            AnswerAll(game);
            Assert.That(game.Named(0, "Owl").Count, Is.EqualTo(1));
        }

        [Test]
        public void AbyssalHarvesterKeepsOnlyItsNewNightmare()
        {
            var game = new TestGame().Main();
            var harvester = game.Put(0, Real("Abyssal Harvester"));
            var bear = game.Put(1, Named("Boar", 3, 3));
            game.Resolve(0, Sorcery("Create a 2/2 black Nightmare creature token."), "G");
            game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
            game.Use(0, harvester, "Exile", On(bear));
            AnswerAll(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.Effective.HasType("Nightmare"), token.Effective.HasType("Beast"), bear.Zone), Is.EqualTo(("Boar", true, true, ZoneType.Exile)));
        }

        [Test]
        public void SplashPortalLosesATokenAndDrawsNothing()
        {
            foreach (var isToken in new[] { false, true })
            {
                var game = new TestGame().Main();
                var frog = isToken ? null : game.Put(0, Creature(1, 1, subtype: "Frog"));
                if (isToken)
                {
                    game.Resolve(0, Sorcery("Create a 1/1 green Frog creature token."), "G");
                    frog = game.Player(0).Battlefield.Single();
                }
                var hand = game.Player(0).Hand.Count;
                game.Resolve(0, Real("Splash Portal"), "U", On(frog));
                Assert.That((game.Player(0).Battlefield.Count, game.Player(0).Hand.Count - hand), Is.EqualTo(isToken ? (0, 0) : (1, 1)));
            }
        }

        // ---------------------------------------------------------------- Damage, life and the end of a player

        [Test]
        public void SunspineLynxStopsLifeFromBeingSetHigher()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, -30);
            game.Put(1, Real("Sunspine Lynx"));
            var bear = game.Put(0, Creature(2, 2));
            game.Resolve(0, Sorcery("Your life total becomes 40."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(10));
            game.Resolve(0, Instant("Prevent all damage that would be dealt this turn."), "G");
            game.Resolve(0, Instant("~ deals 2 damage to target creature."), "G", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TheEndstoneCanAlsoGiveLife()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Endstone"));
            game.Put(0, Enchantment("Whenever you gain life, put a +1/+1 counter on each creature you control."));
            var bear = game.Put(0, Bear);
            Effects(game).ChangeLife(0, -35);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Counters(bear)), Is.EqualTo((20, 1)));
        }

        [Test]
        public void AngelOfDestinyMustStillBeThere()
        {
            foreach (var leaves in new[] { false, true })
            {
                var game = new TestGame().Main();
                Effects(game).ChangeLife(0, 20);
                var angel = game.Put(0, Real("Angel of Destiny"));
                game.Attack((angel, At(1)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((64, 40)));
                if (leaves) game.Resolve(0, Instant("Exile target creature."), "G", On(angel));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That((game.Player(1).HasLost, game.Player(2).HasLost), Is.EqualTo((!leaves, false)));
            }
        }

        [Test]
        public void ABlowflyCounterIsOnlyOneAndCannotBeRefused()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Blowfly Infestation"));
            var (dying, own) = (game.Put(1, Creature(3, 3)), game.Put(0, Creature(4, 4)));
            Effects(game).AddCounters(dying.InstanceId, CounterType.MinusOneMinusOne, 2);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(dying));
            AnswerAll(game);
            Assert.That(own.GetCounters(CounterType.MinusOneMinusOne), Is.EqualTo(1));
        }

        [Test]
        public void LifebloodHydraCountsTheCountersItHad()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Lifeblood Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGGCCCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 4));
            game.ResolveStack();
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("Destroy target creature."), "G", On(hydra));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((44, 4)));
        }

        [Test]
        public void SyrGingerGivesNoLifeForNegativePower()
        {
            var game = new TestGame().Main();
            var ginger = game.Put(0, Real("Syr Ginger, the Meal Ender"));
            game.Resolve(0, Instant("Target creature gets -5/-0 until end of turn."), "G", On(ginger));
            game.GiveMana(0, "CC");
            game.Use(0, ginger, "Sacrifice");
            AnswerAll(game);
            Assert.That((ginger.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [Test]
        public void SpiritLinkTriggersForEveryDamage()
        {
            var game = new TestGame().Main();
            var pinger = game.Put(1, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            var link = game.Put(0, Real("Spirit Link"), ZoneType.Hand);
            game.GiveMana(0, "W");
            game.Submit(new CastSpell(0, link.InstanceId, targets: new[] { On(pinger) }));
            game.ResolveStack();
            HandOver(game, 1);
            game.Use(1, pinger, "damage", At(0));
            while (game.Player(0).Life == 40) game.Pass();
            Assert.That((game.Player(0).Life, game.State.Stack.Count), Is.EqualTo((39, 1)), "It uses the stack, unlike lifelink.");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void AjaniCountsTokensOfHisAndExilesFromFiftyFiveOn()
        {
            var game = new TestGame().Main();
            var ajani = game.Put(0, Real("Ajani, Strength of the Pride"));
            game.Use(0, ajani, "Create");
            AnswerAll(game);
            var pride = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((pride.Name, pride.ManaValue), Is.EqualTo(("Ajani's Pridemate", 0)));
            game.Resolve(0, Sorcery("You gain 14 life."), "G");
            AnswerAll(game);
            Assert.That(Counters(pride), Is.EqualTo(1), "Once for each event, not for each life.");
            var enemy = game.Put(1, Bear);
            game.Main(0);
            game.Use(0, ajani, "exile Ajani");
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That((ajani.Zone, enemy.Zone, pride.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)), "It counts as it resolves.");
        }

        [Test]
        public void DragonMageCanEndTheGameInADraw()
        {
            var game = new TestGame(2, librarySize: 13).Main();
            var mage = game.Put(0, Real("Dragon Mage"));
            game.Attack((mage, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((game.State.IsGameOver, game.Player(0).HasLost, game.Player(1).HasLost), Is.EqualTo((true, true, true)));
        }

        [Test]
        public void IchorRatsCanEndTheGameInADraw()
        {
            var game = new TestGame(2).Main();
            foreach (var id in new[] { 0, 1 }) Effects(game).AddPoison(id, 9);
            game.Cast(0, Real("Ichor Rats"), "BBC");
            AnswerAll(game);
            Assert.That((game.State.IsGameOver, game.Player(0).HasLost, game.Player(1).HasLost), Is.EqualTo((true, true, true)));
        }

        // ---------------------------------------------------------------- Attacks and blocks

        [Test]
        public void TheBugbearHasItsAbilityTwiceAfterTwoActivations()
        {
            var game = new TestGame().Main();
            var den = game.Put(0, Real("Den of the Bugbear"));
            game.GiveMana(0, "RRCCCCCC");
            game.Use(0, den, "becomes");
            game.ResolveStack();
            game.Use(0, den, "becomes");
            game.ResolveStack();
            game.Attack((den, At(1)));
            AnswerAll(game);
            Assert.That((Stats(den), game.Named(0, "Goblin").Count, game.Named(0, "Goblin").All(c => c.IsTapped && c.AttackTarget.PlayerId == 1)), Is.EqualTo(((3, 2), 2, true)));
        }

        [Test]
        public void BrimazsCatsAreNeverDeclared()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature you control attacks, you gain 1 life."));
            game.Put(0, Enchantment("Whenever a creature you control blocks, you gain 1 life."));
            var brimaz = game.Put(0, Real("Brimaz, King of Oreskos"));
            game.Attack((brimaz, At(1)));
            AnswerAll(game);
            var cat = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((game.Player(0).Life, cat.IsTapped, cat.HasKeyword(Keyword.Vigilance), cat.AttackTarget.IsNone), Is.EqualTo((41, false, true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var ox = game.Put(1, Creature(3, 6));
            game.Fight(ox, At(0), brimaz);
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsToken), game.Player(0).Life), Is.EqualTo((2, 42)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(ox.DamageMarked, Is.EqualTo(4), "3 from Brimaz and 1 from the cat that blocks with him.");
        }

        [Test]
        public void StormsingerCopiesOnlyTokensOfThisTurn()
        {
            var game = new TestGame().Main();
            var singer = game.Put(0, Real("Redoubled Stormsinger"));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.Main(0);
            game.Resolve(0, Sorcery("Create a 2/2 white Cat creature token with \"Whenever this creature attacks, you gain 1 life.\""), "G");
            game.Attack((singer, At(1)));
            AnswerAll(game);
            Assert.That((game.Named(0, "Elf").Count, game.Named(0, "Cat").Count, game.Named(0, "Cat").Count(c => c.IsTapped && !c.AttackTarget.IsNone), game.Player(0).Life), Is.EqualTo((1, 2, 1, 40)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Named(0, "Cat").Count, Is.EqualTo(1));
        }

        [Test]
        public void EsikasChariotCopiesWhatTheTokenIs()
        {
            var game = new TestGame().Main();
            var chariot = game.Cast(0, Real("Esika's Chariot"), "GCCC");
            AnswerAll(game);
            var cats = game.Named(0, "Cat");
            Assert.That(cats.Count, Is.EqualTo(2));
            game.Main(0);
            Effects(game).AddCounters(cats[0].InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Use(0, chariot, "Crew");
            AnswerAll(game);
            Assert.That(chariot.IsCreature, Is.True);
            game.Attack((chariot, At(1)));
            AnswerAll(game);
            Assert.That((game.Named(0, "Cat").Count, game.Named(0, "Cat").Select(Counters).Sum(), game.Named(0, "Cat").Count(c => c.IsTapped)), Is.EqualTo((3, 1, 2)));
        }

        [Test]
        public void KeeperOfFablesTriggersForEachPlayer()
        {
            var game = new TestGame().Main();
            var (keeper, bear, human) = (game.Put(0, Real("Keeper of Fables")), game.Put(0, Bear), game.Put(0, Creature(1, 1, subtype: "Human")));
            var fast = game.Put(0, Creature(1, 1, "First strike", "Elf"));
            var hand = game.Player(0).Hand.Count;
            game.Attack((keeper, At(1)), (bear, At(2)), (human, At(3)), (fast, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3), "First strike, and then two players at once.");
        }

        [Test]
        public void MalcolmCountsTheOpponentsAndNotThePirates()
        {
            var game = new TestGame().Main();
            var malcolm = game.Put(0, Real("Malcolm, Keen-Eyed Navigator"));
            var (one, two) = (game.Put(0, Creature(1, 1, subtype: "Pirate")), game.Put(0, Creature(1, 1, "{T}: This creature deals 1 damage to each opponent.", "Pirate")));
            game.Attack((malcolm, At(1)), (one, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
            game.Use(0, two, "damage");
            AnswerAll(game);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(4));
        }

        [Test]
        public void WorldAtWarReboundsAndUntapsOnlyAttackers()
        {
            var game = new TestGame().Main();
            var (bear, elf) = (game.Put(0, Bear), game.Put(0, Creature(1, 1, "{T}: Add {G}.")));
            var war = game.Put(0, Real("World at War"), ZoneType.Hand);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == elf.InstanceId));
            game.GiveMana(0, "RRCCC");
            game.Submit(new CastSpell(0, war.InstanceId));
            game.ResolveStack();
            Assert.That(war.Zone, Is.EqualTo(ZoneType.Exile));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((bear.IsTapped, elf.IsTapped), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            AnswerAll(game);
            Assert.That((game.State.ActivePlayerId, bear.IsTapped, elf.IsTapped), Is.EqualTo((0, false, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.ActivePlayerId, Is.Zero);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That(war.Zone, Is.EqualTo(ZoneType.Graveyard), "Cast from exile it is a normal spell.");
        }

        [Test]
        public void DalkovanEncampmentGivesWarriorsForEveryAttack()
        {
            var game = new TestGame().Main();
            var (camp, bear) = (game.Put(0, Real("Dalkovan Encampment")), game.Put(0, Bear));
            game.GiveMana(0, "WCC");
            game.Use(0, camp, "Whenever you attack");
            game.ResolveStack();
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That((game.Named(0, "Warrior").Count, game.Named(0, "Warrior").All(c => c.IsTapped && !c.AttackTarget.IsNone)), Is.EqualTo((2, true)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Named(0, "Warrior").Count, Is.Zero);
        }

        [Test]
        public void BreechesChoosesEachModeOnlyOnceATurn()
        {
            var game = new TestGame().Main();
            var pirates = Enumerable.Range(0, 3).Select(_ => game.Put(0, Creature(1, 1, subtype: "Pirate"))).ToList();
            var breeches = game.Put(0, Real("Breeches, Eager Pillager"));
            var wall = game.Put(1, Creature(0, 4));
            game.Attack(pirates.Append(breeches).Select(p => (p, At(1))).ToArray());
            AnswerAll(game);
            Assert.That((game.Named(0, "Treasure").Count, game.Player(0).Exile.Count), Is.EqualTo((1, 1)), "The fourth ability has no mode left.");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<DeclareBlockers>().Any(b => b.Blocks.Any(x => x.BlockerId == wall.InstanceId)), Is.False);
        }

        [Test]
        public void XantchaCannotAttackHerOwnerAndAnybodyPaysForHer()
        {
            var game = new TestGame(3).Main();
            var xantcha = game.Cast(0, Real("Xantcha, Sleeper Agent"), "BRC");
            AnswerAll(game);
            var holder = xantcha.ControllerId;
            Assert.That((xantcha.OwnerId, holder != 0, xantcha.Zone), Is.EqualTo((0, true, ZoneType.Battlefield)));
            game.GiveMana(0, "CCC");
            var hand = game.Player(0).Hand.Count;
            game.Use(0, xantcha, "draw a card");
            AnswerAll(game);
            Assert.That((game.Player(holder).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((38, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, holder);
            game.AssertRejected(new DeclareAttackers(holder, new AttackDeclaration(xantcha.InstanceId, At(0))), "");
        }

        [Test]
        public void EdgarMarkovMustBeThereAsTheAbilityResolves()
        {
            foreach (var leaves in new[] { false, true })
            {
                var game = new TestGame().Main();
                var edgar = game.Put(0, Real("Edgar Markov"));
                game.Cast(0, Creature(1, 1, subtype: "Vampire"), "G");
                Assert.That(game.State.Stack.Count, Is.EqualTo(2));
                if (leaves) game.Resolve(0, Instant("Destroy target creature."), "G", On(edgar));
                AnswerAll(game);
                Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(leaves ? 0 : 1));
            }
        }

        // ---------------------------------------------------------------- Tokens, copies and counters

        [Test]
        public void GalvanicIterationIsNotCastAgain()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you cast an instant or sorcery spell, put a charge counter on this enchantment."));
            game.Resolve(0, Real("Galvanic Iteration"), "UR");
            AnswerAll(game);
            game.Cast(0, Sorcery("Choose one —\n• You gain 3 life.\n• You draw a card."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(0).Battlefield[0].GetCounters("charge")), Is.EqualTo((46, 2)));
        }

        [Test]
        public void DoubleMajorMakesATokenThatWasNotCreated()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            var king = game.Cast(0, MockDecks.Card("King", "{G}", "Legendary Creature — Elf", "When King enters, you gain 1 life.", 2, 2), "G");
            game.Resolve(0, Real("Double Major"), "GU", On(king));
            AnswerAll(game);
            Assert.That((game.Named(0, "King").Count, game.Named(0, "King").Count(c => c.Effective.HasType("Legendary")), game.Player(0).Life, king.Zone), Is.EqualTo((2, 1, 42, ZoneType.Battlefield)));
        }

        [Test]
        public void IncreasingVengeanceKeepsTheKicker()
        {
            foreach (var flashback in new[] { false, true })
            {
                var game = new TestGame().Main();
                var vengeance = game.Put(0, Real("Increasing Vengeance"), flashback ? ZoneType.Graveyard : ZoneType.Hand);
                var gift = game.Put(0, Sorcery("Kicker {2}\nYou gain 1 life. If this spell was kicked, you gain 4 life instead."), ZoneType.Hand);
                game.GiveMana(0, "GCC" + (flashback ? "RRCCC" : "RR"));
                game.Submit(new CastSpell(0, gift.InstanceId, option: "Kicker"));
                game.Submit(new CastSpell(0, vengeance.InstanceId, option: flashback ? "Flashback" : null, targets: new[] { On(gift) }));
                AnswerAll(game);
                Assert.That((game.Player(0).Life, vengeance.Zone), Is.EqualTo(flashback ? (52, ZoneType.Exile) : (48, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void ZimoneDoublesEveryKindOnItsOwn()
        {
            var game = new TestGame().Main();
            var zimone = game.Put(0, Real("Zimone, Paradox Sculptor"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 3);
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            game.Put(0, Enchantment("If one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters are put on it instead."));
            game.GiveMana(0, "GU");
            game.Use(0, zimone, "Double", On(bear));
            AnswerAll(game);
            Assert.That((Counters(bear), bear.GetCounters("charge")), Is.EqualTo((7, 2)));
        }

        [Test]
        public void GenerousPatronTriggersForEachCreature()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Bear), game.Put(2, Bear));
            var hand = game.Player(0).Hand.Count;
            var patron = game.Cast(0, Real("Generous Patron"), "GCC");
            game.ResolveStack();
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                var options = game.State.PendingChoice.Options.ToList();
                var at = options.FindIndex(o => o.CardId == one.InstanceId || o.CardId == two.InstanceId);
                game.Choose(at >= 0 ? at : 0);
            }
            AnswerAll(game);
            Assert.That((patron.Zone, Counters(one), Counters(two), game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, 1, 1, 2)));
        }

        [Test]
        public void HazelCopiesASquirrelTwice()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Hazel of the Rootbloom"));
            game.Resolve(0, Sorcery("Create a 1/1 green Squirrel creature token."), "G");
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Named(0, "Squirrel").Count, Is.EqualTo(3));
        }

        [Test]
        public void AbdelAdrianCountsTokensAndGivesCardsBackToTheirOwners()
        {
            var game = new TestGame().Main();
            var (ring, other) = (game.Put(0, Artifact("Ring")), game.Put(1, Artifact("Stolen")));
            game.Resolve(0, Sorcery("Gain control of target artifact."), "G", On(other));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            var abdel = game.Cast(0, Real("Abdel Adrian, Gorion's Ward"), "WCCCC");
            game.ResolveStack();
            for (var i = 0; i < 10 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(0);
            }
            var soldiers = game.Named(0, "Soldier").Count;
            var exiled = new[] { ring, other }.Count(c => c.Zone == ZoneType.Exile) + (game.Named(0, "Elf").Count == 0 ? 1 : 0);
            Assert.That((soldiers, exiled), Is.EqualTo((3, 3)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(abdel));
            AnswerAll(game);
            Assert.That((ring.ControllerId, other.ControllerId, other.Zone, game.Named(0, "Soldier").Count, game.Named(0, "Elf").Count), Is.EqualTo((0, 1, ZoneType.Battlefield, 3, 0)));
        }

        [Test]
        public void OcelotPrideCopiesEachTokenOfThisTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ocelot Pride"));
            for (var i = 0; i < 9; i++) game.Put(0, Forest);
            game.Resolve(0, Sorcery("Create a Treasure token. You gain 1 life."), "G");
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Cat").Count), Is.EqualTo((2, 2)));
        }

        // ---------------------------------------------------------------- Drawing, casting and other choices

        [Test]
        public void VnwxtDoublesEveryDraw()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vnwxt, Verbose Host"));
            game.Player(0).Speed = 4;
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Draw three cards."), "G");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(6));
        }

        [Test]
        public void UnderrealmLichDrawsNothingFromAnEmptyLibrary()
        {
            var game = new TestGame().Main();
            var lich = game.Put(0, Real("Underrealm Lich"));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Sorcery("Draw two cards."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count), Is.EqualTo((2, 5)));
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Cast(0, Sorcery("Draw two cards."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).HasLost, game.Player(0).Hand.Count - hand), Is.EqualTo((false, 2)));
            lich.IsTapped = true;
            game.Use(0, lich, "Pay 4 life");
            AnswerAll(game);
            Assert.That((lich.HasKeyword(Keyword.Indestructible), game.Player(0).Life), Is.EqualTo((true, 36)));
        }

        [Test]
        public void JolraelCountsHerHandOnce()
        {
            var game = new TestGame().Main();
            var jolrael = game.Put(0, Real("Jolrael, Mwonvuli Recluse"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "GGCCCC");
            game.Use(0, jolrael, "base power");
            AnswerAll(game);
            Assert.That((Stats(jolrael), Stats(bear)), Is.EqualTo(((hand, hand), (hand + 1, hand + 1))));
            game.Resolve(0, Instant("Draw a card."), "G");
            AnswerAll(game);
            var late = game.Put(0, Bear);
            Assert.That((Stats(jolrael), Stats(late)), Is.EqualTo(((hand, hand), (2, 2))));
        }

        [Test]
        public void GluntchChoosesThreeDifferentPlayers()
        {
            foreach (var players in new[] { 2, 4 })
            {
                var game = new TestGame(players).Main();
                game.Put(0, Real("Gluntch, the Bestower"));
                var hands = Enumerable.Range(0, players).Select(i => game.Player(i).Hand.Count).ToList();
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                var drew = Enumerable.Range(0, players).Where(i => game.Player(i).Hand.Count > hands[i]).ToList();
                var treasures = Enumerable.Range(0, players).Where(i => game.Named(i, "Treasure").Count == 2).ToList();
                Assert.That((drew.Count, treasures.Count, drew.Intersect(treasures).Count()), Is.EqualTo((1, players == 2 ? 0 : 1, 0)));
            }
        }

        [Test]
        public void ZombieApocalypseReturnsAHumanAndDestroysIt()
        {
            var game = new TestGame().Main();
            var both = game.Put(0, Creature(2, 2, "When this creature enters, you gain 1 life.", "Zombie Human"), ZoneType.Graveyard);
            var (zombie, human) = (game.Put(0, Creature(2, 2, subtype: "Zombie"), ZoneType.Graveyard), game.Put(1, Creature(2, 2, subtype: "Human")));
            game.Resolve(0, Real("Zombie Apocalypse"), "BBBCCC");
            AnswerAll(game);
            Assert.That((both.Zone, zombie.Zone, zombie.IsTapped, human.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true, ZoneType.Graveyard, 41)));
        }

        [Test]
        public void AthreosAlsoAsksForATokenAndForWhatOthersControl()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Athreos, God of Passage"));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.Cast(0, Instant("Destroy target creature."), "G", On(game.Named(0, "Elf").Single()));
            AnswerAll(game);
            Assert.That(Enumerable.Range(1, 3).Count(i => game.Player(i).Life == 37), Is.EqualTo(1));
            var bear = game.Put(0, Bear);
            HandOver(game, 1);
            game.Main(1);
            game.Resolve(1, Sorcery("Gain control of target creature."), "G", On(bear));
            Assert.That(bear.ControllerId, Is.EqualTo(1));
            game.Cast(1, Instant("Destroy target creature."), "G", On(bear));
            AnswerAll(game, 1);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void GodEternalBontuDrawsBeforeOtherAbilities()
        {
            var game = new TestGame().Main();
            var lands = Enumerable.Range(0, 3).Select(_ => game.Put(0, Forest)).ToList();
            game.Put(0, Enchantment("Whenever you draw a card, you gain 1 life."));
            var hand = game.Player(0).Hand.Count;
            var bontu = game.Cast(0, Real("God-Eternal Bontu"), "BBCCCC");
            game.ResolveStack();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            AnswerAll(game);
            var gone = lands.Count(l => l.Zone == ZoneType.Graveyard);
            Assert.That((bontu.Zone, gone > 0, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, true, 4 - game.Player(0).Battlefield.Count(c => c != bontu))));
        }

        [Test]
        public void FracturedRealmLeavesReplacementsAlone()
        {
            var game = new TestGame().Main();
            var room = game.Put(0, Two("Mirror Room"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCCC");
            game.Submit(new CastSpell(0, room.InstanceId, faceIndex: 1));
            game.ResolveStack();
            var elk = game.Cast(0, Creature(1, 1, "This creature enters with a +1/+1 counter on it.\nWhen this creature enters, you gain 1 life."), "G");
            AnswerAll(game);
            Assert.That((room.Name, Counters(elk), game.Player(0).Life), Is.EqualTo(("Fractured Realm", 1, 42)));
        }

        [Test]
        public void SurlyBadgersaurFightsBeforeTheSpellThatWasPaidFor()
        {
            var game = new TestGame().Main();
            var badger = game.Put(0, Real("Surly Badgersaur"));
            var ox = game.Put(1, Creature(1, 4));
            EmptyHand(game, 0);
            var trash = game.Put(0, Instant("You gain 5 life."), ZoneType.Hand);
            var spell = game.Put(0, Sorcery("As an additional cost to cast this spell, discard a card.\nDraw a card."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId));
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((trash.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 2)));
            game.Pass();
            while (game.State.Stack.Count == 2) game.Pass();
            Assert.That((ox.DamageMarked, badger.DamageMarked, spell.Zone), Is.EqualTo((3, 1, ZoneType.Stack)));
        }

        [Test]
        public void MendicantCoresCopyIsNotCreated()
        {
            var game = new TestGame().Main();
            var core = game.Put(0, Real("Mendicant Core, Guidelight"));
            game.Player(0).Speed = 4;
            game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            game.Cast(0, Artifact("Rock"), "CC");
            AnswerAll(game);
            Assert.That((game.Named(0, "Rock").Count, core.Power), Is.EqualTo((2, 3)));
        }

        [Test]
        public void TiamatMustBeCastButFromAnywhere()
        {
            foreach (var isCast in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.PutOnTop(0, MockDecks.Creature("Red Dragon", "{4}{R}", "Dragon", 4, 4));
                var hand = game.Player(0).Hand.Count;
                var tiamat = game.Put(0, Real("Tiamat"), isCast ? ZoneType.Command : ZoneType.Graveyard, isCommander: isCast);
                game.GiveMana(0, "WUBRGCC");
                if (isCast) game.Submit(new CastSpell(0, tiamat.InstanceId));
                else game.Cast(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(tiamat));
                AnswerAll(game);
                Assert.That((tiamat.Zone, game.Player(0).Hand.Any(c => c.Name == "Red Dragon")), Is.EqualTo((ZoneType.Battlefield, isCast)));
            }
        }

        [Test]
        public void StonybrookReducesAMerfolkWizardOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Stonybrook Banneret"));
            var wizard = game.Put(0, MockDecks.Creature("Sage", "{2}{U}", "Merfolk Wizard", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "U");
            game.AssertRejected(new CastSpell(0, wizard.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, wizard.InstanceId));
        }

        [Test]
        public void PhyrexianVindicatorSendsBackEachDamage()
        {
            var game = new TestGame().Main();
            var vindicator = game.Put(1, Real("Phyrexian Vindicator"));
            var ox = game.Put(0, Creature(4, 7));
            game.Fight(ox, At(1), vindicator);
            game.AdvanceTo(TurnStep.CombatDamage);
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++)
            {
                var at = game.State.PendingChoice.Options.ToList().FindIndex(o => o.Value == 0 && o.CardId == null);
                game.Choose(at < 0 ? 0 : at);
            }
            AnswerAll(game);
            Assert.That((vindicator.DamageMarked, vindicator.Zone, game.Player(0).Life + game.Player(1).Life + game.Player(2).Life + game.Player(3).Life + (ox.Zone == ZoneType.Battlefield ? 7 - ox.DamageMarked : 0)),
                Is.EqualTo((0, ZoneType.Battlefield, 160 + 7 - 5 - 4)));
        }

        [Test]
        public void BlinkmothNexusCanGrowItselfWhileItBlocks()
        {
            var game = new TestGame().Main(1);
            var nexus = game.Put(0, Real("Blinkmoth Nexus"));
            var bear = game.Put(1, Bear);
            HandOver(game, 0);
            game.GiveMana(0, "C");
            game.Use(0, nexus, "becomes");
            game.ResolveStack();
            game.Fight(bear, At(0), nexus);
            HandOver(game, 0);
            game.GiveMana(0, "C");
            game.Use(0, nexus, "gets +1/+1", On(nexus));
            game.ResolveStack();
            Assert.That((nexus.IsTapped, Stats(nexus)), Is.EqualTo((true, (2, 2))));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((bear.Zone, nexus.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void SunfallIncubatesNothingFromAnEmptyBoard()
        {
            foreach (var creatures in new[] { 0, 2 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < creatures; i++) game.Put(1, Creature(2, 2, "Indestructible"));
                game.Resolve(0, Real("Sunfall"), "WWCCC");
                var token = game.Player(0).Battlefield.Single();
                Assert.That((token.IsCreature, Counters(token), game.Player(1).Battlefield.Count), Is.EqualTo((false, creatures, 0)));
                game.GiveMana(0, "CC");
                game.Use(0, token, "Transform");
                game.ResolveStack();
                Assert.That(token.Zone == ZoneType.Battlefield && token.IsCreature, Is.EqualTo(creatures > 0));
            }
        }

        [Test]
        public void TreasureMapLooksOnlyAfterItsOwnAbility()
        {
            var game = new TestGame().Main();
            var map = game.Put(0, Two("Treasure Map"));
            Effects(game).AddCounters(map.InstanceId, "landmark", 3);
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That((map.Name, map.GetCounters("landmark")), Is.EqualTo(("Treasure Map", 3)));
            game.GiveMana(0, "C");
            game.Use(0, map, "Scry");
            AnswerAll(game);
            Assert.That((map.Name, map.GetCounters("landmark"), game.Named(0, "Treasure").Count), Is.EqualTo(("Treasure Cove", 0, 3)));
        }

        [Test]
        public void RadstormCountsSpellsThatWereCountered()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            var elf = game.Cast(0, Named("Elf", 1, 1), "G");
            game.Resolve(0, Instant("Counter target spell."), "G", On(elf));
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Cast(0, Real("Radstorm"), "UCCC");
            AnswerAll(game);
            Assert.That(Counters(bear), Is.EqualTo(4));
        }

        [Test]
        public void GogoCopiesWithTheSameModeAndSource()
        {
            var game = new TestGame().Main();
            var gogo = game.Put(0, Real("Gogo, Master of Mimicry"));
            var pinger = game.Put(0, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            game.Use(0, pinger, "damage", At(1));
            game.GiveMana(0, "CCCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == gogo.InstanceId).Select(a => new ActivateAbility(0, gogo.InstanceId, a.AbilityIndex, new[] { GameTarget.Ability(game.State.Stack.Last().Id) }, x: 2)).First());
            AnswerAll(game);
            Assert.That(Enumerable.Range(0, 4).Sum(i => 40 - game.Player(i).Life), Is.EqualTo(3));
        }

        [Test]
        public void CollectiveEffortIsPaidWithSickCreatures()
        {
            var game = new TestGame().Main();
            var (sick, giant) = (game.Put(0, Creature(1, 1)), game.Put(1, Creature(5, 5)));
            sick.SummoningSickness = true;
            var shrine = game.Put(1, Enchantment("Flying"));
            var effort = game.Put(0, Real("Collective Effort"), ZoneType.Hand);
            game.GiveMana(0, "WWC");
            game.Submit(new CastSpell(0, effort.InstanceId, modes: new[] { 0, 1 }, targets: new[] { On(giant), On(shrine) }));
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((sick.IsTapped, effort.ManaValue), Is.EqualTo((true, 3)));
            AnswerAll(game);
            Assert.That((giant.Zone, shrine.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void TempleAltisaurLeavesOneFromEachSource()
        {
            foreach (var temples in new[] { 1, 2 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < temples; i++) game.Put(1, Real("Temple Altisaur"));
                var dino = game.Put(1, Creature(3, 3, subtype: "Dinosaur"));
                var trampler = game.Put(0, Creature(5, 5, "Trample"));
                game.Fight(trampler, At(1), dino);
                game.AdvanceTo(TurnStep.CombatDamage);
                AnswerAll(game);
                Assert.That((dino.DamageMarked, game.Player(1).Life), Is.EqualTo((1, 38)));
            }
        }

        [Test]
        public void SurgeOfSalvationAlsoProtectsWhatComesLater()
        {
            var game = new TestGame().Main();
            var first = game.Put(0, Creature(2, 2));
            game.Resolve(0, Real("Surge of Salvation"), "W");
            var late = game.Put(0, Creature(2, 2));
            Assert.That((first.HasKeyword(Keyword.Hexproof), late.HasKeyword(Keyword.Hexproof)), Is.EqualTo((true, false)));
            game.Resolve(0, MockDecks.Card("Fire", "{R}", "Instant", "Fire deals 5 damage to each creature."), "R");
            Assert.That((first.DamageMarked, late.DamageMarked, late.Zone), Is.EqualTo((0, 0, ZoneType.Battlefield)));
        }

        [Test]
        public void RoxannesManaHasNoLimits()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Roxanne, Starfall Savant"));
            game.Resolve(0, Sorcery("Create a colorless artifact token named Gem with \"{T}: Add {G}. Spend this mana only to cast creature spells.\""), "G");
            var gem = game.Named(0, "Gem").Single();
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == gem.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(2));
            var gift = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            game.Submit(new CastSpell(0, gift.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(1));
        }
    }
}

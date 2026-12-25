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

        // ---------------------------------------------------------------- Rules that hold for a turn, and what a card remembers

        [Test]
        public void AutumnsVeilStopsBlueSpellsButNotBlueAbilities()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Autumn's Veil"), "G");
            var elf = game.Cast(0, Named("Elf", 1, 1), "G");
            HandOver(game, 1);
            game.Resolve(1, MockDecks.Card("No", "{U}", "Instant", "Counter target spell."), "U", On(elf));
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Stack));
            var murder = game.Put(1, MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature."), ZoneType.Hand);
            HandOver(game, 1);
            game.GiveMana(1, "B");
            game.AssertRejected(new CastSpell(1, murder.InstanceId, targets: new[] { On(bear) }), "");
            var seer = game.Put(1, MockDecks.Card("Seer", "{U}", "Creature — Wizard", "{0}: Counter target spell.", 1, 1));
            game.Use(1, seer, "Counter", On(elf));
            game.ResolveStack();
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void EndrekSahrsSacrificeTriggersOnlyOnceAtATime()
        {
            var game = new TestGame().Main();
            var endrek = game.Put(0, Real("Endrek Sahr, Master Breeder"));
            game.Cast(0, MockDecks.Creature("Giant", "{7}", "Giant", 7, 7), "CCCCCCC");
            while (game.Named(0, "Thrull").Count == 0) game.Pass();
            Assert.That((game.Named(0, "Thrull").Count, game.State.Stack.Count(i => i.Kind == StackItemKind.Ability)), Is.EqualTo((7, 1)));
            HandOver(game, 0);
            game.Resolve(0, MockDecks.Card("Stop", "{U}", "Instant", "Counter target triggered ability."), "U", GameTarget.Ability(game.State.Stack.First(i => i.Kind == StackItemKind.Ability).Id));
            Assert.That((endrek.Zone, game.State.Stack.Count(i => i.Kind == StackItemKind.Ability)), Is.EqualTo((ZoneType.Battlefield, 1)), "It triggers again at once.");
            AnswerAll(game);
            Assert.That(endrek.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void WhisperingMadnessIsEncodedAfterTheDraw()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            EmptyHand(game, 0);
            var hands = game.Player(1).Hand.Count;
            var madness = game.Cast(0, Real("Whispering Madness"), "UBCC");
            AnswerAll(game);
            Assert.That((madness.Zone, game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Exile, hands, hands)));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((madness.Zone, game.Player(1).Graveyard.Count), Is.EqualTo((ZoneType.Exile, 2 * hands)), "The copy was cast.");
        }

        [Test]
        public void ParapetThrasherDoesNothingTheFourthTime()
        {
            var game = new TestGame().Main();
            var thrasher = game.Put(0, Real("Parapet Thrasher"));
            var rock = game.Put(1, Artifact("Rock"));
            for (var i = 0; i < 4; i++) game.Put(0, Creature(1, 1, "{0}: Untap this creature.", "Dragon"));
            var dragons = game.Player(0).Battlefield.Where(c => c != thrasher).ToList();
            game.Attack((dragons[0], At(1)), (dragons[1], At(2)), (dragons[2], At(3)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((rock.Zone, game.Player(0).Exile.Count, Enumerable.Range(1, 3).Select(i => 40 - game.Player(i).Life).Sum()), Is.EqualTo((ZoneType.Graveyard, 1, 3 + 8)));
        }

        [Test]
        public void LightPawsLeavesAnAuraThatDoesNotFitInTheLibrary()
        {
            foreach (var fits in new[] { false, true })
            {
                var game = new TestGame().Main();
                var paws = game.Put(0, Real("Light-Paws, Emperor's Voice"));
                var other = game.PutOnTop(0, MockDecks.Card("Second", "{1}", "Enchantment — Aura", fits ? "Enchant creature" : "Enchant creature an opponent controls"));
                game.PutOnTop(0, MockDecks.Card("First", "{1}", "Enchantment — Aura", "Enchant creature"));
                game.Cast(0, MockDecks.Card("First", "{1}", "Enchantment — Aura", "Enchant creature"), "C", On(paws));
                AnswerAll(game);
                Assert.That((other.Zone, other.AttachedToId == paws.InstanceId), Is.EqualTo((fits ? ZoneType.Battlefield : ZoneType.Library, fits)));
            }
        }

        [Test]
        public void ElugesFloodStaysWithoutElugeAndBluePaysGenericToo()
        {
            var game = new TestGame().Main();
            var eluge = game.Put(0, Real("Eluge, the Shoreless Sea"), ZoneType.Hand);
            Assert.That(Stats(eluge), Is.EqualTo((0, 0)));
            var (one, two) = (game.Put(0, Forest), game.Put(0, Forest));
            game.Put(0, MockDecks.BasicLand('U'));
            foreach (var land in new[] { one, two }) Effects(game).AddCounters(land.InstanceId, "flood", 1);
            game.GiveMana(0, "UUUC");
            game.Submit(new CastSpell(0, eluge.InstanceId));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            AnswerAll(game);
            var flooded = game.State.Battlefield.Where(c => c.Effective.HasType("Island")).ToList();
            Assert.That((eluge.Zone, flooded.Count > 1), Is.EqualTo((ZoneType.Battlefield, true)));
            // {3}{R} becomes {1}{R}.
            var blue = game.Put(0, MockDecks.Card("Bolt", "{3}{R}", "Instant", "You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, blue.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(eluge));
            Assert.That(flooded.All(c => c.Effective.HasType("Island")), Is.True);
        }

        [Test]
        public void RamosCountsColorsAndNotSymbols()
        {
            var game = new TestGame().Main();
            var ramos = game.Put(0, Real("Ramos, Dragon Engine"));
            game.Resolve(0, MockDecks.Card("Gold", "{G}{G}{U}", "Instant", "You gain 1 life."), "GGU");
            AnswerAll(game);
            Assert.That(Counters(ramos), Is.EqualTo(2));
            game.Cast(0, Artifact("Rock"), "C");
            AnswerAll(game);
            Assert.That(Counters(ramos), Is.EqualTo(2));
        }

        [Test]
        public void GrimaTakesTheWholeLibraryWithoutASpell()
        {
            var game = new TestGame().Main();
            var grima = game.Put(0, Real("Gríma, Saruman's Footman"));
            var count = game.Player(1).Library.Count;
            game.Attack((grima, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((game.Player(1).Library.Count + game.Player(1).Exile.Count, game.Player(1).HasLost), Is.EqualTo((count, false)));
        }

        [Test]
        public void ATarPitThatCameThisTurnCannotAttack()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life."));
            var pit = game.Put(0, Real("Creeping Tar Pit"));
            pit.SummoningSickness = true;
            game.GiveMana(0, "UBC");
            game.Use(0, pit, "becomes");
            game.ResolveStack();
            Assert.That((pit.IsCreature, game.Player(0).Life, LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == pit.InstanceId)), Is.EqualTo((true, 40, false)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(pit.InstanceId, At(1))), "");
        }

        [Test]
        public void RottenmouthViperIsPaidWithPermanentsAndGrows()
        {
            var game = new TestGame().Main();
            var rocks = Enumerable.Range(0, 2).Select(i => game.Put(0, Artifact("Rock " + i))).ToList();
            var viper = game.Put(0, Real("Rottenmouth Viper"), ZoneType.Hand);
            foreach (var id in new[] { 1, 2, 3 }) EmptyHand(game, id);
            var land = game.Put(1, Forest);
            game.GiveMana(0, "BCCC");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == viper.InstanceId);
            game.Submit(cast);
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(rocks.All(c => c.Zone == ZoneType.Graveyard), Is.True);
            AnswerAll(game);
            Assert.That((viper.GetCounters("blight"), land.Zone, game.Player(1).Life), Is.EqualTo((1, ZoneType.Battlefield, 36)), "Nobody can sacrifice a land for it.");
            game.Main(0);
            game.Attack((viper, At(1)));
            game.ResolveStack();
            AnswerAll(game, 1);
            Assert.That(viper.GetCounters("blight"), Is.EqualTo(2));
        }

        [Test]
        public void GemstoneMineStaysWhenItsLastCounterIsTakenAnotherWay()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, Real("Gemstone Mine"));
            Effects(game).AddCounters(mine.InstanceId, "mining", 1 - mine.GetCounters("mining"));
            Effects(game).AddCounters(mine.InstanceId, "mining", -1);
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That((mine.Zone, LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == mine.InstanceId)), Is.EqualTo((ZoneType.Battlefield, false)));
            Effects(game).AddCounters(mine.InstanceId, "mining", 1);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == mine.InstanceId));
            Assert.That((mine.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ANewKessAllowsAnotherSpell()
        {
            var game = new TestGame().Main();
            var kess = game.Put(0, Real("Kess, Dissident Mage"));
            var spells = Enumerable.Range(1, 3).Select(i => game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard)).ToList();
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, spells[0].InstanceId));
            game.ResolveStack();
            Assert.That(spells[0].Zone, Is.EqualTo(ZoneType.Exile));
            game.AssertRejected(new CastSpell(0, spells[1].InstanceId), "");
            game.Resolve(0, Instant("Exile target creature, then return it to the battlefield under its owner's control."), "G", On(kess));
            game.Submit(new CastSpell(0, spells[1].InstanceId));
        }

        [Test]
        public void TreeOfRedemptionChangesOnlyItsBaseToughness()
        {
            var game = new TestGame().Main();
            var tree = game.Put(0, Real("Tree of Redemption"));
            Effects(game).AddCounters(tree.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Use(0, tree, "Exchange");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, tree.Toughness), Is.EqualTo((15, 42)));
        }

        [Test]
        public void StrongBackDoesNotPayForItself()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var back = game.Put(0, Real("Strong Back"), ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.AssertRejected(new CastSpell(0, back.InstanceId, targets: new[] { On(bear) }), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, back.InstanceId, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equip {3}"));
            game.Use(0, sword, "Equip", On(bear));
            game.ResolveStack();
            Assert.That(Stats(bear), Is.EqualTo((6, 6)));
        }

        [Test]
        public void LunarConvocationCountsWhatHappenedAndNotTheTotal()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lunar Convocation"));
            game.Resolve(0, Sorcery("You gain 1 life. You lose 2 life."), "G");
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count + (game.State.PendingChoice != null ? 2 : 0), Is.EqualTo(2));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Named(0, "Bat").Count), Is.EqualTo((39, 39, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.Zero);
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That((game.State.Stack.Count, game.Player(1).Life), Is.EqualTo((0, 39)));
        }

        [Test]
        public void MazesEndLooksForTheTenthGateItself()
        {
            foreach (var gates in new[] { 8, 9 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < gates; i++) game.Put(0, MockDecks.Card("Gate " + i, "", "Land — Gate", ""));
                game.Put(0, MockDecks.Card("Gate 0", "", "Land — Gate", ""));
                game.PutOnTop(0, MockDecks.Card("Last Gate", "", "Land — Gate", ""));
                var maze = game.Put(0, Real("Maze's End"));
                game.GiveMana(0, "CCC");
                game.Use(0, maze, "Search");
                Assert.That(maze.Zone, Is.EqualTo(ZoneType.Hand));
                AnswerAll(game);
                Assert.That((game.State.IsGameOver, game.Named(0, "Last Gate").Count), Is.EqualTo((gates == 9, 1)));
            }
        }

        [Test]
        public void FandanielCountsAsTheSacrificesAreDone()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Fandaniel, Telophoroi Ascian"));
            for (var i = 0; i < 3; i++) game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 40, 34)));
        }

        [Test]
        public void RivazsDragonIsExiledAsAnotherCreatureToo()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rivaz of the Claw"));
            var dragon = game.Put(0, MockDecks.Creature("Wyrm", "{G}", "Dragon", 2, 2), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, dragon.InstanceId));
            AnswerAll(game);
            game.Resolve(0, Instant("Target creature becomes a Frog in addition to its other types until end of turn."), "G", On(dragon));
            game.Cast(0, Instant("Destroy target creature."), "G", On(dragon));
            AnswerAll(game);
            Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void BetorNeedsTenAsTheStepBegins()
        {
            foreach (var toughness in new[] { 2, 3, 13, 33 })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Betor, Kin to All"));
                var bear = game.Put(0, Creature(1, toughness));
                bear.IsTapped = true;
                var hand = game.Player(0).Hand.Count;
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That((game.Player(0).Hand.Count - hand, bear.IsTapped, game.Player(1).Life), Is.EqualTo((toughness > 2 ? 1 : 0, toughness < 13, toughness == 33 ? 20 : 40)));
            }
        }

        [Test]
        public void LathielCountsLifeGainedAndNotTheTotal()
        {
            var game = new TestGame().Main();
            var (lathiel, bear) = (game.Put(0, Real("Lathiel, the Bounteous Dawn")), game.Put(0, Bear));
            game.Resolve(0, Sorcery("You gain 5 life. You lose 7 life."), "G");
            game.AdvanceTo(TurnStep.EndStep);
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(game.State.PendingChoice.Options.Count - 1 < 0 ? 0 : System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == bear.InstanceId)));
            }
            Assert.That((Counters(bear) > 0, Counters(lathiel)), Is.EqualTo((true, 0)));
        }

        [Test]
        public void ARobeOfStarsPhasesOutWithItsCreature()
        {
            var game = new TestGame().Main();
            var (robe, bear) = (game.Put(0, Real("Robe of Stars")), game.Put(0, Bear));
            game.GiveMana(0, "CWC");
            game.Use(0, robe, "Equip {1}", On(bear));
            game.ResolveStack();
            Assert.That(Stats(bear), Is.EqualTo((2, 5)));
            game.Use(0, robe, "phases out");
            game.ResolveStack();
            Assert.That((bear.Zone, robe.Zone), Is.EqualTo((ZoneType.PhasedOut, ZoneType.PhasedOut)));
            game.Main(0);
            Assert.That((bear.Zone, robe.Zone, robe.AttachedToId == bear.InstanceId, Stats(bear)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, true, (2, 5))));
        }

        [Test]
        public void HasteFromTheBanditLordLasts()
        {
            var game = new TestGame().Main();
            var hall = game.Put(0, Real("Hall of the Bandit Lord"));
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.Submit(new TapForMana(0, hall.InstanceId));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.HasKeyword(Keyword.Haste), game.Player(0).Life), Is.EqualTo((true, 37)));
            game.Main(0);
            Assert.That(bear.HasKeyword(Keyword.Haste), Is.True);
        }

        [Test]
        public void LaezelsAcrobaticsBringsEverythingBack()
        {
            var game = new TestGame().Main();
            var elk = game.Put(0, Creature(1, 1, "When this creature enters, you gain 1 life."));
            game.Resolve(0, Real("Lae'zel's Acrobatics"), "WCCC");
            AnswerAll(game);
            var life = game.Player(0).Life;
            Assert.That((elk.Zone, life == 40 || life == 41), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((elk.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, life + 1)));
        }

        [Test]
        public void LilianaOfTheVeilSeparatesIntoTwoPiles()
        {
            var game = new TestGame().Main();
            var liliana = game.Put(0, Real("Liliana of the Veil"));
            Effects(game).AddCounters(liliana.InstanceId, CounterType.Loyalty, 3);
            var things = Enumerable.Range(0, 4).Select(i => game.Put(1, Artifact("Rock " + i))).ToList();
            game.Use(0, liliana, "two piles", At(1));
            AnswerAll(game);
            var left = things.Count(t => t.Zone == ZoneType.Battlefield);
            Assert.That((liliana.Loyalty, things.All(t => t.Zone == ZoneType.Battlefield || t.Zone == ZoneType.Graveyard), left >= 0), Is.EqualTo((0, true, true)));
        }

        [Test]
        public void AnOmenGoesToTheGraveyardWhenItIsCountered()
        {
            foreach (var isCountered in new[] { false, true })
            {
                var game = new TestGame().Main();
                var regent = game.Put(0, Two("Marang River Regent"), ZoneType.Hand);
                game.GiveMana(0, "UCCC");
                game.Submit(new CastSpell(0, regent.InstanceId, faceIndex: 1));
                Assert.That((regent.ManaValue, regent.IsCreature), Is.EqualTo((4, false)));
                if (isCountered) game.Resolve(0, Instant("Counter target spell."), "G", On(regent));
                AnswerAll(game);
                Assert.That((regent.Zone, regent.Name), Is.EqualTo((isCountered ? ZoneType.Graveyard : ZoneType.Library, "Marang River Regent")));
            }
        }

        [Test]
        public void OakhollowVillageAsksWhatTheyAreNow()
        {
            var game = new TestGame().Main();
            var (old, village) = (game.Put(0, Creature(1, 1, subtype: "Frog")), game.Put(0, Real("Oakhollow Village")));
            game.Main(0);
            var elf = game.Cast(0, Named("Elf", 1, 1, "Elf"), "G");
            game.ResolveStack();
            game.Resolve(0, Instant("Target creature becomes a Frog in addition to its other types until end of turn."), "G", On(elf));
            game.GiveMana(0, "G");
            game.Use(0, village, "counter");
            game.ResolveStack();
            Assert.That((Counters(old), Counters(elf)), Is.EqualTo((0, 1)));
        }

        [Test]
        public void UlvenwaldTrackerNeedsTwoCreatures()
        {
            var game = new TestGame().Main();
            var tracker = game.Put(0, Real("Ulvenwald Tracker"));
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "GC");
            var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == tracker.InstanceId);
            game.AssertRejected(new ActivateAbility(0, tracker.InstanceId, ability.AbilityIndex, new[] { On(bear), On(bear) }), "");
            game.Submit(new ActivateAbility(0, tracker.InstanceId, ability.AbilityIndex, new[] { On(bear), On(tracker) }));
            game.ResolveStack();
            Assert.That((tracker.Zone, bear.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        // ---------------------------------------------------------------- From place 3,331 on

        [Test]
        public void TakeTheBaitGivesTheOtherPlayerAnotherCombat()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Bear);
            game.Attack((bear, At(0)));
            HandOver(game, 0);
            game.Resolve(0, Real("Take the Bait"), "RWCC");
            Assert.That(bear.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1), "");
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
        }

        [Test]
        public void SpiderPunkLetsSpellsResolveThatAreTargeted()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Spider-Punk"));
            var elf = game.Cast(1 - 1, Named("Elf", 1, 1), "G");
            game.Resolve(0, Instant("Counter target spell. You gain 1 life."), "G", On(elf));
            game.ResolveStack();
            Assert.That((elf.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 41)));
            game.Put(1, Enchantment("Creatures can't have counters put on them."));
            var spider = game.Cast(0, Named("Widow", 2, 2, "Spider"), "G");
            AnswerAll(game);
            Assert.That(Counters(spider) + (spider.HasKeyword(Keyword.Haste) ? 1 : 0), Is.EqualTo(1), "One or the other.");
        }

        [Test]
        public void YunaCountsAllKindsOfCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Yuna, Grand Summoner"));
            var (rock, bear) = (game.Put(0, Artifact("Rock")), game.Put(0, Bear));
            Effects(game).AddCounters(rock.InstanceId, "charge", 2);
            Effects(game).AddCounters(rock.InstanceId, "oil", 1);
            game.Cast(0, Instant("Destroy target artifact."), "G", On(rock));
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Sum(Counters), Is.EqualTo(3));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void EyeOfNidhoggReplacesColorsAndTypes()
        {
            var game = new TestGame().Main();
            var hero = game.Put(1, MockDecks.Card("Hero", "{G}{W}", "Legendary Artifact Creature — Human Knight", "", 6, 6));
            var eye = game.Cast(0, Real("Eye of Nidhogg"), "BCC", On(hero));
            game.ResolveStack();
            Assert.That((Stats(hero), string.Concat(hero.Effective.Colors), hero.Effective.HasType("Knight"), hero.Effective.HasType("Dragon"), hero.Effective.HasType("Artifact"), hero.Effective.HasType("Legendary")),
                Is.EqualTo(((4, 2), "B", false, true, true, true)));
            game.Cast(0, Instant("Destroy target creature."), "G", On(hero));
            AnswerAll(game);
            Assert.That(eye.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void LeylineOfHopeAddsOnceForEachGain()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Leyline of Hope"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("You gain 1 life for each creature you control. You gain 3 life."), "G");
            Assert.That((game.Player(0).Life, Stats(bear)), Is.EqualTo((46, (2, 2))));
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            Assert.That((game.Player(0).Life, Stats(bear)), Is.EqualTo((48, (4, 4))));
        }

        [Test]
        public void PathbreakerIbexCountsAsZeroBelowZero()
        {
            var game = new TestGame().Main();
            var ibex = game.Put(0, Real("Pathbreaker Ibex"));
            game.Resolve(0, Instant("Target creature gets -6/-0 until end of turn."), "G", On(ibex));
            game.Attack((ibex, At(1)));
            AnswerAll(game);
            Assert.That((Stats(ibex), ibex.HasKeyword(Keyword.Trample)), Is.EqualTo(((-3, 3), true)));
        }

        [Test]
        public void HighPerfectMorcantCountsElvesThatCameWithHer()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Creature(1, 1, subtype: "Elf"), ZoneType.Graveyard);
            game.Put(0, Real("High Perfect Morcant"), ZoneType.Graveyard);
            var ox = game.Put(1, Creature(5, 5));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That(ox.GetCounters(CounterType.MinusOneMinusOne), Is.EqualTo(2));
        }

        [Test]
        public void ManaFlareIgnoresTheLimitsOfTheLand()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Mana Flare"));
            var land = game.Put(0, MockDecks.Card("Village", "", "Land", "{T}: Add {G}. Spend this mana only to cast a creature spell."));
            game.Submit(new TapForMana(0, land.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            var gift = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            game.Submit(new CastSpell(0, gift.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void SkyhuntersMeleeCountsPlayersAndNotCreatures()
        {
            var game = new TestGame().Main();
            var walker = game.Put(3, MockDecks.Card("Walker", "{3}", "Planeswalker — Test", "+1: You gain 1 life.", 0, 0, 5));
            var strike = game.Put(0, Real("Skyhunter Strike Force"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear)).ToList();
            game.Put(0, Named("Chief", 1, 1), isCommander: true);
            game.Attack((strike, At(1)), (bears[0], At(1)), (bears[1], At(2)), (bears[2], On(walker)));
            AnswerAll(game);
            Assert.That((Stats(strike), Stats(bears[2])), Is.EqualTo(((4, 4), (4, 4))));
        }

        [Test]
        public void ScurryMakesTwoTokensForEachOtherOpponent()
        {
            var game = new TestGame().Main();
            var scurry = game.Put(0, Real("Scurry of Squirrels"));
            game.Attack((scurry, At(1)));
            AnswerAll(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.Count(t => t.AttackTarget.PlayerId == 2), tokens.Count(t => t.AttackTarget.PlayerId == 1)), Is.EqualTo((4, 2, 0)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.Zero);
        }

        [Test]
        public void SoullessJailerStopsReturnsAndNoncreatureSpells()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Soulless Jailer"));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            var flash = game.Put(0, Sorcery("You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, flash.InstanceId, option: "Flashback"), "");
        }

        [Test]
        public void OrzhovAdvokistHoldsBackAWholePlayer()
        {
            var game = new TestGame(3).Main(2);
            var advokist = game.Put(0, Real("Orzhov Advokist"));
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That((Counters(bear), Counters(advokist)), Is.EqualTo((2, 2)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(advokist));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var late = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(late.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(late.InstanceId, At(2))));
        }

        [Test]
        public void SpellSwindleGivesTreasuresForWhatCannotBeCountered()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, MockDecks.Card("Ox", "{3}{G}", "Creature — Ox", "This spell can't be countered.", 4, 4), "GCCC");
            game.Resolve(0, Real("Spell Swindle"), "UUCCC", On(spell));
            game.ResolveStack();
            Assert.That((spell.Zone, game.Named(0, "Treasure").Count), Is.EqualTo((ZoneType.Battlefield, 4)));
        }

        [Test]
        public void WorldwalkerHelmAddsAMapInTheSameWay()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Worldwalker Helm"));
            game.Resolve(0, Sorcery("Create two tapped Treasure tokens."), "G");
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Map").Count, game.Named(0, "Map").All(c => c.IsTapped)), Is.EqualTo((2, 1, true)));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            Assert.That(game.Named(0, "Map").Count, Is.EqualTo(1));
        }

        [Test]
        public void EvolutionaryLeapPutsEverythingBack()
        {
            var game = new TestGame().Main();
            var leap = game.Put(0, Real("Evolutionary Leap"));
            game.Put(0, Bear);
            var library = game.Player(0).Library.Count;
            game.GiveMana(0, "G");
            game.Use(0, leap, "Reveal");
            AnswerAll(game);
            Assert.That((game.Player(0).Library.Count, game.Player(0).Exile.Count), Is.EqualTo((library, 0)));
        }

        [Test]
        public void BumisCombatIsOnlyForLandCreatures()
        {
            var game = new TestGame().Main();
            var bumi = game.Cast(0, Real("Bumi, Unleashed"), "RGCCC");
            var land = game.Put(0, Forest);
            AnswerAll(game);
            Assert.That((land.IsCreature, Counters(land)), Is.EqualTo((true, 4)));
            game.Main(0);
            var bear = game.Put(0, Bear);
            game.Attack((bumi, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.Resolve(0, Instant("Untap target creature."), "G", On(bumi));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, At(1))), "");
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(land.InstanceId, At(1))));
        }

        [Test]
        public void QuestForRenewalIgnoresWhatEntersTapped()
        {
            var game = new TestGame().Main();
            var quest = game.Put(0, Real("Quest for Renewal"));
            game.Resolve(0, Sorcery("Create two tapped 1/1 green Elf creature tokens."), "G");
            AnswerAll(game);
            Assert.That(quest.GetCounters("quest"), Is.Zero);
            Effects(game).AddCounters(quest.InstanceId, "quest", 4);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Named(0, "Elf").Any(c => c.IsTapped), Is.False);
        }

        [Test]
        public void LuminarchAscensionLooksAtTheWholeTurn()
        {
            foreach (var isEarly in new[] { false, true })
            {
                var game = new TestGame().Main(1);
                if (isEarly) Effects(game).ChangeLife(0, -1);
                var ascension = game.Put(0, Real("Luminarch Ascension"));
                Effects(game).AddCounters(ascension.InstanceId, "quest", 3);
                game.AdvanceTo(TurnStep.EndStep, 1);
                Assert.That(game.State.Stack.Count, Is.EqualTo(isEarly ? 0 : 1));
                AnswerAll(game);
                Assert.That(ascension.GetCounters("quest"), Is.EqualTo(isEarly ? 3 : 4));
                if (isEarly) continue;
                HandOver(game, 0);
                game.GiveMana(0, "WC");
                game.Use(0, ascension, "Angel");
                game.ResolveStack();
                Assert.That(game.Named(0, "Angel").Count, Is.EqualTo(1));
            }
        }

        [Test]
        public void HopeOfGhirapurHoldsUntilYourNextTurn()
        {
            var game = new TestGame(2).Main();
            var hope = game.Put(0, Real("Hope of Ghirapur"));
            game.Attack((hope, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Use(0, hope, "Until your next turn", At(1));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var (gift, elf) = (game.Put(1, Sorcery("You gain 1 life."), ZoneType.Hand), game.Put(1, Named("Elf", 1, 1), ZoneType.Hand));
            game.GiveMana(1, "GG");
            game.AssertRejected(new CastSpell(1, gift.InstanceId), "");
            game.Submit(new CastSpell(1, elf.InstanceId));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var late = game.Put(1, Instant("You gain 1 life."), ZoneType.Hand);
            HandOver(game, 1);
            game.GiveMana(1, "G");
            game.Submit(new CastSpell(1, late.InstanceId));
        }

        [Test]
        public void GodoUntapsAndFightsAgainWithoutAMainPhase()
        {
            var game = new TestGame().Main();
            var godo = game.Put(0, Real("Godo, Bandit Warlord"));
            var samurai = game.Put(0, Creature(1, 1, subtype: "Samurai"));
            game.Attack((godo, At(1)), (samurai, At(1)));
            AnswerAll(game);
            Assert.That((godo.IsTapped, samurai.IsTapped), Is.EqualTo((false, false)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            while (game.State.Step == TurnStep.EndOfCombat) game.Pass();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
            game.Attack((godo, At(1)));
            Assert.That(game.State.Stack.Count, Is.Zero, "Only the first attack of a turn.");
        }

        [Test]
        public void CourtOfVantressAsAnAuraIsLost()
        {
            var game = new TestGame().Main(3);
            var court = game.Put(0, Real("Court of Vantress"));
            var bear = game.Put(1, Bear);
            var aura = game.Cast(3, Aura("Enchant creature\nEnchanted creature gets +1/+1."), "G", On(bear));
            game.ResolveStack();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That(court.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void BishopOfWingsSeesAngelsThatDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bishop of Wings"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature(4, 4, subtype: "Angel"));
            game.Cast(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(2));
        }

        [Test]
        public void ChandrasFireExilesOnlyWhatItHurt()
        {
            foreach (var isPrevented in new[] { false, true })
            {
                var game = new TestGame().Main();
                var chandra = game.Put(0, Real("Chandra, Awakened Inferno"));
                var ox = game.Put(1, Creature(2, 6));
                if (isPrevented) game.Resolve(0, Instant("Prevent all damage that would be dealt this turn."), "G");
                var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == chandra.InstanceId).Select(a => a.AbilityIndex).Max();
                game.Submit(new ActivateAbility(0, chandra.InstanceId, ability, new[] { On(ox) }, x: 2));
                game.ResolveStack();
                game.Resolve(0, Instant("Destroy target creature."), "G", On(ox));
                Assert.That(ox.Zone, Is.EqualTo(isPrevented ? ZoneType.Graveyard : ZoneType.Exile));
            }
        }

        [Test]
        public void ChandrasEmblemBelongsToTheOpponent()
        {
            var game = new TestGame().Main();
            var chandra = game.Put(0, Real("Chandra, Awakened Inferno"));
            game.Use(0, chandra, "emblem");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 40, 39, 40, 40 }));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 40, 39, 39, 39 }));
        }

        [Test]
        public void ArchpriestGivesItsAbilitiesOnlyToOthers()
        {
            foreach (var isItself in new[] { false, true })
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Bear);
                var priest = game.Cast(0, Real("Archpriest of Shadows"), "BBCCC");
                while (priest.Zone != ZoneType.Battlefield) game.Pass();
                var target = isItself ? priest : bear;
                game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == target.InstanceId));
                AnswerAll(game);
                Assert.That((Counters(target), target.HasKeyword(Keyword.Deathtouch), target.Effective.Triggers.Count(), priest.HasKeyword(Keyword.Deathtouch)),
                    Is.EqualTo((1, true, isItself ? priest.Effective.Triggers.Count() : 1, true)));
            }
        }

        [Test]
        public void AthreosReturnsWhatHadACoin()
        {
            var game = new TestGame().Main();
            var athreos = game.Put(0, Real("Athreos, Shroud-Veiled"));
            var (bear, plain, gone) = (game.Put(1, Bear), game.Put(1, Named("Elk", 3, 3)), game.Put(1, Named("Ox", 3, 3)));
            Effects(game).AddCounters(bear.InstanceId, "coin", 1);
            Effects(game).AddCounters(gone.InstanceId, "coin", 1);
            game.Cast(0, Instant("Exile target creature."), "G", On(gone));
            AnswerAll(game);
            Assert.That((gone.Zone, gone.ControllerId, gone.GetCounters("coin")), Is.EqualTo((ZoneType.Battlefield, 0, 0)));
            game.Resolve(0, Sorcery("Exile all enchantments and all creatures."), "G");
            AnswerAll(game);
            Assert.That((bear.Zone, bear.ControllerId, plain.Zone), Is.EqualTo((athreos.Zone == ZoneType.Exile ? ZoneType.Battlefield : bear.Zone, 0, ZoneType.Exile)));
        }

        [Test]
        public void SunwingDoesNotTapWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var (wing, theirs) = (game.Put(0, Real("Kinjalli's Sunwing"), ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Each player returns each creature card from their graveyard to the battlefield."), "G");
            var late = game.Put(1, Bear, ZoneType.Graveyard);
            Assert.That((wing.Zone, theirs.Zone, theirs.IsTapped), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, false)));
            game.Resolve(0, Sorcery("Each player returns each creature card from their graveyard to the battlefield."), "G");
            Assert.That(late.IsTapped, Is.True);
        }

        [Test]
        public void MeathookMassacreGivesEachCreatureOneReturn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Meathook Massacre II"));
            var (own, theirs) = (game.Put(0, Bear), game.Put(1, Named("Elk", 3, 3)));
            game.Cast(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            var paid = game.Player(1).Life == 37;
            Assert.That((own.Zone, own.GetCounters("finality"), theirs.Zone), Is.EqualTo((ZoneType.Battlefield, 1, paid ? ZoneType.Graveyard : ZoneType.Battlefield)));
            game.Cast(0, Instant("Destroy target creature."), "G", On(own));
            AnswerAll(game);
            Assert.That(own.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void CommitMovesASpellThatCannotBeCountered()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, MockDecks.Card("Ox", "{3}{G}", "Creature — Ox", "This spell can't be countered.", 4, 4), "GCCC");
            game.Resolve(0, Two("Commit"), "UCCC", On(spell));
            Assert.That((spell.Zone, game.Player(0).Library.ToList().IndexOf(spell)), Is.EqualTo((ZoneType.Library, 1)).Or.EqualTo((ZoneType.Library, game.Player(0).Library.Count - 2)));
        }

        [Test]
        public void SelectiveObliterationTakesAllThatIsMulticolored()
        {
            var game = new TestGame().Main();
            var gold = game.Put(0, MockDecks.Card("Gold", "{G}{W}", "Creature — Elf", "", 1, 1));
            var (rock, land, own, theirs) = (game.Put(0, Artifact("Rock")), game.Put(0, Forest), game.Put(0, Bear), game.Put(1, MockDecks.Card("Bat", "{B}", "Creature — Bat", "", 1, 1)));
            game.Cast(0, Real("Selective Obliteration"), "CCCCC");
            game.ResolveStack();
            foreach (var color in new[] { "Green", "White", "Green", "Green" }) game.Choose(game.Options.FindIndex(o => o.ToLowerInvariant().Contains(color.ToLowerInvariant())));
            game.ResolveStack();
            Assert.That((gold.Zone, rock.Zone, land.Zone, own.Zone, theirs.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void RuleOfLawCountsItself()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Rule of Law"), "WCC");
            game.ResolveStack();
            var elf = game.Put(0, Named("Elf", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, elf.InstanceId), "");
            var flash = game.Put(1, Instant("You gain 1 life."), ZoneType.Hand);
            HandOver(game, 1);
            game.GiveMana(1, "G");
            game.Submit(new CastSpell(1, flash.InstanceId));
        }

        [Test]
        public void CutYourLossesMillsHalfOfWhatIsLeft()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var library = game.Player(1).Library.Count;
            var cut = game.Put(0, Real("Cut Your Losses"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCC");
            game.Submit(new CastSpell(0, cut.InstanceId, option: "Casualty", targets: new[] { At(1) }));
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.Value == 1 && o.CardId == null)));
            }
            var left = library - library / 2;
            Assert.That((bear.Zone, game.Player(1).Library.Count), Is.EqualTo((ZoneType.Graveyard, left - left / 2)));
        }

        [Test]
        public void ALightningRagerIsNoElementalByName()
        {
            var game = new TestGame().Main();
            var rite = game.Put(0, Real("Rite of the Raging Storm"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            AnswerAll(game);
            var rager = game.Named(1, "Lightning Rager").Single();
            Assert.That((rager.Effective.HasType("Elemental"), Stats(rager)), Is.EqualTo((true, (5, 1))));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(rager.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(rager.InstanceId, At(2))));
            game.AdvanceTo(TurnStep.EndStep, 1);
            AnswerAll(game);
            Assert.That((rager.Zone == ZoneType.Battlefield, rite.Zone), Is.EqualTo((false, ZoneType.Battlefield)));
        }

        [Test]
        public void LionUmbraNeedsACreatureThatIsModifiedAlready()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var umbra = game.Put(0, Real("Lion Umbra"), ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.AssertRejected(new CastSpell(0, umbra.InstanceId, targets: new[] { On(bear) }), "");
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Submit(new CastSpell(0, umbra.InstanceId, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That((umbra.Zone, Stats(bear)), Is.EqualTo((ZoneType.Battlefield, (6, 6))));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, -1);
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That(umbra.Zone, Is.EqualTo(ZoneType.Battlefield), "It is an Aura that you control, so the creature is modified.");
        }

        [Test]
        public void DoublingCubeCopiesNoLimits()
        {
            var game = new TestGame().Main();
            var cube = game.Put(0, Real("Doubling Cube"));
            game.GiveMana(0, "CCCCWWB");
            game.Use(0, cube, "Double");
            game.ResolveStack();
            var pool = game.Player(0).ManaPool;
            Assert.That((pool[ManaType.C], pool[ManaType.W], pool[ManaType.B], pool[ManaType.G]), Is.EqualTo((2, 4, 2, 0)));
        }

        [Test]
        public void BerserkDestroysWhatIsNoCreatureAnyMore()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 8; i++) game.Put(0, Forest, ZoneType.Graveyard);
            var triad = game.Put(0, Real("The Warring Triad"));
            game.Resolve(0, Real("Berserk"), "G", On(triad));
            Assert.That(Stats(triad), Is.EqualTo((10, 5)));
            game.Attack((triad, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Effects(game).MoveCards(game.Player(0).Graveyard.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Assert.That((triad.IsCreature, game.Player(1).Life), Is.EqualTo((false, 30)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(triad.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void NestOfScarabsCountsAllCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nest of Scarabs"));
            var bear = game.Put(1, Bear);
            game.Cast(0, Sorcery("Put five -1/-1 counters on target creature."), "G", On(bear));
            AnswerAll(game);
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(5));
            var (wither, ox) = (game.Put(0, Creature(3, 3, "Wither")), game.Put(1, Creature(0, 7)));
            game.Fight(wither, At(1), ox);
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(8));
        }

        [Test]
        public void MobRuleAlsoUntapsYourOwnCreatures()
        {
            var game = new TestGame().Main();
            var (own, theirs, small) = (game.Put(0, Creature(5, 5)), game.Put(1, Creature(4, 4)), game.Put(1, Bear));
            own.IsTapped = theirs.IsTapped = true;
            own.SummoningSickness = true;
            var mob = game.Put(0, Real("Mob Rule"), ZoneType.Hand);
            game.GiveMana(0, "RRCCCC");
            game.Submit(new CastSpell(0, mob.InstanceId, modes: new[] { 0 }));
            game.ResolveStack();
            Assert.That((own.IsTapped, own.HasKeyword(Keyword.Haste), theirs.IsTapped, theirs.ControllerId, small.ControllerId), Is.EqualTo((false, true, false, 0, 1)));
            game.Main(1);
            Assert.That(theirs.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void RikkuCannotHelpWhatIsBlockedAlready()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rikku, Resourceful Guardian"));
            var (bear, wall) = (game.Put(0, Bear), game.Put(1, Creature(0, 6)));
            game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(bear));
            AnswerAll(game);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<DeclareBlockers>().Any(b => b.Blocks.Any(x => x.BlockerId == wall.InstanceId)), Is.False);
            game.Main(0);
            game.Fight(bear, At(1), wall);
            game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(bear));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, wall.DamageMarked), Is.EqualTo((37, 4)));
        }

        [Test]
        public void YedorasForestHasNothingElse()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Yedora, Grave Gardener"));
            game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life."));
            var bear = game.Put(0, MockDecks.Card("Bear", "{G}", "Creature — Bear", "When Bear enters, you gain 3 life.", 2, 2));
            game.Cast(0, Instant("Destroy target creature."), "G", On(bear));
            AnswerAll(game);
            Assert.That((bear.Zone, bear.IsCreature, bear.Effective.HasType("Forest"), bear.Effective.HasType("Land"), bear.Effective.Colors.Count, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, false, true, true, 0, 40)));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == bear.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(1));
        }

        [Test]
        public void ZadaCopiesForEachOtherCreatureThatFits()
        {
            var game = new TestGame().Main();
            var zada = game.Put(0, Real("Zada, Hedron Grinder"));
            var (bear, elk) = (game.Put(0, Bear), game.Put(0, Creature(3, 3, "Shroud")));
            game.Put(0, Enchantment("Whenever you cast an instant or sorcery spell, you gain 1 life."));
            game.Cast(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(zada));
            AnswerAll(game);
            Assert.That((Stats(zada), Stats(bear), Stats(elk), game.Player(0).Life), Is.EqualTo(((4, 4), (3, 3), (3, 3), 41)));
            game.Cast(0, Instant("Target creature gets +1/+1 until end of turn. Target creature gets +1/+1 until end of turn."), "G", On(zada), On(bear));
            AnswerAll(game);
            Assert.That((Stats(zada), Stats(bear)), Is.EqualTo(((5, 5), (4, 4))));
        }

        [Test]
        public void OutOfTheTombsReplacesEveryDrawOnItsOwn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Out of the Tombs"));
            var bears = Enumerable.Range(0, 2).Select(_ => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Cast(0, Sorcery("Draw two cards."), "G");
            AnswerAll(game);
            Assert.That((bears.All(b => b.Zone == ZoneType.Battlefield), game.Player(0).HasLost), Is.EqualTo((true, false)));
            game.Cast(0, Sorcery("Draw a card."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void KaaliaBringsNothingAgainstAPlaneswalker()
        {
            foreach (var atPlayer in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Whenever an Angel you control attacks, you gain 1 life."));
                var walker = game.Put(1, MockDecks.Card("Walker", "{3}", "Planeswalker — Test", "+1: You gain 1 life.", 0, 0, 5));
                var kaalia = game.Put(0, Real("Kaalia of the Vast"));
                EmptyHand(game, 0);
                var angel = game.Put(0, Creature(4, 4, "Defender", "Angel"), ZoneType.Hand);
                game.Attack((kaalia, atPlayer ? At(1) : On(walker)));
                AnswerAll(game);
                Assert.That((angel.Zone, angel.IsTapped, game.Player(0).Life), Is.EqualTo((atPlayer ? ZoneType.Battlefield : ZoneType.Hand, atPlayer, 40)));
                if (atPlayer) Assert.That(angel.AttackTarget.PlayerId, Is.EqualTo((int?)1));
            }
        }

        [Test]
        public void WinterOrbDoesNothingWhenItIsTapped()
        {
            foreach (var isTapped in new[] { false, true })
            {
                var game = new TestGame().Main(3);
                var orb = game.Put(1, Real("Winter Orb"));
                orb.IsTapped = isTapped;
                var lands = Enumerable.Range(0, 3).Select(_ => game.Put(0, Forest)).ToList();
                foreach (var land in lands) land.IsTapped = true;
                var start = lands.Count(l => l.IsTapped);
                while (!(game.State.ActivePlayerId == 0 && game.State.Step == TurnStep.Upkeep))
                {
                    if (game.State.PendingChoice != null) game.Choose(0);
                    else if (game.State.Decision == DecisionType.Priority) game.Pass();
                    else game.AdvanceTo(TurnStep.EndStep);
                }
                Assert.That((start, lands.Count(l => !l.IsTapped)), Is.EqualTo((3, isTapped ? 3 : 1)));
            }
        }

        [Test]
        public void NicolBolasUsesOneAbilityATurnAsHimself()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Other", "{3}", "Planeswalker — Test", "+2: Put a charge counter on Other.", 0, 0, 5));
            var bolas = game.Put(0, Real("Nicol Bolas, Dragon-God"));
            game.Use(0, bolas, "charge counter");
            game.ResolveStack();
            Assert.That((bolas.Loyalty, bolas.GetCounters("charge")), Is.EqualTo((6, 1)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == bolas.InstanceId), Is.False);
        }

        [Test]
        public void OmnathCountsItselfAndMayGrow()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(1, 1, subtype: "Elemental"));
            var life = Enumerable.Range(0, 4).Sum(i => game.Player(i).Life);
            var omnath = game.Cast(0, Real("Omnath, Locus of the Roil"), "GURC");
            game.ResolveStack();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == null));
            AnswerAll(game);
            Assert.That(life - Enumerable.Range(0, 4).Sum(i => game.Player(i).Life), Is.EqualTo(2));
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == omnath.InstanceId));
            AnswerAll(game);
            Assert.That(Counters(omnath), Is.EqualTo(1));
        }

        [Test]
        public void ErtaiCountersADelayedAbilityForGood()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("At the beginning of the next end step, you gain 5 life."), "G");
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            HandOver(game, 1);
            var hand = game.Player(0).Hand.Count;
            game.Cast(1, Real("Ertai Resurrected"), "UBCC");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((40, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void ZirdaLeavesOneManaToPay()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Zirda, the Dawnwaker"));
            var (cheap, dear) = (game.Put(0, MockDecks.Card("Lamp", "{1}", "Artifact", "{2}: You gain 1 life.")), game.Put(0, MockDecks.Card("Forge", "{1}", "Artifact", "{4}: You gain 1 life.")));
            game.GiveMana(0, "C");
            game.Use(0, cheap, "gain");
            game.GiveMana(0, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == dear.InstanceId), Is.False);
            game.GiveMana(0, "C");
            game.Use(0, dear, "gain");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((42, 0)));
        }

        // ---------------------------------------------------------------- "Another" target, and what returns later

        [Test]
        public void AnotherIsOtherThanTheCardItselfWhenTheFirstTargetIsSomethingElse()
        {
            var game = new TestGame().Main();
            var stiltzkin = game.Put(0, Real("Stiltzkin, Moogle Merchant"));
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "CC");
            var hand = game.Player(0).Hand.Count;
            var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == stiltzkin.InstanceId);
            game.AssertRejected(new ActivateAbility(0, stiltzkin.InstanceId, ability.AbilityIndex, new[] { At(1), On(stiltzkin) }), "");
            game.Submit(new ActivateAbility(0, stiltzkin.InstanceId, ability.AbilityIndex, new[] { At(1), On(bear) }));
            game.ResolveStack();
            Assert.That((bear.ControllerId, game.Player(0).Hand.Count - hand), Is.EqualTo((1, 1)));
        }

        [Test]
        public void AmyRoseHelpsAnotherAttackerAndNotHerself()
        {
            var game = new TestGame().Main();
            var amy = game.Put(0, Real("Amy Rose"));
            var bear = game.Put(0, Bear);
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {1}"));
            game.Attack((amy, At(1)), (bear, At(1)));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == sword.InstanceId));
            Assert.That(game.State.PendingChoice.Options.Any(o => o.CardId == amy.InstanceId), Is.False);
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == bear.InstanceId));
            AnswerAll(game);
            Assert.That((sword.AttachedToId.Value, amy.Power, bear.Power), Is.EqualTo((amy.InstanceId, 5, 7)));
        }

        [Test]
        public void GraveBetrayalReturnsABlackZombieAtTheEndOfTheTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Grave Betrayal"));
            game.Put(0, Enchantment("Whenever a Zombie you control enters, you gain 1 life."));
            var bear = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((bear.Zone, bear.ControllerId, Counters(bear), game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 0, 1, 41)));
            Assert.That((bear.Effective.HasType("Zombie"), bear.Effective.HasType("Bear"), bear.Effective.Colors.Count), Is.EqualTo((true, true, 2)));
        }

        [Test]
        public void CloudPicksUpAnEquipment()
        {
            var game = new TestGame().Main();
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {1}"));
            var cloud = game.Cast(0, Real("Cloud, Ex-SOLDIER"), "RGWCC");
            game.ResolveStack();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == sword.InstanceId));
            AnswerAll(game);
            Assert.That((sword.AttachedToId.Value, cloud.Power), Is.EqualTo((cloud.InstanceId, 6)));
        }

        [Test]
        public void ANewAssassinGetsTheEquipmentThatReturns()
        {
            var game = new TestGame().Main();
            var connor = game.Put(0, Creature(3, 3, "Whenever ~ deals combat damage to a player, create a 1/1 black Assassin creature token with menace. " +
                "When you do, return target Equipment card from your graveyard to the battlefield, then attach it to that token."));
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {1}"), ZoneType.Graveyard);
            game.Attack((connor, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            var assassin = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((sword.Zone, sword.AttachedToId ?? 0, assassin.Power), Is.EqualTo((ZoneType.Battlefield, assassin.InstanceId, 3)));
        }

        [Test]
        public void SanctuaryWardenTakesACounterFromWhatHasOne()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var warden = game.Cast(0, Real("Sanctuary Warden"), "WWCCCC");
            game.ResolveStack();
            var hand = game.Player(0).Hand.Count;
            game.Choose(0);
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.State.PendingChoice.Options.Any(o => o.CardId == bear.InstanceId), Is.False);
                game.Choose(0);
            }
            Assert.That((warden.GetCounters("shield"), game.Player(0).Hand.Count - hand, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((1, 1, 1)));
        }
    }
}

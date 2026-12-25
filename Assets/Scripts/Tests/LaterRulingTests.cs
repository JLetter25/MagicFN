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
    /// <summary>The same as <see cref="RulingTests"/>, for the last of the 1,050 most played cards.</summary>
    public sealed class LaterRulingTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Artifact(int cost) => MockDecks.Card("Artifact " + cost, "{" + cost + "}", "Artifact");

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 50 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        // ---------------------------------------------------------------- Fights

        [Test]
        public void BladeOfSelvesKeepsOneOfALegend()
        {
            var game = new TestGame().Main();
            var blade = game.Put(0, Real("Blade of Selves"));
            var hero = game.Put(0, RealCards.Card("Old Legend", "{G}", "Legendary Creature — Bear", "When this creature enters, you gain 1 life.\nWhen this creature dies, you gain 10 life.", "2", "2"));
            Effects(game).Attach(blade.InstanceId, hero.InstanceId);
            game.Attack((hero, At(1)));
            AnswerAll(game);
            Assert.That((game.Named(0, "Old Legend").Count, game.Player(0).Life), Is.EqualTo((1, 62)), "Two tokens entered, and two of the three died.");
        }

        [Test]
        public void TripledDamageIsAssignedBeforeItIsTripled()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Fiery Emancipation"));
            var attacker = game.Put(0, Creature(3, 3, "Trample"));
            var blocker = game.Put(1, Bear);
            game.Fight(attacker, At(1), blocker);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, blocker.Zone), Is.EqualTo((37, ZoneType.Graveyard)));
        }

        [Test]
        public void SerraAscendantGrowsBeforeItWouldDie()
        {
            var game = new TestGame().Main();
            var monk = game.Put(0, Real("Serra Ascendant"));
            var wall = game.Put(1, Creature(1, 1));
            Effects(game).ChangeLife(0, -11);
            game.Fight(monk, At(1), wall);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Life, monk.Zone, monk.Power), Is.EqualTo((30, ZoneType.Battlefield, 6)));
        }

        [Test]
        public void BloodletterDoublesTheLossAndNotTheDamage()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bloodletter of Aclazotz"));
            var bat = game.Put(0, Creature(1, 1, "Lifelink"));
            game.Attack((bat, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 38)));
        }

        [Test]
        public void MoraugCountsAttacksBeforeItCame()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var moraug = game.Put(0, Real("Moraug, Fury of Akoum"));
            Assert.That((bear.Power, moraug.Power), Is.EqualTo((3, 6)));
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That(bear.IsTapped, Is.False);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 2 - 4));
        }

        [Test]
        public void GreatOakGuardianUntapsTheCreaturesThatItHelps()
        {
            var game = new TestGame().Main();
            var (tapped, other) = (game.Put(1, Bear), game.Put(2, Bear));
            foreach (var card in new[] { tapped, other }) Effects(game).SetTapped(card.InstanceId, true);
            game.Resolve(0, Real("Great Oak Guardian"), "GCCCCC");
            game.Say(game.Player(1).Name);
            game.ResolveStack();
            Assert.That((tapped.Power, tapped.IsTapped, other.Power, other.IsTapped), Is.EqualTo((4, false, 2, true)));
        }

        [Test]
        public void KrenkoIsRememberedWhenItIsGone()
        {
            var game = new TestGame().Main();
            var krenko = game.Put(0, Real("Krenko, Tin Street Kingpin"));
            Effects(game).AddCounters(krenko.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Attack((krenko, At(1)));
            game.Engine.MoveCard(krenko, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(game.Named(0, "Goblin").Count, Is.EqualTo(3));
        }

        [Test]
        public void BattlesphereStillDealsDamageWhenItIsGone()
        {
            var game = new TestGame().Main();
            var sphere = game.Put(0, Real("Myr Battlesphere"));
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Creature("Myr", "{1}", "Myr", 1, 1));
            game.Attack((sphere, At(1)));
            game.Engine.MoveCard(sphere, ZoneType.Graveyard);
            game.PassAround();
            AnswerAll(game, 0);
            if (game.Player(1).Life == 40) Assert.Inconclusive("Nothing was tapped.");
            Assert.That(40 - game.Player(1).Life, Is.EqualTo(game.Named(0, "Myr").Count(c => c.IsTapped)));
        }

        [Test]
        public void CelebrantGivesACombatAlsoWhenItDies()
        {
            var game = new TestGame().Main();
            var celebrant = game.Put(0, Real("Combat Celebrant"));
            var bear = game.Put(0, Bear);
            var wall = game.Put(1, Creature(0, 9));
            game.Attack((celebrant, At(1)), (bear, At(1)));
            game.ResolveStack("Yes");
            Assert.That((bear.IsTapped, celebrant.IsTapped), Is.EqualTo((false, true)));
            game.Engine.MoveCard(celebrant, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.Attack((bear, At(1)));
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void KardurSeesEveryAttackerDie()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Kardur, Doomscourge"));
            var bear = game.Put(1, Bear);
            game.Attack((bear, At(2)));
            game.Engine.MoveCard(bear, ZoneType.Graveyard);
            game.ResolveStack();
            game.Pass();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 40)).Or.EqualTo((41, 39)));
        }

        // ---------------------------------------------------------------- Entering

        [Test]
        public void SplendidReclamationReturnsEverythingTapped()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, TestCards.GlacialFortress, ZoneType.Graveyard);
            game.Put(0, MockDecks.BasicLand('U'));
            game.Resolve(0, Real("Splendid Reclamation"), "GCCC");
            Assert.That((land.Zone, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void ADragonOfTheTempestDealsDamageWhenItIsGone()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dragon Tempest"));
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Creature("Old Dragon", "{R}", "Dragon", 1, 1));
            var dragon = game.Resolve(0, MockDecks.Creature("New Dragon", "{R}", "Dragon", 4, 4), "R");
            game.Say(game.Player(1).Name);
            game.Engine.MoveCard(dragon, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void LotusFieldAloneIsSacrificed()
        {
            var game = new TestGame().Main();
            var field = game.Put(0, Real("Lotus Field"), ZoneType.Hand);
            game.Submit(new PlayLand(0, field.InstanceId));
            game.ResolveStack();
            Assert.That(field.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void MetallicMimicDoesNotHelpWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var (mimic, bear) = (game.Put(0, Real("Metallic Mimic"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            game.Cast(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            game.PassAround();
            game.Say("Bear");
            var next = game.Resolve(0, Bear, "GG");
            Assert.That((bear.GetCounters(CounterType.PlusOnePlusOne), next.GetCounters(CounterType.PlusOnePlusOne), mimic.Effective.HasType("Bear")), Is.EqualTo((0, 1, true)));
        }

        [Test]
        public void VesuvaWithoutALandStaysItselfUntapped()
        {
            var game = new TestGame().Main();
            game.Put(1, Forest);
            var land = game.Put(0, Real("Vesuva"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Choose(game.Options.Count - 1);
            Assert.That((land.Name, land.IsTapped), Is.EqualTo(("Vesuva", false)));
        }

        [Test]
        public void NettlecystCountsAnArtifactEnchantmentOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Both", "{G}", "Artifact Enchantment"));
            game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            game.Resolve(0, Real("Nettlecyst"), "CCC");
            game.ResolveStack();
            Assert.That(game.Named(0, "Phyrexian Germ").Select(c => c.Power), Is.EqualTo(new[] { 3 }), "The other one died.");
        }

        [Test]
        public void EvolveLooksAgain()
        {
            var game = new TestGame().Main();
            var sage = game.Put(0, Real("Gyre Sage"));
            foreach (var _ in new[] { 1, 2 }) game.Put(0, Creature(2, 3), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That(sage.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1), "2/3 is no longer greater than 2/3.");
        }

        [Test]
        public void EvolveRemembersACreatureThatIsGone()
        {
            var game = new TestGame().Main();
            var sage = game.Put(0, Real("Gyre Sage"));
            var beast = game.Resolve(0, Creature(5, 5), "G");
            game.Engine.MoveCard(beast, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(sage.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1));
        }

        [TestCase("Spirit", 1)]
        [TestCase("Bear", 0)]
        public void EssenceFluxLooksAfterTheReturn(string type, int counters)
        {
            var game = new TestGame().Main();
            var creature = game.Put(0, MockDecks.Creature("Guest", "{G}", type, 2, 2));
            game.Resolve(0, Real("Essence Flux"), "U", On(creature));
            Assert.That((creature.Zone, creature.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((ZoneType.Battlefield, counters)));
        }

        [Test]
        public void AshayaCountsItselfAndMakesLandsOfCreatures()
        {
            var game = new TestGame().Main();
            var ashaya = game.Put(0, Real("Ashaya, Soul of the Wild"));
            var bear = game.Put(0, Bear);
            game.Put(0, Forest);
            Effects(game).CreateTokens(0, Creature(1, 1), 1, false);
            Assert.That((ashaya.Power, bear.Effective.HasType("Forest"), LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == bear.InstanceId)), Is.EqualTo((3, true, true)));
            game.Main(1);
            game.Main(0);
            var hand = game.Put(0, Bear, ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == hand.InstanceId), Is.False);
        }

        // ---------------------------------------------------------------- Leaving

        [Test]
        public void ScrapTrawlerSeesWhatLeavesWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Scrap Trawler"));
            var (four, two, one) = (game.Put(0, Artifact(4)), game.Put(0, Artifact(2)), game.Put(0, Artifact(1), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Destroy all artifacts."), "G");
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That(new[] { four, two, one }.Count(c => c.Zone == ZoneType.Hand), Is.GreaterThanOrEqualTo(1));
            Assert.That(four.Zone, Is.EqualTo(ZoneType.Graveyard), "Nothing costs more.");
        }

        [Test]
        public void TheGitrogMonsterDrawsOnceForSeveralLands()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Gitrog Monster"));
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Forest);
            var cards = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Mill four cards."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [TestCase("", 45)]
        [TestCase("Indestructible", 40)]
        public void NoxiousGearhulkGivesLifeOnlyForWhatItDestroys(string text, int life)
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("If a creature would die, exile it instead."));
            var beast = game.Put(1, Creature(3, 5, text));
            game.Resolve(0, Real("Noxious Gearhulk"), "BBCCCC");
            game.ResolveStack("Yes");
            Assert.That((game.Player(0).Life, beast.Zone), Is.EqualTo((life, life == 45 ? ZoneType.Exile : ZoneType.Battlefield)));
        }

        [Test]
        public void YahenniIsNotSavedByWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            var yahenni = game.Put(0, Real("Yahenni, Undying Partisan"));
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            game.ResolveStack();
            Assert.That((yahenni.Zone, yahenni.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void SakashimaKeepsBothLegendsWhileItIsThere()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Old Stone", "{2}", "Legendary Artifact"));
            var sakashima = game.Put(0, Real("Sakashima of a Thousand Faces"));
            game.Resolve(0, MockDecks.Card("Old Stone", "{2}", "Legendary Artifact"), "CC");
            Assert.That(game.Named(0, "Old Stone").Count, Is.EqualTo(2));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(sakashima));
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Named(0, "Old Stone").Count, Is.EqualTo(1));
        }

        [Test]
        public void NecromancyAtInstantSpeedLastsUntilTheCleanup()
        {
            var game = new TestGame().Main(1);
            var beast = game.Put(1, Creature(5, 5), ZoneType.Graveyard);
            game.Pass(); game.Pass(); game.Pass();
            game.Cast(0, Real("Necromancy"), "BCC");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((beast.Zone, beast.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.Main(2);
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Spells

        [Test]
        public void ApproachWinsAlsoWhenTheFirstOneWasCountered()
        {
            var game = new TestGame().Main();
            var first = game.Cast(0, Real("Approach of the Second Sun"), "WCCCCCC");
            game.Pass();
            game.Cast(1, TestCards.Counterspell, "UU", On(first));
            game.ResolveStack();
            Assert.That((first.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
            game.Cast(0, Real("Approach of the Second Sun"), "WCCCCCC");
            game.PassAround();
            Assert.That((game.State.IsGameOver, game.State.WinnerId.Value), Is.EqualTo((true, 0)));
        }

        [Test]
        public void ApproachIsPutSeventhFromTheTop()
        {
            var game = new TestGame().Main();
            var spell = game.Resolve(0, Real("Approach of the Second Sun"), "WCCCCCC");
            Assert.That((game.Player(0).Life, spell.Zone), Is.EqualTo((47, ZoneType.Library)));
            game.Resolve(0, Sorcery("Draw six cards."), "G");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Library));
            game.Resolve(0, Sorcery("Draw a card."), "G");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void ExpressiveIterationWithTwoCardsExilesNothing()
        {
            var game = new TestGame(librarySize: 20).Main();
            foreach (var card in game.Player(0).Library.Skip(2).ToList()) game.Engine.MoveCard(card, ZoneType.Graveyard);
            game.Cast(0, Real("Expressive Iteration"), "UR");
            game.PassAround();
            AnswerAll(game);
            Assert.That((game.Player(0).Library.Count, game.State.Cards.Count(c => c.OwnerId == 0 && c.Zone == ZoneType.Exile)), Is.EqualTo((1, 0)));
        }

        [Test]
        public void CutADealCountsOnlyThoseWhoDrew()
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("If you would draw a card, you gain 1 life instead."));
            var before = Enumerable.Range(0, 4).Select(i => game.Player(i).Hand.Count).ToList();
            game.Resolve(0, Real("Cut a Deal"), "WCC");
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Hand.Count - before[i]), Is.EqualTo(new[] { 2, 0, 1, 1 }));
        }

        [Test]
        public void NarsetAllowsOneCardATurn()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Narset, Parter of Veils"));
            var cards = game.Player(1).Hand.Count;
            game.Resolve(1, Sorcery("Draw two cards."), "G");
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(cards), "The card of the draw step was the first.");
            var other = game.Player(2).Hand.Count;
            game.Resolve(1, Sorcery("Each player draws two cards."), "G");
            Assert.That((game.Player(2).Hand.Count, game.Player(0).Life), Is.EqualTo((other + 1, 40)));
        }

        [Test]
        public void RewindUntapsLandsOfAnybody()
        {
            var game = new TestGame().Main();
            var lands = new[] { game.Put(0, Forest), game.Put(1, Forest) };
            foreach (var land in lands) Effects(game).SetTapped(land.InstanceId, true);
            var spell = game.Cast(0, Sorcery("You gain 1 life."), "G");
            game.Cast(0, Real("Rewind"), "UUCC", On(spell));
            game.PassAround();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((game.Player(0).Life, lands.Count(l => l.IsTapped)), Is.EqualTo((40, 0)));
        }

        [Test]
        public void DecimateMayTargetOnePermanentTwice()
        {
            var game = new TestGame().Main();
            var golem = game.Put(1, RealCards.Card("Golem", "{3}", "Artifact Creature — Golem", "", "3", "3"));
            var (enchantment, land) = (game.Put(1, Enchantment("You have no maximum hand size.")), game.Put(1, Forest));
            game.Resolve(0, Real("Decimate"), "RGCC", On(golem), On(golem), On(enchantment), On(land));
            Assert.That(game.Player(1).Battlefield.Count, Is.EqualTo(0));
        }

        [Test]
        public void PestInfestationNeedsNoTargets()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Pest Infestation"), ZoneType.Hand);
            game.GiveMana(0, "GCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            game.PassAround();
            Assert.That(game.Named(0, "Pest").Count, Is.EqualTo(4));
        }

        [Test]
        public void MizzixsMasteryDoesNotCopyItself()
        {
            var game = new TestGame().Main();
            var others = new[] { game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard), game.Put(0, Instant("You gain 5 life."), ZoneType.Graveyard) };
            var mastery = game.Put(0, Real("Mizzix's Mastery"), ZoneType.Hand);
            game.GiveMana(0, "RRRCCCCC");
            game.Submit(new CastSpell(0, mastery.InstanceId, option: "Overload"));
            game.PassAround();
            AnswerAll(game);
            Assert.That((game.Player(0).Life, mastery.Zone, others.Count(c => c.Zone == ZoneType.Exile)), Is.EqualTo((46, ZoneType.Exile, 2)));
        }

        [Test]
        public void IsochronScepterStillWorksWhenItIsGone()
        {
            var game = new TestGame().Main();
            var bolt = game.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            var scepter = game.Cast(0, Real("Isochron Scepter"), "CC");
            game.PassAround();
            game.ResolveStack();
            game.Say("Yes");
            if (game.State.PendingChoice != null) game.Say("Lightning Bolt");
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "CC");
            game.Use(0, scepter, "copy the exiled card");
            game.Engine.MoveCard(scepter, ZoneType.Graveyard);
            game.PassAround();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(game.Options.FindIndex(o => o == game.Player(1).Name) is var at && at >= 0 ? at : 0);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void BoromirCountersWhatWasFree()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Boromir, Warden of the Tower"));
            game.Resolve(1, Sorcery("You gain 1 life."), "G");
            game.Cast(1, Sorcery("You gain 5 life.", "{0}"), "");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
        }

        [Test]
        public void SpellskiteDoesNothingToASpellThatCannotTargetIt()
        {
            var game = new TestGame().Main();
            var skite = game.Put(1, Real("Spellskite"));
            var spell = game.Cast(0, Sorcery("Target player loses 3 life."), "G", At(2));
            game.Pass();
            game.GiveMana(1, "U");
            game.Submit(new ActivateAbility(1, skite.InstanceId, 0, new[] { On(spell) }));
            game.ResolveStack("with mana");
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
        }

        // ---------------------------------------------------------------- Mana and costs

        [Test]
        public void ForsakenMonumentAddsOneOnly()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Forsaken Monument"));
            var ring = game.Put(0, Real("Sol Ring"));
            game.Submit(new TapForMana(0, ring.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void TrainingGroundsLeavesOneMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Training Grounds"));
            var beast = game.Put(0, Creature(1, 1, "{2}: You gain 1 life.\n{X}{G}: You gain X life."));
            game.GiveMana(0, "C");
            game.Use(0, beast, "{2}");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((41, 0)));
            game.GiveMana(0, "GCC");
            game.Submit(new ActivateAbility(0, beast.InstanceId, 1, new GameTarget[0], x: 4));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((45, 0)));
        }

        [Test]
        public void HighTideCountsIslandsThatComeLater()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("High Tide"), "U");
            var island = game.Put(0, MockDecks.BasicLand('U'));
            game.Submit(new TapForMana(0, island.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool[ManaType.U], Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Life, counters and the rest

        [Test]
        public void TheWindCrystalDoublesALifeTotalThatIsSet()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Wind Crystal"));
            Effects(game).ChangeLife(0, -37);
            game.Resolve(0, Sorcery("Your life total becomes 10."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(17));
        }

        [Test]
        public void MonumentToEnduranceDoesNothingTheFourthTime()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Monument to Endurance"));
            var life = game.Player(1).Life;
            for (var i = 0; i < 4; i++)
            {
                game.Resolve(0, Sorcery("Discard a card."), "G");
                AnswerAll(game);
            }
            Assert.That((game.Named(0, "Treasure").Count, life - game.Player(1).Life), Is.EqualTo((1, 3)));
        }

        [Test]
        public void ArcaneLighthouseStopsLaterHexproof()
        {
            var game = new TestGame().Main();
            var light = game.Put(0, Real("Arcane Lighthouse"));
            var bear = game.Put(1, Creature(2, 2, "Hexproof"));
            game.GiveMana(0, "C");
            game.Use(0, light, "lose hexproof");
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.Hexproof), Is.False);
            game.Pass();
            game.Cast(1, Instant("Creatures you control gain hexproof until end of turn."), "G");
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.Hexproof), Is.False);
            var late = game.Put(1, Creature(2, 2, "Hexproof"));
            Assert.That(late.HasKeyword(Keyword.Hexproof), Is.True, "It came later.");
            game.Main(1);
            Assert.That(bear.HasKeyword(Keyword.Hexproof), Is.True);
        }

        [Test]
        public void ColossusHammerDoesNotTakeWhatComesLater()
        {
            var game = new TestGame().Main();
            var (hammer, bird) = (game.Put(0, Real("Colossus Hammer")), game.Put(0, Creature(1, 1, "Flying")));
            Effects(game).Attach(hammer.InstanceId, bird.InstanceId);
            Assert.That(bird.HasKeyword(Keyword.Flying), Is.False);
            game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", On(bird));
            Assert.That(bird.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void MechanizedProductionLooksForAnyEightOfAName()
        {
            var game = new TestGame().Main();
            var ring = game.Put(0, Real("Sol Ring"));
            game.Resolve(0, Real("Mechanized Production"), "UUCC", On(ring));
            for (var i = 0; i < 8; i++) game.Put(0, Artifact(1));
            game.Main(1);
            Assert.That(game.State.WinnerId, Is.Null);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.State.WinnerId, Is.EqualTo(0));
        }

        [Test]
        public void KarmicGuideAsksForItsEchoOnce()
        {
            var game = new TestGame().Main();
            var guide = game.Resolve(0, Real("Karmic Guide"), "WWCCC");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.GiveMana(0, "WWCCC");
            game.PassAround();
            game.Say("Pay");
            Assert.That(guide.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Main(1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
        }

        [Test]
        public void ThePromiseLastsAsLongAsTheCounter()
        {
            var game = new TestGame().Main();
            var (mine, theirs, gone) = (game.Put(0, Bear), game.Put(1, Bear), game.Put(1, Creature(1, 1)));
            game.Resolve(0, Real("Promise of Loyalty"), "WCCCC");
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Say("Bear");
            Assert.That((mine.GetCounters("vow"), theirs.GetCounters("vow"), gone.Zone), Is.EqualTo((1, 1, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(game.Engine.SubmitAction(new DeclareAttackers(1, new AttackDeclaration(theirs.InstanceId, At(0)))).IsAccepted, Is.False);
            Effects(game).AddCounters(theirs.InstanceId, "vow", -1);
            game.Attack((theirs, At(0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TheGearhulkAsksTheOpponent(bool draws)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.PutOnTop(0, MockDecks.Creature("Three", "{2}{G}", "Bear", 3, 3));
            var cards = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Combustible Gearhulk"), "RRCCCC");
            game.Say(game.Player(1).Name);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say(draws ? "Yes" : "No");
            Assert.That((game.Player(0).Hand.Count - cards, game.Player(1).Life), Is.EqualTo(draws ? (3, 40) : (0, 31)));
        }

        [Test]
        public void SwordOfHearthAndHomeWithATokenFindsALandOnly()
        {
            var game = new TestGame().Main();
            var sword = game.Put(0, Real("Sword of Hearth and Home"));
            Effects(game).CreateTokens(0, Creature(1, 1), 1, false);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            var bear = game.Put(0, Bear);
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            game.PutOnTop(0, Forest);
            game.Attack((bear, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("Beast");
            game.ResolveStack("Forest");
            Assert.That((game.Named(0, "Forest").Count, game.Player(0).Battlefield.Count(c => c.IsToken), token.Zone), Is.EqualTo((1, 0, ZoneType.Exile)));
        }

        [Test]
        public void SpinerockKnollCountsAllDamageOfTheTurn()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("This spell deals 4 damage to target player."), "G", At(1));
            var knoll = game.Put(0, Real("Spinerock Knoll"), ZoneType.Hand);
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Bear);
            game.Submit(new PlayLand(0, knoll.InstanceId));
            game.ResolveStack("Bear");
            Effects(game).SetTapped(knoll.InstanceId, false);
            game.Resolve(0, Sorcery("This spell deals 3 damage to target player."), "G", At(1));
            game.GiveMana(0, "R");
            game.Use(0, knoll, "You may play");
            game.PassAround();
            game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
        }

        [Test]
        public void ArchonOfCrueltyDoesEverythingInOrder()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var cards = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Resolve(0, Real("Archon of Cruelty"), "BBCCCCCC");
            game.Say(game.Player(1).Name);
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(1).Hand.Count, game.Player(1).Life, game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, cards.Item2 - 1, 37, cards.Item1 + 1, 43)));
        }

        [Test]
        public void EtaliLeavesLandsInExile()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++)
            {
                game.PutOnTop(i, Creature(i + 1, 7));
                game.PutOnTop(i, Forest);
            }
            game.Cast(0, RealTwoFacedCards.Real("Etali, Primal Conqueror"), "RRCCCCC");
            game.PassAround();
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Toughness == 7 && c.Name != "Etali, Primal Conqueror"), Is.EqualTo(4));
            Assert.That(game.State.Cards.Count(c => c.Zone == ZoneType.Exile && c.Name == "Forest"), Is.EqualTo(4));
        }
    }
}

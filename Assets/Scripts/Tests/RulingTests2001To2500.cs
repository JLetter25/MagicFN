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
    /// <summary>What the official rulings say about cards that are ranked 2,001 to 2,500 in Commander.</summary>
    public sealed class RulingTests2001To2500
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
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

        // ---------------------------------------------------------------- Combat

        [Test]
        public void QuartzwoodCrasherCountsItsOwnDamageAndOnlyToThatPlayer()
        {
            var game = new TestGame().Main();
            var crasher = game.Put(0, Real("Quartzwood Crasher"));
            var (elk, bear) = (game.Put(0, Creature(3, 3, "Trample")), game.Put(0, Bear));
            game.Attack((crasher, At(1)), (elk, At(2)), (bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).Select(c => c.Power).OrderBy(p => p);
            Assert.That(tokens, Is.EqualTo(new[] { 3, 6 }));
        }

        [Test]
        public void ArchangelOfTithesTaxesAttacksUntappedAndBlocksWhileAttacking()
        {
            var game = new TestGame().Main(1);
            var angel = game.Put(0, Real("Archangel of Tithes"));
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new[] { new AttackDeclaration(bear.InstanceId, At(0)) }), "");
            angel.IsTapped = true;
            game.Attack((bear, At(0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            bear.IsTapped = false;
            game.Attack((angel, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void MyriadOfTheSquadronIsOnlyForNonlegendaryArtifactCreatures()
        {
            var game = new TestGame(3).Main();
            var squadron = game.Put(0, Real("Cybermen Squadron"));
            var golem = game.Put(0, Permanent("Legendary Artifact Creature — Golem"));
            var bear = game.Put(0, Bear);
            Assert.That(new[] { squadron, golem, bear }.Select(c => c.Effective.Triggers.Count == 1), Is.EqualTo(new[] { true, false, false }));
            game.Attack((squadron, At(1)));
            AnswerAll(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.AttackTarget.PlayerId.Value), Is.EqualTo(("Cybermen Squadron", 2)));
        }

        [Test]
        public void HellkiteChargersPayForMoreCombats()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Real("Hellkite Charger")), game.Put(0, Real("Hellkite Charger")));
            for (var i = 0; i < 14; i++) game.Put(0, MockDecks.BasicLand('R'));
            game.Attack((first, At(1)), (second, At(1)));
            AnswerAll(game);
            Assert.That((first.IsTapped, second.IsTapped), Is.EqualTo((false, false)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            for (var i = 0; i < 2; i++)
            {
                game.AdvanceTo(TurnStep.DeclareAttackers);
                Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
                game.AdvanceTo(TurnStep.EndOfCombat);
            }
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.State.ActivePlayerId, game.Player(1).Life), Is.EqualTo((0, 30)));
        }

        [Test]
        public void GeneralKreatSeesEachOtherCreatureThatEnters()
        {
            var game = new TestGame().Main();
            var kreat = game.Put(0, Real("General Kreat, the Boltbringer"));
            game.Attack((kreat, At(1)));
            AnswerAll(game);
            var token = game.Named(0, "Goblin").Single();
            Assert.That((token.IsTapped, !token.AttackTarget.IsNone, game.Player(2).Life), Is.EqualTo((true, true, 39)));
            Assert.That(game.Named(0, "Goblin").Count, Is.EqualTo(1), "It was never declared as an attacker.");
        }

        [Test]
        public void RubyOnlyLooksAsSheAttacks()
        {
            var game = new TestGame().Main();
            var ruby = game.Put(0, Real("Ruby, Daring Tracker"));
            var giant = game.Put(0, Creature(4, 4));
            game.Attack((ruby, At(1)));
            Effects(game).Destroy(new[] { giant.InstanceId });
            AnswerAll(game);
            Assert.That(Stats(ruby), Is.EqualTo((3, 4)));
        }

        [Test]
        public void SwordOfLightAndShadowReturnsWhatDiedInTheSameCombat()
        {
            var game = new TestGame().Main();
            var (carrier, bear) = (game.Put(0, Creature(2, 2)), game.Put(0, Bear));
            var sword = game.Put(0, Real("Sword of Light and Shadow"));
            Effects(game).Attach(sword.InstanceId, carrier.InstanceId);
            var giant = game.Put(1, Creature(5, 5));
            game.Attack((carrier, At(1)), (bear, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(giant.InstanceId, bear.InstanceId) }));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 43)));
        }

        [Test]
        public void CombatResearchDrawsForWhoeverControlsTheCreature()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Bear);
            var aura = game.Put(0, Real("Combat Research"));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            var (yours, theirs) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Fight(bear, At(2));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - yours, game.Player(1).Hand.Count - theirs), Is.EqualTo((0, 1)));
        }

        [Test]
        public void BloodthirstyBladeStaysYours()
        {
            var game = new TestGame().Main();
            var blade = game.Put(0, Real("Bloodthirsty Blade"));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            game.GiveMana(0, "C");
            game.AssertRejected(new ActivateAbility(0, blade.InstanceId, 0, targets: new[] { On(mine) }), "");
            game.Use(0, blade, "Attach", On(theirs));
            game.ResolveStack();
            Assert.That((theirs.Power, blade.ControllerId, theirs.HasKeyword(Keyword.GoadedBy + 0)), Is.EqualTo((4, 0, true)));
        }

        [Test]
        public void GaladhrimAmbushCountsAllAttackersAndStopsOnlyOthers()
        {
            var game = new TestGame().Main(1);
            var (bear, elf) = (game.Put(1, Bear), game.Put(1, Creature(1, 1, subtype: "Elf")));
            game.Attack((bear, At(0)), (elf, At(2)));
            HandOver(game, 0);
            game.Resolve(0, Real("Galadhrim Ambush"), "GCCC");
            Assert.That(game.Named(0, "Elf Warrior").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((40, 39)));
        }

        // ---------------------------------------------------------------- Sacrifices

        [Test]
        public void RiseOfTheWitchKingReturnsAnotherCard()
        {
            var game = new TestGame().Main();
            var (bear, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Cast(0, Real("Rise of the Witch-king"), "BGCC");
            game.ResolveStack();
            Assert.That((bear.Zone, theirs.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(game.State.PendingChoice, Is.Null, "The only card in the graveyard is the one that was sacrificed.");

            var rock = game.Put(0, Artifact("Rock"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1));
            game.Cast(0, Real("Rise of the Witch-king"), "BGCC");
            game.ResolveStack();
            AnswerAll(game, 1);
            Assert.That(rock.Zone == ZoneType.Battlefield || bear.Zone == ZoneType.Battlefield, Is.True);
        }

        [Test]
        public void CracklingDoomTakesTheStrongest()
        {
            var game = new TestGame(3).Main();
            var (weak, strong) = (game.Put(1, Bear), game.Put(1, Creature(5, 1)));
            var (one, two) = (game.Put(2, Creature(3, 3)), game.Put(2, Creature(3, 1)));
            game.Cast(0, Real("Crackling Doom"), "RWB");
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
            game.Choose(0);
            Assert.That((weak.Zone, strong.Zone, new[] { one, two }.Count(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 1)));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 38 }));
        }

        [Test]
        public void MercilessExecutionerSacrificesItselfWhenAlone()
        {
            var game = new TestGame().Main();
            var executioner = game.Resolve(0, Real("Merciless Executioner"), "BCC");
            AnswerAll(game);
            Assert.That(executioner.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GlacialChasmCanSacrificeOnlyItself()
        {
            var game = new TestGame().Main();
            var chasm = game.Put(0, Real("Glacial Chasm"), ZoneType.Hand);
            game.Submit(new PlayLand(0, chasm.InstanceId));
            AnswerAll(game);
            Assert.That(chasm.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SangromancerSeesWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sangromancer"));
            game.Put(1, Bear);
            game.Put(2, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
        }

        // ---------------------------------------------------------------- Costs and mana

        [Test]
        public void HeraldOfThePantheonReducesBestowButNoColors()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Herald of the Pantheon"));
            var bear = game.Put(0, Bear);
            var satyr = game.Put(0, TestCards.WithStats(MockDecks.Card("Satyr", "{1}{G}", "Enchantment Creature — Satyr", "Bestow {3}{G}\nEnchanted creature gets +1/+1."), "1", "1"), ZoneType.Hand);
            var plain = game.Put(0, MockDecks.Card("Glow", "{G}{G}", "Enchantment", ""), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, plain.InstanceId), "");
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, satyr.InstanceId, satyr.PlayableFaces.Last(), new[] { On(bear) }));
            AnswerAll(game);
            Assert.That((bear.Power, game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((3, 41, 0)));
        }

        [Test]
        public void BubblingMuckIsForEverybodyAndForLaterLands()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Bubbling Muck"), "B");
            var (mine, theirs, forest) = (game.Put(0, MockDecks.BasicLand('B')), game.Put(1, MockDecks.BasicLand('B')), game.Put(0, Forest));
            game.Submit(new TapForMana(0, mine.InstanceId));
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.Pass();
            game.Submit(new TapForMana(1, theirs.InstanceId));
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(2));
        }

        [Test]
        public void HagraMaulingCostsOneLessOnce()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Put(1, Forest);
            var spell = game.Put(0, RealTwoFacedCards.Real("Hagra Mauling"), ZoneType.Hand);
            game.GiveMana(0, "BB");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) }), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SelvalaMakesManaAndEverybodyDraws()
        {
            var game = new TestGame(3).Main();
            var selvala = game.Put(0, Real("Selvala, Explorer Returned"));
            game.PutOnTop(0, Bear);
            game.PutOnTop(1, Forest);
            game.PutOnTop(2, Bear);
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            // "Selvala's ability is not a mana ability. Players can respond to it, and it can't be activated in the middle of paying for a cost."
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == selvala.InstanceId));
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
            game.ResolveStack();
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Life), Is.EqualTo((2, 42)));
            Assert.That(game.State.Players.Select((p, i) => p.Hand.Count - hands[i]), Is.EqualTo(new[] { 1, 1, 1 }));
        }

        [Test]
        public void TheCabbageMerchantTapsFoodsAndSacrificesWithoutLife()
        {
            var game = new TestGame().Main(1);
            var merchant = game.Put(0, Real("The Cabbage Merchant"));
            game.Resolve(1, Instant("You gain 1 life."), "G");
            game.Resolve(1, Instant("You gain 1 life."), "G");
            Assert.That(game.Named(0, "Food").Count, Is.EqualTo(2));
            var bear = game.Put(1, Bear);
            game.Fight(bear, At(0));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((game.Named(0, "Food").Count, game.Player(0).Life, merchant.Zone), Is.EqualTo((1, 38, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- Counters and numbers

        [Test]
        public void HalanaAndAlenaPutNoCountersWithNegativePower()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Creatures you control get -4/-0."));
            game.Put(0, Real("Halana and Alena, Partners"));
            var bear = game.Put(0, Creature(5, 5));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            AnswerAll(game);
            Assert.That((Counters(bear), bear.GetCounters(CounterType.MinusOneMinusOne), bear.HasKeyword(Keyword.Haste)), Is.EqualTo((0, 0, true)));
        }

        [Test]
        public void HydrasGrowthPutsACounterOnWhatItEnchantedLast()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var aura = game.Cast(0, Real("Hydra's Growth"), "GCC", On(bear));
            game.Pass();
            game.Pass();
            game.Pass();
            game.Pass();
            Assert.That((aura.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1)));
            Effects(game).Destroy(new[] { aura.InstanceId });
            game.ResolveStack();
            Assert.That(Counters(bear), Is.EqualTo(1));
        }

        [Test]
        public void ScurryOakComparesAgainWhenEvolveResolves()
        {
            var game = new TestGame().Main();
            var oak = game.Put(0, Real("Scurry Oak"));
            foreach (var name in new[] { "Boar", "Elk" }) game.Put(0, Named(name, 2, 2), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That(Counters(oak), Is.EqualTo(1), "The second time it is 2/3 already.");
            Assert.That(game.Named(0, "Squirrel").Count, Is.EqualTo(1));
        }

        [Test]
        public void BodyOfKnowledgeDrawsAsMuchAsItWasDealt()
        {
            var game = new TestGame().Main();
            var body = game.Put(0, Real("Body of Knowledge"));
            while (game.Player(0).Hand.Count < 3) game.Put(0, Bear, ZoneType.Hand);
            var cards = game.Player(0).Hand.Count;
            Assert.That(Stats(body), Is.EqualTo((cards, cards)));
            game.Resolve(0, Instant("This spell deals 9 damage to target creature."), "G", On(body));
            Assert.That(body.Zone, Is.EqualTo(ZoneType.Graveyard));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 9));
        }

        [Test]
        public void EndlessRanksCountsAgainForTheSecondOne()
        {
            var game = new TestGame().Main(3);
            for (var i = 0; i < 2; i++) game.Put(0, Real("Endless Ranks of the Dead"));
            for (var i = 0; i < 5; i++) game.Put(0, Creature(2, 2, subtype: "Zombie"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That(game.Named(0, "Zombie").Count, Is.EqualTo(5), "2 for 5 Zombies, and then 3 for 7.");
        }

        [Test]
        public void SongOfTotentanzGivesHasteOnlyToWhatIsThere()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var spell = game.Put(0, Real("Song of Totentanz"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            game.ResolveStack();
            var later = game.Put(0, Creature(1, 1));
            Assert.That((bear.HasKeyword(Keyword.Haste), later.HasKeyword(Keyword.Haste)), Is.EqualTo((true, false)));
            Assert.That(game.Named(0, "Rat").All(r => r.HasKeyword(Keyword.Haste)), Is.True);
        }

        // ---------------------------------------------------------------- Cards in other zones

        [Test]
        public void GrafdiggersCageStopsCreaturesAndSpellsButNoLands()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Grafdigger's Cage"));
            game.Put(0, Enchantment("You may play lands and cast spells from the top of your library."));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            var top = game.PutOnTop(0, Bear);
            game.GiveMana(0, "GGGG");
            game.AssertRejected(new CastSpell(0, top.InstanceId), "");
            var land = game.PutOnTop(0, Forest);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void HermitDruidWithoutBasicLandsMillsEverything()
        {
            var game = new TestGame(new[] { Enumerable.Repeat(Bear, 30), Enumerable.Repeat(Bear, 30) }).Main();
            var druid = game.Put(0, Real("Hermit Druid"));
            game.GiveMana(0, "G");
            game.Use(0, druid, "Reveal");
            game.ResolveStack();
            Assert.That((game.Player(0).Library.Count, game.Player(0).Graveyard.Count > 20), Is.EqualTo((0, true)));
        }

        [Test]
        public void GontisCardStaysYoursWithoutGonti()
        {
            var game = new TestGame().Main();
            var gonti = game.Cast(0, Real("Gonti, Lord of Luxury"), "BBCC");
            for (var i = 0; i < 4; i++) game.PutOnTop(1, MockDecks.Creature("Angel " + i, "{W}{W}", "Angel", 4, 4));
            game.ResolveStack();
            game.Say("P1");
            game.ResolveStack();
            game.Choose(0);
            AnswerAll(game);
            var card = game.Player(1).Exile.Single();
            Effects(game).Destroy(new[] { gonti.InstanceId });
            Assert.That((card.IsKnownTo(0), card.IsKnownTo(1)), Is.EqualTo((true, false)));
            game.GiveMana(0, "BB");
            game.Submit(new CastSpell(0, card.InstanceId));
            game.ResolveStack();
            Assert.That((card.Zone, card.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void PlarggAndNassariLeaveTwoFreeSpells()
        {
            var game = new TestGame(3).Main(2);
            game.Put(0, Real("Plargg and Nassari"));
            game.PutOnTop(0, Named("Mine", 1, 1));
            game.PutOnTop(0, Forest);
            game.PutOnTop(1, Named("First", 2, 2));
            game.PutOnTop(2, Named("Second", 3, 3));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.Not.EqualTo(0), "An opponent chooses.");
            if (game.Options.All(o => o.StartsWith("P"))) game.Choose(0);
            Assert.That(game.Options.Count(o => o.Contains("Mine") || o.Contains("First") || o.Contains("Second")), Is.EqualTo(3));
            game.Choose(game.Options.FindIndex(o => o.Contains("First")));
            for (var i = 0; i < 8 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That((game.Named(0, "Mine").Count, game.Named(0, "First").Count, game.Named(0, "Second").Count), Is.EqualTo((1, 0, 1)));
        }

        // ---------------------------------------------------------------- Others

        [Test]
        public void DawnCharmCountersOnlyWhatTargetsYou()
        {
            var game = new TestGame().Main(1);
            var atYou = game.Cast(1, Instant("This spell deals 3 damage to any target."), "G", At(0));
            var charm = game.Put(0, Real("Dawn Charm"), ZoneType.Hand);
            game.GiveMana(0, "WC");
            HandOver(game, 0);
            game.Submit(new CastSpell(0, charm.InstanceId, modes: new[] { 2 }, targets: new[] { On(atYou) }));
            game.ResolveStack();
            Assert.That((atYou.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
            var atOther = game.Cast(1, Instant("This spell deals 3 damage to any target."), "G", At(2));
            var second = game.Put(0, Real("Dawn Charm"), ZoneType.Hand);
            game.GiveMana(0, "WC");
            HandOver(game, 0);
            game.AssertRejected(new CastSpell(0, second.InstanceId, modes: new[] { 2 }, targets: new[] { On(atOther) }), "");
        }

        [Test]
        public void WizardsStaffTriggersAbilitiesOnceMoreWithTheirOwnTargets()
        {
            var game = new TestGame().Main();
            var archer = game.Put(0, Creature(1, 1, "Whenever this creature attacks, it deals 1 damage to target player."));
            var staff = game.Put(0, Real("Wizard's Staff"));
            Effects(game).Attach(staff.InstanceId, archer.InstanceId);
            game.Attack((archer, At(1)));
            game.Say("P1", "P2");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((39, 39)));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(archer.Power, Is.EqualTo(3), "Prowess, twice.");
        }

        [Test]
        public void KarnsCreatureIsAsLargeAsItsManaValue()
        {
            var game = new TestGame().Main();
            // Without the second loyalty ability of the real card, which needs cards from outside the game.
            var karn = game.Put(0, MockDecks.Card("Karn", "{4}", "Legendary Planeswalker — Karn", "Activated abilities of artifacts your opponents control can't be activated.\n" +
                "+1: Until your next turn, up to one target noncreature artifact becomes an artifact creature with power and toughness each equal to its mana value.", 0, 0, 5));
            var rock = game.Put(0, Artifact("Rock", 4));
            var ring = game.Put(1, MockDecks.Card("Ring", "{1}", "Artifact", "{T}: Add {C}."));
            game.Use(0, karn, "Until", On(rock));
            game.ResolveStack();
            Assert.That((rock.IsCreature, Stats(rock)), Is.EqualTo((true, (4, 4))));
            game.Pass();
            game.AssertRejected(new TapForMana(1, ring.InstanceId), "");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(rock.IsCreature, Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(rock.IsCreature, Is.False);
        }

        [Test]
        public void ArchonOfEmeriaTapsLandsThatWouldNot()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Archon of Emeria"));
            var shock = game.Put(0, TestCards.StompingGround, ZoneType.Hand);
            game.Submit(new PlayLand(0, shock.InstanceId));
            if (game.State.PendingChoice != null) game.Say("Pay");
            Assert.That(shock.IsTapped, Is.True);
            game.Resolve(0, Bear, "GG");
            var second = game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.AssertRejected(new CastSpell(0, second.InstanceId), "");
        }

        [Test]
        public void KitsaCopiesTheSameX()
        {
            var game = new TestGame().Main();
            var kitsa = game.Put(0, Real("Kitsa, Otterball Elite"));
            Effects(game).AddCounters(kitsa.InstanceId, CounterType.PlusOnePlusOne, 2);
            var spell = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            game.GiveMana(0, "RCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3, targets: new[] { At(1) }));
            game.Use(0, kitsa, "Copy", On(spell));
            game.ResolveStack();
            AnswerAll(game);
            Assert.That((game.Player(1).Life, Counters(kitsa)), Is.EqualTo((34, 2)));
        }

        [Test]
        public void AirbenderAscensionDoesNotBringTokensBack()
        {
            var game = new TestGame().Main();
            var ascension = game.Put(0, Real("Airbender Ascension"));
            Effects(game).AddCounters(ascension.InstanceId, "quest", 4);
            game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token."), "G");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.Say("Soldier");
            game.ResolveStack();
            Assert.That(game.Named(0, "Soldier"), Is.Empty);
        }

        [Test]
        public void NissaFindsAnElfTheSecondTime()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nissa, Resurgent Animist"));
            game.PutOnTop(0, Named("Tuktuk", 1, 1, "Elemental"));
            for (var i = 0; i < 2; i++) game.PutOnTop(0, Bear);
            for (var i = 0; i < 2; i++)
            {
                game.Put(0, Forest, ZoneType.Hand);
                game.Cast(0, Sorcery("Put a land card from your hand onto the battlefield."), "G");
                AnswerAll(game);
            }
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That((game.Player(0).Hand.Count(c => c.Name == "Tuktuk"), game.Player(0).Hand.Count(c => c.Name == "Bear")), Is.EqualTo((1, 0)));
        }

        // ---------------------------------------------------------------- Copies and changed creatures

        [Test]
        public void SakashimaReturnsOnlyAsACopyAndOnlyWhileItIsThere()
        {
            var game = new TestGame().Main();
            var alone = game.Resolve(0, Real("Sakashima the Impostor"), "UUCC");
            AnswerAll(game);
            Assert.That((Stats(alone), alone.Effective.Activated.Count), Is.EqualTo(((3, 1), 0)));
            Effects(game).Destroy(new[] { alone.InstanceId });
            game.Put(1, Creature(4, 4));
            var copy = game.Cast(0, Real("Sakashima the Impostor"), "UUCC");
            game.ResolveStack();
            AnswerAll(game);
            Assert.That((copy.Name, Stats(copy), copy.Effective.HasType("Legendary")), Is.EqualTo(("Sakashima the Impostor", (4, 4), true)));
            game.GiveMana(0, "UUCC");
            game.Use(0, copy, "Return");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(copy.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void OkoTakesEverythingAndLaterAbilitiesStay()
        {
            var game = new TestGame().Main();
            var oko = game.Put(0, Real("Oko, Thief of Crowns"));
            var golem = game.Put(1, MockDecks.Creature("Golem", "{4}", "Golem", 5, 5, "Flying"));
            var vehicle = game.Put(1, TestCards.WithStats(MockDecks.Card("Cart", "{2}", "Legendary Artifact — Vehicle", "Trample\nCrew 1"), "6", "6"));
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(golem));
            game.Use(0, oko, "loses all", On(golem));
            game.ResolveStack();
            Assert.That((Stats(golem), golem.HasKeyword(Keyword.Flying), golem.Effective.HasType("Elk"), golem.Effective.HasType("Golem")), Is.EqualTo(((4, 4), false, true, false)));
            game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", On(golem));
            Assert.That(golem.HasKeyword(Keyword.Flying), Is.True);
            Effects(game).Destroy(new[] { oko.InstanceId });
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(Stats(golem), Is.EqualTo((3, 3)));

            var other = game.Put(0, Real("Oko, Thief of Crowns"));
            game.Use(0, other, "loses all", On(vehicle));
            game.ResolveStack();
            Assert.That((vehicle.IsCreature, vehicle.Effective.HasType("Artifact"), vehicle.Effective.HasType("Legendary"), Stats(vehicle)), Is.EqualTo((true, false, true, (3, 3))));
        }

        [Test]
        public void SuddenSpoilingLeavesCountersAndBonuses()
        {
            var game = new TestGame().Main();
            var knight = game.Put(1, Creature(4, 4, "Flying"));
            Effects(game).AddCounters(knight.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Resolve(0, Instant("Target creature gets +3/+0 until end of turn."), "G", On(knight));
            game.Resolve(0, Real("Sudden Spoiling"), "BBC", At(1));
            var later = game.Put(1, Creature(1, 1, "Flying"));
            Assert.That((Stats(knight), knight.HasKeyword(Keyword.Flying)), Is.EqualTo(((5, 4), false)));
            Assert.That((Stats(later), later.HasKeyword(Keyword.Flying)), Is.EqualTo(((1, 1), true)), "Only what was there.");
        }

        [Test]
        public void BrudicladTurnsEveryTokenIntoTheChosenOne()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Brudiclad, Telchor Engineer"));
            game.Resolve(0, Sorcery("Create a Treasure token."), "G");
            game.Resolve(0, Sorcery("Create a 5/5 red Dragon creature token with flying."), "G");
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            game.Choose(game.Options.FindIndex(o => o.Contains("Dragon")));
            AnswerAll(game);
            var dragons = game.Named(0, "Dragon");
            Assert.That((dragons.Count, game.Named(0, "Treasure").Count, dragons.All(d => Stats(d) == (5, 5) && d.HasKeyword(Keyword.Haste))), Is.EqualTo((3, 0, true)));
        }

        [Test]
        public void ImposterMechIsAVehicleWithTheAbilitiesOfTheCreature()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Creature("Wizard", "{2}{U}", "Wizard", 2, 2, "Flying"));
            var mech = game.Cast(0, Real("Imposter Mech"), "UC");
            game.ResolveStack();
            AnswerAll(game);
            Assert.That((mech.Name, mech.IsCreature, mech.Effective.HasType("Vehicle"), mech.Effective.HasType("Wizard"), mech.HasKeyword(Keyword.Flying)), Is.EqualTo(("Wizard", false, true, false, true)));
            var pilot = game.Put(0, Creature(3, 3));
            game.Use(0, mech, "Crew");
            AnswerAll(game);
            Assert.That((mech.IsCreature, Stats(mech), pilot.IsTapped), Is.EqualTo((true, (2, 2), true)));
        }

        [Test]
        public void FinalShowdownTakesAbilitiesBeforeItGivesIndestructible()
        {
            var game = new TestGame().Main();
            var (mine, other) = (game.Put(0, Creature(2, 2, "Flying")), game.Put(0, Creature(3, 3, "Indestructible")));
            var spell = game.Put(0, Real("Final Showdown"), ZoneType.Hand);
            game.GiveMana(0, "WWWCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0, 1, 2 }));
            game.ResolveStack();
            game.Choose(game.Options.FindIndex(o => o.Contains("2/2")));
            AnswerAll(game);
            Assert.That((mine.Zone, mine.HasKeyword(Keyword.Flying), other.Zone), Is.EqualTo((ZoneType.Battlefield, false, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Counters

        [Test]
        public void WindingConstrictorAddsOneOfEachKindButNotForItself()
        {
            var game = new TestGame().Main();
            var snake = game.Put(0, Real("Winding Constrictor"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Put a +1/+1 counter and a flying counter on target creature."), "G", On(bear));
            Assert.That((Counters(bear), bear.GetCounters("flying")), Is.EqualTo((2, 2)));
            game.Resolve(0, Sorcery("You get {E}{E}."), "G");
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(3));
            game.Resolve(0, Sorcery("Proliferate."), "G");
            Assert.That(snake.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ArixmethesTapsForManaAtOnceAndAttacksAsSoonAsItIsACreature()
        {
            var game = new TestGame().Main();
            var kraken = game.Resolve(0, Real("Arixmethes, Slumbering Isle"), "GUCC");
            Assert.That((kraken.IsTapped, kraken.GetCounters("slumber"), kraken.IsCreature, kraken.Effective.HasType("Land")), Is.EqualTo((true, 5, false, true)));
            kraken.IsTapped = false;
            game.Submit(new TapForMana(0, kraken.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            for (var i = 0; i < 5; i++)
            {
                game.Cast(0, Instant("You gain 1 life."), "G");
                AnswerAll(game);
            }
            Assert.That((kraken.IsCreature, kraken.Effective.HasType("Land"), Stats(kraken)), Is.EqualTo((true, false, (12, 12))));
            game.Attack((kraken, At(1)));
        }

        [Test]
        public void ToxrillCountsSlimeFromAnywhereAndAnyDeath()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Toxrill, the Corrosive"));
            var (giant, other) = (game.Put(1, Creature(6, 6)), game.Put(1, Creature(5, 5)));
            Effects(game).AddCounters(giant.InstanceId, "slime", 2);
            Assert.That((Stats(giant), Stats(other)), Is.EqualTo(((4, 4), (5, 5))));
            game.Resolve(0, Sorcery("Destroy all creatures you don't control."), "G");
            game.ResolveStack();
            Assert.That(game.Named(0, "Slug").Count, Is.EqualTo(1));
        }

        [TestCase(4, 0)]
        [TestCase(5, 1)]
        public void RavenousLooksAtXAndNotAtTheCounters(int x, int draws)
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters are put on it instead."));
            var rabbit = game.Put(0, Real("Jacked Rabbit"), ZoneType.Hand);
            game.GiveMana(0, "W" + new string('C', x + 1));
            var cards = game.Player(0).Hand.Count - 1;
            game.Submit(new CastSpell(0, rabbit.InstanceId, x: x));
            AnswerAll(game);
            Assert.That((Counters(rabbit), game.Player(0).Hand.Count - cards), Is.EqualTo((x + 1, draws)));
        }

        [Test]
        public void MycolothDevoursOnlyWhatWasThereBefore()
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 2).Select(_ => game.Put(0, Bear)).ToList();
            game.Put(0, Real("Mycoloth"), ZoneType.Graveyard);
            game.Put(0, Named("Elk", 3, 3), ZoneType.Graveyard);
            game.Cast(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            game.ResolveStack();
            var offered = "";
            while (game.State.PendingChoice != null)
            {
                offered += string.Join("|", game.Options);
                var bear = game.Options.FindIndex(o => o.Contains("Bear"));
                game.Choose(bear < 0 ? 0 : bear);
            }
            Assert.That(offered, Does.Not.Contain("Elk"));
            Assert.That((Counters(game.Named(0, "Mycoloth").Single()), bears.Count(b => b.Zone == ZoneType.Graveyard)), Is.EqualTo((4, 2)));
        }

        // ---------------------------------------------------------------- Attacks and damage

        [Test]
        public void AkiriDrawsOnceForEachPlayerThatIsAttacked()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Akiri, Fearless Voyager"));
            var creatures = Enumerable.Range(0, 4).Select(i => game.Put(0, Named("Soldier " + i, 1, 1))).ToList();
            foreach (var creature in creatures.Take(3))
            {
                var sword = game.Put(0, Equipment("Equipped creature gets +1/+0.\nEquip {1}"));
                Effects(game).Attach(sword.InstanceId, creature.InstanceId);
            }
            var cards = game.Player(0).Hand.Count;
            game.Attack((creatures[0], At(1)), (creatures[1], At(1)), (creatures[2], At(2)), (creatures[3], At(3)));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 2));
        }

        [Test]
        public void TandemLookoutDrawsAlthoughItDiesInTheSameCombat()
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Creature(3, 3, "Trample"));
            var lookout = game.Resolve(0, Real("Tandem Lookout"), "UCC");
            AnswerAll(game);
            var blocker = game.Put(1, Creature(3, 1));
            var cards = game.Player(0).Hand.Count;
            game.Fight(giant, At(1), blocker);
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            AnswerAll(game);
            Assert.That((lookout.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, cards + 1)));
        }

        [Test]
        public void StuffyDollPassesOnMoreThanItsToughness()
        {
            var game = new TestGame().Main();
            var doll = game.Cast(0, Real("Stuffy Doll"), "CCCCC");
            game.ResolveStack();
            game.Say("P1");
            game.Resolve(0, Instant("This spell deals 3 damage to target creature."), "G", On(doll));
            game.ResolveStack();
            Assert.That((doll.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 37)));
        }

        [Test]
        public void FallenShinobisCardsAreFreeAndKeepTheirTiming()
        {
            var game = new TestGame().Main();
            var shinobi = game.Put(0, Real("Fallen Shinobi"));
            var (land, sorcery) = (game.PutOnTop(1, Forest), game.PutOnTop(1, Sorcery("You gain 3 life.", "{4}{W}")));
            game.Fight(shinobi, At(1));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((land.Zone, sorcery.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.AssertRejected(new CastSpell(0, sorcery.InstanceId), "");
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Submit(new PlayLand(0, land.InstanceId));
            var play = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == sorcery.InstanceId);
            game.Submit(play);
            game.ResolveStack();
            Assert.That((land.ControllerId, game.Player(0).Life), Is.EqualTo((0, 43)));
        }

        // ---------------------------------------------------------------- Exile, phasing and extra phases

        [Test]
        public void DragonhawkCountsOnlyItsOwnCards()
        {
            var game = new TestGame().Main();
            var hawk = game.Cast(0, Real("Dragonhawk, Fate's Tempest"), "RRCCC");
            game.Put(0, Creature(4, 4));
            AnswerAll(game);
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(2));
            game.Put(0, Bear, ZoneType.Exile);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((hawk.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 36)));
        }

        [Test]
        public void TeferiPhasesOutAnAttackerOnTheTurnOfAnOpponent()
        {
            var game = new TestGame().Main(1);
            var teferi = game.Put(0, Real("Teferi, Master of Time"));
            var bear = game.Put(1, Bear);
            var aura = game.Put(1, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            game.Attack((bear, At(0)));
            HandOver(game, 0);
            game.Use(0, teferi, "phases out", On(bear));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Life, (bear.Zone == ZoneType.PhasedOut), (aura.Zone == ZoneType.PhasedOut)), Is.EqualTo((40, true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((bear.Zone == ZoneType.PhasedOut), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(((bear.Zone == ZoneType.PhasedOut), bear.Power), Is.EqualTo((false, 3)));
            game.Attack((bear, At(0)));
        }

        [Test]
        public void SphinxOfTheSecondSunGivesAnotherUpkeepAndDraw()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sphinx of the Second Sun"));
            game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            var land = game.Put(0, Forest);
            land.IsTapped = true;
            var cards = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.State.ActivePlayerId, land.IsTapped, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((0, false, 41, cards + 1)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        [Test]
        public void LeylineTyrantKeepsRedManaForLater()
        {
            var game = new TestGame().Main();
            var tyrant = game.Put(0, Real("Leyline Tyrant"));
            game.GiveMana(0, "RRG");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            HandOver(game, 1);
            game.Resolve(1, Instant("Destroy target creature."), "G", On(tyrant));
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void SingleCombatLastsUntilTheEndOfYourNextTurn()
        {
            var game = new TestGame(2).Main();
            var (mine, second) = (game.Put(0, Bear), game.Put(0, Creature(3, 3)));
            game.Put(1, Bear);
            game.Cast(0, Real("Single Combat"), "WWCCC");
            game.ResolveStack();
            AnswerAll(game);
            Assert.That(new[] { mine, second }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(1));
            foreach (var player in new[] { 1, 0 })
            {
                game.AdvanceTo(TurnStep.PrecombatMain, player);
                var card = game.Put(player, Bear, ZoneType.Hand);
                game.GiveMana(player, "GG");
                game.AssertRejected(new CastSpell(player, card.InstanceId), "");
            }
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Bear, "GG");
        }

        // ---------------------------------------------------------------- Copies of spells and mana that remembers

        [Test]
        public void ThunderclapDrakeCopiesForEachTimeYourCommanderWasCast()
        {
            var game = new TestGame().Main();
            var commander = game.Put(0, Bear, ZoneType.Command, isCommander: true);
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "GGCCCC".Substring(0, 2 + 2 * i));
                game.Submit(new CastSpell(0, commander.InstanceId));
                game.ResolveStack();
                Effects(game).MoveCards(new[] { commander.InstanceId }, ZoneType.Command);
            }
            var drake = game.Put(0, Real("Thunderclap Drake"));
            game.GiveMana(0, "UCC");
            game.Use(0, drake, "Sacrifice");
            game.ResolveStack();
            game.Cast(0, Instant("This spell deals 1 damage to any target.", "{R}"), "R", At(1));
            AnswerAll(game);
            Assert.That(game.State.Players.Sum(p => 40 - p.Life), Is.EqualTo(3));
        }

        [Test]
        public void PrimalWellspringCopiesWhatItPaysFor()
        {
            var game = new TestGame().Main();
            var amulet = game.Put(0, RealTwoFacedCards.Real("Primal Amulet"));
            Effects(game).AddCounters(amulet.InstanceId, "charge", 3);
            game.Cast(0, Instant("You gain 1 life."), "G");
            game.ResolveStack();
            game.Say("Yes");
            AnswerAll(game);
            Assert.That((amulet.Name, amulet.GetCounters("charge")), Is.EqualTo(("Primal Wellspring", 0)));
            var spell = game.Put(0, Instant("You gain 5 life."), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(51));
        }

        [Test]
        public void CarnelianOrbGivesHasteOnlyToDragons()
        {
            foreach (var kind in new[] { "Dragon", "Goblin" })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Carnelian Orb of Dragonkind"));
                var card = game.Put(0, MockDecks.Creature("Newcomer", "{R}", kind, 2, 2), ZoneType.Hand);
                game.Submit(new CastSpell(0, card.InstanceId) { TapsForMana = true });
                game.ResolveStack();
                Assert.That((card.Zone, card.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, kind == "Dragon")));
            }
        }

        [Test]
        public void PearlEarDrawsOnlyForWhatWasModifiedBefore()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Pearl-Ear, Imperial Advisor"));
            var bear = game.Put(0, Bear);
            var cards = game.Player(0).Hand.Count;
            var strength = MockDecks.Card("Strength", "{2}{G}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.");
            game.Resolve(0, strength, "GCC", On(bear));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
            game.Resolve(0, strength, "GC", On(bear));
            Assert.That((game.Player(0).Hand.Count, game.Player(0).ManaPool.Total), Is.EqualTo((cards + 1, 0)), "Affinity for Auras made it cheaper.");
        }

        [Test]
        public void SeasonOfWeavingCopiesAndReturns()
        {
            var game = new TestGame().Main();
            var (bear, rock) = (game.Put(0, Bear), game.Put(1, Artifact("Rock")));
            var spell = game.Put(0, Real("Season of Weaving"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1, 2 }));
            AnswerAll(game);
            Assert.That((bear.Zone, rock.Zone, game.Named(0, "Bear").Count), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, 1)));
        }

        [Test]
        public void DarettisEmblemReturnsOnlyWhatIsStillInTheGraveyard()
        {
            var game = new TestGame().Main();
            var daretti = game.Put(0, Real("Daretti, Scrap Savant"));
            Effects(game).AddCounters(daretti.InstanceId, CounterType.Loyalty, 10);
            var (rock, ring) = (game.Put(0, Artifact("Rock")), game.Put(0, Artifact("Ring")));
            game.Use(0, daretti, "emblem");
            game.ResolveStack();
            game.Resolve(0, Sorcery("Destroy all artifacts."), "G");
            game.ResolveStack();
            Effects(game).MoveCards(new[] { ring.InstanceId }, ZoneType.Hand);
            Effects(game).MoveCards(new[] { ring.InstanceId }, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((rock.Zone, ring.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Ranks 2,300 to 2,500

        [Test]
        public void YshtolasSecondEndStepTriggersAbilitiesAgainAndHasNoThird()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Y'shtola Rhul"));
            game.Put(0, Enchantment("At the beginning of your end step, you gain 1 life."));
            var elk = game.Put(0, Creature(2, 2, "When this creature enters, you gain 10 life."));
            game.AdvanceTo(TurnStep.EndStep);
            for (var i = 0; i < 40 && game.State.ActivePlayerId == 0; i++)
            {
                if (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(elk.Name))));
                else game.Pass();
            }
            Assert.That(game.Player(0).Life, Is.EqualTo(62));
        }

        [Test]
        public void NetherTraitorMustAlreadyLieInTheGraveyard()
        {
            var game = new TestGame().Main();
            var traitor = game.Put(0, Real("Nether Traitor"));
            game.Put(0, Bear);
            game.GiveMana(0, "BB");
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(traitor.Zone, Is.EqualTo(ZoneType.Graveyard), "They died at the same time.");
            game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token."), "G");
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(traitor.Zone, Is.EqualTo(ZoneType.Battlefield), "A token goes there first as well.");
        }

        [Test]
        public void RestInPeaceStopsDeathTriggersButNotDiscarding()
        {
            var game = new TestGame().Main();
            var peace = game.Put(0, Real("Rest in Peace"));
            game.Put(1, Enchantment("Whenever a creature dies, you gain 1 life."));
            game.Put(0, Enchantment("Whenever you discard a card, you gain 1 life."));
            var bear = game.Put(0, Bear);
            Effects(game).Destroy(new[] { bear.InstanceId });
            foreach (var card in game.Player(0).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
            var forest = game.Put(0, Forest, ZoneType.Hand);
            game.Resolve(0, Sorcery("Discard a card."), "G");
            AnswerAll(game);
            Assert.That((bear.Zone, forest.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 41, 40)));
            var spell = game.Resolve(0, Instant("Destroy target enchantment."), "G", On(peace));
            Assert.That((peace.Zone, spell.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void GraftedExoskeletonTakesItsBearerWithIt()
        {
            var game = new TestGame().Main();
            var skeleton = game.Put(0, Real("Grafted Exoskeleton"));
            var (bear, elk) = (game.Put(0, Bear), game.Put(0, Creature(3, 3)));
            Effects(game).Attach(skeleton.InstanceId, bear.InstanceId);
            game.GiveMana(0, "CC");
            game.Use(0, skeleton, "Equip", On(elk));
            AnswerAll(game);
            Assert.That((bear.Zone, skeleton.AttachedToId.Value), Is.EqualTo((ZoneType.Graveyard, elk.InstanceId)));
            game.Resolve(0, Instant("Destroy target artifact."), "G", On(skeleton));
            AnswerAll(game);
            Assert.That(elk.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ConduitOfRuinIsTheFirstCreatureSpellItself()
        {
            var game = new TestGame().Main();
            var titan = game.PutOnTop(0, MockDecks.Card("Titan", "{8}", "Creature — Eldrazi", "", 8, 8));
            game.Cast(0, Real("Conduit of Ruin"), "CCCCCC");
            AnswerAll(game);
            Assert.That(game.Player(0).Library.Last() == titan || game.Player(0).Library.First() == titan, Is.True);
            var costly = game.Put(0, MockDecks.Creature("Costly", "{3}{G}", "Beast", 4, 4), ZoneType.Hand);
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, costly.InstanceId), "");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.GiveMana(0, "GC");
            game.Submit(new CastSpell(0, costly.InstanceId));
            game.ResolveStack();
            Assert.That(costly.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SeasonOfGrowthDrawsOnceForSeveralTargets()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Season of Growth"));
            var (first, second, other) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear));
            var cards = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("Up to three target creatures each get +1/+1 until end of turn."), "G", On(first), On(second), On(other));
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(other));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [Test]
        public void SlaughterTheStrongCountsNegativePower()
        {
            var game = new TestGame(2).Main();
            var (weak, giant) = (game.Put(0, Bear), game.Put(0, Creature(5, 5)));
            var ox = game.Put(0, TestCards.WithStats(MockDecks.Creature("Ox", "{G}", "Ox", 0, 4), "-1", "4"));
            game.Cast(0, Real("Slaughter the Strong"), "WWC");
            game.ResolveStack();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++)
            {
                var wanted = game.Options.FindIndex(o => o.Contains("Ox"));
                if (wanted < 0) wanted = game.Options.FindIndex(o => o.Contains(giant.Name));
                game.Choose(wanted < 0 ? game.Options.Count - 1 : wanted);
            }
            Assert.That((weak.Zone, giant.Zone, ox.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void VraskasFallPoisonsAlsoWhoHasNothingToSacrifice()
        {
            var game = new TestGame(3).Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Vraska's Fall"), "BCC");
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(0).PoisonCounters, game.Player(1).PoisonCounters, game.Player(2).PoisonCounters), Is.EqualTo((ZoneType.Graveyard, 0, 1, 1)));
        }

        [Test]
        public void EzuriHelpsOthersAndOnlyElvesOfThatMoment()
        {
            var game = new TestGame().Main();
            var ezuri = game.Put(0, Real("Ezuri, Renegade Leader"));
            var elf = game.Put(0, Creature(1, 1, "", "Elf"));
            game.GiveMana(0, "GGGGCC");
            game.Use(0, ezuri, "Regenerate", On(elf));
            game.ResolveStack();
            game.Use(0, ezuri, "Elf creatures");
            game.ResolveStack();
            var late = game.Put(0, Creature(1, 1, "", "Elf"));
            Effects(game).Destroy(new[] { elf.InstanceId });
            Assert.That((elf.Zone, elf.IsTapped, Stats(elf), Stats(ezuri), Stats(late)), Is.EqualTo((ZoneType.Battlefield, true, (4, 4), (5, 5), (1, 1))));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == ezuri.InstanceId && a.Targets.Any(t => t == On(ezuri))), Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GodEternalOketraGoesThirdFromTheTopOrToTheBottom(bool isExiled)
        {
            var game = new TestGame().Main();
            var oketra = game.Put(0, Real("God-Eternal Oketra"));
            if (!isExiled) foreach (var card in game.Player(0).Library.Skip(2).ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
            if (isExiled) game.Resolve(0, Instant("Exile target creature."), "G", On(oketra));
            else game.Resolve(0, Instant("Destroy target creature."), "G", On(oketra));
            game.ResolveStack();
            game.Say("Yes");
            AnswerAll(game);
            Assert.That(oketra.Zone, Is.EqualTo(ZoneType.Library));
            game.Resolve(0, Sorcery("Draw two cards."), "G");
            Assert.That(oketra.Zone, Is.EqualTo(ZoneType.Library));
            game.Resolve(0, Sorcery("Draw a card."), "G");
            Assert.That(oketra.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void SurgeConductorSeesArtifactsThatEnterWithIt()
        {
            var game = new TestGame().Main();
            var (conductor, rock, ring) = (game.Put(0, Real("Surge Conductor"), ZoneType.Graveyard), game.Put(0, Artifact("Rock"), ZoneType.Graveyard), game.Put(0, Artifact("Ring"), ZoneType.Graveyard));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Sorcery("Return all artifact cards from your graveyard to the battlefield."), "G");
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Bear"))));
            }
            Assert.That((conductor.Zone, rock.Zone, ring.Zone, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, 3)));
        }

        [Test]
        public void VirtueOfKnowledgeAlsoTriggersLandfallTwiceButNoReplacement()
        {
            var game = new TestGame().Main();
            game.Put(0, RealTwoFacedCards.Real("Virtue of Knowledge"));
            game.Put(0, Enchantment("Whenever a land you control enters, you gain 1 life."));
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            AnswerAll(game);
            var beast = game.Resolve(0, Creature(1, 1, "This creature enters with a +1/+1 counter on it.\nWhen this creature enters, you gain 1 life."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Counters(beast)), Is.EqualTo((44, 1)));
        }

        [Test]
        public void ForsakenMinerReturnsForACrimeAgainstAGraveyard()
        {
            var game = new TestGame().Main();
            var miner = game.Put(0, Real("Forsaken Miner"), ZoneType.Graveyard);
            var (mine, theirs) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard));
            game.GiveMana(0, "B");
            game.Cast(0, Instant("Exile target card from a graveyard."), "G", On(mine));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            game.Cast(0, Instant("Exile target card from a graveyard."), "G", On(theirs));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            AnswerAll(game);
            Assert.That(miner.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void PyrohemiaStaysWhenACreatureDiesInTheEndStep()
        {
            var game = new TestGame().Main();
            var pyrohemia = game.Put(0, Real("Pyrohemia"));
            var bear = game.Put(0, Creature(1, 1));
            game.AdvanceTo(TurnStep.EndStep);
            game.GiveMana(0, "R");
            game.Use(0, pyrohemia, "1 damage");
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(3).Life), Is.EqualTo((ZoneType.Graveyard, 39)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(pyrohemia.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(pyrohemia.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AssembleTheLegionRemembersItsCounters()
        {
            var game = new TestGame().Main(3);
            var legion = game.Put(0, Real("Assemble the Legion"));
            Effects(game).AddCounters(legion.InstanceId, "muster", 3);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Resolve(0, Instant("Destroy target enchantment."), "G", On(legion));
            AnswerAll(game);
            Assert.That((legion.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void StarfieldOfNyxMakesCreaturesThatMustWait()
        {
            var game = new TestGame().Main();
            var starfield = game.Put(0, Real("Starfield of Nyx"));
            var cards = Enumerable.Range(0, 3).Select(i => game.Put(0, MockDecks.Card("Shrine " + i, "{" + (i + 1) + "}", "Enchantment", ""))).ToList();
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            Effects(game).Attach(aura.InstanceId, game.Put(1, Bear).InstanceId);
            Assert.That((starfield.IsCreature, aura.IsCreature), Is.EqualTo((false, false)));
            Assert.That(cards.Select(Stats), Is.EqualTo(new[] { (1, 1), (2, 2), (3, 3) }));
            Assert.That(cards.All(c => c.IsCreature), Is.True);
            Effects(game).Destroy(new[] { cards[0].InstanceId });
            Assert.That((cards[2].IsCreature, cards[2].Zone), Is.EqualTo((false, ZoneType.Battlefield)));
        }

        [Test]
        public void DionusUntapsEachElfOnceOnYourTurn()
        {
            var game = new TestGame().Main();
            var dionus = game.Put(0, Real("Dionus, Elvish Archdruid"));
            var elf = game.Put(0, Creature(1, 1, "Vigilance", "Elf"));
            game.Attack((dionus, At(1)), (elf, At(1)));
            game.ResolveStack();
            Assert.That((dionus.IsTapped, Counters(dionus), Counters(elf)), Is.EqualTo((false, 1, 0)));
            foreach (var i in new[] { 0, 1 })
            {
                game.Resolve(0, Instant("Tap target creature."), "G", On(elf));
                game.ResolveStack();
                Assert.That((elf.IsTapped, Counters(elf)), Is.EqualTo((i == 1, 1)));
            }
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Instant("Tap target creature."), "G", On(dionus));
            game.ResolveStack();
            Assert.That((dionus.IsTapped, Counters(dionus)), Is.EqualTo((true, 1)));
        }

        [Test]
        public void WorldspineWurmCanBeTakenFromTheGraveyardInTime()
        {
            var game = new TestGame().Main();
            var wurm = game.Put(0, Real("Worldspine Wurm"));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(wurm));
            if (game.State.PendingChoice != null) game.Choose(0);
            game.Resolve(0, Instant("Exile target card from a graveyard."), "G", On(wurm));
            AnswerAll(game);
            Assert.That((wurm.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Exile, 3)));
            var second = game.Put(0, Real("Worldspine Wurm"), ZoneType.Hand);
            game.Resolve(0, Sorcery("Discard your hand."), "G");
            AnswerAll(game);
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void ConclaveMentorDoesNotHelpItselfToEnter()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Each creature you control enters with an additional +1/+1 counter on it."));
            var mentor = game.Resolve(0, Real("Conclave Mentor"), "GW");
            var bear = game.Resolve(0, Bear, "GG");
            Assert.That((Counters(mentor), Counters(bear)), Is.EqualTo((1, 2)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(mentor));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void ForceOfDespairDestroysALandThatBecameACreature()
        {
            var game = new TestGame().Main(1);
            var land = game.Put(1, MockDecks.Card("Den", "", "Land", "{T}: Add {G}.\n{G}: This land becomes a 3/3 green Beast creature until end of turn. It's still a land."), ZoneType.Hand);
            var old = game.Put(1, Bear);
            game.Submit(new PlayLand(1, land.InstanceId));
            game.GiveMana(1, "G");
            game.Use(1, land, "becomes");
            game.ResolveStack();
            Assert.That((land.IsCreature, land.Effective.HasType("Land")), Is.EqualTo((true, true)));
            var force = game.Put(0, Real("Force of Despair"), ZoneType.Hand);
            game.Put(0, MockDecks.Creature("Rat", "{B}", "Rat", 1, 1), ZoneType.Hand);
            HandOver(game, 0);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == force.InstanceId));
            AnswerAll(game);
            Assert.That((land.Zone, old.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void EndbringerUntapsOnTheTurnsOfOthersEvenWhenFrozen()
        {
            var game = new TestGame().Main();
            var endbringer = game.Put(0, Real("Endbringer"));
            endbringer.IsTapped = true;
            game.Resolve(1 - 1, Instant("Target creature doesn't untap during its controller's next untap step."), "G", On(endbringer));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(endbringer.IsTapped, Is.False);
            HandOver(game, 0);
            game.Use(0, endbringer, "damage", At(1));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That((endbringer.IsTapped, game.Player(1).Life), Is.EqualTo((false, 39)));
            HandOver(game, 0);
            game.Use(0, endbringer, "damage", At(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 3);
            HandOver(game, 0);
            game.Use(0, endbringer, "damage", At(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(endbringer.IsTapped, Is.True);
        }

        [Test]
        public void RingsightFindsNoColorlessCard()
        {
            var game = new TestGame(new[] { new[] { Artifact("Rock"), Bear, Forest }.Concat(Enumerable.Repeat(Forest, 20)), Enumerable.Repeat(Forest, 20) }).Main();
            foreach (var card in game.Player(0).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
            game.Put(0, MockDecks.Card("Karn", "{1}", "Legendary Artifact Creature — Golem", "", 4, 4));
            game.Put(0, MockDecks.Card("Selvala", "{G}", "Legendary Creature — Elf", "", 2, 4));
            game.Cast(0, Real("Ringsight"), "UBC");
            game.ResolveStack();
            while (game.State.PendingChoice != null && !game.Options.Any(o => o.Contains("Bear"))) game.Choose(0);
            Assert.That(game.Options.Any(o => o.Contains("Rock") || o.Contains("Forest")), Is.False);
        }

        [Test]
        public void OathOfTeferiAllowsTheSameAbilityTwice()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Oath of Teferi"));
            var walker = game.Put(0, Planeswalker(3, "+1: You gain 2 life."));
            foreach (var _ in new[] { 1, 2 })
            {
                game.Use(0, walker, "gain");
                game.ResolveStack();
            }
            Assert.That((walker.GetCounters(CounterType.Loyalty), game.Player(0).Life), Is.EqualTo((5, 44)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == walker.InstanceId), Is.False);
        }

        [Test]
        public void LignifyKeepsCountersAndLaterAbilities()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(5, 5, "Changeling\nFlying\nCreatures you control get +1/+0."));
            Effects(game).AddCounters(beast.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Instant("Target creature gains trample until end of turn."), "G", On(beast));
            game.Resolve(0, Real("Lignify"), "GC", On(beast));
            Assert.That((Stats(beast), beast.HasKeyword(Keyword.Flying), beast.HasKeyword(Keyword.Trample), beast.Effective.HasType("Treefolk"), beast.Effective.HasType("Goblin")), Is.EqualTo(((1, 5), false, false, true, false)));
            game.Resolve(0, Instant("Target creature gets +2/+2 and gains flying until end of turn."), "G", On(beast));
            Assert.That((Stats(beast), beast.HasKeyword(Keyword.Flying)), Is.EqualTo(((3, 7), true)));
        }

        [Test]
        public void SwordOfTheRealmsReturnsTheCardToItsOwner()
        {
            var game = new TestGame().Main();
            var sword = game.Put(0, RealTwoFacedCards.Real("Halvar, God of Battle"));
            Effects(game).MoveCards(new[] { sword.InstanceId }, ZoneType.Hand);
            game.GiveMana(0, "WC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == sword.InstanceId));
            game.ResolveStack();
            Assert.That(sword.Name, Is.EqualTo("Sword of the Realms"));
            var stolen = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(stolen));
            Effects(game).Attach(sword.InstanceId, stolen.InstanceId);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(stolen));
            game.ResolveStack();
            Assert.That(game.Player(1).Hand.Contains(stolen), Is.True);
        }

        [Test]
        public void BlackMagesRodAttachesToOneOfTwoHeroes()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If an effect would create one or more tokens under your control, it creates twice that many of those tokens instead."));
            var entering = game.Put(0, Enchantment("Whenever a creature with power 1 enters, you gain 1 life."));
            var rod = game.Resolve(0, Real("Black Mage's Rod"), "BC");
            AnswerAll(game);
            var heroes = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((heroes.Count, heroes.Count(h => h.Power == 2), heroes.Count(h => h.InstanceId == rod.AttachedToId)), Is.EqualTo((2, 1, 1)));
            Assert.That(entering.Effective.Triggers.Count == 0 || game.Player(0).Life == 42, Is.True);
        }

        [Test]
        public void TheIndomitableIsCastAgainAndAgainForItsCost()
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, Real("The Indomitable"), ZoneType.Graveyard);
            var pirates = Enumerable.Range(0, 3).Select(i => game.Put(0, Creature(1, 1, "", "Pirate"))).ToList();
            game.GiveMana(0, "UUCC");
            game.AssertRejected(new CastSpell(0, ship.InstanceId), "");
            foreach (var pirate in pirates) pirate.IsTapped = true;
            game.Submit(new CastSpell(0, ship.InstanceId));
            game.ResolveStack();
            Assert.That((ship.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
            Effects(game).Destroy(new[] { ship.InstanceId });
            Assert.That(ship.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.GiveMana(0, "UUCC");
            game.Submit(new CastSpell(0, ship.InstanceId));
        }

        [Test]
        public void AlandraLocksInHerBonus()
        {
            var game = new TestGame().Main(1);
            foreach (var card in game.Player(0).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
            game.Resolve(1, Sorcery("Each opponent draws a card."), "G");
            var alandra = game.Put(0, Real("Alandra, Sky Dreamer"));
            HandOver(game, 0);
            game.Resolve(0, Instant("Draw four cards."), "G");
            AnswerAll(game);
            Assert.That((alandra.Power, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((7, 1)));
            HandOver(game, 0);
            game.Resolve(0, Instant("Discard two cards."), "G");
            AnswerAll(game);
            Assert.That(Stats(alandra), Is.EqualTo((7, 9)));
        }

        [Test]
        public void ManglehornDoesNotTapWhatEntersWithIt()
        {
            var game = new TestGame(2).Main();
            var (manglehorn, rock) = (game.Put(0, Real("Manglehorn"), ZoneType.Graveyard), game.Put(1, Artifact("Rock"), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Each player returns all permanent cards from their graveyard to the battlefield."), "G");
            Assert.That((manglehorn.Zone, rock.Zone, rock.IsTapped), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, false)));
            if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            AnswerAll(game, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Resolve(1, Artifact("Ring"), "G").IsTapped, Is.True);
        }

        [Test]
        public void CrimsonWispsReplacesTheColors()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Crimson Wisps"), "R", On(bear));
            Assert.That((string.Concat(bear.Effective.Colors), bear.HasKeyword(Keyword.Haste)), Is.EqualTo(("R", true)));
        }

        [Test]
        public void SaheelisArtifactBecomesAttachedOrNot()
        {
            var game = new TestGame().Main();
            var saheeli = game.Put(0, Real("Saheeli, Sublime Artificer"));
            var (bear, sword) = (game.Put(0, Bear), game.Put(0, Equipment("Equipped creature gets +2/+2.\nEquip {1}")));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            var giant = game.Put(0, Creature(6, 6));
            game.Use(0, saheeli, "becomes a copy", On(sword), On(giant));
            game.ResolveStack();
            Assert.That((Stats(bear), Stats(sword), sword.AttachedToId.HasValue, sword.Effective.HasType("Artifact")), Is.EqualTo(((2, 2), (6, 6), false, true)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((sword.IsCreature, sword.AttachedToId.HasValue), Is.EqualTo((false, false)));
        }

        [Test]
        public void LoadingZoneDoublesEveryKindForEnteringCreatures()
        {
            var game = new TestGame().Main();
            var zone = game.Put(0, Real("Loading Zone"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == zone.InstanceId));
            game.ResolveStack();
            var beast = game.Resolve(0, Creature(1, 1, "This creature enters with two +1/+1 counters on it."), "G");
            Assert.That(Counters(beast), Is.EqualTo(4));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(zone.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void MonarchDrawsAlthoughTheCrownIsGone()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Regal Behemoth"), "GGCCCC");
            game.ResolveStack();
            var cards = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep);
            game.Pass();
            game.Resolve(1, Instant("You become the monarch."), "G");
            game.ResolveStack();
            Assert.That((game.State.MonarchId.Value, game.Player(0).Hand.Count), Is.EqualTo((1, cards + 1)));
        }

        [Test]
        public void CaptivatingVampireTapsNewVampiresAndKeepsWhatItTook()
        {
            var game = new TestGame().Main();
            var vampire = game.Put(0, Real("Captivating Vampire"));
            for (var i = 0; i < 4; i++) game.Resolve(0, Creature(1, 1, "", "Vampire"), "G");
            var bear = game.Put(1, Bear);
            game.Use(0, vampire, "Gain control", On(bear));
            AnswerAll(game);
            Assert.That((bear.ControllerId, Stats(bear), bear.Effective.HasType("Bear"), bear.Effective.HasType("Vampire")), Is.EqualTo((0, (3, 3), true, true)));
            Effects(game).Destroy(new[] { vampire.InstanceId });
            Assert.That((bear.ControllerId, Stats(bear), bear.Effective.HasType("Vampire")), Is.EqualTo((0, (2, 2), true)));
        }
    }
}

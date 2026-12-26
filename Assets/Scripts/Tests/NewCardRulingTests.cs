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
    /// <summary>What the official rulings say about the cards ranked 3,501 to 7,000 that were finished in version 0.14.0.</summary>
    public sealed class NewCardRulingTests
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

        [Test]
        public void MasterOfCrueltiesAttacksAPlayer()
        {
            foreach (var life in new[] { 40, 1 })
            {
                var game = new TestGame().Main();
                var master = game.Put(0, Real("Master of Cruelties"));
                var walker = game.Put(1, Planeswalker(5));
                Effects(game).ChangeLife(1, life - 40);
                game.Fight(master, life == 40 ? At(1) : On(walker));
                Finish(game);
                game.AdvanceTo(TurnStep.EndOfCombat);
                Assert.That((game.Player(1).Life, walker.Loyalty), Is.EqualTo(life == 40 ? (1, 5) : (1, 4)));
            }
        }

        [Test]
        public void MardusTokensAttackEachOpponent()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "Whenever this creature attacks, you gain 1 life.\nWhen this creature enters, you gain 10 life."));
            var orc = game.Cast(0, Real("Mardu Siegebreaker"), "RWBC");
            Finish(game, bear.Name);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Attack((orc, At(1)));
            Finish(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, game.Player(0).Life, tokens.All(t => t.IsTapped)), Is.EqualTo((3, 70, true)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Enumerable.Range(1, 3).Select(p => game.Player(p).Life), Is.EqualTo(new[] { 34, 38, 38 }));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsToken), bear.Zone), Is.EqualTo((0, ZoneType.Exile)));
            Kill(game, orc);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void MardusExiledArtifactDoesNotAttack()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, Artifact("Stone"));
            game.Resolve(0, Sorcery("Target artifact becomes a 3/3 artifact creature until end of turn."), "G", On(stone));
            var orc = game.Cast(0, Real("Mardu Siegebreaker"), "RWBC");
            Finish(game, "Stone");
            game.Attack((orc, At(1)));
            Finish(game);
            var tokens = game.Named(0, "Stone");
            Assert.That((tokens.Count, tokens.All(t => t.IsTapped), tokens.Any(t => IsAttacking(game, t))), Is.EqualTo((3, true, false)));
        }

        [Test]
        public void AngelOfSerenityLeavesFirst()
        {
            foreach (var leavesFirst in new[] { true, false })
            {
                var game = new TestGame().Main();
                var (foe, dead, own) = (game.Put(1, Bear), game.Put(2, Bear, ZoneType.Graveyard), game.Put(0, Creature(1, 1)));
                var angel = game.Cast(0, Real("Angel of Serenity"), "WWWCCCC");
                while (game.State.PendingChoice == null) game.Pass();
                for (var i = 0; i < 3; i++) game.Say(new[] { foe, dead, own }[i].Name);
                if (leavesFirst) Effects(game).Destroy(new[] { angel.InstanceId });
                Finish(game);
                if (!leavesFirst) Kill(game, angel);
                var zone = leavesFirst ? ZoneType.Exile : ZoneType.Hand;
                Assert.That((foe.Zone, dead.Zone, own.Zone), Is.EqualTo((zone, zone, zone)));
            }
        }

        [Test]
        public void ChampionsAndTheBeheldElf()
        {
            foreach (var isCountered in new[] { true, false })
            {
                var game = new TestGame().Main();
                var elf = game.Put(0, Named("Scout", 1, 1, "Elf"));
                var champions = game.Put(0, Real("Champions of the Perfect"), ZoneType.Hand);
                game.GiveMana(0, "GCCC");
                game.Submit(new CastSpell(0, champions.InstanceId));
                if (game.State.PendingChoice != null) game.Say("Scout");
                Assert.That(elf.Zone, Is.EqualTo(ZoneType.Exile));
                if (isCountered)
                {
                    HandOver(game, 1);
                    game.Cast(1, Instant("Counter target spell."), "G", On(champions));
                }
                Finish(game);
                if (!isCountered) Kill(game, champions);
                Assert.That((champions.Zone, elf.Zone), Is.EqualTo((ZoneType.Graveyard, isCountered ? ZoneType.Exile : ZoneType.Hand)));
            }
        }

        [Test]
        public void WiseMothmanCountsOneMill()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Wise Mothman"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(0, Creature(2, 2))).ToList();
            foreach (var player in new[] { 1, 2 }) game.PutOnTop(player, Bear);
            game.Resolve(0, Sorcery("Each player mills two cards."), "G");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Sum(Counters), Is.EqualTo(2));
        }

        [Test]
        public void JeganthaPaysNoGenericMana()
        {
            var game = new TestGame().Main();
            var elk = game.Put(0, Real("Jegantha, the Wellspring"));
            var (plain, colored) = (game.Put(0, Sorcery("You gain 1 life.", "{1}{G}"), ZoneType.Hand), game.Put(0, Sorcery("You gain 1 life.", "{G}{W}{2/U}"), ZoneType.Hand));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == elk.InstanceId));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(a => a.CardId).Distinct(), Is.EqualTo(new[] { colored.InstanceId }));
            Assert.That(plain.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void PhyresisOutbreakIsFixed()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Creature(5, 5)), game.Put(2, Creature(5, 5)));
            Effects(game).AddPoison(2, 2);
            game.Resolve(0, Real("Phyresis Outbreak"), "BCC");
            Finish(game);
            Effects(game).AddPoison(1, 3);
            Assert.That((Stats(one), Stats(two)), Is.EqualTo(((4, 4), (2, 2))));
        }

        [Test]
        public void YesManGoesToAnOpponent()
        {
            var game = new TestGame().Main();
            var robot = game.Put(0, Real("Yes Man, Personal Securitron"));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, robot, "Target opponent", At(2));
            Finish(game);
            Assert.That((robot.ControllerId, robot.GetCounters("quest"), game.Player(0).Hand.Count - hand), Is.EqualTo((2, 1, 2)));
            Kill(game, robot);
            Assert.That((game.Named(0, "Soldier").Count, game.Named(2, "Soldier").Count), Is.EqualTo((1, 0)));
        }

        [Test]
        public void DiluvianPrimordialCastsOneOfEach()
        {
            var game = new TestGame().Main();
            var spells = Enumerable.Range(1, 3).Select(p => game.Put(p, Sorcery("You gain " + p + " life."), ZoneType.Graveyard)).ToList();
            var second = game.Put(1, Sorcery("You gain 20 life."), ZoneType.Graveyard);
            game.Cast(0, Real("Diluvian Primordial"), "UUCCCCC");
            Finish(game);
            Assert.That((game.Player(0).Life, spells.All(s => s.Zone == ZoneType.Exile), second.Zone), Is.EqualTo((46, true, ZoneType.Graveyard)));
        }

        [Test]
        public void NilsTaxesEveryCounter()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Nils, Discipline Enforcer"));
            var (marked, clean) = (game.Put(1, Creature(2, 2)), game.Put(1, Creature(2, 2)));
            Effects(game).AddCounters(marked.InstanceId, "+1/+1", 1);
            Effects(game).AddCounters(marked.InstanceId, "charge", 1);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(marked.InstanceId, At(0)), new AttackDeclaration(clean.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(marked.InstanceId, At(2)), new AttackDeclaration(clean.InstanceId, At(0))));
            Assert.That((IsAttacking(game, marked), IsAttacking(game, clean)), Is.EqualTo((true, true)));
        }

        [Test]
        public void EchoingAssaultOnEveryAttackedPlayer()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Echoing Assault"));
            var (a, b) = (game.Put(0, Creature(5, 5)), game.Put(0, Creature(4, 4)));
            game.Attack((a, At(1)), (b, At(2)));
            Finish(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(t => t.Power == 1 && IsAttacking(game, t) && t.HasKeyword(Keyword.Menace)), a.HasKeyword(Keyword.Menace)), Is.EqualTo((2, true, false)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Enumerable.Range(1, 3).Select(p => game.Player(p).Life), Is.EqualTo(new[] { 34, 35, 40 }));
        }

        [Test]
        public void MaddeningHexKeepsTheOnlyOpponent()
        {
            foreach (var players in new[] { 2, 3 })
            {
                var game = new TestGame(players).Main(1);
                var hex = game.Put(0, Real("Maddening Hex"));
                Effects(game).AttachToPlayer(hex.InstanceId, 1);
                game.Cast(1, Sorcery("You gain 10 life."), "G");
                Finish(game);
                Assert.That(game.Player(1).Life, Is.InRange(44, 49));
                Assert.That(hex.AttachedToPlayerId.Value, Is.EqualTo(players == 2 ? 1 : 2));
            }
        }

        [Test]
        public void StunCountersThatStay()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 3));
            var own = game.Put(0, Creature(2, 2));
            game.Cast(0, Real("Fear of Sleep Paralysis"), "UCCCCC");
            Finish(game, bear.Name);
            foreach (var card in new[] { own, bear }) { Effects(game).SetTapped(card.InstanceId, true); Effects(game).AddCounters(card.InstanceId, "stun", 1); }
            var number = bear.GetCounters("stun");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((bear.IsTapped, bear.GetCounters("stun"), own.GetCounters("stun")), Is.EqualTo((true, number, 0)));
        }

        [Test]
        public void AnotherRoundRepeats()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "When this creature enters, you gain 1 life."));
            var spell = game.Put(0, Real("Another Round"), ZoneType.Hand);
            game.GiveMana(0, "WCCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            Finish(game, bear.Name);
            Assert.That((game.Player(0).Life, bear.Zone), Is.EqualTo((43, ZoneType.Battlefield)));
        }

        [Test]
        public void FirionCopiesEquipment()
        {
            var game = new TestGame().Main();
            var firion = game.Put(0, Real("Firion, Wild Rose Warrior"));
            var sword = game.Cast(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {3}"), "C");
            Finish(game);
            var token = game.Named(0, "Sword").Single(c => c.IsToken);
            Assert.That((CanUse(game, token), CanUse(game, sword)), Is.EqualTo((false, false)));
            game.GiveMana(0, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Select(a => a.CardId).Distinct(), Is.EqualTo(new[] { token.InstanceId }));
            game.Use(0, token, "quip", On(firion));
            Finish(game);
            Assert.That((firion.Power, firion.HasKeyword(Keyword.Haste)), Is.EqualTo((5, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Sword").Count, Is.EqualTo(1));
        }

        [Test]
        public void NissaIsGoneBeforeHerTokenComes()
        {
            var game = new TestGame().Main();
            var nissa = game.Put(0, Real("Nissa, Ascended Animist"));
            var loyalty = nissa.Loyalty;
            game.Use(0, nissa, "Create an X/X");
            Effects(game).Destroy(new[] { nissa.InstanceId });
            Finish(game);
            Assert.That(Stats(game.Named(0, "Phyrexian Horror").Single()), Is.EqualTo((loyalty + 1, loyalty + 1)));
        }

        [Test]
        public void ReinsOfPowerExchangesAll()
        {
            var game = new TestGame().Main();
            var (own, foe, other) = (game.Put(0, Creature(1, 1)), game.Put(1, Creature(2, 2)), game.Put(2, Creature(3, 3)));
            foreach (var card in new[] { own, foe, other }) Effects(game).SetTapped(card.InstanceId, true);
            game.Resolve(0, Real("Reins of Power"), "UUCC", At(1));
            Finish(game);
            Assert.That((own.ControllerId, foe.ControllerId, other.ControllerId, foe.IsTapped, other.IsTapped, own.HasKeyword(Keyword.Haste), other.HasKeyword(Keyword.Haste)), Is.EqualTo((1, 0, 2, false, true, true, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((own.ControllerId, foe.ControllerId), Is.EqualTo((0, 1)));
        }

        [Test]
        public void CactusPreserveAsksTheCommander()
        {
            var game = new TestGame().Main();
            var cactus = game.Put(0, Real("Cactus Preserve"));
            game.Put(0, MockDecks.Card("Chief", "{3}{R}{R}", "Legendary Creature — Goblin", "", 2, 2), ZoneType.Command, isCommander: true);
            game.Put(0, MockDecks.Card("Spire", "", "Land", "{T}, Pay 1 life: Add {U}. Activate only if you control an artifact."));
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == cactus.InstanceId).Select(a => a.Describe(game.State)).ToList();
            Assert.That(offers.Any(o => o.Contains("{U}")), Is.True, string.Join(" | ", offers));
            game.GiveMana(0, "CCC");
            game.Use(0, cactus, "{3}");
            Finish(game);
            Assert.That((Stats(cactus), cactus.HasKeyword(Keyword.Reach), cactus.Effective.HasType("Land")), Is.EqualTo(((5, 5), true, true)));
        }

        [Test]
        public void ElementalistsPalettePaysOnlyForX()
        {
            var game = new TestGame().Main();
            var palette = game.Put(0, Real("Elementalist's Palette"));
            Effects(game).AddCounters(palette.InstanceId, "charge", 4);
            var (plain, big) = (game.Put(0, Sorcery("You gain 1 life.", "{2}"), ZoneType.Hand), game.Put(0, Sorcery("You gain X life.", "{X}{X}{2}"), ZoneType.Hand));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == palette.InstanceId && a.Describe(game.State).Contains("{C}{C}")));
            game.AssertRejected(new CastSpell(0, plain.InstanceId), "");
            game.Submit(new CastSpell(0, big.InstanceId, x: 1));
            Finish(game);
            Assert.That((game.Player(0).Life, palette.GetCounters("charge")), Is.EqualTo((41, 6)));
        }

        [Test]
        public void SorcererClassDealsWithACounteredSpell()
        {
            var game = new TestGame().Main();
            var sorcerer = game.Put(0, Real("Sorcerer Class"));
            Effects(game).SetClassLevel(sorcerer.InstanceId, 3);
            var spell = game.Cast(0, Sorcery("You gain 1 life."), "G");
            game.Cast(0, Instant("Counter target spell."), "G", On(spell));
            Finish(game);
            Assert.That((spell.Zone, game.Player(1).Life, game.Player(3).Life, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 36, 36, 40)));
        }

        [Test]
        public void PalaceJailerWaitsForANewMonarch()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            Effects(game).BecomeMonarch(2);
            var jailer = game.Cast(0, Real("Palace Jailer"), "WWCC");
            while (game.State.PendingChoice == null) game.Pass();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("monarch"))));
            while (foe.Zone == ZoneType.Battlefield) game.Pass();
            Assert.That(game.State.MonarchId.Value, Is.EqualTo(2), "It was exiled while an opponent already was the monarch.");
            Finish(game);
            Assert.That((game.State.MonarchId.Value, foe.Zone), Is.EqualTo((0, ZoneType.Exile)));
            Kill(game, jailer);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Exile));
            Effects(game).BecomeMonarch(3);
            Finish(game);
            Assert.That((foe.Zone, foe.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void UnsettledMarinerForEachTarget()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Real("Unsettled Mariner")), game.Put(1, Creature(2, 2)));
            var spell = game.Cast(0, Instant("Tap two target creatures."), "G", On(one), On(two));
            game.GiveMana(0, "C");
            Finish(game);
            Assert.That((one.IsTapped, two.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((false, false, 0)));
            game.Cast(0, Instant("Tap two target creatures."), "G", On(one), On(two));
            game.GiveMana(0, "CC");
            Finish(game);
            Assert.That((one.IsTapped, two.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((true, true, 0)));
        }

        [Test]
        public void VesuvanDuplimancyRemembersTheTarget()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vesuvan Duplimancy"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Elf", "", 3, 3));
            game.Cast(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(hero));
            Effects(game).Destroy(new[] { hero.InstanceId });
            Finish(game);
            var token = game.Named(0, "Hero").Single();
            Assert.That((Stats(token), token.Effective.HasType("Legendary")), Is.EqualTo(((3, 3), false)));
            game.Resolve(0, Instant("Create a token that's a copy of target creature."), "G", On(token));
            Finish(game);
            Assert.That(game.Named(0, "Hero").Count, Is.EqualTo(3), "The copies of the copy are not legendary either.");
        }

        [Test]
        public void ManaEchoesCountsCreaturesNotTypes()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mana Echoes"));
            for (var i = 0; i < 4; i++) game.Put(0, Creature(1, 1, "", i < 2 ? "Human" : "Human Warrior"));
            game.Put(1, Creature(1, 1, "", "Human"));
            game.Cast(0, Creature(1, 1, "", "Human Warrior"), "G");
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(5));
        }

        [Test]
        public void MycosynthReachesOtherPlaces()
        {
            var game = new TestGame().Main();
            var mycosynth = game.Put(0, Real("Encroaching Mycosynth"));
            game.Put(0, Enchantment("Whenever you cast an artifact spell, you gain 1 life."));
            var (hand, dead, sorcery, land, foe) = (game.Put(0, Bear, ZoneType.Hand), game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Sorcery("You gain 5 life."), ZoneType.Graveyard), game.Put(0, Forest), game.Put(1, Bear, ZoneType.Graveyard));
            game.Resolve(0, Bear, "GC");
            Finish(game);
            Assert.That((game.Player(0).Life, land.Effective.HasType("Artifact"), game.Named(0, "Bear").Single().Effective.HasType("Artifact")), Is.EqualTo((41, false, true)));
            game.Cast(0, Sorcery("Return target artifact card from your graveyard to your hand."), "G", On(dead));
            Finish(game);
            Assert.That(dead.Zone, Is.EqualTo(ZoneType.Hand));
            game.Put(0, Sorcery("Return target artifact card from your graveyard to your hand."), ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(), Is.False);
            Assert.That((hand.Zone, foe.Zone, mycosynth.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void NehebKeepsHisMana()
        {
            var game = new TestGame().Main();
            var neheb = game.Put(0, Real("Neheb, Dreadhorde Champion"));
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Hand);
            game.Fight(neheb, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Discard");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Graveyard.Count, game.Player(0).ManaPool.Total, game.Player(0).Hand.Count), Is.EqualTo((3, 3, 3)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void IndulgentTormentorOffersOnlyWhatIsPossible()
        {
            var game = new TestGame(2).Main(1);
            game.Put(0, Real("Indulgent Tormentor"));
            Effects(game).ChangeLife(1, -38);
            var hand = game.Player(0).Hand.Count;
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(1).Life), Is.EqualTo((2, 2)));
        }

        [Test]
        public void TymnaInEveryPostcombatMain()
        {
            var game = new TestGame().Main();
            var tymna = game.Put(0, Real("Tymna the Weaver"));
            var bear = game.Put(0, Creature(2, 2));
            game.Resolve(0, Sorcery("After this main phase, there is an additional combat phase followed by an additional main phase."), "G");
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            game.Attack((tymna, At(1)), (bear, At(2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((2, 40)));
        }

        [Test]
        public void SlipperyBogbonderMovesCounters()
        {
            var game = new TestGame().Main();
            var (a, b, foe) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(2, 2)), game.Put(1, Creature(3, 3)));
            Effects(game).AddCounters(a.InstanceId, "+1/+1", 2);
            Effects(game).AddCounters(b.InstanceId, "shield", 1);
            game.Cast(0, Real("Slippery Bogbonder"), "GCCC");
            Finish(game, foe.Name, "Move");
            Assert.That((foe.GetCounters("hexproof"), Counters(foe) + foe.GetCounters("shield") + Counters(a) + b.GetCounters("shield")), Is.EqualTo((1, 3)));
        }

        [Test]
        public void ElderBrainKeepsTheHand()
        {
            var game = new TestGame().Main();
            var brain = game.Put(0, Real("Elder Brain"));
            EmptyHand(game, 1);
            var (land, spell) = (game.Put(1, Forest, ZoneType.Hand), game.Put(1, Sorcery("You gain 3 life.", "{W}{W}"), ZoneType.Hand));
            game.Attack((brain, At(1)));
            Finish(game);
            Assert.That((game.Player(1).Hand.Count, land.Zone), Is.EqualTo((2, ZoneType.Exile)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Kill(game, brain);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Single(a => a.CardId == land.InstanceId));
            game.GiveMana(0, "GB");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, spell.Zone, land.ControllerId), Is.EqualTo((43, ZoneType.Graveyard, 0)));
        }

        [Test]
        public void TezzeretHelpsTheFirstAbilityOnly()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tezzeret, Betrayer of Flesh"));
            var (rock, tool) = (game.Put(0, MockDecks.Card("Rock", "{1}", "Artifact", "{T}: Add {G}.")), game.Put(0, MockDecks.Card("Tool", "{1}", "Artifact", "{2}: You gain 1 life.")));
            Assert.That(CanUse(game, tool), Is.True);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == rock.InstanceId));
            Assert.That(CanUse(game, tool), Is.False, "The mana ability was the first one.");
        }

        [Test]
        public void AssaultSuitForbidsTheSacrifice()
        {
            var game = new TestGame().Main(3);
            var (bear, other, suit) = (game.Put(0, Creature(2, 2)), game.Put(1, Creature(1, 1)), game.Put(0, Real("Assault Suit")));
            Effects(game).Attach(suit.InstanceId, bear.InstanceId);
            game.Resolve(3, Sorcery("Each player sacrifices a creature of their choice."), "G");
            Finish(game);
            Assert.That((bear.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((bear.ControllerId, Stats(bear), bear.HasKeyword(Keyword.Haste), suit.ControllerId), Is.EqualTo((1, (4, 4), true, 0)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
            GoTo(game, TurnStep.PrecombatMain, 2);
            GoTo(game, TurnStep.EndStep, 2);
            Assert.That(bear.ControllerId, Is.EqualTo(2));
        }

        [Test]
        public void TwoAlmsCollectors()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Alms Collector"));
            game.Put(2, Real("Alms Collector"));
            var hands = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count).ToList();
            game.Resolve(0, Sorcery("Draw three cards."), "G");
            Finish(game);
            var drawn = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count - hands[p]).ToList();
            Assert.That((drawn[0], drawn[1] + drawn[2], drawn[3]), Is.EqualTo((1, 1, 0)));
            game.Resolve(0, Sorcery("Each player draws two cards."), "G");
            Finish(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count - hands[p] - drawn[p]).Sum(), Is.EqualTo(8), "Each of the four draws of two became one card for two players.");
        }

        [Test]
        public void ValeforTakesTheMostExpensive()
        {
            var game = new TestGame().Main();
            var (cheap, large, own) = (game.Put(1, MockDecks.Creature("Cheap", "{G}", "Elf", 9, 9)), game.Put(1, MockDecks.Creature("Large", "{4}{G}", "Elf", 1, 1)), game.Put(0, MockDecks.Creature("Own", "{4}{G}", "Elf", 1, 1)));
            game.Cast(0, Real("Summon: Valefor"), "UCCCC");
            Finish(game);
            Assert.That((cheap.Zone, large.Zone, own.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void ZurKeepsTheEnchantmentACreature()
        {
            var game = new TestGame().Main();
            var zur = game.Put(0, Real("Zur, Eternal Schemer"));
            var rune = game.Put(0, MockDecks.Card("Rune", "{X}{2}{G}", "Enchantment", "You have no maximum hand size."));
            game.GiveMana(0, "WC");
            game.Use(0, zur, "{1}{W}", On(rune));
            Finish(game);
            Assert.That((Stats(rune), rune.HasKeyword(Keyword.Lifelink), rune.HasKeyword(Keyword.Hexproof)), Is.EqualTo(((3, 3), true, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Kill(game, zur);
            Assert.That((Stats(rune), rune.HasKeyword(Keyword.Lifelink)), Is.EqualTo(((3, 3), false)));
        }

        [Test]
        public void BiotransferenceMeetsWhatEntersTapped()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Biotransference"));
            game.Put(1, Enchantment("Artifacts enter tapped."));
            var bear = game.Cast(0, Bear, "GC");
            Finish(game);
            Assert.That((bear.IsTapped, game.Player(0).Life, game.Named(0, "Necron Warrior").Count), Is.EqualTo((true, 39, 1)));
        }

        [Test]
        public void ConsumingTideCountsHandsAtTheEnd()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 1, 2 }) for (var i = 0; i < player + 1; i++) game.Put(player, Artifact("Stone " + i));
            EmptyHand(game, 0);
            EmptyHand(game, 2);
            EmptyHand(game, 3);
            game.Resolve(0, Real("Consuming Tide"), "UUCC");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Battlefield.Count, game.Player(2).Battlefield.Count, game.Player(2).Hand.Count), Is.EqualTo((2, 1, 1, 2)));
        }

        [Test]
        public void SpiritDragonsNeedFiveDragons()
        {
            foreach (var number in new[] { 4, 5 })
            {
                var game = new TestGame().Main(3);
                game.Put(0, Real("Call the Spirit Dragons"));
                var costs = number == 5 ? new[] { "{W}", "{U}", "{B}", "{R}", "{G}" } : new[] { "{W}{U}", "{B}", "{R}", "{G}" };
                foreach (var cost in costs) game.Put(0, MockDecks.Card("Dragon " + cost, cost, "Creature — Dragon", "", 4, 4));
                GoTo(game, TurnStep.PrecombatMain, 0);
                Assert.That(game.State.IsGameOver, Is.EqualTo(number == 5));
                if (number == 4) Assert.That(game.Player(0).Battlefield.Sum(Counters), Is.EqualTo(5));
            }
        }

        [Test]
        public void SnortHurtsWhoDiscardsNothing()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            game.Resolve(0, Real("Snort"), "RCCC");
            Finish(game, "Discard", "Yes");
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Life, game.Player(2).Life, game.Player(0).Life), Is.EqualTo((5, 35, 35, 40)));
        }

        [Test]
        public void DescendantsFuryComparesTheSacrificedCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Descendants' Fury"));
            var bear = game.Put(0, Creature(2, 2, "", "Bear"));
            game.Resolve(0, Sorcery("Target creature becomes an Elf until end of turn."), "G", On(bear));
            var elf = game.PutOnTop(0, Named("Scout", 1, 1, "Elf"));
            game.PutOnTop(0, Bear);
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Finish(game, "Sacrifice");
            Assert.That((bear.Zone, elf.Zone, game.Named(0, "Bear").Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 0)));
        }

        [Test]
        public void KnollspineDragonCountsDamageOnly()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Instant("~ deals 4 damage to target player."), "G", At(1));
            game.Resolve(0, Instant("Target player loses 3 life."), "G", At(1));
            game.Resolve(0, Instant("Target player gains 9 life."), "G", At(1));
            var card = game.Cast(0, Real("Knollspine Dragon"), "RRCCCCC");
            Finish(game, "P1", "Discard");
            Assert.That((card.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 4)));
        }

        [Test]
        public void LozhanSeesTheAdventure()
        {
            foreach (var face in new[] { 0, 1 })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Lozhan, Dragons' Legacy"));
                var card = game.Put(0, Two("Bonecrusher Giant"), ZoneType.Hand);
                game.GiveMana(0, "RCC");
                game.Submit(face == 0 ? new CastSpell(0, card.InstanceId) : new CastSpell(0, card.InstanceId, 1, new[] { At(1) }));
                Finish(game, "P2");
                Assert.That((game.Player(2).Life, game.Player(1).Life), Is.EqualTo(face == 0 ? (40, 40) : (38, 38)));
            }
        }

        [Test]
        public void FireballAmongLegalTargetsOnly()
        {
            var game = new TestGame().Main();
            var foes = Enumerable.Range(0, 3).Select(i => game.Put(1, Named("Foe " + i, 1, 4))).ToList();
            var fireball = game.Put(0, Real("Fireball"), ZoneType.Hand);
            game.GiveMana(0, "RCCCCCC");
            game.AssertRejected(new CastSpell(0, fireball.InstanceId, 0, foes.Select(On).ToArray(), x: 5), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, fireball.InstanceId, 0, foes.Select(On).ToArray(), x: 5));
            Effects(game).Destroy(new[] { foes[0].InstanceId });
            Finish(game);
            Assert.That((foes[1].DamageMarked, foes[2].DamageMarked, game.Player(0).ManaPool.Total), Is.EqualTo((2, 2, 0)));
        }

        [Test]
        public void FireballWithoutTargets()
        {
            var game = new TestGame().Main();
            var fireball = game.Put(0, Real("Fireball"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, fireball.InstanceId, x: 2));
            Finish(game);
            Assert.That((fireball.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [Test]
        public void MasterChefWhenAllEnterTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Master Chef"));
            var commander = game.Put(0, MockDecks.Card("Boss", "{G}", "Legendary Creature — Elf", "", 3, 3), ZoneType.Graveyard, true);
            var other = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That((Counters(commander), Counters(other)), Is.EqualTo((1, 0)));
            var later = game.Cast(0, Bear, "GC");
            Finish(game);
            Assert.That(Counters(later), Is.EqualTo(1));
        }

        [Test]
        public void YorionTakesOwnCardsOnly()
        {
            var game = new TestGame().Main();
            var (own, stolen, land, aura) = (game.Put(0, Bear), game.Put(1, Creature(3, 3)), game.Put(0, Forest), game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")));
            Effects(game).Attach(aura.InstanceId, own.InstanceId);
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(stolen));
            Effects(game).AddCounters(own.InstanceId, "+1/+1", 2);
            game.Cast(0, Real("Yorion, Sky Nomad"), "WWCCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains(stolen.Name) || o.Contains("Forest")), Is.False);
            game.Say("Bear");
            Finish(game, "Done", "No more", "Stop");
            Assert.That((own.Zone, aura.Zone, stolen.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That((own.Zone, Counters(own)), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void StrixhavenStadiumWithTwoVictims()
        {
            var game = new TestGame().Main();
            var stadium = game.Put(0, Real("Strixhaven Stadium"));
            Effects(game).AddCounters(stadium.InstanceId, "point", 9);
            var (a, b) = (game.Put(0, Creature(2, 2)), game.Put(0, Creature(2, 2)));
            game.Attack((a, At(1)), (b, At(2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.State.LivingPlayers.Count(), stadium.GetCounters("point")), Is.EqualTo((3, 1)));
            GoTo(game, TurnStep.PrecombatMain, 3);
            var foe = game.Put(3, Creature(2, 2));
            game.Attack((foe, At(0)));
            GoTo(game, TurnStep.PostcombatMain, 3);
            Assert.That(stadium.GetCounters("point"), Is.Zero);
        }

        [Test]
        public void BonusRoundCopiesACounteredSpellForItsCaster()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Bonus Round"), "RRC");
            Finish(game);
            HandOver(game, 1);
            var spell = game.Put(1, Instant("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(1, "GCCC");
            game.Submit(new CastSpell(1, spell.InstanceId, x: 3));
            Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((43, 40)));
        }

        [Test]
        public void HojoCountsAbilitiesWithTargetsOnly()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Professor Hojo"));
            var (bear, tool, sword) = (game.Put(0, Bear), game.Put(0, Permanent("Artifact", "{1}: You gain 1 life.")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {2}")));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "G");
            game.Use(0, tool, "gain 1 life");
            Finish(game);
            game.Use(0, sword, "Equip", On(bear));
            Finish(game);
            Assert.That((sword.AttachedToId.Value, game.Player(0).Hand.Count - hand), Is.EqualTo((bear.InstanceId, 1)));
            Assert.That(CanUse(game, sword), Is.False, "Only the first one is cheaper.");
        }

        [Test]
        public void FelisaCountsAllKindsOfCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Felisa, Fang of Silverquill"));
            var (bear, plain) = (game.Put(0, Bear), game.Put(0, Creature(1, 1)));
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 2);
            Effects(game).AddCounters(bear.InstanceId, "shadow", 1);
            Effects(game).Sacrifice(new[] { bear.InstanceId, plain.InstanceId });
            Finish(game);
            Assert.That((game.Named(0, "Inkling").Count, game.Named(0, "Inkling").All(c => c.IsTapped)), Is.EqualTo((3, true)));
        }

        [Test]
        public void NellyBorcaGoadsAllSuspects()
        {
            var game = new TestGame().Main();
            var nelly = game.Put(0, Real("Nelly Borca, Impulsive Accuser"));
            var (old, fresh, foe) = (game.Put(1, Creature(2, 2)), game.Put(2, Creature(3, 3)), game.Put(3, Creature(1, 1)));
            game.Resolve(0, Sorcery("Suspect target creature."), "G", On(old));
            game.Attack((nelly, At(1)));
            Finish(game, fresh.Name);
            Assert.That((old.HasKeyword(Keyword.Menace), fresh.HasKeyword(Keyword.Menace), foe.HasKeyword(Keyword.Menace)), Is.EqualTo((true, true, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1), "");
            var hands = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count).ToList();
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(old.InstanceId, At(2))));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count - hands[p]).ToList(), Is.EqualTo(new[] { 1, 1, 0, 0 }));
        }

        [Test]
        public void DampingSphereCountsEarlierSpells()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.Cast(0, Real("Damping Sphere"), "CC");
            Finish(game);
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game);
            var land = game.Put(1, Permanent("Land", "{T}: Add {G}{G}{G}.", ""));
            HandOver(game, 1);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Single(a => a.CardId == land.InstanceId));
            Assert.That((game.Player(1).ManaPool.Total, game.Player(1).ManaPool[ManaType.C]), Is.EqualTo((1, 1)));
        }

        [Test]
        public void SylvanOfferingForTwoOpponents()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Sylvan Offering"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("P1", "P2");
            Finish(game);
            Assert.That((game.Named(1, "Treefolk").Count, game.Named(2, "Treefolk").Count, game.Named(1, "Elf Warrior").Count, game.Named(2, "Elf Warrior").Count, game.Player(0).Battlefield.Count), Is.EqualTo((1, 0, 0, 3, 4)));
        }

        [Test]
        public void UlalekCopiesEverythingOnTheStack()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ulalek, Fused Atrocity"));
            game.Put(0, Enchantment("Whenever you cast a colorless spell, you gain 1 life."));
            game.Cast(0, Instant("You gain 10 life."), "G");
            var eldrazi = game.Cast(0, MockDecks.Card("Spawnling", "{1}", "Creature — Eldrazi", "Flash\nWhen you cast this spell, draw a card.", 1, 1), "C");
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "CC");
            Finish(game, "Ulalek", "Pay", "Yes");
            Assert.That((game.Named(0, "Spawnling").Count, eldrazi.Zone), Is.EqualTo((2, ZoneType.Battlefield)));
            Assert.That((game.Player(0).Life - 60) / 1, Is.InRange(1, 2), "The instant twice, and the trigger once or twice.");
            Assert.That(game.Player(0).Hand.Count - hand, Is.InRange(1, 2));
        }

        [Test]
        public void BringerOfTheLastGiftLeavesTheSacrificed()
        {
            foreach (var isCast in new[] { true, false })
            {
                var game = new TestGame().Main();
                var (dead, alive, foe) = (game.Put(1, Bear, ZoneType.Graveyard), game.Put(1, Creature(3, 3)), game.Put(2, Creature(4, 4)));
                var bringer = game.Put(0, Real("Bringer of the Last Gift"), isCast ? ZoneType.Hand : ZoneType.Graveyard);
                if (isCast)
                {
                    game.GiveMana(0, "BBCCCCCC");
                    game.Submit(new CastSpell(0, bringer.InstanceId));
                }
                else game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
                Finish(game);
                Assert.That((bringer.Zone, dead.Zone, alive.Zone, foe.Zone), Is.EqualTo(isCast
                    ? (ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)
                    : (ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void PaladinClassWithOneAttacker()
        {
            var game = new TestGame().Main();
            var paladin = game.Put(0, Real("Paladin Class"));
            Effects(game).SetClassLevel(paladin.InstanceId, 3);
            var (a, b) = (game.Put(0, Creature(2, 2)), game.Put(0, Creature(1, 1)));
            game.Attack((a, At(1)));
            Finish(game);
            Assert.That((Stats(a), a.HasKeyword(Keyword.DoubleStrike), Stats(b)), Is.EqualTo(((3, 3), true, (2, 2))));
            HandOver(game, 1);
            var spell = game.Put(1, Instant("You gain 1 life."), ZoneType.Hand);
            game.GiveMana(1, "G");
            game.AssertRejected(new CastSpell(1, spell.InstanceId), "");
            game.GiveMana(1, "C");
            game.Submit(new CastSpell(1, spell.InstanceId));
        }

        [Test]
        public void TheaterOfHorrorsNeedsALossThisTurn()
        {
            var game = new TestGame().Main(3);
            var theater = game.Put(0, Real("Theater of Horrors"));
            var card = game.PutOnTop(0, Forest);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
            bool CanPlay() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId);
            Assert.That(CanPlay(), Is.False);
            game.GiveMana(0, "RCCC");
            game.Use(0, theater, "1 damage", At(2));
            Finish(game);
            Assert.That(CanPlay(), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Effects(game).ChangeLife(2, -1);
            Assert.That(CanPlay(), Is.False);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(CanPlay(), Is.False);
            Effects(game).ChangeLife(2, -1);
            Assert.That(CanPlay(), Is.True);
        }

        [Test]
        public void ReflectorMageUntilYourNextTurn()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Reflector Mage"), "WUC");
            Finish(game, "Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "GC");
            game.AssertRejected(new CastSpell(1, bear.InstanceId), "");
            GoTo(game, TurnStep.PrecombatMain, 2);
            game.Cast(2, Bear, "GC");
            Finish(game);
            Assert.That(game.Named(2, "Bear").Count, Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "GC");
            game.Submit(new CastSpell(1, bear.InstanceId));
        }

        [Test]
        public void ValigarmandaPaysForTheExiledSpell()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard), game.Put(1, Sorcery("You gain 5 life.", "{U}{U}"), ZoneType.Graveyard));
            var saga = game.Cast(0, Real("Summon: Esper Valigarmanda"), "RCCC");
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone, Stats(saga), saga.HasKeyword(Keyword.Flying)), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, (3, 3), true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Draw, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "5 life", theirs.Name);
            Assert.That((game.Player(0).Life, theirs.Zone, saga.GetCounters("lore")), Is.EqualTo((45, ZoneType.Graveyard, 2)));
        }

        [Test]
        public void StoneforgeMasterworkCountsEachCreatureOnce()
        {
            var game = new TestGame().Main();
            var (one, sword) = (game.Put(0, Creature(2, 2, "", "Human Shaman")), game.Put(0, Real("Stoneforge Masterwork")));
            foreach (var type in new[] { "Human Warrior", "Goblin Shaman", "Human Shaman", "Elf" }) game.Put(0, Creature(1, 1, "", type));
            game.Put(1, Creature(1, 1, "", "Human Shaman"));
            Effects(game).Attach(sword.InstanceId, one.InstanceId);
            Assert.That(Stats(one), Is.EqualTo((5, 5)));
        }

        [Test]
        public void SorinReturnsWhatDied()
        {
            var game = new TestGame().Main();
            var sorin = game.Put(0, Real("Sorin, Lord of Innistrad"));
            Effects(game).AddCounters(sorin.InstanceId, "loyalty", 4);
            var (bear, undying, commander) = (game.Put(1, Bear), game.Put(2, Creature(2, 2, "Undying")), game.Put(3, MockDecks.Card("Boss", "{G}", "Legendary Creature — Elf", "", 3, 3), isCommander: true));
            game.Use(0, sorin, "Destroy up to three", On(bear), On(undying), On(commander));
            Finish(game, "command zone", "Yes");
            Assert.That((bear.ControllerId, undying.ControllerId, Counters(undying)), Is.EqualTo((0, 0, 0)));
            Assert.That((bear.Zone, undying.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void DanithaWithoutDanitha()
        {
            foreach (var isThere in new[] { true, false })
            {
                foreach (var isAura in new[] { true, false })
                {
                    var game = new TestGame().Main();
                    EmptyHand(game, 0);
                    var gift = game.Put(0, isAura ? Aura("Enchant creature\nEnchanted creature gets +1/+1.") : Equipment("Equipped creature gets +1/+1.\nEquip {2}"), ZoneType.Graveyard);
                    game.Put(0, Bear);
                    var danitha = game.Cast(0, Real("Danitha, Benalia's Hope"), "WCCCC");
                    while (danitha.Zone == ZoneType.Stack) game.Pass();
                    if (!isThere) Effects(game).MoveCards(new[] { danitha.InstanceId }, ZoneType.Library);
                    Finish(game, gift.Name, "Yes");
                    Assert.That((gift.Zone, gift.AttachedToId), Is.EqualTo(isThere ? (ZoneType.Battlefield, (int?)danitha.InstanceId) : (isAura ? ZoneType.Graveyard : ZoneType.Battlefield, null)), isThere + " " + isAura);
                }
            }
        }

        [Test]
        public void ShredderAttacksEverybody()
        {
            var game = new TestGame().Main();
            var shredder = game.Put(0, Real("Shredder, Shadow Master"));
            Effects(game).AddCounters(shredder.InstanceId, "+1/+1", 1);
            Effects(game).ChangeLife(1, -1);
            game.Attack((shredder, At(1)));
            Finish(game);
            var tokens = game.Named(0, "Shredder, Shadow Master").Where(c => c != shredder).ToList();
            Assert.That((tokens.Count, tokens.All(t => t.IsTapped && Stats(t) == (5, 5)), string.Join(",", game.State.Combat.Attackers.Select(a => a.Target.PlayerId.Value).OrderBy(i => i))), Is.EqualTo((2, true, "1,2,3")));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(3).Life, game.Named(0, "Shredder, Shadow Master").Count), Is.EqualTo((16, 17, 17, 1)));
        }

        [Test]
        public void MissionBriefingExilesTheSpell()
        {
            var game = new TestGame().Main();
            var spell = game.PutOnTop(0, Sorcery("You gain 5 life."));
            var briefing = game.Cast(0, Real("Mission Briefing"), "UU");
            Finish(game, "Graveyard", "graveyard", spell.Name);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.GiveMana(0, "GUU");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == briefing.InstanceId), Is.False);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, spell.Zone), Is.EqualTo((45, ZoneType.Exile)));
        }

        [Test]
        public void KaitoIsACreatureInYourTurn()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2));
            var kaito = game.Put(0, Real("Kaito, Bane of Nightmares"), ZoneType.Hand);
            game.Attack((bear, At(2)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.GiveMana(0, "UBC");
            var use = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == kaito.InstanceId);
            game.Submit(use);
            Finish(game);
            Assert.That((kaito.Zone, kaito.IsTapped, bear.Zone, Stats(kaito), kaito.Loyalty, kaito.HasKeyword(Keyword.Hexproof), kaito.Effective.HasType("Planeswalker")),
                Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Hand, (3, 4), 4, true, false)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
            game.Resolve(0, Sorcery("~ deals 2 damage to each creature."), "G");
            Assert.That((kaito.Loyalty, kaito.DamageMarked), Is.EqualTo((4, 2)));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, kaito, "Surveil 2");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((kaito.Effective.HasType("Creature"), kaito.Effective.HasType("Planeswalker")), Is.EqualTo((false, true)));
        }

        [Test]
        public void HornbeetleCountsEarlierCounters()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Put two +1/+1 counters on target creature."), "G", On(bear));
            game.Resolve(0, Creature(1, 1, "This creature enters with three +1/+1 counters on it."), "G");
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Cast(0, Real("Iridescent Hornbeetle"), "GCCCC");
            Finish(game);
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(5));
        }

        [Test]
        public void ZaraBringsAWall()
        {
            var game = new TestGame().Main();
            var zara = game.Put(0, Real("Zara, Renegade Recruiter"));
            var wall = game.Put(1, Creature(5, 5, "Defender", "Wall"), ZoneType.Hand);
            game.Attack((zara, At(1)));
            Finish(game, wall.Name);
            Assert.That((wall.ControllerId, wall.IsTapped, IsAttacking(game, wall)), Is.EqualTo((0, true, true)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(31));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((wall.Zone, game.Player(1).Hand.Contains(wall)), Is.EqualTo((ZoneType.Hand, true)));
        }

        [Test]
        public void EvercoatUrsineHidesTwoCards()
        {
            var game = new TestGame().Main();
            var (last, gain) = (game.PutOnTop(0, Forest), game.PutOnTop(0, Sorcery("You gain 7 life.", "{5}{G}")));
            for (var i = 0; i < 3; i++) game.PutOnTop(0, Creature(1, 1));
            var top = game.PutOnTop(0, Sorcery("You gain 9 life.", "{5}{G}"));
            var ursine = game.Cast(0, Real("Evercoat Ursine"), "GCCCC");
            Finish(game, "9 life", "7 life");
            Assert.That((game.Player(0).Exile.Count, top.Zone, top.IsHidden), Is.EqualTo((2, ZoneType.Exile, true)));
            ursine.SummoningSickness = false;
            game.Fight(ursine, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "9 life", "Yes");
            Assert.That((game.Player(0).Life, game.Player(0).Exile.Count), Is.EqualTo((49, 1)));
            Assert.That(last.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void AngelOfJubilationForbidsCostsOnly()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Angel of Jubilation"));
            var eater = game.Put(0, Permanent("Enchantment", "Sacrifice an artifact: You gain 1 life."));
            var (altar, pain) = (game.Put(0, Permanent("Enchantment", "Sacrifice a creature: You gain 2 life.")), game.Put(0, Permanent("Enchantment", "Pay 1 life: Draw a card.")));
            var golem = game.Put(0, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1));
            Assert.That((CanUse(game, eater), CanUse(game, altar), CanUse(game, pain)), Is.EqualTo((false, false, false)));
            game.Put(0, Artifact("Rock"));
            Assert.That(CanUse(game, eater), Is.True);
            game.Resolve(0, Sorcery("Each player sacrifices a creature of their choice and loses 1 life."), "G");
            Finish(game);
            Assert.That((golem.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 39)));
        }

        [Test]
        public void HithlainRopeGoesToTheRight()
        {
            var game = new TestGame().Main();
            var rope = game.Put(0, Real("Hithlain Rope"));
            Effects(game).Sacrifice(new[] { rope.InstanceId });
            Assert.That(rope.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "CC");
            game.Use(0, rope, "Draw a card");
            Finish(game);
            Assert.That(rope.ControllerId, Is.EqualTo(3), "The turn goes to the left, so the last player sits on the right.");
        }

        [Test]
        public void JudithGivesASpellDeathtouch()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Judith, Carnage Connoisseur"));
            var foe = game.Put(1, Creature(9, 9));
            game.Cast(0, Instant("~ deals 1 damage to target creature."), "G", On(foe));
            Finish(game, "deathtouch");
            Assert.That((foe.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 41)));
            game.Cast(0, Instant("You gain 1 life."), "G");
            Finish(game, "Imp");
            Kill(game, game.Named(0, "Imp").Single());
            Assert.That((game.Player(1).Life, game.Player(3).Life), Is.EqualTo((38, 38)));
        }

        [Test]
        public void BrassKnucklesInPairs()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Enchantment("Whenever you create a token, you gain 1 life."));
            game.Cast(0, Real("Brass Knuckles"), "CCCC");
            Finish(game);
            var both = game.Named(0, "Brass Knuckles");
            Assert.That((both.Count, both.Count(c => c.IsToken), game.Player(0).Life), Is.EqualTo((2, 1, 40)));
            Effects(game).Attach(both[0].InstanceId, bear.InstanceId);
            Assert.That(bear.HasKeyword(Keyword.DoubleStrike), Is.False);
            Effects(game).Attach(both[1].InstanceId, bear.InstanceId);
            Assert.That(bear.HasKeyword(Keyword.DoubleStrike), Is.True);
        }

        [Test]
        public void KotisCastsWhatIsCheapEnough()
        {
            var game = new TestGame().Main();
            var kotis = game.Put(0, Real("Kotis, the Fangkeeper"));
            Effects(game).AddCounters(kotis.InstanceId, "+1/+1", 1);
            var dear = game.PutOnTop(1, Sorcery("You gain 100 life.", "{3}{G}"));
            var (x, cheap) = (game.PutOnTop(1, Sorcery("You gain X life.", "{X}{G}{G}{G}")), game.PutOnTop(1, Sorcery("You gain 5 life.", "{2}{G}")));
            game.Fight(kotis, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("100")), Is.False);
            Finish(game, "5 life", "X life", "Cast", "Yes");
            Assert.That((game.Player(0).Life, cheap.Zone, x.Zone, dear.Zone), Is.EqualTo((45, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void AkromaCountsKeywordsOnce()
        {
            var game = new TestGame().Main();
            var akroma = game.Put(0, Real("Akroma, Vision of Ixidor"));
            var (many, plain, partner) = (game.Put(0, Creature(1, 1, "Flying, first strike, trample\nProtection from red and from black")), game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1, "Partner\nMenace")));
            var pump = game.Put(0, Enchantment("Creatures you control have flying."));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game);
            Assert.That((Stats(many), Stats(plain), Stats(partner), Stats(akroma)), Is.EqualTo(((5, 5), (2, 2), (4, 4), (6, 6))));
            Effects(game).Destroy(new[] { pump.InstanceId });
            Finish(game);
            Assert.That(Stats(plain), Is.EqualTo((2, 2)));
        }

        [Test]
        public void IdolOfFalseGodsGrows()
        {
            var game = new TestGame().Main();
            var idol = game.Put(0, Real("Idol of False Gods"));
            Effects(game).AddCounters(idol.InstanceId, "+1/+1", 7);
            Assert.That(idol.Effective.HasType("Creature"), Is.False);
            var eldrazi = game.Put(0, Permanent("Kindred Enchantment — Eldrazi", "You have no maximum hand size."));
            Kill(game, eldrazi);
            Assert.That((Stats(idol), idol.Effective.HasType("Creature"), idol.Effective.HasType("Artifact")), Is.EqualTo(((8, 8), true, true)));
            game.Attack((idol, At(1)));
            Finish(game);
            game.Put(1, Forest);
            Assert.That(game.State.Combat.Attackers.Count, Is.EqualTo(1));
        }

        [Test]
        public void UginsBindingFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var binding = game.Put(0, Real("Ugin's Binding"), ZoneType.Graveyard);
            var (foe, land, own) = (game.Put(1, Bear), game.Put(1, Forest), game.Put(0, Bear));
            game.Cast(0, Artifact("Small", 6), "CCCCCC");
            Finish(game, "Exile", "Yes");
            Assert.That(binding.Zone, Is.EqualTo(ZoneType.Graveyard));
            var giant = game.Cast(0, Artifact("Giant", 7), "CCCCCCC");
            Effects(game).MoveCards(new[] { giant.InstanceId }, ZoneType.Graveyard);
            Finish(game, "Exile", "Yes");
            Assert.That((binding.Zone, foe.Zone, land.Zone, own.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void OmoGivesEveryType()
        {
            var game = new TestGame().Main();
            var (land, bear, gate) = (game.Put(0, Forest), game.Put(0, Bear), game.Put(0, Enchantment("Gates you control enter tapped.\nElves you control get +1/+1.")));
            game.Cast(0, Real("Omo, Queen of Vesuva"), "GCC");
            Finish(game, "Forest", "Bear");
            Assert.That((land.Effective.HasType("Gate"), land.Effective.HasType("Desert"), land.Effective.HasType("Island"), land.Effective.HasType("Elf"), Stats(bear), bear.Effective.HasType("Goblin")),
                Is.EqualTo((true, true, true, false, (3, 3), true)));
            Assert.That((gate.Zone, land.Effective.HasType("Forest")), Is.EqualTo((ZoneType.Battlefield, true)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == land.InstanceId), Is.EqualTo(5));
        }
        [Test]
        public void CalixNeedsHisEnchantment()
        {
            var game = new TestGame().Main();
            var calix = game.Put(0, Real("Calix, Destiny's Hand"));
            var (foe, seal) = (game.Put(1, Bear), game.Put(0, Enchantment("You have no maximum hand size.")));
            game.Use(0, calix, "Exile target creature", On(foe), On(seal));
            Finish(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Exile));
            Kill(game, seal);
            Assert.That((foe.Zone, foe.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).AddCounters(calix.InstanceId, "loyalty", 5);
            var other = game.Put(0, Enchantment("You have no maximum hand size."));
            game.Use(0, calix, "Exile target creature", On(foe), On(other));
            Effects(game).Destroy(new[] { other.InstanceId });
            Finish(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Battlefield), "The enchantment left before the ability resolved.");
        }

        [Test]
        public void GrishnakhMeasuresTheArmy()
        {
            var game = new TestGame().Main();
            var (small, big) = (game.Put(1, Creature(2, 2)), game.Put(1, Creature(3, 3)));
            game.Cast(0, Real("Grishnákh, Brash Instigator"), "RCC");
            Finish(game, big.Name, small.Name);
            Assert.That((small.ControllerId, small.HasKeyword(Keyword.Haste), big.ControllerId), Is.EqualTo((0, true, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(small.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void NicolBolasGoesAndComesBack()
        {
            var game = new TestGame().Main();
            var bolas = game.Cast(0, Two("Nicol Bolas, the Ravager"), "UBRC");
            var hands = Enumerable.Range(1, 3).Select(p => game.Player(p).Hand.Count).ToList();
            Finish(game);
            Assert.That(Enumerable.Range(1, 3).Select(p => hands[p - 1] - game.Player(p).Hand.Count).ToList(), Is.EqualTo(new[] { 1, 1, 1 }));
            game.GiveMana(0, "UBRCCCC");
            game.Use(0, bolas, "Exile Nicol Bolas");
            Finish(game);
            Assert.That((bolas.Zone, bolas.Loyalty, bolas.Effective.HasType("Planeswalker")), Is.EqualTo((ZoneType.Battlefield, 7, true)));
            game.Use(0, bolas, "Draw two");
            Finish(game);
            Assert.That(bolas.Loyalty, Is.EqualTo(9));
        }

        [Test]
        public void NicolBolasTransformedInPlaceDies()
        {
            var game = new TestGame().Main();
            var bolas = game.Put(0, Two("Nicol Bolas, the Ravager"));
            game.Resolve(0, Sorcery("Transform target creature."), "G", On(bolas));
            Finish(game);
            Assert.That(bolas.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TrinisphereAfterReductions()
        {
            var game = new TestGame().Main();
            var orb = game.Put(1, Real("Trinisphere"));
            game.Put(0, Enchantment("Spells you cast cost {1} less to cast."));
            var bear = game.Put(0, MockDecks.Creature("Cub", "{2}{G}", "Bear", 2, 2), ZoneType.Hand);
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game);
            var gift = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            Effects(game).SetTapped(orb.InstanceId, true);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, gift.InstanceId));
        }

        [Test]
        public void TheMasterTakesMilledCardsOnly()
        {
            var game = new TestGame().Main();
            var master = game.Put(0, Real("The Master, Transcendent"));
            var old = game.Put(1, Bear, ZoneType.Graveyard);
            var milled = game.PutOnTop(1, MockDecks.Card("Mind", "{4}", "Artifact Creature — Robot", "~'s power and toughness are each equal to the number of cards in your hand.", 0, 0));
            game.Resolve(0, Sorcery("Target player mills a card."), "G", At(1));
            Finish(game);
            Assert.That(milled.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AssertRejected(new ActivateAbility(0, master.InstanceId, 0, new[] { On(old) }), "");
            game.Use(0, master, "Put target creature card", On(milled));
            Finish(game);
            Assert.That((milled.ControllerId, Stats(milled), milled.Effective.HasType("Mutant"), milled.Effective.HasType("Robot"), milled.Effective.Colors.Single(), old.Zone),
                Is.EqualTo((0, (3, 3), true, false, ManaType.G, ZoneType.Graveyard)));
        }

        [Test]
        public void MirrorShieldKillsBeforeDamage()
        {
            var game = new TestGame().Main();
            var (bear, snake, shield) = (game.Put(0, Bear), game.Put(1, Creature(1, 1, "Deathtouch")), game.Put(0, Real("Mirror Shield")));
            Effects(game).Attach(shield.InstanceId, bear.InstanceId);
            game.Fight(bear, At(1), snake);
            Finish(game);
            Assert.That((snake.Zone, Stats(bear), bear.HasKeyword(Keyword.Hexproof)), Is.EqualTo((ZoneType.Graveyard, (2, 4), true)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 40)));
        }

        [Test]
        public void NexosPaysForCostsWithX()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nexos"));
            var land = game.Put(0, Forest);
            var (plain, x) = (game.Put(0, Sorcery("You gain 1 life.", "{2}"), ZoneType.Hand), game.Put(0, Sorcery("You gain X life.", "{X}{1}"), ZoneType.Hand));
            var tap = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == land.InstanceId).ToList();
            Assert.That(tap.Count, Is.EqualTo(2));
            game.Submit(tap.Single(a => a.Describe(game.State).Contains("{C}{C}")));
            game.AssertRejected(new CastSpell(0, plain.InstanceId), "");
            game.Submit(new CastSpell(0, x.InstanceId, x: 1));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void ScouringSwarmAfterItLeft()
        {
            foreach (var lands in new[] { 5, 6 })
            {
                var game = new TestGame().Main();
                var swarm = game.Put(0, Real("Scouring Swarm"));
                var land = game.Put(0, Forest);
                for (var i = 0; i < lands; i++) game.Put(0, Forest, ZoneType.Graveyard);
                Effects(game).Sacrifice(new[] { land.InstanceId });
                game.Notice();
                Effects(game).Destroy(new[] { swarm.InstanceId });
                Finish(game);
                var token = game.Player(0).Battlefield.Single();
                Assert.That((token.Name, token.IsTapped, Stats(token)), Is.EqualTo((lands == 6 ? "Scouring Swarm" : "Insect", true, (1, 1))));
            }
        }

        [Test]
        public void PressTheEnemyComparesTheChosenX()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand);
            var (four, five) = (game.Put(1, Sorcery("You gain 40 life.", "{3}{G}"), ZoneType.Hand), game.Put(1, Sorcery("You gain 50 life.", "{4}{G}"), ZoneType.Hand));
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            HandOver(game, 1);
            game.Cast(1, Real("Press the Enemy"), "UUCC", On(spell));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((spell.Zone, game.Options.Any(o => o.Contains("50 life"))), Is.EqualTo((ZoneType.Hand, false)));
            Finish(game, "40 life", "Cast");
            Assert.That((game.Player(1).Life, four.Zone, five.Zone, game.Player(0).Life), Is.EqualTo((80, ZoneType.Graveyard, ZoneType.Hand, 40)));
        }

        [Test]
        public void VampireSocialiteAfterABloodyTurn()
        {
            var game = new TestGame().Main();
            var old = game.Put(0, Creature(1, 1, "", "Vampire"));
            Effects(game).ChangeLife(2, -1);
            Effects(game).ChangeLife(2, 5);
            var socialite = game.Cast(0, Real("Vampire Socialite"), "BR");
            Finish(game);
            var later = game.Cast(0, Creature(2, 2, "", "Vampire"), "G");
            Finish(game);
            Assert.That((Counters(old), Counters(socialite), Counters(later)), Is.EqualTo((1, 0, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var last = game.Cast(0, Creature(2, 2, "", "Vampire"), "G");
            Finish(game);
            Assert.That(Counters(last), Is.Zero);
        }

        [Test]
        public void CataclysmicGearhulkKeepsOneTwice()
        {
            var game = new TestGame().Main();
            var gearhulk = game.Put(0, Real("Cataclysmic Gearhulk"), ZoneType.Hand);
            var (rock, bear) = (game.Put(0, Artifact("Rock")), game.Put(0, Bear));
            var (golem, wall, seal, land) = (game.Put(1, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1)), game.Put(1, Creature(0, 4)), game.Put(1, Enchantment("You have no maximum hand size.")), game.Put(1, MockDecks.Card("Den", "", "Artifact Land", "")));
            game.GiveMana(0, "WWCCC");
            game.Submit(new CastSpell(0, gearhulk.InstanceId));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            Finish(game, "Rock", "Bear", "Golem");
            Assert.That((gearhulk.Zone, rock.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That((golem.Zone, wall.Zone, seal.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void JaceCountsAnyGraveyard()
        {
            foreach (var cards in new[] { 19, 20 })
            {
                var game = new TestGame().Main();
                var jace = game.Put(0, Real("Jace, the Perfected Mind"));
                for (var i = 0; i < cards; i++) game.Put(3, Forest, ZoneType.Graveyard);
                var hand = game.Player(0).Hand.Count;
                game.Use(0, jace, "Target player mills three cards", At(1));
                Finish(game);
                Assert.That((game.Player(0).Hand.Count - hand, game.Player(1).Graveyard.Count), Is.EqualTo((cards == 20 ? 3 : 1, 3)));
            }
        }

        [Test]
        public void EmperorOfBonesBorrowsABody()
        {
            var game = new TestGame().Main(3);
            var emperor = game.Put(0, Real("Emperor of Bones"));
            var dead = game.Put(2, Creature(4, 4), ZoneType.Graveyard);
            GoTo(game, TurnStep.PrecombatMain, 0);
            while (dead.Zone == ZoneType.Graveyard)
            {
                if (game.State.PendingChoice != null) Finish(game, dead.Name);
                else game.Pass();
            }
            game.GiveMana(0, "BC");
            game.Use(0, emperor, "Adapt 2");
            Finish(game);
            Assert.That((dead.Zone, dead.ControllerId, dead.GetCounters("finality"), dead.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, 0, 1, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(dead.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void SanctumOfAllDoublesOtherShrines()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Sanctum of All"));
            for (var i = 0; i < 5; i++) game.Put(0, MockDecks.Card("Shrine " + i, "{1}", "Legendary Enchantment — Shrine", i == 0 ? "At the beginning of your upkeep, you gain 1 life." : ""));
            var found = game.PutOnTop(0, MockDecks.Card("Late Shrine", "{1}", "Legendary Enchantment — Shrine", "At the beginning of your upkeep, you gain 10 life."));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Late Shrine", "library", "Search", "Yes");
            Assert.That((game.Player(0).Life, found.Zone), Is.EqualTo((42, ZoneType.Battlefield)));
        }

        [Test]
        public void TamHexproofFromItsColors()
        {
            var game = new TestGame().Main();
            var tam = game.Put(0, Real("Tam, Mindful First-Year"));
            var green = game.Put(0, Bear);
            var (red, own) = (Instant("Destroy target creature.", "{R}"), Instant("Destroy target creature."));
            HandOver(game, 1);
            var bolt = game.Put(1, own, ZoneType.Hand);
            game.GiveMana(1, "GR");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { On(green) }), "");
            var other = game.Put(1, red, ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == other.InstanceId), Is.True);
            game.Submit(new CastSpell(1, other.InstanceId, targets: new[] { On(green) }));
            HandOver(game, 0);
            game.Use(0, tam, "all colors", On(green));
            Finish(game);
            Assert.That(green.Zone, Is.EqualTo(ZoneType.Battlefield), "Red became one of its colors in time.");
        }

        [Test]
        public void ArcbondAnswersLethalDamage()
        {
            var game = new TestGame().Main();
            var (bond, other, big) = (game.Put(0, Creature(3, 3)), game.Put(1, Creature(1, 7)), game.Put(1, Creature(7, 8)));
            game.Resolve(0, Real("Arcbond"), "RCC", On(bond));
            game.Fight(bond, At(1), big);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((bond.Zone, other.Zone, big.Zone, game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, 33, 33, 33)));
        }

        [Test]
        public void TwoArcbondsAnswerEachOther()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.Put(0, Creature(1, 5)), game.Put(1, Creature(1, 5)));
            game.Resolve(0, Real("Arcbond"), "RCC", On(a));
            game.Resolve(0, Real("Arcbond"), "RCC", On(b));
            game.Resolve(0, Instant("~ deals 2 damage to target creature."), "G", On(a));
            Finish(game);
            Assert.That((a.Zone, b.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 28)), "Two damage each time, until both have taken six.");
        }

        [Test]
        public void RampantFrogantuaCountsTheLost()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(3, -40);
            game.Notice();
            var frog = game.Put(0, Real("Rampant Frogantua"));
            Assert.That(Stats(frog), Is.EqualTo((13, 13)));
            game.PutOnTop(0, Bear);
            game.Fight(frog, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Finish(game, "Mill", "Yes");
            Assert.That((game.Player(0).Graveyard.Count + game.Player(0).Battlefield.Count, game.Player(1).Life), Is.EqualTo((14, 27)));
        }

        [Test]
        public void NarsetCopiesACardFromAGraveyard()
        {
            var game = new TestGame().Main();
            var narset = game.Put(0, Real("Narset, Enlightened Exile"));
            var (fits, dear) = (game.Put(1, Sorcery("You gain 7 life.", "{1}{G}"), ZoneType.Graveyard), game.Put(1, Sorcery("You gain 9 life.", "{2}{G}"), ZoneType.Graveyard));
            game.Attack((narset, At(1)));
            Finish(game, "7 life", "Cast", "Yes");
            Assert.That((game.Player(0).Life, fits.Zone, dear.Zone, Stats(narset)), Is.EqualTo((47, ZoneType.Exile, ZoneType.Graveyard, (4, 5))));
        }

        [Test]
        public void GreenSlimeCountersAndDestroys()
        {
            var game = new TestGame().Main();
            var gem = game.Put(0, Permanent("Artifact", "{T}: You gain 5 life."));
            game.Use(0, gem, "5 life");
            HandOver(game, 1);
            game.Cast(1, Real("Green Slime"), "GCC");
            Finish(game);
            Assert.That((game.Player(0).Life, gem.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void KarnLooksAtAsManyAsPaid()
        {
            var game = new TestGame().Main();
            var karn = game.Put(0, Real("Karn, Living Legacy"));
            var third = game.PutOnTop(0, Named("Third", 1, 1));
            game.PutOnTop(0, Named("Second", 1, 1));
            game.PutOnTop(0, Named("First", 1, 1));
            game.GiveMana(0, "CCC");
            game.Use(0, karn, "Pay any amount");
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "3", "Third");
            Assert.That((third.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 0)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Use(0, karn, "Powerstone");
            Finish(game);
            var stone = game.Named(0, "Powerstone").Single();
            Assert.That(stone.IsTapped, Is.True);
            game.Resolve(0, Instant("Create a token that's a copy of target artifact."), "G", On(stone));
            Finish(game);
            Assert.That(game.Named(0, "Powerstone").Count(c => !c.IsTapped), Is.EqualTo(1));
        }

        [Test]
        public void GrimoireOfTheDeadRaisesAll()
        {
            var game = new TestGame().Main();
            var book = game.Put(0, Real("Grimoire of the Dead"));
            Effects(game).AddCounters(book.InstanceId, "study", 3);
            var (one, two, no) = (game.Put(1, Bear, ZoneType.Graveyard), game.Put(2, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1), ZoneType.Graveyard), game.Put(1, Artifact("Rock"), ZoneType.Graveyard));
            game.Use(0, book, "Remove three study");
            Finish(game);
            Assert.That((one.ControllerId, one.Effective.HasType("Zombie"), one.Effective.HasType("Bear"), one.Effective.Colors.Count, two.ControllerId, two.Zone, no.Zone, book.Zone),
                Is.EqualTo((0, true, true, 2, 0, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void NahiriLetsYouPayForX()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nahiri, Forged in Fury"));
            var (bear, a, b) = (game.Put(0, Bear), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {2}")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {2}")));
            Effects(game).Attach(a.InstanceId, bear.InstanceId);
            Effects(game).Attach(b.InstanceId, bear.InstanceId);
            var land = game.PutOnTop(0, Forest);
            var sword = game.PutOnTop(0, MockDecks.Card("Blade", "{5}", "Artifact — Equipment", "Equip {1}"));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((sword.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Library)), "One creature attacked, however much it carries.");
            GoTo(game, TurnStep.PostcombatMain, 0);
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(c => c.CardId == sword.InstanceId).ToList();
            Assert.That(ways, Is.Not.Empty);
            game.Submit(ways.First());
            Finish(game);
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ProgenitorMimicsTokensDoNotGoOn()
        {
            var game = new TestGame().Main();
            game.Put(1, Bear);
            var mimic = game.Cast(0, Real("Progenitor Mimic"), "GUCCCC");
            Finish(game, "Bear");
            Assert.That(mimic.Name, Is.EqualTo("Bear"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(2));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(3), "Only the original makes one, not its token.");
        }

        [Test]
        public void NajeelaHelpsWhoeverAttacks()
        {
            var game = new TestGame().Main();
            var najeela = game.Put(0, Real("Najeela, the Blade-Blossom"));
            game.Attack((najeela, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Create", "Yes", "P2");
            var token = game.Named(0, "Warrior").Single();
            Assert.That(game.State.Combat.Attackers.Single(a => a.CardId == token.InstanceId).Target, Is.EqualTo(At(2)));
            game.GiveMana(0, "WUBRG");
            game.Use(0, najeela, "Untap all attacking");
            Finish(game);
            Assert.That((najeela.IsTapped, token.HasKeyword(Keyword.Trample), token.HasKeyword(Keyword.Haste)), Is.EqualTo((false, true, true)));
            GoTo(game, TurnStep.EndOfCombat, 0);
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
            GoTo(game, TurnStep.PrecombatMain, 1);
            var foe = game.Put(1, Creature(1, 1, "", "Warrior"));
            game.Attack((foe, At(2)));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            Finish(game, "Create", "Yes");
            Assert.That(game.Named(1, "Warrior").Count, Is.EqualTo(1));
        }
        [Test]
        public void MagebaneLizardCountsEarlierSpells()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("You gain 0 life."), "G");
            game.Cast(0, Real("Magebane Lizard"), "RC");
            Finish(game);
            game.Cast(0, Sorcery("You draw a card."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(38), "The second noncreature spell; the Lizard itself does not count.");
        }

        [Test]
        public void VialSmasherSeesTheFirstSpellOfATurn()
        {
            var game = new TestGame(2).Main(1);
            var smasher = game.Put(0, Real("Vial Smasher the Fierce"));
            HandOver(game, 0);
            var spell = game.Put(0, Instant("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life, smasher.Zone), Is.EqualTo((36, 40, ZoneType.Battlefield)));
            HandOver(game, 0);
            game.Cast(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void PactWeaponKeepsYouAlive()
        {
            var game = new TestGame().Main();
            var (weapon, bear) = (game.Put(0, Real("Pact Weapon")), game.Put(0, Bear));
            Effects(game).Attach(weapon.InstanceId, bear.InstanceId);
            Effects(game).ChangeLife(0, -39);
            game.PutOnTop(0, MockDecks.Creature("Giant", "{4}{G}", "Giant", 5, 5));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((game.Player(0).Life, Stats(bear), game.Player(0).HasLost), Is.EqualTo((-4, (7, 7), false)));
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Notice();
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void PactWeaponWithoutADraw()
        {
            var game = new TestGame().Main();
            var (weapon, bear) = (game.Put(0, Real("Pact Weapon")), game.Put(0, Bear));
            game.Put(1, Enchantment("Players can't draw cards."));
            Effects(game).Attach(weapon.InstanceId, bear.InstanceId);
            game.PutOnTop(0, MockDecks.Creature("Giant", "{4}{G}", "Giant", 5, 5));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((game.Player(0).Life, Stats(bear)), Is.EqualTo((40, (2, 2))));
        }

        [Test]
        public void CruelclawPaysWithACard()
        {
            var game = new TestGame().Main();
            var weasel = game.Put(0, Real("The Infamous Cruelclaw"));
            var giant = game.PutOnTop(0, MockDecks.Creature("Giant", "{7}{G}{G}", "Giant", 9, 9));
            game.PutOnTop(0, Forest);
            var hand = game.Player(0).Hand.Count;
            game.Fight(weasel, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Cast", "Yes", "Discard");
            Assert.That((giant.Zone, game.Player(0).Hand.Count - hand, game.Player(0).Exile.Count, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Battlefield, -1, 1, 1)));
        }

        [Test]
        public void RaulCastsMilledCardsOnly()
        {
            var game = new TestGame().Main();
            var raul = game.Put(0, Real("Raul, Trouble Shooter"));
            var old = game.Put(0, Bear, ZoneType.Graveyard);
            var second = game.PutOnTop(0, Creature(1, 1));
            var first = game.PutOnTop(0, Creature(2, 2));
            bool CanCast(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            game.Use(0, raul, "Each player mills");
            Finish(game);
            Effects(game).SetTapped(raul.InstanceId, false);
            game.Use(0, raul, "Each player mills");
            Finish(game);
            game.GiveMana(0, "GGCC");
            Assert.That((CanCast(old), CanCast(first), CanCast(second)), Is.EqualTo((false, true, true)));
            game.Submit(new CastSpell(0, first.InstanceId));
            Finish(game);
            Assert.That((first.Zone, CanCast(second)), Is.EqualTo((ZoneType.Battlefield, false)));
            var other = game.Put(0, Real("Raul, Trouble Shooter"));
            Assert.That((CanCast(second), other.Zone), Is.EqualTo((true, ZoneType.Battlefield)));
        }

        [Test]
        public void VastwoodHydraRemembersItsCounters()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Vastwood Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 2));
            Finish(game);
            var (a, foe) = (game.Put(0, Creature(1, 1, "Protection from green")), game.Put(1, Creature(1, 1)));
            game.Resolve(0, Sorcery("Put three -1/-1 counters on target creature."), "G", On(hydra));
            Finish(game, "Yes", "Distribute", a.Name, "2");
            Assert.That((hydra.Zone, Counters(a), Counters(foe)), Is.EqualTo((ZoneType.Graveyard, 2, 0)));
        }

        [Test]
        public void ChainLightningBouncesBack()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(2, 2));
            game.GiveMana(1, "RR");
            game.Cast(0, Real("Chain Lightning"), "R", On(foe));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.GiveMana(1, "RR");
            Finish(game, "Pay", "Copy", "Yes", "P0");
            Assert.That((foe.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 37)));
        }

        [Test]
        public void GrahaTiaOnceEachTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("G'raha Tia, Scion Reborn"));
            var spell = game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Pay", "Yes");
            var hero = game.Named(0, "Hero").Single();
            Assert.That((Counters(hero), game.Player(0).Life), Is.EqualTo((3, 39)));
            game.Cast(0, Sorcery("You gain 1 life."), "G");
            Finish(game, "Pay", "Yes");
            Assert.That(game.Named(0, "Hero").Count, Is.EqualTo(1));
        }

        [Test]
        public void RoarOfResistanceForAnyAttack()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Roar of Resistance"));
            var (a, b) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)));
            game.GiveMana(0, "RC");
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.GiveMana(0, "RC");
            game.Attack((a, At(0)), (b, At(2)));
            Finish(game, "Pay", "Yes");
            Assert.That((Stats(a), Stats(b)), Is.EqualTo(((1, 1), (3, 1))));
        }

        [Test]
        public void PersistentMarshstalkerPicksItsVictim()
        {
            var game = new TestGame().Main();
            var rat = game.Put(0, Creature(1, 1, "", "Rat"));
            var stalker = game.Put(0, Real("Persistent Marshstalker"), ZoneType.Graveyard);
            for (var i = 0; i < 6; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.GiveMana(0, "BCC");
            game.Attack((rat, At(1)));
            Finish(game, "Pay", "Yes", "P3");
            Assert.That((stalker.Zone, stalker.IsTapped, stalker.Power, game.State.Combat.Attackers.Single(a => a.CardId == stalker.InstanceId).Target), Is.EqualTo((ZoneType.Battlefield, true, 4, At(3))));
        }

        [Test]
        public void YuffieKeepsTheArtifactWhileSheStays()
        {
            var game = new TestGame().Main();
            var sword = game.Put(1, Equipment("Equipped creature gets +1/+1.\nEquip {2}"));
            var yuffie = game.Cast(0, Real("Yuffie, Materia Hunter"), "RCC");
            Finish(game, sword.Name, "Yes");
            Assert.That((sword.ControllerId, sword.AttachedToId.Value, Stats(yuffie)), Is.EqualTo((0, yuffie.InstanceId, (4, 4))));
            Kill(game, yuffie);
            Assert.That(sword.ControllerId, Is.EqualTo(1));
            var again = game.Cast(0, Real("Yuffie, Materia Hunter"), "RCC");
            while (again.Zone == ZoneType.Stack) game.Pass();
            Finish2(game, sword.Name);
            Effects(game).Destroy(new[] { again.InstanceId });
            Finish(game, "Yes");
            Assert.That((sword.ControllerId, sword.AttachedToId.HasValue), Is.EqualTo((1, false)));
        }

        /// <summary>Answers the open question with the option that contains this word.</summary>
        private static void Finish2(TestGame game, string word)
        {
            if (game.State.PendingChoice != null) game.Say(word);
        }

        [Test]
        public void YasharnForbidsTheCosts()
        {
            var game = new TestGame().Main();
            game.Cast(1 - 1, Real("Yasharn, Implacable Earth"), "GWCC");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Forest"), Is.GreaterThan(7));
            var (fetch, treasure, altar) = (game.Put(0, Permanent("Land", "Sacrifice a land: You gain 1 life.", "")), game.Put(0, Permanent("Artifact", "{T}, Sacrifice this artifact: Add one mana of any color.")), game.Put(0, Permanent("Enchantment", "Pay 1 life: Draw a card.")));
            Assert.That((CanUse(game, fetch), CanUse(game, altar), LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == treasure.InstanceId)), Is.EqualTo((true, false, false)));
        }

        [Test]
        public void SoulstoneSanctuaryStaysACreature()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Soulstone Sanctuary"));
            game.GiveMana(0, "CCCC");
            game.Use(0, land, "becomes a 3/3");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((Stats(land), land.Effective.HasType("Goblin"), land.Effective.HasType("Land"), land.HasKeyword(Keyword.Vigilance)), Is.EqualTo(((3, 3), true, true, true)));
        }

        [Test]
        public void SarkhanMakesDragonsOfPlaneswalkers()
        {
            var game = new TestGame().Main();
            var (sarkhan, other) = (game.Put(0, Real("Sarkhan the Masterless")), game.Put(0, Planeswalker(4, "+1: You gain 1 life.")));
            game.Use(0, sarkhan, "becomes a 4/4");
            Finish(game);
            Assert.That((Stats(sarkhan), Stats(other), other.Effective.HasType("Planeswalker"), other.HasKeyword(Keyword.Flying)), Is.EqualTo(((4, 4), (4, 4), false, true)));
            game.Resolve(0, Sorcery("~ deals 1 damage to each creature."), "G");
            Assert.That((other.Loyalty, other.DamageMarked), Is.EqualTo((4, 1)));
            game.Use(0, other, "gain 1 life");
            Finish(game);
            Assert.That(other.Loyalty, Is.EqualTo(5));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Put(0, Creature(1, 1, "", "Dragon"));
            game.Put(0, Creature(1, 1, "", "Dragon"));
            var foe = game.Put(1, Creature(3, 3));
            game.Attack((foe, GameTarget.Card(sarkhan.InstanceId)));
            Finish(game);
            Assert.That(foe.DamageMarked, Is.EqualTo(2));
        }

        [Test]
        public void CarthMakesLoyaltyCostLess()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Carth the Lion"));
            var walker = game.Put(0, Planeswalker(2, "+1: You gain 1 life.\n−3: You gain 3 life."));
            game.Use(0, walker, "3 life");
            Finish(game);
            Assert.That((walker.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 43)));
            var found = game.PutOnTop(0, Planeswalker(3, "+1: You gain 1 life."));
            var other = game.Put(0, Planeswalker(2, "+1: You gain 1 life.\n−3: You gain 3 life."));
            game.Use(0, other, "1 life");
            Finish(game);
            Assert.That(other.Loyalty, Is.EqualTo(4));
            Kill(game, other);
            Assert.That(found.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void EnhancedSurveillanceAddsUp()
        {
            var game = new TestGame().Main();
            var one = game.Put(0, Real("Enhanced Surveillance"));
            game.Put(0, Real("Enhanced Surveillance"));
            game.Resolve(0, Sorcery("Surveil 1."), "G");
            var asked = 0;
            while (game.State.PendingChoice != null && asked < 20)
            {
                asked++;
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.IndexOf("graveyard", System.StringComparison.OrdinalIgnoreCase) >= 0)));
            }
            Finish(game);
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(6), "Five cards and the sorcery.");
            game.Use(0, one, "Shuffle your graveyard");
            Finish(game);
            Assert.That((game.Player(0).Graveyard.Count, one.Zone), Is.EqualTo((0, ZoneType.Exile)));
        }

        [Test]
        public void ThadaAdelForThisTurnOnly()
        {
            var game = new TestGame().Main();
            var thada = game.Put(0, Real("Thada Adel, Acquisitor"));
            var rock = game.PutOnTop(1, Artifact("Rock", 1));
            game.Fight(thada, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == rock.InstanceId), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == rock.InstanceId), Is.False);
        }

        [Test]
        public void SadisticShellGameAsksEverybody()
        {
            var game = new TestGame().Main();
            var own = game.Put(0, Named("Own", 1, 1));
            var foes = Enumerable.Range(1, 3).Select(p => game.Put(p, Named("Foe " + p, 1, 1))).ToList();
            var last = game.Put(3, Named("Foe 4", 1, 1));
            game.Cast(0, Real("Sadistic Shell Game"), "BCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            var asked = new System.Collections.Generic.List<int>();
            for (var i = 0; game.State.PendingChoice != null; i++)
            {
                asked.Add(game.State.PendingChoice.PlayerId);
                Assert.That(game.Options.Any(o => o.Contains("Own")), Is.False);
                game.Say("Foe " + (i + 1));
            }
            Finish(game);
            Assert.That((string.Join(",", asked), own.Zone, foes.Count(f => f.Zone == ZoneType.Graveyard), last.Zone), Is.EqualTo(("1,2,3,0", ZoneType.Battlefield, 3, ZoneType.Graveyard)));
        }

        [Test]
        public void SigardaAndOffersToSacrifice()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sigarda, Host of Herons"));
            var bear = game.Put(0, Bear);
            game.Resolve(1 - 1, Sorcery("Each player sacrifices a creature of their choice."), "G");
            Finish(game, "Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard), "It is your own spell.");
            var other = game.Put(0, Bear);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Resolve(1, Sorcery("Each opponent sacrifices a creature of their choice."), "G");
            Finish(game, "Bear");
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(1, Sorcery("Each opponent loses 5 life unless they sacrifice a creature."), "G");
            Finish(game, "Sacrifice", "Bear");
            Assert.That((other.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 35)));
            var demon = game.Put(1, Real("Desecration Demon"));
            GoTo(game, TurnStep.PrecombatMain, 2);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Sacrifice", "Bear");
            Assert.That((other.Zone, demon.IsTapped, Counters(demon)), Is.EqualTo((ZoneType.Battlefield, false, 0)));
        }

        [Test]
        public void StaticOrbsDoNotAddUp()
        {
            var game = new TestGame().Main(3);
            game.Put(1, Real("Static Orb"));
            game.Put(1, Real("Static Orb"));
            var lands = Enumerable.Range(0, 4).Select(i => game.Put(0, Forest)).ToList();
            foreach (var land in lands) Effects(game).SetTapped(land.InstanceId, true);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(lands.Count(l => !l.IsTapped), Is.EqualTo(2));
        }

        [Test]
        public void NivMizzetForEachLifelinker()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Niv-Mizzet, Ghost Counsel"));
            var (a, b) = (game.Put(0, Creature(2, 2, "Lifelink")), game.Put(0, Creature(3, 3, "Lifelink")));
            var hand = game.Player(0).Hand.Count;
            game.Attack((a, At(1)), (b, At(2)));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Pay", "Yes");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((5, 40)));
        }

        [Test]
        public void EdwardKenwayCountsOncePerPermanent()
        {
            var game = new TestGame().Main();
            var edward = game.Put(0, Real("Edward Kenway"));
            Effects(game).SetTapped(edward.InstanceId, true);
            var ship = game.Put(0, Permanent("Artifact — Vehicle", "Crew 1"));
            Effects(game).SetTapped(ship.InstanceId, true);
            game.Put(0, Creature(1, 1, "", "Pirate"));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(2));
        }

        [Test]
        public void WillLocksInTheAmount()
        {
            var game = new TestGame().Main();
            var will = game.Put(0, Real("Will, Scion of Peace"));
            Effects(game).ChangeLife(0, 3);
            Effects(game).ChangeLife(0, -3);
            game.Use(0, will, "Spells you cast");
            Finish(game);
            Effects(game).ChangeLife(0, 5);
            var (blue, green) = (game.Put(0, Sorcery("You gain 1 life.", "{5}{U}"), ZoneType.Hand), game.Put(0, Sorcery("You gain 1 life.", "{5}{G}"), ZoneType.Hand));
            game.GiveMana(0, "UG");
            game.AssertRejected(new CastSpell(0, blue.InstanceId), "");
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, green.InstanceId), "");
            game.Submit(new CastSpell(0, blue.InstanceId));
        }

        [Test]
        public void ElvishMarinerCountsWhatWasSeen()
        {
            var game = new TestGame(librarySize: 60).Main();
            game.Put(0, Real("Elvish Mariner"));
            var library = game.Player(0).Library.Select(c => c.InstanceId).ToList();
            Effects(game).MoveCards(library.Skip(2).ToList(), ZoneType.Exile);
            var foes = Enumerable.Range(0, 4).Select(i => game.Put(1, Named("Foe " + i, 1, 1))).ToList();
            game.Cast(0, Sorcery("Scry 3."), "G");
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Foe 0", "Foe 1", "Foe 2", "Foe 3");
            Assert.That(foes.Count(f => f.IsTapped), Is.EqualTo(2));
        }

        [Test]
        public void BlinkmothUrnInEveryFirstMain()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Blinkmoth Urn"));
            for (var i = 0; i < 3; i++) game.Put(1, Artifact("Rock " + i));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(3));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That((game.Player(1).ManaPool.Total, game.Player(0).ManaPool.Total), Is.EqualTo((0, 0)));
        }

        [Test]
        public void VrenCountsTheExiled()
        {
            var game = new TestGame().Main();
            var vren = game.Put(0, Real("Vren, the Relentless"));
            var (a, b, own, token) = (game.Put(1, Creature(1, 1, "When this creature dies, you gain 5 life.")), game.Put(2, Bear), game.Put(0, Bear), game.Put(2, Creature(1, 1)));
            Effects(game).Destroy(new[] { a.InstanceId, b.InstanceId, own.InstanceId, vren.InstanceId });
            Finish(game);
            Assert.That((a.Zone, b.Zone, own.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard, 40)));
            game.Put(0, Real("Vren, the Relentless"));
            Effects(game).MoveCards(new[] { token.InstanceId }, ZoneType.Exile);
            GoTo(game, TurnStep.EndStep, 0);
            var rats = game.Named(0, "Rat");
            Assert.That((rats.Count, Stats(rats[0])), Is.EqualTo((3, (4, 4))));
        }

        [Test]
        public void MycotyrantCountsDescents()
        {
            var game = new TestGame().Main();
            var tyrant = game.Put(0, Real("The Mycotyrant"));
            game.Put(0, Creature(1, 1, "", "Fungus Saproling"));
            game.Put(0, Bear);
            Assert.That(Stats(tyrant), Is.EqualTo((2, 2)));
            for (var i = 0; i < 2; i++) game.PutOnTop(0, i == 0 ? Bear : Sorcery("You gain 1 life."));
            game.Resolve(0, Sorcery("Mill three cards."), "G");
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That((game.Named(0, "Fungus").Count, Stats(tyrant)), Is.EqualTo((2, (4, 4))), "The sorcery that was milled is no permanent card.");
        }

        [Test]
        public void NissaOfShadowedBoughsChecksTheCardOnly()
        {
            var game = new TestGame().Main();
            var nissa = game.Put(0, Real("Nissa of Shadowed Boughs"));
            Effects(game).AddCounters(nissa.InstanceId, "loyalty", 2);
            var lands = Enumerable.Range(0, 2).Select(i => game.Put(0, Forest)).ToList();
            var (cheap, dear) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, MockDecks.Creature("Giant", "{2}{G}", "Giant", 5, 5), ZoneType.Hand));
            game.Use(0, nissa, "put a creature card");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("Giant")), Is.False);
            Finish(game, "Bear");
            Assert.That((cheap.Zone, Counters(cheap)), Is.EqualTo((ZoneType.Battlefield, 2)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            nissa = game.Put(0, Real("Nissa of Shadowed Boughs"));
            Effects(game).AddCounters(lands[0].InstanceId, "+1/+1", 1);
            game.Use(0, nissa, "Untap target land", On(lands[0]));
            Finish(game, "Yes", "3/3");
            Assert.That((Stats(lands[0]), lands[0].Effective.HasType("Forest"), dear.Zone), Is.EqualTo(((4, 4), true, ZoneType.Hand)));
        }

        [Test]
        public void OnSerrasWingsMakesLegends()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.Put(0, Bear), game.Put(0, Bear));
            var one = game.Put(0, Real("On Serra's Wings"));
            Effects(game).Attach(one.InstanceId, a.InstanceId);
            game.Notice();
            Assert.That((a.Zone, b.Zone, Stats(a)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, (3, 3))));
            Effects(game).Attach(game.Put(0, Real("On Serra's Wings")).InstanceId, b.InstanceId);
            game.Notice();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "Which of them stays is asked once for the creatures and once for the Auras.");
            Finish(game);
            Assert.That(new[] { a, b }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(1));
        }

        [Test]
        public void HordeOfNotionsPlaysFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var horde = game.Put(0, Real("Horde of Notions"));
            var card = game.Put(0, MockDecks.Creature("Blaze", "{8}{R}", "Elemental", 7, 7, "Haste"), ZoneType.Graveyard);
            game.GiveMana(0, "WUBRG");
            game.Use(0, horde, "target Elemental", On(card));
            Finish(game, "Cast", "Play", "Yes");
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void VarchildsSurvivors()
        {
            var game = new TestGame().Main();
            var varchild = game.Put(0, Real("Varchild, Betrayer of Kjeldor"));
            game.Fight(varchild, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            var tokens = game.Named(1, "Survivor");
            Assert.That((tokens.Count, tokens.All(t => t.OwnerId == 1)), Is.EqualTo((3, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(tokens[0].InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(tokens[0].InstanceId, At(2))));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Kill(game, varchild);
            Assert.That(game.Named(0, "Survivor").Count, Is.EqualTo(3));
        }

        [Test]
        public void GoldenArgosyTakesItsCrew()
        {
            var game = new TestGame().Main();
            var (ship, crew, idle) = (game.Put(0, Real("Golden Argosy")), game.Put(0, Bear), game.Put(0, Creature(1, 1)));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == ship.InstanceId));
            Finish(game, "Bear");
            var crewed = crew.IsTapped ? crew : idle;
            var other = crewed == crew ? idle : crew;
            game.Attack((ship, At(1)));
            Finish(game);
            Assert.That((crewed.Zone, other.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            Effects(game).Destroy(new[] { ship.InstanceId });
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That((crewed.Zone, crewed.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void KaghaFromTheLibraryOnly()
        {
            var game = new TestGame().Main();
            var kagha = game.Put(0, Real("Kagha, Shadow Archdruid"));
            game.PutOnTop(0, Bear);
            var land = game.PutOnTop(0, Forest);
            var (old, thrown) = (game.Put(0, Forest, ZoneType.Graveyard), game.Player(0).Hand[0]);
            Effects(game).MoveCards(new[] { thrown.InstanceId }, ZoneType.Graveyard);
            game.Attack((kagha, At(1)));
            Finish(game);
            GoTo(game, TurnStep.PostcombatMain, 0);
            var playable = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Select(a => a.CardId).ToList();
            Assert.That((playable.Contains(land.InstanceId), playable.Contains(old.InstanceId), playable.Contains(thrown.InstanceId)), Is.EqualTo((true, false, false)));
            game.Submit(new PlayLand(0, land.InstanceId));
            game.GiveMana(0, "GC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(), Is.False, "Only once during each of your turns.");
        }

        [Test]
        public void IvyCopiesEvenACounteredSpell()
        {
            var game = new TestGame().Main();
            var ivy = game.Put(0, Real("Ivy, Gleeful Spellthief"));
            var (bear, foe) = (game.Put(1, Bear), game.Put(1, Bear));
            HandOver(game, 1);
            var spell = game.Cast(1, Instant("Put a +1/+1 counter on target creature."), "G", On(bear));
            Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Graveyard);
            Finish(game, "Copy", "Yes");
            Assert.That((Counters(ivy), Counters(bear)), Is.EqualTo((1, 0)));
            HandOver(game, 1);
            game.Cast(1, Instant("Put a +1/+1 counter on each of two target creatures."), "G", On(bear), On(foe));
            Finish(game, "Copy", "Yes");
            Assert.That((Counters(ivy), Counters(bear)), Is.EqualTo((1, 1)));
            HandOver(game, 0);
            game.Cast(0, Instant("Tap target creature. Put a +1/+1 counter on target creature you don't control."), "G", On(bear), On(bear));
            Finish(game, "Copy", "Yes");
            Assert.That(Counters(bear), Is.EqualTo(2));
        }

        [Test]
        public void VihaanWakesTheTreasures()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vihaan, Goldwaker"));
            game.Resolve(0, Sorcery("Create two Treasure tokens."), "G");
            Finish(game);
            var treasure = game.Named(0, "Treasure")[0];
            Effects(game).AddCounters(treasure.InstanceId, "+1/+1", 1);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Yes", "3/3");
            Assert.That((Stats(treasure), treasure.HasKeyword(Keyword.Haste), treasure.Effective.HasType("Treasure"), treasure.Effective.HasType("Construct")), Is.EqualTo(((4, 4), true, true, true)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == treasure.InstanceId), Is.True);
        }

        [Test]
        public void AltarOfThePantheonAddsDevotion()
        {
            var game = new TestGame().Main();
            var altar = game.Put(0, Real("Altar of the Pantheon"));
            game.Resolve(0, Sorcery("You gain life equal to your devotion to red and green."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == altar.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Put(0, Permanent("Legendary Enchantment", "You have no maximum hand size."));
            game.Put(0, Permanent("Legendary Creature — God", "Flying"));
            Effects(game).SetTapped(altar.InstanceId, false);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == altar.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((42, 2)));
        }

        [Test]
        public void KalitasDiesWithTheOthers()
        {
            var game = new TestGame().Main();
            var kalitas = game.Put(0, Real("Kalitas, Traitor of Ghet"));
            var (a, b) = (game.Put(1, Creature(1, 1, "When this creature dies, you gain 5 life.")), game.Put(2, Bear));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            Finish(game);
            Assert.That((a.Zone, b.Zone, kalitas.Zone, game.Named(0, "Zombie").Count, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard, 2, 40)));
        }

        [Test]
        public void TemporalExtortionAsksEverybody()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Real("Temporal Extortion"), "BBBB");
            while (game.State.PendingChoice == null) game.Pass();
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                asked.Add(game.State.PendingChoice.PlayerId);
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.StartsWith(asked.Last() == 1 || asked.Last() == 2 ? "Pay" : "Don't"))));
            }
            Finish(game);
            Assert.That((string.Join(",", asked), spell.Zone, game.Player(1).Life, game.Player(2).Life, game.Player(3).Life), Is.EqualTo(("0,1,2,3", ZoneType.Graveyard, 20, 20, 40)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }
        [Test]
        public void BlackCatKeepsTheStolenCards()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.PutOnTop(1, Sorcery("You gain 3 life.", "{U}{U}")), game.PutOnTop(1, Sorcery("You gain 6 life.", "{W}{W}")));
            var cat = game.Cast(0, Real("Black Cat, Cunning Thief"), "BBCCC");
            Finish(game, "3 life", "6 life", "P1");
            Assert.That((a.Zone, b.Zone, a.IsHidden), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Kill(game, cat);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GGGG");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == a.InstanceId));
            Finish(game);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == b.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(49));
        }

        [Test]
        public void SelfDestructHurtsItselfAnyway()
        {
            var game = new TestGame().Main();
            var (own, foe) = (game.Put(0, Creature(3, 5)), game.Put(1, Creature(2, 2)));
            game.Cast(0, Real("Self-Destruct"), "RC", On(own), On(foe));
            Effects(game).Destroy(new[] { foe.InstanceId });
            Finish(game);
            Assert.That(own.DamageMarked, Is.EqualTo(3));
            game.Cast(0, Real("Self-Destruct"), "RC", On(own), At(1));
            Effects(game).Destroy(new[] { own.InstanceId });
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void FirkraagLikesForcedAttackers()
        {
            var game = new TestGame().Main();
            var firkraag = game.Put(0, Real("Firkraag, Cunning Instigator"));
            var (goaded, forced, free) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1, "This creature attacks each combat if able.")), game.Put(1, Creature(1, 1)));
            game.Attack((firkraag, At(1)));
            Finish(game, goaded.Name);
            GoTo(game, TurnStep.PrecombatMain, 1);
            var hand = game.Player(0).Hand.Count;
            game.Attack((goaded, At(2)), (forced, At(2)), (free, At(2)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That((game.Player(0).Hand.Count - hand, Counters(firkraag)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void BeckettBrassCountsPiratesNotHits()
        {
            foreach (var pirates in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                var beckett = game.Put(0, Real("Admiral Beckett Brass"));
                var crew = Enumerable.Range(0, pirates).Select(i => game.Put(0, Creature(1, 1, "Double strike", "Pirate"))).ToList();
                var prize = game.Put(1, Artifact("Prize"));
                game.Attack(crew.Select(c => (c, At(1))).ToArray());
                GoTo(game, TurnStep.PostcombatMain, 0);
                Effects(game).Destroy(new[] { crew[0].InstanceId });
                GoTo(game, TurnStep.PrecombatMain, 1);
                Assert.That((prize.ControllerId, beckett.Zone), Is.EqualTo((pirates == 3 ? 0 : 1, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void OreskosExplorerCountsPlayers()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 1, 2, 2 }) game.Put(player, Forest);
            var plains = Enumerable.Range(0, 3).Select(i => game.PutOnTop(0, MockDecks.BasicLand('W'))).ToList();
            game.Cast(0, Real("Oreskos Explorer"), "WC");
            Finish(game, "Plains");
            Assert.That(plains.Count(c => c.Zone == ZoneType.Hand), Is.EqualTo(2));
        }

        [Test]
        public void ChampionOfThePathGivesTheCardBack()
        {
            var game = new TestGame().Main();
            var elemental = game.Put(0, Creature(1, 1, "", "Elemental"));
            var champion = game.Put(0, Real("Champion of the Path"), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.Submit(new CastSpell(0, champion.InstanceId));
            Finish(game);
            Assert.That((elemental.Zone, champion.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            var big = game.Cast(0, Creature(4, 4, "", "Elemental"), "G");
            while (big.Zone == ZoneType.Stack) game.Pass();
            Effects(game).AddCounters(big.InstanceId, "+1/+1", 1);
            Effects(game).Destroy(new[] { big.InstanceId });
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(3).Life, game.Player(0).Life), Is.EqualTo((35, 35, 40)));
            Kill(game, champion);
            Assert.That(elemental.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void EspersToMagiciteMakesAnArtifact()
        {
            var game = new TestGame().Main();
            var (giant, gone) = (game.Put(1, Creature(5, 5, "When this creature enters, you gain 4 life.\nThis creature enters with a +1/+1 counter on it."), ZoneType.Graveyard), game.Put(3, Forest, ZoneType.Graveyard));
            var own = game.Put(0, Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Espers to Magicite"), "BCCC");
            Finish(game, giant.Name);
            var token = game.Player(0).Battlefield.Single();
            Assert.That((token.Effective.HasType("Artifact"), token.Effective.HasType("Creature"), token.Effective.HasType("Beast"), Counters(token), game.Player(0).Life), Is.EqualTo((true, false, false, 1, 44)));
            Assert.That((giant.Zone, gone.Zone, own.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void ShowstopperSparesDevils()
        {
            var game = new TestGame().Main();
            var creatures = Enumerable.Range(0, 20).Select(i => game.Put(1, Creature(1, 1))).ToList();
            var devils = Enumerable.Range(0, 5).Select(i => game.Put(1, Creature(1, 1, "", "Devil"))).ToList();
            var rakdos = game.Cast(0, Real("Rakdos, the Showstopper"), "BRCCCC");
            Finish(game);
            Assert.That((devils.All(d => d.Zone == ZoneType.Battlefield), rakdos.Zone), Is.EqualTo((true, ZoneType.Battlefield)));
            Assert.That(creatures.Count(c => c.Zone == ZoneType.Graveyard), Is.InRange(2, 18));
        }

        [Test]
        public void WatchfulRadstagEvolves()
        {
            var game = new TestGame().Main();
            var elk = game.Put(0, Real("Watchful Radstag"));
            game.Cast(0, Creature(2, 2), "G");
            Finish(game);
            game.Resolve(0, Sorcery("Put a +1/+1 counter on target creature."), "G", On(elk));
            Finish(game);
            Assert.That(game.Named(0, "Watchful Radstag").Count, Is.EqualTo(1));
            game.Cast(0, Creature(1, 9), "G");
            Finish(game);
            var all = game.Named(0, "Watchful Radstag");
            Assert.That((Counters(elk), all.Count, all.Where(c => c != elk).Sum(Counters)), Is.EqualTo((2, 2, 0)));
        }

        [Test]
        public void WatchfulRadstagThatIsGoneDoesNotEvolve()
        {
            var game = new TestGame().Main();
            var elk = game.Put(0, Real("Watchful Radstag"));
            var big = game.Cast(0, Creature(5, 5), "G");
            while (big.Zone == ZoneType.Stack) game.Pass();
            Effects(game).Destroy(new[] { elk.InstanceId });
            Finish(game);
            Assert.That(game.Named(0, "Watchful Radstag"), Is.Empty);
        }

        [Test]
        public void ReidaneCountsX()
        {
            var game = new TestGame().Main();
            game.Put(1, Two("Reidane, God of the Worthy"));
            var (x, giant) = (game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand), game.Put(0, MockDecks.Creature("Giant", "{4}{G}", "Giant", 5, 5), ZoneType.Hand));
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, x.InstanceId, x: 2));
            Finish(game);
            var other = game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.AssertRejected(new CastSpell(0, other.InstanceId, x: 3), "");
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, other.InstanceId, x: 3));
            Finish(game);
            game.GiveMana(0, "GCCCC");
            game.Submit(new CastSpell(0, giant.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, giant.Zone), Is.EqualTo((45, ZoneType.Battlefield)));
        }

        [Test]
        public void BansByManaValueCountX()
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("Your opponents can't cast spells with mana value 3 or less."));
            var spell = game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand);
            bool CanCast() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId);
            game.GiveMana(0, "GCC");
            Assert.That(CanCast(), Is.False);
            game.GiveMana(0, "C");
            Assert.That(CanCast(), Is.True);
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 2), "X");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Assert.That(game.Options.Count(o => o.StartsWith("X = ")), Is.EqualTo(1));
            Finish(game, "X = 3");
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void ReductionsByManaValueCountX()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Spells you cast with mana value 5 or greater cost {2} less to cast."));
            var spell = game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 3), "X");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 4));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((44, 0)));
        }

        [Test]
        public void ValkmiraPreventsOneFromEachSource()
        {
            var game = new TestGame().Main();
            var shield = game.Put(1, Two("Reidane, God of the Worthy"), ZoneType.Hand);
            HandOver(game, 1);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "WCCC");
            game.Submit(new CastSpell(1, shield.InstanceId, 1));
            Finish(game);
            var bear = game.Put(1, Creature(1, 3));
            GoTo(game, TurnStep.PrecombatMain, 2);
            var (a, b) = (game.Put(2, Creature(3, 3)), game.Put(2, Creature(1, 1)));
            game.Cast(2, Instant("~ deals 2 damage to target creature."), "G", On(bear));
            Finish(game);
            Assert.That(bear.DamageMarked, Is.Zero, "Nobody paid for the shield's second ability.");
            game.Resolve(2, Sorcery("~ deals 2 damage to each creature and each player."), "G");
            Assert.That((bear.DamageMarked, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((1, 39, 38)));
            b = game.Put(2, Creature(1, 1));
            game.Attack((a, At(1)), (b, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 2);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void RibtrussRoasterRemembersItsCounters()
        {
            var game = new TestGame().Main();
            var food = Enumerable.Range(0, 2).Select(i => game.Put(0, Creature(1, 1))).ToList();
            var troll = game.Cast(0, Real("Ribtruss Roaster"), "GCCCC");
            Finish(game, food[0].Name);
            Assert.That(Counters(troll), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            Effects(game).Destroy(new[] { troll.InstanceId });
            Finish(game);
            Assert.That(game.Named(0, "Pest").Count, Is.EqualTo(2));
            Kill(game, game.Named(0, "Pest").ToArray());
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void InfernoReachesExactlyTwenty()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Inferno of the Star Mounts"));
            Effects(game).AddCounters(dragon.InstanceId, "+1/+1", 13);
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn."), "G", On(dragon));
            Finish(game);
            Assert.That((dragon.Power, game.Player(1).Life), Is.EqualTo((20, 40)));
            game.GiveMana(0, "RR");
            game.Use(0, dragon, "+1/+0");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "It became 21.");
            game.Resolve(0, Instant("Target creature gets -2/-0 until end of turn."), "G", On(dragon));
            game.Use(0, dragon, "+1/+0");
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(20));
        }

        [Test]
        public void AleshaBringsAnybodyBack()
        {
            var game = new TestGame().Main();
            var alesha = game.Put(0, Real("Alesha, Who Smiles at Death"));
            var (wall, big) = (game.Put(0, Creature(1, 5, "Defender\nThis creature enters with three +1/+1 counters on it."), ZoneType.Graveyard), game.Put(0, Creature(3, 3), ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.GiveMana(0, "WB");
            game.Attack((alesha, At(1)));
            Finish(game, "Pay", "Yes", "P2", wall.Name);
            Assert.That((wall.Zone, wall.IsTapped, wall.Power, big.Zone), Is.EqualTo((ZoneType.Battlefield, true, 4, ZoneType.Graveyard)));
            Assert.That(game.State.Combat.Attackers.Single(a => a.CardId == wall.InstanceId).Target, Is.EqualTo(At(2)));
        }

        [Test]
        public void SkyfisherSpiderInTwoSteps()
        {
            var game = new TestGame().Main();
            var (bear, foe) = (game.Put(0, Bear), game.Put(1, Artifact("Rock")));
            var spider = game.Cast(0, Real("Skyfisher Spider"), "BGCC");
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Sacrifice", "Yes", "Rock");
            Assert.That((bear.Zone, foe.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            Effects(game).Destroy(new[] { spider.InstanceId });
            Finish(game, "Yes", "Gain");
            Assert.That((game.Player(0).Life, spider.Zone), Is.EqualTo((42, ZoneType.Exile)));
        }

        [Test]
        public void SarkhanBecomesADragonForATurn()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Creature(4, 4, "", "Dragon"), ZoneType.Hand);
            var sarkhan = game.Cast(0, Real("Sarkhan, Dragon Ascendant"), "RC");
            Finish(game, "Reveal", "Behold", dragon.Name, "Yes");
            Assert.That((game.Named(0, "Treasure").Count, dragon.Zone), Is.EqualTo((1, ZoneType.Hand)));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, dragon.InstanceId));
            Finish(game);
            Assert.That((Stats(sarkhan), sarkhan.Effective.HasType("Dragon"), sarkhan.Effective.HasType("Druid"), sarkhan.HasKeyword(Keyword.Flying)), Is.EqualTo(((3, 3), true, true, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((Stats(sarkhan), sarkhan.HasKeyword(Keyword.Flying)), Is.EqualTo(((3, 3), false)));
        }

        [Test]
        public void KaitoShizukiHidesOnce()
        {
            var game = new TestGame().Main();
            var kaito = game.Cast(0, Real("Kaito Shizuki"), "UBC");
            Finish(game);
            game.Use(0, kaito, "Ninja");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Battlefield.Contains(kaito), Is.False);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).Battlefield.Contains(kaito), kaito.Loyalty), Is.EqualTo((true, 1)));
            var ninja = game.Named(0, "Ninja").Single();
            game.Attack((ninja, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            var hand = game.Player(0).Hand.Count;
            game.Use(0, kaito, "Draw a card");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1), "Nothing is discarded after an attack.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Battlefield.Contains(kaito), Is.True);
        }

        [Test]
        public void CrabominationEmergesFromAnArtifact()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            var (rock, bear) = (game.Put(0, Artifact("Rock", 9)), game.Put(0, Bear));
            var (dead, hand, top) = (game.Put(1, Forest, ZoneType.Graveyard), game.Put(1, Sorcery("You gain 8 life.", "{7}{W}"), ZoneType.Hand), game.PutOnTop(1, Bear));
            var crab = game.Put(0, Real("Crabomination"), ZoneType.Hand);
            game.GiveMana(0, "BB");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == crab.InstanceId));
            Finish(game, "Rock", "P1", "8 life");
            Assert.That((rock.Zone, bear.Zone, dead.Zone, top.Zone, hand.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard, 48)));
        }

        [Test]
        public void LongRiverLurkerBlinksTheAttacker()
        {
            var game = new TestGame().Main();
            var (bear, wall) = (game.Put(0, Creature(2, 2, "When this creature enters, you gain 3 life.")), game.Put(1, Creature(0, 5)));
            game.Cast(0, Real("Long River Lurker"), "UCC");
            Finish(game, bear.Name);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Exile", "Yes");
            Assert.That((game.Player(1).Life, game.Player(0).Life, bear.Zone, bear.IsTapped, wall.DamageMarked), Is.EqualTo((38, 43, ZoneType.Battlefield, false, 0)));
        }

        [Test]
        public void JoltedAwakePaysEnergy()
        {
            var game = new TestGame().Main();
            var (cheap, dear) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, MockDecks.Creature("Giant", "{4}{G}", "Giant", 5, 5), ZoneType.Graveyard));
            game.Cast(0, Real("Jolted Awake"), "W", On(dear));
            Finish(game, "Pay", "Yes");
            Assert.That((dear.Zone, game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Graveyard, 2)));
            game.Cast(0, Real("Jolted Awake"), "W", On(cheap));
            Finish(game, "Pay", "Yes");
            Assert.That((cheap.Zone, game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        [Test]
        public void ArcumDagssonAsksTheController()
        {
            var game = new TestGame().Main();
            var arcum = game.Put(0, Real("Arcum Dagsson"));
            var golem = game.Put(1, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "This creature can't be sacrificed.", 1, 1));
            var rock = game.PutOnTop(1, Artifact("Rock", 9));
            game.Use(0, arcum, "controller sacrifices", On(golem));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "Rock", "Search", "Yes");
            Assert.That((golem.Zone, rock.Zone, rock.ControllerId), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void DranaLetsTheDefenderChoose()
        {
            var game = new TestGame().Main();
            var drana = game.Put(0, Real("Drana, the Last Bloodchief"));
            var (one, two, legend) = (game.Put(0, Named("One", 1, 1), ZoneType.Graveyard), game.Put(0, Named("Two", 2, 2), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Boss", "{G}", "Legendary Creature — Elf", "", 9, 9), ZoneType.Graveyard));
            game.Attack((drana, At(2)));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Any(o => o.Contains("Boss"))), Is.EqualTo((2, false)));
            Finish(game, "One");
            Kill(game, drana);
            Assert.That((one.Zone, one.ControllerId, Counters(one), one.Effective.HasType("Vampire"), one.Effective.HasType("Beast"), two.Zone, legend.Zone),
                Is.EqualTo((ZoneType.Battlefield, 0, 1, true, true, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void BenevolentOfferingCountsDoomedSpirits()
        {
            var game = new TestGame().Main();
            game.Put(3, Enchantment("Creatures you don't control get -1/-1."));
            game.Cast(0, Real("Benevolent Offering"), "WCCC");
            Finish(game, "P1");
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Named(0, "Spirit").Count), Is.EqualTo((46, 46, 0)));
        }

        [Test]
        public void VaultTwelveCountsAllPlayers()
        {
            var game = new TestGame().Main();
            var saga = game.Cast(0, Real("Vault 12: The Necropolis"), "BBCCCC");
            Finish(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).GetCounters("rad")).ToList(), Is.EqualTo(new[] { 3, 3, 3, 3 }));
            foreach (var player in Enumerable.Range(0, 4)) game.PutOnTop(player, Forest);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var left = Enumerable.Range(0, 4).Sum(p => game.Player(p).GetCounters("rad"));
            Assert.That((left, game.Named(0, "Zombie Mutant").Count, saga.GetCounters("lore")), Is.EqualTo((12, 12, 2)), "Only lands were milled, so no rad counter went away.");
        }

        [Test]
        public void VirulentSliversEachPoison()
        {
            var game = new TestGame().Main();
            var a = game.Put(0, Real("Virulent Sliver"));
            game.Put(0, Real("Virulent Sliver"));
            Effects(game).AddCounters(a.InstanceId, "+1/+1", 4);
            game.Fight(a, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).PoisonCounters, game.Player(1).Life), Is.EqualTo((2, 35)));
        }

        [Test]
        public void TeysaCountsPlayersWhoAreGone()
        {
            var game = new TestGame().Main();
            var teysa = game.Put(0, Real("Teysa, Opulent Oligarch"));
            Effects(game).ChangeLife(1, -40);
            Effects(game).ChangeLife(2, -1);
            game.Notice();
            Assert.That(game.Player(1).HasLost, Is.True);
            GoTo(game, TurnStep.EndStep, 0);
            var clues = game.Named(0, "Clue");
            Assert.That(clues.Count, Is.EqualTo(2));
            Effects(game).Destroy(clues.Select(c => c.InstanceId).ToList());
            Finish(game);
            Assert.That((game.Named(0, "Spirit").Count, teysa.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [Test]
        public void CloudReducesGenericEquipCosts()
        {
            var game = new TestGame().Main();
            var (cloud, bear) = (game.Put(0, Real("Cloud, Planet's Champion")), game.Put(0, Bear));
            var (plain, colored) = (game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {2}")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {G}")));
            game.AssertRejected(new ActivateAbility(0, plain.InstanceId, 0, new[] { On(bear) }), "");
            game.AssertRejected(new ActivateAbility(0, colored.InstanceId, 0, new[] { On(cloud) }), "");
            game.Use(0, plain, "Equip", On(cloud));
            Finish(game);
            Assert.That((Stats(cloud), cloud.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo(((5, 5), true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((cloud.HasKeyword(Keyword.DoubleStrike), cloud.HasKeyword(Keyword.Indestructible)), Is.EqualTo((false, false)));
        }

        [Test]
        public void FallajiWayfarerIsAlwaysMulticolored()
        {
            var game = new TestGame().Main();
            var definition = MockDecks.Card("Fallaji Wayfarer", "{2}{G}", "Creature — Human Scout", Real("Fallaji Wayfarer").OracleText, 2, 4);
            definition.Colors = new[] { "W", "U", "B", "R", "G" }; // As in the official data.
            var scout = game.Put(0, definition);
            var other = game.PutOnTop(0, definition);
            game.PutOnTop(0, Bear);
            game.Cast(0, Sorcery("Search your library for a multicolored card, reveal it, put it into your hand, then shuffle."), "G");
            Finish(game, "Fallaji");
            Assert.That((other.Zone, scout.Effective.Colors.Count), Is.EqualTo((ZoneType.Hand, 5)));
            game.Put(0, Creature(1, 1));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, other.InstanceId));
            Finish(game);
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield), "Two creatures paid the rest.");
        }

        [Test]
        public void RoccoFeedsEveryPlayer()
        {
            var game = new TestGame().Main();
            var rocco = game.Put(0, Real("Rocco, Street Chef"));
            var cards = Enumerable.Range(0, 4).Select(p => game.PutOnTop(p, p == 1 ? Forest : Sorcery("You gain 1 life."))).ToList();
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(cards.All(c => c.Zone == ZoneType.Exile), Is.True);
            game.Submit(new PlayLand(1, cards[1].InstanceId));
            Finish(game, "Rocco");
            Assert.That((Counters(rocco), game.Named(0, "Food").Count), Is.EqualTo((1, 1)));
            game.GiveMana(1, "GGG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(c => c.CardId == cards[2].InstanceId), Is.False);
            Effects(game).Destroy(new[] { rocco.InstanceId });
            GoTo(game, TurnStep.PrecombatMain, 2);
            game.GiveMana(2, "G");
            game.Submit(new CastSpell(2, cards[2].InstanceId));
            Finish(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(41));
        }

        [Test]
        public void TwinsOfDiscordAddBloodthirst()
        {
            var game = new TestGame().Main();
            var twins = game.Put(0, Real("Twins of Discord"));
            var (odd, even) = (game.Put(1, Artifact("Golem", 3)), game.Put(1, Bear));
            game.Resolve(0, Instant("~ deals 1 damage to target player."), "G", At(2));
            var eldrazi = game.Cast(0, MockDecks.Card("Spawn", "{1}", "Creature — Eldrazi", "Bloodthirst 1", 1, 1), "C");
            Finish(game);
            Assert.That(Counters(eldrazi), Is.EqualTo(3));
            game.Attack((twins, At(1)));
            Finish(game, "Even", "even");
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(even.InstanceId, twins.InstanceId)), "");
            Assert.That(odd.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void FryingPanFindsItsHalfling()
        {
            var game = new TestGame().Main();
            var pan = game.Cast(0, Real("Field-Tested Frying Pan"), "WCC");
            Finish(game);
            var halfling = game.Named(0, "Halfling").Single();
            Assert.That((pan.AttachedToId.Value, game.Named(0, "Food").Count), Is.EqualTo((halfling.InstanceId, 1)));
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            Finish(game);
            Assert.That(Stats(halfling), Is.EqualTo((4, 4)));
        }

        [Test]
        public void SawhornNemesisDoublesAfterTheDivision()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Sawhorn Nemesis"), "RCCC");
            Finish(game, "P1");
            var (attacker, blocker) = (game.Put(0, Creature(5, 5, "Trample")), game.Put(1, Creature(2, 2)));
            game.Fight(attacker, At(1), blocker);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, attacker.DamageMarked), Is.EqualTo((34, 2)));
        }
    }
}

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
    /// <summary>What the official rulings say about the cards ranked 8,201 to 9,300.</summary>
    public sealed class RulingTests8201To9300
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
        // ---- Places 8,201 to 8,250 ----

        [Test]
        public void MassPolymorphFindsWhatIsThere()
        {
            var game = new TestGame().Main();
            var old = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear)).ToArray();
            var giant = game.PutOnTop(0, Named("Giant", 5, 5));
            game.PutOnTop(0, MockDecks.BasicLand('G'));
            var warden = game.PutOnTop(0, Creature(1, 1, "Whenever another creature enters, you gain 1 life."));
            var life = game.Player(0).Life;
            game.Resolve(0, Real("Mass Polymorph"), "UCCCCC");
            Finish(game);
            Assert.That((old.All(c => c.Zone == ZoneType.Exile), giant.Zone, warden.Zone, game.Player(0).Life - life), Is.EqualTo((true, ZoneType.Battlefield, ZoneType.Battlefield, 1)), "Both enter at the same time.");
        }

        [Test]
        public void MassPolymorphStopsAfterEnoughCreatures()
        {
            var game = new TestGame().Main();
            game.Put(0, Bear);
            var other = game.PutOnTop(0, Named("Other", 5, 5));
            var giant = game.PutOnTop(0, Named("Giant", 5, 5));
            game.PutOnTop(0, MockDecks.BasicLand('G'));
            game.Resolve(0, Real("Mass Polymorph"), "UCCCCC");
            Assert.That((giant.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library)));
        }

        [Test]
        public void LullmageMentorCountersWithSevenMerfolk()
        {
            var game = new TestGame().Main();
            var mentor = game.Put(0, Real("Lullmage Mentor"));
            for (var i = 0; i < 6; i++) game.Put(0, Creature(1, 1, "", "Merfolk"));
            var spell = game.Cast(0, Sorcery("You gain 1 life.", "{0}"), "");
            game.Use(0, mentor, "Counter", On(spell));
            var life = game.Player(0).Life;
            Finish(game);
            Assert.That((spell.Zone, mentor.IsTapped, game.Named(0, "Merfolk").Count, game.Player(0).Life - life), Is.EqualTo((ZoneType.Graveyard, true, 1, 0)));
        }

        [Test]
        public void LullmageMentorDoesNotSeeASpellWithoutItsTarget()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lullmage Mentor"));
            var bear = game.Put(0, Bear);
            HandOver(game, 1);
            game.Cast(1, TestCards.LightningBolt, "R", On(bear));
            Effects(game).Sacrifice(new[] { bear.InstanceId });
            Finish(game);
            Assert.That(game.Named(0, "Merfolk").Count, Is.EqualTo(0), "It did not resolve, but nothing countered it.");
        }

        [Test]
        public void ManOWarAloneReturnsItself()
        {
            var game = new TestGame().Main();
            var war = game.Resolve(0, Real("Man-o'-War"), "UCC");
            Finish(game);
            Assert.That(war.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [TestCase("This creature's power and toughness are each equal to the number of lands you control.", 0, true)]
        [TestCase("This creature gets +1/+1 for each land you control.", 0, false)]
        [TestCase("", 1, true)]
        [TestCase("", 2, false)]
        public void RapidAugmenterLooksAtTheBasePower(string text, int power, bool isFast)
        {
            var game = new TestGame().Main();
            var otter = game.Put(0, Real("Rapid Augmenter"));
            game.Put(0, Enchantment("Creatures you control get +2/+2."));
            game.Put(0, MockDecks.BasicLand('G'));
            var creature = game.Resolve(0, MockDecks.Creature("New", "{0}", "Beast", power, power, text), "");
            Finish(game);
            Assert.That((creature.HasKeyword(Keyword.Haste), Counters(otter)), Is.EqualTo((isFast, 0)), "It was cast.");
        }

        [Test]
        public void RapidAugmenterGrowsWithTokens()
        {
            var game = new TestGame().Main();
            var otter = game.Put(0, Real("Rapid Augmenter"));
            var blocker = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Create two 1/1 green Elf creature tokens.", "{0}"), "");
            Finish(game);
            Assert.That((Counters(otter), game.Named(0, "Elf").All(e => e.HasKeyword(Keyword.Haste))), Is.EqualTo((2, true)));
            game.Attack((otter, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(blocker.InstanceId, otter.InstanceId)), Is.Not.Null);
        }

        [Test]
        public void BoggartCursecrafterDiesWithItsGoblins()
        {
            var game = new TestGame().Main();
            var crafter = game.Put(0, Real("Boggart Cursecrafter"));
            var (one, two) = (game.Put(0, Named("One", 1, 1, "Goblin")), game.Put(0, Named("Two", 1, 1, "Goblin")));
            var life = game.Player(2).Life;
            Kill(game, crafter, one, two);
            Assert.That(life - game.Player(2).Life, Is.EqualTo(2));
        }

        [Test]
        public void OriCountsWhatIsReallyDestroyed()
        {
            var game = new TestGame().Main();
            var peace = game.Put(1, Enchantment("If a card would be put into a graveyard from anywhere, exile it instead."));
            var solid = game.Put(1, Permanent("Artifact", "Indestructible"));
            var (relic, own) = (game.Put(2, Artifact("Relic")), game.Put(0, Artifact("Own")));
            var life = game.Player(0).Life;
            game.Resolve(0, Real("Ori, Plate Stacker"), "WWCCCCC");
            Finish(game);
            Assert.That((peace.Zone, solid.Zone, relic.Zone, own.Zone, game.Player(0).Life - life), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, ZoneType.Exile, ZoneType.Battlefield, 2)));
        }

        [TestCase("{2}{G}", 3)]
        [TestCase("{X}{G}", 1)]
        public void YunasWhistleChoosesItsTargetLater(string cost, int counters)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var giant = game.PutOnTop(0, MockDecks.Creature("Giant", cost, "Giant", 5, 5));
            var land = game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.Cast(0, Real("Yuna's Whistle"), "GGC");
            game.PassAround();
            Assert.That((giant.Zone, land.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Hand, ZoneType.Library, 1)));
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(counters));
        }

        [Test]
        public void MiaraPaysOnceForEachElf()
        {
            var game = new TestGame().Main();
            var miara = game.Put(0, Real("Miara, Thorn of the Glade"));
            var (one, two) = (game.Put(0, Named("One", 1, 1, "Elf")), game.Put(0, Named("Two", 1, 1, "Elf")));
            game.GiveMana(0, "BB");
            var (life, hand) = (game.Player(0).Life, game.Player(0).Hand.Count);
            Kill(game, miara, one, two);
            Assert.That((life - game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((2, 2)), "Three abilities, and mana for two.");
        }

        [TestCase(true, ZoneType.Battlefield)]
        [TestCase(false, ZoneType.Hand)]
        public void MatterReshaperNeedsSomethingToEnchant(bool hasCreature, ZoneType expected)
        {
            var game = new TestGame().Main();
            var bear = hasCreature ? game.Put(1, Bear) : null;
            var aura = game.PutOnTop(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            Kill(game, game.Put(0, Real("Matter Reshaper")));
            Assert.That((aura.Zone, aura.AttachedToId ?? 0), Is.EqualTo((expected, bear?.InstanceId ?? 0)));
        }

        [TestCase("{2}{G}", true, ZoneType.Battlefield)]
        [TestCase("{2}{G}", false, ZoneType.Hand)]
        [TestCase("{3}{G}", true, ZoneType.Hand)]
        public void MatterReshaperGivesTheCardInAnyCase(string cost, bool wants, ZoneType expected)
        {
            var game = new TestGame().Main();
            var top = game.PutOnTop(0, MockDecks.Card("Top", cost, "Artifact", ""));
            Effects(game).Destroy(new[] { game.Put(0, Real("Matter Reshaper")).InstanceId });
            if (wants) Finish(game); else Finish(game, "No", "Don't", "hand");
            Assert.That(top.Zone, Is.EqualTo(expected));
        }

        [Test]
        public void NeerdivMillsWithItsLastPower()
        {
            var game = new TestGame().Main();
            var neerdiv = game.Put(0, Real("Neerdiv, Devious Diver"));
            game.Attack((neerdiv, At(1)));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.Target.PlayerId == 2));
            game.Resolve(0, Instant("Target creature gets +3/+0 until end of turn.", "{0}"), "", On(neerdiv));
            Effects(game).Destroy(new[] { neerdiv.InstanceId });
            Finish(game);
            Assert.That(game.Player(2).Graveyard.Count, Is.EqualTo(5));
        }

        [Test]
        public void NeerdivDrawsBeforeTheSpellFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var neerdiv = game.Put(0, Real("Neerdiv, Devious Diver"));
            var spell = game.Put(0, Sorcery("You gain 3 life.\nFlashback {0}", "{G}"), ZoneType.Graveyard);
            var (life, hand) = (game.Player(0).Life, game.Player(0).Hand.Count);
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Flashback"));
            game.Notice();
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count - hand, Counters(neerdiv), game.Player(0).Life - life), Is.EqualTo((1, 1, 0)));
            var cycler = game.Put(0, Creature(1, 1, "{1}, Exile this card from your graveyard: You gain 1 life."), ZoneType.Graveyard);
            game.GiveMana(0, "C");
            game.Use(0, cycler, "Exile");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, Counters(neerdiv)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void AdaptiveTrainingPostCopiesTheNextSpell()
        {
            var game = new TestGame().Main();
            var post = game.Put(0, Real("Adaptive Training Post"));
            for (var i = 0; i < 4; i++)
            {
                game.Resolve(0, Sorcery("You gain 1 life.", "{0}"), "");
                Finish(game);
            }
            Assert.That(post.GetCounters("charge"), Is.EqualTo(3), "Not more than three.");
            game.Use(0, post, "Remove");
            game.ResolveStack();
            var life = game.Player(0).Life;
            var spell = game.Put(0, Sorcery("Choose one —\n• You gain 5 life.\n• You gain 100 life.", "{0}"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0 }));
            Finish(game);
            Assert.That((game.Player(0).Life - life, post.GetCounters("charge")), Is.EqualTo((10, 1)), "The copy has the same mode.");
            game.Resolve(0, Sorcery("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(0).Life - life, Is.EqualTo(11), "Only the next one is copied.");
        }

        [Test]
        public void TasigurAsksAnOpponentAfterMilling()
        {
            var game = new TestGame().Main();
            var tasigur = game.Put(0, Real("Tasigur, the Golden Fang"));
            var old = game.Put(0, Artifact("Old"), ZoneType.Graveyard);
            var (one, two) = (game.PutOnTop(0, Artifact("One")), game.PutOnTop(0, Artifact("Two")));
            game.GiveMana(0, "GGCC");
            game.Use(0, tasigur, "Mill");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, one.Zone, two.Zone), Is.EqualTo((0, ZoneType.Graveyard, ZoneType.Graveyard)));
            game.Choose(game.Options.FindIndex(o => o.Contains("P2")));
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((2, 3)));
            game.Choose(game.Options.FindIndex(o => o.Contains("Old")));
            Assert.That((old.Zone, one.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void AvoidFateProtectsPermanents()
        {
            var game = new TestGame().Main();
            var (bear, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var fate = game.Put(0, Real("Avoid Fate"), ZoneType.Hand);
            HandOver(game, 1);
            var atMe = game.Cast(1, TestCards.LightningBolt, "R", At(0));
            HandOver(game, 0);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, fate.InstanceId, 0, new[] { On(atMe) }), "");
            game.ResolveStack();
            HandOver(game, 1);
            var atTheirs = game.Cast(1, TestCards.LightningBolt, "R", On(theirs));
            HandOver(game, 0);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, fate.InstanceId, 0, new[] { On(atTheirs) }), "");
            game.ResolveStack();
            HandOver(game, 1);
            var atBear = game.Cast(1, TestCards.LightningBolt, "R", On(bear));
            HandOver(game, 0);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, fate.InstanceId, 0, new[] { On(atBear) }));
            game.ResolveStack();
            Assert.That((bear.Zone, theirs.Zone, atBear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void OketraStaysInCombat()
        {
            var game = new TestGame().Main();
            var oketra = game.Put(0, Real("Oketra the True"));
            var others = new[] { game.Put(0, Bear), game.Put(0, Bear) }.ToList();
            Assert.That(LegalActionGenerator.GetPossibleAttacks(game.State, 0).Any(a => a.AttackerId == oketra.InstanceId), Is.False);
            others.Add(game.Put(0, Bear));
            game.Attack((oketra, At(1)));
            Kill(game, others.ToArray());
            var life = game.Player(1).Life;
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(life - game.Player(1).Life, Is.EqualTo(6));
        }

        [Test]
        public void AngelOfGlorysRiseExilesAHumanZombie()
        {
            var game = new TestGame().Main();
            var ghoul = game.Put(0, MockDecks.Card("Ghoul", "{B}", "Creature — Human Zombie", "", 2, 2));
            var (theirs, dead) = (game.Put(1, Creature(2, 2, "", "Zombie")), game.Put(0, Creature(2, 2, "", "Zombie"), ZoneType.Graveyard));
            var (human, hers) = (game.Put(0, Creature(1, 1, "", "Human"), ZoneType.Graveyard), game.Put(1, Creature(1, 1, "", "Human"), ZoneType.Graveyard));
            game.Resolve(0, Real("Angel of Glory's Rise"), "WWCCCCC");
            Finish(game);
            Assert.That((ghoul.Zone, theirs.Zone, dead.Zone, human.Zone, hers.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void TajicProtectsOthersWhileItDies()
        {
            var game = new TestGame().Main();
            var (tajic, bear, theirs) = (game.Put(0, Real("Tajic, Legion's Edge")), game.Put(0, Bear), game.Put(1, Bear));
            HandOver(game, 1);
            game.Resolve(1, Instant("This spell deals 3 damage to each creature.", "{0}"), "");
            Assert.That((tajic.Zone, bear.Zone, theirs.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void GwenStacyKeepsHerCardAsGhostSpider()
        {
            var game = new TestGame().Main();
            var top = game.PutOnTop(0, Artifact("Web", 0));
            var gwen = game.Resolve(0, Two("Gwen Stacy"), "RC");
            Finish(game);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "URWCC");
            game.Use(0, gwen, "Transform");
            game.ResolveStack();
            Assert.That(gwen.Name, Is.EqualTo("Ghost-Spider"));
            game.Submit(new CastSpell(0, top.InstanceId));
            Finish(game);
            Assert.That((top.Zone, Counters(gwen)), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void GwenStacysCardIsLostWithHer()
        {
            var game = new TestGame().Main();
            var top = game.PutOnTop(0, Artifact("Web", 0));
            var gwen = game.Resolve(0, Two("Gwen Stacy"), "RC");
            Finish(game);
            Take(game, 1, gwen);
            game.AssertRejected(new CastSpell(0, top.InstanceId), "");
        }

        [Test]
        public void GardenizeCountsItsLastCounters()
        {
            var game = new TestGame();
            var garden = game.Put(0, Real("Gardenize"));
            Effects(game).AddCounters(garden.InstanceId, "charge", 3);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Destroy(new[] { garden.InstanceId });
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Units.Count(u => u.Type == ManaType.G), Is.EqualTo(3));
        }

        [Test]
        public void SurveyorsScopeCountsPlayers()
        {
            var game = new TestGame().Main();
            var scope = game.Put(0, Real("Surveyor's Scope"));
            foreach (var (player, lands) in new[] { (0, 1), (1, 3), (2, 3), (3, 2) }) for (var i = 0; i < lands; i++) game.Put(player, MockDecks.BasicLand('W'));
            game.Use(0, scope, "Search");
            Finish(game);
            Assert.That(game.Named(0, "Forest").Count, Is.EqualTo(2));
        }

        [Test]
        public void GoblinBushwhackerHelpsWhoIsThere()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var goblin = game.Put(0, Real("Goblin Bushwhacker"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, goblin.InstanceId, option: "Kicker"));
            Finish(game);
            var late = game.Put(0, Bear);
            Assert.That((Stats(bear), Stats(goblin), Stats(late), late.HasKeyword(Keyword.Haste)), Is.EqualTo(((3, 2), (2, 1), (2, 2), false)));
        }

        [Test]
        public void ConjurersMantleRemembersTheTypes()
        {
            var game = new TestGame().Main();
            var (goblin, mantle) = (game.Put(0, Named("Scout", 1, 1, "Goblin")), game.Put(0, Real("Conjurer's Mantle")));
            Effects(game).Attach(mantle.InstanceId, goblin.InstanceId);
            var (other, elf) = (game.PutOnTop(0, Named("Other", 1, 1, "Goblin")), game.PutOnTop(0, Named("Elf", 1, 1, "Elf")));
            game.Attack((goblin, At(1)));
            Effects(game).Destroy(new[] { goblin.InstanceId });
            Finish(game, "Other");
            Assert.That((other.Zone, elf.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Library)));
        }

        [TestCase("This creature enters with two +1/+1 counters on it.", 0)]
        [TestCase("", 1)]
        public void WispdrinkerVampireLooksAsACreatureEnters(string text, int lost)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Wispdrinker Vampire"));
            var life = game.Player(1).Life;
            var small = game.Resolve(0, MockDecks.Creature("Small", "{0}", "Elf", 1, 1, text), "");
            game.Notice();
            if (game.State.Stack.Count > 0) game.Resolve(0, Instant("Target creature gets +3/+3 until end of turn.", "{0}"), "", On(small));
            Finish(game);
            Assert.That(life - game.Player(1).Life, Is.EqualTo(lost));
        }

        [Test]
        public void MirrorwingDragonSharesASpell()
        {
            var game = new TestGame().Main();
            var (dragon, bear) = (game.Put(0, Real("Mirrorwing Dragon")), game.Put(0, Bear));
            var hidden = game.Put(0, Creature(1, 1, "Shroud"));
            var theirs = game.Put(1, Bear);
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn.", "{0}"), "", On(dragon));
            Finish(game);
            Assert.That((Stats(dragon), Stats(bear), Stats(hidden), Stats(theirs)), Is.EqualTo(((5, 6), (3, 3), (1, 1), (2, 2))));
        }

        [Test]
        public void MirrorwingDragonTurnsAMurderAround()
        {
            var game = new TestGame().Main();
            var (dragon, mine, theirs, third) = (game.Put(0, Real("Mirrorwing Dragon")), game.Put(0, Bear), game.Put(1, Bear), game.Put(2, Bear));
            var burn = game.Put(1, Instant("This spell deals X damage to target creature.", "{X}{R}"), ZoneType.Hand);
            game.GiveMana(1, "RRR");
            HandOver(game, 1);
            game.Submit(new CastSpell(1, burn.InstanceId, 0, new[] { On(dragon) }, x: 2));
            Finish(game);
            Assert.That((dragon.DamageMarked, mine.Zone, theirs.Zone, third.Zone), Is.EqualTo((2, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void BackForSecondsMayPutOneOntoTheBattlefield(bool isBargained, int entered)
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Named("One", 1, 1), ZoneType.Graveyard), game.Put(0, Named("Two", 1, 1), ZoneType.Graveyard));
            var relic = game.Put(0, Artifact("Relic"));
            var spell = game.Put(0, Real("Back for Seconds"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(one), On(two) }, option: isBargained ? "Bargain" : null));
            Finish(game);
            Assert.That((new[] { one, two }.Count(c => c.Zone == ZoneType.Battlefield), new[] { one, two }.Count(c => c.Zone == ZoneType.Hand), relic.Zone), Is.EqualTo((entered, 2 - entered, isBargained ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [TestCase(true, 3)]
        [TestCase(false, 0)]
        public void SpryAndMightyNeedsTwoCreatures(bool hasTwo, int cards)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var giant = hasTwo ? game.Put(0, Named("Giant", 5, 5)) : null;
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Spry and Mighty"), "GCCCC");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, Stats(bear), giant?.Power ?? 8, bear.HasKeyword(Keyword.Trample)), Is.EqualTo((cards, (2 + cards, 2 + cards), 8, hasTwo)));
        }

        [Test]
        public void PetrifiedHamletLeavesManaAbilities()
        {
            var game = new TestGame().Main();
            var tower = game.Put(1, MockDecks.Card("Old Tower", "", "Land", "{T}: Add {G}.\n{0}: You gain 1 life."));
            Assert.That(CanUse(game, tower), Is.False, "It is not its player's turn to act.");
            var hamlet = game.Put(0, Real("Petrified Hamlet"), ZoneType.Hand);
            game.Submit(new PlayLand(0, hamlet.InstanceId));
            Finish(game, "Old Tower");
            HandOver(game, 1);
            var actions = LegalActionGenerator.GetLegalActions(game.State, 1);
            Assert.That((CanUse(game, tower), actions.OfType<TapForMana>().Count(a => a.CardId == tower.InstanceId)), Is.EqualTo((false, 2)), "It can be tapped for {G} and now also for {C}.");
        }

        [Test]
        public void TheloniteHermitLeavesDamagedSaprolings()
        {
            var game = new TestGame().Main();
            var hermit = game.Put(0, Real("Thelonite Hermit"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, hermit.InstanceId, SpecialFace.FaceDown));
            game.ResolveStack();
            game.GiveMana(0, "GGCCC");
            game.Use(0, hermit, "morph cost");
            Finish(game);
            var saprolings = game.Named(0, "Saproling");
            Assert.That((saprolings.Count, Stats(saprolings[0])), Is.EqualTo((4, (2, 2))));
            game.Resolve(0, Instant("This spell deals 1 damage to target creature.", "{0}"), "", On(saprolings[0]));
            Kill(game, hermit);
            Assert.That(game.Named(0, "Saproling").Count, Is.EqualTo(3));
        }

        // ---- Places 8,251 to 8,350 ----

        [Test]
        public void RemKarolusChangesDamageOfSpells()
        {
            var game = new TestGame().Main();
            var rem = game.Put(0, Real("Rem Karolus, Stalwart Slayer"));
            var (mine, theirs) = (game.Put(0, Creature(5, 9)), game.Put(1, Creature(5, 5)));
            var lives = game.State.Players.Select(p => p.Life).ToList();
            HandOver(game, 1);
            game.Resolve(1, Instant("This spell deals 2 damage to each creature and each player.", "{0}"), "");
            Assert.That((rem.DamageMarked, mine.DamageMarked, theirs.DamageMarked, lives[0] - game.Player(0).Life, lives[1] - game.Player(1).Life, lives[2] - game.Player(2).Life), Is.EqualTo((2, 0, 3, 0, 3, 3)), "Only the others are safe.");
            HandOver(game, 0);
            game.Resolve(0, Instant("Target creature you control fights target creature you don't control.", "{0}"), "", On(mine), On(theirs));
            Assert.That((mine.DamageMarked, theirs.Zone), Is.EqualTo((5, ZoneType.Graveyard)), "The creatures deal this damage, and not the spell.");
        }

        [Test]
        public void RemKarolusAddsOneAfterTheDivision()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rem Karolus, Stalwart Slayer"));
            var (one, two) = (game.Put(1, Creature(5, 5)), game.Put(1, Creature(5, 5)));
            game.Cast(0, Instant("This spell deals 4 damage divided as you choose among one or two targets.", "{0}"), "", On(one), On(two));
            Finish(game, "2 damage", "2");
            Assert.That(one.DamageMarked + two.DamageMarked, Is.EqualTo(6));
        }

        [TestCase(true, ZoneType.Hand, 3)]
        [TestCase(false, ZoneType.Library, 0)]
        public void SorinTheMirthlessMayLeaveTheCard(bool wants, ZoneType zone, int lost)
        {
            var game = new TestGame().Main();
            var sorin = game.Put(0, Real("Sorin the Mirthless"));
            var top = game.PutOnTop(0, Artifact("Top", 3));
            var life = game.Player(0).Life;
            game.Use(0, sorin, "Look");
            if (wants) Finish(game); else Finish(game, "No", "Don't", "Leave");
            Assert.That((top.Zone, life - game.Player(0).Life, game.Player(0).Library[0] == top), Is.EqualTo((zone, lost, !wants)));
        }

        [Test]
        public void JacesPhantasmDiesWithTheTenthCard()
        {
            var game = new TestGame().Main();
            var phantasm = game.Put(0, Real("Jace's Phantasm"));
            for (var i = 0; i < 9; i++) game.Put(1, Artifact("Old"), ZoneType.Graveyard);
            for (var i = 0; i < 9; i++) game.Put(2, Artifact("Old"), ZoneType.Graveyard);
            var theirs = game.Put(1, Bear);
            Assert.That(Stats(phantasm), Is.EqualTo((1, 1)), "One opponent alone needs ten.");
            game.Resolve(0, Sorcery("This spell deals 2 damage to each creature.", "{0}"), "");
            Assert.That((phantasm.Zone, theirs.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(Stats(game.Put(0, Real("Jace's Phantasm"))), Is.EqualTo((5, 5)));
        }

        [Test]
        public void GrubCopiesTheBlightedCreature()
        {
            var game = new TestGame().Main();
            var grub = game.Put(0, Two("Grub, Storied Matriarch"));
            Effects(game).Transform(grub.InstanceId);
            Finish(game);
            var small = game.Put(0, Named("Small", 1, 1));
            game.Attack((grub, At(1)));
            Finish(game, "Small", "Yes");
            var token = game.Named(0, "Small").Single();
            Assert.That((small.Zone, token.IsToken, Stats(token), token.IsTapped, IsAttacking(game, token)), Is.EqualTo((ZoneType.Graveyard, true, (1, 1), true, true)));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(game.Named(0, "Small").Count, Is.EqualTo(0));
        }

        [Test]
        public void BodyCountCanBeCastForSpectacleAfterAPlayerHasLeft()
        {
            var game = new TestGame().Main();
            Effects(game).Destroy(new[] { game.Put(0, Bear).InstanceId, game.Put(0, Bear).InstanceId, game.Put(1, Bear).InstanceId });
            var spell = game.Put(0, Real("Body Count"), ZoneType.Hand);
            game.GiveMana(0, "B");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, option: "Spectacle"), "");
            Effects(game).ChangeLife(2, -1);
            Effects(game).LoseGame(2, "test");
            game.Notice();
            var hand = game.Player(0).Hand.Count;
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Spectacle"));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2 - 1), "Two of yours died, and the spell has left the hand.");
        }

        [Test]
        public void AjaniMentorOfHeroesLosesTheShareOfAMissingTarget()
        {
            var game = new TestGame().Main();
            var ajani = game.Put(0, Real("Ajani, Mentor of Heroes"));
            var creatures = Enumerable.Range(0, 3).Select(i => game.Put(0, Named("Bear " + i, 2, 2))).ToList();
            game.Use(0, ajani, "Distribute", creatures.Select(On).ToArray());
            while (game.State.PendingChoice != null) game.Choose(0);
            Effects(game).Destroy(new[] { creatures[1].InstanceId });
            Finish(game);
            Assert.That((Counters(creatures[0]), Counters(creatures[2])), Is.EqualTo((1, 1)));
        }

        [Test]
        public void CrampedVentsCountsOldDamage()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(3, 3));
            game.Resolve(0, Instant("This spell deals 1 damage to target creature.", "{0}"), "", On(foe));
            var life = game.Player(0).Life;
            var room = game.Put(0, Two("Cramped Vents"), ZoneType.Hand);
            game.GiveMana(0, "BCCC");
            game.Submit(new CastSpell(0, room.InstanceId, room.PlayableFaces.First()));
            Finish(game);
            Assert.That((foe.Zone, game.Player(0).Life - life), Is.EqualTo((ZoneType.Graveyard, 4)));
        }

        [Test]
        public void SaheeliRaisArtifactsSeeEachOther()
        {
            var game = new TestGame().Main();
            var saheeli = game.Put(0, Real("Saheeli Rai"));
            Effects(game).AddCounters(saheeli.InstanceId, CounterType.Loyalty, 7);
            foreach (var name in new[] { "One", "Two", "Three" }) game.PutOnTop(0, MockDecks.Card(name, "{1}", "Artifact", "Whenever another artifact enters, you gain 1 life."));
            var life = game.Player(0).Life;
            game.Use(0, saheeli, "Search");
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.Effective.HasType("Artifact")), game.Player(0).Life - life), Is.EqualTo((3, 6)));
        }

        [Test]
        public void SaheeliRaisHasteIsNotCopied()
        {
            var game = new TestGame().Main();
            var (saheeli, bear) = (game.Put(0, Real("Saheeli Rai")), game.Put(0, Named("Cub", 2, 2)));
            game.Use(0, saheeli, "copy", On(bear));
            Finish(game);
            var token = game.Named(0, "Cub").Single(c => c.IsToken);
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control.", "{0}"), "", On(token));
            Finish(game);
            var second = game.Named(0, "Cub").Single(c => c.IsToken && c != token);
            Assert.That((token.HasKeyword(Keyword.Haste), token.Effective.HasType("Artifact"), second.HasKeyword(Keyword.Haste), second.Effective.HasType("Artifact")), Is.EqualTo((true, true, false, true)));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(game.Named(0, "Cub").Count(c => c.IsToken), Is.EqualTo(1), "Only the first token is exiled.");
        }

        [Test]
        public void IxidronTurnsCreaturesDownBeforeItIsThere()
        {
            var game = new TestGame().Main();
            var warden = game.Put(1, Creature(1, 1, "Whenever another creature enters, you gain 1 life."));
            var bear = game.Put(0, Bear);
            var token = game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token.", "{0}"), "");
            Finish(game);
            var life = game.Player(1).Life;
            var ixidron = game.Resolve(0, Real("Ixidron"), "UUCCC");
            Finish(game);
            Assert.That((warden.IsFaceDown, bear.IsFaceDown, game.Named(0, "Elf").Single().IsFaceDown, Stats(ixidron), game.Player(1).Life - life), Is.EqualTo((true, true, false, (2, 2), 0)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature.", "{0}"), "", On(bear));
            var copy = game.Player(0).Battlefield.Single(c => c.IsToken && !c.Effective.HasType("Elf"));
            Assert.That((Stats(copy), copy.IsFaceDown, copy.Effective.HasType("Bear")), Is.EqualTo(((2, 2), false, false)), "Only the 2/2 without a name is copied.");
        }

        [Test]
        public void MordenkainenExchangesHandAndLibraryWithoutDrawing()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you draw a card, you gain 1 life."));
            var walker = game.Put(0, Real("Mordenkainen"));
            Effects(game).AddCounters(walker.InstanceId, CounterType.Loyalty, 10);
            var (hand, library, life) = (game.Player(0).Hand.Count, game.Player(0).Library.Count, game.Player(0).Life);
            game.Use(0, walker, "Exchange");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Library.Count, game.Player(0).Life - life), Is.EqualTo((library, hand, 0)));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(library));
        }

        [Test]
        public void MordenkainensDogGrowsWithTheHand()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Real("Mordenkainen"));
            game.Use(0, walker, "Create");
            Finish(game);
            var dog = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(Stats(dog), Is.EqualTo((2 * game.Player(0).Hand.Count, 2 * game.Player(0).Hand.Count)));
            Effects(game).DrawCards(0, 1);
            Assert.That(dog.Power, Is.EqualTo(2 * game.Player(0).Hand.Count));
        }

        [TestCase(false, 3, ZoneType.Exile)]
        [TestCase(true, 0, ZoneType.Library)]
        public void HidetsuguAndKairiNeedTheirTarget(bool isHidden, int lost, ZoneType zone)
        {
            var game = new TestGame().Main();
            var top = game.PutOnTop(0, Artifact("Top", 3));
            Effects(game).Destroy(new[] { game.Put(0, Real("Hidetsugu and Kairi")).InstanceId });
            game.Notice();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.Target.PlayerId == 2));
            if (isHidden) game.Put(2, Enchantment("You have hexproof."));
            var life = game.Player(2).Life;
            Finish(game);
            Assert.That((life - game.Player(2).Life, top.Zone), Is.EqualTo((lost, zone)));
        }

        [Test]
        public void DauntlessEscortHelpsOnlyWhoIsThere()
        {
            var game = new TestGame().Main();
            var (escort, bear) = (game.Put(0, Real("Dauntless Escort")), game.Put(0, Bear));
            game.Use(0, escort, "Sacrifice");
            game.ResolveStack();
            var late = game.Put(0, Bear);
            Take(game, 1, bear);
            Assert.That((bear.HasKeyword(Keyword.Indestructible), late.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false)));
        }

        [TestCase(true, 1)]
        [TestCase(false, 4)]
        public void FaerieFencingRemembersTheFaerie(bool hadFaerie, int toughness)
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(5, 5));
            var faerie = hadFaerie ? game.Put(0, Creature(1, 1, "", "Faerie")) : null;
            var spell = game.Put(0, Real("Faerie Fencing"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(foe) }, x: 1));
            if (faerie != null) Effects(game).Destroy(new[] { faerie.InstanceId }); else game.Put(0, Creature(1, 1, "", "Faerie"));
            Finish(game);
            Assert.That(foe.Toughness, Is.EqualTo(toughness));
        }

        [Test]
        public void AdricsCopyOfFiendHunterIsLinkedToo()
        {
            var game = new TestGame().Main();
            var adric = game.Put(0, Real("Adric, Mathematical Genius"));
            var (one, two) = (game.Put(1, Named("One", 2, 2)), game.Put(2, Named("Two", 2, 2)));
            var hunter = game.Resolve(0, Real("Fiend Hunter"), "WWC");
            game.Notice();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == one.InstanceId));
            game.GiveMana(0, "UCC");
            game.Use(0, adric, "Copy", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game, "Two", "Yes", "Change");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            Kill(game, hunter);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void PiratedCopyDrawsForItsNamesakes()
        {
            var game = new TestGame().Main();
            var cub = game.Put(1, Named("Cub", 2, 2));
            var copy = game.Resolve(0, Real("Pirated Copy"), "UCCCC");
            Finish(game, "Cub");
            Assert.That((copy.Name, copy.Effective.HasType("Pirate"), copy.Effective.HasType("Beast")), Is.EqualTo(("Cub", true, true)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature.", "{0}"), "", On(copy));
            var token = game.Named(0, "Cub").Single(c => c.IsToken);
            Assert.That(token.Effective.HasType("Pirate"), Is.True);
            var hand = game.Player(0).Hand.Count;
            game.Main(1);
            hand = game.Player(0).Hand.Count;
            game.Attack((cub, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2), "Also for a creature of an opponent, and once for each of both.");
        }

        [Test]
        public void EradicatorValkyrieLetsOpponentsSacrificeTogether()
        {
            var game = new TestGame().Main();
            var valkyrie = game.Put(0, Real("Eradicator Valkyrie"));
            var walker = game.Put(1, Planeswalker(3, "+1: This planeswalker deals 1 damage to target creature."));
            var fodder = game.Put(0, Bear);
            var watcher = game.Put(1, Creature(1, 1, "Whenever another creature or planeswalker is put into a graveyard from the battlefield, you gain 1 life."));
            var (second, third) = (game.Put(2, Bear), game.Put(3, Bear));
            game.Attack((valkyrie, At(1)));
            game.GiveMana(0, "BC");
            var life = game.Player(1).Life;
            game.Use(0, valkyrie, "Each opponent");
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == fodder.InstanceId));
            Finish(game, "Beast");
            Assert.That((watcher.Zone, second.Zone, third.Zone, fodder.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
            game.Main(1);
            var use = new ActivateAbility(1, walker.InstanceId, 0, new[] { On(valkyrie) });
            game.AssertRejected(use, "");
        }

        [Test]
        public void AcidicSoilCountsForEachPlayer()
        {
            var game = new TestGame().Main();
            foreach (var (player, lands) in new[] { (0, 1), (1, 3) }) for (var i = 0; i < lands; i++) game.Put(player, MockDecks.BasicLand('W'));
            var lives = game.State.Players.Select(p => p.Life).ToList();
            game.Resolve(0, Real("Acidic Soil"), "RCC");
            Assert.That(string.Join(" ", game.State.Players.Select(p => lives[p.PlayerId] - p.Life)), Is.EqualTo("1 3 0 0"));
        }

        [Test]
        public void LeonardoCannotSaveHimself()
        {
            var game = new TestGame().Main();
            var leonardo = game.Put(0, Real("Leonardo, Cutting Edge"));
            game.Resolve(0, Instant("You gain 3 life.", "{0}"), "");
            Finish(game);
            Assert.That(Counters(leonardo), Is.EqualTo(1));
            game.Fight(leonardo, At(1), game.Put(1, Bear));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(leonardo.Zone, Is.EqualTo(ZoneType.Graveyard), "The counter for lifelink comes too late.");
        }

        [Test]
        public void ShowdownOfTheSkaldsGoesOnForTwoTurns()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var cards = Enumerable.Range(0, 4).Select(i => game.PutOnTop(0, Artifact("Relic " + i, 0))).ToList();
            var saga = game.Resolve(0, Real("Showdown of the Skalds"), "RWCC");
            Finish(game);
            Assert.That(cards.All(c => c.Zone == ZoneType.Exile), Is.True);
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(saga.GetCounters(CounterType.Lore), Is.EqualTo(2));
            game.Submit(new CastSpell(0, cards[1].InstanceId));
            Finish(game);
            game.Submit(new CastSpell(0, cards[2].InstanceId));
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Finish(game);
            game.AssertRejected(new CastSpell(0, cards[3].InstanceId), "");
            game.Resolve(0, Artifact("New", 0), "");
            Finish(game);
            Assert.That((Counters(bear), saga.Zone), Is.EqualTo((3, ZoneType.Graveyard)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FortuneBringsItsRiderBack(bool isGone)
        {
            var game = new TestGame().Main();
            var (fortune, rider, other) = (game.Put(0, Real("Fortune, Loyal Steed")), game.Put(0, Named("Rider", 1, 1)), game.Put(0, Named("Other", 1, 1)));
            Effects(game).AddCounters(rider.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Submit(new ActivateAbility(0, fortune.InstanceId, fortune.Effective.Activated.Count - 1));
            Finish(game, "Rider", "Done");
            game.Attack((fortune, At(1)));
            Finish(game);
            var (before, riderBefore) = (fortune.ZoneChangeCount, rider.ZoneChangeCount);
            if (isGone) Effects(game).Destroy(new[] { fortune.InstanceId });
            game.AdvanceTo(TurnStep.EndOfCombat);
            Finish(game, "Rider");
            Assert.That((rider.Zone, rider.IsTapped, Counters(rider), rider.ZoneChangeCount > riderBefore, fortune.Zone), Is.EqualTo((ZoneType.Battlefield, false, 0, true, isGone ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [Test]
        public void HeraldOfTheHostsTokensAreTapped()
        {
            var game = new TestGame().Main();
            var herald = game.Put(0, Real("Herald of the Host"));
            game.Attack((herald, At(1)));
            Finish(game, "Yes");
            var tokens = game.Named(0, "Herald of the Host").Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(t => t.IsTapped), herald.IsTapped), Is.EqualTo((2, true, false)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Named(0, "Herald of the Host").Count, Is.EqualTo(1));
        }

        [TestCase(2, 1, 0)]
        [TestCase(3, 0, 1)]
        public void PrimalEmpathyDrawsWhenTiedForTheGreatest(int theirPower, int cards, int counters)
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Primal Empathy"));
            var bear = game.Put(0, Bear);
            game.Put(1, Creature(theirPower, 3));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, Counters(bear)), Is.EqualTo((cards, counters)));
        }

        [Test]
        public void PrimalEmpathyDoesNothingWithoutCreatures()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Primal Empathy"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        // ---- Places 8,351 to 8,400 ----

        [TestCase(3, 2)]
        [TestCase(2, 1)]
        public void RanAndShawAreDoubledByDragonsAndLessons(int cards, int expected)
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(1, 1, "", "Dragon"), ZoneType.Graveyard);
            for (var i = 1; i < cards; i++) game.Put(0, MockDecks.Card("Lesson " + i, "{1}", "Sorcery — Lesson", ""), ZoneType.Graveyard);
            game.Resolve(0, Real("Ran and Shaw"), "RRCCC");
            Finish(game);
            var both = game.Named(0, "Ran and Shaw");
            Assert.That((both.Count, both.Count(c => c.Effective.HasType("Legendary"))), Is.EqualTo((expected, 1)), "The token was not cast.");
        }

        [TestCase("{X}{R}", 1)]
        [TestCase("{2}{R}", 3)]
        public void IllTimedExplosionLooksAtTheDiscardedCards(string cost, int damage)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var foe = game.Put(1, Creature(9, 9));
            game.PutOnTop(0, MockDecks.Card("Fire", cost, "Sorcery", ""));
            game.PutOnTop(0, MockDecks.BasicLand('R'));
            game.Resolve(0, Real("Ill-Timed Explosion"), "URCC");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, foe.DamageMarked), Is.EqualTo((0, damage)));
        }

        [Test]
        public void IllTimedExplosionDoesNothingWithoutADiscard()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(9, 9));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Ill-Timed Explosion"), "URCC");
            Finish(game, "No", "Don't");
            Assert.That((game.Player(0).Hand.Count - hand, foe.DamageMarked), Is.EqualTo((2, 0)));
        }

        [TestCase(true, ZoneType.Battlefield)]
        [TestCase(false, ZoneType.Library)]
        public void FloodpitsDrownerStaysWithoutItsTarget(bool isGone, ZoneType zone)
        {
            var game = new TestGame().Main();
            var (drowner, foe) = (game.Put(0, Real("Floodpits Drowner")), game.Put(1, Bear));
            Effects(game).AddCounters(foe.InstanceId, "stun", 1);
            game.GiveMana(0, "UC");
            game.Use(0, drowner, "Shuffle", On(foe));
            if (isGone) Effects(game).AddCounters(foe.InstanceId, "stun", -1);
            Finish(game);
            Assert.That((drowner.Zone, foe.Zone), Is.EqualTo((zone, zone)));
        }

        [Test]
        public void LeadershipVacuumDoesNotTargetTheCommander()
        {
            var game = new TestGame().Main();
            var commander = game.Put(1, MockDecks.Card("Leader", "{G}", "Legendary Creature — Elf", "Hexproof", 2, 2), ZoneType.Battlefield, true);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Leadership Vacuum"), "UCC", At(1));
            Finish(game);
            Assert.That((commander.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Command, 1)));
            game.Resolve(0, Real("Leadership Vacuum"), "UCC", At(1));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [TestCase("RRCCCCCCC", true)]
        [TestCase("RRCCCCCC", false)]
        public void VolcanicSalvoSubtractsNegativePower(string mana, bool isEnough)
        {
            var game = new TestGame().Main();
            var (big, weak) = (game.Put(0, Creature(5, 5)), game.Put(0, Creature(1, 5)));
            game.Resolve(0, Instant("Target creature gets -3/-0 until end of turn.", "{0}"), "", On(weak));
            var spell = game.Put(0, Real("Volcanic Salvo"), ZoneType.Hand);
            game.GiveMana(0, mana);
            var cast = new CastSpell(0, spell.InstanceId, 0, new[] { On(big) });
            if (isEnough) game.Submit(cast); else game.AssertRejected(cast, "");
        }

        [Test]
        public void ConfoundingConundrumSeesTwoLandsAtOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Confounding Conundrum"));
            game.PutOnTop(1, MockDecks.BasicLand('W'));
            game.PutOnTop(1, MockDecks.BasicLand('U'));
            var hand = game.Player(1).Hand.Count;
            HandOver(game, 1);
            game.Resolve(1, Instant("Search your library for up to two basic land cards, put them onto the battlefield, then shuffle.", "{0}"), "");
            Finish(game);
            Assert.That((game.Player(1).Battlefield.Count(c => c.Effective.HasType("Land")), game.Player(1).Hand.Count - hand), Is.EqualTo((0, 2)));
            HandOver(game, 1);
            game.Resolve(1, Instant("Search your library for a basic land card, put it onto the battlefield, then shuffle.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(1).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void ConfoundingConundrumAllowsOneLand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Confounding Conundrum"));
            HandOver(game, 1);
            game.Resolve(1, Instant("Search your library for a basic land card, put it onto the battlefield, then shuffle.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(1).Battlefield.Count(c => c.Effective.HasType("Land")), Is.EqualTo(1));
        }

        [Test]
        public void TanazirQuandrixGivesItsRealSize()
        {
            var game = new TestGame().Main();
            var (tanazir, bear) = (game.Put(0, Real("Tanazir Quandrix")), game.Put(0, Bear));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Instant("Target creature gets +2/+1 until end of turn.", "{0}"), "", On(tanazir));
            game.Attack((tanazir, At(1)));
            Finish(game);
            game.Resolve(0, Instant("Target creature gets +2/+1 until end of turn.", "{0}"), "", On(tanazir));
            Assert.That((Stats(tanazir), Stats(bear)), Is.EqualTo(((8, 6), (7, 6))));
        }

        [Test]
        public void PendelhavenChecksTheSizeAgain()
        {
            var game = new TestGame().Main();
            var (land, elf) = (game.Put(0, Real("Pendelhaven")), game.Put(0, Creature(1, 1)));
            game.AssertRejected(new ActivateAbility(0, land.InstanceId, 0, new[] { On(game.Put(0, Bear)) }), "");
            game.Use(0, land, "Target 1/1", On(elf));
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn.", "{0}"), "", On(elf));
            Finish(game);
            Assert.That(Stats(elf), Is.EqualTo((2, 2)));
        }

        [Test]
        public void BoggartMischiefSeesGoblinsThatDieWithIt()
        {
            var game = new TestGame().Main();
            var mischief = game.Put(0, Real("Boggart Mischief"));
            var goblins = new[] { game.Put(0, Creature(1, 1, "", "Goblin")), game.Put(0, Creature(1, 1, "", "Goblin")) };
            var (mine, theirs) = (game.Player(0).Life, game.Player(3).Life);
            Kill(game, mischief, goblins[0], goblins[1]);
            Assert.That((game.Player(0).Life - mine, theirs - game.Player(3).Life), Is.EqualTo((2, 2)));
        }

        [Test]
        public void WayOfThePyromancerGivesNoManaAbility()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Planeswalker(3, "+1: You gain 1 life."));
            game.Put(0, Real("Way of the Pyromancer"));
            Assert.That(walker.Effective.Activated.Count, Is.EqualTo(2));
            game.Submit(new ActivateAbility(0, walker.InstanceId, 1));
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
            game.ResolveStack();
            Assert.That((game.Player(0).ManaPool.Total, walker.GetCounters(CounterType.Loyalty)), Is.EqualTo((1, 4)));
            game.AssertRejected(new ActivateAbility(0, walker.InstanceId, 0), "");
        }

        [Test]
        public void BelbeCountsPlayersWhoHaveLost()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Belbe, Corrupted Observer"));
            Effects(game).ChangeLife(1, -1);
            Effects(game).ChangeLife(2, -1);
            Effects(game).LoseGame(2, "test");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
        }

        [Test]
        public void BelbeAlsoHelpsHerVictims()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Belbe, Corrupted Observer"));
            game.Main(1);
            Effects(game).ChangeLife(1, -1);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That((game.Player(1).ManaPool.Total, game.Player(0).ManaPool.Total), Is.EqualTo((2, 0)));
        }

        [Test]
        public void UltimaLeavesNoTimeForTriggers()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(1, 1, "When this creature dies, you gain 5 life."));
            var life = game.Player(1).Life;
            var ultima = game.Resolve(0, Real("Ultima"), "WWCCC");
            Finish(game);
            Assert.That((bear.Zone, ultima.Zone, game.Player(1).Life - life, game.State.TurnNumber), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, 0, 2)));
        }

        [Test]
        public void FeastingTrollKingWantsToBeCastFromTheHand()
        {
            var game = new TestGame().Main();
            var king = game.Put(0, Real("Feasting Troll King"), ZoneType.Hand);
            game.Resolve(0, Sorcery("You may put a creature card from your hand onto the battlefield.", "{0}"), "");
            Finish(game);
            Assert.That((king.Zone, game.Named(0, "Food").Count), Is.EqualTo((ZoneType.Battlefield, 0)));
            var clone = game.Resolve(0, MockDecks.Card("Double", "{0}", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.", 0, 0), "");
            Finish(game, "Feasting");
            Assert.That((clone.Name, game.Named(0, "Food").Count), Is.EqualTo(("Feasting Troll King", 3)));
            Kill(game, king);
            game.Use(0, king, "Return");
            Finish(game);
            Assert.That((king.Zone, game.Named(0, "Food").Count), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void PoeticIngenuityComesBeforeTheArtifact()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Poetic Ingenuity"));
            var relic = game.Cast(0, Artifact("Relic", 0), "");
            Effects(game).CounterSpell(relic.InstanceId);
            Finish(game);
            Assert.That((relic.Zone, game.Named(0, "Dinosaur").Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.Resolve(0, Artifact("Relic", 0), "");
            Finish(game);
            Assert.That(game.Named(0, "Dinosaur").Count, Is.EqualTo(1), "Only once each turn.");
        }

        [Test]
        public void MirkoSeesASurveilWithoutCards()
        {
            var game = new TestGame().Main();
            var mirko = game.Put(0, Real("Mirko, Obsessive Theorist"));
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Resolve(0, Sorcery("Surveil 2.", "{0}"), "");
            Finish(game);
            Assert.That(Counters(mirko), Is.EqualTo(1));
        }

        [Test]
        public void GandalfsSanctionPassesOnWhatIsTooMuch()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 5; i++) game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            var foe = game.Put(1, Creature(3, 4, "Indestructible"));
            game.Resolve(0, Instant("This spell deals 1 damage to target creature.", "{0}"), "", On(foe));
            var life = game.Player(1).Life;
            game.Resolve(0, Real("Gandalf's Sanction"), "URC", On(foe));
            Assert.That((foe.DamageMarked, life - game.Player(1).Life), Is.EqualTo((4, 3)), "Six spells are there, 3 damage is lethal, and the rest goes to the player.");
        }

        [Test]
        public void DrumhunterLooksTwice()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Drumhunter"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Instant("Target creature gets +3/+3 until end of turn.", "{0}"), "", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var hand = game.Player(0).Hand.Count;
            Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        [Test]
        public void SuperComboNeedsBothCreatures()
        {
            var game = new TestGame().Main();
            var (mine, one, two) = (game.Put(0, Creature(3, 3)), game.Put(1, Named("One", 2, 2)), game.Put(1, Named("Two", 2, 2)));
            var spell = game.Put(0, Real("Super Combo"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(mine), On(one) }, option: "Replicate"));
            Finish(game, "Two", "Yes", "Change");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));

            var third = game.Put(1, Bear);
            game.Cast(0, Real("Super Combo"), "GC", On(mine), On(third));
            Effects(game).Destroy(new[] { mine.InstanceId });
            Finish(game);
            Assert.That(third.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void BackdraftHellkiteGivesFlashbackOnce()
        {
            var game = new TestGame().Main();
            var hellkite = game.Put(0, Real("Backdraft Hellkite"));
            var old = game.Put(0, Instant("You gain 1 life.", "{0}"), ZoneType.Graveyard);
            game.Attack((hellkite, At(1)));
            Effects(game).Destroy(new[] { hellkite.InstanceId });
            Finish(game);
            var late = game.Put(0, Instant("You gain 1 life.", "{0}"), ZoneType.Graveyard);
            game.AssertRejected(new CastSpell(0, late.InstanceId), "");
            game.Submit(new CastSpell(0, old.InstanceId));
            Finish(game);
            Assert.That(old.Zone, Is.EqualTo(ZoneType.Exile));
        }

        // ---- Places 8,401 to 8,450 ----

        [Test]
        public void KheruSpellsnatcherTakesASpell()
        {
            var game = new TestGame().Main();
            var snake = game.Put(0, Real("Kheru Spellsnatcher"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, snake.InstanceId, SpecialFace.FaceDown));
            game.ResolveStack();
            var spell = game.Put(1, Instant("You gain X life.", "{X}{R}"), ZoneType.Hand);
            game.GiveMana(1, "RCCC");
            HandOver(game, 1);
            game.Submit(new CastSpell(1, spell.InstanceId, x: 3));
            HandOver(game, 0);
            game.GiveMana(0, "UUCCCC");
            game.Use(0, snake, "morph cost");
            Finish(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            HandOver(game, 0);
            var life = game.Player(0).Life;
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 1), "");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life - life, spell.Zone), Is.EqualTo((0, ZoneType.Graveyard)));
        }

        [Test]
        public void FallenIdealIsForTheControllerOfTheCreature()
        {
            var game = new TestGame().Main();
            var (theirs, fodder) = (game.Put(1, Bear), game.Put(1, Creature(1, 1)));
            var ideal = game.Put(0, Real("Fallen Ideal"));
            Effects(game).Attach(ideal.InstanceId, theirs.InstanceId);
            HandOver(game, 1);
            game.Use(1, theirs, "Sacrifice a creature");
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == fodder.InstanceId));
            Finish(game);
            Assert.That((fodder.Zone, theirs.HasKeyword(Keyword.Flying), Stats(theirs)), Is.EqualTo((ZoneType.Graveyard, true, (4, 3))));
            Effects(game).Destroy(new[] { theirs.InstanceId });
            Finish(game);
            Assert.That(ideal.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EbonyFlyMayStayAnArtifact(bool wants)
        {
            var game = new TestGame().Main();
            var fly = game.Put(0, Real("Ebony Fly"));
            game.GiveMana(0, "CCCC");
            game.Use(0, fly, "Roll");
            if (wants) Finish(game); else Finish(game, "No", "Don't");
            Assert.That((fly.IsCreature, fly.HasKeyword(Keyword.Flying), !wants || (fly.Power == fly.Toughness && fly.Power >= 1 && fly.Power <= 6)), Is.EqualTo((wants, wants, true)));
        }

        [Test]
        public void IllusionOfChoiceVotesForEverybody()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Illusion of Choice"), "U");
            game.Resolve(0, Sorcery("Will of the council — Starting with you, each player votes for grace or condemnation. If grace gets more votes, you gain 10 life. If condemnation gets more votes or the vote is tied, you lose 10 life.", "{0}"), "");
            var asked = 0;
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
                asked++;
                game.Choose(0);
            }
            Assert.That(asked, Is.EqualTo(4));
        }

        [Test]
        public void MinwuCountsEachGainOnce()
        {
            var game = new TestGame().Main();
            var (minwu, cleric) = (game.Put(0, Real("Minwu, White Mage")), game.Put(0, Creature(1, 1, "", "Cleric")));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Instant("You gain 1 life for each creature you control.", "{0}"), "");
            Finish(game);
            Assert.That((Counters(minwu), Counters(cleric), Counters(bear)), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void ArthurBringsAnAttackerForAnotherPlayer()
        {
            var game = new TestGame().Main();
            var (arthur, bear) = (game.Put(0, Real("Arthur, Marigold Knight")), game.Put(0, Bear));
            var giant = game.PutOnTop(0, Named("Giant", 5, 5));
            game.Attack((arthur, At(1)), (bear, At(1)));
            Finish(game, "Giant", "P3");
            Assert.That((giant.IsTapped, game.State.Combat.Attackers.Single(a => a.CardId == giant.InstanceId).Target), Is.EqualTo((true, At(3))));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((giant.Zone, game.Player(3).Life), Is.EqualTo((ZoneType.Hand, game.Player(2).Life - 5)));
        }

        [Test]
        public void WorldfireLeavesNothingToSeeTheLossOfLife()
        {
            var game = new TestGame().Main();
            var watcher = game.Put(1, Enchantment("Whenever an opponent loses life, you gain 1 life."));
            game.Put(2, Bear, ZoneType.Graveyard);
            var fire = game.Resolve(0, Real("Worldfire"), "RRRCCCCCC");
            Finish(game);
            Assert.That((watcher.Zone, fire.Zone, game.State.Players.All(p => p.Life == 1), game.State.Players.Sum(p => p.Hand.Count), game.Player(2).Graveyard.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, true, 0, 0)));
        }

        [Test]
        public void HiddenStockpileRemembersWhatLeftBefore()
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(new[] { game.Put(0, Bear).InstanceId, game.Put(0, Bear).InstanceId }, ZoneType.Exile);
            game.Put(0, Real("Hidden Stockpile"));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Servo").Count, Is.EqualTo(1));
        }

        [Test]
        public void HardbristleBanditUntapsBeforeTheCrimeResolves()
        {
            var game = new TestGame().Main();
            var bandit = game.Put(0, Real("Hardbristle Bandit"));
            Effects(game).SetTapped(bandit.InstanceId, true);
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", At(1));
            game.Notice();
            game.PassAround();
            Assert.That((bandit.IsTapped, bolt.Zone), Is.EqualTo((false, ZoneType.Stack)));
            Effects(game).SetTapped(bandit.InstanceId, true);
            game.ResolveStack();
            game.Cast(0, TestCards.LightningBolt, "R", At(1));
            Finish(game);
            Assert.That(bandit.IsTapped, Is.True, "Only once each turn.");
        }

        [Test]
        public void GuardianIdolKeepsItsCounters()
        {
            var game = new TestGame().Main();
            var idol = game.Put(0, Real("Guardian Idol"));
            Effects(game).AddCounters(idol.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "CC");
            game.Use(0, idol, "becomes");
            game.ResolveStack();
            Assert.That(Stats(idol), Is.EqualTo((3, 3)));
            game.Resolve(0, Instant("Target creature has base power and toughness 5/5 until end of turn.", "{0}"), "", On(idol));
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn.", "{0}"), "", On(idol));
            Assert.That(Stats(idol), Is.EqualTo((7, 6)));
            game.GiveMana(0, "CC");
            game.Use(0, idol, "becomes");
            game.ResolveStack();
            Assert.That(Stats(idol), Is.EqualTo((4, 3)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That((idol.IsCreature, Counters(idol)), Is.EqualTo((false, 1)));
        }

        [Test]
        public void NamelessInversionTakesOnlyTheOldTypes()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, MockDecks.Card("Smith", "{G}", "Artifact Creature — Elf Artificer", "", 2, 5));
            game.Resolve(0, Real("Nameless Inversion"), "BC", On(foe));
            Assert.That((foe.Effective.HasType("Elf"), foe.Effective.HasType("Artificer"), foe.Effective.HasType("Artifact"), Stats(foe)), Is.EqualTo((false, false, true, (5, 2))));
            game.Resolve(0, Instant("Target creature becomes a Goblin in addition to its other types until end of turn.", "{0}"), "", On(foe));
            Assert.That((foe.Effective.HasType("Goblin"), foe.Effective.HasType("Elf")), Is.EqualTo((true, false)));
        }

        [Test]
        public void ConfluxFindsTwoCardsOfTheSameColors()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.PutOnTop(0, MockDecks.Card("One", "{W}{U}", "Artifact", "")), game.PutOnTop(0, MockDecks.Card("Two", "{W}{U}", "Artifact", "")));
            var red = game.PutOnTop(0, MockDecks.Card("Red", "{R}", "Artifact", ""));
            game.Resolve(0, Real("Conflux"), "WUBRGCCC");
            Finish(game, "One", "Two", "Red");
            Assert.That((one.Zone, two.Zone, red.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, ZoneType.Hand)));
        }

        [TestCase(0, "C", true)]
        [TestCase(1, "CC", false)]
        [TestCase(1, "CCC", true)]
        [TestCase(2, "CCCC", false)]
        [TestCase(2, "CCCCC", true)]
        public void GorillaShamanPaysTwiceForX(int cost, string mana, bool isEnough)
        {
            var game = new TestGame().Main();
            var (ape, relic) = (game.Put(0, Real("Gorilla Shaman")), game.Put(1, Artifact("Relic", cost)));
            game.GiveMana(0, mana);
            var use = new ActivateAbility(0, ape.InstanceId, 0, new[] { On(relic) }, x: cost);
            if (!isEnough)
            {
                game.AssertRejected(use, "");
                return;
            }
            game.Submit(use);
            game.ResolveStack();
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ValgavothsOnslaughtManifestsOneByOne()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever one or more creatures you control enter, you gain 1 life."));
            var life = game.Player(0).Life;
            var spell = game.Put(0, Real("Valgavoth's Onslaught"), ZoneType.Hand);
            game.GiveMana(0, "GCCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Finish(game);
            var creatures = game.Player(0).Battlefield.Where(c => c.IsFaceDown).ToList();
            Assert.That((creatures.Count, creatures.All(c => Stats(c) == (5, 5)), game.Player(0).Graveyard.Count, game.Player(0).Life - life), Is.EqualTo((3, true, 4, 3)));
        }

        [Test]
        public void EmbraceTheParadoxPlaysNoLand()
        {
            var game = new TestGame().Main();
            var land = game.Player(0).Hand.First(c => c.Effective.HasType("Land"));
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Resolve(0, Real("Embrace the Paradox"), "GUCCC");
            Finish(game, "Forest", "Yes");
            Assert.That((game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")), game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land") && c.IsTapped)), Is.EqualTo((2, 1)));
        }

        [TestCase(2, ZoneType.Graveyard)]
        [TestCase(3, ZoneType.Battlefield)]
        public void AryelChecksThePowerAgain(int power, ZoneType zone)
        {
            var game = new TestGame().Main();
            var aryel = game.Put(0, Real("Aryel, Knight of Windgrace"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature(2, 2, "", "Knight"));
            var foe = game.Put(1, Creature(2, 2));
            game.GiveMana(0, "B");
            game.Submit(new ActivateAbility(0, aryel.InstanceId, 1, new[] { On(foe) }, x: 2));
            while (game.State.PendingChoice != null) game.Choose(0);
            if (power > 2) game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn.", "{0}"), "", On(foe));
            Finish(game);
            Assert.That((foe.Zone, game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo((zone, 3)));
        }

        [Test]
        public void GoblinWarPartyHelpsItsOwnGoblins()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Goblin War Party"), ZoneType.Hand);
            game.GiveMana(0, "RRCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Entwine"));
            Finish(game);
            var goblins = game.Named(0, "Goblin");
            Assert.That((goblins.Count, goblins.All(g => Stats(g) == (2, 2) && g.HasKeyword(Keyword.Haste))), Is.EqualTo((3, true)));
        }

        [Test]
        public void MasterSplicersGolemDiesOfOldDamage()
        {
            var game = new TestGame().Main();
            var splicer = game.Resolve(0, Real("Master Splicer"), "WCCC");
            Finish(game);
            var golem = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(Stats(golem), Is.EqualTo((4, 4)));
            game.Resolve(0, Instant("This spell deals 3 damage to target creature.", "{0}"), "", On(golem));
            Kill(game, splicer);
            Assert.That(golem.Zone, Is.Not.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void GrimPoppetWeakensAnotherPoppet()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Resolve(0, Real("Grim Poppet"), "CCCCCCC"), game.Resolve(0, Real("Grim Poppet"), "CCCCCCC"));
            Assert.That(Stats(one), Is.EqualTo((1, 1)));
            game.AssertRejected(new ActivateAbility(0, one.InstanceId, 0, new[] { On(one) }), "");
            game.Use(0, one, "Remove", On(two));
            game.ResolveStack();
            Assert.That((Stats(one), two.Zone), Is.EqualTo(((2, 2), ZoneType.Graveyard)));
        }

        [Test]
        public void FinalWordPhantomGivesFlashInTheEndStepsOfOthers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Final-Word Phantom"));
            var bear = game.Put(0, MockDecks.Creature("Cub", "{0}", "Bear", 2, 2), ZoneType.Hand);
            var slow = game.Put(0, Permanent("Artifact", "{0}: You gain 1 life. Activate only as a sorcery."));
            game.Main(1);
            HandOver(game, 0);
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "");
            game.AdvanceTo(TurnStep.EndStep);
            HandOver(game, 0);
            game.AssertRejected(new ActivateAbility(0, slow.InstanceId, 0), "");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void NettlingNuisanceTriggersOnceForEachPlayer()
        {
            var game = new TestGame().Main();
            var nuisance = game.Put(0, Real("Nettling Nuisance"));
            var (one, two) = (game.Put(0, Creature(1, 1, "", "Faerie")), game.Put(0, Creature(1, 1, "", "Faerie")));
            game.Attack((nuisance, At(1)), (one, At(1)), (two, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That((game.Named(1, "Pirate").Count, game.Named(2, "Pirate").Count, game.Named(3, "Pirate").Count), Is.EqualTo((1, 1, 0)));
            var pirate = game.Named(1, "Pirate").Single();
            Assert.That(pirate.HasKeyword(Keyword.CannotBlock), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            var attacks = LegalActionGenerator.GetPossibleAttacks(game.State, 1).Where(a => a.AttackerId == pirate.InstanceId).Select(a => a.Target).ToList();
            Assert.That((attacks.Contains(At(0)), attacks.Contains(At(2)), ActionRules.GetForcedAttackers(game.State, 1).Contains(pirate)), Is.EqualTo((false, true, true)));
        }

        [Test]
        public void YisanCountsHisLastCounters()
        {
            var game = new TestGame().Main();
            var yisan = game.Put(0, Real("Yisan, the Wanderer Bard"));
            Effects(game).AddCounters(yisan.InstanceId, "verse", 1);
            var (one, two) = (game.PutOnTop(0, MockDecks.Creature("One", "{G}", "Elf", 1, 1)), game.PutOnTop(0, MockDecks.Creature("Two", "{1}{G}", "Elf", 2, 2)));
            game.GiveMana(0, "GCC");
            game.Use(0, yisan, "Search");
            Effects(game).Destroy(new[] { yisan.InstanceId });
            Finish(game);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Library, ZoneType.Battlefield)));
        }

        [Test]
        public void TitanicBrawlIsCheaperForAGrownCreature()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Creature(3, 3)), game.Put(1, Creature(2, 2)));
            var spell = game.Put(0, Real("Titanic Brawl"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(mine), On(theirs) }), "");
            Effects(game).AddCounters(mine.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(mine), On(theirs) }));
            Effects(game).Destroy(new[] { mine.InstanceId });
            Finish(game);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AshesOfTheAbhorrentAllowLands()
        {
            var game = new TestGame().Main();
            var ashes = game.Put(1, Real("Ashes of the Abhorrent"));
            game.Put(0, Enchantment("You may play lands and cast spells from your graveyard."));
            var (land, relic) = (game.Put(0, MockDecks.BasicLand('W'), ZoneType.Graveyard), game.Put(0, Artifact("Relic", 0), ZoneType.Graveyard));
            var cycler = game.Put(0, Creature(1, 1, "{0}, Exile this card from your graveyard: You gain 1 life."), ZoneType.Graveyard);
            game.AssertRejected(new CastSpell(0, relic.InstanceId), "");
            game.AssertRejected(new ActivateAbility(0, cycler.InstanceId, 0), "");
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
            var life = game.Player(1).Life;
            Kill(game, ashes, game.Put(0, Bear));
            Assert.That(game.Player(1).Life - life, Is.EqualTo(1));
        }

        [Test]
        public void MidnightCrusaderShuttleTakesADefender()
        {
            var game = new TestGame().Main();
            var (shuttle, pilot) = (game.Put(0, Real("Midnight Crusader Shuttle")), game.Put(0, Creature(2, 2)));
            var wall = game.Put(1, MockDecks.Creature("Wall", "{G}", "Wall", 4, 4, "Defender"));
            game.Submit(new ActivateAbility(0, shuttle.InstanceId, shuttle.Effective.Activated.Count - 1));
            Finish(game);
            game.Attack((shuttle, At(1)));
            Finish(game, "gain control", "control");
            Assert.That((wall.ControllerId, wall.IsTapped, IsAttacking(game, wall)), Is.EqualTo((0, true, true)));
            var life = game.Player(1).Life;
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((life - game.Player(1).Life, pilot.IsTapped), Is.EqualTo((7, true)));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(wall.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void UnbreathingHordeCountsItselfInTheGraveyard()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(1, 1, "", "Zombie"));
            var horde = game.Put(0, Real("Unbreathing Horde"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield.", "{0}"), "", On(horde));
            Assert.That(Counters(horde), Is.EqualTo(2));
            game.Resolve(0, Instant("This spell deals 5 damage to target creature.", "{0}"), "", On(horde));
            Assert.That((Counters(horde), horde.DamageMarked), Is.EqualTo((1, 0)));
        }

        [Test]
        public void UnbreathingHordePreventsDamageWithoutCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Creatures you control get +0/+1."));
            var horde = game.Put(0, Real("Unbreathing Horde"));
            game.Resolve(0, Instant("This spell deals 5 damage to target creature.", "{0}"), "", On(horde));
            Assert.That((Counters(horde), horde.DamageMarked, horde.Zone), Is.EqualTo((0, 0, ZoneType.Battlefield)));
        }

        [Test]
        public void DeafeningClarionGivesLifelinkToTheDying()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "When this creature dies, it deals 2 damage to target player."));
            var spell = game.Put(0, Real("Deafening Clarion"), ZoneType.Hand);
            game.GiveMana(0, "RWC");
            var (mine, theirs) = (game.Player(0).Life, game.Player(1).Life);
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0, 1 }));
            game.Resolve(0, Instant("You gain 0 life.", "{0}"), "");
            game.ResolveStack();
            Finish(game, "P1");
            Assert.That((bear.Zone, theirs - game.Player(1).Life, game.Player(0).Life - mine), Is.EqualTo((ZoneType.Graveyard, 2, 2)), "It had lifelink as it last existed.");
        }

        [Test]
        public void SkycoachWaypointNeedsAPrepareSpell()
        {
            var game = new TestGame().Main();
            var (land, bear) = (game.Put(0, Real("Skycoach Waypoint")), game.Put(0, Bear));
            game.GiveMana(0, "CCC");
            game.Use(0, land, "prepared", On(bear));
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Battlefield.Count), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        [Test]
        public void RedMagesRapierHelpsBeforeTheSpell()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Red Mage's Rapier"), "RC");
            Finish(game);
            var hero = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((hero.Effective.HasType("Wizard"), hero.Effective.HasType("Hero"), hero.Power), Is.EqualTo((true, true, 1)));
            var spell = game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That(hero.Power, Is.EqualTo(3));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WastelandRaiderBringsItsSquadAlsoWhenItIsGone(bool isGone)
        {
            var game = new TestGame().Main();
            var raider = game.Put(0, Real("Wasteland Raider"), ZoneType.Hand);
            game.GiveMana(0, "BBCCCCCC");
            game.Submit(new CastSpell(0, raider.InstanceId, option: "Squad"));
            game.Say("2 times");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(raider.Zone, Is.EqualTo(ZoneType.Battlefield));
            if (isGone) Effects(game).Destroy(new[] { raider.InstanceId });
            var most = 0;
            for (var i = 0; i < 60 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
                most = System.Math.Max(most, game.Named(0, "Wasteland Raider").Count(c => c.IsToken));
            }
            Assert.That(most, Is.EqualTo(2));
        }

        [Test]
        public void KrenkoSeesArtifactsThatLeaveWithIt()
        {
            var game = new TestGame().Main();
            var (krenko, one, two) = (game.Put(0, Real("Krenko, Baron of Tin Street")), game.Put(0, Artifact("One")), game.Put(1, Artifact("Two")));
            game.GiveMana(0, "RR");
            Kill(game, krenko, one, two);
            var goblins = game.Named(0, "Goblin");
            Assert.That((goblins.Count, goblins.All(g => g.HasKeyword(Keyword.Haste))), Is.EqualTo((2, true)));
        }

        [Test]
        public void KrenkoCanSacrificeTheArtifactForItself()
        {
            var game = new TestGame().Main();
            var krenko = game.Put(0, Real("Krenko, Baron of Tin Street"));
            game.Put(0, Artifact("One"));
            var theirs = game.Put(1, Creature(1, 1, "", "Goblin"));
            game.Use(0, krenko, "Put a +1/+1 counter");
            game.GiveMana(0, "R");
            Finish(game);
            Assert.That((Counters(krenko), Counters(theirs), game.Named(0, "Goblin").Count(g => Counters(g) == 1)), Is.EqualTo((1, 0, 1)), "The token is there first, because the trigger is above the ability.");
        }

        [Test]
        public void PhyrexianTyrannyAsksForEachCard()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Phyrexian Tyranny"));
            var life = game.Player(1).Life;
            game.GiveMana(1, "CC");
            Effects(game).DrawCards(1, 3);
            Finish(game);
            Assert.That(life - game.Player(1).Life, Is.EqualTo(4), "Paid for one of three.");
        }

        [TestCase(1, 2)]
        [TestCase(2, 3)]
        public void WaytaAddsOneEach(int waytas, int counters)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < waytas; i++) game.Put(0, MockDecks.Card("Trainer " + i, "{R}{G}{W}", "Creature — Human", "If a creature you control being dealt damage causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time.", 1, 5));
            var hurt = game.Put(0, Creature(2, 9, "Whenever this creature is dealt damage, put a +1/+1 counter on it."));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(hurt), 1);
            Finish(game);
            Assert.That(Counters(hurt), Is.EqualTo(counters));
        }

        [Test]
        public void WaytaDoesNotRepeatLifeGainedByDamage()
        {
            var game = new TestGame().Main();
            var wayta = game.Put(0, Real("Wayta, Trainer Prodigy"));
            var link = game.Put(0, Creature(3, 9, "Lifelink\nWhenever this creature is dealt damage, put a +1/+1 counter on it."));
            var other = game.Put(0, Creature(1, 9));
            var mate = game.Put(0, Creature(2, 2, "Whenever you gain life, put a +1/+1 counter on this creature."));
            game.GiveMana(0, "G");
            game.Use(0, wayta, "fights", On(link), On(other));
            Finish(game);
            Assert.That((Counters(link), Counters(mate), other.DamageMarked), Is.EqualTo((2, 1, 3)), "It costs {2} less with two creatures of your own.");
        }

        [Test]
        public void WaytaCostsMoreAgainstOthers()
        {
            var game = new TestGame().Main();
            var wayta = game.Put(0, Real("Wayta, Trainer Prodigy"));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            game.GiveMana(0, "GC");
            game.AssertRejected(new ActivateAbility(0, wayta.InstanceId, 0, new[] { On(mine), On(theirs) }), "");
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, wayta.InstanceId, 0, new[] { On(mine), On(theirs) }));
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void GempalmPolluterCanAlwaysBeCycled()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++) game.Put(i, MockDecks.Card("Leyline " + i, "{0}", "Enchantment", "You have hexproof."));
            for (var i = 0; i < 4; i++) game.Put(i, MockDecks.Card("Veil " + i, "{0}", "Enchantment", "You have shroud."));
            game.Put(0, Creature(2, 2, "", "Zombie"));
            var polluter = game.Put(0, Real("Gempalm Polluter"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "BB");
            game.Use(0, polluter, "Cycling");
            Finish(game);
            Assert.That((polluter.Zone, game.Player(0).Hand.Count - hand, game.State.Players.Count(p => p.Life < 40)), Is.EqualTo((ZoneType.Graveyard, 0, 0)));
        }

        [Test]
        public void GempalmPolluterCountsAllZombies()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, Creature(2, 2, "", "Zombie"));
            game.Put(1, Creature(2, 2, "", "Zombie"));
            game.Put(2, Creature(2, 2, "", "Zombie"));
            var polluter = game.Put(0, Real("Gempalm Polluter"), ZoneType.Hand);
            game.GiveMana(0, "BB");
            game.Use(0, polluter, "Cycling");
            game.Say("P2");
            Effects(game).Destroy(new[] { mine.InstanceId });
            Finish(game, "Yes");
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 40, 38, 40 }), "As many as there are when it resolves.");
        }

        [Test]
        public void AdarkarValkyrieReturnsTheCreatureToYou()
        {
            var game = new TestGame().Main();
            var valkyrie = game.Put(0, Real("Adarkar Valkyrie"));
            var theirs = game.Put(1, Named("Theirs", 3, 3));
            game.AssertRejected(new ActivateAbility(0, valkyrie.InstanceId, 0, new[] { On(valkyrie) }), "");
            game.Use(0, valkyrie, "dies this turn", On(theirs));
            Finish(game);
            Kill(game, valkyrie);
            Kill(game, theirs);
            Assert.That((theirs.Zone, theirs.ControllerId, theirs.OwnerId, valkyrie.Zone), Is.EqualTo((ZoneType.Battlefield, 0, 1, ZoneType.Graveyard)));
            Kill(game, theirs);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard), "Only once.");
        }

        [Test]
        public void AdarkarValkyrieCannotReturnATokenAndOnlyWorksThisTurn()
        {
            var game = new TestGame().Main();
            var valkyrie = game.Put(0, Real("Adarkar Valkyrie"));
            game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token.", "{0}"), "");
            var token = game.Named(0, "Soldier").Single();
            game.Use(0, valkyrie, "dies this turn", On(token));
            Finish(game);
            Kill(game, token);
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(0));
            var bear = game.Put(0, Bear);
            GoTo(game, TurnStep.Upkeep, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Use(0, valkyrie, "dies this turn", On(bear));
            Finish(game);
            GoTo(game, TurnStep.Upkeep, 1);
            Kill(game, bear);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase("Normally", "WWCCC", 5)]
        [TestCase("Warp", "WCC", 3)]
        public void AstelliReclaimerCountsTheManaThatWasSpent(string option, string mana, int most)
        {
            var game = new TestGame().Main();
            var (fits, dear) = (game.Put(0, Artifact("Fits", most), ZoneType.Graveyard), game.Put(0, Artifact("Dear", most + 1), ZoneType.Graveyard));
            var land = game.Put(0, Forest, ZoneType.Graveyard);
            var angel = game.Put(0, Real("Astelli Reclaimer"), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, angel.InstanceId, option: option));
            Finish(game);
            Assert.That((angel.Zone, fits.Zone, dear.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void AstelliReclaimerHasNoManaWhenItIsPutThereOrCopied()
        {
            var game = new TestGame().Main();
            var (free, one) = (game.Put(0, Artifact("Free", 0), ZoneType.Graveyard), game.Put(0, Artifact("One", 1), ZoneType.Graveyard));
            var angel = game.Put(0, Real("Astelli Reclaimer"), ZoneType.Hand);
            game.GiveMana(0, "WWCCC");
            game.Submit(new CastSpell(0, angel.InstanceId, option: CastSpell.Normally));
            game.Resolve(0, Instant("Copy target creature spell you control.", "{0}"), "", On(angel));
            game.PassAround();
            Assert.That(game.State.PendingChoice?.Options.Select(o => o.Label).Any(o => o.Contains("One")) == true, Is.False);
            game.ResolveStack();
            Finish(game, "One");
            Assert.That((free.Zone, one.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)), "The copy found the free one, and the real one the other.");
        }

        [Test]
        public void HallowedSpiritkeeperCountsItself()
        {
            var game = new TestGame().Main();
            var keeper = game.Put(0, Real("Hallowed Spiritkeeper"));
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Forest, ZoneType.Graveyard);
            Kill(game, keeper);
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(2));
        }

        [Test]
        public void HallowedSpiritkeeperCountsLate()
        {
            var game = new TestGame().Main();
            var keeper = game.Put(0, Real("Hallowed Spiritkeeper"));
            game.Put(0, Bear, ZoneType.Graveyard);
            Effects(game).Destroy(new[] { keeper.InstanceId });
            game.Notice();
            game.Resolve(0, Instant("Exile target card from a graveyard.", "{0}"), "", On(keeper));
            Finish(game);
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(1));
        }

        [Test]
        public void OtherworldlyJourneyInAnEndStepTakesUntilTheNextOne()
        {
            var game = new TestGame().Main();
            var (theirs, sword) = (game.Put(1, Bear), game.Put(1, Equipment("Equipped creature gets +1/+1.\nEquip {1}")));
            Effects(game).Attach(sword.InstanceId, theirs.InstanceId);
            GoTo(game, TurnStep.EndStep, 0);
            game.Resolve(0, Real("Otherworldly Journey"), "WC", On(theirs));
            Assert.That((theirs.Zone, sword.Zone, sword.AttachedToId.HasValue), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, false)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Exile));
            GoTo(game, TurnStep.EndStep, 1);
            Finish(game);
            Assert.That((theirs.Zone, theirs.ControllerId, Counters(theirs)), Is.EqualTo((ZoneType.Battlefield, 1, 1)));
        }

        [Test]
        public void DomineeringWillMakesCreaturesBlock()
        {
            var game = new TestGame().Main();
            var (attacker, second) = (game.Put(0, Creature(3, 3)), game.Put(0, Creature(3, 3)));
            var (one, two) = (game.Put(2, Creature(1, 1)), game.Put(3, Creature(1, 1)));
            Effects(game).SetTapped(two.InstanceId, true);
            game.Attack((attacker, At(1)), (second, At(1)));
            game.AssertRejected(new CastSpell(0, game.Put(0, Real("Domineering Will"), ZoneType.Hand).InstanceId, 0, new[] { At(1), On(attacker), GameTarget.None, GameTarget.None }), "");
            game.Resolve(0, Real("Domineering Will"), "UCCC", At(1), On(one), On(two), GameTarget.None);
            Assert.That((one.ControllerId, two.ControllerId, two.IsTapped), Is.EqualTo((1, 1, false)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration[0]), "");
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(one.InstanceId, attacker.InstanceId), new BlockDeclaration(two.InstanceId, attacker.InstanceId) }));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)).Or.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)).Or.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void SporewebWeaverTriggersOnceForAllDamage()
        {
            var game = new TestGame().Main();
            var weaver = game.Put(0, Real("Sporeweb Weaver"));
            var (one, two) = (game.Put(1, Creature(2, 2)), game.Put(1, Creature(2, 2)));
            var ping = game.Put(1, MockDecks.Card("Ping", "{U}", "Instant", "This spell deals 1 damage to target creature."), ZoneType.Hand);
            HandOver(game, 1);
            game.GiveMana(1, "U");
            game.AssertRejected(new CastSpell(1, ping.InstanceId, 0, new[] { On(weaver) }), "");
            var life = game.Player(0).Life;
            game.Fight(weaver, At(1), one, two);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((weaver.Zone, game.Player(0).Life - life, game.Named(0, "Saproling").Count), Is.EqualTo((ZoneType.Graveyard, 1, 1)));
        }

        [Test]
        public void SporewebWeaverDoesNotSaveAPlayerAtZero()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Sporeweb Weaver"));
            Effects(game).ChangeLife(1, 1 - game.Player(1).Life);
            game.Resolve(0, Instant("This spell deals 1 damage to each creature and each player.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void SefrisSeesCreatureCardsOnceEachTurn()
        {
            var game = new TestGame().Main();
            var sefris = game.Put(0, Real("Sefris of the Hidden Ways"));
            var land = game.Put(0, MockDecks.Card("Moving Land", "", "Land", "This land is a 2/2 creature that's still a land."));
            Kill(game, land);
            Assert.That(game.Player(0).CommandZone.Count, Is.EqualTo(0), "It is no creature card in the graveyard.");
            Kill(game, game.Put(0, Bear), game.Put(0, Bear));
            Assert.That(game.Player(0).CommandZone.Count, Is.EqualTo(1));
            var room = game.State.History.Count(e => e.Type == TriggerType.EntersRoom);
            Kill(game, game.Put(0, Bear));
            Assert.That((room, game.State.History.Count(e => e.Type == TriggerType.EntersRoom)), Is.EqualTo((1, 1)), "Only once each turn.");
            var second = new TestGame().Main();
            var gone = second.Put(0, Real("Sefris of the Hidden Ways"));
            Kill(second, gone, second.Put(0, Bear));
            Assert.That(second.Player(0).CommandZone.Count, Is.EqualTo(0), "Not when it goes there itself.");
        }

        [Test]
        public void EidolonOfTheGreatRevelDoesNotSeeItself()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Eidolon of the Great Revel"), "RR");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Resolve(0, Instant("You gain 1 life.", "{3}"), "CCC");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
            game.Resolve(0, Instant("You gain 1 life.", "{4}"), "CCCC");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void MorbidCuriosityCopiesTheNumber()
        {
            var game = new TestGame().Main();
            var relic = game.Put(0, Artifact("Relic", 3));
            var spell = game.Put(0, Real("Morbid Curiosity"), ZoneType.Hand);
            game.GiveMana(0, "BBC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(0);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("Copy target sorcery spell you control.", "{0}"), "", On(spell));
            Finish(game);
            Assert.That((relic.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 6)));
        }

        [Test]
        public void CircuitsActCountsDifferentResults()
        {
            var game = new TestGame().Main();
            var seen = new System.Collections.Generic.HashSet<int>();
            for (var i = 0; i < 25; i++)
            {
                var (tokens, rolls) = (game.Named(0, "Clown Robot").Count, game.State.History.Count(e => e.Type == TriggerType.RollsDie));
                game.Resolve(0, Real("Circuits Act"), "RCC");
                Finish(game);
                var results = game.State.History.Where(e => e.Type == TriggerType.RollsDie).Skip(rolls).Select(e => e.Amount).ToList();
                var made = game.Named(0, "Clown Robot").Count - tokens;
                Assert.That((results.Count, made), Is.EqualTo((3, results.Distinct().Count())));
                seen.Add(made);
            }
            Assert.That(seen.Count, Is.GreaterThan(1));
        }

        [TestCase(false, 3)]
        [TestCase(true, 0)]
        public void ColonelAutumnHasToBeThere(bool isGone, int counters)
        {
            var game = new TestGame().Main();
            var colonel = game.Put(0, Real("Colonel Autumn"));
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
            var friend = game.Resolve(0, MockDecks.Card("Friend", "{0}", "Legendary Creature — Human", "", 1, 1), "");
            if (isGone) Effects(game).Destroy(new[] { colonel.InstanceId });
            Finish(game, "Friend");
            Assert.That((friend.Zone, bears.Sum(Counters)), Is.EqualTo((ZoneType.Graveyard, counters)));
        }

        [Test]
        public void ColonelAutumnSeesItsOwnSacrifice()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var colonel = game.Resolve(0, Real("Colonel Autumn"), "WBC");
            Finish(game, "Colonel");
            Assert.That((colonel.Zone, Counters(bear)), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void UriangerMakesOnlyItsOwnCardsCheaper()
        {
            var game = new TestGame().Main();
            var urianger = game.Put(0, Real("Urianger Augurelt"));
            var top = game.PutOnTop(0, MockDecks.Card("Top", "{U}{C}{C}{2}", "Artifact", ""));
            game.Use(0, urianger, "Look at the top card");
            Finish(game, "Yes", "Exile");
            Assert.That((top.Zone, top.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            Effects(game).SetTapped(urianger.InstanceId, false);
            game.Use(0, urianger, "you may play cards exiled");
            Finish(game);
            game.GiveMana(0, "UC");
            game.AssertRejected(new CastSpell(0, top.InstanceId), "");
            game.GiveMana(0, "C");
            var life = game.Player(0).Life;
            game.Submit(new CastSpell(0, top.InstanceId));
            game.Notice();
            game.PassAround();
            Assert.That((game.Player(0).Life - life, top.Zone), Is.EqualTo((2, ZoneType.Stack)), "The life comes before the spell.");
            Finish(game);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PolliwallopNeedsBothCreatures(bool mineIsGone)
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Creature(2, 2, "", "Frog")), game.Put(1, Creature(4, 5)));
            var spell = game.Put(0, Real("Polliwallop"), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(mine), On(theirs) }));
            Effects(game).PhaseOut(new[] { (mineIsGone ? mine : theirs).InstanceId });
            Finish(game);
            Assert.That((theirs.DamageMarked, spell.Zone), Is.EqualTo((0, ZoneType.Graveyard)));
        }

        [Test]
        public void PolliwallopDealsTwiceThePower()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Creature(2, 2)), game.Put(1, Creature(4, 5)));
            game.Resolve(0, Real("Polliwallop"), "GCCC", On(mine), On(theirs));
            Assert.That((theirs.DamageMarked, mine.DamageMarked), Is.EqualTo((4, 0)));
        }

        [Test]
        public void OpportunisticDragonKeepsItsPrizeWhileItIsThere()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact Creature — Golem", "Flying\nWhen a creature an opponent controls dies, you gain 5 life.", 2, 2));
            var dragon = game.Resolve(0, Real("Opportunistic Dragon"), "RRCC");
            Finish(game);
            Assert.That((relic.ControllerId, relic.HasKeyword(Keyword.Flying), relic.Effective.Triggers.Count), Is.EqualTo((0, false, 0)));
            Take(game, 2, dragon);
            Assert.That((dragon.ControllerId, relic.ControllerId), Is.EqualTo((2, 0)));
            Take(game, 3, relic);
            relic.SummoningSickness = false;
            Assert.That((relic.ControllerId, relic.Effective.Triggers.Count), Is.EqualTo((3, 0)));
            game.Main(3);
            game.AdvanceTo(TurnStep.DeclareAttackers, 3);
            game.AssertRejected(new DeclareAttackers(3, new[] { new AttackDeclaration(relic.InstanceId, At(0)) }), "");
            var lives = game.State.Players.Select(p => p.Life).ToList();
            Kill(game, dragon);
            Assert.That((relic.Effective.Triggers.Count, relic.HasKeyword(Keyword.Flying)), Is.EqualTo((1, true)));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(lives), "Its ability was not there when the Dragon died.");
        }

        [Test]
        public void OpportunisticDragonIsTooLateWhenItIsGone()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact Creature — Golem", "Flying", 2, 2));
            var dragon = game.Resolve(0, Real("Opportunistic Dragon"), "RRCC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Destroy(new[] { dragon.InstanceId });
            Finish(game);
            Assert.That((relic.ControllerId, relic.HasKeyword(Keyword.Flying)), Is.EqualTo((1, true)));
            var bear = game.Put(0, Bear);
            game.Fight(bear, At(1), relic);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((relic.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)), "It could block.");
        }

        [Test]
        public void HoneCountersWorkByThemselves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var plain = game.Put(0, Equipment("Equip {1}"));
            var dwalin = game.Resolve(0, Real("Dwalin, Weaponmaster"), "RC");
            Finish(game);
            Assert.That((plain.GetCounters("hone"), Stats(bear)), Is.EqualTo((1, (2, 2))));
            Effects(game).Attach(plain.InstanceId, bear.InstanceId);
            Assert.That(Stats(bear), Is.EqualTo((3, 2)));
            Effects(game).AddCounters(plain.InstanceId, "hone", 2);
            game.Resolve(0, Instant("Target artifact loses all abilities until end of turn.", "{0}"), "", On(plain));
            Assert.That(Stats(bear), Is.EqualTo((5, 2)));
            Effects(game).Attach(plain.InstanceId, dwalin.InstanceId);
            Assert.That((Stats(bear), Stats(dwalin)), Is.EqualTo(((2, 2), (5, 1))));
            Effects(game).AddCounters(plain.InstanceId, "hone", -3);
            Assert.That(Stats(dwalin), Is.EqualTo((2, 1)));
        }

        [Test]
        public void StingCountsTheCreaturesOfOneOpponent()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 3; i++) game.Put(1, Bear);
            game.Put(2, Bear);
            var sting = game.Resolve(0, Real("Sting, Bilbo's Sword"), "CC");
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                var options = game.Options;
                game.Choose(System.Math.Max(0, options.FindIndex(o => o.Contains("P1") || o.Contains("Bear"))));
            }
            Finish(game);
            Assert.That((sting.GetCounters("hone"), sting.AttachedToId ?? 0, Stats(bear)), Is.EqualTo((3, bear.InstanceId, (5, 2))));
        }

        [TestCase(0, 2)]
        [TestCase(1, 0)]
        public void FatedInfatuationScriesOnlyInYourTurn(int turn, int scried)
        {
            var game = new TestGame().Main();
            if (turn == 1) game.AdvanceTo(TurnStep.Upkeep, 1);
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature gets +X/+X for each card with mana value 0 in a graveyard.", 1, 1));
            HandOver(game, 0);
            game.Resolve(0, Real("Fated Infatuation"), "UUU", On(hydra));
            Finish(game);
            var token = game.Named(0, "Hydra").Single(c => c.IsToken);
            Assert.That((token.ManaValue, game.State.History.Where(e => e.Type == TriggerType.Scries).Sum(e => e.Amount)), Is.EqualTo((1, scried)));
        }

        [Test]
        public void MetamorphosisPaysForAKicker()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(3, 3));
            var spell = game.Put(0, Real("Metamorphosis"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "Green");
            var mana = game.Player(0).ManaPool.Total;
            game.AssertRejected(new CastSpell(0, game.Put(0, Instant("You gain 1 life.", "{1}"), ZoneType.Hand).InstanceId), "");
            var kicked = game.Put(0, MockDecks.Card("Kicked", "{0}", "Creature — Elf", "Kicker {1}\nWhen this creature enters, if it was kicked, you gain 3 life.", 1, 1), ZoneType.Hand);
            game.Submit(new CastSpell(0, kicked.InstanceId, option: "Kicker"));
            Finish(game);
            Assert.That((mana, game.Player(0).ManaPool.Total, game.Player(0).Life), Is.EqualTo((mana, mana - 1, 43)));
            Assert.That(mana, Is.GreaterThan(0));
        }

        [Test]
        public void SagesOfFablesAddUp()
        {
            var game = new TestGame().Main();
            var sages = new[] { game.Put(0, Real("Sage of Fables")), game.Put(0, Real("Sage of Fables")) };
            var wizard = game.Resolve(0, MockDecks.Card("Wizard", "{0}", "Creature — Wizard", "This creature enters with a +1/+1 counter on it.", 1, 1), "");
            var other = game.Resolve(0, MockDecks.Card("Bird", "{0}", "Creature — Bird", "", 1, 1), "");
            Assert.That((Counters(wizard), Counters(other), sages.Sum(Counters)), Is.EqualTo((3, 0, 0)));
            var theirs = game.Put(1, MockDecks.Card("Their Wizard", "{0}", "Creature — Wizard", "", 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Put target creature card from a graveyard onto the battlefield under your control.", "{0}"), "", On(theirs));
            Assert.That((theirs.ControllerId, Counters(theirs)), Is.EqualTo((0, 2)));
        }

        [Test]
        public void SageOfFablesIsTooLateForAWizardThatEntersWithIt()
        {
            var game = new TestGame().Main();
            var (sage, wizard) = (game.Put(0, Real("Sage of Fables"), ZoneType.Graveyard), game.Put(0, Creature(1, 1, "", "Wizard"), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield.", "{0}"), "");
            Finish(game);
            Assert.That((sage.Zone, wizard.Zone, Counters(sage), Counters(wizard)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0, 0)));
        }

        [Test]
        public void GethNeedsTheExactNumber()
        {
            var game = new TestGame().Main();
            var geth = game.Put(0, Real("Geth, Lord of the Vault"));
            var relic = game.Put(1, Artifact("Relic", 2), ZoneType.Graveyard);
            var library = game.Player(1).Library.Count;
            game.GiveMana(0, "BCCC");
            game.AssertRejected(new ActivateAbility(0, geth.InstanceId, 0, new[] { On(relic) }, x: 3), "");
            game.Submit(new ActivateAbility(0, geth.InstanceId, 0, new[] { On(relic) }, x: 2));
            Finish(game);
            Assert.That((relic.ControllerId, relic.IsTapped, library - game.Player(1).Library.Count), Is.EqualTo((0, true, 2)));
        }

        [TestCase(0, 2)]
        [TestCase(2, 4)]
        public void InvasionOfTarkirDealsDamageInAnyCase(int dragons, int damage)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < dragons; i++) game.Put(0, Creature(4, 4, "", "Dragon"), ZoneType.Hand);
            var bear = game.Put(1, Creature(1, 9));
            game.Resolve(0, Two("Invasion of Tarkir"), "RC");
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var choice = game.State.PendingChoice.Options.ToList();
                var index = choice.FindIndex(o => o.Target.CardId == bear.InstanceId || o.CardId == bear.InstanceId);
                if (index < 0) index = choice.FindIndex(o => o.CardId is int id && game.State.GetCard(id).Zone == ZoneType.Hand);
                game.Choose(System.Math.Max(0, index));
            }
            Assert.That(bear.DamageMarked, Is.EqualTo(damage));
        }

        [Test]
        public void OsseousSticktwisterUsesItsLastPower()
        {
            var game = new TestGame().Main();
            foreach (var type in new[] { "Artifact", "Enchantment", "Instant", "Sorcery" }) game.Put(0, MockDecks.Card(type, "{1}", type, ""), ZoneType.Graveyard);
            var twister = game.Put(0, Real("Osseous Sticktwister"));
            for (var i = 1; i < 4; i++) EmptyHand(game, i);
            var bear = game.Put(2, Bear);
            game.Player(0).Hand.ToList();
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.Resolve(0, Instant("Target creature gets +3/+0 until end of turn.", "{0}"), "", On(twister));
            var life = game.Player(0).Life;
            Effects(game).Destroy(new[] { twister.InstanceId });
            Finish(game);
            Assert.That((string.Join(",", game.State.Players.Skip(1).Select(p => 40 - p.Life)), bear.Zone, game.Player(0).Life - life), Is.EqualTo(("5,0,5", ZoneType.Graveyard, 10)));
        }

        [Test]
        public void YurloksDoNotAddUp()
        {
            var game = new TestGame().Main();
            var yurlok = game.Put(0, Real("Yurlok of Scorch Thrash"));
            game.Put(1, Real("Yurlok of Scorch Thrash"));
            game.GiveMana(0, "C");
            game.Use(0, yurlok, "Each player adds");
            Finish(game);
            var lives = game.State.Players.Select(p => p.Life).ToList();
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Assert.That(game.State.Players.Select((p, i) => lives[i] - p.Life), Is.EqualTo(new[] { 3, 3, 3, 3 }));
        }

        [Test]
        public void CaitSithCountsTheExiledCard()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Cait Sith, Fortune Teller"));
            var bear = game.Put(0, Bear);
            game.PutOnTop(0, Artifact("Under", 5));
            var top = game.PutOnTop(0, Artifact("Top", 5));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.Target.CardId == bear.InstanceId)));
            }
            Assert.That(Stats(bear), Is.EqualTo((7, 2)));
        }

        [Test]
        public void TheAncientOneMillsForTheDiscardedCard()
        {
            var game = new TestGame().Main();
            var ancient = game.Put(0, Real("The Ancient One"));
            EmptyHand(game, 0);
            var dear = game.Put(0, Artifact("Dear", 6), ZoneType.Hand);
            game.GiveMana(0, "UBCC");
            game.Use(0, ancient, "target player mills");
            var library = game.Player(2).Library.Count;
            Finish(game, "Dear", "P2");
            Assert.That((dear.Zone, library - game.Player(2).Library.Count), Is.EqualTo((ZoneType.Graveyard, 6)));
        }

        [Test]
        public void RowansGrimSearchIsBargainedAsACopyToo()
        {
            var game = new TestGame().Main();
            game.Put(0, Artifact("Relic"));
            var spell = game.Put(0, Real("Rowan's Grim Search"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Bargain"));
            while (game.State.PendingChoice != null) game.Choose(0);
            var (life, hand, library) = (game.Player(0).Life, game.Player(0).Hand.Count, game.Player(0).Library.Count);
            game.Resolve(0, Instant("Copy target instant spell you control.", "{0}"), "", On(spell));
            Finish(game);
            Assert.That((life - game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((4, 4)));
            Assert.That(library - game.Player(0).Library.Count, Is.GreaterThanOrEqualTo(8), "Both looked at four cards, and at least two of them went to the graveyard.");
        }

        [Test]
        public void UnboundedPotentialProliferatesItsOwnCounters()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Bear), game.Put(1, Bear));
            var spell = game.Put(0, Real("Unbounded Potential"), ZoneType.Hand);
            game.GiveMana(0, "WWCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(one), On(two) }, option: "Entwine"));
            Finish(game, "All");
            Assert.That((Counters(one), Counters(two)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void AngelicRenewalReturnsOneOfThem()
        {
            var game = new TestGame().Main();
            var renewal = game.Put(0, Real("Angelic Renewal"));
            var (mine, stolen, theirs) = (game.Put(0, Named("Mine", 2, 2)), game.Put(0, Named("Stolen", 2, 2)), game.Put(1, Named("Theirs", 2, 2)));
            Take(game, 1, stolen);
            Take(game, 0, theirs);
            Effects(game).Destroy(new[] { mine.InstanceId, stolen.InstanceId, theirs.InstanceId });
            game.Notice();
            Assert.That(game.State.Stack.Count + game.State.PendingTriggers.Count, Is.EqualTo(2), "The one that is not yours goes to another graveyard.");
            Finish(game);
            Assert.That((renewal.Zone, new[] { mine, stolen, theirs }.Count(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void AngelicRenewalReturnsWhatWasACreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Angelic Renewal"));
            var relic = game.Put(0, Artifact("Relic"));
            game.Resolve(0, Instant("Until end of turn, target artifact becomes a 2/2 artifact creature.", "{0}"), "", On(relic));
            Kill(game, relic);
            Assert.That((relic.Zone, relic.IsCreature), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void AngelicRenewalIsGoneBefore()
        {
            var game = new TestGame().Main();
            var renewal = game.Put(0, Real("Angelic Renewal"));
            var bear = game.Put(0, Bear);
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Notice();
            Effects(game).Destroy(new[] { renewal.InstanceId });
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(false, 3)]
        [TestCase(true, 2)]
        public void VolleyVeteranCountsLate(bool isGone, int damage)
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, Creature(1, 9));
            game.Put(0, Creature(1, 1, "", "Goblin"));
            var veteran = game.Resolve(0, Real("Volley Veteran"), "RCCC");
            game.Put(0, Creature(1, 1, "", "Goblin"));
            if (isGone) Effects(game).Destroy(new[] { veteran.InstanceId });
            Finish(game);
            Assert.That(theirs.DamageMarked, Is.EqualTo(damage));
        }

        [Test]
        public void TheMotherlodeStopsBlockersThatComeLater()
        {
            var game = new TestGame().Main();
            var robot = game.Put(0, Real("The Motherlode, Excavator"));
            var land = game.Put(1, MockDecks.Card("Tower", "", "Land", "{T}: Add {C}."));
            var flier = game.Put(1, Creature(1, 1, "Flying"));
            var other = game.Put(1, Creature(1, 1, "Flying"));
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 4);
            game.Attack((robot, At(1)));
            Finish(game, "Pay", "Yes");
            var late = game.Put(1, Bear);
            Assert.That((land.Zone, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((ZoneType.Graveyard, 0)));
            game.Resolve(0, Instant("Target creature loses flying until end of turn.", "{0}"), "", On(other));
            Assert.That(new[] { flier, other, late }.Select(c => ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(c.InstanceId, robot.InstanceId)) == null), Is.EqualTo(new[] { true, false, false }));
        }

        [Test]
        public void TheMotherlodeNeedsItsTarget()
        {
            var game = new TestGame().Main();
            var robot = game.Put(0, Real("The Motherlode, Excavator"));
            var land = game.Put(1, MockDecks.Card("Tower", "", "Land", "{T}: Add {C}."));
            var bear = game.Put(1, Bear);
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 4);
            game.Attack((robot, At(1)));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Pay") || o.Contains("Yes"))));
            Assert.That((game.State.Stack.Count, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((1, 0)));
            Effects(game).Sacrifice(new[] { land.InstanceId });
            Finish(game);
            Assert.That(ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(bear.InstanceId, robot.InstanceId)), Is.Null);
        }

        [Test]
        public void TheMotherlodeCountsWhenItResolves()
        {
            var game = new TestGame().Main();
            var tower = MockDecks.Card("Tower", "", "Land", "{T}: Add {C}.");
            var gone = game.Put(1, tower);
            for (var i = 0; i < 2; i++) game.Put(1, tower);
            game.Put(1, Forest);
            game.Resolve(0, Real("The Motherlode, Excavator"), "RRCCC");
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say("P1");
            Effects(game).Sacrifice(new[] { gone.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(2));
        }

        [Test]
        public void WakeTheDeadIsForTheCombatOfOthers()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Named("One", 1, 1), ZoneType.Graveyard), game.Put(0, Named("Two", 2, 2), ZoneType.Graveyard));
            var spell = game.Put(0, Real("Wake the Dead"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.GiveMana(0, "BBCC");
            var cast = new CastSpell(0, spell.InstanceId, 0, new[] { On(one), On(two) }, x: 2);
            game.AssertRejected(cast, "");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            HandOver(game, 0);
            game.GiveMana(0, "BBCC");
            game.AssertRejected(cast, "");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            HandOver(game, 0);
            game.GiveMana(0, "BBCC");
            game.Submit(cast);
            Finish(game);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
            Take(game, 2, two);
            GoTo(game, TurnStep.EndStep, 1);
            Finish(game);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            Effects(game).MoveCards(game.State.Battlefield.Where(c => c.AttachedToId == two.InstanceId).Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
            GoTo(game, TurnStep.EndStep, 2);
            Finish(game);
            Assert.That((two.Zone, two.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)), "It triggers only once.");
        }

        [Test]
        public void AggressiveMiningWorksInEveryTurn()
        {
            var game = new TestGame().Main();
            var mining = game.Put(0, Real("Aggressive Mining"));
            for (var i = 0; i < 5; i++) game.Put(0, Forest);
            game.AssertRejected(new PlayLand(0, game.Player(0).Hand.First(c => c.Effective.HasType("Land")).InstanceId), "");
            var hand = game.Player(0).Hand.Count;
            game.Use(0, mining, "Draw two cards");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, CanUse(game, mining)), Is.EqualTo((2, false)));
            game.Resolve(0, Sorcery("Search your library for a basic land card, put it onto the battlefield, then shuffle.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")), Is.EqualTo(5));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            HandOver(game, 0);
            Assert.That(CanUse(game, mining), Is.True);
        }

        [Test]
        public void NiblisOfFrostHoldsACreatureForOneUntapStep()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Niblis of Frost"));
            var theirs = game.Put(1, Bear);
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
                Finish(game);
            }
            Assert.That(theirs.IsTapped, Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(theirs.IsTapped, Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 2);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(theirs.IsTapped, Is.False);
        }

        [Test]
        public void DemonOfLoathingTakesACreatureThatIsStillThere()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Demon of Loathing"));
            var (blocker, bear) = (game.Put(1, Creature(1, 1, "Flying")), game.Put(1, Bear));
            game.Fight(demon, At(1), blocker);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((blocker.Zone, bear.Zone, 40 - game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 6)));
        }

        [Test]
        public void ImmerwolfHelpsOnceAndNeverItself()
        {
            var game = new TestGame().Main();
            var (wolf, both, bird) = (game.Put(0, Real("Immerwolf")), game.Put(0, Creature(2, 2, "", "Wolf Werewolf")), game.Put(0, Creature(1, 1, "", "Bird")));
            Assert.That((Stats(wolf), Stats(both), Stats(bird)), Is.EqualTo(((2, 2), (3, 3), (1, 1))));
        }

        [TestCase("Destroy none", 0)]
        [TestCase("Mine", 1)]
        public void DuneblastSparesOneCreature(string word, int left)
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Mine", 2, 2)), game.Put(1, Named("Theirs", 2, 2)));
            game.Cast(0, Real("Duneblast"), "WBGCCCC");
            game.PassAround();
            var options = game.Options;
            game.Choose(left == 1 ? options.FindIndex(o => o.Contains(word)) : options.Count - 1);
            Finish(game);
            Assert.That((game.State.Battlefield.Count(c => c.IsCreature), mine.Zone == ZoneType.Battlefield, theirs.Zone), Is.EqualTo((left, left == 1, ZoneType.Graveyard)));
        }

        [Test]
        public void SoulManipulationChoosesBothTargetsAtOnce()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, MockDecks.Creature("Bear", "{0}", "Bear", 2, 2), "");
            var spell = game.Put(0, Real("Soul Manipulation"), ZoneType.Hand);
            game.GiveMana(0, "UBC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear), On(bear) }, new[] { 0, 1 }), "");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }, new[] { 1 }), "");
            var old = game.Put(0, Bear, ZoneType.Graveyard);
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear), On(old) }, new[] { 0, 1 }));
            Finish(game);
            Assert.That((bear.Zone, old.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void SphereOfResistanceIsForEverybody()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Sphere of Resistance"));
            foreach (var player in new[] { 0, 1 })
            {
                HandOver(game, player);
                var spell = game.Put(player, Instant("You gain 1 life.", "{0}"), ZoneType.Hand);
                game.AssertRejected(new CastSpell(player, spell.InstanceId), "");
                game.GiveMana(player, "C");
                game.Submit(new CastSpell(player, spell.InstanceId));
                Finish(game);
            }
        }

        [Test]
        public void StewardOfTheHarvestGivesActivatedAbilities()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var forest = game.Put(0, Forest, ZoneType.Graveyard);
            var ruin = game.Put(0, MockDecks.Card("Ruin", "", "Land", "Whenever you gain life, draw a card.\n{2}, Sacrifice this land: You gain 5 life."), ZoneType.Graveyard);
            game.Cast(0, Real("Steward of the Harvest"), "GCCC");
            game.PassAround();
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(0);
            Finish(game);
            Assert.That((forest.Zone, ruin.Zone, bear.Effective.Triggers.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 0)));
            Assert.That(bear.Effective.ManaOptions.Count, Is.EqualTo(1));
            game.GiveMana(0, "CC");
            game.Use(0, bear, "You gain 5 life");
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 45)), "The creature is what is sacrificed.");
        }

        [Test]
        public void ChevillsShareTheirBounties()
        {
            var game = new TestGame().Main();
            var (mine, other) = (game.Put(0, Real("Chevill, Bane of Monsters")), game.Put(1, Real("Chevill, Bane of Monsters")));
            game.Put(2, Named("Prey", 2, 2));
            game.Put(3, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game, "Prey");
            var marked = game.State.Battlefield.Single(c => c.GetCounters("bounty") > 0);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.State.Battlefield.Sum(c => c.GetCounters("bounty")), Is.EqualTo(1), marked.Name);
            var (first, two, hand) = (game.Player(0).Life, game.Player(1).Life, game.Player(1).Hand.Count);
            Effects(game).MoveCards(new[] { marked.InstanceId, other.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            Assert.That((game.Player(0).Life - first, game.Player(1).Life - two, game.Player(1).Hand.Count - hand), Is.EqualTo((3, 3, 1)), "Also when Chevill leaves together with it.");
        }

        [Test]
        public void ChevillAlsoSeesWhatIsNoCreatureAnyMore()
        {
            var game = new TestGame().Main();
            var chevill = game.Put(0, Real("Chevill, Bane of Monsters"));
            var relic = game.Put(1, Artifact("Relic"));
            Effects(game).AddCounters(relic.InstanceId, "bounty", 1);
            var life = game.Player(0).Life;
            Kill(game, relic);
            Assert.That(game.Player(0).Life - life, Is.EqualTo(3));
            var second = game.Put(1, Bear);
            Effects(game).AddCounters(second.InstanceId, "bounty", 1);
            Kill(game, chevill);
            Kill(game, second);
            Assert.That(game.Player(0).Life - life, Is.EqualTo(3));
        }

        [TestCase("{X}{G}", 0)]
        [TestCase("{3}{G}", 1)]
        public void SummonersSendingLooksAtTheExiledCard(string cost, int counters)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Summoner's Sending"));
            var card = game.Put(1, MockDecks.Creature("Dead", cost, "Beast", 1, 1), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Dead", "Yes");
            var spirit = game.Named(0, "Spirit").Single();
            Assert.That((card.Zone, Counters(spirit)), Is.EqualTo((ZoneType.Exile, counters)));
        }

        [Test]
        public void BreechesFlipsOnlyForAnArtifact()
        {
            var (won, lost) = (0, 0);
            for (var before = 0; before < 8; before++)
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Breeches, the Blastmaker"));
                var relic = game.Put(0, Artifact("Relic"));
                for (var i = 0; i < before; i++) Effects(game).Shuffle(3);
                game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
                var life = game.Player(0).Life;
                game.Resolve(0, Instant("You gain 10 life.", "{3}"), "CCC");
                Finish(game, "P1", "Yes");
                Assert.That(relic.Zone, Is.EqualTo(ZoneType.Graveyard));
                var (gained, damage) = (game.Player(0).Life - life, 40 - game.Player(1).Life);
                if (gained == 20 && damage == 0) won++;
                else if (gained == 10 && damage == 3) lost++;
                else Assert.Fail($"{gained} and {damage}");
            }
            Assert.That((won > 0, lost > 0), Is.EqualTo((true, true)));
        }

        [Test]
        public void BreechesWithoutAnArtifactDoesNothing()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Breeches, the Blastmaker"));
            game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
            game.Resolve(0, Instant("You gain 10 life.", "{3}"), "CCC");
            Finish(game);
            Assert.That((game.Player(0).Life, game.State.Players.Skip(1).Sum(p => p.Life)), Is.EqualTo((51, 120)));
        }

        [Test]
        public void WeatheredRunestoneLetsLandsThrough()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Weathered Runestone"));
            var (bear, land) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Forest, ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield.", "{0}"), "", On(bear));
            game.Resolve(0, Sorcery("Return target land card from your graveyard to the battlefield.", "{0}"), "", On(land));
            Assert.That((bear.Zone, land.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            var second = game.Put(0, Forest, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Until end of turn, you may play lands and cast spells from your graveyard.", "{0}"), "");
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "");
            game.Submit(new PlayLand(0, second.InstanceId));
            game.Resolve(0, Sorcery("Exile target card from your graveyard. You may cast it this turn.", "{0}"), "", On(bear));
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game);
            Assert.That((second.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [TestCase(9, 9)]
        [TestCase(8, 0)]
        public void NineFingersKeeneCountsTheGatesInAnyCase(int gates, int cards)
        {
            var game = new TestGame().Main();
            var keene = game.Put(0, Real("Nine-Fingers Keene"));
            for (var i = 0; i < gates; i++) game.Put(0, MockDecks.Card("Gate " + i, "", "Land — Gate", "{T}: Add {C}."));
            var hand = game.Player(0).Hand.Count;
            game.Fight(keene, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [Test]
        public void FerventChampionMakesEquippingCheap()
        {
            var game = new TestGame().Main();
            var (champion, bear) = (game.Put(0, Real("Fervent Champion")), game.Put(0, Bear));
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {3}"));
            game.AssertRejected(new ActivateAbility(0, sword.InstanceId, 0, new[] { On(bear) }), "");
            game.Submit(new ActivateAbility(0, sword.InstanceId, 0, new[] { On(champion) }));
            Finish(game);
            Assert.That(sword.AttachedToId, Is.EqualTo((int?)champion.InstanceId));
        }

        [TestCase("Cast", ZoneType.Battlefield)]
        [TestCase("Don't", ZoneType.Library)]
        public void NeeraPutsWhatIsNotCastOnTheBottom(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Neera, Wild Mage"));
            var found = game.PutOnTop(0, Artifact("Found", 7));
            var land = game.PutOnTop(0, MockDecks.BasicLand('W'));
            var spell = game.Cast(0, Instant("You gain 5 life.", "{0}"), "");
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var options = game.Options;
                var isLast = options.Any(o => o.Contains("Found")) || game.State.PendingChoice.Prompt.Contains("Found");
                game.Choose(!isLast ? 0 : answer == "Cast" ? 0 : options.Count - 1);
            }
            Assert.That((found.Zone, spell.Zone, land.Zone, game.Player(0).Life), Is.EqualTo((zone, ZoneType.Library, ZoneType.Library, 40)));
            var last = game.Player(0).Library.Skip(game.Player(0).Library.Count - 3).ToList();
            Assert.That(last.Contains(land) && last.Contains(spell) && last.Contains(found) == (zone == ZoneType.Library), Is.True);
        }

        [Test]
        public void CommenceTheEndgameCountsTheDrawnCards()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Bear, ZoneType.Hand);
            game.Resolve(0, Real("Commence the Endgame"), "UUCCCC");
            Finish(game);
            Assert.That(Counters(game.Player(0).Battlefield.Single(c => c.Effective.HasType("Army"))), Is.EqualTo(3));
        }

        [Test]
        public void DovinStopsDamageUntilYourNextTurn()
        {
            var game = new TestGame().Main();
            var dovin = game.Put(0, Real("Dovin, Hand of Control"));
            Effects(game).AddCounters(dovin.InstanceId, CounterType.Loyalty, 5);
            var (theirs, victim) = (game.Put(1, Creature(3, 3)), game.Put(2, Creature(1, 9)));
            game.Use(0, dovin, "prevent all damage", On(theirs));
            Finish(game);
            Effects(game).Destroy(new[] { dovin.InstanceId });
            game.Notice();
            Effects(game).DealDamage(theirs.InstanceId, On(victim), 3);
            Effects(game).DealDamage(victim.InstanceId, On(theirs), 2);
            Assert.That((theirs.DamageMarked, victim.DamageMarked), Is.EqualTo((0, 0)));
            GoTo(game, TurnStep.EndStep, 3);
            Effects(game).DealDamage(theirs.InstanceId, On(victim), 3);
            Assert.That(victim.DamageMarked, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Effects(game).DealDamage(theirs.InstanceId, On(victim), 3);
            Assert.That(victim.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void DovinStillStopsDamageWhenItsPlayerIsGone()
        {
            var game = new TestGame().Main();
            var dovin = game.Put(0, Real("Dovin, Hand of Control"));
            Effects(game).AddCounters(dovin.InstanceId, CounterType.Loyalty, 5);
            var (theirs, victim) = (game.Put(1, Creature(3, 3)), game.Put(2, Creature(1, 9)));
            game.Use(0, dovin, "prevent all damage", On(theirs));
            Finish(game);
            Effects(game).LoseGame(0, "gone");
            game.Notice();
            game.AdvanceTo(TurnStep.EndStep, 3);
            Effects(game).DealDamage(theirs.InstanceId, On(victim), 3);
            Assert.That(victim.DamageMarked, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Effects(game).DealDamage(theirs.InstanceId, On(victim), 3);
            Assert.That(victim.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void MowuEntersWithOneMore()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Helper", "{1}", "Enchantment", "Each creature you control enters with an additional +1/+1 counter on it."));
            var mowu = game.Resolve(0, Real("Mowu, Loyal Companion"), "GCCC");
            Assert.That(Counters(mowu), Is.EqualTo(2));
            Effects(game).AddCounters(mowu.InstanceId, CounterType.PlusOnePlusOne, 3);
            Assert.That(Counters(mowu), Is.EqualTo(6));
        }

        [Test]
        public void AzorsElocutorsLoseOneForEachSource()
        {
            var game = new TestGame().Main();
            var elocutors = game.Put(0, Real("Azor's Elocutors"));
            Effects(game).AddCounters(elocutors.InstanceId, "filibuster", 5);
            game.Notice();
            Assert.That(game.State.IsGameOver, Is.False, "Only the ability of the upkeep looks at them.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var (one, two) = (game.Put(1, Creature(3, 3)), game.Put(1, Creature(4, 4)));
            game.Attack((one, At(0)), (two, At(0)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(elocutors.GetCounters("filibuster"), Is.EqualTo(3));
            Effects(game).AddCounters(elocutors.InstanceId, "filibuster", 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            GoTo(game, TurnStep.Draw, 0);
            Assert.That(game.State.IsGameOver, Is.True);
        }

        [Test]
        public void WitherbloomCommandDoesWhatItCan()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var spell = game.Put(0, Real("Witherbloom Command"), ZoneType.Hand);
            game.GiveMana(0, "BG");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear), At(2) }, new[] { 2, 3 }));
            Effects(game).Sacrifice(new[] { bear.InstanceId });
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((42, 38)));
            var second = game.Put(0, Real("Witherbloom Command"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "BG");
            game.Submit(new CastSpell(0, second.InstanceId, 0, new[] { At(0), At(2) }, new[] { 0, 3 }));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0), "One of the milled lands came to the hand.");
        }

        [Test]
        public void ProfaneMementoSeesCardsOfOpponents()
        {
            var game = new TestGame().Main();
            var memento = game.Put(0, Real("Profane Memento"));
            var stolen = game.Put(1, Bear);
            Take(game, 0, stolen);
            Kill(game, stolen);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            Kill(game, game.Put(0, Bear));
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            HandOver(game, 1);
            game.Resolve(1, Instant("Create a 1/1 white Soldier creature token.", "{0}"), "");
            Kill(game, game.Named(1, "Soldier").Single());
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            Effects(game).Discard(1, new[] { game.Put(1, Bear, ZoneType.Hand).InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            Kill(game, memento, game.Put(1, Bear));
            Assert.That(game.Player(0).Life, Is.EqualTo(42), "It is not there any more when the card arrives.");
        }

        [Test]
        public void ResoluteWatchdogMayTargetItself()
        {
            var game = new TestGame().Main();
            var dog = game.Put(0, Real("Resolute Watchdog"));
            game.GiveMana(0, "C");
            game.Use(0, dog, "indestructible", On(dog));
            Finish(game);
            Assert.That(dog.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(false, 4)]
        [TestCase(true, 0)]
        public void MasterOfWavesKeepsItsElementalsAlive(bool isGone, int left)
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Blue", "{U}{U}{U}", "Enchantment", ""));
            var master = game.Resolve(0, Real("Master of Waves"), "UCCC");
            Finish(game);
            var tokens = game.Named(0, "Elemental");
            Assert.That((tokens.Count, tokens.All(t => Stats(t) == (2, 1))), Is.EqualTo((4, true)));
            if (isGone) Kill(game, master);
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(left));
        }

        [Test]
        public void StaffOfTheDeathMagusSeesSwampsOfAllKinds()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Staff of the Death Magus"));
            var (dual, other) = (game.Put(0, MockDecks.Card("Dual", "", "Land — Swamp Forest", ""), ZoneType.Hand), game.Put(0, MockDecks.Card("Caves", "", "Land", "{T}: Add {B}."), ZoneType.Hand));
            game.Submit(new PlayLand(0, dual.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Resolve(0, Sorcery("Put a land card from your hand onto the battlefield.", "{0}"), "");
            Finish(game, "Caves");
            Assert.That((other.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 41)));
            var black = game.Cast(0, Instant("You gain 100 life.", "{B}"), "B");
            game.Resolve(0, Instant("Copy target instant spell you control.", "{0}"), "", On(black));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(242));
        }

        [Test]
        public void ScuttlemuttMayChooseSeveralColors()
        {
            var game = new TestGame().Main();
            var mutt = game.Put(0, Real("Scuttlemutt"));
            var bear = game.Put(0, Bear);
            game.Use(0, mutt, "becomes the color", On(bear));
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            var answers = 0;
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                var index = game.Options.FindIndex(o => (answers == 0 && o.StartsWith("Blue")) || (answers == 1 && o.StartsWith("Red")));
                game.Choose(index >= 0 ? index : game.Options.Count - 1);
                answers++;
            }
            Assert.That(bear.Effective.Colors.Count, Is.EqualTo(2), string.Join(",", bear.Effective.Colors));
        }

        [Test]
        public void SkeletonKeyUsesNegativePower()
        {
            var game = new TestGame().Main();
            var (bear, key) = (game.Put(0, Creature(1, 3)), game.Put(0, Real("Skeleton Key")));
            var (zero, one) = (game.Put(1, Creature(0, 4)), game.Put(1, Creature(1, 1)));
            Effects(game).Attach(key.InstanceId, bear.InstanceId);
            game.Attack((bear, At(1)));
            Assert.That(new[] { zero, one }.Select(c => ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(c.InstanceId, bear.InstanceId)) == null), Is.EqualTo(new[] { true, true }));
            game.Resolve(0, Instant("Target creature gets -2/-0 until end of turn.", "{0}"), "", On(bear));
            Assert.That(new[] { zero, one }.Select(c => ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(c.InstanceId, bear.InstanceId)) == null), Is.EqualTo(new[] { false, false }));
        }

        [Test]
        public void AbidingGraceFindsCardsWithX()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Abiding Grace"));
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "", 1, 1), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Return", "Hydra");
            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheFalconMayReturnWhatItWants()
        {
            var game = new TestGame().Main();
            var falcon = game.Put(0, Real("The Falcon, Airship Restored"));
            var pilot = game.Put(0, Creature(2, 2));
            var dead = game.Put(0, Creature(5, 5), ZoneType.Graveyard);
            game.Use(0, falcon, "Crew");
            Finish(game);
            game.Fight(falcon, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((falcon.Zone, dead.Zone, pilot.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true)));
            game.GiveMana(0, "BCCCC");
            game.Use(0, falcon, "Return");
            Finish(game);
            Assert.That((falcon.Zone, falcon.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void GontiKeepsThePermissionForYou()
        {
            var game = new TestGame().Main();
            var gonti = game.Put(0, Real("Gonti, Canny Acquisitor"));
            var top = game.PutOnTop(1, MockDecks.Card("Top", "{W}{W}", "Artifact", ""));
            game.Fight(gonti, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Finish(game);
            Assert.That((top.Zone, top.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            Take(game, 2, gonti);
            game.Main(2);
            game.GiveMana(2, "WW");
            game.AssertRejected(new CastSpell(2, top.InstanceId), "");
            Effects(game).Destroy(new[] { gonti.InstanceId });
            game.Main(0);
            game.GiveMana(0, "BB");
            game.Submit(new CastSpell(0, top.InstanceId));
            Finish(game);
            Assert.That((top.Zone, top.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void NaliaChecksThePartyTwice()
        {
            foreach (var isBroken in new[] { false, true })
            {
                var game = new TestGame().Main();
                var nalia = game.Put(0, Real("Nalia de'Arnise"));
                var party = new[] { "Cleric", "Wizard", "Warrior" }.Select(t => game.Put(0, Creature(1, 1, "", t))).ToList();
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                Assert.That(game.State.Stack.Count, Is.EqualTo(1));
                if (isBroken) Effects(game).Destroy(new[] { party[0].InstanceId });
                Finish(game);
                Assert.That((Counters(nalia), nalia.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((isBroken ? 0 : 1, !isBroken)));
                if (!isBroken) Kill(game, party[0]);
                Assert.That(party[1].HasKeyword(Keyword.Deathtouch), Is.EqualTo(!isBroken), "It stays when the party gets smaller.");
            }
        }

        [Test]
        public void NaliaCastsPartyMembersFromTheTop()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nalia de'Arnise"));
            var cleric = game.PutOnTop(0, MockDecks.Creature("Priest", "{0}", "Cleric", 1, 1));
            game.Submit(new CastSpell(0, cleric.InstanceId));
            Finish(game);
            var beast = game.PutOnTop(0, MockDecks.Creature("Beast", "{0}", "Beast", 1, 1));
            game.AssertRejected(new CastSpell(0, beast.InstanceId), "");
            var cycler = game.PutOnTop(0, MockDecks.Card("Cycler", "{9}", "Creature — Wizard", "Cycling {0}", 1, 1));
            Assert.That((cleric.Zone, CanUse(game, cycler)), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [TestCase(3, 0, 0)]
        [TestCase(4, 2, 0)]
        [TestCase(8, 2, 8)]
        public void TellahCountsTheManaAlsoWhenItIsGone(int mana, int drawn, int damage)
        {
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame().Main();
                var tellah = game.Put(0, Real("Tellah, Great Sage"));
                game.Cast(0, Instant("You gain 1 life.", "{" + mana + "}"), new string('C', mana));
                if (isGone) Effects(game).Destroy(new[] { tellah.InstanceId });
                var hand = game.Player(0).Hand.Count;
                Finish(game);
                Assert.That((game.Named(0, "Hero").Count, game.Player(0).Hand.Count - hand, 40 - game.Player(1).Life, 40 - game.Player(3).Life, tellah.Zone == ZoneType.Graveyard),
                    Is.EqualTo((1, drawn, damage, damage, isGone || damage > 0)));
            }
        }

        [Test]
        public void BloodflowConnoisseurMayEatItself()
        {
            var game = new TestGame().Main();
            var vampire = game.Put(0, Real("Bloodflow Connoisseur"));
            game.Use(0, vampire, "Put a +1/+1 counter");
            while (game.State.PendingChoice != null) game.Choose(0);
            Finish(game);
            Assert.That(vampire.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void HypnoticSpecterNeedsDamageToAnOpponent()
        {
            var game = new TestGame().Main();
            var specter = game.Put(0, Real("Hypnotic Specter"));
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            Effects(game).DealDamage(specter.InstanceId, At(0), 2);
            Finish(game);
            Effects(game).DealDamage(specter.InstanceId, On(game.Put(1, Creature(1, 9))), 2);
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(hands));
            Effects(game).DealDamage(specter.InstanceId, At(2), 2);
            Finish(game);
            Assert.That(hands[2] - game.Player(2).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void LuxuriousLocomotiveRemembersItsCrew()
        {
            var game = new TestGame().Main();
            var train = game.Put(0, Real("Luxurious Locomotive"));
            var crew = new[] { game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1)) };
            game.Use(0, train, "Crew");
            foreach (var one in crew) if (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == one.InstanceId)));
            Finish(game);
            var tapped = crew.Count(c => c.IsTapped);
            Assert.That(CanUse(game, train), Is.False, "Only once each turn.");
            game.Attack((train, At(1)));
            Effects(game).Destroy(crew.Select(c => c.InstanceId).ToList());
            Finish(game);
            Assert.That((tapped > 0, game.Named(0, "Treasure").Count), Is.EqualTo((true, tapped)));
        }

        [Test]
        public void GrinningIgnusGivesManaAtOnce()
        {
            var game = new TestGame().Main();
            var ignus = game.Resolve(0, Real("Grinning Ignus"), "RCC");
            game.GiveMana(0, "R");
            var mana = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == ignus.InstanceId);
            game.Submit(mana);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((ignus.Zone, game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 0, 3)));
            var second = game.Put(0, Real("Grinning Ignus"));
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == second.InstanceId), Is.False, "Only as a sorcery.");
        }

        [Test]
        public void CrypticGatewayNeedsATypeOfEach()
        {
            var game = new TestGame().Main();
            var gateway = game.Put(0, Real("Cryptic Gateway"));
            var (one, two) = (game.Put(0, Creature(1, 1, "", "Elf Wizard")), game.Put(0, Creature(1, 1, "", "Human Warrior")));
            one.SummoningSickness = two.SummoningSickness = true;
            EmptyHand(game, 0);
            var (wrong, right) = (game.Put(0, MockDecks.Creature("Wrong", "{5}", "Elf Druid", 5, 5), ZoneType.Hand), game.Put(0, MockDecks.Creature("Right", "{5}", "Elf Warrior", 5, 5), ZoneType.Hand));
            game.Use(0, gateway, "You may put a creature card");
            Finish(game, "Yes");
            Assert.That((one.IsTapped, two.IsTapped, wrong.Zone, right.Zone), Is.EqualTo((true, true, ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void QuintoriusSeesSeveralCardsOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Quintorius, History Chaser"));
            for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Exile all creature cards from your graveyard.", "{0}"), "");
            Finish(game);
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(1));
        }

        [Test]
        public void VengefulPossessionNeedsItsTarget()
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, Bear);
            game.Cast(0, Real("Vengeful Possession"), "RCC", On(theirs));
            Effects(game).Sacrifice(new[] { theirs.InstanceId });
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 0)));
        }

        [Test]
        public void DragonlairSpiderDoesNotNeedTheSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dragonlair Spider"));
            HandOver(game, 1);
            var spell = game.Cast(1, Instant("You gain 1 life.", "{0}"), "");
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((game.Named(0, "Insect").Count, game.Player(1).Life), Is.EqualTo((1, 40)));
        }

        [Test]
        public void HeroOfGomaFadaTriggersForEachAlly()
        {
            var game = new TestGame().Main();
            var (hero, ally) = (game.Put(0, Real("Hero of Goma Fada"), ZoneType.Graveyard), game.Put(0, Creature(1, 1, "", "Ally"), ZoneType.Graveyard));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield.", "{0}"), "");
            Assert.That(game.State.Stack.Count + game.State.PendingTriggers.Count, Is.EqualTo(2));
            Finish(game);
            Assert.That(new[] { hero, ally, bear }.All(c => c.HasKeyword(Keyword.Indestructible)), Is.True);
        }

        [Test]
        public void PhyrexianAwakeningIsNotNeededAfterTheAttack()
        {
            var game = new TestGame().Main();
            var awakening = game.Put(0, Real("Phyrexian Awakening"));
            var one = game.Put(0, Creature(2, 2, "", "Phyrexian"));
            game.Attack((one, At(1)));
            Effects(game).Destroy(new[] { awakening.InstanceId });
            game.Notice();
            Assert.That((one.IsTapped, IsAttacking(game, one)), Is.EqualTo((false, true)));
        }

        [Test]
        public void CallForUnityCountsOnlyOnce()
        {
            var game = new TestGame().Main();
            var unity = game.Put(0, Real("Call for Unity"));
            var bear = game.Put(0, Bear);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).Sacrifice(new[] { game.Put(0, Artifact("One")).InstanceId, game.Put(0, Artifact("Two")).InstanceId });
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((unity.GetCounters("unity"), Stats(bear)), Is.EqualTo((1, (3, 3))));
        }

        [Test]
        public void BasrisLieutenantSeesEverybodyWithCounters()
        {
            var game = new TestGame().Main();
            var lieutenant = game.Resolve(0, Real("Basri's Lieutenant"), "WCCC");
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
            Finish(game, "Lieutenant");
            Assert.That(Counters(lieutenant), Is.EqualTo(1));
            Effects(game).AddCounters(bears[0].InstanceId, CounterType.PlusOnePlusOne, 3);
            Effects(game).AddCounters(bears[1].InstanceId, CounterType.PlusOnePlusOne, 1);
            Kill(game, bears.Append(lieutenant).ToArray());
            Assert.That(game.Named(0, "Knight").Count, Is.EqualTo(3));
        }

        [Test]
        public void BasrisLieutenantSeesCountersThatWereTakenAwayByDying()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Basri's Lieutenant"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).AddCounters(bear.InstanceId, CounterType.MinusOneMinusOne, 3);
            Finish(game);
            Assert.That((bear.Zone, game.Named(0, "Knight").Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void EssenceSliverIsTooLateForAPlayerAtZero()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Essence Sliver"));
            var sliver = game.Put(1, Creature(3, 3, "", "Sliver"));
            Effects(game).ChangeLife(1, 2 - game.Player(1).Life);
            Effects(game).DealDamage(sliver.InstanceId, At(1), 2);
            Finish(game);
            Assert.That(game.Player(1).HasLost, Is.True);
            var second = new TestGame().Main();
            second.Put(0, Real("Essence Sliver"));
            var theirs = second.Put(1, Creature(3, 3, "", "Sliver"));
            Effects(second).DealDamage(theirs.InstanceId, At(2), 2);
            Finish(second);
            Assert.That((second.Player(0).Life, second.Player(1).Life), Is.EqualTo((40, 42)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PlasmaCasterWorksOnWithoutTheEquipment(bool isGone)
        {
            var game = new TestGame().Main();
            var (bear, caster) = (game.Put(0, Bear), game.Put(0, Real("Plasma Caster")));
            var (blocker, other) = (game.Put(1, Creature(1, 9)), game.Put(1, Creature(1, 9)));
            Effects(game).Attach(caster.InstanceId, bear.InstanceId);
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 2);
            game.Fight(bear, At(1), blocker);
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(4));
            game.AssertRejected(new ActivateAbility(0, caster.InstanceId, 0, new[] { On(other) }), "");
            game.Use(0, caster, "Flip a coin", On(blocker));
            if (isGone) Effects(game).Destroy(new[] { caster.InstanceId });
            Finish(game);
            Assert.That(blocker.Zone == ZoneType.Exile || blocker.DamageMarked == 1, Is.True);
        }

        [Test]
        public void FrenziedSaddlebruteHelpsOthersAgainstYourOpponents()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Frenzied Saddlebrute"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var fresh = game.Put(1, Bear);
            fresh.SummoningSickness = true;
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(fresh.HasKeyword(Keyword.Haste), Is.False);
            game.AssertRejected(new DeclareAttackers(1, new[] { new AttackDeclaration(fresh.InstanceId, At(0)) }), "");
            game.Submit(new DeclareAttackers(1, new[] { new AttackDeclaration(fresh.InstanceId, At(2)) }));
            Assert.That(IsAttacking(game, fresh), Is.True);
        }

        [Test]
        public void CuriousForagerNeedsEnoughToForage()
        {
            var game = new TestGame().Main();
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Curious Forager"), "GCC");
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 0)));
            for (var i = 0; i < 2; i++) game.Put(0, Named("Dead " + i, 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Real("Curious Forager"), "GCC");
            Finish(game);
            Assert.That((game.Player(0).Graveyard.Count, game.Player(0).Exile.Count), Is.EqualTo((0, 3)), "The fourth card comes back to the hand.");
        }

        [Test]
        public void CommandersInsigniaCountsAlsoWhatIsOnTheStack()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, MockDecks.Card("Boss", "{0}", "Legendary Creature — Human", "Partner", 2, 2), ZoneType.Command, true), game.Put(0, MockDecks.Card("Mate", "{0}", "Legendary Creature — Human", "Partner", 2, 2), ZoneType.Command, true));
            game.Put(0, Real("Commander's Insignia"));
            var bear = game.Put(0, Bear);
            game.Submit(new CastSpell(0, one.InstanceId));
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
            Effects(game).CounterSpell(one.InstanceId);
            Finish(game, "command");
            game.Submit(new CastSpell(0, two.InstanceId));
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
        }

        [Test]
        public void GeneralMarhaultTriggersOnceForAllBlockers()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Real("General Marhault Elsdragon"));
            var (one, two) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)));
            game.Fight(elf, At(1), one, two);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            Assert.That(Stats(elf), Is.EqualTo((10, 10)));
        }

        [Test]
        public void CrownOfSkemfarFollowsTheElves()
        {
            var game = new TestGame().Main();
            var (elf, crown) = (game.Put(0, Creature(1, 1, "", "Elf")), game.Put(0, Real("Crown of Skemfar")));
            Effects(game).Attach(crown.InstanceId, elf.InstanceId);
            var second = game.Put(0, Creature(1, 1, "", "Elf"));
            Assert.That((Stats(elf), elf.HasKeyword(Keyword.Reach)), Is.EqualTo(((3, 3), true)));
            Kill(game, second);
            Assert.That(Stats(elf), Is.EqualTo((2, 2)));
            Kill(game, elf);
            game.GiveMana(0, "GCC");
            game.Use(0, crown, "Return");
            Finish(game);
            Assert.That(crown.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void VrynWingmareTaxesItsOwnPlayerToo()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vryn Wingmare"));
            var (golem, relic) = (game.Put(0, MockDecks.Card("Golem", "{0}", "Artifact Creature — Golem", "", 1, 1), ZoneType.Hand), game.Put(0, MockDecks.Card("Relic", "{0}", "Artifact", ""), ZoneType.Hand));
            game.Submit(new CastSpell(0, golem.InstanceId));
            Finish(game);
            game.AssertRejected(new CastSpell(0, relic.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, relic.InstanceId));
        }

        [Test]
        public void EmilCountsNamesOfLands()
        {
            var game = new TestGame().Main();
            var emil = game.Put(0, Real("Emil, Vastlands Roamer"));
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            game.Put(0, MockDecks.BasicLand('W'));
            game.GiveMana(0, "GCCCC");
            game.Use(0, emil, "Create a 0/0");
            Finish(game);
            var fractal = game.Named(0, "Fractal").Single();
            Assert.That((Stats(fractal), fractal.HasKeyword(Keyword.Trample)), Is.EqualTo(((2, 2), true)));
        }

        [Test]
        public void ThirstForMeaningTakesOneEnchantmentOrTwoCards()
        {
            foreach (var isTwo in new[] { false, true })
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                var enchantment = game.Put(0, MockDecks.Card("Aura", "{1}", "Enchantment", ""), ZoneType.Hand);
                game.Resolve(0, Real("Thirst for Meaning"), "UCC");
                for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
                {
                    var options = game.State.PendingChoice.Options.ToList();
                    var index = options.FindIndex(o => (o.CardId == enchantment.InstanceId || o.Label.Contains("Aura") || o.Label.Contains("enchantment")) == !isTwo);
                    game.Choose(System.Math.Max(0, index));
                }
                Assert.That((game.Player(0).Hand.Count, enchantment.Zone), Is.EqualTo(isTwo ? (2, ZoneType.Hand) : (3, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void ArlinnKordKeepsHerLoyaltyAndActsOnce()
        {
            var game = new TestGame().Main();
            var arlinn = game.Put(0, Two("Arlinn Kord"));
            game.Use(0, arlinn, "Create a 2/2");
            Finish(game);
            Assert.That((arlinn.Name, arlinn.GetCounters(CounterType.Loyalty), CanUse(game, arlinn)), Is.EqualTo(("Arlinn, Embraced by the Moon", 3, false)));
            game.Main(0);
            var wolf = game.Named(0, "Wolf").Single();
            game.Use(0, arlinn, "get +1/+1");
            Finish(game);
            var late = game.Put(0, Bear);
            Assert.That((Stats(wolf), wolf.HasKeyword(Keyword.Trample), Stats(late), late.HasKeyword(Keyword.Trample)), Is.EqualTo(((3, 3), true, (2, 2), false)));
        }

        [Test]
        public void ArlinnsEmblemUsesThePowerOfTheCreature()
        {
            var game = new TestGame().Main();
            var arlinn = game.Put(0, Two("Arlinn Kord"));
            Effects(game).AddCounters(arlinn.InstanceId, CounterType.Loyalty, 9);
            Effects(game).Transform(arlinn.InstanceId);
            game.Use(0, arlinn, "You get an emblem");
            Finish(game);
            var fresh = game.Put(0, Creature(3, 3));
            fresh.SummoningSickness = true;
            Assert.That(fresh.HasKeyword(Keyword.Haste), Is.True);
            game.Use(0, fresh, "damage equal to its power", At(1));
            game.Resolve(0, Instant("Target creature gets +2/+0 until end of turn.", "{0}"), "", On(fresh));
            Effects(game).Destroy(new[] { fresh.InstanceId });
            Finish(game);
            Assert.That(40 - game.Player(1).Life, Is.EqualTo(5));
        }

        [TestCase("RW", 1, true, true)]
        [TestCase("R", 1, true, false)]
        [TestCase("", 1, false, false)]
        public void AureliaGivesWhatFitsTheColors(string colors, int times, bool trample, bool vigilance)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Aurelia, Exemplar of Justice"));
            var bear = game.Put(0, MockDecks.Creature("Bear", string.Concat(colors.Select(c => "{" + c + "}")) + "{1}", "Bear", 2, 2));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Bear");
            game.Resolve(0, Instant("Target creature becomes blue until end of turn.", "{0}"), "", On(bear));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Trample), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo(((2 + 2 * times, 2), trample, vigilance)));
        }

        [Test]
        public void TwoMentorsForOneCreatureGiveOneCounter()
        {
            var game = new TestGame().Main();
            var (one, two, small) = (game.Put(0, Creature(3, 3, "Mentor")), game.Put(0, Creature(3, 3, "Mentor")), game.Put(0, Creature(2, 2)));
            game.Attack((one, At(1)), (two, At(1)), (small, At(1)));
            Finish(game, "2/2");
            Assert.That(Counters(small), Is.EqualTo(1));
        }

        [Test]
        public void MoonstoneEulogistSeesWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            var bat = game.Put(0, Real("Moonstone Eulogist"));
            Kill(game, bat, game.Put(1, Bear), game.Put(2, Bear), game.Put(0, Bear));
            Assert.That(game.Named(0, "Blood").Count, Is.EqualTo(2));
            var second = game.Put(0, Real("Moonstone Eulogist"));
            Effects(game).Sacrifice(new[] { game.Named(0, "Blood")[0].InstanceId });
            Finish(game);
            Assert.That((Counters(second), game.Player(0).Life), Is.EqualTo((1, 41)));
        }

        [TestCase(false, 1, 0)]
        [TestCase(true, 0, 2)]
        public void AetherstormRocNeedsTheTargetItChose(bool isGone, int counters, int energy)
        {
            var game = new TestGame().Main();
            var roc = game.Put(0, Real("Aetherstorm Roc"));
            var theirs = game.Put(1, Named("Theirs", 2, 2));
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 2);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Submit(new DeclareAttackers(0, new[] { new AttackDeclaration(roc.InstanceId, At(1)) }));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Theirs"))));
            if (isGone) Effects(game).Sacrifice(new[] { theirs.InstanceId });
            Finish(game, "Pay", "Yes");
            Assert.That((Counters(roc), game.Player(0).GetCounters(CounterType.Energy), theirs.IsTapped), Is.EqualTo((counters, energy, !isGone)));
        }

        [Test]
        public void AetherstormRocCountsWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Aetherstorm Roc"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(2));
        }

        [Test]
        public void ErthaJoCopiesWithoutActivating()
        {
            var game = new TestGame().Main();
            var ertha = game.Resolve(0, Real("Ertha Jo, Frontier Mentor"), "RWCC");
            Finish(game);
            var mercenary = game.Named(0, "Mercenary").Single();
            mercenary.SummoningSickness = false;
            game.Use(0, mercenary, "gets +1/+0", On(ertha));
            Finish(game, "Keep");
            Assert.That(Stats(ertha), Is.EqualTo((4, 4)));
            var cannon = game.Put(0, MockDecks.Card("Cannon", "{1}", "Artifact", "Sacrifice a creature: This artifact deals damage equal to the sacrificed creature's power to any target."));
            var victim = game.Put(0, Named("Victim", 3, 3));
            game.Use(0, cannon, "deals damage equal", At(1));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Victim"))));
            Finish(game, "Keep");
            Assert.That((victim.Zone, 40 - game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 6)));
        }

        [Test]
        public void AriaOfFlameNeedsItsTarget()
        {
            var game = new TestGame().Main();
            var aria = game.Resolve(0, Real("Aria of Flame"), "RCC");
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 50, 50, 50 }));
            var walker = game.Put(1, Planeswalker(4, "+1: You gain 1 life."));
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.Target.CardId == walker.InstanceId)));
            Effects(game).Destroy(new[] { walker.InstanceId });
            Finish(game);
            Assert.That(aria.GetCounters("verse"), Is.EqualTo(0));
        }

        [Test]
        public void AriaOfFlameThatIsGoneUsesItsOldCounters()
        {
            var game = new TestGame().Main();
            var aria = game.Put(0, Real("Aria of Flame"));
            Effects(game).AddCounters(aria.InstanceId, "verse", 3);
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            while (game.State.PendingChoice != null) game.Say("P1");
            Effects(game).Destroy(new[] { aria.InstanceId });
            Finish(game);
            Assert.That(40 - game.Player(1).Life, Is.EqualTo(3));
        }

        [Test]
        public void AphoticWispsReplacesTheOldColors()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, MockDecks.Creature("Bear", "{U}{G}", "Bear", 2, 2));
            game.Resolve(0, Real("Aphotic Wisps"), "B", On(bear));
            Assert.That((string.Join(",", bear.Effective.Colors), bear.HasKeyword(Keyword.Fear)), Is.EqualTo(("B", true)));
        }

        [Test]
        public void PowerWordKillSparesADemonOfAnyKind()
        {
            var game = new TestGame().Main();
            var (rogue, bear) = (game.Put(1, Creature(2, 2, "", "Demon Rogue")), game.Put(1, Bear));
            var spell = game.Put(0, Real("Power Word Kill"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(rogue) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(5, false, true)]
        [TestCase(6, false, false)]
        [TestCase(5, true, false)]
        public void ArguelsBloodFastLooksTwice(int life, bool gains, bool turns)
        {
            var game = new TestGame().Main();
            var fast = game.Put(0, Two("Arguel's Blood Fast"));
            game.AdvanceTo(TurnStep.PrecombatMain, 3);
            Effects(game).ChangeLife(0, life - game.Player(0).Life);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (gains) Effects(game).ChangeLife(0, 1);
            Finish(game, "Transform", "Yes");
            Assert.That(fast.Name, Is.EqualTo(turns ? "Temple of Aclazotz" : "Arguel's Blood Fast"));
            if (!turns) return;
            var big = game.Put(0, Creature(1, 4));
            Effects(game).AddCounters(big.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Use(0, fast, "You gain life");
            while (game.State.PendingChoice != null) game.Choose(0);
            Finish(game);
            Assert.That((big.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, life + 6)));
        }

        [Test]
        public void WerewolfPackLeaderKeepsOlderBonuses()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Real("Werewolf Pack Leader"));
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn.", "{0}"), "", On(wolf));
            game.Resolve(0, Instant("Until end of turn, target creature has base power and toughness 1/1.", "{0}"), "", On(wolf));
            game.GiveMana(0, "GCCC");
            game.Use(0, wolf, "base power and toughness 5/3");
            Finish(game);
            Assert.That((Stats(wolf), wolf.HasKeyword(Keyword.Trample), wolf.Effective.HasType("Werewolf"), wolf.Effective.HasType("Human")), Is.EqualTo(((6, 4), true, true, false)));
        }

        [Test]
        public void TuvasaDrawsBeforeTheSpellResolves()
        {
            var game = new TestGame().Main();
            var tuvasa = game.Put(0, Real("Tuvasa the Sunlit"));
            var hand = game.Player(0).Hand.Count;
            var spell = game.Cast(0, MockDecks.Card("Rune", "{0}", "Enchantment", ""), "");
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, spell.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
            game.Resolve(0, MockDecks.Card("Rune", "{0}", "Enchantment", ""), "");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, Stats(tuvasa)), Is.EqualTo((1, (2, 2))));
            Effects(game).DealDamage(tuvasa.InstanceId, On(tuvasa), 1);
            Kill(game, game.Named(0, "Rune").Single());
            Assert.That(tuvasa.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SolitarySanctuarySeesOnlyWhatYouTap()
        {
            var game = new TestGame().Main();
            var (mine, tapped, fresh) = (game.Put(0, Named("Mine", 1, 1)), game.Put(1, Named("Tapped", 2, 2)), game.Put(1, Named("Fresh", 2, 2)));
            tapped.IsTapped = true;
            game.Resolve(0, Real("Solitary Sanctuary"), "WCC");
            Finish(game, "Tapped");
            Assert.That((tapped.GetCounters("stun"), Counters(mine)), Is.EqualTo((1, 0)));
            game.Resolve(0, Instant("Tap target creature.", "{0}"), "", On(fresh));
            Finish(game);
            Assert.That((fresh.IsTapped, Counters(mine)), Is.EqualTo((true, 1)));
            var wire = game.Put(0, Permanent("Artifact", "At the beginning of each player's upkeep, that player taps an untapped artifact, creature, or land they control for each fade counter on this artifact."));
            Effects(game).AddCounters(wire.InstanceId, "fade", 1);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var other = game.Put(1, Named("Other", 2, 2));
            Finish(game, "Other");
            Assert.That((other.IsTapped, Counters(mine)), Is.EqualTo((true, 1)), "Their own tapping does not count.");
        }

        [Test]
        public void WorstFearsWaitsForATurnThatIsTaken()
        {
            var game = new TestGame().Main();
            var spell = game.Resolve(0, Real("Worst Fears"), "BCCCCCCC", At(1));
            Finish(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            game.Player(1).TurnsToSkip = 1;
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((game.State.ActivePlayerId, game.State.DeciderId, game.Player(1).Life), Is.EqualTo((1, 0, 40)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void JuniperOrderRangerHelpsWhoeverIsLeft(bool isRangerGone)
        {
            var game = new TestGame().Main();
            var ranger = game.Put(0, Real("Juniper Order Ranger"));
            var bear = game.Resolve(0, MockDecks.Creature("Bear", "{0}", "Bear", 2, 2), "");
            Effects(game).Destroy(new[] { isRangerGone ? ranger.InstanceId : bear.InstanceId });
            Finish(game);
            Assert.That((Counters(ranger), Counters(bear)), Is.EqualTo(isRangerGone ? (0, 1) : (1, 0)));
        }

        [Test]
        public void InallaCopiesAWizardThatIsGone()
        {
            var game = new TestGame().Main();
            var inalla = game.Put(0, Real("Inalla, Archmage Ritualist"), ZoneType.Command, true);
            var wizard = game.Resolve(0, MockDecks.Card("Sage", "{0}", "Creature — Wizard", "When this creature enters, you gain 3 life.", 1, 1), "");
            Effects(game).Destroy(new[] { wizard.InstanceId });
            game.GiveMana(0, "CCC");
            Finish(game, "Pay", "Yes");
            var copy = game.Named(0, "Sage").Single(c => c.IsToken);
            Assert.That((copy.HasKeyword(Keyword.Haste), game.Player(0).ManaPool.Total, game.Player(0).Life), Is.EqualTo((true, 2, 46)));
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.Named(0, "Sage").Count, Is.EqualTo(0));
        }

        [Test]
        public void InallaSeesWizardsThatEnterWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Inalla, Archmage Ritualist"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, Creature(1, 1, "", "Wizard"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield.", "{0}"), "");
            Assert.That(game.State.Stack.Count + game.State.PendingTriggers.Count, Is.EqualTo(2));
        }

        [Test]
        public void InallaTapsFreshWizardsAndItself()
        {
            var game = new TestGame().Main();
            var inalla = game.Put(0, Real("Inalla, Archmage Ritualist"));
            var wizards = Enumerable.Range(0, 4).Select(_ => game.Put(0, Creature(1, 1, "", "Wizard"))).ToList();
            foreach (var wizard in wizards.Append(inalla)) wizard.SummoningSickness = true;
            game.Use(0, inalla, "loses 7 life", At(1));
            Finish(game);
            Assert.That((wizards.Append(inalla).All(c => c.IsTapped), game.Player(1).Life), Is.EqualTo((true, 33)));
        }

        [Test]
        public void LaunchTheFleetLetsEachSoldierAttackSomebodyElse()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Resolve(0, Real("Launch the Fleet"), "WC", On(one), On(two));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Submit(new DeclareAttackers(0, new[] { new AttackDeclaration(one.InstanceId, At(1)), new AttackDeclaration(two.InstanceId, At(1)) }));
            Finish(game, "P2");
            var soldiers = game.Named(0, "Soldier");
            Assert.That((soldiers.Count, soldiers.All(s => s.IsTapped), soldiers.All(s => s.AttackTarget == At(2))), Is.EqualTo((2, true, true)));
        }

        [Test]
        public void LaunchTheFleetForFreeStillCostsMoreForMoreTargets()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Put(0, MockDecks.Card("Font", "{1}", "Enchantment", "You may cast spells from your hand without paying their mana costs."));
            var spell = game.Put(0, Real("Launch the Fleet"), ZoneType.Hand);
            var free = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == spell.InstanceId).Select(a => a.Option).ToList();
            Assert.That(free, Is.Not.Empty);
            var action = new CastSpell(0, spell.InstanceId, 0, new[] { On(one), On(two) }, option: free[0]);
            game.AssertRejected(action, "");
            game.GiveMana(0, "C");
            game.Submit(action);
            Finish(game);
            Assert.That((one.Effective.Triggers.Count, two.Effective.Triggers.Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void HowlpackAlphaHelpsAWerewolfWolfOnce()
        {
            var game = new TestGame().Main();
            var mayor = game.Put(0, Two("Mayor of Avabruck"));
            Effects(game).Transform(mayor.InstanceId);
            var (both, wolf) = (game.Put(0, Creature(1, 1, "", "Werewolf Wolf")), game.Put(0, Creature(1, 1, "", "Wolf")));
            Assert.That((mayor.Name, Stats(mayor), Stats(both), Stats(wolf)), Is.EqualTo(("Howlpack Alpha", (3, 3), (2, 2), (2, 2))));
        }

        [Test]
        public void HaviDiesWhenTheHistoricCardsLeave()
        {
            var game = new TestGame().Main();
            var havi = game.Put(0, Real("Havi, the All-Father"));
            var relics = Enumerable.Range(0, 4).Select(i => game.Put(0, Artifact("Relic " + i), ZoneType.Graveyard)).ToList();
            Effects(game).DealDamage(havi.InstanceId, On(havi), 7);
            Finish(game);
            Assert.That(havi.Zone, Is.EqualTo(ZoneType.Battlefield));
            Effects(game).MoveCards(new[] { relics[0].InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(havi.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void HaviSeesEachLegendaryCreatureThatDiesWithIt()
        {
            var game = new TestGame().Main();
            var havi = game.Put(0, Real("Havi, the All-Father"));
            var other = game.Put(0, MockDecks.Card("Other", "{4}", "Legendary Creature — God", "", 2, 2));
            var (hydra, three) = (game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Legendary Creature — Hydra", "", 1, 1), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Three", "{3}", "Legendary Creature — God", "", 1, 1), ZoneType.Graveyard));
            Effects(game).Destroy(new[] { havi.InstanceId, other.InstanceId });
            game.Notice();
            game.Choose(0);
            game.Say("Hydra");
            game.Say("Three");
            Finish(game);
            Assert.That((hydra.Zone, hydra.IsTapped, three.Zone, havi.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void AncientImperiosaurCountsItsConvokers()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, Bear);
            var dinosaur = game.Put(0, Real("Ancient Imperiosaur"), ZoneType.Hand);
            game.GiveMana(0, "GGCC");
            game.Submit(new CastSpell(0, dinosaur.InstanceId));
            Finish(game, "2/2");
            Assert.That((Counters(dinosaur), game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo((6, 3)));
        }

        [Test]
        public void DyadrineCountsTheManaThatWasSpent()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real("Dyadrine, Synthesis Amalgam"), ZoneType.Hand);
            game.GiveMana(0, "GWCCC");
            game.Submit(new CastSpell(0, card.InstanceId, x: 3));
            game.Resolve(0, Instant("Copy target creature spell you control, except it isn't legendary if the spell is legendary.", "{0}"), "", On(card));
            Finish(game);
            Assert.That(game.State.Battlefield.Where(c => c.Name.StartsWith("Dyadrine")).OrderBy(c => c.IsToken).Select(Counters), Is.EqualTo(new[] { 5, 0 }));
        }

        [Test]
        public void DetentionSphereTakesLandsOfTheSameName()
        {
            var game = new TestGame().Main();
            var vehicle = game.Put(1, MockDecks.Card("Twin", "{2}", "Artifact", ""));
            var land = game.Put(2, MockDecks.Card("Twin", "", "Land", ""));
            var shy = game.Put(0, MockDecks.Card("Twin", "{2}", "Creature — Bear", "Protection from white", 2, 2));
            var sphere = game.Resolve(0, Real("Detention Sphere"), "WUC");
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.Target.CardId == vehicle.InstanceId)));
            Finish(game, "Yes", "Exile");
            Assert.That(new[] { vehicle, land, shy }.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            Kill(game, sphere);
            Assert.That(new[] { vehicle, land, shy }.Select(c => (c.Zone, c.ControllerId)), Is.EqualTo(new[] { (ZoneType.Battlefield, 1), (ZoneType.Battlefield, 2), (ZoneType.Battlefield, 0) }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DetentionSphereDoesNothingOrKeepsThemForever(bool isTargetGone)
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, MockDecks.Card("Twin", "{2}", "Artifact", "")), game.Put(1, MockDecks.Card("Twin", "{2}", "Artifact", "")));
            var sphere = game.Resolve(0, Real("Detention Sphere"), "WUC");
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.Target.CardId == one.InstanceId)));
            if (isTargetGone) Effects(game).Sacrifice(new[] { one.InstanceId });
            else Effects(game).Destroy(new[] { sphere.InstanceId });
            Finish(game, "Yes", "Exile");
            Assert.That((one.Zone, two.Zone), Is.EqualTo(isTargetGone ? (ZoneType.Graveyard, ZoneType.Battlefield) : (ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void EmergeUnscathedReboundsOnlyWhenItResolves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var countered = game.Cast(0, Real("Emerge Unscathed"), "W", On(bear));
            Effects(game).CounterSpell(countered.InstanceId);
            var spell = game.Resolve(0, Real("Emerge Unscathed"), "W", On(bear));
            Finish(game, "red");
            Assert.That((countered.Zone, spell.Zone, bear.IsProtectedFrom(game.Put(1, MockDecks.Creature("Red", "{R}", "Bear", 1, 1)))), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard), "It was cast again without mana and has no rebound this time.");
        }

        [Test]
        public void ShieldingPlaxOnACreatureOfAnOpponent()
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, Bear);
            var plax = game.Put(0, Real("Shielding Plax"));
            Effects(game).Attach(plax.InstanceId, theirs.InstanceId);
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, game.Put(1, Instant("Target creature gets +1/+1 until end of turn.", "{0}"), ZoneType.Hand).InstanceId, 0, new[] { On(theirs) }), "");
            HandOver(game, 0);
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn.", "{0}"), "", On(theirs));
            Assert.That(Stats(theirs), Is.EqualTo((3, 3)));
        }

        [TestCase(false, 6)]
        [TestCase(true, 0)]
        public void RidersOfTheMarkCountTheirToughness(bool isAway, int soldiers)
        {
            var game = new TestGame().Main();
            var riders = game.Put(0, Real("Riders of the Mark"));
            Effects(game).AddCounters(riders.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Attack((riders, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (isAway) Effects(game).MoveCards(new[] { riders.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((riders.Zone, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Hand, soldiers)));
        }

        [Test]
        public void ThragtuskLeavesABeastWhereverItGoes()
        {
            var game = new TestGame().Main();
            var tusk = game.Put(0, Real("Thragtusk"));
            Effects(game).MoveCards(new[] { tusk.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(game.Named(0, "Beast").Count, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SlickSequenceLooksWhenItResolves(bool isAnother)
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Slick Sequence"), "UR", At(1));
            if (isAnother)
            {
                var other = game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
                Effects(game).CounterSpell(other.InstanceId);
            }
            Finish(game);
            Assert.That((40 - game.Player(1).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((2, isAnother ? 1 : 0)));
        }

        [Test]
        public void ElrondCountsManaAbilities()
        {
            var game = new TestGame().Main();
            var elrond = game.Put(0, Real("Elrond, Moon-Reader"));
            var dork = game.Put(0, Creature(1, 1, "{T}: Add {G}."));
            var hand = game.Player(0).Hand.Count;
            game.Submit(new TapForMana(0, dork.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            game.Resolve(0, Instant("Create a 1/1 white Soldier creature token.", "{0}"), "");
            var token = game.Named(0, "Soldier").Single();
            game.GiveMana(0, "UUCCCCC");
            game.Use(0, elrond, "Exile up to two", On(token), On(dork));
            Finish(game);
            Assert.That((token.Zone == ZoneType.Battlefield, dork.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((false, ZoneType.Exile, 1)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((game.Named(0, "Soldier").Count, dork.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
        }

        [Test]
        public void VolcanicFalloutCanBeTargetedByCounterspells()
        {
            var game = new TestGame().Main();
            game.Put(1, Bear);
            var fallout = game.Cast(0, Real("Volcanic Fallout"), "RRC");
            game.Pass();
            game.Resolve(1, Instant("Counter target noncreature spell. Its controller loses 2 life.", "{0}"), "", On(fallout));
            Finish(game);
            Assert.That((game.State.Players.Select(p => p.Life).ToArray(), game.State.Battlefield.Count(c => c.IsCreature)).ToString(), Does.EndWith(", 0)"));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 36, 38, 38, 38 }));
        }

        [Test]
        public void UneshLetsYouChooseThePile()
        {
            var game = new TestGame().Main();
            var cards = Enumerable.Range(0, 4).Select(i => game.PutOnTop(0, Artifact("Top " + i))).ToList();
            var sphinx = game.Put(0, Real("Unesh, Criosphinx Sovereign"), ZoneType.Hand);
            game.GiveMana(0, "UUCC");
            game.AssertRejected(new CastSpell(0, sphinx.InstanceId), "");
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, sphinx.InstanceId));
            var askers = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                askers.Add(game.State.PendingChoice.PlayerId);
                game.Choose(0);
            }
            Assert.That((askers.Last(), askers.Any(a => a != 0)), Is.EqualTo((0, true)));
            Assert.That((cards.All(c => c.Zone == ZoneType.Hand || c.Zone == ZoneType.Graveyard)), Is.True);
        }

        [Test]
        public void ZimonesHypothesisMayMakeACreatureOdd()
        {
            var game = new TestGame().Main();
            var (mine, odd, even, zero) = (game.Put(0, Named("Mine", 2, 2)), game.Put(1, Creature(3, 3)), game.Put(1, Creature(4, 4)), game.Put(2, Creature(0, 1)));
            game.Resolve(0, Real("Zimone's Hypothesis"), "UUCCC");
            Finish(game, "Mine", "Yes", "Even");
            Assert.That(new[] { mine, odd, even, zero }.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Hand, ZoneType.Hand }));
        }

        [Test]
        public void BurglarsPlotExchangesOnlyBetweenPlayers()
        {
            var game = new TestGame().Main();
            var (mine, second, theirs, relic) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Creature(5, 5)), game.Put(1, Artifact("Relic")));
            var bilbo = game.Put(0, Two("Bilbo, Luckwearer"), ZoneType.Hand);
            game.GiveMana(0, "UCCCC");
            game.AssertRejected(new CastSpell(0, bilbo.InstanceId, 1, new[] { On(mine), On(relic) }), "");
            game.Submit(new CastSpell(0, bilbo.InstanceId, 1, new[] { On(mine), On(theirs) }));
            Finish(game);
            Assert.That((mine.ControllerId, theirs.ControllerId, bilbo.Zone), Is.EqualTo((1, 0, ZoneType.Exile)));
            game.GiveMana(0, "UC");
            game.Submit(new CastSpell(0, bilbo.InstanceId));
            Finish(game);
            Assert.That(bilbo.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void BiorhythmMayKill()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, Bear);
            game.Put(1, Bear);
            game.Put(2, Bear);
            game.Resolve(0, Real("Biorhythm"), "GGCCCCCC");
            Assert.That((game.State.Players.Select(p => p.Life).Take(3), game.Player(3).HasLost).Item2, Is.True);
            Assert.That(game.State.Players.Take(3).Select(p => p.Life), Is.EqualTo(new[] { 3, 1, 1 }));
        }

        [Test]
        public void IrreverentGremlinLooksAsTheCreatureEnters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Irreverent Gremlin"));
            game.Resolve(0, MockDecks.Card("Grown", "{0}", "Creature — Bear", "This creature enters with a +1/+1 counter on it.", 2, 2), "");
            Assert.That(game.State.Stack.Count + game.State.PendingTriggers.Count, Is.EqualTo(0));
            var small = game.Resolve(0, MockDecks.Creature("Small", "{0}", "Bear", 2, 2), "");
            Effects(game).AddCounters(small.InstanceId, CounterType.PlusOnePlusOne, 2);
            var hand = game.Player(0).Hand.Count;
            var graveyard = game.Player(0).Graveyard.Count;
            Finish(game, "Yes", "Discard");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count - graveyard), Is.EqualTo((0, 1)));
            game.Resolve(0, MockDecks.Creature("Small", "{0}", "Bear", 2, 2), "");
            Finish(game, "Yes", "Discard");
            Assert.That(game.Player(0).Graveyard.Count - graveyard, Is.EqualTo(1), "Only once each turn.");
        }

        [Test]
        public void PullFromEternityEndsSuspend()
        {
            var game = new TestGame().Main();
            var suspended = game.Put(0, MockDecks.Card("Slow", "{9}", "Creature — Bear", "Suspend 3—{G}", 5, 5), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Use(0, suspended, "Suspend");
            Finish(game);
            Assert.That((suspended.Zone, suspended.GetCounters("time")), Is.EqualTo((ZoneType.Exile, 3)));
            game.Resolve(0, Real("Pull from Eternity"), "W", On(suspended));
            Finish(game);
            Assert.That((suspended.Zone, suspended.GetCounters("time"), game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 0, 0)));
            var hidden = game.Put(1, Bear, ZoneType.Hand);
            Effects(game).ExileFaceDown(new[] { hidden.InstanceId });
            var spell = game.Put(0, Real("Pull from Eternity"), ZoneType.Hand);
            game.GiveMana(0, "W");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(hidden) }), "");
        }

        [Test]
        public void InvasionOfKaldheimLastsUntilTheNextTurnEnds()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var land = game.Put(0, Forest, ZoneType.Hand);
            var spell = game.Put(0, Artifact("Kept", 0), ZoneType.Hand);
            var battle = game.Resolve(0, Two("Invasion of Kaldheim"), "RCCC");
            Finish(game);
            Assert.That((land.Zone, spell.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 2)));
            Effects(game).MoveCards(new[] { battle.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            game.Main(0);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That((land.Zone, spell.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void PyreOfTheWorldTreeSeesEveryDiscardedLand()
        {
            var game = new TestGame().Main();
            var battle = game.Put(0, Two("Invasion of Kaldheim"));
            Effects(game).Transform(battle.InstanceId);
            Assert.That(battle.Name, Is.EqualTo("Pyre of the World Tree"));
            EmptyHand(game, 0);
            var lands = new[] { game.Put(0, Forest, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand) };
            game.Use(0, battle, "2 damage", At(1));
            while (game.State.PendingChoice != null) game.Choose(0);
            Finish(game);
            Assert.That((40 - game.Player(1).Life, game.Player(0).Exile.Count), Is.EqualTo((2, 1)));
            Effects(game).Discard(0, new[] { lands.First(l => l.Zone == ZoneType.Hand).InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(2));
        }

        [Test]
        public void SublimeArchangelCountsExaltedOnce()
        {
            var game = new TestGame().Main();
            var angel = game.Put(0, Real("Sublime Archangel"));
            for (var i = 0; i < 3; i++) game.Put(0, Bear);
            game.Attack((angel, At(1)));
            Finish(game);
            Assert.That(Stats(angel), Is.EqualTo((8, 7)));
        }

        [Test]
        public void TerisiaresDevastationCountsItsPowerstones()
        {
            var game = new TestGame().Main();
            var (small, big) = (game.Put(1, Creature(3, 3)), game.Put(1, Creature(4, 4)));
            game.Put(0, Artifact("Relic"));
            var spell = game.Put(0, Real("Terisiare's Devastation"), ZoneType.Hand);
            game.GiveMana(0, "BBCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            Finish(game);
            Assert.That((small.Zone, Stats(big), game.Player(0).Life, game.Named(0, "Powerstone").Count(p => p.IsTapped)), Is.EqualTo((ZoneType.Graveyard, (1, 1), 38, 2)));
        }

        [Test]
        public void ShaoJunTapsFreshArtifacts()
        {
            var game = new TestGame().Main();
            var jun = game.Put(0, Real("Shao Jun"));
            foreach (var one in new[] { 0, 1 }) game.Put(0, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1)).SummoningSickness = true;
            game.Use(0, jun, "1 damage to each opponent");
            Finish(game);
            Assert.That((game.State.Players.Sum(p => p.Life), jun.HasKeyword(Keyword.Flying)), Is.EqualTo((157, true)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((jun.HasKeyword(Keyword.Flying), jun.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((false, false)));
        }

        [Test]
        public void HandOfThePraetorsDoesNotSeeItself()
        {
            var game = new TestGame().Main();
            var hand = game.Cast(0, Real("Hand of the Praetors"), "BCCC");
            Assert.That(game.State.PendingChoice, Is.Null);
            Finish(game);
            var second = game.Cast(0, MockDecks.Card("Sick", "{0}", "Creature — Phyrexian", "Infect", 1, 1), "");
            game.Say("P1");
            Finish(game);
            Assert.That((game.Player(1).PoisonCounters, Stats(second), Stats(hand)), Is.EqualTo((1, (2, 2), (3, 2))));
        }

        [Test]
        public void AngelsTrumpetCountsOnlyWhatItTaps()
        {
            var game = new TestGame().Main();
            var trumpet = game.Put(1, Real("Angel's Trumpet"));
            var (attacker, tapped, wall, lazy) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Creature(0, 4, "Defender")), game.Put(0, Bear));
            tapped.IsTapped = true;
            game.Attack((attacker, At(2)));
            Assert.That(attacker.IsTapped, Is.False);
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((attacker.IsTapped, wall.IsTapped, lazy.IsTapped, game.Player(0).Life), Is.EqualTo((false, true, true, 38)));
        }

        [Test]
        public void SteelswarmOperatorPaysForAbilitiesOfArtifactCards()
        {
            var game = new TestGame().Main();
            var robot = game.Put(0, Real("Steelswarm Operator"));
            var (card, other) = (game.Put(0, MockDecks.Card("Gear", "{9}", "Artifact", "Cycling {U}{U}"), ZoneType.Hand), game.Put(0, MockDecks.Card("Wave", "{9}", "Creature — Bear", "Cycling {U}{U}", 1, 1), ZoneType.Hand));
            Assert.That((CanUse(game, card), CanUse(game, other)), Is.EqualTo((false, false)));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == robot.InstanceId).Last());
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That((CanUse(game, card), CanUse(game, other)), Is.EqualTo((true, false)));
        }

        [Test]
        public void MalboroDiscardsForAllAtOnce()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 1, 2, 3 }) EmptyHand(game, player);
            foreach (var player in new[] { 1, 3 }) game.Put(player, Bear, ZoneType.Hand);
            game.Resolve(0, Real("Malboro"), "BBCCCC");
            Finish(game);
            Assert.That(game.State.Players.Skip(1).Select(p => (p.Life, p.Hand.Count, p.Graveyard.Count, p.Exile.Count)), Is.EqualTo(new[] { (38, 0, 1, 3), (38, 0, 0, 3), (38, 0, 1, 3) }));
        }

        [Test]
        public void AgentsToolkitMovesAnyCounter()
        {
            var game = new TestGame().Main();
            var toolkit = game.Resolve(0, Real("Agent's Toolkit"), "GUC");
            Assert.That(toolkit.Counters.Sum(c => c.Value), Is.EqualTo(4));
            Effects(game).AddCounters(toolkit.InstanceId, "charge", 1);
            var bear = game.Resolve(0, MockDecks.Creature("Bear", "{0}", "Bear", 2, 2), "");
            Finish(game, "charge", "Yes", "Move");
            Assert.That((toolkit.GetCounters("charge"), bear.GetCounters("charge")), Is.EqualTo((0, 1)));
            game.GiveMana(0, "CC");
            game.Use(0, toolkit, "Draw a card");
            Finish(game);
            Assert.That(toolkit.Zone, Is.EqualTo(ZoneType.Graveyard), "The shield counter does not keep it from being sacrificed.");
        }

        [TestCase(2, 0)]
        [TestCase(3, 1)]
        public void ChakraMeditationDoesNotCountTheLessonThatIsCast(int lessons, int more)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Chakra Meditation"));
            for (var i = 0; i < lessons; i++) game.Put(0, MockDecks.Card("Lesson", "{0}", "Sorcery — Lesson", ""), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, MockDecks.Card("Lesson", "{0}", "Sorcery — Lesson", "You gain 1 life."), "");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(more));
        }

        [Test]
        public void ZedruuNeedsBothTargets()
        {
            var game = new TestGame().Main();
            var zedruu = game.Put(0, Real("Zedruu the Greathearted"));
            var (relic, second) = (game.Put(0, Artifact("Relic")), game.Put(0, Artifact("Second")));
            game.GiveMana(0, "URWURW");
            game.Use(0, zedruu, "gains control", At(1), On(relic));
            Finish(game);
            game.Use(0, zedruu, "gains control", At(2), On(second));
            Effects(game).LoseGame(2, "gone");
            game.Notice();
            Finish(game);
            Assert.That((relic.ControllerId, second.ControllerId), Is.EqualTo((1, 0)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var (life, hand) = (game.Player(0).Life, game.Player(0).Hand.Count);
            Finish(game);
            Assert.That((game.Player(0).Life - life, game.Player(0).Hand.Count - hand), Is.EqualTo((1, 1)));
        }

        [Test]
        public void AuroraAwakenerCountsColorsOnce()
        {
            var game = new TestGame().Main();
            var aura = game.PutOnTop(0, MockDecks.Card("Aura", "{1}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1."));
            var bear = game.PutOnTop(0, MockDecks.Creature("Bear", "{W}{U}", "Bear", 2, 2));
            var spell = game.PutOnTop(0, Instant("You gain 1 life.", "{1}"));
            game.Put(0, MockDecks.Creature("Red", "{R}", "Bear", 2, 2));
            var giant = game.Resolve(0, Real("Aurora Awakener"), "GCCCCCC");
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                if (game.State.PendingChoice.Prompt.Contains("Aura")) Assert.That(game.State.PendingChoice.Options.Any(o => o.CardId == bear.InstanceId || o.Target.CardId == bear.InstanceId), Is.False, game.State.PendingChoice.Prompt);
                game.Choose(0);
            }
            Assert.That((bear.Zone, aura.Zone, aura.AttachedToId != bear.InstanceId, spell.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, true, ZoneType.Library)));
        }

        [Test]
        public void EnchantedEveningMakesEverythingAnEnchantment()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Enchanted Evening"));
            var (land, bear) = (game.Put(1, Forest), game.Put(1, Bear));
            game.Resolve(0, Instant("Destroy target enchantment.", "{0}"), "", On(land));
            Assert.That((land.Zone, bear.Effective.HasType("Enchantment"), bear.IsCreature, Stats(bear)), Is.EqualTo((ZoneType.Graveyard, true, true, (2, 2))));
        }

        [Test]
        public void AeridKonstrariCountsTheNewToken()
        {
            var game = new TestGame().Main();
            var aerid = game.Put(0, Real("Aerid Konstrari"));
            game.GiveMana(0, "CCCCCC");
            game.Use(0, aerid, "Create a Heartwood");
            Finish(game);
            var token = game.Named(0, "Heartwood").Single();
            Assert.That((Stats(aerid), token.Effective.HasType("Artifact"), token.Effective.Colors.Count, token.Effective.ManaOptions.Count > 0), Is.EqualTo(((6, 4), true, 2, true)));
            Kill(game, aerid);
            Assert.That(game.Named(0, "Heartwood").Count, Is.EqualTo(2));
        }

        [Test]
        public void MindRakeOverloadedIsForYouToo()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players.ToList()) { EmptyHand(game, player.PlayerId); for (var i = 0; i < 3; i++) game.Put(player.PlayerId, Bear, ZoneType.Hand); }
            var spell = game.Put(0, Real("Mind Rake"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Overload"));
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 1, 1, 1, 1 }));
        }

        [Test]
        public void LifeAndLimbTurnsForestsAndSaprolingsIntoBoth()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Life and Limb"));
            game.Put(0, MockDecks.Card("Fields", "{1}", "Enchantment", "Whenever a land you control enters, you gain 1 life.\nWhenever a creature you control enters, you gain 10 life."));
            var forest = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, forest.InstanceId));
            Finish(game);
            Assert.That((Stats(forest), forest.IsCreature, forest.Effective.HasType("Saproling"), game.Player(0).Life), Is.EqualTo(((1, 1), true, true, 51)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == forest.InstanceId), Is.False, "It has just entered.");
            game.Resolve(0, Instant("Create a 1/1 green Saproling creature token.", "{0}"), "");
            Finish(game);
            var token = game.Named(0, "Saproling").Single();
            Assert.That((game.Player(0).Life, token.Effective.HasType("Forest"), token.Effective.ManaOptions.Count), Is.EqualTo((62, true, 1)));
        }

        [TestCase("Creature — Bear", false)]
        [TestCase("Creature — Faerie", true)]
        public void FreeTheFaeSeesNoInstantInAnAdventurerCard(string typeLine, bool isTaken)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Life and Limb"), ZoneType.Exile);
            var knight = game.PutOnTop(0, typeLine.Contains("Faerie") ? Two("Picklock Prankster") : Two("Bilbo, Luckwearer"));
            var prankster = game.Put(0, Two("Picklock Prankster"), ZoneType.Hand);
            game.GiveMana(0, "UC");
            game.Submit(new CastSpell(0, prankster.InstanceId, 1));
            Finish(game);
            Assert.That(knight.Zone, Is.EqualTo(isTaken ? ZoneType.Hand : ZoneType.Graveyard));
        }

        [Test]
        public void KarrthusKeepsDragonsUntilItsPlayerLeaves()
        {
            var game = new TestGame().Main();
            var (theirs, mine) = (game.Put(1, Creature(4, 4, "", "Dragon")), game.Put(0, Creature(5, 5, "", "Dragon")));
            theirs.IsTapped = mine.IsTapped = true;
            var karrthus = game.Resolve(0, Real("Karrthus, Tyrant of Jund"), "BRGCCCC");
            Finish(game);
            Assert.That((theirs.ControllerId, theirs.IsTapped, mine.IsTapped, theirs.HasKeyword(Keyword.Haste)), Is.EqualTo((0, false, false, true)));
            Kill(game, karrthus);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(theirs.ControllerId, Is.EqualTo(0));
            Effects(game).LoseGame(0, "gone");
            game.Notice();
            Assert.That((theirs.Zone, theirs.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [TestCase("{X}{U}", 2, false)]
        [TestCase("{1}{U}", 2, true)]
        [TestCase("{2}{U}", 2, false)]
        public void DisruptingShoalNeedsTheRightManaValue(string pitched, int spellValue, bool counters)
        {
            var game = new TestGame().Main();
            HandOver(game, 1);
            var spell = game.Cast(1, Instant("You gain 1 life.", "{" + spellValue + "}"), new string('C', spellValue));
            HandOver(game, 0);
            EmptyHand(game, 0);
            var blue = game.Put(0, MockDecks.Card("Blue", pitched, "Instant", ""), ZoneType.Hand);
            var shoal = game.Put(0, Real("Disrupting Shoal"), ZoneType.Hand);
            var options = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == shoal.InstanceId).ToList();
            Assert.That(options.Count, Is.EqualTo(1));
            game.Submit(new CastSpell(0, shoal.InstanceId, 0, new[] { On(spell) }, option: options.Select(o => o.Option).First()));
            while (game.State.PendingChoice != null) game.Choose(0);
            Finish(game);
            Assert.That((blue.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, counters ? 40 : 41)));
        }

        [Test]
        public void DecreeOfJusticeCostsXTwice()
        {
            var game = new TestGame().Main();
            var decree = game.Put(0, Real("Decree of Justice"), ZoneType.Hand);
            game.GiveMana(0, "WWCCCCCCC");
            game.AssertRejected(new CastSpell(0, decree.InstanceId, x: 3), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, decree.InstanceId, x: 3));
            Finish(game);
            Assert.That(game.Named(0, "Angel").Count, Is.EqualTo(3));
            var second = game.Put(0, Real("Decree of Justice"), ZoneType.Hand);
            game.GiveMana(0, "WCCCC");
            game.Use(0, second, "Cycling");
            for (var i = 0; i < 9 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o == "2" || o.Contains("{2}") || o.Contains("X = 2"))));
            }
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(2));
        }

        [TestCase(false, 2)]
        [TestCase(true, 4)]
        public void GroundswellLooksWhenItResolves(bool isLate, int more)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Groundswell"), "G", On(bear));
            if (isLate)
            {
                game.Resolve(0, Instant("Search your library for a basic land card, put it onto the battlefield, then shuffle.", "{0}"), "");
                while (game.State.PendingChoice != null) game.Choose(0);
                Effects(game).Sacrifice(game.Player(0).Battlefield.Where(c => c.Effective.HasType("Land")).Select(c => c.InstanceId).ToList());
            }
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((2 + more, 2 + more)));
        }

        [TestCase(2, 0)]
        [TestCase(3, 2)]
        public void GarrukUnleashedMayBeGoneAlready(int loyalty, int left)
        {
            var game = new TestGame().Main();
            var garruk = game.Put(0, Real("Garruk, Unleashed"));
            Effects(game).AddCounters(garruk.InstanceId, CounterType.Loyalty, loyalty - 4);
            for (var i = 0; i < 4; i++) { game.Put(1, Bear); game.Put(2, Bear); }
            game.Use(0, garruk, "Create a 3/3");
            Finish(game);
            Assert.That((game.Named(0, "Beast").Count, garruk.GetCounters(CounterType.Loyalty), garruk.Zone), Is.EqualTo((1, left, left > 0 ? ZoneType.Battlefield : ZoneType.Graveyard)));
        }

        [Test]
        public void MilaSeesOneAttackOnPlaneswalkers()
        {
            var game = new TestGame().Main();
            game.Put(0, Two("Mila, Crafty Companion"));
            var walkers = Enumerable.Range(4, 3).Select(n => game.Put(0, Planeswalker(n, "+1: You gain 1 life."))).ToList();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(1, Bear)).ToList();
            game.Attack((bears[0], On(walkers[0])), (bears[1], On(walkers[1])), (bears[2], At(0)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            Assert.That(walkers.Select(w => w.GetCounters(CounterType.Loyalty)), Is.EqualTo(new[] { 5, 6, 7 }));
            var hand = game.Player(0).Hand.Count;
            HandOver(game, 1);
            game.Cast(1, Instant("Tap target permanent.", "{0}"), "", On(walkers[2]));
            Finish(game, "Yes", "Draw");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PartTheWaterveilNeedsItsLandWhenAwakened(bool isLandGone)
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            var spell = game.Put(0, Real("Part the Waterveil"), ZoneType.Hand);
            game.GiveMana(0, "UUUCCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, spell.PlayableFaces.Last(), new[] { On(land) }));
            if (isLandGone) Effects(game).Destroy(new[] { land.InstanceId });
            Finish(game);
            Assert.That((spell.Zone, game.State.ExtraTurns.Count), Is.EqualTo((isLandGone ? ZoneType.Graveyard : ZoneType.Exile, isLandGone ? 0 : 1)));
            if (!isLandGone) Assert.That((Stats(land), land.Effective.Colors.Count, land.Effective.ManaOptions.Count, land.Effective.HasType("Forest")), Is.EqualTo(((6, 6), 0, 1, true)));
        }

        [TestCase("Artifact Creature — Golem", "Artifact Creature — Bear", true)]
        [TestCase("Artifact Creature — Golem", "Creature — Golem", false)]
        [TestCase("Basic Land — Forest", "Legendary Land", true)]
        public void DemonicCovenantComparesAllCardTypes(string one, string two, bool isSacrificed)
        {
            var game = new TestGame().Main();
            var covenant = game.Put(0, Real("Demonic Covenant"));
            game.PutOnTop(0, MockDecks.Card("One", "", one, "", 1, 1));
            game.PutOnTop(0, MockDecks.Card("Two", "", two, "", 1, 1));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((game.Named(0, "Demon").Count, covenant.Zone), Is.EqualTo((1, isSacrificed ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [Test]
        public void DemonicCovenantTriggersForEachAttackedPlayer()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Demonic Covenant"));
            var demons = Enumerable.Range(0, 3).Select(_ => game.Put(0, Creature(1, 1, "", "Demon"))).ToList();
            var hand = game.Player(0).Hand.Count;
            game.Attack((demons[0], At(1)), (demons[1], At(1)), (demons[2], At(2)));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((2, 38)));
        }

        [Test]
        public void VenomDrawsForTheSacrificedCreature()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "", 1, 1), ZoneType.Graveyard);
            var eddie = game.Resolve(0, Two("Eddie Brock"), "BCC");
            Finish(game, "Hydra");
            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "BRGCCC");
            game.Use(0, eddie, "Transform");
            Finish(game);
            var food = game.Put(0, MockDecks.Creature("Food", "{3}", "Bear", 1, 1));
            EmptyHand(game, 0);
            var (three, four) = (game.Put(0, Artifact("Three", 3), ZoneType.Hand), game.Put(0, Artifact("Four", 4), ZoneType.Hand));
            game.Attack((eddie, At(1)));
            Finish(game, "Food", "Three", "Yes");
            Assert.That((food.Zone, three.Zone, four.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Hand)));
        }

        [TestCase(3, 1)]
        [TestCase(4, 3)]
        public void PrismariPianistUsesTheChosenX(int x, int tokens)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Prismari Pianist"));
            var spell = game.Put(0, Instant("You gain X life.", "{X}{R}"), ZoneType.Hand);
            game.GiveMana(0, "R" + new string('C', x));
            game.Submit(new CastSpell(0, spell.InstanceId, x: x));
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(tokens));
        }

        [Test]
        public void SmokestackTakesAllThereIs()
        {
            var game = new TestGame().Main();
            var stack = game.Put(0, Real("Smokestack"));
            Effects(game).AddCounters(stack.InstanceId, "soot", 3);
            var (one, two) = (game.Put(1, Bear), game.Put(1, Forest));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game);
            Assert.That((one.Zone, two.Zone, stack.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RabidGnawNeedsItsFirstTarget(bool isFirstGone)
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Creature(1, 5)));
            game.Cast(0, Real("Rabid Gnaw"), "RC", On(mine), On(theirs));
            Effects(game).Sacrifice(new[] { isFirstGone ? mine.InstanceId : theirs.InstanceId });
            Finish(game);
            Assert.That((theirs.DamageMarked, isFirstGone ? 0 : mine.Power), Is.EqualTo((0, isFirstGone ? 0 : 3)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CuriousObsessionIsHappyWithAnyAttacker(bool attacks)
        {
            var game = new TestGame().Main();
            var (bear, other) = (game.Put(0, Bear), game.Put(0, Bear));
            var aura = game.Put(0, Real("Curious Obsession"));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            if (attacks) { game.Fight(other, At(1)); GoTo(game, TurnStep.PostcombatMain, 0); }
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(aura.Zone, Is.EqualTo(attacks ? ZoneType.Battlefield : ZoneType.Graveyard));
        }

        [Test]
        public void TwistedFealtyWithoutASecondTarget()
        {
            var game = new TestGame().Main();
            var (theirs, other) = (game.Put(1, Bear), game.Put(1, Bear));
            game.Cast(0, Real("Twisted Fealty"), "RCC", On(theirs), GameTarget.None);
            Finish(game);
            Assert.That((theirs.ControllerId, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((0, 0)));
            game.Cast(0, Real("Twisted Fealty"), "RCC", On(other), On(theirs));
            Finish(game);
            Assert.That((other.ControllerId, Stats(theirs)), Is.EqualTo((0, (3, 3))));
        }

        [Test]
        public void BallLightningComesToItsEndInAnyTurn()
        {
            var game = new TestGame().Main();
            var ball = game.Put(0, Real("Ball Lightning"));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            HandOver(game, 1);
            game.Resolve(1, Instant("Counter target triggered ability.", "{0}"), "", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game);
            Assert.That(ball.Zone, Is.EqualTo(ZoneType.Battlefield));
            GoTo(game, TurnStep.EndStep, 1);
            Finish(game);
            Assert.That(ball.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LotuslightDancersMayTakeCardsOfSeveralColors()
        {
            var game = new TestGame().Main();
            var cards = new[] { "{B}{G}{U}", "{G}", "{U}", "{R}" }.Select((cost, i) => game.PutOnTop(0, MockDecks.Card("Find " + i, cost, "Artifact", ""))).ToList();
            game.Resolve(0, Real("Lotuslight Dancers"), "BGUCC");
            Finish(game, "Find 0", "Find 1", "Find 2");
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Library }));
        }

        [Test]
        public void AngelOfSanctionsGivesTheCardBackWhenItsPlayerLeaves()
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, Named("Theirs", 2, 2));
            var angel = game.Resolve(0, Real("Angel of Sanctions"), "WWCCC");
            Finish(game, "Theirs", "Yes");
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Exile));
            Effects(game).LoseGame(0, "gone");
            game.Notice();
            Finish(game);
            Assert.That((theirs.Zone, theirs.ControllerId, angel.HasLeftGame), Is.EqualTo((ZoneType.Battlefield, 1, true)));
        }

        [Test]
        public void AngelOfSanctionsExilesAgainAsAToken()
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, Named("Theirs", 2, 2));
            var angel = game.Put(0, Real("Angel of Sanctions"), ZoneType.Graveyard);
            game.GiveMana(0, "WCCCCC");
            game.Use(0, angel, "Embalm");
            Assert.That(angel.Zone, Is.EqualTo(ZoneType.Exile), "The card is exiled as a cost.");
            Finish(game, "Theirs", "Yes");
            var token = game.Named(0, "Angel of Sanctions").Single();
            Assert.That((token.IsToken, token.Effective.HasType("Zombie"), string.Join(",", token.Effective.Colors), token.ManaValue, theirs.Zone), Is.EqualTo((true, true, "W", 0, ZoneType.Exile)));
            Kill(game, token);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase("Sword", true)]
        [TestCase("Banner", false)]
        public void RatonhnhaketonMayReturnEquipmentThatDoesNotFit(string which, bool fits)
        {
            var game = new TestGame().Main();
            var name = RealCards.Names.Single(n => n.StartsWith("Ratonhnhak"));
            var hero = game.Put(0, Real(name));
            var banner = game.Put(0, MockDecks.Card("Banner", "{2}", "Artifact — Equipment", "This Equipment can be attached only to a creature with power 3 or greater.\nEquipped creature gets +1/+1.\nEquip {2}"), ZoneType.Graveyard);
            var sword = game.Put(0, MockDecks.Card("Sword", "{2}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {2}"), ZoneType.Graveyard);
            Assert.That(hero.HasKeyword(Keyword.Hexproof), Is.True);
            game.Fight(hero, At(1));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game, which);
            var token = game.Named(0, "Assassin").Single();
            var chosen = fits ? sword : banner;
            Assert.That((chosen.Zone, chosen.AttachedToId, hero.HasKeyword(Keyword.Hexproof), (fits ? banner : sword).Zone), Is.EqualTo((ZoneType.Battlefield, fits ? (int?)token.InstanceId : null, false, ZoneType.Graveyard)));
            Effects(game).DealDamage(hero.InstanceId, At(1), 1);
            Assert.That(game.State.Stack.Count + game.State.PendingTriggers.Count, Is.EqualTo(0), "Only combat damage counts.");
        }

        [TestCase(2, true)]
        [TestCase(1, false)]
        public void DuergarHedgeMageLooksAtEachKindOfLand(int lands, bool both)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < lands; i++) game.Put(0, MockDecks.Card("Plateau", "", "Land — Mountain Plains", ""));
            var (artifact, enchantment) = (game.Put(1, Artifact("Ring")), game.Put(1, Enchantment("You have no maximum hand size.")));
            game.Resolve(0, Real("Duergar Hedge-Mage"), "RCC");
            Finish(game);
            var gone = both ? ZoneType.Graveyard : ZoneType.Battlefield;
            Assert.That((artifact.Zone, enchantment.Zone), Is.EqualTo((gone, gone)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DuergarHedgeMageStillNeedsItsLandsLater(bool stays)
        {
            var game = new TestGame().Main();
            var lands = new[] { 1, 2 }.Select(_ => game.Put(0, MockDecks.BasicLand('R'))).ToList();
            var artifact = game.Put(1, Artifact("Ring"));
            game.Resolve(0, Real("Duergar Hedge-Mage"), "RCC");
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (!stays) Effects(game).Destroy(new[] { lands[0].InstanceId });
            Finish(game);
            Assert.That(artifact.Zone, Is.EqualTo(stays ? ZoneType.Graveyard : ZoneType.Battlefield));
        }

        [Test]
        public void DuergarHedgeMageDoesNotHaveTo()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.BasicLand('R'));
            var artifact = game.Put(0, Artifact("Ring"));
            game.Resolve(0, Real("Duergar Hedge-Mage"), "RCC");
            Finish(game, "Don't", "No");
            Assert.That(artifact.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase("megamorph cost", 1)]
        [TestCase("mana cost", 0)]
        public void StratusDancerGetsItsCounterOnlyForItsMegamorphCost(string way, int counters)
        {
            var game = new TestGame().Main();
            var dancer = game.PutOnTop(0, Real("Stratus Dancer"));
            game.Resolve(0, Sorcery("Manifest the top card of your library.", "{0}"), "");
            Assert.That((dancer.Zone, dancer.IsFaceDown), Is.EqualTo((ZoneType.Battlefield, true)));
            var spell = game.Cast(0, Instant("Draw a card.", "{0}"), "");
            game.GiveMana(0, "UC");
            game.Use(0, dancer, way);
            Assert.That((dancer.IsFaceDown, Counters(dancer)), Is.EqualTo((false, counters)));
            Finish(game);
            Assert.That((spell.Zone, game.State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == 0)), Is.EqualTo((ZoneType.Graveyard, 1)), "The spell was countered.");
        }

        [Test]
        public void FrogmyrEnforcerIsABigColorlessCardElsewhere()
        {
            var game = new TestGame().Main();
            var enforcer = game.Put(0, Real("Frogmyr Enforcer"), ZoneType.Hand);
            for (var i = 0; i < 3; i++) game.Put(0, Artifact("Ring"));
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, enforcer.InstanceId, faceIndex: enforcer.PlayableFaces.Last()));
            Assert.That((enforcer.ManaValue, string.Join(",", enforcer.Effective.Colors)), Is.EqualTo((4, "R")), "Affinity makes the prototype cheaper too.");
            Finish(game);
            Assert.That((Stats(enforcer), enforcer.ManaValue, string.Join(",", enforcer.Effective.Colors)), Is.EqualTo(((2, 2), 4, "R")));
            Kill(game, enforcer);
            Assert.That((enforcer.Zone, enforcer.ManaValue, enforcer.Effective.Colors.Count(), enforcer.Power), Is.EqualTo((ZoneType.Graveyard, 7, 0, 4)));
            var spell = game.Put(0, Real("Recommission"), ZoneType.Hand);
            game.GiveMana(0, "WC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.False);
        }

        [Test]
        public void FrogmyrEnforcerIsAPrototypeForFreeAndFromAGraveyard()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Omniscience"));
            var enforcer = game.Put(0, Real("Frogmyr Enforcer"), ZoneType.Hand);
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == enforcer.InstanceId).ToList();
            Assert.That(ways.Select(a => a.FaceIndex).Distinct().Count(), Is.EqualTo(2));
            game.Submit(ways.First(a => a.FaceIndex == enforcer.PlayableFaces.Last()));
            Finish(game);
            Assert.That((enforcer.Zone, Stats(enforcer)), Is.EqualTo((ZoneType.Battlefield, (2, 2))));

            game = new TestGame().Main();
            game.Put(0, Enchantment("You may cast red spells from your graveyard."));
            enforcer = game.Put(0, Real("Frogmyr Enforcer"), ZoneType.Graveyard);
            game.GiveMana(0, "RRRRRRRR");
            ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == enforcer.InstanceId).ToList();
            Assert.That(string.Join(",", ways.Select(a => a.FaceIndex).Distinct()), Is.EqualTo(enforcer.PlayableFaces.Last().ToString()), "Only the prototype is red.");
        }

        [TestCase("stays", ZoneType.Graveyard, 1)]
        [TestCase("indestructible", ZoneType.Battlefield, 1)]
        [TestCase("gone", ZoneType.Exile, 0)]
        public void VraskaRelicSeekerMakesATreasureWhenItsTargetIsLegal(string what, ZoneType zone, int treasures)
        {
            var game = new TestGame().Main();
            var vraska = game.Put(0, Real("Vraska, Relic Seeker"));
            var target = game.Put(1, what == "indestructible" ? Creature(2, 2, "Indestructible") : Bear);
            game.Use(0, vraska, "Destroy", On(target));
            if (what == "gone") Effects(game).MoveCards(new[] { target.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((target.Zone, game.Named(0, "Treasure").Count), Is.EqualTo((zone, treasures)));
        }

        [TestCase(40, 39)]
        [TestCase(4, 3)]
        public void VraskaRelicSeekerMakesAPlayerLoseLife(int life, int lost)
        {
            var game = new TestGame().Main();
            var vraska = game.Put(0, Real("Vraska, Relic Seeker"));
            Effects(game).AddCounters(vraska.InstanceId, CounterType.Loyalty, 10);
            game.Put(0, Enchantment("Whenever an opponent loses life, you gain that much life."));
            Effects(game).ChangeLife(1, life - 40);
            Finish(game);
            var mine = game.Player(0).Life;
            game.Use(0, vraska, "becomes 1", At(1));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life - mine), Is.EqualTo((1, lost)));
        }

        [Test]
        public void OverwhelmingSplendorStopsWhatComesLater()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Overwhelming Splendor"), "WWCCCCCC", At(1));
            var hand = game.Player(1).Hand.Count;
            HandOver(game, 1);
            var drawer = game.Resolve(1, MockDecks.Creature("Drawer", "{0}", "Bear", 4, 4, "Flash\nWhen this creature enters, draw a card.\nWhen this creature dies, draw a card."), "");
            HandOver(game, 1);
            var hydra = game.Resolve(1, MockDecks.Creature("Hydra", "{0}", "Hydra", 0, 0, "Flash\nThis creature enters with three +1/+1 counters on it."), "");
            Finish(game);
            Assert.That((game.Player(1).Hand.Count - hand, Stats(drawer), hydra.Zone, Counters(hydra), Stats(hydra)), Is.EqualTo((0, (1, 1), ZoneType.Battlefield, 0, (1, 1))));
        }

        [Test]
        public void OverwhelmingSplendorIsOverwrittenByWhatHappensLater()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, MockDecks.Creature("Bear", "{0}", "Bear", 2, 2, "Vigilance"));
            game.Resolve(0, Instant("Target creature gets +4/+4 until end of turn.", "{0}"), "", On(bear));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Instant("Target creature gains flying until end of turn.", "{0}"), "", On(bear));
            game.Resolve(0, Real("Overwhelming Splendor"), "WWCCCCCC", At(1));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo(((6, 6), false, false)));
            game.Resolve(0, Instant("Target creature gains trample until end of turn.", "{0}"), "", On(bear));
            game.Resolve(0, Instant("Target creature has base power and toughness 5/5 until end of turn.", "{0}"), "", On(bear));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Trample)), Is.EqualTo(((10, 10), true)));
        }

        [Test]
        public void OverwhelmingSplendorAndAPermanentThatBecomesACreature()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Overwhelming Splendor"), "WWCCCCCC", At(1));
            var form = game.Put(1, MockDecks.Card("Riddleform", "{1}{U}", "Enchantment",
                "Whenever you cast a noncreature spell, you may have this enchantment become a 3/3 Sphinx creature with flying in addition to its other types until end of turn.\n{2}{U}: Scry 1."));
            HandOver(game, 1);
            game.Resolve(1, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That((form.IsCreature, Stats(form), form.HasKeyword(Keyword.Flying), form.Effective.Activated.Count), Is.EqualTo((true, (3, 3), true, 0)));
        }

        [Test]
        public void OverwhelmingSplendorAllowsOnlyManaAndLoyaltyAbilities()
        {
            var game = new TestGame().Main(1);
            var relic = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", "{1}, {T}: Draw a card."));
            var ring = game.Put(1, MockDecks.Card("Mana Ring", "{1}", "Artifact", "{1}, {T}: Add {C}{C}{C}."));
            var walker = game.Put(1, Planeswalker(3, "+1: You gain 1 life."));
            var theirs = game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact", "{1}, {T}: Draw a card."));
            var elf = game.Put(1, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1, "{T}: Add {G}."));
            var aura = game.Put(0, Real("Overwhelming Splendor"));
            game.State.Battlefield.Single(c => c == aura).AttachedToPlayerId = 1;
            game.Notice();
            game.GiveMana(1, "CC");
            game.GiveMana(0, "CC");
            Assert.That((CanUse(game, relic), CanUse(game, walker), elf.Effective.Activated.Count), Is.EqualTo((false, true, 0)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Select(a => a.CardId).Distinct(), Is.EqualTo(new[] { ring.InstanceId }));
            game.Pass();
            HandOver(game, 0);
            Assert.That(CanUse(game, theirs), Is.True);
        }

        [Test]
        public void OverwhelmingSplendorThatLeavesTogetherWithACreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, MockDecks.Creature("Drawer", "{0}", "Bear", 2, 2, "When this creature dies, draw a card."));
            var aura = game.Resolve(0, Real("Overwhelming Splendor"), "WWCCCCCC", At(1));
            var hand = game.Player(1).Hand.Count;
            Kill(game, aura, bear);
            Assert.That((aura.Zone, bear.Zone, game.Player(1).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 0)));
        }

        [TestCase(2)]
        [TestCase(0)]
        public void DreamEaterChoosesAfterTheSurveil(int cards)
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Skip(cards).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var (theirs, other) = (game.Put(1, Named("Theirs", 2, 2)), game.Put(2, Named("Other", 2, 2)));
            game.Resolve(0, Real("Dream Eater"), "UUCCCC");
            game.Notice();
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 1)), "The trigger has no target yet.");
            Finish(game, "Put it into your graveyard", "Other");
            Assert.That((game.Player(0).Graveyard.Count, theirs.Zone, other.Zone), Is.EqualTo((cards, ZoneType.Battlefield, ZoneType.Hand)));
        }

        [TestCase("moves")]
        [TestCase("goes")]
        public void ForcedAdaptationKnowsItsCreature(string aura)
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Bear), game.Put(0, Bear));
            var adaptation = game.Put(0, Real("Forced Adaptation"));
            Effects(game).Attach(adaptation.InstanceId, first.InstanceId);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (aura == "moves") Effects(game).Attach(adaptation.InstanceId, second.InstanceId);
            else Effects(game).Destroy(new[] { adaptation.InstanceId });
            Finish(game);
            Assert.That((Counters(first), Counters(second)), Is.EqualTo(aura == "moves" ? (0, 1) : (1, 0)));
        }

        [TestCase(2, 3, true)]
        [TestCase(2, 2, false)]
        [TestCase(7, 0, true)]
        public void DiaryOfDreamsGetsCheaper(int pages, int mana, bool canUse)
        {
            var game = new TestGame().Main();
            var diary = game.Put(0, Real("Diary of Dreams"));
            for (var i = 0; i < pages; i++) game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            game.Resolve(0, MockDecks.Creature("Free", "{0}", "Bear", 1, 1), "");
            Finish(game);
            game.GiveMana(0, new string('C', mana));
            Assert.That((diary.GetCounters("page"), CanUse(game, diary)), Is.EqualTo((pages, canUse)));
        }

        [Test]
        public void BroodlordLosesTheCountersOfAnIllegalTarget()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Named("First", 2, 2)), game.Put(0, Named("Second", 2, 2)));
            var hand = game.Player(0).Hand.Count;
            var lord = game.Put(0, Real("Broodlord"), ZoneType.Hand);
            game.GiveMana(0, "GCCCCCCCC");
            game.Submit(new CastSpell(0, lord.InstanceId, x: 5));
            game.PassAround();
            for (var i = 0; i < 12 && game.State.PendingChoice != null; i++)
            {
                var options = game.Options;
                var index = options.FindIndex(o => o.Contains("First"));
                if (index < 0) index = options.FindIndex(o => o.Contains("Second"));
                game.Choose(index < 0 ? 0 : index);
            }
            Assert.That(Counters(lord), Is.EqualTo(5));
            Effects(game).Sacrifice(new[] { first.InstanceId });
            Finish(game);
            Assert.That((Counters(second) > 0, Counters(second) < 5, Counters(lord), game.Player(0).Hand.Count), Is.EqualTo((true, true, 5, hand + 1)));
        }

        [Test]
        public void AyulasInfluenceNeedsALand()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var influence = game.Put(0, Real("Ayula's Influence"));
            game.Put(0, Bear, ZoneType.Hand);
            Assert.That(CanUse(game, influence), Is.False);
            var forest = game.Put(0, Forest, ZoneType.Hand);
            game.Use(0, influence, "Discard");
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((forest.Zone, Stats(token), token.Effective.HasType("Bear"), string.Join(",", token.Effective.Colors)), Is.EqualTo((ZoneType.Graveyard, (2, 2), true, "G")));
        }

        [Test]
        public void CazurGivesEachOfThemACounter()
        {
            var game = new TestGame().Main();
            var cazur = game.Put(0, Real("Cazur, Ruthless Stalker"));
            var (bear, blocked) = (game.Put(0, Bear), game.Put(0, Bear));
            var wall = game.Put(1, Creature(0, 5));
            game.Attack((cazur, At(1)), (bear, At(2)), (blocked, At(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(wall.InstanceId, blocked.InstanceId) }));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((Counters(cazur), Counters(bear), Counters(blocked)), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void TamiyoCollectorOfTalesKeepsWhatOpponentsWant()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Tamiyo, Collector of Tales"));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var (hand, others) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Resolve(1, Sorcery("Each player discards a card, then sacrifices a creature.", "{0}"), "");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, mine.Zone, game.Player(1).Hand.Count, theirs.Zone), Is.EqualTo((hand, ZoneType.Battlefield, others - 1, ZoneType.Graveyard)));
            HandOver(game, 0);
            game.Resolve(0, Instant("Discard a card, then sacrifice a creature.", "{0}"), "");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, mine.Zone), Is.EqualTo((hand - 1, ZoneType.Graveyard)), "Your own spells still can.");
        }

        [Test]
        public void TamiyoCollectorOfTalesDoesNotLetYouPayWithThem()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tamiyo, Collector of Tales"));
            game.Put(1, Real("Painful Quandary"));
            game.Put(0, Bear);
            game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
            Assert.That(game.State.PendingChoice, Is.Null);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(36));
            game.Put(1, Real("Mogis, God of Slaughter"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, game.Player(0).Life), Is.EqualTo((true, 34)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TamiyoCollectorOfTalesAndKillingWave(bool pays)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Tamiyo, Collector of Tales"));
            var bear = game.Put(0, Bear);
            var wave = game.Put(1, Real("Killing Wave"), ZoneType.Hand);
            game.GiveMana(1, "BCCC");
            game.Submit(new CastSpell(1, wave.InstanceId, x: 3));
            Finish(game, pays ? "Pay" : "Sacrifice it");
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, pays ? 37 : 40)));
        }

        [Test]
        public void TamiyoCollectorOfTalesCannotReturnHerself()
        {
            var game = new TestGame().Main();
            var tamiyo = game.Put(0, Real("Tamiyo, Collector of Tales"));
            Effects(game).AddCounters(tamiyo.InstanceId, CounterType.Loyalty, 3 - tamiyo.Loyalty);
            Assert.That(tamiyo.Loyalty, Is.EqualTo(3));
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == tamiyo.InstanceId).ToList();
            Assert.That(actions.Any(a => tamiyo.Effective.Activated[a.AbilityIndex].Text.Contains("Return")), Is.False);
            var card = game.Put(0, Bear, ZoneType.Graveyard);
            game.Use(0, tamiyo, "Return", On(card));
            Finish(game);
            Assert.That((card.Zone, tamiyo.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [TestCase("player", true)]
        [TestCase("planeswalker", false)]
        [TestCase("put", false)]
        [TestCase("nothing", false)]
        public void OKagachiRemembersWhoAttacked(string attacked, bool exiles)
        {
            var game = new TestGame().Main(1);
            var kami = game.Put(0, Real("O-Kagachi, Vengeful Kami"));
            var walker = game.Put(0, Planeswalker(5, "+1: You gain 1 life."));
            var (bear, relic) = (game.Put(1, Named("Bear", 2, 2)), game.Put(1, Artifact("Relic")));
            if (attacked == "player") game.Attack((bear, At(0)));
            else if (attacked == "planeswalker") game.Attack((bear, On(walker)));
            else if (attacked == "put")
            {
                var attacker = game.Put(1, Creature(1, 1, "Whenever this creature attacks, create a 1/1 white Soldier creature token that's tapped and attacking."));
                game.Attack((attacker, At(2)));
                Finish(game, "P0", "Player 0");
                Assert.That(game.State.Combat.Attackers.Count, Is.EqualTo(2));
            }
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Fight(kami, At(1));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game, "Relic");
            Assert.That(relic.Zone, Is.EqualTo(exiles ? ZoneType.Exile : ZoneType.Battlefield));
        }

        [Test]
        public void OKagachiCannotExileABlockerThatDied()
        {
            var game = new TestGame().Main(1);
            var kami = game.Put(0, Real("O-Kagachi, Vengeful Kami"));
            var attacker = game.Put(1, Named("Attacker", 1, 1));
            game.Attack((attacker, At(0)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            var blocker = game.Put(1, MockDecks.Creature("Blocker", "{G}", "Bird", 2, 2, "Flying"));
            game.Fight(kami, At(1), blocker);
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game);
            Assert.That((blocker.Zone, attacker.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void EnterTheUnknownAddsUp()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 5; i++) game.Put(0, Forest, ZoneType.Hand);
            game.Resolve(0, Real("Enter the Unknown"), "G", On(bear));
            game.Resolve(0, Real("Enter the Unknown"), "G", On(bear));
            Finish(game);
            var played = 0;
            for (; played < 5 && game.CountActions<PlayLand>(0) > 0; played++) game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().First());
            Assert.That(played, Is.EqualTo(3));
        }

        [Test]
        public void EnterTheUnknownWithoutItsTargetGivesNoLand()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            game.Cast(0, Real("Enter the Unknown"), "G", On(bear));
            Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().First());
            Assert.That(game.CountActions<PlayLand>(0), Is.EqualTo(0));
        }

        [Test]
        public void EnterTheUnknownInTheTurnOfAnotherPlayer()
        {
            var game = new TestGame().Main(1);
            EmptyHand(game, 0);
            var bear = game.Put(0, Bear);
            game.Put(0, Enchantment("You may cast sorcery spells as though they had flash."));
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            HandOver(game, 0);
            game.Resolve(0, Real("Enter the Unknown"), "G", On(bear));
            Finish(game);
            HandOver(game, 0);
            Assert.That(game.CountActions<PlayLand>(0), Is.EqualTo(0));
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().First());
            Assert.That(game.CountActions<PlayLand>(0), Is.EqualTo(0));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FreezeInPlaceTakesATappedCreature(bool stays)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Effects(game).SetTapped(bear.InstanceId, true);
            game.Cast(0, Real("Freeze in Place"), "UC", On(bear));
            if (!stays) Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            Assert.That((bear.GetCounters("stun"), game.State.History.Count(e => e.Type == TriggerType.Scries)), Is.EqualTo(stays ? (3, 1) : (0, 0)));
        }

        [Test]
        public void JJonahJamesonKeepsSuspicion()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Named("First", 2, 2)), game.Put(0, Named("Second", 2, 2)));
            game.Resolve(0, Real("J. Jonah Jameson"), "RCC");
            Finish(game, "First");
            game.Resolve(0, MockDecks.Creature("Another", "{0}", "Bear", 1, 1, "When this creature enters, suspect up to one target creature."), "");
            Finish(game, "Second");
            Assert.That((first.IsSuspected, second.IsSuspected, first.HasKeyword("Menace")), Is.EqualTo((true, true, true)));
            var humility = game.Put(1, Enchantment("All creatures lose all abilities."));
            Assert.That((first.IsSuspected, first.HasKeyword("Menace")), Is.EqualTo((true, false)));
            Effects(game).Destroy(new[] { humility.InstanceId });
            Assert.That((first.IsSuspected, first.HasKeyword("Menace")), Is.EqualTo((true, true)));
            game.Attack((first, At(1)));
            Finish(game);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void ArmoryPaladinsCardStaysPlayable()
        {
            var game = new TestGame().Main();
            var paladin = game.Put(0, Real("Armory Paladin"));
            var sword = game.PutOnTop(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {2}"));
            game.Resolve(0, MockDecks.Card("Shield", "{0}", "Artifact — Equipment", "Equipped creature gets +0/+1.\nEquip {2}"), "");
            Finish(game);
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Exile));
            var next = game.PutOnTop(0, Named("Next", 2, 2));
            game.GiveMana(0, "C");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == sword.InstanceId));
            Finish(game);
            Assert.That((sword.Zone, next.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)), "The exiled Equipment triggers it again.");
            Effects(game).Destroy(new[] { paladin.InstanceId });
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == next.InstanceId), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == next.InstanceId), Is.EqualTo(false));
        }

        [Test]
        public void AzorsGatewayCountsDifferentManaValues()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var gateway = game.Put(0, Two("Azor's Gateway"));
            var cards = new[] { "{X}", "{1}", "{X}{1}", "{2}", "{3}", "{4}" }.Select((cost, i) => game.Put(0, MockDecks.Card("Card " + (char)('A' + i), cost, "Sorcery", "You gain 1 life."), ZoneType.Hand)).ToList();
            for (var i = 0; i < cards.Count; i++)
            {
                Assert.That((gateway.Name, game.Player(0).Life), Is.EqualTo(("Azor's Gateway", 40)));
                Effects(game).SetTapped(gateway.InstanceId, false);
                game.GiveMana(0, "C");
                game.Use(0, gateway, "Draw a card");
                Finish(game, cards[i].Name);
                Assert.That((cards[i].Zone, cards[i].IsFaceDown), Is.EqualTo((ZoneType.Exile, false)));
            }
            Assert.That((gateway.Name, gateway.IsTapped, game.Player(0).Life), Is.EqualTo(("Sanctum of the Sun", false, 45)));
            var taps = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == gateway.InstanceId).ToList();
            game.Submit(taps.First());
            Finish(game);
            Assert.That((game.Player(0).ManaPool.Total, game.State.Stack.Count), Is.EqualTo((45, 0)));
        }

        [Test]
        public void EdgarKingOfFigaroWinsAllCoinsOfTheFirstFlip()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Edgar, King of Figaro"));
            var chance = game.Put(0, Real("Chance Encounter"));
            var ral = game.Put(0, Real("Ral Zarek"));
            Effects(game).AddCounters(ral.InstanceId, CounterType.Loyalty, 5);
            game.Use(0, ral, "Flip five coins");
            Finish(game);
            Assert.That(chance.GetCounters("luck"), Is.EqualTo(5));
            for (var i = 0; i < 5; i++)
            {
                GoTo(game, TurnStep.EndStep, 0);
                GoTo(game, TurnStep.Upkeep, 0);
                Assert.That(game.State.TurnNumber, Is.EqualTo(i + 2), "Five more turns.");
            }
            GoTo(game, TurnStep.EndStep, 0);
            game.Pass();
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(game.State.TurnNumber, Is.EqualTo(7));
        }

        [Test]
        public void EdgarKingOfFigaroHelpsOnlyOnceATurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Edgar, King of Figaro"));
            var won = 0;
            for (var i = 0; i < 20; i++)
            {
                var life = game.Player(0).Life;
                game.Resolve(0, Sorcery("Flip a coin. If you win the flip, you gain 1 life.", "{0}"), "");
                Finish(game);
                if (game.Player(0).Life > life) won++;
                if (i == 0) Assert.That(won, Is.EqualTo(1));
            }
            Assert.That(won, Is.LessThan(20));
        }

        [Test]
        public void TrudgeGardenSeesEachLifelinker()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Trudge Garden"));
            var (first, second) = (game.Put(0, Creature(3, 3, "Trample, lifelink")), game.Put(0, Creature(2, 2, "Lifelink")));
            var (one, two) = (game.Put(1, Bear), game.Put(1, Creature(0, 1)));
            game.GiveMana(0, "CCCCCCCC");
            game.Attack((first, At(1)), (second, At(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(one.InstanceId, first.InstanceId), new BlockDeclaration(two.InstanceId, first.InstanceId) }));
            game.GiveMana(0, "CCCCCCCC");
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.GiveMana(0, "CCCCCCCC");
            Finish(game, "Pay");
            Assert.That((game.Player(0).Life, game.State.Battlefield.Count(c => c.IsToken && c.Power == 4 && c.HasKeyword("Trample"))), Is.EqualTo((45, 2)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UndergrowthChampionLosesOneCounterForEverythingAtOnce(bool unpreventable)
        {
            var game = new TestGame().Main();
            var champion = game.Put(0, Real("Undergrowth Champion"));
            Effects(game).AddCounters(champion.InstanceId, CounterType.PlusOnePlusOne, 3);
            if (unpreventable) game.Put(0, Real("Leyline of Punishment"));
            var (one, two) = (game.Put(1, Creature(1, 9)), game.Put(1, Creature(1, 9)));
            game.Fight(champion, At(1), one, two);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((Counters(champion), champion.DamageMarked), Is.EqualTo((2, unpreventable ? 2 : 0)));
        }

        [Test]
        public void FrontlineHeroismWithSeveralTargetsThatAreTheSame()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Frontline Heroism"));
            var bear = game.Put(0, Bear);
            game.Cast(0, Instant("Target creature gets +1/+0 until end of turn.\nTarget creature gets +0/+2 until end of turn.", "{0}"), "", On(bear), On(bear));
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(bear), Stats(token), token.HasKeyword("Haste")), Is.EqualTo(((3, 4), (2, 3), true)));
            var other = game.Put(0, Bear);
            game.Cast(0, Instant("Target creature gets +1/+0 until end of turn.\nTarget creature gets +0/+2 until end of turn.", "{0}"), "", On(bear), On(other));
            Finish(game);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void FrontlineHeroismMakesNoCopyThatCannotHaveTheToken()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Frontline Heroism"));
            var bear = game.Put(0, Bear);
            game.Cast(0, Instant("Target Bear gets +2/+2 until end of turn.", "{0}"), "", On(bear));
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(bear), Stats(token)), Is.EqualTo(((4, 4), (1, 1))));
        }

        [TestCase("Zada, Hedron Grinder")]
        [TestCase("Mirrorwing Dragon")]
        public void ACopyForEachCreatureHasOnlyThatCreature(string name)
        {
            var game = new TestGame().Main();
            var (hero, bear, elf) = (game.Put(0, Real(name)), game.Put(0, Bear), game.Put(0, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1)));
            var power = hero.Power;
            game.Put(0, Enchantment("Whenever a creature you control becomes the target of a spell, you gain 1 life."));
            game.Cast(0, Instant("Target creature gets +1/+0 until end of turn.\nTarget creature gets +0/+2 until end of turn.", "{0}"), "", On(hero), On(hero));
            Finish(game);
            Assert.That((hero.Power, Stats(bear), Stats(elf)), Is.EqualTo((power + 1, (3, 4), (2, 3))));
            Assert.That(game.Player(0).Life, Is.EqualTo(43), "Each creature became the target of one spell.");
            game.Cast(0, Instant("Target creature gets +1/+0 until end of turn.\nTarget creature with power 3 or greater gets +0/+2 until end of turn.", "{0}"), "", On(hero), On(hero));
            Finish(game);
            Assert.That((hero.Power, Stats(bear), Stats(elf)), Is.EqualTo((power + 2, (4, 6), (2, 3))), "The Elf could not be the second target.");
        }

        [Test]
        public void ZadaAndTwinningStaff()
        {
            var game = new TestGame().Main();
            var (zada, bear, other) = (game.Put(0, Real("Zada, Hedron Grinder")), game.Put(0, Bear), game.Put(1, Named("Theirs", 2, 2)));
            game.Put(0, Real("Twinning Staff"));
            game.Cast(0, Instant("Target creature gets +1/+1 until end of turn.", "{0}"), "", On(zada));
            Finish(game, "Theirs");
            Assert.That((Stats(zada), Stats(bear), Stats(other)), Is.EqualTo(((4, 4), (3, 3), (3, 3))), "One more copy, which may get a new target.");
        }

        [Test]
        public void NamorIgnoresASpellWithoutAManaCost()
        {
            var game = new TestGame().Main();
            var omniscience = game.Put(0, Real("Omniscience"));
            game.Put(0, Real("Namor the Sub-Mariner"));
            var vision = game.Put(0, Real("Ancestral Vision"), ZoneType.Hand);
            game.Submit(new CastSpell(0, vision.InstanceId, 0, new[] { At(0) }));
            Finish(game);
            Assert.That((vision.Zone, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 0)));
            Effects(game).Destroy(new[] { omniscience.InstanceId });
            game.Resolve(0, Instant("You gain 1 life.", "{U}{U}"), "UU");
            Finish(game);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(2));
        }

        [Test]
        public void EtherealValkyrieWithACardThatHasNoManaCost()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var vision = game.Put(0, Real("Ancestral Vision"), ZoneType.Hand);
            game.Resolve(0, Real("Ethereal Valkyrie"), "WUCCCC");
            Finish(game, "Ancestral Vision");
            Assert.That((vision.Zone, vision.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "UUUUUU");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == vision.InstanceId), Is.False);
        }

        [Test]
        public void FrontlineHeroismCopiesAnAura()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Frontline Heroism"));
            game.Put(0, Real("Doubling Season"));
            var bear = game.Put(0, Bear);
            game.Cast(0, MockDecks.Card("Wings", "{0}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +2/+2."), "", On(bear));
            Finish(game);
            var auras = game.Named(0, "Wings");
            Assert.That((auras.Count, auras.Count(c => c.IsToken), Stats(bear)), Is.EqualTo((2, 1, (4, 4))), "The copy is not a token that is created.");
            Assert.That(game.State.Battlefield.Count(c => c.IsToken && c.IsCreature), Is.EqualTo(2));
        }

        [Test]
        public void ThreatsUndetectedFindsDifferentPowers()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            foreach (var (name, power) in new[] { ("One", 1), ("Another", 1), ("Two", 2), ("Three", 3), ("Four", 4) }) game.PutOnTop(0, Named(name, power, 1));
            game.Resolve(0, Real("Threats Undetected"), "GCC");
            var seen = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                if (game.State.DecisionPlayerId == 0)
                {
                    if (seen.Contains("One")) Assert.That(game.Options.Any(o => o.Contains("Another")), Is.False, "It has the same power.");
                    var name = new[] { "One", "Two", "Three", "Four" }.FirstOrDefault(n => !seen.Contains(n) && game.Options.Any(o => o.Contains(n)));
                    if (name == null) { game.Choose(0); continue; }
                    seen.Add(name);
                    game.Say(name);
                }
                else game.Say(new[] { "Four", "Three" }.First(n => game.Options.Any(o => o.Contains(n))));
            }
            Finish(game);
            Assert.That(string.Join(",", game.Player(0).Hand.Select(c => c.Name).OrderBy(n => n)), Is.EqualTo("One,Two"));
        }

        [Test]
        public void TaintedSigilCountsWhatAllHaveLost()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, -2);
            Effects(game).ChangeLife(1, -4);
            Effects(game).ChangeLife(1, 6);
            Effects(game).DealDamage(game.Put(2, Bear).InstanceId, At(3), 3);
            var sigil = game.Put(0, Real("Tainted Sigil"));
            game.Use(0, sigil, "You gain life");
            Finish(game);
            Assert.That((game.Player(0).Life, sigil.Zone), Is.EqualTo((47, ZoneType.Graveyard)));
        }

        [Test]
        public void DoomWeaverUsesTheLastKnownPower()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var weaver = game.Resolve(0, Real("Doom Weaver"), "BBCCCC");
            Finish(game, "Bear", "Yes");
            Assert.That(bear.FindPartner(), Is.EqualTo(weaver));
            game.Resolve(0, Instant("Target creature gets +3/+0 until end of turn.", "{0}"), "", On(bear));
            var hand = game.Player(0).Hand.Count;
            Kill(game, bear);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(5));
            hand = game.Player(0).Hand.Count;
            Kill(game, weaver);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0), "It is not paired any more.");
        }

        [Test]
        public void WorthyKnightWantsKnightSpells()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Worthy Knight"), "WC");
            Finish(game);
            Assert.That(game.Named(0, "Human").Count, Is.EqualTo(0));
            game.Resolve(0, MockDecks.Card("Knights' Charge", "{0}", "Enchantment", "You have no maximum hand size."), "");
            Finish(game);
            Assert.That(game.Named(0, "Human").Count, Is.EqualTo(0));
            game.Resolve(0, MockDecks.Creature("Rider", "{0}", "Human Knight", 1, 1), "");
            Finish(game);
            Assert.That(game.Named(0, "Human").Count, Is.EqualTo(1));
        }

        [Test]
        public void VannifarCloaksAndHelpsColorlessCreatures()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Vannifar, Evolved Enigma"));
            var card = game.Put(0, MockDecks.Creature("Ox", "{G}", "Ox", 4, 4), ZoneType.Hand);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Cloak");
            Assert.That((card.Zone, card.IsFaceDown, Stats(card), card.Effective.Keywords.Any(k => k.StartsWith("Ward"))), Is.EqualTo((ZoneType.Battlefield, true, (2, 2), true)));
            game.Put(1, Enchantment("All creatures lose all abilities."));
            HandOver(game, 0);
            game.GiveMana(0, "G");
            game.Use(0, card, "mana cost");
            Assert.That((card.Name, Stats(card)), Is.EqualTo(("Ox", (4, 4))));
        }

        [Test]
        public void VannifarCountsColorlessCreatures()
        {
            var game = new TestGame().Main();
            var vannifar = game.Put(0, Real("Vannifar, Evolved Enigma"));
            var (golem, bear, theirs) = (game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3)), game.Put(0, Bear), game.Put(1, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3)));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Put a +1/+1 counter");
            Assert.That((Counters(golem), Counters(bear), Counters(vannifar), Counters(theirs)), Is.EqualTo((1, 0, 0, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void UnstableGlyphbridgeHasToBeCast(bool cast)
        {
            var game = new TestGame().Main();
            var (small, big, mine, theirs) = (game.Put(0, Named("Small", 1, 1)), game.Put(0, Named("Big", 5, 5)), game.Put(0, Named("Mine", 2, 2)), game.Put(1, Named("Theirs", 2, 2)));
            if (cast) game.Resolve(0, Two("Unstable Glyphbridge"), "WWCCC");
            else
            {
                game.Put(0, Two("Unstable Glyphbridge"), ZoneType.Graveyard);
                game.Resolve(0, Sorcery("Return target artifact card from your graveyard to the battlefield.", "{0}"), "", On(game.Player(0).Graveyard.Single()));
            }
            Finish(game, "Mine", "Theirs");
            var gone = cast ? ZoneType.Graveyard : ZoneType.Battlefield;
            Assert.That((small.Zone, big.Zone, mine.Zone, theirs.Zone), Is.EqualTo((gone, gone, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SandswirlWanderglyphStopsAttacksOrSpells(bool leaves)
        {
            var game = new TestGame().Main(1);
            var card = game.Put(0, Two("Unstable Glyphbridge"));
            Effects(game).Transform(card.InstanceId);
            var walker = game.Put(0, Planeswalker(5, "+1: You gain 1 life."));
            var bear = game.Put(1, Bear);
            game.Resolve(1, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            if (leaves) Effects(game).Destroy(new[] { card.InstanceId });
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(ActionRules.GetAttackerError(game.State, 1, new AttackDeclaration(bear.InstanceId, At(0))), Is.Not.Null);
            Assert.That(ActionRules.GetAttackerError(game.State, 1, new AttackDeclaration(bear.InstanceId, On(walker))), Is.Not.Null);
            Assert.That(ActionRules.GetAttackerError(game.State, 1, new AttackDeclaration(bear.InstanceId, At(2))), Is.Null);
        }

        [TestCase("stays", false)]
        [TestCase("leaves", true)]
        [TestCase("other", true)]
        public void SandswirlWanderglyphStopsSpellsAfterAnAttack(string what, bool canCast)
        {
            var game = new TestGame().Main(1);
            var card = game.Put(0, Two("Unstable Glyphbridge"));
            Effects(game).Transform(card.InstanceId);
            var bear = game.Put(1, Bear);
            var spell = game.Put(1, Instant("You gain 1 life.", "{0}"), ZoneType.Hand);
            game.Fight(bear, At(what == "other" ? 2 : 0));
            if (what == "leaves") Effects(game).Destroy(new[] { card.InstanceId });
            HandOver(game, 1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.EqualTo(canCast));
        }

        [TestCase(true, 3, false)]
        [TestCase(true, 4, true)]
        [TestCase(false, 2, true)]
        public void DispellingExhaleRemembersTheDragon(bool beheld, int mana, bool resolves)
        {
            var game = new TestGame().Main(1);
            var dragon = game.Put(0, MockDecks.Creature("Wyrm", "{4}{R}", "Dragon", 4, 4));
            var spell = game.Cast(1, Sorcery("You gain 5 life.", "{0}"), "");
            var exhale = game.Put(0, Real("Dispelling Exhale"), ZoneType.Hand);
            HandOver(game, 0);
            game.GiveMana(0, "UC");
            game.Submit(new CastSpell(0, exhale.InstanceId));
            game.Say(beheld ? "Additional cost (behold 1 Dragon)" : "Normally");
            while (game.State.PendingChoice != null) game.Choose(0);
            Effects(game).Destroy(new[] { dragon.InstanceId });
            game.GiveMana(1, new string('C', mana));
            Finish(game, "Pay");
            Assert.That((game.Player(1).Life == 45, spell.Zone), Is.EqualTo((resolves, ZoneType.Graveyard)));
        }

        [Test]
        public void BattleMammothCountsPermanents()
        {
            var game = new TestGame().Main(1);
            var mammoth = game.Put(0, Real("Battle Mammoth"));
            var bear = game.Put(0, Bear);
            var twice = Instant("Target creature gets +1/+0 until end of turn.\nTarget creature gets +0/+2 until end of turn.", "{0}");
            var hand = game.Player(0).Hand.Count;
            game.Cast(1, twice, "", On(bear), On(bear));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            var spell = game.Cast(1, twice, "", On(bear), On(mammoth));
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
            HandOver(game, 0);
            game.Cast(0, twice, "", On(bear), On(mammoth));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void FromTheCatacombsRemembersItsCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            var catacombs = game.Resolve(0, Real("From the Catacombs"), "BBCCC", On(bear));
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId, bear.GetCounters("corpse"), game.State.InitiativeId), Is.EqualTo((ZoneType.Battlefield, 0, 1, (int?)0)));
            Effects(game).AddCounters(bear.InstanceId, "corpse", -1);
            Kill(game, bear);
            Assert.That((bear.Zone, catacombs.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));

            var other = game.Put(2, Bear, ZoneType.Graveyard);
            for (var i = 0; i < 5; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.GiveMana(0, "BBCCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == catacombs.InstanceId));
            for (var i = 0; i < 12 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Forest"))));
            Finish(game, "Bear");
            Assert.That((other.Zone, catacombs.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)), "It escaped, but it is not exiled.");
        }

        [Test]
        public void FrozenAetherIsNotForPhasing()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Frozen Aether"));
            var phased = game.Put(1, Bear);
            Effects(game).PhaseOut(new[] { phased.InstanceId });
            game.Put(0, Enchantment("Whenever a creature an opponent controls becomes tapped, you gain 1 life."));
            game.Resolve(1, Instant("Create a 1/1 green Saproling creature token.", "{0}"), "");
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            HandOver(game, 1);
            var land = game.Put(1, Forest, ZoneType.Hand);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<PlayLand>().First(a => a.CardId == land.InstanceId));
            Finish(game);
            Assert.That((token.IsTapped, land.IsTapped, game.Player(0).Life), Is.EqualTo((true, true, 40)));
            var mine = game.Put(0, Bear, ZoneType.Graveyard);
            HandOver(game, 0);
            game.Resolve(0, Instant("Return target creature card from your graveyard to the battlefield.", "{0}"), "", On(mine));
            Assert.That(mine.IsTapped, Is.False);
            GoTo(game, TurnStep.Upkeep, 1);
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((phased.Zone, phased.IsTapped), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [TestCase("accepts", 36, 0)]
        [TestCase("declines", 40, 3)]
        [TestCase("hexproof", 40, 0)]
        public void RiskFactorAsksItsTarget(string what, int life, int cards)
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Risk Factor"), "RCC", At(1));
            if (what == "hexproof") game.Put(1, Enchantment("You have hexproof."));
            game.PassAround();
            if (game.State.PendingChoice != null)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                game.Choose(what == "accepts" ? 0 : 1);
            }
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((life, cards)));
        }

        [Test]
        public void SplinterRadicalRatChoosesForEachTrigger()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Splinter, Radical Rat"));
            var (first, second, third) = (game.Put(1, Named("First", 2, 2)), game.Put(1, Named("Second", 2, 2)), game.Put(1, Named("Third", 2, 2)));
            game.Resolve(0, MockDecks.Creature("Ninja", "{0}", "Human Ninja", 1, 1, "When this creature enters, tap target creature an opponent controls."), "");
            game.Notice();
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                var options = game.Options;
                var index = options.FindIndex(o => o.Contains(i == 0 ? "First" : "Second"));
                game.Choose(System.Math.Max(0, index));
            }
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Finish(game);
            Assert.That((first.IsTapped, second.IsTapped, third.IsTapped), Is.EqualTo((true, true, false)));
            game.Resolve(0, MockDecks.Creature("Other", "{0}", "Human", 1, 1, "When this creature enters, you gain 1 life."), "");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void CloakwoodHermitCountsTheCommanderItself()
        {
            var game = new TestGame().Main();
            var hermit = game.Put(0, Real("Cloakwood Hermit"));
            var commander = game.Put(0, MockDecks.Creature("Leader", "{0}", "Elf", 2, 2), isCommander: true);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(0));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).Destroy(new[] { commander.InstanceId });
            game.Notice();
            Finish(game, "command zone", "Command", "Yes");
            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Command));
            game.GiveMana(0, "CC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == commander.InstanceId));
            Finish(game);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            var tokens = game.State.Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(c => c.IsTapped && c.Effective.HasType("Squirrel"))), Is.EqualTo((2, true)));
        }

        [Test]
        public void SandmanCountsLandsEverywhere()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 5; i++) game.Put(0, Forest);
            var elsewhere = new[] { ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile }.Select(z => game.Put(0, Real("Sandman, Shifting Scoundrel"), z)).ToList();
            Assert.That(elsewhere.All(c => Stats(c) == (5, 5)), Is.True);
            var sandman = game.Put(0, Real("Sandman, Shifting Scoundrel"));
            var (small, big) = (game.Put(1, Bear), game.Put(1, Creature(4, 9)));
            game.Attack((sandman, At(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            game.AssertRejected(new DeclareBlockers(1, new[] { new BlockDeclaration(small.InstanceId, sandman.InstanceId) }), "");
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(big.InstanceId, sandman.InstanceId) }));
            HandOver(game, 0);
            game.Resolve(0, Instant("Target creature gets -3/-0 until end of turn.", "{0}"), "", On(big));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, big.DamageMarked), Is.EqualTo((40, 5)));
        }

        [Test]
        public void SigardasVanguardChoosesWithoutTargets()
        {
            var game = new TestGame().Main();
            var (one, another, two, theirs) = (game.Put(0, Creature(1, 1, "Shroud")), game.Put(0, Named("Another", 1, 1)), game.Put(0, Named("Two", 2, 2)), game.Put(1, Named("Theirs", 4, 4)));
            var vanguard = game.Resolve(0, Real("Sigarda's Vanguard"), "WCCCC");
            game.Notice();
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 1)), "Nothing is chosen before it resolves.");
            game.PassAround();
            var chosen = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++)
            {
                var options = game.Options;
                if (chosen.Contains("Another")) Assert.That(options.Any(o => o.Contains(one.Name)), Is.False, "It has the same power.");
                var name = new[] { "Another", "Two", "Theirs" }.FirstOrDefault(n => !chosen.Contains(n) && options.Any(o => o.Contains(n)));
                if (name == null) { game.Choose(options.Count - 1); break; }
                chosen.Add(name);
                game.Say(name);
            }
            Finish(game);
            Assert.That(new[] { one, another, two, theirs, vanguard }.Select(c => c.HasKeyword("Double strike")), Is.EqualTo(new[] { false, true, true, true, false }));
        }

        [Test]
        public void WillbenderHasToChangeTheTarget()
        {
            var game = new TestGame().Main(1);
            var willbender = game.PutOnTop(0, Real("Willbender"));
            HandOver(game, 0);
            game.Resolve(0, Instant("Manifest the top card of your library.", "{0}"), "");
            HandOver(game, 1);
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Named("Theirs", 2, 2)));
            Effects(game).SetTapped(theirs.InstanceId, true);
            game.Cast(1, Instant("Destroy target creature.\nYou gain 1 life.", "{0}"), "", On(mine));
            HandOver(game, 0);
            game.GiveMana(0, "UC");
            game.Use(0, willbender, "morph cost");
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Keep")), Is.False, "It has to change.");
            game.Say("Theirs");
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [TestCase("two")]
        [TestCase("same")]
        [TestCase("one")]
        public void WillbenderNeedsASingleTarget(string targets)
        {
            var game = new TestGame().Main(1);
            var willbender = game.PutOnTop(0, Real("Willbender"));
            HandOver(game, 0);
            game.Resolve(0, Instant("Manifest the top card of your library.", "{0}"), "");
            HandOver(game, 1);
            var (first, second) = (game.Put(0, Bear), game.Put(0, Bear));
            if (targets == "one") game.Cast(1, Instant("Target creature gets +1/+0 until end of turn.", "{0}"), "", On(first));
            else game.Cast(1, Instant("Target creature gets +1/+0 until end of turn.\nTarget creature gets +0/+2 until end of turn.", "{0}"), "", On(first), On(targets == "same" ? first : second));
            Effects(game).Destroy(new[] { second.InstanceId });
            HandOver(game, 0);
            game.GiveMana(0, "UC");
            game.Use(0, willbender, "morph cost");
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(targets == "one" ? 2 : 1));
        }

        [TestCase(3, 1)]
        [TestCase(1, 0)]
        [TestCase(5, 1)]
        public void BertaComparesTheManaThatWasSpent(int mana, int counters)
        {
            var game = new TestGame().Main();
            var berta = game.Put(0, Real("Berta, Wise Extrapolator"));
            var spell = game.Cast(0, Instant("You gain 1 life.", "{" + mana + "}"), new string('C', mana));
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((Counters(berta), game.Player(0).ManaPool.Total), Is.EqualTo((counters, counters)));
        }

        [TestCase("-2/-0", 2, 1)]
        [TestCase("+2/-2", 3, 1)]
        [TestCase("+3/+3", 2, 0)]
        [TestCase("noncreature", 3, 0)]
        public void BertaComparesAgainWhenItResolves(string change, int mana, int counters)
        {
            var game = new TestGame().Main();
            var berta = game.Put(0, Real("Berta, Wise Extrapolator"));
            game.Cast(0, Instant("You gain 1 life.", "{" + mana + "}"), new string('C', mana));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            if (change == "noncreature") Effects(game).Attach(game.Put(1, Real("Imprisoned in the Moon")).InstanceId, berta.InstanceId);
            else game.Resolve(0, Instant($"Target creature gets {change} until end of turn.", "{0}"), "", On(berta));
            Finish(game);
            Assert.That(Counters(berta), Is.EqualTo(counters));
        }

        [Test]
        public void BertasFractalUsesTheStack()
        {
            var game = new TestGame().Main();
            var berta = game.Put(0, Real("Berta, Wise Extrapolator"));
            Effects(game).AddCounters(berta.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "Two counters at once are one event, and the mana comes by the stack.");
            Finish(game);
            game.GiveMana(0, "CC");
            var ability = berta.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Fractal"));
            game.Submit(new ActivateAbility(0, berta.InstanceId, ability, x: 3));
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(token), Counters(token), string.Join(",", token.Effective.Colors.OrderBy(c => c.ToString()))), Is.EqualTo(((3, 3), 3, "G,U")));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PhoenixFleetAirshipCopiesItself(bool stays)
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, Real("Phoenix Fleet Airship"));
            Effects(game).AddCounters(ship.InstanceId, CounterType.PlusOnePlusOne, 1);
            var food = game.Put(0, Bear);
            Effects(game).Sacrifice(new[] { food.InstanceId });
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (!stays) Effects(game).Destroy(new[] { ship.InstanceId });
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, Counters(token), token.Effective.Triggers.Count, token.IsCreature), Is.EqualTo(("Phoenix Fleet Airship", 0, 1, false)));
        }

        [Test]
        public void PhoenixFleetAirshipComesToLifeWithEight()
        {
            var game = new TestGame().Main();
            var ships = Enumerable.Range(0, 7).Select(_ => game.Put(0, Real("Phoenix Fleet Airship"))).ToList();
            Assert.That(ships.Any(s => s.IsCreature), Is.False);
            ships.Add(game.Put(0, Real("Phoenix Fleet Airship")));
            Assert.That(ships.All(s => s.IsCreature && Stats(s) == (4, 4)), Is.True);
        }

        [Test]
        public void TaxCollectorDetains()
        {
            var game = new TestGame().Main();
            var elf = game.Put(1, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1, "{T}: Add {G}.\n{0}: This creature gets +1/+1 until end of turn.\nOther creatures you control get +1/+1.\nWhenever a creature enters, you gain 1 life."));
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Tax Collector"), "WC");
            Finish(game, "Arrest", "Elf");
            HandOver(game, 1);
            Assert.That((CanUse(game, elf), LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Any(), Stats(bear), game.Player(1).Life), Is.EqualTo((false, false, (3, 3), 41)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(ActionRules.GetAttackerError(game.State, 1, new AttackDeclaration(elf.InstanceId, At(2))), Is.Not.Null);
            Effects(game).LoseGame(0, "gone");
            game.Notice();
            Assert.That(CanUse(game, elf), Is.False, "It lasts until the turn of the player who left would have begun.");
            GoTo(game, TurnStep.PrecombatMain, 2);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(CanUse(game, elf), Is.True);
        }

        [Test]
        public void TaxCollectorDoesNotStopAnAttackThatHasBegun()
        {
            var game = new TestGame().Main(1);
            var attacker = game.Put(1, Bear);
            var relic = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", "{0}: This artifact becomes a 3/3 Golem artifact creature until end of turn."));
            game.Fight(attacker, At(2));
            HandOver(game, 0);
            game.Put(0, Enchantment("You may cast creature spells as though they had flash."));
            game.Resolve(0, Real("Tax Collector"), "WC");
            Finish(game, "Arrest", "Bear");
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
            Assert.That(CanUse(game, relic), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TaxCollectorTaxesOnlyOpponents(bool isTax)
        {
            var game = new TestGame().Main();
            game.Put(1, Bear);
            game.Resolve(0, Real("Tax Collector"), "WC");
            Finish(game, isTax ? "Tax" : "Arrest");
            var (mine, other) = (game.Put(0, Instant("You gain 1 life.", "{1}"), ZoneType.Hand), game.Put(1, Instant("You gain 1 life.", "{1}"), ZoneType.Hand));
            game.GiveMana(0, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == mine.InstanceId), Is.True);
            HandOver(game, 1);
            game.GiveMana(1, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == other.InstanceId), Is.EqualTo(!isTax));
            game.GiveMana(1, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == other.InstanceId), Is.True);
        }

        [Test]
        public void BrigoneIsHeroicEvenWhenTheSpellIsCountered()
        {
            var game = new TestGame().Main();
            var brigone = game.Put(0, Real("Brigone, Soldier of Meletis"));
            var spell = game.Cast(0, Instant("Target creature gains flying until end of turn.", "{0}"), "", On(brigone));
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That(Counters(brigone), Is.EqualTo(1));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, brigone, "Draw a card");
            Finish(game);
            Assert.That((Counters(brigone), brigone.IsTapped, game.Player(0).Hand.Count - hand), Is.EqualTo((0, true, 1)));
        }

        [Test]
        public void FullMoonsRiseIsGoneBeforeTheDamage()
        {
            var game = new TestGame().Main();
            var rise = game.Put(0, Real("Full Moon's Rise"));
            var (wolf, bear) = (game.Put(0, MockDecks.Creature("Howler", "{G}", "Werewolf", 3, 3)), game.Put(0, Bear));
            var wall = game.Put(1, Creature(3, 4));
            Assert.That((Stats(wolf), wolf.HasKeyword("Trample")), Is.EqualTo(((4, 3), true)));
            game.Fight(wolf, At(1), wall);
            HandOver(game, 0);
            game.Use(0, rise, "Regenerate");
            Finish(game);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((wolf.Zone, wolf.IsTapped, wall.Zone, wall.DamageMarked, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Battlefield, 3, 40)));
            Kill(game, bear);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WallOfShardsGivesLifeToOpponents(bool pays)
        {
            var game = new TestGame().Main();
            var wall = game.Put(0, Real("Wall of Shards"));
            Effects(game).AddCounters(wall.InstanceId, "age", 2);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            if (!pays) game.Choose(game.Options.Count - 1);
            else
            {
                var count = 0;
                for (var i = 0; i < 12 && game.State.PendingChoice != null; i++)
                {
                    var index = game.Options.FindIndex(o => o.Contains(count < 2 ? "P1" : "P2"));
                    if (index >= 0) count++;
                    game.Choose(System.Math.Max(0, index));
                }
            }
            Finish(game);
            Assert.That((wall.Zone, wall.GetCounters("age"), game.Player(1).Life, game.Player(2).Life, game.Player(3).Life),
                Is.EqualTo(pays ? (ZoneType.Battlefield, 3, 42, 41, 40) : (ZoneType.Graveyard, 0, 40, 40, 40)));
        }

        [Test]
        public void RageReflectionThatLeavesBetweenTheDamageSteps()
        {
            var game = new TestGame().Main();
            var rage = game.Put(0, Real("Rage Reflection"));
            var (bear, first) = (game.Put(0, Bear), game.Put(0, Creature(1, 1, "First strike")));
            game.Attack((bear, At(1)), (first, At(1)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Effects(game).Destroy(new[] { rage.InstanceId });
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [TestCase(0, 3, ZoneType.Library)]
        [TestCase(2, 3, ZoneType.Graveyard)]
        [TestCase(3, 3, ZoneType.Hand)]
        public void EnlightenedConfidantCountsLifeAsItResolves(int gained, int value, ZoneType zone)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Enlightened Confidant"));
            var top = game.PutOnTop(0, Artifact("Top", value));
            if (gained > 0) Effects(game).ChangeLife(0, 1);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(gained > 0 ? 1 : 0));
            if (gained > 1) Effects(game).ChangeLife(0, gained - 1);
            Finish(game, "graveyard");
            Assert.That(top.Zone, Is.EqualTo(zone));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MasterOfTheWildHuntTapsWolvesAsItResolves(bool isLegal)
        {
            var game = new TestGame().Main();
            var master = game.Put(0, Real("Master of the Wild Hunt"));
            CardDefinition Wolf(string name, int power, int toughness) => MockDecks.Creature(name, "{G}", "Wolf", power, toughness);
            var (gray, white, tired) = (game.Put(0, Wolf("Gray", 2, 2)), game.Put(0, Wolf("White", 3, 3)), game.Put(0, Wolf("Tired", 9, 9)));
            Effects(game).SetTapped(tired.InstanceId, true);
            var target = game.Put(1, Creature(4, 9));
            game.Use(0, master, "Tap all untapped Wolf", On(target));
            Assert.That((gray.IsTapped, white.IsTapped), Is.EqualTo((false, false)));
            if (!isLegal) Effects(game).MoveCards(new[] { target.InstanceId }, ZoneType.Hand);
            game.PassAround();
            if (isLegal)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "The controller of the target divides its damage.");
                Assert.That(game.Options.Any(o => o.Contains("Tired")), Is.False);
            }
            for (var i = 0; i < 12 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("White"))));
            Finish(game);
            Assert.That((gray.IsTapped, white.Zone, target.DamageMarked, tired.DamageMarked), Is.EqualTo((isLegal, isLegal ? ZoneType.Graveyard : ZoneType.Battlefield, isLegal ? 5 : 0, 0)));
        }

        [Test]
        public void SlagstoneRefineryCountsEachArtifactThatLeavesWithIt()
        {
            var game = new TestGame().Main();
            var refinery = game.Put(0, Real("Slagstone Refinery"));
            var (one, two, theirs) = (game.Put(0, Artifact("One")), game.Put(0, Artifact("Two")), game.Put(1, Artifact("Theirs")));
            Effects(game).MoveCards(new[] { one.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Named(0, "Powerstone").Count, Is.EqualTo(0));
            Effects(game).MoveCards(new[] { refinery.InstanceId, two.InstanceId, theirs.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((game.Named(0, "Powerstone").Count, game.Named(0, "Powerstone").All(c => c.IsTapped)), Is.EqualTo((2, true)));
        }

        [Test]
        public void DonatelloCopiesAnArtifact()
        {
            var game = new TestGame().Main();
            var donatello = game.Put(0, Real("Donatello, Gadget Master"));
            var relic = game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact", "This artifact enters with two charge counters on it.\nWhen this artifact enters, you gain 3 life."));
            Effects(game).AddCounters(relic.InstanceId, "charge", 5);
            game.Fight(donatello, At(1));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game, "Relic");
            var token = game.Named(0, "Relic").Single(c => c.IsToken);
            Assert.That((token.GetCounters("charge"), game.Player(0).Life), Is.EqualTo((2, 43)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RepulseDrawsOnlyWithItsTarget(bool stays)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Repulse"), "UCC", On(bear));
            if (!stays) Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo(stays ? (ZoneType.Hand, 1) : (ZoneType.Graveyard, 0)));
        }

        [Test]
        public void OathOfJaceDoesNotScryWithoutPlaneswalkers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Oath of Jace"));
            game.Put(0, Enchantment("Whenever you scry, you gain 1 life."));
            GoTo(game, TurnStep.Draw, 1);
            GoTo(game, TurnStep.Draw, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Put(0, Planeswalker(3, "+1: You gain 1 life."));
            game.Put(0, Planeswalker(4, "+1: You gain 1 life."));
            game.Put(1, Planeswalker(5, "+1: You gain 1 life."));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((game.Player(0).Life, game.State.History.Where(e => e.Type == TriggerType.Scries).Sum(e => e.Amount)), Is.EqualTo((41, 2)));
        }

        [Test]
        public void ASecondOathOfJaceStillDraws()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Oath of Jace"));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Oath of Jace"), "UCC");
            Finish(game);
            Assert.That((game.Named(0, "Oath of Jace").Count, game.Player(0).Hand.Count - hand), Is.EqualTo((1, 1)));
        }

        [TestCase("lose", 37, 7, true)]
        [TestCase("sacrifice", 40, 7, false)]
        [TestCase("discard", 40, 6, true)]
        public void TormentOfScarabsLetsItsPlayerChoose(string what, int life, int hand, bool keeps)
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Torment of Scarabs"), "BCCC", At(1));
            var relic = game.Put(1, Artifact("Relic"));
            var land = game.Put(1, Forest);
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(7));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.PassAround();
            var options = game.Options;
            var index = options.FindIndex(o => o.ToLowerInvariant().Contains(what == "lose" ? "lose 3" : what));
            Assert.That(index, Is.GreaterThanOrEqualTo(0), string.Join(" | ", options));
            game.Choose(index);
            Assert.That(game.State.PendingChoice == null || game.Options.All(o => !o.Contains("Forest") || what == "discard"), Is.True);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count, relic.Zone == ZoneType.Battlefield, land.Zone), Is.EqualTo((life, hand, keeps, ZoneType.Battlefield)));
        }

        private static void CastTorment(TestGame game, int x)
        {
            var torment = game.Put(0, Real("Torment of Hailfire"), ZoneType.Hand);
            game.GiveMana(0, "BB" + new string('C', x));
            game.Submit(new CastSpell(0, torment.InstanceId, x: x));
        }

        [Test]
        public void EverybodyDecidesAboutTheTormentBeforeAnythingHappens()
        {
            var game = new TestGame().Main();
            foreach (var id in new[] { 1, 2, 3 }) EmptyHand(game, id);
            var seer = game.Put(1, Creature(1, 1, "Whenever another creature dies, you gain 1 life."));
            var (first, second) = (game.Put(1, Bear), game.Put(2, Bear));
            var secret = game.Put(3, MockDecks.Card("Secret Plan", "{1}", "Sorcery", "Draw a card."), ZoneType.Hand);
            CastTorment(game, 1);
            game.PassAround();
            Assert.That((game.State.DecisionPlayerId, string.Join(" | ", game.Options)), Is.EqualTo((1, "Sacrifice a nonland permanent | Lose 3 life")), "Nobody can choose to discard a card that they do not have.");
            game.Choose(0);
            game.Choose(game.Options.FindIndex(o => o.Contains(first.Name)));
            Assert.That((game.State.DecisionPlayerId, first.Zone), Is.EqualTo((2, ZoneType.Battlefield)), "It is only sacrificed when all have decided.");
            game.Choose(0);
            if (game.Options.Any(o => o.Contains(second.Name))) game.Choose(game.Options.FindIndex(o => o.Contains(second.Name)));
            Assert.That((game.State.DecisionPlayerId, second.Zone, string.Join(" | ", game.Options)), Is.EqualTo((3, ZoneType.Battlefield, "Discard a card | Lose 3 life")));
            game.Choose(0);
            if (game.State.PendingChoice != null && game.Options.Any(o => o.Contains("Secret"))) game.Choose(game.Options.FindIndex(o => o.Contains("Secret")));
            game.Notice();
            Assert.That((first.Zone, second.Zone, secret.Zone, seer.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)));
            Finish(game);
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 40, 42, 40, 40 }), "The seer sees both creatures die.");
        }

        [Test]
        public void NobodyIsToldWhichCardSomebodyWillDiscard()
        {
            var game = new TestGame().Main();
            foreach (var id in new[] { 1, 2, 3 }) EmptyHand(game, id);
            game.Put(1, MockDecks.Card("Secret Plan", "{1}", "Sorcery", "Draw a card."), ZoneType.Hand);
            game.Put(1, MockDecks.Card("Other Plan", "{1}", "Sorcery", "Draw a card."), ZoneType.Hand);
            game.Put(2, Bear);
            CastTorment(game, 1);
            game.PassAround();
            game.Choose(game.Options.FindIndex(o => o.Contains("Discard")));
            game.Choose(game.Options.FindIndex(o => o.Contains("Secret")));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
            Assert.That(game.Engine.Log.Any(l => l.Contains("P1 will discard a card")), Is.True, string.Join("\n", game.Engine.Log));
            Assert.That(game.Engine.Log.Any(l => l.Contains("Secret Plan")), Is.False);
            Finish(game);
            Assert.That(game.Engine.Log.Any(l => l.Contains("P1 discards Secret Plan")), Is.True);
        }

        [Test]
        public void RottenmouthViperTakesNothingTwice()
        {
            var game = new TestGame().Main();
            foreach (var id in new[] { 1, 2, 3 }) EmptyHand(game, id);
            var viper = game.Put(0, Real("Rottenmouth Viper"));
            Effects(game).AddCounters(viper.InstanceId, "blight", 2);
            var (rock, relic) = (game.Put(1, Artifact("Rock")), game.Put(1, Artifact("Relic")));
            var watch = game.Put(2, Enchantment("Whenever a player discards a card, you gain 1 life."));
            var card = game.Put(3, Forest, ZoneType.Hand);
            game.Attack((viper, At(1)));
            game.PassAround();
            Assert.That((game.State.DecisionPlayerId, viper.GetCounters("blight"), string.Join(" | ", game.Options)), Is.EqualTo((1, 3, "Sacrifice a nonland permanent | Lose 4 life")));
            game.Choose(0);
            game.Choose(game.Options.FindIndex(o => o.Contains("Rock")));
            Assert.That((game.State.DecisionPlayerId, rock.Zone), Is.EqualTo((1, ZoneType.Battlefield)), "The same player decides three times before anybody else.");
            game.Choose(0);
            if (game.Options.Any(o => o.Contains("Relic"))) game.Choose(game.Options.FindIndex(o => o.Contains("Relic")));
            Assert.That((game.State.DecisionPlayerId, relic.Zone), Is.EqualTo((2, ZoneType.Battlefield)), "There is nothing left to give, so the third time is no question.");
            game.Choose(game.Options.FindIndex(o => o.Contains("Lose")));
            game.Choose(0);
            if (game.State.DecisionPlayerId == 2 && game.Options.Count == 1) game.Choose(0);
            while (game.State.DecisionPlayerId == 2) game.Choose(game.Options.FindIndex(o => o.Contains("Lose")));
            Assert.That((game.State.DecisionPlayerId, watch.Zone, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((3, ZoneType.Battlefield, 40, 40)));
            Finish(game, "Discard");
            Assert.That((rock.Zone, relic.Zone, watch.Zone, card.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(new[] { 1, 2, 3 }.Select(i => game.Player(i).Life), Is.EqualTo(new[] { 36, 32, 32 }));
        }

        [TestCase(2, 32)]
        [TestCase(0, 40)]
        public void RottenmouthViperRemembersItsCounters(int before, int life)
        {
            var game = new TestGame().Main();
            foreach (var id in new[] { 1, 2, 3 }) EmptyHand(game, id);
            var viper = game.Put(0, Real("Rottenmouth Viper"));
            Effects(game).AddCounters(viper.InstanceId, "blight", before);
            game.Attack((viper, At(1)));
            Effects(game).Destroy(new[] { viper.InstanceId });
            Finish(game);
            Assert.That(new[] { 1, 2, 3 }.Select(i => game.Player(i).Life), Is.All.EqualTo(life), "It gets no counter any more, but the ones that it had still count.");
        }

        [TestCase("before", 0)]
        [TestCase("after", 1)]
        [TestCase("no", 1)]
        public void SubiraChecksThePower(string pumped, int cannotBlock)
        {
            var game = new TestGame().Main();
            var subira = game.Put(0, Real("Subira, Tulzidi Caravanner"));
            var (bear, wall) = (game.Put(0, Bear), game.Put(1, Creature(0, 5)));
            var pump = Instant("Target creature gets +2/+0 until end of turn.", "{0}");
            game.GiveMana(0, "C");
            game.Use(0, subira, "can't be blocked", On(bear));
            if (pumped == "before") game.Resolve(0, pump, "", On(bear));
            Finish(game);
            if (pumped == "after") game.Resolve(0, pump, "", On(bear));
            game.Attack((bear, At(1)));
            GoTo(game, TurnStep.DeclareBlockers, 0);
            Assert.That(ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(wall.InstanceId, bear.InstanceId)) == null ? 0 : 1, Is.EqualTo(cannotBlock));
        }

        [Test]
        public void SubiraDrawsForSmallCreaturesWhenTheyHit()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var subira = game.Put(0, Real("Subira, Tulzidi Caravanner"));
            var (small, big) = (game.Put(0, Bear), game.Put(0, Bear));
            game.GiveMana(0, "RC");
            game.Use(0, subira, "Discard your hand");
            Finish(game);
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn.", "{0}"), "", On(big));
            var late = game.Put(0, Bear);
            game.Attack((small, At(1)), (big, At(1)), (late, At(2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void CaseOfTheShiftingVisageCopiesACreatureSpell()
        {
            var game = new TestGame().Main();
            var visage = game.Put(0, Real("Case of the Shifting Visage"));
            for (var i = 0; i < 15; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.Resolve(0, MockDecks.Creature("Ox", "{0}", "Ox", 2, 2), "");
            Finish(game);
            Assert.That(game.Named(0, "Ox").Count, Is.EqualTo(1));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(visage.IsSolved, Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Put(0, Real("Doubling Season"));
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 0, 0), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 2));
            Finish(game);
            var hydras = game.Named(0, "Hydra");
            Assert.That((hydras.Count, hydras.All(h => Counters(h) == 4)), Is.EqualTo((2, true)), "The copy is not a token that is created, so only the counters are doubled.");
            game.Resolve(0, MockDecks.Card("Legend", "{0}", "Legendary Creature — Ox", "", 2, 2), "");
            Finish(game);
            Assert.That(game.Named(0, "Legend").Count, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CaseOfTheShiftingVisageLooksTwice(bool stays)
        {
            var game = new TestGame().Main();
            var visage = game.Put(0, Real("Case of the Shifting Visage"));
            for (var i = 0; i < 15; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (!stays) Effects(game).MoveCards(new[] { game.Player(0).Graveyard[0].InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(visage.IsSolved, Is.EqualTo(stays));
        }

        [Test]
        public void SiegeVeteranSeesThoseWhoDieWithIt()
        {
            var game = new TestGame().Main();
            CardDefinition Soldier(string name) => MockDecks.Creature(name, "{W}", "Human Soldier", 1, 1);
            var (veteran, one, two, theirs) = (game.Put(0, Real("Siege Veteran")), game.Put(0, Soldier("One")), game.Put(0, Soldier("Two")), game.Put(1, Soldier("Theirs")));
            Kill(game, veteran, one, two, theirs);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken && c.ControllerId == 0), Is.EqualTo(2));
        }

        [Test]
        public void RottingRatsMakesAllDiscardTogether()
        {
            var game = new TestGame().Main(1);
            for (var p = 0; p < 4; p++) EmptyHand(game, p);
            var cards = Enumerable.Range(0, 4).Select(p => new[] { "A", "B" }.Select(n => game.Put(p, Artifact(n + p), ZoneType.Hand)).ToList()).ToList();
            game.Resolve(1, Real("Rotting Rats"), "BC");
            game.Notice();
            game.PassAround();
            var order = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                order.Add(game.State.DecisionPlayerId);
                Assert.That(cards.SelectMany(c => c).All(c => c.Zone == ZoneType.Hand), Is.True, "Nobody sees what the others discard.");
                game.Choose(0);
            }
            Assert.That((string.Join(",", order), cards.Sum(c => c.Count(o => o.Zone == ZoneType.Graveyard))), Is.EqualTo(("1,2,3,0", 4)));
        }

        [Test]
        public void InvasionOfAmonkhetMakesOpponentsDiscardTogether()
        {
            var game = new TestGame().Main();
            for (var p = 0; p < 4; p++) EmptyHand(game, p);
            var cards = Enumerable.Range(1, 3).Select(p => new[] { "A", "B" }.Select(n => game.Put(p, Artifact(n + p), ZoneType.Hand)).ToList()).ToList();
            game.Resolve(0, Two("Invasion of Amonkhet"), "UBC");
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.Notice();
            game.PassAround();
            var order = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                order.Add(game.State.DecisionPlayerId);
                Assert.That((cards.SelectMany(c => c).All(c => c.Zone == ZoneType.Hand), game.Player(0).Hand.Count), Is.EqualTo((true, 0)));
                game.Choose(0);
            }
            Assert.That((string.Join(",", order), cards.Sum(c => c.Count(o => o.Zone == ZoneType.Graveyard)), game.Player(0).Hand.Count), Is.EqualTo(("1,2,3", 3, 1)));
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Graveyard.Count), Is.EqualTo(new[] { 3, 4, 4, 4 }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LazotepConvertKeepsColorsAndTypes(bool copies)
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Old Ox", "{3}{G}", "Artifact Creature — Ox", "Trample", 7, 7), ZoneType.Graveyard);
            var invasion = game.Resolve(0, Two("Invasion of Amonkhet"), "UBC");
            Finish(game);
            Effects(game).DealDamage(game.Put(0, Bear).InstanceId, On(invasion), invasion.Defense);
            game.Notice();
            Finish(game, "Cast Lazotep", copies ? "Old Ox" : "Copy nothing");
            var isOx = invasion.Effective.HasType("Ox");
            Assert.That((invasion.Zone, Stats(invasion), invasion.Effective.HasType("Zombie"), isOx, invasion.Effective.HasType("Artifact"), invasion.HasKeyword("Trample")), Is.EqualTo((ZoneType.Battlefield, (4, 4), true, copies, copies, copies)));
            Assert.That((invasion.Name, string.Join(",", invasion.Effective.Colors.Select(c => c.ToString()).OrderBy(c => c))), Is.EqualTo(copies ? ("Old Ox", "B,G") : ("Lazotep Convert", string.Join(",", invasion.Effective.Colors.Select(c => c.ToString()).OrderBy(c => c)))));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NecropedePutsItsCounterWhereYouLike(bool wants)
        {
            var game = new TestGame().Main();
            var (necropede, bear) = (game.Put(0, Real("Necropede")), game.Put(1, Creature(3, 3)));
            Kill(game, necropede);
            Assert.That(bear.GetCounters("-1/-1"), Is.EqualTo(1));
            var second = game.Put(0, Real("Necropede"));
            Effects(game).Destroy(new[] { second.InstanceId });
            game.Notice();
            Finish(game, wants ? "Put" : "Don't", wants ? "Yes" : "No");
            Assert.That(bear.GetCounters("-1/-1"), Is.EqualTo(wants ? 2 : 1));
        }

        [Test]
        public void NecropedesDamageCanBePrevented()
        {
            var game = new TestGame().Main();
            var necropede = game.Put(0, Real("Necropede"));
            var bear = game.Put(1, Creature(3, 3));
            game.Put(1, Enchantment("Prevent all damage that would be dealt to you and creatures you control."));
            Effects(game).DealDamage(necropede.InstanceId, At(1), 1);
            Effects(game).DealDamage(necropede.InstanceId, On(bear), 1);
            Effects(game).DealDamage(necropede.InstanceId, At(2), 1);
            Assert.That((game.Player(1).PoisonCounters, bear.GetCounters("-1/-1"), game.Player(2).PoisonCounters, game.Player(2).Life), Is.EqualTo((0, 0, 1, 40)));
        }

        [TestCase(true, 3)]
        [TestCase(false, 2)]
        public void LenaCountsAsHerAbilityResolves(bool stays, int soldiers)
        {
            var game = new TestGame().Main();
            game.Put(0, Bear);
            var lena = game.Cast(0, Real("Lena, Selfless Champion"), "WWCCCC");
            game.PassAround();
            game.Put(0, Bear);
            if (!stays) Effects(game).MoveCards(new[] { lena.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(soldiers));
        }

        [Test]
        public void LenaUsesHerLastPower()
        {
            var game = new TestGame().Main();
            var lena = game.Put(0, Real("Lena, Selfless Champion"));
            Effects(game).AddCounters(lena.InstanceId, CounterType.PlusOnePlusOne, 2);
            var (four, five, small) = (game.Put(0, Creature(4, 4)), game.Put(0, Creature(5, 5)), game.Put(0, Bear));
            game.Use(0, lena, "Sacrifice");
            Finish(game);
            var late = game.Put(0, Creature(1, 1));
            game.Resolve(0, Instant("Target creature gets +9/+0 until end of turn.", "{0}"), "", On(small));
            Assert.That(new[] { four, five, small, late }.Select(c => c.HasKeyword(Keyword.Indestructible)), Is.EqualTo(new[] { true, false, true, false }));
        }

        [Test]
        public void NantukoHuskMaySacrificeItself()
        {
            var game = new TestGame().Main();
            var (husk, bear) = (game.Put(0, Real("Nantuko Husk")), game.Put(0, Bear));
            game.Use(0, husk, "Sacrifice a creature");
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Bear"))));
            Finish(game);
            Assert.That((Stats(husk), bear.Zone), Is.EqualTo(((4, 4), ZoneType.Graveyard)));
            game.Use(0, husk, "Sacrifice a creature");
            while (game.State.PendingChoice != null) game.Choose(0);
            Finish(game);
            Assert.That(husk.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SeasonsPastChoosesAsItResolves()
        {
            var game = new TestGame().Main();
            var cards = new[] { ("Zero", 0), ("One", 1), ("Another", 1), ("Three", 3) }.Select(c => game.Put(0, Artifact(c.Item1, c.Item2), ZoneType.Graveyard)).ToList();
            var past = game.Cast(0, Real("Seasons Past"), "GGCCCC");
            Assert.That(game.State.PendingChoice, Is.Null);
            game.PassAround();
            var taken = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++)
            {
                if (taken.Contains("One")) Assert.That(game.Options.Any(o => o.Contains("Another")), Is.False);
                var name = new[] { "One", "Three", "Zero" }.FirstOrDefault(n => !taken.Contains(n) && game.Options.Any(o => o.Contains(n)));
                if (name == null) { game.Choose(game.Options.Count - 1); continue; }
                taken.Add(name);
                game.Say(name);
            }
            Finish(game);
            Assert.That(cards.Select(c => c.Zone == ZoneType.Hand), Is.EqualTo(new[] { true, true, false, true }));
            Assert.That(game.Player(0).Library.Last(), Is.EqualTo(past));
        }

        [Test]
        public void KelsienWatchesEachOfTheirTargets()
        {
            var game = new TestGame().Main();
            var kelsien = game.Put(0, Real("Kelsien, the Plague"));
            var (first, second, third) = (game.Put(1, Creature(2, 3)), game.Put(2, Creature(2, 3)), game.Put(2, Creature(2, 3)));
            foreach (var target in new[] { first, second })
            {
                Effects(game).SetTapped(kelsien.InstanceId, false);
                game.Use(0, kelsien, "deals 1 damage", On(target));
                Finish(game);
            }
            Assert.That(game.Player(0).GetCounters(CounterType.Experience), Is.EqualTo(0));
            Kill(game, first, third);
            Assert.That((game.Player(0).GetCounters(CounterType.Experience), Stats(kelsien)), Is.EqualTo((1, (3, 3))));
            Kill(game, second);
            Assert.That((game.Player(0).GetCounters(CounterType.Experience), Stats(kelsien)), Is.EqualTo((2, (4, 4))));
            var fourth = game.Put(1, Creature(1, 1));
            Effects(game).SetTapped(kelsien.InstanceId, false);
            game.Use(0, kelsien, "deals 1 damage", On(fourth));
            Kill(game, fourth);
            Assert.That(game.Player(0).GetCounters(CounterType.Experience), Is.EqualTo(2), "It died before the ability resolved.");
            Kill(game, kelsien);
            Assert.That(game.Player(0).GetCounters(CounterType.Experience), Is.EqualTo(2));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HeadlinerScarlettsCardIsOnlyForThisTurn(bool stays)
        {
            var game = new TestGame().Main();
            var scarlett = game.Put(0, Real("Headliner Scarlett"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            var top = game.PutOnTop(0, MockDecks.Card("Top", "{0}", "Artifact", ""));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((top.Zone, top.IsHidden, top.IsKnownTo(0), top.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, true, false)));
            if (!stays) Effects(game).Destroy(new[] { scarlett.InstanceId });
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == top.InstanceId), Is.True);
            GoTo(game, TurnStep.Upkeep, 1);
            // The ruling says that nobody can look at it any more, but by rule 406.3 whoever was once allowed to may go on.
            Assert.That((top.Zone, top.IsHidden, top.IsKnownTo(0), top.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, true, false)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == top.InstanceId), Is.False);
        }

        [Test]
        public void HeadlinerScarlettStopsAllCreaturesOfThatPlayer()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Headliner Scarlett"), "RCCC");
            Finish(game, "P1");
            var (late, other) = (game.Put(1, Bear), game.Put(2, Bear));
            var (first, second) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((first, At(1)), (second, At(2)));
            GoTo(game, TurnStep.DeclareBlockers, 0);
            Assert.That(new[] { (1, bear, first), (1, late, first), (2, other, second) }.Select(b => ActionRules.GetBlockerError(game.State, b.Item1, new BlockDeclaration(b.Item2.InstanceId, b.Item3.InstanceId)) == null), Is.EqualTo(new[] { false, false, true }),
                "Creatures that come later cannot block either, because it does not change the creatures themselves (611.2c).");
        }

        [Test]
        public void GideonBlackbladeWithoutAbilitiesIsStillACreature()
        {
            var game = new TestGame().Main();
            var gideon = game.Put(0, Real("Gideon Blackblade"));
            Assert.That((gideon.IsCreature, Stats(gideon), gideon.HasKeyword(Keyword.Indestructible), gideon.Effective.HasType("Planeswalker")), Is.EqualTo((true, (4, 4), true, true)));
            game.Put(1, Enchantment("All creatures lose all abilities."));
            Assert.That((gideon.IsCreature, Stats(gideon), gideon.HasKeyword(Keyword.Indestructible), gideon.Effective.HasType("Soldier"), gideon.Effective.HasType("Planeswalker")), Is.EqualTo((true, (4, 4), false, true, true)));
        }

        [Test]
        public void GideonBlackbladeLosesHisEquipmentButNotHisCounters()
        {
            var game = new TestGame().Main();
            var gideon = game.Put(0, Real("Gideon Blackblade"));
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}"));
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            Effects(game).Attach(sword.InstanceId, gideon.InstanceId);
            Effects(game).Attach(aura.InstanceId, gideon.InstanceId);
            Effects(game).AddCounters(gideon.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That(Stats(gideon), Is.EqualTo((7, 7)));
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((gideon.IsCreature, sword.AttachedToId, sword.Zone, aura.Zone, Counters(gideon)), Is.EqualTo((false, (int?)null, ZoneType.Battlefield, ZoneType.Graveyard, 1)));
            GoTo(game, TurnStep.Upkeep, 0);
            Assert.That(Stats(gideon), Is.EqualTo((5, 5)));
        }

        [TestCase(false, 4, 0)]
        [TestCase(true, 1, 3)]
        public void GideonBlackbladeAndDamageThatCannotBePrevented(bool unpreventable, int loyalty, int marked)
        {
            var game = new TestGame().Main();
            var gideon = game.Put(0, Real("Gideon Blackblade"));
            var bear = game.Put(1, Bear);
            if (unpreventable) game.Put(1, Real("Leyline of Punishment"));
            Effects(game).DealDamage(bear.InstanceId, On(gideon), 3);
            Assert.That((gideon.Loyalty, gideon.DamageMarked), Is.EqualTo((loyalty, marked)));
            if (!unpreventable) return;
            Effects(game).DealDamage(bear.InstanceId, On(gideon), 1);
            game.Notice();
            Assert.That(gideon.Zone, Is.EqualTo(ZoneType.Graveyard), "Indestructible does not help a planeswalker without loyalty.");
        }

        [Test]
        public void GideonBlackbladesTargetGetsItsAbilityLater()
        {
            var game = new TestGame().Main();
            var gideon = game.Put(0, Real("Gideon Blackblade"));
            var bear = game.Put(0, Bear);
            game.Use(0, gideon, "gains your choice", On(bear));
            Assert.That(game.State.PendingChoice, Is.Null);
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(3));
            game.Say("ifelink");
            Finish(game);
            Assert.That((bear.HasKeyword("Lifelink"), bear.HasKeyword("Vigilance")), Is.EqualTo((true, false)));
        }

        [Test]
        public void LyraComesTooLateForAnAngelThatDies()
        {
            var game = new TestGame().Main();
            var lyra = game.Put(0, Real("Lyra, Archangel of Dawn"));
            var (angel, other, bear) = (game.Put(0, MockDecks.Creature("Angel", "{W}", "Angel", 2, 2, "Flying, lifelink")), game.Put(0, Creature(1, 1, "Lifelink")), game.Put(0, Bear));
            var blocker = game.Put(1, Creature(2, 5, "Reach"));
            game.Attack((angel, At(1)), (other, At(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(blocker.InstanceId, angel.InstanceId) }));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((angel.Zone, Counters(lyra), Counters(bear), game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 2, 0, 43)));
        }

        [Test]
        public void SunbondCountsTheLifeThatWasGained()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Creature(2, 4, "Lifelink"));
            Effects(game).Attach(game.Put(0, Real("Sunbond")).InstanceId, bear.InstanceId);
            var (one, two) = (game.Put(1, Creature(3, 9)), game.Put(1, Creature(3, 3)));
            game.Attack((one, At(0)), (two, At(0)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            game.Submit(new DeclareBlockers(0, new[] { new BlockDeclaration(bear.InstanceId, one.InstanceId) }));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That((game.Player(0).Life, Counters(bear)), Is.EqualTo((39, 2)));
        }

        [TestCase(1, ZoneType.Battlefield)]
        [TestCase(0, ZoneType.Hand)]
        public void ManaBloomLooksAtTheBeginningOfTheUpkeep(int counters, ZoneType zone)
        {
            var game = new TestGame().Main();
            var bloom = game.Put(0, Real("Mana Bloom"));
            Effects(game).AddCounters(bloom.InstanceId, "charge", counters);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1 - counters));
            if (counters > 0) game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == bloom.InstanceId));
            Finish(game);
            Assert.That((bloom.Zone, bloom.GetCounters("charge")), Is.EqualTo((zone, 0)));
        }

        [Test]
        public void ManaBloomOnlyOnceEachTurn()
        {
            var game = new TestGame().Main();
            var bloom = game.Put(0, Real("Mana Bloom"), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, bloom.InstanceId, x: 2));
            Finish(game);
            Assert.That(bloom.GetCounters("charge"), Is.EqualTo(2));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == bloom.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).ManaPool.Total, LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == bloom.InstanceId)), Is.EqualTo((1, false)));
            HandOver(game, 1);
            GoTo(game, TurnStep.PrecombatMain, 1);
            HandOver(game, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == bloom.InstanceId), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FaithlessSalvagingReboundsOnce(bool casts)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var salvaging = game.Resolve(0, Real("Faithless Salvaging"), "RC");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, salvaging.Zone), Is.EqualTo((1, ZoneType.Exile)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, casts ? "Cast Faithless" : "Cast nothing");
            Assert.That(salvaging.Zone, Is.EqualTo(casts ? ZoneType.Graveyard : ZoneType.Exile));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(salvaging.Zone, Is.EqualTo(casts ? ZoneType.Graveyard : ZoneType.Exile));
        }

        // ---- Places 8,860 to 8,935 ----

        [TestCase(true, 43, 3)]
        [TestCase(false, 40, 0)]
        public void TendrilsOfCorruptionGivesNoLifeWithoutItsTarget(bool isThere, int life, int damage)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.BasicLand('B'));
            var target = game.Put(1, Creature(0, 9));
            game.Cast(0, Real("Tendrils of Corruption"), "BCCC", On(target));
            if (!isThere) Effects(game).MoveCards(new[] { target.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((game.Player(0).Life, target.DamageMarked), Is.EqualTo((life, damage)));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void NessianWandererDoesNotSeeAnAuraWithoutItsTarget(bool isLegal, int cards)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Nessian Wanderer"));
            var host = game.Put(0, Bear);
            game.Cast(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), "G", On(host));
            if (!isLegal) Effects(game).Destroy(new[] { host.InstanceId });
            Finish(game, "Forest");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [TestCase("combat", 3)]
        [TestCase("before", 0)]
        [TestCase("after", 0)]
        public void FlurryOfWingsCountsAttackersOfEverybody(string when, int birds)
        {
            var game = new TestGame().Main(1);
            var attackers = Enumerable.Range(0, 4).Select(_ => game.Put(1, Bear)).ToArray();
            var flurry = game.Put(0, Real("Flurry of Wings"), ZoneType.Hand);
            if (when != "before")
            {
                game.Attack((attackers[0], At(0)), (attackers[1], At(2)), (attackers[2], At(3)), (attackers[3], At(2)));
                Effects(game).Destroy(new[] { attackers[3].InstanceId });
                if (when == "after") game.AdvanceTo(TurnStep.PostcombatMain, 1);
            }
            HandOver(game, 0);
            game.GiveMana(0, "GWU");
            game.Submit(new CastSpell(0, flurry.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(birds));
        }

        [Test]
        public void GigantoplasmKeepsItsAbilityAndTheLastSizeCounts()
        {
            var game = new TestGame().Main();
            game.Put(1, Named("Giant", 5, 5));
            game.Cast(0, Real("Gigantoplasm"), "UCCC");
            Finish(game, "Giant");
            var plasm = game.Named(0, "Giant").Single();
            Effects(game).AddCounters(plasm.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That(Stats(plasm), Is.EqualTo((6, 6)));
            void Activate(int x)
            {
                game.GiveMana(0, new string('C', x));
                var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == plasm.InstanceId);
                game.Submit(new ActivateAbility(0, plasm.InstanceId, ability.AbilityIndex, x: x));
                Finish(game);
            }
            Activate(2);
            Assert.That(Stats(plasm), Is.EqualTo((3, 3)));
            game.Resolve(0, Instant("Target creature has base power and toughness 1/1 until end of turn.", "{0}"), "", On(plasm));
            Assert.That(Stats(plasm), Is.EqualTo((2, 2)), "The later effect counts.");
            Activate(3);
            Assert.That(Stats(plasm), Is.EqualTo((4, 4)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(Stats(plasm), Is.EqualTo((4, 4)), "It has no end.");
            // A copy of it has the ability, but not what the ability has done.
            HandOver(game, 0);
            var clone = game.Put(0, Bear);
            Effects(game).BecomeCopy(clone.InstanceId, plasm.FaceToCopy, Duration.Permanent);
            Assert.That((clone.Name, Stats(clone), CanUse(game, clone)), Is.EqualTo(("Giant", (5, 5), true)));
        }

        [Test]
        public void GigantoplasmThatCopiesNothingDies()
        {
            var game = new TestGame().Main();
            var other = game.Put(1, Bear);
            var plasm = game.Cast(0, Real("Gigantoplasm"), "UCCC");
            Finish(game, "Copy nothing");
            Assert.That((plasm.Zone, other.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void GigantoplasmThatIsNoCreatureStaysNone()
        {
            var game = new TestGame().Main();
            var land = game.Put(1, MockDecks.Card("Mutable Rock", "", "Land", "{0}: ~ becomes a 2/2 Elemental artifact creature until end of turn. It's still a land."));
            HandOver(game, 1);
            game.Use(1, land, "becomes");
            Finish(game);
            HandOver(game, 0);
            game.Cast(0, Real("Gigantoplasm"), "UCCC");
            Finish(game, "Mutable");
            var plasm = game.Named(0, "Mutable Rock").Single();
            Assert.That((plasm.IsCreature, plasm.Effective.HasType("Land")), Is.EqualTo((false, true)));
            game.GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, plasm.InstanceId, plasm.Effective.Activated.Count - 1, x: 3));
            Finish(game);
            Assert.That(plasm.IsCreature, Is.False);
            game.Use(0, plasm, "becomes");
            Finish(game);
            Assert.That((plasm.IsCreature, Stats(plasm)), Is.EqualTo((true, (2, 2))), "Its own effect came later.");
        }

        [TestCase(2, false)]
        [TestCase(3, true)]
        public void BloodlineRecollectorIsPreparedOnlyOnce(int deaths, bool isPrepared)
        {
            var game = new TestGame().Main();
            var recollector = game.Put(0, Two("Bloodline Recollector"));
            for (var turn = 0; turn < 2; turn++)
            {
                Kill(game, Enumerable.Range(0, deaths).Select(_ => game.Put(1, Bear)).ToArray());
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That((recollector.IsPrepared, game.State.Cards.Count(c => c.Name == "Ancestral Craving" && c.Zone == ZoneType.Exile)), Is.EqualTo((isPrepared, isPrepared ? 1 : 0)));
                GoTo(game, TurnStep.PrecombatMain, turn + 1);
            }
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

        [Test]
        public void BogardanHellkiteLosesTheDamageOfAnIllegalTarget()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(1, Named("First", 0, 9)), game.Put(2, Named("Second", 0, 9)));
            game.Cast(0, Real("Bogardan Hellkite"), "RRCCCCCC");
            game.PassAround();
            Answer(game, "3 for First", "First", "Second", "No target");
            Assert.That(string.Join(",", game.State.Stack.Last().Shares), Does.StartWith("3,2,0"));
            Effects(game).MoveCards(new[] { first.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((first.DamageMarked, second.DamageMarked, game.State.Players.Sum(p => p.Life)), Is.EqualTo((0, 2, 160)));
        }

        [TestCase(1, 1)]
        [TestCase(2, 2)]
        public void BifurTriggersTwiceWhenItStartsTheStory(int others, int counters)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < others; i++) game.Put(0, Artifact("Relic " + i));
            var bifur = game.Resolve(0, Real("Bifur, Melodic Rider"), "RRCCCC");
            Finish(game, "Bifur");
            Assert.That(Counters(bifur), Is.EqualTo(counters), "Bifur is legendary and so counts too.");
            if (others == 1) return;
            // The story goes on without them, and only Dwarves trigger again.
            Effects(game).Destroy(game.Player(0).Battlefield.Where(c => c.Name.StartsWith("Relic")).Select(c => c.InstanceId).ToList());
            var life = game.Player(0).Life;
            game.Put(0, Creature(1, 1, "Whenever another creature enters, you gain 1 life.", "Elf"));
            game.Put(0, Creature(1, 1, "Whenever another creature enters, you gain 10 life.", "Dwarf"));
            game.Resolve(0, Bear, "GC");
            Finish(game);
            Assert.That(game.Player(0).Life - life, Is.EqualTo(21));
        }

        [Test]
        public void EmissaryEscortHasNoPowerElsewhere()
        {
            var game = new TestGame().Main();
            game.Put(0, Artifact("Relic", 6));
            var (here, there) = (game.Put(0, Real("Emissary Escort")), game.Put(0, Real("Emissary Escort"), ZoneType.Graveyard));
            Assert.That((here.Power, there.Power), Is.EqualTo((6, 0)));
        }

        [Test]
        public void DesecrationDemonGetsOneCounterForSeveralCreatures()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Desecration Demon"));
            var (first, second) = (game.Put(1, Bear), game.Put(2, Bear));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Choose(0);
            if (game.State.DecisionPlayerId == 1 && game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.State.PendingChoice?.PlayerId ?? -1), Is.EqualTo(2), "The next opponent may do it too.");
            Finish(game);
            Assert.That((first.Zone, second.Zone, demon.IsTapped, Counters(demon)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, true, 1)));
        }

        [TestCase(0, true)]
        [TestCase(1, false)]
        public void OnceUponATimeIsFreeOnlyAsTheFirstSpellOfTheGame(int before, bool isFree)
        {
            var game = new TestGame().Main(1);
            for (var i = 0; i < before; i++) Finish(CastFree(game, 0));
            GoTo(game, TurnStep.PrecombatMain, 0);
            var card = game.Put(0, Real("Once Upon a Time"), ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId), Is.EqualTo(isFree));
            if (!isFree) return;
            game.Submit(new CastSpell(0, card.InstanceId));
            Finish(game, "Forest");
            var again = game.Put(0, Real("Once Upon a Time"), ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == again.InstanceId), Is.False);
        }

        private static TestGame CastFree(TestGame game, int player)
        {
            HandOver(game, player);
            game.Cast(player, Instant("You gain 1 life.", "{0}"), "");
            return game;
        }

        [Test]
        public void RedcapGutterDwellerStillExilesWhenItIsGone()
        {
            var game = new TestGame().Main();
            var redcap = game.Resolve(0, Real("Redcap Gutter-Dweller"), "RRCC");
            Finish(game);
            Assert.That(game.Named(0, "Rat").Count, Is.EqualTo(2));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var top = game.Player(0).Library[0];
            Effects(game).Destroy(new[] { redcap.InstanceId });
            Finish(game);
            Assert.That((game.Named(0, "Rat").Count, top.Zone), Is.EqualTo((1, ZoneType.Exile)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == top.InstanceId), Is.True);
        }

        [TestCase(false, 2)]
        [TestCase(true, 5)]
        public void GrowthCurvePutsAsManyAsThereAre(bool hasScales, int counters)
        {
            var game = new TestGame().Main();
            if (hasScales) game.Put(0, Real("Hardened Scales"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Growth Curve"), "GU", On(bear));
            Assert.That(Counters(bear), Is.EqualTo(counters));
        }

        [Test]
        public void AncientStirringsFindsLands()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var land = game.PutOnTop(0, MockDecks.BasicLand('R'));
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Bear);
            game.Cast(0, Real("Ancient Stirrings"), "G");
            game.PassAround();
            Assert.That(game.Options.Count(o => o.Contains("Bear")), Is.EqualTo(0));
            Finish(game, land.Name);
            Assert.That((land.Zone, game.Player(0).Library.Skip(game.Player(0).Library.Count - 4).All(c => c.Name == "Bear")), Is.EqualTo((ZoneType.Hand, true)));
        }

        [Test]
        public void BattleOfHooverDamWithoutAChoiceDoesNothing()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Battle of Hoover Dam"), "WCCC");
            Finish(game, "Legion");
            var dam = game.Named(0, "Battle of Hoover Dam").Single();
            var (copy, bear) = (game.Put(1, Enchantment("You have no maximum hand size.")), game.Put(1, Creature(1, 5)));
            Effects(game).BecomeCopy(copy.InstanceId, dam.FaceToCopy, Duration.Permanent);
            Assert.That(copy.Name, Is.EqualTo("Battle of Hoover Dam"));
            game.Put(1, Bear, ZoneType.Graveyard);
            Kill(game, game.Put(1, Bear));
            Assert.That(Counters(bear), Is.EqualTo(0));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            var mine = game.Put(0, Creature(1, 5));
            Kill(game, game.Put(0, Bear));
            Assert.That(Counters(mine), Is.EqualTo(2));
        }

        [TestCase("before", 1)]
        [TestCase("token", 1)]
        [TestCase("several", 1)]
        [TestCase("none", 0)]
        [TestCase("other", 0)]
        public void BarrinLooksAtTheWholeTurn(string what, int cards)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var bears = Enumerable.Range(0, what == "several" ? 3 : 1).Select(_ => game.Put(0, Bear)).ToList();
            if (what == "before" || what == "several") Effects(game).MoveCards(bears.Select(b => b.InstanceId).ToList(), ZoneType.Hand);
            if (what == "other") Effects(game).MoveCards(new[] { game.Put(1, Bear).InstanceId }, ZoneType.Hand);
            if (what == "token")
            {
                var token = Effects(game).CreateTokens(0, Named("Copy", 1, 1), 1, false).Single();
                Effects(game).MoveCards(new[] { token }, ZoneType.Hand);
            }
            game.Notice();
            game.Put(0, Real("Barrin, Tolarian Archmage"));
            EmptyHand(game, 0);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(cards));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [TestCase(4, 0, true)]
        [TestCase(3, 0, false)]
        [TestCase(4, 1, false)]
        public void BiovisionaryCountsCopies(int number, int lost, bool wins)
        {
            var game = new TestGame().Main();
            var first = game.Put(0, Real("Biovisionary"));
            foreach (var request in Effects(game).CreateTokenCopies(0, new[] { new Commander.Core.Effects.CardSnapshot(first) }, number - 1, false, null, new System.Collections.Generic.List<int>())) Assert.Fail(request.Prompt);
            game.Notice();
            Assert.That(game.Named(0, "Biovisionary").Count, Is.EqualTo(number));
            game.AdvanceTo(TurnStep.EndStep, 0);
            if (lost > 0) Effects(game).Destroy(new[] { game.Named(0, "Biovisionary").Last().InstanceId });
            Finish(game);
            Assert.That(game.State.IsGameOver, Is.EqualTo(wins));
        }

        [Test]
        public void ChaosMutationTakesOneCreatureFromEachPlayer()
        {
            var game = new TestGame().Main();
            var (first, second, other) = (game.Put(1, Named("First", 1, 1)), game.Put(1, Named("Second", 1, 1)), game.Put(2, Named("Other", 1, 1)));
            var (big, large) = (game.PutOnTop(1, Named("Big", 7, 7)), game.PutOnTop(2, Named("Large", 8, 8)));
            game.PutOnTop(1, Forest);
            var mutation = game.Put(0, Real("Chaos Mutation"), ZoneType.Hand);
            game.GiveMana(0, "URCCC");
            game.AssertRejected(new CastSpell(0, mutation.InstanceId, targets: new[] { On(first), On(second) }), "");
            game.Submit(new CastSpell(0, mutation.InstanceId, targets: new[] { On(first), On(other) }));
            Finish(game);
            Assert.That((first.Zone, other.Zone, second.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)));
            Assert.That((big.Zone, big.ControllerId, large.Zone, large.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1, ZoneType.Battlefield, 2)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ArenaRectorHasToBeInTheGraveyard(bool isThere)
        {
            var game = new TestGame().Main();
            var rector = game.Put(0, Real("Arena Rector"));
            var walker = game.PutOnTop(0, Planeswalker(4, "+1: You gain 1 life."));
            Effects(game).Destroy(new[] { rector.InstanceId });
            game.Notice();
            if (!isThere) Effects(game).MoveCards(new[] { rector.InstanceId }, ZoneType.Hand);
            Finish(game, "Yes", walker.Name);
            Assert.That((rector.Zone, walker.Zone), Is.EqualTo(isThere ? (ZoneType.Exile, ZoneType.Battlefield) : (ZoneType.Hand, ZoneType.Library)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TenebChoosesTheTargetBeforeThePayment(bool pays)
        {
            var game = new TestGame().Main();
            var teneb = game.Put(0, Real("Teneb, the Harvester"));
            var dead = game.Put(2, Named("Dead", 3, 3), ZoneType.Graveyard);
            game.Put(2, Named("Other", 3, 3), ZoneType.Graveyard);
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.BasicLand('B'));
            game.Fight(teneb, At(1));
            for (var i = 0; i < 5 && game.State.PendingChoice?.Type != ChoiceType.Target; i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            game.Choose(game.Options.FindIndex(o => o.Contains("Dead")));
            Assert.That((game.State.Stack.Count, game.Player(0).Battlefield.Count(c => c.IsTapped && c.Effective.HasType("Land"))), Is.EqualTo((1, 0)));
            Finish(game, pays ? "Pay" : "Don't pay");
            Assert.That((dead.Zone, dead.ControllerId), Is.EqualTo(pays ? (ZoneType.Battlefield, 0) : (ZoneType.Graveyard, 2)));
        }

        [TestCase(-3, false, 2)]
        [TestCase(4, false, 7)]
        [TestCase(4, true, 7)]
        public void WildBeastmasterUsesItsPowerThen(int change, bool dies, int power)
        {
            var game = new TestGame().Main();
            var (master, bear) = (game.Put(0, Real("Wild Beastmaster")), game.Put(0, Bear));
            Effects(game).AddContinuousEffect(new ContinuousEffect(new System.Collections.Generic.List<CardInstance> { master }, new Modification { Power = change }, Duration.EndOfTurn, 0));
            game.Attack((master, At(1)));
            if (dies) Effects(game).Destroy(new[] { master.InstanceId });
            Finish(game);
            Assert.That(bear.Power, Is.EqualTo(power));
        }

        [TestCase(true, "Reveal", 1)]
        [TestCase(true, "Don't", 0)]
        [TestCase(false, "Reveal", 0)]
        public void QuestForUlasTempleMayLeaveTheCardHidden(bool isCreature, string answer, int counters)
        {
            var game = new TestGame().Main(1);
            var quest = game.Put(0, Real("Quest for Ula's Temple"));
            GoTo(game, TurnStep.PostcombatMain, 3);
            var top = game.PutOnTop(0, isCreature ? Bear : Forest);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, answer);
            Assert.That((quest.GetCounters("quest"), top.Zone, game.Player(0).Library[0] == top), Is.EqualTo((counters, ZoneType.Library, true)));
        }

        [Test]
        public void SpellbookVendorAsksForTheTargetAfterThePayment()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Spellbook Vendor"));
            var bear = game.Put(0, Bear);
            game.Put(0, Forest);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Assert.That((game.State.Stack.Count, game.State.Stack.Last().Targets.Count(t => !t.IsNone)), Is.EqualTo((1, 0)));
            game.PassAround();
            game.Choose(game.Options.FindIndex(o => o.Contains("Pay")));
            for (var i = 0; i < 3 && game.State.PendingChoice?.Type != ChoiceType.Target; i++) game.Choose(0);
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Target));
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "Everybody can respond to it.");
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
        }

        [TestCase(3, 1)]
        [TestCase(4, 1)]
        [TestCase(5, 2)]
        public void AnchorToRealityComparesTheManaValues(int sacrificed, int questions)
        {
            var game = new TestGame().Main();
            var relic = game.Put(0, Artifact("Relic", sacrificed));
            var sword = game.PutOnTop(0, MockDecks.Card("Sword", "{4}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}"));
            game.PutOnTop(0, MockDecks.Card("Cart", "{X}{4}", "Artifact — Vehicle", "Crew 1", 3, 3));
            var anchor = game.Put(0, Real("Anchor to Reality"), ZoneType.Hand);
            game.GiveMana(0, "UUCC");
            game.Submit(new CastSpell(0, anchor.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Relic"))));
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That(game.Options.Count(o => o.Contains("Sword") || o.Contains("Cart")), Is.EqualTo(2));
            game.Choose(game.Options.FindIndex(o => o.Contains("Sword")));
            Assert.That((sword.Zone, game.State.PendingChoice != null), Is.EqualTo((ZoneType.Battlefield, questions == 2)));
        }

        [TestCase(true, 2)]
        [TestCase(false, 0)]
        public void TemurWarShamanLetsWhatWasTurnedUpFight(bool isCreature, int damage)
        {
            var game = new TestGame().Main();
            var target = game.Put(1, Creature(0, 9));
            var top = game.PutOnTop(0, isCreature ? Bear : Artifact("Relic"));
            game.Resolve(0, Real("Temur War Shaman"), "GGCCCC");
            Finish(game);
            Assert.That((top.Zone, top.IsFaceDown), Is.EqualTo((ZoneType.Battlefield, true)));
            foreach (var request in Effects(game).TurnFaceUp(top.InstanceId)) Assert.Fail(request.Prompt);
            Finish(game);
            Assert.That((top.IsFaceDown, target.DamageMarked), Is.EqualTo((false, damage)));
        }

        [TestCase("snatcher")]
        [TestCase("creature")]
        [TestCase("player")]
        public void SouvenirSnatcherKeepsWhatItTook(string leaves)
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic"));
            var host = game.Put(0, Creature(2, 2));
            var snatcher = game.Put(0, Real("Souvenir Snatcher"), ZoneType.Hand);
            game.GiveMana(0, "UCCCCC");
            game.Submit(new CastSpell(0, snatcher.InstanceId, snatcher.PlayableFaces.Last(), new[] { On(host) }));
            Finish(game, "on top", "Relic");
            Assert.That(relic.ControllerId, Is.EqualTo(0));
            if (leaves == "snatcher") Kill(game, host);
            if (leaves == "creature") game.Resolve(0, Instant("Target artifact becomes a 5/5 artifact creature until end of turn.", "{0}"), "", On(relic));
            if (leaves == "player") game.Submit(new Concede(0));
            Assert.That((relic.Zone, relic.ControllerId), Is.EqualTo((ZoneType.Battlefield, leaves == "player" ? 1 : 0)));
            if (leaves == "player") return;
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(relic.ControllerId, Is.EqualTo(0));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AnjeFalkenrathDrawsAfterEverythingElse(bool casts)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var anje = game.Put(0, Real("Anje Falkenrath"));
            var temper = game.Put(0, MockDecks.Card("Hot Temper", "{4}{R}", "Instant", "You gain 5 life.\nMadness {R}"), ZoneType.Hand);
            game.GiveMana(0, "R");
            game.Use(0, anje, "Draw a card");
            if (game.State.PendingChoice != null) Answer(game, "Temper", "Untap");
            Assert.That((temper.Zone, anje.IsTapped, game.State.Stack.Count, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, true, 3, 0)), "The ability is below both triggers.");
            Finish(game, casts ? "Cast" : "graveyard");
            Assert.That((anje.IsTapped, temper.Zone, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((false, ZoneType.Graveyard, casts ? 45 : 40, 1)));
        }

        [Test]
        public void WorldslayerDestroysItsBearerToo()
        {
            var game = new TestGame().Main();
            var (slayer, bear, land) = (game.Put(0, Real("Worldslayer")), game.Put(0, Bear), game.Put(2, Forest));
            Effects(game).Attach(slayer.InstanceId, bear.InstanceId);
            game.Attack((bear, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((slayer.Zone, bear.Zone, land.Zone, slayer.AttachedToId == null, game.State.Battlefield.Count()), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard, true, 1)));
        }

        [Test]
        public void KazaCountsWizardsWhenTheAbilityResolves()
        {
            var game = new TestGame().Main();
            var kaza = game.Put(0, Real("Kaza, Roil Chaser"));
            var other = game.Put(0, Creature(1, 1, "", "Wizard"));
            game.Put(0, Creature(1, 1, "", "Wizard"));
            game.Use(0, kaza, "costs");
            Effects(game).Destroy(new[] { other.InstanceId });
            Finish(game);
            game.Put(0, Creature(1, 1, "", "Wizard"));
            var spells = new[] { "{3}{R}", "{1}{R}{R}{R}", "{2}{R}" }.Select(c => game.Put(0, Sorcery("You gain 1 life.", c), ZoneType.Hand)).ToArray();
            bool CanCast(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            game.GiveMana(0, "RR");
            Assert.That(string.Join(",", spells.Select(CanCast)), Is.EqualTo("True,False,True"), "Only generic mana is reduced, by two.");
            game.Submit(new CastSpell(0, spells[2].InstanceId));
            Finish(game);
            Assert.That((game.Player(0).ManaPool.Total, CanCast(spells[0])), Is.EqualTo((1, false)), "Only the next spell costs less.");
        }

        [Test]
        public void DrownedSecretsWorksForACounteredSpell()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Drowned Secrets"), "UC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            var before = game.Player(1).Library.Count;
            var spell = game.Cast(0, Sorcery("You gain 1 life.", "{U}"), "U");
            Answer(game, "P1");
            game.Cast(0, Instant("Counter target spell.", "{0}"), "", On(spell));
            game.PassAround();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game);
            Assert.That(before - game.Player(1).Library.Count, Is.EqualTo(2));
        }

        [TestCase(ZoneType.Hand, 5, 1)]
        [TestCase(ZoneType.Exile, 5, 0)]
        public void KioraFindsASmallerSpell(ZoneType from, int value, int spells)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kiora, Sovereign of the Deep"));
            var (same, smaller) = (game.PutOnTop(0, MockDecks.Creature("Same", "{4}{G}", "Beast", 5, 5)), game.PutOnTop(0, MockDecks.Creature("Smaller", "{3}{G}", "Beast", 4, 4)));
            var big = MockDecks.Creature("Big Kraken", "{4}{U}", "Kraken", 5, 5);
            var kraken = from == ZoneType.Hand ? game.Put(0, big, from) : game.PutOnTop(0, big);
            if (from == ZoneType.Exile) game.Resolve(0, Sorcery("Exile the top card of your library. You may play that card this turn.", "{0}"), "");
            game.GiveMana(0, "UCCCC");
            game.Submit(new CastSpell(0, kraken.InstanceId));
            if (from == ZoneType.Exile) Finish(game);
            else
            {
                game.PassAround();
                Assert.That(game.Options.Count(o => o.Contains("Same") || o.Contains("Smaller")), Is.EqualTo(1));
                game.Choose(game.Options.FindIndex(o => o.Contains("Smaller")));
                Assert.That(string.Join(",", game.State.Stack.Select(i => i.Describe()).Reverse()), Does.Contain("Smaller"));
                Assert.That(kraken.Zone, Is.EqualTo(ZoneType.Stack), "The free spell resolves first.");
                Finish(game);
            }
            Assert.That((smaller.Zone == ZoneType.Battlefield, same.Zone), Is.EqualTo((spells == 1, ZoneType.Library)));
        }

        [Test]
        public void SliceFromTheShadowsIgnoresWard()
        {
            var game = new TestGame().Main();
            var warded = game.Put(1, Creature(3, 3, "Ward {2}"));
            var slice = game.Put(0, Real("Slice from the Shadows"), ZoneType.Hand);
            game.GiveMana(0, "BCCCC");
            game.Submit(new CastSpell(0, slice.InstanceId, targets: new[] { On(warded) }, x: 2));
            Finish(game, "Don't");
            Assert.That((Stats(warded), slice.Zone), Is.EqualTo(((1, 1), ZoneType.Graveyard)));
        }

        [Test]
        public void GeistHonoredMonkCountsItself()
        {
            var game = new TestGame().Main();
            game.Put(0, Bear);
            var monk = game.Cast(0, Real("Geist-Honored Monk"), "WWCCC");
            game.PassAround();
            Assert.That(Stats(monk), Is.EqualTo((2, 2)));
            Finish(game);
            Assert.That(Stats(monk), Is.EqualTo((4, 4)));
        }

        [Test]
        public void YahennisExpertiseLeavesDyingCreaturesUntilTheSpellIsCast()
        {
            var game = new TestGame().Main();
            var witness = game.Put(0, Creature(1, 1, "Whenever you cast a spell, you gain 3 life."));
            EmptyHand(game, 0);
            var free = game.Put(0, Instant("Return target creature to its owner's hand.", "{1}{U}"), ZoneType.Hand);
            game.Cast(0, Real("Yahenni's Expertise"), "BBCC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            game.PassAround();
            game.Choose(game.Options.FindIndex(o => o.StartsWith("Cast")));
            Answer(game);
            Assert.That((witness.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 2)), "It dies before the free spell resolves, and still sees that one.");
            Finish(game);
            Assert.That((game.Player(0).Life, witness.Zone, free.Zone), Is.EqualTo((46, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [TestCase(0, 40, 2)]
        [TestCase(1, 39, 1)]
        public void OrcusMayComeWithNothing(int x, int life, int power)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var orcus = game.Put(0, Real("Orcus, Prince of Undeath"), ZoneType.Hand);
            game.GiveMana(0, "BRCC" + new string('C', x));
            game.Submit(new CastSpell(0, orcus.InstanceId, x: x));
            Finish(game, "Each other creature");
            Assert.That((game.Player(0).Life, bear.Power, orcus.Zone), Is.EqualTo((life, power, ZoneType.Battlefield)));
        }

        [Test]
        public void OrcusReturnsCreaturesThatFitTogether()
        {
            var game = new TestGame().Main();
            var (two, three, one) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, MockDecks.Creature("Three", "{2}{G}", "Ox", 3, 3), ZoneType.Graveyard), game.Put(0, Named("One", 1, 1), ZoneType.Graveyard));
            var orcus = game.Put(0, Real("Orcus, Prince of Undeath"), ZoneType.Hand);
            game.GiveMana(0, "BRCCCCC");
            game.Submit(new CastSpell(0, orcus.InstanceId, x: 3));
            Finish(game, "Return up to", "Bear", "One");
            Assert.That((two.Zone, one.Zone, three.Zone, two.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, true)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void VivienOnTheHuntDoesNothingWithoutASacrifice(bool gives)
        {
            var game = new TestGame().Main();
            var (vivien, bear) = (game.Put(0, Real("Vivien on the Hunt")), game.Put(0, Bear));
            var three = game.PutOnTop(0, MockDecks.Creature("Three", "{2}{G}", "Ox", 3, 3));
            game.PutOnTop(0, MockDecks.Creature("Four", "{3}{G}", "Ox", 4, 4));
            game.Use(0, vivien, "sacrifice");
            Finish(game, gives ? "Sacrifice" : "Don't pay", "Bear", "Three", "Four");
            Assert.That((bear.Zone, three.Zone, game.Named(0, "Four").Count), Is.EqualTo(gives ? (ZoneType.Graveyard, ZoneType.Battlefield, 0) : (ZoneType.Battlefield, ZoneType.Library, 0)));
        }

        [TestCase(ZoneType.Hand, 6)]
        [TestCase(ZoneType.Exile, 6)]
        [TestCase(ZoneType.Library, 6)]
        [TestCase(ZoneType.Graveyard, 0)]
        public void ThreeTreeScribeSeesEverythingThatLeavesWithIt(ZoneType to, int counters)
        {
            var game = new TestGame().Main();
            var (scribe, bear, other, stays) = (game.Put(0, Real("Three Tree Scribe")), game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Creature(1, 1)));
            Effects(game).MoveCards(new[] { scribe.InstanceId, bear.InstanceId, other.InstanceId, game.Put(1, Bear).InstanceId, game.Put(0, Artifact("Relic")).InstanceId }, to);
            Finish(game);
            Assert.That(Counters(stays), Is.EqualTo(counters / 2));
        }

        [TestCase(true, 0)]
        [TestCase(false, 1)]
        public void FamilysFavorNeedsAShieldThatIsStillThere(bool isBlocked, int cards)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Family's Favor"));
            var (ox, wall) = (game.Put(0, Creature(5, 5, "Trample")), game.Put(1, Creature(1, 1)));
            var hand = game.Player(0).Hand.Count;
            game.Attack((ox, At(1)));
            Finish(game);
            Assert.That(ox.GetCounters(CounterType.Shield), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            if (isBlocked) game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, ox.InstanceId)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((ox.GetCounters(CounterType.Shield), ox.DamageMarked, game.Player(0).Hand.Count - hand, game.Player(1).Life < 40), Is.EqualTo((0, 0, cards, true)));
        }

        [TestCase(4, 1)]
        [TestCase(3, 0)]
        public void NetheresePuzzleWardDrawsAfterItsOwnScry(int result, int cards)
        {
            var game = FindRoll(result);
            var hand = game.Player(0).Hand.Count;
            Assert.That((game.State.PendingChoice != null, game.State.Stack.Count), Is.EqualTo((true, 1)), "It scries first, and only then draws.");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        /// <summary>A game in which Netherese Puzzle-Ward has just rolled this.</summary>
        private static TestGame FindRoll(int result)
        {
            for (var more = 0; more < 60; more++)
            {
                var game = new TestGame().Main(3);
                for (var i = 0; i < more; i++) game.State.Random.Next(4);
                game.Put(0, Real("Netherese Puzzle-Ward"));
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.PassAround();
                if (game.State.History.Any(e => e.Type == TriggerType.RollsDie && e.Amount == result)) return game;
            }
            throw new System.InvalidOperationException("The die never shows " + result);
        }

        [TestCase(10, true, true)]
        [TestCase(9, true, false)]
        [TestCase(10, false, false)]
        public void MaritLagesSlumberNeedsTenAndItself(int snow, bool isThere, bool wakes)
        {
            var game = new TestGame().Main(3);
            var slumber = game.Put(0, Real("Marit Lage's Slumber"));
            var others = Enumerable.Range(0, 9).Select(_ => game.Put(0, MockDecks.Card("Snow-Covered Rock", "{1}", "Snow Artifact", ""))).ToList();
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (snow == 9) Effects(game).Destroy(new[] { others[0].InstanceId });
            if (!isThere) Effects(game).MoveCards(new[] { slumber.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((slumber.Zone, game.Named(0, "Marit Lage").Count), Is.EqualTo((wakes ? ZoneType.Graveyard : isThere ? ZoneType.Battlefield : ZoneType.Hand, wakes ? 1 : 0)));
        }

        [Test]
        public void PlateArmorAddsAnotherWard()
        {
            var game = new TestGame().Main();
            var (warded, armor) = (game.Put(1, Creature(2, 2, "Ward {1}")), game.Put(1, Real("Plate Armor")));
            Effects(game).Attach(armor.InstanceId, warded.InstanceId);
            game.Cast(0, Instant("Destroy target creature.", "{0}"), "", On(warded));
            Answer(game);
            game.Notice();
            Assert.That((game.State.Stack.Count, Stats(warded)), Is.EqualTo((3, (5, 5))));
            HandOver(game, 0);
            var (mine, first, second) = (game.Put(0, Bear), game.Put(0, Real("Plate Armor")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {5}")));
            AnswerAll(game, 1);
            game.GiveMana(0, "CC");
            game.Use(0, first, "Equip", On(mine));
            Finish(game);
            Assert.That((first.AttachedToId, second.AttachedToId, game.Player(0).ManaPool.Total), Is.EqualTo(((int?)mine.InstanceId, (int?)null, 0)));
        }

        [Test]
        public void CentralElevatorComparesOnlyTheNamesOfUnlockedDoors()
        {
            var game = new TestGame().Main();
            var lab = MockDecks.Card("Old Lab", "{U}", "Enchantment — Room", "");
            var (known, stairs, other) = (game.PutOnTop(0, Two("Central Elevator")), game.PutOnTop(0, Two("Bottomless Pool")), game.PutOnTop(0, lab));
            Effects(game).LockDoor(game.Put(0, Two("Bottomless Pool")).InstanceId, 0);
            game.Cast(0, Two("Central Elevator"), "UCCC");
            game.PassAround();
            Answer(game, "Central");
            game.PassAround();
            var options = string.Join(" | ", game.Options);
            Assert.That((options.Contains("Central Elevator"), options.Contains("Bottomless Pool"), options.Contains("Old Lab")), Is.EqualTo((false, true, true)), options);
            Finish(game, "Bottomless");
            Assert.That((stairs.Zone, known.Zone, other.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Library, ZoneType.Library)));
        }

        [TestCase(3, false)]
        [TestCase(4, true)]
        public void PromisingStairsCountsNamesAndNotRooms(int rooms, bool wins)
        {
            var game = new TestGame().Main(3);
            var names = new[] { "Central Elevator", "Bottomless Pool", "Dazzling Theater", "Meat Locker" }.Take(rooms);
            foreach (var name in names)
            {
                var room = game.Put(0, Two(name));
                Effects(game).UnlockDoor(room.InstanceId, 0);
                Effects(game).UnlockDoor(room.InstanceId, 1);
            }
            Finish(game);
            var more = game.Put(0, Two("Central Elevator"));
            Effects(game).UnlockDoor(more.InstanceId, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(game.State.IsGameOver, Is.EqualTo(wins));
        }

        [TestCase("Assassin", "", 1)]
        [TestCase("Assassin", "dead", 1)]
        [TestCase("Assassin", "changed", 1)]
        [TestCase("Bear", "", 0)]
        public void AdrestiaRemembersWhoCrewedIt(string crew, string then, int cards)
        {
            var game = new TestGame().Main();
            var (ship, sailor) = (game.Put(0, Real("Adrestia")), game.Put(0, Creature(1, 1, "", crew)));
            game.Use(0, ship, "Crew");
            Finish(game);
            Assert.That((ship.IsCreature, sailor.IsTapped), Is.EqualTo((true, true)));
            if (then == "dead") Kill(game, sailor);
            if (then == "changed") game.Resolve(0, Instant("Target creature becomes a Frog until end of turn.", "{0}"), "", On(sailor));
            var hand = game.Player(0).Hand.Count;
            game.Attack((ship, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(cards));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, ship.Effective.HasType("Assassin")), Is.EqualTo((cards, cards == 1)));
        }

        [Test]
        public void TomBertAndWilliamUseTheLastPowerAndTurnToStone()
        {
            var game = new TestGame().Main();
            var (trolls, ox) = (game.Put(0, Real("Tom, Bert, and William")), game.Put(0, Creature(1, 1)));
            Effects(game).AddCounters(ox.InstanceId, CounterType.PlusOnePlusOne, 2);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "C");
            game.Use(0, trolls, "Draw cards");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
            Kill(game, trolls);
            Assert.That((trolls.Zone, trolls.IsCreature, trolls.Effective.HasType("Artifact"), trolls.Effective.HasType("Legendary")), Is.EqualTo((ZoneType.Battlefield, false, true, true)));
            Kill(game, trolls);
            Assert.That(trolls.Zone, Is.EqualTo(ZoneType.Graveyard), "They were no creature this time.");
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, false)]
        public void TheCreationOfAvacynKeepsItsCard(bool isCreature, bool puts)
        {
            var game = new TestGame().Main();
            var card = game.PutOnTop(0, isCreature ? MockDecks.Creature("Avacyn", "{5}{W}{W}{W}", "Angel", 8, 8) : MockDecks.Card("Wish", "{4}{B}", "Sorcery", "Draw a card."));
            var saga = game.Cast(0, Real("The Creation of Avacyn"), "BBC");
            Finish(game, card.Name);
            Assert.That((card.Zone, card.IsHidden, card.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((card.IsHidden, game.Player(0).Life), Is.EqualTo((false, isCreature ? 32 : 40)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game, puts ? "Put" : "hand", puts ? "Yes" : "No");
            Assert.That((card.Zone, saga.Zone), Is.EqualTo((puts ? ZoneType.Battlefield : ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void NarsetEnlightenedMasterLeavesLandsAndCreatures()
        {
            var game = new TestGame().Main();
            var narset = game.Put(0, Real("Narset, Enlightened Master"));
            var (land, bear, big, fire) = (game.PutOnTop(0, Forest), game.PutOnTop(0, Bear), game.PutOnTop(0, Sorcery("You gain 5 life.", "{7}{G}")), game.PutOnTop(0, Instant("This spell deals X damage to any target.", "{X}{R}")));
            game.Attack((narset, At(1)));
            Finish(game);
            Assert.That(new[] { land, bear, big, fire }.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            var ids = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(a => a.CardId).ToList();
            Assert.That((ids.Contains(land.InstanceId), ids.Contains(bear.InstanceId), ids.Contains(big.InstanceId), ids.Contains(fire.InstanceId)), Is.EqualTo((false, false, true, true)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == land.InstanceId), Is.False);
            game.AssertRejected(new CastSpell(0, fire.InstanceId, targets: new[] { At(1) }, x: 1), "");
            var life = game.Player(1).Life;
            game.Submit(new CastSpell(0, fire.InstanceId, targets: new[] { At(1) }));
            Finish(game);
            Assert.That((game.Player(1).Life, fire.Zone), Is.EqualTo((life, ZoneType.Graveyard)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((big.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
        }

        [TestCase(true, true, 1)]
        [TestCase(true, false, 0)]
        [TestCase(false, true, 0)]
        public void BlinkOfAnEyeDrawsOnlyWithItsTarget(bool isKicked, bool isLegal, int cards)
        {
            var game = new TestGame().Main();
            var (target, blink) = (game.Put(1, Bear), game.Put(0, Real("Blink of an Eye"), ZoneType.Hand));
            game.GiveMana(0, "UCUC");
            game.Submit(new CastSpell(0, blink.InstanceId, targets: new[] { On(target) }, option: isKicked ? "Kicker" : CastSpell.Normally));
            var hand = game.Player(0).Hand.Count;
            if (!isLegal) Effects(game).Destroy(new[] { target.InstanceId });
            Finish(game);
            Assert.That((target.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((isLegal ? ZoneType.Hand : ZoneType.Graveyard, cards)));
        }

        [TestCase("same", true)]
        [TestCase("grown", false)]
        [TestCase("gone", true)]
        [TestCase("shrunk and gone", false)]
        public void FirjasRetributionComparesThePowersAgain(string change, bool dies)
        {
            var game = new TestGame().Main();
            var target = game.Put(1, Creature(3, 3));
            var saga = game.Resolve(0, Real("Firja's Retribution"), "WWBC");
            Finish(game);
            var angel = game.Named(0, "Angel Warrior").Single();
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(saga.GetCounters("lore"), Is.EqualTo(2));
            var late = game.Put(0, MockDecks.Creature("Late Angel", "{W}", "Angel", 5, 5));
            Assert.That((CanUse(game, angel), CanUse(game, late)), Is.EqualTo((true, false)));
            game.Use(0, angel, "Destroy", On(target));
            if (change == "grown") Effects(game).AddCounters(target.InstanceId, CounterType.PlusOnePlusOne, 1);
            if (change == "shrunk and gone") Effects(game).AddCounters(angel.InstanceId, CounterType.MinusOneMinusOne, 1);
            if (change.EndsWith("gone")) Effects(game).MoveCards(new[] { angel.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(target.Zone, Is.EqualTo(dies ? ZoneType.Graveyard : ZoneType.Battlefield));
        }

        [Test]
        public void BookOfMazarbulHelpsOnlyCreaturesThatAreThere()
        {
            var game = new TestGame().Main();
            var book = game.Resolve(0, Real("Book of Mazarbul"), "RCC");
            Finish(game);
            var army = game.Player(0).Battlefield.Single(c => c.IsCreature);
            Assert.That((Counters(army), army.Effective.HasType("Orc"), army.Effective.HasType("Army")), Is.EqualTo((1, true, true)));
            for (var i = 0; i < 2; i++)
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
            var late = game.Put(0, Bear);
            Assert.That((book.Zone, Counters(army), army.Power, army.HasKeyword(Keyword.Menace), late.Power, late.HasKeyword(Keyword.Menace)), Is.EqualTo((ZoneType.Graveyard, 3, 4, true, 2, false)));
        }

        [TestCase("player", 1)]
        [TestCase("permanent", 1)]
        [TestCase("graveyard", 1)]
        [TestCase("own", 0)]
        [TestCase("both", 1)]
        [TestCase("countered", 1)]
        public void VadmirSeesCrimes(string what, int counters)
        {
            var game = new TestGame().Main();
            var vadmir = game.Put(0, Real("Vadmir, New Blood"));
            var (theirs, mine, dead) = (game.Put(1, Bear), game.Put(0, Bear), game.Put(1, Bear, ZoneType.Graveyard));
            var spell = what == "graveyard" ? game.Cast(0, Instant("Exile target card from a graveyard.", "{0}"), "", On(dead))
                : what == "both" ? game.Cast(0, Instant("Tap two target creatures.", "{0}"), "", On(theirs), On(mine))
                : what == "player" ? game.Cast(0, Instant("Target player loses 1 life.", "{0}"), "", At(1))
                : game.Cast(0, Instant("Tap target creature.", "{0}"), "", On(what == "own" ? mine : theirs));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1 + counters));
            if (what == "countered") Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            Assert.That(Counters(vadmir), Is.EqualTo(counters));
            game.Resolve(0, Instant("Tap target creature.", "{0}"), "", On(theirs));
            Finish(game);
            Assert.That(Counters(vadmir), Is.EqualTo(1), "Only once each turn.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PowerArmorKeepsItsBearerTappedWithoutEnergy(bool pays)
        {
            var game = new TestGame().Main();
            var armor = game.Resolve(0, Real("T-45 Power Armor"), "CC");
            Finish(game);
            var bear = game.Put(0, Bear);
            Effects(game).Attach(armor.InstanceId, bear.InstanceId);
            Effects(game).SetTapped(bear.InstanceId, true);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((bear.IsTapped, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((true, 2)));
            Finish(game, pays ? "Pay" : "Don't pay", "trample");
            Assert.That((bear.IsTapped, game.Player(0).GetCounters(CounterType.Energy), bear.HasKeyword(Keyword.Trample), Stats(bear)), Is.EqualTo((!pays, pays ? 1 : 2, pays, (5, 5))));
        }

        // ---- Places 8,936 to 9,018 ----

        [Test]
        public void HazoretsCreatureStaysUnblockableWhenItGrows()
        {
            var game = new TestGame().Main();
            var hazoret = game.Put(0, Real("Hazoret, Godseeker"));
            var (attacker, blocker) = (game.Put(0, Bear), game.Put(1, Bear));
            game.GiveMana(0, "C");
            game.Use(0, hazoret, "blocked", On(attacker));
            Finish(game);
            Effects(game).AddCounters(attacker.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Attack((attacker, At(1)));
            GoTo(game, TurnStep.DeclareBlockers, 0);
            Assert.That((attacker.Power, ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId)) != null), Is.EqualTo((5, true)));
        }

        [Test]
        public void SigilOfValorCountsWhenItResolves()
        {
            var game = new TestGame().Main();
            var knight = game.Put(0, Bear);
            game.Put(0, Bear);
            Effects(game).Attach(game.Put(0, Real("Sigil of Valor")).InstanceId, knight.InstanceId);
            game.Attack((knight, At(1)));
            game.Put(0, Bear);
            var last = game.Put(0, Bear);
            Finish(game);
            Assert.That(Stats(knight), Is.EqualTo((5, 5)));
            Kill(game, last);
            Assert.That(Stats(knight), Is.EqualTo((5, 5)));
        }

        [Test]
        public void SigilOfValorWantsASingleDeclaredAttacker()
        {
            var game = new TestGame().Main();
            var (knight, other) = (game.Put(0, Bear), game.Put(0, Bear));
            Effects(game).Attach(game.Put(0, Real("Sigil of Valor")).InstanceId, knight.InstanceId);
            game.Attack((knight, At(1)), (other, At(1)));
            Kill(game, other);
            Assert.That((Stats(knight), IsAttacking(game, knight)), Is.EqualTo(((2, 2), true)));
        }

        [Test]
        public void IndoraptorCountsEveryDamageToOpponents()
        {
            var game = new TestGame().Main();
            HandOver(game, 2);
            game.Resolve(2, Instant("~ deals 2 damage to target player.", "{0}"), "", At(1));
            HandOver(game, 1);
            game.Resolve(1, Instant("~ deals 3 damage to target player.", "{0}"), "", At(3));
            game.Resolve(0, Instant("~ deals 4 damage to target player.", "{0}"), "", At(0));
            game.Resolve(0, Sorcery("Target player loses 5 life.", "{0}"), "", At(1));
            var raptor = game.Cast(0, Real("Indoraptor, the Perfect Hybrid"), "CBR");
            Finish(game);
            Assert.That((Counters(raptor), Stats(raptor)), Is.EqualTo((5, (8, 6))));
        }

        [TestCase(false, 119, 1)]
        [TestCase(true, 113, 2)]
        public void IndoraptorUsesItsLastPower(bool keeps, int life, int creatures)
        {
            var game = new TestGame().Main();
            var raptor = game.Put(0, Real("Indoraptor, the Perfect Hybrid"));
            Effects(game).AddCounters(raptor.InstanceId, CounterType.PlusOnePlusOne, 4);
            for (var player = 1; player < 4; player++)
            {
                game.Put(player, Bear);
                Effects(game).CreateTokens(player, Bear, 1, false);
            }
            game.Resolve(0, Instant("~ deals 5 damage to target creature.", "{0}"), "", On(raptor));
            Assert.That(raptor.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game, keeps ? "Don't" : "Sacrifice");
            var hurt = Enumerable.Range(1, 3).Select(game.Player).Single(p => keeps ? p.Life < 40 : p.Battlefield.Count == 1);
            Assert.That((Enumerable.Range(1, 3).Sum(i => game.Player(i).Life) - (keeps ? 0 : 1), hurt.Battlefield.Count), Is.EqualTo((life, creatures)));
            Assert.That(hurt.Battlefield.Count(c => c.IsToken), Is.EqualTo(1), "A token does not help.");
        }

        [Test]
        public void FinestHourHasNoMainPhaseBetweenTheCombats()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Real("Finest Hour"));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((Stats(bear), bear.IsTapped), Is.EqualTo(((3, 3), false)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
            game.Attack((bear, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "Only exalted.");
            Finish(game);
            Assert.That((Stats(bear), bear.IsTapped), Is.EqualTo(((4, 4), true)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.PostcombatMain));
        }

        [Test]
        public void KerugaCountsXAsZero()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, MockDecks.Card("Ballista", "{X}{X}", "Artifact", ""));
            game.Put(0, MockDecks.Card("Hydra Statue", "{X}{G}{G}{G}", "Artifact", ""));
            game.Put(0, Forest);
            game.Put(0, Bear);
            game.Put(0, Artifact("Big", 6));
            game.Put(1, Artifact("Foreign", 6));
            game.Cast(0, Real("Keruga, the Macrosage"), "CCCGU");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void SigiledSwordsKnightMayAttackSomebodyElse()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).Attach(game.Put(0, Real("Sigiled Sword of Valeron")).InstanceId, bear.InstanceId);
            Assert.That((Stats(bear), bear.Effective.HasType("Knight"), bear.Effective.HasType("Bear")), Is.EqualTo(((4, 2), true, true)));
            game.Attack((bear, At(1)));
            Finish(game, "P2");
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((game.State.Combat.Attackers.Single(a => a.CardId == token.InstanceId).Target, token.IsTapped), Is.EqualTo((At(2), false)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TitansVanguardHelpsOthersBeforeItResolves(bool isCountered)
        {
            var game = new TestGame().Main();
            var (other, bear) = (game.Put(0, Real("Matter Reshaper")), game.Put(0, Bear));
            var vanguard = game.Cast(0, Real("Titans' Vanguard"), "CCCRG");
            if (isCountered) Effects(game).CounterSpell(vanguard.InstanceId);
            Finish(game);
            Assert.That((Counters(other), Counters(bear), vanguard.Zone, Counters(vanguard)), Is.EqualTo((1, 0, isCountered ? ZoneType.Graveyard : ZoneType.Battlefield, 0)));
        }

        [TestCase("big", 1)]
        [TestCase("exchanged", 1)]
        [TestCase("gone", 0)]
        [TestCase("none", 0)]
        public void FuriousRiseNeedsABigCreatureTwice(string what, int exiled)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Furious Rise"));
            if (what == "none") game.Put(0, Named("Giant", 3, 9));
            var giant = what == "none" ? null : game.Put(0, Named("Giant", 5, 5));
            if (what == "big") game.Put(0, Named("Giant", 5, 5));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count, Is.EqualTo(what == "none" ? 0 : 1));
            if (what == "exchanged") game.Put(0, Named("Titan", 6, 6));
            if (what == "exchanged" || what == "gone") Effects(game).Destroy(new[] { giant.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(exiled));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FuriousRiseAllowsTheLastCard(bool isGone)
        {
            var game = new TestGame().Main();
            var rise = game.Put(0, Real("Furious Rise"));
            game.Put(0, Named("Giant", 5, 5));
            var (second, first) = (game.PutOnTop(0, Instant("You gain 1 life.", "{0}")), game.PutOnTop(0, Instant("You gain 2 life.", "{0}")));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            bool CanPlay(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            Assert.That((first.Zone, CanPlay(first)), Is.EqualTo((ZoneType.Exile, true)));
            if (isGone) Effects(game).Destroy(new[] { rise.InstanceId });
            // Its owner draws the second card in between, so another one lies on top then.
            Effects(game).MoveCards(new[] { second.InstanceId }, ZoneType.Hand);
            var third = game.PutOnTop(0, Instant("You gain 3 life.", "{0}"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.PutOnTop(0, Forest);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((third.Zone, CanPlay(first)), Is.EqualTo((isGone ? ZoneType.Library : ZoneType.Exile, isGone)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HuntingWildsMakesHastyForestsForGood(bool isKicked)
        {
            var game = new TestGame().Main();
            var wilds = game.Put(0, Real("Hunting Wilds"), ZoneType.Hand);
            game.GiveMana(0, isKicked ? "GCCCGCCC" : "GCCC");
            game.Submit(new CastSpell(0, wilds.InstanceId, option: isKicked ? "Kicker" : CastSpell.Normally));
            Finish(game, "Forest");
            var lands = game.Named(0, "Forest");
            Assert.That((lands.Count, lands.All(c => c.IsTapped), lands.All(c => c.IsCreature)), Is.EqualTo((2, !isKicked, isKicked)));
            if (!isKicked) return;
            Assert.That(lands.All(c => Stats(c) == (3, 3) && c.HasKeyword("Haste") && c.Effective.HasType("Land") && c.Effective.Colors.Count == 1), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(lands.All(c => c.IsCreature && c.HasKeyword("Haste")), Is.True);
        }

        [Test]
        public void EmissaryGreenCountsBothVotes()
        {
            var game = new TestGame().Main();
            var (emissary, bear) = (game.Put(0, Real("Emissary Green")), game.Put(0, Bear));
            game.Attack((emissary, At(1)));
            game.PassAround();
            var asked = new System.Collections.Generic.List<int>();
            foreach (var vote in new[] { "Profit", "Security", "Security", "Profit" })
            {
                asked.Add(game.State.DecisionPlayerId);
                game.Say(vote);
            }
            Finish(game);
            Assert.That(string.Join(",", asked), Is.EqualTo("0,1,2,3"));
            Assert.That((game.Named(0, "Treasure").Count, Counters(emissary), Counters(bear)), Is.EqualTo((4, 2, 2)));
        }

        [TestCase(true, "counter", 1, 0)]
        [TestCase(true, "Spirit", 0, 1)]
        [TestCase(false, "counter", 0, 1)]
        public void SinkholeSurveyorThatIsGoneMakesASpirit(bool isThere, string answer, int counters, int spirits)
        {
            var game = new TestGame().Main();
            var surveyor = game.Put(0, Real("Sinkhole Surveyor"));
            game.Attack((surveyor, At(1)));
            if (!isThere) Effects(game).Destroy(new[] { surveyor.InstanceId });
            Finish(game, answer);
            Assert.That((game.Player(0).Life, Counters(surveyor), game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((39, counters, spirits)));
        }

        [Test]
        public void ZilorthaLetsPowerDecideWhatIsLethal()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Zilortha, Strength Incarnate"));
            var (strong, wall, none) = (game.Put(0, Named("Strong", 5, 1)), game.Put(0, Named("Wall", 1, 9)), game.Put(0, Named("Nothing", 0, 4)));
            var theirs = game.Put(1, Named("Theirs", 5, 1));
            game.Notice();
            Assert.That(none.Zone, Is.EqualTo(ZoneType.Battlefield));
            void Hurt(int damage, CardInstance card) => game.Resolve(0, Instant($"~ deals {damage} damage to target creature.", "{0}"), "", On(card));
            Hurt(4, strong);
            Hurt(1, wall);
            Hurt(1, theirs);
            Assert.That((strong.Zone, wall.Zone, theirs.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
            Hurt(1, strong);
            Hurt(1, none);
            Assert.That((strong.Zone, none.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ZilorthaDoesNotSaveZeroToughnessOrDamagedCreaturesWithoutIt()
        {
            var game = new TestGame().Main();
            var zilortha = game.Put(0, Real("Zilortha, Strength Incarnate"));
            var (strong, weak) = (game.Put(0, Named("Strong", 5, 2)), game.Put(0, Named("Weak", 5, 1)));
            game.Resolve(0, Instant("~ deals 3 damage to target creature.", "{0}"), "", On(strong));
            game.Resolve(0, Instant("Target creature gets -0/-1 until end of turn.", "{0}"), "", On(weak));
            Assert.That((strong.Zone, weak.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            Kill(game, zilortha);
            Assert.That(strong.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ZilorthaChangesHowMuchTrampleNeeds()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Zilortha, Strength Incarnate"));
            var (attacker, blocker) = (game.Put(1, Creature(6, 6, "Trample")), game.Put(0, Named("Wall", 2, 9)));
            game.Fight(attacker, At(0), blocker);
            for (var i = 0; i < 20 && game.State.Step != TurnStep.EndOfCombat; i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That((game.Player(0).Life, blocker.Zone), Is.EqualTo((36, ZoneType.Graveyard)));
        }

        [Test]
        public void BillThePonyChangesOnlyCombatDamage()
        {
            var game = new TestGame().Main();
            var bill = game.Cast(0, Real("Bill the Pony"), "CCCW");
            Finish(game);
            Assert.That(game.Named(0, "Food").Count, Is.EqualTo(2));
            var wall = game.Put(0, Named("Wall", 1, 6));
            var prey = game.Put(1, Named("Prey", 2, 5));
            game.Use(0, bill, "Sacrifice a Food", On(wall));
            Finish(game);
            game.Resolve(0, Instant("Target creature you control fights target creature you don't control.", "{0}"), "", On(wall), On(prey));
            Assert.That((prey.DamageMarked, wall.DamageMarked, wall.Power), Is.EqualTo((1, 2, 1)));
            game.Attack((wall, At(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).Life, Is.EqualTo(34));
        }

        [TestCase("Draw", 1, 0)]
        [TestCase("Treasure", 0, 1)]
        public void GorbagAsksForTheModeAfterTheSacrifice(string mode, int cards, int treasures)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var gorbag = game.Put(0, Real("Gorbag of Minas Morgul"));
            var goblin = game.Put(0, Named("Goblin", 2, 2, "Goblin"));
            game.Attack((goblin, At(1)));
            GoTo(game, TurnStep.CombatDamage, 0);
            Assert.That(goblin.Zone, Is.EqualTo(ZoneType.Graveyard), "The first answer is yes.");
            Assert.That((game.Player(0).Hand.Count, game.Named(0, "Treasure").Count, gorbag.Zone), Is.EqualTo((1, 0, ZoneType.Battlefield)));
            var second = game.Put(0, Named("Orc", 2, 2, "Orc"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            EmptyHand(game, 0);
            game.Attack((second, At(1)));
            for (var i = 0; i < 40 && game.State.PendingChoice == null; i++)
            {
                if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
                else game.Pass();
            }
            Assert.That((second.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1)));
            game.Choose(0);
            Assert.That((second.Zone, game.Options.Count), Is.EqualTo((ZoneType.Graveyard, 2)), "Now for the mode.");
            Finish(game, mode);
            Assert.That((game.Player(0).Hand.Count, game.Named(0, "Treasure").Count), Is.EqualTo((cards, treasures)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WavesOfAggressionAddsPhasesOnlyInAMainPhase(bool isMain)
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Put(0, Enchantment("You may cast sorcery spells as though they had flash."));
            var waves = game.Put(0, Real("Waves of Aggression"), ZoneType.Hand);
            game.Attack((one, At(1)));
            game.AdvanceTo(isMain ? TurnStep.PostcombatMain : TurnStep.EndOfCombat);
            Effects(game).SetTapped(two.InstanceId, true);
            game.GiveMana(0, "CCCRR");
            game.Submit(new CastSpell(0, waves.InstanceId));
            Finish(game);
            Assert.That((one.IsTapped, two.IsTapped), Is.EqualTo((false, true)));
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(isMain ? TurnStep.BeginningOfCombat : TurnStep.PostcombatMain));
            game.AdvanceTo(isMain ? TurnStep.PostcombatMain : TurnStep.EndStep);
            if (!isMain) return;
            // It is in the graveyard now, and can come back for a land.
            game.Put(0, Forest, ZoneType.Hand);
            game.GiveMana(0, "CCCRR");
            game.Submit(new CastSpell(0, waves.InstanceId, option: "Retrace"));
            Finish(game, "Forest");
            Assert.That(waves.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
        }

        [Test]
        public void SorcerousSquallDelvesForGenericManaOnly()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 9; i++) game.Put(0, Forest, ZoneType.Graveyard);
            var squall = game.Put(0, Real("Sorcerous Squall"), ZoneType.Hand);
            var gift = game.PutOnTop(1, Instant("You gain 7 life.", "{5}"));
            game.GiveMana(0, "UU");
            game.AssertRejected(new CastSpell(0, squall.InstanceId, targets: new[] { At(1) }), "");
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, squall.InstanceId, targets: new[] { At(1) }));
            Answer(game);
            Assert.That((game.Player(0).Graveyard.Count, squall.ManaValue), Is.EqualTo((3, 9)));
            Finish(game, "Cast", "Instant");
            Assert.That((game.Player(0).Life, gift.Zone, game.Player(1).Graveyard.Count), Is.EqualTo((47, ZoneType.Exile, 8)));
        }

        [Test]
        public void GretchenPutsLandsInTurnsOfOthers()
        {
            var game = new TestGame().Main(1);
            EmptyHand(game, 0);
            var gretchen = game.Put(0, Real("Gretchen Titchwillow"));
            game.Put(0, Forest, ZoneType.Hand);
            HandOver(game, 0);
            game.GiveMana(0, "CCGU");
            game.Use(0, gretchen, "Draw a card");
            Finish(game, "Forest");
            Assert.That((game.Named(0, "Forest").Count, game.Player(0).Hand.Count, game.Player(0).LandsPlayedThisTurn), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void GideonDoesNotEnterAgainAndIsSick()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life."));
            var gideon = game.Cast(0, Real("Gideon, Ally of Zendikar"), "CCWW");
            Finish(game);
            game.Use(0, gideon, "becomes a 5/5");
            Finish(game);
            Assert.That((game.Player(0).Life, Stats(gideon), gideon.GetCounters("loyalty")), Is.EqualTo((40, (5, 5), 5)));
            Assert.That(new[] { "Human", "Soldier", "Ally", "Gideon", "Planeswalker", "Creature" }.All(t => gideon.Effective.HasType(t)), Is.True);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.Decision == DecisionType.DeclareAttackers, Is.False, "He could not attack.");
        }

        [Test]
        public void DamageThatCannotBePreventedCostsGideonLoyalty()
        {
            var game = new TestGame().Main();
            var gideon = game.Put(0, Real("Gideon, Ally of Zendikar"));
            game.Notice();
            game.Use(0, gideon, "becomes a 5/5");
            Finish(game);
            game.Resolve(0, Instant("~ deals 3 damage to target creature.", "{0}"), "", On(gideon));
            Assert.That((gideon.DamageMarked, gideon.GetCounters("loyalty")), Is.EqualTo((0, 5)));
            game.Resolve(0, Instant("Damage can't be prevented this turn.", "{0}"), "");
            game.Resolve(0, Instant("~ deals 3 damage to target creature.", "{0}"), "", On(gideon));
            Assert.That((gideon.DamageMarked, gideon.GetCounters("loyalty")), Is.EqualTo((3, 2)));
            game.Resolve(0, Instant("~ deals 3 damage to target creature.", "{0}"), "", On(gideon));
            Assert.That(gideon.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void QuintoriusSeesOneEventForSeveralCards()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Quintorius, Field Historian"));
            var cards = Enumerable.Range(0, 4).Select(_ => game.Put(0, Forest, ZoneType.Graveyard).InstanceId).ToList();
            Effects(game).MoveCards(cards.Take(2).ToList(), ZoneType.Exile);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
            Effects(game).MoveCard(cards[2], ZoneType.Hand);
            Effects(game).MoveCard(cards[3], ZoneType.Hand);
            Finish(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(t => Stats(t) == (4, 2))), Is.EqualTo((3, true)));
        }

        [Test]
        public void OmegaCountsLandsOnce()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Card("Strange Land " + i, "", "Land", ""));
            game.Put(0, Forest);
            var (one, two) = (game.Put(1, Bear), game.Put(2, Bear));
            game.Cast(0, Real("Omega, Heartless Evolution"), "CCCCCGU");
            Finish(game);
            Assert.That((game.Player(0).Life, one.GetCounters("stun"), two.GetCounters("stun"), one.IsTapped && two.IsTapped), Is.EqualTo((43, 3, 3, true)));
        }

        [Test]
        public void BlackbloomRogueForgetsPlayersWhoLeft()
        {
            var game = new TestGame().Main();
            var rogue = game.Put(0, Two("Blackbloom Rogue"));
            for (var i = 0; i < 8; i++) game.Put(1, Forest, ZoneType.Graveyard);
            Assert.That(Stats(rogue), Is.EqualTo((5, 3)));
            for (var i = 0; i < 12; i++) game.Put(2, Forest, ZoneType.Graveyard);
            Assert.That(Stats(rogue), Is.EqualTo((5, 3)));
            game.Submit(new Concede(1));
            Assert.That(Stats(rogue), Is.EqualTo((5, 3)));
            game.Submit(new Concede(2));
            Assert.That(Stats(rogue), Is.EqualTo((2, 3)));
        }

        [Test]
        public void StrataScytheCountsLandsOfEverybody()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            for (var player = 0; player < 4; player++) game.Put(player, Forest);
            game.Put(0, MockDecks.BasicLand('W'));
            var scythe = game.Cast(0, Real("Strata Scythe"), "CCC");
            Finish(game, "Forest");
            Effects(game).Attach(scythe.InstanceId, bear.InstanceId);
            Assert.That((Stats(bear), game.Player(0).Exile.Single().Name), Is.EqualTo(((6, 6), "Forest")));
        }

        [Test]
        public void ShadowOfTheGraveFindsEveryDiscardedCard()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var old = game.Put(0, Bear, ZoneType.Graveyard);
            var cycled = game.Put(0, Creature(1, 1, "Cycling {0}"), ZoneType.Hand);
            game.Use(0, cycled, "Cycling");
            Finish(game);
            EmptyHand(game, 0);
            var (one, two, mad) = (game.Put(0, Bear, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand), game.Put(0, Creature(1, 1, "Madness {5}"), ZoneType.Hand));
            game.Resolve(0, Sorcery("Each player discards their hand.", "{0}"), "");
            Finish(game, "Do not", "Don't", "Put it");
            Assert.That(mad.Zone, Is.EqualTo(ZoneType.Graveyard));
            var milled = game.PutOnTop(0, Forest);
            game.Resolve(0, Sorcery("Mill a card.", "{0}"), "");
            game.Resolve(0, Real("Shadow of the Grave"), "CB");
            Assert.That(new[] { old, cycled, one, two, mad, milled }.Select(c => c.Zone == ZoneType.Hand), Is.EqualTo(new[] { false, true, true, true, true, false }));
        }

        [TestCase(2, 1)]
        [TestCase(1, 0)]
        public void ANewHeroCopiesUpToX(int x, int tokens)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var baloth = game.Put(1, MockDecks.Creature("Helper", "{1}{G}", "Beast", 1, 1, "When ~ enters, you gain 3 life.\n~ enters with two +1/+1 counters on it."));
            var hero = game.Put(0, Real("Here Comes a New Hero!"), ZoneType.Hand);
            game.GiveMana(0, "CCU" + new string('C', x));
            if (tokens == 0) game.AssertRejected(new CastSpell(0, hero.InstanceId, targets: new[] { At(0), On(baloth) }, x: x), "");
            game.Submit(new CastSpell(0, hero.InstanceId, targets: tokens == 0 ? new[] { At(0) } : new[] { At(0), On(baloth) }, x: x));
            Finish(game);
            var copies = game.Named(0, "Helper");
            Assert.That((game.Player(0).Hand.Count, copies.Count, game.Player(0).Life, copies.Sum(Counters)), Is.EqualTo((x, tokens, 40 + 3 * tokens, 2 * tokens)));
        }

        [TestCase("stolen", "Found", 1)]
        [TestCase("token", "nothing", 0)]
        [TestCase("animated", "Forest", 1)]
        public void RealityScrambleRemembersTheTypes(string what, string found, int count)
        {
            var game = new TestGame().Main();
            CardInstance target;
            if (what == "token") target = game.State.GetCard(Effects(game).CreateTokens(0, Bear, 1, false).Single());
            else target = game.Put(0, what == "animated" ? Forest : Artifact("Old", 2));
            if (what == "stolen") Take(game, 1, target);
            if (what == "animated") game.Resolve(0, Instant("Target land becomes a 2/2 artifact creature until end of turn.", "{0}"), "", On(target));
            if (what != "token") game.PutOnTop(0, Artifact("Found", 5));
            if (what == "animated") game.PutOnTop(0, MockDecks.Card("Aura", "{G}", "Enchantment", ""));
            else for (var i = 0; i < 3; i++) game.PutOnTop(0, Forest);
            var (library, before) = (game.Player(0).Library.Count, game.Player(0).Battlefield.Count);
            game.Cast(0, Real("Reality Scramble"), "CCRR", On(target));
            Finish(game);
            Assert.That(what == "animated" ? game.Named(0, "Found").Count : game.Named(0, found).Count, Is.EqualTo(count));
            Assert.That(game.Player(0).Library.Count, Is.EqualTo(library + (what == "token" ? 0 : 0)));
            Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(before + (what == "token" ? -1 : what == "stolen" ? 1 : 0)));
        }

        [TestCase("both", 37, 3)]
        [TestCase("creature gone", 37, 0)]
        [TestCase("player safe", 40, 3)]
        public void DragonsparkReactorHurtsWhoIsStillLegal(string what, int life, int damage)
        {
            var game = new TestGame().Main();
            var reactor = game.Cast(0, Real("Dragonspark Reactor"), "CR");
            Finish(game);
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Artifact("Part", 0), "");
                Finish(game);
            }
            Assert.That(reactor.GetCounters("charge"), Is.EqualTo(3));
            var wall = game.Put(1, Named("Wall", 1, 9));
            game.GiveMana(0, "CCCC");
            game.AssertRejected(new ActivateAbility(0, reactor.InstanceId, 0, new[] { On(wall) }), "");
            game.Use(0, reactor, "Sacrifice", At(1), On(wall));
            if (what == "creature gone") Effects(game).MoveCards(new[] { wall.InstanceId }, ZoneType.Hand);
            if (what == "player safe") game.Put(1, Enchantment("You have hexproof."));
            Finish(game);
            Assert.That((game.Player(1).Life, wall.DamageMarked, reactor.Zone), Is.EqualTo((life, damage, ZoneType.Graveyard)));
        }

        [Test]
        public void EladamriShieldsElvesThatAreNoCreatures()
        {
            var game = new TestGame().Main();
            var eladamri = game.Put(0, Real("Eladamri, Lord of Leaves"));
            var (feast, elf, theirs) = (game.Put(0, Permanent("Kindred Enchantment — Elf")), game.Put(0, Named("Scout", 1, 1, "Elf")), game.Put(1, Named("Archer", 1, 1, "Elf")));
            Assert.That(new[] { eladamri, feast, elf, theirs }.Select(c => (c.HasKeyword("Shroud"), c.HasKeyword("Forestwalk"))),
                Is.EqualTo(new[] { (false, false), (true, false), (true, true), (true, true) }));
        }

        [Test]
        public void RuneOfMightWaitsForTheVehicle()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var cart = game.Put(0, MockDecks.Card("Cart", "{2}", "Artifact — Vehicle", "Crew 1", 3, 3));
            game.Put(0, Bear);
            game.Cast(0, Real("Rune of Might"), "CG", On(cart));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
            game.Use(0, cart, "Crew");
            Finish(game);
            Assert.That((Stats(cart), cart.HasKeyword("Trample")), Is.EqualTo(((4, 4), true)));
        }

        [Test]
        public void RuneOfMightOnEquipmentHelpsItsBearer()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var (sword, bear) = (game.Put(0, Equipment("Equip {1}")), game.Put(0, Bear));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            game.Cast(0, Real("Rune of Might"), "CG", On(sword));
            Finish(game);
            Assert.That((Stats(bear), bear.HasKeyword("Trample"), game.Player(0).Hand.Count), Is.EqualTo(((3, 3), true, 1)));
        }

        [Test]
        public void RuneOfMightWithoutItsTargetDrawsNothing()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var sword = game.Put(0, Equipment("Equip {1}"));
            var rune = game.Cast(0, Real("Rune of Might"), "CG", On(sword));
            Effects(game).Destroy(new[] { sword.InstanceId });
            Finish(game);
            Assert.That((rune.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void HamaPasharDoesNotGoOnToTheNextRoom()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Hama Pashar, Ruin Seeker"));
            game.Resolve(0, Sorcery("Venture into the dungeon.", "{0}"), "");
            Answer(game, "Lost Mine of Phandelver");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Finish(game);
            Assert.That(Dungeons.FindRoom(game.Player(0)).Name, Is.EqualTo("Cave Entrance"));
        }

        [Test]
        public void OmarthisSeesCreaturesThatEnterWithCounters()
        {
            var game = new TestGame().Main();
            var omarthis = game.Put(0, Real("Omarthis, Ghostfire Initiate"), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Submit(new CastSpell(0, omarthis.InstanceId, x: 2));
            Finish(game);
            Assert.That(Stats(omarthis), Is.EqualTo((2, 2)));
            game.Resolve(0, MockDecks.Card("Golem", "{0}", "Artifact Creature — Golem", "~ enters with two +1/+1 counters on it.", 0, 0), "");
            Finish(game, "Yes", "Put");
            Assert.That(Counters(omarthis), Is.EqualTo(3));
            // A colored one does not count, and neither does Omarthis.
            game.Resolve(0, Creature(1, 1, "~ enters with a +1/+1 counter on it."), "G");
            Finish(game, "Yes", "Put");
            Effects(game).AddCounters(omarthis.InstanceId, "charge", 1);
            Assert.That(Counters(omarthis), Is.EqualTo(3));
            Kill(game, omarthis);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsFaceDown), Is.EqualTo(4));
        }

        [TestCase(true, "Conqueror's Foothold", ZoneType.Battlefield)]
        [TestCase(false, "Conqueror's Galleon", ZoneType.Graveyard)]
        public void ConquerorsGalleonHasToSurvive(bool survives, string name, ZoneType zone)
        {
            var game = new TestGame().Main();
            var galleon = game.Put(0, Two("Conqueror's Galleon"));
            game.Put(0, Named("Crew", 4, 4));
            game.Use(0, galleon, "Crew");
            Finish(game);
            game.Attack((galleon, At(1)));
            Finish(game);
            if (!survives) Effects(game).Destroy(new[] { galleon.InstanceId });
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((galleon.Name, galleon.Zone), Is.EqualTo((name, zone)));
        }

        [Test]
        public void ActivatedSleeperEntersLikeTheChosenCard()
        {
            var game = new TestGame().Main();
            var helper = game.Put(1, MockDecks.Creature("Helper", "{X}{G}", "Beast", 1, 1, "When ~ enters, you gain 3 life.\n~ enters with X +1/+1 counters on it."));
            var discarded = game.Put(1, Named("Discarded", 9, 9), ZoneType.Hand);
            Kill(game, helper);
            Effects(game).MoveCards(new[] { discarded.InstanceId }, ZoneType.Graveyard);
            game.Cast(0, Real("Activated Sleeper"), "CCB");
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Discarded")), Is.False);
            Finish(game, "Helper");
            var copy = game.Named(0, "Helper").Single();
            Assert.That((Stats(copy), copy.Effective.HasType("Beast"), copy.Effective.HasType("Phyrexian"), game.Player(0).Life), Is.EqualTo(((1, 1), true, true, 43)));
        }

        [Test]
        public void ActivatedSleeperThatCopiesNothingDies()
        {
            var game = new TestGame().Main();
            Kill(game, game.Put(1, Bear));
            var sleeper = game.Cast(0, Real("Activated Sleeper"), "CCB");
            Finish(game, "Copy nothing");
            Assert.That(sleeper.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void EtheriumHornSorcererReturnsOnlyFromTheBattlefield()
        {
            var game = new TestGame().Main();
            var sorcerer = game.Put(0, Real("Etherium-Horn Sorcerer"));
            game.GiveMana(0, "CUR");
            game.Use(0, sorcerer, "Return");
            Effects(game).Destroy(new[] { sorcerer.InstanceId });
            Finish(game);
            Assert.That(sorcerer.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase("me", 1)]
        [TestCase("planeswalker", 1)]
        [TestCase("both", 1)]
        [TestCase("other", 0)]
        public void EverWatchingThresholdDrawsOncePerOpponent(string who, int cards)
        {
            var game = new TestGame().Main(1);
            EmptyHand(game, 0);
            game.Put(0, Real("Ever-Watching Threshold"));
            var walker = game.Put(0, Planeswalker(5));
            game.Notice();
            var attackers = Enumerable.Range(0, 3).Select(_ => game.Put(1, Bear)).ToArray();
            game.Attack((attackers[0], who == "me" || who == "both" ? At(0) : who == "planeswalker" ? On(walker) : At(2)), (attackers[1], who == "both" ? On(walker) : At(2)), (attackers[2], who == "both" ? At(0) : At(3)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void QuestingDruidGrowsOnceForSeveralColors()
        {
            var game = new TestGame().Main();
            var druid = game.Put(0, Two("Questing Druid"));
            game.Resolve(0, Instant("You gain 1 life.", "{W}{U}{B}"), "WUB");
            Finish(game);
            game.Resolve(0, Instant("You gain 1 life.", "{G}"), "G");
            Finish(game);
            game.Resolve(0, Artifact("Stone", 1), "C");
            Finish(game);
            Assert.That(Counters(druid), Is.EqualTo(1));
        }

        [Test]
        public void QuestingDruidIsAnInstantOnlyAsAnAdventure()
        {
            var game = new TestGame().Main();
            var druid = game.PutOnTop(0, Two("Questing Druid"));
            game.Put(0, Enchantment("You may cast instant and sorcery spells from the top of your library."));
            game.GiveMana(0, "CCGR");
            game.AssertRejected(new CastSpell(0, druid.InstanceId), "");
            game.Submit(new CastSpell(0, druid.InstanceId, 1));
            var (second, first) = (game.PutOnTop(0, Instant("You gain 1 life.", "{0}")), game.PutOnTop(0, Forest));
            Finish(game);
            Assert.That((druid.Zone, first.Zone, second.Zone, druid.Effective.HasType("Creature")), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, true)));
            bool CanCast(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            Assert.That((CanCast(second), CanCast(druid)), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(CanCast(second), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(CanCast(second), Is.False);
        }

        [Test]
        public void InvasionOfGobakhanTaxesTheExiledCard()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            var (bear, forest) = (game.Put(1, Named("Cub", 1, 1), ZoneType.Hand), game.Put(1, Forest, ZoneType.Hand));
            game.Cast(0, Two("Invasion of Gobakhan"), "CW");
            Finish(game, "P1", "Cub");
            Assert.That((bear.Zone, forest.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "GC");
            game.AssertRejected(new CastSpell(1, bear.InstanceId), "");
            game.GiveMana(1, "C");
            game.Submit(new CastSpell(1, bear.InstanceId));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LightshieldArrayHelpsThoseWhoAreThere()
        {
            var game = new TestGame().Main();
            var battle = game.Put(0, Two("Invasion of Gobakhan"));
            Effects(game).Transform(battle.InstanceId);
            var (attacker, waiting) = (game.Put(0, Bear), game.Put(0, Bear));
            var land = game.Put(0, MockDecks.Card("Mutable Rock", "", "Land", "{0}: ~ becomes a 2/2 Elemental artifact creature until end of turn. It's still a land."));
            game.Attack((attacker, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((Counters(attacker), Counters(waiting)), Is.EqualTo((1, 0)));
            game.Use(0, battle, "Sacrifice");
            Finish(game);
            var late = game.Put(0, Bear);
            game.Use(0, land, "becomes");
            Finish(game);
            Assert.That(new[] { attacker, waiting, late, land }.Select(c => c.HasKeyword("Hexproof") && c.HasKeyword("Indestructible")), Is.EqualTo(new[] { true, true, false, false }));
        }

        [TestCase(1, false, 2, 1)]
        [TestCase(2, false, 3, 0)]
        [TestCase(2, true, 2, 1)]
        [TestCase(3, true, 3, 0)]
        public void AnthropologicalMissionKnowsItsLastCounters(int before, bool isGone, int counters, int discarded)
        {
            var game = new TestGame().Main();
            var mission = game.Put(0, Real("Anthropological Mission"));
            Effects(game).AddCounters(mission.InstanceId, "quest", before);
            var spell = game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Effects(game).CounterSpell(spell.InstanceId);
            if (isGone) Effects(game).Destroy(new[] { mission.InstanceId });
            var (hand, grave) = (game.Player(0).Hand.Count, game.Player(0).Graveyard.Count);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count - grave), Is.EqualTo((1 - discarded, discarded)));
            if (!isGone) Assert.That(mission.GetCounters("quest"), Is.EqualTo(counters));
        }

        [Test]
        public void KayaLetsEachOpponentScry()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var kaya = game.Put(0, Real("Kaya, Intangible Slayer"));
            game.Notice();
            game.Use(0, kaya, "draw two cards");
            game.PassAround();
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                asked.Add(game.State.DecisionPlayerId);
                game.Choose(0);
            }
            Assert.That((game.Player(0).Hand.Count, string.Join(",", asked)), Is.EqualTo((2, "1,2,3,1,2,3")));
        }

        [TestCase("creature", 1)]
        [TestCase("bestowed", 0)]
        [TestCase("enchantment", 1)]
        public void KayaCopiesWhatIsNoAura(string what, int copies)
        {
            var game = new TestGame().Main();
            var kaya = game.Put(0, Real("Kaya, Intangible Slayer"));
            game.Notice();
            CardInstance target;
            if (what == "bestowed")
            {
                target = game.Put(0, MockDecks.Card("Spirit Coat", "{G}", "Enchantment Creature — Beast", "Bestow {0}\nEnchanted creature gets +1/+1.", 3, 3), ZoneType.Hand);
                game.Submit(new CastSpell(0, target.InstanceId, target.PlayableFaces.Last(), new[] { On(game.Put(0, Bear)) }));
                Finish(game);
            }
            else target = game.Put(1, what == "creature" ? Named("Prey", 5, 5) : MockDecks.Card("Prey", "{4}", "Enchantment", "You have hexproof."));
            Assert.That((target.IsCreature, target.Zone), Is.EqualTo((what == "creature", ZoneType.Battlefield)));
            game.Use(0, kaya, "Exile target", On(target));
            Finish(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((target.Zone, tokens.Count), Is.EqualTo((ZoneType.Exile, copies)));
            if (copies == 0) return;
            var token = tokens.Single();
            Assert.That((token.Name, Stats(token), string.Join(",", token.Effective.Colors), token.HasKeyword("Flying"), token.Effective.HasType("Spirit"), token.IsCreature),
                Is.EqualTo(("Prey", (1, 1), "W", true, true, true)));
            Assert.That((token.Effective.HasType("Beast"), token.Effective.HasType("Enchantment")), Is.EqualTo((what == "creature", what == "enchantment")));
        }

        [TestCase("CCCCCCCCCC", 0, true)]
        [TestCase("CCCCCCCCC", 0, false)]
        [TestCase("WUBRG", 0, true)]
        [TestCase("WUBRCC", 0, true)]
        [TestCase("WUBRC", 0, false)]
        [TestCase("WUBRC", 1, true)]
        [TestCase("WUBR", 1, false)]
        [TestCase("CCCCCCCCC", 1, true)]
        public void ReaperKingCanBePaidInManyWays(string mana, int less, bool isEnough)
        {
            var game = new TestGame().Main();
            if (less > 0) game.Put(0, Enchantment($"Creature spells you cast cost {{{less}}} less to cast."));
            var king = game.Put(0, Real("Reaper King"), ZoneType.Hand);
            game.GiveMana(0, mana);
            if (!isEnough)
            {
                game.AssertRejected(new CastSpell(0, king.InstanceId), "");
                return;
            }
            game.Submit(new CastSpell(0, king.InstanceId));
            Finish(game);
            Assert.That((king.Zone, king.Effective.Colors.Count, king.ManaValue, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 5, 10, 0)));
        }

        [TestCase("stays", 37)]
        [TestCase("dies", 37)]
        [TestCase("removed", 40)]
        public void FathomFleetSwordjackHasToAttackOrBeGone(string what, int life)
        {
            var game = new TestGame().Main();
            var jack = game.Put(0, Real("Fathom Fleet Swordjack"));
            for (var i = 0; i < 3; i++) game.Put(0, Artifact("Part"));
            game.Attack((jack, At(2)));
            if (what == "dies") Effects(game).Destroy(new[] { jack.InstanceId });
            if (what == "removed") Effects(game).RemoveFromCombat(jack.InstanceId);
            Finish(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(life));
        }

        [Test]
        public void GodPharaohsGiftMakesAnOrdinaryZombie()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("God-Pharaoh's Gift"));
            game.Put(0, MockDecks.Creature("Helper", "{G}{W}", "Beast", 1, 1, "When ~ enters, you gain 3 life."), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, "Yes", "Helper", "Exile");
            var token = game.Named(0, "Helper").Single();
            Assert.That((Stats(token), string.Join(",", token.Effective.Colors), token.Effective.HasType("Zombie"), token.Effective.HasType("Beast"), token.HasKeyword("Haste"), game.Player(0).Life),
                Is.EqualTo(((4, 4), "B", true, false, true, 43)));
            var clone = game.Put(0, Bear);
            Effects(game).BecomeCopy(clone.InstanceId, token.FaceToCopy, Duration.Permanent);
            Assert.That((Stats(clone), string.Join(",", clone.Effective.Colors), clone.Effective.HasType("Zombie"), clone.HasKeyword("Haste")), Is.EqualTo(((4, 4), "B", true, false)));
        }

        [Test]
        public void BeardedAxeCountsEachPermanentOnce()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).Attach(game.Put(0, Real("Bearded Axe")).InstanceId, bear.InstanceId);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
            game.Put(0, Creature(1, 1, "", "Dwarf"));
            game.Put(0, MockDecks.Card("Living Cart", "{2}", "Artifact Creature — Dwarf Vehicle", "", 1, 1));
            game.Put(1, Creature(1, 1, "", "Dwarf"));
            var sword = game.Put(0, Equipment("Equip {1}"));
            Assert.That(Stats(bear), Is.EqualTo((6, 6)));
            Effects(game).Destroy(new[] { sword.InstanceId });
            Assert.That(Stats(bear), Is.EqualTo((5, 5)));
        }

        [Test]
        public void CreepyDollMayDestroyARegeneratedCreatureAgain()
        {
            var outcomes = new System.Collections.Generic.HashSet<(bool, ZoneType)>();
            for (var more = 0; more < 8; more++)
            {
                var game = new TestGame().Main();
                for (var i = 0; i < more; i++) game.State.Random.Next(4);
                var doll = game.Put(0, Real("Creepy Doll"));
                var troll = game.Put(1, MockDecks.Creature("Troll", "{G}", "Troll", 1, 1, "{0}: Regenerate ~."));
                game.Attack((doll, At(1)));
                GoTo(game, TurnStep.DeclareAttackers, 0);
                HandOver(game, 1);
                game.Use(1, troll, "Regenerate");
                Finish(game);
                while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
                game.Submit(new DeclareBlockers(1, new BlockDeclaration(troll.InstanceId, doll.InstanceId)));
                while (game.State.Stack.Count == 0) game.Pass();
                Assert.That((troll.Zone, troll.IsTapped, doll.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Battlefield)));
                Finish(game);
                outcomes.Add((troll.Zone == ZoneType.Graveyard, doll.Zone));
            }
            Assert.That(outcomes.Count, Is.EqualTo(2));
        }

        [Test]
        public void HavocFestivalsHalveOneAfterTheOther()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Havoc Festival"));
            game.Put(2, Real("Havoc Festival"));
            game.Put(0, Real("Tainted Remedy"));
            Effects(game).ChangeLife(1, -19);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(1).Life, Is.EqualTo(5), "21, 10, 5");
            var hand = game.Player(1).Hand.Count;
            game.Resolve(1, Instant("You gain 5 life. Draw a card.", "{0}"), "");
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count), Is.EqualTo((5, hand + 1)));
            game.Resolve(1, Instant("Your life total becomes 20.", "{0}"), "");
            Assert.That(game.Player(1).Life, Is.EqualTo(5));
            game.Resolve(1, Instant("Your life total becomes 2.", "{0}"), "");
            Assert.That(game.Player(1).Life, Is.EqualTo(2));
        }

        // ---- Places 9,019 to 9,101 ----

        [TestCase(6, 1)]
        [TestCase(5, 0)]
        public void GilanrasManaDrawsForABigSpell(int value, int cards)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var gilanra = game.Put(0, Real("Gilanra, Caller of Wirewood"));
            game.Submit(new TapForMana(0, gilanra.InstanceId, 0));
            game.GiveMana(0, new string('C', value - 1));
            var spell = game.Put(0, MockDecks.Card("Big One", "{X}{1}", "Artifact", ""), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, x: value - 1));
            if (cards == 1)
            {
                Assert.That(game.State.Stack.Count, Is.EqualTo(2));
                Effects(game).CounterSpell(spell.InstanceId);
            }
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void RushedRebirthFindsALesserCreature()
        {
            var game = new TestGame().Main();
            var target = game.Put(1, MockDecks.Creature("Hydra", "{X}{G}{G}", "Hydra", 3, 3));
            foreach (var (name, cost) in new[] { ("Three", "{3}"), ("Two", "{2}"), ("One", "{1}") }) game.PutOnTop(0, MockDecks.Creature(name, cost, "Beast", 1, 1));
            game.Resolve(0, Real("Rushed Rebirth"), "BG", On(target));
            Effects(game).Destroy(new[] { target.InstanceId });
            game.Notice();
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Two") || o.Contains("Three")), Is.False);
            Finish(game, "One");
            Assert.That(game.Named(0, "One").Single().IsTapped, Is.True);
        }

        [Test]
        public void PlagonCountsWideCreatures()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var wall = game.Put(0, Named("Wall", 0, 4));
            game.Put(0, Bear);
            var plagon = game.Cast(0, Real("Plagon, Lord of the Beach"), "CCU");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
            game.GiveMana(0, "W");
            game.Use(0, plagon, "assigns combat damage", On(wall));
            Finish(game);
            game.Attack((wall, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, wall.Power), Is.EqualTo((36, 0)));
        }

        [TestCase(1, "UU", true)]
        [TestCase(1, "U", false)]
        [TestCase(0, "UU", false)]
        public void GeyserDrakeHelpsInTurnsOfOthers(int turn, string mana, bool isEnough)
        {
            var game = new TestGame().Main(turn);
            game.Put(0, Real("Geyser Drake"));
            var spell = game.Put(0, Instant("You gain 5 life.", "{1}{U}{U}"), ZoneType.Hand);
            HandOver(game, 0);
            game.GiveMana(0, mana);
            if (isEnough) game.Submit(new CastSpell(0, spell.InstanceId));
            else game.AssertRejected(new CastSpell(0, spell.InstanceId), "");
        }

        [Test]
        public void SiegeBehemothAsksForEachCreature()
        {
            var game = new TestGame(options: new GameOptions()).Main();
            var (behemoth, one, two) = (game.Put(0, Real("Siege Behemoth")), game.Put(0, Named("One", 3, 3)), game.Put(0, Named("Two", 4, 4)));
            var walls = Enumerable.Range(0, 3).Select(_ => game.Put(1, Named("Wall", 0, 9))).ToArray();
            game.Attack((behemoth, At(1)), (one, At(1)), (two, At(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(walls[0].InstanceId, behemoth.InstanceId), new BlockDeclaration(walls[1].InstanceId, one.InstanceId), new BlockDeclaration(walls[2].InstanceId, two.InstanceId)));
            var questions = 0;
            for (var i = 0; i < 40 && game.State.Step != TurnStep.EndOfCombat; i++)
            {
                if (game.State.Decision != DecisionType.AssignDamage)
                {
                    game.Pass();
                    continue;
                }
                // Only the creature with 3 power goes through.
                questions++;
                var isOne = game.State.AssigningCardId == one.InstanceId;
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<AssignDamage>().First(a => a.Parts.Any(d => d.Target.PlayerId != null) == isOne));
            }
            Assert.That((questions, game.Player(1).Life, walls[0].DamageMarked, walls[1].DamageMarked, walls[2].DamageMarked), Is.EqualTo((3, 37, 7, 0, 4)));
        }

        [Test]
        public void SakashimasWillCopiesWhatIsPrinted()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, Named("Boss", 1, 1), isCommander: true);
            var token = game.State.GetCard(Effects(game).CreateTokens(0, Bear, 1, false).Single());
            var prey = game.Put(1, Named("Prey", 4, 4));
            Effects(game).AddCounters(prey.InstanceId, CounterType.PlusOnePlusOne, 2);
            var will = game.Put(0, Real("Sakashima's Will"), ZoneType.Hand);
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, will.InstanceId, targets: new[] { At(1) }, modes: new[] { 0, 1 }));
            Finish(game, "Prey");
            Assert.That((prey.ControllerId, Stats(prey), boss.Name, Stats(boss), token.Name, Stats(token), token.IsToken, boss.IsToken), Is.EqualTo((0, (6, 6), "Prey", (4, 4), "Prey", (4, 4), true, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((prey.ControllerId, boss.Name, token.Name), Is.EqualTo((0, "Boss", "Bear")));
        }

        [Test]
        public void SakashimasWillTurnsCreaturesIntoLands()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, MockDecks.Card("Mutable Rock", "", "Land", "{0}: ~ becomes a 2/2 Elemental artifact creature until end of turn. It's still a land."));
            var bear = game.Put(0, Bear);
            game.Use(0, land, "becomes");
            Finish(game);
            var will = game.Put(0, Real("Sakashima's Will"), ZoneType.Hand);
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, will.InstanceId, modes: new[] { 1 }));
            Finish(game, "Mutable");
            Assert.That((bear.Name, bear.IsCreature, bear.Effective.HasType("Land"), land.IsCreature), Is.EqualTo(("Mutable Rock", false, true, true)));
        }

        [TestCase("two", 2, 0)]
        [TestCase("one", 1, 1)]
        [TestCase("illegal", 0, 2)]
        public void ScroungingBandarMovesCounters(string what, int moved, int left)
        {
            var game = new TestGame().Main(3);
            var bandar = game.Cast(3, Bear, "GC");
            Finish(game);
            bandar = game.Put(0, Real("Scrounging Bandar"), ZoneType.Hand);
            foreach (var request in Effects(game).PutOntoBattlefield(bandar.InstanceId, 0, false)) Assert.Fail(request.Prompt);
            var other = game.Put(0, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Answer(game);
            if (what == "illegal") Effects(game).MoveCards(new[] { other.InstanceId }, ZoneType.Hand);
            Finish(game, what == "one" ? "1" : "2");
            Assert.That((Counters(other), Counters(bandar)), Is.EqualTo((moved, left)));
        }

        [Test]
        public void UniteTheCoalitionTakesAModeSeveralTimes()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var (bear, sword) = (game.Put(1, Bear), game.Put(1, Equipment("Equipped creature gets +1/+1.\nEquip {1}")));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Put(1, Enchantment("Whenever a creature leaves the battlefield, you gain 1 life.\nWhenever a creature enters, you gain 1 life."));
            var unite = game.Put(0, Real("Unite the Coalition"), ZoneType.Hand);
            game.GiveMana(0, "CCWUBRG");
            game.Submit(new CastSpell(0, unite.InstanceId, targets: new[] { On(bear), At(0), At(0), At(2), At(3) }, modes: new[] { 0, 1, 1, 3, 3 }));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(2).Life, game.Player(3).Life, bear.Zone, sword.Zone, game.Player(1).Life), Is.EqualTo((2, 38, 38, ZoneType.PhasedOut, ZoneType.PhasedOut, 40)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((bear.Zone, Counters(bear), sword.AttachedToId, Stats(bear), game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 1, (int?)bear.InstanceId, (4, 4), 40)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareAttackers), "It can attack at once.");
        }

        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void PawpatchRecruitTriggersOncePerTargetedCreature(bool isTwo, int counters)
        {
            var game = new TestGame().Main();
            var recruit = game.Put(0, Real("Pawpatch Recruit"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            HandOver(game, 1);
            if (isTwo) game.Cast(1, Instant("Tap two target creatures.", "{0}"), "", On(one), On(two));
            else
            {
                var spell = game.Put(1, Instant("Tap target creature.\nTarget creature can't block this turn.", "{0}"), ZoneType.Hand);
                game.Submit(new CastSpell(1, spell.InstanceId, targets: new[] { On(one), On(one) }));
            }
            Assert.That(one.IsTapped, Is.False);
            Finish(game, "Pawpatch");
            Assert.That((Counters(recruit), one.IsTapped), Is.EqualTo((counters, true)));
        }

        [Test]
        public void RangerOfEosTakesUpToTwoSmallCreatures()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.PutOnTop(0, MockDecks.Creature("Two", "{2}", "Beast", 1, 1));
            game.PutOnTop(0, MockDecks.Creature("Ones", "{X}{1}", "Beast", 1, 1));
            game.PutOnTop(0, MockDecks.Creature("One", "{1}", "Beast", 1, 1));
            game.Cast(0, Real("Ranger of Eos"), "CCCW");
            game.PassAround();
            game.PassAround();
            Finish(game, "Yes", "Search", "One");
            Assert.That(string.Join(",", game.Player(0).Hand.Select(c => c.Name).OrderBy(n => n)), Is.EqualTo("One,Ones"));
        }

        [TestCase("Kithkin Soldier", "W", true)]
        [TestCase("Kithkin Soldier", "", false)]
        [TestCase("Soldier", "WC", true)]
        [TestCase("Beast", "WC", false)]
        public void BallyrushBanneretHelpsOnce(string type, string mana, bool isEnough)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ballyrush Banneret"));
            var spell = game.Put(0, MockDecks.Creature("Recruit", type == "Kithkin Soldier" ? "{1}{W}" : "{2}{W}", type, 1, 1), ZoneType.Hand);
            game.GiveMana(0, mana);
            if (isEnough) game.Submit(new CastSpell(0, spell.InstanceId));
            else game.AssertRejected(new CastSpell(0, spell.InstanceId), "");
        }

        [TestCase("mine before", 1)]
        [TestCase("theirs before", 0)]
        [TestCase("mine in the end step", 0)]
        public void EssenceknitScholarLooksAtTheBeginningOfTheEndStep(string what, int triggers)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Essenceknit Scholar"));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            if (what == "mine before") Kill(game, mine);
            if (what == "theirs before") Kill(game, theirs);
            game.AdvanceTo(TurnStep.EndStep);
            if (what == "mine in the end step") Effects(game).Destroy(new[] { mine.InstanceId });
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(triggers));
        }

        [TestCase(true, 37, 3)]
        [TestCase(false, 40, 3)]
        public void FatefulShowdownCountsTheHandWithoutItself(bool isLegal, int life, int hand)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var cards = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear, ZoneType.Hand)).ToList();
            game.Cast(0, Real("Fateful Showdown"), "CCRR", At(1));
            if (!isLegal) game.Put(1, Enchantment("You have hexproof."));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count, cards.All(c => c.Zone == ZoneType.Hand)), Is.EqualTo((life, hand, !isLegal)));
        }

        [Test]
        public void SlithermuseDrawsTheDifference()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 2; i++) game.Put(0, Bear, ZoneType.Hand);
            EmptyHand(game, 2);
            for (var i = 0; i < 5; i++) game.Put(2, Bear, ZoneType.Hand);
            var muse = game.Put(0, Real("Slithermuse"));
            Effects(game).Destroy(new[] { muse.InstanceId });
            Finish(game, "P2");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(5));
            muse = game.Put(0, Real("Slithermuse"));
            Effects(game).Destroy(new[] { muse.InstanceId });
            Finish(game, "P2");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(5));
        }

        [TestCase("there", 35, 5)]
        [TestCase("gone", 35, 0)]
        [TestCase("no", 40, 0)]
        public void MadameNullUsesThePowerAtResolution(string what, int life, int counters)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Madame Null, Power Broker"));
            var bear = game.Cast(0, Bear, "CG");
            while (!(game.State.Stack.Count == 1 && bear.Zone == ZoneType.Battlefield)) game.Pass();
            Effects(game).AddCounters(bear.InstanceId, "+1/+0", 3);
            Assert.That(bear.Power, Is.EqualTo(5));
            if (what == "gone") Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game, what == "no" ? "Don't" : "Pay");
            Assert.That((game.Player(0).Life, Counters(bear)), Is.EqualTo((life, counters)));
        }

        [Test]
        public void PerilousForaysFindsLandsWithABasicType()
        {
            var game = new TestGame().Main();
            var forays = game.Put(0, Real("Perilous Forays"));
            game.PutOnTop(0, MockDecks.Card("Grim Tomb", "", "Land — Swamp Forest", ""));
            game.PutOnTop(0, MockDecks.Card("Plain Place", "", "Land", ""));
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "C");
            game.Use(0, forays, "Search");
            Answer(game);
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Plain Place")), Is.False);
            Finish(game, "Grim Tomb");
            Assert.That((game.Named(0, "Grim Tomb").Single().IsTapped, bear.Zone), Is.EqualTo((true, ZoneType.Graveyard)));
        }

        [Test]
        public void RobTheArchivesCopiesItselfOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you cast a spell, you gain 1 life."));
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            var rob = game.Put(0, Real("Rob the Archives"), ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.Submit(new CastSpell(0, rob.InstanceId, option: "Casualty"));
            Finish(game, "Sacrifice Bear", "Bear");
            Assert.That((game.Player(0).Exile.Count, game.Player(0).Life, bears.Count(b => b.Zone == ZoneType.Graveyard)), Is.EqualTo((4, 41, 1)));
        }

        [Test]
        public void LatticeLibraryCountsSpellsBeforeIt()
        {
            var game = new TestGame().Main();
            CastSpell Cast(CardInstance card, int x)
            {
                game.GiveMana(0, new string('C', x) + "GG");
                return new CastSpell(0, card.InstanceId, x: x);
            }
            var library = game.Put(0, Real("Lattice Library"), ZoneType.Hand);
            game.Submit(Cast(library, 3));
            Finish(game);
            Assert.That(string.Join(",", game.Named(0, "Fractal").Select(Counters)), Is.EqualTo("3"));
            game.Submit(Cast(game.Put(0, Sorcery("You gain X life.", "{X}{G}{G}"), ZoneType.Hand), 1));
            Finish(game);
            Assert.That(game.Named(0, "Fractal").Count, Is.EqualTo(1), "It was the second spell with {X}.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Submit(Cast(game.Put(0, Sorcery("You gain X life.", "{X}{G}{G}"), ZoneType.Hand), 1));
            Finish(game);
            Assert.That(string.Join(",", game.Named(0, "Fractal").Select(Counters)), Is.EqualTo("3,3"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ElementalMasteryExilesTheTokensAtTheNextEndStep(bool isLate)
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Named("Giant", 3, 3));
            Effects(game).Attach(game.Put(0, Real("Elemental Mastery")).InstanceId, giant.InstanceId);
            if (isLate) game.AdvanceTo(TurnStep.EndStep);
            game.Use(0, giant, "Create X");
            Finish(game);
            Assert.That((game.Named(0, "Elemental").Count, game.Named(0, "Elemental").All(c => c.HasKeyword("Haste") && Stats(c) == (1, 1))), Is.EqualTo((3, true)));
            Kill(game, giant);
            if (isLate)
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(3));
            }
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Elemental").Count, Is.Zero);
        }

        [Test]
        public void FrayingOmnipotenceHalvesForEverybodyAtOnce()
        {
            var game = new TestGame().Main();
            foreach (var player in Enumerable.Range(0, 4))
            {
                EmptyHand(game, player);
                for (var i = 0; i < 5; i++) game.Put(player, Bear, ZoneType.Hand);
                for (var i = 0; i < 5; i++) game.Put(player, Bear);
            }
            Effects(game).ChangeLife(1, -35);
            game.Cast(0, Real("Fraying Omnipotence"), "CCCCBB");
            game.PassAround();
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("20,2,20,20"));
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                if (asked.Count == 0 || asked[asked.Count - 1] != game.State.DecisionPlayerId) asked.Add(game.State.DecisionPlayerId);
                var isCards = asked.Count <= 4;
                Assert.That(game.State.Players.All(p => p.Hand.Count == (isCards ? 5 : 2) && p.Battlefield.Count == 5), Is.True, "Nothing happens before everybody has chosen.");
                game.Choose(0);
            }
            Assert.That(string.Join(",", asked), Is.EqualTo("0,1,2,3,0,1,2,3"));
            Assert.That(game.State.Players.All(p => p.Hand.Count == 2 && p.Battlefield.Count == 2), Is.True);
        }

        [TestCase(true, 38, 42)]
        [TestCase(false, 40, 40)]
        public void ArterialFlowNeedsOnlyAVampire(bool isVampire, int theirs, int mine)
        {
            var game = new TestGame().Main();
            game.Put(0, Named("Count", 1, 1, isVampire ? "Vampire" : "Bat"));
            EmptyHand(game, 1);
            var hand = game.Player(2).Hand.Count;
            game.Cast(0, Real("Arterial Flow"), "CBB");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).Life, game.Player(2).Hand.Count), Is.EqualTo((theirs, theirs, isVampire ? mine : 40, hand - 2)));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void HaliyaLooksAtTheCounterWhenDamageIsDealt(bool hasCounter, int cards)
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 2).Select(_ => game.Put(0, Bear)).ToArray();
            game.Put(0, Real("Haliya, Ascendant Cadet"));
            if (hasCounter) foreach (var bear in bears) Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            EmptyHand(game, 0);
            game.Attack((bears[0], At(1)), (bears[1], At(1)));
            GoTo(game, TurnStep.CombatDamage, 0);
            // A counter that comes now is too late.
            foreach (var bear in bears) Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void BladebrandNeedsItsTarget(bool isThere, int cards)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Bladebrand"), "CB", On(bear));
            if (!isThere) Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, bear.HasKeyword("Deathtouch")), Is.EqualTo((cards, isThere)));
        }

        [TestCase("tapped", true, true)]
        [TestCase("untapped", false, false)]
        [TestCase("untapped later", true, false)]
        [TestCase("dies tapped", true, true)]
        [TestCase("dies untapped", true, false)]
        public void CynicalLonerHasToBeTapped(string what, bool triggers, bool searches)
        {
            var game = new TestGame().Main();
            var loner = game.Put(0, Real("Cynical Loner"));
            game.PutOnTop(0, Bear);
            if (what != "untapped") Effects(game).SetTapped(loner.InstanceId, true);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.Stack.Count, Is.EqualTo(triggers ? 1 : 0));
            if (what == "untapped later" || what == "dies untapped") Effects(game).SetTapped(loner.InstanceId, false);
            if (what.StartsWith("dies")) Effects(game).Destroy(new[] { loner.InstanceId });
            Finish(game, "Yes", "Search", "Bear");
            Assert.That(game.Player(0).Graveyard.Any(c => c.Name == "Bear"), Is.EqualTo(searches));
        }

        [Test]
        public void SurvivalIsOnlyInTheSecondMainPhase()
        {
            var game = new TestGame().Main();
            var loner = game.Put(0, Real("Cynical Loner"));
            Effects(game).SetTapped(loner.InstanceId, true);
            game.Resolve(0, Sorcery("After this main phase, there is an additional combat phase followed by an additional main phase.", "{0}"), "");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "The additional main phase is the second one.");
            Finish(game);
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.Stack.Count, Is.Zero, "This is the third one.");
            // In the next turn it counts from the beginning again.
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).SetTapped(loner.InstanceId, true);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void BowerPassageStopsFliersOnly()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bower Passage"));
            var attacker = game.Put(0, Creature(2, 2, "Flying"));
            var ground = game.Put(0, Bear);
            var (flier, spider) = (game.Put(1, Creature(2, 2, "Flying")), game.Put(1, Creature(2, 2, "Reach")));
            game.Attack((attacker, At(1)), (ground, At(1)));
            GoTo(game, TurnStep.DeclareBlockers, 0);
            Assert.That(new[] { (flier, attacker), (flier, ground), (spider, attacker), (spider, ground) }.Select(p => ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(p.Item1.InstanceId, p.Item2.InstanceId)) == null),
                Is.EqualTo(new[] { false, false, true, true }));
        }

        [Test]
        public void BondersOrnamentDrawsOneCardPerPlayer()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1, 2 }) EmptyHand(game, player);
            var ornament = game.Put(0, Real("Bonder's Ornament"));
            game.Put(0, Real("Bonder's Ornament"));
            game.Put(1, Real("Bonder's Ornament"));
            game.GiveMana(0, "CCCC");
            game.Use(0, ornament, "Each player");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count, game.Player(2).Hand.Count), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void RibbonsIsCastFromTheGraveyardAndExiled()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var cut = game.Put(0, Two("Cut"), ZoneType.Hand);
            Assert.That(cut.ManaValue, Is.EqualTo(4));
            game.GiveMana(0, "CRCCCBB");
            game.AssertRejected(new CastSpell(0, cut.InstanceId, 1, x: 1), "");
            game.Submit(new CastSpell(0, cut.InstanceId, targets: new[] { On(bear) }));
            Finish(game);
            Assert.That((cut.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            game.AssertRejected(new CastSpell(0, cut.InstanceId, targets: new[] { On(game.Put(1, Bear)) }), "");
            game.Submit(new CastSpell(0, cut.InstanceId, 1, x: 3));
            Assert.That(cut.Zone, Is.EqualTo(ZoneType.Stack));
            Finish(game);
            Assert.That((cut.Zone, string.Join(",", game.State.Players.Select(p => p.Life))), Is.EqualTo((ZoneType.Exile, "40,37,37,37")));
        }

        [Test]
        public void ExtinctionEventAsksOnlyWhenItResolves()
        {
            var game = new TestGame().Main();
            var (odd, even, token) = (game.Put(1, Named("Odd", 1, 1)), game.Put(1, Bear), game.State.GetCard(Effects(game).CreateTokens(1, MockDecks.Card("Goblin", "", "Token Creature — Goblin", "", 1, 1), 1, false).Single()));
            game.Cast(0, Real("Extinction Event"), "CCCB");
            Assert.That(game.State.PendingChoice, Is.Null);
            Finish(game, "Even");
            Assert.That((odd.Zone, even.Zone, token.Zone == ZoneType.Battlefield), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile, false)));
        }

        [TestCase(0, 3, true)]
        [TestCase(2, 1, true)]
        [TestCase(3, 0, false)]
        [TestCase(5, 0, false)]
        [TestCase(-1, 3, true)]
        public void SlumberingTrudgeSleepsUntilXIsThree(int x, int counters, bool isTapped)
        {
            var game = new TestGame().Main();
            var trudge = game.Put(0, Real("Slumbering Trudge"), ZoneType.Hand);
            if (x < 0) foreach (var request in Effects(game).PutOntoBattlefield(trudge.InstanceId, 0, false)) Assert.Fail(request.Prompt);
            else
            {
                game.GiveMana(0, "G" + new string('C', x));
                game.Submit(new CastSpell(0, trudge.InstanceId, x: x));
                Finish(game);
            }
            Assert.That((trudge.Zone, trudge.GetCounters("stun"), trudge.IsTapped), Is.EqualTo((ZoneType.Battlefield, counters, isTapped)));
        }

        [Test]
        public void HeroesHangoutLetsYouPlayOneOfTwo()
        {
            var game = new TestGame().Main();
            var (second, first) = (game.PutOnTop(0, Instant("You gain 1 life.", "{0}")), game.PutOnTop(0, Instant("You gain 2 life.", "{0}")));
            var hangout = game.Put(0, Real("Heroes' Hangout"), ZoneType.Hand);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, hangout.InstanceId, modes: new[] { 0 }));
            Finish(game, "1 life");
            bool CanCast(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            Assert.That((first.Zone, second.Zone, CanCast(first), CanCast(second)), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, false, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(CanCast(second), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            HandOver(game, 0);
            Assert.That((CanCast(second), second.Zone), Is.EqualTo((false, ZoneType.Exile)));
        }

        [TestCase(true, 2)]
        [TestCase(false, 0)]
        public void TraitorousGreedNeedsItsTarget(bool isThere, int mana)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Effects(game).SetTapped(bear.InstanceId, true);
            game.Cast(0, Real("Traitorous Greed"), "CCCR", On(bear));
            if (!isThere) Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Hand);
            Finish(game, "blue");
            Assert.That((game.Player(0).ManaPool.Total, bear.ControllerId == 0 && !bear.IsTapped && bear.HasKeyword("Haste")), Is.EqualTo((mana, isThere)));
        }

        [Test]
        public void RelicGolemStaysInCombat()
        {
            var game = new TestGame().Main();
            var golem = game.Put(0, Real("Relic Golem"));
            var cards = Enumerable.Range(0, 8).Select(_ => game.Put(1, Forest, ZoneType.Graveyard).InstanceId).ToList();
            game.Attack((golem, At(2)));
            Effects(game).MoveCards(cards, ZoneType.Exile);
            Finish(game);
            Assert.That(IsAttacking(game, golem), Is.True);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).Life, Is.EqualTo(34));
        }

        [Test]
        public void CurseOfShakenFaithCountsSpellsBeforeIt()
        {
            var game = new TestGame().Main(1);
            game.Resolve(1, Instant("You gain 1 life.", "{0}"), "");
            Effects(game).AttachToPlayer(game.Put(0, Real("Curse of Shaken Faith")).InstanceId, 1);
            game.Resolve(1, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            GoTo(game, TurnStep.PrecombatMain, 2);
            HandOver(game, 1);
            game.Resolve(1, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
            HandOver(game, 1);
            var spell = game.Cast(1, Instant("You gain 1 life.", "{0}"), "");
            game.Resolve(1, Instant("Copy target instant or sorcery spell.", "{0}"), "", On(spell));
            Finish(game);
            // The second and the third spell, and the copy: 6 damage. Three times 1 life.
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void KolvoriDiesWhenTheLegendsLeave()
        {
            var game = new TestGame().Main();
            var kolvori = game.Put(0, Two("Kolvori, God of Kinship"));
            var others = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Card("Legend " + i, "{1}", "Legendary Creature — Human", "", 1, 1))).ToArray();
            Assert.That((Stats(kolvori), kolvori.HasKeyword("Vigilance")), Is.EqualTo(((6, 6), true)));
            game.Resolve(0, Instant("~ deals 4 damage to target creature.", "{0}"), "", On(kolvori));
            Assert.That(kolvori.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, others[0]);
            Assert.That(kolvori.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TheRinghartCrestWithoutAChoiceStillPaysForLegends()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Two("Kolvori, God of Kinship"), ZoneType.Hand);
            game.GiveMana(0, "CG");
            game.Submit(new CastSpell(0, card.InstanceId, 1));
            Finish(game, "Goblin");
            var crest = game.Put(0, Artifact("Statue"));
            Effects(game).BecomeCopy(crest.InstanceId, card.FaceToCopy, Duration.Permanent);
            Assert.That((crest.Name, crest.ChosenType, card.ChosenType), Is.EqualTo(("The Ringhart Crest", (string)null, "Goblin")));
            Effects(game).Destroy(new[] { card.InstanceId });
            game.Submit(new TapForMana(0, crest.InstanceId, 0));
            var (goblin, legend) = (game.Put(0, MockDecks.Creature("Raider", "{G}", "Goblin", 1, 1), ZoneType.Hand), game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Human", "", 1, 1), ZoneType.Hand));
            game.AssertRejected(new CastSpell(0, goblin.InstanceId), "");
            game.Submit(new CastSpell(0, legend.InstanceId));
            Finish(game);
            Assert.That(legend.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ArgentDaisCountsAttacksOfEverybody()
        {
            var game = new TestGame().Main(1);
            var dais = game.Put(0, Real("Argent Dais"));
            var (one, two) = (game.Put(1, Bear), game.Put(1, Bear));
            game.Attack((one, At(2)), (two, At(3)));
            Finish(game);
            Assert.That(dais.GetCounters("oil"), Is.EqualTo(1));
        }

        [TestCase(true, 2)]
        [TestCase(false, 0)]
        public void ArgentDaisDrawsOnlyWithItsTarget(bool isThere, int cards)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            var (dais, bear) = (game.Put(0, Real("Argent Dais")), game.Put(1, Bear));
            Effects(game).AddCounters(dais.InstanceId, "oil", 2);
            game.GiveMana(0, "CC");
            game.Use(0, dais, "Exile another", On(bear));
            if (!isThere) Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            Assert.That((game.Player(1).Hand.Count, bear.Zone), Is.EqualTo((cards, isThere ? ZoneType.Exile : ZoneType.Graveyard)));
        }

        [Test]
        public void JourneyToNowhereMayExileForever()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var journey = game.Cast(0, Real("Journey to Nowhere"), "CW");
            game.PassAround();
            Answer(game, "Bear");
            Effects(game).Destroy(new[] { journey.InstanceId });
            Finish(game);
            Assert.That((bear.Zone, journey.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void ChandraFlamecallerCountsMadCards()
        {
            var game = new TestGame().Main();
            var chandra = game.Put(0, Real("Chandra, Flamecaller"));
            game.Notice();
            EmptyHand(game, 0);
            game.Put(0, Bear, ZoneType.Hand);
            game.Put(0, Creature(1, 1, "Madness {5}"), ZoneType.Hand);
            game.Use(0, chandra, "Discard all");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
        }

        [Test]
        public void ChandraFlamecallerDrawsOneWithAnEmptyHand()
        {
            var game = new TestGame().Main();
            var chandra = game.Put(0, Real("Chandra, Flamecaller"));
            game.Notice();
            EmptyHand(game, 0);
            game.Use(0, chandra, "Discard all");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [TestCase(false, 2)]
        [TestCase(true, 1)]
        public void TitheCountsLandsWhenItResolves(bool isLost, int found)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 2; i++) game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.Put(0, Forest);
            var lands = Enumerable.Range(0, 2).Select(_ => game.Put(1, Forest)).ToArray();
            game.Cast(0, Real("Tithe"), "W", At(1));
            if (isLost) Effects(game).Destroy(new[] { lands[0].InstanceId });
            Finish(game, "Yes", "Search", "Plains");
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Plains"), Is.EqualTo(found));
        }

        [TestCase(40, false, false)]
        [TestCase(20, false, true)]
        [TestCase(20, true, false)]
        public void CecilHasToSurviveToTurn(int life, bool dies, bool isTurned)
        {
            var game = new TestGame().Main();
            var cecil = game.Put(0, Two("Cecil, Dark Knight"));
            Effects(game).ChangeLife(0, life - 40);
            var blocker = game.Put(1, Named("Blocker", dies ? 5 : 1, 5));
            game.Fight(cecil, At(1), blocker);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(0).Life, cecil.Name == "Cecil, Redeemed Paladin", cecil.Zone, cecil.IsTapped, blocker.Zone),
                Is.EqualTo((life - 2, isTurned, dies ? ZoneType.Graveyard : ZoneType.Battlefield, !dies && !isTurned, ZoneType.Graveyard)));
        }

        [TestCase("plain", false)]
        [TestCase("enchanted", true)]
        [TestCase("enchantment", true)]
        public void KarametrasBlessingLooksOnce(string what, bool isSafe)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, what == "enchantment" ? MockDecks.Card("Nymph", "{G}", "Enchantment Creature — Nymph", "", 2, 2) : Bear);
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +0/+0."));
            if (what == "enchanted") Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            game.Resolve(0, Real("Karametra's Blessing"), "W", On(bear));
            Assert.That((Stats(bear), bear.HasKeyword("Hexproof"), bear.HasKeyword("Indestructible")), Is.EqualTo(((4, 4), isSafe, isSafe)));
            if (what == "enchanted") Effects(game).Destroy(new[] { aura.InstanceId });
            else Effects(game).Attach(game.Put(0, Aura("Enchant creature\nEnchanted creature gets +0/+0.")).InstanceId, bear.InstanceId);
            Assert.That(bear.HasKeyword("Hexproof"), Is.EqualTo(isSafe));
        }

        [Test]
        public void RowanScionOfWarCountsLostLifeOnce()
        {
            var game = new TestGame().Main();
            var rowan = game.Put(0, Real("Rowan, Scion of War"));
            game.Resolve(0, Sorcery("You lose 3 life.", "{0}"), "");
            game.Resolve(0, Sorcery("You gain 3 life.", "{0}"), "");
            game.Use(0, rowan, "Spells you cast");
            Finish(game);
            game.Resolve(0, Sorcery("You lose 3 life.", "{0}"), "");
            var (black, green) = (game.Put(0, Sorcery("You gain 1 life.", "{5}{B}{B}"), ZoneType.Hand), game.Put(0, Sorcery("You gain 1 life.", "{5}{G}"), ZoneType.Hand));
            game.GiveMana(0, "CBB");
            game.AssertRejected(new CastSpell(0, black.InstanceId), "");
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, green.InstanceId), "");
            game.Submit(new CastSpell(0, black.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void ArchelosDecidesHowOthersEnter()
        {
            var game = new TestGame().Main();
            var archelos = game.Put(0, Real("Archelos, Lagoon Mystic"));
            CardInstance Enter(int player, CardDefinition card, bool isTapped = false)
            {
                var one = game.Put(player, card, ZoneType.Hand);
                foreach (var request in Effects(game).PutOntoBattlefield(one.InstanceId, player, isTapped)) Assert.Fail(request.Prompt);
                return one;
            }
            var guild = MockDecks.Card("Guildgate", "", "Land — Gate", "This land enters tapped.\n{T}: Add {G}.");
            Assert.That((Enter(0, guild).IsTapped, Enter(1, guild).IsTapped, Enter(1, Bear, true).IsTapped), Is.EqualTo((false, false, false)));
            Effects(game).SetTapped(archelos.InstanceId, true);
            Assert.That((Enter(0, Forest).IsTapped, Enter(1, Bear).IsTapped), Is.EqualTo((true, true)));
        }

        [Test]
        public void ArchelosDoesNotSeeWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Archelos, Lagoon Mystic"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield tapped.", "{0}"), "");
            Assert.That((game.Named(0, "Archelos, Lagoon Mystic").Single().IsTapped, game.Named(0, "Bear").Single().IsTapped), Is.EqualTo((true, true)));
        }

        [TestCase("cast", ZoneType.Exile, 47)]
        [TestCase("countered", ZoneType.Exile, 40)]
        [TestCase("declined", ZoneType.Graveyard, 40)]
        public void GoblinDarkDwellersCastsWhileItResolves(string what, ZoneType zone, int life)
        {
            var game = new TestGame().Main();
            var gift = game.Put(0, Sorcery("You gain 7 life.\nYou gain X life.", "{X}{3}"), ZoneType.Graveyard);
            game.Put(0, Sorcery("You gain 7 life.", "{4}"), ZoneType.Graveyard);
            game.Cast(0, Real("Goblin Dark-Dwellers"), "CCCRR");
            game.PassAround();
            Answer(game);
            game.PassAround();
            Answer(game, what == "declined" ? "nothing" : "Cast");
            Assert.That(gift.Zone, Is.EqualTo(what == "declined" ? ZoneType.Graveyard : ZoneType.Stack));
            if (what == "countered") Effects(game).CounterSpell(gift.InstanceId);
            Finish(game);
            Assert.That((gift.Zone, game.Player(0).Life), Is.EqualTo((zone, life)));
        }

        [Test]
        public void AlphaStatusCountsEachCreatureOnce()
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Creature(1, 1, "", "Elf Warrior"));
            Effects(game).Attach(game.Put(0, Real("Alpha Status")).InstanceId, hero.InstanceId);
            Assert.That(Stats(hero), Is.EqualTo((1, 1)));
            game.Put(1, Creature(1, 1, "", "Elf Warrior"));
            game.Put(2, Creature(1, 1, "", "Human Warrior"));
            game.Put(0, Bear);
            Assert.That(Stats(hero), Is.EqualTo((5, 5)));
        }

        [Test]
        public void SwordOfKaldraExilesWhatItHurts()
        {
            var game = new TestGame().Main();
            var (bear, wall) = (game.Put(0, Bear), game.Put(1, Named("Wall", 0, 20)));
            Effects(game).Attach(game.Put(0, Real("Sword of Kaldra")).InstanceId, bear.InstanceId);
            game.Resolve(0, Instant("Target creature you control deals damage equal to its power to target creature you don't control.", "{0}"), "", On(bear), On(wall));
            Finish(game);
            Assert.That((wall.Zone, Stats(bear)), Is.EqualTo((ZoneType.Exile, (7, 7))));
        }

        // ---------------------------------------------------------------- Everybody chooses before anything happens (101.4, 608.2e)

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

        [TestCase("Fraying Omnipotence", "CCCCBB")]
        [TestCase("Pox Plague", "BBBBB")]
        [TestCase("Pox", "BBB")]
        public void SacrificedCreaturesOfSeveralPlayersSeeEachOther(string name, string mana)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++) EmptyHand(game, i);
            game.Put(0, Creature(1, 1, "Whenever a creature dies, you gain 100 life."));
            for (var i = 1; i < 4; i++) game.Put(i, Bear);
            // Half of one permanent is nothing when it is rounded down.
            if (name == "Pox Plague") for (var i = 0; i < 4; i++) game.Put(i, Named("Second", 1, 1));
            game.Cast(0, Real(name), mana);
            Finish(game, "Creature", "Bear");
            Assert.That(game.Player(0).Life / 100, Is.EqualTo(4));
        }

        [Test]
        public void VeteranExplorerLetsLandsEnterTogether()
        {
            var game = new TestGame().Main(1);
            for (var i = 0; i < 4; i++) game.PutOnTop(i, MockDecks.BasicLand('W'));
            var explorer = game.Put(0, Real("Veteran Explorer"));
            Effects(game).Destroy(new[] { explorer.InstanceId });
            game.Notice();
            game.PassAround();
            Assert.That(AnswerFirst(game, () => !game.State.Battlefield.Any(), "Yes", "Plains", "Forest"), Is.EqualTo("1,2,3,0"),
                "The player whose turn it is searches their library (or chooses not to), then each other player in turn order does the same.");
            Assert.That(game.State.Players.All(p => string.Join(",", p.Battlefield.Select(c => c.Name).OrderBy(n => n)) == "Forest,Plains"), Is.True);
        }

        [Test]
        public void CollectiveVoyageLetsLandsEnterTogether()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++) game.PutOnTop(i, MockDecks.BasicLand('W'));
            game.GiveMana(0, "CC");
            game.Cast(0, Real("Collective Voyage"), "G");
            game.PassAround();
            while (game.State.PendingChoice != null && !game.Options.Any(o => o.Contains("Plains")))
            {
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o == "Pay 2" || o == "Pay {2}")));
            }
            Assert.That(AnswerFirst(game, () => !game.State.Battlefield.Any(), "Plains", "Forest"), Is.EqualTo("0,1,2,3"));
            Assert.That(game.State.Players.All(p => p.Battlefield.Count == 2 && p.Battlefield.All(c => c.IsTapped && c.ControllerId == p.PlayerId)), Is.True);
        }

        [Test]
        public void MogLetsEverybodyDiscardTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mog, Moogle Warrior"));
            for (var i = 0; i < 4; i++) EmptyHand(game, i);
            for (var i = 0; i < 3; i++) foreach (var card in new[] { Bear, Forest }) game.Put(i, card, ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.PassAround();
            var asked = AnswerFirst(game, () => game.State.Players.All(p => p.Graveyard.Count == 0), "Yes", "Bear");
            Assert.That((asked, string.Join(",", game.State.Players.Select(p => $"{p.Hand.Count}/{p.Graveyard.Count}")), game.Named(0, "Moogle").Count()), Is.EqualTo(("0,1,2,0,1,2", "2/1,2/1,2/1,0/0", 1)));
        }

        [Test]
        public void DesecrationDemonLetsEverybodySacrificeTogether()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Desecration Demon"));
            var witness = game.Put(1, Creature(1, 1, "Whenever a creature dies, you gain 1 life."));
            var (one, two) = (game.Put(2, Bear), game.Put(2, Bear));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.PassAround();
            var asked = AnswerFirst(game, () => witness.Zone == ZoneType.Battlefield && !demon.IsTapped, "Sacrifice");
            Finish(game);
            Assert.That((asked, witness.Zone, new[] { one, two }.Count(c => c.Zone == ZoneType.Graveyard), game.Player(1).Life), Is.EqualTo(("1,2", ZoneType.Graveyard, 1, 42)), "Both leave at the same time, so both are seen.");
            Assert.That((demon.IsTapped, Counters(demon)), Is.EqualTo((true, 1)));
        }

        [Test]
        public void TemptWithDiscoveryLetsLandsOfOpponentsEnterTogether()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++) game.PutOnTop(i, MockDecks.BasicLand('W'));
            game.Cast(0, Real("Tempt with Discovery"), "CCCG");
            game.PassAround();
            while (game.State.DecisionPlayerId == 0) game.Choose(0);
            Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(1));
            while (game.Options.Any(o => o == "Search")) game.Choose(game.State.DecisionPlayerId == 2 ? 1 : 0);
            var before = game.State.Battlefield.Count();
            while (game.State.DecisionPlayerId != 0)
            {
                Assert.That(game.State.Battlefield.Count(), Is.EqualTo(before));
                game.Choose(0);
            }
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Battlefield.Count)), Is.EqualTo("3,1,0,1"));
        }

        // ---------------------------------------------------------------- Attackers, parties and events that are counted

        [TestCase("", 43)]
        [TestCase("one less", 42)]
        [TestCase("roc dies", 42)]
        public void WingmateRocCountsAttackersAtResolution(string what, int life)
        {
            var game = new TestGame().Main();
            var (roc, one, two) = (game.Put(0, Real("Wingmate Roc")), game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((roc, At(1)), (one, At(1)), (two, At(2)));
            if (what == "one less") Effects(game).RemoveFromCombat(one.InstanceId);
            if (what == "roc dies") Effects(game).Destroy(new[] { roc.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(life));
        }

        [Test]
        public void HeroOfPrecinctOneDoesNotWaitForTheSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Hero of Precinct One"));
            var spell = game.Cast(0, Sorcery("You gain 5 life.", "{R}{W}"), "RW");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((game.Named(0, "Human").Count, game.Player(0).Life), Is.EqualTo((1, 40)));
            game.Cast(0, Sorcery("You gain 5 life.", "{W}"), "W");
            Finish(game);
            Assert.That((game.Named(0, "Human").Count, game.Player(0).Life), Is.EqualTo((1, 45)));
        }

        [TestCase("Cleric;Rogue;Warrior", 37)]
        [TestCase("Cleric;Rogue", 39)]
        [TestCase("Cleric Rogue;Cleric Rogue;Warrior", 37)]
        [TestCase("Cleric Rogue Warrior", 39)]
        [TestCase("Wizard Cleric;Wizard Rogue;Warrior", 37)]
        [TestCase("Wizard;Rogue Warrior;Warrior", 39)]
        public void TheDestinedBlackMageNeedsFourCreatures(string others, int life)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Destined Black Mage"));
            foreach (var types in others.Split(';')) game.Put(0, Named("Friend", 1, 1, types));
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(3).Life), Is.EqualTo((life, life)));
        }

        [Test]
        public void TheDestinedWhiteMageCountsEachGainOnce()
        {
            var game = new TestGame().Main();
            var mage = game.Put(0, Real("The Destined White Mage"));
            game.Cast(0, Instant("You gain 3 life.", "{0}"), "");
            Finish(game);
            Assert.That(Counters(mage), Is.EqualTo(1));
            // Two creatures with lifelink are two events.
            var other = game.Put(0, Creature(2, 2, "Lifelink"));
            game.Attack((mage, At(1)), (other, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(Counters(mage) + Counters(other), Is.EqualTo(3));
            foreach (var types in new[] { "Wizard", "Rogue", "Warrior" }) game.Put(0, Named("Friend", 1, 1, types));
            var before = Counters(mage);
            game.Cast(0, Instant("You gain 3 life.", "{0}"), "");
            Finish(game, "Destined");
            Assert.That(Counters(mage), Is.EqualTo(before + 3));
        }

        [TestCase("{4}{R}", "RCCCC", true, 37)]
        [TestCase("{3}{R}", "RCCC", false, 39)]
        [TestCase("{X}{R}", "RCCCC", false, 37)]
        public void ThunderdrumSoloistAsksWhatWasSpent(string cost, string mana, bool isCountered, int life)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thunderdrum Soloist"));
            var spell = game.Put(0, Sorcery(cost.Contains("X") ? "You gain X life." : "You gain 1 life.", cost), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(cost.Contains("X") ? new CastSpell(0, spell.InstanceId, x: 4) : new CastSpell(0, spell.InstanceId));
            if (isCountered) Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(3).Life), Is.EqualTo((life, life)));
        }

        [Test]
        public void ThwartTheGraveNeedsAPartyTypeOnlyForTheSecond()
        {
            var game = new TestGame().Main();
            foreach (var types in new[] { "Cleric Rogue", "Rogue" }) game.Put(0, Named("Friend", 1, 1, types));
            var (bear, warrior) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Named("Hero", 1, 1, "Warrior"), ZoneType.Graveyard));
            var spell = game.Put(0, Real("Thwart the Grave"), ZoneType.Hand);
            game.GiveMana(0, "CCBB");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { On(warrior), On(bear) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear), On(warrior) }));
            Finish(game);
            Assert.That((bear.Zone, warrior.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0)));
        }

        [TestCase("none", true, false)]
        [TestCase("target", true, true)]
        [TestCase("illegal", false, false)]
        public void SlimefootAndSqueeNeedTheirTarget(string what, bool isBack, bool isBearBack)
        {
            var game = new TestGame().Main();
            var slimefoot = game.Put(0, Real("Slimefoot and Squee"), ZoneType.Graveyard);
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, MockDecks.Creature("Saproling", "", "Saproling", 1, 1));
            game.GiveMana(0, "CBRG");
            game.Use(0, slimefoot, "Return", what == "none" ? new GameTarget[0] : new[] { On(bear) });
            Answer(game, "No target");
            if (what == "illegal") Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((slimefoot.Zone == ZoneType.Battlefield, bear.Zone == ZoneType.Battlefield, game.Named(0, "Saproling").Count), Is.EqualTo((isBack, isBearBack, isBack ? 1 : 0)));
        }

        [Test]
        public void DrakeHavenSeesACycledCardOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Drake Haven"));
            var card = game.Put(0, Sorcery("You gain 1 life.\nCycling {1}", "{5}"), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Use(0, card, "Cycling");
            Answer(game);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Finish(game, "Pay");
            Assert.That((game.Named(0, "Drake").Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 2)));
        }

        // ---------------------------------------------------------------- Runes, bestow and copies

        [Test]
        public void RuneOfMortalityWaitsUntilAVehicleIsACreature()
        {
            var game = new TestGame().Main();
            var cart = game.Put(0, MockDecks.Card("Cart", "{2}", "Artifact — Vehicle", "Crew 1", 3, 3));
            game.Put(0, Bear);
            var hand = game.Player(0).Hand.Count;
            var rune = game.Cast(0, Real("Rune of Mortality"), "CB", On(cart));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, rune.AttachedToId, cart.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((hand + 1, (int?)cart.InstanceId, false)));
            game.Use(0, cart, "Crew");
            Finish(game);
            Assert.That((cart.IsCreature, cart.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((true, true)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RuneOfMortalityHelpsWhoeverIsEquipped(bool isGone)
        {
            var game = new TestGame().Main();
            var (sword, bear) = (game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}")), game.Put(0, Bear));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            var hand = game.Player(0).Hand.Count;
            var rune = game.Cast(0, Real("Rune of Mortality"), "CB", On(sword));
            if (isGone) Effects(game).Destroy(new[] { sword.InstanceId });
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, rune.Zone, bear.HasKeyword(Keyword.Deathtouch), sword.HasKeyword(Keyword.Deathtouch)),
                Is.EqualTo((isGone ? hand : hand + 1, isGone ? ZoneType.Graveyard : ZoneType.Battlefield, !isGone, false)));
        }

        [Test]
        public void HeartwoodCrafterPaysForItsOwnSpell()
        {
            var game = new TestGame().Main();
            var crafter = game.Cast(0, Two("Heartwood Crafter"), "G");
            Finish(game);
            var copies = game.State.Players.SelectMany(p => p.Exile).ToList();
            Assert.That((crafter.IsCreature, copies.Count, copies.FirstOrDefault()?.Name), Is.EqualTo((true, 1, "Soul Tether")));
            crafter.SummoningSickness = false;
            game.Submit(new TapForMana(0, crafter.InstanceId, 0));
            var other = game.Put(0, Artifact("Stone"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, other.InstanceId), "");
            game.GiveMana(0, "CR");
            game.Submit(new CastSpell(0, copies[0].InstanceId, copies[0].PlayableFaces.Last()));
            Finish(game);
            var token = game.Named(0, "Heartwood").Single();
            Assert.That((token.Effective.HasType("Artifact"), token.Effective.HasType("Heartwood"), string.Join("", token.Effective.Colors.Select(c => c.ToString()).OrderBy(c => c))), Is.EqualTo((true, true, "GR")));
            Assert.That(game.State.Players.SelectMany(p => p.Exile), Is.Empty);
        }

        [TestCase("host", 1)]
        [TestCase("aura", 1)]
        [TestCase("both", 2)]
        public void IndebtedSpiritHasAfterlifeAsAnAuraToo(string what, int spirits)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var spirit = game.Put(0, Real("Indebted Spirit"), ZoneType.Hand);
            game.GiveMana(0, "CCW");
            game.Submit(new CastSpell(0, spirit.InstanceId, spirit.PlayableFaces.Last(), new[] { On(bear) }));
            Finish(game);
            Assert.That((Stats(bear), spirit.IsCreature), Is.EqualTo(((3, 3), false)));
            Kill(game, what == "host" ? new[] { bear } : what == "aura" ? new[] { spirit } : new[] { bear, spirit });
            Assert.That((game.Named(0, "Spirit").Count, spirit.Zone == ZoneType.Battlefield && spirit.IsCreature), Is.EqualTo((spirits, what == "host")));
        }

        [TestCase("creature")]
        [TestCase("land")]
        [TestCase("both")]
        public void TheFloodOfMarsCopiesItselfOntoCreatures(string what)
        {
            var game = new TestGame().Main();
            var flood = game.Put(0, Real("The Flood of Mars"));
            var card = game.Put(1, what == "creature" ? Bear : what == "land" ? Forest : MockDecks.Card("Arbor", "", "Land Creature — Forest Dryad", "", 1, 1));
            game.Attack((flood, At(1)));
            Finish(game, card.Name);
            Assert.That((card.GetCounters("flood"), card.Name, card.Effective.HasType("Island"), card.Effective.HasType("Land")),
                Is.EqualTo((1, what == "land" ? "Forest" : "The Flood of Mars", what == "land", what == "land")));
        }

        [TestCase("counter", 1)]
        [TestCase("set", 0)]
        [TestCase("own bonus", 1)]
        [TestCase("none", 0)]
        public void BairdLooksAtBasePower(string what, int soldiers)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Baird, Argivian Recruiter"));
            var one = game.Put(0, what == "own bonus" ? Creature(0, 0, "~ gets +1/+1 for each creature you control.") : Bear);
            if (what == "counter") Effects(game).AddCounters(one.InstanceId, CounterType.PlusOnePlusOne, 1);
            if (what == "set") game.Resolve(0, Instant("Target creature has base power and toughness 5/5 until end of turn.", "{0}"), "", On(one));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(soldiers));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MasterfulReplicationCopiesWhatIsPrinted(bool isEquipment)
        {
            var game = new TestGame().Main();
            var original = game.Put(0, isEquipment ? Equipment("Equipped creature gets +3/+3.\nEquip {1}") : MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            Effects(game).AddCounters(original.InstanceId, CounterType.PlusOnePlusOne, 2);
            var (sword, bear) = (game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}")), game.Put(0, Bear));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            var spell = game.Put(0, Real("Masterful Replication"), ZoneType.Hand);
            game.GiveMana(0, "UCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(original) }, modes: new[] { 1 }));
            Finish(game);
            Assert.That((sword.AttachedToId, Stats(bear)), Is.EqualTo((isEquipment ? (int?)bear.InstanceId : null, isEquipment ? (5, 5) : (2, 2))));
            if (!isEquipment) Assert.That(Stats(sword), Is.EqualTo((3, 3)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((sword.IsCreature, Stats(bear)), Is.EqualTo((false, isEquipment ? (3, 3) : (2, 2))));
        }

        // ---------------------------------------------------------------- Damage, land and cards from exile

        [TestCase(3, 0, 0, 1)]
        [TestCase(4, 1, 0, 0)]
        [TestCase(4, 0, 1, 1)]
        [TestCase(2, 0, 0, 0)]
        public void TaiiWakeenComparesTheDamageWithToughness(int toughness, int marked, int x, int cards)
        {
            var game = new TestGame().Main();
            var taii = game.Put(0, Real("Taii Wakeen, Perfect Shot"));
            var wall = game.Put(1, Named("Wall", 0, toughness));
            if (marked > 0) game.Resolve(0, Instant("~ deals 1 damage to target creature.", "{0}"), "", On(wall));
            if (x > 0)
            {
                game.GiveMana(0, "C");
                game.Submit(new ActivateAbility(0, taii.InstanceId, 0, new GameTarget[0], x: x));
                Finish(game);
            }
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("~ deals 3 damage to target creature.", "{0}"), "", On(wall));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, wall.Zone), Is.EqualTo((hand + cards, ZoneType.Graveyard)));
        }

        [Test]
        public void RhysTheExiledCannotRegenerateWhenItIsGone()
        {
            var game = new TestGame().Main();
            var rhys = game.Put(0, Real("Rhys the Exiled"));
            game.GiveMana(0, "B");
            game.Use(0, rhys, "Regenerate");
            Finish(game);
            Assert.That(rhys.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SinRepeatsAfterEachLand()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { Forest, Forest, Creature(1, 1, "When this creature enters, you gain 5 life."), Sorcery("You gain 1 life.") }) game.Put(0, card, ZoneType.Graveyard);
            var sin = game.Cast(0, Real("Sin, Spira's Punishment"), "CCCCBGU");
            Finish(game);
            var tokens = game.Player(0).Battlefield.Where(c => c != sin).ToList();
            Assert.That((tokens.Count, tokens.All(t => t.IsToken && t.IsTapped), tokens.Count(t => t.IsCreature), game.Player(0).Life), Is.EqualTo((game.Player(0).Exile.Count, true, 1, 45)));
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(4 - tokens.Count));
        }

        [TestCase("nothing", ZoneType.Graveyard)]
        [TestCase("other land", ZoneType.Battlefield)]
        [TestCase("itself", ZoneType.Battlefield)]
        public void PublicThoroughfareCanTapItself(string what, ZoneType zone)
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Public Thoroughfare"), ZoneType.Hand);
            if (what == "other land") game.Put(0, Forest);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.IsTapped, Is.True);
            if (what == "itself") Effects(game).SetTapped(land.InstanceId, false);
            Finish(game, "Tap");
            Assert.That((land.Zone, zone == ZoneType.Battlefield && land.IsTapped), Is.EqualTo((zone, zone == ZoneType.Battlefield)));
        }

        [Test]
        public void NightveilSpecterKnowsItsOwnCardsOnly()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Real("Nightveil Specter")), game.Put(0, Real("Nightveil Specter")));
            var (mine, other) = (game.PutOnTop(1, Forest), game.PutOnTop(2, Artifact("Relic")));
            game.Attack((one, At(1)), (two, At(2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((mine.Zone, other.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            Kill(game, one);
            game.GiveMana(0, "CC");
            game.AssertRejected(new PlayLand(0, mine.InstanceId), "");
            game.Submit(new CastSpell(0, other.InstanceId));
            Finish(game);
            Assert.That((other.Zone, other.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        // ---------------------------------------------------------------- Mana values, counters and what is remembered

        [TestCase(true)]
        [TestCase(false)]
        public void MistsOfLorienCountsXAsZero(bool isThere)
        {
            var game = new TestGame().Main();
            var ballista = game.Put(1, MockDecks.Card("Ballista", "{X}{X}", "Artifact", ""));
            var token = game.State.GetCard(Effects(game).CreateTokens(2, MockDecks.Card("Goblin", "", "Token Creature — Goblin", "", 1, 1), 1, false).Single());
            var (bear, land) = (game.Put(2, Bear), game.Put(1, Forest));
            game.Cast(0, Real("Mists of Lórien"), "CCU", On(ballista));
            Answer(game, "Don't");
            if (!isThere) Effects(game).Destroy(new[] { ballista.InstanceId });
            Finish(game);
            Assert.That((ballista.Zone, token.Zone == ZoneType.Battlefield, bear.Zone, land.Zone), Is.EqualTo((isThere ? ZoneType.Hand : ZoneType.Graveyard, !isThere, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [TestCase(true, false, 0)]
        [TestCase(true, true, 1)]
        public void FaeOfferingDoesNotNeedTheSpellsToResolve(bool castsCreature, bool castsOther, int tokens)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Fae Offering"));
            game.Put(0, Enchantment("Whenever you investigate, you gain 10 life."));
            foreach (var card in new[] { castsCreature ? Bear : null, castsOther ? Instant("You gain 1 life.", "{0}") : null }.Where(c => c != null))
            {
                Effects(game).CounterSpell(game.Cast(0, card, card.Name == "Bear" ? "CG" : "").InstanceId);
                Finish(game);
            }
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(string.Join(",", new[] { "Clue", "Food", "Treasure" }.Select(n => game.Named(0, n).Count)), Is.EqualTo(string.Join(",", tokens, tokens, tokens)));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void FaeOfferingAndAcademyManufactorMakeNine()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Fae Offering"));
            game.Put(0, Real("Academy Manufactor"));
            game.Resolve(0, Bear, "CG");
            game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(string.Join(",", new[] { "Clue", "Food", "Treasure" }.Select(n => game.Named(0, n).Count)), Is.EqualTo("3,3,3"));
        }

        [TestCase("{X}{1}", true)]
        [TestCase("{X}{2}", false)]
        public void AtemsisCountsXAsZero(string cost, bool hasLost)
        {
            var game = new TestGame().Main();
            var sphinx = game.Put(0, Real("Atemsis, All-Seeing"));
            EmptyHand(game, 0);
            // Together with a land these are 0, 2, 3, 4 and 5.
            foreach (var other in new[] { "{2}", "{3}", "{4}", "{5}", cost }) game.Put(0, MockDecks.Card("Card " + other, other, "Artifact", ""), ZoneType.Hand);
            game.Put(0, Forest, ZoneType.Hand);
            game.Attack((sphinx, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Yes", "Reveal");
            Assert.That(game.Player(1).HasLost, Is.EqualTo(hasLost));
        }

        [Test]
        public void LazavGetsANewAbilityWithEachCopy()
        {
            var game = new TestGame().Main();
            var lazav = game.Put(0, Real("Lazav, the Multifarious"));
            Effects(game).AddCounters(lazav.InstanceId, CounterType.PlusOnePlusOne, 1);
            var healer = game.Put(0, MockDecks.Creature("Healer", "{1}", "Cleric", 2, 2, "{0}: You gain 1 life. Activate only once each turn."), ZoneType.Graveyard);
            for (var i = 1; i <= 2; i++)
            {
                game.GiveMana(0, "C");
                var index = lazav.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("becomes a copy"));
                game.Submit(new ActivateAbility(0, lazav.InstanceId, index, new[] { On(healer) }, x: 1));
                Finish(game);
                Assert.That((lazav.Name, Stats(lazav), lazav.Effective.HasType("Legendary")), Is.EqualTo(("Lazav, the Multifarious", (3, 3), true)));
                game.Use(0, lazav, "You gain 1 life");
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(40 + i));
                Assert.That(CanUse(game, lazav), Is.False, "Without mana X is 0, and no card there has that mana value.");
            }
        }

        [TestCase("kept", true)]
        [TestCase("lost before", false)]
        [TestCase("lost and back", false)]
        [TestCase("taken", true)]
        public void ShipbreakerKrakenHoldsAsLongAsYouControlIt(string what, bool staysTapped)
        {
            var game = new TestGame().Main();
            var kraken = game.Put(0, Real("Shipbreaker Kraken"));
            var bear = game.Put(1, Bear);
            if (what != "lost before") bear.IsTapped = true;
            game.GiveMana(0, "CCCCCCUU");
            game.Use(0, kraken, "Monstrosity");
            game.PassAround();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Bear"))));
            var aura = Aura("Enchant permanent\nYou control enchanted permanent.");
            if (what == "lost before") Take(game, 2, kraken);
            Finish(game);
            Assert.That((bear.IsTapped, kraken.IsMonstrous), Is.EqualTo((true, true)));
            if (what == "lost and back")
            {
                var other = game.Put(2, aura);
                Effects(game).Attach(other.InstanceId, kraken.InstanceId);
                game.Notice();
                Assert.That(kraken.ControllerId, Is.EqualTo(2));
                Effects(game).Destroy(new[] { other.InstanceId });
                game.Notice();
                Assert.That(kraken.ControllerId, Is.EqualTo(0));
            }
            if (what == "taken") Take(game, 0, bear);
            game.AdvanceTo(TurnStep.Upkeep, what == "taken" ? 0 : 1);
            Assert.That(bear.IsTapped, Is.EqualTo(staysTapped));
        }

        [Test]
        public void CurseOfExhaustionLooksAtTheWholeTurn()
        {
            var game = new TestGame().Main(1);
            game.Resolve(1, Instant("You gain 1 life.", "{0}"), "");
            Effects(game).AttachToPlayer(game.Put(0, Real("Curse of Exhaustion")).InstanceId, 1);
            game.Notice();
            var next = game.Put(1, Instant("You gain 1 life.", "{0}"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(1, next.InstanceId), "");
            HandOver(game, 2);
            game.Cast(2, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(41));
        }

        [TestCase(5, 0)]
        [TestCase(4, 1)]
        public void TaintedIndulgenceNeedsFiveDifferentManaValues(int values, int discards)
        {
            var game = new TestGame().Main();
            for (var i = 1; i <= values; i++) for (var j = 0; j < 2; j++) game.Put(0, Artifact("Relic " + i, i), ZoneType.Graveyard);
            var (hand, graveyard) = (game.Player(0).Hand.Count, game.Player(0).Graveyard.Count);
            game.Cast(0, Real("Tainted Indulgence"), "UB");
            Finish(game);
            // The spell itself is still on the stack when it counts.
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((hand + 2 - discards, graveyard + 1 + discards)));
        }

        [Test]
        public void BioengineeredFutureCountsLandsFromBeforeItCame()
        {
            var game = new TestGame().Main();
            var (land, second) = (game.Put(0, Forest, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand));
            game.Submit(new PlayLand(0, land.InstanceId));
            foreach (var request in Effects(game).PutOntoBattlefield(second.InstanceId, 0, false)) Assert.Fail(request.Prompt);
            game.Resolve(0, Real("Bioengineered Future"), "CGG");
            Finish(game);
            var bear = game.Resolve(0, Bear, "CG");
            Assert.That(Counters(bear), Is.EqualTo(2));
            Assert.That(Counters(game.Resolve(0, Creature(1, 1), "G")), Is.EqualTo(2));
        }

        [Test]
        public void BioengineeredFutureIsTooLateForWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            var (future, bear) = (game.Put(0, Real("Bioengineered Future"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            game.Cast(0, Sorcery("Return all permanent cards from your graveyard to the battlefield.", "{0}"), "");
            Finish(game);
            Assert.That((future.Zone, bear.Zone, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0)));
        }

        [TestCase("permanent", 3)]
        [TestCase("opponent", 5)]
        [TestCase("nobody", 0)]
        public void MutatedCultistRemovesEveryKindOfCounter(string what, int count)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            HandOver(game, 1);
            game.Cast(1, Instant("You get {E}{E}.\nYou get two poison counters.\nYou get a rad counter.", "{0}"), "");
            Finish(game);
            var cultist = game.Put(0, Real("Mutated Cultist"), ZoneType.Hand);
            game.GiveMana(0, "CCB");
            game.Submit(new CastSpell(0, cultist.InstanceId));
            Assert.That(game.Options.Any(o => o.Contains("P0") && !o.Contains("Bear")), Is.False, "You are not a target.");
            Finish(game, what == "permanent" ? "Bear" : what == "opponent" ? "P1" : "No target");
            Assert.That((bear.Counters.Values.Sum(), game.Player(1).Counters.Values.Sum() + game.Player(1).PoisonCounters), Is.EqualTo((what == "permanent" ? 0 : 3, what == "opponent" ? 0 : 5)));
            var spell = game.Put(0, Sorcery("You gain 1 life.", "{5}"), ZoneType.Hand);
            game.GiveMana(0, new string('C', 5 - count));
            game.Submit(new CastSpell(0, spell.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void SynthInfiltratorStillNeedsBlueMana()
        {
            var game = new TestGame().Main();
            var relics = Enumerable.Range(0, 5).Select(i => game.Put(0, Artifact("Relic"))).ToArray();
            game.Put(1, Named("Ox", 2, 4));
            var synth = game.Put(0, Real("Synth Infiltrator"), ZoneType.Hand);
            game.GiveMana(0, "U");
            game.AssertRejected(new CastSpell(0, synth.InstanceId), "");
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, synth.InstanceId));
            Finish(game, "Relic", "Ox");
            Assert.That((synth.Name, Stats(synth), string.Join(",", new[] { "Synth", "Artifact", "Beast", "Creature" }.Where(synth.Effective.HasType)), relics.Count(r => r.IsTapped)), Is.EqualTo(("Ox", (2, 4), "Synth,Artifact,Beast,Creature", 3)));
        }

        [Test]
        public void TawnosMakesNoTokensByCopying()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tawnos, the Toymaker"));
            game.Put(0, Enchantment("Whenever you create a token, you gain 10 life."));
            game.Put(0, Enchantment("Whenever an artifact you control enters, you gain 1 life."));
            game.Cast(0, Named("Ox", 2, 4), "G");
            Finish(game, "Copy", "Yes");
            var oxen = game.Named(0, "Ox");
            Assert.That((oxen.Count, oxen.Count(o => o.IsToken && o.Effective.HasType("Artifact")), oxen.Count(o => !o.IsToken && !o.Effective.HasType("Artifact")), game.Player(0).Life), Is.EqualTo((2, 1, 1, 41)));
        }

        [TestCase("countered")]
        [TestCase("target gone")]
        public void StirringHopesingerOnlyNeedsATarget(string what)
        {
            var game = new TestGame().Main();
            var (bard, bear) = (game.Put(0, Real("Stirring Hopesinger")), game.Put(1, Bear));
            var spell = game.Cast(0, Instant("Target creature gets +1/+1 until end of turn.", "{0}"), "", On(bear));
            if (what == "countered") Effects(game).CounterSpell(spell.InstanceId);
            else Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            Assert.That(Counters(bard), Is.EqualTo(1));
        }

        [TestCase("weakened", true)]
        [TestCase("strengthened", false)]
        [TestCase("stolen", true)]
        [TestCase("shirei left", false)]
        [TestCase("before", false)]
        public void ShireiLooksAtThePowerOnTheBattlefield(string what, bool isBack)
        {
            var game = new TestGame().Main();
            var shirei = what == "before" ? null : game.Put(0, Real("Shirei, Shizo's Caretaker"));
            var one = game.Put(0, what == "weakened" ? Named("Friend", 3, 3) : Named("Friend", 1, 3));
            if (what == "weakened") game.Resolve(0, Instant("Target creature gets -2/-0 until end of turn.", "{0}"), "", On(one));
            if (what == "strengthened") Effects(game).AddCounters(one.InstanceId, CounterType.PlusOnePlusOne, 1);
            if (what == "stolen") Take(game, 1, one);
            Effects(game).Destroy(new[] { one.InstanceId });
            Finish(game, "Yes");
            if (what == "before") shirei = game.Put(0, Real("Shirei, Shizo's Caretaker"));
            if (what == "shirei left") Effects(game).MoveCards(new[] { shirei.InstanceId }, ZoneType.Exile);
            Assert.That(one.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Yes", "Return");
            Assert.That((one.Zone == ZoneType.Battlefield, isBack ? one.ControllerId : 0), Is.EqualTo((isBack, 0)));
        }

        [Test]
        public void DemonOfDarkSchemesSeesWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            var (bear, giant) = (game.Put(1, Bear), game.Put(1, Named("Giant", 6, 6)));
            var demon = game.Cast(0, Real("Demon of Dark Schemes"), "CCCBBB");
            Finish(game);
            var late = game.Put(1, Bear);
            Assert.That((bear.Zone, Stats(giant), Stats(late), game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Graveyard, (4, 4), (2, 2), 1)));
            Kill(game, demon, giant, late);
            Assert.That(game.Player(0).GetCounters("energy"), Is.EqualTo(3));
        }

        [Test]
        public void DemonOfDarkSchemesGivesBackWhenItsControllerLeaves()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Demon of Dark Schemes"));
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            game.Resolve(0, Instant("You get {E}{E}{E}{E}.", "{0}"), "");
            game.GiveMana(0, "CCB");
            game.Use(0, demon, "Put target creature", On(bear));
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId, bear.IsTapped, game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Battlefield, 0, true, 0)));
            game.Submit(new Concede(0));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ChitteringHarvesterMakesOpponentsSacrificeTogether()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var witness = game.Put(1, Creature(1, 1, "Whenever a creature dies, you gain 1 life."));
            foreach (var player in new[] { 2, 2, 3 }) game.Put(player, Bear);
            var harvester = game.Put(0, Real("Chittering Harvester"), ZoneType.Hand);
            game.GiveMana(0, "CCCCB");
            game.Submit(new CastSpell(0, harvester.InstanceId, harvester.PlayableFaces.Last(), new[] { On(bear) }));
            Finish(game);
            Assert.That((witness.Zone, game.Player(1).Life, game.Player(2).Battlefield.Count, game.Player(3).Battlefield.Count), Is.EqualTo((ZoneType.Graveyard, 43, 1, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CompySwarmCopiesItselfAfterItHasLeft(bool isThere)
        {
            var game = new TestGame().Main();
            var (swarm, bear) = (game.Put(0, Real("Compy Swarm")), game.Put(1, Bear));
            Effects(game).AddCounters(swarm.InstanceId, CounterType.PlusOnePlusOne, 3);
            Kill(game, bear);
            game.AdvanceTo(TurnStep.EndStep, 0);
            if (!isThere) Effects(game).Destroy(new[] { swarm.InstanceId });
            Finish(game);
            var token = game.Named(0, "Compy Swarm").Single(c => c.IsToken);
            Assert.That((Stats(token), token.IsTapped, token.Effective.Triggers.Count), Is.EqualTo(((2, 2), true, 1)));
        }

        [TestCase("split", "4 or less", "Cheap")]
        [TestCase("land", "greater", null)]
        [TestCase("x", "greater", "Fire")]
        public void MasterOfPredicamentsAsksForTheWholeCard(string what, string guess, string cast)
        {
            var game = new TestGame().Main();
            var master = game.Put(0, Real("Master of Predicaments"));
            EmptyHand(game, 0);
            var card = game.Put(0, what == "land" ? Forest : what == "x" ? MockDecks.Card("Fire", "{X}{2}{R}", "Sorcery", "You gain X life.\nYou gain 1 life.")
                : TestCards.TwoFaced("split", MockDecks.Card("Cheap", "{1}{G}", "Sorcery", "You gain 2 life."), MockDecks.Card("Dear", "{2}{G}", "Sorcery", "You gain 3 life.")), ZoneType.Hand);
            game.Attack((master, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.PassAround();
            Answer(game, guess, "Cast");
            Assert.That(card.Zone, Is.EqualTo(cast == null ? ZoneType.Hand : ZoneType.Stack));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(what == "split" ? 42 : what == "x" ? 41 : 40));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HaythamKenwayTakesOneOfEachOpponent(bool stays)
        {
            var game = new TestGame().Main();
            var (bear, ox) = (game.Put(1, Bear), game.Put(2, Named("Ox", 2, 4)));
            var token = game.State.GetCard(Effects(game).CreateTokens(3, MockDecks.Card("Goblin", "", "Token Creature — Goblin", "", 1, 1), 1, false).Single());
            Effects(game).AddCounters(ox.InstanceId, CounterType.PlusOnePlusOne, 2);
            var haytham = game.Cast(0, Real("Haytham Kenway"), "CCWU");
            game.PassAround();
            Answer(game, "Bear", "Ox", "Goblin");
            if (!stays) Effects(game).Destroy(new[] { haytham.InstanceId });
            Finish(game);
            Assert.That((bear.Zone, ox.Zone, token.Zone == ZoneType.Battlefield), Is.EqualTo((stays ? ZoneType.Exile : ZoneType.Battlefield, stays ? ZoneType.Exile : ZoneType.Battlefield, !stays)));
            if (!stays) return;
            Kill(game, haytham);
            Assert.That((bear.Zone, ox.Zone, Counters(ox), game.Player(3).Battlefield.Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0, 0)));
        }

        [Test]
        public void HaythamKenwayHelpsOtherKnights()
        {
            var game = new TestGame().Main();
            var (haytham, knight, assassin) = (game.Put(0, Real("Haytham Kenway")), game.Put(0, Named("Rider", 1, 1, "Knight")), game.Put(1, Named("Blade", 1, 1, "Assassin")));
            Assert.That((Stats(haytham), Stats(knight)), Is.EqualTo(((3, 3), (3, 3))));
            game.Attack((haytham, At(1)), (knight, At(1)));
            GoTo(game, TurnStep.DeclareBlockers, 0);
            Assert.That(new[] { haytham, knight }.Select(c => ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(assassin.InstanceId, c.InstanceId))), Has.All.Not.Null);
        }

        // ---------------------------------------------------------------- Base power, tokens that become others, and the last cards of this part

        [TestCase("", 1)]
        [TestCase("counters", 1)]
        [TestCase("set", 5)]
        [TestCase("golem", 4)]
        [TestCase("star", 3)]
        [TestCase("gone", 5)]
        public void CurieDrawsForHerBasePower(string what, int cards)
        {
            var game = new TestGame().Main();
            var curie = game.Put(0, Real("Curie, Emergent Intelligence"));
            if (what == "counters") Effects(game).AddCounters(curie.InstanceId, CounterType.PlusOnePlusOne, 2);
            if (what == "set" || what == "gone")
            {
                game.Cast(0, Instant("Target creature has base power and toughness 5/5 until end of turn."), "G", On(curie));
                Finish(game);
            }
            if (what == "golem" || what == "star")
            {
                var other = game.Put(0, what == "golem" ? MockDecks.Card("Golem", "{4}", "Artifact Creature — Golem", "", 4, 4)
                    : TestCards.WithStats(MockDecks.Card("Counter", "{4}", "Artifact Creature — Golem", "Counter's power and toughness are each equal to the number of Forests you control."), "*", "*"));
                for (var i = 0; i < 3; i++) game.Put(0, Forest);
                Effects(game).AddCounters(other.InstanceId, CounterType.PlusOnePlusOne, 3);
                other.IsTapped = true;
                game.GiveMana(0, "CU");
                game.Use(0, curie, "becomes a copy");
                Finish(game);
                Assert.That((curie.Name, Counters(curie), curie.IsTapped, other.Zone, curie.Effective.Activated.Count), Is.EqualTo((other.Name, 0, false, ZoneType.Exile, 0)));
            }
            var before = game.Player(0).Hand.Count;
            game.Attack((curie, At(1)));
            while (game.State.Stack.Count == 0 && game.State.Step < TurnStep.EndOfCombat) game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (what == "gone") Effects(game).Destroy(new[] { curie.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - before, Is.EqualTo(cards));
        }

        [Test]
        public void CurieExilesOnlyArtifactCreaturesThatAreNoTokens()
        {
            var game = new TestGame().Main();
            var curie = game.Put(0, Real("Curie, Emergent Intelligence"));
            game.GiveMana(0, "CU");
            Effects(game).CreateTokens(0, MockDecks.Card("Thopter", "", "Token Artifact Creature — Thopter", "", 1, 1), 1, false);
            game.Put(0, Bear);
            game.Put(0, Artifact("Rock"));
            game.Put(1, MockDecks.Card("Golem", "{4}", "Artifact Creature — Golem", "", 4, 4));
            Assert.That(CanUse(game, curie), Is.False);
            game.Put(0, MockDecks.Card("Golem", "{4}", "Artifact Creature — Golem", "", 4, 4));
            Assert.That(CanUse(game, curie), Is.True);
        }

        [TestCase("creature", true, "Bear")]
        [TestCase("creature", false, "Fish")]
        [TestCase("land", true, "Forest")]
        [TestCase("instant", true, "Fish")]
        public void FishingGearLandsTheCardOrAFish(string card, bool takes, string found)
        {
            var game = new TestGame().Main();
            var fisher = game.Put(0, Creature(1, 1));
            var gear = game.Put(0, Real("Fishing Gear"));
            Effects(game).Attach(gear.InstanceId, fisher.InstanceId);
            var top = game.PutOnTop(1, card == "creature" ? Bear : card == "land" ? Forest : Instant("Draw a card."));
            game.Fight(fisher, At(1));
            game.PassAround();
            Finish(game, takes ? "Yes" : "No");
            var others = game.Player(0).Battlefield.Where(c => c != fisher && c != gear).ToList();
            Assert.That((string.Join(",", others.Select(c => c.Name)), top.Zone), Is.EqualTo((found, found == "Fish" ? ZoneType.Exile : ZoneType.Battlefield)));
        }

        [Test]
        public void AnAuraFromFishingGearMayGoOnACreatureWithHexproof()
        {
            var game = new TestGame().Main();
            var fisher = game.Put(0, Creature(1, 1));
            var gear = game.Put(0, Real("Fishing Gear"));
            Effects(game).Attach(gear.InstanceId, fisher.InstanceId);
            var (hidden, safe) = (game.Put(2, Creature(2, 2, "Hexproof")), game.Put(2, Creature(3, 3, "Protection from green")));
            var top = game.PutOnTop(1, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            game.Fight(fisher, At(1));
            game.PassAround();
            game.PassAround();
            game.Choose(0);
            Assert.That(game.Options.Count, Is.EqualTo(2), string.Join("; ", game.Options));
            game.Choose(game.Options.FindIndex(o => o.Contains(hidden.Name) && !o.Contains(fisher.Name)));
            Finish(game);
            Assert.That((top.Zone, top.AttachedToId, top.ControllerId, Stats(hidden), Stats(safe)), Is.EqualTo((ZoneType.Battlefield, (int?)hidden.InstanceId, 0, (3, 3), (3, 3))));
        }

        [Test]
        public void JinxedIdolGoesAroundTheTable()
        {
            var game = new TestGame().Main();
            var idol = game.Put(0, Real("Jinxed Idol"));
            var (one, two) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Use(0, idol, "Target opponent gains control", At(1));
            game.Choose(0);
            Assert.That(one.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game);
            Assert.That(idol.ControllerId, Is.EqualTo(1));
            HandOver(game, 1);
            game.Use(1, idol, "Target opponent gains control", At(0));
            Finish(game);
            Assert.That((idol.ControllerId, two.Zone), Is.EqualTo((0, ZoneType.Graveyard)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 40)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((38, 40)));
        }

        [TestCase("{B}", true)]
        [TestCase("{W}{B}", true)]
        [TestCase("{W}", false)]
        public void VampireNocturnusLooksAtTheTopCard(string cost, bool isStrong)
        {
            var game = new TestGame().Main();
            var nocturnus = game.Put(0, Real("Vampire Nocturnus"));
            var (vampire, bear, foreign) = (game.Put(0, Named("Vampire", 1, 1, "Vampire")), game.Put(0, Bear), game.Put(1, Named("Foreign", 1, 1, "Vampire")));
            game.PutOnTop(0, MockDecks.Card("Top", cost, "Sorcery", "Draw a card."));
            game.PutOnTop(1, MockDecks.Card("Their Top", "{B}", "Sorcery", "Draw a card."));
            Assert.That((Stats(nocturnus), nocturnus.HasKeyword(Keyword.Flying), Stats(vampire), vampire.HasKeyword(Keyword.Flying), Stats(bear), Stats(foreign)),
                Is.EqualTo((isStrong ? (5, 4) : (3, 3), isStrong, isStrong ? (3, 2) : (1, 1), isStrong, (2, 2), (1, 1))));
            game.Cast(0, Instant("Until end of turn, target creature becomes a blue Frog with base power and toughness 1/1."), "G", On(nocturnus));
            Finish(game);
            Assert.That((nocturnus.Effective.HasType("Vampire"), Stats(nocturnus)), Is.EqualTo((false, isStrong ? (3, 2) : (1, 1))), "It gives this to itself also when it is no Vampire.");
        }

        [Test]
        public void SummaryDismissalExilesWhatCannotBeCountered()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(1, 1, "Whenever you cast a spell, you gain 1 life."));
            var tapper = game.Put(0, Creature(1, 1, "{0}: You gain 3 life."));
            var spell = game.Cast(0, Sorcery("This spell can't be countered.\nDraw a card."), "G");
            game.Use(0, tapper, "You gain 3 life");
            HandOver(game, 1);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            var dismissal = game.Cast(1, Real("Summary Dismissal"), "CCUU");
            game.ResolveStack();
            Assert.That((game.State.Stack.Count, spell.Zone, dismissal.Zone, game.Player(0).Life), Is.EqualTo((0, ZoneType.Exile, ZoneType.Graveyard, 40)));
        }

        [TestCase(-1, false)]
        [TestCase(0, true)]
        [TestCase(2, true)]
        public void LupinePrototypeNeedsAnEmptyHand(int empty, bool isFree)
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Real("Lupine Prototype"));
            for (var i = 0; i < 4; i++) game.Put(i, Bear, ZoneType.Hand);
            if (empty >= 0) EmptyHand(game, empty);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>().Any(a => a.Attacks.Any(o => o.AttackerId == wolf.InstanceId)), Is.EqualTo(isFree));
            if (!isFree) return;
            game.Attack((wolf, At(1)));
            Effects(game).DrawCards(empty, 1);
            game.Notice();
            Assert.That(IsAttacking(game, wolf), Is.True, "It stays in combat.");
        }

        [Test]
        public void CompleteTheCircuitCopiesTheNextSpellTwice()
        {
            var game = new TestGame().Main(1);
            HandOver(game, 0);
            game.Cast(0, Real("Complete the Circuit"), "CCCCCU");
            Finish(game);
            HandOver(game, 0);
            game.Put(0, Creature(1, 1, "Whenever you cast a spell, you gain 1 life."));
            var gear = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {0}"));
            game.AssertRejected(new ActivateAbility(0, gear.InstanceId, 0, new[] { On(game.Put(0, Bear)) }), "");
            var spell = game.Put(0, Sorcery("Choose one —\n• Target player loses 3 life.\n• You draw a card."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(1) }, modes: new[] { 0 }));
            // Each copy may get a target of its own.
            var isFirst = true;
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null)
                {
                    game.PassAround();
                    continue;
                }
                var index = game.Options.FindIndex(o => o.Contains(isFirst ? "P2" : "P3"));
                if (index >= 0) isFirst = false;
                game.Choose(System.Math.Max(0, index));
            }
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("41,37,37,37"), "The copies are not cast.");
            HandOver(game, 0);
            game.Cast(0, Sorcery("Target player loses 5 life."), "G", At(1));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 32)), "Only the next spell is copied, but all sorceries have flash.");
        }

        [TestCase("same", "/+1/+1")]
        [TestCase("has it", "")]
        [TestCase("other kind", "/charge")]
        [TestCase("none", "")]
        public void AvenCourierCarriesACounter(string what, string found)
        {
            var game = new TestGame().Main();
            var courier = game.Put(0, Real("Aven Courier"));
            var (from, to) = (game.Put(0, Artifact("Vault")), game.Put(0, Bear));
            game.Attack((courier, At(1)));
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            // What is copied is chosen when the ability resolves.
            if (what == "same" || what == "has it") Effects(game).AddCounters(from.InstanceId, CounterType.PlusOnePlusOne, 2);
            if (what == "has it") Effects(game).AddCounters(to.InstanceId, CounterType.PlusOnePlusOne, 1);
            if (what == "other kind") Effects(game).AddCounters(from.InstanceId, "charge", 2);
            Finish(game);
            Assert.That(to.Counters.Where(c => c.Value > 0).Select(c => "/" + c.Key + (c.Value > 1 ? "x" + c.Value : "")).FirstOrDefault() ?? "", Is.EqualTo(what == "has it" ? "/+1/+1" : found));
        }

        [Test]
        public void MisthollowGriffinIsCastFromExileInItsTime()
        {
            var game = new TestGame().Main();
            var griffin = game.Put(0, Real("Misthollow Griffin"), ZoneType.Exile);
            game.GiveMana(0, "CCU");
            game.AssertRejected(new CastSpell(0, griffin.InstanceId), "");
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, griffin.InstanceId));
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
            var second = game.Put(0, Real("Misthollow Griffin"), ZoneType.Exile);
            game.GiveMana(0, "CCUU");
            game.AssertRejected(new CastSpell(0, second.InstanceId), "");
            Finish(game);
            Assert.That(griffin.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PollywogSymbioteLikesMutateHoweverItIsCast(bool mutates)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Pollywog Symbiote"));
            var host = game.Put(0, Bear);
            var card = game.Put(0, MockDecks.Creature("Mutant", "{2}{G}", "Beast", 3, 3, "Mutate {1}{G}{G}"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, mutates ? "GG" : "CG");
            if (mutates) game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { On(host) }));
            else game.Submit(new CastSpell(0, card.InstanceId));
            Assert.That((game.Player(0).ManaPool.Total, game.State.Stack.Count), Is.EqualTo((0, 2)));
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count, game.State.PendingChoice != null), Is.EqualTo((hand, true)), "One card more, and one of them goes.");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand - 1));
        }

        [Test]
        public void LoamcrafterFaunChoosesTargetsAfterTheDiscard()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            var buried = Enumerable.Range(0, 3).Select(i => game.Put(0, Named("Buried " + i, 1, 1), ZoneType.Graveyard)).ToList();
            var (sorcery, land) = (game.Put(0, Sorcery("Draw a card."), ZoneType.Graveyard), game.Put(0, Forest, ZoneType.Graveyard));
            game.Cast(0, Real("Loamcrafter Faun"), "CCG");
            game.PassAround();
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            for (var i = 0; i < 2; i++) game.Choose(game.Options.FindIndex(o => o.Contains("Forest")));
            game.Choose(game.Options.Count - 1);
            Assert.That(game.Player(0).Graveyard.Count(c => c.Name == "Forest"), Is.EqualTo(3));
            Assert.That(game.Options.Any(o => o.Contains(sorcery.Name)), Is.False);
            game.Choose(game.Options.FindIndex(o => o.Contains("Buried 0")));
            game.Choose(game.Options.FindIndex(o => o.Contains("Buried 2")));
            Assert.That((game.State.Stack.Count, buried[0].Zone), Is.EqualTo((1, ZoneType.Graveyard)), "Players can respond.");
            Finish(game);
            Assert.That((buried[0].Zone, buried[1].Zone, buried[2].Zone, land.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Hand, ZoneType.Graveyard)));
        }

        [TestCase(1, "4/1", 40)]
        [TestCase(2, "2/3", 40)]
        [TestCase(3, "4/5 hurt 3", 43)]
        [TestCase(4, "Graveyard", 40)]
        [TestCase(5, "Graveyard", 40)]
        [TestCase(6, "Exile", 40)]
        public void SixSidedDieDoesWhatItShows(int result, string expected, int life)
        {
            for (var more = 0; more < 60; more++)
            {
                var game = new TestGame().Main();
                for (var i = 0; i < more; i++) game.State.Random.Next(4);
                var ogre = game.Put(1, Named("Ogre", 4, result == 4 ? 4 : 5));
                game.Cast(0, Real("Six-Sided Die"), "CCB", On(ogre));
                Finish(game);
                if (!game.State.History.Any(e => e.Type == TriggerType.RollsDie && e.Amount == result)) continue;
                var found = ogre.Zone != ZoneType.Battlefield ? ogre.Zone.ToString() : ogre.Effective.Power + "/" + ogre.Effective.Toughness + (ogre.DamageMarked > 0 ? " hurt " + ogre.DamageMarked : "");
                Assert.That((found, game.Player(0).Life), Is.EqualTo((expected, life)));
                return;
            }
            Assert.Fail("The die never shows " + result);
        }

        [TestCase("attacks", 2)]
        [TestCase("removed", 2)]
        [TestCase("walker", 2)]
        public void TiamatsFanaticsLeaveOutWhomTheyAttack(string what, int tokens)
        {
            var game = new TestGame().Main();
            var fanatics = game.Put(0, Real("Tiamat's Fanatics"));
            var walker = game.Put(1, Planeswalker(5));
            game.Attack((fanatics, what == "walker" ? On(walker) : At(1)));
            if (what == "removed") Effects(game).RemoveFromCombat(fanatics.InstanceId);
            Finish(game, "Yes");
            var copies = game.Named(0, "Tiamat's Fanatics").Where(c => c.IsToken).ToList();
            Assert.That((copies.Count, copies.All(c => c.IsTapped)), Is.EqualTo((tokens, true)));
            Assert.That(string.Join(",", copies.Select(c => game.State.Combat.Attackers.Single(a => a.CardId == c.InstanceId).DefendingPlayerId).OrderBy(p => p)), Is.EqualTo("2,3"));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Named(0, "Tiamat's Fanatics").Count(c => c.IsToken), Is.EqualTo(0));
        }

        [Test]
        public void HolyMantleProtectsFromCreatures()
        {
            var game = new TestGame().Main();
            var knight = game.Put(0, Bear);
            var mantle = game.Put(0, Real("Holy Mantle"));
            Effects(game).Attach(mantle.InstanceId, knight.InstanceId);
            var shooter = game.Put(0, Creature(1, 1, "{0}: This creature deals 1 damage to target creature."));
            var buried = game.Put(0, Creature(3, 3, "Scavenge {G}"), ZoneType.Graveyard);
            var wall = game.Put(1, Creature(0, 5));
            Assert.That(Stats(knight), Is.EqualTo((4, 4)));
            var index = shooter.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("deals 1 damage"));
            game.AssertRejected(new ActivateAbility(0, shooter.InstanceId, index, new[] { On(knight) }), "");
            game.GiveMana(0, "G");
            game.AssertRejected(new ActivateAbility(0, buried.InstanceId, 0, new[] { On(knight) }), "");
            game.Use(0, buried, "cavenge", On(shooter));
            Finish(game);
            Assert.That(Counters(shooter), Is.EqualTo(3));
            Effects(game).DealDamage(shooter.InstanceId, On(knight), 3);
            game.Notice();
            Assert.That(knight.DamageMarked, Is.EqualTo(0));
            game.Attack((knight, At(1)));
            Assert.That(ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(wall.InstanceId, knight.InstanceId)), Is.Not.Null);
        }

        [TestCase(3, 3, "Hanweir Militia Captain")]
        [TestCase(4, 4, "Westvale Cult Leader")]
        [TestCase(4, 3, "Hanweir Militia Captain")]
        [TestCase(3, 4, "Hanweir Militia Captain")]
        public void HanweirMilitiaCaptainCountsTwice(int before, int later, string name)
        {
            var game = new TestGame().Main(3);
            var captain = game.Put(0, Two("Hanweir Militia Captain"));
            var others = Enumerable.Range(1, before - 1).Select(_ => game.Put(0, Bear)).ToList();
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(before >= 4 ? 1 : 0));
            if (later < before) Effects(game).Destroy(new[] { others[0].InstanceId });
            if (later > before) game.Put(0, Bear);
            Finish(game);
            Assert.That(captain.Name, Is.EqualTo(name));
            if (name != "Westvale Cult Leader") return;
            Assert.That(Stats(captain), Is.EqualTo((4, 4)));
            Kill(game, others.ToArray());
            Assert.That((captain.Name, Stats(captain)), Is.EqualTo((name, (1, 1))));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((game.Named(0, "Human Cleric").Count, Stats(captain)), Is.EqualTo((1, (2, 2))));
        }

        [Test]
        public void CrownOfDoomNeverComesBackByItself()
        {
            var game = new TestGame().Main();
            var crown = game.Put(0, Real("Crown of Doom"));
            game.GiveMana(0, "CC");
            game.Use(0, crown, "gains control", At(1));
            Finish(game);
            Assert.That(crown.ControllerId, Is.EqualTo(1));
            HandOver(game, 1);
            game.GiveMana(1, "CC");
            Assert.That(CanUse(game, crown), Is.False, "Only during your turn.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "CC");
            game.AssertRejected(new ActivateAbility(1, crown.InstanceId, 0, new[] { At(0) }), "");
            game.Use(1, crown, "gains control", At(3));
            Finish(game);
            Assert.That(crown.ControllerId, Is.EqualTo(3));
        }

        [TestCase(1, false)]
        [TestCase(3, true)]
        public void CrownOfDoomMakesItsKeeperATarget(int victim, bool isStronger)
        {
            var game = new TestGame().Main();
            var crown = game.Put(0, Real("Crown of Doom"));
            Take(game, 3, crown);
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(victim)));
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((isStronger ? 4 : 2, 2)));
        }

        [TestCase(1, "Fish 1/1")]
        [TestCase(2, "Shark 3/3")]
        [TestCase(3, "Octopus 8/8")]
        public void FishersTalentCatchesLargerFish(int level, string caught)
        {
            var game = new TestGame().Main(3);
            var talent = game.Put(0, Real("Fisher's Talent"));
            GoTo(game, TurnStep.PrecombatMain, 0);
            for (var i = 2; i <= level; i++)
            {
                game.GiveMana(0, "CCGU");
                game.Use(0, talent, "Level " + i);
                Finish(game);
            }
            foreach (var card in game.Player(0).Battlefield.Where(c => c.IsToken).ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
            game.Cast(0, MockDecks.Card("Net", "{G}", "Sorcery", "Create two tapped 1/1 blue Fish creature tokens with \"This creature can't be blocked.\""), "G");
            Finish(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(string.Join(",", tokens.Select(t => $"{t.Name} {t.Effective.Power}/{t.Effective.Toughness}")), Is.EqualTo(caught + "," + caught));
            Assert.That((tokens.All(t => t.IsTapped), tokens.All(t => t.Effective.Statics.Count == 0 && !t.Effective.Keywords.Any())), Is.EqualTo((true, level > 1)), "Only what it was made with is replaced.");
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void FishersTalentOnlyCatchesWhatYouReveal(bool reveals, int fish)
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Fisher's Talent"));
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            Assert.That(game.Options.Count, Is.EqualTo(2));
            game.Choose(reveals == game.Options[0].StartsWith("Reveal") ? 0 : 1);
            Finish(game);
            Assert.That((game.Named(0, "Fish").Count, game.Player(0).Hand.Count), Is.EqualTo((fish, hand + 1)));
        }

        [TestCase("", false)]
        [TestCase("a second", true)]
        [TestCase("strong", true)]
        [TestCase("tax", true)]
        public void FrodoIsBlockedByOneIfPossible(string what, bool mayLeaveOut)
        {
            var game = new TestGame().Main();
            var frodo = game.Put(0, Real("Frodo Baggins"));
            game.Cast(0, Sorcery("The Ring tempts you."), "G");
            Finish(game);
            Assert.That(game.Player(0).RingBearer, Is.SameAs(frodo));
            var one = game.Put(1, Named("One", what == "strong" ? 2 : 1, 1));
            var two = game.Put(1, Named("Two", what == "strong" ? 2 : 1, 1));
            if (what == "tax") game.Put(0, Enchantment("Creatures can't block unless their controller pays {1} for each of those creatures."));
            game.Attack((frodo, At(1)));
            Finish(game);
            game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(what == "strong" ? game.State.Decision : DecisionType.DeclareBlockers));
            if (what == "strong") return;
            if (what == "a second")
            {
                game.Submit(new DeclareBlockers(1, new BlockDeclaration(one.InstanceId, frodo.InstanceId)));
                Assert.That(game.State.Combat.Attackers.Single().BlockerIds.Count, Is.EqualTo(1));
                return;
            }
            if (!mayLeaveOut) game.AssertRejected(new DeclareBlockers(1), "");
            else game.Submit(new DeclareBlockers(1));
        }

        [Test]
        public void MaceOfTheValiantGivesVigilanceAtOnce()
        {
            var game = new TestGame().Main();
            var (bear, mace) = (game.Put(0, Bear), game.Put(0, Real("Mace of the Valiant")));
            game.GiveMana(0, "CCC");
            game.Use(0, mace, "Equip", On(bear));
            Finish(game);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo(((2, 2), true)));
            Effects(game).CreateTokens(0, Bear, 2, false);
            Finish(game);
            Assert.That((mace.GetCounters("charge"), Stats(bear)), Is.EqualTo((2, (4, 4))));
        }

        [Test]
        public void CatharsCallHelpsWhoeverHasTheCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Effects(game).Attach(game.Put(0, Real("Cathar's Call")).InstanceId, bear.InstanceId);
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(game.State.Battlefield.Count(c => c.Name == "Human"), Is.EqualTo(0));
            GoTo(game, TurnStep.Upkeep, 2);
            Assert.That((game.Named(0, "Human").Count, game.Named(1, "Human").Count, bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((0, 1, true)));
        }

        [Test]
        public void AutomatedArtificerPaysForAbilitiesEverywhere()
        {
            var game = new TestGame().Main();
            var artificer = game.Put(0, Real("Automated Artificer"));
            var cycler = game.Put(0, MockDecks.Card("Cycler", "{5}", "Sorcery", "Cycling {1}\nDraw a card."), ZoneType.Hand);
            var (rock, sorcery) = (game.Put(0, Artifact("Rock"), ZoneType.Hand), game.Put(0, Sorcery("Draw a card.", "{1}"), ZoneType.Hand));
            game.Submit(new TapForMana(0, artificer.InstanceId, 0));
            game.AssertRejected(new CastSpell(0, sorcery.InstanceId), "");
            game.Submit(new ActivateAbility(0, cycler.InstanceId, 0));
            Finish(game);
            Assert.That(cycler.Zone, Is.EqualTo(ZoneType.Graveyard));
            artificer.IsTapped = false;
            game.Submit(new TapForMana(0, artificer.InstanceId, 0));
            game.Submit(new CastSpell(0, rock.InstanceId));
            Finish(game);
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void TheElderDragonWarStartsAtAnyChapter(int chapter)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            var war = game.Cast(0, Real("The Elder Dragon War"), "CCRR");
            game.PassAround();
            Assert.That((game.State.PendingChoice != null, game.Options.Count), Is.EqualTo((true, 3)));
            game.Choose(game.Options.FindIndex(o => o.Contains(chapter.ToString())));
            Assert.That((war.GetCounters("lore"), game.State.Stack.Count), Is.EqualTo((chapter, 1)));
            if (chapter == 2)
            {
                game.PassAround();
                for (var i = 0; i < 2; i++) game.Choose(game.Options.FindIndex(o => o.Contains("Forest")));
                game.Choose(game.Options.Count - 1);
            }
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Graveyard.Count(c => c.Name == "Forest"), game.Player(0).Hand.Count, game.Named(0, "Dragon").Count, war.Zone),
                Is.EqualTo((chapter == 1 ? 38 : 40, chapter == 2 ? 2 : 0, 3, chapter == 3 ? 1 : 0, chapter == 3 ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void VerixBladewingBringsKaroxWithAKicker(bool isKicked)
        {
            var game = new TestGame().Main();
            var verix = game.Put(0, Real("Verix Bladewing"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCRR");
            game.Submit(new CastSpell(0, verix.InstanceId, option: isKicked ? "Kicker" : null));
            Finish(game);
            var karox = game.Named(0, "Karox Bladewing");
            Assert.That(karox.Count, Is.EqualTo(isKicked ? 1 : 0));
            if (isKicked) Assert.That((karox[0].Effective.HasType("Legendary"), Stats(karox[0]), karox[0].HasKeyword(Keyword.Flying), karox[0].Effective.HasType("Dragon")), Is.EqualTo((true, (4, 4), true, true)));
        }

        [Test]
        public void RedirectTurnsACounterspellToItself()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, Bear, "CG");
            HandOver(game, 1);
            var counter = game.Cast(1, Instant("Counter target spell.", "{U}"), "U", On(bear));
            HandOver(game, 0);
            var redirect = game.Cast(0, Real("Redirect"), "UU", On(counter));
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            var options = string.Join("; ", game.Options);
            Assert.That((game.Options.Count, options.Contains("Redirect"), options.Contains("Counter target")), Is.EqualTo((2, true, false)), options);
            game.Choose(game.Options.FindIndex(o => o.Contains("Redirect")));
            Finish(game);
            Assert.That((bear.Zone, counter.Zone, redirect.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void RedirectMayMoveAnAura()
        {
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(0, Named("Two", 2, 2)));
            var aura = game.Cast(1, Aura("Enchant creature\nEnchanted creature gets +3/+3."), "G", On(one));
            HandOver(game, 0);
            game.Cast(0, Real("Redirect"), "UU", On(aura));
            game.PassAround();
            Finish(game, "Two");
            Assert.That((aura.AttachedToId, Stats(two), aura.ControllerId), Is.EqualTo(((int?)two.InstanceId, (5, 5), 1)));
        }

        [Test]
        public void TurnToFrogLeavesWhatComesLater()
        {
            var game = new TestGame().Main();
            var knight = game.Put(1, MockDecks.Card("Knight", "{W}", "Legendary Artifact Creature — Human Knight", "Flying\nThis creature gets +1/+1.", 4, 4));
            Effects(game).AddCounters(knight.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Cast(0, Instant("Target creature has base power and toughness 7/7 until end of turn."), "G", On(knight));
            Finish(game);
            game.Cast(0, Real("Turn to Frog"), "CU", On(knight));
            Finish(game);
            Assert.That((Stats(knight), knight.HasKeyword(Keyword.Flying), string.Join("", knight.Effective.Colors)), Is.EqualTo(((2, 2), false, "U")));
            Assert.That(new[] { "Legendary", "Artifact", "Creature", "Frog", "Human", "Knight" }.Select(knight.Effective.HasType), Is.EqualTo(new[] { true, true, true, true, false, false }));
            game.Cast(0, Instant("Target creature gains trample until end of turn."), "G", On(knight));
            Finish(game);
            game.Cast(0, Instant("Target creature has base power and toughness 5/5 until end of turn."), "G", On(knight));
            Finish(game);
            Assert.That((knight.HasKeyword(Keyword.Trample), Stats(knight)), Is.EqualTo((true, (6, 6))));
        }

        [Test]
        public void AGodThatIsAFrogStaysWithoutAbilities()
        {
            var game = new TestGame().Main();
            var god = game.Put(0, Real("Purphoros, God of the Forge"));
            var devotion = game.Put(0, MockDecks.Card("Devotion", "{R}{R}{R}{R}", "Enchantment", ""));
            Assert.That(god.IsCreature, Is.True);
            game.Cast(0, Real("Turn to Frog"), "CU", On(god));
            Finish(game);
            Assert.That((Stats(god), god.HasKeyword(Keyword.Indestructible), god.Effective.HasType("Legendary"), god.Effective.HasType("Enchantment"), string.Join("", god.Effective.Colors)), Is.EqualTo(((1, 1), false, true, true, "U")));
            Effects(game).Destroy(new[] { devotion.InstanceId });
            game.Notice();
            Assert.That((god.IsCreature, god.Effective.Triggers.Count, string.Join("", god.Effective.Colors)), Is.EqualTo((false, 0, "U")));
        }

        [TestCase("card", true)]
        [TestCase("token", false)]
        [TestCase("land", false)]
        public void ReleaseToTheWindIsForTheOwner(string what, bool isCast)
        {
            var game = new TestGame().Main();
            var bear = what == "token" ? game.State.GetCard(Effects(game).CreateTokens(1, Bear, 1, false).Single()) : game.Put(1, what == "land" ? Forest : Named("Beast", 3, 3));
            var release = game.Put(0, Real("Release to the Wind"), ZoneType.Hand);
            game.GiveMana(0, "CCU");
            if (what == "land")
            {
                game.AssertRejected(new CastSpell(0, release.InstanceId, targets: new[] { On(bear) }), "");
                return;
            }
            game.Submit(new CastSpell(0, release.InstanceId, targets: new[] { On(bear) }));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId), Is.EqualTo(isCast));
            if (!isCast) return;
            game.Submit(new CastSpell(1, bear.InstanceId));
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void KiorasEmblemIsThereBeforeHerOctopuses()
        {
            var game = new TestGame().Main();
            var kiora = game.Put(0, Real("Kiora, Master of the Depths"));
            game.Use(0, kiora, "+1");
            Finish(game);
            Assert.That(kiora.GetCounters(CounterType.Loyalty), Is.EqualTo(5), "It works without targets.");
            Effects(game).AddCounters(kiora.InstanceId, CounterType.Loyalty, 5);
            var victims = Enumerable.Range(0, 3).Select(i => game.Put(1, Named("Victim " + i, 1, 1))).ToList();
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Use(0, kiora, "-8");
            game.PassAround();
            for (var i = 0; i < 30 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Victim") && game.State.Battlefield.Any(c => o.Contains(c.Name)) || o == "Yes")));
            }
            Assert.That((game.Named(0, "Octopus").Count, victims.Count(v => v.Zone == ZoneType.Graveyard)), Is.EqualTo((3, 1)), "All three were announced at the same time, and here each chose the first victim.");
        }

        [TestCase(5, -9, 1)]
        [TestCase(0, -9, 0)]
        public void MarkovPurifierOnlyAsksWhetherYouGained(int gained, int lost, int cards)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Markov Purifier"));
            if (gained > 0) Effects(game).ChangeLife(0, gained);
            Effects(game).ChangeLife(0, lost);
            game.AdvanceTo(TurnStep.EndStep, 0);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "CC");
            Finish(game, "Pay", "Yes");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [TestCase("graveyard", 2, 3)]
        [TestCase("exile", 2, 3)]
        [TestCase("hand", 0, 1)]
        [TestCase("humility", 0, 1)]
        public void SkullbriarKeepsItsCounters(string where, int kept, int power)
        {
            var game = new TestGame().Main();
            var skullbriar = game.Put(0, Real("Skullbriar, the Walking Grave"));
            Effects(game).AddCounters(skullbriar.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(skullbriar.InstanceId, "charge", 1);
            var humility = where == "humility" ? game.Put(1, Real("Humility")) : null;
            Effects(game).MoveCards(new[] { skullbriar.InstanceId }, where == "hand" ? ZoneType.Hand : where == "exile" ? ZoneType.Exile : ZoneType.Graveyard);
            Assert.That((Counters(skullbriar), skullbriar.Effective.Power, skullbriar.GetCounters("charge")), Is.EqualTo((kept, power, kept / 2)));
            if (humility != null) Effects(game).MoveCards(new[] { humility.InstanceId }, ZoneType.Exile);
            game.Put(0, Real("Doubling Season"));
            foreach (var request in Effects(game).PutOntoBattlefield(skullbriar.InstanceId, 0, false)) Assert.Fail(request.Prompt);
            game.Notice();
            Assert.That((Counters(skullbriar), Stats(skullbriar)), Is.EqualTo((kept, (power, power))), "They stay on it and are not put there again.");
        }

        [Test]
        public void ACopyOfSkullbriarKeepsThemOnce()
        {
            var game = new TestGame().Main();
            var (skullbriar, bear) = (game.Put(0, Real("Skullbriar, the Walking Grave")), game.Put(0, Bear));
            Effects(game).BecomeCopy(bear.InstanceId, skullbriar.FaceToCopy, Duration.Permanent);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Graveyard);
            Assert.That((bear.Name, Counters(bear)), Is.EqualTo(("Bear", 2)));
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            Assert.That(Counters(bear), Is.EqualTo(0));
        }

        [TestCase("creature,enchantment,walker", 40, 0)]
        [TestCase("creature,walker", 38, 1)]
        [TestCase("", 34, 3)]
        public void InvokeDespairGoesThroughAllThree(string has, int life, int cards)
        {
            var game = new TestGame().Main();
            var things = new[] { ("creature", Bear), ("enchantment", Enchantment("Flying creatures get +1/+1.".Replace("Flying c", "C"))), ("walker", Planeswalker(3)) };
            var there = things.Where(t => has.Contains(t.Item1)).Select(t => game.Put(1, t.Item2)).ToList();
            game.Put(1, Artifact("Rock"));
            var spell = game.Cast(0, Real("Invoke Despair"), "CBBBB", At(1));
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((there.Count(c => c.Zone == ZoneType.Graveyard), game.Player(1).Life, game.Player(0).Hand.Count - hand, game.Player(1).Battlefield.Count), Is.EqualTo((there.Count, life, cards, 1)));
        }

        [TestCase("cast", 0)]
        [TestCase("put", 1)]
        public void AngelOfTheDireHourMustBeCastFromTheHand(string what, int attackers)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            HandOver(game, 1);
            var angel = game.Put(1, Real("Angel of the Dire Hour"), ZoneType.Hand);
            game.GiveMana(1, "CCCCCWW");
            if (what == "cast") game.Submit(new CastSpell(1, angel.InstanceId));
            else foreach (var request in Effects(game).PutOntoBattlefield(angel.InstanceId, 1, false)) Assert.Fail(request.Prompt);
            Finish(game);
            Assert.That((angel.Zone, bear.Zone == ZoneType.Battlefield ? 1 : 0), Is.EqualTo((ZoneType.Battlefield, attackers)));
        }

        [TestCase(true, true, true)]
        [TestCase(false, true, false)]
        [TestCase(true, false, false)]
        public void CoalitionVictoryCountsEveryTypeAndColor(bool hasLands, bool hasColors, bool wins)
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Triome", "", "Land — Plains Island Swamp", ""));
            game.Put(0, MockDecks.Card("Taiga", "", hasLands ? "Land — Mountain Forest" : "Land — Mountain", ""));
            game.Put(0, MockDecks.Creature("Four Colors", "{W}{U}{B}{R}", "Bear", 1, 1));
            game.Put(hasColors ? 0 : 1, Bear);
            game.Cast(0, Real("Coalition Victory"), "CCCWUBRG");
            Finish(game);
            Assert.That(game.State.IsGameOver, Is.EqualTo(wins));
        }

        [Test]
        public void ScavengeCountsThePowerInTheGraveyard()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var goyf = game.Put(0, TestCards.WithStats(MockDecks.Card("Heap", "{G}", "Creature — Lhurgoyf", "Heap's power and toughness are each equal to the number of creature cards in your graveyard.\nScavenge {G}"), "*", "*"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new ActivateAbility(0, goyf.InstanceId, 0, new[] { On(bear) }));
            Assert.That(goyf.Zone, Is.EqualTo(ZoneType.Exile));
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(3));
        }

        [Test]
        public void HexproofFromAbilitiesDoesNotStopASpell()
        {
            var game = new TestGame().Main();
            var drake = game.Put(1, Real("Volatile Stormdrake"));
            var shooter = game.Put(0, Creature(1, 1, "{0}: This creature deals 1 damage to target creature."));
            game.AssertRejected(new ActivateAbility(0, shooter.InstanceId, 0, new[] { On(drake) }), "");
            game.Cast(0, Instant("Tap target creature."), "G", On(drake));
            Finish(game);
            Assert.That(drake.IsTapped, Is.True, "This is also so when the spell resolves.");
        }

        [Test]
        public void AutumnsVeilStopsABlueSpellThatIsOnTheStackAlready()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(0, Bear);
            var spell = game.Cast(1, Instant("Return target creature to its owner's hand.\nDraw a card.", "{U}"), "U", On(bear));
            var hand = game.Player(1).Hand.Count;
            HandOver(game, 0);
            game.Cast(0, Real("Autumn's Veil"), "G");
            Finish(game);
            Assert.That((bear.Zone, spell.Zone, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, hand)));
        }

        // ---------------------------------------------------------------- 8941 to 8992

        [TestCase("one", 2)]
        [TestCase("two", 3)]
        [TestCase("not a commander", 1)]
        public void DungeonDelverTriggersTheSameRoomAgain(string what, int times)
        {
            var game = new TestGame().Main();
            game.Put(0, Bear, isCommander: what != "not a commander");
            game.Put(0, Real("Dungeon Delver"));
            if (what == "two") game.Put(0, Real("Hama Pashar, Ruin Seeker"));
            var map = game.Put(0, MockDecks.Card("Map", "{0}", "Enchantment", "{0}: Venture into the dungeon."));
            game.Use(0, map, "Venture");
            game.PassAround();
            game.Choose(game.Options.FindIndex(o => o.Contains("Lost Mine")));
            Assert.That((game.State.Stack.Count, Dungeons.FindRoom(game.Player(0)).Name), Is.EqualTo((times, "Cave Entrance")));
        }

        [TestCase("graveyard", true)]
        [TestCase("hand", false)]
        public void EdgarsArtifactEntersTapped(string from, bool isTapped)
        {
            var game = new TestGame().Main();
            var edgar = game.Put(0, Real("Edgar, Master Machinist"));
            var rock = game.Put(0, Artifact("Rock"), from == "hand" ? ZoneType.Hand : ZoneType.Graveyard);
            var second = game.Put(0, Artifact("Second"), ZoneType.Graveyard);
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, rock.InstanceId));
            // It does not matter whether Edgar is still there.
            Effects(game).Destroy(new[] { edgar.InstanceId });
            Finish(game);
            Assert.That((rock.Zone, rock.IsTapped), Is.EqualTo((ZoneType.Battlefield, isTapped)));
            game.AssertRejected(new CastSpell(0, second.InstanceId), "");
        }

        [Test]
        public void EdgarCastsOnceDuringEachOfYourTurns()
        {
            var game = new TestGame().Main();
            var edgar = game.Put(0, Real("Edgar, Master Machinist"));
            var cards = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Card("Trap " + i, "{1}", "Artifact", "Flash"), ZoneType.Graveyard)).ToList();
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            Finish(game);
            game.AssertRejected(new CastSpell(0, cards[1].InstanceId), "");
            GoTo(game, TurnStep.PrecombatMain, 1);
            HandOver(game, 0);
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, cards[1].InstanceId), "");
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, cards[1].InstanceId));
            Finish(game);
            Assert.That(cards[1].Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Put(0, MockDecks.Card("Engine", "{X}{3}", "Artifact", ""));
            game.Attack((edgar, At(1)));
            Finish(game);
            Assert.That(edgar.Effective.Power, Is.EqualTo(2 + 3), "X is 0 on the battlefield.");
        }

        [TestCase("theirs", 1, 3, 0)]
        [TestCase("mine", 0, 3, 1)]
        [TestCase("none", -1, 0, 0)]
        [TestCase("indestructible", 1, 3, 0)]
        [TestCase("gone", -1, 0, 0)]
        [TestCase("an army", 1, 4, 0)]
        public void AzogMakesTheControllerAmass(string what, int player, int size, int cards)
        {
            var game = new TestGame().Main();
            var ogre = what == "none" ? null : game.Put(what == "mine" ? 0 : 1, Creature(3, 3, what == "indestructible" ? "Indestructible" : ""));
            var army = what == "an army" ? game.Put(1, MockDecks.Creature("Old Army", "{B}", "Orc Army", 1, 1)) : null;
            game.Cast(0, Real("Azog, Moria's Ruin"), "CCB");
            var hand = game.Player(0).Hand.Count;
            game.PassAround();
            if (game.State.PendingChoice != null) game.Choose(ogre == null ? 0 : game.Options.FindIndex(o => o.Contains(ogre.Name)));
            if (what == "gone") Effects(game).MoveCards(new[] { ogre.InstanceId }, ZoneType.Exile);
            Finish(game);
            var armies = game.State.Battlefield.Where(c => c.Effective.HasType("Army")).ToList();
            Assert.That((armies.Count(c => c != army), game.Player(0).Hand.Count - hand), Is.EqualTo((player >= 0 && army == null ? 1 : 0, cards)));
            if (player < 0) return;
            Assert.That((armies[0].ControllerId, armies[0].Effective.Power, armies[0].Effective.HasType("Goblin"), armies[0].Effective.HasType("Orc")), Is.EqualTo((player, size, true, army != null)));
            Assert.That(ogre.Zone, Is.EqualTo(what == "indestructible" ? ZoneType.Battlefield : ZoneType.Graveyard));
        }

        [Test]
        public void GarruksEmblemStaysWithoutItsMaker()
        {
            var game = new TestGame().Main(1);
            var garruk = game.Put(1, Real("Garruk, Apex Predator"));
            Effects(game).AddCounters(garruk.InstanceId, CounterType.Loyalty, 5);
            game.Use(1, garruk, "-8", At(2));
            Finish(game);
            var walker = game.Put(2, Planeswalker(9));
            game.Submit(new Concede(1));
            GoTo(game, TurnStep.PrecombatMain, 3);
            var (one, two) = (game.Put(3, Bear), game.Put(3, Bear));
            game.Attack((one, At(2)), (two, On(walker)));
            Finish(game);
            Assert.That((Stats(one), one.HasKeyword(Keyword.Trample), Stats(two)), Is.EqualTo(((7, 7), true, (2, 2))));
        }

        [TestCase(true, 44)]
        [TestCase(false, 40)]
        public void GarrukNeedsALegalTargetToGainLife(bool isThere, int life)
        {
            var game = new TestGame().Main();
            var garruk = game.Put(0, Real("Garruk, Apex Predator"));
            var other = game.Put(1, Real("Garruk, Apex Predator"));
            game.Use(0, garruk, "Destroy another target planeswalker", On(other));
            Finish(game);
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Graveyard));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var wall = game.Put(1, Creature(0, 4));
            game.Use(0, garruk, "-3", On(wall));
            if (!isThere) Effects(game).MoveCards(new[] { wall.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(life));
        }

        [Test]
        public void AbnormalEnduranceWorksOnce()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Take(game, 0, bear);
            game.Cast(0, Real("Abnormal Endurance"), "CB", On(bear));
            Finish(game);
            Kill(game, bear);
            Assert.That((bear.Zone, bear.ControllerId, bear.IsTapped, Stats(bear)), Is.EqualTo((ZoneType.Battlefield, 1, true, (2, 2))));
            Kill(game, bear);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(true, 0, ZoneType.Exile)]
        [TestCase(false, 1, ZoneType.Hand)]
        public void BitingPalmNinjaSetsOffASecondAbility(bool pays, int counters, ZoneType zone)
        {
            var game = new TestGame().Main();
            var ninja = game.Cast(0, Real("Biting-Palm Ninja"), "CCB");
            Finish(game);
            Assert.That(ninja.HasKeyword(Keyword.Menace), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            EmptyHand(game, 1);
            var (card, land) = (game.Put(1, Bear, ZoneType.Hand), game.Put(1, Forest, ZoneType.Hand));
            game.Fight(ninja, At(1));
            game.PassAround();
            game.PassAround();
            Answer(game, pays ? "Yes" : "No");
            Assert.That((game.State.Stack.Count, card.Zone), Is.EqualTo((pays ? 1 : 0, ZoneType.Hand)));
            Finish(game);
            Assert.That((ninja.GetCounters("Menace") + ninja.GetCounters("menace"), card.Zone, land.Zone), Is.EqualTo((counters, zone, ZoneType.Hand)));
        }

        [Test]
        public void LeadersTalentGetsOneLevelAfterTheOther()
        {
            var game = new TestGame().Main();
            var talent = game.Put(0, Real("Leader's Talent"));
            var (bear, plain) = (game.Put(0, Bear), game.Put(0, Bear));
            game.GiveMana(0, "CCCCCCCWWW");
            game.AssertRejected(new ActivateAbility(0, talent.InstanceId, talent.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Level 3"))), "");
            game.Use(0, talent, "Level 2");
            Finish(game);
            game.AssertRejected(new ActivateAbility(0, talent.InstanceId, talent.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Level 2"))), "");
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            Effects(game).MoveCards(new[] { bear.InstanceId, plain.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Use(0, talent, "Level 3");
            Finish(game);
            var third = game.Put(0, Bear);
            var spell = game.Cast(0, Sorcery("Draw a card."), "G");
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That(Counters(third), Is.EqualTo(1), "It does not wait for the spell.");
        }

        [Test]
        public void WightOfPrecinctSixDoesNotSaveItself()
        {
            var game = new TestGame().Main();
            var wight = game.Put(0, Real("Wight of Precinct Six"));
            game.Put(1, Bear, ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            var bear = game.Put(1, Bear);
            Assert.That(Stats(wight), Is.EqualTo((2, 2)));
            Effects(game).DealDamage(bear.InstanceId, new[] { On(wight), On(bear) }, 2);
            game.Notice();
            Assert.That((wight.Zone, bear.Zone, wight.Effective.Power), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)));
        }

        [TestCase("", 3)]
        [TestCase("doubled", 6)]
        [TestCase("countered", 3)]
        public void GeometersArthropodUsesTheXOfTheSpell(string what, int seen)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Geometer's Arthropod"));
            var top = Enumerable.Range(0, 8).Select(i => game.PutOnTop(0, Named("Top " + i, 1, 1))).ToList();
            var hydra = game.Put(0, MockDecks.Creature("Hydra", "{X}{G}", "Hydra", 0, 0, "This creature enters with X +1/+1 counters on it."), ZoneType.Hand);
            game.GiveMana(0, "CCCG");
            if (what == "doubled") game.Put(0, Real("Unbound Flourishing"));
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 3));
            // The one that doubles X resolves first.
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Arthropod")));
            if (what == "countered") Effects(game).CounterSpell(hydra.InstanceId);
            while (game.State.PendingChoice == null) game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(seen));
            Finish(game);
            Assert.That((top.Count(c => c.Zone == ZoneType.Hand), Counters(hydra)), Is.EqualTo((1, what == "countered" ? 0 : seen)));
        }

        [TestCase(1, 0, 1)]
        [TestCase(0, 1, 0)]
        [TestCase(2, 2, 1)]
        public void KothophedCaresAboutTheOwner(int owner, int controller, int cards)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kothophed, Soul Hoarder"));
            var bear = game.Put(owner, Bear);
            if (owner != controller) Take(game, controller, bear);
            var hand = game.Player(0).Hand.Count;
            Kill(game, bear);
            // The Aura that took it belongs to whoever controls the creature.
            if (owner != controller && controller != 0) cards++;
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((cards, 40 - cards)));
        }

        [TestCase(ZoneType.Command, "CCCCG")]
        [TestCase(ZoneType.Hand, "G")]
        public void MythUnboundLowersTheCostEverywhere(ZoneType zone, string mana)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Myth Unbound"));
            var commander = game.Put(0, MockDecks.Commander("Chief", "{2}{G}", "Elf", 2, 2, "G"), ZoneType.Command, isCommander: true);
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, i == 0 ? "CCG" : "CCCG");
                game.Submit(new CastSpell(0, commander.InstanceId));
                Finish(game);
                var hand = game.Player(0).Hand.Count;
                Effects(game).MoveCards(new[] { commander.InstanceId }, ZoneType.Command);
                Finish(game);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
            }
            if (zone == ZoneType.Hand)
            {
                Effects(game).MoveCards(new[] { commander.InstanceId }, ZoneType.Hand);
                game.Notice();
                if (game.State.PendingChoice != null) game.Choose(1);
            }
            // It was cast twice from the command zone, so it costs {2} less than its {2}{G}, with the tax of {4} or without it.
            game.GiveMana(0, mana);
            Assert.That(commander.Zone, Is.EqualTo(zone));
            game.Submit(new CastSpell(0, commander.InstanceId));
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
        }

        [Test]
        public void MythUnboundAlsoHelpsWhoeverElseCastsYourCommander()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Myth Unbound"));
            var commander = game.Put(0, MockDecks.Commander("Chief", "{2}{G}", "Elf", 2, 2, "G"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "CCG");
            game.Submit(new CastSpell(0, commander.InstanceId));
            Finish(game);
            Effects(game).MoveCards(new[] { commander.InstanceId }, ZoneType.Graveyard);
            Finish(game, "Leave", "No");
            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Graveyard));
            HandOver(game, 1);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Cast(1, Sorcery("You may cast target creature card from an opponent's graveyard this turn."), "G", On(commander));
            Finish(game);
            game.GiveMana(1, "CG");
            game.Submit(new CastSpell(1, commander.InstanceId));
            Assert.That((game.State.Stack.Count, game.Player(1).ManaPool.Total), Is.EqualTo((1, 0)));
        }

        [TestCase(ZoneType.Battlefield, false, 38)]
        [TestCase(ZoneType.Graveyard, true, 38)]
        [TestCase(ZoneType.Graveyard, false, 40)]
        [TestCase(ZoneType.Hand, true, 40)]
        public void QuakebringerWorksFromTheGraveyardWithAGiant(ZoneType zone, bool hasGiant, int life)
        {
            var game = new TestGame().Main(3);
            var giant = game.Put(0, Real("Quakebringer"), zone);
            if (hasGiant) game.Put(0, Named("Friend", 3, 3, "Giant"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(3).Life, game.Player(0).Life), Is.EqualTo((life, life, 40)));
            Effects(game).ChangeLife(1, 5);
            Assert.That(game.Player(1).Life, Is.EqualTo(zone == ZoneType.Battlefield ? life : life + 5));
        }

        [TestCase("own", 6)]
        [TestCase("other", 3)]
        [TestCase("no damage", 0)]
        [TestCase("put", 0)]
        [TestCase("clone", 0)]
        public void BloodlordOfVaasgothAddsUp(string what, int counters)
        {
            var game = new TestGame().Main();
            var lord = game.Put(0, Real("Bloodlord of Vaasgoth"));
            if (what != "no damage") Effects(game).DealDamage(lord.InstanceId, At(2), 1);
            var next = what == "own" || what == "no damage" ? Real("Bloodlord of Vaasgoth") : what == "clone" ? Real("Clone") : Named("Bat", 1, 1, "Vampire");
            CardInstance card;
            if (what == "put")
            {
                card = game.Put(0, next, ZoneType.Hand);
                foreach (var request in Effects(game).PutOntoBattlefield(card.InstanceId, 0, false)) Assert.Fail(request.Prompt);
            }
            else card = game.Cast(0, next, "CCCCCCBBUUG");
            Finish(game, "Bloodlord");
            // As a copy it has the bloodthirst that is printed on the Bloodlord.
            Assert.That(Counters(card), Is.EqualTo(what == "clone" ? 3 : counters));
        }

        [Test]
        public void ThranduilUsesAbilitiesOfBuriedElvesAsHisOwn()
        {
            var game = new TestGame().Main();
            var thranduil = game.Put(0, Real("Thranduil, the Elvenking"));
            var elf = game.Put(0, MockDecks.Creature("Galdor", "{G}", "Elf", 1, 1, "{1}, Sacrifice Galdor: You gain 4 life.\n{G}: Put a +1/+1 counter on Galdor."), ZoneType.Graveyard);
            game.Put(0, MockDecks.Creature("Human", "{G}", "Human", 1, 1, "{0}: You gain 9 life."), ZoneType.Graveyard);
            game.Put(1, MockDecks.Creature("Their Elf", "{G}", "Elf", 1, 1, "{0}: You gain 9 life."), ZoneType.Graveyard);
            Assert.That(thranduil.Effective.Activated.Count, Is.EqualTo(2));
            game.GiveMana(0, "GC");
            game.Use(0, thranduil, "+1/+1 counter");
            Finish(game);
            Assert.That((Counters(thranduil), Counters(elf)), Is.EqualTo((1, 0)));
            game.Use(0, thranduil, "You gain 4 life");
            Finish(game);
            Assert.That((thranduil.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 44)));
        }

        [Test]
        public void ScourgeOfNelTothIsCastFromTheGraveyardInItsTime()
        {
            var game = new TestGame().Main();
            var scourge = game.Put(0, Real("Scourge of Nel Toth"), ZoneType.Graveyard);
            var one = game.Put(0, Bear);
            game.GiveMana(0, "BB");
            var cast = new CastSpell(0, scourge.InstanceId, option: "Cast from the graveyard");
            game.AssertRejected(cast, "");
            var two = game.Put(0, Bear);
            game.Submit(cast);
            Answer(game);
            Assert.That((one.Zone, two.Zone, scourge.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Stack)));
            HandOver(game, 1);
            game.Cast(1, TestCards.Counterspell, "UU", On(scourge));
            Finish(game);
            Assert.That(scourge.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DreadLinnormsAdventureNeedsNoTappedCreature()
        {
            var game = new TestGame().Main();
            var linnorm = game.Put(0, Two("Dread Linnorm"), ZoneType.Hand);
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "CCCG");
            game.Submit(new CastSpell(0, linnorm.InstanceId, linnorm.PlayableFaces.Last(), new[] { On(bear) }));
            Finish(game);
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Hexproof), linnorm.Zone), Is.EqualTo((2, true, ZoneType.Exile)));
            game.GiveMana(0, "CCCCCCG");
            game.Submit(new CastSpell(0, linnorm.InstanceId));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var (weak, strong) = (game.Put(1, Creature(3, 9)), game.Put(1, Creature(4, 4)));
            game.Attack((linnorm, At(1)));
            game.PassAround();
            Assert.That((ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(weak.InstanceId, linnorm.InstanceId)) == null, ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(strong.InstanceId, linnorm.InstanceId)) == null),
                Is.EqualTo((false, true)));
        }

        [TestCase("new target", 0)]
        [TestCase("same target", 1)]
        [TestCase("nobody died", 1)]
        public void MaliciousAfflictionCopiesItselfOnce(string what, int left)
        {
            var game = new TestGame().Main();
            if (what != "nobody died") Kill(game, game.Put(2, Bear));
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(1, Named("Two", 1, 1)));
            game.Cast(0, Real("Malicious Affliction"), "BB", On(one));
            Assert.That(game.State.Stack.Count, Is.EqualTo(what == "nobody died" ? 1 : 2));
            game.PassAround();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(what == "new target" ? "Two" : "Keep"))));
            Assert.That(game.State.Stack.Count, Is.EqualTo(what == "nobody died" ? 0 : 2), "The copy was not cast.");
            Finish(game);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, left == 0 ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [Test]
        public void VampireHexmageEndsPlaneswalkersAndWakesMaritLage()
        {
            var game = new TestGame().Main();
            var (walker, depths) = (game.Put(1, Planeswalker(5)), game.Put(0, Real("Dark Depths")));
            Effects(game).AddCounters(depths.InstanceId, "ice", 10 - depths.GetCounters("ice"));
            foreach (var target in new[] { walker, depths })
            {
                var hexmage = game.Put(0, Real("Vampire Hexmage"));
                game.Use(0, hexmage, "Remove all counters", On(target));
                Finish(game);
                Assert.That((hexmage.Zone, target.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            }
            Assert.That(game.Named(0, "Marit Lage").Count, Is.EqualTo(1));
        }

        [Test]
        public void SylvanAdvocateMakesLandsThatFightLarger()
        {
            var game = new TestGame().Main();
            var advocate = game.Put(0, Real("Sylvan Advocate"));
            var land = game.Put(0, MockDecks.Card("Grove", "", "Land Creature — Forest Dryad", "", 1, 1));
            var plain = Enumerable.Range(0, 5).Select(_ => game.Put(0, Forest)).ToList();
            var bear = game.Put(0, Bear);
            Assert.That((Stats(advocate), Stats(land), Stats(bear)), Is.EqualTo(((4, 5), (3, 3), (2, 2))));
            Effects(game).DealDamage(bear.InstanceId, On(land), 2);
            game.Notice();
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
            Effects(game).MoveCards(new[] { plain[0].InstanceId }, ZoneType.Hand);
            game.Notice();
            Assert.That((land.Zone, Stats(advocate)), Is.EqualTo((ZoneType.Graveyard, (2, 3))));
        }

        [TestCase(false, 5)]
        [TestCase(true, 3)]
        public void TamiyoIsCompleatedByLife(bool paysLife, int loyalty)
        {
            var game = new TestGame().Main();
            var tamiyo = game.Cast(0, Real("Tamiyo, Compleated Sage"), paysLife ? "CCGU" : "CCGGU");
            Finish(game);
            Assert.That((tamiyo.GetCounters(CounterType.Loyalty), game.Player(0).Life), Is.EqualTo((loyalty, paysLife ? 38 : 40)));
            var (two, three) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, MockDecks.Creature("Three", "{3}", "Bear", 3, 3), ZoneType.Graveyard));
            var index = tamiyo.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("mana value X"));
            game.AssertRejected(new ActivateAbility(0, tamiyo.InstanceId, index, new[] { On(three) }, x: 2), "");
            game.Submit(new ActivateAbility(0, tamiyo.InstanceId, index, new[] { On(two) }, x: 2));
            Finish(game);
            Assert.That((tamiyo.GetCounters(CounterType.Loyalty), two.Zone, game.Named(0, "Bear").Count(c => c.IsToken)), Is.EqualTo((loyalty - 2, ZoneType.Exile, 1)));
        }

        [Test]
        public void TamiyosNotebookHelps()
        {
            var game = new TestGame().Main();
            var tamiyo = game.Put(0, Real("Tamiyo, Compleated Sage"));
            Effects(game).AddCounters(tamiyo.InstanceId, CounterType.Loyalty, 5);
            game.Use(0, tamiyo, "-7");
            Finish(game);
            var book = game.Named(0, "Tamiyo's Notebook").Single();
            Assert.That((book.Effective.HasType("Legendary"), book.Effective.HasType("Artifact"), book.Effective.HasType("Book"), book.Effective.Colors.Count), Is.EqualTo((true, true, true, 0)));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, book, "Draw a card");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
            game.Cast(0, MockDecks.Card("Rock", "{3}", "Artifact", ""), "C");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [TestCase(ZoneType.Hand, 0, 1)]
        [TestCase(ZoneType.Hand, 2, 3)]
        [TestCase(ZoneType.Exile, 0, 2)]
        public void ImpendingFluxCountsItself(ZoneType from, int others, int damage)
        {
            var game = new TestGame().Main();
            var flux = game.Put(0, Real("Impending Flux"), ZoneType.Hand);
            var (mine, theirs) = (game.Put(0, Creature(1, 9)), game.Put(2, Creature(1, 9)));
            if (from == ZoneType.Exile)
            {
                game.GiveMana(0, "CC");
                game.Submit(new ActivateAbility(0, flux.InstanceId, 0));
                Finish(game);
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
            for (var i = 0; i < others; i++)
            {
                var spell = game.Put(0, TestCards.Sorcery("Draw a card.\nFlashback {G}"), ZoneType.Graveyard);
                game.GiveMana(0, "G");
                game.Submit(new CastSpell(0, spell.InstanceId, option: "Flashback"));
                Finish(game);
            }
            game.GiveMana(0, from == ZoneType.Exile ? "CRR" : "CCR");
            var way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == flux.InstanceId);
            game.Submit(way);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(3).Life, game.Player(0).Life, theirs.DamageMarked, mine.DamageMarked), Is.EqualTo((40 - damage, 40 - damage, 40, damage, 0)));
        }

        [Test]
        public void ChoreographedSparksCopiesACreatureForOneTurn()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, Creature(2, 2, "Whenever a token you control enters, you gain 1 life."), "G");
            var bolt = game.Cast(0, Instant("Target player loses 3 life."), "G", At(1));
            var sparks = game.Put(0, Real("Choreographed Sparks"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, sparks.InstanceId, targets: new[] { On(bolt), On(bear) }, modes: new[] { 0, 1 }));
            game.PassAround();
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("P2"))));
            }
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 37)));
            var copies = game.Player(0).Battlefield.Where(c => c.IsCreature).ToList();
            Assert.That((copies.Count, copies.Count(c => c.IsToken && c.HasKeyword(Keyword.Haste)), copies.Count(c => !c.IsToken && !c.HasKeyword(Keyword.Haste))), Is.EqualTo((2, 1, 1)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsCreature), bear.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [TestCase("First strike", "first", "")]
        [TestCase("Double strike", "first", "Double strike")]
        [TestCase("First strike, swampwalk", "swampwalk", "First strike")]
        [TestCase("", "first", "")]
        public void UrborgTakesOneOfTheTwo(string has, string takes, string left)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2, has));
            var urborg = game.Put(0, Real("Urborg"));
            game.Use(0, urborg, "loses first strike", On(bear));
            Finish(game, "loses " + takes);
            Assert.That(string.Join(", ", bear.Effective.Keywords), Is.EqualTo(left).IgnoreCase);
        }

        [TestCase(3, 1)]
        [TestCase(2, 4)]
        public void VedalkenHumiliatorCountsArtifactsTwice(int later, int power)
        {
            var game = new TestGame().Main();
            var humiliator = game.Put(0, Real("Vedalken Humiliator"));
            var rocks = Enumerable.Range(0, 3).Select(_ => game.Put(0, Artifact("Rock"))).ToList();
            var (bear, own) = (game.Put(2, Creature(4, 4, "Flying")), game.Put(0, Creature(4, 4, "Flying")));
            game.Attack((humiliator, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (later < 3) Effects(game).Destroy(new[] { rocks[0].InstanceId });
            Finish(game);
            Effects(game).Destroy(rocks.Select(r => r.InstanceId).ToList());
            var newcomer = game.Put(2, Creature(4, 4, "Flying"));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Flying), Stats(own), Stats(newcomer), newcomer.HasKeyword(Keyword.Flying)), Is.EqualTo(((power, power), power == 4, (4, 4), (4, 4), true)));
        }

        [Test]
        public void CurseOfMisfortunesNeverBringsTheSameCurseTwice()
        {
            var game = new TestGame().Main(3);
            var curse = game.Put(0, Real("Curse of Misfortunes"));
            Effects(game).AttachToPlayer(curse.InstanceId, 2);
            CardDefinition Other(string name) => MockDecks.Card(name, "{B}", "Enchantment — Aura Curse", "Enchant player\nAt the beginning of enchanted player's upkeep, that player loses 1 life.");
            for (var i = 0; i < 4; i++) foreach (var card in new[] { Other("Curse of One"), Other("Curse of Two"), Real("Curse of Misfortunes") }) game.PutOnTop(0, card);
            // A Curse on somebody else does not matter.
            var elsewhere = game.Put(0, Other("Curse of One"));
            Effects(game).AttachToPlayer(elsewhere.InstanceId, 1);
            for (var turn = 0; turn < 3; turn++)
            {
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game, "Yes", "Curse of");
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                GoTo(game, TurnStep.PrecombatMain, 1);
            }
            Assert.That(string.Join(",", game.State.Battlefield.Where(c => c.AttachedToPlayerId == 2).Select(c => c.Name).OrderBy(n => n)), Is.EqualTo("Curse of Misfortunes,Curse of One,Curse of Two"));
        }

        [TestCase(true, 2)]
        [TestCase(false, 1)]
        public void ThranduilsCompanyNeedsAnotherElfForTheSecondLand(bool hasElf, int lands)
        {
            var game = new TestGame().Main();
            var company = game.Put(0, Real("Thranduil's Company"));
            if (hasElf) game.Put(0, Named("Scout", 1, 1, "Elf"));
            for (var i = 0; i < 2; i++)
            {
                var land = game.Put(0, Forest, ZoneType.Hand);
                if (i < lands) game.Submit(new PlayLand(0, land.InstanceId));
                else game.AssertRejected(new PlayLand(0, land.InstanceId), "");
                Finish(game, company.Name);
            }
            Assert.That((Counters(company), company.HasKeyword(Keyword.Vigilance)), Is.EqualTo((2 * lands, true)));
        }

        // ---------------------------------------------------------------- A few that were left from the cards before

        [TestCase("Devourer of Destiny", 6)]
        [TestCase("Sphinx of Foresight", 0)]
        public void TwoRevealedCardsWorkOneAfterTheOther(string name, int exiled)
        {
            var game = new TestGame(new[] { Enumerable.Repeat(Real(name), 60), Enumerable.Repeat(Forest, 60) });
            for (var i = 0; i < 7; i++) game.Say(i < 2 ? "Reveal" : "No");
            var before = game.Player(0).Library.Count;
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.State.Step, game.State.Stack.Count), Is.EqualTo((TurnStep.Upkeep, 2)));
            game.PassAround();
            Answer(game);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "The second one waits.");
            Finish(game);
            Assert.That((game.Player(0).Exile.Count, before - game.Player(0).Library.Count), Is.EqualTo((exiled, exiled)));
        }

        [Test]
        public void SkycoachWaypointPreparesOnlyWhoeverHasASpell()
        {
            var game = new TestGame().Main();
            var (waypoint, bear) = (game.Put(0, Real("Skycoach Waypoint")), game.Put(0, Bear));
            var glasswright = game.Resolve(0, Two("Goblin Glasswright"), "RC");
            game.ResolveStack();
            Assert.That(glasswright.IsPrepared, Is.True);
            foreach (var isReady in new[] { true, false })
            {
                if (!isReady)
                {
                    var copy = game.Player(0).Exile.Single();
                    game.GiveMana(0, "R");
                    game.Submit(new CastSpell(0, copy.InstanceId, faceIndex: 1));
                    Finish(game);
                    Assert.That(glasswright.IsPrepared, Is.False);
                }
                waypoint.IsTapped = false;
                game.GiveMana(0, "CCC");
                game.Use(0, waypoint, "becomes prepared", On(glasswright));
                Finish(game);
                Assert.That((glasswright.IsPrepared, game.Player(0).Exile.Count), Is.EqualTo((true, 1)));
            }
            waypoint.IsTapped = false;
            game.GiveMana(0, "CCC");
            game.Use(0, waypoint, "becomes prepared", On(bear));
            Finish(game);
            Assert.That((bear.IsPrepared, game.Player(0).Exile.Count), Is.EqualTo((false, 1)));
        }

        [TestCase(49, 0, "Chalice of Death")]
        [TestCase(48, 0, "Chalice of Life")]
        [TestCase(49, -1, "Chalice of Life")]
        [TestCase(40, 9, "Chalice of Death")]
        public void ChaliceOfLifeLooksWhenItResolves(int life, int change, string name)
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, life - 40);
            var chalice = game.Put(0, Two("Chalice of Life"));
            game.Use(0, chalice, "You gain 1 life");
            Effects(game).ChangeLife(0, change);
            Finish(game);
            Assert.That(chalice.Name, Is.EqualTo(name));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NantukoVigilanteMustBeTurnedUpOnTheBattlefield(bool turnsUp)
        {
            var game = new TestGame().Main();
            var rock = game.Put(1, Artifact("Rock"));
            var vigilante = game.Put(0, Real("Nantuko Vigilante"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == vigilante.InstanceId));
            Finish(game);
            Assert.That((vigilante.IsFaceDown, Stats(vigilante)), Is.EqualTo((true, (2, 2))));
            if (turnsUp)
            {
                game.GiveMana(0, "CG");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == vigilante.InstanceId));
            }
            else Kill(game, vigilante);
            Finish(game);
            Assert.That((vigilante.IsFaceDown, rock.Zone), Is.EqualTo((false, turnsUp ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [Test]
        public void SacredCatComesBackAsItIsPrinted()
        {
            var game = new TestGame().Main();
            var cat = game.Put(0, Real("Sacred Cat"));
            Effects(game).BecomeCopy(cat.InstanceId, game.Put(0, Creature(5, 5, "Trample")).FaceToCopy, Duration.Permanent);
            Kill(game, cat);
            game.GiveMana(0, "W");
            game.Submit(new ActivateAbility(0, cat.InstanceId, 0));
            Assert.That(cat.Zone, Is.EqualTo(ZoneType.Exile));
            Finish(game);
            var token = game.Named(0, "Sacred Cat").Single();
            Assert.That((Stats(token), token.HasKeyword(Keyword.Lifelink), token.Effective.HasType("Zombie"), token.Effective.HasType("Cat"), token.ManaValue, string.Join("", token.Effective.Colors)), Is.EqualTo(((1, 1), true, true, true, 0, "W")));
            Effects(game).CreateTokens(0, Bear, 1, false);
            game.Cast(0, Instant("Create a token that's a copy of target creature you control."), "G", On(token));
            Finish(game);
            Assert.That(game.Named(0, "Sacred Cat").All(c => c.Effective.HasType("Zombie") && c.ManaValue == 0), Is.True);
        }
    }
}

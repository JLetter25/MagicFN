using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Keywords that a card gives to spells of another: to the first spell of a kind each turn, to the next one, to all that a player casts, and flash for a price. The official texts and rulings
    /// say what is expected.
    /// </summary>
    public sealed class GivenKeywordTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear", string text = "") => MockDecks.Card(name, cost, "Creature — " + type, text, power, toughness);
        private static CardDefinition Ogre => Creature("Ogre", "{2}{R}", 3, 3, "Ogre");
        private static CardDefinition Artifact(string name, string cost = "{2}", string type = "Artifact") => MockDecks.Card(name, cost, type, "");

        private static string[] Begin(TestGame game, CardInstance card, string mana)
        {
            game.GiveMana(card.OwnerId, mana);
            game.Submit(new CastSpell(card.OwnerId, card.InstanceId));
            return game.State.PendingChoice?.Type == ChoiceType.CastingOption ? game.Options.Where(o => o != "Cancel").ToArray() : new string[0];
        }

        private static CardInstance InHand(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Hand);
        private static void Tap(TestGame game, CardInstance card, bool isTapped = true) => ((IGameEffects)game.Engine).SetTapped(card.InstanceId, isTapped);
        private static int CountCopies(TestGame game, string name) => game.State.Stack.Count(i => i.Kind == StackItemKind.Spell && game.State.GetCard(i.SourceCardId).Name == name);

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        // ---------------------------------------------------------------- The first spell each turn

        [Test]
        public void AshadGivesCasualtyToTheFirstArtifactSpell()
        {
            var game = new TestGame().Main();
            var ashad = game.Put(0, Real("Ashad, the Lone Cyberman"));
            game.Put(0, Ogre);
            game.Put(0, Ogre);
            // Neither of these is a nonlegendary artifact spell.
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            Assert.That(Begin(game, InHand(game, Artifact("Crown", "{1}", "Legendary Artifact")), "C"), Is.Empty);
            game.ResolveStack();
            Assert.That(Begin(game, InHand(game, Artifact("Rock")), "CC").Length, Is.EqualTo(2));
            game.Say("Casualty", "Sacrifice Ogre");
            Finish(game);
            Assert.That((game.Named(0, "Rock").Count, game.Named(0, "Rock").Count(r => r.IsToken), ashad.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((2, 1, 1)));
            Assert.That(Begin(game, InHand(game, Artifact("Stone")), "CC"), Is.Empty, "Only the first one has it.");
            game.ResolveStack();
            Assert.That(game.Named(0, "Stone").Count, Is.EqualTo(1));
        }

        [Test]
        public void WhoeverGivesCasualtyHasToBeThereAsTheSpellBecomesCast()
        {
            var game = new TestGame().Main();
            var ashad = game.Put(0, Real("Ashad, the Lone Cyberman"));
            Begin(game, InHand(game, Artifact("Rock")), "CC");
            game.Say("Casualty", "Sacrifice Ashad");
            Assert.That((ashad.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)), "Nothing copies it.");
        }

        [Test]
        public void TwoCasualtiesArePaidOneByOne()
        {
            // 702.153b: each one triggers for what was paid for it, and not for the other.
            var game = new TestGame().Main();
            game.Put(0, Real("Anhelo, the Painter"));
            game.Put(0, Real("Silverquill, the Disputant"));
            game.Put(0, Ogre);
            game.Put(0, Ogre);
            var bolt = InHand(game, LightningBolt);
            Assert.That(Begin(game, bolt, "R").Length, Is.EqualTo(4), "None, one, the other one, or both.");
            game.Choose(3);
            game.Say(game.Player(1).Name, "Sacrifice Ogre", "Sacrifice Ogre");
            while (game.State.PendingChoice?.Type == ChoiceType.TriggerOrder) game.Choose(0);
            game.ResolveStack(game.Player(2).Name, game.Player(3).Name);
            Assert.That(new[] { 1, 2, 3 }.Select(p => game.Player(p).Life), Is.EqualTo(new[] { 37, 37, 37 }));
        }

        [Test]
        public void PeriBrownGivesConvokeToTheFirstHistoricSpell()
        {
            var game = new TestGame().Main();
            var peri = game.Put(0, Real("Peri Brown"));
            var ogre = game.Put(0, Ogre);
            peri.SummoningSickness = ogre.SummoningSickness = true;
            var (sorcery, rock, other) = (InHand(game, Sorcery("You gain 1 life.", "{2}")), InHand(game, Artifact("Rock")), InHand(game, Artifact("Stone")));
            game.AssertRejected(new CastSpell(0, sorcery.InstanceId), "mana");
            // "You can tap any untapped creature you control to convoke a spell, even one you haven't controlled continuously since the beginning of your most recent turn."
            game.Submit(new CastSpell(0, rock.InstanceId));
            Finish(game);
            Assert.That((rock.Zone, peri.IsTapped, ogre.IsTapped), Is.EqualTo((ZoneType.Battlefield, true, true)));
            Tap(game, peri, false);
            Tap(game, ogre, false);
            game.AssertRejected(new CastSpell(0, other.InstanceId), "mana");
        }

        [Test]
        public void TheFifteenthDoctorGivesImproviseToTheFirstNonartifactSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Fifteenth Doctor"));
            var rocks = new[] { game.Put(0, Artifact("Rock")), game.Put(0, Artifact("Stone")) };
            var (artifact, first, second) = (InHand(game, Artifact("Statue")), InHand(game, Sorcery("You gain 1 life.", "{2}")), InHand(game, Sorcery("You gain 2 life.", "{2}")));
            game.AssertRejected(new CastSpell(0, artifact.InstanceId), "mana");
            game.Submit(new CastSpell(0, first.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, rocks.All(r => r.IsTapped)), Is.EqualTo((41, true)));
            foreach (var rock in rocks) Tap(game, rock, false);
            game.AssertRejected(new CastSpell(0, second.InstanceId), "mana");
        }

        [Test]
        public void EldaDemonstratesTheFirstCreatureSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Elda, Conjurer of Spectacle"));
            game.Cast(0, Ogre, "RCC");
            game.ResolveStack("Yes");
            game.Say(game.Player(2).Name);
            Finish(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Named(p, "Ogre").Count), Is.EqualTo(new[] { 2, 0, 1, 0 }));
            game.Resolve(0, Bear, "GC");
            Finish(game);
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- All spells of a kind

        [Test]
        public void WortGivesConspireInAdditionToTheirOwn()
        {
            // "If a spell gains a second instance of conspire from Wort's ability, you may choose to pay for one, both, or none of those abilities. Each conspire ability triggers only if you tap two
            // creatures specifically for that ability."
            var game = new TestGame().Main();
            var wort = game.Put(0, Real("Wort, the Raidmother"));
            var ogres = Enumerable.Range(0, 3).Select(_ => game.Put(0, Ogre)).ToList();
            var ways = Begin(game, InHand(game, Real("Burn Trail")), "RCCC");
            Assert.That(ways.Last(), Does.StartWith("Conspire").And.Contain("+ Conspire"));
            game.Choose(ways.Length - 1);
            game.Say(game.Player(1).Name);
            while (game.State.PendingChoice != null && game.State.PendingChoice.Type != ChoiceType.TriggerOrder) game.Choose(0);
            Assert.That((wort.IsTapped, ogres.All(o => o.IsTapped)), Is.EqualTo((true, true)));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack(game.Player(2).Name, game.Player(3).Name);
            Assert.That(new[] { 1, 2, 3 }.Select(p => game.Player(p).Life), Is.EqualTo(new[] { 37, 37, 37 }));
        }

        [Test]
        public void ASpellHasNoConspireWithoutWort()
        {
            // "If you sacrifice Wort to pay that cost, that spell won't have conspire at the moment it becomes cast, so conspire won't trigger, even if you tapped two creatures."
            var game = new TestGame().Main();
            var wort = game.Put(0, Real("Wort, the Raidmother"));
            game.Put(0, Ogre);
            game.Put(0, Ogre);
            var fling = InHand(game, Instant("As an additional cost to cast this spell, sacrifice a creature.\nYou gain 5 life.", "{R}"));
            Begin(game, fling, "R");
            game.Say("Conspire", "Sacrifice Wort");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((wort.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void RaidingSchemesCopiesPermanentSpellsAsWell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Raiding Schemes"));
            game.Put(0, Bear);
            game.Put(0, Bear);
            Begin(game, InHand(game, Enchantment("You have no maximum hand size.")), "G");
            game.Say("Conspire");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name.StartsWith("Enchantment")), Is.EqualTo(2));
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name.StartsWith("Enchantment") && c.IsToken), Is.EqualTo(1));
            // Creature spells have no conspire.
            Assert.That(Begin(game, InHand(game, Bear), "GC"), Is.Empty);
        }

        [Test]
        public void RassilonGivesConspireOnlyToSpellsFromExile()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Rassilon, the War President"));
            game.Put(0, Ogre);
            game.Put(0, Ogre);
            var top = game.PutOnTop(0, LightningBolt);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((top.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 38)));
            Assert.That(Begin(game, InHand(game, LightningBolt), "R"), Is.Empty);
            game.Say(game.Player(1).Name);
            game.ResolveStack();
            Begin(game, top, "R");
            game.Say("Conspire", game.Player(2).Name);
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack(game.Player(3).Name);
            Assert.That(new[] { 1, 2, 3 }.Select(p => game.Player(p).Life), Is.EqualTo(new[] { 37, 37, 37 }));
        }

        [Test]
        public void ThreefoldSignalReplicatesSpellsOfThreeColors()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Threefold Signal"));
            Assert.That(Begin(game, InHand(game, Creature("Two", "{G}{R}", 2, 2)), "GRCCC"), Is.Empty);
            game.ResolveStack();
            Assert.That(Begin(game, InHand(game, Creature("Four", "{G}{R}{W}{U}", 2, 2)), "GRWUCCC"), Is.Empty);
            game.ResolveStack();
            game.Player(0).ManaPool.Clear();
            Begin(game, InHand(game, Creature("Three", "{G}{R}{W}", 2, 2)), "GRWCCCCCC");
            game.Say("Replicate", "2");
            game.ResolveStack();
            Assert.That((game.Named(0, "Three").Count, game.Named(0, "Three").Count(c => c.IsToken), game.Player(0).ManaPool.Total), Is.EqualTo((3, 2, 0)));
        }

        [Test]
        public void CastThroughTimeGivesReboundToSpellsFromTheHand()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Cast Through Time"));
            var (fromHand, buried) = (InHand(game, Sorcery("You gain 3 life.")), game.Put(0, Real("Laughing Mad"), ZoneType.Graveyard));
            game.GiveMana(0, "GRCCC");
            game.Submit(new CastSpell(0, fromHand.InstanceId));
            game.ResolveStack();
            Assert.That((fromHand.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 43)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Cast");
            Assert.That((fromHand.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 46)), "If you cast a card from exile this way, it will go to your graveyard when it resolves.");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0), "Only once.");
            Assert.That(buried.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LessonSpellsHaveLifelinkWithLoAndLi()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lo and Li, Twin Tutors"));
            var lesson = InHand(game, MockDecks.Card("Hot Lesson", "{R}", "Sorcery — Lesson", "Hot Lesson deals 3 damage to target player."));
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, lesson.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            game.Resolve(0, LightningBolt, "", GameTarget.Player(1));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((43, 34)));
        }

        // ---------------------------------------------------------------- The next spell

        [Test]
        public void TwoDarkApostlesGiveTwoCascades()
        {
            // "If you activate the ability of more than one Dark Apostle (or the same one more than once) in the same turn, the next noncreature spell you cast will have that many instances of
            // cascade, each of which will trigger separately."
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Library.Skip(3).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var gains = new[] { game.PutOnTop(0, Sorcery("You gain 4 life.", "{1}")), game.PutOnTop(0, Sorcery("You gain 5 life.", "{1}")) };
            foreach (var apostle in new[] { game.Put(0, Real("Dark Apostle")), game.Put(0, Real("Dark Apostle")) })
            {
                game.GiveMana(0, "CCC");
                game.Use(0, apostle, "cascade");
                game.ResolveStack();
            }
            // A creature spell does not have it, and does not use it up.
            game.Resolve(0, Bear, "GC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            game.Cast(0, Sorcery("You gain 1 life.", "{3}"), "CCC");
            while (game.State.PendingChoice?.Type == ChoiceType.TriggerOrder) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            Finish(game);
            Assert.That((game.Player(0).Life, gains.All(g => g.Zone == ZoneType.Graveyard)), Is.EqualTo((50, true)));
            game.Cast(0, Sorcery("You gain 1 life.", "{3}"), "CCC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void SloppityBilepiperIsAboutCreatureSpells()
        {
            var game = new TestGame().Main();
            var piper = game.Put(0, Real("Sloppity Bilepiper"));
            game.Put(0, Bear);
            var small = game.PutOnTop(0, Creature("Small", "{1}", 1, 1));
            game.GiveMana(0, "CC");
            game.Use(0, piper, "cascade");
            game.Say("Sacrifice Bear");
            game.ResolveStack();
            game.Cast(0, Sorcery("You gain 1 life.", "{3}"), "CCC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            game.Cast(0, Ogre, "RCC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Finish(game);
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheStagecoachGivesCascadeToOneInstantAndOneSorcery()
        {
            var game = new TestGame().Main();
            var coach = game.Put(0, Real("Smoldering Stagecoach"));
            game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard);
            Assert.That(coach.Power, Is.EqualTo(1));
            game.Put(0, Bear);
            game.Use(0, coach, "Crew");
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            game.Attack((coach, GameTarget.Player(1)));
            game.ResolveStack();
            int CountOnStack(CardDefinition card)
            {
                game.Cast(0, card, "CCC");
                var count = game.State.Stack.Count;
                Finish(game);
                return count;
            }
            Assert.That(new[] { CountOnStack(Instant("You gain 1 life.", "{3}")), CountOnStack(Instant("You gain 1 life.", "{3}")) }, Is.EqualTo(new[] { 2, 1 }));
            while (game.State.Step != TurnStep.PostcombatMain) game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(new[] { CountOnStack(Sorcery("You gain 1 life.", "{3}")), CountOnStack(Sorcery("You gain 1 life.", "{3}")) }, Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void DonAndRaphGiveAffinity()
        {
            var game = new TestGame().Main();
            var turtles = game.Put(0, Real("Don & Raph, Hard Science"));
            for (var i = 0; i < 3; i++) game.Put(0, Artifact("Rock"));
            game.Attack((turtles, GameTarget.Player(1)));
            game.ResolveStack();
            var (creature, first, second) = (InHand(game, Creature("Golem", "{4}", 4, 4, "Golem", "Flash")), InHand(game, Instant("You gain 1 life.", "{4}")), InHand(game, Instant("You gain 2 life.", "{4}")));
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, creature.InstanceId), "mana");
            game.Submit(new CastSpell(0, first.InstanceId));
            game.ResolveStack();
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, second.InstanceId), "mana");
        }

        [Test]
        public void VoxGivesUndauntedToTwoKindsOfSpells()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Võx, Child of the Collective"), "UCCCC");
            game.ResolveStack();
            var (ship, golem, other) = (InHand(game, Artifact("Ship", "{4}", "Artifact — Spacecraft")), InHand(game, MockDecks.Card("Golem", "{4}", "Artifact Creature — Golem", "", 4, 4)), InHand(game, Artifact("Rock", "{4}")));
            game.GiveMana(0, "CC");
            // {1} less for each of three opponents.
            game.AssertRejected(new CastSpell(0, other.InstanceId), "mana");
            game.Submit(new CastSpell(0, ship.InstanceId));
            game.ResolveStack();
            game.Submit(new CastSpell(0, golem.InstanceId));
            game.ResolveStack();
            Assert.That((ship.Zone, golem.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0)));
        }

        [Test]
        public void SoulfireGrandMasterReturnsTheNextSpell()
        {
            var game = new TestGame(2).Main();
            var monk = game.Put(0, Real("Soulfire Grand Master"));
            void Use()
            {
                game.GiveMana(0, "RUCC");
                game.Use(0, monk, "The next time");
                game.ResolveStack();
            }
            Use();
            var bolt = game.Resolve(0, LightningBolt, "R", GameTarget.Player(1));
            Assert.That((bolt.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Hand, 43, 37)), "It has lifelink, too.");
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard));

            // "If the next instant or sorcery spell you cast from your hand doesn't resolve, it won't be put into your hand and the effect won't be applied to the next spell you cast."
            Use();
            var countered = game.Cast(0, Sorcery("You gain 1 life."), "G");
            game.Pass();
            game.Resolve(1, Counterspell, "UU", On(countered));
            Assert.That(countered.Zone, Is.EqualTo(ZoneType.Graveyard));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            var next = game.Resolve(0, Sorcery("You gain 1 life."), "G");
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DurnanMakesTheExiledCardCheaper()
        {
            var game = new TestGame().Main();
            var durnan = game.Put(0, Real("Durnan of the Yawning Portal"));
            var golem = game.PutOnTop(0, Creature("Golem", "{5}{G}", 6, 6, "Golem"));
            game.Attack((durnan, GameTarget.Player(1)));
            game.ResolveStack("Yes");
            Finish(game);
            Assert.That(golem.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, golem.InstanceId));
            game.ResolveStack();
            Assert.That((golem.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        // ---------------------------------------------------------------- Flash for a price or a reason

        [Test]
        public void MoltenExhaleNeedsADragonOnOtherTurns()
        {
            var game = new TestGame(2).Main(1);
            var bear = game.Put(1, Bear);
            var exhale = InHand(game, Real("Molten Exhale"));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "RC");
            game.AssertRejected(new CastSpell(0, exhale.InstanceId), "");
            var dragon = InHand(game, Creature("Dragon", "{4}{R}", 4, 4, "Dragon"));
            game.Submit(new CastSpell(0, exhale.InstanceId));
            Finish(game);
            Assert.That((bear.Zone, dragon.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void MoltenExhaleNeedsNoDragonInTheMainPhase()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Molten Exhale"), "RC", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void QuantumReductionHasFlashWithTeamwork()
        {
            var game = new TestGame(2).Main(1);
            var ogre = game.Put(1, Ogre);
            var reduction = InHand(game, Real("Quantum Reduction"));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "UC");
            game.AssertRejected(new CastSpell(0, reduction.InstanceId, targets: new[] { On(ogre) }), "");
            var bear = game.Put(0, Bear);
            game.Submit(new CastSpell(0, reduction.InstanceId, targets: new[] { On(ogre) }));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((bear.IsTapped, ogre.Power, reduction.Zone), Is.EqualTo((true, -2, ZoneType.Battlefield)));
        }

        [TestCase("Scarring Memories", "BCCC")]
        [TestCase("Illusion Spinners", "UCCCC")]
        public void SomeCardsHaveFlashForAReason(string name, string mana)
        {
            var game = new TestGame(2).Main(0);
            var card = InHand(game, Real(name));
            var legend = game.Put(0, MockDecks.Card("Legend", "{2}", "Legendary Creature — Faerie", "", 2, 2));
            var plain = game.Put(0, Bear);
            game.Attack((plain, GameTarget.Player(1)));
            game.GiveMana(0, mana);
            // Somebody else attacks, and the legendary creature stays at home.
            if (name == "Scarring Memories") game.AssertRejected(new CastSpell(0, card.InstanceId), "");
            else game.Submit(new CastSpell(0, card.InstanceId));
            if (name != "Scarring Memories") return;
            game.Main(1);
            game.Main(0);
            game.Attack((legend, GameTarget.Player(1)));
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId));
        }

        [Test]
        public void TesakGivesUnleashToOtherDogs()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Tesak, Judith's Hellhound"));
            var dog = game.Resolve(0, Creature("Dog", "{1}", 1, 1, "Dog"), "C");
            game.Say("Enter with a");
            Assert.That((dog.Power, dog.HasKeyword(Keyword.Haste), dog.HasKeyword(Keyword.Unleash)), Is.EqualTo((2, true, true)));
            var bear = game.Resolve(0, Bear, "GC");
            Assert.That((game.State.PendingChoice == null, bear.HasKeyword(Keyword.Unleash)), Is.EqualTo((true, false)));
        }
    }
}

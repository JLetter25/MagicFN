using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class StackAndManaTests
    {
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Sorcery => MockDecks.Card("Sorcery", "{G}", "Sorcery");

        /// <summary>Bolts deal 3 damage to their target, and everything else is only written down.</summary>
        private sealed class BoltResolver : IEffectResolver
        {
            public readonly List<string> Resolved = new List<string>();

            public IEnumerable<ChoiceRequest> Resolve(StackItem item, IGameEffects game)
            {
                Resolved.Add(item.Name);
                if (item.Name == "Bolt") game.DealDamage(item.SourceCardId, item.Targets[0], 3);
                yield break;
            }
        }

        [Test]
        public void AnInstantCastInResponseResolvesFirst()
        {
            var effects = new BoltResolver();
            var game = new TestGame(effects: effects);
            game.AdvanceTo(TurnStep.PrecombatMain);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            var bolt = game.Put(2, Bolt, ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.GiveMana(2, "R");

            game.Submit(new CastSpell(0, bear.InstanceId));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Stack));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0), "The caster gets priority back.");
            game.Pass();
            game.Pass();
            game.Submit(new CastSpell(2, bolt.InstanceId, 0, new[] { GameTarget.Player(0) }));
            Assert.That(game.State.Stack.Select(i => i.Name), Is.EqualTo(new[] { "Bear", "Bolt" }));

            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Stack), "Only the top of the stack resolves.");
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0), "After resolving, the active player gets priority.");

            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(bear.SummoningSickness, Is.True);
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.PrecombatMain));
            Assert.That(effects.Resolved, Is.EqualTo(new[] { "Bolt" }), "Permanents do not go to the effect resolver.");
        }

        [Test]
        public void SorceriesNeedYourMainPhaseAndAnEmptyStack()
        {
            var game = new TestGame();
            var sorcery = game.Put(0, Sorcery, ZoneType.Hand);
            var bolt = game.Put(0, Bolt, ZoneType.Hand);
            var flash = game.Put(1, MockDecks.Creature("Ambusher", "{G}", "Cat", 1, 1, "Flash"), ZoneType.Hand);
            game.GiveMana(0, "GR");
            game.AssertRejected(new CastSpell(0, sorcery.InstanceId), "main phase");

            game.AdvanceTo(TurnStep.PrecombatMain);
            game.GiveMana(0, "GR");
            game.GiveMana(1, "G");
            game.Submit(new CastSpell(0, bolt.InstanceId, 0, new[] { GameTarget.Player(1) }));
            game.AssertRejected(new CastSpell(0, sorcery.InstanceId), "stack is empty");
            game.Pass();
            game.Submit(new CastSpell(1, flash.InstanceId));
            Assert.That(game.State.Stack, Has.Count.EqualTo(2));
        }

        [Test]
        public void CastingSpendsTheManaAndNeedsEnoughOfIt()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.PrecombatMain);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(0, "RR");
            Assert.That(game.CountActions<CastSpell>(0), Is.Zero);
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "not enough mana");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2), "A refused action changes nothing.");

            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, bear.InstanceId));
            Assert.That(game.Player(0).ManaPool.ToString(), Is.EqualTo("{R}"));
            Assert.That(game.State.Stack[0].ManaSpent, Is.EquivalentTo(new[] { ManaType.G, ManaType.R }));
        }

        [TestCase("{2}{G}", "GRR", true)]
        [TestCase("{2}{G}", "GR", false)]
        [TestCase("{2}{G}", "RRR", false)]
        [TestCase("{C}", "G", false)]
        [TestCase("{C}{1}", "CG", true)]
        [TestCase("{0}", "", true)]
        [TestCase("{X}{R}", "R", true)]
        [TestCase("{W/U}{W/U}", "WU", true)]
        [TestCase("{W/U}{W}", "WU", true)] // Paying the hybrid symbol with white first would leave {W} unpaid.
        [TestCase("{2/W}{2/W}", "WGG", true)]
        [TestCase("{2/W}{2/W}", "WG", false)]
        [TestCase("{G/P}", "G", true)]
        [TestCase("{S}", "G", false)]
        public void CostsArePaidWithTheRightMana(string cost, string pool, bool expected)
        {
            var mana = new ManaPool();
            foreach (var symbol in pool) mana.Add((ManaType)"WUBRGC".IndexOf(symbol));
            Assert.That(ManaCost.Parse(cost).TryPay(mana, 0, out _), Is.EqualTo(expected));
        }

        /// <summary>Colorless mana first, and then whichever color there is most of.</summary>
        [TestCase("{2}", "GCCR", "{R}{G}")]
        [TestCase("{3}", "RRRRG", "{R}{G}")]
        [TestCase("{8}", "RRRRGGCCCCC", "{R}{G}{G}")]
        [TestCase("{2}{G}", "GGRRR", "{R}{G}")]
        public void GenericManaLeavesAsManyColorsAsItCan(string cost, string pool, string left)
        {
            var mana = new ManaPool();
            foreach (var symbol in pool) mana.Add((ManaType)"WUBRGC".IndexOf(symbol));
            Assert.That(ManaCost.Parse(cost).TryPay(mana, 0, out var payment), Is.True);
            mana.Spend(payment);
            Assert.That(mana.ToString(), Is.EqualTo(left));
        }

        [Test]
        public void ThousandsOfManaCanBePaid()
        {
            var mana = new ManaPool();
            for (var i = 0; i < 9000; i++) mana.Add(ManaType.C);
            for (var i = 0; i < 9000; i++) mana.Add(i % 3 == 0 ? ManaType.G : ManaType.R);
            Assert.That(ManaCost.Parse("{X}{G}").TryPay(mana, new PaymentTerms { X = 15000 }, out var payment), Is.True);
            mana.Spend(payment);
            Assert.That((mana.Total, mana[ManaType.C], mana[ManaType.R], mana[ManaType.G]), Is.EqualTo((2999, 0, 1500, 1499)));
        }

        [TestCase("Basic Land — Forest", "({T}: Add {G}.)", "{G}")]
        [TestCase("Land — Forest Plains", "({T}: Add {G} or {W}.)\nThis land enters tapped.", "{W} {G}")]
        [TestCase("Land", "{T}: Add {C}.\n{T}: Add {W} or {U}. This land deals 1 damage to you.", "{C} {W} {U}")]
        [TestCase("Land", "{T}: Add {W}, {U}, or {B}.", "{W} {U} {B}")]
        [TestCase("Artifact", "{T}: Add {C}{C}.", "{C}{C}")]
        [TestCase("Artifact", "{1}, {T}: Add {W}{B}.", "{W}{B}")]
        [TestCase("Land", "{W/U}, {T}: Add {W}{W}, {W}{U}, or {U}{U}.", "{W}{W} {W}{U} {U}{U}")]
        [TestCase("Artifact", "{T}: Add one mana of any color.", "{W} {U} {B} {R} {G}")]
        [TestCase("Artifact", "{T}: Add three mana of any one color.", "{W}{W}{W} {U}{U}{U} {B}{B}{B} {R}{R}{R} {G}{G}{G}")]
        [TestCase("Land", "{T}: Add {G}. Activate only if you control an artifact.", "{G}")]
        [TestCase("Land", "{T}: Add {G}. Activate only on Tuesdays.", "")]
        [TestCase("Land", "{T}: Add {G} for each creature you control.", "{G}")]
        [TestCase("Land", "{T}: Add {G} for each hour you slept.", "")]
        [TestCase("Artifact", "{T}, Sacrifice this artifact: Add one mana of any color.", "{W} {U} {B} {R} {G}")]
        [TestCase("Artifact", "{T}, Reveal your hand: Add {G}.", "")]
        public void OnlyFullyUnderstoodManaAbilitiesAreOffered(string typeLine, string text, string expected)
        {
            var face = CardCharacteristics.Of(MockDecks.Card("Source", "", typeLine, text), 0);
            Assert.That(string.Join(" ", face.ManaOptions.Select(o => ManaCost.Format(o.Produces))), Is.EqualTo(expected));
        }

        [Test]
        public void ManaSourcesTapOnceAndCreaturesHaveToBeRested()
        {
            var game = new TestGame();
            var elf = game.Put(0, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1, "{T}: Add {G}."));
            var tomb = game.Put(0, MockDecks.Card("Tomb", "", "Land", "{T}: Add {C}{C}. This land deals 2 damage to you."));
            elf.SummoningSickness = tomb.SummoningSickness = true;

            game.AssertRejected(new TapForMana(0, elf.InstanceId), "summoning sickness");
            game.Submit(new TapForMana(0, tomb.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.C], Is.EqualTo(2));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
            game.AssertRejected(new TapForMana(0, tomb.InstanceId), "already tapped");
        }

        [Test]
        public void ManaAbilitiesCountPermanentsAndCheckTheirConditions()
        {
            var game = new TestGame();
            var cradle = game.Put(0, MockDecks.Card("Cradle", "", "Land", "{T}: Add {G} for each creature you control."));
            var workshop = game.Put(0, MockDecks.Card("Workshop", "", "Land", "{T}: Add {R}. Activate only if you control an artifact."));
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Bear);
            game.Put(1, TestGame.Bear);

            game.Submit(new TapForMana(0, cradle.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(3));
            Assert.That(game.Engine.SubmitAction(new TapForMana(0, workshop.InstanceId)).IsAccepted, Is.False);
            game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact"));
            game.Submit(new TapForMana(0, workshop.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(1));
        }

        [Test]
        public void CommanderColorManaIsLimitedToTheColorIdentity()
        {
            var seats = MockDecks.CreateSeats(2);
            var engine = new GameEngine(1, seats, new GameOptions { StartingPlayerId = 0 });
            var signet = engine.CreateCard(0, MockDecks.Card("Signet", "{2}", "Artifact",
                "{T}: Add one mana of any color in your commander's color identity."), ZoneType.Battlefield);
            engine.Start();
            for (var i = 0; i < 2; i++) engine.SubmitAction(new ResolveChoice(i, engine.State.PendingChoice.Id, 0));

            var colors = LegalActionGenerator.GetLegalActions(engine.State, 0).OfType<TapForMana>()
                .Select(a => signet.Face.ManaOptions[a.OptionIndex].Produces.Single());
            Assert.That(colors, Is.EqualTo(new[] { ManaType.W, ManaType.G }));
        }

        [Test]
        public void EachPartnerHasItsOwnCommanderTax()
        {
            var game = new TestGame();
            var red = game.Put(0, MockDecks.Commander("Red Partner", "{R}", "Elf", 1, 1, "R", "Partner"), ZoneType.Command, true);
            var blue = game.Put(0, MockDecks.Commander("Blue Partner", "{U}", "Elf", 1, 1, "U", "Partner"), ZoneType.Command, true);
            game.AdvanceTo(TurnStep.PrecombatMain);

            void CastAndReturn(CardInstance card, string mana, int expectedTax)
            {
                game.GiveMana(0, mana.Substring(1));
                if (mana.Length > 1) game.AssertRejected(new CastSpell(0, card.InstanceId), "not enough mana");
                game.GiveMana(0, mana.Substring(0, 1));
                game.Submit(new CastSpell(0, card.InstanceId));
                Assert.That(game.State.Stack[0].CommanderTaxPaid, Is.EqualTo(expectedTax));
                Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
                game.PassAround();
                game.Engine.MoveCard(card, ZoneType.Command);
            }

            CastAndReturn(red, "R", 0);
            CastAndReturn(red, "RCC", 2);
            CastAndReturn(blue, "U", 0);
            CastAndReturn(red, "RCCCC", 4);
            Assert.That(game.Player(0).CommanderTaxByCardId[red.InstanceId], Is.EqualTo(6));
            Assert.That(game.Player(0).CommanderTaxByCardId[blue.InstanceId], Is.EqualTo(2));
        }

        [Test]
        public void ACommanderCastFromTheHandCostsNoTax()
        {
            var game = new TestGame();
            var commander = game.Put(0, MockDecks.Commander("Boss", "{G}", "Elf", 1, 1, "G"), ZoneType.Hand, true);
            game.Player(0).AddCommanderTax(commander.InstanceId, 4);
            game.AdvanceTo(TurnStep.PrecombatMain);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, commander.InstanceId));
            Assert.That(game.Player(0).CommanderTaxByCardId[commander.InstanceId], Is.EqualTo(4));
        }

        [Test]
        public void ModalCardsCanBePlayedWithEitherFace()
        {
            var card = new CardDefinition
            {
                Name = "Spell // Land", Layout = "modal_dfc", CardFaces = new[]
                {
                    new CardFace { Name = "Spell", ManaCost = "{G}", TypeLine = "Sorcery" },
                    new CardFace { Name = "Land", TypeLine = "Land", OracleText = "This land enters tapped.\n{T}: Add {G}." }
                }
            };
            var game = new TestGame();
            var instance = game.Put(0, card, ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain);
            game.AssertRejected(new PlayLand(0, instance.InstanceId), "not a land");
            game.Submit(new PlayLand(0, instance.InstanceId, 1));
            Assert.That(instance.Name, Is.EqualTo("Land"));
            Assert.That(instance.IsTapped, Is.True);

            game.Engine.MoveCard(instance, ZoneType.Graveyard);
            Assert.That(instance.Name, Is.EqualTo("Spell"), "Outside the battlefield and stack only the front face counts.");
        }

        [Test]
        public void KeywordsAreReadFromTheCardsOwnAbilities()
        {
            CardCharacteristics Parse(string text) => CardCharacteristics.Of(MockDecks.Creature("X", "{G}", "Elf", 1, 1, text), 0);

            Assert.That(Parse("Flying, vigilance\nWhenever X attacks, draw a card.").HasKeyword("Vigilance"), Is.True);
            Assert.That(Parse("First strike (Reminder text.)").HasKeyword("first strike"), Is.True);
            Assert.That(Parse("Other creatures you control have flying.").HasKeyword("Flying"), Is.False);
            Assert.That(Parse("Target creature gains flying, trample, and haste until end of turn.").HasKeyword("Trample"), Is.False);
        }

        [Test]
        public void TheSpellsOfAPlayerWhoLeavesDisappear()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.PrecombatMain);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.Submit(new Concede(0));
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(bear.HasLeftGame, Is.True);
        }
    }
}

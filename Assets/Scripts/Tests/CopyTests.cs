using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Permanents that enter as a copy, and tokens that are copies.</summary>
    public sealed class CopyTests
    {
        private static CardDefinition Shapeshifter(string name, string typeLine, string text) => MockDecks.Card(name, "{U}", typeLine, text, 0, 0);
        private static CardDefinition Clone => Shapeshifter("Clone", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.");
        private static CardDefinition PhantasmalImage => Shapeshifter("Phantasmal Image", "Creature — Illusion",
            "You may have this creature enter as a copy of any creature on the battlefield, except it's an Illusion in addition to its other types and it has \"When this creature becomes the target of a spell or ability, sacrifice it.\"");
        private static CardDefinition Metamorph => Shapeshifter("Phyrexian Metamorph", "Artifact Creature — Phyrexian Shapeshifter",
            "You may have this creature enter as a copy of any artifact or creature on the battlefield, except it's an artifact in addition to its other types.");
        private static CardDefinition SparkDouble => Shapeshifter("Spark Double", "Creature — Illusion",
            "You may have this creature enter as a copy of a creature or planeswalker you control, except it enters with an additional +1/+1 counter on it if it's a creature, " +
            "it enters with an additional loyalty counter on it if it's a planeswalker, and it isn't legendary.");
        private static CardDefinition Vesuva => MockDecks.Card("Vesuva", "", "Land", "You may have this land enter tapped as a copy of any land on the battlefield.");
        private static CardDefinition RiteOfReplication => MockDecks.Card("Rite of Replication", "{2}{U}{U}", "Sorcery",
            "Kicker {5} (You may pay an additional {5} as you cast this spell.)\nCreate a token that's a copy of target creature. If this spell was kicked, create five of those tokens instead.");
        private static CardDefinition Giant => MockDecks.Creature("Giant", "{4}{R}", "Giant", 5, 4, "Trample\nWhen this creature enters, you gain 3 life.");
        private static CardDefinition Legend => MockDecks.Card("Boss", "{4}{R}", "Legendary Creature — Ogre", "Haste", 4, 4);

        [Test]
        public void TheseCardsWorkCompletely()
        {
            foreach (var card in new[] { Clone, PhantasmalImage, Metamorph, SparkDouble, Vesuva, RiteOfReplication })
            {
                Assert.That(DeckCoverageReport.Create("One card", new[] { card }).Cards.Single().UnimplementedLines, Is.Empty, card.Name);
            }
        }

        [TestCase("Creature — Elf", "You may have this creature enter as a copy of any creature on the battlefield, except it sings.")]
        [TestCase("Sorcery", "Create a token that's a copy of target creature, except it's a 1/1 in addition to its other types.")]
        [TestCase("Sorcery", "Create five of those tokens.")]
        public void OtherExceptionsAreReported(string typeLine, string text)
        {
            var card = MockDecks.Card("Test Card", "{G}", typeLine, text, 2, 2);
            Assert.That(DeckCoverageReport.Create("One card", new[] { card }).Cards.Single().UnimplementedLines, Is.EqualTo(new[] { text }));
        }

        private static CardInstance Copy(TestGame game, CardDefinition copier, string what)
        {
            var card = game.Resolve(0, copier, "U");
            game.Choose(ChoiceType.Card, "Copy " + what, 0);
            return card;
        }

        [Test]
        public void CloneBecomesTheCreatureWithItsAbilities()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, Giant);
            giant.AddCounters(CounterType.PlusOnePlusOne, 2);
            var clone = Copy(game, Clone, "Giant");
            Assert.That((clone.Name, clone.Power, clone.Toughness, clone.ManaValue), Is.EqualTo(("Giant", 5, 4, 5)), "Counters are not copied.");
            Assert.That(clone.HasKeyword(Keyword.Trample) && clone.Effective.Colors.SequenceEqual(new[] { ManaType.R }), Is.True);
            Assert.That(clone.Effective.HasType("Shapeshifter"), Is.False);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43), "It enters as the copy, so the ability triggers.");
        }

        [Test]
        public void CloneIsItselfAgainElsewhere()
        {
            var game = new TestGame().Main();
            game.Put(1, TestGame.Bear);
            var clone = Copy(game, Clone, "Bear");
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(clone));
            Assert.That((clone.Zone, clone.Name), Is.EqualTo((ZoneType.Graveyard, "Clone")));
        }

        [Test]
        public void CloneDiesWhenItCopiesNothing()
        {
            var game = new TestGame().Main();
            var alone = game.Resolve(0, Clone, "U");
            Assert.That(alone.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Put(1, TestGame.Bear);
            Assert.That(Copy(game, Clone, "nothing").Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ACopyOfACopyKeepsTheExceptions()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            var image = Copy(game, PhantasmalImage, "Bear");
            Assert.That(image.Effective.HasType("Bear") && image.Effective.HasType("Illusion"), Is.True);
            Assert.That(image.Face.TypeLine, Is.EqualTo("Creature — Bear Illusion"));

            game.Resolve(0, Clone, "U");
            game.Choose(1 - game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == bear.InstanceId));
            var clone = game.Player(0).Battlefield.Single(c => c != image);
            Assert.That(clone.Effective.HasType("Illusion"), Is.True);
            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(clone));
            Assert.That(game.State.Stack, Has.Count.EqualTo(2), "The added ability triggers.");
            game.PassAround();
            Assert.That(clone.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(bear.Effective.HasType("Illusion"), Is.False, "The original is not changed.");
        }

        [Test]
        public void MetamorphCanBeAnArtifact()
        {
            var game = new TestGame().Main();
            game.Put(1, TestCards.MindStone);
            var copy = Copy(game, Metamorph, "Mind Stone");
            Assert.That(copy.IsCreature, Is.False);
            Assert.That(copy.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Submit(new TapForMana(0, copy.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void SparkDoubleIsNotLegendary()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, Legend);
            var copy = Copy(game, SparkDouble, "Boss");
            Assert.That(game.State.PendingChoice, Is.Null, "The legend rule does not apply.");
            Assert.That((copy.Power, copy.GetCounters(CounterType.PlusOnePlusOne), copy.Loyalty), Is.EqualTo((5, 1, 0)));
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SparkDoubleGivesAPlaneswalkerLoyalty()
        {
            var game = new TestGame().Main();
            var walker = MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Jace", "+1: Draw a card.", loyalty: 3);
            game.Put(0, walker);
            var copy = Copy(game, SparkDouble, "Walker");
            Assert.That((copy.Loyalty, copy.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((4, 0)));
        }

        [Test]
        public void ACopiedLegendFallsUnderTheLegendRule()
        {
            var game = new TestGame().Main();
            game.Put(0, Legend);
            Copy(game, Clone, "Boss");
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.LegendRule));
        }

        [Test]
        public void VesuvaEntersTappedOnlyAsACopy()
        {
            var game = new TestGame().Main();
            game.Put(1, TestGame.Forest);
            var land = game.Put(0, Vesuva, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Choose(ChoiceType.Card, "Copy Forest", 0);
            Assert.That((land.Name, land.IsTapped), Is.EqualTo(("Forest", true)));
        }

        [Test]
        public void ACopyEntersTheWayTheOriginalDoes()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(1, MockDecks.Creature("Hydra", "{G}", "Hydra", 0, 0, "This creature enters with three +1/+1 counters on it."));
            hydra.AddCounters(CounterType.PlusOnePlusOne, 7);
            Assert.That(Copy(game, Clone, "Hydra").Power, Is.EqualTo(3));
        }

        // ---------------------------------------------------------------- Tokens

        [Test]
        public void ATokenCanBeACopy()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, Giant);
            game.Resolve(0, RiteOfReplication, "UUUU", TestGame.On(giant));
            var token = game.Player(0).Battlefield.Single();
            Assert.That((token.Name, token.Power, token.IsToken, token.OwnerId), Is.EqualTo(("Giant", 5, true, 0)));
            Assert.That(game.Events.OfType<TokenCreated>().Count(), Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void TokensThatEnterTogetherSeeEachOther()
        {
            var game = new TestGame().Main();
            var watcher = game.Put(1, MockDecks.Creature("Watcher", "{G}", "Elf", 1, 1, "Whenever another creature you control enters, you gain 1 life."));
            var rite = game.Put(0, RiteOfReplication, ZoneType.Hand);
            game.GiveMana(0, "UUUUUUUUU");
            game.Submit(new CastSpell(0, rite.InstanceId, targets: new[] { TestGame.On(watcher) }, option: "Kicker"));
            game.PassAround();
            Assert.That(game.Player(0).Battlefield, Has.Count.EqualTo(5));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + 5 * 4));
        }

        [Test]
        public void ATokenCopyOfACloneIsACopyOfWhatItCopied()
        {
            var game = new TestGame().Main();
            game.Put(1, TestGame.Bear);
            var clone = Copy(game, Clone, "Bear");
            game.Resolve(0, RiteOfReplication, "UUUU", TestGame.On(clone));
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Battlefield.Last().Name, Is.EqualTo("Bear"));
        }

        [Test]
        public void ATokenCopyOfADoubleFacedCardCanTransform()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, TestCards.TwoFaced("transform", MockDecks.Creature("Villager", "{G}", "Human", 1, 1, "{G}: Transform this creature."), MockDecks.Creature("Howler", "", "Werewolf", 4, 4)));
            game.Resolve(0, RiteOfReplication, "UUUU", TestGame.On(wolf));
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.GiveMana(0, "G");
            game.Submit(new ActivateAbility(0, token.InstanceId));
            game.PassAround();
            Assert.That((token.Name, wolf.Name), Is.EqualTo(("Howler", "Villager")));
        }

        [Test]
        public void ExceptionsAlsoWorkForTokens()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, MockDecks.Card("Boss", "{4}{R}", "Legendary Creature — Ogre", "", 4, 4));
            game.Resolve(0, TestCards.Sorcery("Create two tokens that are copies of target creature you control, except they aren't legendary and the token has haste."), "G", TestGame.On(boss));
            Assert.That(game.State.PendingChoice, Is.Null);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(tokens, Has.Count.EqualTo(2));
            Assert.That(tokens.All(t => t.HasKeyword(Keyword.Haste) && !t.Effective.HasType("Legendary")), Is.True);
        }

        [Test]
        public void PopulateCopiesATokenOfYourChoice()
        {
            var game = new TestGame().Main();
            game.Put(0, TestGame.Bear);
            game.Resolve(0, TestCards.RaiseTheAlarm, "WW");
            game.Resolve(0, TestCards.Sorcery("Populate."), "G");
            game.Choose(ChoiceType.Card, "Soldier", 0);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name == "Soldier" && c.IsToken), Is.EqualTo(3));
        }
    }
}

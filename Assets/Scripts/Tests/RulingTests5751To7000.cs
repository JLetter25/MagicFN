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
    /// <summary>What the official rulings say about cards that are ranked 5,751 to 7,000 in Commander.</summary>
    public sealed class RulingTests5751To7000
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
        public void SerrasEmblemKeepsOneLife()
        {
            var game = new TestGame().Main();
            var serra = game.Put(0, Real("Serra the Benevolent"));
            Effects(game).AddCounters(serra.InstanceId, CounterType.Loyalty, 2);
            game.Use(0, serra, "emblem");
            game.PassAround();
            var bear = game.Put(0, Bear);
            Effects(game).ChangeLife(0, -35);
            game.Resolve(0, Sorcery("~ deals 9 damage to target player."), "G", At(0));
            Assert.That((game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((1, false)));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(bear));
            game.Resolve(0, Sorcery("You lose 1 life."), "G");
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void BattlemagesBracersCopyTheMode()
        {
            var game = new TestGame().Main();
            var breya = game.Put(0, Real("Breya, Etherium Shaper"));
            var bracers = game.Put(0, Real("Battlemage's Bracers"));
            Effects(game).Attach(bracers.InstanceId, breya.InstanceId);
            var other = game.Put(0, Artifact("Stone"));
            var stone = game.Put(0, Artifact("Other"));
            game.GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, breya.InstanceId, 0, modes: new[] { 2 }));
            while (game.State.PendingChoice != null && game.State.PendingChoice.Prompt.Contains("acrifice")) game.Choose(game.Options.FindIndex(o => o.Contains("Stone") || o.Contains("Other")));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, breya.Zone, other.Zone, stone.Zone), Is.EqualTo((50, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void BringToLightCountsColors()
        {
            var game = new TestGame().Main();
            var (four, three) = (game.PutOnTop(0, MockDecks.Card("Four", "{4}", "Creature — Giant", "", 4, 4)), game.PutOnTop(0, MockDecks.Card("Three", "{3}", "Creature — Giant", "", 3, 3)));
            game.Cast(0, Real("Bring to Light"), "GUWWW");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.Options.Any(o => o.Contains("Four")), game.Options.Any(o => o.Contains("Three"))), Is.EqualTo((false, true)));
            game.Choose(game.Options.FindIndex(o => o.Contains("Three")));
            AnswerAll(game);
            Assert.That((three.Zone, four.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library)));
        }

        [Test]
        public void WanderingMinstrelIsTooLateForWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var tapped = MockDecks.Card("Grove", "", "Land — Town", "This land enters tapped.");
            game.Put(0, Real("The Wandering Minstrel"), ZoneType.Graveyard);
            game.Put(0, tapped, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all permanent cards from your graveyard to the battlefield."), "G");
            Assert.That(game.Named(0, "Grove").Single().IsTapped, Is.True);
            game.Submit(new PlayLand(0, game.Put(0, tapped, ZoneType.Hand).InstanceId));
            Assert.That(game.Named(0, "Grove").Count(c => !c.IsTapped), Is.EqualTo(1));
        }

        [Test]
        public void IsengardUnleashedTriplesAfterTheDivision()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Isengard Unleashed"), "RRRCC");
            var foe = game.Put(1, Creature(9, 9, "Prevent all damage that would be dealt to this creature."));
            game.Resolve(0, Instant("~ deals 2 damage to target creature."), "G", On(foe));
            game.Resolve(0, Sorcery("~ deals 1 damage to each player."), "G");
            Assert.That((foe.DamageMarked, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((6, 39, 37)));
        }

        [Test]
        public void StensiaMasqueradeInTheSecondDamageStep()
        {
            var game = new TestGame().Main();
            var masquerade = game.Put(0, Real("Stensia Masquerade"));
            var (attacker, blocker) = (game.Put(0, Creature(2, 2)), game.Put(1, Creature(2, 3)));
            game.Fight(attacker, At(1), blocker);
            game.PassAround();
            Assert.That(blocker.DamageMarked, Is.EqualTo(2));
            game.Resolve(0, Instant("Destroy target enchantment."), "G", On(masquerade));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((attacker.Zone, blocker.Zone, blocker.DamageMarked), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 2)));
        }

        [Test]
        public void PrideSovereignExertedByABorrower()
        {
            var game = new TestGame().Main();
            var cat = game.Put(0, Real("Pride Sovereign"));
            game.GiveMana(0, "W");
            game.Use(0, cat, "Create two");
            game.PassAround();
            Assert.That((Stats(cat), cat.IsTapped), Is.EqualTo(((4, 4), true)));
            game.Main(1).Main(2).Main(3).Main(0);
            Assert.That(cat.IsTapped, Is.True);
            game.Main(1).Main(2).Main(3).Main(0);
            Assert.That(cat.IsTapped, Is.False);
        }

        [Test]
        public void MinionsReturnOnAForeignToken()
        {
            foreach (var isToken in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
                var creature = isToken ? game.Named(0, "Elf").Single() : game.Put(1, Bear);
                game.Resolve(0, Real("Minion's Return"), "BCC", On(creature));
                game.Resolve(0, Sorcery("Destroy target creature."), "G", On(creature));
                AnswerAll(game);
                Assert.That(game.Player(0).Battlefield.Count(c => c.IsCreature), Is.EqualTo(isToken ? 0 : 2));
            }
        }

        [Test]
        public void JaceDrawsBeforeHeMills()
        {
            var game = new TestGame().Main();
            var (second, first) = (game.PutOnTop(0, Named("Second", 1, 1)), game.PutOnTop(0, Named("First", 1, 1)));
            var jace = game.Put(0, Real("Jace, Memory Adept"));
            game.Use(0, jace, "Draw a card", At(0));
            game.PassAround();
            Assert.That((first.Zone, second.Zone), Is.EqualTo((second.Zone == ZoneType.Graveyard ? ZoneType.Hand : ZoneType.Library, ZoneType.Graveyard)));
        }

        [Test]
        public void FormlessGenesisKeepsItsSizeAndIsEveryType()
        {
            var game = new TestGame().Main();
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Put(0, Forest, ZoneType.Graveyard);
            var genesis = game.Put(0, Real("Formless Genesis"), ZoneType.Graveyard);
            Assert.That(genesis.Effective.HasType("Goblin"), Is.True);
            var lands = game.Player(0).Graveyard.Count(c => c.Face.HasType("Land"));
            game.Put(0, Forest, ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, genesis.InstanceId, option: "Retrace"));
            AnswerAll(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(token), genesis.Zone), Is.EqualTo(((lands + 1, lands + 1), ZoneType.Graveyard)));
            game.Put(0, Forest, ZoneType.Graveyard);
            Assert.That(Stats(token), Is.EqualTo((lands + 1, lands + 1)));
        }

        [Test]
        public void RadhaCountsAttackersAtResolution()
        {
            var game = new TestGame().Main();
            var radha = game.Put(0, Real("Grand Warlord Radha"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((radha, At(1)), (one, At(2)), (two, At(1)));
            AnswerAll(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.Main(1);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void WrongTurnLeavesTheEquipment()
        {
            var game = new TestGame().Main();
            var (bear, sword) = (game.Put(0, Bear), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}")));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            game.Resolve(0, Real("Wrong Turn"), "UCC", At(1), On(bear));
            Assert.That((bear.ControllerId, sword.ControllerId, sword.AttachedToId), Is.EqualTo((1, 0, (int?)bear.InstanceId)));
        }

        [Test]
        public void DinosaurEggUsesItsLastToughness()
        {
            var game = new TestGame().Main();
            var egg = game.Put(0, Real("Dinosaur Egg"));
            game.Put(0, Creature(1, 3));
            AnswerAll(game);
            var spell = game.PutOnTop(0, MockDecks.Card("Four", "{4}", "Creature — Giant", "", 4, 4));
            game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(egg));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(egg));
            AnswerAll(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LastingTarfireNeedsYouToPutTheCounter()
        {
            foreach (var player in new[] { 0, 1 })
            {
                var game = new TestGame().Main(player);
                game.Put(0, Real("Lasting Tarfire"));
                var bear = game.Put(0, Bear);
                game.Resolve(player, Instant("Put a +1/+1 counter on target creature."), "G", On(bear));
                game.Resolve(player, Instant("Destroy target creature."), "G", On(bear));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(game.Player(2).Life, Is.EqualTo(player == 0 ? 38 : 40));
            }
        }

        [Test]
        public void SteelSeraphPrototypeInTheGraveyard()
        {
            var game = new TestGame().Main();
            var seraph = game.Put(0, Real("Steel Seraph"), ZoneType.Hand);
            game.GiveMana(0, "WWC");
            game.Submit(new CastSpell(0, seraph.InstanceId, option: LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == seraph.InstanceId).Option, faceIndex: LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == seraph.InstanceId).FaceIndex));
            AnswerAll(game);
            Assert.That((Stats(seraph), seraph.Effective.Colors.Single(), seraph.ManaValue), Is.EqualTo(((3, 3), ManaType.W, 3)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(seraph));
            Assert.That(game.Named(0, "Steel Seraph").All(c => Stats(c) == (3, 3)), Is.True);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            Assert.That((Stats(seraph), seraph.Effective.Colors.Count(), seraph.ManaValue), Is.EqualTo(((5, 4), 0, 6)));
        }

        [Test]
        public void SauronsWraithGoesWithoutARing()
        {
            var game = new TestGame().Main();
            var sauron = game.Put(0, Real("Sauron, the Necromancer"));
            var card = game.Put(0, Creature(1, 1, "Flying\nWhen this creature enters, you gain 3 life.", "Elf"), ZoneType.Graveyard);
            game.Attack((sauron, At(1)));
            AnswerAll(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(token), token.HasKeyword(Keyword.Menace), token.HasKeyword(Keyword.Flying), token.Effective.HasType("Wraith"), token.Effective.HasType("Elf"), token.IsTapped, game.Player(0).Life, card.Zone),
                Is.EqualTo(((3, 3), true, true, true, false, true, 43, ZoneType.Exile)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.Zero);
        }

        [Test]
        public void GetawayGlamerLooksWhenItResolves()
        {
            var game = new TestGame().Main();
            var (big, small) = (game.Put(1, Creature(4, 4)), game.Put(1, Creature(2, 2)));
            foreach (var target in new[] { small, big })
            {
                var glamer = game.Put(0, Real("Getaway Glamer"), ZoneType.Hand);
                game.GiveMana(0, "WCC");
                game.Submit(new CastSpell(0, glamer.InstanceId, modes: new[] { 1 }, targets: new[] { On(target) }));
                AnswerAll(game);
                Assert.That(target.Zone, Is.EqualTo(target == big ? ZoneType.Graveyard : ZoneType.Battlefield));
            }
        }

        [Test]
        public void ReprobationKeepsLegendsAndPumps()
        {
            var game = new TestGame().Main();
            var golem = game.Put(1, MockDecks.Card("Golem", "{4}", "Legendary Artifact Creature — Golem", "Flying", 4, 4));
            var land = game.Put(1, Forest);
            game.Resolve(0, Instant("Target creature gets +3/+3 until end of turn."), "G", On(golem));
            game.Resolve(0, Real("Reprobation"), "WC", On(golem));
            Assert.That((Stats(golem), golem.HasKeyword(Keyword.Flying), golem.Effective.HasType("Artifact"), golem.Effective.HasType("Legendary"), golem.Effective.HasType("Coward"), golem.Effective.HasType("Golem")),
                Is.EqualTo(((3, 4), false, false, true, true, false)));
            game.Resolve(0, Sorcery("Target land becomes a 5/5 creature until end of turn. It's still a land."), "G", On(land));
            game.Resolve(0, Real("Reprobation"), "WC", On(land));
            game.Main(1);
            Assert.That((land.IsCreature, Stats(land), land.Effective.HasType("Land")), Is.EqualTo((true, (0, 1), false)));
        }

        [Test]
        public void WarrenInstigatorWithOtherDamage()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Real("Warren Instigator"));
            var other = game.Put(0, Creature(1, 1, subtype: "Goblin"), ZoneType.Hand);
            game.Resolve(0, Sorcery("Target creature you control deals damage equal to its power to target opponent."), "G", On(goblin), At(1));
            AnswerAll(game);
            Assert.That((other.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 39)));
        }

        [Test]
        public void ProwessOfTheFairLeavesTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Prowess of the Fair"));
            game.Put(0, Creature(1, 1, subtype: "Elf"));
            game.Put(1, Creature(1, 1, subtype: "Elf"));
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(1));
        }

        [Test]
        public void DreadMarnCountsNontokenDeaths()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            game.Resolve(0, Real("Rise of the Dread Marn"), "BCC");
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(2));
        }

        [Test]
        public void StormKingsThunderCopiesTheNextSpell()
        {
            var game = new TestGame().Main();
            var thunder = game.Put(0, Real("Storm King's Thunder"), ZoneType.Hand);
            game.GiveMana(0, "RRRCC");
            game.Submit(new CastSpell(0, thunder.InstanceId, x: 2));
            AnswerAll(game);
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Instant("You gain 1 life."), "G");
                AnswerAll(game);
            }
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [Test]
        public void MasterOfKeysMillsWhenGone()
        {
            var game = new TestGame().Main();
            var graveyard = game.Player(0).Graveyard.Count;
            var card = game.Put(0, Real("The Master of Keys"), ZoneType.Hand);
            game.GiveMana(0, "WUBCCC");
            game.Submit(new CastSpell(0, card.InstanceId, x: 3));
            while (card.Zone != ZoneType.Battlefield) game.Pass();
            game.Resolve(0, Instant("Destroy target creature."), "G", On(card));
            AnswerAll(game);
            Assert.That(game.Player(0).Graveyard.Count - graveyard, Is.EqualTo(8));
        }

        [Test]
        public void GrimgrinGrowsEvenWithoutADeath()
        {
            var game = new TestGame().Main();
            var grimgrin = game.Put(0, Real("Grimgrin, Corpse-Born"));
            var foe = game.Put(1, Creature(3, 3, "Indestructible"));
            game.Attack((grimgrin, At(1)));
            AnswerAll(game);
            Assert.That((foe.Zone, Counters(grimgrin)), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void DigUpForItsCleaveCost()
        {
            var game = new TestGame().Main();
            var bear = game.PutOnTop(0, Named("Unique", 2, 2));
            var hand = game.Player(0).Hand.Count;
            var dig = game.Put(0, Real("Dig Up"), ZoneType.Hand);
            game.GiveMana(0, "BBGC");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == dig.InstanceId).ToList();
            Assert.That(cast.Count, Is.EqualTo(2));
            game.Submit(cast.Last());
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("nothing") || o.Contains("Find no")), Is.False);
            game.Choose(game.Options.FindIndex(o => o.Contains("Unique")));
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Hand, 1)));
        }

        [Test]
        public void JaradsOrdersWithOneCard()
        {
            var game = new TestGame().Main();
            var card = game.PutOnTop(0, Named("Unique", 2, 2));
            game.Cast(0, Real("Jarad's Orders"), "BGCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.Contains("Unique")));
            if (game.State.PendingChoice != null && game.State.PendingChoice.PlayerId == 0) game.Choose(game.Options.Count - 1);
            AnswerAll(game);
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void DaysUndoingEndsTheTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you draw a card, you gain 1 life.\nAt the beginning of each end step, you gain 10 life."));
            var undoing = game.Cast(0, Real("Day's Undoing"), "UCC");
            game.PassAround();
            for (var i = 0; i < 10 && game.State.ActivePlayerId == 0; i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That((game.State.ActivePlayerId, game.Player(0).Life, game.Player(0).Hand.Count, game.Player(1).Hand.Count, undoing.Zone), Is.EqualTo((1, 40, 7, 7, ZoneType.Exile)));
        }

        [Test]
        public void HexParasiteCountsWhatWasRemoved()
        {
            var game = new TestGame().Main();
            var (parasite, stone) = (game.Put(0, Real("Hex Parasite")), game.Put(1, Artifact("Stone")));
            Effects(game).AddCounters(stone.InstanceId, "charge", 2);
            game.GiveMana(0, "BCCCC");
            game.Submit(new ActivateAbility(0, parasite.InstanceId, 0, targets: new[] { On(stone) }, x: 4));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0) { if (game.State.PendingChoice != null) game.Choose(0); else game.ResolveStack(); }
            Assert.That((stone.GetCounters("charge"), Stats(parasite)), Is.EqualTo((0, (3, 1))));
        }

        [Test]
        public void PrimalCommandAndItself()
        {
            var game = new TestGame().Main();
            var stone = game.Put(1, Artifact("Stone"));
            game.Put(1, Bear, ZoneType.Graveyard);
            var command = game.Put(0, Real("Primal Command"), ZoneType.Hand);
            game.GiveMana(0, "GGCCC");
            game.Submit(new CastSpell(0, command.InstanceId, modes: new[] { 1, 2 }, targets: new[] { On(stone), At(1) }));
            AnswerAll(game);
            Assert.That((command.Zone, stone.Zone, game.Player(1).Graveyard.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Library, 0)));
        }

        [Test]
        public void LegolasSeesALegendEnterWithHim()
        {
            var game = new TestGame().Main();
            var legolas = game.Put(0, Real("Legolas Greenleaf"), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Hero", "{1}", "Legendary Creature — Human", "", 2, 2), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That(Counters(legolas), Is.EqualTo(1));
        }

        [Test]
        public void RielleDrawsBeforeTheSpell()
        {
            var game = new TestGame().Main();
            var rielle = game.Put(0, Real("Rielle, the Everwise"));
            game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            Assert.That(rielle.Power, Is.EqualTo(1));
            var hand = game.Player(0).Hand.Count;
            var card = game.Put(0, Instant("As an additional cost to cast this spell, discard two cards.\nYou gain 5 life."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, card.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((hand, 40)));
        }

        [Test]
        public void MirrorformChangesWithoutEntering()
        {
            var game = new TestGame().Main();
            var (stone, bear, land) = (game.Put(0, Artifact("Stone")), game.Put(0, Bear), game.Put(0, Forest));
            var foe = game.Put(1, MockDecks.Card("Giant", "{4}", "Creature — Giant", "When this creature enters, you gain 7 life.\nThis creature enters with two +1/+1 counters on it.", 5, 5));
            game.Resolve(0, Real("Mirrorform"), "UUCCCC", On(foe));
            AnswerAll(game);
            Assert.That((stone.Name, bear.Name, land.Name, Counters(stone), game.Player(0).Life), Is.EqualTo(("Giant", "Giant", "Forest", 0, 40)));
        }

        [Test]
        public void ReaperFromTheAbyssMustChoose()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Reaper from the Abyss"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(game.Put(1, Bear)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TangleStunsOnlyTheAttackers()
        {
            var game = new TestGame().Main(1);
            var (attacker, home) = (game.Put(1, Bear), game.Put(1, Bear));
            game.Attack((attacker, At(0)));
            Effects(game).SetTapped(home.InstanceId, true);
            HandOver(game, 0);
            game.Resolve(0, Real("Tangle"), "GC");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Main(2).Main(3).Main(0).Main(1);
            Assert.That((attacker.IsTapped, home.IsTapped), Is.EqualTo((true, false)));
        }

        [Test]
        public void ShriekwoodDevourerLooksAtTheAttackers()
        {
            var game = new TestGame().Main();
            var devourer = game.Put(0, Real("Shriekwood Devourer"));
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 5; i++) Effects(game).SetTapped(game.Put(0, Forest).InstanceId, true);
            game.Attack((bear, At(1)));
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn."), "G", On(bear));
            AnswerAll(game);
            Assert.That((game.Named(0, "Forest").Count(c => !c.IsTapped), devourer.IsTapped), Is.EqualTo((3, false)));
        }

        [Test]
        public void SpelldancerCopiesACounteredSpell()
        {
            var game = new TestGame().Main();
            var dancer = game.Put(0, Real("Mercurial Spelldancer"));
            Effects(game).AddCounters(dancer.InstanceId, "oil", 2);
            game.Attack((dancer, At(1)));
            for (var i = 0; i < 20 && game.State.Stack.Count == 0; i++) game.Pass();
            AnswerAll(game);
            var log = "";
            game.AdvanceTo(TurnStep.PostcombatMain);
            var spell = game.Cast(0, Instant("You gain 3 life."), "G");
            while (game.State.PendingChoice != null) { log += game.State.PendingChoice.Prompt + string.Join("|", game.Options); game.Choose(0); }
            TestContext.WriteLine(log);
            game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void MoltenPrimordialTakesOneFromEach()
        {
            var game = new TestGame().Main();
            var foes = Enumerable.Range(1, 3).Select(i => game.Put(i, Bear)).ToList();
            foreach (var foe in foes) Effects(game).SetTapped(foe.InstanceId, true);
            game.Cast(0, Real("Molten Primordial"), "RRCCCCC");
            AnswerAll(game);
            Assert.That(foes.All(c => c.ControllerId == 0 && !c.IsTapped && c.HasKeyword(Keyword.Haste)), Is.True);
            game.Main(1);
            Assert.That(foes.Select(c => c.ControllerId), Is.EqualTo(new[] { 1, 2, 3 }));
        }

        [Test]
        public void OonasBlackguardAndWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Oona's Blackguard"), ZoneType.Graveyard);
            var rogue = game.Put(0, Creature(1, 1, subtype: "Rogue"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Assert.That(Counters(rogue), Is.Zero);
            var theirs = game.Put(1, Creature(1, 1, "This creature enters with two +1/+1 counters on it.", "Rogue"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Put target creature card from a graveyard onto the battlefield under your control."), "G", On(theirs));
            Assert.That(Counters(theirs), Is.EqualTo(3));
        }

        [Test]
        public void SlaughterPactWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var pact = game.Cast(0, Real("Slaughter Pact"), "", On(foe));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(foe));
            game.PassAround();
            Assert.That(pact.Zone, Is.EqualTo(ZoneType.Graveyard));
            EmptyHand(game, 0);
            game.Main(1).Main(2).Main(3).Main(0);
            Assert.That(game.Player(0).HasLost, Is.False);
            var second = new TestGame().Main();
            second.Resolve(0, Real("Slaughter Pact"), "", On(second.Put(1, Bear)));
            EmptyHand(second, 0);
            second.Main(1).Main(2).Main(3);
            while (second.State.ActivePlayerId == 3) { if (second.State.PendingChoice != null) second.Choose(0); else second.Pass(); }
            for (var i = 0; i < 20 && !second.Player(0).HasLost && second.State.Step != TurnStep.PrecombatMain; i++) { if (second.State.PendingChoice != null) second.Choose(second.State.PendingChoice.PlayerId == 0 ? second.Options.Count - 1 : 0); else second.Pass(); }
            Assert.That(second.Player(0).HasLost, Is.True);
        }

        [Test]
        public void SolidGroundTwiceAndWhileEntering()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            game.Cast(0, Real("Solid Ground"), "GCCC");
            AnswerAll(game);
            Assert.That(Counters(land), Is.EqualTo(4));
            game.Put(0, Real("Solid Ground"));
            var hydra = game.Resolve(0, Creature(1, 1, "This creature enters with two +1/+1 counters on it."), "G");
            Assert.That(Counters(hydra), Is.EqualTo(4));
        }

        [Test]
        public void GoShintaiCountsShrinesAtTheEnd()
        {
            var game = new TestGame().Main();
            var shrine = game.Put(0, Real("Go-Shintai of Boundless Vigor"));
            var other = game.Put(0, MockDecks.Card("Quiet Shrine", "{2}", "Legendary Enchantment — Shrine", ""));
            game.AdvanceTo(TurnStep.EndStep);
            game.GiveMana(0, "C");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Quiet"))));
            game.PassAround();
            Assert.That((Counters(other), Counters(shrine)), Is.EqualTo((2, 0)));
        }

        [Test]
        public void KnightOfTheReliquaryElsewhere()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Graveyard);
            var lands = game.Player(0).Graveyard.Count(c => c.Face.HasType("Land"));
            var (knight, card) = (game.Put(0, Real("Knight of the Reliquary")), game.Put(0, Real("Knight of the Reliquary"), ZoneType.Graveyard));
            Assert.That((Stats(knight), Stats(card)), Is.EqualTo(((2 + lands, 2 + lands), (2, 2))));
        }

        [Test]
        public void ArchiveTrapAfterASearch()
        {
            var game = new TestGame().Main(1);
            var trap = game.Put(0, Real("Archive Trap"), ZoneType.Hand);
            HandOver(game, 0);
            game.AssertRejected(new CastSpell(0, trap.InstanceId, targets: new[] { At(2) }), "");
            HandOver(game, 1);
            game.Resolve(1, Instant("Search your library for a creature card, reveal it, put it into your hand, then shuffle."), "G");
            AnswerAll(game);
            HandOver(game, 0);
            var library = game.Player(2).Library.Count;
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == trap.InstanceId);
            game.Submit(new CastSpell(0, trap.InstanceId, option: cast.Option, targets: new[] { At(2) }));
            AnswerAll(game);
            Assert.That(library - game.Player(2).Library.Count, Is.EqualTo(13));
        }

        [Test]
        public void TarrasqueWasCast()
        {
            var game = new TestGame().Main();
            var cast = game.Resolve(0, Real("The Tarrasque"), "GGGCCCCCC");
            Assert.That((cast.HasKeyword(Keyword.Haste), cast.HasKeyword("Ward {10}")), Is.EqualTo((true, true)));
            var other = game.Put(1, Real("The Tarrasque"));
            Assert.That((other.HasKeyword(Keyword.Haste), other.HasKeyword("Ward {10}")), Is.EqualTo((false, false)));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(other));
            var foe = game.Put(1, Creature(3, 3));
            game.Attack((cast, At(1)));
            AnswerAll(game);
            Assert.That((foe.Zone, cast.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void NyleasInterventionDealsItOnce()
        {
            var game = new TestGame().Main();
            var bird = game.Put(1, Creature(1, 9, "Flying"));
            game.Put(0, Enchantment("If a source you control would deal damage to a permanent, it deals that much damage plus 1 to that permanent instead."));
            var card = game.Put(0, Real("Nylea's Intervention"), ZoneType.Hand);
            game.GiveMana(0, "GGCCC");
            game.Submit(new CastSpell(0, card.InstanceId, modes: new[] { 1 }, x: 3));
            AnswerAll(game);
            Assert.That(bird.DamageMarked, Is.EqualTo(7));
        }

        [Test]
        public void FuryOfTheHordeCannotExileItself()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var fury = game.Put(0, Real("Fury of the Horde"), ZoneType.Hand);
            game.Put(0, MockDecks.Card("Spark", "{R}", "Instant", "You gain 1 life."), ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == fury.InstanceId), Is.False);
            game.Put(0, MockDecks.Card("Spark", "{R}", "Instant", "You gain 1 life."), ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == fury.InstanceId), Is.True);
        }

        [Test]
        public void AcererakAsksEveryOpponent()
        {
            var game = new TestGame().Main();
            var lich = game.Put(0, Real("Acererak the Archlich"));
            var bear = game.Put(1, Bear);
            game.Attack((lich, At(2)));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            AnswerAll(game);
            Assert.That((bear.Zone, game.Named(0, "Zombie").Count), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void PlayingHigureWithNinjutsu()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var higure = game.Put(0, Real("Higure, the Still Wind"), ZoneType.Hand);
            var ninja = game.PutOnTop(0, Creature(1, 1, subtype: "Ninja"));
            game.Attack((bear, At(1)));
            while (game.State.Step != TurnStep.DeclareBlockers) game.Pass();
            HandOver(game, 0);
            game.GiveMana(0, "UUCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == higure.InstanceId));
            AnswerAll(game);
            Assert.That((bear.Zone, higure.Zone, higure.IsTapped), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((game.Player(1).Life, ninja.Zone), Is.EqualTo((37, ZoneType.Hand)));
        }

        [Test]
        public void IxhelsCardsStayPlayable()
        {
            var game = new TestGame().Main();
            var ixhel = game.Put(0, Real("Ixhel, Scion of Atraxa"));
            Effects(game).AddPoison(1, 3);
            var card = game.PutOnTop(1, MockDecks.Card("Blue Bear", "{U}{U}", "Creature — Bear", "", 2, 2));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((card.Zone, card.IsKnownTo(0), card.IsKnownTo(1), card.IsKnownTo(2)), Is.EqualTo((ZoneType.Exile, true, false, false)));
            Effects(game).MoveCards(new[] { ixhel.InstanceId }, ZoneType.Graveyard);
            game.Main(1).Main(2).Main(3).Main(0);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, card.InstanceId));
            AnswerAll(game);
            Assert.That((card.Zone, card.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void EnergybendingForTheLandsYouHave()
        {
            var game = new TestGame().Main();
            var early = game.Put(0, Forest);
            game.Resolve(0, Real("Energybending"), "CC");
            var late = game.Put(0, Forest);
            Assert.That((early.Effective.HasType("Island"), late.Effective.HasType("Island")), Is.EqualTo((true, false)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == early.InstanceId), Is.EqualTo(5));
        }

        [Test]
        public void ZaxaraWithParallelLives()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Zaxara, the Exemplary"));
            game.Put(0, Real("Parallel Lives"));
            foreach (var x in new[] { 3, 0 })
            {
                var spell = game.Put(0, MockDecks.Card("Gain", "{X}{G}", "Instant", "You gain X life."), ZoneType.Hand);
                game.GiveMana(0, "GCCC");
                game.Submit(new CastSpell(0, spell.InstanceId, x: x));
                AnswerAll(game);
                Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(Stats), Is.EqualTo(new[] { (3, 3), (3, 3) }));
            }
        }

        [Test]
        public void WheelAndDealForNobody()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var deal = game.Put(0, Real("Wheel and Deal"), ZoneType.Hand);
            game.GiveMana(0, "UCCC");
            game.AssertRejected(new CastSpell(0, deal.InstanceId, targets: new[] { At(0) }), "");
            game.Submit(new CastSpell(0, deal.InstanceId, targets: new GameTarget[0]));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void ArcadesLeavesDuringCombat()
        {
            foreach (var leaves in new[] { false, true })
            {
                var game = new TestGame().Main();
                var arcades = game.Put(0, Real("Arcades, the Strategist"));
                var wall = game.Put(0, Creature(1, 5, "Defender"));
                AnswerAll(game);
                game.Attack((wall, At(1)));
                Assert.That(wall.Power, Is.EqualTo(1));
                if (leaves) game.Resolve(0, Instant("Destroy target creature."), "G", On(arcades));
                game.AdvanceTo(TurnStep.EndOfCombat);
                Assert.That(game.Player(1).Life, Is.EqualTo(leaves ? 39 : 35));
            }
        }

        [Test]
        public void EpharaLooksAtTheTurnBefore()
        {
            foreach (var another in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Resolve(0, Real("Ephara, God of the Polis"), "WUCC");
                if (another)
                {
                    var bear = game.Resolve(0, Bear, "GG");
                    game.Resolve(0, Sorcery("Destroy target creature."), "G", On(bear));
                }
                EmptyHand(game, 0);
                var library = game.Player(0).Library.Count;
                game.Main(1);
                Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(another ? 1 : 0));
            }
        }

        [Test]
        public void ViewpointSynchronizationWithTwoLands()
        {
            foreach (var count in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                var hand = game.Player(0).Hand.Count;
                game.Cast(0, Real("Viewpoint Synchronization"), "GCCCC");
                while (game.State.PendingChoice == null) game.Pass();
                for (var i = 0; i < count; i++) game.Choose(0);
                if (count == 2) game.Choose(game.Options.Count - 1);
                AnswerAll(game);
                var lands = game.Named(0, "Forest");
                Assert.That((lands.Count, lands.All(l => l.IsTapped), game.Player(0).Hand.Count - hand), Is.EqualTo((2, true, count - 2)));
            }
        }

        [Test]
        public void SpiritOfTheLabyrinthStopsReplacements()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Spirit of the Labyrinth"));
            var hand = game.Player(0).Hand.Count;
            game.Put(0, Enchantment("If you would draw a card, you gain 5 life instead."));
            game.Resolve(0, Sorcery("Draw three cards."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((0, 40)), "one card was drawn in the draw step");
            var second = new TestGame().Main();
            second.Put(1, Real("Spirit of the Labyrinth"));
            var other = second.Player(2).Hand.Count;
            second.Resolve(0, Sorcery("Each player draws three cards."), "G");
            Assert.That(second.Player(2).Hand.Count - other, Is.EqualTo(1));
        }

        [Test]
        public void BreathOfFuryNeedsAnotherCreature()
        {
            foreach (var hasOther in new[] { false, true })
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Bear);
                var breath = game.Resolve(0, Real("Breath of Fury"), "RRCC", On(bear));
                var other = hasOther ? game.Put(0, Bear) : null;
                game.Attack((bear, At(1)));
                game.AdvanceTo(TurnStep.EndOfCombat);
                AnswerAll(game);
                Assert.That((bear.Zone, breath.Zone), Is.EqualTo((ZoneType.Graveyard, hasOther ? ZoneType.Battlefield : ZoneType.Graveyard)));
                for (var i = 0; i < 12 && game.State.Step != TurnStep.PostcombatMain && game.State.Step != TurnStep.BeginningOfCombat; i++) game.Pass();
                Assert.That(game.State.Step, Is.EqualTo(hasOther ? TurnStep.BeginningOfCombat : TurnStep.PostcombatMain));
                if (hasOther) Assert.That(breath.AttachedToId, Is.EqualTo((int?)other.InstanceId));
            }
        }

        [Test]
        public void SageOfTheMazeCountsOnce()
        {
            var game = new TestGame().Main();
            var gate = MockDecks.Card("Gate", "", "Land — Gate", "{T}: Add {G}.");
            var (sage, land) = (game.Put(0, Real("Sage of the Maze")), game.Put(0, gate));
            game.Use(0, sage, "target land", On(land));
            game.ResolveStack();
            game.Put(0, gate);
            Assert.That((Stats(land), land.HasKeyword(Keyword.Haste), land.Effective.HasType("Gate"), land.Effective.HasType("Citizen")), Is.EqualTo(((2, 2), true, true, true)));
        }

        [Test]
        public void KillingWaveAsksInTurnOrder()
        {
            var game = new TestGame().Main();
            var (mine, second, theirs) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear));
            Effects(game).ChangeLife(1, -38);
            var wave = game.Put(0, Real("Killing Wave"), ZoneType.Hand);
            game.GiveMana(0, "BCCC");
            game.Submit(new CastSpell(0, wave.InstanceId, x: 3));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            game.Choose(0);
            Assert.That((mine.Zone, second.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 40)), "it happens only after everybody has decided");
            game.Choose(1);
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, theirs.Zone, new[] { mine, second }.Count(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo((37, 2, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ReplenishWithAnAuraForAnEnchantment()
        {
            var game = new TestGame().Main();
            var aura = MockDecks.Card("Cover", "{1}", "Enchantment — Aura", "Enchant enchantment\nEnchanted enchantment has indestructible.");
            var (first, second) = (game.Put(0, aura, ZoneType.Graveyard), game.Put(0, Enchantment("You have no maximum hand size."), ZoneType.Graveyard));
            const string replenish = "Return all enchantment cards from your graveyard to the battlefield.";
            game.Resolve(0, Sorcery(replenish), "G");
            AnswerAll(game);
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            game.Resolve(0, Sorcery(replenish), "G");
            AnswerAll(game);
            Assert.That((first.Zone, first.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (int?)second.InstanceId)));
        }

        [Test]
        public void VictorStopsAfterTheThirdTime()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Victor, Valgavoth's Seneschal"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(1, Bear, ZoneType.Graveyard)).ToList();
            var hand = game.Player(2).Hand.Count;
            for (var i = 0; i < 5; i++)
            {
                game.Resolve(0, Enchantment("You have no maximum hand size."), "G");
                AnswerAll(game);
            }
            Assert.That((bears.Count(b => b.Zone == ZoneType.Battlefield && b.ControllerId == 0), hand - game.Player(2).Hand.Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void NabanSeesWhatEntersWithHim()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life."));
            game.Put(0, Real("Naban, Dean of Iteration"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1, "When this creature enters, you gain 10 life.", "Wizard"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1, "This creature enters with a +1/+1 counter on it.", "Elf"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + 2 + 2 + 1 + 20));
        }

        [Test]
        public void DistortionStrikeCounteredDoesNotRebound()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var strike = game.Cast(0, Real("Distortion Strike"), "U", On(bear));
            game.Resolve(0, Instant("Counter target spell."), "G", On(strike));
            Assert.That(strike.Zone, Is.EqualTo(ZoneType.Graveyard));
            var second = game.Resolve(0, Real("Distortion Strike"), "U", On(bear));
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Instant("Target creature loses all abilities until end of turn."), "G", On(bear));
            var blocker = game.Put(1, Bear);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, blocker.Zone), Is.EqualTo((37, ZoneType.Battlefield)));
            game.Main(1).Main(2).Main(3);
            while (game.State.ActivePlayerId == 3) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            AnswerAll(game);
            Assert.That((second.Zone, bear.Power), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void EmeritusIsPreparedAgainByItsCopy()
        {
            var game = new TestGame().Main();
            var emeritus = game.Resolve(0, Two("Emeritus of Conflict"), "RC");
            for (var i = 0; i < 2; i++) game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That(emeritus.IsPrepared, Is.True);
            var second = new TestGame().Main();
            var other = second.Put(0, Two("Emeritus of Conflict"));
            for (var i = 0; i < 3; i++) second.Resolve(0, Instant("You gain 1 life."), "G");
            second.Main(1);
            for (var i = 0; i < 2; i++)
            {
                HandOver(second, 0);
                second.Resolve(0, Instant("You gain 1 life."), "G");
            }
            HandOver(second, 0);
            second.GiveMana(0, "R");
            var cast = LegalActionGenerator.GetLegalActions(second.State, 0).OfType<CastSpell>().First(a => second.State.GetCard(a.CardId).IsToken);
            second.Submit(new CastSpell(0, cast.CardId, targets: new[] { At(1) }, option: cast.Option, faceIndex: cast.FaceIndex));
            AnswerAll(second);
            Assert.That((second.Player(1).Life, other.IsPrepared), Is.EqualTo((37, true)));
        }

        [Test]
        public void TreetopVillageAnimatedAgain()
        {
            var game = new TestGame().Main();
            var village = game.Put(0, Real("Treetop Village"));
            game.GiveMana(0, "GC");
            game.Use(0, village, "becomes");
            game.ResolveStack();
            game.Resolve(0, Instant("Target creature has base power and toughness 0/1 until end of turn."), "G", On(village));
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(village));
            Assert.That(Stats(village), Is.EqualTo((1, 2)));
            game.GiveMana(0, "GC");
            game.Use(0, village, "becomes");
            game.ResolveStack();
            Assert.That(Stats(village), Is.EqualTo((4, 4)));
        }

        [Test]
        public void MemoryDelugeCopied()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var deluge = game.Cast(0, Real("Memory Deluge"), "UUCC");
            game.Resolve(0, Instant("Copy target instant or sorcery spell."), "G", On(deluge));
            game.PassAround();
            Assert.That((game.State.PendingChoice, game.Player(0).Hand.Count - hand), Is.EqualTo((game.State.PendingChoice, 0)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "the copy did nothing");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void ShowAndTellPutsEverythingTogether()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1 }) EmptyHand(game, player);
            var card = Creature(1, 1, "Whenever another creature enters, you gain 1 life.");
            game.Put(0, card, ZoneType.Hand);
            game.Put(1, card, ZoneType.Hand);
            game.Cast(0, Real("Show and Tell"), "UCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            game.Choose(0);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsCreature), Is.Zero);
            while (game.State.PendingChoice != null) game.Choose(game.State.PendingChoice.PlayerId == 1 ? 0 : game.Options.Count - 1);
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 41)));
        }

        [Test]
        public void ObekaGetsUpkeepsAfterCombat()
        {
            var game = new TestGame().Main();
            var obeka = game.Put(0, Real("Obeka, Splitter of Seconds"));
            game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            game.Attack((obeka, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Life, game.State.ActivePlayerId, game.Player(0).Hand.Count), Is.EqualTo((42, 0, hand)));
        }

        [Test]
        public void LilianaMakesOthersLoseLife()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            EmptyHand(game, 1);
            var hand = game.Player(2).Hand.Count;
            var liliana = game.Put(0, Real("Liliana, Waker of the Dead"));
            game.Use(0, liliana, "Each player discards");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life, hand - game.Player(2).Hand.Count), Is.EqualTo((40, 37, 40, 1)));
        }

        [Test]
        public void RiteOfPassageNeedsRealDamage()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rite of Passage"));
            var (safe, big) = (game.Put(0, Creature(2, 4, "Prevent all damage that would be dealt to this creature.")), game.Put(0, Creature(2, 4)));
            game.Resolve(0, Sorcery("~ deals 1 damage to each creature."), "G");
            AnswerAll(game);
            Assert.That((Counters(safe), Counters(big)), Is.EqualTo((0, 1)));
        }

        [Test]
        public void UnsealingLooksAtThePowerOnTheStack()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sarkhan's Unsealing"));
            game.Cast(0, Creature(1, 1, "This creature enters with nine +1/+1 counters on it."), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            AnswerAll(game);
            var foe = game.Put(1, Creature(2, 4));
            game.Resolve(0, MockDecks.Card("Counter", "{G}", "Creature — Elf", "This creature's power is equal to your life total.", null, 4), "G");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, foe.Zone), Is.EqualTo((36, 36, ZoneType.Graveyard)));
        }

        [Test]
        public void HadesAndYourOwnSpell()
        {
            var game = new TestGame().Main();
            var hades = game.Put(0, Two("Emet-Selch, Unsundered"));
            for (var i = 0; i < 14; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.Main(1).Main(2).Main(3).Main(0);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(hades.Name, Does.StartWith("Hades"));
            var bear = game.Put(0, Bear);
            game.Put(0, Enchantment("Whenever a creature you control dies, you gain 5 life."));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(bear));
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 40)));
            var spell = game.Resolve(0, Sorcery("Destroy target creature."), "G", On(hades));
            Assert.That((hades.Zone, spell.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void VraskasTreasureKeepsNameAndAbilities()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vraska, the Silencer"));
            var foe = game.Put(1, MockDecks.Card("Hero", "{2}{W}", "Legendary Enchantment Creature — God", "Whenever you gain life, draw a card.", 3, 3));
            game.GiveMana(0, "C");
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(foe));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0) { if (game.State.PendingChoice != null) game.Choose(0); else game.ResolveStack(); }
            Assert.That((foe.Zone, foe.ControllerId, foe.IsTapped, foe.IsCreature, foe.Effective.HasType("Enchantment"), foe.Effective.HasType("Legendary"), foe.Effective.HasType("God"), foe.Effective.HasType("Treasure")),
                Is.EqualTo((ZoneType.Battlefield, 0, true, false, false, true, false, true)));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void MichikoTriggersOncePerSource()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Michiko Konda, Truth Seeker"));
            for (var i = 0; i < 5; i++) game.Put(1, Forest);
            game.Resolve(1, Instant("~ deals 3 damage to target player."), "G", At(0));
            AnswerAll(game);
            Assert.That(game.Player(1).Battlefield.Count, Is.EqualTo(4));
            var (one, two) = (game.Put(1, Bear), game.Put(1, Bear));
            game.Attack((one, At(0)), (two, At(0)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That(game.Player(1).Battlefield.Count, Is.EqualTo(4));
        }

        [Test]
        public void ScionForgetsItsAbility()
        {
            var game = new TestGame().Main();
            var scion = game.Put(0, Real("Scion of the Ur-Dragon"));
            var dragon = game.PutOnTop(0, MockDecks.Card("Big Dragon", "{6}", "Creature — Dragon", "Flying, trample", 8, 8));
            game.GiveMana(0, "CC");
            game.Use(0, scion, "Search");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Effects(game).MoveCards(new[] { dragon.InstanceId }, ZoneType.Exile);
            game.GiveMana(0, "CC");
            Assert.That((scion.Name, Stats(scion), CanUse(game, scion)), Is.EqualTo(("Big Dragon", (8, 8), false)));
            game.Main(1);
            Assert.That(scion.Name, Is.EqualTo("Scion of the Ur-Dragon"));
        }

        [Test]
        public void KariZevGoneBeforeTheEndOfCombat()
        {
            var game = new TestGame().Main();
            var kari = game.Put(0, Real("Kari Zev, Skyship Raider"));
            game.Attack((kari, At(1)));
            AnswerAll(game);
            var ragavan = game.Named(0, "Ragavan").Single();
            game.Resolve(0, Instant("Destroy target creature."), "G", On(kari));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Named(0, "Ragavan").Count, game.Player(1).Life, ragavan.Zone), Is.EqualTo((0, 38, ragavan.Zone)));
        }

        [Test]
        public void CruelUltimatumAsADraw()
        {
            var game = new TestGame(2).Main();
            Effects(game).ChangeLife(1, -36);
            Effects(game).MoveCards(game.Player(0).Library.Skip(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Resolve(0, Real("Cruel Ultimatum"), "UUBBBRR", At(1));
            while (!game.State.IsGameOver && game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)null)));
        }

        [Test]
        public void SavraWithTwoColors()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Savra, Queen of the Golgari"));
            var (mine, theirs) = (game.Put(0, MockDecks.Card("Both", "{B}{G}", "Creature — Elf", "", 2, 2)), game.Put(1, Bear));
            var altar = game.Put(0, MockDecks.Card("Altar", "{1}", "Artifact", "Sacrifice a creature: You gain 1 life."));
            game.Use(0, altar, "You gain");
            while (game.State.PendingChoice != null && mine.Zone == ZoneType.Battlefield) game.Choose(game.Options.FindIndex(o => o.Contains("Both")));
            AnswerAll(game);
            Assert.That((mine.Zone, theirs.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 41)));
        }

        [Test]
        public void ArcboundCrusherAndMinusCounters()
        {
            var game = new TestGame().Main();
            var crusher = game.Resolve(0, Real("Arcbound Crusher"), "CCCC");
            var golem = game.Resolve(0, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1), "G");
            AnswerAll(game);
            Assert.That(Counters(crusher), Is.EqualTo(2));
            game.Resolve(0, Sorcery("Put three -1/-1 counters on target creature."), "G", On(crusher));
            AnswerAll(game);
            Assert.That((crusher.Zone, Counters(golem)), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void MinionOfTheMightyBringsADragon()
        {
            var game = new TestGame().Main();
            var (minion, big) = (game.Put(0, Real("Minion of the Mighty")), game.Put(0, Creature(6, 6)));
            var dragon = game.Put(0, Creature(5, 5, "Flying", "Dragon"), ZoneType.Hand);
            game.Attack((minion, At(1)), (big, At(2)));
            game.Resolve(0, Instant("Target creature gets -5/-0 until end of turn."), "G", On(big));
            AnswerAll(game);
            Assert.That((dragon.Zone, dragon.IsTapped, game.State.Combat.Attackers.Any(a => a.CardId == dragon.InstanceId)), Is.EqualTo((ZoneType.Battlefield, true, true)));
        }

        [Test]
        public void WhipMakesOtherEquipmentCheaper()
        {
            var game = new TestGame().Main();
            var whip = game.Resolve(0, Real("Bladehold War-Whip"), "RWC");
            AnswerAll(game);
            var rebel = game.State.GetCard(whip.AttachedToId.Value);
            Assert.That((rebel.IsToken, rebel.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, true)));
            var (one, colored) = (game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {W}")));
            Assert.That((CanUse(game, one), CanUse(game, colored)), Is.EqualTo((true, false)));
            game.GiveMana(0, "RWCC");
            Assert.That(CanUse(game, whip), Is.False);
        }

        [Test]
        public void OmnathKeepsColorlessMana()
        {
            var game = new TestGame().Main();
            var omnath = game.Put(0, Real("Omnath, Locus of the Void"));
            game.GiveMana(0, "GGR");
            Assert.That(Stats(omnath), Is.EqualTo((9, 9)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That((game.Player(0).ManaPool[ManaType.C], game.Player(0).ManaPool.Total), Is.EqualTo((3, 3)));
            game.Main(1);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            HandOver(game, 0);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(omnath));
            game.Main(2);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void WorldgorgerLeavesTooEarly()
        {
            foreach (var early in new[] { true, false })
            {
                var game = new TestGame().Main();
                var (bear, land) = (game.Put(0, Bear), game.Put(0, Forest));
                var dragon = game.Cast(0, Real("Worldgorger Dragon"), "RRRCCC");
                while (dragon.Zone != ZoneType.Battlefield) game.Pass();
                if (!early) game.ResolveStack();
                game.Resolve(0, Instant("Destroy target creature."), "G", On(dragon));
                AnswerAll(game);
                Assert.That((bear.Zone, land.Zone), Is.EqualTo(early ? (ZoneType.Exile, ZoneType.Exile) : (ZoneType.Battlefield, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void MazemindTomeGoneMeansNoLife()
        {
            foreach (var gone in new[] { true, false })
            {
                var game = new TestGame().Main();
                var tome = game.Put(0, Real("Mazemind Tome"));
                Effects(game).AddCounters(tome.InstanceId, "page", 4);
                game.PassAround();
                if (gone)
                {
                    game = new TestGame().Main();
                    tome = game.Put(0, Real("Mazemind Tome"));
                    Effects(game).AddCounters(tome.InstanceId, "page", 3);
                    game.Use(0, tome, "Scry");
                    game.Resolve(0, Instant("Destroy target artifact."), "G", On(tome));
                }
                AnswerAll(game);
                Assert.That((tome.Zone, game.Player(0).Life), Is.EqualTo(gone ? (ZoneType.Graveyard, 40) : (ZoneType.Exile, 44)));
            }
        }

        [Test]
        public void RuxaHelpsCreaturesWithoutAbilities()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ruxa, Patient Professor"));
            var (plain, bird, given) = (game.Put(0, Bear), game.Put(0, Creature(2, 2, "Flying")), game.Put(0, Bear));
            AnswerAll(game);
            game.Resolve(0, Instant("Target creature gains trample until end of turn."), "G", On(given));
            Assert.That((Stats(plain), Stats(bird), Stats(given)), Is.EqualTo(((3, 3), (2, 2), (2, 2))));
            game.Resolve(0, Instant("Target creature loses all abilities until end of turn."), "G", On(bird));
            Assert.That(Stats(bird), Is.EqualTo((3, 3)));
        }

        [Test]
        public void HauntwoodsShriekerTurnsOnlyCreatures()
        {
            var game = new TestGame().Main();
            var shrieker = game.Put(0, Real("Hauntwoods Shrieker"));
            game.PutOnTop(0, Forest);
            game.PutOnTop(0, MockDecks.Card("Giant", "{6}", "Creature — Giant", "", 6, 6));
            game.Resolve(0, Sorcery("Manifest the top card of your library."), "G");
            game.Resolve(0, Sorcery("Manifest the top card of your library."), "G");
            foreach (var card in game.Player(0).Battlefield.Where(c => c.IsFaceDown).ToList())
            {
                game.GiveMana(0, "GC");
                game.Use(0, shrieker, "Reveal", On(card));
                AnswerAll(game);
            }
            Assert.That((game.Named(0, "Giant").Count(c => !c.IsFaceDown), game.Player(0).Battlefield.Count(c => c.IsFaceDown)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void BlessedSanctuaryStopsNoncombatDamage()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Blessed Sanctuary"));
            var bear = game.Put(0, Creature(2, 3));
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Battlefield);
            game.PassAround();
            HandOver(game, 1);
            game.Resolve(1, Instant("~ deals 2 damage to each creature and each player."), "G");
            game.Resolve(1, Sorcery("Each opponent loses 1 life."), "G");
            Assert.That((game.Player(0).Life, bear.DamageMarked, game.Named(0, "Unicorn").Count), Is.EqualTo((39, 0, 1)));
            game.Attack((game.Put(1, Bear), At(0)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void DreamTrawlerDrawsBeforeDamage()
        {
            var game = new TestGame().Main();
            var trawler = game.Put(0, Real("Dream Trawler"));
            game.Attack((trawler, At(1)));
            AnswerAll(game);
            Assert.That((trawler.Power, trawler.IsTapped), Is.EqualTo((4, true)));
            game.Use(0, trawler, "hexproof");
            AnswerAll(game);
            Assert.That(trawler.HasKeyword(Keyword.Hexproof), Is.True);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((44, 36)));
        }

        [Test]
        public void ElvenPassageAndAnElf()
        {
            foreach (var hasElf in new[] { true, false })
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                if (hasElf) game.Put(0, Creature(1, 1, subtype: "Elf"));
                game.Use(0, game.Put(0, Real("Elven Passage")), "Search");
                AnswerAll(game);
                Assert.That((game.Named(0, "Forest").Single().IsTapped, game.Player(0).Life), Is.EqualTo((!hasElf, 39)));
            }
        }

        [Test]
        public void ThievesToolsLookOnlyWhenBlockersAreDeclared()
        {
            var game = new TestGame().Main();
            var (bear, tools, blocker) = (game.Put(0, Creature(3, 3)), game.Put(0, Real("Thieves' Tools")), game.Put(1, Bear));
            Effects(game).Attach(tools.InstanceId, bear.InstanceId);
            AnswerAll(game);
            game.Attack((bear, At(1)));
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn."), "G", On(bear));
            while (game.State.Step != TurnStep.DeclareBlockers) game.Pass();
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<DeclareBlockers>().Any(a => a.Blocks.Count > 0), Is.True);
        }

        [Test]
        public void MedomaiRestsInExtraTurns()
        {
            var game = new TestGame().Main();
            var medomai = game.Put(0, Real("Medomai the Ageless"));
            game.Attack((medomai, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndStep);
            game.Main(0);
            Assert.That((game.State.ActivePlayerId, medomai.IsTapped), Is.EqualTo((0, false)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>().Any(a => a.Attacks.Count > 0), Is.False);
            game.Main(1).Main(2).Main(3).Main(0);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>().Any(a => a.Attacks.Count > 0), Is.True);
        }

        [Test]
        public void RamsesWinsAfterAnAssassinAttacked()
        {
            foreach (var isAssassin in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Ramses, Assassin Lord"));
                var attacker = game.Put(0, Creature(1, 1, subtype: isAssassin ? "Assassin" : "Bear"));
                game.Attack((attacker, At(1)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Effects(game).MoveCards(new[] { attacker.InstanceId }, ZoneType.Exile);
                game.Resolve(0, Sorcery("Target player loses 60 life."), "G", At(1));
                for (var i = 0; i < 8 && !game.State.IsGameOver && game.State.Stack.Count > 0; i++) game.Pass();
                Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo(isAssassin ? (true, (int?)0) : (false, (int?)null)));
            }
        }

        [Test]
        public void IronApprenticePassesOnAllCounters()
        {
            var game = new TestGame().Main();
            var (apprentice, bear) = (game.Resolve(0, Real("Iron Apprentice"), "C"), game.Put(0, Creature(5, 5)));
            Effects(game).AddCounters(apprentice.InstanceId, "shield", 1);
            Effects(game).AddCounters(apprentice.InstanceId, "+1/+1", 2);
            game.Put(0, Enchantment("If one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters are put on it instead."));
            game.Resolve(0, Sorcery("Put three -1/-1 counters on target creature."), "G", On(apprentice));
            AnswerAll(game);
            Assert.That((apprentice.Zone, bear.GetCounters("shield"), bear.GetCounters("+1/+1") - bear.GetCounters("-1/-1")), Is.EqualTo((ZoneType.Graveyard, 1, 1)));
        }

        [Test]
        public void MeriadocCountsPlayersAndNoPlaneswalkers()
        {
            var game = new TestGame().Main();
            var merry = game.Put(0, Real("Meriadoc Brandybuck"));
            var others = Enumerable.Range(0, 3).Select(_ => game.Put(0, Creature(1, 1, subtype: "Halfling"))).ToList();
            var walker = game.Put(3, Planeswalker(5, "+1: You gain 1 life."));
            game.Attack((merry, At(1)), (others[0], At(1)), (others[1], At(2)), (others[2], On(walker)));
            AnswerAll(game);
            Assert.That(game.Named(0, "Food").Count, Is.EqualTo(2));
        }

        [Test]
        public void AbueloLosesTokensAndKeepsCards()
        {
            var game = new TestGame().Main();
            var abuelo = game.Put(0, Real("Abuelo, Ancestral Echo"));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            var (token, stone) = (game.Named(0, "Elf").Single(), game.Put(0, Artifact("Stone")));
            foreach (var card in new[] { token, stone })
            {
                game.GiveMana(0, "WUC");
                game.Use(0, abuelo, "Exile", On(card));
                game.PassAround();
            }
            Assert.That(stone.Zone, Is.EqualTo(ZoneType.Exile));
            Effects(game).MoveCards(new[] { abuelo.InstanceId }, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((stone.Zone, game.Named(0, "Elf").Count), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void StompHitsThroughPrevention()
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Two("Bonecrusher Giant"), ZoneType.Hand);
            var foe = game.Put(1, Creature(3, 3, "Prevent all damage that would be dealt to this creature."));
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, giant.InstanceId, faceIndex: 1, targets: new[] { On(foe) }));
            AnswerAll(game);
            Assert.That((foe.DamageMarked, giant.Zone), Is.EqualTo((2, ZoneType.Exile)));
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, giant.InstanceId));
            AnswerAll(game);
            game.Resolve(0, Instant("Tap up to two target creatures."), "G", On(giant));
            AnswerAll(game);
            Assert.That((giant.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 38)));
        }

        [Test]
        public void PredatorOozeRemembersWhomItHurt()
        {
            var game = new TestGame().Main();
            var ooze = game.Put(0, Real("Predator Ooze"));
            var foe = game.Put(1, Creature(5, 5));
            game.Resolve(0, Sorcery("Target creature you control deals damage equal to its power to target creature you don't control."), "G", On(ooze), On(foe));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(foe));
            AnswerAll(game);
            Assert.That(Counters(ooze), Is.EqualTo(1));
        }

        [Test]
        public void ProtegeCopiesAnyPermanentOfThisTurn()
        {
            var game = new TestGame().Main();
            var old = game.Put(1, Creature(9, 9));
            game.Main(1).Main(2).Main(3).Main(0);
            game.Resolve(0, MockDecks.Card("Walker", "{G}", "Legendary Planeswalker — Test", "+1: You gain 1 life.", loyalty: 4), "G");
            var protege = game.Put(0, Real("Sakashima's Protege"), ZoneType.Graveyard);
            game.Cast(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(protege));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("9/9")), Is.False);
            game.Choose(0);
            Assert.That((protege.Name, protege.GetCounters(CounterType.Loyalty)), Is.EqualTo(("Walker", 4)));
        }

        [Test]
        public void QuinaAddsAPlainFrog()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Quina, Qu Gourmet"));
            game.Resolve(0, Sorcery("Create two tapped 2/2 red Goblin creature tokens with haste."), "G");
            var frog = game.Named(0, "Frog").Single();
            Assert.That((game.Named(0, "Goblin").Count, frog.IsTapped, frog.HasKeyword(Keyword.Haste)), Is.EqualTo((2, true, false)));
        }

        [Test]
        public void SusurianVoidbornDiesWithOthers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Susurian Voidborn"));
            game.Put(0, Bear);
            game.Put(0, Artifact("Stone"));
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.ResolveStack(); }
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void TellingTimeWithTwoCards()
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Skip(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Telling Time"), "UC");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Library.Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void BiowasteBlobIsGoneBeforeItsToken()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Boss", "{1}", "Legendary Creature — Human", "", 2, 2), isCommander: true);
            var blob = game.Put(0, Real("Biowaste Blob"));
            Effects(game).AddCounters(blob.InstanceId, "+1/+1", 5);
            game.Main(1).Main(2).Main(3);
            while (game.State.ActivePlayerId == 3) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            while (game.State.Stack.Count == 0) game.Pass();
            game.Resolve(0, Instant("Destroy target creature."), "G", On(blob));
            AnswerAll(game);
            Assert.That(game.Named(0, "Biowaste Blob").Where(c => c.IsToken).Select(Stats), Is.EqualTo(new[] { (1, 1) }));
        }

        [Test]
        public void ByrkeDoublesWithOneMore()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Byrke, Long Ear of the Law"));
            game.Put(0, Enchantment("If one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters are put on it instead."));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 2);
            Assert.That(Counters(bear), Is.EqualTo(3));
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That(Counters(bear), Is.EqualTo(7));
        }

        [Test]
        public void BladecrafterUsesItsLastPower()
        {
            var game = new TestGame().Main();
            var faerie = game.Put(0, Real("Faerie Bladecrafter"));
            Effects(game).AddCounters(faerie.InstanceId, "+1/+1", 2);
            game.Resolve(0, Instant("Target creature gets +3/+0 until end of turn."), "G", On(faerie));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(faerie));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(3).Life), Is.EqualTo((47, 33)));
        }

        [Test]
        public void DuskmantleGuildmageTwice()
        {
            var game = new TestGame().Main();
            var guildmage = game.Put(0, Real("Duskmantle Guildmage"));
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "UBC");
                game.Use(0, guildmage, "Whenever");
                game.PassAround();
            }
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.GiveMana(0, "UBCC");
            game.Use(0, guildmage, "mills", At(1));
            game.PassAround();
            Assert.That((game.State.PendingChoice != null || game.State.Stack.Count == 4), Is.True);
            AnswerAll(game);
            game.Resolve(0, Sorcery("Target opponent creates a 1/1 green Elf creature token."), "G", At(2));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((36, 40)));
        }

        [Test]
        public void JaceTurnsWithTheFifthCard()
        {
            foreach (var count in new[] { 3, 4 })
            {
                var game = new TestGame().Main();
                var start = game.Player(0).Graveyard.Count;
                for (var i = start; i < count; i++) game.Put(0, Forest, ZoneType.Graveyard);
                var jace = game.Put(0, Two("Jace, Vryn's Prodigy"));
                game.Use(0, jace, "Draw");
                AnswerAll(game);
                Assert.That((jace.Name.StartsWith("Jace, Telepath"), jace.GetCounters(CounterType.Loyalty)), Is.EqualTo(count == 4 ? (true, 5) : (false, 0)));
                if (count == 4) Assert.That(CanUse(game, jace), Is.True);
            }
        }

        [Test]
        public void DocentTransformsAndMissesTheSpell()
        {
            var game = new TestGame().Main();
            var docent = game.Put(0, Two("Docent of Perfection"));
            for (var i = 0; i < 3; i++)
            {
                Assert.That(docent.Name, Is.EqualTo("Docent of Perfection"));
                game.Cast(0, Instant("You gain 1 life."), "G");
                game.PassAround();
            }
            AnswerAll(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((docent.Name, tokens.Count, Stats(tokens[0]), tokens[0].HasKeyword(Keyword.Flying)), Is.EqualTo(("Final Iteration", 3, (3, 2), true)));
        }

        [Test]
        public void VeteranExplorerAsksInTurnOrder()
        {
            var game = new TestGame().Main(1);
            var explorer = game.Put(0, Real("Veteran Explorer"));
            game.Resolve(1, Sorcery("Destroy target creature."), "G", On(explorer));
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                if (asked.DefaultIfEmpty(-1).Last() != game.State.PendingChoice.PlayerId) asked.Add(game.State.PendingChoice.PlayerId);
                game.Choose(0);
            }
            Assert.That(asked.Take(4), Is.EqualTo(new[] { 1, 2, 3, 0 }));
            Assert.That(Enumerable.Range(0, 4).All(p => game.Named(p, "Forest").Count == 2), Is.True);
        }

        [Test]
        public void WhisperwoodHelpsWhoIsThere()
        {
            var game = new TestGame().Main();
            var elemental = game.Put(0, Real("Whisperwood Elemental"));
            var early = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.Use(0, elemental, "gain");
            game.PassAround();
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((early.Zone, game.Player(0).Battlefield.Count(c => c.IsFaceDown)), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void IncrementComparesTwice()
        {
            var game = new TestGame().Main();
            var lecturer = game.Put(0, Real("Topiary Lecturer"));
            game.Resolve(0, MockDecks.Card("One", "{1}", "Instant", "You gain 1 life."), "C");
            AnswerAll(game);
            Assert.That(Counters(lecturer), Is.Zero);
            game.Cast(0, MockDecks.Card("Two", "{2}", "Instant", "You gain 1 life."), "CC");
            game.Resolve(0, MockDecks.Card("Pump", "{0}", "Instant", "Put a +1/+1 counter on target creature."), "", On(lecturer));
            AnswerAll(game);
            Assert.That(Counters(lecturer), Is.EqualTo(1));
            game.Resolve(0, MockDecks.Card("Three", "{3}", "Instant", "You gain 1 life."), "CCC");
            AnswerAll(game);
            Assert.That(Counters(lecturer), Is.EqualTo(2));
        }

        [Test]
        public void BodyDoubleEntersLikeTheCard()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Hydra", "{G}", "Creature — Hydra", "This creature enters with three +1/+1 counters on it.\nWhen this creature enters, you gain 4 life.", 1, 1), ZoneType.Graveyard);
            var body = game.Cast(0, Real("Body Double"), "UCCCC");
            AnswerAll(game);
            Assert.That((body.Name, Stats(body), game.Player(0).Life), Is.EqualTo(("Hydra", (4, 4), 44)));
        }

        [Test]
        public void SkybonderTaxesOncePerCreature()
        {
            var game = new TestGame().Main();
            var skybonder = game.Put(1, Real("Jubilant Skybonder"));
            var (bird, bear) = (game.Put(1, Creature(1, 1, "Flying")), game.Put(1, Bear));
            var spell = game.Put(0, MockDecks.Card("Tap", "{G}", "Instant", "Tap up to two target creatures."), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(skybonder), On(bird) }));
            Assert.That((spell.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 3)), "that would cost four more");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear), On(bird) }));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
            var twice = game.Put(0, MockDecks.Card("Twice", "{G}", "Instant", "Tap target creature. Target creature gets -1/-0 until end of turn."), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, twice.InstanceId, targets: new[] { On(bird), On(bird) }));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void ShadowPuppeteersOverwriteOnlyTheBase()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Shadow Puppeteers"));
            var bird = game.Put(0, Creature(1, 1, "Flying, vigilance"));
            Effects(game).AddCounters(bird.InstanceId, "+1/+1", 1);
            game.Attack((bird, At(1)));
            game.Resolve(0, Instant("Target creature loses flying until end of turn."), "G", On(bird));
            AnswerAll(game);
            Assert.That((Stats(bird), bird.Effective.HasType("Dragon"), bird.Effective.HasType("Beast"), bird.HasKeyword(Keyword.Vigilance), bird.Effective.Colors.Contains(ManaType.R), bird.Effective.Colors.Contains(ManaType.G)),
                Is.EqualTo(((5, 5), true, true, true, true, true)));
        }

        [Test]
        public void AjaniCountsCadet()
        {
            var game = new TestGame().Main();
            var ajani = game.Put(0, Real("Ajani Unrelenting"));
            EmptyHand(game, 0);
            game.Use(0, ajani, "Discard your hand");
            AnswerAll(game);
            Assert.That((game.Named(0, "Cadet").Count, game.Player(0).Hand.Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void CallidusAssassinDestroysItsModel()
        {
            foreach (var copies in new[] { true, false })
            {
                var game = new TestGame().Main();
                var foe = game.Put(1, Named("Model", 4, 4));
                var assassin = game.Cast(0, Real("Callidus Assassin"), "UBCCCC");
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(copies ? 0 : game.Options.Count - 1);
                if (game.State.PendingChoice != null && copies) game.Choose(0);
                AnswerAll(game);
                Assert.That((assassin.Name, assassin.IsTapped, foe.Zone), Is.EqualTo(copies ? ("Model", true, ZoneType.Graveyard) : ("Callidus Assassin", false, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void DuskUrchinsBlockAndDie()
        {
            var game = new TestGame().Main(1);
            var urchins = game.Put(0, Real("Dusk Urchins"));
            Effects(game).AddCounters(urchins.InstanceId, "-1/-1", 2);
            var hand = game.Player(0).Hand.Count;
            game.Fight(game.Put(1, Bear), At(0), urchins);
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((urchins.Zone, game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 3, 40)));
        }

        [Test]
        public void ScorchedRuinsNeedTwoLands()
        {
            foreach (var count in new[] { 1, 2 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < count; i++) game.Put(0, Forest);
                game.Put(0, Enchantment("Whenever a land you control enters, you gain 1 life."));
                var ruins = game.Put(0, Real("Scorched Ruins"), ZoneType.Hand);
                game.Submit(new PlayLand(0, ruins.InstanceId));
                AnswerAll(game);
                Assert.That((ruins.Zone, game.Named(0, "Forest").Count, game.Player(0).Life), Is.EqualTo(count == 2 ? (ZoneType.Battlefield, 0, 41) : (ZoneType.Graveyard, 0, 40)));
            }
        }

        [Test]
        public void TwoQuickensForOneSorcery()
        {
            var game = new TestGame().Main(1);
            HandOver(game, 0);
            for (var i = 0; i < 2; i++) { game.Resolve(0, Real("Quicken"), "U"); HandOver(game, 0); }
            game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            game.Put(0, Sorcery("You gain 2 life."), ZoneType.Hand);
            game.GiveMana(0, "GG");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().ToList();
            Assert.That(cast.Count, Is.EqualTo(2));
            game.Submit(cast[0]);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(), Is.False);
        }

        [Test]
        public void NineLivesAndUnpreventableDamage()
        {
            var game = new TestGame().Main();
            var lives = game.Put(0, Real("Nine Lives"));
            game.Resolve(0, Sorcery("~ deals 5 damage to each player."), "G");
            Assert.That((game.Player(0).Life, lives.GetCounters("incarnation")), Is.EqualTo((40, 1)));
            game.Resolve(0, Sorcery("Damage can't be prevented this turn. ~ deals 5 damage to each player."), "G");
            Assert.That((game.Player(0).Life, lives.GetCounters("incarnation")), Is.EqualTo((35, 2)));
            Effects(game).AddCounters(lives.InstanceId, "incarnation", 7);
            for (var i = 0; i < 10 && !game.Player(0).HasLost; i++) game.Pass();
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void WindgraceWithAnEmptyHand()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Use(0, game.Put(0, Real("Lord Windgrace")), "Discard a card");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void CrystalShardHasTwoPrices()
        {
            var game = new TestGame().Main();
            var (shard, foe) = (game.Put(0, Real("Crystal Shard")), game.Put(1, Bear));
            Assert.That(CanUse(game, shard), Is.False);
            game.GiveMana(0, "U");
            var use = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == shard.InstanceId);
            game.Submit(new ActivateAbility(0, shard.InstanceId, use.AbilityIndex, targets: new[] { On(foe) }));
            AnswerAll(game);
            Assert.That((foe.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 0)));
        }

        [Test]
        public void MerchantOfTruthDiesWithOthers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Merchant of Truth"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Investigate twice."), "G");
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
            game.Resolve(0, Instant("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Named(0, "Clue").Count, Is.EqualTo(4));
        }

        [Test]
        public void HancockComesBackStronger()
        {
            var game = new TestGame().Main();
            var hancock = game.Put(0, Real("Hancock, Ghoulish Mayor"));
            var both = game.Put(0, MockDecks.Card("Both", "{B}", "Creature — Zombie Mutant", "", 1, 1));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(hancock));
            AnswerAll(game);
            Assert.That((hancock.Zone, Stats(hancock), Stats(both)), Is.EqualTo((ZoneType.Battlefield, (3, 2), (2, 2))));
        }

        [Test]
        public void EternalScourgeAndSpellsAimedAtIt()
        {
            var game = new TestGame().Main();
            var scourge = game.Put(0, Real("Eternal Scourge"), ZoneType.Exile);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, scourge.InstanceId));
            HandOver(game, 1);
            game.Resolve(1, Instant("Counter target spell unless its controller pays {0}."), "G", On(scourge));
            AnswerAll(game);
            Assert.That(scourge.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, Instant("Tap target creature."), "G", On(scourge));
            Assert.That(scourge.Zone, Is.EqualTo(ZoneType.Battlefield));
            HandOver(game, 1);
            game.Cast(1, Instant("Tap target creature."), "G", On(scourge));
            AnswerAll(game);
            Assert.That(scourge.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void SunkenCitadelPaysForLands()
        {
            var game = new TestGame().Main();
            var citadel = game.Put(0, Real("Sunken Citadel"), ZoneType.Hand);
            game.Submit(new PlayLand(0, citadel.InstanceId));
            game.Choose(game.Options.FindIndex(o => o.Contains("reen")));
            Effects(game).SetTapped(citadel.InstanceId, false);
            var village = game.Put(0, Real("Treetop Village"));
            var wand = game.Put(0, MockDecks.Card("Wand", "{1}", "Artifact", "{G}: You gain 1 life."));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(a => a.CardId == citadel.InstanceId));
            Assert.That((game.Player(0).ManaPool.Total, CanUse(game, wand), CanUse(game, village)), Is.EqualTo((2, false, true)));
        }

        [Test]
        public void BeaconOfTomorrowsCountered()
        {
            var game = new TestGame().Main();
            var beacon = game.Cast(0, Real("Beacon of Tomorrows"), "UUCCCCCC", At(0));
            game.Resolve(0, Instant("Counter target spell."), "G", On(beacon));
            Assert.That(beacon.Zone, Is.EqualTo(ZoneType.Graveyard));
            beacon = game.Resolve(0, Real("Beacon of Tomorrows"), "UUCCCCCC", At(0));
            Assert.That(beacon.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void RumbleweedIsStillElevenMana()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 6; i++) game.Put(0, Forest, ZoneType.Graveyard);
            var lands = game.Player(0).Graveyard.Count(c => c.Face.HasType("Land"));
            var weed = game.Put(0, Real("Rumbleweed"), ZoneType.Hand);
            game.GiveMana(0, "G" + new string('C', 10 - lands));
            game.Submit(new CastSpell(0, weed.InstanceId));
            Assert.That(weed.ManaValue, Is.EqualTo(11));
            var bear = game.Put(0, Bear);
            AnswerAll(game);
            Assert.That((Stats(bear), Stats(weed)), Is.EqualTo(((5, 5), (8, 8))));
        }

        [Test]
        public void ShieldCounterWithoutAbilities()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Singer of Swift Rivers"), "GUC");
            AnswerAll(game);
            game.Resolve(0, Instant("Target creature loses all abilities until end of turn."), "G", On(bear));
            game.Resolve(0, Sorcery("Destroy target creature. It can't be regenerated."), "G", On(bear));
            Assert.That((bear.Zone, bear.GetCounters("shield")), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        private static void Give(TestGame game, CardInstance card, int player) => game.Resolve(0, Instant("Target player gains control of target permanent."), "G", At(player), On(card));

        [Test]
        public void TrickstersElkKeepsLegendsAndPumps()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, MockDecks.Card("Hero", "{R}", "Legendary Artifact Creature — Goblin", "Haste", 6, 6));
            Effects(game).AddCounters(foe.InstanceId, "+1/+1", 1);
            var elk = game.Put(0, Real("Trickster's Elk"), ZoneType.Hand);
            game.GiveMana(0, "GC");
            var bestow = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == elk.InstanceId);
            game.Submit(new CastSpell(0, elk.InstanceId, targets: new[] { On(foe) }, option: bestow.Option, faceIndex: bestow.FaceIndex));
            AnswerAll(game);
            Assert.That((Stats(foe), foe.HasKeyword(Keyword.Haste), foe.Effective.HasType("Artifact"), foe.Effective.HasType("Goblin"), foe.Effective.HasType("Elk"), foe.Effective.HasType("Legendary"), foe.Effective.Colors.Single()),
                Is.EqualTo(((4, 4), false, false, false, true, true, ManaType.G)));
        }

        [Test]
        public void GimliDiesWithTheOthers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Gimli, Counter of Kills"));
            game.Put(1, Bear);
            game.Put(1, Bear);
            game.Put(2, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((38, 39)));
        }

        [Test]
        public void FaithsRewardIgnoresDiscards()
        {
            var game = new TestGame().Main();
            var (stolen, mine, old) = (game.Put(0, Bear), game.Put(0, Artifact("Stone")), game.Put(0, Artifact("Old"), ZoneType.Graveyard));
            Give(game, stolen, 1);
            var discarded = game.Put(0, Named("Discarded", 1, 1), ZoneType.Hand);
            Effects(game).MoveCards(new[] { discarded.InstanceId }, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Destroy all permanents."), "G");
            game.Resolve(0, Real("Faith's Reward"), "WCCC");
            Assert.That((stolen.Zone, stolen.ControllerId, mine.Zone, old.Zone, discarded.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void BorosReckonerAddsUpTwoBlockers()
        {
            var game = new TestGame().Main();
            var reckoner = game.Put(0, Real("Boros Reckoner"));
            game.Fight(reckoner, At(1), game.Put(1, Creature(2, 4)), game.Put(1, Creature(3, 4)));
            while (game.State.Stack.Count == 0) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That((reckoner.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void SunsteelAndLethalDamage()
        {
            var game = new TestGame().Main();
            var (bear, steel) = (game.Put(0, Creature(1, 1, "Lifelink")), game.Put(0, Real("Blazing Sunsteel")));
            Effects(game).Attach(steel.InstanceId, bear.InstanceId);
            Assert.That(bear.Power, Is.EqualTo(4));
            game.Cast(0, Sorcery("~ deals 3 damage to target creature."), "G", On(bear));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(2).Name)));
            AnswerAll(game);
            Assert.That((bear.Zone, game.Player(2).Life, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 37, 43)));
        }

        [Test]
        public void SliverGravemotherAllowsTwins()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sliver Gravemother"));
            game.Put(0, Real("Sliver Gravemother"));
            game.PassAround();
            HandOver(game, 0);
            Assert.That(game.Named(0, "Sliver Gravemother").Count, Is.EqualTo(2));
        }

        [Test]
        public void EncoreForSliversOfTheirManaValue()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sliver Gravemother"));
            var sliver = game.Put(0, MockDecks.Card("Small Sliver", "{1}{G}", "Creature — Sliver", "", 2, 2), ZoneType.Graveyard);
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, sliver), Is.False);
            game.GiveMana(0, "C");
            game.Use(0, sliver, "ncore");
            AnswerAll(game);
            Assert.That((game.Named(0, "Small Sliver").Count, sliver.Zone), Is.EqualTo((3, ZoneType.Exile)));
        }

        [Test]
        public void ArmixCountsTheDiscardedArtifact()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var armix = game.Put(0, Real("Armix, Filigree Thrasher"));
            game.Put(0, Artifact("Stone"), ZoneType.Hand);
            var foe = game.Put(1, Creature(5, 5));
            game.Attack((armix, At(1)));
            AnswerAll(game);
            Assert.That(Stats(foe), Is.EqualTo((3, 3)));
        }

        [Test]
        public void OloroInBothPlaces()
        {
            foreach (var zone in new[] { ZoneType.Command, ZoneType.Battlefield, ZoneType.Graveyard })
            {
                var game = new TestGame().Main(3);
                game.Put(0, Real("Oloro, Ageless Ascetic"), zone, isCommander: zone == ZoneType.Command);
                game.Main(0);
                AnswerAll(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(zone == ZoneType.Graveyard ? 40 : 42));
            }
        }

        [Test]
        public void GrindstoneNeedsASharedColor()
        {
            var game = new TestGame().Main();
            foreach (var color in new[] { "{B}", "{1}", "{G}", "{G}{U}", "{U}", "{U}{R}" }) game.PutOnTop(1, MockDecks.Card("Card " + color, color, "Sorcery", "You gain 1 life."));
            var library = game.Player(1).Library.Count;
            var stone = game.Put(0, Real("Grindstone"));
            game.GiveMana(0, "CCC");
            game.Use(0, stone, "mills", At(1));
            AnswerAll(game);
            Assert.That(library - game.Player(1).Library.Count, Is.EqualTo(6));
        }

        [Test]
        public void MechanistsClueIsReadyToAttack()
        {
            var game = new TestGame().Main();
            var mechanist = game.Put(0, Real("The Mechanist, Aerial Artisan"));
            game.Resolve(0, Sorcery("Investigate."), "G");
            AnswerAll(game);
            game.Main(1).Main(2).Main(3).Main(0);
            var clue = game.Named(0, "Clue").First();
            Effects(game).AddCounters(clue.InstanceId, "+1/+1", 1);
            game.Use(0, mechanist, "becomes", On(clue));
            game.PassAround();
            Assert.That((Stats(clue), clue.HasKeyword(Keyword.Flying), clue.Effective.HasType("Clue")), Is.EqualTo(((4, 2), true, true)));
            game.Attack((clue, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void MasterOfLakeTownCountsItself()
        {
            var game = new TestGame().Main();
            var master = game.Put(0, Real("The Master of Lake-town"));
            var mine = game.Player(0).Graveyard.Count;
            for (var i = mine; i < 5; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Target player loses 8 life."), "G", At(1));
            AnswerAll(game);
            Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo(8));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(master));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void MutinousMassacreOfOddCreatures()
        {
            var game = new TestGame().Main();
            var (odd, even, mine) = (game.Put(1, Bear), game.Put(1, MockDecks.Card("Two", "{2}", "Creature — Elf", "", 2, 2)), game.Put(0, MockDecks.Card("Four", "{4}", "Creature — Elf", "", 2, 2)));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            foreach (var card in new[] { odd, even, mine }) Effects(game).SetTapped(card.InstanceId, true);
            game.Cast(0, Real("Mutinous Massacre"), "BBRRCCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(game.Options.FindIndex(o => o.ToLowerInvariant().Contains("odd")));
            AnswerAll(game);
            var isBearOdd = odd.ManaValue % 2 == 1;
            Assert.That((even.Zone, even.ControllerId, even.IsTapped, even.HasKeyword(Keyword.Haste), mine.IsTapped, game.Named(0, "Elf").Count, odd.Zone), Is.EqualTo((ZoneType.Battlefield, 0, false, true, false, 1, isBearOdd ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [Test]
        public void WillbreakerLeavesFirst()
        {
            foreach (var early in new[] { true, false })
            {
                var game = new TestGame().Main();
                var (breaker, foe) = (game.Put(0, Real("Willbreaker")), game.Put(1, Bear));
                game.Cast(0, Instant("Tap target creature."), "G", On(foe));
                if (early) Effects(game).MoveCards(new[] { breaker.InstanceId }, ZoneType.Graveyard);
                AnswerAll(game);
                Assert.That(foe.ControllerId, Is.EqualTo(early ? 1 : 0));
                if (early) continue;
                game.Main(1).Main(2);
                Assert.That(foe.ControllerId, Is.Zero);
                HandOver(game, 0);
                Give(game, breaker, 3);
                Assert.That(foe.ControllerId, Is.EqualTo(1));
            }
        }

        [Test]
        public void TyLeeHoldsOnlyWhileYours()
        {
            foreach (var leaves in new[] { true, false })
            {
                var game = new TestGame().Main();
                var foe = game.Put(1, Bear);
                game.Cast(0, Real("Ty Lee, Chi Blocker"), "UCC");
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
                AnswerAll(game);
                Assert.That(foe.IsTapped, Is.True);
                if (leaves) Effects(game).MoveCards(game.Named(0, "Ty Lee, Chi Blocker").Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
                game.Main(1);
                Assert.That(foe.IsTapped, Is.EqualTo(!leaves));
            }
        }

        [Test]
        public void NightpackAmbusherSeesTheWholeTurn()
        {
            foreach (var casts in new[] { true, false })
            {
                var game = new TestGame().Main();
                if (casts)
                {
                    var spell = game.Cast(0, Sorcery("You gain 1 life."), "G");
                    game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
                }
                game.Put(0, Real("Nightpack Ambusher"));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(game.Named(0, "Wolf").Count(w => Stats(w) == (3, 3)), Is.EqualTo(casts ? 0 : 1));
            }
        }

        [Test]
        public void EruthWithASmallLibrary()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Eruth, Tormented Prophet"));
            Effects(game).MoveCards(game.Player(0).Library.Skip(1).Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Draw two cards."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Exile.Count, game.Player(0).HasLost), Is.EqualTo((0, 1, false)));
            game.Submit(new PlayLand(0, game.Player(0).Exile.Single().InstanceId));
            Assert.That(game.Player(0).Exile, Is.Empty);
        }

        [Test]
        public void SeeTheTruthFromSomewhereElse()
        {
            foreach (var elsewhere in new[] { true, false })
            {
                var game = new TestGame().Main();
                var hand = game.Player(0).Hand.Count;
                if (elsewhere)
                {
                    game.Put(0, Enchantment("You may cast sorcery spells from your graveyard."));
                    var truth = game.Put(0, Real("See the Truth"), ZoneType.Graveyard);
                    game.GiveMana(0, "UC");
                    game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == truth.InstanceId));
                }
                else
                {
                    var truth = game.Cast(0, Real("See the Truth"), "UC");
                    game.Resolve(0, Instant("Copy target instant or sorcery spell."), "G", On(truth));
                }
                AnswerAll(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(elsewhere ? 3 : 2));
            }
        }

        [Test]
        public void VenserTakesBackWhatIsYours()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Give(game, bear, 1);
            var venser = game.Put(0, Real("Venser, the Sojourner"));
            game.Use(0, venser, "Exile target", On(bear));
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Effects(game).MoveCards(new[] { venser.InstanceId }, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void VensersSecondAbilityIsForEverybody()
        {
            var game = new TestGame().Main();
            var venser = game.Put(0, Real("Venser, the Sojourner"));
            game.Use(0, venser, "blocked");
            game.PassAround();
            var late = game.Put(0, Bear);
            game.Put(1, Bear);
            game.Attack((late, At(1)));
            while (game.State.Step == TurnStep.DeclareAttackers) game.Pass();
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<DeclareBlockers>().Any(a => a.Blocks.Count > 0), Is.False);
        }

        [Test]
        public void BatwingBrumeWithBothColors()
        {
            foreach (var mana in new[] { "WB", "WW", "BB" })
            {
                var game = new TestGame().Main();
                var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
                game.Attack((one, At(1)), (two, At(2)));
                game.Resolve(0, Real("Batwing Brume"), mana);
                game.AdvanceTo(TurnStep.EndOfCombat);
                Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((mana.Contains("B") ? 38 : 40, mana.Contains("W") ? 40 : 38)));
            }
        }

        [Test]
        public void DoubleDownMakesTokensOfOutlaws()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Double Down"));
            game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            game.Resolve(0, Creature(1, 1, "When this creature enters, you gain 1 life.", "Pirate"), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsCreature), game.Player(0).Battlefield.Count(c => c.IsToken), game.Player(0).Life), Is.EqualTo((2, 1, 42)));
        }

        [Test]
        public void KynaiosLetsTheOthersDraw()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1, 2, 3 }) EmptyHand(game, player);
            game.Put(0, Real("Kynaios and Tiro of Meletis"));
            game.Put(1, Forest, ZoneType.Hand);
            game.Put(2, Forest, ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep);
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(game.State.PendingChoice.PlayerId == 2 ? game.Options.Count - 1 : 0);
            }
            Assert.That((game.Named(0, "Forest").Count, game.Named(1, "Forest").Count, game.Player(1).Hand.Count, game.Player(2).Hand.Count, game.Player(3).Hand.Count), Is.EqualTo((1, 1, 0, 2, 1)));
        }

        [Test]
        public void WhirlwindDenialForEach()
        {
            var game = new TestGame().Main(1);
            var stone = game.Put(1, MockDecks.Card("Wand", "{1}", "Artifact", "{0}: You gain 10 life."));
            game.Use(1, stone, "gain");
            HandOver(game, 1);
            game.Cast(1, Instant("You gain 1 life."), "G");
            game.GiveMana(1, "CCCC");
            HandOver(game, 0);
            game.Cast(0, Real("Whirlwind Denial"), "UCC");
            game.PassAround();
            var asked = 0;
            while (game.State.PendingChoice != null) { asked++; game.Choose(asked == 1 ? 0 : game.Options.Count - 1); }
            AnswerAll(game);
            Assert.That((game.Player(1).Life == 41 || game.Player(1).Life == 50, game.Player(1).ManaPool.Total), Is.EqualTo((true, 0)));
        }

        [Test]
        public void BlightfangAndPlaneswalkers()
        {
            var game = new TestGame().Main();
            var fang = game.Put(0, Real("Hooded Blightfang"));
            var walker = game.Put(1, Planeswalker(9, "+1: You gain 1 life."));
            game.Attack((fang, On(walker)));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((walker.Zone, game.Player(0).Life, game.Player(3).Life), Is.EqualTo((ZoneType.Graveyard, 41, 39)));
        }

        [Test]
        public void MizzixCountsBeforeTheSpellResolves()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mizzix of the Izmagnus"));
            var first = game.Put(0, MockDecks.Card("First", "{1}{U}", "Instant", "You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "UC");
            game.Submit(new CastSpell(0, first.InstanceId));
            game.PassAround();
            Assert.That((game.Player(0).GetCounters("experience"), game.State.Stack.Count), Is.EqualTo((1, 1)));
            var second = game.Put(0, MockDecks.Card("Second", "{1}{U}", "Instant", "You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, second.InstanceId));
            game.PassAround();
            Assert.That(game.Player(0).GetCounters("experience"), Is.EqualTo(2));
        }

        [Test]
        public void HerigastGivesEmerge()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Herigast, Erupting Nullkite"));
            var big = game.Put(0, MockDecks.Card("Big", "{8}", "Creature — Giant", "", 8, 8));
            var spell = game.Put(0, MockDecks.Card("Target", "{4}{G}{G}", "Creature — Giant", "", 6, 6), ZoneType.Hand);
            game.GiveMana(0, "GG");
            var emerge = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == spell.InstanceId);
            game.Submit(emerge);
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Big"))));
            AnswerAll(game);
            Assert.That((spell.Zone, big.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void HotPursuitGoadsAsLongAsItStays()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var pursuit = game.Resolve(0, Real("Hot Pursuit"), "RC");
            AnswerAll(game);
            bool IsGoaded() => foe.Effective.Keywords.Any(k => k.StartsWith("Goaded"));
            Assert.That((foe.IsSuspected, IsGoaded(), foe.HasKeyword(Keyword.Menace)), Is.EqualTo((true, true, true)));
            game.Resolve(0, Instant("Target creature loses all abilities until end of turn."), "G", On(foe));
            Assert.That((foe.IsSuspected, foe.HasKeyword(Keyword.Menace)), Is.EqualTo((true, false)));
            Effects(game).MoveCards(new[] { pursuit.InstanceId }, ZoneType.Graveyard);
            game.PassAround();
            Assert.That((foe.IsSuspected, IsGoaded()), Is.EqualTo((true, false)));
        }

        [Test]
        public void CopyLandIsAlsoAnEnchantment()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Treetop Village"));
            var copy = game.Cast(0, Real("Copy Land"), "UCC");
            AnswerAll(game);
            Assert.That((copy.Name, copy.Effective.HasType("Land"), copy.Effective.HasType("Enchantment"), copy.IsTapped), Is.EqualTo(("Treetop Village", true, true, true)));
            var plain = new TestGame().Main();
            var alone = plain.Resolve(0, Real("Copy Land"), "UCC");
            Assert.That((alone.Zone, alone.Name), Is.EqualTo((ZoneType.Battlefield, "Copy Land")));
        }

        [Test]
        public void AsmodeusHidesTheCards()
        {
            var game = new TestGame().Main();
            var devil = game.Put(0, Real("Asmodeus the Archfiend"));
            Effects(game).MoveCards(game.Player(0).Library.Skip(5).Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "BBB");
            game.Use(0, devil, "Draw");
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Exile.Count, game.Player(0).Exile.All(c => !c.IsKnownTo(0)), game.Player(0).HasLost), Is.EqualTo((0, 5, true, false)));
            game.GiveMana(0, "B");
            game.Use(0, devil, "Return");
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((5, 35)));
        }

        [Test]
        public void ToriHelpsRedAndWhite()
        {
            var game = new TestGame().Main();
            var tori = game.Put(0, Real("Tori D'Avenant, Fury Rider"));
            var (both, red, green) = (game.Put(0, MockDecks.Card("Both", "{R}{W}", "Creature — Elf", "", 2, 2)), game.Put(0, MockDecks.Card("Red", "{R}", "Creature — Elf", "", 2, 2)), game.Put(0, Bear));
            game.Attack((tori, At(1)), (both, At(1)), (red, At(1)), (green, At(1)));
            AnswerAll(game);
            Assert.That(new[] { both, red, green }.Select(c => (Stats(c), c.HasKeyword(Keyword.Trample), c.IsTapped)), Is.EqualTo(new[] { ((3, 3), true, false), ((3, 3), true, true), ((3, 3), false, true) }));
            Assert.That(Stats(tori), Is.EqualTo((3, 3)));
        }

        [Test]
        public void BonebruteTurnedUpGivesNoDogs()
        {
            var game = new TestGame().Main();
            var brute = game.Put(0, Real("Hunted Bonebrute"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == brute.InstanceId);
            game.Submit(cast);
            AnswerAll(game);
            Assert.That((brute.IsFaceDown, Stats(brute)), Is.EqualTo((true, (2, 2))));
            game.GiveMana(0, "BC");
            game.Use(0, brute, "disguise cost");
            AnswerAll(game);
            Assert.That((Stats(brute), game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo(((6, 2), 0)));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(brute));
            AnswerAll(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
        }

        [Test]
        public void StasisCoffinProtectsFromEverything()
        {
            var game = new TestGame().Main();
            var coffin = game.Put(0, Real("The Stasis Coffin"));
            game.GiveMana(0, "CC");
            game.Use(0, coffin, "protection");
            game.PassAround();
            Assert.That(coffin.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Sorcery("~ deals 5 damage to each player."), "G");
            game.Resolve(0, Sorcery("Each player loses 1 life."), "G");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((39, 34)));
            game.Resolve(0, Sorcery("Damage can't be prevented this turn. ~ deals 5 damage to each player."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(34));
            game.Main(1);
            var spell = game.Put(1, Instant("Target player loses 3 life."), ZoneType.Hand);
            game.GiveMana(1, "G");
            game.AssertRejected(new CastSpell(1, spell.InstanceId, targets: new[] { At(0) }), "");
        }

        [Test]
        public void ShiftingGriftBetweenOthers()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Bear), game.Put(2, Creature(4, 4)));
            var sword = game.Put(1, Equipment("Equipped creature gets +1/+1.\nEquip {1}"));
            Effects(game).Attach(sword.InstanceId, one.InstanceId);
            var grift = game.Put(0, Real("Shifting Grift"), ZoneType.Hand);
            game.GiveMana(0, "UUCC");
            game.Submit(new CastSpell(0, grift.InstanceId, modes: new[] { 0 }, targets: new[] { On(one), On(two) }));
            AnswerAll(game);
            game.Main(1).Main(2);
            Assert.That((one.ControllerId, two.ControllerId, sword.ControllerId), Is.EqualTo((2, 1, 1)));
        }

        [Test]
        public void DireTacticsOnYourOwnHuman()
        {
            foreach (var hasOther in new[] { true, false })
            {
                var game = new TestGame().Main();
                var human = game.Put(0, Creature(2, 3, subtype: "Human"));
                if (hasOther) game.Put(0, Creature(1, 1, subtype: "Human"));
                game.Resolve(0, Real("Dire Tactics"), "WB", On(human));
                Assert.That((human.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, hasOther ? 40 : 37)));
            }
        }

        [Test]
        public void StonySilenceStopsMana()
        {
            var game = new TestGame().Main();
            var (rock, land) = (game.Put(0, MockDecks.Card("Rock", "{1}", "Artifact", "{T}: Add {G}.\n{T}: You gain 1 life.")), game.Put(0, Forest));
            game.Put(1, Real("Stony Silence"));
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0);
            Assert.That((actions.OfType<TapForMana>().Any(a => a.CardId == rock.InstanceId), CanUse(game, rock), actions.OfType<TapForMana>().Any(a => a.CardId == land.InstanceId)), Is.EqualTo((false, false, true)));
        }

        [Test]
        public void PersecutorKeepsOpponentsAlive()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Abyssal Persecutor"));
            game.Resolve(0, Sorcery("Target player loses 45 life."), "G", At(1));
            Assert.That((game.Player(1).Life, game.Player(1).HasLost), Is.EqualTo((-5, false)));
            game.Resolve(0, Sorcery("You win the game."), "G");
            Assert.That(game.State.IsGameOver, Is.False);
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(demon));
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void OliviaTakesVampires()
        {
            var game = new TestGame().Main();
            var (olivia, foe) = (game.Put(0, Real("Olivia Voldaren")), game.Put(1, Creature(3, 3)));
            game.GiveMana(0, "RC");
            game.Use(0, olivia, "deals 1", On(foe));
            game.PassAround();
            Assert.That((foe.Effective.HasType("Vampire"), foe.Effective.HasType("Beast"), Counters(olivia)), Is.EqualTo((true, true, 1)));
            game.GiveMana(0, "BBCCC");
            game.Use(0, olivia, "Gain control", On(foe));
            game.PassAround();
            Assert.That(foe.ControllerId, Is.Zero);
            game.Main(1);
            Assert.That((foe.ControllerId, foe.Effective.HasType("Vampire")), Is.EqualTo((0, true)));
            Effects(game).MoveCards(new[] { olivia.InstanceId }, ZoneType.Graveyard);
            game.PassAround();
            Assert.That(foe.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void GetOutReturnsWhatOthersControl()
        {
            var game = new TestGame().Main();
            var (stolen, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            Give(game, stolen, 1);
            var spell = game.Put(0, Real("Get Out"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: new[] { On(theirs) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: new[] { On(stolen) }));
            AnswerAll(game);
            Assert.That(stolen.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void RadhasManaEndsWithTheStep()
        {
            var game = new TestGame().Main();
            var radha = game.Put(0, Real("Radha, Heir to Keld"));
            game.Attack((radha, At(1)));
            AnswerAll(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            while (game.State.Step == TurnStep.DeclareAttackers) game.Pass();
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void DissipateAgainstAnUncounterableSpell()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, MockDecks.Card("Sure", "{G}", "Instant", "This spell can't be countered.\nYou gain 3 life."), "G");
            game.Resolve(0, Real("Dissipate"), "UUC", On(spell));
            AnswerAll(game);
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 43)));
            var other = game.Cast(0, Instant("You gain 3 life."), "G");
            game.Resolve(0, Real("Dissipate"), "UUC", On(other));
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void HurlingAnAnimatedLand()
        {
            var game = new TestGame().Main();
            var (land, foe) = (game.Put(1, Forest), game.Put(1, MockDecks.Card("Blue", "{U}{U}", "Creature — Fish", "", 2, 2)));
            game.Resolve(0, Sorcery("Target land becomes a 5/5 creature until end of turn. It's still a land."), "G", On(land));
            foreach (var target in new[] { land, foe }) game.Resolve(0, Real("Hurl Through Hell"), "BRCC", On(target));
            game.GiveMana(0, "CC");
            Assert.That((LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == land.InstanceId), LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == foe.InstanceId)), Is.EqualTo((false, true)));
            game.Main(1).Main(2).Main(3).Main(0);
            game.GiveMana(0, "CC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == foe.InstanceId), Is.True);
        }

        [Test]
        public void ObstructionistCountersADelayedTrigger()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            game.Resolve(1, Sorcery("Return target creature card from your graveyard to the battlefield. Sacrifice it at the beginning of the next end step."), "G", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            while (game.State.Stack.Count == 0) game.Pass();
            HandOver(game, 0);
            var bird = game.Put(0, Real("Nimble Obstructionist"), ZoneType.Hand);
            game.GiveMana(0, "UCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == bird.InstanceId));
            AnswerAll(game);
            game.Main(2).Main(3);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void FieryGambitNeedsItsTarget()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var gambit = game.Cast(0, Real("Fiery Gambit"), "RCC", On(foe));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(foe));
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, gambit.Zone, game.State.History.Any(e => e.Type.ToString().Contains("Coin"))), Is.EqualTo((true, ZoneType.Graveyard, false)));
        }

        [Test]
        public void ReckonersDragonAndItsOwnController()
        {
            var game = new TestGame().Main(1);
            var dragon = game.Put(0, Real("Scalelord Reckoner"));
            var (stone, land) = (game.Put(1, Artifact("Stone")), game.Put(1, Forest));
            game.Cast(1, Instant("Tap target creature."), "G", On(dragon));
            AnswerAll(game);
            Assert.That((stone.Zone, land.Zone, dragon.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void WhisperCanSacrificeItself()
        {
            var game = new TestGame().Main();
            var (whisper, bear, card) = (game.Put(0, Real("Whisper, Blood Liturgist")), game.Put(0, Bear), game.Put(0, Creature(5, 5), ZoneType.Graveyard));
            game.Use(0, whisper, "Return", On(card));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.PassAround();
            Assert.That((whisper.Zone, bear.Zone, card.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void HuatliLetsToughnessDealDamage()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Huatli, the Sun's Heart"));
            var wall = game.Put(0, Creature(1, 5));
            game.Resolve(0, Sorcery("Target creature you control deals damage equal to its power to target player."), "G", On(wall), At(2));
            game.Attack((wall, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((35, 39)));
        }

        [Test]
        public void TombAdventurerCopiesTheSecondSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tomb of Horrors Adventurer"));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            game.Resolve(0, Creature(1, 1, "", "Elf"), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.Effective.HasType("Elf") && c.IsCreature), game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((3, 1)));
        }
        [Test]
        public void HecteyesEachOpponentDiscards()
        {
            var game = new TestGame().Main();
            var hands = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count).ToList();
            game.Cast(0, Real("Hecteyes"), "BC");
            AnswerAll(game);
            Assert.That(Enumerable.Range(1, 3).Select(p => hands[p] - game.Player(p).Hand.Count), Is.EqualTo(new[] { 1, 1, 1 }));
        }

        [Test]
        public void GevCountsLostLifeNotTheTotal()
        {
            var game = new TestGame().Main();
            var gev = game.Put(0, Real("Gev, Scaled Scorch"));
            Effects(game).ChangeLife(1, 5);
            Effects(game).ChangeLife(1, -1);
            Effects(game).ChangeLife(2, -1);
            game.Cast(0, Named("Late", 1, 1), "G");
            AnswerAll(game);
            Assert.That(Counters(game.Named(0, "Late").Single()), Is.EqualTo(2));
            Assert.That(gev.HasKeyword("Ward 2 life"), Is.True);
        }

        [Test]
        public void GevEntersWithOthers()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(1, -1);
            game.Put(0, Real("Gev, Scaled Scorch"), ZoneType.Graveyard);
            game.Put(0, Named("Friend", 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That((game.Named(0, "Gev, Scaled Scorch").Count, Counters(game.Named(0, "Friend").Single())), Is.EqualTo((1, 0)));
        }

        [Test]
        public void DoctorOctopusHandSize()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Doctor Octopus, Master Planner"));
            EmptyHand(game, 0);
            game.Main(1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(8));
        }

        [Test]
        public void BeornMakesBears()
        {
            var game = new TestGame().Main();
            var beorn = game.Put(0, Real("Beorn the Fierce"));
            game.Put(0, Bear);
            var elf = game.Put(0, Creature(1, 1, "", "Elf"));
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            while (game.State.PendingChoice == null && game.State.Stack.Count == 0) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains(elf.Name)));
            AnswerAll(game);
            Assert.That((elf.HasKeyword(Keyword.Trample), elf.Effective.HasType("Bear"), elf.Effective.HasType("Elf"), Stats(elf), game.Player(0).Hand.Count - hand), Is.EqualTo((true, true, true, (3, 3), 2)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(beorn));
            game.Main(1);
            Assert.That((elf.Effective.HasType("Bear"), Stats(elf)), Is.EqualTo((true, (1, 1))));
        }

        [Test]
        public void ArcadeCabinetDoublesEveryKind()
        {
            var game = new TestGame().Main();
            var (cabinet, bear) = (game.Put(0, Real("Arcade Cabinet")), game.Put(0, Creature(4, 4)));
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 2);
            Effects(game).AddCounters(bear.InstanceId, "flying", 1);
            Effects(game).AddCounters(bear.InstanceId, "charge", 3);
            game.Resolve(0, Sorcery("Create a Treasure token."), "G");
            game.GiveMana(0, "CC");
            game.Use(0, cabinet, "Double", On(bear));
            AnswerAll(game);
            Assert.That((Counters(bear), bear.GetCounters("flying"), bear.GetCounters("charge")), Is.EqualTo((4, 2, 6)));
        }

        [Test]
        public void PerforatingArtistWithoutAnythingToGive()
        {
            var game = new TestGame().Main();
            var artist = game.Put(0, Real("Perforating Artist"));
            EmptyHand(game, 1);
            var (hand2, hand3) = (game.Player(2).Hand.Count, game.Player(3).Hand.Count);
            game.Attack((artist, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            Assert.That((40 - game.Player(2).Life) / 3 + hand2 - game.Player(2).Hand.Count, Is.EqualTo(1));
            Assert.That((40 - game.Player(3).Life) / 3 + hand3 - game.Player(3).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void EdgeOfAutumnWithFiveLands()
        {
            foreach (var lands in new[] { 4, 5 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < lands; i++) game.Put(0, Forest);
                game.PutOnTop(0, Forest);
                game.Resolve(0, Real("Edge of Autumn"), "GC");
                AnswerAll(game, 0);
                Assert.That(game.Named(0, "Forest").Count, Is.EqualTo(5));
            }
        }

        [Test]
        public void GreatOakGuardianTargetsThePlayer()
        {
            var game = new TestGame().Main();
            var (veiled, tapped) = (game.Put(1, Creature(1, 1, "Shroud")), game.Put(1, Creature(2, 2)));
            Effects(game).SetTapped(tapped.InstanceId, true);
            game.Cast(0, Real("Great Oak Guardian"), "GCCCCC");
            game.PassAround();
            game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(1).Name)));
            AnswerAll(game);
            Assert.That((Stats(veiled), Stats(tapped), tapped.IsTapped), Is.EqualTo(((3, 3), (4, 4), false)));
        }

        [Test]
        public void LoyalUnicornProtectsLateCreatures()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Loyal Unicorn"));
            var chief = game.Put(0, MockDecks.Card("Chief", "{R}", "Legendary Creature — Goblin", "", 2, 2), isCommander: true);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            AnswerAll(game);
            var late = game.Put(0, Creature(2, 2, "Haste"));
            Assert.That((chief.HasKeyword(Keyword.Vigilance), late.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, false)));
            game.Fight(late, At(1), game.Put(1, Creature(5, 5)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((late.Zone, late.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void ScrapyardRecombinerSacrificesItself()
        {
            var game = new TestGame().Main();
            var recombiner = game.Put(0, Real("Scrapyard Recombiner"));
            Effects(game).AddCounters(recombiner.InstanceId, "+1/+1", 2);
            game.PutOnTop(0, MockDecks.Card("Builder", "{2}", "Artifact Creature — Construct", "", 1, 1));
            game.Main(1).Main(2).Main(3).Main(0);
            game.Use(0, recombiner, "Search");
            AnswerAll(game);
            Assert.That((recombiner.Zone, game.Player(0).Hand.Count(c => c.Name == "Builder")), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void DisorientingChoiceCountsWhatStays()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Artifact("One")), game.Put(2, Artifact("Two")));
            for (var i = 0; i < 3; i++) game.PutOnTop(0, Forest);
            game.Cast(0, Real("Disorienting Choice"), "GCCC", On(one), On(two));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(game.Options.FindIndex(o => o.StartsWith("Yes") || o.Contains("xile")));
            Assert.That((game.State.PendingChoice.PlayerId, one.Zone), Is.EqualTo((2, ZoneType.Battlefield)));
            game.Choose(game.Options.FindIndex(o => o.StartsWith("Don't") || o.StartsWith("Keep")));
            AnswerAll(game);
            Assert.That((one.Zone, two.Zone, game.Named(0, "Forest").Count, game.Named(0, "Forest").All(f => f.IsTapped)), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, 1, true)));
        }

        [Test]
        public void GloriousProtectorIsGoneBeforehand()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Glorious Protector"), "WWCC");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).MoveCards(game.Named(0, "Glorious Protector").Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void EpicExperimentCastsOneAfterTheOther()
        {
            var game = new TestGame().Main();
            foreach (var (name, cost) in new[] { ("Large", "{4}"), ("Second", "{2}"), ("First", "{1}") }) game.PutOnTop(0, MockDecks.Card(name, cost, "Sorcery", "You gain 1 life."));
            var experiment = game.Put(0, Real("Epic Experiment"), ZoneType.Hand);
            game.GiveMana(0, "URCCC");
            game.Submit(new CastSpell(0, experiment.InstanceId, x: 3));
            while (game.State.PendingChoice == null) game.Pass();
            var guard = 0;
            while (game.State.PendingChoice != null && guard++ < 10) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Assert.That(game.Player(0).Graveyard.Any(c => c.Name == "Large"), Is.True);
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void MilitaryIntelligenceAgainstTwoPlayers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Military Intelligence"));
            var (a, b) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1)));
            var hand = game.Player(0).Hand.Count;
            game.Attack((a, At(1)), (b, At(2)));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void SmokeCountsAnimatedLands()
        {
            var game = new TestGame().Main(3);
            game.Put(1, Real("Smoke"));
            var (land, bear, plain) = (game.Put(0, Forest), game.Put(0, Bear), game.Put(0, Forest));
            foreach (var card in new[] { land, bear, plain }) Effects(game).SetTapped(card.InstanceId, true);
            game.Resolve(3, Sorcery("Target land becomes a 2/2 creature until your next turn. It's still a land."), "G", On(land));
            game.AdvanceTo(TurnStep.EndStep);
            for (var i = 0; i < 40 && game.State.ActivePlayerId != 0; i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            AnswerAll(game);
            Assert.That((plain.IsTapped, new[] { land, bear }.Count(c => c.IsTapped)), Is.EqualTo((false, 1)));
        }

        [Test]
        public void CelestialMantleOnAnOpponentsCreature()
        {
            var game = new TestGame().Main(1);
            var (bear, mantle) = (game.Put(1, Creature(2, 2, "Lifelink")), game.Put(0, Real("Celestial Mantle")));
            Effects(game).Attach(mantle.InstanceId, bear.InstanceId);
            game.Attack((bear, At(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).Life), Is.EqualTo((90, 35, 40)));
        }

        [Test]
        public void AkromaFaceDownCanBeCountered()
        {
            var game = new TestGame().Main();
            var akroma = game.Put(0, Real("Akroma, Angel of Fury"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == akroma.InstanceId));
            game.Resolve(0, Instant("Counter target spell."), "G", On(akroma));
            Assert.That(akroma.Zone, Is.EqualTo(ZoneType.Graveyard));
            var second = game.Cast(0, Real("Akroma, Angel of Fury"), "RRRCCCCC");
            game.Resolve(0, Instant("Counter target spell."), "G", On(second));
            AnswerAll(game);
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void GoblinGrenadeTakesAnyGoblin()
        {
            var game = new TestGame().Main();
            var kin = game.Put(0, MockDecks.Card("Shenanigans", "{2}{R}", "Kindred Enchantment — Goblin", ""));
            game.Cast(0, Real("Goblin Grenade"), "R", At(1));
            AnswerAll(game);
            Assert.That((kin.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 35)));
        }

        [Test]
        public void MireInMiseryTheyChoose()
        {
            var game = new TestGame().Main();
            var (bear, aura) = (game.Put(1, Bear), game.Put(1, Enchantment("You have no maximum hand size.")));
            var stone = game.Put(2, Artifact("Stone"));
            game.Cast(0, Real("Mire in Misery"), "BC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((1, 2)));
            game.Choose(game.Options.FindIndex(o => o.Contains(aura.Name)));
            AnswerAll(game);
            Assert.That((bear.Zone, aura.Zone, stone.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void ShabrazIsGoneButLifeIsGained()
        {
            var game = new TestGame().Main();
            var shabraz = game.Put(0, Real("Shabraz, the Skyshark"));
            game.Cast(0, Sorcery("Draw two cards."), "G");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Effects(game).MoveCards(new[] { shabraz.InstanceId }, ZoneType.Exile);
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void RayFilletEvolvesTwice()
        {
            var game = new TestGame().Main();
            var ray = game.Put(0, Real("Ray Fillet, Wave Warrior"));
            game.Resolve(0, Sorcery("Create two 1/1 green Elf creature tokens."), "G");
            AnswerAll(game);
            Assert.That(Counters(ray), Is.EqualTo(1));
            game.Main(1).Main(2).Main(3).Main(0);
            var hand = game.Player(0).Hand.Count;
            game.Attack((ray, At(1)), (game.Named(0, "Elf").First(), At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void AjaniResoluteAndHisPridemate()
        {
            var game = new TestGame().Main();
            var ajani = game.Put(0, Real("Ajani Resolute"));
            game.Resolve(0, Sorcery("You gain 3 life. You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(ajani.GetCounters(CounterType.Loyalty), Is.EqualTo(4));
            game.Use(0, ajani, "Create");
            AnswerAll(game);
            var mate = game.Named(0, "Ajani's Pridemate").Single();
            Assert.That(mate.ManaValue, Is.Zero);
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            AnswerAll(game);
            Assert.That(Stats(mate), Is.EqualTo((3, 3)));
        }

        [Test]
        public void BandanaCardStaysPlayable()
        {
            var game = new TestGame().Main();
            var (bear, bandana) = (game.Put(0, Creature(2, 2)), game.Put(0, Real("Dream-Thief's Bandana")));
            Effects(game).Attach(bandana.InstanceId, bear.InstanceId);
            var secret = game.PutOnTop(1, MockDecks.Card("Secret", "{B}{B}", "Sorcery", "You gain 7 life."));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((secret.Zone, secret.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            Effects(game).MoveCards(new[] { bear.InstanceId, bandana.InstanceId }, ZoneType.Graveyard);
            game.Main(1).Main(2).Main(3).Main(0);
            game.GiveMana(0, "GG");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == secret.InstanceId));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, secret.Zone), Is.EqualTo((47, ZoneType.Graveyard)));
        }

        [Test]
        public void MaelstromArchangelWithX()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var angel = game.Put(0, Real("Maelstrom Archangel"));
            game.Put(0, MockDecks.Card("Fountain", "{X}{G}", "Sorcery", "You gain X life. You gain 1 life."), ZoneType.Hand);
            game.Attack((angel, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            while (game.State.PendingChoice == null && game.State.Step != TurnStep.PostcombatMain) game.Pass();
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((41, 35, 0)));
        }

        [Test]
        public void AtarkasCommandAgainstLifelink()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(1, 5);
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Cast(0, Real("Atarka's Command"), "RG");
            for (var i = 0; i < 20 && land.Zone == ZoneType.Hand && game.State.PendingChoice != null; i++) game.Choose(0);
            AnswerAll(game);
            HandOver(game, 1);
            game.Resolve(1, Instant("You gain 4 life."), "G");
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((42, 37)));
        }

        [Test]
        public void BanishingKnackBelongsToItsController()
        {
            var game = new TestGame().Main();
            var (own, foes, fresh) = (game.Put(0, Creature(1, 1)), game.Put(1, Creature(1, 1)), game.Put(0, Forest));
            game.Resolve(0, Real("Banishing Knack"), "U", On(foes));
            Assert.That(CanUse(game, foes), Is.False);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == foes.InstanceId), Is.False);
            game.Resolve(0, Real("Banishing Knack"), "U", On(own));
            game.Use(0, own, "Return", On(foes));
            AnswerAll(game);
            Assert.That((foes.Zone, fresh.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void PitilessCarnageDrawsBeforeTriggers()
        {
            foreach (var number in new[] { 0, 2 })
            {
                var game = new TestGame().Main();
                game.Put(0, Creature(1, 1, "When this creature dies, you gain 1 life."));
                game.Put(0, Creature(1, 1, "When this creature dies, you gain 1 life."));
                game.Cast(0, Real("Pitiless Carnage"), "BCCC");
                var hand = game.Player(0).Hand.Count;
                while (game.State.PendingChoice == null) game.Pass();
                for (var i = 0; i < number; i++) game.Choose(0);
                if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
                Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((number, 40)));
                AnswerAll(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(40 + number));
            }
        }

        [Test]
        public void ShamanOfForgottenWaysEndsGames()
        {
            var game = new TestGame().Main();
            var shaman = game.Put(0, Real("Shaman of Forgotten Ways"));
            var shrunk = game.Put(0, Creature(1, 5));
            var big = game.Put(0, Creature(8, 8));
            game.Resolve(0, Instant("Target creature gets -4/-0 until end of turn."), "G", On(shrunk));
            game.Put(1, Bear);
            game.Put(1, Bear);
            game.GiveMana(0, "GGCCCCCCCCC");
            Assert.That(CanUse(game, shaman), Is.False);
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn."), "G", On(big));
            game.Use(0, shaman, "life total");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).HasLost, game.Player(3).HasLost), Is.EqualTo((3, 2, true, true)));
        }

        [Test]
        public void CathedralAcolyteAnyCounter()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Cathedral Acolyte"));
            var (stunned, plain) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1)));
            Effects(game).AddCounters(stunned.InstanceId, "stun", 1);
            Assert.That((stunned.HasKeyword("Ward {1}"), plain.HasKeyword("Ward {1}")), Is.EqualTo((true, false)));
        }

        [Test]
        public void LegionsToAshesTakesTokensOfThatPlayer()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 1, 1, 2 })
            {
                HandOver(game, player);
                game.Resolve(player, Instant("Create a 1/1 green Elf creature token."), "G");
            }
            HandOver(game, 0);
            // The tokens are called "Elf Token", so this card has another name (111.4). A copy of it has the same one.
            var elf = game.Put(1, MockDecks.Card("Elf", "{G}", "Creature — Elf", "", 1, 1));
            var second = game.Put(1, MockDecks.Card("Elf", "{G}", "Creature — Elf", "", 1, 1));
            var token = game.Player(1).Battlefield.First(c => c.IsToken);
            game.Resolve(0, Real("Legions to Ashes"), "WBC", On(token));
            Assert.That((elf.Zone, second.Zone, game.Named(1, "Elf").Count, game.Named(2, "Elf").Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 2, 1)));

            game.Resolve(0, Sorcery("Create a token that's a copy of target creature. Target opponent gains control of that token."), "G", On(elf), GameTarget.Player(1));
            game.Resolve(0, Real("Legions to Ashes"), "WBC", On(elf));
            Assert.That((elf.Zone, second.Zone, game.Named(1, "Elf").Count, game.Named(2, "Elf").Count), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, 1, 1)));
        }

        [Test]
        public void EmmaraIsAlreadyTapped()
        {
            var game = new TestGame().Main();
            var emmara = game.Put(0, Real("Emmara, Soul of the Accord"));
            game.Resolve(0, Instant("Tap target creature."), "G", On(emmara));
            AnswerAll(game);
            game.Resolve(0, Instant("Tap target creature."), "G", On(emmara));
            AnswerAll(game);
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(1));
        }

        [Test]
        public void WharfInfiltratorPaysOnce()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Wharf Infiltrator"));
            game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Resolve(0, Instant("Discard a card."), "G");
            AnswerAll(game);
            Assert.That(game.Named(0, "Eldrazi Horror").Count, Is.EqualTo(1));
        }

        [Test]
        public void ThingInTheIceReturnsFirst()
        {
            var game = new TestGame().Main();
            var thing = game.Put(0, Two("Thing in the Ice"));
            Effects(game).AddCounters(thing.InstanceId, "ice", 1);
            var foe = game.Put(1, Bear);
            game.Cast(0, Sorcery("Destroy all creatures."), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            game.PassAround();
            Assert.That((foe.Zone, game.State.Stack.Count, thing.Name, thing.Zone), Is.EqualTo((ZoneType.Hand, 1, "Awoken Horror", ZoneType.Battlefield)));
        }

        [Test]
        public void ThingInTheIceWithoutCounters()
        {
            var game = new TestGame().Main();
            var thing = game.Put(0, Two("Thing in the Ice"));
            Effects(game).AddCounters(thing.InstanceId, "ice", 1);
            HandOver(game, 1);
            game.Resolve(1, Instant("Remove all counters from target creature."), "G", On(thing));
            Assert.That(thing.GetCounters("ice"), Is.Zero);
            Assert.That(thing.Name, Is.EqualTo("Thing in the Ice"));
        }

        [Test]
        public void CourtOfBountyKeepsTheLandDrop()
        {
            foreach (var isMonarch in new[] { true, false })
            {
                var game = new TestGame().Main(3);
                EmptyHand(game, 0);
                game.Put(0, Real("Court of Bounty"));
                if (isMonarch) Effects(game).BecomeMonarch(0);
                var bear = game.Put(0, Bear, ZoneType.Hand);
                for (var i = 0; i < 40 && game.State.ActivePlayerId != 0; i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
                AnswerAll(game);
                Assert.That(bear.Zone, Is.EqualTo(isMonarch ? ZoneType.Battlefield : ZoneType.Hand));
            }
        }

        [Test]
        public void HungryLynxDiesWithARat()
        {
            var game = new TestGame().Main();
            var (lynx, cat) = (game.Put(0, Real("Hungry Lynx")), game.Put(0, Creature(5, 5, "", "Cat")));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            var rat = Enumerable.Range(1, 3).SelectMany(p => game.Named(p, "Rat")).Single();
            Assert.That((rat.OwnerId, rat.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((rat.ControllerId, true)));
            game.Resolve(0, Instant("Destroy all creatures with power 2 or less."), "G");
            AnswerAll(game);
            Assert.That((lynx.Zone, Stats(cat)), Is.EqualTo((ZoneType.Graveyard, (6, 6))));
        }

        [Test]
        public void SaplingGainsBeforeItLoses()
        {
            var game = new TestGame().Main();
            var sapling = game.Put(0, Real("Sapling of Colfenor"));
            Effects(game).ChangeLife(0, -37);
            game.PutOnTop(0, MockDecks.Card("Counter", "{G}", "Creature — Elemental", "~'s power and toughness are each equal to the number of cards in your library.", 0, 0));
            var number = game.Player(0).Library.Count;
            game.Attack((sapling, At(1)));
            AnswerAll(game);
            Assert.That(number, Is.GreaterThan(3));
            Assert.That((game.Player(0).Life, game.State.IsGameOver, game.Player(0).HasLost, game.Player(0).Hand.Any(c => c.Name == "Counter")), Is.EqualTo((3, false, false, true)));
        }

        [Test]
        public void SaplingRevealsNoCreature()
        {
            var game = new TestGame().Main();
            var sapling = game.Put(0, Real("Sapling of Colfenor"));
            var top = game.PutOnTop(0, Forest);
            game.Attack((sapling, At(1)));
            AnswerAll(game);
            Assert.That((top.Zone, game.Player(0).Library.Last() == top || game.Player(0).Library.First() == top, game.Player(0).Life), Is.EqualTo((ZoneType.Library, true, 40)));
        }

        [Test]
        public void PhyrexianUnlifeStepByStep()
        {
            var game = new TestGame().Main();
            var unlife = game.Put(0, Real("Phyrexian Unlife"));
            Effects(game).ChangeLife(0, -37);
            game.Resolve(0, Instant("~ deals 5 damage to target player."), "G", At(0));
            Assert.That((game.Player(0).Life, game.Player(0).PoisonCounters, game.Player(0).HasLost), Is.EqualTo((-2, 0, false)));
            game.Resolve(0, Instant("~ deals 3 damage to target player."), "G", At(0));
            Assert.That((game.Player(0).Life, game.Player(0).PoisonCounters, game.Player(0).HasLost), Is.EqualTo((-2, 3, false)));
            Effects(game).MoveCards(new[] { unlife.InstanceId }, ZoneType.Graveyard);
            game.PassAround();
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void CommandTheDreadhordeIsTooExpensive()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, -38);
            var bear = game.Put(1, MockDecks.Card("Dead", "{2}", "Creature — Zombie", "", 2, 2), ZoneType.Graveyard);
            game.Cast(0, Real("Command the Dreadhorde"), "BBCCCC", On(bear));
            game.PassAround();
            Assert.That((game.Player(0).HasLost, bear.Zone), Is.EqualTo((true, ZoneType.Exile)));
        }

        [Test]
        public void AatchikCountsCardsOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Thopter", "{2}", "Artifact Creature — Thopter", "", 1, 1), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Cast(0, Real("Aatchik, Emerald Radian"), "BBGCCC");
            AnswerAll(game);
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(2));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void KollAndAForeignAura()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Koll, the Forgemaster"));
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            var elf = game.Named(0, "Elf").Single();
            foreach (var player in new[] { 1, 0 }) Effects(game).Attach(game.Put(player, Equipment("Equipped creature has flying.")).InstanceId, elf.InstanceId);
            Assert.That(Stats(elf), Is.EqualTo((2, 2)));
            var bear = game.Put(0, Bear);
            Effects(game).Attach(game.Put(1, Equipment("Equipped creature has flying.")).InstanceId, bear.InstanceId);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void StormkeldVanguardStaysBlocked()
        {
            var game = new TestGame().Main();
            var (giant, big, small) = (game.Put(0, Two("Stormkeld Vanguard")), game.Put(1, Creature(3, 9)), game.Put(1, Creature(2, 9)));
            game.Attack((giant, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1, new[] { new BlockDeclaration(small.InstanceId, giant.InstanceId) }), "");
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(big.InstanceId, giant.InstanceId) }));
            game.Resolve(0, Instant("Target creature gets -2/-0 until end of turn."), "G", On(big));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, big.DamageMarked), Is.EqualTo((40, 6)));
        }

        [Test]
        public void CurseOfFoolsWisdomOnYourself()
        {
            var game = new TestGame().Main();
            var curse = game.Put(0, Real("Curse of Fool's Wisdom"), ZoneType.Hand);
            game.GiveMana(0, "BBCCCC");
            game.Submit(new CastSpell(0, curse.InstanceId, targets: new[] { At(0) }));
            AnswerAll(game);
            Effects(game).ChangeLife(0, -38);
            game.Resolve(0, Sorcery("Draw a card."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((2, false)));
        }

        [Test]
        public void CarnageGivesTwoAbilities()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2), ZoneType.Graveyard);
            game.Cast(0, Real("Carnage, Crimson Chaos"), "BRCC");
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Main(1).Main(2).Main(3).Main(0);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration[0]), "");
            game.Submit(new DeclareAttackers(0, new[] { new AttackDeclaration(bear.InstanceId, At(1)) }));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((game.Player(1).Life, bear.Zone), Is.EqualTo((38, ZoneType.Graveyard)));
        }

        [Test]
        public void VivienFindsBeforeTheSpellResolves()
        {
            var game = new TestGame().Main();
            var vivien = game.Put(0, Real("Vivien, Monsters' Advocate"));
            game.PutOnTop(0, Named("Little", 1, 1));
            var top = game.PutOnTop(0, MockDecks.Card("Tall", "{2}", "Creature — Beast", "", 4, 4));
            game.Use(0, vivien, "When you next cast");
            AnswerAll(game);
            game.GiveMana(0, "CC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == top.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.Named(0, "Little").Count, top.Zone), Is.EqualTo((1, ZoneType.Stack)));
        }

        [Test]
        public void SleeperAgentPaidWithLife()
        {
            foreach (var paysLife in new[] { true, false })
            {
                var game = new TestGame().Main();
                var ajani = game.Put(0, Real("Ajani, Sleeper Agent"), ZoneType.Hand);
                game.GiveMana(0, paysLife ? "GWC" : "GWWC");
                game.Submit(new CastSpell(0, ajani.InstanceId));
                AnswerAll(game);
                Assert.That((ajani.GetCounters(CounterType.Loyalty), game.Player(0).Life), Is.EqualTo(paysLife ? (2, 38) : (4, 40)));
            }
        }

        [Test]
        public void KudoOverwritesAndCountersStay()
        {
            var game = new TestGame().Main();
            var (large, small) = (game.Put(1, Creature(7, 7, "", "Giant")), game.Put(0, Creature(1, 1, "", "Elf")));
            Effects(game).AddCounters(large.InstanceId, "+1/+1", 1);
            var kudo = game.Put(0, Real("Kudo, King Among Bears"));
            Assert.That((Stats(large), Stats(small), Stats(kudo), large.Effective.HasType("Bear"), large.Effective.HasType("Giant")), Is.EqualTo(((3, 3), (2, 2), (2, 2), true, true)));
        }

        [Test]
        public void BloodtrackerCountsWhatItHad()
        {
            var game = new TestGame().Main();
            var tracker = game.Put(0, Real("Bloodtracker"));
            Effects(game).AddCounters(tracker.InstanceId, "+1/+1", 2);
            var hand = game.Player(0).Hand.Count;
            Effects(game).AddCounters(tracker.InstanceId, "-1/-1", 4);
            game.PassAround();
            AnswerAll(game);
            Assert.That((tracker.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void FangrenMarauderAsAnArtifact()
        {
            var game = new TestGame().Main();
            var marauder = game.Put(0, Real("Fangren Marauder"));
            game.Resolve(0, Instant("Target creature becomes an artifact in addition to its other types until end of turn."), "G", On(marauder));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(marauder));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void CosmicRebirthOneWayOrTheOther()
        {
            foreach (var (cost, answer, zone) in new[] { (4, 0, ZoneType.Hand), (3, 0, ZoneType.Battlefield), (3, 1, ZoneType.Hand) })
            {
                var game = new TestGame().Main();
                var card = game.Put(0, Artifact("Thing", cost), ZoneType.Graveyard);
                game.Resolve(0, Real("Cosmic Rebirth"), "GWC", On(card));
                AnswerAll(game, answer);
                Assert.That((card.Zone, game.Player(0).Life), Is.EqualTo((zone, 43)));
            }
        }

        [Test]
        public void ArchonOfCoronationAndDamage()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Archon of Coronation"));
            game.Resolve(1, Instant("Target player becomes the monarch."), "G", At(0));
            Effects(game).MoveCards(new[] { game.Put(3, Forest).InstanceId }, ZoneType.Graveyard);
            var attacker = game.Put(1, Creature(3, 3, "Lifelink"));
            game.Resolve(1, Instant("~ deals 2 damage to target player."), "G", At(0));
            game.Attack((attacker, At(0)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 43)));
            AnswerAll(game);
            Assert.That(game.State.MonarchId, Is.EqualTo((int?)1));
        }

        [Test]
        public void DiaryCountsItself()
        {
            var game = new TestGame().Main();
            var diary = game.Put(0, Real("Five Hundred Year Diary"));
            game.Resolve(0, Sorcery("Investigate."), "G");
            Effects(game).SetTapped(diary.InstanceId, false);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == diary.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
        }

        [Test]
        public void MemoryJarGivesTheCardsBack()
        {
            var game = new TestGame().Main();
            var jar = game.Put(0, Real("Memory Jar"));
            var hands = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Select(c => c.InstanceId).OrderBy(i => i).ToList()).ToList();
            game.Use(0, jar, "exiles");
            AnswerAll(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count), Is.EqualTo(new[] { 7, 7, 7, 7 }));
            Assert.That(hands[1].All(id => game.State.GetCard(id).Zone == ZoneType.Exile && game.State.GetCard(id).IsHidden && !game.State.GetCard(id).IsKnownTo(1)), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            for (var player = 0; player < 4; player++)
                Assert.That(game.Player(player).Hand.Select(c => c.InstanceId).OrderBy(i => i), Is.EqualTo(hands[player]));
        }

        [Test]
        public void SixthDoctorCopiesOnceEachTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Sixth Doctor"));
            game.Cast(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Elf", "", 2, 2), "G");
            AnswerAll(game);
            var heroes = game.Named(0, "Hero");
            Assert.That((heroes.Count, heroes.Count(h => h.Effective.HasType("Legendary"))), Is.EqualTo((2, 1)));
            game.Cast(0, Artifact("Stone"), "C");
            AnswerAll(game);
            Assert.That(game.Named(0, "Stone").Count, Is.EqualTo(1));
        }

        [Test]
        public void CausticBroncoSaddledAndGone()
        {
            foreach (var isSaddled in new[] { true, false })
            {
                var game = new TestGame().Main();
                var bronco = game.Put(0, Real("Caustic Bronco"));
                var helper = game.Put(0, Creature(3, 3));
                if (isSaddled)
                {
                    game.Use(0, bronco, "Saddle");
                    AnswerAll(game);
                    Assert.That(helper.IsTapped, Is.True);
                }
                var top = game.PutOnTop(0, MockDecks.Card("Four", "{4}", "Sorcery", "You gain 1 life."));
                game.Attack((bronco, At(1)));
                Effects(game).MoveCards(new[] { bronco.InstanceId }, ZoneType.Graveyard);
                AnswerAll(game);
                Assert.That((top.Zone, game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((ZoneType.Hand, isSaddled ? 40 : 36, isSaddled ? 36 : 40, isSaddled ? 36 : 40)));
            }
        }

        [Test]
        public void WarkiteMarauderKeepsLaterAbilities()
        {
            var game = new TestGame().Main();
            var (pirate, foe) = (game.Put(0, Real("Warkite Marauder")), game.Put(1, Creature(5, 5, "Flying")));
            game.Resolve(0, Instant("Target creature gets +4/+4 until end of turn."), "G", On(foe));
            game.Attack((pirate, At(1)));
            AnswerAll(game);
            Assert.That((Stats(foe), foe.HasKeyword(Keyword.Flying)), Is.EqualTo(((4, 5), false)));
            game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", On(foe));
            Assert.That(foe.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void KinscaerSentryBringsNoAttackTrigger()
        {
            var game = new TestGame().Main();
            var (sentry, other) = (game.Put(0, Real("Kinscaer Sentry")), game.Put(0, Creature(1, 1)));
            EmptyHand(game, 0);
            var two = game.Put(0, MockDecks.Card("Two", "{2}", "Creature — Elf", "Whenever this creature attacks, you gain 9 life.", 2, 2), ZoneType.Hand);
            var three = game.Put(0, MockDecks.Card("Three", "{3}", "Creature — Elf", "", 2, 2), ZoneType.Hand);
            game.Attack((sentry, At(1)), (other, At(1)));
            AnswerAll(game);
            Assert.That((two.Zone, two.IsTapped, three.Zone, game.State.Combat.Attackers.Any(a => a.CardId == two.InstanceId), game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Hand, true, 40)));
        }

        [Test]
        public void CrawlingBarrensKeepsItsCounters()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Crawling Barrens"));
            game.GiveMana(0, "CCCCCCCC");
            game.Use(0, land, "counters");
            AnswerAll(game, 1);
            Assert.That((Counters(land), land.Effective.HasType("Creature")), Is.EqualTo((2, false)));
            game.Use(0, land, "counters");
            AnswerAll(game);
            Assert.That((Stats(land), land.Effective.HasType("Land"), land.Effective.HasType("Elemental")), Is.EqualTo(((4, 4), true, true)));
            game.Main(1);
            Assert.That((Counters(land), land.Effective.HasType("Creature")), Is.EqualTo((4, false)));
        }

        [Test]
        public void ArmoryAutomatonIsGone()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = new TestGame().Main();
                var foe = game.Put(1, Bear);
                var sword = game.Put(1, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+0.\nWhenever equipped creature attacks, you gain 2 life.\nEquip {1}"));
                Effects(game).Attach(sword.InstanceId, foe.InstanceId);
                var automaton = game.Put(0, Real("Armory Automaton"));
                game.Attack((automaton, At(2)));
                while (game.State.PendingChoice != null) game.Choose(0);
                Assert.That(game.State.Stack.Count, Is.EqualTo(1));
                if (isGone) Effects(game).MoveCards(new[] { automaton.InstanceId }, ZoneType.Graveyard);
                AnswerAll(game);
                Assert.That((sword.AttachedToId, sword.ControllerId, game.Player(1).Life), Is.EqualTo(((int?)(isGone ? foe : automaton).InstanceId, 1, 40)));
            }
        }

        [Test]
        public void ProteanHydraGrowsLater()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Protean Hydra"));
            Effects(game).AddCounters(hydra.InstanceId, "+1/+1", 5);
            game.Resolve(0, Instant("~ deals 2 damage to target creature."), "G", On(hydra));
            Assert.That((Counters(hydra), hydra.DamageMarked, game.State.Stack.Count), Is.EqualTo((3, 0, 2)));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(Counters(hydra), Is.EqualTo(7));
            game.Main(1);
            Assert.That(Counters(hydra), Is.EqualTo(7));
        }

        [Test]
        public void ProteanHydraAndTooMuchDamage()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Protean Hydra"));
            game.Put(0, Enchantment("Creatures you control get +1/+1."));
            Effects(game).AddCounters(hydra.InstanceId, "+1/+1", 2);
            game.Resolve(0, Instant("~ deals 9 damage to target creature."), "G", On(hydra));
            AnswerAll(game);
            Assert.That((hydra.Zone, Counters(hydra), hydra.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0, 0)));
            game.Resolve(0, Instant("~ deals 9 damage to target creature."), "G", On(hydra));
            Assert.That((hydra.Zone, hydra.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void ProteanHydraCannotPreventIt()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Protean Hydra"));
            Effects(game).AddCounters(hydra.InstanceId, "+1/+1", 5);
            game.Resolve(0, Instant("Damage can't be prevented this turn. ~ deals 2 damage to target creature."), "G", On(hydra));
            Assert.That((hydra.DamageMarked, Counters(hydra)), Is.EqualTo((2, 3)));
        }

        [Test]
        public void ProteanHydraAgainstMinusCounters()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Protean Hydra"));
            Effects(game).AddCounters(hydra.InstanceId, "+1/+1", 3);
            Effects(game).AddCounters(hydra.InstanceId, "-1/-1", 1);
            game.PassAround();
            Assert.That(Counters(hydra), Is.EqualTo(2));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That(Counters(hydra), Is.EqualTo(4));
        }

        [Test]
        public void RoilingCanopyCountsTheOtherForests()
        {
            foreach (var isEntererGone in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Roiling Canopy"));
                var bear = game.Put(0, Creature(2, 2));
                var others = Enumerable.Range(0, 5).Select(_ => game.Put(0, Forest)).ToList();
                var sixth = game.Put(0, Forest, ZoneType.Hand);
                game.Submit(new PlayLand(0, sixth.InstanceId));
                while (game.State.PendingChoice != null) game.Choose(0);
                Assert.That(game.State.Stack.Count, Is.EqualTo(1));
                Effects(game).MoveCards(new[] { (isEntererGone ? sixth : others[0]).InstanceId }, ZoneType.Graveyard);
                AnswerAll(game);
                Assert.That(Stats(bear), Is.EqualTo(isEntererGone ? (5, 5) : (2, 2)));
            }
        }

        [Test]
        public void TeysaAndAnIndestructibleCreature()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Teysa, Envoy of Ghosts"));
            var foe = game.Put(1, Creature(2, 2, "Indestructible"));
            game.Attack((foe, At(0)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((foe.Zone, game.Named(0, "Spirit").Count, game.Named(1, "Spirit").Count), Is.EqualTo((ZoneType.Battlefield, 1, 0)));
        }

        [Test]
        public void GadwickWithoutBeingCast()
        {
            var game = new TestGame().Main();
            var gadwick = game.Put(0, Real("Gadwick, the Wizened"), ZoneType.Hand);
            var foe = game.Put(1, Bear);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "UUUCC");
            game.Submit(new CastSpell(0, gadwick.InstanceId, x: 2));
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, foe.IsTapped), Is.EqualTo((1, false)));
            Effects(game).MoveCards(new[] { gadwick.InstanceId }, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(gadwick));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void MilesMoralesAndAnotherSpiderMan()
        {
            var game = new TestGame().Main();
            var miles = game.Put(0, Real("Spider-Man, Miles Morales"));
            var bear = game.Put(0, Bear);
            game.Cast(0, MockDecks.Card("Spider-Man", "{G}", "Creature — Spider", "", 1, 1), "G");
            AnswerAll(game);
            Assert.That(Counters(bear), Is.Zero);
            game.Attack((miles, At(1)));
            AnswerAll(game);
            Assert.That((Counters(bear), Counters(miles), bear.HasKeyword(Keyword.Trample)), Is.EqualTo((1, 0, true)));
        }

        [Test]
        public void RaubahnMovesEquipment()
        {
            var game = new TestGame().Main();
            var (raubahn, other) = (game.Put(0, Real("Raubahn, Bull of Ala Mhigo")), game.Put(0, Creature(1, 1, "Protection from artifacts")));
            var sword = game.Put(0, Equipment("Equipped creature gets +3/+0."));
            Effects(game).Attach(sword.InstanceId, raubahn.InstanceId);
            Assert.That(raubahn.HasKeyword("Ward 2 life"), Is.False);
            game.Attack((raubahn, At(1)), (other, At(1)));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(other.Name) && !o.Contains("Raubahn"))));
            AnswerAll(game);
            Assert.That(sword.AttachedToId, Is.EqualTo((int?)raubahn.InstanceId));
        }

        [Test]
        public void RaubahnsWardFollowsHisPower()
        {
            var game = new TestGame().Main(1);
            var raubahn = game.Put(0, Real("Raubahn, Bull of Ala Mhigo"));
            Effects(game).AddCounters(raubahn.InstanceId, "+1/+1", 3);
            game.Cast(1, Instant("Tap target creature."), "G", On(raubahn));
            AnswerAll(game);
            Assert.That((game.Player(1).Life, raubahn.IsTapped), Is.EqualTo((35, true)));
        }

        [Test]
        public void RingwraithsAndTheirTarget()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = new TestGame().Main();
                var foe = game.Put(1, MockDecks.Card("Hero", "{G}", "Legendary Creature — Elf", "", 2, 2));
                game.Cast(0, Real("Ringwraiths"), "BBCCCC");
                game.PassAround();
                while (game.State.PendingChoice != null) game.Choose(0);
                if (isGone) Effects(game).MoveCards(new[] { foe.InstanceId }, ZoneType.Exile);
                AnswerAll(game);
                Assert.That((game.Player(1).Life, foe.Zone), Is.EqualTo(isGone ? (40, ZoneType.Exile) : (37, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void TwilightDroverCountsEveryToken()
        {
            var game = new TestGame().Main();
            var drover = game.Put(0, Real("Twilight Drover"));
            game.Resolve(0, Sorcery("Create three 1/1 green Elf creature tokens."), "G");
            game.Resolve(0, Sorcery("Create a Treasure token."), "G");
            var elves = game.Named(0, "Elf");
            Effects(game).MoveCards(new[] { elves[0].InstanceId }, ZoneType.Exile);
            Effects(game).MoveCards(new[] { elves[1].InstanceId }, ZoneType.Hand);
            Effects(game).MoveCards(new[] { game.Named(0, "Treasure").Single().InstanceId }, ZoneType.Graveyard);
            game.PassAround();
            AnswerAll(game);
            Assert.That(Counters(drover), Is.EqualTo(2));
            game.GiveMana(0, "WCC");
            game.Use(0, drover, "Create");
            AnswerAll(game);
            Assert.That((Counters(drover), game.Named(0, "Spirit").Count), Is.EqualTo((1, 2)));
        }

        [Test]
        public void MagisterSphinxCountsAsLifeGain()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, -35);
            game.Put(0, Enchantment("Whenever you gain life, put a charge counter on this enchantment."));
            game.Cast(0, Real("Magister Sphinx"), "WUBCCCC");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(0).Name)));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.State.Players[0].Battlefield.Sum(c => c.GetCounters("charge"))), Is.EqualTo((10, 1)));
        }

        [Test]
        public void GreatIntelligenceAndAnEmptyHand()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            game.Cast(0, Real("Great Intelligence's Plan"), "UBCCCC", At(1));
            var hand = game.Player(0).Hand.Count;
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Player(0).Hand.Count - hand, game.Options.Count), Is.EqualTo((1, 3, 2)));
            game.Choose(0);
            AnswerAll(game);
            Assert.That(game.State.Stack.Count, Is.Zero);
        }

        [Test]
        public void SvellaPutsTheRestAwayFirst()
        {
            var game = new TestGame().Main();
            var svella = game.Put(0, Real("Svella, Ice Shaper"));
            foreach (var name in new[] { "A", "B", "C", "D" }) game.PutOnTop(0, MockDecks.Card(name, "{5}", "Sorcery", "You gain 5 life."));
            var number = game.Player(0).Library.Count;
            game.GiveMana(0, "RGCCCCCC");
            game.Use(0, svella, "Look at");
            game.PassAround();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((game.State.Stack.Count, game.Player(0).Library.Count, number), Is.EqualTo((1, number - 1, number)));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void SvellasManalithIsSnow()
        {
            var game = new TestGame().Main();
            var svella = game.Put(0, Real("Svella, Ice Shaper"));
            game.GiveMana(0, "CCC");
            game.Use(0, svella, "Icy Manalith");
            AnswerAll(game);
            var manalith = game.Named(0, "Icy Manalith").Single();
            Assert.That((manalith.Effective.HasType("Snow"), manalith.Effective.HasType("Artifact"), LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == manalith.InstanceId)), Is.EqualTo((true, true, 5)));
        }

        [Test]
        public void MoggSalvageForFree()
        {
            foreach (var hasIsland in new[] { true, false })
            {
                var game = new TestGame().Main();
                var stone = game.Put(1, Artifact("Stone"));
                game.Put(0, MockDecks.Card("Mountain", "", "Basic Land — Mountain", ""));
                Effects(game).SetTapped(game.Named(0, "Mountain").Single().InstanceId, true);
                if (hasIsland) game.Put(2, MockDecks.Card("Island", "", "Basic Land — Island", ""));
                var salvage = game.Put(0, Real("Mogg Salvage"), ZoneType.Hand);
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == salvage.InstanceId), Is.EqualTo(hasIsland));
                Assert.That(stone.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void KylerCountsEveryKindOfCounter()
        {
            var game = new TestGame().Main();
            var kyler = game.Put(0, Real("Kyler, Sigardian Emissary"), ZoneType.Graveyard);
            foreach (var name in new[] { "A", "B" }) game.Put(0, Named(name, 1, 1, "Human"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            AnswerAll(game);
            Assert.That((Counters(kyler), Stats(game.Named(0, "A").Single())), Is.EqualTo((2, (3, 3))));
            Effects(game).AddCounters(kyler.InstanceId, "charge", 1);
            Assert.That((Stats(kyler), Stats(game.Named(0, "A").Single())), Is.EqualTo(((4, 4), (4, 4))));
        }

        [Test]
        public void WingmantleChaplainEntersWithOthers()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = new TestGame().Main();
                var chaplain = game.Put(0, Real("Wingmantle Chaplain"), ZoneType.Graveyard);
                game.Put(0, Creature(0, 4, "Defender"), ZoneType.Graveyard);
                game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
                while (game.State.PendingChoice != null) game.Choose(0);
                Assert.That(game.State.Stack.Count, Is.EqualTo(2));
                if (isGone) Effects(game).MoveCards(new[] { chaplain.InstanceId }, ZoneType.Graveyard);
                AnswerAll(game);
                Assert.That(game.Named(0, "Bird").Count, Is.EqualTo(isGone ? 2 : 3));
            }
        }

        [Test]
        public void GraazWithoutAbilities()
        {
            var game = new TestGame().Main();
            var graaz = game.Put(0, Real("Graaz, Unstoppable Juggernaut"));
            var bear = game.Put(0, Creature(1, 1, "", "Elf"));
            Assert.That((Stats(bear), Stats(graaz), bear.Effective.HasType("Juggernaut"), bear.Effective.HasType("Elf")), Is.EqualTo(((5, 3), (7, 5), true, true)));
            game.Resolve(0, Instant("Target creature loses all abilities until end of turn."), "G", On(graaz));
            Assert.That((Stats(bear), bear.Effective.HasType("Juggernaut")), Is.EqualTo(((5, 3), true)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration[0]));
        }

        [Test]
        public void GeneratorServantHastensTwoCreatures()
        {
            var game = new TestGame().Main();
            var servant = game.Put(0, Real("Generator Servant"));
            var tap = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == servant.InstanceId);
            game.Submit(tap);
            foreach (var name in new[] { "A", "B" })
            {
                var card = game.Put(0, MockDecks.Card(name, "{1}", "Creature — Elf", "", 1, 1), ZoneType.Hand);
                game.Submit(new CastSpell(0, card.InstanceId));
                AnswerAll(game);
            }
            Assert.That(new[] { "A", "B" }.All(n => game.Named(0, n).Single().HasKeyword(Keyword.Haste)), Is.True);
            game.Main(1);
            Assert.That(game.Named(0, "A").Single().HasKeyword(Keyword.Haste), Is.False);
        }

        [Test]
        public void LotusValeNeverEnters()
        {
            foreach (var pays in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Whenever a land you control enters, you gain 1 life."));
                foreach (var _ in new[] { 1, 2, 3 }) game.Put(0, Forest);
                if (!pays) foreach (var land in game.Named(0, "Forest")) Effects(game).SetTapped(land.InstanceId, true);
                var vale = game.Put(0, Real("Lotus Vale"), ZoneType.Hand);
                game.Submit(new PlayLand(0, vale.InstanceId));
                AnswerAll(game);
                Assert.That((vale.Zone, game.Player(0).Life, game.Named(0, "Forest").Count), Is.EqualTo(pays ? (ZoneType.Battlefield, 41, 1) : (ZoneType.Graveyard, 40, 3)));
            }
        }

        [Test]
        public void LockAndLoadCountsCounteredSpells()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Instant("You gain 1 life."), "G");
            game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Lock and Load"), "UCC");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void BazaarTraderForGood()
        {
            var game = new TestGame().Main();
            var trader = game.Put(0, Real("Bazaar Trader"));
            var foe = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn."), "G", On(foe));
            game.Use(0, trader, "gains control", At(0), On(foe));
            AnswerAll(game);
            Effects(game).MoveCards(new[] { trader.InstanceId }, ZoneType.Graveyard);
            game.Main(1);
            Assert.That(foe.ControllerId, Is.Zero);
        }

        [Test]
        public void VerdantEmbraceOnAnOpponentsCreature()
        {
            var game = new TestGame().Main();
            var (bear, aura) = (game.Put(1, Bear), game.Put(0, Real("Verdant Embrace")));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            game.Main(1).Main(2);
            Assert.That((game.Named(1, "Saproling").Count, game.Named(0, "Saproling").Count), Is.EqualTo((2, 0)));
        }

        [Test]
        public void GlisteningOilComesBack()
        {
            var game = new TestGame().Main();
            var (bear, oil) = (game.Put(1, Creature(1, 1)), game.Put(0, Real("Glistening Oil")));
            Effects(game).Attach(oil.InstanceId, bear.InstanceId);
            game.Main(1).Main(2).Main(3).Main(0);
            AnswerAll(game);
            Assert.That((bear.Zone, oil.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void WhiptongueHydraCountsOnlyTheDestroyed()
        {
            var game = new TestGame().Main();
            game.Put(1, Creature(1, 1, "Flying"));
            game.Put(1, Creature(1, 1, "Flying, indestructible"));
            var saved = game.Put(2, Creature(1, 1, "Flying"));
            Effects(game).AddCounters(saved.InstanceId, "shield", 1);
            game.Put(2, Creature(1, 1, "Flying"));
            game.Cast(0, Real("Whiptongue Hydra"), "GCCCCC");
            AnswerAll(game);
            Assert.That((Counters(game.Named(0, "Whiptongue Hydra").Single()), saved.Zone), Is.EqualTo((2, ZoneType.Battlefield)));
        }

        [Test]
        public void HyldaOnlyWhenYouTapIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Hylda of the Icy Crown"));
            var foe = game.Put(1, Bear);
            game.GiveMana(0, "CC");
            game.Resolve(0, Instant("Tap target creature."), "G", On(foe));
            AnswerAll(game);
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(1));
            game.Resolve(0, Instant("Tap target creature."), "G", On(foe));
            AnswerAll(game);
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(1));
        }

        [Test]
        public void ToughCookieKeepsTypes()
        {
            var game = new TestGame().Main();
            var cookie = game.Put(0, Real("Tough Cookie"));
            game.Resolve(0, Sorcery("Create a Food token."), "G");
            var food = game.Named(0, "Food").Single();
            game.GiveMana(0, "GCC");
            game.Use(0, cookie, "becomes", On(food));
            game.PassAround();
            Assert.That((Stats(food), food.Effective.HasType("Food"), food.Effective.HasType("Artifact"), food.Effective.HasType("Creature")), Is.EqualTo(((4, 4), true, true, true)));
        }

        [Test]
        public void DireFleetRavagerRoundsUp()
        {
            var game = new TestGame().Main();
            foreach (var (player, life) in new[] { (0, 13), (1, 1), (2, 3) }) Effects(game).ChangeLife(player, life - 40);
            game.Cast(0, Real("Dire Fleet Ravager"), "BBCCC");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, game.Player(1).HasLost, game.Player(2).Life, game.Player(3).Life), Is.EqualTo((8, true, 2, 26)));
        }

        [Test]
        public void LeylineOfMutationPaysForAll()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Leyline of Mutation"));
            var giant = game.Put(0, MockDecks.Card("Giant", "{9}", "Creature — Giant", "", 9, 9), ZoneType.Hand);
            game.GiveMana(0, "WUBRG");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == giant.InstanceId));
            AnswerAll(game);
            Assert.That((giant.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void YunasDecisionBesidesALandDrop()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            game.Put(0, Bear);
            var (land, giant) = (game.Put(0, Forest, ZoneType.Hand), game.Put(0, Named("Giant", 9, 9), ZoneType.Hand));
            var spell = game.Put(0, Real("Yuna's Decision"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0 }));
            AnswerAll(game);
            Assert.That((land.Zone, giant.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void AuspiciousStarrixWithAFewCards()
        {
            var game = new TestGame().Main();
            var host = game.Put(0, Creature(1, 1));
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Hand);
            var (aura, sorcery) = (game.PutOnTop(0, MockDecks.Card("Wings", "{U}", "Enchantment — Aura", "Enchant creature\nEnchanted creature has flying.")), game.PutOnTop(0, Sorcery("You gain 1 life.")));
            var starrix = game.Put(0, Real("Auspicious Starrix"), ZoneType.Hand);
            game.GiveMana(0, "GCCCCC");
            var mutate = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == starrix.InstanceId && (a.Option != null || a.FaceIndex != 0));
            game.Submit(new CastSpell(0, starrix.InstanceId, targets: new[] { On(host) }, option: mutate.Option, faceIndex: mutate.FaceIndex));
            AnswerAll(game);
            Assert.That((aura.Zone, sorcery.Zone, aura.AttachedToId != null), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile, true)));
        }

        [Test]
        public void EmptyTheLaboratoryTogether()
        {
            var game = new TestGame().Main();
            foreach (var _ in new[] { 1, 2 }) game.Put(0, Creature(1, 1, "", "Zombie"));
            foreach (var name in new[] { "A", "B" }) game.PutOnTop(0, MockDecks.Card(name, "{1}", "Creature — Zombie", "Whenever another creature you control enters, you gain 1 life.", 1, 1));
            game.PutOnTop(0, Forest);
            var spell = game.Put(0, Real("Empty the Laboratory"), ZoneType.Hand);
            game.GiveMana(0, "UUCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            AnswerAll(game);
            Assert.That((game.Named(0, "A").Count, game.Named(0, "B").Count, game.Player(0).Life), Is.EqualTo((1, 1, 42)));
        }

        [Test]
        public void CitadelOfPainCountsLate()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Citadel of Pain"));
            var lands = Enumerable.Range(0, 3).Select(_ => game.Put(0, Forest)).ToList();
            game.AdvanceTo(TurnStep.EndStep);
            while (game.State.Stack.Count == 0) game.Pass();
            Effects(game).SetTapped(lands[0].InstanceId, true);
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void PathOfThePyromancerWithoutAHand()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Resolve(0, Real("Path of the Pyromancer"), "RCCCC");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
        }

        [Test]
        public void SharuumReturnsHerself()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sharuum the Hegemon"));
            game.Cast(0, Real("Sharuum the Hegemon"), "WUBCCC");
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(0);
            while (game.State.PendingChoice != null && game.State.Stack.Count == 0) game.Choose(0);
            Assert.That(game.Player(0).Graveyard.Any(c => c.Name.StartsWith("Sharuum")), Is.True);
        }

        [Test]
        public void MeteorCraterNeedsAColor()
        {
            var game = new TestGame().Main();
            var crater = game.Put(0, Real("Meteor Crater"));
            game.Put(0, Artifact("Stone"));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == crater.InstanceId), Is.Zero);
            game.Put(0, MockDecks.Card("Both", "{R}{W}", "Creature — Elf", "", 1, 1));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == crater.InstanceId), Is.EqualTo(2));
        }

        [Test]
        public void ArchfiendOfTheDrossLosesItsOil()
        {
            var game = new TestGame().Main(3);
            var fiend = game.Put(0, Real("Archfiend of the Dross"));
            Effects(game).AddCounters(fiend.InstanceId, "oil", 1);
            HandOver(game, 1);
            game.Resolve(1, Instant("Remove all counters from target creature."), "G", On(fiend));
            Assert.That(game.Player(0).HasLost, Is.False);
            for (var i = 0; i < 60 && !game.Player(0).HasLost && game.State.Step != TurnStep.PrecombatMain || i < 1; i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            game.AdvanceTo(TurnStep.EndStep);
            for (var i = 0; i < 30 && !game.Player(0).HasLost; i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void ArchfiendOfTheDrossIsGone()
        {
            foreach (var oil in new[] { 1, 3 })
            {
                var game = new TestGame().Main(3);
                var fiend = game.Put(0, Real("Archfiend of the Dross"));
                Effects(game).AddCounters(fiend.InstanceId, "oil", oil);
                for (var i = 0; i < 60 && !(game.State.ActivePlayerId == 0 && game.State.Stack.Count > 0); i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
                Effects(game).MoveCards(new[] { fiend.InstanceId }, ZoneType.Exile);
                game.PassAround();
                Assert.That(game.Player(0).HasLost, Is.EqualTo(false));
            }
        }

        [Test]
        public void RoarOfChallengeAndFerocious()
        {
            foreach (var power in new[] { 2, 4 })
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Creature(power, 9));
                var (ready, tapped) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)));
                Effects(game).SetTapped(tapped.InstanceId, true);
                game.Resolve(0, Real("Roar of Challenge"), "GCC", On(bear));
                Assert.That(bear.HasKeyword(Keyword.Indestructible), Is.EqualTo(power == 4));
                game.Attack((bear, At(1)));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration[0]), "");
                game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(ready.InstanceId, bear.InstanceId) }));
            }
        }

        [Test]
        public void EmbraceTheUnknownReturnsToTheGraveyard()
        {
            var game = new TestGame().Main();
            var embrace = game.Put(0, Real("Embrace the Unknown"), ZoneType.Graveyard);
            game.Put(0, Forest, ZoneType.Hand);
            var top = game.PutOnTop(0, MockDecks.Card("Late", "{G}", "Sorcery", "You gain 4 life."));
            game.GiveMana(0, "RCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == embrace.InstanceId));
            AnswerAll(game);
            Assert.That((embrace.Zone, top.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile)));
            game.Main(1).Main(2).Main(3).Main(0);
            game.GiveMana(0, "G");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == top.InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [Test]
        public void WerefoxBodyguardIsGoneFirst()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            game.Cast(0, Real("Werefox Bodyguard"), "WWC");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.GiveMana(0, "WC");
            game.Use(0, game.Named(0, "Werefox Bodyguard").Single(), "gain 2 life");
            AnswerAll(game);
            Assert.That((foe.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 42)));
        }

        [Test]
        public void RaphaelDoublesForTheSource()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Raphael, the Muscle"));
            var bear = game.Put(0, Creature(2, 2, "Lifelink"));
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((36, 44)));
        }

        [Test]
        public void DrafnaCopiesAPrototype()
        {
            var game = new TestGame().Main();
            var drafna = game.Put(0, Real("Drafna, Founder of Lat-Nam"));
            var battalion = game.Put(0, Real("Skitterbeam Battalion"), ZoneType.Hand);
            game.GiveMana(0, "RRCCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == battalion.InstanceId));
            game.GiveMana(0, "CCC");
            game.Use(0, drafna, "Copy", On(battalion));
            AnswerAll(game);
            var all = game.Named(0, "Skitterbeam Battalion");
            Assert.That((all.Count, all.All(c => Stats(c) == (2, 2)), all.All(c => c.Effective.Colors.Contains(ManaType.R)), all.All(c => c.ManaValue == 5)), Is.EqualTo((4, true, true, true)));
        }

        [Test]
        public void RadiantSolarCopies()
        {
            var game = new TestGame().Main();
            var solar = game.Put(0, Real("Radiant Solar"));
            game.Cast(0, Sorcery("Create a token that's a copy of target creature."), "G", On(solar));
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void StashedSkeletonIsSuspected()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Case of the Stashed Skeleton"), "BC");
            AnswerAll(game);
            var (caseCard, skeleton) = (game.Named(0, "Case of the Stashed Skeleton").Single(), game.Named(0, "Skeleton").Single());
            Assert.That((skeleton.IsSuspected, skeleton.HasKeyword(Keyword.Menace)), Is.EqualTo((true, true)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(skeleton));
            Assert.That(game.Named(0, "Skeleton").Count(s => s.IsSuspected), Is.EqualTo(1));
            game.Resolve(0, Instant("Target creature loses all abilities until end of turn."), "G", On(skeleton));
            Assert.That((skeleton.IsSuspected, skeleton.HasKeyword(Keyword.Menace)), Is.EqualTo((true, false)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(skeleton));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            game.Main(1).Main(2).Main(3).Main(0);
            game.GiveMana(0, "BC");
            Assert.That(CanUse(game, caseCard), Is.True);
        }

        [Test]
        public void TenthDoctorsLandsStayInExile()
        {
            var game = new TestGame().Main();
            var doctor = game.Put(0, Real("The Tenth Doctor"));
            var spell = game.PutOnTop(0, MockDecks.Card("Late", "{9}", "Sorcery", "You gain 9 life."));
            var land = game.PutOnTop(0, Forest);
            game.Attack((doctor, At(1)));
            AnswerAll(game);
            Assert.That((land.Zone, spell.Zone, spell.GetCounters("time")), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 3)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "CCCCCCC");
            game.Use(0, doctor, "Time travel");
            for (var i = 0; i < 30 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.ToLowerInvariant().Contains("remove"))));
            }
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 49)));
        }

        [Test]
        public void BalrogCountsAllSacrifices()
        {
            var game = new TestGame().Main();
            var balrog = game.Put(0, Real("The Balrog, Durin's Bane"), ZoneType.Hand);
            for (var i = 0; i < 7; i++) Effects(game).Sacrifice(new[] { game.Put(i % 2, Forest).InstanceId });
            game.GiveMana(0, "BR");
            game.Submit(new CastSpell(0, balrog.InstanceId));
            AnswerAll(game);
            Assert.That((balrog.Zone, balrog.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)));
            var (bear, hero) = (game.Put(1, Bear), game.Put(1, MockDecks.Card("Hero", "{G}", "Legendary Creature — Elf", "", 2, 2)));
            game.Attack((balrog, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1, new[] { new BlockDeclaration(bear.InstanceId, balrog.InstanceId) }), "");
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(hero.InstanceId, balrog.InstanceId) }));
        }

        [Test]
        public void MagneticTheftStaysWithTheController()
        {
            var game = new TestGame().Main();
            var (mine, foe) = (game.Put(0, Creature(1, 1)), game.Put(1, Creature(1, 1)));
            var sword = game.Put(1, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {0}"));
            Effects(game).Attach(sword.InstanceId, foe.InstanceId);
            game.Resolve(0, Real("Magnetic Theft"), "R", On(sword), On(mine));
            Assert.That((sword.AttachedToId, sword.ControllerId, mine.Power), Is.EqualTo(((int?)mine.InstanceId, 1, 3)));
            Assert.That(CanUse(game, sword), Is.False);
            game.Main(1);
            Assert.That(CanUse(game, sword), Is.True);
        }

        [Test]
        public void JudithDiesWithTheOthers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Judith, the Scourge Diva"));
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(game.Player(1).Name))));
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void BlurSliverLeavesCombat()
        {
            var game = new TestGame().Main();
            var blur = game.Put(0, Real("Blur Sliver"));
            var fresh = game.Cast(0, MockDecks.Card("New Sliver", "{G}", "Creature — Sliver", "", 3, 3), "G");
            AnswerAll(game);
            game.Attack((fresh, At(1)));
            Effects(game).MoveCards(new[] { blur.InstanceId }, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void GormaCountsDeathsThisTurn()
        {
            var game = new TestGame().Main();
            Effects(game).Destroy(new[] { game.Put(0, Bear).InstanceId, game.Put(1, Bear).InstanceId, game.Put(0, Bear).InstanceId });
            var gorma = game.Put(0, Real("Gorma, the Gullet"));
            game.Cast(0, Named("Late", 1, 1), "G");
            AnswerAll(game);
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            Assert.That((Counters(game.Named(0, "Late").Single()), Counters(game.Named(0, "Elf").Single()), Counters(gorma)), Is.EqualTo((2, 0, 0)));
        }

        [Test]
        public void HostileNegotiationsWithFewCards()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var library = game.Player(0).Library.Select(c => c.InstanceId).ToList();
            Effects(game).MoveCards(library.Take(library.Count - 4).ToList(), ZoneType.Exile);
            game.Cast(0, Real("Hostile Negotiations"), "BCCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            while (game.State.PendingChoice.PlayerId == 0) game.Choose(0);
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count + game.Player(0).Graveyard.Count(c => c.Name != "Hostile Negotiations"), game.Player(0).Life, game.Player(0).Library.Count), Is.EqualTo((4, 37, 0)));
        }

        [Test]
        public void JusticiarsPortalMakesANewObject()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).SetTapped(bear.InstanceId, true);
            var aimed = game.Cast(0, Instant("Destroy target creature."), "G", On(bear));
            game.Resolve(0, Real("Justiciar's Portal"), "WC", On(bear));
            Assert.That((bear.Zone, bear.IsTapped, bear.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((ZoneType.Battlefield, false, true)));
            AnswerAll(game);
            Assert.That((bear.Zone, aimed.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void RustElementalHasNoChoice()
        {
            foreach (var hasStone in new[] { true, false })
            {
                var game = new TestGame().Main(3);
                var rust = game.Put(0, Real("Rust Elemental"));
                if (hasStone) game.Put(0, Artifact("Stone"));
                game.Main(0);
                Assert.That((game.Player(0).Life, rust.IsTapped, game.Named(0, "Stone").Count), Is.EqualTo(hasStone ? (40, false, 0) : (36, true, 0)));
            }
        }

        [Test]
        public void VileMutilatorOneAfterTheOther()
        {
            var game = new TestGame().Main();
            var (god, bear, token) = (game.Put(1, MockDecks.Card("Living", "{G}", "Enchantment Creature — Elf", "", 1, 1)), game.Put(1, Bear), game.Put(2, Bear));
            game.Put(0, Bear);
            game.Cast(0, Real("Vile Mutilator"), "BBCCCCC");
            AnswerAll(game);
            Assert.That((god.Zone, bear.Zone, token.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void GoblinPiledriverCountsLate()
        {
            var game = new TestGame().Main();
            var (driver, a, b) = (game.Put(0, Real("Goblin Piledriver")), game.Put(0, Creature(1, 1, "", "Goblin")), game.Put(0, Creature(1, 1, "", "Goblin")));
            game.Attack((driver, At(1)), (a, At(1)), (b, At(2)));
            Effects(game).MoveCards(new[] { a.InstanceId }, ZoneType.Graveyard);
            AnswerAll(game);
            Assert.That(driver.Power, Is.EqualTo(3));
        }

        [Test]
        public void HonourGuardWithoutSquad()
        {
            var game = new TestGame().Main();
            var guard = game.Put(0, Real("Ultramarines Honour Guard"), ZoneType.Hand);
            game.GiveMana(0, "WCCCCCCC");
            game.Submit(new CastSpell(0, guard.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("2") || o.Contains("twice"))));
            AnswerAll(game);
            Assert.That(game.Named(0, "Ultramarines Honour Guard").Select(g => Stats(g)), Is.All.EqualTo((4, 4)));
            Assert.That(game.Named(0, "Ultramarines Honour Guard").Count, Is.EqualTo(3));
        }

        [Test]
        public void DackFaydensEmblemIsFaster()
        {
            var game = new TestGame().Main();
            var dack = game.Put(0, Real("Dack Fayden"));
            Effects(game).AddCounters(dack.InstanceId, "loyalty", 6);
            game.Use(0, dack, "emblem");
            game.PassAround();
            var foe = game.Put(1, Creature(2, 2));
            game.Cast(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(foe));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((foe.ControllerId, game.State.Stack.Count), Is.EqualTo((0, 1)));
            Effects(game).MoveCards(new[] { dack.InstanceId }, ZoneType.Graveyard);
            game.Main(1).Main(2);
            Assert.That(foe.ControllerId, Is.Zero);
        }

        [Test]
        public void EsotericDuplicatorCopiesAToken()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Esoteric Duplicator"));
            game.Resolve(0, Sorcery("Create a Food token."), "G");
            game.GiveMana(0, "CCCC");
            game.Use(0, game.Named(0, "Food").Single(), "gain 3 life");
            AnswerAll(game);
            Assert.That(game.Named(0, "Food").Count, Is.Zero);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((game.Named(0, "Food").Count, game.Player(0).Life), Is.EqualTo((1, 43)));
        }

        [Test]
        public void OkaunWithNegativePower()
        {
            var game = new TestGame().Main();
            var okaun = game.Put(0, Real("Okaun, Eye of Chaos"));
            game.Resolve(0, Instant("Target creature gets -5/-0 until end of turn."), "G", On(okaun));
            Effects(game).Report(new TriggerEvent(TriggerType.FlipsCoin) { PlayerId = 2, Amount = 1 });
            game.PassAround();
            AnswerAll(game);
            Assert.That(Stats(okaun), Is.EqualTo((-4, 6)));
        }

        [Test]
        public void AragornGivesRenown()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Aragorn, Hornburg Hero"));
            var bear = game.Put(0, Creature(2, 2));
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 1);
            game.Attack((bear, At(1)));
            Assert.That(bear.HasKeyword(Keyword.FirstStrike), Is.True);
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That(Counters(bear), Is.EqualTo(2));
            game.Main(1).Main(2).Main(3).Main(0);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That(Counters(bear), Is.EqualTo(4));
        }

        [Test]
        public void ExponentialGrowthStepByStep()
        {
            foreach (var isNegative in new[] { true, false })
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Creature(2, 2));
                if (isNegative) game.Resolve(0, Instant("Target creature gets -3/-0 until end of turn."), "G", On(bear));
                var growth = game.Put(0, Real("Exponential Growth"), ZoneType.Hand);
                game.GiveMana(0, "GGCCCCCC");
                game.Submit(new CastSpell(0, growth.InstanceId, targets: new[] { On(bear) }, x: 3));
                AnswerAll(game);
                Assert.That(Stats(bear), Is.EqualTo(isNegative ? (-8, 2) : (16, 2)));
            }
        }

        [Test]
        public void TwistedImageTwice()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(1, 4));
            game.Resolve(0, Real("Twisted Image"), "U", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((4, 1)));
            game.Resolve(0, Real("Twisted Image"), "U", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((1, 4)));
        }

        [Test]
        public void DefacingDuskmageCameLater()
        {
            var game = new TestGame().Main(1);
            game.Resolve(1, Instant("You gain 1 life."), "G");
            var duskmage = game.Put(0, Two("Defacing Duskmage"));
            game.Resolve(1, Instant("Draw a card."), "G");
            AnswerAll(game);
            Assert.That(duskmage.IsPrepared, Is.True);
        }

        [Test]
        public void BurrowguardMentorEverywhere()
        {
            var game = new TestGame().Main();
            var mentor = game.Put(0, Real("Burrowguard Mentor"), ZoneType.Graveyard);
            game.Put(0, Bear);
            game.Put(0, Bear);
            Assert.That((mentor.Power, mentor.Toughness), Is.EqualTo((2, 2)));
        }

        [Test]
        public void RatKingNeedsALeavingPermanent()
        {
            foreach (var leaves in new[] { true, false })
            {
                var game = new TestGame().Main();
                var king = game.Put(0, Real("Rat King, Verminister"));
                if (leaves) Effects(game).MoveCards(new[] { game.Put(0, Forest).InstanceId }, ZoneType.Hand);
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That((game.Named(0, "Rat").Count, Counters(king)), Is.EqualTo(leaves ? (1, 1) : (0, 0)));
            }
        }

        [Test]
        public void ChargeThroughWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Charge Through"), "G", On(bear));
            var hand = game.Player(0).Hand.Count;
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        [Test]
        public void TitanicUltimatumIsFixed()
        {
            var game = new TestGame().Main();
            var early = game.Put(0, Creature(1, 1));
            game.Resolve(0, Real("Titanic Ultimatum"), "RRGGGWW");
            var late = game.Put(0, Creature(1, 1));
            Assert.That((Stats(early), Stats(late), late.HasKeyword(Keyword.Trample), early.HasKeyword(Keyword.Lifelink)), Is.EqualTo(((6, 6), (1, 1), false, true)));
        }

        [Test]
        public void GreenGoblinCountsEarlierDiscards()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Real("Green Goblin, Revenant"));
            game.Cast(0, Sorcery("Discard two cards."), "G");
            AnswerAll(game);
            var hand = game.Player(0).Hand.Count;
            game.Attack((goblin, At(1)));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void VishgrazSurvivesWithTheMites()
        {
            var game = new TestGame().Main();
            var vishgraz = game.Put(0, Real("Vishgraz, the Doomhive"));
            var second = game.Put(0, Creature(1, 1, "Toxic 1"));
            var (a, b) = (game.Put(1, Creature(2, 2)), game.Put(1, Creature(1, 1)));
            game.Attack((vishgraz, At(1)), (second, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(a.InstanceId, vishgraz.InstanceId), new BlockDeclaration(b.InstanceId, vishgraz.InstanceId) }));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((game.Player(1).PoisonCounters, vishgraz.Zone, Stats(vishgraz)), Is.EqualTo((1, ZoneType.Battlefield, (4, 4))));
        }
    }
}

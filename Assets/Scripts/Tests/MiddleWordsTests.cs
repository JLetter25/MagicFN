using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Wordings of the cards that are played now and then: keywords that a card gives to other spells and cards, the last chapter of a Saga,
    /// copies with exceptions, choices by chance, things that happen to each opponent's permanents, and passages that only mean something as
    /// a whole. With the official text of real cards.
    /// </summary>
    public sealed class MiddleWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Ping => MockDecks.Card("Ping", "{R}", "Instant", "Ping deals 1 damage to any target.");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "{T}: Add {C}.");
        private static CardDefinition Murder => MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Saga => MockDecks.Card("Short Tale", "{2}{W}", "Enchantment — Saga", "I, II — You gain 1 life.");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget On(CardInstance card) => TestGame.On(card);

        private static TestGame Start(int players = 4)
        {
            var game = new TestGame(players).Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static string FindError(TestGame game, int player, CardInstance spell, string option = null, params GameTarget[] targets) =>
            ActionRules.GetError(game.State, new CastSpell(player, spell.InstanceId, option: option, targets: targets));

        private static bool CanUse(TestGame game, int player, CardInstance card, string text = "") =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId && card.Effective.Activated.ElementAt(a.AbilityIndex).Text.Contains(text));

        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static void Add(TestGame game, CardInstance card, string counter, int count) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, counter, count);

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 60 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        // ---------------------------------------------------------------- Keywords given to spells

        [Test]
        public void HuntingVelociraptorGivesDinosaursProwl()
        {
            var game = Start();
            game.Put(0, Real("Hunting Velociraptor"));
            var attacker = game.Put(0, Creature("Runner", "{G}", 2, 2, "Dinosaur"));
            var rex = game.Put(0, Creature("Rex", "{7}{G}", 8, 8, "Dinosaur"), ZoneType.Hand);
            var bear = game.Put(0, Creature("Other", "{7}{G}", 8, 8), ZoneType.Hand);
            game.GiveMana(0, "CCR");
            Assert.That(FindError(game, 0, rex, "Prowl"), Is.Not.Null, "nothing has dealt combat damage yet");
            game.Fight(attacker, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "CCR");
            Assert.That(FindError(game, 0, bear, "Prowl"), Is.Not.Null);
            game.Submit(new CastSpell(0, rex.InstanceId, option: "Prowl"));
            game.PassAround();
            Assert.That(rex.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NotoriousThrongCountsDamageAndTakesATurnOnlyForItsProwlCost(bool isProwl)
        {
            var game = Start();
            var rogue = game.Put(0, Creature("Rogue", "{B}", 2, 2, "Rogue"));
            game.Fight(rogue, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var throng = game.Put(0, Real("Notorious Throng"), ZoneType.Hand);
            game.GiveMana(0, isProwl ? "CCCCCU" : "CCCU");
            game.Submit(new CastSpell(0, throng.InstanceId, option: isProwl ? "Prowl" : null));
            game.PassAround();
            Assert.That(game.Named(0, "Faerie Rogue").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(isProwl ? 0 : 1));
        }

        [Test]
        public void HatcherySliverCopiesOtherSlivers()
        {
            var game = Start();
            game.Put(0, Real("Hatchery Sliver"));
            var other = game.Put(0, Creature("Small Sliver", "{G}", 1, 1, "Sliver"), ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, other.InstanceId, option: "Replicate"));
            game.ResolveStack("2 times");
            Assert.That(game.Named(0, "Small Sliver").Count, Is.EqualTo(3));
        }

        [Test]
        public void AshlingGivesEvokeAndCopiesWhatWasSacrificed()
        {
            var game = Start();
            game.Put(0, Real("Ashling, the Limitless"));
            var big = game.Put(0, Creature("Big Element", "{6}{R}", 6, 6, "Elemental"), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Submit(new CastSpell(0, big.InstanceId, option: "Evoke"));
            game.PassAround();
            game.ResolveStack();
            Assert.That(big.Zone, Is.EqualTo(ZoneType.Graveyard));
            var copy = game.Named(0, "Big Element").Single();
            Assert.That(copy.IsToken && copy.HasKeyword(Keyword.Haste), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say("Don't");
            Assert.That(game.Named(0, "Big Element"), Is.Empty);
        }

        [Test]
        public void ElementalsFromElsewhereHaveNoEvoke()
        {
            var game = Start();
            game.Put(0, Real("Ashling, the Limitless"));
            var commander = game.Put(0, Creature("Big Element", "{6}{R}", 6, 6, "Elemental"), ZoneType.Command, true);
            game.GiveMana(0, "CCCC");
            Assert.That(FindError(game, 0, commander, "Evoke"), Is.Not.Null);
        }

        [Test]
        public void HerigastGivesCreaturesEmerge()
        {
            var game = Start();
            game.Put(0, Real("Herigast, Erupting Nullkite"));
            game.Put(0, Creature("Food", "{3}{G}", 1, 1));
            var next = game.Put(0, Creature("Next", "{5}{R}", 5, 5), ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.Submit(new CastSpell(0, next.InstanceId, option: "Emerge"));
            game.Say("Food", "Food");
            game.ResolveStack();
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase("Rock", true)]
        [TestCase("Red", true)]
        [TestCase("Green", false)]
        public void TannukGivesArtifactsAndRedCreaturesWarp(string name, bool has)
        {
            var game = Start();
            game.Put(0, Real("Tannuk, Steadfast Second"));
            var card = game.Put(0, name == "Rock" ? MockDecks.Card("Rock", "{7}", "Artifact", "") : Creature(name, name == "Red" ? "{6}{R}" : "{6}{G}", 5, 5), ZoneType.Hand);
            game.GiveMana(0, "CCR");
            Assert.That(FindError(game, 0, card, "Warp") == null, Is.EqualTo(has));
            if (!has) return;
            game.Submit(new CastSpell(0, card.InstanceId, option: "Warp"));
            game.PassAround();
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCCCCR");
            Assert.That(FindError(game, 0, card), Is.Null, "it may be cast from exile on a later turn");
        }

        [Test]
        public void GreenGoblinGivesMayhemOnlyToCardsDiscardedThisTurn()
        {
            var game = Start();
            var norman = game.Put(0, RealTwoFacedCards.Real("Norman Osborn"));
            game.GiveMana(0, "CUBR");
            game.Use(0, norman, "Transform");
            game.PassAround();
            Assert.That(norman.Name, Is.EqualTo("Green Goblin"));
            var old = game.Put(0, Creature("Old", "{3}{G}", 4, 4), ZoneType.Graveyard);
            game.Put(0, Creature("New", "{3}{G}", 4, 4), ZoneType.Hand);
            game.Resolve(0, MockDecks.Card("Loot", "{U}", "Sorcery", "Discard a card."), "U");
            game.ResolveStack();
            var fresh = game.Player(0).Graveyard.Single(c => c.Name == "New");
            game.GiveMana(0, "CG");
            Assert.That(FindError(game, 0, old, "Mayhem"), Is.Not.Null);
            game.Submit(new CastSpell(0, fresh.InstanceId, option: "Mayhem"));
            game.PassAround();
            Assert.That(fresh.Zone, Is.EqualTo(ZoneType.Battlefield), "it cost {2} less");
        }

        [TestCase(0)]
        [TestCase(1)]
        public void ReturnThePastGivesFlashbackOnlyInYourTurn(int active)
        {
            var game = Start();
            game.Put(0, Real("Return the Past"));
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            if (active == 1)
            {
                game.Main(1);
                game.Pass();
                while (game.State.DecisionPlayerId != 0) game.Pass();
            }
            game.GiveMana(0, "R");
            Assert.That(FindError(game, 0, bolt, "Flashback", At(1)) == null, Is.EqualTo(active == 0));
            if (active != 0) return;
            game.Submit(new CastSpell(0, bolt.InstanceId, option: "Flashback", targets: new[] { At(1) }));
            game.PassAround();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void ZinniaGivesOffspringAndCountsCreaturesWithBasePowerOne()
        {
            var game = Start();
            var zinnia = game.Put(0, Real("Zinnia, Valley's Voice"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(0, "CGCC");
            game.Submit(new CastSpell(0, bear.InstanceId, option: "Offspring"));
            game.PassAround();
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Select(c => c.Power).OrderBy(p => p), Is.EqualTo(new[] { 1, 2 }));
            Add(game, game.Named(0, "Bear").Single(c => c.IsToken), CounterType.PlusOnePlusOne, 1);
            Assert.That(zinnia.Power, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Abilities given to cards elsewhere

        [Test]
        public void SatoruGivesNinjutsuAndLooksOnce()
        {
            var game = Start();
            game.Put(0, Real("Satoru Umezawa"));
            var first = game.Put(0, Creature("First", "{G}", 1, 1));
            var second = game.Put(0, Creature("Second", "{G}", 1, 1));
            var big = game.Put(0, Creature("Big", "{8}{G}", 9, 9), ZoneType.Hand);
            var next = game.Put(0, Creature("Next", "{8}{G}", 8, 8), ZoneType.Hand);
            game.Attack((first, At(1)), (second, At(1)));
            game.ResolveStack();
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
            game.GiveMana(0, "CCUBCCUB");
            var before = game.Player(0).Library.Count();
            game.Use(0, big, "Ninjutsu");
            for (var i = 0; i < 30 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
            Assert.That(big.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(big.IsTapped, Is.True);
            Assert.That(game.Player(0).Library.Count(), Is.EqualTo(before - 1));
            game.Use(0, next, "Ninjutsu");
            for (var i = 0; i < 30 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
            Assert.That(game.Player(0).Library.Count(), Is.EqualTo(before - 1), "only once each turn");
        }

        [Test]
        public void DreamDevourerForetellsForLess()
        {
            var game = Start();
            var devourer = game.Put(0, Real("Dream Devourer"));
            var spell = game.Put(0, MockDecks.Card("Large Bolt", "{3}{R}", "Sorcery", "Large Bolt deals 5 damage to any target."), ZoneType.Hand);
            var own = game.Put(0, MockDecks.Card("Own Way", "{3}{R}", "Sorcery", "Own Way deals 5 damage to any target.\nForetell {R}"), ZoneType.Hand);
            Assert.That(own.Effective.Activated.Count(a => a.Text.Contains("Foretell")), Is.EqualTo(1));
            game.GiveMana(0, "CC");
            game.Use(0, spell, "Foretell");
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(devourer.Power, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CR");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId);
            game.Submit(new CastSpell(0, spell.InstanceId, option: cast.Option, targets: new[] { At(1) }));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [TestCase("Sliver Gravemother", "Sliver")]
        [TestCase("Graywater's Fixer", "Rogue")]
        public void CardsInTheGraveyardGetEncoreForTheirManaValue(string name, string type)
        {
            var game = Start();
            game.Put(0, Real(name));
            var card = game.Put(0, Creature("Again", "{2}{G}", 3, 3, type), ZoneType.Graveyard);
            var other = game.Put(0, Creature("Not", "{2}{G}", 3, 3), ZoneType.Graveyard);
            game.GiveMana(0, "CCC");
            Assert.That(other.Effective.Activated.Any(a => a.Text.Contains("Encore")), Is.False);
            game.Use(0, card, "Encore");
            game.PassAround();
            Assert.That(game.Named(0, "Again").Count, Is.EqualTo(3), "one for each opponent");
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void AminatouGivesEnchantmentsMiracle()
        {
            var game = Start();
            game.Put(0, Real("Aminatou, Veil Piercer"));
            game.Main(3);
            var glow = game.PutOnTop(0, MockDecks.Card("Costly Glow", "{4}{W}{W}", "Enchantment", ""));
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("graveyard", "graveyard");
            game.AdvanceTo(TurnStep.Draw, 0);
            game.GiveMana(0, "WW");
            game.Say("Reveal");
            game.ResolveStack("Cast");
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
            Assert.That(glow.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TimelineCullerCanBeWarpedFromTheGraveyard()
        {
            var game = Start();
            var culler = game.Put(0, Real("Timeline Culler"), ZoneType.Graveyard);
            game.GiveMana(0, "BB");
            Assert.That(FindError(game, 0, culler, "Normally"), Is.Not.Null, "only with warp");
            game.Submit(new CastSpell(0, culler.InstanceId, option: LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == culler.InstanceId).Option));
            game.PassAround();
            Assert.That(culler.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(culler.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [TestCase(4)]
        [TestCase(3)]
        public void SqueeNeedsFourOtherCards(int others)
        {
            var game = Start();
            var squee = game.Put(0, Real("Squee, Dubious Monarch"), ZoneType.Graveyard);
            for (var i = 0; i < others; i++) game.Put(0, Bolt, ZoneType.Graveyard);
            game.GiveMana(0, "CCCR");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().FirstOrDefault(a => a.CardId == squee.InstanceId);
            Assert.That(action != null, Is.EqualTo(others == 4));
            if (action == null) return;
            game.Submit(action);
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.PassAround();
            Assert.That(squee.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).Graveyard, Is.Empty);
        }

        // ---------------------------------------------------------------- Sagas

        [Test]
        public void NarciCountsTheManaValueOfTheSagaThatEnds()
        {
            var game = Start();
            game.Put(0, Real("Narci, Fable Singer"));
            game.Resolve(0, Saga, "CCW");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "the first chapter is not the final one");
            var life = game.Player(0).Life;
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(game.Player(3).Life, Is.EqualTo(37));
            Assert.That(game.Player(0).Life, Is.EqualTo(life + 4));
        }

        [Test]
        public void TomBombadilFindsTheNextSaga()
        {
            var game = Start();
            var tom = game.Put(0, Real("Tom Bombadil"));
            var saga = game.Resolve(0, Saga, "CCW");
            game.ResolveStack();
            Assert.That(tom.HasKeyword(Keyword.Hexproof), Is.False);
            game.PutOnTop(0, MockDecks.Card("Next Tale", "{2}{W}", "Enchantment — Saga", "I, II, III — You gain 1 life."));
            game.PutOnTop(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            Assert.That(saga.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Named(0, "Next Tale").Count, Is.EqualTo(1));
        }

        [TestCase(4)]
        [TestCase(3)]
        public void TomBombadilIsSafeWithFourLoreCounters(int lore)
        {
            var game = Start();
            var tom = game.Put(0, Real("Tom Bombadil"));
            var tale = game.Put(0, MockDecks.Card("Long Tale", "{2}{W}", "Enchantment — Saga", "I, II, III, IV, V, VI — You gain 1 life."));
            Add(game, tale, "lore", lore - tale.GetCounters("lore"));
            Assert.That(tom.HasKeyword(Keyword.Hexproof) && tom.HasKeyword(Keyword.Indestructible), Is.EqualTo(lore == 4));
        }

        [Test]
        public void HistoriansBoonMakesAnAngelAtTheEndOfASaga()
        {
            var game = Start();
            game.Resolve(0, Real("Historian's Boon"), "CCCW");
            game.ResolveStack();
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(1));
            game.Resolve(0, Saga, "CCW");
            Finish(game);
            Assert.That((game.Named(0, "Soldier").Count, game.Named(0, "Angel").Count), Is.EqualTo((2, 0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That((game.Named(0, "Soldier").Count, game.Named(0, "Angel").Count), Is.EqualTo((2, 1)));
        }

        // ---------------------------------------------------------------- Damage

        [Test]
        public void ScreamingNemesisStopsAPlayerFromGainingLife()
        {
            var game = Start();
            var nemesis = game.Put(0, Real("Screaming Nemesis"));
            game.Resolve(0, Ping, "R", On(nemesis));
            game.ResolveStack("P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            var gain = MockDecks.Card("Gain", "{W}", "Sorcery", "Each player gains 5 life.");
            game.Resolve(0, gain, "W");
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((39, 45)));
            game.Main(2);
            game.Resolve(2, gain, "W");
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((39, 50)));
        }

        [Test]
        public void ScreamingNemesisCannotHurtItself()
        {
            var game = Start();
            var nemesis = game.Put(0, Real("Screaming Nemesis"));
            game.Resolve(0, Ping, "R", On(nemesis));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Nemesis")), Is.False);
        }

        [TestCase("Ping", 37)]
        [TestCase("Bolt", 37)]
        public void GhyrsonStarnAddsTwoToExactlyOne(string name, int life)
        {
            var game = Start();
            game.Put(0, Real("Ghyrson Starn, Kelermorph"));
            game.Resolve(0, name == "Ping" ? Ping : Bolt, "R", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [Test]
        public void GhyrsonStarnAlsoAddsDamageToCreaturesButNotForHimself()
        {
            var game = Start();
            var starn = game.Put(0, Real("Ghyrson Starn, Kelermorph"));
            var wall = game.Put(1, Creature("Wall", "{G}", 0, 9));
            game.Resolve(0, Ping, "R", On(wall));
            game.ResolveStack();
            Assert.That(wall.DamageMarked, Is.EqualTo(3));
            game.Resolve(0, MockDecks.Card("Wave", "{R}", "Sorcery", "Wave deals 1 damage to each opponent."), "R");
            game.ResolveStack();
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 37, 37 }));
            Assert.That(starn.DamageMarked, Is.Zero);
        }

        [Test]
        public void GattaAndLuzzuTurnDamageIntoCounters()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Gatta and Luzzu"), "CCW");
            game.ResolveStack("Bear");
            game.Resolve(0, Bolt, "R", On(bear));
            Assert.That((bear.DamageMarked, Counters(bear)), Is.EqualTo((0, 3)));
            game.Main(1);
            game.Resolve(1, Ping, "R", On(bear));
            Assert.That((bear.DamageMarked, Counters(bear)), Is.EqualTo((1, 3)));
        }

        [TestCase(5, true)]
        [TestCase(2, false)]
        public void RithNeedsExcessDamage(int damage, bool isMade)
        {
            var game = Start();
            game.Put(0, Real("Rith, Liberated Primeval"));
            var theirs = game.Put(1, TestGame.Bear);
            game.Resolve(0, MockDecks.Card("Blast", "{R}", "Instant", $"Blast deals {damage} damage to any target."), "R", On(theirs));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Dragon").Count, Is.EqualTo(isMade ? 1 : 0));
        }

        [Test]
        public void ShelobTurnsWhatHerSpidersKilledIntoFood()
        {
            var game = Start();
            game.Put(0, Real("Shelob, Child of Ungoliant"));
            var spider = game.Put(0, Creature("Spider", "{G}", 1, 1, "Spider"));
            var theirs = game.Put(1, Creature("Prey", "{4}{G}", 4, 4));
            game.Resolve(0, MockDecks.Card("Bite", "{G}", "Sorcery", "Target creature you control deals damage equal to its power to target creature you don't control."), "G", On(spider), On(theirs));
            game.ResolveStack();
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard), "other Spiders have deathtouch");
            var food = game.Named(0, "Prey").Single();
            Assert.That((food.IsCreature, food.Effective.HasType("Artifact"), food.Effective.HasType("Food")), Is.EqualTo((false, true, true)));
            game.GiveMana(0, "CC");
            game.Use(0, food, "gain 3 life");
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void SarkhansUnsealingLooksAtThePowerOfTheSpell()
        {
            var game = Start();
            game.Put(0, Real("Sarkhan's Unsealing"));
            var wall = game.Put(1, Creature("Wall", "{G}", 0, 9));
            var own = game.Put(0, Creature("Own", "{G}", 0, 9));
            game.Cast(0, Creature("Three", "{G}", 3, 3), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            game.Cast(0, Creature("Five", "{G}", 5, 5), "G");
            game.ResolveStack("P2");
            Assert.That(game.Player(2).Life, Is.EqualTo(36));
            game.Cast(0, Creature("Eight", "{G}", 8, 8), "G");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life, wall.DamageMarked, own.DamageMarked), Is.EqualTo((36, 32, 4, 0)));
        }

        [TestCase("Warrior", 1)]
        [TestCase("Bear", 0)]
        public void MindbladeRenderNeedsAWarrior(string type, int cards)
        {
            var game = Start();
            game.Put(0, Real("Mindblade Render"));
            var attacker = game.Put(0, Creature("Attacker", "{G}", 2, 2, type));
            game.Fight(attacker, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count(), game.Player(0).Life), Is.EqualTo((cards, 40 - cards)));
        }

        // ---------------------------------------------------------------- Renown, flanking and other counters

        [Test]
        public void AragornGivesRenownOnlyWhileTheyAttack()
        {
            var game = Start();
            game.Put(0, Real("Aragorn, Hornburg Hero"));
            var bear = game.Put(0, TestGame.Bear);
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That((Counters(bear), bear.IsRenowned), Is.EqualTo((1, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That(Counters(bear), Is.EqualTo(2), "it is doubled, and renown is only once");
        }

        [Test]
        public void FlankingWeakensABlockerWithoutIt()
        {
            var game = Start();
            var knight = game.Put(0, MockDecks.Card("Rider", "{1}{R}", "Creature — Human Knight", "Flanking", 2, 2));
            var first = game.Put(1, Creature("First", "{G}", 3, 3));
            var second = game.Put(1, MockDecks.Card("Other Rider", "{1}{R}", "Creature — Human Knight", "Flanking", 2, 5));
            game.Fight(knight, At(1), first, second);
            game.ResolveStack();
            Assert.That((first.Power, first.Toughness, second.Power, second.Toughness), Is.EqualTo((2, 2, 2, 5)));
        }

        [Test]
        public void PoisonousGivesThatManyCountersHoweverMuchDamageItIs()
        {
            var game = Start();
            var snake = game.Put(0, MockDecks.Card("Snake", "{1}{G}", "Creature — Snake", "Poisonous 2", 1, 1));
            game.Fight(snake, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That((game.Player(1).PoisonCounters, game.Player(1).Life), Is.EqualTo((2, 39)));
        }

        [Test]
        public void MarcusEitherDrawsOrPutsACounter()
        {
            var game = Start();
            game.Put(0, Real("Marcus, Mutant Mayor"));
            var bear = game.Put(0, TestGame.Bear);
            var grown = game.Put(0, Creature("Grown", "{G}", 1, 1));
            Add(game, grown, CounterType.PlusOnePlusOne, 1);
            game.Attack((bear, At(1)), (grown, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That((Counters(bear), Counters(grown), game.Player(0).Hand.Count()), Is.EqualTo((1, 1, 1)));
        }

        [Test]
        public void ObNixilisWantsExactlyOneLife()
        {
            var game = Start();
            var nixilis = game.Put(0, Real("Ob Nixilis, Captive Kingpin"));
            game.Resolve(0, Bolt, "R", At(1));
            game.ResolveStack();
            Assert.That(Counters(nixilis), Is.Zero);
            var small = new[] { game.Put(0, Creature("Small", "{G}", 1, 1)), game.Put(0, Creature("Small", "{G}", 1, 1)) };
            game.Attack((small[0], At(1)), (small[1], At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That((game.Player(1).Life, Counters(nixilis)), Is.EqualTo((35, 0)), "it lost 2 life at once");
            game.PutOnTop(0, Rock);
            game.Resolve(0, MockDecks.Card("Drain", "{B}", "Sorcery", "Each opponent loses 1 life."), "B");
            game.ResolveStack();
            Assert.That(Counters(nixilis), Is.EqualTo(1), "one time for all of them");
            var rock = game.Player(0).Exile.Single(c => c.Name == "Rock");
            game.GiveMana(0, "CC");
            Assert.That(FindError(game, 0, rock), Is.Null);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CC");
            Assert.That(FindError(game, 0, rock), Is.Not.Null, "it was only until the next end step");
        }

        [Test]
        public void FontOfAgoniesCountsLifeThatWasPaid()
        {
            var game = Start();
            var font = game.Put(0, Real("Font of Agonies"));
            var drinker = game.Put(0, MockDecks.Card("Payer", "{2}", "Artifact", "Pay 2 life: You gain 1 life."));
            game.Use(0, drinker, "Pay 2");
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Hurt", "{B}", "Sorcery", "You lose 3 life."), "B");
            game.ResolveStack();
            Assert.That(font.GetCounters("blood"), Is.EqualTo(2));
            game.Use(0, drinker, "Pay 2");
            game.ResolveStack();
            var theirs = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "CB");
            game.Use(0, font, "Destroy", On(theirs));
            game.ResolveStack();
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(font.GetCounters("blood"), Is.Zero);
        }

        [Test]
        public void LostInTheMazeStunOnlyOpponentsCreatures()
        {
            var game = Start();
            var own = game.Put(0, TestGame.Bear);
            var theirs = game.Put(1, TestGame.Bear);
            var maze = game.Put(0, Real("Lost in the Maze"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, maze.InstanceId, x: 2));
            game.PassAround();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That((own.IsTapped, theirs.IsTapped), Is.EqualTo((true, true)));
            Assert.That((own.GetCounters("stun"), theirs.GetCounters("stun")), Is.EqualTo((0, 1)));
            Assert.That((own.HasKeyword(Keyword.Hexproof), theirs.HasKeyword(Keyword.Hexproof)), Is.EqualTo((true, false)));
        }

        [Test]
        public void ArwenSharesHerCounters()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var arwen = game.Resolve(0, Real("Arwen, Mortal Queen"), "CGW");
            Assert.That(arwen.HasKeyword(Keyword.Indestructible), Is.True);
            game.GiveMana(0, "C");
            game.Use(0, arwen, "Remove", On(bear));
            game.ResolveStack();
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((3, true, true)));
            Assert.That((arwen.Power, arwen.HasKeyword(Keyword.Lifelink), arwen.HasKeyword(Keyword.Indestructible)), Is.EqualTo((3, true, false)));
        }

        [Test]
        public void MazemindTomeGivesLifeAtTheFourthPage()
        {
            var game = Start();
            var tome = game.Put(0, Real("Mazemind Tome"));
            Add(game, tome, "page", 3);
            game.ResolveStack();
            Assert.That(tome.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "CC");
            game.Use(0, tome, "Draw");
            game.ResolveStack();
            Assert.That((tome.Zone, game.Player(0).Life, game.Player(0).Hand.Count()), Is.EqualTo((ZoneType.Exile, 44, 1)));
        }

        [Test]
        public void TheMillenniumCalendarCountsWhatUntaps()
        {
            var game = Start();
            var calendar = game.Put(0, Real("The Millennium Calendar"));
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Forest).IsTapped = true;
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(calendar.GetCounters("time"), Is.EqualTo(3));
            Add(game, calendar, "time", 997);
            game.PassAround();
            game.ResolveStack();
            Assert.That(calendar.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.State.LivingPlayers.Select(p => p.PlayerId), Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void TrenzaloreClocktowerNeedsTwelveCountersAndATimeLord()
        {
            var game = Start();
            var tower = game.Put(0, Real("Trenzalore Clocktower"));
            Add(game, tower, "time", 12);
            for (var i = 0; i < 3; i++) game.Put(0, Bolt, ZoneType.Graveyard);
            game.GiveMana(0, "CU");
            Assert.That(CanUse(game, 0, tower, "draw seven"), Is.False);
            game.Put(0, Creature("Doctor", "{U}", 1, 1, "Time Lord Doctor"));
            game.Use(0, tower, "draw seven");
            game.ResolveStack();
            Assert.That((tower.Zone, game.Player(0).Hand.Count(), game.Player(0).Graveyard.Count()), Is.EqualTo((ZoneType.Exile, 7, 0)));
        }

        // ---------------------------------------------------------------- Copies with exceptions, and tokens

        [Test]
        public void WillOfTheTemurMakesADragon()
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            var will = game.Put(0, Real("Will of the Temur"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCU");
            game.Submit(new CastSpell(0, will.InstanceId));
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Say(game.State.PendingChoice.Type == ChoiceType.Mode ? "Create" : "Rock");
            game.ResolveStack();
            var dragon = game.Named(0, "Rock").Single();
            Assert.That((dragon.Power, dragon.HasKeyword(Keyword.Flying), dragon.Effective.HasType("Artifact"), dragon.Effective.HasType("Dragon")), Is.EqualTo((4, true, true, true)));
            Assert.That(rock.IsCreature, Is.False);
            Assert.That(CanUse(game, 0, dragon) || dragon.Effective.ManaOptions.Count > 0, Is.True);
        }

        [TestCase(3)]
        [TestCase(2)]
        public void FracturedIdentityGivesACopyToEverybodyElse(int players)
        {
            var game = Start(players);
            var theirs = game.Put(1, Creature("Prize", "{4}{G}", 5, 5));
            game.Resolve(0, Real("Fractured Identity"), "CCCWU", On(theirs));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(Enumerable.Range(0, players).Select(i => game.Named(i, "Prize").Count), Is.EqualTo(Enumerable.Range(0, players).Select(i => i == 1 ? 0 : 1)));
        }

        [Test]
        public void KariZevBringsRagavanForOneCombat()
        {
            var game = Start();
            var kari = game.Put(0, Real("Kari Zev, Skyship Raider"));
            game.Attack((kari, At(1)));
            game.ResolveStack("P1");
            var monkey = game.Named(0, "Ragavan").Single();
            Assert.That((monkey.IsTapped, monkey.Power, monkey.Effective.HasType("Legendary"), monkey.Effective.HasType("Monkey")), Is.EqualTo((true, 2, true, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That(game.Named(0, "Ragavan"), Is.Empty);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void ScionOfTheUrDragonIsTheDragonUntilTheEndOfTheTurn()
        {
            var game = Start();
            var scion = game.Put(0, Real("Scion of the Ur-Dragon"));
            game.PutOnTop(0, Creature("Large Dragon", "{8}{R}", 9, 9, "Dragon"));
            game.GiveMana(0, "CC");
            game.Use(0, scion, "Search");
            game.ResolveStack("Large Dragon");
            Assert.That((scion.Name, scion.Power), Is.EqualTo(("Large Dragon", 9)));
            Assert.That(game.Player(0).Graveyard.Count(c => c.Name == "Large Dragon"), Is.EqualTo(1));
            game.Main(1);
            Assert.That((scion.Name, scion.Power), Is.EqualTo(("Scion of the Ur-Dragon", 4)));
        }

        [Test]
        public void BrenardMakesFoodOfTheDead()
        {
            var game = Start();
            game.Put(0, Real("Brenard, Ginger Sculptor"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Murder, "B", On(bear));
            game.ResolveStack("Yes");
            var food = game.Named(0, "Bear").Single();
            Assert.That((food.IsToken, food.Power, food.Toughness, food.HasKeyword(Keyword.Trample)), Is.EqualTo((true, 3, 3, true)));
            Assert.That(food.Effective.HasType("Golem") && food.Effective.HasType("Bear") && food.Effective.HasType("Artifact"), Is.True);
            food.SummoningSickness = false;
            game.GiveMana(0, "CC");
            game.Use(0, food, "gain 3 life");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            Assert.That(game.Named(0, "Bear"), Is.Empty, "it was a token, so there is no second one");
        }

        [Test]
        public void EsotericDuplicatorCopiesTheArtifactLater()
        {
            var game = Start();
            game.Put(0, Real("Esoteric Duplicator"));
            var rock = game.Put(0, Rock);
            var altar = game.Put(0, MockDecks.Card("Altar", "{2}", "Enchantment", "Sacrifice an artifact: You gain 1 life."));
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, altar.InstanceId, 0));
            game.Say("Rock");
            game.ResolveStack("Pay {2}");
            Assert.That(game.Named(0, "Rock"), Is.Empty);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Rock").Single().IsToken, Is.True);
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SatyaKeepsTheTokenForItsManaValueInEnergy(bool pays)
        {
            var game = Start();
            var satya = game.Put(0, Real("Satya, Aetherflux Genius"));
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((satya, At(1)));
            game.Say("Bear");
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            var token = game.Named(0, "Bear").Single(c => c.IsToken);
            Assert.That(token.IsTapped, Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            game.Say(pays ? "Pay" : "Don't");
            game.ResolveStack();
            Assert.That(token.Zone == ZoneType.Battlefield, Is.EqualTo(pays));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SpiritsOfKohAndOthersDoNotMeetInCombat()
        {
            var game = Start();
            var land = game.Put(0, Real("Realm of Koh"));
            game.GiveMana(0, "CCCB");
            game.Use(0, land, "Create");
            game.ResolveStack();
            var token = game.Named(0, "Spirit").Single();
            token.SummoningSickness = false;
            var bear = game.Put(1, TestGame.Bear);
            var spirit = game.Put(1, Creature("Ghost", "{W}", 1, 1, "Spirit"));
            game.Attack((token, At(1)));
            game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            Assert.That(game.Engine.SubmitAction(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, token.InstanceId))).IsAccepted, Is.False);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(spirit.InstanceId, token.InstanceId)));
        }

        [Test]
        public void KitesailLarcenistTurnsThingsIntoTreasureWhileItIsThere()
        {
            var game = Start();
            var theirs = game.Put(1, Creature("Prize", "{4}{G}", 5, 5));
            var thief = game.Cast(0, Real("Kitesail Larcenist"), "CCU");
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Say(game.Options.Any(o => o.Contains("Prize")) ? "Prize" : "No target");
            game.ResolveStack();
            Assert.That((theirs.IsCreature, theirs.Effective.HasType("Treasure"), theirs.Effective.HasType("Artifact")), Is.EqualTo((false, true, true)));
            Assert.That(theirs.ControllerId, Is.EqualTo(1));
            game.Resolve(0, Murder, "B", On(thief));
            Assert.That((theirs.IsCreature, theirs.Effective.HasType("Treasure")), Is.EqualTo((true, false)));
        }

        [Test]
        public void CyberConversionHidesNothingAndMakesACyberman()
        {
            var game = Start();
            var theirs = game.Put(1, Creature("Large", "{4}{G}", 5, 5));
            game.Resolve(0, Real("Cyber Conversion"), "UU", On(theirs));
            Assert.That((theirs.Power, theirs.Toughness, theirs.Effective.HasType("Cyberman"), theirs.Effective.HasType("Artifact"), theirs.Effective.HasType("Bear")), Is.EqualTo((2, 2, true, true, false)));
        }

        // ---------------------------------------------------------------- For each opponent, each player, and choices of others

        [TestCase("CCCCCCC", true)]
        [TestCase("CCRRRRR", false)]
        public void DesecrateRealityNeedsColorlessManaForAdamant(string mana, bool returns)
        {
            var game = Start();
            var even = game.Put(1, TestGame.Bear);
            var odd = game.Put(2, Creature("Odd", "{G}", 1, 1));
            var back = game.Put(0, Creature("Back", "{2}{G}", 3, 3), ZoneType.Graveyard);
            var spell = game.Put(0, Real("Desecrate Reality"), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, spell.InstanceId));
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
            {
                Assert.That(game.Options.Any(o => o.Contains("Odd")), Is.False);
                game.Choose(0);
            }
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((even.Zone, odd.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            Assert.That(back.Zone, Is.EqualTo(returns ? ZoneType.Battlefield : ZoneType.Graveyard));
        }

        [TestCase("Silence", "Silence", "Silence", 36, 36)]
        [TestCase("Snitch", "Snitch", "Snitch", 32, 32)]
        [TestCase("Silence", "Snitch", "Snitch", 28, 40)]
        public void PrisonersDilemmaPunishes(string one, string two, string three, int firstLife, int secondLife)
        {
            var game = Start();
            game.Cast(0, Real("Prisoner's Dilemma"), "CCCRR");
            game.ResolveStack();
            foreach (var answer in new[] { one, two, three })
            {
                var index = game.Options.FindIndex(o => o.ToLowerInvariant().Contains(answer.ToLowerInvariant()));
                Assert.That(index, Is.Not.Negative, string.Join(" | ", game.Options));
                game.Choose(index);
            }
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((firstLife, secondLife)));
        }

        [TestCase(4)]
        [TestCase(3)]
        public void FeveredVisionsHurtsFullHands(int cards)
        {
            var game = Start();
            game.Put(0, Real("Fevered Visions"));
            game.Main(1);
            for (var i = 0; i < cards - 1; i++) game.Put(1, Bolt, ZoneType.Hand);
            var before = game.Player(1).Hand.Count();
            for (; before > cards - 1; before--) game.Engine.MoveCard(game.Player(1).Hand.First(), ZoneType.Exile);
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That(game.Player(1).Hand.Count(), Is.EqualTo(cards));
            Assert.That(game.Player(1).Life, Is.EqualTo(cards == 4 ? 38 : 40));
        }

        [Test]
        public void TheSecondDoctorProtectsAgainstThoseWhoDraw()
        {
            var game = Start();
            game.Put(0, Real("The Second Doctor"));
            var first = game.Put(1, TestGame.Bear);
            var second = game.Put(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say(game.State.PendingChoice.PlayerId == 1 ? "Draw" : "Don't");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(game.Engine.SubmitAction(new DeclareAttackers(1, new AttackDeclaration(first.InstanceId, At(0)))).IsAccepted, Is.False);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(first.InstanceId, At(2))));
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            game.Submit(new DeclareAttackers(2, new AttackDeclaration(second.InstanceId, At(0))));
        }

        [Test]
        public void OlorinsSearingLightExilesTheStrongest()
        {
            var game = Start();
            var strong = game.Put(1, Creature("Strong", "{G}", 5, 5));
            var weak = game.Put(1, Creature("Weak", "{G}", 1, 1));
            game.Put(0, Bolt, ZoneType.Graveyard);
            game.Put(0, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Olórin's Searing Light"), "CCRW");
            game.ResolveStack();
            Assert.That((strong.Zone, weak.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((35, 40)));
        }

        [Test]
        public void MakeAnExampleLetsYouChooseThePile()
        {
            var game = Start(2);
            var one = game.Put(1, Creature("One", "{G}", 1, 1));
            var two = game.Put(1, Creature("Two", "{G}", 2, 2));
            game.Cast(0, Real("Make an Example"), "CCCB");
            game.ResolveStack();
            var askedOwner = false;
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
            {
                askedOwner |= game.State.PendingChoice.PlayerId == 1;
                game.Choose(0);
                game.ResolveStack();
            }
            Assert.That(askedOwner, Is.True);
            Assert.That(new[] { one, two }.Count(c => c.Zone == ZoneType.Graveyard), Is.LessThan(3));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KillingWaveTakesLifeOrCreatures(bool pays)
        {
            var game = Start(2);
            var one = game.Put(1, TestGame.Bear);
            var spell = game.Put(0, Real("Killing Wave"), ZoneType.Hand);
            game.GiveMana(0, "CCCB");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say(pays ? "Pay" : "Sacrifice");
            game.ResolveStack();
            Assert.That((one.Zone == ZoneType.Battlefield, game.Player(1).Life), Is.EqualTo((pays, pays ? 37 : 40)));
        }

        [Test]
        public void DisorientingChoiceSearchesForThoseThatStay()
        {
            var game = Start(3);
            var stays = game.Put(1, Rock);
            var goes = game.Put(2, Rock);
            var spell = game.Put(0, Real("Disorienting Choice"), ZoneType.Hand);
            game.GiveMana(0, "CCCG");
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Say("Rock", "Rock");
            game.ResolveStack();
            game.Say("Keep", "Exile");
            game.Say("Forest");
            game.ResolveStack();
            Assert.That((stays.Zone, goes.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            Assert.That(game.Named(0, "Forest").Count, Is.EqualTo(1));
            Assert.That(game.Named(0, "Forest").Single().IsTapped, Is.True);
        }

        [Test]
        public void BronzebeakForagersSendsThemToTheGraveyardForLife()
        {
            var game = Start(3);
            var one = game.Put(1, Creature("One", "{2}{G}", 1, 1));
            var two = game.Put(2, Creature("Two", "{G}", 1, 1));
            var dino = game.Cast(0, Real("Bronzebeak Foragers"), "CCCW");
            game.ResolveStack();
            game.Say("One", "Two");
            game.ResolveStack();
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "CCCW");
            var index = dino.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("graveyard"));
            game.Submit(new ActivateAbility(0, dino.InstanceId, index, new[] { On(one) }, x: 3));
            game.ResolveStack();
            Assert.That((one.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 43)));
            game.Resolve(0, Murder, "B", On(dino));
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void ChaosDefilerDestroysOneOfThoseYouChose()
        {
            var game = Start(3);
            var one = game.Put(1, TestGame.Bear);
            var two = game.Put(2, TestGame.Bear);
            game.Cast(0, Real("Chaos Defiler"), "CCCBR");
            game.ResolveStack();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That(new[] { one, two }.Count(c => c.Zone == ZoneType.Graveyard), Is.EqualTo(1));
        }

        [Test]
        public void KynaiosAndTiroRewardThoseWithoutALand()
        {
            var game = Start(3);
            game.Put(0, Real("Kynaios and Tiro of Meletis"));
            game.Put(1, TestGame.Forest, ZoneType.Hand);
            game.Put(2, TestGame.Forest, ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say(game.State.PendingChoice.PlayerId == 1 ? "Forest" : "None");
            game.ResolveStack();
            Assert.That((game.Named(1, "Forest").Count, game.Player(1).Hand.Count()), Is.EqualTo((1, 0)));
            Assert.That((game.Named(2, "Forest").Count, game.Player(2).Hand.Count()), Is.EqualTo((0, 2)));
        }

        [Test]
        public void ImposingGrandeurCountsTheCommanderInTheCommandZone()
        {
            var game = Start(2);
            game.Put(0, Creature("Boss", "{4}{G}", 5, 5), ZoneType.Command, true);
            game.Put(1, Creature("Small Boss", "{1}{G}", 5, 5), ZoneType.Command, true);
            game.Cast(0, Real("Imposing Grandeur"), "CCCCR");
            game.ResolveStack();
            for (var i = 0; i < 2 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count(), game.Player(1).Hand.Count()), Is.EqualTo((5, 2)));
        }

        [Test]
        public void HotPursuitGoadsWhileItIsThereAndWaitsForLosers()
        {
            var game = Start();
            var theirs = game.Put(1, TestGame.Bear);
            var pursuit = game.Cast(0, Real("Hot Pursuit"), "CR");
            game.ResolveStack();
            Assert.That(theirs.HasKeyword(Keyword.Menace) && theirs.HasKeyword(Keyword.CannotBlock), Is.True);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(game.Engine.SubmitAction(new DeclareAttackers(1)).IsAccepted, Is.False, "it is goaded");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(theirs.InstanceId, At(2))));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.ResolveStack();
            Assert.That(theirs.ControllerId, Is.EqualTo(1));
            Assert.That(pursuit.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RamsesWinsWhenAnAssassinDefeatedSomebody()
        {
            var game = Start();
            game.Put(0, Real("Ramses, Assassin Lord"));
            var assassin = game.Put(0, Creature("Killer", "{B}", 2, 2, "Assassin"));
            ((IGameEffects)game.Engine).ChangeLife(1, -38);
            game.Fight(assassin, At(1));
            for (var i = 0; i < 40 && !game.State.IsGameOver; i++) game.Pass();
            Assert.That(game.State.IsGameOver, Is.True);
            Assert.That(game.State.WinnerId, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- Passages that only mean something as a whole

        [TestCase(2, false)]
        [TestCase(5, true)]
        public void TransmuteArtifactAsksForTheDifference(int value, bool mustPay)
        {
            var game = Start();
            game.Put(0, Rock);
            game.PutOnTop(0, MockDecks.Card("Found", $"{{{value}}}", "Artifact", ""));
            game.Cast(0, Real("Transmute Artifact"), "UU");
            game.GiveMana(0, mustPay ? "CCC" : "");
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Say(new[] { "Found", "Pay" }.FirstOrDefault(w => game.Options.Any(o => o.Contains(w))) ?? game.Options[0]);
            game.ResolveStack();
            Assert.That(game.Named(0, "Found").Count, Is.EqualTo(1));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void TransmuteArtifactPutsItIntoTheGraveyardWithoutTheMana()
        {
            var game = Start();
            game.Put(0, Rock);
            game.PutOnTop(0, MockDecks.Card("Found", "{5}", "Artifact", ""));
            game.Cast(0, Real("Transmute Artifact"), "UU");
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Say(game.Options.Any(o => o.Contains("Found")) ? "Found" : game.Options.Last());
            game.ResolveStack();
            Assert.That(game.Player(0).Graveyard.Any(c => c.Name == "Found"), Is.True);
        }

        [Test]
        public void MnemonicDelugeCastsThreeCopies()
        {
            var game = Start();
            var bolt = game.Put(1, Bolt, ZoneType.Graveyard);
            var deluge = game.Resolve(0, Real("Mnemonic Deluge"), "CCCCCCUUU", On(bolt));
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Say(game.Options.Any(o => o.Contains("P1")) ? "P1" : game.Options[0]);
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(31));
            Assert.That((bolt.Zone, deluge.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void RetetherAttachesAurasToCreaturesOnly()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, Glow);
            var aura = game.Put(0, MockDecks.Card("Might", "{G}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +2/+2."), ZoneType.Graveyard);
            var other = game.Put(0, MockDecks.Card("Wild Growth", "{G}", "Enchantment — Aura", "Enchant land\nEnchanted land has \"{T}: Add {G}.\""), ZoneType.Graveyard);
            game.Put(0, TestGame.Forest);
            game.Cast(0, Real("Retether"), "CCCW");
            game.ResolveStack();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Say("Bear");
            Assert.That((aura.AttachedToId.Value, bear.Power), Is.EqualTo((bear.InstanceId, 4)));
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void MoonmistTurnsHumansAndPreventsDamage()
        {
            var game = Start();
            var human = game.Put(0, TestCards.TwoFaced("transform", Creature("Villager", "{G}", 1, 1, "Human Werewolf"), Creature("Howler", "", 4, 4, "Werewolf")));
            var bear = game.Put(1, TestGame.Bear);
            game.Main(1);
            var mist = game.Put(0, Real("Moonmist"), ZoneType.Hand);
            game.Attack((bear, At(0)));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "CG");
            game.Submit(new CastSpell(0, mist.InstanceId));
            game.ResolveStack();
            Assert.That(human.Name, Is.EqualTo("Howler"));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void ManaDrawnFromStorageCounters()
        {
            var game = Start();
            var land = game.Put(0, Real("Mage-Ring Network"));
            Add(game, land, "storage", 4);
            var index = land.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("any number"));
            game.Submit(new ActivateAbility(0, land.InstanceId, index, x: 3));
            Assert.That((game.Player(0).ManaPool.Total, land.GetCounters("storage")), Is.EqualTo((3, 1)));
        }

        [TestCase("Artifact")]
        [TestCase("Creature")]
        public void TurnaboutTapsOrUntaps(string type)
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            var bear = game.Put(1, TestGame.Bear);
            bear.IsTapped = type == "Creature";
            var spell = game.Put(0, Real("Turnabout"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(1) }));
            game.ResolveStack();
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++)
            {
                game.Say(game.Options.FirstOrDefault(o => o.IndexOf(type, System.StringComparison.OrdinalIgnoreCase) >= 0 && (type != "Creature" || !o.StartsWith("Tap"))) ?? game.Options.First(o => o.StartsWith(type == "Creature" ? "Untap" : "Tap")));
            }
            Assert.That((rock.IsTapped, bear.IsTapped), Is.EqualTo((type == "Artifact", false)));
        }

        [Test]
        public void OmnathDoesSomethingElseEachTime()
        {
            var game = Start();
            game.Put(0, Real("Omnath, Locus of Creation"));
            void Land()
            {
                game.Engine.MoveCard(game.Put(0, TestGame.Forest, ZoneType.Hand), ZoneType.Battlefield);
                game.PassAround();
                game.ResolveStack();
            }
            Land();
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
            Land();
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((44, 4)));
            Land();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((44, 36)));
        }

        [Test]
        public void CosmicInterventionBringsThemBack()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Cosmic Intervention"), "CCCW");
            game.Resolve(0, Murder, "B", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GilraenReturnsItNowOrStrongerLater(bool now)
        {
            var game = Start();
            var gilraen = game.Put(0, Real("Gilraen, Dúnedain Protector"));
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "CC");
            game.Use(0, gilraen, "Exile", On(bear));
            game.ResolveStack(now ? "Return it now" : "Return it later");
            Assert.That(bear.Zone, Is.EqualTo(now ? ZoneType.Battlefield : ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(bear.HasKeyword(Keyword.Vigilance) && bear.HasKeyword(Keyword.Lifelink), Is.EqualTo(!now));
        }

        [Test]
        public void BreathOfFuryMovesOnAndGivesAnotherCombat()
        {
            var game = Start();
            var first = game.Put(0, Creature("First", "{G}", 2, 2));
            var second = game.Put(0, Creature("Second", "{G}", 3, 3));
            var breath = game.Resolve(0, Real("Breath of Fury"), "CCRR", On(first));
            game.Attack((first, At(1)), (second, At(1)));
            while (game.State.Step != TurnStep.CombatDamage || game.State.Stack.Count == 0)
            {
                if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId)); else game.Pass();
            }
            game.ResolveStack();
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Say("Second");
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That((breath.AttachedToId.Value, second.IsTapped), Is.EqualTo((second.InstanceId, false)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            Assert.That(game.State.TurnNumber, Is.EqualTo(1));
        }

        [Test]
        public void PerplexingChimeraTradesPlacesWithASpell()
        {
            var game = Start();
            var chimera = game.Put(0, Real("Perplexing Chimera"));
            game.Main(1);
            game.Cast(1, Bolt, "R", At(0));
            game.ResolveStack("Exchange");
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say(game.Options.Any(o => o.Contains("P2")) ? "P2" : game.Options[0]);
            game.ResolveStack();
            Assert.That(chimera.ControllerId, Is.EqualTo(1));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((40, 37)));
        }

        [Test]
        public void LilianaTurnsWhenACreatureDies()
        {
            var game = Start();
            var liliana = game.Put(0, RealTwoFacedCards.Real("Liliana, Heretical Healer"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Murder, "B", On(bear));
            game.ResolveStack();
            Assert.That(liliana.Name, Is.EqualTo("Liliana, Defiant Necromancer"));
            Assert.That(game.Named(0, "Zombie").Count, Is.EqualTo(1));
            game.Use(0, liliana, "Each player discards");
            game.ResolveStack();
            Assert.That(liliana.GetCounters(CounterType.Loyalty), Is.EqualTo(5));
        }

        [Test]
        public void EmptyTheLaboratorySacrificesAndFindsZombies()
        {
            var game = Start();
            var zombies = Enumerable.Range(0, 2).Select(i => game.Put(0, Creature("Old Zombie", "{B}", 1, 1, "Zombie"))).ToList();
            game.PutOnTop(0, Creature("New Zombie", "{B}", 3, 3, "Zombie"));
            game.PutOnTop(0, Creature("New Zombie", "{B}", 3, 3, "Zombie"));
            game.PutOnTop(0, TestGame.Bear);
            var spell = game.Put(0, Real("Empty the Laboratory"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            game.ResolveStack();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(zombies.Count(z => z.Zone == ZoneType.Graveyard), Is.EqualTo(2));
            Assert.That((game.Named(0, "New Zombie").Count, game.Named(0, "Bear").Count), Is.EqualTo((2, 0)));
        }

        [Test]
        public void TatoFarmerNeedsACardThatWasMilledThisTurn()
        {
            var game = Start();
            var farmer = game.Put(0, Real("Tato Farmer"));
            var old = game.Put(1, TestGame.Forest, ZoneType.Graveyard);
            Assert.That(CanUse(game, 0, farmer), Is.False);
            game.Resolve(0, MockDecks.Card("Grind", "{U}", "Sorcery", "Target player mills a card."), "U", At(1));
            var milled = game.Player(1).Graveyard.Single(c => c != old);
            game.Use(0, farmer, "Put target land", On(milled));
            game.PassAround();
            Assert.That((milled.Zone, milled.ControllerId, milled.IsTapped), Is.EqualTo((ZoneType.Battlefield, 0, true)));
        }

        [Test]
        public void GoldberryCollectsOneOfEachKind()
        {
            var game = Start();
            var goldberry = game.Put(0, Real("Goldberry, River-Daughter"));
            var bear = game.Put(0, TestGame.Bear);
            Add(game, bear, CounterType.PlusOnePlusOne, 2);
            Add(game, bear, "charge", 3);
            game.Use(0, goldberry, "each kind", On(bear));
            game.ResolveStack();
            Assert.That((Counters(goldberry), goldberry.GetCounters("charge")), Is.EqualTo((1, 1)));
            Assert.That((Counters(bear), bear.GetCounters("charge")), Is.EqualTo((1, 2)));
        }

        [Test]
        public void BringToLightCountsColors()
        {
            var game = Start();
            game.PutOnTop(0, Creature("Three", "{2}{G}", 3, 3));
            game.PutOnTop(0, Creature("Two", "{1}{G}", 2, 2));
            game.Cast(0, Real("Bring to Light"), "CCCGU");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Three")), Is.False, "only two colors were spent");
            game.Say("Two");
            for (var i = 0; i < 5 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.PassAround(); }
            Assert.That(game.Named(0, "Two").Count, Is.EqualTo(1));
        }

        [Test]
        public void CosmicRebirthAlwaysReturnsTheCard()
        {
            var game = Start();
            var large = game.Put(0, Creature("Large", "{4}{G}", 5, 5), ZoneType.Graveyard);
            var small = game.Put(0, Creature("Small", "{2}{G}", 3, 3), ZoneType.Graveyard);
            game.Resolve(0, Real("Cosmic Rebirth"), "CGW", On(large));
            for (var i = 0; i < 2 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((large.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 43)));
            game.Cast(0, Real("Cosmic Rebirth"), "CGW", On(small));
            game.ResolveStack("hand");
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void MemoryJarGivesTheOldHandBack()
        {
            var game = Start(2);
            var jar = game.Put(0, Real("Memory Jar"));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.Use(0, jar, "Each player");
            game.ResolveStack();
            Assert.That((bolt.Zone, game.Player(1).Hand.Count(), game.Player(0).Hand.Count()), Is.EqualTo((ZoneType.Exile, 7, 7)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(1).Hand.Select(c => c.Name), Is.EqualTo(new[] { "Bolt" }));
            Assert.That(game.Player(0).Hand, Is.Empty);
        }

        [Test]
        public void KainGoesToThePlayerItHit()
        {
            var game = Start(2);
            var kain = game.Put(0, Real("Kain, Traitorous Dragoon"));
            game.Fight(kain, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That(kain.ControllerId, Is.EqualTo(1));
            Assert.That((game.Player(0).Hand.Count(), game.Named(0, "Treasure").Count, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((2, 2, 38, 38)));
        }

        [Test]
        public void GreenSunsTwilightWithFiveMayPutThemOntoTheBattlefield()
        {
            var game = Start();
            game.PutOnTop(0, TestGame.Bear);
            var spell = game.Put(0, Real("Green Sun's Twilight"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCG");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 5));
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
            {
                game.Say(game.Options.FirstOrDefault(o => o.IndexOf("battlefield", System.StringComparison.OrdinalIgnoreCase) >= 0) ?? game.Options[0]);
            }
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Forest").Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void TranscendentDragonTakesTheSpellForItself()
        {
            var game = Start();
            game.Main(1);
            var bear = game.Cast(1, Creature("Taken", "{4}{G}", 5, 5), "CCCCG");
            while (game.State.DecisionPlayerId != 0) game.Pass();
            var dragon = game.Put(0, Real("Transcendent Dragon"), ZoneType.Hand);
            game.GiveMana(0, "CCCCUU");
            game.Submit(new CastSpell(0, dragon.InstanceId));
            game.PassAround();
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.PassAround(); }
            Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void TrickbindStopsThePermanentForTheTurn()
        {
            var game = Start();
            var pinger = game.Put(1, MockDecks.Card("Pinger", "{R}", "Artifact", "{0}: Pinger deals 1 damage to any target."));
            game.Main(1);
            game.Use(1, pinger, "damage", At(0));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            var bind = game.Put(0, Real("Trickbind"), ZoneType.Hand);
            game.GiveMana(0, "CU");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == bind.InstanceId);
            game.Submit(action);
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(CanUse(game, 1, pinger), Is.False);
            game.Main(2);
            while (game.State.DecisionPlayerId != 1) game.Pass();
            Assert.That(CanUse(game, 1, pinger), Is.True);
        }

        [Test]
        public void WhirlwindDenialCountersEverythingNotPaidFor()
        {
            var game = Start();
            game.Main(1);
            game.Cast(1, Bolt, "R", At(0));
            game.Cast(1, Bolt, "R", At(0));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            var denial = game.Put(0, Real("Whirlwind Denial"), ZoneType.Hand);
            game.GiveMana(0, "CCU");
            game.Submit(new CastSpell(0, denial.InstanceId));
            game.ResolveStack();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say("Don't");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void GloriousPurposeEndsWithTheSixthCounter()
        {
            var game = Start();
            var plan = game.Put(0, Real("Glorious Purpose"));
            var bear = game.Put(0, TestGame.Bear);
            Add(game, plan, "plan", 5);
            game.Resolve(0, MockDecks.Card("Scheme", "{U}", "Sorcery", "Target creature you control connives."), "U", On(bear));
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.PassAround(); }
            Assert.That(plan.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(Counters(bear), Is.EqualTo(1), "a land was discarded for the connive, and the plan gives the counter");
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(4));
        }

        [Test]
        public void CryptekBringsTheArtifactCreatureBack()
        {
            var game = Start();
            var cryptek = game.Put(0, Real("Cryptek"));
            var robot = game.Put(0, MockDecks.Card("Robot", "{3}", "Artifact Creature — Robot", "", 3, 3));
            game.GiveMana(0, "CB");
            game.Use(0, cryptek, "Choose", On(robot));
            game.ResolveStack();
            game.Resolve(0, Murder, "B", On(robot));
            game.ResolveStack();
            Assert.That((robot.Zone, robot.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void EnergyTapPaysTheManaValue()
        {
            var game = Start();
            var large = game.Put(0, Creature("Large", "{4}{G}", 5, 5));
            game.Resolve(0, Real("Energy Tap"), "U", On(large));
            Assert.That((large.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((true, 5)));
        }

        [Test]
        public void VisionsAreCheaperByTheCommander()
        {
            var game = Start(3);
            game.Put(0, Creature("Boss", "{5}{G}", 5, 5), ZoneType.Command, true);
            game.Put(1, Rock);
            game.Put(2, Rock);
            var visions = game.Put(0, Real("Visions of Ruin"), ZoneType.Graveyard);
            game.GiveMana(0, "CRR");
            Assert.That(FindError(game, 0, visions, "Flashback"), Is.Not.Null);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, visions.InstanceId, option: "Flashback"));
            game.ResolveStack();
            Assert.That((game.Named(0, "Treasure").Count, visions.Zone), Is.EqualTo((2, ZoneType.Exile)));
        }
    }
}

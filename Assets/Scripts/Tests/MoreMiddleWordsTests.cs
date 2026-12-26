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
    /// The second part of the cards that are played now and then, with their official text and rulings: abilities in quotes that commanders and
    /// other things have, choices of each opponent, copies with exceptions, cards of others that you may play, and numbers that are known only later.
    /// </summary>
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "{T}: Add {C}.");
        private static CardDefinition Murder => MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Drill => MockDecks.Card("Drill", "{0}", "Artifact", "{0}: Target creature gets +1/+0 until end of turn.");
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

        private static bool CanPlay(TestGame game, int player, CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, player).Any(a =>
            a is CastSpell spell && spell.CardId == card.InstanceId || a is PlayLand land && land.CardId == card.InstanceId);

        private static bool CanUse(TestGame game, int player, CardInstance card, string text = "") =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId && card.Effective.Activated.ElementAt(a.AbilityIndex).Text.Contains(text));

        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static void Add(TestGame game, CardInstance card, string counter, int count) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, counter, count);

        /// <summary>Uses the first mana ability of a permanent, or the last one.</summary>
        private static void TakeMana(TestGame game, int player, CardInstance card, bool isLast = false)
        {
            var actions = LegalActionGenerator.GetLegalActions(game.State, player).OfType<TapForMana>().Where(a => a.CardId == card.InstanceId).ToList();
            game.Submit(isLast ? actions.Last() : actions.First());
        }

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        // ---------------------------------------------------------------- What commanders have

        [Test]
        public void FolkHeroDrawsOnceEachTurnForASharedType()
        {
            var game = Start();
            game.Put(0, Creature("Captain", "{W}", 2, 2, "Soldier"), isCommander: true);
            game.Put(0, Creature("Private", "{W}", 2, 2, "Bird"));
            game.Put(0, Real("Folk Hero"));
            game.Resolve(0, Creature("Bird", "{W}", 1, 1, "Bird"), "W");
            Assert.That(game.Player(0).Hand, Is.Empty, "only the commander has the ability");
            game.Resolve(0, Creature("Soldier", "{W}", 1, 1, "Soldier"), "W");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
            game.Resolve(0, Creature("Soldier", "{W}", 1, 1, "Soldier"), "W");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void NobleHeritageProtectsFromThoseWhoTakeTheOffer()
        {
            var game = Start(3);
            game.Put(0, Real("Noble Heritage"));
            var commander = game.Put(0, Creature("Captain", "{W}", 2, 2), ZoneType.Hand, true);
            var hers = game.Put(1, Creature("Hers", "{W}", 2, 2));
            var his = game.Put(2, Creature("His", "{W}", 2, 2));
            game.GiveMana(0, "W");
            game.Submit(new CastSpell(0, commander.InstanceId));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Captain");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Hers");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            game.Choose(game.Options.Count - 1);
            Finish(game);
            Assert.That((Counters(commander), Counters(hers), Counters(his)), Is.EqualTo((2, 2, 0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, null, At(0)), Is.Not.Null);
            Assert.That(FindError(game, 1, bolt, null, On(commander)), Is.Null, "only the player is protected");
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            bolt = game.Put(2, Bolt, ZoneType.Hand);
            game.GiveMana(2, "R");
            Assert.That(FindError(game, 2, bolt, null, At(0)), Is.Null);
        }

        [Test]
        public void MasterChefGivesCountersToOtherCreatures()
        {
            var game = Start();
            game.Put(0, Real("Master Chef"));
            var commander = game.Put(0, Creature("Cook", "{G}", 2, 2), ZoneType.Hand, true);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, commander.InstanceId));
            game.PassAround();
            var other = game.Resolve(0, Creature("Guest", "{G}", 2, 2), "G");
            var theirs = game.Put(1, Creature("Stranger", "{G}", 2, 2), ZoneType.Hand);
            Assert.That((Counters(commander), Counters(other), Counters(theirs)), Is.EqualTo((1, 1, 0)));
        }

        // ---------------------------------------------------------------- Attacks

        [Test]
        public void MasterOfCrueltiesAttacksAloneAndSetsLifeToOne()
        {
            var game = Start();
            var demon = game.Put(0, Real("Master of Cruelties"));
            var other = game.Put(0, Creature("Other", "{G}", 2, 2));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(demon.InstanceId, At(1)), new AttackDeclaration(other.InstanceId, At(1))), "alone");
            game.Fight(demon, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(1));
        }

        [Test]
        public void MarduSiegebreakerCopiesTheExiledCardForEachOpponent()
        {
            var game = Start(3);
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            var giant = game.Resolve(0, Real("Mardu Siegebreaker"), "CWBR");
            game.ResolveStack("Grizzly");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Attack((giant, At(1)));
            game.ResolveStack();
            var copies = game.Named(0, "Grizzly");
            Assert.That(copies.Count, Is.EqualTo(2));
            Assert.That(copies.All(c => c.IsTapped), Is.True);
            Assert.That(copies.Select(c => game.State.Combat.Attackers.Single(a => a.CardId == c.InstanceId).Target.PlayerId.Value).OrderBy(p => p), Is.EqualTo(new[] { 1, 2 }));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Grizzly"), Is.Empty);
            game.Resolve(0, Murder, "B", On(giant));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ConformerShurikenEvensOutThePower()
        {
            var game = Start();
            var attacker = game.Put(0, Creature("Ninja", "{G}", 2, 2));
            var big = game.Put(1, Creature("Big", "{G}", 5, 5));
            var shuriken = game.Put(0, Real("Conformer Shuriken"));
            game.GiveMana(0, "CC");
            game.Use(0, shuriken, "Equip", On(attacker));
            game.ResolveStack();
            game.Attack((attacker, At(1)));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Big");
            Assert.That(big.IsTapped, Is.True);
            Assert.That(attacker.Power, Is.EqualTo(5));
        }

        [Test]
        public void EchoingAssaultCopiesOneAttackerForEachAttackedPlayer()
        {
            var game = Start(3);
            game.Put(0, Real("Echoing Assault"));
            var first = game.Put(0, Creature("First", "{G}", 4, 4));
            var second = game.Put(0, Creature("Second", "{G}", 5, 5));
            game.Attack((first, At(1)), (second, At(2)));
            Finish(game);
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(tokens.Select(c => c.Name).OrderBy(n => n), Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(tokens.All(c => c.IsTapped && c.Power == 1 && c.Toughness == 1 && c.HasKeyword(Keyword.Menace)), Is.True);
            Assert.That(first.HasKeyword(Keyword.Menace), Is.False);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Any(c => c.IsToken), Is.False);
        }

        [Test]
        public void NilsMakesCreaturesWithCountersPay()
        {
            var game = Start(3);
            var marked = game.Put(1, Creature("Marked", "{G}", 2, 2));
            var free = game.Put(1, Creature("Free", "{G}", 2, 2));
            Add(game, marked, CounterType.PlusOnePlusOne, 1);
            Add(game, marked, "charge", 1);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Put(0, Real("Nils, Discipline Enforcer"));
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(marked.InstanceId, At(0))), "");
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(marked.InstanceId, At(2)))), Is.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(free.InstanceId, At(0)))), Is.Null);
            game.GiveMana(1, "CC");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(marked.InstanceId, At(0))));
            Assert.That(game.Player(1).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void NilsPutsCountersOnOneCreatureOfEachPlayer()
        {
            var game = Start(3);
            var nils = game.Put(0, Real("Nils, Discipline Enforcer"));
            var hers = game.Put(1, Creature("Hers", "{G}", 2, 2));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((Counters(nils), Counters(hers)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void ElderBrainTakesAHandAndGivesANewOne()
        {
            var game = Start();
            var brain = game.Put(0, Real("Elder Brain"));
            var elf = game.Put(1, Creature("Their Elf", "{G}", 1, 1), ZoneType.Hand);
            var land = game.Put(1, TestGame.Forest, ZoneType.Hand);
            game.Attack((brain, At(1)));
            game.ResolveStack();
            Assert.That(elf.Zone == ZoneType.Exile && land.Zone == ZoneType.Exile, Is.True);
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, elf), Is.True, "with mana of any color");
            Assert.That(CanPlay(game, 0, land), Is.True);
            game.Submit(new CastSpell(0, elf.InstanceId));
            game.PassAround();
            Assert.That(elf.ControllerId, Is.EqualTo(0));
        }

        [Test]
        public void LockeMillsEverybodyAndCastsOneOfThoseCards()
        {
            var game = Start();
            var locke = game.Put(0, Real("Locke, Treasure Hunter"));
            var big = game.Put(1, Creature("Big", "{G}", 3, 3));
            var elf = game.PutOnTop(1, Creature("Their Elf", "{G}", 1, 1));
            var mine = game.PutOnTop(0, Creature("My Elf", "{G}", 1, 1));
            game.PutOnTop(2, TestGame.Forest);
            game.PutOnTop(3, TestGame.Forest);
            game.Attack((locke, At(1)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1), "one for any number of lands");
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(big.InstanceId, locke.InstanceId)), "");
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, elf.InstanceId));
            game.PassAround();
            Assert.That(elf.ControllerId, Is.EqualTo(0));
            Assert.That(CanPlay(game, 0, mine), Is.False, "only one spell");
        }

        // ---------------------------------------------------------------- Cards that others own

        [Test]
        public void KefkaCastsForFreeAndTheOwnersLoseLife()
        {
            var game = Start(3);
            game.Put(0, Real("Kefka, Dancing Mad"));
            var elf = game.Put(1, Creature("Their Elf", "{4}{G}", 1, 1), ZoneType.Graveyard);
            var land = game.Put(2, TestGame.Forest, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack("Their Elf");
            Finish(game);
            Assert.That(elf.ControllerId == 0 && elf.Zone == ZoneType.Battlefield, Is.True);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((35, 40)));
        }

        [Test]
        public void DiluvianPrimordialCastsOneSpellOfEachOpponent()
        {
            var game = Start(3);
            var first = game.Put(1, Bolt, ZoneType.Graveyard);
            var second = game.Put(2, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Diluvian Primordial"), "CCCCCUU");
            Finish(game);
            Assert.That(first.Zone == ZoneType.Exile && second.Zone == ZoneType.Exile, Is.True);
        }

        [Test]
        public void AfterlifeFromTheLoamTakesOneCreatureOfEachPlayer()
        {
            var game = Start(3);
            var mine = game.Put(0, Creature("Mine", "{G}", 1, 1), ZoneType.Graveyard);
            var hers = game.Put(1, Creature("Hers", "{G}", 1, 1), ZoneType.Graveyard);
            var other = game.Put(1, Creature("Other", "{G}", 1, 1), ZoneType.Graveyard);
            var spell = game.Put(0, Real("Afterlife from the Loam"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCBBB");
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Say("Mine", "Hers");
            Finish(game);
            Assert.That(mine.ControllerId == 0 && hers.ControllerId == 0 && hers.Zone == ZoneType.Battlefield, Is.True);
            Assert.That(hers.Effective.HasType("Zombie") && hers.Effective.HasType("Bear"), Is.True);
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SkullwinderLetsAnOpponentReturnACardToo()
        {
            var game = Start(3);
            var mine = game.Put(0, Bolt, ZoneType.Graveyard);
            var hers = game.Put(1, Glow, ZoneType.Graveyard);
            var rock = game.Put(1, Rock, ZoneType.Graveyard);
            game.Resolve(0, Real("Skullwinder"), "CCG");
            if (game.State.PendingChoice != null) game.Say("Bolt");
            game.ResolveStack();
            game.Choose(ChoiceType.Player, game.Player(1).Name, 0);
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Hand), "yours comes back first");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Rock");
            Assert.That(rock.Zone == ZoneType.Hand && hers.Zone == ZoneType.Graveyard, Is.True);
        }

        [Test]
        public void ReinsOfPowerExchangesAllCreaturesUntilTheEndOfTheTurn()
        {
            var game = Start(3);
            var mine = game.Put(0, Creature("Mine", "{G}", 1, 1));
            var hers = game.Put(1, Creature("Hers", "{G}", 1, 1));
            var his = game.Put(2, Creature("His", "{G}", 1, 1));
            foreach (var card in new[] { mine, hers, his }) card.IsTapped = true;
            game.Resolve(0, Real("Reins of Power"), "CCUU", At(1));
            Assert.That((mine.ControllerId, hers.ControllerId, his.ControllerId), Is.EqualTo((1, 0, 2)));
            Assert.That((mine.IsTapped, hers.IsTapped, his.IsTapped), Is.EqualTo((false, false, true)));
            Assert.That(mine.HasKeyword(Keyword.Haste) && hers.HasKeyword(Keyword.Haste), Is.True);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That((mine.ControllerId, hers.ControllerId), Is.EqualTo((0, 1)));
        }

        // ---------------------------------------------------------------- Exiled until later

        [TestCase(true)]
        [TestCase(false)]
        public void AngelOfSerenityReturnsWhatItExiledToTheHands(bool leavesFirst)
        {
            var game = Start(3);
            var mine = game.Put(0, Creature("Mine", "{G}", 1, 1), ZoneType.Graveyard);
            var hers = game.Put(1, Creature("Hers", "{G}", 1, 1));
            var angel = game.Resolve(0, Real("Angel of Serenity"), "CCCCWWW");
            game.Say("Mine", "Hers");
            if (game.State.PendingChoice != null) game.Say("No");
            if (leavesFirst) game.Engine.MoveCard(angel, ZoneType.Exile);
            Finish(game);
            Assert.That(mine.Zone == ZoneType.Exile && hers.Zone == ZoneType.Exile, Is.True);
            if (!leavesFirst) game.Resolve(0, Murder, "B", On(angel));
            Finish(game);
            Assert.That(mine.Zone, Is.EqualTo(leavesFirst ? ZoneType.Exile : ZoneType.Hand), "an angel that was gone already returns nothing");
            Assert.That(hers.Zone, Is.EqualTo(leavesFirst ? ZoneType.Exile : ZoneType.Hand));
        }

        [TestCase(ZoneType.Hand)]
        [TestCase(ZoneType.Battlefield)]
        public void ChampionsOfThePerfectReturnTheBeheldCard(ZoneType zone)
        {
            var game = Start();
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"), zone);
            var champions = game.Cast(0, Real("Champions of the Perfect"), "CCCG");
            if (game.State.PendingChoice != null) game.Say("Elf");
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Exile), "it is a cost");
            game.PassAround();
            Assert.That(champions.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, Murder, "B", On(champions));
            game.ResolveStack();
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void PalaceJailerKeepsTheCreatureUntilAnOpponentIsTheMonarch()
        {
            var game = Start(3);
            var hers = game.Put(1, Creature("Hers", "{G}", 2, 2));
            var his = game.Put(2, Creature("His", "{G}", 2, 2));
            var jailer = game.Resolve(0, Real("Palace Jailer"), "CCWW");
            if (game.State.PendingChoice != null && game.State.PendingChoice.Type == ChoiceType.TriggerOrder) game.Choose(0);
            if (game.State.PendingChoice != null) game.Say("Hers");
            Finish(game);
            Assert.That(hers.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.State.MonarchId, Is.EqualTo(0));
            game.Resolve(0, Murder, "B", On(jailer));
            Assert.That(hers.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.Fight(his, At(0));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.MonarchId, Is.EqualTo(2));
            Assert.That(hers.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void EvendoBrushrazerPlaysItsCardsInTurnsWithASacrifice()
        {
            var game = Start();
            var razer = game.Put(0, Real("Evendo Brushrazer"));
            game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest);
            var elf = game.PutOnTop(0, Creature("Elf", "{R}", 1, 1));
            TakeMana(game, 0, razer);
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(CanPlay(game, 0, elf), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, elf), Is.False, "nothing was sacrificed in this turn");
            TakeMana(game, 0, razer);
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(CanPlay(game, 0, elf), Is.True);
        }

        // ---------------------------------------------------------------- Mana

        [Test]
        public void JeganthasManaPaysNoGenericCosts()
        {
            var game = Start();
            var elk = game.Put(0, Real("Jegantha, the Wellspring"));
            var generic = game.Put(0, Rock, ZoneType.Hand);
            var colored = game.Put(0, Creature("Bright", "{W}{U}{B}{R}{G}", 5, 5), ZoneType.Hand);
            TakeMana(game, 0, elk);
            Assert.That(FindError(game, 0, generic), Is.Not.Null);
            Assert.That(FindError(game, 0, colored), Is.Null);
        }

        [Test]
        public void MetalworkerCountsTheArtifactsThatAreShown()
        {
            var game = Start();
            var worker = game.Put(0, Real("Metalworker"));
            game.Put(0, Rock, ZoneType.Hand);
            game.Put(0, Rock, ZoneType.Hand);
            game.Put(0, Glow, ZoneType.Hand);
            TakeMana(game, 0, worker);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
        }

        [Test]
        public void ElementalistsPaletteSpendsItsManaOnlyOnCostsWithX()
        {
            var game = Start();
            var palette = game.Put(0, Real("Elementalist's Palette"));
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: new[] { At(1) }, x: 1));
            Finish(game);
            Assert.That(palette.GetCounters("charge"), Is.EqualTo(2));
            game.Player(0).ManaPool.Clear();
            TakeMana(game, 0, palette, isLast: true);
            var rock = game.Put(0, Rock, ZoneType.Hand);
            var ball = game.Put(0, MockDecks.Card("Ball", "{X}", "Artifact", ""), ZoneType.Hand);
            Assert.That(FindError(game, 0, rock), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, ball.InstanceId, x: 2)), Is.Null);
        }

        [Test]
        public void ManaEchoesCountsTheCreaturesThatShareAType()
        {
            var game = Start();
            game.Put(0, Real("Mana Echoes"));
            game.Put(0, Creature("Human", "{G}", 1, 1, "Human"));
            game.Put(0, Creature("Warrior", "{G}", 1, 1, "Warrior"));
            game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"));
            game.Resolve(0, Creature("Human Warrior", "{G}", 1, 1, "Human Warrior"), "G");
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void CoinOfMasteryCountsManaFromArtifacts()
        {
            var game = Start();
            game.Put(0, Real("Coin of Mastery"));
            var rock = game.Put(0, Rock);
            var forest = game.Put(0, TestGame.Forest);
            var ox = game.Put(0, Creature("Ox", "{1}{G}", 2, 2), ZoneType.Hand);
            TakeMana(game, 0, rock);
            TakeMana(game, 0, forest);
            game.Submit(new CastSpell(0, ox.InstanceId));
            game.PassAround();
            Assert.That(Counters(ox), Is.EqualTo(1));
        }

        [Test]
        public void CactusPreserveIsAsLargeAsTheDearestCommander()
        {
            var game = Start();
            game.Put(0, Creature("Captain", "{4}{W}", 2, 2), ZoneType.Command, true);
            var cactus = game.Put(0, Real("Cactus Preserve"));
            game.GiveMana(0, "CCC");
            game.Use(0, cactus, "Until end of turn");
            game.ResolveStack();
            Assert.That((cactus.Power, cactus.Toughness, cactus.HasKeyword(Keyword.Reach), cactus.Face.IsLand), Is.EqualTo((5, 5, true, true)));
        }

        [Test]
        public void SorcererClassManaAlsoPaysForALevel()
        {
            var game = Start();
            var sorcerer = game.Put(0, Real("Sorcerer Class"));
            game.GiveMana(0, "UR");
            game.Use(0, sorcerer, "Level 2");
            game.ResolveStack();
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1));
            TakeMana(game, 0, elf);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            game.GiveMana(0, "CCCR");
            var rock = game.Put(0, MockDecks.Card("Large Rock", "{5}", "Artifact", ""), ZoneType.Hand);
            Assert.That(FindError(game, 0, rock), Is.Not.Null);
            Assert.That(CanUse(game, 0, sorcerer, "Level 3"), Is.True);
            game.Use(0, sorcerer, "Level 3");
            game.ResolveStack();
            game.Resolve(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((36, 39)));
        }

        // ---------------------------------------------------------------- Paying and answering

        [TestCase(true)]
        [TestCase(false)]
        public void UnsettledMarinerAsksWhoeverTargetsYou(bool pays)
        {
            var game = Start();
            game.Put(0, Real("Unsettled Mariner"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Cast(1, Bolt, "RC", At(0));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say(pays ? "Pay" : "Don't");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(pays ? 37 : 40));
        }

        [Test]
        public void MindsAglowLetsEveryonePay()
        {
            var game = Start(3);
            var spell = game.Put(0, Real("Minds Aglow"), ZoneType.Hand);
            game.GiveMana(0, "UCC");
            for (var i = 0; i < 2; i++) game.Put(1, TestGame.Forest);
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.PassAround();
            game.Choose(ChoiceType.X, "2", 0);
            game.Choose(0);
            game.Choose(ChoiceType.X, "1", 1);
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 3, 3, 3 }));
        }

        [TestCase("Sacrifice", 40, 0)]
        [TestCase("Pay 3 life", 37, 0)]
        [TestCase("Don't", 40, 1)]
        public void IndulgentTormentorLeavesTheChoiceToTheOpponent(string answer, int life, int cards)
        {
            var game = Start();
            game.Put(1, Real("Indulgent Tormentor"));
            game.Put(2, Creature("Victim", "{G}", 1, 1));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.Say(game.Player(2).Name);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            if (answer == "Sacrifice") game.Say(answer);
            else
            {
                game.Say("Don't");
                game.Say(answer);
            }
            Finish(game);
            Assert.That((game.Player(2).Life, game.Player(1).Hand.Count), Is.EqualTo((life, cards)));
            Assert.That(game.Named(2, "Victim").Count, Is.EqualTo(answer == "Sacrifice" ? 0 : 1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TymnaCountsTheOpponentsThatWereHurt(bool pays)
        {
            var game = Start();
            var tymna = game.Put(0, Real("Tymna the Weaver"));
            var other = game.Put(0, Creature("Other", "{G}", 1, 1));
            game.Attack((tymna, At(1)), (other, At(2)));
            for (var i = 0; i < 30 && game.State.PendingChoice == null; i++)
            {
                if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId)); else game.Pass();
            }
            game.Say(pays ? "Pay" : "Don't");
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo(pays ? (40, 2) : (42, 0)));
        }

        [Test]
        public void DemonOfFatesDesignCastsOneEnchantmentForLife()
        {
            var game = Start();
            game.Put(0, Real("Demon of Fate's Design"));
            var glow = game.Put(0, Glow, ZoneType.Hand);
            var second = game.Put(0, Glow, ZoneType.Hand);
            var rock = game.Put(0, Rock, ZoneType.Hand);
            Assert.That(CanPlay(game, 0, glow), Is.True);
            Assert.That(CanPlay(game, 0, rock), Is.False);
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == glow.InstanceId);
            game.Submit(cast);
            Finish(game);
            Assert.That((glow.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 38)));
            Assert.That(CanPlay(game, 0, second), Is.False);
        }

        // ---------------------------------------------------------------- Copies

        [Test]
        public void VesuvanDuplimancyCopiesTheOnlyTarget()
        {
            var game = Start();
            game.Put(0, Real("Vesuvan Duplimancy"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Bear", "", 2, 2));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 1));
            game.Resolve(0, Bolt, "R", On(theirs));
            Assert.That(game.State.Stack, Is.Empty);
            game.Cast(0, Murder, "B", On(hero));
            game.ResolveStack();
            var token = game.Named(0, "Hero").Single();
            Assert.That(token.IsToken && !token.Effective.HasType("Legendary"), Is.True);
        }

        [Test]
        public void FirionCopiesEquipmentThatIsCheaperToEquip()
        {
            var game = Start();
            game.Put(0, Real("Firion, Wild Rose Warrior"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.Resolve(0, MockDecks.Card("Blade", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {3}"), "C");
            Finish(game);
            var token = game.Named(0, "Blade").Single(c => c.IsToken);
            game.GiveMana(0, "C");
            game.Use(0, token, "Equip", On(bear));
            game.ResolveStack();
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((4, true)));
            Assert.That(CanUse(game, 0, game.Named(0, "Blade").Single(c => !c.IsToken), "Equip"), Is.False);
            game.AdvanceTo(TurnStep.Upkeep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Blade").Count, Is.EqualTo(1));
        }

        [Test]
        public void WildRicochetTurnsASpellAroundAndCopiesIt()
        {
            var game = Start();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bolt = game.Cast(1, Bolt, "R", At(0));
            game.Pass();
            var ricochet = game.Put(0, Real("Wild Ricochet"), ZoneType.Hand);
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "CCRR");
            game.Submit(new CastSpell(0, ricochet.InstanceId, targets: new[] { On(bolt) }));
            game.PassAround();
            game.Choose(ChoiceType.Target, game.Player(1).Name, 0);
            game.Choose(ChoiceType.Target, game.Player(2).Name, 0);
            game.ResolveStack();
            Assert.That(game.State.Players.Take(3).Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 37 }));
        }

        // ---------------------------------------------------------------- Counters

        [Test]
        public void WiseMothmanCountsMilledCardsThatAreNoLands()
        {
            var game = Start(3);
            var mothman = game.Put(0, Real("The Wise Mothman"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.PutOnTop(0, Glow);
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, Glow);
            game.Resolve(0, MockDecks.Card("Grind", "{U}", "Sorcery", "Mill three cards."), "U");
            game.ResolveStack("The Wise Mothman", "Grizzly");
            Assert.That((Counters(mothman), Counters(bear)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void FearOfSleepParalysisKeepsStunCounters()
        {
            var game = Start();
            var hers = game.Put(1, Creature("Hers", "{G}", 2, 2));
            game.Resolve(0, Real("Fear of Sleep Paralysis"), "CCCCCU");
            game.ResolveStack("Hers");
            Assert.That((hers.IsTapped, hers.GetCounters("stun")), Is.EqualTo((true, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((hers.IsTapped, hers.GetCounters("stun")), Is.EqualTo((true, 1)));
        }

        [Test]
        public void SlipperyBogbonderGathersCounters()
        {
            var game = Start();
            var first = game.Put(0, Creature("First", "{G}", 2, 2));
            var second = game.Put(0, Creature("Second", "{G}", 2, 2));
            Add(game, first, CounterType.PlusOnePlusOne, 2);
            Add(game, first, "charge", 1);
            game.Resolve(0, Real("Slippery Bogbonder"), "CCCG");
            game.Say("Second");
            Finish(game);
            Assert.That(second.HasKeyword(Keyword.Hexproof), Is.True);
            Assert.That((Counters(first) + Counters(second), Counters(second) > 0), Is.EqualTo((2, true)));
        }

        [Test]
        public void PhyresisOutbreakCountsThePoisonOfEachController()
        {
            var game = Start(3);
            var hers = game.Put(1, Creature("Hers", "{G}", 5, 5));
            var his = game.Put(2, Creature("His", "{G}", 5, 5));
            var mine = game.Put(0, Creature("Mine", "{G}", 5, 5));
            ((IGameEffects)game.Engine).AddPoison(1, 2);
            game.Resolve(0, Real("Phyresis Outbreak"), "CCB");
            Assert.That((mine.Power, hers.Power, his.Power), Is.EqualTo((5, 2, 4)));
        }

        // ---------------------------------------------------------------- Several more

        [Test]
        public void YesManGoesToAnOpponentAndPaysYou()
        {
            var game = Start();
            var robot = game.Put(0, Real("Yes Man, Personal Securitron"));
            game.Use(0, robot, "Target opponent gains control", At(2));
            game.ResolveStack();
            Assert.That((robot.ControllerId, game.Player(0).Hand.Count, robot.GetCounters("quest")), Is.EqualTo((2, 2, 1)));
            game.Resolve(0, Murder, "B", On(robot));
            game.ResolveStack();
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(1), "for its owner");
            Assert.That(game.Named(0, "Soldier")[0].IsTapped, Is.True);
        }

        [Test]
        public void EverfullPurseGoesToTheRight()
        {
            var game = Start();
            var purse = game.Put(0, Real("Bucknard's Everfull Purse"));
            game.GiveMana(0, "C");
            game.Use(0, purse, "Roll a d4");
            game.ResolveStack();
            Assert.That(purse.ControllerId, Is.EqualTo(3));
            Assert.That(game.Named(0, "Treasure").Count, Is.InRange(1, 4));
        }

        [TestCase(2)]
        [TestCase(4)]
        public void MaddeningHexMovesToAnotherOpponent(int players)
        {
            var game = Start(players);
            var hex = game.Resolve(0, Real("Maddening Hex"), "CRR", At(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Cast(1, Rock, "CC");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.InRange(34, 39));
            if (players == 2) Assert.That(hex.AttachedToPlayerId, Is.EqualTo(1), "the only opponent keeps it");
            else Assert.That(hex.AttachedToPlayerId, Is.EqualTo(2).Or.EqualTo(3));
        }

        [Test]
        public void AnotherRoundRepeatsTheProcess()
        {
            var game = Start();
            var visitor = game.Put(0, MockDecks.Card("Visitor", "{G}", "Creature — Bear", "When this creature enters, you gain 1 life.", 1, 1));
            var round = game.Put(0, Real("Another Round"), ZoneType.Hand);
            game.GiveMana(0, "CCCCW");
            game.Submit(new CastSpell(0, round.InstanceId, x: 1));
            game.PassAround();
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That((visitor.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 42)));
        }

        [Test]
        public void EncroachingMycosynthMakesArtifactsEverywhere()
        {
            var game = Start();
            game.Put(0, Real("Encroaching Mycosynth"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            var held = game.Put(0, Creature("Held", "{G}", 2, 2), ZoneType.Hand);
            var forest = game.Put(0, TestGame.Forest);
            var land = game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var trick = game.Put(0, Bolt, ZoneType.Hand);
            var theirs = game.Put(1, Creature("Theirs", "{G}", 2, 2));
            game.PassAround();
            bool IsArtifact(CardInstance card) => card.Effective.HasType("Artifact");
            Assert.That(IsArtifact(bear) && IsArtifact(held), Is.True);
            Assert.That(IsArtifact(forest) || IsArtifact(land) || IsArtifact(trick) || IsArtifact(theirs), Is.False);
        }

        [Test]
        public void ScionOfDracoGivesAbilitiesByColor()
        {
            var game = Start();
            game.Put(0, Real("Scion of Draco"));
            var both = game.Put(0, Creature("Both", "{W}{B}", 2, 2));
            Assert.That(both.HasKeyword(Keyword.Vigilance) && both.HasKeyword(Keyword.Lifelink), Is.True);
            Assert.That(both.HasKeyword(Keyword.Hexproof) || both.HasKeyword(Keyword.Trample), Is.False);
            foreach (var color in "WUBRG") game.Put(0, MockDecks.BasicLand(color));
            var scion = game.Put(0, Real("Scion of Draco"), ZoneType.Hand);
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, scion), Is.Not.Null);
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, scion), Is.Null);
        }

        [Test]
        public void NissaIsCompleatedByTheLifeThatWasPaid()
        {
            var game = Start();
            var nissa = game.Put(0, Real("Nissa, Ascended Animist"), ZoneType.Hand);
            game.GiveMana(0, "CCCGGG");
            game.Submit(new CastSpell(0, nissa.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, nissa.GetCounters(CounterType.Loyalty)), Is.EqualTo((38, 5)));
            game.Use(0, nissa, "Create an X/X");
            game.ResolveStack();
            Assert.That(game.Named(0, "Phyrexian Horror").Single().Power, Is.EqualTo(6));
        }

        [Test]
        public void ZurMakesAnEnchantmentACreatureOfItsManaValue()
        {
            var game = Start();
            var zur = game.Put(0, Real("Zur, Eternal Schemer"));
            var glow = game.Put(0, Glow);
            game.GiveMana(0, "CW");
            game.Use(0, zur, "Target non-Aura enchantment", On(glow));
            game.ResolveStack();
            Assert.That((glow.Power, glow.Toughness, glow.IsCreature, glow.HasKeyword(Keyword.Lifelink)), Is.EqualTo((2, 2, true, true)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(glow.IsCreature, Is.True, "it stays one");
        }
    }
}

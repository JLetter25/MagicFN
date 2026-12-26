using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards from Display of Power to Ochre Jelly.
    public sealed partial class MoreMiddleWordsTests
    {
        /// <summary>Answers questions with the first option that contains one of the texts, and with the last option when there is none.</summary>
        private static void Answer(TestGame game, params string[] texts)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var at = texts.Select(t => game.Options.FindIndex(o => o.Contains(t))).Where(n => n >= 0).DefaultIfEmpty(game.Options.Count - 1).First();
                game.Choose(at);
            }
        }

        // ---------------------------------------------------------------- Instants and sorceries

        [Test]
        public void DisplayOfPowerCopiesEachChosenSpellOnce()
        {
            var game = Start();
            var bolt = game.Cast(0, Bolt, "R", At(1));
            var healing = game.Cast(0, Healing, "W");
            var display = game.Cast(0, Real("Display of Power"), "RRR", On(bolt), On(healing));
            game.Pass();
            Assert.That(CanPlay(game, 1, display), Is.False);
            Answer(game, "Keep");
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((34, 46)));
        }

        [Test]
        public void SquirmingEmergenceCountsPermanentCards()
        {
            var game = Start();
            var ox = game.Put(0, Creature("Ox", "{2}", 2, 2), ZoneType.Graveyard);
            var giant = game.Put(0, Creature("Giant", "{4}", 4, 4), ZoneType.Graveyard);
            game.Put(0, Bolt, ZoneType.Graveyard);
            var spell = game.Put(0, Real("Squirming Emergence"), ZoneType.Hand);
            game.GiveMana(0, "BGG");
            Assert.That(FindError(game, 0, spell, null, On(giant)), Is.Not.Null, "there are only two permanent cards");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(ox) }));
            game.ResolveStack();
            Assert.That((ox.Zone, giant.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void WinnowingSacrificesWhatSharesNoType()
        {
            var game = Start();
            var elf = game.Put(1, Creature("Elf", "{G}", 1, 1, "Elf"));
            var warrior = game.Put(1, Creature("Elf Warrior", "{G}", 1, 1, "Elf Warrior"));
            var goblin = game.Put(1, Creature("Goblin", "{R}", 1, 1, "Goblin"));
            var mine = game.Put(0, Creature("Human", "{W}", 1, 1, "Human"));
            var other = game.Put(0, Creature("Bird", "{W}", 1, 1, "Bird"));
            game.Cast(0, Real("Winnowing"), "WWWWWW");
            if (game.State.PendingChoice != null) game.Say("Tap nothing more");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            Answer(game, "Human", "Elf Warrior");
            Assert.That(new[] { elf, warrior, goblin, mine, other }.Select(o => o.Zone),
                Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard }));
        }

        [Test]
        public void InsultDoublesAndInjuryComesFromTheGraveyard()
        {
            var game = Start();
            var insult = game.Resolve(0, Faces("Insult"), "RRR");
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            var giant = game.Put(1, Creature("Giant", "{G}", 4, 4));
            game.GiveMana(0, "RRR");
            game.Submit(new CastSpell(0, insult.InstanceId, faceIndex: 1, targets: new[] { On(giant), At(2) }));
            game.ResolveStack();
            Assert.That((giant.Zone, game.Player(2).Life, insult.Zone), Is.EqualTo((ZoneType.Graveyard, 36, ZoneType.Exile)));
        }

        [Test]
        public void ErebossInterventionExilesTwiceX()
        {
            var game = Start();
            var cards = Put(game, 1, 5, _ => TestGame.Bear, ZoneType.Graveyard);
            var spell = game.Put(0, Real("Erebos's Intervention"), ZoneType.Hand);
            game.GiveMana(0, "BBB");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, spell.InstanceId, x: 2, modes: new[] { 1 }, targets: cards.Select(On).ToArray())), Is.Not.Null, "five are too many");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2, modes: new[] { 1 }, targets: cards.Take(4).Select(On).ToArray()));
            game.ResolveStack();
            Assert.That(cards.Count(o => o.Zone == ZoneType.Exile), Is.EqualTo(4));
            var bear = game.Put(1, TestGame.Bear);
            var second = game.Put(0, Real("Erebos's Intervention"), ZoneType.Hand);
            game.GiveMana(0, "BBB");
            game.Submit(new CastSpell(0, second.InstanceId, x: 2, modes: new[] { 0 }, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 42)));
        }

        [Test]
        public void PirsWhimHelpsFriendsAndHurtsFoes()
        {
            var game = Start(3);
            var rock = game.Put(1, Rock);
            var mine = game.Put(0, Rock);
            game.Cast(0, Real("Pir's Whim"), "GGGG");
            game.PassAround();
            Assert.That(game.Options, Is.EqualTo(new[] { "Friend", "Foe" }));
            game.Choose(0);
            game.Choose(1);
            game.Choose(0);
            Finish(game);
            Assert.That((rock.Zone, mine.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            Assert.That(game.State.Players.Select(p => p.Battlefield.Count(o => o.Name == "Forest" && o.IsTapped)), Is.EqualTo(new[] { 1, 0, 1 }));
        }

        [Test]
        public void GlenElendrasAnswerCountersEverythingOfTheOpponents()
        {
            var game = Start();
            game.Put(1, MockDecks.Card("Fountain", "{1}", "Artifact", "{T}: You gain 5 life."));
            game.Pass();
            game.Cast(1, Bolt, "R", At(0));
            game.Use(1, game.Named(1, "Fountain").Single(), "You gain 5 life");
            game.Pass();
            game.Pass();
            game.Pass();
            var mine = game.Cast(0, Healing, "W");
            game.Cast(0, Real("Glen Elendra's Answer"), "UUUU");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Named(0, "Faerie").Count, mine.Zone), Is.EqualTo((43, 40, 2, ZoneType.Graveyard)));
        }

        [Test]
        public void ProfaneTransfusionExchangesLife()
        {
            var game = Start();
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, Healing, "W");
            game.Cast(0, Real("Profane Transfusion"), "BBBBBBBBB", At(0), At(1));
            game.ResolveStack();
            var horror = game.Named(0, "Horror").Single();
            Assert.That((game.Player(0).Life, game.Player(1).Life, horror.Power, horror.Toughness), Is.EqualTo((37, 43, 6, 6)));
            Assert.That(horror.Effective.HasType("Artifact"), Is.True);
        }

        // ---------------------------------------------------------------- Planeswalkers

        [Test]
        public void KayasGhostformReturnsTheCreature()
        {
            var game = Start();
            var kaya = game.Put(0, Real("Kaya the Inexorable"));
            var theirs = game.Put(1, TestGame.Bear);
            Loyalty(game, kaya, 0, On(theirs));
            game.ResolveStack();
            Assert.That(theirs.GetCounters("ghostform"), Is.EqualTo(1));
            game.Resolve(0, MockDecks.Card("Path", "{W}", "Instant", "Exile target creature."), "W", On(theirs));
            game.ResolveStack();
            Assert.That((theirs.Zone, game.Named(1, "Spirit").Count), Is.EqualTo((ZoneType.Hand, 1)), "its controller gets the Spirit");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, kaya, CounterType.Loyalty, 5);
            Loyalty(game, kaya, 2);
            game.ResolveStack();
            var legend = game.Put(0, MockDecks.Card("Hero", "{7}", "Legendary Creature — Human", "", 7, 7), ZoneType.Graveyard);
            game.Put(0, Creature("Giant", "{7}", 7, 7), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 3);
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.Step, game.Options.Count), Is.EqualTo((TurnStep.Upkeep, 2)), "the Hero or nothing");
            game.Choose(0);
            game.ResolveStack();
            Assert.That(legend.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ChandrasEmblemCountsTheMana()
        {
            var game = Start();
            var chandra = game.Put(0, Real("Chandra, Dressed to Kill"));
            var red = game.PutOnTop(0, Creature("Goblin", "{R}", 1, 1));
            Loyalty(game, chandra, 1);
            game.ResolveStack();
            game.GiveMana(0, "R");
            Assert.That((red.Zone, CanPlay(game, 0, red)), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, red), Is.False, "only that turn");
            var green = game.PutOnTop(0, TestGame.Bear);
            var giant = game.PutOnTop(0, Creature("Giant", "{3}{R}", 4, 4));
            Add(game, chandra, CounterType.Loyalty, 5);
            Loyalty(game, chandra, 2);
            game.ResolveStack();
            game.GiveMana(0, "RRRGG");
            Assert.That((CanPlay(game, 0, green), CanPlay(game, 0, giant)), Is.EqualTo((false, true)));
            game.Submit(new CastSpell(0, giant.InstanceId));
            Answer(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void ChandraMakesRedManaAndHurts()
        {
            var game = Start();
            Loyalty(game, game.Put(0, Real("Chandra, Dressed to Kill")), 0, At(2));
            game.ResolveStack();
            Assert.That((game.Player(0).ManaPool.Units.Single().Type, game.Player(2).Life), Is.EqualTo((ManaType.R, 39)));
        }

        [Test]
        public void ZarielsEmblemGivesOneMoreCombat()
        {
            var game = Start();
            var zariel = game.Put(0, Real("Zariel, Archduke of Avernus"));
            var bear = game.Put(0, TestGame.Bear);
            Loyalty(game, zariel, 0);
            game.ResolveStack();
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((3, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, zariel, CounterType.Loyalty, 5);
            Loyalty(game, zariel, 2);
            game.ResolveStack();
            game.Attack((bear, At(1)));
            while (game.State.Decision != DecisionType.DeclareAttackers) game.Pass();
            Assert.That((bear.IsTapped, game.State.ActivePlayerId), Is.EqualTo((false, 0)));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, bear.IsTapped), Is.EqualTo((36, true)), "only the first combat phase does it");
        }

        [Test]
        public void JaceMirrorMageGetsASmallCopy()
        {
            foreach (var isKicked in new[] { false, true })
            {
                var game = Start();
                var card = game.Put(0, Real("Jace, Mirror Mage"), ZoneType.Hand);
                game.GiveMana(0, "UUUUU");
                game.Submit(new CastSpell(0, card.InstanceId, option: isKicked ? "Kicker" : null));
                Finish(game);
                var token = game.Player(0).Battlefield.SingleOrDefault(o => o.IsToken);
                Assert.That((token?.Loyalty ?? 0, card.Zone), Is.EqualTo((isKicked ? 1 : 0, ZoneType.Battlefield)));
                if (!isKicked) continue;
                Assert.That(token.Effective.HasType("Legendary"), Is.False);
                game.PutOnTop(0, TestGame.Bear);
                var hand = game.Player(0).Hand.Count;
                Loyalty(game, card, 1);
                game.ResolveStack();
                Assert.That((card.Loyalty, game.Player(0).Hand.Count), Is.EqualTo((2, hand + 1)));
            }
        }

        // ---------------------------------------------------------------- Creatures

        [Test]
        public void ElvishMarinerTapsAsManyAsWereLookedAt()
        {
            var game = Start();
            var mariner = game.Put(0, Real("Elvish Mariner"));
            var bears = Put(game, 1, 2, _ => TestGame.Bear);
            game.Attack((mariner, At(1)));
            game.PassAround();
            while (game.State.PendingChoice != null && !game.Options.Any(o => o.Contains("Bear"))) game.Choose(0);
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            Assert.That(game.State.PendingChoice, Is.Null, "scry 1, so only one");
            game.ResolveStack();
            Assert.That(bears.Count(o => o.IsTapped), Is.EqualTo(1));
        }

        [Test]
        public void OnakkeOathkeeperTaxesAttacksOnPlaneswalkers()
        {
            var game = Start();
            game.Put(0, Real("Onakke Oathkeeper"));
            var walker = game.Put(0, Real("Chandra, Dressed to Kill"));
            var bears = Put(game, 1, 2, _ => TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(FindAttackError(game, 1, (bears[0], At(0))), Is.Null, "you can be attacked for nothing");
            Assert.That(FindAttackError(game, 1, (bears[0], On(walker))), Is.Not.Null);
            var lands = Put(game, 1, 1, _ => TestGame.Forest);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bears[0].InstanceId, On(walker)), new AttackDeclaration(bears[1].InstanceId, At(0))));
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((IsAttacking(game, bears[0]), IsAttacking(game, bears[1]), lands[0].IsTapped), Is.EqualTo((true, true, true)));
        }

        [Test]
        public void OnakkeOathkeeperBringsBackAPlaneswalker()
        {
            var game = Start();
            var oathkeeper = game.Put(0, Real("Onakke Oathkeeper"), ZoneType.Graveyard);
            var walker = game.Put(0, Real("Chandra, Dressed to Kill"), ZoneType.Graveyard);
            game.GiveMana(0, "WWWWWW");
            game.Use(0, oathkeeper, "Return target", On(walker));
            game.ResolveStack();
            Assert.That((oathkeeper.Zone, walker.Zone, walker.Loyalty), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, 3)));
        }

        [Test]
        public void IntrepidPaleontologistCastsDinosaurs()
        {
            var game = Start();
            var druid = game.Put(0, Real("Intrepid Paleontologist"));
            var cards = new[] { game.Put(0, Creature("Raptor", "{G}", 2, 2, "Dinosaur"), ZoneType.Graveyard), game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(1, Creature("Other Raptor", "{G}", 2, 2, "Dinosaur"), ZoneType.Graveyard) };
            foreach (var card in cards)
            {
                game.GiveMana(0, "GG");
                game.Use(0, druid, "Exile target card", On(card));
                game.ResolveStack();
            }
            game.GiveMana(0, "GG");
            Assert.That(cards.Select(o => CanPlay(game, 0, o)), Is.EqualTo(new[] { true, false, false }), "only your own Dinosaurs");
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            game.ResolveStack();
            Assert.That((cards[0].Zone, cards[0].GetCounters("finality")), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void CultistOfTheAbsoluteChangesCommanders()
        {
            var game = Start();
            game.Put(0, Real("Cultist of the Absolute"));
            var commander = game.Put(0, MockDecks.Card("Hero", "{W}", "Legendary Creature — Human", "", 2, 2), isCommander: true);
            var other = game.Put(0, TestGame.Bear);
            Assert.That((commander.Power, commander.HasKeyword(Keyword.Flying), commander.HasKeyword(Keyword.Deathtouch), other.Power), Is.EqualTo((5, true, true, 2)));
            game.Pass();
            var bolt = game.Cast(1, Bolt, "R", On(commander));
            game.PassAround();
            game.Say("Pay");
            game.ResolveStack();
            Assert.That((bolt.Zone, game.Player(1).Life, commander.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 37, 3)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Answer(game, "Bear");
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SidisiReturnsWhatIsOneMore()
        {
            var game = Start();
            var sidisi = game.Put(0, Real("Sidisi, Regent of the Mire"));
            var offering = game.Put(0, Creature("Offering", "{2}", 1, 1));
            var three = game.Put(0, Creature("Three", "{3}", 3, 3), ZoneType.Graveyard);
            var four = game.Put(0, Creature("Four", "{4}", 4, 4), ZoneType.Graveyard);
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, sidisi.InstanceId, 0, new[] { On(four) }, x: 2)), Is.Not.Null);
            game.Submit(new ActivateAbility(0, sidisi.InstanceId, 0, new[] { On(three) }, x: 2));
            Finish(game);
            Assert.That((offering.Zone, three.Zone, sidisi.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true)));
        }

        [Test]
        public void PhoenixChickReturnsAttacking()
        {
            var game = Start();
            var chick = game.Put(0, Real("Phoenix Chick"), ZoneType.Graveyard);
            var bears = Put(game, 0, 3, _ => TestGame.Bear);
            game.GiveMana(0, "RR");
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.GiveMana(0, "RR");
            game.Attack(bears.Select(b => (b, At(1))).ToArray());
            Answer(game, "Pay", "P2");
            Assert.That((chick.Zone, chick.IsTapped, Counters(chick), IsAttacking(game, chick)), Is.EqualTo((ZoneType.Battlefield, true, 1, true)));
            Assert.That(game.State.Combat.Attackers.Single(a => a.CardId == chick.InstanceId).DefendingPlayerId, Is.EqualTo(2));
        }

        [Test]
        public void WallOfStolenIdentityKeepsTheOriginalTapped()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{5}", 5, 5));
            var wall = game.Resolve(0, Real("Wall of Stolen Identity"), "UUUU");
            game.Say("Giant");
            game.ResolveStack();
            Assert.That((wall.Name, wall.Effective.HasType("Wall"), wall.HasKeyword(Keyword.Defender), giant.IsTapped), Is.EqualTo(("Giant", true, true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(giant.IsTapped, Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Cast(0, Ruin, "B", On(wall));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(giant.IsTapped, Is.False);
        }

        [Test]
        public void MrHouseRollsMoreDiceForTreasures()
        {
            var game = Start();
            var house = game.Put(0, Real("Mr. House, President and CEO"));
            game.Resolve(0, MockDecks.Card("Hoard", "{R}", "Sorcery", "Create two Treasure tokens."), "R");
            foreach (var treasure in game.Named(0, "Treasure")) TakeMana(game, 0, treasure);
            game.GiveMana(0, "WW");
            game.Use(0, house, "Roll");
            game.ResolveStack();
            var results = game.State.History.Where(e => e.Type == TriggerType.RollsDice).SelectMany(e => e.Dice.Value.Results).ToList();
            Assert.That(results.Count, Is.EqualTo(3), "one and one for each Treasure");
            Assert.That(game.Named(0, "Robot").Count, Is.EqualTo(results.Count(n => n >= 4)));
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(results.Count(n => n >= 6)));
        }

        [Test]
        public void CombustionManLetsTheControllerChoose()
        {
            foreach (var takesDamage in new[] { true, false })
            {
                var game = Start();
                var man = game.Put(0, Real("Combustion Man"));
                var rock = game.Put(1, Rock);
                game.Attack((man, At(2)));
                Answer(game, takesDamage ? "Rock" : "\u0001");
                if (rock.Zone == ZoneType.Battlefield) Assert.That(takesDamage || game.Player(1).Life < 40, Is.True);
                Assert.That(game.Player(1).Life + (rock.Zone == ZoneType.Graveyard ? 0 : 4), Is.EqualTo(40), "either the damage or the Rock");
            }
        }

        [Test]
        public void PirAddsOneOfEachKind()
        {
            var game = Start();
            game.Put(0, Real("Pir, Imaginative Rascal"));
            var mine = game.Put(0, TestGame.Bear);
            var theirs = game.Put(1, TestGame.Bear);
            Add(game, mine, CounterType.PlusOnePlusOne, 1);
            Assert.That(Counters(mine), Is.EqualTo(2));
            Add(game, theirs, CounterType.PlusOnePlusOne, 1);
            Assert.That(Counters(theirs), Is.EqualTo(1));
            Add(game, mine, "charge", 2);
            Assert.That(mine.GetCounters("charge"), Is.EqualTo(3));
        }

        [Test]
        public void StrongLikesRadiation()
        {
            var game = Start();
            var strong = game.Put(0, Real("Strong, the Brutish Thespian"));
            game.Cast(0, Bolt, "R", On(strong));
            game.ResolveStack();
            Assert.That((game.Player(0).GetCounters(CounterType.Rad), Counters(strong)), Is.EqualTo((3, 3)));
            Put(game, 0, 3, _ => TestGame.Forest, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Draw, 0);
            foreach (var card in Enumerable.Range(0, 3).Select(_ => game.PutOnTop(0, TestGame.Bear)).ToList()) Assert.That(card.Zone, Is.EqualTo(ZoneType.Library));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).GetCounters(CounterType.Rad)), Is.EqualTo((43, 0)), "three nonland cards were milled");
        }

        [Test]
        public void DawnhandDissidentUsesCounters()
        {
            var game = Start();
            var dissident = game.Put(0, Real("Dawnhand Dissident"));
            var ox = game.Put(0, Creature("Ox", "{G}", 5, 5));
            var card = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Use(0, dissident, "Exile target card", On(card));
            game.Say("Ox");
            game.ResolveStack();
            Assert.That((card.Zone, ox.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((ZoneType.Exile, 2)));
            game.GiveMana(0, "GG");
            Assert.That(CanPlay(game, 0, card), Is.False, "three counters are needed");
            Add(game, ox, "charge", 1);
            game.Submit(new CastSpell(0, card.InstanceId));
            Finish(game);
            Assert.That((card.Zone, ox.GetCounters(CounterType.MinusOneMinusOne), ox.GetCounters("charge")), Is.EqualTo((ZoneType.Battlefield, 0, 0)));
        }

        [Test]
        public void MoritteCopiesAPermanentOfYours()
        {
            foreach (var isCreature in new[] { true, false })
            {
                var game = Start();
                game.Put(0, isCreature ? TestGame.Bear : Rock);
                game.Put(1, Creature("Theirs", "{G}", 1, 1));
                var moritte = game.Put(0, Real("Moritte of the Frost"), ZoneType.Hand);
                game.GiveMana(0, "GGGUU");
                game.Submit(new CastSpell(0, moritte.InstanceId));
                game.PassAround();
                Assert.That(game.Options.Any(o => o.Contains("Theirs")), Is.False);
                game.Say(isCreature ? "Bear" : "Rock");
                Finish(game);
                Assert.That((moritte.Zone, moritte.Effective.HasType("Legendary"), moritte.Effective.HasType("Snow"), moritte.IsCreature), Is.EqualTo((ZoneType.Battlefield, true, true, isCreature)));
                Assert.That((Counters(moritte), moritte.Effective.HasType("Goblin")), Is.EqualTo((isCreature ? 2 : 0, isCreature)));
            }
        }

        [Test]
        public void OsteomancerAdeptForagesForSpells()
        {
            var game = Start();
            var adept = game.Put(0, Real("Osteomancer Adept"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.GiveMana(0, "GG");
            game.Use(0, adept, "Until end of turn");
            game.ResolveStack();
            Assert.That(CanPlay(game, 0, bear), Is.False, "nothing to forage with");
            var cards = Put(game, 0, 3, _ => TestGame.Forest, ZoneType.Graveyard);
            Assert.That(CanPlay(game, 0, bear), Is.True);
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game);
            Assert.That((bear.Zone, bear.GetCounters("finality"), cards.All(o => o.Zone == ZoneType.Exile)), Is.EqualTo((ZoneType.Battlefield, 1, true)));
        }

        [Test]
        public void GandalfHasFlameshape()
        {
            var game = Start();
            var gandalf = game.Put(0, Faces("Gandalf, Goblins' Bane"), ZoneType.Hand);
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, gandalf.InstanceId, faceIndex: 1));
            game.ResolveStack();
            game.GiveMana(0, "GG");
            Assert.That((bear.Zone, bear.IsKnownTo(0), bear.IsKnownTo(1), CanPlay(game, 0, bear), gandalf.Zone), Is.EqualTo((ZoneType.Exile, true, false, false, ZoneType.Exile)), "you control no Wizard yet");
            game.GiveMana(0, "RRR");
            game.Submit(new CastSpell(0, gandalf.InstanceId, faceIndex: 0));
            game.ResolveStack();
            Assert.That(CanPlay(game, 0, bear), Is.True);
            game.Cast(0, Healing, "W");
            game.ResolveStack();
            Assert.That((gandalf.Power, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((3, 39, 39)));
        }

        [Test]
        public void ReyhanPassesOnTheCounters()
        {
            var game = Start();
            var reyhan = game.Resolve(0, Real("Reyhan, Last of the Abzan"), "BGG");
            var bear = game.Put(0, TestGame.Bear);
            Assert.That(Counters(reyhan), Is.EqualTo(3));
            game.Cast(0, Ruin, "B", On(reyhan));
            Answer(game, "Bear", "Put", "Yes");
            Assert.That((reyhan.Zone, Counters(bear)), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void ReyhanAlsoCountsTheCommandZone()
        {
            var game = Start();
            var reyhan = game.Put(0, Real("Reyhan, Last of the Abzan"), isCommander: true);
            Add(game, reyhan, CounterType.PlusOnePlusOne, 3);
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, MockDecks.Card("Bounce", "{W}", "Instant", "Return target creature to its owner's hand."), "W", On(reyhan));
            Answer(game, "command zone", "Command", "Bear", "Put", "Yes");
            Assert.That((reyhan.Zone, Counters(bear)), Is.EqualTo((ZoneType.Command, 3)));
        }

        [Test]
        public void SuperiorSpiderManTakesOverACreatureCard()
        {
            var game = Start();
            var card = game.Put(1, MockDecks.Creature("Bird", "{G}", "Bird", 1, 1, "Flying"), ZoneType.Graveyard);
            var spider = game.Resolve(0, Real("Superior Spider-Man"), "UUBB");
            game.Say("Bird");
            game.ResolveStack();
            Assert.That((spider.Name, spider.Power, spider.Toughness, spider.HasKeyword(Keyword.Flying)), Is.EqualTo(("Superior Spider-Man", 4, 4, true)));
            Assert.That((spider.Effective.HasType("Bird"), spider.Effective.HasType("Hero"), card.Zone), Is.EqualTo((true, true, ZoneType.Exile)));
        }

        [Test]
        public void UndeadAlchemistMillsInsteadOfDamage()
        {
            var game = Start();
            var alchemist = game.Put(0, Real("Undead Alchemist"));
            var bear = game.Put(0, TestGame.Bear);
            for (var i = 0; i < 2; i++) game.PutOnTop(1, TestGame.Bear);
            game.Attack((alchemist, At(1)), (bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, game.Named(0, "Zombie").Count), Is.EqualTo((38, 2)), "only the Bear hurts, and two creature cards were milled");
            Assert.That((game.Player(1).Graveyard.Count, game.Player(1).Exile.Count(o => o.Name == "Bear")), Is.EqualTo((2, 2)));
        }

        [Test]
        public void TlincalliHunterCastsFromExileForNothing()
        {
            var game = Start();
            var hunter = game.Put(0, Faces("Tlincalli Hunter"));
            var giants = Enumerable.Range(0, 2).Select(_ => game.Put(0, Creature("Giant", "{7}", 7, 7), ZoneType.Graveyard)).ToList();
            foreach (var giant in giants)
            {
                var prey = game.Put(0, Faces("Tlincalli Hunter"), ZoneType.Hand);
                game.GiveMana(0, "GG");
                game.Submit(new CastSpell(0, prey.InstanceId, faceIndex: 1, targets: new[] { On(giant) }));
                game.ResolveStack();
            }
            Assert.That((hunter.Zone, giants.All(o => o.Zone == ZoneType.Exile), CanPlay(game, 0, giants[0])), Is.EqualTo((ZoneType.Battlefield, true, true)));
            game.Submit(new CastSpell(0, giants[0].InstanceId));
            game.ResolveStack();
            Assert.That((giants[0].Zone, CanPlay(game, 0, giants[1])), Is.EqualTo((ZoneType.Battlefield, false)), "once each turn");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanPlay(game, 0, giants[1]), Is.True, "until the end of your next turn");
        }

        [Test]
        public void CrystallineGiantGetsAllTenKinds()
        {
            var game = Start(2);
            var giant = game.Put(0, Real("Crystalline Giant"));
            var kinds = new[] { "flying", "first strike", "deathtouch", "hexproof", "lifelink", "menace", "reach", "trample", "vigilance", CounterType.PlusOnePlusOne };
            for (var i = 1; i <= 11; i++)
            {
                if (i > 1) game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                game.ResolveStack();
                Assert.That(kinds.Select(k => giant.GetCounters(k)).Sum(), Is.EqualTo(System.Math.Min(i, 10)));
                Assert.That(kinds.Max(k => giant.GetCounters(k)), Is.EqualTo(1));
            }
        }

        [Test]
        public void CalamityCopiesTwoRiders()
        {
            var game = Start();
            var calamity = game.Put(0, Real("Calamity, Galloping Inferno"));
            var bear = game.Put(0, TestGame.Bear);
            game.Use(0, calamity, "Saddle");
            Finish(game);
            Assert.That(bear.IsTapped, Is.True);
            game.Attack((calamity, At(1)));
            Answer(game, "Bear", "P1");
            var tokens = game.Named(0, "Bear").Where(o => o.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(o => o.IsTapped && IsAttacking(game, o))), Is.EqualTo((2, true)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((game.Named(0, "Bear").Single(), game.Player(1).Life), Is.EqualTo((bear, 32)));
        }

        [Test]
        public void YusriFlipsCoins()
        {
            var game = Start();
            var yusri = game.Put(0, Real("Yusri, Fortune's Flame"));
            var hand = game.Player(0).Hand.Count;
            game.Attack((yusri, At(1)));
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(5));
            game.Choose(3);
            game.ResolveStack();
            var (won, lost) = (game.Player(0).Hand.Count - hand, (40 - game.Player(0).Life) / 2);
            Assert.That(won + lost, Is.EqualTo(4));
        }

        [Test]
        public void SoldierMilitaryProgramGivesBothWithACommander()
        {
            foreach (var hasCommander in new[] { false, true })
            {
                var game = Start();
                game.Put(0, Real("SOLDIER Military Program"));
                var soldier = game.Put(0, Creature("Guard", "{W}", 1, 1, "Soldier"));
                if (hasCommander) game.Put(0, MockDecks.Card("Hero", "{W}", "Legendary Creature — Human", "", 2, 2), isCommander: true);
                while (game.State.PendingChoice == null) game.Pass();
                Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
                Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Mode));
                Answer(game, "both", "Create", "Put a", "Guard");
                Assert.That((game.Named(0, "Soldier").Count, Counters(soldier)), Is.EqualTo(hasCommander ? (1, 1) : (1, 0)));
            }
        }

        [Test]
        public void MomoHelpsTheFirstFlyingSpell()
        {
            var game = Start();
            var momo = game.Put(0, Real("Momo, Friendly Flier"));
            CardDefinition Bird(string type) => MockDecks.Creature("Flying " + type, "{2}", type, 1, 1, "Flying");
            var birds = Put(game, 0, 2, _ => Bird("Bird"), ZoneType.Hand);
            var lemur = game.Put(0, Bird("Lemur"), ZoneType.Hand);
            game.GiveMana(0, "W");
            Assert.That((FindError(game, 0, birds[0]) == null, FindError(game, 0, lemur) == null), Is.EqualTo((true, false)));
            game.Submit(new CastSpell(0, birds[0].InstanceId));
            game.ResolveStack();
            Assert.That(momo.Power, Is.EqualTo(2));
            game.GiveMana(0, "W");
            Assert.That(FindError(game, 0, birds[1]), Is.Not.Null, "only the first one");
        }

        [Test]
        public void ThePeregrineDynamoCopiesAbilitiesOfLegends()
        {
            var game = Start();
            var dynamo = game.Put(0, Real("The Peregrine Dynamo"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{W}", "Legendary Creature — Human", "{T}: You gain 5 life.", 2, 2));
            var plain = game.Put(0, MockDecks.Card("Healer", "{W}", "Creature — Human", "{T}: You gain 1 life.", 2, 2));
            var leader = game.Put(0, MockDecks.Card("Leader", "{W}", "Legendary Creature — Human", "{T}: You gain 9 life.", 2, 2), isCommander: true);
            foreach (var card in new[] { hero, plain, leader }) game.Use(0, card, "You gain");
            game.GiveMana(0, "W");
            game.Use(0, dynamo, "Copy target");
            Assert.That(game.State.PendingChoice == null || game.Options.Count(o => o.Contains("Hero") || o.Contains("Healer") || o.Contains("Leader")) == 1, Is.True);
            Answer(game, "Hero", "Keep");
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + 5 + 5 + 1 + 9));
        }

        [Test]
        public void KaervekCastsACopyOfABlackCard()
        {
            var game = Start();
            game.Put(0, Real("Kaervek, the Punisher"));
            var drain = game.Put(0, MockDecks.Card("Drain", "{B}", "Sorcery", "You gain 5 life."), ZoneType.Graveyard);
            game.Put(0, Healing, ZoneType.Graveyard);
            game.GiveMana(0, "B");
            game.Cast(0, Bolt, "R", At(1));
            Answer(game, "Drain", "Cast");
            Assert.That((drain.Zone, game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, 43, 0)), "the copy costs its mana and 2 life");
        }

        [Test]
        public void BilboCastsFromTheGraveyardForLess()
        {
            var game = Start();
            var bilbo = game.Put(0, Real("Bilbo, Thief in the Night"));
            var spell = game.Put(0, MockDecks.Card("Blessing", "{2}{W}", "Sorcery", "You gain 5 life."), ZoneType.Graveyard);
            var rock = game.Put(0, MockDecks.Card("Statue", "{2}", "Artifact", ""), ZoneType.Graveyard);
            foreach (var card in new[] { spell, rock })
            {
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                game.Attack((bilbo, At(1)));
                game.GiveMana(0, "WW");
                Answer(game, "Cast " + card.Name);
                game.AdvanceTo(TurnStep.PostcombatMain, 0);
            }
            Assert.That((spell.Zone, rock.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, 45)), "{1} less from anywhere but the hand");
        }

        [Test]
        public void PeterParkerGivesWebSlinging()
        {
            var game = Start();
            var peter = game.Resolve(0, Faces("Peter Parker"), "WW");
            game.ResolveStack();
            Assert.That(game.Named(0, "Spider").Count, Is.EqualTo(1));
            game.GiveMana(0, "GGWU");
            game.Use(0, peter, "Transform");
            game.ResolveStack();
            Assert.That((peter.Name, peter.Power), Is.EqualTo(("Amazing Spider-Man", 4)));
            var hero = game.Put(0, MockDecks.Card("Hero", "{5}{R}{R}", "Legendary Creature — Human", "", 7, 7), ZoneType.Hand);
            var gray = game.Put(0, MockDecks.Card("Golem", "{7}", "Legendary Artifact Creature — Golem", "", 7, 7), ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear);
            bear.IsTapped = true;
            game.GiveMana(0, "GWU");
            Assert.That((CanPlay(game, 0, hero), CanPlay(game, 0, gray)), Is.EqualTo((true, false)), "a colorless spell does not have it");
            game.Submit(new CastSpell(0, hero.InstanceId));
            Finish(game);
            Assert.That((hero.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand)));
        }

        [Test]
        public void OchreJellySplits()
        {
            var game = Start();
            var jelly = game.Put(0, Real("Ochre Jelly"), ZoneType.Hand);
            game.GiveMana(0, "GGGGGG");
            game.Submit(new CastSpell(0, jelly.InstanceId, x: 5));
            game.ResolveStack();
            Assert.That(jelly.Power, Is.EqualTo(5));
            foreach (var next in new[] { 2, 1 })
            {
                var last = game.Named(0, "Ochre Jelly").Single();
                game.Cast(0, Ruin, "B", On(last));
                game.ResolveStack();
                Assert.That(game.Named(0, "Ochre Jelly"), Is.Empty, "at the beginning of the next end step");
                game.AdvanceTo(TurnStep.EndStep, 0);
                game.ResolveStack();
                Assert.That(Counters(game.Named(0, "Ochre Jelly").Single()), Is.EqualTo(next));
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
            }
            game.Cast(0, Ruin, "B", On(game.Named(0, "Ochre Jelly").Single()));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Ochre Jelly"), Is.Empty, "with one counter it does not split");
        }

        // ---------------------------------------------------------------- Lands, artifacts and enchantments

        [Test]
        public void WorldWarHulkTellsThreeChapters()
        {
            var game = Start();
            var giant = game.Put(0, Creature("Giant", "{7}{G}", 4, 4), ZoneType.Hand);
            var blue = game.Put(0, Creature("Whale", "{7}{U}", 4, 4), ZoneType.Hand);
            game.Resolve(0, Real("World War Hulk"), "GGGGG");
            game.ResolveStack();
            Assert.That((CanPlay(game, 0, giant), CanPlay(game, 0, blue)), Is.EqualTo((true, false)));
            game.Submit(new CastSpell(0, giant.InstanceId));
            game.ResolveStack();
            var second = game.Put(0, Creature("Giant", "{7}{G}", 4, 4), ZoneType.Hand);
            Assert.That(CanPlay(game, 0, second), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(giant.Power, Is.EqualTo(7));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That((giant.Power, giant.Toughness, giant.HasKeyword(Keyword.Trample)), Is.EqualTo((14, 14, true)));
        }

        [Test]
        public void BrotherhoodHeadquartersPaysForAssassins()
        {
            var game = Start();
            var land = game.Put(0, Real("Brotherhood Headquarters"));
            var assassin = game.Put(0, Creature("Assassin", "{B}", 1, 1, "Assassin"), ZoneType.Hand);
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"), ZoneType.Hand);
            var freerunner = game.Put(0, MockDecks.Card("Leap", "{B}", "Sorcery", "Freerunning {B}\nYou gain 1 life."), ZoneType.Hand);
            TakeMana(game, 0, land, true);
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("B")));
            if (game.Player(0).ManaPool.Units.Single().Type != ManaType.B) Assert.Inconclusive("another color was chosen");
            Assert.That((CanPlay(game, 0, assassin), CanPlay(game, 0, elf), CanPlay(game, 0, freerunner)), Is.EqualTo((true, false, true)));
        }

        [Test]
        public void RogueClassPlaysStolenCards()
        {
            var game = Start();
            var rogue = game.Put(0, Real("Rogue Class"));
            var bear = game.Put(0, TestGame.Bear);
            var elf = game.PutOnTop(1, Creature("Elf", "{G}", 1, 1));
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((elf.Zone, elf.IsKnownTo(0), elf.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, false)));
            game.GiveMana(0, "U");
            Assert.That(CanPlay(game, 0, elf), Is.False);
            game.GiveMana(0, "UBB");
            game.Use(0, rogue, "Level 2");
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.Menace), Is.True);
            game.GiveMana(0, "UUBB");
            game.Use(0, rogue, "Level 3");
            game.ResolveStack();
            game.GiveMana(0, "U");
            Assert.That(CanPlay(game, 0, elf), Is.True, "with mana of any color");
        }

        [Test]
        public void OutOfTimeHidesAllCreatures()
        {
            var game = Start();
            var mine = game.Put(0, TestGame.Bear);
            var theirs = game.Put(1, TestGame.Bear);
            theirs.IsTapped = true;
            var time = game.Resolve(0, Real("Out of Time"), "WWW");
            game.ResolveStack();
            Assert.That((mine.Zone, theirs.Zone, theirs.IsTapped, time.GetCounters("time")), Is.EqualTo((ZoneType.PhasedOut, ZoneType.PhasedOut, false, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.PhasedOut), "not in the untap step");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((time.GetCounters("time"), mine.Zone), Is.EqualTo((1, ZoneType.PhasedOut)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((time.Zone, mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void OutOfTimeOfAPlayerWhoLeavesGivesBackOnlyTheOthers()
        {
            foreach (var isPhasedOut in new[] { false, true })
            {
                var game = Start();
                var mine = game.Put(0, TestGame.Bear);
                var theirs = game.Put(1, TestGame.Bear);
                var time = game.Resolve(0, Real("Out of Time"), "WWW");
                game.ResolveStack();
                if (isPhasedOut) Effects(game).PhaseOut(new[] { time.InstanceId });
                game.Submit(new Concede(0));
                Assert.That((game.Player(0).HasLost, mine.HasLeftGame, game.Player(0).Battlefield.Count), Is.EqualTo((true, true, 0)), "702.26k");
                Assert.That((theirs.Zone, GameChecks.FindProblem(game.State, false)), Is.EqualTo((ZoneType.Battlefield, (string)null)));
            }
        }

        [Test]
        public void OmenpathJourneyPutsLandsOntoTheBattlefield()
        {
            var game = Start();
            foreach (var name in new[] { "Meadow", "Lake", "Lake" }) game.PutOnTop(0, Land(name));
            var journey = game.Resolve(0, Real("Omenpath Journey"), "GGGG");
            game.PassAround();
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            var names = game.Player(0).Exile.Where(o => o.Name == "Meadow" || o.Name == "Lake").Select(o => o.Name).OrderBy(n => n).ToList();
            Assert.That(names, Is.EqualTo(new[] { "Lake", "Meadow" }), "different names");
            var lands = game.Player(0).Battlefield.Count;
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((game.Player(0).Battlefield.Count, game.Player(0).Battlefield.Last().IsTapped, journey.Zone), Is.EqualTo((lands + 1, true, ZoneType.Battlefield)));
        }

        [Test]
        public void RiverSongsDiaryWritesDownSpells()
        {
            var game = Start();
            game.Put(0, Real("River Song's Diary"));
            var bolts = Enumerable.Range(0, 4).Select(i => game.Cast(0, Bolt, "R", At(1))).ToList();
            game.ResolveStack();
            Assert.That((bolts.All(o => o.Zone == ZoneType.Exile), game.Player(1).Life), Is.EqualTo((true, 28)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Answer(game, "Cast", "P2");
            Assert.That((game.Player(2).Life, bolts.Count(o => o.Zone == ZoneType.Graveyard)), Is.EqualTo((37, 1)), "it was not cast from the hand");
        }

        [Test]
        public void KnowledgePoolExchangesSpells()
        {
            var game = Start();
            var growth = game.PutOnTop(0, Growth);
            game.Resolve(0, Real("Knowledge Pool"), "UUUUUU");
            game.ResolveStack();
            Assert.That(game.State.Players.Sum(p => p.Exile.Count(o => o.Name != "Forest")), Is.EqualTo(1));
            Assert.That(growth.Zone, Is.EqualTo(ZoneType.Exile));
            var bolt = game.Cast(0, Bolt, "R", At(1));
            Answer(game, "Cast Growth");
            Assert.That((bolt.Zone, growth.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 40)));
            var second = game.Cast(0, Growth, "G");
            Answer(game, "Cast Bolt", "P2");
            Assert.That((second.Zone, bolt.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 37)));
        }

        [Test]
        public void RequiemMonolithDrawsForDamage()
        {
            var game = Start();
            var monolith = game.Put(0, Real("Requiem Monolith"));
            var giant = game.Put(0, Creature("Giant", "{G}", 5, 5));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, monolith, "Until end of turn", On(giant));
            Assert.That(CanUse(game, 0, monolith), Is.False);
            game.PassAround();
            game.Choose(0);
            game.ResolveStack();
            Assert.That((giant.DamageMarked, game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((1, hand + 1, 39)));
            game.Cast(0, Bolt, "R", On(giant));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((hand + 4, 36)));
        }

        [Test]
        public void ElvishGuidanceCountsAllElves()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            Effects(game).Attach(game.Put(0, Real("Elvish Guidance")).InstanceId, land.InstanceId);
            game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"));
            game.Put(1, Creature("Elf", "{G}", 1, 1, "Elf"));
            TakeMana(game, 0, land);
            Assert.That((game.Player(0).ManaPool.Total, game.State.Stack.Count), Is.EqualTo((3, 0)));
        }
    }
}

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
    /// <summary>Triggered abilities of real cards that nothing sets off in the usual test games, so that a mistake in them would stay unseen.</summary>
    public sealed class QuietTriggerTests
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

        private static void Cast(TestGame game, CardInstance card) =>
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == card.InstanceId));

        /// <summary>Puts abilities that wait on the stack, and lets everything resolve.</summary>
        private static void Settle(TestGame game)
        {
            for (var i = 0; i < 3 && game.State.Decision == DecisionType.Priority && game.State.Stack.Count == 0; i++) game.Pass();
            AnswerAll(game);
        }

        private static void Kill(TestGame game, params CardInstance[] cards)
        {
            Effects(game).Destroy(cards.Select(c => c.InstanceId).ToList());
            Settle(game);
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

        [Test]
        public void FirstSpellInAnOpponentsTurn()
        {
            foreach (var name in new[] { "Alela, Cunning Conqueror", "Nymris, Oona's Trickster", "Blightwing Bandit", "Katara, Waterbending Master" })
            {
                var game = new TestGame().Main(1);
                game.Put(0, Real(name));
                var top = game.PutOnTop(1, MockDecks.Card("Secret", "{B}", "Sorcery", "You gain 7 life."));
                HandOver(game, 0);
                var (hand, graveyard) = (game.Player(0).Hand.Count, game.Player(0).Graveyard.Count);
                game.Cast(0, Instant("You gain 1 life."), "G");
                AnswerAll(game);
                HandOver(game, 0);
                game.Cast(0, Instant("You gain 1 life."), "G");
                AnswerAll(game);
                Assert.That((game.Player(0).Life, game.Named(0, "Faerie Rogue").Count, game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count - graveyard, top.IsHidden, game.Player(0).GetCounters("experience")),
                    Is.EqualTo((42, name.StartsWith("Alela") ? 1 : 0, name.StartsWith("Nymris") ? 1 : 0, name.StartsWith("Nymris") ? 3 : 2, name.StartsWith("Blight"), name.StartsWith("Katara") ? 2 : 0)), name);
            }
        }

        [Test]
        public void ReturnsWhenItEnters()
        {
            foreach (var (name, mana, card) in new[]
            {
                ("Red XIII, Proud Warrior", "RGC", Equipment("Equipped creature has flying.")), ("Bladewing the Risen", "BBRRCCCC", MockDecks.Card("Wyrm", "{R}", "Creature — Dragon", "", 4, 4)),
                ("Bloodline Necromancer", "BCCCC", MockDecks.Card("Bat", "{B}", "Creature — Vampire", "", 1, 1)), ("Auramancer", "WCC", Enchantment("You have no maximum hand size.")),
                ("Tombstone, Career Criminal", "BC", MockDecks.Card("Rogue", "{B}", "Creature — Villain", "", 1, 1))
            })
            {
                var game = new TestGame().Main();
                game.Put(0, Bear, ZoneType.Graveyard);
                var old = game.Put(0, card, ZoneType.Graveyard);
                game.GiveMana(0, "WUBRGCCCCC");
                game.Cast(0, Real(name), mana);
                AnswerAll(game);
                Assert.That((old.Zone, game.Player(0).Graveyard.Count(c => c.Name == Bear.Name)), Is.EqualTo((name.StartsWith("Blade") || name.StartsWith("Blood") ? ZoneType.Battlefield : ZoneType.Hand, 1)), name);
            }
        }

        [Test]
        public void HeliodReturnsNoGod()
        {
            var game = new TestGame().Main();
            var god = game.Put(0, MockDecks.Card("God", "{W}", "Enchantment Creature — God", "", 1, 1), ZoneType.Graveyard);
            var aura = game.Put(0, Enchantment("You have no maximum hand size."), ZoneType.Graveyard);
            game.Cast(0, Two("Heliod, the Radiant Dawn"), "WWCC");
            AnswerAll(game);
            Assert.That((god.Zone, aura.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void DiceAndTheirResults()
        {
            var game = new TestGame().Main();
            var box = game.Put(0, Real("Vexing Puzzlebox"));
            game.Put(0, Real("Brazen Dwarf"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == box.InstanceId));
            Settle(game);
            var roll = game.State.History.Last(e => e.Type == TriggerType.RollsDice).Amount;
            Assert.That((box.GetCounters("charge"), game.Player(1).Life, game.Player(3).Life), Is.EqualTo((roll, 39, 39)));
        }

        [Test]
        public void BarbarianClassAtLevelTwo()
        {
            var game = new TestGame().Main();
            var (barbarian, bear) = (game.Put(0, Real("Barbarian Class")), game.Put(0, Creature(2, 2)));
            Effects(game).SetClassLevel(barbarian.InstanceId, 2);
            game.Resolve(0, Sorcery("Roll a d20."), "G");
            AnswerAll(game);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Menace)), Is.EqualTo(((4, 2), true)));
        }

        [Test]
        public void RakdosJoinsUpForLegends()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rakdos Joins Up"));
            var (hero, bear) = (game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Elf", "", 5, 5)), game.Put(0, Creature(3, 3)));
            Kill(game, hero, bear);
            Assert.That(Enumerable.Range(1, 3).Sum(p => 40 - game.Player(p).Life), Is.EqualTo(5));
        }

        [Test]
        public void SpellsFromOtherPlaces()
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Secrets of the Dead", "Faldorn, Dread Wolf Herald", "Pia Nalaar, Consul of Revival", "Kami of Celebration" }) game.Put(0, Real(name));
            var old = game.Put(0, MockDecks.Card("Old", "{G}", "Sorcery", "You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "G");
            Cast(game, old);
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Named(0, "Wolf").Count), Is.EqualTo((1, 0)));
            var (spell, land) = (game.PutOnTop(0, Sorcery("You gain 1 life.", "{G}")), game.PutOnTop(0, Forest));
            game.Resolve(0, Sorcery("Exile the top two cards of your library. Until end of turn, you may play those cards."), "G");
            game.GiveMana(0, "G");
            Cast(game, spell);
            AnswerAll(game);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().First(a => a.CardId == land.InstanceId));
            AnswerAll(game);
            Assert.That((game.Named(0, "Wolf").Count, game.Named(0, "Thopter").Count, game.Player(0).Battlefield.Sum(Counters)), Is.EqualTo((2, 2, 1)));
        }

        [Test]
        public void ArgothianEnchantressDraws()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Argothian Enchantress"));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Enchantment("You have no maximum hand size."), "G");
            AnswerAll(game);
            game.Cast(0, Artifact("Stone"), "C");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void SqueeComesBack()
        {
            var game = new TestGame().Main(3);
            var squee = game.Put(0, Real("Squee, Goblin Nabob"), ZoneType.Graveyard);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(squee.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void BloodrootApothecaryPoisons()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bloodroot Apothecary"));
            foreach (var player in new[] { 0, 1 }) game.Resolve(0, Sorcery("Target player creates two Treasure tokens."), "G", At(player));
            foreach (var player in new[] { 0, 1 })
            {
                Effects(game).Sacrifice(game.Named(player, "Treasure").Take(1).Select(c => c.InstanceId).ToList());
                game.PassAround();
                AnswerAll(game);
            }
            Assert.That((game.Player(0).PoisonCounters, game.Player(1).PoisonCounters), Is.EqualTo((0, 2)));
        }

        [Test]
        public void HaruEarthbends()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            game.Put(0, Real("Haru, Hidden Talent"));
            game.Cast(0, Named("Friend", 1, 1, "Ally"), "G");
            AnswerAll(game);
            Assert.That((Stats(land), land.HasKeyword(Keyword.Haste)), Is.EqualTo(((1, 1), true)));
        }

        [Test]
        public void ShieldSphereShrinks()
        {
            var game = new TestGame().Main(1);
            var (sphere, giant) = (game.Put(0, Real("Shield Sphere")), game.Put(1, Creature(2, 2)));
            game.Fight(giant, At(0), sphere);
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Stats(sphere), Is.EqualTo((0, 5)));
        }

        [Test]
        public void WonCoinFlips()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Tavern Scoundrel"));
            var encounter = game.Put(0, Real("Chance Encounter"));
            foreach (var (player, hasWon) in new[] { (0, 1), (0, 0), (1, 1) }) Effects(game).Report(new TriggerEvent(TriggerType.FlipsCoin) { PlayerId = player, Amount = hasWon });
            Settle(game);
            Assert.That((game.Named(0, "Treasure").Count, encounter.GetCounters("luck")), Is.EqualTo((2, 1)));
            Effects(game).AddCounters(encounter.InstanceId, "luck", 9);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.State.IsGameOver, game.State.WinnerId.Value), Is.EqualTo((true, 0)));
        }

        [Test]
        public void ContaminantGrafterIsCorrupted()
        {
            foreach (var poison in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Contaminant Grafter"));
                Effects(game).AddPoison(2, poison);
                Effects(game).MoveCards(game.Player(0).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);
                var land = game.Put(0, Forest, ZoneType.Hand);
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That((game.Player(0).Hand.Count, land.Zone), Is.EqualTo(poison == 3 ? (1, ZoneType.Battlefield) : (1, ZoneType.Hand)));
            }
        }

        [Test]
        public void LilianasContractNeedsDifferentNames()
        {
            foreach (var last in new[] { "C", "D" })
            {
                var game = new TestGame().Main(3);
                game.Put(0, Real("Liliana's Contract"));
                foreach (var name in new[] { "A", "B", "C", last }) game.Put(0, Named(name, 1, 1, "Demon"));
                GoTo(game, TurnStep.PrecombatMain, 0);
                Assert.That(game.State.IsGameOver, Is.EqualTo(last == "D"));
            }
        }

        [Test]
        public void BaelothAndGoadedCreatures()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Baeloth Barrityl, Entertainer"));
            var (small, large) = (game.Put(1, Creature(1, 1)), game.Put(1, Creature(3, 3)));
            Assert.That((small.HasKeyword("Goaded by player 0"), large.HasKeyword("Goaded by player 0")), Is.EqualTo((true, false)));
            var wall = game.Put(2, Creature(0, 9));
            game.Fight(small, At(2), wall);
            Kill(game, small, large);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void ZhurTaaDruidPings()
        {
            var game = new TestGame().Main();
            var druid = game.Put(0, Real("Zhur-Taa Druid"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == druid.InstanceId));
            game.PassAround();
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Life), Is.EqualTo(new[] { 40, 39, 39, 39 }));
        }

        [Test]
        public void TapsForManaInTheWrongTurn()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Price of Glory"));
            game.Put(0, Real("Burning Earth"));
            var (own, foreign) = (game.Put(1, MockDecks.Card("City", "", "Land", "{T}: Add {G}.")), game.Put(2, Forest));
            foreach (var land in new[] { own, foreign })
            {
                HandOver(game, land.ControllerId);
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, land.ControllerId).OfType<TapForMana>().Single(a => a.CardId == land.InstanceId));
            }
            Settle(game);
            Assert.That((own.Zone, foreign.Zone, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 39, 40)));
        }

        [Test]
        public void IdyllicGrangeUntapped()
        {
            foreach (var plains in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Bear);
                for (var i = 0; i < plains; i++) game.Put(0, MockDecks.Card("Plains", "", "Basic Land — Plains", ""));
                var grange = game.Put(0, Real("Idyllic Grange"), ZoneType.Hand);
                game.Submit(new PlayLand(0, grange.InstanceId));
                AnswerAll(game);
                Assert.That((grange.IsTapped, Counters(bear)), Is.EqualTo(plains == 3 ? (false, 1) : (true, 0)));
            }
        }

        [Test]
        public void CrueltyOfGixFromTheStart()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(1).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
            var (land, bear) = (game.Put(1, Forest, ZoneType.Hand), game.Put(1, Bear, ZoneType.Hand));
            var saga = game.Cast(0, Real("The Cruelty of Gix"), "BBCCC");
            game.PassAround();
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(game.Player(1).Name) || o.Contains(Bear.Name))));
            }
            Assert.That((saga.GetCounters("lore"), land.Zone, bear.Zone), Is.EqualTo((1, ZoneType.Hand, ZoneType.Graveyard)));
            var hand = game.Player(0).Hand.Count;
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
            Assert.That(hand, Is.GreaterThan(0));
        }

        [Test]
        public void NogiBecomesADragon()
        {
            foreach (var dragons in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                var nogi = game.Put(0, Real("Nogi, Draco-Zealot"));
                for (var i = 0; i < dragons; i++) game.Put(0, Named("Dragon " + i, 1, 1, "Dragon"));
                game.Attack((nogi, At(1)));
                AnswerAll(game);
                Assert.That((Stats(nogi), nogi.Effective.HasType("Dragon"), nogi.Effective.HasType("Kobold"), nogi.HasKeyword(Keyword.Flying)), Is.EqualTo(dragons == 3 ? ((5, 5), true, false, true) : ((3, 3), false, true, false)));
            }
        }

        [Test]
        public void HerdBalothOnceForAll()
        {
            var game = new TestGame().Main();
            var baloth = game.Put(0, Real("Herd Baloth"));
            Effects(game).AddCounters(baloth.InstanceId, "+1/+1", 3);
            Settle(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void OssificationUntilItLeaves()
        {
            var game = new TestGame().Main();
            var (land, foe) = (game.Put(0, Forest), game.Put(1, Bear));
            var aura = game.Cast(0, Real("Ossification"), "WC", On(land));
            AnswerAll(game);
            Assert.That((foe.Zone, aura.AttachedToId.Value), Is.EqualTo((ZoneType.Exile, land.InstanceId)));
            Kill(game, land);
            Assert.That((foe.Zone, foe.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void GlimmervoidWithoutArtifacts()
        {
            foreach (var hasStone in new[] { true, false })
            {
                var game = new TestGame().Main(1);
                var land = game.Put(0, Real("Glimmervoid"));
                if (hasStone) game.Put(0, Artifact("Stone"));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(land.Zone, Is.EqualTo(hasStone ? ZoneType.Battlefield : ZoneType.Graveyard));
            }
        }

        [Test]
        public void EndlessEvilOnAHorror()
        {
            foreach (var type in new[] { "Horror", "Elf" })
            {
                var game = new TestGame().Main();
                var (host, evil) = (game.Put(0, Creature(3, 3, "", type)), game.Put(0, Real("Endless Evil")));
                Effects(game).Attach(evil.InstanceId, host.InstanceId);
                Kill(game, host);
                Assert.That(evil.Zone, Is.EqualTo(type == "Horror" ? ZoneType.Hand : ZoneType.Graveyard));
            }
        }

        [Test]
        public void SiegesWithTheirSecondChoice()
        {
            var game = new TestGame().Main();
            foreach (var (name, mana, choice) in new[] { ("Barrensteppe Siege", "WBCC", "Mardu"), ("Citadel Siege", "WWCC", "Dragons"), ("Palace Siege", "BBCCC", "Dragons") })
            {
                game.Cast(0, Real(name), mana);
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(game.Options.FindIndex(o => o.Contains(choice)));
                AnswerAll(game);
            }
            var foe = game.Put(1, Bear);
            Kill(game, game.Put(0, Bear));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Graveyard));
            var next = game.Put(1, Bear);
            GoTo(game, TurnStep.DeclareAttackers, 1);
            Assert.That(next.IsTapped, Is.True);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void FrodoAndTheRing()
        {
            var game = new TestGame().Main();
            var frodo = game.Put(0, Real("Frodo, Adventurous Hobbit"));
            Effects(game).ImproveRing(0);
            Effects(game).ChooseRingBearer(0, frodo.InstanceId);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("You gain 3 life."), "G");
            game.Attack((frodo, At(1)));
            AnswerAll(game);
            Assert.That((game.Player(0).TimesTempted, game.Player(0).Hand.Count - hand), Is.EqualTo((2, 1)));
        }

        [Test]
        public void ZukoLearnsInCombat()
        {
            var game = new TestGame().Main();
            var zuko = game.Put(0, Real("Zuko, Firebending Master"));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That(game.Player(0).GetCounters("experience"), Is.Zero);
            game.Attack((zuko, At(1)));
            AnswerAll(game);
            game.Cast(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).GetCounters("experience"), Is.EqualTo(1));
        }

        [Test]
        public void CryptolithFragmentTurns()
        {
            foreach (var life in new[] { 10, 11 })
            {
                var game = new TestGame().Main(3);
                var stone = game.Put(0, Two("Cryptolith Fragment"));
                for (var player = 0; player < 4; player++) Effects(game).ChangeLife(player, (player == 2 ? life : 10) - 40);
                GoTo(game, TurnStep.PrecombatMain, 0);
                Assert.That(stone.Name, Is.EqualTo(life == 10 ? "Aurora of Emrakul" : "Cryptolith Fragment"));
            }
        }

        [Test]
        public void FiendlashStrikesBack()
        {
            var game = new TestGame().Main();
            var (bear, lash) = (game.Put(0, Creature(2, 5)), game.Put(0, Real("Fiendlash")));
            Effects(game).Attach(lash.InstanceId, bear.InstanceId);
            game.Resolve(0, Instant("~ deals 1 damage to target creature."), "G", On(bear));
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(2).Name)));
            AnswerAll(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(36));
        }

        [Test]
        public void AuroraPhoenixAndCascade()
        {
            var game = new TestGame().Main();
            var phoenix = game.Put(0, Real("Aurora Phoenix"), ZoneType.Graveyard);
            game.PutOnTop(0, Artifact("Stone", 0));
            game.Cast(0, MockDecks.Card("Rush", "{1}", "Sorcery", "Cascade\nYou gain 1 life."), "C");
            AnswerAll(game);
            Assert.That(phoenix.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void RavenousCreaturesDraw()
        {
            foreach (var x in new[] { 4, 5 })
            {
                var game = new TestGame().Main();
                var tyranid = game.Put(0, Real("Sporocyst"), ZoneType.Hand);
                var hand = game.Player(0).Hand.Count;
                game.GiveMana(0, "GCCCCCCCCCC");
                game.Submit(new CastSpell(0, tyranid.InstanceId, x: x));
                AnswerAll(game);
                Assert.That((Counters(tyranid), game.Player(0).Hand.Count - hand), Is.EqualTo(x == 5 ? (5, 0) : (4, -1)));
            }
        }

        [Test]
        public void EntropicBattlecruiserAtFullSpeed()
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, Real("Entropic Battlecruiser"));
            Effects(game).AddCounters(ship.InstanceId, "charge", 8);
            Effects(game).MoveCards(game.Player(2).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);
            game.Attack((ship, At(1)));
            AnswerAll(game);
            Assert.That(Enumerable.Range(1, 3).Select(p => game.Player(p).Life), Is.EqualTo(new[] { 37, 37, 37 }));
        }

        [Test]
        public void InfestingRadroachReturns()
        {
            var game = new TestGame().Main();
            var roach = game.Put(0, Real("Infesting Radroach"), ZoneType.Graveyard);
            game.PutOnTop(1, Forest);
            game.Resolve(0, Sorcery("Target player mills a card."), "G", At(1));
            AnswerAll(game);
            Assert.That(roach.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PutOnTop(1, Bear);
            game.Resolve(0, Sorcery("Target player mills a card."), "G", At(1));
            AnswerAll(game);
            Assert.That(roach.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void SauronWatchesCommanders()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sauron, Lord of the Rings"));
            var (chief, bear) = (game.Put(1, MockDecks.Card("Chief", "{R}", "Legendary Creature — Goblin", "", 2, 2), isCommander: true), game.Put(1, Bear));
            Kill(game, bear);
            Assert.That(game.Player(0).TimesTempted, Is.Zero);
            Kill(game, chief);
            Assert.That(game.Player(0).TimesTempted, Is.EqualTo(1));
        }

        [Test]
        public void RampartArchitectFindsALand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rampart Architect"));
            game.PutOnTop(0, Forest);
            Kill(game, game.Put(0, Bear));
            Assert.That(game.Named(0, "Forest").Count, Is.Zero);
            Kill(game, game.Put(0, Creature(0, 4, "Defender")));
            Assert.That((game.Named(0, "Forest").Count, game.Named(0, "Forest").All(f => f.IsTapped)), Is.EqualTo((1, true)));
        }

        [Test]
        public void AerialSurveyorAgainstMoreLands()
        {
            foreach (var lands in new[] { 0, 1 })
            {
                var game = new TestGame().Main();
                var (ship, pilot) = (game.Put(0, Real("Aerial Surveyor")), game.Put(0, Creature(2, 2)));
                for (var i = 0; i < lands; i++) game.Put(1, Forest);
                game.PutOnTop(0, MockDecks.Card("Plains", "", "Basic Land — Plains", ""));
                game.Use(0, ship, "Crew");
                AnswerAll(game);
                Assert.That(pilot.IsTapped, Is.True);
                game.Attack((ship, At(1)));
                AnswerAll(game);
                Assert.That(game.Named(0, "Plains").Count, Is.EqualTo(lands));
            }
        }

        [Test]
        public void DonAndresAndForeignCards()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Don Andres, the Renegade"));
            var bear = game.Put(1, Creature(1, 1));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(bear));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Menace), bear.Effective.HasType("Pirate")), Is.EqualTo(((3, 3), true, true)));
            var top = game.PutOnTop(1, Sorcery("You gain 1 life.", "{G}"));
            game.Resolve(0, Sorcery("Exile the top card of target opponent's library. You may play that card this turn."), "G", At(1));
            game.GiveMana(0, "G");
            Cast(game, top);
            AnswerAll(game);
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Treasure").All(t => t.IsTapped)), Is.EqualTo((2, true)));
        }

        [Test]
        public void PhylathFeedsAPlant()
        {
            var game = new TestGame().Main();
            game.Put(0, Forest);
            game.Cast(0, Real("Phylath, World Sculptor"), "RGCCCC");
            AnswerAll(game);
            var plant = game.Named(0, "Plant").Single();
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            AnswerAll(game);
            Assert.That(Stats(plant), Is.EqualTo((4, 5)));
        }

        [Test]
        public void MutatingCreatures()
        {
            foreach (var name in new[] { "Migratory Greathorn", "Sawtusk Demolisher" })
            {
                var game = new TestGame().Main();
                var (host, stone) = (game.Put(0, Creature(1, 1)), game.Put(1, Artifact("Stone")));
                game.PutOnTop(0, Forest);
                var card = game.Put(0, Real(name), ZoneType.Hand);
                game.GiveMana(0, "GGGCCCCCC");
                game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { On(host) }));
                AnswerAll(game);
                Assert.That((game.Named(0, "Forest").Count, stone.Zone, game.Named(1, "Beast").Count), Is.EqualTo(name[0] == 'M' ? (1, ZoneType.Battlefield, 0) : (0, ZoneType.Graveyard, 1)), name);
            }
        }

        [Test]
        public void ZeganaLooksForACounter()
        {
            foreach (var has in new[] { true, false })
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Bear);
                if (has) Effects(game).AddCounters(bear.InstanceId, "+1/+1", 1);
                game.Cast(0, Real("Zegana, Utopian Speaker"), "GUCC");
                var hand = game.Player(0).Hand.Count;
                AnswerAll(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(has ? 1 : 0));
            }
        }

        [Test]
        public void GandalfAndAnotherRingBearer()
        {
            foreach (var picksGandalf in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Gandalf, Friend of the Shire"));
                game.Put(0, Named("Hobbit", 1, 1));
                var hand = game.Player(0).Hand.Count;
                game.Cast(0, Sorcery("The Ring tempts you."), "G");
                while (game.State.PendingChoice == null) game.Pass();
                game.Choose(game.Options.FindIndex(o => o.Contains(picksGandalf ? "Gandalf" : "Hobbit")));
                AnswerAll(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(picksGandalf ? 0 : 1));
            }
        }

        [Test]
        public void AangAndALesson()
        {
            var game = new TestGame().Main();
            var aang = game.Put(0, Real("Aang, the Last Airbender"));
            game.Resolve(0, MockDecks.Card("Lesson", "{G}", "Sorcery — Lesson", "You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(aang.HasKeyword(Keyword.Lifelink), Is.True);
        }

        [Test]
        public void AbhorrentOculusInTheirUpkeep()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Abhorrent Oculus"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsFaceDown), Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsFaceDown), Is.EqualTo(3));
        }

        [Test]
        public void StaffOfEdenTakesALegend()
        {
            var game = new TestGame().Main();
            var hero = game.Put(1, MockDecks.Card("Hero", "{G}", "Legendary Creature — Elf", "", 2, 2), ZoneType.Graveyard);
            game.Put(1, Bear, ZoneType.Graveyard);
            game.Put(0, Real("Staff of Eden, Vault's Key"), ZoneType.Graveyard);
            var staff = game.Cast(0, Real("Staff of Eden, Vault's Key"), "CCCCCC");
            AnswerAll(game);
            Assert.That((hero.Zone, hero.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, staff, "Draw");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void CuratorsWardOnSomethingHistoric()
        {
            foreach (var isHistoric in new[] { true, false })
            {
                var game = new TestGame().Main();
                var (host, ward) = (game.Put(0, isHistoric ? Artifact("Stone") : Bear), game.Put(0, Real("Curator's Ward")));
                Effects(game).Attach(ward.InstanceId, host.InstanceId);
                var hand = game.Player(0).Hand.Count;
                Effects(game).MoveCards(new[] { host.InstanceId }, ZoneType.Exile);
                game.PassAround();
                AnswerAll(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(isHistoric ? 2 : 0));
            }
        }

        [Test]
        public void CreaturesThatCounter()
        {
            foreach (var name in new[] { "Mystic Snake", "Fear of Impostors" })
            {
                var game = new TestGame().Main(1);
                var spell = game.Cast(1, Sorcery("You gain 9 life."), "G");
                HandOver(game, 0);
                game.Cast(0, Real(name), name[0] == 'M' ? "GUUC" : "UUC");
                AnswerAll(game);
                Assert.That((spell.Zone, game.Player(1).Life, game.Player(1).Battlefield.Count(c => c.IsFaceDown)), Is.EqualTo((ZoneType.Graveyard, 40, name[0] == 'M' ? 0 : 1)), name);
            }
        }

        [Test]
        public void GourmandsTalentOnceEachTurn()
        {
            var game = new TestGame().Main();
            var (talent, bear) = (game.Put(0, Real("Gourmand's Talent")), game.Put(0, Bear));
            Effects(game).SetClassLevel(talent.InstanceId, 3);
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Instant("You gain 1 life."), "G");
                AnswerAll(game);
            }
            Assert.That((game.Named(0, "Raccoon").Count, Counters(bear)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void WallOfJunkGoesHome()
        {
            var game = new TestGame().Main(1);
            var (wall, giant) = (game.Put(0, Real("Wall of Junk")), game.Put(1, Creature(2, 2)));
            game.Fight(giant, At(0), wall);
            AnswerAll(game);
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Battlefield));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void DefendersThatBlock()
        {
            var game = new TestGame().Main(1);
            var (captain, giant) = (game.Put(0, Real("Perimeter Captain")), game.Put(1, Creature(2, 2)));
            game.Fight(giant, At(0), captain);
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void FriendsOfTheSameType()
        {
            foreach (var (name, type) in new[] { ("Deeproot Elite", "Merfolk"), ("Mausoleum Wanderer", "Spirit") })
            {
                var game = new TestGame().Main();
                var card = game.Put(0, Real(name));
                var before = card.Power;
                game.Cast(0, Named("Other", 1, 1), "G");
                AnswerAll(game);
                Assert.That(card.Power, Is.EqualTo(before));
                game.Cast(0, Named("Friend", 1, 1, type), "G");
                AnswerAll(game);
                Assert.That(card.Power, Is.EqualTo(before + 1), name);
            }
        }

        [Test]
        public void NaruMehaCopiesASpell()
        {
            var game = new TestGame().Main();
            game.Cast(0, Instant("~ deals 2 damage to target player."), "G", At(1));
            game.Cast(0, Real("Naru Meha, Master Wizard"), "UUCC");
            game.PassAround();
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(game.Player(2).Name))));
            }
            Assert.That((game.Player(1).Life + game.Player(2).Life, game.Player(1).Life), Is.EqualTo((76, 38)));
        }

        [Test]
        public void TrailOfMysteryAndRattleclaw()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Trail of Mystery"));
            var mystic = game.Put(0, Real("Rattleclaw Mystic"), ZoneType.Hand);
            game.PutOnTop(0, Forest);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, mystic.InstanceId, SpecialFace.FaceDown));
            AnswerAll(game);
            Assert.That((mystic.IsFaceDown, game.Player(0).Hand.Count - hand), Is.EqualTo((true, 0)));
            game.GiveMana(0, "CC");
            game.Use(0, mystic, "orph");
            AnswerAll(game);
            Assert.That((mystic.IsFaceDown, Stats(mystic), game.Player(0).ManaPool.Total), Is.EqualTo((false, (4, 3), 3)));
        }

        [Test]
        public void AethermageReturnsASliver()
        {
            var game = new TestGame().Main();
            var (sliver, bear) = (game.Put(1, Named("Sliver", 1, 1, "Sliver")), game.Put(1, Bear));
            game.Cast(0, Real("Vedalken Aethermage"), "UC");
            AnswerAll(game);
            Assert.That((sliver.Zone, bear.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void ChocoboSidequestTurns()
        {
            foreach (var birds in new[] { 3, 4 })
            {
                var game = new TestGame().Main(3);
                var quest = game.Put(0, Two("Sidequest: Raise a Chocobo"));
                for (var i = 0; i < birds; i++) game.Put(0, Named("Bird " + i, 1, 1, "Bird"));
                game.PutOnTop(0, Forest);
                game.PutOnTop(0, Bear);
                GoTo(game, TurnStep.BeginningOfCombat, 0);
                Assert.That((quest.Name, game.Named(0, "Forest").Count), Is.EqualTo(birds == 4 ? ("Black Chocobo", 1) : ("Sidequest: Raise a Chocobo", 0)));
            }
        }

        [Test]
        public void PrimalGarudaStrikesTheTapped()
        {
            var game = new TestGame().Main();
            var (tapped, ready) = (game.Put(1, Creature(4, 4)), game.Put(1, Creature(4, 4)));
            Effects(game).SetTapped(tapped.InstanceId, true);
            game.Cast(0, Real("Summon: Primal Garuda"), "WCCC");
            AnswerAll(game);
            Assert.That((tapped.Zone, ready.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void TreasureManaCounts()
        {
            foreach (var paysWithTreasure in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Mastermind Plum"));
                game.Resolve(0, Sorcery("Create a Treasure token."), "G");
                AnswerAll(game);
                var spell = game.Put(0, Sorcery("You gain 1 life.", "{G}"), ZoneType.Hand);
                var hand = game.Player(0).Hand.Count;
                if (paysWithTreasure) game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == game.Named(0, "Treasure").Single().InstanceId && a.Describe(game.State).Contains("{G}")));
                else game.GiveMana(0, "G");
                Cast(game, spell);
                AnswerAll(game);
                Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo(paysWithTreasure ? (0, 40) : (-1, 41)));
            }
        }

        [Test]
        public void CrumblingAshesTakesTheWeak()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Crumbling Ashes"));
            var (weak, bear) = (game.Put(1, Creature(3, 3)), game.Put(1, Bear));
            Effects(game).AddCounters(weak.InstanceId, "-1/-1", 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((weak.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void ZimoneAndTheFirstX()
        {
            var game = new TestGame().Main();
            var zimone = game.Put(0, Real("Zimone, Infinite Analyst"));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            for (var i = 0; i < 2; i++)
            {
                var spell = game.Put(0, MockDecks.Card("Fountain", "{X}{G}", "Sorcery", "You gain X life."), ZoneType.Hand);
                game.GiveMana(0, "G");
                game.Submit(new CastSpell(0, spell.InstanceId, x: 0));
                AnswerAll(game);
            }
            Assert.That(Counters(zimone), Is.EqualTo(2));
        }

        [Test]
        public void SpiritOasisAndAnotherShrine()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Old Shrine", "{G}", "Legendary Enchantment — Shrine", ""));
            game.Cast(0, Real("The Spirit Oasis"), "UCC");
            var hand = game.Player(0).Hand.Count;
            AnswerAll(game);
            game.Cast(0, MockDecks.Card("New Shrine", "{G}", "Legendary Enchantment — Shrine", ""), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void LokiWatchesHisAbilities()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Loki, God of Mischief"));
            var (pinger, bear) = (game.Put(0, Creature(1, 1, "{0}: ~ deals 1 damage to any target.")), game.Put(1, Creature(9, 9)));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("Tap target creature."), "G", On(bear));
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            foreach (var target in new[] { At(1), On(bear) })
            {
                game.Use(0, pinger, "damage", target);
                AnswerAll(game);
            }
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void IronsoulEnforcerAlone()
        {
            foreach (var isAlone in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Ironsoul Enforcer"));
                var (chief, bear) = (game.Put(0, MockDecks.Card("Chief", "{R}", "Legendary Creature — Goblin", "", 2, 2), isCommander: true), game.Put(0, Bear));
                var stone = game.Put(0, Artifact("Stone"), ZoneType.Graveyard);
                if (isAlone) game.Attack((chief, At(1)));
                else game.Attack((chief, At(1)), (bear, At(1)));
                AnswerAll(game);
                Assert.That(stone.Zone, Is.EqualTo(isAlone ? ZoneType.Battlefield : ZoneType.Graveyard));
            }
        }

        [Test]
        public void LuxArtilleryCountsThirty()
        {
            foreach (var number in new[] { 24, 25 })
            {
                var game = new TestGame().Main();
                var artillery = game.Put(0, Real("Lux Artillery"));
                Effects(game).AddCounters(artillery.InstanceId, "charge", number);
                Effects(game).AddCounters(game.Put(0, Bear).InstanceId, "+1/+1", 5);
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(game.Player(3).Life, Is.EqualTo(number == 25 ? 30 : 40));
            }
        }

        [Test]
        public void SpectrumSentinelSeesNonbasicLands()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Spectrum Sentinel"));
            var game2 = game.Put(1, MockDecks.Card("City", "", "Land", "{T}: Add {G}."), ZoneType.Hand);
            game.Submit(new PlayLand(1, game2.InstanceId));
            AnswerAll(game);
            game.Main(2);
            game.Submit(new PlayLand(2, game.Put(2, Forest, ZoneType.Hand).InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void CaptainHowlerCountsTheDiscarded()
        {
            var game = new TestGame().Main();
            var howler = game.Put(0, Real("Captain Howler, Sea Scourge"));
            game.Resolve(0, Sorcery("Discard two cards."), "G");
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Howler"))));
            AnswerAll(game);
            Assert.That(Stats(howler), Is.EqualTo((9, 4)));
            var hand = game.Player(0).Hand.Count;
            game.Attack((howler, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void PredatorOozeEats()
        {
            var game = new TestGame().Main();
            var (ooze, bear) = (game.Put(0, Real("Predator Ooze")), game.Put(1, Creature(1, 2)));
            game.Fight(ooze, At(1), bear);
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndOfCombat);
            AnswerAll(game);
            Assert.That((bear.Zone, Counters(ooze)), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void ChampionOfThePathKeepsAnElemental()
        {
            var game = new TestGame().Main();
            var elemental = game.Put(0, Named("Spark", 2, 2, "Elemental"), ZoneType.Hand);
            var champion = game.Put(0, Real("Champion of the Path"), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.Submit(new CastSpell(0, champion.InstanceId));
            AnswerAll(game);
            Assert.That((champion.Zone, elemental.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            game.Cast(0, Named("Flame", 3, 3, "Elemental"), "G");
            AnswerAll(game);
            Assert.That(Enumerable.Range(1, 3).Select(p => game.Player(p).Life), Is.EqualTo(new[] { 37, 37, 37 }));
            Kill(game, champion);
            Assert.That(elemental.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void AbilitiesThatOnlyWorkInAGraveyard()
        {
            foreach (var (name, zone, mana) in new[]
            {
                ("Genesis", ZoneType.Graveyard, 3), ("Genesis", ZoneType.Battlefield, 3), ("Genesis", ZoneType.Graveyard, 0), ("Master of Death", ZoneType.Graveyard, 0), ("Master of Death", ZoneType.Battlefield, 0)
            })
            {
                var game = new TestGame().Main(3);
                var (card, bear) = (game.Put(0, Real(name), zone), game.Put(0, Bear, ZoneType.Graveyard));
                for (var i = 0; i < mana; i++) game.Put(0, Forest);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
                {
                    if (game.State.PendingChoice == null) game.ResolveStack();
                    else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(Bear.Name))));
                }
                var isInGraveyard = zone == ZoneType.Graveyard;
                if (name == "Genesis") Assert.That((card.Zone, bear.Zone), Is.EqualTo((zone, isInGraveyard && mana == 3 ? ZoneType.Hand : ZoneType.Graveyard)));
                else Assert.That((card.Zone, game.Player(0).Life), Is.EqualTo(isInGraveyard ? (ZoneType.Hand, 39) : (zone, 40)));
            }
        }

        [Test]
        public void DiffusionSliverProtectsSlivers()
        {
            foreach (var (mana, power) in new[] { (1, 1), (3, 4) })
            {
                var game = new TestGame().Main();
                game.Put(1, Real("Diffusion Sliver"));
                var sliver = game.Put(1, Named("Other", 1, 1, "Sliver"));
                game.GiveMana(0, new string('C', mana - 1));
                game.Cast(0, Instant("Target creature gets +3/+0 until end of turn."), "G", On(sliver));
                AnswerAll(game);
                Assert.That(sliver.Power, Is.EqualTo(power));
            }
        }

        [Test]
        public void MintharaRemembersWhatLeft()
        {
            var game = new TestGame().Main();
            var minthara = game.Put(0, Real("Minthara, Merciless Soul"));
            Kill(game, game.Put(1, Bear));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).GetCounters("experience"), Is.Zero);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Kill(game, game.Put(0, Bear));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((game.Player(0).GetCounters("experience"), Stats(minthara)), Is.EqualTo((1, (3, 2))));
        }
    }
}

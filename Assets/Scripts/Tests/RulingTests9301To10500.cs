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
    /// <summary>What the official rulings say about the cards ranked 9,301 to 10,500.</summary>
    public sealed class RulingTests9301To10500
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

        /// <summary>Answers all questions, before anything else resolves.</summary>
        private static void Answer(TestGame game, params string[] wanted)
        {
            for (var i = 0; i < 30 && game.State.PendingChoice != null; i++)
            {
                var options = game.Options;
                game.Choose(System.Math.Max(0, wanted.Select(w => options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
            }
        }

        /// <summary>A player casts a free instant, so that whatever counts spells sees one.</summary>
        private static TestGame CastFree(TestGame game, int player)
        {
            HandOver(game, player);
            game.Cast(player, Instant("You gain 1 life.", "{0}"), "");
            return game;
        }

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

        // ---------------------------------------------------------------- Places 9,301 to 9,370

        /// <summary>Changes the power of a creature until the end of the turn.</summary>
        private static void Shift(TestGame game, CardInstance card, int power)
        {
            if (power == 0) return;
            game.Resolve(0, Instant("Target creature gets " + (power < 0 ? "-" : "+") + System.Math.Abs(power) + (power < 0 ? "/-0" : "/+0") + " until end of turn.", "{0}"), "", On(card));
        }

        /// <summary>Attacks and goes on until blocks are declared, or until it is clear that nobody can block.</summary>
        private static void AttackUntilBlocks(TestGame game, params (CardInstance Attacker, GameTarget Target)[] attacks)
        {
            game.Attack(attacks);
            Finish(game);
            if (game.State.Step == TurnStep.DeclareAttackers) game.PassAround();
        }

        private static bool CanBlock(TestGame game, CardInstance blocker, CardInstance attacker) =>
            game.Engine.SubmitAction(new DeclareBlockers(blocker.ControllerId, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId))).IsAccepted;

        [TestCase(true)]
        [TestCase(false)]
        public void NahiriReturnsOnlyWhatIsStillThere(bool isStillThere)
        {
            var game = new TestGame().Main();
            var nahiri = game.Put(0, Real("Nahiri, the Harbinger"));
            Effects(game).AddCounters(nahiri.InstanceId, CounterType.Loyalty, 8);
            var relic = game.PutOnTop(0, Artifact("Relic"));
            game.Use(0, nahiri, "-8");
            Finish(game, "Relic");
            Assert.That((relic.Zone, relic.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)));
            if (!isStillThere) Kill(game, relic);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(relic.Zone, Is.EqualTo(isStillThere ? ZoneType.Hand : ZoneType.Graveyard));
        }

        [TestCase(0, 1, true)]
        [TestCase(0, 2, false)]
        [TestCase(-3, 1, false)]
        [TestCase(-3, -1, false)]
        [TestCase(-3, -2, true)]
        public void RancidRatsCompareNegativePower(int change, int blocker, bool canBlock)
        {
            var game = new TestGame().Main();
            var (rats, wall) = (game.Put(0, Real("Rancid Rats")), game.Put(1, Named("Wall", 1, 9)));
            Shift(game, rats, change);
            Shift(game, wall, blocker - 1);
            Assert.That((rats.Power, wall.Power), Is.EqualTo((1 + change, blocker)));
            AttackUntilBlocks(game, (rats, At(1)));
            Assert.That(CanBlock(game, wall, rats), Is.EqualTo(canBlock));
        }

        [Test]
        public void TimelessDragonIsExiledAtOnce()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Timeless Dragon"), ZoneType.Graveyard);
            game.GiveMana(0, "WWCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == dragon.InstanceId));
            Assert.That((dragon.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Exile, 1)));
            Finish(game);
            var token = game.Named(0, "Timeless Dragon").Single();
            Assert.That((token.IsToken, Stats(token), token.HasKeyword(Keyword.Flying), string.Join("", token.Effective.Colors), token.ManaValue, token.Effective.HasType("Dragon"), token.Effective.HasType("Zombie")),
                Is.EqualTo((true, (4, 4), true, "B", 0, true, true)));
        }

        [TestCase(2, false, 1)]
        [TestCase(1, false, 0)]
        [TestCase(1, true, 1)]
        public void SpinneretDoesNotHaveToAttack(int others, bool attacksItself, int counters)
        {
            var game = new TestGame().Main();
            var spinneret = game.Put(0, Real("Spinneret and Spiderling"));
            var attacks = Enumerable.Range(0, others).Select(i => (game.Put(0, Named("Spider " + i, 1, 1, "Spider")), At(1))).ToList();
            attacks.Add((game.Put(0, Bear), At(1)));
            if (attacksItself) attacks.Add((spinneret, At(1)));
            game.Attack(attacks.ToArray());
            Finish(game);
            Assert.That(Counters(spinneret), Is.EqualTo(counters));
        }

        [TestCase(3, 1, 1)]
        [TestCase(3, 2, 1)]
        [TestCase(2, 1, 0)]
        public void SpinneretAddsUpWhatItDealsAtOnce(int power, int toughness, int exiled)
        {
            var game = new TestGame().Main();
            var spinneret = game.Put(0, Real("Spinneret and Spiderling"));
            Effects(game).AddCounters(spinneret.InstanceId, CounterType.PlusOnePlusOne, power);
            Effects(game).Attach(game.Put(0, Equipment("Equipped creature has trample.")).InstanceId, spinneret.InstanceId);
            game.Fight(spinneret, At(1), game.Put(1, Named("Wall", 0, toughness)));
            game.PassAround();
            Answer(game);
            Finish(game);
            Assert.That((40 - game.Player(1).Life, game.State.Cards.Count(c => c.Zone == ZoneType.Exile)), Is.EqualTo((power + 1 - toughness, exiled)));
            if (exiled == 0) return;
            var card = game.State.Cards.Single(c => c.Zone == ZoneType.Exile);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId), Is.True, "It may be played during the next turn too.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId), Is.False);
        }

        [Test]
        public void SutinaChoosesTheCreatureAfterTheLandIsReturned()
        {
            var game = new TestGame().Main();
            var sutina = game.Put(0, Real("Sutina, Speaker of the Tajuru"));
            var land = game.Put(0, Forest);
            var bear = game.Put(0, Bear);
            game.Attack((sutina, At(1)));
            game.PassAround();
            Answer(game, "Forest", "Return", "Yes");
            Assert.That((land.Zone, game.State.Stack.Count, game.State.Stack.Last().Targets.Count), Is.EqualTo((ZoneType.Hand, 1, 1)));
            Finish(game);
            Assert.That(Counters(sutina) + Counters(bear), Is.EqualTo(1));
        }

        [Test]
        public void NivMizzetRebornTakesOneCardForEachColorPair()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            foreach (var cost in new[] { "{W}{U}", "{W}{U}{B}", "{B}{W}", "{1}{W}{U}", "{W}", "{R}{G}", "{3}", "{G/U}", "{G}", "{B}" }) game.PutOnTop(0, MockDecks.Card("Card " + cost, cost, "Sorcery", ""));
            var eleventh = game.Player(0).Library[10];
            game.Resolve(0, Real("Niv-Mizzet Reborn"), "WUBRG");
            game.PassAround();
            var asked = 0;
            for (; game.State.PendingChoice != null; asked++) game.Choose(0);
            var hand = game.Player(0).Hand.Select(c => c.Name).OrderBy(n => n).ToList();
            Assert.That(hand.Where(n => !n.EndsWith("{W}{U}")), Is.EqualTo(new[] { "Card {B}{W}", "Card {G/U}", "Card {R}{G}" }));
            Assert.That(hand.Count(n => n.EndsWith("{W}{U}")), Is.EqualTo(1), "Only one of the two white and blue cards.");
            Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 6).All(c => c.Name.StartsWith("Card ")), Is.True, "The rest is on the bottom.");
            Assert.That(game.Player(0).Library[0], Is.SameAs(eleventh));
        }

        [Test]
        public void EmberheartChallengerSeesACopyThatTargetsIt()
        {
            var game = new TestGame().Main();
            var (mouse, bear) = (game.Put(0, Real("Emberheart Challenger")), game.Put(0, Bear));
            game.Cast(0, Instant("Target creature gets +0/+3 until end of turn.", "{0}"), "", On(bear));
            var bolt = game.State.Stack.First();
            game.Cast(0, Instant("Copy target instant or sorcery spell. You may choose new targets for the copy.", "{0}"), "", GameTarget.Card(bolt.SourceCardId));
            while (game.State.PendingChoice == null) game.PassAround();
            Answer(game, "Emberheart");
            Assert.That(game.State.Stack.Last().SourceCardId, Is.EqualTo(mouse.InstanceId), "Valiant resolves before the copy.");
            Finish(game);
            Assert.That(game.State.Cards.Count(c => c.Zone == ZoneType.Exile && c.Name == "Forest"), Is.EqualTo(1));
            game.Cast(0, Instant("Target creature gets +0/+3 until end of turn.", "{0}"), "", On(mouse));
            Finish(game);
            Assert.That(game.State.Cards.Count(c => c.Zone == ZoneType.Exile && c.Name == "Forest"), Is.EqualTo(1), "Only for the first time each turn.");
        }

        [Test]
        public void BiogenicUpgradeLosesTheCountersOfAnIllegalTarget()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Named("First", 1, 1)), game.Put(0, Named("Second", 1, 1)));
            Effects(game).AddCounters(second.InstanceId, CounterType.PlusOnePlusOne, 3);
            var spell = game.Put(0, Real("Biogenic Upgrade"), ZoneType.Hand);
            game.GiveMana(0, "GGCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Answer(game, "2 for First", "First", "Second", "No target", "Done", "No more");
            Assert.That(string.Join(",", game.State.Stack.Single().Shares), Does.StartWith("2,1"));
            Effects(game).MoveCard(first.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(Counters(second), Is.EqualTo(8), "One more, and then all of them are doubled.");
        }

        [TestCase("Bear", true)]
        [TestCase("Goblin", false)]
        public void RaiseTheDraugrStillReturnsTheOtherCard(string subtype, bool isLegal)
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Named("Second", 1, 1, subtype), ZoneType.Graveyard));
            var spell = game.Put(0, Real("Raise the Draugr"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            var cast = new CastSpell(0, spell.InstanceId, targets: new[] { On(first), On(second) }, modes: new[] { 1 });
            if (!isLegal)
            {
                game.AssertRejected(cast, "");
                return;
            }
            game.Submit(cast);
            Effects(game).MoveCard(first.InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand)));
        }

        [Test]
        public void UbaMaskGivesTheCardsOnlyForThisTurn()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Uba Mask"));
            game.Resolve(0, Sorcery("Draw a card."), "G");
            var card = game.State.Cards.Single(c => c.Zone == ZoneType.Exile);
            bool CanPlay(int player) => LegalActionGenerator.GetLegalActions(game.State, player).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId);
            Assert.That((game.Player(0).Hand.Count, card.IsFaceDown, CanPlay(0)), Is.EqualTo((0, false, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            var theirs = game.State.Cards.Single(c => c.Zone == ZoneType.Exile && c.OwnerId == 1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<PlayLand>().Any(a => a.CardId == theirs.InstanceId), Is.True, "Whoever draws may play it.");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((CanPlay(0), card.Zone, game.State.Cards.Count(c => c.Zone == ZoneType.Exile)), Is.EqualTo((false, ZoneType.Exile, 5)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CorpseConnoisseurIsExiledEvenWithoutItsAbilities(bool leavesEarlier)
        {
            var game = new TestGame().Main();
            var connoisseur = game.Put(0, Real("Corpse Connoisseur"), ZoneType.Graveyard);
            game.GiveMana(0, "BCCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == connoisseur.InstanceId));
            Finish(game, "Don't", "No");
            Assert.That((connoisseur.Zone, connoisseur.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)));
            Effects(game).Attach(game.Put(1, Aura("Enchant creature\nEnchanted creature loses all abilities.")).InstanceId, connoisseur.InstanceId);
            game.Notice();
            Assert.That(connoisseur.HasKeyword(Keyword.Haste), Is.False);
            if (leavesEarlier) Effects(game).MoveCard(connoisseur.InstanceId, ZoneType.Hand);
            else
            {
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
            }
            Assert.That(connoisseur.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [TestCase(1, 3, true)]
        [TestCase(2, 2, false)]
        public void WidowsWalkOnlyCountsDeclaredAttackers(int attackers, int power, bool hasDeathtouch)
        {
            var game = new TestGame().Main();
            var room = game.Put(0, Two("Derelict Attic"));
            Effects(game).UnlockDoor(room.InstanceId, 2);
            game.Notice();
            var bear = game.Put(0, Bear);
            var attacks = new[] { bear, game.Put(0, Named("Other", 1, 1)) }.Take(attackers).Select(c => (c, At(1))).ToArray();
            game.Attack(attacks);
            if (attackers == 2) Effects(game).RemoveFromCombat(attacks[1].c.InstanceId);
            Finish(game);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((power, hasDeathtouch)));
        }

        [TestCase(0, 10, 10)]
        [TestCase(-7, -4, 10)]
        public void GrunnDoublesANegativePower(int change, int power, int toughness)
        {
            var game = new TestGame().Main();
            var grunn = game.Put(0, Real("Grunn, the Lonely King"));
            Shift(game, grunn, change);
            game.Attack((grunn, At(1)));
            Finish(game);
            Assert.That(Stats(grunn), Is.EqualTo((power, toughness)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ShallowGraveExilesOnlyWhatIsStillThere(bool isStillThere)
        {
            var game = new TestGame().Main();
            var older = game.Put(0, Bear, ZoneType.Graveyard);
            var top = game.Put(0, Named("Top", 3, 3), ZoneType.Graveyard);
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Resolve(0, Real("Shallow Grave"), "BC");
            Assert.That((top.Zone, older.Zone, top.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, true)));
            if (!isStillThere) Kill(game, top);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(top.Zone, Is.EqualTo(isStillThere ? ZoneType.Exile : ZoneType.Graveyard));
        }

        [TestCase("counter", 1)]
        [TestCase("none", 0)]
        [TestCase("base", 0)]
        [TestCase("star", 0)]
        [TestCase("bonus", 1)]
        [TestCase("bonus of nothing", 0)]
        public void JasonBrightComparesWithTheBasePower(string how, int cards)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Jason Bright, Glowing Prophet"));
            for (var i = 0; i < 3; i++) game.Put(1, Artifact("Relic"));
            var zombie = game.Put(0, how == "star" ? TestCards.WithStats(MockDecks.Creature("Star", "{B}", "Zombie", 0, 0, "Star's power and toughness are each equal to the number of artifacts on the battlefield."), "*", "*")
                : how.StartsWith("bonus") ? MockDecks.Creature("Bonus", "{B}", "Zombie", 0, 3, "This creature gets +1/+0 for each " + (how == "bonus" ? "artifact" : "enchantment") + " on the battlefield.")
                : Named("Zombie", 2, 2, "Zombie"));
            if (how == "counter") Effects(game).AddCounters(zombie.InstanceId, CounterType.PlusOnePlusOne, 1);
            if (how == "base") Effects(game).Attach(game.Put(0, Real("Almost Perfect")).InstanceId, zombie.InstanceId);
            game.Notice();
            if (how == "star" || how == "bonus") Assert.That(zombie.Power, Is.EqualTo(3));
            Effects(game).Sacrifice(new[] { zombie.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ZoralineChoosesTheCardAfterPaying(bool pays)
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Artifact("Relic", 3), ZoneType.Graveyard);
            game.Resolve(0, Real("Zoraline, Cosmos Caller"), "WBC");
            game.Notice();
            if (pays) game.GiveMana(0, "WB");
            Assert.That(game.State.Stack.Last().Targets, Is.Empty);
            game.PassAround();
            if (pays) Answer(game, "Yes", "Pay", "{W}{B}");
            Finish(game);
            Assert.That((card.Zone, game.Player(0).Life, card.GetCounters("finality")), Is.EqualTo((pays ? ZoneType.Battlefield : ZoneType.Graveyard, pays ? 38 : 40, pays ? 1 : 0)));
            if (!pays) return;
            Kill(game, card);
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void KreshCountsThePowerThatTheCreatureLastHad()
        {
            var game = new TestGame().Main();
            var kresh = game.Put(0, Real("Kresh the Bloodbraided"));
            var bear = game.Put(1, Bear);
            Shift(game, bear, 3);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            Kill(game, bear);
            Assert.That(Counters(kresh), Is.EqualTo(6));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NikoCopiesTheCreatureAsItWas(bool isStillThere)
        {
            var game = new TestGame().Main();
            var niko = game.Resolve(0, Real("Niko, Light of Hope"), "WUCC");
            Finish(game);
            niko.SummoningSickness = false;
            Assert.That(game.Named(0, "Shard").Count, Is.EqualTo(2));
            var shards = game.Named(0, "Shard");
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.GiveMana(0, "CC");
            game.Use(0, niko, "Exile target", On(bear));
            if (!isStillThere) Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
            Finish(game);
            if (!isStillThere)
            {
                Assert.That(shards.All(s => s.Name == "Shard" && !s.IsCreature), Is.True);
                return;
            }
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(shards.All(s => s.Name == "Bear" && Stats(s) == (2, 2) && s.IsToken && !s.Effective.HasType("Shard")), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(shards.All(s => s.Name == "Shard" && !s.IsCreature), Is.True, "Until the next end step.");
            Finish(game);
            Assert.That((bear.Zone, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void PucasMischiefNeedsAPairThatFits()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Puca's Mischief"));
            var (cheap, dear) = (game.Put(0, Artifact("Cheap", 1)), game.Put(0, Artifact("Dear", 6)));
            var (theirs, larger) = (game.Put(1, Artifact("Theirs", 3)), game.Put(2, Artifact("Larger", 5)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.Options.Any(o => o.Contains("Cheap")), Is.False, "Nothing of the opponents costs as little.");
            game.Say("Puca's Mischief");
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Single().Targets[1]), Is.EqualTo((true, On(theirs))), "The enchantment itself costs 4, so only one thing fits.");
            Finish(game, "Yes");
            Assert.That((theirs.ControllerId, larger.ControllerId, cheap.ControllerId, dear.ControllerId, game.Named(1, "Puca's Mischief").Count), Is.EqualTo((0, 2, 0, 0, 1)));
        }

        [Test]
        public void PucasMischiefDoesNothingWithoutBothTargets()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Puca's Mischief"));
            var (dear, theirs) = (game.Put(0, Artifact("Dear", 6)), game.Put(1, Artifact("Theirs", 3)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Say("Dear");
            Assert.That(game.State.Stack.Single().Targets.Count, Is.EqualTo(2));
            Effects(game).MoveCard(theirs.InstanceId, ZoneType.Graveyard);
            Finish(game, "Yes");
            Assert.That(dear.ControllerId, Is.EqualTo(0));
        }

        [Test]
        public void OutnumberCountsWhenItResolves()
        {
            var game = new TestGame().Main();
            var wall = game.Put(1, Named("Wall", 0, 9));
            for (var i = 0; i < 2; i++) game.Put(0, Bear);
            game.Cast(0, Real("Outnumber"), "R", On(wall));
            game.Put(0, Bear);
            Finish(game);
            Assert.That(wall.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void YidrisGivesCascadeAsOftenAsItsAbilityResolved()
        {
            var game = new TestGame().Main();
            var yidris = game.Put(0, Real("Yidris, Maelstrom Wielder"));
            Effects(game).Attach(game.Put(0, Equipment("Equipped creature has double strike.")).InstanceId, yidris.InstanceId);
            foreach (var name in new[] { "One", "Two", "Three" }) game.PutOnTop(0, MockDecks.Card(name, "{1}", "Sorcery", "You gain 1 life."));
            game.Fight(yidris, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Kill(game, yidris);
            Assert.That(game.Player(1).Life, Is.EqualTo(30));
            game.Cast(0, Sorcery("You gain 10 life.", "{2}"), "CC");
            Answer(game);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3), "The spell and cascade twice.");
            Finish(game, "Cast", "Yes");
            Assert.That(game.Player(0).Life, Is.EqualTo(52), "The spells from cascade are cast from exile and have none.");
        }

        [Test]
        public void YidrisCascadesBelowTheManaValueWithX()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Yidris, Maelstrom Wielder"));
            game.Fight(game.Named(0, "Yidris, Maelstrom Wielder").Single(), At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.PutOnTop(0, MockDecks.Card("Three", "{3}", "Sorcery", "You gain 1 life."));
            var spell = game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Finish(game, "Cast", "Yes");
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [Test]
        public void AstralDriftWaitsForTheNextEndStepAndResolvesBeforeTheDraw()
        {
            var game = new TestGame().Main();
            var (bear, drift) = (game.Put(1, Bear), game.Put(0, Real("Astral Drift"), ZoneType.Hand));
            game.Put(0, Real("Astral Drift"));
            game.AdvanceTo(TurnStep.EndStep);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "WCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == drift.InstanceId));
            Answer(game, "Bear");
            Assert.That(game.State.Stack.Count, Is.EqualTo(3), "The cycling ability and both cards.");
            game.PassAround();
            Answer(game, "Yes", "Exile");
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, hand - 1)), "Nothing is drawn yet.");
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, hand)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [TestCase(2, true)]
        [TestCase(1, false)]
        public void CountervailingWindsCountsWhenItResolvesWithoutItself(int mana, bool isPaid)
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Sorcery("You gain 5 life."), "G");
            game.GiveMana(0, new string('C', mana));
            game.Pass();
            game.Put(1, Bear, ZoneType.Graveyard);
            game.Cast(1, Real("Countervailing Winds"), "UCC", GameTarget.Card(spell.InstanceId));
            game.Put(1, Bear, ZoneType.Graveyard);
            game.PassAround();
            Answer(game, "Pay", "Yes");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo(isPaid ? (45, 0) : (40, mana)));
        }

        [TestCase(false, 0, 2)]
        [TestCase(true, 5, 2)]
        public void IronscaleHydraGetsOneCounterForEachCreature(bool cannotBePrevented, int damage, int counters)
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Ironscale Hydra"));
            if (cannotBePrevented) game.Put(1, Enchantment("Combat damage that would be dealt by creatures you control can't be prevented."));
            game.Fight(hydra, At(1), game.Put(1, Named("One", 3, 9)), game.Put(1, Named("Two", 2, 9)));
            game.PassAround();
            Finish(game);
            Assert.That((hydra.Zone, hydra.DamageMarked, Counters(hydra)), Is.EqualTo((ZoneType.Battlefield, damage, counters)), "The counters are there before the game looks for deadly damage.");
        }

        [TestCase(0, true, 0, 40)]
        [TestCase(3, true, 3, 37)]
        [TestCase(3, false, 3, 40)]
        public void BalinDrawsAsManyAsWereDiscarded(int cards, bool hasStory, int hand, int life)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < cards; i++) game.Put(0, Bear, ZoneType.Hand);
            if (hasStory) for (var i = 0; i < 3; i++) game.Put(0, Artifact("Relic " + i));
            game.Resolve(0, Real("Balin, Loremaster"), "RRCCC");
            Finish(game, "Yes", "Discard");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, game.Player(1).Life), Is.EqualTo((hand, cards, life)));
        }

        [Test]
        public void BalinDrawsNothingWhenNothingIsDiscarded()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Hand);
            game.Resolve(0, Real("Balin, Loremaster"), "RRCCC");
            Finish(game, "Don't", "No");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((3, 0)));
        }

        [TestCase(2, true)]
        [TestCase(1, false)]
        public void TheHungerTideRisesTakesXAsNothing(int sacrificed, bool isFound)
        {
            var game = new TestGame().Main();
            var hydra = game.PutOnTop(0, MockDecks.Creature("Hydra", "{X}{G}{G}", "Hydra", 1, 1));
            var saga = game.Put(0, Real("The Hunger Tide Rises"));
            for (var i = 0; i < 3; i++) game.Put(0, Bear);
            Effects(game).AddCounters(saga.InstanceId, "lore", 3);
            game.Notice();
            Finish(game);
            var insects = game.Named(0, "Insect").Count;
            Effects(game).AddCounters(saga.InstanceId, "lore", 1);
            game.Notice();
            game.PassAround();
            for (var i = 0; i < sacrificed; i++) game.Say("Bear");
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                var wanted = game.Options.FindIndex(o => o.Contains("Hydra") || o == "Done" || o.Contains("No more") || o.Contains("library"));
                game.Choose(System.Math.Max(0, wanted));
            }
            Finish(game);
            Assert.That((insects, hydra.Zone), Is.EqualTo((3, isFound ? ZoneType.Battlefield : ZoneType.Library)));
        }

        [TestCase("Shapesharer")]
        [TestCase("Bear")]
        public void ShapesharerNeedsBothTargets(string gone)
        {
            var game = new TestGame().Main();
            var (sharer, bear) = (game.Put(0, Real("Shapesharer")), game.Put(1, Bear));
            var other = game.Put(0, Creature(1, 1, "Changeling", "Shapeshifter"));
            game.GiveMana(0, "UCC");
            game.Use(0, sharer, "becomes a copy", On(other), On(bear));
            Effects(game).MoveCard((gone == "Bear" ? bear : other).InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(other.Name, Is.Not.EqualTo("Bear"));
        }

        [Test]
        public void ShapesharerCopiesUntilTheNextTurnAndKeepsOtherEffects()
        {
            var game = new TestGame().Main();
            var (sharer, bear) = (game.Put(0, Real("Shapesharer")), game.Put(1, Bear));
            var clone = game.Put(1, Named("Clone", 1, 1));
            Effects(game).BecomeCopy(clone.InstanceId, bear.FaceToCopy, Duration.Permanent);
            Effects(game).AddCounters(clone.InstanceId, CounterType.PlusOnePlusOne, 4);
            Shift(game, sharer, 3);
            game.GiveMana(0, "UCC");
            game.Use(0, sharer, "becomes a copy", On(sharer), On(clone));
            Finish(game);
            Assert.That((sharer.Name, Stats(sharer), sharer.Effective.HasType("Shapeshifter")), Is.EqualTo(("Bear", (5, 2), false)));
            GoTo(game, TurnStep.EndStep, 3);
            Assert.That((sharer.Name, Stats(sharer)), Is.EqualTo(("Bear", (2, 2))));
            GoTo(game, TurnStep.Upkeep, 0);
            Assert.That((sharer.Name, Stats(sharer)), Is.EqualTo(("Shapesharer", (1, 1))));
        }

        [Test]
        public void ShapesharerAsACopyOfAFaceDownCreatureIsNotFaceDown()
        {
            var game = new TestGame().Main();
            var (sharer, hidden) = (game.Put(0, Real("Shapesharer")), game.Put(1, Bear, ZoneType.Hand));
            foreach (var request in Effects(game).PutFaceDown(hidden.InstanceId, 1, false)) Assert.Fail(request.Prompt);
            game.GiveMana(0, "UCC");
            game.Use(0, sharer, "becomes a copy", On(sharer), On(hidden));
            Finish(game);
            Assert.That((sharer.IsFaceDown, Stats(sharer), sharer.ManaValue, sharer.Effective.Colors.Count, sharer.Effective.HasType("Shapeshifter"), sharer.Effective.Activated.Count, sharer.IsCreature),
                Is.EqualTo((false, (2, 2), 0, 0, false, 0, true)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ACopyOfAFaceDownCreatureHasOnlyItsWard(bool isCloaked)
        {
            var game = new TestGame().Main();
            var hidden = game.Put(1, Bear, ZoneType.Hand);
            foreach (var request in Effects(game).PutFaceDown(hidden.InstanceId, 1, isCloaked)) Assert.Fail(request.Prompt);
            game.Cast(0, Sorcery("Create a token that's a copy of target creature."), "GCC", On(hidden));
            Finish(game, "Pay", "Yes");
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.GiveMana(0, "GGGG");
            Assert.That((Stats(token), token.IsFaceDown, token.HasKeyword("Ward {2}"), token.Effective.Activated.Count, CanUse(game, token), token.Definition.Name.Contains("Bear")),
                Is.EqualTo(((2, 2), false, isCloaked, 0, false, false)));
        }

        [Test]
        public void DemonicPactRemembersTheModesForWhoeverControlsIt()
        {
            var game = new TestGame().Main(3);
            var pact = game.Put(0, Real("Demonic Pact"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.Options.Count, Is.EqualTo(4));
            game.Choose(0);
            game.Say("P1");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).CounterStackItem(game.State.Stack.Single().Id);
            Take(game, 1, pact);
            var second = game.Put(1, Real("Demonic Pact"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var counts = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                if (game.Options.Any(o => o.Contains("Draw two"))) counts.Add(game.Options.Count);
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Draw two"))));
            }
            Assert.That(counts.OrderBy(c => c), Is.EqualTo(new[] { 3, 4 }), "The mode of a countered ability was chosen too, but only for that one.");
            Assert.That(second.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void DemonicPactEndsWithTheLastMode()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Demonic Pact"));
            for (var turn = 0; turn < 3; turn++)
            {
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game);
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
            Assert.That(game.State.IsGameOver || !game.State.LivingPlayers.Any(p => p.PlayerId == 0), Is.False);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(game.State.LivingPlayers.Any(p => p.PlayerId == 0), Is.False, "You read the whole contract, right?");
        }

        [Test]
        public void UthrosPsionicistCountsItself()
        {
            var game = new TestGame().Main();
            var spell = Sorcery("You gain 1 life.", "{3}");
            game.Resolve(0, Real("Uthros Psionicist"), "UCC");
            game.Resolve(0, spell, "C");
            var third = game.Put(0, spell, ZoneType.Hand);
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, third.InstanceId), "");
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void DawnsReflectionGivesTheManaToTheControllerOfTheLand()
        {
            var game = new TestGame().Main(1);
            var land = game.Put(1, Forest);
            Effects(game).Attach(game.Put(0, Real("Dawn's Reflection")).InstanceId, land.InstanceId);
            game.Submit(new TapForMana(1, land.InstanceId, 0));
            Answer(game);
            Assert.That((game.Player(0).ManaPool.Total, game.Player(1).ManaPool.Total), Is.EqualTo((0, 3)));
        }

        [TestCase(0, 42)]
        [TestCase(1, 40)]
        public void PullFromTheGraveNeedsNoTargetsButThoseItHas(int targets, int life)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Pull from the Grave"), "BCC", Enumerable.Repeat(On(bear), targets).ToArray());
            Answer(game, "No target");
            Effects(game).MoveCard(bear.InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(life));
        }

        [Test]
        public void AlmostPerfectFollowsTheOrderOfTime()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Instant("Target creature has base power and toughness 1/1 until end of turn.", "{0}"), "", On(bear));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Real("Almost Perfect"), "GWCCCC", On(bear));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo(((10, 11), true)));
            game.Resolve(0, Instant("Target creature has base power and toughness 1/1 until end of turn.", "{0}"), "", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((2, 2)));
        }

        [Test]
        public void GeyadroneDihadaIsProtectedFromCorruption()
        {
            var game = new TestGame().Main(1);
            var dihada = game.Put(0, Real("Geyadrone Dihada"));
            var (corrupted, other) = (game.Put(1, Bear), game.Put(1, Named("Other", 3, 3)));
            Effects(game).AddCounters(corrupted.InstanceId, "corruption", 1);
            var shooter = game.Put(1, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            Effects(game).AddCounters(shooter.InstanceId, "corruption", 1);
            game.AssertRejected(new ActivateAbility(1, shooter.InstanceId, 0, new[] { On(dihada) }), "");
            game.Attack((corrupted, On(dihada)), (other, On(dihada)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(dihada.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(dihada.GetCounters(CounterType.Loyalty), Is.EqualTo(1), "It has 4, and only the creature without a counter hurts it.");
            Kill(game, dihada);
            Assert.That(corrupted.GetCounters("corruption"), Is.EqualTo(1));
        }

        [Test]
        public void DevoutChaplainNeedsTwoOtherHumansThatMayBeNew()
        {
            var game = new TestGame().Main();
            var chaplain = game.Put(0, Real("Devout Chaplain"));
            var relic = game.Put(1, Artifact("Relic"));
            var first = game.Put(0, Named("First", 1, 1, "Human"));
            Assert.That(CanUse(game, chaplain), Is.False, "It cannot tap itself for both parts of the cost.");
            var second = game.Put(0, Named("Second", 1, 1, "Human"));
            first.SummoningSickness = second.SummoningSickness = true;
            chaplain.SummoningSickness = true;
            Assert.That(CanUse(game, chaplain), Is.False);
            chaplain.SummoningSickness = false;
            game.Use(0, chaplain, "Exile target", On(relic));
            Finish(game);
            Assert.That((relic.Zone, first.IsTapped, second.IsTapped), Is.EqualTo((ZoneType.Exile, true, true)));
        }

        [TestCase(0, false)]
        [TestCase(1, true)]
        public void HornedLochWhaleEntersTappedInTheTurnsOfOthers(int turn, bool isTapped)
        {
            var game = new TestGame().Main(turn);
            HandOver(game, 0);
            var whale = game.Resolve(0, Two("Horned Loch-Whale"), "UUCCCC");
            Assert.That((whale.Zone, whale.IsTapped), Is.EqualTo((ZoneType.Battlefield, isTapped)));
        }

        [TestCase("top", true)]
        [TestCase("bottom", false)]
        public void LagoonBreachLetsTheOwnerChoose(string place, bool isFirst)
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Bear);
            Take(game, 2, bear);
            GoTo(game, TurnStep.PrecombatMain, 2);
            game.Attack((bear, At(0)));
            HandOver(game, 0);
            var whale = game.Put(0, Two("Horned Loch-Whale"), ZoneType.Hand);
            game.GiveMana(0, "UC");
            game.Submit(new CastSpell(0, whale.InstanceId, whale.PlayableFaces.Last(), new[] { On(bear) }));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Answer(game, place, char.ToUpper(place[0]) + place.Substring(1));
            var library = game.Player(1).Library;
            Assert.That((library[0] == bear, library[library.Count - 1] == bear, whale.Zone), Is.EqualTo((isFirst, !isFirst, ZoneType.Exile)));
        }

        [TestCase("hand", 1)]
        [TestCase("library", 2)]
        [TestCase("cast from library", 2)]
        [TestCase("exiled from library", 1)]
        public void FblthpLooksWhereItCameFrom(string from, int cards)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var fblthp = from == "hand" ? null : game.PutOnTop(0, Real("Fblthp, the Lost"));
            if (from == "library")
            {
                foreach (var request in Effects(game).PutOntoBattlefield(fblthp.InstanceId, 0, false)) Assert.Fail(request.Prompt);
                game.Notice();
            }
            else if (from == "hand") game.Resolve(0, Real("Fblthp, the Lost"), "UC");
            else
            {
                if (from == "cast from library") game.Put(0, Enchantment("You may play lands and cast spells from the top of your library."));
                else game.Resolve(0, Sorcery("Exile the top card of your library. You may play that card this turn."), "G");
                game.GiveMana(0, "UC");
                game.Submit(new CastSpell(0, fblthp.InstanceId));
            }
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void FblthpGetsLostBeforeTheSpellResolves()
        {
            var game = new TestGame().Main();
            var fblthp = game.Put(0, Real("Fblthp, the Lost"));
            game.Resolve(0, Creature(1, 1, "{T}: Untap target creature."), "G");
            game.Cast(0, Instant("Target creature gets +1/+1 until end of turn. You gain 5 life."), "G", On(fblthp));
            Finish(game);
            Assert.That((fblthp.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Library, 40)));
        }

        [Test]
        public void QuirionBeastcallerKeepsTheDivisionOfItsCounters()
        {
            var game = new TestGame().Main();
            var caller = game.Put(0, Real("Quirion Beastcaller"));
            var (first, second) = (game.Put(0, Named("First", 1, 1)), game.Put(0, Named("Second", 1, 1)));
            Effects(game).AddCounters(caller.InstanceId, CounterType.PlusOnePlusOne, 3);
            Effects(game).Destroy(new[] { caller.InstanceId });
            game.Notice();
            Answer(game, "2 for First", "First", "Second", "No target");
            Assert.That(string.Join(",", game.State.Stack.Single().Shares), Does.StartWith("2,1"));
            Effects(game).MoveCard(first.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(Counters(second), Is.EqualTo(1));
        }

        [TestCase(6, 4)]
        [TestCase(3, 3)]
        [TestCase(0, 0)]
        public void GandalfGoesToTheBottomOfASmallLibrary(int cards, int place)
        {
            var game = new TestGame().Main();
            var gandalf = game.Put(0, Real("Gandalf, White Rider"));
            Effects(game).MoveCards(game.Player(0).Library.Skip(cards).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Effects(game).Destroy(new[] { gandalf.InstanceId });
            Finish(game, "Yes", "Put");
            Assert.That(game.Player(0).Library.ToList().IndexOf(gandalf), Is.EqualTo(place));
        }

        [TestCase("before", 1)]
        [TestCase("after", 0)]
        [TestCase("killed", 1)]
        public void MaxsonsTrainingLooksWhenAttackersAreDeclared(string when, int counters)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Elder Arthur Maxson"));
            Effects(game).CreateTokens(0, Named("Squire", 1, 1), 1, false);
            var squire = game.Named(0, "Squire").Single();
            squire.SummoningSickness = false;
            var bear = game.Put(0, Named("Bigger", when == "after" ? 1 : 2, 2));
            game.Attack((squire, At(1)), (bear, At(1)));
            if (when == "after") Shift(game, bear, 5);
            if (when == "killed") Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game);
            Assert.That(Counters(squire), Is.EqualTo(counters));
        }

        [Test]
        public void ActOfAggressionTakesUntappedCreaturesAndCanBePaidWithLife()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var spell = game.Put(0, Real("Act of Aggression"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) }));
            Finish(game);
            Assert.That((bear.ControllerId, bear.HasKeyword(Keyword.Haste), game.Player(0).Life), Is.EqualTo((0, true, 36)));
        }

        [Test]
        public void HobbitsStingCountsACreatureThatIsFoodTwice()
        {
            var game = new TestGame().Main();
            var wall = game.Put(1, Named("Wall", 0, 9));
            game.Put(0, MockDecks.Card("Living Food", "{1}", "Artifact Creature — Food Golem", "", 1, 1));
            game.Put(0, Bear);
            game.Put(0, MockDecks.Card("Bread", "{1}", "Artifact — Food", ""));
            game.Resolve(0, Real("Hobbit's Sting"), "WC", On(wall));
            Assert.That(wall.DamageMarked, Is.EqualTo(4));
        }

        [Test]
        public void CelestialUnicornCountsEachCreatureWithLifelink()
        {
            var game = new TestGame().Main();
            var unicorn = game.Put(0, Real("Celestial Unicorn"));
            var (first, second) = (game.Put(0, Creature(3, 3, "Trample\nLifelink")), game.Put(0, Creature(2, 2, "Lifelink")));
            var blocker = game.Put(1, Bear);
            AttackUntilBlocks(game, (first, At(1)), (second, At(2)));
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, first.InstanceId)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Life, Counters(unicorn)), Is.EqualTo((45, 2)));
            game.Resolve(0, Sorcery("You gain 1 life for each creature you control."), "G");
            Finish(game);
            Assert.That((game.Player(0).Life, Counters(unicorn)), Is.EqualTo((48, 3)));
        }

        // ---------------------------------------------------------------- Places 9,371 to 9,450

        [Test]
        public void GrimaOnlyStopsTheLife()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Gríma Wormtongue"));
            var hand = game.Player(1).Hand.Count;
            game.Resolve(1, Sorcery("You gain 3 life. Draw a card."), "G");
            game.Resolve(1, Sorcery("Your life total becomes 50."), "G");
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count - hand), Is.EqualTo((40, 1)));
            game.Resolve(1, Sorcery("Your life total becomes 10."), "G");
            Assert.That(game.Player(1).Life, Is.EqualTo(10));
        }

        [TestCase("legendary", 1)]
        [TestCase("copy of a legendary", 1)]
        [TestCase("legendary as a copy", 0)]
        [TestCase("ordinary", 0)]
        public void GrimaLooksHowTheCreatureLastWas(string which, int armies)
        {
            var game = new TestGame().Main();
            var grima = game.Put(0, Real("Gríma Wormtongue"));
            var (king, bear) = (game.Put(1, MockDecks.Card("King", "{G}", "Legendary Creature — Human", "", 1, 1)), game.Put(1, Bear));
            var victim = game.Put(0, which.StartsWith("legendary") ? MockDecks.Card("Queen", "{G}", "Legendary Creature — Human", "", 1, 1) : Bear);
            if (which == "copy of a legendary") Effects(game).BecomeCopy(victim.InstanceId, king.FaceToCopy, Duration.Permanent);
            if (which == "legendary as a copy") Effects(game).BecomeCopy(victim.InstanceId, bear.FaceToCopy, Duration.Permanent);
            game.Use(0, grima, "Sacrifice another", At(2));
            Finish(game);
            Assert.That((victim.Zone, game.Player(2).Life, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Army") && Counters(c) == 2)), Is.EqualTo((ZoneType.Graveyard, 39, armies)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SamutsSprintDoesNotScryWithoutItsTarget(bool isLegal)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Samut's Sprint"), "R", On(bear));
            if (!isLegal) Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(game.State.History.Any(e => e.Type == TriggerType.Scries), Is.EqualTo(isLegal));
        }

        [Test]
        public void EtherealValkyrieGivesASecondForetellCost()
        {
            foreach (var mana in new[] { "GG", "R" })
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                game.Put(0, Enchantment("Whenever you foretell a card, you gain 7 life."));
                var card = game.Put(0, MockDecks.Card("Seer", "{1}{G}{G}", "Sorcery", "You gain 2 life.\nForetell {R}"), ZoneType.Hand);
                game.Resolve(0, Real("Ethereal Valkyrie"), "WUCCCC");
                Finish(game, "Seer");
                Assert.That((card.Zone, card.IsKnownTo(0), card.IsKnownTo(1), game.Player(0).Life), Is.EqualTo((ZoneType.Exile, true, false, 40)), "Nobody has foretold it.");
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
                game.GiveMana(0, mana);
                var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == card.InstanceId).ToList();
                Assert.That(cast, Is.Not.Empty, mana);
                game.Submit(cast[0]);
                Finish(game);
                Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((42, 0)), mana);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SquirrelSanctuaryOnlyReturnsFromTheBattlefield(bool isStillThere)
        {
            var game = new TestGame().Main();
            var (sanctuary, bear) = (game.Put(0, Real("Squirrel Sanctuary")), game.Put(0, Bear));
            game.GiveMana(0, "C");
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (!isStillThere) Effects(game).Destroy(new[] { sanctuary.InstanceId });
            Finish(game, "Yes", "Pay");
            Assert.That(sanctuary.Zone, Is.EqualTo(isStillThere ? ZoneType.Hand : ZoneType.Graveyard));
        }

        [Test]
        public void TombstoneStairwellFollowsTheWorldRule()
        {
            var game = new TestGame().Main();
            var first = game.Put(0, Real("Tombstone Stairwell"));
            game.Notice();
            var second = game.Put(1, Real("Tombstone Stairwell"));
            game.Notice();
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void TombstoneStairwellMakesNothingWhenItIsGone()
        {
            var game = new TestGame().Main(3);
            var stairwell = game.Put(0, Real("Tombstone Stairwell"));
            game.Put(0, Bear, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "Cumulative upkeep and the Zombies.");
            Effects(game).Destroy(new[] { stairwell.InstanceId });
            Finish(game);
            Assert.That(game.State.Players.Sum(p => p.Battlefield.Count(c => c.IsToken)), Is.Zero);
        }

        [Test]
        public void TombspawnAreDestroyedUnderAnyNameAndController()
        {
            var game = new TestGame().Main();
            var stairwell = game.Put(0, Real("Tombstone Stairwell"));
            for (var i = 0; i < 2; i++) game.Put(1, Bear, ZoneType.Graveyard);
            game.Put(2, Bear, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game);
            var tokens = game.State.Players.SelectMany(p => p.Battlefield).Where(c => c.Name == "Tombspawn").ToList();
            Assert.That(string.Join(",", tokens.Select(t => t.ControllerId)), Is.EqualTo("1,1,2"));
            Effects(game).BecomeCopy(tokens[0].InstanceId, game.Put(3, Named("Other", 5, 5)).FaceToCopy, Duration.Permanent);
            Take(game, 3, tokens[2]);
            var regenerating = game.Put(1, Instant("Regenerate target creature.", "{0}"), ZoneType.Hand);
            HandOver(game, 1);
            game.Submit(new CastSpell(1, regenerating.InstanceId, targets: new[] { On(tokens[1]) }));
            Finish(game);
            Effects(game).Destroy(new[] { stairwell.InstanceId });
            Finish(game);
            Assert.That(tokens.Any(t => t.Zone == ZoneType.Battlefield), Is.False);
        }

        [Test]
        public void PropagatorDroneComparesAgainAndEachEvolveForItself()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Propagator Drone"));
            game.Put(0, Real("Propagator Drone"));
            Effects(game).CreateTokens(0, Named("Squire", 2, 2), 1, false);
            var squire = game.Named(0, "Squire").Single();
            var wide = game.Resolve(0, Creature(1, 3), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "One for each Drone.");
            Shift(game, wide, 2);
            Shift(game, wide, 0);
            game.Resolve(0, Instant("Target creature gets +0/-2 until end of turn.", "{0}"), "", On(wide));
            Assert.That(Stats(wide), Is.EqualTo((3, 1)));
            game.PassAround();
            Assert.That(Counters(squire), Is.EqualTo(1), "Now its power is greater.");
            Finish(game);
            Assert.That(Counters(squire), Is.EqualTo(1), "The second one compares with a 3/3.");
        }

        [TestCase(2, 0, 2)]
        [TestCase(2, 1, 0)]
        [TestCase(3, 0, 0)]
        public void SerraRedeemerLooksAsTheCreatureEnters(int power, int counters, int added)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Serra Redeemer"));
            var card = Creature(power, 3, counters > 0 ? "This creature enters with a +1/+1 counter on it." : "");
            var creature = game.Resolve(0, card, "G");
            if (added > 0)
            {
                Assert.That(game.State.Stack.Count, Is.EqualTo(1));
                Shift(game, creature, 5);
            }
            Finish(game);
            Assert.That(Counters(creature), Is.EqualTo(counters + added));
        }

        [Test]
        public void MassDiminishChangesWhatIsThereUntilTheNextTurn()
        {
            var game = new TestGame().Main();
            var hexproof = game.Put(1, Creature(4, 4, "Hexproof"));
            var hurt = game.Put(1, Named("Hurt", 5, 5));
            Effects(game).AddCounters(hexproof.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).DealDamage(hexproof.InstanceId, On(hurt), 1);
            game.Resolve(0, Real("Mass Diminish"), "UC", At(1));
            var later = game.Put(1, Named("Later", 3, 3));
            Finish(game);
            Assert.That((Stats(hexproof), hurt.Zone, Stats(later)), Is.EqualTo(((2, 2), ZoneType.Graveyard, (3, 3))));
            game.Resolve(0, Instant("Target creature has base power and toughness 7/7 until end of turn.", "{0}"), "", On(later));
            GoTo(game, TurnStep.PrecombatMain, 3);
            Assert.That(Stats(hexproof), Is.EqualTo((2, 2)));
            GoTo(game, TurnStep.Upkeep, 0);
            Assert.That(Stats(hexproof), Is.EqualTo((5, 5)));
        }

        [Test]
        public void MassDiminishLastsUntilTheTurnOfAPlayerWhoLeftWouldBegin()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Named("Large", 4, 4));
            game.Resolve(0, Real("Mass Diminish"), "UC", At(1));
            game.Submit(new Concede(0));
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((1, 1)));
            GoTo(game, TurnStep.PrecombatMain, 3);
            Assert.That(Stats(bear), Is.EqualTo((1, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
        }

        [Test]
        public void MysteriousStrangerNeedsTwoExiledCards()
        {
            foreach (var graves in new[] { 1, 2 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < graves; i++) game.Put(i, Sorcery("You gain 3 life."), ZoneType.Graveyard);
                game.Put(3, Bear, ZoneType.Graveyard);
                game.Cast(0, Real("Mysterious Stranger"), "RRCC");
                Finish(game, "Cast nothing");
                Assert.That((game.Player(0).Life, game.State.Players.Sum(p => p.Exile.Count)), Is.EqualTo((40, graves)), "The copy that nobody casts is gone.");
            }
        }

        [TestCase(5, 3)]
        [TestCase(2, 2)]
        [TestCase(0, 0)]
        public void CelebornCountsTheCardsThatAreReallyThere(int library, int bonus)
        {
            var game = new TestGame().Main();
            var celeborn = game.Put(0, Real("Celeborn the Wise"));
            Effects(game).MoveCards(game.Player(0).Library.Skip(library).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Resolve(0, Sorcery("Scry 3."), "G");
            Finish(game);
            Assert.That(Stats(celeborn), Is.EqualTo((3 + bonus, 3 + bonus)));
        }

        [Test]
        public void CelebornScriesOnceForAllAttackers()
        {
            var game = new TestGame().Main();
            var celeborn = game.Put(0, Real("Celeborn the Wise"));
            game.Attack((celeborn, At(1)), (game.Put(0, Named("One", 1, 1, "Elf")), At(2)), (game.Put(0, Named("Two", 1, 1, "Elf")), At(3)));
            Finish(game);
            Assert.That(Stats(celeborn), Is.EqualTo((4, 4)));
        }

        [TestCase("Yes", 1, 3, 1)]
        [TestCase("Don't", 0, 6, 3)]
        public void GiantOpportunityTakesOnlyTwoFoods(string answer, int giants, int foods, int start)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < (answer == "Yes" ? 5 : 3); i++) game.Put(0, MockDecks.Card("Food", "{0}", "Artifact — Food", ""));
            game.Resolve(0, Real("Giant Opportunity"), "GCC");
            Finish(game, answer, answer == "Yes" ? "Food" : "No");
            Assert.That((game.Named(0, "Giant").Count, game.Named(0, "Food").Count), Is.EqualTo((giants, foods)));
        }

        [Test]
        public void DestinedConfrontationCountsNegativePower()
        {
            var game = new TestGame().Main();
            var (weak, strong) = (game.Put(1, Named("Weak", 0, 5)), game.Put(1, Named("Strong", 6, 6)));
            Shift(game, weak, -2);
            var (small, big) = (game.Put(0, Named("Small", 4, 4)), game.Put(0, Named("Big", 5, 5)));
            game.Cast(0, Real("Destined Confrontation"), "WWCC");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            var isUntouched = new System.Func<bool>(() => new[] { weak, strong, small, big }.All(c => c.Zone == ZoneType.Battlefield));
            Assert.That(AnswerFirst(game, isUntouched, "Small", "Weak", "Strong"), Is.EqualTo("0,1"));
            Finish(game);
            Assert.That((weak.Zone, strong.Zone, small.Zone, big.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [TestCase(0, 0)]
        [TestCase(2, 2)]
        public void RampagingWarMammothUsesXOfItsCycling(int x, int destroyed)
        {
            var game = new TestGame().Main();
            var relics = Enumerable.Range(0, 3).Select(i => game.Put(1, Artifact("Relic " + i))).ToList();
            var mammoth = game.Put(0, Real("Rampaging War Mammoth"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "RCC" + new string('C', x));
            game.Submit(new ActivateAbility(0, mammoth.InstanceId, 0, x: x));
            Finish(game, "Relic 0", "Relic 1", "Relic 2");
            Assert.That((mammoth.Zone, relics.Count(r => r.Zone == ZoneType.Graveyard), game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, destroyed, hand)));
        }

        [Test]
        public void SporesowerThallidHelpsEveryFungus()
        {
            var game = new TestGame().Main(3);
            var thallid = game.Put(0, Real("Sporesower Thallid"));
            var (plain, theirs) = (game.Put(0, Named("Plain", 1, 1, "Fungus")), game.Put(1, Named("Theirs", 1, 1, "Fungus")));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((thallid.GetCounters("spore"), plain.GetCounters("spore"), theirs.GetCounters("spore")), Is.EqualTo((1, 1, 0)));
        }

        [TestCase("changes later", 6)]
        [TestCase("is gone", 9)]
        public void AshrootAnimistsBonusIsFixed(string what, int power)
        {
            var game = new TestGame().Main();
            var (animist, bear) = (game.Put(0, Real("Ashroot Animist")), game.Put(0, Bear));
            game.Attack((animist, At(1)));
            if (what == "is gone")
            {
                Shift(game, animist, 3);
                Kill(game, animist);
            }
            Finish(game);
            if (what == "changes later") Shift(game, animist, 3);
            Assert.That((bear.Power, bear.Toughness, bear.HasKeyword(Keyword.Trample)), Is.EqualTo((power, power, true)));
        }

        [Test]
        public void PanopticMirrorPaysForBothHalvesAndCopiesOne()
        {
            var game = new TestGame().Main();
            var mirror = game.Put(0, Real("Panoptic Mirror"));
            var split = game.Put(0, new CardDefinition
            {
                Name = "Win // Lose", Layout = "split", TypeLine = "Sorcery // Sorcery", ManaCost = "{G} // {1}{G}",
                CardFaces = new[]
                {
                    new CardFace { Name = "Win", ManaCost = "{G}", TypeLine = "Sorcery", OracleText = "You gain 5 life." },
                    new CardFace { Name = "Lose", ManaCost = "{1}{G}", TypeLine = "Sorcery", OracleText = "Target player loses 5 life." }
                }
            }, ZoneType.Hand);
            var other = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, mirror.InstanceId, 0, x: 3));
            Finish(game, "Exile", "Win", "Yes");
            Assert.That((split.Zone, other.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand)));
            GoTo(game, TurnStep.PrecombatMain, 3);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game, "Lose", "P2", "Copy", "Yes");
            Assert.That((game.Player(0).Life, game.Player(2).Life, split.Zone), Is.EqualTo((40, 35, ZoneType.Exile)));
        }

        [Test]
        public void PanopticMirrorTriggersOnceAndSeesWhatIsImprintedInResponse()
        {
            var game = new TestGame().Main();
            var mirror = game.Put(0, Real("Panoptic Mirror"));
            GoTo(game, TurnStep.PrecombatMain, 3);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var spell = game.Put(0, Instant("You gain 5 life."), ZoneType.Hand);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, mirror.InstanceId, 0, x: 1));
            Finish(game, "Exile", "Copy", "Cast", "Yes");
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 45)));
        }

        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(0, 0)]
        public void CallOfTheDeathDwellerPutsBothCountersWhereYouLike(int targets, int returned)
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, MockDecks.Creature("Hydra", "{X}{G}{G}", "Hydra", 1, 1), ZoneType.Graveyard);
            var small = game.Put(0, MockDecks.Creature("Small", "{G}", "Beast", 1, 1), ZoneType.Graveyard);
            var spell = game.Put(0, Real("Call of the Death-Dweller"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            var chosen = new[] { hydra, small }.Take(targets).ToArray();
            game.Submit(new CastSpell(0, spell.InstanceId, targets: chosen.Select(On).ToArray()));
            Answer(game, "No target");
            Finish(game, "Hydra");
            Assert.That(new[] { hydra, small }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(returned));
            if (targets == 0) return;
            Assert.That((hydra.HasKeyword(Keyword.Deathtouch), hydra.HasKeyword("Menace"), small.HasKeyword(Keyword.Deathtouch), small.HasKeyword("Menace")), Is.EqualTo((true, true, false, false)));
        }

        [Test]
        public void CallOfTheDeathDwellerNeedsATotalOfThree()
        {
            var game = new TestGame().Main();
            var cards = new[] { "{1}{G}", "{1}{B}" }.Select(cost => game.Put(0, MockDecks.Creature("Two " + cost, cost, "Beast", 1, 1), ZoneType.Graveyard)).ToList();
            var spell = game.Put(0, Real("Call of the Death-Dweller"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: cards.Select(On).ToArray()), "");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(cards[0]) }));
        }

        [TestCase("tapped", true)]
        [TestCase("taxed for one player", true)]
        [TestCase("taxed for all", true)]
        [TestCase("none", false)]
        public void FurygaleFlockingAttacksOnlyWhereItCan(string how, bool maySkip)
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Furygale Flocking"), "RRCCCCCCCC");
            Finish(game);
            var elementals = game.Named(0, "Elemental");
            Assert.That(elementals.Count, Is.EqualTo(6));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            if (how == "tapped") foreach (var one in elementals.Take(2)) Effects(game).SetTapped(one.InstanceId, true);
            if (how == "taxed for one player") game.Put(1, Enchantment("Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."));
            if (how == "taxed for all") for (var i = 1; i < 4; i++) game.Put(i, Enchantment("Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            // The first two are for P1, the next for P2 and the last for P3.
            var attacks = elementals.Skip(2).Select((e, i) => new AttackDeclaration(e.InstanceId, At(2 + i / 2))).ToArray();
            var result = game.Engine.SubmitAction(new DeclareAttackers(0, how == "taxed for all" ? new AttackDeclaration[0] : attacks));
            Assert.That(result.IsAccepted, Is.EqualTo(maySkip), result.Error);
        }

        [Test]
        public void FurygaleFlockingCostsLessForSpellsInTheGraveyard()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 9; i++) game.Put(0, i % 2 == 0 ? Sorcery("You gain 1 life.") : Instant("You gain 1 life."), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Furygale Flocking"), "RR");
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero, "Only the generic part gets cheaper.");
        }

        [Test]
        public void LilianasReaverMakesAZombieAlsoForAnEmptyHand()
        {
            var game = new TestGame().Main();
            var reaver = game.Put(0, Real("Liliana's Reaver"));
            EmptyHand(game, 1);
            game.Fight(reaver, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Named(0, "Zombie").Count, game.Named(0, "Zombie").All(z => z.IsTapped)), Is.EqualTo((1, true)));
        }

        [Test]
        public void BalthorTheDefiledReturnsTheRedAndTheBlackOnesOnly()
        {
            var game = new TestGame().Main();
            var balthor = game.Put(0, Real("Balthor the Defiled"));
            Assert.That(Stats(balthor), Is.EqualTo((2, 2)));
            var black = game.Put(0, MockDecks.Creature("Black", "{B}", "Beast", 1, 1), ZoneType.Graveyard);
            var red = game.Put(1, MockDecks.Creature("Red", "{R}", "Minion", 1, 1), ZoneType.Graveyard);
            var green = game.Put(1, MockDecks.Creature("Green", "{G}", "Beast", 1, 1), ZoneType.Graveyard);
            var sorcery = game.Put(1, MockDecks.Card("Wish", "{B}", "Sorcery", ""), ZoneType.Graveyard);
            game.GiveMana(0, "BBB");
            game.Use(0, balthor, "Exile");
            Finish(game);
            Assert.That((black.ControllerId, red.ControllerId, black.Zone, red.Zone), Is.EqualTo((0, 1, ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That((balthor.Zone, green.Zone, sorcery.Zone, Stats(red)), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, ZoneType.Graveyard, (1, 1))));
            Effects(game).MoveCard(balthor.InstanceId, ZoneType.Graveyard);
            game.GiveMana(0, "BBB");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == balthor.InstanceId), Is.False);
        }

        [TestCase("0", 0, "3,2,0,0")]
        [TestCase("13", 13, "0,0,0,0")]
        [TestCase("2", 2, "1,0,0,0")]
        public void ByInvitationOnlyLetsEverybodyChooseFirst(string number, int count, string left)
        {
            var game = new TestGame().Main();
            var creatures = new[] { 0, 0, 0, 1, 1 }.Select((p, i) => game.Put(p, Named("Guest " + i, 1, 1))).ToList();
            game.Cast(0, Real("By Invitation Only"), "WWCCC");
            game.PassAround();
            Assert.That((game.Options.First(), game.Options.Last(), game.Options.Count), Is.EqualTo(("0", "13", 14)));
            game.Choose(count);
            AnswerFirst(game, () => creatures.All(c => c.Zone == ZoneType.Battlefield), "Guest");
            Finish(game);
            Assert.That(string.Join(",", Enumerable.Range(0, 4).Select(p => creatures.Count(c => c.OwnerId == p && c.Zone == ZoneType.Battlefield))), Is.EqualTo(left), number);
        }

        [Test]
        public void PrognosticSphinxCanBeProtectedWhileItIsTapped()
        {
            var game = new TestGame().Main();
            var sphinx = game.Put(0, Real("Prognostic Sphinx"));
            Effects(game).SetTapped(sphinx.InstanceId, true);
            game.Put(0, Forest, ZoneType.Hand);
            game.Use(0, sphinx, "hexproof");
            Finish(game);
            Assert.That((sphinx.IsTapped, sphinx.HasKeyword("Hexproof")), Is.EqualTo((true, true)));
        }

        [TestCase("itself", ZoneType.Battlefield)]
        [TestCase("no creature", ZoneType.Graveyard)]
        [TestCase("other controller", ZoneType.Battlefield)]
        [TestCase("a creature itself", ZoneType.Graveyard)]
        public void GraftedWargearLooksWhenItBecomesUnattached(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, MockDecks.Card("Living Relic", "{1}", "Artifact Creature — Golem", "", 2, 2));
            var gear = game.Put(0, Real("Grafted Wargear"));
            game.Use(0, gear, "Equip", On(walker));
            Finish(game);
            Assert.That(Stats(walker), Is.EqualTo((5, 4)));
            if (how == "itself") game.Use(0, gear, "Equip", On(walker));
            if (how == "no creature") Effects(game).AddContinuousEffect(new ContinuousEffect(new[] { walker }, new Modification { RemoveTypes = new[] { "Creature" } }, Duration.EndOfTurn, 0));
            if (how == "other controller")
            {
                Take(game, 1, walker);
                Assert.That(gear.AttachedToId, Is.EqualTo((int?)walker.InstanceId));
                game.Use(0, gear, "Equip", On(game.Put(0, Bear)));
            }
            if (how == "a creature itself") Effects(game).AddContinuousEffect(new ContinuousEffect(new[] { gear }, new Modification { AddTypes = new[] { "Creature" }, SetPower = 3, SetToughness = 3 }, Duration.EndOfTurn, 0));
            game.Notice();
            Finish(game);
            Assert.That(walker.Zone, Is.EqualTo(zone));
        }

        [TestCase("smaller later", 5, false)]
        [TestCase("gone", 5, true)]
        [TestCase("no Phyrexian any more", 5, true)]
        public void VulpineHarvesterAddsThePowerWhenItResolves(string how, int cost, bool isReturned)
        {
            var game = new TestGame().Main();
            var (fox, other) = (game.Put(0, Real("Vulpine Harvester")), game.Put(0, Named("Drone", 2, 2, "Phyrexian")));
            var relic = game.Put(0, Artifact("Engine", cost), ZoneType.Graveyard);
            game.Attack((fox, At(1)), (other, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (how == "smaller later") Shift(game, other, -1);
            if (how == "gone") Effects(game).Destroy(new[] { other.InstanceId });
            if (how == "no Phyrexian any more") Effects(game).BecomeCopy(other.InstanceId, game.Put(1, Bear).FaceToCopy, Duration.Permanent);
            Finish(game);
            Assert.That(relic.Zone, Is.EqualTo(isReturned ? ZoneType.Battlefield : ZoneType.Graveyard));
        }

        [TestCase(1, true)]
        [TestCase(5, false)]
        public void TrapjawTyrantExilesNothingWhenItDies(int damage, bool isExiled)
        {
            var game = new TestGame().Main();
            var (tyrant, bear) = (game.Put(0, Real("Trapjaw Tyrant")), game.Put(1, Bear));
            var (aura, gear) = (game.Put(1, Aura("Enchant creature")), game.Put(1, Equipment("Equipped creature gets +1/+1.")));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            Effects(game).Attach(gear.InstanceId, bear.InstanceId);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).DealDamage(bear.InstanceId, On(tyrant), damage);
            Finish(game);
            Assert.That((bear.Zone == ZoneType.Exile, aura.Zone, gear.Zone, tyrant.Zone), Is.EqualTo((isExiled, isExiled ? ZoneType.Graveyard : ZoneType.Battlefield, ZoneType.Battlefield, isExiled ? ZoneType.Battlefield : ZoneType.Graveyard)));
            if (!isExiled) return;
            Kill(game, tyrant);
            Assert.That((bear.Zone, Counters(bear), gear.AttachedToId.HasValue), Is.EqualTo((ZoneType.Battlefield, 0, false)));
        }

        [Test]
        public void DwarvenBloodboilerTapsItselfAtOnce()
        {
            var game = new TestGame().Main();
            var dwarf = game.Resolve(0, Real("Dwarven Bloodboiler"), "RRR");
            Assert.That(dwarf.SummoningSickness, Is.True);
            game.Use(0, dwarf, "+2/+0", On(dwarf));
            Finish(game);
            Assert.That((dwarf.IsTapped, dwarf.Power), Is.EqualTo((true, 4)));
        }

        // ---------------------------------------------------------------- Creatures that have to attack (508.1c, 508.1d, 701.15b)

        private static string AttackError(TestGame game, CardInstance creature, GameTarget target) =>
            ActionRules.GetAttackerError(game.State, creature.ControllerId, new AttackDeclaration(creature.InstanceId, target));

        private static CardDefinition Goad => Sorcery("Goad target creature.");
        private const string Propaganda = "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you.";

        /// <summary>A creature of P0 that these opponents have goaded, in the attack step of P0.</summary>
        private static CardInstance GoadedBy(TestGame game, params int[] opponents)
        {
            var bear = game.Put(0, Bear);
            foreach (var player in opponents)
            {
                game.Main(player);
                game.Resolve(player, Goad, "G", On(bear));
            }
            return bear;
        }

        [Test]
        public void AGoadedCreatureAttacksAPlayerAndNotAPlaneswalker()
        {
            var game = new TestGame();
            var bear = GoadedBy(game, 1);
            var walker = game.Put(2, Planeswalker(5));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((AttackError(game, bear, At(1)) == null, AttackError(game, bear, At(2)) == null, AttackError(game, bear, On(walker)) == null), Is.EqualTo((false, true, false)));
            Assert.That(AttackError(game, bear, On(walker)), Does.Contain("has to attack P2 or P3, because it is goaded"));
        }

        [Test]
        public void ACreatureThatEverybodyHasGoadedStillAttacksAPlayer()
        {
            var game = new TestGame();
            var bear = GoadedBy(game, 1, 2, 3);
            var walker = game.Put(2, Planeswalker(5));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((AttackError(game, bear, At(1)) == null, AttackError(game, bear, At(3)) == null, AttackError(game, bear, On(walker)) == null), Is.EqualTo((true, true, false)));
            game.AssertRejected(new DeclareAttackers(0), "has to attack");
        }

        [Test]
        public void AGoadedCreatureMayAttackAnybodyWhenTheOthersCostMana()
        {
            var game = new TestGame();
            var bear = GoadedBy(game, 1);
            var walker = game.Put(1, Planeswalker(5));
            for (var i = 2; i < 4; i++) game.Put(i, Enchantment(Propaganda));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((AttackError(game, bear, At(1)) == null, AttackError(game, bear, On(walker)) == null), Is.EqualTo((true, true)));
            game.AssertRejected(new DeclareAttackers(0), "has to attack");
            game.Put(1, Enchantment("Creatures can't attack you or planeswalkers you control unless their controller pays {2} for each creature they control that's attacking you."));
            game.Submit(new DeclareAttackers(0));
        }

        [Test]
        public void ACreatureThatHasToAttackAlsoAttacksAPlaneswalker()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Creature(2, 2, "This creature attacks each combat if able."));
            game.Put(1, Enchantment("Creatures can't attack you."));
            var walker = game.Put(1, Planeswalker(5));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(AttackError(game, bear, At(1)), Is.Not.Null);
            game.AssertRejected(new DeclareAttackers(0), "has to attack");
            var offered = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>().ToList();
            Assert.That(offered.Count, Is.GreaterThan(0));
            Assert.That(offered.All(o => o.Attacks.Single().Target == On(walker)), Is.True);
            game.Submit(new BasicBot(0).Choose(game.State));
            Assert.That(IsAttacking(game, bear), Is.True);
        }

        [Test]
        public void TheOnlyCreatureThatMayAttackIsTheOneThatHasTo()
        {
            var game = new TestGame().Main();
            var (bear, forced) = (game.Put(0, Bear), game.Put(0, Creature(2, 2, "This creature attacks each combat if able.")));
            game.Put(1, Enchantment("No more than one creature can attack each combat."));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0), "has to attack");
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, At(1))), "has to attack");
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, At(1)), new AttackDeclaration(forced.InstanceId, At(1))), "");
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(forced.InstanceId, At(1))));
        }

        // ---------------------------------------------------------------- Places 9,430 to 9,450

        [TestCase("Bolt", ZoneType.Battlefield)]
        [TestCase("Instant there", ZoneType.Graveyard)]
        public void TarmogoyfGrowsBeforeTheGameLooksAtItsDamage(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var goyf = game.Put(0, Real("Tarmogoyf"));
            game.Put(1, MockDecks.Card("Construct", "{1}", "Artifact Creature — Construct", "", 1, 1), ZoneType.Graveyard);
            game.Put(1, MockDecks.Card("Other Construct", "{1}", "Legendary Artifact Creature — Construct", "", 1, 1), ZoneType.Graveyard);
            if (how == "Instant there") game.Put(2, Instant("You gain 1 life."), ZoneType.Graveyard);
            Assert.That(Stats(goyf), Is.EqualTo(how == "Bolt" ? (2, 3) : (3, 4)), "Two types, and Legendary is none.");
            var damage = goyf.Toughness;
            game.Resolve(0, Instant($"Target creature gets +0/+0 until end of turn. This spell deals {damage} damage to that creature.", "{0}"), "", On(goyf));
            Finish(game);
            Assert.That(goyf.Zone, Is.EqualTo(zone));
        }

        [Test]
        public void TarmogoyfCountsItselfInTheGraveyard()
        {
            var game = new TestGame().Main();
            var goyf = game.Put(0, Real("Tarmogoyf"), ZoneType.Graveyard);
            Assert.That(Stats(goyf), Is.EqualTo((1, 2)));
            game.Put(1, MockDecks.Card("Tribal", "{1}", "Kindred Instant — Goblin", ""), ZoneType.Graveyard);
            Assert.That(Stats(goyf), Is.EqualTo((3, 4)));
        }

        [TestCase("opponent", true)]
        [TestCase("permanent", true)]
        [TestCase("nobody", false)]
        [TestCase("says no", false)]
        public void IrohGivesNothingAwayWithoutBothTargets(string gone, bool isAsked)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Iroh, Tea Master"));
            var forest = game.Put(0, Forest);
            var lent = game.Put(0, Artifact("Lent"));
            Take(game, 2, lent);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Answer(game, "P1", "Forest");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (gone == "opponent") game.Submit(new Concede(1));
            if (gone == "permanent") Effects(game).MoveCard(forest.InstanceId, ZoneType.Hand);
            if (isAsked)
            {
                Finish(game, "Yes");
                Assert.That((game.Named(0, "Ally").Count, forest.ControllerId), Is.EqualTo((0, 0)));
                return;
            }
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "Only now you decide.");
            game.Choose(gone == "nobody" ? 0 : 1);
            Finish(game);
            var allies = game.Named(0, "Ally");
            Assert.That((allies.Count, forest.ControllerId), Is.EqualTo(gone == "nobody" ? (1, 1) : (0, 0)));
            if (gone == "nobody") Assert.That(Counters(allies[0]), Is.EqualTo(2), "The Forest, and what another opponent has.");
        }

        [Test]
        public void EliteScaleguardBolstersWithoutATarget()
        {
            var game = new TestGame().Main();
            var small = game.Put(0, Creature(1, 1, "Protection from white"));
            var guard = game.Cast(0, Real("Elite Scaleguard"), "WCCCC");
            game.PassAround();
            Assert.That(game.State.Stack.Single().Targets, Is.Empty);
            var smaller = game.Put(0, Creature(1, 1, "Shroud"));
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "Both have the least toughness when it resolves.");
            Answer(game, "Shroud");
            Finish(game);
            Assert.That((Counters(small), Counters(smaller), Counters(guard)), Is.EqualTo((0, 2, 0)));
            var (first, second) = (game.Put(1, Named("Theirs", 2, 2)), game.Put(2, Named("Other", 2, 2)));
            smaller.SummoningSickness = false;
            game.Attack((smaller, At(1)));
            Finish(game);
            Assert.That((first.IsTapped, second.IsTapped), Is.EqualTo((true, false)), "Only of the defending player.");
        }

        [TestCase(0, ZoneType.Graveyard)]
        [TestCase(-1, ZoneType.Battlefield)]
        public void IntrepidHeroLooksAtThePowerAgain(int change, ZoneType zone)
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Real("Intrepid Hero"));
            var (giant, small) = (game.Put(1, Named("Giant", 4, 4)), game.Put(1, Named("Small", 3, 3)));
            game.AssertRejected(new ActivateAbility(0, hero.InstanceId, 0, new[] { On(small) }), "");
            game.Use(0, hero, "Destroy", On(giant));
            Shift(game, giant, change);
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(zone));
        }

        [Test]
        public void KangeesLieutenantHelpsWhoeverFliesWhenItResolves()
        {
            var game = new TestGame().Main();
            var lieutenant = game.Put(0, Real("Kangee's Lieutenant"));
            var (later, home, walker) = (game.Put(0, Named("Later", 1, 1)), game.Put(0, Creature(1, 1, "Flying")), game.Put(0, Named("Walker", 1, 1)));
            game.Attack((lieutenant, At(1)), (later, At(1)), (walker, At(1)));
            var fly = Instant("Target creature gains flying until end of turn.", "{0}");
            game.Resolve(0, fly, "", On(later));
            Finish(game);
            game.Resolve(0, fly, "", On(walker));
            Effects(game).AddContinuousEffect(new ContinuousEffect(new[] { later }, new Modification { RemovesAbilities = true }, Duration.EndOfTurn, 0));
            Assert.That((lieutenant.Power, later.Power, home.Power, walker.Power), Is.EqualTo((2, 2, 1, 1)));
        }

        [Test]
        public void DogmeatReturnsAnyAuraAndSeesEnchantedAttackers()
        {
            var game = new TestGame().Main();
            var aura = game.Put(0, Aura("Enchant creature"), ZoneType.Graveyard);
            var dogmeat = game.Resolve(0, Real("Dogmeat, Ever Loyal"), "RGW");
            Finish(game);
            Assert.That((aura.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Hand, 5)));
            dogmeat.SummoningSickness = false;
            var (enchanted, equipped, plain) = (game.Put(0, Named("Enchanted", 1, 1)), game.Put(0, Named("Equipped", 1, 1)), game.Put(0, Named("Plain", 1, 1)));
            // An Aura of an opponent counts too.
            Effects(game).Attach(game.Put(1, Aura("Enchant creature")).InstanceId, enchanted.InstanceId);
            Effects(game).Attach(game.Put(0, Equipment("Equipped creature gets +1/+1.")).InstanceId, equipped.InstanceId);
            game.Attack((dogmeat, At(1)), (enchanted, At(1)), (equipped, At(2)), (plain, At(1)));
            Finish(game);
            Assert.That(game.Named(0, "Junk").Count, Is.EqualTo(2));
        }

        [Test]
        public void InquisitionOfKozilekShowsYourOwnHandToo()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var (dear, cheap) = (game.Put(0, Artifact("Dear", 4), ZoneType.Hand), game.Put(0, Artifact("Cheap", 3), ZoneType.Hand));
            game.Resolve(0, Real("Inquisition of Kozilek"), "B", At(0));
            Assert.That(game.Engine.Log.Any(line => line.Contains("P0's hand:") && line.Contains("Dear")), Is.True, "Everybody sees your hand.");
            Finish(game);
            Assert.That((dear.Zone, cheap.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [TestCase("cannot be countered", 2, 45)]
        [TestCase("is gone", 0, 40)]
        [TestCase("ordinary", 2, 40)]
        public void PsychicStrikeMillsAlsoWhenNothingIsCountered(string which, int milled, int life)
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Sorcery("You gain 5 life." + (which == "cannot be countered" ? "\nThis spell can't be countered." : "")), "G");
            game.Cast(0, Real("Psychic Strike"), "UBC", GameTarget.Card(spell.InstanceId));
            var before = game.Player(0).Library.Count;
            if (which == "is gone") Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((before - game.Player(0).Library.Count, game.Player(0).Life), Is.EqualTo((milled, life)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PhytotitanHasToBeInTheGraveyardStill(bool isStillThere)
        {
            var game = new TestGame().Main();
            var titan = game.Put(0, Real("Phytotitan"));
            Take(game, 1, titan);
            Kill(game, titan);
            if (!isStillThere) Effects(game).MoveCard(titan.InstanceId, ZoneType.Exile);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(titan.Zone, Is.Not.EqualTo(ZoneType.Battlefield));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((titan.Zone, titan.ControllerId), Is.EqualTo((isStillThere ? ZoneType.Battlefield : ZoneType.Exile, 0)), "It is the owner's upkeep, and the owner gets it.");
        }

        [TestCase("nothing", 1)]
        [TestCase("the exiled land", 0)]
        [TestCase("another card", 0)]
        public void VisionsOfPhyrexiaLooksForAnyCardFromExile(string played, int stones)
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Visions of Phyrexia"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            var exiled = game.Player(0).Exile.Single();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            if (played == "the exiled land") game.Submit(new PlayLand(0, exiled.InstanceId));
            if (played == "another card")
            {
                var other = game.PutOnTop(0, MockDecks.Card("Free", "{0}", "Artifact", ""));
                game.Resolve(0, Sorcery("Exile the top card of your library. You may play that card this turn."), "G");
                game.Submit(new CastSpell(0, other.InstanceId));
                Finish(game);
            }
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count, Is.EqualTo(stones));
            Finish(game);
            Assert.That((game.Named(0, "Powerstone").Count, game.Named(0, "Powerstone").All(p => p.IsTapped)), Is.EqualTo((stones, true)));
        }

        [Test]
        public void VisionsOfPhyrexiaLetsAnInstantWaitForTheEndStep()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Visions of Phyrexia"));
            var instant = game.PutOnTop(0, Instant("You gain 5 life.", "{0}"));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            game.Submit(new CastSpell(0, instant.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Named(0, "Powerstone").Count), Is.EqualTo((45, 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OldFlitterfangLooksAsTheEndStepBegins(bool diesBefore)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Old Flitterfang"));
            var bear = game.Put(1, Bear);
            if (diesBefore) Kill(game, bear);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count, Is.EqualTo(diesBefore ? 1 : 0));
            if (!diesBefore) Kill(game, bear);
            Finish(game);
            Assert.That(game.Named(0, "Food").Count, Is.EqualTo(diesBefore ? 1 : 0));
        }

        [Test]
        public void WeatherTheStormCountsOnlyEarlierSpells()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("You gain 100 life."), "G");
            var storm = game.Cast(0, Real("Weather the Storm"), "GC");
            CastFree(game, 1);
            Effects(game).CounterSpell(storm.InstanceId);
            Finish(game);
            Assert.That((game.Player(0).Life, game.State.History.Count(e => e.Type == TriggerType.CastSpell)), Is.EqualTo((143, 3)), "One copy, although the spell is countered. The copy was not cast.");
        }

        [TestCase("tapped", ZoneType.Battlefield)]
        [TestCase("lair only", ZoneType.Graveyard)]
        [TestCase("refuse", ZoneType.Graveyard)]
        public void CrosissCatacombsTakesTappedLandsButNoLair(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var other = game.Put(0, how == "lair only" ? MockDecks.Card("Other Lair", "", "Land — Lair", "{T}: Add {G}.") : Forest);
            Effects(game).SetTapped(other.InstanceId, true);
            var lair = game.Put(0, Real("Crosis's Catacombs"), ZoneType.Hand);
            game.Submit(new PlayLand(0, lair.InstanceId));
            game.Submit(new TapForMana(0, lair.InstanceId, 1));
            Finish(game, how == "refuse" ? "Don't" : "Return", "Forest");
            Assert.That((lair.Zone, game.Player(0).ManaPool.Total, other.Zone), Is.EqualTo((zone, 1, how == "tapped" ? ZoneType.Hand : ZoneType.Battlefield)));
        }

        [TestCase(5, 5)]
        [TestCase(0, 0)]
        public void UginsInsightLooksWhenItResolves(int value, int seen)
        {
            var game = new TestGame().Main();
            var celeborn = value == 0 ? null : game.Put(1, Real("Celeborn the Wise"));
            game.Cast(0, Real("Ugin's Insight"), "UUCCC");
            if (value > 0) game.Put(0, Artifact("Large", value));
            game.PassAround();
            Assert.That(game.State.PendingChoice != null, Is.EqualTo(seen > 0));
            Finish(game);
            var scry = game.State.History.Where(e => e.Type == TriggerType.Scries).ToList();
            Assert.That((scry.Count, scry.Sum(e => e.Amount)), Is.EqualTo((seen > 0 ? 1 : 0, seen)));
        }

        [TestCase(11, false)]
        [TestCase(12, true)]
        public void PhyrexianDreadnoughtNeedsTwelvePower(int power, bool canStay)
        {
            var game = new TestGame().Main();
            var (first, second, third) = (game.Put(0, Named("First", power - 5, 5)), game.Put(0, Named("Second", 5, 5)), game.Put(0, Named("Third", 0, 5)));
            var dreadnought = game.Resolve(0, Real("Phyrexian Dreadnought"), "C");
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "It has 12 power itself.");
            Finish(game, "First", "Second", "No more", "Creatures");
            Assert.That((dreadnought.Zone == ZoneType.Battlefield, first.Zone == ZoneType.Battlefield, second.Zone == ZoneType.Battlefield, third.Zone == ZoneType.Battlefield), Is.EqualTo((canStay, false, false, true)));
        }

        [TestCase(9, false)]
        [TestCase(10, true)]
        public void PhyrexianDreadnoughtCannotOfferTooLittlePower(int power, bool isAsked)
        {
            var game = new TestGame().Main();
            var other = game.Put(0, Named("Other", power, 5));
            var dreadnought = game.Resolve(0, Real("Phyrexian Dreadnought"), "C");
            Shift(game, dreadnought, -10);
            game.PassAround();
            Assert.That(game.State.PendingChoice != null, Is.EqualTo(isAsked));
            Finish(game, "Phyrexian Dreadnought");
            Assert.That((dreadnought.Zone, other.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [TestCase("Creatures", ZoneType.Graveyard)]
        [TestCase("Nothing", ZoneType.Battlefield)]
        public void PhyrexianDreadnoughtAsksEvenWhenItIsGone(string answer, ZoneType zone)
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Named("Giant", 12, 12));
            var dreadnought = game.Resolve(0, Real("Phyrexian Dreadnought"), "C");
            Effects(game).MoveCard(dreadnought.InstanceId, ZoneType.Hand);
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "You may still choose either option.");
            Finish(game, answer);
            Assert.That((dreadnought.Zone, giant.Zone), Is.EqualTo((ZoneType.Hand, zone)));
        }

        [Test]
        public void RagingRegisaursDamageIsNoCombatDamage()
        {
            var game = new TestGame().Main();
            var dinosaur = game.Put(0, Real("Raging Regisaur"));
            game.Put(0, Enchantment("Whenever a creature you control deals combat damage to a player, you gain 1 life."));
            game.Attack((dinosaur, At(1)));
            Finish(game, "P1");
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((39, 40)));
        }

        // ---------------------------------------------------------------- Places 9,450 to 9,550

        [TestCase("stays", 3)]
        [TestCase("grows", 5)]
        [TestCase("shrinks and dies", 1)]
        public void HamletbackGoliathLooksAtThePowerWhenItResolves(string how, int counters)
        {
            var game = new TestGame().Main();
            var goliath = game.Put(0, Real("Hamletback Goliath"));
            var other = game.Resolve(0, Named("Other", 3, 3), "G");
            game.Notice();
            if (how != "stays") Shift(game, other, how == "grows" ? 2 : -2);
            if (how == "shrinks and dies") Effects(game).Destroy(new[] { other.InstanceId });
            Finish(game);
            Assert.That(Counters(goliath), Is.EqualTo(counters));
        }

        [Test]
        public void AwakenTheErstwhileCountsForEachPlayerAlone()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            game.Put(1, Bear, ZoneType.Hand);
            EmptyHand(game, 2);
            var before = game.Player(3).Hand.Count;
            game.Resolve(0, Real("Awaken the Erstwhile"), "CCCBB");
            Finish(game);
            Assert.That((game.Named(1, "Zombie").Count, game.Named(2, "Zombie").Count, game.Named(3, "Zombie").Count), Is.EqualTo((1, 0, before)));
        }

        [TestCase("stays", 2)]
        [TestCase("dies", 2)]
        [TestCase("loses one", 1)]
        public void KembaCountsTheEquipmentWhenTheAbilityResolves(string how, int cats)
        {
            var game = new TestGame().Main(3);
            var kemba = game.Put(0, Real("Kemba, Kha Regent"));
            var swords = new[] { 0, 1 }.Select(_ => game.Put(0, Equipment("Equipped creature gets +1/+1."))).ToList();
            foreach (var sword in swords) Effects(game).Attach(sword.InstanceId, kemba.InstanceId);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (how == "dies") Kill(game, kemba);
            if (how == "loses one") Effects(game).MoveCard(swords[0].InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Named(0, "Cat").Count, Is.EqualTo(cats));
        }

        [TestCase("ordinary", ZoneType.Exile)]
        [TestCase("countered", ZoneType.Exile)]
        [TestCase("shuffles itself away", ZoneType.Library)]
        public void DaringWaveriderExilesOnlyWhatWouldGoToTheGraveyard(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Sorcery("You gain 5 life." + (how == "shuffles itself away" ? " Shuffle this card into its owner's library." : "")), ZoneType.Graveyard);
            game.Resolve(0, Real("Daring Waverider"), "CCCCUU");
            Answer(game);
            game.PassAround();
            Answer(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack));
            if (how == "countered") Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((zone, how == "countered" ? 40 : 45)));
        }

        [TestCase("ordinary", 1, 0)]
        [TestCase("moved", 0, 1)]
        [TestCase("both leave at once", 1, 0)]
        [TestCase("the creature left first", 0, 0)]
        public void FollowedFootstepsRemembersTheCreatureItLastEnchanted(string how, int firsts, int seconds)
        {
            var game = new TestGame().Main(3);
            var (first, second) = (game.Put(1, Named("First", 1, 1)), game.Put(1, Named("Second", 2, 2)));
            var aura = game.Put(0, Real("Followed Footsteps"));
            Effects(game).Attach(aura.InstanceId, first.InstanceId);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (how == "moved") Effects(game).Attach(aura.InstanceId, second.InstanceId);
            if (how == "both leave at once") Effects(game).MoveCards(new[] { first.InstanceId, aura.InstanceId }, ZoneType.Hand);
            if (how == "the creature left first")
            {
                Effects(game).Destroy(new[] { first.InstanceId });
                game.Notice();
                Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
            }
            Finish(game);
            Assert.That((game.Named(0, "First").Count, game.Named(0, "Second").Count), Is.EqualTo((firsts, seconds)));
        }

        [TestCase(1, "right", false)]
        [TestCase(1, "wrong", true)]
        [TestCase(0, "right", true)]
        [TestCase(0, "wrong", true)]
        public void GollumDrawsWhenThereIsNoCardToGuess(int cards, string guess, bool draws)
        {
            var game = new TestGame().Main();
            var gollum = game.Put(0, Real("Gollum, Scheming Guide"));
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            if (cards > 0) game.PutOnTop(0, Artifact("Rock"));
            var hand = game.Player(0).Hand.Count;
            game.Attack((gollum, At(1)));
            game.PassAround();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++)
            {
                var isGuess = game.State.PendingChoice.PlayerId != 0;
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o == (isGuess ? guess == "right" ? "Yes" : "No" : "Nonland"))));
            }
            Assert.That(game.Player(0).HasLost, Is.EqualTo(cards == 0), "Who has to draw without a library loses.");
            if (cards > 0) Assert.That((IsAttacking(game, gollum), game.Player(0).Hand.Count - hand), Is.EqualTo((draws, draws ? 1 : 0)));
        }

        [TestCase("alone", 1)]
        [TestCase("with Yuma", 0)]
        [TestCase("discarded", 1)]
        public void YumaHasToStayToSeeADesert(string how, int plants)
        {
            var game = new TestGame().Main();
            var yuma = game.Put(0, Real("Yuma, Proud Protector"));
            var desert = game.Put(0, MockDecks.Card("Sands", "", "Land — Desert", "{T}: Add {C}."), how == "discarded" ? ZoneType.Hand : ZoneType.Battlefield);
            if (how == "discarded") game.Engine.MoveCard(desert, ZoneType.Graveyard);
            else Effects(game).Sacrifice(how == "alone" ? new[] { desert.InstanceId } : new[] { yuma.InstanceId, desert.InstanceId });
            Finish(game);
            Assert.That(game.Named(0, "Plant Warrior").Count, Is.EqualTo(plants));
        }

        [Test]
        public void ZurgoAndOjutaiLooksAtEachPlayerAlone()
        {
            var game = new TestGame().Main();
            var zurgo = game.Resolve(0, Real("Zurgo and Ojutai"), "CCURW");
            Assert.That(zurgo.HasKeyword(Keyword.Hexproof), Is.True);
            var (anna, bert) = (game.Put(0, Named("Anna", 2, 2, "Dragon")), game.Put(0, Named("Bert", 2, 2, "Dragon")));
            AttackUntilBlocks(game, (zurgo, At(1)), (anna, At(1)), (bert, At(2)));
            game.PassAround();
            game.Notice();
            if (game.State.Stack.Count < 2) Answer(game);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            var asked = new System.Collections.Generic.List<string>();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) { game.PassAround(); continue; }
                var names = new[] { "Zurgo", "Anna", "Bert" }.Where(n => game.Options.Any(o => o.Contains(n))).ToList();
                if (names.Count > 0) asked.Add(string.Join("+", names));
                game.Choose(0);
            }
            Assert.That((string.Join("/", asked), zurgo.Zone, bert.Zone, anna.Zone), Is.EqualTo(("Zurgo+Anna", ZoneType.Hand, ZoneType.Hand, ZoneType.Battlefield)), "Only the ones that hit that player.");
            zurgo = game.Put(0, Real("Zurgo and Ojutai"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(zurgo.HasKeyword(Keyword.Hexproof), Is.False);
        }

        [Test]
        public void SurgespannerOnlySeesHowItBecomesTapped()
        {
            var game = new TestGame().Main();
            var spanner = game.Put(0, Real("Surgespanner"));
            Effects(game).SetTapped(spanner.InstanceId, true);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            Effects(game).SetTapped(spanner.InstanceId, true);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
        }

        [Test]
        public void BelligerentYearlingTakesTheLatestPower()
        {
            var game = new TestGame().Main();
            var yearling = game.Put(0, Real("Belligerent Yearling"));
            Shift(game, yearling, 1);
            Effects(game).AddCounters(yearling.InstanceId, "+1/+1", 1);
            game.Resolve(0, Named("Large", 6, 6, "Dinosaur"), "G");
            Finish(game);
            Assert.That(yearling.Power, Is.EqualTo(8));
            var small = game.Resolve(0, Named("Small", 1, 1, "Dinosaur"), "G");
            game.Notice();
            Shift(game, small, 2);
            Effects(game).Destroy(new[] { small.InstanceId });
            Finish(game);
            Assert.That(yearling.Power, Is.EqualTo(5), "3 as it last was on the battlefield, and 2 more.");
        }

        [TestCase(true, ZoneType.Exile)]
        [TestCase(false, ZoneType.Hand)]
        public void HoardingDragonNeedsItsHoardBeforeItDies(bool diesFirst, ZoneType zone)
        {
            var game = new TestGame().Main();
            var rock = game.PutOnTop(0, Artifact("Rock"));
            var dragon = game.Resolve(0, Real("Hoarding Dragon"), "CCCRR");
            if (!diesFirst) Finish(game, "Rock");
            Effects(game).Destroy(new[] { dragon.InstanceId });
            Finish(game, "Rock");
            Assert.That(rock.Zone, Is.EqualTo(zone));
            if (diesFirst)
            {
                // Another one has its own hoard.
                var other = game.Put(0, Real("Hoarding Dragon"));
                Kill(game, other);
                Assert.That(rock.Zone, Is.EqualTo(ZoneType.Exile));
            }
        }

        [Test]
        public void HealerOfThePrideSeesEverybodyWhoComesWithIt()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { Real("Healer of the Pride"), Bear, Bear }) game.Put(0, card, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [TestCase("before", 1)]
        [TestCase("in the end step", 0)]
        public void RelicRetrieverChecksAsTheEndStepBegins(string when, int treasures)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Relic Retriever"));
            var card = game.Put(0, Bear, ZoneType.Graveyard);
            if (when == "before") game.Engine.MoveCard(card, ZoneType.Exile);
            game.AdvanceTo(TurnStep.EndStep, 1);
            if (when != "before") game.Engine.MoveCard(card, ZoneType.Exile);
            Finish(game);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(treasures));
        }

        [Test]
        public void BakersbaneDuoCountsManaForSpellsOncePerTurn()
        {
            var game = new TestGame().Main();
            var duo = game.Put(0, Real("Bakersbane Duo"));
            game.Resolve(0, Artifact("Three", 3), "CCC");
            Finish(game);
            Assert.That(duo.Power, Is.EqualTo(2));
            game.Resolve(0, Artifact("Two", 2), "CC");
            Finish(game);
            Assert.That(duo.Power, Is.EqualTo(3));
            game.Resolve(0, Artifact("Four", 4), "CCCC");
            Finish(game);
            Assert.That(duo.Power, Is.EqualTo(3));
        }

        [Test]
        public void ArchipelagoreCountsItsMutationsAndHoldsTappedCreatures()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var (first, second) = (game.Put(1, Named("First", 1, 1)), game.Put(1, Named("Second", 1, 1)));
            Effects(game).SetTapped(first.InstanceId, true);
            for (var i = 1; i <= 2; i++)
            {
                var card = game.Put(0, Real("Archipelagore"), ZoneType.Hand);
                game.GiveMana(0, "CCCCCU");
                game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { On(game.State.Battlefield.Single(c => c.ControllerId == 0 && c.IsCreature)) }));
                game.PassAround();
                Answer(game, "First", "Second");
                Assert.That(game.State.Stack.Last().Targets.Count(t => !t.IsNone), Is.EqualTo(i == 1 ? 1 : 2));
                Finish(game);
            }
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((first.IsTapped, second.IsTapped), Is.EqualTo((true, true)));
        }

        [Test]
        public void WizardsSpellbookTracksOnlyItsOwnCards()
        {
            for (var more = 0; more < 200; more++)
            {
                var game = new TestGame().Main();
                for (var i = 0; i < more; i++) game.State.Random.Next(4);
                var (book, other) = (game.Put(0, Real("Wizard's Spellbook")), game.Put(0, Real("Wizard's Spellbook")));
                var spells = new[] { 1, 10, 100 }.Select(n => game.Put(1, Sorcery($"You gain {n} life."), ZoneType.Graveyard)).ToList();
                game.Use(0, other, "Exile", On(spells[2]));
                Finish(game, "Don't", "Cast nothing", "No");
                game.Use(0, book, "Exile", On(spells[0]));
                Finish(game, "Don't", "Cast nothing", "No");
                Effects(game).SetTapped(book.InstanceId, false);
                var life = game.Player(0).Life;
                game.Use(0, book, "Exile", On(spells[1]));
                Finish(game);
                var roll = game.State.History.Last(e => e.Type == TriggerType.RollsDie).Amount;
                if (roll == 20) Assert.That(game.Player(0).Life - life, Is.EqualTo(11), "Both of its own cards.");
                else Assert.That(game.Player(0).Life, Is.EqualTo(life), "It costs {1} or {G}.");
                Assert.That(game.State.Cards.Count(c => c.Zone == ZoneType.Exile && c.IsToken && !c.HasLeftGame), Is.EqualTo(0));
                if (roll == 20) return;
            }
            Assert.Fail("Nobody rolled a 20.");
        }

        [TestCase("itself twice", ZoneType.Graveyard)]
        [TestCase("itself for another", ZoneType.Hand)]
        public void IngenuityEngineMayReturnItself(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var engine = game.Put(0, Real("Ingenuity Engine"));
            var rock = game.Put(0, Artifact("Rock"));
            game.GiveMana(0, "C");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == engine.InstanceId);
            game.Submit(new ActivateAbility(0, engine.InstanceId, action.AbilityIndex, new[] { On(engine) }));
            Finish(game, how == "itself twice" ? "Ingenuity Engine" : "Rock");
            Assert.That((engine.Zone, rock.Zone), Is.EqualTo((zone, how == "itself twice" ? ZoneType.Battlefield : ZoneType.Graveyard)));
        }

        [Test]
        public void PelakkaPredationCountsXAsZero()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            var small = game.Put(1, MockDecks.Card("Small X", "{X}{G}{G}", "Sorcery", "You gain X life."), ZoneType.Hand);
            var large = game.Put(1, MockDecks.Card("Large X", "{X}{G}{G}{G}", "Sorcery", "You gain X life."), ZoneType.Hand);
            game.Resolve(0, Two("Pelakka Predation"), "CCB", At(1));
            Finish(game, "Small X");
            Assert.That((small.Zone, large.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [TestCase(3, ZoneType.Battlefield)]
        [TestCase(4, ZoneType.Graveyard)]
        public void UnholyHeatDoesNotCountItself(int types, ZoneType zone)
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, Named("Giant", 6, 6));
            foreach (var type in new[] { "Artifact", "Creature — Bear", "Enchantment", "Land" }.Take(types)) game.Put(0, MockDecks.Card(type, "", type, "", 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Real("Unholy Heat"), "R", On(giant));
            Finish(game);
            Assert.That((giant.Zone, giant.Zone == ZoneType.Battlefield ? giant.DamageMarked : 0), Is.EqualTo((zone, types == 3 ? 2 : 0)));
        }

        [TestCase(6, "Sacrifice", false)]
        [TestCase(7, "Sacrifice", true)]
        [TestCase(7, "Lose", false)]
        public void ArchfiendOfSpiteAsksForAllOfItOrNothing(int permanents, string answer, bool sacrifices)
        {
            var game = new TestGame().Main(1);
            var fiend = game.Put(0, Real("Archfiend of Spite"));
            var attacker = game.Put(1, Named("Giant", 7, 7));
            for (var i = 1; i < permanents; i++) game.Put(1, Forest);
            game.Fight(attacker, At(0), fiend);
            game.PassAround();
            game.Notice();
            Assert.That((fiend.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)), "It triggers although it dies.");
            // The attacker has died from 6 damage only if it had less toughness.
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.PassAround();
            Assert.That(game.State.PendingChoice != null, Is.EqualTo(permanents == 7));
            Finish(game, answer == "Sacrifice" ? "acrifice" : "ose");
            Assert.That((game.Player(1).Battlefield.Count, game.Player(1).Life), Is.EqualTo(sacrifices ? (0, 40) : (permanents, 33)));
        }

        [Test]
        public void ThraximundarSeesEverySacrificeOfACreature()
        {
            var game = new TestGame().Main();
            var thraximundar = game.Put(0, Real("Thraximundar"));
            var (theirs, other, rock) = (game.Put(1, Bear), game.Put(2, Bear), game.Put(2, Artifact("Rock")));
            game.Attack((thraximundar, At(1)));
            Finish(game);
            Assert.That((theirs.Zone, Counters(thraximundar)), Is.EqualTo((ZoneType.Graveyard, 1)));
            Effects(game).Sacrifice(new[] { other.InstanceId, rock.InstanceId });
            Finish(game);
            Assert.That(Counters(thraximundar), Is.EqualTo(2));
        }

        [Test]
        public void MyrReservoirPaysOnlyForMyr()
        {
            var game = new TestGame().Main();
            var reservoir = game.Put(0, Real("Myr Reservoir"));
            const string ability = "{2}: You gain 1 life.";
            var (myr, other) = (game.Put(0, Creature(1, 1, ability, "Myr")), game.Put(0, Creature(1, 1, ability, "Bear")));
            var buried = game.Put(0, Creature(1, 1, "{2}: Return this card from your graveyard to your hand.", "Myr"), ZoneType.Graveyard);
            var (cast, wrong) = (game.Put(0, MockDecks.Card("New Myr", "{2}", "Artifact Creature — Myr", "", 1, 1), ZoneType.Hand), game.Put(0, MockDecks.Card("Myr Fan", "{2}", "Artifact Creature — Bear", "", 1, 1), ZoneType.Hand));
            game.Submit(new TapForMana(0, reservoir.InstanceId, 0));
            game.AssertRejected(new CastSpell(0, wrong.InstanceId), "");
            var usable = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Select(a => a.CardId).ToList();
            Assert.That((usable.Contains(myr.InstanceId), usable.Contains(other.InstanceId), usable.Contains(buried.InstanceId)), Is.EqualTo((true, false, false)));
            game.Submit(new CastSpell(0, cast.InstanceId));
        }

        [Test]
        public void VitoCountsHowOftenHisAbilityHasResolved()
        {
            var game = new TestGame().Main();
            var vito = game.Put(0, Real("Vito, Fanatic of Aclazotz"));
            var rocks = Enumerable.Range(0, 4).Select(_ => game.Put(0, Artifact("Rock"))).ToList();
            Effects(game).Sacrifice(rocks.Select(r => r.InstanceId).Append(vito.InstanceId).ToList());
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Named(0, "Vampire Demon").Count), Is.EqualTo((42, 38, 1)), "Four abilities, and the fourth does nothing.");
        }

        [Test]
        public void JacesMachinationsStillAllowOneAbilityForEachTurn()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Jace's Machinations"), "CCU");
            Finish(game);
            var jace = game.Player(0).Battlefield.Single(c => c.IsPlaneswalker);
            Assert.That(jace.GetCounters("loyalty"), Is.EqualTo(8));
            game.Use(0, jace, "Draw");
            Finish(game);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == jace.InstanceId), Is.False);
            game.Main(1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == jace.InstanceId), Is.False, "Only until end of turn.");
            HandOver(game, 0);
            game.Resolve(0, Real("Jace's Machinations"), "CCU");
            Finish(game);
            HandOver(game, 0);
            game.Use(0, jace, "Surveil");
            Finish(game);
            Assert.That(jace.GetCounters("loyalty"), Is.EqualTo(12));
        }

        [TestCase("main phase", false)]
        [TestCase("end step", false)]
        [TestCase("main phase", true)]
        public void LongRoadHomeWaitsForTheNextEndStep(string when, bool isToken)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            if (isToken)
            {
                game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(bear));
                bear = game.Named(0, "Bear").Single(c => c.IsToken);
            }
            Take(game, 0, bear);
            if (when == "end step") game.AdvanceTo(TurnStep.EndStep);
            game.Resolve(0, Real("Long Road Home"), "CW", On(bear));
            Finish(game);
            if (when == "main phase") game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            var isBack = when == "main phase" && !isToken;
            Assert.That(bear.Zone == ZoneType.Battlefield, Is.EqualTo(isBack));
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That(bear.Zone == ZoneType.Battlefield, Is.EqualTo(!isToken));
            if (!isToken) Assert.That((bear.ControllerId, Counters(bear)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void StolenGoodsLeavesLandsInExileAndXIsZero()
        {
            var game = new TestGame().Main();
            var spell = game.PutOnTop(1, MockDecks.Card("Large X", "{X}{G}", "Sorcery", "You gain X life. You draw a card."));
            var land = game.PutOnTop(1, Forest);
            game.Resolve(0, Real("Stolen Goods"), "CCCU", At(1));
            Finish(game);
            Assert.That((spell.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "GGGG");
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == spell.InstanceId).ToList();
            Assert.That(offers.Count, Is.EqualTo(1));
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 2), "");
            game.Submit(offers[0]);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((40, 4)));
        }

        [Test]
        public void StolenGoodsEndsWithTheLibrary()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(1).Library.Where(c => !c.Effective.HasType("Land")).ToList()) game.Engine.MoveCard(card, ZoneType.Graveyard);
            var count = game.Player(1).Library.Count;
            game.Resolve(0, Real("Stolen Goods"), "CCCU", At(1));
            Finish(game);
            Assert.That((count > 0, game.Player(1).Library.Count, game.Player(1).Exile.Count), Is.EqualTo((true, 0, count)));
        }

        [TestCase("stays", 0)]
        [TestCase("leaves", 1)]
        public void RescueRetrieverProtectsOnlyWhileItIsThere(string how, int damage)
        {
            var game = new TestGame().Main();
            var retriever = game.Put(0, Real("Rescue Retriever"));
            var soldier = game.Put(0, Named("Soldier", 3, 3, "Soldier"));
            var home = game.Put(0, Named("Home", 3, 3, "Soldier"));
            var blocker = game.Put(1, Named("Blocker", 1, 5));
            game.Fight(soldier, At(1), blocker);
            if (how == "leaves") Effects(game).MoveCard(retriever.InstanceId, ZoneType.Hand);
            game.Resolve(0, Instant("This spell deals 1 damage to target creature.", "{0}"), "", On(home));
            game.PassAround();
            Assert.That((soldier.DamageMarked, home.DamageMarked, blocker.DamageMarked), Is.EqualTo((damage, 1, 3)));
        }

        [Test]
        public void ScrambleverseUntapsEverythingAndLeavesLands()
        {
            var game = new TestGame().Main();
            var cards = Enumerable.Range(0, 24).Select(i => game.Put(i % 4, i % 2 == 0 ? Bear : Artifact("Rock"))).ToList();
            var lands = Enumerable.Range(0, 4).Select(i => game.Put(i, Forest)).ToList();
            foreach (var card in cards.Concat(lands)) Effects(game).SetTapped(card.InstanceId, true);
            game.Resolve(0, Real("Scrambleverse"), "CCCCCCRR");
            Finish(game);
            Assert.That((cards.Count(c => c.IsTapped), lands.Count(c => c.IsTapped), lands.All(c => c.ControllerId == c.OwnerId)), Is.EqualTo((0, 4, true)));
            Assert.That((cards.Any(c => c.ControllerId != c.OwnerId), cards.Any(c => c.ControllerId == c.OwnerId), cards.Select(c => c.ControllerId).Distinct().Count()), Is.EqualTo((true, true, 4)));
        }

        [TestCase("found", 1)]
        [TestCase("illegal", 0)]
        [TestCase("none there", 0)]
        public void TransmogrifyNeedsItsTarget(string how, int giants)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Take(game, 2, bear);
            foreach (var card in game.Player(2).Library.Where(c => c.IsCreature).ToList()) game.Engine.MoveCard(card, ZoneType.Graveyard);
            if (how != "none there") game.PutOnTop(2, Named("Giant", 5, 5));
            game.PutOnTop(2, Artifact("Rock"));
            var count = game.Player(2).Library.Count;
            game.Cast(0, Real("Transmogrify"), "CCCR", On(bear));
            if (how == "illegal") Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((game.Named(2, "Giant").Count, count - game.Player(2).Library.Count, bear.Zone), Is.EqualTo((giants, giants, how == "illegal" ? ZoneType.Hand : ZoneType.Exile)));
        }

        [TestCase("ordinary", 4)]
        [TestCase("one gets hexproof", 3)]
        [TestCase("a player has nothing", 0)]
        [TestCase("a player is gone", 3)]
        public void VaevictisNeedsAPermanentOfEverybody(string how, int found)
        {
            var game = new TestGame().Main();
            var vaevictis = game.Put(0, Real("Vaevictis Asmadi, the Dire"));
            var rocks = Enumerable.Range(0, 4).Select(i => game.Put(i, Artifact("Rock"))).ToList();
            for (var i = 0; i < 4; i++) game.PutOnTop(i, Artifact("Found"));
            if (how == "a player has nothing") game.Engine.MoveCard(rocks[3], ZoneType.Hand);
            if (how == "a player is gone") game.Submit(new Concede(3));
            game.Attack((vaevictis, At(1)));
            Answer(game, "Rock");
            Assert.That(game.State.Stack.Count, Is.EqualTo(how == "a player has nothing" ? 0 : 1));
            if (how == "one gets hexproof") HandOver(game, 2);
            if (how == "one gets hexproof") game.Resolve(2, Instant("Target artifact gains hexproof until end of turn.", "{0}"), "", On(rocks[2]));
            Finish(game);
            Assert.That(Enumerable.Range(0, 4).Sum(i => game.Named(i, "Found").Count), Is.EqualTo(found));
            Assert.That(rocks.Count(r => r.Zone == ZoneType.Graveyard), Is.EqualTo(found));
        }

        [Test]
        public void BlatantThieveryNeedsAPermanentOfEveryOpponent()
        {
            var game = new TestGame().Main();
            for (var i = 1; i < 3; i++) game.Put(i, Artifact("Rock"));
            var card = game.Put(0, Real("Blatant Thievery"), ZoneType.Hand);
            game.GiveMana(0, "CCCCUUU");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId), Is.False);
            var last = game.Put(3, Artifact("Rock"));
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == card.InstanceId);
            game.Submit(cast);
            Answer(game);
            Take(game, 2, last);
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count, last.ControllerId), Is.EqualTo((2, 2)), "The third one has changed its controller.");
        }

        [TestCase(false, 2)]
        [TestCase(true, 1)]
        public void MorcantsEyesCountsItself(bool isExiled, int elves)
        {
            var game = new TestGame().Main();
            var eyes = game.Put(0, Real("Morcant's Eyes"));
            game.Put(0, Named("Elf", 1, 1, "Elf"), ZoneType.Graveyard);
            if (isExiled) game.Put(1, Enchantment("If a card would be put into a graveyard from anywhere, exile it instead."));
            game.GiveMana(0, "CCCCGG");
            game.Use(0, eyes, "Create X");
            Finish(game);
            Assert.That(game.Named(0, "Elf").Count, Is.EqualTo(elves));
        }

        [Test]
        public void KingNarfisBetrayalKnowsOnlyItsOwnCards()
        {
            var game = new TestGame().Main();
            var (old, mine) = (game.Put(1, Named("Old", 1, 1), ZoneType.Graveyard), game.Put(0, Named("Mine", 2, 2), ZoneType.Graveyard));
            game.Put(2, Artifact("Rock"), ZoneType.Graveyard);
            var saga = game.Resolve(0, Real("King Narfi's Betrayal"), "CUB");
            Finish(game, "Old", "Mine");
            Assert.That((old.Zone, mine.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)), "They need not have been milled, and nothing is targeted.");
            var other = game.Put(0, Named("Other", 1, 1), ZoneType.Exile);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Finish(game);
            game.GiveMana(0, "WWWW");
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(a => a.CardId).ToList();
            Assert.That((offers.Contains(old.InstanceId), offers.Contains(mine.InstanceId), offers.Contains(other.InstanceId)), Is.EqualTo((true, true, false)));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == old.InstanceId), Is.False, "Creatures wait for a main phase.");
        }

        [TestCase("ordinary", true)]
        [TestCase("the Chalice leaves", true)]
        [TestCase("it gets another counter", true)]
        [TestCase("wrong value", false)]
        [TestCase("the Chalice is the cost", false)]
        public void ChaliceOfTheVoidLooksAsTheSpellIsCast(string how, bool isCountered)
        {
            var game = new TestGame().Main();
            var chalice = game.Put(1, Real("Chalice of the Void"), ZoneType.Hand);
            HandOver(game, 0);
            game.Engine.MoveCard(chalice, ZoneType.Battlefield);
            Effects(game).AddCounters(chalice.InstanceId, "charge", how == "wrong value" ? 3 : 2);
            if (how == "the Chalice is the cost") Take(game, 0, chalice);
            var spell = MockDecks.Card("Spell", "{G}{G}", "Sorcery", (how == "the Chalice is the cost" ? "As an additional cost to cast this spell, sacrifice an artifact.\n" : "") + "You gain 5 life.");
            game.Cast(0, spell, "GG");
            Answer(game);
            Assert.That(game.State.Stack.Count, Is.EqualTo(isCountered ? 2 : 1));
            if (how == "the Chalice leaves") Effects(game).MoveCard(chalice.InstanceId, ZoneType.Hand);
            if (how == "it gets another counter") Effects(game).AddCounters(chalice.InstanceId, "charge", 1);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(isCountered ? 40 : 45));
        }

        [Test]
        public void ChaliceOfTheVoidEntersWithX()
        {
            var game = new TestGame().Main();
            var chalice = game.Put(0, Real("Chalice of the Void"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCC");
            game.AssertRejected(new CastSpell(0, chalice.InstanceId, x: 4), "");
            game.Submit(new CastSpell(0, chalice.InstanceId, x: 3));
            Finish(game);
            Assert.That((chalice.GetCounters("charge"), game.Player(0).ManaPool.Total), Is.EqualTo((3, 0)));
        }

        [Test]
        public void TarnationVistaLooksAtMonocoloredPermanents()
        {
            var game = new TestGame().Main();
            var vista = game.Put(0, Real("Tarnation Vista"));
            game.Put(0, MockDecks.Card("Red", "{R}", "Artifact", ""));
            game.Put(0, MockDecks.Card("Red too", "{1}{R}", "Artifact", ""));
            game.Put(0, MockDecks.Card("Blue", "{U}", "Artifact", ""));
            game.Put(0, MockDecks.Card("Both", "{W}{B}", "Artifact", ""));
            game.Put(1, MockDecks.Card("Theirs", "{G}", "Artifact", ""));
            game.GiveMana(0, "C");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == vista.InstanceId).ToList();
            Assert.That(action.Count, Is.GreaterThan(0));
            game.Submit(action.Last());
            Finish(game);
            var pool = game.Player(0).ManaPool;
            Assert.That((pool.Total, game.State.Stack.Count), Is.EqualTo((2, 0)));
            Assert.That((pool[ManaType.R], pool[ManaType.U]), Is.EqualTo((1, 1)));
        }

        [Test]
        public void TeamAvatarCountsWhenItResolves()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Team Avatar"));
            var (attacker, other) = (game.Put(0, Named("Attacker", 1, 1)), game.Put(0, Named("Other", 1, 1)));
            game.Attack((attacker, At(1)));
            game.Put(0, Bear);
            Finish(game);
            Assert.That(attacker.Power, Is.EqualTo(4));
            game.Engine.MoveCard(other, ZoneType.Hand);
            Assert.That(attacker.Power, Is.EqualTo(4));
            var target = game.Put(1, Named("Target", 5, 5));
            var card = game.Put(0, Real("Team Avatar"), ZoneType.Hand);
            game.GiveMana(0, "CCW");
            game.Use(0, card, "damage", On(target));
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Engine.MoveCard(other, ZoneType.Battlefield);
            Finish(game);
            Assert.That(target.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void TeamAvatarDoesNotHelpWhoeverIsLeft()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Team Avatar"));
            var (attacker, other) = (game.Put(0, Named("Attacker", 1, 1)), game.Put(0, Named("Other", 1, 1)));
            game.Attack((attacker, At(1)), (other, At(2)));
            Effects(game).RemoveFromCombat(other.InstanceId);
            Finish(game);
            Assert.That(attacker.Power, Is.EqualTo(1));
        }

        [TestCase(5, "CCCCW")]
        [TestCase(9, "W")]
        public void GhaltaTheImmovableLooksAtTheHandWithoutItself(int others, string mana)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var ghalta = game.Put(0, Real("Ghalta the Immovable"), ZoneType.Hand);
            for (var i = 0; i < others - (others == 5 ? 1 : 0); i++) game.Put(0, Bear, ZoneType.Hand);
            game.Put(0, TestCards.WithStats(MockDecks.Card("Maro", "{G}", "Creature — Elemental", "Maro's power and toughness are each equal to the number of cards in your hand.", 0, 0), "*", "*"));
            game.GiveMana(0, mana.Substring(1) + (mana.Length == 1 ? "" : ""));
            game.AssertRejected(new CastSpell(0, ghalta.InstanceId), "");
            game.GiveMana(0, "W");
            game.Submit(new CastSpell(0, ghalta.InstanceId));
            Finish(game);
            Assert.That((ghalta.Zone, game.Player(0).ManaPool.Total, ghalta.ManaValue), Is.EqualTo((ZoneType.Battlefield, 0, 9)));
        }

        [Test]
        public void GhaltaTheImmovableChangesOnlyTheDamage()
        {
            var game = new TestGame().Main();
            var ghalta = game.Put(0, Real("Ghalta the Immovable"));
            var wall = game.Put(0, Creature(1, 4, "Defender"));
            var giant = game.Put(0, Named("Giant", 5, 2));
            AttackUntilBlocks(game, (ghalta, At(1)), (wall, At(2)), (giant, At(3)));
            game.PassAround();
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(3).Life, wall.Power), Is.EqualTo((33, 36, 35, 1)));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void UnauthorizedExitSurveilsOnlyWithItsTarget(bool isLegal, int surveils)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Unauthorized Exit"), "CU", On(bear));
            if (!isLegal) Effects(game).MoveCard(bear.InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That(game.State.History.Count(e => e.Type == TriggerType.Surveils), Is.EqualTo(surveils));
        }

        // ---------------------------------------------------------------- Places 9,550 to 9,670

        [TestCase(true, 4)]
        [TestCase(false, 0)]
        public void ConvertToSlimeCountsYourOwnPermanentsInTheGraveyard(bool isMine, int power)
        {
            var game = new TestGame().Main();
            var owner = isMine ? 0 : 1;
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            var (rock, wall, glow) = (game.Put(owner, Artifact("Rock", 2)), game.Put(owner, Creature(1, 1, "Indestructible")), game.Put(owner, MockDecks.Card("Glow", "{1}{G}", "Enchantment", "")));
            game.Resolve(0, Real("Convert to Slime"), "CCCBG", On(rock), On(wall), On(glow));
            Finish(game);
            var ooze = game.Named(0, "Ooze").SingleOrDefault();
            Assert.That((rock.Zone, wall.Zone, glow.Zone, ooze?.Power ?? 0), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard, power)));
        }

        [Test]
        public void AlchemistsRetrievalForNothingHasNoCleave()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("You may cast spells from your hand without paying their mana costs."));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var card = game.Put(0, Real("Alchemist's Retrieval"), ZoneType.Hand);
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == card.InstanceId).ToList();
            Assert.That(offers.Count, Is.EqualTo(1), "Free, and not for its cleave cost.");
            game.AssertRejected(new CastSpell(0, card.InstanceId, targets: new[] { On(theirs) }), "");
            game.Submit(new CastSpell(0, card.InstanceId, targets: new[] { On(mine) }));
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void FluxLetsEverybodyChooseANumber()
        {
            var game = new TestGame().Main();
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Resolve(0, Real("Flux"), "CCU");
            var picks = 0;
            while (game.State.PendingChoice != null) game.Choose(game.State.PendingChoice.PlayerId == 1 && picks++ < 2 ? 0 : game.Options.Count - 1);
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select((p, i) => p.Hand.Count - hands[i])), Is.EqualTo("1,0,0,0"));
            Assert.That((game.Player(1).Graveyard.Count, game.Player(2).Graveyard.Count, game.State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == 1)), Is.EqualTo((2, 0, 2)));
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void MerfolkWindrobberForgetsWhoeverHasLeft(bool hasLeft, bool canDraw)
        {
            var game = new TestGame().Main();
            var robber = game.Put(0, Real("Merfolk Windrobber"));
            for (var i = 0; i < 8; i++) game.Put(1, Bear, ZoneType.Graveyard);
            if (hasLeft) game.Submit(new Concede(1));
            Assert.That(CanUse(game, robber), Is.EqualTo(canDraw));
        }

        [Test]
        public void FabricationModuleTriggersOnceForSeveralEnergy()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Fabrication Module"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("You get {E}{E}{E}."), "G");
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(1));
        }

        [Test]
        public void ThievesGuildEnforcerGrowsOnlyOnce()
        {
            var game = new TestGame().Main();
            var enforcer = game.Put(0, Real("Thieves' Guild Enforcer"));
            for (var i = 0; i < 20; i++) game.Put(1 + i % 2, Bear, ZoneType.Graveyard);
            Assert.That((enforcer.Power, enforcer.Toughness, enforcer.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((3, 2, true)));
        }

        [Test]
        public void StandstillWorksOnlyOnce()
        {
            var game = new TestGame().Main();
            game.Put(3, Real("Standstill"));
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            CastFree(game, 1);
            CastFree(game, 2);
            Assert.That(game.State.Stack.Count, Is.EqualTo(4));
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select((p, i) => p.Hand.Count - hands[i])), Is.EqualTo("3,3,0,3"), "The second one resolves first.");
        }

        [TestCase(1, true)]
        [TestCase(2, false)]
        public void TheUnicomplexDoesNotCountLandsThatEnterWithIt(int others, bool isTapped)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < others; i++) game.Put(0, Forest);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Graveyard);
            var land = game.Put(0, Real("The Unicomplex"), ZoneType.Graveyard);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all land cards from your graveyard to the battlefield."), "G");
            game.Notice();
            Answer(game);
            Assert.That((land.IsTapped, game.State.Stack.Count), Is.EqualTo((isTapped, isTapped ? 0 : 1)));
        }

        [Test]
        public void UnbreathingHordeCountsWhatRisesWithIt()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Named("Zombie", 2, 2, "Zombie"), ZoneType.Graveyard);
            var horde = game.Put(0, Real("Unbreathing Horde"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, Named("Zombie", 2, 2, "Zombie"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Answer(game);
            Assert.That(Counters(horde), Is.EqualTo(5), "All five lay in the graveyard before, with itself, and none was on the battlefield.");
        }

        [Test]
        public void BonecacheOverseerIsAlsoContentWithOneFood()
        {
            var game = new TestGame().Main();
            var overseer = game.Put(0, Real("Bonecache Overseer"));
            var (food, bear) = (game.Put(0, MockDecks.Card("Snack", "", "Artifact — Food", "")), game.Put(0, Bear));
            Effects(game).Sacrifice(new[] { bear.InstanceId });
            Assert.That(CanUse(game, overseer), Is.False);
            Effects(game).Sacrifice(new[] { food.InstanceId });
            Assert.That(CanUse(game, overseer), Is.True);
        }

        [Test]
        public void ValleyFlamecallerAddsOneForEachThatIsHurt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Valley Flamecaller"));
            var lizard = game.Put(0, Creature(5, 5, "Trample", "Lizard"));
            var blocker = game.Put(1, Named("Blocker", 1, 2));
            game.Fight(lizard, At(1), blocker);
            game.PassAround();
            Assert.That((game.Player(1).Life, blocker.Zone), Is.EqualTo((36, ZoneType.Graveyard)), "2 for the blocker and 3 for the player, and 1 more for each.");
        }

        [Test]
        public void CrypticAnnelidScriesThreeTimes()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Cryptic Annelid"), "CCCU");
            Finish(game);
            Assert.That(string.Join(",", game.State.History.Where(e => e.Type == TriggerType.Scries).Select(e => e.Amount)), Is.EqualTo("1,2,3"));
        }

        [Test]
        public void GarruksEmblemFindsACreatureBeforeTheSpellResolves()
        {
            var game = new TestGame().Main();
            var garruk = game.Put(0, Real("Garruk, Caller of Beasts"));
            Effects(game).AddCounters(garruk.InstanceId, "loyalty", 7);
            var giant = game.PutOnTop(0, Named("Giant", 6, 6));
            game.Use(0, garruk, "emblem");
            Finish(game);
            game.Cast(0, Bear, "CG");
            game.PassAround();
            Answer(game, "Giant", "Yes");
            Assert.That((giant.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1)), "The Bear is still a spell, and the Giant was not cast.");
        }

        [TestCase("stays", 2, 0)]
        [TestCase("leaves", 0, 0)]
        public void LavalancheHitsTheCreaturesOfWhoeverIsHit(string how, int walkerLoss, int none)
        {
            var game = new TestGame().Main();
            var walker = game.Put(1, Planeswalker(5));
            var (shroud, red, other) = (game.Put(1, Creature(3, 3, "Shroud")), game.Put(1, Creature(3, 3, "Protection from red")), game.Put(2, Named("Other", 3, 3)));
            var card = game.Put(0, Real("Lavalanche"), ZoneType.Hand);
            game.GiveMana(0, "CCBRG");
            game.Submit(new CastSpell(0, card.InstanceId, x: 2, targets: new[] { On(walker) }));
            if (how == "leaves") Effects(game).MoveCard(walker.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((how == "leaves" ? 0 : 5 - walker.GetCounters("loyalty"), shroud.DamageMarked, red.DamageMarked, other.DamageMarked, game.Player(1).Life), Is.EqualTo((walkerLoss, walkerLoss, none, none, 40)));
        }

        [Test]
        public void TechnodromeGoesOnAttackingWithLessPower()
        {
            var game = new TestGame().Main();
            var drome = game.Put(0, Real("Technodrome"));
            Assert.That(ActionRules.GetAttackerError(game.State, 0, new AttackDeclaration(drome.InstanceId, At(1))), Is.Not.Null);
            Effects(game).AddCounters(drome.InstanceId, "+1/+1", 3);
            game.Attack((drome, At(1)));
            Shift(game, drome, -4);
            Finish(game);
            Assert.That((IsAttacking(game, drome), drome.Power), Is.EqualTo((true, 2)));
        }

        [Test]
        public void BloodsporeThrinaxDoesNotHelpThoseWhoComeWithIt()
        {
            var game = new TestGame().Main();
            var food = game.Put(0, Named("Prey", 1, 1));
            var (thrinax, with) = (game.Put(0, Real("Bloodspore Thrinax"), ZoneType.Graveyard), game.Put(0, Named("Companion", 2, 2), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            Assert.That(game.Options.Any(o => o.Contains("Companion")), Is.False);
            Finish(game, "Prey");
            Assert.That((food.Zone, Counters(thrinax), Counters(with)), Is.EqualTo((ZoneType.Graveyard, 1, 0)));
            var later = game.Resolve(0, Named("Later", 2, 2), "G");
            Assert.That(Counters(later), Is.EqualTo(1));
        }

        [TestCase("loses and gains", true)]
        [TestCase("loses and leaves", true)]
        [TestCase("you lose", false)]
        public void SkewerTheCriticsAsksOnlyWhetherAnOpponentLostLife(string how, bool canCast)
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(how == "you lose" ? 0 : 1, -1);
            if (how == "loses and gains") Effects(game).ChangeLife(1, 2);
            if (how == "loses and leaves") game.Submit(new Concede(1));
            var card = game.Put(0, Real("Skewer the Critics"), ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId), Is.EqualTo(canCast));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UrsineMonstrosityAttacksWithoutALibraryUnlessItCostsMana(bool isTaxed)
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Real("Ursine Monstrosity"));
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            for (var i = 0; i < 2; i++) game.Put(0, i == 0 ? Forest : Bear, ZoneType.Graveyard);
            if (isTaxed) game.Put(1, Enchantment(Propaganda));
            var walker = game.Put(1, Planeswalker(4));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((5, true)));
            Assert.That(AttackError(game, bear, On(walker)) == null, Is.EqualTo(isTaxed), "It has to attack the player.");
            if (isTaxed) game.Submit(new DeclareAttackers(0));
            else game.AssertRejected(new DeclareAttackers(0), "has to attack");
        }

        [Test]
        public void ExcludeDrawsForASpellThatCannotBeCountered()
        {
            var game = new TestGame().Main(1);
            var spell = game.Cast(1, Creature(2, 2, "This spell can't be countered."), "G");
            HandOver(game, 0);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Exclude"), "CCU", GameTarget.Card(spell.InstanceId));
            Finish(game);
            Assert.That((spell.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [TestCase(2, false)]
        [TestCase(3, true)]
        public void BonecacheOverseerCountsTheSameCardAgain(int times, bool canDraw)
        {
            var game = new TestGame().Main();
            var overseer = game.Put(0, Real("Bonecache Overseer"));
            var card = game.Put(0, Bear, ZoneType.Graveyard);
            for (var i = 0; i < times; i++)
            {
                game.Engine.MoveCard(card, ZoneType.Hand);
                game.Engine.MoveCard(card, ZoneType.Graveyard);
            }
            Assert.That(CanUse(game, overseer), Is.EqualTo(canDraw));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void TwitchDrawsOnlyWithItsTarget(bool isLegal, int cards)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Twitch"), "CCU", On(bear));
            var hand = game.Player(0).Hand.Count;
            if (!isLegal) Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
            Finish(game, "No");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [Test]
        public void LegolasMaySayNoFirst()
        {
            var game = new TestGame().Main();
            var legolas = game.Put(0, Real("Legolas, Counter of Kills"));
            Effects(game).SetTapped(legolas.InstanceId, true);
            var tapped = "";
            foreach (var answer in new[] { "No", "Yes", "Yes" })
            {
                game.Resolve(0, Sorcery("Scry 1."), "G");
                Answer(game);
                game.Notice();
                tapped += game.State.Stack.Count;
                Finish(game, answer);
                tapped += legolas.IsTapped ? "T" : "U";
                Effects(game).SetTapped(legolas.InstanceId, true);
            }
            Assert.That(tapped, Is.EqualTo("1T1U0T"));
        }

        [TestCase(true, 0)]
        [TestCase(false, 1)]
        public void PyreswipeHawkTakesNothingOnceItIsGone(bool isThere, int controller)
        {
            var game = new TestGame().Main();
            var hawk = game.Put(0, Real("Pyreswipe Hawk"));
            var rock = game.Put(1, Artifact("Rock", 3));
            game.Cast(0, Artifact("Six", 6), "CCCCCC");
            Answer(game, "Rock");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            if (!isThere) Effects(game).MoveCard(hawk.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(rock.ControllerId, Is.EqualTo(controller));
            if (isThere) Effects(game).MoveCard(hawk.InstanceId, ZoneType.Hand);
            game.Notice();
            Assert.That(rock.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void JayaBallardsManaIsNoManaAbility()
        {
            var game = new TestGame().Main();
            var jaya = game.Put(0, Real("Jaya Ballard"));
            game.Use(0, jaya, "{R}{R}{R}");
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            var (rock, first, second) = (game.Put(0, Artifact("Rock"), ZoneType.Hand), game.Put(0, Instant("You gain 1 life.", "{R}"), ZoneType.Hand), game.Put(0, Sorcery("You gain 1 life.", "{1}{R}"), ZoneType.Hand));
            game.AssertRejected(new CastSpell(0, rock.InstanceId), "");
            foreach (var card in new[] { first, second })
            {
                game.Submit(new CastSpell(0, card.InstanceId));
                Finish(game);
            }
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((42, 0)));
        }

        [Test]
        public void JayaBallardMayDiscardNothingAndHerEmblemOnlyCasts()
        {
            var game = new TestGame().Main();
            var jaya = game.Put(0, Real("Jaya Ballard"));
            var hand = game.Player(0).Hand.Count;
            game.Use(0, jaya, "Discard");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((hand, 0)));
            var other = game.Put(0, Real("Jaya Ballard"));
            Effects(game).AddCounters(other.InstanceId, "loyalty", 8);
            game.Use(0, other, "emblem");
            Finish(game);
            var spell = game.Put(0, MockDecks.Card("Cycler", "{G}", "Sorcery", "You gain 5 life.\nCycling {0}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            Assert.That(CanUse(game, spell), Is.False, "It cannot be cycled from there.");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == spell.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, spell.Zone), Is.EqualTo((45, ZoneType.Exile)));
        }

        [TestCase("resolves", ZoneType.Exile)]
        [TestCase("countered", ZoneType.Graveyard)]
        [TestCase("no target", ZoneType.Graveyard)]
        public void RecurringInsightReboundsOnlyWhenItResolves(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Real("Recurring Insight"), "CCCCUU", At(1));
            if (how == "countered") Effects(game).CounterSpell(spell.InstanceId);
            if (how == "no target") game.Submit(new Concede(1));
            Finish(game);
            Assert.That(spell.Zone, Is.EqualTo(zone));
            if (how != "resolves") return;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hand = game.Player(0).Hand.Count;
            Finish(game, "Yes", "Cast", "P2");
            Assert.That((spell.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, game.Player(2).Hand.Count)));
        }

        [Test]
        public void SandstormSalvagerGivesTrampleWithoutCounters()
        {
            var game = new TestGame().Main();
            var salvager = game.Resolve(0, Real("Sandstorm Salvager"), "CCG");
            Finish(game);
            var golem = game.Named(0, "Golem").Single();
            game.Put(1, Enchantment("Counters can't be put on artifacts, creatures, enchantments, or lands."));
            salvager.SummoningSickness = false;
            game.GiveMana(0, "CC");
            game.Use(0, salvager, "counter");
            Finish(game);
            Assert.That((Counters(golem), golem.HasKeyword(Keyword.Trample), salvager.HasKeyword(Keyword.Trample)), Is.EqualTo((0, true, false)));
        }

        [Test]
        public void PartyDudeSeesHowOthersFight()
        {
            var game = new TestGame().Main();
            var dude = game.Resolve(0, Real("Party Dude"), "G");
            Finish(game);
            Assert.That(game.State.Players.Count(p => game.Named(p.PlayerId, "Food").Count == 1), Is.EqualTo(4));
            game.GiveMana(0, "CGCCCCG");
            game.Use(0, dude, "Level 2");
            Finish(game);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Count(a => a.CardId == dude.InstanceId), Is.EqualTo(1), "Only level 3 is left.");
            game.Use(0, dude, "Level 3");
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            Effects(game).Sacrifice(new[] { game.Named(1, "Food")[0].InstanceId, game.Named(0, "Food")[0].InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            game.Main(1);
            var (first, second) = (game.Put(1, Named("First", 1, 1)), game.Put(1, Named("Second", 1, 1)));
            game.Attack((first, At(2)), (second, At(3)));
            Answer(game, "Second");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            hand = game.Player(0).Hand.Count;
            Assert.That((first.Power, second.Power), Is.EqualTo((1, 1 + hand)));
            EmptyHand(game, 0);
            Assert.That(second.Power, Is.EqualTo(1 + hand));
        }

        [Test]
        public void GroveOfTheGuardianTapsCreaturesThatHaveJustCome()
        {
            var game = new TestGame().Main();
            var grove = game.Put(0, Real("Grove of the Guardian"));
            var bears = new[] { game.Resolve(0, Bear, "CG"), game.Resolve(0, Bear, "CG") };
            game.GiveMana(0, "CCGW");
            Assert.That(CanUse(game, grove), Is.False, "Its own mana does not help, because it can be tapped only once.");
            game.GiveMana(0, "C");
            game.Use(0, grove, "Elemental");
            Finish(game);
            Assert.That((bears.All(b => b.IsTapped), grove.Zone, game.Named(0, "Elemental").Count), Is.EqualTo((true, ZoneType.Graveyard, 1)));
        }

        [TestCase(1, false)]
        [TestCase(2, true)]
        public void AnotherChanceNeedsTwoCardsToMill(int cards, bool canMill)
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Library.Skip(cards).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var old = game.Put(0, Named("Old", 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Real("Another Chance"), "CCB");
            Finish(game, "Yes", "Old");
            Assert.That((game.Player(0).Library.Count, old.Zone), Is.EqualTo((canMill ? 0 : 1, ZoneType.Hand)));
        }

        [TestCase("alone", false)]
        [TestCase("with a new creature", true)]
        [TestCase("is new itself", false)]
        [TestCase("with a tapped creature", false)]
        public void SaruliCaretakerNeedsHelpFromAnUntappedCreature(string how, bool canTap)
        {
            var game = new TestGame().Main();
            var caretaker = game.Put(0, Real("Saruli Caretaker"));
            if (how != "alone") game.Resolve(0, Bear, "CG").IsTapped = how == "with a tapped creature";
            if (how == "is new itself") caretaker.SummoningSickness = true;
            game.State.Touch();
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == caretaker.InstanceId), Is.EqualTo(canTap));
        }

        [Test]
        public void KunorosLooksAtTheCardInTheGraveyard()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Kunoros, Hound of Athreos"));
            var artifact = game.Put(1, MockDecks.Card("Construct", "{1}", "Artifact Creature — Construct", "", 3, 3));
            var (bear, clone, steel, land) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, MockDecks.Card("Metamorph", "{4}", "Artifact Creature — Shapeshifter", "You may have this creature enter as a copy of any artifact or creature on the battlefield.", 0, 0), ZoneType.Graveyard),
                game.Put(0, MockDecks.Card("Steel", "{3}", "Artifact", "You may have this artifact enter as a copy of any artifact on the battlefield."), ZoneType.Graveyard), game.Put(0, Forest, ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all artifact and creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That((bear.Zone, clone.Zone, steel.Zone, steel.Name), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield, "Construct")));
            game.Put(0, Enchantment("You may play lands and cast spells from your graveyard."));
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0);
            game.GiveMana(0, "CCGG");
            Assert.That((actions.OfType<PlayLand>().Any(a => a.CardId == land.InstanceId), LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId)), Is.EqualTo((true, false)));
            game.Resolve(0, Sorcery("Exile target creature card from your graveyard. You may cast that card this turn."), "G", On(bear));
            Finish(game);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId), Is.True);
        }

        [Test]
        public void KamahlsNewLandsAreTooYoung()
        {
            var game = new TestGame().Main();
            var kamahl = game.Put(0, Real("Kamahl, Fist of Krosa"));
            var old = game.Put(0, Forest);
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.GiveMana(0, "CCGGGGGG");
            game.Use(0, kamahl, "+3/+3");
            Finish(game);
            foreach (var target in new[] { old, land })
            {
                game.Use(0, kamahl, "1/1", On(target));
                Finish(game);
            }
            var usable = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Select(a => a.CardId).ToList();
            Assert.That((old.Power, usable.Contains(old.InstanceId), usable.Contains(land.InstanceId), kamahl.Power), Is.EqualTo((1, true, false, 7)));
        }

        [TestCase("attacks", true, false)]
        [TestCase("is gone", false, false)]
        [TestCase("attacks a planeswalker", false, true)]
        public void CurseOfBountyHelpsWhoeverStillAttacks(string how, bool untapsTheirs, bool isQuiet)
        {
            var game = new TestGame().Main(2);
            var curse = game.Put(0, Real("Curse of Bounty"));
            Effects(game).AttachToPlayer(curse.InstanceId, 1);
            var walker = game.Put(1, Planeswalker(3));
            var cards = Enumerable.Range(0, 4).Select(i => game.Put(i, Artifact("Rock"))).ToList();
            foreach (var card in cards) Effects(game).SetTapped(card.InstanceId, true);
            var (first, second) = (game.Put(2, Named("First", 1, 1)), game.Put(2, Named("Second", 1, 1)));
            game.Attack((first, how == "attacks a planeswalker" ? On(walker) : At(1)), (second, how == "attacks a planeswalker" ? On(walker) : At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(isQuiet ? 0 : 1));
            if (how == "is gone") Effects(game).Destroy(new[] { first.InstanceId, second.InstanceId });
            Finish(game);
            Assert.That(string.Join(",", cards.Select(c => c.IsTapped ? "T" : "U")), Is.EqualTo($"{(isQuiet ? "T" : "U")},T,{(untapsTheirs ? "U" : "T")},T"));
            if (how == "attacks") Assert.That((first.IsTapped, IsAttacking(game, first)), Is.EqualTo((false, true)));
        }

        [TestCase("pays", 0)]
        [TestCase("does not pay", 5)]
        public void PowerSinkTapsOnlyLandsWithManaAbilities(string how, int lost)
        {
            var game = new TestGame().Main(1);
            var (forest, plain, gifted) = (game.Put(1, Forest), game.Put(1, MockDecks.Card("Plain Place", "", "Land", "")), game.Put(1, MockDecks.Card("Fetch Place", "", "Land", "{T}, Sacrifice this land: Draw a card.")));
            var rock = game.Put(1, Artifact("Mana Rock"));
            var spell = game.Cast(1, Sorcery("You gain 5 life."), "G");
            game.GiveMana(1, "CC");
            HandOver(game, 0);
            var sink = game.Put(0, Real("Power Sink"), ZoneType.Hand);
            game.GiveMana(0, "CCU");
            game.Submit(new CastSpell(0, sink.InstanceId, x: 2, targets: new[] { GameTarget.Card(spell.InstanceId) }));
            Finish(game, how == "pays" ? "Pay" : "Don't", how == "pays" ? "Yes" : "No");
            Assert.That((45 - game.Player(1).Life, forest.IsTapped, plain.IsTapped, gifted.IsTapped, rock.IsTapped, game.Player(1).ManaPool.Total), Is.EqualTo((lost, how != "pays", false, false, false, 0)));
        }

        [TestCase("only you", true, true)]
        [TestCase("everybody", false, false)]
        [TestCase("the others leave", true, false)]
        [TestCase("the others' planeswalkers", true, true)]
        public void SuppressorSkyguardLooksForSomebodyWhoIsNotAttacked(string how, bool triggers, bool prevents)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Suppressor Skyguard"));
            var walkers = new[] { game.Put(2, Planeswalker(3)), game.Put(3, Planeswalker(3)) };
            var (first, second, third) = (game.Put(1, Named("First", 2, 2)), game.Put(1, Named("Second", 2, 2)), game.Put(1, Named("Third", 2, 2)));
            if (how == "everybody") game.Attack((first, At(0)), (second, At(2)), (third, At(3)));
            else if (how == "the others' planeswalkers") game.Attack((first, At(0)), (second, On(walkers[0])), (third, On(walkers[1])));
            else game.Attack((first, At(0)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(triggers ? 1 : 0));
            if (how == "the others leave") foreach (var player in new[] { 2, 3 }) game.Submit(new Concede(player));
            Finish(game);
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(prevents ? 40 : 38));
        }

        [TestCase(1, false)]
        [TestCase(2, true)]
        public void ArgothianElderNeedsTwoLands(int lands, bool canUse)
        {
            var game = new TestGame().Main();
            var elder = game.Put(0, Real("Argothian Elder"));
            for (var i = 0; i < lands; i++) game.Put(i, Forest);
            Assert.That(CanUse(game, elder), Is.EqualTo(canUse));
        }

        [Test]
        public void ApheliaHalvesWhatIsLeftAfterTheDamage()
        {
            var game = new TestGame().Main();
            var aphelia = game.Put(0, Real("Aphelia, Viper Whisperer"));
            var snake = game.Put(0, Named("Snake", 2, 2, "Snake"));
            Effects(game).ChangeLife(1, -28);
            game.GiveMana(0, "CCCCB");
            game.Use(0, aphelia, "whenever one or more Gorgons");
            Finish(game);
            AttackUntilBlocks(game, (aphelia, At(1)), (snake, At(1)));
            game.PassAround();
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(4), "12, then 9, then half of it.");
        }

        [TestCase(false, false)]
        [TestCase(true, true)]
        public void HellsCaretakerCannotReturnItself(bool hasOther, bool canUse)
        {
            var game = new TestGame().Main(3);
            var caretaker = game.Put(0, Real("Hell's Caretaker"));
            var other = hasOther ? game.Put(0, Named("Other", 1, 1), ZoneType.Graveyard) : null;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(CanUse(game, caretaker), Is.EqualTo(canUse));
            if (!hasOther) return;
            game.Use(0, caretaker, "Return", On(other));
            Finish(game);
            Assert.That((caretaker.Zone, other.Zone, other.SummoningSickness), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true)));
            game.Main();
            Assert.That(ActionRules.GetAttackerError(game.State, 0, new AttackDeclaration(other.InstanceId, At(1))), Is.Not.Null);
        }

        [Test]
        public void FlameblastDragonChoosesXAsTheAbilityResolves()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Flameblast Dragon"));
            game.Attack((dragon, At(1)));
            Answer(game, "P2");
            Assert.That(game.State.Stack.Single().Targets.Single(), Is.EqualTo(At(2)));
            game.GiveMana(0, "CCCR");
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            Finish(game, "3", "Pay", "Yes");
            Assert.That((game.Player(2).Life, game.Player(0).ManaPool.Total), Is.EqualTo((37, 0)));
        }

        [Test]
        public void GhiredsBelligerenceWatchesOnlyWhoWasHurt()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("Create a 1/1 green Saproling creature token."), "G");
            var (small, large, safe) = (game.Put(1, Named("Small", 1, 1)), game.Put(1, Named("Large", 3, 3)), game.Put(1, Named("Safe", 3, 3)));
            var card = game.Put(0, Real("Ghired's Belligerence"), ZoneType.Hand);
            game.GiveMana(0, "CCCRR");
            game.Submit(new CastSpell(0, card.InstanceId, x: 3, targets: new[] { On(small), On(large), On(safe) }));
            Answer(game, "1 for");
            Effects(game).AddContinuousEffect(new ContinuousEffect(new[] { safe }, new Modification { Keywords = new[] { "Hexproof" } }, Duration.EndOfTurn, 0));
            Finish(game);
            Assert.That((small.Zone, large.DamageMarked, safe.DamageMarked, game.Named(0, "Saproling").Count), Is.EqualTo((ZoneType.Graveyard, 1, 0, 2)));
            Kill(game, safe);
            Assert.That(game.Named(0, "Saproling").Count, Is.EqualTo(2));
            Kill(game, large);
            Assert.That(game.Named(0, "Saproling").Count, Is.EqualTo(3));
        }

        [Test]
        public void TrepanationBladeCountsTheLandToo()
        {
            var game = new TestGame().Main();
            var (bear, blade, walker) = (game.Put(0, Named("Bear", 2, 2)), game.Put(0, Real("Trepanation Blade")), game.Put(2, Planeswalker(5)));
            Effects(game).Attach(blade.InstanceId, bear.InstanceId);
            var cards = new[] { Forest, Artifact("Rock"), Artifact("Rock") }.Select(c => game.PutOnTop(2, c)).ToList();
            game.Attack((bear, On(walker)));
            Finish(game);
            Assert.That((bear.Power, cards.All(c => c.Zone == ZoneType.Graveyard), game.Player(2).Graveyard.Count), Is.EqualTo((5, true, 3)));
        }

        [Test]
        public void CapitalPunishmentTakesWhatThereIs()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            var (bear, card) = (game.Put(1, Bear), game.Put(1, Bear, ZoneType.Hand));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(2, Bear)).ToList();
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Resolve(0, Real("Capital Punishment"), "CCCCBB");
            for (var i = 0; i < 4; i++)
            {
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(i), "In turn order, and nobody may abstain.");
                Assert.That(game.Options.Count, Is.EqualTo(2));
                game.Choose(game.Options.FindIndex(o => o.ToLowerInvariant().Contains(i % 2 == 0 ? "death" : "taxes")));
            }
            Finish(game);
            Assert.That((bear.Zone, card.Zone, bears.Count(b => b.Zone == ZoneType.Graveyard), hands[2] - game.Player(2).Hand.Count, hands[3] - game.Player(3).Hand.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 2, 2, 2)));
        }

        [Test]
        public void SecretPlansNoLongerHelpsWhoIsTurnedUp()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Secret Plans"));
            var morph = game.Put(0, MockDecks.Card("Hidden", "{3}{G}", "Creature — Beast", "Morph {G}", 2, 2), ZoneType.Hand);
            foreach (var request in Effects(game).PutFaceDown(morph.InstanceId, 0, false)) Assert.Fail(request.Prompt);
            Assert.That((morph.IsFaceDown, morph.Toughness), Is.EqualTo((true, 3)));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(morph), 2);
            game.Notice();
            Assert.That(morph.Zone, Is.EqualTo(ZoneType.Battlefield));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "G");
            game.Use(0, morph, "morph cost");
            Finish(game);
            Assert.That((morph.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void TreefolkUmbraChangesOnlyCombatDamage()
        {
            var game = new TestGame().Main();
            var (bear, other) = (game.Put(0, Named("Mine", 1, 4)), game.Put(1, Named("Theirs", 1, 9)));
            Effects(game).Attach(game.Put(0, Real("Treefolk Umbra")).InstanceId, bear.InstanceId);
            game.Resolve(0, Sorcery("Target creature you control fights target creature you don't control."), "G", On(bear), On(other));
            Finish(game);
            Assert.That((bear.Power, bear.Toughness, other.DamageMarked), Is.EqualTo((1, 6, 1)));
            game.Fight(bear, At(1), other);
            game.PassAround();
            Assert.That(other.DamageMarked, Is.EqualTo(7));
        }

        [Test]
        public void SporolothAncientOffersACheaperSaproling()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sporoloth Ancient"));
            var thallid = game.Put(0, Creature(1, 1, "At the beginning of your upkeep, put a spore counter on this creature.\nRemove three spore counters from this creature: Create a 1/1 green Saproling creature token.", "Fungus"));
            Effects(game).AddCounters(thallid.InstanceId, "spore", 5);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Count(a => a.CardId == thallid.InstanceId), Is.EqualTo(2));
            game.Use(0, thallid, "Remove two");
            Finish(game);
            game.Use(0, thallid, "Remove three");
            Finish(game);
            Assert.That((game.Named(0, "Saproling").Count, thallid.GetCounters("spore")), Is.EqualTo((2, 0)));
        }

        [Test]
        public void RushOfKnowledgeCountsXAsZeroOnTheBattlefield()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 0, 0), ZoneType.Hand);
            game.GiveMana(0, "CCCCCGG");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 5));
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Rush of Knowledge"), "CCCCU");
            Finish(game);
            Assert.That((hydra.Power, game.Player(0).Hand.Count - hand), Is.EqualTo((5, 2)));
        }
        // ---------------------------------------------------------------- Places 9,672 and following

        [Test]
        public void AllOfHistoryTravelsOnceForEachCopy()
        {
            var game = new TestGame().Main();
            var clock = game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            Effects(game).AddCounters(clock.InstanceId, "time", 5);
            CastFree(game, 0);
            Finish(game);
            game.Cast(0, Real("All of History, All at Once"), "CCUU");
            Finish(game, "Remove", "remove");
            Assert.That(clock.GetCounters("time"), Is.EqualTo(3), "One copy, and the spell itself.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ThievesAuctionLeavesAurasWithoutAHost(bool hasCreature)
        {
            var game = new TestGame().Main();
            var land = game.Put(1, Forest);
            var aura = game.Put(1, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            var creature = game.Put(1, Bear);
            Effects(game).Attach(aura.InstanceId, creature.InstanceId);
            if (!hasCreature)
            {
                game.Resolve(0, Instant("Until end of turn, target land becomes a 2/2 creature that's still a land."), "G", On(land));
                Effects(game).Attach(aura.InstanceId, land.InstanceId);
                Effects(game).MoveCard(creature.InstanceId, ZoneType.Hand);
            }
            game.Resolve(0, Real("Thieves' Auction"), "CCCCRRR");
            if (hasCreature) Assert.That(game.Options.Any(o => o.Contains(aura.Name)), Is.False, "Nothing is there that it could enchant.");
            Finish(game, aura.Name, "Bear", "Forest");
            Assert.That((land.Zone, aura.Zone), Is.EqualTo((ZoneType.Battlefield, hasCreature ? ZoneType.Battlefield : ZoneType.Exile)));
            if (hasCreature) Assert.That((aura.AttachedToId, aura.ControllerId, creature.ControllerId), Is.EqualTo(((int?)creature.InstanceId, 1, 0)));
        }

        [Test]
        public void ThievesAuctionPutsTriggersOnTheStackAfterwards()
        {
            var game = new TestGame().Main();
            var seer = game.Put(3, MockDecks.Card("Seer", "{1}", "Creature — Bird", "Whenever a creature enters, you gain 1 life.", 1, 1));
            game.Put(1, Bear);
            game.Put(2, Bear);
            game.Resolve(0, Real("Thieves' Auction"), "CCCCRRR");
            Answer(game, "Seer");
            Assert.That((game.Player(0).Life, seer.ControllerId, game.State.Stack.Count), Is.EqualTo((40, 0, 3)));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [TestCase("Dusk Rose Reliquary")]
        [TestCase("On Thin Ice")]
        public void NothingIsExiledOnceTheSourceIsGone(string name)
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, Bear);
            game.Put(0, MockDecks.Card("Cold Place", "", "Snow Land", "{T}: Add {G}."));
            game.Put(0, Artifact("Rock"));
            var card = game.Cast(0, Real(name), "W");
            Answer(game, "Rock", "Cold Place");
            game.PassAround();
            Answer(game, "Bear");
            Assert.That((card.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1)));
            Effects(game).Destroy(new[] { card.InstanceId });
            Finish(game);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void MuerrasManaIsChosenForEachRaccoonAndCanBeAnswered()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Muerra, Trash Tactician"));
            game.Put(0, Named("Raccoon", 1, 1, "Raccoon"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Notice();
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)), "It is no mana ability.");
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(0);
            game.Choose(1);
            Assert.That((game.Player(0).ManaPool[ManaType.R], game.Player(0).ManaPool[ManaType.G]), Is.EqualTo((1, 1)));
        }

        [Test]
        public void MuerrasCardsCanBePlayedWithoutHer()
        {
            var game = new TestGame().Main();
            var muerra = game.Put(0, Real("Muerra, Trash Tactician"));
            var top = new[] { game.PutOnTop(0, Forest), game.PutOnTop(0, Bear) };
            game.Cast(0, Artifact("Eight", 8), "CCCCCCCC");
            Finish(game);
            Assert.That((game.Player(0).Life, top[0].Zone, top[1].Zone), Is.EqualTo((43, ZoneType.Exile, ZoneType.Exile)));
            Kill(game, muerra);
            bool CanPlay() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == top[0].InstanceId);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(CanPlay(), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(CanPlay(), Is.False);
        }

        [Test]
        public void ForcefulDenialCannotCounterItself()
        {
            var game = new TestGame().Main();
            var denial = game.Put(0, Real("Forceful Denial"), ZoneType.Hand);
            game.GiveMana(0, "CCCUU");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == denial.InstanceId), Is.False);
        }

        [TestCase("stays", ZoneType.Library)]
        [TestCase("graveyard", ZoneType.Graveyard)]
        [TestCase("hand", ZoneType.Hand)]
        public void TerritoryCullerNeedsNotShowTheCreature(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Territory Culler"));
            var top = game.PutOnTop(0, Bear);
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            game.Notice();
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(2), string.Join(" | ", game.Options));
            game.Choose(how == "hand" ? 0 : 1);
            if (how != "hand") game.Choose(how == "graveyard" ? 0 : 1);
            Assert.That((top.Zone, game.State.PendingChoice == null), Is.EqualTo((zone, true)));
        }

        [Test]
        public void EaterOfVirtueGivesTheKindsOfProtectionAndHexproof()
        {
            var game = new TestGame().Main();
            var eater = game.Put(0, Real("Eater of Virtue"));
            var (first, second) = (game.Put(0, Creature(1, 1, "Hexproof from black\nProtection from red")), game.Put(0, Bear));
            Effects(game).Attach(eater.InstanceId, first.InstanceId);
            Kill(game, first);
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Exile));
            Effects(game).Attach(eater.InstanceId, second.InstanceId);
            game.Main(1);
            game.GiveMana(1, "BBRRGG");
            CardInstance Shrink(string cost) => game.Put(1, Instant("Target creature gets -1/-1 until end of turn.", cost), ZoneType.Hand);
            game.AssertRejected(new CastSpell(1, Shrink("{B}").InstanceId, targets: new[] { On(second) }), "");
            game.AssertRejected(new CastSpell(1, Shrink("{R}").InstanceId, targets: new[] { On(second) }), "");
            game.Submit(new CastSpell(1, Shrink("{G}").InstanceId, targets: new[] { On(second) }));
        }

        [TestCase(true, 2)]
        [TestCase(false, 1)]
        public void CracklingSpellslingerHasToBeCast(bool isCast, int damage)
        {
            var game = new TestGame().Main();
            if (isCast) game.Resolve(0, Real("Crackling Spellslinger"), "CCCRR");
            else game.Engine.MoveCard(game.Put(0, Real("Crackling Spellslinger"), ZoneType.Graveyard), ZoneType.Battlefield);
            Finish(game);
            game.Cast(0, Sorcery("~ deals 1 damage to target opponent.", "{R}"), "R", At(1));
            Finish(game, "P1");
            Assert.That(game.State.Players.Where(p => p.PlayerId > 0).Sum(p => 40 - p.Life), Is.EqualTo(damage));
        }

        [Test]
        public void CopiesOfStormAreNotCast()
        {
            var game = new TestGame().Main();
            var life = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Real("Crackling Spellslinger"), "CCCRR");
                Finish(game);
                CastFree(game, 0);
                Finish(game);
                life.Add(game.Player(0).Life);
            }
            Assert.That(string.Join(",", life), Is.EqualTo("42,46"), "Once for the Spellslinger, and then for the three spells before it. The copy does not count.");
        }

        [Test]
        public void LegolasSeesBothKindsOfTargetsOnce()
        {
            var game = new TestGame().Main();
            var legolas = game.Put(0, Real("Legolas, Master Archer"));
            var (first, second, wall) = (game.Put(1, Named("First", 1, 1)), game.Put(2, Named("Second", 1, 1)), game.Put(1, Named("Wall", 0, 9)));
            var spell = game.Cast(0, Sorcery("Tap up to three target creatures."), "G", On(legolas), On(first), On(second));
            game.Notice();
            Answer(game, "Wall", "put a +1/+1");
            Assert.That(game.State.Stack.Count, Is.EqualTo(3), "The spell, one for himself and one for the others.");
            Effects(game).CounterStackItem(game.State.Stack.First(i => i.SourceCardId == spell.InstanceId).Id);
            Finish(game);
            Assert.That((Counters(legolas), wall.DamageMarked > 0, first.IsTapped), Is.EqualTo((1, true, false)));
        }

        [Test]
        public void TolsimirsWolfIsUniqueAndBothColors()
        {
            var game = new TestGame().Main();
            var tolsimir = game.Put(0, Real("Tolsimir Wolfblood"));
            game.Use(0, tolsimir, "Voja");
            Finish(game);
            var voja = game.Named(0, "Voja").Single();
            Assert.That((voja.Power, voja.Toughness), Is.EqualTo((4, 4)));
            Effects(game).SetTapped(tolsimir.InstanceId, false);
            game.Use(0, tolsimir, "Voja");
            Finish(game);
            Assert.That(game.Named(0, "Voja").Count, Is.EqualTo(1));
        }

        [Test]
        public void TechnomancerFindsOldCardsAndCountsXAsNothing()
        {
            var game = new TestGame().Main();
            CardDefinition Robot(string name, string cost) => MockDecks.Card(name, cost, "Artifact Creature — Construct", "", 1, 1);
            var old = game.Put(0, Robot("Old One", "{4}"), ZoneType.Graveyard);
            var (big, x, small) = (game.PutOnTop(0, Robot("Big One", "{5}")), game.PutOnTop(0, Robot("Walker", "{X}{X}")), game.PutOnTop(0, Robot("Small One", "{2}")));
            game.Resolve(0, Real("Technomancer"), "CCCCCBB");
            Finish(game, "Old One", "Small One", "Walker");
            Assert.That((old.Zone, small.Zone, x.Zone, big.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void SierraSeesEveryFoodThatIsSacrificed()
        {
            var game = new TestGame().Main();
            var sierra = game.Put(0, Real("Sierra, Nuka's Biggest Fan"));
            Effects(game).AddCounters(sierra.InstanceId, "quest", 3);
            var candy = game.Put(0, MockDecks.Card("Candy Trail", "{1}", "Artifact — Food Clue", ""));
            Effects(game).Sacrifice(new[] { candy.InstanceId });
            Finish(game);
            Assert.That((sierra.Power, sierra.Toughness), Is.EqualTo((6, 7)));
        }

        [Test]
        public void GalesRedirectionCountsTheXOfASpellThatCannotBeCountered()
        {
            var game = new TestGame().Main(1);
            var wave = game.Put(1, MockDecks.Card("Big Wave", "{X}{U}", "Sorcery", "This spell can't be countered.\nYou gain X life."), ZoneType.Hand);
            game.GiveMana(1, "CCCCCCCCCCCCCU");
            game.Submit(new CastSpell(1, wave.InstanceId, x: 13));
            HandOver(game, 0);
            game.Cast(0, Real("Gale's Redirection"), "CCCUU", On(wave));
            Finish(game);
            Assert.That(wave.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == wave.InstanceId), Is.True, "With 14 for the spell every roll is 15 or more, so it is free.");
        }

        [TestCase("dies", 2, 1)]
        [TestCase("dies with it", 2, 1)]
        [TestCase("belongs to you", 2, 0)]
        public void DeadMansChestLooksAtTheOwner(string how, int cards, int owner)
        {
            var game = new TestGame().Main();
            var creature = game.Put(owner, Named("Pirate", 1, 1));
            if (how == "belongs to you") Take(game, 1, creature);
            var chest = game.Put(0, Real("Dead Man's Chest"));
            Effects(game).Attach(chest.InstanceId, creature.InstanceId);
            Shift(game, creature, 1);
            for (var i = 0; i < 3; i++) game.PutOnTop(owner, Bear);
            if (how == "dies with it") Effects(game).Destroy(new[] { creature.InstanceId, chest.InstanceId });
            else Effects(game).Destroy(new[] { creature.InstanceId });
            Finish(game);
            var exiled = game.Player(owner).Exile.Where(c => c.Name == Bear.Name).ToList();
            Assert.That(exiled.Count, Is.EqualTo(cards), "Its power was 2.");
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCC");
            Assert.That(exiled.All(c => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == c.InstanceId)), Is.True, "Any type of mana.");
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(exiled.Any(c => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == c.InstanceId)), Is.False);
        }

        [Test]
        public void DeadMansChestDoesNotStayOnYourOwnCreature()
        {
            var game = new TestGame().Main();
            var creature = game.Put(1, Bear);
            var chest = game.Put(0, Real("Dead Man's Chest"));
            Effects(game).Attach(chest.InstanceId, creature.InstanceId);
            Take(game, 0, creature);
            game.Notice();
            Assert.That((chest.Zone, creature.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [TestCase("new", true)]
        [TestCase("taken", true)]
        [TestCase("old", false)]
        public void EchoAsksWhoeverGotItSinceTheLastUpkeep(string how, bool isAsked)
        {
            var game = new TestGame().Main();
            var shredder = how == "new" ? game.Resolve(0, Real("Bone Shredder"), "CCB") : game.Put(how == "taken" ? 1 : 0, Real("Bone Shredder"));
            if (how == "taken")
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 2);
                shredder = game.State.Battlefield.FirstOrDefault(c => c == shredder) ?? game.Put(1, Real("Bone Shredder"));
                Take(game, 0, shredder);
            }
            if (how == "old")
            {
                for (var turn = 1; turn <= 4; turn++)
                {
                    if (turn == 4) game.GiveMana(0, "");
                    game.AdvanceTo(TurnStep.Upkeep, turn % 4);
                    if (turn < 4) continue;
                    game.GiveMana(0, "CCB");
                    Finish(game, "Pay", "Yes");
                    Assert.That(shredder.Zone, Is.EqualTo(ZoneType.Battlefield), "Paid once.");
                }
                game.Main(3);
            }
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(isAsked ? 1 : 0));
            Finish(game, "No", "Don't", "Sacrifice");
            Assert.That(shredder.Zone, Is.EqualTo(isAsked ? ZoneType.Graveyard : ZoneType.Battlefield));
        }

        [Test]
        public void CathodionsManaIsGoneAfterTheStep()
        {
            var game = new TestGame().Main();
            var cathodion = game.Put(0, Real("Cathodion"));
            Effects(game).Destroy(new[] { cathodion.InstanceId });
            game.Notice();
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
            game.PassAround();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [TestCase("moves", 1)]
        [TestCase("stays", 0)]
        [TestCase("takes a creature", 1)]
        [TestCase("wakes an artifact", 1)]
        [TestCase("puts a creature to sleep", 0)]
        [TestCase("gives it away", 0)]
        [TestCase("silences Siona", 0)]
        public void SionaLooksAtWhatTheAuraMakesOfIt(string how, int soldiers)
        {
            var game = new TestGame().Main();
            var siona = game.Put(0, Real("Siona, Captain of the Pyleas"));
            var (mine, other, theirs, rock) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear), game.Put(0, Artifact("Rock")));
            game.Notice();
            var text = how == "takes a creature" ? "Enchant creature\nYou control enchanted creature." : how == "wakes an artifact" ? "Enchant artifact\nEnchanted artifact is a creature with base power and toughness 5/5 in addition to its other types."
                : how == "puts a creature to sleep" ? "Enchant creature\nEnchanted permanent is a colorless land with \"{T}: Add {C}\" and loses all other card types and abilities." : how == "gives it away" ? "Enchant creature\nThe player to your left controls enchanted creature."
                : how == "silences Siona" ? "Enchant creature\nEnchanted creature loses all abilities." : "Enchant creature\nEnchanted creature gets +1/+1.";
            if (how == "moves" || how == "stays")
            {
                var aura = game.Put(0, Aura(text));
                Effects(game).Attach(aura.InstanceId, mine.InstanceId);
                Finish(game);
                foreach (var token in game.Named(0, "Human Soldier")) Effects(game).MoveCard(token.InstanceId, ZoneType.Graveyard);
                Effects(game).Attach(aura.InstanceId, (how == "moves" ? other : mine).InstanceId);
            }
            else if (how == "gives it away")
            {
                var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
                Effects(game).Attach(aura.InstanceId, theirs.InstanceId);
            }
            else game.Resolve(0, Aura(text), "G", On(how == "takes a creature" ? theirs : how == "wakes an artifact" ? rock : how == "silences Siona" ? siona : mine));
            Finish(game);
            Assert.That(game.Named(0, "Human Soldier").Count, Is.EqualTo(soldiers));
        }

        [TestCase("Cycling {2}", 2)]
        [TestCase("", 4)]
        [TestCase("gains", 2)]
        [TestCase("can't be blocked", 4)]
        [TestCase("land", 2)]
        public void MuragandaPetroglyphsAskForNoTextAtAll(string how, int power)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Muraganda Petroglyphs"));
            var card = how == "land" ? game.Put(0, Forest) : game.Put(0, Creature(2, 2, how.StartsWith("Cycling", System.StringComparison.Ordinal) ? how : ""));
            if (how == "land") game.Resolve(0, Instant("Until end of turn, target land becomes a 2/2 creature that's still a land."), "G", On(card));
            if (how == "gains") game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", On(card));
            if (how == "can't be blocked") game.Resolve(0, Instant("Target creature can't be blocked this turn."), "G", On(card));
            Assert.That((card.IsCreature, card.Power), Is.EqualTo((true, power)));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void RealmSeekersCountItselfInAHand(bool isFromHand, int more)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var seekers = game.Put(0, Real("Realm Seekers"), isFromHand ? ZoneType.Hand : ZoneType.Graveyard);
            var others = game.State.Players.Sum(p => p.Hand.Count(c => c != seekers));
            if (isFromHand) game.Resolve(0, Instant("You may put a creature card from your hand onto the battlefield."), "G");
            else game.Resolve(0, Instant("Return target creature card from your graveyard to the battlefield."), "G", On(seekers));
            Finish(game, "Realm Seekers");
            Assert.That(Counters(seekers), Is.EqualTo(others + more));
        }

        [TestCase(1, 2)]
        [TestCase(2, 3)]
        public void PanopticProjektorsAddUp(int projektors, int times)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < projektors; i++) game.Put(0, Real("Panoptic Projektor"));
            game.Put(0, Enchantment("Whenever a permanent you control is turned face up, you gain 1 life."));
            var card = game.Put(0, Creature(2, 2, "Morph {G}\nWhen this creature is turned face up, you gain 10 life."), ZoneType.Hand);
            game.GiveMana(0, "CCCG");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: card.PlayableFaces.Last()));
            Finish(game);
            Assert.That(card.IsFaceDown, Is.True);
            game.Use(0, card, "face up");
            Finish(game);
            Assert.That(game.Player(0).Life - 40, Is.EqualTo(11 * times));
        }

        [Test]
        public void TemptWithReflectionsAsksInTurnOrderAndCopiesTogether()
        {
            var game = new TestGame().Main();
            var original = game.Put(0, MockDecks.Card("Mirror Beast", "{X}{G}", "Creature — Beast", "When this creature enters, you gain X life plus 1 life.\nWhen this creature enters, you gain 1 life.", 2, 2));
            game.Resolve(0, Real("Tempt with Reflections"), "CCCU", On(original));
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null && game.State.PendingChoice.Type == ChoiceType.YesOrNo)
            {
                Assert.That(game.State.Players.Skip(1).Sum(p => game.Named(p.PlayerId, "Mirror Beast").Count), Is.EqualTo(0));
                asked.Add(game.State.DecisionPlayerId);
                game.Say(game.State.DecisionPlayerId == 2 ? "No" : "Yes");
            }
            Assert.That(string.Join(",", asked), Is.EqualTo("1,2,3"));
            Assert.That(string.Join(",", game.State.Players.Select(p => game.Named(p.PlayerId, "Mirror Beast").Count)), Is.EqualTo("4,1,0,1"));
            Assert.That(game.State.Players.All(p => p.Life == 40), Is.True);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((43, 41)));
        }

        [Test]
        public void TemptWithReflectionsDoesNothingWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Tempt with Reflections"), "CCCU", On(bear));
            Effects(game).Destroy(new[] { bear.InstanceId });
            Finish(game, "Yes");
            Assert.That(game.State.Battlefield.Count(c => c.Name == Bear.Name), Is.EqualTo(0));
        }

        [Test]
        public void ErtaisScornCostsOnlyOneBlueLess()
        {
            var game = new TestGame().Main(1);
            for (var player = 1; player <= 2; player++)
            {
                for (var i = 0; i < 2; i++)
                {
                    CastFree(game, player);
                    Finish(game);
                }
            }
            HandOver(game, 1);
            var bear = game.Cast(1, Bear, "CG");
            HandOver(game, 0);
            var scorn = game.Put(0, Real("Ertai's Scorn"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.AssertRejected(new CastSpell(0, scorn.InstanceId, targets: new[] { On(bear) }), "");
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, scorn.InstanceId, targets: new[] { On(bear) }));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void OminousHarvestCountsEverythingThatDied()
        {
            var game = new TestGame().Main();
            var watcher = game.Put(0, Enchantment("Whenever you cast a spell, you gain 1 life."));
            Effects(game).CreateTokens(1, Bear, 1, false);
            Effects(game).Destroy(game.State.Battlefield.Where(c => c.IsToken).Select(c => c.InstanceId).Append(game.Put(2, Forest).InstanceId).Append(game.Put(0, Artifact("Rock")).InstanceId).ToList());
            var hand = game.Player(3).Hand.Count;
            game.Cast(0, Real("Ominous Harvest"), "CCB", At(3));
            Finish(game, "P3");
            Assert.That((game.Player(3).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((4, 41)), "Three permanents and the spell itself. Only one was cast.");
        }

        [Test]
        public void ReturnThePastWorksAtOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Return the Past"));
            var spell = game.Cast(0, Instant("You gain 1 life.", "{G}"), "G");
            game.PassAround();
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0));
            game.GiveMana(0, "G");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == spell.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, spell.Zone), Is.EqualTo((42, ZoneType.Exile)));
            var other = game.Put(0, Instant("You gain 1 life.", "{G}"), ZoneType.Graveyard);
            game.Main(1);
            HandOver(game, 0);
            game.GiveMana(0, "G");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == other.InstanceId), Is.False);
        }

        [Test]
        public void GarruksHordeDoesNotHoldTheTopCard()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Garruk's Horde"));
            bool CanCast(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            var arbor = game.PutOnTop(0, MockDecks.Card("Dryad Arbor", "", "Land Creature — Forest Dryad", "", 1, 1));
            game.GiveMana(0, "GGGGGG");
            Assert.That((LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == arbor.InstanceId), CanCast(arbor)), Is.EqualTo((false, false)));
            var cycler = game.PutOnTop(0, Creature(2, 2, "Flash\nCycling {G}"));
            Assert.That((CanCast(cycler), LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == cycler.InstanceId)), Is.EqualTo((true, false)));
            game.Main(1);
            HandOver(game, 0);
            game.GiveMana(0, "GGGGGG");
            Assert.That(CanCast(cycler), Is.True, "It has flash.");
            var slow = game.PutOnTop(0, Bear);
            Assert.That((CanCast(slow), CanCast(cycler)), Is.EqualTo((false, false)));
        }

        [Test]
        public void GoblinAssaultSendsAllGoblins()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Goblin Assault"));
            game.Main(1);
            var (goblin, bear) = (game.Put(1, Named("Goblin", 1, 1, "Goblin")), game.Put(1, Bear));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            while (game.State.Step != TurnStep.DeclareAttackers) game.Pass();
            game.AssertRejected(new DeclareAttackers(1), "");
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(goblin.InstanceId, At(0))));
            Assert.That((IsAttacking(game, goblin), IsAttacking(game, bear)), Is.EqualTo((true, false)));
        }

        [TestCase("Cemetery Recruitment", "CB")]
        [TestCase("Grapple with Death", "CBG")]
        public void NothingElseHappensWithoutTheTarget(string name, string mana)
        {
            var game = new TestGame().Main();
            var isCard = name == "Cemetery Recruitment";
            var target = game.Put(isCard ? 0 : 1, Named("Zombie", 2, 2, "Zombie"), isCard ? ZoneType.Graveyard : ZoneType.Battlefield);
            game.Cast(0, Real(name), mana, On(target));
            Effects(game).MoveCard(target.InstanceId, ZoneType.Exile);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((hand, 40)));
        }

        [Test]
        public void TheRoyalFuneralForgetsCardsThatLeaveExile()
        {
            var game = new TestGame().Main();
            CardDefinition Legend(string name, int cost) => MockDecks.Card(name, "{" + cost + "}", "Legendary Creature — Human", "", 1, 1);
            var (king, queen) = (game.Put(0, Legend("King", 3), ZoneType.Graveyard), game.Put(0, Legend("Queen", 5), ZoneType.Graveyard));
            var hand = game.Player(0).Hand.Count;
            var funeral = game.Resolve(0, Real("The Kenriths' Royal Funeral"), "CCWB");
            Finish(game, "King", "Queen");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((5, 35)));
            var heir = game.Put(0, Legend("Heir", 4), ZoneType.Hand);
            bool CanCast() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == heir.InstanceId);
            game.GiveMana(0, "CC");
            Assert.That(CanCast(), Is.True);
            Effects(game).MoveCard(king.InstanceId, ZoneType.Hand);
            Assert.That(CanCast(), Is.False);
            game.GiveMana(0, "C");
            Assert.That(CanCast(), Is.True);
        }

        [Test]
        public void TotentanzMournsEverybodyWhoDiesWithHim()
        {
            var game = new TestGame().Main();
            var totentanz = game.Put(0, Real("Totentanz, Swarm Piper"));
            Kill(game, totentanz, game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear));
            Assert.That(game.Named(0, "Rat").Count, Is.EqualTo(3));
            Assert.That(CanBlock(game, game.Named(0, "Rat")[0], game.Put(1, Bear)), Is.False);
        }

        [Test]
        public void MuddleOnlyGetsOneMyriad()
        {
            var game = new TestGame().Main();
            var muddle = game.Put(0, Real("Muddle, the Ever-Changing"));
            var (first, second) = (game.Put(0, Creature(3, 3, "When this creature enters, you gain 5 life.", "Bird")), game.Put(0, Named("Second", 4, 4)));
            CastFree(game, 0);
            Answer(game, first.Name);
            CastFree(game, 0);
            Answer(game, "Second");
            Finish(game);
            Assert.That((muddle.Name, muddle.Power, game.Player(0).Life), Is.EqualTo((first.Name, 3, 42)), "The first ability still resolves, after the second one. Nothing has entered.");
            game.Attack((muddle, At(1)));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "Myriad, once.");
            Finish(game, "Yes", "P2", "P3");
            Assert.That(game.State.Combat.Attackers.Count, Is.EqualTo(3));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(muddle.Name, Does.StartWith("Muddle"));
        }

        [Test]
        public void DemonstrateResolvesForTheOpponentFirst()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Silverquill Lecturer"));
            var hydra = game.Put(0, MockDecks.Card("Little Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "CCG");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 2));
            game.Notice();
            game.PassAround();
            Answer(game, "Yes", "P2");
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            var order = new System.Collections.Generic.List<string>();
            while (game.State.Stack.Count > 0)
            {
                game.PassAround();
                order.Add(string.Join("", game.State.Players.Select(p => game.Named(p.PlayerId, "Little Hydra").Count)));
            }
            Assert.That(string.Join(" ", order), Is.EqualTo("0010 1010 2010"));
            Assert.That((game.Named(2, "Little Hydra")[0].Power, game.State.History.Any(e => e.Type == TriggerType.TokenCreated)), Is.EqualTo((3, false)), "X is the same, and the copies are not created.");
        }

        [TestCase(0, 2, true)]
        [TestCase(1, 1, true)]
        [TestCase(2, 1, false)]
        public void RavenEagleNeedsTheSecondCard(int before, int then, bool isSeen)
        {
            var game = new TestGame().Main(1);
            for (var i = 0; i < before; i++) Draws(game, 0);
            game.Put(0, Real("Raven Eagle"));
            for (var i = 0; i < then; i++) Draws(game, 0);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo(isSeen ? (41, 39) : (40, 40)));
        }

        private static void Draws(TestGame game, int player)
        {
            HandOver(game, player);
            game.Resolve(player, Instant("Draw a card.", "{0}"), "");
        }

        [Test]
        public void RoarOfTheFifthPeopleKeepsItsAbility()
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Two("Huatli, Poet of Unity"));
            game.GiveMana(0, "CCCRR");
            game.Use(0, saga, "transformed");
            Finish(game);
            var creature = game.Put(0, Bear);
            bool HasMana() => creature.Effective.ManaOptions.Count > 0;
            Assert.That((saga.GetCounters(CounterType.Lore), HasMana()), Is.EqualTo((1, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((saga.GetCounters(CounterType.Lore), HasMana()), Is.EqualTo((2, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((saga.GetCounters(CounterType.Lore), HasMana()), Is.EqualTo((3, true)));
            Effects(game).Destroy(new[] { saga.InstanceId });
            Assert.That(HasMana(), Is.False);
        }

        [TestCase(2, 5)]
        [TestCase(0, 2)]
        public void FullFloweringPopulatesOneByOne(int x, int tokens)
        {
            var game = new TestGame().Main();
            Effects(game).CreateTokens(0, Named("Cat", 1, 1), 1, false);
            Effects(game).CreateTokens(0, Named("Dog", 2, 2), 1, false);
            game.Put(0, Enchantment("Whenever a creature you control enters, you gain 1 life."));
            var spell = game.Put(0, Real("Full Flowering"), ZoneType.Hand);
            game.GiveMana(0, new string('C', 2 * x) + "G");
            game.Submit(new CastSpell(0, spell.InstanceId, x: x));
            game.PassAround();
            if (x > 0) game.Say("Cat", "Dog");
            Assert.That((game.State.Battlefield.Count(c => c.IsToken), game.State.Stack.Count, game.Player(0).Life), Is.EqualTo((2 + x, x, 40)));
            Finish(game);
            Assert.That((game.Named(0, "Cat").Count, game.Named(0, "Dog").Count, game.Player(0).Life), Is.EqualTo((x > 0 ? 2 : 1, x > 0 ? 2 : 1, 40 + x)));
        }

        [Test]
        public void DemonicTaskmastersSacrificeEachOther()
        {
            var game = new TestGame().Main(3);
            var both = new[] { game.Put(0, Real("Demonic Taskmaster")), game.Put(0, Real("Demonic Taskmaster")) };
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Notice();
            Finish(game);
            Assert.That(both.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(0));
            var alone = game.Put(0, Real("Demonic Taskmaster"));
            game.Main(3);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(alone.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RithsGroveGivesManaBeforeItGoes()
        {
            var game = new TestGame().Main();
            var (forest, grove) = (game.Put(0, Forest), game.Put(0, Real("Rith's Grove"), ZoneType.Hand));
            game.Submit(new PlayLand(0, grove.InstanceId));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == grove.InstanceId));
            game.PassAround();
            Answer(game, "Sacrifice", "No", "Don't");
            Assert.That((grove.Zone, forest.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void RepudiatedDelayedAbilitiesDoNotComeBack()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("Create a 3/1 red Elemental creature token. Exile it at the beginning of the next end step."), "G");
            var bear = game.State.Battlefield.Single(c => c.IsToken);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var item = game.State.Stack[0];
            game.Cast(0, Two("Repudiate"), "UU", GameTarget.Ability(item.Id));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(1, 2)]
        [TestCase(2, 4)]
        [TestCase(3, 8)]
        public void ThoughtReflectionsMultiply(int reflections, int cards)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < reflections; i++) game.Put(0, Real("Thought Reflection"));
            var hand = game.Player(0).Hand.Count;
            Draws(game, 0);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [Test]
        public void CuriousHomunculusPaysForWhatItLearns()
        {
            var game = new TestGame().Main(3);
            var homunculus = game.Put(0, Two("Curious Homunculus"));
            for (var i = 0; i < 3; i++) game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == homunculus.InstanceId));
            game.PassAround();
            Assert.That((homunculus.Name, game.Player(0).ManaPool.Total), Is.EqualTo(("Voracious Reader", 1)));
            var x = game.Put(0, MockDecks.Card("Small Spark", "{X}{R}", "Instant", "You gain X life."), ZoneType.Hand);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, x.InstanceId, x: 2));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((42, 0)), "X is 2, and then it costs {1} less.");
        }

        [Test]
        public void CuriousHomunculusNeedsThemUntilTheEnd()
        {
            var game = new TestGame().Main(3);
            var homunculus = game.Put(0, Two("Curious Homunculus"));
            var cards = Enumerable.Range(0, 3).Select(_ => game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard)).ToList();
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Notice();
            Effects(game).MoveCard(cards[0].InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That(homunculus.Name, Is.EqualTo("Curious Homunculus"));
        }

        [Test]
        public void NecrosynthesisCountsTheLastPower()
        {
            var game = new TestGame().Main();
            var creature = game.Put(1, Named("Host", 1, 1));
            Effects(game).Attach(game.Put(0, Real("Necrosynthesis")).InstanceId, creature.InstanceId);
            Kill(game, game.Put(2, Bear));
            Assert.That(creature.Power, Is.EqualTo(2));
            Shift(game, creature, 1);
            Effects(game).Destroy(new[] { creature.InstanceId });
            game.Notice();
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(3));
        }

        [TestCase("Bear", false)]
        [TestCase("Sphinx Ambassador", true)]
        public void SphinxAmbassadorIsStoppedByTheRightName(string named, bool isTaken)
        {
            var game = new TestGame().Main();
            var sphinx = game.Put(0, Real("Sphinx Ambassador"));
            var bear = game.Put(1, Named("Bear", 2, 2), ZoneType.Library);
            game.Fight(sphinx, At(1));
            game.PassAround();
            game.Notice();
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
            game.Say("Bear");
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Say(named);
            Answer(game, "Yes", "Put", "Bear");
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo(isTaken ? (ZoneType.Battlefield, 0) : (ZoneType.Library, 1)));
        }

        [Test]
        public void SaheelisEmblemsAddUp()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++)
            {
                var saheeli = game.Put(0, Real("Saheeli, Filigree Master"));
                Effects(game).AddCounters(saheeli.InstanceId, CounterType.Loyalty, 4);
                game.Use(0, saheeli, "emblem");
                Finish(game);
            }
            var robot = game.Put(0, MockDecks.Card("Robot", "{1}{U}{U}", "Artifact Creature — Construct", "", 1, 1));
            Assert.That((robot.Power, robot.Toughness), Is.EqualTo((3, 3)));
            var other = game.Put(0, MockDecks.Card("Robot", "{1}{U}{U}", "Artifact Creature — Construct", "", 1, 1), ZoneType.Hand);
            bool CanCast() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == other.InstanceId);
            game.GiveMana(0, "U");
            Assert.That(CanCast(), Is.False, "Only {1} of it can be saved.");
            game.GiveMana(0, "U");
            Assert.That(CanCast(), Is.True);
        }

        [Test]
        public void EternityVesselGivesTheMissingLife()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you gain life, put a +1/+1 counter on each creature you control."));
            var bear = game.Put(0, Bear);
            Effects(game).ChangeLife(0, -28);
            var vessel = game.Resolve(0, Real("Eternity Vessel"), "CCCCCC");
            Assert.That(vessel.GetCounters("charge"), Is.EqualTo(12));
            Effects(game).ChangeLife(0, -8);
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            Finish(game, "Yes");
            Assert.That((game.Player(0).Life, Counters(bear)), Is.EqualTo((12, 1)));
            Assert.That(game.State.History.Where(e => e.Type == TriggerType.GainLife).Sum(e => e.Amount), Is.EqualTo(8));
        }

        [TestCase(1, 1, false, 1)]
        [TestCase(2, 1, false, 2)]
        [TestCase(2, 1, true, 1)]
        public void EdeCountsTheAttackersTwice(int attackers, int counters, bool leaves, int after)
        {
            var game = new TestGame().Main();
            var ede = game.Put(0, Real("ED-E, Lonesome Eyebot"));
            Effects(game).AddCounters(ede.InstanceId, "quest", counters);
            var cards = Enumerable.Range(0, attackers).Select(_ => game.Put(0, Bear)).ToArray();
            game.Attack(cards.Select(c => (c, At(1))).ToArray());
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(attackers > counters ? 1 : 0));
            if (leaves) Effects(game).Destroy(new[] { cards[0].InstanceId });
            Finish(game);
            Assert.That(ede.GetCounters("quest"), Is.EqualTo(after));
        }

        [Test]
        public void FrenziedGoblinPaysOnlyOnce()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Real("Frenzied Goblin"));
            var (first, second) = (game.Put(1, Named("First", 1, 1)), game.Put(1, Named("Second", 1, 1)));
            game.Attack((goblin, At(1)));
            Answer(game, "First");
            game.GiveMana(0, "RRR");
            Finish(game, "Pay", "Yes");
            Assert.That((game.Player(0).ManaPool.Total, first.HasKeyword(Keyword.CannotBlock), second.HasKeyword(Keyword.CannotBlock)), Is.EqualTo((2, true, false)));
        }

        [TestCase("{3}{G}", "Sorcery", false)]
        [TestCase("{2}{G}", "Sorcery", true)]
        [TestCase("{X}{G}", "Sorcery", false)]
        [TestCase("{X}{G}", "Creature — Hydra", true)]
        [TestCase("{5}{G}", "Creature — Hydra", true)]
        public void GaddockTeegLooksOnlyAtTheManaCost(string cost, string type, bool isAllowed)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Gaddock Teeg"));
            game.Put(0, Enchantment("You may cast spells from your hand without paying their mana costs."));
            var spell = game.Put(0, MockDecks.Card("Thing", cost, type, type == "Sorcery" ? "You gain 1 life." : "This creature enters with X +1/+1 counters on it.", type == "Sorcery" ? (int?)null : 1, type == "Sorcery" ? (int?)null : 1), ZoneType.Hand);
            game.GiveMana(0, "GGGGGG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.EqualTo(isAllowed));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AjanisAurasOnlyFindWhatWasThere(bool hasHost)
        {
            var game = new TestGame().Main();
            var ajani = game.Put(0, Real("Ajani, Outland Chaperone"));
            Effects(game).AddCounters(ajani.InstanceId, CounterType.Loyalty, 8);
            Effects(game).ChangeLife(0, -35);
            var host = hasHost ? game.Put(0, Bear) : null;
            var (aura, creature, x, big) = (game.PutOnTop(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")), game.PutOnTop(0, Named("New One", 1, 1)), game.PutOnTop(0, MockDecks.Card("Orb", "{X}{X}", "Artifact", "")),
                game.PutOnTop(0, Artifact("Big One", 4)));
            game.Use(0, ajani, "Look at the top");
            Finish(game, "Yes", "New One", "Orb", aura.Name);
            Assert.That((creature.Zone, x.Zone, big.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Library)));
            Assert.That((aura.Zone == ZoneType.Battlefield, aura.AttachedToId), Is.EqualTo((hasHost, host?.InstanceId)));
        }

        [Test]
        public void CalamityBearerDoublesAfterTheDamageIsDivided()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Calamity Bearer"));
            var giant = game.Put(0, Creature(5, 5, "Trample", "Giant"));
            var blocker = game.Put(1, Named("Blocker", 2, 2));
            game.Fight(giant, At(1), blocker);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(34), "2 for the blocker and 3 for the player, and each of them twice.");
            Assert.That(game.State.History.Where(e => e.Type == TriggerType.DealsCombatDamage && e.Card == giant && e.PlayerId == null && !e.IsAllDamage).Select(e => e.Amount).DefaultIfEmpty(4).First(), Is.EqualTo(4));
        }

        [Test]
        public void NullRodStopsOnlyWhatLiesOnTheTable()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Null Rod"));
            var ring = game.Put(0, MockDecks.Card("Ring", "{1}", "Artifact", "{T}: Add {C}{C}.\n{1}: You gain 1 life.\nWhenever you gain life, draw a card.\nYou have no maximum hand size."));
            var hoop = game.Put(0, MockDecks.Card("Hoop", "{1}", "Artifact", "Cycling {1}"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0);
            Assert.That((actions.OfType<TapForMana>().Any(a => a.CardId == ring.InstanceId), CanUse(game, ring), actions.OfType<ActivateAbility>().Any(a => a.CardId == hoop.InstanceId)), Is.EqualTo((false, false, true)));
            var hand = game.Player(0).Hand.Count;
            Effects(game).ChangeLife(0, 1);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void BaruAlwaysNeedsGreen()
        {
            var game = new TestGame().Main();
            var baru = game.Put(0, Real("Baru, Wurmspeaker"));
            var wurm = game.Put(0, Named("Wurm", 9, 9, "Wurm"));
            Assert.That((wurm.Power, CanUse(game, baru)), Is.EqualTo((11, false)));
            game.GiveMana(0, "G");
            game.Use(0, baru, "Create");
            Finish(game);
            Assert.That(game.Named(0, "Wurm").Count, Is.EqualTo(2));
        }

        [TestCase("yours", 1)]
        [TestCase("lost", 0)]
        [TestCase("theirs", 0)]
        public void GeistwaveAsksWhoControlledItLast(string how, int cards)
        {
            var game = new TestGame().Main();
            var bear = game.Put(how == "theirs" ? 1 : 0, Bear);
            game.Cast(0, Real("Geistwave"), "CU", On(bear));
            if (how == "lost") Take(game, 1, bear);
            var hand = game.Player(0).Hand.Count(c => c != bear);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count(c => c != bear) - hand, bear.Zone), Is.EqualTo((cards, ZoneType.Hand)));
        }

        [TestCase(5, false, 5)]
        [TestCase(6, false, 6)]
        [TestCase(6, true, 6)]
        public void YorvoComparesAfterTheFirstCounter(int power, bool dies, int counters)
        {
            var game = new TestGame().Main();
            var yorvo = game.Resolve(0, Real("Yorvo, Lord of Garenbrig"), "GGG");
            var other = game.Resolve(0, Named("Giant", power, power), "G");
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (dies) Effects(game).Destroy(new[] { other.InstanceId });
            Finish(game);
            Assert.That(Counters(yorvo), Is.EqualTo(counters));
        }

        [Test]
        public void WeepingAngelTurnsToStoneWhileItBlocks()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Named("Traveler", 3, 3));
            var angel = game.Put(1, Real("Weeping Angel"));
            game.Put(1, Enchantment("Angels you control get +1/+1.\nWhenever a creature you control deals combat damage, you gain 5 life."));
            Assert.That((angel.Power, angel.Effective.HasType("Alien")), Is.EqualTo((3, true)));
            game.Fight(attacker, At(1), angel);
            game.Cast(0, Creature(1, 1, "Flash"), "G");
            Finish(game);
            Assert.That((angel.IsCreature, angel.Effective.HasType("Artifact"), angel.Effective.HasType("Alien"), angel.Effective.HasType("Angel")), Is.EqualTo((false, true, false, false)));
            game.PassAround();
            Assert.That((game.Player(1).Life, attacker.Zone, angel.DamageMarked), Is.EqualTo((40, ZoneType.Battlefield, 0)), "The Traveler stays blocked.");
        }

        [Test]
        public void WeepingAngelSendsAwayWhatItWouldHurt()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Named("Traveler", 1, 5));
            var angel = game.Put(1, Real("Weeping Angel"));
            game.Put(1, Enchantment("Whenever a creature you control deals combat damage, you gain 5 life."));
            game.Fight(attacker, At(1), angel);
            game.PassAround();
            Finish(game);
            Assert.That((attacker.Zone, game.Player(1).Life, angel.DamageMarked), Is.EqualTo((ZoneType.Library, 40, 0)), "First strike, and no damage was dealt.");
        }

        [Test]
        public void MirageMockeryMakesTheArtifactFirst()
        {
            var game = new TestGame().Main();
            var (robot, seer) = (game.Put(0, MockDecks.Card("Robot", "{1}", "Artifact Creature — Construct", "", 1, 1)), game.Put(0, MockDecks.Card("Seer", "{1}", "Creature — Bird", "Whenever another creature enters, you gain 1 life.", 1, 1)));
            var spell = game.Put(0, Real("Mirage Mockery"), ZoneType.Hand);
            game.GiveMana(0, "CCUCCU");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(robot), On(seer) }, option: "Entwine"));
            game.PassAround();
            Answer(game);
            Assert.That((game.Named(0, "Robot").Count, game.Named(0, "Seer").Count, game.Player(0).Life), Is.EqualTo((2, 2, 40)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "The old Seer has seen both. The new one came after the Robot.");
        }

        // ---------------------------------------------------------------- Places 9,776 and following

        private static CardInstance CastX(TestGame game, CardDefinition card, string mana, int x, params GameTarget[] targets)
        {
            var spell = game.Put(0, card, ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: targets, x: x));
            return spell;
        }

        private static CardInstance ResolveX(TestGame game, CardDefinition card, string mana, int x, params GameTarget[] targets)
        {
            var spell = CastX(game, card, mana, x, targets);
            game.PassAround();
            return spell;
        }

        [Test]
        public void ASphinxThatEntersAttackingMillsNobody()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Ur-Sphinx"));
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            var libraries = string.Join(",", game.State.Players.Select(p => p.Library.Count));
            game.Resolve(0, Instant("Create a 1/1 blue Sphinx creature token that's tapped and attacking."), "G");
            Finish(game);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken && IsAttacking(game, c)), Is.EqualTo(1));
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Library.Count)), Is.EqualTo(libraries));
        }

        [TestCase(0, 1, 4)]
        [TestCase(0, 2, 8)]
        [TestCase(-4, 1, -4)]
        [TestCase(-2, 1, 0)]
        public void JunkJetDoublesPower(int change, int times, int power)
        {
            var game = new TestGame().Main();
            var (jet, bear) = (game.Put(0, Real("Junk Jet")), game.Put(0, Bear));
            Effects(game).Attach(jet.InstanceId, bear.InstanceId);
            if (change != 0) Shift(game, bear, change);
            for (var i = 0; i < times; i++)
            {
                game.Put(0, Artifact("Rock"));
                game.GiveMana(0, "CCC");
                game.Use(0, jet, "Double");
                Finish(game);
            }
            Assert.That(bear.Power, Is.EqualTo(power));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DepartedDeckhandIsGoneBeforeTheSpell(bool isCountered)
        {
            var game = new TestGame().Main(1);
            var deckhand = game.Put(0, Real("Departed Deckhand"));
            var spell = game.Cast(1, Instant("Target creature gets +1/+1 until end of turn.\nYou gain 5 life."), "G", On(deckhand));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            if (isCountered)
            {
                HandOver(game, 0);
                game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
                Assert.That(deckhand.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
            Finish(game);
            Assert.That((deckhand.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [TestCase("stays", 3)]
        [TestCase("leaves before", 3)]
        [TestCase("leaves after", 3)]
        public void ValdukCountsWhatWasAttached(string how, int elementals)
        {
            var game = new TestGame().Main();
            var valduk = game.Put(0, Real("Valduk, Keeper of the Flame"));
            foreach (var card in new[] { game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}")), game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")), game.Put(1, Aura("Enchant creature\nEnchanted creature gets +1/+1.")) }) Effects(game).Attach(card.InstanceId, valduk.InstanceId);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (how == "leaves before") Effects(game).Destroy(new[] { valduk.InstanceId });
            Finish(game);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(elementals));
            if (how == "leaves after") Kill(game, valduk);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(0));
        }

        [TestCase("cast", false)]
        [TestCase("put", true)]
        [TestCase("put after a spell", false)]
        [TestCase("put after a countered spell", false)]
        [TestCase("gone", true)]
        public void ArcaneLaboratoryLooksBack(string how, bool canCast)
        {
            var game = new TestGame().Main();
            if (how == "put after a spell") Finish(CastFree(game, 0));
            if (how == "put after a countered spell")
            {
                var countered = game.Cast(0, Sorcery("You gain 1 life."), "G");
                HandOver(game, 1);
                game.Resolve(1, Instant("Counter target spell."), "G", On(countered));
            }
            var laboratory = how == "cast" ? game.Resolve(0, Real("Arcane Laboratory"), "CCU") : game.Put(0, Real("Arcane Laboratory"));
            if (how == "gone")
            {
                Finish(CastFree(game, 0));
                Kill(game, laboratory);
            }
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "GG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId), Is.EqualTo(canCast));
        }

        [TestCase("discarded", 1)]
        [TestCase("milled", 1)]
        [TestCase("countered", 1)]
        [TestCase("dies", 1)]
        [TestCase("token dies", 0)]
        [TestCase("exiled", 0)]
        [TestCase("mine", 0)]
        public void CompostSeesBlackCardsFromEverywhere(string how, int cards)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Compost"));
            var black = MockDecks.Creature("Rat", "{B}", "Rat", 1, 1);
            var player = how == "mine" ? 0 : 1;
            var hand = game.Player(0).Hand.Count;
            if (how == "discarded") Effects(game).Discard(1, new[] { game.Put(1, black, ZoneType.Hand).InstanceId });
            else if (how == "milled") Effects(game).Mill(new[] { game.PutOnTop(1, black).InstanceId });
            else if (how == "token dies")
            {
                Effects(game).CreateTokens(1, black, 1, false);
                Effects(game).Destroy(new[] { game.State.Battlefield.Single(c => c.IsToken).InstanceId });
            }
            else if (how == "countered")
            {
                var flash = MockDecks.Card("Bat", "{B}", "Creature — Bat", "Flash", 1, 1);
                HandOver(game, 1);
                var spell = game.Cast(1, flash, "B");
                HandOver(game, 0);
                game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
            }
            else Effects(game).MoveCard(game.Put(player, black).InstanceId, how == "exiled" ? ZoneType.Exile : ZoneType.Graveyard);
            Finish(game, "Yes", "Draw");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [TestCase(30, 1, 40, 10)]
        [TestCase(30, 2, 50, 20)]
        [TestCase(45, 1, 45, 0)]
        public void ResoluteArchangelGainsTheDifference(int life, int times, int after, int gained)
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, life - 40);
            if (times == 2) game.Put(0, Enchantment("If you would gain life, you gain twice that much life instead."));
            game.Put(0, Enchantment("Whenever you gain life, each opponent loses that much life."));
            game.Resolve(0, Real("Resolute Archangel"), "CCCCCWW");
            Finish(game);
            Assert.That((game.Player(0).Life, 40 - game.Player(1).Life), Is.EqualTo((after, gained)));
        }

        [Test]
        public void ObliterateOnlyMakesTheRestOfACounterspellHappen()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2, "{0}: Regenerate this creature."));
            HandOver(game, 1);
            game.Use(1, bear, "Regenerate");
            Finish(game);
            var walker = game.Put(1, Planeswalker(3));
            HandOver(game, 0);
            var spell = game.Cast(0, Real("Obliterate"), "CCCCCCRR");
            HandOver(game, 1);
            game.Resolve(1, Instant("Counter target spell. You gain 3 life."), "G", On(spell));
            Finish(game);
            Assert.That((bear.Zone, walker.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 43)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HostileDesertIsStillNewAsACreature(bool isNew)
        {
            var game = new TestGame().Main();
            var desert = game.Put(0, Real("Hostile Desert"), isNew ? ZoneType.Hand : ZoneType.Battlefield);
            if (isNew) game.Submit(new PlayLand(0, desert.InstanceId));
            game.Put(0, Forest, ZoneType.Graveyard);
            bool CanTap() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == desert.InstanceId);
            Assert.That(CanTap(), Is.True);
            game.GiveMana(0, "CC");
            game.Use(0, desert, "Elemental");
            Finish(game);
            Assert.That((desert.Power, desert.Toughness, CanTap()), Is.EqualTo((3, 4, !isNew)));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            while (game.State.Step != TurnStep.DeclareAttackers) game.Pass();
            Assert.That(AttackError(game, desert, At(1)) == null, Is.EqualTo(!isNew));
        }

        [Test]
        public void StormbreathDragonCountsHandsAsItsAbilityResolves()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Stormbreath Dragon"));
            EmptyHand(game, 2);
            game.GiveMana(0, "CCCCCRR");
            game.Use(0, dragon, "Monstrosity");
            game.PassAround();
            game.Notice();
            Assert.That((Counters(dragon), game.State.Stack.Count), Is.EqualTo((3, 1)));
            Effects(game).Discard(1, game.Player(1).Hand.Take(3).Select(c => c.InstanceId).ToList());
            var (one, three) = (game.Player(1).Hand.Count, game.Player(3).Hand.Count);
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => 40 - p.Life)), Is.EqualTo($"0,{one},0,{three}"));
        }

        [Test]
        public void CleverConjurerUnderAnotherNameUntapsItself()
        {
            var game = new TestGame().Main();
            var (conjurer, other) = (game.Put(0, Real("Clever Conjurer")), game.Put(0, Real("Clever Conjurer")));
            Assert.That((ActionRules.GetError(game.State, new ActivateAbility(0, conjurer.InstanceId, 0, new[] { On(conjurer) })) == null, ActionRules.GetError(game.State, new ActivateAbility(0, conjurer.InstanceId, 0, new[] { On(other) })) == null), Is.EqualTo((false, false)));
            var impostor = game.Cast(0, Real("Sakashima the Impostor"), "CCUU");
            Finish(game, "Clever Conjurer");
            Assert.That(impostor.Name, Is.EqualTo("Sakashima the Impostor"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Submit(new ActivateAbility(0, impostor.InstanceId, 0, new[] { On(impostor) }));
            Assert.That(impostor.IsTapped, Is.True);
            Finish(game);
            Assert.That(impostor.IsTapped, Is.False);
        }

        [Test]
        public void SaheelisCopyHasNoX()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Saheeli, Radiant Creator"));
            var hydra = ResolveX(game, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1), "GG", 1);
            Assert.That(Counters(hydra), Is.EqualTo(1));
            Effects(game).AddPlayerCounters(0, "energy", 3);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Yes", "Pay", "Hydra");
            var copy = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((copy.Name, copy.Power, copy.Toughness, Counters(copy), copy.Effective.HasType("Artifact"), copy.HasKeyword(Keyword.Haste)), Is.EqualTo(("Hydra", 5, 5, 0, true, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.State.Battlefield.Any(c => c.IsToken), Is.False);
        }

        [TestCase("B", true)]
        [TestCase("", false)]
        public void MarchOfWretchedSorrowAlwaysCostsBlack(string mana, bool canCast)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var black = new[] { game.Put(0, MockDecks.Creature("Rat", "{B}", "Rat", 1, 1), ZoneType.Hand), game.Put(0, MockDecks.Creature("Rat", "{B}", "Rat", 1, 1), ZoneType.Hand) };
            var march = game.Put(0, Real("March of Wretched Sorrow"), ZoneType.Hand);
            game.GiveMana(0, mana);
            if (!canCast)
            {
                game.AssertRejected(new CastSpell(0, march.InstanceId, targets: new[] { On(bear) }, x: 1), "");
                return;
            }
            game.Submit(new CastSpell(0, march.InstanceId, targets: new[] { On(bear) }, x: 1));
            Answer(game, "2", "Rat");
            Finish(game);
            Assert.That((game.Player(0).Life, bear.DamageMarked, black.Count(c => c.Zone == ZoneType.Exile)), Is.EqualTo((41, 1, 2)), "More cards than it takes.");
        }

        [TestCase("three before", 2)]
        [TestCase("two", 2)]
        [TestCase("one", 1)]
        [TestCase("became one", 1)]
        public void MalcatorCountsArtifactsOfTheWholeTurn(string how, int golems)
        {
            var game = new TestGame().Main();
            // The Golem that Malcator makes is one of them.
            for (var i = 0; i < (how == "three before" ? 3 : how == "two" ? 2 : 1); i++) game.Resolve(0, Artifact("Rock"), "C");
            if (how == "became one")
            {
                var bear = game.Resolve(0, Bear, "CG");
                game.Resolve(0, Instant("Target creature becomes an artifact in addition to its other types until end of turn."), "G", On(bear));
                Assert.That(bear.Effective.HasType("Artifact"), Is.True);
            }
            game.Resolve(0, Real("Malcator, Purity Overseer"), "CWU");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Phyrexian Golem").Count, Is.EqualTo(golems));
        }

        [Test]
        public void AvenWindGuideIsEmbalmedAtOnce()
        {
            var game = new TestGame().Main();
            var guide = game.Put(0, Real("Aven Wind Guide"));
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(guide));
            Assert.That((guide.Zone, game.State.PriorityPlayerId == 0), Is.EqualTo((ZoneType.Graveyard, true)));
            game.GiveMana(0, "CCCCWU");
            game.Use(0, guide, "Embalm");
            Assert.That((guide.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Exile, 1)), "Exiled to pay for it.");
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            var bird = game.State.GetCard(Effects(game).CreateTokens(0, Named("Pet", 1, 1), 1, false).Single());
            Assert.That((token.Effective.HasType("Zombie"), token.Effective.HasType("Bird"), token.ManaValue, string.Join("", token.Effective.Colors)), Is.EqualTo((true, true, 0, "W")));
            Assert.That((bird.HasKeyword(Keyword.Flying), bird.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true)));
        }

        [TestCase(4, 5)]
        [TestCase(0, 2)]
        public void RoothaCountsXOfSpells(int x, int power)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rootha, Mastering the Moment"));
            game.Resolve(0, Sorcery("You gain 1 life.", "{1}{R}"), "CR");
            if (x > 0) ResolveX(game, Sorcery("You gain X life.", "{X}{R}"), "CCCCR", x);
            game.Resolve(0, Creature(9, 9, ""), "GGGGGGGGG");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((token.Power, token.Toughness), Is.EqualTo((power, power)));
        }

        [Test]
        public void RoothaNeedsTheSpellBeforeCombat()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rootha, Mastering the Moment"));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
        }

        [TestCase("{3}{G}", "CG", true)]
        [TestCase("{3}{G}", "CC", false)]
        [TestCase("{2}", "C", true)]
        [TestCase("{2}", "", false)]
        [TestCase("{1}{G}", "G", true)]
        [TestCase("{1}{G}", "C", false)]
        [TestCase("{G}{G}", "G", false)]
        [TestCase("{0}", "", true)]
        [TestCase("{1}", "", false)]
        public void PowerArtifactOnlyTakesAwayGenericMana(string cost, string mana, bool canUse)
        {
            var game = new TestGame().Main();
            var rock = game.Put(0, MockDecks.Card("Rock", "{1}", "Artifact", cost + ": You gain 1 life."));
            Effects(game).Attach(game.Put(0, Real("Power Artifact")).InstanceId, rock.InstanceId);
            game.GiveMana(0, mana);
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, rock.InstanceId, 0)) == null, Is.EqualTo(canUse));
        }

        [Test]
        public void HyraxTowerScoutMayTargetItself()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var scout = game.Cast(0, Real("Hyrax Tower Scout"), "CCG");
            game.PassAround();
            game.Notice();
            Assert.That((game.Options.Count, game.Options.Any(o => o.Contains("Hyrax")), game.Options.Any(o => o.Contains("Bear"))), Is.EqualTo((2, true, true)), "Neither of them is tapped.");
            Assert.That((bear.IsTapped, scout.IsTapped), Is.EqualTo((false, false)));
        }

        [Test]
        public void TatyovaCountsAllLandsThatEnterTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tatyova, Steward of Tides"));
            for (var i = 0; i < 5; i++) game.Put(0, Forest);
            var lands = new[] { game.Put(0, Forest, ZoneType.Graveyard), game.Put(0, Forest, ZoneType.Graveyard) };
            game.Resolve(0, Sorcery("Return all land cards from your graveyard to the battlefield."), "G");
            game.Notice();
            Answer(game);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "Both see seven lands.");
            Finish(game);
            var land = game.Player(0).Battlefield.First(c => c.IsCreature && c.Effective.HasType("Land"));
            Assert.That((land.Power, land.HasKeyword(Keyword.Haste), land.HasKeyword(Keyword.Flying), lands.All(l => l.Zone == ZoneType.Battlefield)), Is.EqualTo((3, true, true, true)));
        }

        [Test]
        public void TatyovaMayWakeTheNewLand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tatyova, Steward of Tides"));
            for (var i = 0; i < 6; i++) game.Put(0, Forest);
            var land = game.Put(0, MockDecks.Card("New Land", "", "Land", "{T}: Add {G}."), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game, "New Land");
            Assert.That((land.IsCreature, land.Power), Is.EqualTo((true, 3)));
        }

        [TestCase("Ravos, Soultender")]
        [TestCase("Trostani Discordant")]
        public void DamageIsStillThereWhenTheBonusIsGone(string name)
        {
            var game = new TestGame().Main();
            var (leader, bear) = (game.Put(0, Real(name)), game.Put(0, Bear));
            Effects(game).DealDamage(leader.InstanceId, On(bear), 2);
            game.Notice();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, leader);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SavageSummoningsAddUpForOneCreature()
        {
            var game = new TestGame().Main(1);
            foreach (var spell in new[] { Real("Savage Summoning"), Real("Savage Summoning"), Instant("You gain 1 life.") })
            {
                HandOver(game, 0);
                game.Resolve(0, spell, "G");
            }
            HandOver(game, 0);
            var bear = game.Cast(0, Bear, "CG");
            HandOver(game, 1);
            game.Resolve(1, Instant("Counter target spell. You gain 3 life."), "G", On(bear));
            Finish(game);
            Assert.That((bear.Zone, Counters(bear), game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 2, 43)));
            HandOver(game, 0);
            var second = game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "CG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == second.InstanceId), Is.False);
        }

        [TestCase("attacks", 1)]
        [TestCase("flies", 0)]
        [TestCase("loses flying", 0)]
        [TestCase("enters attacking", 0)]
        [TestCase("a planeswalker", 1)]
        [TestCase("another player", 0)]
        public void CircleOfFlameBurnsDeclaredAttackers(string how, int damage)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Circle of Flame"));
            var walker = game.Put(0, Planeswalker(5));
            var creature = game.Put(1, Creature(2, 5, how == "flies" || how == "loses flying" || how == "enters attacking" ? "Flying" : ""));
            game.Attack((creature, how == "a planeswalker" ? On(walker) : At(how == "another player" ? 2 : 0)));
            if (how == "loses flying") game.Resolve(1, Instant("Target creature loses flying until end of turn."), "G", On(creature));
            if (how == "enters attacking")
            {
                game.Resolve(1, Instant("Create a 1/5 green Wall creature token that's tapped and attacking."), "G");
                Answer(game, "P0");
                creature = game.State.Battlefield.Single(c => c.IsToken);
                Assert.That(IsAttacking(game, creature), Is.True);
            }
            Finish(game);
            Assert.That(creature.DamageMarked, Is.EqualTo(damage));
        }

        [TestCase(5, "BB", true)]
        [TestCase(7, "BB", true)]
        [TestCase(7, "B", false)]
        [TestCase(4, "BBC", false)]
        [TestCase(4, "BBCC", true)]
        public void TheCauldronAlwaysCostsTwoBlack(int creatures, string mana, bool canCast)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < creatures; i++) game.Put(0, Bear, ZoneType.Graveyard);
            var cauldron = game.Put(0, Real("The Cauldron of Eternity"), ZoneType.Hand);
            game.GiveMana(0, mana);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == cauldron.InstanceId), Is.EqualTo(canCast));
        }

        [Test]
        public void FatefulHandoffCountsXAsZero()
        {
            var game = new TestGame().Main();
            var robot = ResolveX(game, MockDecks.Card("Robot", "{X}{2}", "Artifact Creature — Construct", "This creature enters with X +1/+1 counters on it.", 1, 1), "CCCCC", 3);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Fateful Handoff"), "CCCB", On(robot));
            Finish(game, "P2");
            Assert.That((game.Player(0).Hand.Count - hand, robot.ControllerId, Counters(robot)), Is.EqualTo((2, 2, 3)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GlissaFindsAnArtifactThatGoesAtTheSameTime(bool isSameCard)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Glissa, the Traitor"));
            var mine = game.Put(0, isSameCard ? MockDecks.Card("Robot", "{1}", "Artifact Creature — Construct", "", 1, 1) : Artifact("Rock"));
            if (isSameCard) Take(game, 1, mine);
            var gone = isSameCard ? new[] { mine.InstanceId } : new[] { mine.InstanceId, game.Put(1, Bear).InstanceId };
            Effects(game).Destroy(gone);
            Finish(game, "Yes", "Return", mine.Name);
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CartoucheOfKnowledgeNeedsOneController(bool isAuraTaken)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var aura = game.Resolve(0, Real("Cartouche of Knowledge"), "CU", On(bear));
            Finish(game);
            Assert.That((aura.Zone, bear.Power), Is.EqualTo((ZoneType.Battlefield, 3)));
            Take(game, 1, isAuraTaken ? aura : bear);
            Finish(game);
            Assert.That((aura.Zone, bear.Power), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [TestCase("wins", true)]
        [TestCase("dies", false)]
        [TestCase("no fight", false)]
        [TestCase("another fight", true)]
        public void BoxingRingPaysTheWinners(string how, bool canUse)
        {
            var game = new TestGame().Main();
            var ring = game.Put(0, Real("Boxing Ring"));
            game.Put(1, Named("Champion", 2, 2));
            var bear = game.Resolve(0, Named("Fighter", 3, how == "dies" ? 1 : 5), "G");
            Finish(game, how == "no fight" || how == "another fight" ? "None" : "Champion", "No", "Done");
            if (how == "another fight") game.Resolve(0, Sorcery("Target creature you control fights target creature you don't control."), "G", On(bear), On(game.Named(1, "Champion").Single()));
            Assert.That((CanUse(game, ring), bear.Zone), Is.EqualTo((canUse, how == "dies" ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [TestCase("changed", 1)]
        [TestCase("copied", 1)]
        [TestCase("second", 0)]
        public void WhiskervaleForerunnerIsValiantOnce(string how, int triggers)
        {
            var game = new TestGame().Main();
            var (forerunner, bear) = (game.Put(0, Real("Whiskervale Forerunner")), game.Put(0, Bear));
            var growth = Instant("Target creature gets +1/+1 until end of turn.");
            if (how == "second")
            {
                game.Cast(0, growth, "G", On(forerunner));
                Finish(game);
            }
            var spell = game.Cast(0, growth, "G", On(how == "second" ? forerunner : bear));
            if (how == "changed") game.Cast(0, Instant("Change the target of target spell with a single target."), "G", On(spell));
            if (how == "copied") game.Cast(0, Instant("Copy target instant or sorcery spell. You may choose new targets for the copy."), "G", On(spell));
            game.Notice();
            if (how != "second") game.PassAround();
            Answer(game, "Yes", "Whiskervale", "Change");
            game.Notice();
            Assert.That(game.State.Stack.Count(i => i.Kind != StackItemKind.Spell), Is.EqualTo(triggers));
        }

        [TestCase("indestructible", 37)]
        [TestCase("illegal", 40)]
        [TestCase("dies", 37)]
        [TestCase("no artifact", 40)]
        [TestCase("the warden", 37)]
        public void UnlicensedDisintegrationLooksForArtifactsAfterwards(string how, int life)
        {
            var game = new TestGame().Main();
            if (how != "no artifact") game.Put(0, MockDecks.Card("Robot", "{1}", "Artifact Creature — Construct", "", 1, 1));
            CardInstance target;
            if (how == "the warden")
            {
                HandOver(game, 1);
                target = game.Resolve(1, MockDecks.Card("Warden", "{G}", "Creature — Ox", "Flash\nWhen this creature enters, exile target creature an opponent controls until this creature leaves the battlefield.", 2, 3), "G");
                Finish(game, "Robot");
                Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(0));
                HandOver(game, 0);
            }
            else target = game.Put(1, how == "indestructible" ? Creature(2, 2, "Indestructible") : Bear);
            game.Cast(0, Real("Unlicensed Disintegration"), "CBR", On(target));
            if (how == "illegal") Effects(game).MoveCard(target.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [TestCase("Beast", 1)]
        [TestCase("Kraken", 2)]
        public void KrothussCopiesAttackWhomYouLike(string type, int copies)
        {
            var game = new TestGame().Main();
            var runo = game.Put(0, Two("Runo Stromkirk"));
            var other = game.Put(0, Named("Monster", 3, 3, type));
            GoTo(game, TurnStep.PrecombatMain, 3);
            var top = game.PutOnTop(0, MockDecks.Creature("Giant", "{6}", "Giant", 6, 6));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Reveal", "Yes");
            Assert.That((runo.Name, top.Zone), Is.EqualTo(("Krothuss, Lord of the Deep", ZoneType.Library)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((runo, At(1)), (other, At(1)));
            Finish(game, "Monster", "P3");
            var tokens = game.State.Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.All(t => t.IsTapped && t.Name == "Monster")), Is.EqualTo((copies, true)));
            Assert.That(game.State.Combat.Attackers.Count(a => a.Target.PlayerId == 3), Is.EqualTo(copies));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WildGuessNeedsAnotherCard(bool hasCard)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var guess = game.Put(0, Real("Wild Guess"), ZoneType.Hand);
            if (hasCard) game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "RR");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == guess.InstanceId), Is.EqualTo(hasCard));
        }

        [Test]
        public void KeeningStoneCountsBeforeItMills()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, Real("Keening Stone"));
            for (var i = 0; i < 4; i++) game.Put(1, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "CCCCC");
            game.Use(0, stone, "mills", At(1));
            game.Put(1, Bear, ZoneType.Graveyard);
            Finish(game);
            Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo(10));
        }

        [Test]
        public void DenryKlinSharesEveryKindOfCounter()
        {
            var game = new TestGame().Main();
            var denry = game.Resolve(0, Real("Denry Klin, Editor in Chief"), "CCWU");
            Finish(game, "vigilance", "Vigilance");
            Effects(game).AddCounters(denry.InstanceId, CounterType.PlusOnePlusOne, 2);
            var bear = game.Resolve(0, Bear, "CG");
            Finish(game);
            Effects(game).CreateTokens(0, Named("Pet", 1, 1), 1, false);
            Finish(game);
            var pet = game.Named(0, "Pet").Single();
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Vigilance), Counters(pet), Counters(denry)), Is.EqualTo((2, true, 0, 2)));
        }

        [TestCase(true, 2)]
        [TestCase(false, 0)]
        public void JadelightSpelunkerExploresXTimes(bool isCast, int times)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.PutOnTop(0, Bear);
            var spelunker = isCast ? CastX(game, Real("Jadelight Spelunker"), "CCG", 2) : game.Put(0, Real("Jadelight Spelunker"), ZoneType.Graveyard);
            if (!isCast) game.Cast(0, Instant("Return target creature card from your graveyard to the battlefield."), "G", On(spelunker));
            game.PassAround();
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "It triggers in both cases.");
            Finish(game, "graveyard", "Graveyard");
            Assert.That((Counters(spelunker), game.Player(0).Graveyard.Count(c => c.Name == Bear.Name)), Is.EqualTo((times, times)));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void BalduvianRageDrawsOnlyWithItsTarget(bool isThere, int cards)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            CastX(game, Real("Balduvian Rage"), "CCR", 2, On(bear));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (!isThere) Effects(game).MoveCard(bear.InstanceId, ZoneType.Exile);
            Finish(game);
            EmptyHand(game, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MandibularKiteLivesOnlyWithItsGerm(bool isDoubled)
        {
            var game = new TestGame().Main();
            var watcher = game.Put(0, Enchantment("Whenever a creature with power 0 enters, you gain 1 life."));
            if (isDoubled) game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            var kite = game.Resolve(0, Real("Mandibular Kite"), "W");
            Finish(game);
            var germ = game.Named(0, "Phyrexian Germ").Single();
            Assert.That((game.Player(0).Life, kite.AttachedToId, germ.Power, germ.HasKeyword(Keyword.Flying)), Is.EqualTo((isDoubled ? 42 : 41, (int?)germ.InstanceId, 1, true)), "It entered as a 0/0 creature.");
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "CCCW");
            game.Use(0, kite, "Equip", On(bear));
            Finish(game);
            Assert.That((game.Named(0, "Phyrexian Germ").Count, kite.AttachedToId, watcher.Zone), Is.EqualTo((0, (int?)bear.InstanceId, ZoneType.Battlefield)));
        }

        [Test]
        public void AKiteWithoutItsGermStays()
        {
            var game = new TestGame().Main();
            var kite = game.Resolve(0, Real("Mandibular Kite"), "W");
            Finish(game);
            Kill(game, game.Named(0, "Phyrexian Germ").Single());
            Assert.That((kite.Zone, kite.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (int?)null)));
        }

        [TestCase("Slash of Light")]
        [TestCase("Mob Justice")]
        public void CreaturesAreCountedAsTheSpellResolves(string name)
        {
            var game = new TestGame().Main();
            var isSlash = name == "Slash of Light";
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
            game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}"));
            var target = game.Put(1, Named("Host", 0, 9));
            game.Cast(0, Real(name), isSlash ? "CW" : "CR", isSlash ? On(target) : At(1));
            Effects(game).Destroy(new[] { bears[0].InstanceId });
            Finish(game);
            Assert.That((target.DamageMarked, 40 - game.Player(1).Life), Is.EqualTo(isSlash ? (3, 0) : (0, 2)));
        }

        [TestCase("battlefield", ZoneType.Battlefield)]
        [TestCase("hand", ZoneType.Hand)]
        public void IllunaShowsWhatItFinds(string where, ZoneType zone)
        {
            var game = new TestGame().Main();
            var found = game.PutOnTop(0, Artifact("Rock"));
            var (spell, land) = (game.PutOnTop(0, Instant("You gain 1 life.")), game.PutOnTop(0, Forest));
            var bear = game.Put(0, Bear);
            var illuna = game.Put(0, Real("Illuna, Apex of Wishes"), ZoneType.Hand);
            game.GiveMana(0, "CCCRUU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == illuna.InstanceId && a.FaceIndex != 0));
            Answer(game, "Bear");
            game.PassAround();
            Answer(game);
            game.Notice();
            game.PassAround();
            Assert.That((found.Zone, spell.Zone, land.Zone, game.Options.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, 2)), "The choice comes after the card is known.");
            game.Say(game.Options.First(o => o.ToLowerInvariant().Contains(where)));
            Finish(game);
            Assert.That((found.Zone, spell.Zone, land.Zone, illuna.Zone, bear.Power), Is.EqualTo((zone, ZoneType.Exile, ZoneType.Exile, ZoneType.Merged, 6)));
        }

        [Test]
        public void TrostaniGivesCreaturesBackToTheirOwners()
        {
            var game = new TestGame().Main();
            var token = game.State.GetCard(Effects(game).CreateTokens(0, Named("Pet", 1, 1), 1, false).Single());
            var each = game.Put(0, Creature(1, 1, "At the beginning of each end step, you gain 1 life."));
            var your = game.Put(0, Creature(1, 1, "At the beginning of your end step, you gain 100 life."));
            var theirs = game.Put(1, Bear);
            foreach (var card in new[] { token, each, your }) Take(game, 1, card);
            Take(game, 0, theirs);
            game.Put(0, Real("Trostani Discordant"));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((token.ControllerId, each.ControllerId, your.ControllerId, theirs.ControllerId), Is.EqualTo((0, 0, 0, 1)));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 41)), "It triggered while P1 had it.");
        }

        [Test]
        public void CandlekeepInspirationIsLockedIn()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var spells = new[] { game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard), game.Put(0, Sorcery("You gain 1 life."), ZoneType.Exile), game.Put(0, Two("Bonecrusher Giant"), ZoneType.Exile) };
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Candlekeep Inspiration"), "CCCCU");
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((3, 3)), "The spell itself was still on the stack.");
            Effects(game).MoveCard(spells[0].InstanceId, ZoneType.Hand);
            var late = game.Put(0, Bear);
            Assert.That((bear.Power, late.Power), Is.EqualTo((3, 2)));
        }

        [TestCase("main", true)]
        [TestCase("beginning of combat", true)]
        [TestCase("attack", false)]
        [TestCase("second main", false)]
        [TestCase("second combat", false)]
        [TestCase("other turn", false)]
        public void LoyalRetainersHelpOnlyBeforeTheFirstAttack(string when, bool canUse)
        {
            var game = new TestGame().Main(when == "other turn" ? 1 : 0);
            var retainers = game.Put(0, Real("Loyal Retainers"));
            game.Put(0, MockDecks.Card("Hero", "{4}", "Legendary Creature — Human", "", 4, 4), ZoneType.Graveyard);
            if (when == "beginning of combat") game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            if (when == "attack") game.Attack((game.Put(0, Bear), At(1)));
            if (when == "second main" || when == "second combat") game.AdvanceTo(TurnStep.PostcombatMain, 0);
            if (when == "second combat")
            {
                game.Resolve(0, Sorcery("After this main phase, there is an additional combat phase followed by an additional main phase."), "G");
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            }
            HandOver(game, 0);
            Assert.That(CanUse(game, retainers), Is.EqualTo(canUse), game.State.Step.ToString());
        }

        [Test]
        public void ContractualSafeguardMayCopyItsOwnShield()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)));
            Effects(game).AddCounters(two.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Real("Contractual Safeguard"), "CCW");
            Finish(game, "One", "hield");
            Assert.That((one.GetCounters("shield"), two.GetCounters("shield"), Counters(one), Counters(two)), Is.EqualTo((1, 1, 0, 1)));
        }

        [Test]
        public void BleedingEffectGivesTheExactKindOfHexproof()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bleeding Effect"));
            var bear = game.Put(0, Bear);
            var ghost = game.Put(0, Creature(1, 1, "Hexproof from white\nTrample"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game);
            Assert.That((bear.HasKeyword("Hexproof"), bear.HasKeyword("Hexproof from white"), bear.HasKeyword(Keyword.Trample), bear.HasKeyword(Keyword.Flying)), Is.EqualTo((false, true, true, false)));
            Effects(game).MoveCard(ghost.InstanceId, ZoneType.Exile);
            Assert.That((bear.HasKeyword(Keyword.Trample), game.Put(0, Bear).HasKeyword(Keyword.Trample)), Is.EqualTo((true, false)));
        }

        [TestCase("{X}{G}", "", 0, true)]
        [TestCase("{2}{G}", "", 0, true)]
        [TestCase("{2}{G}", "Affinity for artifacts", 0, true)]
        [TestCase("{3}{G}", "This spell costs {3} less to cast.", 0, false)]
        [TestCase("{3}{G}", "Morph {G}", 3, false)]
        [TestCase("{2}{G}", "", 3, true)]
        public void AlurenLooksAtThePrintedCost(string cost, string text, int mana, bool canCast)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Aluren"));
            for (var i = 0; i < 9; i++) game.Put(0, Artifact("Rock"));
            var card = game.Put(0, MockDecks.Card("Beast", cost, "Creature — Beast", text, 0, 5), ZoneType.Hand);
            game.GiveMana(0, new string('G', mana));
            HandOver(game, 0);
            var casts = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == card.InstanceId).ToList();
            Assert.That(casts.Count, Is.EqualTo(canCast ? 1 : 0), "It is not our turn, so only Aluren makes it possible.");
            if (!canCast) return;
            game.Submit(casts[0]);
            Finish(game);
            Assert.That((card.Zone, game.Player(0).ManaPool.Total, card.SpellX), Is.EqualTo((ZoneType.Battlefield, mana, 0)));
        }

        [TestCase(0, true)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        [TestCase(3, false)]
        public void FblthpWinsWithAnEmptyLibrary(int cards, bool wins)
        {
            var game = new TestGame().Main();
            var fblthp = game.Put(0, Real("Fblthp, Impossibly Lost"));
            Effects(game).MoveCards(game.Player(0).Library.Skip(cards).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Fight(game.Put(0, Bear), At(1));
            game.PassAround();
            Finish(game);
            Assert.That((game.State.IsGameOver, game.State.WinnerId, fblthp.Zone), Is.EqualTo((wins, wins ? (int?)0 : null, wins ? fblthp.Zone : ZoneType.Library)));
        }

        [Test]
        public void FblthpDoesNotHelpWhenTheTurnDraws()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Fblthp, Impossibly Lost"));
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Draws(game, 0);
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)1)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InspirationFromBeyondDoesNotFindItself(bool isFlashback)
        {
            var game = new TestGame().Main();
            var top = new[] { game.PutOnTop(0, Bear), game.PutOnTop(0, Forest), game.PutOnTop(0, Bear) };
            var spell = game.Put(0, Real("Inspiration from Beyond"), isFlashback ? ZoneType.Graveyard : ZoneType.Hand);
            game.GiveMana(0, isFlashback ? "CCCCCUU" : "CCU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == spell.InstanceId));
            Finish(game);
            Assert.That((top.All(c => c.Zone == ZoneType.Graveyard), spell.Zone), Is.EqualTo((true, isFlashback ? ZoneType.Exile : ZoneType.Graveyard)));
        }

        [Test]
        public void InspirationFromBeyondFindsOlderCards()
        {
            var game = new TestGame().Main();
            var old = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard);
            game.Resolve(0, Real("Inspiration from Beyond"), "CCU");
            Finish(game);
            Assert.That((old.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Hand, 4)));
        }

        [Test]
        public void BrenardsTokensCanBeCopied()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Brenard, Ginger Sculptor"));
            Kill(game, game.Put(0, MockDecks.Creature("Ox", "{3}{G}", "Ox", 4, 4)));
            Finish(game, "Yes", "Exile");
            var token = game.Named(0, "Ox").Single();
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(token));
            var copy = game.Named(0, "Ox").Single(c => c != token);
            foreach (var ox in new[] { token, copy })
            {
                Assert.That((ox.Power, ox.Toughness, ox.HasKeyword(Keyword.Trample)), Is.EqualTo((3, 3, true)));
                Assert.That(string.Join(" ", new[] { "Food", "Golem", "Ox", "Artifact", "Creature" }.Where(ox.Effective.HasType)), Is.EqualTo("Food Golem Ox Artifact Creature"));
                game.GiveMana(0, "CC");
                Effects(game).SetTapped(ox.InstanceId, false);
                ox.SummoningSickness = false;
                game.Use(0, ox, "gain 3 life");
                Finish(game);
            }
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
        }

        [Test]
        public void JourneyOfDiscoveryIsWastedInAnotherTurn()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Enchantment("You may cast spells as though they had flash."));
            var journey = game.Put(0, Real("Journey of Discovery"), ZoneType.Hand);
            HandOver(game, 0);
            game.GiveMana(0, "CCGCCG");
            game.Submit(new CastSpell(0, journey.InstanceId, option: "Entwine"));
            Finish(game);
            bool CanPlayLand() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any();
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            Assert.That(CanPlayLand(), Is.False);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().First());
            Assert.That(CanPlayLand(), Is.False);
        }

        [Test]
        public void CleopatraDrawsForEveryKindOfCounterAndLosesTwoLife()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Cleopatra, Exiled Pharaoh"));
            var hero = game.Put(1, MockDecks.Card("Hero", "{4}", "Legendary Creature — Human", "", 4, 4));
            Effects(game).AddCounters(hero.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(hero.InstanceId, "charge", 3);
            var hand = game.Player(0).Hand.Count;
            Kill(game, hero);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((5, 38)));
            Kill(game, game.Put(1, MockDecks.Card("Nobody", "{4}", "Legendary Creature — Human", "", 4, 4)));
            Assert.That(game.Player(0).Life, Is.EqualTo(38), "It had no counters.");
        }

        [TestCase("Forest", false)]
        [TestCase("Castle", true)]
        [TestCase("Temple", true)]
        public void ZhaoSlowsDownNonbasicLands(string name, bool isTapped)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Zhao, the Moon Slayer"));
            game.Put(0, Forest);
            var land = game.Put(0, name == "Forest" ? Forest : MockDecks.Card(name, "", "Land", name == "Temple" ? "This land enters tapped unless you control a basic land.\n{T}: Add {G}." : "{T}: Add {G}."), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.IsTapped, Is.EqualTo(isTapped));
        }

        [TestCase(false, 41)]
        [TestCase(true, 40)]
        public void ZhaoTakesAbilitiesBeforeTheyTrigger(bool hasCounter, int life)
        {
            var game = new TestGame().Main();
            var zhao = game.Put(1, Real("Zhao, the Moon Slayer"));
            if (hasCounter) Effects(game).AddCounters(zhao.InstanceId, "conqueror", 1);
            var land = game.Put(0, MockDecks.Card("Old Grove", "", "Legendary Land — Forest", "When this land enters, you gain 1 life."), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, land.Effective.HasType("Mountain"), land.Effective.HasType("Forest"), land.Name, land.Effective.HasType("Legendary"), land.Effective.HasType("Basic")), Is.EqualTo((life, hasCounter, !hasCounter, "Old Grove", true, false)));
            Assert.That(string.Join("", land.Effective.ManaOptions.SelectMany(o => o.Produces)), Is.EqualTo(hasCounter ? "R" : "G"));
        }

        [TestCase("stays", 2)]
        [TestCase("is gone", 2)]
        [TestCase("grows", 3)]
        public void FellBeastRemembersItsCounters(string how, int drained)
        {
            var game = new TestGame().Main();
            game.Put(0, Named("One", 1, 1));
            game.Put(0, Named("Two", 1, 1));
            var beast = game.Cast(0, Real("Fell Beast of Mordor"), "CCBB");
            game.PassAround();
            while (game.State.PendingChoice != null && Counters(beast) == 0 && beast.Zone == ZoneType.Stack) game.Choose(0);
            Answer(game, "P1");
            Assert.That((beast.Zone, Counters(beast)), Is.EqualTo((ZoneType.Battlefield, 2)));
            if (how == "is gone") Effects(game).MoveCard(beast.InstanceId, ZoneType.Exile);
            if (how == "grows") Effects(game).AddCounters(beast.InstanceId, CounterType.PlusOnePlusOne, 1);
            Finish(game);
            Assert.That((game.Player(0).Life, game.State.Players.Skip(1).Min(p => p.Life)), Is.EqualTo((40 + drained, 40 - drained)));
        }

        [Test]
        public void FellBeastCannotDevourWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var (beast, bear) = (game.Put(0, Real("Fell Beast of Mordor"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That((Counters(beast), bear.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DragonsApproachNeedsFourMore(bool isCopy)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++) game.Put(0, Real("Dragon's Approach"), ZoneType.Graveyard);
            var dragons = new[] { game.PutOnTop(0, MockDecks.Creature("Drake", "{6}", "Dragon", 6, 6)), game.PutOnTop(0, MockDecks.Creature("Drake", "{6}", "Dragon", 6, 6)) };
            var spell = game.Cast(0, Real("Dragon's Approach"), "CCR");
            if (isCopy)
            {
                game.Cast(0, Instant("Copy target instant or sorcery spell."), "G", On(spell));
                game.PassAround();
            }
            Finish(game, "Exile", "Drake");
            Assert.That((40 - game.Player(1).Life, dragons.Count(d => d.Zone == ZoneType.Battlefield)), Is.EqualTo((isCopy ? 6 : 3, 1)));
            Assert.That((spell.Zone, game.Player(0).Exile.Count(c => c.Name == "Dragon's Approach")), Is.EqualTo(isCopy ? (ZoneType.Graveyard, 4) : (ZoneType.Exile, 5)));
        }

        [Test]
        public void AvalancheOfSector7CountsEverywhereAndHurtsForMana()
        {
            var game = new TestGame().Main();
            var ring = game.Put(1, MockDecks.Card("Ring", "{1}", "Artifact", "{T}: Add {C}{C}.\n{2}: You gain 1 life."));
            game.Put(2, Artifact("Rock"));
            game.Put(0, Artifact("Mine"));
            var card = game.Put(0, Real("Avalanche of Sector 7"), ZoneType.Hand);
            Assert.That(card.Power, Is.EqualTo(2));
            game.Put(0, Real("Avalanche of Sector 7"));
            HandOver(game, 1);
            game.Submit(new TapForMana(1, ring.InstanceId, 0));
            Finish(game);
            HandOver(game, 1);
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.GiveMana(1, "CC");
            game.Use(1, ring, "gain 1 life");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(39), "One less, and one more.");
        }

        [Test]
        public void VoicesElementalCountsItself()
        {
            var game = new TestGame().Main();
            var voice = game.Put(0, Real("Voice of Resurgence"));
            CastFree(game, 1);
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((token.Power, token.Toughness), Is.EqualTo((2, 2)));
            Kill(game, voice);
            Assert.That((game.Named(0, "Elemental").Count, token.Power), Is.EqualTo((2, 2)));
            game.Main(1);
            CastFree(game, 1);
            Finish(game);
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(2), "Only in your turn.");
        }

        [Test]
        public void WrathOfTheSkiesSeesNoX()
        {
            var game = new TestGame().Main();
            var hydra = ResolveX(game, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1), "CCCG", 3);
            var (bear, land, walker) = (game.Put(1, Bear), game.Put(1, Forest), game.Put(1, MockDecks.Card("Walker", "{1}", "Planeswalker — Jace", "+1: You gain 1 life.", loyalty: 3)));
            var token = game.State.GetCard(Effects(game).CreateTokens(1, MockDecks.Card("Pet", "", "Token Creature — Pet", "", 1, 1), 1, false).Single());
            ResolveX(game, Real("Wrath of the Skies"), "CCWW", 2);
            Finish(game, "1");
            Assert.That((hydra.Zone, token.Zone != ZoneType.Battlefield || token.HasLeftGame, bear.Zone, land.Zone, walker.Zone), Is.EqualTo((ZoneType.Graveyard, true, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That(game.Player(0).GetCounters("energy"), Is.EqualTo(1), "One of the two was paid.");
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void TalionsMessengerTargetsLater(bool hasCard, int counters)
        {
            var game = new TestGame().Main();
            var messenger = game.Put(0, Real("Talion's Messenger"));
            game.Attack((messenger, At(1)));
            EmptyHand(game, 0);
            if (!hasCard) Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Assert.That((game.State.Stack.Count, game.State.Stack[0].Targets.Count), Is.EqualTo((1, 0)));
            game.PassAround();
            Answer(game);
            if (hasCard) Assert.That((game.State.Stack.Count, game.State.Stack.Last().Targets[0].CardId), Is.EqualTo((1, (int?)messenger.InstanceId)));
            Finish(game);
            Assert.That(Counters(messenger), Is.EqualTo(counters));
        }

        [Test]
        public void KhorvathsFuryHelpsFriendsFirst()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            // Whoever is hurt has lost this before the triggers of the friends resolve.
            var seer = game.Put(2, Enchantment("Whenever an opponent draws a card, you draw a card."));
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Cast(0, Real("Khorvath's Fury"), "CCCCR");
            game.PassAround();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++)
            {
                var player = i;
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.ToLowerInvariant().Contains(player < 2 ? "friend" : "foe"))));
            }
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((hands[0] + 1, 1)));
            Assert.That((game.Player(2).Life, game.Player(3).Life), Is.EqualTo((40 - hands[2], 40 - hands[3])));
            Finish(game);
            Assert.That((game.Player(2).Hand.Count, seer.Zone), Is.EqualTo((hands[2] + hands[0] + 2, ZoneType.Battlefield)));
        }

        [TestCase(true, 2)]
        [TestCase(false, 1)]
        public void SquadCommanderCountsAsItResolves(bool isThere, int warriors)
        {
            var game = new TestGame().Main();
            game.Put(0, Named("Healer", 1, 1, "Cleric"));
            game.Put(0, Named("Healer", 1, 1, "Cleric"));
            var commander = game.Resolve(0, Real("Squad Commander"), "CCCW");
            if (!isThere) Effects(game).MoveCard(commander.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Named(0, "Kor Warrior").Count, Is.EqualTo(warriors));
        }

        [Test]
        public void SquadCommandersFullPartyIsLockedIn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Squad Commander"));
            var party = new[] { "Cleric", "Rogue", "Wizard" }.Select(t => game.Put(0, Named(t, 1, 1, t))).ToList();
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game);
            var late = game.Put(0, Bear);
            Assert.That((party[0].Power, party[0].HasKeyword(Keyword.Indestructible), late.Power), Is.EqualTo((2, true, 2)));
            Effects(game).MoveCard(party[2].InstanceId, ZoneType.Hand);
            Assert.That((party[0].Power, party[0].HasKeyword(Keyword.Indestructible)), Is.EqualTo((2, true)));
        }

        [TestCase("four types", true)]
        [TestCase("three types", false)]
        [TestCase("a token", false)]
        public void DeathcapCultivatorCountsOnlyCards(string how, bool isDeadly)
        {
            var game = new TestGame().Main();
            var cultivator = game.Put(0, Real("Deathcap Cultivator"));
            game.Put(0, MockDecks.Card("Robot", "{1}", "Artifact Creature — Construct", "", 1, 1), ZoneType.Graveyard);
            game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            if (how == "four types") game.Put(0, MockDecks.Card("Hall", "", "Legendary Land", "{T}: Add {G}."), ZoneType.Graveyard);
            if (how == "a token")
            {
                var token = game.State.GetCard(Effects(game).CreateTokens(0, MockDecks.Card("Shard", "", "Token Enchantment — Shard", ""), 1, false).Single());
                Effects(game).MoveCard(token.InstanceId, ZoneType.Graveyard);
            }
            Assert.That(cultivator.HasKeyword(Keyword.Deathtouch), Is.EqualTo(isDeadly));
        }

        [Test]
        public void GhenCannotFindWhatItSacrifices()
        {
            var game = new TestGame().Main();
            var ghen = game.Put(0, Real("Ghen, Arcanum Weaver"));
            var shrine = game.Put(0, Enchantment("You have no maximum hand size."));
            game.GiveMana(0, "RWB");
            Assert.That(CanUse(game, ghen), Is.False, "There is nothing in the graveyard yet.");
            var aura = game.Put(0, Aura("Enchant artifact\nEnchanted artifact has flying."), ZoneType.Graveyard);
            game.Use(0, ghen, "Return target enchantment", On(aura));
            Finish(game);
            Assert.That((shrine.Zone, aura.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)), "There is no artifact.");
        }

        [Test]
        public void GhensAuraIgnoresHexproof()
        {
            var game = new TestGame().Main();
            var ghen = game.Put(0, Real("Ghen, Arcanum Weaver"));
            game.Put(0, Enchantment("You have no maximum hand size."));
            var theirs = game.Put(1, Creature(2, 2, "Hexproof"));
            var aura = game.Put(0, Aura("Enchant creature an opponent controls\nEnchanted creature gets -1/-1."), ZoneType.Graveyard);
            game.GiveMana(0, "RWB");
            game.Use(0, ghen, "Return target enchantment", On(aura));
            Finish(game);
            Assert.That((aura.AttachedToId, theirs.Power), Is.EqualTo(((int?)theirs.InstanceId, 1)));
        }

        [Test]
        public void PreeminentCaptainsSoldierChoosesItsOwnTarget()
        {
            var game = new TestGame().Main();
            var captain = game.Put(0, Real("Preeminent Captain"));
            var soldier = game.Put(0, Named("Recruit", 1, 1, "Soldier"), ZoneType.Hand);
            game.Attack((captain, At(1)));
            Finish(game, "Recruit", "Yes", "P3");
            Assert.That((IsAttacking(game, soldier), soldier.IsTapped, game.State.Combat.Attackers.Single(a => a.CardId == soldier.InstanceId).Target.PlayerId), Is.EqualTo((true, true, (int?)3)));
        }

        [Test]
        public void AudienceWithTrostaniCountsNamesOfTokens()
        {
            var game = new TestGame().Main();
            Effects(game).CreateTokens(0, MockDecks.Card("Soldier", "", "Token Creature — Soldier", "", 1, 1), 2, false);
            Effects(game).CreateTokens(0, MockDecks.Card("Bear", "", "Token Creature — Bear", "", 2, 2), 1, false);
            Effects(game).CreateTokens(0, MockDecks.Card("Clue", "", "Token Artifact — Clue", ""), 1, false);
            Effects(game).CreateTokens(1, MockDecks.Card("Cat", "", "Token Creature — Cat", "", 2, 2), 1, false);
            game.Put(0, Named("Beast", 1, 1));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Audience with Trostani"), "CCG");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3), "Plant, Soldier and Bear.");
        }

        [Test]
        public void HoofprintsOfTheStagCountsEveryCard()
        {
            var game = new TestGame().Main();
            var hoofprints = game.Put(0, Real("Hoofprints of the Stag"));
            game.Resolve(0, Sorcery("Draw four cards."), "G");
            Finish(game, "Yes", "Put");
            Assert.That(hoofprints.GetCounters("hoofprint"), Is.EqualTo(4));
            game.GiveMana(0, "CCW");
            Assert.That(CanUse(game, hoofprints), Is.True);
            game.Main(1);
            HandOver(game, 0);
            game.GiveMana(0, "CCW");
            Assert.That(CanUse(game, hoofprints), Is.False);
        }

        [TestCase("Savor", "CB")]
        [TestCase("Gold Rush", "CG")]
        [TestCase("Fire Prophecy", "CR")]
        public void NoTargetMeansNoFoodAndNoTreasure(string name, string mana)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real(name), mana, On(bear));
            Effects(game).MoveCard(bear.InstanceId, ZoneType.Exile);
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, game.State.Battlefield.Count(c => c.IsToken), game.Player(0).Hand.Count), Is.EqualTo((true, 0, hand)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GoldRushCountsTheNewTreasure(bool hasTarget)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).CreateTokens(0, MockDecks.Card("Treasure", "", "Token Artifact — Treasure", "{T}, Sacrifice this artifact: Add one mana of any color."), 1, false);
            game.Resolve(0, Real("Gold Rush"), "CG", hasTarget ? On(bear) : GameTarget.None);
            Assert.That((game.Named(0, "Treasure").Count, bear.Power), Is.EqualTo((2, hasTarget ? 6 : 2)));
            Effects(game).CreateTokens(0, MockDecks.Card("Treasure", "", "Token Artifact — Treasure", ""), 1, false);
            Assert.That(bear.Power, Is.EqualTo(hasTarget ? 6 : 2));
        }

        [Test]
        public void FireProphecyTradesOneCard()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var card = game.Put(0, Artifact("Rock"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Fire Prophecy"), "CR", On(bear));
            Finish(game, "Yes", "Put", "Rock");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Library.Last(), bear.Zone), Is.EqualTo((hand, card, ZoneType.Graveyard)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NissasLandsStayAwakeAndAreNew(bool isNew)
        {
            var game = new TestGame().Main();
            var nissa = game.Put(0, Real("Nissa, Worldwaker"));
            var land = game.Put(0, Forest, isNew ? ZoneType.Hand : ZoneType.Battlefield);
            if (isNew) game.Submit(new PlayLand(0, land.InstanceId));
            game.Use(0, nissa, "Elemental", On(land));
            Finish(game);
            Assert.That((land.Power, LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == land.InstanceId)), Is.EqualTo((4, !isNew)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((land.IsCreature, land.Power, land.HasKeyword(Keyword.Trample)), Is.EqualTo((true, 4, true)));
        }

        [TestCase(0, "CCCC", true)]
        [TestCase(0, "CCC", false)]
        [TestCase(1, "CCC", true)]
        [TestCase(4, "", true)]
        [TestCase(5, "", true)]
        public void MobilizedDistrictIsCheaperForLegends(int legends, string mana, bool canUse)
        {
            var game = new TestGame().Main();
            var district = game.Put(0, Real("Mobilized District"));
            for (var i = 0; i < legends; i++) game.Put(0, MockDecks.Card("Hero " + i, "{4}", i == 0 ? "Legendary Creature Planeswalker — Human Jace" : i % 2 == 0 ? "Legendary Creature — Human" : "Legendary Planeswalker — Jace", i % 2 == 0 ? "" : "+1: You gain 1 life.", i % 2 == 0 ? 1 : (int?)null, i % 2 == 0 ? 1 : (int?)null, i % 2 == 0 && i > 0 ? (int?)null : 3));
            game.Put(0, Bear);
            game.Put(0, MockDecks.Card("Relic", "{1}", "Legendary Artifact", ""));
            game.GiveMana(0, mana);
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, district.InstanceId, 0)) == null, Is.EqualTo(canUse));
        }

        [Test]
        public void MobilizedDistrictSetsItsSizeAgain()
        {
            var game = new TestGame().Main();
            var district = game.Put(0, Real("Mobilized District"));
            game.Resolve(0, Sorcery("Put nine +1/+1 counters on target land you control. It becomes a 0/0 Elemental creature with vigilance and haste that's still a land."), "G", On(district));
            Assert.That((district.Power, district.Toughness), Is.EqualTo((9, 9)));
            game.GiveMana(0, "CCCC");
            game.Use(0, district, "Citizen");
            Finish(game);
            Assert.That((district.Power, district.Toughness), Is.EqualTo((12, 12)));
        }

        [TestCase("free", true)]
        [TestCase("tapped", false)]
        [TestCase("costs", false)]
        public void DaringFiendbonderIsNotForcedToPay(string how, bool hasTo)
        {
            var game = new TestGame().Main();
            var fiend = game.Put(0, Real("Daring Fiendbonder"));
            if (how == "tapped") Effects(game).SetTapped(fiend.InstanceId, true);
            if (how == "costs") for (var i = 1; i < 4; i++) game.Put(i, Enchantment(Propaganda));
            game.GiveMana(0, "CC");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            while (game.State.Step < TurnStep.DeclareAttackers) game.Pass();
            Assert.That((game.State.Step, game.State.ActivePlayerId), Is.EqualTo((TurnStep.DeclareAttackers, 0)));
            var error = ActionRules.GetError(game.State, new DeclareAttackers(0));
            if (how == "tapped") Assert.That(game.State.Combat?.Attackers.Count ?? 0, Is.EqualTo(0), "Nobody is asked.");
            else Assert.That(error != null, Is.EqualTo(hasTo));
        }

        [TestCase("stays", "Myr Propagator", 1)]
        [TestCase("is gone", "Myr Propagator", 1)]
        [TestCase("becomes a copy", "Beast", 4)]
        [TestCase("grows", "Myr Propagator", 1)]
        public void MyrPropagatorCopiesWhatItIsThen(string how, string name, int power)
        {
            var game = new TestGame().Main();
            var myr = game.Put(0, Real("Myr Propagator"));
            var beast = game.Put(1, Named("Beast", 4, 4));
            game.GiveMana(0, "CCC");
            game.Use(0, myr, "copy");
            if (how == "is gone") Effects(game).Destroy(new[] { myr.InstanceId });
            if (how == "grows") Effects(game).AddCounters(myr.InstanceId, CounterType.PlusOnePlusOne, 2);
            if (how == "becomes a copy") game.Resolve(0, Instant("Target creature becomes a copy of another target creature until end of turn."), "G", On(myr), On(beast));
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.Power), Is.EqualTo((name, power)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((token.Name, how == "is gone" ? "Myr Propagator" : myr.Name), Is.EqualTo((name, "Myr Propagator")));
        }

        [TestCase("stays", 37)]
        [TestCase("none left", 40)]
        [TestCase("is gone", 37)]
        public void NetherbornAltarCountsItsCountersAsItResolves(string how, int life)
        {
            var game = new TestGame().Main();
            var altar = game.Put(0, Real("Netherborn Altar"));
            var commander = game.Put(0, MockDecks.Card("Hero", "{4}", "Legendary Creature — Human", "", 4, 4), ZoneType.Command, isCommander: true);
            game.Use(0, altar, "commander");
            Assert.That((altar.GetCounters("soul"), altar.IsTapped), Is.EqualTo((1, true)));
            if (how == "none left") Effects(game).AddCounters(altar.InstanceId, "soul", -1);
            if (how == "is gone") Effects(game).Destroy(new[] { altar.InstanceId });
            Finish(game, "Hand", "hand");
            Assert.That((commander.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, life)));
        }

        [Test]
        public void TokensAreNeverCardsInAGraveyard()
        {
            var game = new TestGame().Main();
            Effects(game).CreateTokens(0, MockDecks.Card("Cat", "", "Token Creature — Cat", "", 2, 2), 3, false);
            game.Put(0, Bear);
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures. Then you gain 1 life for each creature card in your graveyard."), "G");
            Finish(game);
            Assert.That((game.Player(0).Life, game.State.Battlefield.Count(c => c.IsCreature)), Is.EqualTo((41, 0)));
        }

        [Test]
        public void ATokenInALibraryIsNotDrawn()
        {
            var game = new TestGame().Main();
            var token = game.State.GetCard(Effects(game).CreateTokens(1, MockDecks.Card("Cat", "", "Token Creature — Cat", "", 2, 2), 1, false).Single());
            Effects(game).MoveCards(game.Player(1).Library.Skip(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var hand = game.Player(1).Hand.Count;
            game.Resolve(0, Real("Oblation"), "CCW", On(token));
            Finish(game);
            Assert.That((game.Player(1).Hand.Count - hand, game.Player(1).Library.Count, game.Player(1).HasLost, token.HasLeftGame), Is.EqualTo((2, 0, false, true)));
        }

        [TestCase(true, 3)]
        [TestCase(false, 2)]
        public void ConniveTakesWhatIsWeakThen(bool isWeak, int power)
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Named("Beast", power, 2));
            if (isWeak) game.Resolve(0, Instant("Target creature gets -1/-0 until end of turn."), "G", On(beast));
            game.Resolve(0, Two("Connive"), "CCUU", On(beast));
            Assert.That(beast.ControllerId, Is.EqualTo(0));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((beast.ControllerId, beast.Power), Is.EqualTo((0, power)), "It stays, however strong it is.");
        }

        [Test]
        public void ConniveFailsOnceItIsTooStrong()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Named("Beast", 2, 2));
            game.Cast(0, Two("Connive"), "CCUU", On(beast));
            Effects(game).AddCounters(beast.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.PassAround();
            Assert.That(beast.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void HuatliCountsCreaturesAsHerAbilitiesResolve()
        {
            var game = new TestGame().Main();
            var huatli = game.Put(0, Real("Huatli, Radiant Champion"));
            for (var i = 0; i < 3; i++) game.Put(0, Bear);
            game.Use(0, huatli, "Put a loyalty counter");
            var late = game.Put(0, Bear);
            Finish(game);
            Assert.That(huatli.GetCounters(CounterType.Loyalty), Is.EqualTo(8), "3, 1, and one for each of the four.");
            game.Main(1);
            game.Main(0);
            game.Use(0, huatli, "gets +X/+X", On(late));
            game.Put(0, Bear);
            Finish(game);
            Assert.That(late.Power, Is.EqualTo(7));
            game.Put(0, Bear);
            Assert.That(late.Power, Is.EqualTo(7), "The number is not changed afterwards.");
        }

        [Test]
        public void MutalithFlipsOneCoinForEachOpponent()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Mutalith Vortex Beast"), "CCCCUR");
            Finish(game);
            var hurt = game.State.Players.Skip(1).Select(p => 40 - p.Life).ToList();
            Assert.That(hurt.All(h => h == 0 || h == 3), Is.True);
            Assert.That(hurt.Count(h => h == 3) + game.Player(0).Hand.Count - hand, Is.EqualTo(3), "Three coins, each of which does one of the two.");
        }

        [Test]
        public void RampageOfTheValkyriesSeesAnyAngel()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rampage of the Valkyries"));
            var angel = game.Put(0, Named("Seraph", 4, 4, "Angel"));
            var theirs = game.Put(1, Named("Fiend", 4, 4, "Angel"));
            var bears = Enumerable.Range(0, 4).Select(i => game.Put(i, Bear)).ToList();
            Kill(game, theirs);
            Assert.That(bears.All(b => b.Zone == ZoneType.Battlefield), Is.True);
            Kill(game, angel);
            Finish(game);
            Assert.That(string.Join(",", bears.Select(b => b.Zone == ZoneType.Battlefield)), Is.EqualTo("True,False,False,False"));
        }

        [Test]
        public void RampageOfTheValkyriesSacrificesTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rampage of the Valkyries"));
            var angel = game.Put(0, Named("Seraph", 4, 4, "Angel"));
            // Whoever sees another creature die at the same moment triggers.
            var watchers = Enumerable.Range(1, 3).Select(i => game.Put(i, Creature(1, 1, "Whenever another creature dies, you gain 1 life."))).ToList();
            Effects(game).Destroy(new[] { angel.InstanceId });
            Finish(game);
            Assert.That(watchers.All(w => w.Zone == ZoneType.Graveyard), Is.True);
            Assert.That(string.Join(",", game.State.Players.Skip(1).Select(p => p.Life)), Is.EqualTo("43,43,43"), "The Angel and the two others.");
        }

        [TestCase(4, 2)]
        [TestCase(1, 0)]
        public void PilferedPlansDrawsWhateverIsMilled(int cards, int left)
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(1).Library.Skip(cards).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Pilfered Plans"), "CUB", GameTarget.Player(1));
            Assert.That((game.Player(1).Library.Count, game.Player(0).Hand.Count - hand), Is.EqualTo((left, 2)));
        }

        [Test]
        public void HammerheimTakesEveryLandwalk()
        {
            var game = new TestGame().Main();
            var hammerheim = game.Put(0, Real("Hammerheim"));
            var walker = game.Put(0, Creature(2, 2, "Forestwalk\nIslandwalk\nTrample"));
            Assert.That(walker.Effective.Keywords.Count(k => k.ToLowerInvariant().Contains("walk")), Is.EqualTo(2));
            game.Use(0, hammerheim, "loses all landwalk", On(walker));
            Finish(game);
            Assert.That((walker.HasKeyword(Keyword.Trample), walker.Effective.Keywords.Count(k => k.ToLowerInvariant().Contains("walk"))), Is.EqualTo((true, 0)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(walker.Effective.Keywords.Count(k => k.ToLowerInvariant().Contains("walk")), Is.EqualTo(2));
        }

        [TestCase("strong", 36, ZoneType.Graveyard)]
        [TestCase("weak", 40, ZoneType.Battlefield)]
        [TestCase("becomes weak later", 37, ZoneType.Graveyard)]
        public void WindsOfQalSismaLooksAsItResolves(string how, int life, ZoneType blocker)
        {
            var game = new TestGame().Main();
            var (ox, bear, wall) = (game.Put(0, Named("Ox", 4, 4)), game.Put(0, Bear), game.Put(1, Bear));
            game.Attack((ox, At(1)), (bear, At(1)));
            while (game.State.Step == TurnStep.DeclareAttackers) game.Pass();
            Assert.That(CanBlock(game, wall, bear), Is.True);
            HandOver(game, 0);
            game.Cast(0, Real("Winds of Qal Sisma"), "CG");
            if (how == "weak") Effects(game).AddCounters(ox.InstanceId, "-1/-1", 1);
            game.PassAround();
            if (how == "becomes weak later") Effects(game).AddCounters(ox.InstanceId, "-1/-1", 1);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, wall.Zone, bear.Zone), Is.EqualTo((life, blocker, ZoneType.Battlefield)));
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(3, 1)]
        public void LilianasDevoteeAsksOnce(int deaths, int zombies)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < deaths; i++) Kill(game, game.Put(i, Bear));
            game.Put(0, Real("Liliana's Devotee"));
            for (var i = 0; i < 4; i++) game.Put(0, MockDecks.Card("Swamp", "", "Basic Land — Swamp", ""));
            GoTo(game, TurnStep.EndStep, 0);
            for (var i = 0; i < 6 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice != null) Answer(game, "Yes", "Pay", "Zombie");
                else game.PassAround();
            }
            Assert.That((game.Named(0, "Zombie").Count, game.Named(0, "Zombie").Sum(z => z.Power)), Is.EqualTo((zombies, 3 * zombies)));
        }

        [Test]
        public void ColossalRattlewurmNeedsTheDesertOnlyToBeCast()
        {
            var game = new TestGame().Main(1);
            var wurm = game.Put(0, Real("Colossal Rattlewurm"), ZoneType.Hand);
            HandOver(game, 0);
            game.GiveMana(0, "CCGG");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, wurm.InstanceId)), Is.Not.Null);
            var desert = game.Put(0, MockDecks.Card("Dunes", "", "Land — Desert", "{T}: Add {C}."));
            game.Submit(new CastSpell(0, wurm.InstanceId));
            Effects(game).MoveCard(desert.InstanceId, ZoneType.Graveyard);
            Finish(game);
            Assert.That(wurm.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase("grows", 3, false)]
        [TestCase("is gone", 1, false)]
        [TestCase("escapes", 4, true)]
        public void ChainwebAracnirUsesItsLastPower(string how, int damage, bool escapes)
        {
            var game = new TestGame().Main();
            var bird = game.Put(1, Creature(9, 9, "Flying"));
            CardInstance spider;
            if (escapes)
            {
                spider = game.Put(0, Real("Chainweb Aracnir"), ZoneType.Graveyard);
                for (var i = 0; i < 4; i++) game.Put(0, Bear, ZoneType.Graveyard);
                game.GiveMana(0, "CCCGG");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spider.InstanceId));
                while (game.State.PendingChoice != null) game.Choose(0);
                game.PassAround();
                Assert.That(Counters(spider), Is.EqualTo(3));
            }
            else spider = game.Resolve(0, Real("Chainweb Aracnir"), "G");
            Answer(game, "Creature");
            if (how == "grows") Effects(game).AddCounters(spider.InstanceId, CounterType.PlusOnePlusOne, 2);
            if (how == "is gone") Effects(game).MoveCard(spider.InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That(bird.DamageMarked, Is.EqualTo(damage));
        }

        [Test]
        public void DaxossSpiritsGrowTogetherAndAreNotCast()
        {
            var game = new TestGame().Main();
            var daxos = game.Put(0, Real("Daxos the Returned"));
            game.Put(0, Enchantment("Constellation — Whenever an enchantment you control enters, you gain 1 life."));
            game.Resolve(0, Enchantment("You have no maximum hand size."), "G");
            Finish(game);
            Assert.That((game.Player(0).GetCounters("experience"), game.Player(0).Life), Is.EqualTo((1, 41)));
            game.GiveMana(0, "CWB");
            game.Use(0, daxos, "Spirit");
            Finish(game);
            var spirit = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((game.Player(0).GetCounters("experience"), game.Player(0).Life, spirit.Power), Is.EqualTo((1, 42, 1)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(spirit));
            Finish(game);
            game.Resolve(0, Enchantment("You have no maximum hand size."), "G");
            Finish(game);
            Assert.That(string.Join(",", game.State.Battlefield.Where(c => c.IsToken).Select(c => c.Power + "/" + c.Toughness)), Is.EqualTo("2/2,2/2"));
        }

        [TestCase("stays", false, true)]
        [TestCase("new controller", false, true)]
        public void OjutaiHoldsItForOneUntapStep(string how, bool first, bool second)
        {
            var game = new TestGame().Main();
            var ojutai = game.Put(0, Real("Ojutai, Soul of Winter"));
            var rock = game.Put(1, Artifact("Rock"));
            Effects(game).SetTapped(rock.InstanceId, true);
            game.Attack((ojutai, At(1)));
            Answer(game, "Rock");
            Finish(game);
            var owner = 1;
            if (how == "new controller")
            {
                GoTo(game, TurnStep.PostcombatMain, 0);
                game.Resolve(0, Sorcery("Target player gains control of target artifact."), "G", GameTarget.Player(2), On(rock));
                owner = 2;
                Assert.That(rock.ControllerId, Is.EqualTo(2));
            }
            GoTo(game, TurnStep.Upkeep, owner);
            Assert.That(!rock.IsTapped, Is.EqualTo(first));
            Kill(game, ojutai);
            GoTo(game, TurnStep.EndStep, owner);
            GoTo(game, TurnStep.Upkeep, owner);
            Assert.That(!rock.IsTapped, Is.EqualTo(second));
        }

        [TestCase("dies", "{4}", 9)]
        [TestCase("indestructible", "{4}", 9)]
        [TestCase("is gone", "{4}", 5)]
        [TestCase("dies", "{X}{2}", 7)]
        public void HoardSmelterDragonGrowsAnyway(string how, string cost, int power)
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Hoard-Smelter Dragon"));
            var rock = game.Put(1, MockDecks.Card("Rock", cost, "Artifact", how == "indestructible" ? "Indestructible" : ""));
            game.GiveMana(0, "CCCR");
            game.Use(0, dragon, "Destroy target artifact", On(rock));
            if (how == "is gone") Effects(game).MoveCard(rock.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((dragon.Power, rock.Zone == ZoneType.Battlefield), Is.EqualTo((power, how == "indestructible")));
        }

        [TestCase(0, ZoneType.Exile, 2)]
        [TestCase(1, ZoneType.Exile, 1)]
        [TestCase(2, ZoneType.Graveyard, 0)]
        public void WildestDreamsStaysWhenNothingIsLeft(int gone, ZoneType zone, int returned)
        {
            var game = new TestGame().Main();
            var cards = new[] { game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard) };
            var spell = CastX(game, Real("Wildest Dreams"), "CCCCG", 2, On(cards[0]), On(cards[1]));
            for (var i = 0; i < gone; i++) Effects(game).MoveCard(cards[i].InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That((spell.Zone, cards.Count(c => c.Zone == ZoneType.Hand)), Is.EqualTo((zone, returned)));
        }

        [Test]
        public void SupremePhantomLeavesDamageBehind()
        {
            var game = new TestGame().Main();
            var phantom = game.Put(0, Real("Supreme Phantom"));
            var spirit = game.Put(0, Named("Ghost", 1, 1, "Spirit"));
            game.Resolve(0, Instant("This spell deals 1 damage to target creature."), "G", On(spirit));
            Assert.That((spirit.Zone, phantom.Power), Is.EqualTo((ZoneType.Battlefield, 1)));
            Kill(game, phantom);
            Assert.That(spirit.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase("goes later", ZoneType.Battlefield, 0)]
        [TestCase("is gone before", ZoneType.Battlefield, 2)]
        public void SealFromExistenceGivesBackACleanCard(string how, ZoneType zone, int counters)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            var (sword, aura) = (game.Put(1, Equipment("Equipped creature gets +1/+1.\nEquip {1}")), game.Put(1, Aura("Enchant creature\nEnchanted creature gets +1/+1.")));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            var seal = game.Resolve(0, Real("Seal from Existence"), "CWW");
            Answer(game, "Bear");
            if (how == "is gone before") Effects(game).MoveCard(seal.InstanceId, ZoneType.Graveyard);
            Finish(game);
            if (how == "goes later")
            {
                Assert.That((bear.Zone, sword.Zone, sword.AttachedToId, aura.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, (int?)null, ZoneType.Graveyard)));
                Kill(game, seal);
            }
            Assert.That((bear.Zone, bear.ControllerId, Counters(bear)), Is.EqualTo((zone, 1, counters)));
        }

        [Test]
        public void SealFromExistenceGivesItBackWhenItsOwnerLeaves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Seal from Existence"), "CWW");
            Finish(game, "Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Submit(new Concede(0));
            Assert.That((bear.Zone, game.Player(0).HasLost), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [TestCase("CCC", true)]
        [TestCase("CC", false)]
        public void LeatherArmorAddsAnotherWard(string mana, bool resolves)
        {
            var game = new TestGame().Main();
            var (armor, creature) = (game.Put(1, Real("Leather Armor")), game.Put(1, Creature(2, 2, "Ward {2}")));
            Effects(game).Attach(armor.InstanceId, creature.InstanceId);
            game.Cast(0, Instant("Destroy target creature."), "G", On(creature));
            game.GiveMana(0, mana);
            if (game.State.PendingChoice?.Type == ChoiceType.TriggerOrder) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            Finish(game, "Pay", "Yes");
            Assert.That(creature.Zone, Is.EqualTo(resolves ? ZoneType.Graveyard : ZoneType.Battlefield));
        }

        [Test]
        public void TempestCallerIgnoresHexproof()
        {
            var game = new TestGame().Main();
            var theirs = new[] { game.Put(1, Creature(2, 2, "Hexproof")), game.Put(1, Bear) };
            var others = new[] { game.Put(2, Bear), game.Put(0, Bear) };
            game.Resolve(0, Real("Tempest Caller"), "CCUU");
            Finish(game, "P1");
            Assert.That((theirs.All(c => c.IsTapped), others.Any(c => c.IsTapped)), Is.EqualTo((true, false)));
        }

        [Test]
        public void SorinsManaValuesAndVampires()
        {
            var game = new TestGame().Main();
            var sorin = game.Put(0, Real("Sorin, Grim Nemesis"));
            game.PutOnTop(0, MockDecks.Card("Blaze", "{X}{X}{R}{R}", "Sorcery", "This spell deals X damage to any target."));
            game.Use(0, sorin, "Reveal the top card");
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("40,38,38,38"));
            game.Main(1);
            game.Main(0);
            var bear = game.Put(1, Named("Ox", 1, 9));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == sorin.InstanceId).Skip(1).Select(a => new ActivateAbility(0, sorin.InstanceId, a.AbilityIndex, new[] { On(bear) }, x: 3)).First());
            Finish(game);
            Assert.That((bear.DamageMarked, game.Player(0).Life, sorin.GetCounters(CounterType.Loyalty)), Is.EqualTo((3, 43, 4)));
        }

        [TestCase(0, true)]
        [TestCase(0, false)]
        [TestCase(1, false)]
        public void HijackWorksOnAnything(int owner, bool isTapped)
        {
            var game = new TestGame().Main();
            var bear = game.Put(owner, Bear);
            bear.SummoningSickness = true;
            Effects(game).SetTapped(bear.InstanceId, isTapped);
            game.Resolve(0, Real("Hijack"), "CRR", On(bear));
            Assert.That((bear.ControllerId, bear.IsTapped, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((0, false, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((bear.ControllerId, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((owner, false)));
        }

        [Test]
        public void BrauliosIsAsLargeEverywhere()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            foreach (var zone in new[] { ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Battlefield }) Assert.That(game.Put(0, Real("Braulios of Pheres Band"), zone).Power, Is.EqualTo(3), zone.ToString());
        }

        [TestCase(4, true)]
        [TestCase(3, false)]
        public void TopplegeistNeedsFourTypes(int types, bool taps)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Topplegeist"));
            game.Put(0, MockDecks.Card("Robot", "{1}", "Artifact Creature — Construct", "", 1, 1), ZoneType.Graveyard);
            game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            var last = types == 4 ? game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard) : null;
            var (bear, other) = (game.Put(1, Bear), game.Put(2, Bear));
            foreach (var player in game.State.Players) EmptyHand(game, player.PlayerId);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.Notice();
            Answer(game, "Bear");
            Assert.That(game.State.Stack.Count, Is.EqualTo(taps ? 1 : 0));
            Finish(game);
            Assert.That(bear.IsTapped, Is.EqualTo(taps));
            if (last == null) return;
            game.AdvanceTo(TurnStep.Upkeep, 2);
            game.Notice();
            Answer(game, "Bear");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).MoveCard(last.InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That(other.IsTapped, Is.False, "Counted again.");
        }

        [Test]
        public void KothUntapsAnyMountain()
        {
            var game = new TestGame().Main();
            var koth = game.Put(0, Real("Koth of the Hammer"));
            var mountain = MockDecks.Card("Mountain", "", "Basic Land — Mountain", "");
            var (own, theirs) = (game.Put(0, mountain, ZoneType.Hand), game.Put(1, mountain));
            game.Submit(new PlayLand(0, own.InstanceId));
            game.Use(0, koth, "Untap target Mountain", On(theirs));
            Finish(game);
            Assert.That((theirs.Power, theirs.ControllerId), Is.EqualTo((4, 1)));
            game.Main(1);
            game.Main(0);
            koth.AddCounters(CounterType.Loyalty, 5);
            game.Use(0, koth, "emblem");
            Finish(game);
            Assert.That((CanUse(game, own), koth.GetCounters(CounterType.Loyalty)), Is.EqualTo((true, 4)));
            game.Resolve(0, Sorcery("Target opponent gains control of target land you control."), "G", At(1), On(own));
            Assert.That((own.ControllerId, own.Effective.Activated.Count), Is.EqualTo((1, 0)));
        }

        // ---------------------------------------------------------------- Places 9,976 to 10,085

        [TestCase(4, 1)]
        [TestCase(3, 0)]
        public void PromptoCountsTheManaThatWasSpent(int cost, int treasures)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Prompto Argentum"));
            game.Cast(0, MockDecks.Card("Song", "{" + cost + "}", "Sorcery", "You gain 1 life."), new string('C', cost));
            if (treasures > 0)
            {
                game.PassAround();
                Assert.That((game.Named(0, "Treasure").Count, game.State.Stack.Count), Is.EqualTo((1, 1)), "Before the spell.");
            }
            Finish(game);
            Assert.That((game.Named(0, "Treasure").Count, game.Player(0).Life), Is.EqualTo((treasures, 41)));
        }

        [TestCase("{W}", "W", 41)]
        [TestCase("{G}", "G", 40)]
        [TestCase("{W}{U}", "WU", 41)]
        public void AngelsFeatherHearsEverybody(string cost, string mana, int life)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Angel's Feather"));
            game.Cast(1, MockDecks.Card("Song", cost, "Sorcery", "Draw a card."), mana);
            if (life > 40)
            {
                game.PassAround();
                Answer(game, "Yes", "Gain", "gain");
                Assert.That((game.Player(0).Life, game.State.Stack.Count), Is.EqualTo((41, 1)));
            }
            Finish(game, "Yes", "Gain", "gain");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((life, 40)));
        }

        [TestCase(1, 3)]
        [TestCase(4, 0)]
        [TestCase(0, 4)]
        public void KrangFillsTheHand(int cards, int drawn)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < cards; i++) game.Put(0, Bear, ZoneType.Hand);
            game.Resolve(0, Real("Krang, Master Mind"), "CCCCCCUU");
            Assert.That(game.State.Stack.Count, Is.EqualTo(drawn > 0 ? 1 : 0));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + drawn));
        }

        [Test]
        public void KrangLooksAgain()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Resolve(0, Real("Krang, Master Mind"), "CCCCCCUU");
            game.Resolve(0, Instant("Draw five cards."), "G");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(5));
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void CitanulStalwartUsesNewCreatures(bool isNew, bool works)
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Real("Citanul Stalwart"));
            var bear = game.Put(0, Bear);
            bear.SummoningSickness = true;
            elf.SummoningSickness = isNew;
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == elf.InstanceId), Is.EqualTo(works));
            if (!works) return;
            game.Submit(new TapForMana(0, elf.InstanceId, 4));
            AnswerAll(game);
            Assert.That((elf.IsTapped, bear.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((true, true, 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OneLastJobPutsTheAuraOnWhatIsThere(bool hasCreature)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            var wagon = game.Put(0, MockDecks.Card("Wagon", "{2}", "Artifact — Vehicle", "Crew 1", 3, 3), ZoneType.Graveyard);
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}"), ZoneType.Graveyard);
            var modes = hasCreature ? new[] { 0, 1, 2 } : new[] { 1, 2 };
            var spell = game.Put(0, Real("One Last Job"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCW");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: hasCreature ? new[] { On(bear), On(wagon), On(sword) } : new[] { On(wagon), On(sword) }, modes: modes));
            Finish(game);
            Assert.That((bear.Zone, wagon.Zone, sword.Zone, sword.AttachedToId), Is.EqualTo(hasCreature
                ? (ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, (int?)bear.InstanceId) : (ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield, (int?)null)));
        }

        [Test]
        public void OneLastJobLeavesAnAuraWithoutAHost()
        {
            var game = new TestGame().Main();
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), ZoneType.Graveyard);
            game.Put(1, Bear);
            var spell = game.Put(0, Real("One Last Job"), ZoneType.Hand);
            game.GiveMana(0, "CCCW");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(aura) }, modes: new[] { 2 }));
            Finish(game);
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase("nothing", false)]
        [TestCase("loses", true)]
        [TestCase("loses and gains", true)]
        [TestCase("I lose", false)]
        public void FalkenrathPitFighterRemembersLostLife(string how, bool canUse)
        {
            var game = new TestGame().Main();
            var vampire = game.Put(0, Real("Falkenrath Pit Fighter"));
            if (how.StartsWith("loses")) game.Resolve(0, Sorcery("Target player loses 1 life."), "G", GameTarget.Player(2));
            if (how == "loses and gains") game.Resolve(0, Sorcery("Target player gains 5 life."), "G", GameTarget.Player(2));
            if (how == "I lose") game.Resolve(0, Sorcery("Target player loses 1 life."), "G", GameTarget.Player(0));
            game.GiveMana(0, "CR");
            Assert.That(CanUse(game, vampire), Is.EqualTo(canUse));
        }

        [TestCase(5, 2)]
        [TestCase(1, 0)]
        public void IdeasUnboundDiscardsWhatIsThere(int left, int after)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Resolve(0, Real("Ideas Unbound"), "UU");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
            for (var i = 3; i < left; i++) game.Put(0, Bear, ZoneType.Hand);
            if (left < 3) Effects(game).MoveCards(game.Player(0).Hand.Take(3 - left).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(after));
        }

        [Test]
        public void BarretWallaceCountsEquippedCreaturesThen()
        {
            var game = new TestGame().Main();
            var (barret, bear, other) = (game.Put(0, Real("Barret Wallace")), game.Put(0, Bear), game.Put(1, Bear));
            var swords = Enumerable.Range(0, 4).Select(i => game.Put(0, Equipment("Equipped creature gets +0/+1.\nEquip {1}"))).ToList();
            Effects(game).Attach(swords[0].InstanceId, bear.InstanceId);
            Effects(game).Attach(swords[1].InstanceId, bear.InstanceId);
            Effects(game).Attach(swords[2].InstanceId, other.InstanceId);
            game.Attack((barret, At(2)));
            Effects(game).Attach(swords[3].InstanceId, barret.InstanceId);
            game.PassAround();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((40, 38)), "The Bear and Barret.");
        }

        [Test]
        public void JeditOjanensCatsAreTooLate()
        {
            var game = new TestGame().Main();
            var jedit = game.Put(1, Real("Jedit Ojanen of Efrava"));
            var attackers = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            AttackUntilBlocks(game, (attackers[0], At(1)), (attackers[1], At(1)));
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(jedit.InstanceId, attackers[0].InstanceId)));
            Finish(game);
            Assert.That((game.Named(1, "Cat Warrior").Count, game.State.Combat.Attackers.Sum(a => a.BlockerIds.Count)), Is.EqualTo((1, 1)));
            Assert.That(game.Named(1, "Cat Warrior")[0].HasKeyword("Forestwalk"), Is.True);
        }

        [Test]
        public void ConnectingTheDotsKeepsItsOwnCards()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Real("Connecting the Dots")), game.Put(0, Real("Connecting the Dots")));
            var (first, second) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((first, At(1)), (second, At(1)));
            Finish(game);
            Assert.That((game.Player(0).Exile.Count, game.Player(0).Exile.All(c => c.IsHidden)), Is.EqualTo((4, true)));
            EmptyHand(game, 0);
            game.GiveMana(0, "CR");
            Assert.That(CanUse(game, one), Is.True, "An empty hand can be discarded.");
            game.Use(0, one, "Put all cards");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Exile.Count, two.Zone), Is.EqualTo((2, 2, ZoneType.Battlefield)));
        }

        [Test]
        public void ConnectingTheDotsForgetsItsCardsWhenItLeaves()
        {
            var game = new TestGame().Main();
            var dots = game.Put(0, Real("Connecting the Dots"));
            game.Attack((game.Put(0, Bear), At(1)));
            Finish(game);
            Effects(game).MoveCard(dots.InstanceId, ZoneType.Hand);
            game.Resolve(0, Instant("You may put an enchantment card from your hand onto the battlefield."), "G");
            Finish(game, "Yes", "Connecting");
            Assert.That(dots.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "CR");
            game.Use(0, dots, "Put all cards");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Exile.Count), Is.EqualTo((0, 1)));
        }

        [Test]
        public void UrzasConstructCountsItself()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var spell = game.Put(0, Real("Urza's Command"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0, 2 }));
            Finish(game);
            var construct = game.Named(0, "Construct").Single();
            Assert.That((construct.Power, construct.IsTapped, mine.Power, theirs.Power), Is.EqualTo((1, true, 2, 0)));
            Assert.That(game.Put(1, Bear).Power, Is.EqualTo(2), "Only those that were there.");
        }

        [Test]
        public void DromokaBolstersOnceForEachDragon()
        {
            var game = new TestGame().Main();
            var dromoka = game.Put(0, Real("Dromoka, the Eternal"));
            var drake = game.Put(0, Named("Drake", 1, 4, "Dragon"));
            var bear = game.Put(0, Creature(2, 3, "Protection from green"));
            game.Attack((dromoka, At(1)), (drake, At(1)));
            Finish(game);
            Assert.That((Counters(dromoka), Counters(drake), Counters(bear)), Is.EqualTo((0, 2, 2)), "First the Bear with 3, which has 5 then, and after that the Drake with 4.");
        }

        [Test]
        public void MichelangeloPutsBothInWithoutPlayingALand()
        {
            var game = new TestGame().Main();
            var turtle = game.Put(0, Real("Michelangelo, Improviser"));
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            EmptyHand(game, 0);
            var (bear, land) = (game.Put(0, Bear, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand));
            game.Fight(turtle, At(1));
            game.PassAround();
            Finish(game, "Yes", "Bear", "Forest", "Put");
            Assert.That((bear.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void MoldgrafMillipedeCountsOldCreaturesToo()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.PutOnTop(0, Bear);
            var millipede = game.Resolve(0, Real("Moldgraf Millipede"), "CCCCG");
            Finish(game);
            Assert.That((Counters(millipede), game.Player(0).Graveyard.Count), Is.EqualTo((3, 5)));
        }

        [Test]
        public void KwendesCreaturesStrikeTwiceAndNotThreeTimes()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kwende, Pride of Femeref"));
            var knight = game.Put(0, Creature(3, 3, "First strike"));
            game.Fight(knight, At(1));
            game.PassAround();
            Assert.That((game.State.Step, game.Player(1).Life), Is.EqualTo((TurnStep.FirstStrikeDamage, 37)));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
        }

        [Test]
        public void ACreatureThatLosesDoubleStrikeInBetween()
        {
            var game = new TestGame().Main();
            var kwende = game.Put(0, Real("Kwende, Pride of Femeref"));
            var knight = game.Put(0, Creature(3, 3, "First strike"));
            game.Fight(knight, At(1));
            game.PassAround();
            Effects(game).Destroy(new[] { kwende.InstanceId });
            game.PassAround();
            Assert.That((game.Player(1).Life, knight.Zone), Is.EqualTo((37, ZoneType.Battlefield)));
        }

        [TestCase(2, false)]
        [TestCase(3, true)]
        public void SanctumPrelateCountsX(int x, bool isAllowed)
        {
            var game = new TestGame().Main(1);
            var prelate = game.Resolve(1, Real("Sanctum Prelate"), "CWW");
            Finish(game, "4");
            game.Main(0);
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}{R}", "Sorcery", "You gain X life."), ZoneType.Hand);
            game.GiveMana(0, "CCCRR");
            Assert.That(game.Engine.SubmitAction(new CastSpell(0, blaze.InstanceId, x: x)).IsAccepted, Is.EqualTo(isAllowed));
            Assert.That(prelate.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SanctumPrelateIgnoresCheaperCosts()
        {
            var game = new TestGame().Main(1);
            game.Resolve(1, Real("Sanctum Prelate"), "CWW");
            Finish(game, "4");
            game.Main(0);
            game.Put(0, Enchantment("Spells you cast cost {2} less to cast."));
            var (song, ode, beast) = (game.Put(0, MockDecks.Card("Song", "{4}", "Sorcery", "Draw a card."), ZoneType.Hand), game.Put(0, MockDecks.Card("Ode", "{6}", "Sorcery", "Draw a card."), ZoneType.Hand), game.Put(0, MockDecks.Creature("Ox", "{4}", "Ox", 4, 4), ZoneType.Hand));
            game.GiveMana(0, "CCCC");
            Assert.That(string.Join(",", new[] { song, ode, beast }.Select(c => ActionRules.GetError(game.State, new CastSpell(0, c.InstanceId)) == null)), Is.EqualTo("False,True,True"));
        }

        [Test]
        public void MerfolkTricksterLetsTheTriggerHappen()
        {
            var game = new TestGame().Main();
            var sleeper = game.Put(1, Creature(2, 2, "Flying\nWhenever this creature becomes tapped, you gain 1 life."));
            game.Resolve(0, Real("Merfolk Trickster"), "UU");
            Finish(game, "Creature");
            Assert.That((game.Player(1).Life, sleeper.IsTapped, sleeper.HasKeyword(Keyword.Flying)), Is.EqualTo((41, true, false)));
        }

        [TestCase("*", "*", "This creature's power and toughness are each equal to the number of lands you control.", 0, ZoneType.Graveyard)]
        [TestCase("*", "1+*", "This creature's power is equal to the number of lands you control and its toughness is equal to that number plus 1.", 1, ZoneType.Battlefield)]
        public void MerfolkTricksterTakesTheSize(string power, string toughness, string text, int left, ZoneType zone)
        {
            var game = new TestGame().Main();
            var card = MockDecks.Card("Growth", "{4}", "Creature — Elemental", text);
            (card.Power, card.Toughness) = (power, toughness);
            for (var i = 0; i < 3; i++) game.Put(1, Forest);
            var growth = game.Put(1, card);
            Assert.That(growth.Power, Is.EqualTo(3));
            game.Resolve(0, Real("Merfolk Trickster"), "UU");
            Finish(game, "Growth");
            Assert.That(growth.Zone, Is.EqualTo(zone));
            if (zone == ZoneType.Battlefield) Assert.That((growth.Power, growth.Toughness), Is.EqualTo((0, left)));
        }

        [Test]
        public void SaradocSeesHimselfHoweverStrong()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Creatures you control get +2/+0."));
            game.Resolve(0, Real("Saradoc, Master of Buckland"), "CCCW");
            Finish(game);
            Assert.That(game.Named(0, "Halfling").Count, Is.EqualTo(1));
            game.Resolve(0, Named("Recruit", 1, 1), "G");
            Finish(game);
            Assert.That(game.Named(0, "Halfling").Count, Is.EqualTo(1), "The other one has power 3 now.");
        }

        [TestCase("Creature — Treefolk Shaman", "{4}", "CCC", true)]
        [TestCase("Creature — Treefolk Shaman", "{4}", "CC", false)]
        [TestCase("Creature — Treefolk", "{4}", "CCC", true)]
        [TestCase("Creature — Elf", "{4}", "CCC", false)]
        public void BoskBanneretHelpsOnce(string type, string cost, string mana, bool canCast)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bosk Banneret"));
            var spell = game.Put(0, MockDecks.Card("Sprout", cost, type, "", 1, 1), ZoneType.Hand);
            game.GiveMana(0, mana);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, spell.InstanceId)) == null, Is.EqualTo(canCast));
        }

        [TestCase(3, 2, 1)]
        [TestCase(2, 1, 1)]
        [TestCase(1, 0, 1)]
        public void MakeYourOwnLuckTakesWhatIsThere(int cards, int inHand, int plotted)
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
            for (var i = 0; i < cards; i++) game.PutOnTop(0, Instant("You gain 1 life."));
            EmptyHandTo(game, ZoneType.Graveyard);
            game.Resolve(0, Real("Make Your Own Luck"), "CCCGU");
            Finish(game, "Yes", "Instant", "Exile", "Plot");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Exile.Count, game.Player(0).HasLost), Is.EqualTo((inHand, plotted, false)));
        }

        private static void EmptyHandTo(TestGame game, ZoneType zone) => Effects(game).MoveCards(game.Player(0).Hand.Select(c => c.InstanceId).ToList(), zone);

        [TestCase("is countered", 2, ZoneType.Graveyard, ZoneType.Battlefield)]
        [TestCase("cannot be countered", 2, ZoneType.Battlefield, ZoneType.Battlefield)]
        [TestCase("is gone", 2, ZoneType.Exile, ZoneType.Graveyard)]
        [TestCase("is countered", 5, ZoneType.Graveyard, ZoneType.Graveyard)]
        public void CounterpointComparesWithTheSpell(string how, int cost, ZoneType spellZone, ZoneType cardZone)
        {
            var game = new TestGame().Main(1);
            var card = game.Put(0, MockDecks.Creature("Ox", "{" + cost + "}", "Ox", 4, 4), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Song", "{1}", "Enchantment", "You have no maximum hand size."), ZoneType.Graveyard);
            var spell = game.Put(1, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", (how == "cannot be countered" ? "This spell can't be countered.\n" : "") + "This creature enters with X +1/+1 counters on it.", 1, 1), ZoneType.Hand);
            game.GiveMana(1, "CCCG");
            game.Submit(new CastSpell(1, spell.InstanceId, x: 3));
            HandOver(game, 0);
            game.Cast(0, Real("Counterpoint"), "CCCUB", On(spell));
            if (how == "is gone") Effects(game).CounterAndExile(spell.InstanceId);
            Finish(game, "Ox", "Yes", "Cast");
            Assert.That((spell.Zone, card.Zone), Is.EqualTo((spellZone, cardZone)));
        }

        [Test]
        public void HissingIguanarSeesOthersDieWithIt()
        {
            var game = new TestGame().Main();
            var (lizard, bear) = (game.Put(0, Real("Hissing Iguanar")), game.Put(1, Bear));
            Effects(game).Destroy(new[] { lizard.InstanceId, bear.InstanceId });
            Finish(game, "P2", "Yes");
            Assert.That(game.Player(2).Life, Is.EqualTo(39));
        }

        [Test]
        public void TitansNestPaysForXSomewhereElse()
        {
            var game = new TestGame().Main();
            var nest = game.Put(0, Real("Titans' Nest"));
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Submit(new TapForMana(0, nest.InstanceId, 0));
            AnswerAll(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            game.GiveMana(0, "G");
            var (hydra, elf, robot) = (game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1), ZoneType.Hand), game.Put(0, MockDecks.Creature("Elf", "{1}{G}", "Elf", 1, 1), ZoneType.Hand), game.Put(0, Artifact("Robot", 2), ZoneType.Hand));
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, elf.InstanceId)), Is.Null);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, robot.InstanceId)), Is.Not.Null, "It has no color.");
            Assert.That(game.Engine.SubmitAction(new CastSpell(0, hydra.InstanceId, x: 1)).IsAccepted, Is.False, "It has {X} in its mana cost.");
        }

        [Test]
        public void TayamTakesAnyCountersAndFindsAMilledCard()
        {
            var game = new TestGame().Main();
            var tayam = game.Put(0, Real("Tayam, Luminous Enigma"));
            var bear = game.Resolve(0, Bear, "CG");
            Assert.That(bear.GetCounters("vigilance"), Is.EqualTo(1));
            Effects(game).AddCounters(tayam.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "CCC");
            Assert.That(CanUse(game, tayam), Is.False);
            Effects(game).AddCounters(bear.InstanceId, "-1/-1", 1);
            var ox = game.PutOnTop(0, MockDecks.Creature("Ox", "{2}", "Ox", 4, 4));
            game.Use(0, tayam, "Mill three");
            Finish(game, "Ox");
            Assert.That((ox.Zone, ox.GetCounters("vigilance"), bear.GetCounters("vigilance"), Counters(tayam), game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Battlefield, 1, 0, 0, 2)));
        }

        [TestCase(1, 3, 0)]
        [TestCase(2, 4, 1)]
        public void JorKadeenLooksOnce(int equipped, int power, int cards)
        {
            var game = new TestGame().Main();
            var jor = game.Put(0, Real("Jor Kadeen, First Goldwarden"));
            var swords = new System.Collections.Generic.List<CardInstance>();
            for (var i = 0; i < equipped; i++)
            {
                swords.Add(game.Put(0, Equipment("Equip {1}")));
                Effects(game).Attach(swords[i].InstanceId, game.Put(0, Bear).InstanceId);
            }
            var hand = game.Player(0).Hand.Count;
            game.Attack((jor, At(1)));
            Finish(game);
            Assert.That((jor.Power, game.Player(0).Hand.Count - hand), Is.EqualTo((power, cards)));
            Effects(game).Destroy(swords.Select(s => s.InstanceId).ToList());
            Assert.That(jor.Power, Is.EqualTo(power));
        }

        [Test]
        public void EsperRamuhCountsAsTheChapterResolves()
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 1, 9));
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Put(0, Artifact("Rock"), ZoneType.Graveyard);
            game.Resolve(0, Real("Summon: Esper Ramuh"), "CCRR");
            Answer(game, "Ox");
            game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            Finish(game);
            Assert.That(ox.DamageMarked, Is.EqualTo(2));
        }

        [Test]
        public void WolfcallersHowlCountsHandsThen()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Wolfcaller's Howl"));
            EmptyHand(game, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            EmptyHand(game, 2);
            Finish(game);
            Assert.That(game.Named(0, "Wolf").Count, Is.EqualTo(1));
        }

        [TestCase("both there", 1, 0)]
        [TestCase("mine is gone", null, 1)]
        [TestCase("theirs is mine", 0, 0)]
        public void ChromeshellCrabNeedsBoth(string how, int? mineIsWith, int theirsIsWith)
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Ox", 1, 1)), game.Put(1, Named("Cat", 1, 1)));
            var crab = game.Put(0, Real("Chromeshell Crab"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, crab.InstanceId, faceIndex: crab.PlayableFaces.Last()));
            game.PassAround();
            game.GiveMana(0, "CCCCU");
            game.Use(0, crab, "face up");
            Answer(game, "Ox", "Cat");
            Assert.That((game.State.Stack.Count, game.State.Stack[0].Targets.Count), Is.EqualTo((1, 2)));
            if (how == "mine is gone") Effects(game).MoveCard(mine.InstanceId, ZoneType.Exile);
            if (how == "theirs is mine") Take(game, 0, theirs);
            Finish(game, "Yes", "Exchange");
            Assert.That((mine.Zone == ZoneType.Battlefield ? mine.ControllerId : (int?)null, theirs.ControllerId), Is.EqualTo((mineIsWith, theirsIsWith)));
            if (how == "both there") Assert.That(theirs.SummoningSickness, Is.True);
        }

        [Test]
        public void NephaliaAcademyComesBeforeMadness()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Nephalia Academy"));
            game.Put(0, Enchantment("Whenever you discard a card, you gain 1 life."));
            EmptyHand(game, 0);
            var card = game.Put(0, MockDecks.Card("Fit", "{4}", "Instant", "You gain 5 life.\nMadness {0}"), ZoneType.Hand);
            game.Resolve(1, Sorcery("Target player discards a card."), "G", At(0));
            Finish(game, "top", "Top", "Nephalia");
            Assert.That((card.Zone, game.Player(0).Library[0], game.Player(0).Life), Is.EqualTo((ZoneType.Library, card, 41)));
        }

        [TestCase("{G}{W}", true)]
        [TestCase("{2}{G}", false)]
        [TestCase("{2}", false)]
        public void DragonArchWantsTwoColors(string cost, bool enters)
        {
            var game = new TestGame().Main();
            var arch = game.Put(0, Real("Dragon Arch"));
            EmptyHand(game, 0);
            var beast = game.Put(0, MockDecks.Creature("Chimera", cost, "Chimera", 3, 3), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Use(0, arch, "multicolored");
            Finish(game, "Yes", "Chimera");
            Assert.That(beast.Zone == ZoneType.Battlefield, Is.EqualTo(enters));
        }

        [Test]
        public void GhoulsNightOutBringsThemTogether()
        {
            var game = new TestGame().Main();
            // Each of them sees the others enter, also the ones that come from other graveyards.
            var ghouls = Enumerable.Range(0, 4).Select(i => game.Put(i, MockDecks.Card("Ghoul " + i, "{1}", "Creature — Human", "Whenever another creature enters, you gain 1 life.", 1, 1), ZoneType.Graveyard)).ToList();
            game.Resolve(0, Real("Ghouls' Night Out"), "CCCBB");
            Finish(game);
            Assert.That((game.Player(0).Life, ghouls.All(g => g.ControllerId == 0 && g.HasKeyword("Decayed") && g.Effective.HasType("Zombie") && g.Effective.HasType("Human"))), Is.EqualTo((52, true)));
        }

        [Test]
        public void DecayStaysWithTheAttack()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Ghouls' Night Out"), "CCCBB");
            Finish(game);
            bear.SummoningSickness = false;
            game.Attack((bear, At(1)));
            game.Resolve(0, Instant("Target creature loses all abilities until end of turn."), "G", On(bear));
            Assert.That(bear.HasKeyword("Decayed"), Is.False);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void AnowonMillsForRoguesOnly()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anowon, the Ruin Thief"));
            var (one, two, bear) = (game.Put(0, Named("Thief", 1, 1, "Rogue")), game.Put(0, Named("Cutpurse", 1, 1, "Rogue")), game.Put(0, Named("Ox", 5, 5)));
            game.PutOnTop(1, Bear);
            game.PutOnTop(1, Bear);
            var hand = game.Player(0).Hand.Count;
            AttackUntilBlocks(game, (one, At(1)), (two, At(2)), (bear, At(1)));
            while (game.State.Step != TurnStep.CombatDamage) game.Pass();
            Finish(game);
            Assert.That((game.Player(1).Graveyard.Count, game.Player(2).Graveyard.Count, game.Player(0).Hand.Count - hand), Is.EqualTo((2, 2, 1)));
        }

        [TestCase("Artifact Creature — Golem", 1)]
        [TestCase("Enchantment", 1)]
        [TestCase("Artifact — Vehicle", 1)]
        public void ExcavaMakesSpirits(string type, int power)
        {
            var game = new TestGame().Main();
            var excava = game.Put(0, Real("Excava, the Risen Past"));
            var card = game.Put(0, MockDecks.Card("Relic", "{2}", type, type.Contains("Vehicle") ? "Crew 1" : "", type == "Enchantment" ? (int?)null : 4, type == "Enchantment" ? (int?)null : 4), ZoneType.Graveyard);
            game.Attack((excava, At(1)));
            Finish(game, "Relic");
            Assert.That((card.Zone, card.Power, card.Toughness, card.HasKeyword(Keyword.Flying), card.Effective.HasType("Spirit"), card.GetCounters("finality")), Is.EqualTo((ZoneType.Battlefield, power, power, true, true, 1)));
            if (!type.Contains("Vehicle")) return;
            game.Put(0, Bear);
            game.Use(0, card, "Crew");
            Finish(game);
            Assert.That((card.Power, card.IsCreature), Is.EqualTo((1, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((card.Power, card.IsCreature), Is.EqualTo((1, true)));
        }

        [Test]
        public void ExcavasEquipmentCannotBeAttached()
        {
            var game = new TestGame().Main();
            var excava = game.Put(0, Real("Excava, the Risen Past"));
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}"), ZoneType.Graveyard);
            game.Attack((excava, At(1)));
            Finish(game, "Equipment");
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((sword.IsCreature, sword.Power), Is.EqualTo((true, 1)));
            game.GiveMana(0, "C");
            game.Use(0, sword, "Equip", On(excava));
            Finish(game);
            Assert.That((sword.AttachedToId, excava.Power), Is.EqualTo(((int?)null, 3)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BrotherhoodOutcastsAuraFindsAHost(bool hasHost)
        {
            var game = new TestGame().Main();
            var theirs = hasHost ? game.Put(1, MockDecks.Card("Idol", "{1}", "Artifact", "Hexproof")) : null;
            var aura = game.Put(0, Aura("Enchant artifact\nEnchanted artifact has flying."), ZoneType.Graveyard);
            game.Resolve(0, Real("Brotherhood Outcast"), "CCW");
            Finish(game, "Return");
            Assert.That((aura.Zone, aura.AttachedToId), Is.EqualTo(hasHost ? (ZoneType.Battlefield, (int?)theirs.InstanceId) : (ZoneType.Graveyard, (int?)null)));
        }

        [TestCase("sacrifice", ZoneType.Graveyard)]
        [TestCase("destroy", ZoneType.Battlefield)]
        public void AShieldDoesNotStopASacrifice(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Brotherhood Outcast"), "CCW");
            Finish(game, "shield", "Bear");
            Assert.That(bear.GetCounters("shield"), Is.EqualTo(1));
            if (how == "sacrifice") game.Resolve(0, Instant("Target player sacrifices a creature of their choice."), "G", At(1));
            else game.Resolve(0, Instant("Destroy all creatures you don't control. They can't be regenerated."), "G");
            Finish(game);
            Assert.That((bear.Zone, bear.GetCounters("shield")), Is.EqualTo((zone, 0)));
        }

        [Test]
        public void WarchiefGiantRemembersWhomItAttacked()
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Real("Warchief Giant"));
            var walker = game.Put(1, MockDecks.Card("Walker", "{1}", "Planeswalker — Jace", "+1: You gain 1 life.", loyalty: 3));
            game.Attack((giant, On(walker)));
            Finish(game, "Yes");
            Assert.That(string.Join(",", game.State.Combat.Attackers.Where(a => a.CardId != giant.InstanceId).Select(a => a.DefendingPlayerId).OrderBy(id => id)), Is.EqualTo("2,3"));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.State.Battlefield.Count(c => c.IsToken), game.Player(2).Life, game.Player(3).Life, giant.Zone), Is.EqualTo((0, 35, 35, ZoneType.Battlefield)));
        }

        [Test]
        public void CurseOfEchoesCopiesForEverybodyElse()
        {
            var game = new TestGame().Main(1);
            var curse = game.Put(0, Real("Curse of Echoes"));
            Effects(game).AttachToPlayer(curse.InstanceId, 1);
            game.Put(2, Enchantment("Whenever you cast an instant or sorcery spell, you gain 10 life."));
            game.Cast(1, Instant("Target player loses 3 life."), "G", At(0));
            game.PassAround();
            Finish(game, "Yes", "Copy", "Keep");
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("28,40,40,40"));
        }

        [Test]
        public void CurseOfEchoesAsksInTurnOrder()
        {
            var game = new TestGame().Main(2);
            var curse = game.Put(0, Real("Curse of Echoes"));
            Effects(game).AttachToPlayer(curse.InstanceId, 1);
            HandOver(game, 1);
            game.Cast(1, Instant("Target player loses 3 life."), "G", At(0));
            game.PassAround();
            var asked = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                if (!asked.Contains(game.State.PendingChoice.PlayerId)) asked.Add(game.State.PendingChoice.PlayerId);
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Yes") || o.Contains("Copy") || o.Contains("Keep"))));
            }
            Assert.That((string.Join(",", asked), string.Join(",", game.State.Stack.Select(i => i.ControllerId))), Is.EqualTo(("2,3,0", "1,2,3,0")));
        }

        [Test]
        public void DropkickBombersGoblinIsSacrificedAfterItsDamage()
        {
            var game = new TestGame().Main();
            var (bomber, goblin) = (game.Put(0, Real("Dropkick Bomber")), game.Put(0, Named("Goblin", 1, 1, "Goblin")));
            game.GiveMana(0, "R");
            game.Use(0, bomber, "another target Goblin", On(goblin));
            Finish(game);
            Assert.That((goblin.HasKeyword(Keyword.Flying), goblin.Power), Is.EqualTo((true, 2)));
            game.Fight(goblin, At(1));
            game.PassAround();
            Finish(game);
            Assert.That((game.Player(1).Life, goblin.Zone), Is.EqualTo((38, ZoneType.Graveyard)));
        }

        [Test]
        public void TheEleventhDoctorsTargetMayGrow()
        {
            var game = new TestGame().Main();
            var (doctor, bear, wall) = (game.Put(0, Real("The Eleventh Doctor")), game.Put(0, Bear), game.Put(1, Bear));
            game.GiveMana(0, "CC");
            game.Use(0, doctor, "can't be blocked", On(bear));
            Finish(game);
            Shift(game, bear, 5);
            AttackUntilBlocks(game, (bear, At(1)));
            Assert.That(CanBlock(game, wall, bear), Is.False);
        }

        [Test]
        public void TheEleventhDoctorSuspendsACard()
        {
            var game = new TestGame().Main();
            var doctor = game.Put(0, Real("The Eleventh Doctor"));
            EmptyHand(game, 0);
            var song = game.Put(0, MockDecks.Card("Song", "{2}{G}", "Sorcery", "You gain 7 life."), ZoneType.Hand);
            game.Fight(doctor, At(1));
            game.PassAround();
            Finish(game, "Song", "Yes", "Exile");
            Assert.That((song.Zone, song.GetCounters("time")), Is.EqualTo((ZoneType.Exile, 3)));
            for (var i = 2; i >= 0; i--)
            {
                GoTo(game, TurnStep.Draw, 3);
                GoTo(game, TurnStep.Draw, 0);
                AnswerAll(game);
                Assert.That(song.GetCounters("time"), Is.EqualTo(i));
            }
            Finish(game, "Yes", "Cast");
            Assert.That((song.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 47)));
        }

        [Test]
        public void GaeasTouchDoesNotPlayALand()
        {
            var game = new TestGame().Main();
            var touch = game.Put(0, Real("Gaea's Touch"));
            game.Put(0, Enchantment("Whenever you play a land, you gain 5 life.\nWhenever a land you control enters, you gain 1 life."));
            EmptyHand(game, 0);
            var forests = new[] { game.Put(0, Forest, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand) };
            game.Use(0, touch, "basic Forest");
            Finish(game, "Yes", "Forest");
            Assert.That((game.Player(0).Life, CanUse(game, touch)), Is.EqualTo((41, false)));
            var left = forests.Single(f => f.Zone == ZoneType.Hand);
            Assert.That(ActionRules.GetError(game.State, new PlayLand(0, left.InstanceId)), Is.Null);
        }

        [Test]
        public void WickUsesTheLastPowerOfTheSnail()
        {
            var game = new TestGame().Main();
            var wick = game.Resolve(0, Real("Wick, the Whorled Mind"), "CCCB");
            Finish(game);
            var snail = game.Named(0, "Snail").Single();
            game.Resolve(0, Named("Mouse", 1, 1, "Rat"), "G");
            Finish(game);
            Assert.That((game.Named(0, "Snail").Count, snail.Power), Is.EqualTo((1, 2)));
            game.Put(0, Enchantment("Snails you control get +1/+1."));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "UBR");
            game.Use(0, wick, "Sacrifice a Snail");
            Finish(game);
            Assert.That((string.Join(",", game.State.Players.Select(p => p.Life)), game.Player(0).Hand.Count - hand), Is.EqualTo(("40,37,37,37", 3)));
        }

        [TestCase("pirate stays", 1)]
        [TestCase("pirate is gone", 0)]
        [TestCase("no pirate", 0)]
        [TestCase("token pirate", 0)]
        public void FathomFleetCaptainPaysOnce(string how, int tokens)
        {
            var game = new TestGame().Main();
            var captain = game.Put(0, Real("Fathom Fleet Captain"));
            var mate = how.StartsWith("pirate") ? game.Put(0, Named("Mate", 1, 1, "Pirate")) : null;
            if (how == "token pirate") Effects(game).CreateTokens(0, MockDecks.Card("Parrot", "", "Token Creature — Bird Pirate", "", 1, 1), 1, false);
            for (var i = 0; i < 6; i++) game.Put(0, Forest);
            game.Attack((captain, At(1)));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(mate == null ? 0 : 1));
            if (how == "pirate is gone") Effects(game).MoveCard(mate.InstanceId, ZoneType.Hand);
            Finish(game, "Yes", "Pay");
            Assert.That((game.Named(0, "Pirate").Count, game.State.Battlefield.Count(c => c.Name == "Forest" && c.IsTapped)), Is.EqualTo((tokens, 2 * tokens)));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void MarkOfMutinyLeavesItsCounter(int owner)
        {
            var game = new TestGame().Main();
            var bear = game.Put(owner, Bear);
            game.Resolve(0, Real("Mark of Mutiny"), "CCR", On(bear));
            Assert.That((bear.ControllerId, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((0, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((bear.ControllerId, Counters(bear), bear.HasKeyword(Keyword.Haste)), Is.EqualTo((owner, 1, false)));
        }

        [TestCase(true, 2)]
        [TestCase(false, 3)]
        public void LocthwainLancerSeesTheOthers(bool isTokenItself, int cards)
        {
            var game = new TestGame().Main();
            var lancer = game.Put(0, Real("Locthwain Lancer"));
            if (isTokenItself)
            {
                game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(lancer));
                Finish(game);
                Effects(game).MoveCard(lancer.InstanceId, ZoneType.Exile);
                lancer = game.State.Battlefield.Single(c => c.IsToken);
            }
            var knights = new[] { game.Put(0, Named("Squire", 1, 1, "Knight")), game.Put(0, Named("Page", 1, 1, "Knight")), game.Put(1, Named("Rival", 1, 1, "Knight")), game.Put(0, Bear) };
            var hand = game.Player(0).Hand.Count;
            Effects(game).Destroy(knights.Select(k => k.InstanceId).Append(lancer.InstanceId).ToList());
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(3).Life), Is.EqualTo((cards, 40 - cards)));
        }

        [Test]
        public void ProsshsKoboldsComeFirst()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Prossh, Skyraider of Kher"), "CCCBRG");
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((game.Named(0, "Kobolds of Kher Keep").Count, game.State.Stack.Count), Is.EqualTo((6, 1)));
            Finish(game);
            var second = game.Put(1, Real("Prossh, Skyraider of Kher"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Put target creature card from a graveyard onto the battlefield under your control."), "G", On(second));
            Finish(game);
            Assert.That(game.Named(0, "Kobolds of Kher Keep").Count, Is.EqualTo(6));
        }

        [Test]
        public void ProsshsTaxGivesMoreKobolds()
        {
            var game = new TestGame().Main();
            var prossh = game.Put(0, Real("Prossh, Skyraider of Kher"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "CCCBRG");
            game.Submit(new CastSpell(0, prossh.InstanceId));
            Finish(game);
            Effects(game).MoveCard(prossh.InstanceId, ZoneType.Command);
            game.GiveMana(0, "CCCCCBRG");
            game.Submit(new CastSpell(0, prossh.InstanceId));
            Finish(game);
            Assert.That(game.Named(0, "Kobolds of Kher Keep").Count, Is.EqualTo(14));
        }

        [TestCase(1, true)]
        [TestCase(2, false)]
        [TestCase(3, true)]
        public void VoidWinnowerCountsX(int x, bool isAllowed)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Void Winnower"));
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 0, 0), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, hydra.InstanceId)), Is.Null);
            game.Engine.SubmitAction(new CastSpell(0, hydra.InstanceId));
            Assert.That(game.Options.Any(o => o.Contains("X = " + x) || o == x.ToString()), Is.EqualTo(isAllowed), string.Join("|", game.Options));
        }

        [TestCase(1, true)]
        [TestCase(2, false)]
        public void LurrusCountsX(int x, bool isAllowed)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lurrus of the Dream-Den"));
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1), ZoneType.Graveyard);
            game.GiveMana(0, "CCCG");
            Assert.That(game.Engine.SubmitAction(new CastSpell(0, hydra.InstanceId, x: x)).IsAccepted, Is.EqualTo(isAllowed));
        }

        [TestCase(2, false)]
        [TestCase(3, true)]
        public void GlarbCountsX(int x, bool isAllowed)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Glarb, Calamity's Augur"));
            var hydra = game.PutOnTop(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1));
            game.GiveMana(0, "CCCG");
            Assert.That(game.Engine.SubmitAction(new CastSpell(0, hydra.InstanceId, x: x)).IsAccepted, Is.EqualTo(isAllowed));
            if (!isAllowed) Assert.That(ActionRules.GetError(game.State, new CastSpell(0, hydra.InstanceId)), Is.Null, "With a larger X.");
        }

        [TestCase(1, true)]
        [TestCase(2, false)]
        public void LaviniaCountsX(int x, bool isAllowed)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Lavinia, Azorius Renegade"));
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}{R}", "Sorcery", "You gain X life."), ZoneType.Hand);
            game.GiveMana(0, "CCCRR");
            Assert.That(game.Engine.SubmitAction(new CastSpell(0, blaze.InstanceId, x: x)).IsAccepted, Is.EqualTo(isAllowed));
        }

        // ---------------------------------------------------------------- Places 10,086 to 10,190

        [Test]
        public void OxOfAgonasDrawsWithoutDiscarding()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Resolve(0, Real("Ox of Agonas"), "CCCRR");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((3, 0)));
        }

        [Test]
        public void OxOfAgonasEscapesWithACounter()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Real("Ox of Agonas"), ZoneType.Graveyard);
            for (var i = 0; i < 8; i++) game.Put(0, Bear, ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "RR");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == ox.InstanceId));
            Finish(game);
            Assert.That((ox.Zone, Counters(ox), game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Battlefield, 1, 3, hand, 8)));
        }

        [Test]
        public void LetTheGalaxyBurnSparesTheNewOnes()
        {
            var game = new TestGame().Main();
            var old = game.Put(1, Named("Ox", 4, 4));
            game.PutOnTop(0, Instant("You gain 1 life."));
            var newest = game.Resolve(0, Named("Dog", 1, 1), "G");
            var spell = game.Put(0, Real("Let the Galaxy Burn"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCCR");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            Finish(game, "Yes", "Cast");
            Assert.That((old.Zone, newest.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 41)));
        }

        [Test]
        public void MoonbladeShinobiIsTooLateAfterTheDamage()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var ninja = game.Put(0, Real("Moonblade Shinobi"), ZoneType.Hand);
            game.Fight(bear, At(1));
            game.PassAround();
            Assert.That((game.State.Step, game.Player(1).Life), Is.EqualTo((TurnStep.CombatDamage, 38)));
            game.GiveMana(0, "CCU");
            game.Use(0, ninja, "Ninjutsu");
            Finish(game, "Bear");
            Assert.That((ninja.Zone, bear.Zone, IsAttacking(game, ninja), game.State.Combat.Attackers.Single().Target.PlayerId), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, true, (int?)1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((38, 0)));
        }

        [Test]
        public void MoonbladeShinobiHasToBeInTheHand()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var ninja = game.Put(0, Real("Moonblade Shinobi"), ZoneType.Hand);
            game.Fight(bear, At(1));
            game.GiveMana(0, "CCU");
            game.Use(0, ninja, "Ninjutsu");
            Answer(game, "Bear");
            Assert.That((game.State.Stack.Count, ninja.Zone, bear.Zone), Is.EqualTo((1, ZoneType.Hand, ZoneType.Hand)));
            Effects(game).MoveCard(ninja.InstanceId, ZoneType.Library);
            Finish(game);
            Assert.That(ninja.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void ChampionOfTheFlameDiesWithoutItsSword()
        {
            var game = new TestGame().Main();
            var (champion, sword) = (game.Put(0, Real("Champion of the Flame")), game.Put(0, Equipment("Equip {1}")));
            Effects(game).Attach(sword.InstanceId, champion.InstanceId);
            Assert.That((champion.Power, champion.Toughness), Is.EqualTo((3, 3)));
            game.Resolve(0, Instant("This spell deals 2 damage to target creature."), "G", On(champion));
            Assert.That(champion.Zone, Is.EqualTo(ZoneType.Battlefield));
            Effects(game).Attach(sword.InstanceId, game.Put(0, Bear).InstanceId);
            game.Notice();
            Assert.That(champion.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase("Creature", true)]
        [TestCase("Artifact Creature", true)]
        [TestCase("Instant", false)]
        public void GarnaReturnsCreaturesOfThisTurn(string type, bool returns)
        {
            var game = new TestGame().Main();
            var old = game.Put(0, Bear, ZoneType.Graveyard);
            var card = game.Put(0, MockDecks.Card("Thing", "{1}", type, "", type == "Instant" ? (int?)null : 1, type == "Instant" ? (int?)null : 1), ZoneType.Hand);
            game.Main(1);
            HandOver(game, 0);
            Effects(game).MoveCard(card.InstanceId, ZoneType.Graveyard);
            var garna = game.Resolve(0, Real("Garna, the Bloodflame"), "CCCBR");
            Effects(game).Destroy(new[] { garna.InstanceId });
            Finish(game);
            Assert.That((old.Zone, card.Zone, garna.Zone), Is.EqualTo((ZoneType.Graveyard, returns ? ZoneType.Hand : ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void RunechantersPikeKeepsCounting()
        {
            var game = new TestGame().Main();
            var (bear, pike) = (game.Put(0, Bear), game.Put(0, Real("Runechanter's Pike")));
            Effects(game).Attach(pike.InstanceId, bear.InstanceId);
            Assert.That((bear.Power, bear.HasKeyword("First strike")), Is.EqualTo((2, true)));
            var song = game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard);
            game.Put(1, Sorcery("You gain 1 life."), ZoneType.Graveyard);
            Assert.That(bear.Power, Is.EqualTo(4));
            Effects(game).MoveCard(song.InstanceId, ZoneType.Exile);
            Assert.That(bear.Power, Is.EqualTo(3));
        }

        [TestCase("all there", 10, 4)]
        [TestCase("one is gone", 10, 3)]
        [TestCase("all are gone", 10, 0)]
        [TestCase("no targets", 10, 1)]
        [TestCase("indestructible", 10, 1)]
        [TestCase("all there", 9, 0)]
        public void FinaleOfEternityReturnsWhatDied(string how, int x, int back)
        {
            var game = new TestGame().Main();
            var old = game.Put(0, Bear, ZoneType.Graveyard);
            var own = Enumerable.Range(0, 3).Select(_ => game.Put(0, how == "indestructible" ? Creature(2, 2, "Indestructible") : Named("Ox", 4, 4))).ToList();
            var spell = game.Put(0, Real("Finale of Eternity"), ZoneType.Hand);
            game.GiveMana(0, new string('C', x) + "BB");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: how == "no targets" ? null : own.Select(o => On(o)).ToArray(), x: x));
            if (how == "no targets") Answer(game, "No target");
            if (how == "one is gone") Effects(game).MoveCard(own[0].InstanceId, ZoneType.Exile);
            if (how == "all are gone") Effects(game).MoveCards(own.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            Finish(game);
            var returned = own.Append(old).Count(c => c.Zone == ZoneType.Battlefield) - (how == "indestructible" || how == "no targets" ? 3 : 0);
            Assert.That(returned, Is.EqualTo(back));
        }

        [Test]
        public void CyanGrowsOnceForAll()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 4; i++) game.Put(0, Bear, ZoneType.Graveyard);
            var cyan = game.Resolve(0, Real("Cyan, Vengeful Samurai"), "CCW");
            Assert.That(cyan.Zone, Is.EqualTo(ZoneType.Battlefield), "Four less.");
            game.Resolve(0, Instant("Exile two target creature cards from your graveyard."), "G", On(game.Player(0).Graveyard[0]), On(game.Player(0).Graveyard[1]));
            Finish(game);
            Assert.That(Counters(cyan), Is.EqualTo(1));
            HandOver(game, 1);
            game.Resolve(1, Instant("Exile target creature card from a graveyard."), "G", On(game.Player(0).Graveyard.First(c => c.Name == "Bear")));
            Finish(game);
            Assert.That(Counters(cyan), Is.EqualTo(2), "Whoever takes them.");
        }

        [TestCase(0, 0)]
        [TestCase(2, 2)]
        public void GlissasRetrieverCountsPoisonedOpponents(int poisoned, int cards)
        {
            var game = new TestGame().Main();
            var retriever = game.Put(0, Real("Glissa's Retriever"));
            for (var i = 0; i < 4; i++) game.Put(0, Bear, ZoneType.Graveyard);
            for (var i = 1; i <= poisoned; i++) Effects(game).AddPoison(i, 3);
            Effects(game).AddPoison(3, 2);
            var hand = game.Player(0).Hand.Count;
            Effects(game).Destroy(new[] { retriever.InstanceId });
            Finish(game, "Bear");
            Assert.That((retriever.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Exile, cards)));
        }

        [TestCase("both", 38)]
        [TestCase("creature is gone", 40)]
        [TestCase("player has hexproof", 40)]
        public void GraviticPunchNeedsBoth(string how, int life)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Gravitic Punch"), "CCCR", On(bear), At(1));
            if (how == "creature is gone") Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
            if (how == "player has hexproof") game.Put(1, Enchantment("You have hexproof."));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [TestCase(1, 0)]
        [TestCase(3, 1)]
        public void FuryCharmTakesWhatThereIs(int time, int left)
        {
            var game = new TestGame().Main();
            var rock = game.Put(1, Artifact("Rock"));
            Effects(game).AddCounters(rock.InstanceId, "time", time);
            var charm = game.Put(0, Real("Fury Charm"), ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.Submit(new CastSpell(0, charm.InstanceId, targets: new[] { On(rock) }, modes: new[] { 2 }));
            Finish(game);
            Assert.That((rock.GetCounters("time"), rock.Zone), Is.EqualTo((left, ZoneType.Battlefield)));
        }

        [TestCase(3, 35, 45)]
        [TestCase(-5, 40, 40)]
        public void UkkimaUsesItsLastPower(int change, int theirs, int mine)
        {
            var game = new TestGame().Main();
            var ukkima = game.Put(0, Real("Ukkima, Stalking Shadow"));
            Shift(game, ukkima, change);
            Effects(game).MoveCard(ukkima.InstanceId, ZoneType.Hand);
            Finish(game, "P1");
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((theirs, mine)));
        }

        [Test]
        public void UkkimasTargetMayBecomeIllegal()
        {
            var game = new TestGame().Main();
            var ukkima = game.Put(0, Real("Ukkima, Stalking Shadow"));
            Effects(game).MoveCard(ukkima.InstanceId, ZoneType.Hand);
            game.Notice();
            Answer(game, "P1");
            game.Put(1, Enchantment("You have hexproof."));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((40, 40)));
        }

        [TestCase("grows", 39, 2)]
        [TestCase("is gone", 39, 2)]
        [TestCase("is strong", 40, 3)]
        public void CavalcadeOfCalamityLooksOnce(string how, int life, int loyalty)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Cavalcade of Calamity"));
            var (goblin, walker) = (game.Put(0, Named("Goblin", 1, 1)), game.Put(1, MockDecks.Card("Walker", "{1}", "Planeswalker — Jace", "+1: You gain 1 life.", loyalty: 3)));
            var other = game.Put(0, Named("Rat", 0, 1));
            if (how == "is strong") foreach (var card in new[] { goblin, other }) Shift(game, card, 5);
            game.Attack((goblin, At(1)), (other, On(walker)));
            game.Notice();
            Answer(game);
            if (how == "grows") Effects(game).AddCounters(goblin.InstanceId, CounterType.PlusOnePlusOne, 1);
            if (how == "is gone") Effects(game).MoveCard(goblin.InstanceId, ZoneType.Hand);
            while (game.State.Stack.Count > 0) game.PassAround();
            Assert.That((game.Player(1).Life, walker.GetCounters(CounterType.Loyalty)), Is.EqualTo((life, loyalty)));
        }

        [TestCase("damage", ZoneType.Graveyard)]
        [TestCase("deathtouch", ZoneType.Battlefield)]
        public void BondsOfMortalityLetDamageCatchUp(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var bonds = game.Put(0, Real("Bonds of Mortality"));
            var golem = game.Put(1, Creature(5, 5, "Hexproof\nIndestructible"));
            var snake = game.Put(0, how == "deathtouch" ? Creature(1, 1, "Deathtouch\n{T}: This creature deals 1 damage to each creature you don't control.") : Creature(1, 1, "{T}: This creature deals 5 damage to each creature you don't control."));
            game.Use(0, snake, "deals");
            Finish(game);
            Assert.That(golem.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "G");
            game.Use(0, bonds, "lose hexproof");
            Finish(game);
            Assert.That(golem.Zone, Is.EqualTo(zone));
            if (zone == ZoneType.Graveyard) return;
            Assert.That((golem.HasKeyword("Hexproof"), golem.HasKeyword(Keyword.Indestructible)), Is.EqualTo((false, false)));
            HandOver(game, 1);
            game.Resolve(1, Instant("Target creature gains hexproof and indestructible until end of turn."), "G", On(golem));
            Assert.That((golem.HasKeyword("Hexproof"), golem.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, true)));
        }

        [TestCase(0, 0, 1)]
        [TestCase(0, 1, 1)]
        [TestCase(1, 0, 0)]
        public void WeRideAtDawnKnowsYourCommander(int owner, int controller, int tokens)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("We Ride at Dawn"));
            var hero = game.Put(owner, MockDecks.Card("Hero", "{4}", "Legendary Creature — Human", "", 4, 4), isCommander: true);
            if (owner != controller) Take(game, controller, hero);
            if (controller != 0) game.Main(controller);
            hero.SummoningSickness = false;
            game.Attack((hero, At(2)));
            Finish(game);
            Assert.That(game.Named(0, "Mercenary").Count, Is.EqualTo(tokens));
        }

        [Test]
        public void WeRideAtDawnLetsNewCreaturesHelp()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("We Ride at Dawn"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear)).ToList();
            foreach (var bear in bears) bear.SummoningSickness = true;
            var hero = game.Put(0, MockDecks.Card("Hero", "{3}{W}", "Legendary Creature — Human", "", 4, 4), ZoneType.Hand);
            var other = game.Put(0, MockDecks.Card("Ox", "{3}{W}", "Creature — Ox", "", 4, 4), ZoneType.Hand);
            game.GiveMana(0, "W");
            Assert.That((ActionRules.GetError(game.State, new CastSpell(0, hero.InstanceId)) == null, ActionRules.GetError(game.State, new CastSpell(0, other.InstanceId)) == null), Is.EqualTo((true, false)));
        }

        [TestCase(5, 2)]
        [TestCase(1, 1)]
        [TestCase(0, 0)]
        public void EnigmaSphinxGoesThirdFromTheTop(int cards, int above)
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Skip(cards).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var sphinx = game.Put(0, Real("Enigma Sphinx"));
            Effects(game).Destroy(new[] { sphinx.InstanceId });
            Finish(game);
            Assert.That((sphinx.Zone, game.Player(0).Library.ToList().IndexOf(sphinx)), Is.EqualTo((ZoneType.Library, above)));
        }

        [Test]
        public void EnigmaSphinxInAnotherGraveyard()
        {
            var game = new TestGame().Main();
            var sphinx = game.Put(1, Real("Enigma Sphinx"));
            Take(game, 0, sphinx);
            Effects(game).Destroy(new[] { sphinx.InstanceId });
            Finish(game);
            Assert.That(sphinx.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(1, 1, 0)]
        [TestCase(1, 3, 1)]
        [TestCase(3, 1, 1)]
        public void CloudfinRaptorEvolves(int power, int toughness, int counters)
        {
            var game = new TestGame().Main();
            var raptor = game.Put(0, Real("Cloudfin Raptor"));
            Effects(game).AddCounters(raptor.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Named("Newt", power, toughness), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(counters));
            Finish(game);
            Assert.That(Counters(raptor), Is.EqualTo(1 + counters));
        }

        [Test]
        public void CloudfinRaptorMayCompareWithTheOtherNumber()
        {
            var game = new TestGame().Main();
            var raptor = game.Put(0, Real("Cloudfin Raptor"));
            Effects(game).AddCounters(raptor.InstanceId, CounterType.PlusOnePlusOne, 1);
            var newt = game.Resolve(0, Named("Newt", 1, 3), "G");
            game.Resolve(0, Instant("Target creature gets +2/-2 until end of turn."), "G", On(newt));
            Finish(game);
            Assert.That(Counters(raptor), Is.EqualTo(2));
        }

        [TestCase(8, "GGG")]
        [TestCase(2, "CCCCGGG")]
        public void DecimatorOfTheProvincesHelpsTheOthersOnly(int value, string mana)
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, MockDecks.Creature("Ox", "{" + value + "}", "Ox", 4, 4));
            var bear = game.Put(0, Bear);
            var boar = game.Put(0, Real("Decimator of the Provinces"), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == boar.InstanceId));
            Finish(game, "Ox");
            Assert.That((ox.Zone, boar.Zone, boar.Power, bear.Power, bear.HasKeyword(Keyword.Trample)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 7, 4, true)));
            Assert.That(game.Put(0, Bear).Power, Is.EqualTo(2));
        }

        [Test]
        public void HardenedAcademicTriggersOnce()
        {
            var game = new TestGame().Main();
            var bird = game.Put(0, Real("Hardened Academic"));
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Graveyard);
            Effects(game).MoveCards(game.Player(0).Graveyard.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Finish(game);
            Assert.That(Counters(bird), Is.EqualTo(1));
            game.Use(0, bird, "lifelink");
            Finish(game);
            Assert.That(bird.HasKeyword(Keyword.Lifelink), Is.True);
        }

        [TestCase("fights", 1)]
        [TestCase("mine is gone", 0)]
        [TestCase("theirs is gone", 0)]
        public void ArniSlaysTheTrollFightsWithBothOrNot(string how, int damage)
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Ox", 1, 9)), game.Put(1, Named("Troll", 1, 9)));
            game.Resolve(0, Real("Arni Slays the Troll"), "RG");
            Answer(game, "Ox", "Troll");
            if (how == "mine is gone") Effects(game).MoveCard(mine.InstanceId, ZoneType.Hand);
            if (how == "theirs is gone") Effects(game).MoveCard(theirs.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((mine.DamageMarked, theirs.DamageMarked), Is.EqualTo((damage, damage)));
        }

        [TestCase("no target", 1)]
        [TestCase("target", 1)]
        [TestCase("target is gone", 0)]
        public void ArnisSecondChapterNeedsItsTarget(string how, int red)
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Real("Arni Slays the Troll"));
            Finish(game);
            var ox = how == "no target" ? null : game.Put(0, Named("Ox", 1, 9));
            Effects(game).AddCounters(saga.InstanceId, "lore", 2 - saga.GetCounters("lore"));
            game.Notice();
            Answer(game, "Ox");
            if (how == "target is gone") Effects(game).MoveCard(ox.InstanceId, ZoneType.Hand);
            game.PassAround();
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(red));
            if (how == "target") Assert.That(Counters(ox), Is.EqualTo(2));
        }

        [TestCase(2, 42)]
        [TestCase(0, 40)]
        [TestCase(-3, 40)]
        public void ArnisThirdChapterGainsLife(int power, int life)
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Real("Arni Slays the Troll"));
            Finish(game);
            game.Put(0, Named("Ox", power, 9));
            Effects(game).AddCounters(saga.InstanceId, "lore", 3 - saga.GetCounters("lore"));
            Finish(game);
            Assert.That((game.Player(0).Life, saga.Zone), Is.EqualTo((life, ZoneType.Graveyard)));
        }

        [TestCase(8, "RR", true)]
        [TestCase(9, "RR", true)]
        [TestCase(7, "RR", false)]
        [TestCase(9, "R", false)]
        public void ExplosiveSingularityTapsAnyNumber(int creatures, string mana, bool canCast)
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, creatures).Select(_ => game.Put(0, Bear)).ToList();
            var spell = game.Put(0, Real("Explosive Singularity"), ZoneType.Hand);
            game.GiveMana(0, mana);
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().FirstOrDefault(a => a.CardId == spell.InstanceId);
            Assert.That(action != null, Is.EqualTo(canCast));
        }

        [TestCase(false, 1)]
        [TestCase(true, 0)]
        public void CustodiLichWantsANewMonarch(bool isMonarch, int sacrificed)
        {
            var game = new TestGame().Main();
            if (isMonarch) game.Resolve(0, Sorcery("You become the monarch."), "G");
            game.Put(1, Bear);
            game.Resolve(0, Real("Custodi Lich"), "CCCBB");
            Finish(game, "P1");
            Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo(sacrificed));
        }

        [Test]
        public void RimefireTorqueCopiesWithoutCasting()
        {
            var game = new TestGame().Main();
            var torque = game.Resolve(0, Real("Rimefire Torque"), "CU");
            Finish(game, "Beast");
            game.Put(0, Enchantment("Whenever you cast an instant or sorcery spell, you gain 1 life."));
            for (var i = 0; i < 3; i++)
            {
                game.Resolve(0, Named("Ox", 1, 1), "G");
                Finish(game);
            }
            Assert.That(torque.GetCounters("charge"), Is.EqualTo(3));
            game.Use(0, torque, "copy");
            Finish(game);
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Instant("Target player loses 3 life."), "G", At(1));
                Finish(game, "Keep", "No");
            }
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((31, 42)));
        }

        [Test]
        public void MindFuneralTakesTheWholeLibrary()
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(1).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            for (var i = 0; i < 6; i++) game.PutOnTop(1, i < 3 ? Forest : Bear);
            game.Resolve(0, Real("Mind Funeral"), "CUB", At(1));
            Finish(game);
            Assert.That((game.Player(1).Library.Count, game.Player(1).Graveyard.Count, game.Player(1).HasLost), Is.EqualTo((0, 6, false)));
        }

        [Test]
        public void FlickerMakesANewPermanent()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2, "When this creature enters, you gain 1 life.\nWhen this creature leaves the battlefield, you gain 10 life.\nWhen this creature dies, you gain 100 life."));
            Take(game, 0, bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            var aura = game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            game.Resolve(0, Real("Flicker"), "CW", On(bear));
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId, bear.Power, aura.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 1, 2, ZoneType.Graveyard, 50, 41)));
        }

        [TestCase("Creature", "CCB", true)]
        [TestCase("Artifact", "CCB", false)]
        [TestCase("Artifact", "GWB", true)]
        [TestCase("Artifact", "GGB", false)]
        public void MythosOfNethroiLooksAtTheManaThatWasSpent(string type, string mana, bool dies)
        {
            var game = new TestGame().Main();
            var thing = game.Put(1, MockDecks.Card("Thing", "{1}", type, "", type == "Creature" ? 1 : (int?)null, type == "Creature" ? 1 : (int?)null));
            game.Resolve(0, Real("Mythos of Nethroi"), mana, On(thing));
            Assert.That(thing.Zone == ZoneType.Graveyard, Is.EqualTo(dies));
        }

        [Test]
        public void ACopyOfMythosOfNethroiWasPaidWithNothing()
        {
            var game = new TestGame().Main();
            var things = new[] { game.Put(1, Artifact("One")), game.Put(1, Artifact("Two")), game.Put(1, Bear) };
            var spell = game.Cast(0, Real("Mythos of Nethroi"), "GWB", On(things[0]));
            game.Resolve(0, Instant("Copy target instant or sorcery spell. You may choose new targets for the copy."), "G", On(spell));
            Answer(game, "Two");
            Finish(game);
            Assert.That(string.Join(",", things.Select(t => t.Zone == ZoneType.Graveyard)), Is.EqualTo("True,False,False"));
        }

        [Test]
        public void MythosOfNethroiAcceptsManaOfAnyColorOnlyAsWhatItIs()
        {
            var game = new TestGame().Main();
            var thing = game.Put(1, Artifact("Thing"));
            game.Put(0, Enchantment("You may spend mana as though it were mana of any color."));
            game.Resolve(0, Real("Mythos of Nethroi"), "RRR", On(thing));
            Assert.That(thing.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SuddenEdictLetsTriggersThrough()
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("Whenever an opponent casts a spell, create a 1/1 white Soldier creature token."));
            var (bear, answer) = (game.Put(1, Bear), game.Put(1, Instant("You gain 1 life."), ZoneType.Hand));
            game.Cast(0, Real("Sudden Edict"), "CB", At(1));
            game.PassAround();
            Assert.That((game.Named(1, "Soldier").Count, game.State.Stack.Count), Is.EqualTo((1, 1)));
            game.GiveMana(1, "G");
            HandOver(game, 1);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(1, answer.InstanceId)), Is.Not.Null);
            Finish(game, "Soldier");
            Assert.That((game.Named(1, "Soldier").Count, bear.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
        }

        [TestCase("creature", 40, 1)]
        [TestCase("planeswalker", 40, 1)]
        [TestCase("both", 40, 1)]
        [TestCase("nothing", 35, 0)]
        [TestCase("cannot be sacrificed", 35, 0)]
        public void CruelRealityTakesOneOfThem(string how, int life, int gone)
        {
            var game = new TestGame().Main();
            var curse = game.Put(0, Real("Cruel Reality"));
            Effects(game).AttachToPlayer(curse.InstanceId, 1);
            if (how == "creature" || how == "both") game.Put(1, Bear);
            if (how == "planeswalker" || how == "both") game.Put(1, MockDecks.Card("Walker", "{1}", "Planeswalker — Jace", "+1: You gain 1 life.", loyalty: 3));
            if (how == "cannot be sacrificed") game.Put(1, Creature(1, 1, "This creature can't be sacrificed."));
            GoTo(game, TurnStep.Draw, 1);
            Assert.That((game.Player(1).Life, game.Player(1).Graveyard.Count), Is.EqualTo((life, gone)));
        }

        [TestCase("goes later", true)]
        [TestCase("is gone before", false)]
        public void PortableHoleHoldsIt(string how, bool isExiled)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Put(1, MockDecks.Creature("Ox", "{3}", "Ox", 4, 4));
            var hole = game.Resolve(0, Real("Portable Hole"), "W");
            if (game.State.PendingChoice != null) Assert.That(game.Options.Any(o => o.Contains("Ox")), Is.False);
            Answer(game, "Bear");
            if (!isExiled) Effects(game).MoveCard(hole.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(isExiled ? ZoneType.Exile : ZoneType.Battlefield));
            if (isExiled) Kill(game, hole);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void EbonbladeReaperHalvesNothingBelowZero()
        {
            var game = new TestGame().Main();
            var reaper = game.Put(0, Real("Ebonblade Reaper"));
            game.Put(0, Enchantment("You can't lose the game and your opponents can't win the game."));
            game.Resolve(0, Sorcery("You lose 50 life."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(-10));
            game.Fight(reaper, At(1));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(-10));
            game.PassAround();
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(19), "39 is halved to 20 less.");
        }

        [TestCase("stays", 35, true)]
        [TestCase("shrinks", 38, true)]
        [TestCase("is gone", 37, false)]
        public void PhyrexianFleshgorgersWardLooksAtItsPowerThen(string how, int life, bool dies)
        {
            var game = new TestGame().Main(1);
            var wurm = game.Put(0, Real("Phyrexian Fleshgorger"));
            var watcher = game.Put(1, Bear);
            // Another legal target keeps the spell going.
            game.Cast(1, Instant("Destroy one or two target creatures."), "G", On(wurm), On(watcher));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            if (how == "stays") Effects(game).AddCounters(wurm.InstanceId, "-2/-0", 1);
            if (how == "shrinks") Effects(game).AddCounters(wurm.InstanceId, "-1/-1", 4);
            if (how == "shrinks") Effects(game).AddCounters(wurm.InstanceId, "-1/-0", 1);
            if (how == "is gone")
            {
                Effects(game).AddCounters(wurm.InstanceId, "-1/-1", 4);
                Effects(game).MoveCard(wurm.InstanceId, ZoneType.Hand);
            }
            game.PassAround();
            Answer(game, "Yes", "Pay");
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
            Finish(game);
            Assert.That((wurm.Zone == ZoneType.Graveyard, watcher.Zone), Is.EqualTo((dies, ZoneType.Graveyard)));
        }

        [Test]
        public void SailIntoTheWestReturnsTogether()
        {
            var game = new TestGame().Main(2);
            for (var i = 0; i < 4; i++) for (var n = 0; n < 3; n++) game.Put(i, Bear, ZoneType.Graveyard);
            HandOver(game, 0);
            var spell = game.Cast(0, Real("Sail into the West"), "CCGU");
            game.PassAround();
            var (voters, choosers, hands) = (new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>(), game.State.Players.Select(p => p.Hand.Count).ToList());
            for (var i = 0; i < 40 && game.State.PendingChoice != null; i++)
            {
                var isVote = game.Options.Any(o => o.ToLowerInvariant().Contains("return")) && game.Options.Any(o => o.ToLowerInvariant().Contains("embark"));
                var player = game.State.PendingChoice.PlayerId;
                if (!(isVote ? voters : choosers).Contains(player)) (isVote ? voters : choosers).Add(player);
                if (!isVote) Assert.That(game.State.Players.All(p => p.Graveyard.Count(c => c.Name == "Bear") == 3), Is.True, "Nothing moves before all have chosen.");
                game.Choose(isVote ? game.Options.FindIndex(o => o.ToLowerInvariant().Contains("return")) : System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Bear"))));
            }
            Assert.That((string.Join(",", voters), string.Join(",", choosers)), Is.EqualTo(("0,1,2,3", "2,3,0,1")));
            Assert.That((game.State.Players.All(p => p.Hand.Count == hands[p.PlayerId] + 2), spell.Zone), Is.EqualTo((true, ZoneType.Exile)));
        }

        [Test]
        public void SailIntoTheWestLetsEverybodyDecideFirst()
        {
            var game = new TestGame().Main();
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            var spell = game.Cast(0, Real("Sail into the West"), "CCGU");
            game.PassAround();
            var asked = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 40 && game.State.PendingChoice != null; i++)
            {
                var embark = game.Options.FindIndex(o => o.ToLowerInvariant().Contains("embark"));
                if (embark < 0)
                {
                    asked.Add(game.State.PendingChoice.PlayerId);
                    Assert.That(game.State.Players.Skip(1).All(p => p.Hand.Count == hands[p.PlayerId]), Is.True, "Nobody discards before all have decided.");
                }
                game.Choose(embark >= 0 ? embark : game.State.PendingChoice.PlayerId == 2 ? game.Options.FindIndex(o => o.Contains("No") || o.Contains("Keep")) : 0);
            }
            Assert.That((string.Join(",", asked), string.Join(",", game.State.Players.Select(p => p.Hand.Count)), spell.Zone), Is.EqualTo(("0,1,2,3", "7,7," + hands[2] + ",7", ZoneType.Graveyard)));
        }

        [Test]
        public void RockyRoadsPilotKeepsItsPower()
        {
            var game = new TestGame().Main();
            var road = game.Put(0, Real("Rocky Roads"));
            game.GiveMana(0, "CR");
            game.Use(0, road, "Pilot");
            Finish(game);
            var pilot = game.Named(0, "Pilot").Single();
            var wagon = game.Put(0, MockDecks.Card("Wagon", "{2}", "Artifact — Vehicle", "Crew 3", 3, 3));
            game.Use(0, wagon, "Crew");
            Finish(game, "Pilot");
            Assert.That((wagon.IsCreature, pilot.IsTapped, pilot.Power), Is.EqualTo((true, true, 1)));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void RockyRoadsLooksForAMount(bool hasMount, bool isTapped)
        {
            var game = new TestGame().Main();
            if (hasMount) game.Put(0, Named("Horse", 1, 1, "Mount"));
            var road = game.Put(0, Real("Rocky Roads"), ZoneType.Hand);
            game.Submit(new PlayLand(0, road.InstanceId));
            Assert.That(road.IsTapped, Is.EqualTo(isTapped));
        }

        [Test]
        public void HeraldOfAmityCastsAnAuraForNothing()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var aura = game.PutOnTop(0, MockDecks.Card("Growth", "{X}{G}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +X/+X, where X is the number of lands you control."));
            var library = game.Player(0).Library.Count;
            var herald = game.Resolve(0, Real("Herald of Amity"), "CCCW");
            Finish(game, "Growth", "Yes", "Cast", "Bear");
            Assert.That((aura.Zone, aura.AttachedToId, game.Player(0).Library.Count, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Battlefield, (int?)bear.InstanceId, library - 1, 0)));
            herald.SummoningSickness = false;
            game.Attack((herald, At(1)));
            Effects(game).MoveCard(aura.InstanceId, ZoneType.Graveyard);
            Finish(game);
            Assert.That(herald.Power, Is.EqualTo(2));
        }

        [Test]
        public void TamProliferatesForEveryKindOfPlaneswalker()
        {
            var game = new TestGame().Main();
            var tam = game.Put(0, Real("Tam, the Possibility"));
            var walkers = new[] { "Jace", "Jace", "Nissa", "Chandra" }.Select((t, i) => game.Put(0, MockDecks.Card("Walker " + i, "{1}", "Planeswalker — " + t, "+1: You gain 1 life.", loyalty: 3))).ToList();
            game.Put(1, MockDecks.Card("Stranger", "{1}", "Planeswalker — Liliana", "+1: You gain 1 life.", loyalty: 3));
            game.GiveMana(0, "WUBRG");
            game.Use(0, tam, "Proliferate");
            game.PassAround();
            for (var i = 0; i < 40 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Walker 0"))));
            Assert.That((walkers[0].GetCounters(CounterType.Loyalty), game.State.Stack.Count), Is.EqualTo((6, 0)), "Jace, Nissa and Chandra.");
        }

        [Test]
        public void CavernWhispererLetsAllChooseFirst()
        {
            var game = new TestGame().Main(2);
            var host = game.Put(0, Bear);
            for (var i = 0; i < 4; i++) EmptyHand(game, i);
            for (var i = 0; i < 4; i++) for (var n = 0; n < 2; n++) game.Put(i, n == 0 ? Bear : Forest, ZoneType.Hand);
            game.Put(0, Enchantment("You may cast spells as though they had flash."));
            HandOver(game, 0);
            var beast = game.Put(0, Real("Cavern Whisperer"), ZoneType.Hand);
            game.GiveMana(0, "CCCB");
            game.Submit(new CastSpell(0, beast.InstanceId, faceIndex: beast.PlayableFaces.Last(), targets: new[] { On(host) }));
            game.PassAround();
            if (game.Options.Any(o => o.Contains("ver") || o.Contains("nder") || o.Contains("op"))) game.Choose(0);
            if (game.State.PendingChoice == null) game.PassAround();
            var asked = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++)
            {
                asked.Add(game.State.PendingChoice.PlayerId);
                Assert.That(game.State.Players.Skip(1).All(p => p.Hand.Count == 2), Is.True);
                game.Choose(0);
            }
            Assert.That((string.Join(",", asked), string.Join(",", game.State.Players.Select(p => p.Hand.Count))), Is.EqualTo(("2,3,1", "2,1,1,1")));
        }

        [TestCase("discarded", true)]
        [TestCase("milled", true)]
        [TestCase("died", false)]
        [TestCase("discarded earlier", false)]
        public void GhostOfRamirezDePietroFindsFreshCards(string how, bool isFound)
        {
            var game = new TestGame().Main(how == "discarded earlier" ? 3 : 0);
            var ghost = game.Put(0, Real("Ghost of Ramirez DePietro"));
            var card = game.PutOnTop(1, Named("Ox", 1, 1));
            if (how == "milled") game.Resolve(0, Sorcery("Target player mills a card."), "G", At(1));
            if (how.StartsWith("discarded"))
            {
                EmptyHand(game, 1);
                Effects(game).MoveCard(card.InstanceId, ZoneType.Hand);
                game.Resolve(game.State.ActivePlayerId, Sorcery("Target player discards a card."), "G", At(1));
            }
            if (how == "died")
            {
                Effects(game).MoveCard(card.InstanceId, ZoneType.Hand);
                card = game.Put(1, Named("Ox", 1, 1));
                Effects(game).Destroy(new[] { card.InstanceId });
            }
            Finish(game);
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard));
            if (how == "discarded earlier") game.Main(0);
            game.Fight(ghost, At(2));
            game.PassAround();
            Finish(game, "Ox");
            Assert.That(card.Zone, Is.EqualTo(isFound ? ZoneType.Hand : ZoneType.Graveyard));
        }

        [Test]
        public void SivrissAsksOneAfterTheOther()
        {
            var game = new TestGame().Main();
            var sivriss = game.Put(0, Real("Sivriss, Nightmare Speaker"));
            game.Put(0, Artifact("Rock"));
            foreach (var name in new[] { "C", "B", "A" }) game.PutOnTop(0, Named(name, 1, 1));
            game.Use(0, sivriss, "For each opponent");
            Answer(game, "Rock");
            game.PassAround();
            var seen = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                seen.Add(game.State.PendingChoice.PlayerId + ":" + game.Player(0).Graveyard.Last().Name);
                game.Choose(game.State.PendingChoice.PlayerId == 2 ? game.Options.FindIndex(o => o.Contains("Pay")) : game.Options.FindIndex(o => !o.Contains("Pay")));
            }
            Assert.That((string.Join(",", seen), string.Join(",", game.State.Players.Select(p => p.Life))), Is.EqualTo(("1:A,2:B,3:C", "40,40,37,40")));
            Assert.That((game.Player(0).Hand.Any(c => c.Name == "A"), game.Player(0).Hand.Any(c => c.Name == "B"), game.Player(0).Hand.Any(c => c.Name == "C")), Is.EqualTo((true, false, true)));
        }

        [TestCase("both", 45, 5, 5)]
        [TestCase("creature is gone", 45, 0, 5)]
        [TestCase("player has hexproof", 40, 5, 5)]
        [TestCase("neither", 40, 0, 0)]
        public void InspiredUltimatumNeedsOneTarget(string how, int life, int damage, int drawn)
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 1, 9));
            game.Cast(0, Real("Inspired Ultimatum"), "UURRRWW", At(2), On(ox));
            var hand = game.Player(0).Hand.Count;
            if (how == "player has hexproof" || how == "neither") game.Put(2, Enchantment("You have hexproof."));
            if (how == "creature is gone" || how == "neither") Effects(game).MoveCard(ox.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((game.Player(2).Life, ox.DamageMarked, game.Player(0).Hand.Count - hand), Is.EqualTo((life, damage, drawn)));
        }

        // ---------------------------------------------------------------- Places 10,191 to 10,290

        [TestCase(0)]
        [TestCase(1)]
        public void YavimayaDryadMayGiveTheForestToAnybody(int taker)
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Yavimaya Dryad"), "CGG");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Target));
            Assert.That(string.Join(",", game.Options.Take(4)), Is.EqualTo("P0,P1,P2,P3"));
            Finish(game, "P" + taker, "Yes", "Forest");
            var land = game.Player(taker).Battlefield.Single(c => c.Effective.HasType("Forest"));
            Assert.That((land.IsTapped, land.OwnerId, land.ControllerId), Is.EqualTo((true, 0, taker)));
            if (taker == 0) return;
            game.Submit(new Concede(1));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [TestCase(0, 0, 0)]
        [TestCase(1, 0, 1)]
        [TestCase(1, 1, 1)]
        [TestCase(0, 3, 0)]
        [TestCase(3, 0, 2)]
        public void SeasonedPyromancerDrawsTwoAnyway(int spells, int lands, int tokens)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < spells; i++) game.Put(0, Bear, ZoneType.Hand);
            for (var i = 0; i < lands; i++) game.Put(0, Forest, ZoneType.Hand);
            game.Resolve(0, Real("Seasoned Pyromancer"), "CRR");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((System.Math.Max(0, spells + lands - 2) + 2, tokens)));
        }

        [Test]
        public void MoonVigilAdherentsDieOfOldDamageWhenACreatureLeaves()
        {
            var game = new TestGame().Main();
            var (adherents, bear) = (game.Put(0, Real("Moon-Vigil Adherents")), game.Put(0, Bear));
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Notice();
            Assert.That(Stats(adherents), Is.EqualTo((3, 3)));
            game.Resolve(0, Instant("This spell deals 2 damage to target creature."), "G", On(adherents));
            Kill(game, bear);
            Assert.That((Stats(adherents), adherents.Zone), Is.EqualTo(((3, 3), ZoneType.Battlefield)), "The card in the graveyard counts instead.");
            Effects(game).MoveCard(bear.InstanceId, ZoneType.Exile);
            game.Notice();
            Assert.That(adherents.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TheApprenticesFollyMakesReflections()
        {
            var game = new TestGame().Main();
            var (legend, ox) = (game.Put(0, MockDecks.Card("Hero", "{1}", "Legendary Creature — Elf", "", 3, 3)), game.Put(0, Named("Ox", 4, 4)));
            game.Resolve(0, Real("The Apprentice's Folly"), "CCUR");
            Finish(game, "Hero");
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.Effective.HasType("Legendary"), token.Effective.HasType("Elf"), token.Effective.HasType("Reflection"), token.HasKeyword(Keyword.Haste), legend.Zone),
                Is.EqualTo(("Hero", false, true, true, true, ZoneType.Battlefield)));

            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(token));
            var second = game.State.Battlefield.Single(c => c.IsToken && c != token);
            Assert.That((second.Effective.HasType("Legendary"), second.Effective.HasType("Reflection"), second.HasKeyword(Keyword.Haste)), Is.EqualTo((false, true, true)));

            GoTo(game, TurnStep.Draw, 0);
            var folly = game.Player(0).Battlefield.Single(c => c.Name == "The Apprentice's Folly");
            for (var i = 0; i < 20 && folly.GetCounters(CounterType.Lore) < 2; i++) game.Pass();
            Assert.That(game.State.PendingChoice == null ? "only one" : string.Join(",", game.Options), Does.Not.Contain("Hero"), "A token has that name.");
            Finish(game, "Ox");
            Assert.That(game.State.Battlefield.Count(c => c.IsToken && c.Name == "Ox"), Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That((game.State.Battlefield.Count(c => c.IsToken), legend.Zone, ox.Zone, folly.Zone), Is.EqualTo((0, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VanguardSeraphOnlyCountsTheFirstLifeOfATurn(bool isBefore)
        {
            var game = new TestGame().Main();
            if (isBefore) game.Resolve(0, Instant("You gain 1 life."), "G");
            game.Put(0, Real("Vanguard Seraph"));
            var asked = 0;
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Instant("You gain 3 life."), "G");
                game.PassAround();
                if (game.State.Stack.Count > 0) asked++;
                Finish(game);
            }
            Assert.That(asked, Is.EqualTo(isBefore ? 0 : 1));
            game.Main(1);
            game.PutOnTop(0, Bear);
            HandOver(game, 0);
            game.Cast(0, Instant("You gain 3 life."), "G");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "A new turn.");
        }

        [Test]
        public void LordJyscalGuadoInvestigatesOnEveryTurnWithACounter()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lord Jyscal Guado"));
            var bear = game.Put(0, Bear);
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.Zero);
            HandOver(game, 0);
            game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(bear));
            GoTo(game, TurnStep.EndStep, 1);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name == "Clue"), Is.EqualTo(1));
            GoTo(game, TurnStep.EndStep, 2);
            HandOver(game, 0);
            game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(bear));
            Finish(game);
            GoTo(game, TurnStep.Upkeep, 3);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name == "Clue"), Is.EqualTo(1), "Too late in the end step.");
        }

        [TestCase("free", true)]
        [TestCase("tapped", false)]
        [TestCase("costs", false)]
        public void TrenchBehemothForcesOnlyWhoCanAttack(string how, bool attacks)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Trench Behemoth"));
            var ox = game.Put(1, Named("Ox", 4, 4));
            if (how == "costs") foreach (var player in new[] { 0, 2, 3 }) game.Put(player, Enchantment(Propaganda));
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            Finish(game, "Ox");
            game.Put(1, Bear);
            GoTo(game, TurnStep.PrecombatMain, 1);
            if (how == "tapped") ox.IsTapped = true;
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            if (attacks)
            {
                game.AssertRejected(new DeclareAttackers(1), "has to attack");
                Assert.That(string.Join(",", new[] { 0, 2, 3 }.Select(p => AttackError(game, ox, At(p)) == null)), Is.EqualTo("True,True,True"));
            }
            else game.Submit(new DeclareAttackers(1));
        }

        [TestCase("own")]
        [TestCase("token")]
        [TestCase("stolen")]
        public void Pain101ReturnsCardsToTheirOwners(string what)
        {
            var game = new TestGame().Main();
            var bear = what == "token" ? game.State.GetCard(Effects(game).CreateTokens(0, Bear, 1, false).Single()) : game.Put(what == "stolen" ? 1 : 0, Bear);
            if (what == "stolen") game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(bear));
            game.Resolve(0, Real("Pain 101"), "CB", On(bear));
            Assert.That(bear.HasKeyword(Keyword.Deathtouch), Is.True);
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            if (what == "token") Assert.That(game.State.Battlefield.Count(c => c.Name == "Bear"), Is.Zero);
            else Assert.That((bear.Zone, bear.IsTapped, bear.ControllerId, bear.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((ZoneType.Battlefield, true, what == "stolen" ? 1 : 0, false)));
        }

        [Test]
        public void ArcboundTrackerGivesItsCountersAlthoughOthersKilledIt()
        {
            var game = new TestGame().Main();
            var golem = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            var tracker = game.Resolve(0, Real("Arcbound Tracker"), "CCR");
            Assert.That((Counters(tracker), Stats(tracker)), Is.EqualTo((2, (2, 2))));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That(Counters(tracker), Is.EqualTo(3), "The second spell of the turn.");
            game.Cast(0, Instant("Put four -1/-1 counters on target creature."), "G", On(tracker));
            Finish(game, "Golem", "Yes");
            Assert.That((tracker.Zone, Counters(golem)), Is.EqualTo((ZoneType.Graveyard, 4)));
        }

        [TestCase(1, true)]
        [TestCase(2, false)]
        public void HeikoYamazakiLooksAtTheDeclaration(int attackers, bool triggers)
        {
            var game = new TestGame().Main();
            var heiko = game.Put(0, Real("Heiko Yamazaki, the General"));
            var bears = Enumerable.Range(0, attackers - 1).Select(_ => game.Put(0, Bear)).ToList();
            var relic = game.Put(0, Artifact("Relic", 2), ZoneType.Graveyard);
            game.Attack(bears.Append(heiko).Select(c => (c, At(1))).ToArray());
            Assert.That(game.State.Stack.Count + (game.State.PendingChoice == null ? 0 : 1) > 0, Is.EqualTo(triggers));
            Effects(game).MoveCards(bears.Select(b => b.InstanceId).ToList(), ZoneType.Hand);
            Finish(game);
            GoTo(game, TurnStep.PostcombatMain, 0);
            game.GiveMana(0, "CC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == relic.InstanceId), Is.EqualTo(triggers));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KederektLeviathanIsExiledAtTheEnd(bool loses)
        {
            var game = new TestGame().Main();
            var (bear, relic, land) = (game.Put(1, Bear), game.Put(0, Artifact("Relic")), game.Put(1, Forest));
            var leviathan = game.Put(0, Real("Kederekt Leviathan"), ZoneType.Graveyard);
            game.GiveMana(0, "CCCCCCU");
            game.Use(0, leviathan, "Unearth");
            Assert.That(leviathan.Zone, Is.EqualTo(ZoneType.Graveyard), "The card itself is not on the stack.");
            Finish(game);
            Assert.That((leviathan.Zone, leviathan.HasKeyword(Keyword.Haste), bear.Zone, relic.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Hand, ZoneType.Hand, ZoneType.Battlefield)));
            if (loses) game.Resolve(0, Instant("Until end of turn, target creature loses all abilities."), "G", On(leviathan));
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(leviathan.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void KederektLeviathanIsExiledInsteadOfReturning()
        {
            var game = new TestGame().Main();
            var leviathan = game.Put(0, Real("Kederekt Leviathan"), ZoneType.Graveyard);
            game.GiveMana(0, "CCCCCCU");
            game.Use(0, leviathan, "Unearth");
            Finish(game);
            game.Resolve(0, Instant("Until end of turn, target creature loses all abilities."), "G", On(leviathan));
            Effects(game).MoveCard(leviathan.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(leviathan.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DisruptDrawsACardAnyway(bool pays)
        {
            var game = new TestGame().Main(1);
            EmptyHand(game, 0);
            var spell = game.Cast(1, Instant("You gain 1 life."), "G");
            HandOver(game, 0);
            game.GiveMana(1, "C");
            game.Cast(0, Real("Disrupt"), "U", On(spell));
            Finish(game, pays ? "Pay" : "Don't");
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((pays ? 41 : 40, 1)));
        }

        [Test]
        public void NoggleTheMindKeepsWhatChangesPower()
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, MockDecks.Card("Flying Ox", "{G}", "Legendary Creature — Ox", "Flying\nThis creature gets +3/+3 as long as you control a creature.", 4, 4));
            Effects(game).AddCounters(ox.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Instant("Target creature gets +2/+0 until end of turn."), "G", On(ox));
            Assert.That(Stats(ox), Is.EqualTo((10, 8)));
            game.Resolve(0, Real("Noggle the Mind"), "CU", On(ox));
            Assert.That((Stats(ox), ox.HasKeyword(Keyword.Flying), ox.Effective.Colors.Count, ox.Effective.HasType("Noggle"), ox.Effective.HasType("Ox"), ox.Effective.HasType("Legendary")), Is.EqualTo(((4, 2), false, 0, true, false, true)));
            game.Resolve(0, Instant("Target creature gets +0/+2 until end of turn."), "G", On(ox));
            Assert.That(Stats(ox), Is.EqualTo((4, 4)));
        }

        [TestCase(true, 14)]
        [TestCase(false, 7)]
        public void RasaadHitsWithToughness(bool hasInitiative, int damage)
        {
            var game = new TestGame().Main();
            var (rasaad, wall) = (game.Put(0, Real("Rasaad yn Bashir")), game.Put(0, Named("Tower", 1, 4)));
            if (hasInitiative) game.Resolve(0, Sorcery("You take the initiative."), "G");
            Finish(game);
            Assert.That((rasaad.Power, wall.Power), Is.EqualTo((0, 1)));
            game.Attack((rasaad, At(1)), (wall, At(1)));
            Finish(game);
            Assert.That((Stats(rasaad), Stats(wall)), Is.EqualTo(hasInitiative ? ((0, 6), (1, 8)) : ((0, 3), (1, 4))));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - damage));
        }

        [TestCase("both", 3, 3)]
        [TestCase("one is gone", 0, 3)]
        [TestCase("only mine", 0, 0)]
        public void EvolutionaryEscalationNeedsBothTargets(string how, int mine, int theirs)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Evolutionary Escalation"));
            var bear = game.Put(0, Bear);
            var ox = how == "only mine" ? null : game.Put(1, Named("Ox", 4, 4));
            GoTo(game, TurnStep.EndStep, 3);
            for (var i = 0; i < 20 && !(game.State.Step == TurnStep.Upkeep && game.State.ActivePlayerId == 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That(game.State.Stack.Count, Is.EqualTo(how == "only mine" ? 0 : 1));
            if (how == "one is gone") Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((Counters(bear), ox == null ? 0 : Counters(ox)), Is.EqualTo((mine, theirs)));
        }

        [TestCase("Demon", 35)]
        [TestCase("Angel", 40)]
        public void AspiringChampionHasToAscend(string type, int life)
        {
            var game = new TestGame().Main();
            var champion = game.Put(0, Real("Aspiring Champion"));
            var next = game.Put(0, Named("Next", 5, 5, type), ZoneType.Library);
            game.PutOnTop(0, Forest);
            game.Fight(champion, At(1));
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Null);
            Finish(game);
            Assert.That((champion.Zone, next.Zone, game.Player(1).Life, game.Player(2).Life, game.Player(0).Graveyard.Count, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, life - 3, life, 1, 0)));
        }

        [Test]
        public void AspiringChampionThatIsGoneBringsNobody()
        {
            var game = new TestGame().Main();
            var champion = game.Put(0, Real("Aspiring Champion"));
            var next = game.Put(0, Named("Next", 5, 5, "Demon"), ZoneType.Library);
            game.Fight(champion, At(1));
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).MoveCard(champion.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Library));
        }

        [TestCase(2, 7)]
        [TestCase(1, 2)]
        public void TajicCountsAttackersAgainstAnybody(int others, int power)
        {
            var game = new TestGame().Main();
            var tajic = game.Put(0, Real("Tajic, Blade of the Legion"));
            var bears = Enumerable.Range(0, others).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack(bears.Select((b, i) => (b, At(i + 2))).Append((tajic, At(1))).ToArray());
            Effects(game).MoveCards(bears.Select(b => b.InstanceId).ToList(), ZoneType.Hand);
            Finish(game);
            Assert.That(Stats(tajic), Is.EqualTo((power, power)));
        }

        [Test]
        public void ScourglassSparesEveryArtifactAndLand()
        {
            var game = new TestGame().Main();
            var glass = game.Put(0, Real("Scourglass"));
            var spared = new[] { "Artifact Creature — Golem", "Artifact Enchantment", "Land Creature — Plant", "Land Enchantment", "Artifact Land" }
                .Select((type, i) => game.Put(1, MockDecks.Card("Thing " + i, "", type, "", type.Contains("Creature") ? 2 : (int?)null, type.Contains("Creature") ? 2 : (int?)null))).ToList();
            var lost = new[] { game.Put(1, Bear), game.Put(0, Enchantment("You have no maximum hand size.")), game.Put(2, MockDecks.Card("Walker", "{3}", "Planeswalker — Jace", "", loyalty: 3)) };
            Assert.That(CanUse(game, glass), Is.False);
            GoTo(game, TurnStep.Upkeep, 1);
            HandOver(game, 0);
            Assert.That(CanUse(game, glass), Is.False, "Not in the upkeep of others.");
            GoTo(game, TurnStep.Upkeep, 0);
            game.Use(0, glass, "Destroy");
            Finish(game);
            Assert.That((spared.All(c => c.Zone == ZoneType.Battlefield), lost.All(c => c.Zone == ZoneType.Graveyard), glass.Zone), Is.EqualTo((true, true, ZoneType.Graveyard)));
        }

        [TestCase("token")]
        [TestCase("exiled later")]
        [TestCase("theirs")]
        [TestCase("nobody")]
        public void BontuWaitsForADeath(string how)
        {
            var game = new TestGame().Main();
            var bontu = game.Put(0, Real("Bontu the Glorified"));
            Assert.That(bontu.HasKeyword("Can't attack"), Is.True);
            var other = how == "token" ? game.State.GetCard(Effects(game).CreateTokens(0, Bear, 1, false).Single()) : game.Put(how == "theirs" ? 1 : 0, Bear);
            if (how != "nobody") Kill(game, other);
            if (how == "exiled later") Effects(game).MoveCard(other.InstanceId, ZoneType.Exile);
            Assert.That(!bontu.HasKeyword("Can't attack"), Is.EqualTo(how == "token" || how == "exiled later"));
        }

        [TestCase("Bear")]
        [TestCase("token")]
        public void DeepfathomEchoBecomesSomebodyElseForATurn(string what)
        {
            var game = new TestGame().Main();
            var echo = game.Put(0, Real("Deepfathom Echo"));
            var ox = what == "token" ? game.State.GetCard(Effects(game).CreateTokens(0, Named("Ox", 4, 4), 1, false).Single()) : game.Put(0, Named("Ox", 4, 4));
            Effects(game).AddCounters(ox.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Yes", "Ox");
            Assert.That((echo.Name, Stats(echo), echo.IsToken, echo.Effective.Triggers.Count), Is.EqualTo(("Ox", (5, 5), false, 0)), "Four of its own and the counter from exploring.");
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That((echo.Name, Stats(echo), echo.Effective.Triggers.Count), Is.EqualTo(("Deepfathom Echo", (5, 5), 1)));
        }

        [Test]
        public void OtrimiReturnsItselfWhenItDiesInCombat()
        {
            var game = new TestGame().Main();
            var otrimi = game.Put(0, Real("Otrimi, the Ever-Playful"));
            var blocker = game.Put(1, Named("Glass", 6, 1));
            game.Fight(otrimi, At(1), blocker);
            game.PassAround();
            Finish(game, "Otrimi");
            Assert.That((game.Player(1).Life, otrimi.Zone, blocker.Zone), Is.EqualTo((35, ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void OtrimiReturnsACardThatWasMergedWithIt()
        {
            var game = new TestGame().Main();
            var otrimi = game.Put(0, Real("Otrimi, the Ever-Playful"));
            var beast = game.Put(0, Creature(1, 1, "Mutate {G}", "Beast"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == beast.InstanceId && a.FaceIndex != 0));
            Finish(game, "Otrimi", "Below");
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Merged).Or.EqualTo(ZoneType.Battlefield));
            var merged = game.Player(0).Battlefield.Single(c => c.MergedCards.Count > 0);
            var blocker = game.Put(1, Named("Glass", 6, 1));
            game.Fight(merged, At(1), blocker);
            game.PassAround();
            for (var i = 0; i < 10 && game.State.PendingChoice != null && game.State.PendingChoice.Type != ChoiceType.Target; i++) game.Choose(0);
            Assert.That(string.Join(",", game.Options.Select(o => o.Contains("Beast"))), Is.EqualTo("False,True"), "Both cards of the creature that died are in the graveyard.");
            game.Choose(1);
            Finish(game);
            Assert.That((otrimi.Zone, beast.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void MerfolkCaveDiverNoticesThatAMissingCreatureExplores()
        {
            var game = new TestGame().Main();
            var diver = game.Put(0, Real("Merfolk Cave-Diver"));
            var explorer = game.Cast(0, Creature(2, 1, "When this creature enters, it explores.", "Scout"), "GGG");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.PutOnTop(0, Forest);
            Effects(game).MoveCard(explorer.InstanceId, ZoneType.Exile);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((Stats(diver), diver.HasKeyword("Can't be blocked"), game.Player(0).Hand.Count - hand), Is.EqualTo(((3, 4), true, 1)));
        }

        [TestCase(6, false, 46)]
        [TestCase(6, true, 40)]
        [TestCase(0, false, 40)]
        public void CorruptGivesTheLifeOfItsDamage(int swamps, bool isPrevented, int life)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            for (var i = 0; i < swamps; i++) game.Put(0, MockDecks.Card("Marsh " + i, "", i % 2 == 0 ? "Land — Swamp Forest" : "Basic Land — Swamp", ""));
            game.Cast(0, Real("Corrupt"), "CCCCCB", On(bear));
            if (isPrevented) game.Resolve(0, Instant("Prevent all damage that would be dealt to target creature this turn."), "G", On(bear));
            Finish(game);
            Assert.That((game.Player(0).Life, bear.Zone), Is.EqualTo((life, life > 40 ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [Test]
        public void CorruptCountsWhenItResolves()
        {
            var game = new TestGame().Main();
            var swamps = Enumerable.Range(0, 3).Select(i => game.Put(0, MockDecks.Card("Marsh " + i, "", "Land — Swamp", ""))).ToList();
            game.Cast(0, Real("Corrupt"), "CCCCCB", At(1));
            Effects(game).MoveCard(swamps[0].InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void FallowsageHasToChangeToTapped()
        {
            var game = new TestGame().Main();
            var sage = game.Put(0, Real("Fallowsage"));
            var tap = Instant("Tap target creature.");
            game.Resolve(0, tap, "G", On(sage));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var hand = game.Player(0).Hand.Count;
            Finish(game, "Yes");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
            game.Resolve(0, tap, "G", On(sage));
            Assert.That((game.State.Stack.Count, game.State.PendingChoice == null), Is.EqualTo((0, true)));
        }

        [TestCase(2, 4, false, 1, 1, ZoneType.Battlefield)]
        [TestCase(3, 3, false, 1, 0, ZoneType.Battlefield)]
        [TestCase(2, 4, true, 0, 0, ZoneType.Graveyard)]
        public void MirriTheCursedGrowsBeforeTheOthersHit(int power, int toughness, bool isQuick, int counters, int hurt, ZoneType zone)
        {
            var game = new TestGame().Main();
            var mirri = game.Put(0, Real("Mirri the Cursed"));
            var blocker = game.Put(1, Creature(power, toughness, isQuick ? "Reach, first strike" : "Reach"));
            game.Fight(mirri, At(1), blocker);
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That((mirri.Zone, mirri.Zone == ZoneType.Battlefield ? Counters(mirri) : 0, mirri.DamageMarked > 0 ? 1 : 0), Is.EqualTo((zone, counters, zone == ZoneType.Graveyard ? 0 : hurt)));
        }

        [Test]
        public void HazeFrogsPreventTheDamageOfEachOther()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 4, 4));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            HandOver(game, 1);
            var frog = game.Resolve(1, Real("Haze Frog"), "CCCGG");
            Finish(game);
            var later = game.Put(0, Creature(5, 5, "Haste"));
            game.Attack((ox, At(1)), (later, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(frog.InstanceId, ox.InstanceId)));
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That((game.Player(1).Life, ox.DamageMarked, frog.DamageMarked), Is.EqualTo((40, 2, 0)));
        }

        [Test]
        public void TwoHazeFrogsPreventEverything()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 4, 4));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            HandOver(game, 1);
            var frogs = Enumerable.Range(0, 2).Select(_ =>
            {
                var frog = game.Resolve(1, Real("Haze Frog"), "CCCGG");
                Finish(game);
                HandOver(game, 1);
                return frog;
            }).ToList();
            game.Attack((ox, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.Submit(new DeclareBlockers(1, frogs.Select(f => new BlockDeclaration(f.InstanceId, ox.InstanceId)).ToArray()));
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That((game.Player(1).Life, ox.DamageMarked, frogs.Sum(f => f.DamageMarked)), Is.EqualTo((40, 0, 0)));
        }

        [Test]
        public void AjaniGoldmanesVigilanceIsNotInTheCounter()
        {
            var game = new TestGame().Main();
            var (ajani, bear) = (game.Put(0, Real("Ajani Goldmane")), game.Put(0, Bear));
            Effects(game).AddCounters(ajani.InstanceId, CounterType.Loyalty, 8 - ajani.Loyalty);
            game.Use(0, ajani, "+1/+1 counter");
            Finish(game);
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((1, true)));
            var late = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, -1);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Vigilance), late.HasKeyword(Keyword.Vigilance)), Is.EqualTo(((2, 2), true, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(bear.HasKeyword(Keyword.Vigilance), Is.False);
        }

        [Test]
        public void AjaniGoldmanesAvatarGrowsWithYourLife()
        {
            var game = new TestGame().Main();
            var ajani = game.Put(0, Real("Ajani Goldmane"));
            Effects(game).AddCounters(ajani.InstanceId, CounterType.Loyalty, 8 - ajani.Loyalty);
            game.Use(0, ajani, "Avatar");
            Finish(game);
            var avatar = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That(Stats(avatar), Is.EqualTo((40, 40)));
            game.Resolve(0, Instant("You gain 5 life."), "G");
            Assert.That(Stats(avatar), Is.EqualTo((45, 45)));
        }

        [TestCase("nobody", false)]
        [TestCase("Creature", true)]
        [TestCase("Planeswalker", true)]
        [TestCase("Artifact", false)]
        public void IsildursFatefulStrikeNeedsALegend(string who, bool canBeCast)
        {
            var game = new TestGame().Main();
            var legend = who == "nobody" ? null : game.Put(0, MockDecks.Card("Hero", "{1}", "Legendary " + who, "", who == "Creature" ? 1 : (int?)null, who == "Creature" ? 1 : (int?)null, who == "Planeswalker" ? 3 : (int?)null));
            var bear = game.Put(1, Bear);
            var strike = game.Put(0, Real("Isildur's Fateful Strike"), ZoneType.Hand);
            game.GiveMana(0, "CCBB");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().FirstOrDefault(a => a.CardId == strike.InstanceId);
            Assert.That(cast != null, Is.EqualTo(canBeCast));
            if (!canBeCast) return;
            for (var i = 0; i < 7; i++) game.Put(1, Forest, ZoneType.Hand);
            var hand = game.Player(1).Hand.Count;
            game.Submit(new CastSpell(0, strike.InstanceId, targets: new[] { On(bear) }));
            Effects(game).MoveCard(legend.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((bear.Zone, game.Player(1).Hand.Count, game.Player(1).Exile.Count), Is.EqualTo((ZoneType.Graveyard, 4, hand - 4)));
        }

        [TestCase("{X}{G}", 3, 4, false)]
        [TestCase("{X}{G}", 2, 4, true)]
        [TestCase("{3}{G}", 0, 4, false)]
        public void ReinterpretCountsTheChosenX(string cost, int x, int value, bool isTooDear)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var reward = game.Put(0, MockDecks.Creature("Reward", "{4}", "Beast", 4, 4), ZoneType.Hand);
            Assert.That(reward.ManaValue, Is.EqualTo(value));
            game.Main(1);
            var spell = game.Put(1, Sorcery(cost.Contains("X") ? "You gain X life." : "You gain 3 life.", cost), ZoneType.Hand);
            game.GiveMana(1, "CCCG");
            game.Submit(new CastSpell(1, spell.InstanceId, x: cost.Contains("X") ? x : (int?)null));
            HandOver(game, 0);
            game.Cast(0, Real("Reinterpret"), "CCUR", On(spell));
            Finish(game, reward.Name, "Cast", "Yes");
            Assert.That((spell.Zone, reward.Zone), Is.EqualTo((ZoneType.Graveyard, isTooDear ? ZoneType.Hand : ZoneType.Battlefield)));
        }

        [Test]
        public void ReinterpretGivesASpellForWhatCannotBeCountered()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var reward = game.Put(0, Bear, ZoneType.Hand);
            game.Main(1);
            var spell = game.Cast(1, Sorcery("This spell can't be countered.\nYou gain 5 life.", "{1}{G}"), "CG");
            HandOver(game, 0);
            game.Cast(0, Real("Reinterpret"), "CCUR", On(spell));
            Finish(game, "Bear", "Cast", "Yes");
            Assert.That((game.Player(1).Life, reward.Zone), Is.EqualTo((45, ZoneType.Battlefield)));
        }

        [Test]
        public void LeafkinAvengerHitsWithItsLastPower()
        {
            var game = new TestGame().Main();
            var avenger = game.Put(0, Real("Leafkin Avenger"));
            game.Put(0, Named("Ox", 4, 4));
            Effects(game).AddCounters(avenger.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.GiveMana(0, "CCCCCCCR");
            game.Use(0, avenger, "damage", At(1));
            Effects(game).MoveCard(avenger.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
        }

        [Test]
        public void CalixCopiesAnEnchantmentOnceEachTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Calix, Guided by Fate"));
            game.Put(0, MockDecks.Card("Law", "{1}", "Legendary Enchantment", ""));
            var charm = game.Put(0, MockDecks.Card("Charm", "{1}", "Enchantment", ""));
            var bears = Enumerable.Range(0, 2).Select(_ => game.Put(0, Creature(2, 2, "Double strike"))).ToList();
            foreach (var bear in bears)
            {
                var aura = game.Put(0, Aura("Enchant creature"));
                Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            }
            game.Fight(bears[0], At(1));
            game.PassAround();
            game.PassAround();
            Assert.That(game.State.PendingChoice?.Type, Is.EqualTo(ChoiceType.YesOrNo));
            game.Choose(0);
            Assert.That(string.Join(",", game.Options.Select(o => o.Contains("Law") || o.Contains("Calix"))), Is.EqualTo("False,False,False"), "Neither of the legends.");
            game.Choose(game.Options.FindIndex(o => o.Contains("Charm")));
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name == "Charm"), Is.EqualTo(2));
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsToken), charm.Zone), Is.EqualTo((1, ZoneType.Battlefield)), "Not for the second strike.");
        }

        [Test]
        public void BronzeBombshellHitsWhoeverTakesIt()
        {
            var game = new TestGame().Main();
            var bomb = game.Put(0, Real("Bronze Bombshell"));
            Take(game, 1, bomb);
            Assert.That((bomb.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1)));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "It does not trigger again while the ability waits.");
            Finish(game);
            Assert.That((bomb.Zone, game.Player(1).Life, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 33, 40)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BronzeBombshellDoesNothingWhenItIsGoneOrBack(bool isBack)
        {
            var game = new TestGame().Main();
            var bomb = game.Put(0, Real("Bronze Bombshell"));
            Take(game, 1, bomb);
            if (isBack) Effects(game).Destroy(game.Player(1).Battlefield.Where(c => c.IsAura).Select(c => c.InstanceId).ToList());
            else Effects(game).MoveCard(bomb.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((bomb.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((isBack ? ZoneType.Battlefield : ZoneType.Hand, 40, 40)));
        }

        [Test]
        public void BronzeBombshellTriggersAgainWhenItsAbilityIsCountered()
        {
            var game = new TestGame().Main();
            var bomb = game.Put(0, Real("Bronze Bombshell"));
            Take(game, 1, bomb);
            HandOver(game, 2);
            game.Resolve(2, Instant("Counter target activated or triggered ability."), "G", GameTarget.Ability(game.State.Stack[0].Id));
            Assert.That((game.State.Stack.Count, bomb.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(33));
        }

        [Test]
        public void IrresistiblePreyHasToBeBlocked()
        {
            var game = new TestGame().Main();
            var (bear, blocker) = (game.Put(0, Bear), game.Put(1, Bear));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Irresistible Prey"), "G", On(bear));
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.AssertRejected(new DeclareBlockers(1), "block");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, bear.InstanceId)));
        }

        [Test]
        public void IrresistiblePreyDrawsNothingWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Irresistible Prey"), "G", On(bear));
            var hand = game.Player(0).Hand.Count;
            Effects(game).MoveCard(bear.InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        [Test]
        public void FugitiveDroidStopsASpellThatAlsoAimsAtOneOfYours()
        {
            var game = new TestGame().Main();
            var (mine, theirs, droid) = (game.Put(0, Bear), game.Put(2, Bear), game.Put(0, Real("Fugitive Droid")));
            game.GiveMana(0, "U");
            HandOver(game, 1);
            var other = game.Cast(1, Instant("Target creature gets +1/+1 until end of turn."), "G", On(theirs));
            HandOver(game, 0);
            Assert.That(CanUse(game, droid), Is.False);
            HandOver(game, 1);
            var both = game.Cast(1, Instant("Destroy two target creatures."), "G", On(theirs), On(mine));
            HandOver(game, 0);
            Assert.That(CanUse(game, droid), Is.True);
            game.Use(0, droid, "Counter", GameTarget.Card(both.InstanceId));
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone, both.Zone, Stats(theirs), other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, (3, 3), ZoneType.Graveyard)));
        }

        [Test]
        public void FugitiveDroidNeedsTheTargetToBeStillThere()
        {
            var game = new TestGame().Main();
            var (mine, theirs, droid) = (game.Put(0, Bear), game.Put(2, Bear), game.Put(0, Real("Fugitive Droid")));
            game.GiveMana(0, "U");
            HandOver(game, 1);
            var both = game.Cast(1, Instant("Destroy two target creatures."), "G", On(theirs), On(mine));
            HandOver(game, 0);
            game.Use(0, droid, "Counter", GameTarget.Card(both.InstanceId));
            Effects(game).MoveCard(mine.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard), "The spell no longer targets anything of yours.");
        }

        [Test]
        public void BoneDevourerCountsTheCountersBeforeTheLastBlow()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) Kill(game, game.Put(0, Bear));
            var devourer = game.Resolve(0, Real("Bone Devourer"), "CCCB");
            Finish(game);
            Assert.That((Counters(devourer), Stats(devourer)), Is.EqualTo((3, (5, 5))));
            var hand = game.Player(0).Hand.Count;
            Effects(game).AddCounters(devourer.InstanceId, CounterType.MinusOneMinusOne, 5);
            game.Notice();
            Finish(game);
            Assert.That((devourer.Zone, game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 3, 37)));
        }

        [Test]
        public void KalamaxMayBeTappedForTheFirstInstantOfTheTurn()
        {
            var game = new TestGame().Main();
            var kalamax = game.Put(0, Real("Kalamax, the Stormsire"));
            var life = game.Player(0).Life;
            var spell = game.Put(0, Instant("Convoke\nYou gain 3 life.", "{G}"), ZoneType.Hand);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId));
            Finish(game);
            Assert.That((kalamax.IsTapped, game.Player(0).Life - life, Counters(kalamax)), Is.EqualTo((true, 6, 1)));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That((game.Player(0).Life - life, Counters(kalamax)), Is.EqualTo((7, 1)));
        }

        [Test]
        public void KalamaxLooksAtTheWholeTurn()
        {
            var game = new TestGame().Main();
            var kalamax = game.Put(0, Real("Kalamax, the Stormsire"));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            kalamax.IsTapped = true;
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That((game.Player(0).Life, Counters(kalamax)), Is.EqualTo((42, 0)));
        }

        [Test]
        public void KalamaxCopiesASpellThatWasCountered()
        {
            var game = new TestGame().Main();
            var kalamax = game.Put(0, Real("Kalamax, the Stormsire"));
            kalamax.IsTapped = true;
            var spell = game.Cast(0, Instant("You gain 3 life."), "G");
            HandOver(game, 1);
            game.Cast(1, TestCards.Counterspell, "UU", GameTarget.Card(spell.InstanceId));
            game.PassAround();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game);
            Assert.That((game.Player(0).Life, Counters(kalamax)), Is.EqualTo((43, 1)));
        }

        [Test]
        public void KalamaxGrowsWithEachCopy()
        {
            var game = new TestGame().Main();
            var kalamax = game.Put(0, Real("Kalamax, the Stormsire"));
            for (var i = 0; i < 2; i++) game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.Resolve(0, Instant("Storm\nYou gain 1 life."), "G");
            Finish(game);
            Assert.That((game.Player(0).Life, Counters(kalamax)), Is.EqualTo((45, 2)));
        }

        [Test]
        public void UnderTheSkinMayReturnTheCardThatWasJustMilled()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.PutOnTop(0, Named("Second", 2, 2)), game.PutOnTop(0, Named("First", 1, 1)));
            game.Resolve(0, Real("Under the Skin"), "CCG");
            Finish(game, "First");
            var (down, up) = (second.Zone == ZoneType.Battlefield ? second : first, second.Zone == ZoneType.Battlefield ? first : second);
            Assert.That((down.Zone, down.IsFaceDown, Stats(down), up.Zone), Is.EqualTo((ZoneType.Battlefield, true, (2, 2), ZoneType.Hand)));
        }

        [Test]
        public void KeenEyedCuratorCountsTheTypesOfItsOwnExile()
        {
            var game = new TestGame().Main();
            var curator = game.Put(0, Real("Keen-Eyed Curator"));
            Effects(game).MoveCard(game.Put(0, MockDecks.Card("Charm", "{1}", "Enchantment", "")).InstanceId, ZoneType.Exile);
            var robot = game.Put(1, MockDecks.Card("Robot", "{1}", "Legendary Artifact Creature — Robot", "", 1, 1), ZoneType.Graveyard);
            var land = game.Put(1, Forest, ZoneType.Graveyard);
            var bear = game.Put(2, Bear, ZoneType.Graveyard);
            var bolt = game.Put(2, TestCards.LightningBolt, ZoneType.Graveyard);
            foreach (var (card, power) in new[] { (robot, 3), (land, 3), (bear, 3), (bolt, 7) })
            {
                game.GiveMana(0, "C");
                game.Use(0, curator, "Exile", On(card));
                Finish(game);
                Assert.That((card.Zone, curator.Power, curator.HasKeyword(Keyword.Trample)), Is.EqualTo((ZoneType.Exile, power, power == 7)), card.Name);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SmiteTheDeathlessExilesWhateverDies(bool isPrevented)
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Creature(4, 4, "Indestructible", "Ox"));
            if (isPrevented) game.Resolve(0, Instant("Prevent all damage that would be dealt this turn."), "G");
            game.Resolve(0, Real("Smite the Deathless"), "CR", On(ox));
            Finish(game);
            Assert.That((ox.Zone, ox.DamageMarked, ox.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Battlefield, isPrevented ? 0 : 3, false)));
            Kill(game, ox);
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void DevouringLightWorksAfterTheDamage()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Named("Ox", 4, 4));
            var light = game.Put(1, Real("Devouring Light"), ZoneType.Hand);
            game.Fight(ox, At(1));
            game.PassAround();
            Assert.That((game.State.Step, game.Player(1).Life), Is.EqualTo((TurnStep.CombatDamage, 36)));
            game.GiveMana(1, "CWW");
            HandOver(game, 1);
            game.Submit(new CastSpell(1, light.InstanceId, targets: new[] { On(ox) }));
            Finish(game);
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ThroatseekerWaitsForTheBlocks()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Throatseeker"));
            var ninjas = Enumerable.Range(0, 2).Select(_ => game.Put(0, Named("Ninja", 2, 2, "Ninja"))).ToList();
            var wall = game.Put(1, Named("Wall", 0, 5));
            game.Attack((ninjas[0], At(1)), (ninjas[1], At(1)));
            Assert.That(ninjas.Count(n => n.HasKeyword(Keyword.Lifelink)), Is.EqualTo(0));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, ninjas[0].InstanceId)));
            Assert.That((ninjas[0].HasKeyword(Keyword.Lifelink), ninjas[1].HasKeyword(Keyword.Lifelink)), Is.EqualTo((false, true)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(0).Life, game.Player(1).Life, ninjas.Count(n => n.HasKeyword(Keyword.Lifelink))), Is.EqualTo((42, 38, 0)));
        }

        [Test]
        public void WarReportCountsAnArtifactCreatureTwice()
        {
            var game = new TestGame().Main();
            game.Put(0, Bear);
            game.Put(1, Artifact("Stone"));
            game.Put(2, MockDecks.Card("Robot", "{1}", "Artifact Creature — Robot", "", 1, 1));
            game.Resolve(0, Real("War Report"), "CCCW");
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [TestCase(1, false)]
        [TestCase(2, true)]
        public void IsolatedWatchtowerNeedsOnlyOneRicherOpponent(int more, bool works)
        {
            var game = new TestGame().Main();
            var tower = game.Put(0, Real("Isolated Watchtower"));
            for (var i = 0; i < 2; i++) game.Put(0, Forest);
            for (var i = 0; i < 3 + more; i++) game.Put(3, Forest);
            game.GiveMana(0, "CC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == tower.InstanceId), Is.EqualTo(works));
            if (!works) return;
            var lands = game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land"));
            game.PutOnTop(0, Forest);
            game.Use(0, tower, "Scry");
            Finish(game, "top", "Reveal", "Yes");
            Assert.That((game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")) - lands, game.Player(0).Battlefield.Last(c => c.Effective.HasType("Land")).IsTapped), Is.EqualTo((1, true)));
        }

        [Test]
        public void ElvishAberrationFindsADualLandAndCountsAsCycling()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you cycle a card, you gain 2 life."));
            foreach (var land in game.Player(0).Library.ToList()) Effects(game).MoveCard(land.InstanceId, ZoneType.Exile);
            var dual = game.PutOnTop(0, MockDecks.Card("Grove", "", "Land — Island Forest", ""));
            game.PutOnTop(0, Bear);
            var elf = game.Put(0, Real("Elvish Aberration"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Use(0, elf, "");
            Finish(game, "Grove");
            Assert.That((elf.Zone, dual.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, 42)));
        }

        [Test]
        public void TempestrasCopyIsNoLegendAndEntersAsNew()
        {
            var game = new TestGame().Main();
            var tempestra = game.Put(0, Real("Tempestra, Dame of Games"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{X}{1}", "Legendary Creature — Human", "This creature enters with X +1/+1 counters on it.\nWhen this creature enters, you gain 3 life.", 2, 2));
            Effects(game).AddCounters(hero.InstanceId, CounterType.PlusOnePlusOne, 2);
            hero.IsTapped = true;
            Effects(game).AddContinuousEffect(new ContinuousEffect(new[] { tempestra }, new Modification { Keywords = new[] { Keyword.Haste } }, Duration.EndOfTurn, 0));
            game.Put(0, Artifact("Stone"));
            game.GiveMana(0, "CCR");
            game.Use(0, tempestra, "copy", On(hero));
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(token), token.IsTapped, token.HasKeyword(Keyword.Haste), token.Effective.HasType("Legendary"), game.Player(0).Life, hero.Zone),
                Is.EqualTo(((2, 2), false, true, false, 43, ZoneType.Battlefield)));
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- Places 10,290 to 10,390

        [Test]
        public void MerchantOfVenomLetsEverybodyChooseFirst()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1, 2 }) for (var i = 0; i < 2; i++) game.Put(player, Named("Bear " + i, 2, 2));
            var merchant = game.Cast(0, Real("Merchant of Venom"), "CCCB");
            game.PassAround();
            game.PassAround();
            var asked = AnswerFirst(game, () => game.State.Players.Sum(p => p.Graveyard.Count(c => c.IsCreature)) == 0, "Bear 0");
            Assert.That(asked, Is.EqualTo("0,1,2"));
            Finish(game);
            Assert.That((game.State.Players.Sum(p => p.Graveyard.Count(c => c.Name == "Bear 0")), Counters(merchant)), Is.EqualTo((3, 3)));
        }

        [TestCase("creature", 5, 6, true)]
        [TestCase("other", 3, 5, false)]
        [TestCase("no", 3, 5, false)]
        public void VesuvanDrifterBecomesTheCreatureOnTop(string card, int power, int toughness, bool isCopy)
        {
            var game = new TestGame().Main();
            var drifter = game.Put(0, Real("Vesuvan Drifter"));
            Effects(game).AddCounters(drifter.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.PutOnTop(0, card == "other" ? Forest : MockDecks.Card("Ox", "{3}{G}", "Creature — Ox", "Vigilance", 4, 5));
            game.Pass();
            GoToQuestion(game);
            game.Choose(card == "no" ? 1 : 0);
            Finish(game);
            Assert.That((Stats(drifter), drifter.Name == "Ox", drifter.HasKeyword(Keyword.Flying), drifter.HasKeyword(Keyword.Vigilance)), Is.EqualTo(((power, toughness), isCopy, true, isCopy)));
            Assert.That(game.State.FindRules(RuleType.SeesTopOfLibrary, game.Player(0)).Any(), Is.EqualTo(!isCopy));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((Stats(drifter), drifter.Name), Is.EqualTo(((3, 5), "Vesuvan Drifter")));
        }

        [Test]
        public void VesuvanDrifterCopiesACreatureWithXAsZero()
        {
            var game = new TestGame().Main();
            var drifter = game.Put(0, Real("Vesuvan Drifter"));
            game.PutOnTop(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 0, 0));
            game.Pass();
            GoToQuestion(game);
            game.Choose(0);
            Finish(game);
            Assert.That(drifter.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void QuestForPureFlameCountsEverySourceAndEveryOpponent()
        {
            var game = new TestGame().Main();
            var quest = game.Put(0, Real("Quest for Pure Flame"));
            game.Resolve(0, Sorcery("~ deals 2 damage to each opponent."), "G");
            Finish(game, "Yes");
            Assert.That(quest.GetCounters("quest"), Is.EqualTo(3));
            var bears = Enumerable.Range(0, 2).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack((bears[0], At(1)), (bears[1], At(1)));
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That(quest.GetCounters("quest"), Is.EqualTo(5));
        }

        [Test]
        public void TwoQuestsForPureFlameMultiplyByFour()
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 4, 13));
            foreach (var quest in Enumerable.Range(0, 2).Select(_ => game.Put(0, Real("Quest for Pure Flame"))).ToList())
            {
                Effects(game).AddCounters(quest.InstanceId, "quest", 4);
                game.Use(0, quest, "Remove four");
                Finish(game);
            }
            var spell = game.Put(0, Instant("~ deals 4 damage divided as you choose among any number of targets."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(ox), At(1) }));
            Finish(game, "3 and 1", "3", "Yes");
            Assert.That(ox.DamageMarked + (40 - game.Player(1).Life), Is.EqualTo(16));
            var bear = game.Put(0, Bear);
            game.Fight(bear, At(2));
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That(game.Player(2).Life, Is.EqualTo(32));
        }

        [Test]
        public void AcquiredMutationGoadsForItsController()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Effects(game).Attach(game.Put(0, Real("Acquired Mutation")).InstanceId, bear.InstanceId);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
            game.AssertRejected(new DeclareAttackers(1), "attack");
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.GetCounters(CounterType.Rad))), Is.EqualTo("0,0,2,0"));
        }

        [Test]
        public void NorthamptonFarmReturnsOneCreatureAndTheOtherCards()
        {
            var game = new TestGame().Main();
            var farm = game.Put(0, Real("Northampton Farm"));
            var (ox, bear) = (game.Put(0, Named("Ox", 4, 4)), game.Put(0, Bear));
            var token = game.State.GetCard(Effects(game).CreateTokens(0, Named("Goat", 0, 1), 1, false).Single());
            Take(game, 1, bear);
            foreach (var card in new[] { ox, bear, token })
            {
                game.GiveMana(0, "C");
                farm.IsTapped = false;
                game.Use(0, farm, "Exile", On(card));
                Finish(game);
            }
            Assert.That((ox.Zone, bear.Zone, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 2)));
            game.GiveMana(0, "CC");
            farm.IsTapped = false;
            game.Use(0, farm, "Return");
            Assert.That(farm.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game, "Bear");
            Assert.That((bear.Zone, bear.ControllerId, ox.Zone, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Hand, 0)));
        }

        [Test]
        public void TolarianKrakenPaysOnlyOnceForEachCard()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tolarian Kraken"));
            var (bear, ox) = (game.Put(1, Bear), game.Put(1, Named("Ox", 4, 4)));
            game.GiveMana(0, "CCCG");
            var spell = game.Put(0, Instant("Draw a card."), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "Bear", "Tap", "Yes");
            Assert.That((bear.IsTapped, ox.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((true, false, 2)));
            game.PutOnTop(0, Named("Goat", 1, 1));
            Effects(game).MoveCard(game.Player(0).Library[0].InstanceId, ZoneType.Hand);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(0), "Put into the hand without the word draw.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FireglassMentorAsksWhetherAnOpponentLostLife(bool lost)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Fireglass Mentor"));
            Effects(game).ChangeLife(1, 5);
            if (lost) Effects(game).ChangeLife(1, -1);
            var (second, first) = (game.PutOnTop(0, Named("Second", 1, 1)), game.PutOnTop(0, Named("First", 1, 1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Finish(game, "First");
            Assert.That((first.Zone, second.Zone), Is.EqualTo(lost ? (ZoneType.Exile, ZoneType.Exile) : (ZoneType.Library, ZoneType.Library)));
            game.GiveMana(0, "GG");
            var playable = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(a => a.CardId).ToList();
            Assert.That((playable.Contains(first.InstanceId), playable.Contains(second.InstanceId)), Is.EqualTo((lost, false)));
        }

        [Test]
        public void RudeAwakeningIsOnlyForTheLandsThatAreThere()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            land.SummoningSickness = true;
            var spell = game.Put(0, Real("Rude Awakening"), ZoneType.Hand);
            game.GiveMana(0, "CCCCG");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }));
            Finish(game);
            var late = game.Put(0, Forest);
            Assert.That((land.IsCreature, Stats(land), late.IsCreature), Is.EqualTo((true, (2, 2), false)));
            Assert.That((land.Effective.HasType("Land"), AttackError(game, land, At(1)) == null, land.Effective.ManaOptions.Count), Is.EqualTo((true, false, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(land.IsCreature, Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AgateAssaultExilesWhateverKillsTheCreature(bool later)
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 5, 5));
            var spell = game.Put(0, Real("Agate Assault"), ZoneType.Hand);
            game.GiveMana(0, "CCR");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(ox) }, modes: new[] { 0 }));
            Finish(game);
            Assert.That((ox.Zone, ox.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 4)));
            if (later) GoTo(game, TurnStep.PrecombatMain, 1);
            Kill(game, ox);
            Assert.That(ox.Zone, Is.EqualTo(later ? ZoneType.Graveyard : ZoneType.Exile));
        }

        [Test]
        public void PersistentPetitionersTapNewAdvisorsAndCountOnce()
        {
            var game = new TestGame().Main();
            var advisors = Enumerable.Range(0, 3).Select(_ => game.Put(0, Real("Persistent Petitioners"))).ToList();
            foreach (var advisor in advisors) advisor.SummoningSickness = true;
            Assert.That(CanUse(game, advisors[0]), Is.False);
            var last = game.Put(0, Named("Sage", 1, 1, "Advisor"));
            last.SummoningSickness = true;
            game.Use(0, advisors[0], "Tap four", At(1));
            Finish(game);
            Assert.That((game.Player(1).Graveyard.Count, advisors.Count(a => a.IsTapped), last.IsTapped), Is.EqualTo((12, 3, true)));
        }

        [Test]
        public void ADeckMayHaveManyPersistentPetitioners()
        {
            var commander = MockDecks.Card("Sage", "{U}", "Legendary Creature — Advisor", "", 1, 1);
            Assert.That(CommanderValidator.GetCopyLimit(Real("Persistent Petitioners")) == null, Is.True);
            Assert.That(CommanderValidator.GetCopyLimit(commander).Value, Is.EqualTo(1));
        }

        [TestCase(0, 0)]
        [TestCase(2, 2)]
        [TestCase(5, 3)]
        public void BoreasChargerFindsAsManyPlainsAsThereAre(int more, int found)
        {
            var game = new TestGame().Main();
            var pegasus = game.Put(0, Real("Boreas Charger"));
            for (var i = 0; i < more; i++) game.Put(2, Forest);
            var plains = Enumerable.Range(0, 3).Select(_ => game.PutOnTop(0, MockDecks.BasicLand('W'))).ToList();
            Kill(game, pegasus);
            Assert.That((plains.Count(p => p.Zone == ZoneType.Battlefield && p.IsTapped), plains.Count(p => p.Zone == ZoneType.Hand)), Is.EqualTo((System.Math.Min(1, found), System.Math.Max(0, found - 1))));
        }

        [Test]
        public void TauntingSliverTeachesEverySliver()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Taunting Sliver"), "CCCU");
            Finish(game, "Bear");
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
            var ox = game.Put(2, Named("Ox", 4, 4));
            game.Main(0);
            var sliver = game.Cast(0, Named("Little", 1, 1, "Sliver"), "G");
            game.PassAround();
            Assert.That((sliver.Zone, game.State.PendingChoice?.Type), Is.EqualTo((ZoneType.Battlefield, (ChoiceType?)ChoiceType.Target)));
            Finish(game, "Ox");
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            game.AssertRejected(new DeclareAttackers(2, new AttackDeclaration(ox.InstanceId, At(0))), "");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GlowsporeShamanReturnsALandThatWasJustMilled(bool isNew)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.PutOnTop(0, Bear);
            var land = isNew ? game.PutOnTop(0, MockDecks.BasicLand('B')) : game.Put(0, MockDecks.BasicLand('B'), ZoneType.Graveyard);
            game.PutOnTop(0, Bear);
            game.Resolve(0, Real("Glowspore Shaman"), "BG");
            Finish(game, "Swamp");
            Assert.That((game.Player(0).Library[0] == land, game.Player(0).Graveyard.Count), Is.EqualTo((true, isNew ? 2 : 3)));
        }

        [Test]
        public void SpikeWeaverAlsoStopsYourOwnCreatures()
        {
            var game = new TestGame().Main();
            var weaver = game.Resolve(0, Real("Spike Weaver"), "CCGG");
            Assert.That(Counters(weaver), Is.EqualTo(3));
            var ox = game.Put(0, Named("Ox", 4, 4));
            game.GiveMana(0, "C");
            game.Use(0, weaver, "Prevent");
            Finish(game);
            game.Fight(ox, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, Counters(weaver)), Is.EqualTo((40, 2)));
        }

        [Test]
        public void MagmaticForcesControllerAlwaysPicksTheTarget()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Magmatic Force"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.Notice();
            Assert.That((game.State.ActivePlayerId, game.State.PendingChoice?.Type, game.State.DecisionPlayerId), Is.EqualTo((1, (ChoiceType?)ChoiceType.Target, 0)));
            game.Choose(game.Options.FindIndex(o => o.Contains("P2")));
            Finish(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
        }

        [Test]
        public void RadiantScrollwielderSavesYouFromYourOwnSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Radiant Scrollwielder"));
            Effects(game).ChangeLife(0, -38);
            game.Resolve(0, Instant("~ deals 3 damage to any target."), "G", At(0));
            Finish(game);
            Assert.That((game.Player(0).HasLost, game.Player(0).Life), Is.EqualTo((false, 2)));
            var (bear, ox) = (game.Put(0, Bear), game.Put(1, Named("Ox", 4, 4)));
            game.Resolve(0, Instant("Target creature you control fights target creature you don't control."), "G", On(bear), On(ox));
            Finish(game);
            Assert.That((game.Player(0).Life, ox.DamageMarked), Is.EqualTo((2, 2)));
        }

        [TestCase(1, true)]
        [TestCase(2, false)]
        public void SeiferAlmasyCountsTheAttackersThatWereDeclared(int attackers, bool isAlone)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Seifer Almasy"));
            var bears = Enumerable.Range(0, attackers).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack(bears.Select(b => (b, At(1))).ToArray());
            if (attackers > 1) Effects(game).MoveCard(bears[1].InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(bears[0].HasKeyword(Keyword.DoubleStrike), Is.EqualTo(isAlone));
        }

        [Test]
        public void SeiferAlmasyCastsWithXAsZero()
        {
            var game = new TestGame().Main();
            var seifer = game.Put(0, Real("Seifer Almasy"));
            var dear = game.Put(0, Sorcery("You gain 5 life.", "{4}"), ZoneType.Graveyard);
            var hot = game.Put(0, Sorcery("You gain X life. You gain 1 life.", "{X}{X}{G}"), ZoneType.Graveyard);
            game.Fight(seifer, At(1));
            game.PassAround();
            Finish(game, "Cast");
            Assert.That((game.Player(0).Life, hot.Zone, dear.Zone), Is.EqualTo((41, ZoneType.Exile, ZoneType.Graveyard)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SkylineCascadeFollowsTheCreature(bool isTaken)
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 4, 4));
            ox.IsTapped = true;
            var land = game.Put(0, Real("Skyline Cascade"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game, "Ox");
            Assert.That((land.IsTapped, ox.IsTapped), Is.EqualTo((true, true)));
            if (isTaken) Take(game, 2, ox);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(ox.IsTapped, Is.True);
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That(ox.IsTapped, Is.True, isTaken ? "It does not untap for its new controller." : "Nobody else untaps it.");
            GoTo(game, TurnStep.PrecombatMain, isTaken ? 2 : 1);
            if (isTaken)
            {
                GoTo(game, TurnStep.PrecombatMain, 3);
                GoTo(game, TurnStep.PrecombatMain, 2);
            }
            Assert.That(ox.IsTapped, Is.False);
        }

        [TestCase("one")]
        [TestCase("none left")]
        [TestCase("gone")]
        [TestCase("no counters")]
        public void CostumeClosetMovesACounterOnlyWhenItCan(string how)
        {
            var game = new TestGame().Main();
            var closet = game.Resolve(0, Real("Costume Closet"), "CW");
            var bear = game.Put(0, Bear);
            game.Use(0, closet, "Move", On(bear));
            if (how == "none left") Effects(game).AddCounters(closet.InstanceId, CounterType.PlusOnePlusOne, -2);
            if (how == "gone") Effects(game).MoveCard(closet.InstanceId, ZoneType.Exile);
            if (how == "no counters") game.Put(0, Enchantment("Counters can't be put on creatures."));
            Finish(game);
            Assert.That((Counters(bear), Counters(closet)), Is.EqualTo((how == "one" ? 1 : 0, how == "one" ? 1 : how == "no counters" ? 2 : 0)));
        }

        [Test]
        public void CostumeClosetStaysWithoutCountersAndIsNoCreature()
        {
            var game = new TestGame().Main();
            var closet = game.Resolve(0, Real("Costume Closet"), "CW");
            Effects(game).AddCounters(closet.InstanceId, CounterType.PlusOnePlusOne, -2);
            game.Notice();
            Assert.That(closet.Zone, Is.EqualTo(ZoneType.Battlefield));
            var (plain, grown) = (game.Put(0, Bear), game.Put(0, Bear));
            Effects(game).AddCounters(grown.InstanceId, CounterType.Stun, 1);
            Effects(game).MoveCard(plain.InstanceId, ZoneType.Hand);
            Effects(game).MoveCard(grown.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(Counters(closet), Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SengirAutocratExilesEverybodysSerfs(bool isEarly)
        {
            var game = new TestGame().Main();
            var theirs = Effects(game).CreateTokens(1, Named("Serf", 0, 1, "Serf"), 1, false).Single();
            var autocrat = game.Cast(0, Real("Sengir Autocrat"), "CCCB");
            game.PassAround();
            Assert.That((autocrat.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1)));
            if (!isEarly) Finish(game);
            Effects(game).MoveCard(autocrat.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((game.State.Battlefield.Count(c => c.Effective.HasType("Serf")), game.State.Battlefield.Any(c => c.InstanceId == theirs)), Is.EqualTo((isEarly ? 3 : 0, false)));
        }

        [Test]
        public void AngelicExaltationCountsWhenItResolves()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Angelic Exaltation"));
            var bear = game.Put(0, Bear);
            game.Put(0, Bear);
            game.Attack((bear, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var late = game.Put(0, Bear);
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((5, 5)));
            Effects(game).MoveCard(late.InstanceId, ZoneType.Hand);
            Assert.That(Stats(bear), Is.EqualTo((5, 5)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReenactTheCrimeCastsACopyOrNothing(bool isCast)
        {
            var game = new TestGame().Main();
            var old = game.Put(1, Bear, ZoneType.Graveyard);
            var fresh = game.Put(1, Named("Ox", 4, 4), ZoneType.Hand);
            Effects(game).Discard(1, new[] { fresh.InstanceId });
            var crime = game.Put(0, Real("Reenact the Crime"), ZoneType.Hand);
            game.GiveMana(0, "CUUU");
            game.AssertRejected(new CastSpell(0, crime.InstanceId, targets: new[] { On(old) }), "");
            game.Submit(new CastSpell(0, crime.InstanceId, targets: new[] { On(fresh) }));
            game.PassAround();
            Finish(game, isCast ? "Ox" : "nothing");
            Assert.That((fresh.Zone, game.State.Battlefield.Count(c => c.Name == "Ox" && c.IsToken && c.ControllerId == 0)), Is.EqualTo((ZoneType.Exile, isCast ? 1 : 0)));
            Assert.That(game.State.Players.Sum(p => p.Exile.Count), Is.EqualTo(1));
        }

        [Test]
        public void PiruGainsLifeForItsLastDamage()
        {
            var game = new TestGame().Main();
            var piru = game.Put(0, Real("Piru, the Volatile"));
            var (bear, ox, hero) = (game.Put(1, Bear), game.Put(0, Named("Ox", 4, 9)), game.Put(1, MockDecks.Card("Hero", "{1}", "Legendary Creature — Human", "", 2, 2)));
            Kill(game, piru);
            Assert.That((bear.Zone, ox.DamageMarked, hero.DamageMarked, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 7, 0, 54)));
        }

        [TestCase(0, 2)]
        [TestCase(1, 3)]
        [TestCase(5, 3)]
        public void SepticRatsGrowOnceForAPoisonedPlayer(int poison, int power)
        {
            var game = new TestGame().Main();
            var rats = game.Put(0, Real("Septic Rats"));
            if (poison > 0) Effects(game).AddPoison(1, poison);
            Effects(game).AddPoison(2, 1);
            game.Attack((rats, At(1)));
            Finish(game);
            Assert.That(Stats(rats), Is.EqualTo((power, power)));
        }

        [Test]
        public void HormagauntHordeHasToBeInTheGraveyardAlready()
        {
            var game = new TestGame().Main();
            var horde = game.Put(0, Real("Hormagaunt Horde"), ZoneType.Hand);
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Effects(game).Discard(0, new[] { horde.InstanceId });
            game.GiveMana(0, "CCGCCG");
            Finish(game);
            Assert.That(horde.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Resolve(0, Instant("You may put a land card from your hand onto the battlefield.", "{0}"), "");
            Finish(game, "Forest", "Pay", "Yes");
            Assert.That(horde.Zone, Is.EqualTo(ZoneType.Hand), "It does not matter how the land comes.");
        }

        [Test]
        public void AGoadedCreatureAttacksAlsoWhenThePlayerWhoGoadedItHasLeft()
        {
            var game = new TestGame();
            var bear = GoadedBy(game, 3);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Submit(new Concede(3));
            Finish(game);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0), "attack");
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, At(1))));
        }

        [TestCase("negative", 2)]
        [TestCase("gone", 5)]
        [TestCase("later", 5)]
        public void CultivatorOfBladesGivesItsPowerOnce(string how, int power)
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Real("Cultivator of Blades"));
            Effects(game).AddCounters(elf.InstanceId, CounterType.PlusOnePlusOne, 2);
            var bear = game.Put(0, Bear);
            game.Attack((elf, At(1)), (bear, At(1)));
            if (how == "negative") Shift(game, elf, -5);
            if (how == "gone") Effects(game).MoveCard(elf.InstanceId, ZoneType.Hand);
            Finish(game, "Yes");
            if (how == "later") Effects(game).AddCounters(elf.InstanceId, CounterType.PlusOnePlusOne, 2);
            Assert.That(Stats(bear), Is.EqualTo((power, power)));
        }

        [Test]
        public void CultivatorOfBladesMakesServosWhenItIsGone()
        {
            var game = new TestGame().Main();
            var elf = game.Cast(0, Real("Cultivator of Blades"), "CCCGG");
            game.PassAround();
            Assert.That((elf.Zone, Stats(elf)), Is.EqualTo((ZoneType.Battlefield, (1, 1))));
            Effects(game).MoveCard(elf.InstanceId, ZoneType.Hand);
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Servo"))), Is.EqualTo((true, 2)));
        }

        [Test]
        public void OkibaGangShinobiTakesALastCard()
        {
            var game = new TestGame().Main();
            var rat = game.Put(0, Real("Okiba-Gang Shinobi"));
            EmptyHand(game, 1);
            var last = game.Put(1, Bear, ZoneType.Hand);
            game.Fight(rat, At(1));
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That((last.Zone, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [TestCase(2, 4)]
        [TestCase(4, 4)]
        public void DualStrikeLooksAtTheChosenX(int x, int gained)
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Dual Strike"), "RR");
            var spell = game.Put(0, Instant("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "CCCCG");
            game.Submit(new CastSpell(0, spell.InstanceId, x: x));
            Finish(game);
            Assert.That(game.Player(0).Life - 40, Is.EqualTo(gained));
        }

        [Test]
        public void DualStrikeCopiesASpellThatWasCountered()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Dual Strike"), "RR");
            game.Resolve(0, Named("Ox", 4, 4), "G");
            var spell = game.Put(0, Sorcery("Choose one —\n• You gain 3 life.\n• You lose 1 life."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0 }));
            HandOver(game, 1);
            game.Cast(1, TestCards.Counterspell, "UU", GameTarget.Card(spell.InstanceId));
            game.PassAround();
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void GrapplingHookIsAboutTheCreatureThatCarriedIt()
        {
            var game = new TestGame().Main();
            var hook = game.Put(0, Real("Grappling Hook"));
            var (bear, ox) = (game.Put(0, Bear), game.Put(0, Named("Ox", 4, 4)));
            var (wall, sleeper) = (game.Put(1, Named("Wall", 0, 9)), game.Put(1, Named("Sleeper", 0, 9)));
            Effects(game).Attach(hook.InstanceId, bear.InstanceId);
            game.Attack((bear, At(1)), (ox, At(1)));
            game.Notice();
            game.Choose(game.Options.FindIndex(o => o.Contains("Wall")));
            Effects(game).Attach(hook.InstanceId, ox.InstanceId);
            Finish(game, "Yes");
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.AssertRejected(new DeclareBlockers(1), "block");
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, ox.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, bear.InstanceId), new BlockDeclaration(sleeper.InstanceId, ox.InstanceId)));
        }

        [TestCase("tapped")]
        [TestCase("flying")]
        public void GrapplingHookAsksNothingOfACreatureThatCannotBlock(string how)
        {
            var game = new TestGame().Main();
            var hook = game.Put(0, Real("Grappling Hook"));
            var bear = game.Put(0, how == "flying" ? Creature(2, 2, "Flying") : Bear);
            var wall = game.Put(1, Named("Wall", 0, 9));
            var ox = game.Put(0, Named("Ox", 4, 4));
            Effects(game).Attach(hook.InstanceId, bear.InstanceId);
            game.Attack((bear, At(1)), (ox, At(1)));
            Finish(game, "Wall", "Yes");
            if (how == "tapped") wall.IsTapped = true;
            if (how == "flying")
            {
                game.AdvanceTo(TurnStep.DeclareBlockers, 0);
                game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, ox.InstanceId)));
            }
            GoTo(game, TurnStep.EndOfCombat, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(how == "flying" ? 36 : 32));
        }

        [Test]
        public void TrazynHasEveryActivatedAbilityOfTheArtifacts()
        {
            var game = new TestGame().Main();
            var trazyn = game.Put(0, Real("Trazyn the Infinite"));
            game.Put(0, MockDecks.Card("Orb", "{1}", "Artifact", "Flying\nWhenever a creature dies, you gain 1 life.\n{T}: Add {C}{C}.\n{2}, Sacrifice Orb: You gain 7 life."), ZoneType.Graveyard);
            game.Put(1, MockDecks.Card("Cog", "{1}", "Artifact", "{1}: You gain 100 life."), ZoneType.Graveyard);
            Assert.That((trazyn.HasKeyword(Keyword.Flying), trazyn.Effective.Triggers.Count, trazyn.Effective.ManaOptions.Count, trazyn.Effective.Activated.Count), Is.EqualTo((false, 0, 1, 1)));
            game.Submit(new TapForMana(0, trazyn.InstanceId, 0));
            game.Use(0, trazyn, "Sacrifice");
            Finish(game);
            Assert.That((trazyn.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 47)));
        }

        [TestCase(false, 3)]
        [TestCase(true, 6)]
        public void IncreasingConfusionMillsTwiceFromTheGraveyard(bool isAgain, int milled)
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Increasing Confusion"), isAgain ? ZoneType.Graveyard : ZoneType.Hand);
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(1) }, x: 3, option: isAgain ? "Flashback" : null));
            Finish(game);
            Assert.That((game.Player(1).Graveyard.Count, game.Player(0).Graveyard.Count(c => c != spell), spell.Zone), Is.EqualTo((milled, 0, isAgain ? ZoneType.Exile : ZoneType.Graveyard)));
        }

        [Test]
        public void VoltaicServantUntapsItself()
        {
            var game = new TestGame().Main();
            var servant = game.Put(0, Real("Voltaic Servant"));
            game.Fight(servant, At(1));
            Assert.That(servant.IsTapped, Is.True);
            GoTo(game, TurnStep.PostcombatMain, 0);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Voltaic Servant");
            Assert.That(servant.IsTapped, Is.False);
        }

        [Test]
        public void NoMoreSavesTheCreaturesThatGallifreyFallsHits()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature you control is dealt damage, you gain 1 life."));
            var (bear, other, theirs) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear));
            var fused = game.Put(0, Two("Gallifrey Falls"), ZoneType.Hand);
            game.GiveMana(0, "CCCCRRCCW");
            game.Submit(new CastSpell(0, fused.InstanceId, 2, new[] { On(bear) }));
            Assert.That(fused.ManaValue, Is.EqualTo(9));
            Finish(game);
            Assert.That((bear.Zone, bear.DamageMarked, other.Zone, theirs.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.PhasedOut, 4, ZoneType.Exile, ZoneType.Exile, 42)));
        }

        [Test]
        public void GallifreyFallsExilesOnlyWhatItDamaged()
        {
            var game = new TestGame().Main();
            var safe = game.Put(1, Creature(3, 3, "Protection from red"));
            var ox = game.Put(1, Named("Ox", 5, 5));
            var spell = game.Put(0, Two("Gallifrey Falls"), ZoneType.Hand);
            game.GiveMana(0, "CCCCRR");
            game.Submit(new CastSpell(0, spell.InstanceId, 0));
            Finish(game);
            Assert.That((safe.DamageMarked, ox.DamageMarked), Is.EqualTo((0, 4)));
            Kill(game, safe, ox);
            Assert.That((safe.Zone, ox.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void LoreholdCommandFollowsItsOrder()
        {
            var game = new TestGame().Main();
            var command = game.Put(0, Real("Lorehold Command"), ZoneType.Hand);
            game.GiveMana(0, "CCCRW");
            game.Submit(new CastSpell(0, command.InstanceId, modes: new[] { 0, 1 }));
            Finish(game);
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((Stats(token), token.HasKeyword(Keyword.Haste), token.HasKeyword(Keyword.Indestructible)), Is.EqualTo(((4, 2), true, true)));
            var other = game.Put(0, Real("Lorehold Command"), ZoneType.Hand);
            Effects(game).MoveCard(token.InstanceId, ZoneType.Exile);
            var hand = game.Player(0).Hand.Count - 1;
            game.GiveMana(0, "CCCRW");
            game.Submit(new CastSpell(0, other.InstanceId, modes: new[] { 0, 3 }));
            Finish(game);
            Assert.That((game.State.Battlefield.Count(c => c.IsToken), game.Player(0).Hand.Count - hand), Is.EqualTo((0, 2)));
        }

        [Test]
        public void ElephantGrassDoesNotProtectPlaneswalkers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Elephant Grass"));
            var walker = game.Put(0, Planeswalker(5));
            var (rat, bear) = (game.Put(1, MockDecks.Creature("Rat", "{B}", "Rat", 1, 1)), game.Put(1, Bear));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((AttackError(game, rat, At(0)) == null, AttackError(game, rat, On(walker)) == null), Is.EqualTo((false, true)));
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(rat.InstanceId, On(walker)), new AttackDeclaration(bear.InstanceId, On(walker))));
            Assert.That(game.State.Combat.Attackers.Count, Is.EqualTo(2));
        }

        [Test]
        public void VanguardOfTheRestlessCountsEveryCastOfEveryCommander()
        {
            var game = new TestGame().Main();
            var vanguard = game.Put(0, Real("Vanguard of the Restless"));
            var (hero, sage) = (game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Human", "Partner", 1, 1), ZoneType.Command, isCommander: true),
                game.Put(0, MockDecks.Card("Sage", "{G}", "Legendary Creature — Elf", "Partner", 1, 1), ZoneType.Command, isCommander: true));
            Assert.That(Stats(vanguard), Is.EqualTo((2, 2)));
            game.GiveMana(0, "GGCCG");
            game.Submit(new CastSpell(0, hero.InstanceId));
            Assert.That(Stats(vanguard), Is.EqualTo((3, 3)), "It counts while the spell is on the stack.");
            HandOver(game, 1);
            game.Cast(1, TestCards.Counterspell, "UU", GameTarget.Card(hero.InstanceId));
            Finish(game, "Command", "command");
            Assert.That((hero.Zone, Stats(vanguard)), Is.EqualTo((ZoneType.Command, (3, 3))));
            HandOver(game, 0);
            game.Submit(new CastSpell(0, sage.InstanceId));
            Finish(game);
            game.Submit(new CastSpell(0, hero.InstanceId));
            Finish(game);
            Assert.That((hero.Zone, sage.Zone, Stats(vanguard)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, (5, 5))));
        }

        [Test]
        public void IllusionsOfGrandeurHurtsWhoeverHasItLast()
        {
            var game = new TestGame().Main();
            var illusions = game.Resolve(0, Real("Illusions of Grandeur"), "CCCU");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(60));
            Take(game, 1, illusions);
            Kill(game, illusions);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((60, 20)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FlickerformBringsBackTheCreatureWithItsAuras(bool isToken)
        {
            var game = new TestGame().Main();
            var bear = isToken ? game.State.GetCard(Effects(game).CreateTokens(0, Bear, 1, false).Single()) : game.Put(0, Bear);
            var (form, own, theirs, late) = (game.Put(0, Real("Flickerform")), game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")),
                game.Put(1, Aura("Enchant creature\nEnchanted creature gets +2/+0.")), game.Put(0, Aura("Enchant tapped creature")));
            bear.IsTapped = true;
            foreach (var aura in new[] { form, own, theirs, late }) Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            var sword = game.Put(0, Equipment("Equipped creature gets +5/+5.\nEquip {1}"));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            game.GiveMana(0, "CCWW");
            game.Use(0, form, "Exile");
            Finish(game);
            Assert.That((form.Zone, own.Zone, theirs.Zone, sword.Zone, sword.AttachedToId == null), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            var back = isToken ? ZoneType.Exile : ZoneType.Battlefield;
            Assert.That((form.Zone, own.Zone, theirs.Zone, late.Zone, theirs.ControllerId), Is.EqualTo((back, back, back, ZoneType.Exile, 1)));
            if (!isToken) Assert.That((bear.Zone, Stats(bear), form.AttachedToId.Value == bear.InstanceId), Is.EqualTo((ZoneType.Battlefield, (5, 3), true)));
        }

        [Test]
        public void GiantOxCrewsWithoutGrowing()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Real("Giant Ox"));
            var wagon = game.Put(0, MockDecks.Card("Wagon", "{2}", "Artifact — Vehicle", "Crew 6", 3, 3));
            game.Use(0, wagon, "Crew");
            Finish(game);
            Assert.That((wagon.IsCreature, ox.IsTapped, Stats(ox)), Is.EqualTo((true, true, (0, 6))));
        }

        [Test]
        public void HolyAvengerTakesOnlyAurasThatFit()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var (sword, bear) = (game.Put(0, Real("Holy Avenger")), game.Put(0, Bear));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            var (fits, land, black) = (game.Put(0, MockDecks.Card("Blessing", "{W}", "Enchantment — Aura", "Enchant creature"), ZoneType.Hand),
                game.Put(0, MockDecks.Card("Growth", "{G}", "Enchantment — Aura", "Enchant land"), ZoneType.Hand), game.Put(0, MockDecks.Card("Curse", "{B}", "Enchantment — Aura", "Enchant player"), ZoneType.Hand));
            game.Fight(bear, At(1));
            game.PassAround();
            for (var i = 0; i < 4 && game.State.PendingChoice == null; i++) game.PassAround();
            Assert.That(string.Join(",", game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => game.State.GetCard(o.CardId.Value).Name)), Is.EqualTo("Blessing"));
            game.Choose(0);
            Assert.That((fits.AttachedToId.Value == bear.InstanceId, land.Zone, black.Zone), Is.EqualTo((true, ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void HowlOfTheNightPackCountsEveryLandThatIsAForest()
        {
            var game = new TestGame().Main();
            var forest = game.Put(0, Forest);
            game.Put(0, MockDecks.Card("Grove", "", "Land — Island Forest", ""));
            game.Put(0, MockDecks.Card("Forest Path", "", "Land", ""));
            game.Cast(0, Real("Howl of the Night Pack"), "CCCCCCG");
            game.Put(0, Forest);
            Effects(game).MoveCard(forest.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(game.State.Battlefield.Count(c => c.IsToken), Is.EqualTo(2));
        }

        [Test]
        public void LaviniaDetainsWhatBecomesACreatureLater()
        {
            var game = new TestGame().Main();
            var mill = game.Put(1, MockDecks.Card("Mill", "{2}", "Artifact", "{T}: Add {C}.\nWhen a creature dies, you gain 1 life."));
            game.Resolve(0, Real("Lavinia of the Tenth"), "CCCWU");
            Finish(game);
            game.Main(1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Any(a => a.CardId == mill.InstanceId), Is.False);
            game.Resolve(1, Instant("Until end of turn, target artifact becomes a 4/4 artifact creature."), "G", On(mill));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((mill.IsCreature, AttackError(game, mill, At(0)) != null), Is.EqualTo((true, true)));
            Kill(game, game.Put(2, Bear));
            Assert.That(game.Player(1).Life, Is.EqualTo(41), "Triggered abilities still work.");
        }

        [Test]
        public void LaviniasDetentionEndsWhenTheTurnWouldHaveBegun()
        {
            var game = new TestGame().Main();
            var bear = game.Put(2, Bear);
            game.Resolve(0, Real("Lavinia of the Tenth"), "CCCWU");
            Finish(game);
            game.Main(1);
            game.Submit(new Concede(0));
            Finish(game);
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            Assert.That(AttackError(game, bear, At(1)) != null, Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 3);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            Assert.That(AttackError(game, bear, At(1)) == null, Is.True);
        }

        [Test]
        public void ZameckGuildmageCanDoItTwice()
        {
            var game = new TestGame().Main();
            var mage = game.Put(0, Real("Zameck Guildmage"));
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "GU");
                game.Use(0, mage, "enters with");
                Finish(game);
            }
            var bear = game.Resolve(0, Bear, "GG");
            Assert.That((Counters(bear), Counters(mage)), Is.EqualTo((2, 0)));
        }

        [Test]
        public void InTheTrenchesWorksOnlyOncePerGame()
        {
            var game = new TestGame().Main();
            var trenches = game.Put(0, Real("In the Trenches"));
            var bear = game.Put(1, Bear);
            game.GiveMana(0, "CCCCCWCCCCCW");
            game.Use(0, trenches, "Exile", On(bear));
            HandOver(game, 1);
            game.Resolve(1, Instant("Counter target activated or triggered ability."), "G", GameTarget.Ability(game.State.Stack[0].Id));
            Finish(game);
            HandOver(game, 0);
            Assert.That((bear.Zone, CanUse(game, trenches)), Is.EqualTo((ZoneType.Battlefield, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCCW");
            Assert.That(CanUse(game, trenches), Is.False);
        }

        [Test]
        public void InTheTrenchesExilesNothingWhenItIsGone()
        {
            var game = new TestGame().Main();
            var trenches = game.Put(0, Real("In the Trenches"));
            var bear = game.Put(1, Bear);
            game.GiveMana(0, "CCCCCW");
            game.Use(0, trenches, "Exile", On(bear));
            Effects(game).Destroy(new[] { trenches.InstanceId });
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void MindleecherLetsYouPlayTheCardsWhereverItIs()
        {
            var game = new TestGame().Main();
            game.Put(0, Named("Ox", 4, 4));
            var leecher = game.Put(0, Real("Mindleecher"), ZoneType.Hand);
            var (land, wolf, trick) = (game.PutOnTop(1, Forest), game.PutOnTop(2, Creature(1, 1, "Mutate {G}", "Wolf")), game.PutOnTop(3, Instant("You gain 2 life.")));
            game.GiveMana(0, "CCCCB");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == leecher.InstanceId && a.FaceIndex != 0));
            Finish(game, "Ox", "On top", "top", "Over");
            Assert.That((land.Zone, wolf.Zone, trick.Zone, land.IsHidden), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, true)));
            Take(game, 1, game.Player(0).Battlefield.Single(c => c.MergedCards.Count > 0));
            game.GiveMana(0, "GGG");
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0);
            Assert.That((actions.OfType<PlayLand>().Any(a => a.CardId == land.InstanceId), actions.OfType<CastSpell>().Any(a => a.CardId == trick.InstanceId)), Is.EqualTo((true, true)));
            Assert.That(actions.OfType<CastSpell>().Count(a => a.CardId == wolf.InstanceId && a.FaceIndex == 0), Is.GreaterThan(0));
            game.Main(1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<PlayLand>().Any(a => a.CardId == land.InstanceId), Is.False);
            HandOver(game, 0);
            game.GiveMana(0, "GGG");
            actions = LegalActionGenerator.GetLegalActions(game.State, 0);
            Assert.That((actions.OfType<CastSpell>().Any(a => a.CardId == wolf.InstanceId), actions.OfType<CastSpell>().Any(a => a.CardId == trick.InstanceId)), Is.EqualTo((false, true)), "Only at the usual time.");
        }

        [TestCase("U", true)]
        [TestCase("G", false)]
        public void SeedtimeCountsASpellThatIsStillOnTheStack(string color, bool again)
        {
            var game = new TestGame().Main();
            HandOver(game, 1);
            game.Cast(1, Instant("You gain 1 life.", "{" + color + "}"), color);
            HandOver(game, 0);
            game.Resolve(0, Real("Seedtime"), "CG");
            Finish(game);
            GoTo(game, TurnStep.EndStep, 0);
            for (var i = 0; i < 40 && game.State.Step != TurnStep.PrecombatMain; i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(again ? 0 : 1));
        }

        [Test]
        public void SeedtimeIsForYourOwnTurn()
        {
            var game = new TestGame().Main(1);
            var seedtime = game.Put(0, Real("Seedtime"), ZoneType.Hand);
            HandOver(game, 0);
            game.GiveMana(0, "CG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == seedtime.InstanceId), Is.False);
        }

        [Test]
        public void OctopusUmbraCountsFromWhenItCame()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Instant("Target creature has base power and toughness 1/1 until end of turn."), "G", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((2, 2)));
            var umbra = game.Put(0, Real("Octopus Umbra"));
            Effects(game).Attach(umbra.InstanceId, bear.InstanceId);
            Assert.That(Stats(bear), Is.EqualTo((9, 9)));
            game.Resolve(0, Instant("Target creature has base power and toughness 1/1 until end of turn."), "G", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((2, 2)));
            Kill(game, bear);
            Assert.That((bear.Zone, umbra.Zone, Stats(bear)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, (2, 2))));
        }

        /// <summary>Passes until somebody is asked something.</summary>
        private static void GoToQuestion(TestGame game)
        {
            for (var i = 0; i < 40 && game.State.PendingChoice == null; i++) game.Pass();
        }

        // ---------------------------------------------------------------- Places 10,390 to 10,500

        [Test]
        public void OathOfLilianaCountsAPlaneswalkerThatCameAndWent()
        {
            var game = new TestGame().Main();
            foreach (var _ in new int[2])
            {
                var walker = game.Resolve(0, Planeswalker(5), "G");
                Effects(game).MoveCard(walker.InstanceId, ZoneType.Hand);
            }
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Oath of Liliana"), "CCB");
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            var twin = game.Put(1, Bear);
            game.Resolve(0, Real("Oath of Liliana"), "CCB");
            Finish(game);
            Assert.That((twin.Zone, game.Player(0).Battlefield.Count(c => c.Name == "Oath of Liliana")), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.EndStep, 1);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [TestCase("strong", ZoneType.Battlefield)]
        [TestCase("weak", ZoneType.Graveyard)]
        [TestCase("too late", ZoneType.Graveyard)]
        [TestCase("no longer", ZoneType.Graveyard)]
        public void FlamewakePhoenixLooksTwice(string how, ZoneType zone)
        {
            var game = new TestGame().Main();
            var phoenix = game.Put(0, Real("Flamewake Phoenix"), ZoneType.Graveyard);
            var ox = game.Put(0, Named("Ox", how == "strong" || how == "no longer" ? 4 : 3, 4));
            game.GiveMana(0, "RRRR");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.GiveMana(0, "RRRR");
            Assert.That(game.State.Stack.Count, Is.EqualTo(how == "strong" || how == "no longer" ? 1 : 0));
            if (how == "too late") Shift(game, ox, 2);
            if (how == "no longer") Shift(game, ox, -2);
            Finish(game, "Pay", "Yes");
            Assert.That(phoenix.Zone, Is.EqualTo(zone));
        }

        [Test]
        public void FlamewakePhoenixHasToAttackWhenItCan()
        {
            var game = new TestGame().Main();
            var phoenix = game.Put(0, Real("Flamewake Phoenix"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0), "attack");
            phoenix.IsTapped = true;
            game.Submit(new DeclareAttackers(0));
        }

        [Test]
        public void MorticianBeetleGrowsBeforeTheAbilityResolves()
        {
            var game = new TestGame().Main();
            var beetle = game.Put(0, Real("Mortician Beetle"));
            var altar = game.Put(1, MockDecks.Card("Altar", "{1}", "Artifact", "Sacrifice a creature: You gain 5 life."));
            game.Put(1, Bear);
            HandOver(game, 1);
            game.Use(1, altar, "Sacrifice");
            Answer(game, "Bear");
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Answer(game, "Yes");
            Assert.That((Counters(beetle), game.Player(1).Life), Is.EqualTo((1, 40)));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(45));
        }

        [TestCase(2)]
        [TestCase(0)]
        public void BondOfInsightReturnsCardsThatWereJustMilled(int count)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            foreach (var card in new[] { TestCards.LightningBolt, TestCards.WrathOfGod, Bear, TestCards.Counterspell }) game.PutOnTop(0, card);
            var bond = game.Put(0, Real("Bond of Insight"), ZoneType.Hand);
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, bond.InstanceId));
            game.PassAround();
            Assert.That(game.State.Players.Select(p => p.Graveyard.Count), Is.EqualTo(new[] { 4, 4, 4, 4 }));
            Finish(game, count == 0 ? new[] { "Done", "Nothing", "no more", "Return nothing" } : new[] { "Lightning Bolt", "Wrath of God" });
            Assert.That((game.Player(0).Hand.Count, bond.Zone), Is.EqualTo((count, ZoneType.Exile)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WaveOfRatsReturnsAfterItHitAPlayer(bool isBlocked)
        {
            var game = new TestGame().Main();
            var rats = game.Put(0, Real("Wave of Rats"), ZoneType.Hand);
            game.GiveMana(0, "CCCCB");
            game.Submit(new CastSpell(0, rats.InstanceId, option: "Blitz"));
            Finish(game);
            var wall = game.Put(1, Named("Wall", 0, 9));
            game.Fight(rats, At(1), isBlocked ? new[] { wall } : new CardInstance[0]);
            GoTo(game, TurnStep.PostcombatMain, 0);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((rats.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((isBlocked ? ZoneType.Graveyard : ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ACopyOfABlitzedCreatureIsAnOrdinaryOne()
        {
            var game = new TestGame().Main();
            var rats = game.Put(0, Real("Wave of Rats"), ZoneType.Hand);
            game.GiveMana(0, "CCCCB");
            game.Submit(new CastSpell(0, rats.InstanceId, option: "Blitz"));
            Finish(game);
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(rats));
            var token = game.State.Battlefield.Single(c => c.IsToken);
            Assert.That((rats.HasKeyword(Keyword.Haste), token.HasKeyword(Keyword.Haste)), Is.EqualTo((true, false)));
            var hand = game.Player(0).Hand.Count;
            Kill(game, token);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            Kill(game, rats);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1), "The rats themselves draw however they die.");
        }

        [Test]
        public void TheBrokenSkyHelpsAllCreatureTokens()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            var siege = game.Resolve(0, Two("Invasion of Tolvada"), "CCCWB");
            Finish(game, "Bear", "P1");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Effects(game).AddCounters(siege.InstanceId, CounterType.Defense, -siege.GetCounters(CounterType.Defense));
            Finish(game, "Cast", "Yes", "The Broken Sky");
            Assert.That((siege.Zone, siege.Name), Is.EqualTo((ZoneType.Battlefield, "The Broken Sky")));
            var goat = game.State.GetCard(Effects(game).CreateTokens(0, Named("Goat", 0, 1), 1, false).Single());
            Assert.That((Stats(goat), goat.HasKeyword(Keyword.Lifelink), Stats(bear)), Is.EqualTo(((1, 1), true, (2, 2))));
        }

        [TestCase("moves")]
        [TestCase("falls off")]
        [TestCase("leaves")]
        public void SkyclavePickAxeHelpsWhoeverCarriesItThen(string how)
        {
            var game = new TestGame().Main();
            var (bear, ox) = (game.Put(0, Bear), game.Put(0, Named("Ox", 4, 4)));
            var axe = game.Resolve(0, Real("Skyclave Pick-Axe"), "G");
            Finish(game, "Bear");
            Assert.That(axe.AttachedToId.Value, Is.EqualTo(bear.InstanceId));
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (how == "moves") Effects(game).Attach(axe.InstanceId, ox.InstanceId);
            if (how == "falls off") Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
            if (how == "leaves") Effects(game).MoveCard(axe.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((Stats(bear), Stats(ox)), Is.EqualTo((how == "leaves" ? (4, 4) : (2, 2), how == "moves" ? (6, 6) : (4, 4))));
            Effects(game).Attach(axe.InstanceId, how == "moves" ? bear.InstanceId : ox.InstanceId);
            Assert.That(Stats(ox), Is.EqualTo(how == "moves" ? (6, 6) : (4, 4)), "Only the one that had it then.");
        }

        [Test]
        public void RixMaadiMakesEverybodyDiscardAtOnce()
        {
            var game = new TestGame().Main();
            var palace = game.Put(0, Real("Rix Maadi, Dungeon Palace"));
            game.GiveMana(0, "CBR");
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Use(0, palace, "discards");
            game.PassAround();
            Assert.That(AnswerFirst(game, () => game.State.Players.All(p => p.Graveyard.Count == 0), "Forest"), Is.EqualTo("0,1,2,3"));
            Assert.That(game.State.Players.Select((p, i) => hands[i] - p.Hand.Count), Is.EqualTo(new[] { 1, 1, 1, 1 }));
        }

        [Test]
        public void SurveyMechanCountsNamesOnce()
        {
            var game = new TestGame().Main();
            var mechan = game.Put(0, Real("Survey Mechan"));
            game.GiveMana(0, "CCCCCCC");
            foreach (var land in new[] { Forest, Forest, MockDecks.BasicLand('U') }) game.Put(0, land);
            Assert.That(CanUse(game, mechan), Is.False, "Two names make it {8}.");
            game.Put(0, MockDecks.Card("Quarry", "", "Land", "{T}: Add {C}."));
            Assert.That(CanUse(game, mechan), Is.True);
            game.Use(0, mechan, "damage", At(1), At(0));
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((mechan.Zone, game.Player(1).Life, game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 37, 43, 3)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WindsOfRebukeNeedsItsTarget(bool isThere)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Winds of Rebuke"), "CU", On(bear));
            if (!isThere) Effects(game).MoveCard(bear.InstanceId, ZoneType.Exile);
            Finish(game);
            Assert.That((bear.Zone, game.Player(2).Graveyard.Count), Is.EqualTo(isThere ? (ZoneType.Hand, 2) : (ZoneType.Exile, 0)));
        }

        [Test]
        public void CurseOfSurveillanceLetsItsControllerChoose()
        {
            var game = new TestGame().Main();
            Effects(game).AttachToPlayer(game.Put(0, Real("Curse of Surveillance")).InstanceId, 1);
            Effects(game).AttachToPlayer(game.Put(2, MockDecks.Card("Hex", "{B}", "Enchantment — Aura Curse", "Enchant player")).InstanceId, 1);
            Effects(game).AttachToPlayer(game.Put(2, MockDecks.Card("Hex", "{B}", "Enchantment — Aura Curse", "Enchant player")).InstanceId, 3);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var hand = game.Player(0).Hand.Count;
            game.Notice();
            Assert.That((game.State.DecisionPlayerId, game.Options.Any(o => o.Contains("P1"))), Is.EqualTo((0, false)));
            Finish(game, "P0", "Done", "No");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void IdentityThiefCopiesWhatACloneHasCopied()
        {
            var game = new TestGame().Main();
            var thief = game.Put(0, Real("Identity Thief"));
            game.Put(1, MockDecks.Card("Imp", "{1}{B}", "Creature — Imp", "Flying\nWhenever this creature attacks, you gain 50 life.\nAt the beginning of your end step, you gain 1 life.", 2, 1));
            var clone = game.Put(1, Real("Clone"), ZoneType.Hand);
            game.Main(1);
            game.GiveMana(1, "CCCU");
            game.Submit(new CastSpell(1, clone.InstanceId));
            Finish(game, "Imp", "Yes");
            Assert.That(clone.Name, Is.EqualTo("Imp"));
            Effects(game).AddCounters(clone.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Main(0);
            Effects(game).AddCounters(thief.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Attack((thief, At(1)));
            game.Notice();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == clone.InstanceId));
            Finish(game, "Yes", "Exile");
            Assert.That((clone.Zone, thief.Name, Stats(thief), thief.HasKeyword(Keyword.Flying), IsAttacking(game, thief), game.Player(0).Life), Is.EqualTo((ZoneType.Exile, "Imp", (3, 2), true, true, 40)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Cast nothing", "No");
            // P1 has gained 2 life in their own end step before, and lost 3.
            Assert.That((clone.Zone, clone.ControllerId, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 1, 41, 39)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(thief.Name, Is.EqualTo("Identity Thief"));
        }

        [Test]
        public void ConfirmSuspicionsNeedsItsSpell()
        {
            var game = new TestGame().Main(1);
            var spells = Enumerable.Range(0, 2).Select(_ => game.Cast(1, Instant("You gain 3 life."), "G")).ToList();
            HandOver(game, 0);
            game.Cast(0, Real("Confirm Suspicions"), "CCCUU", GameTarget.Card(spells[1].InstanceId));
            Effects(game).TakeFromStack(spells[1].InstanceId, ZoneType.Hand);
            game.PassAround();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(0));
            HandOver(game, 0);
            game.Cast(0, Real("Confirm Suspicions"), "CCCUU", GameTarget.Card(spells[0].InstanceId));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Clue"))), Is.EqualTo((40, 3)));
        }

        [TestCase(2, true, 2, 4)]
        [TestCase(3, true, 3, 4)]
        [TestCase(3, false, 3, 0)]
        public void BlizzardBrawlChecksTheSnowLate(int snow, bool isThere, int power, int damage)
        {
            var game = new TestGame().Main();
            var (bear, ox) = (game.Put(0, Bear), game.Put(1, Named("Ox", 4, 9)));
            game.Cast(0, Real("Blizzard Brawl"), "G", On(bear), On(ox));
            for (var i = 0; i < snow; i++) game.Put(0, MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", ""));
            if (!isThere) Effects(game).MoveCard(ox.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((bear.Zone, snow == 3 ? bear.Power : power, bear.DamageMarked), Is.EqualTo((snow == 3 ? ZoneType.Battlefield : ZoneType.Graveyard, power, snow == 3 ? damage : bear.DamageMarked)));
            Assert.That(ox.DamageMarked, Is.EqualTo(isThere ? power : 0));
        }

        [Test]
        public void RowansTalentIsOnlyForThePlaneswalkerItEnchants()
        {
            var game = new TestGame().Main();
            var (walker, other) = (game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Jace", "+1: You gain 3 life.", loyalty: 3)), game.Put(0, MockDecks.Card("Other", "{3}", "Legendary Planeswalker — Chandra", "+1: You gain 3 life.", loyalty: 3)));
            Effects(game).Attach(game.Put(0, Aura("Enchant planeswalker")).InstanceId, other.InstanceId);
            Effects(game).Attach(game.Put(0, Real("Rowan's Talent")).InstanceId, walker.InstanceId);
            Assert.That((walker.Effective.Activated.Count, other.Effective.Activated.Count), Is.EqualTo((2, 1)));
            game.Use(0, other, "gain");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            game.Use(0, walker, "gain");
            Finish(game);
            Assert.That((game.Player(0).Life, walker.Loyalty, CanUse(game, walker)), Is.EqualTo((49, 4, false)));
        }

        [Test]
        public void DungroveElderIsAsLargeInEveryZone()
        {
            var game = new TestGame().Main();
            var elders = new[] { ZoneType.Battlefield, ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile }.Select(z => game.Put(0, Real("Dungrove Elder"), z)).ToList();
            game.Put(0, Forest);
            game.Put(0, MockDecks.Card("Grove", "", "Land — Island Forest", ""));
            game.Put(0, MockDecks.Card("Forest Path", "", "Land", ""));
            game.Put(1, Forest);
            Assert.That(string.Join(" ", elders.Select(e => e.Power + "/" + e.Toughness)), Is.EqualTo("2/2 2/2 2/2 2/2"));
        }

        [Test]
        public void MadAuntieHelpsEveryGoblinButHerself()
        {
            var game = new TestGame().Main();
            var (auntie, twin) = (game.Put(0, Real("Mad Auntie")), game.Put(0, Real("Mad Auntie")));
            var trap = game.Put(0, MockDecks.Card("Trap", "{1}", "Kindred Artifact — Goblin", ""));
            Assert.That(Stats(twin), Is.EqualTo((3, 3)));
            game.AssertRejected(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == auntie.InstanceId).Select(a => new ActivateAbility(0, a.CardId, a.AbilityIndex, targets: new[] { On(auntie) })).First(), "");
            game.Use(0, auntie, "Regenerate", On(trap));
            Finish(game);
            Kill(game, trap);
            Assert.That((trap.Zone, trap.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
            game.Use(0, twin, "Regenerate", On(auntie));
            Finish(game);
            Kill(game, auntie);
            Assert.That(auntie.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ImplementOfImprovementDrawsBeforeItHeals()
        {
            var game = new TestGame().Main();
            var implement = game.Put(0, Real("Implement of Improvement"));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "W");
            game.Use(0, implement, "gain");
            game.Notice();
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((1, 40)));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            Kill(game, game.Put(0, Real("Implement of Improvement")));
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void RummagingGoblinNeedsACardToDiscard()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Real("Rummaging Goblin"));
            Assert.That(CanUse(game, goblin), Is.True);
            EmptyHand(game, 0);
            Assert.That(CanUse(game, goblin), Is.False);
        }

        [Test]
        public void InvigoratedRampageGivesTheOtherTargetNoMore()
        {
            var game = new TestGame().Main();
            var (bear, ox) = (game.Put(0, Bear), game.Put(0, Named("Ox", 4, 4)));
            var spell = game.Put(0, Real("Invigorated Rampage"), ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear), On(ox) }, modes: new[] { 1 }));
            Effects(game).MoveCard(ox.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Trample)), Is.EqualTo(((4, 2), true)));
        }

        [TestCase("Reach", false)]
        [TestCase("Flying", true)]
        public void SilhanaLedgewalkerIsBlockedOnlyByFlyers(string keyword, bool can)
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Real("Silhana Ledgewalker"));
            var spider = game.Put(1, Creature(2, 4, keyword));
            var wall = game.Put(1, Named("Wall", 0, 4));
            game.Attack((elf, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            Assert.That(CanBlock(game, wall, elf), Is.False);
            Assert.That(CanBlock(game, spider, elf), Is.EqualTo(can));
        }

        [TestCase(6, false)]
        [TestCase(7, true)]
        public void WheelOfPotentialLetsEverybodyPlayTheirOwnCards(int energy, bool canPlay)
        {
            var game = new TestGame().Main();
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 4);
            var theirs = game.Put(1, Bear, ZoneType.Hand);
            var stays = game.Player(2).Hand.Count;
            var wheel = game.Put(0, Real("Wheel of Potential"), ZoneType.Hand);
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.GiveMana(0, "CCR");
            game.Submit(new CastSpell(0, wheel.InstanceId));
            game.PassAround();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                var isAboutHand = game.State.PendingChoice.Type == ChoiceType.YesOrNo;
                if (isAboutHand) Assert.That(game.State.Players.Sum(p => p.Exile.Count), Is.EqualTo(0), "Everybody decides first.");
                var options = game.Options;
                game.Choose(isAboutHand ? (game.State.DecisionPlayerId == 2 ? 1 : 0) : System.Math.Max(0, options.FindIndex(o => o.Contains(energy.ToString()))));
            }
            Assert.That((game.Player(0).GetCounters(CounterType.Energy), game.Player(0).Hand.Count, game.Player(1).Hand.Count, game.Player(2).Hand.Count), Is.EqualTo((7 - energy, energy, energy, stays)));
            Assert.That((land.Zone, theirs.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            bool CanStillPlay() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == land.InstanceId);
            Assert.That(CanStillPlay(), Is.EqualTo(canPlay));
            game.Main(1);
            game.GiveMana(1, "GG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == theirs.InstanceId), Is.False, "\"You\" is the player who cast the Wheel.");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(CanStillPlay(), Is.EqualTo(canPlay));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(CanStillPlay(), Is.False);
        }

        [Test]
        public void HorobiDestroysBeforeTheSpellResolves()
        {
            var game = new TestGame().Main();
            var horobi = game.Put(0, Real("Horobi, Death's Wail"));
            var (bear, ox) = (game.Put(0, Bear), game.Put(1, Named("Ox", 4, 4)));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Instant("Target creature gets +9/+9 until end of turn. Draw a card."), "G", On(bear));
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, hand)));
            var sword = game.Put(1, Equipment("Equip {0}"));
            game.Main(1);
            game.Use(1, sword, "Equip", On(ox));
            Finish(game);
            Assert.That((ox.Zone, sword.AttachedToId == null, horobi.Zone), Is.EqualTo((ZoneType.Graveyard, true, ZoneType.Battlefield)));
        }

        [Test]
        public void BoostedSloopWatchesAllYourAttacks()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Boosted Sloop"));
            var bears = Enumerable.Range(0, 2).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack((bears[0], At(1)), (bears[1], At(2)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var (hand, library) = (game.Player(0).Hand.Count, game.Player(0).Library.Count);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, library - game.Player(0).Library.Count, game.Player(0).Graveyard.Count), Is.EqualTo((0, 1, 1)));
        }

        [TestCase("{X}{G}", 3, true)]
        [TestCase("{X}{G}", 4, false)]
        public void SpellQuellerLooksAtTheChosenX(string cost, int x, bool canTarget)
        {
            var game = new TestGame().Main(1);
            var hydra = game.Put(1, MockDecks.Card("Hydra", cost, "Creature — Hydra", "This spell can't be countered.\nThis creature enters with X +1/+1 counters on it.", 1, 1), ZoneType.Hand);
            game.GiveMana(1, "CCCCG");
            game.Submit(new CastSpell(1, hydra.InstanceId, x: x));
            HandOver(game, 0);
            var queller = game.Cast(0, Real("Spell Queller"), "CWU");
            game.PassAround();
            game.Notice();
            Assert.That(game.State.Stack.Count(i => i.Ability != null) + (game.State.PendingChoice != null ? 1 : 0) > 0, Is.EqualTo(canTarget));
            Finish(game, "Hydra");
            Assert.That(hydra.Zone, Is.EqualTo(canTarget ? ZoneType.Exile : ZoneType.Battlefield));
            if (!canTarget) return;
            Kill(game, queller);
            Finish(game, "Cast", "Yes");
            Assert.That((hydra.Zone, Stats(hydra)), Is.EqualTo((ZoneType.Battlefield, (1, 1))));
        }

        [Test]
        public void SpellQuellerExilesForGoodWhenItLeavesFirst()
        {
            var game = new TestGame().Main(1);
            var bear = game.Cast(1, Bear, "GG");
            HandOver(game, 0);
            var queller = game.Cast(0, Real("Spell Queller"), "CWU");
            game.PassAround();
            Answer(game, "Bear");
            Assert.That((queller.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 2)));
            Effects(game).Destroy(new[] { queller.InstanceId });
            game.Notice();
            Finish(game, "Cast", "Yes");
            Assert.That((bear.Zone, queller.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void PyreticChargeIsForTheCreaturesOfThatMoment()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var bear = game.Put(0, Bear);
            var charge = game.Put(0, Real("Pyretic Charge"), ZoneType.Hand);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            game.GiveMana(0, "CCCCR");
            game.Submit(new CastSpell(0, charge.InstanceId));
            Finish(game);
            var late = game.Put(0, Bear);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, Stats(bear), Stats(late)), Is.EqualTo((4, 4, (5, 2), (2, 2))));
        }

        [Test]
        public void GwafaHazidsBribesNeedAGwafaHazid()
        {
            var game = new TestGame().Main();
            var gwafa = game.Put(0, Real("Gwafa Hazid, Profiteer"));
            var (bear, ox) = (game.Put(1, Bear), game.Put(1, Named("Ox", 4, 4)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
            var hand = game.Player(1).Hand.Count;
            HandOver(game, 0);
            game.GiveMana(0, "WU");
            game.Use(0, gwafa, "bribery", On(bear));
            Finish(game);
            Assert.That((bear.GetCounters("bribery"), game.Player(1).Hand.Count - hand, IsAttacking(game, bear)), Is.EqualTo((1, 1, true)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
            Assert.That((bear.HasKeyword(Keyword.CannotAttack), bear.HasKeyword(Keyword.CannotBlock), ox.HasKeyword(Keyword.CannotAttack)), Is.EqualTo((true, true, false)));
            Kill(game, gwafa);
            Assert.That((bear.HasKeyword(Keyword.CannotAttack), bear.GetCounters("bribery")), Is.EqualTo((false, 1)));
            game.Put(2, Real("Gwafa Hazid, Profiteer"));
            Assert.That(bear.HasKeyword(Keyword.CannotAttack), Is.True);
        }

        [Test]
        public void AngrathHurtsAlsoWithoutACardToDiscard()
        {
            var game = new TestGame().Main();
            var angrath = game.Put(0, Real("Angrath, the Flame-Chained"));
            EmptyHand(game, 1);
            game.Use(0, angrath, "discards");
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 38, 38 }));
        }

        [Test]
        public void BalinDealsAsMuchDamageAsWasDiscarded()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            game.Player(0).HasEnduringStory = true;
            // Nobody draws anything, but three cards were discarded.
            game.Put(1, Enchantment("Players can't draw cards."));
            game.Resolve(0, Real("Balin, Loremaster"), "CCCRR");
            Finish(game, "Yes");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, game.Player(1).Life), Is.EqualTo((0, 3, 37)));
        }

        [TestCase(2, 5, false)]
        [TestCase(5, 2, true)]
        public void AngrathChecksTheManaValueAtTheEndStep(int now, int later, bool isSacrificed)
        {
            var game = new TestGame().Main();
            var angrath = game.Put(0, Real("Angrath, the Flame-Chained"));
            var shifter = game.Put(1, MockDecks.Creature("Shifter", "{" + now + "}", "Beast", 2, 2));
            var model = game.Put(1, MockDecks.Creature("Model", "{" + later + "}", "Beast", 2, 2));
            game.Use(0, angrath, "Gain control", On(shifter));
            Finish(game);
            Assert.That((shifter.ControllerId, shifter.HasKeyword(Keyword.Haste)), Is.EqualTo((0, true)));
            game.Resolve(0, Instant("Target creature becomes a copy of another target creature."), "G", On(shifter), On(model));
            Finish(game);
            Assert.That(shifter.ManaValue, Is.EqualTo(later));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(shifter.Zone, Is.EqualTo(isSacrificed ? ZoneType.Graveyard : ZoneType.Battlefield));
        }

        [TestCase("no target", ZoneType.Hand)]
        [TestCase("target", ZoneType.Graveyard)]
        [TestCase("cost", ZoneType.Hand)]
        [TestCase("paid cost", ZoneType.Graveyard)]
        [TestCase("sorcery", ZoneType.Graveyard)]
        [TestCase("only in combat", ZoneType.Hand)]
        [TestCase("land", ZoneType.Battlefield)]
        public void WildEvocationCastsWhateverItCan(string what, ZoneType zone)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Wild Evocation"));
            game.AdvanceTo(TurnStep.EndStep, 0);
            EmptyHand(game, 1);
            var text = what.EndsWith("target") ? "Destroy target creature." : what.EndsWith("cost") ? "As an additional cost to cast this spell, sacrifice a creature.\nYou gain 3 life."
                : what.StartsWith("only") ? "Cast this spell only during combat.\nYou gain 3 life." : "You gain 3 life.";
            var card = game.Put(1, what == "land" ? Forest : what == "sorcery" ? Sorcery(text) : Instant(text), ZoneType.Hand);
            if (what == "target") game.Put(2, Bear);
            if (what == "paid cost") game.Put(1, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game);
            Assert.That(card.Zone, Is.EqualTo(zone));
            Assert.That(game.State.Battlefield.Count(c => c.Name == "Bear"), Is.EqualTo(0));
        }

        [TestCase(TurnStep.PrecombatMain, 4)]
        [TestCase(TurnStep.BeginningOfCombat, 2)]
        [TestCase(TurnStep.PostcombatMain, 4)]
        public void MightOfOldKrosaAsksWhenItWasCast(TurnStep step, int more)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            if (step != TurnStep.PrecombatMain) game.AdvanceTo(step, 0);
            game.Resolve(0, Real("Might of Old Krosa"), "G", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((2 + more, 2 + more)));
        }

        [Test]
        public void ACopyOfMightOfOldKrosaWasNotCast()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var might = game.Cast(0, Real("Might of Old Krosa"), "G", On(bear));
            game.Resolve(0, Instant("Copy target instant or sorcery spell."), "G", GameTarget.Card(might.InstanceId));
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((8, 8)));
        }

        [TestCase("UC", 1, true)]
        [TestCase("CC", 3, false)]
        [TestCase("U", 2, true)]
        public void MetallicRebukeNeedsBlueMana(string mana, int artifacts, bool can)
        {
            var game = new TestGame().Main(1);
            game.Cast(1, Bear, "GG");
            HandOver(game, 0);
            for (var i = 0; i < artifacts; i++) game.Put(0, Artifact("Stone"));
            var rebuke = game.Put(0, Real("Metallic Rebuke"), ZoneType.Hand);
            game.GiveMana(0, mana);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == rebuke.InstanceId), Is.EqualTo(can));
        }

        [Test]
        public void EzzarootChannelerCountsOnlyWhatYouGained()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ezzaroot Channeler"));
            Effects(game).ChangeLife(0, -3);
            Effects(game).ChangeLife(0, 4);
            var (ox, elk, rock) = (game.Put(0, MockDecks.Creature("Ox", "{4}{G}", "Ox", 4, 4), ZoneType.Hand), game.Put(0, MockDecks.Creature("Elk", "{3}{G}{G}", "Elk", 4, 4), ZoneType.Hand), game.Put(0, Artifact("Rock", 1), ZoneType.Hand));
            game.GiveMana(0, "G");
            var castable = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(a => a.CardId).ToList();
            Assert.That((castable.Contains(ox.InstanceId), castable.Contains(elk.InstanceId), castable.Contains(rock.InstanceId)), Is.EqualTo((true, false, true)));
            Effects(game).ChangeLife(0, 5);
            castable = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(a => a.CardId).ToList();
            Assert.That(castable.Contains(elk.InstanceId), Is.False, "The two green mana stay.");
        }

        [Test]
        public void LoseFocusIsCopiedAlsoWhenItIsGone()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Enchantment("Whenever you cast a spell, you gain 1 life."));
            var bears = Enumerable.Range(0, 1).Select(_ => game.Cast(1, Bear, "GG")).ToList();
            HandOver(game, 0);
            var focus = game.Put(0, Real("Lose Focus"), ZoneType.Hand);
            game.GiveMana(0, "CUUU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Last(a => a.CardId == focus.InstanceId));
            Answer(game, "Bear", "Replicate", "2", "Yes");
            HandOver(game, 1);
            game.Cast(1, TestCards.Counterspell, "UU", GameTarget.Card(focus.InstanceId));
            game.PassAround();
            Assert.That(focus.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game, "Keep", "Don't pay", "No");
            Assert.That((bears[0].Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 41)));
        }

        [Test]
        public void ScholarOfTheAgesReturnsAtMostTwoCards()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { TestCards.LightningBolt, TestCards.Counterspell, TestCards.WrathOfGod, TestCards.Cultivate }) game.Put(0, card, ZoneType.Graveyard);
            game.Resolve(0, Real("Scholar of the Ages"), "CCCCCUU");
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count), Is.EqualTo((2, 2)));
        }

        [TestCase("nothing", 0)]
        [TestCase("dungeon", 0)]
        [TestCase("initiative", 1)]
        [TestCase("both", 2)]
        [TestCase("lost", 0)]
        public void ImoenAsksForTheInitiativeTwice(string what, int cards)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Imoen, Mystic Trickster"));
            if (what == "both" || what == "dungeon") game.Player(0).CompletedDungeons.Add("Lost Mine of Phandelver");
            if (what != "nothing" && what != "dungeon") game.Resolve(0, Sorcery("You take the initiative."), "G");
            Finish(game);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(what == "nothing" || what == "dungeon" ? 0 : 1));
            if (what == "lost") game.State.InitiativeId = 1;
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MysteriosIllusionsStayWhenHeLeavesFirst(bool isEarly)
        {
            var game = new TestGame().Main();
            game.Put(0, Named("Thug", 1, 1, "Villain"));
            Effects(game).CreateTokens(0, Named("Fake", 1, 1, "Villain"), 1, false);
            var mysterio = game.Cast(0, Real("Mysterio, Master of Illusion"), "CCCU");
            game.PassAround();
            if (isEarly) Effects(game).MoveCard(mysterio.InstanceId, ZoneType.Hand);
            Finish(game);
            int Illusions() => game.Player(0).Battlefield.Count(c => c.Effective.HasType("Illusion"));
            Assert.That(Illusions(), Is.EqualTo(isEarly ? 1 : 2));
            if (!isEarly) Effects(game).MoveCard(mysterio.InstanceId, ZoneType.Hand);
            Finish(game);
            Assert.That(Illusions(), Is.EqualTo(isEarly ? 1 : 0));
        }

        [Test]
        public void TargetsOfThatPlayerBelongToTheOneWhoWasChosen()
        {
            var game = new TestGame().Main();
            var graves = Enumerable.Range(0, 3).Select(i => game.Put(i, Bear, ZoneType.Graveyard)).ToList();
            var ox = game.Put(2, Named("Ox", 4, 4));
            foreach (var (name, mana, modes, first) in new[] { ("Gaea's Blessing", "CG", new int[0], new GameTarget[0]), ("Quandrix Command", "CGU", new[] { 0, 3 }, new[] { On(ox) }) })
            {
                var spell = game.Put(0, Real(name), ZoneType.Hand);
                game.GiveMana(0, mana);
                CastSpell Cast(CardInstance card) => new CastSpell(0, spell.InstanceId, targets: first.Concat(new[] { At(1), On(card) }).ToArray(), modes: modes.Length == 0 ? null : modes);
                game.AssertRejected(Cast(graves[0]), "their graveyard");
                game.AssertRejected(Cast(graves[2]), "their graveyard");
                game.Submit(Cast(graves[1]));
                Finish(game);
                Assert.That(graves.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Library, ZoneType.Graveyard }), name);
                Effects(game).MoveCard(graves[1].InstanceId, ZoneType.Graveyard);
            }
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Hand));
            // Whoever is asked for the targets sees only what fits.
            var last = game.Put(0, Real("Gaea's Blessing"), ZoneType.Hand);
            game.GiveMana(0, "CG");
            game.Submit(new CastSpell(0, last.InstanceId));
            game.Choose(game.Options.IndexOf("P2"));
            Assert.That(game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => o.CardId.Value), Is.EqualTo(new[] { graves[2].InstanceId }));
        }

        [Test]
        public void YoseiLeavesWhatAnotherPlayerControlsByThen()
        {
            var game = new TestGame().Main();
            var yosei = game.Put(0, Real("Yosei, the Morning Star"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(i == 2 ? 2 : 1, Bear)).ToList();
            Effects(game).Destroy(new[] { yosei.InstanceId });
            game.Notice();
            game.Choose(game.Options.FindIndex(o => o.Contains("P1")));
            Assert.That(game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => o.CardId.Value), Is.EquivalentTo(bears.Take(2).Select(b => b.InstanceId)));
            Answer(game, "Bear");
            Take(game, 2, bears[0]);
            Finish(game);
            Assert.That(bears.Select(b => b.IsTapped), Is.EqualTo(new[] { false, true, false }));
        }

        [TestCase("all")]
        [TestCase("no permanents")]
        [TestCase("no player")]
        public void YoseiDoesWhatItStillCan(string how)
        {
            var game = new TestGame().Main();
            var yosei = game.Put(0, Real("Yosei, the Morning Star"));
            var bears = Enumerable.Range(0, 2).Select(_ => game.Put(1, Bear)).ToList();
            var rock = game.Put(1, Artifact("Rock"));
            rock.IsTapped = true;
            Effects(game).Destroy(new[] { yosei.InstanceId });
            game.Notice();
            game.Choose(game.Options.FindIndex(o => o.Contains("P1")));
            Answer(game, "Bear");
            if (how == "no permanents") Effects(game).MoveCards(bears.Select(b => b.InstanceId).ToList(), ZoneType.Hand);
            if (how == "no player") game.Put(1, Enchantment("You have hexproof."));
            Finish(game);
            Assert.That(bears.Count(b => b.IsTapped), Is.EqualTo(how == "no permanents" ? 0 : 2));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(rock.IsTapped, Is.EqualTo(how != "no player"));
        }

        [Test]
        public void YoseiSkipsOneUntapStepEachTime()
        {
            var game = new TestGame().Main();
            var rock = game.Put(1, Artifact("Rock"));
            rock.IsTapped = true;
            for (var i = 0; i < 2; i++)
            {
                Effects(game).Destroy(new[] { game.Put(0, Real("Yosei, the Morning Star")).InstanceId });
                Finish(game, "P1");
            }
            foreach (var isTapped in new[] { true, true, false })
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                Assert.That(rock.IsTapped, Is.EqualTo(isTapped));
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
        }

        [Test]
        public void MaralenStopsEveryDraw()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Maralen of the Mornsong"));
            var hand = game.Player(1).Hand.Count;
            Effects(game).MoveCards(game.Player(1).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.AdvanceTo(TurnStep.Draw, 1);
            Finish(game);
            Assert.That((game.Player(1).HasLost, game.Player(1).Life, game.Player(1).Hand.Count), Is.EqualTo((false, 37, hand)));
            HandOver(game, 2);
            var before = game.Player(2).Hand.Count;
            game.Resolve(2, Instant("Draw two cards.", "{0}"), "");
            Assert.That(game.Player(2).Hand.Count, Is.EqualTo(before));
            game.AdvanceTo(TurnStep.Draw, 2);
            var wish = game.Player(2).Library.Last();
            var number = game.Player(2).Library.Count;
            Finish(game);
            Assert.That((game.Player(2).Life, number - game.Player(2).Library.Count, wish.OwnerId), Is.EqualTo((37, 1, 2)));
        }

        [Test]
        public void DepalaTriggersOnlyWhenItReallyTaps()
        {
            var game = new TestGame().Main();
            var depala = game.Put(0, Real("Depala, Pilot Exemplar"));
            EmptyHand(game, 0);
            foreach (var card in new[] { Forest, Named("Dwarf", 1, 1, "Dwarf"), MockDecks.Card("Wagon", "{2}", "Artifact — Vehicle", "Crew 1", 3, 3), Bear }) game.PutOnTop(0, card);
            game.GiveMana(0, "CCCC");
            game.Resolve(0, Instant("Tap target creature.", "{0}"), "", On(depala));
            Assert.That(game.State.PendingChoice != null || game.State.Stack.Count > 0, Is.True);
            Finish(game, "4");
            Assert.That((string.Join(",", game.Player(0).Hand.Select(c => c.Name).OrderBy(n => n)), game.Player(0).ManaPool.Total), Is.EqualTo(("Dwarf,Wagon", 0)));
            game.Resolve(0, Instant("Tap target creature.", "{0}"), "", On(depala));
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 0)));
        }

        [TestCase("nothing", 40)]
        [TestCase("land", 40)]
        [TestCase("token", 20)]
        [TestCase("warp countered", 20)]
        public void AlpharaelKnowsTheVoid(string what, int life)
        {
            var game = new TestGame().Main();
            var alpharael = game.Put(0, Real("Alpharael, Stonechosen"));
            if (what == "land") Effects(game).MoveCard(game.Put(0, Forest).InstanceId, ZoneType.Hand);
            if (what == "token") Effects(game).MoveCard(Effects(game).CreateTokens(2, Bear, 1, false).Single(), ZoneType.Exile);
            if (what == "warp countered")
            {
                var spell = game.Put(0, MockDecks.Card("Drone", "{5}", "Creature — Drone", "Warp {G}", 2, 2), ZoneType.Hand);
                game.GiveMana(0, "G");
                game.Submit(new CastSpell(0, spell.InstanceId, option: "Warp"));
                HandOver(game, 1);
                game.Resolve(1, TestCards.Counterspell, "UU", GameTarget.Card(spell.InstanceId));
                Finish(game);
                HandOver(game, 0);
            }
            game.Attack((alpharael, At(1)));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [Test]
        public void WerewolvesStayBlockedWhenKruinOutlawTurns()
        {
            var game = new TestGame().Main();
            var outlaw = game.Put(0, Two("Kruin Outlaw"));
            var wolf = game.Put(0, Named("Wolf", 2, 2, "Werewolf"));
            var wall = game.Put(1, Named("Wall", 0, 9));
            Assert.That(wolf.HasKeyword(Keyword.Menace), Is.False);
            game.Attack((wolf, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, wolf.InstanceId)));
            Effects(game).Transform(outlaw.InstanceId);
            Assert.That((outlaw.Name, wolf.HasKeyword(Keyword.Menace)), Is.EqualTo(("Terror of Kruin Pass", true)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, wall.DamageMarked), Is.EqualTo((40, 2)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CartoucheOfSolidarityFallsOffWhenTheCreatureChangesSides(bool takesBoth)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var cartouche = game.Resolve(0, Real("Cartouche of Solidarity"), "W", On(bear));
            Finish(game);
            Assert.That((cartouche.AttachedToId.Value == bear.InstanceId, Stats(bear), game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((true, (3, 3), 1)));
            // Both at once, as with an effect that gives away several permanents.
            foreach (var card in takesBoth ? new[] { bear, cartouche } : new[] { bear }) Effects(game).Attach(game.Put(1, Aura("Enchant permanent\nYou control enchanted permanent.")).InstanceId, card.InstanceId);
            game.Notice();
            Assert.That(cartouche.Zone, Is.EqualTo(takesBoth ? ZoneType.Battlefield : ZoneType.Graveyard));
        }

        [Test]
        public void SarulfWatchesWhoControlledThePermanent()
        {
            var game = new TestGame().Main();
            var sarulf = game.Put(0, Real("Sarulf, Realm Eater"));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            Take(game, 1, mine);
            Take(game, 0, theirs);
            Kill(game, mine);
            // Together with the Aura that P1 had on it.
            Assert.That(Counters(sarulf), Is.EqualTo(2));
            Kill(game, theirs);
            Assert.That(Counters(sarulf), Is.EqualTo(2), "P0 controlled it and the Aura.");
        }

        [TestCase("no counters")]
        [TestCase("gone")]
        [TestCase("no")]
        [TestCase("yes")]
        public void SarulfEatsOnlyWithCounters(string how)
        {
            var game = new TestGame().Main(3);
            var sarulf = game.Put(0, Real("Sarulf, Realm Eater"));
            Effects(game).AddCounters(sarulf.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(sarulf.InstanceId, "oil", 1);
            sarulf.DamageMarked = 4;
            var (bear, ox, land) = (game.Put(1, Bear), game.Put(0, MockDecks.Creature("Ox", "{3}", "Ox", 4, 4)), game.Put(1, Forest));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            sarulf.DamageMarked = 4;
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (how == "no counters") Effects(game).AddCounters(sarulf.InstanceId, CounterType.PlusOnePlusOne, -1);
            if (how == "no counters") sarulf.DamageMarked = 0;
            if (how == "no counters") Effects(game).AddCounters(sarulf.InstanceId, CounterType.PlusOnePlusOne, -1);
            if (how == "gone") Effects(game).MoveCard(sarulf.InstanceId, ZoneType.Hand);
            Finish(game, how == "no" ? "No" : "Yes", how == "no" ? "Don't" : "Remove");
            Assert.That((bear.Zone, ox.Zone, land.Zone), Is.EqualTo((how == "yes" ? ZoneType.Exile : ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That(sarulf.Zone, Is.EqualTo(how == "yes" ? ZoneType.Graveyard : how == "gone" ? ZoneType.Hand : ZoneType.Battlefield));
            if (how == "no counters") Assert.That(sarulf.GetCounters("oil"), Is.EqualTo(1));
        }

        [TestCase(true, 3)]
        [TestCase(false, 2)]
        public void MunitionsExpertCountsWhenItResolves(bool isThere, int damage)
        {
            var game = new TestGame().Main();
            var ox = game.Put(1, Named("Ox", 4, 9));
            game.Put(0, Named("Goblin", 1, 1, "Goblin"));
            var expert = game.Cast(0, Real("Munitions Expert"), "BR");
            game.PassAround();
            Answer(game, "Ox");
            game.Put(0, Named("Goblin", 1, 1, "Goblin"));
            if (!isThere) Effects(game).MoveCard(expert.InstanceId, ZoneType.Hand);
            Finish(game, "Yes");
            Assert.That(ox.DamageMarked, Is.EqualTo(damage));
        }

        [TestCase(3, "CCU", true)]
        [TestCase(9, "U", true)]
        [TestCase(9, "C", false)]
        public void TamiyosLogbookAlwaysCostsBlueMana(int others, string mana, bool can)
        {
            var game = new TestGame().Main();
            var book = game.Put(0, Real("Tamiyo's Logbook"));
            for (var i = 0; i < others; i++) game.Put(0, Artifact("Stone"));
            game.GiveMana(0, mana);
            Assert.That(CanUse(game, book), Is.EqualTo(can));
        }

        [Test]
        public void GraveSifterAsksEverybodyForTheirOwnType()
        {
            var game = new TestGame().Main();
            var elves = Enumerable.Range(0, 2).Select(i => game.Put(i, Named("Elf", 1, 1, "Elf"), ZoneType.Graveyard)).ToList();
            var bears = Enumerable.Range(0, 2).Select(i => game.Put(i, Named("Bear", 2, 2, "Bear"), ZoneType.Graveyard)).ToList();
            game.Cast(0, Real("Grave Sifter"), "CCCCCG");
            game.PassAround();
            game.PassAround();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                var wanted = game.State.DecisionPlayerId == 0 ? "Elf" : "Bear";
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains(wanted))));
            }
            Assert.That((elves[0].Zone, elves[1].Zone, bears[0].Zone, bears[1].Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Hand)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BreachingLeviathanTapsEveryNonblueCreature(bool isCast)
        {
            var game = new TestGame().Main();
            var (mine, theirs, blue) = (game.Put(0, Bear), game.Put(1, Bear), game.Put(1, MockDecks.Creature("Fish", "{U}", "Fish", 1, 1)));
            var leviathan = game.Put(0, Real("Breaching Leviathan"), isCast ? ZoneType.Hand : ZoneType.Graveyard);
            if (isCast)
            {
                game.GiveMana(0, "CCCCCCCUU");
                game.Submit(new CastSpell(0, leviathan.InstanceId));
            }
            else game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(leviathan));
            Finish(game);
            Assert.That((mine.IsTapped, theirs.IsTapped, blue.IsTapped, leviathan.IsTapped), Is.EqualTo((isCast, isCast, false, false)));
            if (!isCast) return;
            Take(game, 2, theirs);
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That(theirs.IsTapped, Is.True, "It does not untap for its new controller.");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(mine.IsTapped, Is.True);
        }

        [Test]
        public void AltarOfTheGoyfCountsTypesInAllGraveyards()
        {
            var game = new TestGame().Main();
            var altar = game.Put(0, Real("Altar of the Goyf"));
            game.Put(0, MockDecks.Card("Robot", "{1}", "Legendary Artifact Creature — Robot", "", 1, 1), ZoneType.Graveyard);
            game.Put(1, Forest, ZoneType.Graveyard);
            game.Put(2, Bear, ZoneType.Graveyard);
            var (bear, other) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Trample), other.HasKeyword(Keyword.Trample)), Is.EqualTo(((5, 5), false, false)));
            game.Resolve(0, Instant("Until end of turn, target artifact becomes a 4/4 artifact creature in addition to its other types."), "G", On(altar));
            Assert.That((altar.IsCreature, altar.HasKeyword(Keyword.Trample)), Is.EqualTo((true, true)));
        }

        [Test]
        public void MeriaTapsNewArtifactsButNoTokens()
        {
            var game = new TestGame().Main();
            var meria = game.Put(0, Real("Meria, Scholar of Antiquity"));
            var robot = game.Put(0, MockDecks.Card("Robot", "{1}", "Artifact Creature — Robot", "", 1, 1));
            robot.SummoningSickness = true;
            Effects(game).CreateTokens(0, Artifact("Clue"), 2, false);
            Assert.That(CanUse(game, meria), Is.False);
            var stone = game.Put(0, Artifact("Stone"));
            var top = game.PutOnTop(0, Forest);
            game.Use(0, meria, "Exile");
            Finish(game);
            Assert.That((robot.IsTapped, stone.IsTapped, top.Zone), Is.EqualTo((true, true, ZoneType.Exile)));
            game.Submit(new PlayLand(0, top.InstanceId));
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void StoneHavenOutfitterCountsEachCreatureOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Stone Haven Outfitter"));
            var (bear, plain) = (game.Put(0, Bear), game.Put(0, Bear));
            foreach (var _ in new int[2]) Effects(game).Attach(game.Put(0, Equipment("Equipped creature gets +1/+0.\nEquip {1}")).InstanceId, bear.InstanceId);
            Assert.That((Stats(bear), Stats(plain)), Is.EqualTo(((5, 3), (2, 2))));
            var hand = game.Player(0).Hand.Count;
            Kill(game, bear);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            Kill(game, plain);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void BrineborneCutthroatDoesNotCountItself()
        {
            var game = new TestGame().Main(1);
            HandOver(game, 0);
            var pirate = game.Resolve(0, Real("Brineborn Cutthroat"), "CU");
            Finish(game);
            Assert.That(Counters(pirate), Is.EqualTo(0));
            CastFree(game, 0);
            Finish(game);
            Assert.That(Counters(pirate), Is.EqualTo(1));
            game.Main(0);
            CastFree(game, 0);
            Finish(game);
            Assert.That(Counters(pirate), Is.EqualTo(1));
        }
    }
}

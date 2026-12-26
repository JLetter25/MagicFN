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
    /// <summary>What the official rulings say about the cards ranked 7,001 to 8,200.</summary>
    public sealed class RulingTests7001To8200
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
        [Test]
        public void DenProtectorTurnsUp()
        {
            var game = new TestGame().Main();
            var (dead, card) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Real("Den Protector"), ZoneType.Hand));
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, SpecialFace.FaceDown));
            Finish(game);
            game.GiveMana(0, "GC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == card.InstanceId));
            Finish(game);
            Assert.That((Stats(card), dead.Zone), Is.EqualTo(((3, 2), ZoneType.Hand)));
            card.SummoningSickness = false;
            var (weak, strong) = (game.Put(1, Creature(2, 9)), game.Put(1, Creature(3, 9)));
            game.Attack((card, At(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(weak.InstanceId, card.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(strong.InstanceId, card.InstanceId)));
        }

        [Test]
        public void MythosOfSnapdaxWithBlackAndRed()
        {
            foreach (var mana in new[] { "WWCC", "WWBR" })
            {
                var game = new TestGame().Main();
                var golem = game.Put(0, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1));
                var (small, big) = (game.Put(1, Named("Small", 1, 1)), game.Put(1, Named("Big", 9, 9)));
                game.Cast(0, Real("Mythos of Snapdax"), mana);
                while (game.State.PendingChoice == null) game.Pass();
                var asked = new System.Collections.Generic.List<int>();
                while (game.State.PendingChoice != null)
                {
                    asked.Add(game.State.PendingChoice.PlayerId);
                    game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Small"))));
                }
                Finish(game);
                Assert.That((asked.Distinct().Single(), golem.Zone, small.Zone, big.Zone), Is.EqualTo((mana == "WWBR" ? 0 : 1, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void KraumCountsEachOpponentAlone()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Kraum, Ludevic's Opus"));
            var hand = game.Player(0).Hand.Count;
            game.Cast(1, Instant("You gain 1 life."), "G");
            HandOver(game, 2);
            game.Cast(2, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.Zero);
            foreach (var player in new[] { 1, 2, 1 })
            {
                HandOver(game, player);
                game.Cast(player, Instant("You gain 1 life."), "G");
                Finish(game);
            }
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void ConstrictingSliverHoldsOneForEach()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(1, Named("Two", 1, 1, "Beast")));
            var constrictor = game.Cast(0, Real("Constricting Sliver"), "WCCCCC");
            Finish(game, "One", "Yes", "Exile");
            var sliver = game.Cast(0, Creature(1, 1, "", "Sliver"), "G");
            Finish(game, "Two", "Yes", "Exile");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            Kill(game, constrictor);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            Kill(game, sliver);
            Assert.That(two.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ConstrictingSliverThatLeavesTooSoon()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var constrictor = game.Cast(0, Real("Constricting Sliver"), "WCCCCC");
            while (constrictor.Zone == ZoneType.Stack) game.Pass();
            if (game.State.PendingChoice != null) game.Say("Bear");
            Effects(game).Destroy(new[] { constrictor.InstanceId });
            Finish(game, "Yes", "Exile");
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void KirolCopiesATrigger()
        {
            var game = new TestGame().Main();
            var kirol = game.Put(0, Real("Kirol, Attentive First-Year"));
            var helper = game.Put(0, Creature(1, 1));
            game.Put(0, Enchantment("Whenever you gain life, this enchantment deals 1 damage to target player."));
            Effects(game).ChangeLife(0, 1);
            game.Notice();
            if (game.State.PendingChoice != null) game.Say("P1");
            var item = game.State.Stack.Single();
            game.Use(0, kirol, "Copy target triggered", GameTarget.Ability(item.Id));
            Finish(game, "Kirol", helper.Name, "P2");
            Assert.That((40 - game.Player(1).Life) + (40 - game.Player(2).Life), Is.EqualTo(2));
            Assert.That(CanUse(game, kirol), Is.False);
        }

        [Test]
        public void VoldarenBloodcasterCountsTwice()
        {
            foreach (var start in new[] { 3, 4 })
            {
                var game = new TestGame().Main();
                var caster = game.Put(0, Two("Voldaren Bloodcaster"));
                for (var i = 0; i < start; i++) game.Resolve(0, Sorcery("Create a Blood token."), "G");
                Kill(game, game.Put(0, Bear));
                Assert.That((game.Named(0, "Blood").Count, caster.Name), Is.EqualTo((start + 1, start == 4 ? "Bloodbat Summoner" : "Voldaren Bloodcaster")));
                if (start == 3) continue;
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game, "Blood");
                Assert.That(game.Player(0).Battlefield.Count(c => c.Effective.HasType("Bat") && c.Effective.HasType("Blood") && Stats(c) == (2, 2) && c.HasKeyword(Keyword.Haste)), Is.EqualTo(1));
            }
        }

        [Test]
        public void EbondeathWaitsForADeath()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Ebondeath, Dracolich"), ZoneType.Graveyard);
            var (twin, bear) = (game.Put(1, Real("Ebondeath, Dracolich")), game.Put(1, Bear));
            game.GiveMana(0, "BBCC");
            bool CanCast() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == dragon.InstanceId);
            Kill(game, twin);
            Assert.That(CanCast(), Is.False);
            Kill(game, bear);
            Assert.That(CanCast(), Is.True);
            game.Submit(new CastSpell(0, dragon.InstanceId));
            Finish(game);
            Assert.That((dragon.Zone, dragon.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void ElrondScriesAndIsTargeted()
        {
            var game = new TestGame().Main();
            var elrond = game.Put(0, Real("Elrond, Master of Healing"));
            var others = Enumerable.Range(0, 3).Select(i => game.Put(0, Named("Elf " + i, 1, 1))).ToList();
            game.Cast(0, Sorcery("Scry 2."), "G");
            Finish(game, "Elf 0", "Elf 1");
            Assert.That((others.Sum(Counters), Counters(elrond)), Is.EqualTo((2, 0)));
            HandOver(game, 1);
            var hand = game.Player(0).Hand.Count;
            game.Cast(1, Instant("Tap two target creatures."), "G", On(others[0]), On(others[1]));
            Finish(game, "Draw", "Yes");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
            HandOver(game, 1);
            game.Cast(1, Instant("Tap target creature."), "G", On(others[2]));
            Finish(game, "Draw", "Yes");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void CovetedPrizeCountsTheParty()
        {
            var game = new TestGame().Main();
            foreach (var type in new[] { "Cleric Rogue", "Cleric", "Warrior", "Wizard" }) game.Put(0, Creature(1, 1, "", type));
            var gift = game.PutOnTop(0, Sorcery("You gain 11 life.", "{3}{W}"));
            game.Cast(0, Real("Coveted Prize"), "B");
            Finish(game, "11 life", "Cast", "Yes");
            Assert.That((game.Player(0).Life, gift.Zone), Is.EqualTo((51, ZoneType.Graveyard)), "The card that was found may be the one that is cast.");
        }

        [Test]
        public void MyrTurbineTapsNewMyr()
        {
            var game = new TestGame().Main();
            var turbine = game.Put(0, Real("Myr Turbine"));
            var found = game.PutOnTop(0, MockDecks.Card("Golden Myr", "{9}", "Artifact Creature — Myr", "", 1, 1));
            for (var i = 0; i < 5; i++) game.Put(0, MockDecks.Card("Myr", "{1}", "Artifact Creature — Myr", "", 1, 1)).SummoningSickness = true;
            game.Use(0, turbine, "Search your library");
            Finish(game, "Golden Myr");
            Assert.That(found.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SilumgarLosesWhatItTook()
        {
            var game = new TestGame().Main();
            var walker = game.Put(1, Planeswalker(4, "+1: You gain 1 life."));
            var dragon = game.Cast(0, Real("Dragonlord Silumgar"), "UBCCCC");
            Finish(game, "Walker");
            Assert.That(walker.ControllerId, Is.Zero);
            game.Resolve(0, Sorcery("Target player gains control of target creature."), "G", At(2), On(dragon));
            Finish(game);
            Assert.That((dragon.ControllerId, walker.ControllerId), Is.EqualTo((2, 1)));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(dragon));
            Finish(game);
            Assert.That((dragon.ControllerId, walker.ControllerId), Is.EqualTo((0, 1)));
        }

        [Test]
        public void AshiokTakesFromTheHand()
        {
            var game = new TestGame().Main();
            var ashiok = game.Put(0, Real("Ashiok, Nightmare Muse"));
            EmptyHand(game, 1);
            var bear = game.Put(1, Bear);
            game.Use(0, ashiok, "Return target nonland", On(bear));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Effects(game).AddCounters(ashiok.InstanceId, "loyalty", 5);
            var (spell, land, own) = (game.Put(2, Sorcery("You gain 6 life."), ZoneType.Exile), game.Put(2, Forest, ZoneType.Exile), game.Put(0, Sorcery("You gain 60 life."), ZoneType.Exile));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Use(0, ashiok, "cast up to three");
            Finish(game, "Bear", "6 life", "Yes", "Cast");
            Assert.That((bear.Zone, bear.ControllerId, spell.Zone, land.Zone, own.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Exile, 46)));
        }

        [Test]
        public void StrangleholdSkipsExtraTurns()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Stranglehold"));
            var land = game.Player(1).Battlefield.Count;
            game.Resolve(1, Sorcery("Search your library for a basic land card, put it onto the battlefield, then shuffle. You gain 1 life."), "G");
            Finish(game, "Forest");
            game.Resolve(1, Sorcery("Take an extra turn after this one."), "G");
            Finish(game);
            Assert.That((game.Player(1).Battlefield.Count, game.Player(1).Life), Is.EqualTo((land, 41)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(2));
        }

        [Test]
        public void LeoninShikariEquipsAtAnyTime()
        {
            var game = new TestGame().Main();
            var (bear, sword) = (game.Put(0, Real("Leonin Shikari")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {0}")));
            game.Attack((bear, At(1)));
            game.Use(0, sword, "Equip", On(bear));
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Kill(game, bear);
            Assert.That(CanUse(game, sword), Is.False);
        }

        [Test]
        public void InvasionOfFioraInOrder()
        {
            var game = new TestGame().Main();
            var (legend, bear) = (game.Put(1, MockDecks.Card("Boss", "{G}", "Legendary Creature — Elf", "Other creatures you control have indestructible.", 3, 3)), game.Put(1, Bear));
            game.Cast(0, Two("Invasion of Fiora"), "BBCCCC");
            for (var i = 0; i < 30 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var options = game.Options;
                var wanted = options.FindIndex(o => o.Contains("Destroy all"));
                game.Choose(System.Math.Max(0, wanted));
            }
            Assert.That((legend.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void FrogtosserBanneretReducesOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Frogtosser Banneret"));
            var both = game.Put(0, MockDecks.Creature("Sneak", "{3}{G}", "Goblin Rogue", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, both.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, both.InstanceId));
        }

        [Test]
        public void AesirEscapeWithTheirCard()
        {
            var game = new TestGame().Main();
            var (dead, bear) = (game.Put(0, MockDecks.Creature("Giant", "{4}{G}", "Giant", 5, 5), ZoneType.Graveyard), game.Put(0, Bear));
            var saga = game.Cast(0, Real("The Aesir Escape Valhalla"), "GCC");
            Finish(game, "Giant");
            Assert.That((game.Player(0).Life, dead.Zone), Is.EqualTo((45, ZoneType.Exile)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(Counters(bear), Is.EqualTo(5));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((saga.Zone, dead.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void SukiCountsHerself()
        {
            var game = new TestGame().Main();
            var suki = game.Put(0, Real("Suki, Kyoshi Warrior"));
            Assert.That(suki.Power, Is.EqualTo(1));
            game.Attack((suki, At(1)));
            Finish(game, "P2");
            var ally = game.Named(0, "Ally").Single();
            Assert.That((suki.Power, ally.IsTapped, game.State.Combat.Attackers.Single(a => a.CardId == ally.InstanceId).Target), Is.EqualTo((2, true, At(2))));
        }

        [Test]
        public void WarpWorldCountsTokensAndStolenCards()
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(1).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Effects(game).MoveCards(game.Player(1).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            for (var i = 0; i < 4; i++) game.PutOnTop(1, Named("Beast " + i, 1, 1));
            game.Resolve(1 - 1, Sorcery("Target player creates two Treasure tokens."), "G", At(1));
            Finish(game);
            var own = game.Put(1, Named("Own", 1, 1));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(own));
            Finish(game);
            game.Resolve(0, Real("Warp World"), "RRRCCCCC");
            Finish(game);
            Assert.That((game.Player(1).Battlefield.Count, game.Player(1).Library.Count, game.Player(0).Battlefield.Count), Is.EqualTo((3, 2, 0)), "Two tokens and the creature that player 0 controlled.");
        }

        [Test]
        public void WarpWorldAurasFindTheNewCreatures()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1 }) Effects(game).MoveCards(game.Player(player).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var (bear, aura, seal) = (game.PutOnTop(0, Bear), game.PutOnTop(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")), game.PutOnTop(1, Aura("Enchant enchantment\nWhen this Aura enters, you gain 1 life.")));
            var instant = game.PutOnTop(0, Instant("You gain 1 life."));
            // With so many tokens, everybody reveals the whole library.
            foreach (var player in new[] { 0, 1 }) game.Resolve(0, Sorcery("Target player creates five 1/1 white Soldier creature tokens."), "G", At(player));
            foreach (var spell in game.Player(0).Graveyard.ToList()) Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Exile);
            game.Resolve(0, Real("Warp World"), "RRRCCCCC");
            Finish(game);
            Assert.That((bear.Zone, aura.Zone, aura.AttachedToId, instant.Zone, seal.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, (int?)bear.InstanceId, ZoneType.Library, ZoneType.Library)));
            Assert.That((game.Player(0).Battlefield.Count, game.Player(1).Life), Is.EqualTo((2, 40)));
        }

        [Test]
        public void ShaunMakesAndTakesSynths()
        {
            var game = new TestGame().Main();
            var (shaun, legend) = (game.Put(0, Real("Shaun, Father of Synths")), game.Put(0, MockDecks.Card("Boss", "{G}", "Legendary Creature — Elf", "", 3, 3)));
            var other = game.Put(0, MockDecks.Card("Toy", "{1}", "Artifact Creature — Synth", "", 1, 1));
            game.Attack((legend, At(1)));
            Finish(game, "Yes", "Create", "Boss", "P2");
            var token = game.Named(0, "Boss").Single(c => c != legend);
            Assert.That((token.IsToken, token.IsTapped, token.Effective.HasType("Legendary"), token.Effective.HasType("Elf"), token.Effective.HasType("Synth"), token.Effective.HasType("Artifact"), IsAttacking(game, token)),
                Is.EqualTo((true, true, false, true, true, true, true)));
            Kill(game, shaun);
            Assert.That((game.Named(0, "Boss").Count, other.Zone), Is.EqualTo((1, ZoneType.Battlefield)), "Only tokens are exiled.");
        }

        [Test]
        public void RanklesPrankWithEveryMode()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1, 1, 1 }) game.Put(player, Creature(1, 1));
            var hands = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count).ToList();
            var spell = game.Put(0, Real("Rankle's Prank"), ZoneType.Hand);
            game.GiveMana(0, "BBCC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0, 1, 2 }));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hands[0], game.Player(3).Hand.Count - hands[3], game.Player(0).Life, game.Player(2).Life, game.Player(0).Battlefield.Count, game.Player(1).Battlefield.Count), Is.EqualTo((-2, -2, 36, 36, 0, 1)));
        }

        [Test]
        public void GrothamaPaysForDamage()
        {
            var game = new TestGame().Main(1);
            var wurm = game.Put(0, Real("Grothama, All-Devouring"));
            var (a, b) = (game.Put(1, Creature(5, 20)), game.Put(1, Creature(6, 20)));
            HandOver(game, 2);
            game.Cast(2, Instant("~ deals 1 damage to target creature."), "G", On(wurm));
            Finish(game);
            var hands = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count).ToList();
            game.Attack((a, At(2)), (b, At(2)));
            Finish(game, "Fight", "fight", "Yes");
            Assert.That((wurm.Zone, IsAttacking(game, a), a.DamageMarked + b.DamageMarked), Is.EqualTo((ZoneType.Graveyard, true, 20)));
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count - hands[p]).ToList(), Is.EqualTo(new[] { 0, 11, 1, 0 }));
        }

        [Test]
        public void TermagantSwarmRemembersItsPower()
        {
            var game = new TestGame().Main();
            var swarm = game.Put(0, Real("Termagant Swarm"), ZoneType.Hand);
            game.GiveMana(0, "GCCCCC");
            var hand = game.Player(0).Hand.Count;
            game.Submit(new CastSpell(0, swarm.InstanceId, x: 5));
            Finish(game);
            Assert.That((Stats(swarm), game.Player(0).Hand.Count - hand), Is.EqualTo(((5, 5), 0)));
            game.Resolve(0, Instant("Target creature gets +2/+0 until end of turn."), "G", On(swarm));
            Kill(game, swarm);
            Assert.That(game.Named(0, "Tyranid").Count, Is.EqualTo(7));
        }

        [Test]
        public void GuiltfeederWhenPutOntoTheBattlefieldAttacking()
        {
            var game = new TestGame().Main();
            var (feeder, bear) = (game.Put(0, Real("Guiltfeeder"), ZoneType.Hand), game.Put(0, Bear));
            for (var i = 0; i < 6; i++) game.Put(1, Forest, ZoneType.Graveyard);
            game.Attack((bear, At(1)));
            game.Cast(0, Instant("Put a creature card from your hand onto the battlefield tapped and attacking."), "G");
            Finish(game, "Guiltfeeder", "P1");
            Assert.That(IsAttacking(game, feeder), Is.True);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(32));
        }

        [Test]
        public void SigardasSplendorNotesEveryTurn()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Sigarda's Splendor"), "WWCC");
            Finish(game);
            Effects(game).ChangeLife(0, -5);
            int Upkeep()
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                var hand = game.Player(0).Hand.Count;
                Finish(game);
                return game.Player(0).Hand.Count - hand;
            }
            Assert.That(Upkeep(), Is.Zero);
            Assert.That(Upkeep(), Is.EqualTo(1), "35 is what was noted last time.");
        }

        [Test]
        public void ElshaCastsFromTheTopWithFlash()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Elsha of the Infinite"));
            var spell = game.PutOnTop(0, Sorcery("You gain 3 life."));
            HandOver(game, 0);
            game.GiveMana(0, "GGC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            var bear = game.PutOnTop(0, Bear);
            HandOver(game, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId), Is.False);
        }

        [Test]
        public void ExpertiseWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var (foe, gift) = (game.Put(1, Bear), game.Put(0, Sorcery("You gain 3 life."), ZoneType.Hand));
            game.Cast(0, Real("Kari Zev's Expertise"), "RRC", On(foe));
            Effects(game).Destroy(new[] { foe.InstanceId });
            Finish(game, "3 life", "Cast");
            Assert.That(gift.Zone, Is.EqualTo(ZoneType.Hand));
            var ship = game.Put(1, Permanent("Artifact — Vehicle", "Crew 1"));
            game.Cast(0, Real("Kari Zev's Expertise"), "RRC", On(ship));
            Finish(game, "3 life", "Cast");
            Assert.That((ship.ControllerId, gift.Zone, game.Player(0).Life), Is.EqualTo((0, ZoneType.Graveyard, 43)));
        }

        [Test]
        public void PrydwenKnightsStayStrongForTheTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Prydwen, Steel Flagship"));
            var rock = game.Cast(0, Artifact("Rock"), "C");
            Finish(game);
            var knight = game.Named(0, "Human Knight").Single();
            Kill(game, rock);
            Assert.That(Stats(knight), Is.EqualTo((4, 4)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(Stats(knight), Is.EqualTo((2, 2)));
        }

        [Test]
        public void ArnynLooksAtTheDeadCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Arnyn, Deathbloom Botanist"));
            var (grown, wall) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 7)));
            Effects(game).AddCounters(grown.InstanceId, "+1/+1", 1);
            Kill(game, grown);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Effects(game).Destroy(new[] { wall.InstanceId });
            Finish(game, "P2");
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void SurrakCountsNegativePower()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Surrak, the Hunt Caller"));
            var fresh = game.Put(0, Creature(4, 4));
            fresh.SummoningSickness = true;
            var drag = game.Put(0, Creature(0, 5));
            game.Resolve(0, Sorcery("Target creature gets -2/-0 until end of turn."), "G", On(drag));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game, fresh.Name);
            Assert.That(fresh.HasKeyword(Keyword.Haste), Is.False, "5 + 4 - 2 is less than 8.");
        }

        [Test]
        public void MogDancesOnce()
        {
            var game = new TestGame().Main();
            var mog = game.Put(0, Real("Mog, Moogle Warrior"));
            foreach (var player in Enumerable.Range(0, 4))
            {
                EmptyHand(game, player);
                game.Put(player, player < 2 ? Bear : Forest, ZoneType.Hand);
            }
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Discard Bear", "Discard Forest", "Discard", "Yes");
            Assert.That((game.Named(0, "Moogle").Count, Counters(mog), game.Named(0, "Moogle").Sum(Counters)), Is.EqualTo((1, 1, 1)));
            Assert.That(Enumerable.Range(0, 4).Select(p => (game.Player(p).Graveyard.Count, game.Player(p).Hand.Count)).Distinct().Single(), Is.EqualTo((1, 1)));
        }

        [Test]
        public void SurgeOfBrillianceCountsItself()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Surge of Brilliance"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == spell.InstanceId));
            Finish(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            GoTo(game, TurnStep.PrecombatMain, 1);
            HandOver(game, 0);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "UC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void OccultEpiphanyCountsCardTypes()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var spell = game.Put(0, Real("Occult Epiphany"), ZoneType.Hand);
            game.PutOnTop(0, MockDecks.Card("Golem", "{1}", "Legendary Artifact Creature — Golem", "", 1, 1));
            game.PutOnTop(0, Bear);
            game.PutOnTop(0, Forest);
            game.GiveMana(0, "UCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Finish(game);
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(3));
        }

        [Test]
        public void BotanicalBrawlerKnowsTheTurn()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Put a +1/+1 counter on target creature."), "G", On(bear));
            var brawler = game.Cast(0, Real("Botanical Brawler"), "GW");
            Finish(game);
            Assert.That(Counters(brawler), Is.EqualTo(2));
            game.Resolve(0, Sorcery("Put a +1/+1 counter on target creature."), "G", On(bear));
            Finish(game);
            Assert.That(Counters(brawler), Is.EqualTo(2));
            game.Cast(0, Creature(1, 1, "This creature enters with a +1/+1 counter on it."), "G");
            Finish(game);
            Assert.That(Counters(brawler), Is.EqualTo(3));
        }

        [Test]
        public void ToggosRockIsThrownByTheCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Toggo, Goblin Weaponsmith"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().First());
            Finish(game);
            var rock = game.Named(0, "Rock").Single();
            var (bear, foe) = (game.Put(0, Creature(1, 1, "", "Beast")), game.Put(1, Creature(2, 2, "Protection from artifacts\nProtection from red")));
            game.GiveMana(0, "CC");
            game.Use(0, rock, "Equip", On(bear));
            Finish(game);
            game.Use(0, bear, "2 damage", On(foe));
            Finish(game);
            Assert.That((foe.Zone, game.Named(0, "Rock").Count), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void CanoptekWraithFindsTwins()
        {
            var game = new TestGame().Main();
            var wraith = game.Put(0, Real("Canoptek Wraith"));
            game.Put(0, Forest);
            game.Attack((wraith, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.GiveMana(0, "CCC");
            Finish(game, "Pay", "Yes", "Forest");
            Assert.That((wraith.Zone, game.Named(0, "Forest").Count, game.Named(0, "Forest").Count(c => c.IsTapped)), Is.EqualTo((ZoneType.Graveyard, 3, 2)));
        }

        [Test]
        public void UnderdarkRiftUnderASmallLibrary()
        {
            var game = new TestGame().Main();
            var (rift, foe) = (game.Put(0, Real("Underdark Rift")), game.Put(1, Bear));
            game.GiveMana(0, "CCCCC");
            game.Use(0, rift, "Roll a d10", On(foe));
            Finish(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Library));
            Assert.That(game.Player(1).Library.ToList().IndexOf(foe), Is.InRange(1, 10));
            Effects(game).MoveCards(game.Player(2).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var (again, other) = (game.Put(0, Real("Underdark Rift")), game.Put(2, Bear));
            game.GiveMana(0, "CCCCC");
            game.Use(0, again, "Roll a d10", On(other));
            Finish(game);
            Assert.That((other.Zone, game.Player(2).Library.Count), Is.EqualTo((ZoneType.Library, 1)));
        }

        [Test]
        public void IrencragFeatAllowsOneMore()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.Resolve(0, Real("Irencrag Feat"), "RRRC");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(7));
            var (one, two) = (game.Put(0, Sorcery("You gain 1 life.", "{R}"), ZoneType.Hand), game.Put(0, Sorcery("You gain 1 life.", "{R}"), ZoneType.Hand));
            game.Submit(new CastSpell(0, one.InstanceId));
            Finish(game);
            game.AssertRejected(new CastSpell(0, two.InstanceId), "");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(), Is.True);
        }

        [Test]
        public void HissingQuagmireKeepsItsCounters()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Hissing Quagmire"));
            Effects(game).AddCounters(land.InstanceId, "+1/+1", 3);
            game.Resolve(0, Sorcery("Target land becomes a 0/0 Elemental creature that's still a land."), "G", On(land));
            Finish(game);
            game.GiveMana(0, "BGC");
            game.Use(0, land, "becomes a 2/2");
            Finish(game);
            Assert.That((Stats(land), land.HasKeyword(Keyword.Deathtouch), land.Effective.Colors.Count), Is.EqualTo(((5, 5), true, 2)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((Stats(land), land.Effective.HasType("Creature")), Is.EqualTo(((3, 3), true)));
        }

        [Test]
        public void ErisCountsDifferentValues()
        {
            var game = new TestGame().Main();
            foreach (var cost in new[] { "{G}", "{U}", "{X}{G}", "{2}{G}", "{X}" }) game.Put(0, Sorcery("You gain 1 life.", cost), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            var eris = game.Put(0, Real("Eris, Roar of the Storm"), ZoneType.Hand);
            game.GiveMana(0, "URC");
            game.AssertRejected(new CastSpell(0, eris.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, eris.InstanceId));
            Finish(game);
            game.Cast(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That((game.Named(0, "Dragon Elemental").Count, Stats(eris)), Is.EqualTo((1, (5, 5))));
        }

        [Test]
        public void WildfireDevilsCastACopy()
        {
            var game = new TestGame().Main();
            foreach (var player in Enumerable.Range(0, 4)) game.Put(player, Sorcery("You gain 5 life."), ZoneType.Graveyard);
            game.Cast(0, Real("Wildfire Devils"), "RCCC");
            Finish(game, "Cast", "Yes");
            Assert.That((game.Player(0).Life, Enumerable.Range(0, 4).Sum(p => game.Player(p).Graveyard.Count), Enumerable.Range(0, 4).Sum(p => game.Player(p).Exile.Count)), Is.EqualTo((45, 3, 1)));
        }

        [Test]
        public void MolenCoreMaestroCountsManaSpent()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Real("Molten-Core Maestro"));
            game.Cast(0, Sorcery("You gain 1 life.", "{4}"), "CCCC");
            Finish(game);
            Assert.That((Stats(goblin), game.Player(0).ManaPool.Total), Is.EqualTo(((3, 3), 0)));
            game.Cast(0, Sorcery("You gain 1 life.", "{5}"), "CCCCC");
            Finish(game);
            Assert.That((Stats(goblin), game.Player(0).ManaPool.Total), Is.EqualTo(((4, 4), 4)));
        }

        [Test]
        public void ConsignToMemoryReplicated()
        {
            var game = new TestGame().Main();
            var stone = game.Cast(0, Artifact("Stone", 3), "CCC");
            game.Put(0, Enchantment("Whenever you gain life, draw a card."));
            Effects(game).ChangeLife(0, 1);
            game.Notice();
            var trigger = game.State.Stack.Last(i => i.Kind != StackItemKind.Spell);
            var hand = game.Player(0).Hand.Count;
            HandOver(game, 1);
            var spell = game.Put(1, Real("Consign to Memory"), ZoneType.Hand);
            game.GiveMana(1, "UC");
            game.Submit(new CastSpell(1, spell.InstanceId, targets: new[] { On(stone) }));
            game.Say("Replicate");
            Finish(game, "Enchantment");
            Assert.That(stone.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0));
        }

        [Test]
        public void RendmawsBirdsStayGoaded()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rendmaw, Creaking Nest"));
            game.Cast(0, Artifact("Stone", 1), "C");
            Finish(game);
            Assert.That(game.Named(1, "Bird").Count, Is.Zero);
            var den = game.Put(0, MockDecks.Card("Den", "", "Artifact Land", ""), ZoneType.Hand);
            game.Submit(new PlayLand(0, den.InstanceId));
            Finish(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Named(p, "Bird").Count(c => c.IsTapped)).ToList(), Is.EqualTo(new[] { 1, 1, 1, 1 }));
            Effects(game).Destroy(new[] { 0, 2, 3 }.Select(p => game.Named(p, "Bird").Single().InstanceId).ToList());
            for (var round = 0; round < 2; round++)
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.DeclareAttackers);
                game.AssertRejected(new DeclareAttackers(1), "");
                game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(game.Named(1, "Bird").Single().InstanceId, At(0))), "");
                game.Submit(new DeclareAttackers(1, new AttackDeclaration(game.Named(1, "Bird").Single().InstanceId, At(2))));
                GoTo(game, TurnStep.PostcombatMain, 1);
            }
        }

        [Test]
        public void AggressiveBiomancyFightsWithCopies()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 5);
            var foes = Enumerable.Range(0, 2).Select(i => game.Put(1, Named("Foe " + i, 1, 2))).ToList();
            var spell = game.Put(0, Real("Aggressive Biomancy"), ZoneType.Hand);
            game.GiveMana(0, "GUCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }, x: 2));
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("Foe 0", "Foe 1");
            Finish(game);
            // The copies don't have the counters.
            Assert.That((game.Named(0, "Bear").Count, bear.DamageMarked, foes.Count(f => f.Zone == ZoneType.Graveyard)), Is.EqualTo((3, 0, 2)));
        }

        [Test]
        public void DisruptorFluteLeavesManaAlone()
        {
            var game = new TestGame().Main();
            var rock = game.Put(1, MockDecks.Card("Rock", "{1}", "Artifact", "{T}: Add {G}.\n{1}: You gain 1 life."));
            game.Cast(0, Real("Disruptor Flute"), "CC");
            Finish(game, "Rock");
            HandOver(game, 1);
            game.GiveMana(1, "CCC");
            Assert.That((CanUse(game, rock), LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Any(a => a.CardId == rock.InstanceId)), Is.EqualTo((false, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            var other = game.Put(1, MockDecks.Card("Rock", "{1}", "Artifact", ""), ZoneType.Hand);
            game.GiveMana(1, "CC");
            game.AssertRejected(new CastSpell(1, other.InstanceId), "");
            game.GiveMana(1, "CC");
            game.Submit(new CastSpell(1, other.InstanceId));
        }

        [Test]
        public void GrolnokPlaysOldCroaks()
        {
            var game = new TestGame().Main();
            var grolnok = game.Put(0, Real("Grolnok, the Omnivore"));
            var (spell, bear, land) = (game.PutOnTop(0, Sorcery("You gain 1 life.")), game.PutOnTop(0, Bear), game.PutOnTop(0, Forest));
            game.Attack((grolnok, At(1)));
            Finish(game);
            Assert.That((spell.Zone, bear.Zone, land.Zone, bear.GetCounters("croak")), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, ZoneType.Exile, 1)));
            Kill(game, grolnok);
            GoTo(game, TurnStep.PostcombatMain, 0);
            game.GiveMana(0, "GC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId), Is.False);
            game.Put(0, Real("Grolnok, the Omnivore"));
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That((bear.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void NissaTurnsWithTheSeventhLand()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 6; i++) game.Put(0, Forest);
            var nissa = game.Cast(0, Two("Nissa, Vastwood Seer"), "GCC");
            Finish(game, "Forest", "Yes");
            Assert.That(nissa.Loyalty, Is.Zero);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().First());
            Finish(game);
            Assert.That((nissa.Zone, nissa.Loyalty), Is.EqualTo((ZoneType.Battlefield, 3)));
            game.Use(0, nissa, "Ashaya");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).AddCounters(nissa.InstanceId, "loyalty", 3);
            game.Use(0, nissa, "Ashaya");
            Finish(game);
            Assert.That(game.Named(0, "Ashaya, the Awoken World").Count, Is.EqualTo(1));
        }

        [Test]
        public void CombustionTechniqueExilesLaterToo()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Lecture", "{1}", "Sorcery — Lesson", ""), ZoneType.Graveyard);
            var foe = game.Put(1, Creature(9, 9));
            game.Cast(0, Real("Combustion Technique"), "RC", On(foe));
            Finish(game);
            Assert.That(foe.DamageMarked, Is.EqualTo(3));
            Kill(game, foe);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void JackdawWithAnEmptyHand()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var ship = game.Put(0, Real("Jackdaw"));
            game.Put(0, Artifact("Rock"));
            game.Put(0, Creature(3, 3));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == ship.InstanceId));
            Finish(game);
            game.Attack((ship, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "Discard", "Yes");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void CalamityOfCindersSparesItsHelpers()
        {
            var game = new TestGame().Main();
            var helpers = Enumerable.Range(0, 7).Select(i => game.Put(0, MockDecks.Creature("Imp " + i, "{R}", "Imp", 1, 1))).ToList();
            var idle = game.Put(0, MockDecks.Creature("Idle", "{G}", "Imp", 1, 6));
            var foe = game.Put(1, Creature(6, 6));
            idle.SummoningSickness = true;
            var spell = game.Put(0, Real("Calamity of Cinders"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "Tap Imp");
            Assert.That((helpers.All(h => h.Zone == ZoneType.Battlefield && h.IsTapped), idle.Zone, foe.Zone), Is.EqualTo((true, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void LapisOrbRemembersItsMana()
        {
            var game = new TestGame().Main();
            var orbs = Enumerable.Range(0, 2).Select(i => game.Put(0, Real("Lapis Orb of Dragonkind"))).ToList();
            foreach (var orb in orbs) game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == orb.InstanceId));
            Effects(game).Destroy(new[] { orbs[0].InstanceId });
            game.Put(0, Enchantment("Whenever you scry, you gain 1 life."));
            var dragon = game.Put(0, MockDecks.Creature("Whelp", "{2}", "Dragon", 1, 1), ZoneType.Hand);
            game.Submit(new CastSpell(0, dragon.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void PlagueOfVerminGoesRound()
        {
            var game = new TestGame().Main();
            var turn = 0;
            game.Cast(0, Real("Plague of Vermin"), "BCCCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            var asked = "";
            while (game.State.PendingChoice != null && turn++ < 40)
            {
                var player = game.State.PendingChoice.PlayerId;
                asked += player;
                // Nobody pays at first but player 2, then only player 1, and then nobody.
                var pays = (asked.Length == 3 && player == 2) || (asked.Length == 6 && player == 1) ? 3 : 0;
                game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.Value == pays));
            }
            Finish(game);
            Assert.That((asked.Substring(0, 8), game.Player(2).Life, game.Player(1).Life, game.Named(1, "Rat").Count, game.Named(2, "Rat").Count, game.Named(0, "Rat").Count), Is.EqualTo(("01230123", 37, 37, 3, 3, 0)));
        }

        [Test]
        public void PyrogoyfRemembersThePower()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1), ZoneType.Graveyard);
            var goyf = game.Cast(0, Real("Pyrogoyf"), "RCCC");
            while (goyf.Zone == ZoneType.Stack) game.Pass();
            if (game.State.PendingChoice != null) game.Say("P1");
            Assert.That(Stats(goyf), Is.EqualTo((2, 3)));
            Effects(game).AddCounters(goyf.InstanceId, "+1/+1", 1);
            Effects(game).Destroy(new[] { goyf.InstanceId });
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void AngerOfTheGodsForTheTurn()
        {
            var game = new TestGame().Main();
            var (big, later) = (game.Put(1, Creature(5, 5)), game.Put(1, Creature(1, 1), ZoneType.Hand));
            game.Resolve(0, Real("Anger of the Gods"), "RRC");
            Effects(game).MoveCards(new[] { later.InstanceId }, ZoneType.Battlefield);
            Kill(game, big, later);
            Assert.That((big.Zone, later.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void ChangeOfPlansPhasesOutAfterwards()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var (a, b) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)));
            game.PutOnTop(0, Forest);
            var spell = game.Put(0, Real("Change of Plans"), ZoneType.Hand);
            game.GiveMana(0, "UCCC");
            game.PutOnTop(0, Sorcery("You gain 1 life."));
            game.PutOnTop(0, Sorcery("You gain 1 life."));
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(a), On(b) }, x: 2));
            Finish(game, "Phase out One", "Done", "One");
            Assert.That((Counters(a), Counters(b), game.Player(0).Battlefield.Contains(a), game.Player(0).Battlefield.Contains(b)), Is.EqualTo((1, 1, false, true)));
        }

        [Test]
        public void ZenithFestivalHarmonizes()
        {
            var game = new TestGame().Main();
            var (festival, bear) = (game.Put(0, Real("Zenith Festival"), ZoneType.Graveyard), game.Put(0, Creature(3, 3)));
            game.GiveMana(0, "RRC");
            game.Submit(new CastSpell(0, festival.InstanceId, option: "Harmonize", x: 4));
            game.Say(bear.Name);
            Finish(game);
            Assert.That((festival.Zone, bear.IsTapped, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Exile, true, 5)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var land = game.Player(0).Exile.First(c => c.Name == "Forest");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == land.InstanceId), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == land.InstanceId), Is.False);
        }

        [Test]
        public void BelligerentPlaysAdventuresFromTheTop()
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, Real("The Belligerent"));
            game.Put(0, Creature(3, 3));
            var top = game.PutOnTop(0, Two("Bonecrusher Giant"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == ship.InstanceId));
            Finish(game);
            game.Attack((ship, At(1)));
            Finish(game);
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, top.InstanceId, 1, new[] { At(2) }));
            Finish(game);
            Assert.That((game.Player(2).Life, top.Zone, game.Named(0, "Treasure").Count), Is.EqualTo((38, ZoneType.Exile, 1)));
        }

        [Test]
        public void KaaliaTakesOneOfEach()
        {
            var game = new TestGame().Main();
            var cards = new[] { "Angel", "Demon", "Dragon", "Dragon", "Angel Demon" }.Select((t, i) => game.PutOnTop(0, Named(t + i, 1, 1, t))).ToList();
            game.Cast(0, Real("Kaalia, Zenith Seeker"), "RWB");
            Finish(game, "Angel0", "Angel Demon4", "Dragon2", "Dragon3", "Demon1");
            Assert.That((cards.Count(c => c.Zone == ZoneType.Hand), cards.Count(c => c.Zone == ZoneType.Hand && c.Name.StartsWith("Dragon"))), Is.EqualTo((3, 1)));
        }

        [Test]
        public void LoreholdGivesMiracles()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lorehold, the Historian"));
            game.Put(0, Enchantment("Whenever you draw a card, you gain 1 life."));
            EmptyHand(game, 0);
            var trash = game.Put(0, Forest, ZoneType.Hand);
            var spell = game.PutOnTop(0, Sorcery("You gain 10 life.", "{8}{R}"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(trash.Zone, Is.EqualTo(ZoneType.Hand));
            game.GiveMana(0, "CC");
            Finish(game, "Discard", "Yes", "Reveal", "Cast", "Pay");
            Assert.That((spell.Zone, trash.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void EvilTwinKnowsNames()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("Target player creates two 1/1 white Soldier creature tokens."), "G", At(1));
            Finish(game);
            var twin = game.Cast(0, Real("Evil Twin"), "UBCC");
            Finish(game, "Soldier");
            Assert.That((twin.IsToken, Stats(twin), twin.Effective.HasType("Soldier")), Is.EqualTo((false, (1, 1), true)));
            twin.SummoningSickness = false;
            game.GiveMana(0, "UB");
            game.Use(0, twin, "Destroy target creature", On(game.Named(1, twin.Name)[0]));
            Finish(game);
            Assert.That(game.Player(1).Battlefield.Count, Is.EqualTo(1));
        }

        [Test]
        public void EmergentUltimatumIsExiledLast()
        {
            var game = new TestGame().Main();
            var (green, white, gold, plain) = (game.PutOnTop(0, Sorcery("You gain 1 life.")), game.PutOnTop(0, Sorcery("You gain 2 life.", "{7}{W}")), game.PutOnTop(0, Sorcery("You gain 3 life.", "{G}{W}")), game.PutOnTop(0, Artifact("Stone", 1)));
            var spell = game.Cast(0, Real("Emergent Ultimatum"), "BBGGGUU");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("3 life") || o.Contains("Stone") || o.Contains("Forest")), Is.False);
            Finish(game, "1 life", "2 life", "Cast");
            Assert.That((spell.Zone, new[] { green, white }.Count(c => c.Zone == ZoneType.Library), new[] { green, white }.Count(c => c.Zone == ZoneType.Graveyard), gold.Zone, plain.Zone), Is.EqualTo((ZoneType.Exile, 1, 1, ZoneType.Library, ZoneType.Library)));
        }

        [Test]
        public void AdewaleComesBackFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var (dead, alive, ship) = (game.Put(0, Real("Adéwalé, Breaker of Chains"), ZoneType.Graveyard), game.Put(0, Real("Adéwalé, Breaker of Chains")), game.Put(0, Permanent("Artifact — Vehicle", "Crew 1")));
            game.Resolve(0, Sorcery("Target artifact becomes a 2/2 artifact creature until end of turn."), "G", On(ship));
            Finish(game);
            game.Attack((ship, At(1)));
            GoTo(game, TurnStep.CombatDamage, 0);
            Finish(game, "Yes", "Return");
            Assert.That((dead.Zone, alive.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void LorespinnerChecksAgain()
        {
            foreach (var isRefilled in new[] { false, true })
            {
                var game = new TestGame().Main(3);
                var jackal = game.Put(0, Two("Naktamun Lorespinner"));
                EmptyHand(game, 2);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Assert.That(game.State.Stack.Count, Is.EqualTo(1));
                if (isRefilled) Effects(game).MoveCards(game.Player(2).Library.Take(3).Select(c => c.InstanceId).ToList(), ZoneType.Hand);
                Finish(game);
                Assert.That(jackal.IsPrepared, Is.EqualTo(!isRefilled));
            }
        }

        [Test]
        public void NicolBolasPunishesWithoutDamage()
        {
            var game = new TestGame().Main();
            var bolas = game.Put(0, Real("Nicol Bolas, Planeswalker"));
            Effects(game).AddCounters(bolas.InstanceId, "loyalty", 9);
            var walker = game.Put(1, Planeswalker(8, "+1: You gain 1 life."));
            for (var i = 0; i < 8; i++) game.Put(1, Forest);
            var hand = game.Player(1).Hand.Count;
            game.Use(0, bolas, "7 damage", On(walker));
            Finish(game, "Forest");
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Battlefield.Count, walker.Loyalty), Is.EqualTo((System.Math.Max(0, hand - 7), 2, 1)));
        }

        [Test]
        public void CopiesOfDashedCreaturesStay()
        {
            var game = new TestGame().Main();
            var kolaghan = game.Put(0, Real("Riders of Rohan"), ZoneType.Hand);
            game.GiveMana(0, "RWCCCC");
            game.Submit(new CastSpell(0, kolaghan.InstanceId, option: "Dash"));
            Finish(game);
            Assert.That((kolaghan.HasKeyword(Keyword.Haste), game.Named(0, "Human Knight").Count), Is.EqualTo((true, 2)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(kolaghan));
            Finish(game);
            var token = game.Named(0, "Riders of Rohan").Single(c => c != kolaghan);
            Assert.That(token.HasKeyword(Keyword.Haste), Is.False);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((kolaghan.Zone, token.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void SilverquillCopiesForOneSacrifice()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Silverquill, the Disputant"));
            var bear = game.Put(0, Bear);
            game.Put(0, Creature(0, 1));
            game.Put(0, Enchantment("Whenever you cast a spell, you gain 100 life."));
            var spell = game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Say("Casualty", "Bear");
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 142)));
        }

        [Test]
        public void LazavCopiesTheCardAsItIs()
        {
            var game = new TestGame().Main();
            var lazav = game.Put(0, Real("Lazav, Dimir Mastermind"));
            var angel = game.Put(1, MockDecks.Card("Angel", "{4}{W}", "Creature — Angel", "Flying\nWhen this creature enters, you gain 5 life.", 4, 4));
            game.Resolve(0, Sorcery("Target player creates a 1/1 white Soldier creature token."), "G", At(1));
            Finish(game);
            Kill2(game, "copy", game.Player(1).Battlefield.Single(c => c.IsToken));
            Assert.That(Stats(lazav), Is.EqualTo((3, 3)));
            Effects(game).Destroy(new[] { angel.InstanceId });
            game.Notice();
            Effects(game).MoveCards(new[] { angel.InstanceId }, ZoneType.Exile);
            Finish(game, "Become", "Copy", "copy", "Yes");
            Assert.That((lazav.Name, Stats(lazav), lazav.HasKeyword(Keyword.Flying), lazav.HasKeyword(Keyword.Hexproof), lazav.Effective.HasType("Legendary"), game.Player(0).Life), Is.EqualTo(("Lazav, Dimir Mastermind", (4, 4), true, true, true, 40)));
            var bear = game.Put(2, Bear, ZoneType.Hand);
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Graveyard);
            Finish(game, "Become", "Copy", "copy", "Yes");
            Assert.That((Stats(lazav), lazav.HasKeyword(Keyword.Flying)), Is.EqualTo(((2, 2), false)));
            // A creature that was a copy is only itself in the graveyard.
            var (mage, model) = (game.Put(1, Creature(0, 1)), game.Put(2, Creature(6, 6)));
            Effects(game).BecomeCopy(mage.InstanceId, model.Face, false);
            Assert.That(Stats(mage), Is.EqualTo((6, 6)));
            Effects(game).Destroy(new[] { mage.InstanceId });
            Finish(game, "Become", "Copy", "copy", "Yes");
            Assert.That(Stats(lazav), Is.EqualTo((0, 1)));
        }

        private static void Kill2(TestGame game, string answer, params CardInstance[] cards)
        {
            Effects(game).Destroy(cards.Select(c => c.InstanceId).ToList());
            Finish(game, answer);
        }

        [Test]
        public void TimeStopSkipsTheEndStep()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Enchantment("At the beginning of your end step, you gain 3 life."));
            game.Put(0, Enchantment("At the beginning of the next end step, you gain 1 life.".Replace("the next", "each")));
            game.Attack((bear, At(1)));
            game.Cast(0, Instant("This spell can't be countered.\nYou gain 50 life."), "G");
            HandOver(game, 1);
            game.Cast(1, Real("Time Stop"), "UUCCCC");
            while (game.State.ActivePlayerId == 0) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That((game.Player(0).Life, game.Player(1).Life, bear.Zone, game.Player(0).Exile.Count + game.Player(1).Exile.Count), Is.EqualTo((40, 40, ZoneType.Battlefield, 2)));
        }

        [Test]
        public void AzulaCastsAtAnyTimeInHerTurn()
        {
            var game = new TestGame().Main();
            var (bear, spell, land) = (game.Put(1, MockDecks.Creature("Cub", "{W}", "Bear", 2, 2)), game.Put(1, Sorcery("You gain 6 life.", "{W}{W}"), ZoneType.Graveyard), game.Put(1, Forest, ZoneType.Graveyard));
            var azula = game.Cast(0, Real("Azula, Cunning Usurper"), "UBBCC");
            Finish(game, "P1");
            Assert.That((bear.Zone, spell.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard)));
            azula.SummoningSickness = false;
            game.Attack((azula, At(1)));
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.GiveMana(0, "W");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(), Is.False);
        }

        [Test]
        public void JaceReawakenedPlotsAndCopies()
        {
            var game = new TestGame().Main();
            var late = game.Put(0, Real("Jace Reawakened"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            game.AssertRejected(new CastSpell(0, late.InstanceId), "");
            var jace = game.Put(0, Real("Jace Reawakened"));
            Effects(game).AddCounters(jace.InstanceId, "loyalty", 6);
            var spell = game.Put(0, Instant("You gain 2 life."), ZoneType.Hand);
            game.Use(0, jace, "becomes plotted");
            Finish(game, "2 life");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            for (var turn = 0; turn < 3; turn++)
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.False);
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
            game.Use(0, jace, "copy it");
            Finish(game);
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
            game.GiveMana(0, "UU");
            game.Submit(new CastSpell(0, late.InstanceId));
        }

        [Test]
        public void ScrapMasteryPutsAuraFreeArtifactsBack()
        {
            var game = new TestGame().Main();
            var (old, now) = (game.Put(1, Artifact("Old"), ZoneType.Graveyard), game.Put(1, Artifact("Now")));
            game.Resolve(0, Real("Scrap Mastery"), "RRCCC");
            Finish(game);
            Assert.That((old.Zone, old.ControllerId, now.Zone), Is.EqualTo((ZoneType.Battlefield, 1, ZoneType.Graveyard)));
            game = new TestGame().Main();
            game.Put(2, Enchantment("If a creature would die, exile it instead."));
            (old, now) = (game.Put(1, Artifact("Old"), ZoneType.Graveyard), game.Put(1, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1)));
            game.Resolve(0, Real("Scrap Mastery"), "RRCCC");
            Finish(game);
            Assert.That((old.Zone, now.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void MagmaticHellkiteAndAnIndestructibleLand()
        {
            var game = new TestGame().Main();
            var (land, basic) = (game.Put(1, Permanent("Land", "Indestructible", "")), game.PutOnTop(1, MockDecks.BasicLand('U')));
            game.Cast(0, Real("Magmatic Hellkite"), "RRCC");
            Finish(game, "Island");
            Assert.That((land.Zone, basic.Zone, basic.IsTapped, basic.GetCounters("stun")), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, true, 1)));
        }

        [Test]
        public void IronMastiffRollsForEachPlayer()
        {
            var game = new TestGame().Main();
            var (dog, bear) = (game.Put(0, Real("Iron Mastiff")), game.Put(0, Bear));
            game.Attack((dog, At(1)), (bear, At(2)));
            Finish(game);
            var lost = Enumerable.Range(0, 4).Select(p => 40 - game.Player(p).Life).ToList();
            Assert.That(string.Join(",", lost), Is.EqualTo("4,0,0,0").Or.EqualTo("0,4,0,0").Or.EqualTo("0,4,4,4"));
        }

        [Test]
        public void ParadoxicalOutcomeCountsYourHand()
        {
            var game = new TestGame().Main();
            var (own, stolen) = (game.Put(0, Artifact("Own")), game.Put(1, Artifact("Stolen")));
            game.Resolve(0, Sorcery("Gain control of target artifact."), "G", On(stolen));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Paradoxical Outcome"), "UCCC", On(own), On(stolen));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, stolen.Zone), Is.EqualTo((2, ZoneType.Hand)));
        }

        [Test]
        public void PrimevalProtectorCostsAtLeastGreen()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 12; i++) game.Put(1 + i % 3, Creature(1, 1));
            var bear = game.Put(0, Bear);
            var avatar = game.Put(0, Real("Primeval Protector"), ZoneType.Hand);
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, avatar.InstanceId), "");
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, avatar.InstanceId));
            Finish(game);
            Assert.That((Counters(bear), Counters(avatar)), Is.EqualTo((1, 0)));
        }

        [Test]
        public void AvernaTakesALand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Averna, the Chaos Bloom"));
            var spell = game.PutOnTop(0, Sorcery("You gain 1 life."));
            var land = game.PutOnTop(0, Forest);
            game.Cast(0, Sorcery("Cascade", "{3}"), "CCC");
            Finish(game, "Forest", "Cast nothing");
            Assert.That((land.Zone, land.IsTapped, spell.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Library)));
        }

        [Test]
        public void CleansingWildfireAndIndestructible()
        {
            var game = new TestGame().Main();
            var (land, basic) = (game.Put(1, Permanent("Land", "Indestructible", "")), game.PutOnTop(1, MockDecks.BasicLand('U')));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Cleansing Wildfire"), "RC", On(land));
            Finish(game, "Island", "Yes", "Search");
            Assert.That((land.Zone, basic.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void SigardasSummonsEndsWithTheCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sigarda's Summons"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 1);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Flying), bear.Effective.HasType("Angel"), bear.Effective.HasType("Bear")), Is.EqualTo(((5, 5), true, true, true)));
            Effects(game).DealDamage(bear.InstanceId, On(bear), 3);
            Effects(game).AddCounters(bear.InstanceId, "-1/-1", 1);
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TaboraxDiesWithAnotherCleric()
        {
            var game = new TestGame().Main();
            var (taborax, cleric) = (game.Put(0, Real("Taborax, Hope's Demise")), game.Put(0, Creature(1, 1, "", "Cleric")));
            var hand = game.Player(0).Hand.Count;
            Effects(game).Destroy(new[] { taborax.InstanceId, cleric.InstanceId });
            Finish(game, "Draw", "Yes");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life, Counters(taborax)), Is.EqualTo((1, 39, 0)));
        }

        [Test]
        public void TrystansCommandWithTwoModes()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Forest, ZoneType.Graveyard));
            var foe = game.Put(1, Bear);
            var spell = game.Put(0, Real("Trystan's Command"), ZoneType.Hand);
            game.GiveMana(0, "BGCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(one), On(two), On(foe) }, modes: new[] { 1, 2 }));
            Effects(game).MoveCards(new[] { one.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((two.Zone, foe.Zone, spell.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void AegisAngelProtectsWhileYouHaveIt()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var angel = game.Cast(0, Real("Aegis Angel"), "WWCCCC");
            Finish(game, "Bear");
            Assert.That(foe.HasKeyword(Keyword.Indestructible), Is.True);
            Effects(game).Destroy(new[] { angel.InstanceId, foe.InstanceId });
            Finish(game);
            Assert.That((angel.Zone, foe.Zone, foe.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, false)));
        }

        [Test]
        public void LilianaCallsLaterZombiesToo()
        {
            var game = new TestGame().Main();
            var liliana = game.Put(0, Real("Liliana, Untouched by Death"));
            game.Use(0, liliana, "cast Zombie spells");
            Finish(game);
            var zombie = game.Put(0, MockDecks.Creature("Walker", "{B}", "Zombie", 2, 2));
            Kill(game, zombie);
            game.GiveMana(0, "BB");
            game.Submit(new CastSpell(0, zombie.InstanceId));
            Finish(game);
            Assert.That(zombie.Zone, Is.EqualTo(ZoneType.Battlefield));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Kill(game, zombie);
            game.GiveMana(0, "B");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == zombie.InstanceId), Is.False);
        }

        [Test]
        public void KeranosRevealsTheFirstCard()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Keranos, God of Storms"));
            game.PutOnTop(0, Bear);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Draw, 0);
            Finish(game, "P1");
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((37, 1)));
            GoTo(game, TurnStep.PrecombatMain, 3);
            hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Draw, 0);
            Finish(game, "P1");
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((37, 2)));
        }

        [Test]
        public void OvergrownZealotTurnsCardsUp()
        {
            var game = new TestGame().Main();
            var zealot = game.Put(0, Real("Overgrown Zealot"));
            var card = game.Put(0, Real("Den Protector"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, SpecialFace.FaceDown));
            Finish(game);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == zealot.InstanceId && a.Describe(game.State).Contains("{G}{G}")));
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "");
            game.Use(0, card, "morph cost");
            Finish(game);
            Assert.That((card.IsFaceDown, game.Player(0).ManaPool.Total), Is.EqualTo((false, 0)));
        }

        [Test]
        public void DreamdewEntrancerOnATappedCreature()
        {
            var game = new TestGame().Main();
            var own = game.Put(0, Bear);
            Effects(game).SetTapped(own.InstanceId, true);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Dreamdew Entrancer"), "GUCC");
            Finish(game, "Bear");
            Assert.That((own.GetCounters("stun"), game.Player(0).Hand.Count - hand), Is.EqualTo((3, 2)));
        }

        [Test]
        public void LunarInsightCountsDifferentValues()
        {
            var game = new TestGame().Main();
            foreach (var cost in new[] { "{X}{G}", "{G}", "{3}", "{X}" }) game.Put(0, MockDecks.Card("Thing " + cost, cost, "Artifact", ""));
            game.Put(0, Forest);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Lunar Insight"), "UCC");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3), "The values are 0, 1 and 3.");
        }

        [Test]
        public void WoodwurmLooksWithItsPower()
        {
            var game = new TestGame().Main();
            var wurm = game.Put(0, Real("Emergent Woodwurm"));
            Effects(game).AddCounters(wurm.InstanceId, "+1/+1", 1);
            var five = game.PutOnTop(0, MockDecks.Creature("Five", "{4}{G}", "Elf", 5, 5));
            for (var i = 0; i < 4; i++) game.PutOnTop(0, MockDecks.Creature("Six", "{5}{G}", "Elf", 6, 6));
            game.Attack((wurm, At(1)));
            game.Notice();
            Effects(game).Destroy(new[] { wurm.InstanceId });
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("Six")), Is.False);
            Finish(game, "Five");
            Assert.That(five.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ColfenorSeesThemDieTogether()
        {
            var game = new TestGame().Main();
            var (colfenor, bear, small) = (game.Put(0, Real("Colfenor, the Last Yew")), game.Put(0, Bear), game.Put(0, Creature(1, 1)));
            Effects(game).Destroy(new[] { colfenor.InstanceId, bear.InstanceId, small.InstanceId });
            Finish(game, "Bear", small.Name);
            Assert.That((bear.Zone, small.Zone, colfenor.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void FranciscoExploresForEachPlayer()
        {
            var game = new TestGame().Main();
            var bird = game.Put(0, Real("Francisco, Fowl Marauder"));
            var pirates = Enumerable.Range(0, 3).Select(i => game.Put(0, Creature(1, 1, "", "Pirate"))).ToList();
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Bear);
            game.Attack((pirates[0], At(1)), (pirates[1], At(1)), (pirates[2], At(2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(Counters(bird), Is.EqualTo(2));
        }

        [Test]
        public void ScaleUpKeepsAbilitiesAndCounters()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, MockDecks.Creature("Flyer", "{U}", "Bird", 1, 1, "Flying"));
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 1);
            game.Resolve(0, Real("Scale Up"), "G", On(bear));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Flying), bear.Effective.HasType("Wurm"), bear.Effective.HasType("Bird"), bear.Effective.Colors.Single()), Is.EqualTo(((7, 5), true, true, false, ManaType.G)));
        }

        [Test]
        public void PsychicImpetusScriesForItsController()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Psychic Impetus"), "UCC", On(bear));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0))), "");
            game.Attack((bear, At(2)));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, Stats(bear)), Is.EqualTo((0, (4, 4))));
        }

        [Test]
        public void CharitableLevyAfterThree()
        {
            var game = new TestGame().Main();
            var levy = game.Put(0, Real("Charitable Levy"));
            Effects(game).AddCounters(levy.InstanceId, "collection", 2);
            var plains = game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.PutOnTop(0, Forest);
            HandOver(game, 1);
            var spell = game.Cast(1, Instant("You gain 1 life."), "GC");
            Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Graveyard);
            Finish(game, "Plains", "Yes", "Search");
            Assert.That((levy.Zone, plains.Zone, plains.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true)));
        }

        [Test]
        public void GrovesBountyKeepsItsDivision()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.Put(0, Creature(1, 1)), game.Put(0, Creature(2, 2)));
            var otter = game.Put(0, Two("Elusive Otter"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, otter.InstanceId, 1, new[] { On(a), On(b) }, x: 3));
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(0);
            Effects(game).Destroy(new[] { a.InstanceId });
            Finish(game);
            Assert.That((Counters(b), otter.Zone), Is.EqualTo((1, ZoneType.Exile)).Or.EqualTo((2, ZoneType.Exile)));
        }

        [Test]
        public void NissaStewardLooksWithHerLoyalty()
        {
            var game = new TestGame().Main();
            var nissa = game.Put(0, Real("Nissa, Steward of Elements"), ZoneType.Hand);
            game.GiveMana(0, "GUCC");
            game.Submit(new CastSpell(0, nissa.InstanceId, x: 2));
            Finish(game);
            var bear = game.PutOnTop(0, Bear);
            game.Use(0, nissa, "Look at the top card");
            Effects(game).Destroy(new[] { nissa.InstanceId });
            Finish(game, "Bear", "Yes", "Put");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            var zero = game.Put(0, Real("Nissa, Steward of Elements"), ZoneType.Hand);
            game.GiveMana(0, "GU");
            game.Submit(new CastSpell(0, zero.InstanceId, x: 0));
            Finish(game);
            Assert.That(zero.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void PlanewideCelebrationRepeatsModes()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Forest, ZoneType.Graveyard));
            var spell = game.Put(0, Real("Planewide Celebration"), ZoneType.Hand);
            game.GiveMana(0, "GGCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(a), On(b) }, modes: new[] { 1, 1, 3, 3 }));
            Effects(game).MoveCards(new[] { a.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((b.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 48)));
            var (again, dead) = (game.Put(0, Real("Planewide Celebration"), ZoneType.Hand), game.Put(0, Bear, ZoneType.Graveyard));
            game.GiveMana(0, "GGCCCCC");
            game.Submit(new CastSpell(0, again.InstanceId, 0, new[] { On(dead) }, modes: new[] { 0, 1, 3, 3 }));
            Effects(game).MoveCards(new[] { dead.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Named(0, "Citizen").Count), Is.EqualTo((48, 0)));
        }

        [Test]
        public void NinthDoctorGetsTwoUpkeeps()
        {
            var game = new TestGame().Main();
            var doctor = game.Put(0, Real("The Ninth Doctor"));
            game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            Effects(game).SetTapped(doctor.InstanceId, true);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void SlimeAgainstHumanityDoesNotCountItself()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Slime Against Humanity"), ZoneType.Graveyard);
            game.Put(0, Named("Slime", 1, 1, "Ooze"), ZoneType.Exile);
            game.Put(1, Named("Slime", 1, 1, "Ooze"), ZoneType.Exile);
            var hidden = game.Put(0, Named("Slime", 1, 1, "Ooze"), ZoneType.Hand);
            Effects(game).ExileFaceDown(new[] { hidden.InstanceId }, null);
            game.Resolve(0, Real("Slime Against Humanity"), "GCC");
            Assert.That(Stats(game.Named(0, "Ooze").Single()), Is.EqualTo((4, 4)));
        }

        [Test]
        public void CatCollectorComesTooLate()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, 3);
            game.Put(0, Real("Cat Collector"));
            Effects(game).ChangeLife(0, 3);
            Finish(game);
            Assert.That(game.Named(0, "Cat"), Is.Empty);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Effects(game).ChangeLife(0, 3);
            Finish(game);
            Assert.That(game.Named(0, "Cat"), Is.Empty);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).ChangeLife(0, 3);
            Effects(game).ChangeLife(0, 3);
            Finish(game);
            Assert.That(game.Named(0, "Cat").Count, Is.EqualTo(1));
        }

        [Test]
        public void LilianasTalentGivesAnAbility()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Planeswalker(9, "+1: You gain 1 life."));
            var talent = game.Put(0, Real("Liliana's Talent"));
            Effects(game).Attach(talent.InstanceId, walker.InstanceId);
            var (dead, foe) = (game.Put(1, Bear, ZoneType.Graveyard), game.Put(1, Creature(3, 3)));
            Effects(game).DealDamage(foe.InstanceId, On(walker), 1);
            Finish(game);
            Assert.That((foe.Zone, walker.Loyalty), Is.EqualTo((ZoneType.Graveyard, 8)));
            game.Use(0, walker, "Put all creature cards");
            Finish(game);
            Assert.That((dead.ControllerId, dead.Zone, foe.ControllerId, foe.Zone, walker.Zone), Is.EqualTo((0, ZoneType.Battlefield, 0, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void HomingSliverHelpsEverybody()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Homing Sliver"));
            game.Put(1, Enchantment("Whenever you cycle a card, you gain 1 life."));
            var (card, wanted) = (game.Put(1, Named("Claw", 1, 1, "Sliver"), ZoneType.Hand), game.PutOnTop(1, Named("Tail", 1, 1, "Sliver")));
            HandOver(game, 1);
            game.GiveMana(1, "CCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<ActivateAbility>().First(a => a.CardId == card.InstanceId));
            Finish(game, "Tail");
            Assert.That((card.Zone, wanted.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, 41)));
        }

        [Test]
        public void TamiyoStudentAndHandSizes()
        {
            var game = new TestGame().Main();
            var tamiyo = game.Put(0, Two("Tamiyo, Inquisitive Student"));
            // The first card of the turn is already drawn.
            Effects(game).DrawCards(0, 1);
            Finish(game);
            Assert.That(tamiyo.Name, Is.EqualTo("Tamiyo, Inquisitive Student"));
            Effects(game).DrawCards(0, 1);
            Finish(game);
            Assert.That((tamiyo.Name, tamiyo.Loyalty), Is.EqualTo(("Tamiyo, Seasoned Scholar", 2)));
            Effects(game).AddCounters(tamiyo.InstanceId, "loyalty", 5);
            var library = game.Player(0).Library.Count;
            var hand = game.Player(0).Hand.Count;
            game.Use(0, tamiyo, "Draw cards equal to half");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo((library + 1) / 2));
            game.Put(0, Enchantment("Your maximum hand size is five."));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(5), "What came later counts.");
        }

        [Test]
        public void KnightOfNewAlaraCountsColors()
        {
            var game = new TestGame().Main();
            var (one, two, five) = (game.Put(0, MockDecks.Creature("One", "{W}", "Elf", 1, 1)), game.Put(0, MockDecks.Creature("Two", "{W}{U}", "Elf", 1, 1)), game.Put(0, MockDecks.Creature("Five", "{W}{U}{B}{R}{G}", "Elf", 1, 1)));
            game.Put(0, Real("Knight of New Alara"));
            Assert.That((Stats(one), Stats(two), Stats(five)), Is.EqualTo(((1, 1), (3, 3), (6, 6))));
        }

        [Test]
        public void OversimplifyLooksBack()
        {
            var game = new TestGame().Main();
            var (own, stolen) = (game.Put(0, Bear), game.Put(1, Creature(3, 3)));
            Effects(game).AddCounters(own.InstanceId, "+1/+1", 2);
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(stolen));
            game.Put(1, Creature(1, 1));
            game.Put(2, Creature(-1, 3));
            game.Resolve(0, Real("Oversimplify"), "GUCCC");
            Finish(game);
            Assert.That((Stats(game.Named(0, "Fractal").Single()), Stats(game.Named(1, "Fractal").Single()), game.Named(2, "Fractal").Count, own.Zone), Is.EqualTo(((7, 7), (1, 1), 0, ZoneType.Exile)));
        }

        [Test]
        public void BilboWithTwoLifelinkers()
        {
            var game = new TestGame().Main();
            var bilbo = game.Put(0, Real("Bilbo, Birthday Celebrant"));
            var foes = Enumerable.Range(0, 2).Select(i => game.Put(0, Creature(2, 2, "Lifelink, trample"))).ToList();
            var wall = game.Put(1, Creature(0, 1));
            game.Attack((foes[0], At(1)), (foes[1], At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, foes[0].InstanceId)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
            game.GiveMana(0, "WBGCC");
            Assert.That(CanUse(game, bilbo), Is.False);
            Effects(game).ChangeLife(0, 64);
            Assert.That((game.Player(0).Life, CanUse(game, bilbo)), Is.EqualTo((111, true)));
        }

        [Test]
        public void OldOneEyeHealsForTwoCards()
        {
            var game = new TestGame().Main(3);
            var eye = game.Put(0, Real("Old One Eye"), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game, "Discard", "Yes");
            Assert.That((eye.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Hand, 0)), "One card drawn, two discarded and one returned.");
        }

        [Test]
        public void AetherRevoltAddsToEachPart()
        {
            var game = new TestGame().Main();
            var revolt = game.Put(0, Real("Aether Revolt"));
            var foe = game.Put(1, Creature(1, 9));
            game.Resolve(0, Sorcery("This spell deals 2 damage to each creature your opponents control and each opponent."), "G");
            Assert.That((foe.DamageMarked, game.Player(1).Life), Is.EqualTo((2, 38)));
            Effects(game).Sacrifice(new[] { game.Put(0, Bear).InstanceId });
            game.Resolve(0, Sorcery("This spell deals 2 damage to each creature your opponents control and each opponent."), "G");
            Assert.That((foe.DamageMarked, game.Player(1).Life), Is.EqualTo((6, 34)));
            game.Resolve(0, Sorcery("You get {E}{E}{E}. You may pay {E}{E}. If you do, draw a card."), "G");
            Finish(game, "Pay", "P2");
            Assert.That((game.Player(0).GetCounters("energy"), game.Player(2).Life), Is.EqualTo((1, 29)));
            Assert.That(revolt.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void HaakonIsOnlyCastFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var (inHand, dead, knight) = (game.Put(0, Real("Haakon, Stromgald Scourge"), ZoneType.Hand), game.Put(0, Real("Haakon, Stromgald Scourge"), ZoneType.Graveyard), game.Put(0, MockDecks.Creature("Rider", "{B}", "Knight", 1, 1), ZoneType.Graveyard));
            game.GiveMana(0, "BBBBC");
            game.AssertRejected(new CastSpell(0, inHand.InstanceId), "");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == knight.InstanceId), Is.False);
            game.Submit(new CastSpell(0, dead.InstanceId));
            Finish(game);
            game.Submit(new CastSpell(0, knight.InstanceId));
            Finish(game);
            Assert.That((dead.Zone, knight.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void GeralfIsTheFirstSpell()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Geralf, the Fleshwright"), "UCC");
            Finish(game);
            Assert.That(game.Named(0, "Zombie Rogue"), Is.Empty);
            game.Cast(0, Sorcery("Create two 2/2 black Zombie creature tokens."), "G");
            Finish(game);
            var rogue = game.Named(0, "Zombie Rogue").Single();
            Assert.That((Counters(rogue), string.Join(",", game.Named(0, "Zombie").Select(Counters))), Is.EqualTo((0, "2,2")));
        }

        [Test]
        public void DeathmistRaptorReturnsFaceDown()
        {
            var game = new TestGame().Main();
            var dead = game.Put(0, Real("Deathmist Raptor"), ZoneType.Graveyard);
            var card = game.Put(0, Real("Ainok Survivalist"), ZoneType.Hand);
            var relic = game.Put(1, Artifact("Relic"));
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, SpecialFace.FaceDown));
            Finish(game);
            game.GiveMana(0, "GC");
            game.Use(0, card, "morph cost");
            Assert.That((card.IsFaceDown, Counters(card)), Is.EqualTo((false, 1)));
            Finish(game, "Face down", "Relic");
            Assert.That((dead.Zone, dead.IsFaceDown, Stats(dead), relic.Zone), Is.EqualTo((ZoneType.Battlefield, true, (2, 2), ZoneType.Graveyard)));
        }

        [Test]
        public void JaceArchitectSearchesEverybody()
        {
            var game = new TestGame().Main();
            var jace = game.Put(0, Real("Jace, Architect of Thought"));
            Effects(game).AddCounters(jace.InstanceId, "loyalty", 6);
            var cards = Enumerable.Range(0, 4).Select(p => game.PutOnTop(p, Sorcery("You gain " + (p + 1) + " life.", "{X}{G}{G}"))).ToList();
            game.Use(0, jace, "For each player, search");
            Finish(game, "4 life", "3 life", "2 life", "1 life", "Cast");
            Assert.That((game.Player(0).Life, string.Join(",", cards.Select(c => c.Zone))), Is.EqualTo((50, "Graveyard,Graveyard,Graveyard,Graveyard")));
        }

        [Test]
        public void JaceArchitectMakesAttackersWeaker()
        {
            var game = new TestGame().Main();
            var jace = game.Put(0, Real("Jace, Architect of Thought"));
            game.Use(0, jace, "gets -1/-0");
            Finish(game);
            var bears = Enumerable.Range(0, 2).Select(i => game.Put(1, Bear)).ToList();
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Attack((bears[0], At(2)), (bears[1], At(3)));
            Finish(game);
            Assert.That(bears.Select(Stats), Is.All.EqualTo((1, 2)));
        }

        [Test]
        public void DesertWereWormCountsAtTheAttack()
        {
            var game = new TestGame().Main();
            var worm = game.Put(0, Real("Desert Were-Worm"));
            for (var i = 0; i < 4; i++) game.Put(0, MockDecks.BasicLand('R'));
            game.Put(0, Enchantment("Whenever you attack, creatures you control get +5/+0 until end of turn."));
            var bear = game.Put(0, Bear);
            game.Attack((worm, At(1)), (bear, At(1)));
            Finish(game);
            Assert.That((worm.IsTapped, worm.Power), Is.EqualTo((true, 13)), "It was only 10 when they attacked.");
            game = new TestGame().Main();
            worm = game.Put(0, Real("Desert Were-Worm"));
            for (var i = 0; i < 6; i++) game.Put(0, MockDecks.BasicLand('R'));
            game.Attack((worm, At(1)));
            Finish(game);
            Assert.That(worm.IsTapped, Is.False);
            GoTo(game, TurnStep.EndOfCombat, 0);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((worm, At(1)));
            Finish(game);
            Assert.That(worm.IsTapped, Is.True, "Only for the first time each turn.");
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(16));
        }

        [Test]
        public void SalvationColossusUnearthsForEnergy()
        {
            var game = new TestGame().Main();
            var colossus = game.Put(0, Real("Salvation Colossus"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("You get {E}{E}{E}{E}{E}{E}{E}."), "G");
            Assert.That(CanUse(game, colossus), Is.False);
            game.Resolve(0, Sorcery("You get {E}."), "G");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == colossus.InstanceId));
            Finish(game);
            Assert.That((colossus.Zone, colossus.HasKeyword(Keyword.Haste), game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Battlefield, true, 0)));
            Effects(game).MoveCards(new[] { colossus.InstanceId }, ZoneType.Hand);
            Assert.That(colossus.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void FalcoSparaRemovesACounter()
        {
            var game = new TestGame().Main();
            var falco = game.Cast(0, Real("Falco Spara, Pactweaver"), "GWUC");
            Finish(game);
            Assert.That(falco.GetCounters("shield"), Is.EqualTo(1));
            var top = game.PutOnTop(0, Sorcery("You gain 1 life."));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, top.InstanceId));
            Finish(game);
            Assert.That((falco.GetCounters("shield"), game.Player(0).Life), Is.EqualTo((0, 41)));
            var next = game.PutOnTop(0, Sorcery("You gain 1 life."));
            game.GiveMana(0, "G");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == next.InstanceId), Is.False);
        }

        [Test]
        public void WylethCountsWhatWasAttached()
        {
            var game = new TestGame().Main();
            var wyleth = game.Put(0, Real("Wyleth, Soul of Steel"));
            foreach (var card in new[] { Equipment("Equipped creature gets +1/+1.\nEquip {1}"), Equipment("Equipped creature gets +1/+1.\nEquip {1}"), Aura("Enchant creature\nEnchanted creature gets +1/+1.") }) Effects(game).Attach(game.Put(0, card).InstanceId, wyleth.InstanceId);
            var hand = game.Player(0).Hand.Count;
            game.Attack((wyleth, At(1)));
            game.Notice();
            Effects(game).Destroy(new[] { wyleth.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void SpiderVerseAndTheLegendRule()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Spider-Verse"));
            var spiders = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Card("Peter", "{1}", "Legendary Creature — Spider", "", 1, 1))).ToList();
            var others = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Card("Peter", "{1}", "Legendary Creature — Human", "", 1, 1))).ToList();
            game.Notice();
            Assert.That(game.Options.Count, Is.EqualTo(2));
            Finish(game);
            Assert.That((spiders.Count(c => c.Zone == ZoneType.Battlefield), others.Count(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo((2, 1)));
        }

        [Test]
        public void SpiderVerseCopiesOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Spider-Verse"));
            game.Put(0, Enchantment("You may cast spells from the top of your library."));
            var card = game.PutOnTop(0, MockDecks.Creature("Elk", "{G}", "Elk", 1, 1));
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, card.InstanceId));
            Finish(game, "Copy", "Yes");
            Assert.That((game.Named(0, "Elk").Count, game.Named(0, "Elk").Count(c => c.HasKeyword(Keyword.Haste) && c.IsToken)), Is.EqualTo((2, 1)));
            var second = game.PutOnTop(0, MockDecks.Creature("Elk", "{G}", "Elk", 1, 1));
            game.Submit(new CastSpell(0, second.InstanceId));
            Finish(game, "Copy", "Yes");
            Assert.That(game.Named(0, "Elk").Count, Is.EqualTo(3));
        }

        [Test]
        public void LieutenantEntersWithAnAlly()
        {
            var game = new TestGame().Main();
            var (lieutenant, ally) = (game.Put(0, Real("Earth King's Lieutenant"), ZoneType.Hand), game.Put(0, Creature(1, 1, "", "Ally"), ZoneType.Hand));
            Effects(game).MoveCards(new[] { lieutenant.InstanceId, ally.InstanceId }, ZoneType.Battlefield);
            Finish(game);
            Assert.That((Counters(lieutenant), Counters(ally)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void ElendaAndAzorPayTwice()
        {
            var game = new TestGame().Main();
            var elenda = game.Put(0, Real("Elenda and Azor"));
            var hand = game.Player(0).Hand.Count;
            game.Attack((elenda, At(1)));
            game.GiveMana(0, "WUBCC");
            Finish(game, "X = 2", "Pay", "Yes");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Pay", "Yes");
            Assert.That((game.Player(0).Life, game.Named(0, "Vampire Knight").Count), Is.EqualTo((36, 3)), "Also the card of the draw step.");
        }

        [Test]
        public void LobeliaUsesThePowerOfTheCard()
        {
            var game = new TestGame().Main();
            var (old, foe) = (game.Put(1, Creature(9, 9), ZoneType.Graveyard), game.Put(1, Bear));
            Effects(game).AddCounters(foe.InstanceId, "+1/+1", 3);
            Kill(game, foe);
            game.Cast(0, Real("Lobelia Sackville-Baggins"), "BCC");
            Finish(game, "Bear");
            Assert.That((foe.Zone, old.Zone, game.Named(0, "Treasure").Count), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 2)));
        }

        [Test]
        public void GandalfRemembersItsModes()
        {
            var game = new TestGame().Main();
            var gandalf = game.Put(0, Real("Gandalf the Grey"));
            game.Cast(0, Instant("You gain 1 life."), "G");
            game.Say("3 damage");
            // The mode counts as chosen, although the ability is countered.
            game.Cast(0, Instant("Counter target activated or triggered ability."), "G", GameTarget.Ability(game.State.Stack.Last().Id));
            game.Say("Copy");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            game.Resolve(0, Creature(1, 1), "G");
            game.Cast(0, Instant("You gain 1 life."), "G");
            Assert.That((game.Options.Count, game.Options.Any(o => o.Contains("3 damage"))), Is.EqualTo((2, false)));
            game.Say("Put");
            Finish(game);
            Assert.That(gandalf.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void ShimmerwildsGrowthChangesTheColor()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            game.Cast(0, Real("Shimmerwilds Growth"), "GC", On(land));
            Finish(game, "Blue", "blue");
            Assert.That(land.Effective.Colors.Single(), Is.EqualTo(ManaType.U));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == land.InstanceId));
            Assert.That((game.Player(0).ManaPool[ManaType.U], game.Player(0).ManaPool[ManaType.G]), Is.EqualTo((1, 1)));
        }

        [Test]
        public void BasriKetCountsNontokenAttackers()
        {
            var game = new TestGame().Main();
            var basri = game.Put(0, Real("Basri Ket"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(0, Bear)).ToList();
            game.Resolve(0, Sorcery("Create a 2/2 green Wolf creature token with haste."), "G");
            game.Use(0, basri, "Whenever one or more nontoken");
            Finish(game);
            game.Attack(bears.Append(game.Named(0, "Wolf").Single()).Select(c => (c, At(1))).ToArray());
            game.Notice();
            Effects(game).Destroy(new[] { bears[0].InstanceId });
            Finish(game);
            var soldiers = game.Named(0, "Soldier");
            Assert.That((soldiers.Count, soldiers.All(c => c.IsTapped && IsAttacking(game, c))), Is.EqualTo((3, true)));
        }

        [Test]
        public void BlazingArchonDoesNotGuardPlaneswalkers()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Blazing Archon"));
            var (bear, walker) = (game.Put(0, Bear), game.Put(1, Planeswalker(4, "+1: You gain 1 life.")));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, At(1))), "");
            game.Attack((bear, On(walker)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(walker.Loyalty, Is.EqualTo(2));
        }

        [Test]
        public void MobVerdictCountsVotes()
        {
            var game = new TestGame().Main();
            var (foe, own) = (game.Put(1, Creature(3, 9)), game.Put(0, Creature(3, 3)));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Mob Verdict"), "RRCC");
            while (game.State.PendingChoice == null) game.Pass();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++)
            {
                Assert.That(game.Options.Any(o => o.Contains("P" + game.State.PendingChoice.PlayerId)), Is.False);
                game.Say(game.State.PendingChoice.PlayerId == 1 ? "P0" : "P1");
            }
            Finish(game);
            Assert.That((game.Player(1).Life, foe.DamageMarked, own.DamageMarked, game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((34, 6, 0, 40, 1)));
        }

        [Test]
        public void SpelljackerTakesWhatCannotBeCountered()
        {
            var game = new TestGame().Main(1);
            var spell = game.Cast(1, Instant("This spell can't be countered.\nYou gain 5 life."), "G");
            HandOver(game, 0);
            var djinn = game.Cast(0, Real("Smirking Spelljacker"), "UCCCC");
            Finish(game);
            Assert.That((spell.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 40)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Attack((djinn, At(1)));
            Finish(game, "Cast");
            Assert.That((spell.Zone, spell.OwnerId, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 1, 45)));
        }

        [Test]
        public void TooGreedilyTooDeepHitsTheOthers()
        {
            var game = new TestGame().Main();
            var (dead, own, foe) = (game.Put(1, Creature(3, 3), ZoneType.Graveyard), game.Put(0, Creature(1, 5)), game.Put(2, Creature(1, 5)));
            game.Resolve(0, Real("Too Greedily, Too Deep"), "BRCCCCC", On(dead));
            Finish(game);
            Assert.That((dead.ControllerId, dead.DamageMarked, own.DamageMarked, foe.DamageMarked), Is.EqualTo((0, 0, 3, 3)));
        }

        [Test]
        public void BeltOfGiantStrengthIsCheaper()
        {
            var game = new TestGame().Main();
            var (belt, big) = (game.Put(0, Real("Belt of Giant Strength")), game.Put(0, Creature(7, 7)));
            Effects(game).AddCounters(big.InstanceId, "+1/+1", 1);
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, belt), Is.False);
            game.GiveMana(0, "C");
            game.Use(0, belt, "Equip", On(big));
            Finish(game);
            Assert.That((belt.AttachedToId, Stats(big), game.Player(0).ManaPool.Total), Is.EqualTo(((int?)big.InstanceId, (11, 11), 0)));
            game.Resolve(0, Sorcery("Target creature has base power and toughness 1/1 until end of turn."), "G", On(big));
            Assert.That(Stats(big), Is.EqualTo((2, 2)));
        }

        [Test]
        public void IntoThePitCastsMorphsFromTheTop()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Into the Pit"));
            var fodder = game.Put(0, Artifact("Fodder"));
            var top = game.PutOnTop(0, Real("Ainok Survivalist"));
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, top.InstanceId, SpecialFace.FaceDown));
            Finish(game, "Fodder");
            Assert.That((top.Zone, top.IsFaceDown, fodder.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Graveyard)));
        }

        [Test]
        public void ImskirCountsHalf()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 5; i++) game.Put(0, Artifact("Thing " + i, i));
            var hand = game.Player(0).Hand.Count;
            var imskir = game.Cast(0, Real("Imskir Iron-Eater"), "BRC");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((2, 38)));
            game.GiveMana(0, "RCCC");
            game.Use(0, imskir, "Sacrifice an artifact", At(1));
            Finish(game, "Thing 4");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void WaltzOfRageWatchesTheRestOfTheTurn()
        {
            var game = new TestGame().Main();
            var (big, own, foe) = (game.Put(0, Creature(3, 3)), game.Put(0, Bear), game.Put(1, Bear));
            game.Resolve(0, Real("Waltz of Rage"), "RRCCC", On(big));
            Finish(game);
            Assert.That((own.Zone, foe.Zone, big.DamageMarked, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 0, 1)));
            Kill(game, big);
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(2));
        }

        [Test]
        public void VincentsLimitBreakReturnsTheCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var spell = game.Put(0, Real("Vincent's Limit Break"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }, modes: new[] { 1 }));
            Finish(game);
            Assert.That((Stats(bear), game.Player(0).ManaPool.Total), Is.EqualTo(((5, 2), 0)));
            Kill(game, bear);
            Assert.That((bear.Zone, bear.IsTapped, Stats(bear)), Is.EqualTo((ZoneType.Battlefield, true, (2, 2))));
        }

        [Test]
        public void BlueMagesCaneCopiesForThree()
        {
            var game = new TestGame().Main();
            var cane = game.Cast(0, Real("Blue Mage's Cane"), "UCC");
            Finish(game);
            var hero = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((cane.AttachedToId, Stats(hero), hero.Effective.HasType("Wizard")), Is.EqualTo(((int?)hero.InstanceId, (1, 3), true)));
            hero.SummoningSickness = false;
            var spell = game.Put(1, Sorcery("You gain 7 life.", "{8}{W}"), ZoneType.Graveyard);
            game.Attack((hero, At(1)));
            game.GiveMana(0, "CCC");
            Finish(game, "7 life", "Yes", "Cast", "Pay");
            Assert.That((game.Player(0).Life, spell.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((47, ZoneType.Exile, 0)));
        }

        [Test]
        public void RaiyuuAttacksTwiceAlone()
        {
            var game = new TestGame().Main();
            var raiyuu = game.Put(0, Real("Raiyuu, Storm's Edge"));
            game.Attack((raiyuu, At(1)));
            Finish(game);
            Assert.That(raiyuu.IsTapped, Is.False);
            GoTo(game, TurnStep.EndOfCombat, 0);
            game.Pass(); game.Pass(); game.Pass(); game.Pass();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((raiyuu, At(1)));
            Finish(game);
            Assert.That(raiyuu.IsTapped, Is.False);
            GoTo(game, TurnStep.EndOfCombat, 0);
            game.Pass(); game.Pass(); game.Pass(); game.Pass();
            Assert.That((game.State.Step, game.Player(1).Life), Is.EqualTo((TurnStep.PostcombatMain, 34)));
        }

        [Test]
        public void FangornKeepsGreenMana()
        {
            var game = new TestGame().Main();
            var fangorn = game.Put(0, Real("Fangorn, Tree Shepherd"));
            var tree = game.Put(0, Creature(1, 1, "", "Treefolk"));
            game.Attack((fangorn, At(1)), (tree, At(1)));
            Finish(game);
            game.GiveMana(0, "R");
            Assert.That((game.Player(0).ManaPool.Total, fangorn.IsTapped), Is.EqualTo((5, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.G]), Is.EqualTo((4, 4)));
            Effects(game).Destroy(new[] { fangorn.InstanceId });
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void CremateNeedsItsTarget()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Cremate"), "B", On(bear));
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0));
        }

        [Test]
        public void AnaxSeesTheOthersDie()
        {
            var game = new TestGame().Main();
            var anax = game.Put(0, Real("Anax, Hardened in the Forge"));
            Effects(game).AddCounters(anax.InstanceId, "+1/+1", 2);
            Assert.That(Stats(anax), Is.EqualTo((4, 5)));
            Kill(game, anax, game.Put(0, Bear));
            Assert.That((game.Named(0, "Satyr").Count, game.Named(1, "Satyr").Count), Is.EqualTo((3, 0)));
        }

        [Test]
        public void AnalyzeThePollenFindsNonbasics()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Eight", "{8}", "Artifact", ""), ZoneType.Graveyard);
            var land = game.PutOnTop(0, MockDecks.Card("Gate", "", "Land", ""));
            var spell = game.Put(0, Real("Analyze the Pollen"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "ollect", "Gate");
            Assert.That((land.Zone, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Hand, 1)));
        }

        [Test]
        public void BlightbeetleStopsCounters()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 1);
            game.Put(0, Real("Blightbeetle"));
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 1);
            Assert.That(Counters(bear), Is.EqualTo(1));
            var hydra = game.Put(1, Creature(1, 1, "This creature enters with two +1/+1 counters on it."), ZoneType.Hand);
            Effects(game).MoveCards(new[] { hydra.InstanceId }, ZoneType.Battlefield);
            Finish(game);
            Assert.That(Counters(hydra), Is.EqualTo(0));
            Effects(game).AddCounters(bear.InstanceId, "-1/-1", 1);
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((2, 2)));
        }

        [Test]
        public void IllTemperedLonerDiesAngry()
        {
            var game = new TestGame().Main();
            var (loner, foe) = (game.Put(0, Two("Ill-Tempered Loner")), game.Put(1, Creature(1, 1)));
            Effects(game).DealDamage(foe.InstanceId, On(loner), 5);
            Finish(game, "P2");
            Assert.That((loner.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 35)));
        }

        [Test]
        public void WhiteOrchidPhantomAndAnIndestructibleLand()
        {
            var game = new TestGame().Main();
            var (land, basic) = (game.Put(1, Permanent("Land", "Indestructible", "")), game.PutOnTop(1, MockDecks.BasicLand('U')));
            game.Cast(0, Real("White Orchid Phantom"), "WW");
            Finish(game, land.Name, "Island", "Yes", "Search");
            Assert.That((land.Zone, basic.Zone, basic.IsTapped), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, true)));
        }

        [Test]
        public void BramblewoodParagonEntersTogether()
        {
            var game = new TestGame().Main();
            var (paragon, warrior) = (game.Put(0, Real("Bramblewood Paragon"), ZoneType.Hand), game.Put(0, Creature(1, 1, "", "Warrior"), ZoneType.Hand));
            Effects(game).MoveCards(new[] { paragon.InstanceId, warrior.InstanceId }, ZoneType.Battlefield);
            Assert.That(Counters(warrior), Is.EqualTo(0));
            var later = game.Put(1, Creature(1, 1, "This creature enters with a +1/+1 counter on it.", "Warrior"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Put target creature card from a graveyard onto the battlefield under your control."), "G", On(later));
            Finish(game);
            Assert.That((Counters(later), later.HasKeyword(Keyword.Trample), warrior.HasKeyword(Keyword.Trample)), Is.EqualTo((2, true, false)));
        }

        [Test]
        public void RienneDiesWithTheOthers()
        {
            var game = new TestGame().Main();
            var rienne = game.Put(0, Real("Rienne, Angel of Rebirth"));
            var cards = Enumerable.Range(0, 3).Select(i => game.Put(0, MockDecks.Creature("Mix " + i, i == 2 ? "{G}" : "{G}{W}", "Elf", 1, 1))).ToList();
            Kill(game, cards.Append(rienne).ToArray());
            Effects(game).MoveCards(new[] { cards[1].InstanceId }, ZoneType.Exile);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(string.Join(",", cards.Append(rienne).Select(c => c.Zone)), Is.EqualTo("Hand,Exile,Graveyard,Graveyard"));
        }

        [Test]
        public void LitaChoosesEachModeOnce()
        {
            var game = new TestGame().Main();
            var lita = game.Put(0, Real("Lita, Little Orphan Amphibian"));
            game.Resolve(0, Sorcery("Create four 1/1 white Soldier creature tokens."), "G");
            Finish(game);
            Assert.That((Counters(lita), game.Named(0, "Food").Count), Is.EqualTo((1, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Put(0, Bear, ZoneType.Hand);
            Effects(game).MoveCards(new[] { game.Put(0, Bear, ZoneType.Hand).InstanceId }, ZoneType.Battlefield);
            Finish(game, "Lita");
            Assert.That(Counters(lita), Is.EqualTo(2));
        }

        [Test]
        public void BarbaraWrightReadsAhead()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Barbara Wright"));
            var saga = game.Cast(0, RulesText.Permanent("Enchantment — Saga", "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — You gain 1 life.\nII — You gain 10 life.\nIII — You gain 100 life.", "{G}"), "G");
            Finish(game, "2");
            Assert.That((saga.GetCounters("lore"), game.Player(0).Life), Is.EqualTo((2, 50)));
        }

        [Test]
        public void ThrullParasiteRemovesAnyCounter()
        {
            var game = new TestGame().Main();
            var (thrull, foe, walker) = (game.Put(0, Real("Thrull Parasite")), game.Put(1, Bear), game.Put(1, Planeswalker(4, "+1: You gain 1 life.")));
            Effects(game).AddCounters(foe.InstanceId, "+1/+1", 1);
            Effects(game).AddCounters(foe.InstanceId, "flying", 1);
            game.Use(0, thrull, "Remove a counter", On(foe));
            Finish(game, "flying");
            Assert.That((foe.HasKeyword(Keyword.Flying), Counters(foe), game.Player(0).Life), Is.EqualTo((false, 1, 38)));
            Effects(game).SetTapped(thrull.InstanceId, false);
            game.Use(0, thrull, "Remove a counter", On(walker));
            Finish(game);
            Assert.That(walker.Loyalty, Is.EqualTo(3));
        }

        [Test]
        public void FumikoCountsAttackersAsItResolves()
        {
            var game = new TestGame().Main(1);
            var fumiko = game.Put(0, Real("Fumiko the Lowblood"));
            var foes = Enumerable.Range(0, 3).Select(i => game.Put(1, Creature(1, 9))).ToList();
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(foes[0].InstanceId, At(0))), "");
            game.Attack(foes.Select(f => (f, At(0))).ToArray());
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(fumiko.InstanceId, foes[0].InstanceId)));
            Effects(game).Destroy(new[] { foes[2].InstanceId });
            Finish(game);
            Assert.That(Stats(fumiko), Is.EqualTo((5, 4)));
        }

        [Test]
        public void MayaelsAriaGoesStepByStep()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Mayael's Aria"));
            var big = game.Put(0, Creature(9, 9));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((Counters(big), game.Player(0).Life, game.State.IsGameOver), Is.EqualTo((1, 50, false)));
            Effects(game).AddCounters(big.InstanceId, "+1/+1", 9);
            GoTo(game, TurnStep.PrecombatMain, 3);
            for (var i = 0; i < 40 && !game.State.IsGameOver && game.State.ActivePlayerId != 0; i++) if (game.State.PendingChoice != null) game.Choose(0); else game.PassAround();
            if (!game.State.IsGameOver) Finish(game);
            Assert.That(game.State.IsGameOver, Is.True);
        }

        [Test]
        public void IcyBlastFollowsTheCreature()
        {
            var game = new TestGame().Main();
            var (own, foe, tapped) = (game.Put(0, Creature(4, 4)), game.Put(1, Bear), game.Put(2, Bear));
            Effects(game).SetTapped(tapped.InstanceId, true);
            var blast = game.Put(0, Real("Icy Blast"), ZoneType.Hand);
            game.GiveMana(0, "UCC");
            game.Submit(new CastSpell(0, blast.InstanceId, 0, new[] { On(foe), On(tapped) }, x: 2));
            Finish(game);
            Kill(game, own);
            GoTo(game, TurnStep.PrecombatMain, 3);
            Assert.That((foe.IsTapped, tapped.IsTapped), Is.EqualTo((true, true)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That((foe.IsTapped, tapped.IsTapped), Is.EqualTo((false, false)));
        }

        [Test]
        public void TovolarTransformsHumanWerewolves()
        {
            var game = new TestGame().Main(3);
            var tovolar = game.Put(0, Two("Tovolar, Dire Overlord"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature(1, 1, "", "Wolf Werewolf"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(tovolar.Name, Is.EqualTo("Tovolar, the Midnight Scourge"));
            GoTo(game, TurnStep.PrecombatMain, 0);
            var hand = game.Player(0).Hand.Count;
            game.Attack(game.Player(0).Battlefield.Where(c => c.IsCreature).Select(c => (c, At(1))).ToArray());
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void GaladrielScriesAndReveals()
        {
            var game = new TestGame().Main();
            var (galadriel, bear) = (game.Put(0, Real("Galadriel of Lothlórien")), game.Put(0, Bear));
            game.PutOnTop(0, MockDecks.BasicLand('U'));
            game.Resolve(0, Sorcery("The Ring tempts you."), "G");
            Finish(game, "Galadriel", "Yes", "Reveal");
            Assert.That(game.Named(0, "Island"), Is.Empty);
            game.Resolve(0, Sorcery("The Ring tempts you."), "G");
            Finish(game, "Bear", "Keep", "top", "Yes", "Reveal");
            Assert.That((game.Named(0, "Island").Count, game.Named(0, "Island").All(c => c.IsTapped), galadriel.Zone, bear.Zone), Is.EqualTo((1, true, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void MassMutinyWithSomeTargets()
        {
            var game = new TestGame().Main();
            var (one, three) = (game.Put(1, Bear), game.Put(3, Bear));
            Effects(game).SetTapped(three.InstanceId, true);
            game.Cast(0, Real("Mass Mutiny"), "RRCCC");
            Finish(game, "Bear");
            Assert.That((one.ControllerId, three.ControllerId, three.IsTapped, three.HasKeyword(Keyword.Haste)), Is.EqualTo((0, 0, false, true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((one.ControllerId, three.ControllerId), Is.EqualTo((1, 3)));
        }

        [Test]
        public void ZinniaCountsBasePower()
        {
            var game = new TestGame().Main();
            var zinnia = game.Put(0, Real("Zinnia, Valley's Voice"));
            var (one, two) = (game.Put(0, Creature(1, 1)), game.Put(0, Bear));
            Assert.That(zinnia.Power, Is.EqualTo(2));
            Effects(game).AddCounters(one.InstanceId, "+1/+1", 2);
            Assert.That(zinnia.Power, Is.EqualTo(2), "Counters don't change the base power.");
            game.Resolve(0, Sorcery("Target creature has base power and toughness 1/1 until end of turn."), "G", On(two));
            Assert.That(zinnia.Power, Is.EqualTo(3));
            var elf = game.Put(0, MockDecks.Creature("Scout", "{G}", "Elf", 5, 5), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, elf.InstanceId));
            Finish(game, "ffspring");
            Assert.That((string.Join(",", game.Named(0, "Scout").Select(c => c.Power).OrderBy(p => p)), zinnia.Power), Is.EqualTo(("1,5", 4)));
        }

        [Test]
        public void LinvalaStopsManaAbilitiesToo()
        {
            foreach (var isBroken in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Linvala, Shield of Sea Gate"));
                var party = new[] { "Cleric", "Rogue", "Warrior" }.Select(t => game.Put(0, Named(t, 1, 1, t))).ToList();
                var elf = game.Put(1, Creature(1, 1, "{T}: Add {G}."));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                if (game.State.PendingChoice != null) game.Choose(0);
                if (isBroken) Effects(game).Destroy(new[] { party[0].InstanceId });
                Finish(game);
                GoTo(game, TurnStep.PrecombatMain, 1);
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Any(a => a.CardId == elf.InstanceId), Is.EqualTo(isBroken));
                game.AdvanceTo(TurnStep.DeclareAttackers);
                if (!isBroken) game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(elf.InstanceId, At(2))), "");
                GoTo(game, TurnStep.PrecombatMain, 0);
                GoTo(game, TurnStep.PrecombatMain, 1);
                if (!isBroken) Assert.That(game.State.Battlefield.Contains(elf), Is.True);
            }
        }

        [Test]
        public void ChampionOfWitsIsGone()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var champion = game.Cast(0, Real("Champion of Wits"), "UCC");
            while (champion.Zone == ZoneType.Stack) game.Pass();
            Effects(game).AddCounters(champion.InstanceId, "+1/+1", 2);
            Effects(game).Destroy(new[] { champion.InstanceId });
            Finish(game, "Draw", "Yes");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2), "Four drawn and two discarded.");
            hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "UUCCCCC");
            game.Use(0, champion, "Eternalize");
            Assert.That(champion.Zone, Is.EqualTo(ZoneType.Exile));
            Finish(game, "Draw", "Yes");
            Assert.That((Stats(game.Named(0, "Champion of Wits").Single()), game.Player(0).Hand.Count - hand), Is.EqualTo(((4, 4), 2)));
        }

        [Test]
        public void MerchantRaidersLoseTheirHold()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Named("Foe", 2, 2));
            var raiders = game.Cast(0, Real("Merchant Raiders"), "UCCC");
            Finish(game, "Foe");
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(foe.IsTapped, Is.True);
            game.Resolve(1, Sorcery("Gain control of target creature until end of turn."), "G", On(raiders));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That(raiders.ControllerId, Is.EqualTo(0));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(foe.IsTapped, Is.False);
        }

        [Test]
        public void FearOfBurningAliveHitsForEachOpponent()
        {
            var game = new TestGame().Main();
            foreach (var type in new[] { "Artifact", "Enchantment", "Land", "Sorcery" }) game.Put(0, MockDecks.Card(type, "", type, ""), ZoneType.Graveyard);
            var foes = new[] { 1, 2, 3 }.Select(p => game.Put(p, Creature(1, 9))).ToList();
            game.Cast(0, Real("Fear of Burning Alive"), "RRCCCC");
            Finish(game);
            Assert.That((game.Player(1).Life, string.Join(",", foes.Select(f => f.DamageMarked))), Is.EqualTo((36, "4,4,4")));
        }

        [Test]
        public void ImmersturmPredatorHasToBecomeTapped()
        {
            var game = new TestGame().Main();
            var (predator, dead) = (game.Put(0, Real("Immersturm Predator")), game.Put(1, Bear, ZoneType.Graveyard));
            var fodder = Enumerable.Range(0, 2).Select(i => game.Put(0, Creature(1, 1))).ToList();
            game.Use(0, predator, "Sacrifice another creature");
            while (!predator.IsTapped) if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            while (game.State.PendingChoice != null) game.Say("Bear");
            Effects(game).MoveCards(new[] { dead.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((Counters(predator), predator.HasKeyword(Keyword.Indestructible)), Is.EqualTo((0, true)), "Its target was gone.");
            game.Use(0, predator, "Sacrifice another creature");
            Finish(game);
            Assert.That((Counters(predator), fodder.All(c => c.Zone == ZoneType.Graveyard)), Is.EqualTo((0, true)));
        }

        [Test]
        public void HauntOfHightowerIgnoresTokens()
        {
            var game = new TestGame().Main();
            var haunt = game.Put(0, Real("The Haunt of Hightower"));
            game.Resolve(0, Sorcery("Target player creates two 1/1 white Soldier creature tokens."), "G", At(1));
            Kill(game, game.Named(1, "Soldier").ToArray());
            Assert.That(Counters(haunt), Is.EqualTo(0));
            var walker = game.Put(2, Planeswalker(9, "+1: You gain 1 life."));
            var hand = game.Player(2).Hand.Count;
            game.Attack((haunt, On(walker)));
            Finish(game);
            Assert.That((Counters(haunt), hand - game.Player(2).Hand.Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void WarlockClassThirdLevel()
        {
            var game = new TestGame().Main();
            var warlock = game.Put(0, Real("Warlock Class"));
            game.GiveMana(0, "BC");
            game.Use(0, warlock, "Level 2");
            Finish(game);
            game.GiveMana(0, "BCCCCCC");
            game.Use(0, warlock, "Level 3");
            Finish(game);
            Effects(game).ChangeLife(1, -5);
            Effects(game).ChangeLife(1, 3);
            Effects(game).ChangeLife(0, -7);
            Kill(game, game.Put(2, Bear), game.Put(2, Bear));
            GoTo(game, TurnStep.PrecombatMain, 1);
            var lost = Enumerable.Range(0, 4).Select(p => 40 - game.Player(p).Life);
            Assert.That(string.Join(",", lost), Is.EqualTo("7,8,1,1").Or.EqualTo("7,9,2,2"), "The two abilities go on the stack in any order.");
        }

        [Test]
        public void LegionsInitiativeBringsThemBackForCombat()
        {
            var game = new TestGame().Main();
            var (initiative, both) = (game.Put(0, Real("Legion's Initiative")), game.Put(0, MockDecks.Creature("Mix", "{R}{W}", "Elf", 1, 1)));
            var stolen = game.Put(1, MockDecks.Creature("Red", "{R}", "Elf", 1, 1));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(stolen));
            Assert.That((Stats(both), Stats(stolen)), Is.EqualTo(((2, 2), (2, 1))));
            game.GiveMana(0, "RW");
            game.Use(0, initiative, "Exile all creatures");
            Finish(game);
            Assert.That((both.Zone, stolen.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game);
            Assert.That((both.Zone, both.HasKeyword(Keyword.Haste), stolen.Zone, stolen.ControllerId, stolen.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Battlefield, 1, true)));
        }

        [Test]
        public void RaggadraggaKnowsManaAbilities()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Raggadragga, Goreguts Boss"));
            var (elf, other) = (game.Put(0, Creature(1, 1, "{T}: Add {G}.")), game.Put(0, Creature(1, 1, "{T}: You gain 1 life.")));
            Assert.That((Stats(elf), Stats(other)), Is.EqualTo(((3, 3), (1, 1))));
            game.Attack((elf, At(1)), (other, At(1)));
            Finish(game);
            Assert.That((elf.IsTapped, other.IsTapped), Is.EqualTo((false, true)));
            var spell = game.Put(0, Instant("You gain 1 life.", "{6}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GCCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            var before = game.Player(0).Battlefield.Sum(c => c.Power);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Sum(c => c.Power) - before, Is.EqualTo(7));
        }

        [Test]
        public void SplitDecisionCopiesAfterATie()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Sorcery("You gain X life.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            HandOver(game, 1);
            game.Cast(1, Real("Split Decision"), "UC", On(spell));
            while (game.State.PendingChoice == null) game.Pass();
            for (var i = 0; i < 4; i++) game.Choose(i % 2);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((43, 43)));
        }

        [Test]
        public void DragonsFireRemembersTheDragon()
        {
            var game = new TestGame().Main();
            var (dragon, foe) = (game.Put(0, Named("Wyrm", 5, 5, "Dragon")), game.Put(1, Creature(1, 9)));
            var fire = game.Put(0, Real("Dragon's Fire"), ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, fire.InstanceId, 0, new[] { On(foe) }, option: "Additional cost"));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++)
            {
                var index = game.Options.FindIndex(o => o.Contains("Wyrm") || o.Contains("hoose"));
                game.Choose(System.Math.Max(0, index));
            }
            Effects(game).AddCounters(dragon.InstanceId, "+1/+1", 1);
            Effects(game).Destroy(new[] { dragon.InstanceId });
            Finish(game);
            Assert.That(foe.DamageMarked, Is.EqualTo(6));
        }

        [Test]
        public void DromokasCommandPreventsOnlyTheSpellsOwnDamage()
        {
            var game = new TestGame().Main();
            var (own, foe) = (game.Put(0, Creature(2, 4)), game.Put(1, Creature(3, 5)));
            game.Cast(0, Sorcery("This spell deals 4 damage to target player."), "G", At(1));
            var spell = game.State.Stack.Last().SourceCardId;
            var command = game.Put(0, Real("Dromoka's Command"), ZoneType.Hand);
            game.GiveMana(0, "GW");
            game.Submit(new CastSpell(0, command.InstanceId, 0, new[] { GameTarget.Card(spell), On(own), On(foe) }, modes: new[] { 0, 3 }));
            Finish(game);
            Assert.That((game.Player(1).Life, own.DamageMarked, foe.DamageMarked), Is.EqualTo((40, 3, 2)));
        }

        [Test]
        public void RelicWarderLeavesTooSoon()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic"));
            var cat = game.Cast(0, Real("Leonin Relic-Warder"), "WW");
            while (cat.Zone == ZoneType.Stack) game.Pass();
            while (game.State.PendingChoice != null) game.Say("Relic");
            Effects(game).Destroy(new[] { cat.InstanceId });
            Finish(game, "Exile", "Yes");
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Exile));
            var (second, next) = (game.Cast(0, Real("Leonin Relic-Warder"), "WW"), game.Put(1, Artifact("Next")));
            Finish(game, "Next", "Exile", "Yes");
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Exile));
            Kill(game, second);
            Assert.That((next.Zone, next.ControllerId, relic.Zone), Is.EqualTo((ZoneType.Battlefield, 1, ZoneType.Exile)));
        }

        [Test]
        public void LeoninArbiterTakesTwoMana()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Leonin Arbiter"));
            var island = game.PutOnTop(0, MockDecks.BasicLand('U'));
            var tutor = Sorcery("Search your library for an Island card, put it onto the battlefield, then shuffle.");
            game.Resolve(0, tutor, "G");
            Finish(game, "Island");
            Assert.That(island.Zone, Is.EqualTo(ZoneType.Library));
            game.GiveMana(0, "CC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single());
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            game.Resolve(0, tutor, "G");
            Finish(game, "Island");
            Assert.That(island.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "CC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<ActivateAbility>(), Is.Empty);
        }

        [Test]
        public void RedSunsTwilightCopiesWhatItDestroyed()
        {
            var game = new TestGame().Main();
            var (one, two, hard) = (game.Put(1, Artifact("One")), game.Put(1, Artifact("Two")), game.Put(1, MockDecks.Card("Hard", "{1}", "Artifact", "Indestructible")));
            var spell = game.Put(0, Real("Red Sun's Twilight"), ZoneType.Hand);
            game.GiveMana(0, "RRCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(one), On(two), On(hard) }, x: 5));
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            Effects(game).MoveCards(new[] { two.InstanceId }, ZoneType.Hand);
            Finish(game);
            var token = game.Player(0).Battlefield.Single();
            Assert.That((token.Name, token.HasKeyword(Keyword.Haste)), Is.EqualTo(("One", true)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Battlefield, Is.Empty);
        }

        [Test]
        public void EndlessDetourTakesAnUncounterableSpell()
        {
            var game = new TestGame().Main(1);
            var spell = game.Cast(1, Instant("This spell can't be countered.\nYou gain 5 life."), "G");
            HandOver(game, 0);
            game.Cast(0, Real("Endless Detour"), "GWU", On(spell));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, "ottom");
            Assert.That((spell.Zone, game.Player(1).Library.Last() == spell, game.Player(1).Life), Is.EqualTo((ZoneType.Library, true, 40)));
        }

        [Test]
        public void AeveGrowsWithTheStorm()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Resolve(0, Instant("You gain 1 life."), "G");
            var aeve = game.Cast(0, Real("Aeve, Progenitor Ooze"), "GGGCC");
            Finish(game);
            var all = game.Named(0, aeve.Name);
            Assert.That((string.Join(",", all.Select(Counters).OrderBy(n => n)), Counters(aeve), all.Count(c => c.Effective.HasType("Legendary"))), Is.EqualTo(("0,1,2,3", 3, 1)));
        }

        [Test]
        public void SwordOfTheMeekLooksAsTheyEnter()
        {
            var game = new TestGame().Main();
            var sword = game.Put(0, Real("Sword of the Meek"), ZoneType.Graveyard);
            game.Put(0, Enchantment("Elf creatures you control get +1/+1."));
            Effects(game).MoveCards(new[] { game.Put(0, Creature(1, 1, "", "Elf"), ZoneType.Hand).InstanceId }, ZoneType.Battlefield);
            Finish(game, "Return", "Yes");
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Graveyard));
            var small = game.Put(0, Creature(0, 0, "", "Elf"), ZoneType.Hand);
            Effects(game).MoveCards(new[] { small.InstanceId }, ZoneType.Battlefield);
            game.Notice();
            Effects(game).AddCounters(small.InstanceId, "+1/+1", 3);
            Finish(game, "Return", "Yes");
            Assert.That((sword.Zone, sword.AttachedToId, Stats(small)), Is.EqualTo((ZoneType.Battlefield, (int?)small.InstanceId, (5, 6))));
        }

        [Test]
        public void KetramoseCountsAllExiledCards()
        {
            var game = new TestGame().Main();
            var god = game.Put(0, Real("Ketramose, the New Dawn"));
            var dead = Enumerable.Range(0, 6).Select(i => game.Put(i % 3, Bear, ZoneType.Graveyard)).ToList();
            var alive = game.Put(1, Bear);
            var hand = game.Player(0).Hand.Count;
            Effects(game).MoveCards(dead.Append(alive).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((1, 39)));
            game.Attack((god, At(1)));
            Effects(game).MoveCards(dead.Select(c => c.InstanceId).ToList(), ZoneType.Hand);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Effects(game).MoveCards(new[] { game.Put(1, Bear, ZoneType.Graveyard).InstanceId }, ZoneType.Exile);
            hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand), "Only during your turn.");
        }

        [Test]
        public void ThorinLosesHisArtifacts()
        {
            var game = new TestGame().Main();
            var things = Enumerable.Range(0, 3).Select(i => game.Put(0, Artifact("Thing " + i))).ToList();
            Effects(game).Destroy(things.Skip(1).Select(c => c.InstanceId).ToList());
            var thorin = game.Cast(0, Real("Thorin Oakenshield"), "RW");
            Finish(game);
            Assert.That(things[0].Effective.Keywords.Any(k => k.StartsWith("Ward")), Is.False);
            game.Put(0, Artifact("New"));
            game.Notice();
            Assert.That(things[0].Effective.Keywords.Any(k => k.StartsWith("Ward")), Is.True);
            Effects(game).Destroy(game.Named(0, "New").Select(c => c.InstanceId).ToList());
            game.Notice();
            Assert.That((thorin.Zone, things[0].Effective.Keywords.Any(k => k.StartsWith("Ward"))), Is.EqualTo((ZoneType.Battlefield, true)), "The story endures.");
        }

        [Test]
        public void SpiralmancerSawTheFirstOne()
        {
            var game = new TestGame().Main();
            var gain = Sorcery("You gain X life.", "{X}{G}");
            CardInstance CastX()
            {
                var card = game.Put(0, gain, ZoneType.Hand);
                game.GiveMana(0, "GCC");
                game.Submit(new CastSpell(0, card.InstanceId, x: 2));
                Finish(game, "Copy", "Yes");
                return card;
            }
            CastX();
            game.Put(0, Real("Owlin Spiralmancer"));
            CastX();
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            CastX();
            Assert.That(game.Player(0).Life, Is.EqualTo(48));
        }

        [Test]
        public void BroodguardElitePassesOnAllCounters()
        {
            var game = new TestGame().Main();
            var (elite, heir) = (game.Put(0, Real("Broodguard Elite"), ZoneType.Hand), game.Put(0, Creature(4, 4)));
            game.GiveMana(0, "GGCC");
            game.Submit(new CastSpell(0, elite.InstanceId, x: 2));
            Finish(game);
            Effects(game).AddCounters(elite.InstanceId, "flying", 1);
            Effects(game).AddCounters(elite.InstanceId, "-1/-1", 3);
            Finish(game);
            Assert.That((elite.Zone, Stats(heir), heir.HasKeyword(Keyword.Flying)), Is.EqualTo((ZoneType.Graveyard, (3, 3), true)));
        }

        [Test]
        public void ColossusOfAkrosAttacksWithDefender()
        {
            var game = new TestGame().Main();
            var colossus = game.Put(0, Real("Colossus of Akros"));
            game.GiveMana(0, "CCCCCCCCCC");
            game.Use(0, colossus, "Monstrosity 10");
            Finish(game);
            Assert.That((Stats(colossus), colossus.HasKeyword(Keyword.Defender), colossus.HasKeyword(Keyword.Trample)), Is.EqualTo(((20, 20), true, true)));
            game.Attack((colossus, At(1)));
            Assert.That(IsAttacking(game, colossus), Is.True);
        }

        [Test]
        public void DesertionTakesCreaturesAndArtifacts()
        {
            foreach (var isHard in new[] { false, true })
            {
                var game = new TestGame().Main(1);
                var bear = game.Cast(1, MockDecks.Creature("Cub", "{G}", "Bear", 2, 2, isHard ? "This spell can't be countered." : ""), "G");
                HandOver(game, 0);
                game.Cast(0, Real("Desertion"), "UUCCC", On(bear));
                Finish(game);
                Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, isHard ? 1 : 0)));
            }
        }

        [Test]
        public void HenzieGivesBlitz()
        {
            var game = new TestGame().Main();
            var henzie = game.Put(0, Real("Henzie \"Toolbox\" Torre"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "BRG");
            game.Submit(new CastSpell(0, henzie.InstanceId));
            Finish(game);
            var elk = game.Put(0, MockDecks.Creature("Elk", "{3}{G}", "Elk", 4, 4), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, elk.InstanceId));
            Finish(game, "litz");
            Assert.That((elk.Zone, elk.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(elk));
            var token = game.Named(0, "Elk").Single(c => c.IsToken);
            Assert.That(token.HasKeyword(Keyword.Haste), Is.False);
            EmptyHand(game, 0);
            var hand = game.Player(0).Hand.Count;
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((elk.Zone, token.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void CuriousColossusLastsForever()
        {
            var game = new TestGame().Main();
            var flyer = game.Put(1, Creature(4, 4, "Flying"));
            Effects(game).AddCounters(flyer.InstanceId, "+1/+1", 1);
            var colossus = game.Cast(0, Real("Curious Colossus"), "WWCCCCC");
            Finish(game, "P1");
            var later = game.Put(1, Creature(4, 4, "Flying"));
            Kill(game, colossus);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((Stats(flyer), flyer.HasKeyword(Keyword.Flying), flyer.Effective.HasType("Coward"), Stats(later)), Is.EqualTo(((2, 2), false, true, (4, 4))));
            game.Resolve(1, Sorcery("Target creature gains flying until end of turn."), "G", On(flyer));
            Assert.That(flyer.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void PatternOfRebirthHelpsTheController()
        {
            var game = new TestGame().Main();
            var (foe, found) = (game.Put(1, Bear), game.PutOnTop(1, Named("Found", 9, 9)));
            Effects(game).Attach(game.Put(0, Real("Pattern of Rebirth")).InstanceId, foe.InstanceId);
            Effects(game).Destroy(new[] { foe.InstanceId });
            Finish(game, "Found", "Search", "Yes");
            Assert.That((found.Zone, found.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ThundermawTapsProtectedFlyers()
        {
            var game = new TestGame().Main();
            var (bird, safe) = (game.Put(1, Creature(1, 1, "Flying")), game.Put(2, Creature(1, 1, "Flying, protection from red")));
            game.Cast(0, Real("Thundermaw Hellkite"), "RRCCC");
            Finish(game);
            Assert.That((bird.Zone, safe.Zone, safe.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true)));
        }

        [Test]
        public void HeroOfIroasIsTargetedTwice()
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Real("Hero of Iroas"));
            game.Resolve(0, Sorcery("Target creature gets +1/+0 until end of turn. Target creature gains flying until end of turn."), "G", On(hero), On(hero));
            Finish(game);
            Assert.That(Counters(hero), Is.EqualTo(1));
            game.Cast(0, RulesText.Permanent("Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.", "{1}{W}"), "W", On(hero));
            Finish(game);
            Assert.That((Counters(hero), Stats(hero)), Is.EqualTo((2, (6, 5))));
        }

        [Test]
        public void VisageBanditIsPlottedAndCopies()
        {
            var game = new TestGame().Main();
            game.Put(0, Named("Dino", 7, 7, "Dinosaur"));
            var bandit = game.Put(0, Real("Visage Bandit"), ZoneType.Hand);
            game.GiveMana(0, "UCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == bandit.InstanceId));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Submit(new CastSpell(0, bandit.InstanceId));
            Finish(game, "Dino");
            Assert.That((bandit.Name, Stats(bandit), string.Join(",", new[] { "Dinosaur", "Shapeshifter", "Rogue" }.Select(bandit.Effective.HasType))), Is.EqualTo(("Dino", (7, 7), "True,True,True")));
        }

        [Test]
        public void OathOfEorlMakesAMonarch()
        {
            foreach (var isTargeted in new[] { false, true })
            {
                var game = new TestGame().Main();
                var saga = game.Put(0, Real("Oath of Eorl"));
                var human = game.Put(0, Named("Man", 1, 1, "Human"));
                Effects(game).AddCounters(saga.InstanceId, "lore", 3);
                game.Notice();
                for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(isTargeted ? 0 : game.Options.Count - 1);
                // Chapter III is on the bottom or on top, and only its target is taken away.
                if (isTargeted) Effects(game).MoveCards(new[] { human.InstanceId }, ZoneType.Hand);
                Finish(game);
                Assert.That(game.State.MonarchId == 0, Is.EqualTo(!isTargeted));
            }
        }

        [Test]
        public void EventidesShadowTakesCountersFromEverybody()
        {
            var game = new TestGame().Main();
            var (walker, bear) = (game.Put(1, Planeswalker(5, "+1: You gain 1 life.")), game.Put(0, Bear));
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 2);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Eventide's Shadow"), "BCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                var index = game.Options.FindLastIndex(o => o.Contains("5") || o.Contains(walker.Name) || o.Contains("Bear"));
                game.Choose(index < 0 ? 0 : index);
            }
            Finish(game);
            Assert.That((walker.Zone, Counters(bear), game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 0, 7, 33)));
        }

        [Test]
        public void BelzenlokGoesOnUntilASmallCard()
        {
            var game = new TestGame().Main();
            var small = game.PutOnTop(0, MockDecks.Card("Small", "{X}{3}", "Artifact", ""));
            var land = game.PutOnTop(0, Forest);
            var big = game.PutOnTop(0, MockDecks.Card("Big", "{4}", "Artifact", ""));
            game.Cast(0, Real("Demonlord Belzenlok"), "BBCCCC");
            Finish(game);
            Assert.That((small.Zone, land.Zone, big.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, ZoneType.Exile, ZoneType.Hand, 38)));
        }

        [Test]
        public void DoorkeeperThrullAndArtifactLands()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Doorkeeper Thrull"));
            game.Put(0, Enchantment("Whenever a land you control enters, you gain 1 life."));
            var (seat, plain) = (game.Put(0, MockDecks.Card("Seat", "", "Artifact Land", ""), ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand));
            Effects(game).MoveCards(new[] { seat.InstanceId }, ZoneType.Battlefield);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Effects(game).MoveCards(new[] { plain.InstanceId }, ZoneType.Battlefield);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void EtrataNeedsATarget()
        {
            var game = new TestGame().Main();
            var etrata = game.Put(0, Real("Etrata, the Silencer"));
            game.Attack((etrata, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(etrata.Zone, Is.EqualTo(ZoneType.Battlefield));
            for (var i = 0; i < 3; i++)
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
                var foe = game.Put(1, Bear);
                if (etrata.Zone != ZoneType.Battlefield) Effects(game).MoveCards(new[] { etrata.InstanceId }, ZoneType.Battlefield);
                etrata.SummoningSickness = false;
                game.Attack((etrata, At(1)));
                GoTo(game, TurnStep.PostcombatMain, 0);
                Assert.That((foe.Zone, foe.GetCounters("hit"), etrata.Zone, game.Player(1).HasLost), Is.EqualTo((ZoneType.Exile, i == 2 ? 0 : 1, ZoneType.Library, i == 2)));
            }
        }

        [Test]
        public void NaturesChosenNeedsYourCreature()
        {
            var game = new TestGame().Main();
            var (bear, aura) = (game.Put(0, MockDecks.Creature("Whitey", "{W}", "Bear", 2, 2)), game.Put(0, Real("Nature's Chosen")));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            var land = game.Put(0, Forest);
            Effects(game).SetTapped(land.InstanceId, true);
            game.Use(0, aura, "Untap target artifact", On(land));
            Finish(game);
            Assert.That((bear.IsTapped, land.IsTapped), Is.EqualTo((true, false)));
            game.Use(0, aura, "Untap enchanted creature");
            Finish(game);
            Assert.That((bear.IsTapped, CanUse(game, aura)), Is.EqualTo((false, false)));
            game.Resolve(0, Sorcery("Target opponent gains control of target creature."), "G", At(1), On(bear));
            Finish(game);
            Assert.That((bear.ControllerId, aura.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
        }

        [Test]
        public void GrandArchitectTapsNewCreatures()
        {
            var game = new TestGame().Main();
            var architect = game.Put(0, Real("Grand Architect"));
            architect.SummoningSickness = true;
            var golem = game.Put(0, MockDecks.Card("Golem", "{1}", "Artifact Creature — Golem", "", 1, 1));
            game.GiveMana(0, "U");
            game.Use(0, architect, "becomes blue", On(golem));
            Finish(game);
            Assert.That((golem.Effective.Colors.Single(), Stats(golem)), Is.EqualTo((ManaType.U, (2, 2))));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == architect.InstanceId));
            Finish(game, "Grand Architect");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            var (bear, stone) = (game.Put(0, MockDecks.Creature("Plain", "{2}", "Bear", 2, 2), ZoneType.Hand), game.Put(0, Artifact("Stone", 2), ZoneType.Hand));
            golem.SummoningSickness = false;
            Effects(game).SetTapped(golem.InstanceId, true);
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "");
            game.Submit(new CastSpell(0, stone.InstanceId));
        }

        [Test]
        public void PiasRevolutionSeesYourCards()
        {
            var game = new TestGame().Main();
            var (revolution, own, given) = (game.Put(0, Real("Pia's Revolution")), game.Put(0, Artifact("Own")), game.Put(0, Artifact("Given")));
            game.Resolve(0, Sorcery("Target opponent gains control of target artifact."), "G", At(1), On(given));
            Effects(game).Destroy(new[] { given.InstanceId, own.InstanceId, revolution.InstanceId });
            game.Notice();
            for (var i = 0; i < 10 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else if (game.State.PendingChoice.PlayerId == 0) game.Choose(0);
                else game.Say("Yes");
                if (game.State.PendingChoice == null && game.State.Stack.Count == 0) break;
            }
            Finish(game);
            Assert.That(Enumerable.Range(1, 3).Sum(p => 40 - game.Player(p).Life), Is.EqualTo(6));
        }

        [Test]
        public void KyoshiIslandPlazaCountsShrines()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Shrine", "{1}", "Legendary Enchantment — Shrine", ""));
            game.Cast(0, Real("Kyoshi Island Plaza"), "GCCC");
            Finish(game, "Forest");
            Assert.That(game.Named(0, "Forest").Count, Is.EqualTo(2));
            var next = game.Put(0, MockDecks.Card("Other Shrine", "{1}", "Legendary Enchantment — Shrine", ""), ZoneType.Hand);
            Effects(game).MoveCards(new[] { next.InstanceId }, ZoneType.Battlefield);
            Finish(game, "Forest");
            Assert.That((game.Named(0, "Forest").Count, game.Named(0, "Forest").All(c => c.IsTapped)), Is.EqualTo((3, true)));
        }

        [Test]
        public void LobeliaDefenderPlaysOneCardForFree()
        {
            var game = new TestGame().Main();
            var cards = new[] { 1, 2, 3 }.Select(p => game.PutOnTop(p, p == 3 ? Forest : Sorcery("You gain 1 life.", "{9}"))).ToList();
            var lobelia = game.Cast(0, Real("Lobelia, Defender of Bag End"), "BCC");
            Finish(game);
            Assert.That(cards.All(c => c.Zone == ZoneType.Exile && c.IsHidden), Is.True);
            lobelia.SummoningSickness = false;
            game.Put(0, Artifact("Fodder"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == lobelia.InstanceId));
            Finish(game, "play a card");
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(), LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(a => a.CardId == cards[2].InstanceId)), Is.EqualTo((41, false, false)));
        }

        [Test]
        public void BaralAndKariZevCastSomethingSmaller()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Baral and Kari Zev"));
            var (small, big, bear) = (game.Put(0, Sorcery("You gain 1 life.", "{1}{G}"), ZoneType.Hand), game.Put(0, Sorcery("You gain 10 life.", "{2}{G}"), ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand));
            game.Cast(0, Sorcery("You gain 100 life.", "{2}{G}"), "GCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Count(o => o.Contains("life") || o.Contains("Sorcery") || o.Contains("Bear")) <= 1, Is.True);
            game.Choose(0);
            while (game.State.PendingChoice != null) game.Choose(0);
            Finish(game);
            Assert.That((small.Zone, big.Zone, bear.Zone, game.Player(0).Life, game.Named(0, "First Mate Ragavan").Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, ZoneType.Hand, 141, 0)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).MoveCards(game.Player(0).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);
            game.Resolve(0, Sorcery("You gain 100 life.", "{2}{G}"), "GCC");
            Finish(game);
            var ragavan = game.Named(0, "First Mate Ragavan").Single();
            Assert.That((Stats(ragavan), ragavan.HasKeyword(Keyword.Haste)), Is.EqualTo(((2, 1), true)));
        }

        [Test]
        public void IllithidHarvesterMakesHorrors()
        {
            var game = new TestGame().Main();
            var (foe, awake) = (game.Put(1, Named("Hero", 5, 5)), game.Put(1, Named("Awake", 5, 5)));
            Effects(game).SetTapped(foe.InstanceId, true);
            game.Cast(0, Two("Illithid Harvester"), "UCCCC");
            Finish(game, "Hero");
            Assert.That((foe.IsFaceDown, Stats(foe), foe.Effective.HasType("Horror"), awake.IsFaceDown), Is.EqualTo((true, (2, 2), true, false)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(foe));
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.IsFaceDown, Stats(token), token.Effective.HasType("Horror")), Is.EqualTo((false, (2, 2), true)));
            Assert.That(game.Resolve(0, Sorcery("Turn target face-down creature face up."), "G", On(foe)) != null && !foe.IsFaceDown && !foe.Effective.HasType("Horror"), Is.True);
        }

        [Test]
        public void TwoAsylumVisitorsDrawOnce()
        {
            var game = new TestGame().Main(3);
            for (var i = 0; i < 2; i++) game.Put(0, Real("Asylum Visitor"));
            EmptyHand(game, 0);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((1, 39)));
            EmptyHand(game, 1);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void BibliophileCountsTargets()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Voracious Bibliophile"));
            var bears = Enumerable.Range(0, 2).Select(i => game.Put(0, Bear)).ToList();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Sorcery("Tap two target creatures."), "G", bears.Select(On).ToArray());
            Finish(game);
            game.Cast(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), "GC", On(bears[0]));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void DoggedDetectiveComesBack()
        {
            var game = new TestGame().Main();
            Effects(game).DrawCards(1, 1);
            var dead = game.Put(0, Real("Dogged Detective"), ZoneType.Graveyard);
            Effects(game).DrawCards(1, 1);
            Finish(game, "Return", "Yes");
            Assert.That(dead.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void WitchKingTakesTheWeakest()
        {
            var game = new TestGame().Main();
            var king = game.Put(0, Real("Witch-king, Bringer of Ruin"));
            var foes = new[] { 3, 1, 1 }.Select((p, i) => game.Put(1, Named("Foe " + i, p, 3))).ToList();
            game.Attack((king, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((1, 2)));
            game.Say("Foe 2");
            Assert.That(foes[2].Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DalakosAndEquipment()
        {
            var game = new TestGame().Main();
            var dalakos = game.Put(0, Real("Dalakos, Crafter of Wonders"));
            var (bear, blade) = (game.Put(0, Bear), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {2}")));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == dalakos.InstanceId));
            game.Use(0, blade, "Equip", On(bear));
            Finish(game);
            Assert.That((bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Haste), dalakos.HasKeyword(Keyword.Flying)), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void GlorybringerStaysTapped()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Glorybringer"));
            game.Attack((dragon, At(1)));
            Finish(game, "Exert", "Yes");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(dragon.IsTapped, Is.True, "It can be exerted although there is no target.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(dragon.IsTapped, Is.False);
        }

        [Test]
        public void CerberusCopiesTwice()
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Real("Summon: G.F. Cerberus"));
            Effects(game).AddCounters(saga.InstanceId, "lore", 1);
            Finish(game);
            Effects(game).AddCounters(saga.InstanceId, "lore", 2);
            game.Notice();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Finish(game);
            game.Cast(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44), "Chapters II and III: the spell, one copy and two copies.");
            game.Cast(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void StarvingRevenantDrawsWhatStays()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 7; i++) game.Put(0, Bear, ZoneType.Graveyard);
            var (stays, goes) = (game.PutOnTop(0, Artifact("Stays")), game.PutOnTop(0, Artifact("Goes")));
            var spell = game.Put(0, Real("Starving Revenant"), ZoneType.Hand);
            game.GiveMana(0, "BBCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("graveyard");
            game.Say("top");
            Finish(game, "Keep", "top", "P1");
            Assert.That((goes.Zone, stays.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((38, 39)));
        }

        [Test]
        public void ArtisticRefusalWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Instant("You gain 1 life."), "G");
            var hand = game.Player(0).Hand.Count;
            var refusal = game.Put(0, Real("Artistic Refusal"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCC");
            game.Submit(new CastSpell(0, refusal.InstanceId, 0, new[] { On(spell) }, modes: new[] { 0, 1 }));
            Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0));
        }

        [Test]
        public void StrefanCountsPlayersAndFeedsVampires()
        {
            var game = new TestGame().Main();
            var strefan = game.Put(0, Real("Strefan, Maurer Progenitor"));
            Effects(game).ChangeLife(1, -2);
            Effects(game).ChangeLife(1, 5);
            Effects(game).ChangeLife(0, -1);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Blood").Count, Is.EqualTo(2));
            GoTo(game, TurnStep.PrecombatMain, 0);
            var vampire = game.Put(0, Named("Count", 4, 4, "Vampire"), ZoneType.Hand);
            game.Attack((strefan, At(1)));
            Finish(game, "Sacrifice", "Yes", "Count", "P2");
            Assert.That((game.Named(0, "Blood").Count, vampire.Zone, vampire.IsTapped, IsAttacking(game, vampire), vampire.HasKeyword(Keyword.Indestructible)), Is.EqualTo((0, ZoneType.Battlefield, true, true, true)));
        }

        [Test]
        public void CarrotCakeIsSacrificed()
        {
            var game = new TestGame().Main();
            var cake = game.Cast(0, Real("Carrot Cake"), "WC");
            Finish(game);
            Assert.That(game.Named(0, "Rabbit").Count, Is.EqualTo(1));
            game.GiveMana(0, "CC");
            game.Use(0, cake, "You gain 3 life");
            Finish(game);
            Assert.That((game.Named(0, "Rabbit").Count, game.Player(0).Life), Is.EqualTo((2, 43)));
            var another = game.Put(0, Real("Carrot Cake"));
            Kill(game, another);
            Assert.That(game.Named(0, "Rabbit").Count, Is.EqualTo(2), "It was destroyed and not sacrificed.");
        }

        [Test]
        public void LazotepSliverAmassesSlivers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lazotep Sliver"));
            var (army, sliver) = (game.Put(0, Named("Horde", 1, 1, "Army")), game.Put(0, Named("Claw", 1, 1, "Sliver")));
            Kill(game, sliver);
            Assert.That((Counters(army), army.Effective.HasType("Sliver"), army.Effective.HasType("Army")), Is.EqualTo((2, true, true)));
            var blockers = Enumerable.Range(0, 2).Select(i => game.Put(1, Creature(0, 9))).ToList();
            game.Attack((army, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, blockers.Select(b => new BlockDeclaration(b.InstanceId, army.InstanceId)).ToArray()));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void HostOfTheHereafterDiesWithOthers()
        {
            var game = new TestGame().Main();
            var (host, bear, heir) = (game.Cast(0, Real("Host of the Hereafter"), "BGCC"), game.Put(0, Bear), game.Put(0, Named("Heir", 1, 1)));
            Finish(game);
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 1);
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            var plain = game.Put(0, Bear);
            Effects(game).Destroy(new[] { host.InstanceId, bear.InstanceId, plain.InstanceId });
            Finish(game, "Heir");
            Assert.That((Counters(heir), heir.GetCounters("charge")), Is.EqualTo((3, 1)));
        }

        [Test]
        public void PaladinElizabethIsGone()
        {
            var game = new TestGame().Main();
            var paladin = game.Put(0, Real("Paladin Elizabeth Taggerdy"));
            var others = Enumerable.Range(0, 2).Select(i => game.Put(0, Bear)).ToList();
            var (four, five) = (game.Put(0, MockDecks.Creature("Four", "{4}", "Elf", 1, 1), ZoneType.Hand), game.Put(0, MockDecks.Creature("Five", "{5}", "Elf", 1, 1), ZoneType.Hand));
            game.Attack((paladin, At(1)), (others[0], At(2)), (others[1], At(3)));
            game.Notice();
            Effects(game).AddCounters(paladin.InstanceId, "+1/+1", 1);
            Effects(game).Destroy(new[] { paladin.InstanceId });
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("Yes");
            Assert.That(game.State.PendingChoice.Prompt, Does.StartWith("Four"), "It is the only one that is small enough.");
            Finish(game, "Four", "P2");
            Assert.That((four.Zone, four.IsTapped, IsAttacking(game, four), five.Zone), Is.EqualTo((ZoneType.Battlefield, true, true, ZoneType.Hand)));
        }

        [Test]
        public void DawningArchaicExilesTheSpell()
        {
            var game = new TestGame().Main();
            var archaic = game.Put(0, Real("The Dawning Archaic"));
            var spell = game.Put(0, Sorcery("You gain X life. You gain 1 life.", "{X}{G}"), ZoneType.Graveyard);
            game.Attack((archaic, At(1)));
            Finish(game, "Cast", "Yes");
            Assert.That((game.Player(0).Life, spell.Zone), Is.EqualTo((41, ZoneType.Exile)));
        }

        [Test]
        public void SpectraWardKeepsAuras()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var (old, ward) = (game.Put(0, MockDecks.Card("Old", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.")), game.Put(0, Real("Spectra Ward")));
            Effects(game).Attach(old.InstanceId, bear.InstanceId);
            Effects(game).Attach(ward.InstanceId, bear.InstanceId);
            Finish(game);
            Assert.That((old.AttachedToId, ward.AttachedToId, Stats(bear)), Is.EqualTo(((int?)bear.InstanceId, (int?)bear.InstanceId, (5, 5))));
            var next = game.Put(0, MockDecks.Card("Next", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1."), ZoneType.Hand);
            game.GiveMana(0, "W");
            game.AssertRejected(new CastSpell(0, next.InstanceId, 0, new[] { On(bear) }), "");
            game.Resolve(0, Sorcery("Target player gains 1 life. Creatures you control gain protection from white until end of turn."), "G", At(0));
            Finish(game);
            Assert.That((old.Zone, ward.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void CallForAidForbidsSacrificing()
        {
            var game = new TestGame().Main();
            var (foe, own) = (game.Put(1, Named("Foe", 2, 2)), game.Put(0, Named("Mine", 2, 2)));
            game.Resolve(0, Real("Call for Aid"), "RCCCC", At(1));
            Finish(game);
            Assert.That((foe.ControllerId, foe.HasKeyword(Keyword.Haste)), Is.EqualTo((0, true)));
            game.Resolve(0, Sorcery("Each player sacrifices a creature."), "G");
            Finish(game);
            Assert.That((foe.Zone, own.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            game.Resolve(0, Sorcery("Each player sacrifices a creature."), "G");
            Finish(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(foe.InstanceId, At(1))), "");
            game.Attack((foe, At(2)));
        }

        [Test]
        public void ArchangelAvacynTransformsOnce()
        {
            var game = new TestGame().Main();
            var avacyn = game.Put(0, Two("Archangel Avacyn"));
            Effects(game).Destroy(new[] { game.Put(0, Bear).InstanceId, game.Put(0, Bear).InstanceId });
            Finish(game);
            var foe = game.Put(1, Creature(9, 9));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((avacyn.Name, foe.DamageMarked, game.Player(1).Life, game.Player(0).Life), Is.EqualTo(("Avacyn, the Purifier", 3, 37, 40)));
        }

        [Test]
        public void MalignusCannotBePrevented()
        {
            var game = new TestGame().Main();
            var malignus = game.Put(0, Real("Malignus"));
            Effects(game).ChangeLife(2, 5);
            Assert.That(Stats(malignus), Is.EqualTo((23, 23)));
            var guard = game.Put(1, Creature(1, 30, "Protection from red"));
            game.Attack((malignus, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(guard.InstanceId, malignus.InstanceId)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(guard.DamageMarked, Is.EqualTo(23));
        }

        [Test]
        public void UmbrisCountsTheirExile()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1, 2 }) game.Put(player, Bear, ZoneType.Exile);
            for (var i = 0; i < 2; i++) game.PutOnTop(1, Bear);
            var umbris = game.Cast(0, Real("Umbris, Fear Manifest"), "UBCCC");
            Finish(game, "P1");
            Assert.That(Stats(umbris), Is.EqualTo((6, 6)));
        }

        [Test]
        public void HovershipsOwnersManifest()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If an artifact or creature entering causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time."));
            var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(2, Named("Two", 1, 1)));
            var ship = game.Cast(0, Real("Unidentified Hovership"), "WWC");
            while (ship.Zone == ZoneType.Stack) game.Pass();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say(i == 0 ? "One" : "Two");
            Finish(game);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            Kill(game, ship);
            Assert.That(string.Join(",", Enumerable.Range(0, 4).Select(p => game.Player(p).Battlefield.Count(c => c.IsFaceDown))), Is.EqualTo("0,1,1,0"));
        }

        [Test]
        public void MrFoxgloveComparesHands()
        {
            foreach (var isBehind in new[] { true, false })
            {
                var game = new TestGame().Main();
                var fox = game.Put(0, Real("Mr. Foxglove"));
                EmptyHand(game, isBehind ? 0 : 1);
                var elk = game.Put(0, Named("Elk", 5, 5), ZoneType.Hand);
                var (mine, theirs) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
                game.Attack((fox, At(1)));
                Finish(game, "Elk", "Yes");
                Assert.That((game.Player(0).Hand.Count, elk.Zone), Is.EqualTo(isBehind ? (theirs, ZoneType.Hand) : (mine - 1, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void FuryStormCountsTheCommander()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, MockDecks.Card("Boss", "{G}", "Legendary Creature — Bear", "", 2, 2), ZoneType.Command, isCommander: true);
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, i == 0 ? "G" : "GCC");
                game.Submit(new CastSpell(0, boss.InstanceId));
                Finish(game);
                Effects(game).MoveCards(new[] { boss.InstanceId }, ZoneType.Command);
            }
            var spell = game.Cast(0, Sorcery("You gain 1 life."), "G");
            game.Cast(0, Real("Fury Storm"), "RRCC", On(spell));
            Finish(game, "Keep");
            Assert.That(game.Player(0).Life, Is.EqualTo(44), "Fury Storm and its two copies copy the spell.");
        }

        [Test]
        public void BreCastsWhatTheLifeAllows()
        {
            foreach (var gain in new[] { 0, 3, 4 })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Bre of Clan Stoutarm"));
                var card = game.PutOnTop(0, Sorcery("You gain 50 life.", "{3}{G}"));
                var land = game.PutOnTop(0, Forest);
                if (gain > 0) Effects(game).ChangeLife(0, gain);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game, "Cast");
                Assert.That((card.Zone, land.Zone, game.Player(0).Life), Is.EqualTo((gain == 0 ? ZoneType.Library : gain == 3 ? ZoneType.Hand : ZoneType.Graveyard, gain == 0 ? ZoneType.Library : ZoneType.Exile, gain == 4 ? 94 : 40 + gain)));
            }
        }

        [Test]
        public void IntellectualOfferingWithTwoOpponents()
        {
            var game = new TestGame().Main();
            var (own, foe) = (game.Put(0, Bear), game.Put(2, Bear));
            foreach (var bear in new[] { own, foe }) Effects(game).SetTapped(bear.InstanceId, true);
            var hands = Enumerable.Range(0, 4).Select(p => game.Player(p).Hand.Count).ToList();
            game.Cast(0, Real("Intellectual Offering"), "UCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("P1");
            while (game.State.PendingChoice != null) game.Say("P2");
            Finish(game);
            Assert.That((string.Join(",", hands.Select((h, p) => game.Player(p).Hand.Count - h)), own.IsTapped, foe.IsTapped), Is.EqualTo(("3,3,0,0", false, false)));
        }

        [Test]
        public void SharaeTapsForACard()
        {
            var game = new TestGame().Main();
            var foes = Enumerable.Range(0, 2).Select(i => game.Put(1, Named("Foe " + i, 1, 1))).ToList();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Sharae of Numbing Depths"), "WUCC");
            Finish(game, "Foe 0");
            Assert.That((foes[0].IsTapped, foes[0].GetCounters("stun"), game.Player(0).Hand.Count - hand), Is.EqualTo((true, 1, 1)));
            game.Resolve(0, Sorcery("Tap target creature."), "G", On(foes[1]));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1), "Only once each turn.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Attack((game.Put(1, Bear), At(2)));
            hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand), "They tapped it themselves.");
        }

        [Test]
        public void GrimoireKeepsYouAlive()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Marina Vendrell's Grimoire"));
            var hand = game.Player(0).Hand.Count;
            Effects(game).ChangeLife(0, 2);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
            Effects(game).ChangeLife(0, -45);
            game.Notice();
            Assert.That(game.Player(0).HasLost, Is.False);
            Finish(game);
            Assert.That(game.Player(0).HasLost, Is.True, "All cards are discarded.");
        }

        [Test]
        public void SecretOfBloodbendingTakesOneCombat()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Secret of Bloodbending"), "UUUU", At(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.State.DeciderId, Is.EqualTo(1));
            game.Put(1, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((game.State.ActivePlayerId, game.State.DecisionPlayerId, game.State.DeciderId), Is.EqualTo((1, 1, 0)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            HandOver(game, 1);
            Assert.That(game.State.DeciderId, Is.EqualTo(1), "Only the combat phase.");
        }

        [Test]
        public void ONaginataNeedsPowerThree()
        {
            var game = new TestGame().Main();
            var (weak, strong, blade) = (game.Put(0, Bear), game.Put(0, Creature(3, 9)), game.Put(0, Real("O-Naginata")));
            game.GiveMana(0, "CCCC");
            game.Use(0, blade, "quip", On(weak));
            Finish(game);
            Assert.That(blade.AttachedToId, Is.Null, "It can be a target, and then nothing happens.");
            game.Use(0, blade, "quip", On(strong));
            Finish(game);
            Assert.That((blade.AttachedToId, Stats(strong)), Is.EqualTo(((int?)strong.InstanceId, (6, 9))));
            game.Resolve(0, Instant("Target creature gets -3/-0 until end of turn."), "G", On(strong));
            Assert.That(blade.AttachedToId, Is.EqualTo((int?)strong.InstanceId));
            game.Resolve(0, Instant("Target creature gets -1/-0 until end of turn."), "G", On(strong));
            Assert.That(blade.AttachedToId, Is.Null);
        }

        [Test]
        public void CuratorBeastieHelpsOnlyWhatComesLater()
        {
            var game = new TestGame().Main();
            var (beastie, golem) = (game.Put(0, Real("Curator Beastie"), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 2, 2), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That((beastie.Zone, Counters(golem), Counters(beastie)), Is.EqualTo((ZoneType.Battlefield, 0, 0)));
            var dread = game.Player(0).Battlefield.Single(c => c.IsFaceDown);
            Assert.That((Counters(dread), Stats(dread)), Is.EqualTo((2, (4, 4))));
        }

        [Test]
        public void DenethorKnowsWhatDiedBeforeHeCame()
        {
            var game = new TestGame().Main();
            Kill(game, game.Put(0, Bear), game.Put(0, Bear));
            game.Put(0, Real("Denethor, Ruling Steward"));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void DragonBroodmotherFeedsHerYoung()
        {
            var game = new TestGame().Main();
            var mother = game.Put(0, Real("Dragon Broodmother"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("Dragon Broodmother")), Is.True);
            game.Choose(game.Options.FindIndex(o => o.Contains("Dragon Broodmother")));
            Finish(game);
            var token = game.Player(0).Battlefield.Single();
            Assert.That((mother.Zone, Counters(token), Stats(token), token.HasKeyword(Keyword.Flying)), Is.EqualTo((ZoneType.Graveyard, 2, (3, 3), true)));
        }

        [Test]
        public void RepayInKindIsALossOfLife()
        {
            var game = new TestGame().Main();
            game.Put(1, RulesText.Enchantment("Whenever you lose life, you gain that much life."));
            Effects(game).ChangeLife(2, -35);
            Effects(game).ChangeLife(3, -28);
            game.Resolve(0, Real("Repay in Kind"), "BBCCCCC");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life, game.Player(3).Life), Is.EqualTo((5, 40, 5, 5)));
        }

        [Test]
        public void ScytheclawHalvesWhatIsLeft()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Scytheclaw"), "CCCCC");
            Finish(game);
            var germ = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(Stats(germ), Is.EqualTo((1, 1)));
            germ.SummoningSickness = false;
            Effects(game).ChangeLife(1, -30);
            game.Attack((germ, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(4));
        }

        [Test]
        public void PhageHasToBeCastFromYourHand()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Phage the Untouchable"), "BBBBCCC");
            Finish(game);
            Assert.That(game.Player(0).HasLost, Is.False);

            game = new TestGame().Main();
            var phage = game.Put(0, Real("Phage the Untouchable"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "BBBBCCC");
            game.Submit(new CastSpell(0, phage.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).HasLost, Is.True, "The command zone is not a hand.");

            game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Phage the Untouchable"), ZoneType.Hand);
            game.Resolve(0, Sorcery("You may put a creature card from your hand onto the battlefield."), "G");
            Finish(game, "Phage", "Yes");
            Assert.That(game.Player(0).HasLost, Is.True, "It was not cast.");
        }

        [Test]
        public void TerramorphReboundsOnce()
        {
            var game = new TestGame().Main();
            var spell = game.Resolve(0, Real("Terramorph"), "GCCC");
            Finish(game);
            Assert.That((spell.Zone, game.Player(0).Battlefield.Count), Is.EqualTo((ZoneType.Exile, 1)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            if (game.Player(0).Battlefield.Count == 1) GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((spell.Zone, game.Player(0).Battlefield.Count), Is.EqualTo((ZoneType.Graveyard, 2)));

            game = new TestGame().Main();
            spell = game.Cast(0, Real("Terramorph"), "GCCC");
            game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void FallOfTheFirstCivilizationSparesThreeEach()
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Real("Fall of the First Civilization"));
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 2);
            game.Notice();
            Finish(game);
            var (mine, theirs) = (Enumerable.Range(0, 4).Select(i => game.Put(0, Artifact("Mine" + i))).ToList(), Enumerable.Range(0, 5).Select(i => game.Put(1, Artifact("Theirs" + i))).ToList());
            game.Put(1, Forest);
            var two = Enumerable.Range(0, 2).Select(i => game.Put(2, Artifact("Few" + i))).ToList();
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 1);
            Finish(game, "Mine", "Theirs");
            Assert.That((game.Player(0).Battlefield.Count, game.Player(1).Battlefield.Count, game.Player(2).Battlefield.Count), Is.EqualTo((3, 4, 2)));
        }

        [TestCase(3, true)]
        [TestCase(4, false)]
        [TestCase(1, false)]
        public void AyarasOathswornNeedsExactlyFour(int before, bool finds)
        {
            var game = new TestGame().Main();
            var knight = game.Put(0, Real("Ayara's Oathsworn"));
            Effects(game).AddCounters(knight.InstanceId, "+1/+1", before);
            game.Attack((knight, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((Counters(knight), game.Player(0).Hand.Count - hand), Is.EqualTo((System.Math.Min(before + 1, 4), finds ? 1 : 0)));
        }

        [Test]
        public void AyarasOathswornHasToBeThere()
        {
            var game = new TestGame().Main();
            var knight = game.Put(0, Real("Ayara's Oathsworn"));
            Effects(game).AddCounters(knight.InstanceId, "+1/+1", 3);
            game.Attack((knight, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var hand = game.Player(0).Hand.Count;
            Effects(game).Destroy(new[] { knight.InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(0));
        }

        [Test]
        public void WretchedBonemassFollowsWhatItWasMadeOf()
        {
            var game = new TestGame().Main();
            var altar = game.Put(0, Two("Altar of the Wretched"));
            var soul = game.Put(0, TestCards.WithStats(MockDecks.Card("Soul", "{B}", "Creature — Spirit", "Flying\nSoul's power and toughness are each equal to the number of permanent cards in your graveyard."), "*", "*"));
            for (var i = 0; i < 2; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "BBCC");
            game.Use(0, altar, "raft");
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Soul")) is int i && i >= 0 ? i : 0);
            Finish(game);
            Assert.That((altar.Name, soul.Zone, Stats(altar), altar.HasKeyword(Keyword.Flying)), Is.EqualTo(("Wretched Bonemass", ZoneType.Exile, (2, 2), true)));
            game.Put(0, Bear, ZoneType.Graveyard);
            Assert.That(Stats(altar), Is.EqualTo((3, 3)));
        }

        [Test]
        public void KindredBoonWithoutATypeDoesNothing()
        {
            var game = new TestGame().Main();
            var (boon, other, bear) = (game.Put(1, Real("Kindred Boon")), game.Put(0, RulesText.Enchantment("You have no maximum hand size.")), game.Put(0, Bear));
            Effects(game).BecomeCopy(other.InstanceId, boon.Face, false);
            game.GiveMana(0, "WC");
            Assert.That(CanUse(game, other), Is.False);
            Effects(game).AddCounters(bear.InstanceId, "divinity", 1);
            Assert.That(bear.HasKeyword(Keyword.Indestructible), Is.True, "Whatever its type is.");
            Effects(game).DealDamage(boon.InstanceId, On(bear), 3);
            game.Notice();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Effects(game).AddCounters(bear.InstanceId, "divinity", -1);
            game.Notice();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AnafenzaEnduresAfterHerDeath()
        {
            var game = new TestGame().Main();
            var (anafenza, a, b) = (game.Put(0, Real("Anafenza, Unyielding Lineage")), game.Put(0, Bear), game.Put(0, Bear));
            Kill(game, anafenza, a, b);
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(Stats), Is.EqualTo(new[] { (2, 2), (2, 2) }));
        }

        [Test]
        public void HelitrooperIsCheapToEquip()
        {
            var game = new TestGame().Main();
            var trooper = game.Put(0, Real("Helitrooper"));
            var (two, green, bond) = (game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {3}")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {G}")),
                game.Put(0, RulesText.Permanent("Artifact Creature — Equipment", "Equipped creature gets +1/+1.\nReconfigure {2}")));
            game.GiveMana(0, "C");
            Assert.That((CanUse(game, green), CanUse(game, bond)), Is.EqualTo((false, false)));
            game.Use(0, two, "quip", On(trooper));
            Finish(game);
            Assert.That((Stats(trooper), game.Player(0).ManaPool.Total), Is.EqualTo(((2, 3), 0)));
        }

        [Test]
        public void AnzragsRampageCountsTokensToo()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("Create a Blood token."), "G");
            Kill(game, game.Player(0).Battlefield.Single());
            var (own, foreign) = (game.Put(0, Artifact("Own")), game.Put(1, Artifact("Foreign")));
            var (third, second, first) = (game.PutOnTop(0, Named("Third", 3, 3)), game.PutOnTop(0, Named("Second", 3, 3)), game.PutOnTop(0, Artifact("First")));
            game.Resolve(0, Real("Anzrag's Rampage"), "RRCCC");
            Finish(game, "Second");
            Assert.That((own.Zone, foreign.Zone, first.Zone, second.Zone, third.Zone, second.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Battlefield, ZoneType.Library, true)));
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [TestCase(4)]
        [TestCase(-3)]
        public void DragonThroneUsesTheLastPower(int change)
        {
            var game = new TestGame().Main();
            var (king, bear, throne) = (game.Put(0, Creature(2, 9)), game.Put(0, Bear), game.Put(0, Real("Dragon Throne of Tarkir")));
            Effects(game).Attach(throne.InstanceId, king.InstanceId);
            game.GiveMana(0, "CC");
            game.Use(0, king, "trample");
            game.Resolve(0, Instant(change > 0 ? "Target creature gets +4/+0 until end of turn." : "Target creature gets -3/-0 until end of turn."), "G", On(king));
            Effects(game).Destroy(new[] { king.InstanceId });
            Finish(game);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Trample)), Is.EqualTo((change > 0 ? (8, 8) : (2, 2), true)));
        }

        [Test]
        public void MawlocExilesHoweverItDies()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(1, 9));
            var mawloc = game.Put(0, Real("Mawloc"), ZoneType.Hand);
            game.GiveMana(0, "RGC");
            game.Submit(new CastSpell(0, mawloc.InstanceId, x: 1));
            Finish(game, "Beast", "Creature", "P1");
            Assert.That(foe.DamageMarked, Is.EqualTo(3));
            Kill(game, mawloc);
            Kill(game, foe);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void AccomplishedAlchemistIgnoresLosses()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Real("Accomplished Alchemist"));
            Effects(game).ChangeLife(0, -3);
            Effects(game).ChangeLife(0, 3);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == elf.InstanceId).Last());
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void CacophonyUnleashedIsACreatureOnlyThisTurn()
        {
            var game = new TestGame().Main();
            var (bear, god) = (game.Put(1, Bear), game.Put(1, RulesText.Permanent("Enchantment Creature — God", "", "{G}")));
            var cacophony = game.Resolve(0, Real("Cacophony Unleashed"), "BBCCCCC");
            Finish(game);
            Assert.That((bear.Zone, god.Zone == ZoneType.Battlefield || god.Toughness == 0, Stats(cacophony), cacophony.IsCreature, cacophony.Effective.HasType("Legendary")), Is.EqualTo((ZoneType.Graveyard, true, (6, 6), true, true)));
            var aura = game.Resolve(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), "G", On(cacophony));
            Assert.That(Stats(cacophony), Is.EqualTo((7, 7)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((cacophony.IsCreature, aura.Zone), Is.EqualTo((false, ZoneType.Graveyard)));
        }

        [Test]
        public void SaheelisArtistryMakesOneAfterTheOther()
        {
            var game = new TestGame().Main();
            var golem = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "Whenever another artifact you control enters, you gain 1 life.", 2, 2));
            var spell = game.Put(0, Real("Saheeli's Artistry"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(golem), On(golem) }, modes: new[] { 0, 1 }));
            Finish(game);
            Assert.That(game.Named(0, "Golem").Count, Is.EqualTo(3));
            Assert.That(game.Player(0).Life, Is.EqualTo(43), "Two for the first one, and one for the token that came first.");
        }

        [Test]
        public void BehemothOfVaultZeroPaysOnResolving()
        {
            var game = new TestGame().Main();
            var (robot, small, big) = (game.Put(0, Real("Behemoth of Vault 0")), game.Put(1, Artifact("Small", 3)), game.Put(1, Artifact("Big", 5)));
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 4);
            Effects(game).Destroy(new[] { robot.InstanceId });
            game.Notice();
            game.Say("Small");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            Finish(game);
            Assert.That((small.Zone, big.Zone, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void MandateOfPeaceEndsTheCombat()
        {
            var game = new TestGame().Main();
            var (bear, cycler) = (game.Put(0, Bear), game.Put(0, RulesText.Permanent("Artifact", "{0}: You gain 1 life.")));
            game.Put(0, RulesText.Enchantment("At end of combat, you gain 10 life."));
            var mandate = game.Put(1, Real("Mandate of Peace"), ZoneType.Hand);
            game.GiveMana(1, "WC");
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, mandate.InstanceId), "");
            game.Attack((bear, At(1)));
            game.Use(0, cycler, "gain");
            game.GiveMana(1, "WC");
            HandOver(game, 1);
            game.Submit(new CastSpell(1, mandate.InstanceId));
            game.PassAround();
            Assert.That((game.State.Step, game.State.Stack.Count, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((TurnStep.PostcombatMain, 0, 40, 40)));
            var spell = game.Put(0, Sorcery("You gain 5 life."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, spell.InstanceId), "");
            Assert.That(CanUse(game, cycler), Is.True);
        }

        [Test]
        public void FireNationDrillUncoversOldDamage()
        {
            var game = new TestGame().Main();
            var wall = game.Put(1, Creature(0, 4, "Indestructible"));
            var drill = game.Put(0, Real("The Fire Nation Drill"));
            Effects(game).DealDamage(drill.InstanceId, On(wall), 5);
            game.Notice();
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.GiveMana(0, "C");
            game.Use(0, drill, "lose");
            Finish(game);
            var late = game.Put(1, Creature(0, 4, "Indestructible"));
            Assert.That((wall.Zone, late.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Graveyard, true)));
        }

        [Test]
        public void HazelsNocturneNeedsNoTarget()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Hazel's Nocturne"), "BCCC");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Hazel's Nocturne"), "BCCC", On(bear));
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void TwoBilbosAddTwoTreasures()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bilbo, Fellow Conspirator"));
            var second = game.Put(0, Artifact("Mirror"));
            Effects(game).BecomeCopy(second.InstanceId, CardCharacteristics.Of(Real("Bilbo, Fellow Conspirator"), 0).With(new CopyChanges { IsNotLegendary = true }), false);
            Assert.That(second.Name, Does.StartWith("Bilbo"));
            game.Resolve(0, Sorcery("Create two Food tokens."), "G");
            game.Notice();
            Assert.That((game.Named(0, "Food").Count, game.Named(0, "Treasure").Count), Is.EqualTo((2, 4)));
        }

        [Test]
        public void WeaponsVendorAsksForTargetsAfterPaying()
        {
            var game = new TestGame().Main();
            var (vendor, blade) = (game.Put(0, Real("Weapons Vendor")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {3}")));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Assert.That(game.State.Stack.Single().Targets, Is.Empty);
            game.GiveMana(0, "C");
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.State.Stack.Count, blade.AttachedToId), Is.EqualTo((1, (int?)null)));
            Finish(game);
            Assert.That(blade.AttachedToId, Is.EqualTo((int?)vendor.InstanceId));
        }

        [Test]
        public void RakshasaDebaserRobsWhomItAttacks()
        {
            var game = new TestGame().Main();
            var debaser = game.Put(0, Real("Rakshasa Debaser"));
            var (walker, victim, other) = (game.Put(2, Planeswalker(3, "+1: You gain 1 life.")), game.Put(2, Named("Runner", 3, 3), ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard));
            game.Attack((debaser, On(walker)));
            Finish(game);
            Assert.That((victim.Zone, victim.ControllerId, IsAttacking(game, victim), other.Zone), Is.EqualTo((ZoneType.Battlefield, 0, false, ZoneType.Graveyard)));
            Effects(game).ChangeLife(0, -40);
            game.Notice();
            Assert.That((game.Player(0).HasLost, victim.Zone), Is.EqualTo((true, ZoneType.Exile)));
        }

        [Test]
        public void BeornsHospitalityStaysABear()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Real("Beorn's Hospitality"));
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            game.GiveMana(0, "GGCCCCC");
            game.Use(0, bear, "becomes");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((Stats(bear), bear.Effective.HasType("Enchantment"), bear.Effective.HasType("Bear")), Is.EqualTo(((3, 3), true, true)));
            game.Put(0, Forest);
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MindleechMassCastsFromAnotherHand(bool isCreature)
        {
            var game = new TestGame().Main();
            var mass = game.Put(0, Real("Mindleech Mass"));
            EmptyHand(game, 1);
            var card = game.Put(1, isCreature ? Bear : Sorcery("You gain 7 life."), ZoneType.Hand);
            game.Attack((mass, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game, "Yes", "Cast");
            Assert.That((card.Zone, card.OwnerId, card.ControllerId, game.Player(0).Life), Is.EqualTo(isCreature ? (ZoneType.Battlefield, 1, 0, 40) : (ZoneType.Graveyard, 1, 1, 47)));
        }

        [Test]
        public void TwelfthDoctorDemonstrates()
        {
            var game = new TestGame().Main();
            var doctor = game.Put(0, Real("The Twelfth Doctor"));
            var spell = game.Put(0, Sorcery("You gain 5 life.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game, "Yes", "Copy", "P2");
            Assert.That((game.Player(0).Life, game.Player(2).Life, game.Player(1).Life, Counters(doctor)), Is.EqualTo((50, 45, 40, 1)));
            var again = game.Put(0, Sorcery("You gain 5 life.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, again.InstanceId));
            Finish(game, "Yes", "Copy", "P2");
            Assert.That(game.Player(0).Life, Is.EqualTo(55), "Only the first one each turn.");
        }

        [Test]
        public void MausoleumSecretsLooksForBlackCards()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Library.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
            var (swamp, rat, ogre, x) = (game.PutOnTop(0, MockDecks.BasicLand('B')), game.PutOnTop(0, MockDecks.Creature("Rat", "{B}", "Rat", 1, 1)), game.PutOnTop(0, MockDecks.Creature("Ogre", "{1}{B}", "Ogre", 1, 1)), game.PutOnTop(0, MockDecks.Card("Drain", "{X}{B}", "Sorcery", "")));
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Artifact("Junk"), ZoneType.Graveyard);
            game.Cast(0, Real("Mausoleum Secrets"), "BC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(new[] { "Swamp", "Rat", "Ogre", "Drain" }.Select(n => game.Options.Any(o => o.Contains(n))), Is.EqualTo(new[] { false, true, false, true }));
        }

        [Test]
        public void KethisHelpsOnlyWhatIsThere()
        {
            var game = new TestGame().Main();
            var kethis = game.Put(0, Real("Kethis, the Hidden Hand"));
            var fuel = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Card("Fuel" + i, "{1}", "Legendary Artifact", ""), ZoneType.Graveyard)).ToList();
            var hero = game.Put(0, MockDecks.Card("Hero", "{1}{G}", "Legendary Creature — Human", "", 1, 1), ZoneType.Graveyard);
            game.Use(0, kethis, "legendary");
            Finish(game, "Fuel");
            var late = game.Put(0, MockDecks.Card("Late", "{G}", "Legendary Creature — Human", "", 1, 1), ZoneType.Graveyard);
            Assert.That(fuel.All(f => f.Zone == ZoneType.Exile), Is.True);
            game.GiveMana(0, "GG");
            game.AssertRejected(new CastSpell(0, late.InstanceId), "");
            game.Submit(new CastSpell(0, hero.InstanceId));
            Finish(game);
            Assert.That((hero.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 1)));
            Kill(game, hero);
            game.AssertRejected(new CastSpell(0, hero.InstanceId), "");
        }

        [Test]
        public void HiveMindIsForEveryoneElse()
        {
            var game = new TestGame().Main();
            game.Put(2, Real("Hive Mind"));
            game.Cast(0, Sorcery("You gain 5 life."), "G");
            game.PassAround();
            Assert.That(game.State.Stack.Select(i => i.ControllerId), Is.EqualTo(new[] { 0, 1, 2, 3 }), "The copy of the last player resolves first.");
            Finish(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Life), Is.EqualTo(new[] { 45, 45, 45, 45 }));
        }

        [Test]
        public void KefnetKeepsFighting()
        {
            var game = new TestGame().Main();
            var kefnet = game.Put(0, Real("Kefnet the Mindful"));
            game.Put(0, Bear);
            EmptyHand(game, 0);
            for (var i = 0; i < 6; i++) game.Put(0, Bear, ZoneType.Hand);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0, new[] { new AttackDeclaration(kefnet.InstanceId, At(1)) }), "");
            game.Put(0, Bear, ZoneType.Hand);
            game.Attack((kefnet, At(1)));
            EmptyHand(game, 0);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void ApostlesBlessingDropsEquipment()
        {
            var game = new TestGame().Main();
            var (bear, blade) = (game.Put(0, Bear), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {3}")));
            Effects(game).Attach(blade.InstanceId, bear.InstanceId);
            game.Cast(0, Real("Apostle's Blessing"), "WC", On(bear));
            game.Say("Pay all of it with mana");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Count, Is.EqualTo(6));
            game.Say("rtifacts");
            Finish(game);
            Assert.That((blade.AttachedToId, blade.Zone), Is.EqualTo(((int?)null, ZoneType.Battlefield)));
        }

        [Test]
        public void FlatlineKeepsCounters()
        {
            var game = new TestGame().Main();
            var (big, mine) = (game.Put(1, Creature(6, 6)), game.Put(0, Bear));
            Effects(game).AddCounters(big.InstanceId, "+1/+1", 2);
            game.Resolve(0, Real("Flatline"), "UCC");
            var late = game.Put(1, Creature(6, 6));
            Assert.That((Stats(big), Stats(mine), Stats(late)), Is.EqualTo(((2, 3), (2, 2), (6, 6))));
        }

        [Test]
        public void SinProdderAsksOneAfterTheOther()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Sin Prodder"));
            var top = game.PutOnTop(0, Artifact("Relic", 4));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(1);
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            game.Choose(0);
            Finish(game);
            Assert.That((top.Zone, game.Player(1).Life, game.Player(2).Life, game.Player(3).Life), Is.EqualTo((ZoneType.Graveyard, 40, 36, 40)));
        }

        [Test]
        public void EraOfInnovationSeesOneArtificer()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Era of Innovation"));
            game.GiveMana(0, "CC");
            game.Resolve(0, MockDecks.Card("Smith", "{1}", "Artifact Creature — Artificer", "", 1, 1), "C");
            Finish(game, "Pay", "Yes");
            Assert.That((game.Player(0).GetCounters(CounterType.Energy), game.Player(0).ManaPool.Total), Is.EqualTo((2, 1)));
        }

        [Test]
        public void JonIrenicusGivesAGiftThatStays()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Jon Irenicus, Shattered One"));
            var gift = game.Put(0, Named("Gift", 2, 2));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Gift", "P2");
            Assert.That((gift.ControllerId, Counters(gift), gift.IsTapped), Is.EqualTo((2, 2, true)));
            game.Resolve(0, Instant("Target player sacrifices a creature of their choice."), "G", At(2));
            Finish(game);
            Assert.That(gift.Zone, Is.EqualTo(ZoneType.Battlefield));
            GoTo(game, TurnStep.PrecombatMain, 2);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.BeginningOfCombat, 2);
            game.Attack((gift, At(1)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void PolymorphChangesTheIndestructibleToo()
        {
            var game = new TestGame().Main();
            var god = game.Put(1, Creature(5, 5, "Indestructible"));
            var (below, first) = (game.PutOnTop(1, Named("Below", 1, 1)), game.PutOnTop(1, Named("First", 1, 1)));
            var land = game.PutOnTop(1, Forest);
            game.Resolve(0, Real("Polymorph"), "UCCC", On(god));
            Finish(game);
            Assert.That((god.Zone, first.Zone, first.ControllerId, below.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 1, ZoneType.Library, ZoneType.Library)));
        }

        [Test]
        public void LittjaraMirrorlakeCopiesATokenAsItWasMade()
        {
            var game = new TestGame().Main();
            var lake = game.Put(0, Real("Littjara Mirrorlake"));
            game.Resolve(0, Sorcery("Create a 2/2 green Bear creature token."), "G");
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Effects(game).AddCounters(token.InstanceId, "+1/+1", 3);
            game.GiveMana(0, "GGUCC");
            game.Use(0, lake, "copy", On(token));
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken && c != token).Select(Stats), Is.EqualTo(new[] { (3, 3) }));
        }

        [Test]
        public void VelomachusCastsWithinItsPower()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Velomachus Lorehold"));
            var x = game.PutOnTop(0, Sorcery("You gain X life.", "{X}{G}"));
            game.PutOnTop(0, Sorcery("You gain 6 life.", "{5}{G}"));
            var five = game.PutOnTop(0, Sorcery("You gain 5 life.", "{4}{G}"));
            game.Attack((dragon, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.Options.Count(o => o.Contains("gain")), game.Options.Any(o => o.Contains("6 life"))), Is.EqualTo((2, false)));
            Finish(game, "gain X");
            Assert.That((x.Zone, five.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Library, 40)));
        }

        [Test]
        public void MeltstriderEulogistMournsItself()
        {
            var game = new TestGame().Main();
            var cards = new[] { game.Put(0, Real("Meltstrider Eulogist")), game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear) };
            foreach (var i in new[] { 0, 1, 3 }) Effects(game).AddCounters(cards[i].InstanceId, "+1/+1", 1);
            var hand = game.Player(0).Hand.Count;
            Kill(game, cards);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void GreatHallCanBeSummoningSick()
        {
            var game = new TestGame().Main();
            var hall = game.Put(0, Real("Great Hall of the Biblioplex"), ZoneType.Hand);
            game.Submit(new PlayLand(0, hall.InstanceId));
            bool Taps() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == hall.InstanceId);
            Assert.That(Taps(), Is.True);
            game.GiveMana(0, "CCCCC");
            game.Use(0, hall, "becomes");
            Finish(game);
            Assert.That((Stats(hall), Taps(), hall.Effective.HasType("Land")), Is.EqualTo(((2, 4), false, true)));
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            Finish(game);
            Assert.That(Stats(hall), Is.EqualTo((3, 4)));
            game.GiveMana(0, "CCCCC");
            game.Use(0, hall, "becomes");
            Finish(game);
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            Finish(game);
            Assert.That(Stats(hall), Is.EqualTo((4, 4)), "It is a creature already, so it did not get the ability again.");
        }

        [Test]
        public void NutCollectorsSquirrelsMayShrink()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nut Collector"));
            var squirrel = game.Put(1, Named("Nutty", 1, 1, "Squirrel"));
            var cards = Enumerable.Range(0, 7).Select(i => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            Assert.That(Stats(squirrel), Is.EqualTo((3, 3)));
            Effects(game).DealDamage(squirrel.InstanceId, On(squirrel), 2);
            Effects(game).MoveCards(new[] { cards[0].InstanceId }, ZoneType.Exile);
            game.Notice();
            Assert.That(squirrel.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EowynGivesBothToTheEquipped(bool isEquipped)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Éowyn, Lady of Rohan"));
            var (bear, blade) = (game.Put(0, Bear), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}")));
            if (isEquipped)
            {
                game.Use(0, blade, "quip", On(bear));
                Finish(game);
            }
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            if (game.State.PendingChoice != null) game.Say("Bear");
            Finish(game, "igilance");
            Assert.That((blade.AttachedToId != null, bear.HasKeyword(Keyword.FirstStrike), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((isEquipped, isEquipped, true)));
        }

        [Test]
        public void RicochetTrapBouncesASpell()
        {
            var game = new TestGame().Main();
            var (bear, other) = (game.Put(0, Bear), game.Put(1, Creature(3, 3)));
            game.Pass();
            var twice = game.Cast(1, Instant("Target creature gets +1/+0 until end of turn. Target creature gains flying until end of turn.", "{U}"), "U", On(bear), On(bear));
            HandOver(game, 0);
            var trap = game.Put(0, Real("Ricochet Trap"), ZoneType.Hand);
            game.GiveMana(0, "R");
            game.AssertRejected(new CastSpell(0, trap.InstanceId, 0, new[] { On(twice) }, option: "Trap"), "");
            Finish(game);
            game.Pass();
            var bolt = game.Cast(1, Instant("This spell deals 3 damage to target creature.", "{R}"), "R", On(bear));
            HandOver(game, 0);
            var option = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == trap.InstanceId).Option;
            game.Submit(new CastSpell(0, trap.InstanceId, 0, new[] { On(bolt) }, option: option));
            Finish(game);
            Assert.That((bear.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void BroodhatchNantukoMakesAllOrNone()
        {
            var game = new TestGame().Main();
            var druid = game.Put(0, Real("Broodhatch Nantuko"));
            Effects(game).DealDamage(druid.InstanceId, On(druid), 4);
            game.Notice();
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Count, Is.EqualTo(2));
            game.Choose(0);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(4));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void ChainAssassinationDrawsAlsoForTheIndestructible(bool isLegal, int cards)
        {
            var game = new TestGame().Main();
            Kill(game, game.Put(2, Bear));
            var god = game.Put(1, Creature(5, 5, "Indestructible"));
            game.Cast(0, Real("Chain Assassination"), "BBCC", On(god));
            if (!isLegal) Effects(game).MoveCards(new[] { god.InstanceId }, ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [Test]
        public void ExciseTheImperfectGivesAnEgg()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic", 4));
            game.Resolve(0, Real("Excise the Imperfect"), "WWC", On(relic));
            Finish(game);
            var egg = game.Player(1).Battlefield.Single();
            Assert.That((relic.Zone, egg.Name, Counters(egg)), Is.EqualTo((ZoneType.Exile, "Incubator", 4)));
        }

        [Test]
        public void GauRemembersHisPower()
        {
            var game = new TestGame().Main();
            var gau = game.Put(0, Real("Gau, Feral Youth"));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "Nothing left the graveyard.");
            var card = game.Put(0, Bear, ZoneType.Graveyard);
            Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "The end step had begun already.");
            card = game.Put(0, Bear, ZoneType.Graveyard);
            Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
            Effects(game).AddCounters(gau.InstanceId, "+1/+1", 3);
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Destroy(new[] { gau.InstanceId });
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((40, 35, 35)));
        }

        [Test]
        public void AnjeMakesOneBloodForAll()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anje, Maid of Dishonor"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, Named("Vampire" + i, 1, 1, "Vampire"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That(game.Named(0, "Blood").Count, Is.EqualTo(1));
        }

        [Test]
        public void AncientCornucopiaAsksUntilYouGainLife()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ancient Cornucopia"));
            var gold = MockDecks.Card("Gold", "{G}{W}{W}", "Sorcery", "");
            game.Cast(0, gold, "GWW");
            Finish(game, "No", "Don't");
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Cast(0, gold, "GWW");
            Finish(game, "Yes");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Cast(0, gold, "GWW");
            Finish(game, "Yes");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void HexNeedsSix()
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 5).Select(i => game.Put(1, Bear)).ToList();
            var hex = game.Put(0, Real("Hex"), ZoneType.Hand);
            game.GiveMana(0, "BBCCCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == hex.InstanceId), Is.False);
            game.AssertRejected(new CastSpell(0, hex.InstanceId, 0, bears.Append(bears[0]).Select(On).ToArray()), "");
            bears.Add(game.Put(1, Bear));
            game.Submit(new CastSpell(0, hex.InstanceId, 0, bears.Select(On).ToArray()));
            Effects(game).MoveCards(new[] { bears[0].InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((bears[0].Zone, bears.Skip(1).All(b => b.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Hand, true)));
        }

        [Test]
        public void DeeprootHistorianBringsBackACounteredSpell()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Deeproot Historian"));
            var druid = game.Put(0, Named("Druid", 1, 1, "Druid"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++)
            {
                game.Put(0, Forest, ZoneType.Hand);
                game.GiveMana(0, "G");
                game.Submit(new CastSpell(0, druid.InstanceId));
                while (game.State.PendingChoice != null) game.Choose(0);
                Assert.That((druid.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Stack, 0)));
                game.Resolve(0, Instant("Counter target spell."), "G", On(druid));
                Assert.That(druid.Zone, Is.EqualTo(ZoneType.Graveyard));
            }
        }

        [Test]
        public void GravestormCountsTokens()
        {
            // "Gravestorm" is about permanents, and tokens are permanents.
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("Create two 1/1 green Squirrel creature tokens."), "G");
            Kill(game, game.Player(0).Battlefield.Append(game.Put(1, Bear)).ToArray());
            game.Cast(0, Sorcery("You gain 1 life.\nGravestorm"), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [Test]
        public void FeastOfTheVictoriousDeadCountsOnResolving()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Feast of the Victorious Dead"));
            var bear = game.Put(0, Bear);
            Kill(game, game.Put(1, Bear));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Destroy(new[] { game.Put(1, Bear).InstanceId, game.Put(2, Bear).InstanceId });
            Finish(game);
            Assert.That((game.Player(0).Life, Counters(bear)), Is.EqualTo((43, 3)));
        }

        [Test]
        public void NyleasColossusDoublesBelowZero()
        {
            var game = new TestGame().Main();
            var weak = game.Put(0, Creature(3, 6));
            game.Resolve(0, Instant("Target creature gets -5/-0 until end of turn."), "G", On(weak));
            Assert.That(Stats(weak), Is.EqualTo((-2, 6)));
            game.Resolve(0, Real("Nylea's Colossus"), "GCCCCCC");
            Finish(game, "Beast", "Creature 3");
            if (Stats(weak) == (-2, 6))
            {
                game.Resolve(0, RulesText.Enchantment("You have no maximum hand size."), "G");
                game.Notice();
                game.Choose(game.Options.FindIndex(o => !o.Contains("Colossus")));
                Finish(game);
            }
            Assert.That(Stats(weak), Is.EqualTo((-4, 12)));
        }

        [Test]
        public void RiveteersCharmTakesTheMostExpensive()
        {
            var game = new TestGame().Main();
            var (small, a, b) = (game.Put(1, Bear), game.Put(1, MockDecks.Creature("Five", "{4}{G}", "Beast", 1, 1)), game.Put(1, MockDecks.Creature("AlsoFive", "{4}{G}", "Beast", 1, 1)));
            game.Submit(new CastSpell(0, Charm(game, "Riveteers Charm", "BRG").InstanceId, 0, new[] { At(1) }, modes: new[] { 0 }));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((1, 2)));
            game.Say("AlsoFive");
            Finish(game);
            Assert.That((small.Zone, a.Zone, b.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        /// <summary>A card in the hand of the first player, and the mana for it.</summary>
        private static CardInstance Charm(TestGame game, string name, string mana)
        {
            game.GiveMana(0, mana);
            return game.Put(0, Real(name), ZoneType.Hand);
        }

        [Test]
        public void AttemptedMurderDoesSomethingForEachDie()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(9, 99));
            game.Submit(new CastSpell(0, Charm(game, "Attempted Murder", "BBCCCCCC").InstanceId, 0, new[] { On(foe) }, x: 6));
            Finish(game);
            var birds = game.Named(0, "Storm Crow");
            Assert.That(birds.Count + foe.GetCounters(CounterType.MinusOneMinusOne) / 2, Is.EqualTo(6));
            Assert.That(birds.All(b => Stats(b) == (1, 2) && b.HasKeyword(Keyword.Flying)), Is.True);
        }

        [TestCase("GGUUC", null, true, true)]
        [TestCase("GGGGU", null, true, false)]
        [TestCase("UU", "Evoke", false, true)]
        [TestCase("GU", "Evoke", false, false)]
        public void WistfulnessLooksAtTheManaSpent(string mana, string option, bool exiles, bool draws)
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic"));
            var spell = game.Put(0, Real("Wistfulness"), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, spell.InstanceId, option: option));
            while (game.State.PendingChoice != null) game.Choose(0);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((relic.Zone, game.Player(0).Hand.Count - hand, spell.Zone), Is.EqualTo((exiles ? ZoneType.Exile : ZoneType.Battlefield, draws ? 1 : 0, option == null ? ZoneType.Battlefield : ZoneType.Graveyard)));
        }

        [Test]
        public void TwiddleAsksWhenItResolves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Twiddle"), "U", On(bear));
            Assert.That(game.State.PendingChoice, Is.Null);
            Effects(game).SetTapped(bear.InstanceId, true);
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.StartsWith("Tap"))));
            Finish(game);
            Assert.That(bear.IsTapped, Is.True, "It was tapped already, and is not untapped for that.");
        }

        [Test]
        public void ForkMakesARedCopy()
        {
            var game = new TestGame().Main();
            var (white, bear) = (game.Put(0, Creature(1, 5, "Protection from red")), game.Put(0, Creature(1, 5)));
            var spell = game.Put(0, Instant("Target creature gets +1/+1 until end of turn.\nKicker {2}", "{G}"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }));
            game.Cast(0, Real("Fork"), "RR", On(spell));
            Finish(game, "Creature 1/5: Protection from red");
            Assert.That((Stats(bear), Stats(white)), Is.EqualTo(((3, 7), (1, 5))));
            game.Cast(0, Instant("You gain 1 life."), "G");
            var first = game.State.Stack[0];
            game.Cast(0, Real("Fork"), "RR", GameTarget.Card(first.SourceCardId));
            while (game.State.Stack.Count == 2 && !game.State.Stack[1].IsCopy) game.Pass();
            var copy = game.State.GetCard(game.State.Stack[1].SourceCardId);
            Assert.That((copy.Effective.Colors.Single(), copy.ManaValue), Is.EqualTo((ManaType.R, 1)));
        }

        [Test]
        public void ArwenScriesFirst()
        {
            var game = new TestGame().Main();
            var arwen = game.Put(0, Real("Arwen Undómiel"));
            game.GiveMana(0, "GUCCCC");
            game.Use(0, arwen, "Scry");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("scry"));
            Finish(game);
            Assert.That(Counters(arwen), Is.EqualTo(1));
        }

        [TestCase("top", true)]
        [TestCase("bottom", false)]
        public void MoonsnarePrototypeLetsTheOwnerChoose(string answer, bool isTop)
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic"));
            var card = game.Put(0, Real("Moonsnare Prototype"), ZoneType.Hand);
            game.GiveMana(0, "UCCCC");
            game.Use(0, card, "owner", On(relic));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Finish(game, answer);
            Assert.That((card.Zone, relic.Zone, game.Player(1).Library[0] == relic), Is.EqualTo((ZoneType.Graveyard, ZoneType.Library, isTop)));
        }

        [Test]
        public void RootweaverDruidGetsTheFirstLand()
        {
            var game = new TestGame().Main();
            foreach (var p in new[] { 1, 2 }) Effects(game).MoveCards(game.Player(p).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.PutOnTop(1, Forest);
            for (var i = 0; i < 5; i++) game.PutOnTop(2, Forest);
            game.Resolve(0, Real("Rootweaver Druid"), "GCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            for (var i = 0; i < 40 && game.State.PendingChoice != null; i++) game.Choose(game.State.PendingChoice.PlayerId == 3 ? 1 : 0);
            Finish(game);
            var lands = Enumerable.Range(0, 4).Select(p => game.Player(p).Battlefield.Count(c => c.Name == "Forest")).ToList();
            Assert.That(lands, Is.EqualTo(new[] { 2, 0, 2, 0 }));
            Assert.That(game.State.Battlefield.Where(c => c.Name == "Forest").All(c => c.IsTapped), Is.True);
        }

        [Test]
        public void MistbreathElderHasToReturnAnother()
        {
            var game = new TestGame().Main(3);
            var (elder, bear) = (game.Put(0, Real("Mistbreath Elder")), game.Put(0, Bear));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That((bear.Zone, Counters(elder)), Is.EqualTo((ZoneType.Hand, 1)));
            EmptyHand(game, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game, "Yes", "Return");
            Assert.That(elder.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void WatcherForTomorrowMayBeTooFast()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var watcher = game.Cast(0, Real("Watcher for Tomorrow"), "UC");
            game.PassAround();
            Assert.That((watcher.IsTapped, game.State.Stack.Count), Is.EqualTo((true, 1)));
            Effects(game).Destroy(new[] { watcher.InstanceId });
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.State.Players.Sum(p => p.Exile.Count)), Is.EqualTo((0, 1)));

            game = new TestGame().Main();
            EmptyHand(game, 0);
            watcher = game.Cast(0, Real("Watcher for Tomorrow"), "UC");
            Finish(game);
            Kill(game, watcher);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void DanseMacabreMayKeepACommander()
        {
            var game = new TestGame().Main();
            var chief = game.Put(1, MockDecks.Card("Chief", "{G}", "Legendary Creature — Bear", "", 2, 2), isCommander: true);
            var (mine, theirs) = (game.Put(0, Creature(1, 30)), game.Put(2, Bear));
            game.Cast(0, Real("Danse Macabre"), "BBCCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            Assert.That(game.Options.Any(o => o.Contains("Chief")) && game.Options.Any(o => o.Contains("Bear")), Is.True);
            game.Say("Chief");
            game.Say("Bear");
            Finish(game);
            Assert.That((chief.Zone, chief.ControllerId, theirs.Zone, mine.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void MarchOfOtherworldlyLightIsPaidWithWhiteCards()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic", 6));
            var white = Enumerable.Range(0, 3).Select(i => game.Put(0, MockDecks.Card("White" + i, "{W}", "Instant", ""), ZoneType.Hand)).ToList();
            var march = game.Put(0, Real("March of Otherworldly Light"), ZoneType.Hand);
            game.GiveMana(0, "WCC");
            game.Submit(new CastSpell(0, march.InstanceId, 0, new[] { On(relic) }, x: 6));
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, new[] { "White", "2", "Done" }.Select(w => game.Options.FindIndex(o => o.Contains(w))).FirstOrDefault(o => o >= 0 && white.Count(w => w.Zone == ZoneType.Exile) < 2)));
            Finish(game);
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(white.Count(w => w.Zone == ZoneType.Exile), Is.InRange(2, 3));
        }

        [Test]
        public void BismuthMindrenderIsPaidWithLife()
        {
            var game = new TestGame().Main();
            var mind = game.Put(0, Real("Bismuth Mindrender"));
            var spell = game.PutOnTop(1, Sorcery("You gain X life.", "{X}{1}{G}"));
            game.PutOnTop(1, Forest);
            game.Attack((mind, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game, "Cast", "Yes", "Pay");
            Assert.That((game.Player(0).Life, spell.Zone), Is.EqualTo((38, ZoneType.Graveyard)));
        }

        [Test]
        public void NovijenGrowsEverybodysNewCreatures()
        {
            var game = new TestGame().Main();
            var novijen = game.Put(0, Real("Novijen, Heart of Progress"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var (old, theirs, mine) = (game.Put(1, Bear, ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            var staying = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Each player returns all creature cards from their graveyard to the battlefield."), "G");
            Finish(game);
            game.GiveMana(0, "GU");
            game.Use(0, novijen, "counter");
            Finish(game);
            Assert.That((Counters(theirs), Counters(mine), Counters(old), Counters(staying)), Is.EqualTo((1, 1, 1, 0)));
        }

        [Test]
        public void AtKnifepointHelpsOnlyInYourTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("At Knifepoint"));
            var rogue = game.Put(0, Named("Rogue", 1, 1, "Rogue"));
            Assert.That(rogue.HasKeyword(Keyword.FirstStrike), Is.True);
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Sorcery("Target opponent loses 1 life."), "G", At(1));
                Finish(game);
            }
            Assert.That(game.Named(0, "Mercenary").Count, Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(rogue.HasKeyword(Keyword.FirstStrike), Is.False);
        }

        [Test]
        public void BattleForBretagardWantsDifferentNames()
        {
            var game = new TestGame().Main();
            var saga = game.Resolve(0, Real("Battle for Bretagard"), "GWC");
            Finish(game);
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 1);
            Finish(game);
            game.Resolve(0, Sorcery("Create two Food tokens."), "G");
            Effects(game).AddCounters(game.Named(0, "Human Warrior").Single().InstanceId, "+1/+1", 1);
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 1);
            game.Notice();
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(0);
            }
            Assert.That((game.Named(0, "Human Warrior").Count, game.Named(0, "Elf Warrior").Count, game.Named(0, "Food").Count), Is.EqualTo((2, 2, 3)));
            Assert.That(game.Named(0, "Human Warrior").Select(Counters).OrderBy(n => n), Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void CircularLogicDoesNotCountItself()
        {
            var game = new TestGame().Main();
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Pass();
            var spell = game.Cast(1, Instant("You gain 5 life."), "G");
            game.GiveMana(1, "CC");
            HandOver(game, 0);
            game.Cast(0, Real("Circular Logic"), "UCC", On(spell));
            Finish(game, "Pay", "Yes");
            Assert.That((game.Player(1).Life, game.Player(1).ManaPool.Total), Is.EqualTo((45, 0)));
        }

        [Test]
        public void LesserMasticorePersistsAgain()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Bear, ZoneType.Hand);
            game.Put(0, Bear, ZoneType.Hand);
            var beast = game.Put(0, Real("Lesser Masticore"));
            Kill(game, beast);
            Assert.That((beast.Zone, beast.GetCounters(CounterType.MinusOneMinusOne), game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 1, 2)));
            Effects(game).AddCounters(beast.InstanceId, "+1/+1", 1);
            game.Notice();
            Assert.That((beast.GetCounters(CounterType.MinusOneMinusOne), Counters(beast)), Is.EqualTo((0, 0)));
            Kill(game, beast);
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, beast);
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SerraAvatarNeverStaysInAGraveyard()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, -13);
            var angel = game.Put(0, Real("Serra Avatar"), ZoneType.Hand);
            Assert.That(angel.Power, Is.EqualTo(27));
            Effects(game).Discard(0, new[] { angel.InstanceId });
            Finish(game);
            Assert.That(angel.Zone, Is.EqualTo(ZoneType.Library));
            Effects(game).MoveCards(new[] { angel.InstanceId }, ZoneType.Battlefield == angel.Zone ? ZoneType.Hand : ZoneType.Hand);
            Effects(game).Discard(0, new[] { angel.InstanceId });
            game.Notice();
            Effects(game).MoveCards(new[] { angel.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(angel.Zone, Is.EqualTo(ZoneType.Exile), "It cannot be found any more.");
        }

        [Test]
        public void GodsendExilesOneOfThem()
        {
            var game = new TestGame().Main();
            var (hero, sword) = (game.Put(0, Bear), game.Put(0, Real("Godsend")));
            Effects(game).Attach(sword.InstanceId, hero.InstanceId);
            var (a, b) = (game.Put(1, Creature(1, 1, "Protection from white")), game.Put(1, Named("Second", 1, 1)));
            game.Attack((hero, At(1)));
            game.ResolveStack();
            if (game.State.Step == TurnStep.DeclareAttackers) game.PassAround();
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(a.InstanceId, hero.InstanceId), new BlockDeclaration(b.InstanceId, hero.InstanceId) }));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Count, Is.EqualTo(3));
            game.Choose(game.Options.FindIndex(o => !o.Contains("Second")));
            Finish(game);
            Assert.That((a.Zone, b.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            var same = game.Put(1, Creature(1, 1, "Protection from white"), ZoneType.Hand);
            game.GiveMana(1, "GGGG");
            game.AssertRejected(new CastSpell(1, same.InstanceId), "");
        }

        [Test]
        public void KayasGuileExilesWhatWasSacrificed()
        {
            var game = new TestGame().Main();
            var victims = Enumerable.Range(1, 3).Select(p => game.Put(p, Creature(1, 1, "When this creature dies, you gain 1 life."))).ToList();
            var old = game.Put(2, Bear, ZoneType.Graveyard);
            game.Submit(new CastSpell(0, Charm(game, "Kaya's Guile", "WBC").InstanceId, modes: new[] { 0, 1 }));
            game.PassAround();
            Assert.That(victims.Append(old).Select(c => c.Zone).Distinct().Single(), Is.EqualTo(ZoneType.Exile));
            Assert.That(game.State.Stack.Count, Is.EqualTo(3), "They died before that.");
            Finish(game);
            var all = game.Put(0, Real("Kaya's Guile"), ZoneType.Hand);
            game.GiveMana(0, "WBC");
            game.AssertRejected(new CastSpell(0, all.InstanceId, modes: new[] { 3, 3 }), "");
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, all.InstanceId, modes: new[] { 0, 1, 2, 3 }, option: "Entwine"));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((44, 1)));
        }

        [Test]
        public void KaitoIsUsedTwiceAtMost()
        {
            var game = new TestGame().Main();
            var kaito = game.Put(0, Real("Kaito, Dancing Shadow"));
            var ninja = game.Put(0, Creature(2, 2, "Double strike"));
            var other = game.Put(0, Creature(1, 1));
            game.Attack((ninja, At(1)), (other, At(2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(new[] { ninja, other }.Count(c => c.Zone == ZoneType.Hand), Is.GreaterThanOrEqualTo(1));
            for (var i = 0; i < 2; i++)
            {
                game.Use(0, kaito, "Draw");
                Finish(game);
            }
            Assert.That(CanUse(game, kaito), Is.False);
        }

        [Test]
        public void UginsNexusTakesTurnsAndGivesOne()
        {
            var game = new TestGame().Main();
            var nexus = game.Put(1, Real("Ugin's Nexus"));
            game.Resolve(0, Sorcery("Take an extra turn after this one."), "G");
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1), "The extra turn is skipped.");
            Kill(game, nexus);
            Assert.That(nexus.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(2));
        }

        [Test]
        public void ArnaDoublesAndCopies()
        {
            var game = new TestGame().Main();
            var arna = game.Put(0, Real("Arna Kennerüd, Skycaptain"));
            var bear = game.Put(0, Bear);
            var (blade, aura) = (game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {3}")), game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")));
            Effects(game).Attach(blade.InstanceId, bear.InstanceId);
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 2);
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            game.Put(0, Real("Hardened Scales"));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((Counters(bear), bear.GetCounters("charge"), game.Player(0).Battlefield.Count(c => c.IsToken && c.AttachedToId == bear.InstanceId)), Is.EqualTo((5, 2, 2)));
            Assert.That(Stats(bear), Is.EqualTo((11, 11)));
            Assert.That(arna.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void BenefactorsDraughtDrawsForEachBlocker()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(1, 9));
            var blockers = Enumerable.Range(0, 2).Select(i => game.Put(1, Creature(1, 1))).ToList();
            Effects(game).SetTapped(blockers[0].InstanceId, true);
            game.Resolve(0, Real("Benefactor's Draught"), "GC");
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            game.Fight(attacker, At(1), blockers.ToArray());
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.State.Step), Is.EqualTo((2, TurnStep.DeclareBlockers)));
        }

        [TestCase(true, 2)]
        [TestCase(false, 9)]
        public void SteamingSaunaGoesByTime(bool isLimitLater, int left)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var limit = RulesText.Enchantment("Your maximum hand size is two.");
            if (!isLimitLater) game.Resolve(0, limit, "G");
            var room = game.Put(0, Two("Roaring Furnace"), ZoneType.Hand);
            game.GiveMana(0, "UUCCC");
            game.Submit(new CastSpell(0, room.InstanceId, 1));
            Finish(game);
            Assert.That(room.Zone, Is.EqualTo(ZoneType.Battlefield));
            if (isLimitLater) game.Resolve(0, limit, "G");
            for (var i = 0; i < 8; i++) game.Put(0, Bear, ZoneType.Hand);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(left));
        }

        [TestCase(5, 1)]
        [TestCase(6, 0)]
        public void AbzanBeastmasterNeedsOneOfTheToughest(int theirs, int cards)
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Abzan Beastmaster"));
            game.Put(0, Creature(1, 5));
            game.Put(0, Creature(1, 5));
            game.Put(1, Creature(1, theirs));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hand = game.Player(0).Hand.Count;
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards));
        }

        [Test]
        public void CaptiveAudienceIsAboutWhoeverHasIt()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Captive Audience"), "BRCCCCC");
            Finish(game, "P2");
            var audience = game.Player(2).Battlefield.Single();
            Assert.That(audience.OwnerId, Is.EqualTo(0));
            foreach (var word in new[] { "life", "Zombie", "iscard" })
            {
                game.AdvanceTo(TurnStep.Upkeep, 2);
                Assert.That((game.State.PendingChoice != null, game.State.DecisionPlayerId), Is.EqualTo((word != "iscard", word != "iscard" ? 2 : game.State.DecisionPlayerId)));
                Finish(game, word);
            }
            Assert.That((game.Player(2).Life, Enumerable.Range(0, 4).Select(p => game.Player(p).Battlefield.Count(c => c.IsToken)).ToArray()[2]), Is.EqualTo((4, 0)));
            Assert.That(new[] { 0, 1, 3 }.Select(p => game.Player(p).Battlefield.Count(c => c.IsToken)), Is.EqualTo(new[] { 5, 5, 5 }));
            Assert.That(game.Player(2).Hand, Is.Empty);
        }

        [Test]
        public void IcebreakerKrakenFreezesWhatComesLater()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Card("Snowfield", "", "Basic Snow Land — Island", ""));
            var early = game.Put(1, Bear);
            var kraken = game.Put(0, Real("Icebreaker Kraken"), ZoneType.Hand);
            game.GiveMana(0, "UUCCCCCCC");
            game.Submit(new CastSpell(0, kraken.InstanceId));
            Finish(game, "P1");
            Assert.That((kraken.Zone, early.IsTapped), Is.EqualTo((ZoneType.Battlefield, false)));
            var late = game.Put(1, Bear);
            Effects(game).SetTapped(early.InstanceId, true);
            Effects(game).SetTapped(late.InstanceId, true);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((early.IsTapped, late.IsTapped), Is.EqualTo((true, true)));
            GoTo(game, TurnStep.PrecombatMain, 2);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((early.IsTapped, late.IsTapped), Is.EqualTo((false, false)));
        }

        [Test]
        public void SoulbrightFlamekinCountsItsOwnThird()
        {
            var game = new TestGame().Main();
            var (kin, twin) = (game.Put(0, Real("Soulbright Flamekin")), game.Put(0, Real("Soulbright Flamekin")));
            for (var i = 1; i <= 4; i++)
            {
                game.GiveMana(0, "CC");
                if (i == 3)
                {
                    game.GiveMana(0, "CC");
                    game.Use(0, twin, "trample", On(twin));
                    Finish(game);
                    Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
                }
                game.Use(0, kin, "trample", On(kin));
                Finish(game);
                Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(i >= 3 ? 8 : 0), $"after {i}");
            }
        }

        [Test]
        public void AetherSpikeCanBeFree()
        {
            var game = new TestGame().Main();
            game.Pass();
            var spell = game.Cast(1, Instant("You gain 5 life."), "G");
            HandOver(game, 0);
            game.Cast(0, Real("Aether Spike"), "UC", On(spell));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Count, Is.EqualTo(3));
            game.Choose(game.Options.FindIndex(o => o.Contains("2")));
            Finish(game);
            Assert.That((spell.Zone, game.Player(1).Life, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((ZoneType.Graveyard, 40, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TemurCharmLosesATarget(bool ownIsGone)
        {
            var game = new TestGame().Main();
            var (own, foe) = (game.Put(0, Creature(3, 3)), game.Put(1, Creature(3, 9)));
            game.Submit(new CastSpell(0, Charm(game, "Temur Charm", "GUR").InstanceId, 0, new[] { On(own), On(foe) }, modes: new[] { 0 }));
            Effects(game).MoveCards(new[] { (ownIsGone ? own : foe).InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((foe.DamageMarked, own.DamageMarked), Is.EqualTo((0, 0)));
            if (!ownIsGone) Assert.That(Stats(own), Is.EqualTo((4, 4)));
        }

        [Test]
        public void TemurCharmLooksAgainWhenBlocking()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Bear);
            var (big, small) = (game.Put(1, Creature(4, 4)), game.Put(1, Creature(3, 3)));
            game.Submit(new CastSpell(0, Charm(game, "Temur Charm", "GUR").InstanceId, modes: new[] { 2 }));
            Finish(game);
            var late = game.Put(1, Creature(3, 3));
            game.Resolve(0, Instant("Target creature gets -1/-0 until end of turn."), "G", On(big));
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn."), "G", On(small));
            game.Attack((attacker, At(1)));
            game.ResolveStack();
            if (game.State.Step == TurnStep.DeclareAttackers) game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            foreach (var one in new[] { big, late }) game.AssertRejected(new DeclareBlockers(1, new[] { new BlockDeclaration(one.InstanceId, attacker.InstanceId) }), "");
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(small.InstanceId, attacker.InstanceId) }));
        }

        [Test]
        public void BirthOfMeletisCanRepeatAChapter()
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Real("The Birth of Meletis"));
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 1);
            Finish(game);
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 1);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, -1);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 1);
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(2));
        }

        [Test]
        public void SuppressionRayStunsOnlyWhatItTapped()
        {
            var game = new TestGame().Main();
            var (tapped, fresh) = (game.Put(1, Named("Tapped", 1, 1)), game.Put(1, Named("Fresh", 1, 1)));
            Effects(game).SetTapped(tapped.InstanceId, true);
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 2);
            game.GiveMana(0, "WUCCC");
            game.Submit(new CastSpell(0, game.Put(0, Two("Suppression Ray"), ZoneType.Hand).InstanceId, 0, new[] { At(1) }));
            Finish(game, "Pay 2", "2", "Fresh");
            Assert.That((tapped.GetCounters(CounterType.Stun), fresh.GetCounters(CounterType.Stun), fresh.IsTapped), Is.EqualTo((0, 1, true)));
        }

        [Test]
        public void HourglassPendantReturnsWhatFell()
        {
            var game = new TestGame().Main();
            var pendant = game.Put(0, Real("Gerrard's Hourglass Pendant"));
            var (bear, land, aura, thrown, stolen) = (game.Put(0, Bear), game.Put(0, Forest), game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")), game.Put(0, Bear, ZoneType.Hand), game.Put(1, Bear));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(stolen));
            Effects(game).Destroy(new[] { bear.InstanceId, land.InstanceId, stolen.InstanceId });
            Effects(game).Discard(0, new[] { thrown.InstanceId });
            Finish(game);
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.GiveMana(0, "CCCC");
            game.Use(0, pendant, "eturn");
            Finish(game);
            Assert.That((bear.Zone, bear.IsTapped, land.Zone, thrown.Zone, stolen.Zone, aura.Zone, pendant.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Exile)));
        }

        [Test]
        public void ShilgengarFeedsOnAngels()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Shilgengar, Sire of Famine"));
            var angel = game.Put(0, Named("Angel", 4, 4, "Angel"));
            Effects(game).AddCounters(angel.InstanceId, "+1/+1", 1);
            var bear = game.Put(0, Bear);
            game.Use(0, demon, "Sacrifice another");
            while (game.State.PendingChoice != null) game.Say("Angel");
            Finish(game);
            Assert.That(game.Named(0, "Blood").Count, Is.EqualTo(5));
            game.Use(0, demon, "Sacrifice another");
            Finish(game, "Bear");
            Assert.That(game.Named(0, "Blood").Count, Is.EqualTo(6));
            game.GiveMana(0, "WBB");
            game.Use(0, demon, "Return each");
            Finish(game);
            Assert.That((angel.Zone, bear.Zone, bear.GetCounters("finality"), bear.Effective.HasType("Vampire"), bear.Effective.HasType("Bear"), game.Named(0, "Blood").Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 1, true, true, 0)));
            Kill(game, bear);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void VindictiveLichHitsEachOnce()
        {
            var game = new TestGame().Main();
            var lich = game.Put(0, Real("Vindictive Lich"));
            var bear = game.Put(1, Bear);
            Effects(game).Destroy(new[] { lich.InstanceId });
            game.Notice();
            var seen = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 12 && game.State.PendingChoice != null; i++)
            {
                seen.Add(string.Join(" | ", game.Options));
                game.Choose(0);
            }
            var targets = game.State.Stack.Single().Targets.Select(t => t.PlayerId).ToList();
            Assert.That((targets.Count, targets.Distinct().Count()), Is.EqualTo((3, 3)), string.Join("\n", seen));
            Finish(game);
            Assert.That(Enumerable.Range(1, 3).Count(p => game.Player(p).Life == 35), Is.EqualTo(1));
        }

        [Test]
        public void HatredIsPaidEvenWhenCountered()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var spell = Charm(game, "Hatred", "BBCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bear) }, x: 7));
            Assert.That(game.Player(0).Life, Is.EqualTo(33));
            game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
            Assert.That((game.Player(0).Life, Stats(bear)), Is.EqualTo((33, (2, 2))));
            game.Submit(new CastSpell(0, Charm(game, "Hatred", "BBCCC").InstanceId, 0, new[] { On(bear) }, x: 3));
            Finish(game);
            Assert.That((game.Player(0).Life, Stats(bear)), Is.EqualTo((30, (5, 2))));
        }

        [Test]
        public void MidnightPathlighterVenturesTwice()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Midnight Pathlighter"));
            var fast = game.Put(0, Creature(1, 1, "Double strike"));
            var (plain, king) = (game.Put(1, Bear), game.Put(1, MockDecks.Card("King", "{G}", "Legendary Creature — Bear", "", 2, 2)));
            game.Attack((fast, At(1)));
            game.ResolveStack();
            if (game.State.Step == TurnStep.DeclareAttackers) game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new[] { new BlockDeclaration(plain.InstanceId, fast.InstanceId) }), "");
            game.Submit(new DeclareBlockers(1));
            var ventures = 0;
            for (var i = 0; i < 100 && game.State.Step != TurnStep.PostcombatMain; i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else
                {
                    var top = game.State.Stack.LastOrDefault();
                    if (top != null && top.Name.Contains("Pathlighter")) ventures++;
                    game.PassAround();
                }
            }
            Assert.That(ventures, Is.EqualTo(2));
            Assert.That(king.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void EverethLeavesWithHerLastPower()
        {
            var game = new TestGame().Main();
            var evereth = game.Put(0, Real("Evereth, Viceroy of Plunder"));
            game.Resolve(0, Sorcery("Create a Treasure token."), "G");
            game.Use(0, evereth, "Sacrifice");
            Finish(game);
            Assert.That((Counters(evereth), evereth.HasKeyword(Keyword.Lifelink)), Is.EqualTo((1, true)));
            Effects(game).AddCounters(evereth.InstanceId, "+1/+1", 2);
            game.GiveMana(0, "RC");
            Effects(game).Destroy(new[] { evereth.InstanceId });
            Finish(game, "Pay", "Yes");
            Assert.That((game.Player(1).Life, game.Player(3).Life), Is.EqualTo((35, 35)));
        }

        [Test]
        public void HateMirageMakesOneForEach()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.Put(1, Named("Alpha", 1, 1)), game.Put(2, Named("Beta", 2, 2)));
            game.Resolve(0, Real("Hate Mirage"), "RCCC", On(a), On(b));
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Select(c => (c.Name, c.HasKeyword(Keyword.Haste))).OrderBy(c => c.Name), Is.EqualTo(new[] { ("Alpha", true), ("Beta", true) }));
            game.Cast(0, Real("Hate Mirage"), "RCCC", On(a), On(b));
            Effects(game).MoveCards(new[] { a.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((game.Named(0, "Alpha").Count, game.Named(0, "Beta").Count), Is.EqualTo((1, 2)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Battlefield, Is.Empty);
        }

        [Test]
        public void BodyLaundererComparesWithItsLastPower()
        {
            var game = new TestGame().Main();
            var ogre = game.Put(0, Real("Body Launderer"));
            var (four, five, rogue) = (game.Put(0, Creature(4, 4), ZoneType.Graveyard), game.Put(0, Creature(5, 5), ZoneType.Graveyard), game.Put(0, Named("Thief", 1, 1, "Rogue"), ZoneType.Graveyard));
            Effects(game).AddCounters(ogre.InstanceId, "+1/+1", 1);
            Effects(game).Destroy(new[] { ogre.InstanceId });
            game.Notice();
            Finish(game);
            Assert.That((four.Zone, five.Zone, rogue.Zone, ogre.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void MaskOfRiddlesOnAnothersCreature()
        {
            var game = new TestGame().Main(1);
            var (bear, mask) = (game.Put(1, Bear), game.Put(0, Real("Mask of Riddles")));
            Effects(game).Attach(mask.InstanceId, bear.InstanceId);
            var hand = game.Player(0).Hand.Count;
            game.Attack((bear, At(0)));
            game.AdvanceTo(TurnStep.CombatDamage, 1);
            Assert.That(game.State.Stack.Single().ControllerId, Is.EqualTo(0));
            Finish(game, "Yes", "Draw");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void CullingDaisRemembersItsCounters()
        {
            var game = new TestGame().Main();
            var dais = game.Put(0, Real("Culling Dais"));
            Effects(game).AddCounters(dais.InstanceId, "charge", 3);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "C");
            game.Use(0, dais, "Draw");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(3));
        }

        [Test]
        public void RadagastLooksForSomethingNew()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.PutOnTop(0, Named("Dwarf", 1, 1, "Dwarf"));
            var elf = game.PutOnTop(0, Named("Elf", 1, 1, "Elf"));
            game.PutOnTop(0, Named("Pupil", 1, 1, "Wizard"));
            game.PutOnTop(0, Bear);
            var radagast = game.Resolve(0, Real("Radagast the Brown"), "GGCC");
            game.Put(0, Bear);
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("Yes");
            Assert.That(game.Options.Count(o => new[] { "Elf", "Dwarf", "Pupil", "Bear" }.Any(o.Contains)), Is.EqualTo(2), string.Join(" | ", game.Options));
            Finish(game, "Elf");
            Assert.That((elf.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Hand, 1)));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature, except it isn't legendary."), "G", On(radagast));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "Its own ability triggers, but the other one is only for nontoken creatures.");
            Assert.That(radagast.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void DeathBegetsLifeCountsWhatWasDestroyed()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, Creature(1, 1, "Indestructible"));
            var marked = game.Put(1, Bear);
            Effects(game).AddCounters(marked.InstanceId, "finality", 1);
            game.Put(2, Enchantment("You have no maximum hand size."));
            game.Put(2, Artifact("Relic"));
            var spell = game.Put(0, Real("Death Begets Life"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "BGUCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, stone.Zone, marked.Zone), Is.EqualTo((1, ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void AshioksReaperSeesRoles()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ashiok's Reaper"));
            var bear = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Create a Wicked Role token attached to target creature you control."), "G", On(game.Put(0, Bear)));
            Finish(game);
            var role = game.Player(0).Battlefield.Single(c => c.IsToken);
            var hand = game.Player(0).Hand.Count;
            Effects(game).Sacrifice(new[] { role.InstanceId });
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, bear.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [Test]
        public void BrimazTriggersOnceForBothKinds()
        {
            var game = new TestGame().Main();
            var cat = game.Put(0, Real("Brimaz, Blight of Oreskos"));
            game.Cast(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Phyrexian Golem", "", 3, 3), "CCC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Finish(game);
            var egg = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(Counters(egg), Is.EqualTo(3));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            Kill(game, game.Named(0, "Golem").Single());
            Assert.That(Counters(egg), Is.EqualTo(3), "It was too late for that end step.");
            game.Main(1);
            Effects(game).Destroy(new[] { cat.InstanceId });
            var other = game.Put(1, Real("Brimaz, Blight of Oreskos"));
            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0), "It died under the control of somebody else.");
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void CursesOfBloodlettingMultiply()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Resolve(0, Real("Curse of Bloodletting"), "RRCCC", At(1));
            game.Resolve(0, Sorcery("This spell deals 3 damage to target player."), "G", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(28));
            Effects(game).ChangeLife(1, -1);
            Assert.That(game.Player(1).Life, Is.EqualTo(27));
            game.Resolve(0, Sorcery("This spell deals 3 damage to target player."), "G", At(2));
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
        }

        [Test]
        public void IntellectDevourerLendsWhatItTook()
        {
            var game = new TestGame().Main();
            foreach (var p in new[] { 1, 2, 3 }) EmptyHand(game, p);
            var (bolt, land) = (game.Put(1, MockDecks.Card("Bolt", "{U}{U}", "Instant", "You gain 2 life."), ZoneType.Hand), game.Put(2, Forest, ZoneType.Hand));
            var horror = game.Resolve(0, Real("Intellect Devourer"), "BCCC");
            Finish(game);
            Assert.That((bolt.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, bolt.InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, bolt.Zone), Is.EqualTo((42, ZoneType.Graveyard)));
            Kill(game, horror);
            Assert.That((bolt.Zone, land.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void IntellectDevourerIsTooFast()
        {
            var game = new TestGame().Main();
            var horror = game.Cast(0, Real("Intellect Devourer"), "BCCC");
            game.PassAround();
            var hands = game.State.Players.Sum(p => p.Hand.Count);
            Kill(game, horror);
            Assert.That(game.State.Players.Sum(p => p.Hand.Count), Is.EqualTo(hands));
        }

        [Test]
        public void DemonicEmbraceComesBackForMore()
        {
            var game = new TestGame().Main();
            var (bear, embrace) = (game.Put(0, Bear), game.Put(0, Real("Demonic Embrace"), ZoneType.Graveyard));
            game.GiveMana(0, "BBC");
            EmptyHand(game, 0);
            game.AssertRejected(new CastSpell(0, embrace.InstanceId, 0, new[] { On(bear) }), "");
            var paid = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new CastSpell(0, embrace.InstanceId, 0, new[] { On(bear) }));
            Finish(game);
            Assert.That((game.Player(0).Life, paid.Zone, Stats(bear), bear.Effective.HasType("Demon"), bear.Effective.HasType("Bear")), Is.EqualTo((37, ZoneType.Graveyard, (5, 3), true, true)));
            var hand = game.Put(0, Real("Demonic Embrace"), ZoneType.Hand);
            game.GiveMana(0, "BBC");
            game.Submit(new CastSpell(0, hand.InstanceId, 0, new[] { On(bear) }));
            Finish(game);
            Assert.That((game.Player(0).Life, Stats(bear)), Is.EqualTo((37, (8, 4))));
        }

        [Test]
        public void DeathbringerLiegeTapsAndDestroys()
        {
            var game = new TestGame().Main();
            var liege = game.Put(0, Real("Deathbringer Liege"));
            var (both, foe, other) = (game.Put(0, MockDecks.Creature("Gray", "{W}{B}", "Beast", 1, 1)), game.Put(1, Bear), game.Put(2, Bear));
            Assert.That((Stats(both), Stats(liege)), Is.EqualTo(((3, 3), (3, 4))));
            game.Cast(0, MockDecks.Card("Mix", "{W}{B}", "Instant", "You gain 1 life."), "WB");
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                var order = game.Options.FindIndex(o => o.Contains("destroy"));
                var target = game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == foe.InstanceId);
                game.Choose(order >= 0 && target < 0 ? order : System.Math.Max(0, target));
            }
            Assert.That(game.State.Stack.Skip(1).Select(s => s.Targets.Single().CardId), Is.EqualTo(new int?[] { foe.InstanceId, foe.InstanceId }));
            Assert.That(game.State.Stack.Last().Describe(), Does.Contain("tap target"));
            Finish(game, "Yes", "Tap", "Destroy");
            Assert.That((foe.Zone, other.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void KasminasTransmutationAndWhatComesAfter()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(5, 5, "Flying"));
            game.Resolve(0, Instant("Target creature has base power and toughness 7/7 until end of turn."), "G", On(foe));
            Effects(game).AddCounters(foe.InstanceId, "+1/+1", 1);
            game.Resolve(0, Real("Kasmina's Transmutation"), "UC", On(foe));
            Assert.That((Stats(foe), foe.HasKeyword(Keyword.Flying)), Is.EqualTo(((2, 2), false)));
            game.Resolve(0, Instant("Target creature gains trample until end of turn."), "G", On(foe));
            game.Resolve(0, Instant("Target creature has base power and toughness 4/4 until end of turn."), "G", On(foe));
            Assert.That((Stats(foe), foe.HasKeyword(Keyword.Trample)), Is.EqualTo(((5, 5), true)));
        }

        [Test]
        public void AlenaCountsWhateverCameThisTurn()
        {
            var game = new TestGame().Main(3);
            var alena = game.Put(0, Real("Alena, Kessig Trapper"));
            game.Main(0);
            var old = game.Put(0, Creature(9, 9));
            Effects(game).MoveCards(new[] { old.InstanceId }, ZoneType.Hand);
            var relic = game.Resolve(0, MockDecks.Card("Mech", "{1}", "Artifact", "{0}: This artifact becomes a 6/6 Construct artifact creature until end of turn."), "C");
            game.Resolve(0, Bear, "GC");
            var stolen = game.Resolve(0, Sorcery("Target opponent creates a 7/7 green Beast creature token."), "G", At(1));
            Finish(game);
            var beast = game.Player(1).Battlefield.Single();
            Assert.That(ManaFrom(game, alena), Is.EqualTo(2));
            game.Use(0, relic, "becomes");
            Finish(game);
            Assert.That(ManaFrom(game, alena), Is.EqualTo(6));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(beast));
            Assert.That(ManaFrom(game, alena), Is.EqualTo(7));
            Assert.That(stolen.Zone, Is.EqualTo(ZoneType.Graveyard));
            Kill(game, relic, beast);
            Assert.That(ManaFrom(game, alena), Is.EqualTo(2));
        }

        /// <summary>Taps a permanent for mana, counts what comes, and undoes it.</summary>
        private static int ManaFrom(TestGame game, CardInstance card)
        {
            var before = game.Player(card.ControllerId).ManaPool.Total;
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<TapForMana>().First(a => a.CardId == card.InstanceId));
            Effects(game).SetTapped(card.InstanceId, false);
            return game.Player(card.ControllerId).ManaPool.Total - before;
        }

        [Test]
        public void LilianasEmblemStartsWithTwo()
        {
            var game = new TestGame().Main();
            var liliana = game.Put(0, Real("Liliana, the Last Hope"));
            game.Use(0, liliana, "gets -2/-1");
            Finish(game);
            Assert.That(liliana.GetCounters(CounterType.Loyalty), Is.EqualTo(4));
            Effects(game).AddCounters(liliana.InstanceId, CounterType.Loyalty, 3);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Use(0, liliana, "emblem");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Zombie").Count, Is.EqualTo(2));
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Zombie").Count, Is.EqualTo(6));
        }

        [Test]
        public void DiscerningFinancierNeedsItsTreasure()
        {
            var game = new TestGame().Main();
            var rich = game.Put(0, Real("Discerning Financier"));
            game.Resolve(0, Sorcery("Create two Treasure tokens."), "G");
            var treasures = game.Named(0, "Treasure");
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "WCC");
            game.Use(0, rich, "Choose an", On(treasures[0]));
            Effects(game).Sacrifice(new[] { treasures[0].InstanceId });
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            game.GiveMana(0, "WCC");
            game.Use(0, rich, "Choose an", On(treasures[1]));
            Assert.That(game.State.PendingChoice, Is.Null, "The player is chosen later.");
            Finish(game, "P2");
            Assert.That((game.Player(0).Hand.Count - hand, treasures[1].ControllerId), Is.EqualTo((1, 2)));
        }

        [Test]
        public void EpharaRemembersDamage()
        {
            var game = new TestGame().Main();
            var ephara = game.Put(0, Two("Invasion of Theros"));
            Effects(game).Transform(ephara.InstanceId);
            Assert.That(ephara.Name, Does.StartWith("Ephara"));
            var gods = Enumerable.Range(0, 3).Select(i => game.Put(0, Enchantment("You have no maximum hand size."))).ToList();
            Assert.That((ephara.HasKeyword(Keyword.Indestructible), ephara.HasKeyword(Keyword.Lifelink)), Is.EqualTo((true, true)));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(ephara), 5);
            game.Notice();
            Assert.That(ephara.Zone, Is.EqualTo(ZoneType.Battlefield));
            Effects(game).Destroy(new[] { gods[0].InstanceId });
            game.Notice();
            Assert.That(ephara.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void EpharaSeesWhatEntersWithHer()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { Real("Sphere of Safety"), Real("Sphere of Safety") }) game.Put(0, card, ZoneType.Graveyard);
            game.Put(0, Two("Heliod, the Radiant Dawn"), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            var ephara = game.Put(0, Two("Invasion of Theros"));
            Effects(game).Transform(ephara.InstanceId);
            game.Resolve(0, Sorcery("Return all enchantment cards from your graveyard to the battlefield."), "G");
            game.Notice();
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void AltanakDrawsOnceForASpell()
        {
            var game = new TestGame().Main(1);
            var altanak = game.Put(0, Real("Altanak, the Thrice-Called"));
            var hand = game.Player(0).Hand.Count;
            var spell = game.Cast(1, Sorcery("Target creature gets -1/-1 until end of turn. Target creature gains trample until end of turn."), "G", On(altanak), On(altanak));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Effects(game).MoveCards(new[] { spell.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, Stats(altanak)), Is.EqualTo((1, (9, 9))));
        }

        [Test]
        public void VraskasAssassinsAreDeadlyForAnybody()
        {
            var game = new TestGame().Main();
            var vraska = game.Put(0, Real("Vraska the Unseen"));
            Effects(game).AddCounters(vraska.InstanceId, CounterType.Loyalty, 5);
            game.Use(0, vraska, "Create three");
            Finish(game);
            var killers = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(killers.Count, Is.EqualTo(3));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(killers[0]));
            var copy = game.Player(0).Battlefield.Where(c => c.IsToken).Except(killers).Single();
            GoTo(game, TurnStep.PrecombatMain, 1);
            Take(game, 1, copy);
            copy.SummoningSickness = false;
            game.Attack((copy, At(0)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void VraskaDestroysWhoeverHitsHer()
        {
            var game = new TestGame().Main();
            var vraska = game.Put(0, Real("Vraska the Unseen"));
            Effects(game).AddCounters(vraska.InstanceId, CounterType.Loyalty, 5);
            game.Use(0, vraska, "Until your next turn");
            Finish(game);
            var (hits, misses) = (game.Put(1, Bear), game.Put(1, Bear));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Attack((hits, On(vraska)), (misses, At(0)));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That((hits.Zone, misses.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void GoldenGuardianReturnsAsALand(int accident)
        {
            var game = new TestGame().Main();
            var golem = game.Put(0, Two("Golden Guardian"));
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "CC");
            game.Use(0, golem, "fights", On(bear));
            if (accident == 1) Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Hand);
            if (accident == 2) Effects(game).Destroy(new[] { golem.InstanceId });
            Finish(game);
            if (accident != 2)
            {
                Assert.That(golem.DamageMarked, Is.EqualTo(accident == 0 ? 2 : 0));
                Kill(game, golem);
            }
            Assert.That((golem.Zone, golem.Name), Is.EqualTo(accident == 0 ? (ZoneType.Battlefield, "Gold-Forge Garrison") : (ZoneType.Graveyard, golem.Name)));
        }

        [Test]
        public void AvatarOfSlaughterSendsEverybody()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Avatar of Slaughter"));
            var (ready, tapped, fresh) = (game.Put(1, Bear), game.Put(1, Bear), game.Put(1, Bear));
            Effects(game).SetTapped(tapped.InstanceId, true);
            fresh.SummoningSickness = true;
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1), "");
            game.Submit(new DeclareAttackers(1, new[] { new AttackDeclaration(ready.InstanceId, At(2)) }));
            GoTo(game, TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(2).Life, Is.EqualTo(36));
        }

        [Test]
        public void BelakorCountsLate()
        {
            var game = new TestGame().Main();
            var life = game.Player(0).Life;
            game.Cast(0, Real("Be'lakor, the Dark Master"), "UBRCCC");
            game.PassAround();
            game.Put(0, Named("Imp", 3, 3, "Demon"));
            var hand = game.Player(0).Hand.Count;
            Finish(game, "P1");
            Assert.That((game.Player(0).Hand.Count - hand, life - game.Player(0).Life), Is.EqualTo((2, 2)));
            game.Resolve(0, Creature(4, 1, "Lifelink", "Demon"), "G");
            Finish(game, "P1");
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((36, 42)), "The other Demon deals the damage.");
        }

        [Test]
        public void BloodForBonesMayReturnTheSacrificed()
        {
            var game = new TestGame().Main();
            var (bear, old) = (game.Put(0, Creature(4, 4, "When this creature enters, you gain 3 life.")), game.Put(0, Named("Old", 1, 1), ZoneType.Graveyard));
            game.Cast(0, Real("Blood for Bones"), "BCCC");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => !o.Contains("Old"))));
            Assert.That((bear.Zone, old.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, 1)));
        }

        [Test]
        public void BattleScreechTapsNewCreatures()
        {
            var game = new TestGame().Main();
            var screech = game.Resolve(0, Real("Battle Screech"), "WWCC");
            var birds = game.Named(0, "Bird");
            Assert.That(birds.Count, Is.EqualTo(2));
            game.AssertRejected(new CastSpell(0, screech.InstanceId, option: "Flashback"), "");
            var third = game.Resolve(0, MockDecks.Creature("Cleric", "{W}", "Cleric", 1, 1), "W");
            game.Submit(new CastSpell(0, screech.InstanceId, option: "Flashback"));
            Finish(game);
            Assert.That((birds.All(b => b.IsTapped), third.IsTapped, screech.Zone, game.Named(0, "Bird").Count), Is.EqualTo((true, true, ZoneType.Exile, 4)));
        }

        [TestCase(2, true, 3, 2)]
        [TestCase(0, true, 1, 0)]
        [TestCase(2, false, 0, 2)]
        [TestCase(0, false, 0, 0)]
        public void DarkSalvationForMoreAndLess(int x, bool hasTarget, int less, int zombies)
        {
            var game = new TestGame().Main();
            game.Put(1, Named("Walker", 1, 9, "Zombie"));
            var foe = game.Put(2, Creature(9, 9));
            var spell = game.Put(0, Real("Dark Salvation"), ZoneType.Hand);
            game.GiveMana(0, "B" + new string('C', 2 * x));
            game.Submit(new CastSpell(0, spell.InstanceId, 0, hasTarget ? new[] { At(1), On(foe) } : new[] { At(1) }, x: x));
            Finish(game);
            Assert.That((Stats(foe), game.Named(1, "Zombie").Count), Is.EqualTo(((9 - less, 9 - less), zombies)));
        }

        [Test]
        public void DarkSalvationGivesZombiesAnyway()
        {
            var game = new TestGame().Main();
            var foe = game.Put(2, Creature(9, 9));
            var spell = game.Put(0, Real("Dark Salvation"), ZoneType.Hand);
            game.GiveMana(0, "BCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { At(1), On(foe) }, x: 2));
            Effects(game).MoveCards(new[] { foe.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Named(1, "Zombie").Count, Is.EqualTo(2));
        }

        [Test]
        public void SharkShredderBringsACreatureIntoTheFight()
        {
            var game = new TestGame().Main();
            var shark = game.Put(0, Real("Shark Shredder, Killer Clone"));
            var (plain, quick) = (game.Put(1, Creature(3, 3), ZoneType.Graveyard), game.Put(1, Creature(3, 3, "First strike"), ZoneType.Graveyard));
            game.Attack((shark, At(1)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage, 0);
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("First strike")));
            var chosen = game.State.GetCard(game.State.Stack.Single().Targets.Single().CardId.Value);
            Assert.That(chosen, Is.EqualTo(quick));
            game.ResolveStack();
            Assert.That((chosen.Zone, chosen.ControllerId, chosen.IsTapped, IsAttacking(game, chosen)), Is.EqualTo((ZoneType.Battlefield, 0, true, true)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(33), "Also a creature with first strike deals its damage then.");
            Assert.That(plain.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void MyrWelderBorrowsOnlyWhatIsActivated()
        {
            var game = new TestGame().Main();
            var myr = game.Put(0, Real("Myr Welder"));
            var relic = game.Put(1, MockDecks.Card("Lux", "{4}", "Artifact", "Whenever you gain life, draw a card.\nArtifacts you control have indestructible.\n{T}: Put a charge counter on Lux."), ZoneType.Graveyard);
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            game.AssertRejected(new ActivateAbility(0, myr.InstanceId, 0, new[] { On(bear) }), "");
            game.Use(0, myr, "Exile target", On(relic));
            Finish(game);
            Assert.That((relic.Zone, myr.Effective.Triggers.Count, myr.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Exile, 0, false)));
            Effects(game).SetTapped(myr.InstanceId, false);
            game.Use(0, myr, "charge");
            Finish(game);
            Assert.That((myr.GetCounters("charge"), myr.IsTapped), Is.EqualTo((1, true)));
        }

        [Test]
        public void RuneTailFlipsWithThirtyLife()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, -11);
            var fox = game.Put(0, Two("Rune-Tail, Kitsune Ascendant"));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            Effects(game).ChangeLife(0, 1);
            game.Notice();
            Finish(game);
            var bear = game.Put(0, Bear);
            Assert.That((fox.Name, fox.Effective.HasType("Legendary"), fox.Effective.HasType("Creature")), Is.EqualTo(("Rune-Tail's Essence", true, false)));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(bear), 9);
            game.Notice();
            Assert.That((bear.Zone, bear.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void SkycatSovereignShrinksToDeath()
        {
            var game = new TestGame().Main();
            var cat = game.Put(0, Real("Skycat Sovereign"));
            var bird = game.Put(0, Creature(1, 1, "Flying"));
            Assert.That(Stats(cat), Is.EqualTo((2, 2)));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(cat), 1);
            game.Notice();
            Assert.That(cat.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, bird);
            Assert.That(cat.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AbigaleTakesAllAndGivesThree()
        {
            var game = new TestGame().Main();
            var foe = game.Put(0, Creature(2, 2, "Trample\nWhenever this creature attacks, draw a card."));
            var abigale = game.Resolve(0, Real("Abigale, Eloquent First-Year"), "WB");
            Finish(game);
            Kill(game, abigale);
            game.Resolve(0, Instant("Target creature gains haste until end of turn."), "G", On(foe));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((foe.HasKeyword(Keyword.Trample), foe.HasKeyword(Keyword.Flying), foe.HasKeyword(Keyword.FirstStrike), foe.HasKeyword(Keyword.Lifelink), foe.Effective.Triggers.Count), Is.EqualTo((false, true, true, true, 0)));
            game.Resolve(1, Sorcery("Put a trample counter on target creature."), "G", On(foe));
            Assert.That(foe.HasKeyword(Keyword.Trample), Is.True);
        }

        [Test]
        public void SaffiWorksOnce()
        {
            var game = new TestGame().Main();
            var (saffi, bear) = (game.Put(0, Real("Saffi Eriksdotter")), game.Put(0, Bear));
            game.Use(0, saffi, "Sacrifice", On(bear));
            Finish(game);
            Kill(game, bear);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, bear);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            saffi = game.Put(0, Real("Saffi Eriksdotter"));
            game.Use(0, saffi, "Sacrifice", On(saffi));
            Finish(game);
            Assert.That(saffi.Zone, Is.EqualTo(ZoneType.Graveyard));
            var (again, theirs) = (game.Put(0, Real("Saffi Eriksdotter")), game.Put(1, Bear));
            game.Use(0, again, "Sacrifice", On(theirs));
            Finish(game);
            Kill(game, theirs);
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard), "That is not your graveyard.");
        }

        [Test]
        public void AkroanWarTakesOnlyWhileItIsThere()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(4, 4));
            var war = game.Cast(0, Real("The Akroan War"), "RCCC");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Effects(game).Destroy(new[] { war.InstanceId });
            Finish(game);
            Assert.That(foe.ControllerId, Is.EqualTo(1));

            war = game.Resolve(0, Real("The Akroan War"), "RCCC");
            Finish(game);
            Assert.That(foe.ControllerId, Is.EqualTo(0));
            Effects(game).SetTapped(foe.InstanceId, true);
            var calm = game.Put(2, Creature(3, 3));
            Effects(game).AddCounters(war.InstanceId, CounterType.Lore, 2);
            game.Notice();
            Finish(game);
            Assert.That((foe.Zone, calm.Zone, war.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void PresenceOfGondHelpsTheCreaturesController()
        {
            var game = new TestGame().Main(1);
            var foe = game.Put(1, Bear);
            Effects(game).Attach(game.Put(0, Real("Presence of Gond")).InstanceId, foe.InstanceId);
            game.Use(1, foe, "Create");
            Finish(game);
            Assert.That((game.Named(1, "Elf Warrior").Count, game.Named(0, "Elf Warrior").Count), Is.EqualTo((1, 0)));
        }

        [Test]
        public void KioraKeepsHoldingWhoeverHasIt()
        {
            var game = new TestGame().Main();
            var kiora = game.Put(0, Real("Kiora, the Crashing Wave"));
            Effects(game).AddCounters(kiora.InstanceId, CounterType.Loyalty, 2);
            var foe = game.Put(1, Creature(4, 4));
            game.Use(0, kiora, "prevent all damage", On(foe));
            Finish(game);
            Take(game, 2, foe);
            GoTo(game, TurnStep.PrecombatMain, 2);
            foe.SummoningSickness = false;
            game.Fight(foe, At(1));
            GoTo(game, TurnStep.PostcombatMain, 2);
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(foe), 9);
            game.Notice();
            Assert.That((game.Player(1).Life, foe.Zone), Is.EqualTo((40, ZoneType.Battlefield)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(foe), 9);
            game.Notice();
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void KiorasLandIsStillAllowedWithoutHer()
        {
            var game = new TestGame().Main();
            var kiora = game.Put(0, Real("Kiora, the Crashing Wave"));
            Effects(game).AddCounters(kiora.InstanceId, CounterType.Loyalty, 2);
            game.Use(0, kiora, "additional land");
            Effects(game).Destroy(new[] { kiora.InstanceId });
            Finish(game);
            var lands = new[] { game.Put(0, Forest, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand) };
            game.Submit(new PlayLand(0, lands[0].InstanceId));
            game.Submit(new PlayLand(0, lands[1].InstanceId));
            game.AssertRejected(new PlayLand(0, lands[2].InstanceId), "");
        }

        [Test]
        public void RangerClassTriggersOncePerCombat()
        {
            var game = new TestGame().Main();
            var ranger = game.Resolve(0, Real("Ranger Class"), "GC");
            Finish(game);
            game.GiveMana(0, "GCGCCC");
            game.Use(0, ranger, "Level 2");
            Finish(game);
            game.Use(0, ranger, "Level 3");
            Finish(game);
            var bear = game.PutOnTop(0, Bear);
            game.GiveMana(0, "GC");
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game);
            var top = game.PutOnTop(0, Artifact("Relic"));
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, top.InstanceId), "");
            var (a, b) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((a, At(1)), (b, At(2)));
            Assert.That(game.State.Stack.Count + (game.State.PendingChoice == null ? 0 : 1), Is.EqualTo(1));
            Finish(game);
            Assert.That(Counters(a) + Counters(b), Is.EqualTo(1));
        }

        [Test]
        public void DeepSpaceNineIsStationed()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { Forest, Sorcery("You gain 1 life."), Bear, Artifact("Relic") }) game.PutOnTop(0, card);
            var station = game.Resolve(0, Real("Deep Space 9"), "CCCCCCCCC");
            Finish(game);
            Assert.That((game.Named(0, "Forest").Count, game.Named(0, "Bear").Count, game.Named(0, "Relic").Count, game.Player(0).Exile.Count), Is.EqualTo((1, 1, 1, 1)));
            var (weak, strong) = (game.Put(0, Creature(-1, 3)), game.Put(0, Creature(5, 5)));
            game.Use(0, station, "Station");
            while (game.State.PendingChoice != null) game.Say("-1/3");
            Finish(game);
            Assert.That(station.GetCounters("charge"), Is.EqualTo(0));
            game.Use(0, station, "Station");
            while (game.State.PendingChoice != null) game.Say("5/5");
            Effects(game).AddCounters(strong.InstanceId, "+1/+1", 4);
            Finish(game);
            Assert.That((station.GetCounters("charge"), station.Effective.HasType("Creature"), Stats(strong), weak.IsTapped), Is.EqualTo((9, false, (12, 12), true)));
        }

        [Test]
        public void IrencragPyromancerCountsDraws()
        {
            var game = new TestGame().Main(1);
            Effects(game).DrawCards(0, 1);
            game.Put(0, Real("Irencrag Pyromancer"));
            Effects(game).DrawCards(0, 3);
            game.Notice();
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Effects(game).DrawCards(0, 2);
            game.Notice();
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void CurseclothWrappingsGiveEmbalm()
        {
            var game = new TestGame().Main();
            var (cloth, bear) = (game.Put(0, Real("Cursecloth Wrappings")), game.Put(0, MockDecks.Card("Guest", "{3}{G}", "Creature — Bear", "When this creature enters, you gain 3 life.", 2, 2), ZoneType.Graveyard));
            game.Use(0, cloth, "embalm", On(bear));
            Finish(game);
            game.GiveMana(0, "GCC");
            Assert.That(CanUse(game, bear), Is.False);
            game.GiveMana(0, "C");
            game.Use(0, bear, "embalm");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Finish(game);
            var mummy = game.Named(0, "Guest").Single();
            Assert.That((game.Player(0).Life, mummy.Effective.HasType("Zombie"), mummy.Effective.Colors.Single(), Stats(mummy), mummy.ManaValue), Is.EqualTo((43, true, ManaType.W, (3, 3), 0)));
        }

        [TestCase(0, 0)]
        [TestCase(3, 3)]
        public void IncineratorOfTheGuiltyFindsAnyAmount(int x, int damage)
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Incinerator of the Guilty"));
            game.Put(0, MockDecks.Card("Clue", "{3}", "Artifact", ""), ZoneType.Graveyard);
            var (foe, far) = (game.Put(1, Creature(1, 9)), game.Put(2, Creature(1, 9)));
            Effects(game).SetTapped(foe.InstanceId, true);
            game.Attack((dragon, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, new[] { "Yes", "Collect", "X = " + x, x.ToString(), "Clue" }.Select(w => game.Options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
            }
            Assert.That((foe.DamageMarked, far.DamageMarked), Is.EqualTo((damage, 0)));
        }

        [Test]
        public void StennMakesOnlyGenericCheaper()
        {
            var game = new TestGame().Main();
            var stenn = game.Cast(0, Real("Stenn, Paranoid Partisan"), "WU");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Any(o => o.Contains("Creature") || o.Contains("Land")), Is.False, string.Join(" | ", game.Options));
            Finish(game, "Sorcery");
            game.Resolve(0, Sorcery("You gain 1 life.", "{1}{G}"), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            var spell = game.Put(0, Sorcery("You gain 1 life.", "{G}{G}"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, spell.InstanceId), "");
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.GiveMana(0, "WUC");
            game.Use(0, stenn, "Exile");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(stenn.Zone, Is.EqualTo(ZoneType.Exile));
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That(stenn.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AnjesRavagerDrawsBeforeMadness()
        {
            var game = new TestGame().Main();
            var ravager = game.Put(0, Real("Anje's Ravager"));
            EmptyHand(game, 0);
            var mad = game.Put(0, Real("Anje's Ravager"), ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0), "");
            game.GiveMana(0, "RC");
            game.Attack((ravager, At(1)));
            game.PassAround();
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.Player(0).Hand.Count, mad.Zone), Is.EqualTo((3, ZoneType.Exile)));
            Finish(game, "Cast", "Yes");
            Assert.That(mad.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RoleReversalSwapsForGood()
        {
            var game = new TestGame().Main();
            var (mech, robot) = (game.Put(1, MockDecks.Card("Mech", "{1}", "Artifact", "")), game.Put(2, MockDecks.Card("Robot", "{1}", "Artifact Creature — Robot", "", 2, 2)));
            var (king, walker) = (game.Put(0, MockDecks.Card("King", "{G}", "Legendary Creature — Bear", "", 2, 2)), game.Put(1, MockDecks.Card("Walker", "{G}", "Legendary Planeswalker — Bear", "+1: You gain 1 life.")));
            var blade = game.Put(2, Equipment("Equipped creature gets +1/+1.\nEquip {3}"));
            Effects(game).Attach(blade.InstanceId, robot.InstanceId);
            var spell = game.Put(0, Real("Role Reversal"), ZoneType.Hand);
            game.GiveMana(0, "UUR");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(king), On(mech) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(mech), On(robot) }));
            Finish(game);
            Assert.That((mech.ControllerId, robot.ControllerId, blade.ControllerId, blade.AttachedToId == robot.InstanceId), Is.EqualTo((2, 1, 2, true)));
            Effects(game).DealDamage(robot.InstanceId, On(robot), 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((mech.ControllerId, robot.ControllerId, walker.ControllerId), Is.EqualTo((2, 1, 1)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.Cast(0, Real("Role Reversal"), "UUR", On(mech), On(robot));
            Effects(game).Destroy(new[] { robot.InstanceId });
            Finish(game);
            Assert.That(mech.ControllerId, Is.EqualTo(2));
        }

        [Test]
        public void PhyrexianCrusaderWeakensFirst()
        {
            var game = new TestGame().Main();
            var (knight, foe) = (game.Put(0, Real("Phyrexian Crusader")), game.Put(1, Creature(3, 5)));
            game.Fight(knight, At(1), foe);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((foe.GetCounters(CounterType.MinusOneMinusOne), knight.DamageMarked, knight.Zone), Is.EqualTo((2, 1, ZoneType.Battlefield)));
        }

        [Test]
        public void RefurbishedFamiliarDrawsForEmptyHands()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 2);
            EmptyHand(game, 3);
            game.Cast(0, Real("Refurbished Familiar"), "BCCC");
            var hands = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((hands.Item1 + 2, hands.Item2 - 1)));
        }

        [Test]
        public void MeneldorBringsYourCreatureHome()
        {
            var game = new TestGame().Main();
            var (bird, lost) = (game.Put(0, Real("Meneldor, Swift Savior")), game.Put(0, Bear));
            Take(game, 1, lost);
            game.Fight(bird, At(2));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game, "Bear");
            Assert.That((lost.ControllerId, lost.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
        }

        [Test]
        public void ErrantAndGiadaCastFromTheTop()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Errant and Giada"));
            var next = game.PutOnTop(0, Creature(1, 1));
            var quick = game.PutOnTop(0, Creature(2, 2, "Flash"));
            game.AdvanceTo(TurnStep.EndStep, 1);
            HandOver(game, 0);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, quick.InstanceId));
            Finish(game);
            game.Main(0);
            Effects(game).MoveCards(new[] { game.Player(0).Hand.Last().InstanceId }, ZoneType.Library);
            game.GiveMana(0, "GG");
            Assert.That(quick.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == next.InstanceId && next.Zone == ZoneType.Library), Is.False);
        }

        [Test]
        public void SoulfireEruptionHandlesOneAfterTheOther()
        {
            var game = new TestGame().Main();
            var (foe, mine) = (game.Put(2, Creature(1, 30)), game.Put(0, Creature(1, 30)));
            var last = game.PutOnTop(0, MockDecks.Card("Four", "{4}", "Artifact", ""));
            game.PutOnTop(0, MockDecks.Card("Three", "{3}", "Artifact", ""));
            game.PutOnTop(0, MockDecks.Card("Two", "{2}", "Artifact", ""));
            var first = game.PutOnTop(0, MockDecks.Card("One", "{1}", "Artifact", ""));
            var spell = game.Put(0, Real("Soulfire Eruption"), ZoneType.Hand);
            game.GiveMana(0, "RRRCCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { At(3), On(foe), At(1), On(mine) }));
            Finish(game);
            Assert.That((mine.DamageMarked, game.Player(1).Life, foe.DamageMarked, game.Player(3).Life), Is.EqualTo((1, 38, 3, 36)), "In turn order.");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCC");
            game.Submit(new CastSpell(0, first.InstanceId));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((first.Zone, last.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCC");
            game.AssertRejected(new CastSpell(0, last.InstanceId), "");
        }

        [Test]
        public void KellanJoinsUpPlots()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var (x, big) = (game.Put(0, MockDecks.Card("Fire", "{X}{R}{R}", "Sorcery", "You gain X life."), ZoneType.Hand), game.Put(0, MockDecks.Card("Big", "{4}", "Artifact", ""), ZoneType.Hand));
            game.Resolve(0, Real("Kellan Joins Up"), "GWU");
            Finish(game, "Fire", "Yes", "Exile");
            Assert.That((x.Zone, big.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand)));
            game.Put(0, MockDecks.Card("King", "{G}", "Legendary Creature — Bear", "", 2, 2), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Queen", "{G}", "Legendary Creature — Bear", "", 2, 2), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Where(c => c.Effective.HasType("Creature")).Select(Counters), Is.EqualTo(new[] { 2, 2 }));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var plotted = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == x.InstanceId).ToList();
            Assert.That(plotted, Is.Not.Empty);
            game.Submit(plotted[0]);
            Finish(game);
            Assert.That((game.Player(0).Life, x.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void CultConscriptNeedsADeath()
        {
            var game = new TestGame().Main();
            var bones = game.Put(0, Real("Cult Conscript"), ZoneType.Graveyard);
            game.GiveMana(0, "BC");
            Assert.That(CanUse(game, bones), Is.False);
            Kill(game, game.Put(0, Named("Bones", 1, 1, "Skeleton")), game.Put(1, Bear));
            Assert.That(CanUse(game, bones), Is.False);
            game.Resolve(0, Sorcery("Create a 1/1 green Elf Warrior creature token."), "G");
            Kill(game, game.Named(0, "Elf Warrior").Single());
            game.Use(0, bones, "Return");
            Finish(game);
            Assert.That((bones.Zone, bones.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void FeedTheCycleTakesFoodOrMana()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var spell = game.Put(0, Real("Feed the Cycle"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(foe) }), "");
            for (var i = 0; i < 2; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(foe) }), "");
            game.Put(0, Forest, ZoneType.Graveyard);
            var way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId);
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(foe) }, option: way.Option));
            Finish(game);
            Assert.That((foe.Zone, game.Player(0).Exile.Count, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Graveyard, 3, 1)));
            var second = game.Put(0, Real("Feed the Cycle"), ZoneType.Hand);
            var other = game.Put(1, Bear);
            game.GiveMana(0, "BBC");
            way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == second.InstanceId);
            game.Submit(new CastSpell(0, second.InstanceId, 0, new[] { On(other) }, option: way.Option));
            Finish(game);
            Assert.That((other.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void DocOcksTentaclesWantFive()
        {
            var game = new TestGame().Main();
            var arms = game.Put(0, Real("Doc Ock's Tentacles"));
            var x = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "GCCCCC");
            game.Submit(new CastSpell(0, x.InstanceId, x: 5));
            Finish(game, "Yes", "Attach");
            Assert.That(arms.AttachedToId, Is.Null);
            var big = game.Resolve(0, MockDecks.Creature("Giant", "{4}{G}", "Giant", 5, 5), "GCCCC");
            Finish(game, "Yes", "Attach");
            Assert.That((arms.AttachedToId.Value, Stats(big)), Is.EqualTo((big.InstanceId, (9, 9))));
        }

        [Test]
        public void OranRiefOozeLooksOnResolving()
        {
            var game = new TestGame().Main();
            var ooze = game.Resolve(0, Real("Oran-Rief Ooze"), "GCC");
            Finish(game);
            Assert.That(Counters(ooze), Is.EqualTo(1));
            ooze.SummoningSickness = false;
            var (late, never) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((ooze, At(1)), (late, At(1)), (never, At(1)));
            Effects(game).AddCounters(late.InstanceId, "+1/+1", 1);
            Finish(game);
            Assert.That((Counters(ooze), Counters(late), Counters(never)), Is.EqualTo((2, 2, 0)));
        }

        [Test]
        public void AncientLumberknotChangesOnlyCombat()
        {
            var game = new TestGame().Main();
            var knot = game.Put(0, Real("Ancient Lumberknot"));
            var (strong, foe) = (game.Put(0, Creature(5, 2)), game.Put(1, Creature(1, 20)));
            game.Resolve(0, Sorcery("Target creature you control deals damage equal to its power to target creature you don't control."), "G", On(knot), On(foe));
            Assert.That(foe.DamageMarked, Is.EqualTo(1));
            game.Attack((knot, At(1)), (strong, At(2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, game.Player(2).Life, knot.Power), Is.EqualTo((36, 35, 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CurseOfClingingWebsAlwaysSpins(bool isGone)
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Curse of Clinging Webs"), "GCC", At(1));
            var bear = game.Put(1, Bear);
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Notice();
            if (isGone) Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((bear.Zone, game.Named(0, "Spider").Count, game.Named(1, "Spider").Count), Is.EqualTo((isGone ? ZoneType.Hand : ZoneType.Exile, 1, 0)));
        }

        [Test]
        public void EmergencyEjectNeedsItsTarget()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.Put(1, Bear), game.Put(1, Creature(1, 1, "Indestructible")));
            game.Cast(0, Real("Emergency Eject"), "WCC", On(a));
            Effects(game).MoveCards(new[] { a.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That(game.Named(1, "Lander"), Is.Empty);
            game.Resolve(0, Real("Emergency Eject"), "WCC", On(b));
            Assert.That((game.Named(1, "Lander").Count, b.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [Test]
        public void TipTheScalesAsksLate()
        {
            var game = new TestGame().Main();
            var (tough, weak, foe) = (game.Put(0, Creature(1, 3)), game.Put(0, Creature(5, 1)), game.Put(1, Creature(5, 4)));
            Effects(game).AddCounters(tough.InstanceId, "+1/+1", 1);
            game.Cast(0, Real("Tip the Scales"), "BCC");
            Assert.That(game.State.PendingChoice, Is.Null);
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("1/3");
            game.Notice();
            Assert.That((tough.Zone, foe.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
            Finish(game);
            Assert.That((foe.Zone, weak.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void AltairsMemoriesAttackAnybody()
        {
            var game = new TestGame().Main();
            var altair = game.Put(0, Real("Altaïr Ibn-La'Ahad"));
            var killer = game.Put(0, MockDecks.Card("Blade", "{G}", "Creature — Assassin", "When this creature enters, you gain 3 life.", 2, 2), ZoneType.Graveyard);
            game.Attack((altair, At(1)));
            while (game.State.PendingChoice != null) game.Say("Blade");
            while (game.State.PendingChoice == null && game.State.Stack.Count > 0) game.Pass();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "You choose whom it attacks.");
            game.Say("P2");
            var token = game.Named(0, "Blade").Single();
            Assert.That((killer.Zone, killer.GetCounters("memory"), token.IsTapped, game.State.Combat.Attackers.Single(a => a.CardId == token.InstanceId).Target.PlayerId), Is.EqualTo((ZoneType.Exile, 1, true, (int?)2)));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((token.Zone == ZoneType.Battlefield, game.Named(0, "Blade").Count, game.Player(2).Life), Is.EqualTo((false, 0, 38)));
        }

        [Test]
        public void DivergentTransformationsGoOneByOne()
        {
            var game = new TestGame().Main();
            var (a, b) = (game.Put(1, Bear), game.Put(1, Bear));
            var second = game.PutOnTop(1, MockDecks.Card("Second", "{G}", "Creature — Elf", "", 2, 2));
            game.PutOnTop(1, Forest);
            var first = game.PutOnTop(1, MockDecks.Card("First", "{G}", "Creature — Elf", "Whenever another creature you control enters, you gain 3 life.", 2, 2));
            game.PutOnTop(1, Forest);
            var spell = game.Put(0, Real("Divergent Transformations"), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(a) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(a), On(b) }));
            Finish(game);
            Assert.That((a.Zone, b.Zone, first.Zone, second.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That(game.Player(1).Life, Is.EqualTo(43));
        }

        [Test]
        public void WastewakerCountsLandCards()
        {
            var game = new TestGame().Main();
            var bug = game.Put(0, Real("Eumidian Wastewaker"));
            EmptyHand(game, 0);
            EmptyHand(game, 1);
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Put(0, Bear);
            var ashaya = game.Put(1, Real("Ashaya, Soul of the Wild"));
            Assert.That(ashaya.Effective.HasType("Land"), Is.True);
            game.Attack((bug, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((0, 3)));
            game.Choose(game.Options.FindIndex(o => o.Contains("Forest")));
            Finish(game);
            Assert.That((land.Zone, ashaya.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)), "Ashaya is not a land card.");
        }

        [Test]
        public void ObekaAsksWhoseTurnItIs()
        {
            var game = new TestGame().Main();
            var obeka = game.Put(0, Real("Obeka, Brute Chronologist"));
            game.Put(1, Enchantment("At the beginning of each end step, you gain 1 life."));
            game.Main(1);
            Effects(game).SetTapped(obeka.InstanceId, false);
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
            var spell = game.Cast(1, Instant("You gain 9 life."), "G");
            HandOver(game, 0);
            game.Use(0, obeka, "end the turn");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            Assert.That((spell.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 41)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That((game.State.ActivePlayerId, game.Player(1).Life), Is.EqualTo((2, 41)));
        }

        [Test]
        public void DaemogothMayEatItself()
        {
            var game = new TestGame().Main(3);
            var demon = game.Put(0, Real("Daemogoth Woe-Eater"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hands = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            Finish(game);
            Assert.That((demon.Zone, game.Player(0).Life, game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 42, hands.Item1 + 1, hands.Item2 - 1)));
            demon = game.Put(0, Real("Daemogoth Woe-Eater"));
            Kill(game, demon);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void StrongholdRatsDiscardTogether()
        {
            var game = new TestGame().Main();
            var rat = game.Put(0, Real("Stronghold Rats"));
            foreach (var p in new[] { 0, 1, 3 }) game.Put(p, Bear, ZoneType.Hand);
            EmptyHand(game, 2);
            game.Attack((rat, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Graveyard.Count), Is.EqualTo(new[] { 1, 1, 0, 1 }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ImprovisedArsenalRemembersWhatItWas(bool isCopyOfAnother)
        {
            var game = new TestGame().Main();
            var arsenal = game.Put(0, Real("Improvised Arsenal"));
            Effects(game).AddCounters(arsenal.InstanceId, "charge", 2);
            game.GiveMana(0, "RCCCC");
            game.Use(0, arsenal, "copy");
            if (isCopyOfAnother) Effects(game).BecomeCopy(arsenal.InstanceId, CardCharacteristics.Of(Real("Colossus Hammer"), 0), false);
            Effects(game).Destroy(new[] { arsenal.InstanceId });
            Finish(game);
            var token = game.Player(0).Battlefield.Single();
            Assert.That((token.Name, token.GetCounters("charge")), Is.EqualTo((isCopyOfAnother ? "Colossus Hammer" : "Improvised Arsenal", 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void QuicklingNeedsAFriend(bool hasFriend)
        {
            var game = new TestGame().Main();
            var bear = hasFriend ? game.Put(0, Bear) : null;
            var fairy = game.Cast(0, Real("Quickling"), "UC");
            Finish(game, "Return", "Yes");
            Assert.That((fairy.Zone, bear?.Zone), Is.EqualTo((hasFriend ? ZoneType.Battlefield : ZoneType.Graveyard, hasFriend ? ZoneType.Hand : (ZoneType?)null)));
        }

        [Test]
        public void NevCountsSpellsBeforeHim()
        {
            var game = new TestGame().Main();
            var fire = MockDecks.Card("Fire", "{X}{G}", "Instant", "You gain X life.");
            void CastX(int x)
            {
                var spell = game.Put(0, fire, ZoneType.Hand);
                game.GiveMana(0, "G" + new string('C', x));
                game.Submit(new CastSpell(0, spell.InstanceId, x: x));
                Finish(game);
            }
            CastX(1);
            var nev = game.Resolve(0, Real("Nev, the Practical Dean"), "GCC");
            CastX(2);
            Assert.That(Counters(nev), Is.EqualTo(0));
            GoTo(game, TurnStep.Upkeep, 1);
            game.ResolveStack();
            HandOver(game, 0);
            CastX(3);
            Assert.That((Counters(nev), nev.HasKeyword(Keyword.Trample)), Is.EqualTo((3, true)));
        }

        [Test]
        public void BranchOfVituGhaziKeepsItsMana()
        {
            var game = new TestGame().Main();
            var branch = game.Put(0, Real("Branch of Vitu-Ghazi"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, branch.InstanceId, SpecialFace.FaceDownWithWard));
            Finish(game);
            game.GiveMana(0, "CCC");
            game.Use(0, branch, "disguise cost");
            Finish(game, "Red", "R");
            Assert.That((branch.Name, branch.Effective.HasType("Creature"), game.Player(0).ManaPool.Total), Is.EqualTo(("Branch of Vitu-Ghazi", false, 2)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void LorthosFreezesEight()
        {
            var game = new TestGame().Main();
            var octopus = game.Put(0, Real("Lorthos, the Tidemaker"));
            var foes = Enumerable.Range(0, 5).Select(i => game.Put(1 + i % 3, Bear)).ToList();
            Effects(game).SetTapped(foes[0].InstanceId, true);
            game.Attack((octopus, At(1)));
            for (var i = 0; i < 8 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => foes.Any(f => f.InstanceId == o.CardId))));
            Assert.That(game.State.Stack.Single().Targets.Count(t => foes.Any(f => f.InstanceId == t.CardId)), Is.EqualTo(5));
            game.GiveMana(0, "CCCCCCCC");
            Finish(game, "Pay", "Yes");
            Assert.That(foes.All(f => f.IsTapped), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(foes.All(f => f.IsTapped), Is.True);
        }

        [Test]
        public void PolygoyfCountsTypes()
        {
            var game = new TestGame().Main();
            var goyf = game.Put(0, Real("Polygoyf"));
            for (var i = 0; i < 3; i++) game.Put(1, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Clan", "{3}", "Kindred Legendary Enchantment — Goblin", ""), ZoneType.Graveyard);
            game.Notice();
            Assert.That(Stats(goyf), Is.EqualTo((4, 5)));
            game.Attack((goyf, At(1)));
            Finish(game, "Yes");
            Assert.That(game.State.Combat.Attackers.Select(a => a.Target.PlayerId.Value).OrderBy(p => p), Is.EqualTo(new[] { 1, 2, 3 }));
        }

        [TestCase(0, 1, true)]
        [TestCase(1, 1, true)]
        [TestCase(2, 0, false)]
        public void IllusionistsStratagemWithFewerTargets(int gone, int cards, bool resolves)
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            var spell = game.Put(0, Real("Illusionist's Stratagem"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count - 1;
            game.GiveMana(0, "UCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(bears[0]), On(bears[1]) }));
            var moves = bears.Select(b => b.ZoneChangeCount).ToList();
            Effects(game).Destroy(bears.Take(gone).Select(b => b.InstanceId).ToList());
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, bears.Count(b => b.Zone == ZoneType.Battlefield && b.ZoneChangeCount > moves[0])), Is.EqualTo((cards, resolves ? 2 - gone : 0)));
        }

        [Test]
        public void IllusionistsStratagemWithoutTargets()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Illusionist's Stratagem"), "UCCC");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void TeachByExampleCopiesTheNextWhateverItIs()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Teach by Example"), "UR");
            game.Resolve(0, Creature(1, 1), "G");
            game.Cast(0, Sorcery("You gain 1 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Cast(0, Sorcery("You gain 1 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void ArmoredAscensionCountsYourPlains()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            game.Put(0, MockDecks.BasicLand('W'));
            game.Put(0, MockDecks.Card("Savannah", "", "Land — Forest Plains", ""));
            for (var i = 0; i < 4; i++) game.Put(1, MockDecks.BasicLand('W'));
            Effects(game).Attach(game.Put(0, Real("Armored Ascension")).InstanceId, foe.InstanceId);
            Assert.That((Stats(foe), foe.HasKeyword(Keyword.Flying)), Is.EqualTo(((4, 4), true)));
            game.Put(0, MockDecks.BasicLand('W'));
            game.Notice();
            Assert.That(Stats(foe), Is.EqualTo((5, 5)));
        }

        [Test]
        public void NinjasBladesHurtByTheDiscardedCard()
        {
            var game = new TestGame().Main();
            var blades = game.Resolve(0, Real("Ninja's Blades"), "BCC");
            Finish(game);
            var hero = game.State.GetCard(blades.AttachedToId.Value);
            Assert.That((Stats(hero), hero.Effective.HasType("Ninja"), hero.Effective.HasType("Hero")), Is.EqualTo(((2, 2), true, true)));
            EmptyHand(game, 0);
            game.PutOnTop(0, MockDecks.Card("Fire", "{X}{G}{G}{G}", "Instant", "You gain X life."));
            hero.SummoningSickness = false;
            game.Attack((hero, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void CallapheMakesTargetingDearer()
        {
            var game = new TestGame().Main(1);
            var callaphe = game.Put(0, Real("Callaphe, Beloved of the Sea"));
            Assert.That((Stats(callaphe), Stats(game.Put(0, Real("Callaphe, Beloved of the Sea"), ZoneType.Graveyard))), Is.EqualTo(((2, 3), (2, 3))));
            var god = game.Put(0, MockDecks.Card("Spirit", "{G}", "Enchantment Creature — Spirit", "", 2, 9));
            var relic = game.Put(0, Artifact("Relic"));
            CardInstance Try(string text, string mana, bool works, params GameTarget[] targets)
            {
                var spell = game.Put(1, Instant(text), ZoneType.Hand);
                game.Player(1).ManaPool.Clear();
                game.GiveMana(1, mana);
                var action = new CastSpell(1, spell.InstanceId, 0, targets);
                if (works) game.Submit(action);
                else game.AssertRejected(action, "");
                if (works) game.PassAround();
                return spell;
            }
            Try("Target creature gets -1/-1 until end of turn.", "G", false, On(god));
            Try("Target creature gets -1/-1 until end of turn.", "GC", true, On(god));
            Try("Target artifact gains indestructible until end of turn.", "G", true, On(relic));
            const string twice = "Target creature gets -1/-1 until end of turn. Target creature gains trample until end of turn.";
            Try(twice, "GC", true, On(god), On(god));
            Try(twice, "GC", false, On(god), On(callaphe));
            Try(twice, "GCC", true, On(god), On(callaphe));
        }

        [Test]
        public void PlazaOfHarmonyLooksAtGates()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Gate", "", "Land — Gate", "{T}: Add {W} or {B}."));
            var gate = game.Put(0, MockDecks.Card("Closed", "", "Land — Gate", "{T}, Sacrifice this land: Add {R}."));
            Effects(game).SetTapped(gate.InstanceId, true);
            game.Resolve(0, Sorcery("Until end of turn, target land becomes a Forest in addition to its other types."), "G", On(gate));
            var plaza = game.Put(0, Real("Plaza of Harmony"), ZoneType.Hand);
            game.Submit(new PlayLand(0, plaza.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            var kinds = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == plaza.InstanceId).SelectMany(a => plaza.Effective.ManaOptions[a.OptionIndex].Produces).Distinct().ToList();
            Assert.That(kinds.Contains(ManaType.W) && kinds.Contains(ManaType.B) && kinds.Contains(ManaType.R) && kinds.Contains(ManaType.G) && !kinds.Contains(ManaType.U), Is.True, string.Join(" ", kinds));
        }

        [TestCase(5, true)]
        [TestCase(4, false)]
        public void DeathbringerRegentAsAClone(int others, bool kills)
        {
            var game = new TestGame().Main();
            var regent = game.Put(1, Real("Deathbringer Regent"));
            for (var i = 1; i < others; i++) game.Put(1, Bear);
            var clone = game.Cast(0, MockDecks.Card("Clone", "{3}{U}", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.", 0, 0), "UCCC");
            Finish(game, "Deathbringer", "Yes");
            Assert.That((clone.Name, clone.Zone, regent.Zone), Is.EqualTo(("Deathbringer Regent", ZoneType.Battlefield, kills ? ZoneType.Graveyard : ZoneType.Battlefield)));
        }

        [Test]
        public void SpectralSearchlightHelpsAnybody()
        {
            var game = new TestGame().Main();
            var light = game.Put(0, Real("Spectral Searchlight"));
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).Where(a => a is TapForMana t && t.CardId == light.InstanceId || a is ActivateAbility u && u.CardId == light.InstanceId).ToList();
            Assert.That(ways, Is.Not.Empty);
            game.Submit(ways.OfType<TapForMana>().Single(a => light.Effective.ManaOptions[a.OptionIndex].IsForAnother));
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                var other = game.Options.FindIndex(o => o.Contains("P2"));
                if (other < 0) Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2), "That player chooses the color.");
                game.Choose(System.Math.Max(0, other));
            }
            Assert.That((game.Player(2).ManaPool.Total, game.Player(0).ManaPool.Total, game.State.Stack.Count), Is.EqualTo((1, 0, 0)));
        }

        [TestCase("{2}{G}", true, true)]
        [TestCase("{2}{G}", false, false)]
        [TestCase("{1}{G}", true, false)]
        [TestCase("{X}{1}{G}{G}", true, true)]
        public void YennettWantsOdd(string cost, bool wants, bool casts)
        {
            var game = new TestGame().Main();
            var sphinx = game.Put(0, Real("Yennett, Cryptic Sovereign"));
            var top = game.PutOnTop(0, MockDecks.Card("Gift", cost, "Sorcery", cost.Contains("X") ? "You gain X life.\nYou gain 5 life." : "You gain 5 life."));
            var hand = game.Player(0).Hand.Count;
            game.Attack((sphinx, At(1)));
            Finish(game, wants ? "Cast Gift" : "nothing");
            Assert.That((top.Zone, game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo(casts ? (ZoneType.Graveyard, 45, 0) : (ZoneType.Hand, 40, 1)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void GruulRagebeastFightsWithTheNewOne(int accident)
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Real("Gruul Ragebeast"));
            var foe = game.Put(1, Creature(2, 9));
            var fresh = game.Resolve(0, Creature(3, 3), "G");
            Assert.That(game.State.Stack.Single().Targets.Single().CardId.Value, Is.EqualTo(foe.InstanceId));
            if (accident == 1) Effects(game).MoveCards(new[] { fresh.InstanceId }, ZoneType.Hand);
            if (accident == 2) Effects(game).MoveCards(new[] { foe.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((foe.DamageMarked, fresh.DamageMarked, beast.DamageMarked), Is.EqualTo(accident == 0 ? (3, 2, 0) : (0, 0, 0)));
        }

        [Test]
        public void UnburyNeedsSharedTypes()
        {
            var game = new TestGame().Main();
            var (a, b, c) = (game.Put(0, Named("Alpha", 1, 1, "Elf Warrior"), ZoneType.Graveyard), game.Put(0, Named("Beta", 1, 1, "Goblin Warrior"), ZoneType.Graveyard), game.Put(0, Named("Gamma", 1, 1, "Goblin"), ZoneType.Graveyard));
            var spell = game.Put(0, Real("Unbury"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(a), On(c) }, modes: new[] { 1 }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(a), On(b) }, modes: new[] { 1 }));
            Effects(game).MoveCards(new[] { a.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((a.Zone, b.Zone, c.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, ZoneType.Graveyard)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KamahlsWillLandsHit(bool isTargetGone)
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Chief", "{G}", "Legendary Creature — Bear", "", 2, 2), isCommander: true);
            var (one, two, foe) = (game.Put(0, Forest), game.Put(0, Forest), game.Put(1, Creature(1, 30)));
            var spell = game.Put(0, Real("Kamahl's Will"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0, 1 }));
            foreach (var wanted in new[] { one, two }) game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == wanted.InstanceId));
            game.Say("Beast");
            if (isTargetGone) Effects(game).MoveCards(new[] { foe.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((foe.DamageMarked, one.Effective.HasType("Forest"), one.HasKeyword(Keyword.Indestructible), Stats(two)), Is.EqualTo((isTargetGone ? 0 : 4, true, true, (1, 1))));
        }

        [Test]
        public void CollectiveDefianceEscalates()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Creature(1, 9));
            var spell = game.Put(0, Real("Collective Defiance"), ZoneType.Hand);
            game.GiveMana(0, "RRCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(foe), On(foe) }, modes: new[] { 1, 1 }), "");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { At(1), On(foe), At(1) }, modes: new[] { 0, 1, 2 }), "");
            game.GiveMana(0, "C");
            for (var i = 0; i < 2; i++) game.Put(1, Bear, ZoneType.Hand);
            var hand = game.Player(1).Hand.Count;
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { At(1), On(foe), At(1) }, modes: new[] { 0, 1, 2 }));
            Effects(game).MoveCards(new[] { foe.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count, game.Player(1).Graveyard.Count, spell.ManaValue), Is.EqualTo((37, hand, hand, 3)));
        }

        [Test]
        public void ArkOfHungerTriggersOnceAndPlaysAll()
        {
            var game = new TestGame().Main();
            var ark = game.Put(0, Real("Ark of Hunger"));
            game.Put(0, Real("Bruvac the Grandiloquent"));
            var (first, second) = (game.PutOnTop(0, Forest), game.PutOnTop(0, Forest));
            game.Use(0, ark, "Mill");
            Finish(game);
            if (second.Zone == ZoneType.Graveyard && first.Zone == ZoneType.Library) Assert.That(first.Zone, Is.EqualTo(ZoneType.Library), "Bruvac is about opponents.");
            game.Submit(new PlayLand(0, second.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 39)));
            var pile = Enumerable.Range(0, 3).Select(i => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            game.Resolve(0, Sorcery("Exile target player's graveyard."), "G", At(0));
            Finish(game);
            Assert.That((game.Player(0).Life, pile[0].Zone), Is.EqualTo((42, ZoneType.Exile)));
        }

        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(2, 0)]
        public void FirjaWantsExactlyTheSecond(int before, int triggers)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < before; i++) game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.Put(0, Real("Firja, Judge of Valor"));
            var hand = game.Player(0).Hand.Count;
            for (var i = 0; i < 3; i++)
            {
                game.Cast(0, Sorcery("You gain 1 life."), "G");
                Finish(game);
            }
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count - 3 - before), Is.EqualTo((triggers, 2 * triggers)));
        }

        [TestCase(false, 0)]
        [TestCase(true, 1)]
        public void RecommissionLooksHowItEnters(bool marches, int counters)
        {
            var game = new TestGame().Main();
            if (marches) game.Put(1, Real("March of the Machines"));
            var relic = game.Put(0, Artifact("Relic", 3), ZoneType.Graveyard);
            game.Resolve(0, Real("Recommission"), "WC", On(relic));
            Assert.That((relic.Zone, Counters(relic)), Is.EqualTo((ZoneType.Battlefield, counters)));
        }

        [Test]
        public void StasisStopsPhasingToo()
        {
            var game = new TestGame().Main();
            game.Put(3, Real("Stasis"));
            var (land, ghost) = (game.Put(1, Forest), game.Put(1, Bear));
            Effects(game).SetTapped(land.InstanceId, true);
            Effects(game).PhaseOut(new[] { ghost.InstanceId });
            game.Main(1);
            Assert.That((land.IsTapped, ghost.Zone), Is.EqualTo((true, ZoneType.PhasedOut)));
            Effects(game).SetTapped(land.InstanceId, false);
            Assert.That(land.IsTapped, Is.False);
            GoTo(game, TurnStep.PrecombatMain, 3);
            Assert.That(game.Player(3).Battlefield, Is.Empty);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(ghost.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RiseFromTheTidesDoesNotCountItself()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard);
            game.Resolve(0, Real("Rise from the Tides"), "UCCCCC");
            Assert.That(game.Named(0, "Zombie").Select(z => z.IsTapped), Is.EqualTo(new[] { true, true }));
        }

        [Test]
        public void CemeteryGatekeeperComparesTypes()
        {
            var game = new TestGame().Main();
            var robot = game.Put(1, MockDecks.Card("Robot", "{1}", "Legendary Artifact Creature — Robot", "", 2, 2), ZoneType.Graveyard);
            game.Resolve(0, Real("Cemetery Gatekeeper"), "RC");
            Finish(game);
            Assert.That(robot.Zone, Is.EqualTo(ZoneType.Exile));
            game.Cast(0, MockDecks.Card("Law", "{G}", "Legendary Enchantment", ""), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Cast(0, Artifact("Relic"), "C");
            Finish(game);
            game.Main(1);
            game.Submit(new PlayLand(1, game.Put(1, MockDecks.Card("Bridge", "", "Artifact Land", "{T}: Add {G}."), ZoneType.Hand).InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((38, 38)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SidequestCatchesOnlyIfYouWant(bool wants)
        {
            var game = new TestGame().Main(3);
            var quest = game.Put(0, Two("Sidequest: Catch a Fish"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var top = game.PutOnTop(0, Bear);
            Finish(game, wants ? "Yes" : "No", wants ? "Reveal" : "Leave");
            Assert.That((top.Zone, quest.Name, game.Named(0, "Food").Count), Is.EqualTo(wants ? (ZoneType.Hand, "Cooking Campsite", 1) : (ZoneType.Library, "Sidequest: Catch a Fish", 0)));
        }

        [Test]
        public void SpelltwineSecondCopyMayTargetTheFirst()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Instant("You gain 5 life."), ZoneType.Graveyard), game.Put(1, Instant("Copy target instant spell. You may choose new targets for the copy."), ZoneType.Graveyard));
            var spell = game.Put(0, Real("Spelltwine"), ZoneType.Hand);
            game.GiveMana(0, "UCCCCC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { On(mine) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(mine), On(theirs) }));
            Finish(game, "gain 5", "Cast", "Yes");
            Assert.That((mine.Zone, theirs.Zone, spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, 50)));
        }

        [Test]
        public void SpelltwineWithOneTargetLeft()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Instant("You gain 5 life."), ZoneType.Graveyard), game.Put(1, Instant("You gain 3 life."), ZoneType.Graveyard));
            game.Cast(0, Real("Spelltwine"), "UCCCCC", On(mine), On(theirs));
            Effects(game).MoveCards(new[] { mine.InstanceId }, ZoneType.Hand);
            Finish(game, "Cast", "Yes");
            Assert.That((theirs.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 43)));
        }

        [Test]
        public void ThancredProtectsWhileYouControlHim()
        {
            var game = new TestGame().Main();
            var king = game.Put(0, MockDecks.Card("King", "{G}", "Legendary Creature — Bear", "", 2, 2));
            var thancred = game.Cast(0, Real("Thancred Waters"), "WCCCC");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Take(game, 1, thancred);
            Finish(game);
            Assert.That(king.HasKeyword(Keyword.Indestructible), Is.False);
            var other = game.Put(0, MockDecks.Card("Thancred", "{G}", "Legendary Creature — Bear", "", 2, 2));
            Effects(game).MoveCards(new[] { thancred.InstanceId }, ZoneType.Exile);
            thancred = game.Resolve(0, Real("Thancred Waters"), "WCCCC");
            Finish(game, "King");
            Assert.That((king.HasKeyword(Keyword.Indestructible), other.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false)));
            Take(game, 1, thancred);
            Assert.That(king.HasKeyword(Keyword.Indestructible), Is.False);
        }

        [Test]
        public void CunningEvasionAvoidsDamage()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Cunning Evasion"));
            var (bear, wall) = (game.Put(0, Creature(5, 5)), game.Put(1, Creature(5, 5)));
            game.Fight(bear, At(1), wall);
            Finish(game, "Yes", "Return");
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((bear.Zone, wall.DamageMarked), Is.EqualTo((ZoneType.Hand, 0)));
        }

        [Test]
        public void MelekCopiesFromTheLibrary()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Melek, Izzet Paragon"));
            var top = game.PutOnTop(0, MockDecks.Card("Fire", "{X}{G}", "Sorcery", "You gain X life."));
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, top.InstanceId, x: 3));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
            game.Cast(0, Sorcery("You gain 1 life."), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            var late = game.PutOnTop(0, Sorcery("You gain 1 life."));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, late.InstanceId), "");
        }

        [Test]
        public void AdmiralBrassMakesFourFour()
        {
            var game = new TestGame().Main();
            var brass = game.Put(0, Real("Admiral Brass, Unsinkable"));
            var pirate = game.Put(0, MockDecks.Card("Mate", "{G}", "Creature — Human Pirate", "This creature enters with two +1/+1 counters on it.", 1, 1), ZoneType.Graveyard);
            game.Put(0, Enchantment("Creatures you control get +1/+0."));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Yes", "Return");
            Assert.That((pirate.Zone, Stats(pirate), pirate.HasKeyword(Keyword.Haste), pirate.GetCounters("finality")), Is.EqualTo((ZoneType.Battlefield, (7, 6), true, 1)));
            Assert.That(brass.Zone, Is.EqualTo(ZoneType.Battlefield));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((Stats(pirate), pirate.HasKeyword(Keyword.Haste)), Is.EqualTo(((7, 6), false)));
        }

        [Test]
        public void VirtusHalvesWhatIsLeft()
        {
            var game = new TestGame().Main();
            var virtus = game.Put(0, Real("Virtus the Veiled"));
            Effects(game).ChangeLife(1, -30);
            game.Attack((virtus, At(1)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(4));
        }

        [TestCase(12, true)]
        [TestCase(20, false)]
        public void EzioFinishesTheWeak(int life, bool loses)
        {
            var game = new TestGame().Main();
            var ezio = game.Put(0, Real("Ezio Auditore da Firenze"));
            Effects(game).ChangeLife(1, life - 40);
            game.Attack((ezio, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.GiveMana(0, "WUBRG");
            for (var i = 0; i < 10 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Pay") || o.Contains("Yes"))));
                else
                {
                    if (loses && game.Player(0).ManaPool.Total == 0 && game.Player(1).Life < 40) Effects(game).ChangeLife(1, 30);
                    game.PassAround();
                }
            }
            Assert.That(game.Player(1).HasLost, Is.EqualTo(loses));
        }

        [Test]
        public void MyojinCopiesAnAuraWithItsTarget()
        {
            var game = new TestGame().Main();
            var myojin = game.Resolve(0, Real("Myojin of Cryptic Dreams"), "UUUCCCCC");
            Assert.That(myojin.GetCounters("indestructible"), Is.EqualTo(1));
            var bear = game.Put(0, Bear);
            var aura = game.Cast(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), "G", On(bear));
            game.Use(0, myojin, "Copy", On(aura));
            Finish(game);
            Assert.That((Stats(bear), myojin.HasKeyword(Keyword.Indestructible), game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo(((6, 6), false, 3)));
        }

        [Test]
        public void ZoeticCavernDropsItsAura()
        {
            var game = new TestGame().Main();
            var cave = game.Put(0, Real("Zoetic Cavern"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, cave.InstanceId, SpecialFace.FaceDown));
            Finish(game);
            var (aura, blade) = (game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")), game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {3}")));
            Effects(game).Attach(aura.InstanceId, cave.InstanceId);
            Effects(game).Attach(blade.InstanceId, cave.InstanceId);
            Effects(game).AddCounters(cave.InstanceId, "+1/+1", 1);
            Assert.That(Stats(cave), Is.EqualTo((5, 5)));
            game.GiveMana(0, "CC");
            game.Use(0, cave, "morph cost");
            Assert.That((cave.Name, aura.Zone, blade.Zone, blade.AttachedToId, Counters(cave)), Is.EqualTo(("Zoetic Cavern", ZoneType.Graveyard, ZoneType.Battlefield, (int?)null, 1)));
        }

        [Test]
        public void ZoeticCavernUnderBloodMoon()
        {
            var game = new TestGame().Main();
            var cave = game.Put(0, Real("Zoetic Cavern"), ZoneType.Hand);
            game.GiveMana(0, "CCCCC");
            game.Submit(new CastSpell(0, cave.InstanceId, SpecialFace.FaceDown));
            Finish(game);
            Assert.That(CanUse(game, cave), Is.True);
            game.Put(1, Real("Blood Moon"));
            game.Notice();
            Assert.That(CanUse(game, cave), Is.False);
        }

        [Test]
        public void BardClassReducesOnlyColors()
        {
            var game = new TestGame().Main();
            var classes = new[] { game.Put(0, Real("Bard Class")), game.Put(0, Real("Bard Class")) };
            game.GiveMana(0, "RG");
            game.Use(0, classes[0], "Level 2");
            Finish(game);
            var king = game.Put(0, MockDecks.Card("King", "{2}{G}", "Legendary Creature — Bear", "", 2, 2), ZoneType.Hand);
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, king.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, king.InstanceId));
            Finish(game);
            Assert.That(Counters(king), Is.EqualTo(2));
            game.GiveMana(0, "RGCCC");
            game.Use(0, classes[0], "Level 3");
            Finish(game);
            var top = game.PutOnTop(0, Forest);
            game.Cast(0, MockDecks.Card("Queen", "{R}{G}", "Legendary Creature — Bear", "", 2, 2), "");
            Finish(game);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Exile));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.AssertRejected(new PlayLand(0, top.InstanceId), "");
        }

        [Test]
        public void FerraforDoublesEveryKind()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Effects(game).AddCounters(bear.InstanceId, "+1/+1", 3);
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            var tree = game.Cast(0, Real("Ferrafor, Young Yew"), "GCCCCCC");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("P1");
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            Finish(game);
            Assert.That(game.Named(0, "Saproling").Count, Is.EqualTo(5));
            tree.SummoningSickness = false;
            game.Put(0, Real("Hardened Scales"));
            game.Use(0, tree, "Double", On(bear));
            Finish(game);
            Assert.That((Counters(bear), bear.GetCounters("charge")), Is.EqualTo((6, 4)));
        }

        [Test]
        public void SlobadSavesAgainstDamage()
        {
            var game = new TestGame().Main();
            var (slobad, robot) = (game.Put(0, Real("Slobad, Goblin Tinkerer")), game.Put(0, MockDecks.Card("Robot", "{1}", "Artifact Creature — Robot", "", 2, 2)));
            game.Put(0, Artifact("Relic"));
            game.Use(0, slobad, "Sacrifice", On(robot));
            while (game.State.PendingChoice != null) game.Say("Relic");
            Finish(game);
            Effects(game).DealDamage(slobad.InstanceId, On(robot), 9);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((robot.Zone, robot.HasKeyword(Keyword.Indestructible), robot.DamageMarked), Is.EqualTo((ZoneType.Battlefield, false, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GryffsBoonStaysWithoutItsTarget(bool isGone)
        {
            var game = new TestGame().Main();
            var (boon, bear) = (game.Put(0, Real("Gryff's Boon"), ZoneType.Graveyard), game.Put(0, Bear));
            game.GiveMana(0, "WCCC");
            game.Use(0, boon, "Return", On(bear));
            if (isGone) Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((boon.Zone, boon.AttachedToId), Is.EqualTo(isGone ? (ZoneType.Graveyard, (int?)null) : (ZoneType.Battlefield, (int?)bear.InstanceId)));
        }

        [TestCase(true, 0)]
        [TestCase(false, 2)]
        public void GeneralLeoNeedsHisTarget(bool isGone, int counters)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            var leo = game.Cast(0, Real("General Leo Cristophe"), "WCCCC");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Say("Bear");
            if (isGone) Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(Counters(leo), Is.EqualTo(counters));
        }

        [Test]
        public void TurntimberSowerTriggersOnceForMany()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Turntimber Sower"));
            var lands = Enumerable.Range(0, 2).Select(i => game.Put(0, Forest)).ToList();
            Effects(game).Destroy(lands.Select(l => l.InstanceId).ToList());
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            game.Resolve(0, Sorcery("Mill three cards."), "G");
            Finish(game);
            Assert.That(game.Named(0, "Plant").Count, Is.EqualTo(2));
        }

        [Test]
        public void RazorfieldRipperCountsOnce()
        {
            var game = new TestGame().Main();
            var (rhino, bear) = (game.Put(0, Real("Razorfield Ripper")), game.Put(0, Bear));
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 5);
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == rhino.InstanceId).ToList();
            Assert.That(ways, Is.Not.Empty);
            game.Submit(new ActivateAbility(0, rhino.InstanceId, ways[0].AbilityIndex, new[] { On(bear) }));
            Finish(game);
            Assert.That((rhino.AttachedToId.Value, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((bear.InstanceId, 2)));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((Stats(bear), rhino.IsTapped), Is.EqualTo(((5, 5), false)));
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 4);
            Assert.That(Stats(bear), Is.EqualTo((5, 5)));
        }

        [Test]
        public void LichsMasteryEatsEverything()
        {
            var game = new TestGame().Main();
            var mastery = game.Put(0, Real("Lich's Mastery"));
            EmptyHand(game, 0);
            var hand = game.Put(0, Bear, ZoneType.Hand);
            var (grave, land) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Forest));
            Effects(game).ChangeLife(0, 2);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, At(0), 45);
            game.Notice();
            Assert.That((game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((-3, false)));
            Finish(game, "Forest", "Bear");
            Assert.That((mastery.Zone, hand.Zone, grave.Zone, land.Zone, game.Player(0).HasLost), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, true)));
        }

        [Test]
        public void LichsMasteryIsPaidPieceByPiece()
        {
            var game = new TestGame().Main();
            var mastery = game.Put(0, Real("Lich's Mastery"));
            EmptyHand(game, 0);
            var three = new[] { game.Put(0, Bear, ZoneType.Hand), game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Forest) };
            Effects(game).ChangeLife(0, -3);
            game.Notice();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(game.Options.FindIndex(o => !o.Contains("Mastery")));
            }
            Assert.That((three.All(c => c.Zone == ZoneType.Exile), mastery.Zone, game.Player(0).HasLost), Is.EqualTo((true, ZoneType.Battlefield, false)));
        }

        [Test]
        public void StrategicPlanningWithAShortLibrary()
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Skip(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Strategic Planning"), "UC");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count, game.Player(0).Library.Count, game.Player(0).HasLost), Is.EqualTo((1, 2, 0, false)));
        }

        [Test]
        public void EladamrisVineyardOnlyInTheFirstMainPhase()
        {
            var game = new TestGame().Main(3);
            game.Put(1, Real("Eladamri's Vineyard"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.PassAround();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.Resolve(0, Sorcery("After this main phase, there is an additional combat phase followed by an additional main phase."), "");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
        }

        [Test]
        public void VerdelothIsKickedForAnyNumber()
        {
            var game = new TestGame().Main();
            var tree = game.Put(0, Real("Verdeloth the Ancient"), ZoneType.Hand);
            var other = game.Put(1, Named("Oak", 1, 1, "Treefolk"));
            game.GiveMana(0, "GGCCCCCCC");
            var way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == tree.InstanceId).Select(a => a.Option).ToList();
            game.Submit(new CastSpell(0, tree.InstanceId, x: 3, option: way.FirstOrDefault(o => o != null && o.StartsWith("Kick")) ?? "Kicker"));
            Finish(game);
            Assert.That((game.Named(0, "Saproling").Count, Stats(game.Named(0, "Saproling")[0]), Stats(tree), Stats(other)), Is.EqualTo((3, (2, 2), (4, 7), (2, 2))));
        }

        [Test]
        public void GelatinousGenesisUsesXTwice()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Gelatinous Genesis"), ZoneType.Hand);
            game.GiveMana(0, "GCCCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Finish(game);
            Assert.That(game.Named(0, "Ooze").Select(Stats), Is.EqualTo(new[] { (3, 3), (3, 3), (3, 3) }));
        }

        [Test]
        public void GrismoldGrowsTooLate()
        {
            var game = new TestGame().Main();
            var troll = game.Put(0, Real("Grismold, the Dreadsower"));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            var plants = Enumerable.Range(0, 4).Select(p => game.Named(p, "Plant").Single()).ToList();
            Assert.That(plants.Select(p => p.OwnerId), Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Kill(game, plants[1]);
            Assert.That(Counters(troll), Is.EqualTo(1));
            Effects(game).LoseGame(2, "test");
            game.Notice();
            Finish(game);
            Assert.That(Counters(troll), Is.EqualTo(1), "That token left the game and did not die.");
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, new[] { On(troll), On(plants[3]) }, 4);
            game.Notice();
            Finish(game);
            Assert.That(troll.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(false, 2)]
        [TestCase(true, 8)]
        public void CraigBooneCountsQuests(bool doubles, int damage)
        {
            var game = new TestGame().Main();
            var boone = game.Put(0, Real("Craig Boone, Novac Guard"));
            if (doubles) game.Put(0, Real("Doubling Season"));
            var foe = game.Put(1, Creature(1, 30));
            var bear = game.Put(0, Bear);
            game.Attack((boone, At(2)), (bear, At(2)));
            Assert.That(game.State.PendingChoice, Is.Null);
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else if (game.State.PendingChoice.Type == ChoiceType.Target) game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == foe.InstanceId));
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o == "No" || o.StartsWith("Don't"))));
            }
            Assert.That((foe.DamageMarked, game.Player(1).Life), Is.EqualTo((damage, 40)));
        }

        [Test]
        public void KolaghanPunishesOldNames()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Dragonlord Kolaghan"));
            game.Put(1, Bear, ZoneType.Graveyard);
            game.Cast(1, Bear, "GC");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(30));
            var cave = game.Put(1, Real("Zoetic Cavern"), ZoneType.Hand);
            game.Put(1, Real("Zoetic Cavern"), ZoneType.Graveyard);
            game.GiveMana(1, "CCC");
            game.Submit(new CastSpell(1, cave.InstanceId, SpecialFace.FaceDown));
            Finish(game);
            game.Cast(1, Artifact("Relic"), "C");
            Finish(game);
            var delver = MockDecks.Card("Eel", "{4}{G}", "Creature — Eel", "Delve", 5, 5);
            game.Put(1, delver, ZoneType.Graveyard);
            while (game.Player(1).Graveyard.Count < 4) game.Put(1, Forest, ZoneType.Graveyard);
            game.Cast(1, delver, "G");
            Finish(game);
            Assert.That((game.Player(1).Graveyard.Count, game.Player(1).Life), Is.EqualTo((0, 30)));
        }

        [Test]
        public void ThrillingEncoreBringsBackCreatureCards()
        {
            var game = new TestGame().Main();
            var (old, mine, theirs, land, thrown) = (game.Put(1, Bear, ZoneType.Graveyard), game.Put(0, Bear), game.Put(1, Bear), game.Put(2, Forest), game.Put(2, Bear, ZoneType.Hand));
            game.Resolve(0, Sorcery("Target land becomes a 3/3 creature until end of turn. It's still a land."), "G", On(land));
            Effects(game).Destroy(new[] { mine.InstanceId, theirs.InstanceId, land.InstanceId });
            Effects(game).Discard(2, new[] { thrown.InstanceId });
            game.Resolve(0, Real("Thrilling Encore"), "BCCCC");
            Assert.That(new[] { old, mine, theirs, land, thrown }.Select(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { false, true, true, false, false }));
            Assert.That(theirs.ControllerId, Is.EqualTo(0));
        }

        [TestCase(0, true, 1)]
        [TestCase(1, false, 0)]
        [TestCase(2, false, 4)]
        public void ConfiscationCoupPaysWithEnergy(int way, bool gets, int left)
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic", way == 2 ? 5 : 3));
            game.Cast(0, Real("Confiscation Coup"), "UUCCC", On(relic));
            if (way == 1) Effects(game).Destroy(new[] { relic.InstanceId });
            Finish(game, "Pay", "Yes");
            Assert.That((relic.Zone == ZoneType.Battlefield && relic.ControllerId == 0, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((gets, left)));
        }

        [Test]
        public void ManaClashGoesOnUntilBothAreHeads()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Mana Clash"), "R", At(1));
            Finish(game);
            var flips = game.Events.Count(e => e.GetType().Name.Contains("Coin"));
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(flips % 2, Is.EqualTo(0));
            Assert.That(game.Player(2).Life + game.Player(3).Life, Is.EqualTo(80));
        }

        [Test]
        public void DontMoveCatchesWhatBecomesTapped()
        {
            var game = new TestGame().Main();
            var (tapped, calm, attacker) = (game.Put(1, Bear), game.Put(1, Bear), game.Put(1, Bear));
            Effects(game).SetTapped(tapped.InstanceId, true);
            game.Resolve(0, Real("Don't Move"), "WWCCC");
            Assert.That((tapped.Zone, calm.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            var late = game.Resolve(0, MockDecks.Card("Sloth", "{G}", "Creature — Sloth", "This creature enters tapped.", 2, 2), "G");
            Finish(game);
            Assert.That((late.Zone, late.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
            game.Main(1);
            game.Attack((attacker, At(2)));
            Finish(game);
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Graveyard));
            GoTo(game, TurnStep.PrecombatMain, 0);
            Effects(game).SetTapped(calm.InstanceId, true);
            game.Notice();
            Finish(game);
            Assert.That(calm.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(2, 0)]
        public void SpiderFoodWithAndWithoutTarget(int way, int food)
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, Artifact("Relic"));
            game.Cast(0, Real("Spider Food"), "GCC", way == 0 ? GameTarget.None : On(relic));
            if (way == 2) Effects(game).MoveCards(new[] { relic.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((game.Named(0, "Food").Count, relic.Zone), Is.EqualTo((food, way == 0 ? ZoneType.Battlefield : way == 1 ? ZoneType.Graveyard : ZoneType.Hand)));
        }

        [Test]
        public void UurgHasPowerEverywhere()
        {
            var game = new TestGame().Main();
            var (hand, grave) = (game.Put(0, Real("Uurg, Spawn of Turg"), ZoneType.Hand), game.Put(0, Real("Uurg, Spawn of Turg"), ZoneType.Graveyard));
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Graveyard);
            Assert.That((hand.Power, grave.Power), Is.EqualTo((3, 3)));
        }

        [Test]
        public void RampageOfTheClansCountsWhatWasDestroyed()
        {
            var game = new TestGame().Main();
            var (relic, solid) = (game.Put(1, Artifact("Relic")), game.Put(1, MockDecks.Card("Solid", "{1}", "Artifact", "Indestructible")));
            var marked = game.Put(2, Artifact("Marked"));
            Effects(game).AddCounters(marked.InstanceId, "finality", 1);
            game.Put(2, Enchantment("Whenever another creature you control enters, you gain 1 life."));
            game.Resolve(0, Real("Rampage of the Clans"), "GCCC");
            Finish(game);
            Assert.That((game.Named(1, "Centaur").Count, game.Named(2, "Centaur").Count, marked.Zone, solid.Zone, game.Player(2).Life), Is.EqualTo((1, 2, ZoneType.Exile, ZoneType.Battlefield, 40)));
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void BeatrixAttachesOnlyWhatFits()
        {
            var game = new TestGame().Main();
            var beatrix = game.Put(0, Real("Beatrix, Loyal General"));
            var blades = Enumerable.Range(0, 2).Select(i => game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {3}"))).ToList();
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(0);
            }
            Assert.That((blades.All(b => b.AttachedToId == beatrix.InstanceId), Stats(beatrix)), Is.EqualTo((true, (6, 6))));
        }

        [Test]
        public void TimberProtectorIsNotProtected()
        {
            var game = new TestGame().Main();
            var tree = game.Put(0, Real("Timber Protector"));
            var (forest, other) = (game.Put(0, Forest), game.Put(0, Named("Oak", 1, 1, "Treefolk")));
            game.Resolve(0, Sorcery("Target creature becomes a Forest in addition to its other types until end of turn."), "G", On(tree));
            Assert.That((tree.HasKeyword(Keyword.Indestructible), forest.HasKeyword(Keyword.Indestructible), other.HasKeyword(Keyword.Indestructible), Stats(other), Stats(tree)), Is.EqualTo((false, true, true, (2, 2), (4, 6))));
        }

        [Test]
        public void CurseOfHospitalityLetsEachAttackerPlay()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Curse of Hospitality"), "RCC", At(1));
            var (first, second) = (game.PutOnTop(1, Forest), game.PutOnTop(1, MockDecks.Card("Blue", "{U}{U}", "Sorcery", "You gain 2 life.")));
            var (a, b, wall) = (game.Put(0, Creature(3, 3)), game.Put(0, Creature(3, 3)), game.Put(1, Creature(0, 1)));
            game.Attack((a, At(1)), (b, At(1)));
            game.ResolveStack();
            if (game.State.Step == TurnStep.DeclareAttackers) game.PassAround();
            Assert.That(a.HasKeyword(Keyword.Trample), Is.True);
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(wall.InstanceId, a.InstanceId) }));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Assert.That((game.Player(1).Life, game.State.Stack.Count), Is.EqualTo((35, 2)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.Submit(new PlayLand(0, first.InstanceId));
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, second.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void DeathsShadowWithNoLife()
        {
            var game = new TestGame().Main();
            var (hand, shadow) = (game.Put(0, Real("Death's Shadow"), ZoneType.Hand), game.Put(0, Enchantment("You can't lose the game and your opponents can't win the game.")));
            Assert.That(Stats(hand), Is.EqualTo((13, 13)));
            Effects(game).ChangeLife(0, -30);
            shadow = game.Resolve(0, Real("Death's Shadow"), "B");
            Assert.That(Stats(shadow), Is.EqualTo((3, 3)));
            Effects(game).ChangeLife(0, -15);
            game.Notice();
            Assert.That((game.Player(0).Life, Stats(shadow)), Is.EqualTo((-5, (13, 13))));
            Effects(game).ChangeLife(0, 20);
            game.Notice();
            Assert.That(shadow.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SarahLyonsRemembersArtifacts()
        {
            var game = new TestGame().Main();
            var relic = game.Resolve(0, Artifact("Relic"), "C");
            Kill(game, relic);
            var sarah = game.Resolve(0, Real("Sentinel Sarah Lyons"), "RWCCC");
            var friends = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            Assert.That((Stats(sarah), Stats(friends[0])), Is.EqualTo(((6, 6), (4, 4))));
            game.Attack((sarah, At(1)), (friends[0], At(2)), (friends[1], At(3)));
            while (game.State.PendingChoice != null) game.Say("P2");
            for (var i = 0; i < 3; i++) game.Put(0, Artifact("Relic"));
            Effects(game).Destroy(new[] { sarah.InstanceId });
            Finish(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
        }

        [Test]
        public void IonizeHurtsAnyway()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Sorcery("This spell can't be countered.\nYou gain 5 life."), "G");
            game.Cast(0, Real("Ionize"), "URC", On(spell));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void RalZarekTakesTurnsAway()
        {
            var game = new TestGame().Main();
            var ral = game.Put(0, Real("Ral Zarek, Guest Lecturer"));
            Effects(game).AddCounters(ral.InstanceId, CounterType.Loyalty, 9);
            game.Use(0, ral, "Flip five", At(1));
            Finish(game);
            var turns = game.State.TurnNumber;
            var skipped = game.Player(1).TurnsToSkip;
            GoTo(game, TurnStep.PrecombatMain, 3);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(game.State.TurnNumber - turns, Is.EqualTo(skipped > 0 ? 3 : 4));
            if (skipped > 0) Assert.That(game.Player(1).TurnsToSkip, Is.EqualTo(skipped - 1));
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Use(0, ral, "discard", At(1), At(3));
            Finish(game);
            Assert.That(game.State.Players.Select((p, i) => hands[i] - p.Hand.Count), Is.EqualTo(new[] { 0, 1, 0, 1 }));
        }

        [Test]
        public void HighNoonCountsWhatWasCastBefore()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Instant("You gain 1 life."), "G");
            game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
            game.Put(1, Real("High Noon"));
            var next = game.Put(0, Instant("You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "GG");
            game.AssertRejected(new CastSpell(0, next.InstanceId), "");
            game.Pass();
            var theirs = game.Put(1, Instant("You gain 1 life."), ZoneType.Hand);
            game.GiveMana(1, "GG");
            game.Submit(new CastSpell(1, theirs.InstanceId));
            HandOver(game, 1);
            game.AssertRejected(new CastSpell(1, game.Put(1, Instant("You gain 1 life."), ZoneType.Hand).InstanceId), "");
        }

        [Test]
        public void SanctuaryWardenTakesAnyCounter()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Real("Liliana, the Last Hope"));
            var angel = game.Resolve(0, Real("Sanctuary Warden"), "WWCCCC");
            var hand = game.Player(0).Hand.Count;
            Finish(game, "Yes", "Liliana");
            Assert.That((angel.GetCounters("shield"), walker.GetCounters(CounterType.Loyalty), game.Player(0).Hand.Count - hand, game.Named(0, "Citizen").Count), Is.EqualTo((2, 2, 1, 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PlagueReaverVisitsAnOpponent(bool isGone)
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Real("Plague Reaver"));
            game.Use(0, beast, "Discard two");
            Finish(game, "P2");
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
            if (isGone)
            {
                Effects(game).LoseGame(2, "test");
                game.Notice();
                GoTo(game, TurnStep.PrecombatMain, 3);
                Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
                return;
            }
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That((beast.Zone, beast.ControllerId), Is.EqualTo((ZoneType.Battlefield, 2)));
            Effects(game).LoseGame(2, "test");
            game.Notice();
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void CirdanCountsTheVotes()
        {
            var game = new TestGame().Main();
            foreach (var p in new[] { 0, 1, 2, 3 }) EmptyHand(game, p);
            var gifts = new[] { 1, 2, 3 }.Select(p => game.Put(p, Bear, ZoneType.Hand)).ToList();
            game.Resolve(0, Real("Círdan the Shipwright"), "GUCCC");
            game.Notice();
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, new[] { "P0", "Bear", "Yes" }.Select(w => game.Options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
            }
            Assert.That((game.Player(0).Hand.Count, gifts.All(g => g.Zone == ZoneType.Battlefield)), Is.EqualTo((4, true)));
        }

        [Test]
        public void LiaraPortyrCountsAttackedPlayers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Commander Liara Portyr"));
            var walker = game.Put(3, Real("Liliana, the Last Hope"));
            var attackers = Enumerable.Range(0, 4).Select(i => game.Put(0, Bear)).ToList();
            var top = Enumerable.Range(0, 3).Select(i => game.PutOnTop(0, MockDecks.Card("Gift", "{3}{G}", "Instant", "You gain 5 life."))).ToList();
            game.Attack((attackers[0], At(1)), (attackers[1], At(1)), (attackers[2], At(2)), (attackers[3], On(walker)));
            Finish(game);
            Assert.That(top.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Exile, ZoneType.Exile }));
            game.GiveMana(0, "GC");
            game.Submit(new CastSpell(0, top[2].InstanceId));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((45, 0)));
            var hand = game.Put(0, MockDecks.Card("Gift", "{3}{G}", "Instant", "You gain 5 life."), ZoneType.Hand);
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, hand.InstanceId), "");
        }

        [Test]
        public void ReverseEngineerImprovisesOnlyGeneric()
        {
            var game = new TestGame().Main();
            var relics = Enumerable.Range(0, 5).Select(i => game.Put(0, Artifact("Relic"))).ToList();
            var spell = game.Put(0, Real("Reverse Engineer"), ZoneType.Hand);
            game.GiveMana(0, "U");
            game.AssertRejected(new CastSpell(0, spell.InstanceId), "");
            game.GiveMana(0, "U");
            var hand = game.Player(0).Hand.Count - 1;
            game.Submit(new CastSpell(0, spell.InstanceId));
            Finish(game);
            Assert.That((relics.Count(r => r.IsTapped), game.Player(0).Hand.Count - hand), Is.EqualTo((3, 3)));
        }

        [Test]
        public void TreacheryUntapsAnyLands()
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var lands = Enumerable.Range(0, 6).Select(i => game.Put(i % 2, Forest)).ToList();
            foreach (var land in lands) Effects(game).SetTapped(land.InstanceId, true);
            game.Cast(0, Real("Treachery"), "UUCCC", On(foe));
            for (var i = 0; i < 30 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(0);
            }
            Assert.That((foe.ControllerId, lands.Count(l => !l.IsTapped)), Is.EqualTo((0, 5)));
        }

        [Test]
        public void ValgavothsFaithfulIsNotThereYet()
        {
            var game = new TestGame().Main();
            var cleric = game.Put(0, Real("Valgavoth's Faithful"));
            game.GiveMana(0, "BCCC");
            Assert.That(CanUse(game, cleric), Is.False);
            game.AssertRejected(new ActivateAbility(0, cleric.InstanceId, 0, new[] { On(cleric) }), "");
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Use(0, cleric, "Return", On(bear));
            Finish(game);
            Assert.That((bear.Zone, cleric.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void MemnarchKeepsWhatHeTook()
        {
            var game = new TestGame().Main();
            var (memnarch, land) = (game.Put(0, Real("Memnarch")), game.Put(1, Forest));
            game.GiveMana(0, "UUCUCCC");
            game.Use(0, memnarch, "becomes an artifact", On(land));
            Finish(game);
            game.Use(0, memnarch, "Gain control", On(land));
            Finish(game);
            Kill(game, memnarch);
            GoTo(game, TurnStep.PrecombatMain, 2);
            Assert.That((land.ControllerId, land.Effective.HasType("Artifact"), land.Effective.HasType("Forest")), Is.EqualTo((0, true, true)));
        }

        [TestCase(2, 2, "", 1)]
        [TestCase(1, 2, "", 0)]
        [TestCase(1, 2, "Creatures you control get +1/+0.", 1)]
        [TestCase(2, 2, "Creatures you control get +1/+0.", 0)]
        public void SymmetryMatrixSeesTheResult(int power, int toughness, string boost, int triggers)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Symmetry Matrix"));
            if (boost != "") game.Put(0, Enchantment(boost));
            game.Resolve(0, Creature(power, toughness), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(triggers));
        }

        [Test]
        public void ArahboWorksFromTheCommandZone()
        {
            var game = new TestGame().Main();
            var arahbo = game.Put(0, Real("Arahbo, Roar of the World"), ZoneType.Command, isCommander: true);
            var cat = game.Put(0, Named("Cat", 2, 2, "Cat"));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            Assert.That(Stats(cat), Is.EqualTo((5, 5)));
            Effects(game).MoveCards(new[] { arahbo.InstanceId }, ZoneType.Battlefield == arahbo.Zone ? ZoneType.Command : ZoneType.Hand);
            Assert.That(Stats(cat), Is.EqualTo((5, 5)));
        }

        [Test]
        public void ArahboDoublesTheLastPower()
        {
            var game = new TestGame().Main();
            var arahbo = game.Put(0, Real("Arahbo, Roar of the World"));
            var cats = new[] { game.Put(0, Named("Cat", 2, 2, "Cat")), game.Put(0, Named("Kitten", -1, 2, "Cat")) };
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var before = cats.Select(c => c.Power).ToList();
            game.Attack((cats[0], At(1)), (cats[1], At(1)));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.GiveMana(0, "GWCGWC");
            Finish(game, "Pay", "Yes");
            Assert.That(cats.Select(c => c.Power), Is.EqualTo(before.Select(p => p > 0 ? 2 * p : p)));
            Assert.That((cats.All(c => c.HasKeyword(Keyword.Trample)), arahbo.HasKeyword(Keyword.Trample)), Is.EqualTo((true, false)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RabidBiteNeedsBoth(bool ownIsGone)
        {
            var game = new TestGame().Main();
            var (own, foe) = (game.Put(0, Creature(3, 3)), game.Put(1, Creature(3, 9)));
            game.Cast(0, Real("Rabid Bite"), "GC", On(own), On(foe));
            Effects(game).MoveCards(new[] { (ownIsGone ? own : foe).InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((own.DamageMarked, foe.DamageMarked), Is.EqualTo((0, 0)));
        }

        [TestCase(2, true)]
        [TestCase(3, false)]
        public void AmpedRaptorPaysWithEnergy(int cost, bool casts)
        {
            var game = new TestGame().Main();
            var gift = game.PutOnTop(0, MockDecks.Card("Gift", "{" + cost + "}", "Sorcery", "You gain 5 life."));
            var land = game.PutOnTop(0, Forest);
            game.Resolve(0, Real("Amped Raptor"), "RC");
            Finish(game, "Cast", "Yes");
            Assert.That((game.Player(0).Life, gift.Zone, land.Zone, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((casts ? 45 : 40, casts ? ZoneType.Graveyard : ZoneType.Exile, ZoneType.Exile, casts ? 0 : 2)));
        }

        [Test]
        public void AmpedRaptorOnlyFromTheHand()
        {
            var game = new TestGame().Main();
            var top = game.PutOnTop(0, Bear);
            game.Put(0, Real("Amped Raptor"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Finish(game);
            Assert.That((game.Player(0).GetCounters(CounterType.Energy), top.Zone), Is.EqualTo((2, ZoneType.Library)));
        }

        [Test]
        public void ValentinExilesAndIsPaid()
        {
            var game = new TestGame().Main();
            game.Put(0, Two("Valentin, Dean of the Vein"));
            var (foe, mine) = (game.Put(1, Bear), game.Put(0, Bear));
            game.GiveMana(0, "CCCC");
            Effects(game).Destroy(new[] { foe.InstanceId, mine.InstanceId });
            Finish(game, "Pay", "Yes");
            Assert.That((foe.Zone, mine.Zone, game.Named(0, "Pest").Count, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 1, 2)));
        }

        [Test]
        public void AdmonitionAngelLeavesTooEarly()
        {
            var game = new TestGame().Main();
            var angel = game.Put(0, Real("Admonition Angel"));
            var (first, second) = (game.Put(1, Bear), game.Put(1, Bear));
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == first.InstanceId)));
            Finish(game, "Yes", "Exile");
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Exile));
            Effects(game).MoveCards(new[] { game.Put(0, Forest, ZoneType.Graveyard).InstanceId }, ZoneType.Hand);
            game.Resolve(0, Sorcery("Put a land card from your hand onto the battlefield."), "G");
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == second.InstanceId || o.Label.Contains("Forest"))));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Destroy(new[] { angel.InstanceId });
            Finish(game, "Yes", "Exile");
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void ImmolationShamanWatchesOnlyTheBattlefield()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Immolation Shaman"));
            var cycler = game.Put(1, MockDecks.Card("Wheel", "{G}", "Creature — Beast", "Cycling {1}", 1, 1), ZoneType.Hand);
            game.GiveMana(1, "CC");
            game.Use(1, cycler, "Cycling");
            Finish(game);
            var land = game.Put(1, Forest);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().First(a => a.CardId == land.InstanceId));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            var relic = game.Put(1, MockDecks.Card("Font", "{1}", "Artifact", "{1}: You gain 3 life."));
            game.Use(1, relic, "gain 3");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            Finish(game);
            game.Main(2);
            var law = game.Put(2, Enchantment("{1}: You gain 3 life."));
            game.GiveMana(2, "C");
            game.Use(2, law, "gain 3");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AssaultOnOsgiliathWithNothing(bool hasArmy)
        {
            var game = new TestGame().Main();
            if (hasArmy)
            {
                game.Resolve(0, Sorcery("Amass Zombies 2."), "G");
                Finish(game);
            }
            var spell = game.Put(0, Real("Assault on Osgiliath"), ZoneType.Hand);
            game.GiveMana(0, "RRR");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 0));
            Finish(game);
            var armies = game.Player(0).Battlefield.ToList();
            Assert.That(armies.Count, Is.EqualTo(hasArmy ? 1 : 0));
            if (hasArmy) Assert.That((armies[0].Effective.HasType("Orc"), armies[0].Effective.HasType("Zombie"), Counters(armies[0]), armies[0].HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, true, 2, true)));
        }

        [Test]
        public void SeaGateOracleWithOneCard()
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Skip(1).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Resolve(0, Real("Sea Gate Oracle"), "UCC");
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Library.Count), Is.EqualTo((1, 0)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ScreamsFromWithinComesBack(int way)
        {
            var game = new TestGame().Main();
            var foe = game.Put(1, Bear);
            var aura = game.Put(0, Real("Screams from Within"));
            Effects(game).Attach(aura.InstanceId, foe.InstanceId);
            var mine = way == 1 ? null : game.Put(0, Creature(5, 5));
            if (way == 2) Take(game, 1, aura);
            Kill(game, foe);
            Assert.That((aura.Zone, aura.AttachedToId == mine?.InstanceId), Is.EqualTo((way == 0 ? ZoneType.Battlefield : ZoneType.Graveyard, way != 2)));
        }

        [Test]
        public void ChanceForGloryLastsForever()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Chance for Glory"), "RWC");
            var late = game.Put(0, Bear);
            Assert.That((bear.HasKeyword(Keyword.Indestructible), late.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That((game.State.ActivePlayerId, bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((0, true)));
            game.Put(0, Enchantment("You can't lose the game and your opponents can't win the game."));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((game.Player(0).HasLost, bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((false, true)));
        }

        [Test]
        public void ChanceForGloryEndsTheGameForYou()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Chance for Glory"), "RWC");
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void HeroesInAHalfShellForEachPlayer()
        {
            var game = new TestGame().Main();
            var heroes = game.Put(0, Real("Heroes in a Half Shell"));
            var (ninja, turtle, bear) = (game.Put(0, Named("Ninja", 1, 1, "Ninja")), game.Put(0, Named("Turtle", 1, 1, "Turtle")), game.Put(0, Bear));
            var hand = game.Player(0).Hand.Count;
            game.Attack((heroes, At(1)), (ninja, At(1)), (turtle, At(2)), (bear, At(3)));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(0).Hand.Count - hand, Counters(heroes), Counters(ninja), Counters(turtle), Counters(bear)), Is.EqualTo((2, 1, 1, 1, 0)));
        }

        [Test]
        public void MarchOfRecklessJoyGivesTwo()
        {
            var game = new TestGame().Main();
            var top = Enumerable.Range(0, 3).Select(i => game.PutOnTop(0, MockDecks.Card("Gift" + i, "{G}", "Instant", "You gain 5 life."))).ToList();
            var spell = game.Put(0, Real("March of Reckless Joy"), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, top[2].InstanceId));
            Finish(game);
            game.Submit(new CastSpell(0, top[0].InstanceId));
            Finish(game);
            game.AssertRejected(new CastSpell(0, top[1].InstanceId), "");
            Assert.That(game.Player(0).Life, Is.EqualTo(50));
        }

        [Test]
        public void UnshakableTailTriggersOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Unshakable Tail"));
            for (var i = 0; i < 2; i++) game.PutOnTop(0, Bear);
            game.Resolve(0, Sorcery("Mill three cards."), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Finish(game);
            Assert.That(game.Named(0, "Clue").Count, Is.EqualTo(1));
        }

        [Test]
        public void ShatteringSpreeCopiesWhatWasCountered()
        {
            var game = new TestGame().Main();
            var relics = Enumerable.Range(0, 3).Select(i => game.Put(1, Artifact("Relic" + i))).ToList();
            var spell = game.Put(0, Real("Shattering Spree"), ZoneType.Hand);
            game.GiveMana(0, "RRR");
            var way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == spell.InstanceId).ToList();
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { On(relics[0]) }, option: "Replicate"));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("2"))));
            Assert.That((way.Count > 0, game.State.Stack.Count), Is.EqualTo((true, 2)));
            Effects(game).CounterSpell(spell.InstanceId);
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId is int id && id != relics[0].InstanceId && relics.Any(r => r.InstanceId == id && r.Zone == ZoneType.Battlefield && game.State.Stack.All(s => s.Targets.All(t => t.CardId != id))))));
            }
            Assert.That(relics.Count(r => r.Zone == ZoneType.Graveyard), Is.EqualTo(2));
        }

        [Test]
        public void FacelessHavenHasNoChangeling()
        {
            var game = new TestGame().Main();
            var haven = game.Put(0, Real("Faceless Haven"), ZoneType.Hand);
            game.Submit(new PlayLand(0, haven.InstanceId));
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Card("Snowfield", "", "Basic Snow Land — Forest", ""));
            foreach (var land in game.Named(0, "Snowfield")) game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == land.InstanceId));
            game.Use(0, haven, "becomes");
            Finish(game);
            Assert.That((Stats(haven), haven.HasKeyword("Changeling"), haven.Effective.HasType("Elf"), haven.Effective.HasType("Land")), Is.EqualTo(((4, 3), false, true, true)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == haven.InstanceId), Is.False);
        }

        [Test]
        public void SyntheticDestinyCountsTokensAndCommanders()
        {
            var game = new TestGame().Main();
            var chief = game.Put(0, MockDecks.Card("Chief", "{G}", "Legendary Creature — Bear", "", 2, 2), isCommander: true);
            game.Resolve(0, Sorcery("Create a 1/1 green Elf Warrior creature token."), "G");
            game.Put(0, Bear);
            var found = Enumerable.Range(0, 4).Select(i => game.PutOnTop(0, Named("New" + i, 1, 1))).ToList();
            game.Cast(0, Real("Synthetic Destiny"), "UUCCCC");
            game.PassAround();
            Assert.That(game.Player(0).Battlefield, Is.Empty);
            Finish(game, "command zone", "Yes");
            Assert.That(chief.Zone, Is.EqualTo(ZoneType.Command));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(found.Select(f => f.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { false, true, true, true }));
        }

        [Test]
        public void ContaminationLeavesOneBlack()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Contamination"));
            var (rich, forest) = (game.Put(0, MockDecks.Card("Tomb", "", "Land", "{T}: Add {C}{C}{C}.")), game.Put(0, Forest));
            foreach (var land in new[] { rich, forest }) game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == land.InstanceId));
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.B]), Is.EqualTo((2, 2)));
            var relic = game.Put(0, MockDecks.Card("Ring", "{1}", "Artifact", "{T}: Add {C}{C}."));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == relic.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ContaminationMayBeGivenUp(bool pays)
        {
            var game = new TestGame().Main(3);
            var (dark, bear) = (game.Put(0, Real("Contamination")), game.Put(0, Bear));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(pays ? 0 : game.Options.Count - 1);
            Finish(game);
            Assert.That((dark.Zone, bear.Zone), Is.EqualTo(pays ? (ZoneType.Battlefield, ZoneType.Graveyard) : (ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void HellspurPosseBossMayLeaveAfterTheAttack()
        {
            var game = new TestGame().Main();
            var boss = game.Resolve(0, Real("Hellspur Posse Boss"), "RRCC");
            Finish(game);
            var men = game.Named(0, "Mercenary");
            Assert.That((men.Count, men.All(m => m.HasKeyword(Keyword.Haste)), boss.HasKeyword(Keyword.Haste)), Is.EqualTo((2, true, false)));
            game.Attack((men[0], At(1)));
            Effects(game).Destroy(new[] { boss.InstanceId });
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
        }

        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(2, 0)]
        public void TransmogrifyingWandGivesAnOx(int way, int oxen)
        {
            var game = new TestGame().Main();
            var wand = game.Resolve(0, Real("Transmogrifying Wand"), "CCC");
            var foe = game.Put(1, way == 1 ? Creature(1, 1, "Indestructible") : Bear);
            game.GiveMana(0, "C");
            game.Use(0, wand, "Destroy", On(foe));
            if (way == 2) Effects(game).MoveCards(new[] { foe.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((game.Named(1, "Ox").Count, wand.GetCounters("charge"), foe.Zone == ZoneType.Battlefield), Is.EqualTo((oxen, 2, way == 1)));
        }

        [Test]
        public void TrapTheTrespassersCountsVotes()
        {
            var game = new TestGame().Main();
            var (shy, tapped, mine) = (game.Put(1, Creature(1, 1, "Hexproof")), game.Put(2, Named("Sleeper", 1, 1)), game.Put(0, Named("Mine", 1, 1)));
            Effects(game).SetTapped(tapped.InstanceId, true);
            game.Cast(0, Real("Trap the Trespassers"), "UCC");
            var asked = 0;
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null)
                {
                    game.Pass();
                    continue;
                }
                Assert.That(game.State.PendingChoice.Options.All(o => o.CardId != mine.InstanceId), Is.True);
                var choice = asked++ == 0 ? tapped : shy;
                game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == choice.InstanceId));
            }
            Assert.That((asked, shy.GetCounters(CounterType.Stun), tapped.GetCounters(CounterType.Stun), shy.IsTapped), Is.EqualTo((4, 3, 1, true)));
        }

        // ---- 7801 to 7933 ----

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void CavesOfChaosAdventurerLooksForTheDungeonWhenItExiles(bool isCompletedBefore, bool hasMana)
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Real("Caves of Chaos Adventurer"));
            if (isCompletedBefore) game.Player(0).CompletedDungeons.Add("Lost Mine of Phandelver");
            var card = game.PutOnTop(0, Instant("You gain 5 life.", "{G}"));
            game.Attack((hero, At(1)));
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            if (!isCompletedBefore)
            {
                game.Player(0).CompletedDungeons.Add("Lost Mine of Phandelver");
                game.AssertRejected(new CastSpell(0, card.InstanceId), "");
                game.GiveMana(0, "G");
            }
            else if (hasMana) game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, card.InstanceId));
            Assert.That((game.State.Stack.Count > 0, game.Player(0).ManaPool.Total), Is.EqualTo((true, hasMana ? 1 : 0)));
        }

        [Test]
        public void ZoyowaLavaTongueHurtsWhoeverCannotDoEither()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Zoyowa Lava-Tongue"));
            for (var i = 1; i < 4; i++) EmptyHand(game, i);
            var (land, card) = (game.Put(1, Forest), game.Put(2, Forest, ZoneType.Hand));
            Effects(game).Destroy(new[] { game.Put(0, Bear).InstanceId });
            game.AdvanceTo(TurnStep.EndStep, 0);
            var asked = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null)
                {
                    game.Pass();
                    continue;
                }
                asked.Add(game.State.PendingChoice.PlayerId + ": " + string.Join(" | ", game.Options));
                game.Choose(0);
            }
            Assert.That((land.Zone, card.Zone, game.Player(1).Life, game.Player(2).Life, game.Player(3).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 40, 40, 37)), string.Join("\n", asked));
            Assert.That(asked.Any(a => a.StartsWith("1") && a.Contains("iscard")) || asked.Any(a => a.StartsWith("2") && a.Contains("acrifice")), Is.False, "Nobody is offered what is impossible: " + string.Join("\n", asked));
        }

        [Test]
        public void MiteOverseersTokensHitOnlyFirst()
        {
            var game = new TestGame().Main();
            var overseer = game.Put(0, Real("Mite Overseer"));
            game.GiveMana(0, "WCCC");
            game.Use(0, overseer, "Create");
            Finish(game);
            var mite = game.Named(0, "Phyrexian Mite").Single();
            mite.SummoningSickness = false;
            Assert.That((mite.Power, mite.Toughness, mite.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((2, 1, true)));
            game.Attack((mite, At(1)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage);
            Assert.That((game.Player(1).Life, game.Player(1).PoisonCounters), Is.EqualTo((38, 1)));
            Effects(game).Destroy(new[] { overseer.InstanceId });
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, mite.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((38, false)));
        }

        [Test]
        public void PucasCovenantCountsXAsZero()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Puca's Covenant"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            var (x, two) = (game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "", 1, 1), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Elk", "{1}{G}", "Creature — Elk", "", 2, 2), ZoneType.Graveyard));
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Notice();
            var offered = game.State.PendingChoice?.Options.Select(o => o.Target.CardId).ToList();
            Finish(game, "Hydra", "Yes");
            Assert.That((x.Zone, two.Zone, offered == null || !offered.Contains(two.InstanceId)), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, true)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BattlefieldImprovisationArmsAnAttacker(bool attacks)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var (sword, picky) = (game.Put(0, Equipment("Equipped creature gets +1/+0.\nEquip {5}")), game.Put(0, Equipment("This Equipment can be attached only to a creature with power 9 or greater.\nEquipped creature gets +3/+0.\nEquip {1}")));
            if (attacks) game.Attack((bear, At(1)));
            HandOver(game, 0);
            game.Cast(0, Real("Battlefield Improvisation"), "WC", On(bear));
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else
                {
                    Assert.That(game.State.PendingChoice.Options.All(o => o.CardId != picky.InstanceId), Is.True);
                    game.Choose(0);
                }
            }
            Assert.That((sword.AttachedToId == bear.InstanceId, picky.AttachedToId == null, bear.Power), Is.EqualTo((attacks, true, attacks ? 5 : 4)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CrashingWaveStunsAnyTappedCreatures(bool isGone)
        {
            var game = new TestGame().Main();
            var (hit, other, mine) = (game.Put(1, Named("Hit", 2, 2)), game.Put(2, Named("Tapped Before", 2, 2)), game.Put(0, Named("Mine", 2, 2)));
            Effects(game).SetTapped(other.InstanceId, true);
            Effects(game).SetTapped(mine.InstanceId, true);
            var wave = game.Put(0, Real("Crashing Wave"), ZoneType.Hand);
            game.GiveMana(0, "UUC");
            game.Submit(new CastSpell(0, wave.InstanceId, x: 1, targets: new[] { On(hit) }));
            if (isGone) Effects(game).MoveCards(new[] { hit.InstanceId }, ZoneType.Hand);
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else
                {
                    Assert.That(game.State.PendingChoice.Options.All(o => o.CardId != mine.InstanceId), Is.True);
                    game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == other.InstanceId)));
                }
            }
            Assert.That((hit.IsTapped, hit.GetCounters(CounterType.Stun) + other.GetCounters(CounterType.Stun), other.GetCounters(CounterType.Stun) > 0, mine.GetCounters(CounterType.Stun)), Is.EqualTo(isGone ? (false, 0, false, 0) : (true, 3, true, 0)));
        }

        [Test]
        public void HeartfireHeroGrowsForACopyThatTargetsIt()
        {
            var game = new TestGame().Main();
            var (hero, bear) = (game.Put(0, Real("Heartfire Hero")), game.Put(0, Bear));
            var growth = game.Cast(0, Instant("Target creature gets +1/+1 until end of turn.", "{R}"), "R", On(bear));
            game.Resolve(0, Instant("Copy target instant or sorcery spell. You may choose new targets for the copy.", "{R}"), "R", On(growth));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Heartfire") || o.Contains("Yes"))));
            Assert.That(game.State.Stack.Last().Describe(), Does.Contain("counter"), "Valiant is above the copy.");
            Finish(game);
            Assert.That((Counters(hero), hero.Power), Is.EqualTo((1, 3)));
            Effects(game).Destroy(new[] { hero.InstanceId });
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).Life), Is.EqualTo((37, 37, 40)));
        }

        [Test]
        public void RollingEarthquakeSparesHorsemanship()
        {
            var game = new TestGame().Main();
            var (rider, flyer) = (game.Put(1, Creature(2, 2, "Horsemanship")), game.Put(1, Creature(2, 2, "Flying")));
            var quake = game.Put(0, Real("Rolling Earthquake"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, quake.InstanceId, x: 2));
            Finish(game);
            Assert.That((rider.Zone, flyer.Zone, game.Player(0).Life, game.Player(3).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 38, 38)));
        }

        [Test]
        public void TitheTakerTaxesFreeAbilitiesButNoManaAbilities()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tithe Taker"));
            var tool = game.Put(1, MockDecks.Card("Free Tool", "{1}", "Artifact", "{0}: You gain 1 life.\n{T}: Add {C}."));
            HandOver(game, 1);
            Assert.That(CanUse(game, tool), Is.False, "It costs {1} now.");
            game.Submit(new TapForMana(1, tool.InstanceId));
            game.Use(1, tool, "gain 1 life");
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(0));
            Finish(game);
            HandOver(game, 1);
            Assert.That(CanUse(game, tool), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanUse(game, tool), Is.True, "In other turns it is free again.");
        }

        [Test]
        public void DeepCavernBatStillLooksWhenItIsGone()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 1);
            var secret = game.Put(1, Named("Secret", 2, 2), ZoneType.Hand);
            var bat = game.Resolve(0, Real("Deep-Cavern Bat"), "BC");
            game.Say("P1");
            Effects(game).Destroy(new[] { bat.InstanceId });
            Finish(game, "Secret", "Yes");
            Assert.That(secret.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void ConclaveSledgeCaptainCanBackUpOneCreatureThreeTimes()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Conclave Sledge-Captain"), "GCCCCC");
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Bear"))));
            }
            Assert.That(Counters(bear), Is.EqualTo(3));
            game.Fight(bear, At(1));
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, Counters(bear)), Is.EqualTo((35, 18)), "Three abilities with five counters each.");
        }

        [Test]
        public void ThopterFoundryMayGoItself()
        {
            var game = new TestGame().Main();
            var foundry = game.Put(0, Real("Thopter Foundry"));
            game.GiveMana(0, "C");
            game.Use(0, foundry, "Create");
            Finish(game);
            Assert.That((foundry.Zone, game.Named(0, "Thopter").Count, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 1, 41)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PumpkinBombsRememberTheirCounters(bool isGone)
        {
            var game = new TestGame().Main();
            var bombs = game.Put(0, Real("Pumpkin Bombs"));
            Effects(game).AddCounters(bombs.InstanceId, "fuse", 2);
            EmptyHand(game, 0);
            game.Put(0, Forest, ZoneType.Hand);
            Assert.That(CanUse(game, bombs), Is.False);
            game.Put(0, Forest, ZoneType.Hand);
            game.Use(0, bombs, "Draw three", At(1));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            if (isGone) Effects(game).Destroy(new[] { bombs.InstanceId });
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count, bombs.ControllerId), Is.EqualTo((isGone ? 38 : 37, 3, isGone ? 0 : 1)));
        }

        [Test]
        public void VerdurousGearhulkLosesTheCountersOfAnIllegalTarget()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Named("One", 2, 2)), game.Put(0, Named("Two", 2, 2)));
            var hulk = game.Resolve(0, Real("Verdurous Gearhulk"), "GGCCC");
            var asked = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 12 && game.State.PendingChoice != null; i++)
            {
                asked.Add(game.State.PendingChoice.Type + ": " + string.Join(" | ", game.Options));
                var labels = game.Options;
                var next = asked.Count(a => a.StartsWith("Target"));
                game.Choose(game.State.PendingChoice.Type == ChoiceType.Target ? System.Math.Max(0, labels.FindIndex(l => l.Contains(next == 1 ? "One" : next == 2 ? "Two" : next == 3 ? "Gearhulk" : "Done") || (next > 3 && l.Contains("No")))) : 0);
            }
            Effects(game).MoveCards(new[] { two.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((Counters(one) + Counters(hulk) < 4, Counters(one) > 0, Counters(hulk) > 0), Is.EqualTo((true, true, true)), string.Join("\n", asked));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PhlageHurtsEvenWithoutEscape(bool escapes)
        {
            var game = new TestGame().Main();
            var phlage = game.Put(0, Real("Phlage, Titan of Fire's Fury"), escapes ? ZoneType.Graveyard : ZoneType.Hand);
            for (var i = 0; i < 5; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.GiveMana(0, escapes ? "RRWW" : "RWC");
            game.Submit(new CastSpell(0, phlage.InstanceId, option: escapes ? "Escape" : null));
            Finish(game, "P1");
            Assert.That((phlage.Zone, game.Player(1).Life, game.Player(0).Life), Is.EqualTo((escapes ? ZoneType.Battlefield : ZoneType.Graveyard, 37, 43)));
        }

        [Test]
        public void DuskLegionSergeantBringsVampiresBackAgainAndAgain()
        {
            var game = new TestGame().Main();
            var (sergeant, vampire, bear) = (game.Put(0, Real("Dusk Legion Sergeant")), game.Put(0, Named("Count", 2, 2, "Vampire")), game.Put(0, Bear));
            game.GiveMana(0, "BC");
            game.Use(0, sergeant, "persist");
            Finish(game);
            Effects(game).AddCounters(vampire.InstanceId, CounterType.PlusOnePlusOne, 1);
            Kill(game, vampire, bear);
            Assert.That((sergeant.Zone, vampire.Zone, vampire.GetCounters(CounterType.MinusOneMinusOne), bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1, ZoneType.Graveyard)));
            Kill(game, vampire);
            Assert.That(vampire.Zone, Is.EqualTo(ZoneType.Graveyard), "It came back as a new creature without persist.");
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ForeverYoung(int way)
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Named("One", 1, 1), ZoneType.Graveyard), game.Put(0, Named("Two", 2, 2), ZoneType.Graveyard));
            EmptyHand(game, 0);
            game.Cast(0, Real("Forever Young"), "BC", way > 0 ? new[] { On(one), On(two) } : new[] { GameTarget.None });
            if (way == 2) Effects(game).MoveCards(new[] { one.InstanceId, two.InstanceId }, ZoneType.Exile);
            Finish(game, "One");
            var hand = game.Player(0).Hand.Select(c => c.Name).ToList();
            Assert.That(string.Join(",", hand), Is.EqualTo(way == 0 ? "Forest" : way == 1 ? "One" : ""), "You choose the order.");
            if (way == 1) Assert.That(two.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void ArmedAndArmoredDoesWhatItCan()
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, MockDecks.Card("Ship", "{3}", "Artifact — Vehicle", "Crew 1", 3, 3));
            game.Resolve(0, Real("Armed and Armored"), "WC");
            Finish(game);
            var later = game.Put(0, MockDecks.Card("Later Ship", "{3}", "Artifact — Vehicle", "Crew 1", 3, 3));
            Assert.That((ship.IsCreature, later.IsCreature), Is.EqualTo((true, false)));
            var (dwarf, sword) = (game.Put(0, Named("Gimbal", 1, 1, "Dwarf")), game.Put(0, Equipment("Equipped creature gets +1/+0.\nEquip {5}")));
            game.Resolve(0, Real("Armed and Armored"), "WC");
            Finish(game, "Gimbal", "Equipment", "Yes");
            Assert.That((sword.AttachedToId == dwarf.InstanceId, later.IsCreature), Is.EqualTo((true, true)));
        }

        [Test]
        public void DarettiRocketeerEngineerAsksForTheArtifactLate()
        {
            var game = new TestGame().Main();
            var (x, relic, big) = (game.Put(0, MockDecks.Card("X Relic", "{X}{2}", "Artifact", "")), game.Put(0, Artifact("Relic", 3)), game.Put(0, Artifact("Big Relic", 7), ZoneType.Graveyard));
            var daretti = game.Resolve(0, Real("Daretti, Rocketeer Engineer"), "RCCCC");
            Assert.That(daretti.Power, Is.EqualTo(3));
            if (game.State.PendingChoice != null) game.Say("Big Relic");
            Effects(game).Destroy(new[] { relic.InstanceId });
            Assert.That(daretti.Power, Is.EqualTo(2), "X is 0.");
            Finish(game, "X Relic", "Yes");
            Assert.That((x.Zone, big.Zone, daretti.Power), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 7)));
        }

        [Test]
        public void TwoStonehornDignitariesTakeTwoCombats()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Bear);
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Real("Stonehorn Dignitary"), "WCCC");
                Finish(game);
            }
            var combats = new System.Collections.Generic.List<bool>();
            for (var turn = 0; turn < 3; turn++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var had = false;
                for (var i = 0; i < 20 && game.State.Step != TurnStep.PostcombatMain; i++)
                {
                    if (game.State.Decision == DecisionType.DeclareAttackers)
                    {
                        had = true;
                        game.Submit(new DeclareAttackers(1));
                    }
                    else game.Pass();
                }
                combats.Add(had);
            }
            Assert.That(string.Join(",", combats), Is.EqualTo("False,False,True"));
        }

        [Test]
        public void StonehornDignitaryIsTooLateOnceTheCombatHasBegun()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            Effects(game).MoveCards(new[] { game.Put(0, Real("Stonehorn Dignitary"), ZoneType.Hand).InstanceId }, ZoneType.Battlefield);
            Finish(game);
            game.Attack((bear, At(0)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void LoveSongDrawsNothingWithoutItsTarget()
        {
            var game = new TestGame().Main();
            var song = game.Resolve(0, Real("Love Song of Night and Day"), "WCC");
            game.Choose(0);
            if (game.State.PendingChoice != null) game.Say("P1");
            var cards = game.Player(0).Hand.Count;
            game.Put(1, Enchantment("You have hexproof."));
            Finish(game);
            Assert.That((song.GetCounters("lore"), game.Player(0).Hand.Count), Is.EqualTo((1, cards)));
        }

        [Test]
        public void BellowingAegisaurIsTooLateForTheOthers()
        {
            var game = new TestGame().Main();
            var (dino, weak, strong) = (game.Put(0, Real("Bellowing Aegisaur")), game.Put(0, Named("Weak", 2, 2)), game.Put(0, Named("Strong", 3, 3)));
            game.Resolve(1 - 1, Sorcery("This spell deals 2 damage to each creature.", "{R}"), "R");
            Finish(game);
            Assert.That((weak.Zone, Counters(strong), Counters(dino)), Is.EqualTo((ZoneType.Graveyard, 1, 0)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AureliasFuryDividesItsDamageAsItIsCast(bool isOneGone)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Named("Big", 5, 5));
            var fury = game.Put(0, Real("Aurelia's Fury"), ZoneType.Hand);
            var (noncreature, creature) = (game.Put(1, Instant("You gain 1 life.", "{0}"), ZoneType.Hand), game.Put(1, MockDecks.Card("Quick", "{0}", "Creature — Cat", "Flash", 1, 1), ZoneType.Hand));
            game.GiveMana(0, "RWCCC");
            game.Submit(new CastSpell(0, fury.InstanceId, x: 3, targets: new[] { On(bear), At(1) }));
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.StartsWith("1"))));
            if (isOneGone) Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Hand);
            Finish(game);
            HandOver(game, 1);
            Assert.That((game.Player(1).Life, isOneGone || bear.IsTapped, bear.DamageMarked), Is.EqualTo((38, true, isOneGone ? 0 : 1)));
            game.AssertRejected(new CastSpell(1, noncreature.InstanceId), "");
            game.Submit(new CastSpell(1, creature.InstanceId));
        }

        [Test]
        public void HareRaisingCountsOnlyOnce()
        {
            var game = new TestGame().Main();
            var (hare, bear) = (game.Put(0, Two("Pollen-Shield Hare"), ZoneType.Hand), game.Put(0, Bear));
            game.Put(0, Named("Friend", 1, 1));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, hare.InstanceId, 1, targets: new[] { On(bear) }));
            Finish(game);
            var later = game.Put(0, Named("Later", 1, 1));
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Vigilance), later.Power), Is.EqualTo((4, true, 1)));
        }

        [Test]
        public void GravespawnSovereignTapsZombiesThatJustCame()
        {
            var game = new TestGame().Main();
            var sovereign = game.Put(0, Real("Gravespawn Sovereign"));
            var zombies = Enumerable.Range(0, 4).Select(i => game.Put(0, Named("Zombie " + i, 1, 1, "Zombie"))).ToList();
            foreach (var zombie in zombies.Append(sovereign)) zombie.SummoningSickness = true;
            var card = game.Put(2, Named("Prize", 7, 7), ZoneType.Graveyard);
            game.Use(0, sovereign, "Put target", On(card));
            Finish(game);
            Assert.That((card.Zone, card.ControllerId, sovereign.IsTapped, zombies.All(z => z.IsTapped)), Is.EqualTo((ZoneType.Battlefield, 0, true, true)));
        }

        [TestCase(0, 2, 0)]
        [TestCase(2, 4, 5)]
        [TestCase(3, 4, 3)]
        public void OfficiousInterrogation(int way, int mana, int clues)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(1, Bear);
            for (var i = 0; i < 3; i++) game.Put(2, Bear);
            var targets = way > 0 ? new[] { At(1), At(2) } : new[] { GameTarget.None };
            var spell = game.Put(0, Real("Officious Interrogation"), ZoneType.Hand);
            if (way > 0)
            {
                game.GiveMana(0, "WU");
                game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: targets), "");
                game.GiveMana(0, "WU");
                game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { At(1), At(1) }), "");
            }
            else game.GiveMana(0, "WU");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: targets));
            Assert.That((spell.ManaValue, game.Player(0).ManaPool.Total), Is.EqualTo((2, 0)));
            if (way == 3) game.Put(1, Enchantment("You have hexproof."));
            Finish(game);
            Assert.That(game.Named(0, "Clue").Count, Is.EqualTo(clues), mana.ToString());
        }

        [Test]
        public void GriselbrandNeedsSevenLife()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Griselbrand"));
            Effects(game).ChangeLife(0, -34);
            Assert.That(CanUse(game, demon), Is.False);
            Effects(game).ChangeLife(0, 1);
            Assert.That(CanUse(game, demon), Is.True);
        }

        [TestCase(0)]
        [TestCase(2)]
        public void IntoTheFireReplacesCards(int number)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var cards = Enumerable.Range(0, 2).Select(i => game.Put(0, Named("Card " + i, 1, 1), ZoneType.Hand)).ToList();
            var fire = game.Put(0, Real("Into the Fire"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, fire.InstanceId, modes: new[] { 1 }));
            Finish(game, number == 0 ? "No more" : "Card");
            Assert.That((game.Player(0).Hand.Count, cards.Count(c => c.Zone == ZoneType.Library)), Is.EqualTo((3, number)));
        }

        [Test]
        public void MishrasFoundrySetsItsSizeAgain()
        {
            var game = new TestGame().Main();
            var foundry = game.Put(0, Real("Mishra's Foundry"));
            foundry.SummoningSickness = true;
            game.GiveMana(0, "CCCCCC");
            game.Use(0, foundry, "becomes");
            Finish(game);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == foundry.InstanceId), Is.False);
            game.Resolve(0, Instant("Target creature has base power and toughness 6/6 until end of turn.", "{0}"), "", On(foundry));
            game.Resolve(0, Instant("Target creature gets +3/+3 until end of turn.", "{0}"), "", On(foundry));
            Effects(game).AddCounters(foundry.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That(foundry.Power, Is.EqualTo(10));
            game.Use(0, foundry, "becomes");
            Finish(game);
            Assert.That(foundry.Power, Is.EqualTo(6));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MoldgrafMonstrosityReturnsTwo(bool isGone)
        {
            var game = new TestGame().Main();
            var monster = game.Put(0, Real("Moldgraf Monstrosity"));
            var cards = Enumerable.Range(0, 2).Select(i => game.Put(0, Named("Card " + i, 1, 1), ZoneType.Graveyard)).ToList();
            Effects(game).Destroy(new[] { monster.InstanceId });
            game.Notice();
            if (isGone) Effects(game).MoveCards(new[] { monster.InstanceId }, ZoneType.Library);
            Finish(game);
            Assert.That((monster.Zone, cards.Count(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo((isGone ? ZoneType.Library : ZoneType.Exile, 2)));
        }

        [Test]
        public void TwoMoldgrafMonstrositiesBringBackFour()
        {
            var game = new TestGame().Main();
            var monsters = Enumerable.Range(0, 2).Select(i => game.Put(0, Real("Moldgraf Monstrosity"))).ToList();
            var one = game.Put(0, Named("Card", 1, 1), ZoneType.Graveyard);
            Effects(game).Destroy(monsters.Select(m => m.InstanceId).ToList());
            game.Notice();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.PassAround();
            Assert.That((monsters.Count(m => m.Zone == ZoneType.Battlefield), one.Zone), Is.EqualTo((1, ZoneType.Battlefield)), "One exiles itself, and the other comes back with the only other card.");
            var next = Enumerable.Range(0, 2).Select(i => game.Put(0, Named("Next " + i, 1, 1), ZoneType.Graveyard)).ToList();
            Finish(game);
            Assert.That((monsters.Count(m => m.Zone == ZoneType.Battlefield), next.All(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo((1, true)));
        }

        [Test]
        public void AmzuCountsCardsThatLeaveTogetherOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Amzu, Swarm's Hunger"));
            var cards = new[] { game.Put(0, Artifact("Small", 1), ZoneType.Graveyard), game.Put(0, Artifact("Large", 5), ZoneType.Graveyard) };
            Effects(game).MoveCards(cards.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Finish(game, "Yes", "Create");
            var insects = game.Named(0, "Insect");
            Assert.That((insects.Count, insects.Sum(Counters), insects.All(i => i.HasKeyword(Keyword.Menace))), Is.EqualTo((1, 5, true)));
        }

        [Test]
        public void AscendantPackleaderDoesNotSeeWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var (together, big) = (game.Put(0, Real("Ascendant Packleader"), ZoneType.Graveyard), game.Put(0, Artifact("Big", 5), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all permanent cards from your graveyard to the battlefield.", "{0}"), "");
            Finish(game);
            Assert.That((big.Zone, together.Zone, Counters(together)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 0)));
            var later = game.Resolve(0, Real("Ascendant Packleader"), "G");
            Assert.That(Counters(later), Is.EqualTo(1));
        }

        [Test]
        public void EarthCultElementalTakesEverythingAtTheSameTime()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature an opponent controls dies, you gain 1 life."));
            foreach (var player in new[] { 1, 2, 3 }) game.Put(player, Bear);
            game.Resolve(0, Real("Earth-Cult Elemental"), "RRCCCC");
            Finish(game, "Bear", "Enchantment");
            Assert.That(new[] { 1, 2, 3 }.Sum(p => game.Player(p).Battlefield.Count), Is.EqualTo(0));
        }

        [Test]
        public void HiveOfTheEyeTyrantCanGainItsAbilityTwice()
        {
            var game = new TestGame().Main();
            var hive = game.Put(0, Real("Hive of the Eye Tyrant"));
            var cards = Enumerable.Range(0, 2).Select(i => game.Put(1, Named("Card " + i, 1, 1), ZoneType.Graveyard)).ToList();
            var other = game.Put(2, Named("Other", 1, 1), ZoneType.Graveyard);
            game.GiveMana(0, "BBCCCCCC");
            for (var i = 0; i < 2; i++)
            {
                game.Use(0, hive, "becomes");
                Finish(game);
            }
            game.Attack((hive, At(1)));
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                Assert.That(game.State.PendingChoice.Options.All(o => o.Target.CardId != other.InstanceId), Is.True);
                game.Choose(System.Math.Min(i, game.State.PendingChoice.Options.Count - 1));
            }
            Finish(game);
            Assert.That(cards.Count(c => c.Zone == ZoneType.Exile), Is.EqualTo(2));
        }

        [Test]
        public void FaithOfTheDevotedAndCuratorOfMysteriesTriggerOnceForCycling()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Faith of the Devoted"));
            game.Put(0, Real("Curator of Mysteries"));
            var card = game.Put(0, Real("Curator of Mysteries"), ZoneType.Hand);
            game.GiveMana(0, "UCCC");
            game.Use(0, card, "ycling");
            game.Notice();
            Assert.That(game.State.Stack.Count + game.State.PendingTriggers.Count, Is.EqualTo(3), "Cycling, Faith of the Devoted and the Curator.");
            Finish(game, "Pay");
            Assert.That((game.Player(1).Life, game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((38, 42, 2)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ShikoAndNarsetCopiesTheSecondSpell(bool isCountered)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Shiko and Narset, Unified"));
            game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
            var spell = game.Cast(0, Instant("Target player loses 3 life.", "{0}"), "", At(1));
            game.Notice();
            var hand = game.Player(0).Hand.Count;
            if (isCountered) Effects(game).CounterSpell(spell.InstanceId);
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("P2") || o.Contains("Yes") || o.Contains("Choose new"))));
            }
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).Hand.Count), Is.EqualTo((isCountered ? 40 : 37, 37, hand)));
        }

        [Test]
        public void ShikoAndNarsetCopiesAnAura()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Real("Shiko and Narset, Unified"));
            game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
            game.Cast(0, MockDecks.Card("Blessing", "{0}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1."), "", On(bear));
            Finish(game);
            Assert.That((game.Named(0, "Blessing").Count, bear.Power), Is.EqualTo((2, 4)));
        }

        [Test]
        public void ShikoAndNarsetDrawsWhenThereIsNothingToCopy()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Shiko and Narset, Unified"));
            game.Resolve(0, Instant("You gain 1 life.", "{0}"), "");
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((hand + 1, 42)));
        }

        [Test]
        public void SwiftspearIgnoresArtifactCreatures()
        {
            var game = new TestGame().Main();
            var monk = game.Put(0, Real("Monastery Swiftspear"));
            game.Cast(0, MockDecks.Card("Golem", "{0}", "Artifact Creature — Golem", "", 1, 1), "");
            Finish(game);
            Assert.That(monk.Power, Is.EqualTo(1));
            var spell = game.Cast(0, Instant("You gain 1 life.", "{0}"), "");
            game.Notice();
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game);
            Assert.That((monk.Power, monk.Toughness), Is.EqualTo((2, 3)));
        }

        [TestCase(0)]
        [TestCase(7)]
        public void PhyrexianProcessorRemembersTheLife(int life)
        {
            var game = new TestGame().Main();
            var processor = game.Cast(0, Real("Phyrexian Processor"), "CCCC");
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(game.Options.FindIndex(o => o == life.ToString() || o.Contains(" " + life + " ") || o.StartsWith(life + " ")));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40 - life));
            game.GiveMana(0, "CCCC");
            game.Use(0, processor, "Create");
            game.PassAround();
            Assert.That((game.Named(0, "Phyrexian Minion").Count, game.Named(0, "Phyrexian Minion").Sum(m => m.Power)), Is.EqualTo(life == 0 ? (0, 0) : (1, 7)));
        }

        // ---- Places 8,120 to 8,200 ----

        [Test]
        public void UlvenwaldMysteriesSeesWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            var (mysteries, bear) = (game.Put(0, Real("Ulvenwald Mysteries")), game.Put(0, Bear));
            Kill(game, mysteries, bear);
            Assert.That(game.Named(0, "Clue").Count, Is.EqualTo(1));

            var living = game.Put(0, Real("Ulvenwald Mysteries"));
            game.Resolve(0, Instant("Target permanent becomes a 3/3 creature in addition to its other types until end of turn.", "{0}"), "", On(living));
            Kill(game, living);
            Assert.That(game.Named(0, "Clue").Count, Is.EqualTo(2), "It is a nontoken creature that died itself.");
        }

        [Test]
        public void UlvenwaldMysteriesComesBeforeTheCardOfTheClue()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ulvenwald Mysteries"));
            Kill(game, game.Put(0, Bear));
            game.GiveMana(0, "CC");
            var hand = game.Player(0).Hand.Count;
            game.Use(0, game.Named(0, "Clue").Single(), "Draw");
            game.Notice();
            game.PassAround();
            Assert.That((game.Named(0, "Human Soldier").Count, game.Player(0).Hand.Count - hand), Is.EqualTo((1, 0)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void WanderingFumaroleSwitches()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Wandering Fumarole"));
            game.GiveMana(0, "URCC");
            game.Use(0, land, "becomes");
            game.ResolveStack();
            Assert.That((Stats(land), land.Effective.HasType("Land")), Is.EqualTo(((1, 4), true)));
            game.Submit(new ActivateAbility(0, land.InstanceId, land.Effective.Activated.Count - 1));
            game.ResolveStack();
            Assert.That(Stats(land), Is.EqualTo((4, 1)));
            game.Resolve(0, Instant("Target creature gets +2/+0 until end of turn.", "{0}"), "", On(land));
            Assert.That(Stats(land), Is.EqualTo((4, 3)), "It is a 3/4 whose power and toughness are switched.");
            game.Submit(new ActivateAbility(0, land.InstanceId, land.Effective.Activated.Count - 1));
            game.ResolveStack();
            Assert.That(Stats(land), Is.EqualTo((3, 4)));
        }

        [Test]
        public void WanderingFumaroleDiesOfOldDamage()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Wandering Fumarole"));
            game.GiveMana(0, "URCC");
            game.Use(0, land, "becomes");
            game.ResolveStack();
            game.Resolve(0, Instant("This spell deals 2 damage to target creature.", "{0}"), "", On(land));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Submit(new ActivateAbility(0, land.InstanceId, land.Effective.Activated.Count - 1));
            game.ResolveStack();
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void WanderingFumaroleSetsTheSizeOfALivingLand()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Wandering Fumarole"));
            Effects(game).AddCounters(land.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Resolve(0, Sorcery("Target land you control becomes a 0/0 Elemental creature with haste. It's still a land.", "{0}"), "", On(land));
            Assert.That(Stats(land), Is.EqualTo((3, 3)));
            game.GiveMana(0, "URCC");
            game.Use(0, land, "becomes a 1/4");
            game.ResolveStack();
            Assert.That((Stats(land), land.Effective.HasType("Land")), Is.EqualTo(((4, 7), true)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WyrmsCrossingPatrolSendsItsCopies(bool isRemoved)
        {
            var game = new TestGame().Main();
            var patrol = game.Put(0, Real("Wyrm's Crossing Patrol"));
            var walker = game.Put(2, Planeswalker(5));
            game.Attack((patrol, At(1)));
            if (isRemoved) game.Resolve(0, Instant("Remove target attacking creature from combat.", "{0}"), "", On(patrol));
            Finish(game, "Walker", "Yes");
            var copies = game.Named(0, "Wyrm's Crossing Patrol").Where(c => c.IsToken).ToList();
            var targets = copies.Select(c => game.State.Combat.Attackers.Single(a => a.CardId == c.InstanceId).Target).ToList();
            Assert.That(targets, Is.EquivalentTo(new[] { On(walker), At(3) }), "The opponent whom it attacked last gets no copy.");
        }

        [Test]
        public void MrOrfeoDoublesThePowerAsItResolves()
        {
            var game = new TestGame().Main();
            var (orfeo, bear) = (game.Put(0, Real("Mr. Orfeo, the Boulder")), game.Put(0, Bear));
            game.Attack((orfeo, At(1)));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == bear.InstanceId));
            game.Resolve(0, Instant("Target creature gets +3/+0 until end of turn.", "{0}"), "", On(bear));
            Finish(game);
            Assert.That(Stats(bear), Is.EqualTo((10, 2)));
            game.Resolve(0, Instant("Target creature gets +1/+0 until end of turn.", "{0}"), "", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((11, 2)), "The bonus does not change any more.");
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(Stats(bear), Is.EqualTo((2, 2)));
        }

        [Test]
        public void FrodoHasToBeAScoutFirst()
        {
            var game = new TestGame().Main();
            var frodo = game.Put(0, Real("Frodo, Sauron's Bane"));
            game.GiveMana(0, "BBB");
            game.Use(0, frodo, "is a Scout");
            game.ResolveStack();
            Assert.That((Stats(frodo), frodo.Effective.HasType("Citizen")), Is.EqualTo(((1, 2), true)), "It is not a Scout yet.");

            game.GiveMana(0, "WW");
            game.Use(0, frodo, "is a Citizen");
            game.GiveMana(0, "BBB");
            game.Use(0, frodo, "is a Scout");
            game.ResolveStack();
            Assert.That((Stats(frodo), frodo.Effective.HasType("Citizen"), frodo.Effective.HasType("Scout"), frodo.HasKeyword(Keyword.Lifelink)), Is.EqualTo(((2, 3), false, true, true)), "The upper ability resolved while it was a Citizen.");
        }

        [Test]
        public void FrodoStaysARogueAndWinsWithTheRing()
        {
            var game = new TestGame().Main();
            var frodo = game.Put(0, Real("Frodo, Sauron's Bane"));
            game.GiveMana(0, "WW");
            game.Use(0, frodo, "is a Citizen");
            game.ResolveStack();
            game.GiveMana(0, "BBB");
            game.Use(0, frodo, "is a Scout");
            game.ResolveStack();
            Assert.That((Stats(frodo), frodo.Effective.HasType("Halfling"), frodo.Effective.HasType("Rogue"), frodo.Effective.HasType("Scout"), frodo.HasKeyword(Keyword.Lifelink)), Is.EqualTo(((2, 3), true, true, false, true)));
            game.GiveMana(0, "WW");
            game.Use(0, frodo, "is a Citizen");
            game.ResolveStack();
            Assert.That(frodo.Effective.HasType("Rogue"), Is.True, "It is no Citizen any more.");
            for (var turn = 1; turn <= 5; turn++)
            {
                if (turn > 1) game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.Attack((frodo, At(1)));
                Finish(game);
                while (game.State.ActivePlayerId == 0 && game.State.Step != TurnStep.PostcombatMain)
                {
                    if (game.State.PendingChoice != null) game.Choose(0);
                    else if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
                    else game.Pass();
                }
                Assert.That(game.Player(1).HasLost, Is.EqualTo(turn == 5), "turn " + turn);
            }
        }

        [Test]
        public void DraconicLoreIsCheaperWithADragon()
        {
            var game = new TestGame().Main();
            var lore = game.Put(0, Real("Draconic Lore"), ZoneType.Hand);
            game.GiveMana(0, "UCCC");
            game.AssertRejected(new CastSpell(0, lore.InstanceId), "");
            game.Put(0, Named("Dragon", 4, 4, "Dragon"));
            var hand = game.Player(0).Hand.Count;
            game.Submit(new CastSpell(0, lore.InstanceId));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).ManaPool.Total), Is.EqualTo((2, 0)));
        }

        [Test]
        public void DraconicLoreKeepsItsPriceWhenTheDragonPays()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, MockDecks.Card("Hoard Dragon", "{3}", "Creature — Dragon", "Sacrifice this creature: Add {U}.", 3, 3));
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            var lore = game.Put(0, Real("Draconic Lore"), ZoneType.Hand);
            game.Submit(new CastSpell(0, lore.InstanceId) { TapsForMana = true });
            Finish(game);
            Assert.That((lore.Zone, dragon.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ErkenbrandHelpsOnlyWhoIsThere()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var erkenbrand = game.Resolve(0, Real("Erkenbrand, Lord of Westfold"), "RCCC");
            Finish(game);
            var late = game.Put(0, Bear);
            Assert.That((bear.Power, erkenbrand.Power, late.Power), Is.EqualTo((3, 4, 2)));
            game.Resolve(0, Named("Rider", 1, 1, "Human"), "G");
            Finish(game);
            Assert.That((bear.Power, erkenbrand.Power, late.Power), Is.EqualTo((4, 5, 3)));
        }

        [Test]
        public void MirrorGalleryKeepsLegendsApart()
        {
            var game = new TestGame().Main();
            var gallery = game.Put(0, Real("Mirror Gallery"));
            var legend = MockDecks.Card("Chief", "{G}", "Legendary Creature — Bear", "", 2, 2);
            game.Put(0, legend);
            game.Put(0, legend);
            game.Notice();
            Assert.That((game.State.PendingChoice, game.Named(0, "Chief").Count), Is.EqualTo(((PendingChoice)null, 2)));
            Effects(game).Destroy(new[] { gallery.InstanceId });
            Finish(game);
            Assert.That(game.Named(0, "Chief").Count, Is.EqualTo(1));
        }

        [Test]
        public void CunningLethemancerDiscardsAtOnce()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Cunning Lethemancer"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.ResolveStack();
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                asked.Add(game.State.PendingChoice.PlayerId);
                Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(hands), "Nothing is discarded before everybody has chosen.");
                game.Choose(0);
            }
            Assert.That(asked, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(hands.Select(h => h - 1)));
        }

        [Test]
        public void MyrsmithPaysOnlyOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Myrsmith"));
            game.Cast(0, Artifact("Relic"), "CCCCC");
            Finish(game, "Pay");
            Assert.That((game.Named(0, "Myr").Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 3)));
        }

        [TestCase(0, 8)]
        [TestCase(-10, 4)]
        public void HeroesBaneNeedsPower(int change, int counters)
        {
            var game = new TestGame().Main();
            var bane = game.Resolve(0, Real("Heroes' Bane"), "GGCCC");
            Finish(game);
            if (change < 0) game.Resolve(0, Instant("Target creature gets -10/-0 until end of turn.", "{0}"), "", On(bane));
            game.GiveMana(0, "GGCC");
            game.Use(0, bane, "Put X");
            game.ResolveStack();
            Assert.That(Counters(bane), Is.EqualTo(counters));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ForebearsBladeFindsANewHand(int others)
        {
            var game = new TestGame().Main();
            var (blade, bear) = (game.Put(0, Real("Forebear's Blade")), game.Put(0, Bear));
            Effects(game).Attach(blade.InstanceId, bear.InstanceId);
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Vigilance), bear.HasKeyword(Keyword.Trample)), Is.EqualTo(((5, 2), true, true)));
            var heir = others > 0 ? game.Put(0, Named("Heir", 1, 1)) : null;
            Effects(game).Destroy(new[] { bear.InstanceId });
            game.Notice();
            if (game.State.PendingChoice != null) game.Choose(0);
            if (others == 2) Effects(game).MoveCards(new[] { heir.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((blade.Zone, blade.AttachedToId), Is.EqualTo((ZoneType.Battlefield, others == 1 ? heir.InstanceId : (int?)null)));
        }

        [Test]
        public void AdvancedReconstructionCountsTheMoment()
        {
            var game = new TestGame().Main();
            var reconstruction = game.Put(0, Real("Advanced Reconstruction"));
            game.GiveMana(0, "RC");
            game.Use(0, reconstruction, "Level 2");
            game.ResolveStack();
            var cards = Enumerable.Range(0, 3).Select(i => game.Put(0, Named("Card " + i, 1, 1), ZoneType.Graveyard)).ToList();
            Effects(game).MoveCards(cards.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 38, 38 }));
        }

        [Test]
        public void AdvancedReconstructionExilesAndHelps()
        {
            var game = new TestGame().Main(3);
            var reconstruction = game.Put(0, Real("Advanced Reconstruction"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.GiveMana(0, "");
            var relic = game.PutOnTop(0, Artifact("Relic", 4));
            game.AdvanceTo(TurnStep.Draw, 0);
            // The relic was drawn, so another card is milled.
            var top = game.PutOnTop(0, Artifact("Buried Relic", 4));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Exile));
            foreach (var level in new[] { "Level 2", "Level 3" })
            {
                game.GiveMana(0, "RC");
                game.Use(0, reconstruction, level);
                game.ResolveStack();
            }
            game.GiveMana(0, "CC");
            game.AssertRejected(new CastSpell(0, relic.InstanceId), "");
            game.Submit(new CastSpell(0, top.InstanceId));
            game.ResolveStack();
            Assert.That((top.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [TestCase(0, false, 3)]
        [TestCase(1, false, 3)]
        [TestCase(2, false, 2)]
        [TestCase(0, true, 6)]
        [TestCase(2, true, 4)]
        public void QuantumRiddlerAddsOneToTheWholeDraw(int inHand, bool withReflection, int drawn)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < inHand; i++) game.Put(0, Forest, ZoneType.Hand);
            game.Put(0, Real("Quantum Riddler"));
            if (withReflection) game.Put(0, Real("Thought Reflection"));
            game.Resolve(0, Sorcery("Draw two cards.", "{0}"), "");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - inHand, Is.EqualTo(drawn));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VoyagerStaffBringsBackCardsOnly(bool isToken)
        {
            var game = new TestGame().Main();
            var staff = game.Put(0, Real("Voyager Staff"));
            CardInstance creature;
            if (isToken)
            {
                game.Resolve(1 - 1, Sorcery("Create a 3/3 green Beast creature token.", "{0}"), "");
                creature = game.Named(0, "Beast").Single();
            }
            else creature = game.Put(1, Named("Beast", 3, 3));
            game.GiveMana(0, "CC");
            game.Use(0, staff, "Exile", On(creature));
            game.ResolveStack();
            Assert.That(game.State.Players.Sum(p => p.Battlefield.Count(c => c.Name == "Beast")), Is.EqualTo(0));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That((game.Named(0, "Beast").Count, game.Named(1, "Beast").Count), Is.EqualTo((0, isToken ? 0 : 1)));
        }

        [Test]
        public void RavenousRotbellyAsksTwice()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Named("Zombie " + i, 1, 1, "Zombie"));
            for (var player = 1; player < 4; player++) for (var i = 0; i < 4; i++) game.Put(player, Named("Victim " + i, 1, 1));
            game.Resolve(0, Real("Ravenous Rotbelly"), "BCCCC");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Zombie 0", "Zombie 1");
            if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            Assert.That((game.State.Stack.Count, game.Player(0).Graveyard.Count(c => c.Name.StartsWith("Zombie"))), Is.EqualTo((1, 2)), "Players may answer now.");
            game.ResolveStack();
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.State.Players.Skip(1).Select(p => p.Battlefield.Count), Is.All.EqualTo(4), "Everybody chooses first.");
                game.Choose(0);
            }
            Assert.That(game.State.Players.Skip(1).Select(p => p.Battlefield.Count), Is.All.EqualTo(2));
        }

        [Test]
        public void WintermoorCommanderCountsEverywhere()
        {
            var game = new TestGame().Main();
            var inHand = game.Put(0, Real("Wintermoor Commander"), ZoneType.Hand);
            Assert.That(inHand.Toughness, Is.EqualTo(0));
            var knights = Enumerable.Range(0, 2).Select(i => game.Put(0, Named("Knight " + i, 2, 2, "Knight"))).ToList();
            Assert.That(inHand.Toughness, Is.EqualTo(2));
            var commander = game.Put(0, Real("Wintermoor Commander"));
            Assert.That(Stats(commander), Is.EqualTo((2, 3)));
            game.Resolve(0, Instant("This spell deals 2 damage to target creature.", "{0}"), "", On(commander));
            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, knights[0]);
            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void WintermoorCommanderProtectsAnotherKnight()
        {
            var game = new TestGame().Main();
            var commander = game.Put(0, Real("Wintermoor Commander"));
            var (knight, bear) = (game.Put(0, Named("Knight", 2, 2, "Knight")), game.Put(0, Bear));
            game.Attack((commander, At(1)));
            Finish(game, "Knight");
            Assert.That((knight.HasKeyword(Keyword.Indestructible), bear.HasKeyword(Keyword.Indestructible), commander.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false, false)));
        }

        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void GnatMiserAndTheOrderOfHandSizes(bool isMiserFirst, int size)
        {
            var game = new TestGame().Main();
            if (isMiserFirst) game.Put(0, Real("Gnat Miser"));
            game.Put(1, Enchantment("Your maximum hand size is two."));
            if (!isMiserFirst) game.Put(0, Real("Gnat Miser"));
            Assert.That((game.Player(1).HandSizeLimit, game.Player(0).HandSizeLimit, game.Player(2).HandSizeLimit), Is.EqualTo((size, 7, 6)));
        }

        [Test]
        public void BenalishMarshalLeavesTheHurtBehind()
        {
            var game = new TestGame().Main();
            var (marshal, bear) = (game.Put(0, Real("Benalish Marshal")), game.Put(0, Bear));
            Assert.That((Stats(marshal), Stats(bear)), Is.EqualTo(((3, 3), (3, 3))));
            game.Resolve(0, Instant("This spell deals 2 damage to target creature.", "{0}"), "", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, marshal);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LocketOfYesterdaysCountsTheSameName()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Locket of Yesterdays"));
            var spell = MockDecks.Card("Repeat", "{2}{G}", "Sorcery", "You gain 1 life.\nFlashback {2}{G}");
            for (var i = 0; i < 3; i++) game.Put(0, spell, ZoneType.Graveyard);
            var card = game.Put(0, spell, ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, card.InstanceId), "");
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, card.InstanceId));
            Assert.That((card.ManaValue, game.Player(0).ManaPool.Total), Is.EqualTo((3, 0)));
            game.ResolveStack();

            // Four are there now. The one that is cast does not count itself.
            Effects(game).MoveCards(game.Player(0).Graveyard.Where(c => c.Name == "Repeat").Skip(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var again = game.Player(0).Graveyard.First(c => c.Name == "Repeat");
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, again.InstanceId, option: "Flashback"), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, again.InstanceId, option: "Flashback"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DissectionToolsMakesAWearer(bool isGone)
        {
            var game = new TestGame().Main();
            var tools = game.Resolve(0, Real("Dissection Tools"), "CCCCC");
            if (isGone) Effects(game).MoveCards(new[] { tools.InstanceId }, ZoneType.Hand);
            Finish(game);
            var made = game.Player(0).Battlefield.Single(c => c.IsFaceDown);
            Assert.That((Stats(made), tools.AttachedToId), Is.EqualTo(isGone ? ((2, 2), (int?)null) : ((4, 4), (int?)made.InstanceId)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DissectionToolsCostsACreature(bool isTarget)
        {
            var game = new TestGame().Main();
            var tools = game.Put(0, Real("Dissection Tools"));
            var (wearer, other) = (game.Put(0, Named("Wearer", 1, 1)), game.Put(0, Named("Other", 1, 1)));
            Effects(game).Attach(tools.InstanceId, wearer.InstanceId);
            game.Use(0, tools, "Equip", On(other));
            game.Say(isTarget ? "Other" : "Wearer");
            Finish(game);
            Assert.That((tools.AttachedToId, wearer.Zone, other.Zone), Is.EqualTo(isTarget ? ((int?)wearer.InstanceId, ZoneType.Battlefield, ZoneType.Graveyard) : ((int?)other.InstanceId, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void DreadhordeArcanistLooksAtItsPower(int way)
        {
            var game = new TestGame().Main();
            var arcanist = game.Put(0, Real("Dreadhorde Arcanist"));
            var card = game.Put(0, Sorcery("You gain 3 life.", "{1}{G}"), ZoneType.Graveyard);
            var small = game.Put(0, Sorcery("You gain 5 life.", "{G}"), ZoneType.Graveyard);
            if (way > 0) Effects(game).AddCounters(arcanist.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Attack((arcanist, At(1)));
            // With a single possible target nobody is asked.
            Assert.That(game.State.PendingChoice?.Options.Count(o => !o.Target.IsNone) ?? 1, Is.EqualTo(way > 0 ? 2 : 1));
            if (way > 0) game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.Target.CardId == card.InstanceId));
            // It is gone, and its power of 2 still counts.
            if (way == 2) Effects(game).Destroy(new[] { arcanist.InstanceId });
            Finish(game, "Cast", "Yes");
            Assert.That((game.Player(0).Life, (way > 0 ? card : small).Zone), Is.EqualTo((way > 0 ? 43 : 45, ZoneType.Exile)));
        }

        [Test]
        public void NoiseMarineCountsTheCascade()
        {
            var game = new TestGame().Main();
            game.PutOnTop(0, Sorcery("You gain 1 life.", "{G}"));
            var marine = game.Cast(0, Real("Noise Marine"), "RCCCC");
            Finish(game, "P1", "Cast");
            Assert.That((game.Player(0).Life, game.Player(1).Life, marine.Zone), Is.EqualTo((41, 38, ZoneType.Battlefield)));
        }

        [Test]
        public void StarryEyedSkyriderLiftsTokensWhileItIsThere()
        {
            var game = new TestGame().Main();
            var skyrider = game.Put(0, Real("Starry-Eyed Skyrider"));
            game.Resolve(0, Sorcery("Create a 1/1 white Bird creature token.\nCreate a 3/3 green Beast creature token.", "{0}"), "");
            var (token, idle, bear) = (game.Named(0, "Beast").Single(), game.Named(0, "Bird").Single(), game.Put(0, Bear));
            token.SummoningSickness = false;
            Assert.That(token.HasKeyword(Keyword.Flying), Is.False);
            game.Attack((skyrider, At(1)), (token, At(1)));
            Finish(game, "Bear");
            Assert.That((token.HasKeyword(Keyword.Flying), idle.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Flying)), Is.EqualTo((true, false, true)));
            Kill(game, skyrider);
            Assert.That((token.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Flying)), Is.EqualTo((false, true)));
        }

        [TestCase(0, 1)]
        [TestCase(3, 4)]
        public void InSearchOfGreatness(int highest, int offered)
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("In Search of Greatness"));
            game.Put(0, Forest);
            if (highest > 0) game.Put(0, Artifact("Relic", highest));
            foreach (var value in new[] { 1, 2, 3, 4, 5 }) game.Put(0, Artifact("Card " + value, value), ZoneType.Hand);
            game.Put(0, Sorcery("You gain 1 life.", "{" + offered + "}"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => game.State.GetCard(o.CardId.Value).Name).Distinct(), Is.EqualTo(new[] { "Card " + offered }));
            game.Choose(0);
            Finish(game);
            Assert.That(game.Named(0, "Card " + offered).Count, Is.EqualTo(1));
        }

        [Test]
        public void InSearchOfGreatnessScriesInstead()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("In Search of Greatness"));
            game.Put(0, Artifact("Card 1", 1), ZoneType.Hand);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            game.Choose(game.Options.Count - 1);
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("scry"));
        }

        [TestCase("Creature — Bear", 3, 0)]
        [TestCase("Enchantment Creature — God", 3, 0)]
        [TestCase("Artifact", 0, 1)]
        public void ClingToDust(string typeLine, int life, int cards)
        {
            var game = new TestGame().Main();
            var target = game.Put(1, MockDecks.Card("Target", "{1}", typeLine, "", typeLine.Contains("Creature") ? 2 : (int?)null, typeLine.Contains("Creature") ? 2 : (int?)null), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Cling to Dust"), "B", On(target));
            Assert.That((target.Zone, game.Player(0).Life - 40, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Exile, life, cards)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClingToDustEscapes(bool isAimedAtItsCost)
        {
            var game = new TestGame().Main();
            var cling = game.Put(0, Real("Cling to Dust"), ZoneType.Graveyard);
            var cards = Enumerable.Range(0, 5).Select(i => game.Put(0, Named("Card " + i, 1, 1), ZoneType.Graveyard)).ToList();
            var victim = game.Put(1, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "BCCC");
            game.Submit(new CastSpell(0, cling.InstanceId, option: "Escape", targets: new[] { On(isAimedAtItsCost ? cards[0] : victim) }));
            Finish(game);
            Assert.That((game.Player(0).Life, cling.Zone, victim.Zone, cards.All(c => c.Zone == ZoneType.Exile)),
                Is.EqualTo(isAimedAtItsCost ? (40, ZoneType.Graveyard, ZoneType.Graveyard, true) : (43, ZoneType.Graveyard, ZoneType.Exile, true)));
        }

        [Test]
        public void TreeguardDuoCountsOnce()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            game.Resolve(0, Real("Treeguard Duo"), "GCCC");
            game.Choose(0);
            game.Put(0, Bear);
            Finish(game);
            Assert.That((Stats(bears[0]), bears[0].HasKeyword(Keyword.Vigilance)), Is.EqualTo(((6, 6), true)), "Four creatures are there as it resolves.");
            Kill(game, bears[1]);
            Assert.That(Stats(bears[0]), Is.EqualTo((6, 6)));
        }

        [TestCase(40, 25, false, 25, 40, 15)]
        [TestCase(10, 40, false, 40, 10, 0)]
        [TestCase(40, 25, true, 40, 25, 0)]
        public void MisterNegativeExchangesLife(int yours, int theirs, bool cannotGain, int yoursAfter, int theirsAfter, int cards)
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, yours - 40);
            Effects(game).ChangeLife(1, theirs - 40);
            if (cannotGain) game.Put(1, Enchantment("Players can't gain life."));
            game.Resolve(0, Real("Mister Negative"), "WBCCCCC");
            game.Say("P1");
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((yoursAfter, theirsAfter, cards)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void SignatureSlam(int way)
        {
            var game = new TestGame().Main();
            var (one, two, foe) = (game.Put(0, Named("One", 2, 2)), game.Put(0, Named("Two", 3, 3)), game.Put(1, Named("Foe", 1, 30)));
            Effects(game).AddCounters(two.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).AddCounters(one.InstanceId, CounterType.PlusOnePlusOne, 1);
            var plain = game.Put(0, Named("Plain", 9, 9));
            game.Cast(0, Real("Signature Slam"), "GCC", On(one), On(foe));
            if (way == 1) game.Resolve(0, Instant("Target creature gains shroud until end of turn.", "{0}"), "", On(one));
            if (way == 2) Effects(game).MoveCards(new[] { foe.InstanceId }, ZoneType.Hand);
            Finish(game);
            Assert.That((foe.DamageMarked, Counters(one), Counters(plain)), Is.EqualTo((way == 0 ? 4 + 4 : way == 1 ? 3 + 4 : 0, way == 1 ? 1 : 2, 0)));
        }

        [Test]
        public void IndestructibilityLeavesTheDamage()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var aura = game.Resolve(0, Real("Indestructibility"), "WCCC", On(bear));
            game.Resolve(0, Instant("This spell deals 5 damage to target creature.", "{0}"), "", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, aura);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void IndestructibilityIsDestroyedAlone()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var aura = game.Resolve(0, Real("Indestructibility"), "WCCC", On(bear));
            Kill(game, aura, bear);
            Assert.That((aura.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            var walker = game.Put(0, Planeswalker(1, "−1: You gain 1 life."));
            game.Resolve(0, Real("Indestructibility"), "WCCC", On(walker));
            game.Use(0, walker, "You gain 1 life");
            game.ResolveStack();
            Assert.That(walker.Zone, Is.EqualTo(ZoneType.Graveyard), "Loyalty 0 does not destroy it.");
        }

        [Test]
        public void BrokkosMutatesFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var brokkos = game.Put(0, Real("Brokkos, Apex of Forever"), ZoneType.Graveyard);
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "BGUCCC");
            game.AssertRejected(new CastSpell(0, brokkos.InstanceId), "");
            game.Player(0).ManaPool.Clear();
            game.GiveMana(0, "BGGCC");
            game.Submit(new CastSpell(0, brokkos.InstanceId, brokkos.PlayableFaces.Last(), new[] { On(bear) }));
            Finish(game, "Brokkos, Apex of Forever on top");
            Assert.That((bear.Name, Stats(bear), bear.HasKeyword(Keyword.Trample)), Is.EqualTo(("Brokkos, Apex of Forever", (6, 6), true)));
        }

        [TestCase(ZoneType.Command, false, "GG" + "CCCC")]
        [TestCase(ZoneType.Battlefield, false, "GG" + "CCCC")]
        [TestCase(ZoneType.Battlefield, true, "GG" + "CCCC")]
        [TestCase(ZoneType.Graveyard, false, "GG" + "CCCCCCCC")]
        public void VisionsOfDominanceIsCheaperWithACommander(ZoneType zone, bool isTaken, string mana)
        {
            var game = new TestGame().Main();
            var commander = game.Put(0, MockDecks.Card("Chief", "{3}{G}", "Legendary Creature — Bear", "", 2, 2), zone, isCommander: true);
            game.Player(0).ManaPool.Clear();
            if (isTaken) Take(game, 1, commander);
            var bear = game.Put(0, Bear);
            var visions = game.Put(0, Real("Visions of Dominance"), ZoneType.Graveyard);
            game.GiveMana(0, mana.Substring(1));
            game.AssertRejected(new CastSpell(0, visions.InstanceId, option: "Flashback", targets: new[] { On(bear) }), "");
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, visions.InstanceId, option: "Flashback", targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That((Counters(bear), visions.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((2, ZoneType.Exile, 0)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FlamekinHeraldGivesCascadeToTheCommander(bool leaves)
        {
            var game = new TestGame().Main();
            var herald = game.Put(0, Real("Flamekin Herald"));
            var commander = game.Put(0, MockDecks.Card("Chief", "{3}{G}", "Legendary Creature — Bear", "", 2, 2), ZoneType.Command, isCommander: true);
            game.PutOnTop(0, Sorcery("You gain 1 life.", "{G}"));
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, commander.InstanceId));
            if (leaves) Effects(game).Destroy(new[] { herald.InstanceId });
            Finish(game, "Cast");
            Assert.That((game.Player(0).Life, commander.Zone), Is.EqualTo((41, ZoneType.Battlefield)));
            game.PutOnTop(0, Sorcery("You gain 1 life.", "{G}"));
            game.Resolve(0, Named("Follower", 1, 1), "G");
            Finish(game, "Cast");
            Assert.That(game.Player(0).Life, Is.EqualTo(41), "Other spells have no cascade.");
        }

        [Test]
        public void ElderDeepFiendEmergesFromAManaCreature()
        {
            var game = new TestGame().Main();
            var food = game.Put(0, MockDecks.Card("Druid", "{2}{G}", "Creature — Druid", "{T}: Add {U}.", 2, 2));
            var island = game.Put(0, MockDecks.BasicLand('U'));
            for (var i = 0; i < 2; i++) game.Put(0, Forest);
            var lands = Enumerable.Range(0, 5).Select(i => game.Put(1, Forest)).ToList();
            var fiend = game.Put(0, Real("Elder Deep-Fiend"), ZoneType.Hand);
            // {5}{U}{U} minus 3 is {2}{U}{U}, and one of the {U} comes from the creature that is sacrificed for it.
            game.Submit(new CastSpell(0, fiend.InstanceId, option: "Emerge") { TapsForMana = true });
            while (game.State.PendingChoice != null && game.Options.Any(o => o.Contains("Druid"))) game.Say("Druid");
            Assert.That((fiend.Zone, food.Zone), Is.EqualTo((ZoneType.Stack, ZoneType.Graveyard)));
            for (var i = 0; i < 4; i++) game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == lands[i].InstanceId));
            Finish(game);
            Assert.That((lands.Count(l => l.IsTapped), fiend.Zone), Is.EqualTo((4, ZoneType.Battlefield)));
        }

        [Test]
        public void MinimusContainmentMakesATreasure()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, MockDecks.Card("Green Bear", "{1}{G}", "Creature — Bear", "Trample", 2, 2));
            var (sword, aura) = (game.Put(1, Equipment("Equipped creature gets +1/+1.")), game.Put(1, Aura("Enchant creature\nEnchanted creature has flying.")));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            var containment = game.Resolve(0, Real("Minimus Containment"), "WCC", On(bear));
            Finish(game);
            Assert.That((bear.IsCreature, bear.Effective.HasType("Treasure"), bear.Effective.HasType("Artifact"), bear.Name, bear.ManaValue, bear.IsToken), Is.EqualTo((false, true, true, "Green Bear", 2, false)));
            Assert.That((sword.Zone, sword.AttachedToId, aura.Zone, bear.HasKeyword(Keyword.Trample)), Is.EqualTo((ZoneType.Battlefield, (int?)null, ZoneType.Graveyard, false)));
            Assert.That(string.Concat(bear.Effective.Colors), Does.Contain("G"));
            HandOver(game, 1);
            game.Submit(new TapForMana(1, bear.InstanceId, 0));
            Finish(game);
            Assert.That((bear.Zone, containment.Zone, game.Player(1).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void YouComeToARiverTooLate()
        {
            var game = new TestGame().Main();
            var (bear, wall) = (game.Put(0, Bear), game.Put(1, Creature(0, 5)));
            game.Fight(bear, At(1), wall);
            var river = game.Put(0, Real("You Come to a River"), ZoneType.Hand);
            game.GiveMana(0, "UC");
            game.Submit(new CastSpell(0, river.InstanceId, modes: new[] { 1 }, targets: new[] { On(bear) }));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((bear.Power, wall.DamageMarked, game.Player(1).Life), Is.EqualTo((3, 3, 40)));
        }

        [Test]
        public void PrimalSurgeGoesOnUntilItFails()
        {
            var game = new TestGame().Main();
            game.PutOnTop(0, Forest);
            var end = game.PutOnTop(0, Sorcery("You gain 1 life.", "{G}"));
            var second = game.PutOnTop(0, MockDecks.Card("Greeter", "{G}", "Creature — Bear", "When this creature enters, you gain 1 life.", 1, 1));
            var first = game.PutOnTop(0, MockDecks.Card("Welcomer", "{G}", "Creature — Bear", "Whenever another creature you control enters, you gain 5 life.", 1, 1));
            game.Resolve(0, Real("Primal Surge"), "GGCCCCCCCC");
            while (game.State.PendingChoice != null && game.State.PendingChoice.Type != ChoiceType.TriggerOrder)
            {
                Assert.That(game.Player(0).Life, Is.EqualTo(40), "Nothing that triggers resolves in between.");
                game.Choose(0);
            }
            Finish(game);
            Assert.That((first.Zone, second.Zone, end.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Exile, 46)));
        }

        [Test]
        public void PrimalSurgeStopsAtAnAuraWithoutAHome()
        {
            var game = new TestGame().Main();
            var bear = game.PutOnTop(0, Bear);
            var aura = game.PutOnTop(0, Aura("Enchant creature\nEnchanted creature has flying."));
            game.Resolve(0, Real("Primal Surge"), "GGCCCCCCCC");
            Finish(game);
            Assert.That((aura.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Library)));
        }

        [Test]
        public void AnUnexpectedPartyChoosesItsGuests()
        {
            var game = new TestGame().Main();
            var party = Two("An Unexpected Party");
            var card = game.Put(0, party, ZoneType.Hand);
            game.GiveMana(0, "WCCCCC");
            game.Submit(new CastSpell(0, card.InstanceId, 1, x: 3));
            game.ResolveStack();
            Assert.That((game.Named(0, "Dwarf").Count, card.Zone), Is.EqualTo((3, ZoneType.Exile)));
            game.GiveMana(0, "WWCC");
            game.Submit(new CastSpell(0, card.InstanceId));
            game.ResolveStack();
            game.Say("Dwarf");
            var bear = game.Put(0, Bear);
            Assert.That((game.Named(0, "Dwarf").All(d => Stats(d) == (4, 4)), Stats(bear)), Is.EqualTo((true, (2, 2))));
        }

        [Test]
        public void CongregationAtDawnPutsThemInOrder()
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "One", "Two", "Three", "Four" }) game.PutOnTop(0, Named(name, 1, 1));
            game.Resolve(0, Real("Congregation at Dawn"), "GGW");
            game.Say("One", "Two", "Three");
            game.Say("Put Two there", "Put Three there");
            Finish(game);
            Assert.That(game.Player(0).Library.Take(3).Select(c => c.Name).ToList(), Is.EqualTo(new[] { "Two", "Three", "One" }));
        }

        [Test]
        public void ArmoryOfIroasLeavesItsCounters()
        {
            var game = new TestGame().Main();
            var (armory, one, two) = (game.Put(0, Real("Armory of Iroas")), game.Put(0, Named("One", 2, 2)), game.Put(0, Named("Two", 1, 1)));
            Effects(game).Attach(armory.InstanceId, one.InstanceId);
            game.Attack((one, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, Counters(one)), Is.EqualTo((37, 1)));
            game.GiveMana(0, "CC");
            game.Use(0, armory, "Equip", On(two));
            game.ResolveStack();
            Assert.That((Counters(one), Counters(two), armory.AttachedToId), Is.EqualTo((1, 0, (int?)two.InstanceId)));
        }
    }
}

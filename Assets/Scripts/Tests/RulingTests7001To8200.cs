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
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Cards that ask what happened earlier in the turn: crimes, and what has entered the battlefield. They follow the official texts and rulings.
    /// </summary>
    public sealed class EarlierThisTurnTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string cost, string type, int power = 2, int toughness = 2) => MockDecks.Creature(type.Split(' ').Last(), cost, type, power, toughness);
        private static string Zones(params CardInstance[] cards) => string.Join(" ", cards.Select(c => c.Zone));
        private static string Sizes(params CardInstance[] cards) => string.Join(" ", cards.Select(c => $"{c.Power}/{c.Toughness}"));
        private static CardInstance InHand(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Hand);
        private static CardInstance InGraveyard(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Graveyard);
        private static readonly CardDefinition ReturnAll = Sorcery("Return all creature cards from your graveyard to the battlefield.");
        private static readonly CardDefinition Sneeze = Instant("Target player gains 1 life.");

        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static void PassTo(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static void PlayLand(TestGame game, int player = 0) => game.Submit(new PlayLand(player, InHand(game, Forest, player).InstanceId));

        /// <summary>Lets a permanent enter without being cast, so that the test does not need mana for it.</summary>
        private static CardInstance Enter(TestGame game, CardDefinition card, int player = 0)
        {
            var instance = InGraveyard(game, card, player);
            game.Engine.Run(() =>
            {
                foreach (var _ in ((IGameEffects)game.Engine).PutOntoBattlefield(instance.InstanceId, player, false)) { }
                game.State.Decision = DecisionType.None;
            });
            return instance;
        }

        private static bool CanCast(TestGame game, CardInstance card, params GameTarget[] targets) => ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, targets: targets)) == null;

        // ---------------------------------------------------------------- Crimes

        [Test]
        public void ACrimeCountsAsSoonAsTheSpellIsCast()
        {
            // "As soon as you're finished casting the spell, activating the ability, or putting the triggered ability on the stack, you've committed a crime."
            var game = EmptyHands();
            var (vigilante, buster) = (game.Put(0, Real("Omenport Vigilante")), game.Put(0, Real("Slickshot Vault-Buster")));
            game.Resolve(0, Sneeze, "G", GameTarget.Player(0));
            Assert.That((vigilante.HasKeyword(Keyword.DoubleStrike), Sizes(buster)), Is.EqualTo((false, "1/4")), "Your own things are no crime.");
            var spell = game.Cast(0, Sneeze, "G", GameTarget.Player(1));
            Assert.That((vigilante.HasKeyword(Keyword.DoubleStrike), Sizes(buster)), Is.EqualTo((true, "3/4")));
            PassTo(game, 1);
            game.Cast(1, Counterspell, "UU", On(spell));
            game.ResolveStack();
            Assert.That((spell.Zone, Sizes(buster)), Is.EqualTo((ZoneType.Graveyard, "3/4")));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((vigilante.HasKeyword(Keyword.DoubleStrike), Sizes(buster)), Is.EqualTo((false, "1/4")));
        }

        [Test]
        public void ACrimeOfAnOpponentDoesNotCount()
        {
            var game = EmptyHands();
            var buster = game.Put(0, Real("Slickshot Vault-Buster"));
            PassTo(game, 1);
            game.Resolve(1, Sneeze, "G", GameTarget.Player(0));
            Assert.That(Sizes(buster), Is.EqualTo("1/4"));
        }

        [Test]
        public void ACardInAnOpponentsGraveyardIsAVictimToo()
        {
            var game = EmptyHands();
            var buster = game.Put(0, Real("Slickshot Vault-Buster"));
            var (mine, theirs) = (InGraveyard(game, Bear), InGraveyard(game, Bear, 1));
            var exile = Instant("Exile target card from a graveyard.");
            game.Resolve(0, exile, "G", On(mine));
            Assert.That(Sizes(buster), Is.EqualTo("1/4"));
            game.Resolve(0, exile, "G", On(theirs));
            Assert.That(Sizes(buster), Is.EqualTo("3/4"));
        }

        [Test]
        public void SeizeTheSecretsIsCheaperAfterACrime()
        {
            var game = EmptyHands();
            var secrets = InHand(game, Real("Seize the Secrets"));
            game.GiveMana(0, "UC");
            Assert.That(CanCast(game, secrets), Is.False);
            var more = game.Player(0).ManaPool.Total;
            game.Resolve(0, Sneeze, "G", GameTarget.Player(1));
            Assert.That((more, CanCast(game, secrets)), Is.EqualTo((2, true)));
            game.Submit(new CastSpell(0, secrets.InstanceId));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).ManaPool.Total), Is.EqualTo((2, 0)));
        }

        [Test]
        public void TakeForARideNeedsACrimeToBeFast()
        {
            var game = EmptyHands();
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            var ride = InHand(game, Real("Take for a Ride"));
            game.GiveMana(0, "RCC");
            Assert.That(CanCast(game, ride, On(bear)), Is.False);
            bear.IsTapped = true;
            game.Cast(0, Sneeze, "G", GameTarget.Player(1));
            Assert.That(CanCast(game, ride, On(bear)), Is.True, "Even while the first spell is still on the stack.");
            game.Submit(new CastSpell(0, ride.InstanceId, targets: new[] { On(bear) }));
            game.PassAround();
            Assert.That((bear.ControllerId, bear.IsTapped, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((0, false, true)));
        }

        [Test]
        public void NimbleBrigandHasToBeQuick()
        {
            // "Once Nimble Brigand has been blocked, committing a crime won't cause Nimble Brigand to become unblocked."
            foreach (var isEarly in new[] { true, false })
            {
                var game = EmptyHands();
                var (brigand, bear) = (game.Put(0, Real("Nimble Brigand")), game.Put(1, Bear));
                if (isEarly) game.Resolve(0, Sneeze, "G", GameTarget.Player(1));
                game.Attack((brigand, GameTarget.Player(1)));
                if (isEarly)
                {
                    game.AdvanceTo(TurnStep.EndOfCombat, 0);
                    game.ResolveStack();
                    Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((40, 1)), "One more from the spell and one less from the damage.");
                    continue;
                }
                game.PassAround();
                game.Submit(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, brigand.InstanceId)));
                game.Resolve(0, Sneeze, "G", GameTarget.Player(1));
                game.AdvanceTo(TurnStep.EndOfCombat, 0);
                Assert.That((game.Player(1).Life, brigand.DamageMarked), Is.EqualTo((41, 2)));
            }
        }

        [Test]
        public void ServantOfTheStingerFindsACardAfterACrime()
        {
            foreach (var isCriminal in new[] { true, false })
            {
                var game = EmptyHands();
                var servant = game.Put(0, Real("Servant of the Stinger"));
                game.PutOnTop(0, LightningBolt);
                if (isCriminal) game.Resolve(0, Sneeze, "G", GameTarget.Player(1));
                game.Attack((servant, GameTarget.Player(1)));
                game.AdvanceTo(TurnStep.CombatDamage, 0);
                game.ResolveStack();
                if (isCriminal)
                {
                    game.Say("Sacrifice this", "Lightning Bolt");
                    game.ResolveStack();
                }
                Assert.That((game.State.PendingChoice == null, Zones(servant), game.Player(0).Hand.Count), Is.EqualTo((true, isCriminal ? "Graveyard" : "Battlefield", isCriminal ? 1 : 0)));
            }
        }

        [Test]
        public void OkoDiscardsLessAfterACrime()
        {
            foreach (var isCriminal in new[] { true, false })
            {
                var game = EmptyHands();
                var oko = game.Put(0, Real("Oko, the Ringleader"));
                if (isCriminal) game.Resolve(0, Sneeze, "G", GameTarget.Player(1));
                game.Submit(new ActivateAbility(0, oko.InstanceId, 0));
                game.ResolveStack();
                while (game.State.PendingChoice != null) game.Choose(0);
                Assert.That((game.Player(0).Hand.Count, oko.Loyalty), Is.EqualTo((isCriminal ? 1 : 0, 4)));
            }
        }

        [Test]
        public void OkoBecomesACreatureOnlyForTheTurn()
        {
            // "While Oko is a copy of a creature, he isn't a planeswalker."
            var game = EmptyHands();
            var (oko, giant, mine) = (game.Put(0, Real("Oko, the Ringleader")), game.Put(1, Creature("{4}", "Giant", 5, 5)), game.Put(0, Creature("{2}", "Ogre", 4, 3)));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            if (game.State.PendingChoice != null)
            {
                Assert.That(string.Join(" | ", game.Options), Does.Not.Contain("Giant"));
                game.Say("Ogre");
            }
            game.ResolveStack();
            Assert.That((oko.Name, Sizes(oko), oko.HasKeyword(Keyword.Hexproof), oko.Effective.HasType("Planeswalker")), Is.EqualTo(("Ogre", "4/3", true, false)));
            game.Resolve(0, LightningBolt, "R", GameTarget.Player(1));
            Assert.That(oko.Loyalty, Is.EqualTo(3), "Nothing has changed its counters.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((oko.Name, oko.Effective.HasType("Planeswalker"), oko.HasKeyword(Keyword.Hexproof), giant.Zone, mine.Zone),
                Is.EqualTo(("Oko, the Ringleader", true, false, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void OkoCopiesEverythingElse()
        {
            var game = EmptyHands();
            var oko = game.Put(0, Real("Oko, the Ringleader"));
            ((IGameEffects)game.Engine).AddCounters(oko.InstanceId, CounterType.Loyalty, 3);
            game.Put(0, Bear);
            game.Put(0, MockDecks.Card("Rock", "{2}", "Artifact", ""));
            game.Put(0, Forest);
            var last = oko.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("For each other nonland permanent"));
            game.Submit(new ActivateAbility(0, oko.InstanceId, last));
            game.ResolveStack();
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Rock").Count, game.Named(0, "Forest").Count, game.Named(0, "Oko, the Ringleader").Count), Is.EqualTo((2, 2, 1, 1)));
        }

        // ---------------------------------------------------------------- What has entered

        [Test]
        public void TrapsAreCheapWhenAnOpponentHadSomethingEnter()
        {
            // "Whiplash Trap" needs two creatures, and they do not have to be there any more. The targets may be any creatures.
            var game = EmptyHands();
            var old = new[] { game.Put(1, Bear), game.Put(0, Bear) };
            var whiplash = InHand(game, Real("Whiplash Trap"));
            var targets = old.Select(c => On(c)).ToArray();
            bool IsCheap() => CanCast(game, whiplash, targets);
            game.GiveMana(0, "U");
            Assert.That(IsCheap(), Is.False);
            var first = Enter(game, Creature("{1}", "Elf"), 1);
            Enter(game, Creature("{1}", "Goblin"), 0);
            Assert.That(IsCheap(), Is.False);
            Enter(game, Creature("{1}", "Snake"), 1);
            game.Engine.MoveCard(first, ZoneType.Exile);
            game.Submit(new CastSpell(0, whiplash.InstanceId, targets: targets));
            game.ResolveStack();
            Assert.That(Zones(old), Is.EqualTo("Hand Hand"));
        }

        [TestCase("Baloth Cage Trap", "GC", "Artifact", true)]
        [TestCase("Baloth Cage Trap", "GC", "Enchantment", false)]
        [TestCase("Lavaball Trap", "RRCCC", "Land", true)]
        [TestCase("Permafrost Trap", "U", "Creature — Elf", true)]
        [TestCase("Permafrost Trap", "U", "Creature — Human", false)]
        public void OtherTrapsLookForOtherThings(string name, string mana, string type, bool fits)
        {
            var game = EmptyHands();
            var trap = InHand(game, Real(name));
            game.Put(1, Forest);
            game.Put(1, Bear);
            game.GiveMana(0, mana);
            bool IsCheap() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == trap.InstanceId);
            Assert.That(IsCheap(), Is.False);
            var thing = type == "Land" ? Forest : MockDecks.Card("Thing", type.EndsWith("Elf") ? "{G}" : "{W}", type, "", type.StartsWith("Creature") ? 1 : (int?)null, type.StartsWith("Creature") ? 1 : (int?)null);
            Enter(game, thing, 1);
            if (type == "Land")
            {
                Assert.That(IsCheap(), Is.False, "It takes two.");
                Enter(game, thing, 1);
            }
            Assert.That(IsCheap(), Is.EqualTo(fits));
        }

        [Test]
        public void PermafrostTrapKeepsCreaturesTapped()
        {
            var game = EmptyHands();
            var bears = new[] { game.Put(1, Bear), game.Put(1, Bear) };
            game.Resolve(0, Real("Permafrost Trap"), "UUCC", On(bears[0]));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(bears[0].IsTapped, Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(bears[0].IsTapped, Is.False);
        }

        [TestCase(false, 1)]
        [TestCase(true, 3)]
        public void SearingBlazeLooksForALandAsItResolves(bool hasLand, int damage)
        {
            var game = EmptyHands();
            var wall = game.Put(1, Creature("{1}", "Wall", 0, 9));
            game.Cast(0, Real("Searing Blaze"), "RR", GameTarget.Player(1), On(wall));
            if (hasLand) Enter(game, Forest);
            game.ResolveStack();
            Assert.That((40 - game.Player(1).Life, wall.DamageMarked), Is.EqualTo((damage, damage)));
        }

        [Test]
        public void SearingBlazeNeedsBothTargetsButMayLoseOne()
        {
            var game = EmptyHands(3);
            var blaze = InHand(game, Real("Searing Blaze"));
            game.GiveMana(0, "RR");
            var (mine, other) = (game.Put(0, Bear), game.Put(2, Bear));
            Assert.That(CanCast(game, blaze, GameTarget.Player(1)), Is.False);
            Assert.That(CanCast(game, blaze, GameTarget.Player(1), On(other)), Is.False, "The creature has to belong to that player.");
            Assert.That(CanCast(game, blaze, GameTarget.Player(0), On(mine)), Is.True);

            // "If either target is illegal by the time Searing Blaze resolves, it still deals damage to the other target."
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: new[] { GameTarget.Player(2), On(other) }));
            game.Cast(0, Instant("Return target creature to its owner's hand."), "G", On(other));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, other.Zone), Is.EqualTo((39, ZoneType.Hand)));
        }

        [Test]
        public void SearingBlazeCanHitAPlaneswalkerAndACreatureOfItsController()
        {
            var game = EmptyHands(3);
            var (oko, bear, other) = (game.Put(1, Real("Oko, the Ringleader")), game.Put(1, Creature("{1}", "Wall", 0, 9)), game.Put(2, Bear));
            var blaze = InHand(game, Real("Searing Blaze"));
            game.GiveMana(0, "RR");
            Assert.That(CanCast(game, blaze, On(oko), On(other)), Is.False);
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: new[] { On(oko), On(bear) }));
            game.ResolveStack();
            Assert.That((oko.Loyalty, bear.DamageMarked, game.Player(1).Life), Is.EqualTo((2, 1, 40)));
        }

        [Test]
        public void TunnelIgnusPunishesTheSecondLand()
        {
            var game = EmptyHands();
            game.Put(0, Real("Tunnel Ignus"));
            Enter(game, Forest);
            Enter(game, Forest);
            var first = Enter(game, Forest, 1);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 40)));
            game.Engine.MoveCard(first, ZoneType.Exile);
            Enter(game, Forest, 1);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "It doesn't matter if that other land is still on the battlefield.");
        }

        [Test]
        public void TunnelIgnusSeesLandsThatEnterTogether()
        {
            // "Tunnel Ignus's ability triggers that many times, even if no other lands had entered the battlefield under that player's control earlier in the turn."
            var game = EmptyHands();
            game.Put(0, Real("Tunnel Ignus"));
            for (var i = 0; i < 3; i++) InGraveyard(game, Forest, 1);
            PassTo(game, 1);
            game.Resolve(1, Instant("Return all land cards from your graveyard to the battlefield."), "G");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(31));
        }

        [Test]
        public void CleavingReaperRemembersAnAngelOfThisTurn()
        {
            var game = EmptyHands();
            var angel = Enter(game, Creature("{1}", "Angel"));
            game.Engine.MoveCard(angel, ZoneType.Exile);
            var reaper = InGraveyard(game, Real("Cleaving Reaper"));
            game.Use(0, reaper, "Return ");
            game.ResolveStack();
            Assert.That((reaper.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 37)));

            game.Engine.MoveCard(reaper, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            PassTo(game, 0);
            game.AssertRejected(new ActivateAbility(0, reaper.InstanceId, 0), "");
            Enter(game, Creature("{1}", "Angel"), 1);
            game.AssertRejected(new ActivateAbility(0, reaper.InstanceId, 0), "");
        }

        [Test]
        public void SaddledRimestagAndBellowingElkCountOnlyOthers()
        {
            var game = EmptyHands();
            var (stag, elk) = (Enter(game, Real("Saddled Rimestag")), game.Put(0, Real("Bellowing Elk")));
            Assert.That((Sizes(stag), elk.HasKeyword(Keyword.Trample), elk.HasKeyword(Keyword.Indestructible)), Is.EqualTo(("2/2", true, true)), "The stag is another creature for the elk.");
            var bear = Enter(game, Bear);
            Assert.That(Sizes(stag), Is.EqualTo("4/4"));
            game.Engine.MoveCard(bear, ZoneType.Exile);
            Enter(game, Bear);
            Assert.That(Sizes(stag), Is.EqualTo("4/4"), "Not more than that, and also when the other one is gone.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((Sizes(stag), elk.HasKeyword(Keyword.Trample)), Is.EqualTo(("2/2", false)));
            Enter(game, Bear, 1);
            Assert.That(Sizes(stag), Is.EqualTo("2/2"));
        }

        [Test]
        public void TheOtherCreatureMayHaveComeBefore()
        {
            var game = EmptyHands();
            game.Engine.MoveCard(Enter(game, Bear), ZoneType.Exile);
            Assert.That(Sizes(Enter(game, Real("Saddled Rimestag"))), Is.EqualTo("4/4"));
            var decoy = game.Put(0, Real("Zhalfirin Decoy"));
            var target = game.Put(1, Bear);
            game.Use(0, decoy, "Tap target creature", On(target));
            game.ResolveStack();
            Assert.That(target.IsTapped, Is.True);
        }

        [Test]
        public void ZhalfirinDecoyNeedsACreature()
        {
            var game = EmptyHands();
            var (decoy, target) = (game.Put(0, Real("Zhalfirin Decoy")), game.Put(1, Bear));
            Enter(game, Forest);
            Enter(game, Bear, 1);
            game.AssertRejected(new ActivateAbility(0, decoy.InstanceId, 0, new[] { On(target) }), "");
            Enter(game, Bear);
            game.Submit(new ActivateAbility(0, decoy.InstanceId, 0, new[] { On(target) }));
        }

        [TestCase(1, 0)]
        [TestCase(2, 1)]
        public void ParkHeightsPegasusNeedsTwoCreatures(int creatures, int cards)
        {
            var game = EmptyHands();
            var pegasus = game.Put(0, Real("Park Heights Pegasus"));
            for (var i = 0; i < creatures; i++) Enter(game, Bear);
            game.Attack((pegasus, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((38, cards)));
        }

        [Test]
        public void NimbleTrapfinderLooksAtTheTypeAsItEntered()
        {
            // "It doesn't apply if an entering object gained the type later in the turn."
            var game = EmptyHands();
            var trapfinder = Enter(game, Real("Nimble Trapfinder"));
            Assert.That(trapfinder.HasKeyword(Keyword.CannotBeBlocked), Is.False, "It is a Rogue, and not another one.");
            var bear = Enter(game, Bear);
            game.Resolve(0, Instant("Creatures you control are Wizards in addition to their other types until end of turn."), "G");
            Assert.That((bear.Effective.HasType("Wizard"), trapfinder.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo((true, false)));
            game.Engine.MoveCard(Enter(game, Creature("{1}", "Elf Warrior")), ZoneType.Exile);
            Assert.That(trapfinder.HasKeyword(Keyword.CannotBeBlocked), Is.True);
        }

        [Test]
        public void NimbleTrapfinderHelpsAFullParty()
        {
            var game = EmptyHands();
            var trapfinder = game.Put(0, Real("Nimble Trapfinder"));
            foreach (var type in new[] { "Cleric", "Warrior", "Human Wizard" }) game.Put(0, Creature("{1}", type));
            var bear = game.Put(0, Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.ResolveStack();
            game.Engine.MoveCard(trapfinder, ZoneType.Exile);
            game.Attack((bear, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- A player and a creature of theirs

        [Test]
        public void ChandraMayLeaveTheCreatureOut()
        {
            var game = EmptyHands(3);
            var chandra = game.Put(0, Real("Chandra, Pyromaster"));
            var (bear, other) = (game.Put(1, Creature("{1}", "Wall", 0, 4)), game.Put(2, Bear));
            game.AssertRejected(new ActivateAbility(0, chandra.InstanceId, 0, new[] { GameTarget.Player(1), On(other) }), "");
            game.Submit(new ActivateAbility(0, chandra.InstanceId, 0, new[] { GameTarget.Player(1), On(bear) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, bear.DamageMarked, bear.HasKeyword(Keyword.CannotBlock), chandra.Loyalty), Is.EqualTo((39, 1, true, 5)));

            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(bear.HasKeyword(Keyword.CannotBlock), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Submit(new ActivateAbility(0, chandra.InstanceId, 0, new[] { GameTarget.Player(2) }));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, other.DamageMarked), Is.EqualTo((39, 0)));
        }

        [Test]
        public void ChandraKeepsACreatureFromBlockingEvenWithoutDamage()
        {
            // "If the first ability resolves but the damage is prevented or redirected, the target creature still won't be able to block that turn."
            var game = EmptyHands();
            var (chandra, bear) = (game.Put(0, Real("Chandra, Pyromaster")), game.Put(1, Bear));
            game.Resolve(0, Instant("Prevent all damage that would be dealt this turn."), "G");
            game.Submit(new ActivateAbility(0, chandra.InstanceId, 0, new[] { GameTarget.Player(1), On(bear) }));
            game.ResolveStack();
            Assert.That((bear.DamageMarked, game.Player(1).Life, bear.HasKeyword(Keyword.CannotBlock)), Is.EqualTo((0, 40, true)));
        }

        [Test]
        public void ChandraCopiesACardThreeTimes()
        {
            var game = EmptyHands();
            var chandra = game.Put(0, Real("Chandra, Pyromaster"));
            ((IGameEffects)game.Engine).AddCounters(chandra.InstanceId, CounterType.Loyalty, 3);
            for (var i = 0; i < 8; i++) game.PutOnTop(0, Forest);
            var (bolt, other) = (game.PutOnTop(0, LightningBolt), game.PutOnTop(0, Counterspell));
            game.Submit(new ActivateAbility(0, chandra.InstanceId, 2));
            game.ResolveStack();
            game.Say("Lightning Bolt");
            for (var i = 0; i < 2; i++) game.Say("Cast Lightning Bolt", "P1");
            game.Say("Cast nothing");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, Zones(bolt, other)), Is.EqualTo((34, "Exile Exile")), "Two of three copies.");
        }

        [Test]
        public void ChandraLetsYouPlayTheTopCardThisTurn()
        {
            var game = EmptyHands();
            var chandra = game.Put(0, Real("Chandra, Pyromaster"));
            var land = game.PutOnTop(0, Forest);
            game.Submit(new ActivateAbility(0, chandra.InstanceId, 1));
            game.ResolveStack();
            Assert.That((land.Zone, land.IsFaceDown), Is.EqualTo((ZoneType.Exile, false)));
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SoulOfShandalarStrikesOnceMoreFromTheGraveyard()
        {
            var game = EmptyHands();
            var (soul, bear) = (game.Put(0, Real("Soul of Shandalar")), game.Put(1, Creature("{1}", "Wall", 0, 9)));
            game.GiveMana(0, "RRCCC");
            game.Use(0, soul, "{3}{R}{R}", GameTarget.Player(1), On(bear));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, bear.DamageMarked), Is.EqualTo((37, 3)));

            game.Engine.MoveCard(soul, ZoneType.Graveyard);
            game.GiveMana(0, "RRCCC");
            game.Use(0, soul, "Exile ", GameTarget.Player(1));
            Assert.That(soul.Zone, Is.EqualTo(ZoneType.Exile), "That is part of the cost.");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, bear.DamageMarked), Is.EqualTo((34, 3)));
        }
    }
}

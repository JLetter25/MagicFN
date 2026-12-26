using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Spells and abilities that change hands or are copied, and cards that are exiled with something.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Shield => MockDecks.Card("Shield", "{W}", "Enchantment", "You have hexproof.");
        private static CardDefinition Fork => MockDecks.Card("Fork", "{R}", "Instant", "Copy target instant or sorcery spell. You may choose new targets for the copy.");

        /// <summary>What a spell or ability on the stack targets.</summary>
        private static List<GameTarget> Aims(StackItem item) => item.Targets.Where(t => !t.IsNone).ToList();

        /// <summary>Whether a target is this player or something that they control.</summary>
        private static bool IsOnSideOf(TestGame game, GameTarget target, int player) => target.PlayerId is int id ? id == player : game.State.GetCard(target.CardId.Value).ControllerId == player;

        // ---------------------------------------------------------------- Valki, God of Lies

        [Test]
        public void ValkiKeepsACreatureOfEachHandUntilHeLeaves()
        {
            var game = Start(3);
            var (bear, bolt) = (game.Put(1, TestGame.Bear, ZoneType.Hand), game.Put(1, Bolt, ZoneType.Hand));
            var (small, large) = (game.Put(2, Creature("Small", "{G}", 1, 1), ZoneType.Hand), game.Put(2, Creature("Large", "{4}{G}", 5, 5), ZoneType.Hand));
            var valki = game.Resolve(0, Faces("Valki, God of Lies"), "BC");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((0, 2)), "you choose, and only among creature cards");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand), "they are exiled at the same time");
            game.Say("Large");
            Assert.That(new[] { bear, bolt, small, large }.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Hand, ZoneType.Hand, ZoneType.Exile }));
            game.Resolve(0, Doom, "B", On(valki));
            Assert.That(new[] { bear, small, large }.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void ValkiExilesNothingWhenHeHasLeftAlready()
        {
            var game = Start(2);
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            var valki = game.Resolve(0, Faces("Valki, God of Lies"), "BC");
            game.Resolve(0, Doom, "B", On(valki));
            game.ResolveStack();
            Assert.That((valki.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
            Assert.That(game.Engine.Log, Has.Some.Contains("P1's hand: Bear"), "it is revealed all the same");
        }

        [Test]
        public void ValkiBecomesACardThatHeHasExiled()
        {
            var game = Start(3);
            var (two, five) = (game.Put(1, MockDecks.Card("Two", "{1}{G}", "Creature — Bear", "Trample", 2, 3), ZoneType.Hand), game.Put(2, Creature("Five", "{4}{G}", 5, 6), ZoneType.Hand));
            game.Put(1, Creature("Other", "{1}{G}", 7, 7), ZoneType.Exile);
            var valki = game.Resolve(0, Faces("Valki, God of Lies"), "BC");
            Answer(game);
            Add(game, valki, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "CCCCCCCCCCC");
            // Nothing has mana value 4, so nothing happens.
            game.Submit(new ActivateAbility(0, valki.InstanceId, 0, x: 4));
            game.ResolveStack();
            Assert.That(valki.Name, Is.EqualTo("Valki, God of Lies"));
            // The ability can be used again in response. The first one resolves last.
            game.Submit(new ActivateAbility(0, valki.InstanceId, 0, x: 2));
            game.Submit(new ActivateAbility(0, valki.InstanceId, 0, x: 5));
            game.PassAround();
            Assert.That((valki.Name, valki.Power, valki.Toughness), Is.EqualTo(("Five", 6, 7)));
            Assert.That(valki.Effective.Activated.Any(), Is.False, "he copies what is printed on the card");
            game.PassAround();
            Assert.That((valki.Name, valki.Power, valki.Toughness, valki.HasKeyword(Keyword.Trample)), Is.EqualTo(("Two", 3, 4, true)));
            Assert.That(FindAttackError(game, 0, (valki, At(1))), Is.Not.Null, "he has only just come");
            // He is still the permanent that has exiled the cards.
            game.Resolve(0, Doom, "B", On(valki));
            Assert.That((two.Zone, five.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        private static CardInstance CastTibalt(TestGame game)
        {
            var card = game.Put(0, Faces("Valki, God of Lies"), ZoneType.Hand);
            game.GiveMana(0, "BRCCCCC");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 1));
            game.ResolveStack();
            return card;
        }

        [Test]
        public void TibaltsEmblemIsAboutTheCardsOfThatTibalt()
        {
            var game = Start(3);
            var (bear, meadow, bolt) = (game.PutOnTop(1, TestGame.Bear), game.PutOnTop(2, Land()), game.PutOnTop(0, Bolt));
            var tibalt = CastTibalt(game);
            Assert.That((tibalt.Name, tibalt.GetCounters(CounterType.Loyalty)), Is.EqualTo(("Tibalt, Cosmic Impostor", 5)));
            Assert.That(game.Player(0).CommandZone.Count(c => c.IsEmblem), Is.EqualTo(1), "it is there as soon as he is");
            Loyalty(game, tibalt, 0);
            game.ResolveStack();
            Assert.That(new[] { bear, meadow, bolt }.Select(c => (c.Zone, c.IsHidden)), Is.All.EqualTo((ZoneType.Exile, false)));
            // Any mana pays, but the times and the number of lands are the usual ones.
            game.GiveMana(0, "WW");
            Assert.That((CanPlay(game, 0, bear), CanPlay(game, 0, meadow), CanPlay(game, 0, bolt)), Is.EqualTo((true, true, true)));
            game.Submit(new PlayLand(0, meadow.InstanceId));
            Assert.That((meadow.ControllerId, meadow.OwnerId), Is.EqualTo((0, 2)));
            game.Cast(0, Insight, "U");
            Assert.That((CanPlay(game, 0, bear), CanPlay(game, 0, bolt)), Is.EqualTo((false, true)));
            game.ResolveStack();
            // It goes on after he has left.
            game.Resolve(0, Doom, "B", On(tibalt));
            Assert.That(tibalt.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            // Another Tibalt has an emblem of his own.
            var second = CastTibalt(game);
            Assert.That(game.Player(0).CommandZone.Count(c => c.IsEmblem), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var other = game.PutOnTop(1, Land());
            Loyalty(game, second, 0);
            game.ResolveStack();
            Assert.That((other.Zone, CanPlay(game, 0, other)), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "R");
            Assert.That(CanPlay(game, 1, bolt), Is.False);
        }

        [Test]
        public void TibaltExilesPermanentsAndGraveyards()
        {
            var game = Start(3);
            var tibalt = CastTibalt(game);
            var bear = game.Put(1, TestGame.Bear);
            Loyalty(game, tibalt, 1, On(bear));
            game.ResolveStack();
            game.GiveMana(0, "RR");
            Assert.That((bear.Zone, CanPlay(game, 0, bear)), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, tibalt, CounterType.Loyalty, 7);
            Loyalty(game, tibalt, 2);
            game.ResolveStack();
            Assert.That((tibalt.GetCounters(CounterType.Loyalty), game.Player(0).ManaPool.Total), Is.EqualTo((1, 3)), "the mana comes even without any cards");

            // He has gone himself before the ability resolves, so he is exiled as well.
            game = Start(3);
            tibalt = CastTibalt(game);
            var graves = Enumerable.Range(0, 3).Select(p => game.Put(p, Bolt, ZoneType.Graveyard)).ToList();
            Add(game, tibalt, CounterType.Loyalty, 3);
            Loyalty(game, tibalt, 2);
            game.ResolveStack();
            Assert.That(graves.Append(tibalt).Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            Assert.That(graves.Append(tibalt).Select(c => CanPlay(game, 0, c)), Is.EqualTo(new[] { true, true, true, true }), "three red mana pay for each of them, and for Valki");
        }

        // ---------------------------------------------------------------- Chef's Kiss

        [Test]
        public void ChefsKissTurnsASpellAndItsCopyAround()
        {
            var seen = new HashSet<GameTarget>();
            for (var shuffles = 0; shuffles < 12; shuffles++)
            {
                var game = Start(3);
                var (mine, hers, his) = (game.Put(0, Creature("Mine", "{G}", 2, 9)), game.Put(1, Creature("Hers", "{G}", 2, 9)), game.Put(2, Creature("His", "{G}", 2, 9)));
                game.Pass();
                var bolt = game.Cast(1, Bolt, "R", At(0));
                game.Pass();
                game.Pass();
                game.State.Random.Next(100 + shuffles);
                for (var i = 0; i < shuffles; i++) game.State.Random.Next(7);
                game.Resolve(0, Real("Chef's Kiss"), "RRC", On(bolt));
                Assert.That(game.State.Stack.Select(i => (i.Name, i.ControllerId, i.IsCopy)), Is.EquivalentTo(new[] { ("Bolt", 0, false), ("Bolt", 0, true) }));
                var aims = game.State.Stack.SelectMany(Aims).ToList();
                Assert.That(aims.Count(t => !IsOnSideOf(game, t, 0)), Is.EqualTo(2));
                seen.UnionWith(aims);
                var life = game.State.Players.Select(p => p.Life).ToList();
                game.ResolveStack();
                Assert.That((game.Player(0).Life, mine.DamageMarked), Is.EqualTo((40, 0)));
                Assert.That(80 - game.Player(1).Life - game.Player(2).Life + hers.DamageMarked + his.DamageMarked, Is.EqualTo(6));
                Assert.That(bolt.Zone == ZoneType.Graveyard && game.Player(1).Graveyard.Contains(bolt), Is.True, "it still belongs to its owner");
            }
            Assert.That(seen.Count, Is.EqualTo(4), "both players and their creatures: it is random");
        }

        [Test]
        public void ChefsKissTakesSpellsWithOneTargetOnly()
        {
            var game = Start(2);
            var (one, two) = (game.Put(0, Creature("One", "{G}", 2, 2)), game.Put(1, Creature("Two", "{G}", 2, 2)));
            var card = game.Put(0, Bolt, ZoneType.Graveyard);
            var both = MockDecks.Card("Both", "{G}", "Instant", "Target creature gets +1/+0 until end of turn. Target creature gains haste until end of turn.");
            var kiss = game.Put(0, Real("Chef's Kiss"), ZoneType.Hand);
            game.GiveMana(0, "RRC");
            foreach (var (spell, mana, targets, isLegal) in new[]
            {
                (Insight, "U", new GameTarget[0], false), (Recall, "U", new[] { On(card) }, false), (both, "G", new[] { On(one), On(two) }, false),
                (Murder, "B", new[] { On(two) }, true), (both, "G", new[] { On(two), On(two) }, true)
            })
            {
                var cast = game.Cast(0, spell, mana, targets);
                Assert.That(FindError(game, 0, kiss, null, On(cast)) == null, Is.EqualTo(isLegal), spell.Name);
                Assert.That(FindError(game, 0, kiss, null, On(one)), Is.Not.Null);
                // A spell whose target has left targets nothing any more.
                if (spell != Murder) continue;
                game.Cast(0, Unsummon, "U", On(two));
                game.PassAround();
                Assert.That(FindError(game, 0, kiss, null, On(cast)), Is.Not.Null);
                game.Engine.MoveCard(two, ZoneType.Battlefield);
                Assert.That(FindError(game, 0, kiss, null, On(cast)), Is.Not.Null, "it is another object now");
            }
        }

        [Test]
        public void ChefsKissSelectsEachOfTheTargetsAnew()
        {
            var game = Start(2);
            var mine = game.Put(0, Creature("Mine", "{G}", 2, 2));
            var hers = Put(game, 1, 6, i => Creature("Hers" + i, "{G}", 2, 2));
            var both = MockDecks.Card("Both", "{G}", "Instant", "Target creature gets +1/+0 until end of turn. Target creature gains haste until end of turn.");
            // Your own spell will do as well.
            var spell = game.Cast(0, both, "G", On(mine), On(mine));
            game.Resolve(0, Real("Chef's Kiss"), "RRC", On(spell));
            var aims = game.State.Stack.Select(Aims).ToList();
            Assert.That(aims.Select(a => a.Count), Is.EqualTo(new[] { 2, 2 }));
            Assert.That(aims.SelectMany(a => a).All(t => hers.Any(o => On(o) == t)), Is.True);
            Assert.That(aims.SelectMany(a => a).Distinct().Count(), Is.GreaterThan(1), "each time that it says \"target\" it can be another one");
        }

        [Test]
        public void ChefsKissLeavesTargetsWhenThereAreNoOthers()
        {
            var game = Start(2);
            game.Put(1, Shield);
            var spike = MockDecks.Card("Spike", "{R}", "Instant", "Spike deals 3 damage to target player.");
            game.Pass();
            var spell = game.Cast(1, spike, "R", At(0));
            game.Pass();
            game.Resolve(0, Real("Chef's Kiss"), "RRC", On(spell));
            Assert.That(game.State.Stack.SelectMany(Aims), Is.EqualTo(new[] { At(0), At(0) }));
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 34, 40 }));

            // "Creature you control" is about your creatures now. The old target is not legal any more, and yours may not be chosen.
            game = Start(2);
            var (mine, hers) = (game.Put(0, Creature("Mine", "{G}", 2, 2)), game.Put(1, Creature("Hers", "{G}", 2, 2)));
            game.Pass();
            spell = game.Cast(1, MockDecks.Card("Grow Up", "{G}", "Instant", "Target creature you control gets +5/+5 until end of turn. Draw a card."), "G", On(hers));
            game.Pass();
            game.Resolve(0, Real("Chef's Kiss"), "RRC", On(spell));
            Assert.That(game.State.Stack.SelectMany(Aims), Is.EqualTo(new[] { On(hers), On(hers) }));
            game.ResolveStack();
            Assert.That((mine.Power, hers.Power, game.Player(0).Hand.Count, game.Player(1).Hand.Count, spell.Zone), Is.EqualTo((2, 2, 0, 0, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Sudden Substitution

        [Test]
        public void SuddenSubstitutionTradesASpellForACreature()
        {
            var game = Start(3);
            var (gift, mine, hers) = (game.Put(0, Creature("Gift", "{G}", 1, 1)), game.Put(0, Creature("Mine", "{G}", 2, 2)), game.Put(1, Creature("Hers", "{G}", 3, 3)));
            game.Pass();
            var murder = game.Cast(1, Murder, "B", On(mine));
            game.Pass();
            game.Pass();
            var creature = game.Put(0, Real("Sudden Substitution"), ZoneType.Hand);
            game.GiveMana(0, "UUCC");
            game.Submit(new CastSpell(0, creature.InstanceId, targets: new[] { On(murder), On(gift) }));
            Assert.That(CanPlay(game, 0, game.Put(0, Healing, ZoneType.Hand)), Is.False, "split second");
            game.PassAround();
            Assert.That((game.State.Stack[0].Name, game.State.Stack[0].ControllerId, gift.ControllerId, game.State.PendingChoice.PlayerId), Is.EqualTo(("Murder", 0, 1, 0)));
            game.Say("Hers");
            game.ResolveStack();
            Assert.That((mine.Zone, hers.Zone, gift.Zone, murder.Zone, murder.OwnerId), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard, 1)));
            // It lasts, and ends when the player who has got something leaves.
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(gift.ControllerId, Is.EqualTo(1));
            game.Submit(new Concede(1));
            Assert.That((gift.Zone, gift.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void SuddenSubstitutionWithoutAnExchangeStillLetsTheControllerChoose()
        {
            var game = Start(3);
            var (mine, hers, other) = (game.Put(0, Creature("Mine", "{G}", 2, 2)), game.Put(1, Creature("Hers", "{G}", 3, 3)), game.Put(2, Creature("Other", "{G}", 3, 3)));
            game.Pass();
            var murder = game.Cast(1, Murder, "B", On(mine));
            game.Pass();
            game.Pass();
            // She controls both of them.
            game.Resolve(0, Real("Sudden Substitution"), "UUCC", On(murder), On(hers));
            Assert.That((game.State.Stack[0].Name, game.State.Stack[0].ControllerId, hers.ControllerId, game.State.PendingChoice.PlayerId), Is.EqualTo(("Murder", 1, 1, 1)));
            game.Say("Other");
            game.ResolveStack();
            Assert.That((mine.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void ASpellThatWasTradedBecomesAPermanentOfItsNewController()
        {
            var game = Start(3);
            var gift = game.Put(0, Creature("Gift", "{G}", 1, 1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var rock = game.Cast(1, Rock, "CC");
            game.Pass();
            game.Pass();
            game.Resolve(0, Real("Sudden Substitution"), "UUCC", On(rock), On(gift));
            game.ResolveStack();
            Assert.That((rock.Zone, rock.ControllerId, rock.OwnerId, gift.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0, 1, 1)));
            game.Submit(new Concede(0));
            Assert.That((rock.Zone, rock.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)), "by default it belongs to whoever has cast it (110.2b)");

            // The same while the spell is still on the stack.
            game = Start(3);
            gift = game.Put(0, Creature("Gift", "{G}", 1, 1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            rock = game.Cast(1, Rock, "CC");
            game.Pass();
            game.Pass();
            game.Resolve(0, Real("Sudden Substitution"), "UUCC", On(rock), On(gift));
            game.Submit(new Concede(0));
            Assert.That((rock.Zone, game.State.Stack.Single().ControllerId), Is.EqualTo((ZoneType.Stack, 1)));
            game.ResolveStack();
            Assert.That((rock.Zone, rock.ControllerId, gift.HasLeftGame), Is.EqualTo((ZoneType.Battlefield, 1, true)));
        }

        // ---------------------------------------------------------------- Aboleth Spawn

        [Test]
        public void AbolethSpawnCopiesWhatACreatureTriggersAsItEnters()
        {
            var game = Start(2);
            game.Put(0, Real("Aboleth Spawn"));
            game.Put(1, MockDecks.Card("Warden", "{W}", "Creature — Human", "Whenever another creature enters, you gain 1 life.", 1, 1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, MockDecks.Card("Spitter", "{R}", "Creature — Lizard", "When this creature enters, it deals 2 damage to target opponent.", 1, 1), "R");
            game.Say("Warden: ");
            // The ability of the Warden is about another creature that enters, so nothing is copied for it.
            Assert.That(game.State.Stack.Select(i => i.Name), Is.EquivalentTo(new[] { "Spitter", "Warden", "Aboleth Spawn" }));
            Assert.That(game.State.Stack.Last().Name, Is.EqualTo("Aboleth Spawn"), "it goes on top of what it copies");
            game.PassAround();
            game.Choose(0);
            Assert.That(game.Options, Is.EqualTo(new[] { "Keep P0", "P1" }), "\"target opponent\" can be your opponent now");
            game.Say("P1");
            game.PassAround();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38 }), "the copy resolves first");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 38, 39 }));
        }

        [Test]
        public void AbolethSpawnIsAboutTheCreatureItself()
        {
            var game = Start(2);
            var spawn = game.Put(0, Real("Aboleth Spawn"));
            // Your own creatures do not count, and neither does what is no triggered ability.
            game.Resolve(0, MockDecks.Card("Friend", "{R}", "Creature — Human", "When this creature enters, you gain 5 life.", 1, 1), "R");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, MockDecks.Card("Grown", "{R}", "Creature — Human", "This creature enters with two +1/+1 counters on it.", 1, 1), "R");
            Assert.That((game.State.Stack.Count, game.State.PendingChoice), Is.EqualTo((0, (PendingChoice)null)));
            // "Whenever another creature enters" would be about others, but this is about the creature too. It has gone before anything resolves.
            game.Resolve(1, MockDecks.Card("Husk", "{R}", "Creature — Human", "Whenever this creature or another creature enters, you gain 4 life.", 0, 0), "R");
            Assert.That(game.State.Stack.Select(i => i.Name), Is.EqualTo(new[] { "Husk", "Aboleth Spawn" }));
            Answer(game, "Copy", "Yes");
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 49, 44 }));
            // The same in your own turn: it still goes on top (ruling).
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Pass();
            game.Resolve(1, MockDecks.Card("Sprite", "{R}", "Creature — Human", "Flash\nWhen this creature enters, choose one —\n• You gain 3 life.\n• You lose 2 life.", 1, 1), "R");
            game.Say("lose 2");
            Assert.That(game.State.Stack.Select(i => i.Name), Is.EqualTo(new[] { "Sprite", "Aboleth Spawn" }));
            game.PassAround();
            game.Choose(0);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 47, 42 }), "the copy has the same mode");
            Assert.That(spawn.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Stensian Sanguinist

        [Test]
        public void StensianSanguinistIsPreparedByDamageInThisCombat()
        {
            var game = Start(2);
            var (vampire, bear, other) = (game.Put(0, Faces("Stensian Sanguinist")), game.Put(0, TestGame.Bear), game.Put(0, Creature("Other", "{G}", 3, 3)));
            var wall = game.Put(1, Creature("Wall", "{G}", 0, 20));
            game.Attack((bear, At(1)), (other, At(1)));
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((bear.HasKeyword(Keyword.Deathtouch), other.HasKeyword(Keyword.Deathtouch), vampire.IsPrepared), Is.EqualTo((true, false, false)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, bear.InstanceId)));
            // Another creature deals the damage, so nothing happens. The next combat of the turn has its own ability.
            game.Cast(0, MockDecks.Card("Again", "{R}", "Instant", "After this phase, there is an additional combat phase."), "R");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((game.Player(1).Life, wall.Zone, vampire.IsPrepared), Is.EqualTo((37, ZoneType.Graveyard, false)));
            bear.IsTapped = other.IsTapped = false;
            game.Attack((bear, At(1)), (other, At(1)));
            game.Say("Other");
            game.ResolveStack();
            game.PassAround();
            game.PassAround();
            game.ResolveStack();
            Assert.That((game.Player(1).Life, vampire.IsPrepared), Is.EqualTo((32, true)));
        }

        // ---------------------------------------------------------------- Guff Rewrites History

        [Test]
        public void GuffRewritesHistoryGivesEachControllerASpell()
        {
            var meadows = Enumerable.Repeat(Land(), 30);
            var game = new TestGame(Enumerable.Range(0, 4).Select(_ => meadows)).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var (bear, glow, hers) = (game.Put(0, TestGame.Bear), game.Put(0, Glow), game.Put(1, Creature("Hers", "{4}{G}", 4, 4)));
            var stolen = game.Put(2, Creature("Stolen", "{G}", 1, 1));
            game.Resolve(0, Theft, "U", On(stolen));
            Effects(game).CreateTokens(3, TestGame.Bear, 1, false);
            var token = game.Named(3, "Bear").Single();
            var healing = game.PutOnTop(0, Healing);
            game.PutOnTop(0, Land());
            var sizes = game.State.Players.Select(p => p.Library.Count).ToList();
            var guff = game.Put(0, Real("Guff Rewrites History"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            Assert.That(FindError(game, 0, guff, null, On(bear), On(hers), GameTarget.None, On(token)), Is.Not.Null, "One of them has nothing, and it needs a target of each player (601.2c).");
            Effects(game).CreateTokens(2, TestGame.Bear, 1, false);
            var last = game.Named(2, "Bear").Single();
            Assert.That(FindError(game, 0, guff, null, On(glow), On(hers), On(last), On(token)), Is.Not.Null, "no enchantments");
            Assert.That(FindError(game, 0, guff, null, On(bear), GameTarget.None, On(last), On(token)), Is.Not.Null);
            game.Submit(new CastSpell(0, guff.InstanceId, targets: new[] { On(stolen), On(hers), On(last), On(token) }));
            game.PassAround();
            // You controlled the creature, and it goes to its owner. The question comes in turn order, when all have exiled their cards.
            Assert.That((stolen.Zone, healing.Zone, hers.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile)));
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Healing");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Hers");
            // The creature that you had stolen is the only one that its owner finds.
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            game.Say("Stolen");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, hers.Zone, hers.ControllerId, bear.Zone, stolen.Zone, stolen.ControllerId), Is.EqualTo((43, ZoneType.Battlefield, 1, ZoneType.Battlefield, ZoneType.Battlefield, 2)));
            // The last one has only lands and finds nothing.
            Assert.That(game.State.Players.Select(p => p.Library.Count), Is.EqualTo(new[] { sizes[0] - 1, sizes[1], sizes[2], sizes[3] }));
            Assert.That(game.State.Players.SelectMany(p => p.Exile).Count(c => c.Name == "Meadow" && c.CameFrom == ZoneType.Library), Is.EqualTo(0));
        }

        [Test]
        public void ACommanderThatIsShuffledAwayIsNotOnTop()
        {
            var places = new List<int>();
            for (var n = 0; n < 6; n++)
            {
                var game = Start(2);
                for (var i = 0; i < n; i++) game.State.Random.Next(9);
                var captain = game.Put(1, Creature("Captain", "{G}", 2, 2), isCommander: true);
                game.Resolve(0, MockDecks.Card("Lose It", "{U}", "Instant", "Shuffle target creature into its owner's library."), "U", On(captain));
                game.Choose(ChoiceType.CommanderRedirect, "Let it go", 1);
                Assert.That(captain.Zone, Is.EqualTo(ZoneType.Library));
                places.Add(game.Player(1).Library.ToList().IndexOf(captain));
            }
            Assert.That(places.Distinct().Count(), Is.GreaterThan(3), string.Join(", ", places));
        }

        // ---------------------------------------------------------------- Entreat the Angels

        [Test]
        public void EntreatTheAngelsChoosesXForItsMiracleCost()
        {
            var game = Start(2);
            var entreat = game.PutOnTop(0, Real("Entreat the Angels"));
            game.Cast(0, Insight, "U");
            game.GiveMana(0, "WWWWWW");
            game.PassAround();
            game.Say("Reveal");
            game.PassAround();
            // It is cast while its ability resolves, and X can be 4 at most.
            game.Say("Entreat");
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.Options.Max(o => o.Value)), Is.EqualTo((ChoiceType.X, 4)));
            game.Say("4");
            Assert.That((game.State.Stack.Single().X, entreat.ManaValue, game.Player(0).ManaPool.Total), Is.EqualTo((4, 11, 0)), "its mana value is that of {X}{X}{W}{W}{W}");
            game.ResolveStack();
            Assert.That(game.Named(0, "Angel").Count, Is.EqualTo(4));

            // For its mana cost X counts twice.
            var other = game.Put(0, Real("Entreat the Angels"), ZoneType.Hand);
            game.GiveMana(0, "WWWWWWW");
            game.Submit(new CastSpell(0, other.InstanceId, x: 2));
            game.ResolveStack();
            Assert.That((game.Named(0, "Angel").Count, game.Player(0).ManaPool.Total), Is.EqualTo((6, 0)));
        }

        [Test]
        public void MiracleWithXForAnEnchantmentThatHasItFromAminatou()
        {
            var game = Start(2);
            game.Put(0, Real("Aminatou, Veil Piercer"));
            game.PutOnTop(0, Real("The Meathook Massacre"));
            game.Cast(0, Insight, "U");
            game.GiveMana(0, "BBCC");
            game.PassAround();
            game.Say("Reveal");
            game.PassAround();
            game.Say("Meathook");
            // {X} is generic mana as well (107.4b), so {X}{B}{B} costs {4} less: two of the four mana are left for X, which is 6.
            Assert.That(game.State.PendingChoice.Options.Max(o => o.Value), Is.EqualTo(6));
            game.Say("6");
            Assert.That((game.State.Stack.Single().X, game.Player(0).ManaPool.Total), Is.EqualTo((6, 0)));
        }

        [Test]
        public void ForetellCostWithXThatDreamDevourerMakesCheaper()
        {
            var game = Start(2);
            game.Put(0, Real("Dream Devourer"));
            var beam = game.Put(0, MockDecks.Card("Beam", "{X}{R}", "Sorcery", "Beam deals X damage to any target."), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Use(0, beam, "Foretell");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "RC");
            var cast = new Func<int, CastSpell>(x => new CastSpell(0, beam.InstanceId, targets: new[] { At(1) }, x: x, option: "Foretell"));
            Assert.That(ActionRules.GetError(game.State, cast(4)), Is.Not.Null, "{X}{R} costs {2} less, so {C} is enough for an X of 3");
            game.Submit(cast(3));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).ManaPool.Total), Is.EqualTo((37, 0)));
        }

        // ---------------------------------------------------------------- Jade Orb of Dragonkind

        private static CardDefinition Drake => Creature("Drake", "{G}{G}", 2, 2, "Dragon");

        [Test]
        public void JadeOrbGivesItsDragonACounterAndHexproofUntilYourNextTurn()
        {
            var game = Start(2);
            var orb = game.Put(0, Real("Jade Orb of Dragonkind"));
            TakeMana(game, 0, orb);
            // The ability belongs to the mana, so the Orb does not have to be there any more.
            game.Resolve(0, Doom, "B", On(orb));
            Assert.That((orb.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 1)));
            var drake = game.Cast(0, Drake, "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "its ability is above the spell");
            game.ResolveStack();
            Assert.That((Counters(drake), drake.HasKeyword(Keyword.Hexproof), drake.Power), Is.EqualTo((1, true, 3)));
            Assert.That(CanPlay(game, 0, game.Put(0, Murder, ZoneType.Hand)), Is.False, "without mana");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "B");
            var murder = game.Put(1, Murder, ZoneType.Hand);
            Assert.That((drake.HasKeyword(Keyword.Hexproof), FindError(game, 1, murder, null, On(drake)) != null), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((Counters(drake), drake.HasKeyword(Keyword.Hexproof)), Is.EqualTo((1, false)));
        }

        [Test]
        public void EachManaOfJadeOrbGivesACounterAndItPaysForAnything()
        {
            var game = Start(2);
            game.Put(0, MockDecks.Card("Mirror Lake", "{G}", "Enchantment", "If you tap a permanent for mana, it produces twice as much of that mana instead."));
            TakeMana(game, 0, game.Put(0, Real("Jade Orb of Dragonkind")));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            var drake = game.Cast(0, Drake, "");
            game.ResolveStack();
            Assert.That((Counters(drake), drake.HasKeyword(Keyword.Hexproof)), Is.EqualTo((2, true)));

            // Another creature spell gets nothing from it, and the next Dragon neither.
            TakeMana(game, 0, game.Put(0, Real("Jade Orb of Dragonkind")));
            var bear = game.Resolve(0, Creature("Large Bear", "{G}{G}", 2, 2), "");
            var next = game.Resolve(0, Creature("Wyrm", "{G}", 2, 2, "Dragon"), "G");
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Hexproof), Counters(next), next.HasKeyword(Keyword.Hexproof)), Is.EqualTo((0, false, 0, false)));
        }

        // ---------------------------------------------------------------- Sunken Palace

        private static CardDefinition Zap => MockDecks.Card("Zap", "{U}", "Instant", "Zap deals 3 damage to any target.");

        /// <summary>Exiles seven cards from the graveyard of the first player for the {U} of the Palace.</summary>
        private static CardInstance TakeFromPalace(TestGame game)
        {
            var old = Put(game, 0, 7, i => Creature("Old" + i, "{G}", 1, 1), ZoneType.Graveyard);
            var palace = game.Put(0, Real("Sunken Palace"));
            game.GiveMana(0, "CU");
            game.Submit(ManaActions(game, 0, palace).Last());
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((old.Count(c => c.Zone == ZoneType.Exile), game.Player(0).ManaPool.Total, game.State.Stack.Count, palace.IsTapped), Is.EqualTo((7, 1, 0, true)));
            return palace;
        }

        [Test]
        public void SunkenPalaceCopiesTheSpellThatItsManaPaysFor()
        {
            var game = Start(3);
            TakeFromPalace(game);
            game.Cast(0, Zap, "", At(1));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("P2");
            Assert.That((game.State.Stack.Count, game.State.Stack.Last().IsCopy, Aims(game.State.Stack.Last()).Single().PlayerId.Value), Is.EqualTo((2, true, 2)));
            game.PassAround();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 40, 37 }), "the copy resolves first");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 37 }));
            Assert.That(game.State.SpellsCast.Count, Is.EqualTo(1), "the copy was not cast");
        }

        [Test]
        public void SunkenPalaceAlsoCopiesASpellThatWasCountered()
        {
            var game = Start(2);
            TakeFromPalace(game);
            var zap = game.Cast(0, Zap, "", At(1));
            game.Pass();
            game.Cast(1, Denial, "U", On(zap));
            game.PassAround();
            Assert.That((zap.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.ResolveStack("Keep");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void SunkenPalaceMakesATokenOfAPermanentSpell()
        {
            var game = Start(2);
            TakeFromPalace(game);
            var kraken = game.Cast(0, MockDecks.Card("Kraken", "{U}", "Creature — Kraken", "Kicker {2}\nIf this creature was kicked, it enters with two +1/+1 counters on it.", 3, 3), "");
            game.ResolveStack();
            var both = game.Named(0, "Kraken");
            Assert.That(both.Select(c => (c.IsToken, c == kraken)), Is.EquivalentTo(new[] { (true, false), (false, true) }));
        }

        [Test]
        public void SunkenPalaceCopiesAnAbilityWithItsXButNoManaAbility()
        {
            var game = Start(3);
            TakeFromPalace(game);
            var staff = game.Put(0, MockDecks.Card("Staff", "{1}", "Artifact", "{X}, {T}: Target player loses X life."));
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, staff.InstanceId, 0, new[] { At(1) }, x: 3));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Answer(game, "P2");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 37 }));

            TakeFromPalace(game);
            var prism = game.Put(0, MockDecks.Card("Prism", "{1}", "Artifact", "{U}, {T}: Add {R}{R}."));
            TakeMana(game, 0, prism);
            Assert.That((game.State.Stack.Count, game.State.PendingTriggers.Count, game.Player(0).ManaPool.Total), Is.EqualTo((0, 0, 2)));
            game.Resolve(0, Bolt, "", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(34), "the mana is spent, and nothing is left of its ability");
        }

        [Test]
        public void NobodyExilesSevenCardsForManaThatIsPaidAutomatically()
        {
            var game = Start(2);
            var old = Put(game, 0, 7, i => Creature("Old" + i, "{G}", 1, 1), ZoneType.Graveyard);
            var palace = game.Put(0, Real("Sunken Palace"));
            Put(game, 0, 2, i => MockDecks.Card("Island", "", "Basic Land — Island"));
            var zap = game.Put(0, Zap, ZoneType.Hand);
            game.Submit(new CastSpell(0, zap.InstanceId, targets: new[] { At(1) }) { TapsForMana = true });
            game.ResolveStack();
            var large = game.Put(0, Creature("Three", "{1}{U}", 3, 3), ZoneType.Hand);
            game.Submit(new CastSpell(0, large.InstanceId) { TapsForMana = true });
            game.ResolveStack();
            Assert.That((large.Zone, game.Player(1).Life, palace.IsTapped), Is.EqualTo((ZoneType.Battlefield, 37, true)));
            Assert.That(old.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Graveyard));
        }
    }
}

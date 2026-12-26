using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards from Krile Baldesion to Ob Nixilis of the Black Oath.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Path => MockDecks.Card("Path", "{W}", "Instant", "Exile target creature.");

        // ---------------------------------------------------------------- Creatures

        [Test]
        public void KrileReturnsACreatureOfTheSameValue()
        {
            var game = Start();
            game.Put(0, Real("Krile Baldesion"));
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1), ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Cast(0, Bolt, "R", At(1));
            Answer(game, "Return", "Yes", "Elf");
            Assert.That((elf.Zone, bear.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
            var second = game.Put(0, Creature("Second Elf", "{G}", 1, 1), ZoneType.Graveyard);
            game.Cast(0, Healing, "W");
            Answer(game, "Return", "Yes", "Second Elf");
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Graveyard), "only once each turn");
        }

        [Test]
        public void SanctumLurkerKeepsPlaneswalkersAtZero()
        {
            var game = Start();
            var lurker = game.Resolve(0, Real("Sanctum Lurker"), "BBB");
            game.ResolveStack();
            var jace = game.Player(0).Battlefield.Single(o => o.IsToken);
            Assert.That((jace.Effective.HasType("Jace"), jace.Loyalty), Is.EqualTo((true, 1)));
            game.Use(0, jace, "Surveil 1");
            Finish(game);
            Assert.That((jace.Zone, jace.Loyalty), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, jace, "1 damage to each opponent");
            game.ResolveStack();
            Assert.That((jace.Loyalty, game.Player(1).Life, game.Player(3).Life, game.Player(0).Life), Is.EqualTo((2, 39, 39, 41)));
            Assert.That(CanUse(game, 0, jace), Is.False, "one loyalty ability each turn");
            Add(game, jace, CounterType.Loyalty, -2);
            game.Cast(0, Ruin, "B", On(lurker));
            game.ResolveStack();
            Assert.That(jace.Zone, Is.Not.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void FatespinnerSkipsWhatThePlayerChooses()
        {
            foreach (var choice in new[] { "draw", "main", "combat" })
            {
                var game = Start(2);
                game.Put(0, Real("Fatespinner"));
                game.Put(1, TestGame.Bear);
                game.AdvanceTo(TurnStep.Upkeep, 1);
                var hand = game.Player(1).Hand.Count;
                game.PassAround();
                Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((1, 3)));
                game.Choose(game.Options.FindIndex(o => o.IndexOf(choice, System.StringComparison.OrdinalIgnoreCase) >= 0));
                var steps = new System.Collections.Generic.HashSet<TurnStep>();
                for (var i = 0; i < 60 && game.State.ActivePlayerId == 1; i++)
                {
                    steps.Add(game.State.Step);
                    if (game.State.Decision == DecisionType.DeclareAttackers) game.Submit(new DeclareAttackers(1)); else if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
                }
                Assert.That(game.Player(1).Hand.Count - hand, Is.EqualTo(choice == "draw" ? 0 : 1), choice);
                Assert.That((steps.Contains(TurnStep.PrecombatMain), steps.Contains(TurnStep.PostcombatMain)), Is.EqualTo((choice != "main", choice != "main")), choice);
                Assert.That(steps.Contains(TurnStep.DeclareAttackers) || steps.Contains(TurnStep.BeginningOfCombat), Is.EqualTo(choice != "combat"), choice);
            }
        }

        [Test]
        public void PramikonSendsAttacksInOneDirection()
        {
            var game = Start(3);
            var pramikon = game.Resolve(0, Real("Pramikon, Sky Rampart"), "URW");
            game.Say("Left");
            Assert.That(pramikon.HasKeyword(Keyword.Defender), Is.True);
            var bear = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((FindAttackError(game, 1, (bear, At(2))) == null, FindAttackError(game, 1, (bear, At(0))) == null), Is.EqualTo((true, false)));
        }

        [Test]
        public void AnrakyrPaysLifeForArtifacts()
        {
            var game = Start();
            var anrakyr = game.Put(0, Real("Anrakyr the Traveller"));
            var statue = game.Put(0, MockDecks.Card("Statue", "{4}", "Artifact", ""), ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.Attack((anrakyr, At(1)));
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
            Answer(game, "Cast Statue");
            Assert.That((statue.Zone, bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, 36)));
        }

        [Test]
        public void VaanCastsOrMakesATreasure()
        {
            foreach (var casts in new[] { true, false })
            {
                var game = Start();
                var vaan = game.Put(0, Real("Vaan, Street Thief"));
                var card = game.PutOnTop(1, Healing);
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                game.Attack((vaan, At(1)));
                while (game.State.Step != TurnStep.CombatDamage) { if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId)); else game.Pass(); }
                game.GiveMana(0, "W");
                Answer(game, casts ? "Cast Healing" : "\u0001");
                Assert.That((game.Named(0, "Treasure").Count, Counters(vaan), game.Player(0).Life, card.Zone), Is.EqualTo(casts ? (0, 1, 43, ZoneType.Graveyard) : (1, 0, 40, ZoneType.Exile)));
            }
        }

        [Test]
        public void StarscreamConvertsWithTheMonarch()
        {
            var game = Start();
            var card = game.Put(0, Faces("Starscream, Power Hungry"), ZoneType.Hand);
            game.GiveMana(0, "BBB");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 1, option: "More Than Meets the Eye"));
            game.ResolveStack();
            Assert.That((card.Name, card.IsCreature), Is.EqualTo(("Starscream, Seeker Leader", true)), "living metal");
            game.Fight(card, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.State.MonarchId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(card.IsCreature, Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Fight(card, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.State.MonarchId.Value, card.Name), Is.EqualTo((0, "Starscream, Power Hungry")));
            var life = game.State.Players.Sum(p => p.PlayerId == 0 ? 0 : p.Life);
            game.Cast(0, Insight, "U");
            Answer(game, "P2");
            Assert.That(life - game.State.Players.Sum(p => p.PlayerId == 0 ? 0 : p.Life), Is.EqualTo(2));
        }

        [Test]
        public void BrutalHordechiefChoosesTheBlocks()
        {
            var game = Start();
            var chief = game.Put(0, Real("Brutal Hordechief"));
            var bear = game.Put(0, TestGame.Bear);
            var wall = game.Put(1, Creature("Wall", "{G}", 0, 6));
            game.GiveMana(0, "RRRRR");
            game.Use(0, chief, "Creatures your opponents control");
            game.ResolveStack();
            var late = game.Put(1, Creature("Late", "{G}", 0, 6));
            game.Attack((chief, At(1)), (bear, At(1)));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((38, 42)));
            for (var i = 0; i < 20 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero, "also for creatures that came later");
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, wall.DamageMarked + late.DamageMarked), Is.EqualTo((35, 2)), "both block the Bear");
        }

        [Test]
        public void TomikPunishesTwoAttackers()
        {
            var game = Start();
            var tomik = game.Put(0, Real("Tomik, Wielder of Law"), ZoneType.Hand);
            var walker = game.Put(0, Real("Chandra, Dressed to Kill"));
            game.GiveMana(0, "WB");
            Assert.That(FindError(game, 0, tomik), Is.Null, "affinity for planeswalkers");
            game.Submit(new CastSpell(0, tomik.InstanceId));
            game.ResolveStack();
            var bears = Put(game, 1, 2, _ => TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            var hand = game.Player(0).Hand.Count;
            game.Attack((bears[0], At(0)), (bears[1], At(2)));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            hand = game.Player(0).Hand.Count;
            game.Attack((bears[0], At(0)), (bears[1], On(walker)));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((37, hand + 1)));
        }

        [Test]
        public void ElrondGivesCountersForScrying()
        {
            var game = Start();
            var elrond = game.Put(0, Real("Elrond, Master of Healing"));
            var bear = game.Put(0, TestGame.Bear);
            var third = game.Put(0, Creature("Third", "{G}", 1, 1));
            game.Cast(0, MockDecks.Card("Omen", "{U}", "Sorcery", "Scry 2."), "U");
            Answer(game, "Elrond", "Bear", "Keep", "top");
            Assert.That((Counters(elrond), Counters(bear), Counters(third)), Is.EqualTo((1, 1, 0)));
            game.Pass();
            var hand = game.Player(0).Hand.Count;
            game.Cast(1, Bolt, "R", On(bear));
            Answer(game, "Draw", "Yes");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void BaralAndKariZevCastASmallerSpell()
        {
            foreach (var casts in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Baral and Kari Zev"));
                var bolt = game.Put(0, Bolt, ZoneType.Hand);
                var healing = game.Put(0, Healing, ZoneType.Hand);
                game.Put(0, Growth, ZoneType.Hand);
                game.Cast(0, MockDecks.Card("Blast", "{1}{R}", "Instant", "Draw a card."), "RR");
                game.PassAround();
                Assert.That(game.Options.Any(o => o.Contains("Growth")), Is.False, "an instant shares no type with a sorcery");
                Answer(game, casts ? "Cast Healing" : "\u0001");
                Assert.That((game.Player(0).Life, game.Named(0, "First Mate Ragavan").Count, bolt.Zone), Is.EqualTo((casts ? 43 : 40, casts ? 0 : 1, ZoneType.Hand)));
                Assert.That(healing.Zone, Is.EqualTo(casts ? ZoneType.Graveyard : ZoneType.Hand));
                if (!casts) Assert.That(game.Named(0, "First Mate Ragavan").Single().HasKeyword(Keyword.Haste), Is.True);
            }
        }

        [Test]
        public void RatchetBringsBackArtifacts()
        {
            var game = Start();
            var ratchet = game.Put(0, Faces("Ratchet, Field Medic"));
            var rock = game.Put(0, MockDecks.Card("Statue", "{3}", "Artifact", ""), ZoneType.Graveyard);
            var large = game.Put(0, MockDecks.Card("Tower", "{4}", "Artifact", ""), ZoneType.Graveyard);
            game.Cast(0, Healing, "W");
            Answer(game, "Convert", "Yes", "Statue");
            Assert.That((ratchet.Name, rock.Zone, rock.IsTapped, large.Zone), Is.EqualTo(("Ratchet, Rescue Racer", ZoneType.Battlefield, true, ZoneType.Graveyard)));
            game.Cast(0, Ruin, "B", On(rock));
            game.ResolveStack();
            Assert.That(ratchet.Name, Is.EqualTo("Ratchet, Field Medic"));
        }

        [Test]
        public void ValentinExilesAndLisetteGrows()
        {
            var game = Start();
            game.Put(0, Faces("Valentin, Dean of the Vein"));
            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "WW");
            game.Cast(0, Ruin, "B", On(bear));
            Answer(game, "Pay");
            Assert.That((bear.Zone, game.Named(0, "Pest").Count), Is.EqualTo((ZoneType.Exile, 1)));
            game = Start();
            var card = game.Put(0, Faces("Valentin, Dean of the Vein"), ZoneType.Hand);
            game.GiveMana(0, "GGGG");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 1));
            game.ResolveStack();
            var mine = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "W");
            game.Cast(0, Healing, "W");
            Answer(game, "Pay");
            Assert.That((Counters(mine), Counters(card), mine.HasKeyword(Keyword.Trample)), Is.EqualTo((1, 1, true)));
        }

        // ---------------------------------------------------------------- Planeswalkers

        [Test]
        public void NarsetHurtsWithADiscardedCard()
        {
            var game = Start();
            var narset = game.Put(0, Real("Narset of the Ancient Way"));
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var giant = game.Put(1, Creature("Giant", "{G}", 5, 5));
            game.PutOnTop(0, Creature("Whale", "{5}", 5, 5));
            Loyalty(game, narset, 1);
            Answer(game, "Yes", "Whale", "Giant");
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Loyalty(game, narset, 0);
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(3), "blue, red or white, and each of them once");
            Finish(game);
            var bear = game.Put(0, Creature("Elf", "{1}", 1, 1), ZoneType.Hand);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total, CanPlay(game, 0, bear)), Is.EqualTo((42, 1, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, narset, CounterType.Loyalty, 6);
            Loyalty(game, narset, 2);
            game.ResolveStack();
            game.Cast(0, Healing, "W");
            Answer(game, "P3");
            Assert.That(game.Player(3).Life, Is.EqualTo(38));
        }

        [Test]
        public void ChandraOfComplianceKeepsSpells()
        {
            var game = Start();
            var chandra = game.Put(0, Real("Chandra, Chill of Compliance"));
            var bolt = game.PutOnTop(0, Bolt);
            Loyalty(game, chandra, 0);
            Answer(game, "raveyard");
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Hand));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var bear = game.PutOnTop(0, TestGame.Bear);
            Loyalty(game, chandra, 0);
            Answer(game, "raveyard");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard), "a creature card stays there");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var theirs = game.Put(1, TestGame.Bear);
            game.Submit(new ActivateAbility(0, chandra.InstanceId, 2, new[] { On(theirs) }, x: 3));
            game.ResolveStack();
            Assert.That((theirs.IsTapped, theirs.GetCounters("stun"), chandra.Loyalty), Is.EqualTo((true, 3, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((theirs.IsTapped, theirs.GetCounters("stun")), Is.EqualTo((true, 2)));
        }

        [Test]
        public void VronosHidesPlaneswalkersAndReturnsPermanents()
        {
            var game = Start(3);
            var vronos = game.Put(0, Real("Vronos, Masked Inquisitor"));
            var other = game.Put(0, Real("Chandra, Dressed to Kill"));
            Loyalty(game, vronos, 0, On(other), GameTarget.None);
            game.ResolveStack();
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield), "only at the beginning of the next end step");
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(other.Zone, Is.EqualTo(ZoneType.PhasedOut));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield));
            var first = game.Put(1, TestGame.Bear);
            var second = game.Put(2, TestGame.Bear);
            Loyalty(game, vronos, 1, On(first), On(second));
            game.ResolveStack();
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, vronos, CounterType.Loyalty, 4);
            var rock = game.Put(0, Rock);
            Loyalty(game, vronos, 2, On(rock));
            game.ResolveStack();
            Assert.That((rock.Power, rock.Toughness, rock.IsCreature, rock.Effective.HasType("Artifact"), rock.HasKeyword(Keyword.Vigilance), rock.HasKeyword(Keyword.Indestructible)), Is.EqualTo((9, 9, true, true, true, true)));
            game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((rock, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, rock.IsTapped), Is.EqualTo((31, false)), "nobody could block it");
        }

        [Test]
        public void LilianaCountsZombies()
        {
            var game = Start();
            var liliana = game.Put(0, Real("Liliana, the Last Hope"));
            var giant = game.Put(1, Creature("Giant", "{G}", 5, 5));
            Loyalty(game, liliana, 0, On(giant));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((3, 4)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((5, 5)), "until your next turn");
            var bear = game.PutOnTop(0, TestGame.Bear);
            Loyalty(game, liliana, 1);
            Answer(game, "Yes", "Bear");
            Assert.That((bear.Zone, liliana.Loyalty), Is.EqualTo((ZoneType.Hand, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, liliana, CounterType.Loyalty, 5);
            Loyalty(game, liliana, 2);
            game.ResolveStack();
            foreach (var count in new[] { 2, 6 })
            {
                game.AdvanceTo(TurnStep.EndStep, 0);
                game.ResolveStack();
                Assert.That(game.Named(0, "Zombie").Count, Is.EqualTo(count));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
            }
        }

        [Test]
        public void ObNixilisSacrificesForCards()
        {
            var game = Start();
            var ob = game.Put(0, Real("Ob Nixilis of the Black Oath"));
            Loyalty(game, ob, 0);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((43, 39)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Loyalty(game, ob, 1);
            game.ResolveStack();
            Assert.That((game.Named(0, "Demon").Single().Power, game.Player(0).Life), Is.EqualTo((5, 41)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, ob, CounterType.Loyalty, 6);
            Loyalty(game, ob, 2);
            game.ResolveStack();
            var emblem = game.State.Cards.Single(o => o.IsEmblem);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "BB");
            game.Submit(new ActivateAbility(0, emblem.InstanceId, 0));
            Finish(game);
            Assert.That((game.Named(0, "Demon").Count, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((0, 46, hand + 5)));
        }

        // ---------------------------------------------------------------- Artifacts and enchantments

        [Test]
        public void WeddingAnnouncementLooksBackAtTheAttack()
        {
            var game = Start();
            var wedding = game.Put(0, Faces("Wedding Announcement"));
            var bears = Put(game, 0, 2, _ => TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Human").Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var hand = game.Player(0).Hand.Count;
            game.Attack((bears[0], At(1)), (bears[1], At(2)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((game.Named(0, "Human").Count, game.Player(0).Hand.Count, wedding.GetCounters("invitation")), Is.EqualTo((1, hand + 1, 2)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((wedding.Name, bears[0].Power, game.Named(0, "Human").Count), Is.EqualTo(("Wedding Festivity", 3, 2)));
        }

        [Test]
        public void ColfenorsUrnReturnsThreeCreatures()
        {
            var game = Start();
            var urn = game.Put(0, Real("Colfenor's Urn"));
            var giants = Put(game, 0, 3, _ => Creature("Giant", "{G}", 4, 4));
            var small = game.Put(0, TestGame.Bear);
            foreach (var card in giants.Append(small))
            {
                game.Cast(0, Ruin, "B", On(card));
                Answer(game, "Exile", "Yes");
            }
            Assert.That((giants.All(o => o.Zone == ZoneType.Exile), small.Zone), Is.EqualTo((true, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((urn.Zone, giants.All(o => o.Zone == ZoneType.Battlefield)), Is.EqualTo((ZoneType.Graveyard, true)));
        }

        [Test]
        public void FieldTestedFryingPanFeedsTheHalfling()
        {
            var game = Start();
            var pan = game.Resolve(0, Real("Field-Tested Frying Pan"), "WWW");
            game.ResolveStack();
            var halfling = game.Named(0, "Halfling").Single();
            Assert.That((game.Named(0, "Food").Count, pan.AttachedToId ?? 0), Is.EqualTo((1, halfling.InstanceId)));
            game.Cast(0, Healing, "W");
            game.ResolveStack();
            Assert.That((halfling.Power, halfling.Toughness), Is.EqualTo((4, 4)));
        }

        [Test]
        public void GlamdringMakesSpellsCheaper()
        {
            var game = Start();
            var sword = game.Put(0, Faces("Glamdring, Foe-hammer"));
            var giant = game.Put(0, Creature("Giant", "{G}", 5, 5));
            var spell = game.Put(0, MockDecks.Card("Storm", "{7}{R}", "Sorcery", "You gain 1 life."), ZoneType.Hand);
            var creature = game.Put(0, Creature("Whale", "{3}", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "RRR");
            Assert.That(FindError(game, 0, spell), Is.Not.Null);
            Effects(game).Attach(sword.InstanceId, giant.InstanceId);
            Assert.That(FindError(game, 0, spell), Is.Null, "{7}{R} minus 5");
            TakeAll(game);
            game.GiveMana(0, "RR");
            Assert.That((FindError(game, 0, spell) == null, FindError(game, 0, creature) == null), Is.EqualTo((false, false)));
        }

        private static void TakeAll(TestGame game)
        {
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void GleamOfDeathFindsAllSpells()
        {
            var game = Start();
            var card = game.Put(0, Faces("Glamdring, Foe-hammer"), ZoneType.Hand);
            var found = new[] { game.PutOnTop(0, Bolt), game.PutOnTop(0, Growth), game.PutOnTop(0, TestGame.Bear) };
            game.GiveMana(0, "UUUU");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 1));
            game.ResolveStack();
            Assert.That(found.Select(o => o.Zone), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Hand, ZoneType.Graveyard }));
            Assert.That((card.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Exile, 4)));
        }

        [Test]
        public void TaleOfTinuvielProtectsWhileYouControlIt()
        {
            var game = Start();
            var hero = game.Put(0, Creature("Hero", "{G}", 2, 2));
            var buried = game.Put(0, Creature("Buried", "{G}", 1, 1), ZoneType.Graveyard);
            var tale = game.Resolve(0, Real("Tale of Tinúviel"), "WWWWW");
            Answer(game, "Hero");
            Assert.That(hero.HasKeyword(Keyword.Indestructible), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Answer(game, "Buried");
            Assert.That((buried.Zone, hero.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Answer(game, "Hero", "Buried");
            Assert.That((hero.HasKeyword(Keyword.Lifelink), buried.HasKeyword(Keyword.Lifelink)), Is.EqualTo((true, true)));
            Assert.That((tale.Zone, hero.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Graveyard, false)));
        }

        [Test]
        public void KingNarfisBetrayalCastsWhatItExiled()
        {
            var game = Start(2);
            var mine = game.PutOnTop(0, Creature("Mine", "{G}", 1, 1));
            var theirs = game.PutOnTop(1, Creature("Theirs", "{R}", 1, 1));
            game.Resolve(0, Real("King Narfi's Betrayal"), "UBB");
            Answer(game, "Mine", "Theirs");
            Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "W");
            Assert.That(CanPlay(game, 0, theirs), Is.False, "only from the second chapter on");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            game.GiveMana(0, "W");
            Assert.That((CanPlay(game, 0, mine), CanPlay(game, 0, theirs)), Is.EqualTo((true, true)));
            game.Submit(new CastSpell(0, theirs.InstanceId));
            game.ResolveStack();
            Assert.That(theirs.ControllerId, Is.Zero);
        }

        // ---------------------------------------------------------------- Instants and sorceries

        [Test]
        public void GixsCommandDoesTwoThings()
        {
            var game = Start();
            var mine = game.Put(0, Creature("Mine", "{G}", 1, 1));
            var small = game.Put(1, Creature("Small", "{G}", 2, 2));
            var large = game.Put(1, Creature("Large", "{G}", 3, 3));
            var spell = game.Put(0, Real("Gix's Command"), ZoneType.Hand);
            game.GiveMana(0, "BBBBB");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0, 1 }));
            Answer(game, "Mine");
            Assert.That((mine.Zone, mine.Power, mine.HasKeyword(Keyword.Lifelink), small.Zone, large.Zone), Is.EqualTo((ZoneType.Battlefield, 3, true, ZoneType.Graveyard, ZoneType.Battlefield)));
            var second = game.Put(1, Creature("Second", "{G}", 1, 1));
            var buried = Put(game, 0, 2, _ => TestGame.Bear, ZoneType.Graveyard);
            spell = game.Put(0, Real("Gix's Command"), ZoneType.Hand);
            game.GiveMana(0, "BBBBB");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 2, 3 }));
            Finish(game);
            Assert.That((buried.All(o => o.Zone == ZoneType.Hand), large.Zone, second.Zone, mine.Zone), Is.EqualTo((true, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void AureliasFuryTapsAndSilences()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{G}", 5, 5));
            var spell = game.Put(0, Real("Aurelia's Fury"), ZoneType.Hand);
            game.GiveMana(0, "RWRR");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2, targets: new[] { On(giant), At(1) }));
            Finish(game);
            Assert.That((giant.DamageMarked, giant.IsTapped, game.Player(1).Life), Is.EqualTo((1, true, 39)));
            game.Pass();
            game.GiveMana(1, "R");
            Assert.That(CanPlay(game, 1, game.Put(1, Bolt, ZoneType.Hand)), Is.False);
        }

        [Test]
        public void FreeTheFaeTakesASpellOrAFaerie()
        {
            var game = Start();
            var card = game.Put(0, Faces("Picklock Prankster"), ZoneType.Hand);
            var faerie = game.PutOnTop(0, Creature("Pixie", "{U}", 1, 1, "Faerie"));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.GiveMana(0, "UU");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 1));
            Finish(game);
            Assert.That((faerie.Zone, bear.Zone, card.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile, 3)));
        }

        [Test]
        public void KozileksReturnComesBackWithAnEldrazi()
        {
            var game = Start();
            var spell = game.Resolve(0, Real("Kozilek's Return"), "RRR");
            Assert.That(spell.Effective.Colors, Is.Empty);
            var giant = game.Put(1, Creature("Giant", "{G}", 5, 5));
            var titan = game.Put(0, Creature("Titan", "{7}", 7, 7, "Eldrazi"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCC");
            game.Submit(new CastSpell(0, titan.InstanceId));
            Answer(game, "Exile", "Yes");
            Assert.That((spell.Zone, giant.Zone, titan.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, ZoneType.Battlefield)));
        }
    }
}

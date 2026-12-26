using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards from Tenza, Godo's Maul to Heroic Feast, and older cards that were corrected with them.
    public sealed partial class MoreMiddleWordsTests
    {
        // ---------------------------------------------------------------- What permanents have

        [Test]
        public void TenzaHelpsLegendaryAndRedCreatures()
        {
            var game = Start();
            var tenza = game.Put(0, Real("Tenza, Godo's Maul"));
            var plain = game.Put(0, Creature("Plain", "{G}", 1, 1));
            var hero = game.Put(0, MockDecks.Card("Hero", "{R}", "Legendary Creature — Human", "", 1, 1));
            Effects(game).Attach(tenza.InstanceId, plain.InstanceId);
            game.Pass();
            Assert.That((plain.Power, plain.HasKeyword(Keyword.Trample)), Is.EqualTo((2, false)));
            Effects(game).Attach(tenza.InstanceId, hero.InstanceId);
            Assert.That((hero.Power, hero.HasKeyword(Keyword.Trample)), Is.EqualTo((4, true)));
        }

        [Test]
        public void SewerNemesisCountsTheChosenGraveyard()
        {
            var game = Start();
            game.Put(1, Bolt, ZoneType.Graveyard);
            var nemesis = game.Resolve(0, Real("Sewer Nemesis"), "CCCB");
            game.Choose(game.Options.FindIndex(o => o.Contains(game.Player(1).Name)));
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(nemesis.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(nemesis.Power, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Cast(1, Healing, "W");
            game.ResolveStack();
            Assert.That(nemesis.Power, Is.EqualTo(3), "one was milled, and the spell itself");
        }

        [Test]
        public void VihaanTurnsTreasuresIntoAssassins()
        {
            var game = Start();
            game.Put(0, Real("Vihaan, Goldwaker"));
            game.Resolve(0, MockDecks.Card("Riches", "{G}", "Sorcery", "Create two Treasure tokens."), "G");
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("Yes");
            var treasures = game.Named(0, "Treasure");
            Assert.That(treasures.All(t => t.IsCreature && t.Power == 3 && t.Effective.HasType("Assassin") && t.Effective.HasType("Treasure") && t.HasKeyword(Keyword.Haste)), Is.True,
                "Assassins are outlaws");
            Assert.That(treasures[0].Effective.ManaOptions.Any(), Is.True);
        }

        [Test]
        public void AltarOfThePantheonAddsToDevotion()
        {
            var game = Start();
            var altar = game.Put(0, Real("Altar of the Pantheon"));
            game.Resolve(0, MockDecks.Card("Drain", "{B}", "Sorcery", "You gain life equal to your devotion to black."), "B");
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            TakeMana(game, 0, altar);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            altar.IsTapped = false;
            game.Put(0, MockDecks.Card("Idol", "{1}", "Legendary Enchantment", ""));
            TakeMana(game, 0, altar);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void CloudFightsBetterWithEquipment()
        {
            var game = Start();
            var cloud = game.Put(0, Real("Cloud, Planet's Champion"));
            var sword = game.Put(0, Sword);
            var other = game.Put(0, Creature("Other", "{G}", 1, 1));
            game.GiveMana(0, "C");
            var index = 0;
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, sword.InstanceId, index, new[] { On(other) })), Is.Not.Null);
            game.Submit(new ActivateAbility(0, sword.InstanceId, index, new[] { On(cloud) }));
            game.ResolveStack();
            Assert.That((cloud.HasKeyword(Keyword.DoubleStrike), cloud.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(cloud.HasKeyword(Keyword.DoubleStrike), Is.False);
        }

        [Test]
        public void FallajiWayfarerIsAllColorsAndLetsCreaturesPay()
        {
            var game = Start();
            var wayfarer = game.Put(0, Real("Fallaji Wayfarer"));
            Assert.That(wayfarer.Effective.Colors.Count, Is.EqualTo(5));
            var gold = game.Put(0, Creature("Gold", "{W}{U}", 2, 2), ZoneType.Hand);
            var plain = game.Put(0, Creature("Plain", "{W}", 2, 2), ZoneType.Hand);
            Assert.That(FindError(game, 0, plain), Is.Not.Null);
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, gold.InstanceId));
            Finish(game);
            Assert.That((gold.Zone, wayfarer.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void VirulentSliversPoison()
        {
            var game = Start();
            var (first, second) = (game.Put(0, Real("Virulent Sliver")), game.Put(0, Creature("Other", "{G}", 4, 4, "Sliver")));
            game.Attack((first, At(1)), (second, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).PoisonCounters, Is.EqualTo(2), "one for each Sliver, whatever the damage");
        }

        [Test]
        public void EspersToMagiciteMakesAnArtifactOfACreature()
        {
            var game = Start(3);
            var elf = game.Put(1, MockDecks.Creature("Elf", "{G}", "Elf", 2, 2, "{T}: Add {G}."), ZoneType.Graveyard);
            var bolt = game.Put(2, Bolt, ZoneType.Graveyard);
            var mine = game.Put(0, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Espers to Magicite"), "CCCB");
            Finish(game);
            Assert.That((elf.Zone, bolt.Zone, mine.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard)));
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.Effective.HasType("Artifact"), token.IsCreature, token.Effective.ManaOptions.Any()), Is.EqualTo(("Elf", true, false, true)));
        }

        // ---------------------------------------------------------------- What enters, and what dies

        [Test]
        public void ThunderousVelocipedeGivesOneOrThreeCounters()
        {
            var game = Start();
            game.Put(0, Real("Thunderous Velocipede"));
            var small = game.Resolve(0, Creature("Small", "{3}{G}", 2, 2), "CCCG");
            var large = game.Resolve(0, Creature("Large", "{4}{G}", 2, 2), "CCCCG");
            var rock = game.Resolve(0, Rock, "CC");
            Assert.That((Counters(small), Counters(large), Counters(rock)), Is.EqualTo((1, 3, 0)));
        }

        [Test]
        public void TwinsOfDiscordGiveBloodthirst()
        {
            var game = Start();
            game.Put(0, Real("Twins of Discord"));
            var early = game.Resolve(0, Creature("Early", "{1}", 1, 1), "C");
            Effects(game).DealDamage(early.InstanceId, At(1), 1);
            var late = game.Resolve(0, Creature("Late", "{1}", 1, 1), "C");
            var green = game.Resolve(0, Creature("Green", "{G}", 1, 1), "G");
            Assert.That((Counters(early), Counters(late), Counters(green)), Is.EqualTo((0, 2, 0)));
        }

        [Test]
        public void TwinsOfDiscordStopHalfOfTheBlockers()
        {
            var game = Start();
            var twins = game.Put(0, Real("Twins of Discord"));
            var (odd, even) = (game.Put(1, Creature("Odd", "{G}", 1, 1)), game.Put(1, Creature("Even", "{1}{G}", 1, 1)));
            game.Attack((twins, At(1)));
            game.ResolveStack();
            game.Choose(game.Options.FindIndex(o => o.ToLowerInvariant().Contains("odd")));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(odd.InstanceId, twins.InstanceId))), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(even.InstanceId, twins.InstanceId))), Is.Null);
        }

        [Test]
        public void ChampionOfThePathBurnsAndReturnsTheCard()
        {
            var game = Start();
            var held = game.Put(0, Creature("Held", "{R}", 2, 2, "Elemental"), ZoneType.Hand);
            var champion = game.Put(0, Real("Champion of the Path"), ZoneType.Hand);
            game.GiveMana(0, "CCCR");
            game.Submit(new CastSpell(0, champion.InstanceId));
            Finish(game);
            Assert.That((champion.Zone, held.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            game.Resolve(0, Creature("Spark", "{R}", 3, 3, "Elemental"), "R");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 37, 37 }));
            game.Resolve(0, Doom, "B", On(champion));
            game.ResolveStack();
            Assert.That(held.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void WatchfulRadstagCopiesItselfWhenItEvolves()
        {
            var game = Start();
            var radstag = game.Put(0, Real("Watchful Radstag"));
            game.Resolve(0, Creature("Same", "{G}", 2, 2), "G");
            game.ResolveStack();
            Assert.That(Counters(radstag), Is.Zero);
            game.Resolve(0, Creature("Larger", "{G}", 1, 3), "G");
            game.ResolveStack();
            Assert.That((Counters(radstag), game.Named(0, "Watchful Radstag").Count), Is.EqualTo((1, 2)));
        }

        [Test]
        public void KalitasTakesTheDead()
        {
            var game = Start();
            var kalitas = game.Put(0, Real("Kalitas, Traitor of Ghet"));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 1));
            game.Resolve(0, Doom, "B", On(theirs));
            Assert.That((theirs.Zone, game.Named(0, "Zombie").Count), Is.EqualTo((ZoneType.Exile, 1)));
            game.GiveMana(0, "CCB");
            game.Use(0, kalitas, "Put two +1/+1");
            Finish(game);
            Assert.That((Counters(kalitas), game.Named(0, "Zombie").Count), Is.EqualTo((2, 0)));
        }

        [Test]
        public void RavenloftAdventurerMarksWhatItExiles()
        {
            var game = Start();
            var adventurer = game.Put(0, Real("Ravenloft Adventurer"));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 1));
            game.Resolve(0, Doom, "B", On(theirs));
            Assert.That((theirs.Zone, theirs.GetCounters("hit")), Is.EqualTo((ZoneType.Exile, 1)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Effects(game).EnterRoom(0, "Tomb of Annihilation", 1);
            Effects(game).CompleteDungeon(0);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(adventurer.InstanceId, At(1))));
            Finish(game);
            // One life for the first room, and one for the card with a hit counter.
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void RibtrussRoasterLeavesPests()
        {
            var game = Start();
            var roaster = game.Put(0, Real("Ribtruss Roaster"));
            Add(game, roaster, CounterType.PlusOnePlusOne, 2);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            var pests = game.Named(0, "Pest");
            Assert.That(pests.Count, Is.EqualTo(2));
            game.Resolve(0, Doom, "B", On(pests[0]));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void GhoulsNightOutTakesOneFromEachGraveyard()
        {
            var game = Start(3);
            var cards = Enumerable.Range(0, 3).Select(i => game.Put(i, Creature("Dead" + i, "{G}", 2, 2), ZoneType.Graveyard)).ToList();
            var extra = game.Put(1, Creature("Extra", "{G}", 2, 2), ZoneType.Graveyard);
            game.Resolve(0, Real("Ghouls' Night Out"), "CCCBB");
            Finish(game);
            Assert.That(cards.Append(extra).Count(c => c.Zone == ZoneType.Battlefield && c.ControllerId == 0), Is.EqualTo(3));
            var mine = game.Named(0, "Dead0").Single();
            Assert.That((mine.Effective.HasType("Zombie"), mine.Effective.HasType("Bear"), mine.HasKeyword("Decayed")), Is.EqualTo((true, true, true)));
        }

        [Test]
        public void JoltedAwakePaysWithEnergy()
        {
            var game = Start();
            var rock = game.Put(0, Rock, ZoneType.Graveyard);
            game.Resolve(0, Real("Jolted Awake"), "W", On(rock));
            Finish(game);
            Assert.That((rock.Zone, game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Battlefield, 0)));
            var large = game.Put(0, Creature("Large", "{2}{G}", 3, 3), ZoneType.Graveyard);
            game.Resolve(0, Real("Jolted Awake"), "W", On(large));
            Finish(game);
            Assert.That((large.Zone, game.Player(0).GetCounters("energy")), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void ArcumDagssonLetsTheControllerSearch()
        {
            var game = Start();
            var arcum = game.Put(0, Real("Arcum Dagsson"));
            var golem = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            var rock = game.PutOnTop(0, Rock);
            game.Submit(new ActivateAbility(0, arcum.InstanceId, 0, new[] { On(golem) }));
            Finish(game);
            Assert.That((golem.Zone, rock.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- Combat

        [Test]
        public void FirkraagGoadsAndRewards()
        {
            var game = Start();
            var firkraag = game.Put(0, Real("Firkraag, Cunning Instigator"));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 2, 2));
            game.Attack((firkraag, At(1)));
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var cards = game.Player(0).Hand.Count;
            game.Attack((theirs, At(2)));
            while (game.State.Step != TurnStep.PostcombatMain) { if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId)); else game.Pass(); }
            Assert.That((Counters(firkraag), game.Player(0).Hand.Count - cards), Is.EqualTo((1, 1)), "it had to attack one of your opponents");
        }

        [Test]
        public void BeckettBrassNeedsThreePirates()
        {
            foreach (var count in new[] { 2, 3 })
            {
                var game = Start();
                game.Put(0, Real("Admiral Beckett Brass"));
                var pirates = Enumerable.Range(0, count).Select(i => game.Put(0, Creature("Pirate" + i, "{U}", 1, 1, "Pirate"))).ToList();
                var rock = game.Put(1, Rock);
                game.Attack(pirates.Select(p => (p, At(1))).ToArray());
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That((game.Player(1).Life, rock.ControllerId), Is.EqualTo((40 - 2 * count, count == 3 ? 0 : 1)));
            }
        }

        [Test]
        public void FroghemothEatsAGraveyard()
        {
            var game = Start();
            var frog = game.Put(0, Real("Froghemoth"));
            var (elf, bolt) = (game.Put(1, Creature("Elf", "{G}", 1, 1), ZoneType.Graveyard), game.Put(1, Bolt, ZoneType.Graveyard));
            game.Fight(frog, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game);
            Assert.That((elf.Zone, bolt.Zone, Counters(frog), game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 1, 41)));
        }

        [Test]
        public void SelfDestructHurtsBoth()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 3, 4));
            game.Resolve(0, Real("Self-Destruct"), "CR", On(bear), At(1));
            Assert.That((bear.DamageMarked, game.Player(1).Life), Is.EqualTo((3, 37)));
        }

        [Test]
        public void BlitzballStadiumDrawsForKindsOfCounters()
        {
            var game = Start();
            var stadium = game.Put(0, Real("Blitzball Stadium"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            Add(game, bear, CounterType.PlusOnePlusOne, 2);
            Add(game, bear, "charge", 1);
            var blocker = game.Put(1, Creature("Blocker", "{G}", 2, 2));
            game.GiveMana(0, "CCC");
            game.Use(0, stadium, "target creature gains", On(bear));
            game.ResolveStack();
            game.Attack((bear, At(1)));
            while (game.State.Step != TurnStep.PostcombatMain)
            {
                if (game.State.Decision == DecisionType.DeclareBlockers)
                {
                    Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, bear.InstanceId))), Is.Not.Null);
                    game.Submit(new DeclareBlockers(1));
                }
                else game.Pass();
            }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void AleshaReturnsASmallCreature()
        {
            var game = Start();
            var alesha = game.Put(0, Real("Alesha, Who Smiles at Death"));
            var small = game.Put(0, Creature("Small", "{4}{G}", 2, 5), ZoneType.Graveyard);
            game.Put(0, Creature("Large", "{G}", 3, 1), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(alesha.InstanceId, At(1))));
            game.GiveMana(0, "WB");
            Finish(game);
            Assert.That((small.Zone, small.IsTapped, game.State.Combat.Attackers.Count), Is.EqualTo((ZoneType.Battlefield, true, 2)));
        }

        [Test]
        public void LongRiverLurkerLetsItsFriendComeBack()
        {
            var game = Start();
            var frog = game.Put(0, Creature("Frog", "{U}", 1, 1, "Frog"));
            Add(game, frog, "charge", 1);
            game.Resolve(0, Real("Long River Lurker"), "CCU");
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, "Frog"); else game.Pass();
            }
            Assert.That(frog.HasKeyword("Ward {1}"), Is.True);
            game.Attack((frog, At(1)));
            while (game.State.PendingChoice == null) { if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1)); else game.Pass(); }
            Finish(game);
            Assert.That((frog.Zone, frog.GetCounters("charge"), game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 0, 39)));
        }

        [Test]
        public void DranaLetsTheDefenderChoose()
        {
            var game = Start();
            var drana = game.Put(0, Real("Drana, the Last Bloodchief"));
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Hero", "{R}", "Legendary Creature — Human", "", 1, 1), ZoneType.Graveyard);
            var goblin = game.Put(0, Creature("Goblin", "{R}", 1, 1, "Goblin"), ZoneType.Graveyard);
            game.Attack((drana, At(2)));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((2, 2)));
            game.Say("Goblin");
            Assert.That((goblin.Zone, goblin.ControllerId, Counters(goblin), goblin.Effective.HasType("Vampire"), goblin.Effective.HasType("Goblin"), elf.Zone),
                Is.EqualTo((ZoneType.Battlefield, 0, 1, true, true, ZoneType.Graveyard)));
        }

        [TestCase(false, 4)]
        [TestCase(true, 6)]
        public void MotivatedPonyLikesFood(bool hasFood, int power)
        {
            var game = Start();
            var pony = game.Put(0, Real("Motivated Pony"));
            if (hasFood) game.Resolve(0, MockDecks.Card("Meal", "{G}", "Sorcery", "Create a Food token."), "G");
            game.Attack((pony, At(1)));
            game.ResolveStack();
            Assert.That((pony.Power, pony.IsTapped), Is.EqualTo((power, !hasFood)));
        }

        // ---------------------------------------------------------------- Damage

        [Test]
        public void ValkmiraPreventsOneAndTaxes()
        {
            var game = Start();
            var card = game.Put(1, RealTwoFacedCards.Real("Reidane, God of the Worthy"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "CCCW");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Last(a => a.CardId == card.InstanceId));
            Finish(game);
            Assert.That(card.Name, Does.StartWith("Valkmira"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "C");
            game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(38), "paid, and one damage prevented");
            game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(38), "countered");
        }

        [Test]
        public void HawkeyeAddsToOtherDamage()
        {
            var game = Start();
            var hawkeye = game.Put(0, Real("Hawkeye, Young Avenger"));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 9));
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, Bolt, "R", On(theirs));
            Assert.That((game.Player(1).Life, theirs.DamageMarked), Is.EqualTo((35, 5)));
            game.Fight(hawkeye, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(33), "not combat damage");
        }

        [Test]
        public void SawhornNemesisDoublesForTheChosenPlayer()
        {
            var game = Start();
            game.Resolve(0, Real("Sawhorn Nemesis"), "CCCR");
            var index = game.Options.FindIndex(o => o.Contains("1"));
            game.Choose(index);
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 9));
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, Bolt, "R", On(theirs));
            game.Resolve(0, Bolt, "R", At(2));
            Assert.That((game.Player(1).Life, theirs.DamageMarked, game.Player(2).Life), Is.EqualTo((34, 6, 37)));
        }

        [Test]
        public void InfernoOfTheStarMountsReachesTwenty()
        {
            var game = Start();
            var inferno = game.Put(0, Real("Inferno of the Star Mounts"));
            Add(game, inferno, CounterType.PlusOnePlusOne, 12);
            game.GiveMana(0, "RRR");
            game.Use(0, inferno, "+1/+0");
            Finish(game);
            Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(160), "power 19");
            game.Use(0, inferno, "+1/+0");
            game.ResolveStack();
            game.Choose(ChoiceType.Target, game.Options.First(o => o.Contains("1") && !o.Contains("Inferno")));
            game.ResolveStack();
            Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(140));
            game.Use(0, inferno, "+1/+0");
            Finish(game);
            Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(140), "21 is not 20");
        }

        // ---------------------------------------------------------------- Spells

        [Test]
        public void IvyStealsSpellsWithOneCreatureAsTarget()
        {
            var game = Start();
            var ivy = game.Put(0, Real("Ivy, Gleeful Spellthief"));
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            var growth = MockDecks.Card("Growth", "{G}", "Instant", "Target creature gets +3/+3 until end of turn.");
            game.Cast(0, growth, "G", On(ivy));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            game.Cast(0, growth, "G", On(bear));
            Finish(game);
            Assert.That((ivy.Power, bear.Power), Is.EqualTo((8, 5)));
        }

        [Test]
        public void TemporalExtortionCanBeBoughtOff()
        {
            foreach (var payer in new[] { 0, 2 })
            {
                var game = Start();
                game.Cast(0, Real("Temporal Extortion"), "BBBB");
                game.ResolveStack();
                var asked = 0;
                while (game.State.PendingChoice != null)
                {
                    var isPaid = game.State.PendingChoice.PlayerId == payer && payer != 0;
                    asked++;
                    game.Choose(isPaid ? 0 : game.Options.Count - 1);
                }
                game.ResolveStack();
                Assert.That(asked, Is.GreaterThan(1));
                Assert.That(game.Player(2).Life, Is.EqualTo(payer == 2 ? 20 : 40));
                game.AdvanceTo(TurnStep.PostcombatMain);
                game.AdvanceTo(TurnStep.PrecombatMain);
                Assert.That(game.State.ActivePlayerId, Is.EqualTo(payer == 2 ? 1 : 0));
            }
        }

        [Test]
        public void MaliciousAfflictionCopiesItselfAfterADeath()
        {
            var game = Start();
            var (first, second, third) = (game.Put(1, Creature("First", "{G}", 1, 1)), game.Put(1, Creature("Second", "{G}", 1, 1)), game.Put(1, Creature("Third", "{G}", 1, 1)));
            game.Cast(0, Real("Malicious Affliction"), "BB", On(first));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            game.Cast(0, Real("Malicious Affliction"), "BB", On(second));
            game.ResolveStack();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var index = game.Options.FindIndex(o => o.Contains("Third"));
                game.Choose(index < 0 ? 0 : index);
            }
            Assert.That((second.Zone, third.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void EarthshapeProtectsSmallCreatures()
        {
            var game = Start();
            var forest = game.Put(0, TestGame.Forest);
            var (small, large) = (game.Put(0, Creature("Small", "{G}", 3, 3)), game.Put(0, Creature("Large", "{G}", 4, 4)));
            game.Resolve(0, Real("Earthshape"), "CCW", On(forest));
            Assert.That((forest.Power, small.HasKeyword(Keyword.Indestructible), large.HasKeyword(Keyword.Indestructible)), Is.EqualTo((3, true, false)));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.Pass();
            game.GiveMana(1, "R");
            Assert.That((FindError(game, 1, bolt, null, At(0)) == null, FindError(game, 1, bolt, null, On(small)) == null, FindError(game, 1, bolt, null, On(large)) == null),
                Is.EqualTo((false, false, true)));
        }

        [Test]
        public void BenevolentOfferingAsksTwice()
        {
            var game = Start(3);
            game.Resolve(0, Real("Benevolent Offering"), "CCCW");
            game.Choose(0);
            game.Choose(1);
            Assert.That(new[] { 0, 1, 2 }.Select(i => (game.Named(i, "Spirit").Count, game.Player(i).Life)), Is.EqualTo(new[] { (3, 46), (3, 40), (0, 40) }));
        }

        [Test]
        public void CrabominationCastsWhatItTook()
        {
            var game = Start();
            var top = game.PutOnTop(1, Creature("Top", "{9}", 9, 9));
            var (buried, held) = (game.Put(1, Bolt, ZoneType.Graveyard), game.Put(1, Rock, ZoneType.Hand));
            game.Resolve(0, Real("Crabomination"), "CCCCBB");
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var index = game.Options.FindIndex(o => o.Contains("Top") || o == "P1");
                game.Choose(index < 0 ? 0 : index);
            }
            Assert.That((top.Zone, top.ControllerId, buried.Zone, held.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void BlackCatPlaysTwoCardsOfAnOpponent()
        {
            var game = Start();
            var (first, second) = (game.PutOnTop(1, Creature("First", "{U}", 1, 1)), game.PutOnTop(1, Creature("Second", "{U}", 1, 1)));
            game.Resolve(0, Real("Black Cat, Cunning Thief"), "CCCBB");
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var index = game.Options.FindIndex(o => o.Contains("First") || o.Contains("Second"));
                game.Choose(index < 0 ? 0 : index);
            }
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "C");
            Assert.That(CanPlay(game, 0, first) && CanPlay(game, 0, second), Is.True, "mana of any type");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "C");
            Assert.That(CanPlay(game, 0, first), Is.True);
        }

        [Test]
        public void RakdosFlipsForEverybodyElse()
        {
            var game = Start();
            var devil = game.Put(1, Creature("Devil", "{R}", 1, 1, "Devil"));
            var bears = Enumerable.Range(0, 20).Select(i => game.Put(1, Creature("Bear" + i, "{G}", 1, 1))).ToList();
            game.Resolve(0, Real("Rakdos, the Showstopper"), "CCCCBR");
            game.ResolveStack();
            Assert.That(devil.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(bears.Count(b => b.Zone == ZoneType.Graveyard), Is.InRange(1, 19));
        }

        // ---------------------------------------------------------------- Exploring, food, life and counters

        [Test]
        public void TopographyTrackerExploresTwice()
        {
            var game = Start();
            game.Put(0, Real("Topography Tracker"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, TestGame.Forest);
            game.Resolve(0, MockDecks.Card("Walk", "{G}", "Sorcery", "Target creature you control explores."), "G", On(bear));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void SarkhanBecomesADragonForATurn()
        {
            var game = Start();
            game.Put(0, Creature("Wyrm", "{R}", 4, 4, "Dragon"));
            var sarkhan = game.Resolve(0, Real("Sarkhan, Dragon Ascendant"), "CR");
            Finish(game);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
            game.Resolve(0, Creature("Young", "{R}", 1, 1, "Dragon"), "R");
            game.ResolveStack();
            Assert.That((Counters(sarkhan), sarkhan.HasKeyword(Keyword.Flying), sarkhan.Effective.HasType("Dragon"), sarkhan.Effective.HasType("Human")), Is.EqualTo((1, true, true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((Counters(sarkhan), sarkhan.HasKeyword(Keyword.Flying)), Is.EqualTo((1, false)));
        }

        [Test]
        public void KaitoHidesInHisFirstTurn()
        {
            var game = Start();
            var kaito = game.Resolve(0, Real("Kaito Shizuki"), "CUB");
            Loyalty(game, kaito, 1);
            game.ResolveStack();
            var ninja = game.Named(0, "Ninja").Single();
            Assert.That(ninja.HasKeyword(Keyword.CannotBeBlocked), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(kaito.Zone, Is.EqualTo(ZoneType.PhasedOut));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((kaito.Zone, kaito.Loyalty), Is.EqualTo((ZoneType.Battlefield, 1)));
            var cards = game.Player(0).Hand.Count;
            Loyalty(game, kaito, 0);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards), "you did not attack this turn");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(kaito.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void VaultTwelveCountsRadiation()
        {
            var game = Start();
            var vault = game.Put(0, Real("Vault 12: The Necropolis"));
            Add(game, vault, "lore", 1);
            game.Pass();
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.GetCounters("rad")), Is.EqualTo(new[] { 3, 3, 3, 3 }));
            Add(game, vault, "lore", 1);
            game.Pass();
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken && c.Effective.HasType("Zombie") && c.Effective.HasType("Mutant")), Is.EqualTo(12));
        }

        [Test]
        public void TeysaInvestigatesForEveryLoser()
        {
            var game = Start();
            game.Put(0, Real("Teysa, Opulent Oligarch"));
            Effects(game).ChangeLife(1, -1);
            Effects(game).ChangeLife(2, -2);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            var clues = game.Named(0, "Clue");
            Assert.That(clues.Count, Is.EqualTo(2));
            game.GiveMana(0, "CCCC");
            foreach (var clue in clues)
            {
                game.Use(0, clue, "Draw a card");
                game.ResolveStack();
            }
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(1), "only once each turn");
        }

        [Test]
        public void RoccoSharesTheTopCards()
        {
            var game = Start(3);
            var rocco = game.Put(0, Real("Rocco, Street Chef"));
            var theirs = game.PutOnTop(1, Creature("Theirs", "{0}", 1, 1));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanPlay(game, 1, theirs), Is.True);
            game.Submit(new CastSpell(1, theirs.InstanceId));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
                game.Say("Rocco");
            }
            Assert.That((Counters(rocco), game.Named(0, "Food").Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void HeroicFeastSpreadsCounters()
        {
            var game = Start();
            game.Put(0, Real("Heroic Feast"));
            var bears = Enumerable.Range(0, 4).Select(i => game.Put(0, Creature("Bear" + i, "{G}", 1, 1))).ToList();
            game.Resolve(0, Healing, "W");
            Finish(game);
            Assert.That(bears.Select(Counters).OrderBy(n => n), Is.EqualTo(new[] { 0, 1, 1, 1 }));
        }

        // ---------------------------------------------------------------- Older cards

        [Test]
        public void FrostTitanAsksWhoeverCastTheSpell()
        {
            var game = Start();
            var titan = game.Put(1, Real("Frost Titan"));
            game.GiveMana(0, "CC");
            game.Cast(0, Murder, "B", On(titan));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Choose(0);
            Finish(game);
            Assert.That(titan.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ClackbridgeTrollLetsAllOpponentsDecide()
        {
            var game = Start(3);
            var troll = game.Put(0, Real("Clackbridge Troll"));
            var goats = new[] { game.Put(1, Creature("First", "{G}", 1, 1)), game.Put(2, Creature("Second", "{G}", 1, 1)) };
            while (game.State.PendingChoice == null) game.Pass();
            var asked = new System.Collections.Generic.HashSet<int>();
            while (game.State.PendingChoice != null)
            {
                asked.Add(game.State.PendingChoice.PlayerId);
                game.Choose(0);
            }
            Assert.That(asked, Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That((goats.Count(g => g.Zone == ZoneType.Graveyard), troll.IsTapped, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((2, true, 43, 1)));
        }
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Cards that work from the graveyard or hand, face-down exile, Classes, and the beginning of combat, with their official text.</summary>
    public sealed class RealZoneTests
    {
        private static readonly ZoneType Field = ZoneType.Battlefield;

        [Test]
        public void ReassemblingSkeletonOnlyWorksInTheGraveyard()
        {
            var game = new TestGame().Main();
            var skeleton = game.Put(0, Real("Reassembling Skeleton"));
            game.GiveMana(0, "BC");
            Assert.That(game.CountActions<ActivateAbility>(0), Is.EqualTo(0));
            var buried = game.Put(0, Real("Reassembling Skeleton"), ZoneType.Graveyard);
            game.Use(0, buried, "Return");
            game.ResolveStack();
            Assert.That((buried.Zone, buried.IsTapped, skeleton.IsTapped), Is.EqualTo((Field, true, false)));
        }

        [Test]
        public void BloodghastReturnsWithALandAndOnlyFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var inPlay = game.Put(0, Real("Bloodghast"));
            var buried = game.Put(0, Real("Bloodghast"), ZoneType.Graveyard);
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(game.State.Stack, Has.Count.EqualTo(1), "The one in play does not trigger.");
            game.ResolveStack("Yes");
            Assert.That((buried.Zone, inPlay.Zone), Is.EqualTo((Field, Field)));
        }

        [Test]
        public void GravecrawlerNeedsAZombie()
        {
            var game = new TestGame().Main();
            var crawler = game.Put(0, Real("Gravecrawler"), ZoneType.Graveyard);
            game.GiveMana(0, "B");
            Assert.That(game.CountActions<CastSpell>(0), Is.EqualTo(0));
            game.Put(0, Real("Gravecrawler"));
            game.GiveMana(0, "B");
            Assert.That(game.CountActions<CastSpell>(0), Is.EqualTo(1));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single());
            game.ResolveStack();
            Assert.That(crawler.Zone, Is.EqualTo(Field));
        }

        [Test]
        public void EveryWayToCastFromTheGraveyardIsOffered()
        {
            foreach (var text in new[] { "Retrace", "Jump-start", "Escape—{G}, Exile two other cards from your graveyard.", "Flashback {G}" })
            {
                var game = new TestGame().Main();
                var spell = game.Put(0, MockDecks.Card("Growth", "{G}", "Sorcery", "You gain 3 life.\n" + text), ZoneType.Graveyard);
                game.Put(0, Bear, ZoneType.Graveyard);
                game.Put(0, Bear, ZoneType.Graveyard);
                game.Put(0, Forest, ZoneType.Hand);
                game.GiveMana(0, "G");
                Assert.That(game.CountActions<CastSpell>(0), Is.EqualTo(1), text + ActionRules.GetError(game.State, new CastSpell(0, spell.InstanceId)));
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single());
                for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(0);
                game.ResolveStack();
                Assert.That(game.Player(0).Life, Is.EqualTo(43), text);
                Assert.That(spell.Zone, Is.EqualTo(text == "Retrace" || text.StartsWith("Escape") ? ZoneType.Graveyard : ZoneType.Exile), text);
            }
        }

        [Test]
        public void NecropotenceHidesTheCardAndGivesItBackLater()
        {
            var game = new TestGame().Main();
            var necropotence = game.Put(0, Real("Necropotence"));
            var top = game.PutOnTop(0, Bear);
            game.Use(0, necropotence, "Exile");
            game.ResolveStack();
            Assert.That((top.Zone, top.IsHidden, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, true, 39)));
            foreach (var viewer in new[] { 0, 1 })
            {
                var seat = new TableView(game.State, viewer).Seats[0];
                Assert.That(seat.Exile.IsFaceUp, Is.False);
                Assert.That(seat.Exile.Name, Is.Empty);
                Assert.That(seat.Details, Does.Contain("Exiled face down 1"));
            }
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((top.Zone, top.IsHidden), Is.EqualTo((ZoneType.Hand, false)));
        }

        [Test]
        public void NecropotenceExilesWhatYouDiscard()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Necropotence"));
            var card = game.Put(0, Bear, ZoneType.Hand);
            var looter = game.Put(0, MockDecks.Card("Rummager", "{1}", "Artifact", "{0}, Discard a card: You gain 1 life."));
            game.Use(0, looter, "gain");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void MosswortBridgePlaysTheHiddenCardWithEnoughPower()
        {
            var game = new TestGame().Main();
            var hidden = game.PutOnTop(0, Bear);
            var land = game.Put(0, Real("Mosswort Bridge"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack("Hide Bear");
            Assert.That((hidden.Zone, hidden.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            game.Use(0, land, "play");
            game.ResolveStack();
            Assert.That(hidden.Zone, Is.EqualTo(ZoneType.Exile), "Without 10 power nothing happens.");
            game.Put(0, MockDecks.Creature("Giant", "{9}", "Giant", 10, 10));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            game.Use(0, land, "play");
            game.PassAround();
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((hidden.Zone, hidden.IsHidden), Is.EqualTo((Field, false)));
        }

        [Test]
        public void ClassesGainTheirAbilitiesLevelByLevel()
        {
            var game = new TestGame().Main();
            var wizard = game.Put(0, Real("Wizard Class"));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "UUUUUUUUUU");
            Assert.That(game.CountActions<ActivateAbility>(0), Is.EqualTo(1), "Level 3 has to wait for level 2.");
            game.Use(0, wizard, "Level 2");
            game.ResolveStack();
            Assert.That((wizard.ClassLevel, game.Player(0).Hand.Count), Is.EqualTo((2, hand + 2)));
            var bear = game.Put(0, Bear);
            game.Resolve(0, TestCards.NightsWhisper, "BB");
            Assert.That(bear.Power, Is.EqualTo(2), "The level 3 ability does not work yet.");
            game.Use(0, wizard, "Level 3");
            game.ResolveStack();
            Assert.That(wizard.ClassLevel, Is.EqualTo(3));
            game.Resolve(0, TestCards.NightsWhisper, "BB");
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(4));
        }

        [Test]
        public void HelmOfTheHostMakesACopyInYourCombatOnly()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Real("Elesh Norn, Mother of Machines"));
            var helm = game.Put(0, Real("Helm of the Host"));
            helm.AttachedToId = bear.InstanceId;
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            var both = game.Named(0, bear.Name);
            Assert.That(both, Has.Count.EqualTo(2), "The copy is not legendary.");
            Assert.That(both.Single(c => c.IsToken).HasKeyword(Keyword.Haste));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void VoiceOfVictorySacrificesItsWarriors()
        {
            var game = new TestGame().Main();
            var voice = game.Put(0, Real("Voice of Victory"));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((voice, GameTarget.Player(1)));
            game.ResolveStack(game.Player(1).Name, game.Player(2).Name);
            var warriors = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(warriors, Has.Count.EqualTo(2));
            Assert.That(warriors.All(w => w.IsTapped && game.State.Combat.Attackers.Any(a => a.CardId == w.InstanceId)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(0));
        }

        [Test]
        public void WakeThePastGivesHasteToWhatReturned()
        {
            var game = new TestGame().Main();
            var clock = game.Put(0, Real("Metalwork Colossus"), ZoneType.Graveyard);
            game.Resolve(0, Real("Wake the Past"), "RWCCCCC");
            Assert.That((clock.Zone, clock.HasKeyword(Keyword.Haste)), Is.EqualTo((Field, true)));
        }

        [Test]
        public void EerieInterludeReturnsAllOfThemAtTheEndStep()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
            game.Resolve(0, Real("Eerie Interlude"), "WCC", On(bears[0]), On(bears[1]));
            Assert.That(bears.Select(b => b.Zone), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Exile, Field }));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(bears.Select(b => b.Zone), Is.All.EqualTo(Field));
        }

        [Test]
        public void UmbraArmorSavesTheCreatureFromDamageAndDestruction()
        {
            foreach (var damage in new[] { true, false })
            {
                var game = new TestGame().Main();
                var bear = game.Put(1, Bear);
                var umbra = game.Put(1, Real("Bear Umbra"));
                umbra.AttachedToId = bear.InstanceId;
                if (damage) game.Resolve(0, MockDecks.Card("Blast", "{R}", "Sorcery", "Blast deals 9 damage to target creature."), "R", On(bear));
                else game.Resolve(0, MockDecks.Card("Kill", "{B}", "Sorcery", "Destroy target creature."), "B", On(bear));
                Assert.That((bear.Zone, bear.DamageMarked, umbra.Zone), Is.EqualTo((Field, 0, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void EleshNornStopsOnlyTheTriggersOfOpponents()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Elesh Norn, Mother of Machines"));
            game.Put(1, Real("Nesting Dovehawk"));
            var watcher = MockDecks.Card("Watcher", "{1}", "Enchantment", "Whenever a creature enters, you gain 1 life.");
            game.Put(0, watcher);
            game.Put(1, watcher);
            game.Resolve(0, Bear, "GG");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 40)));
        }

        [Test]
        public void CoatOfArmsCountsSharedTypes()
        {
            var game = new TestGame().Main();
            var one = game.Put(0, Bear);
            var two = game.Put(1, Bear);
            var other = game.Put(0, Real("Voice of Victory"));
            game.Put(0, Real("Coat of Arms"));
            Assert.That((one.Power, two.Power, other.Power), Is.EqualTo((3, 3, 1)));
            game.Put(1, Bear);
            Assert.That((one.Power, two.Toughness, other.Power), Is.EqualTo((4, 4, 1)));
        }

        [Test]
        public void GitrogMonsterWantsALandEveryUpkeep()
        {
            foreach (var pays in new[] { true, false })
            {
                var game = new TestGame().Main(3);
                var frog = game.Put(0, Real("The Gitrog Monster"));
                var land = game.Put(0, Forest);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.PassAround();
                game.Say(game.Options.First(o => o.StartsWith("Don't") != pays));
                game.ResolveStack();
                Assert.That((frog.Zone, land.Zone), Is.EqualTo(pays ? (Field, ZoneType.Graveyard) : (ZoneType.Graveyard, Field)));
            }
        }

        [Test]
        public void ReconnaissanceTakesAnAttackerOutOfCombat()
        {
            var game = new TestGame().Main();
            var shield = game.Put(0, Real("Reconnaissance"));
            var bear = game.Put(0, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((bear, GameTarget.Player(1)));
            Assert.That(bear.IsTapped);
            game.Use(0, shield, "Remove", On(bear));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((bear.IsTapped, game.Player(1).Life), Is.EqualTo((false, 40)));
        }

        [Test]
        public void MidnightClockStrikesAtTheTwelfthCounter()
        {
            var game = new TestGame().Main();
            var clock = game.Put(0, Real("Midnight Clock"));
            clock.AddCounters("hour", 11);
            var buried = game.Put(0, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "UCC");
            game.Use(0, clock, "hour");
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, clock.Zone, game.Player(0).Graveyard.Contains(buried)), Is.EqualTo((7, ZoneType.Exile, false)));
        }

        [Test]
        public void EchoOfEonsGivesEverybodySevenNewCards()
        {
            var game = new TestGame().Main();
            game.Put(2, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Echo of Eons"), "UUCCCC");
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.All.EqualTo(7));
            Assert.That(game.State.Players.Sum(p => p.Graveyard.Count), Is.EqualTo(1), "Only Echo of Eons itself.");
        }

        [Test]
        public void SixTakesALandFromTheMilledCards()
        {
            var game = new TestGame().Main();
            var six = game.Put(0, Real("Six"));
            game.Put(0, Forest, ZoneType.Graveyard);
            game.PutOnTop(0, Bear);
            var land = game.PutOnTop(0, Real("Drownyard Temple"));
            game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((six, GameTarget.Player(1)));
            game.PassAround();
            Assert.That(game.Options.Count(o => o.Contains("Forest")), Is.EqualTo(0), "It was not milled now.");
            game.Say("Drownyard Temple");
            game.ResolveStack();
            Assert.That((land.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Hand, 3)));
        }

        [Test]
        public void CagedSunOnlyAddsManaOfItsColor()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Forest);
            game.Resolve(0, Real("Caged Sun"), "CCCCCC");
            if (game.State.PendingChoice != null) game.Say("Green");
            Assert.That(bear.Power, Is.EqualTo(3));
            game.Put(0, MockDecks.BasicLand('R'));
            foreach (var land in game.Player(0).Battlefield.Where(c => c.Effective.HasType("Land")).ToList())
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == land.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void BloodchiefAscensionWaitsForThreeCounters()
        {
            var game = new TestGame().Main();
            var ascension = game.Put(0, Real("Bloodchief Ascension"));
            game.Resolve(0, MockDecks.Card("Kill", "{B}", "Sorcery", "Destroy target creature."), "B", On(game.Put(1, Bear)));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            ascension.AddCounters("quest", 3);
            game.Cast(0, MockDecks.Card("Kill", "{B}", "Sorcery", "Destroy target creature."), "B", On(game.Put(1, Bear)));
            game.ResolveStack("Yes");
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((38, 42)));
        }

        [Test]
        public void CankerbloomChoosesOneWhenItIsUsed()
        {
            var game = new TestGame().Main();
            var bloom = game.Put(0, Real("Cankerbloom"));
            var clock = game.Put(1, Real("Midnight Clock"));
            game.GiveMana(0, "G");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First();
            game.Submit(action);
            while (game.State.PendingChoice != null) game.Say(game.Options.First(o => o.Contains("Destroy target artifact") || o.Contains("Midnight Clock")));
            game.ResolveStack();
            Assert.That((bloom.Zone, clock.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }
    }
}

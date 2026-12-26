using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Keywords that change how a spell is cast.
    public sealed partial class KeywordTests
    {
        /// <summary>Puts a card into the hand and casts it for a cost of its own, such as "Dash".</summary>
        private static CardInstance CastFor(TestGame game, string option, CardDefinition card, string mana, params GameTarget[] targets)
        {
            var instance = game.Put(0, card, ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, instance.InstanceId, targets: targets, option: option));
            return instance;
        }

        private static CardInstance CopyOf(TestGame game, CardInstance card)
        {
            game.Resolve(0, TestCards.Sorcery("Create a token that's a copy of target creature you control."), "G", On(card));
            return game.Player(0).Battlefield.Single(c => c.IsToken && c.Name == card.Name);
        }

        // ---------------------------------------------------------------- Dash and blitz (702.109, 702.152)

        [Test]
        public void ADashedCreatureHasHasteAndGoesHome()
        {
            var game = Start();
            var spear = CastFor(game, "Dash", Real("Mardu Shadowspear"), "CB");
            Assert.That(spear.Zone, Is.EqualTo(ZoneType.Stack), "\"If you choose to pay the dash cost rather than the mana cost, you're still casting the spell.\"");
            game.ResolveStack();
            Assert.That(spear.HasKeyword(Keyword.Haste), Is.True);
            game.Attack((spear, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((spear.Zone, spear.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Hand, false)));
        }

        [Test]
        public void WithoutDashNothingOfItCounts()
        {
            var game = Start();
            var spear = game.Resolve(0, Real("Mardu Shadowspear"), "B");
            Assert.That(spear.HasKeyword(Keyword.Haste), Is.False);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
        }

        [Test]
        public void ADashedCreatureThatDiedStaysInTheGraveyard()
        {
            // "If it dies or goes to another zone before then, it will stay where it is."
            var game = Start();
            var spear = CastFor(game, "Dash", Real("Mardu Shadowspear"), "CB");
            game.ResolveStack();
            Destroy(game, spear);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(spear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ACopyOfADashedCreatureStays()
        {
            // "If a creature enters the battlefield as a copy of or becomes a copy of a creature whose dash cost was paid, the copy won't have haste
            // and won't be returned to its owner's hand."
            var game = Start();
            var spear = CastFor(game, "Dash", Real("Mardu Shadowspear"), "CB");
            game.ResolveStack();
            var copy = CopyOf(game, spear);
            Assert.That(copy.HasKeyword(Keyword.Haste), Is.False);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((spear.Zone, copy.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void ABlitzedCreatureHasHasteDrawsACardAndIsSacrificed()
        {
            var game = Start();
            var athlete = CastFor(game, "Blitz", Real("Star Athlete"), "CCCR");
            game.ResolveStack();
            Assert.That(athlete.HasKeyword(Keyword.Haste), Is.True);
            var cards = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((athlete.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, cards + 1)));
        }

        [Test]
        public void ABlitzedCreatureDrawsHoweverItDies()
        {
            // "The triggered ability that lets its controller draw a card triggers when it dies for any reason, not just when you sacrifice it during
            // the end step."
            var game = Start();
            var athlete = CastFor(game, "Blitz", Real("Star Athlete"), "CCCR");
            game.ResolveStack();
            var copy = CopyOf(game, athlete);
            var cards = game.Player(0).Hand.Count;
            Destroy(game, athlete, copy);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1), "The copy was not blitzed.");
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [Test]
        public void TenaciousUnderdogIsBlitzedFromTheGraveyard()
        {
            var game = Start();
            var underdog = game.Put(0, Real("Tenacious Underdog"), ZoneType.Graveyard);
            game.GiveMana(0, "CCBB");
            game.Submit(new CastSpell(0, underdog.InstanceId, option: "Blitz"));
            game.ResolveStack();
            Assert.That((underdog.Zone, game.Player(0).Life, underdog.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, 38, true)));
            game.GiveMana(0, "CB");
            Destroy(game, underdog);
            game.ResolveStack();
            Assert.That(CanDo(game, new CastSpell(0, underdog.InstanceId)), Is.False, "Its mana cost does not count there.");
        }

        // ---------------------------------------------------------------- Spectacle (702.137)

        [Test]
        public void SpectacleNeedsAnOpponentWhoLostLife()
        {
            // "Spectacle cares only that an opponent lost life during the turn, not that the opponent's life total is currently lower than it was."
            var game = Start();
            var spawn = game.Put(0, Real("Spawn of Mayhem"), ZoneType.Hand);
            game.GiveMana(0, "CBB");
            var cast = new CastSpell(0, spawn.InstanceId, option: "Spectacle");
            Assert.That(CanDo(game, cast), Is.False);
            Effects(game).DealDamage(spawn.InstanceId, At(0), 1);
            Assert.That(CanDo(game, cast), Is.False, "You are not an opponent.");
            Effects(game).DealDamage(spawn.InstanceId, At(2), 1);
            Effects(game).ChangeLife(2, 5);
            Assert.That(CanDo(game, cast), Is.True);
            game.Submit(cast);
            game.ResolveStack();
            Assert.That(spawn.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SpectacleDoesNotChangeWhenASpellCanBeCast()
        {
            var game = Start();
            var spawn = game.Put(0, Real("Spawn of Mayhem"), ZoneType.Hand);
            Effects(game).DealDamage(spawn.InstanceId, At(2), 1);
            game.Main(1);
            Effects(game).DealDamage(spawn.InstanceId, At(2), 1);
            PassTo(game, 0);
            game.GiveMana(0, "CBB");
            Assert.That(CanDo(game, new CastSpell(0, spawn.InstanceId, option: "Spectacle")), Is.False);
        }

        [Test]
        public void SpectacleIsForgottenWithTheTurn()
        {
            var game = Start();
            var spawn = game.Put(0, Real("Spawn of Mayhem"), ZoneType.Hand);
            game.Main(3);
            Effects(game).DealDamage(spawn.InstanceId, At(2), 1);
            game.Main(0);
            game.GiveMana(0, "CBB");
            Assert.That(CanDo(game, new CastSpell(0, spawn.InstanceId, option: "Spectacle")), Is.False);
        }

        // ---------------------------------------------------------------- Web-slinging (702.188)

        [Test]
        public void WebSlingingReturnsATappedCreature()
        {
            var game = Start();
            var (bear, elf) = (game.Put(0, Bear), game.Put(0, Named("Elf", 1, 1)));
            var spider = game.Put(0, Real("Spider-Man India"), ZoneType.Hand);
            game.GiveMana(0, "CGW");
            Assert.That(CanDo(game, new CastSpell(0, spider.InstanceId, option: "Web-slinging")), Is.False, "Nobody is tapped.");
            bear.IsTapped = true;
            game.Submit(new CastSpell(0, spider.InstanceId, option: "Web-slinging"));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((bear.Zone, elf.Zone, spider.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, ZoneType.Stack)));
        }

        [Test]
        public void WebSlingingKeepsTheUsualTime()
        {
            // "You must follow all normal timing rules when casting a spell with web-slinging."
            var game = Start();
            var bear = game.Put(0, Bear);
            bear.IsTapped = true;
            var spider = game.Put(0, Real("Spider-Man India"), ZoneType.Hand);
            game.Cast(0, TestCards.Instant("You gain 1 life."), "G");
            game.GiveMana(0, "CGW");
            Assert.That(CanDo(game, new CastSpell(0, spider.InstanceId, option: "Web-slinging")), Is.False);
        }

        // ---------------------------------------------------------------- Warp (702.185)

        [Test]
        public void AWarpedCreatureCanBeCastAgainFromExile()
        {
            // 702.185a: "exile the permanent this spell becomes at the beginning of the next end step. Its owner may cast this card after the current
            // turn has ended for as long as it remains exiled."
            var game = Start();
            var ardent = CastFor(game, "Warp", Real("Weftstalker Ardent"), "R");
            game.ResolveStack();
            Assert.That((ardent.Zone, ardent.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, false)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(ardent.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(1);
            game.Main(0);
            game.GiveMana(0, "R");
            Assert.That(CanDo(game, new CastSpell(0, ardent.InstanceId, option: "Warp")), Is.False, "Only from the hand.");
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, ardent.InstanceId));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(ardent.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ACommanderIsNotWarpedFromTheCommandZone()
        {
            // 702.185a: "You may cast this card from your hand by paying [cost] rather than its mana cost".
            var game = Start();
            var haliya = game.Put(0, Real("Haliya, Guided by Light"), ZoneType.Command, true);
            game.GiveMana(0, "W");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == haliya.InstanceId), Is.False);
            game.GiveMana(0, "CC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == haliya.InstanceId).Option, Is.Null);
        }

        [Test]
        public void AWarpedCardCannotBeCastInTheSameTurn()
        {
            var game = Start();
            var vocalist = CastFor(game, "Warp", Named("Runner", 2, 2, "Flash\nWarp {R}"), "R");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            game.GiveMana(0, "G");
            Assert.That((vocalist.Zone, CanDo(game, new CastSpell(0, vocalist.InstanceId))), Is.EqualTo((ZoneType.Exile, false)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "G");
            Assert.That(CanDo(game, new CastSpell(0, vocalist.InstanceId)), Is.True);
        }

        // ---------------------------------------------------------------- Offering (702.48)

        [Test]
        public void OfferingTakesOffTheManaCostOfWhatIsSacrificed()
        {
            // 702.48c: "Colored and colorless mana in the sacrificed permanent's mana cost reduces mana of the same type in spell's total cost, and
            // any excess reduces that much generic mana in spell's total cost."
            var game = Start();
            var rat = game.Put(0, Named("Rat", 1, 1, "", "Rat", "{1}{B}{B}{B}"));
            game.AdvanceTo(TurnStep.EndStep);
            var patron = game.Put(0, Real("Patron of the Nezumi"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, patron.InstanceId, option: "Rat offering"));
            game.Say("Sacrifice Rat");
            Assert.That((rat.Zone, patron.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, ZoneType.Stack, 0)), "{5}{B}{B} less {1}{B}{B}{B} is {3}, also in an end step.");
        }

        [Test]
        public void OfferingAlsoTakesCommanderTaxOff()
        {
            // 702.48a: "this spell's total cost is reduced by the sacrificed permanent's mana cost".
            var game = Start();
            game.Put(0, Named("Rat", 1, 1, "", "Rat", "{8}{B}"));
            var patron = game.Put(0, Real("Patron of the Nezumi"), ZoneType.Command, true);
            game.Player(0).AddCommanderTax(patron.InstanceId, 2);
            game.GiveMana(0, "B");
            game.Submit(new CastSpell(0, patron.InstanceId, option: "Rat offering"));
            game.Say("Sacrifice Rat");
            Assert.That((patron.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Stack, 0)));
        }

        // ---------------------------------------------------------------- Bargain (702.166)

        [Test]
        public void BargainSacrificesOneArtifactEnchantmentOrToken()
        {
            var game = Start();
            var (bear, relic) = (game.Put(0, Bear), game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact", "")));
            var spell = game.Put(1, TestCards.Instant("You gain 5 life."), ZoneType.Hand);
            game.GiveMana(1, "G");
            PassTo(game, 1);
            game.Submit(new CastSpell(1, spell.InstanceId));
            PassTo(game, 0);
            var ice = game.Put(0, Real("Ice Out"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            // Without it, Ice Out costs {1} more, so there is only one way to cast it.
            game.Submit(new CastSpell(0, ice.InstanceId, targets: new[] { On(spell) }));
            Assert.That(game.State.PendingChoice?.Type, Is.Not.EqualTo(ChoiceType.CastingOption));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((relic.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)), "A bear is none of the three.");
            game.ResolveStack();
            Assert.That((spell.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BackForSecondsPutsACreatureOntoTheBattlefieldWhenBargained(bool isBargained)
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            var (bear, elf) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Named("Elf", 1, 1), ZoneType.Graveyard));
            CastFor(game, isBargained ? "Bargain" : null, Real("Back for Seconds"), "CCB", On(bear), On(elf));
            while (game.State.PendingChoice != null && game.State.Stack.Count == 0) game.Choose(0);
            game.ResolveStack();
            if (isBargained) game.Say("Bear");
            game.ResolveStack();
            Assert.That((bear.Zone, elf.Zone), Is.EqualTo((isBargained ? ZoneType.Battlefield : ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void ACopyOfABargainedSpellIsBargained()
        {
            // "If you copy a bargained spell, the copy is also bargained."
            var game = Start();
            game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            var (bear, elf) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Named("Elf", 1, 1), ZoneType.Graveyard));
            var seconds = CastFor(game, "Bargain", Real("Back for Seconds"), "CCB", On(bear));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.Cast(0, TestCards.Instant("Copy target instant or sorcery spell. You may choose new targets for the copy."), "G", On(seconds));
            game.PassAround();
            while (game.State.PendingChoice?.Type == ChoiceType.Target) game.Choose(game.Options.FindIndex(o => o.Contains("Elf")) is int i && i >= 0 ? i : 0);
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(0);
            Assert.That(new[] { bear, elf }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Offspring (702.175)

        [Test]
        public void OffspringMakesASmallCopy()
        {
            // "It doesn't copy whether that creature is tapped or untapped, whether it has any counters on it".
            var game = Start();
            var instigator = CastFor(game, "Offspring", Real("Agate Instigator"), "CRCR");
            game.PassAround();
            Effects(game).AddCounters(instigator.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.ResolveStack();
            var token = game.Named(0, "Agate Instigator").Single(c => c.IsToken);
            Assert.That((token.Power, token.Toughness, token.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((1, 1, 0)));
            Assert.That(Enumerable.Range(1, 3).Select(p => game.Player(p).Life), Is.All.EqualTo(39), "The token has entered as another creature.");
        }

        [Test]
        public void OffspringWorksWhenTheCreatureIsGone()
        {
            // "If the spell resolves but the creature with offspring leaves the battlefield before the offspring ability resolves, you'll still create
            // a token copy of it."
            var game = Start();
            var instigator = CastFor(game, "Offspring", Real("Agate Instigator"), "CRCR");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Destroy(game, instigator);
            game.ResolveStack();
            Assert.That(game.Named(0, "Agate Instigator").Single().IsToken, Is.True);
        }

        [Test]
        public void WithoutItsOffspringAbilityNothingTriggers()
        {
            // "In the rare case where the creature doesn't have the offspring ability when it enters, the ability won't trigger even if you paid the
            // offspring cost."
            var game = Start();
            game.Put(1, TestCards.Enchantment("All creatures lose all abilities."));
            CastFor(game, "Offspring", Real("Agate Instigator"), "CRCR");
            game.PassAround();
            Assert.That((game.State.Stack.Count, game.Named(0, "Agate Instigator").Count), Is.EqualTo((0, 1)));
        }

        // ---------------------------------------------------------------- Teamwork (702.194)

        [Test]
        public void TeamworkTapsCreaturesWithEnoughPower()
        {
            var game = Start();
            var (bear, elf, theirs) = (game.Put(0, Bear), game.Put(0, Named("Elf", 1, 1)), game.Put(1, Named("Ox", 4, 4)));
            var nuts = game.Put(0, Real("Go Nuts!"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, nuts.InstanceId, targets: new[] { On(bear), On(bear), On(theirs) }, modes: new[] { 0, 1 }, option: "Teamwork"));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((bear.IsTapped, elf.IsTapped, nuts.Zone), Is.EqualTo((true, true, ZoneType.Stack)));
            game.ResolveStack();
            Assert.That((bear.Zone, theirs.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void WithoutTeamworkOnlyOneModeCanBeChosen()
        {
            var game = Start();
            var (bear, theirs) = (game.Put(0, Bear), game.Put(1, Named("Ox", 4, 4)));
            var nuts = game.Put(0, Real("Go Nuts!"), ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That(CanDo(game, new CastSpell(0, nuts.InstanceId, targets: new[] { On(bear), On(bear), On(theirs) }, modes: new[] { 0, 1 })), Is.False);
            Assert.That(CanDo(game, new CastSpell(0, nuts.InstanceId, targets: new[] { On(bear), On(bear), On(theirs) }, modes: new[] { 0, 1 }, option: "Teamwork")), Is.False, "2 power is not enough for teamwork 3.");
            Assert.That(CanDo(game, new CastSpell(0, nuts.InstanceId, targets: new[] { On(bear) }, modes: new[] { 0 })), Is.True);
        }

        [Test]
        public void WeSayTheeNayCostsMoreWithTeamwork()
        {
            var game = Start();
            var bear = game.Put(0, Bear);
            var spell = game.Put(1, TestCards.Instant("You gain 5 life."), ZoneType.Hand);
            game.GiveMana(1, "GCCC");
            PassTo(game, 1);
            game.Submit(new CastSpell(1, spell.InstanceId));
            PassTo(game, 0);
            CastFor(game, "Teamwork", Real("We Say Thee Nay!"), "CU", On(spell));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(bear.IsTapped, Is.True);
            game.ResolveStack();
            Assert.That((spell.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)), "Three mana do not pay {4}.");
        }

        // ---------------------------------------------------------------- Undaunted (702.125), devoid (702.114), flash (702.8)

        [Test]
        public void UndauntedCountsOpponentsWhoAreStillThere()
        {
            var game = Start();
            var giant = game.Put(0, Named("Giant", 5, 5, "Undaunted", "Giant", "{4}{G}"), ZoneType.Hand);
            game.GiveMana(0, "CG");
            Assert.That(CanDo(game, new CastSpell(0, giant.InstanceId)), Is.True, "Three opponents take off {3}.");
            game.Submit(new Concede(3));
            Assert.That(CanDo(game, new CastSpell(0, giant.InstanceId)), Is.False, "\"Players who have left the game are not counted\".");
        }

        [Test]
        public void DevoidIsColorlessEverywhere()
        {
            var game = Start();
            var drone = Named("Drone", 2, 2, "Devoid", "Eldrazi Drone", "{1}{B}");
            var cards = new[] { ZoneType.Hand, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Library }.Select(zone => game.Put(0, drone, zone)).ToList();
            Assert.That(cards.Select(c => c.Effective.Colors.Count()), Is.All.EqualTo(0));
        }

        [Test]
        public void FlashIsForAnyTimeOfAnInstant()
        {
            var game = Start();
            var cat = game.Put(1, Named("Cat", 2, 2, "Flash"), ZoneType.Hand);
            game.Cast(0, TestCards.Sorcery("You gain 1 life."), "G");
            PassTo(game, 1);
            game.GiveMana(1, "G");
            game.Submit(new CastSpell(1, cat.InstanceId));
            game.PassAround();
            Assert.That((cat.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1)));
        }
    }
}

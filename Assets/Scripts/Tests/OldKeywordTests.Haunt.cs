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
    // Haunt, aura swap, fortify, fateseal and beam me up.
    public sealed partial class OldKeywordTests
    {
        private static CardDefinition Rock(string name = "Rock", string text = "") => MockDecks.Card(name, "{2}", "Artifact", text);
        private static CardDefinition Aura(string name, string enchants, string text) => MockDecks.Card(name, "{G}", "Enchantment — Aura", $"Enchant {enchants}\n{text}");
        private static void Bounce(TestGame game, params CardInstance[] cards)
        {
            ((IGameEffects)game.Engine).MoveCards(cards.Select(c => c.InstanceId).ToList(), ZoneType.Hand);
            game.Notice();
        }

        // ---------------------------------------------------------------- Haunt (702.55)

        [Test]
        public void AHauntingCreatureIsExiledAndRemembersWhomItHaunts()
        {
            var game = EmptyHands();
            var (bear, ogre) = (game.Put(1, Bear), game.Put(1, Ogre));
            var hunter = game.Cast(0, Real("Blind Hunter"), "WWBB");
            game.ResolveStack(game.Player(2).Name);
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((42, 38)));

            Destroy(game, hunter);
            game.ResolveStack("Bear");
            Assert.That((hunter.Zone, hunter.Haunts), Is.EqualTo((ZoneType.Exile, ((int, int)?)(bear.InstanceId, bear.ZoneChangeCount))));
            Destroy(game, ogre);
            Assert.That(game.State.PendingChoice, Is.Null, "It haunts the other one.");
            Destroy(game, bear);
            game.ResolveStack(game.Player(3).Name);
            Assert.That((game.Player(0).Life, game.Player(3).Life, hunter.Zone), Is.EqualTo((44, 38, ZoneType.Exile)));
        }

        [Test]
        public void AHauntedCreatureThatLeavesAnotherWayIsNotHauntedAnyMore()
        {
            var game = EmptyHands();
            var (bear, hunter) = (game.Put(1, Bear), game.Put(0, Real("Blind Hunter")));
            Destroy(game, hunter);
            game.ResolveStack();
            Bounce(game, bear);
            game.Engine.MoveCard(bear, ZoneType.Battlefield);
            Destroy(game, bear);
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 0)), "It is another object now (400.7).");
        }

        [Test]
        public void SomethingThatIsNoCreatureAnyMoreIsStillHaunted()
        {
            // 702.55b: "The phrase 'creature it haunts' refers to the object targeted by the haunt ability, regardless of whether or not that object is still a creature."
            var game = EmptyHands(2);
            var keep = game.Put(0, MockDecks.Card("Living Keep", "", "Land", "{0}: This land becomes a 2/2 Elemental creature until end of turn. It's still a land."));
            var hunter = game.Put(0, Real("Blind Hunter"));
            game.Use(0, keep, "becomes a 2/2");
            game.ResolveStack();
            Destroy(game, hunter);
            game.ResolveStack();
            Assert.That(hunter.Haunts?.CardId, Is.EqualTo(keep.InstanceId));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(keep.IsCreature, Is.False);
            Destroy(game, keep);
            game.ResolveStack(game.Player(1).Name);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void HauntNeedsACreatureAndACard()
        {
            var game = EmptyHands(2);
            var hunter = game.Put(0, Real("Blind Hunter"));
            Destroy(game, hunter);
            game.ResolveStack();
            Assert.That(hunter.Zone, Is.EqualTo(ZoneType.Graveyard), "Without any creature the ability has no target.");

            game.Put(1, Bear);
            hunter = game.Put(0, Real("Blind Hunter"));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature."), "G", On(hunter));
            var token = game.Named(0, "Blind Hunter").Single(c => c.IsToken);
            while (game.State.PendingChoice != null) game.Say(game.Player(1).Name);
            game.ResolveStack();
            Destroy(game, token);
            game.ResolveStack("Bear");
            Destroy(game, game.Named(1, "Bear").Single());
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 0)), "A token is gone and haunts nothing.");
        }

        [Test]
        public void TheHauntingCardCanBeStoppedInTheGraveyard()
        {
            var game = EmptyHands(2);
            var (bear, hunter) = (game.Put(1, Bear), game.Put(0, Real("Blind Hunter")));
            Destroy(game, hunter);
            game.Engine.MoveCard(hunter, ZoneType.Hand);
            game.ResolveStack();
            Assert.That(hunter.Zone, Is.EqualTo(ZoneType.Hand));
            Destroy(game, bear);
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 0)));
        }

        [Test]
        public void ASpellHauntsAfterItResolved()
        {
            var game = EmptyHands();
            var bear = game.Put(1, Bear);
            for (var player = 1; player < 4; player++) InHand(game, Forest, player);
            var cry = game.Resolve(0, Real("Cry of Contrition"), "B", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That((game.Player(1).Hand.Count, cry.Zone, cry.Haunts?.CardId), Is.EqualTo((0, ZoneType.Exile, (int?)bear.InstanceId)));
            Destroy(game, bear);
            game.ResolveStack(game.Player(3).Name);
            Assert.That((game.Player(2).Hand.Count, game.Player(3).Hand.Count), Is.EqualTo((1, 0)));
        }

        [Test]
        public void ASpellThatDoesNotResolveHauntsNothing()
        {
            // 702.55a: "When this spell is put into a graveyard during its resolution."
            var game = EmptyHands(2);
            var bear = game.Put(1, Bear);
            var cry = game.Cast(0, Real("Cry of Contrition"), "B", GameTarget.Player(1));
            game.Pass();
            game.Cast(1, Counterspell, "UU", GameTarget.Card(cry.InstanceId));
            game.ResolveStack();
            Assert.That((cry.Zone, cry.Haunts.HasValue), Is.EqualTo((ZoneType.Graveyard, false)));

            while (game.State.PriorityPlayerId != 0) game.Pass();
            var seize = game.Cast(0, Real("Seize the Soul"), "BBBB", On(bear));
            game.Put(1, Ogre);
            Bounce(game, bear);
            game.ResolveStack();
            Assert.That((seize.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Graveyard, (PendingChoice)null)), "Without a legal target it does not resolve.");
        }

        [Test]
        public void SeizeTheSoulNeedsATargetForItsToken()
        {
            // "If you can't choose a nonwhite nonblack creature to target when the haunted creature is put into a graveyard, or if the target becomes illegal, you don't get a token."
            var game = EmptyHands(2);
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Seize the Soul"), "BBBB", On(bear));
            game.ResolveStack();
            var spirit = game.Named(0, "Spirit").Single();
            // The only creature left is the Spirit itself, so that is haunted.
            Assert.That(game.Player(0).Exile.Single(c => c.Name == "Seize the Soul").Haunts?.CardId, Is.EqualTo(spirit.InstanceId));
            Destroy(game, spirit);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield, Is.Empty);
        }

        [Test]
        public void OrzhovPontiffChoosesItsModeEachTime()
        {
            // "The mode chosen when this creature enters may be different than the mode chosen when the creature it haunts is put into a graveyard."
            var game = EmptyHands(2);
            var (bear, ogre, mine) = (game.Put(1, Bear), game.Put(1, Ogre), game.Put(0, Bear));
            var pontiff = game.Cast(0, Real("Orzhov Pontiff"), "WBB");
            game.ResolveStack("get +1/+1");
            Assert.That((mine.Power, bear.Power), Is.EqualTo((3, 2)));
            Destroy(game, pontiff);
            game.ResolveStack("Ogre");
            Destroy(game, ogre);
            game.ResolveStack("get -1/-1");
            Assert.That((mine.Power, bear.Power), Is.EqualTo((3, 1)));
        }

        [Test]
        public void ExhumerThrullReturnsTheHauntedCreature()
        {
            // "If you own the creature Exhumer Thrull was haunting, that creature will generally be a legal target for the haunt trigger to return to your hand."
            var game = EmptyHands(2);
            var (bear, thrull) = (game.Put(0, Bear), game.Put(0, Real("Exhumer Thrull")));
            Destroy(game, thrull);
            game.ResolveStack();
            Destroy(game, bear);
            game.ResolveStack();
            Assert.That((bear.Zone, thrull.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Exile)));
        }

        [Test]
        public void GravenDominatorMakesEachOtherCreatureSmall()
        {
            var game = EmptyHands(2);
            var (bear, ogre) = (game.Put(1, Bear), game.Put(0, Ogre));
            ((IGameEffects)game.Engine).AddCounters(ogre.InstanceId, CounterType.PlusOnePlusOne, 1);
            var dominator = game.Cast(0, Real("Graven Dominator"), "WWWWWW");
            game.ResolveStack();
            // "It will not overwrite effects that modify power or toughness (whether from a static ability, counters, or a resolved spell or ability)."
            Assert.That((bear.Power, ogre.Power, dominator.Power), Is.EqualTo((1, 2, 4)));
            Destroy(game, dominator);
            game.ResolveStack("Bear");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(ogre.Power, Is.EqualTo(4));
            Destroy(game, bear);
            game.ResolveStack();
            Assert.That(ogre.Power, Is.EqualTo(2));
        }

        [Test]
        public void BenedictionOfMoonsCountsThePlayersEachTime()
        {
            // "'For each player' means for each player currently in the game ... players who have been eliminated ... don't count toward the total."
            var game = EmptyHands();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Benediction of Moons"), "W");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
            game.Submit(new Concede(3));
            Destroy(game, bear);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(47));
        }

        [Test]
        public void HauntsOfTheOtherCards()
        {
            var game = EmptyHands(2);
            var (moon, crusade) = (game.Put(1, Enchantment("You have hexproof.")), game.Put(1, MockDecks.Card("Second Moon", "{G}", "Enchantment", "Creatures you control get +0/+0.")));
            var bear = game.Put(0, Bear);
            var thrull = game.Cast(0, Real("Absolver Thrull"), "WWWW");
            game.ResolveStack("Second Moon");
            Assert.That((crusade.Zone, moon.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            Destroy(game, thrull);
            game.ResolveStack();
            Destroy(game, bear);
            game.ResolveStack();
            Assert.That(moon.Zone, Is.EqualTo(ZoneType.Graveyard));

            var (hurt, other, euthanist) = (game.Put(1, Ogre), game.Put(1, Ogre), game.Put(0, Real("Orzhov Euthanist")));
            Destroy(game, euthanist);
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            var haunted = euthanist.Haunts?.CardId == hurt.InstanceId ? hurt : other;
            var left = haunted == hurt ? other : hurt;
            ((IGameEffects)game.Engine).DealDamage(euthanist.InstanceId, On(left), 1);
            Destroy(game, haunted);
            game.ResolveStack();
            Assert.That(left.Zone, Is.EqualTo(ZoneType.Graveyard), "It was dealt damage this turn.");
        }

        // ---------------------------------------------------------------- Aura swap (702.65)

        [Test]
        public void AuraSwapExchangesTheAura()
        {
            var game = EmptyHands(2);
            var bear = game.Put(0, Bear);
            var wings = game.Resolve(0, Real("Arcanum Wings"), "UU", On(bear));
            var (strength, _, _) = (InHand(game, Aura("Great Strength", "creature", "Enchanted creature gets +5/+5.")), InHand(game, Aura("Rich Soil", "land", "Enchanted land has hexproof.")), InHand(game, Bear));
            game.GiveMana(0, "UUU");
            game.Use(0, wings, "Aura swap");
            game.ResolveStack();
            Assert.That(game.Options.Count, Is.EqualTo(2), "The other Aura cannot enchant a creature: " + string.Join(" | ", game.Options));
            game.Say("Great Strength");
            Assert.That((wings.Zone, strength.Zone, strength.AttachedToId, bear.Power, bear.HasKeyword(Keyword.Flying)), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, (int?)bear.InstanceId, 7, false)));
        }

        [Test]
        public void AuraSwapDoesNothingWhenHalfOfItIsNotPossible()
        {
            // "If on resolution, half the exchange can't be completed (such as if the only Aura in your hand can't enchant the permanent), nothing happens."
            var game = EmptyHands(2);
            var bear = game.Put(0, Bear);
            var wings = game.Resolve(0, Real("Arcanum Wings"), "UU", On(bear));
            var soil = InHand(game, Aura("Rich Soil", "land", "Enchanted land has hexproof."));
            game.GiveMana(0, "UUU");
            game.Use(0, wings, "Aura swap");
            game.ResolveStack();
            Assert.That((wings.Zone, soil.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, (PendingChoice)null)));

            // 702.65b: "You activate the aura swap ability of an Aura that you control but you don't own. The ability has no effect."
            InHand(game, Aura("Great Strength", "creature", "Enchanted creature gets +5/+5."));
            var theirs = game.Put(1, Real("Arcanum Wings"));
            (theirs.ControllerId, theirs.AttachedToId) = (0, bear.InstanceId);
            game.GiveMana(0, "UUU");
            game.Use(0, theirs, "Aura swap");
            game.ResolveStack();
            Assert.That((theirs.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Battlefield, (PendingChoice)null)));
        }

        [Test]
        public void AuraSwapOfAnAuraThatHasLeft()
        {
            var game = EmptyHands(2);
            var bear = game.Put(0, Bear);
            var wings = game.Resolve(0, Real("Arcanum Wings"), "UU", On(bear));
            var strength = InHand(game, Aura("Great Strength", "creature", "Enchanted creature gets +5/+5."));
            game.GiveMana(0, "UUU");
            game.Use(0, wings, "Aura swap");
            Destroy(game, wings);
            game.ResolveStack();
            Assert.That((wings.Zone, strength.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));
        }

        // ---------------------------------------------------------------- Fortify (702.67)

        [Test]
        public void FortifyAttachesToALandOfYours()
        {
            var game = EmptyHands(2);
            var (land, theirs, bear) = (game.Put(0, Forest), game.Put(1, Forest), game.Put(0, Bear));
            var garrison = game.Resolve(0, Real("Darksteel Garrison"), "CC");
            Assert.That((garrison.AttachedToId, garrison.Zone), Is.EqualTo(((int?)null, ZoneType.Battlefield)), "It stays without a land.");
            game.GiveMana(0, "CCC");
            game.AssertRejected(new ActivateAbility(0, garrison.InstanceId, 0, new[] { On(theirs) }), "target");
            game.AssertRejected(new ActivateAbility(0, garrison.InstanceId, 0, new[] { On(bear) }), "target");
            game.Use(0, garrison, "Fortify", On(land));
            game.ResolveStack();
            Assert.That((garrison.AttachedToId, land.HasKeyword(Keyword.Indestructible), theirs.HasKeyword(Keyword.Indestructible)), Is.EqualTo(((int?)land.InstanceId, true, false)));

            // "The second ability triggers whenever the fortified land becomes tapped, not just when it's tapped for mana."
            ((IGameEffects)game.Engine).SetTapped(land.InstanceId, true);
            game.Notice();
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(3));

            Destroy(game, land);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Engine.MoveCard(land, ZoneType.Hand);
            game.Notice();
            Assert.That((garrison.Zone, garrison.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (int?)null)), "It stays on the battlefield when the land leaves.");
            game.GiveMana(0, "CCC");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "CCC");
            var other = game.Put(0, Forest);
            game.AssertRejected(new ActivateAbility(0, garrison.InstanceId, 0, new[] { On(other) }), "main phase");
        }

        [Test]
        public void TheGarrisonDiesBeforeItsLand()
        {
            // "If Darksteel Garrison and the fortified land would be destroyed at the same time, only Darksteel Garrison is destroyed."
            var game = EmptyHands(2);
            var (land, garrison) = (game.Put(0, Forest), game.Put(0, Real("Darksteel Garrison")));
            game.GiveMana(0, "CCC");
            game.Use(0, garrison, "Fortify", On(land));
            game.ResolveStack();
            Destroy(game, land, garrison);
            Assert.That((land.Zone, garrison.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void TheGarrisonHasToHelpSomebody()
        {
            // "The triggered ability is mandatory. If you don't have a creature to target, you must target another player's creature, if possible."
            var game = EmptyHands(2);
            var (land, garrison, bear) = (game.Put(0, Forest), game.Put(0, Real("Darksteel Garrison")), game.Put(1, Bear));
            game.GiveMana(0, "CCC");
            game.Use(0, garrison, "Fortify", On(land));
            game.ResolveStack();
            game.Submit(new TapForMana(0, land.InstanceId));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(3));
        }

        [Test]
        public void AFortificationComesOffWhatIsNoLand()
        {
            // 301.6: "It can't legally be attached to an object that isn't a land", and "a Fortification that's also a creature (not a land) can't fortify a land."
            var game = EmptyHands(2);
            var (land, garrison) = (game.Put(0, Forest), game.Put(0, Real("Darksteel Garrison")));
            game.GiveMana(0, "CCC");
            game.Use(0, garrison, "Fortify", On(land));
            game.ResolveStack();
            game.Resolve(0, Instant("Target land becomes an artifact until end of turn."), "G", On(land));
            if (!land.Effective.HasType("Land")) Assert.That(garrison.AttachedToId, Is.Null);

            var other = game.Put(0, Forest);
            game.GiveMana(0, "CCC");
            game.Use(0, garrison, "Fortify", On(other));
            game.ResolveStack();
            Assert.That(garrison.AttachedToId, Is.EqualTo(other.InstanceId));
            game.Resolve(0, Instant("Target artifact becomes a 5/5 artifact creature until end of turn."), "G", On(garrison));
            game.Notice();
            Assert.That((garrison.IsCreature, garrison.AttachedToId, garrison.Zone), Is.EqualTo((true, (int?)null, ZoneType.Battlefield)));
        }

        [Test]
        public void CampRewardsTheColorOfTheMana()
        {
            var game = EmptyHands(2);
            var (forest, tower, camp) = (game.Put(0, Forest), game.Put(0, MockDecks.Card("Bright Tower", "", "Land", "{T}: Add {R}{W}.")), game.Put(0, Real("C.A.M.P.")));
            var (bear, ogre) = (game.Put(0, Bear), game.Put(0, Ogre));
            game.GiveMana(0, "CCC");
            game.Use(0, camp, "Fortify", On(forest));
            game.ResolveStack();
            game.Submit(new TapForMana(0, forest.InstanceId));
            game.ResolveStack("Ogre");
            Assert.That((ogre.Power, game.Named(0, "Junk").Count), Is.EqualTo((4, 0)), "Green mana and a red creature.");

            game.Player(0).ManaPool.Clear();
            game.GiveMana(0, "CCC");
            game.Use(0, camp, "Fortify", On(tower));
            game.ResolveStack();
            // "If the fortified land produced more than one color of mana, you'll create a Junk token as long as the target creature is at least one of those colors."
            game.Submit(new TapForMana(0, tower.InstanceId));
            game.ResolveStack("Ogre");
            Assert.That((ogre.Power, game.Named(0, "Junk").Count, bear.Power), Is.EqualTo((5, 1, 2)));
        }

        // ---------------------------------------------------------------- Fateseal (701.29)

        [Test]
        public void FatesealLooksAtAnOpponentsLibrary()
        {
            // "The opponent chosen for the fateseal action doesn't have to be the player who controlled the target creature."
            var game = EmptyHands();
            var bear = game.Put(1, Bear);
            var (second, first) = (game.PutOnTop(2, Forest), game.PutOnTop(2, Ogre));
            game.Cast(0, Real("Spin into Myth"), "UUUUU", On(bear));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains(game.Player(0).Name)), Is.False);
            game.Say(game.Player(2).Name);
            Assert.That(PlaceInLibrary(game, bear), Is.EqualTo(0));
            game.Say("Ogre");
            Finish(game);
            var library = game.Player(2).Library;
            Assert.That(library.Count - 1 - PlaceInLibrary(game, first), Is.LessThan(2), "On the bottom.");
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void MesmericSliverSeesItselfEnter()
        {
            // "This ability triggers when Mesmeric Sliver itself enters."
            var game = EmptyHands(2);
            var top = game.PutOnTop(1, Ogre);
            game.Cast(0, Real("Mesmeric Sliver"), "UUUU");
            game.ResolveStack();
            game.Say("Yes");
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Library));
            Finish(game);
            top = game.PutOnTop(0, Ogre);
            // The controller of the Sliver that enters looks at the library of an opponent.
            game.Main(1);
            game.Cast(1, MockDecks.Creature("Plain Sliver", "{1}", "Sliver", 1, 1), "C");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice?.PlayerId, Is.EqualTo(1));
            Finish(game);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Library));
        }

        // ---------------------------------------------------------------- Beam me up (702.196)

        [Test]
        public void BeamMeUpCastsFromTheGraveyard()
        {
            var game = EmptyHands(2);
            var bear = game.Put(0, Bear);
            var action = InGraveyard(game, Real("Boarding Action"));
            game.GiveMana(0, "RR");
            game.AssertRejected(new CastSpell(0, action.InstanceId, option: "Beam me up"), "mana");
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, action.InstanceId, option: "Beam me up"));
            game.Say("Bear");
            Assert.That((bear.Zone, action.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Stack)), "The creature is returned as a cost.");
            game.ResolveStack();
            // "A spell cast using beam me up will always be exiled afterward, whether it resolves, is countered, or leaves the stack in some other way."
            Assert.That((action.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Exile, 1)));
        }

        [Test]
        public void BeamMeUpNeedsACreatureAndExilesACounteredSpell()
        {
            var game = EmptyHands(2);
            var action = InGraveyard(game, Real("Boarding Action"));
            game.GiveMana(0, "RRR");
            Assert.That(game.CountActions<CastSpell>(0), Is.EqualTo(0));
            game.Put(0, Bear);
            game.Submit(new CastSpell(0, action.InstanceId, option: "Beam me up"));
            game.Say("Bear");
            game.Pass();
            game.Cast(1, Counterspell, "UU", GameTarget.Card(action.InstanceId));
            game.ResolveStack();
            Assert.That(action.Zone, Is.EqualTo(ZoneType.Exile));
            // "You must still follow any timing restrictions and permissions, including those based on the card's type."
            var other = InGraveyard(game, Real("Boarding Action"));
            game.Put(0, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "RRR");
            Assert.That(game.Engine.SubmitAction(new CastSpell(0, other.InstanceId, option: "Beam me up")).IsAccepted, Is.False);
        }

        [Test]
        public void ScottyGivesBeamMeUpAndIsNotBeamedForIt()
        {
            // "Scotty can't be returned to your hand to pay the beam me up cost of spells cast with the beam me up ability granted by his ability.
            // He can be returned to your hand to pay the beam me up cost of spells that are cast using their own beam me up abilities."
            var game = EmptyHands(2);
            var scotty = game.Put(0, Real("Scotty, Miracle Worker"));
            var (bolt, bear) = (InGraveyard(game, LightningBolt), InGraveyard(game, Bear));
            game.GiveMana(0, "RGG");
            Assert.That(game.CountActions<CastSpell>(0), Is.EqualTo(0), "Nobody else is there to be beamed up.");
            var ogre = game.Put(0, Ogre);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId), Is.False, "Only an instant or sorcery spell.");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { GameTarget.Player(1) }));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((ogre.Zone, scotty.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, bolt.Zone), Is.EqualTo((37, ZoneType.Exile)));

            var action = InGraveyard(game, Real("Boarding Action"));
            game.Player(0).ManaPool.Clear();
            game.GiveMana(0, "RRR");
            game.Submit(new CastSpell(0, action.InstanceId, option: "Beam me up"));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((scotty.Zone, action.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Stack)));
        }

        [Test]
        public void ScottyWorksOnlyInYourMainPhases()
        {
            var game = EmptyHands(2);
            game.Put(0, Real("Scotty, Miracle Worker"));
            game.Put(0, Ogre);
            var bolt = InGraveyard(game, LightningBolt);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "R");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bolt.InstanceId), Is.False);
            game.Main(0);
            game.GiveMana(0, "R");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bolt.InstanceId), Is.True);
        }

        [Test]
        public void MaroonedCannotBeBeamedUp()
        {
            // "A permanent that "can't be beamed up" can't be returned to a player's hand to pay a beam me up cost.
            // It can still be the target of spells that were cast using their beam me up abilities."
            var game = EmptyHands(2);
            var (bear, ogre) = (game.Put(0, Bear), game.Put(0, Ogre));
            game.Resolve(0, Real("Marooned"), "U", On(bear));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Say("Don't"); else game.Pass();
            }
            var energy = InGraveyard(game, Real("Pure Energy"));
            game.GiveMana(0, "WWW");
            game.Submit(new CastSpell(0, energy.InstanceId, targets: new[] { On(bear) }, option: "Beam me up"));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((ogre.Zone, bear.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
            game.ResolveStack();
            Assert.That((bear.Power, energy.Zone), Is.EqualTo((4, ZoneType.Exile)));
            var other = InGraveyard(game, Real("Boarding Action"));
            game.GiveMana(0, "RRR");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == other.InstanceId), Is.False, "Only the marooned one is left.");
        }
    }
}

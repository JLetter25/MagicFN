using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Real cards that wait for a later moment, look back at what happened this turn, or make tokens with abilities.
    /// </summary>
    public sealed class HistoryAndTokenTests
    {
        private static GameTarget On(CardInstance card) => GameTarget.Card(card.InstanceId);
        private static CardInstance[] Named(TestGame game, int player, string name) => game.Player(player).Battlefield.Where(c => c.Name == name).ToArray();
        private static int Hand(TestGame game, int player) => game.Player(player).Hand.Count;
        private static CardDefinition Card(string name, string cost, string type, string text, int? power = null, int? toughness = null) =>
            MockDecks.Card(name, cost, type, text, power, toughness);

        // ---------------------------------------------------------------- Later

        [Test]
        public void ACardExiledByFlickerwispReturnsAtTheNextEndStep()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Put(1, TestCards.MindStone);
            game.Resolve(0, Card("Flickerwisp", "{1}{W}{W}", "Creature — Elemental",
                "Flying\nWhen this creature enters, exile another target permanent. Return that card to the battlefield under its owner's control at the beginning of the next end step.", 3, 1), "WWW");
            game.Choose(ChoiceType.Target, "Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));

            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(bear.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void ATokenFromKikiJikiHasHasteAndIsSacrificedAtTheNextEndStep()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var kiki = game.Put(0, Card("Kiki-Jiki, Mirror Breaker", "{2}{R}{R}{R}", "Legendary Creature — Goblin Shaman",
                "Haste\n{T}: Create a token that's a copy of target nonlegendary creature you control, except it has haste. Sacrifice it at the beginning of the next end step.", 2, 2));
            game.Submit(new ActivateAbility(0, kiki.InstanceId, targets: new[] { On(bear) }));
            game.PassAround();
            var token = Named(game, 0, "Bear").Single(c => c.IsToken);
            Assert.That(token.HasKeyword("Haste"), Is.True);

            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(Named(game, 0, "Bear"), Is.EqualTo(new[] { bear }));
        }

        [Test]
        public void ADelayedTriggerHappensOnlyOnce()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.Sorcery("Draw two cards at the beginning of the next end step."), "G");
            var before = Hand(game, 0);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(Hand(game, 0), Is.EqualTo(before + 2));
            Assert.That(game.State.Stack, Is.Empty);

            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That(game.State.Stack, Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SomebodyWhoDoesNotPayForAPactLoses(bool pays)
        {
            var game = new TestGame().Main();
            game.Resolve(0, Card("Summoner's Pact", "{0}", "Instant",
                "Search your library for a green creature card, reveal it, put it into your hand, then shuffle.\nAt the beginning of your next upkeep, pay {2}{G}{G}. If you don't, you lose the game."), "");
            for (var i = 0; i < 4; i++) game.Put(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            game.Choose(pays ? 0 : game.Options.IndexOf("Don't pay"));
            Assert.That(game.Player(0).HasLost, Is.EqualTo(!pays));
        }

        // ---------------------------------------------------------------- What happened this turn

        [Test]
        public void OnlyTheSecondCardThatAnOpponentDrawsGivesACard()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Faerie Mastermind", "{1}{U}", "Creature — Faerie Rogue", "Flash\nFlying\nWhenever an opponent draws their second card each turn, you draw a card.\n{3}{U}: Each player draws a card.", 2, 1));
            var draw = TestCards.Instant("Draw a card.");
            var before = Hand(game, 0);
            game.Pass();
            foreach (var expected in new[] { 0, 1, 1 })
            {
                if (game.State.PriorityPlayerId != 1) game.Pass();
                game.Cast(1, draw, "G");
                game.ResolveStack();
                Assert.That(Hand(game, 0), Is.EqualTo(before + expected));
            }
        }

        [Test]
        public void OrcishBowmastersShootsForEachCardExceptTheFirstOfADrawStep()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Card("Orcish Bowmasters", "{1}{B}", "Creature — Orc Archer",
                "Flash\nWhen this creature enters and whenever an opponent draws a card except the first one they draw in each of their draw steps, this creature deals 1 damage to any target. Then amass Orcs 1.", 1, 1), "BB");
            game.Choose(ChoiceType.Target, "P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            var army = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((army.Power, army.Effective.HasType("Orc"), army.Effective.HasType("Army")), Is.EqualTo((1, true, true)));

            game.AdvanceTo(TurnStep.Draw, 1);
            Assert.That(game.State.Stack, Is.Empty, "The first card of the draw step does not count.");
            game.Pass();
            game.Pass();
            game.Pass();
            game.Pass();
            game.Main(1);
            game.Resolve(1, TestCards.Sorcery("Draw a card."), "G");
            game.Choose(ChoiceType.Target, "P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            Assert.That(army.Power, Is.EqualTo(2), "The same Army grows.");
        }

        [Test]
        public void SeveralCreaturesThatDieTogetherGiveOneCard()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Morbid Opportunist", "{2}{B}", "Creature — Human Rogue", "Whenever one or more other creatures die, draw a card. This ability triggers only once each turn.", 1, 3));
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            var before = Hand(game, 0);
            game.Resolve(0, TestCards.Sorcery("Creatures your opponents control get -2/-2 until end of turn."), "G");
            game.ResolveStack();
            Assert.That(Hand(game, 0), Is.EqualTo(before + 1));
        }

        [Test]
        public void SeveralCreaturesThatHitOnePlayerTogetherTriggerOnceForThatPlayer()
        {
            var game = new TestGame().Main();
            game.Put(0, TestCards.Enchantment("Whenever one or more creatures you control deal combat damage to a player, draw a card."));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, TestGame.Bear)).ToList();
            var before = Hand(game, 0);
            game.Attack((bears[0], GameTarget.Player(1)), (bears[1], GameTarget.Player(1)), (bears[2], GameTarget.Player(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(Hand(game, 0), Is.EqualTo(before + 2), "One for P1 and one for P2.");
        }

        [TestCase(false, -1)]
        [TestCase(true, -13)]
        public void TragicSlipIsStrongerWhenACreatureDied(bool hasDied, int change)
        {
            var game = new TestGame().Main();
            var big = game.Put(1, MockDecks.Creature("Giant", "{G}", "Giant", 20, 20));
            if (hasDied) game.Resolve(0, TestCards.LightningBolt, "R", On(game.Put(1, TestGame.Bear)));
            game.Resolve(0, Card("Tragic Slip", "{B}", "Instant",
                "Target creature gets -1/-1 until end of turn.\nMorbid — That creature gets -13/-13 until end of turn instead if a creature died this turn."), "B", On(big));
            Assert.That(big.Power, Is.EqualTo(20 + change));
        }

        [TestCase(2, ZoneType.Battlefield)]
        [TestCase(3, ZoneType.Exile)]
        public void DispatchOnlyExilesWithThreeArtifacts(int artifacts, ZoneType expected)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < artifacts; i++) game.Put(0, TestCards.MindStone);
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Card("Dispatch", "{W}", "Instant", "Tap target creature.\nMetalcraft — If you control three or more artifacts, exile that creature."), "W", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(expected));
            if (expected == ZoneType.Battlefield) Assert.That(bear.IsTapped, Is.True);
        }

        [TestCase(6, 3)]
        [TestCase(7, 5)]
        public void CabalRitualLooksAtTheGraveyard(int cards, int mana)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < cards; i++) game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.Resolve(0, Card("Cabal Ritual", "{1}{B}", "Instant",
                "Add {B}{B}{B}.\nThreshold — Add {B}{B}{B}{B}{B} instead if there are seven or more cards in your graveyard."), "BB");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(mana));
        }

        // ---------------------------------------------------------------- Hands

        [Test]
        public void DarkDealReplacesEachHandWithOneCardLess()
        {
            var game = new TestGame().Main();
            var hands = Enumerable.Range(0, 4).Select(i => Hand(game, i)).ToList();
            game.Resolve(0, Card("Dark Deal", "{2}{B}", "Sorcery", "Each player discards all the cards in their hand, then draws that many cards minus one."), "BBB");
            Assert.That(Enumerable.Range(0, 4).Select(i => Hand(game, i)), Is.EqualTo(hands.Select(h => h - 1)));
        }

        [Test]
        public void WindfallDrawsAsManyAsTheLargestHand()
        {
            var game = new TestGame().Main();
            var largest = Enumerable.Range(0, 4).Max(i => Hand(game, i));
            game.Resolve(0, Card("Windfall", "{2}{U}", "Sorcery", "Each player discards their hand, then draws cards equal to the greatest number of cards a player discarded this way."), "UUU");
            Assert.That(Enumerable.Range(0, 4).Select(i => Hand(game, i)), Is.All.EqualTo(largest));
        }

        [Test]
        public void LoranGivesACardToTheActivatingPlayerAndOneOpponent()
        {
            var game = new TestGame().Main();
            var loran = game.Put(0, Card("Loran of the Third Path", "{2}{W}", "Legendary Creature — Human Artificer",
                "Vigilance\nWhen Loran enters, destroy up to one target artifact or enchantment.\n{T}: You and target opponent each draw a card.", 2, 1));
            var before = Enumerable.Range(0, 4).Select(i => Hand(game, i)).ToList();
            game.Submit(new ActivateAbility(0, loran.InstanceId, targets: new[] { GameTarget.Player(2) }));
            game.PassAround();
            Assert.That(Enumerable.Range(0, 4).Select(i => Hand(game, i) - before[i]), Is.EqualTo(new[] { 1, 0, 1, 0 }));
        }

        [Test]
        public void SnapUntapsTheLandsThatThePlayerPicks()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            var lands = Enumerable.Range(0, 3).Select(_ => game.Put(0, TestGame.Forest)).ToList();
            foreach (var land in lands) land.IsTapped = true;
            game.Resolve(0, Card("Snap", "{1}{U}", "Instant", "Return target creature to its owner's hand. Untap up to two lands."), "UU", On(bear));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(lands.Count(l => l.IsTapped), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Tokens

        [Test]
        public void WurmcoilEngineLeavesTwoDifferentTokens()
        {
            var game = new TestGame().Main();
            var wurm = game.Put(0, Card("Wurmcoil Engine", "{6}", "Artifact Creature — Phyrexian Wurm",
                "Deathtouch, lifelink\nWhen this creature dies, create a 3/3 colorless Phyrexian Wurm artifact creature token with deathtouch and a 3/3 colorless Phyrexian Wurm artifact creature token with lifelink.", 6, 6));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That(wurm.Zone, Is.EqualTo(ZoneType.Graveyard));
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(tokens.Select(t => (t.Power, t.Effective.HasType("Artifact"))), Is.EqualTo(new[] { (3, true), (3, true) }));
            Assert.That(tokens.Count(t => t.HasKeyword("Deathtouch") && !t.HasKeyword("Lifelink")), Is.EqualTo(1));
            Assert.That(tokens.Count(t => t.HasKeyword("Lifelink") && !t.HasKeyword("Deathtouch")), Is.EqualTo(1));
        }

        [Test]
        public void TheAbilityOfATokenWorks()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Card("Malevolent Rumble", "{1}{G}", "Sorcery", "Create a 0/1 colorless Eldrazi Spawn creature token with \"Sacrifice this token: Add {C}.\""), "GG");
            var spawn = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.Submit(new TapForMana(0, spawn.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            Assert.That(game.Player(0).Battlefield, Has.No.Member(spawn));
        }

        [Test]
        public void TheSizeOfAConstructFollowsTheNumberOfArtifacts()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Simulacrum Synthesizer", "{2}{U}", "Artifact",
                "When this artifact enters, scry 2.\nWhenever another artifact you control with mana value 3 or greater enters, create a 0/0 colorless Construct artifact creature token with \"This token gets +1/+1 for each artifact you control.\""));
            game.Resolve(0, TestCards.MindStone, "CC");
            Assert.That(game.State.Stack, Is.Empty, "Mind Stone has mana value 2.");
            game.Resolve(0, Card("Big Rock", "{3}", "Artifact", ""), "CCC");
            game.ResolveStack();
            var construct = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(construct.Power, Is.EqualTo(4), "Synthesizer, Mind Stone, Big Rock and the token itself.");
        }

        [Test]
        public void TokensThatEnterAttackingDealDamageWithoutTriggeringAttacks()
        {
            var game = new TestGame(2).Main();
            var leader = game.Put(0, Card("Leonin Warleader", "{2}{W}{W}", "Creature — Cat Soldier",
                "Whenever this creature attacks, create two 1/1 white Cat creature tokens with lifelink that are tapped and attacking.", 4, 4));
            game.Attack((leader, GameTarget.Player(1)));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, "P1");
            Assert.That(game.State.Combat.Attackers, Has.Count.EqualTo(3));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 4 - 1 - 1));
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void TirelessProvisionerOffersBothTokens()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Tireless Provisioner", "{2}{G}", "Creature — Elf Scout",
                "Landfall — Whenever a land you control enters, create a Food token or a Treasure token.", 3, 2));
            game.Submit(new PlayLand(0, game.Player(0).Hand.First().InstanceId));
            game.PassAround();
            Assert.That(game.Options, Has.Count.EqualTo(2));
            game.Choose(1);
            Assert.That(Named(game, 0, "Treasure"), Has.Length.EqualTo(1));
            Assert.That(Named(game, 0, "Food"), Is.Empty);
        }

        // ---------------------------------------------------------------- Groups and sizes

        [Test]
        public void CraterhoofCountsWhenItsAbilityResolves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var hoof = game.Resolve(0, Card("Craterhoof Behemoth", "{5}{G}{G}{G}", "Creature — Beast",
                "Haste\nWhen this creature enters, creatures you control gain trample and get +X/+X until end of turn, where X is the number of creatures you control.", 5, 5), "GGGGGGGG");
            game.ResolveStack();
            Assert.That((bear.Power, hoof.Power), Is.EqualTo((4, 7)));
            Assert.That(bear.HasKeyword("Trample"), Is.True);
        }

        [Test]
        public void InspiringCallOnlyProtectsTheCreaturesItCounted()
        {
            var game = new TestGame().Main();
            var (plain, grown) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Resolve(0, TestCards.Instant("Put a +1/+1 counter on target creature."), "G", On(grown));
            var before = Hand(game, 0);
            game.Resolve(0, Card("Inspiring Call", "{2}{G}", "Instant",
                "Draw a card for each creature you control with a +1/+1 counter on it. Those creatures gain indestructible until end of turn."), "GGG");
            Assert.That(Hand(game, 0), Is.EqualTo(before + 1));
            Assert.That((plain.HasKeyword("Indestructible"), grown.HasKeyword("Indestructible")), Is.EqualTo((false, true)));
        }

        [Test]
        public void XTargetsAreAsManyAsWerePaidFor()
        {
            var game = new TestGame().Main();
            var stones = Enumerable.Range(0, 3).Select(_ => game.Put(1, TestCards.MindStone)).ToList();
            var card = game.Put(0, Card("Pest Infestation", "{X}{X}{G}", "Sorcery",
                "Destroy up to X target artifacts and/or enchantments. Create twice X 1/1 black and green Pest creature tokens with \"When this token dies, you gain 1 life.\""), ZoneType.Hand);
            game.GiveMana(0, "GGGGG");
            game.Submit(new CastSpell(0, card.InstanceId, targets: new[] { On(stones[0]), On(stones[2]) }, x: 2));
            game.PassAround();
            Assert.That(stones.Select(s => s.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard }));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(4));
        }

        [Test]
        public void XTargetsCannotBeFewerUnlessTheCardSaysUpTo()
        {
            var game = new TestGame().Main();
            var stone = game.Put(1, TestCards.MindStone);
            game.Put(1, TestCards.MindStone);
            var card = game.Put(0, TestCards.Sorcery("Destroy X target artifacts.", "{X}{G}"), ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.AssertRejected(new CastSpell(0, card.InstanceId, targets: new[] { On(stone) }, x: 2), "Choose");
        }

        // ---------------------------------------------------------------- Winning

        [TestCase(39, false)]
        [TestCase(40, true)]
        public void FelidarSovereignWinsWithEnoughLife(int life, bool wins)
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Felidar Sovereign", "{4}{W}{W}", "Creature — Cat Beast", "Vigilance\nLifelink\nAt the beginning of your upkeep, if you have 40 or more life, you win the game.", 4, 6));
            if (life == 39) game.Resolve(0, TestCards.Sorcery("You lose 1 life."), "G");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (!game.State.IsGameOver) game.ResolveStack();
            Assert.That(game.State.IsGameOver, Is.EqualTo(wins));
            if (wins) Assert.That(game.State.WinnerId, Is.Zero);
        }

        [Test]
        public void ThunderbreakRegentPunishesOnlyOpponents()
        {
            var game = new TestGame().Main();
            var regent = game.Put(0, Card("Thunderbreak Regent", "{2}{R}{R}", "Creature — Dragon",
                "Flying\nWhenever a Dragon you control becomes the target of a spell or ability an opponent controls, this creature deals 3 damage to that player.", 4, 4));
            game.Cast(0, TestCards.Instant("Untap target creature."), "G", On(regent));
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.Pass();
            game.Cast(1, TestCards.Instant("Untap target creature."), "G", On(regent));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 37)));
        }
    }
}

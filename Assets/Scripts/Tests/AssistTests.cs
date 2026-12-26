using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// "If the total cost to cast a spell with assist includes a generic mana component, before you activate mana abilities while casting it, you may choose another
    /// player. That player has a chance to activate mana abilities. ... Before you begin to pay the total cost of the spell, the player you chose may pay for any amount
    /// of the generic mana in the spell's total cost." (702.132a)
    /// </summary>
    public sealed class AssistTests
    {
        private TestGame _game;

        [SetUp]
        public void SetUp()
        {
            _game = new TestGame(3);
            _game.Main();
        }

        private static CardDefinition Real(string name) => RealCards.Real(name);

        private void PutLands(int player, string colors)
        {
            foreach (var color in colors) _game.Put(player, MockDecks.BasicLand(color)).IsTapped = false;
        }

        private CastSpell Ask(CardInstance card, params GameTarget[] targets) => new CastSpell(0, card.InstanceId, targets: targets) { TapsForMana = true, Assistants = new[] { 1, 2 } };
        private CardInstance InHand(string name) => _game.Put(0, Real(name), ZoneType.Hand);
        private int CountUntapped(int player) => _game.Player(player).Battlefield.Count(c => !c.IsTapped);
        private string Asked => _game.State.PendingChoice == null ? "nobody" : $"{_game.State.PendingChoice.Type} P{_game.State.PendingChoice.PlayerId}: {string.Join(", ", _game.Options)}";
        private static readonly GameTarget[] Both = { GameTarget.Player(0), GameTarget.Player(1) };

        [Test]
        public void AnotherPlayerPaysTheGenericMana()
        {
            PutLands(0, "U");
            PutLands(1, "GG");
            var huddle = InHand("Huddle Up");
            _game.AssertRejected(new CastSpell(0, huddle.InstanceId, targets: Both) { TapsForMana = true }, "costs 3 mana");

            _game.Submit(Ask(huddle, Both));
            Assert.That(Asked, Is.EqualTo("Assistant P0: P1 (up to {2}), Cancel"), "P2 has no mana, and P0 cannot do it alone.");
            Assert.That(_game.State.PendingChoice.Prompt, Does.Contain("You need at least {2}"));
            _game.Choose(ChoiceType.Assistant, "P1", 0);

            Assert.That(Asked, Is.EqualTo("Assistance P1: Pay {2}, Pay nothing"));
            Assert.That(_game.State.PendingChoice.Prompt, Does.Contain("P0 casts Huddle Up targeting P0 and P1"), "Targets are chosen before that.");
            Assert.That(_game.State.PendingChoice.Shown.Single().CardId, Is.EqualTo(huddle.InstanceId));
            _game.Choose(ChoiceType.Assistance, "Pay {2}", 1);

            Assert.That((huddle.Zone, CountUntapped(0), CountUntapped(1)), Is.EqualTo((ZoneType.Stack, 0, 0)));
            Assert.That(_game.Engine.Log.Last(l => l.Contains("casts")), Does.Contain("and P1 pays {2} of it"));
            var (mine, theirs) = (_game.Player(0).Hand.Count, _game.Player(1).Hand.Count);
            _game.ResolveStack();
            Assert.That((_game.Player(0).Hand.Count, _game.Player(1).Hand.Count), Is.EqualTo((mine + 1, theirs + 1)));
        }

        [Test]
        public void NothingHasHappenedWhenTheyDoNotHelp()
        {
            PutLands(0, "U");
            PutLands(1, "GG");
            var huddle = InHand("Huddle Up");
            _game.Submit(Ask(huddle, Both));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            _game.Choose(ChoiceType.Assistance, "Pay nothing", 1);
            Assert.That((huddle.Zone, CountUntapped(0), CountUntapped(1), Asked, _game.State.PriorityPlayerId), Is.EqualTo((ZoneType.Hand, 1, 2, "nobody", (int?)0)));
            Assert.That(_game.Engine.Log.Last(), Does.Contain("P1 does not help to pay for Huddle Up"));
        }

        [Test]
        public void WhoeverCanPayAloneMayAskOrNot([Values("Nobody", "P2")] string who)
        {
            PutLands(0, "UUU");
            PutLands(2, "BB");
            var huddle = InHand("Huddle Up");
            _game.Submit(Ask(huddle, Both));
            Assert.That(Asked, Is.EqualTo("Assistant P0: P2 (up to {2}), Nobody, Cancel"));
            _game.Choose(ChoiceType.Assistant, who, 0);
            if (who == "P2")
            {
                Assert.That(Asked, Is.EqualTo("Assistance P2: Pay {2}, Pay {1}, Pay nothing"), "Any amount of it");
                _game.Choose(ChoiceType.Assistance, "Pay {1}", 2);
            }
            Assert.That((huddle.Zone, CountUntapped(0), CountUntapped(2)), Is.EqualTo((ZoneType.Stack, who == "P2" ? 1 : 0, who == "P2" ? 1 : 2)));
        }

        [Test]
        public void WhoeverHopedForHelpMayStillTakeItBack([Values] bool pays)
        {
            PutLands(0, "UUU");
            PutLands(1, "B");
            var huddle = InHand("Huddle Up");
            _game.Submit(Ask(huddle, Both));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            _game.Choose(ChoiceType.Assistance, "Pay nothing", 1);
            Assert.That(Asked, Is.EqualTo("YesOrNo P0: Pay {2}{U}, Cancel"));
            _game.Choose(pays ? 0 : 1);
            Assert.That((huddle.Zone, CountUntapped(0)), Is.EqualTo((pays ? ZoneType.Stack : ZoneType.Hand, pays ? 0 : 3)));
        }

        [Test]
        public void NobodyIsAskedWhoIsNotNamedOrHasNoMana()
        {
            PutLands(0, "UUU");
            PutLands(1, "BB");
            _game.Submit(new CastSpell(0, InHand("Huddle Up").InstanceId, targets: Both) { TapsForMana = true });
            Assert.That((Asked, _game.State.Stack.Count), Is.EqualTo(("nobody", 1)), "Bots are not asked, so the app does not name them.");
            _game.ResolveStack();
            foreach (var land in _game.Player(1).Battlefield) land.IsTapped = true;
            foreach (var land in _game.Player(0).Battlefield) land.IsTapped = false;
            _game.State.Touch();
            _game.Submit(Ask(InHand("Huddle Up"), Both));
            Assert.That((Asked, _game.State.Stack.Count), Is.EqualTo(("nobody", 1)), "Nobody could help.");
        }

        /// <summary>
        /// "Only the generic mana portion of a spell's cost can be paid with assist. Any colored mana costs must be paid by the spell's controller, even if the assisting
        /// player paid mana of that color." (ruling)
        /// </summary>
        [Test]
        public void ColoredManaComesFromWhoCastsIt()
        {
            PutLands(0, "GG");
            PutLands(1, "UUU");
            _game.AssertRejected(Ask(InHand("Huddle Up"), Both), "");
            PutLands(0, "U");
            _game.Submit(Ask(InHand("Huddle Up"), Both));
            Assert.That(Asked, Is.EqualTo("Assistant P0: P1 (up to {2}), Nobody, Cancel"));
        }

        /// <summary>
        /// "If an effect allows a player to cast a spell spending mana "as though it were mana of any color" or "of any type," that player must still pay for the colored
        /// mana in that spell's total cost. That cost doesn't become generic." (ruling)
        /// </summary>
        [Test]
        public void ManaOfAnyColorDoesNotMakeTheCostGeneric()
        {
            _game.Put(0, Real("Chromatic Orrery")).IsTapped = true;
            PutLands(1, "UUUU");
            _game.AssertRejected(Ask(InHand("Huddle Up"), Both), "");
            PutLands(0, "G");
            _game.Submit(Ask(InHand("Huddle Up"), Both));
            Assert.That(Asked, Is.EqualTo("Assistant P0: P1 (up to {2}), Cancel"));
        }

        /// <summary>
        /// "Assist allows another player to pay for any amount of generic mana. If an effect changes the cost of the spell, the amount that player may pay will be more or
        /// less than the amount in the spell's reminder text." (ruling)
        /// </summary>
        [TestCase("Sphere of Resistance", 3)]
        [TestCase("Sapphire Medallion", 1)]
        [TestCase("Trinisphere", 2)]
        public void TheAmountFollowsTheCost(string changesCost, int most)
        {
            _game.Put(0, Real(changesCost)).IsTapped = false;
            PutLands(0, "U");
            PutLands(1, "BBBBB");
            _game.Submit(Ask(InHand("Huddle Up"), Both));
            Assert.That(Asked, Is.EqualTo($"Assistant P0: P1 (up to {{{most}}}), Cancel"));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            Assert.That(Asked, Is.EqualTo($"Assistance P1: Pay {{{most}}}, Pay nothing"));
            _game.Choose(ChoiceType.Assistance, "Pay {", 1);
            Assert.That((_game.State.Stack.Count, CountUntapped(1)), Is.EqualTo((1, 5 - most)));
        }

        /// <summary>"Another player can pay up to {X} of this spell's cost. You choose the value of X." (reminder text)</summary>
        [Test]
        public void HelpAllowsAHigherX()
        {
            PutLands(0, "BB");
            PutLands(1, "GGG");
            var gangUp = InHand("Gang Up");
            var big = _game.Put(1, MockDecks.Creature("Big Beast", "{4}", "Beast", 4, 4));
            _game.AssertRejected(new CastSpell(0, gangUp.InstanceId, targets: new[] { TestGame.On(big) }, x: 4) { TapsForMana = true }, "");
            _game.Submit(new CastSpell(0, gangUp.InstanceId) { TapsForMana = true, Assistants = new[] { 1, 2 } });
            Assert.That(string.Join(", ", _game.Options), Is.EqualTo("X = 4 (with help), Cancel"), "There is nothing smaller to destroy, and nobody could pay for more.");
            _game.Say("X = 4");
            if (_game.State.PendingChoice.Type == ChoiceType.Target) _game.Say("Big Beast");
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            Assert.That(Asked, Is.EqualTo("Assistance P1: Pay {3}, Pay nothing"));
            _game.Choose(ChoiceType.Assistance, "Pay {3}", 1);
            _game.ResolveStack();
            Assert.That((big.Zone, CountUntapped(0), CountUntapped(1)), Is.EqualTo((ZoneType.Graveyard, 0, 0)));
        }

        [Test]
        public void EveryPossibleXIsOfferedWithAWordAboutTheHelp()
        {
            PutLands(0, "GG");
            PutLands(1, "BB");
            _game.Submit(new CastSpell(0, InHand("The Crowd Goes Wild").InstanceId) { TapsForMana = true, Assistants = new[] { 1 } });
            Assert.That(string.Join(", ", _game.Options), Is.EqualTo("X = 0, X = 1, X = 2 (with help), X = 3 (with help), Cancel"));
        }

        /// <summary>The mana of a helper is spent to cast the spell like any other.</summary>
        [Test]
        public void TheirManaIsSpentOnTheSpell()
        {
            PutLands(0, "UU");
            PutLands(1, "RG");
            var item = Help("Huddle Up", "Pay {2}", Both);
            Assert.That(string.Concat(item.ManaSpent.OrderBy(m => m)), Is.EqualTo("URG"));
            Assert.That(item.AssistantId, Is.EqualTo((int?)1));
        }

        /// <summary>Casts something of player 0 with as much help from player 1.</summary>
        private StackItem Help(string name, string pays, params GameTarget[] targets)
        {
            _game.Submit(Ask(InHand(name), targets));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            _game.Choose(ChoiceType.Assistance, pays, 1);
            return _game.State.Stack.Last(i => i.Kind == StackItemKind.Spell);
        }

        /// <summary>"Spend this mana only to cast a creature spell of the chosen type, and that spell can't be countered." It is spent to cast that spell, whoever casts it.</summary>
        [Test]
        public void WhatTheirManaDoesHappensToTheSpell()
        {
            PutLands(0, "W");
            PutLands(1, "GGG");
            var cavern = _game.Put(1, Real("Cavern of Souls"));
            (cavern.IsTapped, cavern.ChosenType) = (false, "Griffin");
            _game.State.Touch();
            Assert.That(Help("Skystreamer", "Pay {4}").CannotBeCountered, Is.True);
        }

        /// <summary>"When that mana is spent to cast a creature spell that shares a creature type with your commander, scry 1." The ability is the helper's, and so is the scry.</summary>
        [Test]
        public void TheirPathOfAncestryIsForThem()
        {
            PutLands(0, "W");
            PutLands(1, "GGG");
            _game.Put(1, MockDecks.Card("Lord of Griffins", "{2}{W}", "Legendary Creature — Griffin", "", 2, 2), ZoneType.Command, isCommander: true);
            _game.Player(1).CommanderColorIdentity = new[] { "W" };
            _game.Put(1, Real("Path of Ancestry")).IsTapped = false;
            _game.State.Touch();
            Help("Skystreamer", "Pay {4}");
            Assert.That((_game.State.Stack.Count, _game.State.Stack.Last().ControllerId, _game.State.Stack.Last().Name), Is.EqualTo((2, 1, "Path of Ancestry")));
            _game.PassAround();
            Assert.That(_game.State.PendingChoice.PlayerId, Is.EqualTo(1));
        }

        /// <summary>
        /// "The first spell you cast during each of your turns has assist. When you cast that spell, if another player spent mana to cast it, you and that player each draw
        /// a card."
        /// </summary>
        [Test]
        public void YumeLetsOthersHelpWithTheFirstSpell()
        {
            _game.Put(0, Real("Yume, Chronicler of Valor"));
            PutLands(0, "GGG");
            PutLands(1, "BBB");
            var hands = (_game.Player(0).Hand.Count, _game.Player(1).Hand.Count, _game.Player(2).Hand.Count);
            _game.Submit(Ask(_game.Put(0, TestGame.Bear, ZoneType.Hand)));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            _game.Choose(ChoiceType.Assistance, "Pay {1}", 1);
            Assert.That(_game.State.Stack.Count, Is.EqualTo(2));
            _game.ResolveStack();
            Assert.That((_game.Player(0).Hand.Count, _game.Player(1).Hand.Count, _game.Player(2).Hand.Count), Is.EqualTo((hands.Item1 + 1, hands.Item2 + 1, hands.Item3)));

            _game.Submit(Ask(_game.Put(0, TestGame.Bear, ZoneType.Hand)));
            Assert.That((Asked, _game.State.Stack.Count), Is.EqualTo(("nobody", 1)), "The second one does not have assist.");
        }

        [Test]
        public void YumeGivesNothingToWhoeverPaysAlone()
        {
            _game.Put(0, Real("Yume, Chronicler of Valor"));
            PutLands(0, "GG");
            PutLands(1, "BBB");
            _game.Submit(Ask(_game.Put(0, TestGame.Bear, ZoneType.Hand)));
            _game.Choose(ChoiceType.Assistant, "Nobody", 0);
            Assert.That(_game.State.Stack.Count, Is.EqualTo(1));
        }

        /// <summary>The first spell of other turns does not have it.</summary>
        [Test]
        public void YumeHelpsOnlyInYourOwnTurn()
        {
            _game.Put(0, Real("Yume, Chronicler of Valor"));
            PutLands(0, "R");
            PutLands(1, "BBB");
            _game.AdvanceTo(TurnStep.Upkeep, 1);
            _game.Pass();
            _game.Pass();
            Assert.That(_game.State.PriorityPlayerId, Is.EqualTo(0));
            _game.AssertRejected(Ask(_game.Put(0, MockDecks.Card("Test Trick", "{1}{R}", "Instant", "Draw a card."), ZoneType.Hand)), "costs 2 mana");
        }

        /// <summary>Commander tax is generic mana, too.</summary>
        [Test]
        public void SomebodyElseCanPayTheCommanderTax()
        {
            _game.Put(0, Real("Yume, Chronicler of Valor"));
            var commander = _game.Put(0, MockDecks.Card("Test Commander", "{G}", "Legendary Creature — Bear", "", 2, 2), ZoneType.Command, isCommander: true);
            _game.Player(0).AddCommanderTax(commander.InstanceId, 4);
            PutLands(0, "G");
            PutLands(1, "BBBB");
            _game.Submit(Ask(commander));
            _game.Choose(ChoiceType.Assistant, "P1 (up to {4})", 0);
            _game.Choose(ChoiceType.Assistance, "Pay {4}", 1);
            Assert.That((commander.Zone, CountUntapped(1)), Is.EqualTo((ZoneType.Stack, 0)));
        }

        /// <summary>Who helps can also use what the game never does by itself, such as an altar. (605.3a)</summary>
        [Test]
        public void TheHelperCanSacrificeSomethingForIt()
        {
            PutLands(0, "U");
            _game.Put(1, Real("Ashnod's Altar"));
            _game.Put(1, TestGame.Bear);
            var huddle = InHand("Huddle Up");
            _game.Submit(Ask(huddle, Both));
            _game.Choose(ChoiceType.Assistant, "P1 (up to {2})", 0);
            _game.Choose(ChoiceType.Assistance, "Pay {2}", 1);
            Assert.That((_game.State.PendingChoice.Type, _game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Payment, 1)));
            _game.Say("Ashnod's Altar");
            _game.Say("Pay {2}");
            Assert.That((huddle.Zone, _game.Named(1, "Bear").Count, _game.Player(1).ManaPool.Total), Is.EqualTo((ZoneType.Stack, 0, 0)));
        }

        /// <summary>What somebody has in their hand is not told to the others.</summary>
        [Test]
        public void ASpiritGuideInAHandStaysSecret()
        {
            PutLands(0, "UU");
            PutLands(1, "B");
            _game.Put(1, Real("Simian Spirit Guide"), ZoneType.Hand);
            _game.Submit(Ask(InHand("Huddle Up"), Both));
            Assert.That(Asked, Is.EqualTo("Assistant P0: P1 (up to {1}), Cancel"));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            Assert.That(Asked, Is.EqualTo("Assistance P1: Pay {2}, Pay {1}, Pay nothing"), "But the player themselves knows it.");
        }

        /// <summary>Convoke is a way to pay (702.51a), and that comes after the help.</summary>
        [Test]
        public void WhatHelpsBesidesComesAfterwards()
        {
            _game.Put(0, Real("Yume, Chronicler of Valor"));
            var spell = _game.Put(0, MockDecks.Card("Test Convoker", "{4}{G}", "Creature — Test", "Convoke", 3, 3), ZoneType.Hand);
            PutLands(0, "G");
            PutLands(1, "BB");
            _game.Put(0, TestGame.Bear);
            _game.State.Touch();
            _game.Submit(Ask(spell));
            Assert.That(Asked, Is.EqualTo("Assistant P0: P1 (up to {2}), Cancel"));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            _game.Choose(ChoiceType.Assistance, "Pay {2}", 1);
            _game.Choose(ChoiceType.Card, "Tap Bear", 0);
            _game.Choose(ChoiceType.Card, "Tap Yume", 0);
            _game.Notice();
            Assert.That((spell.Zone, CountUntapped(0), CountUntapped(1)), Is.EqualTo((ZoneType.Stack, 0, 0)));
        }

        [Test]
        public void WhoeverHasLeftDoesNotHelp()
        {
            PutLands(0, "U");
            PutLands(1, "GG");
            PutLands(2, "GG");
            var huddle = InHand("Huddle Up");
            _game.Submit(Ask(huddle, GameTarget.Player(0), GameTarget.Player(2)));
            _game.Choose(ChoiceType.Assistant, "P1", 0);
            _game.Submit(new Concede(1));
            Assert.That((huddle.Zone, Asked, CountUntapped(0)), Is.EqualTo((ZoneType.Hand, "nobody", 1)));
            _game.Submit(Ask(huddle, GameTarget.Player(0), GameTarget.Player(2)));
            Assert.That(Asked, Is.EqualTo("Assistant P0: P2 (up to {2}), Cancel"));
        }

        [Test]
        public void PlaysThatNeedHelpAreFound()
        {
            PutLands(0, "U");
            PutLands(1, "GG");
            var huddle = InHand("Huddle Up");
            InHand("Game Plan");
            Assert.That(LegalActionGenerator.GetPlays(_game.State, 0).OfType<CastSpell>().Any(p => p.CardId == huddle.InstanceId), Is.False);
            Assert.That(LegalActionGenerator.GetPlaysWithHelp(_game.State, 0, new[] { 1, 2 }).Single().CardId, Is.EqualTo(huddle.InstanceId), "Nobody has five mana for Game Plan.");
            Assert.That(LegalActionGenerator.GetPlaysWithHelp(_game.State, 0, new[] { 2 }), Is.Empty);
        }

        /// <summary>"Creatures your team controls": without teams that is only you.</summary>
        [Test]
        public void LightsmithHelpsOnlyYourOwnCreatures()
        {
            var (mine, theirs) = (_game.Put(0, TestGame.Bear), _game.Put(1, TestGame.Bear));
            _game.Resolve(0, Real("Dwarven Lightsmith"), "WWWWWW");
            _game.ResolveStack();
            Assert.That((mine.Power, theirs.Power), Is.EqualTo((3, 2)));
        }

        [Test]
        public void EverybodyPaysForFanFavorite()
        {
            var fan = _game.Put(0, Real("Fan Favorite"));
            PutLands(1, "GG");
            _game.Pass();
            _game.Submit(new ActivateAbility(1, fan.InstanceId, 0) { TapsForMana = true });
            _game.ResolveStack();
            Assert.That((fan.Power, fan.ControllerId, CountUntapped(1)), Is.EqualTo((3, 0, 0)));
        }
    }
}

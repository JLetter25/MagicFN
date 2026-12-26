using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// "You may ... If you do, ...": nobody can choose what is impossible (608.2d), such as exiling a card that has left the graveyard. So
    /// nobody is asked about it, and what depends on it does not happen (118.12).
    /// </summary>
    public sealed class ImpossibleChoiceTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Instant(string name, string text) => MockDecks.Card(name, "{W}", "Instant", text);
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Purge => Instant("Purge", "Exile target card from a graveyard.");
        private static CardDefinition Banish => Instant("Banish", "Exile target permanent.");
        private static CardDefinition Doom => Instant("Doom", "Destroy target permanent.");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget On(CardInstance card) => TestGame.On(card);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static TestGame Start()
        {
            var game = new TestGame(4).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static void Add(TestGame game, CardInstance card, string counter, int count) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, counter, count);

        /// <summary>
        /// Lets everything resolve. Each question gets the first option with one of these texts, or else its last one. Returns the kinds of
        /// questions, because the ones that are not asked are what counts here.
        /// </summary>
        private static List<ChoiceType> Answer(TestGame game, params string[] texts)
        {
            var asked = new List<ChoiceType>();
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null)
                {
                    game.Pass();
                    continue;
                }
                asked.Add(game.State.PendingChoice.Type);
                game.Choose(texts.Select(t => game.Options.FindIndex(o => o.Contains(t))).Where(n => n >= 0).DefaultIfEmpty(game.Options.Count - 1).First());
            }
            return asked;
        }

        /// <summary>Goes on until something waits to resolve, or somebody is asked something.</summary>
        private static void WaitForStack(TestGame game)
        {
            for (var i = 0; i < 60 && game.State.Stack.Count == 0 && game.State.PendingChoice == null; i++)
            {
                if (game.State.Decision == DecisionType.DeclareAttackers) game.Submit(new DeclareAttackers(game.State.DecisionPlayerId));
                else game.Pass();
            }
        }

        // ---------------------------------------------------------------- What is no longer there

        [Test]
        public void CardsThatHaveLeftTheGraveyardCannotBeExiledFromIt()
        {
            foreach (var name in new[] { "Kozilek's Return", "Ugin's Binding" })
            {
                foreach (var isGone in new[] { true, false })
                {
                    var game = Start();
                    var spell = game.Put(0, Real(name), ZoneType.Graveyard);
                    var giant = game.Put(1, Creature("Giant", "{G}", 5, 5));
                    game.Cast(0, Creature("Titan", "{7}", 7, 7, "Eldrazi"), "CCCCCCC");
                    if (isGone) game.Resolve(0, Purge, "W", On(spell));
                    Answer(game, "Exile", "Yes");
                    Assert.That((spell.Zone, giant.Zone == ZoneType.Battlefield), Is.EqualTo((ZoneType.Exile, isGone)), name);
                }
            }
        }

        [Test]
        public void ACreatureThatDiedAndIsGoneCannotBeExiled()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = Start();
                var rector = game.Put(0, RealCards.Card("Academy Rector", "{3}{W}", "Creature — Human Cleric",
                    "When this creature dies, you may exile it. If you do, search your library for an enchantment card, put that card onto the battlefield, then shuffle.", "1", "2"));
                var glow = game.PutOnTop(0, MockDecks.Card("Glow", "{W}", "Enchantment", ""));
                game.Resolve(0, Doom, "W", On(rector));
                if (isGone) game.Resolve(0, Purge, "W", On(rector));
                var asked = Answer(game, "Yes", "Glow");
                Assert.That((rector.Zone, glow.Zone), Is.EqualTo((ZoneType.Exile, isGone ? ZoneType.Library : ZoneType.Battlefield)));
                Assert.That(asked.Count == 0, Is.EqualTo(isGone));
            }
        }

        [Test]
        public void UndeadButlerNeedsItselfInTheGraveyard()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = Start();
                var butler = game.Put(0, RealCards.Card("Undead Butler", "{1}{B}", "Creature — Zombie",
                    "When this creature enters, mill three cards.\nWhen this creature dies, you may exile it. When you do, return target creature card from your graveyard to your hand.", "1", "2"));
                Answer(game);
                var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
                game.Resolve(0, Doom, "W", On(butler));
                if (isGone) game.Resolve(0, Purge, "W", On(butler));
                Answer(game, "Yes", "Bear");
                Assert.That((butler.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, isGone ? ZoneType.Graveyard : ZoneType.Hand)));
            }
        }

        [Test]
        public void WhatHasLeftTheBattlefieldCannotBeSacrificed()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = Start();
                var sanctum = game.Put(0, RealCards.Card("Sanctum of Ugin", "", "Land",
                    "{T}: Add {C}.\nWhenever you cast a colorless spell with mana value 7 or greater, you may sacrifice this land. If you do, search your library for a colorless creature card, reveal it, put it into your hand, then shuffle."));
                var golem = game.PutOnTop(0, Creature("Golem", "{3}", 3, 3, "Golem"));
                game.Cast(0, Creature("Titan", "{7}", 7, 7, "Eldrazi"), "CCCCCCC");
                if (isGone) game.Resolve(0, Doom, "W", On(sanctum));
                Answer(game, "Sacrifice", "Golem");
                Assert.That((sanctum.Zone, golem.Zone), Is.EqualTo((ZoneType.Graveyard, isGone ? ZoneType.Library : ZoneType.Hand)));
            }
        }

        [Test]
        public void ANewObjectIsNotTheOneThatHadToBeSacrificed()
        {
            var game = Start();
            var overlook = game.Put(0, Real("Riveteers Overlook"), ZoneType.Hand);
            var swamp = game.PutOnTop(0, MockDecks.Card("Swamp", "", "Basic Land — Swamp", ""));
            game.Submit(new PlayLand(0, overlook.InstanceId));
            game.Resolve(0, Instant("Blink", "Exile target permanent you control, then return that card to the battlefield under its owner's control."), "W", On(overlook));
            // The land that came back triggers again, and only that one can be sacrificed and finds a land.
            Answer(game, "Swamp");
            Assert.That((overlook.Zone, swamp.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 41)));
        }

        [Test]
        public void SarulfThatIsGoneExilesNothing()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = Start();
                var sarulf = game.Put(0, Real("Sarulf, Realm Eater"));
                Add(game, sarulf, CounterType.PlusOnePlusOne, 2);
                var token = game.Put(1, MockDecks.Card("Free", "{0}", "Artifact", ""));
                var rock = game.Put(1, Rock);
                game.AdvanceTo(TurnStep.EndStep, 3);
                WaitForStack(game);
                if (isGone) game.Resolve(game.State.PriorityPlayerId.Value, Banish, "W", On(sarulf));
                Answer(game, "Yes");
                var left = isGone ? ZoneType.Battlefield : ZoneType.Exile;
                Assert.That((token.Zone, rock.Zone), Is.EqualTo((left, left)));
            }
        }

        [Test]
        public void ContainmentConstructNeedsTheCardInTheGraveyard()
        {
            foreach (var isGone in new[] { true, false })
            {
                var game = Start();
                game.Put(0, RealCards.Card("Containment Construct", "{2}", "Artifact Creature — Construct",
                    "Whenever you discard a card, you may exile that card from your graveyard. If you do, you may play that card this turn.", "2", "1"));
                var spell = game.Put(0, Instant("Prayer", "You gain 2 life."), ZoneType.Hand);
                game.Resolve(0, Instant("Loss", "Target player discards a card."), "W", At(0));
                if (game.State.PendingChoice != null) game.Say("Prayer");
                Assert.That((spell.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
                if (isGone) game.Resolve(0, Purge, "W", On(spell));
                Answer(game, "Yes");
                game.GiveMana(0, "W");
                Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
                Assert.That(ActionRules.GetError(game.State, new CastSpell(0, spell.InstanceId)) == null, Is.EqualTo(!isGone));
            }
        }

        [Test]
        public void NeeraNeedsTheSpellOnTheStack()
        {
            foreach (var isCountered in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Neera, Wild Mage"));
                var prayer = game.PutOnTop(0, Instant("Prayer", "You gain 2 life."));
                var spell = game.Cast(0, Instant("Hope", "You gain 5 life."), "W");
                if (isCountered)
                {
                    game.Cast(0, Instant("Denial", "Counter target spell."), "W", On(spell));
                    while (spell.Zone == ZoneType.Stack && game.State.PendingChoice == null) game.Pass();
                }
                Answer(game, "Yes", "Cast");
                Assert.That((spell.Zone, prayer.Zone, game.Player(0).Life), Is.EqualTo(isCountered ? (ZoneType.Graveyard, ZoneType.Library, 40) : (ZoneType.Library, ZoneType.Graveyard, 42)));
            }
        }

        [Test]
        public void WhatComesAfterDoesNotHappenWithoutAYes()
        {
            // "Return the exiled card" and "It gains haste" are sentences of their own, and there is no such card then.
            var game = Start();
            var thief = game.Put(0, RealCards.Card("Identity Thief", "{2}{U}{U}", "Creature — Shapeshifter", "Whenever this creature attacks, you may exile another target nontoken creature. " +
                "If you do, this creature becomes a copy of that creature until end of turn. Return the exiled card to the battlefield under its owner's control at the beginning of the next end step.", "0", "3"));
            var giant = game.Put(1, Creature("Giant", "{G}", 5, 5));
            game.Attack((thief, At(1)));
            Answer(game, "Giant", "No");
            Assert.That((giant.Zone, thief.Name), Is.EqualTo((ZoneType.Battlefield, "Identity Thief")));
            Add(game, giant, CounterType.PlusOnePlusOne, 1);
            game.AdvanceTo(TurnStep.EndStep);
            Answer(game);
            Assert.That((giant.Zone, Counters(giant)), Is.EqualTo((ZoneType.Battlefield, 1)), "it was never exiled");
        }

        // ---------------------------------------------------------------- Not enough of something

        [Test]
        public void AkiriNeedsAnEquipmentAndTapsTheCreature()
        {
            var game = Start();
            var akiri = game.Put(0, Real("Akiri, Fearless Voyager"));
            var bear = game.Put(0, TestGame.Bear);
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equip {1}"));
            game.GiveMana(0, "WWG");
            game.Use(0, akiri, "unattach");
            Assert.That(Answer(game, "Yes"), Is.Empty, "nothing is attached yet");
            Assert.That((akiri.IsTapped, bear.IsTapped), Is.EqualTo((false, false)));
            game.Use(0, sword, "Equip", On(bear));
            Answer(game);
            game.GiveMana(0, "W");
            game.Use(0, akiri, "unattach");
            Answer(game, "Yes", "Sword");
            Assert.That((sword.AttachedToId == null, sword.IsTapped, bear.IsTapped), Is.EqualTo((true, false, true)));
            Assert.That((bear.HasKeyword(Keyword.Indestructible), akiri.IsTapped), Is.EqualTo((true, false)));
        }

        [Test]
        public void MaskedVandalNeedsACreatureCardInTheGraveyard()
        {
            foreach (var hasCard in new[] { false, true })
            {
                var game = Start();
                var rock = game.Put(1, Rock);
                game.Put(0, hasCard ? TestGame.Bear : Rock, ZoneType.Graveyard);
                game.Cast(0, RealCards.Card("Masked Vandal", "{1}{G}", "Creature — Shapeshifter",
                    "Changeling\nWhen this creature enters, you may exile a creature card from your graveyard. If you do, exile target artifact or enchantment an opponent controls.", "1", "3"), "GG");
                Answer(game, "Rock", "Yes", "Bear");
                Assert.That((rock.Zone, game.Player(0).Graveyard.Count), Is.EqualTo(hasCard ? (ZoneType.Exile, 0) : (ZoneType.Battlefield, 1)));
            }
        }

        [Test]
        public void EmeritusOfIdeationNeedsEightCards()
        {
            foreach (var count in new[] { 7, 8 })
            {
                var game = Start();
                var emeritus = game.Put(0, RealTwoFacedCards.Real("Emeritus of Ideation"));
                for (var i = 0; i < count; i++) game.Put(0, Rock, ZoneType.Graveyard);
                // It was put there without entering, so it is not prepared yet.
                Assert.That(emeritus.IsPrepared, Is.False);
                game.Attack((emeritus, At(1)));
                Answer(game, "Yes", "Rock");
                Assert.That((game.Player(0).Graveyard.Count, emeritus.IsPrepared), Is.EqualTo(count == 8 ? (0, true) : (7, false)));
            }
        }

        [Test]
        public void ThousandMoonsSmithyNeedsFiveUntappedPermanents()
        {
            foreach (var count in new[] { 3, 4 })
            {
                var game = Start();
                var smithy = game.Put(0, RealTwoFacedCards.Real("Thousand Moons Smithy"));
                Answer(game);
                var tokens = game.Player(0).Battlefield.Count(c => c.IsToken);
                var rocks = Enumerable.Range(0, count - tokens).Select(_ => game.Put(0, Rock)).ToList();
                game.AdvanceTo(TurnStep.EndStep, 3);
                WaitForStack(game);
                Answer(game, "Yes", "Rock", "Gnome", "Smithy");
                Assert.That((smithy.CurrentFaceIndex, rocks.All(r => r.IsTapped)), Is.EqualTo(count == 4 ? (1, true) : (0, false)));
            }
        }

        [Test]
        public void MercurialSpelldancerNeedsBothCounters()
        {
            foreach (var count in new[] { 1, 2 })
            {
                var game = Start();
                var dancer = game.Put(0, Real("Mercurial Spelldancer"));
                Add(game, dancer, "oil", count);
                game.Attack((dancer, At(1)));
                game.AdvanceTo(TurnStep.CombatDamage);
                Answer(game, "Yes");
                game.AdvanceTo(TurnStep.PostcombatMain);
                var life = game.Player(0).Life;
                game.Cast(0, MockDecks.Card("Prayer", "{W}", "Sorcery", "You gain 2 life."), "W");
                Answer(game);
                Assert.That((dancer.GetCounters("oil"), game.Player(0).Life - life), Is.EqualTo(count == 2 ? (1, 4) : (2, 2)));
            }
        }

        [Test]
        public void ATappedDrillCannotBeTapped()
        {
            foreach (var isTapped in new[] { true, false })
            {
                var game = Start();
                var bear = game.Put(1, TestGame.Bear);
                if (isTapped) game.Put(1, MockDecks.Card("Rust", "{2}", "Enchantment", "Artifacts enter tapped."));
                var drill = game.Resolve(0, RealCards.Card("The Fire Nation Drill", "{2}{B}{B}", "Legendary Artifact — Vehicle",
                    "Trample\nWhen The Fire Nation Drill enters, you may tap it. When you do, destroy target creature with power 4 or less.\nCrew 2", "6", "3"), "BBBB");
                Answer(game, "Yes", "Bear");
                Assert.That((drill.IsTapped, bear.Zone), Is.EqualTo((true, isTapped ? ZoneType.Battlefield : ZoneType.Graveyard)));
            }
        }

        [Test]
        public void AshcoatNeedsFourCardsToMill()
        {
            foreach (var count in new[] { 3, 4 })
            {
                var game = Start();
                game.Put(0, Real("Ashcoat of the Shadow Swarm"));
                var rat = game.Put(0, Creature("Rat", "{B}", 1, 1, "Rat"), ZoneType.Graveyard);
                foreach (var card in game.Player(0).Library.Skip(count).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
                game.AdvanceTo(TurnStep.EndStep, 0);
                Answer(game, "Yes", "Rat");
                Assert.That((rat.Zone, game.Player(0).Library.Count), Is.EqualTo(count == 4 ? (ZoneType.Hand, 0) : (ZoneType.Graveyard, 3)), "you cannot choose to mill more than there is (701.17b)");
            }
        }

        // ---------------------------------------------------------------- What a rule forbids

        [Test]
        public void WhoCanDrawOnlyOneCardCannotChooseToDrawTwo()
        {
            foreach (var (text, isAsked) in new[] { ("", true), ("Each player can't draw more than one card each turn.", false) })
            {
                var game = Start();
                var idol = game.Put(0, MockDecks.Card("Idol", "{1}", "Artifact", "{0}: You may draw two cards. If you do, discard a card."));
                game.Put(1, MockDecks.Card("Law", "{1}", "Enchantment", text));
                game.Put(0, Rock, ZoneType.Hand);
                game.AdvanceTo(TurnStep.EndStep, 1);
                while (game.State.PriorityPlayerId != 0) game.Pass();
                game.Use(0, idol, "draw two");
                Assert.That(Answer(game, "Yes").Contains(ChoiceType.YesOrNo), Is.EqualTo(isAsked), "121.2b");
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo(isAsked ? (2, 1) : (1, 0)));
            }
        }

        [Test]
        public void AnEmptyLibraryDoesNotMakeDrawingImpossible()
        {
            var game = Start();
            var idol = game.Put(0, MockDecks.Card("Idol", "{1}", "Artifact", "{0}: You may draw a card. If you do, discard a card."));
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Use(0, idol, "draw");
            Answer(game, "Yes");
            Assert.That(game.Player(0).HasLost, Is.True, "608.2d names this exception");
        }

        [Test]
        public void SkyfisherSpiderStaysWhereNobodyGainsLife()
        {
            foreach (var isForbidden in new[] { true, false })
            {
                var game = Start();
                var spider = game.Put(0, Real("Skyfisher Spider"));
                if (isForbidden) game.Put(1, MockDecks.Card("Torment", "{2}", "Enchantment", "Players can't gain life."));
                game.Resolve(0, Doom, "W", On(spider));
                Answer(game, "Yes");
                Assert.That((spider.Zone, game.Player(0).Life), Is.EqualTo(isForbidden ? (ZoneType.Graveyard, 40) : (ZoneType.Exile, 41)));
            }
        }

        // ---------------------------------------------------------------- Choosing between things

        [Test]
        public void FabricateMakesServosWhenTheCreatureIsGone()
        {
            var game = Start();
            var apprentice = game.Resolve(0, Real("Marionette Apprentice"), "BB");
            game.Resolve(0, Doom, "W", On(apprentice));
            Assert.That(Answer(game).Contains(ChoiceType.Mode), Is.False);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name == "Servo"), Is.EqualTo(1));
        }

        [Test]
        public void OnlyWhatIsUntappedCanBeTapped()
        {
            foreach (var isTapped in new[] { true, false })
            {
                var game = Start();
                var bear = game.Put(1, TestGame.Bear);
                bear.IsTapped = isTapped;
                game.Resolve(0, Instant("Twitch", "Tap or untap target creature."), "W", On(bear));
                Answer(game);
                Assert.That(bear.IsTapped, Is.EqualTo(!isTapped), "701.26a");
            }
        }

        [Test]
        public void AVillainousChoiceCanBeSomethingImpossible()
        {
            var game = Start();
            game.Put(0, Real("Davros, Dalek Creator"));
            game.Resolve(0, Instant("Pain", "Target player loses 3 life."), "W", At(1));
            Assert.That(game.Player(1).Hand, Is.Empty);
            game.AdvanceTo(TurnStep.EndStep, 0);
            var hand = game.Player(0).Hand.Count;
            Answer(game, "discard", "Discard");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand), "701.55b");
        }

        [Test]
        public void OnlyPlayersWhoCanDoItAreAsked()
        {
            var game = Start();
            var bears = new[] { 0, 2 }.Select(p => game.Put(p, TestGame.Bear)).ToList();
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Cast(0, MockDecks.Card("Offer", "{W}", "Sorcery", "Each player may sacrifice a creature. Each player who does draws a card."), "W");
            var asked = Answer(game, "Yes");
            Assert.That(asked.Count(t => t == ChoiceType.YesOrNo), Is.EqualTo(2));
            Assert.That(game.State.Players.Select((p, i) => p.Hand.Count - hands[i]), Is.EqualTo(new[] { 1, 0, 1, 0 }));
            Assert.That(bears.All(b => b.Zone == ZoneType.Graveyard), Is.True);
        }

        [Test]
        public void AnEmptyHandCanBeExiled()
        {
            var game = Start();
            game.Put(0, Real("Herigast, Erupting Nullkite"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCCCC");
            game.Submit(new CastSpell(0, game.Player(0).Hand.Single().InstanceId));
            Answer(game, "Yes");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3), "all of no cards");
        }

        // ---------------------------------------------------------------- Drawing cards

        // 121.2b: "If an effect offers the player a choice to draw multiple cards, the affected player can't choose to do so."
        [Test]
        public void TwoMoreCardsAreNotOfferedToWhoeverCanDrawOne()
        {
            var game = Start();
            game.Put(0, Real("Spirit of the Labyrinth"));
            game.Put(0, Real("Sylvan Library"));
            game.AdvanceTo(TurnStep.Draw, 0);
            var hand = game.Player(0).Hand.Count;
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Assert.That(Answer(game, "Draw two cards"), Is.Empty);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        [Test]
        public void OfUpToTwoCardsOnlyOneCanBeDrawn()
        {
            var game = Start();
            game.Put(2, Real("Spirit of the Labyrinth"));
            game.Pass();
            var spell = game.Cast(1, Instant("Pain", "Target player loses 3 life."), "W", At(0));
            game.Cast(1, Real("Arcane Denial"), "UC", On(spell));
            Answer(game);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var hand = game.Player(1).Hand.Count;
            // Both abilities are of the same player: one card at most, and then one that is too many.
            var asked = Answer(game, "2", "1");
            Assert.That(asked.Count(t => t == ChoiceType.X), Is.LessThanOrEqualTo(1));
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void NobodyDiscardsAHandForCardsThatCannotBeDrawn()
        {
            var game = Start();
            game.Put(0, Real("Narset, Parter of Veils"));
            foreach (var player in new[] { 1, 2 }) game.Put(player, Rock, ZoneType.Hand);
            game.Cast(0, Real("Snort"), "RCCC");
            var asked = Answer(game, "Discard and draw");
            Assert.That(asked, Is.EqualTo(new[] { ChoiceType.YesOrNo }), "Only the player who can draw five cards.");
            Assert.That(game.State.Players.Select(p => (p.Hand.Count, p.Life)), Is.EqualTo(new[] { (5, 40), (1, 40), (1, 40), (0, 40) }));
        }

        // 121.3a: "The same principles apply if the player who's making the choice is not the player who would draw the card."
        [TestCase(true)]
        [TestCase(false)]
        public void NobodyCanChooseADrawForWhoeverCannotDraw(bool isLimited)
        {
            var game = Start();
            game.Put(0, Real("Palantír of Orthanc"));
            game.PutOnTop(0, Creature("Whale", "{6}{U}", 6, 6));
            game.PutOnTop(0, Creature("Trout", "{U}", 1, 1));
            if (isLimited) game.Put(0, Real("Spirit of the Labyrinth"));
            Assert.That(Draws.CountThisTurn(game.State, 0), Is.EqualTo(1), "the card of the draw step");
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep);
            var asked = Answer(game, "P1", "Keep", "Let them draw");
            Assert.That(asked.Count(t => t == ChoiceType.YesOrNo), Is.EqualTo(isLimited ? 2 : 3), "Two of them are for the scry.");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(isLimited ? 0 : 1));
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(isLimited ? 1 : 0));
        }

        [Test]
        public void OnlyThoseWhoCanDrawAreAskedByTheSecondDoctor()
        {
            var game = Start();
            game.Put(0, Real("The Second Doctor"));
            game.Put(0, Real("Spirit of the Labyrinth"));
            Assert.That(Draws.CountThisTurn(game.State, 0), Is.EqualTo(1), "the card of the draw step");
            game.AdvanceTo(TurnStep.EndStep);
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            Assert.That(Answer(game, "Draw").Count, Is.EqualTo(3));
            Assert.That(game.State.Players.Select((p, i) => p.Hand.Count - hands[i]), Is.EqualTo(new[] { 0, 1, 1, 1 }));
        }
    }
}

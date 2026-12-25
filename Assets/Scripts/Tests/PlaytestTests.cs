using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Kinds of sentences that did nothing when two people played, with the official text of cards that have them.</summary>
    public sealed class PlaytestTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Artifact(int manaValue) => MockDecks.Card("Relic", "{" + manaValue + "}", "Artifact", "");
        private static GameTarget At(int player) => GameTarget.Player(player);

        // ---------------------------------------------------------------- Permanents that are also creatures

        [Test]
        public void BelloMakesCreaturesDuringYourTurnOnly()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Bello, Bard of the Brambles"));
            var relic = game.Put(0, Artifact(4));
            var enchantment = game.Put(0, Real("Living Plane"));
            var small = game.Put(0, MockDecks.Card("Bauble", "{3}", "Artifact", ""));
            var equipment = game.Put(0, MockDecks.Card("Sword", "{5}", "Artifact — Equipment", "Equip {1}"));
            var aura = game.Put(0, MockDecks.Card("Veil", "{5}", "Enchantment — Aura", "Enchant creature"), ZoneType.Hand);
            var theirs = game.Put(1, Artifact(5));
            foreach (var card in new[] { relic, enchantment })
            {
                Assert.That((card.IsCreature, card.Power, card.Toughness), Is.EqualTo((true, 4, 4)), card.Name);
                Assert.That(card.Effective.HasType("Elemental") && card.HasKeyword(Keyword.Haste) && card.HasKeyword(Keyword.Indestructible), Is.True, card.Name);
            }
            Assert.That(relic.Effective.HasType("Artifact"), Is.True);
            Assert.That(new[] { small, equipment, aura, theirs }.Any(c => c.IsCreature), Is.False);
            game.Main(1);
            Assert.That(relic.IsCreature || enchantment.IsCreature, Is.False);
        }

        [Test]
        public void WhatBelloMakesCanAttackAtOnceAndDrawsACard()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Bello, Bard of the Brambles"));
            var relic = game.Put(0, Artifact(4));
            relic.SummoningSickness = true;
            var hand = game.Player(0).Hand.Count;
            game.Fight(relic, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void AnOlderMarchOfTheWorldOozeReachesWhatBelloMakes([Values(true, false)] bool marchIsFirst)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real(marchIsFirst ? "March of the World Ooze" : "Bello, Bard of the Brambles"));
            var relic = game.Put(0, Artifact(4));
            game.Put(0, Real(marchIsFirst ? "Bello, Bard of the Brambles" : "March of the World Ooze"));
            Assert.That((relic.IsCreature, relic.Effective.HasType("Ooze"), relic.Effective.HasType("Elemental")), Is.EqualTo((true, true, true)));
            // Both set the size, so the newer one counts.
            Assert.That(relic.Power, Is.EqualTo(marchIsFirst ? 4 : 6));
        }

        [Test]
        public void LandsCanBeCreaturesAndStayLands()
        {
            var game = new TestGame(2).Main();
            var swamp = game.Put(1, MockDecks.BasicLand('B'));
            var forest = game.Put(0, TestGame.Forest);
            game.Put(0, Real("Kormus Bell"));
            Assert.That((swamp.IsCreature, swamp.Power, swamp.Toughness, swamp.Effective.HasType("Land")), Is.EqualTo((true, 1, 1, true)));
            Assert.That(swamp.Effective.Colors, Is.EqualTo(new[] { ManaType.B }));
            Assert.That(forest.IsCreature, Is.False);
            game.Put(0, Real("Living Plane"));
            Assert.That((forest.IsCreature, forest.Power, forest.Effective.ManaOptions.Count), Is.EqualTo((true, 1, 1)));
        }

        [Test]
        public void TheSizeCanBeTheManaValue()
        {
            var game = new TestGame(2).Main();
            var opalescence = game.Put(0, Real("Opalescence"));
            var bell = game.Put(1, Real("Kormus Bell"));
            var plane = game.Put(1, Real("Living Plane"));
            Assert.That((plane.IsCreature, plane.Power, plane.Toughness, plane.Effective.HasType("Enchantment")), Is.EqualTo((true, 4, 4, true)));
            Assert.That(opalescence.IsCreature || bell.IsCreature, Is.False);
            game.Put(0, Real("March of the Machines"));
            Assert.That((bell.IsCreature, bell.Power, bell.Toughness), Is.EqualTo((true, 4, 4)));
        }

        [Test]
        public void StarfieldOfNyxNeedsFiveEnchantments()
        {
            var game = new TestGame(2).Main();
            var starfield = game.Put(0, Real("Starfield of Nyx"));
            var cards = Enumerable.Range(3, 3).Select(n => game.Put(0, MockDecks.Card("Omen " + n, "{" + n + "}", "Enchantment", ""))).ToList();
            Assert.That(cards.Any(c => c.IsCreature), Is.False);
            cards.Add(game.Put(0, MockDecks.Card("Omen 6", "{6}", "Enchantment", "")));
            Assert.That(cards.Select(c => (c.IsCreature, c.Power)), Is.EqualTo(new[] { (true, 3), (true, 4), (true, 5), (true, 6) }));
            Assert.That(starfield.IsCreature, Is.False);
        }

        [Test]
        public void AnAbilityCanTurnItsCardIntoACreatureForGood()
        {
            var game = new TestGame(2).Main();
            var stones = game.Put(0, Real("Stalking Stones"));
            game.GiveMana(0, "CCCCCC");
            game.Use(0, stones, "{6}");
            game.ResolveStack();
            game.Main(1);
            Assert.That((stones.IsCreature, stones.Power, stones.Effective.HasType("Artifact"), stones.Effective.HasType("Land")), Is.EqualTo((true, 3, true, true)));
        }

        [TestCase("Each other permanent you control is a creature in addition to its other types.")]
        [TestCase("Lands you control are 2/2 Elemental creatures.")]
        [TestCase("Each artifact you control is a 4/4 blurry creature in addition to its other types.")]
        public void WhatIsNotSaidIsNotGuessed(string text)
        {
            Assert.That(CardCharacteristics.Of(MockDecks.Card("Odd", "{1}", "Enchantment", text), 0).Behavior.UnimplementedLines, Is.Not.Empty);
        }

        // ---------------------------------------------------------------- When something happens

        [Test]
        public void ValgavothCountsTheFirstLossInTheTurnOfWhoLosesLife()
        {
            var game = new TestGame(3).Main();
            var valgavoth = game.Put(0, Real("Valgavoth, Harrower of Souls"));
            var bolt = MockDecks.Card("Shock All", "{R}", "Instant", "Each opponent loses 1 life.");
            void Shock()
            {
                game.Resolve(0, bolt, "R");
                game.ResolveStack();
            }
            Shock();
            Assert.That(valgavoth.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(0));
            for (var turn = 1; turn <= 2; turn++)
            {
                game.Main(turn);
                var hand = game.Player(0).Hand.Count;
                game.Pass();
                if (turn == 2) Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
                else Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
                if (turn == 1) game.Pass();
                Shock();
                Assert.That((valgavoth.GetCounters(CounterType.PlusOnePlusOne), game.Player(0).Hand.Count), Is.EqualTo((turn, hand + 1)), $"turn of {turn}");
            }
        }

        [Test]
        public void GainingLifeForTheFirstTimeCountsOncePerTurn()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Attended Healer"));
            var drink = MockDecks.Card("Drink", "{W}", "Sorcery", "You gain 2 life.");
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, drink, "W");
                game.ResolveStack();
                Assert.That(game.Named(0, "Cat").Count, Is.EqualTo(1));
            }
        }

        [Test]
        public void SpellsInTheTurnOfSomebodyElseAreNoticed()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("March of the World Ooze"));
            game.Put(1, Real("Scytheclaw Raptor"));
            var trick = MockDecks.Card("Trick", "{U}", "Instant", "You gain 1 life.");
            game.Resolve(0, trick, "U");
            game.ResolveStack();
            Assert.That((game.Named(1, "Elephant").Count, game.Player(0).Life), Is.EqualTo((0, 41)));
            game.Main(1);
            game.Pass();
            game.Cast(0, trick, "U");
            game.Say("March of the World Ooze");
            game.ResolveStack();
            Assert.That((game.Named(1, "Elephant").Count, game.Player(0).Life), Is.EqualTo((1, 38)));
            Assert.That(game.Named(1, "Elephant")[0].Power, Is.EqualTo(6));
        }

        // ---------------------------------------------------------------- Exhaust, and mana with a purpose

        [Test]
        public void ExhaustWorksOnceForEachObject()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Rangers' Refueler"));
            var expert = game.Put(0, Real("Afterburner Expert"));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "GGGGGGGGCCCC");
            game.Use(0, expert, "Exhaust");
            game.ResolveStack();
            Assert.That((expert.GetCounters(CounterType.PlusOnePlusOne), game.Player(0).Hand.Count), Is.EqualTo((2, hand + 1)));
            var action = new ActivateAbility(0, expert.InstanceId, 0);
            game.AssertRejected(action, "exhaust ability can only be used once");
            game.Main(1);
            game.Main();
            game.GiveMana(0, "GGGG");
            game.AssertRejected(action, "exhaust ability can only be used once");
            game.Engine.MoveCard(expert, ZoneType.Hand);
            game.Engine.MoveCard(expert, ZoneType.Battlefield);
            game.Submit(action);
        }

        [Test]
        public void AnExhaustAbilityBringsTheExpertBack()
        {
            var game = new TestGame(2).Main();
            var expert = game.Put(0, Real("Afterburner Expert"), ZoneType.Graveyard);
            var refueler = game.Put(0, Real("Rangers' Refueler"));
            game.GiveMana(0, "CCCC");
            game.Use(0, refueler, "Exhaust");
            game.Say("Afterburner Expert");
            game.ResolveStack();
            Assert.That(expert.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Main(1);
            Assert.That(refueler.IsCreature, Is.True, "It stays a creature.");
        }

        [Test]
        public void ManaForAbilitiesDoesNotPayForSpells()
        {
            var game = new TestGame(2).Main();
            var car = game.Resolve(0, Real("Boommobile"), "RRCC");
            game.ResolveStack("{R}");
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(4));
            var spell = game.Put(0, MockDecks.Card("Spark", "{R}", "Instant", "You gain 1 life."), ZoneType.Hand);
            Assert.That(game.Engine.SubmitAction(new CastSpell(0, spell.InstanceId)).IsAccepted, Is.False);
            game.Submit(new ActivateAbility(0, car.InstanceId, car.Effective.Activated.ToList().FindIndex(a => a.IsExhaust), new[] { At(1) }, x: 1));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, car.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((39, 1)));
        }

        [Test]
        public void MemorialVaultCountsTheSacrificedArtifact()
        {
            var game = new TestGame(2).Main();
            var vault = game.Put(0, Real("Memorial Vault"));
            game.Put(0, Artifact(3));
            for (var i = 0; i < 5; i++) game.PutOnTop(0, TestGame.Forest);
            game.Use(0, vault, "Exile the top X");
            if (game.State.PendingChoice != null) game.Say("Relic");
            game.ResolveStack();
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(4));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Count(p => game.Player(0).Exile.Any(c => c.InstanceId == p.CardId)), Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- What the table shows

        [Test]
        public void AGuestsButtonStillWorksAfterOtherNews()
        {
            var test = new TestGame(3).Main(1);
            var top = test.PutOnTop(1, TestGame.Bear);
            var land = test.Put(1, MockDecks.Card("Raucous Theater", "", "Land — Swamp Mountain", "This land enters tapped.\nWhen this land enters, surveil 1."), ZoneType.Hand);
            var games = TableGame.CreateShared(test.Engine, Enumerable.Range(0, 3).ToDictionary(i => i, _ => new TablePace()));
            var (sender, receiver) = (new TableSender(games[1], 1), new TableReceiver());
            var sent = new List<byte[]>();
            RemoteTable guest = null;
            void Pass(int frames)
            {
                for (var i = 0; i < frames; i++)
                {
                    foreach (var game in games.Values) game.Tick(0.1f);
                    if (!(sender.Write() is byte[] message)) continue;
                    var news = receiver.Read(new MessageReader(message));
                    if (guest == null) guest = new RemoteTable(news, sent.Add);
                    else guest.Receive(news);
                }
            }
            games[1].Submit(games[1].GetAllPlays().First(p => p.CardId == land.InstanceId));
            Pass(100);
            var button = guest.GetActions().Single(a => a.Text == "Put it into your graveyard");
            games[2].IsLost = true;
            Pass(1);
            Assert.That(guest.GetActions(), Has.None.EqualTo(button), "The host has sent something new.");
            guest.Submit(button);
            Assert.That(sent, Has.Count.EqualTo(1));

            // The same button means nothing once the question is over.
            games[1].Submit(games[1].GetActions().Single(a => a.Text == button.Text));
            Pass(20);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Graveyard));
            guest.Submit(button);
            Assert.That(sent, Has.Count.EqualTo(1));
            Assert.That(guest.TakeNotice(), Does.Contain("not possible any more"));
        }

        [TestCase("surveil 1", "Put it into your graveyard", ZoneType.Graveyard)]
        [TestCase("scry 1", "Leave it on top", ZoneType.Library)]
        public void AGuestSeesTheCardThatAQuestionIsAbout(string effect, string answer, ZoneType zone)
        {
            var test = new TestGame(2).Main(1);
            var top = test.PutOnTop(1, TestGame.Bear);
            var land = test.Put(1, MockDecks.Card("Raucous Theater", "", "Land — Swamp Mountain", $"This land enters tapped.\nWhen this land enters, {effect}."), ZoneType.Hand);
            var games = TableGame.CreateShared(test.Engine, new Dictionary<int, TablePace> { [0] = new TablePace(), [1] = new TablePace() });
            var (sender, receiver) = (new TableSender(games[1], 1), new TableReceiver());
            RemoteTable guest = null;
            void Pass(int frames)
            {
                for (var i = 0; i < frames; i++)
                {
                    foreach (var game in games.Values) game.Tick(0.1f);
                    var message = sender.Write();
                    if (message == null) continue;
                    var news = receiver.Read(new MessageReader(message));
                    if (guest == null) guest = new RemoteTable(news, _ => { });
                    else guest.Receive(news);
                }
            }
            games[1].Submit(games[1].GetAllPlays().First(p => p.CardId == land.InstanceId));
            Pass(100);
            foreach (var table in new Table[] { games[1], guest })
            {
                Assert.That(table.YourDecision, Is.EqualTo(DecisionType.Choice));
                Assert.That((table.GetTopOfStack().Name, table.GetTopOfStack().Zone), Is.EqualTo(("Bear", ZoneType.Library)));
                Assert.That(table.Prompt, Does.Contain(effect.Split(' ')[0]).And.Contain("Bear"));
            }
            Assert.That(games[0].GetTopOfStack()?.Name, Is.Not.EqualTo("Bear"), "Nobody else may see it.");
            Assert.That(games[0].Prompt, Does.Not.Contain("Bear"));
            games[1].Submit(games[1].GetActions().Single(a => a.Text == answer));
            Pass(20);
            Assert.That(top.Zone, Is.EqualTo(zone));
            Assert.That(guest.YourDecision, Is.Not.EqualTo(DecisionType.Choice));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Often played cards with a wording of their own: modes for different players, exchanged control and text boxes, copies of abilities,
    /// prevented and redirected damage, and what happens later. With the official text and rulings.
    /// </summary>
    public sealed class LastTextsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Relic => MockDecks.Card("Relic", "{2}", "Artifact", "");
        private static CardDefinition Shrine => MockDecks.Card("Shrine", "{1}{W}", "Enchantment", "");
        private static CardDefinition Murder => MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature.");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Plus(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static IGameEffects Do(TestGame game) => game.Engine;

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static IEnumerable<CastSpell> Casts(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Where(a => a.CardId == card.InstanceId);

        private static bool CanUse(TestGame game, int player, CardInstance card, string text)
        {
            var abilities = card.Effective.Activated.ToList();
            return LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId && abilities[a.AbilityIndex].Text.Contains(text));
        }

        private static CardInstance[] Fill(TestGame game, int player, int number, ZoneType zone = ZoneType.Hand) => Enumerable.Range(0, number).Select(_ => game.Put(player, Relic, zone)).ToArray();

        // ---------------------------------------------------------------- Modes for different players, and every mode once

        [Test]
        public void BalorHurtsDifferentPlayers()
        {
            var game = Start();
            var balor = game.Put(0, Real("Balor"));
            Fill(game, 1, 4);
            var relic = game.Put(2, Relic);
            game.Attack((balor, At(3)));
            game.Say("equal to the number of cards", "sacrifices a nontoken artifact", "No more", "P2");
            Assert.That(game.Options, Is.EqualTo(new[] { "P1", "P3" }));
            game.Say("P1");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 36, 40, 40 }));
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void VindictiveLichChoosesOneModePerPlayer()
        {
            var game = Start();
            var lich = game.Put(0, Real("Vindictive Lich"));
            var bear = game.Put(1, Bear);
            Fill(game, 2, 3);
            game.Resolve(0, Murder, "B", On(lich));
            game.Say("sacrifices a creature", "discards two", "loses 5 life");
            while (game.State.PendingChoice != null)
            {
                var wanted = new[] { "P1", "P2", "P3" }.FirstOrDefault(p => game.Options.Any(o => o == p));
                if (wanted == null) game.Choose(0); else game.Say(wanted);
            }
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(2).Hand.Count(), Is.EqualTo(1));
            Assert.That(game.Player(3).Life, Is.EqualTo(35));
        }

        [Test]
        public void CaptiveAudienceDoesEverythingOnce()
        {
            var game = Start();
            var audience = game.Cast(0, Real("Captive Audience"), "CCCCCBR");
            game.ResolveStack("P1");
            Assert.That(audience.ControllerId, Is.EqualTo(1));
            Fill(game, 1, 2);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.Say("becomes 4");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Options, Has.None.Contains("becomes 4"));
            game.Say("creates five");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Battlefield.Count(c => c.IsToken)), Is.EqualTo(new[] { 5, 0, 5, 5 }));
        }

        [Test]
        public void CollectiveEffortTapsCreaturesForMoreModes()
        {
            var game = Start();
            var (helper, giant, shrine) = (game.Put(0, Bear), game.Put(1, Creature("Giant", "{G}", 4, 4)), game.Put(1, Shrine));
            game.Cast(0, Real("Collective Effort"), "CWW");
            game.Say("Destroy target creature", "Destroy target enchantment");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(shrine.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(helper.IsTapped, Is.True);
        }

        [Test]
        public void InscriptionOfAbundanceChoosesAnyNumberWhenKicked()
        {
            var game = Start();
            var (bear, enemy) = (game.Put(0, Bear), game.Put(1, Bear));
            var spell = game.Put(0, Real("Inscription of Abundance"), ZoneType.Hand);
            game.GiveMana(0, "CGCCG");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Kicker"));
            game.Say("Put two", "gains X life", "fights");
            while (game.State.PendingChoice != null && game.State.Stack.Count == 0) game.Say(game.Options.Any(o => o.StartsWith("Bear (P0)")) ? "Bear (P0)" : game.Options.Any(o => o == "P0") ? "P0" : "Bear (P1)");
            game.ResolveStack();
            Assert.That(Plus(bear), Is.EqualTo(2));
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
            Assert.That(enemy.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ParapetThrasherChoosesEachModeOnceATurn()
        {
            var game = Start();
            var thrasher = game.Put(0, Real("Parapet Thrasher"));
            game.Fight(thrasher, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        // ---------------------------------------------------------------- Exchanges and control

        [Test]
        public void GildedDrakeExchangesOrDies()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{G}", 6, 6));
            var drake = game.Cast(0, Real("Gilded Drake"), "CU");
            game.ResolveStack("Giant");
            Assert.That(giant.ControllerId, Is.EqualTo(0));
            Assert.That(drake.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void GildedDrakeIsSacrificedWithoutATarget()
        {
            var game = Start();
            var drake = game.Cast(0, Real("Gilded Drake"), "CU");
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(drake.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GildedDrakeIsSacrificedWhenTheTargetIsGone()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{G}", 6, 6));
            var drake = game.Cast(0, Real("Gilded Drake"), "CU");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Giant");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Cast(0, Murder, "B", On(giant));
            game.ResolveStack();
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(drake.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void VolatileStormdrakeAsksForEnergy(bool pays)
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", pays ? "{3}{G}" : "{4}{G}", 6, 6));
            var drake = game.Cast(0, Real("Volatile Stormdrake"), "CU");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(drake.ControllerId, Is.EqualTo(1));
            Assert.That(giant.Zone, Is.EqualTo(pays ? ZoneType.Battlefield : ZoneType.Graveyard));
            Assert.That(giant.ControllerId, Is.EqualTo(pays ? 0 : 1));
            Assert.That(game.Player(0).GetCounters("energy"), Is.EqualTo(pays ? 0 : 4));
        }

        [Test]
        public void DeadpoolTakesTheTextOfAnother()
        {
            var game = Start();
            var angel = game.Put(1, MockDecks.Card("Seraph", "{W}", "Creature — Angel", "Flying\nAt the beginning of your upkeep, you gain 5 life.", 4, 4));
            var deadpool = game.Cast(0, Real("Deadpool, Trading Card"), "CCBR");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Say(game.Options.First(o => o.Contains("Seraph") || o.StartsWith("Yes") || o.Contains("xchange")));
            Assert.That(deadpool.HasKeyword(Keyword.Flying), Is.True);
            Assert.That(angel.HasKeyword(Keyword.Flying), Is.False);
            Assert.That((deadpool.Power, deadpool.Toughness), Is.EqualTo((5, 3)));
            game.AdvanceTo(TurnStep.Draw, 1);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void XantchaServesSomebodyElse()
        {
            var game = Start();
            var xantcha = game.Cast(0, Real("Xantcha, Sleeper Agent"), "CBR");
            game.ResolveStack("P2");
            Assert.That(xantcha.ControllerId, Is.EqualTo(2));
            Fill(game, 0, 0);
            game.GiveMana(0, "CCC");
            var cards = game.Player(0).Hand.Count();
            game.Use(0, xantcha, "loses 2 life");
            game.PassAround();
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(cards + 1));
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            var none = new DeclareAttackers(2);
            Assert.That(ActionRules.GetError(game.State, none), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(2, new[] { new AttackDeclaration(xantcha.InstanceId, At(0)) })), Is.Not.Null);
            game.Attack((xantcha, At(1)));
        }

        [Test]
        public void EmrakulTakesAllCreaturesAndLosesThemAgain()
        {
            var game = Start();
            var (one, two) = (game.Put(1, Bear), game.Put(1, Bear));
            var emrakul = game.Cast(0, Real("Emrakul, the World Anew"), "CCCCCCCCCCCC");
            while (game.State.PendingChoice != null) game.Say("P1");
            game.ResolveStack();
            Assert.That(new[] { one.ControllerId, two.ControllerId }, Is.EqualTo(new[] { 0, 0 }));
            game.Engine.MoveCard(emrakul, ZoneType.Exile);
            game.Pass();
            game.ResolveStack();
            Assert.That(new[] { one.Zone, two.Zone }, Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard }));
        }

        // ---------------------------------------------------------------- Copies

        [Test]
        public void CourtOfVantressBecomesWhatItChose()
        {
            var game = Start();
            var court = game.Put(0, Real("Court of Vantress"));
            var relic = game.Put(1, MockDecks.Card("Lamp", "{2}", "Artifact", "{T}: Add {R}."));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (game.State.PendingChoice != null) game.Say("Lamp");
            game.ResolveStack();
            game.Say("Yes");
            Assert.That(court.Name, Is.EqualTo("Lamp"));
            Assert.That(court.Effective.Triggers.Count(), Is.EqualTo(1));
            Assert.That(relic.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void CourtOfVantressMakesTokensForTheMonarch()
        {
            var game = Start();
            var court = game.Resolve(0, Real("Court of Vantress"), "CCUU");
            game.ResolveStack();
            game.Put(0, Relic);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (game.State.PendingChoice != null) game.Say("Relic");
            game.ResolveStack();
            game.Say("Yes");
            Assert.That(game.Named(0, "Relic").Count, Is.EqualTo(2));
            Assert.That(court.Name, Is.EqualTo("Court of Vantress"));
        }

        [Test]
        public void GogoCopiesAnAbilityXTimes()
        {
            var game = Start();
            var gogo = game.Put(0, Real("Gogo, Master of Mimicry"));
            var pinger = game.Put(0, MockDecks.Card("Pinger", "{R}", "Creature — Goblin", "{T}: This creature deals 1 damage to target player.", 1, 1));
            game.Use(0, pinger, "deals 1", At(1));
            game.GiveMana(0, "CCCC");
            var index = gogo.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Copy target"));
            game.Submit(new ActivateAbility(0, gogo.InstanceId, index, new[] { GameTarget.Ability(game.State.Stack[0].Id) }, x: 2));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(157));
        }

        [Test]
        public void GogoCannotCopyItself()
        {
            var game = Start();
            var (first, second) = (game.Put(0, Real("Gogo, Master of Mimicry")), game.Put(0, MockDecks.Card("Pinger", "{R}", "Creature — Goblin", "{T}: This creature deals 1 damage to target player.", 1, 1)));
            game.Use(0, second, "deals 1", At(1));
            game.GiveMana(0, "CCCC");
            var index = first.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Copy target"));
            var pinging = GameTarget.Ability(game.State.Stack[0].Id);
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, first.InstanceId, index, new[] { pinging }, x: 0)), Is.Not.Null);
            game.Submit(new ActivateAbility(0, first.InstanceId, index, new[] { pinging }, x: 1));
            var other = game.Put(0, Real("Gogo, Master of Mimicry"));
            game.Submit(new ActivateAbility(0, other.InstanceId, index, new[] { GameTarget.Ability(game.State.Stack[1].Id) }, x: 1));
            // The legend rule for the two Gogos.
            game.Choose(0);
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
        }

        [Test]
        public void GogoTheMimeBecomesAnother()
        {
            var game = Start();
            var gogo = game.Put(0, Real("Gogo, Mysterious Mime"));
            var giant = game.Put(0, Creature("Giant", "{G}", 4, 4));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            if (game.State.PendingChoice != null) game.Say("Giant");
            game.ResolveStack();
            game.Say("Yes");
            Assert.That(gogo.Name, Is.EqualTo("Gogo, Mysterious Mime"));
            Assert.That(new[] { gogo.Power, giant.Power }, Is.EqualTo(new[] { 6, 6 }));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new[] { new AttackDeclaration(giant.InstanceId, At(1)) })), Is.Not.Null);
            game.Attack((gogo, At(1)), (giant, At(1)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(new[] { gogo.Power, giant.Power }, Is.EqualTo(new[] { 2, 4 }));
        }

        [Test]
        public void MimicVatKeepsOneCard()
        {
            var game = Start();
            var vat = game.Put(0, Real("Mimic Vat"));
            var (one, two) = (game.Put(1, Creature("First", "{G}", 1, 1)), game.Put(1, Creature("Second", "{G}", 3, 3)));
            foreach (var creature in new[] { one, two })
            {
                game.Resolve(0, Murder, "B", On(creature));
                game.ResolveStack("Exile it");
            }
            Assert.That(new[] { one.Zone, two.Zone }, Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Exile }));
            game.GiveMana(0, "CCC");
            game.Use(0, vat, "Create a token");
            game.PassAround();
            Assert.That(game.Named(0, "Second").Single().HasKeyword(Keyword.Haste), Is.True);
            game.AdvanceTo(TurnStep.Cleanup);
            Assert.That(game.Named(0, "Second"), Is.Empty);
        }

        [Test]
        public void SatyaPaysForTheToken()
        {
            var game = Start();
            var satya = game.Put(0, Real("Satya, Aetherflux Genius"));
            game.Put(0, Creature("Cheap", "{1}{G}", 2, 2));
            game.Attack((satya, At(1)));
            game.Say("Cheap");
            game.ResolveStack("P2");
            var token = game.Named(0, "Cheap").Single(c => c.IsToken);
            Assert.That(token.IsTapped, Is.True);
            Assert.That(game.State.Combat.Attackers.Count(), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack("Pay 2 energy");
            Assert.That(token.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).GetCounters("energy"), Is.Zero);
        }

        [Test]
        public void TwilightDivinerCopiesWhatCameBack()
        {
            var game = Start();
            game.Put(0, Real("Twilight Diviner"));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, TestCards.Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(bear));
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(2));
            game.Resolve(0, Bear, "CG");
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(3));
        }

        [Test]
        public void FirebenderAscensionCopiesAtFourCounters()
        {
            var game = Start();
            var ascension = game.Put(0, Real("Firebender Ascension"));
            var raider = game.Put(0, MockDecks.Card("Raider", "{R}", "Creature — Goblin", "Whenever this creature attacks, you gain 1 life.", 1, 1));
            Do(game).AddCounters(ascension.InstanceId, "quest", 2);
            game.Attack((raider, At(1)));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That((ascension.GetCounters("quest"), game.Player(0).Life), Is.EqualTo((3, 41)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((raider, At(1)));
            game.ResolveStack("Yes");
            Assert.That((ascension.GetCounters("quest"), game.Player(0).Life), Is.EqualTo((4, 43)));
        }

        [Test]
        public void UnboundFlourishingDoublesAndCopies()
        {
            var game = Start();
            game.Put(0, Real("Unbound Flourishing"));
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it.", 0, 0), ZoneType.Hand);
            game.GiveMana(0, "CCCG");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 3));
            game.ResolveStack();
            Assert.That(Plus(hydra), Is.EqualTo(6));
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            game.GiveMana(0, "CCR");
            game.Submit(new CastSpell(0, blaze.InstanceId, x: 2, targets: new[] { At(1) }));
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(156));
        }

        [Test]
        public void NalfeshneeCopiesSpellsFromExile()
        {
            var game = Start();
            game.Put(0, Real("Nalfeshnee"));
            game.Resolve(0, Bear, "CG");
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
            var way = game.PutOnTop(0, Creature("Runner", "{G}", 1, 1));
            game.Resolve(0, TestCards.Sorcery("Exile the top card of your library. You may play it this turn."), "G");
            game.GiveMana(0, "G");
            game.Submit(Casts(game, 0, way).First());
            game.ResolveStack();
            Assert.That(game.Named(0, "Runner").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Cleanup);
            Assert.That(game.Named(0, "Runner").Count, Is.EqualTo(1));
        }

        [Test]
        public void RowansTalentGivesAndCopiesALoyaltyAbility()
        {
            var game = Start();
            var walker = game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", "+1: You gain 1 life."));
            Do(game).AddCounters(walker.InstanceId, CounterType.Loyalty, 3);
            game.Resolve(0, Real("Rowan's Talent"), "CCRR", On(walker));
            Assert.That(walker.Effective.Activated.Count(), Is.EqualTo(2));
            game.Use(0, walker, "gain 1");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            Assert.That(walker.GetCounters(CounterType.Loyalty), Is.EqualTo(4));
        }

        [Test]
        public void WyllsReversalCopiesWithAHighRoll()
        {
            var game = Start();
            game.Put(0, Creature("Titan", "{G}", 20, 20));
            var bolt = game.Cast(0, Bolt, "R", At(1));
            game.Resolve(0, Real("Wyll's Reversal"), "CCR", On(bolt));
            while (game.State.PendingChoice != null) game.Say(game.Options.Any(o => o.Contains("P2")) ? "P2" : game.Options[0]);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 40, 34, 40 }));
        }

        // ---------------------------------------------------------------- Damage that goes elsewhere

        [Test]
        public void ComeuppanceReturnsDamage()
        {
            var game = Start();
            var bear = game.Put(0, Bear);
            game.Resolve(1 - 1, TestCards.Sorcery("You gain 1 life."), "G");
            game.Attack((bear, At(1)));
            game.Pass();
            game.Resolve(1, Real("Comeuppance"), "CCCW");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(new[] { game.Player(0).Life, game.Player(1).Life }, Is.EqualTo(new[] { 38, 40 }));
        }

        [Test]
        public void PhyrexianVindicatorPassesDamageOn()
        {
            var game = Start();
            var vindicator = game.Put(1, Real("Phyrexian Vindicator"));
            game.Resolve(0, Bolt, "R", On(vindicator));
            Assert.That(vindicator.DamageMarked, Is.Zero);
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Assert.That(game.Options, Has.None.Contains("Vindicator"));
            game.Say("P0");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void GideonsSacrificeTakesAllDamage()
        {
            var game = Start();
            var (giant, bear) = (game.Put(0, Creature("Giant", "{G}", 4, 9)), game.Put(0, Bear));
            game.Cast(0, Real("Gideon's Sacrifice"), "W");
            game.ResolveStack("Giant");
            game.Resolve(0, Bolt, "R", On(bear));
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That((giant.DamageMarked, bear.DamageMarked, game.Player(0).Life), Is.EqualTo((6, 0, 40)));
            game.Engine.MoveCard(giant, ZoneType.Exile);
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void SavingGraceProtectsWithTheEnchantedCreature()
        {
            var game = Start();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Saving Grace"), "CW", On(bear));
            game.ResolveStack();
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That((bear.DamageMarked, bear.Toughness, game.Player(0).Life), Is.EqualTo((3, 5, 40)));
        }

        [Test]
        public void GandalfsSanctionSendsTheExcessOn()
        {
            var game = Start();
            var bear = game.Put(1, Bear);
            for (var i = 0; i < 5; i++) game.Put(0, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Gandalf's Sanction"), "CUR", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void LightningStaggersAPlayerUntilYourNextTurn()
        {
            var game = Start();
            var lightning = game.Put(0, Real("Lightning, Army of One"));
            var bear = game.Put(1, Creature("Thick", "{G}", 2, 9));
            game.Fight(lightning, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, Bolt, "R", On(bear));
            game.Resolve(0, Bolt, "R", At(2));
            Assert.That((game.Player(1).Life, bear.DamageMarked, game.Player(2).Life), Is.EqualTo((31, 6, 37)));
            game.Main(0);
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(28));
        }

        [Test]
        public void OjerAxonilRaisesSmallDamage()
        {
            var game = Start();
            game.Put(0, Two("Ojer Axonil, Deepest Might"));
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, MockDecks.Card("Blast", "{R}", "Instant", "Blast deals 6 damage to any target."), "R", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(30));
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void MjolnirIsOnlyForTheWorthy()
        {
            var game = Start();
            var hammer = game.Put(0, Real("Mjölnir, Hammer of Thor"));
            var (bear, thor, villain) = (game.Put(0, Bear), game.Put(0, MockDecks.Card("Thunderer", "{R}", "Legendary Creature — God", "", 3, 3)), game.Put(0, MockDecks.Card("Trickster", "{R}", "Legendary Creature — God Villain", "", 3, 3)));
            game.GiveMana(0, "C");
            var index = hammer.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("quip"));
            foreach (var unworthy in new[] { bear, villain }) Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, hammer.InstanceId, index, new[] { On(unworthy) })), Is.Not.Null);
            game.Submit(new ActivateAbility(0, hammer.InstanceId, index, new[] { On(thor) }));
            game.PassAround();
            game.Fight(thor, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
        }

        [Test]
        public void RuneTailFlipsAtThirtyLife()
        {
            var game = Start();
            var tail = game.Resolve(0, Two("Rune-Tail, Kitsune Ascendant"), "CCW");
            game.ResolveStack();
            Assert.That(tail.Name, Is.EqualTo("Rune-Tail's Essence"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Bolt, "R", On(bear));
            Assert.That(bear.DamageMarked, Is.Zero);
        }

        // ---------------------------------------------------------------- Attacks and blocks

        [Test]
        public void MisleadingSignpostTurnsAnAttackAround()
        {
            var game = Start();
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            game.Pass();
            game.Cast(1, Real("Misleading Signpost"), "CCU");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Say(game.Options.FirstOrDefault(o => o == "P2") ?? game.Options[0]);
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Say(game.Options.FirstOrDefault(o => o == "P2") ?? game.Options[0]);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(new[] { game.Player(1).Life, game.Player(2).Life }, Is.EqualTo(new[] { 40, 38 }));
        }

        [Test]
        public void BumisExtraCombatIsForLandCreatures()
        {
            var game = Start();
            var bumi = game.Put(0, Real("Bumi, Unleashed"));
            var (bear, land) = (game.Put(0, Bear), game.Put(0, Forest));
            game.Resolve(0, TestCards.Sorcery("Target land you control becomes a 3/3 creature with haste until end of turn. It's still a land."), "G", On(land));
            game.Fight(bumi, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new[] { new AttackDeclaration(bear.InstanceId, At(1)) })), Is.Not.Null);
            game.Attack((land, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(32));
        }

        [Test]
        public void StruggleGivesRadCountersToAttackers()
        {
            var game = Start();
            game.Cast(1 - 1, Real("Struggle for Project Purity"), "CCCU");
            game.ResolveStack("Enclave");
            var (one, two) = (game.Put(1, Bear), game.Put(1, Bear));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((one, At(0)), (two, At(0)));
            game.ResolveStack();
            Assert.That(game.Player(1).GetCounters("rad"), Is.EqualTo(4));
        }

        [Test]
        public void StruggleOfTheBrotherhoodDraws()
        {
            var game = Start();
            game.Cast(0, Real("Struggle for Project Purity"), "CCCU");
            game.ResolveStack("Brotherhood");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var before = game.State.Players.Select(p => p.Hand.Count()).ToArray();
            game.ResolveStack();
            Assert.That(game.State.Players.Select((p, i) => p.Hand.Count() - before[i]), Is.EqualTo(new[] { 3, 1, 1, 1 }));
        }

        [Test]
        public void TenuousTruceEndsWithAnAttack([Values(0, 1)] int attacker)
        {
            var game = Start();
            var truce = game.Resolve(0, Real("Tenuous Truce"), "CW", At(1));
            var bear = game.Put(attacker, Bear);
            if (attacker == 1)
            {
                game.AdvanceTo(TurnStep.EndStep, 1);
                var hands = (game.Player(0).Hand.Count(), game.Player(1).Hand.Count());
                game.ResolveStack();
                Assert.That((game.Player(0).Hand.Count(), game.Player(1).Hand.Count()), Is.EqualTo((hands.Item1 + 1, hands.Item2 + 1)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
            }
            game.Attack((bear, At(1 - attacker)));
            game.ResolveStack();
            Assert.That(truce.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TheMasamuneTriggersOnceMoreForDeaths()
        {
            var game = Start();
            var (sword, watcher, victim) = (game.Put(0, Real("The Masamune")), game.Put(0, MockDecks.Card("Mourner", "{B}", "Creature — Human", "Whenever another creature dies, you gain 1 life.", 1, 1)), game.Put(1, Bear));
            game.GiveMana(0, "CC");
            game.Use(0, sword, "quip", On(watcher));
            game.PassAround();
            Assert.That(watcher.HasKeyword(Keyword.FirstStrike), Is.False);
            game.Resolve(0, Murder, "B", On(victim));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Attack((watcher, At(1)));
            Assert.That(watcher.HasKeyword(Keyword.FirstStrike), Is.True);
        }
    }
}

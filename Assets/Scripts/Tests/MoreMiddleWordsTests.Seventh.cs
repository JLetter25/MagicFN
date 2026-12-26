using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards from Coiling Rebirth to Mind Grind.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Ruin => MockDecks.Card("Ruin", "{B}", "Sorcery", "Destroy target permanent.");
        private static CardDefinition Insight => MockDecks.Card("Insight", "{U}", "Instant", "Draw a card.");
        private static string FindAttackError(TestGame game, int player, params (CardInstance Attacker, GameTarget Target)[] attacks) =>
            ActionRules.GetError(game.State, new DeclareAttackers(player, attacks.Select(a => new AttackDeclaration(a.Attacker.InstanceId, a.Target)).ToArray()));

        // ---------------------------------------------------------------- Instants and sorceries

        [Test]
        public void CoilingRebirthCopiesWhatIsNotLegendary()
        {
            foreach (var isLegendary in new[] { false, true })
            {
                var game = Start();
                var giant = game.Put(0, MockDecks.Card("Giant", "{5}", (isLegendary ? "Legendary " : "") + "Creature — Giant", "", 5, 5), ZoneType.Graveyard);
                var spell = game.Put(0, Real("Coiling Rebirth"), ZoneType.Hand);
                game.GiveMana(0, "BBBBB");
                game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(giant) }));
                while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("P1") || o.Contains("Gift")));
                var hand = game.Player(1).Hand.Count;
                game.ResolveStack();
                Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand + 1), "the gift");
                Assert.That(game.Named(0, "Giant").OrderBy(o => o.Power).Select(o => o.Power), Is.EqualTo(isLegendary ? new[] { 5 } : new[] { 1, 5 }));
            }
        }

        [Test]
        public void EsperOriginsComesBackAsASagaOnlyFromTheGraveyard()
        {
            var game = Start();
            var origins = game.Resolve(0, Faces("Esper Origins"), "GG");
            Finish(game);
            Assert.That((origins.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 42)));
            game.GiveMana(0, "GGGG");
            game.Submit(new CastSpell(0, origins.InstanceId));
            Finish(game);
            Assert.That((origins.Zone, origins.Name, origins.GetCounters("finality"), game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, "Summon: Esper Maduin", 1, 44)));
            game.Cast(0, Ruin, "B", On(origins));
            game.ResolveStack();
            Assert.That(origins.Zone, Is.EqualTo(ZoneType.Exile), "the finality counter");
        }

        [Test]
        public void SoulImmolationCostsMinusCounters()
        {
            var game = Start();
            var ox = game.Put(0, Creature("Ox", "{G}", 2, 4));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 3, 3));
            var spell = game.Put(0, Real("Soul Immolation"), ZoneType.Hand);
            game.GiveMana(0, "RRRRR");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 5), "X");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
            Finish(game);
            Assert.That((ox.Power, ox.Toughness, theirs.Zone, game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((-1, 1, ZoneType.Graveyard, 40, 37, 37)));
        }

        [Test]
        public void GaeasBlessingShufflesTheGraveyardWhenMilled()
        {
            var game = Start();
            var cards = Put(game, 1, 3, i => Creature("Buried " + i, "{G}", 1, 1), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Gaea's Blessing"), "GG", At(1), On(cards[0]), On(cards[1]));
            game.ResolveStack();
            Assert.That((cards[0].Zone, cards[1].Zone, cards[2].Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Library, ZoneType.Library, ZoneType.Graveyard, hand + 1)));
            var second = game.PutOnTop(0, Real("Gaea's Blessing"));
            Mill(game, 0, 1);
            game.Pass();
            Finish(game);
            Assert.That((second.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Library, 0)));
        }

        [Test]
        public void MasterWarcraftLetsYouChooseWhoAttacks()
        {
            var game = Start();
            var first = game.Put(1, Creature("First", "{G}", 2, 2));
            var second = game.Put(1, Creature("Second", "{G}", 2, 2));
            var blocker = game.Put(2, Creature("Blocker", "{G}", 1, 1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Pass();
            game.Pass();
            game.Pass();
            game.Cast(0, Real("Master Warcraft"), "RRRR");
            game.ResolveStack();
            for (var i = 0; i < 20 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero, "the caster chooses the attackers");
            game.Choose(game.Options.FindIndex(o => o.Contains("First")));
            if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            Assert.That((game.State.Decision, game.State.DecisionPlayerId), Is.EqualTo((DecisionType.DeclareAttackers, 1)));
            Assert.That(FindAttackError(game, 1), Is.Not.Null, "it has to attack");
            Assert.That(FindAttackError(game, 1, (first, At(2)), (second, At(2))), Is.Not.Null, "only what was chosen");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(first.InstanceId, At(2))));
            while (game.State.Decision == DecisionType.Priority && game.State.Step == TurnStep.DeclareAttackers) game.Pass();
            Assert.That((game.State.PendingChoice?.PlayerId ?? -1), Is.Zero, "and the blocks");
            game.Choose(game.Options.FindIndex(o => o.Contains("First")));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Assert.That((blocker.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [Test]
        public void SummonsOfSarumanCastsAMilledSpell()
        {
            var game = Start();
            game.PutOnTop(0, TestGame.Forest);
            var healing = game.PutOnTop(0, Healing);
            var spell = game.Put(0, Real("Summons of Saruman"), ZoneType.Hand);
            game.GiveMana(0, "UURR");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            Finish(game);
            var army = game.Player(0).Battlefield.Single(o => o.IsToken);
            Assert.That((Counters(army), army.Effective.HasType("Orc"), game.Player(0).Life, healing.Zone), Is.EqualTo((2, true, 43, ZoneType.Graveyard)));
            var buried = Put(game, 0, 3, _ => TestGame.Bear, ZoneType.Graveyard);
            game.GiveMana(0, "UURRR");
            Assert.That(CanPlay(game, 0, spell), Is.True, "flashback for {3}{U}{R}");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            Finish(game);
            Assert.That((Counters(army), spell.Zone), Is.EqualTo((4, ZoneType.Exile)));
            Assert.That(game.Player(0).Exile.Count(o => buried.Contains(o) || o.Name == "Forest" || o == healing), Is.GreaterThanOrEqualTo(2), "X cards from the graveyard");
        }

        [Test]
        public void FinaleOfPromiseCopiesTwiceFromTenOn()
        {
            var game = Start(2);
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            var growth = game.Put(0, Growth, ZoneType.Graveyard);
            var small = game.Put(0, Real("Finale of Promise"), ZoneType.Hand);
            game.GiveMana(0, "RRR");
            game.Submit(new CastSpell(0, small.InstanceId, x: 1, targets: new[] { On(bolt), On(growth) }));
            Finish(game);
            Assert.That((40 - game.Player(1).Life + 40 - game.Player(0).Life, bolt.Zone, growth.Zone), Is.EqualTo((2, ZoneType.Exile, ZoneType.Exile)), "3 damage and 1 life");
            game = Start(2);
            bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            growth = game.Put(0, Growth, ZoneType.Graveyard);
            var large = game.Put(0, Real("Finale of Promise"), ZoneType.Hand);
            game.GiveMana(0, "RRRRRRRRRRRR");
            game.Submit(new CastSpell(0, large.InstanceId, x: 10, targets: new[] { On(bolt), On(growth) }));
            Finish(game);
            Assert.That(40 - game.Player(1).Life + 40 - game.Player(0).Life, Is.EqualTo(6), "three times 3 damage and three times 1 life");
        }

        [Test]
        public void MindGrindDigsForLands()
        {
            var game = Start();
            foreach (var player in game.State.Players) Put(game, player.PlayerId, 1, _ => TestGame.Forest, ZoneType.Exile);
            var bears = Enumerable.Range(1, 3).Select(i => game.PutOnTop(i, TestGame.Bear)).ToList();
            var spell = game.Put(0, Real("Mind Grind"), ZoneType.Hand);
            game.GiveMana(0, "UUBB");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 0), "X cannot have that value");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            game.ResolveStack();
            Assert.That(game.State.Players.Skip(1).Select(p => p.Graveyard.Count), Is.EqualTo(new[] { 3, 3, 3 }), "a Bear and two Forests each");
            Assert.That(bears.All(o => o.Zone == ZoneType.Graveyard), Is.True);
        }

        [Test]
        public void UginsBindingReturnsFromTheGraveyard()
        {
            var game = Start();
            var binding = game.Put(0, Real("Ugin's Binding"), ZoneType.Graveyard);
            Assert.That(binding.Effective.Colors, Is.Empty, "devoid");
            var mine = game.Put(0, TestGame.Bear);
            var bear = game.Put(1, TestGame.Bear);
            var land = game.Put(1, TestGame.Forest);
            game.Cast(0, MockDecks.Card("Colossus", "{7}", "Artifact Creature — Golem", "", 7, 7), "WWWWWWW");
            game.PassAround();
            game.Choose(0);
            game.ResolveStack();
            Assert.That((binding.Zone, bear.Zone, land.Zone, mine.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- Creatures

        [Test]
        public void KellanGivesAFreePermanentSpellOrALand()
        {
            var game = Start();
            game.Put(0, Real("Kellan, the Kid"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            var giant = game.Put(0, Creature("Giant", "{5}", 5, 5), ZoneType.Hand);
            var land = game.Put(0, TestGame.Forest, ZoneType.Hand);
            var origins = game.Put(0, MockDecks.Card("Echo", "{1}{G}", "Sorcery", "You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, origins.InstanceId));
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Giant")), Is.False, "5 is more than 2");
            game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            Finish(game);
            Assert.That((bear.Zone, giant.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand, ZoneType.Hand)));
            var second = game.Put(0, MockDecks.Card("Echo", "{1}{G}", "Sorcery", "You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, second.InstanceId));
            game.PassAround();
            Finish(game);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield), "nothing could be cast, so a land may be put there");
        }

        [Test]
        public void BetorLooksAtTheLifeOfThisTurn()
        {
            var game = Start();
            game.Put(0, Real("Betor, Ancestor's Voice"));
            var bear = game.Put(0, TestGame.Bear);
            var small = game.Put(0, Creature("Small", "{3}", 1, 1), ZoneType.Graveyard);
            game.Put(0, Creature("Large", "{4}", 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Healing, "W");
            game.Resolve(0, Bolt, "R", At(0));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((Counters(bear), small.Zone, game.Named(0, "Large").Count), Is.EqualTo((3, ZoneType.Battlefield, 0)));
        }

        [Test]
        public void ToralfPassesOnTheExcess()
        {
            var game = Start();
            game.Put(0, Faces("Toralf, God of Fury"));
            var bear = game.Put(1, Creature("Bear", "{G}", 1, 1));
            game.Cast(0, Bolt, "R", On(bear));
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False, "any target other than that permanent");
            game.Say("P2");
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void ToralfsHammerIsThrownAndComesBack()
        {
            var game = Start();
            var card = game.Put(0, Faces("Toralf, God of Fury"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 1));
            game.ResolveStack();
            var hero = game.Put(0, MockDecks.Card("Hero", "{W}", "Legendary Creature — Human", "", 2, 2));
            Effects(game).Attach(card.InstanceId, hero.InstanceId);
            game.GiveMana(0, "RR");
            Assert.That(hero.Power, Is.EqualTo(5));
            game.Use(0, hero, "Unattach", At(1));
            Assert.That(card.AttachedToId, Is.Null);
            game.ResolveStack();
            Assert.That((card.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Hand, 37)));
        }

        [Test]
        public void DigsiteEngineersConstructsCountArtifacts()
        {
            var game = Start();
            game.Put(0, Real("Digsite Engineer"));
            game.Cast(0, Rock, "WWWW");
            game.PassAround();
            game.Choose(0);
            game.ResolveStack();
            var construct = game.Named(0, "Construct").Single();
            Assert.That((construct.Power, construct.Toughness), Is.EqualTo((2, 2)), "itself and the Rock");
        }

        [Test]
        public void TromokratisIsBlockedByAllOrByNobody()
        {
            var game = Start();
            var kraken = game.Put(0, Real("Tromokratis"));
            var first = game.Put(1, TestGame.Bear);
            var second = game.Put(1, TestGame.Bear);
            game.Pass();
            Assert.That(FindError(game, 1, game.Put(1, Bolt, ZoneType.Hand), null, On(kraken)), Is.Not.Null, "it has hexproof");
            game.Attack((kraken, At(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            Assert.That(kraken.HasKeyword(Keyword.Hexproof), Is.False);
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(first.InstanceId, kraken.InstanceId))), Is.Not.Null);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(first.InstanceId, kraken.InstanceId), new BlockDeclaration(second.InstanceId, kraken.InstanceId)));
        }

        [Test]
        public void ArvinoxPlaysWhatTheOpponentsHaveAtTheBottom()
        {
            var game = Start();
            var arvinox = game.Put(0, Real("Arvinox, the Mind Flail"));
            Assert.That(arvinox.IsCreature, Is.False);
            var bear = game.Put(1, TestGame.Bear, ZoneType.Exile);
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Library, true);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((bear.Zone, bear.IsKnownTo(0), bear.IsKnownTo(2)), Is.EqualTo((ZoneType.Exile, true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "WW");
            Assert.That(CanPlay(game, 0, bear), Is.True, "with mana of any color");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId, arvinox.IsCreature), Is.EqualTo((ZoneType.Battlefield, 0, false)));
            for (var i = 0; i < 2; i++)
            {
                var stolen = game.Put(2, TestGame.Bear);
                Effects(game).AddContinuousEffect(new ContinuousEffect(new[] { stolen }, new Modification(), Duration.Permanent, 0) { NewControllerId = 0 });
            }
            Assert.That(arvinox.IsCreature, Is.True, "three permanents that you don't own");
        }

        [Test]
        public void GollumCountsAllTheLifeYouGained()
        {
            var game = Start();
            var gollum = game.Put(0, Real("Gollum, Obsessed Stalker"));
            game.Fight(gollum, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.Resolve(0, Healing, "W");
            game.Resolve(0, Healing, "W");
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((33, 40)), "1 in combat and 6");
        }

        [Test]
        public void OftNabbedGoatChangesHands()
        {
            var game = Start(3);
            var goat = game.Put(0, Real("Oft-Nabbed Goat"));
            game.GiveMana(0, "G");
            Assert.That(CanUse(game, 0, goat), Is.False, "only the opponents of its controller");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "G");
            var hand = game.Player(1).Hand.Count;
            game.Use(1, goat, "Draw a card");
            game.ResolveStack();
            Assert.That((goat.ControllerId, goat.GetCounters(CounterType.MinusOneMinusOne), game.Player(1).Hand.Count), Is.EqualTo((1, 1, hand + 1)));
            hand = game.Player(0).Hand.Count;
            game.Cast(1, Ruin, "B", On(goat));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Life, game.Player(2).Life, game.Player(0).Life), Is.EqualTo((hand + 1, 39, 39, 40)), "its owner draws, and each other player loses 1 life");
        }

        [Test]
        public void ChampionsOfMinasTirithMakeAttackersPay()
        {
            foreach (var isPaid in new[] { false, true })
            {
                var game = Start();
                game.Resolve(0, Real("Champions of Minas Tirith"), "WWWWWW");
                game.ResolveStack();
                Assert.That(game.State.MonarchId, Is.EqualTo(0));
                var bear = game.Put(1, TestGame.Bear);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var lands = Put(game, 1, game.Player(1).Hand.Count, _ => TestGame.Forest);
                while (game.State.PendingChoice == null) game.Pass();
                Assert.That((game.State.PendingChoice.PlayerId, game.State.Step), Is.EqualTo((1, TurnStep.BeginningOfCombat)));
                game.Say(isPaid ? "Pay" : "Don't pay");
                Assert.That(lands.All(o => o.IsTapped), Is.EqualTo(isPaid));
                while (game.State.Decision != DecisionType.DeclareAttackers) game.Pass();
                Assert.That(FindAttackError(game, 1, (bear, At(0))) == null, Is.EqualTo(isPaid));
                Assert.That(FindAttackError(game, 1, (bear, At(2))), Is.Null);
            }
        }

        [Test]
        public void ZurzothMakesDevilsAndSharesHisCards()
        {
            var game = Start();
            var zurzoth = game.Put(0, Real("Zurzoth, Chaos Rider"));
            game.Pass();
            game.Cast(1, Insight, "U");
            game.ResolveStack();
            Assert.That(game.Named(0, "Devil").Count, Is.EqualTo(1), "the first card in a turn that is not theirs");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Devil").Count, Is.EqualTo(1), "it is their own turn");
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var hands = game.State.Players.Select(p => (p.Hand.Count, p.Graveyard.Count)).ToList();
            game.Attack((zurzoth, At(1)), (game.Named(0, "Devil").First(), At(2)));
            game.ResolveStack();
            var after = game.State.Players.Select(p => (p.Hand.Count, p.Graveyard.Count)).ToList();
            Assert.That(after, Is.EqualTo(hands.Select((h, i) => i == 3 ? h : (h.Item1, h.Item2 + 1))), "you and both players draw and discard");
        }

        [Test]
        public void TimestreamNavigatorNeedsTheBlessing()
        {
            var game = Start();
            var navigator = game.Put(0, Real("Timestream Navigator"));
            game.GiveMana(0, "UUUU");
            Assert.That(CanUse(game, 0, navigator), Is.False);
            Put(game, 0, 9, _ => TestGame.Forest);
            game.GiveMana(0, "UUUU");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).HasCitysBlessing, Is.True);
            game.GiveMana(0, "UUUU");
            game.Use(0, navigator, "Take an extra turn");
            game.ResolveStack();
            Assert.That((navigator.Zone, game.Player(0).Library.Last()), Is.EqualTo((ZoneType.Library, navigator)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.Zero);
        }

        [Test]
        public void UndercoverOperativeHasAShieldAsACopyOfYourOwnCreature()
        {
            foreach (var owner in new[] { 0, 1 })
            {
                var game = Start();
                game.Put(owner, Creature("Giant", "{5}", 5, 5));
                var operative = game.Resolve(0, Real("Undercover Operative"), "UUUU");
                game.Say("Giant");
                Assert.That((operative.Name, operative.GetCounters("shield")), Is.EqualTo(("Giant", owner == 0 ? 1 : 0)));
            }
        }

        [Test]
        public void ThePrideOfHullCladeCountsToughness()
        {
            var game = Start();
            game.Put(0, Creature("Wall", "{G}", 0, 8));
            var pride = game.Put(0, Real("The Pride of Hull Clade"), ZoneType.Hand);
            game.GiveMana(0, "GGG");
            Assert.That(FindError(game, 0, pride), Is.Null, "{10}{G} minus 8");
            game.Submit(new CastSpell(0, pride.InstanceId));
            game.ResolveStack();
            pride.SummoningSickness = false;
            game.GiveMana(0, "UUUU");
            game.Use(0, pride, "Until end of turn", On(pride));
            game.ResolveStack();
            var hand = game.Player(0).Hand.Count;
            game.Fight(pride, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((37, hand + 15)));
        }

        [Test]
        public void CemeteryProwlerCountsSharedCardTypes()
        {
            var game = Start();
            var prowler = game.Put(0, Real("Cemetery Prowler"));
            game.Put(1, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 1, 1), ZoneType.Graveyard);
            var second = game.Put(1, MockDecks.Card("Toy", "{3}", "Artifact", ""), ZoneType.Graveyard);
            game.Attack((prowler, At(1)));
            game.ResolveStack("Golem");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(prowler.IsTapped, Is.False, "vigilance");
            var golem = game.Put(0, MockDecks.Card("Other Golem", "{4}", "Artifact Creature — Golem", "", 1, 1), ZoneType.Hand);
            var bear = game.Put(0, Creature("Ox", "{4}", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "GG");
            Assert.That((FindError(game, 0, golem) == null, FindError(game, 0, bear) == null), Is.EqualTo((true, false)), "two shared types, and one");
            game.GiveMana(0, "G");
            Assert.That(FindError(game, 0, bear), Is.Null);
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LiesaPaysLifeForTheCommanderTax()
        {
            var game = Start();
            var liesa = game.Put(0, Real("Liesa, Shroud of Dusk"), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "WWWWB");
            game.Submit(new CastSpell(0, liesa.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40), "it was the first time");
            game.Cast(0, Ruin, "B", On(liesa));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(38), "each spell costs whoever casts it 2 life");
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(liesa.Zone, Is.EqualTo(ZoneType.Command));
            game.GiveMana(0, "WWWWB");
            game.Submit(new CastSpell(0, liesa.InstanceId));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((36, 0)));
        }

        [Test]
        public void CryptRatsTakeOnlyBlackMana()
        {
            var game = Start();
            var rats = game.Put(0, Real("Crypt Rats"));
            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "BBRR");
            game.AssertRejected(new ActivateAbility(0, rats.InstanceId, 0, x: 3), "");
            game.Submit(new ActivateAbility(0, rats.InstanceId, 0, x: 2));
            game.ResolveStack();
            Assert.That((rats.Zone, bear.Zone, game.Player(0).Life, game.Player(3).Life, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 38, 38, 2)));
        }

        [Test]
        public void FeatherReturnsTheSpell()
        {
            var game = Start();
            var feather = game.Put(0, Real("Feather, the Redeemed"));
            var trick = game.Cast(0, MockDecks.Card("Trick", "{W}", "Instant", "Target creature gets +1/+1 until end of turn."), "W", On(feather));
            game.ResolveStack();
            Assert.That(trick.Zone, Is.EqualTo(ZoneType.Exile));
            game.Cast(0, Doom, "B", On(feather));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(trick.Zone, Is.EqualTo(ZoneType.Hand), "also when Feather has left");
        }

        [Test]
        public void NicolBolasTakesALibrary()
        {
            var game = Start();
            var bolas = game.Resolve(0, Faces("Nicol Bolas, the Ravager"), "UBRR");
            game.ResolveStack();
            game.GiveMana(0, "UUUUUBR");
            game.Use(0, bolas, "Exile Nicol Bolas");
            game.ResolveStack();
            Assert.That((bolas.Name, bolas.GetCounters(CounterType.Loyalty)), Is.EqualTo(("Nicol Bolas, the Arisen", 7)));
            Add(game, bolas, CounterType.Loyalty, 6);
            var last = game.Player(2).Library.Last();
            Loyalty(game, bolas, 3, At(2));
            game.ResolveStack();
            Assert.That(game.Player(2).Library.Single(), Is.EqualTo(last), "all but the bottom card");
        }

        // ---------------------------------------------------------------- Planeswalkers

        [Test]
        public void TeyoTurnsTheAttacksInOneDirection()
        {
            var game = Start(3);
            var teyo = game.Resolve(0, Real("Teyo, Geometric Tactician"), "WWW");
            game.ResolveStack();
            Assert.That(game.Named(0, "Wall").Single().HasKeyword(Keyword.Flying), Is.True);
            Loyalty(game, teyo, 1);
            game.ResolveStack("Left");
            var bear = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((FindAttackError(game, 1, (bear, At(2))) == null, FindAttackError(game, 1, (bear, At(0))) == null), Is.EqualTo((true, false)), "the next player to the left");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(FindAttackError(game, 1, (bear, At(0))), Is.Null, "until your next turn");
        }

        [Test]
        public void KarnsEmblemShootsWithArtifacts()
        {
            var game = Start();
            var karn = game.Put(0, Real("Karn, Living Legacy"));
            Loyalty(game, karn, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(o => o.IsToken && o.IsTapped), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Add(game, karn, CounterType.Loyalty, 5);
            Loyalty(game, karn, 2);
            game.ResolveStack();
            game.Put(0, Rock);
            var emblem = game.State.Cards.Single(o => o.IsEmblem);
            for (var i = 0; i < 2; i++)
            {
                game.Submit(new ActivateAbility(0, emblem.InstanceId, 0, new[] { At(1) }));
                Finish(game);
            }
            Assert.That((game.Player(1).Life, CanUse(game, 0, emblem)), Is.EqualTo((38, false)), "the Powerstone and the Rock are tapped");
        }

        [Test]
        public void TamiyosEmblemReturnsCards()
        {
            var game = Start();
            var tamiyo = game.Put(0, Real("Tamiyo, the Moon Sage"));
            Add(game, tamiyo, CounterType.Loyalty, 5);
            Loyalty(game, tamiyo, 2);
            game.ResolveStack();
            Assert.That(game.Player(0).HasNoMaximumHandSize, Is.True);
            var bolt = game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Hand));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var land = game.Put(1, TestGame.Forest);
            Loyalty(game, game.Put(0, Real("Tamiyo, the Moon Sage")), 0, On(land));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(land.IsTapped, Is.True, "it does not untap");
        }

        [Test]
        public void JaceProtectsJaces()
        {
            var game = Start();
            var jace = game.Put(0, Real("Jace, Multiverse Architect"));
            var bear = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            while (game.State.Decision != DecisionType.DeclareAttackers) { if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1); else game.Pass(); }
            Assert.That((FindAttackError(game, 1, (bear, On(jace))) == null, FindAttackError(game, 1, (bear, At(0))) == null), Is.EqualTo((false, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var mine = game.Put(0, TestGame.Bear);
            var giant = game.PutOnTop(0, Creature("Giant", "{7}", 7, 7));
            game.PutOnTop(0, Bolt);
            Loyalty(game, jace, 1, On(mine));
            game.ResolveStack();
            Assert.That((mine.Zone, giant.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- Artifacts and enchantments

        [Test]
        public void IzzetGeneratoriumGivesOneMoreEnergy()
        {
            var game = Start();
            var generatorium = game.Put(0, Real("Izzet Generatorium"));
            game.Resolve(0, MockDecks.Card("Spark", "{G}", "Sorcery", "You get {E}{E}{E}."), "G");
            Assert.That((game.Player(0).GetCounters("energy"), CanUse(game, 0, generatorium)), Is.EqualTo((4, false)));
            game.Put(0, MockDecks.Card("Engine", "{1}", "Artifact", "Pay {E}{E}{E}{E}: You gain 1 life."));
            game.Use(0, game.Named(0, "Engine").Single(), "Pay");
            game.ResolveStack();
            Assert.That(CanUse(game, 0, generatorium), Is.True);
        }

        [Test]
        public void PendantOfProsperityHelpsItsOwner()
        {
            var game = Start();
            var pendant = game.Resolve(0, Real("Pendant of Prosperity"), "GGG");
            game.Say("P1");
            Assert.That(pendant.ControllerId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "GG");
            var hands = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Use(1, pendant, "Draw a card");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hands.Item1, game.Player(1).Hand.Count - hands.Item2, game.Named(0, "Forest").Count, game.Named(1, "Forest").Count), Is.EqualTo((0, 0, 1, 1)),
                "both drew a card and put a land onto the battlefield");
        }

        [Test]
        public void ObservedStasisStopsAnAttacker()
        {
            var game = Start();
            var attacker = game.Put(1, MockDecks.Creature("Bird", "{G}", "Bird", 2, 2, "Flying"));
            var other = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((attacker, At(0)), (other, At(0)));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Observed Stasis"), "UUUU", On(attacker));
            game.ResolveStack();
            Assert.That((IsAttacking(game, attacker), IsAttacking(game, other), attacker.HasKeyword(Keyword.Flying), game.Player(0).Hand.Count), Is.EqualTo((false, true, false, hand + 2)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(FindAttackError(game, 1, (attacker, At(0))), Is.Not.Null);
        }

        [Test]
        public void AgilityBobbleheadHelpsAsManyAsThereAre()
        {
            var game = Start();
            var bobblehead = game.Put(0, Real("Agility Bobblehead"));
            game.Put(0, Real("Endurance Bobblehead"));
            var first = game.Put(0, TestGame.Bear);
            var second = game.Put(0, TestGame.Bear);
            var slow = game.Put(1, TestGame.Bear);
            var fast = game.Put(1, MockDecks.Creature("Fast", "{R}", "Goblin", 1, 1, "Haste"));
            second.SummoningSickness = true;
            game.GiveMana(0, "GGG");
            game.Use(0, bobblehead, "Up to X", On(first), On(second));
            game.ResolveStack();
            game.Attack((first, At(1)), (second, At(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(slow.InstanceId, first.InstanceId))), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(fast.InstanceId, second.InstanceId))), Is.Null);
        }

        [Test]
        public void EnduranceBobbleheadIsASorcery()
        {
            var game = Start();
            var bobblehead = game.Put(0, Real("Endurance Bobblehead"));
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "GGG");
            game.Use(0, bobblehead, "Up to X", On(bear));
            Assert.That(CanUse(game, 0, bobblehead), Is.False);
            game.ResolveStack();
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((3, true)));
        }

        [Test]
        public void GavelOfTheRighteousEquipsForACounter()
        {
            var game = Start();
            var gavel = game.Put(0, Real("Gavel of the Righteous"));
            var bear = game.Put(0, TestGame.Bear);
            Assert.That(CanUse(game, 0, gavel), Is.False, "no counter and no mana");
            Add(game, gavel, "charge", 4);
            game.Submit(new ActivateAbility(0, gavel.InstanceId, gavel.Effective.Activated.ToList().FindIndex(a => a.Cost.Mana == null), new[] { On(bear) }));
            game.Choose(0);
            game.ResolveStack();
            Assert.That((bear.Power, bear.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((5, false)), "three counters are left");
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((6, true)));
        }

        [Test]
        public void ProgenitorsIconGivesFlashToOneSpell()
        {
            var game = Start();
            var icon = game.Resolve(0, Real("Progenitor's Icon"), "GGG");
            game.Say("Bear");
            icon.IsTapped = false;
            game.Use(0, icon, "The next spell");
            game.ResolveStack();
            var bears = Put(game, 0, 2, _ => TestGame.Bear, ZoneType.Hand);
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.GiveMana(0, "GGGG");
            Assert.That((CanPlay(game, 0, elf), CanPlay(game, 0, bears[0])), Is.EqualTo((false, true)));
            game.Submit(new CastSpell(0, bears[0].InstanceId));
            game.ResolveStack();
            game.GiveMana(0, "GGGG");
            Assert.That(CanPlay(game, 0, bears[1]), Is.False, "only the next one");
        }

        [Test]
        public void BiggerOnTheInsideGivesTheNextSpellCascade()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            Effects(game).Attach(game.Put(0, Real("Bigger on the Inside")).InstanceId, land.InstanceId);
            var ability = land.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("two mana"));
            game.Submit(new ActivateAbility(0, land.InstanceId, ability, new[] { At(0) }));
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            var healing = game.PutOnTop(0, Healing);
            game.GiveMana(0, "GG");
            game.Cast(0, TestGame.Bear, "");
            Finish(game);
            Assert.That((healing.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 43)));
        }

        [Test]
        public void DoorsOfDurinBringACreatureIntoTheAttack()
        {
            var game = Start();
            game.Put(0, Real("Doors of Durin"));
            var dwarf = game.Put(0, Creature("Dwarf", "{R}", 1, 1, "Dwarf"));
            var giant = game.PutOnTop(0, Creature("Giant", "{7}", 7, 7));
            game.Attack((dwarf, At(1)));
            game.PassAround();
            for (var i = 0; i < 6 && giant.Zone == ZoneType.Library && game.State.PendingChoice != null; i++) game.Choose(game.Options.FindIndex(o => o.Contains("Keep") || o.Contains("top") || o.Contains("Yes") || o.Contains("Reveal")) is var at && at >= 0 ? at : 0);
            Finish(game);
            Assert.That((giant.Zone, giant.IsTapped, IsAttacking(game, giant), giant.HasKeyword(Keyword.Trample), giant.HasKeyword(Keyword.Hexproof)), Is.EqualTo((ZoneType.Battlefield, true, true, true, false)));
        }

        [Test]
        public void TelepathyShowsTheHandsOfOpponents()
        {
            var game = Start();
            Assert.That(game.State.IsHandRevealed(1), Is.False);
            game.Put(0, Real("Telepathy"));
            Assert.That(game.State.Players.Select(p => game.State.IsHandRevealed(p.PlayerId)), Is.EqualTo(new[] { false, true, true, true }));
            game.Put(0, Bolt, ZoneType.Hand);
            game.Put(1, Rock, ZoneType.Hand);
            game.Put(1, Bolt, ZoneType.Hand);
            var (yours, theirs) = (new Table3D.TableView(game.State, 0), new Table3D.TableView(game.State, 1));
            Assert.That((yours.Seats[1].Details, yours.Seats[0].Details, theirs.Seats[0].Details), Is.EqualTo(("Hand: Rock / Bolt", "", "")), "nobody but the opponents shows a hand");
        }

        [Test]
        public void TheKamiWarEndsAsADragon()
        {
            var game = Start();
            var first = game.Put(1, TestGame.Bear);
            var second = game.Put(1, Creature("Ox", "{G}", 2, 2));
            var war = game.Resolve(0, Faces("The Kami War"), "WUBRGG");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            game.ResolveStack();
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(second.Zone, Is.Not.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That((war.Name, war.Effective.Colors.Count), Is.EqualTo(("O-Kagachi Made Manifest", 5)));
            war.SummoningSickness = false;
            foreach (var card in game.Player(0).Graveyard.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var buried = game.Put(0, Creature("Whale", "{4}", 4, 4), ZoneType.Graveyard);
            game.Attack((war, At(2)));
            Finish(game);
            Assert.That((buried.Zone, war.Power), Is.EqualTo((ZoneType.Hand, 10)));
        }

        [Test]
        public void ThaumaticCompassTurnsIntoALandThatStopsAttackers()
        {
            var game = Start();
            var compass = game.Put(0, Faces("Thaumatic Compass"));
            Put(game, 0, 7, _ => TestGame.Forest);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(compass.Name, Is.EqualTo("Spires of Orazca"));
            var bear = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((bear, At(0)));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Use(0, compass, "Untap target attacking", On(bear));
            game.ResolveStack();
            Assert.That((IsAttacking(game, bear), bear.IsTapped), Is.EqualTo((false, false)));
        }

        [Test]
        public void WarsTollTapsAllLandsAndForcesAttacks()
        {
            var game = Start();
            game.Put(0, Real("War's Toll"));
            var lands = Put(game, 1, 3, _ => TestGame.Forest);
            var first = game.Put(1, TestGame.Bear);
            var second = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            TakeMana(game, 1, lands[0]);
            game.ResolveStack();
            Assert.That(lands.All(o => o.IsTapped), Is.True);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(FindAttackError(game, 1), Is.Null, "nobody has to attack");
            Assert.That(FindAttackError(game, 1, (first, At(0))), Is.Not.Null, "but if one does, then all");
            Assert.That(FindAttackError(game, 1, (first, At(0)), (second, At(2))), Is.Null);
        }

        [Test]
        public void RadiantLotusGivesThreeManaForEachArtifact()
        {
            var game = Start();
            var lotus = game.Put(0, Real("Radiant Lotus"));
            game.Put(0, Rock);
            game.AssertRejected(new ActivateAbility(0, lotus.InstanceId, 0, new[] { At(1) }, x: 0), "X");
            game.Submit(new ActivateAbility(0, lotus.InstanceId, 0, new[] { At(1) }, x: 2));
            Finish(game);
            Assert.That((game.Player(1).ManaPool.Total, game.Player(1).ManaPool.Units.Select(u => u.Type).Distinct().Count(), game.Player(0).Graveyard.Count), Is.EqualTo((6, 1, 2)));
        }

        [Test]
        public void InterdimensionalWebWatchPaysForExiledCards()
        {
            var game = Start();
            var bear = game.PutOnTop(0, TestGame.Bear);
            var watch = game.Resolve(0, Real("Interdimensional Web Watch"), "GGGG");
            game.ResolveStack();
            var held = game.Put(0, TestGame.Bear, ZoneType.Hand);
            var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == watch.InstanceId).ToList();
            Assert.That(ability, Is.Not.Empty);
            game.Submit(ability.First());
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, 2)));
            var green = game.Player(0).ManaPool.Units.Any(u => u.Type == ManaType.G);
            if (!green) game.GiveMana(0, "G");
            Assert.That((CanPlay(game, 0, bear), CanPlay(game, 0, held)), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GG");
            Assert.That(CanPlay(game, 0, bear), Is.True, "until the end of your next turn");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GG");
            Assert.That(CanPlay(game, 0, bear), Is.False);
        }

        [Test]
        public void TheRollercrusherRideDoublesNoncombatDamage()
        {
            var game = Start();
            var ride = game.Put(0, Real("The Rollercrusher Ride"), ZoneType.Hand);
            var bears = Put(game, 1, 2, _ => TestGame.Bear);
            game.GiveMana(0, "RRRRR");
            game.Submit(new CastSpell(0, ride.InstanceId, x: 2));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(bears.Select(o => o.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard }));
            game.Put(0, MockDecks.Card("Relic", "{1}", "Artifact Creature — Golem", "", 1, 1), ZoneType.Graveyard);
            game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "three card types");
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(31), "the first Bolt is the fourth");
        }
    }
}

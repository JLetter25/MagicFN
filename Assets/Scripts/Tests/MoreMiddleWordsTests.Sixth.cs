using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards from Ojer Pakpatiq to Combat Calligrapher, read by OracleParser.LateMiddleWords.cs and OracleParser.LateMiddleSentences.cs.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Faces(string name) => RealTwoFacedCards.Real(name);
        private static CardDefinition Growth => MockDecks.Card("Growth", "{G}", "Sorcery", "You gain 1 life.");
        private static CardDefinition Land(string name = "Meadow") => MockDecks.Card(name, "", "Land", "{T}: Add {C}.");
        private static List<CardInstance> Put(TestGame game, int player, int count, Func<int, CardDefinition> card, ZoneType zone = ZoneType.Battlefield) =>
            Enumerable.Range(0, count).Select(i => game.Put(player, card(i), zone)).ToList();

        /// <summary>The commander tax and the like are not what these tests are about, so mana is simply there.</summary>
        private static void Rich(TestGame game, int player) => game.GiveMana(player, "WWWWWUUUUUBBBBBRRRRRGGGGG");

        private static bool HasColor(CardInstance card, ManaType color) => card.Effective.Colors.Contains(color);
        private static bool IsAttacking(TestGame game, CardInstance card) => game.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId) == true;

        // ---------------------------------------------------------------- Cards with two faces

        [Test]
        public void OjerPakpatiqGivesReboundAndComesBackAsALand()
        {
            var game = Start();
            var ojer = game.Put(0, Faces("Ojer Pakpatiq, Deepest Epoch"));
            var healing = game.Cast(0, Healing, "W");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, healing.Zone), Is.EqualTo((43, ZoneType.Exile)), "rebound");
            game.Cast(0, MockDecks.Card("Ruin", "{B}", "Sorcery", "Destroy target permanent."), "B", On(ojer));
            game.ResolveStack();
            Assert.That((ojer.Name, ojer.IsTapped, ojer.GetCounters("time")), Is.EqualTo(("Temple of Cyclical Time", true, 3)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0) Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46), "cast again in the next upkeep");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            TakeMana(game, 0, ojer);
            Assert.That(ojer.GetCounters("time"), Is.EqualTo(2));
        }

        [Test]
        public void RonaTakesACardAtRandomFromWhoeverHurtsHer()
        {
            var game = Start();
            var rona = game.Put(0, Faces("Rona, Herald of Invasion"));
            game.Use(0, rona, "Draw a card");
            game.ResolveStack();
            Finish(game);
            Assert.That(rona.IsTapped, Is.True);
            game.Resolve(0, MockDecks.Card("Queen", "{W}", "Legendary Creature — Human", "", 1, 1), "W");
            game.ResolveStack();
            Assert.That(rona.IsTapped, Is.False, "a legendary spell untaps her");
            game.GiveMana(0, "BUUUUU");
            game.Use(0, rona, "Transform Rona");
            game.Say("Pay all");
            game.ResolveStack();
            Assert.That((rona.Name, rona.Power), Is.EqualTo(("Rona, Tolarian Obliterator", 5)));
            var land = game.Put(1, Land(), ZoneType.Hand);
            game.Pass();
            game.Cast(1, Bolt, "R", On(rona));
            game.ResolveStack("Put it");
            Assert.That((land.Zone, land.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            var growth = game.Put(1, Healing, ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Cast(1, Bolt, "R", On(rona));
            foreach (var card in game.Player(1).Hand.Where(o => o != growth).ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            game.ResolveStack("Cast Healing");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43), "cast by Rona's controller, although it is not their turn");
        }

        [Test]
        public void SlicerIsBorrowedByEachOpponentAndCannotBeSacrificed()
        {
            var game = Start();
            var slicer = game.Put(0, Faces("Slicer, Hired Muscle"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack("Yes");
            Assert.That((slicer.ControllerId, slicer.IsTapped, slicer.Name), Is.EqualTo((1, false, "Slicer, Hired Muscle")));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, MockDecks.Card("Demand", "{B}", "Sorcery", "Sacrifice a creature."), "B");
            Assert.That(slicer.Zone, Is.EqualTo(ZoneType.Battlefield), "it can't be sacrificed this turn");
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(slicer.InstanceId, At(0)))), Is.Not.Null, "it is goaded by player 0");
            game.Attack((slicer, At(2)));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(slicer.ControllerId, Is.EqualTo(0));
            game.ResolveStack("No");
            Assert.That(slicer.Name, Is.EqualTo("Slicer, High-Speed Antagonist"), "converted, because the player did not get it");
        }

        [Test]
        public void RalFlipsACoinForEachSpellInYourTurn()
        {
            var (isBack, isHurt) = (false, false);
            for (var i = 0; i < 40 && !(isBack && isHurt); i++)
            {
                var game = Start(2 + i % 3);
                for (var j = 0; j < i / 3; j++) game.State.Random.Next(6);
                var ral = game.Put(0, Faces("Ral, Monsoon Mage"));
                game.Cast(0, Bolt, "R", At(1));
                game.PassAround();
                if (game.State.PendingChoice != null) game.Say("Yes");
                if (ral.Name == "Ral, Leyline Prodigy")
                {
                    isBack = true;
                    Assert.That(ral.GetCounters(CounterType.Loyalty), Is.EqualTo(3), "2, and one for the Bolt that was cast this turn");
                    game.ResolveStack();
                    Loyalty(game, ral, 0);
                    game.ResolveStack();
                    var second = game.Put(0, MockDecks.Card("Growth", "{1}{G}", "Sorcery", "You gain 1 life."), ZoneType.Hand);
                    game.GiveMana(0, "G");
                    Assert.That(FindError(game, 0, second), Is.Null, "it costs {1} less until your next turn");
                }
                else
                {
                    isHurt = true;
                    Assert.That(game.Player(0).Life, Is.EqualTo(39));
                }
            }
            Assert.That((isBack, isHurt), Is.EqualTo((true, true)));
        }

        [Test]
        public void FetchQuestPutsOneOfTheMilledCardsOntoTheBattlefield()
        {
            var game = Start();
            var giant = game.PutOnTop(0, Creature("Giant", "{7}", 7, 7));
            var bolt = game.PutOnTop(0, Bolt);
            var familiar = game.Put(0, Faces("Bramble Familiar"), ZoneType.Hand);
            game.GiveMana(0, "GGGGGGG");
            game.Submit(new CastSpell(0, familiar.InstanceId, faceIndex: 1));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Bolt")), Is.False, "only creatures, enchantments and lands");
            game.Say("Giant");
            game.ResolveStack();
            Assert.That((giant.Zone, bolt.Zone, familiar.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile)));
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(6));
        }

        [Test]
        public void SorinComesBackAsAPlaneswalkerWhenYouGainedLife()
        {
            var game = Start();
            var sorin = game.Put(0, Faces("Sorin of House Markov"));
            var bear = game.Put(1, TestGame.Bear);
            var angel = game.Put(0, Creature("Angel", "{W}", 4, 4));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.ResolveStack();
            Assert.That(sorin.Name, Is.EqualTo("Sorin of House Markov"), "no life was gained");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, MockDecks.Card("Sip", "{W}", "Instant", "You gain 2 life."), "W");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.ResolveStack();
            Assert.That(sorin.Name, Is.EqualTo("Sorin of House Markov"), "2 life is not enough");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Healing, "W");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.ResolveStack();
            Assert.That((sorin.Name, sorin.GetCounters(CounterType.Loyalty)), Is.EqualTo(("Sorin, Ravenous Neonate", 3)));
            Add(game, sorin, CounterType.Loyalty, 5);
            Loyalty(game, sorin, 2, On(bear));
            game.ResolveStack();
            Assert.That((bear.ControllerId, bear.Effective.HasType("Vampire"), bear.Effective.HasType("Bear"), bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((0, true, true, true)), "the Angel is white");
            Assert.That((angel.Zone == ZoneType.Battlefield), Is.True);
        }

        [Test]
        public void ExpansionCopiesASmallSpellAndExplosionDraws()
        {
            var game = Start();
            var bolt = game.Cast(0, Bolt, "R", At(1));
            var card = game.Put(0, Faces("Expansion"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 0, targets: new[] { On(bolt) }));
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Keep");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            var second = game.Put(0, Faces("Expansion"), ZoneType.Hand);
            game.GiveMana(0, "UURRRRR");
            game.Submit(new CastSpell(0, second.InstanceId, x: 3, faceIndex: 1, targets: new[] { At(2), At(0) }));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, game.Player(0).Hand.Count), Is.EqualTo((37, 3)));
        }

        [Test]
        public void TheLegendOfYangchenExilesWhatEachPlayerChose()
        {
            var game = Start(3);
            var mine = game.Put(0, Creature("Mine", "{4}", 4, 4));
            var small = game.Put(1, TestGame.Bear);
            var first = game.Put(1, Creature("First", "{3}", 3, 3));
            var second = game.Put(2, Creature("Second", "{3}", 3, 3));
            game.Resolve(0, Faces("The Legend of Yangchen"), "WWWWW");
            game.ResolveStack();
            // Everybody chooses among the permanents of the opponents of whoever controls the Saga.
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Any(o => o.Contains("Mine") || o.Contains("Bear")), Is.False);
                Assert.That((first.Zone == ZoneType.Battlefield) && (second.Zone == ZoneType.Battlefield), Is.True, "all are exiled at the same time");
                game.Choose(0);
            }
            Assert.That((first.Zone, second.Zone, mine.Zone, small.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void EleshNornMakesOpponentsPayForDamage()
        {
            var game = Start();
            var norn = game.Put(0, Faces("Elesh Norn"));
            game.Pass();
            game.GiveMana(1, "C");
            game.Cast(1, Bolt, "R", At(0));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "the source's controller may pay");
            game.Say("Don't");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((37, 38)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Put(game, 0, 3, i => Creature("Servant " + i, "{W}", 1, 1));
            game.GiveMana(0, "WWW");
            game.Use(0, norn, "Exile Elesh Norn");
            Finish(game);
            Assert.That(norn.Name, Is.EqualTo("The Argent Etchings"));
            Assert.That(game.Player(0).Battlefield.Count(o => o.IsToken && o.IsCreature), Is.EqualTo(5), "five Incubators, transformed");
        }

        [Test]
        public void AjaniNeedsAnotherCatToDie()
        {
            var game = Start();
            var ajani = game.Resolve(0, Faces("Ajani, Nacatl Pariah"), "WW");
            game.ResolveStack();
            var cat = game.Named(0, "Cat Warrior").Single();
            game.Cast(0, Doom, "B", On(cat));
            game.ResolveStack("Yes");
            Assert.That((ajani.Name, ajani.GetCounters(CounterType.Loyalty)), Is.EqualTo(("Ajani, Nacatl Avenger", 3)));
            game.Put(0, Creature("Red", "{R}", 1, 1));
            Loyalty(game, ajani, 1);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "the target is chosen when you do");
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.Label.Contains(game.Player(1).Name)));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38), "the red creature and the new token");
            Assert.That(game.State.History.Last(e => e.Type == TriggerType.DealsDamage).Card, Is.SameAs(ajani), "he, and not the token, deals the damage");
        }

        [Test]
        public void GristCountsWhatComesFromTheGraveyard()
        {
            var game = Start();
            var grist = game.Put(0, Faces("Grist, Voracious Larva"));
            game.Resolve(0, TestGame.Bear, "GG");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null, "it was cast from the hand");
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Resolve(0, MockDecks.Card("Raise", "{B}", "Sorcery", "Return target creature card from your graveyard to the battlefield."), "B", On(bear));
            game.ResolveStack("Pay {G}");
            game.ResolveStack();
            Assert.That(grist.Name, Is.EqualTo("Grist, the Plague Swarm"));
            Add(game, grist, CounterType.Loyalty, 5);
            Put(game, 0, 2, i => Creature("Giant " + i, "{3}{W}", 5, 5, "Giant"), ZoneType.Graveyard);
            Loyalty(game, grist, 2);
            game.ResolveStack();
            var copies = game.Player(0).Battlefield.Where(o => o.IsToken).ToList();
            Assert.That(copies.Select(o => (o.Name, o.Power, o.Effective.HasType("Insect"), o.Effective.HasType("Giant"), HasColor(o, ManaType.B), HasColor(o, ManaType.G), HasColor(o, ManaType.W))),
                Is.EquivalentTo(new[] { ("Giant 0", 1, true, false, true, true, false), ("Giant 1", 1, true, false, true, true, false) }));
        }

        // ---------------------------------------------------------------- Instants and sorceries

        [Test]
        public void InvigorateGivesLifeInsteadOfMana()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var spell = game.Put(0, Real("Invigorate"), ZoneType.Hand);
            Assert.That(CanPlay(game, 0, spell), Is.False, "there is no Forest");
            game.Put(0, TestGame.Forest);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) }));
            Assert.That(game.Options.Take(3), Is.EqualTo(new[] { "P1 gains 3 life", "P2 gains 3 life", "P3 gains 3 life" }));
            game.Choose(1);
            game.ResolveStack();
            Assert.That((bear.Power, game.Player(2).Life), Is.EqualTo((6, 43)));
        }

        [Test]
        public void NissasPilgrimageFindsThreeWithSpellMastery()
        {
            foreach (var isMaster in new[] { false, true })
            {
                var game = Start();
                if (isMaster) Put(game, 0, 2, _ => Bolt, ZoneType.Graveyard);
                game.Resolve(0, Real("Nissa's Pilgrimage"), "GGG");
                Finish(game);
                Assert.That((game.Named(0, "Forest").Count, game.Named(0, "Forest").All(f => f.IsTapped), game.Player(0).Hand.Count(o => o.Name == "Forest")), Is.EqualTo((1, true, isMaster ? 2 : 1)));
            }
        }

        [Test]
        public void IllusionistsGambitSendsTheAttackersToSomebodyElse()
        {
            var game = Start();
            var gambit = game.Put(1, Real("Illusionist's Gambit"), ZoneType.Hand);
            game.GiveMana(1, "UUUU");
            Assert.That(FindError(game, 1, gambit), Is.Not.Null);
            var first = game.Put(0, Creature("First", "{G}", 2, 2));
            var second = game.Put(0, Creature("Second", "{G}", 2, 2));
            game.Attack((first, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.GiveMana(1, "UUUU");
            game.Pass();
            game.Submit(new CastSpell(1, gambit.InstanceId));
            game.ResolveStack();
            Assert.That((IsAttacking(game, first), first.IsTapped), Is.EqualTo((false, false)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0)), Is.Not.Null, "it has to attack");
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new AttackDeclaration(first.InstanceId, At(1)))), Is.Not.Null, "but not that player");
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new AttackDeclaration(first.InstanceId, At(2)), new AttackDeclaration(second.InstanceId, At(1)))), Is.Null, "other creatures may");
        }

        [Test]
        public void NahirisLithoformingReplacesLands()
        {
            var game = Start();
            var lands = Put(game, 0, 3, i => Land("Meadow " + i));
            var spell = game.Put(0, Real("Nahiri's Lithoforming"), ZoneType.Hand);
            game.GiveMana(0, "RRRR");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2));
            game.ResolveStack();
            Finish(game);
            Assert.That((lands.Count(l => (l.Zone == ZoneType.Battlefield)), game.Player(0).Hand.Count), Is.EqualTo((1, 2)));
            var more = Put(game, 0, 4, i => Land("Island " + i), ZoneType.Hand);
            foreach (var land in more.Take(3)) game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(more.Take(3).All(l => l.IsTapped), Is.True);
            Assert.That(CanPlay(game, 0, more[3]), Is.False, "one normally, and two more");
        }

        [Test]
        public void InvokeCalamityCastsTwoSpellsOneAfterTheOther()
        {
            var game = Start();
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            var big = game.Put(0, MockDecks.Card("Big Healing", "{5}{W}", "Sorcery", "You gain 6 life."), ZoneType.Hand);
            var five = game.Put(0, MockDecks.Card("Five Healing", "{4}{W}", "Sorcery", "You gain 5 life."), ZoneType.Hand);
            var calamity = game.Resolve(0, Real("Invoke Calamity"), "RRRRR");
            game.Say("Bolt");
            game.Say(game.Player(2).Name);
            Assert.That(game.Options.Any(o => o.Contains("Big")), Is.False, "only 5 of the 6 are left");
            game.Say("Five");
            game.ResolveStack();
            Assert.That((game.Player(2).Life, game.Player(0).Life), Is.EqualTo((37, 45)));
            Assert.That((bolt.Zone, five.Zone, big.Zone, calamity.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Hand, ZoneType.Exile)));
        }

        [Test]
        public void SearchForGloryCountsSnowMana()
        {
            var game = Start();
            var peak = game.Put(0, MockDecks.Card("Peak", "", "Snow Land", "{T}: Add {W}."));
            var queen = game.PutOnTop(0, MockDecks.Card("Queen", "{W}", "Legendary Creature — Human", "", 2, 2));
            game.PutOnTop(0, TestGame.Bear);
            TakeMana(game, 0, peak);
            game.Resolve(0, Real("Search for Glory"), "WW");
            Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
            game.Say("Queen");
            game.ResolveStack();
            Assert.That((queen.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 41)));
        }

        [Test]
        public void FoilCostsAnIslandAndAnotherCard()
        {
            var game = Start();
            var foil = game.Put(1, Real("Foil"), ZoneType.Hand);
            var island = game.Put(1, MockDecks.BasicLand('U'), ZoneType.Hand);
            var bolt = game.Cast(0, Bolt, "R", At(1));
            game.Pass();
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == foil.InstanceId), Is.False, "the Island alone is not enough");
            var other = game.Put(1, TestGame.Bear, ZoneType.Hand);
            var cast = LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().First(a => a.CardId == foil.InstanceId);
            game.Submit(new CastSpell(1, foil.InstanceId, option: cast.Option, targets: new[] { On(bolt) }));
            Finish(game);
            game.ResolveStack();
            Assert.That((island.Zone, other.Zone, bolt.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, 40)));
        }

        [Test]
        public void AangsJourneyFindsAShrineWhenKicked()
        {
            var game = Start();
            var shrine = game.PutOnTop(0, MockDecks.Card("Quiet Shrine", "{W}", "Legendary Enchantment — Shrine", ""));
            game.Resolve(0, Real("Aang's Journey"), "WW");
            Assert.That(game.Options.Any(o => o.Contains("Shrine")), Is.False);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count(o => o.Effective.HasType("Land"))), Is.EqualTo((42, 1)));
            var second = game.Put(0, Real("Aang's Journey"), ZoneType.Hand);
            game.GiveMana(0, "WWWW");
            game.Submit(new CastSpell(0, second.InstanceId, option: "Kicker"));
            game.PassAround();
            Finish(game);
            Assert.That((shrine.Zone, game.Player(0).Hand.Count(o => o.Effective.HasType("Land"))), Is.EqualTo((ZoneType.Hand, 2)));
        }

        // ---------------------------------------------------------------- Planeswalkers

        [Test]
        public void AminatouTurnsTheTable()
        {
            var game = Start(3);
            var aminatou = game.Put(0, Real("Aminatou, the Fateshifter"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(i, Creature("Bear " + i, "{G}", 2, 2))).ToList();
            var land = game.Put(1, TestGame.Forest);
            Add(game, aminatou, CounterType.Loyalty, 4);
            Loyalty(game, aminatou, 2);
            game.ResolveStack("Left");
            var left = game.State.TurnOrderFrom(1).First().PlayerId;
            Assert.That(bears[left].ControllerId, Is.EqualTo(0), "each player gets what the player to the left has");
            Assert.That((bears[0].ControllerId != 0, aminatou.ControllerId, land.ControllerId), Is.EqualTo((true, 0, 1)));
        }

        [Test]
        public void LolthsEmblemRaisesTheLossToEight()
        {
            var game = Start();
            var lolth = game.Put(0, Real("Lolth, Spider Queen"));
            Add(game, lolth, CounterType.Loyalty, 4);
            Loyalty(game, lolth, 2);
            game.ResolveStack();
            var bear = game.Put(0, TestGame.Bear);
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(32));
        }

        [Test]
        public void TeferiUntapsAndDrawsDuringTheTurnsOfOpponents()
        {
            var game = Start();
            var teferi = game.Put(0, Real("Teferi, Who Slows the Sunset"));
            var mine = game.Put(0, TestGame.Bear);
            var land = game.Put(1, TestGame.Forest);
            mine.IsTapped = true;
            Loyalty(game, teferi, 0, GameTarget.None, On(mine), On(land));
            game.ResolveStack();
            Assert.That((mine.IsTapped, land.IsTapped, game.Player(0).Life), Is.EqualTo((false, true, 42)));
            Add(game, teferi, CounterType.Loyalty, 5);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Loyalty(game, teferi, 2);
            game.ResolveStack();
            mine.IsTapped = true;
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(mine.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void KayaDoublesTokensUntilTheEndOfTheTurn()
        {
            var game = Start();
            var kaya = game.Put(0, Real("Kaya, Geist Hunter"));
            var squad = MockDecks.Card("Squad", "{W}", "Sorcery", "Create a 1/1 white Soldier creature token.");
            Loyalty(game, kaya, 1);
            game.ResolveStack();
            game.Resolve(0, squad, "W");
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, squad, "W");
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(3));
            Add(game, kaya, CounterType.Loyalty, 5);
            Put(game, 1, 3, _ => Bolt, ZoneType.Graveyard);
            var buried = game.State.Players.Sum(p => p.Graveyard.Count);
            Loyalty(game, kaya, 2);
            game.ResolveStack();
            Assert.That((game.Named(0, "Spirit").Count, game.State.Players.Sum(p => p.Graveyard.Count)), Is.EqualTo((buried + 1, 0)), "and Kaya herself, who has no loyalty left");
        }

        [Test]
        public void JeskaTriplesCombatDamageToOpponents()
        {
            var game = Start();
            var commander = game.Put(0, Creature("Captain", "{G}", 2, 2), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, commander.InstanceId));
            game.ResolveStack();
            var jeska = game.Resolve(0, Real("Jeska, Thrice Reborn"), "RRR");
            Assert.That(jeska.GetCounters(CounterType.Loyalty), Is.EqualTo(1), "a commander was cast once");
            commander.SummoningSickness = false;
            Loyalty(game, jeska, 0, On(commander));
            game.ResolveStack();
            game.Fight(commander, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
        }

        // ---------------------------------------------------------------- Creatures

        [Test]
        public void TheDragonOfANestingDragonHatches()
        {
            var game = Start();
            game.Put(0, Real("Nesting Dragon"));
            var land = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            var egg = game.Named(0, "Dragon Egg").Single();
            Assert.That((egg.Power, egg.Toughness, egg.HasKeyword(Keyword.Defender)), Is.EqualTo((0, 2, true)));
            game.Cast(0, Doom, "B", On(egg));
            game.ResolveStack();
            var dragon = game.Named(0, "Dragon").Single();
            game.GiveMana(0, "R");
            game.Use(0, dragon, "+1/+0");
            game.ResolveStack();
            Assert.That((dragon.Power, dragon.Toughness, dragon.HasKeyword(Keyword.Flying)), Is.EqualTo((3, 2, true)));
        }

        [Test]
        public void RoseRoomTreasurerPaysFromTheThirdTimeOn()
        {
            var game = Start();
            game.Put(0, Real("Rose Room Treasurer"));
            for (var i = 0; i < 2; i++) 
            {
                game.Resolve(0, Creature("Guest " + i, "{G}", 1, 1), "G");
                game.ResolveStack();
            }
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(2));
            game.Resolve(0, Creature("Guest", "{G}", 1, 1), "G");
            game.GiveMana(0, "RRR");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Say("3");
            if (game.State.PendingChoice != null && game.Options[0].StartsWith("Pay")) game.Choose(0);
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say(game.Player(1).Name);
            game.ResolveStack();
            Assert.That((game.Named(0, "Treasure").Count, game.Player(1).Life), Is.EqualTo((2, 37)));
        }

        [Test]
        public void NehebKeepsHisManaUntilTheEndOfTheTurn()
        {
            var game = Start();
            var neheb = game.Put(0, Real("Neheb, Dreadhorde Champion"));
            Put(game, 0, 3, _ => TestGame.Bear, ZoneType.Hand);
            game.Fight(neheb, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            var hand = game.Player(0).Hand.Count;
            game.Say("Bear", "Bear", "No more");
            game.ResolveStack();
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Hand.Count), Is.EqualTo((2, hand)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void AlaniaCopiesTheFirstSpellOfEachKind()
        {
            var game = Start();
            game.Put(0, Real("Alania, Divergent Storm"));
            game.Cast(0, Bolt, "R", At(1));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.LessThanOrEqualTo(37));
            Assert.That(game.State.Players.Skip(1).Sum(p => 40 - p.Life), Is.EqualTo(6), "the Bolt and its copy");
            Assert.That(game.State.Players.Skip(1).Sum(p => p.Hand.Count), Is.EqualTo(1), "one opponent drew a card");
            game.Cast(0, Bolt, "R", At(1));
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "it was the second instant");
            game.ResolveStack();
            var life = game.Player(0).Life;
            game.Cast(0, Growth, "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(life + 2), "the first sorcery");
        }

        [Test]
        public void ChaosDragonDoesNotAttackWhoRolledHighest()
        {
            var isKept = false;
            for (var i = 0; i < 12 && !isKept; i++)
            {
                var game = Start(2 + i % 3);
                for (var j = 0; j < i; j++) game.State.Random.Next(6);
                var dragon = game.Put(0, Real("Chaos Dragon"));
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                var allowed = game.State.Players.Skip(1).Where(p => ActionRules.GetError(game.State, new DeclareAttackers(0, new AttackDeclaration(dragon.InstanceId, At(p.PlayerId)))) == null).ToList();
                isKept |= allowed.Count < game.State.Players.Count - 1;
                if (allowed.Count > 0) Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0)), Is.Not.Null, "it attacks if able");
            }
            Assert.That(isKept, Is.True);
        }

        [Test]
        public void BlastFurnaceHellkiteTakesTheManaOfAnArtifact()
        {
            var game = Start();
            var golem = game.Put(0, MockDecks.Card("Golem", "{5}{R}", "Artifact Creature — Golem", "", 5, 5));
            var hellkite = game.Put(0, Real("Blast-Furnace Hellkite"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            for (var i = 0; i < 4 && game.State.PriorityPlayerId != 0; i++) game.Pass();
            game.GiveMana(0, "RRR");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().FirstOrDefault(a => a.CardId == hellkite.InstanceId);
            Assert.That(cast, Is.Not.Null, "{7}{R}{R} minus {5}{R}, and at any time");
            game.Submit(cast);
            Finish(game);
            Assert.That((golem.Zone, hellkite.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 0)));
            var bear = game.Put(1, TestGame.Bear);
            game.Fight(bear, At(2));
            Assert.That(bear.HasKeyword(Keyword.DoubleStrike), Is.True, "it attacks an opponent of its controller");
        }

        [Test]
        public void VizierOfManyFacesIsAZombieOnlyAfterEmbalm()
        {
            var game = Start();
            game.Put(1, Creature("Giant", "{3}{G}", 5, 5, "Giant"));
            var vizier = game.Resolve(0, Real("Vizier of Many Faces"), "UUUU");
            game.Say("Giant");
            Assert.That((vizier.Name, vizier.Power, vizier.Effective.HasType("Zombie"), HasColor(vizier, ManaType.G)), Is.EqualTo(("Giant", 5, false, true)));
            game.Cast(0, Doom, "B", On(vizier));
            game.ResolveStack();
            game.GiveMana(0, "UUUUU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == vizier.InstanceId));
            game.ResolveStack("Giant");
            var token = game.Player(0).Battlefield.Single(o => o.IsToken);
            Assert.That((token.Name, token.Power, token.Effective.HasType("Zombie"), token.Effective.HasType("Giant"), HasColor(token, ManaType.W), HasColor(token, ManaType.G), token.ManaValue),
                Is.EqualTo(("Giant", 5, true, true, true, false, 0)));
        }

        [Test]
        public void HordewingSkaabCountsTheOpponentsThatWereHurt()
        {
            var game = Start();
            var skaab = game.Put(0, Real("Hordewing Skaab"));
            var zombie = game.Put(0, Creature("Zombie", "{B}", 2, 2, "Zombie"));
            Assert.That(zombie.HasKeyword(Keyword.Flying), Is.True);
            game.Attack((skaab, At(1)), (zombie, At(2)));
            while (game.State.PendingChoice == null) game.Pass();
            game.Say("Yes");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((0, 2)));
        }

        [Test]
        public void BrightglassGearhulkFindsTwoSmallCards()
        {
            var game = Start();
            var elf = game.PutOnTop(0, Creature("Elf", "{G}", 1, 1, "Elf"));
            var charm = game.PutOnTop(0, MockDecks.Card("Charm", "{1}", "Artifact", ""));
            var ox = game.PutOnTop(0, Creature("Ox", "{1}{G}", 2, 2, "Ox"));
            game.Resolve(0, Real("Brightglass Gearhulk"), "GGWW");
            game.ResolveStack("Yes");
            Assert.That(game.Options.Any(o => o.Contains("Ox")), Is.False);
            game.Say("Elf", "Charm");
            game.ResolveStack();
            Assert.That((elf.Zone, charm.Zone, ox.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, ZoneType.Library)));
        }

        [Test]
        public void AoCountsTotalManaValue()
        {
            var game = Start();
            var ao = game.Put(0, Real("Ao, the Dawn Sky"));
            var three = game.PutOnTop(0, Creature("Three", "{3}", 3, 3));
            var two = game.PutOnTop(0, Creature("Two", "{2}", 2, 2));
            var one = game.PutOnTop(0, Creature("One", "{1}", 1, 1));
            game.Cast(0, Doom, "B", On(ao));
            game.PassAround();
            game.ResolveStack("Look at the top seven", "Three");
            Assert.That(game.State.PendingChoice != null && game.Options.Any(o => o.Contains("Two")), Is.False, "3 and 2 are more than 4");
            game.Say("One");
            Finish(game);
            Assert.That((three.Zone, two.Zone, one.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library, ZoneType.Battlefield)));
        }

        [Test]
        public void KatildasHumansMakeManaOfTheirColors()
        {
            var game = Start();
            game.Put(0, Real("Katilda, Dawnhart Prime"));
            var human = game.Put(0, Creature("Scout", "{R}{G}", 1, 1, "Human"));
            game.Put(0, TestGame.Bear);
            var colors = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == human.InstanceId).ToList();
            Assert.That(colors.Count, Is.EqualTo(2), "red or green");
            TakeMana(game, 0, human);
            Assert.That(new[] { ManaType.R, ManaType.G }, Does.Contain(game.Player(0).ManaPool.Units.Single().Type));
        }

        [Test]
        public void DisplacedDinosaursChangesHistoricPermanentsAsTheyEnter()
        {
            var game = Start();
            game.Put(0, Real("Displaced Dinosaurs"));
            game.Put(0, MockDecks.Card("Watcher", "{G}", "Enchantment", "Whenever a creature you control with power 7 or greater enters, you gain 7 life."));
            var rock = game.Resolve(0, Rock, "GG");
            game.ResolveStack();
            Assert.That((rock.IsCreature, rock.Power, rock.Effective.HasType("Artifact"), rock.Effective.HasType("Dinosaur"), game.Player(0).Life), Is.EqualTo((true, 7, true, true, 47)));
            var bear = game.Resolve(0, TestGame.Bear, "GG");
            Assert.That(bear.Power, Is.EqualTo(2), "it is not historic");
        }

        [Test]
        public void FaramirLooksAtTheTurnOfTheChosenPlayer()
        {
            foreach (var isAttacked in new[] { false, true })
            {
                var game = Start(2);
                game.Put(0, Real("Faramir, Prince of Ithilien"));
                var bear = game.Put(1, TestGame.Bear);
                game.AdvanceTo(TurnStep.EndStep, 0);
                game.ResolveStack();
                Finish(game);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var hand = game.Player(0).Hand.Count;
                if (isAttacked) game.Attack((bear, At(0)));
                game.AdvanceTo(TurnStep.EndStep, 1);
                game.ResolveStack();
                Assert.That((game.Player(0).Hand.Count - hand, game.Named(0, "Human Soldier").Count), Is.EqualTo(isAttacked ? (0, 3) : (1, 0)));
            }
        }

        [Test]
        public void BreechesPlaysTheCardsOfThoseWhoWereHurt()
        {
            var game = Start();
            var breeches = game.Put(0, Real("Breeches, Brazen Plunderer"));
            var healing = game.PutOnTop(1, Healing);
            game.Fight(breeches, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(healing.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, healing), Is.True, "with mana of any color");
            game.Submit(new CastSpell(0, healing.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void CombatCalligrapherGivesInklingsToWhoAttacksYourOpponents()
        {
            var game = Start();
            game.Put(0, Real("Combat Calligrapher"));
            var bear = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((bear, At(2)));
            game.ResolveStack();
            var inkling = game.Named(1, "Inkling").Single();
            Assert.That((inkling.IsTapped, IsAttacking(game, inkling), inkling.HasKeyword(Keyword.Flying)), Is.EqualTo((true, true, true)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            inkling = game.Named(1, "Inkling").First();
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(inkling.InstanceId, At(0)))), Is.Not.Null, "Inklings cannot attack its controller");
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(inkling.InstanceId, At(2)))), Is.Null);
        }

        // ---------------------------------------------------------------- Artifacts and enchantments

        [Test]
        public void OublietteKeepsACreaturePhasedOut()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var oubliette = game.Resolve(0, Real("Oubliette"), "BBB");
            game.ResolveStack();
            Assert.That((bear.Zone == ZoneType.PhasedOut, bear.IsTapped), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(bear.Zone == ZoneType.PhasedOut, Is.True, "not even in its controller's untap step");
            game.Cast(1, Doom, "B", On(oubliette));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)), "it is tapped as it phases in");
        }

        [Test]
        public void KarmicJusticeDestroysSomethingOfWhoDestroyed()
        {
            var game = Start();
            var justice = game.Put(0, Real("Karmic Justice"));
            var rock = game.Put(0, Rock);
            var land = game.Put(1, TestGame.Forest);
            game.Pass();
            game.Cast(1, Doom, "B", On(rock));
            Finish(game);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Graveyard));
            var other = game.Put(1, TestGame.Forest);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Cast(1, Doom, "B", On(justice));
            game.ResolveStack();
            Finish(game);
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Graveyard), "also for itself");
        }

        [Test]
        public void SolarArrayGivesSunburstToTheNextArtifact()
        {
            var game = Start();
            var array = game.Put(0, Real("Solar Array"));
            TakeMana(game, 0, array);
            var golem = game.Cast(0, MockDecks.Card("Golem", "{4}", "Artifact Creature — Golem", "", 1, 1), "WUB");
            game.ResolveStack();
            Assert.That(Counters(golem), Is.InRange(3, 4), "one for each color that was spent");
            var rock = game.Resolve(0, Rock, "WU");
            Assert.That(rock.Counters.Count, Is.Zero, "only the next one");
        }

        [Test]
        public void MaximumCarnageMakesCreaturesAttackOthers()
        {
            var game = Start();
            game.Resolve(0, Real("Maximum Carnage"), "RRRRR");
            game.ResolveStack();
            var bear = game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1)), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(0)))), Is.Not.Null);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, At(2))));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(3).Life), Is.EqualTo((35, 35)));
        }

        [Test]
        public void LuxiorTurnsAPlaneswalkerIntoACreature()
        {
            var game = Start();
            var luxior = game.Put(0, Real("Luxior, Giada's Gift"));
            var kaya = game.Put(0, Real("Kaya, Geist Hunter"));
            Assert.That(CanUse(game, 0, luxior, "Equip planeswalker"), Is.False, "it costs {1}");
            game.GiveMana(0, "W");
            game.Use(0, luxior, "Equip planeswalker", On(kaya));
            game.ResolveStack();
            Assert.That((kaya.IsCreature, kaya.Effective.HasType("Planeswalker"), kaya.Power, kaya.Toughness), Is.EqualTo((true, false, 3, 3)), "three loyalty counters");
            Effects(game).DealDamage(luxior.InstanceId, On(kaya), 1);
            Assert.That(kaya.GetCounters(CounterType.Loyalty), Is.EqualTo(3), "it is no planeswalker, so damage takes no counters");
            Assert.That(CanUse(game, 0, kaya), Is.True, "its abilities still work");
        }

        [Test]
        public void TheGoldenThroneSavesYouOnce()
        {
            var game = Start();
            var throne = game.Put(0, Real("The Golden Throne"));
            game.Player(0).Life = 2;
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, throne.Zone, game.State.LivingPlayers.Count()), Is.EqualTo((1, ZoneType.Exile, 4)));
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.State.LivingPlayers.Count(), Is.EqualTo(3));
        }

        [Test]
        public void UrabraskReplacesTheNextDraw()
        {
            var game = Start();
            game.Put(0, Real("Urabrask, Heretic Praetor"));
            var top = game.PutOnTop(1, TestGame.Forest);
            var hand = game.Player(1).Hand.Count;
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((top.Zone, game.Player(1).Hand.Count, CanPlay(game, 1, top)), Is.EqualTo((ZoneType.Exile, hand, true)));
            game.Resolve(1, MockDecks.Card("Insight", "{U}", "Sorcery", "Draw a card."), "U");
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand + 1), "only the next draw");
        }

        [Test]
        public void SotheraReturnsACreatureWithTwoCounters()
        {
            var game = Start(2);
            var sothera = game.Put(0, Real("Sothera, the Supervoid"));
            var mine = game.Put(0, TestGame.Bear);
            var giant = game.Put(1, Creature("Giant", "{5}", 5, 5));
            game.Cast(0, Doom, "B", On(mine));
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((sothera.Zone, giant.Zone, giant.ControllerId, giant.Power), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 0, 7)));
        }

        [Test]
        public void PossibilityStormExchangesASpell()
        {
            var game = Start();
            game.Put(0, Real("Possibility Storm"));
            var healing = game.PutOnTop(0, Healing);
            game.PutOnTop(0, TestGame.Forest);
            var exiled = game.Player(0).Exile.Count;
            var bolt = game.Cast(0, Bolt, "R", At(1));
            game.PassAround();
            game.Say("Cast Healing");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((40, 43)), "the instant from the library, and not the Bolt");
            Assert.That((bolt.Zone, healing.Zone), Is.EqualTo((ZoneType.Library, ZoneType.Graveyard)));
            Assert.That(game.Player(0).Exile.Count, Is.EqualTo(exiled), "the Forest is in the library, too");
        }
    }
}

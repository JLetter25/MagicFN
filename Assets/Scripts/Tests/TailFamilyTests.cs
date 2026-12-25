using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Kinds of sentences that kept many popular cards from working, with the official text of cards that have them.</summary>
    public sealed class TailFamilyTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        // ---------------------------------------------------------------- Mechanics

        [Test]
        public void EndureIsCountersOrASpirit()
        {
            var game = Start();
            var anafenza = game.Put(0, Real("Anafenza, Unyielding Lineage"));
            foreach (var answer in new[] { "Put 2", "Create a 2/2" })
            {
                game.Engine.MoveCard(game.Put(0, TestGame.Bear), ZoneType.Graveyard);
                game.PassAround();
                game.Say(answer);
            }
            Assert.That((anafenza.Power, game.Named(0, "Spirit").Single().Power), Is.EqualTo((4, 2)));
        }

        [Test]
        public void AnIncubatorTransformsIntoAnArtifactCreature()
        {
            var game = Start();
            game.Resolve(0, Real("Phyrexian Awakening"), "CCW");
            game.ResolveStack();
            var token = game.Named(0, "Incubator").Single();
            Assert.That((token.IsCreature, token.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((false, 4)));
            game.GiveMana(0, "CC");
            game.Use(0, token, "{2}: Transform");
            game.ResolveStack();
            Assert.That((token.IsCreature, token.Power, token.Toughness, token.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, 4, 4, true)));
        }

        [Test]
        public void RecruitGivesASoldierOnlyForANonlandCard()
        {
            var game = Start();
            game.Put(0, Real("The Queen of Dale"));
            game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.PutOnTop(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            foreach (var card in game.Player(0).Hand.Where(c => c.Name != "Bear").ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Cast(1, Bolt, "R", GameTarget.Player(2));
            game.ResolveStack("Discard Bear");
            Assert.That(game.Named(0, "Human Soldier").Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Limits and costs

        [Test]
        public void ASpellFromYourHandIsFreeOnceEachTurn()
        {
            var game = Start();
            var foretold = game.Put(0, Real("As Foretold"));
            ((IGameEffects)game.Engine).AddCounters(foretold.InstanceId, "time", 2);
            var (small, second, large) = (game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(0, Creature("Ox", "{3}", 3, 3), ZoneType.Hand));
            bool CanCast(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            Assert.That((CanCast(small), CanCast(large)), Is.EqualTo((true, false)));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == small.InstanceId));
            game.ResolveStack();
            Assert.That((small.Zone, CanCast(second)), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void LoyaltyAbilitiesWorkTwiceWithOathOfTeferiAndNotAtAllWithTheImmortalSun()
        {
            var game = Start();
            var nissa = game.Put(0, Real("Nissa, Voice of Zendikar"));
            ((IGameEffects)game.Engine).AddCounters(nissa.InstanceId, CounterType.Loyalty, 3);
            game.Put(0, Real("Oath of Teferi"));
            for (var i = 0; i < 2; i++)
            {
                game.Use(0, nissa, "+1");
                game.ResolveStack();
            }
            Assert.That(game.Named(0, "Plant").Count, Is.EqualTo(2));
            Assert.That(game.CountActions<ActivateAbility>(0), Is.EqualTo(0));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.CountActions<ActivateAbility>(0), Is.GreaterThan(0));
            game.Put(1, Real("The Immortal Sun"));
            Assert.That(game.CountActions<ActivateAbility>(0), Is.EqualTo(0));
        }

        [Test]
        public void TheCanonistAllowsOneNonartifactSpellForEveryPlayer()
        {
            var game = Start();
            game.Put(1, Real("Ethersworn Canonist"));
            game.Resolve(0, Bolt, "R", GameTarget.Player(1));
            var second = game.Put(0, Bolt, ZoneType.Hand);
            game.GiveMana(0, "R");
            game.AssertRejected(new CastSpell(0, second.InstanceId, 0, new[] { GameTarget.Player(1) }), "more spells");
            var rock = game.Resolve(0, MockDecks.Card("Rock", "{1}", "Artifact", ""), "C");
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SpellsAndAbilitiesCannotBeCounteredWithSpiderPunk()
        {
            var game = Start();
            game.Put(0, Real("Spider-Punk"));
            var bear = game.Cast(0, TestGame.Bear, "CG");
            game.Pass();
            game.Cast(1, MockDecks.Card("No", "{U}{U}", "Instant", "Counter target spell."), "UU", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SpellsCostLessForEachCounter()
        {
            var game = Start();
            var apparatus = game.Put(0, Real("Mindsplice Apparatus"));
            ((IGameEffects)game.Engine).AddCounters(apparatus.InstanceId, "oil", 2);
            game.Resolve(0, MockDecks.Card("Big Bolt", "{3}{R}", "Sorcery", "Big Bolt deals 3 damage to any target."), "CR", GameTarget.Player(1));
            Assert.That((game.Player(1).Life, game.Player(0).ManaPool.Total), Is.EqualTo((37, 0)));
        }

        [Test]
        public void TheUntapSymbolNeedsATappedPermanent()
        {
            var game = Start();
            var pala = game.Put(0, Real("Pili-Pala"));
            game.GiveMana(0, "CC");
            Assert.That(game.CountActions<TapForMana>(0), Is.EqualTo(0));
            pala.IsTapped = true;
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First());
            Assert.That((pala.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((false, 1)));
        }

        // ---------------------------------------------------------------- Amounts and conditions

        [Test]
        public void TheDifferenceIsWhatIsMissing()
        {
            var game = Start();
            game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.Resolve(0, Real("Krang, Master Mind"), "CCCCCCUU");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(4));
        }

        [Test]
        public void EverybodyIsHurtByTheirOwnAmount()
        {
            var game = Start();
            var hidetsugu = game.Put(0, Real("Heartless Hidetsugu"));
            game.Player(1).Life = 21;
            game.Use(0, hidetsugu, "{T}");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 20, 11, 20, 20 }));
        }

        [Test]
        public void EveryTargetMillsTheirOwnNumber()
        {
            var game = Start();
            var monument = game.Put(0, Real("Riverchurn Monument"));
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Forest, ZoneType.Graveyard);
            game.Put(2, TestGame.Forest, ZoneType.Graveyard);
            game.GiveMana(0, "CCUU");
            game.Use(0, monument, "Exhaust", GameTarget.Player(1), GameTarget.Player(2));
            game.ResolveStack();
            Assert.That((game.Player(0).Graveyard.Count, game.Player(1).Graveyard.Count, game.Player(2).Graveyard.Count), Is.EqualTo((0, 6, 2)));
        }

        [Test]
        public void TheOvenLooksAtTheToughnessOfWhatWasSacrificed()
        {
            foreach (var (toughness, food) in new[] { (3, 1), (4, 2) })
            {
                var game = Start();
                var oven = game.Put(0, Real("Witch's Oven"));
                game.Put(0, Creature("Ox", "{3}", 1, toughness));
                game.Use(0, oven, "{T}, Sacrifice a creature");
                if (game.State.PendingChoice != null) game.Say("Ox");
                game.ResolveStack();
                Assert.That(game.Named(0, "Food").Count, Is.EqualTo(food));
            }
        }

        [Test]
        public void ALifeTotalBecomesANumber()
        {
            var game = Start();
            game.Player(2).Life = 3;
            game.Resolve(0, Real("Magister Sphinx"), "CCCCWUB");
            game.Choose(ChoiceType.Target, game.Player(2).Name);
            game.ResolveStack();
            Assert.That(game.Player(2).Life, Is.EqualTo(10));
            game.Put(0, Real("The Endstone"));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(20));
        }

        [Test]
        public void TwiceXCountsXTwice()
        {
            var game = Start();
            var (six, seven) = (game.Put(1, Creature("Six", "{6}", 6, 6)), game.Put(1, Creature("Seven", "{7}", 7, 7)));
            var card = game.Put(0, Real("Nuclear Fallout"), ZoneType.Hand);
            game.GiveMana(0, "CCCBB");
            game.Submit(new CastSpell(0, card.InstanceId, 0, x: 3));
            game.ResolveStack();
            Assert.That((six.Zone, seven.Toughness), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ManaValueCanBeComparedWithItsPower()
        {
            var game = Start();
            var killer = game.Put(0, MockDecks.Card("Killer", "{B}", "Creature — Bear", "{B}: Destroy target creature with mana value less than or equal to Killer's power.", 2, 2));
            var (two, three) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ox", "{3}", 3, 3)));
            game.GiveMana(0, "BB");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == killer.InstanceId);
            game.AssertRejected(new ActivateAbility(0, killer.InstanceId, action.AbilityIndex, new[] { TestGame.On(three) }), "target");
            game.Use(0, killer, "{B}", TestGame.On(two));
            game.ResolveStack();
            Assert.That(two.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Targets and choices

        [Test]
        public void TwoTargetsNeedDifferentControllers()
        {
            var game = Start();
            var (mine, other, theirs) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            var spell = game.Put(0, Real("Run Away Together"), ZoneType.Hand);
            game.GiveMana(0, "CU");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, 0, new[] { TestGame.On(mine), TestGame.On(other) }), "target");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { TestGame.On(mine), TestGame.On(theirs) }));
            game.ResolveStack();
            Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void SkrelvProtectsFromAColorAndItsBlockers()
        {
            var game = Start();
            var skrelv = game.Put(0, Real("Skrelv, Defector Mite"));
            var bear = game.Put(0, TestGame.Bear);
            var (red, green) = (game.Put(1, Creature("Goblin", "{R}", 1, 1)), game.Put(1, TestGame.Bear));
            game.GiveMana(0, "W");
            game.Use(0, skrelv, "{W/P}", TestGame.On(bear));
            game.ResolveStack("Pay all", "red");
            Assert.That(bear.HasKeyword(Keyword.HexproofFrom + "red"));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((bear, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(red.InstanceId, bear.InstanceId)), "can't block");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(green.InstanceId, bear.InstanceId)));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.Player(1).PoisonCounters, Is.EqualTo(0));
        }

        [Test]
        public void RakdosDrawsWhenTheOpponentKeepsTheirThings()
        {
            foreach (var isPaid in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Rakdos, Patron of Chaos"));
                game.Put(1, TestGame.Bear);
                game.Put(1, TestGame.Bear);
                game.AdvanceTo(TurnStep.EndStep, 0);
                game.ResolveStack(game.Player(1).Name, isPaid ? "Yes" : "No");
                while (game.State.PendingChoice != null) game.Say("Bear");
                game.ResolveStack();
                Assert.That((game.Player(0).Hand.Count, game.Named(1, "Bear").Count), Is.EqualTo(isPaid ? (0, 0) : (2, 2)));
            }
        }

        [Test]
        public void AnUnpaidDiscardIsRepeatedSevenTimes()
        {
            var game = Start();
            foreach (var player in game.State.Players.Skip(1)) foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var onyx = game.Put(0, Real("Professor Onyx"));
            ((IGameEffects)game.Engine).AddCounters(onyx.InstanceId, CounterType.Loyalty, 8);
            game.Use(0, onyx, "-8");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 7 * 3));
        }

        // ---------------------------------------------------------------- Zones and phases

        [Test]
        public void ItGoesThirdFromTheTop()
        {
            var game = Start();
            var oketra = game.Put(0, Real("God-Eternal Oketra"));
            game.Engine.MoveCard(oketra, ZoneType.Graveyard);
            game.PassAround();
            game.Say("Yes");
            Assert.That(game.Player(0).Library[2], Is.EqualTo(oketra));
        }

        [Test]
        public void ASpellFromTheirGraveyardIsCastAndExiled()
        {
            var game = Start();
            var bolt = game.Put(1, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Impulsivity"), "CCCCCCR");
            game.ResolveStack();
            game.Say("Cast Bolt", game.Player(1).Name);
            game.ResolveStack();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.State.Players.Sum(p => 40 - p.Life), Is.EqualTo(3));
        }

        [Test]
        public void CardsAreExiledUpToATotalManaValue()
        {
            var game = Start();
            foreach (var cost in new[] { "{9}", "{3}", "{1}" }) game.PutOnTop(1, Creature("Ox" + cost, cost, 1, 1));
            foreach (var card in new[] { 20, 1, 1 }) game.PutOnTop(2, Creature("Ox" + card, $"{{{card}}}", 1, 1));
            var library = game.Player(1).Library.Count;
            game.Resolve(0, Real("Tasha's Hideous Laughter"), "CUU");
            // 1 + 1 + 20 is the first total that is large enough, and the other one needs all lands too.
            Assert.That(game.Player(2).Exile.Count(c => c.Name.StartsWith("Ox")), Is.EqualTo(3));
            Assert.That(game.Player(1).Library.Count, Is.LessThan(library - 3));
        }

        [Test]
        public void TheAdditionalBeginningPhaseLeadsToTheEndStep()
        {
            var game = Start();
            game.Put(0, Real("Sphinx of the Second Sun"));
            var land = game.Put(0, TestGame.Forest);
            land.IsTapped = true;
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That((land.IsTapped, game.Player(0).Hand.Count), Is.EqualTo((false, hand + 1)));
            game.Pass();
            game.PassAround();
            Assert.That((game.State.Step, game.State.ActivePlayerId), Is.EqualTo((TurnStep.EndStep, 0)));
        }

        [Test]
        public void TheUpkeepOfTheControllerOfTheEnchantedCreature()
        {
            var game = Start();
            var ox = game.Put(1, Creature("Ox", "{3}", 3, 5));
            game.Resolve(0, Real("Stab Wound"), "CCB", TestGame.On(ox));
            game.AdvanceTo(TurnStep.EndStep, 2);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 40, 40 }));
        }

        [Test]
        public void TokensRememberTheSacrificedDollsCounters()
        {
            var game = Start();
            var doll = game.Put(0, Real("Twitching Doll"));
            ((IGameEffects)game.Engine).AddCounters(doll.InstanceId, "nest", 3);
            game.Use(0, doll, "Sacrifice");
            game.ResolveStack();
            Assert.That(game.Named(0, "Spider").Count, Is.EqualTo(3));
        }

        [Test]
        public void AFreshAbilityKnowsTheResultOfTheDie()
        {
            var game = Start();
            var dragon = game.Put(0, Real("Ancient Bronze Dragon"));
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Fight(dragon, GameTarget.Player(1));
            game.PassAround();
            game.ResolveStack();
            game.ResolveStack("Bear", "No");
            var rolled = bear.GetCounters(CounterType.PlusOnePlusOne);
            Assert.That(rolled, Is.InRange(1, 20));
        }

        [Test]
        public void TheWitchKingTakesOnlyCreaturesThatHurtYou()
        {
            var game = Start();
            game.Put(0, Real("Witch-king of Angmar"));
            var (attacker, home) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((attacker, GameTarget.Player(0)));
            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That((attacker.Zone, home.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void TokensGetHasteOnlyForTheTurn()
        {
            var game = Start();
            game.Put(0, Real("Ovika, Enigma Goliath"));
            game.Resolve(0, Bolt, "R", GameTarget.Player(1));
            var goblin = game.Named(0, "Phyrexian Goblin").Single();
            Assert.That(goblin.HasKeyword(Keyword.Haste));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(goblin.HasKeyword(Keyword.Haste), Is.False);
        }

        [Test]
        public void ASwampAndAForestAreTwoCosts()
        {
            // With one that nobody understands, the whole line stays unsupported.
            var card = MockDecks.Card("Jarad", "{B}{G}", "Creature — Elf", "Sacrifice a Swamp and a Forest: Draw a card.\nSacrifice a Swamp and sing a song: Draw a card.", 2, 2);
            Assert.That(CardCharacteristics.Of(card, 0).Behavior.UnimplementedLines, Is.EqualTo(new[] { "Sacrifice a Swamp and sing a song: Draw a card." }));
        }
    }
}

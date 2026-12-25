using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Craft (702.167) and meld (701.42 and 713), with the official text of real cards.</summary>
    public sealed class CraftAndMeldTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear", string text = "") => MockDecks.Card(name, cost, "Creature — " + type, text, power, toughness);
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Blink => MockDecks.Card("Blink", "{W}", "Instant", "Exile target creature, then return that card to the battlefield under its owner's control.");
        private static CardDefinition Clone => MockDecks.Card("Clone", "{3}{U}", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.", 0, 0);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }


        /// <summary>Hanweir, which melds when its ability is used.</summary>
        private static (CardInstance Card, CardInstance Partner) MeldHanweir(TestGame game)
        {
            var (land, garrison) = (game.Put(0, Real("Hanweir Battlements")), game.Put(0, Real("Hanweir Garrison")));
            game.GiveMana(0, "CCCRR");
            game.Use(0, land, "meld");
            game.ResolveStack();
            return (land, garrison);
        }

        // ---------------------------------------------------------------- Meld

        [Test]
        public void EveryPairOfTheRulesIsKnownAndEveryLineOfTheResultsWorks()
        {
            Assert.That(MeldedCards.Results.Count(), Is.EqualTo(7));
            foreach (var result in MeldedCards.Results) Assert.That(CardCharacteristics.Of(result, 0).Behavior.UnimplementedLines, Is.Empty, result.Name);
        }

        [Test]
        public void TwoCardsBecomeOnePermanentAtTheEndStep()
        {
            var game = Start();
            var (gisela, bruna) = (game.Put(0, Real("Gisela, the Broken Blade")), game.Put(0, Real("Bruna, the Fading Light")));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((gisela.Name, gisela.Power, gisela.Toughness, bruna.Zone), Is.EqualTo(("Brisela, Voice of Nightmares", 9, 10, ZoneType.Merged)));
            Assert.That((gisela.HasKeyword(Keyword.Flying), gisela.HasKeyword(Keyword.Lifelink), gisela.Effective.Colors.Count), Is.EqualTo((true, true, 0)));
            Assert.That(gisela.ManaValue, Is.EqualTo(4 + 7), "202.3c");
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsCreature), Is.EqualTo(1));
        }

        [Test]
        public void BriselaStopsCheapSpellsOfOpponents()
        {
            var game = Start();
            var (gisela, _) = (game.Put(0, Real("Gisela, the Broken Blade")), game.Put(0, Real("Bruna, the Fading Light")));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            var kill = game.Put(1, Kill, ZoneType.Hand);
            game.GiveMana(1, "B");
            game.Pass();
            game.AssertRejected(new CastSpell(1, kill.InstanceId, targets: new[] { TestGame.On(gisela) }), "");
            Assert.That(gisela.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void NothingHappensWithoutTheOtherCardOrWithOneOfAnotherPlayer()
        {
            var game = Start();
            var (gisela, bruna) = (game.Put(0, Real("Gisela, the Broken Blade")), game.Put(1, Real("Bruna, the Fading Light")));
            bruna.ControllerId = 0;
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.State.Stack.Count, gisela.Name), Is.EqualTo((0, "Gisela, the Broken Blade")));
        }

        [Test]
        public void ACopyOfTheRightCardIsExiledAndStaysThere()
        {
            var game = Start();
            var gisela = game.Put(0, Real("Gisela, the Broken Blade"));
            var bruna = game.Put(1, Real("Bruna, the Fading Light"));
            var clone = game.Resolve(0, Clone, "UCCC");
            game.Say("Copy Bruna");
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((gisela.Zone, clone.Zone, bruna.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)), "701.42c");
        }

        [Test]
        public void BothCardsGoWhereTheMeldedPermanentGoes()
        {
            var game = Start();
            var (card, partner) = MeldHanweir(game);
            Assert.That((card.Name, card.Power, card.Toughness, card.Effective.HasType("Land")), Is.EqualTo(("Hanweir, the Writhing Township", 7, 4, false)));
            game.Resolve(0, Kill, "B", TestGame.On(card));
            Assert.That((card.Zone, partner.Zone, card.Name, partner.Name), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, "Hanweir Battlements", "Hanweir Garrison")));
            Assert.That((card.MeldedAs, card.MergedCards.Count), Is.EqualTo(((CardDefinition)null, 0)));
        }

        [Test]
        public void ExiledAndReturnedItIsTwoCardsAgain()
        {
            var game = Start();
            var (card, partner) = MeldHanweir(game);
            game.Resolve(0, Blink, "W", TestGame.On(card));
            Assert.That((card.Zone, partner.Zone, card.Name, partner.Name), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, "Hanweir Battlements", "Hanweir Garrison")));
        }

        [Test]
        public void ACopyOfAMeldedPermanentHasNoManaValue()
        {
            var game = Start();
            var (card, _) = MeldHanweir(game);
            var clone = game.Resolve(0, Creature("Watcher", "{1}", 1, 1), "C");
            Assert.That(clone.Zone, Is.EqualTo(ZoneType.Battlefield));
            var copy = game.Resolve(1 - 1, Clone, "UCCC");
            game.Say("Copy Hanweir");
            Assert.That((copy.Name, card.ManaValue, copy.ManaValue), Is.EqualTo(("Hanweir, the Writhing Township", 3, 0)));
        }

        [Test]
        public void VanilleAsksForManaFirst()
        {
            foreach (var pays in new[] { true, false })
            {
                var game = Start();
                var (vanille, _) = (game.Put(0, Real("Vanille, Cheerful l'Cie")), game.Put(0, Real("Fang, Fearless l'Cie")));
                for (var i = 0; i < 5; i++) game.Put(0, MockDecks.BasicLand(i % 2 == 0 ? 'B' : 'G'));
                game.AdvanceTo(TurnStep.Upkeep, 0);
                while (game.State.PendingChoice == null) game.Pass();
                game.Say(pays ? "Pay" : "Don't");
                if (pays && game.State.PendingChoice != null) game.Say("Pay");
                game.ResolveStack();
                Assert.That(vanille.Name, Is.EqualTo(pays ? "Ragnarok, Divine Deliverance" : "Vanille, Cheerful l'Cie"));
            }
        }

        [Test]
        public void RagnarokTakesOneWithItAndBringsOneBack()
        {
            var game = Start();
            var (vanille, fang) = (game.Put(0, Real("Vanille, Cheerful l'Cie")), game.Put(0, Real("Fang, Fearless l'Cie")));
            foreach (var _ in ((IGameEffects)game.Engine).Meld(vanille.InstanceId, fang.InstanceId, 0, false)) { }
            Assert.That(vanille.Name, Is.EqualTo("Ragnarok, Divine Deliverance"));
            var (theirs, own) = (game.Put(1, Rock), game.Put(0, Rock, ZoneType.Graveyard));
            game.Resolve(0, Kill, "B", TestGame.On(vanille));
            while (game.State.PendingChoice != null) game.Say("Rock");
            game.ResolveStack();
            Assert.That((theirs.Zone, own.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void TitaniaAlsoNeedsFourLandsInTheGraveyard()
        {
            foreach (var lands in new[] { 3, 4 })
            {
                var game = Start();
                var (titania, argoth) = (game.Put(0, Real("Titania, Voice of Gaea")), game.Put(0, Real("Argoth, Sanctum of Nature")));
                // Without a land it would be 0/0 and die before its own ability brings some back.
                game.Put(0, TestGame.Forest);
                for (var i = 0; i < lands; i++) game.Put(0, TestGame.Forest, ZoneType.Graveyard);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.ResolveStack();
                Assert.That(titania.Name, Is.EqualTo(lands == 4 ? "Titania, Gaea Incarnate" : "Titania, Voice of Gaea"));
                if (lands < 4) continue;
                // Its own ability has brought the lands back, and it counts them.
                Assert.That((titania.Power, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land") && c.IsTapped), argoth.Zone), Is.EqualTo((5, 4, ZoneType.Merged)));
            }
        }

        [Test]
        public void MishraMeldsWhileBothAttackAndGoesOnAttacking()
        {
            var game = Start();
            var (mishra, engine) = (game.Put(0, Real("Mishra, Claimed by Gix")), game.Put(0, Real("Phyrexian Dragon Engine")));
            for (var i = 0; i < 2; i++) game.Put(1, Rock, ZoneType.Hand);
            game.Attack((mishra, GameTarget.Player(1)), (engine, GameTarget.Player(1)));
            game.ResolveStack();
            Assert.That((mishra.Name, mishra.IsTapped, engine.Zone), Is.EqualTo(("Mishra, Lost to Phyrexia", true, ZoneType.Merged)));
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("attacks"));
            game.Say("P1");
            Assert.That(game.State.Combat.Attackers.Select(a => (a.CardId, a.Target.PlayerId.Value)), Is.EqualTo(new[] { (mishra.InstanceId, 1) }));
            // It has entered, so its ability with three modes is waiting. The one for attacking did not trigger.
            game.Say("discards two cards", "3 damage", "Powerstone");
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            while (game.State.PendingChoice != null) game.Say("P1");
            game.ResolveStack();
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Life, game.Named(0, "Powerstone").Count), Is.EqualTo((0, 40 - 2 - 3, 2)));
        }

        [Test]
        public void MishraDoesNotMeldWhenOnlyOneOfThemAttacks()
        {
            var game = Start();
            var (mishra, engine) = (game.Put(0, Real("Mishra, Claimed by Gix")), game.Put(0, Real("Phyrexian Dragon Engine")));
            game.Attack((mishra, GameTarget.Player(1)));
            game.ResolveStack();
            Assert.That((mishra.Name, engine.Zone, game.Player(1).Life), Is.EqualTo(("Mishra, Claimed by Gix", ZoneType.Battlefield, 39)));
        }

        [Test]
        public void UrzaUsesTwoLoyaltyAbilitiesEachTurn()
        {
            var game = Start();
            var (urza, stone) = (game.Put(0, Real("Urza, Lord Protector")), game.Put(0, Real("The Mightstone and Weakstone")));
            game.GiveMana(0, "CCCCCCC");
            game.Use(0, urza, "meld");
            game.ResolveStack();
            Assert.That((urza.Name, urza.Loyalty, stone.Zone, urza.IsCreature), Is.EqualTo(("Urza, Planeswalker", 7, ZoneType.Merged, false)));
            game.Use(0, urza, "Soldier");
            game.ResolveStack();
            game.Use(0, urza, "You gain 2 life");
            game.ResolveStack();
            Assert.That((urza.Loyalty, game.Named(0, "Soldier").Count, game.Player(0).Life), Is.EqualTo((9, 2, 42)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == urza.InstanceId), Is.False);
            var rock = game.Put(0, MockDecks.Card("Stone", "{2}", "Artifact", ""), ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == rock.InstanceId), Is.True, "It costs 2 less.");
        }

        [Test]
        public void GrafRatsMeldWithHaste()
        {
            var game = Start();
            var (rats, ox) = (game.Put(0, Real("Graf Rats")), game.Put(0, Creature("Ox", "{1}", 2, 2)));
            game.Put(0, Real("Midnight Scavengers"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That((rats.Name, rats.HasKeyword(Keyword.Haste), ox.Power, ox.HasKeyword(Keyword.Menace)), Is.EqualTo(("Chittering Host", true, 3, true)));
        }

        [Test]
        public void AMeldedCommanderIsStillTheCommander()
        {
            var game = Start();
            var commander = game.Put(0, Real("Bruna, the Fading Light"), isCommander: true);
            var gisela = game.Put(0, Real("Gisela, the Broken Blade"));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((gisela.IsCommander, gisela.Name), Is.EqualTo((true, "Brisela, Voice of Nightmares")), "903.3b");
            game.Engine.MoveCard(gisela, ZoneType.Graveyard);
            game.Pass();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(0);
            Assert.That((commander.Zone, gisela.Zone), Is.EqualTo((ZoneType.Command, ZoneType.Graveyard)), "903.9c");
        }

        [Test]
        public void TheTableShowsWhatItHasBecome()
        {
            var game = Start();
            var (card, _) = MeldHanweir(game);
            Assert.That(CardNotes.Get(game.State, card, 1), Has.Member("melded from Hanweir Battlements and Hanweir Garrison"));
            Assert.That(CardReasons.Get(game.State, card, 1).First(), Does.StartWith("Melded from Hanweir Battlements and Hanweir Garrison"));
        }

        // ---------------------------------------------------------------- Craft

        [Test]
        public void ACreatureFromEitherPlaceTurnsTheBladeOver()
        {
            foreach (var isDead in new[] { true, false })
            {
                var game = Start();
                var (blade, bear) = (game.Put(0, Two("Tithing Blade")), game.Put(0, TestGame.Bear, isDead ? ZoneType.Graveyard : ZoneType.Battlefield));
                game.Put(1, TestGame.Bear);
                game.GiveMana(0, "BCCCC");
                game.Use(0, blade, "Craft");
                if (game.State.PendingChoice != null) game.Say("Bear");
                Assert.That((blade.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)), "Both are part of the cost.");
                game.ResolveStack();
                Assert.That((blade.Zone, blade.Name, blade.IsTapped), Is.EqualTo((ZoneType.Battlefield, "Consuming Sepulcher", false)));
                Assert.That(game.Named(1, "Bear").Count, Is.EqualTo(1), "The front does not enter again.");
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.ResolveStack();
                Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 39)));
            }
        }

        [Test]
        public void CraftNeedsItsMaterialsAndAMainPhase()
        {
            var game = Start();
            var blade = game.Put(0, Two("Tithing Blade"));
            game.Put(1, TestGame.Bear);
            game.GiveMana(0, "BCCCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == blade.InstanceId), Is.False);
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == blade.InstanceId), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.GiveMana(0, "BCCCC");
            game.Pass();
            while (game.State.DecisionPlayerId != 0) game.Pass();
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == blade.InstanceId), Is.False);
        }

        [Test]
        public void WretchedBonemassIsWhatItWasMadeOf()
        {
            var game = Start();
            var altar = game.Put(0, Two("Altar of the Wretched"));
            game.Put(0, Creature("Hawk", "{1}", 2, 1, "Bird", "Flying\nProtection from red"));
            game.Put(0, Creature("Ox", "{1}", 3, 3, "Ox", "Trample"), ZoneType.Graveyard);
            game.Put(0, Creature("Cat", "{1}", 1, 1, "Cat", "Lifelink"), ZoneType.Graveyard);
            game.GiveMana(0, "BBCC");
            game.Use(0, altar, "Craft");
            game.Say("Hawk", "Ox", "enough");
            game.ResolveStack();
            Assert.That((altar.Name, altar.Power, altar.Toughness), Is.EqualTo(("Wretched Bonemass", 5, 5)));
            Assert.That((altar.HasKeyword(Keyword.Flying), altar.HasKeyword(Keyword.Trample), altar.HasKeyword(Keyword.Lifelink)), Is.EqualTo((true, true, false)));
            Assert.That(altar.Effective.Keywords, Has.Member("Protection from red"));
        }

        [Test]
        public void TheCaptainNeedsOneOfEach()
        {
            var game = Start();
            var throne = game.Put(0, Two("Throne of the Grim Captain"));
            game.Put(0, Creature("Rex", "{1}", 5, 5, "Dinosaur"));
            game.Put(0, Creature("Finn", "{1}", 1, 1, "Merfolk"), ZoneType.Graveyard);
            game.Put(0, Creature("Jack", "{1}", 1, 1, "Pirate"), ZoneType.Graveyard);
            game.GiveMana(0, "CCCC");
            var change = game.Put(0, Creature("Bat", "{1}", 1, 1, "Bat"));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == throne.InstanceId && throne.Effective.Activated[a.AbilityIndex].Text.Contains("Craft")), Is.False);
            var vlad = game.Put(0, Creature("Vlad", "{1}", 2, 2, "Vampire Dinosaur"));
            game.Use(0, throne, "Craft");
            // Vlad is needed as the only Vampire, so it is not offered as the Dinosaur.
            Assert.That(game.State.PendingChoice?.Options.Any(o => o.Label.Contains("Vlad")) == true && game.State.PendingChoice.Prompt.Contains("so far") == false, Is.False);
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((throne.Name, vlad.Zone, change.Zone), Is.EqualTo(("The Grim Captain", ZoneType.Exile, ZoneType.Battlefield)));
        }

        [Test]
        public void LocusHasTheAbilitiesOfWhatItWasMadeOfOnceEachTurn()
        {
            var game = Start();
            var jewel = game.Put(0, Two("The Enigma Jewel"));
            foreach (var name in new[] { "Orb", "Gem", "Cup", "Bell" })
            {
                game.Put(0, MockDecks.Card(name, "{1}", "Artifact", name == "Gem" ? "{T}: Add {G}." : name == "Cup" ? "{1}: You gain 1 life." : "{2}, {T}: Draw a card."), ZoneType.Graveyard);
            }
            game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.GiveMana(0, "UCCCCCCCC");
            game.Use(0, jewel, "Craft");
            Assert.That(game.State.PendingChoice?.Options.Any(o => o.Label.Contains("Forest")), Is.Not.True);
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(jewel.Name, Is.EqualTo("Locus of Enlightenment"));
            game.GiveMana(0, "CC");
            game.Use(0, jewel, "gain 1 life");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42), "The ability was copied.");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == jewel.InstanceId && jewel.Effective.Activated[a.AbilityIndex].Text.Contains("gain 1")), Is.False);
            game.Submit(new TapForMana(0, jewel.InstanceId, 0));
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- "The same is true for"

        [Test]
        public void EaterOfVirtueKeepsWhatItsWearersCouldDo()
        {
            var game = Start();
            var eater = game.Put(0, Real("Eater of Virtue"));
            var (hawk, ox) = (game.Put(0, Creature("Hawk", "{1}", 2, 1, "Bird", "Flying")), game.Put(0, Creature("Ox", "{1}", 3, 3)));
            game.GiveMana(0, "CC");
            game.Use(0, eater, "Equip", TestGame.On(hawk));
            game.ResolveStack();
            game.Resolve(0, Kill, "B", TestGame.On(hawk));
            game.ResolveStack();
            Assert.That(hawk.Zone, Is.EqualTo(ZoneType.Exile));
            game.Use(0, eater, "Equip", TestGame.On(ox));
            game.ResolveStack();
            Assert.That((ox.Power, ox.HasKeyword(Keyword.Flying), ox.HasKeyword(Keyword.Trample)), Is.EqualTo((5, true, false)));
        }

        [Test]
        public void BleedingEffectLooksIntoTheGraveyard()
        {
            var game = Start();
            game.Put(0, Real("Bleeding Effect"));
            var ox = game.Put(0, Creature("Ox", "{1}", 3, 3));
            game.Put(0, Creature("Hawk", "{1}", 2, 1, "Bird", "Flying\nLifelink"), ZoneType.Graveyard);
            game.Put(1, Creature("Rat", "{1}", 2, 1, "Rat", "Menace"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That((ox.HasKeyword(Keyword.Flying), ox.HasKeyword(Keyword.Lifelink), ox.HasKeyword(Keyword.Menace)), Is.EqualTo((true, true, false)));
        }
    }
}

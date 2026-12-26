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
    // What is chosen as a card enters, is attached, transforms or is turned face up, and what permanents become later.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Wave(int damage) => MockDecks.Card("Wave", "{R}", "Sorcery", $"Wave deals {damage} damage to each creature and each player.");
        private static CardDefinition Theft => MockDecks.Card("Theft", "{U}", "Sorcery", "Gain control of target creature.");
        private static CardDefinition Blink => MockDecks.Card("Blink", "{W}", "Instant", "Exile target creature, then return it to the battlefield under its owner's control.");
        private static CardDefinition Legend(string name) => MockDecks.Card(name, "{R}", "Legendary Creature — Human", "", 1, 1);
        private static int Radiation(TestGame game, int player) => game.Player(player).GetCounters(CounterType.Rad);

        /// <summary>What a permanent can be used for mana for now, by the names of the actions.</summary>
        private static List<TapForMana> ManaActions(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<TapForMana>().Where(a => a.CardId == card.InstanceId).ToList();

        // ---------------------------------------------------------------- Chosen as it enters

        [Test]
        public void SowerOfDiscordMakesTheOtherPlayerLoseThatMuch()
        {
            var game = Start();
            var sower = game.Resolve(0, Real("Sower of Discord"), "BBCCCC");
            Assert.That(game.Options.Count, Is.EqualTo(4), "you may be one of them");
            game.Say("P0");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "P1", "P2", "P3" }), "two different players");
            game.Say("P2");
            Assert.That(sower.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, Bolt, "R", At(2));
            game.ResolveStack();
            // Losing life is no damage, so it does not go back and forth.
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 37, 40, 37, 40 }));
            game.Resolve(0, Bolt, "R", At(1));
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 37, 37, 37, 40 }));
        }

        [Test]
        public void SowerOfDiscordCountsDamageAtTheMomentItDies()
        {
            var game = Start();
            var sower = game.Resolve(0, Real("Sower of Discord"), "BBCCCC");
            game.Say("P1", "P2");
            game.Resolve(0, Wave(6), "R");
            Finish(game);
            Assert.That(sower.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 34, 28, 28, 34 }), "it triggers for each of the two");
        }

        [Test]
        public void SowerOfDiscordIsGoneWithItsController()
        {
            var game = Start(3);
            game.Resolve(0, Real("Sower of Discord"), "BBCCCC");
            game.Say("P1", "P2");
            game.Player(0).Life = 2;
            game.Resolve(0, Wave(3), "R");
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { -1, 37, 37 }));
        }

        [Test]
        public void GreymondGivesTwoChosenAbilitiesToHumans()
        {
            var game = Start();
            var (human, bear) = (game.Put(0, Creature("Farmer", "{W}", 1, 1, "Human")), game.Put(0, TestGame.Bear));
            var other = game.Put(1, Creature("Stranger", "{W}", 1, 1, "Human"));
            var hero = game.Resolve(0, Real("Greymond, Avacyn's Stalwart"), "WWCC");
            Assert.That(game.Options.Count, Is.EqualTo(3));
            game.Say("igilance");
            Assert.That(game.Options.Count, Is.EqualTo(2), "two different ones");
            game.Say("ifelink");
            bool Has(CardInstance card, string keyword) => card.HasKeyword(keyword);
            foreach (var card in new[] { human, hero })
            {
                Assert.That((Has(card, Keyword.Vigilance), Has(card, Keyword.Lifelink), Has(card, Keyword.FirstStrike)), Is.EqualTo((true, true, false)), card.Name);
            }
            Assert.That(Has(bear, Keyword.Vigilance) || Has(other, Keyword.Vigilance), Is.False);
            Assert.That((human.Power, hero.Power), Is.EqualTo((1, 3)));
            Put(game, 0, 2, i => Creature("Recruit" + i, "{W}", 1, 1, "Human"));
            Assert.That((human.Power, hero.Power, bear.Power, other.Power), Is.EqualTo((3, 5, 2, 1)), "four Humans");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MariposaMilitaryBaseGivesRadiationOnlyWhenItEntersTapped(bool isTapped)
        {
            var game = Start();
            var land = game.Put(0, Real("Mariposa Military Base"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Choose(isTapped ? 0 : 1);
            Assert.That((land.Zone, land.IsTapped, Radiation(game, 0)), Is.EqualTo((ZoneType.Battlefield, isTapped, isTapped ? 2 : 0)));
        }

        [Test]
        public void MariposaMilitaryBaseIsCheaperForYourOwnRadiation()
        {
            var game = Start();
            var land = game.Put(0, Real("Mariposa Military Base"));
            Effects(game).AddPlayerCounters(0, CounterType.Rad, 3);
            Effects(game).AddPlayerCounters(1, CounterType.Rad, 2);
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, 0, land), Is.False);
            game.GiveMana(0, "C");
            game.Use(0, land, "Draw a card");
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).ManaPool.Total, land.IsTapped), Is.EqualTo((1, 0, true)));
        }

        [Test]
        public void NeverwinterHydraRollsADieForEachX()
        {
            var game = Start();
            var hydra = game.Put(0, Real("Neverwinter Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGCCCCCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 3));
            game.PassAround();
            var roll = game.State.History.Single(e => e.Type == TriggerType.RollsDice);
            Assert.That(roll.Dice.Value.Results.Count, Is.EqualTo(3));
            Assert.That(roll.Dice.Value.Results.All(r => r >= 1 && r <= 6), Is.True);
            Assert.That((hydra.Zone, Counters(hydra), hydra.Power), Is.EqualTo((ZoneType.Battlefield, roll.Dice.Value.Results.Sum(), roll.Dice.Value.Results.Sum())));
            Assert.That(hydra.HasKeyword(Keyword.Trample), Is.True);
        }

        [Test]
        public void NeverwinterHydraHasNothingToRollWithoutBeingCast()
        {
            var game = Start();
            var hydra = game.Put(0, Real("Neverwinter Hydra"), ZoneType.Graveyard);
            game.Resolve(0, MockDecks.Card("Raise", "{B}", "Sorcery", "Return target creature card from your graveyard to the battlefield."), "B", On(hydra));
            game.ResolveStack();
            Assert.That(game.State.History.Any(e => e.Type == TriggerType.RollsDice), Is.False);
            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.Graveyard), "a 0/0 creature");
        }

        [Test]
        public void SinTakesCountersAsItEntersAndLeavesThem()
        {
            var game = Start();
            var (bear, relic, walker) = (game.Put(0, TestGame.Bear), game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", "")), game.Put(1, MockDecks.Card("Thinker", "{1}", "Land", "")));
            var glow = game.Put(1, Glow);
            Add(game, bear, CounterType.PlusOnePlusOne, 2);
            Add(game, relic, "charge", 3);
            Add(game, glow, "verse", 1);
            Add(game, walker, "charge", 1);
            var sin = game.Resolve(0, Real("Sin, Unending Cataclysm"), "GUCCCCC");
            Assert.That(game.Options.Any(o => o.Contains("Thinker")), Is.False, "lands are not among them");
            Answer(game, "Relic", "Bear");
            Assert.That((Counters(bear), relic.GetCounters("charge"), glow.GetCounters("verse"), Counters(sin)), Is.EqualTo((0, 0, 1, 10)));
            // All kinds of counters go on the target, and Sin into the library.
            Add(game, sin, "verse", 2);
            game.Resolve(0, Murder, "B", On(sin));
            game.ResolveStack();
            Assert.That((Counters(bear), bear.GetCounters("verse"), sin.Zone), Is.EqualTo((10, 2, ZoneType.Library)));
        }

        [Test]
        public void SinStaysInTheGraveyardWithoutItsTarget()
        {
            var game = Start();
            var sin = game.Resolve(0, Real("Sin, Unending Cataclysm"), "GUCCCCC");
            game.ResolveStack();
            Assert.That((sin.Zone, Counters(sin)), Is.EqualTo((ZoneType.Battlefield, 0)));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Murder, "B", On(sin));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Resolve(0, Murder, "B", On(bear));
            game.ResolveStack();
            Assert.That((sin.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Transformed, turned face up, attached

        [Test]
        public void ZenosTransformsWhenTheChosenCreatureLeaves()
        {
            var game = Start(3);
            var (friend, other, mine) = (game.Put(1, Creature("Friend", "{W}", 5, 5)), game.Put(2, Creature("Other", "{W}", 5, 5)), game.Put(0, Creature("Mine", "{W}", 5, 5)));
            var zenos = game.Resolve(0, Faces("Zenos yae Galvus"), "BBCCC");
            game.ResolveStack();
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Choose Friend", "Choose Other" }), "one of an opponent");
            game.Say("Friend");
            game.ResolveStack();
            Assert.That((friend.Power, other.Power, mine.Power, zenos.Power), Is.EqualTo((5, 3, 3, 4)));
            game.Resolve(0, Murder, "B", On(other));
            game.ResolveStack();
            Assert.That(zenos.Name, Is.EqualTo("Zenos yae Galvus"));
            game.Resolve(0, Murder, "B", On(friend));
            game.ResolveStack();
            Assert.That(game.Options, Is.EquivalentTo(new[] { "P1", "P2" }));
            game.Say("P2");
            Assert.That((zenos.Name, zenos.HasKeyword(Keyword.Flying)), Is.EqualTo(("Shinryu, Transcendent Rival", true)));
            // Only the chosen player counts.
            game.Player(2).Life = 0;
            game.Pass();
            Finish(game);
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)));
        }

        [Test]
        public void ZenosShrinksTheOthersWithoutACreatureToChoose()
        {
            var game = Start();
            var mine = game.Put(0, Creature("Mine", "{W}", 5, 5));
            game.Resolve(0, Faces("Zenos yae Galvus"), "BBCCC");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice == null, mine.Power), Is.EqualTo((true, 3)));
        }

        [Test]
        public void ShinryuChoosesNobodyWhenItEntersWithItsBackUp()
        {
            var game = Start(3);
            var card = game.Put(0, Faces("Zenos yae Galvus"));
            game.Resolve(0, MockDecks.Card("Turn", "{W}", "Sorcery", "Exile target creature you control, then return it to the battlefield transformed under its owner's control."), "W", On(card));
            game.ResolveStack();
            Assert.That((card.Name, game.State.PendingChoice == null), Is.EqualTo(("Shinryu, Transcendent Rival", true)));
            game.Player(2).Life = 0;
            game.Pass();
            Finish(game);
            Assert.That(game.State.IsGameOver, Is.False, "nobody was chosen");
        }

        [Test]
        public void PsychicPaperMakesSomebodyElseOfACreature()
        {
            var game = Start();
            var (bear, elf) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Guide", "{G}", 1, 1, "Elf")));
            var paper = game.Put(0, Real("Psychic Paper"));
            game.GiveMana(0, "CC");
            game.Use(0, paper, "Equip", On(bear));
            game.ResolveStack();
            Assert.That(game.Options, Has.Member("Guide"));
            game.Say("Guide");
            Assert.That(game.Options.Contains("Artifact") || game.Options.Contains("Legendary") || game.Options.Contains("Aura"), Is.False);
            game.Say("Vampire");
            Assert.That((bear.Name, bear.Effective.HasType("Vampire"), bear.Effective.HasType("Bear"), bear.Effective.HasType("Creature")), Is.EqualTo(("Guide", true, false, true)));
            // The last choice counts, and the first creature is itself again.
            game.GiveMana(0, "CC");
            game.Use(0, paper, "Equip", On(elf));
            game.ResolveStack();
            game.Say("Bear", "Wizard");
            Assert.That((bear.Name, bear.Effective.HasType("Bear"), bear.Effective.HasType("Vampire")), Is.EqualTo(("Bear", true, false)));
            Assert.That((elf.Name, elf.Effective.HasType("Wizard"), elf.Effective.HasType("Elf"), elf.Effective.HasType("Vampire")), Is.EqualTo(("Bear", true, false, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bolt = game.Cast(1, Bolt, "R", On(elf));
            game.ResolveStack();
            Assert.That((bolt.Zone, elf.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)), "ward {1}");
        }

        [Test]
        public void PsychicPaperMakesACreatureUnblockable()
        {
            var game = Start();
            var (bear, wall) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.GiveMana(0, "CC");
            game.Use(0, game.Put(0, Real("Psychic Paper")), "Equip", On(bear));
            Finish(game);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Assert.That((game.Player(1).Life, wall.DamageMarked), Is.EqualTo((38, 0)));
        }

        [Test]
        public void ThranPortalCostsLifeForEachManaOfItsOwn()
        {
            var game = Start();
            var portal = game.Put(0, Real("Thran Portal"), ZoneType.Hand);
            game.Submit(new PlayLand(0, portal.InstanceId));
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Plains", "Island", "Swamp", "Mountain", "Forest" }));
            game.Say("Island");
            Assert.That((portal.IsTapped, portal.Effective.HasType("Island"), portal.Effective.HasType("Gate")), Is.EqualTo((false, true, true)));
            var forest = game.Put(0, TestGame.Forest);
            TakeMana(game, 0, forest);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            TakeMana(game, 0, portal);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool[ManaType.U], portal.IsTapped), Is.EqualTo((39, 1, true)));
        }

        [Test]
        public void ThranPortalAlsoCostsLifeForManaAbilitiesFromElsewhere()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Prism", "{3}", "Artifact", "Lands you control have \"{T}: Add one mana of any color.\""));
            var (first, second) = (game.Put(0, Real("Thran Portal")), game.Put(0, Real("Thran Portal")));
            // Without a chosen type it has no mana ability of its own. What it gets from elsewhere costs life too, but only for itself.
            Assert.That(ManaActions(game, 0, first).Count, Is.EqualTo(5));
            TakeMana(game, 0, first);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((39, 1)));
            TakeMana(game, 0, second);
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((38, 2)));
        }

        [Test]
        public void ThranPortalHasNoManaWithoutAChosenType()
        {
            var game = Start();
            var portal = game.Put(0, Real("Thran Portal"));
            Assert.That(ManaActions(game, 0, portal), Is.Empty);
            // A land that enters as a copy of it chooses a type of its own.
            var copy = game.Put(0, MockDecks.Card("Twin Land", "", "Land", "You may have ~ enter as a copy of any land on the battlefield."), ZoneType.Hand);
            game.Submit(new PlayLand(0, copy.InstanceId));
            game.Say("Thran Portal", "Swamp");
            Assert.That((copy.Name, copy.Effective.HasType("Swamp"), ManaActions(game, 0, copy).Count, portal.Effective.HasType("Swamp")), Is.EqualTo(("Thran Portal", true, 1, false)));
            TakeMana(game, 0, copy);
            Assert.That((game.Player(0).ManaPool[ManaType.B], game.Player(0).Life), Is.EqualTo((1, 39)));
        }

        [Test]
        public void GiftOfDoomIsAttachedAsItIsTurnedFaceUp()
        {
            var game = Start();
            var shy = game.Put(1, MockDecks.Card("Shy One", "{G}", "Creature — Bear", "Hexproof", 2, 2));
            game.Put(1, MockDecks.Card("Saint", "{W}", "Creature — Human", "Protection from black", 2, 2));
            var price = game.Put(0, Creature("Price", "{B}", 1, 1));
            var gift = game.Put(0, Real("Gift of Doom"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, gift.InstanceId, faceIndex: gift.PlayableFaces.Last()));
            game.ResolveStack();
            Assert.That((gift.IsFaceDown, gift.Power), Is.EqualTo((true, 2)));
            game.Use(0, gift, "morph cost");
            game.Say("Price", "Shy One");
            Assert.That(game.State.Stack, Is.Empty, "nobody can do anything in between");
            Assert.That((gift.Name, gift.AttachedToId, gift.Zone, price.Zone), Is.EqualTo(("Gift of Doom", (int?)shy.InstanceId, ZoneType.Battlefield, ZoneType.Graveyard)));
            Assert.That((shy.HasKeyword(Keyword.Deathtouch), shy.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, true)));
        }

        [Test]
        public void GiftOfDoomCannotGoToACreatureWithProtection()
        {
            var game = Start();
            var saint = game.Put(1, MockDecks.Card("Saint", "{W}", "Creature — Human", "Protection from black", 2, 2));
            game.Put(0, Creature("Price", "{B}", 1, 1));
            var gift = game.Put(0, Real("Gift of Doom"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, gift.InstanceId, faceIndex: gift.PlayableFaces.Last()));
            game.ResolveStack();
            game.Use(0, gift, "morph cost");
            game.Say("Price");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice == null, gift.Zone, saint.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((true, ZoneType.Graveyard, false)));
        }

        [Test]
        public void CrucibleOfTheSpiritDragonPaysOnlyForDragons()
        {
            var game = Start();
            var land = game.Put(0, Real("Crucible of the Spirit Dragon"));
            Add(game, land, "storage", 4);
            var (dragon, bear) = (game.Put(0, MockDecks.Card("Dasher", "{4}{R}{R}", "Creature — Dragon", "Dash {1}{R}\n{R}: Dasher gets +1/+0 until end of turn.", 4, 4), ZoneType.Hand), game.Put(0, Creature("Cub", "{R}", 1, 1), ZoneType.Hand));
            var whelp = game.Put(0, MockDecks.Card("Whelp", "{R}", "Creature — Dragon", "{R}: Whelp gets +1/+0 until end of turn.", 1, 1));
            var goblin = game.Put(0, MockDecks.Card("Sparker", "{R}", "Creature — Goblin", "{R}: Sparker gets +1/+0 until end of turn.", 1, 1));
            var egg = game.Put(0, MockDecks.Card("Egg", "{4}", "Creature — Dragon", "Cycling {R}", 1, 1), ZoneType.Hand);
            game.Submit(new ActivateAbility(0, land.InstanceId, land.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Remove X")), x: 3));
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(game.Options.FindIndex(o => o.Contains("R")));
            Assert.That((game.Player(0).ManaPool.Total, land.GetCounters("storage"), land.IsTapped), Is.EqualTo((3, 1, true)));
            Assert.That((CanPlay(game, 0, bear), CanUse(game, 0, goblin), CanUse(game, 0, whelp)), Is.EqualTo((false, false, true)));
            Assert.That(CanUse(game, 0, egg), Is.False, "a card in a hand is no Dragon, only a Dragon card");
            game.Submit(new CastSpell(0, dragon.InstanceId, option: "Dash"));
            game.ResolveStack();
            Assert.That((dragon.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        // ---------------------------------------------------------------- What permanents become

        /// <summary>Casts New Blood with the help of the Vampire called Count.</summary>
        private static void DrawNewBlood(TestGame game, CardInstance target)
        {
            game.Cast(0, Real("New Blood"), "BBCC", On(target));
            if (game.State.PendingChoice != null) game.Say("Count");
            game.ResolveStack();
        }

        [Test]
        public void NewBloodChangesATypeInTheWholeText()
        {
            var game = Start();
            var vampire = game.Put(0, Creature("Count", "{B}", 1, 1, "Vampire"));
            var druid = game.Put(1, Real("Elvish Archdruid"));
            var elf = game.Put(0, Creature("Scout", "{G}", 1, 1, "Elf"));
            DrawNewBlood(game, druid);
            Assert.That(vampire.IsTapped, Is.True);
            game.Say("Elf");
            Assert.That((druid.ControllerId, druid.Name), Is.EqualTo((0, "Elvish Archdruid")), "its name stays");
            Assert.That((druid.Effective.HasType("Vampire"), druid.Effective.HasType("Elf"), druid.Effective.HasType("Druid")), Is.EqualTo((true, false, true)));
            Assert.That((vampire.Power, elf.Power, druid.Power), Is.EqualTo((2, 1, 2)), "other Vampire creatures get +1/+1");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            TakeMana(game, 0, druid);
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(2), "one for each Vampire");
            // It is a new object once it comes back.
            game.Resolve(0, Blink, "W", On(druid));
            Assert.That((druid.ControllerId, druid.Effective.HasType("Vampire"), druid.Effective.HasType("Elf")), Is.EqualTo((1, false, true)));
        }

        [Test]
        public void NewBloodWithATypeThatIsNotThereOnlyTakesTheCreature()
        {
            var game = Start();
            game.Put(0, Creature("Count", "{B}", 1, 1, "Vampire"));
            var druid = game.Put(1, Real("Elvish Archdruid"));
            DrawNewBlood(game, druid);
            Assert.That(game.Options.Contains("Artifact") || game.Options.Contains("Legendary"), Is.False);
            game.Say("Goat");
            Assert.That((druid.ControllerId, druid.Effective.HasType("Vampire"), druid.Effective.HasType("Elf")), Is.EqualTo((0, false, true)));
        }

        [Test]
        public void NewBloodLeavesWhatOthersGiveAsItIs()
        {
            var game = Start();
            var vampire = game.Put(0, Creature("Count", "{B}", 1, 1, "Vampire"));
            var cat = game.Put(1, MockDecks.Card("Cat Hero", "{W}", "Creature — Cat Warrior", "Other non-Cat creatures you control have trample.", 2, 2));
            game.Put(1, MockDecks.Card("Collar", "{W}", "Enchantment", "Each Warrior has \"Cats you control get +1/+1.\""));
            var kitten = game.Put(0, Creature("Kitten", "{W}", 1, 1, "Cat"));
            DrawNewBlood(game, cat);
            game.Say("Cat");
            // Its own text now speaks of Vampires, and the ability from the enchantment still of Cats.
            Assert.That((vampire.HasKeyword(Keyword.Trample), kitten.HasKeyword(Keyword.Trample)), Is.EqualTo((false, true)));
            Assert.That((kitten.Power, cat.Power, cat.Name), Is.EqualTo((2, 2, "Cat Hero")));
        }

        [Test]
        public void BloatflySwarmLosesCountersInsteadOfTakingDamage()
        {
            var game = Start();
            var swarm = game.Resolve(0, Real("Bloatfly Swarm"), "BCCC");
            Assert.That(Counters(swarm), Is.EqualTo(5));
            game.Resolve(0, Bolt, "R", On(swarm));
            Assert.That((Counters(swarm), swarm.DamageMarked), Is.EqualTo((2, 0)));
            Assert.That(Enumerable.Range(0, 4).Select(p => Radiation(game, p)), Is.EqualTo(new[] { 3, 3, 3, 3 }));
            // Only as many as there are.
            game.Resolve(0, Bolt, "R", On(swarm));
            Assert.That((swarm.Zone, Radiation(game, 0), Radiation(game, 1)), Is.EqualTo((ZoneType.Graveyard, 5, 5)));
        }

        [Test]
        public void BloatflySwarmTakesDamageWithoutCounters()
        {
            var game = Start();
            var swarm = game.Put(0, Real("Bloatfly Swarm"));
            game.Put(0, MockDecks.Card("Anthem", "{W}", "Enchantment", "Creatures you control get +4/+4."));
            game.Resolve(0, Bolt, "R", On(swarm));
            Assert.That((swarm.DamageMarked, Radiation(game, 0)), Is.EqualTo((3, 0)));
        }

        [Test]
        public void BloatflySwarmLosesCountersForDamageThatCannotBePreventedToo()
        {
            var game = Start();
            var swarm = game.Resolve(0, Real("Bloatfly Swarm"), "BCCC");
            game.Put(0, MockDecks.Card("Anthem", "{W}", "Enchantment", "Creatures you control get +4/+4."));
            game.Resolve(0, MockDecks.Card("Sureshot", "{R}", "Instant", "Damage can't be prevented this turn. Sureshot deals 3 damage to target creature."), "R", On(swarm));
            Assert.That((Counters(swarm), swarm.DamageMarked, Radiation(game, 2)), Is.EqualTo((2, 3, 3)));
        }

        [Test]
        public void KharnChangesSidesInsteadOfTakingDamage()
        {
            var game = Start();
            var kharn = game.Put(0, Real("Khârn the Betrayer"));
            game.Resolve(0, Bolt, "R", On(kharn));
            Assert.That(game.Options, Is.EquivalentTo(new[] { "P1", "P2", "P3" }));
            game.Say("P2");
            Assert.That((kharn.ControllerId, kharn.DamageMarked), Is.EqualTo((2, 0)));
            Assert.That(game.State.Stack.Single().ControllerId, Is.EqualTo(0), "whoever lost it draws");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 2, 0, 0, 0 }));
        }

        [Test]
        public void KharnChangesSidesForEachDamageOfOneSpell()
        {
            var game = Start();
            var kharn = game.Put(1, Real("Khârn the Betrayer"));
            game.Resolve(0, MockDecks.Card("Twin Shock", "{R}", "Instant", "Twin Shock deals 1 damage to target creature. Twin Shock deals 1 damage to that creature. You gain 1 life."), "R", On(kharn));
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "its controller chooses");
            game.Say("P3");
            Assert.That((game.State.PendingChoice.PlayerId, game.Player(0).Life), Is.EqualTo((3, 40)), "in the middle of the spell");
            game.Say("P0");
            Assert.That((kharn.ControllerId, game.Player(0).Life), Is.EqualTo((0, 41)));
            Assert.That(game.State.Stack.Select(s => s.ControllerId), Is.EquivalentTo(new[] { 1, 3 }), "one for each player who lost it");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 0, 2, 0, 2 }));
        }

        [Test]
        public void KharnDrawsWhenItDiesOrIsStolen()
        {
            var game = Start();
            var kharn = game.Put(1, Real("Khârn the Betrayer"));
            game.Resolve(0, Theft, "U", On(kharn));
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 0, 2, 0, 0 }));
            game.Resolve(0, Murder, "B", On(kharn));
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 2, 2, 0, 0 }));
        }

        [Test]
        public void TheIrencragBecomesEverflame()
        {
            var game = Start();
            var crag = game.Put(0, Real("The Irencrag"));
            var hero = game.Resolve(0, Legend("Chandra"), "R");
            game.ResolveStack();
            game.Choose(0);
            game.ResolveStack();
            Assert.That((crag.Name, crag.Effective.HasType("Equipment"), crag.Effective.HasType("Artifact"), crag.Effective.HasType("Legendary")), Is.EqualTo(("Everflame, Heroes' Legacy", true, true, true)));
            Assert.That(ManaActions(game, 0, crag), Is.Empty, "it lost its other abilities");
            game.GiveMana(0, "CCC");
            game.Use(0, crag, "Equip", On(hero));
            game.ResolveStack();
            Assert.That((hero.Power, hero.Toughness), Is.EqualTo((4, 4)));
            // It stays that way, and no other hero changes anything.
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Legend("Gideon"), "R");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice == null, crag.Name, hero.Power), Is.EqualTo((true, "Everflame, Heroes' Legacy", 4)));
        }

        [Test]
        public void TheIrencragMayStayWhatItIs()
        {
            var game = Start();
            var crag = game.Put(0, Real("The Irencrag"));
            game.Resolve(0, TestGame.Bear, "GC");
            Assert.That(game.State.PendingChoice == null && game.State.Stack.Count == 0, Is.True, "only legendary creatures");
            game.Resolve(0, Legend("Chandra"), "R");
            game.ResolveStack();
            game.Choose(1);
            game.ResolveStack();
            Assert.That((crag.Name, crag.Effective.HasType("Equipment"), ManaActions(game, 0, crag).Count), Is.EqualTo(("The Irencrag", false, 1)));
        }

        [Test]
        public void GemcutterBuccaneerMakesEquipmentOfTreasures()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var pirate = game.Resolve(0, Real("Gemcutter Buccaneer"), "RCCC");
            game.ResolveStack();
            var treasure = game.Named(0, "Treasure").Single();
            Assert.That((treasure.IsTapped, treasure.Effective.HasType("Equipment"), treasure.Effective.HasType("Treasure")), Is.EqualTo((true, true, true)));
            game.GiveMana(0, "C");
            var cheap = new ActivateAbility(0, treasure.InstanceId, treasure.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Pirate")), new[] { On(bear) });
            Assert.That(ActionRules.GetError(game.State, cheap), Is.Not.Null, "for {1} only a Pirate");
            game.Use(0, treasure, "Pirate", On(pirate));
            game.ResolveStack();
            Assert.That((pirate.Power, pirate.Toughness), Is.EqualTo((3, 3)));
            game.GiveMana(0, "CCC");
            game.Use(0, treasure, "quip {3}", On(bear));
            game.ResolveStack();
            Assert.That((pirate.Power, bear.Power, bear.Toughness), Is.EqualTo((1, 4, 2)));
            // Without the pirate it is only a Treasure, and falls off.
            game.Resolve(0, Murder, "B", On(pirate));
            Assert.That((bear.Power, treasure.AttachedToId, treasure.Zone), Is.EqualTo((2, (int?)null, ZoneType.Battlefield)));
        }

        [Test]
        public void SecretArcadeMakesEnchantmentsOfPermanentsAndSpells()
        {
            var game = Start();
            var (bear, land, other) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Forest), game.Put(1, TestGame.Bear));
            var grave = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Muse", "{1}", "Artifact", "Whenever you cast an enchantment spell, draw a card."));
            var room = game.Put(0, Faces("Secret Arcade"), ZoneType.Hand);
            game.GiveMana(0, "WCCCC");
            game.Submit(new CastSpell(0, room.InstanceId, faceIndex: 0));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1), "the Room itself is an enchantment spell");
            bool IsEnchantment(CardInstance card) => card.Effective.HasType("Enchantment");
            Assert.That((IsEnchantment(bear), IsEnchantment(land), IsEnchantment(other), IsEnchantment(grave)), Is.EqualTo((true, false, false, false)));
            game.Resolve(0, Creature("Cub", "{G}", 1, 1), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2), "a creature spell is an enchantment spell now");
            game.Resolve(0, Healing, "W");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2), "an instant is no permanent spell");
        }

        [Test]
        public void SquanderedResourcesMakesWhatALandCouldProduce()
        {
            var game = Start();
            var waste = game.Put(0, Real("Squandered Resources"));
            var (forest, grove) = (game.Put(0, TestGame.Forest), game.Put(0, MockDecks.Card("Grove", "", "Land", "{T}: Add {R} or {W}.")));
            grove.IsTapped = true;
            Assert.That(ManaActions(game, 0, waste).Count, Is.EqualTo(3), "G, R and W");
            var red = ManaActions(game, 0, waste).Single(a => waste.Effective.ManaOptions.ElementAt(a.OptionIndex).Produces.SequenceEqual(new[] { ManaType.R }));
            game.Submit(red);
            if (game.State.PendingChoice != null) game.Say("Grove");
            Assert.That((game.Player(0).ManaPool[ManaType.R], game.Player(0).ManaPool.Total, grove.Zone, forest.Zone), Is.EqualTo((1, 1, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void SquanderedResourcesTakesALandWithoutManaForNothing()
        {
            var game = Start();
            var waste = game.Put(0, Real("Squandered Resources"));
            Assert.That(ManaActions(game, 0, waste), Is.Empty);
            var cave = game.Put(0, MockDecks.Card("Cave", "", "Land", "{T}: You gain 1 life."));
            game.Submit(ManaActions(game, 0, waste).Single());
            Assert.That((game.Player(0).ManaPool.Total, cave.Zone), Is.EqualTo((0, ZoneType.Graveyard)));
        }

        [Test]
        public void TyvarCountsTheManaOfEachCreature()
        {
            var game = Start();
            var elf = game.Put(0, MockDecks.Card("Sprite", "{G}", "Creature — Elf", "{T}: Add {G}{G}{G}.", 1, 1));
            var second = game.Put(0, MockDecks.Card("Dryad", "{G}", "Creature — Dryad", "{T}: Add {G}.", 1, 1));
            var other = game.Put(1, MockDecks.Card("Dryad", "{G}", "Creature — Dryad", "{T}: Add {G}.", 1, 1));
            var tyvar = game.Put(0, Real("Tyvar the Bellicose"));
            // It triggers while a spell is cast, and resolves before that.
            var cub = game.Put(0, Creature("Cub", "{1}{G}{G}", 1, 1), ZoneType.Hand);
            game.Submit(new CastSpell(0, cub.InstanceId) { TapsForMana = true });
            Assert.That((elf.IsTapped, game.State.Stack.Count), Is.EqualTo((true, 2)));
            game.PassAround();
            Assert.That((Counters(elf), cub.Zone), Is.EqualTo((3, ZoneType.Stack)));
            game.ResolveStack();
            // Once each turn for each creature.
            elf.IsTapped = false;
            TakeMana(game, 0, elf);
            TakeMana(game, 0, second);
            game.ResolveStack();
            Assert.That((Counters(elf), Counters(second), Counters(other)), Is.EqualTo((3, 1, 0)));
            // Another Tyvar gives another ability.
            game.Resolve(0, Blink, "W", On(tyvar));
            elf.IsTapped = false;
            TakeMana(game, 0, elf);
            game.ResolveStack();
            Assert.That(Counters(elf), Is.EqualTo(6));
        }

        [Test]
        public void TyvarGivesAttackingElvesDeathtouch()
        {
            var game = Start();
            var (elf, bear, home) = (game.Put(0, Creature("Scout", "{G}", 1, 1, "Elf")), game.Put(0, TestGame.Bear), game.Put(0, Creature("Guard", "{G}", 1, 1, "Elf")));
            game.Put(0, Real("Tyvar the Bellicose"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((elf, At(1)), (bear, At(1)));
            game.ResolveStack();
            Assert.That((elf.HasKeyword(Keyword.Deathtouch), bear.HasKeyword(Keyword.Deathtouch), home.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((true, false, false)));
        }

        // ---------------------------------------------------------------- Sneak

        /// <summary>Ninja Teen at a level, and a creature that attacks player 1. The game is in the declare blockers step.</summary>
        private static CardInstance AttackWithNinjaTeen(TestGame game, int level, params CardInstance[] blockers)
        {
            var teen = game.Put(0, Real("Ninja Teen"));
            game.GiveMana(0, "BBC");
            for (var i = 2; i <= level; i++)
            {
                game.Use(0, teen, "Level " + i);
                game.ResolveStack();
            }
            var scout = game.Put(0, Creature("Scout", "{G}", 1, 1));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((scout, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1, blockers.Select(b => new BlockDeclaration(b.InstanceId, scout.InstanceId)).ToArray()));
            return scout;
        }

        [Test]
        public void NinjaTeenCastsCreaturesFromTheGraveyardWithSneak()
        {
            var game = Start();
            var (ogre, spell) = (game.Put(0, Creature("Ogre", "{6}{R}", 5, 5), ZoneType.Graveyard), game.Put(0, Healing, ZoneType.Graveyard));
            Rich(game, 0);
            Assert.That(CanPlay(game, 0, ogre), Is.False);
            var scout = AttackWithNinjaTeen(game, 3);
            game.GiveMana(0, "BCCC");
            Assert.That((CanPlay(game, 0, ogre), CanPlay(game, 0, spell)), Is.EqualTo((true, false)));
            game.Submit(new CastSpell(0, ogre.InstanceId, option: "Sneak"));
            if (game.State.PendingChoice != null) game.Say("Scout");
            Assert.That((scout.Zone, ogre.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, ZoneType.Stack, 0)));
            game.PassAround();
            game.ResolveStack();
            Assert.That((ogre.Zone, ogre.IsTapped, IsAttacking(game, ogre)), Is.EqualTo((ZoneType.Battlefield, true, true)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.ResolveStack();
            // 5 and 1 from the second level, and 1 for the scout that left.
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 33, 39, 39 }));
        }

        [Test]
        public void NinjaTeenNeedsAnUnblockedAttackerAndTheThirdLevel()
        {
            foreach (var (level, isBlocked) in new[] { (2, false), (3, true) })
            {
                var game = Start();
                var ogre = game.Put(0, Creature("Ogre", "{6}{R}", 5, 5), ZoneType.Graveyard);
                var guard = game.Put(1, TestGame.Bear);
                var other = game.Put(1, TestGame.Bear);
                AttackWithNinjaTeen(game, level, isBlocked ? new[] { guard, other } : new CardInstance[0]);
                game.GiveMana(0, "BCCC");
                Assert.That(CanPlay(game, 0, ogre), Is.False, $"level {level}, blocked {isBlocked}");
            }
        }

        [Test]
        public void NinjaTeenAlsoUsesTheSneakAbilityOfTheCard()
        {
            var game = Start();
            var splinter = game.Put(0, Real("Splinter, Hamato Yoshi"), ZoneType.Graveyard);
            AttackWithNinjaTeen(game, 3);
            game.GiveMana(0, "B");
            Assert.That(CanPlay(game, 0, splinter), Is.True, "its own costs {B}");
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, splinter.InstanceId));
            Assert.That(game.Options.Count(o => o.StartsWith("Sneak")), Is.EqualTo(2), "any of its sneak abilities");
        }

        [Test]
        public void SneakAlsoWorksWithAPermissionToPlayTheCard()
        {
            var game = Start();
            var scout = game.Put(0, Creature("Scout", "{G}", 1, 1));
            var splinter = game.PutOnTop(0, Real("Splinter, Hamato Yoshi"));
            game.Resolve(0, MockDecks.Card("Peek", "{R}", "Sorcery", "Exile the top card of your library. You may play that card this turn."), "R");
            Assert.That(splinter.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((scout, At(1)));
            game.GiveMana(0, "B");
            Assert.That(CanPlay(game, 0, splinter), Is.False, "nothing is unblocked yet");
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.GiveMana(0, "B");
            game.Submit(new CastSpell(0, splinter.InstanceId));
            if (game.State.PendingChoice != null) game.Say("Scout");
            game.ResolveStack();
            Assert.That((splinter.Zone, splinter.IsTapped, IsAttacking(game, splinter), scout.Zone), Is.EqualTo((ZoneType.Battlefield, true, true, ZoneType.Hand)));
        }
    }
}

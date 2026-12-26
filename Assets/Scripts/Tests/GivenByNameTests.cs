using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Abilities that name the Equipment or Aura which gives them: "that name refers only to the specific object which is that first ability's source" (201.5a), and not to the creature
    /// that has the ability, nor to another permanent with the same name.
    /// </summary>
    public sealed class GivenByNameTests
    {
        private static CardDefinition Named(string name, int power, int toughness, string text = "", string type = "Elf", string cost = "{G}") =>
            MockDecks.Creature(name, cost, type, power, toughness, text);

        private static IGameEffects Effects(TestGame game) => game.Engine;

        private static int Life(TestGame game, int player) => game.Player(player).Life;

        /// <summary>Puts an Equipment on the table that is attached already.</summary>
        private static CardInstance Equip(TestGame game, string name, CardInstance creature, int player = 0)
        {
            var equipment = game.Put(player, Real(name));
            Effects(game).Attach(equipment.InstanceId, creature.InstanceId);
            return equipment;
        }

        private static CardInstance Enchant(TestGame game, string name, CardInstance creature, string mana, int player = 0) => game.Resolve(player, Real(name), mana, On(creature));

        private static bool CanUse(TestGame game, int player, CardInstance card, int ability, params GameTarget[] targets) =>
            ActionRules.GetError(game.State, new ActivateAbility(player, card.InstanceId, ability, targets)) == null;

        private static void Pass(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        // ---------------------------------------------------------------- What the Equipment does itself

        [Test]
        public void BlazingTorchDealsTheDamageItself()
        {
            // "The source of the damage is Blazing Torch, not the equipped creature."
            var game = new TestGame(2).Main();
            var cleric = game.Put(0, Named("Cleric", 1, 1, "Lifelink\nWhenever this creature deals damage, you gain 10 life."));
            var torch = Equip(game, "Blazing Torch", cleric);
            game.Use(0, cleric, "Blazing Torch deals 2 damage", GameTarget.Player(1));
            Assert.That((torch.Zone, cleric.Zone, cleric.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true)));
            game.ResolveStack();
            Assert.That((Life(game, 0), Life(game, 1)), Is.EqualTo((40, 38)));
        }

        [Test]
        public void BlazingTorchCannotHurtWhatIsProtectedFromArtifacts()
        {
            // "However, the equipped creature's ability is what targets the permanent or player. If Blazing Torch is equipped to a red creature, for example, the ability couldn't target a
            // creature with protection from red. It could target a creature with protection from artifacts, but all the damage would be prevented."
            var game = new TestGame(2).Main();
            var goblin = game.Put(0, Named("Goblin", 1, 1, type: "Goblin", cost: "{R}"));
            var fromRed = game.Put(1, Named("Red Hater", 2, 2, "Protection from red"));
            var fromArtifacts = game.Put(1, Named("Artifact Hater", 2, 2, "Protection from artifacts"));
            Equip(game, "Blazing Torch", goblin);
            Assert.That(CanUse(game, 0, goblin, 0, On(fromRed)), Is.False);
            Assert.That(CanUse(game, 0, goblin, 0, On(fromArtifacts)), Is.True);
            game.Use(0, goblin, "Blazing Torch deals 2 damage", On(fromArtifacts));
            game.ResolveStack();
            Assert.That((fromArtifacts.Zone, fromArtifacts.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [TestCase("Blazing Torch", "")]
        [TestCase("Ninja's Kunai", "CC")]
        public void NobodyCanSacrificeTheEquipmentOfSomebodyElse(string name, string mana)
        {
            // "If a player gains control of a creature equipped with an opponent's Ninja's Kunai without also gaining control of the Equipment, they cannot activate the ability it grants the
            // equipped creature because you cannot sacrifice permanents you don't control."
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            Equip(game, name, bear);
            if (mana.Length > 0) game.GiveMana(1, mana);
            Pass(game, 1);
            Assert.That(CanUse(game, 1, bear, 0, GameTarget.Player(0)), Is.False);
        }

        [Test]
        public void NinjasKunaiIsSacrificedForThreeDamage()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var (used, other) = (Equip(game, "Ninja's Kunai", bear), game.Put(0, Real("Ninja's Kunai")));
            game.GiveMana(0, "C");
            game.Use(0, bear, "Ninja's Kunai deals 3 damage", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That((used.Zone, other.Zone, Life(game, 1)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 37)));
        }

        [Test]
        public void TrustyBoomerangComesBackAndTheCreatureStays()
        {
            var game = new TestGame(2).Main();
            var (bear, giant) = (game.Put(0, Bear), game.Put(1, Named("Giant", 5, 5)));
            var boomerang = Equip(game, "Trusty Boomerang", bear);
            game.GiveMana(0, "C");
            game.Use(0, bear, "Tap target creature", On(giant));
            game.ResolveStack();
            Assert.That((giant.IsTapped, boomerang.Zone, bear.Zone), Is.EqualTo((true, ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void EachRazorBoomerangComesBackByItself()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var boomerangs = new[] { Equip(game, "Razor Boomerang", bear), Equip(game, "Razor Boomerang", bear) };
            game.Submit(new ActivateAbility(0, bear.InstanceId, 1, new[] { GameTarget.Player(1) }));
            Assert.That(boomerangs.Select(b => b.AttachedToId), Is.EqualTo(new[] { bear.InstanceId, (int?)null }));
            game.ResolveStack();
            Assert.That(boomerangs.Select(b => b.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Hand }));
            Assert.That((Life(game, 1), bear.Zone), Is.EqualTo((39, ZoneType.Battlefield)));
        }

        [Test]
        public void RakdosRiteknifeGetsTheBlood()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var knife = Equip(game, "Rakdos Riteknife", bear);
            game.Put(0, Named("Victim", 1, 1));
            game.Use(0, bear, "Put a blood counter");
            game.Say("Sacrifice Victim");
            game.ResolveStack();
            Assert.That((knife.GetCounters("blood"), bear.GetCounters("blood"), bear.Power), Is.EqualTo((1, 0, 3)));
            for (var i = 0; i < 2; i++) game.Put(1, Forest);
            game.GiveMana(0, "BR");
            game.Use(0, knife, "sacrifices a permanent", GameTarget.Player(1));
            game.ResolveStack(game.Player(1).Battlefield[0].Name);
            Assert.That((knife.Zone, game.Player(1).Battlefield.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void EachFishingPoleIsTappedForItself()
        {
            // "The ability granted by Fishing Pole's first ability refers only to the Fishing Pole granting that ability, not any other permanent on the battlefield named Fishing Pole."
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var poles = new[] { Equip(game, "Fishing Pole", bear), Equip(game, "Fishing Pole", bear) };
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, bear.InstanceId, 1));
            Assert.That(poles.Select(p => p.IsTapped), Is.EqualTo(new[] { false, true }));
            game.ResolveStack();
            Assert.That(poles.Select(p => p.GetCounters("bait")), Is.EqualTo(new[] { 0, 1 }));
            Effects(game).SetTapped(bear.InstanceId, false);
            Assert.That((CanUse(game, 0, bear, 0), CanUse(game, 0, bear, 1)), Is.EqualTo((true, false)), "The second one is tapped.");
            game.Notice();
            // "Whenever equipped creature becomes untapped, remove a bait counter from this Equipment. If you do, create a 1/1 blue Fish creature token."
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((poles[1].GetCounters("bait"), game.Named(0, "Fish").Count), Is.EqualTo((0, 1)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ShurikenStaysWithNinjas(bool isNinja)
        {
            var game = new TestGame(2).Main();
            var thrower = game.Put(0, Named("Thrower", 1, 1, type: isNinja ? "Human Ninja" : "Human"));
            var giant = game.Put(1, Named("Giant", 5, 5));
            var shuriken = Equip(game, "Shuriken", thrower);
            game.Use(0, thrower, "Shuriken deals 2 damage", On(giant));
            Assert.That(shuriken.AttachedToId, Is.Null);
            game.ResolveStack();
            Assert.That((giant.DamageMarked, shuriken.ControllerId), Is.EqualTo((2, isNinja ? 0 : 1)));
        }

        [TestCase("Spare Dagger", 1)]
        [TestCase("Sunfire Torch", 2)]
        public void TheAttackerMaySacrificeItsEquipment(string name, int damage)
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var (used, other) = (Equip(game, name, bear), game.Put(0, Real(name)));
            game.Attack((bear, GameTarget.Player(1)));
            game.ResolveStack("Sacrifice " + name, "P1");
            Assert.That((used.Zone, other.Zone, Life(game, 1)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 40 - damage)));
        }

        [Test]
        public void TrickstersTalismanCopiesTheCreature()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var talisman = Equip(game, "Trickster's Talisman", bear);
            game.Fight(bear, GameTarget.Player(1));
            game.PassAround();
            game.ResolveStack("Sacrifice Trickster's Talisman");
            Assert.That((talisman.Zone, game.Named(0, "Bear").Count, Life(game, 1)), Is.EqualTo((ZoneType.Graveyard, 2, 37)));
        }

        // ---------------------------------------------------------------- Auras

        [Test]
        public void HeliodsPunishmentLosesItsOwnCounters()
        {
            // "If a creature is enchanted by two or more Heliod's Punishments, it has only the activated ability of the one that most recently became attached. Activating that ability removes
            // a task counter from only that one."
            var game = new TestGame(2).Main();
            var giant = game.Put(1, Named("Giant", 5, 5, "Flying"));
            var punishments = new[] { Enchant(game, "Heliod's Punishment", giant, "WC"), Enchant(game, "Heliod's Punishment", giant, "WC") };
            Assert.That((giant.HasKeyword("Flying"), giant.Effective.Activated.Count), Is.EqualTo((false, 1)));
            for (var left = 3; left >= 0; left--)
            {
                Pass(game, 1);
                game.Submit(new ActivateAbility(1, giant.InstanceId, 0));
                game.ResolveStack();
                Assert.That(punishments[0].GetCounters("task"), Is.EqualTo(4));
                if (left > 0) Assert.That(punishments[1].GetCounters("task"), Is.EqualTo(left));
                Effects(game).SetTapped(giant.InstanceId, false);
            }
            Assert.That(punishments.Select(p => p.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HoldForRansomGivesItsControllerACard(bool leavesInResponse)
        {
            // "The ability Hold for Ransom grants to the enchanted creature can be activated only by that creature's controller, who is usually not the same player who controls Hold for
            // Ransom."
            var game = new TestGame(2).Main();
            var giant = game.Put(1, Named("Giant", 5, 5));
            var ransom = Enchant(game, "Hold for Ransom", giant, "WC");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanUse(game, 0, giant, 0), Is.False);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(1, "CCCCCCC");
            game.Submit(new ActivateAbility(1, giant.InstanceId, 0));
            if (leavesInResponse) Effects(game).MoveCards(new[] { ransom.InstanceId }, ZoneType.Exile);
            game.ResolveStack();
            Assert.That((ransom.Zone, game.Player(0).Hand.Count), Is.EqualTo((leavesInResponse ? ZoneType.Exile : ZoneType.Graveyard, hand + 1)));
        }

        [Test]
        public void NettlevineBlightMovesOn()
        {
            // "Nettlevine Blight grants the triggered ability to the enchanted permanent, so "you" refers to that permanent's controller. ... The player must choose a creature or land they
            // control."
            var game = new TestGame(2).Main();
            var (giant, bear, land) = (game.Put(1, Named("Giant", 5, 5)), game.Put(1, Bear), game.Put(1, Forest));
            game.Put(0, Named("Mine", 1, 1));
            var blight = Enchant(game, "Nettlevine Blight", giant, "BBCCCC");
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.Pass();
            game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Attach it to Bear", "Attach it to Forest" }));
            game.Say("Forest");
            Assert.That((giant.Zone, bear.Zone, blight.Zone, blight.AttachedToId), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield, (int?)land.InstanceId)));
        }

        [TestCase("stays")]
        [TestCase("aura left")]
        [TestCase("no creature")]
        public void ShiftingShadowShiftsToTheNextCreature(string what)
        {
            // "If you don't reveal a creature card this way, you'll just reveal and randomize your library and Shifting Shadow becomes attached to nothing. It will be put into its owner's
            // graveyard as a state-based action." "If the Shifting Shadow leaves the battlefield after the triggered ability it grants has triggered but before it resolves, you'll destroy the
            // creature it enchanted ..., then reveal cards and put a creature card onto the battlefield. Shifting Shadow won't become attached to it."
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var next = what == "no creature" ? null : game.PutOnTop(0, Named("Next", 3, 3));
            game.PutOnTop(0, TestCards.LightningBolt);
            var shadow = Enchant(game, "Shifting Shadow", bear, "RCC");
            Assert.That(bear.HasKeyword("Haste"), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (what == "aura left") Effects(game).MoveCards(new[] { shadow.InstanceId }, ZoneType.Exile);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            if (next != null) Assert.That(next.Zone, Is.EqualTo(ZoneType.Battlefield));
            if (what == "stays") Assert.That((shadow.AttachedToId, next.HasKeyword("Haste")), Is.EqualTo(((int?)next.InstanceId, true)));
            else Assert.That(shadow.Zone, Is.EqualTo(what == "aura left" ? ZoneType.Exile : ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- "It gets ... instead as long as"

        [Test]
        public void MindCarverGivesMoreInsteadOfBoth()
        {
            var game = new TestGame(3).Main();
            var bear = game.Put(0, Bear);
            Equip(game, "Mind Carver", bear);
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((3, 2)));
            for (var i = 0; i < 8; i++) game.Put(0, Forest, ZoneType.Graveyard);
            Assert.That(bear.Power, Is.EqualTo(3), "Only the graveyards of opponents count.");
            for (var i = 0; i < 8; i++) game.Put(1, Forest, ZoneType.Graveyard);
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((5, 3)));
        }

        [Test]
        public void GownAndFineryHelpEachOther()
        {
            var game = new TestGame(2).Main();
            var (bride, groom, foe) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear));
            Equip(game, "Bride's Gown", bride);
            Assert.That((bride.Power, bride.Toughness, bride.HasKeyword("First strike")), Is.EqualTo((4, 2, false)));
            var finery = Equip(game, "Groom's Finery", foe);
            Assert.That(bride.Toughness, Is.EqualTo(2), "That creature is not yours.");
            Effects(game).Attach(finery.InstanceId, groom.InstanceId);
            Assert.That((bride.Power, bride.Toughness, bride.HasKeyword("First strike")), Is.EqualTo((4, 4, true)));
            Assert.That((groom.Power, groom.Toughness, groom.HasKeyword("Deathtouch")), Is.EqualTo((4, 4, true)));
        }

        [Test]
        public void PrecipitousDropGetsWorseAfterADungeon()
        {
            var game = new TestGame(2).Main();
            var giant = game.Put(1, Named("Giant", 9, 9));
            game.Cast(0, Real("Precipitous Drop"), "BCC", On(giant));
            Finish();
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((7, 7)));
            for (var i = 0; i < 3; i++)
            {
                game.Cast(0, TestCards.Instant("Venture into the dungeon."), "G");
                Finish();
            }
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((4, 4)));

            // The first dungeon and the first room of each choice: Lost Mine of Phandelver has four rooms.
            void Finish()
            {
                while (game.State.Stack.Count > 0 || game.State.PendingChoice != null)
                {
                    if (game.State.PendingChoice == null) game.Pass();
                    else if (game.Options.Any(o => o.Contains("Lost Mine"))) game.Say("Lost Mine");
                    else game.Choose(0);
                }
            }
        }

        // ---------------------------------------------------------------- Any card with that name

        [Test]
        public void RekindlingPhoenixRisesFromItsEmber()
        {
            var game = new TestGame(2).Main();
            var phoenix = game.Put(0, Real("Rekindling Phoenix"));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            Effects(game).Destroy(new[] { phoenix.InstanceId });
            game.Notice();
            game.ResolveStack();
            var ember = game.Named(0, "Elemental").Single();
            Assert.That((ember.Power, ember.Toughness), Is.EqualTo((0, 1)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((phoenix.Zone, phoenix.HasKeyword("Haste"), bear.Zone, game.Named(0, "Elemental").Count), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Graveyard, 0)));
        }

        [Test]
        public void TheEmberStaysWithoutAPhoenixInTheGraveyard()
        {
            // "If you don't have a card named Rekindling Phoenix in your graveyard, the Elemental token's ability is immediately removed from the stack after it triggers and you won't
            // sacrifice the token."
            var game = new TestGame(2).Main();
            var phoenix = game.Put(0, Real("Rekindling Phoenix"));
            game.Put(0, Bear, ZoneType.Graveyard);
            Effects(game).Destroy(new[] { phoenix.InstanceId });
            game.Notice();
            game.ResolveStack();
            game.Engine.MoveCard(phoenix, ZoneType.Exile);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((game.State.Stack.Count, game.Named(0, "Elemental").Count), Is.EqualTo((0, 1)));
        }

        [Test]
        public void DeathpactAngelIsAnyCardWithThatName()
        {
            // "The card named Deathpact Angel that you return to the battlefield doesn't necessarily have to be the same one that created the token you sacrificed."
            var game = new TestGame(2).Main();
            var angel = game.Put(0, Real("Deathpact Angel"));
            var (other, bear) = (game.Put(0, Real("Deathpact Angel"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            Effects(game).Destroy(new[] { angel.InstanceId });
            game.Notice();
            game.ResolveStack();
            game.Engine.MoveCard(angel, ZoneType.Exile);
            var cleric = game.Named(0, "Cleric").Single();
            cleric.SummoningSickness = false;
            game.GiveMana(0, "CCCWBB");
            game.Submit(new ActivateAbility(0, cleric.InstanceId, 0));
            game.ResolveStack();
            Assert.That((other.Zone, bear.Zone, cleric.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void TheWolfHearsEveryCall()
        {
            // "First a 1/1 token is created, then the Sound the Call card is put into your graveyard, which makes the token 2/2."
            var game = new TestGame(2).Main();
            game.Resolve(0, Real("Sound the Call"), "CCG");
            var wolf = game.Named(0, "Wolf").Single();
            Assert.That((wolf.Power, wolf.Toughness), Is.EqualTo((2, 2)));
            game.Put(1, Real("Sound the Call"), ZoneType.Graveyard);
            game.Put(1, Bear, ZoneType.Graveyard);
            Assert.That((wolf.Power, wolf.Toughness), Is.EqualTo((3, 3)));
        }

        [TestCase(1, 2)]
        [TestCase(2, 3)]
        public void FoodFightCountsPermanentsWithItsName(int fights, int damage)
        {
            var game = new TestGame(2).Main();
            for (var i = 0; i < fights; i++) game.Put(0, Real("Food Fight"));
            game.Put(1, Real("Food Fight"));
            var wand = game.Put(0, MockDecks.Card("Wand", "{1}", "Artifact", ""));
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, wand.InstanceId, 0, new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            Assert.That((wand.Zone, Life(game, 1)), Is.EqualTo((ZoneType.Graveyard, 40 - damage)));
        }
    }
}

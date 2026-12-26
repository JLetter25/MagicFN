using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Single cards with their official text: what can be paid with them, and what players would rather keep.
    public sealed partial class ManaPlannerTests
    {
        private const string Tezzeret = "Tezzeret, Betrayer of Flesh";
        private const string Krrik = "K'rrik, Son of Yawgmoth";
        private const string Urborg = "Urborg, Tomb of Yawgmoth";
        private const string Uthros = "Uthros, Titanic Godcore";

        private static CardDefinition Find(string name)
        {
            var basic = Array.IndexOf(new[] { "Plains", "Island", "Swamp", "Mountain", "Forest" }, name);
            return basic >= 0 ? MockDecks.BasicLand("WUBRG"[basic]) : name == "Treasure" ? Treasure : RealCards.Real(name);
        }

        /// <summary>Puts cards in front of a player, such as "Sol Ring; 3 Swamp".</summary>
        private void PutCards(string cards, int player = 0)
        {
            foreach (var part in cards.Split(new[] { "; " }, StringSplitOptions.None))
            {
                var count = char.IsDigit(part[0]) ? part[0] - '0' : 1;
                for (var i = 0; i < count; i++) _game.Put(player, Find(char.IsDigit(part[0]) ? part.Substring(2) : part));
            }
        }

        private CardInstance Mine(string name) => _game.Player(0).Battlefield.First(c => c.Name == name);

        /// <summary>Casts a spell with this cost, and lists what was used for it. What has been sacrificed has a "!".</summary>
        /// <returns>Null when the game does not offer it.</returns>
        private string Pay(string cost) => Pay(Spell(cost));

        private string Pay(CardDefinition definition)
        {
            var spell = _game.Put(0, definition, ZoneType.Hand);
            if (!CanCast(spell)) return null;
            var before = _game.Player(0).Battlefield.Where(c => !c.IsTapped).ToList();
            _game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
            // The first target, or the usual way to cast it.
            while (_game.State.PendingChoice != null) _game.Choose(0);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack));
            return string.Join(", ", before.Where(c => c.IsTapped || c.Zone != ZoneType.Battlefield).Select(c => c.Zone == ZoneType.Battlefield ? c.Name : c.Name + "!").OrderBy(n => n, StringComparer.Ordinal));
        }

        /// <summary>What the player reads about the last mana ability of a card.</summary>
        private string DescribeLast(string name)
        {
            var card = Mine(name);
            return new TapForMana(0, card.InstanceId, card.Effective.ManaOptions.Count - 1).Describe(_game.State);
        }

        // ---------------------------------------------------------------- Abilities that cost mana

        [TestCase("Study Hall; Swamp", "{W}", "Study Hall, Swamp")]
        [TestCase("Study Hall; Swamp", "{W}{B}", null)]
        [TestCase("Talon Gates of Madara; Swamp", "{W}", "Swamp, Talon Gates of Madara")]
        // "One mana of any color in your commander's color identity", which is {W}{U} here.
        [TestCase("Opal Palace; Swamp", "{U}", "Opal Palace, Swamp")]
        [TestCase("Opal Palace; Swamp", "{R}", null)]
        // "Add five mana in any combination of colors."
        [TestCase("Cascading Cataracts; 5 Swamp", "{W}{W}{U}{U}{G}", "Cascading Cataracts, Swamp, Swamp, Swamp, Swamp, Swamp")]
        [TestCase("Cascading Cataracts; 4 Swamp", "{W}", null)]
        // "Add {W}{U}{B}{R}{G}."
        [TestCase("Crystal Quarry; 5 Swamp", "{W}{U}{B}{R}{G}", "Crystal Quarry, Swamp, Swamp, Swamp, Swamp, Swamp")]
        [TestCase("Crystal Quarry; 5 Swamp", "{W}{W}{U}{U}{G}", null)]
        // "{W/U}, {T}: Add {W}{W}, {W}{U}, or {U}{U}."
        [TestCase("Mystic Gate; Birds of Paradise", "{W}{W}", "Birds of Paradise, Mystic Gate")]
        [TestCase("Mystic Gate; Swamp", "{W}{W}", null)]
        public void OtherManaPaysForAnAbilityThatMakesColors(string cards, string cost, string used)
        {
            _game.Player(0).CommanderColorIdentity = new[] { "W", "U" };
            PutCards(cards);
            Assert.That(Pay(cost), Is.EqualTo(used));
        }

        // "Whenever you tap a land for mana, add one mana of any type that land produced." So the sixth mana has one of the colors that were chosen for the five.
        [TestCase("{W}{W}{U}{U}{R}{G}", "Cascading Cataracts, Swamp, Swamp, Swamp")]
        [TestCase("{W}{W}{U}{U}{R}{G}{G}", null)]
        public void MirarisWakeAddsToAnyCombinationOfColors(string cost, string used)
        {
            PutCards("Cascading Cataracts; 3 Swamp; Mirari's Wake");
            Assert.That(Pay(cost), Is.EqualTo(used));
        }

        [Test]
        public void FiveColorsAreChosenOneAfterTheOther()
        {
            PutCards("Cascading Cataracts");
            _game.GiveMana(0, "CCCCC");
            _game.Submit(new TapForMana(0, Mine("Cascading Cataracts").InstanceId, 1));
            _game.Say("{G}", "{U}", "{U}", "{B}", "{W}");
            Assert.That(_game.Player(0).ManaPool.ToString(), Is.EqualTo("{W}{U}{U}{B}{G}"));
        }

        // "If you spend this mana to cast your commander, it enters with a number of additional +1/+1 counters on it equal to the number of times it's been cast from the command zone this game."
        [Test]
        public void OpalPalaceHelpsTheCommanderThatItPaysFor()
        {
            PutCards("Opal Palace; 3 Swamp");
            _game.Player(0).CommanderColorIdentity = new[] { "W" };
            var commander = _game.Put(0, MockDecks.Creature("Test Captain", "{2}{W}", "Human", 2, 2), ZoneType.Command, true);
            CastAndListTapped(commander);
            _game.ResolveStack();
            Assert.That(commander.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Abilities that count permanents

        // With Urborg every land is a Swamp. What is sacrificed for the {2} of Cabal Coffers is gone by the time it counts them, and what is only tapped is not.
        [TestCase("Cabal Coffers; Crystal Vein; Swamp; " + Urborg, "{6}", "Cabal Coffers, Crystal Vein!, Swamp, " + Urborg)]
        [TestCase("Cabal Coffers; Crystal Vein; Swamp; " + Urborg, "{5}", "Cabal Coffers, Crystal Vein, Swamp, " + Urborg)]
        [TestCase("Cabal Coffers; Crystal Vein; Swamp; " + Urborg, "{7}", null)]
        [TestCase("Cabal Coffers; Crystal Vein; " + Urborg, "{3}", "Cabal Coffers, Crystal Vein, " + Urborg)]
        [TestCase("Cabal Coffers; Crystal Vein; " + Urborg, "{4}", "Cabal Coffers, Crystal Vein!, " + Urborg)]
        [TestCase("Cabal Coffers; Crystal Vein; " + Urborg, "{5}", null)]
        [TestCase("Magus of the Coffers; 4 Swamp", "{B}{B}{B}{B}{B}{B}", "Magus of the Coffers, Swamp, Swamp, Swamp, Swamp")]
        [TestCase("Magus of the Coffers; 4 Swamp", "{7}", null)]
        // "{U}, {T}: Add {U} for each artifact you control", and a Treasure is one until it is sacrificed.
        [TestCase("Island; 2 Treasure; " + Uthros, "{4}", "Island, Treasure!, Treasure!, " + Uthros)]
        [TestCase("Island; 2 Treasure; " + Uthros, "{5}", null)]
        [TestCase("3 Treasure; " + Uthros, "{4}", "Treasure!, Treasure!, Treasure!, " + Uthros)]
        [TestCase("3 Treasure; " + Uthros, "{5}", null)]
        public void WhatIsSacrificedFirstDoesNotCountAnyMore(string cards, string cost, string used)
        {
            PutCards(cards);
            foreach (var land in _game.Named(0, Uthros)) land.AddCounters("charge", 12);
            Assert.That(Pay(cost), Is.EqualTo(used));
        }

        [TestCase("{6}", null)]
        [TestCase("{5}", "Cabal Coffers, Crystal Vein!")]
        public void CabalCoffersDoNotCountTheLandThatPaidForThem(string cost, string used)
        {
            // There are six Swamps, but only these two can still be tapped.
            PutCards("Cabal Coffers; Crystal Vein; 3 Swamp; " + Urborg);
            foreach (var land in _game.Player(0).Battlefield.Where(c => c.Name == "Swamp" || c.Name == Urborg)) land.IsTapped = true;
            _game.State.Touch();
            Assert.That(Pay(cost), Is.EqualTo(used));
        }

        // Affinity makes it cheaper for each artifact. What the spell costs is fixed before the mana is made for it (601.2f), so the Treasure still counts.
        [Test]
        public void ATreasureThatMadeTheSpellCheaperPaysForItToo()
        {
            PutCards("2 Treasure");
            Assert.That(Pay(RealCards.Real("Emry, Lurker of the Loch")), Is.EqualTo("Treasure!"));
        }

        // ---------------------------------------------------------------- What does not come back

        // A counter comes before a Treasure, and the last one after it, because the land goes with it.
        [TestCase("Vivid Creek", "charge", 2, "Vivid Creek")]
        [TestCase("Vivid Creek", "charge", 1, "Vivid Creek")]
        [TestCase("Gemstone Mine", "mining", 2, "Gemstone Mine")]
        [TestCase("Gemstone Mine", "mining", 1, "Treasure!")]
        public void ACounterIsWorthLessThanATreasureUnlessTheLandGoesWithIt(string land, string counter, int count, string used)
        {
            PutCards(land + "; Treasure");
            Mine(land).AddCounters(counter, count);
            Assert.That(Pay("{B}"), Is.EqualTo(used));
        }

        [Test]
        public void ALandThatMakesTheColorAnywayKeepsItsCounter()
        {
            PutCards("Vivid Creek");
            Mine("Vivid Creek").AddCounters("charge", 2);
            Assert.That(Pay("{U}"), Is.EqualTo("Vivid Creek"));
            Assert.That(Mine("Vivid Creek").GetCounters("charge"), Is.EqualTo(2));
        }

        // "{T}: Add {C}. {T}, Pay {E}: Add one mana of any color."
        [TestCase(1, "{U}{B}", null)]
        [TestCase(1, "{1}{B}", "Aether Hub, Aether Hub")]
        [TestCase(2, "{U}{B}", "Aether Hub, Aether Hub")]
        public void NoMoreEnergyIsPaidThanThereIs(int energy, string cost, string used)
        {
            PutCards("2 Aether Hub");
            _game.Player(0).ChangeCounters(CounterType.Energy, energy);
            Assert.That(Pay(cost), Is.EqualTo(used));
            Assert.That(_game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(used == null ? 1 : 0));
        }

        // Demon of Dark Schemes: "{2}{B}, Pay {E}{E}{E}{E}: Put target creature card from a graveyard onto the battlefield tapped under your control."
        [TestCase("Aether Hub; 2 Swamp", 4, true)]
        [TestCase("Aether Hub; 2 Forest", 4, false)]
        [TestCase("Aether Hub; 2 Forest", 5, true)]
        public void TheEnergyForTheRestOfTheCostIsNotSpentOnMana(string cards, int energy, bool isOffered)
        {
            PutCards("Demon of Dark Schemes; " + cards);
            _game.Player(0).ChangeCounters(CounterType.Energy, energy);
            _game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var use = LegalActionGenerator.GetPlays(_game.State, 0).OfType<ActivateAbility>().SingleOrDefault(a => a.CardId == Mine("Demon of Dark Schemes").InstanceId);
            Assert.That(use != null, Is.EqualTo(isOffered));
            if (!isOffered) return;
            _game.Submit(use);
            while (_game.State.PendingChoice != null) _game.Say("Bear");
            Assert.That((_game.State.Stack.Count, _game.Player(0).GetCounters(CounterType.Energy), _game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo((1, 0, 3)));
        }

        // "This artifact doesn't untap during your untap step."
        [TestCase("Mana Vault")]
        [TestCase("Grim Monolith")]
        [TestCase("Basalt Monolith")]
        public void WhatStaysTappedIsOnlyUsedWhenThereIsNoOtherWay(string artifact)
        {
            PutCards(artifact + "; 3 Swamp");
            Assert.That(Pay("{3}"), Is.EqualTo("Swamp, Swamp, Swamp"));
            _game.ResolveStack();
            foreach (var land in _game.Named(0, "Swamp").Skip(1)) _game.State.GetCard(land.InstanceId).IsTapped = false;
            _game.State.Touch();
            Assert.That(Pay("{4}{B}"), Is.EqualTo(artifact + ", Swamp, Swamp"));
        }

        // "Whenever an opponent taps an artifact for mana, gain control of that artifact until the end of your next turn."
        [TestCase(null, "Sol Ring; 2 Swamp", "{2}", "Sol Ring")]
        [TestCase("Treasure Nabber", "Sol Ring; 2 Swamp", "{2}", "Swamp, Swamp")]
        [TestCase("Treasure Nabber", "Sol Ring; 2 Swamp", "{4}", "Sol Ring, Swamp, Swamp")]
        // "Whenever an opponent taps a land for mana, that land doesn't untap during its controller's next untap step."
        [TestCase(null, "Thran Dynamo; Swamp", "{1}", "Swamp")]
        [TestCase("Vorinclex, Voice of Hunger", "Thran Dynamo; Swamp", "{1}", "Thran Dynamo")]
        public void WhatAnOpponentWaitsForIsNotTappedWithoutNeed(string opponents, string cards, string cost, string used)
        {
            PutCards(cards);
            if (opponents != null) PutCards(opponents, 1);
            Assert.That(Pay(cost), Is.EqualTo(used));
        }

        // ---------------------------------------------------------------- Life

        // "Whenever this land becomes tapped, it deals 1 damage to you."
        [TestCase("City of Brass", 2, "{B}", "City of Brass")]
        [TestCase("City of Brass", 1, "{B}", null)]
        // "Whenever a player taps a land for mana, this enchantment deals 1 damage to that player."
        [TestCase("2 Swamp; Manabarbs", 3, "{1}{B}", "Swamp, Swamp")]
        [TestCase("2 Swamp; Manabarbs", 2, "{1}{B}", null)]
        // The same for nonbasic lands.
        [TestCase("Swamp; Underground Sea; Burning Earth", 9, "{B}", "Swamp")]
        [TestCase("Underground Sea; Burning Earth", 1, "{B}", null)]
        // "It deals triple that damage", but to pay life is no damage.
        [TestCase("Ancient Tomb; Fiery Emancipation", 7, "{2}", "Ancient Tomb")]
        [TestCase("Ancient Tomb; Fiery Emancipation", 6, "{2}", null)]
        [TestCase("Mana Confluence; Fiery Emancipation", 2, "{B}", "Mana Confluence")]
        public void NobodyDiesOfTheirOwnMana(string cards, int life, string cost, string used)
        {
            PutCards(cards);
            _game.Player(0).Life = life;
            Assert.That(Pay(cost), Is.EqualTo(used));
            while (_game.State.Stack.Count > 0 || _game.State.PendingChoice != null)
            {
                if (_game.State.PendingChoice != null) _game.Choose(0);
                else _game.ResolveStack();
            }
            Assert.That(_game.Player(0).Life, Is.Positive);
        }

        [TestCase(5, true)]
        [TestCase(4, false)]
        public void TheLifeForTheRestOfTheCostIsNotSpentOnMana(int life, bool isOffered)
        {
            PutCards("Mana Confluence");
            _game.Player(0).Life = life;
            var spell = MockDecks.Card("Test Bargain", "{B}", "Sorcery", "As an additional cost to cast this spell, pay 3 life.\nDraw a card.");
            Assert.That(Pay(spell), Is.EqualTo(isOffered ? "Mana Confluence" : null));
        }

        // Both can make {B} for 1 life, and only one of the two can make mana for nothing. At 2 life the other spell needs that.
        [Test]
        public void TheLastLifeIsNotNeededForTheNextSpell()
        {
            PutCards("Caves of Koilos; Mana Confluence");
            _game.Player(0).Life = 2;
            var other = _game.Put(0, Spell("{1}"), ZoneType.Hand);
            Assert.That(Pay("{B}"), Is.EqualTo("Mana Confluence"));
            _game.ResolveStack();
            Assert.That(CanCast(other), Is.True);
        }

        // ---------------------------------------------------------------- Mana that does more for the spell

        // "Spend this mana only to cast a creature spell of the chosen type, and that spell can't be countered."
        [TestCase("Creature — Elf", "Cavern of Souls")]
        [TestCase("Creature — Goblin", "Forest")]
        public void CavernOfSoulsIsForItsCreatureType(string type, string used)
        {
            PutCards("Cavern of Souls; Forest");
            Mine("Cavern of Souls").ChosenType = "Elf";
            Assert.That(Pay(Spell("{G}", type)), Is.EqualTo(used));
        }

        // "When that mana is spent to cast a creature spell that shares a creature type with your commander, scry 1."
        [Test]
        public void PathOfAncestryIsUsedForTheTypeOfTheCommander()
        {
            PutCards("Path of Ancestry; Forest");
            _game.Player(0).CommanderColorIdentity = new[] { "G" };
            _game.Put(0, MockDecks.Creature("Test Captain", "{2}{G}", "Elf", 2, 2), ZoneType.Command, true);
            Assert.That(Pay(Spell("{G}", "Creature — Elf")), Is.EqualTo("Path of Ancestry"));
        }

        // "When that mana is spent to cast a red instant or sorcery spell, copy that spell and you may choose new targets for the copy."
        [TestCase("Sorcery", "Pyromancer's Goggles")]
        [TestCase("Creature — Goblin", "Mountain")]
        public void PyromancersGogglesAreForRedInstantsAndSorceries(string type, string used)
        {
            PutCards("Pyromancer's Goggles; Mountain");
            Assert.That(Pay(MockDecks.Card("Test Spell", "{R}", type, type == "Sorcery" ? "Draw a card." : "", 1, 1)), Is.EqualTo(used));
        }

        // Converge and sunburst count the colors, and other cards look for certain ones.
        [TestCase("Painful Truths", "3 Swamp; Island; Plains", "Island, Plains, Swamp")]
        [TestCase("Bring to Light", "2 Forest; 2 Island; Swamp; Plains; Mountain", "Forest, Island, Mountain, Plains, Swamp")]
        [TestCase("Pentad Prism", "2 Swamp; Island", "Island, Swamp")]
        [TestCase("Etched Oracle", "3 Swamp; Island; Plains; Mountain", "Island, Mountain, Plains, Swamp")]
        [TestCase("Mythos of Snapdax", "4 Plains; Swamp; Mountain", "Mountain, Plains, Plains, Swamp")]
        [TestCase("Mythos of Nethroi", "3 Swamp; Forest; Plains", "Forest, Plains, Swamp")]
        [TestCase("Wistfulness", "4 Forest; 2 Island", "Forest, Forest, Forest, Island, Island")]
        [TestCase("Vibrance", "4 Mountain; 2 Forest", "Forest, Forest, Mountain, Mountain, Mountain")]
        [TestCase("Batwing Brume", "3 Plains; Swamp", "Plains, Swamp")]
        public void TheColorsThatASpellAsksForAreSpentOnIt(string name, string cards, string used)
        {
            PutCards(cards);
            // Something to aim at.
            _game.Put(1, TestGame.Bear);
            Assert.That(Pay(RealCards.Real(name)), Is.EqualTo(used));
        }

        // "Adamant — If at least three colorless mana was spent to cast this spell": Crystal Vein is a Swamp as well, but here it has to make {C}.
        [Test]
        public void ColorlessManaIsSpentWhenTheSpellAsksForIt()
        {
            PutCards("Sol Ring; Crystal Vein; 3 Swamp; " + Urborg);
            Pay(RealCards.Real("Desecrate Reality"));
            Assert.That(_game.State.Stack.Last().ManaSpent.Count(m => m == ManaType.C), Is.EqualTo(3));
        }

        // ---------------------------------------------------------------- Helpers that the player chooses

        // Each exiled card pays for {1}, and the lands only for the rest.
        [TestCase(7, 1)]
        [TestCase(3, 5)]
        public void AllThatThePlayerChoosesForDelveIsExiled(int exiled, int tapped)
        {
            PutCards("8 Island");
            for (var i = 0; i < 9; i++) _game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var cruise = _game.Put(0, RealCards.Real("Treasure Cruise"), ZoneType.Hand);
            _game.Submit(new CastSpell(0, cruise.InstanceId) { TapsForMana = true });
            _game.Choose(ChoiceType.X, exiled.ToString());
            while (_game.State.PendingChoice != null) _game.Choose(0);
            Assert.That((cruise.Zone, _game.Player(0).Exile.Count, _game.Named(0, "Island").Count(c => c.IsTapped)), Is.EqualTo((ZoneType.Stack, exiled, tapped)));
        }

        // "{G/U}, {T}: Add {G}{G}, {G}{U}, or {U}{U}." A creature that is tapped for convoke makes no mana, so it cannot pay for that.
        [TestCase("Flooded Grove", "{G}{U}", true)]
        [TestCase("Flooded Grove", "{G}{G}{U}", false)]
        [TestCase("Flooded Grove; Forest", "{G}{G}{U}{U}", true)]
        public void ConvokePaysForTheSpellAndNotForItsMana(string lands, string cost, bool isOffered)
        {
            PutCards(lands);
            // "Whenever enchanted land is tapped for mana, its controller adds an additional one mana of any color."
            ((IGameEffects)_game.Engine).Attach(_game.Put(0, RealCards.Real("Trace of Abundance")).InstanceId, Mine("Flooded Grove").InstanceId);
            _game.Put(0, MockDecks.Creature("Test Elf", "{G}", "Elf", 1, 1));
            var spell = MockDecks.Card("Test Song", cost, "Sorcery", "Convoke (Your creatures can help cast this spell. Each creature you tap while casting this spell pays for {1} or one mana of that creature's color.)\nDraw a card.");
            Assert.That(Pay(spell) != null, Is.EqualTo(isOffered));
        }

        // ---------------------------------------------------------------- Cheaper abilities

        // "Activated abilities of creatures you control cost {2} less to activate. This effect can't reduce the mana in that cost to less than one mana."
        [TestCase("Magus of the Coffers; 2 Swamp", "{3}", null)]
        [TestCase("Magus of the Coffers; 2 Swamp; Training Grounds", "{3}", "Magus of the Coffers, Swamp, Swamp")]
        [TestCase("Magus of the Coffers; Swamp; Training Grounds", "{2}", null)]
        // "Activated abilities of lands you control cost {1} less to activate", also when nothing is left of the cost.
        [TestCase("Cabal Coffers; 2 Swamp", "{3}", null)]
        [TestCase("Cabal Coffers; 2 Swamp; Blossoming Tortoise", "{3}", "Cabal Coffers, Swamp, Swamp")]
        [TestCase("Skycloud Expanse; Blossoming Tortoise", "{W}{U}", "Skycloud Expanse")]
        // Neither of them makes a Signet free.
        [TestCase("Azorius Signet; Forensic Gadgeteer", "{W}", null)]
        [TestCase("Azorius Signet; Zirda, the Dawnwaker", "{W}", null)]
        // "The first activated ability of an artifact you activate each turn costs {2} less to activate."
        [TestCase("Azorius Signet; " + Tezzeret, "{W}{U}", "Azorius Signet")]
        [TestCase("2 Azorius Signet; " + Tezzeret, "{1}{W}{U}", "Azorius Signet, Azorius Signet")]
        [TestCase("2 Azorius Signet; " + Tezzeret, "{4}", null)]
        // "For each {B} in a cost, you may pay 2 life rather than pay that mana."
        [TestCase("Sunken Ruins; " + Krrik, "{U}{U}", "Sunken Ruins")]
        [TestCase("Sunken Ruins", "{U}{U}", null)]
        public void OtherCardsMakeManaAbilitiesCheaper(string cards, string cost, string used)
        {
            PutCards(cards);
            Assert.That(Pay(cost), Is.EqualTo(used));
            Assert.That(_game.Player(0).Life, Is.EqualTo(cards.Contains(Krrik) ? 38 : 40));
        }

        [Test]
        public void PlayersReadHowMuchItCostsAndMakesNow()
        {
            PutCards("Cabal Coffers; 3 Swamp; Skycloud Expanse; Azorius Signet; Everflowing Chalice; Cascading Cataracts; Bloom Tender; Selvala, Heart of the Wilds");
            Mine("Everflowing Chalice").AddCounters("charge", 2);
            Assert.That(new[] { "Cabal Coffers", "Skycloud Expanse", "Azorius Signet", "Everflowing Chalice", "Cascading Cataracts", "Bloom Tender", "Selvala, Heart of the Wilds" }.Select(DescribeLast), Is.EqualTo(new[]
            {
                "Tap Cabal Coffers for {B}{B}{B} (pay {2})", "Tap Skycloud Expanse for {W}{U} (pay {1})", "Tap Azorius Signet for {W}{U} (pay {1})", "Tap Everflowing Chalice for {C}{C}",
                "Tap Cascading Cataracts for 5 mana in any colors (pay {5})", "Tap Bloom Tender for {G}", "Tap Selvala, Heart of the Wilds for 2 mana in any colors (pay {G})"
            }));

            // One of them makes the abilities of lands cheaper, and the other the first one of an artifact.
            PutCards("Blossoming Tortoise; " + Tezzeret);
            Assert.That(new[] { "Cabal Coffers", "Skycloud Expanse", "Azorius Signet" }.Select(DescribeLast), Is.EqualTo(new[]
            {
                "Tap Cabal Coffers for {B}{B}{B} (pay {1})", "Tap Skycloud Expanse for {W}{U}", "Tap Azorius Signet for {W}{U}"
            }));
        }

        // Official ruling: "Tezzeret's first ability reduces the cost of the first activated ability of an artifact that you begin to activate each turn ... even if the first ability you activated didn't
        // cost any mana. This does not exclude mana abilities."
        [Test]
        public void SolRingTakesTheDiscountOfTezzeret()
        {
            PutCards("Azorius Signet; Sol Ring; " + Tezzeret);
            _game.Submit(new TapForMana(0, Mine("Sol Ring").InstanceId));
            Assert.That(DescribeLast("Azorius Signet"), Is.EqualTo("Tap Azorius Signet for {W}{U} (pay {1})"));
            _game.Submit(new TapForMana(0, Mine("Azorius Signet").InstanceId));
            Assert.That(_game.Player(0).ManaPool.ToString(), Is.EqualTo("{W}{U}{C}"));
        }

        // "If you begin to activate an ability that costs mana before activating any mana abilities you need to pay for it, that ability will be the one to get Tezzeret's discount."
        [TestCase("Staff of Domination", "Azorius Signet; Island", false)]
        [TestCase("Staff of Domination", "Azorius Signet; 2 Island", true)]
        // An ability of something else leaves the discount to the Signet.
        [TestCase("Test Sage", "Azorius Signet; Island", true)]
        [TestCase("Test Sage", "Azorius Signet", false)]
        public void AnAbilityOfAnArtifactTakesTheDiscountBeforeItIsPaidFor(string source, string cards, bool isOffered)
        {
            PutCards(cards + "; " + Tezzeret);
            // The Staff draws for {5} and gets {2} less.
            var card = _game.Put(0, source == "Test Sage" ? MockDecks.Creature("Test Sage", "{U}", "Human", 1, 1, "{3}: Draw a card.") : RealCards.Real(source));
            var plays = LegalActionGenerator.GetPlays(_game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == card.InstanceId && a.Describe(_game.State).Contains("Draw a card")).ToList();
            Assert.That(plays.Count, Is.EqualTo(isOffered ? 1 : 0));
            if (!isOffered) return;
            _game.Submit(plays[0]);
            Assert.That((_game.State.Stack.Count, _game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)));
        }

        [Test]
        public void LifeInsteadOfBlackManaIsAChoiceWhenBothArePossible()
        {
            PutCards("Sunken Ruins; " + Krrik);
            _game.GiveMana(0, "B");
            var ruins = Mine("Sunken Ruins");
            _game.Submit(new TapForMana(0, ruins.InstanceId, ruins.Effective.ManaOptions.ToList().FindIndex(o => string.Concat(o.Produces) == "UU")));
            Assert.That(_game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.PhyrexianPayment));
            _game.Choose(ChoiceType.PhyrexianPayment, "Pay 2 life");
            Assert.That((_game.Player(0).Life, _game.Player(0).ManaPool.ToString()), Is.EqualTo((38, "{U}{U}{B}")));
        }

        // Yasharn: "Players can't pay life or sacrifice nonland permanents to cast spells or activate abilities." What Channel offers is neither of them.
        [Test]
        public void ChannelIsNoAbility()
        {
            _game.Resolve(0, MockDecks.Card("Channel", "{G}{G}", "Sorcery", "Until end of turn, any time you could activate a mana ability, you may pay 1 life. If you do, add {C}."), "GG");
            PutCards("Yasharn, Implacable Earth; Mana Confluence");
            var emblem = _game.Player(0).CommandZone.Single(c => c.Name == "Channel");
            _game.Submit(new TapForMana(0, emblem.InstanceId));
            Assert.That((_game.Player(0).Life, _game.Player(0).ManaPool.ToString()), Is.EqualTo((39, "{C}")));
            _game.AssertRejected(new TapForMana(0, Mine("Mana Confluence").InstanceId), "life");
        }
    }
}

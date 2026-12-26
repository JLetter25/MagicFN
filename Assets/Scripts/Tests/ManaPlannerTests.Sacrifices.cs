using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Costs that also take permanents: one that is sacrificed for the cost cannot be sacrificed for mana as well.
    public sealed partial class ManaPlannerTests
    {
        /// <summary>Casts a card and picks this for its cost. Lists what was used for it, and what has left with a "!".</summary>
        /// <returns>Null when the game does not offer it.</returns>
        private string PayWith(string card, params string[] picks)
        {
            var spell = _game.Put(0, Find(card), ZoneType.Hand);
            if (!CanCast(spell)) return null;
            var before = _game.Player(0).Battlefield.Where(c => !c.IsTapped).ToList();
            _game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
            foreach (var pick in picks) _game.Choose(ChoiceType.Card, pick, 0);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack));
            return ListUsed(before);
        }

        private static string ListUsed(IEnumerable<CardInstance> before) =>
            string.Join(", ", before.Where(c => c.IsTapped || c.Zone != ZoneType.Battlefield).Select(c => c.Zone == ZoneType.Battlefield ? c.Name : c.Name + "!").OrderBy(n => n, System.StringComparer.Ordinal));

        // Deadly Dispute, {1}{B}: "As an additional cost to cast this spell, sacrifice an artifact or creature."
        [TestCase("Swamp; 2 Treasure", "Sacrifice Treasure", "Swamp, Treasure!, Treasure!")]
        [TestCase("3 Treasure", "Sacrifice Treasure", "Treasure!, Treasure!, Treasure!")]
        [TestCase("2 Swamp; Treasure", "Sacrifice Treasure", "Swamp, Swamp, Treasure!")]
        [TestCase("Swamp; Treasure; Birds of Paradise", "Sacrifice Birds of Paradise", "Birds of Paradise!, Swamp")]
        [TestCase("Swamp; Treasure; Birds of Paradise", "Sacrifice Treasure", "Birds of Paradise, Swamp, Treasure!")]
        [TestCase("2 Treasure", null, null)]
        [TestCase("Swamp; Treasure", null, null)]
        // Village Rites, {B}: "As an additional cost to cast this spell, sacrifice a creature."
        [TestCase("Treasure; Memnite", "Sacrifice Memnite", "Memnite!, Treasure!", "Village Rites")]
        [TestCase("Treasure; Swamp; Memnite", "Sacrifice Memnite", "Memnite!, Swamp", "Village Rites")]
        [TestCase("Birds of Paradise", "Sacrifice Birds of Paradise", "Birds of Paradise!", "Village Rites")]
        [TestCase("2 Treasure", null, null, "Village Rites")]
        // Crop Rotation, {G}: "As an additional cost to cast this spell, sacrifice a land."
        [TestCase("Forest", "Sacrifice Forest", "Forest!", "Crop Rotation")]
        [TestCase("Treasure; Swamp", "Sacrifice Swamp", "Swamp!, Treasure!", "Crop Rotation")]
        [TestCase("Treasure", null, null, "Crop Rotation")]
        // Natural Order, {2}{G}{G}: "As an additional cost to cast this spell, sacrifice a green creature." Its mana comes first, because it goes anyway.
        [TestCase("4 Forest; Birds of Paradise", "Sacrifice Birds of Paradise", "Birds of Paradise!, Forest, Forest, Forest", "Natural Order")]
        [TestCase("3 Forest; Birds of Paradise", "Sacrifice Birds of Paradise", "Birds of Paradise!, Forest, Forest, Forest", "Natural Order")]
        [TestCase("3 Forest; Memnite; Treasure", null, null, "Natural Order")]
        public void WhatIsSacrificedForTheCostMakesNoManaByLeaving(string cards, string pick, string used, string spell = "Deadly Dispute")
        {
            PutCards(cards);
            Assert.That(PayWith(spell, pick == null ? new string[0] : new[] { pick }), Is.EqualTo(used));
            if (used != null) Assert.That(_game.Player(0).ManaPool.Total, Is.Zero);
        }

        // Gemstone Mine: "{T}, Remove a mining counter from this land: Add one mana of any color. If there are no mining counters on this land, sacrifice it."
        [TestCase(1, null)]
        [TestCase(2, "Gemstone Mine!")]
        public void ALandWithItsLastCounterIsGoneBeforeItCouldBeSacrificedForTheCost(int counters, string used)
        {
            PutCards("Gemstone Mine");
            Mine("Gemstone Mine").AddCounters("mining", counters - Mine("Gemstone Mine").GetCounters("mining"));
            _game.State.Touch();
            Assert.That(PayWith("Crop Rotation", used == null ? new string[0] : new[] { "Sacrifice Gemstone Mine" }), Is.EqualTo(used));
        }

        // What is needed for the mana is not offered as a sacrifice, so that nobody picks something and then nothing happens.
        [Test]
        public void OnlyWhatTheManaCanDoWithoutIsOfferedForTheSacrifice()
        {
            PutCards("Swamp; Treasure; Memnite");
            var spell = _game.Put(0, Find("Deadly Dispute"), ZoneType.Hand);
            _game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
            Assert.That(_game.Options, Is.EqualTo(new[] { "Sacrifice Memnite", "Cancel" }));
        }

        // Vampiric Rites: "{1}{B}, Sacrifice a creature: You gain 1 life and draw a card."
        [TestCase("Swamp; Treasure; Memnite", "Sacrifice Memnite", "Memnite!, Swamp, Treasure!")]
        [TestCase("Swamp; Birds of Paradise", "Sacrifice Birds of Paradise", "Birds of Paradise!, Swamp")]
        // Trading Post: "{1}, {T}, Sacrifice an artifact: Draw a card."
        [TestCase("2 Treasure", "Sacrifice Treasure", "Trading Post, Treasure!, Treasure!", "Trading Post", 3)]
        [TestCase("Treasure; Swamp", "Sacrifice Treasure", "Swamp, Trading Post, Treasure!", "Trading Post", 3)]
        public void TheSameIsTrueForAbilities(string cards, string pick, string used, string permanent = "Vampiric Rites", int ability = 0)
        {
            PutCards(permanent + "; " + cards);
            var before = _game.Player(0).Battlefield.ToList();
            _game.Submit(new ActivateAbility(0, Mine(permanent).InstanceId, ability) { TapsForMana = true });
            _game.Choose(ChoiceType.Card, pick, 0);
            Assert.That(ListUsed(before), Is.EqualTo(used));
            Assert.That(_game.State.Stack.Count, Is.EqualTo(1));
        }

        // The Treasure is needed for the {1}, but Trading Post is an artifact itself.
        [Test]
        public void ATradingPostCanBeSacrificedForItsOwnAbility()
        {
            PutCards("Trading Post; Treasure");
            _game.Submit(new ActivateAbility(0, Mine("Trading Post").InstanceId, 3) { TapsForMana = true });
            Assert.That(_game.Options, Is.EqualTo(new[] { "Sacrifice Trading Post", "Cancel" }));
            _game.Choose(0);
            Assert.That(_game.State.Stack.Count, Is.EqualTo(1));
            Assert.That(_game.Player(0).Battlefield, Is.Empty);
        }

        // Haywire Mite: "{G}, Sacrifice this creature: Exile target noncreature artifact or noncreature enchantment." Cryptolith Rite gives it "{T}: Add one mana of any color."
        [Test]
        public void ACreatureCanBeTappedForTheAbilityThatSacrificesIt()
        {
            PutCards("Haywire Mite; Cryptolith Rite");
            _game.Submit(new ActivateAbility(0, Mine("Haywire Mite").InstanceId) { TapsForMana = true });
            _game.Choose(ChoiceType.Target, "Cryptolith Rite", 0);
            Assert.That(_game.State.Stack.Count, Is.EqualTo(2), "The ability, and what happens when the Mite dies.");
            Assert.That(_game.Player(0).Battlefield.Select(c => c.Name), Is.EqualTo(new[] { "Cryptolith Rite" }));
        }

        // Unstable Glyphbridge: "Craft with artifact {3}{W}{W}". The other artifact comes from the battlefield or from the graveyard.
        [TestCase("4 Plains; 2 Treasure", false, true, "Exile Treasure", "Exile Treasure")]
        [TestCase("4 Plains; Treasure", false, false)]
        [TestCase("4 Plains; Treasure", true, true, "Exile Memnite from your graveyard")]
        [TestCase("4 Plains; Treasure; Memnite", false, true, "Exile Memnite")]
        public void ATreasureIsEitherCraftedWithOrMakesMana(string cards, bool hasMore, bool isPossible, params string[] materials)
        {
            var bridge = _game.Put(0, RealTwoFacedCards.Real("Unstable Glyphbridge"));
            PutCards(cards);
            if (hasMore) _game.Put(0, Find("Memnite"), ZoneType.Graveyard);
            var craft = bridge.Effective.Activated.ToList().FindIndex(a => a.Text.StartsWith("Craft"));
            Assert.That(LegalActionGenerator.GetPlays(_game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == bridge.InstanceId && a.AbilityIndex == craft), Is.EqualTo(isPossible));
            if (!isPossible) return;
            _game.Submit(new ActivateAbility(0, bridge.InstanceId, craft) { TapsForMana = true });
            Assert.That(_game.Options, Is.EqualTo(materials.Append("Cancel")));
            _game.Choose(0);
            Assert.That(_game.State.Stack.Count, Is.EqualTo(1));
            Assert.That(_game.Named(0, "Treasure"), Is.Empty);
        }

        // Dargo, the Shipwrecker, {6}{R}: "As an additional cost to cast this spell, you may sacrifice any number of artifacts and/or creatures. This spell costs {2} less to cast for each permanent
        // sacrificed this way ..." A Treasure is worth two mana for the cost, and one if it is used for mana. With a single Mountain only three times are possible, so nobody is asked.
        [TestCase("Mountain; 3 Treasure", 3, "Mountain, Treasure!, Treasure!, Treasure!")]
        [TestCase("2 Mountain; 3 Treasure", 2, "Mountain, Mountain, Treasure!, Treasure!, Treasure!")]
        [TestCase("3 Mountain; 3 Treasure", 2, "Mountain, Mountain, Mountain, Treasure!, Treasure!")]
        public void EachSacrificeThatMakesASpellCheaperIsNoManaBesides(string cards, int times, string used)
        {
            PutCards(cards);
            var dargo = _game.Put(0, Find("Dargo, the Shipwrecker"), ZoneType.Hand);
            var before = _game.Player(0).Battlefield.ToList();
            _game.Submit(new CastSpell(0, dargo.InstanceId) { TapsForMana = true });
            while (_game.State.PendingChoice?.Type == ChoiceType.CastingOption) _game.Choose(0);
            if (times < 3) _game.Choose(ChoiceType.X, $"{times} times", 0);
            while (_game.State.PendingChoice != null) _game.Choose(0);
            Assert.That(ListUsed(before), Is.EqualTo(used));
        }
    }
}

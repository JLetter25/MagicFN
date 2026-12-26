using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// "A player may activate an activated mana ability ... whenever a rule or effect asks for a mana payment, even if it's in the middle of casting or
    /// resolving a spell or activating or resolving an ability" (605.3a). The game pays with what costs nothing besides. What needs a decision, such as a
    /// sacrifice, the player does by hand.
    /// </summary>
    public sealed partial class ManaByHandTests
    {
        private TestGame _game;

        [SetUp]
        public void SetUp()
        {
            _game = new TestGame(2);
            _game.Main();
        }

        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Spell(string cost, string type = "Creature — Test") => MockDecks.Card("Test Spell " + cost, cost, type, "", 1, 1);

        /// <summary>Puts cards on the battlefield, such as "Sol Ring; 3 Swamp".</summary>
        private void Put(string cards, int player = 0, ZoneType zone = ZoneType.Battlefield)
        {
            foreach (var entry in cards.Split(new[] { "; " }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var isMany = char.IsDigit(entry[0]);
                var name = isMany ? entry.Substring(entry.IndexOf(' ') + 1) : entry;
                var basic = new[] { "Plains", "Island", "Swamp", "Mountain", "Forest" }.ToList().IndexOf(name);
                for (var i = isMany ? int.Parse(entry.Substring(0, entry.IndexOf(' '))) : 1; i > 0; i--)
                {
                    var card = _game.Put(player, basic >= 0 ? MockDecks.BasicLand("WUBRG"[basic]) : Real(name), zone);
                    if (zone == ZoneType.Battlefield) card.IsTapped = false;
                }
            }
            _game.State.Touch();
        }

        private CardInstance Mine(string name) => _game.Player(0).Battlefield.First(c => c.Name == name);
        private int Life => _game.Player(0).Life;
        private string Pool => string.Concat(_game.Player(0).ManaPool.Units.Select(u => u.Type));
        private int InGraveyard(string name) => _game.Player(0).Graveyard.Count(c => c.Name == name);

        /// <summary>"Whenever an opponent casts a spell, you may draw a card unless that player pays {1}." Player 0 casts one, and all their mana is spent for it.</summary>
        private void MeetRhysticStudy()
        {
            Put("Rhystic Study", 1);
            _game.Resolve(0, Spell("{G}"), "G");
        }

        /// <summary>"Counter target spell unless its controller pays {3}."</summary>
        private CardInstance MeetManaLeak()
        {
            var spell = _game.Cast(0, Spell("{G}"), "G");
            _game.Pass();
            _game.Cast(1, Real("Mana Leak"), "UU", TestGame.On(spell));
            _game.PassAround();
            return spell;
        }

        /// <summary>Player 0 is asked for the mana now.</summary>
        private bool IsAsked => _game.State.PendingChoice?.Type == ChoiceType.Payment && _game.State.PendingChoice.PlayerId == 0;

        // "Exile this card from your hand: Add {R}."
        [Test]
        public void ASpiritGuidePaysForRhysticStudy()
        {
            Put("Simian Spirit Guide", zone: ZoneType.Hand);
            MeetRhysticStudy();
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Simian Spirit Guide for {R} (exile it)", "Don't pay" }));
            _game.Say("Simian Spirit Guide");
            Assert.That(_game.Options, Is.EqualTo(new[] { "Pay {1}", "Don't pay" }), "There is enough mana now, so nothing more is offered.");
            _game.Say("Pay {1}");
            Assert.That((_game.State.PendingChoice, Pool), Is.EqualTo(((PendingChoice)null, "")));
            Assert.That(_game.Player(0).Exile.Single().Name, Is.EqualTo("Simian Spirit Guide"));
        }

        // "{1}, Remove X storage counters from this land: Add X mana in any combination of {B} and/or {R}." It is tapped for that {1} itself.
        [Test]
        public void AStorageLandPaysForManaLeak()
        {
            Put("Molten Slagheap");
            Mine("Molten Slagheap").AddCounters("storage", 4);
            var spell = MeetManaLeak();
            Assert.That(_game.Options, Is.EqualTo(new[] { "Tap Molten Slagheap for {C}", "Molten Slagheap: {1}, Remove X storage counters from Molten Slagheap: Add X mana in any combination of {B} and/or {R}.", "Don't pay" }));
            _game.Say("Remove X", "X = 3", "{B}", "{R}", "{R}");
            Assert.That((Pool, Mine("Molten Slagheap").IsTapped, Mine("Molten Slagheap").GetCounters("storage")), Is.EqualTo(("BRR", true, 1)));
            _game.Say("Pay {3}");
            Assert.That((spell.Zone, Pool), Is.EqualTo((ZoneType.Stack, "")));
        }

        // With two counters it makes two mana at most, and {1} of that is gone already.
        [TestCase(2, false)]
        [TestCase(3, true)]
        public void NobodyIsAskedWhenTheCountersAreNotEnough(int counters, bool isAsked)
        {
            Put("Dreadship Reef");
            Mine("Dreadship Reef").AddCounters("storage", counters);
            var spell = MeetManaLeak();
            Assert.That(IsAsked, Is.EqualTo(isAsked));
            Assert.That(spell.Zone, Is.EqualTo(isAsked ? ZoneType.Stack : ZoneType.Graveyard));
        }

        // "Tap an untapped artifact you control: Add {U}."
        [Test]
        public void UrzaTapsArtifactsForManaLeak()
        {
            Put("Urza, Lord High Artificer; Ashnod's Altar; Phyrexian Altar; Trading Post; Springleaf Drum");
            var spell = MeetManaLeak();
            for (var i = 0; i < 3; i++)
            {
                Assert.That(_game.Options, Has.None.Contains("Pay {3}"));
                _game.Say("Use Urza");
                _game.Say("Tap");
            }
            _game.Say("Pay {3}");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack));
            Assert.That(_game.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(3));
        }

        // "Sacrifice a creature: Add {C}{C}."
        [Test]
        public void AnAltarPaysWithACreature()
        {
            Put("Ashnod's Altar; Blood Artist; Gravecrawler");
            MeetRhysticStudy();
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)", "Don't pay" }));
            _game.Say("Ashnod's Altar", "Sacrifice Gravecrawler", "Pay {1}");
            Assert.That((InGraveyard("Gravecrawler"), Pool), Is.EqualTo((1, "C")));
            // What triggers because of that waits until the ability of Rhystic Study is over.
            Assert.That(_game.State.PendingChoice.Prompt, Does.StartWith("Blood Artist"));
        }

        // Llanowar Elves are tapped for {G} first and sacrificed for more afterwards.
        [Test]
        public void ACreatureIsTappedAndThenSacrificed()
        {
            Put("Ashnod's Altar; Llanowar Elves");
            var spell = MeetManaLeak();
            _game.Say("Tap Llanowar Elves", "Ashnod's Altar", "Pay {3}");
            Assert.That((spell.Zone, InGraveyard("Llanowar Elves")), Is.EqualTo((ZoneType.Stack, 1)));
        }

        [TestCase("Ashnod's Altar; Gravecrawler", false, TestName = "OneCreatureForAnAltarMakesTwo")]
        [TestCase("Ashnod's Altar; Phyrexian Altar; Gravecrawler", false, TestName = "ACreatureIsSacrificedOnlyOnce")]
        [TestCase("Ashnod's Altar; 2 Gravecrawler", true, TestName = "TwoCreaturesForAnAltarMakeFour")]
        [TestCase("Phyrexian Tower; Gravecrawler", false, TestName = "PhyrexianTowerIsTappedOnlyOnce")]
        [TestCase("Phyrexian Tower; Swamp; Gravecrawler", true, TestName = "PhyrexianTowerAndASwampMakeThree")]
        [TestCase("Springleaf Drum; Gravecrawler; Ashnod's Altar", true, TestName = "ACreatureIsTappedForTheDrumAndThenSacrificed")]
        [TestCase("Krark-Clan Ironworks; Springleaf Drum", true, TestName = "TheIronworksCanSacrificeThemselvesToo")]
        [TestCase("Krark-Clan Ironworks", false, TestName = "TheIronworksAloneMakeTwo")]
        [TestCase("Wizard's Rockets; 2 Swamp", false, TestName = "WizardsRocketsOnlyChangeMana")]
        [TestCase("Lion's Eye Diamond; 3 Gravecrawler", false, TestName = "LionsEyeDiamondNeedsPriority")]
        [TestCase("Yurlok of Scorch Thrash", false, TestName = "YurlokCostsOneMana")]
        [TestCase("Yurlok of Scorch Thrash; Swamp", true, TestName = "YurlokMakesThree")]
        [TestCase("Loot, the Pathfinder; Swamp", false, TestName = "LootNeedsGreenMana")]
        [TestCase("Loot, the Pathfinder; Forest", true, TestName = "LootMakesThree")]
        [TestCase("Food Chain; 3 Gravecrawler", false, TestName = "FoodChainOnlyPaysForCreatures")]
        [TestCase("Heritage Druid; 2 Llanowar Elves", true, TestName = "HeritageDruidTapsThreeElves")]
        [TestCase("Heritage Druid; Llanowar Elves", false, TestName = "HeritageDruidNeedsThreeElves")]
        public void OnlyWhoCouldPayIsAsked(string cards, bool isAsked)
        {
            Put(cards);
            var spell = MeetManaLeak();
            Assert.That(IsAsked, Is.EqualTo(isAsked), _game.State.PendingChoice?.Prompt);
            Assert.That(spell.Zone, Is.EqualTo(isAsked ? ZoneType.Stack : ZoneType.Graveyard));
        }

        // What comes from the hand and the graveyard.
        [TestCase("Skirge Familiar", "3 Swamp", "", true, TestName = "SkirgeFamiliarDiscardsThreeCards")]
        [TestCase("Skirge Familiar", "2 Swamp", "", false, TestName = "SkirgeFamiliarNeedsThreeCards")]
        [TestCase("Cadaverous Bloom", "2 Swamp", "", true, TestName = "CadaverousBloomMakesTwoForEachCard")]
        [TestCase("Cadaverous Bloom", "Simian Spirit Guide", "", false, TestName = "ACardIsExiledFromTheHandOnlyOnce")]
        [TestCase("2 Swamp", "Simian Spirit Guide", "", true, TestName = "ASpiritGuideAddsToTwoLands")]
        [TestCase("Titans' Nest", "", "4 Swamp", false, TestName = "TitansNestOnlyPaysForSpells")]
        [TestCase("3 Swamp", "", "Jack-o'-Lantern", true, TestName = "ThreeLandsAreEnough")]
        [TestCase("2 Swamp", "", "Jack-o'-Lantern", false, TestName = "JackOLanternOnlyChangesMana")]
        public void CardsElsewhereCountToo(string cards, string hand, string graveyard, bool isAsked)
        {
            foreach (var card in _game.Player(0).Hand.ToList()) _game.Engine.MoveCard(card, ZoneType.Library);
            Put(cards);
            Put(hand, zone: ZoneType.Hand);
            Put(graveyard, zone: ZoneType.Graveyard);
            MeetManaLeak();
            Assert.That(IsAsked, Is.EqualTo(isAsked), _game.State.PendingChoice?.Prompt);
        }

        // "{1}, Exile this card from your graveyard: Add one mana of any color."
        [Test]
        public void JackOLanternWorksFromTheGraveyard()
        {
            Put("Forest");
            Put("Jack-o'-Lantern", zone: ZoneType.Graveyard);
            var lantern = _game.Player(0).Graveyard.Single();
            Assert.That(_game.CountActions<TapForMana>(0), Is.EqualTo(1), "There is no mana for it yet.");
            _game.Submit(new TapForMana(0, Mine("Forest").InstanceId));
            _game.Submit(LegalActionGenerator.GetLegalActions(_game.State, 0).OfType<TapForMana>().Single(a => a.Describe(_game.State).Contains("{U}")));
            Assert.That((lantern.Zone, Pool), Is.EqualTo((ZoneType.Exile, "U")));
        }

        // "Pay 3 life: Add {R}."
        [Test]
        public void TreasonousOgrePaysWithLife()
        {
            Put("Treasonous Ogre");
            var spell = MeetManaLeak();
            _game.Say("Treasonous Ogre", "Treasonous Ogre", "Treasonous Ogre", "Pay {3}");
            Assert.That((spell.Zone, Life), Is.EqualTo((ZoneType.Stack, 31)));
        }

        // "{1}, {T}: Add {U}{B}." The Signet is paid with the mana of the Spirit Guide, and the game does that by itself.
        [Test]
        public void WhatIsMadeByHandAlsoPaysForAbilities()
        {
            Put("Dimir Signet; Swamp");
            Put("Simian Spirit Guide", zone: ZoneType.Hand);
            Mine("Swamp").IsTapped = true;
            Put("Smothering Tithe", 1);
            _game.Resolve(0, MockDecks.Card("Test Draw", "{G}", "Sorcery", "Draw a card."), "G");
            _game.ResolveStack();
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Simian Spirit Guide for {R} (exile it)", "Don't pay" }));
            _game.Say("Simian Spirit Guide", "Pay {2}");
            Assert.That((Mine("Dimir Signet").IsTapped, Pool, _game.Named(1, "Treasure").Count), Is.EqualTo((true, "", 0)));
        }

        // ---------------------------------------------------------------- Attacks and blocks

        private void Attack(params string[] names) => Attack(true, names);

        /// <summary>Player 0 attacks player 1 with these creatures.</summary>
        private void Attack(bool byHand, params string[] names)
        {
            if (_game.State.Step != TurnStep.DeclareAttackers) _game.AdvanceTo(TurnStep.DeclareAttackers);
            _game.Submit(CreateAttack(byHand, names));
        }

        private DeclareAttackers CreateAttack(bool byHand, params string[] names)
        {
            var left = _game.Player(0).Battlefield.ToList();
            var attacks = new List<AttackDeclaration>();
            foreach (var name in names)
            {
                var card = left.First(c => c.Name == name);
                left.Remove(card);
                attacks.Add(new AttackDeclaration(card.InstanceId, GameTarget.Player(1)));
            }
            return new DeclareAttackers(0, attacks.ToArray()) { PaysByHand = byHand };
        }

        private IEnumerable<string> Attackers => _game.State.Combat?.Attackers.Select(a => _game.State.GetCard(a.CardId).Name) ?? new string[0];

        // "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."
        [Test]
        public void AnAltarPaysForPropaganda()
        {
            Put("Ashnod's Altar; Gravecrawler; Blood Artist");
            Put("Propaganda", 1);
            _game.AdvanceTo(TurnStep.DeclareAttackers);
            _game.AssertRejected(CreateAttack(false, "Gravecrawler"), "You cannot pay {2} for these attacks.");
            Attack("Gravecrawler");
            Assert.That(_game.State.PendingChoice.Prompt, Is.EqualTo("Pay {2} to attack?"));
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)", "Cancel" }));
            _game.Say("Ashnod's Altar", "Sacrifice Blood Artist");
            Assert.That((Attackers, Mine("Gravecrawler").IsTapped, Pool), Is.EqualTo((new[] { "Gravecrawler" }, true, "")));
            // It saw itself die, and its ability waits until the creatures have attacked.
            Assert.That(_game.State.PendingChoice.Prompt, Does.StartWith("Blood Artist"));
        }

        // 508.1k: "Each chosen creature still controlled by the active player becomes an attacking creature." The cost stays the same.
        [Test]
        public void AnAttackerCanBeSacrificedForTheAttack()
        {
            Put("Ashnod's Altar; Gravecrawler; Llanowar Elves; 2 Swamp");
            Put("Propaganda", 1);
            Attack("Gravecrawler", "Llanowar Elves");
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)", "Tap Swamp for {B}", "Cancel" }), "Llanowar Elves are tapped by then, because they attack.");
            _game.Say("Ashnod's Altar", "Sacrifice Llanowar Elves", "Pay {4}");
            Assert.That((Attackers, Pool, _game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo((new[] { "Gravecrawler" }, "", 3)));
        }

        // The mana stays, and the player decides again whom to attack. Here only one of the two creatures does.
        [Test]
        public void AnAttackCanBeTakenBack()
        {
            Put("Phyrexian Altar; Gravecrawler; Llanowar Elves; Blood Artist; 2 Swamp");
            Put("Propaganda", 1);
            Attack("Gravecrawler", "Llanowar Elves");
            _game.Say("Phyrexian Altar for {B}", "Sacrifice Blood Artist", "Cancel");
            Assert.That((_game.State.Decision, Pool, _game.State.Combat, Mine("Gravecrawler").IsTapped), Is.EqualTo((DecisionType.DeclareAttackers, "B", (CombatState)null, false)));
            Attack("Gravecrawler");
            _game.Say("Pay {2}");
            Assert.That((Attackers, Pool, _game.Named(0, "Swamp").Count(c => c.IsTapped)), Is.EqualTo((new[] { "Gravecrawler" }, "", 1)));
            Assert.That(_game.State.PendingChoice.Prompt, Does.StartWith("Blood Artist"));
        }

        // Nobody is asked when the lands are enough and there is nothing else to pay with.
        [TestCase("Gravecrawler; 2 Swamp", false, 2)]
        [TestCase("Gravecrawler; 2 Swamp; Ashnod's Altar", true, 0)]
        [TestCase("Gravecrawler; 2 Swamp; Food Chain", false, 2)]
        public void TheAttackerIsOnlyAskedWhenThereIsAChoice(string cards, bool isAsked, int tapped)
        {
            Put(cards);
            Put("Ghostly Prison", 1);
            Attack("Gravecrawler");
            Assert.That(IsAsked, Is.EqualTo(isAsked));
            Assert.That(_game.Named(0, "Swamp").Count(c => c.IsTapped), Is.EqualTo(tapped));
        }

        // What the action does not ask for, such as when a bot attacks, goes on without a question.
        [Test]
        public void WhoLeavesItToTheGameIsNotAsked()
        {
            Put("Gravecrawler; 2 Swamp; Ashnod's Altar");
            Put("Propaganda", 1);
            Attack(false, "Gravecrawler");
            Assert.That((IsAsked, Attackers), Is.EqualTo((false, new[] { "Gravecrawler" })));
        }

        /// <summary>Player 1 attacks with Archangel of Tithes and a Bear, and player 0 is about to block.</summary>
        private void MeetTheArchangel()
        {
            _game.Main(1);
            Put("Archangel of Tithes", 1);
            var bear = _game.Put(1, TestGame.Bear);
            _game.Attack((_game.Named(1, "Archangel of Tithes").Single(), GameTarget.Player(0)), (bear, GameTarget.Player(0)));
            _game.PassAround();
            Assert.That((_game.State.Decision, _game.State.DecisionPlayerId), Is.EqualTo((DecisionType.DeclareBlockers, 0)));
        }

        /// <summary>All these creatures of player 0 block the Bear.</summary>
        private DeclareBlockers CreateBlock(bool byHand, params string[] names)
        {
            var bear = _game.Named(1, "Bear").Single().InstanceId;
            return new DeclareBlockers(0, names.Select(n => new BlockDeclaration(Mine(n).InstanceId, bear)).ToArray()) { PaysByHand = byHand };
        }

        private IEnumerable<string> Blockers => _game.State.Combat.Attackers.SelectMany(a => a.BlockerIds).Select(id => _game.State.GetCard(id).Name);

        // "As long as this creature is attacking, creatures can't block unless their controller pays {1} for each of those creatures."
        [Test]
        public void AnAltarPaysForABlock()
        {
            Put("Ashnod's Altar; Blood Artist; Zulaport Cutthroat; Gravecrawler");
            MeetTheArchangel();
            _game.AssertRejected(CreateBlock(false, "Blood Artist", "Zulaport Cutthroat"), "You cannot pay {2} for these blocks.");
            _game.Submit(CreateBlock(true, "Blood Artist", "Zulaport Cutthroat"));
            Assert.That((Question, string.Join(" | ", _game.Options)), Is.EqualTo(("Pay {2} to block?", "Use Ashnod's Altar for {C}{C} (sacrifice a creature) | Cancel")));
            _game.Say("Ashnod's Altar", "Sacrifice Gravecrawler");
            Assert.That((Blockers, Pool), Is.EqualTo((new[] { "Blood Artist", "Zulaport Cutthroat" }, "")));
        }

        // 509.1g: "Each chosen creature still controlled by the defending player becomes a blocking creature." The cost stays the same.
        [Test]
        public void ABlockerCanBeSacrificedForTheBlock()
        {
            Put("Ashnod's Altar; Blood Artist; Llanowar Elves");
            MeetTheArchangel();
            _game.Submit(CreateBlock(true, "Blood Artist", "Llanowar Elves"));
            _game.Say("Ashnod's Altar", "Sacrifice Blood Artist");
            Assert.That((Blockers, Pool), Is.EqualTo((new[] { "Llanowar Elves" }, "")));
        }

        // Creatures have to be untapped when they are chosen, but they can be tapped for the mana afterwards (509.1a, 509.1e).
        [TestCase(true)]
        [TestCase(false)]
        public void ABlockerCanBeTappedForTheBlock(bool byHand)
        {
            Put("Llanowar Elves");
            MeetTheArchangel();
            _game.Submit(CreateBlock(byHand, "Llanowar Elves"));
            Assert.That((IsAsked, Blockers, Mine("Llanowar Elves").IsTapped), Is.EqualTo((false, new[] { "Llanowar Elves" }, true)));
        }

        [Test]
        public void ABlockCanBeTakenBack()
        {
            Put("Phyrexian Altar; Blood Artist; Zulaport Cutthroat; Gravecrawler; 2 Swamp");
            MeetTheArchangel();
            _game.Submit(CreateBlock(true, "Blood Artist", "Zulaport Cutthroat"));
            _game.Say("Phyrexian Altar for {B}", "Sacrifice Gravecrawler", "Cancel");
            Assert.That((_game.State.Decision, _game.State.DecisionPlayerId, Pool, Blockers.Count()), Is.EqualTo((DecisionType.DeclareBlockers, 0, "B", 0)));
            _game.Submit(CreateBlock(true, "Blood Artist"));
            Assert.That((Blockers, Pool, _game.Named(0, "Swamp").Count(c => c.IsTapped)), Is.EqualTo((new[] { "Blood Artist" }, "", 0)), "The mana from before was enough.");
        }

        // 118.3c: nobody has to use mana abilities. The mana that was made stays until the end of the step.
        [Test]
        public void WhoStopsKeepsTheMana()
        {
            Put("Phyrexian Altar; 3 Gravecrawler");
            var spell = MeetManaLeak();
            _game.Say("Phyrexian Altar", "Gravecrawler", "Don't pay");
            Assert.That((spell.Zone, Pool.Length, InGraveyard("Gravecrawler")), Is.EqualTo((ZoneType.Graveyard, 1, 1)));
        }
    }
}

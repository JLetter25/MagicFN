using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // "The player determines the total cost ... It becomes 'locked in.'" (601.2f) "If the total cost includes a mana payment, the player then has a chance to
    // activate mana abilities" (601.2g). The same goes for activated abilities (602.2b).
    public sealed partial class ManaByHandTests
    {
        /// <summary>Player 0 casts a card from their hand and makes the mana for it.</summary>
        private CardInstance CastByHand(CardDefinition definition, params GameTarget[] targets) => CastByHand(_game.Put(0, definition, ZoneType.Hand), targets);

        private CardInstance CastByHand(string name, params GameTarget[] targets) => CastByHand(Real(name), targets);

        private CardInstance CastByHand(CardInstance card, params GameTarget[] targets)
        {
            _game.Submit(new CastSpell(0, card.InstanceId, targets: targets) { PaysByHand = true });
            return card;
        }

        /// <summary>Whether a card can be cast: "the game pays", "by hand", "both" when it would cost more after a sacrifice, or "not at all".</summary>
        private string FindWay(CardInstance card)
        {
            var isAutomatic = LegalActionGenerator.GetPlays(_game.State, 0).OfType<CastSpell>().Any(p => p.CardId == card.InstanceId);
            var byHand = LegalActionGenerator.GetPlaysByHand(_game.State, 0).Where(p => p.Play is CastSpell cast && cast.CardId == card.InstanceId).ToList();
            if (byHand.Count > 0) Assert.That(byHand.Single().IsOnlyWay, Is.EqualTo(!isAutomatic));
            return byHand.Count > 0 ? (isAutomatic ? "both" : "by hand") : isAutomatic ? "the game pays" : "not at all";
        }

        private string Question => _game.State.PendingChoice?.Prompt;
        private int CountTapped(string name) => _game.Named(0, name).Count(c => c.IsTapped);

        // "The total cost to cast Blasphemous Act is locked in before you pay that cost. For example, if there are three creatures on the battlefield, including
        // one you can sacrifice to add {C}, the total cost of Blasphemous Act is {5}{R}. Then you can sacrifice the creature when you activate mana abilities
        // just before paying the cost."
        [Test]
        public void BlasphemousActStaysCheapAfterASacrifice()
        {
            Put("Ashnod's Altar; 3 Gravecrawler; 4 Mountain");
            var spell = CastByHand("Blasphemous Act");
            Assert.That(Question, Is.EqualTo("Blasphemous Act: pay {5}{R}?"));
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)", "Tap Mountain for {R}", "Cancel" }));
            _game.Say("Ashnod's Altar", "Sacrifice Gravecrawler", "Pay {5}{R}");
            Assert.That((spell.Zone, Pool, CountTapped("Mountain"), InGraveyard("Gravecrawler")), Is.EqualTo((ZoneType.Stack, "", 4, 1)));
            Assert.That((_game.State.IsPaying, _game.State.PriorityPlayerId), Is.EqualTo((false, (int?)0)));
            _game.PassAround();
            Assert.That((spell.Zone, InGraveyard("Gravecrawler")), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        // "For example, if you control three 2/2 creatures, including one you can sacrifice to add {C}, the total cost of Ghalta is {4}{G}{G}."
        [Test]
        public void GhaltaStaysCheapAfterASacrifice()
        {
            Put("Phyrexian Altar; 5 Forest");
            for (var i = 0; i < 3; i++) _game.Put(0, TestGame.Bear);
            var ghalta = CastByHand("Ghalta, Primal Hunger");
            Assert.That(Question, Is.EqualTo("Ghalta, Primal Hunger: pay {4}{G}{G}?"));
            _game.Say("Phyrexian Altar for {B}", "Sacrifice Bear", "Pay {4}{G}{G}");
            Assert.That((ghalta.Zone, Pool, CountTapped("Forest"), InGraveyard("Bear")), Is.EqualTo((ZoneType.Stack, "", 5, 1)));
        }

        // With the Ironworks and two more artifacts Frogmite costs {1}. Sacrificing one of them before would make it cost {2}.
        [Test]
        public void TheIronworksPayForAffinity()
        {
            Put("Krark-Clan Ironworks; 2 Springleaf Drum");
            var frogmite = CastByHand("Frogmite");
            Assert.That(Question, Is.EqualTo("Frogmite: pay {1}?"));
            _game.Say("Krark-Clan Ironworks", "Sacrifice Springleaf Drum");
            Assert.That((frogmite.Zone, Pool, _game.State.PendingChoice), Is.EqualTo((ZoneType.Stack, "C", (PendingChoice)null)));
        }

        [Test]
        public void TheIronworksPayForALargerArtifact()
        {
            Put("Krark-Clan Ironworks; 3 Springleaf Drum");
            var enforcer = CastByHand("Myr Enforcer");
            Assert.That(Question, Is.EqualTo("Myr Enforcer: pay {3}?"));
            _game.Say("Krark-Clan Ironworks", "Sacrifice Krark-Clan Ironworks");
            Assert.That(Question, Is.EqualTo("Myr Enforcer: pay {3}? You cannot make enough mana for it any more."), "The Ironworks are gone.");
            Assert.That(_game.Options, Is.EqualTo(new[] { "Cancel" }));
            _game.Say("Cancel");
            Assert.That((enforcer.Zone, Pool), Is.EqualTo((ZoneType.Hand, "CC")));

            Put("Krark-Clan Ironworks; Springleaf Drum");
            CastByHand(enforcer);
            Assert.That((enforcer.Zone, Pool, _game.State.PendingChoice), Is.EqualTo((ZoneType.Stack, "", (PendingChoice)null)), "There are five artifacts now, so the mana in the pool is enough.");
        }

        // What makes a spell cheaper or dearer can be given up for it as well. The price is certain by then.
        [Test]
        public void BaralCanBeSacrificedForASpellThatHeMakesCheaper()
        {
            Put("Phyrexian Altar; Baral, Chief of Compliance; Island");
            var spell = CastByHand(Spell("{2}{U}", "Sorcery"));
            Assert.That(Question, Is.EqualTo("Test Spell {2}{U}: pay {1}{U}?"));
            _game.Say("Phyrexian Altar for {B}", "Pay {1}{U}");
            Assert.That((spell.Zone, Pool, InGraveyard("Baral, Chief of Compliance")), Is.EqualTo((ZoneType.Stack, "", 1)));
        }

        [Test]
        public void ASphereThatIsSacrificedStillCostsOneMore()
        {
            Put("Krark-Clan Ironworks; Sphere of Resistance");
            var spell = CastByHand(Spell("{1}"));
            Assert.That(Question, Is.EqualTo("Test Spell {1}: pay {2}?"));
            _game.Say("Krark-Clan Ironworks", "Sacrifice Sphere of Resistance");
            Assert.That((spell.Zone, Pool), Is.EqualTo((ZoneType.Stack, "")));
        }

        // The mana stays, and what died has died. The player still has priority, and the next time it costs more.
        [Test]
        public void ASpellCanBeTakenBackWhileItIsPaidFor()
        {
            Put("Phyrexian Altar; Zulaport Cutthroat; 2 Gravecrawler; 4 Mountain");
            var spell = CastByHand("Blasphemous Act");
            _game.Say("Phyrexian Altar for {G}", "Sacrifice Gravecrawler", "Cancel");
            Assert.That((spell.Zone, Pool, CountTapped("Mountain"), _game.State.PriorityPlayerId, _game.State.IsPaying), Is.EqualTo((ZoneType.Hand, "G", 0, (int?)0, false)));
            Assert.That(_game.State.Stack.Select(s => s.Kind), Is.EqualTo(new[] { StackItemKind.Ability }), "Zulaport Cutthroat saw a creature die.");
            _game.ResolveStack();
            Assert.That((Life, FindWay(spell)), Is.EqualTo((41, "by hand")), "The mana in the pool, four lands and the altar with two creatures make seven.");
            CastByHand(spell);
            Assert.That(Question, Is.EqualTo("Blasphemous Act: pay {6}{R}?"));
        }

        // "Whenever this creature or another creature you control dies ..." waits until the spell has been cast, so it resolves first (603.3).
        [Test]
        public void WhatASacrificeSetsOffResolvesBeforeTheSpell()
        {
            Put("Ashnod's Altar; Zulaport Cutthroat; 2 Gravecrawler; 4 Mountain");
            var spell = CastByHand("Blasphemous Act");
            _game.Say("Ashnod's Altar", "Sacrifice Gravecrawler", "Pay {5}{R}");
            Assert.That(_game.State.Stack.Select(s => s.Kind), Is.EqualTo(new[] { StackItemKind.Spell, StackItemKind.Ability }));
            _game.PassAround();
            Assert.That((Life, spell.Zone), Is.EqualTo((41, ZoneType.Stack)));
        }

        // The commander lies in the graveyard until the spell is on the stack. Only then are state-based actions checked (903.9a).
        [Test]
        public void ACommanderCanBeSacrificedForASpell()
        {
            Put("Ashnod's Altar; 2 Gravecrawler; 4 Mountain");
            var commander = _game.Put(0, TestGame.Bear, isCommander: true);
            var spell = CastByHand("Blasphemous Act");
            _game.Say("Ashnod's Altar", "Sacrifice Bear", "Pay {5}{R}");
            Assert.That((spell.Zone, commander.Zone), Is.EqualTo((ZoneType.Stack, ZoneType.Graveyard)));
            Assert.That(_game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CommanderReturn), Question);
        }

        // "if you sacrifice a creature to activate a mana ability while casting a spell with convoke, that creature won't be on the battlefield when you pay the
        // spell's costs, so you won't be able to tap it for convoke."
        [Test]
        public void CreaturesAreSacrificedBeforeTheyHelpToPay()
        {
            Put("Ashnod's Altar; Gravecrawler");
            var goblins = Enumerable.Range(0, 2).Select(_ => _game.Put(0, MockDecks.Creature("Red Goblin", "{R}", "Goblin", 1, 1))).ToList();
            var spell = CastByHand("Stoke the Flames", GameTarget.Player(1));
            Assert.That(Question, Is.EqualTo("Stoke the Flames: pay {2}{R}{R}?"));
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)", "Cancel" }));
            _game.Say("Ashnod's Altar", "Sacrifice Gravecrawler");
            Assert.That(_game.Options, Is.EqualTo(new[] { "Tap Red Goblin", "Tap Red Goblin", "Cancel" }), Question);
            _game.Say("Red Goblin", "Red Goblin");
            Assert.That((spell.Zone, Pool, goblins.All(g => g.IsTapped)), Is.EqualTo((ZoneType.Stack, "", true)));
        }

        // "If a creature you control has a mana ability with {T} in the cost, activating that ability while casting a spell with convoke will result in the creature
        // being tapped before you pay the spell's costs. You won't be able to tap it again for convoke."
        [TestCase("Ashnod's Altar; Gravecrawler", 1, "not at all", TestName = "ASacrificedCreatureDoesNotConvokeToo")]
        [TestCase("Ashnod's Altar; Gravecrawler", 2, "by hand", TestName = "TwoRedCreaturesAndAnAltarConvoke")]
        [TestCase("Ashnod's Altar; Llanowar Elves", 1, "not at all", TestName = "OneRedCreatureIsNotEnough")]
        [TestCase("Ashnod's Altar; Llanowar Elves; Mountain", 1, "by hand", TestName = "ALandAndARedCreatureConvokeWithAnAltar")]
        [TestCase("Llanowar Elves; Mountain", 1, "not at all", TestName = "AnElfIsTappedOnlyOnce")]
        [TestCase("Llanowar Elves; Mountain", 2, "the game pays", TestName = "AnElfPaysAsWellAsItConvokes")]
        public void ConvokeWithAnAltar(string cards, int redCreatures, string way)
        {
            Put(cards);
            for (var i = 0; i < redCreatures; i++) _game.Put(0, MockDecks.Creature("Red Goblin", "{R}", "Goblin", 1, 1));
            Assert.That(FindWay(_game.Put(0, Real("Stoke the Flames"), ZoneType.Hand)), Is.EqualTo(way));
        }

        // "As an additional cost to cast this spell, sacrifice a creature." That creature cannot go to the altar as well.
        [Test]
        public void WhatIsSacrificedForTheSpellMakesNoMana()
        {
            Put("Phyrexian Altar; Gravecrawler; Swamp");
            var spell = _game.Put(0, Real("Diabolic Intent"), ZoneType.Hand);
            Assert.That(FindWay(spell), Is.EqualTo("not at all"));
            Put("Blood Artist");
            Assert.That(FindWay(spell), Is.EqualTo("by hand"));
            CastByHand(spell);
            _game.Say("Gravecrawler");
            Assert.That(Question, Is.EqualTo("Diabolic Intent: pay {1}{B}?"));
            _game.Say("Phyrexian Altar for {W}");
            Assert.That(Question, Is.EqualTo("Diabolic Intent: pay {1}{B}?"), "There was only one creature for the altar.");
            Assert.That(_game.Options, Is.EqualTo(new[] { "Pay {1}{B}", "Tap Swamp for {B}", "Cancel" }));
            _game.Say("Pay {1}{B}");
            Assert.That((spell.Zone, InGraveyard("Gravecrawler"), InGraveyard("Blood Artist")), Is.EqualTo((ZoneType.Stack, 1, 1)));
        }

        // A player says for each Phyrexian symbol whether they pay life for it, before the price is certain (601.2b).
        [TestCase("Swamp", "Test Spell {1}{U}{B/P}: pay {1}{U} and 2 life?", 38)]
        [TestCase("2 Swamp", "Test Spell {1}{U}{B/P}: pay {1}{U}{B}?", 40)]
        public void LifeForPhyrexianManaIsAPartOfThePrice(string lands, string question, int life)
        {
            Put("Phyrexian Altar; Gravecrawler; " + lands);
            var spell = CastByHand(Spell("{1}{U}{B/P}"));
            if (life == 40) _game.Say("Pay all of it with mana");
            Assert.That(Question, Is.EqualTo(question));
            _game.Say("Phyrexian Altar for {U}", "Pay {1}{U}");
            Assert.That((spell.Zone, Life, Pool), Is.EqualTo((ZoneType.Stack, life, "")));
        }

        // X is chosen before the price is certain (601.2b), so everything that can still be made counts.
        [Test]
        public void XCountsWhatCanBeMadeByHand()
        {
            Put("Ashnod's Altar; 2 Gravecrawler; 3 Swamp");
            var spell = CastByHand("Exsanguinate");
            Assert.That(_game.Options, Is.EqualTo(new[] { "X = 0", "X = 1", "X = 2", "X = 3", "X = 4", "X = 5", "Cancel" }), Question);
            _game.Say("X = 3");
            Assert.That(Question, Is.EqualTo("Exsanguinate: pay {3}{B}{B}?"));
            _game.Say("Ashnod's Altar", "Sacrifice Gravecrawler", "Pay {3}{B}{B}");
            Assert.That((spell.SpellX, Pool, CountTapped("Swamp")), Is.EqualTo((3, "", 3)));
        }

        // "{4}: Put a +1/+1 counter on this creature."
        [Test]
        public void AnAbilityCanBePaidByHand()
        {
            Put("Ashnod's Altar; 2 Gravecrawler; Walking Ballista");
            var ballista = Mine("Walking Ballista");
            ballista.AddCounters("+1/+1", 1);
            _game.State.Touch();
            var offer = LegalActionGenerator.GetPlaysByHand(_game.State, 0).Single();
            Assert.That((offer.IsOnlyWay, offer.Play.Describe(_game.State)), Is.EqualTo((true, "Walking Ballista: {4}: Put a +1/+1 counter on Walking Ballista. (make the mana yourself)")));
            _game.Submit(offer.Play);
            Assert.That(Question, Is.EqualTo("Walking Ballista: pay {4}?"));
            _game.Say("Ashnod's Altar", "Sacrifice Gravecrawler", "Ashnod's Altar", "Sacrifice Gravecrawler");
            Assert.That((_game.State.Stack.Count, Pool, _game.State.PriorityPlayerId), Is.EqualTo((1, "", (int?)0)));
            _game.PassAround();
            Assert.That(ballista.Power, Is.EqualTo(2));
        }

        // Several cards can give something up. A spell is only offered at those that make it cost more. Without one Goblin nothing changes for the last spell, but without both.
        [TestCase("Ashnod's Altar; Krark-Clan Ironworks; 6 Mountain; 3 Gravecrawler", "Blasphemous Act", "Ashnod's Altar")]
        [TestCase("Ashnod's Altar; Krark-Clan Ironworks; 6 Island; 3 Gravecrawler", "Myr Enforcer", "Krark-Clan Ironworks")]
        [TestCase("Ashnod's Altar; Krark-Clan Ironworks; 6 Mountain; Raging Goblin; Test Goblin Idol", "Test Goblin Spell", "Ashnod's Altar, Krark-Clan Ironworks")]
        public void EachCardKnowsWhatCostsMoreAfterIt(string cards, string name, string givers)
        {
            Put(cards.Replace("; Raging Goblin; Test Goblin Idol", ""));
            if (cards.EndsWith("Idol"))
            {
                _game.Put(0, MockDecks.Creature("Raging Goblin", "{R}", "Goblin Berserker", 1, 1));
                _game.Put(0, MockDecks.Card("Test Goblin Idol", "{1}", "Kindred Artifact — Goblin", ""));
            }

            _game.Put(0, name == "Test Goblin Spell" ? MockDecks.Card(name, "{5}{R}", "Sorcery", "This spell costs {3} less to cast if you control a Goblin.\nDraw a card.") : Real(name), ZoneType.Hand);
            var offer = LegalActionGenerator.GetPlaysByHand(_game.State, 0).Single();
            Assert.That(offer.IsOnlyWay, Is.False);
            Assert.That(string.Join(", ", offer.GiverIds.Select(id => _game.State.GetCard(id).Name)), Is.EqualTo(givers));
        }

        // Whoever gives up what is needed for something else is told that it is not enough any more, and nothing else is given up.
        [Test]
        public void WhatIsNotEnoughAnyMoreIsSaid()
        {
            Put("Ashnod's Altar; Phyrexian Altar; 2 Gravecrawler");
            var spell = CastByHand(Spell("{2}{R}"));
            _game.Say("Phyrexian Altar for {B}", "Sacrifice Gravecrawler");
            Assert.That((Question, _game.Options.Single()), Is.EqualTo(("Test Spell {2}{R}: pay {2}{R}? You cannot make enough mana for it any more.", "Cancel")));
            _game.Say("Cancel");
            Assert.That((spell.Zone, InGraveyard("Gravecrawler"), _game.State.PriorityPlayerId), Is.EqualTo((ZoneType.Hand, 1, (int?)0)));
        }

        // Black mana pays for {1}, but not for {R}, and nothing but red is of any use once {1} is paid.
        [TestCase("{R}{R}", "", "R")]
        [TestCase("{1}{R}{R}", "", "WUBRG")]
        [TestCase("{1}{R}{R}", "B", "R")]
        [TestCase("{1}{R}{R}", "R", "WUBRG")]
        [TestCase("{1}{R}{R}", "RR", "WUBRG")]
        [TestCase("{1}{R}{R}", "BR", "R")]
        [TestCase("{U/R}{B/R}", "R", "UBR")]
        [TestCase("{U/R}{B/R}", "B", "UR")]
        [TestCase("{U/R}{U}", "U", "UR")]
        [TestCase("{U/R}{R}", "U", "R")]
        [TestCase("{2/G}{W}", "", "WUBRG")]
        [TestCase("{2/G}{W}", "BB", "W")]
        [TestCase("{C}{G}", "B", "G")]
        public void OnlyWhatTheCostStillNeedsIsOffered(string cost, string pool, string offered)
        {
            Put("Phyrexian Altar; 6 Gravecrawler");
            _game.Put(0, MockDecks.Card("Wastes", "", "Basic Land", "{T}: Add {C}."));
            if (pool.Length > 0) _game.GiveMana(0, pool);
            CastByHand(Spell(cost));
            var colors = _game.Options.Where(o => o.StartsWith("Use Phyrexian Altar for ")).Select(o => o.Split('{')[1][0]);
            Assert.That(string.Concat(colors), Is.EqualTo(offered), string.Join(" | ", _game.Options));
        }

        // A Signet turns any mana into what is needed, so everything helps to pay for it. When nobody needs blue or red, it does not matter.
        [TestCase("{U}{U}", "WUBRG", true)]
        [TestCase("{G}{G}", "G", false)]
        public void WhatPaysForAnotherAbilityIsOffered(string cost, string offered, bool isSignetOfUse)
        {
            Put("Phyrexian Altar; 6 Gravecrawler");
            var signet = _game.Put(0, MockDecks.Card("Test Signet", "{2}", "Artifact", "{1}, {T}: Add {U}{R}."));
            CastByHand(Spell(cost));
            Assert.That(string.Concat(_game.Options.Where(o => o.StartsWith("Use Phyrexian Altar for ")).Select(o => o.Split('{')[1][0])), Is.EqualTo(offered), string.Join(" | ", _game.Options));
            _game.Say($"Phyrexian Altar for {{{offered[0]}}}", "Sacrifice Gravecrawler");
            Assert.That(_game.Options.Any(o => o.Contains("Signet")), Is.EqualTo(isSignetOfUse), string.Join(" | ", _game.Options));
            if (!isSignetOfUse) return;
            _game.Say("Signet", "Phyrexian Altar for {U}", "Sacrifice Gravecrawler");
            Assert.That((signet.IsTapped, Pool, _game.State.Stack.Count), Is.EqualTo((true, "R", 1)));
        }

        // Colorless mana pays for no blue spell, but for a Signet that makes blue mana of it.
        [Test]
        public void AnAltarPaysForASignetThatPaysForASpell()
        {
            Put("Ashnod's Altar; Gravecrawler");
            _game.Put(0, MockDecks.Card("Test Signet", "{2}", "Artifact", "{1}, {T}: Add {U}{R}."));
            CastByHand(Spell("{1}{U}"));
            Assert.That(_game.Options, Is.EqualTo(new[] { "Use Ashnod's Altar for {C}{C} (sacrifice a creature)", "Cancel" }));
            _game.Say("Ashnod's Altar");
            Assert.That(_game.State.Stack.Count, Is.EqualTo(0), Question);
            _game.Say("Pay {1}{U}");
            Assert.That((_game.State.Stack.Count, Pool), Is.EqualTo((1, "R")));
        }

        // "Activate only as an instant" is not possible while a spell is cast, because nobody has priority then.
        [TestCase("Lion's Eye Diamond; 4 Mountain; 3 Gravecrawler", "", "Blasphemous Act", "not at all", TestName = "LionsEyeDiamondDoesNotPayForASpell")]
        [TestCase("Ashnod's Altar; 4 Mountain; 3 Gravecrawler", "", "Blasphemous Act", "by hand", TestName = "AnAltarPaysForBlasphemousAct")]
        [TestCase("Ashnod's Altar; 6 Mountain; 3 Gravecrawler", "", "Blasphemous Act", "both", TestName = "BlasphemousActCostsMoreAfterASacrifice")]
        [TestCase("Ashnod's Altar; 4 Mountain; 1 Gravecrawler", "", "Blasphemous Act", "not at all", TestName = "OneCreatureIsTooFewForBlasphemousAct")]
        [TestCase("4 Mountain; Treasonous Ogre; 3 Gravecrawler", "", "Blasphemous Act", "by hand", TestName = "LifePaysForBlasphemousAct")]
        [TestCase("9 Mountain; Treasonous Ogre", "", "Blasphemous Act", "the game pays", TestName = "LifeDoesNotMakeItCheaper")]
        [TestCase("Ashnod's Altar; 3 Swamp; 3 Gravecrawler", "", "Village Rites", "the game pays", TestName = "AnAltarDoesNotChangeOtherPrices")]
        [TestCase("Krark-Clan Ironworks", "", "Frogmite", "not at all", TestName = "TheIronworksAloneAreTooFewForFrogmite")]
        [TestCase("Krark-Clan Ironworks; Springleaf Drum", "", "Frogmite", "by hand", TestName = "TheIronworksAndADrumPayForFrogmite")]
        [TestCase("Krark-Clan Ironworks; 3 Springleaf Drum", "", "Frogmite", "the game pays", TestName = "AFreeSpellNeedsNoMana")]
        [TestCase("Food Chain; Gravecrawler", "", "Blood Artist", "by hand", TestName = "FoodChainPaysForACreature")]
        [TestCase("Food Chain; 3 Gravecrawler", "", "Diabolic Intent", "not at all", TestName = "FoodChainDoesNotPayForASorcery")]
        [TestCase("Skirge Familiar; Swamp", "", "Blood Artist", "not at all", TestName = "TheSpellItselfIsNotDiscarded")]
        [TestCase("Skirge Familiar; Swamp", "Forest", "Blood Artist", "by hand", TestName = "AnotherCardIsDiscardedForIt")]
        [TestCase("Swamp", "Simian Spirit Guide", "Blood Artist", "by hand", TestName = "ASpiritGuidePaysForASpell")]
        [TestCase("Swamp", "", "Simian Spirit Guide", "not at all", TestName = "ASpiritGuideDoesNotPayForItself")]
        public void HowItCanBePaid(string cards, string hand, string spell, string way)
        {
            foreach (var card in _game.Player(0).Hand.ToList()) _game.Engine.MoveCard(card, ZoneType.Library);
            Put(cards);
            Put(hand, zone: ZoneType.Hand);
            Assert.That(FindWay(_game.Put(0, Real(spell), ZoneType.Hand)), Is.EqualTo(way));
        }

        // Its owner can give up the Realmwalker that allows a spell from the top of the library, because the spell is on the stack by then (601.2a).
        [Test]
        public void RealmwalkerCanBeSacrificedForTheSpellItAllows()
        {
            Put("Realmwalker; Ashnod's Altar");
            Mine("Realmwalker").ChosenType = "Vampire";
            var artist = _game.PutOnTop(0, Real("Blood Artist"));
            Put("Swamp");
            Assert.That(FindWay(artist), Is.EqualTo("by hand"));
            CastByHand(artist);
            _game.Say("Ashnod's Altar", "Pay {1}{B}");
            Assert.That((artist.Zone, InGraveyard("Realmwalker"), Pool), Is.EqualTo((ZoneType.Stack, 1, "C")));
        }

        // "Exile a card from your graveyard: Add {C}." The spell that is cast from there is on the stack by then.
        [TestCase(1, "not at all")]
        [TestCase(2, "by hand")]
        public void ASpellFromTheGraveyardDoesNotPayForItself(int others, string way)
        {
            Put("Titans' Nest; Mountain");
            for (var i = 0; i < others; i++) Put("Gravecrawler", zone: ZoneType.Graveyard);
            var looting = _game.Put(0, Real("Faithless Looting"), ZoneType.Graveyard);
            Assert.That(FindWay(looting), Is.EqualTo(way));
            if (others < 2) return;
            CastByHand(looting);
            Assert.That(Question, Is.EqualTo("Faithless Looting: pay {2}{R}?"));
            _game.Say("Titans' Nest", "Gravecrawler", "Titans' Nest", "Pay {2}{R}");
            Assert.That((looting.Zone, _game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Stack, 2)));
        }

        // Targets are chosen before anything is paid (601.2c). What is given up afterwards is an illegal target when the spell resolves (608.2b).
        [Test]
        public void TheTargetCanBeGivenUpForTheSpell()
        {
            Put("Ashnod's Altar; Gravecrawler; 2 Mountain");
            var spell = CastByHand("Stoke the Flames", TestGame.On(Mine("Gravecrawler")));
            _game.Say("Ashnod's Altar", "Pay {2}{R}{R}");
            Assert.That((spell.Zone, InGraveyard("Gravecrawler")), Is.EqualTo((ZoneType.Stack, 1)));
            _game.PassAround();
            Assert.That((spell.Zone, _game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        // "When you do, cast it for its madness cost or put it into your graveyard." That happens while something resolves, and an altar pays for it.
        [TestCase("Phyrexian Altar; Gravecrawler", true)]
        [TestCase("Phyrexian Altar", false)]
        [TestCase("Mountain; Phyrexian Altar; Gravecrawler", true)]
        public void MadnessCanBePaidByHand(string cards, bool isCast)
        {
            foreach (var card in _game.Player(0).Hand.ToList()) _game.Engine.MoveCard(card, ZoneType.Library);
            Put(cards);
            var temper = _game.Put(0, Real("Fiery Temper"), ZoneType.Hand);
            _game.Resolve(0, MockDecks.Card("Test Discard", "{G}", "Sorcery", "Discard a card."), "G");
            _game.PassAround();
            if (isCast) _game.Say("Cast", "P1");
            if (isCast && !cards.Contains("Mountain")) _game.Say("Phyrexian Altar for {R}");
            Assert.That((temper.Zone, InGraveyard("Gravecrawler")), Is.EqualTo((isCast ? ZoneType.Stack : ZoneType.Graveyard, isCast && !cards.Contains("Mountain") ? 1 : 0)), Question);
        }
    }
}
